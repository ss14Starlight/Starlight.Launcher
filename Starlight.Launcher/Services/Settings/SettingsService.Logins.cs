using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Robust.Launcher.Api.Models.Data;
using Starlight.Launcher.Helpers;

namespace Starlight.Launcher.Services.Settings;

public sealed partial class SettingsService
{
    private volatile bool _loginsLoaded;
    private volatile bool _loginsLoadFailed;
    private volatile bool _loginsUnsaved;
    private readonly SemaphoreSlim _loginsLoadLock = new(1, 1);

    private readonly HashSet<Guid> _removedBeforeLoad = [];

    private readonly TaskCompletionSource _loginsLoadedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public event Action? LoginsUnrecoverable;

    public event Action? LoginsUnsavedChanged;

    public event Action? StoredLoginsRecovered;

    public bool AreLoginsUnsaved => _loginsUnsaved;

    public Task WaitForLoginsLoadedAsync() => _loginsLoadedTcs.Task;

    public async Task InitializeLoginsAsync()
    {
        try
        {
            if (await TryLoadStoredLoginsAsync())
                ScheduleSaveInternal(ref _loginsSaveCts, SaveLoginsEncryptedAsync, "logins");
        }
        finally
        {
            _ = _loginsLoadedTcs.TrySetResult();
        }
    }

    private async Task<bool> TryLoadStoredLoginsAsync()
    {
        bool recovered;

        await _loginsLoadLock.WaitAsync().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            if (_loginsLoaded)
                return true;

            var loaded = await LoadLoginsAsync();
            await _loginsLock.WaitAsync().ConfigureAwait(false);
            try
            {
                foreach (var (id, info) in loaded)
                {
                    if (_logins.TryGetValue(id, out var current))
                        FillMissingCredentials(current, info);
                    else if (!_removedBeforeLoad.Contains(id))
                        _logins[id] = info;
                }

                _removedBeforeLoad.Clear();
                _loginsLoaded = true;
            }
            finally { _ = _loginsLock.Release(); }

            recovered = _loginsLoadFailed;
            _loginsLoadFailed = false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load stored logins");
            _loginsLoadFailed = true;
            ReportLoginsUnsaved();
            return false;
        }
        finally
        {
            _ = _loginsLoadLock.Release();
        }

        LoginsChanged?.Invoke();
        if (recovered)
            StoredLoginsRecovered?.Invoke();

        return true;
    }

    private static void FillMissingCredentials(LoginInfo target, LoginInfo stored)
    {
        if (target.Token == null)
        {
            target.Token = stored.Token;
            target.AuthServerUrl = stored.AuthServerUrl ?? target.AuthServerUrl;
        }

        if (target.DiscordToken == null)
        {
            target.DiscordToken = stored.DiscordToken;
            target.DiscordRefreshToken = stored.DiscordRefreshToken;
            target.DiscordSessionId = stored.DiscordSessionId;
        }

        if (target.SteamToken == null)
        {
            target.SteamToken = stored.SteamToken;
            target.SteamRefreshToken = stored.SteamRefreshToken;
            target.SteamSessionId = stored.SteamSessionId;
        }
    }

    private void ReportLoginsUnsaved()
    {
        _loginsUnsaved = true;
        LoginsUnsavedChanged?.Invoke();
    }

    public async Task RetryLoginsAsync()
    {
        if (await TryLoadStoredLoginsAsync())
            await SaveLoginsNowAsync();
    }

    public Dictionary<Guid, LoginInfo> GetLogins()
    {
        _loginsLock.Wait();
        try
        {
            return [with(_logins)];
        }
        finally
        {
            _ = _loginsLock.Release();
        }
    }

    public void UpdateLogin(LoginInfo login)
    {
        _loginsLock.Wait();
        try
        {
            _logins[login.UserId] = login;
            _ = _removedBeforeLoad.Remove(login.UserId);
        }
        finally
        {
            _ = _loginsLock.Release();
        }

        LoginsChanged?.Invoke();

        ScheduleSaveInternal(ref _loginsSaveCts, SaveLoginsEncryptedAsync, "logins");
    }

    public void RemoveLogin(Guid userId)
    {
        _loginsLock.Wait();
        try
        {
            if (!_loginsLoaded)
                _ = _removedBeforeLoad.Add(userId);

            if (!_logins.Remove(userId))
                return;
        }
        finally
        {
            _ = _loginsLock.Release();
        }

        LoginsChanged?.Invoke();

        ScheduleSaveInternal(ref _loginsSaveCts, SaveLoginsEncryptedAsync, "logins");
    }

    /// <summary>
    ///     Applies a change to a login while holding the lock the save path uses. Only touches logins
    ///     that are still stored, so a login removed mid-refresh is never written back.
    ///     Returns false without calling <paramref name="mutate"/> if the login is gone or
    ///     <paramref name="canApply"/> (checked under the lock) refused.
    /// </summary>
    public bool UpdateLoginAtomic(LoginInfo login, Action<LoginInfo> mutate, Func<bool>? canApply = null)
    {
        _loginsLock.Wait();
        try
        {
            if (!TryMutateStoredLogin(login, mutate, canApply))
                return false;
        }
        finally
        {
            _ = _loginsLock.Release();
        }

        LoginsChanged?.Invoke();

        ScheduleSaveInternal(ref _loginsSaveCts, SaveLoginsEncryptedAsync, "logins");
        return true;
    }

    /// <inheritdoc cref="UpdateLoginAtomic"/>
    public async Task<bool> UpdateLoginAtomicAsync(LoginInfo login, Action<LoginInfo> mutate, Func<bool>? canApply = null)
    {
        await _loginsLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!TryMutateStoredLogin(login, mutate, canApply))
                return false;
        }
        finally
        {
            _ = _loginsLock.Release();
        }

        LoginsChanged?.Invoke();

        ScheduleSaveInternal(ref _loginsSaveCts, SaveLoginsEncryptedAsync, "logins");
        return true;
    }

    private bool TryMutateStoredLogin(LoginInfo login, Action<LoginInfo> mutate, Func<bool>? canApply)
    {
        if (!_logins.ContainsKey(login.UserId) || canApply?.Invoke() == false)
            return false;

        mutate(login);
        _logins[login.UserId] = login;
        return true;
    }

    /// <summary>
    ///     Writes the logins to disk right now instead of waiting out the debounce timer.
    /// </summary>
    public async Task SaveLoginsNowAsync()
    {
        CancelPendingSave(ref _loginsSaveCts);

        await SaveLoginsEncryptedAsync();
    }

    public void WriteLogins(Dictionary<Guid, LoginInfo> logins)
    {
        _loginsLock.Wait();
        try
        {
            _logins = logins;
        }
        finally
        {
            _ = _loginsLock.Release();
        }

        LoginsChanged?.Invoke();

        ScheduleSaveInternal(ref _loginsSaveCts, SaveLoginsEncryptedAsync, "logins");
    }

    public async Task<Dictionary<Guid, LoginInfo>> GetLoginsAsync()
    {
        await _loginsLock.WaitAsync().ConfigureAwait(false);
        try
        {
            return [with(_logins)];
        }
        finally
        {
            _ = _loginsLock.Release();
        }
    }

    public async Task WriteLoginsAsync(Dictionary<Guid, LoginInfo> logins)
    {
        await _loginsLock.WaitAsync().ConfigureAwait(false);
        try
        {
            _logins = logins;
        }
        finally
        {
            _ = _loginsLock.Release();
        }

        LoginsChanged?.Invoke();

        ScheduleSaveInternal(ref _loginsSaveCts, SaveLoginsEncryptedAsync, "logins");
    }

    private async Task SaveLoginsEncryptedAsync()
    {
        if (!_loginsLoaded)
        {
            if (!_loginsLoadFailed)
            {
                _logger.LogWarning("Skipped logins save before load completed");
                return;
            }

            if (!await HasUnsavedLoginChangesAsync() || !await TryLoadStoredLoginsAsync())
                return;
        }

        try
        {
            await WriteLoginsCoreAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save encrypted logins");
            ReportLoginsUnsaved();
            return;
        }

        if (_loginsUnsaved)
        {
            _loginsUnsaved = false;
            LoginsUnsavedChanged?.Invoke();
        }
    }

    private async Task<bool> HasUnsavedLoginChangesAsync()
    {
        await _loginsLock.WaitAsync().ConfigureAwait(false);
        try
        {
            return _logins.Count > 0 || _removedBeforeLoad.Count > 0;
        }
        finally
        {
            _ = _loginsLock.Release();
        }
    }

    private async Task WriteLoginsCoreAsync()
    {
        var key = await GetLoginKeyAsync().ConfigureAwait(false);

        var writeLock = _writeLocks.GetOrAdd(_loginsPath, _ => new SemaphoreSlim(1, 1));
        await writeLock.WaitAsync().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            byte[] json;
            int count;
            await _loginsLock.WaitAsync().ConfigureAwait(false);
            try
            {
                json = JsonSerializer.SerializeToUtf8Bytes(_logins.Values, _jsonOptions);
                count = _logins.Count;
            }
            finally
            {
                _ = _loginsLock.Release();
            }

            var encrypted = LoginsCipher.Encrypt(key, json);
            _logger.LogInformation("Successfully encrypted {Number} logins!", count);
            await AtomicFile.WriteAsync(_loginsPath, encrypted).ConfigureAwait(false);
        }
        finally
        {
            _ = writeLock.Release();
        }
    }

    private async Task<Dictionary<Guid, LoginInfo>> LoadLoginsAsync()
    {
        if (!File.Exists(_loginsPath))
            return [];

        var raw = await File.ReadAllBytesAsync(_loginsPath);

        if (LooksEncrypted(raw))
        {
            var key = await GetLoginKeyAsync();

            try
            {
                var json = Encoding.UTF8.GetString(LoginsCipher.Decrypt(key, raw));
                var list = JsonSerializer.Deserialize<List<LoginInfo>>(json) ?? [];

                _logger.LogInformation("Successfully loaded {Number} logins from file {File}!", list.Count, _loginsPath);

                return list.ToDictionary(x => x.UserId);
            }
            catch (CryptographicException ex)
            {
                var backup = _loginsPath + $".undecryptable-{DateTime.UtcNow:yyyyMMddHHmmss}";
                try { File.Move(_loginsPath, backup, true); } catch { /* best effort */ }

                _logger.LogError(ex, "Logins could not be decrypted (key mismatch). Backed up to {backup}; re-auth required.", backup);
                LoginsUnrecoverable?.Invoke();   // surface a toast/dialog
                return [];
            }
        }

        try
        {
            var json = Encoding.UTF8.GetString(raw);
            var list = JsonSerializer.Deserialize<List<LoginInfo>>(json) ?? [];

            _logger.LogInformation("Successfuly loaded logins from file {File}!", _loginsPath);

            return list.ToDictionary(x => x.UserId);
        }
        catch (Exception ex)
        {
            var backup = _loginsPath + $".corrupt-{DateTime.UtcNow:yyyyMMddHHmmss}.bak";
            File.Move(_loginsPath, backup, true);

            _logger.LogError(ex, "Failed to parse logins. Backed up to {backup}; re-auth required.", backup);
            LoginsUnrecoverable?.Invoke();
            return [];
        }
    }
}
