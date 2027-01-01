using System.IO.Compression;
using Starlight.Launcher.Services.Replays;

namespace Starlight.Launcher.Tests;

public sealed class ZipRepairTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("zip-repair-");

    private string _source => Path.Combine(_dir.FullName, "broken.zip");
    private string _target => Path.Combine(_dir.FullName, "fixed", "replay.zip");

    public void Dispose() => _dir.Delete(true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingCentralDirectory_IsRebuilt(bool streamed)
    {
        var zip = CreateZip(streamed);
        File.WriteAllBytes(_source, zip[..DirectoryOffset(zip)]);

        Assert.Equal(3, ZipRepair.TryRepair(_source, _target));
        Assert.Equal(["first.txt", "folder/second.txt", "third.txt"], ReadAll());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EntryCutOffHalfway_IsDropped(bool streamed)
    {
        var zip = CreateZip(streamed);
        File.WriteAllBytes(_source, zip[..(DirectoryOffset(zip) - 20)]);

        Assert.Equal(2, ZipRepair.TryRepair(_source, _target));
        Assert.Equal(["first.txt", "folder/second.txt"], ReadAll());
    }

    [Theory]
    [InlineData("")]
    [InlineData("this is not a zip at all, but it is long enough to hold a header")]
    public void NothingToRecover_WritesNoFile(string content)
    {
        File.WriteAllText(_source, content);

        Assert.Equal(0, ZipRepair.TryRepair(_source, _target));
        Assert.False(File.Exists(_target));
    }

    [Fact]
    public void RepairInPlace_IsRefused()
    {
        File.WriteAllBytes(_source, CreateZip(false));

        _ = Assert.Throws<ArgumentException>(() => ZipRepair.TryRepair(_source, _source));
    }

    private string[] ReadAll()
    {
        using var zip = ZipFile.OpenRead(_target);
        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            Assert.Equal(Content(entry.FullName), reader.ReadToEnd());
        }

        return [.. zip.Entries.Select(e => e.FullName)];
    }

    private static string Content(string name) => string.Concat(Enumerable.Repeat(name, 100));

    private static byte[] CreateZip(bool streamed)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(streamed ? new ForwardStream(stream) : stream, ZipArchiveMode.Create, true))
        {
            foreach (var name in new[] { "first.txt", "folder/second.txt", "third.txt" })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(Content(name));
            }
        }

        return stream.ToArray();
    }

    private static int DirectoryOffset(byte[] zip) => BitConverter.ToInt32(zip, zip.Length - 6);

    private sealed class ForwardStream(Stream inner) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
    }
}
