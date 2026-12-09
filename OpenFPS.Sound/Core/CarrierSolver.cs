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
///
/// Some panels hang loose (section 13): a gate in its hinge loops, a flap lying on it, a tray in its brackets. Each
/// knocks on its seats as a thing in the basket does, wire on wire, and rings in all of its own wire grid's modes up to
/// where a bending wave is a pitch long: past a few kilohertz they overlap, and the knock is the rattle a cart is.
/// </summary>
public sealed class CarrierSolver
{
    public const int Oversample = ContactSolver.Oversample;
    public const int SampleRate = ContactSolver.SampleRate;

    /// <summary>What a welded frame's joints take, as a loss factor: a few thousandths, the range Cremer and Heckl
    /// give for built-up structures (Structure-Borne Sound, as StruckModes' resting support takes it).</summary>
    public const float JointLoss = 0.005f;

    /// <summary>The bending wave's transmission across a right-angle junction of two equal plates, averaged over the
    /// angles it arrives at: about 0.2 (Craik, Sound Transmission through Buildings using SEA; Wilson, Liverpool
    /// thesis 2014, chapter 3). A plate fixed along its edges to a frame loses its energy into the frame at this rate
    /// (<see cref="EdgeLoss"/>).</summary>
    public const float EdgeTransmission = 0.2f;

    /// <summary>The radius of the balls in a castor's swivel race, metres (estimate: a 5 mm ball).</summary>
    public const float SwivelBallRadius = 0.0025f;

    /// <summary>The swivel race's diameter and how far its top stands over the wheel's, metres (estimates for a
    /// 125 mm shop-cart castor: an 80 mm top plate, the castor 160 mm tall). The race's play tilts the kingpin by the
    /// play over the race's diameter, so at the floor the wheel can move sideways by the play times the castor's height
    /// over the race: about 0.4 mm on a new castor.</summary>
    public const float SwivelRaceMetres = 0.08f, SwivelHeadMetres = 0.035f;

    /// <summary>A thrust ball race's friction coefficient, its torque over the load times the race's radius: 0.0013
    /// (SKF, General Catalogue, "Friction": thrust ball bearings).</summary>
    public const float SwivelRaceFriction = 0.0013f;

    /// <summary>A castor tyre's rubber thickness over its hub, metres (estimate: 10 mm on a 125 mm wheel). The tread
    /// shears across its width over this depth, which sets its sideways stiffness along the patch.</summary>
    public const float TyreDepthMetres = 0.01f;

    /// <summary>A castor fork's legs, metres (estimates for a pressed-steel fork on a 125 mm wheel): each 100 mm long,
    /// 25 mm wide and 3 mm thick, bent sideways through their thickness when the wheel is pushed across.</summary>
    public const float ForkLegLength = 0.1f, ForkLegWidth = 0.025f, ForkLegThickness = 0.003f;

    /// <summary>How many of a fixed plate's lowest modes are kept: past the first few dozen a plate's ring is a wash the
    /// frame's own modes already fill.</summary>
    private const int MostPlateModes = 48;

    /// <summary>How many bristles the tread's patch is cut into, front to back, for the swivel's brush model.</summary>
    private const int Bristles = 8;

    /// <summary>Something in the basket: what it is, where it stands on the basket's floor (along forward of the
    /// frame's middle, across to its left, metres), the shape its modes come from, and how much of its mass is what
    /// fills it (wine in a bottle, beans in a tin) rather than its shell.</summary>
    public readonly record struct Rider(string Name, string Material, float MassKg, ItemShape Shape, float Along, float Across,
                                        float FillKg = 0f);

    /// <summary>What sets a carrier going.</summary>
    public readonly record struct Setup(PushedBuild Build, FloorBuild Floor, Rider[] Riders, int Seed,
                                        float Gravity = OpenFPS.Physics.Earth.StandardGravity);

    private static readonly float AirDensity = Air.Reference.Density;
    private const float AirSpeed = AcousticConstants.SpeedOfSound;
    /// <summary>The map's gravity, m/s2 (standard unless the setup says).</summary>
    private readonly double Gravity;

    /// <summary>The pushing hand as it holds the cart's handle along its way: an arm's endpoint stiffness and
    /// viscosity at rest posture, a few hundred newtons a metre and some tens of newton-seconds (Mussa-Ivaldi, Hogan
    /// and Bizzi 1985; Tsuji et al. 1995). Slow beside a knock, it only keeps the cart from drifting off its pace.</summary>
    private const double HandStiffness = 500, HandDamping = 20;

    // The hand that holds up a thing whose wheels stand on one axle (a hand truck, a wheelie bin): where along it holds,
    // the weight it carries there at rest, and the height it holds that place at; the same arm's stiffness, upright.
    private readonly bool _handHolds;
    private readonly double _handAlong, _handPreload;
    private double _handRest;

    // The fixed plates' points on the frame, past the rest, and each plate's mass the frame shakes there.
    private readonly int _firstPanel;
    private readonly double[] _panelKg;

    private readonly double _dt = 1.0 / (SampleRate * Oversample);
    private readonly double[] _fir, _ring;
    private int _ringAt;

    // The frame: its height, pitch (nose up positive) and roll (left side up positive), its twist (a point rises by
    // twist times along times across), their rates, and its modes at each wheel's mount and each rider's place, the
    // wheels first.
    private readonly double _frameMass, _pitchInertia, _rollInertia, _twistInertia, _twistStiffness, _twistDamping, _frameJerkToPascals;
    private double _z, _vz, _pitch, _pitchRate, _roll, _rollRate, _twist, _twistRate, _lastFrameAcceleration;
    // How far the cart has surged ahead of the hand that pushes it, and how fast.
    private double _x, _vx, _lastSurgeAcceleration;
    private readonly double _surgeMass;
    private readonly float[] _pointAlong, _pointAcross;
    private readonly ModalBody _frame;
    private readonly double[] _pointHeight, _pointYield;

    private readonly Wheel[] _wheels;
    private readonly Passenger[] _riders;
    private readonly ModalBody _floor;
    private readonly double _floorStart, _floorLength;
    private readonly int _floorPoints;

    private double _s, _speed;
    private readonly Panel[] _panels;
    private readonly LooseContact[] _seats;
    private long _steps, _knocks, _hops, _rattles, _swings, _slipping;
    private double _peakTurn;
    private double _heardFrame, _heardWheels, _heardRiders, _heardFloor, _heardWhole, _heardLoose;
    private double _peakNewtons;

    private sealed class Wheel
    {
        public required Caster Part;
        public required ProfileTrack Track;
        public required float[] Lanes;
        public required double[] Height, LastDelta, LastHeight;
        public required bool[] Touching;
        public required ModalBody Modes;
        public required double Mass, Stiffness, Damping, JointStiffness, JointDamping, JerkToPascals;
        public required int FloorLine;
        /// <summary>The tread's hysteresis as a delay, loss factor over the thing's bounce on its tyres, and the corner
        /// (radians per second) of the low pass that keeps it to the bounce; the lanes' slow closing speeds.</summary>
        public double HysteresisSeconds, BounceRadians;
        public double[] SlowClosing = Array.Empty<double>();
        public double W, Vw, LastJoint, LastAcceleration, Load, Lateral, Held;
        public bool Hanging;
        public Swivel? Swing;
    }

    /// <summary>
    /// A swivelling castor's turn about its kingpin (docs/CONTACT_IN_TIME.md section 14). The wheel trails its kingpin
    /// and the tread grips the floor as a brush: each bristle of the patch is laid down at its front where the floor
    /// is, bent as the wheel moves across, and carried back to leave at the rear (Pacejka, Tire and Vehicle Dynamics,
    /// chapter 3; Takács, Orosz and Stépán, Eur. J. Mech. A 28 (2009) 516, whose delay across the patch is what lets
    /// a castor shimmy). A bristle bent past what friction holds slips: that is the scrape. The kingpin moves sideways
    /// in the race's play, on the fork's bending spring, and knocks at either end of it; the race's own friction
    /// holds the turn back.
    /// </summary>
    private sealed class Swivel
    {
        public required double Trail, Inertia, Mass, HeadMass, ForkStiffness, ForkDamping, Play, RaceStiffness, Lever;
        public required double Friction, StaticMu, KineticMu, Spacing, Grip, Damping;
        public required double[] At, Share, Bent;
        public double Angle, Rate, Side, SideRate, Head, HeadRate, LastSideAcceleration, LastRaceGap;
        public bool OnRace;
    }

    private sealed class Passenger
    {
        public required Rider Part;
        public required ModalBody Modes;
        public required double Mass, Stiffness, Damping, JerkToPascals, Yield;
        public double R, Vr, LastDelta, LastAcceleration;
        public bool Touching = true;
    }

    private sealed class Panel
    {
        public required LoosePanel Part;
        public required ModalBody Modes;
    }

    /// <summary>One loose panel's seat: the panel's own motion along the seat's normal (R, from where it rests), what
    /// it presses with and moves as, and the frame point (and other panel's wire) it knocks on.</summary>
    private sealed class LooseContact
    {
        public required LooseSeat Part;
        public required int Panel, Touch, FramePoint, SeatTouch;
        public required double Up, Forward, Preload, Mass, Stiffness, Damping, Yield;
        public double R, Vr, LastDelta;
        public bool Touching = true;
    }

    public CarrierSolver(Setup setup, double x0, double y0, double heading)
    {
        Gravity = setup.Gravity;
        var build = setup.Build;
        var frameMaterial = AcousticRegistry.GetProperties(build.Frame);
        var deck = setup.Floor.Deck;
        int n = build.Casters.Length;
        var riders = setup.Riders ?? Array.Empty<Rider>();

        double casterKg = build.Casters.Sum(c => (double)c.WheelKg + c.ForkKg);
        // The loose panels are in the cart's weight but not in its frame: they sit on it through their seats.
        _frameMass = Math.Max(0.5, build.MassKg - casterKg - build.LoosePanels.Sum(p => p.MassKg));
        // Pitching and rolling as a box of the cart's length, width and height (its mass is spread through it).
        _pitchInertia = _frameMass * (build.LengthMetres * build.LengthMetres + build.HeightMetres * build.HeightMetres) / 12.0;
        _rollInertia = _frameMass * (build.WidthMetres * build.WidthMetres + build.HeightMetres * build.HeightMetres) / 12.0;
        (_twistInertia, _twistStiffness, _twistDamping) = Twisting(build, frameMaterial, _frameMass);
        _frameJerkToPascals = JerkToPascals(_frameMass / Math.Max(1f, frameMaterial.DensityKgM3));
        // Everything but the loose panels surges together: the wheels in their forks, the riders on the wire by friction.
        _surgeMass = _frameMass + casterKg + riders.Sum(r => r.MassKg);

        var loose = build.LoosePanels;
        var seatParts = loose.SelectMany((panel, i) => panel.Seats.Select(seat => (Panel: i, Seat: seat))).ToArray();
        var fixedPanels = build.FixedPanels;
        int points = n + riders.Length + seatParts.Length + fixedPanels.Length;
        _firstPanel = points - fixedPanels.Length;
        _pointAlong = new float[points];
        _pointAcross = new float[points];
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
        for (int k = 0; k < seatParts.Length; k++)
        {
            _pointAlong[n + riders.Length + k] = seatParts[k].Seat.Along;
            _pointAcross[n + riders.Length + k] = seatParts[k].Seat.Across;
        }
        _panelKg = new double[fixedPanels.Length];
        for (int k = 0; k < fixedPanels.Length; k++)
        {
            _pointAlong[_firstPanel + k] = fixedPanels[k].Along;
            _pointAcross[_firstPanel + k] = fixedPanels[k].Across;
            _panelKg[k] = fixedPanels[k].MassKg;
        }
        _pointHeight = new double[_pointAlong.Length];
        var frameModes = FrameModes(build, frameMaterial, _frameMass, _pointAlong, _pointAcross, n, n + riders.Length, setup.Seed);
        _frame = new ModalBody(frameModes, _dt, kicked: true);
        _pointYield = new double[_pointAlong.Length];
        for (int p = 0; p < _pointYield.Length; p++)
            _pointYield[p] = 1 / _frameMass + _pointAlong[p] * _pointAlong[p] / _pitchInertia
                             + _pointAcross[p] * _pointAcross[p] / _rollInertia
                             + Math.Pow(_pointAlong[p] * _pointAcross[p], 2) / _twistInertia + _frame.InverseMass(p);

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

        // Wheels all on one axle cannot stand the thing up: the hand holds the rest of its weight at the handle, by the
        // lever about the axle from where the weight is (the frame's middle, and each rider where it lies).
        double axle = build.Casters.Average(c => (double)c.Along);
        _handHolds = n > 0 && build.Casters.All(c => Math.Abs(c.Along - axle) < 0.01);
        _handAlong = build.Handle;
        double carriedKg = build.MassKg + riders.Sum(r => r.MassKg);
        // The castors stand on the floor under their own weight; the frame and what lies on it hang between axle and hand.
        double hungKg = _frameMass + riders.Sum(r => r.MassKg);
        double balance = riders.Sum(r => (double)r.MassKg * r.Along) / Math.Max(1e-3, hungKg);
        _handPreload = _handHolds && Math.Abs(_handAlong - axle) > 0.01
            ? Math.Max(0, hungKg * Gravity * (balance - axle) / (_handAlong - axle))
            : 0;

        _wheels = new Wheel[n];
        double share = (carriedKg * Gravity - _handPreload) / Math.Max(1, n);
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
            // The hub rings into its own tread over its whole rim, the tyre pressed round it: a joint along a face, so the
            // whole-joint loss (ItemModes.SupportLoss), not three points. The road is met by the tread's own Hertz
            // patch, a spring solved in time, so no resting loss is added for it here.
            for (int k = 0; k < modes.Count; k++)
                modes[k] = modes[k] with { Loss = modes[k].Loss + ItemModes.SupportLoss(hub, tread, modes[k].Hz) };
            _wheels[i] = new Wheel
            {
                Part = c,
                Track = track,
                Lanes = across,
                Height = new double[lanes],
                LastDelta = new double[lanes],
                LastHeight = new double[lanes],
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
            (_wheels[i].HysteresisSeconds, _wheels[i].BounceRadians) = TreadHysteresis(_wheels[i], tread, lanes, share, carriedKg / n);
            _wheels[i].SlowClosing = new double[lanes];
            if (c.Swivels && c.TrailMetres > 0f)
                _wheels[i].Swing = Turning(c, tread, deck, frameMaterial, _wheels[i], share, lanes);
        }

        float wireRadius = MathF.Max(1e-4f, build.WireDiameterMetres / 2f);
        _riders = new Passenger[riders.Length];
        // A rider lies on a basket's wire on the wire's radius; on a plate or shell, on the round of its own side.
        float RiderRadius(Rider r) => build.HasBasket ? wireRadius : MathF.Max(1e-3f, MathF.Min(r.Shape.Size.Y, r.Shape.Size.Z) / 2f);
        for (int j = 0; j < riders.Length; j++)
        {
            var r = riders[j];
            var material = AcousticRegistry.GetProperties(r.Material);
            float fill = Math.Clamp(r.FillKg, 0f, 0.95f * r.MassKg), shell = r.MassKg - fill;
            var modes = Filled(ItemModes.Body(material, r.Shape, shell, new[] { new Vector2(0.3f, 0.5f) }, setup.Seed + 11 * j + 5),
                               shell, fill);
            // It lies on the wire as a joint does, dry and rattling: the joint's loss, whatever its own material keeps. The
            // wire's own give is the frame's modal body in the loop (each rider's contact spring drives it), so the resting
            // law's plate mobility (ItemModes.RestingLoss, 18.21) is not added: it would count the support twice, and as an
            // infinite plate as thin as the wire it took the tin's and the bottle's kilohertz ring away (3 to 11 dB).
            for (int k = 0; k < modes.Count; k++)
                modes[k] = modes[k] with { Loss = modes[k].Loss + ItemModes.SupportLoss(material, frameMaterial, modes[k].Hz) + JointLoss };
            var body = new ModalBody(modes, _dt, kicked: true);
            double mass = Math.Max(0.01, r.MassKg);
            _riders[j] = new Passenger
            {
                Part = r,
                Modes = body,
                Mass = mass,
                Yield = 1 / mass + body.InverseMass(0),
                Stiffness = Hertz(material, frameMaterial, RiderRadius(r)),
                Damping = Damping(material, frameMaterial),
                JerkToPascals = JerkToPascals(r.MassKg / Math.Max(1f, material.DensityKgM3)),
            };
        }

        // Each loose panel's grid, touched at each of its own seats and wherever another panel sits on it.
        _panels = new Panel[loose.Length];
        var touches = new List<Vector2>[loose.Length];
        for (int i = 0; i < loose.Length; i++) touches[i] = new List<Vector2>();
        var touchOf = new int[seatParts.Length];
        var seatTouchOf = new int[seatParts.Length];
        for (int k = 0; k < seatParts.Length; k++)
        {
            var (panel, seat) = seatParts[k];
            touchOf[k] = touches[panel].Count;
            touches[panel].Add(new Vector2(seat.TouchU, seat.TouchV));
            seatTouchOf[k] = -1;
            if (seat.OnPanel >= 0 && seat.OnPanel < loose.Length && seat.OnPanel != panel)
            {
                seatTouchOf[k] = touches[seat.OnPanel].Count;
                touches[seat.OnPanel].Add(new Vector2(seat.SeatU, seat.SeatV));
            }
        }
        for (int i = 0; i < loose.Length; i++)
            _panels[i] = new Panel
            {
                Part = loose[i],
                Modes = new ModalBody(GridModes(frameMaterial, loose[i].MassKg, loose[i].LengthMetres, loose[i].WidthMetres,
                                                build.WireDiameterMetres, build.WirePitchMetres, touches[i], setup.Seed + 13 * i + 7),
                                      _dt, kicked: true),
            };
        _seats = new LooseContact[seatParts.Length];
        for (int k = 0; k < seatParts.Length; k++)
        {
            var (panel, seat) = seatParts[k];
            var part = loose[panel];
            int framePoint = n + riders.Length + k;
            double up = Math.Clamp(seat.UpShare, 0f, 1f), forward = Math.Sqrt(1 - up * up);
            double mass = Math.Max(0.01, part.MassKg * Math.Clamp(seat.Moving, 0.05f, 1f));
            // The seat moves along its normal as up share of the frame point's rise and forward share of the frame's
            // pitch carrying a point the seat's height above the mounts backward: z + along pitch up, -height pitch along.
            double lever = up * seat.Along - forward * seat.Height;
            double seatYield = up * up / _frameMass + forward * forward / _surgeMass + lever * lever / _pitchInertia + up * up * seat.Across * seat.Across / _rollInertia
                               + up * up * Math.Pow(seat.Along * seat.Across, 2) / _twistInertia
                               + up * up * _frame.InverseMass(framePoint)
                               + (seatTouchOf[k] >= 0 ? _panels[seat.OnPanel].Modes.InverseMass(seatTouchOf[k]) : 0);
            _seats[k] = new LooseContact
            {
                Part = seat,
                Panel = panel,
                Touch = touchOf[k],
                FramePoint = framePoint,
                SeatTouch = seatTouchOf[k],
                Up = up,
                Forward = forward,
                Preload = part.MassKg * Math.Max(0f, seat.Preload) * Gravity,
                Mass = mass,
                // Wire on wire: two crossed cylinders of one radius meet as a ball of that radius on a flat (Johnson,
                // Contact Mechanics, section 4.2).
                Stiffness = Hertz(frameMaterial, frameMaterial, wireRadius),
                Damping = Damping(frameMaterial, frameMaterial),
                Yield = 1 / mass + _panels[panel].Modes.InverseMass(touchOf[k]) + seatYield,
            };
        }

        _fir = ContactSolver.Decimator(64, 20000.0 / (SampleRate * Oversample));
        _ring = new double[_fir.Length];
        LetDown();
    }

    /// <summary>A swivelling castor's turn: its trail and the inertia it turns with, the fork's sideways spring, the
    /// race's play and stiffness as the floor feels them through the castor's height, and its tread's patch as
    /// bristles, the patch's length from the tread's overlap under its share of the weight (Hertz: a = sqrt(r d)), and
    /// the bristles' stiffness the rubber's shear across its width over its depth.</summary>
    private static Swivel Turning(Caster c, MaterialProperties tread, MaterialProperties deck, MaterialProperties steel,
                                  Wheel wheel, double share, int lanes)
    {
        double r = c.DiameterMetres / 2.0, trail = c.TrailMetres, width = c.TreadWidthMetres;
        double overlap = Math.Pow(share / lanes / wheel.Stiffness, 2.0 / 3.0);
        double half = Math.Max(1e-3, Math.Sqrt(r * overlap));
        double spacing = 2 * half / Bristles;
        var at = new double[Bristles];
        var pressure = new double[Bristles];
        for (int j = 0; j < Bristles; j++)
        {
            at[j] = half - (j + 0.5) * spacing;
            pressure[j] = 1 - at[j] * at[j] / (half * half);
        }
        double sum = pressure.Sum();
        for (int j = 0; j < Bristles; j++) pressure[j] /= sum;
        double shear = tread.AcrossGrainGPa * 1e9 / (2 * (1 + tread.Poisson));

        // Two legs bent through their thickness, each held square at both ends, by the top plate and by the axle nutted
        // through it, so each sways in an S: 12 E I / L^3.
        double e = Math.Max(1e5, steel.YoungsModulusGPa * 1e9);
        double second = ForkLegWidth * Math.Pow(ForkLegThickness, 3) / 12;
        double fork = 2 * 12 * e * second / Math.Pow(ForkLegLength, 3);
        double mass = c.WheelKg + 2 * c.ForkKg / 3.0, head = Math.Max(0.005, c.ForkKg / 3.0);
        double lever = (c.DiameterMetres + SwivelHeadMetres) / SwivelRaceMetres;

        float mu = tread.KineticFriction ?? tread.StaticFriction ?? 0.5f;
        float floorMu = deck.KineticFriction ?? deck.StaticFriction ?? 0.5f;
        double kinetic = Math.Sqrt(mu * floorMu);
        double still = Math.Max(kinetic, Math.Sqrt((tread.StaticFriction ?? mu) * (deck.StaticFriction ?? floorMu)));
        return new Swivel
        {
            Trail = trail,
            Inertia = c.WheelKg * (trail * trail + r * r / 4 + width * width / 12) + c.ForkKg * trail * trail / 4,
            Mass = mass,
            HeadMass = head,
            ForkStiffness = fork,
            ForkDamping = (steel.LossFactor + JointLoss) * Math.Sqrt(fork * mass),
            Play = c.PlayMetres * lever,
            // The race's balls as the floor feels them: the force there is the floor's times the lever, and the
            // movement at the floor the race's times the lever, so k (x / L)^1.5 L becomes k L^-2.5 x^1.5.
            RaceStiffness = wheel.JointStiffness * Math.Pow(lever, -2.5),
            Lever = lever,
            Friction = SwivelRaceFriction * SwivelRaceMetres / 2,
            StaticMu = still,
            KineticMu = kinetic,
            Spacing = spacing,
            Grip = shear * width / TyreDepthMetres * spacing,
            Damping = 2 * Math.Sqrt(shear * width / TyreDepthMetres * spacing * mass / Bristles),
            At = at,
            Share = pressure,
            Bent = new double[Bristles],
        };
    }

    /// <summary>It is pushed along at <paramref name="metresPerSecond"/>, its wheels rolling without slip.</summary>
    public void Push(float metresPerSecond) => _speed = metresPerSecond;

    /// <summary>How far it has gone, metres.</summary>
    public double Along => _s;

    /// <summary>Since the last call, each source's RMS pressure at a metre, dB re 20 µPa: the frame's modes, the
    /// wheels', the riders', the floor's, every body moving as a whole, and the loose panels' modes.</summary>
    public (double Frame, double Wheels, double Riders, double Floor, double Whole, double Loose) TakeSources()
    {
        double steps = Math.Max(1, _steps);
        static double Db(double sum, double n) => 10 * Math.Log10(Math.Max(1e-30, sum / n) / 4e-10);
        var result = (Db(_heardFrame, steps), Db(_heardWheels, steps), Db(_heardRiders, steps), Db(_heardFloor, steps),
                      Db(_heardWhole, steps), Db(_heardLoose, steps));
        _heardFrame = _heardWheels = _heardRiders = _heardFloor = _heardWhole = _heardLoose = 0;
        _steps = 0;
        return result;
    }

    /// <summary>Since the last call: the swivels' knocks (a wheel's play closing again from below), the riders'
    /// landings, the loose panels' knocks on their seats, and the most force on any one wheel, newtons.</summary>
    public (long Knocks, long Hops, long Rattles, double PeakNewtons) TakeCounts()
    {
        var result = (_knocks, _hops, _rattles, _peakNewtons);
        _knocks = _hops = _rattles = 0;
        _peakNewtons = 0;
        return result;
    }

    /// <summary>Since the last call: the swivels' knocks in their races, the widest any castor turned, degrees, and how
    /// long some castor's tread was slipping sideways, seconds.</summary>
    public (long Knocks, double PeakDegrees, double SlipSeconds) TakeSwivels()
    {
        var result = (_swings, _peakTurn * 180 / Math.PI, _slipping * _dt);
        _swings = _slipping = 0;
        _peakTurn = 0;
        return result;
    }

    /// <summary>The frame's mass without the castors' moving parts, kg, and its modes at the wheels and riders.</summary>
    internal (double Mass, List<ItemModes.BodyMode> Modes) Frame(Setup setup)
        => (_frameMass, FrameModes(setup.Build, AcousticRegistry.GetProperties(setup.Build.Frame), _frameMass,
                                   _pointAlong, _pointAcross, _wheels.Length, _wheels.Length + _riders.Length, setup.Seed));

    /// <summary>For the lab: hear only one source ("frame", "loose", "floor", "whole"), to tell them apart by ear.</summary>
    internal string? HearOnly { get; set; }

    /// <summary>Each loose panel's name and modes.</summary>
    internal IEnumerable<(string Name, int Modes)> LooseModes => _panels.Select(p => (p.Part.Name, p.Modes.Count));

    /// <summary>What each wheel carries now, newtons.</summary>
    public double[] Loads => _wheels.Select(w => w.Load).ToArray();

    /// <summary>What the hand holds up at the handle at rest, newtons: none unless the wheels stand on one axle.</summary>
    public double HandNewtons => _handPreload;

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
    /// A plate or shell fixed to the frame: a simply supported plate of its own material (Leissa, Vibration of Plates,
    /// chapter 4, as ItemModes' plate), carried by the frame it is fixed to, so the wheels' loads pass round it. The
    /// frame shakes it from its edges: the frame's acceleration at the plate, a, drives each mode with the plate's
    /// mass that moves in that mode's shape, the integral of rho t times the shape, 8 M / (pi^2 m n) for odd m and n
    /// and nothing for the rest (base excitation; Thomson, Theory of Vibration with Applications, section 5.3).
    /// That is a shape of 8 / (pi^2 m n) at the plate's own point, past the others, loaded with M a. A deck is
    /// touched too where the riders lie on it. It radiates as ItemModes' plate does, from its edges below coincidence.
    /// </summary>
    internal static List<ItemModes.BodyMode> FixedPlate(BodyPanel panel, float[] along, float[] across, int wheels,
                                                        int firstPanel, int own)
    {
        var material = AcousticRegistry.GetProperties(panel.Material);
        float rho = MathF.Max(1f, material.DensityKgM3), e = Math.Max(1e5f, material.YoungsModulusGPa * 1e9f);
        float a = MathF.Max(0.02f, panel.Shape.Size.X), b = MathF.Max(0.02f, panel.Shape.Size.Y);
        float t = Math.Clamp(panel.Shape.Size.Z, 2e-4f, 0.5f), mass = MathF.Max(0.01f, panel.MassKg);
        float scale = 0.4755f * t * MathF.Sqrt(e / rho), fc = WallTransmission.CriticalHz(e, rho, t);
        var modes = new List<ItemModes.BodyMode>();
        for (int m = 1; m <= 20; m++)
        for (int n = 1; n <= 20; n++)
        {
            float hz = scale * (m * m / (a * a) + n * n / (b * b));
            if (hz > ItemModes.MaxHz) break;
            if (hz < PanelAcoustics.MinimumRingHz) continue;
            var shape = new float[along.Length];
            if (panel.Deck)
                for (int p = wheels; p < firstPanel; p++)
                {
                    float u = (along[p] - panel.Along) / a + 0.5f, v = (across[p] - panel.Across) / b + 0.5f;
                    if (u > 0f && u < 1f && v > 0f && v < 1f)
                        shape[p] = 2f * MathF.Sin(m * MathF.PI * u) * MathF.Sin(n * MathF.PI * v);
                }
            if (m % 2 == 1 && n % 2 == 1) shape[own] = 8f / (MathF.PI * MathF.PI * m * n);
            float area = 2f * a * b;
            float sigma = ItemModes.PlateSigma(hz, fc, a, b) * ItemModes.Dipole(hz, MathF.Min(a, b) * 0.5f);
            float air = AirDensity * AirSpeed * sigma * area / (MathF.Tau * hz * mass);
            float edge = EdgeLoss(hz, e, rho, a, b, t);
            modes.Add(new ItemModes.BodyMode(hz, mass, material.LossAt(hz) + JointLoss + edge + air, air, sigma * area, shape));
        }
        // Only the modes something drives: past the riders' none but the odd ones the frame shakes.
        return modes.Where(m => m.Shape.Any(v => v != 0f)).OrderBy(m => m.Hz).Take(MostPlateModes).ToList();
    }

    /// <summary>
    /// What a plate fixed along its edges loses into what it is fixed to: the coupling loss factor of a line junction,
    /// c_g L tau / (pi omega A) (statistical energy analysis; Wilson, Liverpool thesis 2014, chapter 3), where c_g is
    /// the plate's bending group speed 2 c_B, L the length of its edges, A its area and tau the junction's bending
    /// transmission, <see cref="EdgeTransmission"/>, taken as that of two equal plates meeting at a right angle (a
    /// tube is stiffer than a plate strip, so this is the least a stiff frame takes). A little plate on a frame,
    /// whose lowest note stands alone above the frame's own modes, loses its energy mostly here. Welded and bolted
    /// structures measure the same order: 1.2 to 2.2 % of critical in a welded frame, 2.2 to 5.3 % in a bolted one
    /// (Irvine, "The damping characteristics of bolted and welded joints"), a loss factor of twice that. Every panel
    /// fixed to a frame loses it; a big thin deck, whose edges are short for its area, loses little.
    /// </summary>
    internal static float EdgeLoss(float hz, float youngs, float density, float a, float b, float t)
    {
        float omega = MathF.Tau * hz;
        float d = youngs * t * t * t / (12f * (1f - 0.09f)), massArea = density * t;
        float groupSpeed = 2f * MathF.Sqrt(omega) * MathF.Pow(d / massArea, 0.25f);
        return groupSpeed * 2f * (a + b) * EdgeTransmission / (MathF.PI * omega * a * b);
    }

    /// <summary>
    /// The frame's twist, as a point's height twist times along times across: its inertia the frame's mass spread
    /// through the box of its length and width; its stiffness the chassis tube's torsion. Twisting so turns each side
    /// rail's pitch against the other's by the twist times the rails' spacing, and so each cross tube by as much along
    /// its own length, and each rail by the twist times its length where a tube across its far end holds it: the
    /// stiffness is G J times the length of tube that twists, which <see cref="PushedBuild.TwistingTubeMetres"/> gives.
    /// The basket's wire stiffens it some more and is left out. A thing without a tube does not twist.
    /// </summary>
    internal static (double Inertia, double Stiffness, double Damping) Twisting(PushedBuild build, MaterialProperties steel, double frameMass)
    {
        double inertia = frameMass * build.LengthMetres * build.LengthMetres * build.WidthMetres * build.WidthMetres / 144.0;
        double ro = build.ChassisDiameterMetres / 2.0, ri = Math.Max(0, ro - build.ChassisWallMetres);
        double polar = Math.PI / 2 * (Math.Pow(ro, 4) - Math.Pow(ri, 4));
        double shear = Math.Max(1e5, steel.YoungsModulusGPa * 1e9) / (2 * (1 + steel.Poisson));
        double stiffness = shear * polar * build.TwistingTubeMetres;
        // A thing with no chassis tube is its shell, which does not twist on the scale of its wheels' travel.
        if (!(stiffness > 0)) return (double.PositiveInfinity, 0, 0);
        return (inertia, stiffness, (steel.LossFactor + JointLoss) * Math.Sqrt(stiffness * inertia));
    }

    /// <summary>
    /// The frame's modes: the chassis as two free-free tubes (ItemModes' beam) carrying the rest of the cart, so each
    /// mode's note falls by the root of the mass it carries over its own; each plate or shell fixed to it as
    /// <see cref="FixedPlate"/>; the basket's floor as a grid of wires,
    /// simply supported on the chassis: a plate whose bending stiffness is one wire's E I per pitch and whose mass is
    /// both ways' wire (Leissa, Vibration of Plates, chapter 4; Timoshenko and Woinowsky-Krieger on gridworks), its
    /// shape zero at the wheels, which stand on the chassis, and at the loose panels' seats past
    /// <paramref name="onFloor"/>, which are on the chassis or the rim.
    /// </summary>
    internal static List<ItemModes.BodyMode> FrameModes(PushedBuild build, MaterialProperties steel, double frameMass,
                                                       float[] along, float[] across, int wheels, int onFloor, int seed)
    {
        int points = along.Length;
        var modes = new List<ItemModes.BodyMode>();
        float rho = MathF.Max(1f, steel.DensityKgM3), e = steel.YoungsModulusGPa * 1e9f;
        float floorKg = build.BasketFloorKg(rho);

        float panelsKg = build.FixedPanels.Sum(p => p.MassKg);
        float length = MathF.Max(0.1f, build.ChassisLengthMetres), ro = build.ChassisDiameterMetres / 2f;
        float ri = MathF.Max(0f, ro - build.ChassisWallMetres);
        float tubeKg = rho * MathF.PI * (ro * ro - ri * ri) * length;
        var at = new Vector2[points];
        for (int p = 0; p < points; p++) at[p] = new Vector2(Math.Clamp(along[p] / length + 0.5f, 0f, 1f), 0.5f);
        var tube = new ItemShape(ItemShapeKind.Tube, new Vector3(length, build.ChassisDiameterMetres, build.ChassisDiameterMetres),
                                 build.ChassisWallMetres);
        float carried = MathF.Max(2f * tubeKg, (float)frameMass - floorKg - panelsKg);
        float lower = MathF.Sqrt(2f * tubeKg / MathF.Max(1e-3f, carried));
        var tubeModes = ro > 0f ? ItemModes.Body(steel, tube, tubeKg, at, seed + 2) : new List<ItemModes.BodyMode>();
        foreach (var m in tubeModes)
        {
            float hz = m.Hz * lower;
            if (hz < PanelAcoustics.MinimumRingHz) continue;
            float area = 2f * Wire(hz, ro) * length * 2f * ro;
            float air = AirDensity * AirSpeed * area / (MathF.Tau * hz * carried);
            modes.Add(new ItemModes.BodyMode(hz, carried, steel.LossAt(hz) + JointLoss + air, air, area, m.Shape));
        }

        // Each plate or shell fixed to the frame rings on its own, carried by the frame: the riders lying on a deck touch
        // it, and its point past the rest is where the frame shakes it from.
        int firstPanel = points - build.FixedPanels.Length;
        for (int p = firstPanel; p < points; p++)
            foreach (var m in modes) m.Shape[p] = 0f;
        for (int k = 0; k < build.FixedPanels.Length; k++)
            modes.AddRange(FixedPlate(build.FixedPanels[k], along, across, wheels, firstPanel, firstPanel + k));
        if (!build.HasBasket)
        {
            modes.Sort((x, y) => x.Hz.CompareTo(y.Hz));
            return modes;
        }

        float a = MathF.Max(0.1f, build.BasketLengthMetres), b = MathF.Max(0.1f, build.BasketWidthMetres);
        float d = build.WireDiameterMetres, pitch = MathF.Max(1e-3f, build.WirePitchMetres);
        float stiffness = e * MathF.PI * d * d * d * d / 64f / pitch;
        float perArea = floorKg / (a * b);
        float wireArea = a * b * 2f / pitch * d;
        var grid = new List<ItemModes.BodyMode>();
        int most = (int)(a / pitch), mostAcross = (int)(b / pitch);
        for (int i = 1; i <= most; i++)
        for (int k = 1; k <= mostAcross; k++)
        {
            double hz = Math.PI / 2 * (i * i / (a * a) + k * k / (b * b)) * Math.Sqrt(stiffness / perArea);
            if (hz > ItemModes.MaxHz) break;
            if (hz < PanelAcoustics.MinimumRingHz) continue;
            var shape = new float[points];
            for (int p = wheels; p < onFloor; p++)
            {
                double x = Math.Clamp(along[p] / a + 0.5, 0, 1), y = Math.Clamp(across[p] / b + 0.5, 0, 1);
                shape[p] = (float)(2 * Math.Sin(i * Math.PI * x) * Math.Sin(k * Math.PI * y));
            }
            float sigma = Wire((float)hz, d / 2f);
            float air = AirDensity * AirSpeed * sigma * wireArea / (MathF.Tau * (float)hz * floorKg);
            grid.Add(new ItemModes.BodyMode((float)hz, floorKg, steel.LossAt((float)hz) + JointLoss + air, air, sigma * wireArea, shape));
        }
        modes.AddRange(grid);
        modes.Sort((x, y) => x.Hz.CompareTo(y.Hz));
        return modes;
    }

    /// <summary>
    /// A loose panel of wire as a grid, its modes as the basket floor's but every one of them: a gridwork is a plate
    /// only while its bending waves are longer than the pitch (half a wave between welds is the wire's own first
    /// mode between them, Mead's periodic beam), so the modes go up to a pitch per half wave each way or to
    /// <see cref="ItemModes.MaxHz"/>. Simply supported shapes stand for the panel's: past its first few modes a point
    /// a pitch in from an edge is driven as anywhere else. Each radiates as its wires' line dipoles.
    /// </summary>
    internal static List<ItemModes.BodyMode> GridModes(MaterialProperties steel, float massKg, float length, float width,
                                                      float wire, float pitch, IReadOnlyList<Vector2> touches, int seed)
    {
        var modes = new List<ItemModes.BodyMode>();
        float a = MathF.Max(0.05f, length), b = MathF.Max(0.05f, width), d = MathF.Max(1e-4f, wire);
        pitch = MathF.Max(1e-3f, pitch);
        float e = steel.YoungsModulusGPa * 1e9f, mass = MathF.Max(0.01f, massKg);
        double speed = Math.Sqrt(e * MathF.PI * d * d * d * d / 64f / pitch / (mass / (a * b)));
        float wireArea = a * b * 2f / pitch * d;
        var rng = new Random(seed);
        int most = (int)(a / pitch), mostAcross = (int)(b / pitch);
        for (int i = 1; i <= most; i++)
        for (int k = 1; k <= mostAcross; k++)
        {
            double hz = Math.PI / 2 * (i * i / (a * a) + k * k / (b * b)) * speed;
            if (hz > ItemModes.MaxHz) break;
            hz *= 1 + 0.004 * (rng.NextDouble() * 2 - 1);
            if (hz < PanelAcoustics.MinimumRingHz) continue;
            var shape = new float[Math.Max(1, touches.Count)];
            for (int p = 0; p < touches.Count; p++)
                shape[p] = (float)(2 * Math.Sin(i * Math.PI * touches[p].X) * Math.Sin(k * Math.PI * touches[p].Y));
            float sigma = Wire((float)hz, d / 2f);
            float air = AirDensity * AirSpeed * sigma * wireArea / (MathF.Tau * (float)hz * mass);
            modes.Add(new ItemModes.BodyMode((float)hz, mass, steel.LossAt((float)hz) + JointLoss + air, air, sigma * wireArea, shape));
        }
        modes.Sort((x, y) => x.Hz.CompareTo(y.Hz));
        return modes;
    }

    /// <summary>
    /// A wire's radiation efficiency over its projected area, a rigid cylinder of radius <paramref name="radius"/>
    /// shaken across itself: a line dipole of moment 2 pi a^2 U, which puts out rho omega k^2 pi^2 a^4 U^2 / 4 a
    /// metre, pi^2 (ka)^3 / 4 of rho c 2a U^2 / 2, levelling at one (Morse and Ingard, Theoretical Acoustics,
    /// section 7.3). A wire is a line, not a ball: the air slips round it in two dimensions, a power of ka quieter
    /// than <see cref="ItemModes.Dipole"/> where ka is small, which is why a cart has no bass.
    /// </summary>
    internal static float Wire(float hz, float radius)
    {
        float ka = MathF.Tau * hz / AirSpeed * MathF.Max(1e-4f, radius);
        float s = MathF.PI * MathF.PI * ka * ka * ka / 4f;
        return s / (1f + s);
    }

    /// <summary>
    /// A shell's ring modes with a liquid inside: the liquid moves with the wall as a mass of rho a / n on each square
    /// metre of it for ring order n (potential flow in the cylinder, Lamb, Hydrodynamics, section 68; Junger and
    /// Feit, Sound, Structures and Their Interaction, chapter 9), which is 2 fill / n over the whole wall. Each mode's
    /// order is read from where its note stands over the lowest's as a thin ring's do, n (n^2 - 1) / sqrt(n^2 + 1).
    /// It weighs the mode and lowers its note; what rings is a full bottle's clunk, not an empty one's bell.
    /// </summary>
    internal static List<ItemModes.BodyMode> Filled(List<ItemModes.BodyMode> modes, float shellKg, float fillKg)
    {
        if (fillKg <= 0f || modes.Count == 0) return modes;
        static double Ring(int n) => n * (n * n - 1.0) / Math.Sqrt(n * n + 1.0);
        float lowest = modes.Min(m => m.Hz);
        var filled = new List<ItemModes.BodyMode>(modes.Count);
        foreach (var m in modes)
        {
            double above = m.Hz / lowest * Ring(2);
            int n = 2;
            while (n < 64 && Math.Abs(Ring(n + 1) - above) < Math.Abs(Ring(n) - above)) n++;
            double heavier = 1 + 2.0 * fillKg / (n * Math.Max(0.01f, shellKg));
            float hz = (float)(m.Hz / Math.Sqrt(heavier));
            if (hz < PanelAcoustics.MinimumRingHz) continue;
            filled.Add(m with { Hz = hz, ModalMass = (float)(m.ModalMass * heavier) });
        }
        return filled;
    }

    /// <summary>Hertz's k = 4/3 E* sqrt(R) for two materials meeting at radius <paramref name="radius"/>
    /// (Johnson, Contact Mechanics, 1985, section 4.2).</summary>
    private static double Hertz(MaterialProperties a, MaterialProperties b, double radius)
    {
        double e1 = Math.Max(1e5, a.AcrossGrainGPa * 1e9), e2 = Math.Max(1e5, b.AcrossGrainGPa * 1e9);
        double eStar = 1 / ((1 - a.Poisson * a.Poisson) / e1 + (1 - b.Poisson * b.Poisson) / e2);
        return 4.0 / 3.0 * eStar * Math.Sqrt(Math.Max(1e-6, radius));
    }

    /// <summary>
    /// What a tread keeps of a thing's bounce on it. Hertz's damping (<see cref="Damping"/>) is set by how much one
    /// blow loses, at a metre a second; about a load it is a few thousandths of critical, and a thing bouncing on its
    /// tyres rang at one note, narrow as a wall's mode (a wheelie bin's hum at 63 Hz). Rubber's loss factor is about a
    /// quarter, a damping ratio of half that (Nashif, Jones and Henderson, Vibration Damping, chapter 1). A loss factor
    /// eta at a note w is a damping of eta K / w on the stiffness K there, and the tread's stiffness about its settled
    /// depth d is its tangent, 1.5 k d^0.5 for each lane; written for the Hertz contact that is a force of
    /// k d^0.5 tau v, tau 1.5 eta over the bounce's radians per second, the bounce the thing's carried share on the
    /// tread's tangent stiffness. Every tread takes it from its own material. Only the slow closing speed is damped,
    /// so a knock or a texture's high notes keep the damping they have. Returns tau and the low pass's corner, twice
    /// the bounce.
    /// </summary>
    private static (double Seconds, double Radians) TreadHysteresis(Wheel w, MaterialProperties tread, int lanes, double share,
                                                                    double carriedKg)
    {
        if (tread.LossFactor <= 0f || share <= 0 || w.Stiffness <= 0) return (0, 0);
        double depth = Math.Pow(share / lanes / w.Stiffness, 2.0 / 3.0);
        double tangent = lanes * 1.5 * w.Stiffness * Math.Sqrt(depth);
        double omega = Math.Sqrt(tangent / Math.Max(0.1, carriedKg));
        return (1.5 * tread.LossFactor / omega, 2 * omega);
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
            _pointHeight[p] = _z + _pointAlong[p] * _pitch + _pointAcross[p] * _roll
                              + _pointAlong[p] * _pointAcross[p] * _twist + _frame.Displacement(p);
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
        double weight = (_frameMass + _wheels.Sum(w => w.Mass) + _riders.Sum(r => r.Mass)) * Gravity + _seats.Sum(s => s.Preload * s.Up);
        double share = (weight - _handPreload) / Math.Max(1, _wheels.Length);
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
        _handRest = _z + _handAlong * _pitch;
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
                _twistRate *= hold;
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
                foreach (var s in _seats) s.Vr *= hold;
                foreach (var p in _panels) p.Modes.Hold(hold);
            }
            _frame.Quiet();
            foreach (var p in _panels) p.Modes.Quiet();
            _floor.Quiet();
            _vz = _pitchRate = _rollRate = _twistRate = 0;
            _x = _vx = 0;
            foreach (var w in _wheels)
            {
                w.Modes.Quiet();
                w.Vw = 0;
                if (w.Swing is { } sw)
                {
                    sw.Angle = sw.Rate = sw.Side = sw.SideRate = sw.Head = sw.HeadRate = 0;
                    Array.Clear(sw.Bent);
                }
            }
            Seat();
            Rebase();
        }
        _steps = _knocks = _hops = _rattles = _swings = _slipping = 0;
        _peakNewtons = _peakTurn = 0;
        _heardFrame = _heardWheels = _heardRiders = _heardFloor = _heardWhole = _heardLoose = 0;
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
        foreach (var s in _seats)
        {
            s.R = SeatAt(s) - _panels[s.Panel].Modes.Displacement(s.Touch) - Math.Pow(s.Preload / s.Stiffness, 2.0 / 3.0);
            s.Vr = 0;
            s.Touching = true;
        }
    }

    /// <summary>Where a loose panel's seat is along its normal: up share of the frame point's height, forward share
    /// of the cart's surge less how far the frame's pitch carries a point the seat's height up, and the wire under it
    /// if it is a panel's.</summary>
    private double SeatAt(LooseContact s)
    {
        double at = s.Up * _pointHeight[s.FramePoint] + s.Forward * (_x - s.Part.Height * _pitch);
        if (s.SeatTouch >= 0) at += _panels[s.Part.OnPanel].Modes.Displacement(s.SeatTouch);
        return at;
    }

    /// <summary>Wheels on one axle: the frame held level along by the hand, its height and roll nearest the wheels'.</summary>
    private (double Z, double Pitch, double Roll) Level(double[] heights)
    {
        double meanAcross = 0, meanHeight = heights.Average();
        for (int i = 0; i < heights.Length; i++) meanAcross += _pointAcross[i] / heights.Length;
        double sxy = 0, sxx = 0;
        for (int i = 0; i < heights.Length; i++)
        {
            double dx = _pointAcross[i] - meanAcross;
            sxy += dx * (heights[i] - meanHeight);
            sxx += dx * dx;
        }
        double roll = sxx > 1e-12 ? sxy / sxx : 0;
        return (meanHeight - meanAcross * roll, 0, roll);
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
            if (Math.Abs(m[p, p]) < 1e-12) return Level(heights);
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
            {
                w.LastDelta[l] = w.Height[l] + floorDown - (w.W + w.Modes.Displacement(l));
                w.LastHeight[l] = w.Height[l];
            }
            double joint = w.W - _pointHeight[i];
            w.LastJoint = joint;
            w.LastAcceleration = 0;
            if (w.Swing is { } sw)
            {
                sw.LastSideAcceleration = 0;
                sw.LastRaceGap = Math.Abs(sw.Head) - sw.Play;
                sw.OnRace = sw.LastRaceGap > 0;
            }
        }
        for (int j = 0; j < _riders.Length; j++)
        {
            var r = _riders[j];
            r.LastDelta = _pointHeight[_wheels.Length + j] - (r.R + r.Modes.Displacement(0));
            r.LastAcceleration = 0;
        }
        foreach (var s in _seats)
            s.LastDelta = SeatAt(s) - (s.R + _panels[s.Panel].Modes.Displacement(s.Touch));
        _lastFrameAcceleration = 0;
        _lastSurgeAcceleration = 0;
    }

    /// <summary>
    /// One step of a castor's turn (section 14). The wheel's centre trails the kingpin, so turning it moves the patch
    /// across; each bristle is bent by that and by the kingpin's own sideways motion, and carried back through the
    /// patch at the rolling speed, so a bend laid down at the front pulls on the wheel until it leaves at the rear. A
    /// bristle bent past what friction holds at its share of the load slips. The patch's side force pulls the wheel
    /// about the kingpin a trail behind it and twists it by its own moment; the race's friction holds the turn back.
    /// The floor's slope across the tread pushes the wheel down it. Sideways the kingpin rides on the fork's legs and
    /// its head in the race's play; past the play the race's balls take it, and that knock reaches the frame where the
    /// castor stands, the castor's height over the race's diameter times over. Returns the wheel's sideways jerk as
    /// the dipole it radiates.
    /// </summary>
    private double Turn(Wheel w, int i, double tread)
    {
        var sw = w.Swing!;
        double dt = _dt;
        double cos = Math.Cos(sw.Angle), sin = Math.Sin(sw.Angle);
        int last = w.Lanes.Length - 1;
        double downhill = w.Lateral;

        double forward = _speed + sw.Trail * sin * sw.Rate, across = sw.SideRate - sw.Trail * cos * sw.Rate;
        double sideways = -sin * forward + cos * across;
        double rolling = _speed * cos;
        double grip = 0, moment = 0;
        bool slipped = false;
        var bent = sw.Bent;
        double carried = rolling * dt / sw.Spacing;
        // Upwind: the bristle takes over from the one ahead of it in the way the floor moves through the patch.
        double from = 0;
        for (int k = 0; k < Bristles; k++)
        {
            int j = rolling >= 0 ? k : Bristles - 1 - k;
            double before = bent[j];
            // The rubber here is bent by the wheel moving across under it; what reaches it from ahead was bent there.
            double bending = -(sideways + sw.At[j] * sw.Rate);
            double next = before + bending * dt + Math.Abs(carried) * (from - before);
            from = before;
            // Past what static friction holds it slides, and lets go to what sliding friction holds. A stuck bristle
            // is critically damped against the wheel it carries sideways, as ContactSolver's are (Canudas de Wit et
            // al. 1995); a sliding one carries only its friction.
            double load = tread * sw.Share[j] / sw.Grip;
            double f;
            if (Math.Abs(next) > sw.StaticMu * load)
            {
                next = Math.CopySign(sw.KineticMu * load, next);
                f = sw.Grip * next;
                slipped = true;
            }
            else
            {
                double held = sw.StaticMu * load * sw.Grip;
                f = Math.Clamp(sw.Grip * next + sw.Damping * bending, -held, held);
            }
            bent[j] = next;
            grip += f;
            moment += f * sw.At[j];
        }
        if (slipped) _slipping++;

        double side = grip + downhill * cos;
        // The race carries what passes between the frame and the castor, last step's, whichever way it goes.
        double torque = -sw.Trail * side + moment - sw.Friction * Math.Abs(w.Held) * Math.Tanh(sw.Rate / 0.01);
        sw.Rate += torque / sw.Inertia * dt;
        sw.Angle += sw.Rate * dt;
        if (Math.Abs(sw.Angle) > _peakTurn) _peakTurn = Math.Abs(sw.Angle);

        double bend = sw.ForkStiffness * (sw.Side - sw.Head) + sw.ForkDamping * (sw.SideRate - sw.HeadRate);
        double acceleration = (grip * cos + downhill - bend) / sw.Mass;
        sw.SideRate += acceleration * dt;
        sw.Side += sw.SideRate * dt;

        double gap = Math.Abs(sw.Head) - sw.Play;
        double closing = (gap - sw.LastRaceGap) / dt;
        sw.LastRaceGap = gap;
        double race = gap > 0
            ? Force(sw.RaceStiffness, w.JointDamping, gap, closing, 1 / sw.HeadMass + _pointYield[i] * sw.Lever * sw.Lever)
            : 0;
        if (race > 0 && !sw.OnRace) _swings++;
        sw.OnRace = race > 0;
        sw.HeadRate += (bend - Math.Sign(sw.Head) * race) / sw.HeadMass * dt;
        sw.Head += sw.HeadRate * dt;
        // The race tilts onto its balls on one side: the frame's modes take that edge's push where the castor
        // stands; its rigid motion does not, the other edge's weight coming off as much as this one's goes on.
        _frame.Load(i, race * sw.Lever);
        // The hub's modes at its tread are taken for its sideways ones too.
        w.Modes.Load(last / 2, side);

        double jerk = (acceleration - sw.LastSideAcceleration) / dt;
        sw.LastSideAcceleration = acceleration;
        return w.JerkToPascals * jerk;
    }

    private double Step()
    {
        double dt = _dt;
        _s += _speed * dt;
        FramePoints();

        double lift = 0, pitchTorque = 0, rollTorque = 0, twistTorque = 0, surge = 0;
        double travelled = _speed * dt;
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
            w.Lateral = 0;
            for (int l = 0; l < w.Lanes.Length; l++)
            {
                double delta = w.Height[l] + floorDown - (w.W + w.Modes.Displacement(l));
                double closing = (delta - w.LastDelta[l]) / dt;
                w.LastDelta[l] = delta;
                // The floor's slope under the tread, as the wheel's own edge rides it: the push back as it climbs.
                double slope = travelled > 1e-9 ? Math.Clamp((w.Height[l] - w.LastHeight[l]) / travelled, -1, 1) : 0;
                w.LastHeight[l] = w.Height[l];
                if (delta <= 0)
                {
                    w.Touching[l] = false;
                    continue;
                }
                w.Touching[l] = true;
                double force = Force(w.Stiffness, w.Damping, delta, closing, floorYield + w.Modes.InverseMass(l));
                // The rubber's own loss, felt by what the tyre carries: the slow part of the closing speed only.
                w.SlowClosing[l] += (closing - w.SlowClosing[l]) * (1 - Math.Exp(-w.BounceRadians * dt));
                force = Math.Max(0, force + w.Stiffness * Math.Sqrt(delta) * w.HysteresisSeconds * w.SlowClosing[l]);
                if (force <= 0) continue;
                tread += force;
                surge -= force * slope;
                // And the floor's slope across the tread at this lane, which pushes the wheel down it sideways.
                if (w.Lanes.Length > 1)
                {
                    int left = Math.Max(0, l - 1), right = Math.Min(w.Lanes.Length - 1, l + 1);
                    w.Lateral -= force * Math.Clamp((w.Height[right] - w.Height[left]) / (w.Lanes[right] - w.Lanes[left]), -1, 1);
                }
                w.Modes.Load(l, force);
                _floor.Load(floorPoint, -force);
            }
            w.Load = tread;
            if (tread > _peakNewtons) _peakNewtons = tread;
            if (w.Swing is not null) whole += Turn(w, i, tread);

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
            w.Held = held;
            lift += held;
            pitchTorque += held * w.Part.Along;
            rollTorque += held * w.Part.Across;
            twistTorque += held * w.Part.Along * w.Part.Across;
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
            twistTorque -= force * r.Part.Along * r.Part.Across;

            double acceleration = force / r.Mass - Gravity;
            r.Vr += acceleration * dt;
            r.R += r.Vr * dt;
            double jerk = (acceleration - r.LastAcceleration) / dt;
            r.LastAcceleration = acceleration;
            whole += r.JerkToPascals * jerk;
            ridersHeard += r.Modes.Advance();
        }

        // The loose panels: each seat a gap that closes as a rider's does, the panel pressed onto it by its share of
        // its weight; the panels ring after every seat has struck them this step.
        foreach (var s in _seats)
        {
            var panel = _panels[s.Panel].Modes;
            double delta = SeatAt(s) - (s.R + panel.Displacement(s.Touch));
            double closing = (delta - s.LastDelta) / dt;
            s.LastDelta = delta;
            double force = 0;
            if (delta > 0)
            {
                if (!s.Touching)
                {
                    s.Touching = true;
                    _rattles++;
                }
                force = Force(s.Stiffness, s.Damping, delta, closing, s.Yield);
            }
            else
            {
                s.Touching = false;
            }
            panel.Load(s.Touch, force);
            if (s.SeatTouch >= 0) _panels[s.Part.OnPanel].Modes.Load(s.SeatTouch, -force);
            _frame.Load(s.FramePoint, -force * s.Up);
            lift -= force * s.Up;
            surge -= force * s.Forward;
            pitchTorque -= force * (s.Up * s.Part.Along - s.Forward * s.Part.Height);
            rollTorque -= force * s.Up * s.Part.Across;
            twistTorque -= force * s.Up * s.Part.Along * s.Part.Across;
            s.Vr += (force - s.Preload) / s.Mass * dt;
            s.R += s.Vr * dt;
        }
        double looseHeard = 0;
        foreach (var p in _panels) looseHeard += p.Modes.Advance();

        if (_handHolds)
        {
            double held = _z + _handAlong * _pitch, rate = _vz + _handAlong * _pitchRate;
            double hand = _handPreload + HandStiffness * (_handRest - held) - HandDamping * rate;
            lift += hand;
            pitchTorque += hand * _handAlong;
        }
        double frameAcceleration = lift / _frameMass - Gravity;
        double pitchAcceleration = pitchTorque / _pitchInertia, rollAcceleration = rollTorque / _rollInertia;
        double twistAcceleration = (twistTorque - _twistStiffness * _twist - _twistDamping * _twistRate) / _twistInertia;
        _vz += frameAcceleration * dt;
        _z += _vz * dt;
        _pitchRate += pitchAcceleration * dt;
        _pitch += _pitchRate * dt;
        _rollRate += rollAcceleration * dt;
        _roll += _rollRate * dt;
        _twistRate += twistAcceleration * dt;
        _twist += _twistRate * dt;
        // The fixed plates are shaken from their edges by the frame's acceleration where they are fixed; in the plate's
        // own frame that is its mass pushed the other way.
        for (int k = 0; k < _panelKg.Length; k++)
        {
            float along = _pointAlong[_firstPanel + k], across = _pointAcross[_firstPanel + k];
            double shaken = frameAcceleration + along * pitchAcceleration + across * rollAcceleration
                            + (double.IsInfinity(_twistInertia) ? 0 : along * across * twistAcceleration);
            _frame.Load(_firstPanel + k, -_panelKg[k] * shaken);
        }
        double frameJerk = (frameAcceleration - _lastFrameAcceleration) / dt;
        _lastFrameAcceleration = frameAcceleration;
        whole += _frameJerkToPascals * frameJerk;

        double surgeAcceleration = (surge - HandStiffness * _x - HandDamping * _vx) / _surgeMass;
        _vx += surgeAcceleration * dt;
        _x += _vx * dt;
        double surgeJerk = (surgeAcceleration - _lastSurgeAcceleration) / dt;
        _lastSurgeAcceleration = surgeAcceleration;
        whole += _frameJerkToPascals * surgeJerk;

        double frameHeard = _frame.Advance(), floorHeard = _floor.Advance();
        _heardFrame += frameHeard * frameHeard;
        _heardWheels += wheelsHeard * wheelsHeard;
        _heardRiders += ridersHeard * ridersHeard;
        _heardFloor += floorHeard * floorHeard;
        _heardWhole += whole * whole;
        _heardLoose += looseHeard * looseHeard;
        _steps++;
        return HearOnly switch
        {
            "frame" => frameHeard,
            "loose" => looseHeard,
            "floor" => floorHeard,
            "whole" => whole,
            _ => frameHeard + wheelsHeard + ridersHeard + floorHeard + whole + looseHeard,
        };
    }
}
