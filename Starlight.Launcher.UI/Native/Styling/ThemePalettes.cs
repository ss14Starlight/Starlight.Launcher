namespace Starlight.Launcher.UI.Native.Styling;

/// <summary>Seed colours of a theme, everything else is derived from them in <see cref="LauncherTheme"/>.</summary>
public sealed record ThemePalette(bool IsDark)
{
    private static readonly Oklch _lightText = new(0.98, 0, 0);

    public required Oklch Primary { get; init; }
    public required Oklch Secondary { get; init; }
    public required Oklch Tertiary { get; init; }
    public required Oklch Success { get; init; }
    public required Oklch Warning { get; init; }
    public required Oklch Error { get; init; }
    public required Oklch Info { get; init; }
    public required Oklch Background { get; init; }
    public required Oklch Surface { get; init; }
    public required Oklch Text { get; init; }

    // Text on top of the accent colours.
    public Oklch PrimaryText { get; init; } = _lightText;
    public Oklch SecondaryText { get; init; } = _lightText;
    public Oklch TertiaryText { get; init; } = _lightText;
}

public static class ThemePalettes
{
    public const string DefaultLight = "emerald-light";
    public const string DefaultDark = "emerald-dark";

    public static IReadOnlyDictionary<string, ThemePalette> All { get; } = new Dictionary<string, ThemePalette>
    {
        ["emerald-light"] = new(false)
        {
            Primary = new(0.58, 0.13, 162),
            Secondary = new(0.56, 0.15, 286),
            Tertiary = new(0.58, 0.11, 215),
            Success = new(0.58, 0.13, 158),
            Warning = new(0.80, 0.15, 80),
            Error = new(0.56, 0.19, 25),
            Info = new(0.58, 0.12, 235),
            Background = new(0.985, 0.006, 165),
            Surface = new(1, 0, 0),
            Text = new(0.23, 0.015, 165),
        },
        ["emerald-dark"] = new(true)
        {
            Primary = new(0.74, 0.15, 162),
            Secondary = new(0.70, 0.15, 285),
            Tertiary = new(0.78, 0.13, 220),
            Success = new(0.74, 0.15, 162),
            Warning = new(0.82, 0.15, 75),
            Error = new(0.68, 0.18, 25),
            Info = new(0.76, 0.12, 235),
            Background = new(0.16, 0.01, 240),
            Surface = new(0.20, 0.01, 240),
            Text = new(0.94, 0.01, 240),
        },
        ["amber-light"] = new(false)
        {
            Primary = new(0.62, 0.14, 58),
            Secondary = new(0.58, 0.13, 35),
            Tertiary = new(0.58, 0.09, 195),
            Success = new(0.58, 0.13, 155),
            Warning = new(0.80, 0.16, 72),
            Error = new(0.56, 0.19, 25),
            Info = new(0.58, 0.12, 235),
            Background = new(0.985, 0.008, 80),
            Surface = new(1, 0, 0),
            Text = new(0.25, 0.015, 60),
        },
        ["amber-dark"] = new(true)
        {
            Primary = new(0.80, 0.14, 70),
            Secondary = new(0.74, 0.13, 40),
            Tertiary = new(0.78, 0.10, 195),
            Success = new(0.76, 0.14, 155),
            Warning = new(0.84, 0.15, 80),
            Error = new(0.68, 0.18, 25),
            Info = new(0.76, 0.12, 235),
            Background = new(0.17, 0.012, 70),
            Surface = new(0.21, 0.012, 70),
            Text = new(0.93, 0.012, 75),
        },
        ["midnight"] = new(true)
        {
            Primary = new(0.74, 0.13, 230),
            Secondary = new(0.74, 0.12, 20),
            Tertiary = new(0.80, 0.11, 175),
            Success = new(0.76, 0.14, 158),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.70, 0.17, 22),
            Info = new(0.78, 0.12, 230),
            Background = new(0.15, 0.024, 258),
            Surface = new(0.20, 0.024, 258),
            Text = new(0.93, 0.014, 250),
        },
        ["rose-light"] = new(false)
        {
            Primary = new(0.56, 0.16, 350),
            Secondary = new(0.55, 0.14, 300),
            Tertiary = new(0.58, 0.11, 250),
            Success = new(0.58, 0.13, 155),
            Warning = new(0.80, 0.15, 78),
            Error = new(0.55, 0.20, 25),
            Info = new(0.58, 0.12, 250),
            Background = new(0.985, 0.007, 350),
            Surface = new(1, 0, 0),
            Text = new(0.24, 0.018, 345),
        },
        ["rose-dark"] = new(true)
        {
            Primary = new(0.72, 0.16, 352),
            Secondary = new(0.72, 0.13, 305),
            Tertiary = new(0.80, 0.11, 255),
            Success = new(0.76, 0.14, 158),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.70, 0.17, 22),
            Info = new(0.78, 0.12, 250),
            Background = new(0.16, 0.016, 350),
            Surface = new(0.20, 0.016, 350),
            Text = new(0.93, 0.012, 348),
        },
        ["violet-light"] = new(false)
        {
            Primary = new(0.55, 0.17, 295),
            Secondary = new(0.56, 0.15, 330),
            Tertiary = new(0.58, 0.11, 250),
            Success = new(0.58, 0.13, 155),
            Warning = new(0.80, 0.15, 78),
            Error = new(0.56, 0.19, 25),
            Info = new(0.58, 0.12, 250),
            Background = new(0.985, 0.007, 300),
            Surface = new(1, 0, 0),
            Text = new(0.24, 0.018, 300),
        },
        ["violet-dark"] = new(true)
        {
            Primary = new(0.75, 0.15, 298),
            Secondary = new(0.74, 0.14, 332),
            Tertiary = new(0.78, 0.11, 250),
            Success = new(0.76, 0.14, 158),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.70, 0.17, 25),
            Info = new(0.78, 0.12, 250),
            Background = new(0.16, 0.020, 300),
            Surface = new(0.20, 0.020, 300),
            Text = new(0.93, 0.014, 300),
        },
        ["ocean-light"] = new(false)
        {
            Primary = new(0.58, 0.12, 205),
            Secondary = new(0.58, 0.12, 250),
            Tertiary = new(0.60, 0.10, 175),
            Success = new(0.58, 0.13, 158),
            Warning = new(0.80, 0.15, 80),
            Error = new(0.56, 0.19, 25),
            Info = new(0.58, 0.12, 235),
            Background = new(0.985, 0.008, 215),
            Surface = new(1, 0, 0),
            Text = new(0.24, 0.015, 220),
        },
        ["citrus-light"] = new(false)
        {
            Primary = new(0.57, 0.15, 132),
            Secondary = new(0.58, 0.11, 195),
            Tertiary = new(0.56, 0.13, 275),
            Success = new(0.58, 0.13, 158),
            Warning = new(0.80, 0.15, 78),
            Error = new(0.56, 0.19, 25),
            Info = new(0.58, 0.12, 235),
            Background = new(0.985, 0.008, 128),
            Surface = new(1, 0, 0),
            Text = new(0.24, 0.016, 140),
        },
        ["citrus-dark"] = new(true)
        {
            Primary = new(0.80, 0.16, 133),
            Secondary = new(0.78, 0.11, 195),
            Tertiary = new(0.76, 0.12, 278),
            Success = new(0.76, 0.14, 158),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.70, 0.17, 25),
            Info = new(0.78, 0.12, 235),
            Background = new(0.16, 0.014, 140),
            Surface = new(0.20, 0.014, 140),
            Text = new(0.93, 0.012, 135),
        },
        ["slate-light"] = new(false)
        {
            Primary = new(0.48, 0.04, 250),
            Secondary = new(0.56, 0.07, 265),
            Tertiary = new(0.58, 0.09, 200),
            Success = new(0.58, 0.13, 158),
            Warning = new(0.80, 0.15, 80),
            Error = new(0.56, 0.19, 25),
            Info = new(0.58, 0.12, 235),
            Background = new(0.98, 0.004, 250),
            Surface = new(1, 0, 0),
            Text = new(0.22, 0.010, 250),
        },
        ["slate-dark"] = new(true)
        {
            Primary = new(0.78, 0.03, 250),
            Secondary = new(0.72, 0.05, 265),
            Tertiary = new(0.76, 0.07, 200),
            Success = new(0.76, 0.14, 158),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.70, 0.17, 22),
            Info = new(0.78, 0.12, 235),
            Background = new(0.16, 0.006, 250),
            Surface = new(0.20, 0.006, 250),
            Text = new(0.93, 0.008, 250),
        },
        ["ocean-dark"] = new(true)
        {
            Primary = new(0.76, 0.12, 205),
            Secondary = new(0.76, 0.12, 250),
            Tertiary = new(0.78, 0.10, 175),
            Success = new(0.76, 0.14, 158),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.70, 0.17, 25),
            Info = new(0.78, 0.12, 235),
            Background = new(0.16, 0.016, 220),
            Surface = new(0.20, 0.016, 220),
            Text = new(0.93, 0.012, 215),
        },
        ["birthday"] = new(true)
        {
            Primary = new(0.74, 0.17, 344),
            Secondary = new(0.80, 0.13, 196),
            Tertiary = new(0.85, 0.15, 88),
            Success = new(0.76, 0.14, 155),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.68, 0.18, 25),
            Info = new(0.78, 0.12, 245),
            Background = new(0.155, 0.022, 320),
            Surface = new(0.205, 0.022, 320),
            Text = new(0.94, 0.012, 325),
            PrimaryText = new(0.18, 0.03, 340),
            SecondaryText = new(0.18, 0.03, 200),
            TertiaryText = new(0.20, 0.03, 90),
        },
        ["pumpkin"] = new(true)
        {
            Primary = new(0.76, 0.17, 58),
            Secondary = new(0.70, 0.15, 305),
            Tertiary = new(0.80, 0.17, 140),
            Success = new(0.76, 0.14, 152),
            Warning = new(0.84, 0.15, 82),
            Error = new(0.68, 0.19, 28),
            Info = new(0.78, 0.11, 235),
            Background = new(0.155, 0.022, 48),
            Surface = new(0.20, 0.022, 45),
            Text = new(0.94, 0.014, 65),
            PrimaryText = new(0.20, 0.03, 55),
            TertiaryText = new(0.20, 0.03, 145),
        },
        ["skeleton"] = new(true)
        {
            Primary = new(0.90, 0.022, 95),
            Secondary = new(0.76, 0.035, 255),
            Tertiary = new(0.80, 0.11, 148),
            Success = new(0.78, 0.11, 155),
            Warning = new(0.84, 0.13, 85),
            Error = new(0.68, 0.18, 22),
            Info = new(0.78, 0.09, 240),
            Background = new(0.145, 0.010, 265),
            Surface = new(0.195, 0.010, 265),
            Text = new(0.94, 0.008, 260),
            PrimaryText = new(0.18, 0.01, 265),
            SecondaryText = new(0.18, 0.01, 265),
            TertiaryText = new(0.18, 0.02, 150),
        },
        ["newyear"] = new(true)
        {
            Primary = new(0.82, 0.14, 88),
            Secondary = new(0.58, 0.19, 25),
            Tertiary = new(0.82, 0.10, 225),
            Success = new(0.74, 0.14, 155),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.68, 0.18, 25),
            Info = new(0.80, 0.11, 232),
            Background = new(0.145, 0.032, 264),
            Surface = new(0.195, 0.030, 264),
            Text = new(0.94, 0.012, 255),
            PrimaryText = new(0.20, 0.03, 80),
            TertiaryText = new(0.20, 0.03, 240),
        },
        ["christmas"] = new(true)
        {
            Primary = new(0.66, 0.19, 25),
            Secondary = new(0.72, 0.15, 150),
            Tertiary = new(0.85, 0.13, 88),
            Success = new(0.76, 0.14, 155),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.68, 0.18, 25),
            Info = new(0.78, 0.11, 240),
            Background = new(0.15, 0.026, 165),
            Surface = new(0.20, 0.026, 165),
            Text = new(0.94, 0.012, 150),
            TertiaryText = new(0.20, 0.03, 85),
        },
        ["valentine"] = new(true)
        {
            Primary = new(0.70, 0.19, 10),
            Secondary = new(0.80, 0.12, 350),
            Tertiary = new(0.88, 0.06, 330),
            Success = new(0.76, 0.14, 155),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.68, 0.18, 25),
            Info = new(0.78, 0.11, 240),
            Background = new(0.15, 0.026, 355),
            Surface = new(0.20, 0.026, 355),
            Text = new(0.94, 0.012, 350),
            SecondaryText = new(0.20, 0.03, 350),
            TertiaryText = new(0.20, 0.03, 330),
        },
        ["shamrock"] = new(true)
        {
            Primary = new(0.74, 0.17, 145),
            Secondary = new(0.84, 0.15, 88),
            Tertiary = new(0.86, 0.10, 160),
            Success = new(0.76, 0.14, 155),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.68, 0.18, 25),
            Info = new(0.78, 0.11, 240),
            Background = new(0.15, 0.026, 155),
            Surface = new(0.20, 0.026, 155),
            Text = new(0.94, 0.012, 140),
            PrimaryText = new(0.18, 0.03, 145),
            SecondaryText = new(0.20, 0.03, 85),
            TertiaryText = new(0.18, 0.03, 160),
        },
        ["easter"] = new(true)
        {
            Primary = new(0.82, 0.10, 350),
            Secondary = new(0.84, 0.09, 170),
            Tertiary = new(0.90, 0.11, 95),
            Success = new(0.76, 0.14, 155),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.68, 0.18, 25),
            Info = new(0.78, 0.11, 240),
            Background = new(0.155, 0.022, 300),
            Surface = new(0.205, 0.022, 300),
            Text = new(0.95, 0.01, 300),
            PrimaryText = new(0.20, 0.03, 350),
            SecondaryText = new(0.20, 0.03, 170),
            TertiaryText = new(0.20, 0.03, 95),
        },
        ["independence"] = new(true)
        {
            Primary = new(0.66, 0.20, 25),
            Secondary = new(0.66, 0.15, 258),
            Tertiary = new(0.93, 0.02, 250),
            Success = new(0.76, 0.14, 155),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.68, 0.18, 25),
            Info = new(0.78, 0.11, 240),
            Background = new(0.145, 0.035, 262),
            Surface = new(0.195, 0.033, 262),
            Text = new(0.95, 0.01, 255),
            TertiaryText = new(0.18, 0.03, 262),
        },
        ["thanksgiving"] = new(true)
        {
            Primary = new(0.74, 0.16, 55),
            Secondary = new(0.62, 0.15, 30),
            Tertiary = new(0.84, 0.14, 85),
            Success = new(0.76, 0.14, 155),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.68, 0.18, 25),
            Info = new(0.78, 0.11, 240),
            Background = new(0.155, 0.022, 50),
            Surface = new(0.205, 0.022, 50),
            Text = new(0.94, 0.014, 70),
            PrimaryText = new(0.20, 0.03, 55),
            TertiaryText = new(0.20, 0.03, 85),
        },
        ["memorial"] = new(true)
        {
            Primary = new(0.88, 0, 0),
            Secondary = new(0.70, 0, 0),
            Tertiary = new(0.80, 0, 0),
            Success = new(0.74, 0.07, 155),
            Warning = new(0.82, 0.08, 80),
            Error = new(0.62, 0.16, 25),
            Info = new(0.76, 0.05, 240),
            Background = new(0.14, 0, 0),
            Surface = new(0.19, 0, 0),
            Text = new(0.94, 0, 0),
            PrimaryText = new(0.18, 0, 0),
            SecondaryText = new(0.18, 0, 0),
            TertiaryText = new(0.18, 0, 0),
        },
        ["mardigras"] = new(true)
        {
            Primary = new(0.72, 0.17, 308),
            Secondary = new(0.74, 0.16, 150),
            Tertiary = new(0.85, 0.15, 90),
            Success = new(0.76, 0.14, 155),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.68, 0.18, 25),
            Info = new(0.78, 0.11, 240),
            Background = new(0.15, 0.032, 305),
            Surface = new(0.20, 0.032, 305),
            Text = new(0.94, 0.012, 310),
            PrimaryText = new(0.18, 0.03, 308),
            SecondaryText = new(0.18, 0.03, 150),
            TertiaryText = new(0.20, 0.03, 90),
        },
        ["aprilfools"] = new(true)
        {
            Primary = new(0.87, 0.17, 110),
            Secondary = new(0.72, 0.19, 335),
            Tertiary = new(0.80, 0.14, 55),
            Success = new(0.76, 0.14, 155),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.68, 0.18, 25),
            Info = new(0.78, 0.11, 240),
            Background = new(0.155, 0.028, 280),
            Surface = new(0.205, 0.028, 280),
            Text = new(0.95, 0.01, 280),
            PrimaryText = new(0.20, 0.03, 110),
            SecondaryText = new(0.18, 0.03, 335),
            TertiaryText = new(0.20, 0.03, 55),
        },
        ["juneteenth"] = new(true)
        {
            Primary = new(0.66, 0.20, 27),
            Secondary = new(0.72, 0.16, 148),
            Tertiary = new(0.85, 0.14, 88),
            Success = new(0.76, 0.14, 155),
            Warning = new(0.84, 0.14, 80),
            Error = new(0.68, 0.18, 25),
            Info = new(0.78, 0.11, 240),
            Background = new(0.14, 0.006, 60),
            Surface = new(0.19, 0.006, 60),
            Text = new(0.95, 0.008, 80),
            SecondaryText = new(0.18, 0.03, 148),
            TertiaryText = new(0.20, 0.03, 88),
        },
    };
}
