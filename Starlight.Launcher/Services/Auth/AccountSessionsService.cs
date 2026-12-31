using System.Net;
using System.Text.Json;
using Serilog;
using Starlight.Launcher.UI.Models.Auth;
using Starlight.Launcher.UI.Models.Friends;

namespace Starlight.Launcher.Services.Auth;

public sealed class AccountSessionsService(StarlightBackend backend, LoginManager logins)
{
    private const string Path = "api/sessions";

    public async Task<AccountSessionsResult> GetAsync(LoggedInAccount account, CancellationToken cancel)
    {
        var (status, response) = await backend.SendAsync(account, HttpMethod.Get, Path, null, cancel);
        using (response)
        {
            if (response is not { IsSuccessStatusCode: true })
                return new(ToStatus(status, response));

            try
            {
                var body = await response.Content.ReadFromJsonAsync<SessionsResponse>(cancel);
                return body?.Sessions is { } sessions
                    ? new(AccountSessionsStatus.Success, sessions)
                    : new(AccountSessionsStatus.Unavailable);
            }
            catch (Exception e) when (e is JsonException or HttpRequestException or IOException)
            {
                Log.Warning(e, "Could not read the session list");
                return new(AccountSessionsStatus.Unavailable);
            }
        }
    }

    public async Task<AccountSessionsStatus> RevokeAsync(LoggedInAccount account, string sessionId, CancellationToken cancel)
    {
        var (status, response) = await backend.SendAsync(
            account, HttpMethod.Delete, $"{Path}/{Uri.EscapeDataString(sessionId)}", null, cancel);

        using (response)
        {
            if (response is not ({ IsSuccessStatusCode: true } or { StatusCode: HttpStatusCode.NotFound }))
                return ToStatus(status, response);
        }

        await logins.ForgetSessionAsync(account, sessionId);
        return AccountSessionsStatus.Success;
    }

    public async Task<AccountSessionsStatus> RevokeAllAsync(LoggedInAccount account, CancellationToken cancel)
    {
        var (status, response) = await backend.SendAsync(account, HttpMethod.Delete, Path, null, cancel);
        using (response)
        {
            if (response is not { IsSuccessStatusCode: true })
                return ToStatus(status, response);
        }

        logins.RemoveLogin(account.UserId);
        return AccountSessionsStatus.Success;
    }

    private static AccountSessionsStatus ToStatus(FriendsStatus status, HttpResponseMessage? response)
    {
        if (response is not null)
            Log.Warning("Session request was refused with {Status}", response.StatusCode);

        return status switch
        {
            FriendsStatus.NotLinked => AccountSessionsStatus.NotLinked,
            FriendsStatus.Unauthorized => AccountSessionsStatus.Unauthorized,
            _ => AccountSessionsStatus.Unavailable,
        };
    }

    private sealed record SessionsResponse(AccountSession[]? Sessions);
}
