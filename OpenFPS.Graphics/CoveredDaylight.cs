using System.Numerics;
using OpenFPS.Geometry;
using OpenFPS.Materials;

namespace OpenFPS.Graphics;

/// <summary>
/// The daylight a covered space takes from what its openings see (docs/GRAPHICS.md, "Covered spaces by day"). The sky map
/// scales the sky's light by the share of the sky a floor sees, which in a garage on a street is nothing: the openings
/// look at the buildings across the road, not at sky. What reaches the deck is the light those buildings and the road
/// reflect, and a covered face took none of it. For each covered column this casts cosine-weighted rays up from a person's
/// middle over the floor (what an upward face sees through the openings) and down from under the cover (what the
/// cover sees: the sunlit road beyond the edge), and where a ray meets a surface that is itself out of doors it takes the
/// surface's albedo times the daylight on it: the sun when it reaches the surface, the sky by the share the map gives
/// there. Mean over the rays, that is the lux the floor and the cover take from outside. The floor and the cover then
/// throw it between them as <see cref="SkyMap"/> throws the lamps' light, and it is added to the map's Bounce and Returned
/// cells, which the shaders already light a covered face by. Nothing here names a garage: any column with a cover is lit
/// by what its openings see, a lobby behind its glass door, a bus shelter, an arcade, a porch.
/// Pure and world-only, so it is built on the niced thread beside <see cref="SkyMap.Build"/>.
/// </summary>
public static class CoveredDaylight
{
    /// <summary>The daylight outdoors: where the sun is, what it sends square on, what the sky sends a level surface, lux.</summary>
    /// <param name="Colour">The daylight's colour on a level surface, linear, luminance 1: the sun's and the sky's mixed by their lux
    /// (zero reads as white).</param>
    public readonly record struct Figures(Vector3 SunTo, double SunNormalLux, double SkyHorizontalLux, Vector3 Colour = default)
    {
        /// <summary>No daylight: night, or no light known.</summary>
        public static readonly Figures None = new(Vector3.UnitY, 0.0, 0.0);
        public bool Any => SunNormalLux > 1.0 || SkyHorizontalLux > 1.0;
    }

    /// <summary>Rays up and rays down a column spends: 24 each resolves the mean to a few per cent of itself, which the cells' blending smooths.</summary>
    public const int Rays = 24;

    /// <summary>How far over a covered floor the upward rays start, metres: a person's middle, as the sky share is read.</summary>
    public const float OverFloorMetres = SkyMap.OverFloorMetres;

    /// <summary>How far under the cover the downward rays start, metres.</summary>
    public const float UnderCoverMetres = 0.1f;

    private const int MostFaces = 24;

    /// <summary>
    /// Adds what the openings let in to <paramref name="map"/>'s Bounce and Returned cells: for each covered column the
    /// outdoor light on its floor (Df) and its cover (Dc), thrown between the two planes as the lamps' is.
    /// </summary>
    public static void Add(SkyMap map, TriangleWorld? world, Vector3 eye, Figures day, int rays = Rays)
    {
        if (world == null || world.InstanceCount == 0 || !day.Any) return;
        int size = map.Size;
        float cell = map.CellMetres;
        float high = float.MinValue, low = float.MaxValue;
        foreach (ref readonly var inst in world.Instances) { high = MathF.Max(high, inst.Max.Y); low = MathF.Min(low, inst.Min.Y); }
        float from = high + 1f, reach = from - low + 1f;
        float standing = eye.Y - SkyMap.EyeOverFloorMetres;
        var accept = new AcceptAll();
        var down = -Vector3.UnitY;
        var up = new float[size * size];
        var back = new float[size * size];
        var covered = new bool[size * size];
        for (int r = 0; r < size; r++)
        {
            float z = map.Origin.Y + (r + 0.5f) * cell;
            for (int c = 0; c < size; c++)
            {
                float x = map.Origin.X + (c + 0.5f) * cell;
                var o = new Vector3(x, from, z);
                if (!world.Closest(o, down, reach, GeometryLayers.Physical, RayFaces.Both, ref accept, out var top)) continue;
                float floorY = FloorNearest(world, o, top, reach, standing, out var floorHit, out var coverHit);
                if (float.IsNaN(floorY)) continue;
                int i = r * size + c;
                covered[i] = true;
                float coverY = o.Y - coverHit.T;
                float rhoFloor = Albedo(world, floorHit), rhoCover = Albedo(world, coverHit);
                float df = Taken(map, world, new Vector3(x, floorY + OverFloorMetres, z), Vector3.UnitY, day, rays);
                float dc = Taken(map, world, new Vector3(x, coverY - UnderCoverMetres, z), -Vector3.UnitY, day, rays);
                // Two planes without end: what the floor throws up is its albedo times what it takes and what the cover
                // sends down, and the cover's likewise.
                float between = 1f / (1f - rhoFloor * rhoCover);
                float floorThrows = rhoFloor * (df + rhoCover * dc) * between;
                float coverThrows = rhoCover * (dc + rhoFloor * df) * between;
                // A covered face sees these as a plane's: the cover the floor's throw and its own direct light, the floor
                // the cover's throw and its own.
                up[i] = dc + floorThrows;
                back[i] = df + coverThrows;
            }
        }
        var dayColour = day.Colour == default ? Vector3.One : day.Colour;
        // Each covered cell's thrown colour takes the daylight by the lux it sends there, before either is spread.
        for (int i = 0; i < up.Length; i++)
        {
            if (!covered[i]) continue;
            float dayLux = up[i] + back[i];
            if (dayLux > 0f) map.AddColour(i, dayColour * dayLux, dayLux);
        }
        Spread(up, covered, size);
        Spread(back, covered, size);
        // The map has one fallback colour, the lamps' when only they throw light up. The daylight adds its own: the colour
        // is the two mixed by the lux each sends (a garage's lamps burn by day and would otherwise tint the daylight too).
        double lamps = 0.0, daylight = 0.0;
        for (int i = 0; i < up.Length; i++)
        {
            if (!covered[i]) continue;
            lamps += map.Bounce[i] + map.Returned[i];
            daylight += up[i] + back[i];
            map.Bounce[i] += up[i];
            map.Returned[i] += back[i];
        }
        var mixed = map.BounceColour * (float)lamps + dayColour * (float)daylight;
        float luma = Vector3.Dot(mixed, new Vector3(0.2126f, 0.7152f, 0.0722f));
        if (luma > 1e-9f) map.BounceColour = mixed / luma;
        map.RespreadColour(map.BounceColour);
    }

    /// <summary>
    /// The lux a face at <paramref name="at"/> looking along <paramref name="facing"/> takes from the outdoor surfaces its
    /// cosine-weighted rays meet: each ray that ends on a surface out of doors brings that surface's albedo times the
    /// daylight on it; a ray that meets nothing sees sky, which the shaders' sky light already gives, and one that meets a
    /// roofed surface brings none (the lamps' light is the map's own).
    /// </summary>
    private static float Taken(SkyMap map, TriangleWorld world, Vector3 at, Vector3 facing, Figures day, int rays)
    {
        var u = Vector3.UnitX;
        var v = Vector3.Cross(facing, u);
        var accept = new SkyView.ThroughGlass();
        double sum = 0.0;
        for (int i = 0; i < rays; i++)
        {
            double radial = Math.Sqrt((i + 0.5) / rays);
            double turn = 2.0 * Math.PI * RadicalInverse(i);
            var to = Vector3.Normalize(u * (float)(radial * Math.Cos(turn)) + v * (float)(radial * Math.Sin(turn))
                                       + facing * (float)Math.Sqrt(1.0 - (i + 0.5) / rays));
            if (!world.Closest(at, to, SkyView.RangeMetres, GeometryLayers.Physical, RayFaces.Both, ref accept, out var hit)) continue;
            var n = Vector3.Dot(hit.Normal, to) > 0f ? -hit.Normal : hit.Normal;
            var on = at + to * hit.T + n * 0.05f;
            // Under a roof of its own it is lit by the lamps, not the day.
            if (world.Any(on, Vector3.UnitY, SkyView.RangeMetres, GeometryLayers.Physical, RayFaces.Both, ref accept)) continue;
            double lux = 0.0;
            float facingSun = Vector3.Dot(n, day.SunTo);
            if (day.SunTo.Y > 0f && facingSun > 0f
                && !world.Any(on, day.SunTo, SkyView.ShadeRangeMetres, GeometryLayers.Physical, RayFaces.Both, ref accept))
                lux += day.SunNormalLux * facingSun;
            // The sky by the share its column sees, read a cell out from a wall as the shaders read it.
            var sees = new Vector3(on.X + n.X * map.CellMetres, on.Y, on.Z + n.Z * map.CellMetres);
            lux += day.SkyHorizontalLux * map.At(sees, covered: false) * 0.5 * (1.0 + n.Y);
            sum += lux * Albedo(world, hit);
        }
        return (float)(sum / rays);
    }

    private static float Albedo(TriangleWorld world, GeometryHit hit)
    {
        var card = LightCards.Of(world.SurfaceOf(hit).Material);
        return Vector3.Dot(card.Color * (1f - card.Metallic), new Vector3(0.2126f, 0.7152f, 0.0722f));
    }

    // The mean of the covered cells among the nine round each covered cell: a face sees a plane h away mostly within h of
    // the point over it, as SkyMap spreads the lamps'.
    private static void Spread(float[] cells, bool[] covered, int size)
    {
        var spread = new float[cells.Length];
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
            {
                if (!covered[r * size + c]) continue;
                float sum = 0f;
                int count = 0;
                for (int dr = -1; dr <= 1; dr++)
                    for (int dc = -1; dc <= 1; dc++)
                    {
                        int rr = r + dr, cc = c + dc;
                        if (rr < 0 || cc < 0 || rr >= size || cc >= size || !covered[rr * size + cc]) continue;
                        sum += cells[rr * size + cc];
                        count++;
                    }
                spread[r * size + c] = sum / count;
            }
        Array.Copy(spread, cells, cells.Length);
    }

    // As SkyMap finds the floor under a column's cover: the floor nearest the one the eye stands on, with the underside over it.
    private static float FloorNearest(TriangleWorld world, Vector3 o, GeometryHit top, float reach, float standing,
                                      out GeometryHit floor, out GeometryHit cover)
    {
        floor = default;
        cover = top;
        var under = top;
        var accept = new AcceptAll();
        var down = -Vector3.UnitY;
        bool air = top.Normal.Y < -0.5f;
        float ceiling = o.Y - top.T, t = top.T, best = float.NaN;
        for (int n = 0; n < MostFaces; n++)
        {
            if (!world.Closest(o, down, reach, GeometryLayers.Physical, RayFaces.Both, ref accept, out var hit, t + 1e-3f))
                break;
            t = hit.T;
            float y = o.Y - t;
            if (hit.Normal.Y < -0.5f) { air = true; ceiling = y; under = hit; }
            else if (hit.Normal.Y > 0.5f)
            {
                if (air && ceiling - y >= WetMap.CoverGapMetres
                    && (float.IsNaN(best) || MathF.Abs(y - standing) < MathF.Abs(best - standing)))
                {
                    best = y;
                    floor = hit;
                    cover = under;
                }
                air = false;
            }
        }
        return best;
    }

    private static double RadicalInverse(int index)
    {
        double fraction = 0.5, value = 0.0;
        while (index > 0)
        {
            if ((index & 1) != 0) value += fraction;
            fraction *= 0.5;
            index >>= 1;
        }
        return value;
    }
}
