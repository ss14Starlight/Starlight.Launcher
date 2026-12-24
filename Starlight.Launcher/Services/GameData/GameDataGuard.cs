using System.Collections.Concurrent;
using System.Threading.Channels;
using Serilog;
using Starlight.Launcher.Services.Journal;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.GameData;

namespace Starlight.Launcher.Services.GameData;

public sealed class GameDataGuard
{
    private static readonly TimeSpan _baselineTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _finalScanTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _rescanInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _lockedRetryDelay = TimeSpan.FromMilliseconds(200);

    private const int MaxLockedRetries = 10;

    private const int WatchedRescanTicks = 5;

    private readonly Action<string?> _notify;
    private readonly JsonFileStore<TrustDocument> _trust;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Stamp> _known = [];
    private readonly ConcurrentDictionary<string, Stamp> _clean = new();
    private readonly List<SuspiciousFile> _findings = [];
    private readonly List<Session> _sessions = [];

    public event Action? FindingsChanged;

    public GameDataGuard(SettingsService settings, ILocalizationManager loc)
        : this(
            ExecutableScanner.GetGameDataDirectory(),
            Path.Combine(settings.GetSettings().DirLauncherData, "trusted-game-files.json"),
            server =>
            {
                if (!settings.GetSettings().DesktopNotifications)
                    return;

                DesktopNotifier.Show(
                    loc.GetString("notify-game-data-title"),
                    server is null
                        ? loc.GetString("notify-game-data-body")
                        : loc.GetString("notify-game-data-body-server", ("server", server)));
            })
    {
    }

    internal GameDataGuard(string root, string trustPath, Action<string?> notify)
    {
        Root = root;
        _notify = notify;
        _trust = new JsonFileStore<TrustDocument>(trustPath);
    }

    public string Root { get; }

    public void Start() => _ = Task.Run(() => ScanAll(origin: null));

    public Task FlushAsync() => _trust.FlushAsync();

    public IReadOnlyList<SuspiciousFile> GetFindings()
    {
        lock (_lock)
            return [.. _findings];
    }

    /// <summary>
    ///     Hides the warning until the files change or the launcher is restarted.
    /// </summary>
    public void Dismiss(IReadOnlyCollection<SuspiciousFile> files)
    {
        lock (_lock)
            _ = _findings.RemoveAll(f => files.Any(x => x.Path == f.Path));
    }

    /// <summary>
    ///     Never warns about these files again, unless they are modified.
    /// </summary>
    public void Trust(IReadOnlyCollection<SuspiciousFile> files)
    {
        _trust.Update(doc =>
        {
            foreach (var file in files.Where(f => f.Size is not null))
            {
                _ = doc.Files.RemoveAll(t => t.Path == file.Path);
                doc.Files.Add(new TrustedFile(file.Path, Stamp.Of(file)));
            }
        });

        Dismiss(files);
    }

    /// <summary>
    ///     Watches the folder until disposed. Has to be called before the client starts:
    ///     files that already exist are not blamed on <paramref name="server"/>.
    /// </summary>
    public async Task<IAsyncDisposable> BeginSessionAsync(string? server)
    {
        var baseline = await ScanWithTimeoutAsync(CurrentOrigin(), _baselineTimeout);
        var session = new Session(this, baseline ? server : null);

        lock (_lock)
            _sessions.Add(session);

        session.Start();
        return session;
    }

    private string? CurrentOrigin()
    {
        lock (_lock)
        {
            return _sessions.Count == 0 || _sessions.Any(s => s.Server is null)
                ? null
                : string.Join(", ", _sessions.Select(s => s.Server).Distinct());
        }
    }

    private async Task<bool> ScanWithTimeoutAsync(string? origin, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        var token = cts.Token;
        try
        {
            return await Task.Run(() => ScanAll(origin, token), CancellationToken.None).WaitAsync(timeout + TimeSpan.FromSeconds(1));
        }
        catch (TimeoutException)
        {
            Log.Warning("Scan of the game data folder is stuck, not waiting for it");
            return false;
        }
    }

    private bool ScanAll(string? origin, CancellationToken cancel = default)
    {
        try
        {
            foreach (var file in ExecutableScanner.Scan(Root, _clean, cancel))
                Report(file with { Server = origin });

            return true;
        }
        catch (OperationCanceledException)
        {
            Log.Warning("Scan of the game data folder was stopped before it finished");
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to scan the game data folder");
        }

        return false;
    }

    private void Report(SuspiciousFile file)
    {
        var stamp = Stamp.Of(file);
        if (_trust.Read(doc => doc.Files.Any(t => t.Path == file.Path && t.Stamp == stamp)))
            return;

        bool added;
        bool first;
        lock (_lock)
        {
            if (_known.TryGetValue(file.Path, out var previous) && previous == stamp)
                return;

            _known[file.Path] = stamp;
            first = _findings.Count == 0;

            var index = _findings.FindIndex(f => f.Path == file.Path);
            added = index < 0;
            if (added)
            {
                _findings.Add(file);
            }
            else if (file.Size is not null)
            {
                _findings[index] = file with { Server = _findings[index].Server ?? file.Server };
            }
        }

        if (added)
        {
            Log.Warning("Executable in the game data folder: {Path} ({Reason}: {Detail}, {Size} bytes), appeared on {Server}",
                file.Path, file.Reason, file.Detail, file.Size, file.Server ?? "unknown server");
        }

        FindingsChanged?.Invoke();
        if (added && first)
            _notify(file.Server);
    }

    private sealed class Session(GameDataGuard owner, string? server) : IAsyncDisposable
    {
        private readonly Channel<string> _paths = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
        private readonly CancellationTokenSource _cts = new();
        private FileSystemWatcher? _watcher;
        private Task _work = Task.CompletedTask;
        private int _disposed;
        private volatile bool _watching;

        public string? Server { get; } = server;

        public void Start()
        {
            _work = Task.WhenAll(Task.Run(PumpAsync), Task.Run(RescanAsync));

            try
            {
                _ = Directory.CreateDirectory(owner.Root);

                _watcher = new FileSystemWatcher(owner.Root)
                {
                    IncludeSubdirectories = true,
                    InternalBufferSize = 64 * 1024,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                };
                _watcher.Created += (_, e) => _paths.Writer.TryWrite(e.FullPath);
                _watcher.Changed += (_, e) => _paths.Writer.TryWrite(e.FullPath);
                _watcher.Renamed += (_, e) => _paths.Writer.TryWrite(e.FullPath);
                _watcher.Error += (_, e) =>
                {
                    if (e.GetException() is not InternalBufferOverflowException)
                        _watching = false;

                    Log.Warning(e.GetException(), "Lost track of changes in the game data folder, rescanning");
                    _ = _paths.Writer.TryWrite(owner.Root);
                };
                _watching = true;
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception e)
            {
                _watching = false;
                Log.Warning(e, "Can't watch the game data folder, only periodic scans will run");
            }
        }

        private async Task PumpAsync()
        {
            var retries = new Dictionary<string, int>();
            while (await _paths.Reader.WaitToReadAsync())
            {
                var batch = new HashSet<string>();
                while (_paths.Reader.TryRead(out var path))
                    _ = batch.Add(path);

                foreach (var path in batch)
                {
                    try
                    {
                        Inspect(path, retries);
                    }
                    catch (Exception e)
                    {
                        Log.Warning(e, "Failed to check {Path} in the game data folder", path);
                    }
                }
            }
        }

        private void Inspect(string path, Dictionary<string, int> retries)
        {
            if (path == owner.Root)
            {
                _ = owner.ScanAll(owner.CurrentOrigin(), _cts.Token);
                return;
            }

            if (ExecutableScanner.TryInspect(owner.Root, path, out var found))
            {
                _ = retries.Remove(path);
                if (found is not null)
                    owner.Report(found with { Server = owner.CurrentOrigin() });

                return;
            }

            var attempt = retries.GetValueOrDefault(path);
            if (attempt >= MaxLockedRetries)
            {
                _ = retries.Remove(path);
                return;
            }

            retries[path] = attempt + 1;
            _ = RequeueAsync(path);
        }

        private async Task RequeueAsync(string path)
        {
            await Task.Delay(_lockedRetryDelay);
            _ = _paths.Writer.TryWrite(path);
        }

        private async Task RescanAsync()
        {
            using var timer = new PeriodicTimer(_rescanInterval);
            var ticks = 0;
            try
            {
                while (await timer.WaitForNextTickAsync(_cts.Token))
                {
                    if (++ticks < WatchedRescanTicks && _watching)
                        continue;

                    ticks = 0;
                    _ = owner.ScanAll(owner.CurrentOrigin(), _cts.Token);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            try
            {
                _watcher?.Dispose();
                _ = _paths.Writer.TryComplete();
                await _cts.CancelAsync();
                await _work.WaitAsync(_finalScanTimeout);
                _ = await owner.ScanWithTimeoutAsync(owner.CurrentOrigin(), _finalScanTimeout);
            }
            catch (Exception e)
            {
                Log.Warning(e, "Failed to finish watching the game data folder");
            }
            finally
            {
                lock (owner._lock)
                    _ = owner._sessions.Remove(this);

                _cts.Dispose();
            }
        }
    }

    internal readonly record struct Stamp(long? Size, DateTime? ModifiedUtc)
    {
        public static Stamp Of(SuspiciousFile file) => new(file.Size, file.ModifiedUtc);
    }

    internal sealed record TrustedFile(string Path, Stamp Stamp);

    internal sealed class TrustDocument
    {
        public List<TrustedFile> Files { get; set; } = [];
    }
}
