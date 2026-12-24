using System;
using System.Diagnostics;
using System.Text;
using Robust.LoaderApi;

namespace Robust.Loader;

internal sealed class RedialApi(string launcher) : IRedialApi
{
    private readonly string _launcher = launcher;

    public void Redial(Uri uri, string text = "")
    {
        var reasonCommand = "R" + Convert.ToHexString(Encoding.UTF8.GetBytes(text));
        var connectCommand = "C" + Convert.ToHexString(Encoding.UTF8.GetBytes(uri.ToString()));

        var startInfo = new ProcessStartInfo
        {
            FileName = _launcher,
            UseShellExecute = false,
            ArgumentList =
            {
                "--commands",
                ":RedialWait",
                reasonCommand,
                connectCommand
            }
        };

        RedialEnvironment.Clear(startInfo.Environment);

        _ = Process.Start(startInfo);
    }
}
