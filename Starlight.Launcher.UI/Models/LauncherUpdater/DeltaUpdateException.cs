namespace Starlight.Launcher.UI.Models.LauncherUpdater;

/// <summary>
/// Installing a delta update failed and nothing was changed, the whole package should be used instead.
/// </summary>
public sealed class DeltaUpdateException(Exception inner) : Exception(inner.Message, inner);
