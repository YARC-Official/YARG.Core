using System.Collections.Generic;
using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Engine.Keys.Engines;
using YARG.Core.Game;

namespace YARG.Core.UnitTests.Engine;

/// <summary>
/// Checks that the 5-lane keys score used for star targets counts every point once.
/// </summary>
public class FiveLaneKeysBaseScoreTests : EngineTester
{
    [TestCase(0u, 0u, 100)]
    [TestCase(480u, 480u, 150)]
    [TestCase(480u, 240u, 138)]
    public void BaseScore_CountsEachNoteAndSustainOnce(uint greenTicks, uint redTicks, int pointsPerChord)
    {
        const int CHORD_COUNT = 45;
        const int MULTIPLIER_SUM = 10 * 1 + 10 * 2 + 10 * 3 + 15 * 4;
        var notes = new List<GuitarNote>();
        for (int i = 0; i < CHORD_COUNT; i++)
        {
            var chord = CreateNote(FiveFretGuitarFret.Green, i + 1, greenTicks, greenTicks != redTicks);
            chord.AddChildNote(CreateNote(FiveFretGuitarFret.Red, i + 1, redTicks, greenTicks != redTicks));
            notes.Add(chord);
        }

        SixFretTestHelpers.LinkNotes(notes.ToArray());
        var chart = new InstrumentDifficulty<GuitarNote>(Instrument.Keys, Difficulty.Expert, notes, new(), new());
        var parameters = EnginePreset.Default.ProKeys.Create(StarMultiplierThresholds,
            SoloBonusStarMultiplierThresholds, isBass: false);
        var syncTrack = new SyncTrack(480);
        syncTrack.Tempos.Add(new TempoChange(120, 0, 0));

        var engine = new YargFiveLaneKeysEngine(chart, syncTrack, parameters, isBot: true);

        Assert.That(engine.BaseScore, Is.EqualTo(MULTIPLIER_SUM * pointsPerChord));
    }

    private static GuitarNote CreateNote(FiveFretGuitarFret fret, int second, uint tickLength, bool disjoint)
    {
        var flags = disjoint ? GuitarNoteFlags.Disjoint : GuitarNoteFlags.None;
        return new GuitarNote(fret, GuitarNoteType.Strum, flags, NoteFlags.None, second, tickLength / 960.0,
            (uint) second * 960, tickLength);
    }
}
