using Robust.Launcher.Api.Utility;

namespace Starlight.Launcher.UI.Models.Data;

public enum FavoriteEditResult
{
    Changed,
    NotFound,
    InvalidAddress,
    Duplicate,
}

public static class FavoriteEditor
{
    /// <summary>
    /// Renames a favorite and moves it to another address, keeping its place in <paramref name="favorites"/>.
    /// Empty name brings back the one the server reports.
    /// </summary>
    public static FavoriteEditResult TryEdit(List<FavoriteServer> favorites, string address, string? newName, string newAddress)
    {
        var index = favorites.FindIndex(x => x.Address == address);
        if (index < 0)
            return FavoriteEditResult.NotFound;

        var favorite = favorites[index];
        newName = newName?.Trim();
        newAddress = newAddress.Trim();

        if (newAddress != favorite.Address)
        {
            if (GetKey(newAddress) is not { } key)
                return FavoriteEditResult.InvalidAddress;

            if (favorites.Where((_, i) => i != index).Any(x => GetKey(x.Address) == key))
                return FavoriteEditResult.Duplicate;

            // Hub and stored name belong to the server that was at the old address.
            if (GetKey(favorite.Address) != key)
                favorite = favorite with { Name = newAddress, HubAddress = "" };
        }

        favorites[index] = favorite with
        {
            Address = newAddress,
            CustomName = string.IsNullOrEmpty(newName) ? null : newName,
        };
        return FavoriteEditResult.Changed;
    }

    private static string? GetKey(string address)
        => UriHelper.TryParseSs14Uri(address, out var uri)
            ? UriHelper.GetServerApiAddress(uri).GetLeftPart(UriPartial.Path)
            : null;
}
