using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Starlight.Launcher.UI.Models.Settings;

/// <summary>
/// Proxy address as typed by the user: <c>[scheme://][user:password@]host:port</c>, HTTP when there is no scheme.
/// </summary>
public sealed partial record ProxyAddress(Uri Uri, string Username, string Password)
{
    private static readonly string[] _schemes = ["http", "https", "socks4", "socks4a", "socks5"];

    public string Text => $"{Uri.Scheme}://{Uri.Host}:{Uri.Port}";

    public static bool TryParse(string? text, [NotNullWhen(true)] out ProxyAddress? address)
    {
        address = null;
        text = text?.Trim();
        if (string.IsNullOrEmpty(text))
            return false;

        if (!text.Contains("://", StringComparison.Ordinal))
            text = "http://" + text;

        if (!Uri.TryCreate(text, UriKind.Absolute, out var parsed)
            || parsed.Host.Length == 0
            || parsed.Port <= 0
            || !PortRegex().IsMatch(text)
            || parsed.PathAndQuery is not ("" or "/")
            || parsed.Fragment.Length > 0)
        {
            return false;
        }

        var scheme = parsed.Scheme == "socks5h" ? "socks5" : parsed.Scheme;
        if (!_schemes.Contains(scheme))
            return false;

        var userInfo = parsed.UserInfo.Split(':', 2);
        address = new ProxyAddress(
            new Uri($"{scheme}://{parsed.Host}:{parsed.Port}"),
            Uri.UnescapeDataString(userInfo[0]),
            userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "");
        return true;
    }

    [GeneratedRegex(@":\d+/?$")]
    private static partial Regex PortRegex();
}
