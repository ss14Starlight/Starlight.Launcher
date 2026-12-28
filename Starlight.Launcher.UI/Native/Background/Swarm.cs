namespace Starlight.Launcher.UI.Native.Background;

internal sealed class Swarm
{
    public sealed class Web(Formation formation)
    {
        public Formation Formation { get; } = formation;
        public double Weight { get; set; }

        public double[] Arrival { get; } = new double[Formations.Count];
    }

    private struct Spring
    {
        public double Offset;
        public double Speed;

        public void Move(double stiffness, double passed, double decay)
        {
            var step = (Speed + (stiffness * Offset)) * passed;
            Offset = (Offset + step) * decay;
            Speed = (Speed - (stiffness * step)) * decay;
        }
    }

    private struct State
    {
        public Spring X;
        public Spring Y;
        public Spring Size;
        public Spring Light;
        public Spring Tint;
    }

    private const int DustCount = 110;

    private const double Swirl = 1.5;
    private const double SettleTime = 2;

    private readonly Mote[] _shown = new Mote[Formations.Count + DustCount];
    private readonly State[] _states = new State[Formations.Count + DustCount];
    private readonly double[] _stiffness = new double[Formations.Count + DustCount];
    private readonly Wash[] _washes = new Wash[3];
    private readonly List<Web> _webs = [];
    private Formation _formation;
    private double _aspect;
    private double _sinceChange = SettleTime;
    private double _spin = 1;
    private bool _changed;

    public Swarm(Formation formation)
    {
        _formation = formation;
        for (var i = 0; i < _stiffness.Length; i++)
            _stiffness[i] = new SeededRandom(11, i).Next(3.4, 6.6);

        Settle();
    }

    public ReadOnlySpan<Mote> Motes => _shown;

    public ReadOnlySpan<Wash> Washes => _washes;

    public IReadOnlyList<Web> Webs => _webs;

    public bool IsMoving => _sinceChange < SettleTime;

    public void Form(Formation formation)
    {
        if (_formation == formation)
            return;

        _formation = formation;
        _changed = true;
        _sinceChange = 0;
        if (_webs.All(w => w.Formation != formation))
            _webs.Add(new Web(formation));
    }

    public void Push(double side, double outwards)
    {
        _sinceChange = 0;
        if (side != 0)
            _spin = Math.Sign(side);

        for (var i = 0; i < _states.Length; i++)
        {
            var closeness = Math.Clamp(_shown[i].Size, 0.5, 2);
            _states[i].X.Speed += ((side * closeness) + (outwards * _shown[i].X)) * _stiffness[i];
            _states[i].Y.Speed += outwards * _shown[i].Y * _stiffness[i];
        }
    }

    public void Settle()
    {
        _changed = false;
        _sinceChange = SettleTime;
        Array.Clear(_states);
        _formation.Washes.CopyTo(_washes, 0);
        _webs.Clear();
        var web = new Web(_formation) { Weight = 1 };
        Array.Fill(web.Arrival, 1);
        _webs.Add(web);
    }

    public void Advance(double time, double passed, double aspect)
    {
        _aspect = aspect;
        _sinceChange += passed;

        for (var i = 0; i < _shown.Length; i++)
        {
            var place = i < Formations.Count ? _formation.Place(i, time, _aspect) : Dust(i, time);
            ref var state = ref _states[i];
            if (_changed && i < Formations.Count)
                Leave(ref state, _shown[i], place);

            var decay = Math.Exp(-_stiffness[i] * passed);
            state.X.Move(_stiffness[i], passed, decay);
            state.Y.Move(_stiffness[i], passed, decay);
            state.Size.Move(_stiffness[i], passed, decay);
            state.Light.Move(_stiffness[i], passed, decay);
            state.Tint.Move(_stiffness[i], passed, decay);

            _shown[i] = new Mote(
                place.X + state.X.Offset,
                place.Y + state.Y.Offset,
                Math.Max(0, place.Size + state.Size.Offset),
                Math.Clamp(place.Light + state.Light.Offset, 0, 1),
                Math.Clamp(place.Tint + state.Tint.Offset, 0, 2));
        }

        _changed = false;
        AdvanceWashes(passed);
        AdvanceWebs(passed);
    }

    private void Leave(ref State state, Mote from, Mote to)
    {
        var (x, y) = (from.X - to.X, from.Y - to.Y);
        state.X.Offset = x;
        state.Y.Offset = y;
        state.Size.Offset = from.Size - to.Size;
        state.Light.Offset = from.Light - to.Light;
        state.Tint.Offset = from.Tint - to.Tint;

        state.X.Speed -= y * Swirl * _spin;
        state.Y.Speed += x * Swirl * _spin;
    }

    private void AdvanceWashes(double passed)
    {
        var share = 1 - Math.Exp(-2.6 * passed);
        for (var i = 0; i < _washes.Length; i++)
        {
            var (from, to) = (_washes[i], _formation.Washes[i]);
            _washes[i] = new Wash(
                double.Lerp(from.X, to.X, share),
                double.Lerp(from.Y, to.Y, share),
                double.Lerp(from.Radius, to.Radius, share),
                double.Lerp(from.Light, to.Light, share));
        }
    }

    private void AdvanceWebs(double passed)
    {
        foreach (var web in _webs)
        {
            var stays = web.Formation == _formation;
            web.Weight = double.Lerp(web.Weight, stays ? 1 : 0, 1 - Math.Exp((stays ? -3 : -5) * passed));
            if (stays)
                AdvanceArrival(web.Arrival, passed);
        }

        _ = _webs.RemoveAll(w => w.Formation != _formation && w.Weight < 0.01);
    }

    private void AdvanceArrival(double[] arrival, double passed)
    {
        var share = 1 - Math.Exp(-9 * passed);
        for (var i = 0; i < arrival.Length; i++)
        {
            var (x, y) = (_states[i].X.Offset, _states[i].Y.Offset);
            arrival[i] = double.Lerp(arrival[i], Math.Max(0, 1 - (Math.Sqrt((x * x) + (y * y)) * 5)), share);
        }
    }

    private Mote Dust(int index, double time)
    {
        var random = new SeededRandom(7, index);
        var depth = random.Next();
        var width = _aspect * 1.1;
        var x = Wrap(random.Next() + (time * (0.0015 + (depth * 0.003))));
        var y = Wrap(random.Next() - (time * (0.0006 + (random.Next() * 0.0015))));
        var twinkle = 0.5 + (0.5 * Math.Sin((time * random.Next(0.3, 0.9)) + (random.Next() * Math.Tau)));

        var edge = Math.Min(1, Math.Min(Math.Min(x, 1 - x), Math.Min(y, 1 - y)) * 12);
        return new Mote(
            ((x * 2) - 1) * width,
            ((y * 2) - 1) * 1.1,
            0.5 + (depth * depth * 1.6),
            edge * (0.12 + (0.4 * twinkle)),
            random.Next() * 2);
    }

    private static double Wrap(double value) => value - Math.Floor(value);
}
