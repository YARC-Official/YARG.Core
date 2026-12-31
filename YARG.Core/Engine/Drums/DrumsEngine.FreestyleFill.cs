using System;
using YARG.Core.Chart;
using YARG.Core.Utility;

namespace YARG.Core.Engine.Drums
{
    public abstract partial class DrumsEngine
    {
        public class FreestyleFill
        {
            public readonly Phrase   Phrase;
            // the final (virtual) note to hit at the end of the freestyle fill
            public readonly DrumNote Gem;

            // the charted note or chord nearest after the end of a fill, if any - can be a star power note
            internal DrumNote? EndNote;

            // track hits per lane to show fill state
            private readonly int[] _laneHits = new int[(int) FiveLaneDrumPad.Green + 1];
            private readonly bool  _isFiveLane;

            public bool IsFilled { get; private set; }

            // whether the final gem of a fill has been missed or never appeared
            public bool IsGemSkipped { get; internal set; }

            public double StartTime => Phrase.Time;
            public double EndTime   => Gem.Time;

            internal FreestyleFill(Phrase phrase, DrumNote gem, DrumNote? endNote, bool isFiveLane)
            {
                Phrase = phrase;
                Gem = gem;
                EndNote = endNote;
                _isFiveLane = isFiveLane;
            }

            public float GetLaneFill(int pad)
            {
                return Math.Min(1f, (float) _laneHits[GetLane(pad)] / HITS_PER_LANE);
            }

            internal void AddHit(int pad)
            {
                int hitLane = GetLane(pad);
                for (int lane = 0; lane < _laneHits.Length; lane++)
                {
                    if (lane == hitLane || pad == (int) FourLaneDrumPad.Kick)
                    {
                        _laneHits[lane]++;
                        IsFilled |= _laneHits[lane] >= HITS_PER_LANE;
                    }
                }
            }

            internal void FillAllLanes()
            {
                Array.Fill(_laneHits, HITS_PER_LANE);
                IsFilled = true;
            }

            private int GetLane(int pad)
            {
                return !_isFiveLane && pad is >= (int) FourLaneDrumPad.YellowCymbal and <= (int) FourLaneDrumPad.GreenCymbal
                    ? pad - (int) FourLaneDrumPad.YellowCymbal + (int) FourLaneDrumPad.YellowDrum
                    : pad;
            }

            public bool Contains(DrumNote note)
            {
                return note.Tick >= Phrase.Tick && note.Tick <= Gem.Tick;
            }
        }

        // if we know a fill is coming, we can open it early so there's no visible note replacement
        private const double FILL_OPEN_TIME = 5;

        // minimum delay (in seconds) between star power completion and starting a fill
        private const double FILL_DECISION_TIME = 1.5;

        // prevent impossible follow-up notes after a fill by including end note leniency
        private const double FILL_END_NOTE_LENIENCY = 0.1;

        // how many hits are needed to fill up a lane (and trigger the gem)
        private const int HITS_PER_LANE = 4;

        private int _nextFillPhraseIndex;
        private int _removedStarPowerPhrases;

        public int FreestyleNoteCount { get; private set; }

        public FreestyleFill? CurrentFill { get; private set; }

        public bool IsFreestyleActive =>
            CurrentFill is not null && CurrentTime >= CurrentFill.StartTime + EarliestHitOffset;

        public bool IsPhraseReplacedByFill(DrumNote note)
        {
            return CurrentFill is { IsGemSkipped: false } && CurrentFill.Contains(note);
        }

        public override void ReplaceChart(InstrumentDifficulty<DrumNote> chart)
        {
            base.ReplaceChart(chart);

            EngineStats.TotalNotes -= FreestyleNoteCount;
            EngineStats.TotalStarPowerPhrases -= _removedStarPowerPhrases;

            _nextFillPhraseIndex = Chart.Phrases.FindIndex(i => GetFillDecisionTime(i) > CurrentTime);
            if (_nextFillPhraseIndex < 0)
            {
                _nextFillPhraseIndex = Chart.Phrases.Count;
            }

            if (CurrentFill is not null)
            {
                CurrentFill.EndNote = Notes.Find(i => i.Tick == CurrentFill.Gem.Tick);
                RemoveOverlappingStarPower(CurrentFill);
            }
        }

        private void ResetFreestyleFills()
        {
            EngineStats.TotalNotes += FreestyleNoteCount;
            EngineStats.TotalStarPowerPhrases += _removedStarPowerPhrases;

            FreestyleNoteCount = 0;
            _removedStarPowerPhrases = 0;
            _nextFillPhraseIndex = 0;
            CurrentFill = null;
        }

        private double GetFillOpenTime(Phrase phrase)
        {
            return phrase.Time - FILL_OPEN_TIME * Math.Max(1, EngineParameters.SongSpeed);
        }

        private double GetFillDecisionTime(Phrase phrase)
        {
            return phrase.Time - FILL_DECISION_TIME * Math.Max(1, EngineParameters.SongSpeed);
        }

        private Phrase? GetNextFillPhrase()
        {
            while (_nextFillPhraseIndex < Chart.Phrases.Count)
            {
                var phrase = Chart.Phrases[_nextFillPhraseIndex];
                if (phrase.Type == PhraseType.DrumFill)
                {
                    return phrase;
                }

                _nextFillPhraseIndex++;
            }

            return null;
        }

        private void QueueFreestyleFillUpdates(double previousTime, double nextTime)
        {
            void Queue(double time, string reason)
            {
                if (IsTimeBetween(time, previousTime, nextTime))
                {
                    QueueUpdateTime(time, reason);
                }
            }

            if (GetNextFillPhrase() is { } phrase)
            {
                Queue(GetFillOpenTime(phrase), "Freestyle Fill Open");
                Queue(GetFillDecisionTime(phrase), "Freestyle Fill Decision");
            }

            if (CurrentFill is not null)
            {
                Queue(GetLastFillHitTime(CurrentFill), "Freestyle Fill Last Hit");
                Queue(GetFillCloseTime(CurrentFill), "Freestyle Fill End");

                if (IsBot)
                {
                    Queue(CurrentFill.EndTime, "Bot Freestyle Fill Gem");
                }
            }
        }

        // the last point in time at which a hit is still considered a freestyle fill hit (rather than a Gem hit)
        private double GetLastFillHitTime(FreestyleFill fill)
        {
            return fill.EndTime + EngineParameters.HitWindow.GetFrontEnd(GetGemHitWindow(fill));
        }

        private double GetFillCloseTime(FreestyleFill fill)
        {
            return MathUtil.BitIncrement(fill.EndTime + EngineParameters.HitWindow.GetBackEnd(GetGemHitWindow(fill)));
        }

        private double GetGemHitWindow(FreestyleFill fill)
        {
            return EngineParameters.HitWindow.CalculateHitWindow(GetAverageNoteDistance(fill.EndNote ?? fill.Gem));
        }

        protected void UpdateFreestyleFill()
        {
            // bot players can't play fills, rather they continue playing charted notes, so we fill the lanes for them
            if (IsBot && CurrentFill is { IsFilled: false } && CurrentTime >= CurrentFill.StartTime)
            {
                CurrentFill.FillAllLanes();
            }

            if (CurrentFill is { IsFilled: false } && CurrentTime >= GetLastFillHitTime(CurrentFill))
            {
                SkipFreestyleGem(CurrentFill);
            }

            if (CurrentFill is not null && CurrentTime >= GetFillCloseTime(CurrentFill))
            {
                if (!CurrentFill.Gem.WasHit)
                {
                    SkipFreestyleGem(CurrentFill);
                }

                ResolveNotesBefore(CurrentFill.Gem.Tick + 1);
                CurrentFill = null;
            }

            while (CurrentFill is null && GetNextFillPhrase() is { } phrase && CurrentTime >= GetFillOpenTime(phrase))
            {
                bool canOpen = CanStarPowerActivate && !EngineStats.IsStarPowerActive && CurrentTime < phrase.Time;
                if (!canOpen && CurrentTime < GetFillDecisionTime(phrase))
                {
                    break;
                }

                _nextFillPhraseIndex++;

                if (canOpen)
                {
                    CurrentFill = CreateFreestyleFill(phrase);
                    if (CurrentFill is not null)
                    {
                        UpdateOverlappingStarPower(CurrentFill);
                    }
                }
            }
        }

        private void SkipFreestyleGem(FreestyleFill fill)
        {
            if (!fill.IsGemSkipped)
            {
                fill.IsGemSkipped = true;
                UpdateOverlappingStarPower(fill);
            }
        }

        private void UpdateOverlappingStarPower(FreestyleFill fill)
        {
            int removed = RemoveOverlappingStarPower(fill);
            _removedStarPowerPhrases += removed;
            EngineStats.TotalStarPowerPhrases -= removed;
        }

        // star power phrases that overlap with freestyle fills can't be completed, so they need to be removed
        // however, if the first star power note matches the fill gem, allow the player to continue with the SP notes
        private int RemoveOverlappingStarPower(FreestyleFill fill)
        {
            bool startsOnGem = !fill.IsGemSkipped && !EngineParameters.NoStarPowerOverlap &&
                fill.EndNote is { IsStarPower: true, IsStarPowerStart: true };

            fill.Gem.Flags = startsOnGem ? NoteFlags.StarPower : NoteFlags.None;
            fill.Gem.DrumFlags = startsOnGem ? DrumNoteFlags.None : DrumNoteFlags.StarPowerActivator;

            int count = 0;
            foreach (var note in Notes)
            {
                if (note.IsStarPower && fill.Contains(note) && !(startsOnGem && note == fill.EndNote))
                {
                    StripStarPower(note);
                    count++;
                }
            }

            return count;
        }

        private FreestyleFill? CreateFreestyleFill(Phrase phrase)
        {
            var nextNote = Notes.Find(i => i.Tick >= phrase.TickEnd);
            if (nextNote is not { IsFreestyleFillEnd: true })
            {
                return null;
            }

            if (CurrentCodaIndex < Codas.Count &&
                nextNote.Time + LatestHitOffset >= Codas[CurrentCodaIndex].StartTime)
            {
                return null;
            }

            var endNote = nextNote.Time - phrase.TimeEnd <= FILL_END_NOTE_LENIENCY ? nextNote : null;

            int pad = EngineParameters.Mode switch
            {
                DrumsEngineParameters.DrumMode.ProFourLane    => (int) FourLaneDrumPad.GreenCymbal,
                DrumsEngineParameters.DrumMode.NonProFourLane => (int) FourLaneDrumPad.GreenDrum,
                DrumsEngineParameters.DrumMode.FiveLane       => GetFiveLaneGemPad(endNote),
                _ => throw new Exception("Unreachable.")
            };

            var gem = new DrumNote(pad, DrumNoteType.Neutral, DrumNoteFlags.StarPowerActivator, NoteFlags.None,
                endNote?.Time ?? phrase.TimeEnd, endNote?.Tick ?? phrase.TickEnd);

            return new FreestyleFill(phrase, gem, endNote,
                EngineParameters.Mode is DrumsEngineParameters.DrumMode.FiveLane);
        }

        // if we have five lanes, use the rightmost charted note instead of green
        private static int GetFiveLaneGemPad(DrumNote? endNote)
        {
            int pad = (int) FiveLaneDrumPad.Kick;
            if (endNote is not null)
            {
                foreach (var note in endNote.AllNotes)
                {
                    if (note.Pad <= (int) FiveLaneDrumPad.Green)
                    {
                        pad = Math.Max(pad, note.Pad);
                    }
                }
            }

            return pad == (int) FiveLaneDrumPad.Kick ? (int) FiveLaneDrumPad.Green : pad;
        }

        protected override bool IsNoteInFill(DrumNote note)
        {
            return CurrentFill is { Gem: { WasHit: false } } && CurrentFill.Contains(note);
        }

        protected bool IsNoteBlockedByFill(DrumNote note)
        {
            if (CurrentFill is not { Gem: { WasHit: false } } || note.Tick < CurrentFill.Phrase.Tick)
            {
                return false;
            }

            // hit notes after the fill as soon as they are closer than the gem
            return CurrentFill.Contains(note) ||
                (!CurrentFill.IsGemSkipped && CurrentTime - CurrentFill.EndTime < note.Time - CurrentTime);
        }

        private void AddFreestyleHit(int pad)
        {
            if (CurrentTime < GetLastFillHitTime(CurrentFill!))
            {
                CurrentFill!.AddHit(pad);
            }
        }

        protected bool TryHitFreestyleGem()
        {
            if (CurrentFill is not { IsFilled: true, Gem: { WasHit: false } } || PadHit != CurrentFill.Gem.Pad ||
                !IsNoteInWindow(CurrentFill.EndNote ?? CurrentFill.Gem))
            {
                return false;
            }

            ResolveNotesBefore(CurrentFill.Gem.Tick);
            CurrentFill.Gem.SetHitState(true, false);

            if (CanStarPowerActivate)
            {
                ActivateStarPower();
            }

            OnNoteHit?.Invoke(NoteIndex, CurrentFill.Gem);

            if (CurrentFill.EndNote is not null)
            {
                foreach (var note in CurrentFill.EndNote.AllNotes)
                {
                    HitNote(note, true);
                }
            }

            return true;
        }

        protected void ResolveFillNote(DrumNote note)
        {
            foreach (var chordNote in note.ParentOrSelf.AllNotes)
            {
                MissNote(chordNote);
            }
        }

        private void ResolveNotesBefore(uint tick)
        {
            for (int i = NoteIndex; i < Notes.Count && Notes[i].Tick < tick; i++)
            {
                ResolveFillNote(Notes[i]);
            }
        }
    }
}
