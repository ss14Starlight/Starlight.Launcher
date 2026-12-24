namespace Starlight.Launcher.UI.Native.Background;

/// <summary>How the points and links of the background look and move on a page.</summary>
internal sealed record StarScene
{
    public string DotColor { get; init; } = "secondary/45";
    public string LineColor { get; init; } = "primary/25";
    public double DotSize { get; init; } = 2;
    public int Points { get; init; } = 60;
    public double LineOpacity { get; init; } = 1;
    public double Speed { get; init; } = 1;
    public double LinkDistance { get; init; } = 130;
    public int Seed { get; init; } = 7;
    public double DriftX { get; init; } = 0.15;
    public double DriftY { get; init; } = -0.05;
    public double Twinkle { get; init; } = 0.6;
    public double TwinkleSpeed { get; init; } = 1;
    public double Glow { get; init; } = 0.5;

    /// <summary>The points go around the centre instead of drifting.</summary>
    public bool Orbit { get; init; }

    public static StarScene Default { get; } = new();

    private static readonly Dictionary<string, StarScene> _scenes = new()
    {
        ["settings"] = new()
        {
            DotColor = "tertiary/40",
            LineColor = "secondary/18",
            DotSize = 2.6,
            Points = 26,
            LineOpacity = 0.5,
            Speed = 0.45,
            LinkDistance = 100,
            Seed = 23,
            DriftX = -0.08,
            DriftY = 0.12,
            Twinkle = 0.35,
            TwinkleSpeed = 0.7,
            Glow = 0.35,
        },
        ["servers"] = new()
        {
            Orbit = true,
            DotColor = "secondary/42",
            LineColor = "primary/22",
            DotSize = 1.8,
            Points = 46,
            LineOpacity = 0.75,
            Speed = 0.8,
            LinkDistance = 120,
            Seed = 57,
            Twinkle = 0.55,
            TwinkleSpeed = 0.9,
            Glow = 0.45,
        },
        ["local"] = new()
        {
            DotColor = "tertiary/45",
            LineColor = "primary/20",
            DotSize = 2.2,
            Points = 38,
            LineOpacity = 0.7,
            Speed = 0.6,
            LinkDistance = 170,
            Seed = 89,
            DriftX = -0.2,
            DriftY = 0.08,
            Twinkle = 0.45,
            TwinkleSpeed = 0.8,
            Glow = 0.4,
        },
        ["hub"] = new()
        {
            DotColor = "primary/50",
            LineColor = "tertiary/32",
            DotSize = 1.6,
            Points = 85,
            Speed = 1.6,
            LinkDistance = 150,
            Seed = 41,
            DriftX = 0.3,
            DriftY = 0.18,
            Twinkle = 0.5,
            TwinkleSpeed = 1.3,
            Glow = 0.6,
        },
    };

    public static StarScene For(string? name) => name is not null && _scenes.TryGetValue(name, out var scene) ? scene : Default;
}
