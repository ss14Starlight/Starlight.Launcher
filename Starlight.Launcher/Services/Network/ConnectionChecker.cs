using System.Collections.Immutable;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.Models.EngineManager;
using Starlight.Launcher.Services.Auth;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Diagnostics;

namespace Starlight.Launcher.Services.Network;

public sealed class ConnectionChecker(HttpClient http, IWebProxy proxy, SettingsService settings, ICdnRegistry cdns, LoginManager logins)
{
    internal sealed record Target(ConnectionCheckKind Kind, ImmutableArray<string> Urls);

    private sealed record Attempt(ConnectionProblem Problem, TimeSpan Elapsed, int? StatusCode = null);

    internal TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Covers what attempts can't limit themselves, e.g. a system proxy script that takes forever.
    /// </summary>
    internal TimeSpan TotalTimeout { get; init; } = TimeSpan.FromSeconds(30);

    internal Func<string, CancellationToken, Task> Resolve { get; init; } = ResolveAsync;

    internal Func<Uri, CancellationToken, Task> ConnectToProxy { get; init; } = ConnectAsync;

    internal Func<bool> IsNetworkAvailable { get; init; } = NetworkInterface.GetIsNetworkAvailable;

    public Task<ConnectionReport> CheckAsync(CancellationToken cancel) => CheckAsync(GetTargets, cancel);

    /// <exception cref="TimeoutException">Check did not finish within <see cref="TotalTimeout"/>.</exception>
    internal async Task<ConnectionReport> CheckAsync(Func<IReadOnlyList<Target>> getTargets, CancellationToken cancel)
        => await Task.Run(() => RunAsync(getTargets(), cancel), cancel).WaitAsync(TotalTimeout, cancel);

    private async Task<ConnectionReport> RunAsync(IReadOnlyList<Target> targets, CancellationToken cancel)
    {
        var routes = targets
            .SelectMany(t => t.Urls)
            .Select(url => new Uri(url))
            .DistinctBy(uri => uri.IdnHost)
            .Select(uri => (Uri: uri, Proxy: GetProxy(uri)))
            .ToList();

        var proxies = routes.Select(r => r.Proxy).OfType<Uri>().DistinctBy(p => p.Authority).ToList();

        var hosts = routes.Where(r => r.Proxy is null or { Scheme: "socks4" }).Select(r => r.Uri.IdnHost).ToList();

        List<Task<ConnectionCheckItem>> checks =
        [
            .. proxies.Select(p => CheckProxyAsync(p, cancel)),
            CheckDnsAsync(hosts, cancel),
            .. targets.Select(t => CheckServiceAsync(t, cancel)),
        ];

        List<ConnectionCheckItem> items = [.. await Task.WhenAll(checks)];
        if (proxies.Count == 0)
            items.Insert(0, new(ConnectionCheckKind.Proxy, "", ConnectionCheckState.Skipped));

        var report = ConnectionReport.Create(items, IsNetworkAvailable());
        Log.Information("Connection check: {Verdict}", report.Verdict);
        return report;
    }

    private List<Target> GetTargets()
    {
        var current = settings.GetSettings();
        var authServers = new[] { current.SelectedAuthServer, logins.ActiveAccount?.LoginInfo.AuthServerUrl }
            .OfType<string>()
            .Where(url => Uri.TryCreate(url, UriKind.Absolute, out _))
            .DistinctBy(url => url.TrimEnd('/'), StringComparer.OrdinalIgnoreCase);

        return
        [
            .. current.Hubs
                .OrderBy(h => h.Priority)
                .Select(h => new Target(
                    ConnectionCheckKind.Hub,
                    [.. OfficialMirrors.For(h.HubUri).Urls.Select(url => url.TrimEnd('/') + "/api/servers")])),
            .. authServers.Select(url => new Target(ConnectionCheckKind.Auth, (OfficialMirrors.For(url) + "api/auth/ping").Urls)),
            .. cdns.Cdns.Select(cdn => new Target(ConnectionCheckKind.Cdn, cdn.BuildsManifest.Urls)),
        ];
    }

    private Uri? GetProxy(Uri uri)
        => !proxy.IsBypassed(uri) && proxy.GetProxy(uri) is { } used && used != uri ? used : null;

    private async Task<ConnectionCheckItem> CheckProxyAsync(Uri address, CancellationToken cancel)
    {
        var attempt = await AttemptAsync(address.Authority, async token =>
        {
            await ConnectToProxy(address, token);
            return (ConnectionProblem.None, null);
        }, cancel);

        return ToItem(ConnectionCheckKind.Proxy, address.Authority, attempt);
    }

    private async Task<ConnectionCheckItem> CheckDnsAsync(List<string> hosts, CancellationToken cancel)
    {
        if (hosts.Count == 0)
            return new(ConnectionCheckKind.Dns, "", ConnectionCheckState.Skipped);

        var attempts = await Task.WhenAll(hosts.Select(host => AttemptAsync(host, async token =>
        {
            await Resolve(host, token);
            return (ConnectionProblem.None, null);
        }, cancel)));

        var unresolved = hosts.Where((_, i) => attempts[i].Problem != ConnectionProblem.None).ToList();
        var elapsed = attempts.Max(a => a.Elapsed);
        if (unresolved.Count == 0)
            return new(ConnectionCheckKind.Dns, "", ConnectionCheckState.Ok) { Elapsed = elapsed };

        var state = unresolved.Count == hosts.Count ? ConnectionCheckState.Failed : ConnectionCheckState.Degraded;
        return new(ConnectionCheckKind.Dns, string.Join(", ", unresolved), state)
        {
            Problem = ConnectionProblem.NameNotResolved,
            Elapsed = elapsed,
        };
    }

    private async Task<ConnectionCheckItem> CheckServiceAsync(Target target, CancellationToken cancel)
    {
        Attempt? first = null;
        foreach (var url in target.Urls)
        {
            var attempt = await AttemptAsync(url, token => RequestAsync(target.Kind, url, token), cancel);
            if (attempt.Problem == ConnectionProblem.None)
            {
                var item = ToItem(target.Kind, new Uri(url).Host, attempt);
                return first == null ? item : item with { State = ConnectionCheckState.Degraded };
            }

            first ??= attempt;
        }

        return ToItem(target.Kind, new Uri(target.Urls[0]).Host, first!);
    }

    private async Task<(ConnectionProblem, int?)> RequestAsync(ConnectionCheckKind kind, string url, CancellationToken cancel)
    {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel);
        var body = await response.Content.ReadAsByteArrayAsync(cancel);
        var status = (int)response.StatusCode;

        if (response.StatusCode == HttpStatusCode.ProxyAuthenticationRequired)
            return (ConnectionProblem.ProxyRefused, status);

        if (kind == ConnectionCheckKind.Auth && response.StatusCode == HttpStatusCode.Unauthorized)
            return (ConnectionProblem.None, null);

        if (!response.IsSuccessStatusCode)
            return (ConnectionProblem.HttpStatus, status);

        var genuine = kind switch
        {
            ConnectionCheckKind.Hub => HasJsonRoot(body, JsonValueKind.Array),
            ConnectionCheckKind.Cdn => HasJsonRoot(body, JsonValueKind.Object),
            _ => false,
        };
        return (genuine ? ConnectionProblem.None : ConnectionProblem.ForeignAnswer, null);
    }

    private static bool HasJsonRoot(byte[] body, JsonValueKind kind)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.ValueKind == kind;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private async Task<Attempt> AttemptAsync(
        string name,
        Func<CancellationToken, Task<(ConnectionProblem Problem, int? StatusCode)>> action,
        CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(AttemptTimeout);
        var watch = Stopwatch.StartNew();

        try
        {
            var (problem, statusCode) = await action(timeout.Token).WaitAsync(timeout.Token);
            if (problem != ConnectionProblem.None)
                Log.Warning("Connection check of {Name} failed: {Problem} {StatusCode}", name, problem, statusCode);

            return new(problem, watch.Elapsed, statusCode);
        }
        catch (Exception e)
        {
            cancel.ThrowIfCancellationRequested();

            var problem = timeout.IsCancellationRequested ? ConnectionProblem.Timeout : Classify(e);
            Log.Warning(e, "Connection check of {Name} failed: {Problem}", name, problem);
            return new(problem, watch.Elapsed);
        }
    }

    internal static ConnectionProblem Classify(Exception e)
    {
        var chain = Flatten(e).ToList();

        if (chain.Exists(x => x is HttpRequestException { HttpRequestError: HttpRequestError.ProxyTunnelError }))
            return ConnectionProblem.ProxyRefused;

        if (chain.Exists(x => x is HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError }
            or SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData or SocketError.NoRecovery }))
        {
            return ConnectionProblem.NameNotResolved;
        }

        if (chain.Exists(x => x is SocketException { SocketErrorCode: SocketError.ConnectionReset or SocketError.ConnectionAborted }))
            return ConnectionProblem.Interrupted;

        if (chain.Exists(x => x is AuthenticationException))
            return ConnectionProblem.Tls;

        if (chain.Exists(x => x is TimeoutException or OperationCanceledException or SocketException { SocketErrorCode: SocketError.TimedOut }))
            return ConnectionProblem.Timeout;

        return chain.Exists(x => x is SocketException) ? ConnectionProblem.Unreachable : ConnectionProblem.Interrupted;
    }

    private static IEnumerable<Exception> Flatten(Exception e)
    {
        IEnumerable<Exception> inner = e switch
        {
            AggregateException aggregate => aggregate.InnerExceptions,
            { InnerException: { } single } => [single],
            _ => [],
        };
        return inner.SelectMany(Flatten).Prepend(e);
    }

    private static ConnectionCheckItem ToItem(ConnectionCheckKind kind, string target, Attempt attempt)
        => new(kind, target, attempt.Problem == ConnectionProblem.None ? ConnectionCheckState.Ok : ConnectionCheckState.Failed)
        {
            Problem = attempt.Problem,
            StatusCode = attempt.StatusCode,
            Elapsed = attempt.Elapsed,
        };

    private static async Task ResolveAsync(string host, CancellationToken cancel)
    {
        if (!IPAddress.TryParse(host, out _))
            _ = await Dns.GetHostEntryAsync(host, cancel);
    }

    private static async Task ConnectAsync(Uri address, CancellationToken cancel)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(address.IdnHost, address.Port, cancel);
    }
}
