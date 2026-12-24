using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Models.Data;
using Serilog;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Auth;
using Starlight.Launcher.UI.Models.DiscordAuthService;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Web;

namespace Starlight.Launcher.Services.Auth;

/// <summary>
///     Shared browser-handoff login flow for the Starlight OAuth providers.
/// </summary>
public abstract class StarlightOAuthService(StarlightAuthApi api, LoginManager loginManager, ILocalizationManager loc)
{
    private static readonly TimeSpan _flowTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _claimInterval = TimeSpan.FromSeconds(2);

    private readonly ConcurrentDictionary<string, PendingLogin> _pending = new();

    protected StarlightAuthApi Api { get; } = api;

    /// <summary>Whether this provider occupies the Steam token slot on <see cref="LoginInfo"/>.</summary>
    protected abstract bool IsSteam { get; }

    /// <summary>The provider segment used in <c>starlight://auth/&lt;provider&gt;</c> deep links.</summary>
    protected abstract string ProviderSlug { get; }

    /// <summary>Human-readable provider name, used in error messages.</summary>
    protected abstract string DisplayName { get; }

    protected abstract Exception Error(string message);

    protected abstract Task<(Guid UserId, string Username)> GetUserAsync(string token, CancellationToken cancel);

    public async Task<LoggedInAccount> LoginAsync(CancellationToken cancel = default)
    {
        var (handoff, user) = await AuthorizeAsync(cancel);

        var moderation = UsernameModerator.Moderate(user.Username);
        if (!moderation.IsUsable)
            throw Error(loc.GetString(moderation.ReasonKey!, ("min", UsernameModerator.MinLength)));

        var info = new LoginInfo
        {
            UserId = user.UserId,
            Username = moderation.Username,
        };

        ApplyTokens(info, handoff);

        loginManager.AddFreshLogin(info);
        loginManager.ActiveAccountId = info.UserId;

        return loginManager.ActiveAccount
            ?? throw Error(loc["auth-menu-oauth-not-selected-error"]);
    }

    public async Task AttachToAccountAsync(LoggedInAccount account, CancellationToken cancel = default)
    {
        var otherToken = (IsSteam ? account.LoginInfo.DiscordToken : account.LoginInfo.SteamToken)?.Token;

        var (handoff, user) = await AuthorizeAsync(cancel, async state =>
        {
            var ss14 = await Api.ProveSs14Async(account.LoginInfo, cancel);
            if (ss14 == null && account.LoginInfo.Token != null)
                Log.Warning("Could not prove the SS14 login of {Account}; falling back to its Starlight login", account.LoginInfo);

            if (ss14 == null && otherToken == null)
                return;

            if (await Api.RegisterAttachAsync(state, ss14 == null ? otherToken : null, ss14, cancel) is { } error)
                throw Error(error);
        });

        if (user.UserId != account.UserId)
            throw Error(loc.GetString("auth-menu-oauth-other-player-error", ("provider", DisplayName)));

        var info = new LoginInfo
        {
            UserId = account.UserId,
            // the server's name for the player: the SS14 name for an SS14 account, whichever login it came through
            Username = string.IsNullOrWhiteSpace(user.Username) ? account.LoginInfo.Username : user.Username,
            Token = account.LoginInfo.Token,
            AuthServerUrl = account.LoginInfo.AuthServerUrl,
        };

        ApplyTokens(info, handoff);

        loginManager.AddFreshLogin(info);
        loginManager.ActiveAccountId = info.UserId;
    }

    private async Task<(HandoffResult Handoff, (Guid UserId, string Username) User)> AuthorizeAsync(
        CancellationToken cancel, Func<string, Task>? beforeBrowser = null)
    {
        var (verifier, state) = GenerateState();
        var pending = new PendingLogin();
        var tcs = pending.Result;
        _pending[state] = pending;

        try
        {
            if (beforeBrowser != null)
                await beforeBrowser(state);

            try
            {
                _ = Process.Start(new ProcessStartInfo
                {
                    FileName = Api.BuildLauncherLoginUrl(IsSteam, state),
                    UseShellExecute = true
                });
            }
            catch (Exception e)
            {
                Log.Warning(e, "Could not open a browser for the {Provider} login", DisplayName);
                throw Error(loc["auth-menu-oauth-browser-error"]);
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeoutCts.CancelAfter(_flowTimeout);

            HandoffResult handoff;
            await using (timeoutCts.Token.Register(() => tcs.TrySetCanceled(timeoutCts.Token)))
            {
                // deep link only speeds this up; polling covers a protocol handler or ipc pipe that never delivers it
                var claiming = ClaimUntilDoneAsync(verifier, pending, timeoutCts.Token);
                try
                {
                    handoff = await tcs.Task;
                }
                finally
                {
                    await timeoutCts.CancelAsync();
                    await claiming;
                }
            }

            var user = await GetUserAsync(handoff.Token, cancel);
            return (handoff, user);
        }
        finally
        {
            _ = _pending.TryRemove(state, out _);
        }
    }

    private async Task ClaimUntilDoneAsync(string verifier, PendingLogin pending, CancellationToken cancel)
    {
        try
        {
            while (!pending.Result.Task.IsCompleted)
            {
                _ = await pending.ClaimNow.WaitAsync(_claimInterval, cancel);

                var (handoff, error) = await Api.ClaimHandoffAsync(IsSteam, verifier, cancel);
                if (error != null)
                    _ = pending.Result.TrySetException(Error(error));
                else if (handoff != null)
                    _ = pending.Result.TrySetResult(handoff);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    protected void ApplyTokens(LoginInfo info, HandoffResult handoff)
    {
        var token = new LoginToken
        {
            Token = handoff.Token,
            ExpireTime = handoff.EffectiveExpiry,
            IssuedTime = DateTimeOffset.UtcNow,
        };

        if (IsSteam)
        {
            info.SteamToken = token;
            info.SteamRefreshToken = handoff.RefreshToken;
            info.SteamSessionId = handoff.SessionId;
        }
        else
        {
            info.DiscordToken = token;
            info.DiscordRefreshToken = handoff.RefreshToken;
            info.DiscordSessionId = handoff.SessionId;
        }
    }

    /// <summary>
    ///     Claims the login right away instead of waiting for the next poll.
    ///     Tokens are never read from the link: it is passed through process arguments, which other local users can see.
    /// </summary>
    public void HandleDeepLink(Uri uri)
    {
        if (!IsForThisProvider(uri))
            return;

        var query = HttpUtility.ParseQueryString(uri.Query);
        var state = query["state"];

        if (string.IsNullOrEmpty(state) || !_pending.TryGetValue(state, out var pending))
        {
            // normal when polling has claimed the login before the link arrived
            Log.Information("{Provider} deep link does not match a pending login", DisplayName);
            return;
        }

        var error = query["error"];
        if (!string.IsNullOrEmpty(error))
        {
            _ = pending.Result.TrySetException(Error(MapError(error)));
            return;
        }

        _ = pending.ClaimNow.Release();
    }

    private string MapError(string error) => error switch
    {
        "link_required" => loc.GetString("auth-menu-oauth-link-required-error", ("provider", DisplayName)),
        _ => loc.GetString("auth-menu-oauth-failed-error", ("provider", DisplayName)),
    };

    private bool IsForThisProvider(Uri uri)
    {
        if (!uri.Scheme.Equals("starlight", StringComparison.OrdinalIgnoreCase)
            || !uri.Host.Equals("auth", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var segment = uri.Segments
            .Select(s => s.Trim('/'))
            .FirstOrDefault(s => !string.IsNullOrEmpty(s))
            ?? "discord";

        return string.Equals(segment, ProviderSlug, StringComparison.OrdinalIgnoreCase);
    }

    private static (string Verifier, string State) GenerateState()
    {
        Span<byte> bytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(bytes);
        var verifier = Convert.ToHexString(bytes);
        var state = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(verifier)));
        return (verifier, state);
    }

    private sealed class PendingLogin
    {
        public TaskCompletionSource<HandoffResult> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public SemaphoreSlim ClaimNow { get; } = new(0);
    }
}
