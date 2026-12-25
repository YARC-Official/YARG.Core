using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using MoonscraperChartEditor.Song.IO;
using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.IO;
using YARG.Core.Song;
using YARG.Core.Song.Cache;
using ChartFormat = YARG.Core.Song.ChartFormat;
using MoonDifficulty = MoonscraperChartEditor.Song.MoonSong.Difficulty;

namespace YARG.Core.UnitTests.Song;

public class SongEntryScanningTests
{
    private const short Resolution = 192;

    [Test]
    public void FinalizeDrums_KeepsFourLaneDifficultiesWhenFourLaneFlagIsPresent()
    {
        var parts = AvailableParts.Default;
        parts.FourLaneDrums.ActivateDifficulty(Difficulty.Hard);

        var finalized = TestSongEntry.FinalizeDrumsForTest(parts, DrumsType.FourLane);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(finalized.FourLaneDrums.Difficulties, Is.EqualTo(DifficultyMask.Hard));
            Assert.That(finalized.ProDrums.Difficulties, Is.EqualTo(DifficultyMask.None));
            Assert.That(finalized.FiveLaneDrums.Difficulties, Is.EqualTo(DifficultyMask.None));
        }
    }

    [Test]
    public void FinalizeDrums_CopiesFourLaneDifficultiesToProDrumsWhenChartIsProOnly()
    {
        var parts = AvailableParts.Default;
        parts.FourLaneDrums.ActivateDifficulty(Difficulty.Expert);

        var finalized = TestSongEntry.FinalizeDrumsForTest(parts, DrumsType.ProDrums);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(finalized.FourLaneDrums.Difficulties, Is.EqualTo(DifficultyMask.Expert));
            Assert.That(finalized.ProDrums.Difficulties, Is.EqualTo(DifficultyMask.Expert));
            Assert.That(finalized.FiveLaneDrums.Difficulties, Is.EqualTo(DifficultyMask.None));
        }
    }

    [Test]
    public void FinalizeDrums_MovesFourLaneDifficultiesToFiveLaneWhenChartIsFiveLaneOnly()
    {
        var parts = AvailableParts.Default;
        parts.FourLaneDrums.ActivateDifficulty(Difficulty.Medium);

        var finalized = TestSongEntry.FinalizeDrumsForTest(parts, DrumsType.FiveLane);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(finalized.FourLaneDrums.Difficulties, Is.EqualTo(DifficultyMask.None));
            Assert.That(finalized.ProDrums.Difficulties, Is.EqualTo(DifficultyMask.None));
            Assert.That(finalized.FiveLaneDrums.Difficulties, Is.EqualTo(DifficultyMask.Medium));
        }
    }

    [Test]
    public void IsValid_ReturnsFalseForDefaultParts()
    {
        Assert.That(TestSongEntry.IsValidForTest(AvailableParts.Default), Is.False);
    }

    [Test]
    public void IsValid_ReturnsTrueForRepresentativeActiveParts()
    {
        var guitarParts = AvailableParts.Default;
        guitarParts.FiveFretGuitar.ActivateDifficulty(Difficulty.Easy);

        var drumParts = AvailableParts.Default;
        drumParts.ProDrums.ActivateDifficulty(Difficulty.Hard);

        var proKeysParts = AvailableParts.Default;
        proKeysParts.ProKeys.ActivateDifficulty(Difficulty.Expert);

        var vocalParts = AvailableParts.Default;
        vocalParts.HarmonyVocals.ActivateSubtrack(0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(TestSongEntry.IsValidForTest(guitarParts), Is.True);
            Assert.That(TestSongEntry.IsValidForTest(drumParts), Is.True);
            Assert.That(TestSongEntry.IsValidForTest(proKeysParts), Is.True);
            Assert.That(TestSongEntry.IsValidForTest(vocalParts), Is.True);
        }
    }

    [Test]
    public void ParseMidi_UsesFirstRecognizedTrackNameWhenMultipleTickZeroNamesArePresent()
    {
        var midi = new MidiFile(MakeSyncTrack(), MakeGuitarTrackWithDuplicateNames())
        {
            TimeDivision = new TicksPerQuarterNoteTimeDivision(Resolution),
        };

        using var stream = new MemoryStream();
        midi.Write(stream);
        stream.Position = 0;
        using var file = FixedArray.Read(stream, stream.Length);
        var parts = AvailableParts.Default;
        var drumsType = DrumsType.Unknown;

        var result = TestSongEntry.ParseMidiForTest(file, ref parts, ref drumsType);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.HasValue, Is.True);
            Assert.That(parts.FiveFretGuitar.Difficulties, Is.EqualTo(DifficultyMask.Expert));
        }
    }

    [Test]
    public void ParseMidi_ReadsAnEmptyTrackChunk()
    {
        var data = WriteMidi(MakeSyncTrack(), MakeGuitarTrack()).Concat(EmptyTrackChunk).ToArray();
        // Count the empty chunk in the header
        data[11] = 3;

        var (result, parts) = ParseMidi(data);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.HasValue, Is.True);
            Assert.That(parts.FiveFretGuitar.Difficulties, Is.EqualTo(DifficultyMask.Expert));
        }
    }

    [Test]
    public void ParseMidi_StopsAfterTheCountedTracksWhenAnEmptyTrackChunkIsFollowedByEvents()
    {
        // The last counted chunk is empty, and a track's events follow it without a chunk header
        var strayEvents = new byte[] { 0x00, 0xFF, 0x03, 0x04, (byte) 'B', (byte) 'E', (byte) 'A', (byte) 'T', 0x00, 0x90, 0x0C, 0x64 };
        var data = WriteMidi(MakeSyncTrack(), MakeGuitarTrack()).Concat(EmptyTrackChunk).Concat(strayEvents).ToArray();
        data[11] = 3;

        var (result, parts) = ParseMidi(data);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.HasValue, Is.True);
            Assert.That(parts.FiveFretGuitar.Difficulties, Is.EqualTo(DifficultyMask.Expert));
        }
    }

    [Test]
    public void ParseMidi_ReadsATrackWithoutAnEndOfTrackToTheEndOfItsChunk()
    {
        var data = WriteMidi(MakeSyncTrack(), MakeGuitarTrack());
        // Remove the guitar track's end of track (delta time 0, FF 2F 00), its last 4 bytes
        int lengthPosition = LastTrackChunkPosition(data) + 4;
        Assert.That(data[^4..], Is.EqualTo(new byte[] { 0x00, 0xFF, 0x2F, 0x00 }));
        data = data[..^4];
        data[lengthPosition + 3] -= 4;

        var (result, parts) = ParseMidi(data);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.HasValue, Is.True);
            Assert.That(parts.FiveFretGuitar.Difficulties, Is.EqualTo(DifficultyMask.Expert));
        }
    }

    [TestCase("interior", 0b100, false, false)]
    [TestCase("interior", 0b100, false, true)]
    // The production loader copies scoring windows as it reads each harmony track.
    [TestCase("interior", 0, true, true)]
    [TestCase("pickup", 0b100, false, true)]
    [TestCase("disjoint", 0, false, false)]
    [TestCase("mixed", 0b010, false, false)]
    [TestCase("missing", 0, false, false)]
    [TestCase("empty", 0, false, false)]
    [TestCase("unmatched", 0, false, false)]
    [TestCase("mismatch", 0, false, false)]
    [TestCase("zero-disjoint", 0, false, false)]
    [TestCase("zero-pickup", 0b100, false, false)]
    public void SparseHarmonyScanMatchesLoadedPartContent(string scenario, int expectedMask, bool reverseTracks,
        bool useVelocityZero)
    {
        var data = SparseHarmonyMidi(scenario, reverseTracks, useVelocityZero);
        var (result, parts) = ParseMidi(data);
        using var stream = new MemoryStream(data);
        var chart = SongChart.FromMidi(ParseSettings.Default_Midi, MidFileLoader.LoadMidiFile(stream));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.HasValue, Is.True);
            Assert.That(parts.FiveFretGuitar.IsActive(), Is.True);
            Assert.That(parts.HarmonyVocals.SubTracks, Is.EqualTo(expectedMask));
            Assert.That(HarmonyContentMask(chart), Is.EqualTo(expectedMask));
            Assert.That(VocalChartSelector.TryResolve(chart, VocalChartSelection.Harmonies, out _),
                Is.EqualTo(expectedMask != 0));
            if (scenario is "pickup" or "zero-pickup")
            {
                Assert.That(chart.Harmony.Parts[2].NotePhrases[0].Tick, Is.Zero);
                Assert.That(chart.Harmony.Parts[2].NotePhrases[0].PhraseParentNote.ChildNotes[0].HarmonyPart,
                    Is.EqualTo(2));
            }
        }
    }

    [TestCase("first-pickup", 1)]
    [TestCase("gap-pickup", 1)]
    [TestCase("after-final-end", 0)]
    public void HarmonyAndSoloUseTheirOwnPhraseBoundaries(string scenario, int expectedHarmony)
    {
        var bytes = WriteMidi(MakeSyncTrack(), MakePickupTrack("HARM1", scenario),
            MakePickupTrack("PART VOCALS", scenario));
        var (_, parts) = ParseMidi(bytes);
        using var stream = new MemoryStream(bytes);
        var chart = SongChart.FromMidi(ParseSettings.Default_Midi, MidFileLoader.LoadMidiFile(stream));

        Assert.That(HarmonyContentMask(chart), Is.EqualTo(expectedHarmony));
        Assert.That(parts.HarmonyVocals.SubTracks, Is.EqualTo(expectedHarmony));
        Assert.That(chart.Vocals.Parts[0].NotePhrases, Is.Empty);
        Assert.That(parts.LeadVocals.IsActive(), Is.False);
    }

    private static TrackChunk MakePickupTrack(string name, string scenario)
    {
        var track = new TrackChunk(new SequenceTrackNameEvent(name));
        if (scenario == "gap-pickup")
        {
            track.Events.Add(new NoteOnEvent((SevenBitNumber) 105, (SevenBitNumber) 100));
            track.Events.Add(new NoteOffEvent((SevenBitNumber) 105, (SevenBitNumber) 0) { DeltaTime = 10 });
        }
        if (scenario == "after-final-end")
        {
            track.Events.Add(new NoteOnEvent((SevenBitNumber) 105, (SevenBitNumber) 100));
            track.Events.Add(new NoteOffEvent((SevenBitNumber) 105, (SevenBitNumber) 0) { DeltaTime = 20 });
        }
        track.Events.Add(new NoteOnEvent((SevenBitNumber) 60, (SevenBitNumber) 100)
            { DeltaTime = scenario == "after-final-end" ? 0 : 5 });
        track.Events.Add(new NoteOffEvent((SevenBitNumber) 60, (SevenBitNumber) 0) { DeltaTime = 2 });
        if (scenario != "after-final-end")
        {
            track.Events.Add(new NoteOnEvent((SevenBitNumber) 105, (SevenBitNumber) 100) { DeltaTime = 8 });
            track.Events.Add(new NoteOffEvent((SevenBitNumber) 105, (SevenBitNumber) 0) { DeltaTime = 10 });
        }
        return track;
    }

    internal static int HarmonyContentMask(SongChart chart) => chart.Harmony.Parts
        .Select((part, slot) => part.NotePhrases.Any(phrase => !phrase.IsEmpty) ? 1 << slot : 0).Sum();

    internal static byte[] SparseHarmonyMidi(string scenario, bool reverseTracks = false, bool useVelocityZero = false)
    {
        var tracks = new List<TrackChunk> { MakeSyncTrack(), MakeGuitarTrack() };
        if (scenario == "guitar")
        {
            return WriteMidi(tracks.ToArray());
        }
        if (scenario == "first-pickup")
        {
            tracks.Add(MakePickupTrack("HARM1", scenario));
            return WriteMidi(tracks.ToArray());
        }
        var harmony = new List<TrackChunk>();
        var harm1 = new TrackChunk(new SequenceTrackNameEvent("HARM1"));
        if (scenario != "missing")
        {
            if (scenario != "empty")
            {
                byte marker = useVelocityZero ? (byte) 106 : (byte) 105;
                int startTick = scenario switch
                {
                    "late-window-only" => 40,
                    "short-window-only" => 0,
                    _ => 10,
                };
                harm1.Events.Add(new NoteOnEvent((SevenBitNumber) marker, (SevenBitNumber) 100) { DeltaTime = startTick });
                if (scenario != "unmatched")
                {
                    long length = scenario.StartsWith("zero-", StringComparison.Ordinal) ? 0 : 10;
                    var off = (SevenBitNumber) (scenario == "mismatch" ? (byte) 106 : marker);
                    MidiEvent end = useVelocityZero ? new NoteOnEvent(off, (SevenBitNumber) 0) :
                        new NoteOffEvent(off, (SevenBitNumber) 0);
                    end.DeltaTime = length;
                    harm1.Events.Add(end);
                }
            }
            harmony.Add(harm1);
            if (scenario is "late-window-only" or "short-window-only")
            {
                tracks.Add(harm1);
                return WriteMidi(tracks.ToArray());
            }
        }

        if (scenario == "mixed")
        {
            harmony.Add(MakeVocalTrack("HARM2", 12, 18));
        }
        var (start, endTick) = scenario switch
        {
            "pickup" or "zero-pickup" => (5, 15),
            "disjoint" or "mixed" or "zero-disjoint" => (40, 45),
            _ => (12, 18),
        };
        harmony.Add(MakeVocalTrack("HARM3", start, endTick));
        if (reverseTracks)
        {
            harmony.Reverse();
        }
        tracks.AddRange(harmony);
        return WriteMidi(tracks.ToArray());
    }

    private static TrackChunk MakeVocalTrack(string name, int start, int end) => new(
        new SequenceTrackNameEvent(name),
        new Melanchall.DryWetMidi.Core.LyricEvent("la") { DeltaTime = start },
        new NoteOnEvent((SevenBitNumber) 60, (SevenBitNumber) 100),
        new NoteOffEvent((SevenBitNumber) 60, (SevenBitNumber) 0) { DeltaTime = end - start });

    private static readonly byte[] EmptyTrackChunk = { (byte) 'M', (byte) 'T', (byte) 'r', (byte) 'k', 0x00, 0x00, 0x00, 0x00 };

    private static int LastTrackChunkPosition(byte[] data)
    {
        for (int i = data.Length - 4; i >= 0; i--)
        {
            if (data[i] == 'M' && data[i + 1] == 'T' && data[i + 2] == 'r' && data[i + 3] == 'k')
            {
                return i;
            }
        }
        throw new InvalidDataException("No MTrk chunk");
    }

    private static byte[] WriteMidi(params TrackChunk[] tracks)
    {
        var midi = new MidiFile(tracks)
        {
            TimeDivision = new TicksPerQuarterNoteTimeDivision(Resolution),
        };

        using var stream = new MemoryStream();
        midi.Write(stream);
        return stream.ToArray();
    }

    private static (ScanExpected<long> result, AvailableParts parts) ParseMidi(byte[] data)
    {
        using var stream = new MemoryStream(data);
        using var file = FixedArray.Read(stream, stream.Length);
        var parts = AvailableParts.Default;
        var drumsType = DrumsType.Unknown;

        var result = TestSongEntry.ParseMidiForTest(file, ref parts, ref drumsType);
        return (result, parts);
    }

    private static TrackChunk MakeGuitarTrack()
    {
        return MakeNoteTrack(MidIOHelper.GUITAR_TRACK, MidIOHelper.GUITAR_DIFF_START_LOOKUP[MoonDifficulty.Expert]);
    }

    private static TrackChunk MakeNoteTrack(string trackName, int noteNumber)
    {
        return new TrackChunk(
            new SequenceTrackNameEvent(trackName),
            new NoteOnEvent((SevenBitNumber) (byte) noteNumber, (SevenBitNumber) (byte) MidIOHelper.VELOCITY)
            {
                DeltaTime = 10,
            },
            new NoteOffEvent((SevenBitNumber) (byte) noteNumber, (SevenBitNumber) 0)
            {
                DeltaTime = 90,
            });
    }

    private const string CHART_SONG_SECTION =
        """
        [Song]
        {
          Name = "Chart Name"
          Artist = "Someone"
          Charter = "Unknown Charter"
          Genre = "rock"
          Offset = 0.7
          PreviewStart = 30
          Difficulty = 4
          Resolution = 192
        }
        [SyncTrack]
        {
          0 = TS 4
          0 = B 120000
        }
        [ExpertSingle]
        {
          0 = N 0 0
        }
        """;

    [Test]
    public void ScanChart_TakesWhatSongIniLeavesOutFromChart()
    {
        var entry = ScanChartWithIni(
            """
            [song]
            name = Test
            song_length = 10000
            """,
            CHART_SONG_SECTION
                .Replace("Charter = \"Unknown Charter\"", "Charter = \"Chart Charter\"\n  Album = \"Chart Album\"\n  Year = \", 1999\"")
                .Replace("Genre = \"rock\"", "Genre = \"Metal\"")
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.Name.Original, Is.EqualTo("Test"));
            Assert.That(entry.Artist.Original, Is.EqualTo("Someone"));
            Assert.That(entry.Album.Original, Is.EqualTo("Chart Album"));
            Assert.That(entry.UnmodifiedYear, Is.EqualTo("1999"));
            Assert.That(entry.RawGenre.Original, Is.EqualTo("Metal"));
            Assert.That(entry.Charter.Original, Is.EqualTo("Chart Charter"));
            Assert.That(entry.SongOffsetMilliseconds, Is.EqualTo(700));
            Assert.That(entry.PreviewStartMilliseconds, Is.EqualTo(30000));
        }
    }

    [Test]
    public void ScanChart_LeavesOutChartDefaultCharterAndGenre()
    {
        var entry = ScanChartWithIni(
            """
            [song]
            name = Test
            song_length = 10000
            """
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.Artist.Original, Is.EqualTo("Someone"));
            Assert.That(entry.Charter.Original, Is.EqualTo(SongMetadata.DEFAULT_CHARTER));
            Assert.That(entry.RawGenre.Original, Is.Empty);
        }
    }

    [TestCase("Unknown Charter")]
    [TestCase("Chart Charter")]
    public void ScanChart_TakesSongIniFretsOverChartCharter(string chartCharter)
    {
        var entry = ScanChartWithIni(
            """
            [song]
            name = Test
            frets = Real Charter
            song_length = 10000
            """,
            CHART_SONG_SECTION.Replace("Charter = \"Unknown Charter\"", $"Charter = \"{chartCharter}\"")
        );

        Assert.That(entry.Charter.Original, Is.EqualTo("Real Charter"));
    }

    [Test]
    public void ScanChart_ReadsTwoSongSectionsAsOne()
    {
        var entry = ScanChartWithIni(
            """
            [song]
            name = Test
            charter = Real Charter
            song_length = 10000
            [Song]
            preview_start_time = 0
            """
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.Name.Original, Is.EqualTo("Test"));
            Assert.That(entry.Charter.Original, Is.EqualTo("Real Charter"));
            Assert.That(entry.PreviewStartMilliseconds, Is.EqualTo(0));
        }
    }

    [TestCase("-1", 30000L)]
    [TestCase("45000", 45000L)]
    public void ScanChart_TakesPreviewStartFromChartWhenSongIniLeavesItUnset(string previewStartTime, long expected)
    {
        var entry = ScanChartWithIni(
            $"""
            [song]
            name = Test
            song_length = 10000
            preview_start_time = {previewStartTime}
            """
        );

        Assert.That(entry.PreviewStartMilliseconds, Is.EqualTo(expected));
    }

    [TestCase("", -1L)]
    [TestCase("preview_start_time = -1", -1L)]
    [TestCase("preview_start_time = 0", 0L)]
    public void ScanChart_ReadsChartPreviewStartOfZeroAsNotSet(string previewStartLine, long expected)
    {
        var entry = ScanChartWithIni(
            $"""
            [song]
            name = Test
            song_length = 10000
            {previewStartLine}
            """,
            CHART_SONG_SECTION.Replace("PreviewStart = 30", "PreviewStart = 0")
        );

        Assert.That(entry.PreviewStartMilliseconds, Is.EqualTo(expected));
    }

    [TestCase("-1", 4)]
    [TestCase("2", 2)]
    public void ScanChart_TakesBandDifficultyFromChartWhenSongIniLeavesItUnset(string diffBand, int expected)
    {
        var entry = ScanChartWithIni(
            $"""
            [song]
            name = Test
            song_length = 10000
            diff_band = {diffBand}
            """
        );

        Assert.That(entry.BandDifficulty, Is.EqualTo(expected));
    }

    [TestCase("", -1)]
    [TestCase("diff_band = -1", -1)]
    [TestCase("diff_band = 0", 0)]
    public void ScanChart_ReadsChartDifficultyOfZeroAsNoBandDifficulty(string diffBandLine, int expected)
    {
        var entry = ScanChartWithIni(
            $"""
            [song]
            name = Test
            song_length = 10000
            {diffBandLine}
            """,
            CHART_SONG_SECTION.Replace("Difficulty = 4", "Difficulty = 0")
        );

        Assert.That(entry.BandDifficulty, Is.EqualTo(expected));
    }

    // A delay with a decimal point is not set, so the chart's Offset (0.7 seconds) applies, as with no delay line
    [TestCase("100.5", 700L)]
    [TestCase("0.24", 700L)]
    [TestCase(".5", 700L)]
    [TestCase("100.0", 700L)]
    [TestCase("-12.7", 700L)]
    [TestCase("100", 100L)]
    [TestCase("-12", -12L)]
    [TestCase("0", 700L)]
    public void ScanChart_ReadsDelayWithADecimalPointAsNotSet(string delay, long expected)
    {
        var entry = ScanChartWithIni(
            $"""
            [song]
            name = Test
            song_length = 10000
            delay = {delay}
            """
        );

        Assert.That(entry.SongOffsetMilliseconds, Is.EqualTo(expected));
    }

    // -1 is a valid delay: the audio plays 1 ms earlier, and the chart's Offset (0.7 seconds) doesn't apply
    [Test]
    public void ScanChart_ReadsDelayOfMinusOneAsTheNumberOverChartOffset()
    {
        var entry = ScanChartWithIni(
            """
            [song]
            name = Test
            song_length = 10000
            delay = -1
            """
        );

        Assert.That(entry.SongOffsetMilliseconds, Is.EqualTo(-1L));
    }

    [TestCase("100.5")]
    [TestCase("0.24")]
    [TestCase("-12.7")]
    public void ScanChart_PlaysAtZeroForDelayWithADecimalPointAndNoOffset(string delay)
    {
        var entry = ScanChartWithIni(
            $"""
            [song]
            name = Test
            song_length = 10000
            delay = {delay}
            """,
            CHART_SONG_SECTION.Replace("  Offset = 0.7", "")
        );

        Assert.That(entry.SongOffsetMilliseconds, Is.Zero);
    }

    private static UnpackedIniEntry ScanChartWithIni(string iniText, string chartText = CHART_SONG_SECTION)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"yarg-scan-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string iniPath = Path.Combine(directory, "song.ini");
            File.WriteAllText(iniPath, iniText);
            string chartPath = Path.Combine(directory, "notes.chart");
            File.WriteAllText(chartPath, chartText);

            var collection = new FileCollection(new DirectoryInfo(directory));
            var result = UnpackedIniEntry.ProcessNewEntry(directory, new FileInfo(chartPath), ChartFormat.Chart,
                new FileInfo(iniPath), "", collection);
            Assert.That(result.HasValue, Is.True, $"Expected the scan to succeed, but got {result.Error}.");
            return result.Value;
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static TrackChunk MakeSyncTrack()
    {
        return new TrackChunk(
            new SequenceTrackNameEvent("TEMPO_TRACK"),
            new SetTempoEvent(TempoChange.BpmToMicroSeconds(150)),
            new TimeSignatureEvent(4, 4));
    }

    private static TrackChunk MakeGuitarTrackWithDuplicateNames()
    {
        var green = MidIOHelper.GUITAR_DIFF_START_LOOKUP[MoonDifficulty.Expert];
        var track = new TrackChunk(
            new SequenceTrackNameEvent("unrecognized track name"),
            new SequenceTrackNameEvent(MidIOHelper.GUITAR_TRACK),
            new NoteOnEvent((SevenBitNumber) (byte) green, (SevenBitNumber) (byte) MidIOHelper.VELOCITY)
            {
                DeltaTime = 10,
            },
            new NoteOffEvent((SevenBitNumber) (byte) green, (SevenBitNumber) 0)
            {
                DeltaTime = 90,
            });

        return track;
    }
}
