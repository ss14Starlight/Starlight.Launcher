using System.Text.Json;

namespace Starlight.Launcher.Services.Settings.Delta;

internal sealed record DeltaManifest(int Format, string Version, IReadOnlyList<DeltaFile> Files)
{
    public const int CurrentFormat = 1;

    public const string ManifestExtension = ".files.json";
    public const string PackExtension = ".pack";

    private const string FileListName = "launcher-files.txt";

    public static string GetManifestName(string rid, string version) => $"Starlight.Launcher-{rid}-{version}{ManifestExtension}";

    /// <summary>
    /// List of files the build consists of, shipped with it. Lets the next update tell files it dropped from user's own.
    /// </summary>
    public static string GetFileListPath(string root)
        => Directory.Exists(Path.Combine(root, "Contents")) ? $"Contents/Resources/{FileListName}" : FileListName;

    public byte[] Serialize() => JsonSerializer.SerializeToUtf8Bytes(this);

    public static DeltaManifest Parse(ReadOnlySpan<byte> json)
    {
        DeltaManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<DeltaManifest>(json);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("Malformed delta manifest.", e);
        }

        if (manifest?.Format != CurrentFormat)
            throw new InvalidDataException($"Unsupported delta manifest format {manifest?.Format}.");

        if (manifest.Files is not { Count: > 0 } || manifest.Version is null)
            throw new InvalidDataException("The delta manifest is empty.");

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            if (file is null || !IsSafePath(file.Path) || !paths.Add(file.Path))
                throw new InvalidDataException($"Bad path in the delta manifest: {file?.Path}");

            if (file.Sha256 is not { Length: 64 } || !file.Sha256.All(char.IsAsciiHexDigit) || file.Size < 0 || file.Offset < 0 || file.Length <= 0)
                throw new InvalidDataException($"Bad entry in the delta manifest: {file.Path}");
        }

        return manifest;
    }

    /// <summary>
    /// Only plain relative paths with forward slashes, so nothing outside the install folder can be reached.
    /// </summary>
    public static bool IsSafePath(string? path)
        => !string.IsNullOrEmpty(path)
            && path.IndexOfAny(['\\', ':', '\0']) < 0
            && path.Split('/').All(part => part.Length > 0 && part != "." && part != "..");
}

internal sealed record DeltaFile(string Path, long Size, string Sha256, bool Executable, long Offset, int Length);
