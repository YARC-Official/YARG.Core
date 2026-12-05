using System.Text;
using NUnit.Framework;
using YARG.Core.IO.Ini;

namespace YARG.Core.UnitTests.IO.Ini;

public class SongIniHandlerTests
{
    [Test]
    public void ReadSongIniFile_ReturnsEmptyCollectionWhenSongSectionIsMissing()
    {
        var modifiers = ReadSongIni(
            """
            [other]
            name = Ignored
            """
        );

        Assert.That(modifiers.IsEmpty(), Is.True);
    }

    [Test]
    public void ReadSongIniFile_UsesCaseInsensitiveSectionAndModifierLookup()
    {
        var modifiers = ReadSongIni(
            """
            [SoNg]
            NAME = Test Name
            ARTIST = Test Artist
            VIDEO_LOOP = 1
            """
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Extract("name", out string name), Is.True);
            Assert.That(name, Is.EqualTo("Test Name"));
            Assert.That(modifiers.Extract("artist", out string artist), Is.True);
            Assert.That(artist, Is.EqualTo("Test Artist"));
            Assert.That(modifiers.Extract("video_loop", out bool videoLoop), Is.True);
            Assert.That(videoLoop, Is.True);
        }
    }

    [Test]
    public void ReadSongIniFile_IgnoresUnknownSectionsAndUnknownModifiers()
    {
        var modifiers = ReadSongIni(
            """
            [song]
            name = Kept
            unknown_field = Ignored

            [metadata]
            artist = Also Ignored
            """
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Extract("name", out string name), Is.True);
            Assert.That(name, Is.EqualTo("Kept"));
            Assert.That(modifiers.Contains("unknown_field"), Is.False);
            Assert.That(modifiers.Contains("artist"), Is.False);
        }
    }

    [Test]
    public void ReadSongIniFile_AliasOutputsUseLastValueWhenMultipleInputsMapToSameField()
    {
        var modifiers = ReadSongIni(
            """
            [song]
            track = 7
            album_track = 9
            """
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Extract("album_track", out int albumTrack), Is.True);
            Assert.That(albumTrack, Is.EqualTo(9));
            Assert.That(modifiers.IsEmpty(), Is.True);
        }
    }

    [Test]
    public void ReadSongIniFile_ReadsUtf16EncodedFiles()
    {
        var modifiers = ReadSongIni(
            """
            [song]
            name = UTF16 Name
            """,
            Encoding.Unicode
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Extract("name", out string name), Is.True);
            Assert.That(name, Is.EqualTo("UTF16 Name"));
        }
    }

    [TestCase("utf-16BE")]
    [TestCase("utf-32")]
    [TestCase("utf-32BE")]
    public void ReadSongIniFile_DecodesByByteOrderMark(string encodingName)
    {
        var modifiers = ReadSongIni(
            """
            [song]
            name = Café
            """,
            Encoding.GetEncoding(encodingName)
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Extract("name", out string name), Is.True);
            Assert.That(name, Is.EqualTo("Café"));
        }
    }

    [Test]
    public void ReadSongIniFile_DecodesWholeFileAsIso88591WhenItIsNotValidUtf8()
    {
        // C3 A9 is valid UTF-8 on its own, but the later byte E9 isn't, so the whole file is ISO-8859-1
        var modifiers = ReadSongIni([
            .. "[song]\nname = "u8, 0xC3, 0xA9, .. "\nartist = Caf"u8, 0xE9, .. "\n"u8,
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Extract("name", out string name), Is.True);
            Assert.That(name, Is.EqualTo("\u00C3\u00A9"));
            Assert.That(modifiers.Extract("artist", out string artist), Is.True);
            Assert.That(artist, Is.EqualTo("Café"));
        }
    }

    [Test]
    public void ReadSongIniFile_DecodesInvalidBytesAfterUtf8ByteOrderMarkAsReplacementCharacters()
    {
        var modifiers = ReadSongIni([
            0xEF, 0xBB, 0xBF, .. "[song]\nname = Caf"u8, 0xE9, .. "\n"u8,
        ]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Extract("name", out string name), Is.True);
            Assert.That(name, Is.EqualTo("Caf\uFFFD"));
        }
    }

    [Test]
    [SetCulture("tr-TR")]
    public void ReadSongIniFile_MatchesKeysInAnyCaseInAnyCulture()
    {
        var modifiers = ReadSongIni(
            """
            [SONG]
            ARTIST = Someone
            DIFF_GUITAR = 3
            """
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Extract("artist", out string artist), Is.True);
            Assert.That(artist, Is.EqualTo("Someone"));
            Assert.That(modifiers.Extract("diff_guitar", out int guitar), Is.True);
            Assert.That(guitar, Is.EqualTo(3));
        }
    }

    [Test]
    public void ReadSongIniFile_TrimsWhiteSpaceOutsideAsciiFromValues()
    {
        var modifiers = ReadSongIni("[song]\nname = Test\u00A0\nartist = \u00A0Someone\n");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Extract("name", out string name), Is.True);
            Assert.That(name, Is.EqualTo("Test"));
            Assert.That(modifiers.Extract("artist", out string artist), Is.True);
            Assert.That(artist, Is.EqualTo("Someone"));
        }
    }

    [Test]
    public void ReadSongIniFile_LeavesBlankNumberValuesOutAsNotSet()
    {
        // The blank values are nothing, only spaces and a tab, with the line ending in \n or \r\n, and at the end of the file
        var modifiers = ReadSongIni(
            "[song]\r\nalbum_track =\r\nplaylist_track =   \r\ndiff_guitar =\t \ndelay = \n" +
            "preview = \nvideo_start_time =  \nname = Test\ntuning_offset_cents = 0\nsong_length = 7\nsustain_cutoff_threshold =");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Contains("album_track"), Is.False);
            Assert.That(modifiers.Contains("playlist_track"), Is.False);
            Assert.That(modifiers.Contains("diff_guitar"), Is.False);
            Assert.That(modifiers.Contains("delay"), Is.False);
            Assert.That(modifiers.Contains("preview"), Is.False);
            Assert.That(modifiers.Contains("video_start_time"), Is.False);
            Assert.That(modifiers.Contains("sustain_cutoff_threshold"), Is.False);

            // The lines after a blank value are read, and a written 0 is still 0
            Assert.That(modifiers.Extract("name", out string name), Is.True);
            Assert.That(name, Is.EqualTo("Test"));
            Assert.That(modifiers.Extract("tuning_offset_cents", out short cents), Is.True);
            Assert.That(cents, Is.Zero);
            Assert.That(modifiers.Extract("song_length", out long length), Is.True);
            Assert.That(length, Is.EqualTo(7));
        }
    }

    [Test]
    public void ReadSongIniFile_BlankNumberValueReadsAsNotSetOverEarlierLinesOfTheKey()
    {
        // track is another name for album_track; the last line counts, and a blank last line leaves the key not set
        var modifiers = ReadSongIni("[song]\ntrack = 4\nalbum_track =\nplaylist_track = 2\nplaylist_track =\ndiff_band = 3\ndiff_band =\n" +
            "diff_guitar =\ndiff_guitar = 5\n");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Contains("album_track"), Is.False);
            Assert.That(modifiers.Contains("playlist_track"), Is.False);
            Assert.That(modifiers.Contains("diff_band"), Is.False);
            Assert.That(modifiers.Extract("diff_guitar", out int guitar), Is.True);
            Assert.That(guitar, Is.EqualTo(5));
        }
    }

    [Test]
    public void ReadSongIniFile_ReadsBlankTextAndBooleanValuesAsBefore()
    {
        var modifiers = ReadSongIni("[song]\nname =\nvideo_loop =\n");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Extract("name", out string name), Is.True);
            Assert.That(name, Is.Empty);
            Assert.That(modifiers.Extract("video_loop", out bool videoLoop), Is.True);
            Assert.That(videoLoop, Is.False);
        }
    }

    [Test]
    public void ReadSongIniFile_LeavesUnreadableNumberValuesOutAsNotSet()
    {
        // preview_start_time and song_length are 64-bit keys, which still take only 32-bit numbers
        var modifiers = ReadSongIni(
            "[song]\r\nalbum_track = abc\r\nplaylist_track = 12abc\r\ndiff_guitar = 2.5\r\ndiff_bass = --1\r\n" +
            "preview_start_time = 45500 ; ms\npreview_end_time = 01:20\nsong_length = 2147483648\ndelay = 1.5\n" +
            "diff_drums = 10/14\nhopo_frequency = nice\ndiff_keys =  4  \ndiff_vocals = +3\nvideo_start_time = -2147483648\n" +
            "track = 4\nalbum_track = 2.0\nrating = 99999999999\ntuning_offset_cents = 5c");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modifiers.Contains("album_track"), Is.False);
            Assert.That(modifiers.Contains("playlist_track"), Is.False);
            Assert.That(modifiers.Contains("diff_guitar"), Is.False);
            Assert.That(modifiers.Contains("diff_bass"), Is.False);
            Assert.That(modifiers.Contains("preview_start_time"), Is.False);
            Assert.That(modifiers.Contains("preview_end_time"), Is.False);
            Assert.That(modifiers.Contains("song_length"), Is.False);
            Assert.That(modifiers.Contains("delay"), Is.False);
            Assert.That(modifiers.Contains("diff_drums"), Is.False);
            Assert.That(modifiers.Contains("hopo_frequency"), Is.False);
            Assert.That(modifiers.Contains("rating"), Is.False);
            Assert.That(modifiers.Contains("tuning_offset_cents"), Is.False);

            // Spaces around a number and a sign before it are read
            Assert.That(modifiers.Extract("diff_keys", out int keys), Is.True);
            Assert.That(keys, Is.EqualTo(4));
            Assert.That(modifiers.Extract("diff_vocals", out int vocals), Is.True);
            Assert.That(vocals, Is.EqualTo(3));
            Assert.That(modifiers.Extract("video_start_time", out long videoStart), Is.True);
            Assert.That(videoStart, Is.EqualTo(int.MinValue));
        }
    }

    private static IniModifierCollection ReadSongIni(string iniContents, Encoding? encoding = null)
    {
        return ReadSongIni(path => File.WriteAllText(path, iniContents, encoding ?? Encoding.UTF8));
    }

    private static IniModifierCollection ReadSongIni(byte[] iniBytes)
    {
        return ReadSongIni(path => File.WriteAllBytes(path, iniBytes));
    }

    private static IniModifierCollection ReadSongIni(Action<string> write)
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.ini");
        try
        {
            write(path);
            return SongIniHandler.ReadSongIniFile(path);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
