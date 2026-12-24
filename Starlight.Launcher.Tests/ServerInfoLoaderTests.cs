using Robust.Launcher.Api.Models.ServerStatus;
using Starlight.Launcher.Services.ServerStatus;

namespace Starlight.Launcher.Tests;

public sealed class ServerInfoLoaderTests
{
    [Fact]
    public async Task ServerIsFetchedOnlyAfterItIsOnline()
    {
        var fetched = new TaskCompletionSource<ServerStatusCode>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var loader = new ServerInfoLoader(data =>
        {
            _ = fetched.TrySetResult(data.Status);
            return Task.CompletedTask;
        });

        var server = new ServerStatusData("ss14://example.com", "https://hub.example.com/") { Status = ServerStatusCode.FetchingStatus };
        loader.Request(server);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.False(fetched.Task.IsCompleted);

        server.Status = ServerStatusCode.Online;
        loader.Request(server);
        Assert.Equal(ServerStatusCode.Online, await fetched.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }
}
