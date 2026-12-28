using System.ComponentModel;
using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using Serilog;
using Starlight.Launcher.Helpers;
using Starlight.Launcher.Services.Auth;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Auth;
using Starlight.Launcher.UI.Models.Friends;
using Starlight.Launcher.UI.Models.Journal;

namespace Starlight.Launcher.Services.Journal;

public sealed class JournalSyncService
{
    internal delegate Task<(FriendsStatus Status, HttpResponseMessage? Response)> SendRequest(
        LoggedInAccount account,
        HttpMethod method,
        string path,
        object? body,
        CancellationToken cancel);

    internal const int BatchSize = 100;

    private const string JournalPath = "api/journal";
    private const string SessionsPath = "api/journal/sessions";

    private static readonly TimeSpan _startDelay = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan _retryInterval = TimeSpan.FromMinutes(30);

    private static readonly JsonSerializerOptions _exportOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly JournalService _journal;
    private readonly SendRequest _send;
    private readonly Func<LoggedInAccount?> _getAccount;
    private readonly Func<int> _countAccounts;
    private readonly LoginManager? _logins;
    private readonly JsonFileStore<SyncDocument> _store;

    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0);
    private readonly Lock _runLock = new();
    private CancellationTokenSource? _run;
    private volatile bool _syncing;
    private volatile bool _failed;

    public event Action? Changed;

    public JournalSyncService(JournalService journal, StarlightBackend backend, LoginManager logins, SettingsService settings)
        : this(journal, JournalService.GetDirectory(settings), backend.SendAsync, () => logins.ActiveAccount, () => logins.Logins.Count)
        => _logins = logins;

    internal JournalSyncService(
        JournalService journal,
        string dir,
        SendRequest send,
        Func<LoggedInAccount?> getAccount,
        Func<int> countAccounts)
    {
        _journal = journal;
        _send = send;
        _getAccount = getAccount;
        _countAccounts = countAccounts;
        _store = new JsonFileStore<SyncDocument>(Path.Combine(dir, "journal-sync.json"));
    }

    public void Start()
    {
        _journal.ActiveSessionChanged += OnActiveSessionChanged;
        if (_logins is not null)
        {
            _logins.PropertyChanged += OnLoginsPropertyChanged;
            _logins.LoginReplaced += ReplaceAccount;
        }

        _ = Task.Run(() => RunAsync(_cts.Token));
    }

    public void Stop() => _cts.Cancel();

    public Task FlushAsync() => _store.FlushAsync();

    public JournalSyncState GetState()
    {
        if (_getAccount() is not { } account)
            return new JournalSyncState();

        var sync = GetSync(account.UserId);
        return new JournalSyncState
        {
            Linked = StarlightBackend.HasToken(account.LoginInfo),
            Enabled = sync?.JournalId is not null,
            Revoked = sync is { JournalId: null },
            Syncing = _syncing,
            Failed = _failed,
            LastSyncUtc = sync?.LastSyncUtc,
        };
    }

    public async Task<JournalSyncResult> EnableAsync()
    {
        if (_getAccount() is not { } account)
            return JournalSyncResult.NotLinked;

        await _gate.WaitAsync(_cts.Token);
        try
        {
            var (status, response) = await _send(account, HttpMethod.Put, JournalPath, null, _cts.Token);
            using (response)
            {
                if (Check(status, response) is { } error)
                    return error;

                if (await response!.Content.ReadFromJsonAsync<EnabledResponse>(_cts.Token) is not { } enabled || enabled.JournalId == Guid.Empty)
                    return JournalSyncResult.Unavailable;

                _journal.PrepareSync(account.UserId, claimUnknown: _countAccounts() == 1);
                _store.Update(doc => doc.Accounts[account.UserId] = new AccountSync { JournalId = enabled.JournalId });
            }
        }
        catch (Exception e) when (e is JsonException or HttpRequestException)
        {
            Log.Warning(e, "Can't enable journal sync");
            return JournalSyncResult.Unavailable;
        }
        finally
        {
            _ = _gate.Release();
        }

        Changed?.Invoke();
        return await SyncAsync(account);
    }

    public void Disable()
    {
        if (_getAccount() is not { } account)
            return;

        _store.Update(doc => doc.Accounts.Remove(account.UserId));
        CancelRun();
        Changed?.Invoke();
    }

    public async Task<JournalSyncResult> DeleteAsync()
    {
        if (_getAccount() is not { } account)
            return JournalSyncResult.NotLinked;

        CancelRun();
        await _gate.WaitAsync(_cts.Token);
        try
        {
            var (status, response) = await _send(account, HttpMethod.Delete, JournalPath, null, _cts.Token);
            using (response)
            {
                if (Check(status, response) is { } error)
                    return error;
            }

            _store.Update(doc => doc.Accounts.Remove(account.UserId));
        }
        finally
        {
            _ = _gate.Release();
        }

        Changed?.Invoke();
        return JournalSyncResult.Success;
    }

    public async Task<JournalSyncResult> ExportAsync(string path)
    {
        if (_getAccount() is not { } account)
            return JournalSyncResult.NotLinked;

        var (result, journal) = await DownloadAsync(account, _cts.Token);
        if (journal is null)
            return result;

        try
        {
            await AtomicFile.WriteAsync(path, JsonSerializer.Serialize(journal, _exportOptions));
            return JournalSyncResult.Success;
        }
        catch (Exception e)
        {
            Log.Error(e, "Failed to export synced journal to {Path}", path);
            return JournalSyncResult.FileError;
        }
    }

    public Task<JournalSyncResult> SyncAsync()
        => _getAccount() is { } account ? SyncAsync(account) : Task.FromResult(JournalSyncResult.NotLinked);

    private async Task<JournalSyncResult> SyncAsync(LoggedInAccount account)
    {
        await _gate.WaitAsync(_cts.Token);
        CancellationTokenSource? run = null;
        try
        {
            lock (_runLock)
                _run = run = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);

            if (GetSync(account.UserId)?.JournalId is not { } journalId)
                return JournalSyncResult.Success;

            _syncing = true;
            Changed?.Invoke();

            var result = await SyncAsync(account, journalId, run.Token);
            _failed = result is not (JournalSyncResult.Success or JournalSyncResult.Revoked);
            return result;
        }
        catch (OperationCanceledException) when (!_cts.IsCancellationRequested)
        {
            return JournalSyncResult.Success;
        }
        catch (Exception e) when (e is JsonException or HttpRequestException)
        {
            Log.Warning(e, "Journal sync failed");
            _failed = true;
            return JournalSyncResult.Unavailable;
        }
        finally
        {
            lock (_runLock)
            {
                _run = null;
                run?.Dispose();
            }

            _syncing = false;
            _ = _gate.Release();
            Changed?.Invoke();
        }
    }

    private async Task<JournalSyncResult> SyncAsync(LoggedInAccount account, Guid journalId, CancellationToken cancel)
    {
        foreach (var batch in _journal.GetUnsynced(account.UserId).Chunk(BatchSize))
        {
            var body = new UploadBody(journalId, [.. batch.Select(ToRemote)]);
            var (status, response) = await _send(account, HttpMethod.Post, SessionsPath, body, cancel);
            using (response)
            {
                if (response?.StatusCode == HttpStatusCode.Conflict)
                    return Revoke(account.UserId, journalId);

                if (Check(status, response) is { } error)
                    return error;
            }

            _journal.MarkSynced(batch.Select(s => s.Id));
        }

        var (result, journal) = await DownloadAsync(account, cancel);
        if (journal is null)
            return result;

        if (journal.JournalId != journalId)
            return Revoke(account.UserId, journalId);

        cancel.ThrowIfCancellationRequested();
        _journal.AddSynced(account.UserId, journal.Sessions.Select(FromRemote));
        _store.Update(doc =>
        {
            if (doc.Accounts.TryGetValue(account.UserId, out var sync) && sync.JournalId == journalId)
                sync.LastSyncUtc = DateTime.UtcNow;
        });
        return JournalSyncResult.Success;
    }

    private async Task<(JournalSyncResult, RemoteJournal?)> DownloadAsync(LoggedInAccount account, CancellationToken cancel)
    {
        try
        {
            var (status, response) = await _send(account, HttpMethod.Get, JournalPath, null, cancel);
            using (response)
            {
                if (Check(status, response) is { } error)
                    return (error, null);

                return await response!.Content.ReadFromJsonAsync<RemoteJournal>(cancel) is { } journal
                    ? (JournalSyncResult.Success, journal)
                    : (JournalSyncResult.Unavailable, null);
            }
        }
        catch (Exception e) when (e is JsonException or HttpRequestException)
        {
            Log.Warning(e, "Can't download synced journal");
            return (JournalSyncResult.Unavailable, null);
        }
    }

    private JournalSyncResult Revoke(Guid accountId, Guid journalId)
    {
        Log.Information("Synced journal no longer exists, turning sync off");
        _store.Update(doc =>
        {
            if (doc.Accounts.TryGetValue(accountId, out var sync) && sync.JournalId == journalId)
                doc.Accounts[accountId] = new AccountSync();
        });
        return JournalSyncResult.Revoked;
    }

    private static JournalSyncResult? Check(FriendsStatus status, HttpResponseMessage? response) => status switch
    {
        FriendsStatus.NotLinked => JournalSyncResult.NotLinked,
        FriendsStatus.Unauthorized => JournalSyncResult.Unauthorized,
        FriendsStatus.Loaded when response is { IsSuccessStatusCode: true } => null,
        _ => JournalSyncResult.Unavailable,
    };

    private AccountSync? GetSync(Guid accountId)
        => _store.Read(doc => doc.Accounts.TryGetValue(accountId, out var sync) ? sync with { } : null);

    private void CancelRun()
    {
        lock (_runLock)
            _run?.Cancel();
    }

    internal void ReplaceAccount(Guid oldId, Guid newId)
    {
        _journal.ReplaceAccount(oldId, newId);
        _store.Update(doc =>
        {
            if (doc.Accounts.Remove(oldId, out var sync))
                _ = doc.Accounts.TryAdd(newId, sync);
        });
        Wake();
    }

    private void OnActiveSessionChanged(PlaySession? session)
    {
        if (session is null)
            Wake();
    }

    private void OnLoginsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LoginManager.ActiveAccount))
            return;

        _failed = false;
        Changed?.Invoke();
        Wake();
    }

    private void Wake()
    {
        if (_wake.CurrentCount == 0)
            _ = _wake.Release();
    }

    private async Task RunAsync(CancellationToken cancel)
    {
        try
        {
            await Task.Delay(_startDelay, cancel);
            _ = await _wake.WaitAsync(0, cancel);

            while (true)
            {
                try
                {
                    _ = await SyncAsync();
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    Log.Warning(e, "Journal sync failed");
                }

                while (!await _wake.WaitAsync(_retryInterval, cancel) && !_failed)
                {
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private static RemoteSession ToRemote(PlaySession s)
        => new(s.Id, s.Address, s.ServerName, s.StartUtc, s.EndUtc!.Value, [.. s.Rounds]);

    private static PlaySession FromRemote(RemoteSession s) => new()
    {
        Id = s.Id,
        Address = s.Address,
        ServerName = s.ServerName,
        StartUtc = s.StartUtc,
        EndUtc = s.EndUtc,
        Rounds = [.. s.Rounds],
    };

    internal sealed record RemoteSession(
        Guid Id,
        string Address,
        string? ServerName,
        DateTime StartUtc,
        DateTime EndUtc,
        PlayedRound[] Rounds);

    internal sealed record RemoteJournal(Guid? JournalId, RemoteSession[] Sessions);

    internal sealed record UploadBody(Guid JournalId, RemoteSession[] Sessions);

    private sealed record EnabledResponse(Guid JournalId);

    private sealed class SyncDocument
    {
        public Dictionary<Guid, AccountSync> Accounts { get; set; } = [];
    }

    private sealed record AccountSync
    {
        public Guid? JournalId { get; set; }

        public DateTime? LastSyncUtc { get; set; }
    }
}
