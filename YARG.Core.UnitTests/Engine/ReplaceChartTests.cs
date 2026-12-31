using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Engine.Drums;
using YARG.Core.Engine.Guitar.Engines;
using YARG.Core.Game;

namespace YARG.Core.UnitTests.Engine;

/// <summary>
/// Checks the engine totals, countdowns and star targets after changing difficulty mid-song.
/// </summary>
public class ReplaceChartTests : EngineTester
{
    [Test]
    public void ReplaceChart_Drums_CountsOnlyTheNewNotes()
    {
        var parameters = EnginePreset.Default.Drums.Create(StarMultiplierThresholds,
            SoloBonusStarMultiplierThresholds, DrumsEngineParameters.DrumMode.ProFourLane);
        var (engine, _) = CreateEngine(parameters, isBot: true);
        var hard = GetChart().ProDrums.GetDifficulty(Difficulty.Hard);

        engine.ReplaceChart(hard);

        Assert.That(engine.EngineStats.TotalNotes, Is.EqualTo(hard.GetTotalNoteCount()));
    }

    [Test]
    public void ReplaceChart_Keys_CountsOnlyTheNewNotes()
    {
        var parameters = EnginePreset.Default.ProKeys.Create(StarMultiplierThresholds,
            SoloBonusStarMultiplierThresholds, isBass: false);
        var (engine, notes) = CreateEngine(parameters, isBot: true);
        int expected = engine.EngineStats.TotalNotes;

        engine.ReplaceChart(notes);

        Assert.That(engine.EngineStats.TotalNotes, Is.EqualTo(expected));
    }

    [Test]
    public void ReplaceChart_ShowsCountdownForGapInNewChart()
    {
        var engine = CreateGuitarEngine(CreateNotes(1, 5, 10, 15, 20, 25, 30));
        var countdownEnds = RecordCountdownEnds(engine);
        engine.Update(6);

        engine.ReplaceChart(CreateNotes(1, 5, 30));
        engine.Update(7);

        Assert.That(countdownEnds, Is.EqualTo(new[] { 30.0 }));
    }

    [Test]
    public void ReplaceChart_RemovesCountdownFilledByNewNotes()
    {
        var engine = CreateGuitarEngine(CreateNotes(1, 5, 30));
        engine.Update(6);
        Assert.That(engine.IsWaitCountdownActive, Is.True);

        engine.ReplaceChart(CreateNotes(1, 5, 10, 15, 20, 25, 30));
        engine.Update(7);

        Assert.That(engine.IsWaitCountdownActive, Is.False);
    }

    [Test]
    public void ReplaceChart_KeepsLaterCountdownAfterEarlierOnesPassed()
    {
        var engine = CreateGuitarEngine(CreateNotes(1, 12, 24, 25, 40));
        var countdownEnds = RecordCountdownEnds(engine);
        engine.Update(24.5);
        countdownEnds.Clear();

        engine.ReplaceChart(CreateNotes(1, 12, 24, 25, 45));
        engine.Update(26);

        Assert.That(countdownEnds, Is.EqualTo(new[] { 45.0 }));
    }

    [Test]
    public void ReplaceChart_RecalculatesStarTargetsWithTheSameMultiplier()
    {
        const double STAR_POWER_MULTIPLIER = 0.5;
        var shortChart = CreateNotes(1, 5);
        var expected = CreateGuitarEngine(shortChart);
        expected.PopulateStarScoreThresholds(STAR_POWER_MULTIPLIER);
        var engine = CreateGuitarEngine(CreateNotes(1, 2, 3, 4, 5, 6, 7, 8));
        engine.PopulateStarScoreThresholds(STAR_POWER_MULTIPLIER);

        engine.ReplaceChart(shortChart);

        Assert.That(engine.StarScoreThresholds, Is.EqualTo(expected.StarScoreThresholds));
    }

    private static List<double> RecordCountdownEnds(YargFiveFretGuitarEngine engine)
    {
        var ends = new List<double>();
        engine.OnCountdownChange += (_, endTime) =>
        {
            if (!ends.Contains(endTime))
            {
                ends.Add(endTime);
            }
        };
        return ends;
    }

    private static YargFiveFretGuitarEngine CreateGuitarEngine(InstrumentDifficulty<GuitarNote> chart)
    {
        var parameters = EnginePreset.Default.FiveFretGuitar.Create(StarMultiplierThresholds,
            SoloBonusStarMultiplierThresholds, isBass: false);
        var syncTrack = new SyncTrack(480);
        syncTrack.Tempos.Add(new TempoChange(120, 0, 0));
        return new YargFiveFretGuitarEngine(chart, syncTrack, parameters, isBot: false);
    }

    private static InstrumentDifficulty<GuitarNote> CreateNotes(params int[] seconds)
    {
        var notes = seconds.Select(second => new GuitarNote(FiveFretGuitarFret.Green, GuitarNoteType.Strum,
            GuitarNoteFlags.None, NoteFlags.None, second, 0, (uint) second * 960, 0)).ToArray();
        SixFretTestHelpers.LinkNotes(notes);
        return new InstrumentDifficulty<GuitarNote>(Instrument.FiveFretGuitar, Difficulty.Expert,
            notes.ToList(), new(), new());
    }
}
