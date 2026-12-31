using System.Text;
using NUnit.Framework;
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

    private const string CHART_WITH_TWO_PARTS =
        """
        [Song]
        {
          Resolution = 192
        }
        [SyncTrack]
        {
          0 = TS 4
          0 = B 120000
        }
        [Events]
        {
          0 = E "section Café"
        }
        [ExpertSingle]
        {
          0 = N 0 0
        }
        [ExpertDoubleBass]
        {
          0 = N 0 0
        }
        """;

    [TestCase("utf-16BE")]
    [TestCase("utf-32")]
    [TestCase("utf-32BE")]
    public void CreateIniEntry_DecodesChartByByteOrderMark(string encodingName)
    {
        string root = CreateTempDirectory();
        try
        {
            var encoding = Encoding.GetEncoding(encodingName);
            var result = ScanChartEntry(root, [.. encoding.GetPreamble(), .. encoding.GetBytes(CHART_WITH_TWO_PARTS)]);

            Assert.That(result.HasValue, Is.True, $"Expected the scan to succeed, but got {result.Error}.");
            Assert.That(result.Value[Instrument.FiveFretGuitar][Difficulty.Expert], Is.True);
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
    public void LoadChart_DecodesChartThatIsNotValidUtf8AsIso88591()
    {
        string root = CreateTempDirectory();
        try
        {
            var result = ScanChartEntry(root, Encoding.Latin1.GetBytes(CHART_WITH_TWO_PARTS));
            Assert.That(result.HasValue, Is.True, $"Expected the scan to succeed, but got {result.Error}.");

            var chart = result.Value.LoadChart();

            Assert.That(chart, Is.Not.Null);
            Assert.That(chart!.Sections.Select(section => section.Name), Is.EqualTo(new[] { "Café" }));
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
    public void CreateIniEntry_ScansChartSectionAfterOneWhoseLastLineIsItsFirstNote()
    {
        string root = CreateTempDirectory();
        try
        {
            var result = ScanChartEntry(root, Encoding.UTF8.GetBytes(CHART_WITH_TWO_PARTS));

            Assert.That(result.HasValue, Is.True, $"Expected the scan to succeed, but got {result.Error}.");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Value[Instrument.FiveFretGuitar][Difficulty.Expert], Is.True);
                Assert.That(result.Value[Instrument.FiveFretBass][Difficulty.Expert], Is.True);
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

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("\t")]
    [TestCase("\u00A0")]
    public void CreateIniEntry_ReadsBlankNumberValuesAsNotSet(string blank)
    {
        string root = CreateTempDirectory();
        try
        {
            var entry = CreateIniEntry(root, "testsong",
                $"[song]\nname = Test\nsong_length = 10000\nalbum_track ={blank}\nplaylist_track ={blank}\n" +
                $"diff_guitar ={blank}\npreview_start_time ={blank}\nsustain_cutoff_threshold ={blank}\ndiff_band = 4\n");

            using (Assert.EnterMultipleScope())
            {
                // A song without the keys sorts after all those that have a track number
                Assert.That(entry.AlbumTrack, Is.EqualTo(int.MaxValue));
                Assert.That(entry.PlaylistTrack, Is.EqualTo(int.MaxValue));
                Assert.That(entry[Instrument.FiveFretGuitar].Intensity, Is.EqualTo(-1));
                Assert.That(entry.PreviewStartMilliseconds, Is.EqualTo(-1));
                Assert.That(entry.BandDifficulty, Is.EqualTo(4));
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

    [TestCase("")]
    [TestCase("\u00A0")]
    public void CreateIniEntry_BlankPreviewRangeLeavesPreviewStartTime(string blank)
    {
        string root = CreateTempDirectory();
        try
        {
            var entry = CreateIniEntry(root, "testsong",
                $"[song]\nname = Test\nsong_length = 10000\npreview ={blank}\npreview_start_time = 5000\n");

            Assert.That(entry.PreviewStartMilliseconds, Is.EqualTo(5000));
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
    public void CreateIniEntry_BlankAlbumTrackIsNotSetEvenAfterTrack()
    {
        string root = CreateTempDirectory();
        try
        {
            var entry = CreateIniEntry(root, "testsong", "[song]\nname = Test\nsong_length = 10000\ntrack = 4\nalbum_track =\n");

            Assert.That(entry.AlbumTrack, Is.EqualTo(int.MaxValue));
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
    public void CreateIniEntry_KeepsWrittenZeroNumberValues()
    {
        string root = CreateTempDirectory();
        try
        {
            var entry = CreateIniEntry(root, "testsong",
                "[song]\nname = Test\nsong_length = 10000\nalbum_track = 0\nplaylist_track = 0\n" +
                "diff_guitar = 0\npreview_start_time = 0\n");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(entry.AlbumTrack, Is.Zero);
                Assert.That(entry.PlaylistTrack, Is.Zero);
                Assert.That(entry[Instrument.FiveFretGuitar].Intensity, Is.Zero);
                Assert.That(entry.PreviewStartMilliseconds, Is.Zero);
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
    public void CreateIniEntry_ReadsBlankChartResolutionAsNotSet()
    {
        string root = CreateTempDirectory();
        try
        {
            var result = ScanChartEntry(root, Encoding.UTF8.GetBytes(CHART_WITH_TWO_PARTS.Replace("Resolution = 192", "Resolution =")));

            // The default resolution is used; a 0 would make the chart's resolution invalid
            Assert.That(result.HasValue, Is.True, $"Expected the scan to succeed, but got {result.Error}.");
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [TestCase("01:20")]
    [TestCase("2.5")]
    [TestCase("10/14")]
    [TestCase("nice")]
    [TestCase("--1")]
    [TestCase("12abc")]
    [TestCase("2147483648")]
    [TestCase("-2147483649")]
    public void CreateIniEntry_ReadsUnreadableNumberValuesAsNotSet(string value)
    {
        string root = CreateTempDirectory();
        try
        {
            var entry = CreateIniEntry(root, "testsong",
                $"[song]\nname = Test\nsong_length = 10000\nalbum_track = {value}\nplaylist_track = {value}\n" +
                $"diff_guitar = {value}\npreview_start_time = {value}\ndiff_band = 4\n");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(entry.AlbumTrack, Is.EqualTo(int.MaxValue));
                Assert.That(entry.PlaylistTrack, Is.EqualTo(int.MaxValue));
                Assert.That(entry[Instrument.FiveFretGuitar].Intensity, Is.EqualTo(-1));
                Assert.That(entry.PreviewStartMilliseconds, Is.EqualTo(-1));
                Assert.That(entry.BandDifficulty, Is.EqualTo(4));
                Assert.That(entry.SongLengthMilliseconds, Is.EqualTo(10000));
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
    public void CreateIniEntry_ReadsChartSongValuesForUnreadableSongIniValues()
    {
        string root = CreateTempDirectory();
        try
        {
            string chart = CHART_WITH_TWO_PARTS.Replace("Resolution = 192", "Resolution = 192\n  PreviewStart = 12.5\n  Offset = 0.25");
            var result = ScanChartEntry(root, Encoding.UTF8.GetBytes(chart),
                "[song]\nname = Test\nsong_length = 10000\npreview_start_time = 2.5\ndelay = 1.5\n");

            Assert.That(result.HasValue, Is.True, $"Expected the scan to succeed, but got {result.Error}.");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.Value.PreviewStartMilliseconds, Is.EqualTo(12500));
                Assert.That(result.Value.SongOffsetMilliseconds, Is.EqualTo(250));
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

    private static ScanExpected<UnpackedIniEntry> ScanChartEntry(string root, byte[] chart,
        string iniText = "[song]\nname = Test\nsong_length = 10000\n")
    {
        string songDirectory = Path.Combine(root, "testsong");
        Directory.CreateDirectory(songDirectory);

        string chartPath = Path.Combine(songDirectory, "notes.chart");
        File.WriteAllBytes(chartPath, chart);

        string iniPath = Path.Combine(songDirectory, "song.ini");
        File.WriteAllText(iniPath, iniText);

        var collection = new FileCollection(new DirectoryInfo(songDirectory));
        return UnpackedIniEntry.ProcessNewEntry(songDirectory, new FileInfo(chartPath), ChartFormat.Chart,
            new FileInfo(iniPath), "", collection);
    }

    private static UnpackedIniEntry CreateIniEntry(string root, string name, string iniText)
    {
        string songDirectory = Path.Combine(root, name);
        Directory.CreateDirectory(songDirectory);

        string midiPath = Path.Combine(songDirectory, "notes.mid");
        File.Copy(GetTestMidiPath(), midiPath);

        string audioPath = Path.Combine(songDirectory, "song.opus");
        using (var opus = new FileStream(audioPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            opus.Write(0x00, Endianness.Little);
        }

        string iniPath = Path.Combine(songDirectory, "song.ini");
        File.WriteAllText(iniPath, iniText);

        // TODO: We should probably be creating a test entry, not an actual entry, because it really doesn't like doing certain things in a test environment. But for now, this works.
        var collection = new FileCollection(new DirectoryInfo(songDirectory));
        var result = UnpackedIniEntry.ProcessNewEntry(songDirectory, new FileInfo(midiPath), ChartFormat.Mid,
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
}
