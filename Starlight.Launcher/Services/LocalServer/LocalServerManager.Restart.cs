using Serilog;
using Starlight.Launcher.UI.Models.LocalServer;

namespace Starlight.Launcher.Services.LocalServer;

public sealed partial class LocalServerManager
{
    private const string ShutdownCommand = "shutdown";

    private readonly CrashRestartPolicy _restartPolicy = new();
    private bool _shutdownRequested;

    private sealed record ServerLaunch(
        LocalServerStorage Storage,
        string Source,
        string SourceName,
        string BuildHash,
        DateTimeOffset BuildTime,
        string InstallDir);

    private Func<Task>? TryPrepareRestart(ServerLaunch launch, TimeSpan uptime)
    {
        if (_shutdownRequested || !_stopTask.IsCompleted || _restartPolicy.NextDelay(uptime) is not { } delay)
            return null;

        var cts = new CancellationTokenSource();
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempt = _restartPolicy.Attempt;

        _process = null;
        _startCts = cts;
        _startTask = finished.Task;

        return () => RestartAsync(launch, delay, attempt, cts, finished);
    }

    private async Task RestartAsync(
        ServerLaunch launch,
        TimeSpan delay,
        int attempt,
        CancellationTokenSource cts,
        TaskCompletionSource finished)
    {
        using var _ = cts;
        var cancel = cts.Token;

        try
        {
            SetState(new LocalServerState(
                LocalServerPhase.Restarting, launch.SourceName, launch.BuildHash, launch.BuildTime,
                RestartAttempt: attempt, MaxRestartAttempts: CrashRestartPolicy.MaxAttempts));
            AppendLine(
                $"[Starlight.Launcher] Server crashed, restarting in {delay.TotalSeconds:0} s (attempt {attempt} of {CrashRestartPolicy.MaxAttempts}).",
                isError: true);

            await Task.Delay(delay, cancel);
            await LaunchAsync(launch, prepare: null, cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            SetState(new LocalServerState(LocalServerPhase.Stopped, launch.SourceName, launch.BuildHash));
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to restart local server after a crash");
            AppendLine($"[Starlight.Launcher] Failed to restart the server: {e.Message}", isError: true);
            SetState(new LocalServerState(LocalServerPhase.Error, launch.SourceName, launch.BuildHash, ErrorMessage: e.Message));
        }
        finally
        {
            lock (_lock)
                _startCts = null;

            finished.SetResult();
        }
    }
}
