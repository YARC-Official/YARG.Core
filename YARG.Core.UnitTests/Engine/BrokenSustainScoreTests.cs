using System.Collections.Generic;
using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Engine;
using YARG.Core.Engine.Guitar;
using YARG.Core.Engine.Guitar.Engines;
using YARG.Core.Engine.Keys;
using YARG.Core.Engine.Keys.Engines;
using YARG.Core.Input;

namespace YARG.Core.UnitTests.Engine;

/// <summary>
/// Checks what a held sustain pays when a wrong strum or key press breaks it.
/// </summary>
public class BrokenSustainScoreTests : EngineTester
{
    private const double TICKS_PER_SECOND = 960.0;
    private const int NOTES_BEFORE_SUSTAIN = 10;
    private const double SUSTAIN_START = 4.0;
    private const uint SUSTAIN_TICKS = 1920;
    private const double SUSTAIN_END = SUSTAIN_START + SUSTAIN_TICKS / TICKS_PER_SECOND;

    [Test]
    public void OverstrumDuringSustain_PaysMultipliedSustainPoints()
    {
        var engine = CreateGuitarEngine();
        HoldGuitarSustainUntil(engine, SUSTAIN_START + 1.0);

        AssertBreakPaysMultipliedPoints(engine.EngineStats, () => Strum(engine, SUSTAIN_START + 1.0));
        Assert.That(engine.EngineStats.Overstrums, Is.EqualTo(1));
    }

    [Test]
    public void OverstrumAfterSustainPaidOut_AddsNoPoints()
    {
        var engine = CreateGuitarEngine();
        HoldGuitarSustainUntil(engine, SUSTAIN_END - 0.05);

        AssertBreakPaysNothing(engine.EngineStats, () => Strum(engine, SUSTAIN_END - 0.05));
        Assert.That(engine.EngineStats.Overstrums, Is.EqualTo(1));
    }

    [Test]
    public void OverhitDuringSustain_PaysMultipliedSustainPoints()
    {
        var engine = CreateKeysEngine();
        HoldKeysSustainUntil(engine, SUSTAIN_START + 1.0);

        AssertBreakPaysMultipliedPoints(engine.EngineStats,
            () => PressKey(engine, SUSTAIN_START + 1.0, ProKeysAction.BlueKey, true));
        Assert.That(engine.EngineStats.Overhits, Is.EqualTo(1));
    }

    [Test]
    public void OverhitAfterSustainPaidOut_AddsNoPoints()
    {
        var engine = CreateKeysEngine();
        HoldKeysSustainUntil(engine, SUSTAIN_END - 0.05);

        AssertBreakPaysNothing(engine.EngineStats,
            () => PressKey(engine, SUSTAIN_END - 0.05, ProKeysAction.BlueKey, true));
        Assert.That(engine.EngineStats.Overhits, Is.EqualTo(1));
    }

    private static void AssertBreakPaysMultipliedPoints(BaseStats stats, Action breakSustain)
    {
        int scoreBefore = stats.CommittedScore;
        Assert.That(stats.ScoreMultiplier, Is.EqualTo(2));

        breakSustain();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stats.CommittedScore - scoreBefore, Is.EqualTo(100));
            Assert.That(stats.SustainScore, Is.EqualTo(100));
        }
    }

    private static void AssertBreakPaysNothing(BaseStats stats, Action breakSustain)
    {
        int scoreBefore = stats.CommittedScore;
        Assert.That(stats.SustainScore, Is.EqualTo(200));

        breakSustain();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stats.CommittedScore, Is.EqualTo(scoreBefore));
            Assert.That(stats.SustainScore, Is.EqualTo(200));
        }
    }

    private static List<GuitarNote> CreateNotes()
    {
        var notes = new List<GuitarNote>();
        for (int i = 0; i < NOTES_BEFORE_SUSTAIN; i++)
        {
            notes.Add(CreateNote(0.5 + i * 0.3, 0));
        }

        notes.Add(CreateNote(SUSTAIN_START, SUSTAIN_TICKS));
        notes.Add(CreateNote(SUSTAIN_END + 2.0, 0));
        SixFretTestHelpers.LinkNotes(notes.ToArray());
        return notes;
    }

    private static GuitarNote CreateNote(double time, uint tickLength)
    {
        return new GuitarNote(FiveFretGuitarFret.Green, GuitarNoteType.Strum, GuitarNoteFlags.None, NoteFlags.None,
            time, tickLength / TICKS_PER_SECOND, (uint) Math.Round(time * TICKS_PER_SECOND), tickLength);
    }

    private static YargFiveFretGuitarEngine CreateGuitarEngine()
    {
        var chart = new InstrumentDifficulty<GuitarNote>(Instrument.FiveFretGuitar, Difficulty.Expert,
            CreateNotes(), new(), new());
        var parameters = new GuitarEngineParameters(CreateHitWindow(), 4, 0.25, 0.025, StarMultiplierThresholds,
            SoloBonusStarMultiplierThresholds, hopoLeniency: 0.08, strumLeniency: 0, strumLeniencySmall: 0,
            infiniteFrontEnd: false, antiGhosting: true, soloTaps: false, noStarPowerOverlap: false,
            enableLanes: false);
        return new YargFiveFretGuitarEngine(chart, CreateSyncTrack(), parameters, false);
    }

    private static YargFiveLaneKeysEngine CreateKeysEngine()
    {
        var chart = new InstrumentDifficulty<GuitarNote>(Instrument.Keys, Difficulty.Expert,
            CreateNotes(), new(), new());
        var parameters = new KeysEngineParameters(CreateHitWindow(), 4, 0, 0, StarMultiplierThresholds,
            SoloBonusStarMultiplierThresholds, 0.05, 0, false, true);
        return new YargFiveLaneKeysEngine(chart, CreateSyncTrack(), parameters, false);
    }

    private static HitWindowSettings CreateHitWindow() => new(0.1, 0.1, 1.0, false, 0, 1.0, 1.0, 0.15, 0.25);

    private static SyncTrack CreateSyncTrack()
    {
        var syncTrack = new SyncTrack(480);
        syncTrack.Tempos.Add(new TempoChange(120, 0, 0));
        return syncTrack;
    }

    private static void HoldGuitarSustainUntil(YargFiveFretGuitarEngine engine, double time)
    {
        var fret = GameInput.Create(0.1, GuitarAction.GreenFret, true);
        engine.QueueInput(ref fret);
        for (int i = 0; i < NOTES_BEFORE_SUSTAIN; i++)
        {
            Strum(engine, 0.5 + i * 0.3);
        }

        Strum(engine, SUSTAIN_START);
        engine.Update(time);
    }

    private static void Strum(YargFiveFretGuitarEngine engine, double time)
    {
        var strum = GameInput.Create(time, GuitarAction.StrumDown, true);
        engine.QueueInput(ref strum);
        engine.Update(time);
        var release = GameInput.Create(time + 0.01, GuitarAction.StrumDown, false);
        engine.QueueInput(ref release);
        engine.Update(time + 0.01);
    }

    private static void HoldKeysSustainUntil(YargFiveLaneKeysEngine engine, double time)
    {
        for (int i = 0; i < NOTES_BEFORE_SUSTAIN; i++)
        {
            PressKey(engine, 0.5 + i * 0.3, ProKeysAction.GreenKey, true);
            PressKey(engine, 0.6 + i * 0.3, ProKeysAction.GreenKey, false);
        }

        PressKey(engine, SUSTAIN_START, ProKeysAction.GreenKey, true);
        engine.Update(time);
    }

    private static void PressKey(YargFiveLaneKeysEngine engine, double time, ProKeysAction key, bool pressed)
    {
        var input = GameInput.Create(time, key, pressed);
        engine.QueueInput(ref input);
        engine.Update(time);
    }
}
