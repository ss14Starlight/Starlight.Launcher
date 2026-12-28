using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.Helpers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Starlight.Launcher.Services.EngineManager;

public sealed partial class EngineManagerDynamic
{
    private const string BuildsManifestKind = "builds";
    private const string ModulesManifestKind = "modules";

    private string GetSavedManifestPath(string kind, UrlFallbackSet baseUrl)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(GetCdnKey(baseUrl)));
        var name = $"{kind}-{Convert.ToHexString(hash)[..16].ToLowerInvariant()}.json";
        return Path.Combine(_settings.GetSettings().DirEngineManifests, name);
    }

    private static string GetCdnKey(UrlFallbackSet baseUrl) => string.Join('|', baseUrl.Urls);

    private static async Task SaveManifestAsync<T>(string path, T manifest) where T : class
    {
        try
        {
            await Task.Run(() => AtomicFile.Write(path, JsonSerializer.SerializeToUtf8Bytes(manifest, JsonSerializerOptions.Web)));
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to save CDN manifest {Path}", path);
        }
    }

    private static async Task<T?> LoadManifestAsync<T>(string path) where T : class
    {
        try
        {
            return await Task.Run(() => File.Exists(path)
                ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonSerializerOptions.Web)
                : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warning(e, "Failed to read saved CDN manifest {Path}", path);
            return null;
        }
    }

    private async Task<EngineModuleManifest?> LoadSavedModuleManifestAsync()
    {
        var paths = _cdns.Cdns
            .Select(cdn => GetSavedManifestPath(ModulesManifestKind, cdn.BaseUrl))
            .OrderByDescending(File.GetLastWriteTimeUtc);

        foreach (var path in paths)
        {
            if (await LoadManifestAsync<EngineModuleManifest>(path) is { Modules: not null } manifest)
                return manifest;
        }

        return null;
    }
}
