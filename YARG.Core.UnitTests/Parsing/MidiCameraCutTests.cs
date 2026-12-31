using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Parsing;

namespace YARG.Core.UnitTests.Parsing
{
    using static MoonscraperChartEditor.Song.IO.MidIOHelper;
    using MidiTextEvent = Melanchall.DryWetMidi.Core.TextEvent;
    using CameraCutSubject = CameraCutEvent.CameraCutSubject;

    public class MidiCameraCutTests
    {
        private const short RESOLUTION = 480;

        [TestCase("[do_directed_cut directed_vocals_cam]", CameraCutSubject.Vocals)]
        [TestCase("[do_directed_cut directed_guitar_cls]", CameraCutSubject.GuitarCloseup)]
        [TestCase("[do_directed_cut directed_drums_kd]", CameraCutSubject.DrumsKick)]
        [TestCase("[do_directed_cut directed_bass_cls]", CameraCutSubject.BassCloseup)]
        [TestCase("[do_optional_cut directed_guitar_cls]", CameraCutSubject.GuitarCloseup)]
        [TestCase("[directed_vocals_cls]", CameraCutSubject.Vocals)]
        [TestCase("[directed_drums_kd]", CameraCutSubject.DrumsKick)]
        [TestCase("[coop_g_near]", CameraCutSubject.Guitar)]
        public void DirectedCutTextSelectsItsSubject(string cutText, CameraCutSubject expectedSubject)
        {
            var chart = ParseVenueTextEvents("[coop_all_far]", cutText, "[coop_all_far]");

            Assert.That(chart.VenueTrack.CameraCuts, Has.Count.GreaterThanOrEqualTo(2));
            Assert.That(chart.VenueTrack.CameraCuts[1].Subject, Is.EqualTo(expectedSubject));
        }

        [Test]
        public void LastCutIsParsed()
        {
            var chart = ParseVenueTextEvents("[coop_all_far]", "[coop_g_near]");

            Assert.That(chart.VenueTrack.CameraCuts, Has.Count.EqualTo(2));
            Assert.That(chart.VenueTrack.CameraCuts[^1].Subject, Is.EqualTo(CameraCutSubject.Guitar));
        }

        private static SongChart ParseVenueTextEvents(params string[] venueTextEvents)
        {
            var tempoTrack = new TrackChunk(new SetTempoEvent(500000));

            var venueTrack = new TrackChunk(new SequenceTrackNameEvent(VENUE_TRACK));
            using (var venueEvents = venueTrack.ManageTimedEvents())
            {
                for (int i = 0; i < venueTextEvents.Length; i++)
                {
                    venueEvents.Objects.Add(new TimedEvent(new MidiTextEvent(venueTextEvents[i]), (i + 1) * RESOLUTION * 4));
                }
            }

            var midi = new MidiFile(tempoTrack, venueTrack)
            {
                TimeDivision = new TicksPerQuarterNoteTimeDivision(RESOLUTION)
            };

            return SongChart.FromMidi(ParseSettings.Default_Midi, midi);
        }
    }
}
