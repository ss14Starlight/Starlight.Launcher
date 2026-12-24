using Robust.Launcher.Api.Models.ServerStatus;
using Serilog;
using Starlight.Launcher.Services.DeepLink;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Journal;

namespace Starlight.Launcher.Services.Journal;

public sealed class ServerMonitor(
    SettingsService settings,
    JournalService journal,
    ServerStatusCache statusCache,
    HttpClient http,
    ILocalizationManager loc,
    LauncherCommands commands)
{
    private static readonly TimeSpan _queueTick = TimeSpan.FromSeconds(10);

    private const int QueueTicksPerTick = 3;

    private static readonly TimeSpan _favoritePollInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _activitySampleInterval = TimeSpan.FromMinutes(5);

    private const int MaxParallelPolls = 6;

    private readonly Dictionary<string, Snapshot> _last = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly Dictionary<string, DateTime> _lastPoll = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly HashSet<string> _autoConnectWaiting = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly HashSet<string> _queueCalled = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly CancellationTokenSource _cts = new();

    public ServerQueue Queue { get; } = new();

    public event Action<LauncherNotification>? NotificationRaised;

    public void Start()
    {
        commands.ConnectRejected += OnConnectRejected;
        _ = Task.Run(() => RunAsync(_cts.Token));
    }

    public void Stop() => _cts.Cancel();

    public ServerStatusData? FindStatus(string address) => statusCache.FindStatus(address);

    public void Notify(LauncherNotification notification)
    {
        NotificationRaised?.Invoke(notification);

        if (settings.GetSettings().DesktopNotifications)
            DesktopNotifier.Show(notification.Title, notification.Message);
    }

    private void OnConnectRejected(ConnectRejection rejection, string address)
    {
        var (kind, message) = rejection switch
        {
            ConnectRejection.NoAccount => (LauncherNotificationKind.AccountRequired, loc.GetString("notify-connect-rejected-no-account")),
            ConnectRejection.SessionExpired => (LauncherNotificationKind.AccountRequired, loc.GetString("notify-connect-rejected-expired")),
            ConnectRejection.ProfileAccountMissing => (LauncherNotificationKind.AccountRequired, loc.GetString("notify-connect-rejected-profile-account")),
            _ => (LauncherNotificationKind.GameRunning, loc.GetString("notify-connect-rejected-running")),
        };

        Notify(new LauncherNotification(kind, loc.GetString("notify-connect-rejected-title", ("server", address)), message, address));
    }

    private async Task RunAsync(CancellationToken cancel)
    {
        // Let the hub list and the UI settle first.
        try { await Task.Delay(TimeSpan.FromSeconds(10), cancel); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(_queueTick);
        var step = 0;
        do
        {
            try
            {
                await RunStepAsync(PollQueueAsync, cancel);
                if (step++ % QueueTicksPerTick == 0)
                    await RunStepAsync(TickAsync, cancel);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(cancel))
                    return;
            }
            catch (OperationCanceledException)
            {
                return;
            }
        } while (true);
    }

    private static async Task RunStepAsync(Func<CancellationToken, Task> step, CancellationToken cancel)
    {
        try
        {
            await step(cancel);
        }
        catch (Exception e) when (!cancel.IsCancellationRequested)
        {
            Log.Error(e, "Server monitor tick failed");
        }

        cancel.ThrowIfCancellationRequested();
    }

    private async Task PollQueueAsync(CancellationToken cancel)
    {
        if (journal.ActiveSession is { } session)
            _ = Queue.Leave(session.Address);

        var entries = Queue.GetAll();
        _ = _queueCalled.RemoveWhere(address => Queue.Get(address) is null);
        if (entries.Count == 0)
            return;

        await Parallel.ForEachAsync(entries, new ParallelOptions { MaxDegreeOfParallelism = MaxParallelPolls, CancellationToken = cancel },
            async (entry, ct) => await statusCache.UpdateStatusFor(statusCache.GetStatusFor(entry.Address), http, ct));

        foreach (var entry in entries)
        {
            if (await EvaluateQueueAsync(entry))
                return;
        }
    }

    private async Task<bool> EvaluateQueueAsync(ServerQueueEntry entry)
    {
        var data = statusCache.GetStatusFor(entry.Address);
        var server = data.Name ?? entry.Name ?? entry.Address;
        var gameRunning = journal.ActiveSession is not null || commands.IsGameRunning;

        switch (ServerQueue.Decide(entry.Mode, data.Status == ServerStatusCode.Online, data.IsFull, gameRunning))
        {
            case ServerQueueAction.Connect:
                if (!await CanAutoConnectAsync(entry.Address, server) || !Queue.TryTake(entry))
                    return false;

                await AutoConnectAsync(entry.Address, server);
                return true;

            case ServerQueueAction.Call when entry.Mode == ServerQueueMode.Call:
                if (Queue.TryTake(entry))
                    NotifyQueueReady(entry.Address, server, loc.GetString("notify-queue-body", ("players", data.PlayerCount), ("max", data.SoftMaxPlayerCount)));

                return false;

            case ServerQueueAction.Call:
                if (Queue.Get(entry.Address) is not null && _queueCalled.Add(entry.Address))
                    NotifyQueueReady(entry.Address, server, loc.GetString("notify-queue-body-game-running"));

                return false;

            default:
                if (data.Status == ServerStatusCode.Online)
                    _ = _queueCalled.Remove(entry.Address);

                return false;
        }
    }

    private void NotifyQueueReady(string address, string server, string message)
        => Notify(new LauncherNotification(
            LauncherNotificationKind.QueueReady,
            loc.GetString("notify-slot-title", ("server", server)),
            message,
            address));

    private async Task AutoConnectAsync(string address, string server)
    {
        Queue.Clear();
        if (journal.GetWatch(address) is { AutoConnect: true } watch)
            journal.SetWatch(watch with { AutoConnect = false });

        Notify(new LauncherNotification(
            LauncherNotificationKind.AutoConnect,
            loc.GetString("notify-autoconnect-title", ("server", server)),
            loc.GetString("notify-autoconnect-body"),
            address));
        await commands.QueueMessage(new LauncherActivationMessage(LauncherActivationKind.Connect, address, "auto-connect") { Internal = true });
    }

    private async Task TickAsync(CancellationToken cancel)
    {
        var appSettings = settings.GetSettings();
        var watches = journal.GetWatches().ToDictionary(x => x.Address, StringComparer.OrdinalIgnoreCase);
        _ = _autoConnectWaiting.RemoveWhere(address => watches.GetValueOrDefault(address) is not { AutoConnect: true }
            && Queue.Get(address) is null);
        var favoriteList = settings.GetFavorites();
        var hubs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in favoriteList.Where(f => !string.IsNullOrEmpty(f.HubAddress)))
            hubs[f.Address] = f.HubAddress;

        foreach (var w in watches.Values.Where(w => !string.IsNullOrEmpty(w.HubAddress)))
            hubs[w.Address] = w.HubAddress!;

        var favorites = appSettings.TrackServerActivity
            ? favoriteList.Select(x => x.Address)
            : [];

        var now = DateTime.UtcNow;
        var due = watches.Keys
            .Concat(favorites)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(address => watches.ContainsKey(address)
                || !_lastPoll.TryGetValue(address, out var last)
                || now - last >= _favoritePollInterval)
            .ToList();

        foreach (var stale in _last.Keys.Where(k => !due.Contains(k, StringComparer.OrdinalIgnoreCase) && !watches.ContainsKey(k)).ToList())
        {
            if (!_lastPoll.TryGetValue(stale, out var last) || now - last > _favoritePollInterval * 2)
            {
                _ = _last.Remove(stale);
                _ = _lastPoll.Remove(stale);
            }
        }

        await Parallel.ForEachAsync(due, new ParallelOptions { MaxDegreeOfParallelism = MaxParallelPolls, CancellationToken = cancel }, async (address, ct) =>
        {
            var data = statusCache.GetStatusFor(address, hubs.GetValueOrDefault(address));
            await statusCache.UpdateStatusFor(data, http, ct);
            lock (_lastPoll)
                _lastPoll[address] = DateTime.UtcNow;
        });

        foreach (var address in due)
        {
            var data = statusCache.GetStatusFor(address);
            var current = Snapshot.From(data);

            if (current.Online
                && appSettings.TrackServerActivity
                && (journal.LastActivitySample(address) is not { } sampled || now - sampled >= _activitySampleInterval - TimeSpan.FromSeconds(5)))
            {
                journal.AddActivitySample(address, data.PlayerCount);
            }

            var previous = _last.GetValueOrDefault(address);
            _last[address] = current;

            if (watches.TryGetValue(address, out var watch))
                await Evaluate(watch, previous, current, data);
        }
    }

    private async Task Evaluate(ServerWatch watch, Snapshot? previous, Snapshot current, ServerStatusData data)
    {
        var server = data.Name ?? watch.Name ?? watch.Address;

        if (watch.AutoConnect
            && current.Online
            && !current.Full
            && journal.ActiveSession is null
            && !commands.IsGameRunning
            && await CanAutoConnectAsync(watch.Address, server))
        {
            await AutoConnectAsync(watch.Address, server);
            return;
        }

        if (previous is null || !current.Online)
            return;

        if (watch.OnLobby && previous.RoundStatus != GameRoundStatus.InLobby && current.RoundStatus == GameRoundStatus.InLobby)
        {
            Notify(new LauncherNotification(
                LauncherNotificationKind.Lobby,
                loc.GetString("notify-lobby-title", ("server", server)),
                loc.GetString("notify-lobby-body"),
                watch.Address));
        }

        if (watch.OnNewRound && previous.Online && IsNewRound(previous, current))
        {
            Notify(new LauncherNotification(
                LauncherNotificationKind.NewRound,
                loc.GetString("notify-new-round-title", ("server", server)),
                data.Map is { } map
                    ? loc.GetString("notify-new-round-body-map", ("map", map))
                    : loc.GetString("notify-new-round-body"),
                watch.Address));
        }

        if (watch.PlayersAtLeast is > 0 and var threshold && previous.Players < threshold && current.Players >= threshold)
        {
            Notify(new LauncherNotification(
                LauncherNotificationKind.Players,
                loc.GetString("notify-players-title", ("server", server)),
                loc.GetString("notify-players-body", ("players", current.Players), ("threshold", threshold)),
                watch.Address));
        }

        if (watch.OnSlotFree && previous.Full && !current.Full)
        {
            Notify(new LauncherNotification(
                LauncherNotificationKind.SlotFree,
                loc.GetString("notify-slot-title", ("server", server)),
                loc.GetString("notify-slot-body", ("players", current.Players), ("max", data.SoftMaxPlayerCount)),
                watch.Address));
        }
    }

    private async Task<bool> CanAutoConnectAsync(string address, string server)
    {
        var rejection = await commands.GetConnectRejectionAsync(address);
        if (rejection is null)
        {
            _ = _autoConnectWaiting.Remove(address);
            return true;
        }

        if (rejection != ConnectRejection.GameRunning && _autoConnectWaiting.Add(address))
        {
            Notify(new LauncherNotification(
                LauncherNotificationKind.AccountRequired,
                loc.GetString("notify-connect-rejected-title", ("server", server)),
                rejection == ConnectRejection.ProfileAccountMissing
                    ? loc.GetString("notify-connect-rejected-profile-account")
                    : loc.GetString("notify-autoconnect-waiting-account"),
                address));
        }

        return false;
    }

    private static bool IsNewRound(Snapshot previous, Snapshot current)
        => current.RoundStatus == GameRoundStatus.InRound
            && (previous.RoundStatus != GameRoundStatus.InRound
                || (current.RoundId is { } id
                    && previous.RoundId is { } prevId
                    && id != prevId)
                || (current.RoundStart is { } start
                    && previous.RoundStart is { } prevStart
                    && start != prevStart));

    private sealed record Snapshot(bool Online, int Players, bool Full, GameRoundStatus RoundStatus, int? RoundId, DateTime? RoundStart)
    {
        public static Snapshot From(ServerStatusData data) => new(
            data.Status == ServerStatusCode.Online,
            data.PlayerCount,
            data.IsFull,
            data.RoundStatus,
            data.RoundId,
            data.RoundStartTime);
    }
}
