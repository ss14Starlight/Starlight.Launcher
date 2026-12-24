using Starlight.Launcher.UI.Models.GameData;

namespace Starlight.Launcher.UI.Bridge;

/// <summary>
/// Bridged parts from GameDataGuard.cs
/// </summary>
public partial interface IBridge
{
    event Action? SuspiciousFilesChanged;

    string GameDataDirectory { get; }

    IReadOnlyList<SuspiciousFile> GetSuspiciousFiles();

    void DismissSuspiciousFiles(IReadOnlyCollection<SuspiciousFile> files);

    void TrustSuspiciousFiles(IReadOnlyCollection<SuspiciousFile> files);
}
