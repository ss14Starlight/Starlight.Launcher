using Microsoft.AspNetCore.Components;
using UiThread = Avalonia.Threading.Dispatcher;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>Runs component code on the Avalonia UI thread.</summary>
internal sealed class AvaloniaDispatcher : Dispatcher
{
    public override bool CheckAccess() => UiThread.UIThread.CheckAccess();

    public override async Task InvokeAsync(Action workItem)
    {
        if (CheckAccess())
            workItem();
        else
            await UiThread.UIThread.InvokeAsync(workItem);
    }

    public override Task InvokeAsync(Func<Task> workItem)
        => CheckAccess() ? workItem() : UiThread.UIThread.InvokeAsync(workItem);

    public override async Task<TResult> InvokeAsync<TResult>(Func<TResult> workItem)
        => CheckAccess() ? workItem() : await UiThread.UIThread.InvokeAsync(workItem);

    public override Task<TResult> InvokeAsync<TResult>(Func<Task<TResult>> workItem)
        => CheckAccess() ? workItem() : UiThread.UIThread.InvokeAsync(workItem);
}
