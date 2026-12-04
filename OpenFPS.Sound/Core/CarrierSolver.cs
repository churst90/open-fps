using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;

namespace OpenFPS.Sound.Core;

/// <summary>
/// A thing on wheels pushed along a floor, worked out sample by sample (docs/CONTACT_IN_TIME.md sections 11 and 12):
/// a frame standing on several wheels, each wheel rolling over its own line of the floor, and what rides in its
/// basket resting on the wire. It is <see cref="ContactSolver"/>'s rolling contact several times over, under one body:
/// every contact is Hertz's with Lankarani and Nikravesh's damping, every body's modes are stepped exactly, and nothing
/// is a recorded or averaged sound.
///
/// The frame moves up and down, pitches and rolls as one rigid body, and bends in its modes: the chassis as the
/// free-free tube it is, carrying the rest of the cart; the basket's floor as a grid of wires welded at the
/// chassis. A wire grid is not a plate to the air: the air goes through it, and each wire radiates as the line dipole
/// it is (Fahy, Sound and Structural Vibration, 2nd ed., section 4.5), so the floor's modes are heard through the
/// wires' surface and their dipole's efficiency, not a panel's. The welds add the few thousandths Cremer and Heckl give
/// for built-up structures' joints (<see cref="JointLoss"/>).
///
/// Each wheel hangs from the frame on its swivel, which has play: the frame's weight closes it from above, and when a
/// bump throws the frame up faster than the wheel, the wheel drops through the play until the fork catches it, and
/// knocks back as the frame lands. The tread meets the floor as ContactSolver's roll does, with the tread's modulus and
/// the wheel's radius, over the floor's own profile and its joints, and the floor's modes at the point it stands. A
/// thing in the basket rests on the wire under its weight, on a Hertz contact with the wire's radius, and hops when
/// the frame drops away faster than it can follow.
/// </summary>
public sealed class CarrierSolver
{
    public const int Oversample = ContactSolver.Oversample;
    public const int SampleRate = ContactSolver.SampleRate;

    /// <summary>What a welded frame's joints take, as a loss factor: a few thousandths, the range Cremer and Heckl
    /// give for built-up structures (Structure-Borne Sound, as StruckModes' resting support takes it).</summary>
    public const float JointLoss = 0.005f;

    /// <summary>The radius of the balls in a castor's swivel race, metres (estimate: a 5 mm ball).</summary>
    public const float SwivelBallRadius = 0.0025f;

    /// <summary>Something in the basket: what it is, where it stands on the basket's floor (along forward of the
    /// frame's middle, across to its left, metres) and the shape its modes come from.</summary>
    public readonly record struct Rider(string Name, string Material, float MassKg, ItemShape Shape, float Along, float Across);

    /// <summary>What sets a carrier going.</summary>
    public readonly record struct Setup(PushedBuild Build, FloorBuild Floor, Rider[] Riders, int Seed);

    private static readonly float AirDensity = Air.Reference.Density;
    private const float AirSpeed = AcousticConstants.SpeedOfSound;
    private const double Gravity = OpenFPS.Physics.Earth.StandardGravity;

    private readonly double _dt = 1.0 / (SampleRate * Oversample);
    private readonly double[] _fir, _ring;
    private int _ringAt;

    // The frame: its height, pitch (nose up positive) and roll (left side up positive), their rates, and its modes at
    // each wheel's mount and each rider's place, the wheels first.
    private readonly double _frameMass, _pitchInertia, _rollInertia, _frameJerkToPascals;
    private double _z, _vz, _pitch, _pitchRate, _roll, _rollRate, _lastFrameAcceleration;
    private readonly float[] _pointAlong, _pointAcross;
    private readonly ModalBody _frame;
    private readonly double[] _pointHeight, _pointYield;

    private readonly Wheel[] _wheels;
    private readonly Passenger[] _riders;
    private readonly ModalBody _floor;
    private readonly double _floorStart, _floorLength;
    private readonly int _floorPoints;

    private double _s, _speed;
    private long _steps, _knocks, _hops;
    private double _heardFrame, _heardWheels, _heardRiders, _heardFloor, _heardWhole;
    private double _peakNewtons;

    private sealed class Wheel
    {
        public required Caster Part;
        public required ProfileTrack Track;
        public required float[] Lanes;
        public required double[] Height, LastDelta;
        public required bool[] Touching;
        public required ModalBody Modes;
        public required double Mass, Stiffness, Damping, JointStiffness, JointDamping, JerkToPascals;
        public required int FloorLine;
        public double W, Vw, LastJoint, LastAcceleration, Load;
        public bool Hanging;
    }

    private sealed class Passenger
    {
        public required Rider Part;
        public required ModalBody Modes;
        public required double Mass, Stiffness, Damping, JerkToPascals, Yield;
        public double R, Vr, LastDelta, LastAcceleration;
        public bool Touching = true;
    }

    public CarrierSolver(Setup setup, double x0, double y0, double heading)
    {
        var build = setup.Build;
        var frameMaterial = AcousticRegistry.GetProperties(build.Frame);
        var deck = setup.Floor.Deck;
        int n = build.Casters.Length;
        var riders = setup.Riders ?? Array.Empty<Rider>();

        double casterKg = build.Casters.Sum(c => (double)c.WheelKg + c.ForkKg);
        _frameMass = Math.Max(0.5, build.MassKg - casterKg);
        // Pitching and rolling as a box of the cart's length, width and height (its mass is spread through it).
        _pitchInertia = _frameMass * (build.LengthMetres * build.LengthMetres + build.HeightMetres * build.HeightMetres) / 12.0;
        _rollInertia = _frameMass * (build.WidthMetres * build.WidthMetres + build.HeightMetres * build.HeightMetres) / 12.0;
        _frameJerkToPascals = JerkToPascals(_frameMass / Math.Max(1f, frameMaterial.DensityKgM3));

        _pointAlong = new float[n + riders.Length];
        _pointAcross = new float[n + riders.Length];
        for (int i = 0; i < n; i++)
        {
            _pointAlong[i] = build.Casters[i].Along;
            _pointAcross[i] = build.Casters[i].Across;
        }
        for (int j = 0; j < riders.Length; j++)
        {
            _pointAlong[n + j] = riders[j].Along;
            _pointAcross[n + j] = riders[j].Across;
        }
        _pointHeight = new double[_pointAlong.Length];
        var frameModes = FrameModes(build, frameMaterial, _frameMass, _pointAlong, _pointAcross, n, setup.Seed);
        _frame = new ModalBody(frameModes, _dt, kicked: true);
        _pointYield = new double[_pointAlong.Length];
        for (int p = 0; p < _pointYield.Length; p++)
            _pointYield[p] = 1 / _frameMass + _pointAlong[p] * _pointAlong[p] / _pitchInertia
                             + _pointAcross[p] * _pointAcross[p] / _rollInertia + _frame.InverseMass(p);

        // The floor's modes along each line a wheel runs on: the same modes, their shapes at that line's place across.
        var lines = build.Casters.Select(c => c.Across).Distinct().OrderBy(a => a).ToArray();
        _floorLength = Math.Max(0.1, setup.Floor.Length);
        _floorStart = 0.15;
        _floorPoints = (int)Math.Ceiling(_floorLength / 0.05) + 1;
        var along = new float[_floorPoints];
        for (int p = 0; p < _floorPoints; p++) along[p] = Math.Min(1f, p * 0.05f / (float)_floorLength);
        List<ItemModes.BodyMode>? floorModes = null;
        foreach (float line in lines)
        {
            float across = Math.Clamp(setup.Floor.ContactAcross + line / Math.Max(0.1f, setup.Floor.Width), 0.02f, 0.98f);
            var modes = setup.Floor.Modes(along, across, setup.Seed + 1);
            if (floorModes is null)
            {
                floorModes = modes;
                continue;
            }
            for (int k = 0; k < floorModes.Count && k < modes.Count; k++)
                floorModes[k] = floorModes[k] with { Shape = floorModes[k].Shape.Concat(modes[k].Shape).ToArray() };
        }
        _floor = new ModalBody(floorModes ?? new List<ItemModes.BodyMode>(), _dt, kicked: true);

        _wheels = new Wheel[n];
        double cos = Math.Cos(heading), sin = Math.Sin(heading);
        for (int i = 0; i < n; i++)
        {
            var c = build.Casters[i];
            var tread = AcousticRegistry.GetProperties(c.Tread);
            var hub = AcousticRegistry.GetProperties(c.Hub);
            var profile = new SurfaceProfile(setup.Floor, tread, setup.Seed);
            int lanes = Math.Clamp((int)Math.Ceiling(c.TreadWidthMetres / profile.CutoffMetres), 1, 16);
            var across = new float[lanes];
            var touch = new Vector2[lanes];
            for (int l = 0; l < lanes; l++)
            {
                float f = (l + 0.5f) / lanes;
                across[l] = (f - 0.5f) * c.TreadWidthMetres;
                touch[l] = new Vector2(f, 0.5f);
            }
            float radius = c.DiameterMetres / 2f;
            var track = new ProfileTrack(profile, x0 + c.Along * cos - c.Across * sin, y0 + c.Along * sin + c.Across * cos,
                                         heading, across, radius, 0f);
            double summit = 1 / Math.Max(1e-3, profile.CurvatureRms);
            double contactRadius = 1 / (1 / radius + 1 / summit);
            var wheelShape = new ItemShape(ItemShapeKind.Block, new Vector3(c.DiameterMetres, c.DiameterMetres, c.TreadWidthMetres));
            var modes = ItemModes.Body(hub, wheelShape, c.WheelKg, touch, setup.Seed + 7 * i + 3);
            // The hub rings into its own tread as a resting thing rings into its floor (ItemModes.SupportLoss).
            for (int k = 0; k < modes.Count; k++)
                modes[k] = modes[k] with { Loss = modes[k].Loss + ItemModes.SupportLoss(hub, tread, modes[k].Hz) };
            _wheels[i] = new Wheel
            {
                Part = c,
                Track = track,
                Lanes = across,
                Height = new double[lanes],
                LastDelta = new double[lanes],
                Touching = new bool[lanes],
                Modes = new ModalBody(modes, _dt, kicked: true),
                Mass = Math.Max(0.01, c.WheelKg + c.ForkKg),
                Stiffness = Hertz(tread, deck, contactRadius),
                Damping = Damping(tread, deck),
                JointStiffness = Hertz(frameMaterial, frameMaterial, SwivelBallRadius),
                JointDamping = Damping(frameMaterial, frameMaterial),
                JerkToPascals = JerkToPascals(c.WheelKg / Math.Max(1f, hub.DensityKgM3)),
                FloorLine = Array.IndexOf(lines, c.Across),
            };
        }

        float wireRadius = MathF.Max(1e-4f, build.WireDiameterMetres / 2f);
        _riders = new Passenger[riders.Length];
        for (int j = 0; j < riders.Length; j++)
        {
            var r = riders[j];
            var material = AcousticRegistry.GetProperties(r.Material);
            var modes = ItemModes.Body(material, r.Shape, r.MassKg, new[] { new Vector2(0.3f, 0.5f) }, setup.Seed + 11 * j + 5);
            for (int k = 0; k < modes.Count; k++)
                modes[k] = modes[k] with { Loss = modes[k].Loss + ItemModes.SupportLoss(material, frameMaterial, modes[k].Hz) };
            var body = new ModalBody(modes, _dt, kicked: true);
            double mass = Math.Max(0.01, r.MassKg);
            _riders[j] = new Passenger
            {
                Part = r,
                Modes = body,
                Mass = mass,
                Yield = 1 / mass + body.InverseMass(0),
                Stiffness = Hertz(material, frameMaterial, wireRadius),
                Damping = Damping(material, frameMaterial),
                JerkToPascals = JerkToPascals(r.MassKg / Math.Max(1f, material.DensityKgM3)),
            };
        }

        _fir = ContactSolver.Decimator(64, 20000.0 / (SampleRate * Oversample));
        _ring = new double[_fir.Length];
        LetDown();
    }

    /// <summary>It is pushed along at <paramref name="metresPerSecond"/>, its wheels rolling without slip.</summary>
    public void Push(float metresPerSecond) => _speed = metresPerSecond;

    /// <summary>How far it has gone, metres.</summary>
    public double Along => _s;

    /// <summary>Since the last call, each source's RMS pressure at a metre, dB re 20 µPa: the frame's modes, the
    /// wheels', the riders', the floor's, and every body moving as a whole.</summary>
    public (double Frame, double Wheels, double Riders, double Floor, double Whole) TakeSources()
    {
        double steps = Math.Max(1, _steps);
        static double Db(double sum, double n) => 10 * Math.Log10(Math.Max(1e-30, sum / n) / 4e-10);
        var result = (Db(_heardFrame, steps), Db(_heardWheels, steps), Db(_heardRiders, steps), Db(_heardFloor, steps), Db(_heardWhole, steps));
        _heardFrame = _heardWheels = _heardRiders = _heardFloor = _heardWhole = 0;
        _steps = 0;
        return result;
    }

    /// <summary>Since the last call: the swivels' knocks (a wheel's play closing again from below), the riders'
    /// landings, and the most force on any one wheel, newtons.</summary>
    public (long Knocks, long Hops, double PeakNewtons) TakeCounts()
    {
        var result = (_knocks, _hops, _peakNewtons);
        _knocks = _hops = 0;
        _peakNewtons = 0;
        return result;
    }

    /// <summary>The frame's mass without the castors' moving parts, kg, and its modes at the wheels and riders.</summary>
    internal (double Mass, List<ItemModes.BodyMode> Modes) Frame(Setup setup)
        => (_frameMass, FrameModes(setup.Build, AcousticRegistry.GetProperties(setup.Build.Frame), _frameMass,
                                   _pointAlong, _pointAcross, _wheels.Length, setup.Seed));

    /// <summary>What each wheel carries now, newtons.</summary>
    public double[] Loads => _wheels.Select(w => w.Load).ToArray();

    /// <summary>The pressure a metre away, pascals, one value per output sample.</summary>
    public void Render(Span<float> pascals)
    {
        for (int i = 0; i < pascals.Length; i++)
        {
            for (int k = 0; k < Oversample; k++)
            {
                _ring[_ringAt] = Step();
                _ringAt = (_ringAt + 1) % _ring.Length;
            }
            double sum = 0;
            for (int t = 0; t < _fir.Length; t++) sum += _fir[t] * _ring[(_ringAt + t) % _ring.Length];
            pascals[i] = (float)sum;
        }
    }

    /// <summary>
    /// The frame's modes: the chassis as two free-free tubes (ItemModes' beam) carrying the rest of the cart, so each
    /// mode's note falls by the root of the mass it carries over its own; the basket's floor as a grid of wires,
    /// simply supported on the chassis: a plate whose bending stiffness is one wire's E I per pitch and whose mass is
    /// both ways' wire (Leissa, Vibration of Plates, chapter 4; Timoshenko and Woinowsky-Krieger on gridworks), its
    /// shape zero at the wheels, which stand on the chassis.
    /// </summary>
    internal static List<ItemModes.BodyMode> FrameModes(PushedBuild build, MaterialProperties steel, double frameMass,
                                                       float[] along, float[] across, int wheels, int seed)
    {
        int points = along.Length;
        var modes = new List<ItemModes.BodyMode>();
        float rho = MathF.Max(1f, steel.DensityKgM3), e = steel.YoungsModulusGPa * 1e9f;
        float floorKg = build.BasketFloorKg(rho);

        float length = MathF.Max(0.1f, build.ChassisLengthMetres), ro = build.ChassisDiameterMetres / 2f;
        float ri = MathF.Max(0f, ro - build.ChassisWallMetres);
        float tubeKg = rho * MathF.PI * (ro * ro - ri * ri) * length;
        var at = new Vector2[points];
        for (int p = 0; p < points; p++) at[p] = new Vector2(Math.Clamp(along[p] / length + 0.5f, 0f, 1f), 0.5f);
        var tube = new ItemShape(ItemShapeKind.Tube, new Vector3(length, build.ChassisDiameterMetres, build.ChassisDiameterMetres),
                                 build.ChassisWallMetres);
        float carried = MathF.Max(2f * tubeKg, (float)frameMass - floorKg);
        float lower = MathF.Sqrt(2f * tubeKg / carried);
        foreach (var m in ItemModes.Body(steel, tube, tubeKg, at, seed + 2))
        {
            float hz = m.Hz * lower;
            if (hz < PanelAcoustics.MinimumRingHz) continue;
            float area = 2f * m.RadiatingArea;
            float air = AirDensity * AirSpeed * area / (MathF.Tau * hz * carried);
            modes.Add(new ItemModes.BodyMode(hz, carried, steel.LossAt(hz) + JointLoss + air, air, area, m.Shape));
        }

        float a = MathF.Max(0.1f, build.BasketLengthMetres), b = MathF.Max(0.1f, build.BasketWidthMetres);
        float d = build.WireDiameterMetres, pitch = MathF.Max(1e-3f, build.WirePitchMetres);
        float stiffness = e * MathF.PI * d * d * d * d / 64f / pitch;
        float perArea = floorKg / (a * b);
        float wireArea = a * b * 2f / pitch * d;
        var grid = new List<ItemModes.BodyMode>();
        for (int i = 1; i <= 6; i++)
        for (int k = 1; k <= 6; k++)
        {
            double hz = Math.PI / 2 * (i * i / (a * a) + k * k / (b * b)) * Math.Sqrt(stiffness / perArea);
            if (hz < PanelAcoustics.MinimumRingHz || hz > ItemModes.MaxHz) continue;
            var shape = new float[points];
            for (int p = wheels; p < points; p++)
            {
                double x = Math.Clamp(along[p] / a + 0.5, 0, 1), y = Math.Clamp(across[p] / b + 0.5, 0, 1);
                shape[p] = (float)(2 * Math.Sin(i * Math.PI * x) * Math.Sin(k * Math.PI * y));
            }
            float sigma = ItemModes.Dipole((float)hz, d / 2f);
            float air = AirDensity * AirSpeed * sigma * wireArea / (MathF.Tau * (float)hz * floorKg);
            grid.Add(new ItemModes.BodyMode((float)hz, floorKg, steel.LossAt((float)hz) + JointLoss + air, air, sigma * wireArea, shape));
        }
        grid.Sort((x, y) => x.Hz.CompareTo(y.Hz));
        modes.AddRange(grid.Take(ItemModes.MaxModes));
        modes.Sort((x, y) => x.Hz.CompareTo(y.Hz));
        return modes;
    }

    /// <summary>Hertz's k = 4/3 E* sqrt(R) for two materials meeting at radius <paramref name="radius"/>
    /// (Johnson, Contact Mechanics, 1985, section 4.2).</summary>
    private static double Hertz(MaterialProperties a, MaterialProperties b, double radius)
    {
        double e1 = Math.Max(1e5, a.AcrossGrainGPa * 1e9), e2 = Math.Max(1e5, b.AcrossGrainGPa * 1e9);
        double eStar = 1 / ((1 - a.Poisson * a.Poisson) / e1 + (1 - b.Poisson * b.Poisson) / e2);
        return 4.0 / 3.0 * eStar * Math.Sqrt(Math.Max(1e-6, radius));
    }

    /// <summary>Lankarani and Nikravesh's a = 3 (1 - e^2) / 4 v at the table's restitution, as ContactSolver's.</summary>
    private static double Damping(MaterialProperties a, MaterialProperties b)
    {
        float e = MathF.Min(a.Restitution ?? 0.1f, b.Restitution ?? 0.1f);
        return 3 * (1 - e * e) / (4 * ContactSolver.RestitutionSpeed);
    }

    /// <summary>A body accelerating as a whole is a compact dipole, as ContactSolver's.</summary>
    private static double JerkToPascals(double volume)
        => AirDensity * 1.5 * volume / (4 * Math.PI * AirSpeed) / Math.Sqrt(3);

    /// <summary>
    /// Hertz's force with its damping taken at the closing speed the step leaves rather than the one it found: the
    /// force F = k d^1.5 (1 + a v) slows the closing by F dt over the two sides' inverse mass, so solved for that
    /// speed it is k d^1.5 (1 + a v) / (1 + k d^1.5 a dt / m). A light mode under a stiff contact (a tin's ring
    /// modes put two grams at its side) otherwise takes a damping force that overshoots in one step and grows.
    /// </summary>
    private double Force(double stiffness, double damping, double delta, double closing, double inverseMass)
    {
        if (delta <= 0) return 0;
        double spring = stiffness * Math.Pow(delta, 1.5);
        return Math.Max(0, spring * (1 + damping * closing) / (1 + spring * damping * _dt * inverseMass));
    }

    /// <summary>Each frame point's height: the rigid frame and its modes.</summary>
    private void FramePoints()
    {
        for (int p = 0; p < _pointHeight.Length; p++)
            _pointHeight[p] = _z + _pointAlong[p] * _pitch + _pointAcross[p] * _roll + _frame.Displacement(p);
    }

    private double FloorPoint(Wheel wheel)
    {
        double f = (_floorStart + _s + wheel.Part.Along) / _floorLength;
        f -= Math.Floor(f);
        return wheel.FloorLine * _floorPoints + f * (_floorPoints - 1);
    }

    /// <summary>Set down on the floor as a hand lowers it, as ContactSolver's Settle: every motion held back over five
    /// milliseconds in four rounds of a sixteenth of a second, the modes stilled where their load holds them.</summary>
    private void LetDown()
    {
        double weight = (_frameMass + _wheels.Sum(w => w.Mass) + _riders.Sum(r => r.Mass)) * Gravity;
        double share = weight / Math.Max(1, _wheels.Length);
        // Four wheels on a floor that is not flat do not lie in one plane: the frame takes the plane nearest them
        // (least squares in height, pitch and roll), each wheel hangs from it on its closed swivel, and the soft
        // tread takes what is left, so the first step meets no steel overlapping by a millimetre.
        int n = _wheels.Length;
        var target = new double[n];
        for (int i = 0; i < n; i++)
        {
            var w = _wheels[i];
            w.Track.At(0, w.Height);
            double floorDown = _floor.Displacement(FloorPoint(w));
            target[i] = w.Height.Max() + floorDown - Math.Pow(share / w.Stiffness, 2.0 / 3.0)
                        - Math.Pow(share / w.JointStiffness, 2.0 / 3.0);
        }
        (_z, _pitch, _roll) = Plane(target);
        FramePoints();
        for (int i = 0; i < n; i++)
            _wheels[i].W = _pointHeight[i] + Math.Pow(share / _wheels[i].JointStiffness, 2.0 / 3.0);
        FramePoints();
        Seat();
        Rebase();

        double hold = Math.Exp(-_dt / 0.005);
        int steps = SampleRate * Oversample / 16;
        for (int round = 0; round < 4; round++)
        {
            for (int i = 0; i < steps; i++)
            {
                Step();
                _vz *= hold;
                _pitchRate *= hold;
                _rollRate *= hold;
                _frame.Hold(hold);
                _floor.Hold(hold);
                foreach (var w in _wheels)
                {
                    w.Vw *= hold;
                    w.Modes.Hold(hold);
                }
                foreach (var r in _riders)
                {
                    r.Vr *= hold;
                    r.Modes.Hold(hold);
                }
            }
            _frame.Quiet();
            _floor.Quiet();
            _vz = _pitchRate = _rollRate = 0;
            foreach (var w in _wheels)
            {
                w.Modes.Quiet();
                w.Vw = 0;
            }
            Seat();
            Rebase();
        }
        _steps = _knocks = _hops = 0;
        _peakNewtons = 0;
        _heardFrame = _heardWheels = _heardRiders = _heardFloor = _heardWhole = 0;
    }

    /// <summary>Each rider set still on the wire where it stands now, its modes bent by its weight and its contact
    /// closed by just as much as carries it, so a rider that was in the air when a round of letting down ended does
    /// not land from where its modes were left.</summary>
    private void Seat()
    {
        FramePoints();
        for (int j = 0; j < _riders.Length; j++)
        {
            var r = _riders[j];
            double weight = r.Mass * Gravity;
            r.Modes.Rest(0, weight);
            r.R = _pointHeight[_wheels.Length + j] - r.Modes.Displacement(0) - Math.Pow(weight / r.Stiffness, 2.0 / 3.0);
            r.Vr = 0;
            r.Touching = true;
        }
    }

    /// <summary>The plane z + along pitch + across roll nearest the wheels' heights, by least squares.</summary>
    private (double Z, double Pitch, double Roll) Plane(double[] heights)
    {
        var m = new double[3, 4];
        for (int i = 0; i < heights.Length; i++)
        {
            double[] row = { 1, _pointAlong[i], _pointAcross[i] };
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++) m[r, c] += row[r] * row[c];
                m[r, 3] += row[r] * heights[i];
            }
        }
        for (int p = 0; p < 3; p++)
        {
            if (Math.Abs(m[p, p]) < 1e-12) return (heights.Average(), 0, 0);
            for (int r = 0; r < 3; r++)
            {
                if (r == p) continue;
                double f = m[r, p] / m[p, p];
                for (int c = p; c < 4; c++) m[r, c] -= f * m[p, c];
            }
        }
        return (m[0, 3] / m[0, 0], m[1, 3] / m[1, 1], m[2, 3] / m[2, 2]);
    }

    /// <summary>Every contact's last overlap taken from where things are now, so stilling them is not heard as a
    /// blow on the next step; and every body's last acceleration as its weight held.</summary>
    private void Rebase()
    {
        FramePoints();
        for (int i = 0; i < _wheels.Length; i++)
        {
            var w = _wheels[i];
            w.Track.At(_s, w.Height);
            double floorDown = _floor.Displacement(FloorPoint(w));
            for (int l = 0; l < w.Lanes.Length; l++)
                w.LastDelta[l] = w.Height[l] + floorDown - (w.W + w.Modes.Displacement(l));
            double joint = w.W - _pointHeight[i];
            w.LastJoint = joint;
            w.LastAcceleration = 0;
        }
        for (int j = 0; j < _riders.Length; j++)
        {
            var r = _riders[j];
            r.LastDelta = _pointHeight[_wheels.Length + j] - (r.R + r.Modes.Displacement(0));
            r.LastAcceleration = 0;
        }
        _lastFrameAcceleration = 0;
    }

    private double Step()
    {
        double dt = _dt;
        _s += _speed * dt;
        FramePoints();

        double lift = 0, pitchTorque = 0, rollTorque = 0;
        double whole = 0, wheelsHeard = 0;
        int n = _wheels.Length;
        for (int i = 0; i < n; i++)
        {
            var w = _wheels[i];
            w.Track.At(_s, w.Height);
            double floorPoint = FloorPoint(w);
            double floorDown = _floor.Displacement(floorPoint);
            double floorYield = 1 / w.Mass + _floor.InverseMass(floorPoint);
            double tread = 0;
            for (int l = 0; l < w.Lanes.Length; l++)
            {
                double delta = w.Height[l] + floorDown - (w.W + w.Modes.Displacement(l));
                double closing = (delta - w.LastDelta[l]) / dt;
                w.LastDelta[l] = delta;
                if (delta <= 0)
                {
                    w.Touching[l] = false;
                    continue;
                }
                w.Touching[l] = true;
                double force = Force(w.Stiffness, w.Damping, delta, closing, floorYield + w.Modes.InverseMass(l));
                if (force <= 0) continue;
                tread += force;
                w.Modes.Load(l, force);
                _floor.Load(floorPoint, -force);
            }
            w.Load = tread;
            if (tread > _peakNewtons) _peakNewtons = tread;

            // The swivel: the frame's weight closes it from above; past the play the fork catches the wheel below.
            double joint = w.W - _pointHeight[i];
            double jointRate = (joint - w.LastJoint) / dt;
            w.LastJoint = joint;
            double held;
            if (joint > 0)
            {
                held = Force(w.JointStiffness, w.JointDamping, joint, jointRate, 1 / w.Mass + _pointYield[i]);
                if (w.Hanging)
                {
                    w.Hanging = false;
                    _knocks++;
                }
            }
            else
            {
                double below = -joint - w.Part.PlayMetres;
                held = -Force(w.JointStiffness, w.JointDamping, below, -jointRate, 1 / w.Mass + _pointYield[i]);
                if (held < 0 || -joint > 0.5 * w.Part.PlayMetres) w.Hanging = true;
            }
            lift += held;
            pitchTorque += held * w.Part.Along;
            rollTorque += held * w.Part.Across;
            _frame.Load(i, held);

            double acceleration = (tread - held) / w.Mass - Gravity;
            w.Vw += acceleration * dt;
            w.W += w.Vw * dt;
            double jerk = (acceleration - w.LastAcceleration) / dt;
            w.LastAcceleration = acceleration;
            whole += w.JerkToPascals * jerk;
            wheelsHeard += w.Modes.Advance();
        }

        double ridersHeard = 0;
        for (int j = 0; j < _riders.Length; j++)
        {
            var r = _riders[j];
            int p = n + j;
            double delta = _pointHeight[p] - (r.R + r.Modes.Displacement(0));
            double closing = (delta - r.LastDelta) / dt;
            r.LastDelta = delta;
            double force = 0;
            if (delta > 0)
            {
                if (!r.Touching)
                {
                    r.Touching = true;
                    _hops++;
                }
                force = Force(r.Stiffness, r.Damping, delta, closing, r.Yield + _pointYield[p]);
            }
            else
            {
                r.Touching = false;
            }
            r.Modes.Load(0, force);
            _frame.Load(p, -force);
            lift -= force;
            pitchTorque -= force * r.Part.Along;
            rollTorque -= force * r.Part.Across;

            double acceleration = force / r.Mass - Gravity;
            r.Vr += acceleration * dt;
            r.R += r.Vr * dt;
            double jerk = (acceleration - r.LastAcceleration) / dt;
            r.LastAcceleration = acceleration;
            whole += r.JerkToPascals * jerk;
            ridersHeard += r.Modes.Advance();
        }

        double frameAcceleration = lift / _frameMass - Gravity;
        _vz += frameAcceleration * dt;
        _z += _vz * dt;
        _pitchRate += pitchTorque / _pitchInertia * dt;
        _pitch += _pitchRate * dt;
        _rollRate += rollTorque / _rollInertia * dt;
        _roll += _rollRate * dt;
        double frameJerk = (frameAcceleration - _lastFrameAcceleration) / dt;
        _lastFrameAcceleration = frameAcceleration;
        whole += _frameJerkToPascals * frameJerk;

        double frameHeard = _frame.Advance(), floorHeard = _floor.Advance();
        _heardFrame += frameHeard * frameHeard;
        _heardWheels += wheelsHeard * wheelsHeard;
        _heardRiders += ridersHeard * ridersHeard;
        _heardFloor += floorHeard * floorHeard;
        _heardWhole += whole * whole;
        _steps++;
        return frameHeard + wheelsHeard + ridersHeard + floorHeard + whole;
    }
}
