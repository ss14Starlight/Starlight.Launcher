using System.Text;

namespace Starlight.Launcher.Helpers;

public static class AtomicFile
{
    public static void Write(string path, byte[] content, UnixFileMode? unixMode = null)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var temp = path + ".tmp";
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };

        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = unixMode;

        File.Delete(temp);

        using (var stream = new FileStream(temp, options))
        {
            stream.Write(content);

            stream.Flush(flushToDisk: true);
        }

        File.Move(temp, path, true);
    }

    public static void Write(string path, string content) => Write(path, Encoding.UTF8.GetBytes(content));

    public static Task WriteAsync(string path, byte[] content, UnixFileMode? unixMode = null)
        => Task.Run(() => Write(path, content, unixMode));

    public static Task WriteAsync(string path, string content) => Task.Run(() => Write(path, content));
}
