namespace Starlight.Launcher.UI.Native.Background;

internal readonly record struct Mote(double X, double Y, double Size, double Light, double Tint);

internal readonly record struct Wash(double X, double Y, double Radius, double Light);

internal sealed record Formation
{
    public delegate Mote Placement(int index, double time, double aspect);

    public required Placement Place { get; init; }

    public required (int A, int B)[] Links { get; init; }

    public required double Reach { get; init; }

    public required double LinkLight { get; init; }

    public required Wash[] Washes { get; init; }
}
