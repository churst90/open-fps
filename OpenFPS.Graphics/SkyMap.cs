using System.Numerics;
using OpenFPS.Geometry;
using OpenFPS.Materials;

namespace OpenFPS.Graphics;

/// <summary>
/// How much of the sky each place round the eye sees (docs/GRAPHICS.md section 7.3): a square of cells, each with the
/// sky view factor (<see cref="SkyView"/>) just over its column's top and, where the column has a cover, under it at a
/// person's height on the floor nearest the eye's. The shaders scale the sky's light on each surface by it, so the
/// street seen from a room keeps its sky while the room has only what comes in by its door and windows. A covered
/// floor that is not the eye's takes the eye floor's answer: the floors the eye sees are mostly its own. Each covered
/// floor also carries the light the lamps put on it and it throws back up, which lights a room's ceiling and walls.
/// Pure and world-only, so it is built on a niced thread; the render thread only uploads it.
/// </summary>
public sealed class SkyMap
{
    /// <summary>Cells a side: 64 of 2 m is 128 m, the wet map's square; past it the edge cells carry on.</summary>
    public const int DefaultSize = 64;

    /// <summary>Metres a cell: the sky's light changes over a room's width, not a hand's.</summary>
    public const float DefaultCellMetres = 2f;

    /// <summary>Rays a sample spends: 32 resolves the factor to about 3%, which the cells' blending smooths.</summary>
    public const int Rays = 32;

    /// <summary>How far over a column's top the open sample is taken, metres: clear of the face itself.</summary>
    public const float OverTopMetres = 0.25f;

    /// <summary>The height over a covered floor the sample is taken at, metres: a person's middle, as the room is seen.</summary>
    public const float OverFloorMetres = 1.2f;

    /// <summary>The eye's height over the floor it stands on, metres: the floor nearest the eye is found from it.</summary>
    public const float EyeOverFloorMetres = 1.7f;

    /// <summary>
    /// How far round a floor the fittings lighting it are looked for, metres: past it a plane of fittings 2.5 m up puts
    /// under a sixth of its light on the floor (h / sqrt(R^2 + h^2)), and walls and pillars take most of that.
    /// </summary>
    public const float BounceReachMetres = 16f;

    /// <summary>The brightest fittings on a floor whose sight of it is cast: the rest are each a few lux at most.</summary>
    public const int BounceFittings = 16;

    /// <summary>How far above a floor the rays to the fittings start, metres: clear of the floor's own face.</summary>
    private const float FloorRayMetres = 0.05f;

    /// <summary>How many faces a column's ray passes looking for floors under its cover.</summary>
    private const int MostFaces = 24;

    public int Size { get; }
    public float CellMetres { get; }

    /// <summary>The engine x and z of cell (0, 0)'s outer corner: x east, z north.</summary>
    public Vector2 Origin { get; }

    /// <summary>The sky seen just over each column's top, 0..1; row by row northward, east along a row.</summary>
    public float[] Open { get; }

    /// <summary>
    /// The sky seen under each column's cover at a person's height on the floor nearest the eye's, 0..1. A column with no
    /// cover takes its covered neighbours' mean, or its own open answer when it has none, so the blending between
    /// cells does not bring the street's sky into a room along its walls.
    /// </summary>
    public float[] Covered { get; }

    /// <summary>
    /// What each column's covered floor throws up, lux: its albedo times the light the lamps in its sight put on it. The
    /// shaders light what is under cover by it as a floor without end lights what faces it, so a garage's ceiling and
    /// walls take the light its floor sends up, which is most of what lights them (12-10: the ceiling drew black between
    /// the panels). A column with no covered floor takes its neighbours' mean, as <see cref="Covered"/> does, else 0.
    /// </summary>
    public float[] Bounce { get; }

    /// <summary>
    /// What each column's cover throws back down onto its floor, lux: the cover's albedo times <see cref="Bounce"/>. A
    /// floor far from the lamps drawn is lit by it, as a garage's is between its pools. Filled as <see cref="Bounce"/> is.
    /// </summary>
    public float[] Returned { get; }

    /// <summary>
    /// The colour of what each column's covered floor throws up and its cover throws back down, linear sRGB with its
    /// luminance at 1: its lamps' colour times its floor's and the daylight that came in, weighted by the lux each sends,
    /// spread 3 by 3 weighted by lux. The map's colour for a cell with no thrown light.
    /// </summary>
    public Vector3[] ThrownColour { get; }

    /// <summary>
    /// The map's colour for a cell with no thrown light, linear sRGB with its luminance at 1: the lamps' and the
    /// daylight's mixed by the lux each sends over the whole map. White with none.
    /// </summary>
    public Vector3 BounceColour { get; internal set; } = Vector3.One;

    // Each cell's colour times the thrown lux that carries it, and that lux, before the 3 by 3 spread.
    private readonly Vector3[] _rawColour;
    private readonly float[] _rawWeight;

    private SkyMap(int size, float cell, Vector2 origin)
    {
        Size = size;
        CellMetres = cell;
        Origin = origin;
        Open = new float[size * size];
        Covered = new float[size * size];
        Bounce = new float[size * size];
        Returned = new float[size * size];
        ThrownColour = new Vector3[size * size];
        Array.Fill(ThrownColour, Vector3.One);
        _rawColour = new Vector3[size * size];
        _rawWeight = new float[size * size];
    }

    /// <summary>
    /// The map centred on <paramref name="eye"/>, all open with no world. <paramref name="lamps"/> are the lamps lit,
    /// whose light the covered floors throw up; none throws up nothing.
    /// </summary>
    public static SkyMap Build(TriangleWorld? world, Vector3 eye, int size = DefaultSize, float cellMetres = DefaultCellMetres,
                               int rays = Rays, IReadOnlyList<Lamp>? lamps = null)
    {
        float half = size * cellMetres * 0.5f;
        var origin = new Vector2(MathF.Floor((eye.X - half) / cellMetres) * cellMetres,
                                 MathF.Floor((eye.Z - half) / cellMetres) * cellMetres);
        var map = new SkyMap(size, cellMetres, origin);
        Array.Fill(map.Open, 1f);
        Array.Fill(map.Covered, float.NaN);
        if (world == null || world.InstanceCount == 0)
        {
            Array.Fill(map.Covered, 1f);
            return map;
        }
        float high = float.MinValue, low = float.MaxValue;
        foreach (ref readonly var inst in world.Instances) { high = MathF.Max(high, inst.Max.Y); low = MathF.Min(low, inst.Min.Y); }
        float from = high + 1f, reach = from - low + 1f;
        float standing = eye.Y - EyeOverFloorMetres;
        var accept = new AcceptAll();
        var down = -Vector3.UnitY;
        Array.Fill(map.Bounce, float.NaN);
        Array.Fill(map.Returned, float.NaN);
        var fittings = new Fittings(lamps);
        var colour = Vector3.Zero;
        double sent = 0.0;
        for (int r = 0; r < size; r++)
        {
            float z = origin.Y + (r + 0.5f) * cellMetres;
            for (int c = 0; c < size; c++)
            {
                float x = origin.X + (c + 0.5f) * cellMetres;
                var o = new Vector3(x, from, z);
                int i = r * size + c;
                if (!world.Closest(o, down, reach, GeometryLayers.Physical, RayFaces.Both, ref accept, out var top))
                    continue;
                map.Open[i] = SkyView.Factor(world, o + down * (top.T - OverTopMetres), rays);
                float floor = FloorNearest(world, o, top, reach, standing, out var floorHit, out var coverHit);
                if (float.IsNaN(floor)) continue;
                map.Covered[i] = SkyView.Factor(world, new Vector3(x, floor + OverFloorMetres, z), rays);
                var cover = LightCards.Of(world.SurfaceOf(coverHit).Material);
                float back = Vector3.Dot(cover.Color * (1f - cover.Metallic), Luma);
                map.Bounce[i] = fittings.Thrown(world, new Vector3(x, floor, z), LightCards.Of(world.SurfaceOf(floorHit).Material),
                                                back, out var cellColour, out var cellWeight, ref colour, ref sent);
                map.Returned[i] = map.Bounce[i] * back;
                map._rawColour[i] = cellColour;
                map._rawWeight[i] = cellWeight;
            }
        }
        Fill(map.Covered, map.Open, map.Size);
        Fill(map.Bounce, null, map.Size);
        Fill(map.Returned, null, map.Size);
        Spread(map.Bounce, map.Size);
        Spread(map.Returned, map.Size);
        if (sent > 0.0) map.BounceColour = Luminous(colour);
        map.RespreadColour(map.BounceColour);
        return map;
    }

    /// <summary>Adds a cell's thrown light of colour times lux (linear sRGB, unnormalised) to its colour before spreading.</summary>
    internal void AddColour(int i, Vector3 colourLux, float lux)
    {
        _rawColour[i] += colourLux;
        _rawWeight[i] += lux;
    }

    // The colour of the thrown light each cell sees is the lux-weighted mean of the nine cells' own colours: the same
    // 3 by 3 the lux is spread over, so a pool's edge does not print a grid of colours.
    internal void RespreadColour(Vector3 fallback)
    {
        var spread = new Vector3[_rawColour.Length];
        for (int r = 0; r < Size; r++)
            for (int c = 0; c < Size; c++)
            {
                Vector3 sum = Vector3.Zero;
                double weight = 0.0;
                for (int dr = -1; dr <= 1; dr++)
                    for (int dc = -1; dc <= 1; dc++)
                    {
                        int rr = r + dr, cc = c + dc;
                        if (rr < 0 || cc < 0 || rr >= Size || cc >= Size) continue;
                        int j = rr * Size + cc;
                        float w = _rawWeight[j];
                        if (w <= 0f) continue;
                        sum += _rawColour[j];
                        weight += w;
                    }
                spread[r * Size + c] = weight > 0.0 ? Luminous(sum / (float)weight) : fallback;
            }
        Array.Copy(spread, ThrownColour, ThrownColour.Length);
    }

    // Each cell takes the mean of the nine round it: a face sees a plane h away mostly within h of the point over it, and
    // a storey is a cell or so, so the pools in the light thrown up are spread as a ceiling sees them (the cells' own
    // edges printed a grid on the floor in the 12-10 garage).
    private static void Spread(float[] cells, int size)
    {
        var spread = new float[cells.Length];
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
            {
                float sum = 0f;
                int count = 0;
                for (int dr = -1; dr <= 1; dr++)
                    for (int dc = -1; dc <= 1; dc++)
                    {
                        int rr = r + dr, cc = c + dc;
                        if (rr < 0 || cc < 0 || rr >= size || cc >= size) continue;
                        sum += cells[rr * size + cc];
                        count++;
                    }
                spread[r * size + c] = sum / count;
            }
        Array.Copy(spread, cells, cells.Length);
    }

    // A colour scaled to luminance 1; white when it has none.
    private static Vector3 Luminous(Vector3 c)
    {
        float y = Vector3.Dot(c, Luma);
        return y > 1e-6f ? c / y : Vector3.One;
    }

    // Rec. 709 luminance of linear sRGB.
    private static readonly Vector3 Luma = new(0.2126f, 0.7152f, 0.0722f);

    /// <summary>The lit lamps bucketed by where they stand, so a floor reads only the ones within reach.</summary>
    private sealed class Fittings
    {
        private readonly Dictionary<(int, int), List<(Lamp Lamp, Vector3 Colour)>> _buckets = new();
        private readonly List<(double Lux, Lamp Lamp, Vector3 Colour)> _near = new();

        public Fittings(IReadOnlyList<Lamp>? lamps)
        {
            if (lamps == null) return;
            foreach (var lamp in lamps)
            {
                var key = Key(lamp.At.X, lamp.At.Z);
                if (!_buckets.TryGetValue(key, out var bucket)) _buckets[key] = bucket = new();
                bucket.Add((lamp, ColourTemperature.Linear(lamp.Fitting.Kelvin)));
            }
        }

        private static (int, int) Key(float x, float z)
            => ((int)MathF.Floor(x / BounceReachMetres), (int)MathF.Floor(z / BounceReachMetres));

        /// <summary>
        /// What a floor at <paramref name="floor"/> throws up, lux: its albedo times the light of the brightest fittings
        /// that see it and what its cover, of reflectance <paramref name="back"/>, sends back, summed between the two as
        /// between two planes without end (rho E / (1 - rho back)). Adds its colour, weighted by what it sends, to
        /// <paramref name="colour"/> and <paramref name="sent"/>, and gives this cell's colour times its thrown up and
        /// back lux in <paramref name="cellColour"/> with that lux in <paramref name="cellWeight"/>.
        /// </summary>
        public float Thrown(TriangleWorld world, Vector3 floor, LightCard card, float back, out Vector3 cellColour, out float cellWeight,
                            ref Vector3 colour, ref double sent)
        {
            cellColour = Vector3.Zero;
            cellWeight = 0f;
            if (_buckets.Count == 0) return 0f;
            _near.Clear();
            var (kx, kz) = Key(floor.X, floor.Z);
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!_buckets.TryGetValue((kx + dx, kz + dz), out var bucket)) continue;
                    foreach (var (lamp, c) in bucket)
                    {
                        float ex = lamp.At.X - floor.X, ez = lamp.At.Z - floor.Z;
                        if (ex * ex + ez * ez > BounceReachMetres * BounceReachMetres || lamp.At.Y <= floor.Y) continue;
                        double lux = lamp.Illuminance(floor, Vector3.UnitY);
                        if (lux > Lamp.FadeLux) _near.Add((lux, lamp, c));
                    }
                }
            if (_near.Count == 0) return 0f;
            // Equal lux is common where stacked panels share one pool: the lamp's own place keeps the order, and so the
            // colour, the same whatever order the lamps were given in.
            _near.Sort((a, b) =>
            {
                int c = b.Lux.CompareTo(a.Lux);
                if (c != 0) return c;
                c = a.Lamp.Id.CompareTo(b.Lamp.Id);
                if (c != 0) return c;
                c = a.Lamp.At.X.CompareTo(b.Lamp.At.X);
                if (c != 0) return c;
                c = a.Lamp.At.Y.CompareTo(b.Lamp.At.Y);
                if (c != 0) return c;
                c = a.Lamp.At.Z.CompareTo(b.Lamp.At.Z);
                return c != 0 ? c : a.Colour.X.CompareTo(b.Colour.X);
            });
            var albedo = card.Color * (1f - card.Metallic);
            float reflectance = Vector3.Dot(albedo, Luma);
            double plane = (1.0 + back) / (1.0 - reflectance * back);
            var accept = new AcceptAll();
            var from = floor + Vector3.UnitY * FloorRayMetres;
            double lit = 0.0;
            for (int k = 0; k < _near.Count && k < BounceFittings; k++)
            {
                Vector3 to = _near[k].Lamp.At - from;
                float d = to.Length();
                // Stopped short of the fitting itself, which sits on the ceiling's or the arm's own face.
                if (d >= 0.1f && world.Any(from, to / d, d - 0.1f, GeometryLayers.Physical, RayFaces.Both, ref accept)) continue;
                lit += _near[k].Lux;
                colour += (float)(_near[k].Lux * reflectance) * _near[k].Colour * Luminous(albedo);
                sent += _near[k].Lux * reflectance;
                double share = _near[k].Lux * reflectance * plane;
                cellColour += (float)share * _near[k].Colour * Luminous(albedo);
                cellWeight += (float)share;
            }
            return (float)(lit * reflectance / (1.0 - reflectance * back));
        }
    }

    /// <summary>
    /// Of the floors under a column's cover (faces looking up with at least <see cref="WetMap.CoverGapMetres"/> of air
    /// over them up to the underside above, as <see cref="WetMap"/> finds its covered ground), the one nearest
    /// <paramref name="standing"/>, its face and the underside over it; NaN when there is none.
    /// </summary>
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

    // A column with no cover of its own takes its covered neighbours' mean, or its own answer from the other array (0
    // with none).
    private static void Fill(float[] cells, float[]? otherwise, int size)
    {
        var filled = (float[])cells.Clone();
        for (int r = 0; r < size; r++)
            for (int c = 0; c < size; c++)
            {
                int i = r * size + c;
                if (!float.IsNaN(cells[i])) continue;
                float sum = 0f;
                int count = 0;
                for (int dr = -1; dr <= 1; dr++)
                    for (int dc = -1; dc <= 1; dc++)
                    {
                        int rr = r + dr, cc = c + dc;
                        if (rr < 0 || cc < 0 || rr >= size || cc >= size) continue;
                        float v = cells[rr * size + cc];
                        if (float.IsNaN(v)) continue;
                        sum += v;
                        count++;
                    }
                filled[i] = count > 0 ? sum / count : otherwise?[i] ?? 0f;
            }
        Array.Copy(filled, cells, filled.Length);
    }

    /// <summary>The sky seen at a point: its column's covered answer below the top, else its open one; off the map, the
    /// nearest edge cell's, as the shader's clamped sampler reads it.</summary>
    public float At(Vector3 p, bool covered)
    {
        int c = Math.Clamp((int)MathF.Floor((p.X - Origin.X) / CellMetres), 0, Size - 1);
        int r = Math.Clamp((int)MathF.Floor((p.Z - Origin.Y) / CellMetres), 0, Size - 1);
        return covered ? Covered[r * Size + c] : Open[r * Size + c];
    }

    /// <summary>
    /// The colour of what each cell's covered floor throws up and its cover throws back down as the second sky texture
    /// takes it: red, green, blue as half floats, each cell's colour with luminance 1 (the map's colour where it throws
    /// nothing), and 1 in alpha, row by row northward.
    /// </summary>
    public ushort[] ColourHalves()
    {
        var t = new ushort[Open.Length * 4];
        for (int i = 0; i < Open.Length; i++)
        {
            var c = ThrownColour[i];
            t[4 * i] = BitConverter.HalfToUInt16Bits((Half)c.X);
            t[4 * i + 1] = BitConverter.HalfToUInt16Bits((Half)c.Y);
            t[4 * i + 2] = BitConverter.HalfToUInt16Bits((Half)c.Z);
            t[4 * i + 3] = BitConverter.HalfToUInt16Bits((Half)1f);
        }
        return t;
    }

    /// <summary>
    /// The map as the texture takes it: the open share, the covered share, what the floor throws up and what its cover
    /// throws back down, four half floats a cell, row by row northward.
    /// </summary>
    public ushort[] Halves()
    {
        var t = new ushort[Open.Length * 4];
        for (int i = 0; i < Open.Length; i++)
        {
            t[4 * i] = BitConverter.HalfToUInt16Bits((Half)Open[i]);
            t[4 * i + 1] = BitConverter.HalfToUInt16Bits((Half)Covered[i]);
            t[4 * i + 2] = BitConverter.HalfToUInt16Bits((Half)Bounce[i]);
            t[4 * i + 3] = BitConverter.HalfToUInt16Bits((Half)Returned[i]);
        }
        return t;
    }
}
