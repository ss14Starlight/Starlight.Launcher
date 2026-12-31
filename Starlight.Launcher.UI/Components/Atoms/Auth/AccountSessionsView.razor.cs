using Microsoft.AspNetCore.Components;
using Serilog;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Auth;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Auth;

public partial class AccountSessionsView : LocalizedComponentBase
{
    [Parameter, EditorRequired] public LoggedInAccount Account { get; set; } = default!;
    [Parameter] public bool Busy { get; set; }

    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private IDialogService _dialogService { get; set; } = default!;
    [Inject] private ISnackbar _snackbar { get; set; } = default!;

    private AccountSessionsResult? _result;
    private bool _loading;
    private bool _working;
    private (Guid UserId, string? Discord, string? Steam)? _loadedFor;
    private CancellationTokenSource? _cts;

    protected override async Task OnParametersSetAsync()
    {
        var key = (Account.UserId, Account.LoginInfo.DiscordSessionId, Account.LoginInfo.SteamSessionId);
        if (_loadedFor == key)
            return;

        if (_loadedFor?.UserId != Account.UserId)
            _result = null;

        _loadedFor = key;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        var cts = _cts = new CancellationTokenSource();
        var cancel = cts.Token;

        _loading = true;

        AccountSessionsResult result;
        try
        {
            result = await _bridge.GetAccountSessionsAsync(Account, cancel);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to load sessions");
            result = new(AccountSessionsStatus.Unavailable);
        }

        if (cancel.IsCancellationRequested)
            return;

        _result = result;
        _loading = false;
    }

    private async Task RevokeAsync(AccountSession session)
    {
        var account = Account;
        if (IsCurrent(session) && !await ConfirmAsync("auth-sessions-revoke", "auth-sessions-revoke-current-confirm"))
            return;

        if (await RunAsync(() => _bridge.RevokeAccountSessionAsync(account, session.Id), "auth-sessions-revoked")
            && account.UserId == Account.UserId
            && _result?.Sessions is { } sessions)
        {
            _result = _result with { Sessions = [.. sessions.Where(x => x.Id != session.Id)] };
        }
    }

    private async Task RevokeAllAsync()
    {
        var account = Account;
        if (await ConfirmAsync("auth-sessions-revoke-all", "auth-sessions-revoke-all-confirm"))
            _ = await RunAsync(() => _bridge.RevokeAllAccountSessionsAsync(account), "auth-sessions-revoked-all");
    }

    private async Task<bool> ConfirmAsync(string titleKey, string messageKey)
        => await _dialogService.ShowMessageBoxAsync(
            L[titleKey],
            L[messageKey],
            yesText: L[titleKey],
            cancelText: L["general-cancel"]) == true;

    private async Task<bool> RunAsync(Func<Task<AccountSessionsStatus>> action, string successKey)
    {
        _working = true;
        StateHasChanged();
        try
        {
            var status = await action();
            var success = status == AccountSessionsStatus.Success;
            _ = _snackbar.Add(success ? L[successKey] : ErrorText(status), success ? Severity.Success : Severity.Error);
            return success;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to revoke sessions");
            _ = _snackbar.Add(ErrorText(AccountSessionsStatus.Unavailable), Severity.Error);
            return false;
        }
        finally
        {
            _working = false;
        }
    }

    private bool IsCurrent(AccountSession session)
        => session.Id == Account.LoginInfo.DiscordSessionId || session.Id == Account.LoginInfo.SteamSessionId;

    private string Describe(AccountSession session)
    {
        var renewed = Format(session.RenewedUtc);
        return session.CreatedUtc is { } created
            ? L.GetString("auth-sessions-dates", ("created", Format(created)), ("renewed", renewed))
            : L.GetString("auth-sessions-renewed", ("renewed", renewed));

        static string Format(DateTime utc) => utc.ToLocalTime().ToString("g");
    }

    private string ErrorText(AccountSessionsStatus status) => status switch
    {
        AccountSessionsStatus.NotLinked => L["auth-profile-not-linked-hint"],
        AccountSessionsStatus.Unauthorized => L["auth-sessions-error-unauthorized"],
        _ => L["auth-sessions-error-unavailable"],
    };

    public override void Dispose()
    {
        base.Dispose();
        _cts?.Cancel();
        _cts?.Dispose();
        GC.SuppressFinalize(this);
    }
}
