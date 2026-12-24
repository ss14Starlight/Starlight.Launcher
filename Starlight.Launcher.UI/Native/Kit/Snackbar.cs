namespace Starlight.Launcher.UI.Native.Kit;

public sealed class SnackbarOptions
{
    /// <summary>Text of the button.</summary>
    public string? Action { get; set; }

    public Color ActionColor { get; set; } = Color.Default;

    /// <summary>Called on a click on the message or its button, the message closes after that.</summary>
    public Func<SnackbarMessage, Task>? OnClick { get; set; }

    /// <summary>Keeps the message until the user closes it.</summary>
    public bool RequireInteraction { get; set; }
}

public sealed record SnackbarMessage(string Text, Severity Severity, SnackbarOptions Options);

public interface ISnackbar
{
    SnackbarMessage? Add(string message, Severity severity = Severity.Normal, Action<SnackbarOptions>? configure = null);

    void Remove(SnackbarMessage message);
}

internal sealed class Snackbar : ISnackbar
{
    private const int MaxShown = 5;

    private static readonly TimeSpan _visibleTime = TimeSpan.FromSeconds(5);

    private readonly Lock _lock = new();
    private SnackbarMessage[] _messages = [];

    public event Action? Changed;

    public IReadOnlyList<SnackbarMessage> Shown => [.. _messages.Take(MaxShown)];

    public SnackbarMessage? Add(string message, Severity severity = Severity.Normal, Action<SnackbarOptions>? configure = null)
    {
        var options = new SnackbarOptions();
        configure?.Invoke(options);
        var added = new SnackbarMessage(message, severity, options);

        lock (_lock)
        {
            // The same message twice says nothing new.
            if (_messages.Any(m => m.Text == message && m.Severity == severity))
                return null;

            _messages = [.. _messages, added];
        }

        Changed?.Invoke();
        if (!options.RequireInteraction)
            _ = Task.Delay(_visibleTime).ContinueWith(_ => Remove(added), TaskScheduler.Default);

        return added;
    }

    public void Remove(SnackbarMessage message)
    {
        lock (_lock)
            _messages = [.. _messages.Where(m => !ReferenceEquals(m, message))];

        Changed?.Invoke();
    }
}
