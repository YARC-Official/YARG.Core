using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using YARG.Core.Extensions;
using YARG.Core.Song;
using YARG.Core.Song.Cache;
using YARG.Core.UnitTests.Song;

namespace YARG.Core.UnitTests.Scanning;

/// <summary>
/// Checks that reopening the song cache gives the same library as the scan that wrote it.
/// </summary>
[TestFixture]
[NonParallelizable]
public class SongCacheReloadTests
{
    private string _root = null!;

    private string CachePath => Path.Combine(_root, "songcache.bin");

    [SetUp]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), $"yarg-cache-reload-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void DeleteRoot() => Directory.Delete(_root, true);

    [TestCase(1150, 2f)]
    [TestCase(2300, null)]
    public void VocalScrollSpeed_SurvivesReopeningCache(int scrollSpeed, float? expected)
    {
        CreateSongs("first", scrollSpeed, "song");

        Assert.That(Scan(quick: false).Single().VocalScrollSpeedScalingFactor, Is.EqualTo(expected));
        Assert.That(Scan(quick: true).Single().VocalScrollSpeedScalingFactor, Is.EqualTo(expected));
        Assert.That(CacheHandler.Progress.Stage, Is.EqualTo(ScanStage.LoadingCache));
        Assert.That(Scan(quick: false).Single().VocalScrollSpeedScalingFactor, Is.EqualTo(expected));
    }

    [Test]
    public void DamagedCache_NeverHidesSongs()
    {
        CreateSongs("first", 2300, "one", "two");
        CreateSongs("second", 2300, "three", "four");
        Assert.That(Scan(quick: false), Has.Length.EqualTo(4));
        byte[] cache = File.ReadAllBytes(CachePath);

        var incomplete = new List<string>();
        for (int length = 0; length < cache.Length; length += 7)
        {
            File.WriteAllBytes(CachePath, cache[..length]);
            var names = Scan(quick: true).Select(entry => entry.Name.ToString()).OrderBy(name => name).ToArray();
            if (!names.SequenceEqual(new[] { "four", "one", "three", "two" }))
            {
                incomplete.Add($"{length}: {string.Join(",", names)}");
            }
        }

        Assert.That(incomplete, Is.Empty, $"Full cache length: {cache.Length}");
    }

    private SongEntry[] Scan(bool quick)
    {
        return CacheHandler.RunScan(quick, CachePath, Path.Combine(_root, "badsongs.txt"), false,
                new() { Path.Combine(_root, "library") })
            .Entries.Values.SelectMany(entries => entries).ToArray();
    }

    private void CreateSongs(string folder, int scrollSpeed, params string[] names)
    {
        string songs = Path.Combine(_root, "library", folder, "songs");
        Directory.CreateDirectory(songs);
        File.WriteAllText(Path.Combine(songs, "songs.dta"), string.Concat(names.Select(name => $$"""
            ({{name}}
              (name "{{name}}")
              (song_length 60000)
              (song_scroll_speed {{scrollSpeed}})
              (song (name "songs/{{name}}/{{name}}") (pans (0.0)) (vols (0.0)) (cores (0.0)))
            )

            """)));
        for (int i = 0; i < names.Length; i++)
        {
            string song = Path.Combine(songs, names[i]);
            Directory.CreateDirectory(song);
            byte[] midi = SongEntryScanningTests.SparseHarmonyMidi("interior");
            File.WriteAllBytes(Path.Combine(song, names[i] + ".mid"), midi);
            using var mogg = File.Create(Path.Combine(song, names[i] + ".mogg"));
            mogg.Write(RBCONEntry.UNENCRYPTED_MOGG, Endianness.Little);
        }
    }
}
