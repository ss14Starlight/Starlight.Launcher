using System.IO.Compression;
using System.Security.Cryptography;
using Starlight.Launcher.Services.Settings.Delta;

namespace Starlight.Launcher.DeltaPacker;

internal static class DeltaPackWriter
{
    private const int CompressionLevel = 19;

    /// <summary>
    /// Adds the file list to the build in <paramref name="root"/>.
    /// </summary>
    public static List<string> WriteFileList(string root)
    {
        var fileList = DeltaManifest.GetFileListPath(root);
        var paths = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(root, p).Replace('\\', '/'))
            .Append(fileList)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        _ = Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root, fileList))!);
        File.WriteAllText(Path.Combine(root, fileList), string.Join('\n', paths) + "\n");
        return paths;
    }

    /// <summary>
    /// Adds the file list to the build in <paramref name="root"/> and writes its manifest and pack.
    /// </summary>
    public static DeltaManifest Write(string root, string outputBase, string version)
    {
        var paths = WriteFileList(root);
        var hashes = paths.AsParallel().AsOrdered().Select(p => Hash(Path.Combine(root, p))).ToList();

        var frames = paths.Zip(hashes)
            .DistinctBy(f => f.Second)
            .AsParallel()
            .AsOrdered()
            .Select(f => (Sha256: f.Second, Data: Compress(Path.Combine(root, f.First))))
            .ToList();

        var positions = new Dictionary<string, (long Offset, int Length)>();
        using (var pack = File.Create(outputBase + DeltaManifest.PackExtension))
        {
            foreach (var (sha256, data) in frames)
            {
                positions.Add(sha256, (pack.Position, data.Length));
                pack.Write(data);
            }
        }

        var manifest = new DeltaManifest(DeltaManifest.CurrentFormat, version, [.. paths.Zip(hashes, (path, sha256) =>
        {
            var info = new FileInfo(Path.Combine(root, path));
            if (info.LinkTarget is not null)
                throw new InvalidOperationException($"{path} is a link, delta updates don't support them.");

            var executable = !OperatingSystem.IsWindows() && info.UnixFileMode.HasFlag(UnixFileMode.UserExecute);
            var (offset, length) = positions[sha256];
            return new DeltaFile(path, info.Length, sha256, executable, offset, length);
        })]);

        var json = manifest.Serialize();
        _ = DeltaManifest.Parse(json);
        File.WriteAllBytes(outputBase + DeltaManifest.ManifestExtension, json);
        return manifest;
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static byte[] Compress(string path)
    {
        using var output = new MemoryStream();
        using (var zstd = new ZstandardStream(output, new ZstandardCompressionOptions { Quality = CompressionLevel }, leaveOpen: true))
        using (var input = File.OpenRead(path))
            input.CopyTo(zstd);

        return output.ToArray();
    }
}
