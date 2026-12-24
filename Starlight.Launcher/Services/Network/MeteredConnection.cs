using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Serilog;

namespace Starlight.Launcher.Services.Network;

/// <summary>
/// Tells if the operating system considers the current internet connection metered.
/// Not supported on macOS, where every connection counts as unmetered.
/// </summary>
public sealed partial class MeteredConnection
{
    private static readonly TimeSpan _queryTimeout = TimeSpan.FromSeconds(5);

    private bool _failureLogged;

    public async Task<bool> IsMeteredAsync(CancellationToken cancel)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                return IsMeteredCost(await Task.Run(GetWindowsCost, cancel));

            if (OperatingSystem.IsLinux())
                return ParseNetworkManagerMetered(await QueryNetworkManagerAsync(cancel));
        }
        catch (Exception e) when (!cancel.IsCancellationRequested)
        {
            if (!_failureLogged)
                Log.Warning(e, "Can't tell if the connection is metered, assuming it is not");

            _failureLogged = true;
        }

        return false;
    }

    #region Windows

    // NLM_CONNECTION_COST
    private const uint CostFixed = 0x2;
    private const uint CostVariable = 0x4;
    private const uint CostOverDataLimit = 0x10000;
    private const uint CostRoaming = 0x40000;

    private const uint ClsCtxAll = 0x17;

    // INetworkCostManager: IUnknown (0-2), then GetCost.
    private const int ReleaseSlot = 2;
    private const int GetCostSlot = 3;

    private static readonly Guid _networkListManagerClsid = new("DCB00C01-570F-4A9B-8D69-199FDBA5723B");
    private static readonly Guid _networkCostManagerIid = new("DCB00008-570F-4A9B-8D69-199FDBA5723B");

    internal static bool IsMeteredCost(uint cost)
        => (cost & (CostFixed | CostVariable | CostOverDataLimit | CostRoaming)) != 0;

    [SupportedOSPlatform("windows")]
    internal static unsafe uint GetWindowsCost()
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(_networkListManagerClsid, 0, ClsCtxAll, _networkCostManagerIid, out var manager));

        var vtable = *(nint**)manager;
        try
        {
            uint cost;
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, uint*, nint, int>)vtable[GetCostSlot])(manager, &cost, 0));
            return cost;
        }
        finally
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, uint>)vtable[ReleaseSlot])(manager);
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);

    #endregion Windows

    #region Linux

    // NMMetered
    private const int NetworkManagerMeteredYes = 1;
    private const int NetworkManagerMeteredGuessYes = 3;

    /// <summary>
    /// Parses busctl output such as <c>u 4</c>.
    /// </summary>
    internal static bool ParseNetworkManagerMetered(string output)
    {
        var parts = output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts is not ["u", var text] || !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            throw new FormatException($"Unexpected NetworkManager answer: \"{output}\"");

        return value is NetworkManagerMeteredYes or NetworkManagerMeteredGuessYes;
    }

    private static Task<string> QueryNetworkManagerAsync(CancellationToken cancel)
        => RunAsync("busctl",
            [
                "--system",
                "get-property",
                "org.freedesktop.NetworkManager",
                "/org/freedesktop/NetworkManager",
                "org.freedesktop.NetworkManager",
                "Metered",
            ],
            cancel);

    private static async Task<string> RunAsync(string command, string[] arguments, CancellationToken cancel)
    {
        var info = new ProcessStartInfo(command, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(_queryTimeout);

        using var process = Process.Start(info) ?? throw new InvalidOperationException($"Can't start {command}");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);

            return process.ExitCode == 0
                ? await output
                : throw new InvalidOperationException($"{command} exited with code {process.ExitCode}: {(await error).Trim()}");
        }
        catch (OperationCanceledException)
        {
            process.Kill();
            throw;
        }
    }

    #endregion Linux
}
