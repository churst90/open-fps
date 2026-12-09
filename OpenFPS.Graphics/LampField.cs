using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// Every lamp in a world, and which of them the picture draws from where the eye is (docs/GRAPHICS.md 7.1, stage 3
/// step 6). Filament draws a few shadowed spot lights well and a city's worth not at all, so the ones that light the
/// eye's surroundings most are drawn: those it can see first, by the light each puts on a surface facing it, then
/// those behind something, which still light the floor round a corner. Pure, so it runs on a niced thread.
/// </summary>
public sealed class LampField
{
    /// <summary>How many lamps are drawn at once, each with its own shadow map.</summary>
    public const int Drawn = 16;

    /// <summary>How many of the brightest are asked whether the eye can see them: rays are the cost.</summary>
    public const int Sighted = 64;

    /// <summary>One entity that may carry lamps, as the client's snapshot has it.</summary>
    public readonly record struct Fixture(int Id, string PrefabId, Vector3 At, Quaternion Turn, Vector3 Size);

    /// <summary>The lamps drawn from one place, and the light the ones in sight put on the eye, lux.</summary>
    public sealed record Lit(IReadOnlyList<Lamp> Lamps, double EyeLux);

    /// <summary>No lamps on, nothing on the eye.</summary>
    public static readonly Lit None = new(Array.Empty<Lamp>(), 0.0);

    /// <summary>Every lamp, as the fixtures lay them out.</summary>
    public IReadOnlyList<Lamp> All { get; }

    // Each lamp's landing as found against the world it was cast in, NaN until it is needed. Lamps do not move and the
    // rays see only what does not, so one cast serves until the world is another.
    private double[] _landing;
    private TriangleWorld? _landingWorld;

    private LampField(List<Lamp> all)
    {
        All = all;
        _landing = Fresh(all.Count);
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
    /// The share of the light Filament's falloff window may take where the cone lands farthest, 0.1: the window is
    /// (1 - (d/r)^4)^2, so the drawn reach is that landing over (1 - sqrt(0.9))^(1/4), 2.1 times it.
    /// </summary>
    public const double WindowLoss = 0.1;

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
            _landingWorld = world;
        }
        var landing = _landing;
        if (double.IsNaN(landing[index])) landing[index] = Reach(lamp, world);
        return lamp with { LandingMetres = landing[index] };
    }

    /// <summary>The lamps the fixtures carry; anything not a lamp is passed over.</summary>
    public static LampField From(IEnumerable<Fixture> fixtures)
    {
        var all = new List<Lamp>();
        foreach (var f in fixtures) Lamps.Of(f.Id, f.PrefabId, f.At, f.Turn, f.Size, all);
        return new LampField(all);
    }

    /// <summary>
    /// Whether a lamp is lit: a street light by its photocell in <paramref name="ambientLux"/>, the light on a level
    /// surface outdoors, and in the morning or not; a room's lights always.
    /// </summary>
    public static bool IsOn(in Lamp lamp, double ambientLux, bool morning)
        => !lamp.Photocell || Photocell.IsOn(lamp.Id, ambientLux, morning);

    /// <summary>
    /// The lamps to draw at <paramref name="eye"/> and the light the visible ones put on it. With no world every lamp
    /// counts as seen. <paramref name="land"/> false draws every lamp to its fitting's inverse-square cut, as before
    /// the cones were landed: for the instruments that compare the two.
    /// </summary>
    public Lit Choose(Vector3 eye, double ambientLux, bool morning, TriangleWorld? world, bool land = true)
    {
        var lit = new List<(int Index, double Lux)>();
        for (int i = 0; i < All.Count; i++)
        {
            if (!IsOn(All[i], ambientLux, morning)) continue;
            if (Vector3.DistanceSquared(All[i].At, eye) > All[i].Fitting.FalloffMetres * All[i].Fitting.FalloffMetres) continue;
            var lamp = land ? Landed(i, world) : All[i];
            double lux = lamp.IlluminanceFacing(eye);
            if (lux > Lamp.FadeLux) lit.Add((i, lux));
        }
        if (lit.Count == 0) return None;
        lit.Sort((a, b) => b.Lux.CompareTo(a.Lux));

        var accept = new AcceptAll();
        var seen = new List<Lamp>(Drawn);
        var hidden = new List<Lamp>(Drawn);
        double eyeLux = 0.0;
        for (int k = 0; k < lit.Count && k < Sighted; k++)
        {
            var lamp = land ? Landed(lit[k].Index, world) : All[lit[k].Index];
            Vector3 to = lamp.At - eye;
            float d = to.Length();
            // Stopped short of the fitting itself, which sits on the ceiling's or the arm's own face.
            bool sight = world == null || d < 0.1f
                         || !world.Any(eye, to / d, d - 0.1f, GeometryLayers.Physical, RayFaces.Both, ref accept);
            if (sight)
            {
                eyeLux += lit[k].Lux;
                if (seen.Count < Drawn) seen.Add(lamp);
            }
            else if (hidden.Count < Drawn) hidden.Add(lamp);
        }
        for (int k = 0; seen.Count < Drawn && k < hidden.Count; k++) seen.Add(hidden[k]);
        return new Lit(seen, eyeLux);
    }
}
