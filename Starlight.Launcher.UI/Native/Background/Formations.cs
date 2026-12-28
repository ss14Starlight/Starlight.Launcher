namespace Starlight.Launcher.UI.Native.Background;

internal static class Formations
{
    public const int Count = 720;

    private const double CameraDistance = 3.2;

    private static readonly double[] _noise = CreateNoise();

    private static readonly Dictionary<string, Lazy<Formation>> _all = new()
    {
        ["home"] = new(CreateSilk),
        ["servers"] = new(CreateGalaxy),
        ["hub"] = new(CreateGlobe),
        ["local"] = new(CreateRack),
        ["journal"] = new(CreateHelix),
        ["friends"] = new(CreateCircles),
        ["development"] = new(CreateStreams),
        ["settings"] = new(CreateGyroscope),
        ["auth"] = new(CreatePortal),
    };

    public static IEnumerable<string> Names => _all.Keys;

    public static Formation For(string? name)
        => (name is not null && _all.TryGetValue(name, out var formation) ? formation : _all["home"]).Value;

    private static Formation CreateSilk()
    {
        const int Threads = 12;
        const int Length = Count / Threads;

        return new Formation
        {
            Place = Place,
            Links = Chains(Threads, Length, closed: false),
            Reach = 0.32,
            LinkLight = 0.6,
            Washes = [new(0.15, 0.75, 0.75, 1), new(0.85, 0.25, 0.65, 0.9), new(0.55, 0.95, 0.5, 0.7)],
        };

        static Mote Place(int index, double time, double aspect)
        {
            var thread = index / Length / (Threads - 1d);
            var along = index % Length / (Length - 1d);
            var spread = 0.16 + (0.34 * Wave((along * 3.4) + (time * 0.11)));
            var y = 0.3
                + ((thread - 0.5) * spread * 2)
                + (0.3 * Math.Sin((along * 4.6) - (time * 0.17) + (thread * 1.1)))
                + (0.09 * Math.Sin((along * 10) + (time * 0.23) + (thread * 3)));
            var pulse = Math.Pow(Wave((along * 9) - (time * 0.55) + (thread * 5)), 6);
            return new Mote(
                ((along * 2) - 1) * aspect * 1.08,
                y,
                0.8 + (pulse * 1.3),
                0.28 + (pulse * 0.6),
                (thread * 1.3) + (along * 0.7));
        }
    }

    private static Formation CreateGalaxy()
    {
        const int Arms = 3;
        const int Core = 150;

        return new Formation
        {
            Place = Place,
            Links = [.. Enumerable.Range(Core, Count - Core - Arms).Select(i => (i, i + Arms))],
            Reach = 0.09,
            LinkLight = 0.35,
            Washes = [new(0.62, 0.55, 0.5, 1.3), new(0.2, 0.15, 0.6, 0.8), new(0.95, 0.9, 0.55, 0.8)],
        };

        static Mote Place(int index, double time, double aspect)
        {
            double radius, angle, light;
            if (index < Core)
            {
                radius = 0.24 * Math.Pow(Noise(index, 0), 1.6);
                angle = Noise(index, 1) * Math.Tau;
                light = 0.6;
            }
            else
            {
                var share = (index - Core) / (double)(Count - Core);
                var loose = 0.08 + (0.26 * share);

                var (aside, ahead) = (Math.Pow((Noise(index, 0) * 2) - 1, 3), Math.Pow((Noise(index, 1) * 2) - 1, 3));
                radius = 0.14 + (1.3 * Math.Pow(share, 0.8)) + (aside * loose);
                angle = (index % Arms * Math.Tau / Arms) + (Math.Log((0.14 + (1.3 * Math.Pow(share, 0.8))) / 0.14) * 2.1) + (ahead * loose / radius);
                light = 0.85 - (0.5 * share);
            }

            angle += time * 0.045;
            var (x, y) = Turn(radius * Math.Cos(angle), radius * Math.Sin(angle) * 0.46, -0.35);
            var twinkle = Wave((time * (0.5 + Noise(index, 2))) + (Noise(index, 3) * Math.Tau));
            return new Mote(
                (aspect * 0.24) + x,
                0.08 + y,
                0.6 + (Math.Pow(Noise(index, 2), 5) * 2.4),
                light * (0.55 + (0.45 * twinkle)),
                radius * 1.5);
        }
    }

    private static Formation CreateGlobe()
    {
        const int Orbits = 2;
        const int OrbitLength = 60;
        const int Surface = Count - (Orbits * OrbitLength);

        var points = new (double X, double Y, double Z)[Surface];
        for (var i = 0; i < Surface; i++)
        {
            var y = 1 - (2 * (i + 0.5) / Surface);
            var ring = Math.Sqrt(1 - (y * y));
            var angle = i * Math.PI * (3 - Math.Sqrt(5));
            points[i] = (ring * Math.Cos(angle), y, ring * Math.Sin(angle));
        }

        return new Formation
        {
            Place = Place,
            Links =
            [
                .. Nearest(Surface, 3, (a, b) => Squared(points[a].X - points[b].X, points[a].Y - points[b].Y, points[a].Z - points[b].Z)),
                .. Chains(Orbits, OrbitLength, closed: true, Surface),
            ],
            Reach = 0.26,
            LinkLight = 0.55,
            Washes = [new(0.8, 0.7, 0.6, 1.1), new(0.1, 0.85, 0.6, 0.8), new(0.5, 0.05, 0.6, 1)],
        };

        Mote Place(int index, double time, double aspect)
        {
            var (centerX, centerY) = (aspect * 0.42, 0.22);
            if (index >= Surface)
            {
                var orbit = (index - Surface) / OrbitLength;
                var angle = ((index - Surface) % OrbitLength / (double)OrbitLength * Math.Tau) + (time * (orbit == 0 ? 0.12 : -0.09));
                var (ringY, ringZ) = Turn(0, Math.Sin(angle), orbit == 0 ? 1.25 : -1.05);
                var lead = Math.Pow(Wave(angle - (time * 0.7)), 10);
                return Project(Math.Cos(angle) * 1.22, ringZ * 1.22, ringY * 1.22, 0.7 + lead, 0.55 + (0.45 * lead), 2, centerX, centerY);
            }

            var (pointX, pointY, pointZ) = points[index];
            var (x, z) = Turn(pointX, pointZ, time * 0.07);
            var (tiltedY, tiltedZ) = Turn(pointY, z, 0.38);

            var signal = Math.Pow(Wave((Math.Acos(Math.Clamp((pointX * 0.6) + (pointY * 0.8), -1, 1)) * 4) - (time * 0.6)), 12);
            return Project(x * 0.95, tiltedY * 0.95, tiltedZ * 0.95, 0.75 + (signal * 0.9), 0.5 + (signal * 0.5), 0.2 + (Noise(index, 0) * 0.5) + signal, centerX, centerY);
        }
    }

    private static Formation CreateRack()
    {
        const int Plates = 5;
        const int Side = 12;

        var links = new List<(int, int)>();
        for (var i = 0; i < Count; i++)
        {
            if (i % Side < Side - 1)
                links.Add((i, i + 1));

            if (i / Side % Side < Side - 1)
                links.Add((i, i + Side));

            if (i / (Side * Side) < Plates - 1 && i % Side is 0 or Side - 1 && i / Side % Side is 0 or Side - 1)
                links.Add((i, i + (Side * Side)));
        }

        return new Formation
        {
            Place = Place,
            Links = [.. links],
            Reach = 0.6,
            LinkLight = 0.42,
            Washes = [new(0.7, 0.9, 0.6, 1.1), new(0.95, 0.15, 0.5, 0.7), new(0.1, 0.4, 0.65, 1)],
        };

        static Mote Place(int index, double time, double aspect)
        {
            var plate = index / (Side * Side);
            var column = ((index % Side / (Side - 1d)) - 0.5) * 1.35;
            var row = ((index / Side % Side / (Side - 1d)) - 0.5) * 1.35;
            var (x, z) = Turn(column, row, 0.7 + (time * 0.04));
            var y = ((plate - ((Plates - 1) / 2d)) * 0.36) + (0.025 * Math.Sin((time * 0.5) + plate));

            var load = Math.Pow(Wave((time * 0.8) - (Math.Sqrt((column * column) + (row * row)) * 5) + (plate * 1.3)), 8);
            var busy = Noise(index, 0) > 0.88 ? Wave((time * 1.1) + (Noise(index, 1) * Math.Tau)) : 0;
            return new Mote(
                (aspect * 0.4) + x,
                0.1 + y + (z * 0.4),
                0.7 + (load * 0.7) + busy,
                (0.3 + (load * 0.4) + (busy * 0.4)) * (1 + (z * 0.4)),
                (plate * 0.4) + (busy * 0.4));
        }
    }

    private static Formation CreateHelix()
    {
        const int Rungs = 45;
        const int RungLength = 4;
        const int Strand = (Count - (Rungs * RungLength)) / 2;
        const int Step = Strand / Rungs;

        var links = new List<(int, int)>(Chains(2, Strand, closed: false));
        for (var rung = 0; rung < Rungs; rung++)
        {
            var start = (rung * Step) + (Step / 2);
            var first = (Strand * 2) + (rung * RungLength);
            links.Add((start, first));
            links.AddRange(Enumerable.Range(first, RungLength - 1).Select(i => (i, i + 1)));
            links.Add((first + RungLength - 1, start + Strand));
        }

        return new Formation
        {
            Place = Place,
            Links = [.. links],
            Reach = 0.35,
            LinkLight = 0.6,
            Washes = [new(0.9, 0.2, 0.65, 0.9), new(0.35, 0.7, 0.6, 1.1), new(0.05, 0.1, 0.55, 0.8)],
        };

        static Mote Place(int index, double time, double aspect)
        {
            double along, across;
            if (index < Strand * 2)
            {
                along = index % Strand / (Strand - 1d);
                across = index < Strand ? 1 : -1;
            }
            else
            {
                var rung = (index - (Strand * 2)) / RungLength;
                along = ((rung * Step) + (Step / 2)) / (Strand - 1d);
                across = 1 - (2 * (((index - (Strand * 2)) % RungLength) + 1d) / (RungLength + 1));
            }

            var angle = (along * 15) + (time * 0.2);
            var depth = Math.Cos(angle) * across;
            var mark = Math.Pow(Wave((along * 7) - (time * 0.4)), 14);
            var (x, y) = Turn(((along * 2) - 1) * aspect * 1.25, Math.Sin(angle) * across * 0.34, -0.3);
            return new Mote(
                x,
                0.12 + y,
                (index < Strand * 2 ? 0.95 : 0.65) * (1 + (depth * 0.4)) * (1 + (mark * 0.6)),
                (0.45 + (depth * 0.25)) * (1 + (mark * 0.9)),
                across > 0 ? 0.1 + (along * 0.5) : 1.2 + (along * 0.6));
        }
    }

    private static Formation CreateCircles()
    {
        const int Columns = 6;
        const int Rows = 4;
        const int Groups = Columns * Rows;
        const int Size = Count / Groups;

        var homes = new (double X, double Y)[Groups];
        for (var i = 0; i < Groups; i++)
        {
            var column = (i % Columns) + (i / Columns % 2 * 0.5) + ((Noise(i, 0) - 0.5) * 0.6);
            homes[i] = (((column + 0.25) / Columns * 2) - 1, (((i / Columns) + 0.5 + ((Noise(i, 1) - 0.5) * 0.5)) / Rows * 2) - 1);
        }

        return new Formation
        {
            Place = Place,
            Links =
            [
                .. Nearest(Groups, 2, (a, b) => Squared((homes[a].X - homes[b].X) * 1.6, homes[a].Y - homes[b].Y, 0)).Select(l => (l.A * Size, l.B * Size)),
                .. Enumerable.Range(0, Groups).SelectMany(circle => Chains(1, Size - 1, closed: true, (circle * Size) + 1)),
            ],
            Reach = 1.3,
            LinkLight = 0.5,
            Washes = [new(0.25, 0.3, 0.6, 0.9), new(0.75, 0.75, 0.65, 1.1), new(0.9, 0.1, 0.5, 0.9)],
        };

        Mote Place(int index, double time, double aspect)
        {
            var group = index / Size;
            var member = index % Size;
            var phase = Noise(group, 2) * Math.Tau;
            var x = (homes[group].X * aspect) + (0.06 * Math.Sin((time * 0.16) + phase));
            var y = homes[group].Y + (0.05 * Math.Cos((time * 0.21) + (phase * 2)));
            var tint = Noise(group, 3) * 2;
            var online = Wave((time * 0.45) + phase);
            if (member == 0)
                return new Mote(x, y, 2.2 + online, 0.6 + (0.35 * online), tint);

            var angle = (member / (Size - 1d) * Math.Tau) + (time * (group % 2 == 0 ? 0.12 : -0.1));
            var radius = (0.055 + (0.07 * Noise(group, 4))) * (1 + (0.08 * online));
            return new Mote(x + (radius * Math.Cos(angle)), y + (radius * Math.Sin(angle)), 0.65, 0.25 + (0.3 * online), tint);
        }
    }

    private static Formation CreateStreams()
    {
        const int Columns = 48;
        const int Length = Count / Columns;

        return new Formation
        {
            Place = Place,
            Links = Chains(Columns, Length, closed: false),
            Reach = 0.16,
            LinkLight = 0.5,
            Washes = [new(0.3, 0, 0.65, 1.1), new(0.8, 0.5, 0.5, 0.7), new(0.5, 1, 0.65, 0.9)],
        };

        static Mote Place(int index, double time, double aspect)
        {
            const double Gap = 0.055;

            var column = index / Length;
            var place = index % Length;
            var depth = Noise(column, 0);

            const double Way = 2.2 + (Length * Gap);
            var head = ((Noise(column, 1) * Way) + (time * (0.1 + (depth * 0.16)))) % Way;
            var tail = 1 - (place / (double)Length);
            return new Mote(
                (((column + 0.5) / Columns * 2) - 1) * aspect,
                head - 1.1 - (place * Gap),
                (0.7 + (depth * 0.8)) * (place == 0 ? 1.8 : 1),
                (0.25 + (0.45 * depth)) * tail * (place == 0 ? 1.3 : 1),
                (1 - tail) * 1.6);
        }
    }

    private static Formation CreateGyroscope()
    {
        const int Rings = 6;
        const int Length = Count / Rings;

        return new Formation
        {
            Place = Place,
            Links = Chains(Rings, Length, closed: true),
            Reach = 0.12,
            LinkLight = 0.7,
            Washes = [new(0.85, 0.35, 0.5, 0.9), new(0.6, 0.95, 0.6, 0.9), new(0.1, 0.2, 0.65, 1)],
        };

        static Mote Place(int index, double time, double aspect)
        {
            var ring = index / Length;
            var place = index % Length;
            var radius = 0.3 + (ring * 0.17);
            var direction = ring % 2 == 0 ? 1 : -1;
            var angle = (place / (double)Length * Math.Tau) + (time * 0.05 * direction);
            var (y, z) = Turn(radius * Math.Sin(angle), 0, 0.5 + (ring * 0.42) + (time * 0.05 * direction));
            var (x, turnedZ) = Turn(radius * Math.Cos(angle), z, (ring * 0.6) + (time * 0.035));
            var mark = place % 10 == 0;
            return Project(
                x,
                y,
                turnedZ,
                mark ? 1.7 : 0.6,
                mark ? 0.8 : 0.4,
                2 - (ring * 0.36),
                aspect * 0.4,
                0.12);
        }
    }

    private static Formation CreatePortal()
    {
        const int Rings = 18;
        const int Length = Count / Rings;

        return new Formation
        {
            Place = Place,
            Links = Chains(Rings, Length, closed: true),
            Reach = 0.5,
            LinkLight = 0.55,
            Washes = [new(0.5, 0.5, 0.4, 1.5), new(0, 0.1, 0.6, 0.8), new(1, 0.9, 0.6, 0.8)],
        };

        static Mote Place(int index, double time, double _)
        {
            var near = ((index / Length / (double)Rings) + (time * 0.02)) % 1;
            var radius = 0.12 + (2 * Math.Pow(near, 2.1));
            var angle = (index % Length / (double)Length * Math.Tau) + (near * 2.4) + (time * 0.03);
            var wobble = 1 + (0.035 * Math.Sin((angle * 3) + (time * 0.4)));

            var light = Math.Min(1, near * 6) * Math.Min(1, (1 - near) * 4);
            return new Mote(
                radius * wobble * Math.Cos(angle),
                radius * wobble * Math.Sin(angle),
                0.5 + (near * 1.6),
                light * (index % 5 == 0 ? 0.85 : 0.4),
                near * 2);
        }
    }

    private static Mote Project(double x, double y, double z, double size, double light, double tint, double centerX, double centerY)
    {
        var scale = CameraDistance / (CameraDistance - z);
        var depth = Math.Clamp(0.62 + (z * 0.42), 0.12, 1.1);
        return new Mote(centerX + (x * scale), centerY + (y * scale), size * scale, light * depth, tint);
    }

    private static (double X, double Y) Turn(double x, double y, double angle)
    {
        var (sin, cos) = Math.SinCos(angle);
        return ((x * cos) - (y * sin), (x * sin) + (y * cos));
    }

    private static double Wave(double angle) => 0.5 + (0.5 * Math.Sin(angle));

    private static double Squared(double x, double y, double z) => (x * x) + (y * y) + (z * z);

    private static double Noise(int index, int channel) => _noise[(index * 5) + channel];

    private static double[] CreateNoise()
    {
        var noise = new double[Count * 5];
        for (var i = 0; i < Count; i++)
        {
            var random = new SeededRandom(57, i);
            for (var channel = 0; channel < 5; channel++)
                noise[(i * 5) + channel] = random.Next();
        }

        return noise;
    }

    private static (int A, int B)[] Chains(int count, int length, bool closed, int first = 0)
        =>
        [
            .. Enumerable.Range(0, count)
                .Select(chain => first + (chain * length))
                .SelectMany(start => Enumerable.Range(0, closed ? length : length - 1)
                    .Select(place => (start + place, start + ((place + 1) % length)))),
        ];

    private static (int A, int B)[] Nearest(int count, int neighbours, Func<int, int, double> distance)
        =>
        [
            .. Enumerable.Range(0, count)
                .SelectMany(a => Enumerable.Range(0, count)
                    .Where(b => b != a)
                    .OrderBy(b => distance(a, b))
                    .Take(neighbours)
                    .Select(b => (A: Math.Min(a, b), B: Math.Max(a, b))))
                .Distinct(),
        ];
}
