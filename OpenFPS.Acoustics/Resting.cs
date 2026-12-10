using System.Numerics;
using OpenFPS.Geometry;
using OpenFPS.Materials;

namespace OpenFPS.Acoustics;

/// <summary>
/// Which of a scene's boxes rest on another solid, found once when the scene is built, for
/// <see cref="WallTransmission.IsPost"/>: a post's shadow closes from both sides, but a kerb's only from above,
/// and the ground it lies on mirrors it (an image source), so it screens like a body twice its height.
///
/// <para>A box rests along one of its local axes when a face of its own on that axis meets a face of another
/// box that looks back at it, within <see cref="ContactMetres"/>, or is sunk into that box: its face lies inside
/// the other, which goes on past it, and the other's own face is not past the box's far side (a rail let into
/// a taller post is inside it from end to end and does not rest). The two must share some of their faces. The
/// ground that is terrain, no box, counts for a face that looks down at it. Only boxes that are posts by size
/// are asked: doubling a side can only make a body less of one.</para>
/// </summary>
public static class Resting
{
    /// <summary>How near two faces must be to be in contact, and the least a sunk face sticks out, metres.</summary>
    public const float ContactMetres = 0.02f;
    /// <summary>The least two faces share along each side to count as meeting, metres.</summary>
    private const float MinShare = 0.01f;
    /// <summary>A face looks at the ground when its normal is this far down.</summary>
    private const float DownCos = 0.9f;
    private const float Cell = 8f;
    private const int MaxCells = 4096;

    /// <summary>A box of the scene: where it stands, how big, how turned, and whether it is one that could be a post
    /// (<see cref="IsCandidate"/>).</summary>
    public readonly record struct Body(Vector3 Center, Vector3 Size, Quaternion Rotation, bool Candidate);

    /// <summary>Whether a box of this material and size is a post by size, of a dense solid stuff
    /// (<see cref="WallTransmission.BoxLossDb"/>): the only kind resting can change.</summary>
    public static bool IsCandidate(string? material, Vector3 size)
    {
        if (size.X <= 0f || size.Y <= 0f || size.Z <= 0f || !WallTransmission.IsPost(size.X, size.Y, size.Z)) return false;
        var p = AcousticRegistry.GetProperties(string.IsNullOrEmpty(material) ? "Generic" : material);
        return !p.Porous && p.DensityKgM3 > 0f;
    }

    /// <summary>For each box, the bits of its local axes it rests along (bit k for axis k); zero for most.
    /// <paramref name="groundAt"/> is the height of the ground that is no box, where there is any.</summary>
    public static int[] Axes(IReadOnlyList<Body> bodies, Func<float, float, float>? groundAt = null)
    {
        var result = new int[bodies.Count];
        bool any = false;
        foreach (var b in bodies) if (b.Candidate) { any = true; break; }
        if (!any) return result;

        var frames = new Frame[bodies.Count];
        var grid = new Dictionary<(int, int, int), List<int>>();
        var big = new List<int>();
        for (int i = 0; i < frames.Length; i++)
        {
            var b = bodies[i];
            if (b.Size.X <= 0f || b.Size.Y <= 0f || b.Size.Z <= 0f) continue;
            frames[i] = FrameOf(b);
            var lo = Key(frames[i].Min - new Vector3(ContactMetres)); var hi = Key(frames[i].Max + new Vector3(ContactMetres));
            long cells = (long)(hi.Item1 - lo.Item1 + 1) * (hi.Item2 - lo.Item2 + 1) * (hi.Item3 - lo.Item3 + 1);
            if (cells > MaxCells) { big.Add(i); continue; }
            for (int x = lo.Item1; x <= hi.Item1; x++)
                for (int y = lo.Item2; y <= hi.Item2; y++)
                    for (int z = lo.Item3; z <= hi.Item3; z++)
                    {
                        if (!grid.TryGetValue((x, y, z), out var l)) grid[(x, y, z)] = l = new List<int>(4);
                        l.Add(i);
                    }
        }

        var near = new HashSet<int>();
        for (int i = 0; i < bodies.Count; i++)
        {
            if (!bodies[i].Candidate || !frames[i].Valid) continue;
            var f = frames[i];
            near.Clear();
            var lo = Key(f.Min - new Vector3(ContactMetres)); var hi = Key(f.Max + new Vector3(ContactMetres));
            for (int x = lo.Item1; x <= hi.Item1; x++)
                for (int y = lo.Item2; y <= hi.Item2; y++)
                    for (int z = lo.Item3; z <= hi.Item3; z++)
                        if (grid.TryGetValue((x, y, z), out var l)) foreach (int o in l) near.Add(o);
            foreach (int o in big) near.Add(o);
            int mask = 0;
            for (int k = 0; k < 3; k++)
            {
                foreach (int o in near)
                {
                    if (o == i || !frames[o].Valid) continue;
                    if (Rests(f, k, frames[o])) { mask |= 1 << k; break; }
                }
                if ((mask & (1 << k)) == 0 && groundAt != null && RestsOnGround(f, k, groundAt)) mask |= 1 << k;
            }
            result[i] = mask;
        }
        return result;
    }

    private struct Frame
    {
        public bool Valid;
        public Vector3 Centre, Min, Max;
        public Vector3 Ax0, Ax1, Ax2;      // the box's local axes in the world
        public Vector3 Half;
        public readonly Vector3 Axis(int k) => k == 0 ? Ax0 : k == 1 ? Ax1 : Ax2;
        public readonly float HalfOf(int k) => k == 0 ? Half.X : k == 1 ? Half.Y : Half.Z;
    }

    private static Frame FrameOf(in Body b)
    {
        var q = b.Rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(b.Rotation);
        var f = new Frame
        {
            Valid = true, Centre = b.Center, Half = b.Size * 0.5f,
            Ax0 = Vector3.Transform(Vector3.UnitX, q), Ax1 = Vector3.Transform(Vector3.UnitY, q), Ax2 = Vector3.Transform(Vector3.UnitZ, q),
        };
        var ext = new Vector3(
            MathF.Abs(f.Ax0.X) * f.Half.X + MathF.Abs(f.Ax1.X) * f.Half.Y + MathF.Abs(f.Ax2.X) * f.Half.Z,
            MathF.Abs(f.Ax0.Y) * f.Half.X + MathF.Abs(f.Ax1.Y) * f.Half.Y + MathF.Abs(f.Ax2.Y) * f.Half.Z,
            MathF.Abs(f.Ax0.Z) * f.Half.X + MathF.Abs(f.Ax1.Z) * f.Half.Y + MathF.Abs(f.Ax2.Z) * f.Half.Z);
        f.Min = b.Center - ext; f.Max = b.Center + ext;
        return f;
    }

    private static (int, int, int) Key(Vector3 p)
        => ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell));

    /// <summary>Whether box <paramref name="b"/> rests on <paramref name="s"/> through either face on its axis <paramref name="k"/>.</summary>
    private static bool Rests(in Frame b, int k, in Frame s)
    {
        if (b.Min.X > s.Max.X + ContactMetres || s.Min.X > b.Max.X + ContactMetres || b.Min.Y > s.Max.Y + ContactMetres
            || s.Min.Y > b.Max.Y + ContactMetres || b.Min.Z > s.Max.Z + ContactMetres || s.Min.Z > b.Max.Z + ContactMetres) return false;
        var ak = b.Axis(k);
        // The other's axis lying along ours.
        int j = -1;
        for (int m = 0; m < 3; m++) if (MathF.Abs(Vector3.Dot(ak, s.Axis(m))) > 0.9999f) { j = m; break; }
        if (j < 0) return false;
        float hb = b.HalfOf(k), hs = s.HalfOf(j);
        var d = s.Centre - b.Centre;
        int ku = (k + 1) % 3, kv = (k + 2) % 3;
        // Share of the two faces in the plane across the axis: the other's extent along our two other sides.
        float du = Vector3.Dot(d, b.Axis(ku)), dv = Vector3.Dot(d, b.Axis(kv));
        float eu = 0f, ev = 0f;
        for (int m = 0; m < 3; m++)
        {
            if (m == j) continue;
            eu += MathF.Abs(Vector3.Dot(s.Axis(m), b.Axis(ku))) * s.HalfOf(m);
            ev += MathF.Abs(Vector3.Dot(s.Axis(m), b.Axis(kv))) * s.HalfOf(m);
        }
        if (MathF.Min(b.HalfOf(ku), du + eu) - MathF.Max(-b.HalfOf(ku), du - eu) <= MinShare) return false;
        if (MathF.Min(b.HalfOf(kv), dv + ev) - MathF.Max(-b.HalfOf(kv), dv - ev) <= MinShare) return false;
        // Along the axis, from our middle: the other spans c - hs .. c + hs. Seen from either face of ours, it
        // must begin at the face or inside the box, and run on to the face or past it.
        float c = Vector3.Dot(d, ak);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float cs = c * sign;                       // the other's middle, measured outward through this face
            float near = cs - hs, far = cs + hs;
            if (near > hb + ContactMetres || far < hb - ContactMetres) continue;   // not at the face
            if (near <= -hb + ContactMetres) continue;                              // round the box from end to end
            return true;
        }
        return false;
    }

    /// <summary>Whether the face of <paramref name="b"/> on axis <paramref name="k"/> that looks down is on the
    /// ground, which is no box: its middle is within contact of the surface, or under it, and the box reaches above.</summary>
    private static bool RestsOnGround(in Frame b, int k, Func<float, float, float> groundAt)
    {
        var ak = b.Axis(k);
        if (MathF.Abs(ak.Y) < DownCos) return false;
        float sign = ak.Y < 0f ? 1f : -1f;           // the face that looks down is at +sign along the axis
        var under = b.Centre + ak * (sign * b.HalfOf(k));
        var over = b.Centre - ak * (sign * b.HalfOf(k));
        float g = groundAt(b.Centre.X, b.Centre.Z);
        return under.Y <= g + ContactMetres && over.Y > g + ContactMetres;
    }

    /// <summary>The height of the ground of terrain tiles under (x, z), the scene's ground that is no box;
    /// null when there are no tiles.</summary>
    public static Func<float, float, float>? GroundOf(IReadOnlyList<SolidSpec>? terrains)
    {
        if (terrains == null) return null;
        List<(Heightfield Field, Vector3 Corner)>? tiles = null;
        foreach (var t in terrains)
            if (t.Terrain != null) (tiles ??= new()).Add((t.Terrain, t.TerrainCorner));
        if (tiles == null) return null;
        return (x, z) =>
        {
            foreach (var (field, c) in tiles)
            {
                float h = field.HeightAt(x - c.X, z - c.Z);
                if (!float.IsNaN(h)) return h;
            }
            return float.NegativeInfinity;
        };
    }
}
