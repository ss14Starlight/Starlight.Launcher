namespace Starlight.Launcher.UI.Models.Settings;

public sealed record RobustCdnConfig
{
    /// <summary>
    /// Public name of the CDN, used for display in the UI.
    /// </summary>
    public string Name { get; init; } = "";

    /// <summary>
    /// URLs of the CDN endpoints. The launcher will try them in order until one succeeds.
    /// </summary>
    public List<string> Urls { get; init; } = [];

    /// <summary>
    /// Public key used to verify the integrity of the content downloaded from this CDN.
    /// </summary>
    public string PublicKey { get; init; } = "";

    /// <summary>
    /// Determines if this CDN is enabled. If false, the launcher will not use this CDN.
    /// </summary>
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// Determines if this CDN is important for launcher features like discord oauth and others.
    /// If true, the launcher will show a warning when you trying to move priority away from this CDN, disable or remove it.
    /// </summary>
    /// <remarks>Computed from the key, a value stored in settings or in an imported file is ignored.</remarks>
    public bool Important => AppSettings.IsPrimaryCdnKey(PublicKey);
}
