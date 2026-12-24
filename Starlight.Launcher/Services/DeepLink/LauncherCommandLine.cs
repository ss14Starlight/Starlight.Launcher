using System.Text;
using Robust.Launcher.Api.Utility;

namespace Starlight.Launcher.Services.DeepLink;

public static class LauncherCommandLine
{
    private const string CommandsArgument = "--commands";
    private const string RedialWaitCommand = ":RedialWait";

    public static LauncherActivationMessage[]? Parse(IReadOnlyList<string> args)
    {
        if (args.Count == 0 || args[0] != CommandsArgument)
            return null;

        var wait = false;
        string? reason = null;
        Uri? address = null;

        foreach (var arg in args.Skip(1))
        {
            if (arg == RedialWaitCommand)
                wait = true;
            else if (arg.StartsWith('R'))
                reason = DecodeHex(arg[1..]);
            else if (arg.StartsWith('C') && DecodeHex(arg[1..]) is { } text && UriHelper.TryParseSs14Uri(text, out var uri))
                address = uri;
        }

        if (address is null)
            return null;

        var connect = LauncherActivationMessage.Connect(address, reason);
        return wait ? [LauncherActivationMessage.RedialWait(), connect] : [connect];
    }

    private static string? DecodeHex(string hex)
    {
        try
        {
            return Encoding.UTF8.GetString(Convert.FromHexString(hex));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
