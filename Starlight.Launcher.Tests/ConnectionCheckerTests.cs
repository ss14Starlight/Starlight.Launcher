using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using Starlight.Launcher.Services.Network;
using Starlight.Launcher.UI.Components.Atoms.Settings;
using Starlight.Launcher.UI.Models.Diagnostics;

namespace Starlight.Launcher.Tests;

public sealed class ConnectionCheckerTests
{
    private static readonly ConnectionChecker.Target[] _targets =
    [
        new(ConnectionCheckKind.Hub, ["https://hub.example/api/servers", "https://hub-spare.example/api/servers"]),
        new(ConnectionCheckKind.Auth, ["https://auth.example/api/auth/ping"]),
        new(ConnectionCheckKind.Cdn, ["https://cdn.example/manifest.json"]),
    ];

    private sealed class Handler(Func<string, HttpResponseMessage?> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(Respond(request.RequestUri!.Host));

        private HttpResponseMessage Respond(string host)
        {
            if (respond(host) is { } response)
                return response;

            if (host.StartsWith("hub", StringComparison.Ordinal))
                return Answer(HttpStatusCode.OK, "[]");

            return host.StartsWith("auth", StringComparison.Ordinal)
                ? Answer(HttpStatusCode.Unauthorized, "")
                : Answer(HttpStatusCode.OK, "{}");
        }
    }

    private static HttpResponseMessage Answer(HttpStatusCode code, string body) => new(code) { Content = new StringContent(body) };

    private static async Task<ConnectionReport> CheckAsync(
        Func<string, HttpResponseMessage?>? respond = null,
        Func<string, CancellationToken, Task>? resolve = null,
        Func<Uri, CancellationToken, Task>? connect = null,
        string? proxy = null,
        bool network = true)
    {
        using var http = new HttpClient(new Handler(respond ?? (_ => null)));
        var checker = new ConnectionChecker(http, new WebProxy(proxy), null!, null!, null!)
        {
            AttemptTimeout = TimeSpan.FromMilliseconds(500),
            Resolve = resolve ?? ((_, _) => Task.CompletedTask),
            ConnectToProxy = connect ?? ((_, _) => Task.CompletedTask),
            IsNetworkAvailable = () => network,
        };
        return await checker.CheckAsync(() => _targets, TestContext.Current.CancellationToken);
    }

    private static ConnectionCheckItem Item(ConnectionReport report, ConnectionCheckKind kind) => report.Items.Single(i => i.Kind == kind);

    [Fact]
    public async Task EverythingAnswers_IsOk()
    {
        var report = await CheckAsync();

        Assert.Equal(ConnectionVerdict.Ok, report.Verdict);
        Assert.Equal(ConnectionCheckState.Skipped, Item(report, ConnectionCheckKind.Proxy).State);
        Assert.All(report.Items.Skip(1), i => Assert.Equal(ConnectionCheckState.Ok, i.State));
    }

    [Fact]
    public async Task BackupAddress_IsDegraded()
    {
        var report = await CheckAsync(host => host == "hub.example" ? throw new HttpRequestException("reset") : null);

        Assert.Equal(ConnectionVerdict.OkDegraded, report.Verdict);
        Assert.Equal("hub-spare.example", Item(report, ConnectionCheckKind.Hub).Target);
    }

    [Fact]
    public async Task OneServiceDown_IsPartial()
    {
        var report = await CheckAsync(host => host == "cdn.example" ? Answer(HttpStatusCode.BadGateway, "") : null);

        Assert.Equal(ConnectionVerdict.Partial, report.Verdict);
        var cdn = Item(report, ConnectionCheckKind.Cdn);
        Assert.Equal((ConnectionCheckState.Failed, ConnectionProblem.HttpStatus, 502), (cdn.State, cdn.Problem, cdn.StatusCode));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, ConnectionVerdict.ForeignAnswer)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ConnectionVerdict.ServersDown)]
    [InlineData(HttpStatusCode.Forbidden, ConnectionVerdict.Blocked)]
    [InlineData(HttpStatusCode.ProxyAuthenticationRequired, ConnectionVerdict.ProxyRefused)]
    public async Task SameAnswerFromEveryone_Verdict(HttpStatusCode code, ConnectionVerdict verdict)
        => Assert.Equal(verdict, (await CheckAsync(_ => Answer(code, "<html>Sign in</html>"))).Verdict);

    [Fact]
    public async Task StalledBody_IsTimeout()
    {
        var report = await CheckAsync(_ => new(HttpStatusCode.OK) { Content = new StreamContent(new StalledStream()) });

        Assert.Equal(ConnectionVerdict.Blocked, report.Verdict);
        Assert.Equal(ConnectionProblem.Timeout, Item(report, ConnectionCheckKind.Hub).Problem);
    }

    [Theory]
    [InlineData(true, ConnectionVerdict.DnsFailed)]
    [InlineData(false, ConnectionVerdict.NoNetwork)]
    public async Task NothingResolved_Verdict(bool network, ConnectionVerdict verdict)
    {
        var error = new SocketException((int)SocketError.HostNotFound);
        var report = await CheckAsync(
            _ => throw new HttpRequestException("dns", error),
            (_, _) => Task.FromException(error),
            network: network);

        Assert.Equal(verdict, report.Verdict);
        Assert.Equal(ConnectionCheckState.Failed, Item(report, ConnectionCheckKind.Dns).State);
    }

    [Fact]
    public async Task DnsIgnoringCancellation_DoesNotHang()
    {
        var report = await CheckAsync(resolve: (_, _) => new TaskCompletionSource().Task);

        Assert.Equal(ConnectionCheckState.Failed, Item(report, ConnectionCheckKind.Dns).State);
        Assert.Equal(ConnectionVerdict.Ok, report.Verdict);
    }

    [Fact]
    public async Task DeadProxy_IsBlamed_AndDnsIsNotAsked()
    {
        var error = new SocketException((int)SocketError.ConnectionRefused);
        var report = await CheckAsync(
            _ => throw new HttpRequestException("proxy", error),
            (_, _) => throw new InvalidOperationException("Names are resolved by the proxy"),
            (_, _) => Task.FromException(error),
            "http://proxy.example:3128");

        Assert.Equal(ConnectionVerdict.ProxyUnreachable, report.Verdict);
        Assert.Equal("proxy.example:3128", Item(report, ConnectionCheckKind.Proxy).Target);
        Assert.Equal(ConnectionCheckState.Skipped, Item(report, ConnectionCheckKind.Dns).State);
    }

    [Fact]
    public async Task Cancellation_IsNotReportedAsFailure()
    {
        using var http = new HttpClient(new Handler(_ => null));
        using var cts = new CancellationTokenSource();
        var checker = new ConnectionChecker(http, new WebProxy(), null!, null!, null!)
        {
            Resolve = (_, token) => Task.Delay(Timeout.Infinite, token),
        };

        var check = checker.CheckAsync(() => _targets, cts.Token);
        await cts.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check);
    }

    [Fact]
    public void Classify_LooksInside()
    {
        static HttpRequestException Tls(Exception inner) => new(HttpRequestError.SecureConnectionError, "tls", inner);

        Assert.Equal(ConnectionProblem.Tls, ConnectionChecker.Classify(Tls(new AuthenticationException())));
        Assert.Equal(ConnectionProblem.Interrupted,
            ConnectionChecker.Classify(Tls(new IOException("reset", new SocketException((int)SocketError.ConnectionReset)))));
        Assert.Equal(ConnectionProblem.ProxyRefused,
            ConnectionChecker.Classify(new HttpRequestException(HttpRequestError.ProxyTunnelError)));
        Assert.Equal(ConnectionProblem.Unreachable,
            ConnectionChecker.Classify(new HttpRequestException("connect",
                new AggregateException(new SocketException((int)SocketError.NetworkUnreachable), new SocketException((int)SocketError.ConnectionRefused)))));
    }

    [Fact]
    public void EveryOutcomeHasText()
    {
        var keys = Enum.GetValues<ConnectionVerdict>().SelectMany(v => new[] { ConnectionCheckOption.VerdictKey(v), ConnectionCheckOption.AdviceKey(v) })
            .Concat(Enum.GetValues<ConnectionProblem>().Where(p => p != ConnectionProblem.None).Select(ConnectionCheckOption.ProblemKey))
            .Concat(Enum.GetValues<ConnectionCheckKind>().Select(ConnectionCheckOption.KindKey));

        Assert.All(keys, key => Assert.Contains(key, LocalizationKeysTests.DefaultKeys.Keys));
    }

    private sealed class StalledStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            => Task.Delay(Timeout.Infinite, cancellationToken);
    }
}
