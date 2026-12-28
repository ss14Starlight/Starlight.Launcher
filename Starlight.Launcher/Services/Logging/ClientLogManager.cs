using System.Text;
using System.Text.RegularExpressions;
using Serilog;
using Starlight.Launcher.Models.Logging;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Logging;

namespace Starlight.Launcher.Services.Logging;

public sealed partial class ClientLogManager(SettingsService settings)
{
    private const string FilePrefix = "client";

    private readonly SemaphoreSlim _allocLock = new(1, 1);

    private readonly List<string> _active = [];

    [GeneratedRegex(@"^client-launch-(\d+)\.", RegexOptions.IgnoreCase)]
    private static partial Regex LaunchNumberRegex { get; }

    public string ResolveDirectory()
    {
        var s = settings.GetSettings();
        var custom = s.ClientLogDirectory;

        return string.IsNullOrWhiteSpace(custom)
            ? s.DirClientLogsDefault
            : Path.GetFullPath(Environment.ExpandEnvironmentVariables(custom.Trim()));
    }

    public async Task<ClientLogSession> BeginSessionAsync(
        ClientLogContext context,
        CancellationToken cancel = default)
    {
        var s = settings.GetSettings();
        var dir = ResolveDirectory();
        var combine = s.ClientLogCombineStreams;

        var maxTotalBytes = Math.Max(0, s.ClientLogMaxSizeMb) * 1024L * 1024L;
        var maxOlderBytes = maxTotalBytes / 2;
        var maxFileBytes = maxTotalBytes / (combine ? 4 : 8);

        string stdoutPath;
        ClientLogTarget stdoutTarget;
        ClientLogTarget? stderrTarget = null;
        ClientLogSession session;

        await _allocLock.WaitAsync(cancel);
        try
        {
            _ = Directory.CreateDirectory(dir);

            var baseName = s.ClientLogSplitMode switch
            {
                ClientLogSplitMode.Date => $"{FilePrefix}-{DateTime.Now:yyyy-MM-dd}",
                ClientLogSplitMode.Launch => $"{FilePrefix}-launch-{NextLaunchNumber(dir)}",
                _ => FilePrefix,
            };

            string[] active;
            lock (_active)
                active = [.. _active];

            TryCleanup(dir, s.ClientLogRetainFiles, maxOlderBytes, baseName, active);

            stdoutPath = Path.Combine(dir, combine ? $"{baseName}.log" : $"{baseName}.stdout.log");
            stdoutTarget = ClientLogTarget.OpenAppend(stdoutPath, maxFileBytes);
            if (!combine)
                stderrTarget = ClientLogTarget.OpenAppend(Path.Combine(dir, $"{baseName}.stderr.log"), maxFileBytes);

            session = new ClientLogSession(stdoutTarget, stderrTarget, () => OnSessionDisposed(baseName));
            lock (_active)
                _active.Add(baseName);
        }
        finally
        {
            _ = _allocLock.Release();
        }

        await stdoutTarget.WriteTextAsync(BuildBanner(context, combine ? "stdout+stderr" : "stdout"), cancel);
        if (stderrTarget != null)
            await stderrTarget.WriteTextAsync(BuildBanner(context, "stderr"), cancel);

        Log.Debug("Client logs for pid {Pid}: {Path}", context.ProcessId, stdoutPath);

        return session;
    }

    private static int NextLaunchNumber(string dir)
    {
        var max = 0;

        foreach (var path in Directory.EnumerateFiles(dir, $"{FilePrefix}-launch-*.log"))
        {
            var m = LaunchNumberRegex.Match(Path.GetFileName(path));
            if (m.Success && int.TryParse(m.Groups[1].ValueSpan, out var n) && n > max)
                max = n;
        }

        return max + 1;
    }

    internal static void TryCleanup(string dir, int retain, long maxBytes, string current, IReadOnlyCollection<string> active)
    {
        if (retain <= 0 && maxBytes <= 0)
            return;

        try
        {
            var groups = new DirectoryInfo(dir)
                .GetFiles($"{FilePrefix}*.log")
                .GroupBy(f => ClientLogTarget.GetBaseName(f.Name), StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Max(f => f.LastWriteTimeUtc));

            var count = 0;
            var bytes = 0L;

            foreach (var group in groups)
            {
                var isCurrent = group.Key.Equals(current, StringComparison.OrdinalIgnoreCase);

                count++;
                if (!isCurrent)
                    bytes += group.Sum(f => f.Length);

                var stale = (retain > 0 && count > retain) || (maxBytes > 0 && bytes > maxBytes);
                if (!stale || isCurrent || active.Contains(group.Key, StringComparer.OrdinalIgnoreCase))
                    continue;

                foreach (var file in group)
                {
                    try
                    {
                        file.Delete();
                        Log.Debug("Deleted old client log {Name}", file.Name);
                    }
                    catch (Exception e)
                    {
                        Log.Warning(e, "Failed to delete old client log {Name}", file.Name);
                    }
                }
            }
        }
        catch (Exception e)
        {
            Log.Warning(e, "Client log cleanup failed");
        }
    }

    private void OnSessionDisposed(string baseName)
    {
        lock (_active)
            _ = _active.Remove(baseName);
    }

    private static string BuildBanner(ClientLogContext context, string streamName)
    {
        const int Width = 100;
        var line = new string('=', Width);
        var sb = new StringBuilder();

        _ = sb.Append("\n\n\n")
            .Append(line)
            .Append('\n')
            .Append("=== NEW LAUNCH  ")
            .Append(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"))
            .Append('\n')
            .Append("=== stream: ")
            .Append(streamName)
            .Append('\n');

        if (context.ProcessId is { } pid)
            _ = sb.Append("=== pid: ").Append(pid).Append('\n');

        if (!string.IsNullOrWhiteSpace(context.Target))
            _ = sb.Append("=== target: ").Append(context.Target).Append('\n');

        if (!string.IsNullOrWhiteSpace(context.EngineVersion))
            _ = sb.Append("=== engine: ").Append(context.EngineVersion).Append('\n');

        return sb.Append(line).Append("\n\n").ToString();
    }
}

public readonly record struct ClientLogContext(
    int? ProcessId = null,
    string? Target = null,
    string? EngineVersion = null);
