using System.Globalization;
using Serilog;

namespace Starlight.Launcher.Services.LocalServer;

internal sealed class LocalServerStorage(string launcherDataDir)
{
    public const string InstallMarkerFileName = ".starlight-install-complete";

    private const string ConfigFileName = "server_config.toml";
    private const string DataFolderName = "data";
    private const string LogsFolderName = "logs";
    private const string OldBuildsFolderName = "old-builds";

    private const string BuildConfigGroup = "build";

    public string BuildsRoot { get; } = Path.GetFullPath(Path.Combine(launcherDataDir, "local-servers"));

    private readonly string _dataRoot = Path.GetFullPath(Path.Combine(launcherDataDir, "local-servers-data"));

    public string GetBuildDirectory(string source, string buildHash) => Path.Combine(BuildsRoot, source, buildHash);

    public string GetServerDirectory(string source) => Path.Combine(_dataRoot, source);

    public string GetDataDirectory(string source) => Path.Combine(GetServerDirectory(source), DataFolderName);

    public string GetConfigPath(string source) => Path.Combine(GetServerDirectory(source), ConfigFileName);

    public void MoveDataOutOfBuilds(string source)
    {
        var buildsDir = Path.Combine(BuildsRoot, source);
        if (!Directory.Exists(buildsDir))
            return;

        var builds = Directory.GetDirectories(buildsDir)
            .Select(dir => (Dir: dir, LastUsed: GetLastWriteTime(Path.Combine(dir, DataFolderName))))
            .Where(b => b.LastUsed is not null)
            .OrderByDescending(b => b.LastUsed)
            .ToList();

        var serverDir = GetServerDirectory(source);
        var dataDir = GetDataDirectory(source);

        foreach (var (buildDir, lastUsed) in builds)
        {
            var buildData = Path.Combine(buildDir, DataFolderName);

            if (Directory.Exists(dataDir))
            {
                var name = $"{Path.GetFileName(buildDir)}-{lastUsed!.Value.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)}";
                var oldBuilds = Path.Combine(serverDir, OldBuildsFolderName);
                _ = Directory.CreateDirectory(oldBuilds);
                Directory.Move(buildData, Path.Combine(oldBuilds, name));
                continue;
            }

            _ = Directory.CreateDirectory(serverDir);

            var config = Path.Combine(buildDir, ConfigFileName);
            if (File.Exists(config))
                File.Copy(config, GetConfigPath(source), overwrite: true);

            var logs = Path.Combine(buildDir, LogsFolderName);
            var newLogs = Path.Combine(serverDir, LogsFolderName);
            if (Directory.Exists(logs) && !Directory.Exists(newLogs))
                Directory.Move(logs, newLogs);

            // Moved last: existing data folder means that the migration is complete.
            Directory.Move(buildData, dataDir);
            Log.Information("Moved local server data from {BuildDir} to {ServerDir}", buildDir, serverDir);
        }
    }

    public void UpdateConfig(string source, string buildDir)
    {
        var shippedPath = Path.Combine(buildDir, ConfigFileName);
        if (!File.Exists(shippedPath))
            return;

        var configPath = GetConfigPath(source);
        if (!File.Exists(configPath))
        {
            File.Copy(shippedPath, configPath);
            return;
        }

        var config = TomlDocument.Parse(File.ReadAllText(configPath));
        if (config.UpdateFrom(TomlDocument.Parse(File.ReadAllText(shippedPath)), BuildConfigGroup))
            File.WriteAllText(configPath, config.Serialize());
    }

    public string GetLogsDirectory(string source)
    {
        var configPath = GetConfigPath(source);
        var configured = File.Exists(configPath)
            ? TomlDocument.Parse(File.ReadAllText(configPath)).GetString("log", "path")
            : null;

        return Path.GetFullPath(Path.Combine(GetServerDirectory(source), configured ?? LogsFolderName));
    }

    public void DeleteOldBuilds(string source, string currentBuildHash)
    {
        foreach (var dir in Directory.GetDirectories(Path.Combine(BuildsRoot, source)))
        {
            var name = Path.GetFileName(dir);
            if (!IsValidBuildHash(name) || name.Equals(currentBuildHash, StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                // Deleted first, so a half-deleted build is never launched.
                File.Delete(Path.Combine(dir, InstallMarkerFileName));
                Directory.Delete(dir, recursive: true);
                Log.Information("Deleted old local server build {BuildDir}", dir);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Warning(e, "Failed to delete old local server build {BuildDir}", dir);
            }
        }
    }

    public static bool IsValidBuildHash(string buildHash)
        => buildHash.Length is > 0 and <= 128 && buildHash.All(char.IsAsciiHexDigit);

    private static DateTime? GetLastWriteTime(string dir)
        => Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Select(f => (DateTime?)File.GetLastWriteTimeUtc(f))
                .Max()
            : null;
}
