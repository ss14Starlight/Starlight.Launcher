using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using SpaceWizards.Sodium;

namespace Starlight.Launcher.Services.Settings;

public partial class LauncherUpdater
{
    internal const string RunInstallerArgument = "--run-installer";

    private static async Task RunWindowsInstaller(string installerPath)
    {
        var exePath = Environment.ProcessPath ?? throw new InvalidOperationException("Launcher path is unknown.");
        await RunElevated(exePath, RunInstallerArgument, installerPath);
        Environment.Exit(0);
    }

    internal static int RunVerifiedInstaller(string installerPath)
    {
        if (!OperatingSystem.IsWindows())
            return 1;

        try
        {
            var dir = CreateProtectedFolder();
            var installer = Path.Combine(dir, Path.GetFileName(installerPath));
            try
            {
                CopyVerifiedInstaller(installerPath, installer, GetReleasePublicKey());

                _ = MoveFileEx(installer, null, MoveFileDelayUntilReboot);
                _ = MoveFileEx(dir, null, MoveFileDelayUntilReboot);

                using var process = Process.Start(new ProcessStartInfo(installer)
                {
                    UseShellExecute = false,
                    WorkingDirectory = dir,
                })
                    ?? throw new InvalidOperationException("Failed to start the installer.");
            }
            catch
            {
                TryDeleteDirectory(dir);
                throw;
            }

            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return e.HResult;
        }
    }

    internal static void CopyVerifiedInstaller(string source, string destination, MinisignVerifier.PublicKeyInfo publicKey)
    {
        var signature = File.ReadAllText(source + SignatureExtension);
        var hash = new byte[MinisignVerifier.HashLength];

        using (var src = File.OpenRead(source))
        using (var dst = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            CryptoGenericHashBlake2B.State blake2b;
            _ = CryptoGenericHashBlake2B.Init(ref blake2b, [], MinisignVerifier.HashLength);

            var buffer = new byte[81920];
            int read;
            while ((read = src.Read(buffer)) > 0)
            {
                dst.Write(buffer, 0, read);
                _ = CryptoGenericHashBlake2B.Update(ref blake2b, buffer.AsSpan(0, read));
            }

            _ = CryptoGenericHashBlake2B.Final(ref blake2b, hash);
        }

        try
        {
            VerifyTrustedComment(Path.GetFileName(source), MinisignVerifier.Verify(publicKey, signature, hash));
        }
        catch
        {
            TryDelete(destination);
            throw;
        }
    }

    [SupportedOSPlatform("windows")]
    private static string CreateProtectedFolder()
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", $"starlight-update-{Guid.NewGuid():N}");

        _ = AdministratorsOnly().CreateDirectory(path);
        return path;
    }

    [SupportedOSPlatform("windows")]
    internal static DirectorySecurity AdministratorsOnly()
    {
        var administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.SetOwner(administrators);
        foreach (var sid in new[] { administrators, system })
        {
            security.AddAccessRule(new FileSystemAccessRule(
                sid,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
        }

        return security;
    }

    private const uint MoveFileDelayUntilReboot = 0x4;

    [LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveFileEx(string existingFileName, string? newFileName, uint flags);
}
