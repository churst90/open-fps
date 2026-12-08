using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// Where the rain lands around the eye (docs/GRAPHICS.md section 7.3, stage 5 step 1): a square of cells, each the
/// height of the topmost surface in its column and the water standing above that surface's texture, mm. A surface at
/// or above its column's top is open to the rain; one below it is under a roof, a bridge or an eave. The shaders read
/// it as a texture (two half floats a cell): heights by the cell, water smoothed between cells.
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

    private WetMap(int size, float cell, Vector2 origin, float baseY)
    {
        Size = size;
        CellMetres = cell;
        Origin = origin;
        BaseY = baseY;
        Top = new float[size * size];
        WaterMm = new float[size * size];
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
    /// piece, the first physical face it meets its top. <paramref name="standing"/> gives the water on that face.
    /// </summary>
    public static WetMap Build(TriangleWorld? world, Vector3 centre, Standing? standing = null,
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
                if (standing != null) map.WaterMm[i] = MathF.Max(0f, standing(at, world.SurfaceOf(hit).Material));
            }
        }
        return map;
    }

    /// <summary>The map as the texture takes it: top and water, two half floats a cell, row by row northward.</summary>
    public ushort[] Halves()
    {
        var t = new ushort[Top.Length * 2];
        for (int i = 0; i < Top.Length; i++)
        {
            t[2 * i] = BitConverter.HalfToUInt16Bits((Half)Top[i]);
            t[2 * i + 1] = BitConverter.HalfToUInt16Bits((Half)WaterMm[i]);
        }
        return t;
    }
}
