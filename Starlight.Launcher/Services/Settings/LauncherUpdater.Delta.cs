using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Utility;
using SpaceWizards.Sodium;
using Starlight.Launcher.Services.Settings.Delta;
using Starlight.Launcher.UI.Models.LauncherUpdater;

namespace Starlight.Launcher.Services.Settings;

public partial class LauncherUpdater
{
    internal const string ApplyDeltaArgument = "--apply-delta";
    internal const string RecoverDeltaArgument = "--recover-delta";

    internal const string UninstallKeyName = "{7168EE69-1ED3-458C-AE24-A189E255112D}}_is1";

    private const string DeltaFolderPrefix = "delta-";
    private const string DeltaManifestFile = "manifest.json";
    private const string DeltaSignatureFile = "manifest.minisig";

    private const int MaxRangeGap = 64 * 1024;

    private bool _deltaFailed;

    private static string s_rid
        => OperatingSystem.IsWindows() ? "win-x64"
            : !OperatingSystem.IsMacOS() ? "linux-x64"
            : RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "osx-arm64" : "osx-x64";

    private static bool s_supportsDelta
        => InstallKindDetector.Current is InstallKind.WindowsInstaller or InstallKind.MacBundle or InstallKind.Tarball;

    private static DeltaPackage? PickDelta(IReadOnlyList<ReleaseAsset> assets, string version)
    {
        if (!s_supportsDelta)
            return null;

        var manifestName = DeltaManifest.GetManifestName(s_rid, version);
        var packName = manifestName[..^DeltaManifest.ManifestExtension.Length] + DeltaManifest.PackExtension;

        return assets.FirstOrDefault(a => a.Name == manifestName) is { } manifest && assets.FirstOrDefault(a => a.Name == packName) is { } pack
            ? new DeltaPackage(manifest, pack)
            : null;
    }

    private static string GetInstallRoot()
        => OperatingSystem.IsMacOS() ? GetMacAppBundleRoot(AppContext.BaseDirectory) : AppContext.BaseDirectory;

    private async Task<string?> TryDownloadDelta(ReleaseAsset asset, CancellationToken ct)
    {
        if (asset.Delta is not { } delta || _deltaFailed)
            return null;

        if (OperatingSystem.IsWindows() && IsGameLoaderRunning())
        {
            _logger.LogInformation("A game client is running, downloading the full installer instead of the delta update.");
            return null;
        }

        if (DeltaInstaller.HasInterrupted(GetInstallRoot()))
        {
            _logger.LogWarning("Previous delta update was interrupted and not undone, downloading the full package.");
            return null;
        }

        var dir = Path.Combine(GetUpdateFolder(), DeltaFolderPrefix + Guid.NewGuid().ToString("N"));
        var completed = false;
        try
        {
            _ = Directory.CreateDirectory(dir);
            await DownloadDeltaManifest(delta.Manifest, dir, ct);
            var manifest = ReadVerifiedManifest(dir, GetReleasePublicKey());

            var changed = await Task.Run(() => DeltaInstaller.FindChanged(manifest, GetInstallRoot(), ct), ct);
            var size = changed.DistinctBy(f => f.Offset).Sum(f => (long)f.Length);
            if (size > asset.Size / 2)
            {
                _logger.LogInformation("Delta update would be {Size} bytes, downloading the full {FullSize} instead.", size, asset.Size);
                return null;
            }

            _logger.LogInformation("Downloading delta update: {Count} files, {Size} bytes instead of {FullSize}.", changed.Count, size, asset.Size);
            await DownloadDeltaFiles(delta.Pack.DownloadUrl, changed, dir, ct);
            completed = true;
            return dir;
        }
        catch (Exception e) when (e is not OperationCanceledException and not DownloadStalledException)
        {
            _logger.LogWarning(e, "Delta update failed, downloading the full package.");
            return null;
        }
        finally
        {
            if (!completed)
                TryDeleteDirectory(dir);
        }
    }

    private static bool IsGameLoaderRunning()
    {
        var processes = Process.GetProcessesByName("Robust.Loader");
        foreach (var process in processes)
            process.Dispose();

        return processes.Length > 0;
    }

    private async Task DownloadDeltaManifest(ReleaseAsset manifest, string dir, CancellationToken ct)
    {
        if (manifest.SignatureUrl is null)
            throw new InvalidOperationException($"The release has no signature for {manifest.Name}.");

        await File.WriteAllTextAsync(Path.Combine(dir, DeltaSignatureFile), await DownloadSignature(manifest.SignatureUrl, ct), ct);
        _ = await DownloadAndVerify(manifest, Path.Combine(dir, DeltaManifestFile), ct, reportProgress: false);
    }

    internal static DeltaManifest ReadVerifiedManifest(string dir, MinisignVerifier.PublicKeyInfo publicKey)
    {
        var json = File.ReadAllBytes(Path.Combine(dir, DeltaManifestFile));
        var hash = new byte[MinisignVerifier.HashLength];
        _ = CryptoGenericHashBlake2B.Hash(hash, json, []);

        var signature = File.ReadAllText(Path.Combine(dir, DeltaSignatureFile));
        var trustedComment = MinisignVerifier.Verify(publicKey, signature, hash);

        var manifest = DeltaManifest.Parse(json);
        VerifyTrustedComment(DeltaManifest.GetManifestName(s_rid, manifest.Version), trustedComment);
        return manifest;
    }

    internal async Task DownloadDeltaFiles(string packUrl, IReadOnlyList<DeltaFile> files, string dir, CancellationToken ct)
    {
        var parts = files.DistinctBy(f => f.Offset).OrderBy(f => f.Offset).ToList();
        var total = parts.Sum(f => (long)f.Length);
        long downloaded = 0;
        DownloadProgress?.Invoke((0, total));

        foreach (var range in GroupRanges(parts))
        {
            var position = range[0].Offset;
            var end = range[^1].Offset + range[^1].Length;

            using var request = CreateGetRequest(packUrl);
            request.Headers.Range = new RangeHeaderValue(position, end - 1);
            using var response = await SendDownloadRequest(request, ct);
            _ = response.EnsureSuccessStatusCode();
            if (response.StatusCode != HttpStatusCode.PartialContent || response.Content.Headers.ContentRange?.From != position)
                throw new InvalidDataException("The server does not support partial downloads.");

            await using var src = new StallTimeoutStream(await response.Content.ReadAsStreamAsync(ct), StallTimeout);
            var buffer = new byte[81920];
            foreach (var file in range)
            {
                while (position < file.Offset)
                {
                    var gap = (int)Math.Min(buffer.Length, file.Offset - position);
                    await src.ReadExactlyAsync(buffer.AsMemory(0, gap), ct);
                    position += gap;
                }

                var compressed = new byte[file.Length];
                var filled = 0;
                while (filled < compressed.Length)
                {
                    var read = await src.ReadAsync(compressed.AsMemory(filled, Math.Min(buffer.Length, compressed.Length - filled)), ct);
                    if (read == 0)
                        throw new EndOfStreamException();

                    filled += read;
                    downloaded += read;
                    DownloadProgress?.Invoke((downloaded, total));
                }

                position += file.Length;
                await Unpack(compressed, file, Path.Combine(dir, file.Sha256), ct);
            }
        }
    }

    internal static List<List<DeltaFile>> GroupRanges(IEnumerable<DeltaFile> parts)
    {
        var ranges = new List<List<DeltaFile>>();
        foreach (var part in parts)
        {
            if (ranges.LastOrDefault() is { } last && part.Offset - (last[^1].Offset + last[^1].Length) <= MaxRangeGap)
                last.Add(part);
            else
                ranges.Add([part]);
        }

        return ranges;
    }

    private static async Task Unpack(byte[] compressed, DeltaFile file, string path, CancellationToken ct)
    {
        await using var src = new ZstandardStream(new MemoryStream(compressed), CompressionMode.Decompress);
        await using var dst = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        var buffer = new byte[81920];
        long size = 0;
        int read;
        while ((read = await src.ReadAsync(buffer, ct)) > 0)
        {
            size += read;
            if (size > file.Size)
                break;

            sha.AppendData(buffer, 0, read);
            await dst.WriteAsync(buffer.AsMemory(0, read), ct);
        }

        if (size != file.Size || !DeltaInstaller.HashEquals(sha.GetHashAndReset(), file))
            throw new InvalidDataException($"Checksum mismatch for {file.Path}.");
    }

    public static bool IsDelta(string downloadedPath) => Directory.Exists(downloadedPath);

    public async Task ApplyDeltaAndRestart(string deltaDir)
    {
        var installDir = GetInstallRoot();
        var exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, LauncherExecutableName);

        try
        {
            if (OperatingSystem.IsWindows() && !DeltaInstaller.CanWrite(installDir))
                await RunElevated(exePath, ApplyDeltaArgument, deltaDir);
            else
                await Task.Run(() => InstallDelta(deltaDir, installDir));
        }
        catch (Exception e) when (e is not Win32Exception { NativeErrorCode: ErrorCancelled })
        {
            _deltaFailed = true;
            _logger.LogError(e, "Failed to install the delta update.");
            throw new DeltaUpdateException(e);
        }

        _logger.LogInformation("Delta update is installed, restarting.");

        if (OperatingSystem.IsWindows())
        {
            _ = Process.Start(new ProcessStartInfo { FileName = exePath, UseShellExecute = false });
        }
        else
        {
            var app = Quote(Path.TrimEndingDirectorySeparator(installDir));
            var launch = OperatingSystem.IsMacOS()
                ? $"xattr -dr com.apple.quarantine {app} 2>/dev/null; exec open {app}"
                : $"exec {Quote(exePath)}";

            RunDetachedShellScript($"""
                while kill -0 {Environment.ProcessId} 2>/dev/null; do sleep 0.2; done
                {launch}
                """);
        }

        Environment.Exit(0);
    }

    private const int ErrorCancelled = 1223;

    private static async Task RunElevated(string exePath, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(exePath, arguments)
        {
            UseShellExecute = true,
            Verb = "runas",
        })
            ?? throw new InvalidOperationException("Failed to start the update process.");

        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"The update process failed with code 0x{process.ExitCode:X8}.");
    }

    internal static int RunApplyDelta(string deltaDir)
    {
        try
        {
            InstallDelta(deltaDir, GetInstallRoot());
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return e.HResult;
        }
    }

    internal static bool RecoverInterruptedDelta(string[] args)
    {
        try
        {
            var installDir = GetInstallRoot();
            if (!DeltaInstaller.HasInterrupted(installDir))
                return false;

            var exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, LauncherExecutableName);
            if (OperatingSystem.IsWindows() && !DeltaInstaller.CanWrite(installDir))
                RunElevated(exePath, RecoverDeltaArgument).GetAwaiter().GetResult();
            else
                _ = DeltaInstaller.RollBackInterrupted(installDir);

            if (DeltaInstaller.HasInterrupted(installDir))
                return false;

            using var process = Process.Start(OperatingSystem.IsMacOS()
                ? new ProcessStartInfo("open", ["-n", Path.TrimEndingDirectorySeparator(installDir)])
                : new ProcessStartInfo(exePath, args) { UseShellExecute = false });
            return process is not null;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return false;
        }
    }

    internal static int RunRecoverDelta()
    {
        try
        {
            _ = DeltaInstaller.RollBackInterrupted(GetInstallRoot());
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return e.HResult;
        }
    }

    private static void InstallDelta(string deltaDir, string installDir)
    {
        var manifest = ReadVerifiedManifest(deltaDir, GetReleasePublicKey());
        DeltaInstaller.Apply(manifest, deltaDir, installDir);

        if (OperatingSystem.IsWindows())
            UpdateUninstallEntry(manifest.Version, installDir);
    }

    [SupportedOSPlatform("windows")]
    private static void UpdateUninstallEntry(string version, string installDir)
    {
        const string KeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + UninstallKeyName;

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(KeyPath, writable: true);
            if (key?.GetValue("InstallLocation") is not string location
                || !string.Equals(Path.TrimEndingDirectorySeparator(location), Path.TrimEndingDirectorySeparator(installDir), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (key.GetValue("DisplayVersion") is string { Length: > 0 } oldVersion && key.GetValue("DisplayName") is string name)
                key.SetValue("DisplayName", name.Replace(oldVersion, version));

            key.SetValue("DisplayVersion", version);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
        }
    }

    private void CleanupDeltaLeftovers()
    {
        if (!s_supportsDelta)
            return;

        var updates = GetUpdateFolder();
        if (Directory.Exists(updates))
        {
            foreach (var dir in Directory.GetDirectories(updates, DeltaFolderPrefix + "*"))
                TryDeleteDirectory(dir);
        }

        var installDir = GetInstallRoot();
        DeltaInstaller.CleanupLeftovers(installDir);
        if (DeltaInstaller.HasInterrupted(installDir))
            _logger.LogError("A delta update was interrupted and could not be undone, launcher files may be from different versions.");
    }
}
