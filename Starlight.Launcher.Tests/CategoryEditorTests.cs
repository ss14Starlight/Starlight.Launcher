using System.Text.Json;
using Starlight.Launcher.UI.Models.Data;

namespace Starlight.Launcher.Tests;

public sealed class CategoryEditorTests
{
    private const string Favorites = ServerCategory.Favorites;

    private static FavoriteServer Server(string address, params string[] categories) => new(address, address, "") { Categories = categories };

    private static IEnumerable<string> Addresses(IEnumerable<FavoriteServer> servers) => servers.Select(x => x.Address);

    [Fact]
    public void OldFile_PutsServersIntoFavorites()
    {
        var server = JsonSerializer.Deserialize<FavoriteServer>("""{"Name":"A","Address":"ss14://a","HubAddress":""}""")!;
        Assert.Equal([Favorites], server.Categories);

        server = JsonSerializer.Deserialize<FavoriteServer>(JsonSerializer.Serialize(server with { Categories = ["RP"] }))!;
        Assert.Equal(["RP"], server.Categories);
    }

    [Fact]
    public void Resolve_FavoritesAreFirst_AndUnknownCategoriesAreKept()
    {
        var result = CategoryEditor.Resolve(
            [new("RP"), new(Favorites) { Collapsed = true }, new("rp")],
            [Server("a", "RP", "Lost")]);

        Assert.Equal([new(Favorites) { Collapsed = true }, new("RP"), new("Lost")], result);
        Assert.Equal([new(Favorites)], CategoryEditor.Resolve([], []));
    }

    [Fact]
    public void Toggle_AddsAndRemoves_ServerWithoutCategoriesDisappears()
    {
        List<FavoriteServer> servers = [];

        CategoryEditor.Toggle(servers, Server("a"), "RP");
        CategoryEditor.Toggle(servers, Server("A"), Favorites);
        Assert.Equal(["RP", Favorites], Assert.Single(servers).Categories);

        CategoryEditor.Toggle(servers, Server("a"), "rp");
        Assert.Equal([Favorites], Assert.Single(servers).Categories);

        CategoryEditor.Toggle(servers, Server("a"), Favorites);
        Assert.Empty(servers);
    }

    [Fact]
    public void Rename_ChangesOnlyThisCategory()
    {
        List<FavoriteServer> servers = [Server("a", Favorites, "RP"), Server("b", "Other")];

        CategoryEditor.Rename(servers, "RP", "MRP");

        Assert.Equal([Favorites, "MRP"], servers[0].Categories);
        Assert.Equal(["Other"], servers[1].Categories);
    }

    [Fact]
    public void Delete_ServersFallOut()
    {
        List<FavoriteServer> servers = [Server("a", Favorites, "RP"), Server("b", "RP"), Server("c", "Other")];

        CategoryEditor.Delete(servers, "RP");

        Assert.Equal(["a", "c"], Addresses(servers));
        Assert.Equal([Favorites], servers[0].Categories);
    }

    [Fact]
    public void Move_ReordersInsideOfCategory_OthersKeepPlaces()
    {
        List<FavoriteServer> servers = [Server("a", "RP"), Server("x", Favorites), Server("b", "RP"), Server("c", "RP")];

        CategoryEditor.Move(servers, "c", "RP", "RP", ["c", "a", "b"]);

        Assert.Equal(["c", "x", "a", "b"], Addresses(servers));
    }

    [Fact]
    public void Move_ToAnotherCategory_ReplacesOnlyTheSourceOne()
    {
        List<FavoriteServer> servers = [Server("a", Favorites, "Other"), Server("b", "RP"), Server("c", "RP")];

        CategoryEditor.Move(servers, "a", Favorites, "RP", ["b", "a", "c"]);

        Assert.Equal(["b", "a", "c"], Addresses(servers));
        Assert.Equal(["Other", "RP"], servers[1].Categories);
    }
}
