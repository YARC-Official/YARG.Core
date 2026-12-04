using System;
using System.Collections.Generic;
using System.IO;
using Melanchall.DryWetMidi.Core;
using MoonscraperChartEditor.Song;
using MoonscraperChartEditor.Song.IO;
using YARG.Core.Chart.Events;
using YARG.Core.Logging;
using YARG.Core.Parsing;

namespace YARG.Core.Chart
{
    using CurrentPhrases = Dictionary<MoonPhrase.Type, MoonPhrase>;

    /// <summary>
    /// Loads chart data from a MoonSong.
    /// </summary>
    internal partial class MoonSongLoader : ISongLoader
    {
        // Returns null for a note that's left out
        private delegate TNote? CreateNoteDelegate<TNote>(MoonNote moonNote, CurrentPhrases currentPhrases, List<TNote> notes)
            where TNote : Note<TNote>;
        // Sees a note that the difficulty leaves out, like a double kick below Expert+
        private delegate void SkippedNoteDelegate<TNote>(MoonNote moonNote, List<TNote> notes)
            where TNote : Note<TNote>;
        private delegate void ProcessTextDelegate(MoonText text);
        private delegate Phrase? ValidatePhraseDelegate(Phrase phrase, List<Phrase> phrases);
        private delegate void FinalPassDelegate<TNote>(InstrumentDifficulty<TNote> chart) where TNote : Note<TNote>;

        // Snaps notes 1 to 10 ticks after a chord into it, as Rock Band does
        private const long DEFAULT_NOTE_SNAP_THRESHOLD = 11;

        private MoonSong _moonSong;
        private ParseSettings _settings;
        // The most ticks a note can start after a chord and still snap into it, on the track being loaded
        private long _maxSnapDistance;
        // .chart format uses inclusive solo phrase boundaries (the note at phrase end tick is inside the solo);
        // .mid format uses exclusive boundaries. Other formats should set this based on their own spec.
        private bool _inclusiveSoloBoundary;
        // .mid format snaps notes into chords when the chart sets no threshold, as Rock Band does;
        // .chart format snaps only when it's set. Other formats should set this based on their own spec.
        private bool _snapsNotesByDefault;

        // Set only by LoadUltraStar. Gates the ChildNotes slide-child walk in FixLyricLengths,
        // which only UltraStar's flattened pitch-slide chains need (see MoonSongLoader.Vocals.cs).
        private bool _matchSlideChildrenByExactTick;

        public bool SoloSectionLengthIncludesTerminalTick => _inclusiveSoloBoundary;

        private GameMode _currentMode;
        private Instrument _currentInstrument;
        private Difficulty _currentDifficulty;

        private MoonChart.GameMode _currentMoonMode;
        private MoonSong.MoonInstrument _currentMoonInstrument;
        private MoonSong.Difficulty _currentMoonDifficulty;

        private readonly double _codaTime;
        private readonly List<(uint start,uint end)> _codaTicks;

        private enum LaneParsingState
        {
            None,
            Tremolo,
            Trill
        }

        public MoonSongLoader(MoonSong song, in ParseSettings settings)
        {
            _moonSong = song;
            _settings = settings;
            _codaTime = FindCodaTime();
            _codaTicks = GetCodaTicks();
        }

        public static MoonSongLoader LoadSong(ParseSettings settings, string filePath)
        {
            bool isChart = Path.GetExtension(filePath).ToLower() switch
            {
                ".mid"   => false,
                ".chart" => true,
                _ => throw new ArgumentException($"Unrecognized file extension for chart path '{filePath}'!", nameof(filePath))
            };

            var song = isChart
                ? ChartReader.ReadFromFile(ref settings, filePath)
                : MidReader.ReadMidi(ref settings, filePath);

            return new(song, settings) { _inclusiveSoloBoundary = isChart, _snapsNotesByDefault = !isChart };
        }

        public static MoonSongLoader LoadMidi(ParseSettings settings, MidiFile midi)
        {
            var song = MidReader.ReadMidi(ref settings, midi);
            return new(song, settings) { _snapsNotesByDefault = true };
        }

        public static MoonSongLoader LoadDotChart(ParseSettings settings, ReadOnlySpan<char> chartText)
        {
            // Reading from a .chart *file* is handled in LoadSong, and checks the extension
            // This path reads from data already in-memory, which we know is '.chart', so this is hardcoded
            var song = ChartReader.ReadFromText(ref settings, chartText);
            return new(song, settings)  { _inclusiveSoloBoundary = true };
        }

        public List<TextEvent> LoadGlobalEvents()
        {
            var textEvents = new List<TextEvent>(_moonSong.events.Count);
            foreach (var moonText in _moonSong.events)
            {
                double time = _moonSong.TickToTime(moonText.tick);
                var newText = new TextEvent(moonText.text, time, moonText.tick);
                textEvents.Add(newText);
            }

            return textEvents;
        }

        public List<CharacterState> LoadCharacterStates(MoonChart moonChart)
        {
            var characterStates = new List<CharacterState>();



            return characterStates;
        }

        public List<HandMap> LoadHandMaps() => new List<HandMap>();

        public List<StrumMap> LoadStrumMaps() => new List<StrumMap>();

        public List<Section> LoadSections()
        {
            var sections = new List<Section>();

            for (var i = 0; i < _moonSong.sections.Count;)
            {
                var moonSection = _moonSong.sections[i];
                double time = _moonSong.TickToTime(moonSection.tick);
                sections.Add(new Section(moonSection.text, time, moonSection.tick));

                if (++i < _moonSong.sections.Count)
                {
                    double next = _moonSong.TickToTime(_moonSong.sections[i].tick);
                    sections[^1].TimeLength = next - time;
                    sections[^1].TickLength = _moonSong.sections[i].tick - moonSection.tick;
                }
            }

            return sections;
        }

        public SyncTrack LoadSyncTrack()
        {
            return _moonSong.syncTrack;
        }

        private InstrumentDifficulty<TNote> LoadDifficulty<TNote>(
            Instrument instrument,
            Difficulty difficulty,
            CreateNoteDelegate<TNote> createNote,
            ProcessTextDelegate? processText = null,
            ValidatePhraseDelegate? validatePhrase = null,
            FinalPassDelegate<TNote>? finalPassDelegate = null,
            SkippedNoteDelegate<TNote>? skippedNote = null)
            where TNote : Note<TNote>
        {
            _currentMode = instrument.ToNativeGameMode();
            _currentInstrument = instrument;
            _currentDifficulty = difficulty;

            _currentMoonMode = YargGameModeToMoonGameMode(_currentMode);
            _currentMoonInstrument = YargInstrumentToMoonInstrument(_currentInstrument);
            _currentMoonDifficulty = YargDifficultyToMoonDifficulty(_currentDifficulty);

            _maxSnapDistance = GetNoteSnapThreshold(_currentMode) - 1;

            var moonChart = GetMoonChart(instrument, difficulty);
            var notes = GetNotes(moonChart, difficulty, createNote, processText, skippedNote);
            var phrases = GetPhrases(moonChart, validatePhrase);
            var textEvents = GetTextEvents(moonChart);

            var chart = new InstrumentDifficulty<TNote>(instrument, difficulty, notes, phrases, textEvents);

            if (finalPassDelegate is not null)
            {
                finalPassDelegate(chart);
            }

            return chart;
        }

        private List<TNote> GetNotes<TNote>(MoonChart moonChart, Difficulty difficulty,
            CreateNoteDelegate<TNote> createNote, ProcessTextDelegate? processText = null,
            SkippedNoteDelegate<TNote>? skippedNote = null)
            where TNote : Note<TNote>
        {
            var notes = new List<TNote>(moonChart.notes.Count);

            int moonPhraseIndex = 0;
            int moonTextIndex = 0;

            // Phrases stored here are *not* guaranteed to be active, as it's simpler that way
            // We need to check the phrase bounds anyways, which is very simple to do
            var currentPhrases = new CurrentPhrases();

            foreach (var moonNote in moonChart.notes)
            {
                // Keep track of active special phrases
                while (moonPhraseIndex < moonChart.specialPhrases.Count)
                {
                    var moonPhrase = moonChart.specialPhrases[moonPhraseIndex];
                    if (moonPhrase.tick > moonNote.tick)
                        break;

                    currentPhrases[moonPhrase.type] = moonPhrase;
                    moonPhraseIndex++;
                }

                // Send through text events, if requested
                if (processText != null)
                {
                    while (moonTextIndex < moonChart.events.Count)
                    {
                        var moonText = moonChart.events[moonTextIndex];
                        if (moonText.tick > moonNote.tick)
                            break;

                        processText(moonText);
                        moonTextIndex++;
                    }
                }

                // Skip Expert+ notes if not on Expert+
                if (difficulty != Difficulty.ExpertPlus && (moonNote.flags & MoonNote.Flags.InstrumentPlus) != 0)
                {
                    skippedNote?.Invoke(moonNote, notes);
                    continue;
                }

                var newNote = createNote(moonNote, currentPhrases, notes);
                if (newNote is not null)
                {
                    AddNoteToList(notes, newNote);
                }
            }

            SetPhraseFlags(notes, moonChart.specialPhrases);
            SetCodaEndFlags(notes, moonChart.notes);

            notes.TrimExcess();
            return notes;
        }

        /// <summary>
        /// Flags the chord that ends each coda. MidReader flags the coda's last note as written, and that note keeps
        /// the flag when it stays on its own tick. When chord snapping moves it into the chord before it, it takes
        /// that chord's flags instead, and the difficulty can leave it out, such as a double kick below Expert+, so
        /// no note would end the coda. The chord it ends up in, or the chord before it when it's left out, is the last
        /// chord at or before its written tick, so that chord takes the flag.
        /// </summary>
        private void SetCodaEndFlags<TNote>(List<TNote> notes, List<MoonNote> moonNotes)
            where TNote : Note<TNote>
        {
            // MidReader flags a coda end only when the song has a coda
            if (_codaTicks.Count == 0)
            {
                return;
            }

            int noteIndex = -1;
            foreach (var moonNote in moonNotes)
            {
                if ((moonNote.flags & MoonNote.Flags.CodaEnd) == 0)
                {
                    continue;
                }

                while (noteIndex + 1 < notes.Count && notes[noteIndex + 1].Tick <= moonNote.tick)
                {
                    noteIndex++;
                }

                if (noteIndex < 0 || ChordHasFlag(notes[noteIndex], NoteFlags.CodaEnd))
                {
                    continue;
                }

                foreach (var chordNote in notes[noteIndex].AllNotes)
                {
                    chordNote.ActivateFlag(NoteFlags.CodaEnd);
                }
            }
        }

        private static bool ChordHasFlag<TNote>(TNote chord, NoteFlags flag)
            where TNote : Note<TNote>
        {
            foreach (var chordNote in chord.AllNotes)
            {
                if ((chordNote.Flags & flag) != 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Flags the notes in star power phrases and solos, and the notes that start and end them. This runs on the
        /// notes as they end up, after chord snapping has moved notes into the chords before them and the difficulty
        /// has left notes out, such as a double kick below Expert+, as Clone Hero does. Flagging the notes as written
        /// would leave a phrase with no start or end note when its first or last note is moved or left out, so its
        /// star power would never be awarded, or its solo would never end.
        /// </summary>
        private void SetPhraseFlags<TNote>(List<TNote> notes, List<MoonPhrase> moonPhrases)
            where TNote : Note<TNote>
        {
            int moonPhraseIndex = 0;
            var currentPhrases = new CurrentPhrases();

            for (int i = 0; i < notes.Count; i++)
            {
                var note = notes[i];
                var previous = i > 0 ? notes[i - 1] : null;
                var next = i + 1 < notes.Count ? notes[i + 1] : null;

                // Keep track of active special phrases, as GetNotes does
                while (moonPhraseIndex < moonPhrases.Count)
                {
                    var moonPhrase = moonPhrases[moonPhraseIndex];
                    if (moonPhrase.tick > note.Tick)
                        break;

                    currentPhrases[moonPhrase.type] = moonPhrase;
                    moonPhraseIndex++;
                }

                var flags = NoteFlags.None;

                // Star power
                if (currentPhrases.TryGetValue(MoonPhrase.Type.Starpower, out var starPower) && IsTickInPhrase(note.Tick, starPower, inclusiveEnd: false))
                {
                    flags |= NoteFlags.StarPower;

                    if (previous == null || !IsTickInPhrase(previous.Tick, starPower, inclusiveEnd: false))
                    {
                        flags |= NoteFlags.StarPowerStart;
                    }

                    if (next == null || !IsTickInPhrase(next.Tick, starPower, inclusiveEnd: false))
                    {
                        flags |= NoteFlags.StarPowerEnd;
                    }
                }

                // Solos
                if (currentPhrases.TryGetValue(MoonPhrase.Type.Solo, out var solo) && IsTickInPhrase(note.Tick, solo, inclusiveEnd: _inclusiveSoloBoundary))
                {
                    flags |= NoteFlags.Solo;

                    if (previous == null || !IsTickInPhrase(previous.Tick, solo, inclusiveEnd: _inclusiveSoloBoundary))
                    {
                        flags |= NoteFlags.SoloStart;
                    }

                    if (next == null || !IsTickInPhrase(next.Tick, solo, inclusiveEnd: _inclusiveSoloBoundary))
                    {
                        flags |= NoteFlags.SoloEnd;
                    }
                }

                if (flags == NoteFlags.None)
                {
                    continue;
                }

                foreach (var chordNote in note.AllNotes)
                {
                    chordNote.ActivateFlag(flags);
                }
            }
        }

        private List<Phrase> GetPhrases(MoonChart moonChart, ValidatePhraseDelegate? validatePhrase = null)
        {
            var phrases = new List<Phrase>(moonChart.specialPhrases.Count);
            foreach (var moonPhrase in moonChart.specialPhrases)
            {
                PhraseType? phraseType = moonPhrase.type switch
                {
                    MoonPhrase.Type.Starpower           => PhraseType.StarPower,
                    MoonPhrase.Type.Solo                => PhraseType.Solo,
                    MoonPhrase.Type.Versus_Player1      => PhraseType.VersusPlayer1,
                    MoonPhrase.Type.Versus_Player2      => PhraseType.VersusPlayer2,
                    MoonPhrase.Type.TremoloLane         => PhraseType.TremoloLane,
                    MoonPhrase.Type.TrillLane           => PhraseType.TrillLane,
                    MoonPhrase.Type.BigRockEnding       => PhraseType.BigRockEnding,
                    MoonPhrase.Type.Coda                => PhraseType.Coda,

                    MoonPhrase.Type.ProDrums_Activation => PhraseType.DrumFill,
                    MoonPhrase.Type.ProDrums_KickLane   => PhraseType.KickLane,

                    MoonPhrase.Type.ProKeys_RangeShift0 => PhraseType.ProKeys_RangeShift0,
                    MoonPhrase.Type.ProKeys_RangeShift1 => PhraseType.ProKeys_RangeShift1,
                    MoonPhrase.Type.ProKeys_RangeShift2 => PhraseType.ProKeys_RangeShift2,
                    MoonPhrase.Type.ProKeys_RangeShift3 => PhraseType.ProKeys_RangeShift3,
                    MoonPhrase.Type.ProKeys_RangeShift4 => PhraseType.ProKeys_RangeShift4,
                    MoonPhrase.Type.ProKeys_RangeShift5 => PhraseType.ProKeys_RangeShift5,

                    MoonPhrase.Type.EliteDrums_DiscoFlip => PhraseType.EliteDrums_DiscoFlip,

                    _ => null
                };

                if (!phraseType.HasValue)
                {
                    continue;
                }

                double time = _moonSong.TickToTime(moonPhrase.tick);
                var newPhrase = new Phrase(phraseType.Value, time, GetLengthInTime(moonPhrase), moonPhrase.tick, moonPhrase.length,
                    moonPhrase.ConvertedFromDrumFill);

                if (validatePhrase == null)
                {
                    phrases.Add(newPhrase);
                    continue;
                }

                var validatedPhrase = validatePhrase(newPhrase, phrases);
                if (validatedPhrase != null)
                {
                    phrases.Add(validatedPhrase);
                }
            }

            return phrases;
        }

        private List<TextEvent> GetTextEvents(MoonChart moonChart)
        {
            var textEvents = new List<TextEvent>(moonChart.events.Count);
            foreach (var moonText in moonChart.events)
            {
                double time = _moonSong.TickToTime(moonText.tick);
                var newText = new TextEvent(moonText.text, time, moonText.tick);
                textEvents.Add(newText);
            }

            return textEvents;
        }

        private NoteFlags GetGeneralFlags(MoonNote moonNote, CurrentPhrases currentPhrases)
        {
            // In most cases, eligibility for trills simply means not being a chord
            // Drums needs its own check to make exceptions for kicks
            static bool DefaultTrillEligibilityCheck(MoonNote moonNote)
            {
                return !moonNote.isChord;
            }

            return GetGeneralFlags(moonNote, currentPhrases, DefaultTrillEligibilityCheck);
        }

        private NoteFlags GetGeneralFlags(MoonNote moonNote, CurrentPhrases currentPhrases, Func<MoonNote,bool> isEligibleForTrill)
        {
            var flags = NoteFlags.None;

            // Star power and solos are flagged by SetPhraseFlags, on the notes as they end up

            // Big Rock Ending
            // End-inclusive: a note charted on the exact tick where the BRE ends is still
            // covered by the BRE lanes and must be suppressed, not treated as a normal note.
            if (currentPhrases.TryGetValue(MoonPhrase.Type.BigRockEnding, out var bigRockEnding) &&
                IsEventInPhrase(moonNote, bigRockEnding, inclusiveEnd: true))
            {
                flags |= NoteFlags.BigRockEnding;
            }

            // Coda End (this one is weird because creating a MoonPhrase from text events seems hard so we set the flag
            // in postproc). When the note snaps or is left out, SetCodaEndFlags flags the chord it ends up in instead
            if ((moonNote.flags & MoonNote.Flags.CodaEnd) != 0)
            {
                flags |= NoteFlags.CodaEnd;
            }

            // Trill and tremolo lanes are handled in the finalPassDelegate, since they're easiest to parse with Notes instead of MoonNotes

            return flags;
        }

        private void AddNoteToList<TNote>(List<TNote> notes, TNote note)
            where TNote : Note<TNote>
        {
            // The parent of all notes on the current tick
            var currentParent = notes.Count > 0 ? notes[^1] : null;
            // Previous parent note (on a different tick)
            var previousParent = notes.Count > 1 ? notes[^2] : null;

            // If we are not a laned note and the previous note is a laned note without a lane end flag
            // add the lane end flag to that previous note
            // if (!note.IsLane && currentParent is { IsLane: true, IsLaneEnd: false })
            // {
            //     currentParent.ActivateFlag(NoteFlags.LaneEnd);
            // }

            // Determine if this is part of a chord
            if (currentParent != null)
            {
                if (note.Tick == currentParent.Tick)
                {
                    // Same chord, assign previous and add as child
                    note.PreviousNote = previousParent;
                    currentParent.AddChildNote(note);
                    return;
                }
                else if (SnapsIntoChord(note.Tick, currentParent.Tick))
                {
                    note.PreviousNote = previousParent;
                    currentParent.SnapNote(note, GetLengthInTime(currentParent.Time, currentParent.Tick, note.TickLength));
                    return;
                }
            }

            // New chord
            previousParent = currentParent;
            currentParent = note;

            // Assign next/previous note references
            if (previousParent is not null)
            {
                previousParent.NextNote = currentParent;
                foreach (var child in previousParent.ChildNotes)
                    child.NextNote = currentParent;

                currentParent.PreviousNote = previousParent;
            }

            notes.Add(note);
        }

        private long GetNoteSnapThreshold(GameMode mode)
        {
            if (_settings.NoteSnapThreshold > ParseSettings.SETTING_DEFAULT)
            {
                return _settings.NoteSnapThreshold;
            }

            // Rock Band snaps no drum notes
            bool isDrums = mode is GameMode.FourLaneDrums or GameMode.FiveLaneDrums or GameMode.EliteDrums;
            return _snapsNotesByDefault && !isDrums ? DEFAULT_NOTE_SNAP_THRESHOLD : 0;
        }

        /// <summary>
        /// Whether a note at the given tick snaps into the chord at an earlier tick.
        /// </summary>
        private bool SnapsIntoChord(uint tick, uint chordTick)
        {
            return tick != chordTick && tick - chordTick <= _maxSnapDistance;
        }

        private double GetLengthInTime(double startTime, uint tick, uint tickLength)
        {
            return _moonSong.TickToTime(tick + tickLength) - startTime;
        }

        private double GetLengthInTime(MoonNote note)
        {
            double time = _moonSong.TickToTime(note.tick);
            return GetLengthInTime(time, note.tick, note.length);
        }

        private double GetLengthInTime(MoonPhrase phrase)
        {
            double time = _moonSong.TickToTime(phrase.tick);
            return GetLengthInTime(time, phrase.tick, phrase.length);
        }

        private double GetLengthInTime(MoonAnimation animation)
        {
            double time = _moonSong.TickToTime(animation.tick);
            return GetLengthInTime(time, animation.tick, animation.length);
        }

        private double FindCodaTime()
        {
            // Work backwards since the coda event should be very near the end
            for (int i = _moonSong.events.Count - 1; i >= 0; i--)
            {
                if (_moonSong.events[i].text != MidIOHelper.CODA_START)
                {
                    continue;
                }

                return _moonSong.TickToTime(_moonSong.events[i].tick);
            }

            // Didn't find one, so set it to MaxValue
            return double.MaxValue;
        }

        private List<(uint,uint)> GetCodaTicks()
        {
            return MidReader.GetCodaRanges(_moonSong);
        }

        private static bool IsEventInPhrase(MoonObject songObj, MoonPhrase phrase,
            bool inclusiveEnd = false)
        {
            if (songObj == null || phrase == null)
            {
                YargLogger.Assert(songObj != null, "Null event received");
                YargLogger.Assert(phrase != null, "Null phrase received");
                return false;
            }

            return IsTickInPhrase(songObj.tick, phrase, inclusiveEnd);
        }

        private static bool IsTickInPhrase(uint tick, MoonPhrase phrase, bool inclusiveEnd)
        {
            // Ensure 0-length phrases still take effect
            // (e.g. the SP phrases at the end of ExileLord - Hellidox)
            if (phrase.length == 0)
                return tick == phrase.tick;

            return inclusiveEnd
                ? phrase.tick <= tick && tick <= (phrase.tick + phrase.length)
                : phrase.tick <= tick && tick <  (phrase.tick + phrase.length);
        }

        // REMOVED: IsNoteClosestToEndOfPhrase
        // Removal date: 2026-04-14
        // This method worked around the exclusive end boundary in IsEventInPhrase() using
        // distance-based logic to find notes closest to phrase ends. It had zero callers
        // in YARG.Core or the Unity project. The root cause is now fixed by the inclusiveEnd
        // parameter on IsEventInPhrase(). Restore from git history if needed.

        private MoonChart GetMoonChart(Instrument instrument, Difficulty difficulty)
        {
            var moonInstrument = YargInstrumentToMoonInstrument(instrument);
            var moonDifficulty = YargDifficultyToMoonDifficulty(difficulty);
            return _moonSong.GetChart(moonInstrument, moonDifficulty);
        }

        private static MoonChart.GameMode YargGameModeToMoonGameMode(GameMode mode) => mode switch
        {
            GameMode.FiveFretGuitar => MoonChart.GameMode.Guitar,
            GameMode.SixFretGuitar => MoonChart.GameMode.GHLGuitar,

            GameMode.FourLaneDrums => MoonChart.GameMode.Drums,
            GameMode.FiveLaneDrums => MoonChart.GameMode.Drums,
            GameMode.EliteDrums => MoonChart.GameMode.EliteDrums,

            GameMode.ProGuitar => MoonChart.GameMode.ProGuitar,
            GameMode.ProKeys => MoonChart.GameMode.ProKeys,

            GameMode.Vocals or GameMode.PartyVocals => MoonChart.GameMode.Vocals,

            _ => throw new NotImplementedException($"Unhandled game mode {mode}!")
        };

        private static MoonSong.MoonInstrument YargInstrumentToMoonInstrument(Instrument instrument) => instrument switch
        {
            Instrument.FiveFretGuitar     => MoonSong.MoonInstrument.Guitar,
            Instrument.FiveFretCoopGuitar => MoonSong.MoonInstrument.GuitarCoop,
            Instrument.FiveFretBass       => MoonSong.MoonInstrument.Bass,
            Instrument.FiveFretRhythm     => MoonSong.MoonInstrument.Rhythm,
            Instrument.Keys               => MoonSong.MoonInstrument.Keys,

            Instrument.SixFretGuitar     => MoonSong.MoonInstrument.GHLiveGuitar,
            Instrument.SixFretCoopGuitar => MoonSong.MoonInstrument.GHLiveCoop,
            Instrument.SixFretBass       => MoonSong.MoonInstrument.GHLiveBass,
            Instrument.SixFretRhythm     => MoonSong.MoonInstrument.GHLiveRhythm,
            Instrument.SixLaneKeys       => MoonSong.MoonInstrument.GHLiveKeys,

            Instrument.FourLaneDrums or
            Instrument.FiveLaneDrums or
            Instrument.ProDrums => MoonSong.MoonInstrument.Drums,
            Instrument.EliteDrums => MoonSong.MoonInstrument.EliteDrums,

            Instrument.ProGuitar_17Fret => MoonSong.MoonInstrument.ProGuitar_17Fret,
            Instrument.ProGuitar_22Fret => MoonSong.MoonInstrument.ProGuitar_22Fret,
            Instrument.ProBass_17Fret   => MoonSong.MoonInstrument.ProBass_17Fret,
            Instrument.ProBass_22Fret   => MoonSong.MoonInstrument.ProBass_22Fret,

            Instrument.ProKeys => MoonSong.MoonInstrument.ProKeys,

            // Vocals and harmony need to be handled specially
            // Instrument.Vocals  => MoonSong.MoonInstrument.Vocals,
            // Instrument.Harmony => MoonSong.MoonInstrument.Harmony1,

            _ => throw new NotImplementedException($"Unhandled instrument {instrument}!")
        };

        private static MoonSong.Difficulty YargDifficultyToMoonDifficulty(Difficulty difficulty) => difficulty switch
        {
            Difficulty.Beginner or
            Difficulty.Easy       => MoonSong.Difficulty.Easy,
            Difficulty.Medium     => MoonSong.Difficulty.Medium,
            Difficulty.Hard       => MoonSong.Difficulty.Hard,
            Difficulty.Expert or
            Difficulty.ExpertPlus => MoonSong.Difficulty.Expert,
            _ => throw new InvalidOperationException($"Invalid difficulty {difficulty}!")
        };

        private static List<TNote> GetNotesInLanePhrase<TNote>(List<Phrase> phrases, int phraseIndex, List<TNote> allNotes, int startingIndex, out int nextIndex, bool lanesCanOverlap) where TNote : Note<TNote>
        {
            var phrase = phrases[phraseIndex];

            var conterminousNextLaneExists = false;
            // Find the next lane phrase, if any. If it exists and its start tick is the same as this phrase's end tick, then we'll treat this phrase as
            // end-tick-exclusive to give the subsequent lane ownership of any note on that tick
            for (var i = phraseIndex; i < phrases.Count; i++)
            {
                var laterPhrase = phrases[i];

                if (laterPhrase.Tick > phrase.TickEnd)
                {
                    // We've moved on to phrases that don't abut this one; there is no conterminous next lane
                    break;
                }

                if (laterPhrase.Tick == phrase.TickEnd && laterPhrase.Type is PhraseType.TremoloLane or PhraseType.TrillLane)
                {
                    conterminousNextLaneExists = true;
                    break;
                }
            }


            List<TNote> notesInPhrase = new();

            nextIndex = startingIndex;

            for (var i = startingIndex; i < allNotes.Count; i++)
            {
                var note = allNotes[i];

                if (note.Tick < phrase.Tick)
                {
                    continue;
                }

                if (conterminousNextLaneExists && note.Tick == phrase.TickEnd)
                {
                    // If there's a conterminous next lane, then this lane phrase excludes its last tick and gives it to that subsequent phrase instead
                    break;
                }

                if (note.Tick > phrase.TickEnd)
                {
                    break;
                }

                if (!lanesCanOverlap)
                {
                    // This is where the next GetNotesInPhrase call will start iterating from
                    // If lanes are strictly nonoverlapping, then we can start iterating from where we left off with this lane
                    // If lanes can overlap (e.g. kick lanes vs. hand lanes on drums), then we have to double back and recheck the notes, so don't set the nextIndex
                    nextIndex = i + 1;
                }

                notesInPhrase.Add(note);
            }

            return notesInPhrase;
        }
    }
}