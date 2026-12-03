using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using MoonscraperChartEditor.Song.IO;
using NUnit.Framework;
using System.Text;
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

    private static readonly Instrument[] FourLane = { Instrument.FourLaneDrums };
    private static readonly Instrument[] Pro = { Instrument.FourLaneDrums, Instrument.ProDrums };
    private static readonly Instrument[] FiveLane = { Instrument.FiveLaneDrums };

    [Test]
    public void ScanChart_ReadsFalseFiveLaneDrumsAsNoKey()
    {
        var entry = ScanChartFile("five_lane_drums = False", """
            [ExpertDrums]
            {
              0 = N 1 0
              192 = N 5 0
            }
            """);

        Assert.That(OfferedDrums(entry), Is.EqualTo(FiveLane));
    }

    [Test]
    public void ScanChart_ReadsChartWithCymbalMarkerAfterFiveLaneNoteAsPro()
    {
        var entry = ScanChartFile("", """
            [ExpertDrums]
            {
              0 = N 5 0
              192 = N 2 0
              192 = N 66 0
            }
            """);

        Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
    }

    [Test]
    public void ScanChart_ReadsChartWithProDrumsAndFiveLaneNoteAsPro()
    {
        var entry = ScanChartFile("pro_drums = True", """
            [ExpertDrums]
            {
              0 = N 5 0
              192 = N 2 0
            }
            """);

        Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
    }

    [Test]
    public void ScanChart_CountsFiveLaneNoteOfProChartAsNote()
    {
        var entry = ScanChartFile("", """
            [ExpertDrums]
            {
              0 = N 2 0
              0 = N 66 0
            }
            [HardDrums]
            {
              0 = N 5 0
            }
            """);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
            Assert.That(entry[Instrument.ProDrums].Difficulties, Is.EqualTo(DifficultyMask.Hard | DifficultyMask.Expert));
        }
    }

    [Test]
    public void ScanChart_ReadsMidWithoutTomMarkersOrProDrumsAsFourLane()
    {
        var entry = ScanMidFile("", Note(0, 97), Note(192, 98), Note(384, 99), Note(576, 100));

        Assert.That(OfferedDrums(entry), Is.EqualTo(FourLane));
    }

    [TestCase("diff_drums_real = 3")]
    [TestCase("diff_drums_real = 0")]
    public void ScanChart_ReadsMidWithoutTomMarkersOrProDrumsButWithDiffDrumsRealAsPro(string iniKeys)
    {
        var entry = ScanMidFile(iniKeys, Note(0, 97), Note(192, 98), Note(384, 99), Note(576, 100));

        Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
    }

    [TestCase("diff_drums_real = -1")]
    [TestCase("diff_drums_real = -2")]
    [TestCase("diff_drums_real =")]
    [TestCase("diff_drums_real = abc")]
    public void ScanChart_ReadsMidWithNegativeBlankOrUnreadableDiffDrumsRealAsFourLane(string iniKeys)
    {
        // Only 0 and above count; every negative, blank or unreadable value reads as not set
        var entry = ScanMidFile(iniKeys, Note(0, 97), Note(192, 98), Note(384, 99), Note(576, 100));

        Assert.That(OfferedDrums(entry), Is.EqualTo(FourLane));
    }

    [TestCase("pro_drums = False\ndiff_drums_real = 3")]
    [TestCase("pro_drum = False\ndiff_drums_real = 3")]
    [TestCase("pro_drums =\ndiff_drums_real = 3")]
    [TestCase("pro_drum =\ndiff_drums_real = 3")]
    public void ScanChart_ReadsMidWithAnyProDrumsLineAndDiffDrumsRealAsFourLane(string iniKeys)
    {
        // The key is in the file, so the .mid's pro default for a missing key doesn't apply
        var entry = ScanMidFile(iniKeys, Note(0, 97), Note(192, 98));

        Assert.That(OfferedDrums(entry), Is.EqualTo(FourLane));
    }

    [Test]
    public void ScanChart_ReadsMidWithFiveLaneDrumsAndDiffDrumsRealAsFiveLane()
    {
        var entry = ScanMidFile("five_lane_drums = True\ndiff_drums_real = 3", Note(0, 97), Note(192, 98));

        Assert.That(OfferedDrums(entry), Is.EqualTo(FiveLane));
    }

    [Test]
    public void ScanChart_ReadsMidWithFiveLaneNoteAndDiffDrumsRealAsFiveLane()
    {
        var entry = ScanMidFile("diff_drums_real = 3", Note(0, 101), Note(192, 98));

        Assert.That(OfferedDrums(entry), Is.EqualTo(FiveLane));
    }

    [Test]
    public void ScanChart_ReadsMidWithTomMarkerThatCoversNoteAndDiffDrumsRealAsPro()
    {
        var entry = ScanMidFile("diff_drums_real = 3", Note(0, 98), Note(0, 110));

        Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
    }

    [Test]
    public void ScanChart_ReadsChartWithoutProDrumsButWithDiffDrumsRealAsFourLane()
    {
        // The pro default is the .mid's alone
        var entry = ScanChartFile("diff_drums_real = 3", """
            [ExpertDrums]
            {
              0 = N 1 0
              192 = N 2 0
            }
            """);

        Assert.That(OfferedDrums(entry), Is.EqualTo(FourLane));
    }

    [Test]
    public void ScanChart_ReadsMidWithFalseFiveLaneDrumsAndFiveLaneNoteAsFiveLane()
    {
        var entry = ScanMidFile("five_lane_drums = False", Note(0, 101), Note(192, 98));

        Assert.That(OfferedDrums(entry), Is.EqualTo(FiveLane));
    }

    [Test]
    public void ScanChart_ReadsMidWithProDrumsAndFiveLaneNoteAsPro()
    {
        var entry = ScanMidFile("pro_drums = True", Note(0, 101), Note(192, 98));

        Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
    }

    [Test]
    public void ScanChart_ReadsMidWithTomMarkerAfterFiveLaneNoteAsPro()
    {
        var entry = ScanMidFile("", Note(0, 101), Note(192, 98), Note(192, 110));

        Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
    }

    [Test]
    public void ScanChart_CountsFiveLaneNoteOfProMidAsNote()
    {
        // 89 is Hard's 5-lane green
        var entry = ScanMidFile("", Note(0, 98), Note(0, 110), Note(192, 89));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
            Assert.That(entry[Instrument.ProDrums].Difficulties, Is.EqualTo(DifficultyMask.Hard | DifficultyMask.Expert));
        }
    }

    [Test]
    public void ScanChart_ReadsMidWithTomMarkerThatCoversNoNoteAsFourLane()
    {
        var entry = ScanMidFile("", Note(0, 98), Note(384, 110));

        Assert.That(OfferedDrums(entry), Is.EqualTo(FourLane));
    }

    [Test]
    public void ScanChart_TomMarkerDoesNotCoverNoteOnItsEndTick()
    {
        // The note at 192 starts before the marker ends in the file, but on the marker's end tick
        var entry = ScanMidFile("", On(0, 110), On(192, 98), Off(192, 110), Off(240, 98));

        Assert.That(OfferedDrums(entry), Is.EqualTo(FourLane));
    }

    [Test]
    public void ScanChart_TomMarkerCoversKick()
    {
        var entry = ScanMidFile("", Note(0, 96), Note(0, 110), Note(192, 98));

        Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
    }

    [Test]
    public void ScanChart_TomMarkerOfLengthZeroCoversNoteAfterItOnItsTick()
    {
        var entry = ScanMidFile("", On(0, 110), Off(0, 110), On(0, 98), Off(192, 98));

        Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
    }

    [TestCase(1)]
    [TestCase(9)]
    public void ScanChart_TomMarkerCoversNoteOfItsColorHeldIntoIt(long ticksBefore)
    {
        // 98 is Expert's yellow note, 110 the yellow tom marker
        var entry = ScanMidFile("", On(500 - ticksBefore, 98), Off(700, 98), Note(500, 110));

        Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
    }

    [Test]
    public void ScanChart_TomMarkerCoversHeldNoteOfAnyDifficulty()
    {
        // 74 is Medium's yellow note
        var entry = ScanMidFile("", On(495, 74), Off(700, 74), Note(500, 110));

        Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
    }

    [TestCase(10, 700, 98, TestName = "ScanChart_TomMarkerDoesNotCoverNoteThatStartedTenTicksBefore")]
    [TestCase(5, 500, 98, TestName = "ScanChart_TomMarkerDoesNotCoverNoteThatEndsOnItsStartTick")]
    [TestCase(5, 499, 98, TestName = "ScanChart_TomMarkerDoesNotCoverNoteThatEndsBeforeIt")]
    [TestCase(5, 700, 99, TestName = "ScanChart_TomMarkerDoesNotCoverHeldNoteOfAnotherColor")]
    [TestCase(5, 700, 97, TestName = "ScanChart_TomMarkerDoesNotCoverHeldRedNote")]
    public void ScanChart_TomMarkerDoesNotCoverOtherHeldNotes(long ticksBefore, long offTick, int note)
    {
        var entry = ScanMidFile("", On(500 - ticksBefore, note), Off(offTick, note), Note(500, 110));

        Assert.That(OfferedDrums(entry), Is.EqualTo(FourLane));
    }

    [Test]
    public void ScanChart_TomMarkerDoesNotCoverNoteHeldFromTickZero()
    {
        var entry = ScanMidFile("", On(0, 98), Off(700, 98), Note(5, 110));

        Assert.That(OfferedDrums(entry), Is.EqualTo(FourLane));
    }

    [Test]
    public void ScanChart_DrumsTrackAfterEliteDrumsTrackSetsDrumType()
    {
        // 76 is an Expert Elite Drums note
        var entry = ScanMidFile("",
            MakeNoteTrack(MidIOHelper.ELITE_DRUMS_TRACK, Note(0, 76)),
            MakeNoteTrack(MidIOHelper.DRUMS_TRACK, Note(0, 101), Note(192, 98)));

        Assert.That(OfferedDrums(entry), Is.EqualTo(FiveLane));
    }

    [Test]
    public void ScanChart_ReadsEliteDrumsDownchartWithoutDrumsTrackAsPro()
    {
        var entry = ScanMidFile("", MakeNoteTrack(MidIOHelper.ELITE_DRUMS_TRACK, Note(0, 76)));

        Assert.That(OfferedDrums(entry), Is.EqualTo(Pro));
    }

    private static Instrument[] OfferedDrums(SongEntry entry)
    {
        return new[] { Instrument.FourLaneDrums, Instrument.ProDrums, Instrument.FiveLaneDrums }
            .Where(entry.HasInstrument)
            .ToArray();
    }

    private static SongEntry ScanChartFile(string iniKeys, string drumSections)
    {
        string chart = $$"""
            [Song]
            {
              Resolution = {{Resolution}}
            }
            [SyncTrack]
            {
              0 = TS 4
              0 = B 120000
            }
            {{drumSections}}
            """;
        return ScanSongFolder("notes.chart", ChartFormat.Chart, Encoding.UTF8.GetBytes(chart), iniKeys);
    }

    private readonly record struct DrumEvent(long Tick, int Note, bool IsOn);

    private static DrumEvent[] Note(long tick, int note)
    {
        return new[] { new DrumEvent(tick, note, true), new DrumEvent(tick + Resolution / 4, note, false) };
    }

    private static DrumEvent[] On(long tick, int note) => new[] { new DrumEvent(tick, note, true) };

    private static DrumEvent[] Off(long tick, int note) => new[] { new DrumEvent(tick, note, false) };

    private static SongEntry ScanMidFile(string iniKeys, params DrumEvent[][] drumEvents)
    {
        return ScanMidFile(iniKeys, MakeNoteTrack(MidIOHelper.DRUMS_TRACK, drumEvents));
    }

    private static SongEntry ScanMidFile(string iniKeys, params TrackChunk[] tracks)
    {
        var midi = new MidiFile(tracks.Prepend(MakeSyncTrack()))
        {
            TimeDivision = new TicksPerQuarterNoteTimeDivision(Resolution),
        };
        using var stream = new MemoryStream();
        midi.Write(stream);
        return ScanSongFolder("notes.mid", ChartFormat.Mid, stream.ToArray(), iniKeys);
    }

    // Writes the events in the order given at each tick
    private static TrackChunk MakeNoteTrack(string name, params DrumEvent[][] noteEvents)
    {
        var track = new TrackChunk(new SequenceTrackNameEvent(name));
        long previousTick = 0;
        foreach (var (tick, note, isOn) in noteEvents.SelectMany(events => events).OrderBy(item => item.Tick))
        {
            MidiEvent midiEvent = isOn
                ? new NoteOnEvent((SevenBitNumber) (byte) note, (SevenBitNumber) 100)
                : new NoteOffEvent((SevenBitNumber) (byte) note, (SevenBitNumber) 0);
            midiEvent.DeltaTime = tick - previousTick;
            previousTick = tick;
            track.Events.Add(midiEvent);
        }
        return track;
    }

    private static SongEntry ScanSongFolder(string chartName, ChartFormat format, byte[] chart, string iniKeys)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"yarg-drums-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string chartPath = Path.Combine(directory, chartName);
            File.WriteAllBytes(chartPath, chart);
            string iniPath = Path.Combine(directory, "song.ini");
            File.WriteAllText(iniPath, $"[song]\nname = Drums\nsong_length = 1000\n{iniKeys}\n");

            var collection = new FileCollection(new DirectoryInfo(directory));
            var result = UnpackedIniEntry.ProcessNewEntry(directory, new FileInfo(chartPath), format, new FileInfo(iniPath), "", collection);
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
