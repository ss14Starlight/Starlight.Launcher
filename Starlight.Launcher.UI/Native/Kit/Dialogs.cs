using System.Collections;
using System.Linq.Expressions;
using Microsoft.AspNetCore.Components;

namespace Starlight.Launcher.UI.Native.Kit;

public sealed record DialogOptions
{
    /// <summary>Whether a click outside closes the dialog.</summary>
    public bool BackdropClick { get; init; } = true;
    public bool CloseOnEscapeKey { get; init; } = true;
    public bool CloseButton { get; init; }
    public bool FullWidth { get; init; }
    public MaxWidth MaxWidth { get; init; } = MaxWidth.Small;
}

public sealed class DialogResult
{
    public object? Data { get; }

    public bool Canceled { get; }

    private DialogResult(object? data, bool canceled) => (Data, Canceled) = (data, canceled);

    public static DialogResult Ok<T>(T data) => new(data, false);

    public static DialogResult Cancel() => new(null, true);
}

/// <summary>Parameters of a dialog, "{ x => x.Name, value }" or "{ nameof(...), value }".</summary>
public class DialogParameters : IEnumerable<KeyValuePair<string, object?>>
{
    protected Dictionary<string, object?> Values { get; } = [];

    public void Add(string name, object? value) => Values[name] = value;

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => Values.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public sealed class DialogParameters<TDialog> : DialogParameters
{
    public void Add<TValue>(Expression<Func<TDialog, TValue>> parameter, TValue value)
        => Values[((MemberExpression)parameter.Body).Member.Name] = value;
}

/// <summary>An open dialog, as seen by the code that has opened it.</summary>
public interface IDialogReference
{
    Task<DialogResult> Result { get; }

    void Close();
}

/// <summary>An open dialog, as seen by the dialog itself through a cascading parameter.</summary>
public interface IDialogInstance
{
    DialogOptions Options { get; }

    string? Title { get; }

    void Close();

    void Close(DialogResult result);

    void Cancel();
}

public interface IDialogService
{
    Task<IDialogReference> ShowAsync<TDialog>(string? title = null, DialogOptions? options = null) where TDialog : IComponent;

    Task<IDialogReference> ShowAsync<TDialog>(string? title, DialogParameters parameters, DialogOptions? options = null) where TDialog : IComponent;

    /// <summary>Returns true for "yes", false for "no" and null when the box has been closed.</summary>
    Task<bool?> ShowMessageBoxAsync(string? title, string message, string yesText = "OK", string? noText = null, string? cancelText = null);

    Task<bool?> ShowMessageBoxAsync(string? title, MarkupString message, string yesText = "OK", string? noText = null, string? cancelText = null);
}

internal sealed class DialogService : IDialogService
{
    internal sealed class Dialog(DialogService owner, Type component, string? title, Dictionary<string, object?> parameters, DialogOptions options)
        : IDialogReference, IDialogInstance
    {
        private readonly TaskCompletionSource<DialogResult> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Type Component { get; } = component;

        public Dictionary<string, object?> Parameters { get; } = parameters;

        public string? Title { get; } = title;

        public DialogOptions Options { get; } = options;

        public Task<DialogResult> Result => _result.Task;

        public void Close() => Close(DialogResult.Ok<object?>(null));

        public void Cancel() => Close(DialogResult.Cancel());

        public void Close(DialogResult result)
        {
            owner.Remove(this);
            _ = _result.TrySetResult(result);
        }
    }

    private readonly Lock _lock = new();
    private Dialog[] _open = [];

    public event Action? Changed;

    /// <summary>From the first opened to the topmost.</summary>
    public IReadOnlyList<Dialog> Open => _open;

    public Task<IDialogReference> ShowAsync<TDialog>(string? title = null, DialogOptions? options = null) where TDialog : IComponent
        => ShowAsync<TDialog>(title, [], options);

    public Task<IDialogReference> ShowAsync<TDialog>(string? title, DialogParameters parameters, DialogOptions? options = null) where TDialog : IComponent
    {
        var dialog = new Dialog(this, typeof(TDialog), title, parameters.ToDictionary(), options ?? new DialogOptions());
        lock (_lock)
            _open = [.. _open, dialog];

        Changed?.Invoke();
        return Task.FromResult<IDialogReference>(dialog);
    }

    public Task<bool?> ShowMessageBoxAsync(string? title, string message, string yesText = "OK", string? noText = null, string? cancelText = null)
        => ShowMessageBoxAsync(title, (MarkupString)System.Net.WebUtility.HtmlEncode(message), yesText, noText, cancelText);

    public async Task<bool?> ShowMessageBoxAsync(string? title, MarkupString message, string yesText = "OK", string? noText = null, string? cancelText = null)
    {
        var dialog = await ShowAsync<SlMessageBox>(title, new DialogParameters<SlMessageBox>
        {
            { x => x.Message, message },
            { x => x.YesText, yesText },
            { x => x.NoText, noText },
            { x => x.CancelText, cancelText },
        });
        var result = await dialog.Result;
        return result.Canceled ? null : result.Data as bool?;
    }

    private void Remove(Dialog dialog)
    {
        lock (_lock)
            _open = [.. _open.Where(d => d != dialog)];

        Changed?.Invoke();
    }
}
