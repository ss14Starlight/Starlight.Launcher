namespace Starlight.Launcher.UI.Models.LauncherUpdater;

public sealed record ReleaseAsset(string Name, string DownloadUrl, long Size, string? Sha256, string? SignatureUrl)
{
    /// <summary>
    /// Smaller alternative to this asset, if the release has one for this install.
    /// </summary>
    public DeltaPackage? Delta { get; init; }
}
