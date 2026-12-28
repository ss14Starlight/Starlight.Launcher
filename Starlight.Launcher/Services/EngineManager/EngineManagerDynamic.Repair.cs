using System.Text.Json;
using Robust.Launcher.Api.Models.Data;
using Serilog;
using Starlight.Launcher.Helpers;
using Starlight.Launcher.UI.Models.Data;

namespace Starlight.Launcher.Services.EngineManager;

public sealed partial class EngineManagerDynamic
{
    private const string ModuleHashesSuffix = ".hashes.json";

    public Task<EngineRepairResult> VerifyAndRepairAsync(CancellationToken cancel = default)
        => Task.Run(() => VerifyAndRepairCore(cancel), cancel);

    private async Task<EngineRepairResult> VerifyAndRepairCore(CancellationToken cancel)
    {
        var enginesDir = _settings.GetSettings().DirEngineInstallations;

        var engines = _settings.GetEngines().Values;
        var removedEngines = 0;
        foreach (var engine in engines)
        {
            cancel.ThrowIfCancellationRequested();

            var path = Path.Combine(enginesDir, $"{engine.Version}.zip");
            if (await IsEngineFileValid(engine, path, cancel))
                continue;

            Log.Warning("Engine {Version} is damaged, removing it", engine.Version);

            _settings.RemoveInstalledEngine(engine.Version);
            _ = TryDelete(path);
            removedEngines++;
        }

        var modules = _settings.GetModules();
        var removedModules = 0;
        var unverifiedModules = 0;
        foreach (var module in modules)
        {
            cancel.ThrowIfCancellationRequested();

            GetModulePaths(module.Name, module.Version, out _, out var path);

            if (!File.Exists(path + ModuleHashesSuffix) && HasFiles(path))
            {
                Log.Information("Module {Name} {Version} was installed without file hashes, keeping it unverified", module.Name, module.Version);
                unverifiedModules++;
                continue;
            }

            if (await IsModuleValid(module, path, cancel))
                continue;

            Log.Warning("Module {Name} {Version} is damaged, removing it", module.Name, module.Version);
            _settings.RemoveInstalledModule(module);
            _ = TryDelete(path);
            _ = TryDelete(path + ModuleHashesSuffix);
            removedModules++;
        }

        cancel.ThrowIfCancellationRequested();

        var result = new EngineRepairResult(
            DataResetResult.Success,
            CheckedEngines: engines.Count,
            CheckedModules: modules.Count - unverifiedModules,
            RemovedEngines: removedEngines,
            RemovedModules: removedModules,
            RemovedLeftovers: RemoveLeftovers(),
            UnverifiedModules: unverifiedModules);

        Log.Information(
            "Engine check done: {Engines} engines and {Modules} modules checked, {UnverifiedModules} modules without hashes skipped, {RemovedEngines} engines, {RemovedModules} modules and {Leftovers} leftovers removed",
            result.CheckedEngines, result.CheckedModules, result.UnverifiedModules, result.RemovedEngines, result.RemovedModules, result.RemovedLeftovers);

        return result;
    }

    private async Task<bool> IsEngineFileValid(InstalledEngineVersion engine, string path, CancellationToken cancel)
    {
        try
        {
            await using var stream = File.OpenRead(path);
            if (stream.Length == 0)
                return false;

            if (!string.IsNullOrEmpty(engine.Sha256))
                return string.Equals(await ComputeSha256Hex(stream, cancel), engine.Sha256, StringComparison.OrdinalIgnoreCase);

            return VerifyAgainstAnyCdn(stream, engine.Signature);
        }
        catch (Exception e) when (e is IOException or FormatException)
        {
            Log.Warning(e, "Engine {Version} could not be verified", engine.Version);
            return false;
        }
    }

    private static async Task<bool> IsModuleValid(InstalledEngineModule module, string directory, CancellationToken cancel)
    {
        try
        {
            var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(
                await File.ReadAllBytesAsync(directory + ModuleHashesSuffix, cancel));
            if (hashes is not { Count: > 0 })
                return false;

            foreach (var (file, expected) in hashes)
            {
                await using var stream = File.OpenRead(Path.Combine(directory, file));
                if (string.Equals(await ComputeSha256Hex(stream, cancel), expected, StringComparison.OrdinalIgnoreCase))
                    continue;

                Log.Warning("File {File} of module {Name} {Version} is corrupt", file, module.Name, module.Version);
                return false;
            }

            return true;
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            Log.Warning(e, "Module {Name} {Version} could not be verified", module.Name, module.Version);
            return false;
        }
    }

    private static bool HasFiles(string directory)
        => Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any();

    private static async Task SaveModuleHashes(string directory, CancellationToken cancel)
    {
        var hashes = new Dictionary<string, string>();
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            await using var stream = File.OpenRead(file);
            hashes[Path.GetRelativePath(directory, file)] = await ComputeSha256Hex(stream, cancel);
        }

        AtomicFile.Write(directory + ModuleHashesSuffix, JsonSerializer.SerializeToUtf8Bytes(hashes));
    }

    private int RemoveLeftovers()
    {
        var settings = _settings.GetSettings();
        var removed = 0;

        if (Directory.Exists(settings.DirEngineInstallations))
        {
            var known = _settings.GetEngines().Keys.Select(v => $"{v}.zip").ToHashSet(StringComparer.OrdinalIgnoreCase);
            removed += Directory.GetFiles(settings.DirEngineInstallations)
                .Count(file => !known.Contains(Path.GetFileName(file)) && TryDelete(file));
        }

        if (!Directory.Exists(settings.DirModuleInstallations))
            return removed;

        var modules = _settings.GetModules();
        foreach (var moduleDir in Directory.GetDirectories(settings.DirModuleInstallations))
        {
            var known = modules
                .Where(m => string.Equals(m.Name, Path.GetFileName(moduleDir), StringComparison.OrdinalIgnoreCase))
                .Select(m => m.Version)
                .Append(OverrideVersionName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            removed += Directory.GetDirectories(moduleDir)
                .Count(dir => !known.Contains(Path.GetFileName(dir)) && TryDelete(dir));

            foreach (var file in Directory.GetFiles(moduleDir, $"*{ModuleHashesSuffix}"))
            {
                if (!known.Contains(Path.GetFileName(file)[..^ModuleHashesSuffix.Length]))
                    _ = TryDelete(file);
            }
        }

        return removed;
    }

    private static bool TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, true);
            else
                File.Delete(path);

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning(e, "Failed to delete {Path}", path);
            return false;
        }
    }
}
