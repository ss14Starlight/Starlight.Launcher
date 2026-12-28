using Robust.Launcher.Api.Models.Data;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.ServerStatus;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public event Action? FavoritesChanged
    {
        add => _settings.FavoritesChanged += value;
        remove => _settings.FavoritesChanged -= value;
    }

    public event Action? LoginsUnrecoverable
    {
        add => _settings.LoginsUnrecoverable += value;
        remove => _settings.LoginsUnrecoverable -= value;
    }

    public event Action? LoginsUnsavedChanged
    {
        add => _settings.LoginsUnsavedChanged += value;
        remove => _settings.LoginsUnsavedChanged -= value;
    }

    public bool AreLoginsUnsaved => _settings.AreLoginsUnsaved;

    public Task RetryLoginsAsync() => _settings.RetryLoginsAsync();

    public IReadOnlySet<string> GetFavoriteAddressesSnapshot() => _settings.GetFavoriteAddressesSnapshot();

    public IReadOnlyList<string> GetUnreadableSettingsFiles() => _settings.GetUnreadableFiles();

    public AppSettings GetSettings() => _settings.GetSettings();

    public async Task<AppSettings> GetSettingsAsync() => await _settings.GetSettingsAsync();

    public List<FavoriteServer> GetFavorites() => _settings.GetFavorites();

    public async Task<List<FavoriteServer>> GetFavoritesAsync() => await _settings.GetFavoritesAsync();

    public Dictionary<Guid, LoginInfo> GetLogins() => _settings.GetLogins();

    public async Task<Dictionary<Guid, LoginInfo>> GetLoginsAsync() => await _settings.GetLoginsAsync();

    public void WriteSettings(AppSettings settings) => _settings.WriteSettings(settings);

    public async Task WriteSettingsAsync(AppSettings settings) => await _settings.WriteSettingsAsync(settings);

    public void UpdateSettings(Func<AppSettings, AppSettings> update) => _settings.UpdateSettings(update);

    public async Task WriteFavoritesAsync(List<FavoriteServer> favorites) => await _settings.WriteFavoritesAsync(favorites);

    public void WriteLogins(Dictionary<Guid, LoginInfo> logins) => _settings.WriteLogins(logins);

    public async Task CacheFilters(ServerListFilters filters) => await _settings.CacheFilters(filters);

    public IReadOnlyList<DefaultSettingChange> GetPendingDefaultChanges() => _settings.GetPendingDefaultChanges();

    public void AcceptDefaultChanges(IReadOnlyCollection<string> keys) => _settings.AcceptDefaultChanges(keys);

    public void KeepCurrentSettings(IReadOnlyCollection<string> keys) => _settings.KeepCurrentSettings(keys);

    public Task<bool> IsDirectoryWritableAsync(string path) => Task.Run(() => DataDirectoryAccess.CanWrite(path));
}
