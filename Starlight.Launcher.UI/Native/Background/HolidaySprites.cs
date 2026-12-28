namespace Starlight.Launcher.UI.Native.Background;

/// <summary>A figure floating in the background, drawn around the zero point.</summary>
internal sealed record SpriteShape(string Path, string Fill, double Weight)
{
    public string? Detail { get; init; }
    public string? DetailFill { get; init; }

    /// <summary>When set, the path is outlined and not filled.</summary>
    public double StrokeWidth { get; init; }
}

internal sealed record SpriteField
{
    public required IReadOnlyList<SpriteShape> Shapes { get; init; }
    public required int Count { get; init; }
    public required double Size { get; init; }
    public required double SizeVariation { get; init; }
    public required double VelocityX { get; init; }
    public required double VelocityY { get; init; }
    public required double Spin { get; init; }
    public required double Sway { get; init; }
    public required double SwaySpeed { get; init; }
    public required double Opacity { get; init; }
    public required double Twinkle { get; init; }
    public required double TwinkleSpeed { get; init; }
    public required double Glow { get; init; }
    public required int Seed { get; init; }
}

internal static class HolidaySprites
{
    /// <summary>Sprites of the holiday themes by the name of the theme.</summary>
    public static IReadOnlyDictionary<string, SpriteField> All { get; } = new Dictionary<string, SpriteField>
    {
        ["pumpkin"] = new()
        {
            Shapes =
            [
                new("M0 -14 C11 -14 19 -7 19 1 C19 10 11 17 0 17 C-11 17 -19 10 -19 1 C-19 -7 -11 -14 0 -14 Z M-2 -14 L-2 -21 C-2 -24 2 -25 5 -23 L4 -20 C2 -21 1 -20 1 -18 L1 -14 Z", "primary/55", 3)
                {
                    Detail = "M-10 -4 L-4 -4 L-7 3 Z M10 -4 L4 -4 L7 3 Z M-11 6 L-7 9 L-4 6 L0 9 L4 6 L7 9 L11 6 L8 12 L-8 12 Z",
                    DetailFill = "bg-4/85",
                },
                new("M0 -12 C9 -12 16 -6 16 1 C16 8 9 14 0 14 C-9 14 -16 8 -16 1 C-16 -6 -9 -12 0 -12 Z", "secondary/30", 1),
            ],
            Count = 18,
            Size = 0.9,
            SizeVariation = 0.7,
            VelocityX = 0.12,
            VelocityY = -0.30,
            Spin = 0.6,
            Sway = 6,
            SwaySpeed = 0.8,
            Opacity = 0.5,
            Twinkle = 0.25,
            TwinkleSpeed = 1,
            Glow = 0.6,
            Seed = 31,
        },
        ["skeleton"] = new()
        {
            Shapes =
            [
                new("M0 -20 C13 -20 20 -10 20 1 C20 8 16 13 13 16 L13 21 C13 24 10 26 7 26 L-7 26 C-10 26 -13 24 -13 21 L-13 16 C-16 13 -20 8 -20 1 C-20 -10 -13 -20 0 -20 Z", "primary/45", 2)
                {
                    Detail = "M-8 -3 m-6 0 a6 7 0 1 0 12 0 a6 7 0 1 0 -12 0 Z M8 -3 m-6 0 a6 7 0 1 0 12 0 a6 7 0 1 0 -12 0 Z M0 5 L-3.5 12 L3.5 12 Z M-9 17 L9 17 L9 25 L7 25 L7 19 L4 19 L4 25 L2 25 L2 19 L-2 19 L-2 25 L-4 25 L-4 19 L-7 19 L-7 25 L-9 25 Z",
                    DetailFill = "bg-5/90",
                },
                new("M-16 -3 L16 -3 A5 5 0 0 1 16 3 L-16 3 A5 5 0 0 1 -16 -3 Z M-18 -6 m-5 0 a5 5 0 1 0 10 0 a5 5 0 1 0 -10 0 Z M-18 6 m-5 0 a5 5 0 1 0 10 0 a5 5 0 1 0 -10 0 Z M18 -6 m-5 0 a5 5 0 1 0 10 0 a5 5 0 1 0 -10 0 Z M18 6 m-5 0 a5 5 0 1 0 10 0 a5 5 0 1 0 -10 0 Z", "primary/32", 3),
            ],
            Count = 16,
            Size = 0.75,
            SizeVariation = 0.6,
            VelocityX = -0.05,
            VelocityY = -0.18,
            Spin = 1,
            Sway = 10,
            SwaySpeed = 0.5,
            Opacity = 0.4,
            Twinkle = 0.15,
            TwinkleSpeed = 1,
            Glow = 0,
            Seed = 13,
        },
        ["newyear"] = new()
        {
            // Snowflake by Solar Icons, CC Attribution, https://www.svgrepo.com/svg/523771/snowflake
            Shapes =
            [
                new("M12.0001 1.25C12.4143 1.25 12.7501 1.58579 12.7501 2V4.18934L14.4697 2.46967C14.7626 2.17678 15.2375 2.17678 15.5304 2.46967C15.8233 2.76256 15.8233 3.23744 15.5304 3.53033L12.7501 6.31066V10.701L16.5521 8.50588L17.5698 4.70788C17.677 4.30778 18.0882 4.07034 18.4883 4.17755C18.8884 4.28475 19.1259 4.69601 19.0187 5.09611L18.3892 7.44522L20.2852 6.35055C20.644 6.14344 21.1026 6.26635 21.3098 6.62507C21.5169 6.98379 21.394 7.44248 21.0352 7.64959L19.1392 8.74426L21.4883 9.3737C21.8884 9.48091 22.1259 9.89216 22.0187 10.2923C21.9114 10.6924 21.5002 10.9298 21.1001 10.8226L17.3021 9.80492L13.5001 12L17.3023 14.1952L21.1003 13.1775C21.5004 13.0703 21.9116 13.3078 22.0189 13.7079C22.1261 14.108 21.8886 14.5192 21.4885 14.6264L19.1394 15.2559L21.0354 16.3505C21.3942 16.5577 21.5171 17.0163 21.31 17.3751C21.1028 17.7338 20.6442 17.8567 20.2854 17.6496L18.3894 16.5549L19.0189 18.904C19.1261 19.3041 18.8886 19.7154 18.4885 19.8226C18.0884 19.9298 17.6772 19.6924 17.57 19.2923L16.5523 15.4943L12.7501 13.299V17.6893L15.5304 20.4697C15.8233 20.7626 15.8233 21.2374 15.5304 21.5303C15.2375 21.8232 14.7626 21.8232 14.4697 21.5303L12.7501 19.8107V22C12.7501 22.4142 12.4143 22.75 12.0001 22.75C11.5859 22.75 11.2501 22.4142 11.2501 22V19.8107L9.53041 21.5303C9.23752 21.8232 8.76264 21.8232 8.46975 21.5303C8.17686 21.2374 8.17686 20.7626 8.46975 20.4697L11.2501 17.6893V13.299L7.44787 15.4943L6.4302 19.2923C6.32299 19.6924 5.91174 19.9298 5.51164 19.8226C5.11154 19.7154 4.8741 19.3041 4.98131 18.904L5.61075 16.5549L3.71473 17.6496C3.35601 17.8567 2.89731 17.7338 2.69021 17.3751C2.4831 17.0163 2.60601 16.5577 2.96473 16.3505L4.86075 15.2559L2.51164 14.6264C2.11154 14.5192 1.8741 14.108 1.98131 13.7079C2.08851 13.3078 2.49977 13.0703 2.89987 13.1775L6.69787 14.1952L10.5001 12L6.69806 9.80492L2.90006 10.8226C2.49996 10.9298 2.08871 10.6924 1.9815 10.2923C1.8743 9.89216 2.11173 9.48091 2.51183 9.3737L4.86095 8.74426L2.96492 7.64959C2.6062 7.44248 2.4833 6.98379 2.6904 6.62507C2.89751 6.26635 3.3562 6.14344 3.71492 6.35055L5.61095 7.44522L4.9815 5.09611C4.8743 4.69601 5.11173 4.28475 5.51183 4.17755C5.91193 4.07034 6.32319 4.30778 6.43039 4.70788L7.44806 8.50588L11.2501 10.701V6.31066L8.46975 3.53033C8.17686 3.23744 8.17686 2.76256 8.46975 2.46967C8.76264 2.17678 9.23752 2.17678 9.53041 2.46967L11.2501 4.18934V2C11.2501 1.58579 11.5859 1.25 12.0001 1.25Z", "tertiary/55", 3),
            ],
            Count = 34,
            Size = 0.8,
            SizeVariation = 0.8,
            VelocityX = -0.06,
            VelocityY = 0.28,
            Spin = 0.35,
            Sway = 14,
            SwaySpeed = 1.1,
            Opacity = 0.55,
            Twinkle = 0.5,
            TwinkleSpeed = 1.2,
            Glow = 0.8,
            Seed = 5,
        },
        ["birthday"] = new()
        {
            Shapes =
            [
                new("M0 -22 C11 -22 18 -13 18 -3 C18 8 9 20 0 24 C-9 20 -18 8 -18 -3 C-18 -13 -11 -22 0 -22 Z M-3.5 24 L3.5 24 L0 29 Z", "primary/45", 1),
                new("M-7 -2.5 L7 -2.5 L7 2.5 L-7 2.5 Z", "secondary/70", 5),
                new("M-6 -3 C-6 -7 0 -7 0 -3 C0 -7 6 -7 6 -3 C6 1 0 6 0 6 C0 6 -6 1 -6 -3 Z", "tertiary/65", 2),
            ],
            Count = 40,
            Size = 0.7,
            SizeVariation = 0.9,
            VelocityX = 0.08,
            VelocityY = 1.6,
            Spin = 6,
            Sway = 16,
            SwaySpeed = 1.4,
            Opacity = 0.55,
            Twinkle = 0.45,
            TwinkleSpeed = 1,
            Glow = 0.5,
            Seed = 21,
        },
        ["christmas"] = new()
        {
            Shapes =
            [
                new("M-14 4 a14 14 0 1 0 28 0 a14 14 0 1 0 -28 0 Z M-4 -15 L4 -15 L4 -10 L-4 -10 Z", "primary/55", 2)
                {
                    Detail = "M-13.7 1 L13.7 1 L13.9 6 L-13.9 6 Z",
                    DetailFill = "tertiary/75",
                },
                new("M0 -16 L4.7 -6.5 L15.2 -4.9 L7.6 2.5 L9.4 12.9 L0 8 L-9.4 12.9 L-7.6 2.5 L-15.2 -4.9 L-4.7 -6.5 Z", "tertiary/60", 1),
                new("M-3 0 a3 3 0 1 0 6 0 a3 3 0 1 0 -6 0 Z", "text/55", 6),
            ],
            Count = 46,
            Size = 0.75,
            SizeVariation = 0.8,
            VelocityX = -0.04,
            VelocityY = 0.45,
            Spin = 0.3,
            Sway = 12,
            SwaySpeed = 0.9,
            Opacity = 0.5,
            Twinkle = 0.4,
            TwinkleSpeed = 1,
            Glow = 0.5,
            Seed = 41,
        },
        ["valentine"] = new()
        {
            Shapes =
            [
                new("M0 18 C-6 12 -20 4 -20 -6 C-20 -14 -14 -19 -8 -19 C-4 -19 -1 -17 0 -14 C1 -17 4 -19 8 -19 C14 -19 20 -14 20 -6 C20 4 6 12 0 18 Z", "primary/50", 3),
                new("M0 18 C-6 12 -20 4 -20 -6 C-20 -14 -14 -19 -8 -19 C-4 -19 -1 -17 0 -14 C1 -17 4 -19 8 -19 C14 -19 20 -14 20 -6 C20 4 6 12 0 18 Z", "secondary/60", 2)
                {
                    StrokeWidth = 3,
                },
                new("M0 -10 C1 -3 3 -1 10 0 C3 1 1 3 0 10 C-1 3 -3 1 -10 0 C-3 -1 -1 -3 0 -10 Z", "tertiary/70", 2),
            ],
            Count = 30,
            Size = 0.7,
            SizeVariation = 0.8,
            VelocityX = 0.05,
            VelocityY = -0.4,
            Spin = 0.3,
            Sway = 10,
            SwaySpeed = 0.8,
            Opacity = 0.5,
            Twinkle = 0.4,
            TwinkleSpeed = 1,
            Glow = 0.6,
            Seed = 14,
        },
        ["shamrock"] = new()
        {
            Shapes =
            [
                new("M-7.5 -8 a7.5 7.5 0 1 0 15 0 a7.5 7.5 0 1 0 -15 0 Z M-15.5 1 a7.5 7.5 0 1 0 15 0 a7.5 7.5 0 1 0 -15 0 Z M0.5 1 a7.5 7.5 0 1 0 15 0 a7.5 7.5 0 1 0 -15 0 Z M-4 -1 a4 4 0 1 0 8 0 a4 4 0 1 0 -8 0 Z M-1.5 5 L1.5 19 L4.5 19 L1.5 5 Z", "primary/50", 4),
                new("M-9 0 a9 9 0 1 0 18 0 a9 9 0 1 0 -18 0 Z", "secondary/60", 2)
                {
                    Detail = "M-6.5 0 a6.5 6.5 0 1 0 13 0 a6.5 6.5 0 1 0 -13 0 Z M-5 0 a5 5 0 1 1 10 0 a5 5 0 1 1 -10 0 Z",
                    DetailFill = "secondary-20/70",
                },
                new("M0 -10 C1 -3 3 -1 10 0 C3 1 1 3 0 10 C-1 3 -3 1 -10 0 C-3 -1 -1 -3 0 -10 Z", "tertiary/65", 1),
            ],
            Count = 26,
            Size = 0.8,
            SizeVariation = 0.7,
            VelocityX = 0.06,
            VelocityY = -0.25,
            Spin = 0.5,
            Sway = 8,
            SwaySpeed = 0.7,
            Opacity = 0.5,
            Twinkle = 0.3,
            TwinkleSpeed = 1,
            Glow = 0.4,
            Seed = 17,
        },
        ["easter"] = new()
        {
            Shapes =
            [
                new("M0 -18 C9 -18 14 -4 14 5 C14 13 8 18 0 18 C-8 18 -14 13 -14 5 C-14 -4 -9 -18 0 -18 Z", "primary/50", 2)
                {
                    Detail = "M-13.5 0 L-9 -4 L-4.5 0 L0 -4 L4.5 0 L9 -4 L13.5 0 L13.8 4 L9 0 L4.5 4 L0 0 L-4.5 4 L-9 0 L-13.8 4 Z",
                    DetailFill = "tertiary/80",
                },
                new("M0 -18 C9 -18 14 -4 14 5 C14 13 8 18 0 18 C-8 18 -14 13 -14 5 C-14 -4 -9 -18 0 -18 Z", "secondary/50", 2)
                {
                    Detail = "M-7.8 2 a1.8 1.8 0 1 0 3.6 0 a1.8 1.8 0 1 0 -3.6 0 Z M-1.8 0 a1.8 1.8 0 1 0 3.6 0 a1.8 1.8 0 1 0 -3.6 0 Z M4.2 2 a1.8 1.8 0 1 0 3.6 0 a1.8 1.8 0 1 0 -3.6 0 Z M-4.8 9 a1.8 1.8 0 1 0 3.6 0 a1.8 1.8 0 1 0 -3.6 0 Z M1.2 9 a1.8 1.8 0 1 0 3.6 0 a1.8 1.8 0 1 0 -3.6 0 Z M-1.8 -8 a1.8 1.8 0 1 0 3.6 0 a1.8 1.8 0 1 0 -3.6 0 Z",
                    DetailFill = "tertiary/80",
                },
                new("M-5 -7 a5 5 0 1 0 10 0 a5 5 0 1 0 -10 0 Z M1.66 -2.16 a5 5 0 1 0 10 0 a5 5 0 1 0 -10 0 Z M-0.89 5.66 a5 5 0 1 0 10 0 a5 5 0 1 0 -10 0 Z M-9.11 5.66 a5 5 0 1 0 10 0 a5 5 0 1 0 -10 0 Z M-11.66 -2.16 a5 5 0 1 0 10 0 a5 5 0 1 0 -10 0 Z", "text/45", 2)
                {
                    Detail = "M-3.5 0 a3.5 3.5 0 1 0 7 0 a3.5 3.5 0 1 0 -7 0 Z",
                    DetailFill = "tertiary/90",
                },
            ],
            Count = 24,
            Size = 0.8,
            SizeVariation = 0.7,
            VelocityX = 0.04,
            VelocityY = -0.2,
            Spin = 0.4,
            Sway = 10,
            SwaySpeed = 0.6,
            Opacity = 0.5,
            Twinkle = 0.2,
            TwinkleSpeed = 1,
            Glow = 0.3,
            Seed = 9,
        },
        ["independence"] = new()
        {
            Shapes =
            [
                new("M0 -16 L4.7 -6.5 L15.2 -4.9 L7.6 2.5 L9.4 12.9 L0 8 L-9.4 12.9 L-7.6 2.5 L-15.2 -4.9 L-4.7 -6.5 Z", "primary/55", 3),
                new("M0 -6 L0 -16 M0 6 L0 16 M-6 0 L-16 0 M6 0 L16 0 M4.2 4.2 L11.3 11.3 M-4.2 -4.2 L-11.3 -11.3 M4.2 -4.2 L11.3 -11.3 M-4.2 4.2 L-11.3 11.3", "tertiary/60", 2)
                {
                    StrokeWidth = 2.5,
                },
                new("M0 -16 L4.7 -6.5 L15.2 -4.9 L7.6 2.5 L9.4 12.9 L0 8 L-9.4 12.9 L-7.6 2.5 L-15.2 -4.9 L-4.7 -6.5 Z", "secondary/60", 3),
            ],
            Count = 30,
            Size = 0.7,
            SizeVariation = 0.8,
            VelocityX = 0.03,
            VelocityY = -0.3,
            Spin = 0.4,
            Sway = 6,
            SwaySpeed = 0.8,
            Opacity = 0.5,
            Twinkle = 0.6,
            TwinkleSpeed = 1.4,
            Glow = 0.8,
            Seed = 76,
        },
        ["thanksgiving"] = new()
        {
            Shapes =
            [
                new("M0 -20 L4 -11 L8 -13 L7 -5 L15 -9 L13 -3 L18 -1 L10 5 L11 9 L2 7 L1 16 L-1 16 L-2 7 L-11 9 L-10 5 L-18 -1 L-13 -3 L-15 -9 L-7 -5 L-8 -13 L-4 -11 Z", "primary/55", 3),
                new("M0 -18 C10 -10 12 4 0 16 C-12 4 -10 -10 0 -18 Z", "secondary/55", 3)
                {
                    Detail = "M-0.6 -14 L0.6 -14 L0.8 19 L-0.8 19 Z",
                    DetailFill = "bg-3/60",
                },
                new("M-7 -2 L7 -2 C7 6 3 11 0 13 C-3 11 -7 6 -7 -2 Z", "tertiary/50", 1)
                {
                    Detail = "M-9 -1 C-9 -10 9 -10 9 -1 Z M-1 -7 L1 -7 L1.5 -12 L-0.5 -12 Z",
                    DetailFill = "secondary-12/85",
                },
            ],
            Count = 28,
            Size = 0.8,
            SizeVariation = 0.7,
            VelocityX = 0.1,
            VelocityY = 0.35,
            Spin = 1.2,
            Sway = 18,
            SwaySpeed = 0.7,
            Opacity = 0.5,
            Twinkle = 0.1,
            TwinkleSpeed = 1,
            Glow = 0.2,
            Seed = 27,
        },
        ["mardigras"] = new()
        {
            Shapes =
            [
                new("M0 -6 C6 -12 18 -13 24 -9 C24 2 17 10 9 9 C5 8 2 4 0 4 C-2 4 -5 8 -9 9 C-17 10 -24 2 -24 -9 C-18 -13 -6 -12 0 -6 Z", "primary/60", 3)
                {
                    Detail = "M4 -2 C7 -6 14 -7 17 -4 C15 2 7 3 4 -2 Z M-4 -2 C-7 -6 -14 -7 -17 -4 C-15 2 -7 3 -4 -2 Z",
                    DetailFill = "bg-5/90",
                },
                new("M-21.2 -11 a3.2 3.2 0 1 0 6.4 0 a3.2 3.2 0 1 0 -6.4 0 Z M-18.7 -4 a3.2 3.2 0 1 0 6.4 0 a3.2 3.2 0 1 0 -6.4 0 Z M-14.2 2 a3.2 3.2 0 1 0 6.4 0 a3.2 3.2 0 1 0 -6.4 0 Z M-8.7 6 a3.2 3.2 0 1 0 6.4 0 a3.2 3.2 0 1 0 -6.4 0 Z M-3.2 7.5 a3.2 3.2 0 1 0 6.4 0 a3.2 3.2 0 1 0 -6.4 0 Z M2.3 6 a3.2 3.2 0 1 0 6.4 0 a3.2 3.2 0 1 0 -6.4 0 Z M7.8 2 a3.2 3.2 0 1 0 6.4 0 a3.2 3.2 0 1 0 -6.4 0 Z M12.3 -4 a3.2 3.2 0 1 0 6.4 0 a3.2 3.2 0 1 0 -6.4 0 Z M14.8 -11 a3.2 3.2 0 1 0 6.4 0 a3.2 3.2 0 1 0 -6.4 0 Z", "secondary/60", 3),
                new("M0 -20 C6 -12 6 -4 2 3 L-2 3 C-6 -4 -6 -12 0 -20 Z M3 3 C4 -6 12 -12 16 -6 C18 -2 15 2 11 1 C13 -3 9 -4 8 0 C7 2 6 3 5 3 Z M-3 3 C-4 -6 -12 -12 -16 -6 C-18 -2 -15 2 -11 1 C-13 -3 -9 -4 -8 0 C-7 2 -6 3 -5 3 Z M-8 4 L8 4 L8 7 L-8 7 Z M-2 8 L2 8 C3 12 2 15 0 18 C-2 15 -3 12 -2 8 Z", "tertiary/65", 2),
            ],
            Count = 30,
            Size = 0.8,
            SizeVariation = 0.7,
            VelocityX = 0.05,
            VelocityY = 0.4,
            Spin = 0.6,
            Sway = 12,
            SwaySpeed = 0.9,
            Opacity = 0.5,
            Twinkle = 0.35,
            TwinkleSpeed = 1.1,
            Glow = 0.5,
            Seed = 47,
        },
        ["aprilfools"] = new()
        {
            Shapes =
            [
                new("M-14 10 C-14 0 -20 -4 -26 0 C-22 -12 -10 -12 -6 -4 C-6 -12 -4 -18 0 -22 C4 -18 6 -12 6 -4 C10 -12 22 -12 26 0 C20 -4 14 0 14 10 Z", "secondary/60", 3)
                {
                    Detail = "M-29.5 2 a3.5 3.5 0 1 0 7 0 a3.5 3.5 0 1 0 -7 0 Z M-3.5 -23 a3.5 3.5 0 1 0 7 0 a3.5 3.5 0 1 0 -7 0 Z M22.5 2 a3.5 3.5 0 1 0 7 0 a3.5 3.5 0 1 0 -7 0 Z M-15 10 L15 10 L15 15 L-15 15 Z",
                    DetailFill = "tertiary/85",
                },
                new("M-15 -13 C-17 4 -3 16 15 11 L17 7 C6 7 -6 1 -11 -13 Z", "primary/65", 3)
                {
                    Detail = "M-15.5 -13 L-15 -17 L-11.5 -17 L-10.5 -13 Z M14.5 11.5 L18 10.5 L18.5 7 L16.5 6.5 Z",
                    DetailFill = "bg+20/90",
                },
                new("M-12 0 a12 12 0 1 0 24 0 a12 12 0 1 0 -24 0 Z", "tertiary/60", 2)
                {
                    Detail = "M-6.3 -3 a1.8 1.8 0 1 0 3.6 0 a1.8 1.8 0 1 0 -3.6 0 Z M2.7 -3 a1.8 1.8 0 1 0 3.6 0 a1.8 1.8 0 1 0 -3.6 0 Z M-7 2 C-4 10 4 10 7 2 C4 5 -4 5 -7 2 Z",
                    DetailFill = "bg-5/90",
                },
            ],
            Count = 28,
            Size = 0.8,
            SizeVariation = 0.8,
            VelocityX = 0.08,
            VelocityY = -0.3,
            Spin = 1.6,
            Sway = 14,
            SwaySpeed = 1.2,
            Opacity = 0.5,
            Twinkle = 0.25,
            TwinkleSpeed = 1.2,
            Glow = 0.4,
            Seed = 1,
        },
        ["juneteenth"] = new()
        {
            Shapes =
            [
                new("M0 -21 L3.9 -14.5 L10.5 -18.2 L10.6 -10.6 L18.2 -10.5 L14.5 -3.9 L21 0 L14.5 3.9 L18.2 10.5 L10.6 10.6 L10.5 18.2 L3.9 14.5 L0 21 L-3.9 14.5 L-10.5 18.2 L-10.6 10.6 L-18.2 10.5 L-14.5 3.9 L-21 0 L-14.5 -3.9 L-18.2 -10.5 L-10.6 -10.6 L-10.5 -18.2 L-3.9 -14.5 Z", "primary/55", 3)
                {
                    Detail = "M0 -16 L4.7 -6.5 L15.2 -4.9 L7.6 2.5 L9.4 12.9 L0 8 L-9.4 12.9 L-7.6 2.5 L-15.2 -4.9 L-4.7 -6.5 Z",
                    DetailFill = "text/85",
                },
                new("M0 -21 L3.9 -14.5 L10.5 -18.2 L10.6 -10.6 L18.2 -10.5 L14.5 -3.9 L21 0 L14.5 3.9 L18.2 10.5 L10.6 10.6 L10.5 18.2 L3.9 14.5 L0 21 L-3.9 14.5 L-10.5 18.2 L-10.6 10.6 L-18.2 10.5 L-14.5 3.9 L-21 0 L-14.5 -3.9 L-18.2 -10.5 L-10.6 -10.6 L-10.5 -18.2 L-3.9 -14.5 Z", "secondary/60", 2)
                {
                    StrokeWidth = 2.5,
                },
                new("M0 -16 L4.7 -6.5 L15.2 -4.9 L7.6 2.5 L9.4 12.9 L0 8 L-9.4 12.9 L-7.6 2.5 L-15.2 -4.9 L-4.7 -6.5 Z", "tertiary/60", 3),
            ],
            Count = 28,
            Size = 0.75,
            SizeVariation = 0.8,
            VelocityX = 0.04,
            VelocityY = -0.28,
            Spin = 0.4,
            Sway = 8,
            SwaySpeed = 0.7,
            Opacity = 0.5,
            Twinkle = 0.4,
            TwinkleSpeed = 1,
            Glow = 0.6,
            Seed = 19,
        },
    };
}
