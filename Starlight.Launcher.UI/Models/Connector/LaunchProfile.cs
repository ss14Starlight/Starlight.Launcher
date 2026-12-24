namespace Starlight.Launcher.UI.Models.Connector;

/// <summary>
/// Launch options of a single server, applied on top of the global settings.
/// </summary>
public sealed record LaunchProfile(string Address)
{
    /// <summary>
    /// Account used for this server. Null means the one selected in the launcher.
    /// </summary>
    public Guid? AccountId { get; init; }

    /// <summary>
    /// Client cvars in the format of <see cref="Settings.AppSettings.ClientCVarOverrides"/>. They win over the global ones.
    /// </summary>
    public string CVars { get; init; } = "";

    /// <summary>
    /// Extra client command line, parts with spaces are put in double quotes.
    /// </summary>
    public string Arguments { get; init; } = "";

    /// <summary>
    /// Overrides <see cref="Settings.AppSettings.CompatMode"/>. Null keeps the global value.
    /// </summary>
    public bool? CompatMode { get; init; }

    public bool IsEmpty => AccountId is null
        && string.IsNullOrWhiteSpace(CVars)
        && string.IsNullOrWhiteSpace(Arguments)
        && CompatMode is null;
}
