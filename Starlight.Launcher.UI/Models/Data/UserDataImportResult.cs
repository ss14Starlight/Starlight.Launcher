namespace Starlight.Launcher.UI.Models.Data;

public enum UserDataImportStatus
{
    Success,
    InvalidFile,
    NewerVersion,
    Failed,
}

public readonly record struct UserDataImportResult(
    UserDataImportStatus Status,
    int AddedFavorites = 0,
    int ImportedNotes = 0,
    bool ProxyPasswordMissing = false);

[Flags]
public enum UserDataImportSections
{
    None = 0,
    Cdns = 1 << 0,
    Proxy = 1 << 1,
    AuthServers = 1 << 2,
}

/// <summary>
/// What the player agreed to import: sensitive sections, new CDN keys and new local server source URLs.
/// </summary>
public sealed record UserDataImportApproval(
    UserDataImportSections Sections,
    IReadOnlyCollection<string> CdnKeys,
    IReadOnlyCollection<string> SourceUrls)
{
    public static UserDataImportApproval None { get; } = new(UserDataImportSections.None, [], []);
}
