using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Serilog;
using Serilog.Core;
using Starlight.Launcher.Services.Settings;

namespace Starlight.Launcher.Services.DeepLink;

public class LauncherMessaging
{
    private LauncherActivationMessage[] _initialMessages = [];
    private NamedPipeServerStream? _pipeServer;
    private readonly CancellationTokenSource _pipeServerSelfDestruct = new();
    private static readonly Encoding _noBomUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private Task? _serverTask;
    private string _pipeName = "";

    /// <summary>
    /// Decides if this instance may close in favor of a launcher of the given version.
    /// </summary>
    public Func<string?, bool>? CanYieldTo { get; set; }

    public event Action? YieldRequested;

    internal string PipeNameSuffix { get; init; } = "";

    internal TimeSpan ClientTimeout { get; init; } = TimeSpan.FromSeconds(2);

    private const int ConnectAttempts = 5;
    private const int ConnectTimeoutMs = 500;

    // Launchers from before version announcements never answer.
    private static readonly TimeSpan _versionReplyTimeout = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan _takeOverTimeout = TimeSpan.FromSeconds(20);

    private enum SendResult
    {
        Sent,
        NoInstance,
        TakeOver,
    }

    public bool SendMessagesOrClaim(LauncherActivationMessage[] messages, Logger logger, bool sendAnyway = true)
    {
        var actualPipeName = "Starlight.Launcher.CommandPipe";

        if (OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { } runtimeDir && !string.IsNullOrEmpty(runtimeDir))
        {
            if (Environment.GetEnvironmentVariable("FLATPAK_ID") is { Length: > 0 } flatpakId)
                runtimeDir = Path.Combine(runtimeDir, "app", flatpakId);

            actualPipeName = Path.Combine(runtimeDir, actualPipeName);
        }
        else if (!OperatingSystem.IsMacOS())
        {
            actualPipeName += "_" + Convert.ToHexString(Encoding.UTF8.GetBytes(Environment.UserName));
        }

        actualPipeName += PipeNameSuffix;
        _pipeName = actualPipeName;

        var ownVersion = LauncherUpdater.GetVersion();

        for (var attempt = 1; attempt <= ConnectAttempts; attempt++)
        {
            var result = TrySend(actualPipeName, messages, ownVersion, logger);
            if (result == SendResult.TakeOver)
            {
                // Asked only once: an instance that agreed but did not close just gets the messages.
                ownVersion = null;
                if (!WaitForExit(actualPipeName, _takeOverProcessId, _takeOverTimeout))
                {
                    logger.Warning("IPC: older instance did not close in time, relaying to it instead");
                    result = TrySend(actualPipeName, messages, null, logger);
                }
            }

            if (result == SendResult.Sent)
                return true;

            if (TryCreateServer(out var error))
                break;

            logger.Warning($"IPC: an instance owns the pipe but did not answer (attempt {attempt}): {error?.GetType().Name}");
            if (attempt == ConnectAttempts)
                logger.Information("IPC: giving up on the existing instance, becoming primary without a pipe");
        }

        if (sendAnyway)
            _initialMessages = messages;

        return false;
    }

    private int _takeOverProcessId;

    private SendResult TrySend(string pipeName, LauncherActivationMessage[] messages, string? ownVersion, Logger logger)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            client.Connect(ConnectTimeoutMs);

            using var writer = new StreamWriter(client, _noBomUtf8, leaveOpen: true) { AutoFlush = true };

            if (!string.IsNullOrEmpty(ownVersion))
            {
                writer.WriteLine(JsonSerializer.Serialize(LauncherActivationMessage.AnnounceVersion(ownVersion)));
                if (ReadTakeOverReply(client) is { Yield: true } reply)
                {
                    logger.Information($"IPC: older instance {reply.ProcessId} is closing to let version {ownVersion} take over");
                    _takeOverProcessId = reply.ProcessId;
                    return SendResult.TakeOver;
                }
            }

            foreach (var message in messages)
            {
                var json = JsonSerializer.Serialize(message);
                logger.Information($"IPC: relaying {message.ToLogString()} to existing instance");
                writer.WriteLine(json);
            }

            logger.Information($"IPC: relayed {messages.Length} message(s) to the existing instance");
            return SendResult.Sent;
        }
        catch (Exception ex)
        {
            // Must use Console since Serilog isn't wired up yet in pre-init context.
            logger.Information($"IPC: no existing instance reachable ({ex.GetType().Name})");
            return SendResult.NoInstance;
        }
    }

    private static LauncherTakeOverReply? ReadTakeOverReply(Stream pipe)
    {
        using var timeout = new CancellationTokenSource(_versionReplyTimeout);
        using var reader = new StreamReader(pipe, _noBomUtf8, leaveOpen: true);
        try
        {
            var line = reader.ReadLineAsync(timeout.Token).AsTask().GetAwaiter().GetResult();
            return line is null ? null : JsonSerializer.Deserialize<LauncherTakeOverReply>(line);
        }
        catch (Exception e) when (e is OperationCanceledException or JsonException)
        {
            return null;
        }
    }

    private static bool WaitForExit(string pipeName, int processId, TimeSpan timeout)
    {
        var elapsed = Stopwatch.StartNew();

        // Flatpak instances have separate process ids, so the reported one may even be our own.
        if (processId != Environment.ProcessId)
        {
            try
            {
                using var process = Process.GetProcessById(processId);
                if (!process.WaitForExit(timeout))
                    return false;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // Already gone.
            }
        }

        while (elapsed.Elapsed < timeout)
        {
            try
            {
                using var probe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
                probe.Connect(100);
            }
            catch (Exception)
            {
                return true;
            }

            Thread.Sleep(100);
        }

        return false;
    }

    private async Task AnswerVersionAsync(string? version, CancellationToken cancel)
    {
        var yield = CanYieldTo?.Invoke(version) ?? false;
        Log.Information("IPC: launcher {Version} was started, {Decision}", version, yield ? "closing to let it take over" : "staying");

        var reply = JsonSerializer.Serialize(new LauncherTakeOverReply(yield, Environment.ProcessId));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(ClientTimeout);
        await _pipeServer!.WriteAsync(_noBomUtf8.GetBytes(reply + "\n"), timeout.Token).ConfigureAwait(false);

        if (yield)
            YieldRequested?.Invoke();
    }

    private bool TryCreateServer(out Exception? error)
    {
        try
        {
            _pipeServer = CreateServer(_pipeName);
            error = null;
            return true;
        }
        catch (Exception e)
        {
            error = e;
            return false;
        }
    }

    private static NamedPipeServerStream CreateServer(string pipeName)
        => new(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    public void StartServerTask(LauncherCommands lc) => _serverTask = ServerTask(lc);

    public void StopAndWait()
    {
        _pipeServerSelfDestruct.Cancel();

        _pipeServer?.Dispose();

        if (_serverTask == null)
            return;

        try
        {
            _serverTask.Wait();
        }
        catch (OperationCanceledException)
        {
        }
        catch (AggregateException ex) when (
            ex.InnerExceptions.All(e => e is OperationCanceledException or ObjectDisposedException))
        {
        }
    }

    private async Task ServerTask(LauncherCommands lc)
    {
        var token = _pipeServerSelfDestruct.Token;

        foreach (var message in _initialMessages)
        {
            Log.Information("IPC: queueing initial activation message {Message}", message.ToLogString());
            await lc.QueueMessage(message);
        }

        if (_pipeServer == null) return;

        try
        {
            while (true)
            {
                try
                {
                    await _pipeServer.WaitForConnectionAsync(token).ConfigureAwait(false);
                }
                catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException && !token.IsCancellationRequested)
                {
                    Log.Warning(e, "IPC: pipe server broke, recreating it");
                    await RecreateServerAsync(token).ConfigureAwait(false);
                    continue;
                }

                if (token.IsCancellationRequested) break;

                var reader = new StreamReader(_pipeServer, _noBomUtf8, detectEncodingFromByteOrderMarks: true);

                try
                {
                    while (true)
                    {
                        using var timeout = new CancellationTokenSource(ClientTimeout);
                        var line = await reader.ReadLineAsync(timeout.Token).AsTask().WaitAsync(token).ConfigureAwait(false);
                        if (line is null) break;

                        line = line.TrimStart('\uFEFF');

                        LauncherActivationMessage? message;
                        try
                        {
                            message = JsonSerializer.Deserialize<LauncherActivationMessage>(line);
                        }
                        catch (Exception ex)
                        {
                            Log.Warning(ex, "IPC: failed to deserialize line, ignoring");
                            continue;
                        }

                        if (message is { Kind: LauncherActivationKind.AnnounceVersion })
                        {
                            await AnswerVersionAsync(message.Payload, token).ConfigureAwait(false);
                        }
                        else if (message is not null)
                        {
                            Log.Information("IPC: received {Message}", message.ToLogString());
                            await lc.QueueMessage(message);
                        }
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (OperationCanceledException)
                {
                    Log.Warning("IPC: client did not respond in {Timeout}, dropping it", ClientTimeout);
                }
                catch (Exception e)
                {
                    Log.Warning(e, "IPC: exception during a connection");
                }

                // always free the single pipe instance, or the next WaitForConnectionAsync throws
                try
                {
                    // IsConnected is false for a pipe the client has closed, but it still has to be disconnected.
                    _pipeServer.Disconnect();
                }
                catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException)
                {
                    Log.Warning(e, "IPC: could not disconnect the pipe, recreating it");
                    await RecreateServerAsync(token).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // fine, we're shutting down
        }
        catch (Exception e) when (token.IsCancellationRequested && e is IOException or InvalidOperationException)
        {
            // StopAndWait has disposed the pipe under us
        }
        finally
        {
            await _pipeServer.DisposeAsync();
        }
    }

    private async Task RecreateServerAsync(CancellationToken token)
    {
        if (_pipeServer != null)
            await _pipeServer.DisposeAsync().ConfigureAwait(false);

        while (true)
        {
            try
            {
                _pipeServer = CreateServer(_pipeName);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Warning(e, "IPC: could not recreate the pipe server, retrying");
                await Task.Delay(TimeSpan.FromSeconds(1), token).ConfigureAwait(false);
            }
        }
    }
}
