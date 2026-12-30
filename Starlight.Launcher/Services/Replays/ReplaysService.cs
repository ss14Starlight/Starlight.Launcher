using System.IO.Compression;
using Serilog;
using Starlight.Launcher.Models.Helpers;
using Starlight.Launcher.Services.Auth;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Replays;

namespace Starlight.Launcher.Services.Replays;

public sealed partial class ReplaysService(HttpClient http, StarlightAuthApi starlight, SettingsService settings)
{
    private const int KeepDownloaded = 10;

    private static readonly TimeSpan _listTimeout = TimeSpan.FromSeconds(15);

    private readonly SemaphoreSlim _downloadLock = new(1, 1);

    private string _cacheDir => Path.Combine(settings.GetSettings().DirLauncherData, "replays");

    public async Task<ReplaysResult> GetAsync(CancellationToken cancel = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(_listTimeout);

            var list = await http.GetFromJsonAsync<List<ReplayEntry>>(new Uri(starlight.ApiUrl, "api/replays"), timeout.Token);
            return new ReplaysResult(true, await Task.Run(() => AddDownloaded(list ?? []), cancel));
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Can't load the replay list, showing downloaded replays only");
            return new ReplaysResult(false, await Task.Run(GetDownloaded, cancel));
        }
    }

    public bool IsDownloaded(ReplayEntry replay) => File.Exists(LocalPath(replay));

    public async Task<ReplayDownload> DownloadAsync(ReplayEntry replay, bool pin, IProgress<double>? progress, CancellationToken cancel = default)
    {
        await _downloadLock.WaitAsync(cancel);
        try
        {
            var path = LocalPath(replay);
            var cached = File.Exists(path) && IsValidZip(path);
            if (!cached)
            {
                ThrowIfNoDownloadPath(replay);
                if (File.Exists(path))
                {
                    Log.Warning("Cached replay {Path} is not a valid zip, downloading it again", path);
                    File.Delete(path);
                }

                _ = Directory.CreateDirectory(_cacheDir);
                await DownloadFileAsync(replay, path, progress, cancel);
            }

            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            if (pin)
                SetPinned(replay, true);

            var removed = cached ? [] : Prune();
            Remember([replay]);
            return new ReplayDownload(new FileResult(path), removed);
        }
        finally
        {
            _ = _downloadLock.Release();
        }
    }

    private static bool IsValidZip(string path)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private string LocalPath(ReplayEntry replay)
    {
        var name = Path.GetFileName(replay.FileName);
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            name = $"replay-{replay.Round}.zip";

        return Path.Combine(_cacheDir, name);
    }

    private List<ReplayEntry> Prune()
    {
        if (_downloaded.LoadFailed)
            return [];

        var removed = new List<ReplayEntry>();
        try
        {
            CullPartialDownloads();

            var pinned = _downloaded.Read(doc => doc.Pinned.ToHashSet(StringComparer.OrdinalIgnoreCase));
            var known = GetKnown();
            var stale = new DirectoryInfo(_cacheDir)
                .EnumerateFiles("*.zip")
                .Where(f => !pinned.Contains(f.Name))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Skip(KeepDownloaded)
                .ToList();

            foreach (var file in stale)
            {
                var entry = known.GetValueOrDefault(Path.Combine(_cacheDir, file.Name)) ?? FromFile(file);
                if (!TryDelete(file.FullName))
                    continue;

                Log.Information("Deleted old replay {FileName}, only the last {Count} are kept", file.Name, KeepDownloaded);
                removed.Add(entry);
            }
        }
        catch (Exception e)
        {
            Log.Warning(e, "Can't prune the replay cache");
        }

        return removed;
    }
}
