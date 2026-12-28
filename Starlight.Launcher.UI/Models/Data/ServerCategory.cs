namespace Starlight.Launcher.UI.Models.Data;

public sealed record ServerCategory(string Name)
{
    public const string Favorites = "";

    public bool Collapsed { get; init; }
}
