using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Engine;
using YARG.Core.Engine.Guitar.Engines;
using YARG.Core.Game;
using YARG.Core.Input;

namespace YARG.Core.UnitTests.Engine;

public class StarPowerActivationTimingTests : EngineTester
{
    [Test]
    public void HeldInputActivatesOnUnisonAward([Values(false, true)] bool bot)
    {
        var (engine, _) = CreateEngine(EnginePreset.Default.FiveFretGuitar.Create(
            StarMultiplierThresholds, SoloBonusStarMultiplierThresholds, false), bot, false);
        engine.AwardUnisonBonus();
        if (!bot)
        {
            var input = GameInput.Create(1.4, GuitarAction.StarPower, true);
            engine.QueueInput(ref input);
        }

        // The manager advances all participants to the decision time before awarding SP.
        const double decisionTime = 1.58354;
        engine.Update(decisionTime);
        Assert.That(engine.BaseStats.IsStarPowerActive, Is.False);
        engine.AwardUnisonBonus();
        engine.Update(1.6);

        Assert.That(engine.StarPowerActivationTime, Is.EqualTo(decisionTime));
        Assert.That(engine.BaseStats.StarPowerActivationCount, Is.EqualTo(1));
    }

    [Test]
    public void PhraseCompletingNoteScoresBeforeHeldActivation([Values] bool bot)
    {
        var sync = new SyncTrack(480);
        sync.Tempos.Add(new TempoChange(120, 0, 0));
        sync.TimeSignatures.Add(new TimeSignatureChange(4, 4, 0, 0, 0, 0, 0, 0));
        var note = new GuitarNote(FiveFretGuitarFret.Green, GuitarNoteType.Strum, GuitarNoteFlags.None,
            NoteFlags.StarPower | NoteFlags.StarPowerStart | NoteFlags.StarPowerEnd, 1, 0, 960, 0);
        var notes = new InstrumentDifficulty<GuitarNote>(Instrument.FiveFretGuitar, Difficulty.Expert,
            [note], new(), new());
        var parameters = EnginePreset.Default.FiveFretGuitar.Create(
            StarMultiplierThresholds, SoloBonusStarMultiplierThresholds, false);
        var engine = new YargFiveFretGuitarEngine(notes, sync, parameters, bot);
        engine.AwardUnisonBonus();
        if (!bot)
        {
            var power = GameInput.Create(.8, GuitarAction.StarPower, true);
            var fret = GameInput.Create(.95, GuitarAction.Fret1, true);
            var strum = GameInput.Create(1, GuitarAction.StrumDown, true);
            engine.QueueInput(ref power);
            engine.QueueInput(ref fret);
            engine.QueueInput(ref strum);
        }

        engine.Update(1.01);
        Assert.That(engine.BaseStats.TotalScore, Is.EqualTo(50));
        Assert.That(engine.StarPowerActivationTime, Is.EqualTo(1));
        Assert.That(engine.BaseStats.StarPowerActivationCount, Is.EqualTo(1));
    }

    [Test]
    public void GuitarAndBassBotsScoreIdenticallyAcrossFrameRates()
    {
        var chart = GetChart();
        var baseline = Play(chart, 60);
        Assert.That(baseline.Activations, Has.All.Not.Empty);
        foreach (int fps in new[] { 30, 120, 144 })
        {
            var other = Play(chart, fps);
            Assert.That(other.Activations, Is.EqualTo(baseline.Activations), $"Activation times at {fps} Hz");
            Assert.That(other.Scores, Is.EqualTo(baseline.Scores), $"Scores at {fps} Hz");
        }
    }

    private static (List<double>[] Activations, (int Total, int Bonus, int Sustain)[] Scores)
        Play(SongChart chart, int fps)
    {
        var manager = new EngineManager();
        var activations = new[] { new List<double>(), new List<double>() };
        foreach (bool bass in new[] { false, true })
        {
            var track = bass ? chart.FiveFretBass : chart.FiveFretGuitar;
            var notes = track.GetDifficulty(Difficulty.Expert).Clone();
            var parameters = EnginePreset.Default.FiveFretGuitar.Create(
                StarMultiplierThresholds, SoloBonusStarMultiplierThresholds, bass);
            var engine = new YargFiveFretGuitarEngine(notes, chart.SyncTrack, parameters, true);
            engine.SetSpeed(1);
            manager.Register(engine, notes, chart, RockMeterPreset.Normal);
            engine.OnStarPowerStatus += active =>
            {
                if (active) activations[bass ? 1 : 0].Add(engine.StarPowerActivationTime);
            };
        }

        manager.InitializeHappiness(true);
        double end = chart.GetEndTime() + 3;
        for (int frame = -fps; frame <= end * fps; frame++)
            manager.UpdateEngines((double) frame / fps);

        var scores = manager.Engines.Select(slot => slot.BaseEngine.BaseStats)
            .Select(stats => (stats.TotalScore, stats.BandBonusScore, stats.SustainScore)).ToArray();
        return (activations, scores);
    }
}
