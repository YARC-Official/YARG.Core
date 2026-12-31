using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Engine;
using YARG.Core.Engine.Drums;
using YARG.Core.Engine.Drums.Engines;
using YARG.Core.Engine.Guitar.Engines;
using YARG.Core.Game;
using YARG.Core.Input;

namespace YARG.Core.UnitTests.Engine;

public class FreestyleFillTests : EngineTester
{
    private const uint   BEAT             = 480;
    private const double SECONDS_PER_BEAT = 0.5;

    private const uint FILL_START = BEAT * 12;
    private const uint FILL_END   = BEAT * 16;

    private const double FILL_START_TIME = 6;
    private const double FILL_END_TIME   = 8;

    private static readonly (double Time, DrumsAction Action) GemHit = (FILL_END_TIME, DrumsAction.GreenCymbal);

    // simulate some hits to fill a lane in a freestyle phrase, then add some extra ones for good measure
    private static readonly (double Time, DrumsAction Action)[] FillHits =
    [
        (6.1, DrumsAction.RedDrum),
        (6.3, DrumsAction.RedDrum),
        (6.5, DrumsAction.RedDrum),
        (6.7, DrumsAction.RedDrum),
        (6.9, DrumsAction.BlueDrum),
        (7.1, DrumsAction.GreenDrum),
        (7.5, DrumsAction.BlueDrum),
    ];

    private static double TimeOf(uint tick) => tick / (double) BEAT * SECONDS_PER_BEAT;

    private static Phrase MakePhrase(PhraseType type, uint start, uint end) =>
        new(type, TimeOf(start), TimeOf(end) - TimeOf(start), start, end - start);

    private static DrumNote MakeNote(FourLaneDrumPad pad, uint tick, DrumNoteType type = DrumNoteType.Neutral) =>
        new(pad, type, DrumNoteFlags.None, NoteFlags.None, TimeOf(tick), tick);

    private static void MarkNotes(List<DrumNote> notes, uint firstTick, uint lastTick,
        NoteFlags flag, NoteFlags startFlag, NoteFlags endFlag)
    {
        foreach (var chord in notes.Where(i => i.Tick >= firstTick && i.Tick <= lastTick))
        {
            foreach (var note in chord.AllNotes)
            {
                note.ActivateFlag(flag);

                if (note.Tick == firstTick)
                {
                    note.ActivateFlag(startFlag);
                }

                if (note.Tick == lastTick)
                {
                    note.ActivateFlag(endFlag);
                }
            }
        }
    }

    private static void AddStarPower(List<DrumNote> notes, List<Phrase> phrases, uint firstTick, uint lastTick)
    {
        MarkNotes(notes, firstTick, lastTick, NoteFlags.StarPower, NoteFlags.StarPowerStart, NoteFlags.StarPowerEnd);
        phrases.Add(MakePhrase(PhraseType.StarPower, firstTick, lastTick + 1));
    }

    private static (YargDrumsEngine Engine, List<DrumNote> Notes) Build(bool isBot = false,
        bool hasStarPower = true, uint secondPhrase = BEAT * 4,
        bool hasFillNotes = true, bool hasStarPowerInFill = false,
        bool hasEndNote = true, int endPad = (int) FourLaneDrumPad.YellowCymbal,
        uint noteAfterFill = FILL_END + BEAT,
        bool hasSolo = false, bool hasEnding = false,
        StarPowerActivationType type = StarPowerActivationType.Freestyle,
        DrumsEngineParameters.DrumMode mode = DrumsEngineParameters.DrumMode.ProFourLane)
    {
        List<DrumNote> notesBeforeFill =
        [
            MakeNote(FourLaneDrumPad.RedDrum, BEAT * 0),
            MakeNote(FourLaneDrumPad.RedDrum, BEAT * 1),
            MakeNote(FourLaneDrumPad.RedDrum, BEAT * 2),
            MakeNote(FourLaneDrumPad.RedDrum, BEAT * 3),
            MakeNote(FourLaneDrumPad.RedDrum, BEAT * 4),
            MakeNote(FourLaneDrumPad.RedDrum, BEAT * 5),
            MakeNote(FourLaneDrumPad.RedDrum, BEAT * 6),
            MakeNote(FourLaneDrumPad.RedDrum, BEAT * 7),
            MakeNote(FourLaneDrumPad.RedDrum, BEAT * 8),
            MakeNote(FourLaneDrumPad.RedDrum, BEAT * 9),
            MakeNote(FourLaneDrumPad.RedDrum, BEAT * 10),
            MakeNote(FourLaneDrumPad.RedDrum, BEAT * 11),
        ];

        List<DrumNote> notesHiddenByFill =
        [
            MakeNote(FourLaneDrumPad.BlueDrum, FILL_START, DrumNoteType.Accent),
            MakeNote(FourLaneDrumPad.BlueDrum, FILL_START + BEAT * 1, DrumNoteType.Accent),
            MakeNote(FourLaneDrumPad.BlueDrum, FILL_START + BEAT * 2, DrumNoteType.Accent),
            MakeNote(FourLaneDrumPad.BlueDrum, FILL_START + BEAT * 3, DrumNoteType.Accent),
        ];

        var chordReplacedByGem = MakeNote(FourLaneDrumPad.Kick, FILL_END);
        chordReplacedByGem.AddChildNote(MakeNote((FourLaneDrumPad) endPad, FILL_END));

        uint lastNote = FILL_END + BEAT * 2;
        List<DrumNote> notesAfterFill =
        [
            MakeNote(FourLaneDrumPad.RedDrum, noteAfterFill),
            MakeNote(FourLaneDrumPad.RedDrum, lastNote),
        ];

        var notes = new List<DrumNote>();
        notes.AddRange(notesBeforeFill);

        if (hasFillNotes)
        {
            notes.AddRange(notesHiddenByFill);
        }

        if (hasEndNote)
        {
            notes.Add(chordReplacedByGem);
        }

        notes.AddRange(notesAfterFill);

        for (int i = 1; i < notes.Count; i++)
        {
            notes[i].PreviousNote = notes[i - 1];
            notes[i - 1].NextNote = notes[i];
        }

        var phrases = new List<Phrase>();

        if (hasStarPower)
        {
            const uint FIRST_PHRASE = 0;
            AddStarPower(notes, phrases, FIRST_PHRASE, FIRST_PHRASE);
            AddStarPower(notes, phrases, secondPhrase, secondPhrase);
        }

        phrases.Add(MakePhrase(PhraseType.DrumFill, FILL_START, FILL_END));

        if (hasStarPowerInFill)
        {
            AddStarPower(notes, phrases, FILL_START, FILL_START);
        }

        if (hasEndNote)
        {
            const uint PHRASE_ON_GEM = FILL_END;
            AddStarPower(notes, phrases, PHRASE_ON_GEM, noteAfterFill);
        }

        if (hasEnding)
        {
            phrases.Add(MakePhrase(PhraseType.BigRockEnding, FILL_END, lastNote));
        }

        if (hasSolo)
        {
            const uint SOLO_START = FILL_START - BEAT * 2;
            MarkNotes(notes, SOLO_START, lastNote, NoteFlags.Solo, NoteFlags.SoloStart, NoteFlags.SoloEnd);
        }

        var difficulty = new InstrumentDifficulty<DrumNote>(Instrument.ProDrums, Difficulty.Expert, notes, phrases, new());
        difficulty.SetDrumActivationFlags(type);

        var syncTrack = new SyncTrack(BEAT);
        syncTrack.Tempos.Add(new TempoChange(120, 0, 0));
        syncTrack.TimeSignatures.Add(new TimeSignatureChange(4, 4, 0, 0, 0, 0, 0, 0));

        var parameters = EnginePreset.Default.Drums.Create(StarMultiplierThresholds, SoloBonusStarMultiplierThresholds,
            mode);

        return (new YargDrumsEngine(difficulty, syncTrack, parameters, isBot, false), notes);
    }

    private static List<(double Time, DrumsAction Action)> ChartedInputs(List<DrumNote> notes,
        Func<DrumNote, bool>? filter = null)
    {
        var inputs = new List<(double Time, DrumsAction Action)>();
        foreach (var chord in notes)
        {
            foreach (var note in chord.AllNotes)
            {
                if (filter is not null && !filter(note))
                {
                    continue;
                }

                inputs.Add((note.Time, (FourLaneDrumPad) note.Pad switch
                {
                    FourLaneDrumPad.Kick         => DrumsAction.Kick,
                    FourLaneDrumPad.BlueDrum     => DrumsAction.BlueDrum,
                    FourLaneDrumPad.YellowCymbal => DrumsAction.YellowCymbal,
                    _                            => DrumsAction.RedDrum
                }));
            }
        }

        return inputs;
    }

    private static List<(double Time, DrumsAction Action)> InputsOutsideFill(List<DrumNote> notes) =>
        ChartedInputs(notes, i => i.Tick is < FILL_START or > FILL_END);

    private static void Run(YargDrumsEngine engine, IEnumerable<(double Time, DrumsAction Action)> inputs,
        double step = 0.01, double endTime = 12)
    {
        var queue = new Queue<(double Time, DrumsAction Action)>(inputs.OrderBy(i => i.Time));
        for (int i = 0; i * step < endTime + step; i++)
        {
            double time = Math.Min(i * step, endTime);
            while (queue.TryPeek(out var next) && next.Time <= time)
            {
                queue.Dequeue();
                var input = GameInput.Create(next.Time, next.Action, 1f);
                engine.QueueInput(ref input);
            }

            engine.Update(time);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void HittingGem_ActivatesStarPowerWithoutPenalties(bool hasStarPowerInFill)
    {
        var (engine, notes) = Build(hasStarPowerInFill: hasStarPowerInFill);

        int scoreBefore = -1;
        int scoreAfter = -1;
        engine.OnPadHit += (action, wasHit, _, _, _, _) =>
        {
            if (engine.IsFreestyleActive && !wasHit)
            {
                scoreBefore = scoreBefore < 0 ? engine.EngineStats.TotalScore : scoreBefore;
                scoreAfter = engine.EngineStats.TotalScore;
            }
        };

        Run(engine, InputsOutsideFill(notes).Concat(FillHits).Append(GemHit));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(engine.EngineStats.StarPowerActivationCount, Is.EqualTo(1));
            Assert.That(engine.EngineStats.Overhits, Is.Zero);
            Assert.That(engine.EngineStats.DynamicsBonus, Is.Zero);
            Assert.That(engine.EngineStats.StarPowerPhrasesHit, Is.EqualTo(3));
            Assert.That(engine.EngineStats.IsFullCombo, Is.True);
            Assert.That(engine.EngineStats.Percent, Is.EqualTo(1f));
            Assert.That(scoreBefore, Is.GreaterThan(0));
            Assert.That(scoreAfter, Is.EqualTo(scoreBefore));
        }
    }

    [Test]
    public void SkippingGem_KeepsComboAndStarPower()
    {
        var (engine, notes) = Build();

        Run(engine, InputsOutsideFill(notes).Concat(FillHits));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(engine.EngineStats.StarPowerActivationCount, Is.Zero);
            Assert.That(engine.EngineStats.Overhits, Is.Zero);
            Assert.That(engine.EngineStats.IsFullCombo, Is.True);
            Assert.That(engine.EngineStats.StarPowerPhrasesHit, Is.EqualTo(2));
            Assert.That(engine.EngineStats.StarPowerPhrasesMissed, Is.Zero);
            Assert.That(engine.EngineStats.StarPowerTickAmount, Is.EqualTo(engine.TicksPerHalfSpBar));
        }
    }

    [Test]
    public void Fill_OnlyReplacesPhrasesThatStartBeforeGem()
    {
        var (engine, notes) = Build(hasStarPowerInFill: true);
        var removedPhrases = new List<(uint Tick, bool IsReplaced)>();
        engine.OnStarPowerPhraseMissed += note =>
            removedPhrases.Add((note.Tick, engine.IsPhraseReplacedByFill(note)));

        Run(engine, InputsOutsideFill(notes));

        Assert.That(removedPhrases, Is.EqualTo(new[] { (FILL_START, true), (FILL_END, false) }));
    }

    // test two unison phrases that are right after each other, but only the second one (auto-)passes due to an overlapping fill, assuming the drummer is not solo
    [TestCase(true, 1, 2)]
    [TestCase(false, 0, 0)]
    public void ReplacedPhrase_PassesUnisonForBand(bool hasBandmate, int expectedFirst, int expectedSecond)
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
            [EasySingle]
            {
              4800 = N 1 0
              4800 = S 2 960
              5280 = N 1 0
              5760 = N 1 0
              5760 = S 2 960
              6240 = N 1 0
              7680 = N 1 0
            }
            [EasyDrums]
            {
              0 = N 1 0
              0 = S 2 10
              480 = N 1 0
              480 = S 2 10
              4800 = N 1 0
              4800 = S 2 960
              5280 = N 1 0
              5760 = N 1 0
              5760 = S 2 960
              5760 = S 64 1920
              6240 = N 1 0
              7680 = N 1 0
              8160 = N 1 0
            }
            """);

        var drums = chart.ProDrums.GetDifficulty(Difficulty.Easy);
        drums.SetDrumActivationFlags(StarPowerActivationType.Freestyle);
        var engine = new YargDrumsEngine(drums, chart.SyncTrack, EnginePreset.Default.Drums.Create(
            StarMultiplierThresholds, SoloBonusStarMultiplierThresholds, DrumsEngineParameters.DrumMode.ProFourLane),
            false, false);

        var manager = new EngineManager();
        manager.Register(engine, drums, chart, RockMeterPreset.Normal);
        if (hasBandmate)
        {
            var guitar = chart.FiveFretGuitar.GetDifficulty(Difficulty.Easy);
            manager.Register(new YargFiveFretGuitarEngine(guitar, chart.SyncTrack,
                EnginePreset.Default.FiveFretGuitar.Create(StarMultiplierThresholds, SoloBonusStarMultiplierThresholds,
                    false), true), guitar, chart, RockMeterPreset.Normal);
        }

        manager.InitializeHappiness(true);

        double[] starPowerNoteTimes = [0, 0.5];
        foreach (double noteTime in starPowerNoteTimes)
        {
            var input = GameInput.Create(noteTime, DrumsAction.RedDrum, 1f);
            engine.QueueInput(ref input);
            manager.UpdateEngines(noteTime);
        }

        for (double time = 0.5; time < 9; time += 0.01)
        {
            manager.UpdateEngines(time);
        }

        Assert.That(manager.UnisonEvents.Select(i => i.SuccessCount), Is.EqualTo(new[] { expectedFirst, expectedSecond }));
    }

    [TestCase(BEAT * 8, false, true)]
    [TestCase(BEAT * 10, false, false)]
    [TestCase(BEAT * 8, true, false)]
    public void Fill_OnlyOpensWithStarPowerAndOutsideOfEnding(uint secondPhrase, bool hasEnding, bool expected)
    {
        var (engine, notes) = Build(secondPhrase: secondPhrase, hasEnding: hasEnding);

        Run(engine, InputsOutsideFill(notes), endTime: FILL_START_TIME + 0.5);

        Assert.That(engine.IsFreestyleActive, Is.EqualTo(expected));
        Assert.That(engine.EngineStats.Combo, expected ? Is.EqualTo(12) : Is.Zero);
    }

    [Test]
    public void ClosedFill_PlaysChartedNotesNormally()
    {
        var (engine, notes) = Build(hasStarPower: false);

        Run(engine, ChartedInputs(notes));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(engine.EngineStats.StarPowerActivationCount, Is.Zero);
            Assert.That(engine.EngineStats.AccentsHit, Is.EqualTo(4));
            Assert.That(engine.EngineStats.StarPowerPhrasesHit, Is.EqualTo(1));
            Assert.That(engine.EngineStats.NotesHit, Is.EqualTo(notes.Sum(i => i.ChildNotes.Count + 1)));
            Assert.That(engine.EngineStats.IsFullCombo, Is.True);
        }
    }

    [TestCase(-0.03)]
    [TestCase(0.03)]
    public void OtherPadsAroundGem_AreNotOverhits(double offset)
    {
        var (engine, notes) = Build();
        var inputs = InputsOutsideFill(notes)
            .Concat(FillHits)
            .Append(GemHit)
            .Append((FILL_END_TIME + offset, DrumsAction.Kick));

        Run(engine, inputs);

        Assert.That(engine.EngineStats.StarPowerActivationCount, Is.EqualTo(1));
        Assert.That(engine.EngineStats.Overhits, Is.Zero);
        Assert.That(engine.EngineStats.IsFullCombo, Is.True);
    }

    [TestCase(true, DrumsAction.RedDrum, DrumsAction.RedDrum, DrumsAction.RedDrum, DrumsAction.RedDrum)]
    [TestCase(false, DrumsAction.RedDrum, DrumsAction.RedDrum, DrumsAction.RedDrum)]
    [TestCase(false, DrumsAction.RedDrum, DrumsAction.YellowDrum, DrumsAction.BlueDrum, DrumsAction.GreenDrum)]
    [TestCase(true, DrumsAction.Kick, DrumsAction.Kick, DrumsAction.Kick, DrumsAction.Kick)]
    [TestCase(true, DrumsAction.Kick, DrumsAction.RedDrum, DrumsAction.Kick, DrumsAction.RedDrum)]
    [TestCase(true, DrumsAction.BlueDrum, DrumsAction.BlueCymbal, DrumsAction.BlueDrum, DrumsAction.BlueCymbal)]
    [TestCase(false)]
    public void Gem_CanOnlyBeHitIfLaneIsFilled(bool expected, params DrumsAction[] actions)
    {
        var (engine, notes) = Build();
        var inputs = InputsOutsideFill(notes);
        for (int i = 0; i < actions.Length; i++)
        {
            inputs.Add((FILL_START_TIME + 0.2 * (i + 1), actions[i]));
        }

        inputs.Add((FILL_END_TIME + 0.02, DrumsAction.GreenCymbal));
        Run(engine, inputs);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(engine.EngineStats.StarPowerActivationCount, Is.EqualTo(expected ? 1 : 0));
            Assert.That(engine.EngineStats.StarPowerPhrasesHit, Is.EqualTo(expected ? 3 : 2));
            Assert.That(engine.EngineStats.Overhits, Is.Zero);
            Assert.That(engine.EngineStats.IsFullCombo, Is.True);
        }
    }

    [TestCase(true, FiveLaneDrumPad.Orange, FiveLaneDrumPad.Orange)]
    [TestCase(true, FiveLaneDrumPad.Green, FiveLaneDrumPad.Green)]
    [TestCase(false, FiveLaneDrumPad.Orange, FiveLaneDrumPad.Green)]
    public void FiveLaneGem_UsesRightmostChartedNote(bool hasEndNote, FiveLaneDrumPad endPad, FiveLaneDrumPad expected)
    {
        var (engine, notes) = Build(hasEndNote: hasEndNote, mode: DrumsEngineParameters.DrumMode.FiveLane,
            endPad: (int) endPad);

        Run(engine, InputsOutsideFill(notes), endTime: FILL_START_TIME + 0.5);

        Assert.That(engine.CurrentFill!.Gem.Pad, Is.EqualTo((int) expected));
    }

    [Test]
    public void EarlyHitAfterFillWithoutGem_CountsForNextNote()
    {
        const uint NEXT_NOTE = FILL_END + BEAT / 5;
        var (engine, notes) = Build(noteAfterFill: NEXT_NOTE);

        Run(engine, InputsOutsideFill(notes).Select(i => i.Time == TimeOf(NEXT_NOTE) ? (i.Time - 0.06, i.Action) : i));

        Assert.That(engine.EngineStats.IsFullCombo, Is.True);
    }

    [Test]
    public void HitsCloseToGem_DoNotFillLanes()
    {
        var (engine, notes) = Build();
        var inputs = InputsOutsideFill(notes);
        inputs.Add((FILL_END_TIME - 0.04, DrumsAction.GreenCymbal));
        inputs.Add((FILL_END_TIME - 0.03, DrumsAction.GreenCymbal));
        inputs.Add((FILL_END_TIME - 0.02, DrumsAction.GreenCymbal));
        inputs.Add((FILL_END_TIME - 0.01, DrumsAction.GreenCymbal));
        inputs.Add(GemHit);

        Run(engine, inputs);

        Assert.That(engine.EngineStats.StarPowerActivationCount, Is.Zero);
    }

    [Test]
    public void LaneFill_IncreasesWithEveryHit()
    {
        var (engine, notes) = Build();
        var inputs = InputsOutsideFill(notes).Where(i => i.Time < FILL_START_TIME)
            .Append((FILL_START_TIME + 0.1, DrumsAction.Kick))
            .Append((FILL_START_TIME + 0.2, DrumsAction.YellowCymbal));

        Run(engine, inputs, endTime: FILL_START_TIME + 0.5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(engine.CurrentFill!.GetLaneFill((int) FourLaneDrumPad.RedDrum), Is.EqualTo(0.25f));
            Assert.That(engine.CurrentFill.GetLaneFill((int) FourLaneDrumPad.YellowDrum), Is.EqualTo(0.5f));
            Assert.That(engine.CurrentFill.GetLaneFill((int) FourLaneDrumPad.YellowCymbal), Is.EqualTo(0.5f));
            Assert.That(engine.CurrentFill.IsFilled, Is.False);
        }
    }

    [TestCase(false, 400)]
    [TestCase(true, 600)]
    public void SoloBonus_DoesNotIncludeHiddenNotes(bool hitGem, int expected)
    {
        var (engine, notes) = Build(hasSolo: true);
        var inputs = InputsOutsideFill(notes).Concat(FillHits).ToList();
        if (hitGem)
        {
            inputs.Add(GemHit);
        }

        Run(engine, inputs);
        Assert.That(engine.EngineStats.SoloBonuses, Is.EqualTo(expected));

        engine.Reset();
        Run(engine, inputs);
        Assert.That(engine.EngineStats.SoloBonuses, Is.EqualTo(expected));
    }

    [Test]
    public void KickLane_ContinuesAfterFill()
    {
        var (engine, notes) = Build();
        var laneNotes = notes.Where(i => i.Tick >= FILL_START).ToList();
        laneNotes.ForEach(i => i.ActivateFlag(DrumNoteFlags.KickLane));
        laneNotes[0].ActivateFlag(DrumNoteFlags.KickLaneStart);
        laneNotes[^1].ActivateFlag(DrumNoteFlags.KickLaneEnd);

        var inputs = InputsOutsideFill(notes).Concat(FillHits).Append(GemHit).ToList();
        for (double time = FILL_END_TIME + 0.05; time < laneNotes[^1].Time; time += 0.05)
        {
            inputs.Add((time, DrumsAction.Kick));
        }

        Run(engine, inputs);

        Assert.That(engine.EngineStats.Overhits, Is.Zero);
        Assert.That(engine.EngineStats.IsFullCombo, Is.True);
    }

    [Test]
    public void GemWithoutChartedNote_ActivatesStarPower()
    {
        var (engine, notes) = Build(hasEndNote: false);

        Run(engine, InputsOutsideFill(notes).Concat(FillHits).Append(GemHit));

        Assert.That(engine.EngineStats.StarPowerActivationCount, Is.EqualTo(1));
        Assert.That(engine.EngineStats.IsFullCombo, Is.True);
    }

    [Test]
    public void NoteBeforeFill_CanStillBeHitOrMissed()
    {
        var (engine, notes) = Build();
        uint lastTick = FILL_START - BEAT;
        var inputs = ChartedInputs(notes, i => i.Tick < lastTick)
            .Append((TimeOf(lastTick) + 0.05, DrumsAction.RedDrum));

        Run(engine, inputs, endTime: FILL_START_TIME + 0.5);
        Assert.That(engine.EngineStats.Combo, Is.EqualTo(12));

        engine.Reset();
        Run(engine, ChartedInputs(notes, i => i.Tick < lastTick), endTime: FILL_START_TIME + 0.5);
        Assert.That(engine.EngineStats.Combo, Is.Zero);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Bot_HitsGem(bool hasFillNotes)
    {
        var (engine, _) = Build(isBot: true, hasFillNotes: hasFillNotes);

        Run(engine, []);

        Assert.That(engine.EngineStats.StarPowerActivationCount, Is.EqualTo(1));
        Assert.That(engine.EngineStats.Overhits, Is.Zero);
        Assert.That(engine.EngineStats.IsFullCombo, Is.True);
    }

    [TestCase(false, true)]
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, false, false)]
    public void Results_DoNotDependOnFrameRateOrReset(bool isBot, bool hitGem, bool hasFillNotes = true)
    {
        var (engine, notes) = Build(isBot, hasFillNotes: hasFillNotes);
        var inputs = isBot ? [] : InputsOutsideFill(notes).Concat(FillHits).ToList();
        if (hitGem)
        {
            inputs.Add((FILL_END_TIME + 0.02, DrumsAction.GreenCymbal));
        }

        var results = new List<(int, int, int, int, uint, int, int)>();
        foreach (double step in new[] { 0.001, 0.017, 0.4, 12 })
        {
            engine.Reset();
            Run(engine, inputs, step);

            var stats = engine.EngineStats;
            Assert.That(stats.StarPowerActivationCount, Is.EqualTo(isBot || hitGem ? 1 : 0));
            results.Add((stats.TotalScore, stats.NotesHit, stats.TotalNotes, stats.MaxCombo,
                stats.StarPowerTickAmount, stats.StarPowerActivationCount, stats.TotalStarPowerPhrases));
        }

        Assert.That(results.Distinct().Count(), Is.EqualTo(1), string.Join("\n", results));
    }

    [TestCase(StarPowerActivationType.RightmostNote)]
    [TestCase(StarPowerActivationType.AllNotes)]
    public void OtherActivationTypes_DoNotOpenFills(StarPowerActivationType type)
    {
        var (engine, notes) = Build(type: type);

        Run(engine, ChartedInputs(notes, i => i.Tick < FILL_START), endTime: FILL_START_TIME + 0.5);

        Assert.That(engine.CurrentFill, Is.Null);
        Assert.That(engine.EngineStats.Combo, Is.Zero);
    }
}
