using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using YARG.Core.Chart;
using YARG.Core.Song;
using static YARG.Core.Chart.FiveFretGuitarFret;

namespace YARG.Core.UnitTests.Song;

public class FretworkDifficultyTests
{
    private static GuitarNote CreateNote(int milliseconds, params FiveFretGuitarFret[] frets)
    {
        double time = milliseconds / 1000.0;
        uint tick = (uint) milliseconds;

        var parent = new GuitarNote(frets[0], GuitarNoteType.Strum, GuitarNoteFlags.None, NoteFlags.None, time, 0, tick, 0);
        foreach (var fret in frets.Skip(1))
        {
            parent.AddChildNote(new GuitarNote(fret, GuitarNoteType.Strum, GuitarNoteFlags.None, NoteFlags.None, time, 0, tick, 0));
        }
        return parent;
    }

    private static DrumNote CreateDrumNote(int milliseconds, params int[] pads)
    {
        double time = milliseconds / 1000.0;
        uint tick = (uint) milliseconds;

        var parent = new DrumNote(pads[0], DrumNoteType.Neutral, DrumNoteFlags.None, NoteFlags.None, time, tick);
        foreach (var pad in pads.Skip(1))
        {
            parent.AddChildNote(new DrumNote(pad, DrumNoteType.Neutral, DrumNoteFlags.None, NoteFlags.None, time, tick));
        }
        return parent;
    }

    [Test]
    public void CalculateD_SingleNoteStream_MatchesFretwork()
    {
        var frets = new[] { Green, Red, Yellow, Blue, Orange };
        var notes = Enumerable.Range(0, 300).Select(i => CreateNote(37 + 200 * i, frets[i % 5])).ToList();

        Assert.That(FretworkDifficulty.CalculateD(notes), Is.EqualTo(8.040059997969454).Within(1e-9));
    }

    [Test]
    public void CalculateD_ChordStream_MatchesFretwork()
    {
        var notes = Enumerable.Range(0, 400).Select(i => (i % 3) switch
        {
            0 => CreateNote(37 + 150 * i + 2000 * (i / 100), Green, Red),
            1 => CreateNote(37 + 150 * i + 2000 * (i / 100), Yellow),
            _ => CreateNote(37 + 150 * i + 2000 * (i / 100), Blue, Orange)
        }).ToList();

        Assert.That(FretworkDifficulty.CalculateD(notes), Is.EqualTo(17.187801779732983).Within(1e-9));
    }

    [Test]
    public void CalculateD_NoNotes_ReturnsZero()
    {
        Assert.That(FretworkDifficulty.CalculateD(new List<GuitarNote>()), Is.EqualTo(0));
    }

    [TestCase(0.0, Instrument.FiveFretGuitar, 0)]
    [TestCase(9.8, Instrument.ProDrums, 0)]
    [TestCase(9.81, Instrument.ProDrums, 1)]
    [TestCase(21.8, Instrument.FiveLaneDrums, 5)]
    [TestCase(21.81, Instrument.FiveLaneDrums, 6)]
    [TestCase(7.2, Instrument.FiveFretGuitar, 0)]
    [TestCase(7.21, Instrument.FiveFretGuitar, 1)]
    [TestCase(17.1, Instrument.FiveFretGuitar, 5)]
    [TestCase(17.11, Instrument.FiveFretGuitar, 6)]
    [TestCase(5.1, Instrument.FiveFretBass, 0)]
    [TestCase(5.11, Instrument.FiveFretBass, 1)]
    [TestCase(3.5, Instrument.Keys, 0)]
    [TestCase(3.51, Instrument.Keys, 1)]
    public void GetTier_UsesInstrumentBins(double d, Instrument instrument, int expected)
    {
        Assert.That(FretworkDifficulty.GetTier(d, instrument), Is.EqualTo(expected));
    }

    [TestCase(0.0, Instrument.FiveFretGuitar, 0)]
    [TestCase(7.1, Instrument.FiveFretGuitar, 0)]
    [TestCase(7.101, Instrument.FiveFretGuitar, 1)]
    [TestCase(7.2, Instrument.FiveFretGuitar, 1)]
    [TestCase(8.6, Instrument.FiveFretGuitar, 2)]
    [TestCase(17.1, Instrument.FiveFretGuitar, 5)]
    [TestCase(35.5, Instrument.FiveFretGuitar, 9)]
    [TestCase(36.0, Instrument.FiveFretGuitar, 10)]
    [TestCase(100.0, Instrument.FiveFretGuitar, 15)]
    [TestCase(10.1, Instrument.FourLaneDrums, 0)]
    [TestCase(10.115, Instrument.FourLaneDrums, 1)]
    [TestCase(11.0, Instrument.FourLaneDrums, 1)]
    [TestCase(30.0, Instrument.FourLaneDrums, 8)]
    [TestCase(50.0, Instrument.FourLaneDrums, 11)]
    public void GetCalcTier_IsLogScaled(double d, Instrument instrument, int expected)
    {
        Assert.That(FretworkDifficulty.GetCalcTier(d, instrument), Is.EqualTo(expected));
    }

    [Test]
    public void CalculateD_FourLaneDrums_MatchesFretwork()
    {
        var pads = new[] { FourLaneDrumPad.RedDrum, FourLaneDrumPad.YellowCymbal, FourLaneDrumPad.BlueDrum, FourLaneDrumPad.GreenCymbal };
        var notes = Enumerable.Range(0, 480).Select(i => i % 4 == 0
            ? CreateDrumNote(37 + 125 * i, (int) pads[0], (int) FourLaneDrumPad.Kick)
            : CreateDrumNote(37 + 125 * i, (int) pads[i % 4])).ToList();
        notes.AddRange(Enumerable.Range(0, 120).Select(j => CreateDrumNote(99 + 500 * j, (int) FourLaneDrumPad.Kick)));
        notes = notes.OrderBy(note => note.Time).ToList();

        Assert.That(FretworkDifficulty.CalculateD(notes, new List<Phrase>(), false), Is.EqualTo(16.352985453675643).Within(1e-9));
    }

    [Test]
    public void CalculateD_FiveLaneDrumsWithRoll_MatchesFretwork()
    {
        var notes = Enumerable.Range(0, 400).Select(i => i % 7 == 0
            ? CreateDrumNote(41 + 150 * i, i % 5 + 1, (int) FiveLaneDrumPad.Red)
            : CreateDrumNote(41 + 150 * i, i % 5 + 1)).ToList();
        notes.AddRange(Enumerable.Range(0, 200).Select(j => CreateDrumNote(100 + 300 * j, (int) FiveLaneDrumPad.Kick)));
        notes.Add(new DrumNote((int) FiveLaneDrumPad.Kick, DrumNoteType.Neutral, DrumNoteFlags.None, NoteFlags.None, 5.003, 5003, true));
        notes = notes.OrderBy(note => note.Time).ToList();
        var phrases = new List<Phrase> { new(PhraseType.TremoloLane, 20.1, 6.0, 20100, 6000) };

        Assert.That(FretworkDifficulty.CalculateD(notes, phrases, true), Is.EqualTo(16.18374874372156).Within(1e-9));
    }
}