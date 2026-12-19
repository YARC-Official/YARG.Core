using NUnit.Framework;
using YARG.Core.Chart;

namespace YARG.Core.UnitTests.Chart;

public class VocalCensorshipTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void CensorsMergedStaticLyricsOnce(bool sharedPhrase)
    {
        var chart = new SongChart(480);
        var parent = new VocalNote(NoteFlags.None, false, 0, 1, 0, 960);
        parent.AddChildNote(new VocalNote(60, 1, VocalNoteType.Lyric, 0, 0.25, 0, 240));
        var phrase = new VocalsPhrase(0, 1, 0, 960, parent, new()
        {
            new LyricEvent(LyricSymbolFlags.None, "keep", 0, 0),
            new LyricEvent(LyricSymbolFlags.JoinWithNext, "hid", 0.25, 240, true),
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
        Assert.That(merged.Lyrics[1].TickLength, Is.Positive);
        Assert.That(merged.Lyrics[1].TimeLength, Is.Positive);
    }
}
