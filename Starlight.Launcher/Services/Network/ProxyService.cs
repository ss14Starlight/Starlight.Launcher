using System.Diagnostics;
using Serilog;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Services.Network;

/// <summary>
/// Keeps <see cref="LauncherProxy"/> in line with the settings.
/// </summary>
public sealed class ProxyService(SettingsService settings, LauncherProxy proxy)
{
    private static readonly TimeSpan _startupTimeout = TimeSpan.FromSeconds(5);

    private const string MarkerVariable = "STARLIGHT_LAUNCHER_PROXY";

    private readonly SettingsService _settings = settings;
    private readonly LauncherProxy _proxy = proxy;
    private readonly SemaphoreSlim _applyLock = new(1, 1);

    /// <summary>
    /// Has to finish before the first request, otherwise it would go around the proxy.
    /// </summary>
    public async Task InitializeAsync()
    {
        _ = _settings.Subscribe(s => s.Proxy, _ => Task.Run(ApplyAsync));

        try
        {
            await Task.Run(ApplyAsync).WaitAsync(_startupTimeout);
        }
        catch (TimeoutException)
        {
            Log.Warning("Proxy password is still not available, starting without it");
        }
    }

    public async Task<string> GetPasswordAsync()
        => await DecryptPasswordAsync(_settings.GetSettings().Proxy);

    public async Task<bool> SaveCustomAsync(ProxyAddress address)
    {
        string encrypted;
        try
        {
            encrypted = address.Password.Length == 0 ? "" : await _settings.EncryptSecretAsync(address.Password);
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to encrypt proxy password");
            return false;
        }

        _settings.UpdateSettings(s => s with
        {
            Proxy = new ProxySettings
            {
                Mode = ProxyMode.Custom,
                Address = address.Text,
                Username = address.Username,
                EncryptedPassword = encrypted,
            },
        });
        return true;
    }

    /// <summary>
    /// Passes the custom proxy to a child .NET process, whose HTTP clients read these variables.
    /// </summary>
    public void ApplyTo(ProcessStartInfo startInfo)
    {
        if (_proxy.Custom is not { } custom)
            return;

        foreach (var (name, value) in GetEnvironment(custom))
            startInfo.Environment[name] = value;
    }

    internal static IEnumerable<(string Name, string Value)> GetEnvironment(ProxyAddress address)
    {
        var userInfo = address.Username.Length == 0
            ? ""
            : $"{Uri.EscapeDataString(address.Username)}:{Uri.EscapeDataString(address.Password)}@";
        var url = $"{address.Uri.Scheme}://{userInfo}{address.Uri.Host}:{address.Uri.Port}";

        // Lower case names win over upper case ones on Unix, on Windows there is no difference.
        yield return ("http_proxy", url);
        yield return ("https_proxy", url);
        yield return ("all_proxy", url);
        yield return ("no_proxy", "localhost,127.0.0.1,[::1]");
        yield return (MarkerVariable, "1");
    }

    private async Task ApplyAsync()
    {
        await _applyLock.WaitAsync();
        try
        {
            // Read under the lock, so the latest settings always win.
            var current = _settings.GetSettings().Proxy;
            switch (current.Mode)
            {
                case ProxyMode.None:
                    _proxy.UseNone();
                    break;

                case ProxyMode.Custom when ProxyAddress.TryParse(current.Address, out var address):
                    address = address with { Username = current.Username, Password = "" };
                    if (current.EncryptedPassword.Length > 0)
                    {
                        // Without the password requests fail, but at least they don't go around the proxy.
                        if (_proxy.Custom?.Uri != address.Uri)
                            _proxy.UseCustom(address);

                        address = address with { Password = await DecryptPasswordAsync(current) };
                    }

                    _proxy.UseCustom(address);
                    break;

                case ProxyMode.Custom:
                    Log.Error("Proxy address in the settings is invalid, using the system proxy");
                    _proxy.UseSystem();
                    break;

                default:
                    _proxy.UseSystem();
                    break;
            }

            Log.Information("Proxy mode: {Mode} {Address}", current.Mode, _proxy.Custom?.Uri);
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to apply proxy settings");
        }
        finally
        {
            _ = _applyLock.Release();
        }
    }

    private async Task<string> DecryptPasswordAsync(ProxySettings proxySettings)
    {
        if (proxySettings.EncryptedPassword.Length == 0)
            return "";

        try
        {
            return await _settings.DecryptSecretAsync(proxySettings.EncryptedPassword);
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to decrypt proxy password, it has to be entered again");
            return "";
        }
    }
}
