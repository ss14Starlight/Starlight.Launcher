using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.UI.Models.Data;

public sealed record UserDataImportChange(string Key, UserDataImportSections Section, string CurrentValue, string NewValue);

public sealed record UserDataImportPreview(UserDataImportStatus Status)
{
    public IReadOnlyList<UserDataImportChange> Changes { get; init; } = [];

    public IReadOnlyList<RobustCdnConfig> NewCdns { get; init; } = [];

    public IReadOnlyList<LocalServerSourceConfig> NewSources { get; init; } = [];

    public IReadOnlyList<FavoriteServer> NewFavorites { get; init; } = [];
    public int NewNotes { get; init; }
    public int ReplacedNotes { get; init; }
}
