namespace Starlight.Launcher.UI.Components.Atoms.ServerList;

public static class RoundTime
{
    public static string? Format(DateTime? startedAt)
    {
        if (startedAt is not { } start)
            return null;

        var elapsed = DateTime.UtcNow - start.ToUniversalTime();
        if (elapsed < TimeSpan.Zero)
            elapsed = TimeSpan.Zero;

        return elapsed.TotalHours >= 1
            ? $"{(int)elapsed.TotalHours}:{elapsed.Minutes:D2}:{elapsed.Seconds:D2}"
            : $"{elapsed.Minutes:D2}:{elapsed.Seconds:D2}";
    }
}
