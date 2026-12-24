namespace Starlight.Launcher.UI.Models.LocalServer;

public sealed record LocalServerLogLine(
    DateTimeOffset Timestamp,
    string Text,
    bool IsError
);
