using Starlight.Launcher.UI.Models.Helpers;

namespace Starlight.Launcher.UI.Models.Replays;

public sealed record ReplayEntry(string FileName, string? Server, DateTime Date, int Round, long? Size, string DownloadPath);

public sealed record ReplaysResult(bool Ok, IReadOnlyList<ReplayEntry> Replays);

public sealed record ReplayDownload(IFileResult File, IReadOnlyList<ReplayEntry> Removed);
