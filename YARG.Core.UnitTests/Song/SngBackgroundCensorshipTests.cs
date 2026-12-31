using System.Text;
using NUnit.Framework;
using YARG.Core.IO;
using YARG.Core.Song;
using YARG.Core.Venue;
using ChartFormat = YARG.Core.Song.ChartFormat;

namespace YARG.Core.UnitTests.Song;

public class SngBackgroundCensorshipTests
{
    private string _root = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), $"yarg-sng-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    [TestCase(SongRating.Mature)]
    [TestCase(SongRating.Sensitive_Content)]
    public void UncensoredVideoBesideTheSngIsHiddenWhenCensoring(SongRating rating)
    {
        var entry = CreateEntry(rating);
        WriteVideo("song.mp4", 1);

        Assert.That(LoadVideoMarker(entry, enableCensoring: true), Is.Null);
    }

    [Test]
    public void CleanVideoBesideTheSngIsUsedWhenCensoring()
    {
        var entry = CreateEntry(SongRating.Mature);
        WriteVideo("song.mp4", 1);
        WriteVideo("song_clean.mp4", 2);

        Assert.That(LoadVideoMarker(entry, enableCensoring: true), Is.EqualTo(2));
    }

    [TestCase(SongRating.Mature, false)]
    [TestCase(SongRating.Family_Friendly, true)]
    public void VideoBesideTheSngIsUsedWhenNothingNeedsCensoring(SongRating rating, bool enableCensoring)
    {
        var entry = CreateEntry(rating);
        WriteVideo("song.mp4", 1);

        Assert.That(LoadVideoMarker(entry, enableCensoring), Is.EqualTo(1));
    }

    [Test]
    public void VideoInsideTheSngFollowsTheCensorSetting()
    {
        var entry = CreateEntry(SongRating.Mature, ("video.mp4", new byte[] { 3 }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(LoadVideoMarker(entry, enableCensoring: true), Is.Null);
            Assert.That(LoadVideoMarker(entry, enableCensoring: false), Is.EqualTo(3));
        }
    }

    [Test]
    public void CleanVideoInsideTheSngIsUsedWhenCensoring()
    {
        var entry = CreateEntry(SongRating.Mature,
            ("video.mp4", new byte[] { 3 }), ("video_clean.mp4", new byte[] { 4 }));

        Assert.That(LoadVideoMarker(entry, enableCensoring: true), Is.EqualTo(4));
    }

    private static int? LoadVideoMarker(SngEntry entry, bool enableCensoring)
    {
        using var background = entry.LoadBackground(enableCensoring);
        return background?.Type == BackgroundType.Video ? background.Stream!.ReadByte() : null;
    }

    private void WriteVideo(string name, byte marker) => File.WriteAllBytes(Path.Combine(_root, name), new[] { marker });

    private SngEntry CreateEntry(SongRating rating, params (string Name, byte[] Data)[] extraFiles)
    {
        string path = Path.Combine(_root, "song.sng");
        string midi = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory,
            "../../../../Parsing/Test Charts/test.mid"));
        var files = extraFiles.Prepend(("notes.mid", File.ReadAllBytes(midi))).ToArray();
        WriteSng(path, files, ("name", "NAME"), ("artist", "ARTIST"), ("song_length", "1000"), ("rating", GetIniRating(rating)));

        using var sng = SngFile.TryLoadFromFile(path, true);
        Assert.That(sng.TryGetListing("notes.mid", out var listing), Is.True);
        var result = SngEntry.ProcessNewEntry(in sng, in listing, new FileInfo(path), ChartFormat.Mid, "");
        Assert.That(result.HasValue, Is.True);
        Assert.That(result.Value.GetSongRating(false), Is.EqualTo(rating));
        return result.Value;
    }

    private static string GetIniRating(SongRating rating) => rating switch
    {
        SongRating.Family_Friendly => "1",
        SongRating.Mature => "3",
        SongRating.Sensitive_Content => "5",
        _ => throw new ArgumentOutOfRangeException(nameof(rating)),
    };

    private static void WriteSng(string path, (string Name, byte[] Data)[] files, params (string Key, string Value)[] metadata)
    {
        using var metadataStream = new MemoryStream();
        using (var writer = new BinaryWriter(metadataStream, Encoding.UTF8, true))
        {
            writer.Write((ulong) metadata.Length);
            foreach (var (key, value) in metadata)
            {
                writer.Write(key.Length);
                writer.Write(Encoding.UTF8.GetBytes(key));
                writer.Write(value.Length);
                writer.Write(Encoding.UTF8.GetBytes(value));
            }
        }

        using var output = new BinaryWriter(File.Create(path));
        output.Write(Encoding.ASCII.GetBytes("SNGPKG"));
        output.Write(1u);
        output.Write(new byte[16]);
        output.Write(metadataStream.Length);
        output.Write(metadataStream.ToArray());

        long listingLength = sizeof(ulong) + files.Sum(file => 1 + file.Name.Length + 2 * sizeof(long));
        long position = output.BaseStream.Position + sizeof(long) + listingLength + sizeof(long);
        output.Write(listingLength);
        output.Write((ulong) files.Length);
        foreach (var (name, data) in files)
        {
            output.Write((byte) name.Length);
            output.Write(Encoding.UTF8.GetBytes(name));
            output.Write((long) data.Length);
            output.Write(position);
            position += data.Length;
        }

        output.Write(files.Sum(file => (long) file.Data.Length));
        foreach (var (_, data) in files)
        {
            output.Write(data.Select((value, index) => (byte) (value ^ index)).ToArray());
        }
    }
}
