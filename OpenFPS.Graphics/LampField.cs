using System.Numerics;
using OpenFPS.Geometry;
using OpenFPS.Materials;

namespace OpenFPS.Graphics;

/// <summary>
/// Every lamp in a world, and which of them the picture draws from where the eye is (docs/GRAPHICS.md 7.1, stage 3
/// step 6). Filament draws a few shadowed spot lights well and a city's worth not at all, so the ones that light the
/// eye's surroundings most are drawn: those whose pool of light it can see first, by the light the pool sends it, then
/// those behind something, which still light the floor round a corner. Pure, so it runs on a niced thread.
/// </summary>
public sealed class LampField
{
    /// <summary>How many lamps are drawn at once, each with its own shadow map.</summary>
    public const int Drawn = 16;

    /// <summary>How many of the brightest are asked whether the eye can see them: rays are the cost.</summary>
    public const int Sighted = 64;

    /// <summary>How many of the nearest fittings have their pools found, ranked by the fitting first: each is 66 rays.</summary>
    public const int Landing = 128;

    /// <summary>One entity that may carry lamps, as the client's snapshot has it.</summary>
    public readonly record struct Fixture(int Id, string PrefabId, Vector3 At, Quaternion Turn, Vector3 Size);

    /// <summary>The lamps drawn from one place, and the light the ones in sight put where the eye stands, lux: on a level
    /// floor, as the daylight's is measured.</summary>
    public sealed record Lit(IReadOnlyList<Lamp> Lamps, double EyeLux)
    {
        /// <summary>The ids of drawn lamps too faint beside the daylight at the eye to show a shadow: drawn without a shadow map.</summary>
        public IReadOnlySet<int> Faint { get; init; } = new HashSet<int>();

        /// <summary>What the pools in sight send to the eye, lux (<see cref="Lamp.PoolToEye"/>: matt, by the landed surface's reflectance, at the angle the eye sees them): an incident meter at the eye facing the view; 0 when none is in sight.</summary>
        public double PoolLux { get; init; }

        /// <summary>The colour of the light those lamps send, linear sRGB with luminance 1: their fittings' colours (<see cref="Luminaire.Kelvin"/>) weighted by the light each pool sends to the eye; white when none is in sight.</summary>
        public Vector3 Colour { get; init; } = Vector3.One;
    }

    /// <summary>
    /// The share of the daylight on the eye below which a lamp's pool shows no shadow: one step of an 8-bit display, so
    /// its shadow map would change no pixel. Each shadowed lamp is another pass over what is near it, and at noon the
    /// sixteen nearest rooms' lamps were two thirds of the frame (2026-12-11, 15 to 37 ms on the GPU at 2560x1600).
    /// </summary>
    public const double ShadowDaylightShare = 1.0 / 256.0;

    /// <summary>No lamps on, nothing on the eye.</summary>
    public static readonly Lit None = new(Array.Empty<Lamp>(), 0.0);

    /// <summary>Every lamp, as the fixtures lay them out.</summary>
    public IReadOnlyList<Lamp> All { get; }

    private readonly LampReach? _reach;
    private readonly RoomCells? _cells;

    // Each lamp's landing as found against the world it was cast in, NaN until it is needed. Lamps do not move and the
    // rays see only what does not, so one cast serves until the world is another.
    private double[] _landing, _axis, _albedo;
    private Vector3[] _normal;
    private TriangleWorld? _landingWorld;

    /// <summary>The fittings the lamps hang in, one for each entity that carries lamps, as <see cref="LampFittings"/> draws them.</summary>
    public IReadOnlyList<LampFittings.Fitting> Fittings { get; }

    private LampField(List<Lamp> all, List<LampFittings.Fitting> fittings, LampReach? reach, RoomCells? cells)
    {
        All = all;
        Fittings = fittings;
        _reach = reach;
        _cells = cells;
        _landing = Fresh(all.Count);
        _axis = Fresh(all.Count);
        _albedo = new double[all.Count];
        _normal = new Vector3[all.Count];
    }

    private static double[] Fresh(int count)
    {
        var landing = new double[count];
        Array.Fill(landing, double.NaN);
        return landing;
    }

    /// <summary>How many rings of rays cross the cone, out to its outer edge, and how many rays round each.</summary>
    public const int ReachRings = 8, ReachSpokes = 8;

    /// <summary>
    /// The share of the light Filament's falloff window may take where the cone lands farthest, 0.356: the window is
    /// (1 - (d/r)^4)^2, so the drawn reach is that landing over (1 - sqrt(0.644))^(1/4), 1.5 times it. It was 0.1 (2.1
    /// times) until the shadow passes, which Filament cuts at the same radius, made the reach the cost of the night.
    /// </summary>
    public const double WindowLoss = 0.356;

    /// <summary>
    /// How far a lamp's light is drawn in <paramref name="world"/>, metres: rays across its cone, ring by ring out to
    /// the outer edge, stop at the first face they meet of anything that does not move and is not glass, leaves or the
    /// lamp's own entity; the farthest of them that
    /// still puts more than <see cref="Lamp.FadeLux"/> where it lands, with the falloff window losing no more than
    /// <see cref="WindowLoss"/> there, sets the reach. A ray that meets nothing reaches the fitting's inverse-square
    /// cut. A street light's cone lands on the road a few tens of metres out; past that it lights only what is under
    /// the ground. 0 with no world.
    /// </summary>
    public static double Reach(in Lamp lamp, TriangleWorld? world)
    {
        if (world == null) return 0.0;
        var f = lamp.Fitting;
        double cut = f.FalloffMetres;
        var axis = Vector3.Normalize(lamp.Axis);
        var side = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        var up = Vector3.Cross(side, axis);
        var through = new Opaque(lamp.Id);
        double farthest = 0.0;
        for (int ring = 0; ring <= ReachRings; ring++)
        {
            double angle = f.OuterDegrees * Math.PI / 180.0 * ring / ReachRings;
            double profile = f.Profile(Math.Cos(angle));
            if (profile <= 0.0) continue;
            int spokes = ring == 0 ? 1 : ReachSpokes;
            for (int k = 0; k < spokes; k++)
            {
                double turn = 2.0 * Math.PI * k / spokes;
                var dir = Vector3.Normalize(axis * (float)Math.Cos(angle)
                    + (side * (float)Math.Cos(turn) + up * (float)Math.Sin(turn)) * (float)Math.Sin(angle));
                if (!world.Closest(lamp.At, dir, (float)cut, GeometryLayers.Acoustics, RayFaces.Front, ref through, out var hit))
                    return cut;
                double d = Math.Max(hit.T, 1e-3);
                // Lit at all where it lands, on a surface facing the lamp: the most it can put there.
                if (f.Candela * profile / (d * d) > Lamp.FadeLux) farthest = Math.Max(farthest, d);
            }
        }
        double reach = farthest / Math.Pow(1.0 - Math.Sqrt(1.0 - WindowLoss), 0.25);
        return Math.Clamp(reach, 1e-3, cut);
    }

    /// <summary>
    /// How far along its axis a lamp's light lands in <paramref name="world"/>, metres, stopped as <see cref="Reach"/>'s
    /// rays are; 0 when it meets nothing within the fitting's inverse-square cut or there is no world, and the pool is
    /// taken at the fitting.
    /// </summary>
    public static double AxisLanding(in Lamp lamp, TriangleWorld? world) => AxisLanding(lamp, world, out _, out _);

    /// <summary>The landing as above, with the face's normal and the reflectance its material gives (zero when nothing is hit).</summary>
    public static double AxisLanding(in Lamp lamp, TriangleWorld? world, out Vector3 normal, out double albedo)
    {
        normal = Vector3.Zero;
        albedo = 0.0;
        if (world == null) return 0.0;
        var through = new Opaque(lamp.Id);
        if (!world.Closest(lamp.At, Vector3.Normalize(lamp.Axis), (float)lamp.Fitting.FalloffMetres, GeometryLayers.Acoustics,
                           RayFaces.Front, ref through, out var hit))
            return 0.0;
        normal = hit.Normal;
        // As SkyMap and CoveredDaylight take it: the card's colour's luma, less what a metal does not scatter.
        var card = LightCards.Of(world.SurfaceOf(hit).Material);
        albedo = Vector3.Dot(card.Color * (1f - card.Metallic), new Vector3(0.2126f, 0.7152f, 0.0722f));
        return Math.Max(hit.T, 1e-3);
    }

    // What a lamp's light stops at: anything but glass, leaves and the lamp's own pole or room.
    private readonly struct Opaque : IGeometryFilter
    {
        private readonly int _own;
        public Opaque(int own) => _own = own;
        public bool Accept(int owner, in Surface surface)
            => owner != _own && (surface.Flags & (SurfaceFlags.Glass | SurfaceFlags.Foliage)) == 0;
    }

    /// <summary>The lamp at <paramref name="index"/> with its landing cast in <paramref name="world"/>.</summary>
    private Lamp Landed(int index, TriangleWorld? world)
    {
        var lamp = All[index];
        if (world == null) return lamp;
        if (!ReferenceEquals(world, _landingWorld))
        {
            _landing = Fresh(All.Count);
            _axis = Fresh(All.Count);
            _albedo = new double[All.Count];
            _normal = new Vector3[All.Count];
            _landingWorld = world;
        }
        var landing = _landing;
        var axis = _axis;
        if (double.IsNaN(landing[index])) landing[index] = Reach(lamp, world);
        if (double.IsNaN(axis[index])) axis[index] = AxisLanding(lamp, world, out _normal[index], out _albedo[index]);
        return lamp with { LandingMetres = landing[index], AxisMetres = axis[index], PoolNormal = _normal[index], PoolAlbedo = _albedo[index] };
    }

    // Equal lux is common where stacked panels share one pool: sort by the lamp's own place so an unstable sort's
    // permutation cannot make the chosen set flip as the eye moves.
    private int Rank((int Index, double Lux) a, (int Index, double Lux) b)
    {
        int c = b.Lux.CompareTo(a.Lux);
        if (c != 0) return c;
        var p = All[a.Index];
        var q = All[b.Index];
        c = p.Id.CompareTo(q.Id);
        if (c != 0) return c;
        c = p.At.X.CompareTo(q.At.X);
        if (c != 0) return c;
        c = p.At.Y.CompareTo(q.At.Y);
        if (c != 0) return c;
        c = p.At.Z.CompareTo(q.At.Z);
        return c != 0 ? c : a.Index.CompareTo(b.Index);
    }

    /// <summary>The lamps the fixtures carry; anything not a lamp is passed over. Building lamps use <paramref name="reach"/> when given.</summary>
    public static LampField From(IEnumerable<Fixture> fixtures, LampReach? reach = null, RoomCells? cells = null)
    {
        var all = new List<Lamp>();
        var fittings = new List<LampFittings.Fitting>();
        foreach (var f in fixtures)
        {
            int start = all.Count;
            Lamps.Of(f.Id, f.PrefabId, f.At, f.Turn, f.Size, all);
            var installation = Lamps.InstallationOf(f.PrefabId);
            bool room = installation != null && installation.PrefabId != "lights_parking" && reach?.For(f.Id) != null;
            if (room)
                for (int k = start; k < all.Count; k++) all[k] = all[k] with { Building = true };
            if (LampFittings.Of(f.Id, f.PrefabId, f.At, f.Turn, f.Size) is { } fitting) fittings.Add(fitting);
        }
        return new LampField(all, fittings, reach, cells);
    }

    /// <summary>
    /// Whether a lamp is lit: a street light by its photocell in <paramref name="ambientLux"/>, the light on a level
    /// surface outdoors, and in the morning or not; a room's lights always.
    /// </summary>
    public static bool IsOn(in Lamp lamp, double ambientLux, bool morning)
        => !lamp.Photocell || Photocell.IsOn(lamp.Id, ambientLux, morning);

    /// <summary>The lamps lit in <paramref name="ambientLux"/>, as <see cref="IsOn"/> decides each.</summary>
    public List<Lamp> On(double ambientLux, bool morning)
    {
        var on = new List<Lamp>();
        foreach (var lamp in All)
            if (IsOn(lamp, ambientLux, morning)) on.Add(lamp);
        return on;
    }

    /// <summary>How far above the floor the rays to the fittings start, metres: clear of the floor's own face.</summary>
    private const float StandingRayMetres = 0.05f;

    /// <summary>
    /// Where the eye stands: the floor under it, or the eye itself with no world or no floor. The eye adapts to the
    /// light it stands in, which is what the floor round it shows; a panel just over the head lights the eye far more
    /// than anything it looks at (12-10: under a garage's 2.5 m ceiling the light on the eye was 8 640 lux and the
    /// garage drew black).
    /// </summary>
    private static Vector3 Ground(Vector3 eye, TriangleWorld? world, ref AcceptAll accept)
    {
        if (world == null) return eye;
        float floor = world.FloorAt(eye.X, eye.Z, eye.Y, GeometryLayers.Physical, ref accept, out _);
        return floor > -999f ? new Vector3(eye.X, floor, eye.Z) : eye;
    }

    /// <summary>
    /// The lamps to draw at <paramref name="eye"/> and the light the ones in sight put on the floor under it. With no
    /// world every lamp counts as seen and the light is taken at the eye. <paramref name="land"/> false draws every lamp to its fitting's inverse-square cut, as before
    /// the cones were landed: for the instruments that compare the two.
    /// </summary>
    public Lit Choose(Vector3 eye, double ambientLux, bool morning, TriangleWorld? world, bool land = true)
    {
        var accept = new AcceptAll();
        var ground = Ground(eye, world, ref accept);
        var facing = new List<(int Index, double Lux)>();
        var near = new List<(int Index, double Lux)>();
        for (int i = 0; i < All.Count; i++)
        {
            if (!IsOn(All[i], ambientLux, morning)) continue;
            // Ranked first by the fitting, uncast: casting every lamp's landing in a city is the cost.
            double rough = All[i].PoolFacing(eye);
            if (rough > Lamp.FadeLux) near.Add((i, rough));
            if (Vector3.DistanceSquared(All[i].At, ground) > All[i].Fitting.FalloffMetres * All[i].Fitting.FalloffMetres) continue;
            var lamp = land ? Landed(i, world) : All[i];
            double lux = lamp.Illuminance(ground, Vector3.UnitY);
            if (lux > Lamp.FadeLux) facing.Add((i, lux));
        }
        if (near.Count == 0 && facing.Count == 0) return None;
        facing.Sort(Rank);
        near.Sort(Rank);
        var pools = new List<(int Index, double Lux)>();
        for (int k = 0; k < near.Count && k < Landing; k++)
        {
            var lamp = land ? Landed(near[k].Index, world) : All[near[k].Index];
            double pool = lamp.PoolFacing(eye);
            if (pool > Lamp.FadeLux) pools.Add((near[k].Index, pool));
        }
        pools.Sort(Rank);

        // The light the eye stands in is what the fittings in sight of the floor under it put there: what its exposure
        // is set by, as the daylight's is.
        double eyeLux = 0.0;
        var from = ground + Vector3.UnitY * StandingRayMetres;
        for (int k = 0; k < facing.Count && k < Sighted; k++)
        {
            var at = All[facing[k].Index].At;
            Vector3 to = at - from;
            float d = to.Length();
            // Stopped short of the fitting itself, which sits on the ceiling's or the arm's own face.
            if (world == null || d < 0.1f || !world.Any(from, to / d, d - 0.1f, GeometryLayers.Physical, RayFaces.Both, ref accept))
                eyeLux += facing[k].Lux;
        }

        // The lamps drawn are those whose pools it sees, through glass as the picture does.
        var glass = new SkyView.ThroughGlass();
        var seen = new List<Lamp>(Drawn);
        var hidden = new List<Lamp>(Drawn);
        double poolLux = 0.0;
        var colour = Vector3.Zero;
        for (int k = 0; k < pools.Count && k < Sighted && seen.Count < Drawn; k++)
        {
            var lamp = land ? Landed(pools[k].Index, world) : All[pools[k].Index];
            Vector3 to = lamp.Pool - eye;
            float d = to.Length();
            // Stopped short of the pool, which lies on the face the light landed on.
            bool sight = world == null || d < 0.1f
                         || !world.Any(eye, to / d, d - 0.1f, GeometryLayers.Physical, RayFaces.Both, ref glass);
            if (sight)
            {
                seen.Add(lamp);
                double toEye = lamp.PoolToEye(eye);
                poolLux += toEye;
                colour += ColourTemperature.Linear(lamp.Fitting.Kelvin) * (float)toEye;
            }
            else if (hidden.Count < Drawn) hidden.Add(lamp);
        }
        for (int k = 0; seen.Count < Drawn && k < hidden.Count; k++) seen.Add(hidden[k]);
        // A room's lamp the eye cannot see into is no light in the picture; the street lamps chosen beside it stay as they were.
        if (_reach != null)
            for (int k = seen.Count - 1; k >= 0; k--)
                if (seen[k].Building && _reach.For(seen[k].Id) is { } room && !_reach.Reaches(room, eye, world, _cells))
                    seen.RemoveAt(k);
        // What the sky puts on the eye: its open share of the daylight. Under a roof it is little, and every lamp keeps
        // its shadow, as a garage's do at noon.
        var faint = new HashSet<int>();
        double daylight = ambientLux * (world == null ? 1.0 : SkyView.Factor(world, eye));
        double floor = daylight * ShadowDaylightShare;
        if (floor > Lamp.FadeLux)
            foreach (var lamp in seen)
                if (lamp.PoolFacing(eye) < floor) faint.Add(lamp.Id);
        // Luminance 1: a mean of colours that each have it, weighted. With no pool in sight the first lamp's colour stands.
        var mean = poolLux > 0.0 ? colour / (float)poolLux : seen.Count > 0 ? ColourTemperature.Linear(seen[0].Fitting.Kelvin) : Vector3.One;
        return new Lit(seen, eyeLux) { Faint = faint, PoolLux = poolLux, Colour = mean };
    }
}
