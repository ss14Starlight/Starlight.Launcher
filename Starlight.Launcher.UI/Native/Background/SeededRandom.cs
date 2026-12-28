namespace Starlight.Launcher.UI.Native.Background;

internal struct SeededRandom(int seed, int index)
{
    private int _state = unchecked((int)((seed * 2654435761L) + (index * 40503L) + 1));

    public double Next()
    {
        unchecked
        {
            _state += 0x6D2B79F5;
            var t = (_state ^ (int)((uint)_state >> 15)) * (1 | _state);
            t = (t + ((t ^ (int)((uint)t >> 7)) * (61 | t))) ^ t;
            return (uint)(t ^ (int)((uint)t >> 14)) / 4294967296d;
        }
    }

    public double Next(double from, double to) => from + ((to - from) * Next());
}
