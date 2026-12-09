using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// The dirt on the world's surfaces (docs/GRAPHICS.md section 7.3, stage 5 step 6): what settles out of the air on
/// every surface out of doors, more of it close to traffic, kept where the rain does not wash it off; and grass worn
/// to the soil along the map's walks. <see cref="WetMap"/> finds where the rain reaches and which covered ground is out
/// of doors; this says how much settles there. No measured figure gives how dirty a surface gets in a year, so every
/// amount here is an estimate, for Cody's sighted helpers to judge; each is the share of the way a surface's colour
/// goes to the dirt's (native/wet.fs).
/// </summary>
public sealed class Soiling
{
    /// <summary>A line on the map with a width: a road's centreline and carriageway, or a walk's line (no width).</summary>
    public readonly record struct Line(IReadOnlyList<Vector3> Points, float WidthMetres);

    /// <summary>What settles on a sheltered surface out of doors far from any traffic. An estimate.</summary>
    public const float Background = 0.15f;

    /// <summary>What traffic adds at the kerb, at the road's own height. An estimate.</summary>
    public const float Traffic = 0.35f;

    /// <summary>
    /// How far from a carriageway's edge traffic's share falls to 1/e, metres. An estimate read from the shape Zhu and
    /// colleagues measured beside a freeway (Atmospheric Environment 36, 4323-4335, 2002): black carbon and the
    /// smallest particles falling off about exponentially, to near the background by about 300 m downwind.
    /// </summary>
    public const float TrafficReachMetres = 50f;

    /// <summary>
    /// How far above the road traffic's share falls to 1/e, metres: an estimate, a street canyon's soot thinning toward
    /// its roofs. The shaders thin it the same way up a wall (native/wet.fs, grimeHeight).
    /// </summary>
    public const float TrafficHeightMetres = 10f;

    /// <summary>How far each side of a walk's line the grass is worn bare, metres: a person's two feet. An estimate.</summary>
    public const float WornHalfWidthMetres = 0.3f;

    /// <summary>How far past that the wear fades out, metres. An estimate.</summary>
    public const float WornFadeMetres = 0.3f;

    /// <summary>How much of the way to bare soil a walk's middle is worn. An estimate.</summary>
    public const float Worn = 0.8f;

    /// <summary>The material a walk wears bare.</summary>
    public const string WearsBare = "Grass";

    /// <summary>No roads and no walks: the background alone.</summary>
    public static readonly Soiling None = new(Array.Empty<Line>(), Array.Empty<Line>());

    public IReadOnlyList<Line> Roads { get; }
    public IReadOnlyList<Line> Walks { get; }

    public Soiling(IReadOnlyList<Line> roads, IReadOnlyList<Line> walks)
    {
        Roads = roads;
        Walks = walks;
    }

    /// <summary>The pieces of <paramref name="lines"/> that come within <paramref name="reach"/> of a box, as segments.</summary>
    public static List<(Vector3 A, Vector3 B, float HalfWidth)> Near(IReadOnlyList<Line> lines, Vector2 min, Vector2 max, float reach)
    {
        var near = new List<(Vector3, Vector3, float)>();
        foreach (var line in lines)
        {
            for (int i = 0; i + 1 < line.Points.Count; i++)
            {
                var a = line.Points[i];
                var b = line.Points[i + 1];
                float pad = reach + line.WidthMetres * 0.5f;
                if (MathF.Max(a.X, b.X) < min.X - pad || MathF.Min(a.X, b.X) > max.X + pad
                    || MathF.Max(a.Z, b.Z) < min.Y - pad || MathF.Min(a.Z, b.Z) > max.Y + pad) continue;
                near.Add((a, b, line.WidthMetres * 0.5f));
            }
        }
        return near;
    }

    /// <summary>
    /// How far a point is outside the nearest of <paramref name="segments"/> on the ground (0 on one), and that
    /// segment's height there. Infinity and the point's own height with none.
    /// </summary>
    public static (float Metres, float Y) Nearest(List<(Vector3 A, Vector3 B, float HalfWidth)> segments, float x, float z)
    {
        float best = float.PositiveInfinity, y = float.NaN;
        foreach (var (a, b, half) in segments)
        {
            float dx = b.X - a.X, dz = b.Z - a.Z;
            float length2 = dx * dx + dz * dz;
            float t = length2 > 1e-8f ? Math.Clamp(((x - a.X) * dx + (z - a.Z) * dz) / length2, 0f, 1f) : 0f;
            float px = a.X + t * dx - x, pz = a.Z + t * dz - z;
            float d = MathF.Max(0f, MathF.Sqrt(px * px + pz * pz) - half);
            if (d < best) { best = d; y = a.Y + t * (b.Y - a.Y); }
        }
        return (best, y);
    }

    /// <summary>
    /// What settles at height <paramref name="y"/> on a sheltered surface <paramref name="metres"/> from the nearest
    /// carriageway, whose surface there is at <paramref name="roadY"/>: the background, and traffic's share thinning
    /// with distance and height.
    /// </summary>
    public static float Deposit(float metres, float y, float roadY)
    {
        if (!float.IsFinite(metres)) return Background;
        float above = float.IsFinite(roadY) ? MathF.Max(0f, y - roadY) : 0f;
        return MathF.Min(1f, Background + Traffic * MathF.Exp(-metres / TrafficReachMetres - above / TrafficHeightMetres));
    }

    /// <summary>How worn the grass is <paramref name="metres"/> from a walk's line: bare under the feet, fading past them.</summary>
    public static float Wear(float metres)
        => Worn * (1f - Math.Clamp((metres - WornHalfWidthMetres) / WornFadeMetres, 0f, 1f));
}
