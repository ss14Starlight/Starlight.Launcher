using Starlight.Launcher.Services.Diagnostics;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.Services.LocalServer.Dotnet;
using Starlight.Launcher.Services.Network;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Helpers;
using Starlight.Launcher.UI.Models.LocalServer;
using static Robust.Launcher.Api.Utility.Helpers;

namespace Starlight.Launcher.Services.LocalServer;

public sealed partial class LocalServerManager(HttpClient http, SettingsService settings, DotnetRuntimeManager dotnet, ProxyService proxy)
{
    private const int MaxConsoleLines = 5000;

    private static readonly TimeSpan _gracefulShutdownTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _outputDrainTimeout = TimeSpan.FromSeconds(5);

    private readonly HttpClient _http = http;
    private readonly SettingsService _settings = settings;
    private readonly DotnetRuntimeManager _dotnet = dotnet;
    private readonly ProxyService _proxy = proxy;

    private readonly Lock _lock = new();
    private readonly RingBuffer<LocalServerLogLine> _consoleBuffer = [with(MaxConsoleLines)];
    private Process? _process;
    private Task _pumpTask = Task.CompletedTask;
    private Task _stopTask = Task.CompletedTask;
    private CancellationTokenSource? _startCts;
    private Task _startTask = Task.CompletedTask;
    private Win32JobObject? _jobObject;

    public LocalServerState CurrentState { get; private set; } = new(LocalServerPhase.Idle);

    /// <summary>
    /// Folder with data, logs and config of the last started server.
    /// </summary>
    public string? LastServerDirectory { get; private set; }

    public event Action<LocalServerLogLine>? OutputReceived;
    public event Action<LocalServerState>? StateChanged;

    public IReadOnlyList<LocalServerLogLine> GetConsoleBuffer()
    {
        lock (_lock)
            return [.. _consoleBuffer];
    }

    public async Task StartAsync(
        string sourceName,
        string manifestUrl,
        IReadOnlyList<ServerCVarValue> cvarOverrides,
        CancellationToken cancel = default)
    {
        using var startCts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        while (true)
        {
            await StopAsync();

            lock (_lock)
            {
                if (_startCts is not null || _process is not null || !_stopTask.IsCompleted)
                    continue;

                _startCts = startCts;
                _startTask = finished.Task;
                _restartPolicy.Reset();
                break;
            }
        }

        try
        {
            await StartCoreAsync(sourceName, manifestUrl, cvarOverrides, startCts.Token);
        }
        catch (OperationCanceledException) when (startCts.IsCancellationRequested)
        {
            cancel.ThrowIfCancellationRequested();
        }
        finally
        {
            lock (_lock)
                _startCts = null;

            finished.SetResult();
        }
    }

    private async Task StartCoreAsync(
        string sourceName,
        string manifestUrl,
        IReadOnlyList<ServerCVarValue> cvarOverrides,
        CancellationToken cancel)
    {
        string? buildHash = null;
        try
        {
            SetState(new LocalServerState(LocalServerPhase.FetchingManifest, sourceName));

            var manifest = await FetchManifestAsync(manifestUrl, cancel);
            if (manifest == null || manifest.Builds.Count == 0)
                throw new UpdateException("Manifest contains no builds.");

            var latest = manifest.Builds.MaxBy(kv => kv.Value.Time);
            buildHash = latest.Key;
            var build = latest.Value;

            var rid = RidUtility.FindBestRid(build.Server.Keys)
                ?? throw new UpdateException("No server build available for your platform.");

            var asset = build.Server[rid];

            if (!LocalServerStorage.IsValidBuildHash(buildHash))
                throw new UpdateException($"Manifest contains an invalid build key: '{buildHash}'.");

            var storage = GetStorage();
            var source = GetSourceSlug(manifestUrl);
            var installDir = storage.GetBuildDirectory(source, buildHash);
            var exePath = GetServerExecutablePath(installDir);
            var markerPath = Path.Combine(installDir, LocalServerStorage.InstallMarkerFileName);

            await Task.Run(() => storage.MoveDataOutOfBuilds(source), cancel);

            if (!File.Exists(exePath) || !File.Exists(markerPath))
            {
                SetState(new LocalServerState(LocalServerPhase.Downloading, sourceName, buildHash, build.Time, 0, asset.Size));
                await DownloadAndExtractAsync(installDir, asset, sourceName, buildHash, build.Time, cancel);
            }

            await Task.Run(() => storage.DeleteOldBuilds(source, buildHash), cancel);

            _ = Directory.CreateDirectory(storage.GetDataDirectory(source));
            LastServerDirectory = storage.GetServerDirectory(source);

            var launch = new ServerLaunch(storage, source, sourceName, buildHash, build.Time, installDir);
            await LaunchAsync(
                launch,
                async () =>
                {
                    await BackUpBeforeUpdateAsync(launch, cancel);
                    PrepareConfig(storage, source, installDir, cvarOverrides);
                },
                cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            SetState(new LocalServerState(LocalServerPhase.Stopped, sourceName, buildHash));
            throw;
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to start local server from {ManifestUrl}", manifestUrl);
            SetState(new LocalServerState(LocalServerPhase.Error, sourceName, buildHash, ErrorMessage: e.Message));
            throw;
        }
    }

    private async Task LaunchAsync(ServerLaunch launch, Func<Task>? prepare, CancellationToken cancel)
    {
        var runtime = await EnsureRuntimeAsync(launch.InstallDir, launch.SourceName, launch.BuildHash, launch.BuildTime, cancel);

        if (prepare is not null)
            await prepare();

        cancel.ThrowIfCancellationRequested();
        SetState(new LocalServerState(LocalServerPhase.Starting, launch.SourceName, launch.BuildHash, launch.BuildTime));

        LaunchProcess(launch, runtime);

        SetState(new LocalServerState(LocalServerPhase.Running, launch.SourceName, launch.BuildHash, launch.BuildTime));
    }

    public void Stop() => _ = StopAsync();

    private Task StopAsync()
    {
        lock (_lock)
        {
            if (!_stopTask.IsCompleted)
                return _stopTask;

            if (_startCts is { } startCts)
            {
                var startTask = _startTask;
                return _stopTask = Task.Run(() => StopStartingAsync(startCts, startTask));
            }

            return _process is null ? Task.CompletedTask : _stopTask = Task.Run(StopProcessAsync);
        }
    }

    private async Task StopStartingAsync(CancellationTokenSource startCts, Task startTask)
    {
        SetState(CurrentState with { Phase = LocalServerPhase.Stopping });

        lock (_lock)
        {
            if (_startCts == startCts)
                _ = startCts.CancelAsync();
        }

        await startTask;

        await StopProcessAsync();

        if (CurrentState.Phase == LocalServerPhase.Stopping)
            SetState(CurrentState with { Phase = LocalServerPhase.Stopped });
    }

    private async Task StopProcessAsync()
    {
        Process? process;
        Task pumpTask;
        lock (_lock)
        {
            process = _process;
            pumpTask = _pumpTask;
            _process = null;
        }

        if (process is null)
            return;

        SetState(CurrentState with { Phase = LocalServerPhase.Stopping });

        try
        {
            if (!process.HasExited && !await TryGracefulShutdownAsync(process))
            {
                AppendLine("[Starlight.Launcher] Server did not shut down in time, killing process.", isError: true);
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }

            await pumpTask.WaitAsync(_outputDrainTimeout);
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to stop local server process");
        }

        SetState(CurrentState with { Phase = LocalServerPhase.Stopped });
    }

    private async Task<bool> TryGracefulShutdownAsync(Process process)
    {
        try
        {
            AppendLine($"> {ShutdownCommand}", isError: false);
            await process.StandardInput.WriteLineAsync(ShutdownCommand);
            await process.StandardInput.FlushAsync();
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to send shutdown command to local server");
            return false;
        }

        try
        {
            await process.WaitForExitAsync().WaitAsync(_gracefulShutdownTimeout);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    public Task StopAndWaitAsync() => StopAsync();

    public bool SendCommand(string text)
    {
        Process? process;
        lock (_lock)
            process = _process;

        if (process?.HasExited != false)
            return false;

        try
        {
            if (text.Trim().Equals(ShutdownCommand, StringComparison.OrdinalIgnoreCase))
            {
                lock (_lock)
                    _shutdownRequested = true;
            }

            process.StandardInput.WriteLine(text);
            process.StandardInput.Flush();
            AppendLine($"> {text}", isError: false);
            return true;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to send command to local server");
            return false;
        }
    }

    public async Task ClearInstalledServersAsync()
    {
        await StopAsync();

        var storage = GetStorage();
        await Task.Run(() =>
        {
            if (!Directory.Exists(storage.BuildsRoot))
                return;

            foreach (var dir in Directory.GetDirectories(storage.BuildsRoot))
                storage.MoveDataOutOfBuilds(Path.GetFileName(dir));
        });
        await DeleteDirectoryWithRetryAsync(storage.BuildsRoot);

        await _dotnet.PruneCacheAsync(GetInstalledRuntimeRequirements());

        LastServerDirectory = null;
        SetState(new LocalServerState(LocalServerPhase.Idle));
    }

    private static async Task DeleteDirectoryWithRetryAsync(string dir)
    {
        const int MaxAttempts = 8;

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                await Task.Run(() =>
                {
                    if (Directory.Exists(dir))
                        Directory.Delete(dir, recursive: true);
                });
                return;
            }
            catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && attempt < MaxAttempts)
            {
                Log.Debug(e, "Local server install directory locked, retrying delete (attempt {Attempt})", attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(300 * attempt));
            }
        }
    }

    private async Task<DotnetInstallation?> EnsureRuntimeAsync(
        string installDir,
        string sourceName,
        string buildHash,
        DateTimeOffset buildTime,
        CancellationToken cancel)
    {
        if (!File.Exists(Path.Combine(installDir, ServerAssemblyFileName)))
            return null;

        var requirements = DotnetRuntimeRequirements.TryLoad(installDir);
        if (requirements is null)
            return null;

        var runtime = await _dotnet.EnsureRuntimeAsync(
            requirements,
            p =>
            {
                if (cancel.IsCancellationRequested)
                    return;

                SetState(new LocalServerState(
                    p.Installing ? LocalServerPhase.InstallingRuntime : LocalServerPhase.DownloadingRuntime,
                    sourceName, buildHash, buildTime,
                    p.Installing ? null : p.Downloaded,
                    p.Installing ? null : p.Total,
                    RuntimeVersion: p.Version));
            },
            cancel);

        AppendLine($"[Starlight.Launcher] Using .NET {runtime.NetCoreVersion} from {runtime.Root}.", isError: false);

        await _dotnet.PruneCacheAsync(GetInstalledRuntimeRequirements());

        return runtime;
    }

    private List<DotnetRuntimeRequirements> GetInstalledRuntimeRequirements()
    {
        // The Development page's dotnet-* tools share this runtime cache, don't prune theirs.
        List<DotnetRuntimeRequirements> inUse = [DotnetTools.RuntimeRequirements];

        var root = GetStorage().BuildsRoot;
        return !Directory.Exists(root)
            ? inUse
            :
            [
                .. Directory.EnumerateDirectories(root)
                    .SelectMany(Directory.EnumerateDirectories)
                    .Where(dir => File.Exists(Path.Combine(dir, LocalServerStorage.InstallMarkerFileName)))
                    .Select(DotnetRuntimeRequirements.TryLoad)
                    .OfType<DotnetRuntimeRequirements>(),
                .. inUse,
            ];
    }

    private void LaunchProcess(ServerLaunch launch, DotnetInstallation? runtime)
    {
        var (storage, source, installDir) = (launch.Storage, launch.Source, launch.InstallDir);
        var startInfo = new ProcessStartInfo
        {
            WorkingDirectory = installDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true
        };

        if (runtime is not null)
        {
            startInfo.FileName = runtime.Muxer;
            startInfo.ArgumentList.Add(Path.Combine(installDir, ServerAssemblyFileName));

            startInfo.Environment["DOTNET_ROOT"] = runtime.Root;
            startInfo.Environment["DOTNET_MULTILEVEL_LOOKUP"] = "0";
            foreach (var key in new[] { "DOTNET_ROOT_X64", "DOTNET_ROOT_X86", "DOTNET_ROOT_ARM64", "DOTNET_ROOT(x86)" })
                _ = startInfo.Environment.Remove(key);
        }
        else
        {
            var exePath = GetServerExecutablePath(installDir);
            if (!File.Exists(exePath))
                throw new UpdateException($"Server executable not found at {exePath}.");

            if (!OperatingSystem.IsWindows())
                ChmodPlusX(exePath);

            startInfo.FileName = exePath;
        }

        startInfo.ArgumentList.Add("--data-dir");
        startInfo.ArgumentList.Add(storage.GetDataDirectory(source));
        startInfo.ArgumentList.Add("--config-file");
        startInfo.ArgumentList.Add(storage.GetConfigPath(source));
        startInfo.ArgumentList.Add("--cvar");
        startInfo.ArgumentList.Add($"log.path={storage.GetLogsDirectory(source)}");

        _proxy.ApplyTo(startInfo);

        var process = Process.Start(startInfo) ?? throw new UpdateException("Failed to start server process.");

        if (OperatingSystem.IsWindows())
            BindToKillOnCloseJob(process);
        else
            StartOrphanWatchdog(process.Id);

        AppendLine("[Starlight.Launcher] Server process started.", isError: false);

        lock (_lock)
        {
            _process = process;
            _shutdownRequested = false;

            var startTask = _startTask;
            var startedAt = Stopwatch.GetTimestamp();
            _pumpTask = Task.Run(() => PumpOutputAsync(process, launch, startTask, startedAt));
        }
    }

    private void BindToKillOnCloseJob(Process process)
    {
        try
        {
            _jobObject ??= Win32JobObject.CreateKillOnCloseJob();
            if (_jobObject?.AssignProcess(process.Handle) != true)
                Log.Warning("Failed to bind local server process to a kill-on-close job object; it may survive an unexpected launcher exit.");
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to bind local server process to a kill-on-close job object");
        }
    }

    private static void StartOrphanWatchdog(int serverPid)
    {
        try
        {
            var launcherPid = Environment.ProcessId;
            var script = $"while kill -0 {launcherPid} 2>/dev/null; do kill -0 {serverPid} 2>/dev/null || exit 0; sleep 2; done; kill -9 {serverPid} 2>/dev/null";

            _ = Process.Start(new ProcessStartInfo
            {
                FileName = "/bin/sh",
                ArgumentList = { "-c", script },
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            });
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to start orphan-protection watchdog for local server process; it may survive an unexpected launcher exit.");
        }
    }

    private async Task PumpOutputAsync(Process process, ServerLaunch launch, Task startTask, long startedAt)
    {
        try
        {
            await Task.WhenAll(
                PumpStreamAsync(process.StandardOutput, isError: false),
                PumpStreamAsync(process.StandardError, isError: true));
        }
        catch (Exception e)
        {
            Log.Warning(e, "Error piping local server output");
        }

        int? exitCode = null;
        try
        {
            await process.WaitForExitAsync();
            exitCode = process.ExitCode;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to await local server exit");
        }

        var uptime = Stopwatch.GetElapsedTime(startedAt);
        AppendLine($"[Starlight.Launcher] Server process exited (code {exitCode?.ToString() ?? "unknown"}).", isError: false);

        await startTask;

        var restartAllowed = exitCode is not (null or 0) && _settings.GetSettings().LocalServerAutoRestart;
        Func<Task>? restart;
        lock (_lock)
        {
            if (_process != process)
                return;

            restart = restartAllowed ? TryPrepareRestart(launch, uptime) : null;
        }

        if (restart is not null)
        {
            _ = restart();
            return;
        }

        SetState(exitCode is null or 0
            ? CurrentState with { Phase = LocalServerPhase.Stopped }
            : CurrentState with { Phase = LocalServerPhase.Error, ErrorMessage = $"Server exited with code {exitCode}." });

        lock (_lock)
        {
            if (_process == process)
                _process = null;
        }
    }

    private async Task PumpStreamAsync(StreamReader reader, bool isError)
    {
        string? line;
        while ((line = await reader.ReadLineAsync()) != null)
            AppendLine(line, isError);
    }

    private static void PrepareConfig(
        LocalServerStorage storage,
        string source,
        string installDir,
        IReadOnlyList<ServerCVarValue> overrides)
    {
        var configPath = storage.GetConfigPath(source);

        try
        {
            storage.UpdateConfig(source, installDir);

            if (overrides.Count == 0)
                return;

            var doc = File.Exists(configPath) ? TomlDocument.Parse(File.ReadAllText(configPath)) : new TomlDocument();

            foreach (var cvar in overrides)
            {
                if (string.IsNullOrWhiteSpace(cvar.Group) || string.IsNullOrWhiteSpace(cvar.Name))
                    continue;

                doc.Set(cvar.Group, cvar.Name, cvar.Type, cvar.Value);
            }

            File.WriteAllText(configPath, doc.Serialize());
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to prepare local server config {ConfigPath}", configPath);
        }
    }

    private async Task DownloadAndExtractAsync(
        string installDir,
        LocalServerAssetInfo asset,
        string sourceName,
        string buildHash,
        DateTimeOffset buildTime,
        CancellationToken cancel)
    {
        await DeleteDirectoryWithRetryAsync(installDir);

        EnsureDirectoryExists(Path.GetDirectoryName(installDir)!);

        await using var tempFile = TempFile.CreateTempFile();

        await _http.DownloadToStream(
            asset.Url,
            tempFile,
            (downloaded, total) =>
            {
                if (!cancel.IsCancellationRequested)
                    SetState(new LocalServerState(LocalServerPhase.Downloading, sourceName, buildHash, buildTime, downloaded, total));
            },
            cancel);

        _ = tempFile.Seek(0, SeekOrigin.Begin);
        var actualSha = await ComputeSha256HexAsync(tempFile, cancel);

        if (!string.Equals(actualSha, asset.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new UpdateException($"Downloaded server build hash mismatch: expected {asset.Sha256}, got {actualSha}.");

        cancel.ThrowIfCancellationRequested();
        SetState(new LocalServerState(LocalServerPhase.Extracting, sourceName, buildHash, buildTime));

        _ = tempFile.Seek(0, SeekOrigin.Begin);
        await ExtractZipToDirectoryAsync(installDir, tempFile, cancel);

        // Written last: marks the install as complete and safe to launch.
        await File.WriteAllTextAsync(Path.Combine(installDir, LocalServerStorage.InstallMarkerFileName), asset.Sha256, cancel);
    }

    private static async Task<string> ComputeSha256HexAsync(Stream stream, CancellationToken cancel)
    {
        using var sha = SHA256.Create();
        var hash = await sha.ComputeHashAsync(stream, cancel);
        return Convert.ToHexString(hash);
    }

    private const string ServerAssemblyFileName = "Robust.Server.dll";

    private static string GetServerExecutablePath(string installDir)
        => Path.Combine(installDir, OperatingSystem.IsWindows() ? "Robust.Server.exe" : "Robust.Server");

    private LocalServerStorage GetStorage() => new(_settings.GetSettings().DirLauncherData);

    private static string GetSourceSlug(string manifestUrl)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(manifestUrl));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }

    private void SetState(LocalServerState state)
    {
        CurrentState = state;
        StateChanged?.Invoke(state);
    }

    private void AppendLine(string text, bool isError)
    {
        var line = new LocalServerLogLine(DateTimeOffset.Now, text, isError);

        lock (_lock)
        {
            _consoleBuffer.Add(line);
        }

        OutputReceived?.Invoke(line);
    }
}
