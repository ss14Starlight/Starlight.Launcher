namespace Starlight.Launcher.UI.Models.Helpers;

/// <summary>
/// Validators for URL fields in settings. Each returns null when the value is valid, otherwise the error text.
/// </summary>
public static class UrlValidation
{
    public static string? HttpOrHttps(string value) => Validate(value, httpsOnly: false);

    /// <summary>
    /// For URLs whose content is trusted as-is (CDNs), where plain HTTP would allow tampering in transit.
    /// </summary>
    public static string? HttpsOnly(string value) => Validate(value, httpsOnly: true);

    /// <summary>
    /// Same as <see cref="HttpsOnly"/>, but allows plain HTTP to this machine for development.
    /// </summary>
    public static string? HttpsOrLoopback(string value)
    {
        if (HttpOrHttps(value) is { } error)
            return error;

        var uri = new Uri(value);
        return uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback
            ? null
            : "Only HTTPS allowed (HTTP only for localhost)";
    }

    private static string? Validate(string value, bool httpsOnly)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "URL is required";

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            return "Invalid URL";

        if (uri.Scheme == Uri.UriSchemeHttps || (!httpsOnly && uri.Scheme == Uri.UriSchemeHttp))
            return null;

        return httpsOnly ? "Only HTTPS allowed" : "Only HTTP/HTTPS allowed";
    }
}
