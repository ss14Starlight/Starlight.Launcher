namespace Starlight.Launcher.UI.Models.Settings;

public enum ProxyMode
{
    /// <summary>
    /// Proxy configured in the operating system or in environment variables.
    /// </summary>
    System = 0,

    /// <summary>
    /// Always connect directly.
    /// </summary>
    None = 1,

    /// <summary>
    /// Proxy from <see cref="ProxySettings.Address"/>.
    /// </summary>
    Custom = 2,
}

public sealed record ProxySettings
{
    public ProxyMode Mode { get; init; }

    /// <summary>
    /// Proxy URL without credentials, see <see cref="ProxyAddress"/>.
    /// </summary>
    public string Address { get; init; } = "";

    public string Username { get; init; } = "";

    /// <summary>
    /// Base64 of the password encrypted with the key that protects logins. Empty means no password.
    /// </summary>
    public string EncryptedPassword { get; init; } = "";
}
