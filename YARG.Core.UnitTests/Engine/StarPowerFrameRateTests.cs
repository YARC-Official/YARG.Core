using System.Collections.Generic;
using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Engine.Guitar.Engines;
using YARG.Core.Game;
using YARG.Core.Input;

namespace YARG.Core.UnitTests.Engine;

/// <summary>
/// Star Power gain, drain and the full-bar cap must give the same result at any frame rate. In 4/4, whammy gain
/// outpaces drain, so an active bar stays full; after a change to 7/8, drain outpaces gain and the bar empties.
/// Capping once per update let the gain from before the change make up for the drain after it within the
/// frame that spans the change, so the amount left depended on where that frame fell.
/// </summary>
public class StarPowerFrameRateTests : EngineTester
{
    private const uint RESOLUTION = 480;
    private const double TICKS_PER_SECOND = 1040.0; // 480 ticks per beat at 130 BPM
    private const double CHECK_TIME = 12.0;
    private const uint TIME_SIGNATURE_CHANGE_TICK = 3840; // After two measures of 4/4

    [Test]
    public void WhammyAtFullBar_DuringStarPower_IsFrameRateIndependent()
    {
        var reference = Play(fps: 25);
        var frameRates = new[] { 23, 36, 46, 59, 60, 144, 240 };

        Assert.That(reference.WasStarPowerActive, Is.True, "Star Power never activated, so the test proves nothing");

        foreach (int fps in frameRates)
        {
            var result = Play(fps);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result.StarPowerTickAmount, Is.EqualTo(reference.StarPowerTickAmount), $"{fps} FPS");
                Assert.That(result.TotalStarPowerTicks, Is.EqualTo(reference.TotalStarPowerTicks), $"{fps} FPS");
                Assert.That(result.Score, Is.EqualTo(reference.Score), $"{fps} FPS");
            }
        }
    }

    private static PlayResult Play(int fps)
    {
        // One long Star Power sustain, held across the time signature change
        const uint noteTick = 480;
        const uint noteLength = 480 * 16;
        var note = new GuitarNote(FiveFretGuitarFret.Green, GuitarNoteType.Strum, GuitarNoteFlags.None,
            NoteFlags.StarPower, noteTick / TICKS_PER_SECOND, noteLength / TICKS_PER_SECOND, noteTick, noteLength);

        var difficulty = new InstrumentDifficulty<GuitarNote>(Instrument.FiveFretGuitar, Difficulty.Expert,
            new List<GuitarNote> { note }, new(), new());

        var syncTrack = new SyncTrack(RESOLUTION);
        syncTrack.Tempos.Add(new TempoChange(130, 0, 0));
        syncTrack.TimeSignatures.Add(new TimeSignatureChange(4, 4, 0.0, 0, 0, 0, 0, 0));

        // 7/8 starting at measure 2 (measure tick 3840, 8 quarter notes in)
        double changeTime = TIME_SIGNATURE_CHANGE_TICK / TICKS_PER_SECOND;
        syncTrack.TimeSignatures.Add(new TimeSignatureChange(7, 8, changeTime, TIME_SIGNATURE_CHANGE_TICK,
            TIME_SIGNATURE_CHANGE_TICK, 2, 8, 8));

        var engineParams = EnginePreset.Default.FiveFretGuitar.Create(StarMultiplierThresholds,
            SoloBonusStarMultiplierThresholds, false);
        var engine = new YargFiveFretGuitarEngine(difficulty, syncTrack, engineParams, false);

        // Start with a full bar so the whammy gain during Star Power is capped the whole time
        engine.EngineStats.StarPowerTickAmount = engine.TicksPerFullSpBar;

        var inputs = new List<GameInput>
        {
            GameInput.Create(0.5, GuitarAction.GreenFret, true),
            GameInput.Create(0.5, GuitarAction.StrumDown, true),
            GameInput.Create(0.51, GuitarAction.StrumDown, false),
            GameInput.Create(1.0, GuitarAction.StarPower, true),
            GameInput.Create(1.05, GuitarAction.StarPower, false),
            GameInput.Create(8.6, GuitarAction.GreenFret, false),
        };

        // Keep the whammy moving for the whole sustain
        for (int i = 0; i < 400; i++)
        {
            double time = 0.6 + i * 0.02;
            float value = i % 2 == 0 ? 1f : 0f;
            inputs.Add(GameInput.Create(time, GuitarAction.Whammy, value));
        }

        inputs.Sort((a, b) => a.Time.CompareTo(b.Time));

        bool wasStarPowerActive = false;
        double frameStep = 1.0 / fps;
        int frameCount = (int) (CHECK_TIME * fps);
        int nextInput = 0;

        for (int frame = 0; frame < frameCount; frame++)
        {
            double frameTime = frame * frameStep;
            QueueInputsUpTo(engine, inputs, ref nextInput, frameTime);
            engine.Update(frameTime);
            wasStarPowerActive |= engine.EngineStats.IsStarPowerActive;
        }

        // Finish on the same time for every frame rate
        QueueInputsUpTo(engine, inputs, ref nextInput, CHECK_TIME);
        engine.Update(CHECK_TIME);

        return new PlayResult(
            engine.EngineStats.StarPowerTickAmount,
            engine.EngineStats.TotalStarPowerTicks,
            engine.EngineStats.TotalScore,
            wasStarPowerActive);
    }

    private static void QueueInputsUpTo(YargFiveFretGuitarEngine engine, List<GameInput> inputs, ref int nextInput,
        double time)
    {
        while (nextInput < inputs.Count && inputs[nextInput].Time <= time)
        {
            var input = inputs[nextInput];
            engine.QueueInput(ref input);
            nextInput++;
        }
    }

    private readonly record struct PlayResult(
        uint StarPowerTickAmount,
        uint TotalStarPowerTicks,
        int Score,
        bool WasStarPowerActive);
}
