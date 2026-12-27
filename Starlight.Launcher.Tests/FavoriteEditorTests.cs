using Starlight.Launcher.UI.Models.Data;

namespace Starlight.Launcher.Tests;

public sealed class FavoriteEditorTests
{
    private static List<FavoriteServer> Favorites()
        => [
        new("First", "ss14://first.example.com", "https://hub.example/"),
        new("Second", "ss14://second.example.com", "https://hub.example/"),
    ];

    [Fact]
    public void Rename_KeepsEverythingElse()
    {
        var favorites = Favorites();

        Assert.Equal(FavoriteEditResult.Changed, FavoriteEditor.TryEdit(favorites, "ss14://first.example.com", " Mine ", "ss14://first.example.com"));
        Assert.Equal(Favorites()[0] with { CustomName = "Mine" }, favorites[0]);

        _ = FavoriteEditor.TryEdit(favorites, "ss14://first.example.com", " ", "ss14://first.example.com");
        Assert.Null(favorites[0].CustomName);
    }

    [Fact]
    public void NewAddress_DropsHubOfOldServer_AndKeepsPlace()
    {
        var favorites = Favorites();

        Assert.Equal(FavoriteEditResult.Changed, FavoriteEditor.TryEdit(favorites, "ss14://first.example.com", null, "ss14://third.example.com"));
        Assert.Equal("ss14://third.example.com", favorites[0].Address);
        Assert.Equal("", favorites[0].HubAddress);
    }

    [Theory]
    [InlineData("ss14://SECOND.example.com:1212/", FavoriteEditResult.Duplicate)]
    [InlineData("https://first.example.com", FavoriteEditResult.InvalidAddress)]
    public void BadAddress_ChangesNothing(string address, FavoriteEditResult expected)
    {
        var favorites = Favorites();

        Assert.Equal(expected, FavoriteEditor.TryEdit(favorites, "ss14://first.example.com", "x", address));
        Assert.Equal(Favorites(), favorites);
    }
}
