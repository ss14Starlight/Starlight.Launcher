namespace Starlight.Launcher.UI.Models.Diagnostics;

public enum ConnectionCheckKind
{
    Proxy,
    Dns,
    Hub,
    Auth,
    Cdn,
}

public enum ConnectionCheckState
{
    Ok,

    /// <summary>
    /// Works, but not in full: a backup address had to be used or some names were not resolved.
    /// </summary>
    Degraded,

    Failed,

    /// <summary>
    /// Nothing to check, e.g. no proxy is used.
    /// </summary>
    Skipped,
}

public enum ConnectionProblem
{
    None,
    NameNotResolved,
    Unreachable,
    Timeout,

    /// <summary>
    /// Connection was established and then dropped.
    /// </summary>
    Interrupted,

    Tls,
    ProxyRefused,
    HttpStatus,

    /// <summary>
    /// Something else answered instead of the server, usually a sign-in page of a public network or a block page.
    /// </summary>
    ForeignAnswer,
}

public enum ConnectionVerdict
{
    Ok,
    OkDegraded,
    NoNetwork,
    ProxyUnreachable,
    ProxyRefused,
    DnsFailed,
    ForeignAnswer,
    TlsFailed,
    ServersDown,
    Blocked,

    /// <summary>
    /// Only some services do not work, see the failed items.
    /// </summary>
    Partial,
}

public sealed record ConnectionCheckItem(ConnectionCheckKind Kind, string Target, ConnectionCheckState State)
{
    public ConnectionProblem Problem { get; init; }

    /// <summary>
    /// Set for <see cref="ConnectionProblem.HttpStatus"/>.
    /// </summary>
    public int? StatusCode { get; init; }

    public TimeSpan? Elapsed { get; init; }
}

public sealed record ConnectionReport(IReadOnlyList<ConnectionCheckItem> Items, ConnectionVerdict Verdict)
{
    public static ConnectionReport Create(IReadOnlyList<ConnectionCheckItem> items, bool networkAvailable)
        => new(items, Judge(items, networkAvailable));

    private static ConnectionVerdict Judge(IReadOnlyList<ConnectionCheckItem> items, bool networkAvailable)
    {
        var services = items.Where(i => i.Kind is ConnectionCheckKind.Hub or ConnectionCheckKind.Auth or ConnectionCheckKind.Cdn).ToList();
        var failed = services.Where(i => i.State == ConnectionCheckState.Failed).ToList();

        if (failed.Count == 0)
        {
            return services.Any(i => i.State == ConnectionCheckState.Degraded)
                ? ConnectionVerdict.OkDegraded
                : ConnectionVerdict.Ok;
        }

        if (!networkAvailable && failed.Count == services.Count)
            return ConnectionVerdict.NoNetwork;

        if (items.Any(i => i is { Kind: ConnectionCheckKind.Proxy, State: ConnectionCheckState.Failed }))
            return ConnectionVerdict.ProxyUnreachable;

        if (failed.Count < services.Count)
            return ConnectionVerdict.Partial;

        if (failed.Any(i => i.Problem == ConnectionProblem.ProxyRefused))
            return ConnectionVerdict.ProxyRefused;

        if (failed.TrueForAll(i => i.Problem == ConnectionProblem.NameNotResolved))
            return ConnectionVerdict.DnsFailed;

        if (failed.TrueForAll(i => i.Problem == ConnectionProblem.ForeignAnswer))
            return ConnectionVerdict.ForeignAnswer;

        if (failed.TrueForAll(i => i.Problem == ConnectionProblem.Tls))
            return ConnectionVerdict.TlsFailed;

        return failed.TrueForAll(i => i is { Problem: ConnectionProblem.HttpStatus, StatusCode: >= 500 })
            ? ConnectionVerdict.ServersDown
            : ConnectionVerdict.Blocked;
    }
}
