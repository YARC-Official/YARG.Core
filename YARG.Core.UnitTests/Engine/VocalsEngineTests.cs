using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Engine;
using YARG.Core.Engine.Vocals;
using YARG.Core.Engine.Vocals.Engines;
using YARG.Core.Input;

namespace YARG.Core.UnitTests.Engine;

public sealed class VocalsEngineTests
{

    public static float[] StarMultiplierThresholds { get; } =
    {
        0.05f, 0.11f, 0.19f, 0.46f, 0.77f, 1.06f
    };

    public static float[] SoloBonusStarMultiplierThresholds = {
        0.05f, 0.1f, 0.2f, 0.35f, 0.65f, 0.95f
    };

    private static readonly VocalsEngineParameters EngineParameters = new(
        new HitWindowSettings(0.1, 0.1, 1.0, false, 0, 1, 1, 0, 0),
        4,
        StarMultiplierThresholds,
        SoloBonusStarMultiplierThresholds,
        1.5f,
        0.5f,
        0.75,
        60.0,
        true,
        1000);

    [Test]
    public void GetNoteInPhraseAtSongTick_ReturnsMatchingLyric_AndSkipsPercussion()
    {
        var engine = CreateEngine(out var phrase, out var firstLyric, out _, out var secondLyric);

        Assert.That(engine.GetNoteAtTick(phrase, 120), Is.SameAs(firstLyric));
        Assert.That(engine.GetNoteAtTick(phrase, 300), Is.Null);
        Assert.That(engine.GetNoteAtTick(phrase, 600), Is.SameAs(secondLyric));
    }

    [Test]
    public void GetNoteInPhraseAtSongTick_PrefersCarriedNote()
    {
        var engine = CreateEngine(out var phrase, out _, out _, out _);
        var carried = new VocalNote(67, 0, VocalNoteType.Lyric, 1.5, 0.5, 720, 240);

        engine.SetCarriedNote(carried);

        Assert.That(engine.GetNoteAtTick(phrase, 800), Is.SameAs(carried));
    }

    [Test]
    public void GetNoteInPhraseAtSongTick_DoesNotAllocate_AfterWarmup()
    {
        var engine = CreateEngine(out var phrase, out _, out _, out _);

        _ = engine.GetNoteAtTick(phrase, 120);
        _ = engine.GetNoteAtTick(phrase, 600);

        long before = GC.GetAllocatedBytesForCurrentThread();
        int hits = 0;

        for (int i = 0; i < 10_000; i++)
        {
            var note = engine.GetNoteAtTick(phrase, i % 2 == 0 ? 120u : 600u);
            if (note != null)
            {
                hits++;
            }
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.That(hits, Is.EqualTo(10_000));
        Assert.That(allocated, Is.EqualTo(0));
    }

    [Test]
    public void UnpitchedVoice_HitsNonPitchedPhrase()
    {
        var engine = CreateSinglePhraseEngine(noteMidiPitch: -1);
        bool? phraseHit = null;
        engine.OnPhraseHit += (_, hit, _) => phraseHit = hit;

        QueueUnpitchedVoiceAcrossPhrase(engine);
        engine.Update(1.5);

        Assert.That(phraseHit, Is.True);
    }

    [Test]
    public void Pitch_HitsPitchedPhrase()
    {
        var engine = CreateSinglePhraseEngine(noteMidiPitch: 60);
        bool? phraseHit = null;
        engine.OnPhraseHit += (_, hit, _) => phraseHit = hit;

        QueuePitchAcrossPhrase(engine, 60f);
        engine.Update(1.5);

        Assert.That(phraseHit, Is.True);
    }

    [Test]
    public void UnpitchedVoice_MissesPitchedPhrase_EvenAfterAMatchingPitch()
    {
        var engine = CreateSinglePhraseEngine(noteMidiPitch: 60);
        bool? phraseHit = null;
        engine.OnPhraseHit += (_, hit, _) => phraseHit = hit;

        var pitch = GameInput.Create(1.0 / 60.0, VocalsAction.Pitch, 60f);
        engine.QueueInput(ref pitch);
        QueueUnpitchedVoiceAcrossPhrase(engine, startFrame: 2);
        engine.Update(1.5);

        Assert.That(phraseHit, Is.False);
        Assert.That(engine.PitchSang, Is.EqualTo(60f));
    }

    private static YargVocalsEngine CreateSinglePhraseEngine(int noteMidiPitch)
    {
        var phrase = new VocalNote(NoteFlags.None, false, 0.0, 1.0, 0, 960);
        phrase.AddChildNote(new VocalNote(noteMidiPitch, 0, VocalNoteType.Lyric, 0.0, 1.0, 0, 960));

        var chart = new InstrumentDifficulty<VocalNote>(Instrument.Vocals, Difficulty.Expert,
            new() { phrase }, new(), new());

        var syncTrack = new SyncTrack(480);
        syncTrack.Tempos.Add(new TempoChange(120.0, 0.0, 0));

        return new YargVocalsEngine(chart, syncTrack, EngineParameters, false);
    }

    private static void QueuePitchAcrossPhrase(YargVocalsEngine engine, float pitch)
    {
        for (int frame = 1; frame < 60; frame++)
        {
            var input = GameInput.Create(frame / 60.0, VocalsAction.Pitch, pitch);
            engine.QueueInput(ref input);
        }
    }

    private static void QueueUnpitchedVoiceAcrossPhrase(YargVocalsEngine engine, int startFrame = 1)
    {
        for (int frame = startFrame; frame < 60; frame++)
        {
            var input = GameInput.Create(frame / 60.0, VocalsAction.UnpitchedVoice, true);
            engine.QueueInput(ref input);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CountdownsUseSingingGapsInsteadOfExtendedPhraseWindows(bool allParts)
    {
        var first = Phrase(0, 13, Lyric(12, 1));
        var second = Phrase(13, 40, Lyric(30, 1));
        var engine = CreateCountdownEngine(first, second);
        if (allParts)
            engine.BuildCountdownsFromAllParts(new() { Part(first, second) });
        else
            engine.BuildCountdownsFromSelectedPart();

        Assert.That(engine.Countdowns.Select(c => (c.Time, c.TimeEnd)),
            Is.EqualTo(new[] { (0d, 12d), (13d, 30d) }));
        Assert.That(engine.Countdowns.Select(c => (c.Tick, c.TickEnd)),
            Is.EqualTo(new[] { (0u, 11520u), (12480u, 28800u) }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CountdownsWaitForEmptyCarriedPhraseWindowsToEnd(bool allParts)
    {
        var sustain = Lyric(1, 1);
        sustain.AddChildNote(Lyric(2, 18));
        var phrases = new[] { Phrase(0, 5, sustain), Phrase(5, 25), Phrase(25, 50, Lyric(40, 1)) };
        var engine = CreateCountdownEngine(phrases);
        if (allParts)
            engine.BuildCountdownsFromAllParts(new() { Part(phrases) });
        else
            engine.BuildCountdownsFromSelectedPart();

        Assert.That(engine.Countdowns.Select(c => (c.Time, c.TimeEnd)),
            Is.EqualTo(new[] { (25d, 40d) }));
        Assert.That(engine.Countdowns.Select(c => (c.Tick, c.TickEnd)),
            Is.EqualTo(new[] { (24000u, 38400u) }));
    }

    [Test]
    public void CarriedPhraseEndCanLeaveTooLittleTimeForACountdown()
    {
        var engine = CreateCountdownEngine(Phrase(0, 5, Lyric(1, 19)), Phrase(5, 25),
            Phrase(25, 40, Lyric(30, 1)));
        engine.BuildCountdownsFromSelectedPart();

        Assert.That(engine.Countdowns, Is.Empty);
    }

    [Test]
    public void ShorterOverlappingPartDoesNotMoveTheCountdownAnchorBackwards()
    {
        var lead = Phrase(0, 50, Lyric(1, 1), Lyric(20, 1));
        var harmony = Phrase(0, 10, Lyric(3, 1));
        var next = Phrase(50, 80, Lyric(70, 1));
        var engine = CreateCountdownEngine(lead, next);
        engine.BuildCountdownsFromAllParts(new() { Part(lead, next), Part(harmony) });

        Assert.That(engine.Countdowns.Select(c => (c.Time, c.TimeEnd)),
            Is.EqualTo(new[] { (50d, 70d) }));
        Assert.That(engine.Countdowns.Select(c => (c.Tick, c.TickEnd)),
            Is.EqualTo(new[] { (48000u, 67200u) }));
    }

    [Test]
    public void UnoccupiedEmptyWindowsDoNotSuppressIntroOrRestCountdowns()
    {
        var engine = CreateCountdownEngine(Phrase(0, 10), Phrase(10, 15, Lyric(12, 1)),
            Phrase(15, 35), Phrase(35, 50, Lyric(40, 1)));
        engine.BuildCountdownsFromSelectedPart();

        Assert.That(engine.Countdowns.Select(c => (c.Time, c.TimeEnd)),
            Is.EqualTo(new[] { (0d, 12d), (15d, 40d) }));
    }

    [Test]
    public void CountdownsMergeOverlappingPartsInNoteOrder()
    {
        var lead = Phrase(0, 40, Lyric(30, 1));
        var harmony = Phrase(0, 40, Lyric(12, 19));
        var engine = CreateCountdownEngine(lead);
        engine.BuildCountdownsFromAllParts(new() { Part(lead), Part(harmony) });

        Assert.That(engine.Countdowns.Select(c => (c.Time, c.TimeEnd)),
            Is.EqualTo(new[] { (0d, 12d) }));
    }

    [Test]
    public void PartyCountdownsDoNotTreatPercussionAsARest()
    {
        var percussion = new VocalNote(-1, 0, VocalNoteType.Percussion, 15, 0, 14400, 0);
        var first = Phrase(0, 10, Lyric(1, 1));
        var second = Phrase(10, 40, percussion, Lyric(20, 1));

        var partyEngine = CreateCountdownEngine(first, second);
        partyEngine.BuildPartyCountdowns(new() { Part(first, second) });

        Assert.That(partyEngine.Countdowns, Is.Empty);

        // With percussion included, the tap at 15 keeps the second phrase busy,
        // so no break is emitted.
        var soloEngine = CreateCountdownEngine(first, second);
        soloEngine.BuildCountdownsFromAllParts(new() { Part(first, second) });
        Assert.That(soloEngine.Countdowns, Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PercussionAllowsBreaksBeforeFirstTapAndAfterPhraseButNotBetweenTaps(bool allParts)
    {
        var percussion = new VocalNote(NoteFlags.None, true, 20, 30, 19200, 28800);
        percussion.AddChildNote(new VocalNote(-1, 0, VocalNoteType.Percussion, 30, 0, 28800, 0));
        percussion.AddChildNote(new VocalNote(-1, 0, VocalNoteType.Percussion, 45, 0, 43200, 0));
        var phrases = new[] { Phrase(0, 5, Lyric(1, 1)), percussion, Phrase(50, 90, Lyric(80, 1)) };
        var engine = CreateCountdownEngine(phrases);
        if (allParts)
            engine.BuildCountdownsFromAllParts(new() { Part(phrases) });
        else
            engine.BuildCountdownsFromSelectedPart();

        Assert.That(engine.Countdowns.Select(c => (c.Time, c.TimeEnd)),
            Is.EqualTo(new[] { (5d, 30d), (50d, 80d) }));
    }

    [Test]
    public void PercussionWindowWithoutTapsDoesNotBlockCountdowns()
    {
        var percussion = new VocalNote(NoteFlags.None, true, 20, 30, 19200, 28800);
        var phrases = new[] { Phrase(0, 5, Lyric(1, 1)), percussion, Phrase(50, 90, Lyric(80, 1)) };
        var engine = CreateCountdownEngine(phrases);
        engine.BuildPartyCountdowns(new() { Part(phrases) });

        Assert.That(engine.Countdowns.Select(c => (c.Time, c.TimeEnd)),
            Is.EqualTo(new[] { (5d, 80d) }));
    }

    [TestCase(0.5)]
    [TestCase(1.0)]
    [TestCase(1.5)]
    [TestCase(2.0)]
    public void SingingEveryMicFrameOnPitch_CompletesPhraseAtAnySpeed(double speed)
    {
        const double MIC_FRAMES_PER_SECOND = 60.0;
        const double PHRASE_END = 6.0;
        var phrase = Phrase(0, PHRASE_END, Lyric(1, 4));
        var syncTrack = new SyncTrack(480);
        syncTrack.Tempos.Add(new TempoChange(120, 0, 0));
        var parameters = new VocalsEngineParameters(new HitWindowSettings(0.1, 0.1, 1.0, false, 0, 1, 1, 0, 0), 4,
            StarMultiplierThresholds, SoloBonusStarMultiplierThresholds, 1.5f, 0.5f, 0.75, MIC_FRAMES_PER_SECOND, true, 1000);
        var engine = new TestVocalsEngine(new InstrumentDifficulty<VocalNote>(Instrument.Vocals, Difficulty.Expert,
            new() { phrase }, new(), new()), syncTrack, parameters);
        engine.SetSpeed(speed);
        var results = new List<bool>();
        engine.OnPhraseHit += (_, fullPoints, _) => results.Add(fullPoints);

        for (double time = 0; time < PHRASE_END; time += speed / MIC_FRAMES_PER_SECOND)
        {
            var input = GameInput.Create(time, VocalsAction.Pitch, 60f);
            engine.QueueInput(ref input);
            engine.Update(time);
        }
        engine.Update(PHRASE_END + 1);

        Assert.That(results, Is.EqualTo(new[] { true }));
    }

    private static VocalNote Lyric(double time, double length) =>
        new(60, 0, VocalNoteType.Lyric, time, length, (uint)(time * 960), (uint)(length * 960));

    private static VocalNote Phrase(double start, double end, params VocalNote[] notes)
    {
        var phrase = new VocalNote(NoteFlags.None, false, start, end - start,
            (uint)(start * 960), (uint)((end - start) * 960));
        foreach (var note in notes)
            phrase.AddChildNote(note);
        return phrase;
    }

    private static VocalsPart Part(params VocalNote[] phrases) =>
        new(true, phrases.Select(p => new VocalsPhrase(p.Time, p.TimeLength, p.Tick, p.TickLength, p, new())).ToList(),
            new(), new(), new(), new());

    private static TestVocalsEngine CreateCountdownEngine(params VocalNote[] phrases) =>
        new(new InstrumentDifficulty<VocalNote>(Instrument.Harmony, Difficulty.Expert,
            phrases.ToList(), new(), new()), new SyncTrack(480), EngineParameters);

    private static TestVocalsEngine CreateEngine(out VocalNote phrase, out VocalNote firstLyric,
        out VocalNote percussion, out VocalNote secondLyric)
    {
        phrase = new VocalNote(NoteFlags.None, false, 0.0, 2.0, 0, 960);
        firstLyric = new VocalNote(60, 0, VocalNoteType.Lyric, 0.0, 0.5, 0, 240);
        percussion = new VocalNote(-1, 0, VocalNoteType.Percussion, 0.5, 0.25, 240, 120);
        secondLyric = new VocalNote(62, 0, VocalNoteType.Lyric, 1.0, 0.5, 480, 240);

        phrase.AddChildNote(firstLyric);
        phrase.AddChildNote(percussion);
        phrase.AddChildNote(secondLyric);

        var chart = new InstrumentDifficulty<VocalNote>(Instrument.Vocals, Difficulty.Expert,
            new() { phrase }, new(), new());

        return new TestVocalsEngine(chart, new SyncTrack(480), EngineParameters);
    }

    private sealed class TestVocalsEngine : YargVocalsEngine
    {
        public IReadOnlyList<WaitCountdown> Countdowns => WaitCountdowns;

        public void BuildPartyCountdowns(List<VocalsPart> parts) =>
            WaitCountdowns = VocalsCountdownNotes.BuildFromParts(parts, SyncTrack, Codas);

        public TestVocalsEngine(InstrumentDifficulty<VocalNote> chart, SyncTrack syncTrack,
            VocalsEngineParameters engineParameters)
            : base(chart, syncTrack, engineParameters, false)
        {
        }

        public VocalNote? GetNoteAtTick(VocalNote phrase, uint tick)
        {
            return GetNoteInPhraseAtSongTick(phrase, tick);
        }

        public void SetCarriedNote(VocalNote? note)
        {
            CarriedVocalNote = note;
        }
    }
}
