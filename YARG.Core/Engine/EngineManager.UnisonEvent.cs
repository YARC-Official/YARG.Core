using System;
using System.Collections.Generic;
using YARG.Core.Chart;
using YARG.Core.Engine.Vocals;
using YARG.Core.Logging;
using YARG.Core.Extensions;

namespace YARG.Core.Engine
{
    public partial class EngineManager
    {
        public class UnisonEvent
        {
            public double                        Time                { get; }
            public double                        TimeEnd             { get; }
            public uint                          Tick                { get; }
            public uint                          TickEnd             { get; }
            public int                           PartCount           => ParticipantToPhrase.Count;
            public int                           SuccessCount        => _successfulEngineIds.Count;

            internal bool                        Decided             { get; private set; }

            public Dictionary<int, UnisonPhrase> ParticipantToPhrase { get; }

            private readonly HashSet<int> _successfulEngineIds = new();

            public UnisonEvent(double time, double timeEnd, uint tick, uint tickEnd)
            {
                Time = time;
                TimeEnd = timeEnd;
                Tick = tick;
                TickEnd = tickEnd;
                ParticipantToPhrase = new Dictionary<int, UnisonPhrase>();
            }

            public void AddPlayer(EngineContainer engineContainer, UnisonPhrase sourcePhrase)
            {
                ParticipantToPhrase[engineContainer.EngineId] = sourcePhrase;
            }

            public void RemovePlayer(EngineContainer engineContainer)
            {
                ParticipantToPhrase.Remove(engineContainer.EngineId);
                _successfulEngineIds.Remove(engineContainer.EngineId);
            }

            public void MarkSuccess(EngineContainer engineContainer)
            {
                YargLogger.LogFormatDebug("Player {0} successfully completed unison ending at time {1}",
                    engineContainer.EngineId, TimeEnd);
                _successfulEngineIds.Add(engineContainer.EngineId);
            }

            public bool EveryoneSucceeded => SuccessCount == PartCount;

            internal void MarkDecided()
            {
                Decided = true;
            }

            public void Reset()
            {
                Decided = false;
                _successfulEngineIds.Clear();
            }
        }

        public class UnisonPhrase : Phrase
        {
            public int NoteCount { get; set; }
            public UnisonPhrase(double time, double timeLength, uint tick, uint tickLength, int noteCount) : base(PhraseType.StarPower, time, timeLength, tick, tickLength)
            {
                NoteCount = noteCount;
            }

            public UnisonPhrase(Phrase other, int noteCount) : base(PhraseType.StarPower, other.Time, other.TimeLength, other.Tick, other.TickLength)
            {
                NoteCount = noteCount;
            }
        }

        private const int UNISON_MARKS_PER_SECOND = 100;

        private readonly List<UnisonEvent> _unisonEvents = new();
        private          long              _nextUnisonMark = long.MinValue;

        public IReadOnlyList<UnisonEvent> UnisonEvents => _unisonEvents.AsReadOnly();

        public struct StarPowerSection : IEquatable<StarPowerSection>
        {
            public double Time;
            public double TimeEnd;
            public uint Tick;
            public uint TickEnd;
            public Phrase PhraseRef;

            public StarPowerSection(double time, double timeEnd, uint tick, uint tickEnd, Phrase phrase)
            {
                Time = time;
                TimeEnd = timeEnd;
                Tick = tick;
                TickEnd = tickEnd;
                PhraseRef = phrase;
            }

            public StarPowerSection(double time, double timeEnd, Phrase phrase)
            {
                Time = time;
                TimeEnd = timeEnd;
                Tick = phrase.Tick;
                TickEnd = phrase.TickEnd;
                PhraseRef = phrase;
            }

            public bool Equals(StarPowerSection other) => Time.Equals(other.Time) && TimeEnd.Equals(other.TimeEnd);

            public override bool Equals(object obj) => obj is StarPowerSection other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(Time, TimeEnd);

            /// <summary>
            /// Checks if two StarPowerSection objects are within <b>ticks</b> tolerance of each other.
            ///
            /// Note: The intent here is that tolerance should normally be 1/16th of a measure, minus 1 tick,
            /// but it has to be passed in since we can't know the chart resolution here
            /// </summary>
            /// <param name="other"></param>
            /// <param name="tolerance">ticks of tolerance</param>
            /// <returns></returns>
            public bool TickAlmostEquals(StarPowerSection other, uint tolerance)
            {
                return TickWithinTolerance(Tick, other.Tick, tolerance) && TickWithinTolerance(TickEnd, other.TickEnd, tolerance);
            }
        }

        public static bool TickWithinTolerance(uint t1, uint t2, uint tolerance)
        {
            return t1 - t2 <= tolerance || t2 - t1 <= tolerance;
        }

        public delegate void UnisonPhrasesReadyEvent(List<UnisonEvent> unisonEvents);

        public delegate void UnisonPhraseSuccessEvent();

        public  UnisonPhraseSuccessEvent?                       OnUnisonPhraseSuccess;

        // Instrument groups whose combination cannot be the source of a unison
        public static readonly List<List<Instrument>> InstrumentGroups = new List<List<Instrument>>()
        {
            new List<Instrument> { Instrument.FiveFretGuitar, Instrument.FiveFretCoopGuitar, Instrument.FiveFretRhythm, Instrument.ProGuitar_17Fret, Instrument.ProGuitar_22Fret, Instrument.SixFretGuitar, Instrument.SixFretCoopGuitar, Instrument.SixFretRhythm },
            new List<Instrument> { Instrument.FiveFretBass, Instrument.ProBass_17Fret, Instrument.ProBass_22Fret, Instrument.SixFretBass },
            new List<Instrument> { Instrument.FourLaneDrums, Instrument.FiveLaneDrums, Instrument.ProDrums, Instrument.EliteDrums },
            new List<Instrument> { Instrument.Keys, Instrument.SixLaneKeys, Instrument.ProKeys }
        };

        private void AddPlayerToUnisons(EngineContainer engineContainer, SongChart chart)
        {
            // Vocals don't participate in unisons, so don't add them to the list
            if (engineContainer is EngineContainer<VocalNote, VocalsEngineParameters, VocalsStats>)
            {
                return;
            }
            bool noEvents = _unisonEvents.Count == 0;
            foreach (var phrase in engineContainer.UnisonPhrases)
            {
                var tolerance = (chart.Resolution / 4) - 1; // 16th note minus one tick
                if (!noEvents) // No reason for the first player to be added to loop at all.
                {
                    bool found = false;
                    foreach (var ev in _unisonEvents)
                    {
                        // If a phrase is within the tolerance of the event's start and end tick...
                        if (!TickWithinTolerance(phrase.Tick, ev.Tick, tolerance) ||
                            !TickWithinTolerance(phrase.TickEnd, ev.TickEnd, tolerance))
                        {
                            continue;
                        }

                        // Add it to the event.
                        ev.AddPlayer(engineContainer, phrase);
                        found = true;
                        break;
                    }

                    if (found)
                    {
                        continue;
                    }
                }

                // No matching event has been found, so create a new one.
                var unisonEvent = new UnisonEvent(phrase.Time, phrase.TimeEnd, phrase.Tick, phrase.TickEnd);
                _unisonEvents.Add(unisonEvent);
                unisonEvent.AddPlayer(engineContainer, phrase);
            }
            // Subscribe the container to OnStarPowerPhraseHit so bonuses can be awarded as appropriate
            engineContainer.SubscribeToStarPowerPhraseHit();
        }

        private void RemovePlayerFromUnisons(EngineContainer engineContainer)
        {
            for (int i = _unisonEvents.Count - 1; i >= 0; i--)
            {
                var unisonEvent = _unisonEvents[i];
                if (unisonEvent.Decided)
                {
                    // This unison has already passed, don't update it
                    continue;
                }
                unisonEvent.RemovePlayer(engineContainer);
                if (unisonEvent.PartCount == 0)
                {
                    _unisonEvents.RemoveAt(i);
                }
            }

            engineContainer.UnsubscribeFromStarPowerPhraseHit();
        }

        /// <summary>
        /// Builds unison phrases for a combination of instrument and chart
        /// </summary>
        /// <param name="instrumentDifficulty"><see cref="InstrumentDifficulty{TNote}"/></param>
        /// <param name="chart"><see cref="SongChart"/></param>
        /// <param name="includeChildNotesInNoteCount">Used to determine how to calculate note count in the phrase.</param>
        /// <returns>List of UnisonPhrase objects.
        /// <br />These Phrases have corresponding StarPower Phrases in other tracks,
        /// <br />which is what makes them unison phrases.
        /// </returns>
        public static List<UnisonPhrase> GetUnisonPhrases<TNoteType>(
            InstrumentDifficulty<TNoteType> instrumentDifficulty, SongChart chart, bool includeChildNotesInNoteCount)
            where TNoteType : Note<TNoteType>
        {
            // Unisons must have at least 2 participants.

            // A sixteenth note minus a tick
            var tickTolerance = (chart.Resolution / 4) - 1;

            // Since vocals can't have unisons, we may as well pull the ripcord early
            if (instrumentDifficulty.Instrument is Instrument.Vocals or Instrument.Harmony or Instrument.PartyVocals)
            {
                return new List<UnisonPhrase>();
            }

            var sourceSpSections = instrumentDifficulty.GetStarpowerSections();

            // Add ourselves to the beginning of the accepted list so any dupes with us will be filtered
            var acceptedSpSections = new List<List<StarPowerSection>> { sourceSpSections };

            chart.FiveFretTracks.GetStarpowerSections(ref acceptedSpSections, instrumentDifficulty.Instrument, tickTolerance);
            chart.SixFretTracks.GetStarpowerSections(ref acceptedSpSections, instrumentDifficulty.Instrument, tickTolerance);
            chart.DrumsTracks.GetStarpowerSections(ref acceptedSpSections, instrumentDifficulty.Instrument, tickTolerance);
            chart.ProKeys.GetStarpowerSections(ref acceptedSpSections, instrumentDifficulty.Instrument, tickTolerance);
            chart.Keys.GetStarpowerSections(ref acceptedSpSections, instrumentDifficulty.Instrument, tickTolerance);

            // Now we delete self from the accepted list to ensure we don't match against self
            acceptedSpSections.Remove(sourceSpSections);

            // Unpack all the accepted sp sections into a single list for easier comparison
            var othersSpSections = new List<StarPowerSection>();
            foreach (var sectionList in acceptedSpSections)
            {
                othersSpSections.AddRange(sectionList);
            }

            var phrases = new List<UnisonPhrase>();
            var potentialGroup = new List<StarPowerSection>();
            var finalParticipants = new List<StarPowerSection>();

            // For each of the player's SP phrases, see if it's part of a valid unison
            foreach (var sourceSection in sourceSpSections)
            {
                // Find all phrases that start at roughly the same time
                potentialGroup.Clear();
                potentialGroup.Add(sourceSection);

                foreach (var otherSection in othersSpSections)
                {
                    if (TickWithinTolerance(sourceSection.Tick, otherSection.Tick, tickTolerance))
                    {
                        potentialGroup.Add(otherSection);
                    }
                }

                // A unison needs at least two participants
                if (potentialGroup.Count < 2)
                {
                    continue;
                }

                // Find the benchmark phrase (the one that starts earliest)
                var benchmark = potentialGroup[0];
                for (int i = 1; i < potentialGroup.Count; i++)
                {
                    if (potentialGroup[i].Tick < benchmark.Tick)
                    {
                        benchmark = potentialGroup[i];
                    }
                }

                // Find all phrases in the group that end at roughly the same time as the benchmark
                finalParticipants.Clear();
                foreach (var participant in potentialGroup)
                {
                    if (TickWithinTolerance(participant.TickEnd, benchmark.TickEnd, tickTolerance))
                    {
                        finalParticipants.Add(participant);
                    }
                }

                // If we still have at least two, it's a valid unison.
                if (finalParticipants.Count >= 2)
                {
                    var count = 0;
                    foreach (var note in instrumentDifficulty.Notes)
                    {
                        if (note.Tick < sourceSection.Tick)
                        {
                            continue;
                        }
                        if (note.Tick >= sourceSection.TickEnd)
                        {
                            break;
                        }
                        count += includeChildNotesInNoteCount ? note.ChildNotes.Count + 1 : 1;
                    }
                    phrases.Add(new UnisonPhrase(sourceSection.PhraseRef, count));
                }
            }

            return phrases;
        }

        public void OnStarPowerPhraseHit(EngineContainer container, double time)
        {
            foreach (var unison in _unisonEvents)
            {
                if (!unison.ParticipantToPhrase.TryGetValue(container.EngineId, out var phrase))
                {
                    continue;
                }
                // The engine's conception of SP phrases for each instrument end at different times,
                // so an exact match is impossible even though the phrases have identical times
                if (phrase.Time <= time && time <= phrase.TimeEnd)
                {
                    unison.MarkSuccess(container);
                    return;
                }
            }
        }

        private void OnStarPowerPhraseReplaced(EngineContainer container, uint tick)
        {
            foreach (var unison in _unisonEvents)
            {
                // only grant unison bonus if there are other players that play it
                if (unison.PartCount > 1 &&
                    unison.ParticipantToPhrase.TryGetValue(container.EngineId, out var phrase) &&
                    phrase.Tick <= tick && tick < phrase.TickEnd)
                {
                    unison.MarkSuccess(container);
                    return;
                }
            }
        }

        public void AwardUnisonBonuses(double inputTime, Action<EngineContainer, double> updateParticipant)
        {
            while (TryGetNextUnisonMark(out long mark) && GetUnisonMarkTime(mark) <= inputTime)
            {
                CheckUnisonsAt(mark, updateParticipant);
                _nextUnisonMark = mark + 1;
            }

            _nextUnisonMark = Math.Max(_nextUnisonMark, GetFirstUnisonMarkAfter(inputTime));
        }

        private bool TryGetNextUnisonMark(out long mark)
        {
            mark = long.MaxValue;
            foreach (var unison in _unisonEvents)
            {
                if (!unison.Decided)
                {
                    mark = Math.Min(mark, Math.Max(_nextUnisonMark, GetFirstUnisonMark(unison)));
                }
            }

            return mark != long.MaxValue;
        }

        private void CheckUnisonsAt(long mark, Action<EngineContainer, double> updateParticipant)
        {
            double markTime = GetUnisonMarkTime(mark);
            foreach (var engineContainer in _allEngines)
            {
                if (IsInOpenUnison(engineContainer, mark))
                {
                    updateParticipant(engineContainer, markTime);
                }
            }

            foreach (var unison in _unisonEvents)
            {
                if (IsUnisonOpen(unison, mark))
                {
                    DecideUnison(unison, markTime);
                }
            }
        }

        private void DecideUnison(UnisonEvent unison, double markTime)
        {
            if (unison.EveryoneSucceeded)
            {
                unison.MarkDecided();
                YargLogger.LogFormatDebug("Unison phrase ending at time {0} successfully completed by all participants",
                    unison.TimeEnd);
                AwardStarPowerBonus(unison);
            }
            else if (markTime >= GetLatestHitInputTime(unison))
            {
                unison.MarkDecided();
            }
        }

        private bool IsInOpenUnison(EngineContainer engineContainer, long mark)
        {
            foreach (var unison in _unisonEvents)
            {
                if (IsUnisonOpen(unison, mark) && unison.ParticipantToPhrase.ContainsKey(engineContainer.EngineId))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsUnisonOpen(UnisonEvent unison, long mark)
        {
            return !unison.Decided && GetFirstUnisonMark(unison) <= mark;
        }

        private static double GetUnisonMarkTime(long mark) => mark / (double) UNISON_MARKS_PER_SECOND;

        private static long GetFirstUnisonMarkAfter(double inputTime)
        {
            long mark = (long) Math.Floor(inputTime * UNISON_MARKS_PER_SECOND);
            return GetUnisonMarkTime(mark) > inputTime ? mark : mark + 1;
        }

        private long GetFirstUnisonMark(UnisonEvent unison)
        {
            return (long) Math.Ceiling(GetEarliestHitInputTime(unison) * UNISON_MARKS_PER_SECOND);
        }

        private double GetEarliestHitInputTime(UnisonEvent unison)
        {
            double earliestInputTime = double.MaxValue;
            foreach (var engineContainer in _allEngines)
            {
                if (unison.ParticipantToPhrase.TryGetValue(engineContainer.EngineId, out var phrase))
                {
                    double earliestHitEngineTime = phrase.Time + engineContainer.BaseEngine.EarliestHitOffset;
                    earliestInputTime = Math.Min(earliestInputTime, engineContainer.ToInputTime(earliestHitEngineTime));
                }
            }

            return earliestInputTime;
        }

        private double GetLatestHitInputTime(UnisonEvent unison)
        {
            double latestInputTime = double.MinValue;
            foreach (var engineContainer in _allEngines)
            {
                if (!unison.ParticipantToPhrase.TryGetValue(engineContainer.EngineId, out var phrase))
                {
                    continue;
                }

                double latestHitEngineTime = phrase.TimeEnd + engineContainer.BaseEngine.LatestHitOffset;
                double latestHitInputTime = engineContainer.ToInputTime(latestHitEngineTime);
                latestInputTime = Math.Max(latestInputTime, latestHitInputTime);
            }

            return latestInputTime;
        }

        private void AwardStarPowerBonus(UnisonEvent unison)
        {
            foreach (var engineContainer in _allEngines)
            {
                if (unison.ParticipantToPhrase.ContainsKey(engineContainer.EngineId))
                {
                    YargLogger.LogFormatDebug("EngineManager awarding bonus SP to participant ID {0}", engineContainer.EngineId);
                    engineContainer.SendCommand(EngineCommandType.AwardUnisonBonus);
                }
            }
            OnUnisonPhraseSuccess?.Invoke();
        }
    }
}
