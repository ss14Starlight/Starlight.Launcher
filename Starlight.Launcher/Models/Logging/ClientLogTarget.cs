using System.Text;
using Serilog;

namespace Starlight.Launcher.Models.Logging;

internal sealed class ClientLogTarget : IAsyncDisposable
{
    private const string OldSuffix = ".old";

    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly long _maxBytes;

    private FileStream _file;
    private long _rotateAt;

    public string Path { get; }

    private ClientLogTarget(string path, FileStream file, long maxBytes)
    {
        Path = path;
        _file = file;
        _maxBytes = maxBytes;
        _rotateAt = maxBytes;
    }

    public static ClientLogTarget OpenAppend(string path, long maxBytes = 0)
    {
        if (maxBytes > 0)
        {
            // Files written before the limit was set or lowered.
            TrimToTail(path, maxBytes);
            TrimToTail(OldPath(path), maxBytes);
        }

        return new ClientLogTarget(path, OpenFile(path), maxBytes);
    }

    public static string OldPath(string path)
        => System.IO.Path.ChangeExtension(path, OldSuffix + System.IO.Path.GetExtension(path));

    public static string GetBaseName(string fileName)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(fileName);
        foreach (var suffix in (ReadOnlySpan<string>)[OldSuffix, ".stdout", ".stderr"])
        {
            if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                name = name[..^suffix.Length];
        }

        return name;
    }

    private static FileStream OpenFile(string path)
        => new(
            path,
            FileMode.Append,
            FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete,
            4096,
            FileOptions.Asynchronous);

    private static void TrimToTail(string path, long maxBytes)
    {
        var temp = path + ".tmp";
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length <= maxBytes)
                return;

            using (var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var target = File.Create(temp))
            {
                _ = source.Seek(-maxBytes, SeekOrigin.End);
                source.CopyTo(target);
            }

            File.Move(temp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning(e, "Failed to trim client log {Path}", path);
            try
            {
                File.Delete(temp);
            }
            catch (Exception deleteError) when (deleteError is IOException or UnauthorizedAccessException)
            {
                Log.Debug(deleteError, "Failed to delete {Path}", temp);
            }
        }
    }

    private async ValueTask RotateAsync()
    {
        var size = _file.Length;
        await _file.DisposeAsync();

        try
        {
            File.Move(Path, OldPath(Path), overwrite: true);
            _rotateAt = _maxBytes;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warning(e, "Failed to rotate client log {Path}", Path);
            _rotateAt = size + _maxBytes;
        }

        _file = OpenFile(Path);
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancel = default)
    {
        await _lock.WaitAsync(cancel);
        try
        {
            if (_maxBytes > 0 && _file.Length > 0 && _file.Length + data.Length > _rotateAt)
                await RotateAsync();

            await _file.WriteAsync(data, cancel);
            await _file.FlushAsync(cancel);
        }
        finally
        {
            _ = _lock.Release();
        }
    }

    public ValueTask WriteTextAsync(string text, CancellationToken cancel = default)
        => WriteAsync(Encoding.UTF8.GetBytes(text), cancel);

    public async ValueTask DisposeAsync()
    {
        await _file.DisposeAsync();
        _lock.Dispose();
    }
}

internal sealed class ClientLogStream(ClientLogTarget target) : Stream
{
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        => target.WriteAsync(buffer, cancellationToken);

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => target.WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Write(byte[] buffer, int offset, int count)
        => target.WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}

public sealed class ClientLogSession : IAsyncDisposable
{
    private readonly ClientLogTarget _stdout;
    private readonly ClientLogTarget? _stderr;
    private readonly Action? _onDisposed;

    public Stream Stdout { get; }
    public Stream Stderr { get; }
    public string StdoutPath => _stdout.Path;
    public string StderrPath => (_stderr ?? _stdout).Path;

    internal ClientLogSession(ClientLogTarget stdout, ClientLogTarget? stderr, Action? onDisposed = null)
    {
        _stdout = stdout;
        _stderr = stderr;
        _onDisposed = onDisposed;

        Stdout = new ClientLogStream(stdout);
        Stderr = new ClientLogStream(stderr ?? stdout);
    }

    public async ValueTask WriteProcessStartedAsync(int pid)
    {
        var text = $"=== pid: {pid}\n";
        await _stdout.WriteTextAsync(text);
        if (_stderr != null)
            await _stderr.WriteTextAsync(text);
    }

    public async ValueTask WriteExitAsync(int? exitCode, IEnumerable<string>? crashDumps = null)
    {
        var text = $"\n--- CLIENT EXITED (code: {exitCode?.ToString() ?? "unknown"}) "
            + $"at {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} ---\n";

        foreach (var dump in crashDumps ?? [])
            text += $"--- CRASH DUMP: {dump} ---\n";

        await _stdout.WriteTextAsync(text);
        if (_stderr != null)
            await _stderr.WriteTextAsync(text);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _stdout.DisposeAsync();
            if (_stderr != null)
                await _stderr.DisposeAsync();
        }
        finally
        {
            _onDisposed?.Invoke();
        }
    }
}
