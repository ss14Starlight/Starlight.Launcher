namespace Starlight.Launcher.UI.Models.DiscordAuthService;

/// <summary>
///     What the auth server hands to the launcher after an OAuth login.
/// </summary>
public sealed record HandoffResult(string Token, string? RefreshToken, string? SessionId, DateTimeOffset? ExpiresUtc)
{
    /// <summary>
    ///     How long we assume an access token lives when the handoff did not say.
    /// </summary>
    public static readonly TimeSpan AssumedLifetime = TimeSpan.FromMinutes(15);

    public DateTimeOffset EffectiveExpiry => ExpiresUtc ?? (DateTimeOffset.UtcNow + AssumedLifetime);
}
