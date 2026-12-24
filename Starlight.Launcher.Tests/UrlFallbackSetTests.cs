using System.Net;
using Robust.Launcher.Api.Utility;

namespace Starlight.Launcher.Tests;

public sealed class UrlFallbackSetTests
{
    private sealed class Handler(Func<HttpRequestMessage, HttpContent> respond) : HttpMessageHandler
    {
        public List<string> Hosts { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Hosts.Add(request.RequestUri!.Host);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = respond(request) });
        }
    }

    // Delivers headers, then breaks like a throttled connection.
    private sealed class BrokenContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => throw new IOException("connection reset");

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    [Fact]
    public async Task BrokenPrimary_FallsBack_AndIsNotTriedFirstAgain()
    {
        var handler = new Handler(r => r.RequestUri!.Host == "main.example" ? new BrokenContent() : new StringContent("ok"));
        using var http = new HttpClient(handler);
        var set = new UrlFallbackSet(["https://main.example/", "https://spare.example/"]);
        var cancel = TestContext.Current.CancellationToken;

        Assert.Equal("ok", await set.GetStringAsync(http, cancel));
        Assert.Equal("https://spare.example/", set.GetPreferredUrl());

        handler.Hosts.Clear();
        Assert.Equal("ok", await (set + "manifest.json").GetStringAsync(http, cancel));
        Assert.Equal(["spare.example"], handler.Hosts);
    }

    [Fact]
    public async Task WorkingPrimary_IsTheOnlyOneAsked()
    {
        var handler = new Handler(_ => new StringContent("ok"));
        using var http = new HttpClient(handler);
        var set = new UrlFallbackSet(["https://main.example/", "https://spare.example/"]);

        _ = await set.GetStringAsync(http, TestContext.Current.CancellationToken);

        Assert.Equal(["main.example"], handler.Hosts);
        Assert.Equal("https://main.example/", set.GetPreferredUrl());
    }

    [Fact]
    public void PreferredIndex_NeverGoesBack()
    {
        var stats = new UrlFallbackSetStats(3);
        stats.AddSuccessfulRequest(2);
        stats.AddSuccessfulRequest(0);

        Assert.Equal(2, stats.PreferredIndex);
    }

    [Theory]
    [InlineData("https://auth.spacestation14.com/", 2)]
    [InlineData("https://hub.spacestation14.com", 2)]
    [InlineData("https://robust-builds.cdn.spacestation14.com/", 2)]
    [InlineData("https://auth.playss14.com/", 1)]
    [InlineData("https://auth.spacestation14.com.evil.example/", 1)]
    public void OnlyOfficialServices_GetFallback(string url, int count)
        => Assert.Equal(count, OfficialMirrors.For(url).Urls.Length);
}
