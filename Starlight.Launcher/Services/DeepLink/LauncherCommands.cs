using System.Diagnostics;
using System.Threading.Channels;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Utility;
using Starlight.Launcher.Services.Auth;
using Starlight.Launcher.Services.GameLaunch;
using Starlight.Launcher.Services.Journal;
using Starlight.Launcher.Services.Settings;

namespace Starlight.Launcher.Services.DeepLink;

public enum ConnectRejection
{
    NoAccount,
    SessionExpired,
    GameRunning,
    ProfileAccountMissing,
}

public class LauncherCommands(ILogger<LauncherCommands> logger, LoginManager loginManager, Connector connector, DiscordAuthService discordAuth, SteamAuthService steamAuth, SettingsService settings, JournalService journal, LaunchProfileService profiles)
{
    private readonly ILogger<LauncherCommands> _logger = logger;
    private readonly LoginManager _loginManager = loginManager;
    private readonly Connector _connector = connector;
    private readonly DiscordAuthService _discordAuth = discordAuth;
    private readonly SteamAuthService _steamAuth = steamAuth;
    private readonly SettingsService _settings = settings;
    private readonly JournalService _journal = journal;
    private readonly LaunchProfileService _profiles = profiles;
    public readonly Channel<LauncherActivationMessage> CommandChannel = Channel.CreateUnbounded<LauncherActivationMessage>();

    private static readonly TimeSpan _accountWaitTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan _uiWaitTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan _redialMinWait = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _redialMaxWait = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    ///   Raised when the launcher receives a connect command from another instance or a deep link.
    ///   The flag asks the UI to confirm first: any website can open a deep link.
    /// </summary>
    public event Func<string, bool, Task>? ConnectRequested;

    public event Action<ConnectRejection, string>? ConnectRejected;

    public bool IsGameRunning => _connector.ActiveLaunches > 0;

    private void ActivateWindow()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktopLifetime || desktopLifetime.MainWindow is not { } window)
        {
            _logger.LogWarning("ActivateWindow: can't find active window!!!");
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            window.Show();
            window.Activate();
        });
    }

    public async Task<ConnectRejection?> GetConnectRejectionAsync(string address)
    {
        // Wait for the startup token check rather than spinning on Unsure forever:
        // if the auth server is down that loop never ended and the connect command was lost.
        try
        {
            await _loginManager.FirstCheckCompleted.WaitAsync(_accountWaitTimeout);
        }
        catch (TimeoutException)
        {
            _logger.LogWarning("Account check did not finish in time; connecting with what we have");
        }

        var profileAccountId = _profiles.Get(address)?.AccountId;
        var account = profileAccountId is { } id ? _loginManager.GetAccount(id) : _loginManager.ActiveAccount;

        if (account == null)
            return profileAccountId is null ? ConnectRejection.NoAccount : ConnectRejection.ProfileAccountMissing;

        // Unreachable means we could not verify the token, not that it is bad. Let them try.
        if (account.Status == AccountLoginStatus.Expired)
            return ConnectRejection.SessionExpired;

        return IsGameRunning && _settings.GetSettings().PreventMultipleClients
            ? ConnectRejection.GameRunning
            : null;
    }

    private async Task Connect(string address, string? reason, bool isInternal)
    {
        _ = await WaitUntilAsync(() => ConnectRequested is not null, _uiWaitTimeout);

        if (await GetConnectRejectionAsync(address) is { } rejection)
        {
            _logger.LogWarning("Rejected connect command to {Address}: {Rejection}", address, rejection);
            if (!isInternal)
                ActivateWindow();

            ConnectRejected?.Invoke(rejection, address);
            return;
        }

        ActivateWindow();
        _logger.LogInformation("Connect command: \"{Address}\", \"{Reason}\"", address, reason);

        var handler = ConnectRequested;
        if (handler is null)
        {
            _logger.LogError("Connect: no UI handler subscribed to ConnectRequested");
            return;
        }

        var needsConfirmation = !isInternal && !IsKnownServer(address);
        if (needsConfirmation)
            _logger.LogInformation("Connect command targets a server outside favorites and history; asking the user");

        await handler(address, needsConfirmation);
    }

    private async Task WaitForRedialingClientAsync()
    {
        await Task.Delay(_redialMinWait);

        if (_settings.GetSettings().PreventMultipleClients && !await WaitUntilAsync(() => !IsGameRunning, _redialMaxWait))
            _logger.LogWarning("Redial: old client is still running after {Timeout}", _redialMaxWait);
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var elapsed = Stopwatch.StartNew();
        while (!condition())
        {
            if (elapsed.Elapsed >= timeout)
                return false;

            await Task.Delay(_pollInterval);
        }

        return true;
    }

    private bool IsKnownServer(string address)
    {
        if (GetServerKey(address) is not { } key)
            return false;

        return _settings.GetFavorites().Any(f => GetServerKey(f.Address) == key)
            || _journal.GetSessions().Any(s => GetServerKey(s.Address) == key);
    }

    public static string? GetServerKey(string? address)
    {
        if (string.IsNullOrWhiteSpace(address) || !UriHelper.TryParseSs14Uri(address.Trim(), out var uri))
            return null;

        return UriHelper.GetServerApiAddress(uri).GetLeftPart(UriPartial.Path);
    }

    public async ValueTask QueueMessage(LauncherActivationMessage message) => await CommandChannel.Writer.WriteAsync(message);

    /// <summary>
    /// Queues without waiting, for event handlers. The channel is unbounded, so this only fails after <see cref="Shutdown"/>.
    /// </summary>
    public void TryQueueMessage(LauncherActivationMessage message)
    {
        if (!CommandChannel.Writer.TryWrite(message))
            _logger.LogWarning("Dropped launcher command {Kind}: the command queue is already shut down", message.Kind);
    }

    public void Shutdown() => CommandChannel.Writer.Complete();

    public async void RunCommandTask()
    {
        try
        {
            var reader = CommandChannel.Reader;
            while (await reader.WaitToReadAsync())
            {
                var message = await reader.ReadAsync();
                try
                {
                    await Dispatch(message);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Exception while processing activation message {Kind}", message.Kind);
                }
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Activation command loop stopped");
        }
    }

    private async Task Dispatch(LauncherActivationMessage message)
    {
        _logger.LogDebug("Activation message: {Message}", message.ToLogString());

        switch (message)
        {
            case { Kind: LauncherActivationKind.Ping }:
                ActivateWindow();
                break;

            case { Kind: LauncherActivationKind.RedialWait }:
                await WaitForRedialingClientAsync();
                break;

            case { Kind: LauncherActivationKind.Connect, Payload: { } address }:
                await Connect(address, message.Reason, message.Internal);
                break;

            case { Kind: LauncherActivationKind.DiscordAuth, Payload: { } uriString }:
                if (Uri.TryCreate(uriString, UriKind.Absolute, out var discordUri))
                {
                    _logger.LogInformation("Dispatching Discord auth deep link: {uri}", LauncherActivationMessage.RedactPayload(message.Kind, uriString));
                    _discordAuth.HandleDeepLink(discordUri);
                }
                else
                {
                    _logger.LogError("Bad auth deep link payload: {Payload}", LauncherActivationMessage.RedactPayload(message.Kind, uriString));
                }

                break;

            case { Kind: LauncherActivationKind.SteamAuth, Payload: { } uriString }:
                if (Uri.TryCreate(uriString, UriKind.Absolute, out var steamUri))
                {
                    _logger.LogInformation("Dispatching Steam auth deep link: {uri}", LauncherActivationMessage.RedactPayload(message.Kind, uriString));
                    _steamAuth.HandleDeepLink(steamUri);
                }
                else
                {
                    _logger.LogError("Bad auth deep link payload: {Payload}", LauncherActivationMessage.RedactPayload(message.Kind, uriString));
                }

                break;

            default:
                _logger.LogError("Unhandled or malformed activation message: {Message}", message.ToLogString());
                break;
        }
    }
}
