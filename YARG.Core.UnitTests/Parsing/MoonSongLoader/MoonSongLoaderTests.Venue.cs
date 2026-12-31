using System.Linq;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MoonscraperChartEditor.Song;
using MoonscraperChartEditor.Song.IO;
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

        [Test]
        public void PerformersOnTheSameTickKeepTheirOwnLengths()
        {
            var song = CreateSong();
            song.venue.Add(new MoonVenue(VenueLookup.Type.Spotlight, VenueLookup.VENUE_PERFORMER_GUITAR, TICKS(1), TICKS(1)));
            song.venue.Add(new MoonVenue(VenueLookup.Type.Spotlight, VenueLookup.VENUE_PERFORMER_BASS, TICKS(1), TICKS(4)));
            song.venue.Add(new MoonVenue(VenueLookup.Type.Singalong, VenueLookup.VENUE_PERFORMER_DRUMS, TICKS(6), TICKS(2)));

            var events = new MoonSongLoader(song, ParseSettings.Default).LoadVenueTrack().Performer
                .Select(ev => (ev.Type, ev.Performer, ev.Tick, ev.TickLength)).ToArray();

            Assert.That(events, Is.EqualTo(new[]
            {
                (PerformerEventType.Spotlight, Performer.Guitar, TICKS(1), TICKS(1)),
                (PerformerEventType.Spotlight, Performer.Bass, TICKS(1), TICKS(4)),
                (PerformerEventType.Singalong, Performer.Drums, TICKS(6), TICKS(2)),
            }));
        }

        [Test]
        public void SpotlightsFromMidiAreLoaded()
        {
            var chart = LoadMidiVenue((37, 480, 1920), (39, 480, 960), (87, 2400, 480));

            Assert.That(chart.VenueTrack.Performer.Select(ev => (ev.Type, ev.Performer, ev.Tick, ev.TickLength)),
                Is.EquivalentTo(new[]
                {
                    (PerformerEventType.Spotlight, Performer.Bass, 480u, 1920u),
                    (PerformerEventType.Spotlight, Performer.Guitar, 480u, 960u),
                    (PerformerEventType.Singalong, Performer.Guitar, 2400u, 480u),
                }));
        }

        [Test]
        public void SimultaneousCameraCutsUseTheLongestCut()
        {
            var chart = LoadMidiVenue((61, 480, 480), (63, 480, 1440), (62, 2400, 480));

            Assert.That(chart.VenueTrack.CameraCuts.Select(cut => (cut.Tick, cut.TickLength, cut.RandomChoices.Count)),
                Is.EqualTo(new[] { (480u, 1440u, 2), (2400u, 480u, 0) }));
        }

        private static SongChart LoadMidiVenue(params (int Note, long Tick, long Length)[] notes)
        {
            var track = new TrackChunk(new SequenceTrackNameEvent(MidIOHelper.VENUE_TRACK));
            using (var manager = track.ManageNotes())
            {
                foreach (var (note, tick, length) in notes)
                {
                    manager.Objects.Add(new Note((SevenBitNumber) note, length, tick));
                }
            }

            var midi = new MidiFile(new TrackChunk(new SetTempoEvent(500000)), track)
            {
                TimeDivision = new TicksPerQuarterNoteTimeDivision(480)
            };
            return SongChart.FromMidi(ParseSettings.Default_Midi, midi);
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
