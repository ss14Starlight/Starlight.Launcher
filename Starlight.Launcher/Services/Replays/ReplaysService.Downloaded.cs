using System.Globalization;
using System.Text.RegularExpressions;
using Serilog;
using Starlight.Launcher.Services.Journal;
using Starlight.Launcher.UI.Models.Replays;

namespace Starlight.Launcher.Services.Replays;

public sealed partial class ReplaysService
{
    private readonly JsonFileStore<DownloadedDocument> _downloaded =
        new(Path.Combine(settings.GetSettings().DirLauncherData, "replays", "downloaded.json"));

    internal Task FlushAsync() => _downloaded.FlushAsync();

    public bool IsPinned(ReplayEntry replay)
    {
        var path = LocalPath(replay);
        var name = Path.GetFileName(path);
        return _downloaded.Read(doc => doc.Pinned.Contains(name, StringComparer.OrdinalIgnoreCase)) && File.Exists(path);
    }

    public void SetPinned(ReplayEntry replay, bool pinned)
    {
        var name = Path.GetFileName(LocalPath(replay));
        _downloaded.Update(doc =>
        {
            _ = doc.Pinned.RemoveAll(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase));
            if (pinned)
                doc.Pinned.Add(name);
        });
        _ = _downloaded.FlushAsync();
    }

    private List<ReplayEntry> AddDownloaded(List<ReplayEntry> listed)
    {
        Remember(listed);
        var paths = listed.Select(LocalPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. listed.Concat(GetDownloaded().Where(r => !paths.Contains(LocalPath(r)))).OrderByDescending(r => r.Date)];
    }

    private void Remember(IReadOnlyCollection<ReplayEntry> replays)
    {
        var known = replays.Where(r => !string.IsNullOrEmpty(r.DownloadPath) && IsDownloaded(r)).ToList();
        if (known.Count == 0)
            return;

        var paths = known.Select(LocalPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _downloaded.Update(doc => doc.Replays =
        [
            .. doc.Replays.Where(r => IsDownloaded(r) && !paths.Contains(LocalPath(r))),
            .. known,
        ]);
        _ = _downloaded.FlushAsync();
    }

    private List<ReplayEntry> GetDownloaded()
    {
        try
        {
            if (!Directory.Exists(_cacheDir))
                return [];

            var known = GetKnown();
            return [.. new DirectoryInfo(_cacheDir)
                .EnumerateFiles("*.zip")
                .Select(f => known.GetValueOrDefault(Path.Combine(_cacheDir, f.Name)) ?? FromFile(f))
                .OrderByDescending(r => r.Date)];
        }
        catch (Exception e)
        {
            Log.Warning(e, "Can't list downloaded replays");
            return [];
        }
    }

    private Dictionary<string, ReplayEntry> GetKnown()
        => _downloaded.Read(doc => doc.Replays.ToList())
            .DistinctBy(LocalPath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(LocalPath, StringComparer.OrdinalIgnoreCase);

    private static ReplayEntry FromFile(FileInfo file)
    {
        var round = RoundRegex().Match(file.Name) is { Success: true } match
            && int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var id) ? id : 0;

        var date = DateTime.TryParseExact(
            DateRegex().Match(file.Name).Value,
            "yyyy_MM_dd-HH_mm",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsed) ? parsed : file.LastWriteTime;

        return new ReplayEntry(file.Name, null, date, round, file.Length, "");
    }

    private static void ThrowIfNoDownloadPath(ReplayEntry replay)
    {
        if (string.IsNullOrEmpty(replay.DownloadPath))
            throw new FileNotFoundException($"Replay {replay.FileName} is missing or damaged and can't be downloaded again");
    }

    [GeneratedRegex(@"(?:round_|replay-)(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex RoundRegex();

    [GeneratedRegex(@"\d{4}_\d{2}_\d{2}-\d{2}_\d{2}")]
    private static partial Regex DateRegex();

    private sealed class DownloadedDocument
    {
        public List<ReplayEntry> Replays { get; set; } = [];

        public List<string> Pinned { get; set; } = [];
    }
}
