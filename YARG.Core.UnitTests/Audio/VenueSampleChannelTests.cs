using System.Collections.Generic;
using NUnit.Framework;
using YARG.Core.Audio;

namespace YARG.Core.UnitTests.Audio;

/// <summary>
/// Checks which volume setting a loaded venue sound follows.
/// </summary>
[NonParallelizable]
public class VenueSampleChannelTests
{
    [Test]
    public void VolumeChange_FollowsVenueSettingUntilDisposed()
    {
        var venue = GlobalAudioHandler.StemSettings[SongStem.VenueSample];
        var vox = GlobalAudioHandler.StemSettings[SongStem.VoxSample];
        double venueVolume = venue.VolumeSetting;
        double voxVolume = vox.VolumeSetting;
        try
        {
            var channel = new TestVenueSampleChannel();

            venue.VolumeSetting = 0.25;
            vox.VolumeSetting = 0.75;
            Assert.That(channel.Volumes, Is.EqualTo(new[] { 0.25 }));

            channel.Dispose();
            venue.VolumeSetting = 0.5;
            Assert.That(channel.Volumes, Is.EqualTo(new[] { 0.25 }));
        }
        finally
        {
            venue.VolumeSetting = venueVolume;
            vox.VolumeSetting = voxVolume;
        }
    }

    private sealed class TestVenueSampleChannel : VenueSampleChannel
    {
        public readonly List<double> Volumes = new();

        public TestVenueSampleChannel() : base("test", Array.Empty<byte>()) { }

        protected override void Play_Internal() { }
        protected override void Stop_Internal() { }
        protected override void Pause_Internal() { }
        protected override void Resume_Internal() { }
        protected override void SetVolume_Internal(double volume) => Volumes.Add(volume);
        protected override void SetOutputChannel_Internal(OutputChannel? channel) { }
        protected override bool IsPlaying_Internal() => false;
        protected override bool IsPaused_Internal() => false;
    }
}
