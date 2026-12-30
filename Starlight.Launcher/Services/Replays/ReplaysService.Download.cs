using System.Net;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.UI.Models.Replays;

namespace Starlight.Launcher.Services.Replays;

public sealed partial class ReplaysService
{
    private const string PartialExtension = ".part";

    internal TimeSpan[] RetryDelays { get; init; } =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(20),
    ];

    /// <summary>
    ///     Returns how many bytes of an interrupted download are on disk.
    /// </summary>
    public long GetPartialSize(ReplayEntry replay)
    {
        var file = new FileInfo(PartialPath(replay));
        return file.Exists ? file.Length : 0;
    }

    private string PartialPath(ReplayEntry replay)
        => replay.Size is { } size ? $"{LocalPath(replay)}.{size}{PartialExtension}" : LocalPath(replay) + PartialExtension;

    private async Task DownloadFileAsync(ReplayEntry replay, string path, IProgress<double>? progress, CancellationToken cancel)
    {
        var partial = PartialPath(replay);
        var resumed = GetPartialSize(replay) > 0;
        if (resumed)
            Log.Information("Resuming the download of replay {Path}", path);

        await DownloadPartialAsync(replay, partial, progress, cancel);
        if (await Task.Run(() => TryFinish(partial, path), cancel))
            return;

        if (resumed)
        {
            Log.Warning("Resumed replay {Path} is broken, downloading from scratch", path);
            await DownloadPartialAsync(replay, partial, progress, cancel);
            if (await Task.Run(() => TryFinish(partial, path), cancel))
                return;
        }

        throw new InvalidDataException("Downloaded replay is not a valid zip archive");
    }

    private async Task DownloadPartialAsync(ReplayEntry replay, string partial, IProgress<double>? progress, CancellationToken cancel)
    {
        var uri = new Uri(starlight.ApiUrl, replay.DownloadPath.TrimStart('/')).ToString();
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await using var file = new FileStream(partial, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
                await http.ResumeDownloadToStream(
                    uri,
                    file,
                    (read, total) =>
                    {
                        if (total > 0)
                            progress?.Report(Math.Min(1, (double)read / total));
                    },
                    cancel,
                    sizeHint: replay.Size);
                return;
            }
            catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                _ = TryDelete(partial);
                throw;
            }
            catch (Exception e) when (!cancel.IsCancellationRequested
                && attempt < RetryDelays.Length
                && TransientDownloadError.Classify(e) != DownloadErrorKind.Fatal)
            {
                Log.Warning(e, "Replay download was interrupted, continuing in {Delay}", RetryDelays[attempt]);
                await Task.Delay(RetryDelays[attempt], cancel);
            }
        }
    }

    private static bool TryFinish(string partial, string path)
    {
        if (IsValidZip(partial))
        {
            File.Move(partial, path, true);
            return true;
        }

        Log.Warning("Downloaded replay {Path} is not a valid zip, trying to recover it", path);
        try
        {
            if (ZipRepair.TryRepair(partial, path) > 0 && IsValidZip(path))
                return true;

            File.Delete(path);
            return false;
        }
        finally
        {
            File.Delete(partial);
        }
    }

    private void CullPartialDownloads()
    {
        var threshold = DateTime.UtcNow - TimeSpan.FromHours(settings.GetSettings().InterruptibleDownloadKeepHours);
        foreach (var file in new DirectoryInfo(_cacheDir).EnumerateFiles("*" + PartialExtension).ToList())
        {
            if (file.LastWriteTimeUtc < threshold)
                _ = TryDelete(file.FullName);
        }
    }

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Debug(e, "Can't delete {Path}", path);
            return false;
        }
    }
}
