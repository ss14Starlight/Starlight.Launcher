using System.Net;
using System.Net.Sockets;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Services.Network;

/// <summary>
/// Proxy of every HTTP client in the launcher. Can be switched while the clients are in use:
/// they ask for the proxy on each request.
/// </summary>
public sealed class LauncherProxy(IWebProxy system) : IWebProxy
{
    private sealed record State(ProxyMode Mode, ProxyAddress? Address);

    private readonly IWebProxy _system = system;
    private volatile State _state = new(ProxyMode.System, null);

    /// <summary>
    /// The custom proxy, null in other modes.
    /// </summary>
    public ProxyAddress? Custom => _state is { Mode: ProxyMode.Custom } state ? state.Address : null;

    // HTTP handlers read this property only once, so the returned object has to follow the changes itself.
    public ICredentials? Credentials
    {
        get => new CurrentCredentials(this);
        set => throw new NotSupportedException();
    }

    public void UseSystem() => _state = new(ProxyMode.System, null);

    public void UseNone() => _state = new(ProxyMode.None, null);

    public void UseCustom(ProxyAddress address) => _state = new(ProxyMode.Custom, address);

    public Uri? GetProxy(Uri destination)
    {
        var state = _state;
        return state.Mode switch
        {
            ProxyMode.System => _system.GetProxy(destination),
            ProxyMode.Custom when !IsLocal(destination) => state.Address!.Uri,
            _ => null,
        };
    }

    public bool IsBypassed(Uri host)
        => _state.Mode switch
        {
            ProxyMode.System => _system.IsBypassed(host),
            ProxyMode.Custom => IsLocal(host),
            _ => true,
        };

    private static bool IsLocal(Uri uri)
    {
        if (uri.IsLoopback)
            return true;

        if (!IPAddress.TryParse(uri.IdnHost, out var ip))
            return false;

        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();

        if (ip.AddressFamily != AddressFamily.InterNetwork)
            return ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal;

        var b = ip.GetAddressBytes();
        return b[0] is 10 or 127
            || (b[0] == 172 && b[1] is >= 16 and <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254);
    }

    private sealed class CurrentCredentials(LauncherProxy owner) : ICredentials
    {
        public NetworkCredential? GetCredential(Uri uri, string authType)
        {
            var state = owner._state;
            return state.Mode switch
            {
                ProxyMode.System => owner._system.Credentials?.GetCredential(uri, authType),
                ProxyMode.Custom when state.Address is { Username.Length: > 0 } address && address.Uri == uri
                    => new NetworkCredential(address.Username, address.Password),
                _ => null,
            };
        }
    }
}
