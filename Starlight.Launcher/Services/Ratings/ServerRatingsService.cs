using System.ComponentModel;
using System.Text.Json;
using Serilog;
using Starlight.Launcher.Services.Auth;
using Starlight.Launcher.Services.DeepLink;
using Starlight.Launcher.Services.Journal;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Auth;
using Starlight.Launcher.UI.Models.Friends;
using Starlight.Launcher.UI.Models.Ratings;

namespace Starlight.Launcher.Services.Ratings;

public sealed class ServerRatingsService
{
    private const string RatingsPath = "api/ratings";
    private const string OwnVotesPath = "api/ratings/mine";

    private static readonly TimeSpan _startDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _checkInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _refreshInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http;
    private readonly Func<Uri> _getApiUrl;
    private readonly JournalSyncService.SendRequest _send;
    private readonly Func<LoggedInAccount?> _getAccount;
    private readonly LoginManager? _logins;
    private readonly JsonFileStore<RatingsDocument> _store;

    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _ownLock = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0);
    private volatile Dictionary<string, ServerRating> _servers;
    private volatile OwnVotes? _own;

    public event Action? Changed;

    public ServerRatingsService(
        HttpClient http,
        StarlightAuthApi starlight,
        StarlightBackend backend,
        LoginManager logins,
        SettingsService settings)
        : this(http, JournalService.GetDirectory(settings), () => starlight.ApiUrl, backend.SendAsync, () => logins.ActiveAccount)
        => _logins = logins;

    internal ServerRatingsService(
        HttpClient http,
        string dir,
        Func<Uri> getApiUrl,
        JournalSyncService.SendRequest send,
        Func<LoggedInAccount?> getAccount)
    {
        _http = http;
        _getApiUrl = getApiUrl;
        _send = send;
        _getAccount = getAccount;
        _store = new JsonFileStore<RatingsDocument>(Path.Combine(dir, "server-ratings.json"));
        _servers = _store.Read(doc => BuildIndex(doc.Ratings));
    }

    public void Start()
    {
        _logins?.PropertyChanged += OnLoginsPropertyChanged;

        _ = Task.Run(() => RunAsync(_cts.Token));
    }

    public void Stop() => _cts.Cancel();

    public Task FlushAsync() => _store.FlushAsync();

    public ServerRating? Get(string address)
    {
        if (LauncherCommands.GetServerKey(address) is not { } key || !_servers.TryGetValue(key, out var rating))
            return null;

        if (_getAccount() is not { } account)
            return rating;

        var vote = _own is { } own && own.AccountId == account.UserId ? own.Votes.GetValueOrDefault(rating.Id) : null;
        return rating with
        {
            CanVote = StarlightBackend.HasToken(account.LoginInfo),
            OwnStars = vote?.Stars,
            OwnAnnulled = vote?.Annulled ?? false,
        };
    }

    public Task<ServerVoteResult> SubmitAsync(string address, int stars)
        => ChangeVoteAsync(address, HttpMethod.Put, new VoteBody(stars), new OwnVote(stars, false));

    public Task<ServerVoteResult> WithdrawAsync(string address)
        => ChangeVoteAsync(address, HttpMethod.Delete, null, null);

    private async Task<ServerVoteResult> ChangeVoteAsync(string address, HttpMethod method, VoteBody? body, OwnVote? vote)
    {
        if (_getAccount() is not { } account)
            return new ServerVoteResult(ServerVoteStatus.NotLinked);

        if (Get(address) is not { } rating)
            return new ServerVoteResult(ServerVoteStatus.UnknownServer);

        ServerVoteResult result;
        await _ownLock.WaitAsync(_cts.Token);
        try
        {
            var (status, response) = await _send(account, method, $"{OwnVotesPath}/{Uri.EscapeDataString(rating.Id)}", body, _cts.Token);
            using (response)
            {
                if (Check(status, response) is { } error)
                    return new ServerVoteResult(error);

                result = body is null
                    ? new ServerVoteResult(ServerVoteStatus.Success)
                    : Parse(await response!.Content.ReadFromJsonAsync<VoteResponse>(_cts.Token));
            }

            if (result.Status is not (ServerVoteStatus.Success or ServerVoteStatus.Annulled))
                return result;

            if (result.Status == ServerVoteStatus.Annulled)
                vote = new OwnVote(rating.OwnStars ?? 0, true);

            var votes = _own is { } own && own.AccountId == account.UserId ? new Dictionary<string, OwnVote>(own.Votes) : [];
            if (vote is null)
                _ = votes.Remove(rating.Id);
            else
                votes[rating.Id] = vote;

            // Without a complete list from the backend the next check must still download it
            _own = new OwnVotes(account.UserId, votes, _own?.AccountId == account.UserId ? _own.FetchedUtc : DateTime.MinValue);
        }
        catch (Exception e) when (e is JsonException or HttpRequestException)
        {
            Log.Warning(e, "Can't change server vote");
            return new ServerVoteResult(ServerVoteStatus.Unavailable);
        }
        finally
        {
            _ = _ownLock.Release();
        }

        Changed?.Invoke();
        return result;
    }

    internal async Task<bool> RefreshRatingsAsync(CancellationToken cancel)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(_requestTimeout);

            if (await _http.GetFromJsonAsync<RemoteRatings>(new Uri(_getApiUrl(), RatingsPath), timeout.Token) is not { } ratings)
                return false;

            _servers = BuildIndex(ratings);
            _store.Update(doc =>
            {
                doc.FetchedUtc = DateTime.UtcNow;
                doc.Ratings = ratings;
            });
        }
        catch (Exception e) when (!cancel.IsCancellationRequested)
        {
            Log.Warning(e, "Can't download server ratings, using the last known ones");
            return false;
        }

        Changed?.Invoke();
        return true;
    }

    internal async Task RefreshOwnAsync(CancellationToken cancel)
    {
        if (_getAccount() is not { } account)
            return;

        await _ownLock.WaitAsync(cancel);
        try
        {
            var (status, response) = await _send(account, HttpMethod.Get, OwnVotesPath, null, cancel);
            using (response)
            {
                if (Check(status, response) is not null)
                    return;

                var votes = await response!.Content.ReadFromJsonAsync<List<RemoteVote?>>(cancel) ?? [];
                _own = new OwnVotes(
                    account.UserId,
                    votes.OfType<RemoteVote>()
                        .Where(x => x.Server is not null)
                        .DistinctBy(x => x.Server)
                        .ToDictionary(x => x.Server!, x => new OwnVote(x.Stars, x.Annulled)),
                    DateTime.UtcNow);
            }
        }
        catch (Exception e) when (e is JsonException or HttpRequestException)
        {
            Log.Warning(e, "Can't download votes of the account");
            return;
        }
        finally
        {
            _ = _ownLock.Release();
        }

        Changed?.Invoke();
    }

    private async Task RunAsync(CancellationToken cancel)
    {
        try
        {
            await Task.Delay(_startDelay, cancel);

            while (true)
            {
                try
                {
                    if (IsStale(_store.Read(doc => doc.FetchedUtc)))
                        _ = await RefreshRatingsAsync(cancel);

                    if (_getAccount() is { } account && (_own is not { } own || own.AccountId != account.UserId || IsStale(own.FetchedUtc)))
                        await RefreshOwnAsync(cancel);
                }
                catch (Exception e) when (!cancel.IsCancellationRequested)
                {
                    Log.Warning(e, "Can't refresh server ratings");
                }

                _ = await _wake.WaitAsync(_checkInterval, cancel);
            }
        }
        catch (OperationCanceledException) { }
    }

    private static bool IsStale(DateTime fetchedUtc)
    {
        var age = DateTime.UtcNow - fetchedUtc;
        return age >= _refreshInterval || age < TimeSpan.Zero;
    }

    private void OnLoginsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LoginManager.ActiveAccount))
            return;

        Changed?.Invoke();
        if (_wake.CurrentCount == 0)
            _ = _wake.Release();
    }

    private static ServerVoteStatus? Check(FriendsStatus status, HttpResponseMessage? response) => status switch
    {
        FriendsStatus.NotLinked => ServerVoteStatus.NotLinked,
        FriendsStatus.Unauthorized => ServerVoteStatus.Unauthorized,
        FriendsStatus.Loaded when response is { IsSuccessStatusCode: true } => null,
        _ => ServerVoteStatus.Unavailable,
    };

    private static ServerVoteResult Parse(VoteResponse? response) => new(
        response?.Result switch
        {
            "saved" => ServerVoteStatus.Success,
            "staff" => ServerVoteStatus.Staff,
            "not-enough-playtime" => ServerVoteStatus.NotEnoughPlayTime,
            "annulled" => ServerVoteStatus.Annulled,
            "unknown-server" => ServerVoteStatus.UnknownServer,
            _ => ServerVoteStatus.Unavailable,
        },
        response?.PlayedHours ?? 0);

    private static Dictionary<string, ServerRating> BuildIndex(RemoteRatings? ratings)
    {
        var index = new Dictionary<string, ServerRating>();
        foreach (var server in (ratings?.Servers ?? []).OfType<RemoteServer>())
        {
            if (server.Id is null || LauncherCommands.GetServerKey(server.Address) is not { } key)
                continue;

            _ = index.TryAdd(key, new ServerRating
            {
                Id = server.Id,
                Managed = server.Managed,
                Votes = server.Votes,
                Average = ServerRating.CalculateAverage(server.Stars, ratings!.MinVotes),
                MinPlayHours = ratings.MinPlayHours,
                MinVotes = ratings.MinVotes,
            });
        }

        return index;
    }

    internal sealed record RemoteRatings(double MinPlayHours, int MinVotes, List<RemoteServer?>? Servers);

    internal sealed record RemoteServer(string? Id, string? Address, bool Managed, int Votes, int[]? Stars);

    private sealed record RemoteVote(string? Server, int Stars, bool Annulled);

    private sealed record VoteBody(int Stars);

    private sealed record VoteResponse(string? Result, double PlayedHours);

    private sealed record OwnVote(int Stars, bool Annulled);

    private sealed record OwnVotes(Guid AccountId, Dictionary<string, OwnVote> Votes, DateTime FetchedUtc);

    private sealed class RatingsDocument
    {
        public DateTime FetchedUtc { get; set; }

        public RemoteRatings? Ratings { get; set; }
    }
}
