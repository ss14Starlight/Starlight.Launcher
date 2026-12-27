using Starlight.Launcher.DeltaPacker;
using Starlight.Launcher.Services.Settings.Delta;

if (args is not [var root, var rid, var version])
{
    Console.Error.WriteLine("Usage: Starlight.Launcher.DeltaPacker <build folder> <rid> <version>");
    return 1;
}

var outputBase = DeltaManifest.GetManifestName(rid, version)[..^DeltaManifest.ManifestExtension.Length];
var manifest = DeltaPackWriter.Write(root, outputBase, version);
Console.WriteLine($"{outputBase}: {manifest.Files.Count} files, pack is {new FileInfo(outputBase + DeltaManifest.PackExtension).Length} bytes");
return 0;
