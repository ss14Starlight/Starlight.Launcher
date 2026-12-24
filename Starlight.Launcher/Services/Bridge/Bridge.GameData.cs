using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.GameData;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public event Action? SuspiciousFilesChanged
    {
        add => _gameData.FindingsChanged += value;
        remove => _gameData.FindingsChanged -= value;
    }

    public string GameDataDirectory => _gameData.Root;

    public IReadOnlyList<SuspiciousFile> GetSuspiciousFiles() => _gameData.GetFindings();

    public void DismissSuspiciousFiles(IReadOnlyCollection<SuspiciousFile> files) => _gameData.Dismiss(files);

    public void TrustSuspiciousFiles(IReadOnlyCollection<SuspiciousFile> files) => _gameData.Trust(files);
}
