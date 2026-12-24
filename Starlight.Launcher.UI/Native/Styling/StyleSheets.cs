using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Starlight.Launcher.UI.Native.Styling;

internal static class StyleSheets
{
    // Pages restyle the kit, the short utility classes have the last word.
    private static readonly string[][] _layers =
    [
        ["Base", "Kit", "Inputs"],
        ["Dialogs", "Layout", "Servers", "Auth", "Pages"],
        ["Utilities"],
    ];

    public static void AddTo(StyleEngine engine)
    {
        for (var layer = 0; layer < _layers.Length; layer++)
        {
            foreach (var name in _layers[layer])
                engine.Add((Styles)AvaloniaXamlLoader.Load(new Uri($"avares://Starlight.Launcher.UI/Native/Styles/{name}.axaml")), layer);
        }
    }
}
