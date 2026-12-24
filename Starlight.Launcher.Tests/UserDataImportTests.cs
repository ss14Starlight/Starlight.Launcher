using System.Globalization;
using Linguini.Bundle;
using Linguini.Bundle.Builder;
using Linguini.Shared.Types.Bundle;
using Linguini.Syntax.Parser;
using Starlight.Launcher.Services.Localization;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Components.Atoms.Settings;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.Journal;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Tests;

public sealed class UserDataImportTests
{
    private const UserDataImportSections AllSections =
        UserDataImportSections.Cdns | UserDataImportSections.Proxy | UserDataImportSections.AuthServers;

    private static readonly AppSettings _current = new()
    {
        Proxy = new ProxySettings { Mode = ProxyMode.Custom, Address = "http://mine:1", Username = "me", EncryptedPassword = "secret" },
    };

    private static readonly AppSettings _imported = new()
    {
        RobustCdns = [new() { Name = "New", Urls = ["https://cdn.example/"], PublicKey = "new-key" }],
        Proxy = new ProxySettings { Mode = ProxyMode.Custom, Address = "http://other:2", Username = "you" },
        AuthServerUrls = ["https://auth.example/"],
        SelectedAuthServer = "https://auth.example/",
        Theme = AppTheme.Midnight,
    };

    private static UserDataTransfer.UserData Read(
        AppSettings settings, IEnumerable<FavoriteServer>? favorites = null, IEnumerable<ServerNote>? notes = null)
        => UserDataTransfer.Parse(UserDataTransfer.Export(settings, favorites ?? [], notes ?? []))!;

    private static AppSettings Apply(UserDataImportSections sections, params string[] cdnKeys)
        => UserDataTransfer.ApplySettings(_current, Read(_imported).Settings, new UserDataImportApproval(sections, cdnKeys, []));

    [Fact]
    public void Preview_GroupsChangesBySection()
    {
        var preview = UserDataTransfer.Preview(_current, [], [], Read(_imported));

        Assert.Equal(
            [
                (nameof(AppSettings.AuthServerUrls), UserDataImportSections.AuthServers),
                (nameof(AppSettings.Proxy), UserDataImportSections.Proxy),
                (nameof(AppSettings.RobustCdns), UserDataImportSections.Cdns),
                (nameof(AppSettings.SelectedAuthServer), UserDataImportSections.AuthServers),
                (nameof(AppSettings.Theme), UserDataImportSections.None),
            ],
            preview.Changes.Select(c => (c.Key, c.Section)).OrderBy(c => c.Key, StringComparer.Ordinal));
        Assert.Equal("new-key", Assert.Single(preview.NewCdns).PublicKey);

        var proxy = preview.Changes.Single(c => c.Section == UserDataImportSections.Proxy);
        Assert.Contains("http://mine:1", proxy.CurrentValue);
        Assert.Contains("http://other:2", proxy.NewValue);
        Assert.DoesNotContain("secret", proxy.CurrentValue);
    }

    [Fact]
    public void Preview_SameData_HasNoChanges()
    {
        List<FavoriteServer> favorites = [new("A", "ss14://a.example.com", "")];
        List<ServerNote> notes = [new("ss14://a.example.com") { Note = "note" }];

        var preview = UserDataTransfer.Preview(_current, favorites, notes, Read(_current, favorites, notes));

        Assert.Empty(preview.Changes);
        Assert.Empty(preview.NewFavorites);
        Assert.Equal((0, 0), (preview.NewNotes, preview.ReplacedNotes));
    }

    [Fact]
    public void Preview_DefaultCdnsWrittenOut_AreNotAChange()
    {
        var data = Read(new AppSettings { RobustCdns = AppSettings.DefaultRobustCdns });

        Assert.Empty(UserDataTransfer.Preview(new AppSettings(), [], [], data).Changes);
    }

    [Fact]
    public void Preview_CountsFavoritesAndNotes()
    {
        var data = Read(
            _current,
            [new("A", "ss14://a.example.com", ""), new("B", "ss14://b.example.com", "")],
            [new("ss14://a.example.com") { Note = "changed" }, new("ss14://b.example.com") { Rating = 3 }]);

        var preview = UserDataTransfer.Preview(
            _current, [new("A", "ss14://a.example.com", "")], [new("ss14://a.example.com") { Note = "note" }], data);

        Assert.Equal("ss14://b.example.com", Assert.Single(preview.NewFavorites).Address);
        Assert.Equal((1, 1), (preview.NewNotes, preview.ReplacedNotes));
    }

    [Theory]
    [InlineData(UserDataImportSections.None)]
    [InlineData(UserDataImportSections.Cdns)]
    [InlineData(UserDataImportSections.Proxy)]
    [InlineData(UserDataImportSections.AuthServers)]
    [InlineData(AllSections)]
    public void Apply_ChangesOnlyApprovedSections(UserDataImportSections sections)
    {
        var result = Apply(sections, "new-key");

        var cdns = sections.HasFlag(UserDataImportSections.Cdns);
        var proxy = sections.HasFlag(UserDataImportSections.Proxy);
        var auth = sections.HasFlag(UserDataImportSections.AuthServers) ? _imported : _current;

        Assert.Equal(cdns ? "New" : null, result.RobustCdns?[0].Name);
        Assert.Equal(proxy ? _imported.Proxy : _current.Proxy, result.Proxy);
        Assert.Equal(auth.AuthServerUrls, result.AuthServerUrls);
        Assert.Equal(auth.SelectedAuthServer, result.SelectedAuthServer);
        Assert.Equal(AppTheme.Midnight, result.Theme);
    }

    [Fact]
    public void Apply_CdnSectionWithoutTrustedKey_KeepsCurrentCdns()
        => Assert.Null(Apply(AllSections).RobustCdns);

    [Fact]
    public void SettingLabels_ExistInDefaultLocale()
        => Assert.All(SettingLabels.Keys.Values, k => Assert.Contains(k, LocalizationKeysTests.DefaultKeys.Keys));

    [Theory]
    [InlineData("en-US", 0, "No changes")]
    [InlineData("en-US", 1, "1 change")]
    [InlineData("en-US", 5, "5 changes")]
    [InlineData("ru-RU", 0, "Без изменений")]
    [InlineData("ru-RU", 1, "1 изменение")]
    [InlineData("ru-RU", 2, "2 изменения")]
    [InlineData("ru-RU", 5, "5 изменений")]
    [InlineData("it-IT", 1, "1 modifica")]
    public void ChangeCount_IsPluralized(string culture, int count, string expected)
    {
        var assembly = typeof(LocalizationManager).Assembly;
        var resource = assembly.GetManifestResourceNames()
            .Single(n => n.StartsWith(culture, StringComparison.Ordinal) && n.EndsWith("import-preview-dialog.ftl", StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
        var bundle = LinguiniBuilder.Builder().CultureInfo(new CultureInfo(culture)).SkipResources().SetUseIsolating(false).UncheckedBuild();
        bundle.AddResourceOverriding(LinguiniParser.FromTextReader(reader, resource).Parse());

        var args = new Dictionary<string, IFluentType> { ["count"] = (FluentNumber)count };
        Assert.Equal(expected, bundle.GetMessage("import-preview-dialog-changes", args: args));
    }
}
