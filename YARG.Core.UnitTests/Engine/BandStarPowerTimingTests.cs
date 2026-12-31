using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Engine;
using YARG.Core.Engine.Guitar.Engines;
using YARG.Core.Game;
using YARG.Core.Input;

namespace YARG.Core.UnitTests.Engine;

public class BandStarPowerTimingTests
{
    private const double Activation = 1.012;

    [Test]
    public void BonusUsesInputTime(
        [Values(60, 120)] int fps,
        [Values] bool bassFirst,
        [Values(-.025, 0, .025)] double offset,
        [Values(1.004, Activation, 1.015, 9.004, 9.015)] double hit)
    {
        var band = new Band(hit, bassFirst, offset);
        band.Play(fps);

        Assert.That(band.Guitar.StarPowerActivationTime, Is.EqualTo(Activation));
        Assert.That(band.Guitar.StarPowerEndTime, Is.InRange(9.004, 9.015));
        Assert.That(band.Bass.BaseStats.NotesHit, Is.EqualTo(1));
        bool powered = hit >= Activation && hit < band.Guitar.StarPowerEndTime;
        Assert.That(band.Bass.BaseStats.BandBonusScore, Is.EqualTo(powered ? 50 : 0));
    }

    [Test]
    public void OverlappingActivationsCountPersonalPowerOnce([Values] bool bassFirst)
    {
        var band = new Band(1.015, bassFirst);
        band.Play(60, powerBass: true);

        Assert.That(band.Bass.BaseStats.TotalScore, Is.EqualTo(100));
        Assert.That(band.Bass.BaseStats.BandBonusScore, Is.EqualTo(100));
    }

    [Test]
    public void ResetDiscardsPendingBonuses()
    {
        var band = new Band(1.015, true);
        band.Play(60, stopAfterFirstActivation: true);
        band.Bass.Reset();
        band.Guitar.Reset();
        band.Manager.ResetState();
        band.Play(60);

        Assert.That(band.Bass.BaseStats.BandBonusScore, Is.EqualTo(50));
    }

    private sealed class Band
    {
        public readonly EngineManager Manager = new();
        public readonly YargFiveFretGuitarEngine Guitar;
        public readonly YargFiveFretGuitarEngine Bass;
        private readonly double _hit;
        private readonly double _offset;

        public Band(double hit, bool bassFirst, double offset = 0)
        {
            _hit = hit;
            _offset = offset;
            var chart = new SongChart(480);
            chart.SyncTrack.Tempos.Add(new TempoChange(120, 0, 0));
            chart.SyncTrack.TimeSignatures.Add(new TimeSignatureChange(4, 4, 0, 0, 0, 0, 0, 0));

            YargFiveFretGuitarEngine Register(bool bass)
            {
                double time = bass ? hit + offset : 2;
                var note = new GuitarNote(FiveFretGuitarFret.Green, GuitarNoteType.Strum, GuitarNoteFlags.None,
                    NoteFlags.None, time, 0, (uint) Math.Round(time * 960), 0);
                var track = new InstrumentDifficulty<GuitarNote>(bass ? Instrument.FiveFretBass : Instrument.FiveFretGuitar,
                    Difficulty.Expert, new() { note }, new(), new());
                var parameters = EnginePreset.Default.FiveFretGuitar.Create(
                    EngineTester.StarMultiplierThresholds, EngineTester.SoloBonusStarMultiplierThresholds, bass);
                var engine = new YargFiveFretGuitarEngine(track, chart.SyncTrack, parameters, false);
                engine.SetSpeed(1);
                Manager.Register(engine, track, chart, RockMeterPreset.Normal, bass ? offset : 0);
                return engine;
            }

            var first = Register(bassFirst);
            var second = Register(!bassFirst);
            Guitar = bassFirst ? second : first;
            Bass = bassFirst ? first : second;
            Manager.InitializeHappiness(true);
        }

        public void Play(int fps, bool powerBass = false, bool stopAfterFirstActivation = false)
        {
            // Seed half a bar without relying on chart-specific unison detection.
            Guitar.AwardUnisonBonus();
            Guitar.AwardUnisonBonus();
            if (powerBass)
            {
                Bass.AwardUnisonBonus();
                Bass.AwardUnisonBonus();
            }

            // The two events 8 ms apart share a frame at 60 Hz, but not at 120 Hz.
            for (int frame = 0; frame <= 10 * fps; frame++)
            {
                double now = (double) frame / fps;
                void Queue(YargFiveFretGuitarEngine engine, double time, GuitarAction action)
                {
                    if (time > now || time <= (double) (frame - 1) / fps) return;
                    var input = GameInput.Create(time + (engine == Bass ? _offset : 0), action, true);
                    engine.QueueInput(ref input);
                }

                Queue(Bass, _hit - .05, GuitarAction.Fret1);
                if (powerBass) Queue(Bass, 1.004, GuitarAction.StarPower);
                Queue(Bass, _hit, GuitarAction.StrumDown);
                Queue(Guitar, Activation, GuitarAction.StarPower);
                Queue(Guitar, 1.95, GuitarAction.Fret1);
                Queue(Guitar, 2, GuitarAction.StrumDown);
                Manager.UpdateEngines(now);
                if (stopAfterFirstActivation && now >= Activation) break;
            }
        }
    }
}
