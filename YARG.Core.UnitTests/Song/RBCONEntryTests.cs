using MoonscraperChartEditor.Song;
using MoonscraperChartEditor.Song.IO;
using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Extensions;
using YARG.Core.IO;
using YARG.Core.Song;
using YARG.Core.Song.Cache;
using YARG.Core.Venue;
using ChartFormat = YARG.Core.Song.ChartFormat;

namespace YARG.Core.UnitTests.Song;

public class RBCONEntryTests
{
    private const string TEST_NODE_NAME = "testsong";

    [Test]
    public void Create_AppliesFourLaneLeadVocalAndBandIntensities()
    {
        string root = CreateTempDirectory();
        try
        {
            var entry = CreateUnpackedEntry(
                root,
                "testsong",
                """
                (testsong
                  (name "Test Song")
                  (song
                    (name "songs/testsong/testsong")
                    (pans (0.0))
                    (vols (0.0))
                    (cores (0.0))
                  )
                  (rank
                    (drum 178)
                    (vocals 221)
                    (band 243)
                  )
                )
                """
            );

            using (Assert.EnterMultipleScope())
            {
                Assert.That(entry[Instrument.FourLaneDrums].Intensity, Is.EqualTo(3));
                Assert.That(entry[Instrument.ProDrums].Intensity, Is.EqualTo(3));
                Assert.That(entry[Instrument.Vocals].Intensity, Is.EqualTo(3));
                Assert.That(entry[Instrument.Harmony].Intensity, Is.EqualTo(3));
                Assert.That(entry[Instrument.Band].Intensity, Is.EqualTo(3));
                Assert.That(entry[Instrument.Band].IsActive(), Is.True);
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
    public void Create_AppliesProInstrumentIntensitiesAndBackfillsFallbackParts()
    {
        string root = CreateTempDirectory();
        try
        {
            var entry = CreateUnpackedEntry(
                root,
                "testsong",
                """
                (testsong
                  (name "Test Song")
                  (song
                    (name "songs/testsong/testsong")
                    (pans (0.0))
                    (vols (0.0))
                    (cores (0.0))
                  )
                  (rank
                    (real_guitar 264)
                    (real_bass 323)
                    (real_keys 269)
                    (real_drums 242)
                    (harmVocals 178)
                  )
                )
                """
            );

            using (Assert.EnterMultipleScope())
            {
                Assert.That(entry[Instrument.ProGuitar_17Fret].Intensity, Is.EqualTo(3));
                Assert.That(entry[Instrument.ProGuitar_22Fret].Intensity, Is.EqualTo(3));
                Assert.That(entry[Instrument.FiveFretGuitar].Intensity, Is.EqualTo(3));

                Assert.That(entry[Instrument.ProBass_17Fret].Intensity, Is.EqualTo(3));
                Assert.That(entry[Instrument.ProBass_22Fret].Intensity, Is.EqualTo(3));
                Assert.That(entry[Instrument.FiveFretBass].Intensity, Is.EqualTo(3));

                Assert.That(entry[Instrument.ProKeys].Intensity, Is.EqualTo(3));
                Assert.That(entry[Instrument.Keys].Intensity, Is.EqualTo(3));

                Assert.That(entry[Instrument.ProDrums].Intensity, Is.EqualTo(4));
                Assert.That(entry[Instrument.FourLaneDrums].Intensity, Is.EqualTo(4));

                Assert.That(entry[Instrument.Harmony].Intensity, Is.EqualTo(2));
                Assert.That(entry[Instrument.Vocals].Intensity, Is.EqualTo(2));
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

    [TestCase(null, 161)]
    [TestCase(100, 100)]
    public void LoadChart_UsesSongFolderSustainCutoffAndHopoThreshold(int? dtaHopoThreshold, int hopoThreshold)
    {
        string root = CreateTempDirectory();
        try
        {
            string hopoNode = dtaHopoThreshold == null ? "" : $"(hopo_threshold {dtaHopoThreshold})";
            string dta = $$"""
                           ({{TEST_NODE_NAME}}
                             (name "Test Song")
                             (song
                               (name "songs/{{TEST_NODE_NAME}}/{{TEST_NODE_NAME}}")
                               (pans (0.0))
                               (vols (0.0))
                               (cores (0.0))
                               {{hopoNode}}
                             )
                           )
                           """;
            // At 480 ticks per beat, sustains of 161 ticks or shorter are cut, as in song folders
            int green = MidIOHelper.GUITAR_DIFF_START_LOOKUP[MoonSong.Difficulty.Expert];
            var entry = CreateUnpackedEntry(root, TEST_NODE_NAME, dta, writeMidi: path => TestMidi.Write(path, 480,
                MidIOHelper.GUITAR_TRACK, (0, 160, green), (hopoThreshold, 161, green + 1), (960, 10, green),
                (960 + hopoThreshold + 1, 162, green + 1)));

            var notes = entry.LoadChart()!.FiveFretGuitar.GetDifficulty(Difficulty.Expert).Notes;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notes.Select(note => note.TickLength), Is.EqualTo(new uint[] { 0, 0, 0, 162 }));
                Assert.That(notes.Select(note => note.Type),
                    Is.EqualTo(new[] { GuitarNoteType.Strum, GuitarNoteType.Hopo, GuitarNoteType.Strum, GuitarNoteType.Strum }));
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
    public void LoadChart_SnapsGuitarNotesAsItsSongFolderCopyDoes()
    {
        string root = CreateTempDirectory();
        try
        {
            // A red 10 ticks after a green snaps into its chord and keeps its own length; a red 11 ticks after one
            // doesn't snap
            int green = MidIOHelper.GUITAR_DIFF_START_LOOKUP[MoonSong.Difficulty.Expert];
            var (con, songFolder) = LoadChartWithSongFolderCopy(root, path => TestMidi.Write(path, 480,
                MidIOHelper.GUITAR_TRACK, (0, 0, green), (10, 240, green + 1), (480, 0, green), (491, 0, green + 1)));

            var notes = GetExpertGuitarNotes(con);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(notes, Is.EqualTo(new[]
                {
                    (0u, (int) FiveFretGuitarFret.Green, 0u), (0u, (int) FiveFretGuitarFret.Red, 240u),
                    (480u, (int) FiveFretGuitarFret.Green, 0u), (491u, (int) FiveFretGuitarFret.Red, 0u),
                }));
                Assert.That(GetExpertGuitarNotes(songFolder), Is.EqualTo(notes));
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
    public void LoadChart_SnapsNoDrumNotesAsItsSongFolderCopyDoes()
    {
        string root = CreateTempDirectory();
        try
        {
            int kick = MidIOHelper.DRUMS_DIFF_START_LOOKUP[MoonSong.Difficulty.Expert];
            var (con, songFolder) = LoadChartWithSongFolderCopy(root, path => TestMidi.Write(path, 480,
                MidIOHelper.DRUMS_TRACK, (0, 0, kick), (5, 0, kick + 1)));

            var notes = GetExpertDrumNotes(con.FourLaneDrums);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(notes, Is.EqualTo(new[] { (0u, (int) FourLaneDrumPad.Kick), (5u, (int) FourLaneDrumPad.RedDrum) }));
                Assert.That(GetExpertDrumNotes(songFolder.FourLaneDrums), Is.EqualTo(notes));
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
    public void LoadChart_ReadsNotesJustBeforeTomMarkersAsItsSongFolderCopyDoes()
    {
        string root = CreateTempDirectory();
        try
        {
            // A yellow 3 ticks before a yellow tom marker and held into it is a tom; one 10 ticks before is a cymbal
            int yellow = MidIOHelper.DRUMS_DIFF_START_LOOKUP[MoonSong.Difficulty.Expert] + 2;
            var (con, songFolder) = LoadChartWithSongFolderCopy(root, path => TestMidi.Write(path, 480,
                MidIOHelper.DRUMS_TRACK, (477, 20, yellow), (480, 120, 110), (950, 20, yellow), (960, 120, 110)));

            var notes = GetExpertDrumNotes(con.ProDrums);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(notes, Is.EqualTo(new[]
                {
                    (477u, (int) FourLaneDrumPad.YellowDrum), (950u, (int) FourLaneDrumPad.YellowCymbal),
                }));
                Assert.That(GetExpertDrumNotes(songFolder.ProDrums), Is.EqualTo(notes));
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
    public void Create_UnpackedEntryAcceptsYargMoggVersion()
    {
        string root = CreateTempDirectory();
        try
        {
            var entry = CreateUnpackedEntry(root, TEST_NODE_NAME, CreateBasicDta(TEST_NODE_NAME), 0xF0);

            Assert.That(entry, Is.Not.Null);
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
    public void Create_PackedEntryReportsUnsupportedEncryptionForEncryptedMogg()
    {
        using var stream = CreatePackedConStream(moggVersion: 0x0D);
        var listings = CreatePackedConListings(TEST_NODE_NAME, midiLength: 1);
        var parameters = CreateScanParameters("test-root", TEST_NODE_NAME, CreateDta(CreateBasicDta(TEST_NODE_NAME)));

        var result = PackedRBCONEntry.Create(in parameters, listings, stream);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.HasValue, Is.False);
            Assert.That(result.Error, Is.EqualTo(ScanResult.UnsupportedEncryption));
        }
    }

    [Test]
    public void Create_PackedEntryAcceptsYargMoggVersion()
    {
        byte[] midi = File.ReadAllBytes(GetTestMidiPath());
        using var stream = CreatePackedConStream(moggVersion: 0xF0, midi: midi);
        var listings = CreatePackedConListings(TEST_NODE_NAME, midi.Length);
        var parameters = CreateScanParameters("test-root", TEST_NODE_NAME, CreateDta(CreateBasicDta(TEST_NODE_NAME)));

        var result = PackedRBCONEntry.Create(in parameters, listings, stream);

        Assert.That(result.HasValue, Is.True, $"Expected packed RBCON creation to succeed, but got {result.Error}.");
    }

    [Test]
    public void GetLastWriteTime_ReturnsMostRecentValueAcrossBaseUpdateAndUpgrade()
    {
        var baseMidi = new DateTime(2024, 01, 01, 0, 0, 0, DateTimeKind.Utc);
        var updateMidi = new DateTime(2024, 01, 03, 0, 0, 0, DateTimeKind.Utc);
        var upgradeMidi = new DateTime(2024, 01, 05, 0, 0, 0, DateTimeKind.Utc);

        var entry = new TestRBCONEntry();
        entry.SetMidiLastWriteTime(baseMidi);
        entry.UpdateInfo(null, updateMidi, new TestRBProUpgrade(upgradeMidi));

        Assert.That(entry.GetLastWriteTime(), Is.EqualTo(upgradeMidi));
    }

    [Test]
    public void GetLastWriteTime_ReturnsBaseMidiTimeWhenItIsLatest()
    {
        var baseMidi = new DateTime(2024, 01, 05, 0, 0, 0, DateTimeKind.Utc);
        var updateMidi = new DateTime(2024, 01, 03, 0, 0, 0, DateTimeKind.Utc);
        var upgradeMidi = new DateTime(2024, 01, 01, 0, 0, 0, DateTimeKind.Utc);

        var entry = new TestRBCONEntry();
        entry.SetMidiLastWriteTime(baseMidi);
        entry.UpdateInfo(null, updateMidi, new TestRBProUpgrade(upgradeMidi));

        Assert.That(entry.GetLastWriteTime(), Is.EqualTo(baseMidi));
    }

    [TestCase(false, ".mid")]
    [TestCase(true, ".mid.edat")]
    public void GetLastModifiedTime_UnpackedEntryUsesPackageChartPath(bool isPs3, string chartExtension)
    {
        string root = CreateTempDirectory();
        try
        {
            // The time is captured when the entry is scanned, so it must be set beforehand.
            var expected = new DateTime(2020, 06, 15, 12, 30, 0, DateTimeKind.Local);
            var entry = CreateUnpackedEntry(root, TEST_NODE_NAME, CreateBasicDta(TEST_NODE_NAME), isPs3: isPs3,
                beforeScan: chartPath => File.SetLastWriteTime(chartPath, expected));
            string chartPath = Path.Combine(root, TEST_NODE_NAME, TEST_NODE_NAME + chartExtension);

            Assert.That(entry.GetLastModifiedTime(), Is.EqualTo(File.GetLastWriteTime(chartPath)));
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
    public void LoadBackground_PackedCONSupportsVideoNamedAfterCONWithPeriods()
    {
        const string conName = "System of a Down - B.Y.O.B";
        string root = CreateTempDirectory();
        try
        {
            string conPath = Path.Combine(root, conName);
            File.WriteAllBytes(conPath, []);

            string videoPath = Path.Combine(root, conName + ".mp4");
            File.WriteAllBytes(videoPath, [0x00]);

            using var background = PackedRBCONEntry.LoadExternalBackground(conPath, "testsong", false, false);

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

    [Test]
    public void LoadBackground_PackedCONStillSupportsVideoNamedAfterCONWithoutExtension()
    {
        const string conName = "testsong.con";
        string root = CreateTempDirectory();
        try
        {
            string conPath = Path.Combine(root, conName);
            File.WriteAllBytes(conPath, []);

            string videoPath = Path.Combine(root, "testsong.mp4");
            File.WriteAllBytes(videoPath, [0x00]);

            using var background = PackedRBCONEntry.LoadExternalBackground(conPath, "othersong", false, false);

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

    [TestCase("_clean", true, TestName = "Loads clean video when censoring enabled")]
    [TestCase("_explicit", false, TestName = "Loads explicit video when censoring disabled")]
    public void LoadBackground_LoadsSpecificVideo_BasedOnCensorship(string suffix, bool censoringEnabled)
    {
        const string conName = "testsong.con";
        string root = CreateTempDirectory();
        try
        {
            string conPath = Path.Combine(root, conName);
            File.WriteAllBytes(conPath, []);

            string videoPath = Path.Combine(root, $"testsong{suffix}.mp4");
            File.WriteAllBytes(videoPath, [0x00]);

            using var background =
                PackedRBCONEntry.LoadExternalBackground(conPath, "othersong", false, censoringEnabled);

            Assert.That(background, Is.Not.Null);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(background!.Type, Is.EqualTo(BackgroundType.Video));
                Assert.That(background.Stream!.ReadByte(), Is.Zero);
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

    [TestCase("_clean", false, TestName = "Does not load clean video when censoring disabled")]
    [TestCase("_explicit", true, TestName = "Does not load explicit video when censoring enabled")]
    public void LoadBackground_DoesNotLoadSpecificVideo_WhenRejectedByCensorship(string suffix, bool censoringEnabled)
    {
        const string conName = "testsong.con";
        string root = CreateTempDirectory();
        try
        {
            string conPath = Path.Combine(root, conName);
            File.WriteAllBytes(conPath, []);

            string videoPath = Path.Combine(root, $"testsong{suffix}.mp4");
            File.WriteAllBytes(videoPath, [0x00]);

            using var background =
                PackedRBCONEntry.LoadExternalBackground(conPath, "othersong", false, censoringEnabled);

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
        const string conName = "testsong.con";
        string root = CreateTempDirectory();
        try
        {
            string conPath = Path.Combine(root, conName);
            File.WriteAllBytes(conPath, []);

            var specificVideoPath = Path.Combine(root, $"testsong{rejectedSuffix}.mp4");
            File.WriteAllBytes(specificVideoPath, [0x00]);

            string videoPath = Path.Combine(root, "testsong.mp4");
            File.WriteAllBytes(videoPath, [0x01]);

            using var background =
                PackedRBCONEntry.LoadExternalBackground(conPath, "othersong", false, censoringEnabled);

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
        const string conName = "testsong.con";
        string root = CreateTempDirectory();
        try
        {
            string conPath = Path.Combine(root, conName);
            File.WriteAllBytes(conPath, []);

            // Create all three potential files with distinct bytes to identify them
            File.WriteAllBytes(Path.Combine(root, "testsong.mp4"), [0x01]);          // Base
            File.WriteAllBytes(Path.Combine(root, "testsong_clean.mp4"), [0x02]);    // Clean
            File.WriteAllBytes(Path.Combine(root, "testsong_explicit.mp4"), [0x03]); // Explicit

            using var background =
                PackedRBCONEntry.LoadExternalBackground(conPath, "othersong", false, censoringEnabled);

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
    public void LoadBackground_UnpackedCONUsesFixedVideoNamesInsideSongDirectory()
    {
        string root = CreateTempDirectory();
        try
        {
            var entry = CreateUnpackedEntry(
                root,
                "testsong",
                """
                (testsong
                  (name "Test Song")
                  (song
                    (name "songs/testsong/testsong")
                    (pans (0.0))
                    (vols (0.0))
                    (cores (0.0))
                  )
                )
                """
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

    private static (SongChart Con, SongChart SongFolder) LoadChartWithSongFolderCopy(string root,
        Action<string> writeMidi)
    {
        var con = CreateUnpackedEntry(root, TEST_NODE_NAME, CreateBasicDta(TEST_NODE_NAME), writeMidi: writeMidi)
            .LoadChart();

        string songDirectory = Path.Combine(root, "songfolder");
        Directory.CreateDirectory(songDirectory);
        string midiPath = Path.Combine(songDirectory, "notes.mid");
        writeMidi(midiPath);
        string iniPath = Path.Combine(songDirectory, "song.ini");
        File.WriteAllText(iniPath, "[song]\nname = Test Song\nsong_length = 1000\n");
        var songFolderEntry = UnpackedIniEntry.ProcessNewEntry(songDirectory, new FileInfo(midiPath), ChartFormat.Mid,
            new FileInfo(iniPath), "", new FileCollection(new DirectoryInfo(songDirectory)));
        Assert.That(songFolderEntry.HasValue, Is.True, $"Expected ini creation to succeed, but got {songFolderEntry.Error}.");
        var songFolder = songFolderEntry.Value.LoadChart();

        Assert.That(con, Is.Not.Null);
        Assert.That(songFolder, Is.Not.Null);
        return (con!, songFolder!);
    }

    private static List<(uint Tick, int Fret, uint TickLength)> GetExpertGuitarNotes(SongChart chart)
    {
        var notes = new List<(uint, int, uint)>();
        foreach (var chord in chart.FiveFretGuitar.GetDifficulty(Difficulty.Expert).Notes)
        {
            foreach (var note in chord.AllNotes)
            {
                notes.Add((note.Tick, note.Fret, note.TickLength));
            }
        }

        return notes;
    }

    private static List<(uint Tick, int Pad)> GetExpertDrumNotes(InstrumentTrack<DrumNote> track)
    {
        var notes = new List<(uint, int)>();
        foreach (var chord in track.GetDifficulty(Difficulty.Expert).Notes)
        {
            foreach (var note in chord.AllNotes)
            {
                notes.Add((note.Tick, note.Pad));
            }
        }

        return notes;
    }

    private static RBCONEntry CreateUnpackedEntry(string root, string nodeName, string dtaText,
        int moggVersion = RBCONEntry.UNENCRYPTED_MOGG, bool isPs3 = false, Action<string>? writeMidi = null,
        Action<string>? beforeScan = null)
    {
        string songDirectory = Path.Combine(root, nodeName);
        Directory.CreateDirectory(songDirectory);

        string midiExtension = isPs3 ? ".mid.edat" : ".mid";
        string midiPath = Path.Combine(songDirectory, nodeName + midiExtension);
        if (writeMidi != null)
        {
            writeMidi(midiPath);
        }
        else
        {
            File.Copy(GetTestMidiPath(), midiPath);
        }
        beforeScan?.Invoke(midiPath);

        string moggPath = Path.Combine(songDirectory, $"{nodeName}.mogg");
        using (var mogg = new FileStream(moggPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            mogg.Write(moggVersion, Endianness.Little);
        }

        var parameters = CreateScanParameters(root, nodeName, CreateDta(dtaText));

        var result = isPs3
            ? UnpackedRBPKGEntry.Create(in parameters)
            : UnpackedRBCONEntry.Create(in parameters);
        Assert.That(result.HasValue, Is.True, $"Expected RBCON creation to succeed, but got {result.Error}.");
        return result.Value;
    }

    private static DTAEntry CreateDta(string dtaText)
    {
        byte[] bytes = YARGTextReader.UTF8Strict.GetBytes(dtaText);
        using var buffer = FixedArray<byte>.Alloc(bytes.Length);
        bytes.CopyTo(buffer.Span);

        var container = YARGDTAReader.Create(buffer);
        Assert.That(YARGDTAReader.StartNode(ref container), Is.True);
        string parsedNodeName = YARGDTAReader.GetNameOfNode(ref container, false);
        return DTAEntry.Create(parsedNodeName, container);
    }

    private static RBScanParameters CreateScanParameters(string root, string nodeName, DTAEntry dta)
    {
        return new RBScanParameters
        {
            Root = new AbridgedFileInfo(root, DateTime.UnixEpoch),
            NodeName = nodeName,
            DefaultPlaylist = "Default Playlist",
            BaseDta = dta,
            UpdateDta = DTAEntry.Empty,
            UpgradeDta = DTAEntry.Empty,
            UpdateDirectory = null,
            UpdateMidi = null,
            Upgrade = null,
        };
    }

    private static string CreateBasicDta(string nodeName)
    {
        return $$"""
                 ({{nodeName}}
                   (name "Test Song")
                   (song
                     (name "songs/{{nodeName}}/{{nodeName}}")
                     (pans (0.0))
                     (vols (0.0))
                     (cores (0.0))
                   )
                 )
                 """;
    }

    private static List<CONFileListing> CreatePackedConListings(string nodeName, int midiLength)
    {
        int midiBlockCount = (midiLength + CONFileStream.BYTES_PER_BLOCK - 1) / CONFileStream.BYTES_PER_BLOCK;
        return new List<CONFileListing>
        {
            new()
            {
                Name = "songs",
                Flags = CONFileListing.Flag.Directory,
                PathIndex = -1,
            },
            new()
            {
                Name = $"songs/{nodeName}",
                Flags = CONFileListing.Flag.Directory,
                PathIndex = 0,
            },
            new()
            {
                Name = $"songs/{nodeName}/{nodeName}.mid",
                Flags = CONFileListing.Flag.Consecutive,
                BlockCount = midiBlockCount,
                BlockOffset = 1,
                PathIndex = 1,
                Length = midiLength,
            },
            new()
            {
                Name = $"songs/{nodeName}/{nodeName}.mogg",
                Flags = CONFileListing.Flag.Consecutive,
                BlockCount = 1,
                BlockOffset = 80,
                PathIndex = 1,
                Length = CONFileStream.BYTES_PER_BLOCK,
            },
        };
    }

    private static MemoryStream CreatePackedConStream(int moggVersion, byte[]? midi = null)
    {
        int imageLength = checked((int) (CONFileStream.CalculateBlockLocation(80, 0) + CONFileStream.BYTES_PER_BLOCK));
        byte[] image = new byte[imageLength];
        if (midi != null)
        {
            midi.CopyTo(image.AsSpan((int) CONFileStream.CalculateBlockLocation(1, 0)));
        }

        using var mogg = new MemoryStream(image, (int) CONFileStream.CalculateBlockLocation(80, 0),
            CONFileStream.BYTES_PER_BLOCK);
        mogg.Write(moggVersion, Endianness.Little);

        return new MemoryStream(image, writable: false);
    }

    private static string CreateTempDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), $"yarg-rbcon-{Guid.NewGuid():N}");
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

    private sealed class TestRBCONEntry : RBCONEntry
    {
        private DateTime _midiLastWriteTime = DateTime.UnixEpoch;

        public TestRBCONEntry()
            : base(new AbridgedFileInfo("test-root", DateTime.UnixEpoch), "test-node")
        {
        }

        public override EntryType SubType => EntryType.CON;

        public override string SortBasedLocation => "test-node";

        public override string ActualLocation => "test-root";

        protected override DateTime MidiLastWriteTime => _midiLastWriteTime;

        public void SetMidiLastWriteTime(DateTime value)
        {
            _midiLastWriteTime = value;
        }

        protected override FixedArray<byte>? GetMainMidiData() => null;

        protected override Stream? GetMoggStream() => null;

        public override YARGImage? LoadAlbumData() => null;

        public override BackgroundResult? LoadBackground(bool censoringEnabled, bool excludeYarground = false) => null;

        public override FixedArray<byte>? LoadMiloData() => null;
        public override FixedArray<byte>? LoadVocData() => null;
    }

    private sealed class TestRBProUpgrade : RBProUpgrade
    {
        private readonly DateTime _lastWriteTime;

        public TestRBProUpgrade(DateTime lastWriteTime)
            : base(new AbridgedFileInfo("test-upgrade-root", DateTime.UnixEpoch))
        {
            _lastWriteTime = lastWriteTime;
        }

        public override DateTime LastWriteTime => _lastWriteTime;

        public override FixedArray<byte>? LoadUpgradeMidi() => null;
    }
}
