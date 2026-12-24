using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using System.Text.Unicode;
using Starlight.Launcher.Services.DeepLink;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.Journal;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Services.Settings;

/// <summary>
/// File format for moving settings, favorites and server notes between computers.
/// Secrets are left out on export, and the ones already on this computer are kept on import.
/// </summary>
public static partial class UserDataTransfer
{
    private const string FileFormat = "starlight-launcher-user-data";
    private const int FileVersion = 1;

    private static readonly JsonSerializerOptions _options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private static readonly JsonSerializerOptions _displayOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly IReadOnlyList<JsonPropertyInfo> _exported = [.. JsonSerializerOptions.Default
        .GetTypeInfo<AppSettings>()
        .Properties
        .Where(p => p.Get is not null
            && p.Set is not null
            && p.AttributeProvider?.IsDefined(typeof(NotExportedAttribute), true) != true)];

    public sealed record UserData(JsonObject Settings, List<FavoriteServer> Favorites, List<ServerNote> Notes);

    private sealed record Header(string? Format, int Version);

    private sealed record Content
    {
        public JsonObject Settings { get; init; } = [];
        public List<FavoriteServer> Favorites { get; init; } = [];
        public List<ServerNote> Notes { get; init; } = [];
    }

    public static string Export(AppSettings settings, IEnumerable<FavoriteServer> favorites, IEnumerable<ServerNote> notes)
    {
        var document = new JsonObject
        {
            [nameof(Header.Format)] = FileFormat,
            [nameof(Header.Version)] = FileVersion,
            [nameof(Content.Settings)] = MapStrings(ToNode(RemoveSecrets(settings)), RemoveUrlCredentials),
            [nameof(Content.Favorites)] = JsonSerializer.SerializeToNode(favorites, _options),
            [nameof(Content.Notes)] = JsonSerializer.SerializeToNode(notes, _options),
        };

        return document.ToJsonString(_options);
    }

    /// <summary>
    /// Returns null if the file was made by a newer launcher with another format version.
    /// </summary>
    /// <exception cref="JsonException">Not a valid user data file.</exception>
    public static UserData? Parse(string json)
    {
        var root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false });
        if (root is not JsonObject || root.Deserialize<Header>(_options) is not { Format: FileFormat } header)
            throw new JsonException("Not a launcher user data file.");

        if (header.Version > FileVersion)
            return null;

        ThrowOnNullItems(root);

        var content = root.Deserialize<Content>(_options)!;
        return new UserData(
            content.Settings,
            [.. content.Favorites.Where(f => LauncherCommands.GetServerKey(f.Address) is not null)],
            [.. content.Notes.Where(n => !n.IsEmpty && LauncherCommands.GetServerKey(n.Address) is not null)]);
    }

    /// <summary>
    /// What importing <paramref name="data"/> with everything approved would change.
    /// </summary>
    /// <exception cref="JsonException">A value has a wrong type.</exception>
    public static UserDataImportPreview Preview(
        AppSettings current,
        IReadOnlyList<FavoriteServer> favorites,
        IEnumerable<ServerNote> notes,
        UserData data)
    {
        var settings = ReadSettings(current, data.Settings);
        var currentNotes = notes.ToDictionary(n => n.Address, StringComparer.OrdinalIgnoreCase);
        var importedNotes = data.Notes
            .GroupBy(n => n.Address, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .ToList();

        return new UserDataImportPreview(UserDataImportStatus.Success)
        {
            Changes = FindChanges(current, settings),
            NewCdns = FindNewCdns(current, settings),
            NewSources = FindNewSources(current, settings),
            NewFavorites = [.. MergeFavorites(favorites, data.Favorites).Skip(favorites.Count)],
            NewNotes = importedNotes.Count(n => !currentNotes.ContainsKey(n.Address)),
            ReplacedNotes = importedNotes.Count(n => currentNotes.TryGetValue(n.Address, out var known) && known != n),
        };
    }

    private static List<UserDataImportChange> FindChanges(AppSettings current, AppSettings imported)
    {
        var result = new List<UserDataImportChange>();
        foreach (var prop in _exported)
        {
            var before = ToDisplayNode(prop, current);
            var after = ToDisplayNode(prop, imported);
            if (!JsonNode.DeepEquals(before, after))
                result.Add(new(prop.Name, SectionOf(prop), Format(before), Format(after)));
        }

        return result;

        static string Format(JsonNode? node) => node?.ToJsonString(_displayOptions) ?? "null";
    }

    private static JsonNode? ToDisplayNode(JsonPropertyInfo prop, AppSettings settings)
    {
        var value = prop.Get!(settings);
        if (prop.Name == nameof(AppSettings.RobustCdns))
            value ??= AppSettings.DefaultRobustCdns;

        var node = JsonSerializer.SerializeToNode(value, prop.PropertyType, _displayOptions);
        if (prop.Name == nameof(AppSettings.Proxy))
            _ = node!.AsObject().Remove(nameof(ProxySettings.EncryptedPassword));

        return node;
    }

    private static UserDataImportSections SectionOf(JsonPropertyInfo prop) => prop.Name switch
    {
        nameof(AppSettings.RobustCdns) => UserDataImportSections.Cdns,
        nameof(AppSettings.Proxy) => UserDataImportSections.Proxy,
        nameof(AppSettings.AuthServerUrls) or nameof(AppSettings.SelectedAuthServer) => UserDataImportSections.AuthServers,
        _ => UserDataImportSections.None,
    };

    private static List<RobustCdnConfig> FindNewCdns(AppSettings current, AppSettings imported)
    {
        List<RobustCdnConfig> known = [.. AppSettings.DefaultRobustCdns, .. current.RobustCdns ?? []];
        return [.. (imported.RobustCdns ?? []).Where(c => !string.IsNullOrWhiteSpace(c.PublicKey)
            && !known.Exists(k => AppSettings.IsSameCdnKey(k.PublicKey, c.PublicKey)))];
    }

    private static List<LocalServerSourceConfig> FindNewSources(AppSettings current, AppSettings imported)
    {
        var known = new AppSettings().LocalServerSources.Concat(current.LocalServerSources).Select(s => s.Url).ToHashSet();
        return [.. imported.LocalServerSources.Where(s => !string.IsNullOrWhiteSpace(s.Url) && !known.Contains(s.Url))];
    }

    /// <summary>
    /// Copy of <paramref name="current"/> with the imported values. Settings missing in the file stay as they are.
    /// Sections missing in <paramref name="approval"/> are kept, and so are current CDNs or local server sources
    /// if the file has a new one that is not approved.
    /// </summary>
    /// <exception cref="JsonException">A value has a wrong type.</exception>
    public static AppSettings ApplySettings(AppSettings current, JsonObject imported, UserDataImportApproval approval)
    {
        var result = ReadSettings(current, imported);

        foreach (var prop in _exported)
        {
            if (!approval.Sections.HasFlag(SectionOf(prop)))
                prop.Set!(result, prop.Get!(current));
        }

        if (!FindNewCdns(current, result).TrueForAll(c => approval.CdnKeys.Contains(c.PublicKey)))
            result = result with { RobustCdns = current.RobustCdns };

        if (!FindNewSources(current, result).TrueForAll(s => approval.SourceUrls.Contains(s.Url)))
            result = result with { LocalServerSources = current.LocalServerSources };

        return result;
    }

    private static AppSettings ReadSettings(AppSettings current, JsonObject imported)
    {
        var knownUrls = new Dictionary<string, string>();
        _ = MapStrings(ToNode(current), s =>
        {
            var clean = RemoveUrlCredentials(s);
            if (clean != s)
                knownUrls[clean] = s;

            return s;
        });

        var result = current with { };
        foreach (var prop in _exported)
        {
            if (!imported.TryGetPropertyValue(prop.Name, out var node))
                continue;

            if (node is null && !prop.IsSetNullable)
                throw new JsonException($"{prop.Name} can't be null.");

            var value = MapStrings(node, s => knownUrls.GetValueOrDefault(s, s)).Deserialize(prop.PropertyType, _options);

            // Another launcher version may have options this one doesn't know.
            if (prop.PropertyType.IsEnum && !Enum.IsDefined(prop.PropertyType, value!))
                continue;

            prop.Set!(result, value);
        }

        return RestoreSecrets(result, current);
    }

    /// <summary>
    /// Existing favorites keep their order and names, missing ones are added to the end.
    /// </summary>
    public static List<FavoriteServer> MergeFavorites(IReadOnlyList<FavoriteServer> current, IEnumerable<FavoriteServer> imported)
    {
        var known = current.Select(f => f.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. current, .. imported.Where(f => known.Add(f.Address))];
    }

    private static JsonObject ToNode(AppSettings settings)
    {
        var result = new JsonObject();
        foreach (var prop in _exported)
            result[prop.Name] = JsonSerializer.SerializeToNode(prop.Get!(settings), prop.PropertyType, _options);

        return result;
    }

    #region Secrets

    [GeneratedRegex("token|password|secret|credential|webhook|api_?key", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretName();

    private static bool IsSecretEntry(string entry) => SecretName().IsMatch(GetEntryName(entry));

    private static string GetEntryName(string entry) => entry.Split('=', 2)[0].Trim();

    private static AppSettings RemoveSecrets(AppSettings settings) => settings with
    {
        Proxy = settings.Proxy with { EncryptedPassword = "" },
        ClientCVarOverrides = RemoveSecretCVars(settings.ClientCVarOverrides),
        LocalServerSources = [.. settings.LocalServerSources.Select(s => s with
        {
            CVarOverrides = [.. s.CVarOverrides.Where(c => !SecretName().IsMatch(c.Key))],
        })],
    };

    private static AppSettings RestoreSecrets(AppSettings imported, AppSettings current)
    {
        var sameProxy = (imported.Proxy.Address, imported.Proxy.Username) == (current.Proxy.Address, current.Proxy.Username);

        return imported with
        {
            Proxy = imported.Proxy with { EncryptedPassword = sameProxy ? current.Proxy.EncryptedPassword : "" },
            ClientCVarOverrides = RestoreSecretCVars(imported.ClientCVarOverrides, current.ClientCVarOverrides),
            Hubs = [.. imported.Hubs.Where(h => h.HubUri.IsAbsoluteUri)],
            LocalServerSources = [.. imported.LocalServerSources.Select(s =>
            {
                var known = current.LocalServerSources.Find(c => c.Url == s.Url && c.Name == s.Name);
                var lost = known?.CVarOverrides
                    .Where(c => SecretName().IsMatch(c.Key) && s.CVarOverrides.All(i => i.Key != c.Key)) ?? [];
                return s with { CVarOverrides = [.. s.CVarOverrides, .. lost] };
            })],
        };
    }

    internal static string RemoveSecretCVars(string raw)
    {
        var lines = new List<string>();
        foreach (var line in raw.Split('\n'))
        {
            var entries = line.Split(';');
            var kept = entries.Where(e => !IsSecretEntry(e)).ToList();
            if (kept.Count > 0)
                lines.Add(string.Join(';', kept));
        }

        return string.Join('\n', lines);
    }

    private static string RestoreSecretCVars(string imported, string current)
    {
        char[] separators = [';', '\n', '\r'];
        var names = imported.Split(separators).Select(GetEntryName).ToHashSet();
        var lost = current.Split(separators).Where(e => IsSecretEntry(e) && !names.Contains(GetEntryName(e))).ToList();
        if (lost.Count == 0)
            return imported;

        return string.Join('\n', imported.Length == 0 ? lost : [imported, .. lost]);
    }

    private static string RemoveUrlCredentials(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.UserInfo.Length == 0)
            return value;

        return new UriBuilder(uri) { UserName = "", Password = "" }.Uri.AbsoluteUri;
    }

    #endregion Secrets

    private static JsonNode? MapStrings(JsonNode? node, Func<string, string> map) => node switch
    {
        JsonObject obj => new JsonObject(obj.Select(p => KeyValuePair.Create(p.Key, MapStrings(p.Value, map)))),
        JsonArray array => new JsonArray([.. array.Select(i => MapStrings(i, map))]),
        JsonValue value when value.GetValueKind() == JsonValueKind.String => JsonValue.Create(map(value.GetValue<string>())),
        _ => node?.DeepClone(),
    };

    private static void ThrowOnNullItems(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (_, value) in obj)
                    ThrowOnNullItems(value);

                break;

            case JsonArray array:
                foreach (var item in array)
                    ThrowOnNullItems(item ?? throw new JsonException("Unexpected null in a list."));

                break;
        }
    }
}
