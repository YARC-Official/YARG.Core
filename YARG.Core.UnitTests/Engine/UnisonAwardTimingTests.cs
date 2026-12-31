using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Engine;
using YARG.Core.Engine.Guitar.Engines;
using YARG.Core.Game;
using YARG.Core.Input;

namespace YARG.Core.UnitTests.Engine;

public class UnisonAwardTimingTests
{
    private const double GuitarLastHit = 8.9;
    private const double BassLastHit   = 8.934;
    private const double AwardMark     = 8.94;

    [Test]
    public void AwardsAtFirstMarkAfterLastPlayerFinishes(
        [Values(24, 60, 97, 144, 1000)] int fps,
        [Values] bool bassFirst,
        [Values(-.025, 0, .03)] double bassOffset)
    {
        var band = new Band(bassFirst, bassOffset);
        band.Play(fps);

        Assert.That(band.Awards, Is.EqualTo(1));
        Assert.That(band.GuitarAwardTime, Is.EqualTo(AwardMark).Within(1e-9));
        Assert.That(band.BassAwardTime, Is.EqualTo(AwardMark).Within(1e-9));
        Assert.That(band.AwardFrameTime - BassLastHit, Is.LessThan(0.01 + 1.0 / fps + 1e-9));
    }

    [Test]
    public void StarPowerFilledByTheAwardCanBeActivatedBeforeThePhraseEnds([Values(24, 60, 144)] int fps)
    {
        const double activation = 9.0;
        var band = new Band(bassFirst: false, bassOffset: 0);
        band.Play(fps, activateAt: activation);

        Assert.That(band.Guitar.BaseStats.StarPowerActivationCount, Is.EqualTo(1));
        Assert.That(band.Guitar.StarPowerActivationTime, Is.EqualTo(activation));
    }

    [Test]
    public void ScoresDoNotDependOnFrameRateOrPlayerOrder(
        [Values(24, 60, 97, 144, 1000)] int fps,
        [Values] bool bassFirst)
    {
        var expected = new Band(bassFirst: false, bassOffset: 0);
        expected.Play(fps: 240, activateAt: 1.0, startWithHalfBar: true);
        var actual = new Band(bassFirst, bassOffset: 0);
        actual.Play(fps, activateAt: 1.0, startWithHalfBar: true);

        AssertSameStats(actual.Guitar, expected.Guitar);
        AssertSameStats(actual.Bass, expected.Bass);
    }

    [Test]
    public void NoAwardWhenAPlayerMisses([Values(24, 60, 144)] int fps)
    {
        var band = new Band(bassFirst: false, bassOffset: 0);
        band.Play(fps, bassMisses: true);

        Assert.That(band.Awards, Is.Zero);
        Assert.That(band.Manager.UnisonEvents.Count(unison => unison.Tick == 7680 && unison.Decided), Is.EqualTo(1));
    }

    [Test]
    public void AwardsAgainAfterReset()
    {
        var band = new Band(bassFirst: false, bassOffset: 0);
        band.Play(fps: 60);
        band.Guitar.Reset();
        band.Bass.Reset();
        band.Manager.ResetState();
        band.Play(fps: 97);

        Assert.That(band.Awards, Is.EqualTo(2));
        Assert.That(band.GuitarAwardTime, Is.EqualTo(AwardMark).Within(1e-9));
    }

    private static void AssertSameStats(BaseEngine actual, BaseEngine expected)
    {
        var actualStats = actual.BaseStats;
        var expectedStats = expected.BaseStats;
        Assert.That(actualStats.TotalScore, Is.EqualTo(expectedStats.TotalScore));
        Assert.That(actualStats.BandBonusScore, Is.EqualTo(expectedStats.BandBonusScore));
        Assert.That(actualStats.TotalStarPowerTicks, Is.EqualTo(expectedStats.TotalStarPowerTicks));
        Assert.That(actualStats.StarPowerTickAmount, Is.EqualTo(expectedStats.StarPowerTickAmount));
        Assert.That(actual.StarPowerEndTime, Is.EqualTo(expected.StarPowerEndTime));
    }

    private sealed class Band
    {
        public readonly EngineManager            Manager = new();
        public readonly YargFiveFretGuitarEngine Guitar;
        public readonly YargFiveFretGuitarEngine Bass;

        private readonly double _bassOffset;
        private          double _frameTime;

        public int    Awards          { get; private set; }
        public double AwardFrameTime  { get; private set; }
        public double GuitarAwardTime { get; private set; }
        public double BassAwardTime   { get; private set; }

        public Band(bool bassFirst, double bassOffset)
        {
            _bassOffset = bassOffset;
            var chart = CreateChart();
            Guitar = CreateEngine(chart, chart.FiveFretGuitar);
            Bass = CreateEngine(chart, chart.FiveFretBass);
            if (bassFirst)
            {
                Register(chart, Bass, chart.FiveFretBass, bassOffset);
                Register(chart, Guitar, chart.FiveFretGuitar, 0);
            }
            else
            {
                Register(chart, Guitar, chart.FiveFretGuitar, 0);
                Register(chart, Bass, chart.FiveFretBass, bassOffset);
            }

            Manager.InitializeHappiness(true);
            Guitar.OnUnisonBonusAwarded += () => GuitarAwardTime = Guitar.CurrentTime;
            Bass.OnUnisonBonusAwarded += () => BassAwardTime = Bass.CurrentTime - _bassOffset;
            Manager.OnUnisonPhraseSuccess += () =>
            {
                Awards++;
                AwardFrameTime = _frameTime;
            };
        }

        public void Play(int fps, double? activateAt = null, bool startWithHalfBar = false,
            bool bassMisses = false)
        {
            if (startWithHalfBar)
            {
                Guitar.AwardUnisonBonus();
                Guitar.AwardUnisonBonus();
                Bass.AwardUnisonBonus();
                Bass.AwardUnisonBonus();
            }

            var guitarInputs = CreateInputs(GuitarLastHit, activateAt, offset: 0);
            var bassInputs = CreateInputs(bassMisses ? null : BassLastHit, activateAt, _bassOffset);
            for (int frame = 0; frame <= 12 * fps; frame++)
            {
                _frameTime = (double) frame / fps;
                QueueInputs(Guitar, guitarInputs, _frameTime);
                QueueInputs(Bass, bassInputs, _frameTime + _bassOffset);
                Manager.UpdateEngines(_frameTime);
            }
        }

        private static Queue<GameInput> CreateInputs(double? lastHit, double? activateAt, double offset)
        {
            var inputs = new List<GameInput>();
            inputs.Add(GameInput.Create(0.5 + offset, GuitarAction.Fret1, true));
            if (activateAt is double activation)
            {
                inputs.Add(GameInput.Create(activation + offset, GuitarAction.StarPower, true));
                inputs.Add(GameInput.Create(activation + 0.1 + offset, GuitarAction.StarPower, false));
            }

            inputs.Add(GameInput.Create(8.0 + offset, GuitarAction.StrumDown, true));
            inputs.Add(GameInput.Create(8.1 + offset, GuitarAction.StrumDown, false));
            if (lastHit is double hit)
            {
                inputs.Add(GameInput.Create(hit + offset, GuitarAction.StrumDown, true));
                inputs.Add(GameInput.Create(hit + 0.1 + offset, GuitarAction.StrumDown, false));
            }

            return new Queue<GameInput>(inputs.OrderBy(input => input.Time));
        }

        private static void QueueInputs(BaseEngine engine, Queue<GameInput> inputs, double engineTime)
        {
            while (inputs.TryPeek(out var input) && input.Time <= engineTime)
            {
                inputs.Dequeue();
                engine.QueueInput(ref input);
            }
        }

        private static YargFiveFretGuitarEngine CreateEngine(SongChart chart, InstrumentTrack<GuitarNote> track)
        {
            var parameters = EnginePreset.Default.FiveFretGuitar.Create(EngineTester.StarMultiplierThresholds,
                EngineTester.SoloBonusStarMultiplierThresholds, track.Instrument == Instrument.FiveFretBass);
            var engine = new YargFiveFretGuitarEngine(track.GetDifficulty(Difficulty.Expert), chart.SyncTrack,
                parameters, isBot: false);
            engine.SetSpeed(1);
            return engine;
        }

        private void Register(SongChart chart, YargFiveFretGuitarEngine engine, InstrumentTrack<GuitarNote> track,
            double offset)
        {
            Manager.Register(
                engine: engine,
                instrumentDifficulty: track.GetDifficulty(Difficulty.Expert),
                chart: chart,
                rockMeterPreset: RockMeterPreset.Normal,
                engineTimeOffset: offset);
        }

        private static SongChart CreateChart()
        {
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
                  7680 = S 2 1440
                  7680 = N 0 0
                  8544 = N 0 0
                  13440 = N 0 0
                }
                [ExpertDoubleBass]
                {
                  7680 = S 2 1440
                  7680 = N 0 0
                  8544 = N 0 0
                  13440 = S 2 480
                  13440 = N 0 0
                }
                """);

            foreach (var track in new[] { chart.FiveFretGuitar, chart.FiveFretBass })
            {
                foreach (var difficulty in Enum.GetValues<Difficulty>())
                {
                    if (track.TryGetDifficulty(difficulty, out var part) && part.IsEmpty)
                    {
                        track.RemoveDifficulty(difficulty);
                    }
                }
            }

            return chart;
        }
    }
}
