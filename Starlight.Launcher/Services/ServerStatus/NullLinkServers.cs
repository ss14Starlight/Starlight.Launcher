using System.Net.Http.Json;
using System.Text.Json;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.Services.DeepLink;
using Starlight.Launcher.Services.EngineManager;
using Starlight.Launcher.Services.Settings;

namespace Starlight.Launcher.Services.ServerStatus;

/// <summary>
///     Knows which servers belong to NullLink and are therefore trusted.
/// </summary>
public sealed class NullLinkServers(HttpClient http, SettingsService settings)
{
    private static readonly TimeSpan _cacheTime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private HashSet<string>? _keys;
    private long _refreshAfter;

    internal TimeSpan FailureCacheTime { get; init; } = TimeSpan.FromMinutes(1);

    private string CachePath => Path.Combine(settings.GetSettings().DirLauncherData, "nulllink-servers.json");

    public async Task<EngineLaunchTrust> GetTrustAsync(string address, CancellationToken cancel = default)
    {
        if (IsLocal(address))
            return EngineLaunchTrust.AskPlayer;

        return await ContainsAsync(address, cancel) ? EngineLaunchTrust.NullLink : EngineLaunchTrust.Untrusted;
    }

    internal static bool IsLocal(string address)
        => UriHelper.TryParseSs14Uri(address, out var uri) && UriHelper.GetServerApiAddress(uri).IsLoopback;

    internal static HashSet<string> BuildKeys(IEnumerable<string?> addresses)
        => [.. addresses.Select(LauncherCommands.GetServerKey).OfType<string>()];

    private async Task<bool> ContainsAsync(string address, CancellationToken cancel)
    {
        if (LauncherCommands.GetServerKey(address) is not { } key)
            return false;

        await _lock.WaitAsync(cancel);
        try
        {
            if (Environment.TickCount64 >= _refreshAfter)
                await RefreshAsync(cancel);

            return _keys?.Contains(key) ?? false;
        }
        finally
        {
            _ = _lock.Release();
        }
    }

    private async Task RefreshAsync(CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(_requestTimeout);

        List<string> addresses;
        try
        {
            var url = new Uri(new Uri(settings.GetSettings().StarlightAPIUrl), "api/servers");
            var servers = await http.GetFromJsonAsync<List<ServerEntry>>(url, timeout.Token) ?? [];
            addresses = [.. servers.Select(s => s.ConnectionString).OfType<string>()];
        }
        catch (Exception e) when (!cancel.IsCancellationRequested)
        {
            Log.Warning(e, "Failed to load the NullLink server list, using the last known one");
            _keys ??= LoadCache();
            _refreshAfter = Environment.TickCount64 + (long)FailureCacheTime.TotalMilliseconds;
            return;
        }

        _keys = BuildKeys(addresses);
        _refreshAfter = Environment.TickCount64 + (long)_cacheTime.TotalMilliseconds;
        SaveCache(addresses);
    }

    private HashSet<string>? LoadCache()
    {
        try
        {
            return File.Exists(CachePath)
                ? BuildKeys(JsonSerializer.Deserialize<List<string>>(File.ReadAllText(CachePath)) ?? [])
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warning(e, "Failed to read the saved NullLink server list");
            return null;
        }
    }

    private void SaveCache(List<string> addresses)
    {
        try
        {
            var temp = CachePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(addresses));
            File.Move(temp, CachePath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning(e, "Failed to save the NullLink server list");
        }
    }

    private sealed record ServerEntry(string? ConnectionString);
}
