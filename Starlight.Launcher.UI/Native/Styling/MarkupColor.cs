using Avalonia.Media;

namespace Starlight.Launcher.UI.Native.Styling;

/// <summary>Colours of the "[color=...]" tags servers put into their texts, anything can be written there.</summary>
internal static class MarkupColor
{
    /// <summary>Returns the colour as "#aarrggbb", or null when the text is not a colour.</summary>
    public static string? Normalize(string text)
    {
        text = text.Trim();

        // The game writes the opacity last, Avalonia reads it first.
        if (text.StartsWith('#') && text.Length is 5 or 9)
        {
            var digits = (text.Length - 1) / 4;
            text = $"#{text[^digits..]}{text[1..^digits]}";
        }

        return Color.TryParse(text, out var color) ? $"#{color.ToUInt32():x8}" : null;
    }
}
