using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Serilog;
using Starlight.Launcher.Services.LocalServer.Dotnet;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Settings;
using Starlight.Launcher.UI.Models.Diagnostics;

namespace Starlight.Launcher.Services.Diagnostics;

/// <summary>
/// Downloads the official .NET diagnostics tools on first use and runs them against the running client:
/// dotnet-trace, dotnet-counters, dotnet-gcdump, dotnet-stack and dotnet-monitor.
/// </summary>
/// <remarks>
/// The tools are framework-dependent, so they run on a .NET runtime from <see cref="DotnetRuntimeManager"/>
/// (the system one if it's new enough, otherwise a launcher-managed download shared with local servers).
/// </remarks>
public sealed partial class DotnetTools
{
    private readonly HttpClient _http;
    private readonly Func<AppSettings> _getSettings;
    private readonly DotnetRuntimeManager _dotnet;
    private readonly Func<int?> _findClient;

    public DotnetTools(HttpClient http, SettingsService settings, DotnetRuntimeManager dotnet, ClientDiagnostics client)
        : this(http, settings.GetSettings, dotnet, client.FindClient)
    {
    }

    internal DotnetTools(HttpClient http, Func<AppSettings> getSettings, DotnetRuntimeManager dotnet, Func<int?> findClient)
    {
        _http = http;
        _getSettings = getSettings;
        _dotnet = dotnet;
        _findClient = findClient;
    }

    private static readonly ToolPackage _trace = new("dotnet-trace", "11.0.756701",
        "DF1CE642B1E7D6AFC3D34FA80AAAA2A34C6832A84E6E44E2197FE4AD439E7114AC38B1AA6DA6757DB4BAFFF7AF3261C84EB7B57A7723FB5376D9BF5924B84BB1");

    private static readonly ToolPackage _counters = new("dotnet-counters", "11.0.756701",
        "60A6F9710EA1F80ED211387EF3187A36F02F3A16A0FFD7A661C1B946235410D3BE3D2896AB517D6A09C1272E5E41F2BB1E7ED1D65FB76CE33A9B1976EBA9831F");

    private static readonly ToolPackage _gcDump = new("dotnet-gcdump", "11.0.756701",
        "D6C6300612B3E38CA1240D3F471E18F3C8045627AEBDFBCAB59FF58EAAB305937A34F412C530713305804A4D98728CB3604E8A26DA1512BE68B3F151AB851C1A");

    private static readonly ToolPackage _stack = new("dotnet-stack", "11.0.756701",
        "7043733CEB41B62AD5F7CEC07D8279F5AA42B12BD6AAA3DA3F8D1D773901D046F38D6EE0717A7AC823353DFA544CF976E797011A975F76F6D27A0E38F1D67752");

    private static readonly ToolPackage _monitor = new("dotnet-monitor", "10.0.5",
        "C63F30E1C83C248A15F19B915CD7FFA421364084DA283CAEA096D84F9DD143A996B8FB04F8474858386D5B201BD5094F34E5AA7B1EFF2B650CCCCEE439E5DA92");

    public const string MonitorUrlBase = "http://127.0.0.1:52323";

    private const int MaxOutputLines = 2000;
    private const int MaxRunsKept = 20;

    /// <summary>
    /// dotnet-monitor 10 needs ASP.NET Core 10. The other tools roll forward onto it too, so one runtime serves all.
    /// </summary>
    public static readonly DotnetRuntimeRequirements RuntimeRequirements = new(
    [
        new FrameworkRequirement(DotnetRuntimeRequirements.NetCoreApp, new RuntimeVersion(10, 0, 0), RollForwardPolicy.Major),
        new FrameworkRequirement(DotnetRuntimeRequirements.AspNetCoreApp, new RuntimeVersion(10, 0, 0), RollForwardPolicy.Major),
    ]);

    private readonly ConcurrentDictionary<Guid, ToolRun> _runs = new();
    private readonly SemaphoreSlim _installLock = new(1, 1);

    [GeneratedRegex(@"\x1B\[[0-9;?]*[ -/]*[@-~]")]
    private static partial Regex AnsiEscape { get; }

    [GeneratedRegex(@"Authorization: Bearer (?<key>\S+)")]
    private static partial Regex MonitorAuthHeader { get; }

    /// <summary>
    /// Raised whenever a run changes or prints something.
    /// </summary>
    public event Action? RunsChanged;

    public static bool IsSupported(DiagnosticTool tool)
        => tool == DiagnosticTool.Monitor
            || ((OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
                && RuntimeInformation.OSArchitecture is Architecture.X64 or Architecture.Arm64);

    private string _toolsDir => Path.Combine(_getSettings().DirTools, "dotnet-diagnostics");

    public IReadOnlyList<ToolRunInfo> GetRuns()
        => [.. _runs.Values.OrderByDescending(r => r.StartedAt).Select(r => r.ToInfo())];

    public ToolStartResult Start(ToolRequest request)
    {
        if (!IsSupported(request.Tool))
            return new ToolStartResult(ToolStartStatus.Unsupported);

        int? pid = null;
        if (request.Tool != DiagnosticTool.Monitor)
        {
            pid = _findClient();
            if (pid == null)
                return new ToolStartResult(ToolStartStatus.NoClient);
        }
        else if (_runs.Values.Any(r => r.Tool == DiagnosticTool.Monitor && r.IsActive))
        {
            return new ToolStartResult(ToolStartStatus.AlreadyRunning);
        }

        PruneRuns();

        var run = new ToolRun(request.Tool, pid);
        _runs[run.Id] = run;
        Changed();

        _ = Task.Run(() => RunAsync(run, request));
        return new ToolStartResult(ToolStartStatus.Started, run.Id);
    }

    public void Stop(Guid id)
    {
        if (!_runs.TryGetValue(id, out var run))
            return;

        run.Stop();
        Changed();
    }

    public void Remove(Guid id)
    {
        if (_runs.TryGetValue(id, out var run) && !run.IsActive)
            _ = _runs.TryRemove(id, out _);

        Changed();
    }

    private async Task RunAsync(ToolRun run, ToolRequest request)
    {
        try
        {
            var runtime = await _dotnet.EnsureRuntimeAsync(RuntimeRequirements, p =>
            {
                if (p.Installing)
                    run.AddOutput($"Installing .NET {p.Version}...");
            }, run.Cancel);

            var startInfo = await BuildStartInfoAsync(run, request, runtime);

            startInfo.UseShellExecute = false;
            startInfo.RedirectStandardOutput = true;
            startInfo.RedirectStandardError = true;
            startInfo.CreateNoWindow = true;
            startInfo.Environment["DOTNET_ROOT"] = runtime.Root;
            startInfo.Environment["DOTNET_ROLL_FORWARD"] = "Major";
            startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";

            run.AddOutput($"> {Path.GetFileName(startInfo.FileName)} {string.Join(' ', startInfo.ArgumentList)}");
            Log.Information("Starting {Tool}: {File} {Args}", run.Tool, startInfo.FileName, string.Join(' ', startInfo.ArgumentList));

            using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Process.Start returned null");
            run.Attach(process);
            run.SetStatus(ToolRunStatus.Running);
            Changed();

            await Task.WhenAll(
                Pump(process.StandardOutput, run),
                Pump(process.StandardError, run),
                process.WaitForExitAsync());

            if (run.Tool == DiagnosticTool.Stack && run.OutputPath is { } stackFile)
            {
                // Everything after the echoed command line is the tool's own output.
                var lines = run.CopyOutput();
                await File.WriteAllLinesAsync(stackFile, lines.Skip(lines.FindIndex(l => l.StartsWith("> ", StringComparison.Ordinal)) + 1));
            }

            if (run.StopRequested)
                run.SetStatus(ToolRunStatus.Stopped);
            else
                run.SetStatus(process.ExitCode == 0 ? ToolRunStatus.Completed : ToolRunStatus.Failed);

            run.AddOutput($"Exited with code {process.ExitCode}.");
            Log.Information("{Tool} exited with {Code}", run.Tool, process.ExitCode);
        }
        catch (OperationCanceledException)
        {
            run.SetStatus(ToolRunStatus.Stopped);
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to run {Tool}", run.Tool);
            run.AddOutput(e.Message);
            run.SetStatus(ToolRunStatus.Failed);
        }
        finally
        {
            Changed();
        }
    }

    private async Task<ProcessStartInfo> BuildStartInfoAsync(ToolRun run, ToolRequest request, DotnetInstallation runtime)
    {
        var captures = _getSettings().DirDiagnosticCaptures;
        _ = Directory.CreateDirectory(captures);

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var pid = run.Pid.GetValueOrDefault().ToString(CultureInfo.InvariantCulture);
        var duration = TimeSpan.FromSeconds(Math.Clamp(request.DurationSeconds, 1, 3600)).ToString(@"dd\:hh\:mm\:ss", CultureInfo.InvariantCulture);

        switch (request.Tool)
        {
            case DiagnosticTool.Trace:
                {
                    var output = Path.Combine(captures, $"trace-{pid}-{stamp}.nettrace");
                    run.OutputPath = output;
                    var info = new ProcessStartInfo(runtime.Muxer)
                    {
                        ArgumentList =
                        {
                            await EnsureToolAsync(_trace, run), "collect", "-p", pid, "-o", output, "--duration", duration,
                            "--profile", string.IsNullOrWhiteSpace(request.Profile) ? "dotnet-sampled-thread-time,dotnet-common" : request.Profile,
                        },
                    };
                    if (request.Format is "Speedscope" or "Chromium")
                    {
                        info.ArgumentList.Add("--format");
                        info.ArgumentList.Add(request.Format);
                    }

                    return info;
                }

            case DiagnosticTool.Counters:
                {
                    var output = Path.Combine(captures, $"counters-{pid}-{stamp}.csv");
                    run.OutputPath = output;
                    return new ProcessStartInfo(runtime.Muxer)
                    {
                        ArgumentList = { await EnsureToolAsync(_counters, run), "collect", "-p", pid, "-o", output, "--format", "csv", "--refresh-interval", "1", "--duration", duration },
                    };
                }

            case DiagnosticTool.GcDump:
                {
                    var output = Path.Combine(captures, $"gcdump-{pid}-{stamp}.gcdump");
                    run.OutputPath = output;
                    // Walking a big game heap takes a while, the default 30 s gives up too early.
                    return new ProcessStartInfo(runtime.Muxer)
                    {
                        ArgumentList = { await EnsureToolAsync(_gcDump, run), "collect", "-p", pid, "-o", output, "-t", "300" },
                    };
                }

            case DiagnosticTool.Stack:
                run.OutputPath = Path.Combine(captures, $"stacks-{pid}-{stamp}.txt");
                return new ProcessStartInfo(runtime.Muxer)
                {
                    ArgumentList = { await EnsureToolAsync(_stack, run), "report", "-p", pid },
                };

            case DiagnosticTool.Monitor:
                var dll = await EnsureToolAsync(_monitor, run);
                run.Url = MonitorUrlBase;
                return new ProcessStartInfo(runtime.Muxer)
                {
                    ArgumentList = { dll, "collect", "--temp-apikey", "--urls", MonitorUrlBase, "--metrics", "false" },
                };
            default:
                throw new ArgumentOutOfRangeException(nameof(request));
        }
    }

    private async Task<string> EnsureToolAsync(ToolPackage package, ToolRun run)
    {
        var dir = Path.Combine(_toolsDir, $"{package.Name}-{package.Version}");
        var dll = Path.Combine(dir, package.Dll);

        await _installLock.WaitAsync(run.Cancel);
        try
        {
            if (File.Exists(dll))
                return dll;

            run.AddOutput($"Downloading {package.Name} {package.Version}...");
            _ = Directory.CreateDirectory(_toolsDir);

            var tmp = Path.Combine(_toolsDir, $".{package.Name}-{Guid.NewGuid():N}.nupkg");
            try
            {
                using (var response = await _http.GetAsync(package.Url, HttpCompletionOption.ResponseHeadersRead, run.Cancel))
                {
                    _ = response.EnsureSuccessStatusCode();
                    await using var file = File.Create(tmp);
                    await response.Content.CopyToAsync(file, run.Cancel);
                }

                string hash;
                await using (var file = File.OpenRead(tmp))
                    hash = Convert.ToHexString(await SHA512.HashDataAsync(file, run.Cancel));

                if (!hash.Equals(package.Sha512, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"{package.Name} download hash mismatch: got {hash}");

                // The tool lives under tools/<tfm>/any/ in the package.
                await using var zip = ZipFile.OpenRead(tmp);
                var prefix = zip.Entries
                    .Select(e => e.FullName)
                    .First(n => n.StartsWith("tools/", StringComparison.Ordinal) && n.EndsWith($"/any/{package.Dll}", StringComparison.Ordinal))[..^package.Dll.Length];

                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);

                foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith(prefix, StringComparison.Ordinal) && e.Name.Length > 0))
                {
                    var target = Path.GetFullPath(Path.Combine(dir, entry.FullName[prefix.Length..]));
                    if (!target.StartsWith(Path.GetFullPath(dir) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                        throw new InvalidDataException($"Unexpected path in {package.Name} package: {entry.FullName}");

                    _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    entry.ExtractToFile(target, overwrite: true);
                }
            }
            finally
            {
                try
                {
                    File.Delete(tmp);
                }
                catch (IOException)
                {
                    // Leftover temp file, harmless.
                }
            }

            Log.Information("Installed {Tool} {Version} to {Dir}", package.Name, package.Version, dir);
            return dll;
        }
        finally
        {
            _ = _installLock.Release();
        }
    }

    private async Task Pump(StreamReader reader, ToolRun run)
    {
        while (await reader.ReadLineAsync() is { } line)
        {
            var text = AnsiEscape.Replace(line, "");
            if (run.Tool == DiagnosticTool.Monitor && TakeAuthHeader(ref text) is { } header)
                run.AuthHeader = header;

            run.AddOutput(text);
            Changed();
        }
    }

    internal static string? TakeAuthHeader(ref string line)
    {
        var match = MonitorAuthHeader.Match(line);
        if (!match.Success)
            return null;

        var key = match.Groups["key"];
        line = $"{line[..key.Index]}***{line[(key.Index + key.Length)..]}";
        return match.Value;
    }

    private void PruneRuns()
    {
        foreach (var old in _runs.Values.Where(r => !r.IsActive).OrderByDescending(r => r.StartedAt).Skip(MaxRunsKept - 1))
            _ = _runs.TryRemove(old.Id, out _);
    }

    private void Changed() => RunsChanged?.Invoke();

    /// <summary>
    /// Stops whatever still runs, called when the launcher exits.
    /// </summary>
    public void StopAll()
    {
        foreach (var run in _runs.Values)
            run.Stop();
    }

    private sealed record ToolPackage(string Name, string Version, string Sha512)
    {
        public string Dll => $"{Name}.dll";
        public string Url => $"https://api.nuget.org/v3-flatcontainer/{Name}/{Version}/{Name}.{Version}.nupkg";
    }

    private sealed class ToolRun(DiagnosticTool tool, int? pid)
    {
        private readonly Lock _lock = new();
        private readonly Queue<string> _output = new();
        private readonly CancellationTokenSource _cts = new();
        private Process? _process;

        public Guid Id { get; } = Guid.NewGuid();
        public DiagnosticTool Tool { get; } = tool;
        public int? Pid { get; } = pid;
        public DateTimeOffset StartedAt { get; } = DateTimeOffset.Now;
        public ToolRunStatus Status { get; private set; } = ToolRunStatus.Installing;
        public string? OutputPath { get; set; }
        public string? Url { get; set; }
        public string? AuthHeader { get; set; }
        public bool StopRequested { get; private set; }
        public CancellationToken Cancel => _cts.Token;

        public bool IsActive => Status is ToolRunStatus.Installing or ToolRunStatus.Running;

        public void SetStatus(ToolRunStatus status) => Status = status;

        public void Attach(Process process)
        {
            lock (_lock)
                _process = process;
        }

        public void AddOutput(string line)
        {
            lock (_lock)
            {
                _output.Enqueue(line);
                while (_output.Count > MaxOutputLines)
                    _ = _output.Dequeue();
            }
        }

        public List<string> CopyOutput()
        {
            lock (_lock)
                return [.. _output];
        }

        public void Stop()
        {
            if (!IsActive)
                return;

            StopRequested = true;
            _cts.Cancel();

            lock (_lock)
            {
                try
                {
                    if (_process is { HasExited: false })
                        _process.Kill(entireProcessTree: true);
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    Log.Debug(e, "Failed to kill {Tool}", Tool);
                }
            }
        }

        public ToolRunInfo ToInfo()
            => new(Id, Tool, Pid, Status, StartedAt, OutputPath, Url, AuthHeader, CopyOutput());
    }
}
