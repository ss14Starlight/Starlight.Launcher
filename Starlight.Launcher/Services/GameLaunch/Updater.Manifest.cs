using Microsoft.Data.Sqlite;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Models.ContentManagement;
using Robust.Launcher.Api.Utility;
using Serilog;
using SpaceWizards.Sodium;
using SQLitePCL;
using Starlight.Launcher.Helpers;
using Starlight.Launcher.UI.Models.Updater;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;

namespace Starlight.Launcher.Services;

//
// Logic for updater manifest (delta) downloads.
//

public sealed partial class Updater
{
    private const string TotalDownloadSizeHeader = "X-Robust-Download-Total-Size";

    internal const int MaxBlobSize = 256 * 1024 * 1024;
    internal const long MaxTotalBlobSize = 8L * 1024 * 1024 * 1024;

    private const long MaxManifestSize = 64 * 1024 * 1024;
    private const int ManifestHashSize = 256 / 8;

    private async Task<FetchedContentManifestData> ManifestDownloadContent(
        ServerBuildInformation buildInfo,
        SqliteConnection con,
        TransactedDownloadState state,
        CancellationToken cancel)
    {
        var swZstd = new Stopwatch();
        var swSqlite = new Stopwatch();
        var swBlake = new Stopwatch();

        // Download manifest first.

        Status = UpdateStatus.FetchingClientManifest;

        var fetchedManifest = await ManifestFetchContentManifest(buildInfo, cancel);
        var toDownload = ManifestCalculateFilesToDownload(fetchedManifest, con, swSqlite);

        Progress = null;
        Status = UpdateStatus.DownloadingClientUpdate;

        if (toDownload.Count > 0)
        {
            // Have missing files, need to download them.

            Log.Debug(
                "Missing {MissingContentBlobs} blobs, downloading from {ManifestDownloadUrl}",
                toDownload.Count,
                buildInfo.ManifestDownloadUrl);

            await ManifestDownloadMissingContent(
                buildInfo,
                con,
                fetchedManifest,
                toDownload,
                state,
                swSqlite,
                swZstd,
                swBlake,
                cancel);
        }

        Log.Debug("ZSTD: {ZStdElapsed} ms | SQLite: {SqliteElapsed} ms | Blake2B: {Blake2BElapsed} ms",
            swZstd.ElapsedMilliseconds,
            swSqlite.ElapsedMilliseconds,
            swBlake.ElapsedMilliseconds);

        return fetchedManifest;
    }

    private async Task<FetchedContentManifestData> ManifestFetchContentManifest(
        ServerBuildInformation buildInfo,
        CancellationToken cancel)
    {
        Log.Debug("Downloading content manifest from {ContentManifestUrl}", buildInfo.ManifestUrl);

        var request = new HttpRequestMessage(HttpMethod.Get, buildInfo.ManifestUrl);
        using var manifestResp = await _http.SendZStdAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
        _ = manifestResp.EnsureSuccessStatusCode();

        var manifest = Blake2BHasherStream.CreateReader(
            new SizeLimitStream(
                new StallTimeoutStream(await manifestResp.Content.ReadAsStreamAsync(cancel)),
                MaxManifestSize),
            [],
            32);

        // Go over the manifest, reading it into the SQLite ContentManifest table.
        // For any content blobs we don't have yet, we put a placeholder entry in the database for now.
        // Keep track of all files we need to download for later.

        using var sr = new StreamReader(manifest);

        if (await sr.ReadLineAsync(cancel) != "Robust Content Manifest 1")
            throw new UpdateException("Unknown manifest header!");

        Log.Debug("Parsing manifest...");

        var entries = new List<ContentManifestEntry>();

        while (await sr.ReadLineAsync(cancel) is { } manifestLine)
        {
            var sep = manifestLine.IndexOf(' ');
            if (sep <= 0)
                throw new UpdateException("Malformed manifest line!");

            byte[] hash;
            try
            {
                hash = Convert.FromHexString(manifestLine.AsSpan(0, sep));
            }
            catch (FormatException e)
            {
                throw new UpdateException("Malformed hash in manifest!", e);
            }

            if (hash.Length != ManifestHashSize)
                throw new UpdateException("Manifest hash has incorrect length!");

            var filename = manifestLine.AsMemory(sep + 1);

            entries.Add(new ContentManifestEntry
            {
                Hash = hash,
                Path = filename.ToString(),
            });
        }

        Log.Debug("Total of {ManifestEntriesCount} manifest entries", entries.Count);

        var manifestHash = manifest.Finish();
        if (!string.Equals(Convert.ToHexString(manifestHash), buildInfo.ManifestHash, StringComparison.OrdinalIgnoreCase))
            throw new UpdateException("Manifest has incorrect hash!");

        Log.Debug("Successfully validated manifest hash");

        return new FetchedContentManifestData
        {
            ManifestHash = manifestHash,
            Entries = entries,
        };
    }

    private static List<int> ManifestCalculateFilesToDownload(
        FetchedContentManifestData manifestData,
        SqliteConnection con,
        Stopwatch swSqlite)
    {
        Debug.Assert(con.Handle != null);
        var db = con.Handle;

        swSqlite.Start();

        var toDownload = new List<int>();
        var queuedHashes = new HashSet<HashKey>();

        using var stmtFindContentRow = db.Prepare("SELECT Id FROM Content WHERE Hash = ?");

        for (var i = 0; i < manifestData.Entries.Count; i++)
        {
            var entry = manifestData.Entries[i];
            var key = new HashKey(entry.Hash);

            if (queuedHashes.Contains(key))
                continue;

            stmtFindContentRow.BindBlob(db, 1, entry.Hash);
            var stepResult = stmtFindContentRow.Step(db);

            stmtFindContentRow.Reset(db);

            if (stepResult == raw.SQLITE_DONE)
            {
                // Does not exist in DB. We need to download it.
                toDownload.Add(i);
                // A blob can appear multiple times in the manifest. Avoid downloading it twice.
                _ = queuedHashes.Add(key);
            }
        }

        swSqlite.Stop();

        return toDownload;
    }

    private async Task ManifestDownloadMissingContent(
        ServerBuildInformation buildInfo,
        SqliteConnection con,
        FetchedContentManifestData manifestData,
        List<int> toDownload,
        TransactedDownloadState state,
        Stopwatch swSqlite,
        Stopwatch swZstd,
        Stopwatch swBlake,
        CancellationToken cancel)
    {
        await CheckManifestDownloadServerProtocolVersions(buildInfo.ManifestDownloadUrl!, cancel);

        // Alright well we support the protocol. Now to start the HTTP request!

        // Write request body.
        var requestBody = new byte[toDownload.Count * 4];
        var reqI = 0;
        foreach (var idx in toDownload)
        {
            BinaryPrimitives.WriteInt32LittleEndian(requestBody.AsSpan(reqI, 4), idx);
            reqI += 4;
        }

        var request = new HttpRequestMessage(HttpMethod.Post, buildInfo.ManifestDownloadUrl);
        request.Headers.Add(
            "X-Robust-Download-Protocol",
            ManifestDownloadProtocolVersion.ToString(CultureInfo.InvariantCulture));

        request.Content = new ByteArrayContent(requestBody);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        Log.Debug("Starting download...");

        Status = UpdateStatus.DownloadingClientUpdate;

        // Send HTTP request

        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("zstd"));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
        _ = response.EnsureSuccessStatusCode();

        var totalBytes = GetTotalDownloadSize(response);
        long receivedBytes = 0;
        long totalBlobSize = 0;

        Stream stream = new ThrottledStream(new StallTimeoutStream(await response.Content.ReadAsStreamAsync(cancel)));
        if (response.Content.Headers.ContentEncoding.Contains("zstd"))
        {
            Log.Debug("Stream compression is active");
            stream = new ZStdDecompressStream(stream);
        }

        await using var streamDispose = stream;

        // Read flags header
        var streamHeader = await stream.ReadExactAsync(4, cancel);
        var streamFlags = (DownloadStreamHeaderFlags)BinaryPrimitives.ReadInt32LittleEndian(streamHeader);
        var preCompressed = (streamFlags & DownloadStreamHeaderFlags.PreCompressed) != 0;

        // compressContext.SetParameter(ZSTD_cParameter.ZSTD_c_nbWorkers, 4);
        // If the stream is pre-compressed we need to decompress the blobs to verify BLAKE2B hash.
        // If it isn't, we need to manually try re-compressing individual files to store them.
        var compressContext = preCompressed ? null : new ZStdCCtx();
        var decompressContext = preCompressed ? new ZStdDCtx() : null;

        // Normal file header:
        // <int32> uncompressed length
        // When preCompressed is set, we add:
        // <int32> compressed length
        var fileHeader = new byte[preCompressed ? 8 : 4];

        var db = con.Handle;
        Debug.Assert(db != null);

        SqliteBlobStream? blob = null;
        try
        {
            using var stmtInsertContent = db.Prepare("""
                INSERT INTO Content (Hash, Size, Compression, Data)
                VALUES (@Hash, @Size, @Compression, zeroblob(@DataSize))
                RETURNING Id
                """);

            // Buffer for storing compressed ZStd data.
            var compressBuffer = new byte[1024];

            // Buffer for storing uncompressed data.
            var readBuffer = new byte[1024];

            var decompressBuffer = preCompressed ? new byte[DecompressChunkSize] : [];

            var hash = new byte[256 / 8];
            var sinceCheckpoint = Stopwatch.StartNew();

            for (var i = 0; i < toDownload.Count; i++)
            {
                // Simple loop stuff.
                cancel.ThrowIfCancellationRequested();

                var manifestEntry = manifestData.Entries[toDownload[i]];

                if (totalBytes is { } total)
                {
                    Progress = (Math.Min(receivedBytes, total), total, ProgressUnit.Bytes);
                }
                else
                {
                    ProgressBytes = receivedBytes;
                    Progress = (i, toDownload.Count, ProgressUnit.None);
                }

                // Read file header.
                await stream.ReadExactAsync(fileHeader, cancel);

                var length = BinaryPrimitives.ReadInt32LittleEndian(fileHeader.AsSpan(0, 4));

                // Data to write to database.
                var compression = ContentCompressionScheme.None;
                Memory<byte> data = default;
                Memory<byte> writeData;

                // Compressed length from extended header.
                var compressedLength = preCompressed
                    ? BinaryPrimitives.ReadInt32LittleEndian(fileHeader.AsSpan(4, 4))
                    : 0;

                totalBlobSize = CheckBlobSize(length, compressedLength, totalBlobSize);
                receivedBytes += length;

                // Log.Debug("{index:D5}: {blobLength:D8} {dataLength:D8}", idx, length, compressedLength);

                if (compressedLength > 0)
                {
                    EnsureBuffer(ref compressBuffer, compressedLength);
                    var compressedData = compressBuffer.AsMemory(0, compressedLength);
                    await stream.ReadExactAsync(compressedData, cancel);

                    // Decompress in chunks and hash them as we go to verify the blob,
                    // so we don't need a buffer for the whole uncompressed file.
                    DecompressAndHash(
                        decompressContext!,
                        compressedData.Span,
                        decompressBuffer,
                        length,
                        hash,
                        swZstd,
                        swBlake,
                        i);

                    // Set variables so that the database write down below uses them.
                    compression = ContentCompressionScheme.ZStd;
                    writeData = compressedData;
                }
                else
                {
                    EnsureBuffer(ref readBuffer, length);
                    data = readBuffer.AsMemory(0, length);
                    writeData = data;

                    await stream.ReadExactAsync(data, cancel);

                    swBlake.Start();
                    _ = CryptoGenericHashBlake2B.Hash(hash, data.Span, []);
                    swBlake.Stop();
                }

                /*
                Log.Verbose(
                    "[{Index}] {FileName}: {Size} ({Hash})",
                    toDownload[i],
                    manifestEntry.Path,
                    data.Span.Length,
                    Convert.ToHexString(hash));
                */

                if (!manifestEntry.Hash.AsSpan().SequenceEqual(hash))
                    throw new UpdateException("Hash mismatch while downloading!");

                if (!preCompressed)
                {
                    // File wasn't pre-compressed. We should try to manually compress it to save space in DB.

                    swZstd.Start();

                    EnsureBuffer(ref compressBuffer, ZStd.CompressBound(data.Length));
                    var compressLength = compressContext!.Compress(compressBuffer, data.Span);

                    swZstd.Stop();

                    // Don't bother saving compressed data if it didn't save enough space.
                    if (compressLength + CompressionSavingsThreshold < length)
                    {
                        // Set variables so that the database write down below uses them.
                        compression = ContentCompressionScheme.ZStd;
                        writeData = compressBuffer.AsMemory(0, compressLength);
                    }
                }

                swSqlite.Start();

                stmtInsertContent.BindBlob(db, 1, manifestEntry.Hash); // @Hash
                stmtInsertContent.BindInt(db, 2, length); // @Size
                stmtInsertContent.BindInt(db, 3, (int)compression); // @Compression
                stmtInsertContent.BindInt(db, 4, writeData.Length); // @DataSize

                _ = stmtInsertContent.Step(db);

                var rowId = raw.sqlite3_column_int64(stmtInsertContent, 0);

                stmtInsertContent.Reset(db);

                if (blob == null)
                    blob = SqliteBlobStream.Open(con.Handle!, "main", "Content", "Data", rowId, true);
                else
                    blob.Reopen(rowId);

                blob.Write(writeData.Span);
                swSqlite.Stop();

                state.UnsavedContentEntries.Add(rowId);

                if (sinceCheckpoint.Elapsed >= CheckpointInterval)
                {
                    blob.Dispose();
                    blob = null;

                    swSqlite.Start();
                    state.Checkpoint();
                    swSqlite.Stop();

                    sinceCheckpoint.Restart();
                }

                // Log.Debug("Data size: {DataSize}, Size: {UncompressedLen}", writeData.Length, uncompressedLen);
            }
        }
        finally
        {
            blob?.Dispose();
            decompressContext?.Dispose();
            compressContext?.Dispose();
        }

        state.Checkpoint();

        Progress = null;
        ProgressBytes = null;
    }

    /// <summary>
    /// Total uncompressed size of the requested files, not every server sends it.
    /// </summary>
    internal static long? GetTotalDownloadSize(HttpResponseMessage response)
        => response.Headers.TryGetValues(TotalDownloadSizeHeader, out var values)
            && long.TryParse(values.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var total)
            && total > 0
                ? total
                : null;

    /// <summary>
    /// Validates blob sizes sent by the server.
    /// </summary>
    /// <returns>Total size of all blobs including this one.</returns>
    internal static long CheckBlobSize(long length, long compressedLength, long previousTotal)
    {
        if (length < 0 || compressedLength < 0)
            throw new UpdateException("Server sent a negative blob length!");

        // Compressed data can be larger than its content, so both sizes have to be limited.
        var size = Math.Max(length, compressedLength);
        if (size > MaxBlobSize)
            throw new UpdateException($"Server sent a too large blob: {size} bytes, limit is {MaxBlobSize}!");

        var total = previousTotal + size;
        if (total > MaxTotalBlobSize)
            throw new UpdateException($"Total download size exceeds the limit of {MaxTotalBlobSize} bytes!");

        return total;
    }

    private const int DecompressChunkSize = 128 * 1024;

    private static void DecompressAndHash(
        ZStdDCtx context,
        ReadOnlySpan<byte> compressedData,
        Span<byte> chunkBuffer,
        int expectedLength,
        Span<byte> hash,
        Stopwatch swZstd,
        Stopwatch swBlake,
        int blobIndex)
    {
        CryptoGenericHashBlake2B.State hashState;
        _ = CryptoGenericHashBlake2B.Init(ref hashState, [], hash.Length);

        context.ResetSession();

        var sourcePos = 0;
        var totalLength = 0;
        nuint frameRemaining;

        do
        {
            var prevSourcePos = sourcePos;

            swZstd.Start();
            var written = context.DecompressStream(chunkBuffer, compressedData, ref sourcePos, out frameRemaining);
            swZstd.Stop();

            // No progress possible: input is exhausted but the frame isn't finished.
            if (written == 0 && sourcePos == prevSourcePos)
                throw new UpdateException($"Compressed blob {blobIndex} is truncated!");

            totalLength += written;
            if (totalLength > expectedLength)
                throw new UpdateException($"Compressed blob {blobIndex} had incorrect decompressed size!");

            swBlake.Start();
            _ = CryptoGenericHashBlake2B.Update(ref hashState, chunkBuffer[..written]);
            swBlake.Stop();
        } while (frameRemaining != 0 || sourcePos < compressedData.Length);

        if (totalLength != expectedLength)
            throw new UpdateException($"Compressed blob {blobIndex} had incorrect decompressed size!");

        _ = CryptoGenericHashBlake2B.Final(ref hashState, hash);
    }

    private async Task CheckManifestDownloadServerProtocolVersions(string url, CancellationToken cancel)
    {
        // Check that we support the required protocol versions for the download server.

        Log.Debug("Checking supported protocols on download server...");

        // Do HTTP OPTIONS to figure out supported download protocol versions.
        var request = new HttpRequestMessage(HttpMethod.Options, url);

        using var resp = await _http.SendAsync(request, cancel);
        _ = resp.EnsureSuccessStatusCode();

        if (!resp.Headers.TryGetValues("X-Robust-Download-Min-Protocol", out var minHeaders)
            || !resp.Headers.TryGetValues("X-Robust-Download-Max-Protocol", out var maxHeaders))
        {
            throw new UpdateException("Missing required headers from OPTIONS on manifest download URL!");
        }

        if (!int.TryParse(minHeaders.First(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var min)
            || !int.TryParse(maxHeaders.First(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var max))
        {
            throw new UpdateException("Invalid version headers on OPTIONS on manifest download URL!");
        }

        Log.Debug("Download server protocol min: {MinProtocolVersion} max: {MaxProtocolVersion}", min, max);

        if (min > ManifestDownloadProtocolVersion || max < ManifestDownloadProtocolVersion)
        {
            throw new UpdateException("No supported protocol version for download server.");
        }
    }

    private static void ManifestFillContentManifest(
        SqliteConnection connection,
        long versionId,
        FetchedContentManifestData manifestData)
    {
        var db = connection.Handle;
        Debug.Assert(db != null);

        using var stmtFindContent = db.Prepare("SELECT Id FROM Content WHERE Hash = ?");
        using var stmtInsertContentManifest =
            db.Prepare("INSERT INTO ContentManifest (VersionId, Path, ContentId) VALUES (?, ?, ?)");

        stmtInsertContentManifest.BindInt64(db, 1, versionId);

        foreach (var entry in manifestData.Entries)
        {
            stmtFindContent.BindBlob(db, 1, entry.Hash);

            var result = stmtFindContent.Step(db);
            if (result == raw.SQLITE_DONE)
            {
                // Shouldn't be possible, we should have all blobs we need!
                throw new UnreachableException("Missing content blob during manifest fill!");
            }

            var contentId = raw.sqlite3_column_int64(stmtFindContent, 0);
            stmtFindContent.Reset(db);

            stmtInsertContentManifest.BindString(db, 2, entry.Path);
            stmtInsertContentManifest.BindInt64(db, 3, contentId);
            _ = stmtInsertContentManifest.Step(db);
            stmtInsertContentManifest.Reset(db);
        }
    }

    [Flags]
    public enum DownloadStreamHeaderFlags
    {
        None = 0,

        /// <summary>
        /// If this flag is set on the download stream, individual files have been pre-compressed by the server.
        /// This means each file has a compression header, and the launcher should not attempt to compress files itself.
        /// </summary>
        PreCompressed = 1 << 0
    }

    private sealed class FetchedContentManifestData
    {
        public required byte[] ManifestHash;
        public required List<ContentManifestEntry> Entries;
    }

    private struct ContentManifestEntry
    {
        public required string Path;
        public required byte[] Hash;
    }
}
