using Starlight.Launcher.Services.GameLaunch;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.LocalServer;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Tests;

public sealed class SecretsTests
{
    private static readonly AppSettings _settings = new()
    {
        Proxy = new ProxySettings { Mode = ProxyMode.Custom, Address = "http://proxy:1", Username = "me", EncryptedPassword = "HIDDEN-1" },
        ClientCVarOverrides = "a.b=1;auth.token=HIDDEN-2\nDiscord.API_KEY = HIDDEN-3\nc.d=2",
        AuthServerUrls = ["https://user:HIDDEN-4@auth.example/"],
        LocalServerSources =
        [
            new()
            {
                Name = "Server",
                Url = "https://server.example/manifest",
                CVarOverrides =
                [
                    new("database", "pg_password", ServerCVarType.String, "HIDDEN-5"),
                    new("log", "enabled", ServerCVarType.Bool, "true"),
                ],
            },
        ],
    };

    [Fact]
    public void ExportedFile_HasNoSecrets()
    {
        var json = UserDataTransfer.Export(_settings, [], []);

        Assert.DoesNotContain("HIDDEN", json);
        Assert.Contains("a.b=1", json);
        Assert.Contains("c.d=2", json);
        Assert.Contains("auth.example", json);
    }

    [Fact]
    public void ImportOfOwnFile_KeepsSecrets()
    {
        var data = UserDataTransfer.Parse(UserDataTransfer.Export(_settings, [], []))!;
        var approval = new UserDataImportApproval(
            UserDataImportSections.Cdns | UserDataImportSections.Proxy | UserDataImportSections.AuthServers, [], []);

        var result = UserDataTransfer.ApplySettings(_settings, data.Settings, approval);

        Assert.Equal(_settings.Proxy, result.Proxy);
        Assert.Equal(_settings.AuthServerUrls, result.AuthServerUrls);
        Assert.Contains("auth.token=HIDDEN-2", result.ClientCVarOverrides);
        Assert.Contains("HIDDEN-3", result.ClientCVarOverrides);
        Assert.Contains(result.LocalServerSources[0].CVarOverrides, c => c.Value == "HIDDEN-5");
    }

    [Fact]
    public void ProxyPassword_IsNotSentToImportedProxy()
    {
        var other = _settings with { Proxy = _settings.Proxy with { Address = "http://evil:1" } };
        var data = UserDataTransfer.Parse(UserDataTransfer.Export(other, [], []))!;

        var result = UserDataTransfer.ApplySettings(_settings, data.Settings, new UserDataImportApproval(UserDataImportSections.Proxy, [], []));

        Assert.Equal("http://evil:1", result.Proxy.Address);
        Assert.Equal("", result.Proxy.EncryptedPassword);
    }

    [Fact]
    public void LoggedCommand_HidesCVarValues()
    {
        var log = Connector.DescribeCommand("loader", ["--username", "me", "--cvar", "auth.token=HIDDEN=1"]);

        Assert.DoesNotContain("HIDDEN", log);
        Assert.Contains("auth.token=***", log);
        Assert.Contains("me", log);
    }
}
