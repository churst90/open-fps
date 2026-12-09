using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// How much of the sky each place round the eye sees (docs/GRAPHICS.md section 7.3): a square of cells, each with the
/// sky view factor (<see cref="SkyView"/>) just over its column's top and, where the column has a cover, under it at a
/// person's height on the floor nearest the eye's. The shaders scale the sky's light on each surface by it, so the
/// street seen from a room keeps its sky while the room has only what comes in by its door and windows. A covered
/// floor that is not the eye's takes the eye floor's answer: the floors the eye sees are mostly its own.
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

    private SkyMap(int size, float cell, Vector2 origin)
    {
        Size = size;
        CellMetres = cell;
        Origin = origin;
        Open = new float[size * size];
        Covered = new float[size * size];
    }

    /// <summary>The map centred on <paramref name="eye"/>, all open with no world.</summary>
    public static SkyMap Build(TriangleWorld? world, Vector3 eye, int size = DefaultSize, float cellMetres = DefaultCellMetres,
                               int rays = Rays)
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
                float floor = FloorNearest(world, o, top, reach, standing);
                if (!float.IsNaN(floor))
                    map.Covered[i] = SkyView.Factor(world, new Vector3(x, floor + OverFloorMetres, z), rays);
            }
        }
        map.FillUncovered();
        return map;
    }

    /// <summary>
    /// Of the floors under a column's cover (faces looking up with at least <see cref="WetMap.CoverGapMetres"/> of air
    /// over them up to the underside above, as <see cref="WetMap"/> finds its covered ground), the one nearest
    /// <paramref name="standing"/>; NaN when there is none.
    /// </summary>
    private static float FloorNearest(TriangleWorld world, Vector3 o, GeometryHit top, float reach, float standing)
    {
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
            if (hit.Normal.Y < -0.5f) { air = true; ceiling = y; }
            else if (hit.Normal.Y > 0.5f)
            {
                if (air && ceiling - y >= WetMap.CoverGapMetres
                    && (float.IsNaN(best) || MathF.Abs(y - standing) < MathF.Abs(best - standing)))
                    best = y;
                air = false;
            }
        }
        return best;
    }

    // A column with no cover of its own takes its covered neighbours' mean, or its own open answer.
    private void FillUncovered()
    {
        var filled = (float[])Covered.Clone();
        for (int r = 0; r < Size; r++)
            for (int c = 0; c < Size; c++)
            {
                int i = r * Size + c;
                if (!float.IsNaN(Covered[i])) continue;
                float sum = 0f;
                int count = 0;
                for (int dr = -1; dr <= 1; dr++)
                    for (int dc = -1; dc <= 1; dc++)
                    {
                        int rr = r + dr, cc = c + dc;
                        if (rr < 0 || cc < 0 || rr >= Size || cc >= Size) continue;
                        float v = Covered[rr * Size + cc];
                        if (float.IsNaN(v)) continue;
                        sum += v;
                        count++;
                    }
                filled[i] = count > 0 ? sum / count : Open[i];
            }
        Array.Copy(filled, Covered, filled.Length);
    }

    /// <summary>The sky seen at a point: its column's covered answer below the top, else its open one; off the map, the
    /// nearest edge cell's, as the shader's clamped sampler reads it.</summary>
    public float At(Vector3 p, bool covered)
    {
        int c = Math.Clamp((int)MathF.Floor((p.X - Origin.X) / CellMetres), 0, Size - 1);
        int r = Math.Clamp((int)MathF.Floor((p.Z - Origin.Y) / CellMetres), 0, Size - 1);
        return covered ? Covered[r * Size + c] : Open[r * Size + c];
    }

    /// <summary>The map as the texture takes it: the open and the covered share, two half floats a cell, row by row northward.</summary>
    public ushort[] Halves()
    {
        var t = new ushort[Open.Length * 2];
        for (int i = 0; i < Open.Length; i++)
        {
            t[2 * i] = BitConverter.HalfToUInt16Bits((Half)Open[i]);
            t[2 * i + 1] = BitConverter.HalfToUInt16Bits((Half)Covered[i]);
        }
        return t;
    }
}
