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

        AddModifier(collection, "bad_double", "not a decimal", ModifierType.Double);
        AddModifier(collection, "bad_range", "invalid", ModifierType.Int64Array);

        using (Assert.EnterMultipleScope())
        {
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

    [TestCase(ModifierType.UInt64)]
    [TestCase(ModifierType.Int64)]
    [TestCase(ModifierType.UInt32)]
    [TestCase(ModifierType.Int32)]
    [TestCase(ModifierType.UInt16)]
    [TestCase(ModifierType.Int16)]
    [TestCase(ModifierType.Float)]
    [TestCase(ModifierType.Double)]
    [TestCase(ModifierType.Int64Array)]
    public void Add_LeavesBlankNumberValueOutAsNotSet(ModifierType type)
    {
        var collection = new IniModifierCollection();

        // A blank value is nothing, or only white space, up to the end of the line, no-break spaces too
        foreach (string blank in new[] { "", "   ", "\t\n5", "  \r\n5", "\u00A0", " \u00A0\t\n5", "\u00A0\r\n5" })
        {
            AddRawModifier(collection, "blank", blank, type);
        }
        AddModifier(collection, "zero", "0", type);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Contains("blank"), Is.False);
            Assert.That(collection.Contains("zero"), Is.True);
        }
    }

    [TestCase(ModifierType.Int64)]
    [TestCase(ModifierType.Double)]
    public void Add_LeavesChartSongValueOfOnlyANoBreakSpaceOutAsNotSet(ModifierType type)
    {
        var collection = new IniModifierCollection();

        AddRawModifier(collection, "blank", "\u00A0\r\n", type, isChartFile: true);
        AddModifier(collection, "zero", "0", type, isChartFile: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Contains("blank"), Is.False);
            Assert.That(collection.Contains("zero"), Is.True);
        }
    }

    [TestCase(ModifierType.UInt64)]
    [TestCase(ModifierType.Int64)]
    [TestCase(ModifierType.UInt32)]
    [TestCase(ModifierType.Int32)]
    [TestCase(ModifierType.UInt16)]
    [TestCase(ModifierType.Int16)]
    [TestCase(ModifierType.Float)]
    [TestCase(ModifierType.Double)]
    [TestCase(ModifierType.Int64Array)]
    public void AddSng_LeavesBlankNumberValueOutAsNotSet(ModifierType type)
    {
        var collection = new IniModifierCollection();

        AddSngModifier(collection, "empty", "", type);
        AddSngModifier(collection, "spaces", "   ", type);
        AddSngModifier(collection, "no_break_space", " \u00A0", type);
        AddSngModifier(collection, "zero", "0", type);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Contains("empty"), Is.False);
            Assert.That(collection.Contains("spaces"), Is.False);
            Assert.That(collection.Contains("no_break_space"), Is.False);
            Assert.That(collection.Contains("zero"), Is.True);
        }
    }

    [TestCase(ModifierType.UInt64)]
    [TestCase(ModifierType.Int64)]
    [TestCase(ModifierType.UInt32)]
    [TestCase(ModifierType.Int32)]
    [TestCase(ModifierType.UInt16)]
    [TestCase(ModifierType.Int16)]
    [TestCase(ModifierType.Float)]
    [TestCase(ModifierType.Double)]
    [TestCase(ModifierType.Int64Array)]
    public void Add_BlankNumberValueRemovesEarlierLineOfTheKey(ModifierType type)
    {
        var collection = new IniModifierCollection();

        AddModifier(collection, "key", "5", type);
        AddRawModifier(collection, "key", "  ", type);
        AddSngModifier(collection, "sng_key", "5", type);
        AddSngModifier(collection, "sng_key", " ", type);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Contains("key"), Is.False);
            Assert.That(collection.Contains("sng_key"), Is.False);
        }
    }

    [Test]
    public void Add_NumberValueAfterBlankOneIsRead()
    {
        var collection = new IniModifierCollection();

        AddRawModifier(collection, "count_after_blank", "", ModifierType.Int32);
        AddModifier(collection, "count_after_blank", "5", ModifierType.Int32);

        Assert.That(collection.Extract("count_after_blank", out int value), Is.True);
        Assert.That(value, Is.EqualTo(5));
    }

    [Test]
    public void Add_ReadsBlankTextAndBooleanValuesAsBefore()
    {
        var collection = new IniModifierCollection();

        AddRawModifier(collection, "text", "", ModifierType.String);
        AddRawModifier(collection, "flag", "", ModifierType.Bool);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Extract("text", out string text), Is.True);
            Assert.That(text, Is.Empty);
            Assert.That(collection.Extract("flag", out bool flag), Is.True);
            Assert.That(flag, Is.False);
        }
    }

    [Test]
    public void Union_FillsBlankNumberValueFromSource()
    {
        var destination = new IniModifierCollection();
        AddRawModifier(destination, "difficulty", "  ", ModifierType.Int32);

        var source = new IniModifierCollection();
        AddModifier(source, "difficulty", "3", ModifierType.Int32);

        destination.Union(source);

        Assert.That(destination.Extract("difficulty", out int difficulty), Is.True);
        Assert.That(difficulty, Is.EqualTo(3));
    }

    // The tests of each type name their keys by it, as a debug build requires each key to keep one type
    private static readonly ModifierType[] WholeNumberTypes =
    {
        ModifierType.UInt64, ModifierType.Int64, ModifierType.UInt32,
        ModifierType.Int32, ModifierType.UInt16, ModifierType.Int16,
    };

    // Numbers in another form than an optional sign and digits within the 32-bit range, such as a time, a decimal,
    // a fraction, a word, two signs, digits and letters, a comment after a number, and numbers out of the range
    private static readonly string[] UnreadableNumbers =
    {
        "01:20", "2.5", "10/14", "nice", "--1", "12abc", "45500 ; ms", "1 2",
        "2147483648", "-2147483649", "99999999999999999999",
    };

    // With spaces, tabs or no-break spaces around it
    private static readonly string[] ReadableTwelves = { "12", "+12", "012", "  12  ", "\t12\t", "\u00A012\u00A0" };

    [Test]
    public void Add_LeavesUnreadableWholeNumberOutAsNotSet(
        [ValueSource(nameof(WholeNumberTypes))] ModifierType type,
        [ValueSource(nameof(UnreadableNumbers))] string value)
    {
        var collection = new IniModifierCollection();
        string iniKey = $"ini_{type}", sngKey = $"sng_{type}";

        AddRawModifier(collection, iniKey, value, type);
        AddSngModifier(collection, sngKey, value, type);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Contains(iniKey), Is.False);
            Assert.That(collection.Contains(sngKey), Is.False);
        }
    }

    [Test]
    public void Add_ReadsWholeNumberWithSignOrWhiteSpaceAroundIt(
        [ValueSource(nameof(WholeNumberTypes))] ModifierType type,
        [ValueSource(nameof(ReadableTwelves))] string value)
    {
        var collection = new IniModifierCollection();
        string iniKey = $"ini_{type}", sngKey = $"sng_{type}";

        AddRawModifier(collection, iniKey, value, type);
        AddSngModifier(collection, sngKey, value, type);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ExtractWholeNumber(collection, iniKey, type), Is.EqualTo(12));
            Assert.That(ExtractWholeNumber(collection, sngKey, type), Is.EqualTo(12));
        }
    }

    [TestCase(ModifierType.Int32, "2147483647", 2147483647L)]
    [TestCase(ModifierType.Int32, "-2147483648", -2147483648L)]
    [TestCase(ModifierType.Int64, "2147483647", 2147483647L)]
    [TestCase(ModifierType.Int64, "-2147483648", -2147483648L)]
    [TestCase(ModifierType.Int64, "-12", -12L)]
    // A number the key's type can't hold
    [TestCase(ModifierType.UInt32, "-5", 0L)]
    [TestCase(ModifierType.UInt64, "-5", 0L)]
    [TestCase(ModifierType.UInt16, "70000", 65535L)]
    [TestCase(ModifierType.Int16, "40000", 32767L)]
    [TestCase(ModifierType.Int16, "-40000", -32768L)]
    public void Add_ReadsWholeNumberWithinThe32BitRange(ModifierType type, string value, long expected)
    {
        var collection = new IniModifierCollection();
        string iniKey = $"ini_{type}", sngKey = $"sng_{type}";

        AddModifier(collection, iniKey, value, type);
        AddSngModifier(collection, sngKey, value, type);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ExtractWholeNumber(collection, iniKey, type), Is.EqualTo(expected));
            Assert.That(ExtractWholeNumber(collection, sngKey, type), Is.EqualTo(expected));
        }
    }

    [Test]
    public void Add_UnreadableWholeNumberRemovesEarlierLineOfTheKey([ValueSource(nameof(WholeNumberTypes))] ModifierType type)
    {
        var collection = new IniModifierCollection();
        string iniKey = $"ini_{type}", sngKey = $"sng_{type}", afterKey = $"after_{type}";

        AddModifier(collection, iniKey, "5", type);
        AddModifier(collection, iniKey, "12abc", type);
        AddSngModifier(collection, sngKey, "5", type);
        AddSngModifier(collection, sngKey, "2.5", type);
        AddModifier(collection, afterKey, "nice", type);
        AddModifier(collection, afterKey, "5", type);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collection.Contains(iniKey), Is.False);
            Assert.That(collection.Contains(sngKey), Is.False);
            Assert.That(ExtractWholeNumber(collection, afterKey, type), Is.EqualTo(5));
        }
    }

    [Test]
    public void Add_ReadsChartSongSectionNumbersAsBefore()
    {
        var collection = new IniModifierCollection();

        AddModifier(collection, "Resolution", "480abc", ModifierType.Int64, isChartFile: true);

        Assert.That(collection.Extract("Resolution", out long resolution), Is.True);
        Assert.That(resolution, Is.EqualTo(480));
    }

    [Test]
    public void Union_FillsUnreadableNumberValueFromSource()
    {
        var destination = new IniModifierCollection();
        AddModifier(destination, "preview_start", "2.5", ModifierType.Int64);

        var source = new IniModifierCollection();
        AddModifier(source, "preview_start", "12500", ModifierType.Int64);

        destination.Union(source);

        Assert.That(destination.Extract("preview_start", out long previewStart), Is.True);
        Assert.That(previewStart, Is.EqualTo(12500));
    }

    private static long? ExtractWholeNumber(IniModifierCollection collection, string key, ModifierType type)
    {
        switch (type)
        {
            case ModifierType.UInt64: return collection.Extract(key, out ulong uint64) ? (long) uint64 : null;
            case ModifierType.Int64:  return collection.Extract(key, out long int64) ? int64 : null;
            case ModifierType.UInt32: return collection.Extract(key, out uint uint32) ? uint32 : null;
            case ModifierType.Int32:  return collection.Extract(key, out int int32) ? int32 : null;
            case ModifierType.UInt16: return collection.Extract(key, out ushort uint16) ? uint16 : null;
            case ModifierType.Int16:  return collection.Extract(key, out short int16) ? int16 : null;
            default: throw new ArgumentOutOfRangeException(nameof(type));
        }
    }

    // Unlike AddModifier, leaves the value's leading white space and line breaks, as the reader does at a key's `=`
    private static void AddRawModifier(IniModifierCollection collection, string output, string rawValue, ModifierType type,
        bool isChartFile = false)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(rawValue);
        using var buffer = FixedArray<byte>.Alloc(bytes.Length);
        bytes.CopyTo(buffer.Span);

        var container = new YARGTextContainer<byte>(buffer, YARGTextReader.UTF8Strict);
        YARGTextReader.SkipWhitespace(ref container);

        var outline = new IniModifierOutline(output, type);
        collection.Add(ref container, in outline, isChartFile);
    }

    private static void AddModifier(IniModifierCollection collection, string output, string rawValue, ModifierType type,
        bool isChartFile = false)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(rawValue);
        using var buffer = FixedArray<byte>.Alloc(bytes.Length);
        bytes.CopyTo(buffer.Span);

        var container = new YARGTextContainer<byte>(buffer, YARGTextReader.UTF8Strict);
        YARGTextReader.SkipPureWhitespace(ref container);

        var outline = new IniModifierOutline(output, type);
        collection.Add(ref container, in outline, isChartFile);
    }

    private static void AddSngModifier(
        IniModifierCollection collection,
        string output,
        string rawValue,
        ModifierType type,
        int? length = null)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(rawValue);
        using var buffer = FixedArray<byte>.Alloc(bytes.Length);
        bytes.CopyTo(buffer.Span);

        var container = new YARGTextContainer<byte>(buffer, YARGTextReader.UTF8Strict);
        var outline = new IniModifierOutline(output, type);
        collection.AddSng(ref container, length ?? bytes.Length, in outline);
    }
}
