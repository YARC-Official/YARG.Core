using NUnit.Framework;
using YARG.Core.Game;

namespace YARG.Core.UnitTests.Game;

public class EnginePresetTests
{
    [Test]
    public void DuplicatingAPresetKeepsEveryInstrumentSetting()
    {
        var preset = new EnginePreset("Original", false);
        preset.FiveFretGuitar.SustainDropLeniency = 0.04;
        preset.ProKeys.SustainDropLeniency = 0.045;
        preset.Vocals.PercussionHitWindow = 0.2;

        var copy = (EnginePreset) preset.CopyWithNewName("Copy");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(copy.FiveFretGuitar.SustainDropLeniency, Is.EqualTo(0.04));
            Assert.That(copy.ProKeys.SustainDropLeniency, Is.EqualTo(0.045));
            Assert.That(copy.Vocals.PercussionHitWindow, Is.EqualTo(0.2));
        }
    }
}
