using System.Collections.ObjectModel;
using Avalonia.Threading;
using Robust.Launcher.Api.Api;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Models.Data;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Auth;
using Starlight.Launcher.UI.Models.Helpers;

namespace Starlight.Launcher.Services.Auth;

/// <summary>
///     Owns the set of logged-in accounts and keeps their tokens alive.
/// </summary>
public sealed class LoginManager : ObservableObject, IAsyncDisposable
{
    private readonly AuthApi _authApi;
    private readonly StarlightAuthApi _starlightAuthApi;
    private readonly SettingsService _settings;
    private readonly ILocalizationManager _loc;

    /// <summary>
    ///     How often we look for tokens that are about to expire. This is a poll, not a refresh:
    ///     a tick only costs network traffic for accounts that are actually close to expiry.
    /// </summary>
    public static readonly TimeSpan TokenRefreshInterval = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan _revalidateInterval = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan _retryAfterUnreachable = TimeSpan.FromSeconds(45);

    private static readonly TimeSpan _launchFreshnessBuffer = TimeSpan.FromMinutes(5);

    private const int MaxParallelChecks = 4;

    private CancellationTokenSource? _cts;
    private Task? _refreshTask;

    private Guid? _activeLoginId;

    private readonly Dictionary<Guid, ActiveLoginData> _logins = [];
    private readonly Lock _loginsLock = new();

    private readonly ObservableCollection<LoggedInAccount> _loginsView = [];

    public ReadOnlyObservableCollection<LoggedInAccount> Logins { get; }

    public event Action? LoginsChanged;

    /// <summary>
    ///     Raised with the old and new user id when linking moves an account to another id.
    /// </summary>
    public event Action<Guid, Guid>? LoginReplaced;

    private volatile bool _initialized;

    private int _suppressSettingsSync;

    private Task _pendingLogouts = Task.CompletedTask;

    private readonly TaskCompletionSource _firstCheckDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    ///     Completes once every stored account has been checked at least once (or the attempt failed).
    /// </summary>
    public Task FirstCheckCompleted => _firstCheckDone.Task;

    /// <summary>
    ///    The currently selected account, or null if none is selected. This is the account that will be
    /// </summary>
    public Guid? ActiveAccountId
    {
        get => _activeLoginId;
        set
        {
            if (value != null)
            {
                bool known;
                lock (_loginsLock)
                {
                    known = _logins.ContainsKey(value.Value);
                }

                if (!known)
                {
                    // Not fatal, and definitely not worth taking the UI down for.
                    Log.Warning("Ignoring attempt to select unknown login {UserId}", value);
                    return;
                }
            }

            if (!SetField(ref _activeLoginId, value))
                return;

            OnPropertyChanged(nameof(ActiveAccount));

            _settings.UpdateSettings(s => s with { SelectedLoginId = value });
        }
    }

    /// <summary>
    ///    The currently selected account, or null if none is selected. This is the account that will be
    /// </summary>
    public LoggedInAccount? ActiveAccount
    {
        get
        {
            if (_activeLoginId is not { } id)
                return null;

            lock (_loginsLock)
            {
                return _logins.TryGetValue(id, out var data) ? data : null;
            }
        }
        set => ActiveAccountId = value?.UserId;
    }

    public LoggedInAccount? GetAccount(Guid userId)
    {
        lock (_loginsLock)
        {
            return _logins.GetValueOrDefault(userId);
        }
    }

    public LoginManager(AuthApi authApi, SettingsService settings, StarlightAuthApi starlightAuthApi, ILocalizationManager loc)
    {
        _authApi = authApi;
        _settings = settings;
        _loc = loc;
        _starlightAuthApi = starlightAuthApi;

        Logins = new ReadOnlyObservableCollection<LoggedInAccount>(_loginsView);

        _settings.LoginsChanged += OnSettingsLoginsChanged;
        _settings.StoredLoginsRecovered += OnStoredLoginsRecovered;
    }

    #region Lifetime

    public async Task InitializeAsync()
    {
        try
        {
            await _settings.WaitForLoginsLoadedAsync();

            await AddStoredLoginsAsync();

            FixStoredDiscordUsernames();

            _initialized = true;
            LoginsChanged?.Invoke();
            OnPropertyChanged(nameof(ActiveAccount));

            _cts = new CancellationTokenSource();
            _refreshTask = RunRefreshLoopAsync(_cts.Token);
        }
        catch (Exception e)
        {
            // Without this the whole manager would die silently and every account would render
            // as "Checking..." with nothing ever coming to update it.
            Log.Error(e, "LoginManager failed to initialize");

            ActiveLoginData[] loaded;
            lock (_loginsLock)
            {
                loaded = [.. _logins.Values];
            }

            foreach (var data in loaded)
            {
                data.SetStatus(AccountLoginStatus.Unreachable);
                data.MarkChecked();
            }

            _initialized = true;
            LoginsChanged?.Invoke();
            _ = _firstCheckDone.TrySetResult();
        }
    }

    private async Task AddStoredLoginsAsync()
    {
        var stored = await _settings.GetLoginsAsync();
        var added = new List<ActiveLoginData>(stored.Count);

        lock (_loginsLock)
        {
            foreach (var (id, info) in stored)
            {
                if (_logins.ContainsKey(id))
                    continue;

                var data = new ActiveLoginData(info);
                _logins[id] = data;
                added.Add(data);
            }
        }

        AddToView(added);

        var selectedId = (await _settings.GetSettingsAsync()).SelectedLoginId;
        if (selectedId.HasValue)
        {
            lock (_loginsLock)
            {
                if (_activeLoginId == null && _logins.ContainsKey(selectedId.Value))
                    _activeLoginId = selectedId;
            }
        }
    }

    private async void OnStoredLoginsRecovered()
    {
        try
        {
            await AddStoredLoginsAsync();
            FixStoredDiscordUsernames();

            LoginsChanged?.Invoke();
            OnPropertyChanged(nameof(ActiveAccount));

            if (_cts is { } cts)
                await RefreshAllAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to pick up recovered logins");
        }
    }

    private async Task RunRefreshLoopAsync(CancellationToken cancel)
    {
        try
        {
            // First pass runs immediately: stored accounts start out unchecked.
            await RefreshAllAsync(cancel);
            _ = _firstCheckDone.TrySetResult();

            using var timer = new PeriodicTimer(TokenRefreshInterval);
            while (await timer.WaitForNextTickAsync(cancel))
                await RefreshAllAsync(cancel);
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        catch (Exception e)
        {
            Log.Error(e, "Token refresh loop stopped unexpectedly");
        }
        finally
        {
            _ = _firstCheckDone.TrySetResult();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _settings.LoginsChanged -= OnSettingsLoginsChanged;
        _settings.StoredLoginsRecovered -= OnStoredLoginsRecovered;

        if (_cts != null)
        {
            await _cts.CancelAsync();
            try
            {
                if (_refreshTask != null)
                    await _refreshTask;
            }
            catch (OperationCanceledException) { }

            _cts.Dispose();
            _cts = null;
        }
    }

    #endregion Lifetime

    #region Refreshing

    private async Task RefreshAllAsync(CancellationToken cancel)
    {
        ActiveLoginData[] snapshot;
        lock (_loginsLock)
        {
            snapshot = [.. _logins.Values];
        }

        if (snapshot.Length == 0)
            return;

        var due = snapshot.Where(IsCheckDue).ToArray();
        if (due.Length == 0)
            return;

        Log.Debug("Checking {Count} of {Total} logins", due.Length, snapshot.Length);

        using var gate = new SemaphoreSlim(MaxParallelChecks, MaxParallelChecks);

        await Task.WhenAll(due.Select(async data =>
        {
            await gate.WaitAsync(cancel);
            try
            {
                _ = await RefreshAccountAsync(data, force: false, cancel, skipRejected: true);
            }
            finally
            {
                _ = gate.Release();
            }
        }));

        LoginsChanged?.Invoke();
    }

    internal static bool IsCheckDue(ActiveLoginData data)
        =>
        // Never checked: always due. This is the state that used to get stuck.
        data.LastCheckUtc is not { } last
            || data.Status switch
            {
                // Expired accounts need the user, not us. Re-check occasionally in case the
                // server un-revoked the session, but do not hammer it.
                AccountLoginStatus.Expired => DateTime.UtcNow - last >= _revalidateInterval,
                AccountLoginStatus.Unreachable => DateTime.UtcNow - last >= _retryAfterUnreachable,
                _ => NeedsRenewal(data) || DateTime.UtcNow - last >= _revalidateInterval,
            };

    private static bool NeedsRenewal(ActiveLoginData data)
    {
        var info = data.LoginInfo;

        return Due(info.Token, data.RobustState, _ => LoginTokenExt.RefreshBuffer)
            || Due(info.DiscordToken, data.DiscordState, StarlightRenewalBuffer)
            || Due(info.SteamToken, data.SteamState, StarlightRenewalBuffer);

        static bool Due(LoginToken? token, CredentialState state, Func<LoginToken, TimeSpan> buffer)
            => token != null && state != CredentialState.Invalid && token.ShouldRefresh(buffer(token));
    }

    internal static bool IsRecentlyRejected(ActiveLoginData data, CredentialState state)
        => state == CredentialState.Invalid
            && data.LastCheckUtc is { } last
            && DateTime.UtcNow - last < _revalidateInterval;

    private static TimeSpan StarlightRenewalBuffer(LoginToken token)
        => token.RenewalBuffer(LoginTokenExt.ShortRefreshBuffer);

    private async Task<AccountLoginStatus> RefreshAccountAsync(
        ActiveLoginData data,
        bool force,
        CancellationToken cancel,
        bool skipRejected = false)
    {
        // One refresh per session at a time: rotating refresh tokens cannot survive a race.
        await data.Gate.WaitAsync(cancel);

        if (data.Removed)
        {
            _ = data.Gate.Release();
            return data.Status;
        }

        data.SetRefreshing(true);

        var persist = false;
        try
        {
            var info = data.LoginInfo;

            if (info.Token == null && info.DiscordToken == null && info.SteamToken == null)
            {
                Log.Warning("Login {Login} has no tokens at all", info);
                data.SetStatus(AccountLoginStatus.Expired);
                data.MarkChecked();
                return data.Status;
            }

            (CredentialState State, bool Persist) rejected = (CredentialState.Invalid, false);

            var robust = skipRejected && IsRecentlyRejected(data, data.RobustState)
                ? rejected
                : await CheckRobustAsync(data, force, cancel);
            persist |= robust.Persist;
            var discord = skipRejected && IsRecentlyRejected(data, data.DiscordState)
                ? rejected
                : await CheckStarlightAsync(data, steam: false, force, cancel);
            persist |= discord.Persist;
            var steam = skipRejected && IsRecentlyRejected(data, data.SteamState)
                ? rejected
                : await CheckStarlightAsync(data, steam: true, force, cancel);
            persist |= steam.Persist;

            var status = Combine(robust.State, discord.State, steam.State);
            data.SetCredentialStates(robust.State, discord.State, steam.State);
            data.SetStatus(status);
            data.MarkChecked();

            Log.Information(
                "Login {Login}: ss14={Robust} discord={Discord} steam={Steam} => {Status}",
                info, robust.State, discord.State, steam.State, status);

            return status;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            // Anything unexpected is our problem, not the player's. Do not log them out over it.
            Log.Warning(e, "Unexpected error checking login {Login}", data.LoginInfo);
            data.SetStatus(AccountLoginStatus.Unreachable);
            data.MarkChecked();
            return data.Status;
        }
        finally
        {
            if (persist)
                await PersistAsync(data.LoginInfo);

            data.SetRefreshing(false);
            _ = data.Gate.Release();
        }
    }

    private static AccountLoginStatus Combine(params CredentialState[] states)
    {
        if (states.Any(s => s == CredentialState.Valid))
            return AccountLoginStatus.Available;

        if (states.Any(s => s == CredentialState.Unknown))
            return AccountLoginStatus.Unreachable;

        if (states.Any(s => s == CredentialState.Invalid))
            return AccountLoginStatus.Expired;

        // No credentials present at all; caught earlier, but be explicit.
        return AccountLoginStatus.Expired;
    }

    #endregion Refreshing

    #region SS14 auth server tokens

    private async Task<(CredentialState State, bool Persist)> CheckRobustAsync(
        ActiveLoginData data,
        bool force,
        CancellationToken cancel)
    {
        var info = data.LoginInfo;
        if (info.Token is not { } token || string.IsNullOrWhiteSpace(token.Token))
            return (CredentialState.None, false);

        // Older logins were stored without the server they came from; fall back to the selected one
        // rather than leaving the account permanently unverifiable.
        var authServerUrl = info.AuthServerUrl ?? _settings.GetSettings().SelectedAuthServer;
        if (authServerUrl == null)
        {
            Log.Warning("Login {Login} has an SS14 token but no auth server to check it against", info);
            return (token.IsTimeExpired() ? CredentialState.Invalid : CredentialState.Unknown, false);
        }

        var urls = OfficialMirrors.For(authServerUrl);

        var buffer = force ? LoginTokenExt.RefreshBuffer + _launchFreshnessBuffer : LoginTokenExt.RefreshBuffer;
        if (token.ShouldRefresh(buffer))
        {
            try
            {
                Log.Debug("Renewing SS14 token for {Login}", info);
                var renewed = await _authApi.RefreshTokenAsync(token.Token, urls);

                if (renewed == null)
                {
                    Log.Information("SS14 token for {Login} was rejected on renewal", info);
                    return (CredentialState.Invalid, false);
                }

                var applied = await ApplyAsync(data, i =>
                {
                    i.Token = renewed;
                    i.AuthServerUrl ??= authServerUrl;
                });

                if (!applied)
                    await _authApi.LogoutTokenAsync(renewed.Token, urls);

                return (CredentialState.Valid, true);
            }
            catch (AuthApiException e)
            {
                Log.Warning(e, "Could not reach the SS14 auth server to renew {Login}", info);
                return (token.IsTimeExpired() ? CredentialState.Invalid : CredentialState.Unknown, false);
            }
        }

        if (token.IsTimeExpired())
            return (CredentialState.Invalid, false);

        // Not near expiry. Ping only when we have no opinion yet or it is time to re-check.
        if (data.RobustState == CredentialState.Valid
            && !force
            && data.LastCheckUtc is { } last
            && DateTime.UtcNow - last < _revalidateInterval)
        {
            return (CredentialState.Valid, false);
        }

        cancel.ThrowIfCancellationRequested();

        try
        {
            var valid = await _authApi.CheckTokenAsync(token.Token, urls);
            return (valid ? CredentialState.Valid : CredentialState.Invalid, false);
        }
        catch (AuthApiException e)
        {
            Log.Warning(e, "Could not reach the SS14 auth server to check {Login}", info);
            return (CredentialState.Unknown, false);
        }
    }

    #endregion SS14 auth server tokens

    #region Starlight (Discord / Steam) tokens

    private async Task<(CredentialState State, bool Persist)> CheckStarlightAsync(
        ActiveLoginData data,
        bool steam,
        bool force,
        CancellationToken cancel)
    {
        var info = data.LoginInfo;
        var token = GetAccessToken(info, steam);

        if (token == null || string.IsNullOrWhiteSpace(token.Token))
            return (CredentialState.None, false);

        var sessionId = GetSessionId(info, steam);
        var refreshToken = GetRefreshToken(info, steam);
        var provider = steam ? "Steam" : "Discord";

        var buffer = StarlightRenewalBuffer(token);
        if (force)
            buffer += _launchFreshnessBuffer;

        var canRenew = !string.IsNullOrEmpty(sessionId) && !string.IsNullOrEmpty(refreshToken);

        async Task<(CredentialState State, bool Persist)> RenewAsync()
        {
            cancel.ThrowIfCancellationRequested();

            Log.Debug("Renewing {Provider} token for {Login}", provider, info);
            var result = await _starlightAuthApi.RefreshTokenAsync(sessionId!, refreshToken!);

            switch (result.Outcome)
            {
                case TokenCheckOutcome.Valid when result.Tokens is { } tokens:
                    _ = await ApplyAsync(data, i => SetStarlightTokens(i, steam, tokens));
                    Log.Debug(
                        "Renewed {Provider} token for {Login}, valid for {Left}",
                        provider, info, GetAccessToken(info, steam)!.TimeLeft());
                    return (CredentialState.Valid, true);

                case TokenCheckOutcome.Invalid:
                    Log.Information("{Provider} session for {Login} was revoked or expired", provider, info);
                    return (CredentialState.Invalid, false);

                default:
                    // Could not reach the server. The access token may still have life left in it.
                    return (token.IsTimeExpired() ? CredentialState.Unknown : CredentialState.Valid, false);
            }
        }

        if (token.ShouldRefresh(buffer))
        {
            if (canRenew)
                return await RenewAsync();

            // Nothing to renew with. Only the server can tell us whether the access token
            // still works, so ask instead of assuming the worst.
            Log.Debug("{Provider} token for {Login} needs renewal but has no refresh token", provider, info);
            return (await ValidateStarlightAsync(steam, token, cancel), false);
        }

        var lastState = steam ? data.SteamState : data.DiscordState;
        if (lastState == CredentialState.Valid
            && !force
            && data.LastCheckUtc is { } last
            && DateTime.UtcNow - last < _revalidateInterval)
        {
            return (CredentialState.Valid, false);
        }

        var validation = await ValidateStarlightAsync(steam, token, cancel);

        // The stored expiry claimed the token was still good but the server disagrees. That is
        // normal whenever the expiry we have is a guess, so renew instead of making the player
        // log in again -- the refresh token is what actually holds the session.
        if (validation == CredentialState.Invalid && canRenew)
        {
            Log.Debug("{Provider} access token for {Login} was rejected; trying the refresh token", provider, info);
            return await RenewAsync();
        }

        return (validation, false);
    }

    private async Task<CredentialState> ValidateStarlightAsync(
        bool steam,
        LoginToken token,
        CancellationToken cancel)
    {
        var outcome = steam
            ? await _starlightAuthApi.ValidateSteamTokenAsync(token.Token, cancel)
            : await _starlightAuthApi.ValidateDiscordTokenAsync(token.Token, cancel);

        return outcome switch
        {
            TokenCheckOutcome.Valid => CredentialState.Valid,
            TokenCheckOutcome.Invalid => CredentialState.Invalid,
            _ => CredentialState.Unknown
        };
    }

    private static LoginToken? GetAccessToken(LoginInfo info, bool steam)
        => steam ? info.SteamToken : info.DiscordToken;

    private static string? GetRefreshToken(LoginInfo info, bool steam)
        => steam ? info.SteamRefreshToken : info.DiscordRefreshToken;

    private static string? GetSessionId(LoginInfo info, bool steam)
        => steam ? info.SteamSessionId : info.DiscordSessionId;

    private static void SetStarlightTokens(LoginInfo info, bool steam, StarlightRefreshResult tokens)
    {
        var token = new LoginToken
        {
            Token = tokens.AccessToken,
            ExpireTime = tokens.AccessExpires,
            IssuedTime = DateTimeOffset.UtcNow,
        };

        if (steam)
        {
            info.SteamToken = token;
            info.SteamRefreshToken = tokens.RefreshToken;
            info.SteamSessionId = tokens.SessionId;
        }
        else
        {
            info.DiscordToken = token;
            info.DiscordRefreshToken = tokens.RefreshToken;
            info.DiscordSessionId = tokens.SessionId;
        }
    }

    private static void ClearStarlightTokens(LoginInfo info, bool steam)
    {
        if (steam)
        {
            info.SteamToken = null;
            info.SteamRefreshToken = null;
            info.SteamSessionId = null;
        }
        else
        {
            info.DiscordToken = null;
            info.DiscordRefreshToken = null;
            info.DiscordSessionId = null;
        }
    }

    #endregion Starlight (Discord / Steam) tokens

    #region Public operations

    /// <summary>
    ///     Re-checks a single account. Never throws for an auth failure.
    /// </summary>
    public async Task<AccountLoginStatus> UpdateSingleAccountStatus(
        LoggedInAccount account,
        CancellationToken cancel = default)
    {
        if (account is not ActiveLoginData data)
        {
            Log.Warning("UpdateSingleAccountStatus called with an account we do not own");
            return account.Status;
        }

        var status = await RefreshAccountAsync(data, force: false, cancel);
        LoginsChanged?.Invoke();
        return status;
    }

    /// <summary>
    ///     Makes sure an account's tokens will still be valid for a while, renewing them if needed.
    ///     Call this immediately before handing tokens to the game client.
    /// </summary>
    public async Task<AccountLoginStatus> EnsureFreshAsync(
        LoggedInAccount? account,
        CancellationToken cancel = default)
    {
        if (account is not ActiveLoginData data)
            return AccountLoginStatus.Expired;

        try
        {
            var status = await RefreshAccountAsync(data, force: true, cancel);
            LoginsChanged?.Invoke();
            return status;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Could not freshen {Login} before launch", data.LoginInfo);
            return data.Status;
        }
    }

    /// <summary>
    ///    Adds a new account to the set of known logins. If an account with the same user ID already exists,
    /// </summary>
    public void AddFreshLogin(LoginInfo info)
    {
        ActiveLoginData data;
        ActiveLoginData? existing;

        lock (_loginsLock)
        {
            if (!_logins.TryGetValue(info.UserId, out existing))
            {
                data = new ActiveLoginData(info);
                _logins[info.UserId] = data;
            }
            else
            {
                data = existing;
            }
        }

        if (existing != null)
        {
            // Merge: a Discord re-login must not wipe a linked SS14 token and vice versa.
            void Merge(LoginInfo target)
            {
                if (!string.IsNullOrWhiteSpace(info.Username))
                    target.Username = info.Username;

                if (info.Token != null)
                {
                    target.Token = info.Token;
                    target.AuthServerUrl = info.AuthServerUrl ?? target.AuthServerUrl;
                }

                if (info.DiscordToken != null)
                {
                    target.DiscordToken = info.DiscordToken;
                    target.DiscordRefreshToken = info.DiscordRefreshToken;
                    target.DiscordSessionId = info.DiscordSessionId;
                }

                if (info.SteamToken != null)
                {
                    target.SteamToken = info.SteamToken;
                    target.SteamRefreshToken = info.SteamRefreshToken;
                    target.SteamSessionId = info.SteamSessionId;
                }
            }

            var merged = false;
            WithSuppressedSync(() => merged = _settings.UpdateLoginAtomic(existing.LoginInfo, Merge));

            if (!merged)
            {
                Merge(existing.LoginInfo);
                Persist(existing.LoginInfo);
            }
        }
        else
        {
            Persist(data.LoginInfo);
            AddToView([data]);
        }

        var fresh = data.LoginInfo;
        data.SetCredentialStates(
            GetCredentialState(info.Token, fresh.Token, data.RobustState),
            GetCredentialState(info.DiscordToken, fresh.DiscordToken, data.DiscordState),
            GetCredentialState(info.SteamToken, fresh.SteamToken, data.SteamState));
        data.SetStatus(AccountLoginStatus.Available);
        data.MarkChecked();
        data.RaiseUsernameChanged();

        LoginsChanged?.Invoke();
    }

    private static CredentialState GetCredentialState(LoginToken? token, LoginToken? freshToken, CredentialState state)
        => token != null ? CredentialState.Valid : freshToken != null ? state : CredentialState.None;

    /// <summary>
    ///     Merges a password-based SS14 login into an account that was created through Discord/Steam. The
    ///     account's Discord/Steam logins are bound to the SS14 account on the server first, proven by
    ///     <paramref name="authLogin"/> itself; the local merge only happens once the server agrees.
    ///     Returns null on success, or the reason it failed.
    /// </summary>
    public async Task<string?> LinkSs14AccountAsync(Guid oldUserId, LoginInfo authLogin, CancellationToken cancel = default)
    {
        ActiveLoginData? existing;
        lock (_loginsLock)
        {
            _ = _logins.TryGetValue(oldUserId, out existing);
        }

        if (existing is null)
            return _loc["auth-menu-link-not-found-error"];

        async Task<string?> LinkOne(LoginToken token)
            =>
            // a challenge is single-use, so every login gets its own proof
            await _starlightAuthApi.ProveSs14Async(authLogin, cancel) is not { } proof
                ? _loc["auth-menu-link-verify-error"]
                : await _starlightAuthApi.LinkSs14Async(token.Token, proof, cancel);

        static bool HasToken(LoginToken? token) => token != null && !string.IsNullOrWhiteSpace(token.Token);

        var old = existing.LoginInfo;
        string? failure = null;
        var discordLinked = false;
        var steamLinked = false;

        if (HasToken(old.DiscordToken))
        {
            failure = await LinkOne(old.DiscordToken!);
            discordLinked = failure == null;
        }

        if (failure == null && HasToken(old.SteamToken))
        {
            failure = await LinkOne(old.SteamToken!);
            steamLinked = failure == null;
        }

        if (failure != null && !discordLinked && !steamLinked)
            return failure;

        var partial = failure != null && authLogin.UserId != oldUserId;
        LinkAuthToken(oldUserId, authLogin.UserId, authLogin, discordLinked || !partial, steamLinked || !partial, removeOld: !partial);

        if (partial)
        {
            _ = await ApplyAsync(existing, info =>
            {
                if (discordLinked)
                    ClearStarlightTokens(info, steam: false);

                if (steamLinked)
                    ClearStarlightTokens(info, steam: true);
            });
            LoginsChanged?.Invoke();
        }

        LoggedInAccount? merged;
        lock (_loginsLock)
        {
            merged = _logins.GetValueOrDefault(authLogin.UserId);
        }

        _ = await EnsureFreshAsync(merged, cancel);

        return partial ? _loc.GetString("auth-menu-link-partial-error", ("reason", failure)) : null;
    }

    private void LinkAuthToken(Guid oldUserId, Guid newUserId, LoginInfo authLogin, bool takeDiscord = true, bool takeSteam = true, bool removeOld = true)
    {
        ActiveLoginData? existing;
        lock (_loginsLock)
        {
            _ = _logins.TryGetValue(oldUserId, out existing);
        }

        if (existing is null)
        {
            Log.Warning("LinkAuthToken: no login with id {UserId}", oldUserId);
            return;
        }

        var old = existing.LoginInfo;

        var merged = new LoginInfo
        {
            UserId = newUserId,
            Username = authLogin.Username,
            Token = authLogin.Token,
            AuthServerUrl = authLogin.AuthServerUrl,
            DiscordToken = takeDiscord ? old.DiscordToken : null,
            DiscordRefreshToken = takeDiscord ? old.DiscordRefreshToken : null,
            DiscordSessionId = takeDiscord ? old.DiscordSessionId : null,
            SteamToken = takeSteam ? old.SteamToken : null,
            SteamRefreshToken = takeSteam ? old.SteamRefreshToken : null,
            SteamSessionId = takeSteam ? old.SteamSessionId : null,
        };

        // The user id changes when linking, so the old entry would otherwise linger as a
        // duplicate account the player can never log into.
        if (removeOld && newUserId != oldUserId)
            _ = RemoveLocalLogin(oldUserId);

        AddFreshLogin(merged);

        if (removeOld && newUserId != oldUserId)
            LoginReplaced?.Invoke(oldUserId, newUserId);
    }

    /// <summary>
    ///    Removes a login from the set of known accounts and ends its SS14, Discord and Steam sessions on the server.
    ///    Logout runs in background, see <see cref="WaitForLogoutsAsync"/>.
    /// </summary>
    public void RemoveLogin(Guid userId)
    {
        if (RemoveLocalLogin(userId) is not { } removed)
            return;

        lock (_loginsLock)
        {
            _pendingLogouts = Task.WhenAll(_pendingLogouts, Task.Run(() => LogoutRemovedAsync(removed)));
        }
    }

    public async Task ForgetSessionAsync(LoggedInAccount account, string sessionId)
    {
        if (account is not ActiveLoginData data)
            return;

        bool empty;
        await data.Gate.WaitAsync();
        try
        {
            var info = data.LoginInfo;
            var discord = info.DiscordSessionId == sessionId;
            var steam = info.SteamSessionId == sessionId;
            if (!discord && !steam)
                return;

            _ = await ApplyAsync(data, i =>
            {
                if (discord)
                    ClearStarlightTokens(i, steam: false);

                if (steam)
                    ClearStarlightTokens(i, steam: true);
            });

            empty = info is { Token: null, DiscordToken: null, SteamToken: null };
            if (!empty)
            {
                data.SetCredentialStates(
                    data.RobustState,
                    discord ? CredentialState.None : data.DiscordState,
                    steam ? CredentialState.None : data.SteamState);
                data.SetStatus(Combine(data.RobustState, data.DiscordState, data.SteamState));
                await PersistAsync(info);
            }
        }
        finally
        {
            _ = data.Gate.Release();
        }

        if (empty)
            RemoveLogin(data.UserId);
        else
            LoginsChanged?.Invoke();
    }

    /// <summary>
    ///     Completes once every logout started so far has finished. Never throws for a failed logout.
    /// </summary>
    public Task WaitForLogoutsAsync()
    {
        lock (_loginsLock)
        {
            return _pendingLogouts;
        }
    }

    private async Task LogoutRemovedAsync(ActiveLoginData data)
    {
        await data.Gate.WaitAsync();
        try
        {
            var info = data.LoginInfo;

            await Task.WhenAll(
                LogoutSs14Async(info),
                RevokeStarlightSessionAsync(info, steam: false),
                RevokeStarlightSessionAsync(info, steam: true));
        }
        finally
        {
            _ = data.Gate.Release();
        }
    }

    private async Task RevokeStarlightSessionAsync(LoginInfo info, bool steam)
    {
        if (GetSessionId(info, steam) is not { Length: > 0 } sessionId
            || GetRefreshToken(info, steam) is not { Length: > 0 } refreshToken)
        {
            return;
        }

        await _starlightAuthApi.RevokeSessionAsync(sessionId, refreshToken);
    }

    private async Task LogoutSs14Async(LoginInfo info)
    {
        try
        {
            if (info.Token is not { } token || string.IsNullOrWhiteSpace(token.Token) || token.IsTimeExpired())
                return;

            if ((info.AuthServerUrl ?? _settings.GetSettings().SelectedAuthServer) is not { } authServerUrl)
                return;

            await _authApi.LogoutTokenAsync(token.Token, OfficialMirrors.For(authServerUrl));
        }
        catch (Exception e)
        {
            Log.Warning(e, "Could not log out removed login {Login}", info);
        }
    }

    private ActiveLoginData? RemoveLocalLogin(Guid userId)
    {
        ActiveLoginData? removed;
        var wasActive = false;

        lock (_loginsLock)
        {
            if (_logins.Remove(userId, out removed))
                removed.MarkRemoved();

            if (_activeLoginId == userId)
            {
                _activeLoginId = null;
                wasActive = true;
            }
        }

        if (removed != null)
            DispatchToUi(() => _loginsView.Remove(removed));

        if (wasActive)
        {
            OnPropertyChanged(nameof(ActiveAccount));

            _settings.UpdateSettings(s => s with { SelectedLoginId = null });
        }

        WithSuppressedSync(() => _settings.RemoveLogin(userId));

        LoginsChanged?.Invoke();
        return removed;
    }

    #endregion Public operations

    #region Persistence

    private void Persist(LoginInfo info)
        => WithSuppressedSync(() => _settings.UpdateLogin(info));

    private async Task<bool> ApplyAsync(ActiveLoginData data, Action<LoginInfo> mutate)
    {
        _ = Interlocked.Increment(ref _suppressSettingsSync);
        try
        {
            if (await _settings.UpdateLoginAtomicAsync(data.LoginInfo, mutate, () => !data.Removed))
                return true;

            Log.Debug("Dropped renewed tokens for removed login {Login}", data.LoginInfo);
            return false;
        }
        finally
        {
            _ = Interlocked.Decrement(ref _suppressSettingsSync);
        }
    }

    private async Task PersistAsync(LoginInfo info)
    {
        try
        {
            await _settings.SaveLoginsNowAsync();
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to persist renewed tokens for {Login}", info);
        }
    }

    private void WithSuppressedSync(Action action)
    {
        _ = Interlocked.Increment(ref _suppressSettingsSync);
        try
        {
            action();
        }
        finally
        {
            _ = Interlocked.Decrement(ref _suppressSettingsSync);
        }
    }

    private void OnSettingsLoginsChanged()
    {
        if (!_initialized || Volatile.Read(ref _suppressSettingsSync) > 0)
            return;

        var current = _settings.GetLogins();

        List<ActiveLoginData> toRemove = [];
        List<ActiveLoginData> toAdd = [];
        var activeWasRemoved = false;

        lock (_loginsLock)
        {
            foreach (var id in _logins.Keys.Where(k => !current.ContainsKey(k)).ToList())
            {
                if (_logins.Remove(id, out var data))
                {
                    data.MarkRemoved();
                    toRemove.Add(data);
                }

                if (_activeLoginId == id)
                {
                    _activeLoginId = null;
                    activeWasRemoved = true;
                }
            }

            foreach (var (id, info) in current)
            {
                if (_logins.ContainsKey(id))
                    continue;

                var data = new ActiveLoginData(info);
                _logins[id] = data;
                toAdd.Add(data);
            }
        }

        if (toRemove.Count > 0 || toAdd.Count > 0)
        {
            DispatchToUi(() =>
            {
                foreach (var d in toRemove)
                    _ = _loginsView.Remove(d);

                foreach (var d in toAdd)
                    _loginsView.Add(d);
            });

            LoginsChanged?.Invoke();
        }

        if (activeWasRemoved)
            OnPropertyChanged(nameof(ActiveAccount));
    }

    #endregion Persistence

    #region Usernames

    /// <summary>
    ///     Repairs Discord-derived usernames that the server would refuse.
    /// </summary>
    public void FixStoredDiscordUsernames()
    {
        List<ActiveLoginData> candidates;
        lock (_loginsLock)
        {
            candidates = [.. _logins.Values.Where(d => d.LoginInfo is { Token: null, DiscordToken: not null })];
        }

        var changed = new List<LoginInfo>();

        foreach (var data in candidates)
        {
            var current = data.LoginInfo.Username;
            var result = UsernameModerator.Moderate(current);

            var fixedName = result.Outcome switch
            {
                UsernameModerationOutcome.Accepted => current,
                UsernameModerationOutcome.Sanitized => result.Username,
                _ => FallbackUsername(data.UserId),
            };

            if (string.Equals(fixedName, current, StringComparison.Ordinal))
                continue;

            data.SetUsername(fixedName);
            changed.Add(data.LoginInfo);
            Log.Information("Auto-fixed Discord username {Old} -> {New}", current, fixedName);
        }

        if (changed.Count == 0)
            return;

        foreach (var info in changed)
            Persist(info);

        LoginsChanged?.Invoke();
    }

    private static string FallbackUsername(Guid userId) => $"Player{userId:N}"[..10];

    #endregion Usernames

    private void AddToView(List<ActiveLoginData> added)
    {
        if (added.Count == 0)
            return;

        DispatchToUi(() =>
        {
            foreach (var data in added)
                _loginsView.Add(data);
        });
    }

    private static void DispatchToUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
            action();
        else
            Dispatcher.UIThread.Post(action);
    }

    internal enum CredentialState
    {
        /// <summary>The account does not have this kind of credential.</summary>
        None,

        /// <summary>The server accepted it, or we just renewed it.</summary>
        Valid,

        /// <summary>The server rejected it. Only the user can fix this.</summary>
        Invalid,

        /// <summary>We could not find out. Assume nothing.</summary>
        Unknown
    }

    internal sealed class ActiveLoginData(LoginInfo info) : LoggedInAccount(info)
    {
        private AccountLoginStatus _status;
        private bool _refreshing;

        /// <summary>
        ///     Serializes refreshes for this account. Rotating refresh tokens mean a concurrent
        ///     refresh would replay a spent token and get the whole session revoked.
        /// </summary>
        public SemaphoreSlim Gate { get; } = new(1, 1);

        private volatile bool _removed;

        /// <summary>
        ///     Set once the account is dropped from the manager. A refresh still in flight checks it
        ///     so it does not write the account back into the store.
        /// </summary>
        public bool Removed => _removed;

        public void MarkRemoved() => _removed = true;

        /// <summary>
        ///     When we last got an answer about this account, in UTC. Null means never.
        /// </summary>
        public DateTime? LastCheckUtc { get; private set; }

        public override AccountLoginStatus Status => _status;

        public override bool IsRefreshing => _refreshing;

        public CredentialState RobustState { get; private set; }
        public CredentialState DiscordState { get; private set; }
        public CredentialState SteamState { get; private set; }

        public override bool Ss14Expired => RobustState == CredentialState.Invalid;

        public void SetCredentialStates(CredentialState robust, CredentialState discord, CredentialState steam)
        {
            var wasSs14Expired = Ss14Expired;

            RobustState = robust;
            DiscordState = discord;
            SteamState = steam;

            if (wasSs14Expired != Ss14Expired)
                OnPropertyChanged(nameof(Ss14Expired));
        }

        /// <summary>
        ///    Updates the status of this account and notifies the UI if it changed.
        /// </summary>
        public void SetStatus(AccountLoginStatus status)
        {
            if (_status == status)
                return;

            _status = status;
            Log.Debug("Login {Account} is now {Status}", LoginInfo, status);
            OnPropertyChanged(nameof(Status));
        }

        /// <summary>
        ///    Whether a status check is in flight right now. Lets the UI distinguish "we are asking the
        /// </summary>
        public void SetRefreshing(bool refreshing)
        {
            if (_refreshing == refreshing)
                return;

            _refreshing = refreshing;
            OnPropertyChanged(nameof(IsRefreshing));
        }

        /// <summary>
        ///   Updates the last-check timestamp to now. This is called after a check completes, even if it failed.
        /// </summary>
        public void MarkChecked() => LastCheckUtc = DateTime.UtcNow;

        /// <summary>
        ///   Updates the username of this account and notifies the UI if it changed.
        /// </summary>
        public void SetUsername(string username)
        {
            if (string.Equals(LoginInfo.Username, username, StringComparison.Ordinal))
                return;

            LoginInfo.Username = username;
            OnPropertyChanged(nameof(Username));
        }

        /// <summary>
        ///  Raises a property change notification for the username. This is used when the username is changed externally, such as when the server updates it.
        /// </summary>
        public void RaiseUsernameChanged() => OnPropertyChanged(nameof(Username));
    }
}
