using Dapper;
using Microsoft.Data.Sqlite;
using Serilog;
using Starlight.Launcher.UI.Models.Data;

namespace Starlight.Launcher.Services.ContentManagement;

public sealed partial class ContentManager
{
    private const string EnableIncrementalVacuum = "PRAGMA auto_vacuum = INCREMENTAL";
    private const long AutoVacuumIncremental = 2;

    private bool _conversionFailed;

    /// <summary>
    /// Returns unused space of the content DB to the disk. DBs created before incremental vacuum was enabled get converted to it,
    /// which rewrites the whole file once. A failed conversion is only attempted again with <paramref name="retryConversion"/>.
    /// </summary>
    public async Task<ContentCompactionResult> Compact(CancellationToken cancel, bool retryConversion = false)
        => await Task.Run(() =>
            {
                using var con = GetSqliteConnection(cancel);
                using var interrupt = cancel.Register(() =>
                {
                    if (con.Handle is { } handle)
                        SQLitePCL.raw.sqlite3_interrupt(handle);
                });

                try
                {
                    if (GetRunningClientVersions(con).Count > 0)
                        return new ContentCompactionResult(DataResetResult.ClientRunning);

                    cancel.ThrowIfCancellationRequested();

                    var sizeBefore = GetDatabaseBytes(con);

                    if (IsIncrementalVacuumEnabled(con))
                    {
                        ReleaseFreePages(con);
                    }
                    else
                    {
                        if (_conversionFailed && !retryConversion)
                            return new ContentCompactionResult(DataResetResult.Failed);

                        if (!TryConvertToIncrementalVacuum(con, out var requiredBytes))
                            return new ContentCompactionResult(DataResetResult.NotEnoughSpace, RequiredBytes: requiredBytes);
                    }

                    return new ContentCompactionResult(
                        DataResetResult.Success,
                        FreedBytes: Math.Max(0, sizeBefore - GetDatabaseBytes(con)));
                }
                catch (SqliteException e) when (cancel.IsCancellationRequested)
                {
                    throw new OperationCanceledException("Content DB compaction was cancelled", e, cancel);
                }
                catch (SqliteException)
                {
                    _conversionFailed = true;
                    throw;
                }
            }, cancel);

    private bool TryConvertToIncrementalVacuum(SqliteConnection con, out long requiredBytes)
    {
        requiredBytes = (GetDatabaseBytes(con) - GetReclaimableBytes(con)) * 2;

        var available = new DriveInfo(Path.GetFullPath(_settings.GetSettings().DirLauncherData)).AvailableFreeSpace;
        if (available < requiredBytes)
        {
            Log.Debug("Not compacting content DB: {Available} bytes available, {Required} needed", available, requiredBytes);
            return false;
        }

        Log.Information("Converting content DB to incremental vacuum");
        FullVacuum(con);
        return true;
    }

    /// <summary>
    /// Size of unused pages, which compaction returns to the disk.
    /// </summary>
    internal static long GetReclaimableBytes(SqliteConnection con)
        => con.ExecuteScalar<long>("PRAGMA freelist_count") * con.ExecuteScalar<long>("PRAGMA page_size");

    private static long GetDatabaseBytes(SqliteConnection con)
        => con.ExecuteScalar<long>("PRAGMA page_count") * con.ExecuteScalar<long>("PRAGMA page_size");

    internal static void ReleaseFreePages(SqliteConnection con)
    {
        if (!IsIncrementalVacuumEnabled(con))
            return;

        var freePages = con.ExecuteScalar<long>("PRAGMA freelist_count");
        if (freePages == 0)
            return;

        var err = SQLitePCL.raw.sqlite3_exec(con.Handle, "PRAGMA incremental_vacuum");
        SqliteException.ThrowExceptionForRC(err, con.Handle);

        Log.Debug("Released {FreePages} unused pages of content DB", freePages);
    }

    internal static void FullVacuum(SqliteConnection con)
    {
        _ = con.Execute(EnableIncrementalVacuum);
        _ = con.Execute("VACUUM");
    }

    private static bool IsIncrementalVacuumEnabled(SqliteConnection con)
        => con.ExecuteScalar<long>("PRAGMA auto_vacuum") == AutoVacuumIncremental;
}
