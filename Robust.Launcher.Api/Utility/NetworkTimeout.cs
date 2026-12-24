using System;

namespace Robust.Launcher.Api.Utility;

public static class NetworkTimeout
{
    /// <summary>
    /// HttpClient reports its own timeout as a cancellation, only the inner exception tells it apart from a real one.
    /// </summary>
    public static bool IsTimeout(Exception e)
        => e is OperationCanceledException { InnerException: TimeoutException };
}
