using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using YARG.Core.Game;
using YARG.Core.IO;

namespace YARG.Core.UnitTests.Game;

public class YargProfileEnginePresetTests
{
    private static YargProfile JsonRoundTrip(YargProfile profile)
    {
        return JsonConvert.DeserializeObject<YargProfile>(JsonConvert.SerializeObject(profile))!;
    }

    [Test]
    public void EachGameModeKeepsItsOwnEnginePreset()
    {
        var profile = new YargProfile { GameMode = GameMode.FiveFretGuitar };
        profile.EnginePreset = EnginePreset.Casual.Id;

        profile.GameMode = GameMode.FourLaneDrums;
        Assert.That(profile.EnginePreset, Is.EqualTo(EnginePreset.Default.Id));
        profile.EnginePreset = EnginePreset.Precision.Id;

        profile.GameMode = GameMode.FiveFretGuitar;
        Assert.That(profile.EnginePreset, Is.EqualTo(EnginePreset.Casual.Id));

        profile.GameMode = GameMode.FourLaneDrums;
        Assert.That(profile.EnginePreset, Is.EqualTo(EnginePreset.Precision.Id));
    }

    [Test]
    public void EnginePresetsOfAllGameModesPersist()
    {
        var profile = new YargProfile { GameMode = GameMode.FiveFretGuitar };
        profile.EnginePreset = EnginePreset.Casual.Id;
        profile.GameMode = GameMode.FourLaneDrums;
        profile.EnginePreset = EnginePreset.Precision.Id;

        var reopened = JsonRoundTrip(profile);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reopened.GameMode, Is.EqualTo(GameMode.FourLaneDrums));
            Assert.That(reopened.EnginePreset, Is.EqualTo(EnginePreset.Precision.Id));
            reopened.GameMode = GameMode.FiveFretGuitar;
            Assert.That(reopened.EnginePreset, Is.EqualTo(EnginePreset.Casual.Id));
            reopened.GameMode = GameMode.ProKeys;
            Assert.That(reopened.EnginePreset, Is.EqualTo(EnginePreset.Default.Id));
        }
    }

    [Test]
    public void ProfileSavedWithOneEnginePresetUsesItForEveryGameMode()
    {
        // The property order is deliberate: the preset must not depend on GameMode being read first
        string json = JsonConvert.SerializeObject(new
        {
            Name = "Old profile", EnginePreset = EnginePreset.Precision.Id, GameMode = (int) GameMode.FiveLaneDrums,
        });

        var profile = JsonConvert.DeserializeObject<YargProfile>(json)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(profile.EnginePreset, Is.EqualTo(EnginePreset.Precision.Id));
            profile.GameMode = GameMode.FiveFretGuitar;
            Assert.That(profile.EnginePreset, Is.EqualTo(EnginePreset.Precision.Id));
        }
    }

    [Test]
    public void SavedProfileStillCarriesTheCurrentPresetForOlderVersions()
    {
        var profile = new YargProfile { GameMode = GameMode.FiveFretGuitar };
        profile.EnginePreset = EnginePreset.Casual.Id;
        profile.GameMode = GameMode.FourLaneDrums;
        profile.EnginePreset = EnginePreset.Precision.Id;
        profile.GameMode = GameMode.FiveFretGuitar;

        var json = JObject.Parse(JsonConvert.SerializeObject(profile));

        Assert.That(json.Value<string>("EnginePreset"), Is.EqualTo(EnginePreset.Casual.Id.ToString()));
    }

    [Test]
    public void PlaybackCloneDoesNotShareEnginePresets()
    {
        var profile = new YargProfile { GameMode = GameMode.FiveFretGuitar };
        profile.EnginePreset = EnginePreset.Casual.Id;

        var clone = profile.CloneForPlayback();
        clone.EnginePreset = EnginePreset.Precision.Id;

        Assert.That(profile.EnginePreset, Is.EqualTo(EnginePreset.Casual.Id));
    }

    [Test]
    public void ReplayProfileKeepsTheEnginePresetOfItsGameMode()
    {
        var profile = new YargProfile
        {
            GameMode = GameMode.FourLaneDrums,
            CurrentInstrument = Instrument.FourLaneDrums,
        };
        profile.EnginePreset = EnginePreset.Precision.Id;

        using var bytes = new MemoryStream();
        using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
        {
            profile.Serialize(writer);
        }

        using var buffer = FixedArray<byte>.Alloc((int) bytes.Length);
        bytes.ToArray().CopyTo(buffer.Span);
        var stream = new FixedArrayStream(buffer);
        var replayed = new YargProfile(ref stream);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(replayed.GameMode, Is.EqualTo(GameMode.FourLaneDrums));
            Assert.That(replayed.EnginePreset, Is.EqualTo(EnginePreset.Precision.Id));
        }
    }
}
