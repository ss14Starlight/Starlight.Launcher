using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Robust.Launcher.Api.Models.Data;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.ServerStatus;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Services.Settings;

public sealed partial class SettingsService : IAsyncDisposable
{
    #region Variables

    private CancellationTokenSource? _settingsSaveCts;
    private CancellationTokenSource? _favoritesSaveCts;
    private CancellationTokenSource? _loginsSaveCts;
    private CancellationTokenSource? _enginesSaveCts;
    private CancellationTokenSource? _modulesSaveCts;

    private AppSettings _settings;
    private readonly SemaphoreSlim _settingsLock = new(1, 1);
    private readonly string _filePath;

    private List<FavoriteServer> _favorites;
    private readonly SemaphoreSlim _favoritesLock = new(1, 1);
    private readonly string _favoritesPath;
    private volatile HashSet<string> _favoriteAddresses = [with(StringComparer.OrdinalIgnoreCase)];

    private Dictionary<Guid, LoginInfo> _logins = [];
    private readonly SemaphoreSlim _loginsLock = new(1, 1);
    private readonly string _loginsPath;
    private readonly string _loginKeyPath;

    // Version to engine version info(signature)
    private Dictionary<string, InstalledEngineVersion> _engineInstallations;
    private readonly SemaphoreSlim _enginesLock = new(1, 1);
    private readonly string _enginesPath;

    private HashSet<InstalledEngineModule> _engineModules;
    private readonly SemaphoreSlim _modulesLock = new(1, 1);
    private readonly string _modulesPath;

    private readonly ILogger<SettingsService> _logger;
    private readonly ILoginKeyProvider _keyProvider;

    public event Action? FavoritesChanged;

    public event Action? LoginsChanged;

    public event Action? EnginesChanged;

    public event Action? ModulesChanged;

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly ConcurrentDictionary<string, Task> _pendingSaves = new();

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _writeLocks = new();

    private readonly ConcurrentDictionary<string, byte> _unreadablePaths = new();

    private const int LoadAttempts = 3;
    private const int LoadRetryDelayMs = 200;

    #endregion Variables

    public SettingsService(ILogger<SettingsService> logger, ILoginKeyProvider keyProvider)
        : this(logger, keyProvider, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Starlight.Launcher", "settings.json"))
    {
    }

    internal SettingsService(ILogger<SettingsService> logger, ILoginKeyProvider keyProvider, string filePath)
    {
        _logger = logger;
        _keyProvider = keyProvider;
        _filePath = filePath;
        var settingsFileExisted = File.Exists(_filePath);
        _settings = LoadJson(_filePath, new AppSettings());
        ReconcileDefaults(settingsFileExisted);
        _loginsPath = Path.Combine(_settings.DirLauncherData, "logins.json");
        _loginKeyPath = Path.Combine(_settings.DirLauncherData, "logins.key");
        _favoritesPath = Path.Combine(_settings.DirLauncherData, "favorites.json");
        _enginesPath = Path.Combine(_settings.DirLauncherData, "engines.json");
        _modulesPath = Path.Combine(_settings.DirLauncherData, "modules.json");
        _favorites = LoadJson(_favoritesPath, new List<FavoriteServer>());
        _engineInstallations = LoadJson(_enginesPath, new List<InstalledEngineVersion>())
            .Where(x => !string.IsNullOrEmpty(x.Version))
            .GroupBy(x => x.Version)
            .ToDictionary(g => g.Key, g => g.Last());
        _engineModules = [.. LoadJson(_modulesPath, new HashSet<InstalledEngineModule>()).Where(m => !string.IsNullOrEmpty(m.Name) && !string.IsNullOrEmpty(m.Version))];
        RebuildFavoritesIndex(); // Rebuild addresses after load.
    }

    public IReadOnlySet<string> GetFavoriteAddressesSnapshot() => _favoriteAddresses;

    public IReadOnlyList<string> GetUnreadableFiles() => [.. _unreadablePaths.Keys.Order(StringComparer.OrdinalIgnoreCase)];

    private void ScheduleSaveInternal(
        ref CancellationTokenSource? ctsField,
        Func<Task> saveAction,
        string what)
    {
        var cts = new CancellationTokenSource();
        var token = cts.Token;
        CancelPendingSave(ref ctsField, cts);

        var delay = _settings.SaveIntervalMs;

        _pendingSaves[what] = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay, token);
                await saveAction();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Auto-save failed for {what}", what);
            }
        }, token);
    }

    private static void CancelPendingSave(ref CancellationTokenSource? ctsField, CancellationTokenSource? replacement = null)
    {
        var old = Interlocked.Exchange(ref ctsField, replacement);
        old?.Cancel();
        old?.Dispose();
    }

    private async Task SaveJsonAsync<T>(string path, SemaphoreSlim slim, Func<T> snapshot)
    {
        if (_unreadablePaths.ContainsKey(path))
        {
            _logger.LogWarning("Skipping save of {path}: it failed to load at startup, keeping the file on disk intact", path);
            return;
        }

        var writeLock = _writeLocks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
        await writeLock.WaitAsync();
        try
        {
            string json;
            await slim.WaitAsync();
            try
            {
                json = JsonSerializer.Serialize(snapshot(), _jsonOptions);
            }
            finally
            {
                _ = slim.Release();
            }

            await WriteFileSafeAsync(json, Path.GetDirectoryName(path)!, path);
#if DEBUG
            _logger.LogDebug("{path} saved", path);
#endif
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save {path}", path);
        }
        finally
        {
            _ = writeLock.Release();
        }
    }

    public async Task SaveAllAsync()
    {
        var tasks = new List<Task>
        {
            SaveJsonAsync(_filePath, _settingsLock, () => _settings),
            SaveJsonAsync(_favoritesPath, _favoritesLock, () => _favorites),
            SaveLoginsEncryptedAsync(),
            SaveJsonAsync(_enginesPath, _enginesLock, () => _engineInstallations.Values),
            SaveJsonAsync(_modulesPath, _modulesLock, () => _engineModules)
        };
        await Task.WhenAll(tasks);
    }

    private static async Task WriteFileSafeAsync(string content, string dir, string filePath)
    {
        _ = Directory.CreateDirectory(dir);

        var tempFile = filePath + ".tmp";
        await File.WriteAllTextAsync(tempFile, content);
        File.Move(tempFile, filePath, true);
    }

    #region Sync Methods

    /// <summary>
    /// Gets the current AppSettings instance under a lock to ensure thread-safe access.
    /// </summary>
    /// <remarks>Acquires _settingsLock before reading and releases it in a finally block so the lock is
    /// always released.</remarks>
    public AppSettings GetSettings()
    {
        _settingsLock.Wait();
        try
        {
            return _settings;
        }
        finally
        {
            _ = _settingsLock.Release();
        }
    }

    /// <summary>
    /// Updates the in-memory application settings under a lock and schedules an asynchronous save.
    /// </summary>
    /// <remarks>Acquires an internal lock to ensure thread-safe replacement of the settings. The save is
    /// scheduled for asynchronous persistence and may not occur immediately.</remarks>
    public void WriteSettings(AppSettings settings)
    {
        AppSettings old;
        _settingsLock.Wait();
        try
        {
            old = _settings;
            _settings = settings;
        }
        finally
        {
            _ = _settingsLock.Release();
        }

        NotifySettingsChanged(old, settings);
        ScheduleSaveInternal(ref _settingsSaveCts, () => SaveJsonAsync(_filePath, _settingsLock, () => _settings), "settings");
    }

    public void UpdateSettings(Func<AppSettings, AppSettings> update)
    {
        AppSettings old, updated;
        _settingsLock.Wait();
        try
        {
            old = _settings;
            updated = update(old);
            _settings = updated;
        }
        finally
        {
            _ = _settingsLock.Release();
        }

        NotifySettingsChanged(old, updated);
        ScheduleSaveInternal(ref _settingsSaveCts, () => SaveJsonAsync(_filePath, _settingsLock, () => _settings), "settings");
    }

    #endregion Sync Methods

    #region Async Methods

    /// <summary>
    /// Prefer this to use in async methods to avoid races.
    /// </summary>
    public async Task<AppSettings> GetSettingsAsync()
    {
        await _settingsLock.WaitAsync();
        try
        {
            return _settings;
        }
        finally
        {
            _ = _settingsLock.Release();
        }
    }

    /// <summary>
    /// Prefer this to use in async methods to avoid races.
    /// </summary>
    public async Task WriteSettingsAsync(AppSettings settings)
    {
        AppSettings old;
        await _settingsLock.WaitAsync();
        try
        {
            old = _settings;
            _settings = settings;
        }
        finally
        {
            _ = _settingsLock.Release();
        }

        NotifySettingsChanged(old, settings);
        ScheduleSaveInternal(ref _settingsSaveCts, () => SaveJsonAsync(_filePath, _settingsLock, () => _settings), "settings");
    }

    #endregion Async Methods

    public async ValueTask DisposeAsync()
    {
        CancelPendingSave(ref _settingsSaveCts);
        CancelPendingSave(ref _favoritesSaveCts);
        CancelPendingSave(ref _loginsSaveCts);
        CancelPendingSave(ref _enginesSaveCts);
        CancelPendingSave(ref _modulesSaveCts);

        await SaveAllAsync();

        _settingsLock.Dispose();
        _favoritesLock.Dispose();
        _loginsLock.Dispose();
        _enginesLock.Dispose();
        _modulesLock.Dispose();
        _keyLock.Dispose();
        foreach (var writeLock in _writeLocks.Values)
            writeLock.Dispose();

        GC.SuppressFinalize(this);
    }

    public async Task FlushPendingSavesAsync()
    {
        await SaveAllAsync();
        var pending = _pendingSaves.Values.ToArray();
        try { await Task.WhenAll(pending); }
        catch { }
    }

    public async Task CacheFilters(ServerListFilters filters)
    {
        AppSettings old, updated;
        await _settingsLock.WaitAsync();
        try
        {
            old = _settings;
            updated = _settings with { CachedFilters = filters };
            _settings = updated;
        }
        finally { _ = _settingsLock.Release(); }

        NotifySettingsChanged(old, updated);
        ScheduleSaveInternal(ref _settingsSaveCts, () => SaveJsonAsync(_filePath, _settingsLock, () => _settings), "settings");
    }

    private T LoadJson<T>(string path, T fallback)
    {
        string json;
        try
        {
            json = ReadAllTextWithRetry(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            _logger.LogInformation("Can't find {path} file, fallback to empty.", path);
            return fallback;
        }
        catch (Exception ex)
        {
            _unreadablePaths[path] = 0;
            _logger.LogError(ex, "Failed to read {path}; using defaults for this session, changes won't be saved to it", path);
            return fallback;
        }

        try
        {
            var result = JsonSerializer.Deserialize<T>(json) ?? fallback;

            _logger.LogInformation("Successfully loaded {path}", path);

            return result;
        }
        catch (JsonException ex)
        {
            var backup = path + $".corrupt-{DateTime.UtcNow:yyyyMMddHHmmss}.bak";
            try { File.Move(path, backup, true); } catch { /* best effort */ }

            _logger.LogError(ex, "Failed to parse {path}; backed up to {backup}, using defaults", path, backup);
            return fallback;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load {path}, using defaults", path);
            return fallback;
        }
    }

    private static string ReadAllTextWithRetry(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (IOException ex) when (attempt < LoadAttempts && ex is not FileNotFoundException and not DirectoryNotFoundException)
            {
                Thread.Sleep(LoadRetryDelayMs);
            }
        }
    }
}
