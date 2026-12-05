using System.Text;
using NUnit.Framework;
using YARG.Core.IO;

namespace YARG.Core.UnitTests.IO.SngHandler;

public class SngFileTests
{
    [TestCase(1u, true)]
    [TestCase(0u, false)]
    [TestCase(2u, false)]
    public void TryLoadFromFile_LoadsOnlyVersionOne(uint version, bool loads)
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.sng");
        try
        {
            File.WriteAllBytes(path, CreateSng(version));

            var sng = SngFile.TryLoadFromFile(path, true);
            bool loaded = sng.IsLoaded;
            if (loaded)
            {
                sng.Dispose();
            }

            Assert.That(loaded, Is.EqualTo(loads));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Test]
    public void TryLoadFromFile_LeavesBlankNumberMetadataOutAsNotSet()
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.sng");
        try
        {
            File.WriteAllBytes(path, CreateSng(1, ("album_track", ""), ("playlist_track", "  "), ("diff_guitar", "0"),
                ("preview_start_time", " "), ("name", "Test"), ("song_length", "7")));

            var sng = SngFile.TryLoadFromFile(path, true);
            Assert.That(sng.IsLoaded, Is.True);
            try
            {
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(sng.Modifiers.Contains("album_track"), Is.False);
                    Assert.That(sng.Modifiers.Contains("playlist_track"), Is.False);
                    Assert.That(sng.Modifiers.Contains("preview_start_time"), Is.False);
                    Assert.That(sng.Modifiers.Extract("diff_guitar", out int guitar), Is.True);
                    Assert.That(guitar, Is.Zero);
                    Assert.That(sng.Modifiers.Extract("name", out string name), Is.True);
                    Assert.That(name, Is.EqualTo("Test"));
                    Assert.That(sng.Modifiers.Extract("song_length", out long length), Is.True);
                    Assert.That(length, Is.EqualTo(7));
                }
            }
            finally
            {
                sng.Dispose();
            }
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Test]
    public void TryLoadFromFile_LeavesUnreadableNumberMetadataOutAsNotSet()
    {
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.sng");
        try
        {
            File.WriteAllBytes(path, CreateSng(1, ("album_track", "nice"), ("playlist_track", " 12 "), ("diff_guitar", "2.5"),
                ("diff_bass", "--1"), ("diff_drums", "10/14"), ("preview_start_time", "2147483648"),
                ("preview_end_time", "01:20"), ("song_length", "12abc"), ("diff_keys", "+4")));

            var sng = SngFile.TryLoadFromFile(path, true);
            Assert.That(sng.IsLoaded, Is.True);
            try
            {
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(sng.Modifiers.Contains("album_track"), Is.False);
                    Assert.That(sng.Modifiers.Contains("diff_guitar"), Is.False);
                    Assert.That(sng.Modifiers.Contains("diff_bass"), Is.False);
                    Assert.That(sng.Modifiers.Contains("diff_drums"), Is.False);
                    Assert.That(sng.Modifiers.Contains("preview_start_time"), Is.False);
                    Assert.That(sng.Modifiers.Contains("preview_end_time"), Is.False);
                    Assert.That(sng.Modifiers.Contains("song_length"), Is.False);
                    Assert.That(sng.Modifiers.Extract("playlist_track", out int playlistTrack), Is.True);
                    Assert.That(playlistTrack, Is.EqualTo(12));
                    Assert.That(sng.Modifiers.Extract("diff_keys", out int keys), Is.True);
                    Assert.That(keys, Is.EqualTo(4));
                }
            }
            finally
            {
                sng.Dispose();
            }
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    // A .sng file with the given metadata and no files
    private static byte[] CreateSng(uint version, params (string Key, string Value)[] metadata)
    {
        using var pairs = new MemoryStream();
        foreach (var (key, value) in metadata)
        {
            byte[] keyBytes = Encoding.UTF8.GetBytes(key);
            byte[] valueBytes = Encoding.UTF8.GetBytes(value);
            pairs.Write(BitConverter.GetBytes(keyBytes.Length));
            pairs.Write(keyBytes);
            pairs.Write(BitConverter.GetBytes(valueBytes.Length));
            pairs.Write(valueBytes);
        }

        using var stream = new MemoryStream();
        stream.Write("SNGPKG"u8);
        stream.Write(BitConverter.GetBytes(version));
        stream.Write(new byte[16]);                 // Mask
        stream.Write(BitConverter.GetBytes(8UL + (ulong) pairs.Length)); // Metadata length
        stream.Write(BitConverter.GetBytes((ulong) metadata.Length));    // Metadata count
        stream.Write(pairs.ToArray());
        stream.Write(BitConverter.GetBytes(8UL));   // File index length
        stream.Write(BitConverter.GetBytes(0UL));   // File count
        stream.Write(BitConverter.GetBytes(0UL));   // File data length
        return stream.ToArray();
    }
}
