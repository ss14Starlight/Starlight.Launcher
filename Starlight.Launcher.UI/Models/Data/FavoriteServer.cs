namespace Starlight.Launcher.UI.Models.Data;

public record FavoriteServer(string? Name, string Address, string HubAddress)
{
    /// <summary>
    /// Name the player gave to the server. <see cref="Name"/> is only what the server was called when it was added.
    /// </summary>
    public string? CustomName { get; init; }

    public string? LastUsedName { get; set; }
    public string Address { get; set; } = Address;
    public string HubAddress { get; set; } = HubAddress;
}
