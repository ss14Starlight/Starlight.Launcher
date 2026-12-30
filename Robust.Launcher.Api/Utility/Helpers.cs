using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Mono.Unix;
using TerraFX.Interop.Windows;
using Win = TerraFX.Interop.Windows.Windows;

namespace Robust.Launcher.Api.Utility;

public static class Helpers
{
    public static readonly JsonSerializerOptions JsonWebOptions = new(JsonSerializerDefaults.Web);

    public delegate void DownloadProgressCallback(long downloaded, long total);

    public static void ExtractZipToDirectory(string directory, Stream zipStream)
    {
        using var zipArchive = new ZipArchive(zipStream);
        zipArchive.ExtractToDirectory(directory);
    }

    public static async Task ExtractZipToDirectoryAsync(string directory, Stream zipStream, CancellationToken cancel)
        => await Task.Run(async () =>
            {
                await using var zipArchive = new ZipArchive(zipStream);
                await zipArchive.ExtractToDirectoryAsync(directory, cancel);
            }, cancel);

    public static void ClearDirectory(string directory)
    {
        var dirInfo = new DirectoryInfo(directory);
        foreach (var fileInfo in dirInfo.EnumerateFiles())
        {
            fileInfo.Delete();
        }

        foreach (var childDirInfo in dirInfo.EnumerateDirectories())
        {
            childDirInfo.Delete(true);
        }
    }

    public static async Task<T> AsJson<T>(this HttpContent content, CancellationToken cancel = default) where T : notnull
    {
        var str = await content.ReadAsStringAsync(cancel);
        return JsonSerializer.Deserialize<T>(str, JsonWebOptions)
            ?? throw new JsonException("AsJson: did not expect null response");
    }

    public static unsafe void MarkDirectoryCompress(string path)
    {
        if (OperatingSystem.IsLinux())
        {
            MarkDirectoryCompressLinux(path);
            return;
        }

        if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
            return;

        fixed (char* pPath = path)
        {
            var handle = Win.CreateFileW(
                pPath,
                Win.GENERIC_ALL,
                FILE.FILE_SHARE_READ,
                null,
                OPEN.OPEN_EXISTING,
                FILE.FILE_FLAG_BACKUP_SEMANTICS,
                HANDLE.NULL);

            var lpBytesReturned = 0u;
            var lpInBuffer = (short)Win.COMPRESSION_FORMAT_DEFAULT;

            _ = Win.DeviceIoControl(
                handle,
                FSCTL.FSCTL_SET_COMPRESSION,
                &lpInBuffer,
                sizeof(short),
                null,
                0,
                &lpBytesReturned,
                null);

            _ = Win.CloseHandle(handle);
        }
    }

    // Equivalent of `chattr +c`: new files created in the directory inherit the flag.
    // Only btrfs (and f2fs with compression enabled) honor it; elsewhere the ioctl fails and we silently ignore it.
    private static unsafe void MarkDirectoryCompressLinux(string path)
    {
        var fd = Libc.open(path, Libc.O_RDONLY | Libc.O_CLOEXEC);
        if (fd < 0)
            return;

        try
        {
            var flags = 0;
            if (Libc.ioctl(fd, Libc.FS_IOC_GETFLAGS, &flags) < 0)
                return;

            flags = (flags | Libc.FS_COMPR_FL) & ~Libc.FS_NOCOMP_FL;
            _ = Libc.ioctl(fd, Libc.FS_IOC_SETFLAGS, &flags);
        }
        finally
        {
            _ = Libc.close(fd);
        }
    }

    public static void EnsureDirectoryExists(string dir)
    {
        if (!Directory.Exists(dir))
            _ = Directory.CreateDirectory(dir);
    }

    public static async Task DownloadToStream(this HttpClient client, string uri, Stream stream,
        DownloadProgressCallback? progress = null, CancellationToken cancel = default, long maxSize = long.MaxValue)
        => await Task.Run(async () =>
            {
                using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancel);
                _ = response.EnsureSuccessStatusCode();

                await CopyResponse(response, stream, 0, progress, cancel, maxSize);
            }, cancel);

    /// <summary>
    /// Downloads to the end of <paramref name="stream"/>, asking the server only for the part it doesn't have yet.
    /// </summary>
    public static async Task ResumeDownloadToStream(this HttpClient client, string uri, Stream stream,
        DownloadProgressCallback? progress = null, CancellationToken cancel = default, long maxSize = long.MaxValue,
        long? sizeHint = null)
        => await Task.Run(async () =>
            {
                var offset = stream.Length;

                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                if (offset > 0)
                    request.Headers.Range = new RangeHeaderValue(offset, null);

                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);

                if (offset > 0 && response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
                    return;

                _ = response.EnsureSuccessStatusCode();

                if (response.StatusCode != HttpStatusCode.PartialContent)
                {
                    offset = 0;
                    stream.SetLength(0);
                }
                else if (response.Content.Headers.ContentRange?.From != offset)
                {
                    stream.SetLength(0);
                    throw new HttpRequestException("Server sent a different range than requested");
                }

                _ = stream.Seek(offset, SeekOrigin.Begin);
                await CopyResponse(response, stream, offset, progress, cancel, maxSize, sizeHint);
            }, cancel);

    private static async Task CopyResponse(HttpResponseMessage response, Stream stream, long offset,
        DownloadProgressCallback? progress, CancellationToken cancel, long maxSize, long? sizeHint = null)
    {
        if (offset + response.Content.Headers.ContentLength > maxSize)
            throw SizeLimitStream.CreateException(maxSize);

        await using var contentStream = new SizeLimitStream(
            new ThrottledStream(new StallTimeoutStream(await response.Content.ReadAsStreamAsync(cancel))),
            maxSize - offset);
        var totalLength = (offset + response.Content.Headers.ContentLength) ?? sizeHint;
        if (totalLength.HasValue)
        {
            progress?.Invoke(offset, totalLength.Value);
        }

        const int BufferLength = 128 * 1024;

        var totalRead = offset;
        var lastReported = offset;
        var progressLimiter = new ProgressLimiter();
        var buffer = ArrayPool<byte>.Shared.Rent(BufferLength);

        try
        {
            int read;
            while ((read = await contentStream.ReadAsync(buffer.AsMemory(0, BufferLength), cancel)) > 0)
            {
                await stream.WriteAsync(buffer.AsMemory(0, read), cancel);

                totalRead += read;
                if (totalLength.HasValue && progressLimiter.TryReport())
                {
                    lastReported = totalRead;
                    progress?.Invoke(totalRead, totalLength.Value);
                }
            }

            if (totalLength.HasValue && lastReported != totalRead)
                progress?.Invoke(totalRead, totalLength.Value);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public static void ChmodPlusX(string path)
    {
        var f = new UnixFileInfo(path);
        f.FileAccessPermissions |=
            FileAccessPermissions.UserExecute
                | FileAccessPermissions.GroupExecute
                | FileAccessPermissions.OtherExecute;
    }
}
