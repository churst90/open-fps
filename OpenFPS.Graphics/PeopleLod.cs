using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// Reduced bodies for distance (docs/GRAPHICS.md, stage 9): two coarser skins made once, off any frame, by
/// half-edge collapses with Garland and Heckbert's quadric error. Every vertex a level keeps is one of MakeHuman's
/// own, so a person's reduced mesh is their full positions and weights at those vertices and needs no data per
/// person. Boundary, material-seam and eye vertices stay put, and the limbs' ends are weighted to collapse last;
/// the choosing rule below projects a level's measured error to a pixel on screen or a texel in a shadow map.
/// <para>The levels are not drawn yet: a later step places them in WorldPicture.</para>
/// </summary>
public static class PeopleLod
{
    /// <summary>
    /// A reduced skin: the base vertices it keeps (raw <see cref="Human"/> indices, ascending), its triangles over
    /// those vertices, each triangle's surface slot, and what each triangle came from. The arrays are shared by
    /// every body; nothing in them depends on a person's shape. Triangles keep their source order so the same
    /// build gives the same arrays on every machine.
    /// </summary>
    public sealed class Level
    {
        public required int Number { get; init; }
        public required int[] Vertices { get; init; }
        public required int[] Indices { get; init; }
        public required byte[] Surfaces { get; init; }
        internal int[] Sources { get; init; } = Array.Empty<int>();

        /// <summary>The kept vertices' own four bones and weights, in the level's vertex order.</summary>
        public required int[] BoneIndices { get; init; }
        public required float[] BoneWeights { get; init; }
        public int Triangles => Indices.Length / 3;

        /// <summary>The largest surface error measured over the spread and the walk poses, as a share of body
        /// height: what the choosing rule projects to a pixel or a shadow texel.</summary>
        public float ErrorPerHeight { get; internal set; }
        public float MeanErrorPerHeight { get; internal set; }
    }

    // The triangle fractions the two levels aim at.
    private static readonly int[] Divisors = { 4, 16 };

    /// <summary>MakeHuman's own neutral positions, the first body of every spread.</summary>
    public static Vector3[] BaseMesh() => Human.Data.Value.Base;

    /// <summary>
    /// Makes the levels. <paramref name="spread"/> is the bodies and poses no collapse may flip a triangle on, as
    /// base-indexed positions (what <see cref="Human.Skinned"/> and <see cref="Human.Standing"/> give); the first is
    /// the base mesh itself. It takes some seconds, so a caller runs it once off the render thread. The result does
    /// not depend on the order or the machine it is made on.
    /// </summary>
    public static Level[] Build(IReadOnlyList<Vector3[]> spread)
    {
        var d = Human.Data.Value;
        int count = d.Drawn.Length;
        var at = new int[d.Base.Length];
        Array.Fill(at, -1);
        for (int i = 0; i < count; i++) at[d.Drawn[i]] = i;

        int quads = d.Quads.Length;
        int triangles = quads * 2;
        var tri = new int[triangles * 3];
        var surface = new byte[triangles];
        for (int q = 0; q < quads; q++)
        {
            var quad = d.Quads[q];
            int a = at[quad.A], b = at[quad.B], c = at[quad.C], e = at[quad.D];
            int t = q * 2;
            tri[t * 3] = a; tri[t * 3 + 1] = b; tri[t * 3 + 2] = c;
            tri[t * 3 + 3] = a; tri[t * 3 + 4] = c; tri[t * 3 + 5] = e;
            surface[t] = surface[t + 1] = (byte)d.QuadSurface[q];
        }

        // The normal each triangle had before any collapse: a triangle may turn a little with every half-edge, and
        // this is what says whether all those turns have added up to a flip.
        var original = new Vector3[triangles];
        for (int t = 0; t < triangles; t++)
            original[t] = Vector3.Cross(d.Base[d.Drawn[tri[t * 3 + 1]]] - d.Base[d.Drawn[tri[t * 3]]],
                                        d.Base[d.Drawn[tri[t * 3 + 2]]] - d.Base[d.Drawn[tri[t * 3]]]);

        var shapes = spread;
        var shapeNormals = new Vector3[shapes.Count][];
        for (int s = 0; s < shapes.Count; s++)
        {
            shapeNormals[s] = new Vector3[triangles];
            for (int t = 0; t < triangles; t++)
                shapeNormals[s][t] = Vector3.Cross(shapes[s][d.Drawn[tri[t * 3 + 1]]] - shapes[s][d.Drawn[tri[t * 3]]],
                                                   shapes[s][d.Drawn[tri[t * 3 + 2]]] - shapes[s][d.Drawn[tri[t * 3]]]);
        }

        var onVertex = new List<int>[count];
        for (int v = 0; v < count; v++) onVertex[v] = new List<int>(8);
        for (int t = 0; t < triangles; t++)
        {
            onVertex[tri[t * 3]].Add(t);
            onVertex[tri[t * 3 + 1]].Add(t);
            onVertex[tri[t * 3 + 2]].Add(t);
        }

        // A vertex on a material seam or an open rim does not move, and neither does an eye: the seams the eye reads
        // at a distance are the last thing a collapse may blur.
        var boundary = new bool[count];
        var edges = new Dictionary<long, int>();
        for (int t = 0; t < triangles; t++)
            for (int k = 0; k < 3; k++)
            {
                int a = tri[t * 3 + k], b = tri[t * 3 + (k + 1) % 3];
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                edges[key] = edges.GetValueOrDefault(key) + 1;
            }
        foreach (var (key, n) in edges)
            if (n != 2)
            {
                boundary[(int)(key >> 32)] = true;
                boundary[(int)(key & 0xffffffff)] = true;
            }
        var seam = new bool[count];
        var seen = new HashSet<byte>[count];
        for (int v = 0; v < count; v++) seen[v] = new HashSet<byte>();
        for (int t = 0; t < triangles; t++)
            for (int k = 0; k < 3; k++) seen[tri[t * 3 + k]].Add(surface[t]);
        for (int v = 0; v < count; v++) seam[v] = seen[v].Count > 1;

        var eye = new bool[count];
        for (int t = 0; t < triangles; t++)
            if (surface[t] == (byte)Human.Surface.Eyes)
                for (int k = 0; k < 3; k++) eye[tri[t * 3 + k]] = true;

        var fixedVertex = new bool[count];
        for (int v = 0; v < count; v++) fixedVertex[v] = boundary[v] || seam[v] || eye[v];

        // The quadrics are the base mesh's: a body's own shape changes the error, not the collapse order. Faces are
        // worth their area, and the head, hands and feet four times as much so a coarse level keeps their shape.
        var quadric = new double[count * 10];
        var importance = new double[count];
        for (int v = 0; v < count; v++) importance[v] = EndOfLimb(d, d.Drawn[v]) ? 4.0 : 1.0;
        for (int t = 0; t < triangles; t++)
        {
            Vector3 a = d.Base[d.Drawn[tri[t * 3]]];
            Vector3 b = d.Base[d.Drawn[tri[t * 3 + 1]]];
            Vector3 c = d.Base[d.Drawn[tri[t * 3 + 2]]];
            var cross = Vector3.Cross(b - a, c - a);
            float length = cross.Length();
            if (length < 1e-12f) continue;
            var normal = cross / length;
            float weight = length * 0.5f;
            float plane = -Vector3.Dot(normal, a);
            double nx = normal.X, ny = normal.Y, nz = normal.Z, pd = plane;
            for (int k = 0; k < 3; k++)
            {
                int v = tri[t * 3 + k];
                int o = v * 10;
                double w = weight;
                quadric[o] += w * nx * nx;
                quadric[o + 1] += w * nx * ny;
                quadric[o + 2] += w * nx * nz;
                quadric[o + 3] += w * nx * pd;
                quadric[o + 4] += w * ny * ny;
                quadric[o + 5] += w * ny * nz;
                quadric[o + 6] += w * ny * pd;
                quadric[o + 7] += w * nz * nz;
                quadric[o + 8] += w * nz * pd;
                quadric[o + 9] += w * pd * pd;
            }
        }
        for (int v = 0; v < count; v++)
            if (importance[v] != 1.0)
                for (int k = 0; k < 10; k++) quadric[v * 10 + k] *= importance[v];

        var alive = new bool[count];
        Array.Fill(alive, true);
        var triAlive = new bool[triangles];
        Array.Fill(triAlive, true);

        var levels = new Level[Divisors.Length];
        int aliveTriangles = triangles;
        int next = 0;
        int collapsed = 0;

        var queue = new PriorityQueue<Edge, Edge>();
        var versions = new Dictionary<long, int>();
        var stamp = new int[triangles];
        int stampNow = 0;

        void Push(int a, int b)
        {
            if (a == b) return;
            int lo = a < b ? a : b, hi = a < b ? b : a;
            double atLo = Cost(quadric, d, d.Drawn, lo, hi, lo);
            double atHi = Cost(quadric, d, d.Drawn, lo, hi, hi);
            int target = atLo < atHi ? lo : atHi < atLo ? hi : lo;
            long key = EdgeKey(lo, hi);
            int version = versions.GetValueOrDefault(key) + 1;
            versions[key] = version;
            queue.Enqueue(new Edge(atLo < atHi ? atLo : atHi, lo, hi, target, version),
                          new Edge(atLo < atHi ? atLo : atHi, lo, hi, target, version));
        }

        foreach (long key in edges.Keys.OrderBy(k => k))
        {
            int a = (int)(key >> 32), b = (int)(key & 0xffffffff);
            Push(a, b);
        }

        while (queue.TryDequeue(out var edge, out _))
        {
            int a = edge.A, b = edge.B;
            if (!alive[a] || !alive[b]) continue;
            long key = EdgeKey(a, b);
            if (!versions.TryGetValue(key, out int version) || version != edge.Version) continue;
            if (fixedVertex[a] || fixedVertex[b]) continue;
            // A collapse across a bone's edge would blend two bones' own skin into one vertex in the walk; keep each
            // bone's region whole so no joint tears.
            if (d.Heaviest[d.Drawn[a]] != d.Heaviest[d.Drawn[b]]) continue;
            if (!Collapsible(tri, triAlive, onVertex, a, b, out _)) continue;
            if (Flips(tri, triAlive, onVertex, original, shapes, shapeNormals, d, d.Drawn, a, b, edge.Target)) continue;

            // Half-edge: the source goes, the target keeps its own place and weights.
            int source = edge.Target == a ? b : a;
            int target = edge.Target;
            for (int k = 0; k < 10; k++) quadric[target * 10 + k] += quadric[source * 10 + k];
            alive[source] = false;

            // Rebuild the target's triangles: the edge's two die, the source's others take its place.
            stampNow++;
            var around = new List<int>(onVertex[target].Count + onVertex[source].Count);
            foreach (int t in onVertex[target])
                if (triAlive[t] && stamp[t] != stampNow) { stamp[t] = stampNow; around.Add(t); }
            foreach (int t in onVertex[source])
                if (triAlive[t] && stamp[t] != stampNow) { stamp[t] = stampNow; around.Add(t); }
            foreach (int t in around)
            {
                bool hasA = tri[t * 3] == a || tri[t * 3 + 1] == a || tri[t * 3 + 2] == a;
                bool hasB = tri[t * 3] == b || tri[t * 3 + 1] == b || tri[t * 3 + 2] == b;
                if (hasA && hasB) { triAlive[t] = false; aliveTriangles--; continue; }
                for (int k = 0; k < 3; k++)
                    if (tri[t * 3 + k] == source) tri[t * 3 + k] = target;
            }
            onVertex[source] = new List<int>(0);
            onVertex[target] = around.Where(t => triAlive[t]).ToList();

            // Only the target's edges can have changed cost.
            var pushed = new HashSet<long>();
            foreach (int t in onVertex[target])
                for (int k = 0; k < 3; k++)
                {
                    int x = tri[t * 3 + k], y = tri[t * 3 + (k + 1) % 3];
                    if (x == y || x == source || y == source) continue;
                    long e = EdgeKey(x, y);
                    if (pushed.Add(e)) Push(x, y);
                }

            collapsed++;
            while (next < Divisors.Length && aliveTriangles <= triangles / Divisors[next])
            {
                levels[next] = Snapshot(next + 1, alive, tri, triAlive, surface, d.Drawn);
                next++;
            }
            if (next == Divisors.Length) break;
        }
        // If the skin cannot reach a target, the levels that were made still stand; the last target repeats.
        while (next < Divisors.Length)
        {
            levels[next] = next == 0
                ? Snapshot(1, alive, tri, triAlive, surface, d.Drawn)
                : Snapshot(next + 1, alive, tri, triAlive, surface, d.Drawn);
            next++;
        }
        _ = collapsed;
        foreach (var level in levels) Measure(level, shapes);
        return levels;
    }

    /// <summary>A collapsed triangle's normal may turn this far from the one it had (a cosine); well short of
    /// a flip, so a body the spread does not hold has room.</summary>
    internal const float FlipDot = 0.2f;

    // Whether a normal has turned past FlipDot, without the square roots: the cosine is dot over both lengths.
    private static bool Turned(Vector3 before, Vector3 now)
    {
        float dot = Vector3.Dot(before, now);
        return dot <= 0f || dot * dot <= FlipDot * FlipDot * before.LengthSquared() * now.LengthSquared();
    }

    private static long EdgeKey(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

    private static double Cost(double[] q, Human.Baked d, int[] drawn, int a, int b, int target)
    {
        Vector3 p = d.Base[drawn[target]];
        return Evaluate(q, a, b, p);
    }

    private static double Evaluate(double[] q, int a, int b, Vector3 p)
    {
        int oa = a * 10, ob = b * 10;
        double x = p.X, y = p.Y, z = p.Z;
        return (q[oa] + q[ob]) * x * x + 2 * (q[oa + 1] + q[ob + 1]) * x * y
             + 2 * (q[oa + 2] + q[ob + 2]) * x * z + 2 * (q[oa + 3] + q[ob + 3]) * x
             + (q[oa + 4] + q[ob + 4]) * y * y + 2 * (q[oa + 5] + q[ob + 5]) * y * z
             + 2 * (q[oa + 6] + q[ob + 6]) * y + (q[oa + 7] + q[ob + 7]) * z * z
             + 2 * (q[oa + 8] + q[ob + 8]) * z + q[oa + 9] + q[ob + 9];
    }

    // The link condition: an interior edge's two ends share exactly the two vertices opposite it.
    private static bool Collapsible(int[] tri, bool[] triAlive, List<int>[] onVertex, int a, int b, out int shared)
    {
        shared = 0;
        var neighbours = new HashSet<int>();
        int edgeTriangles = 0;
        foreach (int t in onVertex[a])
        {
            if (!triAlive[t]) continue;
            bool hasB = tri[t * 3] == b || tri[t * 3 + 1] == b || tri[t * 3 + 2] == b;
            if (hasB) { edgeTriangles++; continue; }
            for (int k = 0; k < 3; k++)
            {
                int v = tri[t * 3 + k];
                if (v != a) neighbours.Add(v);
            }
        }
        if (edgeTriangles != 2) return false;
        var common = new HashSet<int>();
        foreach (int t in onVertex[b])
        {
            if (!triAlive[t]) continue;
            for (int k = 0; k < 3; k++)
            {
                int v = tri[t * 3 + k];
                if (v != b && neighbours.Contains(v)) common.Add(v);
            }
        }
        shared = common.Count;
        return shared == edgeTriangles;
    }

    // No triangle the collapse touches may turn over; positions are fixed, so this holds for every body.
    private static bool Flips(int[] tri, bool[] triAlive, List<int>[] onVertex, Vector3[] original,
                              IReadOnlyList<Vector3[]> shapes, Vector3[][] shapeNormals, Human.Baked d, int[] drawn,
                              int a, int b, int target)
    {
        var tested = new HashSet<int>();
        foreach (int v in new[] { a, b })
            foreach (int t in onVertex[v])
            {
                if (!triAlive[t] || !tested.Add(t)) continue;
                int x = tri[t * 3], y = tri[t * 3 + 1], z = tri[t * 3 + 2];
                bool hasA = x == a || y == a || z == a, hasB = x == b || y == b || z == b;
                if (hasA && hasB) continue;
                int nx = x == a || x == b ? target : x;
                int ny = y == a || y == b ? target : y;
                int nz = z == a || z == b ? target : z;
                var now = Normal(d, drawn, nx, ny, nz);
                if (now.LengthSquared() == 0f) return true;
                if (original[t].LengthSquared() >= 1e-14f
                    && Turned(original[t], now)) return true;
                // The same triangle on the bodies the topology must serve: a fitted head or hand can turn a face the
                // base mesh leaves upright.
                for (int s = 0; s < shapes.Count; s++)
                {
                    var p = shapes[s];
                    var x0 = p[d.Drawn[nx]]; var y0 = p[d.Drawn[ny]]; var z0 = p[d.Drawn[nz]];
                    var body = Vector3.Cross(y0 - x0, z0 - x0);
                    var before = shapeNormals[s][t];
                    if (before.LengthSquared() < 1e-14f) continue;
                    if (body.LengthSquared() == 0f) return true;
                    if (Turned(before, body)) return true;
                }
            }
        return false;
    }

    private static Vector3 Normal(Human.Baked d, int[] drawn, int a, int b, int c)
        => Vector3.Cross(d.Base[drawn[b]] - d.Base[drawn[a]], d.Base[drawn[c]] - d.Base[drawn[a]]);

    // Whether a vertex's heaviest bone is the head, a hand or a foot: the parts a distant eye still sees.
    private static bool EndOfLimb(Human.Baked d, int vertex)
    {
        int bone = d.Heaviest[vertex];
        if (bone < 0) return false;
        string name = d.Bones[bone].Name;
        if (name.EndsWith("_l") || name.EndsWith("_r")) name = name[..^2];
        return name is "head" or "hand" or "foot" or "ball"
            or "index_01" or "index_02" or "index_03"
            or "middle_01" or "middle_02" or "middle_03"
            or "pinky_01" or "pinky_02" or "pinky_03"
            or "ring_01" or "ring_02" or "ring_03"
            or "thumb_01" or "thumb_02" or "thumb_03";
    }

    private static Level Snapshot(int number, bool[] alive, int[] tri, bool[] triAlive, byte[] surface, int[] drawn)
    {
        var map = new int[alive.Length];
        Array.Fill(map, -1);
        var kept = new List<int>();
        for (int v = 0; v < alive.Length; v++)
            if (alive[v]) { map[v] = kept.Count; kept.Add(v); }
        var indices = new List<int>();
        var surfaces = new List<byte>();
        var sources = new List<int>();
        for (int t = 0; t < triAlive.Length; t++)
        {
            if (!triAlive[t]) continue;
            indices.Add(map[tri[t * 3]]);
            indices.Add(map[tri[t * 3 + 1]]);
            indices.Add(map[tri[t * 3 + 2]]);
            surfaces.Add(surface[t]);
            sources.Add(t);
        }
        var d = Human.Data.Value;
        var boneIndices = new int[kept.Count * 4];
        var boneWeights = new float[kept.Count * 4];
        for (int i = 0; i < kept.Count; i++)
        {
            var weights = d.VertexWeights[drawn[kept[i]]];
            for (int k = 0; k < 4; k++)
            {
                boneIndices[i * 4 + k] = k < weights.Length ? weights[k].Bone : 0;
                boneWeights[i * 4 + k] = k < weights.Length ? weights[k].Weight : 0f;
            }
        }
        return new Level
        {
            BoneIndices = boneIndices,
            BoneWeights = boneWeights,
            Number = number,
            Vertices = kept.Select(v => drawn[v]).ToArray(),
            Indices = indices.ToArray(),
            Surfaces = surfaces.ToArray(),
            Sources = sources.ToArray(),
        };
    }

    private readonly struct Edge(double cost, int a, int b, int target, int version) : IComparable<Edge>
    {
        public readonly double Cost = cost;
        public readonly int A = a, B = b, Target = target, Version = version;

        public int CompareTo(Edge other)
        {
            int c = Cost.CompareTo(other.Cost);
            if (c != 0) return c;
            c = A.CompareTo(other.A);
            if (c != 0) return c;
            c = B.CompareTo(other.B);
            if (c != 0) return c;
            c = Target.CompareTo(other.Target);
            return c != 0 ? c : Version.CompareTo(other.Version);
        }
    }

    /// <summary>
    /// Measures the level's surface error over the spread: for each pose, how far each full vertex stands from the
    /// reduced surface, as a share of that body's height. The level keeps the largest share and the mean share.
    /// </summary>
    internal static void Measure(Level level, IReadOnlyList<Vector3[]> spread)
    {
        var d = Human.Data.Value;
        float worst = 0f;
        double sum = 0;
        long counted = 0;
        foreach (var positions in spread)
        {
            float low = float.MaxValue, high = float.MinValue;
            foreach (int raw in d.Drawn) { low = MathF.Min(low, positions[raw].Y); high = MathF.Max(high, positions[raw].Y); }
            float height = high - low;
            var (max, total, n) = SurfaceDistance(level, positions);
            worst = MathF.Max(worst, max / height);
            sum += total / height;
            counted += n;
        }
        level.ErrorPerHeight = worst;
        level.MeanErrorPerHeight = (float)(sum / counted);
    }

    /// <summary>The largest and the summed distance, in metres, of the full skin's vertices from a level's surface.</summary>
    internal static (float Max, double Sum, int Count) SurfaceDistance(Level level, Vector3[] positions)
    {
        var d = Human.Data.Value;
        var kept = new Vector3[level.Vertices.Length];
        for (int i = 0; i < kept.Length; i++) kept[i] = positions[level.Vertices[i]];

        // A grid of the reduced triangles, each filed in every cell its box reaches, widened by the search radius.
        const float Cell = 0.05f, Reach = 0.05f;
        var grid = new Dictionary<long, List<int>>();
        for (int t = 0; t < level.Triangles; t++)
        {
            Vector3 a = kept[level.Indices[t * 3]], b = kept[level.Indices[t * 3 + 1]], c = kept[level.Indices[t * 3 + 2]];
            var lo = Vector3.Min(a, Vector3.Min(b, c)) - new Vector3(Reach);
            var hi = Vector3.Max(a, Vector3.Max(b, c)) + new Vector3(Reach);
            for (int x = (int)MathF.Floor(lo.X / Cell); x <= (int)MathF.Floor(hi.X / Cell); x++)
                for (int y = (int)MathF.Floor(lo.Y / Cell); y <= (int)MathF.Floor(hi.Y / Cell); y++)
                    for (int z = (int)MathF.Floor(lo.Z / Cell); z <= (int)MathF.Floor(hi.Z / Cell); z++)
                    {
                        long key = CellKey(x, y, z);
                        if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                        list.Add(t);
                    }
        }
        float max = 0f;
        double sum = 0;
        foreach (int raw in d.Drawn)
        {
            var p = positions[raw];
            float best = float.MaxValue;
            if (grid.TryGetValue(CellKey((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell),
                                         (int)MathF.Floor(p.Z / Cell)), out var near))
                foreach (int t in near)
                    best = MathF.Min(best, DistanceToTriangle(p, kept[level.Indices[t * 3]],
                        kept[level.Indices[t * 3 + 1]], kept[level.Indices[t * 3 + 2]]));
            // Nothing within the reach: the full search, rare and only for a vertex far from everything.
            if (best > Reach)
                for (int t = 0; t < level.Triangles; t++)
                    best = MathF.Min(best, DistanceToTriangle(p, kept[level.Indices[t * 3]],
                        kept[level.Indices[t * 3 + 1]], kept[level.Indices[t * 3 + 2]]));
            max = MathF.Max(max, best);
            sum += best;
        }
        return (max, sum, d.Drawn.Length);
    }

    private static long CellKey(int x, int y, int z)
        => ((long)(x & 0x1fffff) << 42) | ((long)(y & 0x1fffff) << 21) | (long)(z & 0x1fffff);

    // The distance from a point to a triangle (Ericson, Real-Time Collision Detection, 5.1.5).
    private static float DistanceToTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f) return (p - a).Length();
        Vector3 bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) return (p - b).Length();
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f) return (p - (a + ab * (d1 / (d1 - d3)))).Length();
        Vector3 cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) return (p - c).Length();
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f) return (p - (a + ac * (d2 / (d2 - d6)))).Length();
        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
            return (p - (b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6))))).Length();
        float denom = 1f / (va + vb + vc);
        return (p - (a + ab * (vb * denom) + ac * (vc * denom))).Length();
    }

    /// <summary>
    /// A body's skin at <paramref name="level"/>: its full positions at the level's own vertices, the level's
    /// triangles, and those vertices' own four bone weights, for the GPU to skin with. No new data per person: the
    /// bone data is the level's, made once.
    /// </summary>
    public static (MeshAsset Shape, Vector3[] Normals, int[] BoneIndices, float[] BoneWeights) DrawnSkinned(
        Vector3[] positions, Level level)
    {
        int n = level.Vertices.Length;
        var kept = new Vector3[n];
        for (int i = 0; i < n; i++) kept[i] = positions[level.Vertices[i]];
        int[] indices = level.Indices;
        var surfaces = level.Surfaces;
        var normals = new Vector3[n];
        for (int t = 0; t < surfaces.Length; t++)
        {
            int a = indices[t * 3], b = indices[t * 3 + 1], c = indices[t * 3 + 2];
            var normal = Vector3.Cross(kept[b] - kept[a], kept[c] - kept[a]);
            normals[a] += normal; normals[b] += normal; normals[c] += normal;
        }
        for (int i = 0; i < n; i++)
            normals[i] = normals[i].LengthSquared() > 0f ? Vector3.Normalize(normals[i]) : Vector3.UnitY;
        return (new MeshAsset(kept, indices, surfaces, closed: true, convex: false),
                normals, level.BoneIndices, level.BoneWeights);
    }

    /// <summary>Its triangles as a shape, without the skin data.</summary>
    public static (MeshAsset Shape, Vector3[] Normals) Drawn(Vector3[] positions, Level level)
    {
        var (shape, normals, _, _) = DrawnSkinned(positions, level);
        return (shape, normals);
    }

    /// <summary>
    /// The level to draw, 0 for the full skin: the coarsest whose measured error is under <see cref="CoarsenPixels"/>
    /// on a sample <paramref name="sampleMetres"/> across at the body, a pixel on screen or a texel in a shadow map.
    /// A body already at <paramref name="current"/> goes back to a finer one only when that level's error has passed
    /// <see cref="RefinePixels"/>: the dead band keeps a person at a switch distance from flickering.
    /// </summary>
    public static int Choose(IReadOnlyList<Level> levels, float heightMetres, float sampleMetres, int current = 0)
    {
        if (sampleMetres <= 0f) return 0;
        int coarsest = 0;
        for (int i = 0; i < levels.Count; i++)
            if (levels[i].ErrorPerHeight * heightMetres / sampleMetres <= CoarsenPixels) coarsest = i + 1;
        current = Math.Clamp(current, 0, levels.Count);
        if (coarsest > current) return coarsest;
        if (coarsest < current)
        {
            float now = levels[current - 1].ErrorPerHeight * heightMetres / sampleMetres;
            if (now > RefinePixels) return coarsest;
        }
        return current;
    }

    /// <summary>How many metres a screen pixel spans a body <paramref name="distanceMetres"/> away.</summary>
    public static float ScreenSampleMetres(float distanceMetres, float fovDegrees, int pictureHeightPixels)
        => 2f * distanceMetres * MathF.Tan(fovDegrees * MathF.PI / 360f) / pictureHeightPixels;

    /// <summary>The same rule for a shadow pass: a texel is the sample, so the caller gives its metres at the body.</summary>
    public static int ChooseForShadow(IReadOnlyList<Level> levels, float heightMetres, float texelMetres, int current = 0)
        => Choose(levels, heightMetres, texelMetres, current);

    /// <summary>The screen rule: distance, the view's vertical field of view and the picture's height in pixels.</summary>
    public static int ChooseForScreen(IReadOnlyList<Level> levels, float heightMetres, float distanceMetres,
                                      float fovDegrees, int pictureHeightPixels, int current = 0)
        => Choose(levels, heightMetres, ScreenSampleMetres(distanceMetres, fovDegrees, pictureHeightPixels), current);

    /// <summary>The error under which a level may be taken up, in pixels or texels.</summary>
    public const float CoarsenPixels = 1.0f;

    /// <summary>The error over which a level is given up, a fifth more than the way in, so the switch has a dead band.</summary>
    public const float RefinePixels = 1.2f;
}
