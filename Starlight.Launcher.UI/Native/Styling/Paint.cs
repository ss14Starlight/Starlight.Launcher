using Avalonia.Markup.Xaml;

namespace Starlight.Launcher.UI.Native.Styling;

/// <summary>A setter value that depends on the theme, resolved when the style is applied.</summary>
internal interface IThemeValue
{
    object? Resolve(LauncherTheme theme);
}

/// <summary>A brush written as in <see cref="LauncherTheme.Brush"/>. "current" is the colour of the text.</summary>
public sealed class Paint(string expression) : MarkupExtension, IThemeValue
{
    public const string CurrentText = "current";

    public string Expression { get; } = expression;

    public override object ProvideValue(IServiceProvider serviceProvider) => this;

    object? IThemeValue.Resolve(LauncherTheme theme) => theme.Brush(Expression);
}

/// <summary>Shadows written as in <see cref="LauncherTheme.Shadows"/>.</summary>
public sealed class Shadow(string expression) : MarkupExtension, IThemeValue
{
    public string Expression { get; } = expression;

    public override object ProvideValue(IServiceProvider serviceProvider) => this;

    object? IThemeValue.Resolve(LauncherTheme theme) => theme.Shadows(Expression);
}
