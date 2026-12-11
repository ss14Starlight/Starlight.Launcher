using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Models.Data;
using Serilog;
using Starlight.Launcher.WebUI.Models.Auth;
using Starlight.Launcher.WebUI.Models.DiscordAuthService;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Web;

namespace Starlight.Launcher.Services.Auth;

/// <summary>
///     Shared browser-handoff login flow for the Starlight OAuth providers.
/// </summary>
public abstract class StarlightOAuthService(StarlightAuthApi api, LoginManager loginManager)
{
    private static readonly TimeSpan _flowTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _claimInterval = TimeSpan.FromSeconds(2);

    private readonly ConcurrentDictionary<string, TaskCompletionSource<HandoffResult>> _pending = new();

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
        {
            throw Error(moderation.Reason
                ?? $"Your {DisplayName} username can't be used. Please set a normal name and try again.");
        }

        var info = new LoginInfo
        {
            UserId = user.UserId,
            Username = moderation.Username,
        };

        ApplyTokens(info, handoff);

        loginManager.AddFreshLogin(info);
        loginManager.ActiveAccountId = info.UserId;

        return loginManager.ActiveAccount
            ?? throw Error("The account was signed in but could not be selected.");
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
            throw Error($"This {DisplayName} account is linked to a different player on the server.");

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
        var tcs = new TaskCompletionSource<HandoffResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[state] = tcs;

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
                throw Error("Unable to open the browser to log in.");
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeoutCts.CancelAfter(_flowTimeout);

            HandoffResult handoff;
            await using (timeoutCts.Token.Register(() => tcs.TrySetCanceled(timeoutCts.Token)))
            {
                // the deep link is the fast path; polling covers a protocol handler or ipc pipe that never delivers it
                var claiming = ClaimUntilDoneAsync(verifier, tcs, timeoutCts.Token);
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

    private async Task ClaimUntilDoneAsync(string verifier, TaskCompletionSource<HandoffResult> tcs, CancellationToken cancel)
    {
        try
        {
            while (!tcs.Task.IsCompleted)
            {
                await Task.Delay(_claimInterval, cancel);

                var (handoff, error) = await Api.ClaimHandoffAsync(IsSteam, verifier, cancel);
                if (error != null)
                    _ = tcs.TrySetException(Error(error));
                else if (handoff != null && tcs.TrySetResult(handoff))
                    Log.Information("{Provider} login picked up from the server instead of the deep link", DisplayName);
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

    public void HandleDeepLink(Uri uri)
    {
        if (!IsForThisProvider(uri))
            return;

        var query = HttpUtility.ParseQueryString(uri.Query);
        var state = query["state"];

        if (string.IsNullOrEmpty(state) || !_pending.TryRemove(state, out var tcs))
        {
            Log.Warning("{Provider} deep link with an unknown state", DisplayName);
            return;
        }

        var error = query["error"];
        if (!string.IsNullOrEmpty(error))
        {
            _ = tcs.TrySetException(Error(MapError(error)));
            return;
        }

        var token = query["token"];
        if (string.IsNullOrEmpty(token))
        {
            _ = tcs.TrySetException(Error("No token in the response."));
            return;
        }

        var expiry = HandoffResult.ParseExpiry(query["expires"], query["expires_in"]);
        if (expiry == null)
        {
            Log.Debug(
                "{Provider} handoff did not include an expiry; assuming {Lifetime} until the first refresh",
                DisplayName, HandoffResult.AssumedLifetime);
        }

        _ = tcs.TrySetResult(new HandoffResult(token, query["refresh"], query["session"], expiry));
    }

    private string MapError(string error) => error switch
    {
        "link_required" =>
            $"Your {DisplayName} account isn't linked to your player. Link it on the website and try again.",
        _ => $"Unable to log in via {DisplayName}.",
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
}
