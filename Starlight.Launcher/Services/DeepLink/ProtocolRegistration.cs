using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Serilog;
using Starlight.Launcher.Services.Settings;

namespace Starlight.Launcher.Services.DeepLink;

internal static class ProtocolRegistration
{
    internal const string Scheme = "starlight";
    private const string ProgId = "Starlight.Launcher.Protocol";
    private const string AppRegName = "Starlight.Launcher";
    private const string PreviousHandlersKey = $@"Software\{AppRegName}\PreviousHandlers";

    private static readonly string[] _gameSchemes = ["ss14", "ss14s"];

    internal static readonly string[] Schemes = [Scheme, .. _gameSchemes];

    internal static bool IsHandledScheme(string scheme)
        => Schemes.Any(s => s.Equals(scheme, StringComparison.OrdinalIgnoreCase));

    /// <param name="claimGameLinks">
    /// Take ss14:// and ss14s:// over from other launchers. If false, they are given back to the previous handler.
    /// </param>
    public static void RegisterWindows(bool claimGameLinks)
    {
        if (!OperatingSystem.IsWindows() || Environment.ProcessPath is not { } exePath)
            return;

        RegisterWindows(Registry.CurrentUser, exePath, claimGameLinks);
    }

    [SupportedOSPlatform("windows")]
    internal static void RegisterWindows(RegistryKey root, string exePath, bool claimGameLinks)
    {
        try
        {
            var command = $"\"{exePath}\" \"%1\"";

            if (!claimGameLinks)
            {
                foreach (var scheme in _gameSchemes)
                    ReleaseScheme(root, scheme, command);
            }

            var schemes = (claimGameLinks ? Schemes : [Scheme])
                .Where(scheme => !ShouldYieldTo(scheme, GetSchemeCommand(root, scheme), command))
                .ToArray();

            if (schemes.Length == 0)
                return;

            using (var progIdKey = root.CreateSubKey($@"Software\Classes\{ProgId}"))
            {
                progIdKey.SetValue("", "Starlight Launcher Protocol");
                using var iconKey = progIdKey.CreateSubKey("DefaultIcon");
                iconKey.SetValue("", $"\"{exePath}\",0");
                using var commandKey = progIdKey.CreateSubKey(@"shell\open\command");
                commandKey.SetValue("", command);
            }

            using (var capsKey = root.CreateSubKey($@"Software\{AppRegName}\Capabilities"))
            {
                capsKey.SetValue("ApplicationName", "Starlight Launcher");
                capsKey.SetValue("ApplicationDescription", "Starlight Launcher");
                using var urlAssoc = capsKey.CreateSubKey("URLAssociations");
                foreach (var scheme in schemes)
                    urlAssoc.SetValue(scheme, ProgId);
            }

            using (var registeredApps = root.CreateSubKey(@"Software\RegisteredApplications"))
            {
                registeredApps.SetValue(AppRegName, $@"Software\{AppRegName}\Capabilities");
            }

            foreach (var scheme in schemes)
            {
                RememberPreviousHandler(root, scheme, exePath);

                using var schemeKey = root.CreateSubKey($@"Software\Classes\{scheme}");
                schemeKey.SetValue("", $"URL:{scheme} Protocol");
                schemeKey.SetValue("URL Protocol", "");
                using var directIconKey = schemeKey.CreateSubKey("DefaultIcon");
                directIconKey.SetValue("", $"\"{exePath}\",0");
                using var directCommandKey = schemeKey.CreateSubKey(@"shell\open\command");
                directCommandKey.SetValue("", command);
            }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to register {schemes} protocol handlers (Windows)", Schemes);
        }
    }

    [SupportedOSPlatform("windows")]
    private static string? GetSchemeCommand(RegistryKey root, string scheme)
    {
        using var key = root.OpenSubKey($@"Software\Classes\{scheme}\shell\open\command");
        return key?.GetValue("") as string;
    }

    [SupportedOSPlatform("windows")]
    private static void RememberPreviousHandler(RegistryKey root, string scheme, string exePath)
    {
        if (GetSchemeCommand(root, scheme) is not { } previous
            || ExtractExe(previous) is not { } holder
            || Path.GetFileName(holder).Equals(Path.GetFileName(exePath), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        using var backupKey = root.CreateSubKey(PreviousHandlersKey);
        backupKey.SetValue(scheme, previous);
    }

    [SupportedOSPlatform("windows")]
    private static void ReleaseScheme(RegistryKey root, string scheme, string ourCommand)
    {
        using (var urlAssoc = root.OpenSubKey($@"Software\{AppRegName}\Capabilities\URLAssociations", writable: true))
            urlAssoc?.DeleteValue(scheme, throwOnMissingValue: false);

        using var backupKey = root.OpenSubKey(PreviousHandlersKey, writable: true);
        var previous = backupKey?.GetValue(scheme) as string;

        if (string.Equals(GetSchemeCommand(root, scheme), ourCommand, StringComparison.OrdinalIgnoreCase))
        {
            if (previous is not null && ExtractExe(previous) is { } holder && File.Exists(holder))
            {
                using var iconKey = root.CreateSubKey($@"Software\Classes\{scheme}\DefaultIcon");
                iconKey.SetValue("", $"\"{holder}\",0");
                using var commandKey = root.CreateSubKey($@"Software\Classes\{scheme}\shell\open\command");
                commandKey.SetValue("", previous);
                Log.Information("Gave {scheme}:// back to {holder}", scheme, holder);
            }
            else
            {
                root.DeleteSubKeyTree($@"Software\Classes\{scheme}", throwOnMissingSubKey: false);
                Log.Information("Unregistered {scheme}://", scheme);
            }
        }

        backupKey?.DeleteValue(scheme, throwOnMissingValue: false);
    }

    private static string? ExtractExe(string command)
    {
        if (command.StartsWith('"'))
        {
            var end = command.IndexOf('"', 1);
            return end > 1 ? command[1..end] : null;
        }

        var extension = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return extension > 0 ? command[..(extension + 4)] : null;
    }

    public static void RegisterLinux()
    {
        if (!OperatingSystem.IsLinux())
            return;

        if (InstallKindDetector.Current is InstallKind.Flatpak or InstallKind.Deb or InstallKind.Pacman or InstallKind.Rpm)
            return;

        try
        {
            var exePath = Environment.GetEnvironmentVariable("APPIMAGE") ?? Environment.ProcessPath;
            if (exePath is null)
                return;

            var desktopDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "applications");
            _ = Directory.CreateDirectory(desktopDir);

            var desktopPath = Path.Combine(desktopDir, "starlight-launcher.desktop");

            var desktopContent =
                "[Desktop Entry]\n"
                    + "Type=Application\n"
                    + "Name=Starlight Launcher\n"
                    + "Comment=Starlight Launcher for Space Station 14\n"
                    + $"Exec=\"{exePath}\" %u\n"
                    + "Terminal=false\n"
                    + "Categories=Game;\n"
                    + "Keywords=game;gaming;launcher;multiplayer;ss14;\n"
                    + "SingleMainWindow=true\n"
                    + "StartupWMClass=Starlight.Launcher\n"
                    + $"MimeType={string.Concat(Schemes.Select(s => $"x-scheme-handler/{s};"))}\n";

            var existing = File.Exists(desktopPath) ? File.ReadAllText(desktopPath) : null;
            if (existing == desktopContent)
                return;

            if (ShouldYieldTo(Scheme, existing, desktopContent) || (existing is null && ShouldYieldToSystemDesktopEntry()))
                return;

            File.WriteAllText(desktopPath, desktopContent);

            RunBestEffort("update-desktop-database", desktopDir);
            foreach (var scheme in Schemes)
                RunBestEffort("xdg-mime", $"default starlight-launcher.desktop x-scheme-handler/{scheme}");
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Failed to self-register {schemes} protocol handlers (Linux)", Schemes);
        }
    }

    private static bool ShouldYieldTo(string scheme, string? existing, string ours)
    {
#if DEBUG
        if (existing is null || existing == ours || IsForced())
            return false;

        var holder = ExtractQuotedExe(existing);
        if (holder is null || !File.Exists(holder))
            return false;

        Log.Information("Debug build: leaving {scheme}:// registered to {holder}; set {env}=1 to take it over",
            scheme, holder, ForceRegisterEnvVar);
        return true;
#else
        // Release builds always take the handler over.
        _ = scheme;
        _ = existing;
        _ = ours;
        return false;
#endif
    }

    private static bool ShouldYieldToSystemDesktopEntry()
    {
#if DEBUG
        if (IsForced())
            return false;

        var dataDirs = Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } dirs
            ? dirs.Split(':', StringSplitOptions.RemoveEmptyEntries)
            : ["/usr/local/share", "/usr/share"];

        foreach (var dir in dataDirs)
        {
            foreach (var name in new[] { "starlight-launcher.desktop", "io.github.ss14Starlight.Launcher.desktop" })
            {
                var path = Path.Combine(dir, "applications", name);
                if (!File.Exists(path))
                    continue;

                Log.Information("Debug build: leaving {scheme}:// to installed {path}; set {env}=1 to take it over",
                    Scheme, path, ForceRegisterEnvVar);
                return true;
            }
        }
#endif
        return false;
    }

#if DEBUG
    private const string ForceRegisterEnvVar = "STARLIGHT_REGISTER_PROTOCOL";

    private static bool IsForced() => Environment.GetEnvironmentVariable(ForceRegisterEnvVar) == "1";

    private static string? ExtractQuotedExe(string text)
    {
        var start = text.IndexOf('"');
        if (start < 0)
            return null;

        var end = text.IndexOf('"', start + 1);
        return end > start ? text[(start + 1)..end] : null;
    }
#endif

    private static void RunBestEffort(string fileName, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = args,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            _ = p?.WaitForExit(5000);
        }
        catch
        {
        }
    }
}
