namespace Starlight.Launcher.UI.Models.Auth;

public enum AccountSessionsStatus
{
    Success,
    NotLinked,
    Unauthorized,
    Unavailable,
}

public sealed record AccountSession
{
    public string Id { get; init; } = "";
    public string Provider { get; init; } = "";
    public string? Platform { get; init; }

    public DateTime? CreatedUtc { get; init; }
    public DateTime RenewedUtc { get; init; }
}

public sealed record AccountSessionsResult(AccountSessionsStatus Status, AccountSession[]? Sessions = null);
