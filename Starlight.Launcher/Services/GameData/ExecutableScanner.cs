using System.Buffers;
using System.Collections.Concurrent;
using System.IO.Enumeration;
using System.Text;
using Starlight.Launcher.UI.Models.GameData;

namespace Starlight.Launcher.Services.GameData;

/// <summary>
///     Finds executables for any platform in the folder game servers can write to.
///     Nothing legitimate puts them there, so a file built for another OS is just as suspicious.
/// </summary>
internal static class ExecutableScanner
{
    private const string ChangelogPrefix = "changelog_last_seen_";

    private static readonly HashSet<string> _extensions =
    [
        with(StringComparer.OrdinalIgnoreCase),
        // Windows binaries, installers and shell files
        ".exe", ".dll", ".com", ".scr", ".pif", ".cpl", ".sys", ".drv", ".ocx", ".efi", ".mui", ".ax", ".xll",
        ".msi", ".msp", ".mst", ".msix", ".msixbundle", ".appx", ".appxbundle", ".appinstaller", ".application",
        ".lnk", ".url", ".scf", ".inf", ".reg", ".hta", ".chm", ".msc", ".gadget", ".settingcontent-ms",
        ".library-ms", ".search-ms", ".theme", ".themepack", ".diagcab",
        // Windows scripts
        ".bat", ".cmd", ".ps1", ".psm1", ".psd1", ".ps1xml", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".wsc", ".sct",
        // Linux and macOS
        ".so", ".dylib", ".bundle", ".elf", ".run", ".appimage", ".deb", ".rpm", ".flatpakref", ".desktop", ".service",
        ".sh", ".bash", ".zsh", ".fish", ".csh", ".ksh",
        ".app", ".pkg", ".mpkg", ".dmg", ".command", ".tool", ".workflow", ".scpt", ".applescript",
        // Runtimes
        ".jar", ".jnlp", ".class", ".apk", ".dex", ".py", ".pyw", ".pyc", ".pyz", ".pyd", ".pl", ".rb", ".lua", ".php",
        ".mjs", ".cjs", ".node", ".wasm",
    ];

    private static readonly SearchValues<char> _versionChars = SearchValues.Create("0123456789.");
    private static readonly SearchValues<byte> _changelogChars = SearchValues.Create("0123456789-\r\n"u8);

    private static readonly (string Name, byte[] Magic)[] _signatures =
    [
        ("Windows PE", "MZ"u8.ToArray()),
        ("Linux ELF", [0x7F, (byte)'E', (byte)'L', (byte)'F']),
        ("macOS Mach-O", [0xFE, 0xED, 0xFA, 0xCE]),
        ("macOS Mach-O", [0xFE, 0xED, 0xFA, 0xCF]),
        ("macOS Mach-O", [0xCE, 0xFA, 0xED, 0xFE]),
        ("macOS Mach-O", [0xCF, 0xFA, 0xED, 0xFE]),
        ("macOS Mach-O / Java", [0xCA, 0xFE, 0xBA, 0xBE]),
        ("macOS Mach-O", [0xCA, 0xFE, 0xBA, 0xBF]),
        ("Android DEX", "dex\n"u8.ToArray()),
        ("WebAssembly", [0x00, (byte)'a', (byte)'s', (byte)'m']),
        ("Windows shortcut", [0x4C, 0x00, 0x00, 0x00, 0x01, 0x14, 0x02, 0x00]),
        ("Windows Installer / OLE", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]),
        ("Windows CAB", "MSCF"u8.ToArray()),
        ("Windows CHM", "ITSF"u8.ToArray()),
        ("Debian package", "!<arch>\n"u8.ToArray()),
        ("RPM package", [0xED, 0xAB, 0xEE, 0xDB]),
    ];

    private static readonly (string Name, string Prefix)[] _textSignatures =
    [
        ("Unix script", "#!"),
        ("Windows batch", "@echo"),
        ("Windows registry", "REGEDIT4"),
        ("Windows registry", "Windows Registry Editor"),
        ("Linux desktop entry", "[Desktop Entry]"),
    ];

    /// <summary>
    ///     Folder the engine exposes to content. Mirrors UserDataDir in RobustToolbox.
    ///     Only "data" is scanned: official launcher keeps its engines next to it.
    /// </summary>
    public static string GetGameDataDirectory()
    {
        return Path.Combine(GetAppData(), "Space Station 14", "data");

        static string GetAppData()
        {
            if (OperatingSystem.IsWindows())
                return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return OperatingSystem.IsMacOS()
                ? Path.Combine(home, "Library", "Application Support")
                : Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } xdg
                ? xdg
                : Path.Combine(home, ".local", "share");
        }
    }

    /// <summary>
    ///     Files in <paramref name="clean"/> were already found harmless.
    ///     They are not opened again until their size or modification time changes.
    /// </summary>
    public static IEnumerable<SuspiciousFile> Scan(
        string root,
        ConcurrentDictionary<string, GameDataGuard.Stamp> clean,
        CancellationToken cancel = default)
    {
        if (!Directory.Exists(root))
            yield break;

        var files = new FileSystemEnumerable<(string Path, GameDataGuard.Stamp? Stamp)>(
            root,
            (ref entry) => (
                entry.ToFullPath(),
                (entry.Attributes & FileAttributes.ReparsePoint) != 0
                    ? null
                    : new GameDataGuard.Stamp(entry.Length, entry.LastWriteTimeUtc.UtcDateTime)),
            new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.None })
        {
            ShouldIncludePredicate = (ref entry) => !entry.IsDirectory,
            ShouldRecursePredicate = (ref entry) => (entry.Attributes & FileAttributes.ReparsePoint) == 0,
        };

        foreach (var (path, stamp) in files)
        {
            cancel.ThrowIfCancellationRequested();
            if (stamp is not null && clean.TryGetValue(path, out var previous) && previous == stamp)
                continue;

            if (!TryInspect(root, path, out var found))
                continue;

            if (found is not null)
                yield return found;
            else if (stamp is { } value)
                clean[path] = value;
        }
    }

    /// <returns>False if the file is locked and has to be checked again later.</returns>
    public static bool TryInspect(string root, string path, out SuspiciousFile? found)
    {
        found = null;
        if (Directory.Exists(path))
            return true;

        var extension = GetExecutableExtension(Path.GetFileName(path));
        byte[]? header = null;
        long? size = null;
        DateTime? modified = null;
        var readable = true;

        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0);
            var buffer = new byte[64];
            var read = file.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            header = buffer[..read];
            size = file.Length;
            modified = File.GetLastWriteTimeUtc(file.SafeFileHandle);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            readable = false;
        }

        if (extension is not null && IsChangelogMarker(root, path))
        {
            if (!readable)
                return false;

            if (header is not null && size == header.Length && size <= 16 && header.AsSpan().IndexOfAnyExcept(_changelogChars) < 0)
                extension = null;
        }

        var format = header is null ? null : MatchSignature(header);
        if ((format ?? extension) is { } detail)
        {
            found = new SuspiciousFile(
                path,
                Path.GetRelativePath(root, path),
                format is null ? SuspiciousFileReason.Extension : SuspiciousFileReason.Signature,
                detail,
                size,
                modified);
        }

        return readable || found is not null;
    }

    internal static string? GetExecutableExtension(string fileName)
    {
        // Windows ignores trailing dots and spaces, "a.exe." still runs.
        fileName = fileName.TrimEnd('.', ' ');
        var extension = Path.GetExtension(fileName);
        if (_extensions.Contains(extension))
            return extension.ToLowerInvariant();

        // Versioned libraries: libfoo.so.1.2
        var so = fileName.LastIndexOf(".so.", StringComparison.OrdinalIgnoreCase);
        return so >= 0 && fileName.AsSpan(so + 4).IndexOfAnyExcept(_versionChars) < 0 ? ".so" : null;
    }

    internal static string? MatchSignature(ReadOnlySpan<byte> header)
    {
        foreach (var (name, magic) in _signatures)
        {
            if (header.StartsWith(magic))
                return name;
        }

        if (header.StartsWith("\uFEFF"u8))
            header = header[3..];

        var text = Encoding.Latin1.GetString(header).TrimStart();
        foreach (var (name, prefix) in _textSignatures)
        {
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return name;
        }

        return null;
    }

    /// <summary>
    ///     The game names this file after server id, which can be a domain like "example.com".
    ///     It only ever holds the number of the last read changelog entry.
    /// </summary>
    private static bool IsChangelogMarker(string root, string path)
    {
        var name = Path.GetRelativePath(root, path);
        return name.StartsWith(ChangelogPrefix, StringComparison.Ordinal)
            && name == Path.GetFileName(path);
    }
}
