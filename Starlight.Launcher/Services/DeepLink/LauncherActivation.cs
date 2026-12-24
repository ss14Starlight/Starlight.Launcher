using System.Text.Json.Serialization;

namespace Starlight.Launcher.Services.DeepLink;

public enum LauncherActivationKind
{
    Ping,
    Connect,
    DiscordAuth,
    SteamAuth,
    RedialWait,

    /// <summary>
    /// Payload is the version of the sender. Answered with <see cref="LauncherTakeOverReply"/>.
    /// </summary>
    AnnounceVersion,
}

public sealed record LauncherActivationMessage(LauncherActivationKind Kind, string? Payload = null, string? Reason = null)
{
    [JsonIgnore]
    public bool Internal { get; init; }

    public static LauncherActivationMessage Ping() => new(LauncherActivationKind.Ping);
    public static LauncherActivationMessage RedialWait() => new(LauncherActivationKind.RedialWait);
    public static LauncherActivationMessage AnnounceVersion(string version) => new(LauncherActivationKind.AnnounceVersion, version);
    public static LauncherActivationMessage Connect(Uri uri, string? reason = null) => new(LauncherActivationKind.Connect, uri.ToString(), reason);
    public static LauncherActivationMessage DiscordAuth(Uri uri) => new(LauncherActivationKind.DiscordAuth, uri.ToString());
    public static LauncherActivationMessage SteamAuth(Uri uri) => new(LauncherActivationKind.SteamAuth, uri.ToString());

    public string ToLogString() => $"{Kind} payload={RedactPayload(Kind, Payload)} reason={Reason}";

    public static string? RedactPayload(LauncherActivationKind kind, string? payload)
    {
        if (payload is null || kind is not (LauncherActivationKind.DiscordAuth or LauncherActivationKind.SteamAuth))
            return payload;

        return Uri.TryCreate(payload, UriKind.Absolute, out var uri)
            ? uri.GetLeftPart(UriPartial.Path) + (string.IsNullOrEmpty(uri.Query) ? "" : "?<redacted>")
            : "<redacted>";
    }
}

/// <summary>
/// Answer of a running launcher to a newer one that has just been started.
/// </summary>
public sealed record LauncherTakeOverReply(bool Yield, int ProcessId);

public static class LauncherUriRouter
{
    public static LauncherActivationMessage Classify(Uri uri)
    {
        if (!uri.Scheme.Equals(ProtocolRegistration.Scheme, StringComparison.OrdinalIgnoreCase)
            || !uri.Host.Equals("auth", StringComparison.OrdinalIgnoreCase))
            return LauncherActivationMessage.Connect(uri);

        var provider = uri.Segments
            .Select(s => s.Trim('/'))
            .FirstOrDefault(s => !string.IsNullOrEmpty(s));

        return provider?.ToLowerInvariant() switch
        {
            "steam" => LauncherActivationMessage.SteamAuth(uri),
            "discord" or null => LauncherActivationMessage.DiscordAuth(uri),
            _ => LauncherActivationMessage.Connect(uri),
        };
    }
}
