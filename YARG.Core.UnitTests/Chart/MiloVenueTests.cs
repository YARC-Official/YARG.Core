using System.Buffers.Binary;
using System.Text;
using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.UnitTests.IO.Milo;
using YARG.Core.UnitTests.Song;

namespace YARG.Core.UnitTests.Chart;

public class MiloVenueTests
{
    [Test]
    public void FirstEventOfEveryTrackIsLoaded()
    {
        byte[] animation =
        [
            .. CreateTrack("lightpreset_interp", 5, ("verse", 0f), ("chorus", 60f)),
            .. CreateTrack("stagekit_fog", 13, ("on", 30f), ("off", 90f)),
            .. CreateTrack("world_event", 13, ("bonusfx", 120f)),
        ];
        var venue = LoadVenue(animation);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(venue.LightingEvents.Select(e => e.Time), Is.EqualTo(new[] { 0.0, 2.0 }));
            Assert.That(venue.StageEvents.Select(e => e.Effect),
                Is.EqualTo(new[] { StageEffect.FogOn, StageEffect.FogOff, StageEffect.BonusFx }));
        }
    }

    [Test]
    public void TrackAfterAnUnsupportedTrackIsLoadedWhole()
    {
        byte[] animation =
        [
            .. CreateTrack("bass_intensity", 13, ("idle", 0f)),
            .. CreateTrack("stagekit_fog", 13, ("on", 30f), ("off", 90f)),
        ];
        var venue = LoadVenue(animation);

        Assert.That(venue.StageEvents.Select(e => e.Effect),
            Is.EqualTo(new[] { StageEffect.FogOn, StageEffect.FogOff }));
    }

    [Test]
    public void SingalongRepeatedInTwoPartsIsLoadedOncePerPerformer()
    {
        byte[] singalong = CreateLipsync("singalong", startFrame: 30, endFrame: 90);
        var venue = LoadVenue([],
            new YARGMiloReaderTests.MiloFileSpec("entry_1", "part2.lipsync", singalong),
            new YARGMiloReaderTests.MiloFileSpec("entry_2", "part3.lipsync", singalong));

        Assert.That(venue.PerformerEvents.Select(e => (e.Performer, e.Time, e.TimeLength, e.Tick, e.TickLength)),
            Is.EquivalentTo(new[]
            {
                (Performer.Guitar, 1.0, 2.0, 960u, 1920u),
                (Performer.Bass, 1.0, 2.0, 960u, 1920u),
                (Performer.Drums, 1.0, 2.0, 960u, 1920u),
            }));
    }

    [Test]
    public void InterleavedPerformerOnOffEventsArePairedByKind()
    {
        byte[] animation = CreateTrack("part2_sing", 13,
            ("on", 30f), ("singalong_on", 60f), ("off", 90f), ("singalong_off", 120f));
        var venue = LoadVenue(animation);

        Assert.That(venue.PerformerEvents.Select(e => (e.Type, e.Performer, e.Time, e.TimeLength, e.Tick, e.TickLength)),
            Is.EqualTo(new[]
            {
                (PerformerEventType.Singalong, Performer.Guitar, 1.0, 2.0, 960u, 1919u),
                (PerformerEventType.Singalong, Performer.Guitar, 2.0, 2.0, 1920u, 1919u),
            }));
    }

    [Test]
    public void DuplicatePerformerOnAndUnpairedOffAreIgnored()
    {
        byte[] animation = CreateTrack("spot_guitar", 13,
            ("off", 15f), ("on", 30f), ("on", 45f), ("off", 60f), ("off", 75f), ("on", 90f));
        var venue = LoadVenue(animation);

        Assert.That(venue.PerformerEvents.Select(e => (e.Type, e.Performer, e.Time, e.TimeLength, e.Tick, e.TickLength)),
            Is.EqualTo(new[]
            {
                (PerformerEventType.Spotlight, Performer.Guitar, 1.0, 1.0, 960u, 959u),
            }));
    }

    [Test]
    public void PerformerEventsFromDifferentTracksArePairedSeparately()
    {
        byte[] animation =
        [
            .. CreateTrack("spot_guitar", 13, ("on", 30f), ("off", 90f)),
            .. CreateTrack("spot_bass", 13, ("on", 30f), ("off", 60f)),
        ];
        var venue = LoadVenue(animation);

        Assert.That(venue.PerformerEvents.Select(e => (e.Performer, e.Time, e.TimeLength)),
            Is.EquivalentTo(new[]
            {
                (Performer.Guitar, 1.0, 2.0),
                (Performer.Bass, 1.0, 1.0),
            }));
    }

    private static byte[] CreateLipsync(string viseme, int startFrame, int endFrame)
    {
        var bytes = new List<byte>(new byte[17]);
        AddUInt32(bytes, 1);
        AddUInt32(bytes, (uint) viseme.Length);
        bytes.AddRange(Encoding.UTF8.GetBytes(viseme));
        AddUInt32(bytes, (uint) endFrame + 1);
        AddUInt32(bytes, 2);
        for (int frame = 0; frame <= endFrame; frame++)
        {
            if (frame == startFrame || frame == endFrame)
            {
                bytes.AddRange(new byte[] { 1, 0, (byte) (frame == startFrame ? 255 : 0) });
            }
            else
            {
                bytes.Add(0);
            }
        }

        return bytes.ToArray();
    }

    private static MiloVenue LoadVenue(byte[] animation, params YARGMiloReaderTests.MiloFileSpec[] lipsyncFiles)
    {
        var root = new YARGMiloReaderTests.MiloDirectorySpec
        {
            Name = "root",
            Files = { new YARGMiloReaderTests.MiloFileSpec("entry_0", "song.anim", animation) },
        };

        foreach (var file in lipsyncFiles)
        {
            root.Files.Add(file);
        }

        var song = new TestSongEntry();
        song.SetMiloData(YARGMiloReaderTests.CreateMiloFile(root));

        var chart = new SongChart(480);
        chart.SyncTrack.Tempos.Add(new TempoChange(120, 0, 0));

        var venue = new MiloVenue(chart, song);
        venue.Load();
        return venue;
    }

    private static byte[] CreateTrack(string identifier, int padding, params (string Name, float Frame)[] events)
    {
        var bytes = new List<byte>(Encoding.UTF8.GetBytes(identifier));
        bytes.AddRange(new byte[padding]);
        AddUInt32(bytes, (uint) events.Length);
        foreach (var (name, frame) in events)
        {
            AddUInt32(bytes, (uint) name.Length);
            bytes.AddRange(Encoding.UTF8.GetBytes(name));
            AddUInt32(bytes, BitConverter.SingleToUInt32Bits(frame));
        }

        return bytes.ToArray();
    }

    private static void AddUInt32(List<byte> bytes, uint value)
    {
        var buffer = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, value);
        bytes.AddRange(buffer);
    }
}