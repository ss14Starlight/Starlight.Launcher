using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Diagnostics;
using Starlight.Launcher.UI.Models.Helpers;
using Starlight.Launcher.UI.Native;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Development;

/// <summary>
/// Live stdout/stderr of the game, the same text the client log gets.
/// </summary>
public partial class GameConsole : LocalizedComponentBase
{
    private const int MaxLines = 5000;

    private static readonly TimeSpan _flushInterval = TimeSpan.FromMilliseconds(150);

    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private ISnackbar _snackbar { get; set; } = default!;

    [Parameter] public Func<Task>? OpenLogs { get; set; }

    private readonly RingBuffer<ConsoleLine> _lines = new(MaxLines);
    private readonly ConcurrentQueue<ConsoleLine> _pending = new();
    private int _flushScheduled;
    private bool _autoScroll = true;
    private string? _filter;
    private bool _errorsOnly;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _lines.AddRange(_bridge.GetClientConsoleBuffer());
        _bridge.ClientConsoleOutput += OnOutput;
    }

    private IReadOnlyList<ConsoleLine> Visible()
    {
        if (!_errorsOnly && string.IsNullOrWhiteSpace(_filter))
            return _lines;

        List<ConsoleLine> visible = [.. _lines];
        if (_errorsOnly)
            _ = visible.RemoveAll(l => !l.IsError);

        if (!string.IsNullOrWhiteSpace(_filter))
            _ = visible.RemoveAll(l => !l.Text.Contains(_filter, StringComparison.OrdinalIgnoreCase));

        return visible;
    }

    // Reader threads only enqueue, the buffer is touched on the renderer thread.
    private void OnOutput(ConsoleLine line)
    {
        _pending.Enqueue(line);
        if (Interlocked.Exchange(ref _flushScheduled, 1) == 0)
            _ = FlushAsync();
    }

    private async Task FlushAsync()
    {
        await Task.Delay(_flushInterval);
        await InvokeAsync(() =>
        {
            _ = Interlocked.Exchange(ref _flushScheduled, 0);
            while (_pending.TryDequeue(out var line))
                _lines.Add(line);

            StateHasChanged();
        });
    }

    private async Task CopyAsync()
    {
        var text = string.Join('\n', Visible().Select(l => $"{l.Timestamp:HH:mm:ss} {l.Text}"));
        _ = await Desktop.CopyAsync(text)
            ? _snackbar.Add(L["development-console-copied"], Severity.Success)
            : _snackbar.Add(L["development-console-copy-failed"], Severity.Warning);
    }

    private async Task OpenLogsAsync()
    {
        if (OpenLogs != null)
            await OpenLogs();
    }

    private void Clear()
    {
        _bridge.ClearClientConsole();
        _lines.Clear();
    }

    public override void Dispose()
    {
        base.Dispose();
        _bridge.ClientConsoleOutput -= OnOutput;
        GC.SuppressFinalize(this);
    }
}
