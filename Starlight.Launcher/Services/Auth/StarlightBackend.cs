using System.Net;
using System.Net.Http.Headers;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Models.Data;
using Serilog;
using Starlight.Launcher.UI.Models.Auth;
using Starlight.Launcher.UI.Models.Friends;

namespace Starlight.Launcher.Services.Auth;

public sealed class StarlightBackend(HttpClient http, StarlightAuthApi starlight, LoginManager logins)
{
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(15);

    public static bool HasToken(LoginInfo info) => PickToken(info) is not null;

    public async Task<(FriendsStatus Status, HttpResponseMessage? Response)> SendAsync(
        LoggedInAccount account,
        HttpMethod method,
        string path,
        object? body,
        CancellationToken cancel)
    {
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
}
