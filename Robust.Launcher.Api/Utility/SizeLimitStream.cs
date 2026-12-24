using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Robust.Launcher.Api.Models;

namespace Robust.Launcher.Api.Utility;

/// <summary>
/// Read-only stream that fails once more than <paramref name="maxSize"/> bytes were read from the base stream.
/// </summary>
public sealed class SizeLimitStream(Stream baseStream, long maxSize) : Stream
{
    private long _totalRead;

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => CountRead(await baseStream.ReadAsync(buffer, cancellationToken));

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count)
        => CountRead(baseStream.Read(buffer, offset, count));

    private int CountRead(int read)
    {
        _totalRead += read;
        return _totalRead > maxSize ? throw CreateException(maxSize) : read;
    }

    internal static UpdateException CreateException(long maxSize)
        => new($"Server response exceeds the limit of {maxSize} bytes!");

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            baseStream.Dispose();

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await baseStream.DisposeAsync();
        await base.DisposeAsync();
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
