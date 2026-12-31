using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Engine;
using YARG.Core.Engine.Guitar.Engines;
using YARG.Core.Game;
using YARG.Core.Input;
using YARG.Core.Replays;
using YARG.Core.Replays.Analyzer;
using YARG.Core.UnitTests.Engine;

namespace YARG.Core.UnitTests.Replays;

public sealed class BandReplayTimingTests
{
    private const int DurationSeconds = 12;

    [Test]
    public void AnalyzerReproducesLiveUnisonAcrossFrameRates(
        [Values(1.1, 1.4, 1.7)] double activationInput,
        [Values(30, 60, 144)] int liveFps,
        [Values(60, 97, 120)] int analyzerFps)
    {
        var chart = CreateChart();
        var manager = new EngineManager();
        var frames = new[] { chart.FiveFretGuitar, chart.FiveFretBass }
            .Select(track => RegisterPlayer(manager, chart, track, activationInput)).ToArray();
        manager.InitializeHappiness(true);

        int awards = 0;
        manager.OnUnisonPhraseSuccess += () => awards++;
        var nextInput = new int[frames.Length];
        foreach (double time in UpdateTimes(liveFps))
        {
            for (int i = 0; i < frames.Length; i++)
            {
                var inputs = frames[i].Inputs;
                while (nextInput[i] < inputs.Length && inputs[nextInput[i]].Time <= time)
                {
                    var input = inputs[nextInput[i]++];
                    manager.Engines[i].BaseEngine.QueueInput(ref input);
                }
            }
            manager.UpdateEngines(time);
        }

        Assert.That(awards, Is.EqualTo(1));
        foreach (var frame in frames)
        {
            Assert.That(frame.Stats.NotesHit, Is.EqualTo(3));
            Assert.That(frame.Stats.StarPowerActivationCount, Is.EqualTo(1));
            Assert.That(frame.Stats.BandBonusScore, Is.Positive);
        }

        var info = new ReplayInfo("", "", ReplayIO.REPLAY_VERSIONS.CURRENT, ReplayIO.ENGINE_VERSION,
            default, "", "", "", default, default, 1, DurationSeconds, 0, default, [], false, []);
        var data = new ReplayData(new(), new(), new(), true, frames, []);
        // Use fixed schedules so the original next-frame activation bug fails deterministically.
        var results = ReplayAnalyzer.AnalyzeReplay(chart, info, data, UpdateTimes(analyzerFps));

        Assert.That(results, Has.Length.EqualTo(frames.Length));
        for (int i = 0; i < frames.Length; i++)
        {
            var result = results[i];
            Assert.That(result.Passed, Is.True, result.StatLog);
            Assert.That(result.ResultStats.TimeInStarPower, Is.EqualTo(frames[i].Stats.TimeInStarPower));
            // The nightly verifier does not include the shared bonus in Passed.
            Assert.That(result.ResultStats.BandBonusScore, Is.EqualTo(frames[i].Stats.BandBonusScore));
            Assert.That(result.ResultStats.TotalScore, Is.EqualTo(frames[i].Stats.TotalScore));
        }
    }

    private static double[] UpdateTimes(int fps) =>
        Enumerable.Range(0, DurationSeconds * fps + 1).Select(frame => (double) frame / fps).ToArray();

    private static ReplayFrame RegisterPlayer(EngineManager manager, SongChart chart,
        InstrumentTrack<GuitarNote> track, double activationInput)
    {
        var notes = track.GetDifficulty(Difficulty.Expert).Clone();
        var parameters = EnginePreset.Default.FiveFretGuitar.Create(EngineTester.StarMultiplierThresholds,
            EngineTester.SoloBonusStarMultiplierThresholds, track.Instrument == Instrument.FiveFretBass);
        var engine = new YargFiveFretGuitarEngine(notes, chart.SyncTrack, parameters, isBot: false);
        engine.SetSpeed(1);
        manager.Register(engine, notes, chart, RockMeterPreset.Normal);

        var profile = new YargProfile { CurrentInstrument = track.Instrument, CurrentDifficulty = Difficulty.Expert };
        return new ReplayFrame(profile, parameters, engine.BaseStats,
        [
            GameInput.Create(0.95, GuitarAction.Fret1, true),
            GameInput.Create(1.00, GuitarAction.StrumDown, true),
            GameInput.Create(1.05, GuitarAction.StrumDown, false),
            GameInput.Create(1.25, GuitarAction.StrumDown, true),
            GameInput.Create(1.29, GuitarAction.StrumDown, false),
            GameInput.Create(activationInput, GuitarAction.StarPower, true),
            GameInput.Create(2.00, GuitarAction.StarPower, false),
            GameInput.Create(4.00, GuitarAction.StrumDown, true)
        ]);
    }

    private static SongChart CreateChart()
    {
        // The extra bass phrase keeps the tracks distinct for unison detection.
        var chart = SongChart.FromDotChart(in ParseSettings.Default_Chart, """
            [Song]
            {
              Resolution = 480
            }
            [SyncTrack]
            {
              0 = TS 4
              0 = B 120000
            }
            [Events]
            {
              0 = E "section Intro"
            }
            [ExpertSingle]
            {
              960 = S 2 493
              960 = N 0 0
              1200 = N 0 1440
              3840 = N 0 0
            }
            [ExpertDoubleBass]
            {
              960 = S 2 493
              960 = N 0 0
              1200 = N 0 1440
              3840 = S 2 480
              3840 = N 0 0
            }
            """);

        // Unison detection samples the first available difficulty. Ignore empty parser placeholders.
        foreach (var track in new[] { chart.FiveFretGuitar, chart.FiveFretBass })
        {
            foreach (var difficulty in Enum.GetValues<Difficulty>())
            {
                if (track.TryGetDifficulty(difficulty, out var part) && part.IsEmpty)
                    track.RemoveDifficulty(difficulty);
            }
        }
        return chart;
    }
}
