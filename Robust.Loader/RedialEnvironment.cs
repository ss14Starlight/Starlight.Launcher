// File is also compiled into Starlight.Launcher.Tests, where implicit usings make these redundant.
#pragma warning disable IDE0005
using System;
using System.Collections.Generic;
using System.Linq;
#pragma warning restore IDE0005

namespace Robust.Loader;

internal static class RedialEnvironment
{
    private static readonly string[] _prefixes = [
        "ROBUST_AUTH_",
        "ROBUST_MODULE_",
        "ROBUST_RENDERDOC_",
        "STARLIGHT_AUTH_",
    ];

    private static readonly string[] _names = [
        // Launcher config.
        "SS14_LOADER_CONTENT_DB",
        "SS14_LOADER_CONTENT_VERSION",
        "SS14_LOADER_OVERLAY_ZIP",
        "SS14_DISABLE_SIGNING",
        "SS14_LAUNCHER_PATH",
        "SS14_LOG_CLIENT",

        // Development options.
        "TRACY_ONLY_LOCALHOST",
        "TRACY_ONLY_IPV4",

        // .NET config
        "DOTNET_MULTILEVEL_LOOKUP",

        // .NET crash dumps.
        "DOTNET_DbgEnableMiniDump",
        "DOTNET_DbgMiniDumpType",
        "DOTNET_DbgMiniDumpName",
        "DOTNET_CreateDumpDiagnostics",
        "DOTNET_EnableCrashReport",

        // .NET performance config.
        "DOTNET_TieredPGO",
        "DOTNET_TC_QuickJitForLoops",
        "DOTNET_ReadyToRun",
        "DOTNET_gcServer",
    ];

    private const string ProxyMarker = "STARLIGHT_LAUNCHER_PROXY";

    private static readonly string[] _proxyNames = ["http_proxy", "https_proxy", "all_proxy", "no_proxy", ProxyMarker];

    public static void Clear(IDictionary<string, string?> environment)
    {
        foreach (var name in environment.Keys.Where(ShouldClear).ToArray())
            environment.Remove(name);

        if (!environment.ContainsKey(ProxyMarker))
            return;

        foreach (var name in _proxyNames)
            environment.Remove(name);
    }

    private static bool ShouldClear(string name)
        => _names.Contains(name, StringComparer.OrdinalIgnoreCase)
            || _prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}
