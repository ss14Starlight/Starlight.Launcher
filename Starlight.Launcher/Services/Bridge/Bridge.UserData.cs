using System.Text.Json;
using Serilog;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    private const long MaxUserDataFileSize = 16 * 1024 * 1024;

    public Task<bool> ExportUserDataAsync(string path) => Task.Run(async () =>
    {
        try
        {
            var json = UserDataTransfer.Export(_settings.GetSettings(), _settings.GetFavorites(), _journal.GetNotes().Values);
            await File.WriteAllTextAsync(path, json);
            Log.Information("Exported user data to {Path}", path);
            return true;
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to export user data to {Path}", path);
            return false;
        }
    });

    public Task<UserDataImportPreview> PreviewUserDataImportAsync(string path) => Task.Run(async () =>
    {
        var (status, data) = await ReadUserDataAsync(path);
        if (data is null)
            return new UserDataImportPreview(status);

        try
        {
            return UserDataTransfer.Preview(_settings.GetSettings(), _settings.GetFavorites(), _journal.GetNotes().Values, data);
        }
        catch (JsonException e)
        {
            Log.Warning(e, "Not a valid user data file: {Path}", path);
            return new UserDataImportPreview(UserDataImportStatus.InvalidFile);
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to preview user data from {Path}", path);
            return new UserDataImportPreview(UserDataImportStatus.Failed);
        }
    });

    public Task<UserDataImportResult> ImportUserDataAsync(string path, UserDataImportApproval approval) => Task.Run(async () =>
    {
        var (status, data) = await ReadUserDataAsync(path);
        if (data is null)
            return new UserDataImportResult(status);

        try
        {
            _settings.UpdateSettings(s => UserDataTransfer.ApplySettings(s, data.Settings, approval));

            var favorites = _settings.GetFavorites();
            var merged = UserDataTransfer.MergeFavorites(favorites, data.Favorites);
            if (merged.Count > favorites.Count)
                _settings.WriteFavorites(merged);

            if (data.Notes.Count > 0)
                _journal.SetNotes(data.Notes);

            Log.Information("Imported user data from {Path}", path);

            var proxy = _settings.GetSettings().Proxy;
            return new UserDataImportResult(
                UserDataImportStatus.Success,
                merged.Count - favorites.Count,
                data.Notes.Count,
                approval.Sections.HasFlag(UserDataImportSections.Proxy)
                    && proxy is { Mode: ProxyMode.Custom, Username.Length: > 0, EncryptedPassword.Length: 0 });
        }
        catch (JsonException e)
        {
            Log.Warning(e, "Not a valid user data file: {Path}", path);
            return new UserDataImportResult(UserDataImportStatus.InvalidFile);
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to import user data from {Path}", path);
            return new UserDataImportResult(UserDataImportStatus.Failed);
        }
    });

    private static async Task<(UserDataImportStatus Status, UserDataTransfer.UserData? Data)> ReadUserDataAsync(string path)
    {
        try
        {
            if (new FileInfo(path).Length > MaxUserDataFileSize)
                return (UserDataImportStatus.InvalidFile, null);

            return UserDataTransfer.Parse(await File.ReadAllTextAsync(path)) is { } data
                ? (UserDataImportStatus.Success, data)
                : (UserDataImportStatus.NewerVersion, null);
        }
        catch (JsonException e)
        {
            Log.Warning(e, "Not a valid user data file: {Path}", path);
            return (UserDataImportStatus.InvalidFile, null);
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to read user data from {Path}", path);
            return (UserDataImportStatus.Failed, null);
        }
    }
}
