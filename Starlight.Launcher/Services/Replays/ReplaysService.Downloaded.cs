using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using Serilog;
using Starlight.Launcher.Services.Journal;
using Starlight.Launcher.UI.Models.Replays;

namespace Starlight.Launcher.Services.Replays;

public sealed partial class ReplaysService
{
    private const string PinExtension = ".pin";

    private readonly JsonFileStore<DownloadedDocument> _downloaded =
        OpenDownloaded(Path.Combine(settings.GetSettings().DirLauncherData, "replays"));

    private readonly Lock _pinsLock = new();
    private PinCache? _pins;

    private ConcurrentDictionary<string, byte> _pinned
    {
        get
        {
            var dir = _cacheDir;
            if (_pins is { } pins && pins.Dir == dir)
                return pins.Names;

            lock (_pinsLock)
            {
                if (_pins?.Dir != dir)
                    _pins = new PinCache(dir, LoadPinned(dir));

                return _pins.Names;
            }
        }
    }

    internal Task FlushAsync() => _downloaded.FlushAsync();

    public bool IsPinned(ReplayEntry replay)
    {
        var name = LocalName(replay);
        return _pinned.ContainsKey(name) || IsLegacyPinned(name);
    }

    public void SetPinned(ReplayEntry replay, bool pinned)
    {
        var path = LocalPath(replay);
        if (pinned)
        {
            if (TryCreatePin(path))
                _pinned[Path.GetFileName(path)] = 0;

            return;
        }

        if (TryDelete(path + PinExtension))
            _ = _pinned.TryRemove(Path.GetFileName(path), out _);

        if (!IsLegacyPinned(path))
            return;

        _downloaded.Update(doc => RemoveLegacyPin(doc, Path.GetFileName(path)));
        _ = _downloaded.FlushAsync();
    }

    private bool IsPinned(string path) => File.Exists(path + PinExtension) || IsLegacyPinned(path);

    private bool IsLegacyPinned(string path)
        => _downloaded.Read(doc => doc.Pinned.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase));

    private static void RemoveLegacyPin(DownloadedDocument doc, string name)
        => _ = doc.Pinned.RemoveAll(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase));

    private static bool TryCreatePin(string path)
    {
        try
        {
            File.WriteAllBytes(path + PinExtension, []);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning(e, "Can't pin replay {Path}", path);
            return false;
        }
    }

    private static ConcurrentDictionary<string, byte> LoadPinned(string dir)
    {
        var pinned = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!Directory.Exists(dir))
                return pinned;

            foreach (var pin in Directory.EnumerateFiles(dir, "*" + PinExtension))
            {
                var path = pin[..^PinExtension.Length];
                if (File.Exists(path))
                    pinned[Path.GetFileName(path)] = 0;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning(e, "Can't list pinned replays");
        }

        return pinned;
    }

    private static JsonFileStore<DownloadedDocument> OpenDownloaded(string dir)
    {
        var store = new JsonFileStore<DownloadedDocument>(Path.Combine(dir, "downloaded.json"));

        var moved = store.Read(doc => doc.Pinned.ToList())
            .Where(name => !File.Exists(Path.Combine(dir, name)) || TryCreatePin(Path.Combine(dir, name)))
            .ToList();

        if (moved.Count > 0)
            store.Update(doc => moved.ForEach(name => RemoveLegacyPin(doc, name)));

        return store;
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

    private sealed record PinCache(string Dir, ConcurrentDictionary<string, byte> Names);

    private sealed class DownloadedDocument
    {
        public List<ReplayEntry> Replays { get; set; } = [];

        public List<string> Pinned { get; set; } = [];
    }
}
