using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Native.Styling;

namespace Starlight.Launcher.UI.Components.Atoms.ServerList;

public static partial class ServerMarkup
{
    [GeneratedRegex(@"\[color=([a-zA-Z0-9#(),.%\s]{1,32})\](.*?)\[/color\]", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline, "en-US")]
    private static partial Regex _colorTagRegex { get; }

    public static MarkupString Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new MarkupString("");

        var html = WebUtility.HtmlEncode(text);

        html = _colorTagRegex.Replace(html, static m => MarkupColor.Normalize(m.Groups[1].Value) is { } color
            ? $"<span style=\"color:{color}\">{m.Groups[2].Value}</span>"
            : m.Groups[2].Value);

        html = html.Replace("\n", "<br>");

        return new MarkupString(html);
    }

    public static string Strip(string text) => _colorTagRegex.Replace(text, "$2");
}
