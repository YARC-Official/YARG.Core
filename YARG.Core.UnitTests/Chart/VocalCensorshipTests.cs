using NUnit.Framework;
using YARG.Core.Chart;

namespace YARG.Core.UnitTests.Chart;

public class VocalCensorshipTests
{
    [Test]
    public void PreservesSingleSyllableDuration()
    {
        var chart = new SongChart(480);
        var phrase = new LyricsPhrase(0, 0.25, 0, 240, new()
        {
            new LyricEvent(LyricSymbolFlags.None, "one", 0, 0, true) { TickLength = 240, TimeLength = 0.25 }
        });
        chart.Lyrics.Phrases.Add(phrase);

        chart.ApplyCensorship();

        var dash = phrase.Lyrics.Single();
        Assert.That(dash.Text, Is.EqualTo("-"));
        Assert.That(dash.TickLength, Is.EqualTo(240));
        Assert.That(dash.TimeLength, Is.EqualTo(0.25));
    }

    [Test]
    public void CensorsAdjacentWordsSeparately()
    {
        var chart = new SongChart(480);
        var phrase = new LyricsPhrase(0, 0.5, 0, 480, new()
        {
            new LyricEvent(LyricSymbolFlags.None, "one", 0, 0, true) { TickLength = 240, TimeLength = 0.25 },
            new LyricEvent(LyricSymbolFlags.None, "two", 0.25, 240, true) { TickLength = 240, TimeLength = 0.25 }
        });
        chart.Lyrics.Phrases.Add(phrase);

        chart.ApplyCensorship();

        Assert.That(phrase.Lyrics.Select(l => l.Text), Is.EqualTo(new[] { "-", "-" }));
        Assert.That(phrase.Lyrics.Select(l => l.Tick), Is.EqualTo(new[] { 0u, 240u }));
    }

    [TestCase(false, LyricSymbolFlags.JoinWithNext)]
    [TestCase(true, LyricSymbolFlags.JoinWithNext)]
    [TestCase(false, LyricSymbolFlags.HyphenateWithNext)]
    [TestCase(true, LyricSymbolFlags.HyphenateWithNext)]
    public void CensorsMergedStaticLyrics(bool sharedPhrase, LyricSymbolFlags joinFlag)
    {
        var chart = new SongChart(480);
        var parent = new VocalNote(NoteFlags.None, false, 0, 1, 0, 960);
        parent.AddChildNote(new VocalNote(60, 1, VocalNoteType.Lyric, 0, 0.25, 0, 240));
        var phrase = new VocalsPhrase(0, 1, 0, 960, parent, new()
        {
            new LyricEvent(LyricSymbolFlags.None, "keep", 0, 0),
            new LyricEvent(joinFlag, "hid", 0.25, 240, true) { TickLength = 240, TimeLength = 0.25 },
            new LyricEvent(LyricSymbolFlags.None, "den", 0.5, 480, true) { TickLength = 240, TimeLength = 0.25 },
            new LyricEvent(LyricSymbolFlags.None, "this", 0.75, 720)
        });
        var merged = sharedPhrase ? phrase : phrase.Clone();
        chart.Harmony.Parts.Add(new VocalsPart(true, new(), new(), new(), new(), new()));
        chart.Harmony.Parts.Add(new VocalsPart(true, new() { phrase.Clone() }, new() { phrase },
            new() { merged }, new(), new()));

        chart.ApplyCensorship();

        Assert.That(merged.Lyrics.Select(l => l.Text), Is.EqualTo(new[] { "keep", "-", "this" }));
        Assert.That(merged.Lyrics[1].Tick, Is.EqualTo(240));
        Assert.That(merged.Lyrics[1].TickLength, Is.EqualTo(480));
        Assert.That(merged.Lyrics[1].TimeLength, Is.EqualTo(0.5));
    }
}
