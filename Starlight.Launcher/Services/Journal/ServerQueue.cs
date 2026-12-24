using Starlight.Launcher.UI.Models.Journal;

namespace Starlight.Launcher.Services.Journal;

public enum ServerQueueAction
{
    Wait,
    Call,
    Connect,
}

public sealed class ServerQueue
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, ServerQueueEntry> _entries = [with(StringComparer.OrdinalIgnoreCase)];

    public event Action? Changed;

    public List<ServerQueueEntry> GetAll()
    {
        lock (_lock)
            return [.. _entries.Values];
    }

    public ServerQueueEntry? Get(string address)
    {
        lock (_lock)
            return _entries.GetValueOrDefault(address);
    }

    public void Enter(ServerQueueEntry entry)
    {
        lock (_lock)
            _entries[entry.Address] = entry;

        Changed?.Invoke();
    }

    public bool Leave(string address)
    {
        lock (_lock)
        {
            if (!_entries.Remove(address))
                return false;
        }

        Changed?.Invoke();
        return true;
    }

    public bool TryTake(ServerQueueEntry entry)
    {
        lock (_lock)
        {
            if (!ReferenceEquals(_entries.GetValueOrDefault(entry.Address), entry))
                return false;

            _ = _entries.Remove(entry.Address);
        }

        Changed?.Invoke();
        return true;
    }

    public void Clear()
    {
        lock (_lock)
        {
            if (_entries.Count == 0)
                return;

            _entries.Clear();
        }

        Changed?.Invoke();
    }

    public static ServerQueueAction Decide(ServerQueueMode mode, bool online, bool full, bool gameRunning)
    {
        if (!online || full)
            return ServerQueueAction.Wait;

        return mode == ServerQueueMode.Join && !gameRunning
            ? ServerQueueAction.Connect
            : ServerQueueAction.Call;
    }
}
