using System.Text;
using NUnit.Framework;
using YARG.Core.IO;
using YARG.Core.IO.Ini;

namespace YARG.Core.UnitTests.IO.Ini;

public class IniModifierCollectionTests
{
    [Test]
    public void Add_StoresRepresentativeValuesAndExtractRemovesThem()
    {
        var collection = new IniModifierCollection();

        AddModifier(collection, "title_text", "Alpha", ModifierType.String);
        AddModifier(collection, "count_number", "12", ModifierType.Int32);
        AddModifier(collection, "enabled_flag", "1", ModifierType.Bool);
        AddModifier(collection, "speed_value", "2.5", ModifierType.Double);
        AddModifier(collection, "preview_range", "1000 2500", ModifierType.Int64Array);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Contains("title_text"), Is.True);
            Assert.That(collection.Contains("count_number"), Is.True);
            Assert.That(collection.Contains("enabled_flag"), Is.True);
            Assert.That(collection.Contains("speed_value"), Is.True);
            Assert.That(collection.Contains("preview_range"), Is.True);

            Assert.That(collection.Extract("title_text", out string title), Is.True);
            Assert.That(title, Is.EqualTo("Alpha"));
            Assert.That(collection.Extract("count_number", out int count), Is.True);
            Assert.That(count, Is.EqualTo(12));
            Assert.That(collection.Extract("enabled_flag", out bool enabled), Is.True);
            Assert.That(enabled, Is.True);
            Assert.That(collection.Extract("speed_value", out double speed), Is.True);
            Assert.That(speed, Is.EqualTo(2.5).Within(0.0000001));
            Assert.That(collection.Extract("preview_range", out (long, long) preview), Is.True);
            Assert.That(preview, Is.EqualTo((1000L, 2500L)));

            Assert.That(collection.Contains("title_text"), Is.False);
            Assert.That(collection.IsEmpty(), Is.True);
        }
    }

    [Test]
    public void Add_UsesCurrentFallbackValuesWhenParsingFails()
    {
        var collection = new IniModifierCollection();

        AddModifier(collection, "bad_int", "not a number", ModifierType.Int32);
        AddModifier(collection, "bad_double", "not a decimal", ModifierType.Double);
        AddModifier(collection, "bad_range", "invalid", ModifierType.Int64Array);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Extract("bad_int", out int integer), Is.True);
            Assert.That(integer, Is.Zero);
            Assert.That(collection.Extract("bad_double", out double floatingPoint), Is.True);
            Assert.That(floatingPoint, Is.Zero);
            Assert.That(collection.Extract("bad_range", out (long, long) range), Is.True);
            Assert.That(range, Is.EqualTo((-1L, -1L)));
        }
    }

    [Test]
    public void AddSng_UsesSpecifiedStringLengthAndParsesInt64ArraysFromCurrentPosition()
    {
        var collection = new IniModifierCollection();

        AddSngModifier(collection, "short_name", "Alphabet", ModifierType.String, 5);
        AddSngModifier(collection, "sng_range", "3000 4500", ModifierType.Int64Array);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Extract("short_name", out string name), Is.True);
            Assert.That(name, Is.EqualTo("Alpha"));
            Assert.That(collection.Extract("sng_range", out (long, long) range), Is.True);
            Assert.That(range, Is.EqualTo((3000L, 4500L)));
        }
    }

    [TestCase(ModifierType.Int64)]
    [TestCase(ModifierType.Int32)]
    [TestCase(ModifierType.Int16)]
    [TestCase(ModifierType.UInt64)]
    [TestCase(ModifierType.UInt32)]
    [TestCase(ModifierType.UInt16)]
    public void Add_ReadsMinusOneInANumberKeyAsNotSet(ModifierType type)
    {
        var collection = new IniModifierCollection();

        AddModifier(collection, "number", "5", type);
        AddModifier(collection, "number", "-1", type);

        Assert.That(collection.Contains("number"), Is.False);
    }

    [TestCase(ModifierType.Int32)]
    [TestCase(ModifierType.UInt32)]
    public void AddSng_ReadsMinusOneInANumberKeyAsNotSet(ModifierType type)
    {
        var collection = new IniModifierCollection();

        AddSngModifier(collection, "number", "-1", type);

        Assert.That(collection.Contains("number"), Is.False);
    }

    // Negative values are valid in these keys, so -1 is the number
    [TestCase("delay", ModifierType.Delay)]
    [TestCase("video_start_time", ModifierType.Int64)]
    [TestCase("tuning_offset_cents", ModifierType.Int16)]
    public void Add_ReadsMinusOneInAKeyThatCanBeNegativeAsTheNumber(string key, ModifierType type)
    {
        var collection = new IniModifierCollection();
        var outline = SongIniHandler.SONG_INI_OUTLINES[key];

        AddModifier(collection, in outline, "5");
        AddModifier(collection, in outline, "-1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outline.Type, Is.EqualTo(type));
            Assert.That(outline.AllowsNegative, Is.True);
            Assert.That(ExtractAsLong(collection, outline), Is.EqualTo(-1L));
        }
    }

    [TestCase("album_track")]
    [TestCase("track")]
    [TestCase("playlist_track")]
    [TestCase("song_length")]
    [TestCase("hopo_frequency")]
    [TestCase("multiplier_note")]
    [TestCase("star_power_note")]
    [TestCase("vocal_scroll_speed")]
    public void Add_ReadsMinusOneInAKeyThatCannotBeNegativeAsNotSet(string key)
    {
        var collection = new IniModifierCollection();
        var outline = SongIniHandler.SONG_INI_OUTLINES[key];

        AddModifier(collection, in outline, "5");
        AddModifier(collection, in outline, "-1");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(outline.AllowsNegative, Is.False);
            Assert.That(collection.Contains(outline.Output), Is.False);
        }
    }

    [TestCase("delay", true)]
    [TestCase("video_start_time", true)]
    [TestCase("album_track", false)]
    [TestCase("playlist_track", false)]
    public void AddSng_ReadsMinusOneAsTheNumberOnlyInAKeyThatCanBeNegative(string key, bool isSet)
    {
        var collection = new IniModifierCollection();
        var outline = SongIniHandler.SONG_INI_OUTLINES[key];

        AddSngModifier(collection, outline.Output, "-1", outline.Type, allowsNegative: outline.AllowsNegative);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Contains(outline.Output), Is.EqualTo(isSet));
            if (isSet)
            {
                Assert.That(ExtractAsLong(collection, outline), Is.EqualTo(-1L));
            }
        }
    }

    [TestCase("100.5")]
    [TestCase("0.24")]
    [TestCase(".5")]
    [TestCase("-12.7")]
    public void Add_ReadsDelayWithADecimalPointAsNotSet(string rawValue)
    {
        var collection = new IniModifierCollection();
        AddModifier(collection, "delay", "300", ModifierType.Delay);

        AddModifier(collection, "delay", rawValue, ModifierType.Delay);

        Assert.That(collection.Contains("delay"), Is.False);
    }

    [TestCase("100", 100L)]
    [TestCase("-12", -12L)]
    public void Add_ReadsDelayWithoutADecimalPointInMilliseconds(string rawValue, long expected)
    {
        var collection = new IniModifierCollection();

        AddModifier(collection, "delay", rawValue, ModifierType.Delay);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Extract("delay", out long delay), Is.True);
            Assert.That(delay, Is.EqualTo(expected));
        }
    }

    [Test]
    public void Add_OnlyLooksForTheDecimalPointOnTheDelayLine()
    {
        var collection = new IniModifierCollection();

        AddModifier(collection, "delay", "100\nsong_length = 1.5", ModifierType.Delay);

        Assert.That(collection.Extract("delay", out long delay), Is.True);
        Assert.That(delay, Is.EqualTo(100));
    }

    [TestCase("100.5", false, 0L)]
    [TestCase(".5", false, 0L)]
    [TestCase("-12.7", false, 0L)]
    [TestCase("100", true, 100L)]
    [TestCase("-12", true, -12L)]
    public void AddSng_ReadsDelayWithADecimalPointAsNotSet(string rawValue, bool isSet, long expected)
    {
        var collection = new IniModifierCollection();

        AddSngModifier(collection, "delay", rawValue, ModifierType.Delay);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Extract("delay", out long delay), Is.EqualTo(isSet));
            Assert.That(delay, Is.EqualTo(expected));
        }
    }

    [Test]
    public void AddSng_OnlyLooksForTheDecimalPointWithinTheValueLength()
    {
        var collection = new IniModifierCollection();

        AddSngModifier(collection, "delay", "100.5", ModifierType.Delay, 3);

        Assert.That(collection.Extract("delay", out long delay), Is.True);
        Assert.That(delay, Is.EqualTo(100));
    }

    [Test]
    public void Add_KeepsMinusOneInChartSongSection()
    {
        var collection = new IniModifierCollection();

        AddModifier(collection, "diff_band", "-1", ModifierType.Int32, true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Extract("diff_band", out int band), Is.True);
            Assert.That(band, Is.EqualTo(-1));
        }
    }

    [TestCase("\"Song Name\"", "Song Name")]
    [TestCase("\"Say \"Hi\" now\"", "Say \"Hi\" now")]
    [TestCase("\"AC\\\"", "AC\\")]
    [TestCase("\" Song Name \"", "Song Name")]
    [TestCase("\"Song Name", "Song Name")]
    [TestCase("\"\"", "")]
    public void Add_ReadsChartTextBetweenTheFirstAndLastQuotationMarks(string rawValue, string expected)
    {
        var collection = new IniModifierCollection();

        AddModifier(collection, "name", rawValue, ModifierType.String, true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Extract("name", out string name), Is.True);
            Assert.That(name, Is.EqualTo(expected));
        }
    }

    [Test]
    public void Union_PreservesExistingNonDefaultValuesAndFillsDefaults()
    {
        var destination = new IniModifierCollection();
        AddModifier(destination, "existing_title", "Destination", ModifierType.String);
        AddModifier(destination, "existing_count", "7", ModifierType.Int32);
        AddModifier(destination, "default_enabled", "0", ModifierType.Bool);
        AddModifier(destination, "default_delay", "0", ModifierType.Int64);

        var source = new IniModifierCollection();
        AddModifier(source, "existing_title", "Source", ModifierType.String);
        AddModifier(source, "existing_count", "42", ModifierType.Int32);
        AddModifier(source, "default_enabled", "1", ModifierType.Bool);
        AddModifier(source, "default_delay", "1500", ModifierType.Int64);
        AddModifier(source, "missing_rating", "3", ModifierType.UInt32);

        destination.Union(source);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(destination.Extract("existing_title", out string title), Is.True);
            Assert.That(title, Is.EqualTo("Destination"));
            Assert.That(destination.Extract("existing_count", out int count), Is.True);
            Assert.That(count, Is.EqualTo(7));
            Assert.That(destination.Extract("default_enabled", out bool enabled), Is.True);
            Assert.That(enabled, Is.True);
            Assert.That(destination.Extract("default_delay", out long delay), Is.True);
            Assert.That(delay, Is.EqualTo(1500));
            Assert.That(destination.Extract("missing_rating", out uint rating), Is.True);
            Assert.That(rating, Is.EqualTo(3U));
        }
    }

    private static void AddModifier(IniModifierCollection collection, string output, string rawValue, ModifierType type, bool isChartFile = false)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(rawValue);
        using var buffer = FixedArray<byte>.Alloc(bytes.Length);
        bytes.CopyTo(buffer.Span);

        var container = new YARGTextContainer<byte>(buffer, YARGTextReader.UTF8Strict);
        YARGTextReader.SkipPureWhitespace(ref container);

        var outline = new IniModifierOutline(output, type);
        collection.Add(ref container, in outline, isChartFile);
    }

    private static void AddModifier(IniModifierCollection collection, in IniModifierOutline outline, string rawValue)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(rawValue);
        using var buffer = FixedArray<byte>.Alloc(bytes.Length);
        bytes.CopyTo(buffer.Span);

        var container = new YARGTextContainer<byte>(buffer, YARGTextReader.UTF8Strict);
        YARGTextReader.SkipPureWhitespace(ref container);
        collection.Add(ref container, in outline, false);
    }

    private static long ExtractAsLong(IniModifierCollection collection, in IniModifierOutline outline)
    {
        switch (outline.Type)
        {
            case ModifierType.Int16 when collection.Extract(outline.Output, out short value): return value;
            case ModifierType.Int32 when collection.Extract(outline.Output, out int value): return value;
            case ModifierType.Int64 or ModifierType.Delay when collection.Extract(outline.Output, out long value): return value;
            default: return long.MinValue;
        }
    }

    private static void AddSngModifier(
        IniModifierCollection collection,
        string output,
        string rawValue,
        ModifierType type,
        int? length = null,
        bool allowsNegative = false)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(rawValue);
        using var buffer = FixedArray<byte>.Alloc(bytes.Length);
        bytes.CopyTo(buffer.Span);

        var container = new YARGTextContainer<byte>(buffer, YARGTextReader.UTF8Strict);
        var outline = new IniModifierOutline(output, type, allowsNegative);
        collection.AddSng(ref container, length ?? bytes.Length, in outline);
    }
}
