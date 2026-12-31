using NUnit.Framework;
using YARG.Core.IO;

namespace YARG.Core.UnitTests.IO.TextReader;

public class YARGTextReaderTests
{
    [TestCase(new byte[0])]
    [TestCase(new byte[] { (byte) '[' })]
    [TestCase(new byte[] { 0xFF, 0xFE })]
    public void DecodeFile_ReadsDataShorterThanThreeBytesAsEmpty(byte[] bytes)
    {
        using var data = FixedArray<byte>.Alloc(bytes.Length);
        bytes.CopyTo(data.Span);

        Assert.That(YARGTextReader.DecodeFile(data), Is.Empty);
    }
}
