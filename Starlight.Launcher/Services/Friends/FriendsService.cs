using System.Net;
using System.Net.Http.Headers;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Models.Data;
using Serilog;
using Starlight.Launcher.Services.Auth;
using Starlight.Launcher.Services.Journal;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Friends;
using Starlight.Launcher.UI.Models.Journal;

namespace Starlight.Launcher.Services.Friends;

public sealed class FriendsService(
    HttpClient http,
    StarlightAuthApi starlight,
    LoginManager logins,
    JournalService journal,
    ServerMonitor monitor,
    ILocalizationManager loc)
{
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _heartbeatInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan _friendsPollInterval = TimeSpan.FromMinutes(3);

    private readonly CancellationTokenSource _cts = new();
    private readonly PresenceConsent _consent = new();
    private CancellationTokenSource? _heartbeatCts;
    private HashSet<Guid>? _knownIncoming;
    private HashSet<Guid> _knownIdle = [];
    private Guid? _knownFor;

    public event Action? Changed;

    public void Start()
    {
        journal.ActiveSessionChanged += OnActiveSessionChanged;
        _ = Task.Run(() => PollFriendsAsync(_cts.Token));
    }

    public void Stop()
    {
        _cts.Cancel();
        Interlocked.Exchange(ref _heartbeatCts, null)?.Cancel();
    }

    public async Task<FriendsResult> GetAsync(CancellationToken cancel = default)
    {
        var userId = logins.ActiveAccount?.LoginInfo.UserId;
        var version = _consent.Version;

        var (status, response) = await SendAsync(HttpMethod.Get, "api/friends", null, cancel);
        if (status != FriendsStatus.Loaded || response is null)
            return new FriendsResult(status);

        using (response)
        {
            var list = await response.Content.ReadFromJsonAsync<FriendsList>(cancel);

            if (list is not null && response.IsSuccessStatusCode && userId is { } id && logins.ActiveAccount?.LoginInfo.UserId == id)
                _consent.SetFetched(id, list.SharePresence, version);

            return list is null ? new FriendsResult(FriendsStatus.Unavailable) : new FriendsResult(FriendsStatus.Loaded, list);
        }
    }

    public Task<FriendActionResult> SendRequestAsync(string name, CancellationToken cancel = default)
        => ActionAsync(HttpMethod.Post, "api/friends/requests", new { name = name.Trim() }, cancel);

    public Task<FriendActionResult> AcceptAsync(Guid userId, CancellationToken cancel = default)
        => ActionAsync(HttpMethod.Post, $"api/friends/requests/{userId}/accept", null, cancel);

    public Task<FriendActionResult> RemoveAsync(Guid userId, CancellationToken cancel = default)
        => ActionAsync(HttpMethod.Delete, $"api/friends/{userId}", null, cancel);

    public async Task<FriendActionResult> SetSharePresenceAsync(bool share, CancellationToken cancel = default)
    {
        var userId = logins.ActiveAccount?.LoginInfo.UserId;
        var result = await ActionAsync(HttpMethod.Put, "api/friends/settings", new { sharePresence = share }, cancel, requireSuccess: true);
        if (result.Status != FriendsStatus.Loaded || userId is not { } id)
            return result;

        _consent.Set(id, share);

        if (journal.ActiveSession is { } session)
        {
            OnActiveSessionChanged(session);
            if (!share)
                _ = Task.Run(() => SendQuietlyAsync(HttpMethod.Delete, "api/friends/presence", null, CancellationToken.None), CancellationToken.None);
        }

        return result;
    }

    private async Task<FriendActionResult> ActionAsync(HttpMethod method, string path, object? body, CancellationToken cancel, bool requireSuccess = false)
    {
        var (status, response) = await SendAsync(method, path, body, cancel);
        if (response is null)
            return new FriendActionResult(status);

        using (response)
        {
            // SendAsync also reports 400, 404 and 409 as Loaded
            if (requireSuccess && !response.IsSuccessStatusCode)
            {
                Log.Warning("Backend rejected {Path} with {Status}", path, response.StatusCode);
                return new FriendActionResult(FriendsStatus.Unavailable);
            }

            string? result = null;
            if (response.Content.Headers.ContentLength is not 0)
            {
                try { result = (await response.Content.ReadFromJsonAsync<ActionResponse>(cancel))?.Result; }
                catch { /* empty or non-json body */ }
            }

            Changed?.Invoke();
            return new FriendActionResult(FriendsStatus.Loaded, result);
        }
    }

    private async Task<(FriendsStatus, HttpResponseMessage?)> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancel)
    {
        if (logins.ActiveAccount is not { } account)
            return (FriendsStatus.NotLinked, null);

        string? rejected = null;
        for (var attempt = 0; ; attempt++)
        {
            if (PickToken(account.LoginInfo, rejected) is not { } token)
                return (attempt == 0 ? FriendsStatus.NotLinked : FriendsStatus.Unauthorized, null);

            HttpResponseMessage response;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                timeout.CancelAfter(_requestTimeout);

                using var request = new HttpRequestMessage(method, new Uri(starlight.ApiUrl, path));
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                if (body is not null)
                    request.Content = JsonContent.Create(body);

                response = await http.SendAsync(request, timeout.Token);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e)
            {
                Log.Warning(e, "Can't reach the backend for {Path}", path);
                return (FriendsStatus.Unavailable, null);
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                response.Dispose();
                if (attempt > 0)
                    return (FriendsStatus.Unauthorized, null);

                rejected = token;
                _ = await logins.EnsureFreshAsync(account, cancel);
                continue;
            }

            if (response.IsSuccessStatusCode || response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest or HttpStatusCode.Conflict)
                return (FriendsStatus.Loaded, response);

            Log.Warning("Backend answered {Status} for {Path}", response.StatusCode, path);
            response.Dispose();
            return (FriendsStatus.Unavailable, null);
        }
    }

    internal static string? PickToken(LoginInfo info, string? rejected = null)
        => new[] { info.DiscordToken, info.SteamToken }
            .OfType<LoginToken>()
            .Where(x => !string.IsNullOrWhiteSpace(x.Token) && x.Token != rejected)
            .OrderBy(x => x.IsTimeExpired())
            .FirstOrDefault()
            ?.Token;

    private void OnActiveSessionChanged(PlaySession? session)
    {
        var cts = session is null ? null : new CancellationTokenSource();
        var old = Interlocked.Exchange(ref _heartbeatCts, cts);
        old?.Cancel();
        old?.Dispose();

        if (session is null)
        {
            if (old is not null)
                _ = Task.Run(() => SendQuietlyAsync(HttpMethod.Delete, "api/friends/presence", null, CancellationToken.None));

            return;
        }

        _ = Task.Run(() => HeartbeatAsync(session.Address, cts!.Token));
    }

    private async Task HeartbeatAsync(string address, CancellationToken cancel)
    {
        using var timer = new PeriodicTimer(_heartbeatInterval);
        do
        {
            if (await CanSharePresenceAsync(cancel))
            {
                var name = journal.ActiveSession?.ServerName;
                await SendQuietlyAsync(HttpMethod.Post, "api/friends/presence", new { address, serverName = name }, cancel);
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

    private async Task<bool> CanSharePresenceAsync(CancellationToken cancel)
    {
        if (logins.ActiveAccount is not { } account)
            return false;

        if (_consent.Get(account.LoginInfo.UserId) is { } known)
            return known;

        try
        {
            _ = await GetAsync(cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception e)
        {
            Log.Debug(e, "Can't check whether presence is shared");
        }

        return logins.ActiveAccount is { } current && _consent.Get(current.LoginInfo.UserId) == true;
    }

    private async Task SendQuietlyAsync(HttpMethod method, string path, object? body, CancellationToken cancel)
    {
        try
        {
            var (_, response) = await SendAsync(method, path, body, cancel);
            response?.Dispose();
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Debug(e, "Presence update failed");
        }
    }

    private async Task PollFriendsAsync(CancellationToken cancel)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), cancel); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(_friendsPollInterval);
        do
        {
            try
            {
                await CheckFriendsAsync(cancel);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                Log.Debug(e, "Friends check failed");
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

    private async Task CheckFriendsAsync(CancellationToken cancel)
    {
        if (logins.ActiveAccount is not { } account || PickToken(account.LoginInfo) is null)
            return;

        var result = await GetAsync(cancel);
        if (result.List is not { } list)
            return;

        var incoming = list.Incoming.Select(x => x.UserId).ToHashSet();
        var accountId = account.LoginInfo.UserId;

        if (_knownIncoming is { } known && _knownFor == accountId)
        {
            var fresh = list.Incoming.Where(x => !known.Contains(x.UserId)).ToList();
            if (fresh.Count > 0)
            {
                monitor.Notify(new LauncherNotification(
                    LauncherNotificationKind.FriendRequest,
                    loc.GetString("notify-friend-request-title"),
                    loc.GetString("notify-friend-request-body", ("name", string.Join(", ", fresh.Select(x => x.Name))))));
                Changed?.Invoke();
            }

            var started = FindStartedPlaying(_knownIdle, list.Friends);
            foreach (var friend in started)
                NotifyFriendPlaying(friend.Name, friend.Presence!);

            if (started.Count > 0)
                Changed?.Invoke();
        }

        _knownIncoming = incoming;
        _knownIdle = [.. list.Friends.Where(x => x.Presence is null).Select(x => x.UserId)];
        _knownFor = accountId;
    }

    internal static List<FriendEntry> FindStartedPlaying(IReadOnlySet<Guid> knownIdle, IEnumerable<FriendEntry> friends)
        => [.. friends.Where(x => x.Presence is not null && knownIdle.Contains(x.UserId))];

    private void NotifyFriendPlaying(string name, FriendPresence presence)
    {
        var address = string.IsNullOrWhiteSpace(presence.Address) ? null : presence.Address;
        var server = string.IsNullOrWhiteSpace(presence.ServerName) ? address : presence.ServerName;

        monitor.Notify(new LauncherNotification(
            LauncherNotificationKind.FriendPlaying,
            loc.GetString("notify-friend-playing-title", ("name", name)),
            server is null
                ? loc.GetString("notify-friend-playing-body-unknown")
                : loc.GetString("notify-friend-playing-body", ("server", server)),
            address));
    }

    private sealed record ActionResponse(string? Result);
}
