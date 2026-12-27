using Dapper;
using Microsoft.Data.Sqlite;
using Robust.Launcher.Api.Models.ContentManagement;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.Services.GameLaunch;
using Starlight.Launcher.Services.Settings;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;

namespace Starlight.Launcher.Services.ContentManagement;

public sealed partial class ContentManager(SettingsService settings)
{
    private readonly SettingsService _settings = settings;

    private const string DamagedSuffix = ".damaged";

    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

    private Task _initialization = Task.CompletedTask;

    public bool IsInitializing => !_initialization.IsCompleted;

    public void StartInitialization()
        => _initialization = Task.Run(() =>
            {
                try
                {
                    Initialize();
                }
                catch (Exception e) when (DataDirectoryAccess.IsAccessDenied(e))
                {
                    // UI warns about the unwritable data folder; updates will report the access error themselves.
                    Log.Error(e, "Can't initialize content DB: no access to the data folder");
                }
                catch (Exception e)
                {
                    Log.Error(e, "Can't initialize content DB");
                }
            });

    /// <summary>
    /// Opens and migrates the content DB. A damaged one is set aside and replaced with an empty DB: everything in it can be downloaded again.
    /// </summary>
    private void Initialize()
    {
        try
        {
            OpenAndMigrate();
        }
        catch (Exception e) when (IsDamaged(e))
        {
            Log.Error(e, "Content DB is damaged, replacing it with an empty one");
            SetDamagedDatabaseAside();
            OpenAndMigrate();
        }
    }

    internal static bool IsDamaged(Exception e)
        => e is SqliteException { SqliteErrorCode: SqliteCorrupt or SqliteNotADatabase };

    private void SetDamagedDatabaseAside()
    {
        var path = _settings.GetSettings().PathContentDb;

        // Only the latest copy is kept, content DBs can take gigabytes.
        DeleteDatabaseFiles(path + DamagedSuffix);
        foreach (var suffix in _databaseFileSuffixes)
        {
            if (File.Exists(path + suffix))
                File.Move(path + suffix, path + DamagedSuffix + suffix);
        }
    }

    private void OpenAndMigrate()
    {
        using var con = OpenConnection();

        _ = con.Execute(EnableIncrementalVacuum);

        // I tried to set this from inside the migrations but didn't work, rip.
        // Anyways: enabling WAL mode here so that downloading new files doesn't lock up if your game is running.
        _ = con.Execute("PRAGMA journal_mode=WAL");

        Log.Debug("Migrating content database...");

        var sw = Stopwatch.StartNew();
        var success = Migrator.Migrate(con, "Starlight.Launcher.Services.ContentManagement.Migrations");
        if (!success)
            throw new InvalidOperationException("Migrations failed!");

        Log.Debug("Did content DB migrations in {MigrationTime}", sw.Elapsed);
    }

    /// <summary>
    /// Clear ALL installed server content and try to truncate the DB.
    /// </summary>
    /// <returns><see langword="false"/> if a client is running and blocking the purge.</returns>
    /// <exception cref="Exception">The database could not be cleared.</exception>
    public async Task<bool> ClearAll()
        => await Task.Run(() =>
            {
                using var con = GetSqliteConnection();

                using (var transact = con.BeginTransaction(deferred: true))
                {
                    if (GetRunningClientVersions(con).Count > 0)
                    {
                        // In case GetRunningClientVersions cleaned anything up.
                        transact.Commit();
                        return false;
                    }

                    _ = con.Execute("DELETE FROM InterruptedDownload");
                    _ = con.Execute("DELETE FROM ContentVersion");
                    _ = con.Execute("DELETE FROM Content");
                    transact.Commit();
                }

                try
                {
                    DeleteDatabaseFiles(_settings.GetSettings().PathContentDb + DamagedSuffix);
                }
                catch (Exception e)
                {
                    Log.Warning(e, "Failed to delete the damaged copy of content DB");
                }

                try
                {
                    var partialDownloads = _settings.GetSettings().DirPartialDownloads;
                    if (Directory.Exists(partialDownloads))
                        Directory.Delete(partialDownloads, true);
                }
                catch (Exception e)
                {
                    Log.Warning(e, "Failed to delete partial downloads");
                }

                // The data is already gone at this point; failing to shrink the file is not worth reporting.
                try
                {
                    FullVacuum(con);
                }
                catch (Exception e)
                {
                    Log.Warning(e, "Failed to vacuum content DB after clearing it");
                }

                return true;
            });

    /// <summary>
    /// Open a blob in a manifest version for reading.
    /// </summary>
    /// <returns>null if the file does not exist.</returns>
    public static Stream? OpenBlob(SqliteConnection con, long versionId, string fileName)
    {
        var (manifestRowId, manifestCompression) = con.QueryFirstOrDefault<(long id, ContentCompressionScheme compression)>(
            @"SELECT c.ROWID, c.Compression FROM ContentManifest cm, Content c
            WHERE Path = @FileName AND VersionId = @Version AND c.Id = cm.ContentId",
            new
            {
                Version = versionId,
                FileName = fileName
            });

        if (manifestRowId == 0)
            return null;

        var blob = new SqliteBlob(con, "Content", "Data", manifestRowId, readOnly: true);

        return manifestCompression switch
        {
            ContentCompressionScheme.None => blob,
            ContentCompressionScheme.Deflate => new DeflateStream(blob, CompressionMode.Decompress),
            ContentCompressionScheme.ZStd => new ZStdDecompressStream(blob),
            _ => throw new InvalidDataException("Unknown compression scheme in ContentDB!"),
        };
    }

    public SqliteConnection GetSqliteConnection(CancellationToken cancel = default)
    {
        _initialization.Wait(cancel);
        return OpenConnection();
    }

    public async Task<SqliteConnection> GetSqliteConnectionAsync(CancellationToken cancel = default)
    {
        await _initialization.WaitAsync(cancel);
        return OpenConnection();
    }

    private SqliteConnection OpenConnection()
    {
        // SQLite won't create missing folders, and a failure here gives a clearer access error than SQLITE_CANTOPEN.
        _ = Directory.CreateDirectory(_settings.GetSettings().DirLauncherData);

        var con = new SqliteConnection(GetContentDbConnectionString());
        con.Open();
        return con;
    }

    private string GetContentDbConnectionString()
        // Disable pooling: interactions with the content DB are relatively infrequent
        // This means that ALL connections get closed in most cases (between committing download and starting client)
        // Which in turn means that the WAL file gets truncated.
        // The WAL file can get quite large in some cases (100+ MB),
        // especially as some codebases keep growing,
        // so not keeping it around for any longer than necessary is good in my book.
        //
        // (also it means that hitting the "clear server content" button in settings IMMEDIATELY truncates the DB file
        // instead of waiting for the launcher to exit, at least if the client isn't running so it can checkpoint)
        => $"Data Source={_settings.GetSettings().PathContentDb};Mode=ReadWriteCreate;Pooling=False;Foreign Keys=True";

    /// <summary>
    /// Get a list of content version IDs that are in use by running clients.
    /// </summary>
    /// <remarks>
    /// This method may make modifications to the DB to remove orphaned <c>RunningClient</c> entries.
    /// </remarks>
    public static List<long> GetRunningClientVersions(SqliteConnection con)
        => [.. GetRunningClients(con).Select(c => c.Version)];

    /// <summary>
    /// Running clients, as registered by the loader, with the content version each one uses.
    /// </summary>
    /// <remarks>
    /// This method may make modifications to the DB to remove orphaned <c>RunningClient</c> entries.
    /// </remarks>
    public static List<(int Pid, long Version)> GetRunningClients(SqliteConnection con)
    {
        var running = new List<(int Pid, long Version)>();
        var toRemove = new List<int>();

        var dbRunning = con.Query<(int, string, long)>("SELECT ProcessId, MainModule, UsedVersion FROM RunningClient");

        foreach (var (pid, mainModule, usedVersion) in dbRunning)
        {
            if (IsProcessStillRunning(pid, mainModule))
                running.Add((pid, usedVersion));
            else
                toRemove.Add(pid);
        }

        foreach (var pid in toRemove)
        {
            Log.Debug("Removing died client {Pid} from RunningClient", pid);

            _ = con.Execute("DELETE FROM RunningClient WHERE ProcessId = @ProcessId", new
            {
                ProcessId = pid
            });
        }

        return running;
    }

    private static bool IsProcessStillRunning(int pid, string mainModule)
    {
        Process proc;
        try
        {
            proc = Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            // Process doesn't exist.
            return false;
        }

        using (proc)
        {
            try
            {
                return proc.MainModule?.FileName == mainModule;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
            catch (Win32Exception e)
            {
                Log.Debug(e, "Unable to read main module of process {Pid}, comparing by process name", pid);
            }

            try
            {
                var running = ProcessNameMatches(proc.ProcessName, mainModule);
                if (!running)
                    Log.Debug("Process {Pid} ({ProcessName}) is not a client, PID was reused", pid, proc.ProcessName);

                return running;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
            catch (Win32Exception e)
            {
                Log.Debug(e, "Unable to inspect process {Pid}, assuming it is still a running client", pid);
                return true;
            }
        }
    }

    private static bool ProcessNameMatches(string processName, string mainModule)
    {
        if (string.IsNullOrEmpty(mainModule))
            return true;

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(processName, Path.GetFileNameWithoutExtension(mainModule), comparison)
            || string.Equals(processName, Path.GetFileName(mainModule), comparison);
    }
}
