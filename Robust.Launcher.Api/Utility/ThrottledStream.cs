using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Robust.Launcher.Api.Utility;

public static class DownloadThrottle
{
    public static Func<long>? LimitProvider { get; set; }

    /// <summary>
    /// Extra limit for downloads started inside <see cref="EnterBackground"/>.
    /// </summary>
    public static Func<long>? BackgroundLimitProvider { get; set; }

    private static readonly AsyncLocal<bool> _background = new();
    private static readonly Bucket _total = new();
    private static readonly Bucket _backgroundOnly = new();

    private static long GetTotalLimit() => LimitProvider?.Invoke() ?? 0;

    private static long GetBackgroundLimit() => _background.Value ? BackgroundLimitProvider?.Invoke() ?? 0 : 0;

    /// <summary>
    /// Lowest limit that applies to the caller, zero means unlimited.
    /// </summary>
    public static long CurrentLimit
    {
        get
        {
            var total = GetTotalLimit();
            var background = GetBackgroundLimit();

            if (total <= 0)
                return background;

            return background <= 0 ? total : Math.Min(total, background);
        }
    }

    /// <summary>
    /// Marks everything the current async flow downloads until disposal as background.
    /// </summary>
    public static IDisposable EnterBackground()
    {
        var scope = new BackgroundScope(_background.Value);
        _background.Value = true;
        return scope;
    }

    internal static TimeSpan Consume(int bytes)
    {
        var total = _total.Consume(bytes, GetTotalLimit());
        var background = _backgroundOnly.Consume(bytes, GetBackgroundLimit());
        return total > background ? total : background;
    }

    internal static int ChunkSize(int requested, long limit)
        => (int)Math.Min(requested, Math.Max(4096, limit / 10));

    private sealed class Bucket
    {
        private readonly Lock _lock = new();
        private double _budget;
        private long _lastTimestamp;

        public TimeSpan Consume(int bytes, long limit)
        {
            if (limit <= 0)
                return TimeSpan.Zero;

            lock (_lock)
            {
                var now = Stopwatch.GetTimestamp();
                var elapsed = Stopwatch.GetElapsedTime(_lastTimestamp, now).TotalSeconds;
                _lastTimestamp = now;

                var burst = limit / 4d;
                _budget = Math.Min(burst, _budget + (elapsed * limit)) - bytes;

                return _budget >= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(-_budget / limit);
            }
        }
    }

    private sealed class BackgroundScope(bool previous) : IDisposable
    {
        public void Dispose() => _background.Value = previous;
    }
}

public sealed class ThrottledStream(Stream baseStream) : Stream
{
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var limit = DownloadThrottle.CurrentLimit;
        if (limit <= 0 || buffer.Length == 0)
            return await baseStream.ReadAsync(buffer, cancellationToken);

        var read = await baseStream.ReadAsync(buffer[..DownloadThrottle.ChunkSize(buffer.Length, limit)], cancellationToken);
        if (read > 0)
        {
            var delay = DownloadThrottle.Consume(read);
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, cancellationToken);
        }

        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count)
        => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        var limit = DownloadThrottle.CurrentLimit;
        if (limit <= 0 || buffer.Length == 0)
            return baseStream.Read(buffer);

        var read = baseStream.Read(buffer[..DownloadThrottle.ChunkSize(buffer.Length, limit)]);
        if (read > 0)
        {
            var delay = DownloadThrottle.Consume(read);
            if (delay > TimeSpan.Zero)
                Thread.Sleep(delay);
        }

        return read;
    }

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
