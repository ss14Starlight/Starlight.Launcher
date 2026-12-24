using Robust.Launcher.Api.Api;
using Starlight.Launcher.Services.ServerStatus;
using Starlight.Launcher.UI.Models.HubServerFetcher;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Tests;

public sealed class HubServerMergeTests
{
    private static HubServerListEntry Entry(string address, string hub)
        => new(address, hub, null!);

    [Fact]
    public void PendingHubsAreSkipped()
    {
        var merged = HubServerFetcher.MergeByPriority([null, [Entry("ss14://a", "second")]]);

        Assert.Equal("second", Assert.Single(merged).Value.HubAddress);
    }

    [Fact]
    public void HigherPriorityHubWinsWhenItAnswersLater()
    {
        IReadOnlyList<HubServerListEntry>?[] results = [null, [Entry("ss14://a", "second"), Entry("ss14://b", "second")]];
        Assert.Equal("second", HubServerFetcher.MergeByPriority(results)["ss14://a"].HubAddress);

        results[0] = [Entry("SS14://A", "first")];
        var merged = HubServerFetcher.MergeByPriority(results);

        Assert.Equal(2, merged.Count);
        Assert.Equal("first", merged["ss14://a"].HubAddress);
        Assert.Equal("second", merged["ss14://b"].HubAddress);
    }

    [Fact]
    public void SavedServersReplaceOnlyUnavailableHubs()
    {
        const string ok = "https://ok.example/";
        const string failed = "https://failed.example/";
        const string removed = "https://removed.example/";

        var status = new ServerApi.ServerStatus(null, 0, 0, null, null, null);
        HubServerListEntry[] saved =
        [
            new("ss14://both", failed, status),
            new("ss14://kept", failed, status),
            new("ss14://gone", ok, status),
            new("ss14://removed", removed, status),
        ];

        var merged = HubServerFetcher.MergeWithSaved(
            [null, [new("ss14://both", ok, status)]],
            saved,
            [new Hub { HubUri = new Uri(failed), Priority = 0 }]);

        Assert.Equal(2, merged.Count);
        Assert.Equal(ok, merged["ss14://both"].HubAddress);
        Assert.Equal(failed, merged["ss14://kept"].HubAddress);
    }
}
