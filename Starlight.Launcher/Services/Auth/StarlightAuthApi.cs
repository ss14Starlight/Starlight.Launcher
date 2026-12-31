using Robust.Launcher.Api.Api;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Models.Data;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.BugReport;
using Starlight.Launcher.UI.Models.DiscordAuthService;
using Starlight.Launcher.UI.Models.NullLink;
using Starlight.Launcher.UI.Models.SteamAuthService;
using System.Net;
using System.Net.Http.Headers;

namespace Starlight.Launcher.Services.Auth;

/// <summary>
///     What happened when we asked the auth server about a token.
/// </summary>
public enum TokenCheckOutcome
{
    /// <summary>The server answered and the token is good.</summary>
    Valid,

    /// <summary>The server answered and the token is dead (expired, revoked, reuse detected).</summary>
    Invalid,

    /// <summary>We could not get an answer. The token may well still be fine.</summary>
    Unavailable
}

/// <summary>
///    The result of a token refresh attempt.
/// </summary>
public sealed record TokenRefreshResult(TokenCheckOutcome Outcome, StarlightRefreshResult? Tokens)
{
    public static readonly TokenRefreshResult Invalid = new(TokenCheckOutcome.Invalid, null);
    public static readonly TokenRefreshResult Unavailable = new(TokenCheckOutcome.Unavailable, null);
}

public sealed class StarlightAuthApi(HttpClient http, SettingsService settings, AuthApi ss14Auth, ILocalizationManager loc)
{
    /// <summary>
    ///     Cap on how long a single auth call may take. The shared <see cref="HttpClient"/> defaults to
    ///     100 seconds, which is long enough for the UI to look frozen.
    /// </summary>
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(15);

    private static readonly string _platform =
        OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : "Linux";

    /// <summary>
    ///     Read live so that changing the API URL in settings takes effect without a restart,
    ///     and so we do not capture a URL before settings finished loading.
    /// </summary>
    public Uri ApiUrl => new(settings.GetSettings().StarlightAPIUrl);

    /// <summary>
    ///    Builds a URL to hand the user off to the launcher login page for the given provider.
    ///    <c>claim=true</c> asks the server to keep tokens out of the deep link.
    /// </summary>
    public string BuildLauncherLoginUrl(bool steam, string state)
        => new Uri(ApiUrl, $"api/{(steam ? "steam" : "discord")}-auth/launcher-login?state={Uri.EscapeDataString(state)}&claim=true&platform={_platform}").ToString();

    /// <summary>
    ///    Asks the auth server whether the browser login started with <paramref name="verifier"/> has finished.
    ///    Returns nothing while it is still pending or the server could not be reached, so the caller keeps polling.
    /// </summary>
    public async Task<(HandoffResult? Handoff, string? Error)> ClaimHandoffAsync(bool steam, string verifier, CancellationToken cancel)
    {
        try
        {
            using var timeout = Linked(cancel);
            using var resp = await http.PostAsync(
                new Uri(ApiUrl, $"api/{(steam ? "steam" : "discord")}-auth/claim"),
                JsonContent.Create(new { verifier }),
                timeout.Token);

            if (resp.StatusCode != HttpStatusCode.OK)
            {
                if (resp.StatusCode != HttpStatusCode.NoContent)
                    Log.Debug("Handoff claim answered {Status}", resp.StatusCode);

                return (null, null);
            }

            var claim = await resp.Content.ReadFromJsonAsync<HandoffClaim>(cancellationToken: timeout.Token);
            if (!string.IsNullOrWhiteSpace(claim?.Error))
                return (null, claim.Error);

            return string.IsNullOrEmpty(claim?.Token)
                ? (null, null)
                : (new HandoffResult(claim.Token, claim.Refresh, claim.Session, null), null);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Debug(e, "Could not poll the auth server for the login handoff");
            return (null, null);
        }
    }

    private sealed record HandoffClaim(string? Token, string? Refresh, string? Session, string? Error);

    public async Task<string?> CreateSs14ChallengeAsync(CancellationToken cancel)
    {
        try
        {
            using var timeout = Linked(cancel);
            using var resp = await http.PostAsync(new Uri(ApiUrl, "api/auth/ss14-challenge"), null, timeout.Token);
            if (!resp.IsSuccessStatusCode)
            {
                Log.Warning("SS14 challenge request failed with {Status}", resp.StatusCode);
                return null;
            }

            return (await resp.Content.ReadFromJsonAsync<Ss14Challenge>(cancellationToken: timeout.Token))?.Hash;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Could not reach the auth server for an SS14 challenge");
            return null;
        }
    }

    public async Task<Ss14Proof?> ProveSs14Async(LoginInfo info, CancellationToken cancel)
    {
        if (info.Token is not { } token || string.IsNullOrWhiteSpace(token.Token) || token.IsTimeExpired())
            return null;

        if ((info.AuthServerUrl ?? settings.GetSettings().SelectedAuthServer) is not { } authServer)
            return null;

        if (await CreateSs14ChallengeAsync(cancel) is not { } hash)
            return null;

        try
        {
            return await ss14Auth.JoinSessionAsync(token.Token, hash, OfficialMirrors.For(authServer))
                ? new Ss14Proof(info.UserId, hash)
                : null;
        }
        catch (AuthApiException e)
        {
            Log.Warning(e, "Could not join the SS14 challenge for {Login}", info);
            return null;
        }
    }

    public async Task<string?> RegisterAttachAsync(string state, string? token, Ss14Proof? ss14, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ApiUrl, "api/auth/attach"))
        {
            Content = JsonContent.Create(new { state, ss14 }),
        };
        if (token != null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await SendLinkRequestAsync(request, cancel);
    }

    public async Task<string?> LinkSs14Async(string token, Ss14Proof ss14, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ApiUrl, "api/auth/link-ss14"))
        {
            Content = JsonContent.Create(ss14),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await SendLinkRequestAsync(request, cancel);
    }

    private async Task<string?> SendLinkRequestAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        try
        {
            using var timeout = Linked(cancel);
            using var resp = await http.SendAsync(request, timeout.Token);
            if (resp.IsSuccessStatusCode)
                return null;

            var body = await resp.Content.ReadAsStringAsync(timeout.Token);
            Log.Warning("{Path} failed with {Status}: {Body}", request.RequestUri?.AbsolutePath, resp.StatusCode, body);
            return string.IsNullOrWhiteSpace(body) || body.TrimStart().StartsWith('{')
                ? loc.GetString("auth-menu-link-refused-error", ("status", (int)resp.StatusCode))
                : body;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Could not reach the auth server for {Path}", request.RequestUri?.AbsolutePath);
            return loc["auth-menu-attach-connect-fail"];
        }
    }

    /// <summary>
    ///    Asks the auth server for the user ID and username associated with a Discord token.
    /// </summary>
    public async Task<DiscordUserResponse> GetDiscordUserAsync(string discordToken, CancellationToken cancel)
    {
        using var timeout = Linked(cancel);

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(ApiUrl, "api/discord-auth/find-user"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", discordToken);

        using var resp = await http.SendAsync(request, timeout.Token);

        if (!resp.IsSuccessStatusCode)
        {
            var body = await resp.Content.ReadAsStringAsync(timeout.Token);
            Log.Warning("Discord find-user failed with {Status}: {Body}", resp.StatusCode, body);
            throw new DiscordAuthException(
                loc.GetString("auth-menu-oauth-user-error", ("provider", "Discord"), ("status", (int)resp.StatusCode)));
        }

        return await resp.Content.ReadFromJsonAsync<DiscordUserResponse>(cancellationToken: timeout.Token)
            ?? throw new DiscordAuthException(loc["auth-menu-server-invalid-response-error"]);
    }

    /// <summary>
    ///    Asks the auth server for the user ID and username associated with a Steam token.
    /// </summary>
    public async Task<SteamUserResponse> GetSteamUserAsync(string steamToken, CancellationToken cancel)
    {
        using var timeout = Linked(cancel);

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(ApiUrl, "api/steam-auth/find-user"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", steamToken);

        using var resp = await http.SendAsync(request, timeout.Token);

        if (!resp.IsSuccessStatusCode)
        {
            var body = await resp.Content.ReadAsStringAsync(timeout.Token);
            Log.Warning("Steam find-user failed with {Status}: {Body}", resp.StatusCode, body);
            throw new SteamAuthException(
                loc.GetString("auth-menu-oauth-user-error", ("provider", "Steam"), ("status", (int)resp.StatusCode)));
        }

        return await resp.Content.ReadFromJsonAsync<SteamUserResponse>(cancellationToken: timeout.Token)
            ?? throw new SteamAuthException(loc["auth-menu-server-invalid-response-error"]);
    }

    /// <summary>
    ///    Asks the auth server whether a Discord token is still usable.
    /// </summary>
    public Task<TokenCheckOutcome> ValidateDiscordTokenAsync(string discordToken, CancellationToken cancel = default)
        => ValidateAsync("api/discord-auth/validate", discordToken, cancel);

    /// <summary>
    ///    Asks the auth server whether a Steam token is still usable.
    /// </summary>
    public Task<TokenCheckOutcome> ValidateSteamTokenAsync(string steamToken, CancellationToken cancel = default)
        => ValidateAsync("api/steam-auth/validate", steamToken, cancel);

    /// <summary>
    ///     Asks the auth server whether an access token is still usable.
    /// </summary>
    private async Task<TokenCheckOutcome> ValidateAsync(string path, string token, CancellationToken cancel)
    {
        try
        {
            using var timeout = Linked(cancel);

            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(ApiUrl, path));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var resp = await http.SendAsync(request, timeout.Token);

            if (resp.IsSuccessStatusCode)
                return TokenCheckOutcome.Valid;

            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return TokenCheckOutcome.Invalid;

            Log.Warning("Unexpected status {Status} from {Path}; treating token as unverified", resp.StatusCode, path);
            return TokenCheckOutcome.Unavailable;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Could not reach {Path} to validate a token", path);
            return TokenCheckOutcome.Unavailable;
        }
    }

    /// <summary>
    ///     Asks the backend for the NullLink profile of the token's owner.
    ///     Returns <see cref="TokenCheckOutcome.Invalid"/> when the token was rejected.
    /// </summary>
    public async Task<(TokenCheckOutcome Outcome, NullLinkProfile? Profile)> GetProfileAsync(string token, CancellationToken cancel = default)
    {
        try
        {
            using var timeout = Linked(cancel);

            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(ApiUrl, "api/profile"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var resp = await http.SendAsync(request, timeout.Token);

            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return (TokenCheckOutcome.Invalid, null);

            if (!resp.IsSuccessStatusCode)
            {
                Log.Warning("Profile request failed with {Status}", resp.StatusCode);
                return (TokenCheckOutcome.Unavailable, null);
            }

            var profile = await resp.Content.ReadFromJsonAsync<NullLinkProfile>(cancellationToken: timeout.Token);
            return profile is null ? (TokenCheckOutcome.Unavailable, null) : (TokenCheckOutcome.Valid, profile);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Could not reach the backend to load a profile");
            return (TokenCheckOutcome.Unavailable, null);
        }
    }

    public async Task<BugReportTargets?> GetBugReportTargetsAsync(CancellationToken cancel = default)
    {
        try
        {
            using var timeout = Linked(cancel);
            return await http.GetFromJsonAsync<BugReportTargets>(new Uri(ApiUrl, "api/bugreport/targets"), timeout.Token);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Could not load bug report targets");
            return null;
        }
    }

    public async Task<(TokenCheckOutcome Outcome, BugReportResult Result)> SendBugReportAsync(
        string token, StarlightBugReportRequest report, CancellationToken cancel = default)
    {
        try
        {
            using var timeout = Linked(cancel);

            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(ApiUrl, "api/bugreport"))
            {
                Content = JsonContent.Create(report),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var resp = await http.SendAsync(request, timeout.Token);

            if (resp.IsSuccessStatusCode)
                return (TokenCheckOutcome.Valid, new BugReportResult(BugReportStatus.Sent));

            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return (TokenCheckOutcome.Invalid, new BugReportResult(BugReportStatus.Unauthorized));

            var error = await ReadErrorAsync(resp, timeout.Token);

            if (resp.StatusCode == HttpStatusCode.TooManyRequests)
                return (TokenCheckOutcome.Valid, new BugReportResult(BugReportStatus.RateLimited, resp.Headers.RetryAfter?.Delta, error));

            if (resp.StatusCode == HttpStatusCode.BadRequest)
                return (TokenCheckOutcome.Valid, new BugReportResult(BugReportStatus.Invalid, Error: error));

            Log.Warning("Bug report failed with {Status} ({Error})", resp.StatusCode, error);
            return (TokenCheckOutcome.Unavailable, new BugReportResult(BugReportStatus.Unavailable, Error: error));
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Could not reach the backend to send a bug report");
            return (TokenCheckOutcome.Unavailable, new BugReportResult(BugReportStatus.Unavailable));
        }
    }

    private static async Task<string?> ReadErrorAsync(HttpResponseMessage resp, CancellationToken cancel)
    {
        try
        {
            return (await resp.Content.ReadFromJsonAsync<StarlightApiError>(cancellationToken: cancel))?.Error;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    ///     Exchanges a refresh token for a new token pair.
    /// </summary>
    public async Task<TokenRefreshResult> RefreshTokenAsync(string sessionId, string refreshToken)
    {
        try
        {
            using var timeout = Linked(CancellationToken.None);

            using var resp = await http.PostAsJsonAsync(
                new Uri(ApiUrl, "api/token/refresh"), new { sessionId, refreshToken, platform = _platform }, timeout.Token);

            // Expired / revoked / reuse detected -> the user genuinely has to log in again.
            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest)
            {
                Log.Information("Refresh for session {Session} rejected with {Status}", sessionId, resp.StatusCode);
                return TokenRefreshResult.Invalid;
            }

            if (!resp.IsSuccessStatusCode)
            {
                // 5xx, rate limits, proxies... the session is probably fine, just try again later.
                Log.Warning("Refresh for session {Session} failed with {Status}", sessionId, resp.StatusCode);
                return TokenRefreshResult.Unavailable;
            }

            var tokens = await resp.Content.ReadFromJsonAsync<StarlightRefreshResult>(cancellationToken: timeout.Token);
            if (tokens is null || string.IsNullOrWhiteSpace(tokens.AccessToken))
            {
                Log.Warning("Refresh for session {Session} returned an empty body", sessionId);
                return TokenRefreshResult.Unavailable;
            }

            return new TokenRefreshResult(TokenCheckOutcome.Valid, tokens);
        }
        catch (Exception e)
        {
            Log.Warning(e, "Could not reach the auth server to refresh session {Session}", sessionId);
            return TokenRefreshResult.Unavailable;
        }
    }

    public async Task RevokeSessionAsync(string sessionId, string refreshToken)
    {
        try
        {
            using var timeout = Linked(CancellationToken.None);

            using var resp = await http.PostAsJsonAsync(
                new Uri(ApiUrl, "api/token/revoke"), new { sessionId, refreshToken }, timeout.Token);

            if (!resp.IsSuccessStatusCode)
                Log.Warning("Revoking session {Session} failed with {Status}", sessionId, resp.StatusCode);
        }
        catch (Exception e)
        {
            Log.Warning(e, "Could not reach the auth server to revoke session {Session}", sessionId);
        }
    }

    private static CancellationTokenSource Linked(CancellationToken cancel)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        cts.CancelAfter(_requestTimeout);
        return cts;
    }
}

public sealed record StarlightRefreshResult(
    string AccessToken, DateTime AccessExpiresUtc, string RefreshToken, string SessionId)
{
    /// <summary>
    ///     The access token expiry as an unambiguous instant.
    /// </summary>
    public DateTimeOffset AccessExpires => AccessExpiresUtc.Kind switch
    {
        DateTimeKind.Utc => new DateTimeOffset(AccessExpiresUtc),
        DateTimeKind.Local => new DateTimeOffset(AccessExpiresUtc).ToUniversalTime(),
        _ => new DateTimeOffset(DateTime.SpecifyKind(AccessExpiresUtc, DateTimeKind.Utc))
    };
}

/// <summary>
///    The user ID and username associated with a Discord token.
/// </summary>
public sealed record DiscordUserResponse(Guid UserId, string Username);

/// <summary>
///     The user ID and username associated with a Steam token.
/// </summary>
public sealed record SteamUserResponse(Guid UserId, string Username);

public sealed record StarlightBugReportRequest(string Target, string? Project, string Title, string Description, Dictionary<string, string> Metadata);

public sealed record StarlightApiError(string? Error);

public sealed record Ss14Proof(Guid UserId, string Hash);

public sealed record Ss14Challenge(string Hash);
