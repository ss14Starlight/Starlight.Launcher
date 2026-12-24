using System.Security.AccessControl;
using System.Security.Principal;
using Serilog;

namespace Starlight.Launcher.Services.GameData;

/// <summary>
///     Forbids executing files from the folder game servers can write to. Not a guarantee, only one more obstacle.
///     Windows only: files written on other systems are not executable to begin with.
/// </summary>
internal static class GameDataExecuteBlock
{
    public static void Apply()
    {
        if (!OperatingSystem.IsWindows())
            return;

        // Only "data" itself: official launcher keeps its engines next to it, and those have to run.
        var path = ExecutableScanner.GetGameDataDirectory();

        try
        {
            if (ApplyTo(path))
                Log.Information("Blocked execution of files in game data directory {Path}", path);
        }
        catch (Exception e)
        {
            Log.Warning(e, "Can't block execution of files in game data directory {Path}", path);
        }
    }

    /// <returns>False if the block was already there.</returns>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static bool ApplyTo(string path)
    {
        var directory = Directory.CreateDirectory(path);
        var security = directory.GetAccessControl(AccessControlSections.Access);

        var rule = new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.WorldSid, null),
            FileSystemRights.ExecuteFile,
            InheritanceFlags.ObjectInherit,
            PropagationFlags.InheritOnly,
            AccessControlType.Deny);

        // Setting permissions rewrites every existing file, so don't repeat it on each launch.
        var exists = security
            .GetAccessRules(includeExplicit: true, includeInherited: false, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Any(r => r.AccessControlType == rule.AccessControlType
                && r.IdentityReference == rule.IdentityReference
                && r.FileSystemRights.HasFlag(rule.FileSystemRights)
                && r.InheritanceFlags.HasFlag(rule.InheritanceFlags)
                && !r.PropagationFlags.HasFlag(PropagationFlags.NoPropagateInherit));

        if (exists)
            return false;

        security.AddAccessRule(rule);
        directory.SetAccessControl(security);
        return true;
    }
}
