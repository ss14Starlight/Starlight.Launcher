using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Starlight.Launcher.Helpers;

namespace Starlight.Launcher.Services.Settings.Delta;

internal static partial class DeltaInstaller
{
    public const string WorkDirPrefix = ".starlight-delta-";
    private const string OldDir = "old";
    private const string NewDir = "new";
    private const string JournalFile = "journal.json";
    private const string LockFile = "lock";
    private const string DoneMarker = "done";

    private const int MoveAttempts = 10;

    private static readonly TimeSpan _moveRetryDelay = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Files of the new build that are missing in the install folder or differ from it.
    /// </summary>
    public static List<DeltaFile> FindChanged(DeltaManifest manifest, string installDir, CancellationToken ct = default)
        => [.. manifest.Files
            .AsParallel()
            .AsOrdered()
            .WithCancellation(ct)
            .Where(f => !Matches(Path.Combine(installDir, f.Path), f))];

    private static bool Matches(string path, DeltaFile file)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != file.Size)
            return false;

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return HashEquals(SHA256.HashData(stream), file);
    }

    public static bool HashEquals(byte[] sha256, DeltaFile file)
        => string.Equals(Convert.ToHexString(sha256), file.Sha256, StringComparison.OrdinalIgnoreCase);

    public static bool CanWrite(string installDir)
    {
        try
        {
            var probe = Path.Combine(installDir, $"{WorkDirPrefix}{Guid.NewGuid():N}");
            _ = Directory.CreateDirectory(probe);
            Directory.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Installs files from <paramref name="payloadDir"/>, where each one is named by its hash. If anything fails,
    /// the install folder is put back to how it was.
    /// </summary>
    public static void Apply(DeltaManifest manifest, string payloadDir, string installDir)
    {
        _ = RollBackInterrupted(installDir);
        CleanupLeftovers(installDir);

        var changed = FindChanged(manifest, installDir);
        var journal = new DeltaJournal([.. changed.Select(f => f.Path)], FindRemoved(manifest, installDir));

        var workDir = Path.Combine(installDir, $"{WorkDirPrefix}{Guid.NewGuid():N}");
        var finished = false;
        try
        {
            _ = Directory.CreateDirectory(Path.Combine(workDir, OldDir));
            _ = Directory.CreateDirectory(Path.Combine(workDir, NewDir));

            using var workLock = Lock(workDir);

            for (var i = 0; i < changed.Count; i++)
                Stage(changed[i], Path.Combine(payloadDir, changed[i].Sha256), GetStagedPath(workDir, i));

            AtomicFile.Write(Path.Combine(workDir, JournalFile), journal.Serialize());

            try
            {
                Swap(journal, workDir, installDir);
            }
            catch
            {
                finished = RollBack(journal, workDir, installDir) && TryMarkDone(workDir);
                throw;
            }

            finished = TryMarkDone(workDir);
        }
        finally
        {
            if (finished || !IsInterrupted(workDir))
                RemoveWorkDir(workDir);
        }
    }

    private static void Swap(DeltaJournal journal, string workDir, string installDir)
    {
        for (var i = 0; i < journal.Changed.Count; i++)
        {
            var target = Path.Combine(installDir, journal.Changed[i]);

            if (File.Exists(target))
                Move(target, GetOldPath(workDir, i));
            else
                _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);

            Move(GetStagedPath(workDir, i), target);
        }

        for (var i = 0; i < journal.Removed.Count; i++)
            Move(Path.Combine(installDir, journal.Removed[i]), GetRemovedPath(workDir, i));
    }

    private static bool RollBack(DeltaJournal journal, string workDir, string installDir)
    {
        var clean = true;

        for (var i = journal.Removed.Count - 1; i >= 0; i--)
            clean &= TryRestore(GetRemovedPath(workDir, i), Path.Combine(installDir, journal.Removed[i]), staged: null);

        for (var i = journal.Changed.Count - 1; i >= 0; i--)
            clean &= TryRestore(GetOldPath(workDir, i), Path.Combine(installDir, journal.Changed[i]), GetStagedPath(workDir, i));

        return clean;
    }

    private static bool TryRestore(string old, string target, string? staged)
    {
        try
        {
            // No staged file means it was already moved to its target.
            if (staged is not null && !File.Exists(staged) && File.Exists(target))
                Move(target, staged);

            if (File.Exists(old))
                Move(old, target);

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static bool HasInterrupted(string installDir) => FindInterrupted(installDir).Count > 0;

    public static bool RollBackInterrupted(string installDir)
    {
        var any = false;
        foreach (var workDir in FindInterrupted(installDir))
        {
            using (Lock(workDir))
            {
                if (!IsInterrupted(workDir))
                    continue;

                var journal = DeltaJournal.Parse(File.ReadAllBytes(Path.Combine(workDir, JournalFile)));
                if (!RollBack(journal, workDir, installDir) || !TryMarkDone(workDir))
                    throw new IOException($"Failed to put back files of an interrupted update from {workDir}.");
            }

            RemoveWorkDir(workDir);
            any = true;
        }

        return any;
    }

    private static List<string> FindInterrupted(string installDir)
        => [.. Directory.EnumerateDirectories(installDir, WorkDirPrefix + "*").Where(d => IsInterrupted(d) && !IsLocked(d))];

    private static bool IsInterrupted(string workDir)
        => File.Exists(Path.Combine(workDir, JournalFile)) && !File.Exists(Path.Combine(workDir, DoneMarker));

    private static string GetStagedPath(string workDir, int index) => Path.Combine(workDir, NewDir, $"{index}");

    private static string GetOldPath(string workDir, int index) => Path.Combine(workDir, OldDir, $"{index}");

    private static string GetRemovedPath(string workDir, int index) => Path.Combine(workDir, OldDir, $"r{index}");

    private static FileStream Lock(string workDir)
        => new(Path.Combine(workDir, LockFile), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    private static bool IsLocked(string workDir)
    {
        try
        {
            using var _ = new FileStream(Path.Combine(workDir, LockFile), FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    private static bool TryMarkDone(string workDir)
    {
        try
        {
            File.WriteAllBytes(Path.Combine(workDir, DoneMarker), []);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void RemoveWorkDir(string workDir)
    {
        try
        {
            if (!TryDeleteDirectory(workDir) && OperatingSystem.IsWindows())
                DeleteOnReboot(workDir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static List<string> FindRemoved(DeltaManifest manifest, string installDir)
    {
        var list = Path.Combine(installDir, DeltaManifest.GetFileListPath(installDir));
        if (!File.Exists(list))
            return [];

        var kept = manifest.Files.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. File.ReadAllLines(list)
            .Where(p => DeltaManifest.IsSafePath(p) && !kept.Contains(p) && File.Exists(Path.Combine(installDir, p)))
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private static void Stage(DeltaFile file, string source, string destination)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using (var src = File.OpenRead(source))
        using (var dst = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = src.Read(buffer)) > 0)
            {
                sha.AppendData(buffer, 0, read);
                dst.Write(buffer, 0, read);
            }

            dst.Flush(flushToDisk: true);
        }

        if (!HashEquals(sha.GetHashAndReset(), file))
            throw new InvalidDataException($"{file.Path} was changed after it was downloaded.");

        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode Regular = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
            const UnixFileMode Execute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
            File.SetUnixFileMode(destination, file.Executable ? Regular | Execute : Regular);
        }
    }

    private static void Move(string from, string to)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(from, to);
                return;
            }
            catch (Exception e) when (OperatingSystem.IsWindows() && attempt < MoveAttempts && e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(_moveRetryDelay);
            }
        }
    }

    /// <summary>
    /// Removes what previous updates left behind. Never touches old files of an update that was interrupted halfway.
    /// </summary>
    public static void CleanupLeftovers(string installDir)
    {
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(installDir, WorkDirPrefix + "*").ToList())
            {
                var oldDir = Path.Combine(dir, OldDir);
                var interrupted = !File.Exists(Path.Combine(dir, DoneMarker))
                    && Directory.Exists(oldDir)
                    && Directory.EnumerateFileSystemEntries(oldDir).Any();

                if (!interrupted && !IsInterrupted(dir) && !IsLocked(dir))
                    _ = TryDeleteDirectory(dir);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static bool TryDeleteDirectory(string dir)
    {
        try
        {
            var marker = Path.Combine(dir, DoneMarker);
            var clean = true;
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Where(f => f != marker).ToList())
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    clean = false;
                }
            }

            if (clean)
                Directory.Delete(dir, recursive: true);

            return clean;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void DeleteOnReboot(string dir)
    {
        const uint DelayUntilReboot = 0x4;

        foreach (var entry in Directory.EnumerateFileSystemEntries(dir, "*", SearchOption.AllDirectories).OrderByDescending(p => p.Length).Append(dir))
            _ = MoveFileEx(entry, null, DelayUntilReboot);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveFileEx(string existingFileName, string? newFileName, uint flags);
}
