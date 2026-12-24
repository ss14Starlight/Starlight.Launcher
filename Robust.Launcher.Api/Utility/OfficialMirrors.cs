using System;

namespace Robust.Launcher.Api.Utility;

/// <summary>
/// Fallback addresses of the official Space Station 14 services, for players whose provider blocks the main ones.
/// </summary>
public static class OfficialMirrors
{
    private static readonly UrlFallbackSetStats _infraRoute = new(2);
    private static readonly UrlFallbackSetStats _cdnRoute = new(2);

    private static readonly UrlFallbackSet _auth =
        new(["https://auth.spacestation14.com/", "https://auth.fallback.spacestation14.com/"], _infraRoute);

    private static readonly UrlFallbackSet _account =
        new(["https://account.spacestation14.com/", "https://account.fallback.spacestation14.com/"], _infraRoute);

    private static readonly UrlFallbackSet[] _services =
    [
        _auth,
        new(["https://hub.spacestation14.com/", "https://hub.fallback.spacestation14.com/"], _infraRoute),
        new(["https://robust-builds.cdn.spacestation14.com/", "https://robust-builds.fallback.cdn.spacestation14.com/"], _cdnRoute),
    ];

    /// <summary>
    /// Page for resetting a password. Launcher never requests it, browser just gets the route that works.
    /// </summary>
    public static string ForgotPasswordUrl => (_account + "Identity/Account/ForgotPassword").GetPreferredUrl();

    public static string ResendConfirmationUrl => (_account + "Identity/Account/ResendEmailConfirmation").GetPreferredUrl();

    public static bool IsOfficialAuth(string? url) => url != null && IsPrimaryOf(_auth, url);

    /// <summary>
    /// Adds the fallback address if <paramref name="url"/> is an official service. Any other url is used alone.
    /// </summary>
    public static UrlFallbackSet For(string url)
    {
        foreach (var service in _services)
        {
            if (IsPrimaryOf(service, url))
                return service;
        }

        return new UrlFallbackSet(url);
    }

    public static UrlFallbackSet For(Uri url) => For(url.ToString());

    private static bool IsPrimaryOf(UrlFallbackSet service, string url)
        => string.Equals(url.TrimEnd('/'), service.Urls[0].TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
}
