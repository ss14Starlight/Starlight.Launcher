namespace Starlight.Launcher.UI.Models.LauncherUpdater;

/// <param name="Manifest">Signed list of files in the release.</param>
/// <param name="Pack">Compressed files, downloaded in parts.</param>
public sealed record DeltaPackage(ReleaseAsset Manifest, ReleaseAsset Pack);
