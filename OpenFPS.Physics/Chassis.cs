using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenFPS.Physics;

// The running gear as data: axles, tyres, which drive, steer and brake, and where the weight is.
// Every number is declared on a real vehicle's preset with its source, so WheelDynamics invents
// nothing (docs/NEXT_BODIES_WHEELS_ROADS.md, stage 3).

/// <summary>How a wheel is braked. Discs on cars; drums behind air on most heavy vehicles.</summary>
public enum BrakeKind { Disc, Drum }

/// <summary>
/// A tyre's size, as moulded on its sidewall: section width in millimetres, the sidewall height as
/// a percentage of that width, and the rim diameter in inches. "205/55R16" is 205 mm wide, a
/// sidewall 55 % of that (112.75 mm), on a 16 inch rim.
/// </summary>
public sealed record TyreSize
{
    public required float WidthMm { get; init; }
    public required float AspectPercent { get; init; }
    public required float RimInches { get; init; }

    /// <summary>
    /// The effective rolling radius over the unloaded radius. The tread belt hardly stretches, so a
    /// radial tyre rolls at about the free radius less a third of its deflection (r_e = R0 - d/3;
    /// Jazar, Vehicle Dynamics: Theory and Application, 2008): 0.98 to 0.99 of R0 for a static
    /// deflection of 3 to 6 %. At 0.98 the 255/40R19 the tread tone assumed rolls at its 0.337 m.
    /// </summary>
    // TODO: confirm r_e = R0 - d/3 against Jazar 2008.
    public float RollingRadiusFactor { get; init; } = 0.98f;

    /// <summary>Half the rim diameter plus the sidewall, metres.</summary>
    public float UnloadedRadiusMetres => RimInches * 0.0254f * 0.5f + WidthMm * AspectPercent / 100f / 1000f;

    /// <summary>Metres travelled per radian of rotation.</summary>
    public float RollingRadiusMetres => UnloadedRadiusMetres * RollingRadiusFactor;

    /// <summary>The construction letter between the aspect and the rim: "R" radial, "ZR" a radial
    /// rated above 240 km/h, "B" bias-belted, "-" or "D" bias. It does not change the size.</summary>
    public string Construction { get; init; } = "R";

    public string Code => string.Create(CultureInfo.InvariantCulture, $"{WidthMm:0.#}/{AspectPercent:0.#}{Construction}{RimInches:0.#}");

    private static readonly Regex Pattern = new(
        @"^\s*(?:P|LT)?(\d+(?:\.\d+)?)\s*/\s*(\d+(?:\.\d+)?)\s*(Z?R|B|D|-)\s*(\d+(?:\.\d+)?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// A size from its sidewall code: "205/55R16", "P225/60R16", "LT245/75R16", "235/35ZR20",
    /// "120/70ZR17", "130/90B16" (a bias-belted motorcycle tyre) or "80/100-21" (a bias dirt tyre).
    /// The load index and speed rating after the size are ignored.
    /// </summary>
    public static TyreSize Parse(string code)
    {
        var m = Pattern.Match(code ?? "");
        if (!m.Success) throw new FormatException($"Not a tyre size: '{code}'. Expected width/aspect R rim, e.g. 205/55R16.");
        return new TyreSize
        {
            WidthMm = float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
            AspectPercent = float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
            Construction = m.Groups[3].Value.ToUpperInvariant(),
            RimInches = float.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture),
        };
    }

    public override string ToString() => Code;
}

/// <summary>
/// A vehicle's suspension as data, by kind (docs/VEHICLE_PARTS.md stage 2). Each wheel's spring is set by
/// the ride frequency over the mass it carries, k = (2 pi f)^2 m (Giaraffa, OptimumG Tech Tip "Springs &amp;
/// Dampers", part one), its damper by a share of critical damping, and the anti-roll bars by the roll
/// gradient. Where a figure is a choice inside a published range, the range is named.
/// </summary>
public sealed record SuspensionSpec
{
    /// <summary>Ride frequency of the front and the rear axle groups, Hz.</summary>
    public required float FrontRideHz { get; init; }
    public required float RearRideHz { get; init; }

    /// <summary>The dampers' share of critical damping, the mean of bump and rebound.</summary>
    public float DampingRatio { get; init; } = 0.3f;

    /// <summary>Rebound damping over bump damping: about two (Milliken and Milliken 1995; three in Gillespie
    /// 1992), so a wheel goes up a bump easily and is held from springing back.</summary>
    public float ReboundOverBump { get; init; } = 2f;

    /// <summary>Wheel travel from standing still to the bump stop, and down to full droop, metres.</summary>
    public float BumpTravelMetres { get; init; } = 0.10f;
    public float ReboundTravelMetres { get; init; } = 0.12f;

    /// <summary>
    /// How far the bump stop is squeezed to carry <see cref="StopLoadFactor"/> times the corner's standing
    /// load, metres; it stiffens as the square of its squeeze, and past twice this it is solid (rising no
    /// faster). The same law tops the wheel out at full droop. Unsourced until stage 3's card.
    /// </summary>
    public float StopMetres { get; init; } = 0.025f;
    public float StopLoadFactor { get; init; } = 3f;

    /// <summary>The mass under the spring at each wheel (the wheel, tyre, hub, brake and part of the arms) as
    /// a share of what the wheel carries standing: 40 kg on a 1,440 kg car's 360 kg corner. Measured
    /// corners: 26 kg (a small car's rear, Analysis of the influence of additional unsprung mass, AAE
    /// journal), 35 kg (a parts breakdown), 47 kg (Schramm and Prokop 2025).</summary>
    public float UnsprungShare { get; init; } = 0.11f;

    /// <summary>One tyre's rolling vertical stiffness, newtons per metre (duals have two).</summary>
    public float TyreRateNPerMetre { get; init; } = 230_000f;

    /// <summary>Body roll per g of lateral acceleration, degrees; the anti-roll bars make it up from the
    /// springs. Null for no bars: the springs' own roll stiffness.</summary>
    public float? RollGradientDegPerG { get; init; }

    /// <summary>
    /// The lowest of the body over the road standing, metres: where it starts to plough deep snow (SnowSinkage). A
    /// sedan's 165 mm, the average of the ride-height table on Wikipedia's "Ride height" (road cars 16 to 17 cm);
    /// sports cars 135 to 140, compact SUVs 190 to 200, SUVs 225.
    /// </summary>
    public float GroundClearanceMetres { get; init; } = 0.165f;

    /// <summary>
    /// A passenger car. Ride: 0.5 to 1.5 Hz for passenger cars, the rear 10 to 20 % above the front for a
    /// flat ride (Giaraffa, OptimumG); 1.2 and 1.35 Hz. Damping 0.3, the passenger car mean (Ślaski).
    /// Travel 100 mm to the stop and 120 mm of droop (a large sedan's, eng-tips). Roll 5 degrees per g
    /// (small passenger cars; large 7, sports 4: suspensionsecrets.co.uk; a 2012 Prius measured 4.4).
    /// Tyre: static 200 to 293 kN/m by size and pressure (Danci, JESI 2025), 269 kN/m (Schramm and Prokop
    /// 2025), less the 10 to 15 % a car tyre loses rolling (Wong, Theory of Ground Vehicles, 1.6).
    /// </summary>
    public static SuspensionSpec Car => new() { FrontRideHz = 1.2f, RearRideHz = 1.35f, RollGradientDegPerG = 5f };

    /// <summary>A sports car: the top of the passenger range, under a sedan racer's 1.5 to 2.0 Hz (OptimumG);
    /// 4 degrees per g (suspensionsecrets.co.uk); 90 mm of travel (a sports coupe measured, ft86club); 135 mm
    /// off the road, the low end of sports cars' average.</summary>
    public static SuspensionSpec Sports => new()
    {
        FrontRideHz = 1.5f, RearRideHz = 1.65f, RollGradientDegPerG = 4f, BumpTravelMetres = 0.09f, ReboundTravelMetres = 0.09f,
        GroundClearanceMetres = 0.135f,
    };

    /// <summary>A pickup or van on leaf springs behind: a multistage leaf at about 1.6 Hz at kerb weight (US
    /// patent, multistage leaf spring), the front 10 % under it. No bars: the springs' own roll. An SUV's 225 mm
    /// off the road.</summary>
    public static SuspensionSpec Pickup => new() { FrontRideHz = 1.45f, RearRideHz = 1.6f, GroundClearanceMetres = 0.225f };

    /// <summary>
    /// A heavy truck: a leaf-sprung steer axle near 1.5 Hz (a leaf-spring truck's body peaks at 1.5 and 3 Hz,
    /// Korea truck vibration survey; body bounce 0.8 to 2.0 Hz, heavy-duty suspension patent) and drive axles
    /// on air at 1 Hz (about 1 Hz for ride quality; 1 to 2 Hz recommended). Truck tyres: 774 to 874 kN/m at
    /// rated load (UMTRI, Wong Table 1.11; Michelin 11R22.5 XZA 831), less the 5 % a truck tyre loses rolling.
    /// Off the road, an SUV's 225 mm, a stand-in until a truck's is found.
    /// </summary>
    public static SuspensionSpec Truck => new() { FrontRideHz = 1.5f, RearRideHz = 1.0f, TyreRateNPerMetre = 790_000f, GroundClearanceMetres = 0.225f };

    /// <summary>A bus on leaf springs all round (a school bus): the leaf truck's 1.5 Hz, and its stand-in clearance.</summary>
    public static SuspensionSpec LeafBus => new() { FrontRideHz = 1.5f, RearRideHz = 1.5f, TyreRateNPerMetre = 790_000f, GroundClearanceMetres = 0.225f };

    /// <summary>A bus on air all round (a transit bus): 1 Hz, damping 0.3 (bus ride comfort studies), and the
    /// truck's stand-in clearance.</summary>
    public static SuspensionSpec AirBus => new() { FrontRideHz = 1.0f, RearRideHz = 1.0f, TyreRateNPerMetre = 790_000f, GroundClearanceMetres = 0.225f };

    /// <summary>A sedan racer without much downforce: 1.5 to 2.0 Hz, 1.0 to 1.8 degrees per g, about 0.7 of
    /// critical (OptimumG). Travel unsourced, held short; clearance the sports car's until a racer's is found.</summary>
    public static SuspensionSpec SedanRacer => new()
    {
        FrontRideHz = 1.8f, RearRideHz = 1.8f, RollGradientDegPerG = 1.5f, DampingRatio = 0.7f,
        BumpTravelMetres = 0.05f, ReboundTravelMetres = 0.05f, GroundClearanceMetres = 0.135f,
    };

    /// <summary>A high-downforce racer: 3.0 to 5.0 Hz, 0.2 to 0.7 degrees per g (OptimumG). Travel unsourced;
    /// clearance the sports car's until a racer's is found.</summary>
    public static SuspensionSpec Downforce => new()
    {
        FrontRideHz = 3.5f, RearRideHz = 3.5f, RollGradientDegPerG = 0.5f, DampingRatio = 0.7f,
        BumpTravelMetres = 0.03f, ReboundTravelMetres = 0.03f, GroundClearanceMetres = 0.135f,
    };
}

/// <summary>One axle: where it is, how wide, what it carries, and what it does.</summary>
public sealed record AxleSpec
{
    /// <summary>
    /// Metres forward of the body's centre. Unset, it is placed from the profile, where the sound rig
    /// puts the axles: the first at <c>VehicleProfile.FrontAxleZ</c>, any other at
    /// <c>VehicleProfile.RearAxleZ</c> plus <see cref="TandemOffset"/>.
    /// </summary>
    public float Z { get; init; } = float.NaN;

    /// <summary>For an axle of a tandem placed from the profile: metres forward (+) or back (-) of the
    /// profile's rear axle position, which is then the middle of the pair.</summary>
    public float TandemOffset { get; init; }

    /// <summary>Contact patch centre to contact patch centre across the axle, metres (duals: the middle
    /// of each pair). Zero is one wheel on the centreline: a motorcycle.</summary>
    public float TrackMetres { get; init; }

    public required TyreSize Tyre { get; init; }

    /// <summary>Tyres at each wheel position: 1, or 2 for duals.</summary>
    public int TyresPerWheel { get; init; } = 1;

    public bool Driven { get; init; }
    public bool Steered { get; init; }
    public BrakeKind Brake { get; init; } = BrakeKind.Disc;

    /// <summary>Wheel positions on this axle: two, or one on the centreline.</summary>
    public int Wheels => TrackMetres > 0f ? 2 : 1;
}

/// <summary>
/// The running gear of a vehicle and where its mass sits. See <c>VehicleProfile.Chassis</c>.
/// </summary>
public sealed record ChassisSpec
{
    /// <summary>Front to back.</summary>
    public required AxleSpec[] Axles { get; init; }

    /// <summary>Height of the centre of gravity, metres. The load transfer: m a h / wheelbase fore and
    /// aft, m a h / track side to side.</summary>
    public float CentreOfGravityHeightMetres { get; init; } = 0.55f;

    /// <summary>The published front/rear weight split: the front axle group's share standing still,
    /// 0..1. Null puts the centre of gravity at the middle of the body.</summary>
    public float? FrontWeightShare { get; init; }

    /// <summary>The centre of gravity, metres forward of the body's centre: rear + share x (front -
    /// rear) between the axle groups' middles; zero without <see cref="FrontWeightShare"/>.</summary>
    public float CentreOfGravityZ
    {
        get
        {
            if (FrontWeightShare is not float share || !Groups(out float front, out float rear)) return 0f;
            return rear + Math.Clamp(share, 0f, 1f) * (front - rear);
        }
    }

    /// <summary>
    /// The middles of the front and rear axle groups: the axles in the front half of the span
    /// between the first and last axle, and the rest. A tandem is one group.
    /// </summary>
    public bool Groups(out float front, out float rear)
    {
        front = rear = 0f;
        if (Axles.Length < 2) return false;
        float hi = Axles.Max(a => a.Z), lo = Axles.Min(a => a.Z), mid = 0.5f * (hi + lo);
        if (hi - lo < 1e-3f) return false;
        front = Axles.Where(a => a.Z > mid).Average(a => a.Z);
        rear = Axles.Where(a => a.Z <= mid).Average(a => a.Z);
        return true;
    }

    /// <summary>This chassis with every axle placed (see <see cref="AxleSpec.Z"/>): the first where the
    /// vehicle says its front axle is, any other at its rear axle plus the axle's own tandem offset.</summary>
    /// <param name="frontAxleZ">The front axle, metres ahead of the body's middle.</param>
    /// <param name="rearAxleZ">The rear axle, metres ahead of the body's middle (negative).</param>
    public ChassisSpec PlacedOn(float frontAxleZ, float rearAxleZ)
    {
        if (Axles.All(a => !float.IsNaN(a.Z))) return this;
        var placed = new AxleSpec[Axles.Length];
        for (int i = 0; i < Axles.Length; i++)
        {
            var a = Axles[i];
            placed[i] = float.IsNaN(a.Z) ? a with { Z = i == 0 ? frontAxleZ : rearAxleZ + a.TandemOffset } : a;
        }
        return this with { Axles = placed };
    }

    /// <summary>
    /// Full lock from a published turning circle: the outer front wheel runs on the circle, so with
    /// R its radius, L the wheelbase and t the front track, the rear axle's middle turns about a
    /// radius sqrt(R^2 - L^2) - t/2, and the steering angle of a single wheel at the front axle's
    /// middle that gives it is atan(L / that) (Gillespie 1992, chapter 6). Kerb-to-kerb circles,
    /// measured at the tyres.
    /// </summary>
    public static float LockFromTurningCircle(float diameterMetres, float wheelbaseMetres, float frontTrackMetres)
    {
        float r = 0.5f * diameterMetres;
        float rear = MathF.Sqrt(MathF.Max(1e-3f, r * r - wheelbaseMetres * wheelbaseMetres)) - 0.5f * frontTrackMetres;
        return MathF.Atan(wheelbaseMetres / MathF.Max(0.1f, rear));
    }

    /// <summary>Road-wheel angle at full lock, radians.</summary>
    public float MaxSteerAngleRad { get; init; } = 0.61f;

    /// <summary>The front axle's share of the roll stiffness, 0..1: how the lateral load transfer
    /// divides between the axles. Null when unpublished: it divides by the static axle loads.</summary>
    public float? FrontRollStiffnessShare { get; init; }

    /// <summary>
    /// Yaw moment of inertia over m a b, with a and b the distances from the centre of gravity to the
    /// front and rear axles: the "dynamic index" of Milliken and Milliken (Race Car Vehicle Dynamics,
    /// 1995, chapter 5), close to 1 for most passenger cars.
    /// </summary>
    public float YawInertiaIndex { get; init; } = 1f;

    /// <summary>
    /// How much of true Ackermann geometry the steering has, 0 (parallel) to 1 (each front wheel
    /// turned about the rear axle's turning centre). Road cars are built close to Ackermann so the
    /// front tyres do not scrub at parking speed (Gillespie, Fundamentals of Vehicle Dynamics, 1992,
    /// chapter 6).
    /// </summary>
    public float Ackermann { get; init; } = 1f;

    /// <summary>Its springs, dampers and stops, and the tyres' own spring (<see cref="Physics.Suspension"/>).
    /// A passenger car's unless the preset says what it is.</summary>
    public SuspensionSpec Suspension { get; init; } = SuspensionSpec.Car;

    /// <summary>
    /// A chassis for a vehicle that declares none, from what it does declare: two axles at its axle
    /// positions, rear-wheel drive, a track of <see cref="DefaultTrackOverWidth"/> of its width, the
    /// centre of gravity mid-body, and the 255/40R19 (0.337 m rolling radius) the tyre tone assumed.
    /// Drums above five tonnes, discs below, as the brake squeal had it.
    /// </summary>
    /// <param name="tyreCount">Its tyres on the road.</param>
    /// <param name="widthMetres">Its body's width.</param>
    /// <param name="massKg">Its mass.</param>
    public static ChassisSpec Default(int tyreCount, float widthMetres, float massKg)
    {
        bool single = tyreCount <= 2;
        float track = single ? 0f : widthMetres * DefaultTrackOverWidth;
        var tyre = TyreSize.Parse("255/40R19");
        var brake = massKg > 5000f ? BrakeKind.Drum : BrakeKind.Disc;
        return new ChassisSpec
        {
            Axles = new[]
            {
                new AxleSpec { TrackMetres = track, Tyre = tyre, Steered = true, Brake = brake },
                new AxleSpec { TrackMetres = track, Tyre = tyre, Driven = true, Brake = brake,
                               TyresPerWheel = single ? 1 : Math.Max(1, (tyreCount - 2) / 2) },
            },
        };
    }

    /// <summary>Track over body width where nothing better is known: the mean of the cars whose tracks
    /// and widths are both published among the presets (0.85).</summary>
    public const float DefaultTrackOverWidth = 0.85f;

    /// <summary>The effective wheelbase of a placed chassis (<see cref="PlacedOn"/>), metres: middle of
    /// the front axle group to middle of the rear; a tandem counts as the point between its pair.</summary>
    public float Wheelbase => Groups(out float front, out float rear) ? front - rear : 0f;

    /// <summary>Tyres on steered axles: the front tyre voice's share of the rolling noise.</summary>
    public int SteeredTyres => Axles.Where(a => a.Steered).Sum(a => a.Wheels * a.TyresPerWheel);

    /// <summary>The axle whose brakes do most of the stopping: the front one.</summary>
    public BrakeKind MainBrake => Axles.Length > 0 ? Axles[0].Brake : BrakeKind.Disc;
}
