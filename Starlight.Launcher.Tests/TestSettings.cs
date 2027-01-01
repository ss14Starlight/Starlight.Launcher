using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Tests;

internal static class TestSettings
{
    public static SettingsService Create(DirectoryInfo dir, AppSettings? settings = null, ILoginKeyProvider? keys = null)
    {
        var path = Path.Combine(dir.FullName, "settings.json");
        File.WriteAllText(path, JsonSerializer.Serialize((settings ?? new AppSettings()) with { DirLauncherData = dir.FullName }));
        var service = new SettingsService(NullLogger<SettingsService>.Instance, keys!, path);
        Assert.Equal(dir.FullName, service.GetSettings().DirLauncherData);
        return service;
    }
}
