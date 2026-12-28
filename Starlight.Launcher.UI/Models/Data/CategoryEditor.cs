namespace Starlight.Launcher.UI.Models.Data;

public static class CategoryEditor
{
    public static StringComparer NameComparer => StringComparer.OrdinalIgnoreCase;

    public static List<ServerCategory> Resolve(IEnumerable<ServerCategory> categories, IEnumerable<FavoriteServer> servers)
        => [.. categories
            .Concat([new ServerCategory(ServerCategory.Favorites)])
            .Concat(servers.SelectMany(x => x.Categories).Select(x => new ServerCategory(x)))
            .DistinctBy(x => x.Name, NameComparer)
            .OrderBy(x => x.Name != ServerCategory.Favorites)];

    public static FavoriteServer? Find(List<FavoriteServer> servers, string address)
        => servers.Find(x => IsSame(x.Address, address));

    public static bool IsIn(FavoriteServer server, string category) => server.Categories.Contains(category, NameComparer);

    public static void SetCategories(List<FavoriteServer> servers, FavoriteServer server, IEnumerable<string> categories)
    {
        var names = categories.Distinct(NameComparer).ToList();
        var index = servers.FindIndex(x => IsSame(x.Address, server.Address));

        if (names.Count == 0)
        {
            if (index >= 0)
                servers.RemoveAt(index);
        }
        else if (index >= 0)
        {
            servers[index] = servers[index] with { Categories = names };
        }
        else
        {
            servers.Add(server with { Categories = names });
        }
    }

    public static void Toggle(List<FavoriteServer> servers, FavoriteServer server, string category)
    {
        var current = Find(servers, server.Address)?.Categories ?? [];

        SetCategories(servers, server, current.Contains(category, NameComparer)
            ? current.Where(x => !NameComparer.Equals(x, category))
            : current.Append(category));
    }

    public static void Rename(List<FavoriteServer> servers, string category, string newName)
    {
        for (var i = 0; i < servers.Count; i++)
        {
            if (IsIn(servers[i], category))
            {
                servers[i] = servers[i] with
                {
                    Categories = [.. servers[i].Categories.Select(x => NameComparer.Equals(x, category) ? newName : x)],
                };
            }
        }
    }

    public static void Delete(List<FavoriteServer> servers, string category)
    {
        foreach (var server in servers.FindAll(x => IsIn(x, category)))
            Toggle(servers, server, category);
    }

    public static void Move(List<FavoriteServer> servers, string address, string from, string to, IReadOnlyList<string> order)
    {
        if (Find(servers, address) is not { } server)
            return;

        if (!NameComparer.Equals(from, to))
        {
            SetCategories(servers, server, server.Categories
                .Where(x => !NameComparer.Equals(x, from))
                .Append(to));
        }

        var places = order
            .Select((x, i) => (Address: x, Index: i))
            .DistinctBy(x => x.Address, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Address, x => x.Index, StringComparer.OrdinalIgnoreCase);
        var ordered = new Queue<FavoriteServer>(servers
            .Where(x => places.ContainsKey(x.Address))
            .OrderBy(x => places[x.Address]));

        for (var i = 0; i < servers.Count; i++)
        {
            if (places.ContainsKey(servers[i].Address))
                servers[i] = ordered.Dequeue();
        }
    }

    private static bool IsSame(string address, string other) => string.Equals(address, other, StringComparison.OrdinalIgnoreCase);
}
