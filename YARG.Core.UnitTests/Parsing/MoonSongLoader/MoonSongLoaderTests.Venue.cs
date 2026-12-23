using System.Linq;
using MoonscraperChartEditor.Song;
using NUnit.Framework;
using YARG.Core.Chart;

namespace YARG.Core.UnitTests.Parsing
{
    using static MoonSongLoaderTests;

    /// <summary>
    /// Checks loading of text-based venue visual effects.
    /// </summary>
    public class MoonSongLoaderTests_Venue
    {
        [Test]
        public void FirstTextEffect_IsLoaded()
        {
            var events = LoadEffects((1, VenueLookup.VENUE_POSTPROCESS_BLOOM), (2, VenueLookup.VENUE_POSTPROCESS_DEFAULT));

            Assert.That(events, Is.EqualTo(new[]
            {
                (PostProcessingType.Bloom, TICKS(1), 0u),
                (PostProcessingType.Default, TICKS(2), 0u),
            }));
        }

        [Test]
        public void OnlyTextEffect_IsLoaded()
        {
            var events = LoadEffects((1, VenueLookup.VENUE_POSTPROCESS_BLOOM));

            Assert.That(events, Is.EqualTo(new[] { (PostProcessingType.Bloom, TICKS(1), 0u) }));
        }

        private static (PostProcessingType Type, uint Tick, uint TickLength)[] LoadEffects(
            params (double Beat, string Text)[] effects)
        {
            var song = CreateSong();
            foreach (var (beat, text) in effects)
            {
                song.venue.Add(new MoonVenue(VenueLookup.Type.PostProcessing, text, TICKS(beat)));
            }

            return new MoonSongLoader(song, ParseSettings.Default).LoadVenueTrack().PostProcessing
                .Select(effect => (effect.Type, effect.Tick, effect.TickLength)).ToArray();
        }
    }
}
