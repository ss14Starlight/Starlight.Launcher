namespace Starlight.Launcher.Services.LocalServer;

internal sealed class CrashRestartPolicy
{
    public static readonly TimeSpan StableUptime = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan[] _delays =
    [
        TimeSpan.FromSeconds(3),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(20),
        TimeSpan.FromSeconds(40),
        TimeSpan.FromSeconds(60),
    ];

    public static int MaxAttempts => _delays.Length;

    /// <summary>
    /// Restarts in a row, without a stable run between them.
    /// </summary>
    public int Attempt { get; private set; }

    public void Reset() => Attempt = 0;

    /// <returns>Delay before the next start, or null if there were too many crashes in a row.</returns>
    public TimeSpan? NextDelay(TimeSpan uptime)
    {
        if (uptime >= StableUptime)
            Reset();

        return Attempt < _delays.Length ? _delays[Attempt++] : null;
    }
}
