using MoonscraperChartEditor.Song;
using MoonscraperChartEditor.Song.IO;
using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Extensions;
using YARG.Core.Song;
using YARG.Core.Song.Cache;
using YARG.Core.Venue;
using ChartFormat = YARG.Core.Song.ChartFormat;

namespace YARG.Core.UnitTests.Song;

public class IniEntryTests
{
    [TestCase("2008-10-07", 2008, 10, 7)]
    [TestCase("2008-10", 2008, 10, 1)]
    public void CreateIniEntry_ParsesReleaseDate(string value, int year, int month, int day)
    {
        const string songName = "testsong";
        string root = CreateTempDirectory();
        try
        {
            var ini = $"{CreateBasicIni()}\ndate_released = {value}\n";
            var entry = CreateIniEntry(root, songName, ini);

            Assert.That(entry.ReleaseDate, Is.EqualTo(new DateTime(year, month, day)));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [TestCase("10/07/2008")]
    [TestCase("2008-13")]
    [TestCase("not-a-date")]
    public void CreateIniEntry_IgnoresInvalidReleaseDate(string value)
    {
        const string songName = "testsong";
        string root = CreateTempDirectory();
        try
        {
            var ini = $"{CreateBasicIni()}\ndate_released = {value}\n";
            var entry = CreateIniEntry(root, songName, ini);

            Assert.That(entry.ReleaseDate, Is.Null);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Test]
    public void CreateIniEntry_IgnoresUnsupportedReleasedDateAlias()
    {
        const string songName = "testsong";
        string root = CreateTempDirectory();
        try
        {
            var ini = $"{CreateBasicIni()}\nreleased_date = 2008-10-07\n";
            var entry = CreateIniEntry(root, songName, ini);

            Assert.That(entry.ReleaseDate, Is.Null);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [TestCase(VocalGender.Female, 0)]
    [TestCase(VocalGender.Male, 1)]
    [TestCase(VocalGender.Nonbinary, 2)]
    [TestCase(VocalGender.Other, 3)]
    [TestCase(VocalGender.Unspecified, 4)]
    public void VocalGender_UsesDocumentedNumericValue(VocalGender gender, int expected)
    {
        Assert.That((int) gender, Is.EqualTo(expected));
    }

    [TestCase(0, VocalGender.Female)]
    [TestCase(1, VocalGender.Male)]
    [TestCase(2, VocalGender.Nonbinary)]
    [TestCase(3, VocalGender.Other)]
    [TestCase(4, VocalGender.Unspecified)]
    public void CreateIniEntry_MapsNumericVocalGender(int iniValue, VocalGender expected)
    {
        const string songName = "testsong";
        string root = CreateTempDirectory();
        try
        {
            var ini = $"{CreateBasicIni()}\nvocal_gender = {iniValue}\n";
            var entry = CreateIniEntry(root, songName, ini);

            Assert.That(entry.VocalGender, Is.EqualTo(expected));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Test]
    public void LoadChart_ChartDefaultHopoThresholdIs65TicksAtResolution192()
    {
        string root = CreateTempDirectory();
        try
        {
            // 128 * 65 / 192 = 43 ticks
            var entry = CreateChartEntry(root, CreateBasicIni(), 128,
                "0 = N 0 0", "43 = N 1 0", "1000 = N 0 0", "1044 = N 1 0");

            Assert.That(LoadExpertGuitar(entry).Select(note => note.Type),
                Is.EqualTo(new[] { GuitarNoteType.Strum, GuitarNoteType.Hopo, GuitarNoteType.Strum, GuitarNoteType.Strum }));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Test]
    public void LoadChart_MidHopoFrequencyIsTheHopoThreshold()
    {
        string root = CreateTempDirectory();
        try
        {
            var ini = $"{CreateBasicIni()}\nhopo_frequency = 100\n";
            var entry = CreateMidEntry(root, ini, 480, (0, 0, 0), (100, 0, 1), (960, 0, 0), (1061, 0, 1));

            Assert.That(LoadExpertGuitar(entry).Select(note => note.Type),
                Is.EqualTo(new[] { GuitarNoteType.Strum, GuitarNoteType.Hopo, GuitarNoteType.Strum, GuitarNoteType.Strum }));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [TestCase(0)]
    [TestCase(6)]
    [TestCase(-1)]
    public void LoadChart_IgnoresHopofreq(int hopofreq)
    {
        string root = CreateTempDirectory();
        try
        {
            var ini = $"{CreateBasicIni()}\nhopofreq = {hopofreq}\n";
            var entry = CreateChartEntry(root, ini, 192, "0 = N 0 0", "40 = N 1 0");

            Assert.That(LoadExpertGuitar(entry).Select(note => note.Type),
                Is.EqualTo(new[] { GuitarNoteType.Strum, GuitarNoteType.Hopo }));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Test]
    public void LoadChart_MidDefaultSustainCutoffIsAThirdOfABeatPlusOneTick()
    {
        string root = CreateTempDirectory();
        try
        {
            var entry = CreateMidEntry(root, CreateBasicIni(), 480, (0, 160, 0), (480, 161, 0), (960, 162, 0));

            Assert.That(LoadExpertGuitar(entry).Select(note => note.TickLength), Is.EqualTo(new uint[] { 0, 0, 162 }));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [TestCase(ChartFormat.Mid)]
    [TestCase(ChartFormat.Chart)]
    public void LoadChart_SustainCutoffThresholdCutsSustainsOfItsLength(ChartFormat format)
    {
        string root = CreateTempDirectory();
        try
        {
            var ini = $"{CreateBasicIni()}\nsustain_cutoff_threshold = 2\n";
            var entry = format == ChartFormat.Mid
                ? CreateMidEntry(root, ini, 480, (0, 2, 0), (480, 3, 0))
                : CreateChartEntry(root, ini, 480, "0 = N 0 2", "480 = N 0 3");

            Assert.That(LoadExpertGuitar(entry).Select(note => note.TickLength), Is.EqualTo(new uint[] { 0, 3 }));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Test]
    public void LoadChart_ChordSnapThresholdSnapsCloseNotesIntoChords()
    {
        string root = CreateTempDirectory();
        try
        {
            var ini = $"{CreateBasicIni()}\nchord_snap_threshold = 2\n";
            var entry = CreateChartEntry(root, ini, 192, "0 = N 0 0", "1 = N 1 0", "100 = N 0 0", "102 = N 1 0");

            var notes = LoadExpertGuitar(entry);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notes.Select(note => note.Tick), Is.EqualTo(new uint[] { 0, 100, 102 }));
                Assert.That(notes[0].ChildNotes.Select(note => (note.Tick, note.Fret)),
                    Is.EqualTo(new[] { (0u, (int) FiveFretGuitarFret.Red) }));
            }
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [TestCase("")]
    [TestCase("chord_snap_threshold = -1")]
    // A blank value reads as not set, as in Clone Hero and scan-chart, not as an explicit 0
    [TestCase("chord_snap_threshold =")]
    [TestCase("chord_snap_threshold =    ")]
    public void LoadChart_MidSnapsNotesLessThan11TicksAfterAChordByDefault(string iniLine)
    {
        string root = CreateTempDirectory();
        try
        {
            var ini = $"{CreateBasicIni()}\n{iniLine}\n";
            var entry = CreateMidEntry(root, ini, 480, (0, 0, 0), (10, 0, 1), (480, 0, 0), (491, 0, 1));

            var notes = LoadExpertGuitar(entry);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notes.Select(note => note.Tick), Is.EqualTo(new uint[] { 0, 480, 491 }));
                Assert.That(notes[0].ChildNotes.Select(note => (note.Tick, note.Fret)),
                    Is.EqualTo(new[] { (0u, (int) FiveFretGuitarFret.Red) }));
            }
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Test]
    public void LoadChart_MidChordSnapThresholdOfZeroTurnsSnappingOff()
    {
        string root = CreateTempDirectory();
        try
        {
            var ini = $"{CreateBasicIni()}\nchord_snap_threshold = 0\n";
            var entry = CreateMidEntry(root, ini, 480, (0, 0, 0), (1, 0, 1));

            Assert.That(LoadExpertGuitar(entry).Select(note => note.Tick), Is.EqualTo(new uint[] { 0, 1 }));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [TestCase("", new uint[] { 0, 5 })]
    [TestCase("chord_snap_threshold = 11", new uint[] { 0 })]
    public void LoadChart_MidDrumsSnapOnlyWhenChordSnapThresholdIsSet(string iniLine, uint[] chordTicks)
    {
        string root = CreateTempDirectory();
        try
        {
            var ini = $"{CreateBasicIni()}\n{iniLine}\n";
            int kick = MidIOHelper.DRUMS_DIFF_START_LOOKUP[MoonSong.Difficulty.Expert];
            var entry = CreateIniEntry(root, "testsong", ini, ChartFormat.Mid,
                path => TestMidi.Write(path, 480, MidIOHelper.DRUMS_TRACK, (0, 0, kick), (5, 0, kick + 1)));

            var chart = entry.LoadChart();
            Assert.That(chart, Is.Not.Null);
            Assert.That(chart!.FourLaneDrums.GetDifficulty(Difficulty.Expert).Notes.Select(note => note.Tick),
                Is.EqualTo(chordTicks));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Test]
    public void LoadChart_ChartSnapsNoNotesByDefault()
    {
        string root = CreateTempDirectory();
        try
        {
            var entry = CreateChartEntry(root, CreateBasicIni(), 192, "0 = N 0 0", "1 = N 1 0");

            Assert.That(LoadExpertGuitar(entry).Select(note => note.Tick), Is.EqualTo(new uint[] { 0, 1 }));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [TestCase("_clean", true, TestName = "Loads clean video when censoring enabled")]
    [TestCase("_explicit", false, TestName = "Loads explicit video when censoring disabled")]
    public void LoadBackground_LoadsSpecificVideo_BasedOnCensorship(string suffix, bool censoringEnabled)
    {
        const string songName = "testsong";
        string root = CreateTempDirectory();
        try
        {
            string path = Path.Combine(root, songName);
            var entry = CreateIniEntry(root, songName, CreateBasicIni());

            string videoPath = Path.Combine(path, $"bg{suffix}.mp4");
            File.WriteAllBytes(videoPath, [0x00]);

            using var background = entry.LoadBackground(censoringEnabled);

            Assert.That(background, Is.Not.Null);
            Assert.That(background!.Type, Is.EqualTo(BackgroundType.Video));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [TestCase("_clean", false, TestName = "Does not load clean video when censoring disabled")]
    [TestCase("_explicit", true, TestName = "Does not load explicit video when censoring enabled")]
    public void LoadBackground_DoesNotLoadSpecificVideo_WhenRejectedByCensorship(string suffix, bool censoringEnabled)
    {
        const string songName = "testsong";
        string root = CreateTempDirectory();
        try
        {
            string path = Path.Combine(root, songName);
            var entry = CreateIniEntry(root, songName, CreateBasicIni());

            string videoPath = Path.Combine(path, $"bg{suffix}.mp4");
            File.WriteAllBytes(videoPath, [0x00]);

            using var background = entry.LoadBackground(censoringEnabled);

            Assert.That(background, Is.Null);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [TestCase("_explicit", true, TestName = "Falls back to normal video when explicit is rejected")]
    [TestCase("_clean", false, TestName = "Falls back to normal video when clean is rejected")]
    public void LoadBackground_FallsBackToNormalBackground_WhenSpecificVideoRejected(string rejectedSuffix,
        bool censoringEnabled)
    {
        const string songName = "testsong";
        string root = CreateTempDirectory();
        try
        {
            string path = Path.Combine(root, songName);
            var entry = CreateIniEntry(root, songName, CreateBasicIni());

            string specificVideoPath = Path.Combine(path, $"bg{rejectedSuffix}.mp4");
            File.WriteAllBytes(specificVideoPath, [0x00]);

            string videoPath = Path.Combine(path, "bg.mp4");
            File.WriteAllBytes(videoPath, [0x01]);

            using var background = entry.LoadBackground(censoringEnabled);

            Assert.That(background, Is.Not.Null);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(background!.Type, Is.EqualTo(BackgroundType.Video));
                Assert.That(background.Stream!.ReadByte(), Is.EqualTo(0x01));
            }
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [TestCase(true, 0x02, TestName = "Prioritizes clean video over base and explicit videos when censoring enabled")]
    [TestCase(false, 0x03, TestName = "Prioritizes explicit video over base and clean videos when censoring disabled")]
    public void LoadBackground_PrioritizesCorrectVideo_WhenMultipleFilesExist(bool censoringEnabled, int expectedByte)
    {
        const string songName = "testsong";
        string root = CreateTempDirectory();
        try
        {
            string path = Path.Combine(root, songName);
            var entry = CreateIniEntry(root, songName, CreateBasicIni());

            File.WriteAllBytes(Path.Combine(path, "bg.mp4"), [0x01]);
            File.WriteAllBytes(Path.Combine(path, "bg_clean.mp4"), [0x02]);
            File.WriteAllBytes(Path.Combine(path, "bg_explicit.mp4"), [0x03]);

            using var background = entry.LoadBackground(censoringEnabled);

            Assert.That(background, Is.Not.Null);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(background!.Type, Is.EqualTo(BackgroundType.Video));
                Assert.That(background.Stream!.ReadByte(), Is.EqualTo(expectedByte));
            }
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [Test]
    public void LoadBackground_UsesFixedVideoNamesInsideSongDirectory()
    {
        string root = CreateTempDirectory();
        try
        {
            var entry = CreateIniEntry(
                root,
                "testsong",
                CreateBasicIni()
            );

            string videoPath = Path.Combine(root, "testsong", "bg.mp4");
            File.WriteAllBytes(videoPath, [0x00]);

            using var background = entry.LoadBackground(false);

            Assert.That(background, Is.Not.Null);
            Assert.That(background!.Type, Is.EqualTo(BackgroundType.Video));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    private static UnpackedIniEntry CreateIniEntry(string root, string name, string iniText)
    {
        return CreateIniEntry(root, name, iniText, ChartFormat.Mid, path => File.Copy(GetTestMidiPath(), path));
    }

    private static UnpackedIniEntry CreateIniEntry(string root, string name, string iniText, ChartFormat format,
        Action<string> writeChart)
    {
        string songDirectory = Path.Combine(root, name);
        Directory.CreateDirectory(songDirectory);

        string chartPath = Path.Combine(songDirectory, format == ChartFormat.Chart ? "notes.chart" : "notes.mid");
        writeChart(chartPath);

        string audioPath = Path.Combine(songDirectory, "song.opus");
        using (var opus = new FileStream(audioPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            opus.Write(0x00, Endianness.Little);
        }

        string iniPath = Path.Combine(songDirectory, "song.ini");
        File.WriteAllText(iniPath, iniText);

        // TODO: We should probably be creating a test entry, not an actual entry, because it really doesn't like doing certain things in a test environment. But for now, this works.
        var collection = new FileCollection(new DirectoryInfo(songDirectory));
        var result = UnpackedIniEntry.ProcessNewEntry(songDirectory, new FileInfo(chartPath), format,
            new FileInfo(iniPath), "", collection);
        Assert.That(result.HasValue, Is.True, $"Expected ini creation to succeed, but got {result.Error}.");
        return result.Value;
    }

    private static string CreateBasicIni()
    {
        return """
               [song]
               artist = ARTIST
               name = NAME
               album = ALBUM
               year = 1234
               genre = GENRE
               subgenre = SUBGENRE
               pro_drums = True
               diff_drums = 0
               diff_drums_real = 1
               diff_bass = 2
               diff_guitar = 3
               diff_keys = 4
               diff_keys_real = 5
               diff_vocals = 6
               diff_vocals_harm = 7
               diff_band = 8
               preview_start_time = 16000
               song_length = 128000
               icon = yarg
               charter = CHARTER
               loading_phrase = LOADING PHRASE
               """;
    }

    private static string CreateTempDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), $"yarg-ini-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static string GetTestMidiPath()
    {
        string path = Path.GetFullPath(Path.Combine(
            TestContext.CurrentContext.TestDirectory,
            "../../../../Parsing/Test Charts/test.mid"));
        Assert.That(File.Exists(path), Is.True, $"Expected test MIDI fixture at {path}.");
        return path;
    }

    private static UnpackedIniEntry CreateChartEntry(string root, string iniText, uint resolution, params string[] expertGuitarLines)
    {
        var chartText = Parsing.ChartText.Chart(
            Parsing.ChartText.SongSection(resolution),
            Parsing.ChartText.SyncSection(),
            Parsing.ChartText.Section("ExpertSingle", expertGuitarLines));
        return CreateIniEntry(root, "testsong", iniText, ChartFormat.Chart, path => File.WriteAllText(path, chartText));
    }

    private static UnpackedIniEntry CreateMidEntry(string root, string iniText, short resolution,
        params (long Tick, long Length, int Fret)[] expertGuitarNotes)
    {
        int green = MidIOHelper.GUITAR_DIFF_START_LOOKUP[MoonSong.Difficulty.Expert];
        var notes = expertGuitarNotes.Select(note => (note.Tick, note.Length, green + note.Fret)).ToArray();
        return CreateIniEntry(root, "testsong", iniText, ChartFormat.Mid,
            path => TestMidi.Write(path, resolution, MidIOHelper.GUITAR_TRACK, notes));
    }

    private static List<GuitarNote> LoadExpertGuitar(UnpackedIniEntry entry)
    {
        var chart = entry.LoadChart();
        Assert.That(chart, Is.Not.Null);
        return chart!.FiveFretGuitar.GetDifficulty(Difficulty.Expert).Notes;
    }
}
