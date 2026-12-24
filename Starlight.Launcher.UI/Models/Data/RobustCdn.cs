using Robust.Launcher.Api.Utility;

namespace Starlight.Launcher.UI.Models.Data;

public sealed class RobustCdn(UrlFallbackSet baseUrl)
{
    /// <summary>
    /// Mirror URLs for this single CDN. Treated as interchangeable for
    /// availability (Happy Eyeballs) fallback - they must serve the same content.
    /// </summary>
    public UrlFallbackSet BaseUrl { get; } = baseUrl;

    /// <summary>
    /// Ed25519 public key (PKIX / PEM text) used to verify engine and module
    /// signatures served by this CDN. One key per CDN, shared across its mirrors
    /// since mirrors serve identical, identically-signed content.
    /// </summary>
    public required string PublicKey { get; init; }

    /// <summary>
    /// Display name from the user's CDN config.
    /// </summary>
    public string Name { get; init; } = "";

    /// <summary>
    /// Mirrors <see cref="Models.Settings.RobustCdnConfig.Important"/>: this CDN serves the Starlight engine builds.
    /// </summary>
    public bool Important { get; init; }

    public UrlFallbackSet BuildsManifest => BaseUrl + "manifest.json";
    public UrlFallbackSet ModulesManifest => BaseUrl + "modules.json";

    public RobustCdn(params string[] mirrorUrls)
        : this(mirrorUrls is [var single] ? OfficialMirrors.For(single) : new UrlFallbackSet([.. mirrorUrls]))
    {
    }
}
