using System;
using System.Diagnostics;

namespace Robust.Launcher.Api.Utility;

public sealed class ProgressLimiter
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(150);

    private long _lastReport = Stopwatch.GetTimestamp();

    public bool TryReport()
    {
        if (Stopwatch.GetElapsedTime(_lastReport) < Interval)
            return false;

        _lastReport = Stopwatch.GetTimestamp();
        return true;
    }
}
