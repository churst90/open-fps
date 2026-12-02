using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;

namespace OpenFPS.Sound.Core;

/// <summary>
/// A lasting contact worked out sample by sample (docs/CONTACT_IN_TIME.md stage 1): a thing resting on a floor, pressed
/// into it by its weight, carried along it by a hand or rolling, and the force between them decided at four times the
/// sample rate from how far the two overlap. The force drives the thing's modes and the floor's at the points that
/// touch, and its own motion up and down; each mode radiates from its velocity, the thing's whole body from the rate
/// its acceleration changes. Nothing here is a recorded or averaged sound: a hop over a bump, a corner catching and
/// letting go, a box juddering as it sticks and slips, all come out of the force.
///
/// The contact is Hertz's, k d^1.5 with k = 4/3 E* sqrt(R) (Johnson, Contact Mechanics, 1985, section 4.2), with Hunt
/// and Crossley's damping, k d^1.5 (1 + a d') (J. Appl. Mech. 42 (1975) 440): the force is zero where the two meet and
/// part, and a is the material's, the same whether the contact has just closed or has carried the thing for a second.
/// It is set by Lankarani and Nikravesh's a = 3 (1 - e^2) / 4 v (J. Mech. Des. 112 (1990) 369) so the pair returns its
/// table restitution e at <see cref="RestitutionSpeed"/>, and more of a slower blow, as measured restitution does
/// (Goldsmith, Impact, 1960, chapter 6). Taking v as each blow's own speed instead turned a resting contact into a
/// stiff rod whenever a bump rose under it, and the floor threw the thing. It opens when the floor
/// falls away faster than the thing can follow, and nothing passes until it closes again. Friction along the floor is
/// a bristle (Canudas de Wit, Olsson, Astrom and Lischinsky, IEEE Trans. Autom. Control 40 (1995) 419), which sticks
/// below the static friction and slips above it, as Avanzini, Serafin and Rocchesso drove modal bodies with
/// (IEEE Trans. Speech Audio Process. 13 (2005) 1073).
/// </summary>
public sealed class ContactSolver
{
    /// <summary>Steps of the contact per output sample: a steel contact lasts about 50 µs, ten steps at 192 kHz.</summary>
    public const int Oversample = 4;

    public const int SampleRate = TransientSynth.SampleRate;

    /// <summary>
    /// The hand that drags: a person's hand held out is a spring of a few hundred newtons a metre and a damper of about
    /// ten newton-seconds a metre (Mussa-Ivaldi, Hogan and Bizzi, J. Neurosci. 5 (1985) 2732, 300 to 1,000 N/m; Tsuji,
    /// Morasso, Goto and Ito, Biol. Cybern. 72 (1995) 475, 5 to 20 N s/m).
    /// </summary>
    public const float HandNewtonsPerMetre = 500f, HandNewtonSecondsPerMetre = 10f;

    /// <summary>The Stribeck speed, m/s: how fast the friction falls from static to kinetic once it slips; 0.1 to
    /// 100 mm/s across the materials Armstrong-Helouvry surveys (Automatica 30 (1994) 1083).</summary>
    public const float StribeckSpeed = 0.01f;

    /// <summary>The closing speed the table's restitution is taken to hold at, m/s: a thing set down or knocked over in
    /// play lands at about this.</summary>
    public const float RestitutionSpeed = 1f;

    /// <summary>What sets a contact going.</summary>
    public readonly record struct Setup(
        MaterialProperties Item, float MassKg, ItemShape Shape,
        MaterialProperties Floor, ItemShape FloorPanel,
        float[] LanesAcross, Vector2[] Touch, float RoundRadius, float FlatLength, int Seed);

    private static readonly float AirDensity = Air.Reference.Density;
    private const float AirSpeed = AcousticConstants.SpeedOfSound;

    private readonly double _dt = 1.0 / (SampleRate * Oversample);
    private readonly ProfileTrack _track;
    private readonly float _mass;
    private readonly float[] _across;
    private readonly double _tiltInertia;
    private readonly double _stiffness, _damping, _staticMu, _kineticMu, _tangentialPerNewton;
    private readonly double _jerkToPascals;
    private readonly Modes _body, _floor;
    private readonly double _floorStart, _floorLength;
    private readonly double[] _fir;
    private readonly double[] _ring;
    private int _ringAt;

    // The thing's underside, metres over the profile's zero, and its speed; its tilt across its way, radians, and how
    // fast that turns; its place along the line and speed.
    private double _z, _vz, _tilt, _spin, _s, _vs;
    private double _bristle, _lastAcceleration;
    private readonly double[] _height, _lastDelta;
    private readonly bool[] _touching;
    private bool _rolling;
    private double _handAt, _handSpeed, _rollSpeed;

    /// <summary>The force across all the lanes at the last step, newtons.</summary>
    public double Newtons { get; private set; }

    /// <summary>Steps since the last <see cref="TakeCounts"/> with the contact open, and with it closed.</summary>
    private long _open, _closed, _landings;
    private double _peakNewtons, _peakRise;
    private double _heardBody, _heardFloor, _heardJerk;

    public ContactSolver(Setup setup, SurfaceProfile floor, double x0, double y0, double heading)
    {
        _mass = MathF.Max(0.01f, setup.MassKg);
        _track = new ProfileTrack(floor, x0, y0, heading, setup.LanesAcross, setup.RoundRadius, setup.FlatLength);
        _across = setup.LanesAcross.Length > 0 ? setup.LanesAcross : new[] { 0f };
        int lanes = _across.Length;
        _height = new double[lanes];
        _lastDelta = new double[lanes];
        _touching = new bool[lanes];
        // Tipping across its way: a bar or a block about its middle, m (w^2 + t^2) / 12, the lanes spanning w.
        float span = lanes > 1 ? (_across.Max() - _across.Min()) * lanes / (lanes - 1) : 0f;
        var (_, _, thickness) = Sides(setup.Shape.Size);
        _tiltInertia = lanes > 1 ? _mass * (span * span + thickness * thickness) / 12.0 : 0;

        // Hertz: both surfaces' moduli across their faces, the body's curvature and the summits'.
        double e1 = Math.Max(1e5, setup.Item.AcrossGrainGPa * 1e9), e2 = Math.Max(1e5, setup.Floor.AcrossGrainGPa * 1e9);
        double nu1 = setup.Item.Poisson, nu2 = setup.Floor.Poisson;
        double eStar = 1 / ((1 - nu1 * nu1) / e1 + (1 - nu2 * nu2) / e2);
        double summit = 1 / Math.Max(1e-3, floor.CurvatureRms);
        double radius = setup.RoundRadius > 0f ? 1 / (1 / setup.RoundRadius + 1 / summit) : summit;
        _stiffness = 4.0 / 3.0 * eStar * Math.Sqrt(radius);
        float restitution = MathF.Min(setup.Item.Restitution ?? 0.1f, setup.Floor.Restitution ?? 0.1f);
        _damping = 3 * (1 - restitution * restitution) / (4 * RestitutionSpeed);

        float mu = setup.Item.KineticFriction ?? setup.Item.StaticFriction ?? 0.5f;
        float floorMu = setup.Floor.KineticFriction ?? setup.Floor.StaticFriction ?? 0.5f;
        float staticMu = setup.Item.StaticFriction ?? mu, floorStatic = setup.Floor.StaticFriction ?? floorMu;
        _kineticMu = Math.Sqrt(mu * floorMu);
        _staticMu = Math.Max(_kineticMu, Math.Sqrt(staticMu * floorStatic));
        // Mindlin: the contact's tangential stiffness, 8 G* a, per newton of load, at the thing's weight.
        double gStar = 1 / (2 * (2 - nu1) * (1 + nu1) / e1 + 2 * (2 - nu2) * (1 + nu2) / e2);
        double weight = _mass * OpenFPS.Physics.Earth.StandardGravity;
        double a = Math.Cbrt(3 * weight * radius / (4 * eStar));
        _tangentialPerNewton = 8 * gStar * a / weight;

        // The whole body accelerating is a compact dipole: p = rho 1.5 V j / (4 pi c r), on average over directions
        // 1/sqrt 3 of the axis (Richards, Westcott and Jeyapalan, J. Sound Vib. 62 (1979) 547; Morse and Ingard 7.1).
        double volume = _mass / Math.Max(1f, setup.Item.DensityKgM3);
        _jerkToPascals = AirDensity * 1.5 * volume / (4 * Math.PI * AirSpeed) / Math.Sqrt(3);

        _body = new Modes(ItemModes.Body(setup.Item, setup.Shape, _mass, setup.Touch, setup.Seed), _dt);
        // The floor is struck where the thing is: its shape sampled every five centimetres along the line, starting
        // a little in from a panel's edge, the next panel as the line leaves this one.
        var (panelLong, _, _) = Sides(setup.FloorPanel.Size);
        _floorLength = Math.Max(0.1, panelLong);
        _floorStart = 0.15;
        int points = (int)Math.Ceiling(_floorLength / 0.05) + 1;
        var along = new Vector2[points];
        for (int p = 0; p < points; p++) along[p] = new Vector2(Math.Min(1f, p * 0.05f / (float)_floorLength), 0.37f);
        var panelModes = ItemModes.Body(setup.Floor, setup.FloorPanel, PanelMass(setup.Floor, setup.FloorPanel), along,
                                        setup.Seed + 1);
        _floor = new Modes(panelModes.ConvertAll(m => m with { Loss = m.Loss + (float)EdgeLoss(setup.Floor, setup.FloorPanel, m.Hz) }), _dt);

        _fir = Decimator(64, 20000.0 / (SampleRate * Oversample));
        _ring = new double[_fir.Length];

        // Let down onto the floor's highest point under it, carrying its weight there, to settle onto the rest.
        _track.At(0, _height);
        _z = _height.Max() - Math.Pow(weight / _stiffness, 2.0 / 3.0);
        for (int l = 0; l < lanes; l++)
        {
            _lastDelta[l] = _height[l] - _z;
        }
        Settle();
    }

    /// <summary>A hand pulls it along at <paramref name="metresPerSecond"/>, through the arm's spring.</summary>
    public void Drag(float metresPerSecond)
    {
        _rolling = false;
        _handSpeed = metresPerSecond;
    }

    /// <summary>It rolls along at <paramref name="metresPerSecond"/>: no slip, the floor's bumps under it.</summary>
    public void Roll(float metresPerSecond)
    {
        _rolling = true;
        _rollSpeed = metresPerSecond;
    }

    /// <summary>Where it has got to along the line, metres, and how fast it goes.</summary>
    public (double Along, double Speed) Motion => (_s, _vs);

    /// <summary>Since the last call, each source's RMS pressure at a metre before the output filter, dB re 20 µPa:
    /// the thing's modes, the floor's modes, the thing moving as a whole.</summary>
    public (double Body, double Floor, double Whole) TakeSources()
    {
        double steps = Math.Max(1, _open + _closed);
        static double Db(double sum, double n) => 10 * Math.Log10(Math.Max(1e-30, sum / n) / 4e-10);
        var result = (Db(_heardBody, steps), Db(_heardFloor, steps), Db(_heardJerk, steps));
        _heardBody = _heardFloor = _heardJerk = 0;
        return result;
    }

    /// <summary>Since the last call: the share of steps with nothing between it and the floor, the landings, the
    /// most force across the contact, the highest the thing rose off the floor and the fastest a mode moved.</summary>
    public (double OpenShare, long Landings, double PeakNewtons, double PeakRiseMetres, double PeakModeSpeed) TakeCounts()
    {
        long total = _open + _closed;
        var result = (total == 0 ? 0 : (double)_open / total, _landings, _peakNewtons, _peakRise, _body.PeakSpeed());
        _open = _closed = _landings = 0;
        _peakNewtons = _peakRise = 0;
        return result;
    }

    /// <summary>The pressure a metre away, pascals, one value per output sample.</summary>
    public void Render(Span<float> pascals)
    {
        for (int i = 0; i < pascals.Length; i++)
        {
            double sum = 0;
            for (int k = 0; k < Oversample; k++)
            {
                _ring[_ringAt] = Step();
                _ringAt = (_ringAt + 1) % _ring.Length;
            }
            for (int t = 0; t < _fir.Length; t++) sum += _fir[t] * _ring[(_ringAt + t) % _ring.Length];
            pascals[i] = (float)sum;
        }
    }

    /// <summary>A quarter of a second with nothing heard: the thing is let down onto the floor as a hand lowers it,
    /// every motion held back over five milliseconds (slow enough to let it tip onto its next summit, quick enough
    /// that it does not bounce there), so it comes to rest with its modes bent under its weight, as a thing that has
    /// lain there a while does.</summary>
    private void Settle()
    {
        int steps = SampleRate * Oversample / 4;
        double hold = Math.Exp(-_dt / 0.005);
        for (int i = 0; i < steps; i++)
        {
            Step();
            _vz *= hold;
            _spin *= hold;
            _body.Hold(hold);
            _floor.Hold(hold);
        }
        _body.Quiet();
        _floor.Quiet();
        _lastAcceleration = 0;
        _vz = 0;
        _spin = 0;
        _open = _closed = _landings = 0;
        _peakNewtons = _peakRise = 0;
        _heardBody = _heardFloor = _heardJerk = 0;
    }

    private double Step()
    {
        double dt = _dt;
        // Along the floor.
        if (_rolling)
        {
            _vs = _rollSpeed;
        }
        else
        {
            _handAt += _handSpeed * dt;
            double pull = HandNewtonsPerMetre * (_handAt - _s) + HandNewtonSecondsPerMetre * (_handSpeed - _vs);
            double friction = Friction(Newtons, dt);
            _vs += (pull - friction) / _mass * dt;
        }
        _s += _vs * dt;

        _track.At(_s, _height);
        double floorAlong = (_floorStart + _s) / _floorLength;
        floorAlong -= Math.Floor(floorAlong);
        double floorPoint = floorAlong * (_floor.Points - 1);
        double floorDown = _floor.Displacement(floorPoint);

        double total = 0, torque = 0, lowest = double.PositiveInfinity;
        bool any = false;
        for (int l = 0; l < _across.Length; l++)
        {
            double delta = _height[l] + floorDown - (_z + _across[l] * _tilt + _body.Displacement(l));
            double closing = (delta - _lastDelta[l]) / dt;
            _lastDelta[l] = delta;
            if (-delta < lowest) lowest = -delta;
            if (delta <= 0)
            {
                _touching[l] = false;
                continue;
            }
            if (!_touching[l])
            {
                _touching[l] = true;
                _landings++;
            }
            double force = _stiffness * Math.Pow(delta, 1.5) * (1 + _damping * closing);
            if (force <= 0) continue;
            any = true;
            total += force;
            torque += force * _across[l];
            _body.Load(l, force);
            _floor.Load(floorPoint, -force);
        }
        if (any) _closed++;
        else _open++;
        Newtons = total;
        if (total > _peakNewtons) _peakNewtons = total;
        if (lowest > _peakRise) _peakRise = lowest;

        double acceleration = total / _mass - OpenFPS.Physics.Earth.StandardGravity;
        _vz += acceleration * dt;
        _z += _vz * dt;
        if (_tiltInertia > 0)
        {
            _spin += torque / _tiltInertia * dt;
            _tilt += _spin * dt;
        }
        double jerk = (acceleration - _lastAcceleration) / dt;
        _lastAcceleration = acceleration;

        double body = _body.Advance(), panel = _floor.Advance(), whole = _jerkToPascals * jerk;
        _heardBody += body * body;
        _heardFloor += panel * panel;
        _heardJerk += whole * whole;
        return body + panel + whole;
    }

    /// <summary>The bristle's force along the floor at this load: it bends as the thing creeps, and lets go past the
    /// static friction, relaxing to the kinetic (Canudas de Wit et al. 1995, stepped exactly over the step).</summary>
    private double Friction(double load, double dt)
    {
        if (load <= 0)
        {
            _bristle = 0;
            return 0;
        }
        double v = _vs;
        double stribeck = v / StribeckSpeed;
        double g = _kineticMu + (_staticMu - _kineticMu) * Math.Exp(-stribeck * stribeck);
        double sigma0 = _tangentialPerNewton;
        double settled = Math.Sign(v) * g / sigma0;
        double rate = sigma0 * Math.Abs(v) / g;
        double before = _bristle;
        _bristle = rate * dt < 1e-9 ? _bristle + v * dt : settled + (_bristle - settled) * Math.Exp(-rate * dt);
        double bending = (_bristle - before) / dt;
        // Critically damped bristle: sigma1 = 2 sqrt(sigma0 m / load) per newton of load.
        double sigma1 = 2 * Math.Sqrt(sigma0 * _mass / load);
        return load * (sigma0 * _bristle + sigma1 * bending);
    }

    private static (float, float, float) Sides(Vector3 size)
    {
        float a = MathF.Abs(size.X), b = MathF.Abs(size.Y), c = MathF.Abs(size.Z);
        float longSide = MathF.Max(a, MathF.Max(b, c)), shortSide = MathF.Min(a, MathF.Min(b, c));
        return (longSide, a + b + c - longSide - shortSide, shortSide);
    }

    /// <summary>
    /// What a floor panel loses across its edges, as a loss factor: the floor goes on past the panel, so a bending wave
    /// that reaches an edge walks on instead of coming back. Power leaving a plate of area S across edges of length L
    /// is the loss c_g L / (pi omega S) (Lyon and DeJong, Theory and Application of Statistical Energy Analysis, 1995,
    /// section 11.4, with the whole wave passing), c_g twice the bending wave speed, sqrt(omega) (B / m'')^(1/4).
    /// For a 2 m panel of a 20 cm slab it is near one, and the panel answers a contact as the endless floor does,
    /// without ringing on after it.
    /// </summary>
    private static double EdgeLoss(MaterialProperties floor, ItemShape panel, double hz)
    {
        var (a, b, h) = Sides(panel.Size);
        double e = Math.Max(1e5, floor.YoungsModulusGPa * 1e9), nu = floor.Poisson;
        double bending = e * h * h * h / (12 * (1 - nu * nu)), perArea = Math.Max(1, floor.DensityKgM3) * h;
        double omega = 2 * Math.PI * Math.Max(1, hz);
        double group = 2 * Math.Sqrt(omega) * Math.Pow(bending / perArea, 0.25);
        return group * 2 * (a + b) / (Math.PI * omega * a * b);
    }

    private static float PanelMass(MaterialProperties floor, ItemShape panel)
        => MathF.Max(1f, floor.DensityKgM3) * MathF.Abs(panel.Size.X * panel.Size.Y * panel.Size.Z);

    /// <summary>A windowed-sinc low-pass (Blackman) for taking the steps down to the sample rate.</summary>
    private static double[] Decimator(int taps, double cutoff)
    {
        var h = new double[taps];
        double sum = 0, mid = (taps - 1) / 2.0;
        for (int i = 0; i < taps; i++)
        {
            double x = i - mid;
            double sinc = x == 0 ? 2 * cutoff : Math.Sin(2 * Math.PI * cutoff * x) / (Math.PI * x);
            double w = 0.42 - 0.5 * Math.Cos(2 * Math.PI * i / (taps - 1)) + 0.08 * Math.Cos(4 * Math.PI * i / (taps - 1));
            h[i] = sinc * w;
            sum += h[i];
        }
        for (int i = 0; i < taps; i++) h[i] /= sum;
        return h;
    }

    /// <summary>
    /// A body's modes, each a damped oscillator stepped exactly under the step's force held constant (its motion about
    /// where that force would hold it is a decaying rotation), so a mode under a steady load stands still where the
    /// load bends it and radiates nothing; heard from its velocity: a mode whose surface moves at v radiates
    /// rho c sigma S v^2, which at a metre over a sphere is rho c v sqrt(sigma S / 4 pi).
    /// </summary>
    private sealed class Modes
    {
        private readonly int _n;
        private readonly double[] _q, _v, _f, _a11, _a12, _a21, _a22, _compliance, _radiation;
        private readonly float[][] _shape;

        public int Points { get; }

        public Modes(List<ItemModes.BodyMode> modes, double dt)
        {
            _n = modes.Count;
            _q = new double[_n];
            _v = new double[_n];
            _f = new double[_n];
            _a11 = new double[_n];
            _a12 = new double[_n];
            _a21 = new double[_n];
            _a22 = new double[_n];
            _compliance = new double[_n];
            _radiation = new double[_n];
            _shape = new float[_n][];
            Points = _n > 0 ? modes[0].Shape.Length : 1;
            for (int k = 0; k < _n; k++)
            {
                var m = modes[k];
                double w = 2 * Math.PI * m.Hz, zeta = Math.Min(0.5, m.Loss / 2);
                double wd = w * Math.Sqrt(1 - zeta * zeta), decay = Math.Exp(-zeta * w * dt);
                double c = Math.Cos(wd * dt), s = Math.Sin(wd * dt);
                _a11[k] = decay * (c + zeta * w / wd * s);
                _a12[k] = decay * s / wd;
                _a21[k] = -decay * w * w / wd * s;
                _a22[k] = decay * (c - zeta * w / wd * s);
                _compliance[k] = 1 / (m.ModalMass * w * w);
                _radiation[k] = AirDensity * AirSpeed * Math.Sqrt(m.RadiatingArea / (4 * Math.PI));
                _shape[k] = m.Shape;
            }
        }

        /// <summary>The surface's movement at a point (a fractional index into the points), metres, up positive.</summary>
        public double Displacement(double point)
        {
            double sum = 0;
            for (int k = 0; k < _n; k++) sum += Shape(k, point) * _q[k];
            return sum;
        }

        /// <summary>A force at a point for this step, added to what the other points take.</summary>
        public void Load(double point, double newtons)
        {
            for (int k = 0; k < _n; k++) _f[k] += Shape(k, point) * newtons;
        }

        /// <summary>One step on under the step's forces; returns the pressure the modes radiate.</summary>
        public double Advance()
        {
            double heard = 0;
            for (int k = 0; k < _n; k++)
            {
                double held = _f[k] * _compliance[k];
                double q = _q[k] - held, v = _v[k];
                _q[k] = held + _a11[k] * q + _a12[k] * v;
                _v[k] = _a21[k] * q + _a22[k] * v;
                _f[k] = 0;
                heard += _radiation[k] * _v[k];
            }
            return heard;
        }

        /// <summary>The fastest any mode's surface moves now, m/s.</summary>
        public double PeakSpeed()
        {
            double peak = 0;
            for (int k = 0; k < _n; k++) peak = Math.Max(peak, Math.Abs(_v[k]));
            return peak;
        }

        /// <summary>Every mode's speed scaled by <paramref name="share"/>, for letting a thing down.</summary>
        public void Hold(double share)
        {
            for (int k = 0; k < _n; k++) _v[k] *= share;
        }

        /// <summary>Every mode still, where it hangs under the load: the settling is not heard.</summary>
        public void Quiet() => Array.Clear(_v);

        private double Shape(int k, double point)
        {
            var shape = _shape[k];
            if (shape.Length == 1) return shape[0];
            int i = Math.Clamp((int)point, 0, shape.Length - 2);
            double t = Math.Clamp(point - i, 0, 1);
            return shape[i] + (shape[i + 1] - shape[i]) * t;
        }
    }
}
