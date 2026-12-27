using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.Logging;
using Starlight.Launcher.Models.Helpers;
using Starlight.Launcher.UI.Models.Helpers;
using Starlight.Launcher.UI.Services;

namespace Starlight.Launcher.Services.UI;

/// <summary>
/// Provides file and folder picker dialogs using Avalonia's storage API.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="AvaloniaFileDialogService"/> class.
/// </remarks>
public sealed class AvaloniaFileDialogService(ILogger<AvaloniaFileDialogService> logger) : IFileDialogService
{
    private static readonly TimeSpan _dialogAppearTimeout = TimeSpan.FromSeconds(5);

    private readonly ILogger<AvaloniaFileDialogService> _logger = logger;

    private bool _systemDialogBroken;

    /// <summary>
    /// Displays a file picker dialog and returns the selected file.
    /// </summary>
    public async Task<IFileResult?> PickFileAsync(
        string filter = "Content bundles / replays\0*.zip;*.rt\0All Files\0*.*\0\0",
        CancellationToken cancel = default)
    {
        var topLevel = GetTopLevel();
        if (topLevel is null)
        {
            _logger.LogWarning("PickFileAsync: no TopLevel/MainWindow available");
            return null;
        }

        cancel.ThrowIfCancellationRequested();

        _logger.LogInformation(
            "CanOpen={CanOpen}, CanPickFolder={CanPickFolder}",
            topLevel.StorageProvider.CanOpen,
            topLevel.StorageProvider.CanPickFolder);

        try
        {
            // No timeout here: the dialog stays open for as long as the user needs to choose.
            var options = new FilePickerOpenOptions
            {
                Title = "Select file",
                AllowMultiple = false,
                FileTypeFilter = ParseWin32Filter(filter),
            };
            var results = await PickAsync(topLevel, provider => provider.OpenFilePickerAsync(options)).WaitAsync(cancel);
            _logger.LogInformation("PickFileAsync: picker returned {Count} result(s)", results.Count);

            var path = results.Count > 0 ? results[0].TryGetLocalPath() : null;
            return path is null ? null : new FileResult(path);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "PickFileAsync failed");
            return null;
        }
    }

    /// <summary>
    /// Displays a save dialog and returns the chosen file, which may not exist yet.
    /// </summary>
    public async Task<IFileResult?> PickSaveFileAsync(string suggestedName, string filter, CancellationToken cancel = default)
    {
        var topLevel = GetTopLevel();
        if (topLevel is null)
        {
            _logger.LogWarning("PickSaveFileAsync: no TopLevel/MainWindow available");
            return null;
        }

        cancel.ThrowIfCancellationRequested();

        try
        {
            var options = new FilePickerSaveOptions
            {
                SuggestedFileName = suggestedName,
                DefaultExtension = Path.GetExtension(suggestedName).TrimStart('.'),
                FileTypeChoices = ParseWin32Filter(filter),
                ShowOverwritePrompt = true,
            };
            var results = await PickAsync<IStorageFile>(
                topLevel,
                async provider => await provider.SaveFilePickerAsync(options) is { } file ? [file] : [])
                .WaitAsync(cancel);

            var path = results.Count > 0 ? results[0].TryGetLocalPath() : null;
            return path is null ? null : new FileResult(path);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "PickSaveFileAsync failed");
            return null;
        }
    }

    /// <summary>
    /// Displays a folder picker dialog and returns the selected folder.
    /// </summary>
    public async Task<IFileResult?> PickFolderAsync(CancellationToken cancel = default)
    {
        var topLevel = GetTopLevel();
        if (topLevel is null)
        {
            _logger.LogWarning("PickFolderAsync: no TopLevel/MainWindow available");
            return null;
        }

        _logger.LogInformation(
            "CanOpen={CanOpen}, CanPickFolder={CanPickFolder}",
            topLevel.StorageProvider.CanOpen,
            topLevel.StorageProvider.CanPickFolder);

        cancel.ThrowIfCancellationRequested();

        try
        {
            // No timeout here: the dialog stays open for as long as the user needs to choose.
            var options = new FolderPickerOpenOptions
            {
                Title = "Select a folder",
                AllowMultiple = false,
            };
            var results = await PickAsync(topLevel, provider => provider.OpenFolderPickerAsync(options)).WaitAsync(cancel);
            _logger.LogInformation("PickFolderAsync: picker returned {Count} result(s)", results.Count);

            var path = results.Count > 0 ? results[0].TryGetLocalPath() : null;
            return path is null ? null : new FileResult(path);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "PickFolderAsync failed");
            return null;
        }
    }

    /// <summary>
    /// On Linux the system dialog belongs to xdg-desktop-portal. A broken portal accepts the request and never
    /// shows anything, and Avalonia waits for it forever, so the built-in Avalonia dialog is used instead.
    /// </summary>
    private async Task<IReadOnlyList<T>> PickAsync<T>(Window window, Func<IStorageProvider, Task<IReadOnlyList<T>>> open)
    {
        if (!OperatingSystem.IsLinux())
            return await open(window.StorageProvider);

        if (!_systemDialogBroken)
        {
            try
            {
                var picker = open(window.StorageProvider);
                if (await HasAppearedAsync(window, picker))
                    return await picker;

                _logger.LogWarning("System file dialog did not appear within {Timeout}, using the built-in one", _dialogAppearTimeout);
                _ = picker.ContinueWith(
                    t => _logger.LogWarning(t.Exception, "Abandoned system file dialog failed"),
                    TaskContinuationOptions.OnlyOnFaulted);
            }
            catch (Exception e)
            {
                _logger.LogWarning(e, "System file dialog failed, using the built-in one");
            }

            _systemDialogBroken = true;
        }

        return await open((IStorageProvider)CreateManagedStorageProvider(window, null));
    }

    /// <summary>
    /// There is no way to ask the portal whether it shows a dialog, but a dialog takes focus from the window.
    /// </summary>
    private static async Task<bool> HasAppearedAsync(Window window, Task picker)
    {
        var lostFocus = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnDeactivated(object? sender, EventArgs e) => lostFocus.TrySetResult();

        window.Deactivated += OnDeactivated;
        try
        {
            if (!window.IsActive)
                return true;

            var timeout = Task.Delay(_dialogAppearTimeout);
            return await Task.WhenAny(picker, lostFocus.Task, timeout) != timeout;
        }
        finally
        {
            window.Deactivated -= OnDeactivated;
        }
    }

    // Avalonia only lets the whole application switch to this dialog, its provider is internal.
    [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
    [return: UnsafeAccessorType("Avalonia.Dialogs.ManagedStorageProvider, Avalonia.Dialogs")]
    private static extern object CreateManagedStorageProvider(
        TopLevel? parent,
        [UnsafeAccessorType("Avalonia.Dialogs.ManagedFileDialogOptions, Avalonia.Dialogs")] object? options);

    /// <summary>
    /// Gets the application's main window.
    /// </summary>
    private static Window? GetTopLevel()
        => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    /// <summary>
    /// Converts a Win32-style file filter string into Avalonia file picker filters.
    /// </summary>
    private static FilePickerFileType[] ParseWin32Filter(string filter)
    {
        var parts = filter.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        var types = new List<FilePickerFileType>();

        for (var i = 0; i + 1 < parts.Length; i += 2)
        {
            var patterns = parts[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries);
            types.Add(new FilePickerFileType(parts[i]) { Patterns = patterns });
        }

        return [.. types];
    }
}
