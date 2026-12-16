using MoonscraperChartEditor.Song;
using MoonscraperChartEditor.Song.IO;
using NUnit.Framework;
using YARG.Core;
using YARG.Core.Chart;

namespace YARG.Core.UnitTests.Parsing
{
    using static MoonSongLoaderTests;

    public class MoonSongLoaderTests_NoteSnapping
    {
        private static List<GuitarNote> LoadExpertGuitar(MoonSong song, long snapThreshold)
        {
            var settings = ParseSettings.Default;
            settings.NoteSnapThreshold = snapThreshold;

            return new MoonSongLoader(song, settings)
                .LoadGuitarTrack(Instrument.FiveFretGuitar)
                .GetDifficulty(Difficulty.Expert).Notes;
        }

        private static MoonSong CreateSongWithNotes(params (uint tick, MoonNote.GuitarFret fret, uint length)[] notes)
        {
            var song = CreateSong();
            song.hopoThreshold = 65;

            var chart = song.GetChart(MoonSong.MoonInstrument.Guitar, MoonSong.Difficulty.Expert);
            foreach (var (tick, fret, length) in notes)
            {
                chart.Insert(new MoonNote(tick, (int) fret, length));
            }

            return song;
        }

        [Test]
        public void NotesLessThanThresholdAfterChord_SnapIntoIt()
        {
            var song = CreateSongWithNotes(
                (100, MoonNote.GuitarFret.Green, 0),
                (105, MoonNote.GuitarFret.Red, 0),
                (109, MoonNote.GuitarFret.Yellow, 0),
                (110, MoonNote.GuitarFret.Blue, 0));

            var notes = LoadExpertGuitar(song, 10);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notes, Has.Count.EqualTo(2));
                Assert.That(notes[0].Tick, Is.EqualTo(100));
                Assert.That(notes[0].NoteMask, Is.EqualTo(0b0111), "Green, red and yellow should form a chord");
                Assert.That(notes[0].ChildNotes.Select(note => note.Tick), Is.All.EqualTo(100));
                Assert.That(notes[1].Tick, Is.EqualTo(110), "A note at the threshold should not snap");
            }
        }

        [Test]
        public void SnappedNote_TakesTheChordsNoteTypeAndKeepsItsOwnLength()
        {
            // The green at 100 is a HOPO, 50 ticks after the yellow
            var song = CreateSongWithNotes(
                (50, MoonNote.GuitarFret.Yellow, 0),
                (100, MoonNote.GuitarFret.Green, 0),
                (101, MoonNote.GuitarFret.Red, 192));

            var notes = LoadExpertGuitar(song, 2);
            var red = notes[1].ChildNotes.Single();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notes, Has.Count.EqualTo(2));
                Assert.That(red.Tick, Is.EqualTo(100));
                Assert.That(red.Type, Is.EqualTo(GuitarNoteType.Hopo));
                Assert.That(notes[1].TickLength, Is.EqualTo(0));
                Assert.That(red.TickLength, Is.EqualTo(192));
                Assert.That(red.TimeLength, Is.EqualTo(SECONDS(1)).Within(0.0001));
                Assert.That(notes[1].IsDisjoint, Is.True, "A chord whose sustains end apart should be disjoint");
                Assert.That(red.IsDisjoint, Is.True);
            }
        }

        [Test]
        public void SnappedNoteOnAFretOfTheChord_KeepsTheLongerNote()
        {
            var song = CreateSongWithNotes(
                (0, MoonNote.GuitarFret.Green, 0),
                (5, MoonNote.GuitarFret.Green, 192));

            var notes = LoadExpertGuitar(song, 10);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notes, Has.Count.EqualTo(1));
                Assert.That(notes[0].ChildNotes, Is.Empty);
                Assert.That(notes[0].TickLength, Is.EqualTo(192));
                Assert.That(notes[0].TimeLength, Is.EqualTo(SECONDS(1)).Within(0.0001));
            }
        }

        private static List<DrumNote> LoadProDrums(MoonSong song, long snapThreshold,
            Difficulty difficulty = Difficulty.Expert)
        {
            var settings = ParseSettings.Default;
            settings.NoteSnapThreshold = snapThreshold;
            settings.DrumsType = DrumsType.FourLane;

            return new MoonSongLoader(song, settings)
                .LoadDrumsTrack(Instrument.ProDrums, null)
                .GetDifficulty(difficulty).Notes;
        }

        // Adds the notes in the order given, as the .chart reader does, so two notes of one pad can share a tick
        private static MoonSong CreateSongWithDrumNotes(
            params (uint tick, MoonNote.DrumPad pad, uint length, MoonNote.Flags flags)[] notes)
        {
            var song = CreateSong();
            var chart = song.GetChart(MoonSong.MoonInstrument.Drums, MoonSong.Difficulty.Expert);
            foreach (var (tick, pad, length, flags) in notes)
            {
                MoonObjectHelper.PushNote(new MoonNote(tick, (int) pad, length, flags), chart.notes);
            }

            return song;
        }

        private static List<(uint tick, int pad, bool isDoubleKick)> GetDrumNotes(List<DrumNote> chords)
        {
            var notes = new List<(uint tick, int pad, bool isDoubleKick)>();
            foreach (var chord in chords)
            {
                foreach (var note in chord.AllNotes)
                {
                    notes.Add((note.Tick, note.Pad, note.IsDoubleKick));
                }
            }

            return notes;
        }

        [Test]
        public void SnappedDrumNoteOnAColorTheChordHas_TakesThatNote()
        {
            // A yellow cymbal, then an accented yellow tom 1 tick later
            var song = CreateSong();
            var chart = song.GetChart(MoonSong.MoonInstrument.Drums, MoonSong.Difficulty.Expert);
            chart.Insert(new MoonNote(100, (int) MoonNote.DrumPad.Yellow, 0, MoonNote.Flags.ProDrums_Cymbal));
            chart.Insert(new MoonNote(101, (int) MoonNote.DrumPad.Yellow, 0, MoonNote.Flags.ProDrums_Accent));

            var notes = LoadProDrums(song, 2);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notes, Has.Count.EqualTo(1));
                Assert.That(notes[0].ChildNotes, Is.Empty);
                Assert.That(notes[0].Pad, Is.EqualTo((int) FourLaneDrumPad.YellowCymbal));
                Assert.That(notes[0].Type, Is.EqualTo(DrumNoteType.Neutral));
            }
        }

        [Test]
        public void SnappedRedDrumNote_TakesTheDiscoFlipOfTheChordsYellowNote()
        {
            // A disco flip starts on the red's written tick, after the yellow cymbal it snaps to
            var song = CreateSong();
            var chart = song.GetChart(MoonSong.MoonInstrument.Drums, MoonSong.Difficulty.Expert);
            chart.Insert(new MoonNote(100, (int) MoonNote.DrumPad.Yellow, 0, MoonNote.Flags.ProDrums_Cymbal));
            chart.Insert(new MoonNote(101, (int) MoonNote.DrumPad.Red));
            chart.Add(new MoonText("mix 3 drums0d", 101));

            var notes = LoadProDrums(song, 2);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notes, Has.Count.EqualTo(1));
                Assert.That(notes[0].Pad, Is.EqualTo((int) FourLaneDrumPad.YellowCymbal));
                Assert.That(notes[0].ChildNotes.Select(note => (note.Tick, note.Pad)),
                    Is.EqualTo(new[] { (100u, (int) FourLaneDrumPad.RedDrum) }));
            }
        }

        [TestCase(Difficulty.Expert)]
        [TestCase(Difficulty.ExpertPlus)]
        public void SnappedDoubleKick_TakesTheChordsKick(Difficulty difficulty)
        {
            var song = CreateSongWithDrumNotes(
                (100, MoonNote.DrumPad.Kick, 0, MoonNote.Flags.None),
                (101, MoonNote.DrumPad.Kick, 192, MoonNote.Flags.DoubleKick));

            var notes = GetDrumNotes(LoadProDrums(song, 2, difficulty));

            Assert.That(notes, Is.EqualTo(new[] { (100u, (int) FourLaneDrumPad.Kick, false) }));
        }

        [TestCase(Difficulty.Expert)]
        [TestCase(Difficulty.ExpertPlus)]
        public void SnappedKick_TakesTheChordsDoubleKick(Difficulty difficulty)
        {
            var song = CreateSongWithDrumNotes(
                (100, MoonNote.DrumPad.Kick, 0, MoonNote.Flags.DoubleKick),
                (101, MoonNote.DrumPad.Kick, 192, MoonNote.Flags.None));

            var notes = GetDrumNotes(LoadProDrums(song, 2, difficulty));

            // Below Expert+, the chord's kick is a double kick, so the chord has no kick
            var expected = difficulty == Difficulty.ExpertPlus
                ? new[] { (100u, (int) FourLaneDrumPad.Kick, true) }
                : Array.Empty<(uint, int, bool)>();
            Assert.That(notes, Is.EqualTo(expected));
        }

        [TestCase(Difficulty.Expert)]
        [TestCase(Difficulty.ExpertPlus)]
        public void SnappedDrumNote_JoinsAChordOfADoubleKickAlone(Difficulty difficulty)
        {
            var song = CreateSongWithDrumNotes(
                (100, MoonNote.DrumPad.Kick, 0, MoonNote.Flags.DoubleKick),
                (101, MoonNote.DrumPad.Red, 0, MoonNote.Flags.None));

            var notes = GetDrumNotes(LoadProDrums(song, 2, difficulty));

            var expected = difficulty == Difficulty.ExpertPlus
                ? new[] { (100u, (int) FourLaneDrumPad.Kick, true), (100u, (int) FourLaneDrumPad.RedDrum, false) }
                : new[] { (100u, (int) FourLaneDrumPad.RedDrum, false) };
            Assert.That(notes, Is.EqualTo(expected));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SnappedKick_JoinsTheKickOfAChordWithAKickAndADoubleKick(bool doubleKickFirst)
        {
            var kick = (100u, MoonNote.DrumPad.Kick, 0u, MoonNote.Flags.None);
            var doubleKick = (100u, MoonNote.DrumPad.Kick, 0u, MoonNote.Flags.DoubleKick);
            var song = CreateSongWithDrumNotes(
                doubleKickFirst ? doubleKick : kick,
                doubleKickFirst ? kick : doubleKick,
                (101, MoonNote.DrumPad.Kick, 192, MoonNote.Flags.None));

            var notes = GetDrumNotes(LoadProDrums(song, 2));

            Assert.That(notes, Is.EqualTo(new[] { (100u, (int) FourLaneDrumPad.Kick, false) }));
        }

        private const NoteFlags PHRASE_FLAGS = NoteFlags.StarPower | NoteFlags.StarPowerStart | NoteFlags.StarPowerEnd
            | NoteFlags.Solo | NoteFlags.SoloStart | NoteFlags.SoloEnd;

        private static (NoteFlags inPhrase, NoteFlags start, NoteFlags end) GetFlagsOf(PhraseType phraseType)
        {
            return phraseType switch
            {
                PhraseType.StarPower => (NoteFlags.StarPower, NoteFlags.StarPowerStart, NoteFlags.StarPowerEnd),
                PhraseType.Solo      => (NoteFlags.Solo, NoteFlags.SoloStart, NoteFlags.SoloEnd),
                _ => throw new ArgumentOutOfRangeException(nameof(phraseType)),
            };
        }

        private static void AddPhrase(MoonSong song, MoonSong.MoonInstrument instrument, uint tick, uint length,
            PhraseType phraseType)
        {
            var moonPhraseType = phraseType switch
            {
                PhraseType.StarPower => MoonPhrase.Type.Starpower,
                PhraseType.Solo      => MoonPhrase.Type.Solo,
                _ => throw new ArgumentOutOfRangeException(nameof(phraseType)),
            };
            song.GetChart(instrument, MoonSong.Difficulty.Expert).Add(new MoonPhrase(tick, length, moonPhraseType));
        }

        // Each note's tick and its star power and solo flags, chord by chord
        private static List<(uint tick, NoteFlags flags)> GetPhraseFlags<TNote>(List<TNote> chords)
            where TNote : Note<TNote>
        {
            var flags = new List<(uint tick, NoteFlags flags)>();
            foreach (var chord in chords)
            {
                foreach (var note in chord.AllNotes)
                {
                    flags.Add((note.Tick, note.Flags & PHRASE_FLAGS));
                }
            }

            return flags;
        }

        [TestCase(PhraseType.StarPower)]
        [TestCase(PhraseType.Solo)]
        public void PhraseWhoseLastNoteSnaps_EndsOnTheChordItSnapsInto(PhraseType phraseType)
        {
            // The phrase's last note, the red at 105, snaps into the green at 100
            var song = CreateSongWithNotes(
                (0, MoonNote.GuitarFret.Green, 0),
                (100, MoonNote.GuitarFret.Green, 0),
                (105, MoonNote.GuitarFret.Red, 0),
                (200, MoonNote.GuitarFret.Green, 0));
            AddPhrase(song, MoonSong.MoonInstrument.Guitar, 0, 192, phraseType);

            var notes = LoadExpertGuitar(song, 10);

            var (inPhrase, start, end) = GetFlagsOf(phraseType);
            Assert.That(GetPhraseFlags(notes), Is.EqualTo(new[]
            {
                (0u, inPhrase | start),
                (100u, inPhrase | end),
                (100u, inPhrase | end),
                (200u, NoteFlags.None),
            }));
        }

        [TestCase(PhraseType.StarPower)]
        [TestCase(PhraseType.Solo)]
        public void PhraseWhoseFirstNoteSnapsOutOfIt_StartsOnItsNextNote(PhraseType phraseType)
        {
            // The phrase's first note, the red at 105, snaps into the green at 100, before the phrase starts
            var song = CreateSongWithNotes(
                (100, MoonNote.GuitarFret.Green, 0),
                (105, MoonNote.GuitarFret.Red, 0),
                (200, MoonNote.GuitarFret.Green, 0),
                (300, MoonNote.GuitarFret.Green, 0));
            AddPhrase(song, MoonSong.MoonInstrument.Guitar, 102, 198, phraseType);

            var notes = LoadExpertGuitar(song, 10);

            var (inPhrase, start, end) = GetFlagsOf(phraseType);
            Assert.That(GetPhraseFlags(notes), Is.EqualTo(new[]
            {
                (100u, NoteFlags.None),
                (100u, NoteFlags.None),
                (200u, inPhrase | start | end),
                (300u, NoteFlags.None),
            }));
        }

        [TestCase(Difficulty.Expert, PhraseType.StarPower)]
        [TestCase(Difficulty.Expert, PhraseType.Solo)]
        [TestCase(Difficulty.ExpertPlus, PhraseType.StarPower)]
        public void PhraseWithADoubleKickAloneAtEachEdge_StartsAndEndsOnTheDifficultysNotes(Difficulty difficulty,
            PhraseType phraseType)
        {
            var song = CreateSongWithDrumNotes(
                (100, MoonNote.DrumPad.Kick, 0, MoonNote.Flags.DoubleKick),
                (200, MoonNote.DrumPad.Red, 0, MoonNote.Flags.None),
                (300, MoonNote.DrumPad.Red, 0, MoonNote.Flags.None),
                (400, MoonNote.DrumPad.Kick, 0, MoonNote.Flags.DoubleKick),
                (500, MoonNote.DrumPad.Red, 0, MoonNote.Flags.None));
            AddPhrase(song, MoonSong.MoonInstrument.Drums, 100, 301, phraseType);

            var notes = LoadProDrums(song, 0, difficulty);

            // Below Expert+, the double kicks are left out, so the reds start and end the phrase
            var (inPhrase, start, end) = GetFlagsOf(phraseType);
            var expected = difficulty == Difficulty.ExpertPlus
                ? new[]
                {
                    (100u, inPhrase | start),
                    (200u, inPhrase),
                    (300u, inPhrase),
                    (400u, inPhrase | end),
                    (500u, NoteFlags.None),
                }
                : new[]
                {
                    (200u, inPhrase | start),
                    (300u, inPhrase | end),
                    (500u, NoteFlags.None),
                };
            Assert.That(GetPhraseFlags(notes), Is.EqualTo(expected));
        }

        [TestCase(Difficulty.Expert)]
        [TestCase(Difficulty.ExpertPlus)]
        public void DrumNoteSnappedIntoADoubleKick_IsInThePhrasesOfTheChordsTick(Difficulty difficulty)
        {
            // The red at 101 snaps into the double kick at 100, before the phrase starts
            var song = CreateSongWithDrumNotes(
                (100, MoonNote.DrumPad.Kick, 0, MoonNote.Flags.DoubleKick),
                (101, MoonNote.DrumPad.Red, 0, MoonNote.Flags.None),
                (200, MoonNote.DrumPad.Red, 0, MoonNote.Flags.None));
            AddPhrase(song, MoonSong.MoonInstrument.Drums, 101, 199, PhraseType.StarPower);

            var notes = LoadProDrums(song, 2, difficulty);

            const NoteFlags phrase = NoteFlags.StarPower | NoteFlags.StarPowerStart | NoteFlags.StarPowerEnd;
            var expected = difficulty == Difficulty.ExpertPlus
                ? new[] { (100u, NoteFlags.None), (100u, NoteFlags.None), (200u, phrase) }
                : new[] { (100u, NoteFlags.None), (200u, phrase) };
            Assert.That(GetPhraseFlags(notes), Is.EqualTo(expected));
        }

        [TestCase(Difficulty.Expert)]
        [TestCase(Difficulty.ExpertPlus)]
        public void KickAndDoubleKickOnOneTick_ReadAsWithoutSnapping(Difficulty difficulty)
        {
            static MoonSong Create() => CreateSongWithDrumNotes(
                (100, MoonNote.DrumPad.Kick, 0, MoonNote.Flags.None),
                (100, MoonNote.DrumPad.Kick, 480, MoonNote.Flags.DoubleKick));

            var snapped = GetDrumNotes(LoadProDrums(Create(), 2, difficulty));
            var unsnapped = GetDrumNotes(LoadProDrums(Create(), 0, difficulty));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(unsnapped, Is.Not.Empty);
                Assert.That(snapped, Is.EqualTo(unsnapped));
            }
        }

        private static List<ProKeysNote> LoadExpertProKeys(MoonSong song, long snapThreshold)
        {
            var settings = ParseSettings.Default;
            settings.NoteSnapThreshold = snapThreshold;

            return new MoonSongLoader(song, settings)
                .LoadProKeysTrack(Instrument.ProKeys)
                .GetDifficulty(Difficulty.Expert).Notes;
        }

        private static MoonSong CreateSongWithProKeysNotes(uint glissandoTick, uint glissandoLength,
            params (uint tick, int key, uint length)[] notes)
        {
            var song = CreateSong();
            var chart = song.GetChart(MoonSong.MoonInstrument.ProKeys, MoonSong.Difficulty.Expert);
            foreach (var (tick, key, length) in notes)
            {
                chart.Insert(new MoonNote(tick, key, length));
            }

            chart.Add(new MoonPhrase(glissandoTick, glissandoLength, MoonPhrase.Type.ProKeys_Glissando));
            return song;
        }

        // Each note's tick, key, length and glissando flags, chord by chord
        private static List<(uint tick, int key, uint length, ProKeysNoteFlags flags)> GetGlissandoNotes(
            List<ProKeysNote> chords)
        {
            var notes = new List<(uint tick, int key, uint length, ProKeysNoteFlags flags)>();
            foreach (var chord in chords)
            {
                foreach (var note in chord.AllNotes)
                {
                    notes.Add((note.Tick, note.Key, note.TickLength, note.ProKeysFlags));
                }
            }

            return notes;
        }

        [TestCase(1)]
        [TestCase(0)]
        public void GlissandoWhoseLastNoteSnaps_EndsOnTheChordItSnapsInto(int snappedKey)
        {
            // The glissando's last note, at 105, snaps into the chord at 100, on another key or on the chord's own
            var song = CreateSongWithProKeysNotes(0, 150,
                (0, 2, 0),
                (100, 0, 0),
                (105, snappedKey, 192),
                (300, 3, 0));

            var notes = LoadExpertProKeys(song, 10);

            const ProKeysNoteFlags glissando = ProKeysNoteFlags.Glissando;
            var expected = new List<(uint, int, uint, ProKeysNoteFlags)>
            {
                (0, 2, 0, glissando | ProKeysNoteFlags.GlissandoStart),
                (100, 0, 0, glissando | ProKeysNoteFlags.GlissandoEnd),
            };
            if (snappedKey != 0)
            {
                expected.Add((100, snappedKey, 0, glissando | ProKeysNoteFlags.GlissandoEnd));
            }
            expected.Add((300, 3, 0, ProKeysNoteFlags.None));

            Assert.That(GetGlissandoNotes(notes), Is.EqualTo(expected));
        }

        [Test]
        public void GlissandoWhoseFirstNoteSnapsOutOfIt_StartsOnItsNextNoteAndTheSnappedNoteKeepsItsSustain()
        {
            // The glissando's first note, at 105, snaps into the chord at 100, before the glissando starts
            var song = CreateSongWithProKeysNotes(102, 148,
                (100, 0, 0),
                (105, 1, 192),
                (200, 2, 0),
                (300, 3, 0));

            var notes = LoadExpertProKeys(song, 10);

            Assert.That(GetGlissandoNotes(notes), Is.EqualTo(new[]
            {
                (100u, 0, 0u, ProKeysNoteFlags.None),
                (100u, 1, 192u, ProKeysNoteFlags.None),
                (200u, 2, 0u, ProKeysNoteFlags.Glissando | ProKeysNoteFlags.GlissandoStart | ProKeysNoteFlags.GlissandoEnd),
                (300u, 3, 0u, ProKeysNoteFlags.None),
            }));
        }

        // Each note's tick and whether it ends the coda, chord by chord
        private static List<(uint tick, bool isCodaEnd)> GetCodaEnds<TNote>(List<TNote> chords)
            where TNote : Note<TNote>
        {
            var notes = new List<(uint tick, bool isCodaEnd)>();
            foreach (var chord in chords)
            {
                foreach (var note in chord.AllNotes)
                {
                    notes.Add((note.Tick, note.IsCodaEnd));
                }
            }

            return notes;
        }

        [Test]
        public void CodaWhoseLastNoteSnaps_EndsOnTheChordItSnapsInto()
        {
            // The coda's last note, the red at 105, which MidReader flags as the coda's end, snaps into the green at 100
            var song = CreateSong();
            song.InsertText(new MoonText(MidIOHelper.CODA_START, 50));
            var chart = song.GetChart(MoonSong.MoonInstrument.Guitar, MoonSong.Difficulty.Expert);
            chart.Insert(new MoonNote(0, (int) MoonNote.GuitarFret.Green));
            chart.Insert(new MoonNote(100, (int) MoonNote.GuitarFret.Green));
            chart.Insert(new MoonNote(105, (int) MoonNote.GuitarFret.Red, 0, MoonNote.Flags.CodaEnd));

            var notes = LoadExpertGuitar(song, 10);

            Assert.That(GetCodaEnds(notes), Is.EqualTo(new[] { (0u, false), (100u, true), (100u, true) }));
        }

        [TestCase(Difficulty.Expert)]
        [TestCase(Difficulty.ExpertPlus)]
        public void CodaWhoseLastNoteIsADoubleKickAlone_EndsOnTheDifficultysLastNote(Difficulty difficulty)
        {
            var song = CreateSongWithDrumNotes(
                (0, MoonNote.DrumPad.Red, 0, MoonNote.Flags.None),
                (100, MoonNote.DrumPad.Red, 0, MoonNote.Flags.None),
                (200, MoonNote.DrumPad.Kick, 0, MoonNote.Flags.DoubleKick | MoonNote.Flags.CodaEnd));
            song.InsertText(new MoonText(MidIOHelper.CODA_START, 50));

            var notes = LoadProDrums(song, 0, difficulty);

            // Below Expert+, the double kick is left out, so the red before it ends the coda
            var expected = difficulty == Difficulty.ExpertPlus
                ? new[] { (0u, false), (100u, false), (200u, true) }
                : new[] { (0u, false), (100u, true) };
            Assert.That(GetCodaEnds(notes), Is.EqualTo(expected));
        }
    }
}
