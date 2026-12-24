namespace Starlight.Launcher.UI.Models.GameData;

public enum SuspiciousFileReason
{
    Extension,
    Signature,
}

/// <summary>
/// Executable found in the game's data folder.
/// </summary>
public sealed record SuspiciousFile(
    string Path,
    string RelativePath,
    SuspiciousFileReason Reason,
    string Detail,
    long? Size,
    DateTime? ModifiedUtc,
    string? Server = null);
