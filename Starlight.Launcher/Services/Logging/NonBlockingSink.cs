using System.Threading.Channels;
using Serilog.Core;
using Serilog.Events;

namespace Starlight.Launcher.Services.Logging;

/// <summary>
/// Writes to another sink from its own thread and drops events once that sink falls too far behind.
/// </summary>
public sealed class NonBlockingSink : ILogEventSink, IDisposable
{
    private const int Capacity = 10_000;

    private static readonly TimeSpan _flushTimeout = TimeSpan.FromSeconds(1);

    private readonly Channel<LogEvent> _events = Channel.CreateBounded<LogEvent>(
        new BoundedChannelOptions(Capacity) { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });

    private readonly ILogEventSink _inner;
    private readonly Thread _writer;

    public NonBlockingSink(ILogEventSink inner)
    {
        _inner = inner;
        _writer = new Thread(WriteEvents) { IsBackground = true, Name = "Log writer" };
        _writer.Start();
    }

    public void Emit(LogEvent logEvent) => _ = _events.Writer.TryWrite(logEvent);

    public void Dispose()
    {
        _ = _events.Writer.TryComplete();

        if (_writer.Join(_flushTimeout))
            (_inner as IDisposable)?.Dispose();
    }

    private void WriteEvents()
    {
        while (_events.Reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
        {
            while (_events.Reader.TryRead(out var logEvent))
                _inner.Emit(logEvent);
        }
    }
}
