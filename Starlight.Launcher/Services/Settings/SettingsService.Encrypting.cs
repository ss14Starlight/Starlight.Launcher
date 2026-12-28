using System.Security.Cryptography;
using System.Text;

namespace Starlight.Launcher.Services.Settings;

public sealed partial class SettingsService
{
    private byte[]? _loginKey;
    private readonly SemaphoreSlim _keyLock = new(1, 1);

    private async Task<byte[]> GetLoginKeyAsync()
    {
        if (_loginKey is not null) return _loginKey;
        await _keyLock.WaitAsync().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            return _loginKey ??= await _keyProvider.GetOrCreateKeyAsync(_loginKeyPath).ConfigureAwait(false);
        }
        finally { _ = _keyLock.Release(); }
    }

    private static bool LooksEncrypted(byte[] data) => LoginsCipher.LooksEncrypted(data);

    private async Task<byte[]> EncryptAsync(byte[] plaintext)
        => LoginsCipher.Encrypt(await GetLoginKeyAsync().ConfigureAwait(false), plaintext);

    private async Task<byte[]> DecryptAsync(byte[] data)
        => LoginsCipher.Decrypt(await GetLoginKeyAsync().ConfigureAwait(false), data);

    /// <summary>
    /// Encrypts a secret stored in settings.json with the key that protects logins.
    /// </summary>
    public async Task<string> EncryptSecretAsync(string secret)
        => Convert.ToBase64String(await EncryptAsync(Encoding.UTF8.GetBytes(secret)));

    /// <inheritdoc cref="EncryptSecretAsync"/>
    /// <exception cref="CryptographicException">Wrong key or tampered data.</exception>
    public async Task<string> DecryptSecretAsync(string encrypted)
    {
        var data = Convert.FromBase64String(encrypted);
        if (!LooksEncrypted(data))
            throw new CryptographicException("Not an encrypted secret.");

        return Encoding.UTF8.GetString(await DecryptAsync(data));
    }
}
