namespace Starlight.Launcher.Services.GameLaunch;

/// <summary>
/// Daily time window, may cross midnight. Equal start and end mean the whole day.
/// </summary>
internal static class PreloadSchedule
{
    public static bool IsOpen(TimeOnly start, TimeOnly end, TimeOnly now)
        => start == end || now.IsBetween(start, end);

    public static TimeSpan UntilOpen(TimeOnly start, TimeOnly end, TimeOnly now)
        => IsOpen(start, end, now) ? TimeSpan.Zero : start - now;
}
