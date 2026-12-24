using Robust.Launcher.Api.Api;
using Starlight.Launcher.UI.Localization;

namespace Starlight.Launcher.UI.Components.Atoms.Auth;

internal static class AuthErrorText
{
    /// <summary>
    ///     Joins errors of <see cref="AuthApi"/> for display. Errors sent by the server are shown as they are.
    /// </summary>
    public static string AuthErrors(this ILocalizationManager localization, IEnumerable<string> errors)
        => string.Join("\n", errors.Select(e => e switch
        {
            AuthApi.ConnectionError => localization["auth-menu-server-unreachable-error"],
            AuthApi.UnknownError => localization["auth-menu-server-unknown-error"],
            AuthApi.InvalidResponseError => localization["auth-menu-server-invalid-response-error"],
            _ => e,
        }));
}
