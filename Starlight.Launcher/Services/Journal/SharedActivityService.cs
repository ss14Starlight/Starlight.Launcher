using Serilog;
using Starlight.Launcher.Services.Auth;
using Starlight.Launcher.Services.DeepLink;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Journal;

namespace Starlight.Launcher.Services.Journal;

public sealed class SharedActivityService
{
    private static readonly TimeSpan _startDelay = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _checkInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _refreshInterval = TimeSpan.FromHours(12);
    private static readonly TimeSpan _retryInterval = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http;
    private readonly Func<Uri> _getApiUrl;
    private readonly Func<bool> _isEnabled;
    private readonly JsonFileStore<SharedDocument> _store;
    private readonly CancellationTokenSource _cts = new();
    private volatile Dictionary<string, ServerActivity> _servers;

    public event Action? Changed;

    public SharedActivityService(HttpClient http, StarlightAuthApi starlight, SettingsService settings)
        : this(http, JournalService.GetDirectory(settings), () => starlight.ApiUrl, () => settings.GetSettings().TrackServerActivity)
    {
    }

    internal SharedActivityService(HttpClient http, string dir, Func<Uri> getApiUrl, Func<bool> isEnabled)
    {
        _http = http;
        _getApiUrl = getApiUrl;
        _isEnabled = isEnabled;
        _store = new JsonFileStore<SharedDocument>(Path.Combine(dir, "server-activity-shared.json"));
        _servers = _store.Read(doc => BuildIndex(doc.Servers));
    }

    public void Start() => _ = Task.Run(() => RunAsync(_cts.Token));

    public void Stop() => _cts.Cancel();

    public Task FlushAsync() => _store.FlushAsync();

    public ServerActivity? Choose(string address, ServerActivity? local)
    {
        if (LauncherCommands.GetServerKey(address) is not { } key || !_servers.TryGetValue(key, out var shared))
            return local;

        return local is null || shared.KnownHours >= local.KnownHours
            ? ToLocalTime(shared, TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow))
            : local;
    }

    internal async Task<bool> RefreshAsync(CancellationToken cancel)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(_requestTimeout);

            var servers = await _http.GetFromJsonAsync<List<RemoteActivity?>>(new Uri(_getApiUrl(), "api/servers/activity"), timeout.Token);
            if (servers is null)
                return false;

            _servers = BuildIndex(servers);
            _store.Update(doc =>
            {
                doc.FetchedUtc = DateTime.UtcNow;
                doc.Servers = servers;
            });
        }
        catch (Exception e) when (!cancel.IsCancellationRequested)
        {
            Log.Warning(e, "Can't download server activity, using the last known one");
            return false;
        }

        Changed?.Invoke();
        return true;
    }

    private async Task RunAsync(CancellationToken cancel)
    {
        try
        {
            await Task.Delay(_startDelay, cancel);

            var retryAt = DateTime.MinValue;
            using var timer = new PeriodicTimer(_checkInterval);
            do
            {
                var now = DateTime.UtcNow;
                var age = now - _store.Read(doc => doc.FetchedUtc);
                if (_isEnabled() && now >= retryAt && (age >= _refreshInterval || age < TimeSpan.Zero) && !await RefreshAsync(cancel))
                    retryAt = now + _retryInterval;
            } while (await timer.WaitForNextTickAsync(cancel));
        }
        catch (OperationCanceledException) { }
    }

    private static Dictionary<string, ServerActivity> BuildIndex(IEnumerable<RemoteActivity?>? servers)
    {
        var index = new Dictionary<string, ServerActivity>();
        foreach (var server in (servers ?? []).OfType<RemoteActivity>())
        {
            if (server.Players?.Length != ServerActivity.Buckets
                || server.Samples?.Length != ServerActivity.Buckets
                || LauncherCommands.GetServerKey(server.Address) is not { } key)
            {
                continue;
            }

            if (!index.TryGetValue(key, out var activity))
                index[key] = activity = new ServerActivity { Address = server.Address!, Shared = true };

            for (var i = 0; i < ServerActivity.Buckets; i++)
            {
                activity.PlayerSums[i] += server.Players[i] * server.Samples[i];
                activity.Samples[i] += server.Samples[i];
            }
        }

        return index;
    }

    internal static ServerActivity ToLocalTime(ServerActivity utc, TimeSpan offset)
    {
        var shift = (int)Math.Round(offset.TotalHours, MidpointRounding.AwayFromZero);
        var local = new ServerActivity { Address = utc.Address, Shared = utc.Shared };
        for (var i = 0; i < ServerActivity.Buckets; i++)
        {
            var bucket = (i + shift + ServerActivity.Buckets) % ServerActivity.Buckets;
            local.PlayerSums[bucket] = utc.PlayerSums[i];
            local.Samples[bucket] = utc.Samples[i];
        }

        return local;
    }

    internal sealed record RemoteActivity(string? Address, double[]? Players, int[]? Samples);

    private sealed class SharedDocument
    {
        public DateTime FetchedUtc { get; set; }

        public List<RemoteActivity?>? Servers { get; set; } = [];
    }
}
