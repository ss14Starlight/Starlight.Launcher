using Avalonia.Media;

namespace Starlight.Launcher.UI.Native.Styling;

/// <summary>A colour in the OKLCH space: lightness 0..1, chroma and hue in degrees.</summary>
public readonly record struct Oklch(double Lightness, double Chroma, double Hue)
{
    public Color ToColor(double alpha = 1)
    {
        var angle = Hue * Math.PI / 180;
        var a = Chroma * Math.Cos(angle);
        var b = Chroma * Math.Sin(angle);

        var l = Math.Pow(Lightness + (0.3963377774 * a) + (0.2158037573 * b), 3);
        var m = Math.Pow(Lightness - (0.1055613458 * a) - (0.0638541728 * b), 3);
        var s = Math.Pow(Lightness - (0.0894841775 * a) - (1.2914855480 * b), 3);

        return new Color(
            Channel(alpha),
            Channel(Gamma((4.0767416621 * l) - (3.3077115913 * m) + (0.2309699292 * s))),
            Channel(Gamma((-1.2684380046 * l) + (2.6097574011 * m) - (0.3413193965 * s))),
            Channel(Gamma((-0.0041960863 * l) - (0.7034186147 * m) + (1.7076147010 * s))));
    }

    private static double Gamma(double value)
        => value <= 0.0031308 ? value * 12.92 : (1.055 * Math.Pow(value, 1 / 2.4)) - 0.055;

    private static byte Channel(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
}
