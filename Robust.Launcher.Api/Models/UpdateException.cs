using System;

namespace Robust.Launcher.Api.Models;

public class UpdateException(string message, Exception? inner = null) : Exception(message, inner)
{
}

public sealed class NoEngineForPlatformException(string message) : UpdateException(message);
public sealed class NoModuleForPlatformException(string message) : UpdateException(message);

/// <summary>
/// The download server stopped sending data mid-transfer.
/// </summary>
public sealed class DownloadStalledException(TimeSpan timeout)
    : UpdateException($"Download stalled: no data received for {timeout.TotalSeconds:0} seconds.");
