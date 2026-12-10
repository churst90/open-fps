using System.Numerics;
using OpenFPS.Materials;

namespace OpenFPS.Physics;

/// <summary>
/// A body as the air feels it (docs/PHYSICS_BOUNDARY.md 5.2 and 18.20): its box, the way it is
/// pointed and the way it moves. <see cref="Centre"/> is the box's middle, not its feet, so a bus
/// stands with half its height between its middle and the road.
/// </summary>
public readonly record struct AirMover(int Id, Vector3 Centre, Vector3 Size, float Heading, Vector3 Velocity)
{
    /// <summary>Along the ground, m/s: reversing reads the same as going forward.</summary>
    public float Speed => MathF.Sqrt(Velocity.X * Velocity.X + Velocity.Z * Velocity.Z);

    /// <summary>What it pushes aside: width times height, m².</summary>
    public float FrontalArea => MathF.Max(0f, Size.X) * MathF.Max(0f, Size.Y);

    /// <summary>
    /// A body from what its host knows of it: its box's centre, size, its long axis (radians
    /// clockwise from north) and its velocity. Anything not finite is dropped rather than passed on
    /// to a field that every reader trusts.
    /// </summary>
    public static AirMover Of(int id, Vector3 centre, Vector3 size, float heading, Vector3 velocity)
    {
        if (!float.IsFinite(centre.X) || !float.IsFinite(centre.Y) || !float.IsFinite(centre.Z)
            || !float.IsFinite(size.X) || !float.IsFinite(size.Y) || !float.IsFinite(size.Z)
            || !float.IsFinite(heading) || !float.IsFinite(velocity.X) || !float.IsFinite(velocity.Y)
            || !float.IsFinite(velocity.Z))
            return default;
        return new(id, centre, new Vector3(MathF.Max(0f, size.X), MathF.Max(0f, size.Y), MathF.Max(0f, size.Z)),
                   heading, velocity);
    }
}

/// <summary>
/// One world's moving air (docs/PHYSICS_BOUNDARY.md 5.2 and 18.20): the weather's wind, plus the
/// disturbances of the moving bodies near the listeners. It is a list of analytic movers, not a
/// fluid grid: a body pushes air aside as it comes, drags a wake behind it, and the two are summed
/// into the one <see cref="AirSample"/> a reader asks for.
///
/// The wake is the block vehicle's measured momentum wake: its velocity falls as (H/d)^0.75 behind
/// the body and its turbulence as (H/d)^0.5 (Eskridge and Thompson, EPA Fluid Modeling Report 13),
/// with the lateral spread a Gaussian widening with distance. The side gust is fitted to the pickup
/// measured by Lubitz and Rubie (CSME 2018): 2.0 m/s at a 1.35 m clearance when the pickup passes at
/// 14.8 m/s. The pressure is the body's dynamic pressure times a blunt nose's coefficient ahead and a
/// suction beside and in the wake.
///
/// Everything is a function of the mover's box, velocity and the sample point: no clock, no stored
/// history and no shared random. The unsteady buffet is value noise seeded by the map and the body's
/// id, so the same bodies at the same poses give the same air on every machine.
/// </summary>
public sealed class AirField
{
    /// <summary>Below this a body makes no wake worth the arithmetic, m/s.</summary>
    public const float MinimumSpeed = 0.5f;

    /// <summary>The furthest a mover is felt, m: beyond this the wake is under half a metre a second
    /// and the side gust under a hundredth.</summary>
    public const float MaxReachMetres = 80f;

    /// <summary>The side gust's gain, fitted to Lubitz and Rubie's pickup: 2.0 m/s at 1.35 m for
    /// 14.8 m/s, with the softening length below.</summary>
    private const float SideGain = 1.385f;

    /// <summary>The wake's strength at a body height behind the tail: 0.35 of the body's speed.</summary>
    private const float WakeGain = 0.35f;

    /// <summary>The wake's measured decay with distance behind the body.</summary>
    private const float WakeExponent = 0.75f;

    /// <summary>The share of the wake's speed that is sideways buffet.</summary>
    private const float WakeBuffetShare = 0.35f;

    /// <summary>The body's dynamic pressure: a blunt nose ahead, a suction beside and behind.</summary>
    private const float NosePressureCoefficient = 0.7f;
    private const float SidePressureCoefficient = 0.25f;
    private const float WakePressureCoefficient = 0.2f;

    /// <summary>Air density the vehicle figures were measured in (the ICAO day's 1.225 kg/m³).</summary>
    private static float Density => Air.Standard.Density;

    private readonly List<AirMover> _movers = new(64);

    /// <summary>The map's seed for the buffet: stable across machines, made from the map id.</summary>
    public uint Seed { get; }

    public AirField(uint seed) => Seed = seed;

    /// <summary>The movers this field sums. The host fills it near its listeners, by id.</summary>
    public IReadOnlyList<AirMover> Movers => _movers;

    public int Count => _movers.Count;

    public void Clear() => _movers.Clear();

    public void Add(in AirMover mover)
    {
        if (mover.Speed > MinimumSpeed && mover.FrontalArea > 0f) _movers.Add(mover);
    }

    /// <summary>
    /// How far from a mover's middle its air can still reach <paramref name="speed"/>, m: the wake's measured
    /// decay solved for the distance behind its tail, or the side gust's inverse square beside it, whichever is
    /// further, from half the body's diagonal (its furthest corner at any heading), and never past
    /// <see cref="MaxReachMetres"/>. A reader that wants only the air over a threshold asks no point beyond it.
    /// </summary>
    public static float FeltWithin(in AirMover mover, float speed)
    {
        float moving = mover.Speed;
        if (!(moving > MinimumSpeed) || !(speed > 0f)) return 0f;
        float height = MathF.Max(0.3f, mover.Size.Y);
        float half = 0.5f * MathF.Sqrt(mover.Size.X * mover.Size.X + mover.Size.Z * mover.Size.Z);
        float wake = moving * WakeGain > speed ? height * MathF.Pow(moving * WakeGain / speed, 1f / WakeExponent) : 0f;
        float side = MathF.Sqrt(moving * SideGain * mover.FrontalArea / (2f * MathF.PI * speed));
        return MathF.Min(MaxReachMetres, half + MathF.Max(wake, side));
    }

    /// <summary>
    /// A stable map seed: FNV-1a over the map id, not <see cref="string.GetHashCode()"/>, which is
    /// salted afresh every process and would make two servers' air differ.
    /// </summary>
    public static uint SeedOf(string mapId)
    {
        uint h = 2166136261u;
        foreach (char c in mapId)
        {
            h ^= c;
            h *= 16777619u;
        }
        return h;
    }

    /// <summary>
    /// The air at <paramref name="at"/> (engine x east, y up, z north), at a height over the ground,
    /// at a moment: the weather's sample plus every mover's disturbance. Allocation-free. With no
    /// movers it is exactly <see cref="AirSample.Of"/>, so a reader's weather-only answer cannot move.
    /// </summary>
    public AirSample Sample(WindWeather weather, Vector3 at, float heightAboveGround, double seconds)
    {
        var air = AirSample.Of(weather, at, heightAboveGround, seconds);
        if (_movers.Count == 0) return air;

        Vector3 velocity = air.Velocity;
        float turbulence = air.Turbulence;
        float pressure = air.PressureDeviationPa;
        bool any = false;

        foreach (var mover in _movers)
            any |= Disturb(mover, at, ref velocity, ref turbulence, ref pressure);

        return any
            ? new AirSample(at, seconds, velocity, Math.Clamp(turbulence, 0f, 1f), pressure)
            : air;
    }

    /// <summary>
    /// The movers' air alone at a point, m/s: what <see cref="Sample"/> adds to the weather, without the weather's
    /// own field, for a reader that already holds the weather (the litter's coarse air) and asks many points.
    /// </summary>
    public Vector3 VelocityOf(Vector3 at)
    {
        Vector3 velocity = Vector3.Zero;
        float turbulence = 0f, pressure = 0f;
        foreach (var mover in _movers) Disturb(mover, at, ref velocity, ref turbulence, ref pressure);
        return velocity;
    }

    /// <summary>
    /// Whether a mover's air at a point can reach a speed, m/s: a bound over what <see cref="VelocityOf"/> would
    /// add, from the same terms with the box's half extent taken as half its diagonal every way round, the most it
    /// can reach at any heading to its way (so every gap is at most the true one), and every shape at its largest. A reader asking many points skips most of them for a few
    /// multiplies instead of the whole field; false is never wrong, true may be. With a margin, m, the answer holds
    /// for every point within it of <paramref name="at"/> across the ground, so a whole cell is asked at once.
    /// </summary>
    public static bool Reaches(in AirMover mover, Vector3 at, float speed, float margin = 0f)
    {
        float moving = mover.Speed;
        if (!(moving > MinimumSpeed)) return false;
        float dx = at.X - mover.Centre.X, dz = at.Z - mover.Centre.Z;
        float far = MaxReachMetres + margin;
        if (!(dx * dx + dz * dz < far * far)) return false;
        float height = MathF.Max(0.3f, mover.Size.Y);
        float half = 0.5f * MathF.Sqrt(mover.Size.X * mover.Size.X + mover.Size.Z * mover.Size.Z);
        float least = 0.5f * MathF.Min(mover.Size.X, mover.Size.Z);
        float along = (dx * mover.Velocity.X + dz * mover.Velocity.Z) / moving;
        float side = (dx * mover.Velocity.Z - dz * mover.Velocity.X) / moving;
        float aheadGap = MathF.Max(0f, along - half - margin);
        float behindGap = MathF.Max(0f, -along - half - margin);
        float sideGap = MathF.Max(0f, MathF.Abs(side) - half - margin);
        float soft = 0.5f * height;
        float strength = moving * SideGain * mover.FrontalArea
                       / (2f * MathF.PI * (aheadGap * aheadGap + behindGap * behindGap + sideGap * sideGap + soft * soft));
        float shape = MathF.Exp(-Square(aheadGap / (0.7f * height)) - Square(behindGap / (0.9f * height))
                                - Square(sideGap / (0.9f * height)));
        float most = strength * (shape + (along + margin > -half ? 1f : 0f));
        if (most >= speed) return true;
        if (along - margin >= least) return false;
        // The wake: nearest the body it may be, and as wide as its true gap behind could make it.
        float spread = MathF.Max(0.2f, half + 0.18f * MathF.Max(0f, margin - along - least));
        float wake = moving * WakeGain * MathF.Pow(height / MathF.Max(behindGap, 0.75f * height), WakeExponent)
                   * MathF.Exp(-Square(MathF.Max(0f, MathF.Abs(side) - margin) / spread));
        return most + wake * (1f + WakeBuffetShare) >= speed;
    }

    /// <summary>One mover's push, wake and pressure added at a point; false when it is too slow or too far to add any.</summary>
    private bool Disturb(in AirMover mover, Vector3 at, ref Vector3 velocity, ref float turbulence, ref float pressure)
    {
        float speed = mover.Speed;
        if (!(speed > MinimumSpeed)) return false;
        Vector3 delta = at - mover.Centre;
        float far = delta.LengthSquared();
        if (!(far < MaxReachMetres * MaxReachMetres)) return false;

        float area = mover.FrontalArea;
        float height = MathF.Max(0.3f, mover.Size.Y);
        float halfHeight = height * 0.5f;
        Vector3 forward = new(mover.Velocity.X / speed, 0f, mover.Velocity.Z / speed);
        Vector3 right = new(forward.Z, 0f, -forward.X);
        float along = Vector3.Dot(delta, forward);
        float side = Vector3.Dot(delta, right);
        float up = delta.Y;

        // The box's half extents along the way it moves: a long body seen side-on is wider.
        float cos = MathF.Cos(mover.Heading), sin = MathF.Sin(mover.Heading);
        Vector3 bodyForward = new(sin, 0f, cos), bodyRight = new(cos, 0f, -sin);
        float cs = MathF.Abs(Vector3.Dot(bodyForward, forward));
        float sn = MathF.Abs(Vector3.Dot(bodyRight, forward));
        float halfAlong = 0.5f * (mover.Size.Z * cs + mover.Size.X * sn);
        float halfSide = 0.5f * (mover.Size.X * cs + mover.Size.Z * sn);

        float aheadGap = along - halfAlong;
        float behindGap = -along - halfAlong;
        float sideGap = MathF.Abs(side) - halfSide;
        float downGap = MathF.Abs(up) - halfHeight;
        float axialGap = MathF.Max(0f, MathF.Max(aheadGap, behindGap));
        float lateralGap = MathF.Max(0f, sideGap);
        float verticalGap = MathF.Max(0f, downGap);

        // The body's nearest point, softened by half its height so the face is not a singularity.
        float soft = 0.5f * height;
        float near = MathF.Sqrt(lateralGap * lateralGap + axialGap * axialGap + verticalGap * verticalGap);
        float reach = MathF.Sqrt(near * near + soft * soft);
        float strength = speed * SideGain * area / (2f * MathF.PI * reach * reach);

        // Beside and ahead: air leaves the face it meets, sideways and forward.
        if (aheadGap > 0f || sideGap > 0f)
        {
            float sideShape = MathF.Exp(-Square(aheadGap > 0f ? aheadGap / (0.7f * height) : 0f))
                            * MathF.Exp(-Square(behindGap > 0f ? behindGap / (0.9f * height) : 0f))
                            * MathF.Exp(-Square(sideGap > 0f ? sideGap / (0.9f * height) : 0f));
            if (side != 0f) velocity += right * (MathF.Sign(side) * strength * sideShape);
            if (aheadGap > 0f)
            {
                float forwardShare = aheadGap / MathF.Max(0.1f, near + soft);
                velocity += forward * (strength * forwardShare);
            }
        }

        // Behind: the measured momentum wake, dragged along the body's way and widening.
        if (behindGap > 0f)
        {
            float decayDistance = MathF.Max(behindGap, 0.75f * height);
            float decay = MathF.Pow(height / decayDistance, WakeExponent);
            float spread = halfSide + 0.18f * behindGap;
            float lateral = MathF.Exp(-Square(side / MathF.Max(0.2f, spread)));
            float vertical = MathF.Exp(-Square(up / MathF.Max(0.3f, 0.6f * height + 0.1f * behindGap)));
            float wake = speed * WakeGain * decay * lateral * vertical;
            velocity += forward * wake;
            float buffet = wake * WakeBuffetShare
                         * Noise(along / height, side / MathF.Max(0.2f, spread), up / height,
                                 mover.Id, Seed);
            velocity += right * buffet;
            turbulence = MathF.Min(1f, turbulence + 0.5f * wake / MathF.Max(1f, speed));
        }

        // Pressure: a positive pulse at the nose, a suction beside and in the wake.
        float q = 0.5f * Density * speed * speed;
        if (aheadGap > 0f)
            pressure += q * NosePressureCoefficient
                      * MathF.Exp(-Square(near / MathF.Max(0.3f, 0.7f * height)));
        if (sideGap > 0f)
            pressure -= q * SidePressureCoefficient
                      * MathF.Exp(-Square(near / MathF.Max(0.3f, 0.9f * height)));
        if (behindGap > 0f)
        {
            float lateral = MathF.Exp(-Square(side / MathF.Max(0.2f, halfSide + 0.18f * behindGap)));
            float vertical = MathF.Exp(-Square(up / MathF.Max(0.3f, 0.6f * height + 0.1f * behindGap)));
            pressure -= q * WakePressureCoefficient
                      * MathF.Pow(height / MathF.Max(0.5f * height, behindGap), 1.5f)
                      * lateral * vertical;
        }
        return true;
    }

    private static float Square(float v) => v * v;

    /// <summary>Value noise in three dimensions, zero mean and about unit variance, from the map's
    /// seed and the body's id: the wake's buffet is the same on every machine with the same bodies.</summary>
    private static float Noise(float u, float v, float w, int id, uint seed)
    {
        double fu = Math.Floor(u), fv = Math.Floor(v), fw = Math.Floor(w);
        int iu = (int)(long)fu, iv = (int)(long)fv, iw = (int)(long)fw;
        float tu = Ease((float)(u - fu)), tv = Ease((float)(v - fv)), tw = Ease((float)(w - fw));
        float Plane(int k)
        {
            float a = Lattice(iu, iv, k, id, seed), b = Lattice(iu + 1, iv, k, id, seed);
            float c = Lattice(iu, iv + 1, k, id, seed), d = Lattice(iu + 1, iv + 1, k, id, seed);
            float top = a + (b - a) * tu, bottom = c + (d - c) * tu;
            return top + (bottom - top) * tv;
        }
        float p0 = Plane(iw), p1 = Plane(iw + 1);
        // Two octaves would be prettier; one is enough for a buffet and cheap where a reader asks.
        return (p0 + (p1 - p0) * tw) * 1.1547f;
    }

    private static float Ease(float t) => t * t * (3f - 2f * t);

    private static float Lattice(int i, int j, int k, int id, uint seed)
    {
        uint h = seed ^ (uint)i * 0x9E3779B1u ^ (uint)j * 0x85EBCA77u ^ (uint)k * 0x27D4EB2Fu
               ^ (uint)id * 0xC2B2AE3Du;
        h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
        return (h & 0xFFFFFF) / (float)0x7FFFFF - 1f;
    }
}
