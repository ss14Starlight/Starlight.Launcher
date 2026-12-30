namespace Starlight.Launcher.UI.Models.LocalServer;

public sealed class LocalServerBackupFailedException(Exception inner)
    : Exception($"Could not back up server data before the update: {inner.Message}", inner)
{
    public string Reason { get; } = inner.Message;
}
