namespace Starlight.Launcher.UI.Native.Kit;

public enum Color
{
    Default,
    Primary,
    Secondary,
    Tertiary,
    Info,
    Success,
    Warning,
    Error,
    Dark,
    Inherit,
}

public enum Size
{
    Small,
    Medium,
    Large,
}

public enum Variant
{
    Text,
    Filled,
    Outlined,
}

public enum Typo
{
    h1,
    h2,
    h3,
    h4,
    h5,
    h6,
    subtitle1,
    subtitle2,
    body1,
    body2,
    button,
    caption,
    overline,
    inherit,
}

public enum Severity
{
    Normal,
    Info,
    Success,
    Warning,
    Error,
}

public enum MaxWidth
{
    ExtraSmall,
    Small,
    Medium,
    Large,
}

public enum Margin
{
    None,
    Dense,
    Normal,
}

public enum Adornment
{
    None,
    Start,
    End,
}

public enum InputType
{
    Text,
    Password,
    Email,
}

public enum Anchor
{
    Left,
    Right,
}

public enum Justify
{
    FlexStart,
    Center,
    FlexEnd,
    SpaceBetween,
}

public enum AlignItems
{
    Start,
    Center,
    End,
    Stretch,
}

internal static class EnumNames
{
    /// <summary>The value as a part of a class name, "SpaceBetween" gives "space-between".</summary>
    public static string Css<T>(this T value) where T : struct, Enum
        => string.Concat(value.ToString().Select((c, i) => char.IsUpper(c) && i > 0 ? $"-{char.ToLowerInvariant(c)}" : $"{char.ToLowerInvariant(c)}"));
}
