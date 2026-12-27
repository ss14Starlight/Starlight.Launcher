using Dapper;
using Microsoft.Data.Sqlite;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Models.ContentManagement;
using Robust.Launcher.Api.Utility;
using Serilog;
using SharpZstd.Interop;
using Starlight.Launcher.UI.Models.Settings;
using Starlight.Launcher.UI.Models.Updater;
using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using static Robust.Launcher.Api.Utility.Helpers;

namespace Starlight.Launcher.Services;

//
// Logic for updater zip downloads.
// Mostly legacy now, but keeping support is good.
//

public sealed partial class Updater
{
    private const long MaxZipSize = 4L * 1024 * 1024 * 1024;
    private const string PartialZipExtension = ".zip.part";

    private async Task<byte[]> ZipDownloadNewVersion(
        ServerBuildInformation buildInfo,
        SqliteConnection con,
        long versionId,
        CancellationToken cancel)
    {
        // Without a known hash there is no way to tell whether a partial file belongs to this download.
        var partialPath = GetPartialZipPath(_settings.GetSettings().DirPartialDownloads, buildInfo.Hash);

        byte[] manifestHash;
        await using (var file = partialPath is null ? TempFile.CreateTempFile() : OpenPartialZip(partialPath))
        {
            manifestHash = await ZipDownloadNewVersion(file, buildInfo, con, versionId, cancel);
        }

        if (partialPath is not null)
            TryDeletePartialZip(partialPath);

        return manifestHash;
    }

    private async Task<byte[]> ZipDownloadNewVersion(
        FileStream file,
        ServerBuildInformation buildInfo,
        SqliteConnection con,
        long versionId,
        CancellationToken cancel)
    {
        var zipHash = await ZipUpdateDownloadContent(file, buildInfo, cancel);

        _ = con.Execute("UPDATE ContentVersion SET ZipHash=@ZipHash WHERE Id=@Version",
            new { ZipHash = zipHash, Version = versionId });

        Status = UpdateStatus.LoadingIntoDb;

        _ = file.Seek(0, SeekOrigin.Begin);

        // File downloaded, time to dump this into the DB.

        var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);

        CheckZipEntrySizes(zip);
        ZipIngest(con, versionId, zip, false, cancel);

        return GenerateContentManifestHash(con, versionId);
    }

    internal static string? GetPartialZipPath(string directory, string? hash)
        => hash is { Length: SHA256.HashSizeInBytes * 2 } && hash.All(char.IsAsciiHexDigit)
            ? Path.Combine(directory, hash.ToUpperInvariant() + PartialZipExtension)
            : null;

    private static FileStream OpenPartialZip(string path)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private static void TryDeletePartialZip(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning(e, "Failed to delete partial download {Path}", path);
        }
    }

    private static void CullPartialZips(AppSettings settings)
    {
        var directory = new DirectoryInfo(settings.DirPartialDownloads);
        if (!directory.Exists)
            return;

        var threshold = DateTime.UtcNow - TimeSpan.FromHours(settings.InterruptibleDownloadKeepHours);
        foreach (var file in directory.EnumerateFiles("*" + PartialZipExtension))
        {
            if (file.LastWriteTimeUtc < threshold)
                TryDeletePartialZip(file.FullName);
        }
    }

    /// <summary>
    /// Validates unpacked sizes. ZipArchive never unpacks more than the declared size, so it can be trusted here.
    /// </summary>
    internal static void CheckZipEntrySizes(ZipArchive zip)
    {
        var total = 0L;
        foreach (var entry in zip.Entries)
            total = CheckBlobSize(entry.Length, entry.CompressedLength, total);
    }

    /// <summary>
    /// Download content zip to the specified file, continuing from what it already has, and verify hash.
    /// </summary>
    /// <returns>
    /// File hash in case the server didn't provide one.
    /// </returns>
    private async Task<byte[]> ZipUpdateDownloadContent(
        Stream file,
        ServerBuildInformation buildInformation,
        CancellationToken cancel)
    {
        Status = UpdateStatus.DownloadingClientUpdate;

        Log.Information("Downloading content update from {ContentDownloadUrl}", buildInformation.DownloadUrl);

        var resumed = file.Length > 0;
        if (resumed)
            Log.Information("Resuming the download from {Downloaded} bytes", file.Length);

        try
        {
            await _http.ResumeDownloadToStream(
                buildInformation.DownloadUrl!,
                file,
                DownloadProgressCallback,
                cancel,
                MaxZipSize);
        }
        catch (Exception e) when (e is UpdateException or InvalidDataException)
        {
            file.SetLength(0);
            throw;
        }

        file.Position = 0;

        Progress = null;

        Status = UpdateStatus.Verifying;

        var hash = await Task.Run(() => HashFileSha256(file), cancel);
        file.Position = 0;

        var newFileHashString = Convert.ToHexString(hash);
        if (buildInformation.Hash is { } expectHash && !expectHash.Equals(newFileHashString, StringComparison.OrdinalIgnoreCase))
        {
            file.SetLength(0);

            if (resumed)
            {
                Log.Warning("Resumed download has a wrong hash, downloading from scratch");
                return await ZipUpdateDownloadContent(file, buildInformation, cancel);
            }

            throw new InvalidOperationException(
                $"Hash mismatch. Expected: {expectHash}, got: {newFileHashString}");
        }

        Log.Verbose("Done downloading zip. Hash: {DownloadHash}", newFileHashString);

        return hash;
    }

    private void ZipIngest(
        SqliteConnection con,
        long versionId,
        ZipArchive zip,
        bool underlay,
        CancellationToken cancel)
    {
        var totalSize = 0L;
        var sw = new Stopwatch();

        var newFileCount = 0;

        SqliteBlobStream? blob = null;
        try
        {
            // Re-use compression buffer and compressor for all files, creating/freeing them is expensive.
            var compressBuffer = new MemoryStream();
            using var zStdCompressor = new ZStdCompressStream(compressBuffer);

            var count = 0;
            foreach (var entry in zip.Entries)
            {
                cancel.ThrowIfCancellationRequested();

                if (count % 100 == 0)
                    Progress = (count, zip.Entries.Count, ProgressUnit.None);

                count++;

                // Ignore directory entries.
                if (entry.Name?.Length == 0)
                    continue;

                if (underlay)
                {
                    // Ignore files from the zip file we already have.
                    var exists = con.ExecuteScalar<bool>(
                        @"SELECT COUNT(*) FROM ContentManifest
                        WHERE Path = @Path AND VersionId = @VersionId",
                        new
                        {
                            Path = entry.FullName,
                            VersionId = versionId
                        }
                    );

                    if (exists)
                        continue;
                }

                // Log.Verbose("Storing file {EntryName}", entry.FullName);

                byte[] hash;
                using (var stream = entry.Open())
                {
                    hash = Blake2B.HashStream(stream, 32);
                }

                var row = con.QueryFirstOrDefault<long>(
                    "SELECT Id FROM Content WHERE Hash = @Hash",
                    new { Hash = hash });
                if (row == 0)
                {
                    newFileCount++;

                    // Don't have this content blob yet, insert it into the database.
                    using var entryStream = entry.Open();

                    var compress = entry.Length - entry.CompressedLength > 10;
                    if (compress)
                    {
                        sw.Start();
                        entryStream.CopyTo(zStdCompressor, (int)Zstd.ZSTD_CStreamInSize());
                        // Flush to end fragment (i.e. file)
                        zStdCompressor.FlushEnd();
                        sw.Stop();

                        totalSize += compressBuffer.Length;

                        row = con.ExecuteScalar<long>(
                            @"INSERT INTO Content(Hash, Size, Compression, Data)
                        VALUES (@Hash, @Size, @Compression, zeroblob(@BlobLen))
                        RETURNING Id",
                            new
                            {
                                Hash = hash,
                                Size = entry.Length,
                                BlobLen = compressBuffer.Length,
                                Compression = ContentCompressionScheme.ZStd
                            });

                        if (blob == null)
                            blob = SqliteBlobStream.Open(con.Handle!, "main", "Content", "Data", row, true);
                        else
                            blob.Reopen(row);

                        // Write memory buffer to SQLite and reset it.
                        blob.Write(compressBuffer.GetBuffer().AsSpan(0, (int)compressBuffer.Length));
                        compressBuffer.Position = 0;
                        compressBuffer.SetLength(0);
                    }
                    else
                    {
                        row = con.ExecuteScalar<long>(
                            @"INSERT INTO Content(Hash, Size, Compression, Data)
                            VALUES (@Hash, @Size, @Compression, zeroblob(@Size))
                            RETURNING Id",
                            new { Hash = hash, Size = entry.Length, Compression = ContentCompressionScheme.None });

                        if (blob == null)
                            blob = SqliteBlobStream.Open(con.Handle!, "main", "Content", "Data", row, true);
                        else
                            blob.Reopen(row);

                        entryStream.CopyTo(blob);
                    }
                }

                _ = con.Execute(
                    "INSERT INTO ContentManifest(VersionId, Path, ContentId) VALUES (@VersionId, @Path, @ContentId)",
                    new
                    {
                        VersionId = versionId,
                        Path = entry.FullName,
                        ContentId = row,
                    });
            }
        }
        finally
        {
            blob?.Dispose();
        }

        Log.Debug("Compression report: {ElapsedMs} ms elapsed, {TotalSize} B total size", sw.ElapsedMilliseconds,
            totalSize);
        Log.Debug("New files: {NewFilesCount}", newFileCount);
    }
}
