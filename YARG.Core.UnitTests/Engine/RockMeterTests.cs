using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Engine;
using YARG.Core.Engine.Drums;
using YARG.Core.Engine.Drums.Engines;
using YARG.Core.Game;
using YARG.Core.Input;

namespace YARG.Core.UnitTests.Engine;

/// <summary>
/// Tests how drum note hits and misses move the rock meter.
/// </summary>
public class RockMeterTests : EngineTester
{
    private const double CHORD_TIME = 1.0;
    private const double PAST_CHORD_TIME = 2.0;

    [Test]
    public void MissedKickInPartiallyHitChord_DrainsRockMeter()
    {
        var (engine, container) = CreateKickSnareChordSetup();
        float startingHappiness = container.Happiness;

        HitPad(engine, CHORD_TIME, DrumsAction.RedDrum);
        engine.Update(PAST_CHORD_TIME);

        Assert.That(container.Happiness, Is.LessThan(startingHappiness));
    }

    [Test]
    public void FullyHitChord_RecoversTheSameRegardlessOfHitOrder()
    {
        var (kickFirstEngine, kickFirstContainer) = CreateKickSnareChordSetup();
        var (snareFirstEngine, snareFirstContainer) = CreateKickSnareChordSetup();
        float startingHappiness = kickFirstContainer.Happiness;

        HitPad(kickFirstEngine, CHORD_TIME, DrumsAction.Kick);
        HitPad(kickFirstEngine, CHORD_TIME, DrumsAction.RedDrum);
        HitPad(snareFirstEngine, CHORD_TIME, DrumsAction.RedDrum);
        HitPad(snareFirstEngine, CHORD_TIME, DrumsAction.Kick);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(kickFirstContainer.Happiness, Is.GreaterThan(startingHappiness));
            Assert.That(kickFirstContainer.Happiness, Is.EqualTo(snareFirstContainer.Happiness));
        }
    }

    private static (YargDrumsEngine Engine, EngineManager.EngineContainer Container) CreateKickSnareChordSetup()
    {
        var kick = new DrumNote(FourLaneDrumPad.Kick, DrumNoteType.Neutral, DrumNoteFlags.None,
            NoteFlags.None, CHORD_TIME, 480);
        var snare = new DrumNote(FourLaneDrumPad.RedDrum, DrumNoteType.Neutral, DrumNoteFlags.None,
            NoteFlags.None, CHORD_TIME, 480);
        kick.AddChildNote(snare);

        var notes = new InstrumentDifficulty<DrumNote>(Instrument.ProDrums, Difficulty.Expert,
            new List<DrumNote> { kick }, new(), new());
        var syncTrack = new SyncTrack(480);
        syncTrack.Tempos.Add(new TempoChange(120, 0, 0));
        var engineParams = new DrumsEngineParameters(
            new HitWindowSettings(0.1, 0.1, 1.0, false, 0, 1.0, 1.0, 0.15, 0.25),
            4,
            StarMultiplierThresholds,
            SoloBonusStarMultiplierThresholds,
            DrumsEngineParameters.DrumMode.ProFourLane,
            false,
            true);
        var engine = new YargDrumsEngine(notes, syncTrack, engineParams, false, false);

        var manager = new EngineManager();
        var chart = new SongChart(480);
        var container = manager.Register(engine, notes, chart, RockMeterPreset.Normal);
        manager.InitializeHappiness(false);

        return (engine, container);
    }

    private static void HitPad(YargDrumsEngine engine, double time, DrumsAction action)
    {
        var input = GameInput.Create(time, action, 1.0f);
        engine.QueueInput(ref input);
        engine.Update(time);
    }
}
