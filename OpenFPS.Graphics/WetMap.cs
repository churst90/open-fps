using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// Where the rain lands around the eye (docs/GRAPHICS.md section 7.3, stage 5 steps 1 and 6): a square of cells, each
/// the height of the topmost surface in its column, the water standing above that surface's texture, mm, and the dirt
/// (<see cref="Soiling"/>). A surface at or above its column's top is open to the rain; one below it is under a roof,
/// a bridge or an eave. Under a cover, the ground is out of doors when open air can be reached from it at a person's
/// height without passing a wall, and only that ground keeps the dirt: a room is swept. The shaders read it as a
/// texture (four half floats a cell): heights by the cell, the rest smoothed between cells.
/// Pure and world-only, so it is built on a niced thread; the render thread only uploads it.
/// </summary>
public sealed class WetMap
{
    /// <summary>Cells a side: 256 of half a metre is 128 m, past which a surface is taken as open.</summary>
    public const int DefaultSize = 256;

    /// <summary>Metres a cell: a column's top is that of the surface at its centre, so an eave is placed to this.</summary>
    public const float DefaultCellMetres = 0.5f;

    /// <summary>How far up a column's ray begins above the highest thing in the world, metres.</summary>
    private const float Headroom = 1f;

    /// <summary>The height below every column's surface that marks an empty column, metres above the base.</summary>
    public const float NoSurface = -1000f;

    /// <summary>The least air between a cover and the ground under it that makes it a cover, metres: a bench is not.</summary>
    public const float CoverGapMetres = 1f;

    /// <summary>The height above covered ground at which open air must be reached for it to be out of doors, metres.</summary>
    public const float ReachHeightMetres = 1f;

    /// <summary>The most a covered ground may rise or fall from one cell to the next and still be the same ground, metres.</summary>
    public const float StepMetres = 0.5f;

    /// <summary>How many faces a column's ray passes looking for the ground under its cover.</summary>
    private const int MostFaces = 16;

    /// <summary>What stands above a surface's texture, mm, given where its column's ray met it and its material.</summary>
    public delegate float Standing(Vector3 point, string material);

    public int Size { get; }
    public float CellMetres { get; }

    /// <summary>The engine x and z of cell (0, 0)'s outer corner: x east, z north.</summary>
    public Vector2 Origin { get; }

    /// <summary>The engine y heights are counted from: half floats are fine-grained near it, so it is the eye's.</summary>
    public float BaseY { get; }

    /// <summary>Each column's top, metres above <see cref="BaseY"/>; row by row northward, east along a row.</summary>
    public float[] Top { get; }

    /// <summary>The water standing above each column's top surface's texture, mm.</summary>
    public float[] WaterMm { get; }

    /// <summary>
    /// The ground under each column's cover, metres above <see cref="BaseY"/>: the first face below the top with at
    /// least <see cref="CoverGapMetres"/> of air over it. NaN where the column has no cover.
    /// </summary>
    public float[] Floor { get; }

    /// <summary>The dirt on a covered surface in each column, 0 where the cover is a room's or there is none.</summary>
    public float[] Sheltered { get; }

    /// <summary>
    /// The dirt settling on each column's top surface (0..1), before the rain washes it; or, negative, how worn bare
    /// the grass there is.
    /// </summary>
    public float[] Exposed { get; }

    private WetMap(int size, float cell, Vector2 origin, float baseY)
    {
        Size = size;
        CellMetres = cell;
        Origin = origin;
        BaseY = baseY;
        Top = new float[size * size];
        WaterMm = new float[size * size];
        Floor = new float[size * size];
        Sheltered = new float[size * size];
        Exposed = new float[size * size];
        Array.Fill(Floor, float.NaN);
    }

    /// <summary>The cell a point falls in, or false outside the map.</summary>
    public bool CellOf(Vector3 p, out int column, out int row)
    {
        column = (int)MathF.Floor((p.X - Origin.X) / CellMetres);
        row = (int)MathF.Floor((p.Z - Origin.Y) / CellMetres);
        return column >= 0 && row >= 0 && column < Size && row < Size;
    }

    /// <summary>Whether rain falling straight down reaches a point: outside the map, or at or above its column's top.</summary>
    public bool Open(Vector3 p, float toleranceMetres = 0.1f)
        => !CellOf(p, out int c, out int r) || p.Y - BaseY >= Top[r * Size + c] - toleranceMetres;

    /// <summary>
    /// The map centred on <paramref name="centre"/>: a ray straight down each column from above the world's highest
    /// piece, the first physical face it meets its top. <paramref name="standing"/> gives the water on that face, and
    /// <paramref name="soiling"/> the dirt; without it the map holds none.
    /// </summary>
    public static WetMap Build(TriangleWorld? world, Vector3 centre, Standing? standing = null, Soiling? soiling = null,
                               int size = DefaultSize, float cellMetres = DefaultCellMetres)
    {
        float half = size * cellMetres * 0.5f;
        // Snapped to whole cells, so a map rebuilt a step further on keeps every edge where it was.
        var origin = new Vector2(MathF.Floor((centre.X - half) / cellMetres) * cellMetres,
                                 MathF.Floor((centre.Z - half) / cellMetres) * cellMetres);
        var map = new WetMap(size, cellMetres, origin, centre.Y);
        Array.Fill(map.Top, NoSurface);
        if (world == null || world.InstanceCount == 0) return map;
        float high = float.MinValue, low = float.MaxValue;
        foreach (ref readonly var inst in world.Instances) { high = MathF.Max(high, inst.Max.Y); low = MathF.Min(low, inst.Min.Y); }
        float from = high + Headroom, reach = from - low + Headroom;
        var accept = new AcceptAll();
        var down = -Vector3.UnitY;
        for (int r = 0; r < size; r++)
        {
            float z = origin.Y + (r + 0.5f) * cellMetres;
            for (int c = 0; c < size; c++)
            {
                float x = origin.X + (c + 0.5f) * cellMetres;
                var o = new Vector3(x, from, z);
                if (!world.Closest(o, down, reach, GeometryLayers.Physical, RayFaces.Both, ref accept, out var hit)) continue;
                var at = o + down * hit.T;
                int i = r * size + c;
                map.Top[i] = at.Y - map.BaseY;
                string? material = standing != null || soiling != null ? world.SurfaceOf(hit).Material : null;
                if (standing != null) map.WaterMm[i] = MathF.Max(0f, standing(at, material!));
                if (soiling == null) continue;
                map.Floor[i] = GroundUnder(world, o, hit, reach) - map.BaseY;
                if (string.Equals(material, Soiling.WearsBare, StringComparison.OrdinalIgnoreCase)) map.Exposed[i] = -1f;
            }
        }
        if (soiling != null) map.Soil(world, soiling);
        return map;
    }

    /// <summary>
    /// The ground under a column's cover: going down from the top, the first face looking up with at least
    /// <see cref="CoverGapMetres"/> of air over it, the air beginning at the last face passed looking down (or at the
    /// top, when it is itself an underside). NaN when the column is solid to its foot.
    /// </summary>
    private static float GroundUnder(TriangleWorld world, Vector3 o, GeometryHit top, float reach)
    {
        var accept = new AcceptAll();
        var down = -Vector3.UnitY;
        bool air = top.Normal.Y < -0.5f;
        float ceiling = o.Y - top.T, t = top.T;
        for (int n = 0; n < MostFaces; n++)
        {
            if (!world.Closest(o, down, reach, GeometryLayers.Physical, RayFaces.Both, ref accept, out var hit, t + 1e-3f))
                return float.NaN;
            t = hit.T;
            float y = o.Y - t;
            if (hit.Normal.Y < -0.5f) { air = true; ceiling = y; }
            else if (hit.Normal.Y > 0.5f)
            {
                if (air && ceiling - y >= CoverGapMetres) return y;
                air = false;
            }
        }
        return float.NaN;
    }

    /// <summary>
    /// Lays the dirt: each column's top takes what settles there, or the wear where a walk crosses grass; covered ground
    /// takes what settles at its height when it is out of doors. Out of doors is found by flooding from every covered
    /// cell beside open air low enough to stand in, across covered ground that steps no more than
    /// <see cref="StepMetres"/>, each step a clear line at <see cref="ReachHeightMetres"/> over the ground: a wall
    /// thinner than a cell stops it as a thick one does, and a room's floor is never reached.
    /// </summary>
    private void Soil(TriangleWorld world, Soiling soiling)
    {
        var min = Origin;
        var max = Origin + new Vector2(Size * CellMetres, Size * CellMetres);
        var roads = Soiling.Near(soiling.Roads, min, max, 4f * Soiling.TrafficReachMetres);
        var walks = Soiling.Near(soiling.Walks, min, max, Soiling.WornHalfWidthMetres + Soiling.WornFadeMetres);
        int n = Size * Size;
        var road = new (float Metres, float Y)[n];
        for (int r = 0; r < Size; r++)
        {
            float z = Origin.Y + (r + 0.5f) * CellMetres;
            for (int c = 0; c < Size; c++)
            {
                float x = Origin.X + (c + 0.5f) * CellMetres;
                int i = r * Size + c;
                road[i] = Soiling.Nearest(roads, x, z);
                if (Top[i] <= NoSurface) continue;
                float wear = Exposed[i] < 0f && walks.Count > 0 ? Soiling.Wear(Soiling.Nearest(walks, x, z).Metres) : 0f;
                Exposed[i] = wear > 0f ? -wear : Soiling.Deposit(road[i].Metres, Top[i] + BaseY, road[i].Y);
            }
        }

        var outdoors = new bool[n];
        var queue = new Queue<int>();
        for (int i = 0; i < n; i++)
        {
            if (float.IsNaN(Floor[i])) continue;
            int r = i / Size, c = i % Size;
            if (OpenBeside(world, r, c)) { outdoors[i] = true; queue.Enqueue(i); }
        }
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            int r = i / Size, c = i % Size;
            for (int k = 0; k < 4; k++)
            {
                int rr = r + (k == 0 ? 1 : k == 1 ? -1 : 0), cc = c + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if (rr < 0 || cc < 0 || rr >= Size || cc >= Size) continue;
                int j = rr * Size + cc;
                if (outdoors[j] || float.IsNaN(Floor[j]) || MathF.Abs(Floor[j] - Floor[i]) > StepMetres
                    || !Clear(world, i, j)) continue;
                outdoors[j] = true;
                queue.Enqueue(j);
            }
        }
        for (int i = 0; i < n; i++)
            if (outdoors[i]) Sheltered[i] = Soiling.Deposit(road[i].Metres, Floor[i] + BaseY, road[i].Y);
    }

    /// <summary>
    /// Whether a cell beside covered cell (r, c) is open to the sky with its top below a person's height on (r, c)'s
    /// ground, and nothing stands between them there.
    /// </summary>
    private bool OpenBeside(TriangleWorld world, int r, int c)
    {
        int i = r * Size + c;
        for (int k = 0; k < 4; k++)
        {
            int rr = r + (k == 0 ? 1 : k == 1 ? -1 : 0), cc = c + (k == 2 ? 1 : k == 3 ? -1 : 0);
            if (rr < 0 || cc < 0 || rr >= Size || cc >= Size) continue;
            int j = rr * Size + cc;
            if (float.IsNaN(Floor[j]) && Top[j] < Floor[i] + ReachHeightMetres && Clear(world, i, j)) return true;
        }
        return false;
    }

    /// <summary>Whether nothing physical stands between cell i's middle and cell j's at a person's height on i's ground.</summary>
    private bool Clear(TriangleWorld world, int i, int j)
    {
        var accept = new AcceptAll();
        float y = BaseY + Floor[i] + ReachHeightMetres;
        var from = new Vector3(Origin.X + (i % Size + 0.5f) * CellMetres, y, Origin.Y + (i / Size + 0.5f) * CellMetres);
        var to = new Vector3(Origin.X + (j % Size + 0.5f) * CellMetres, y, Origin.Y + (j / Size + 0.5f) * CellMetres);
        return !world.Any(from, Vector3.Normalize(to - from), CellMetres, GeometryLayers.Physical, RayFaces.Both, ref accept);
    }

    /// <summary>
    /// The map as the texture takes it: top, water, the dirt under cover and the dirt or wear on top, four half floats a
    /// cell, row by row northward.
    /// </summary>
    public ushort[] Halves()
    {
        var t = new ushort[Top.Length * 4];
        for (int i = 0; i < Top.Length; i++)
        {
            t[4 * i] = BitConverter.HalfToUInt16Bits((Half)Top[i]);
            t[4 * i + 1] = BitConverter.HalfToUInt16Bits((Half)WaterMm[i]);
            t[4 * i + 2] = BitConverter.HalfToUInt16Bits((Half)Sheltered[i]);
            t[4 * i + 3] = BitConverter.HalfToUInt16Bits((Half)Exposed[i]);
        }
        return t;
    }
}
