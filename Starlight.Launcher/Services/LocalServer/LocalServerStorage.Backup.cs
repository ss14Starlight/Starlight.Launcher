using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Serilog;

namespace Starlight.Launcher.Services.LocalServer;

internal sealed partial class LocalServerStorage
{
    private const string BackupsFolderName = "backups";
    private const string TempBackupFileName = "backup.tmp";
    private const string LastBuildFileName = ".last-build";
    private const string UnknownBuildName = "unknown";
    private const int BackupBuildNameLength = 10;

    public string GetBackupsDirectory(string source) => Path.Combine(GetServerDirectory(source), BackupsFolderName);

    /// <summary>
    /// True if there is data that was last used by another build, or by an unknown one.
    /// </summary>
    public bool NeedsBackup(string source, string buildHash)
    {
        var dataDir = GetDataDirectory(source);
        return Directory.Exists(dataDir)
            && Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories).Any()
            && !buildHash.Equals(GetLastBuild(source), StringComparison.OrdinalIgnoreCase);
    }

    public void SetLastBuild(string source, string buildHash)
    {
        _ = Directory.CreateDirectory(GetServerDirectory(source));
        File.WriteAllText(GetLastBuildPath(source), buildHash);
    }

    /// <summary>
    /// Archives data and config, then deletes the oldest backups above <paramref name="keep"/>.
    /// </summary>
    public async Task<string> CreateBackupAsync(string source, DateTime utcNow, int keep, CancellationToken cancel)
    {
        var backupsDir = GetBackupsDirectory(source);
        _ = Directory.CreateDirectory(backupsDir);

        var build = GetLastBuild(source) is { } last ? last[..Math.Min(last.Length, BackupBuildNameLength)] : UnknownBuildName;
        var name = $"{utcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}-{build}.zip";
        var backupPath = Path.Combine(backupsDir, name);
        var tempPath = Path.Combine(backupsDir, TempBackupFileName);

        try
        {
            await WriteArchiveAsync(source, tempPath, cancel);
            File.Move(tempPath, backupPath, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }

        DeleteOldBackups(backupsDir, keep);
        return backupPath;
    }

    private async Task WriteArchiveAsync(string source, string path, CancellationToken cancel)
    {
        var serverDir = GetServerDirectory(source);
        var files = Directory.EnumerateFiles(GetDataDirectory(source), "*", SearchOption.AllDirectories);

        var configPath = GetConfigPath(source);
        if (File.Exists(configPath))
            files = files.Append(configPath);

        await using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

        foreach (var file in files)
        {
            var entryName = Path.GetRelativePath(serverDir, file).Replace(Path.DirectorySeparatorChar, '/');
            _ = await archive.CreateEntryFromFileAsync(file, entryName, CompressionLevel.Fastest, cancel);
        }
    }

    private static void DeleteOldBackups(string backupsDir, int keep)
    {
        // Archives with other names belong to the user, they are neither counted nor deleted.
        var old = Directory.GetFiles(backupsDir)
            .Where(f => BackupNameRegex().IsMatch(Path.GetFileName(f)))
            .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
            .Skip(Math.Max(keep, 1));

        foreach (var file in old)
            TryDelete(file);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning(e, "Failed to delete local server backup {Path}", path);
        }
    }

    private string GetLastBuildPath(string source) => Path.Combine(GetServerDirectory(source), LastBuildFileName);

    private string? GetLastBuild(string source)
    {
        var path = GetLastBuildPath(source);
        if (!File.Exists(path))
            return null;

        var build = File.ReadAllText(path).Trim();
        return IsValidBuildHash(build) ? build : null;
    }

    [GeneratedRegex(@"^\d{14}-([0-9a-fA-F]{1,10}|unknown)\.zip$")]
    private static partial Regex BackupNameRegex();
}
