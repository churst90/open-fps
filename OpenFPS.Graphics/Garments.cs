using System.IO.Compression;
using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// The fitted garments of stage 7, step 3, step 6: a long coat, a skirt and a hood from MakeHuman's CC0 packs, baked
/// by tools/people/bake.py as Garments.bin.br. Each vertex keeps MakeHuman's .mhclo binding to three base vertices
/// (with the three per-axis scale references and offset), its own UVs come from the item's .obj, and a quarter-triangle
/// LOD 1 mesh is baked beside it. The binding reaches helper-tights and helper-skirt vertices for the skirt, which the
/// body bake keeps for that purpose.
/// </summary>
public static class Garments
{
    public enum Kind : byte { Coat = 1, Skirt = 2, Hood = 3 }

    /// <summary>A baked garment: its rest mesh, binding, UVs, delete_verts and reduced mesh.</summary>
    public sealed class Garment
    {
        public required Kind Kind { get; init; }
        public required string Name { get; init; }
        public required Vector3[] Vertices { get; init; }
        public required Vector2[] Uvs { get; init; }
        public required int[] Triangles { get; init; }
        public required int[] UvTriangles { get; init; }
        public required float UvMetres { get; init; }
        public required int[] DeleteBody { get; init; }
        public required int[] Bound { get; init; }
        public required float[] Weights { get; init; }
        public required Vector3[] Offsets { get; init; }
        public required int[] ScaleA { get; init; }
        public required int[] ScaleB { get; init; }
        public required float[] ScaleRef { get; init; }
        public required int[] Lod1Triangles { get; init; }
        public required int[] Lod1UvTriangles { get; init; }
        public int TriangleCount => Triangles.Length / 3;
        public int Lod1TriangleCount => Lod1Triangles.Length / 3;

        private Lazy<(int[] Indices, float[] Weights)>? _skin;

        public Human.Surface Surface => Kind == Kind.Skirt ? Human.Surface.Bottoms : Human.Surface.Top;

        private Lazy<(int[] Body, float[] Weight)[]>? _grip;

        // The garment's rest vertices live on the author default body (the young caucasian body the items were exported
        // on); sparse smooth weights over its surface anchors move the authored cloth with the body's shape and stance.
        // The .mhclo extrapolation multiplies target differences by up to 17 and tore the robe into folds elsewhere.
        private (int[] Body, float[] Weight)[] Grip => (_grip ??= new Lazy<(int[] Body, float[] Weight)[]>(() =>
        {
            var bf = Field(Kind);
            var grip = new (int[], float[])[Vertices.Length];
            for (int v = 0; v < Vertices.Length; v++)
            {
                Vector3 x = Vertices[v];
                float d0 = float.MaxValue;
                for (int a = 0; a < bf.Anchors.Length; a++)
                {
                    float d = Vector3.Distance(x, bf.APos[a]);
                    if (d < d0) d0 = d;
                }
                float sigma = 0.025f + 0.10f * d0;
                float cut = 2.2f * sigma;
                var ids = new List<int>();
                var ws = new List<float>();
                float total = 0f;
                for (int a = 0; a < bf.Anchors.Length; a++)
                {
                    float delta = Vector3.Distance(x, bf.APos[a]) - d0;
                    if (delta > cut) continue;
                    float w = MathF.Exp(-0.5f * delta * delta / (sigma * sigma));
                    if (w < 1e-4f) continue;
                    ids.Add(bf.Anchors[a]); ws.Add(w); total += w;
                }
                var ia = ids.ToArray();
                var wa = ws.ToArray();
                for (int k = 0; k < wa.Length; k++) wa[k] /= total;
                grip[v] = (ia, wa);
            }
            return grip;
        }, LazyThreadSafetyMode.ExecutionAndPublication)).Value;

        private readonly record struct Seat(int A, int B, int C, float U, float V, float W, float Clear, float Dist);
        private Lazy<Seat[]>? _seats;

        // Each rest vertex's nearest point on the author body triangle under it, with the point's barycentric weights
        // and authored clearance: near-fit cloth follows that triangle's own displacement to the target body, while far
        // cloth follows the smoother anchor field. On the author body both displacements are zero and the fit is exact.
        private Seat[] Seats => (_seats ??= new Lazy<Seat[]>(() =>
        {
            var bf = Field(Kind);
            var seats = new Seat[Vertices.Length];
            for (int v = 0; v < Vertices.Length; v++)
            {
                Vector3 x = Vertices[v];
                float d0 = float.MaxValue;
                for (int a = 0; a < bf.Anchors.Length; a++) d0 = MathF.Min(d0, Vector3.Distance(x, bf.APos[a]));
                var (ta, tb, tc, u, w1, w2, q, n) = bf.Closest(x, d0 + 0.10f);
                seats[v] = new Seat(ta, tb, tc, u, w1, w2, Vector3.Dot(x - q, n), Vector3.Distance(x, q));
            }
            return seats;
        }, LazyThreadSafetyMode.ExecutionAndPublication)).Value;

        /// <summary>The garment's vertices in the body's own fitted, stood position, metres: the authored rest cloth moved
        /// by the smooth displacement of the body surface under it, then, on a body unlike the author's, kept at least
        /// the clearance cap outside the target body triangle nearest each near-body vertex. The coat also widens a
        /// little (2 percent at LOD 0, 17 percent at the quarter mesh) so reduced triangles and walking keep the body
        /// under it, without the .mhclo extrapolation's amplification or folds.</summary>
        public Vector3[] Fit(Vector3[] basePositions) => Fit(basePositions, 0.0072f, false);

        /// <summary>The fitted vertices for a LOD: the quarter mesh keeps the clearance cap and is widened 17 percent
        /// about the body's vertical axis, and the coat is widened 2 percent at LOD 0, so coarse triangles and the
        /// body's own movement do not open the cloth over the skin.</summary>
        public Vector3[] Fit(Vector3[] basePositions, int lod) => Fit(basePositions, 0.0072f, lod != 0);

        private Vector3[] Fit(Vector3[] basePositions, float clearanceCap, bool coarse)
        {
            var bf = Field(Kind);
            var grip = Grip;
            var seats = Seats;
            var moved = new Vector3[bf.A.Length];
            bool changed = false;
            foreach (int v in Human.Data.Value.Drawn)
            {
                moved[v] = basePositions[v] - bf.A[v];
                if (moved[v].LengthSquared() > 1e-10f) changed = true;
            }
            var fitted = new Vector3[Vertices.Length];
            for (int vi = 0; vi < fitted.Length; vi++)
            {
                var (ids, ws) = grip[vi];
                Vector3 d = default;
                for (int g = 0; g < ids.Length; g++) d += moved[ids[g]] * ws[g];
                fitted[vi] = Vertices[vi] + d;
            }
            if (!changed) return fitted;
            const float Cell = 0.05f;
            int nt = bf.Tri.Length / 3;
            var grid = new Dictionary<(int, int, int), List<int>>();
            for (int t = 0; t < nt; t++)
            {
                Vector3 cen = (basePositions[bf.Tri[t * 3]] + basePositions[bf.Tri[t * 3 + 1]] + basePositions[bf.Tri[t * 3 + 2]]) / 3f;
                var key = ((int)MathF.Floor(cen.X / Cell), (int)MathF.Floor(cen.Y / Cell), (int)MathF.Floor(cen.Z / Cell));
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                list.Add(t);
            }
            for (int vi = 0; vi < fitted.Length; vi++)
            {
                if (seats[vi].Dist > 0.15f) continue;
                Vector3 p = fitted[vi];
                int cx = (int)MathF.Floor(p.X / Cell), cy = (int)MathF.Floor(p.Y / Cell), cz = (int)MathF.Floor(p.Z / Cell);
                float best = float.MaxValue;
                Vector3 bestQ = p, bestN = default;
                const int Rad = 2;
                for (int dx = -Rad; dx <= Rad; dx++)
                for (int dy = -Rad; dy <= Rad; dy++)
                for (int dz = -Rad; dz <= Rad; dz++)
                {
                    if (!grid.TryGetValue((cx + dx, cy + dy, cz + dz), out var list)) continue;
                    foreach (int t in list)
                    {
                        int a = bf.Tri[t * 3], b = bf.Tri[t * 3 + 1], c = bf.Tri[t * 3 + 2];
                        Vector3 pa = basePositions[a], pb = basePositions[b], pc = basePositions[c];
                        var (q, _, _, _) = ClosestBary(p, pa, pb, pc);
                        float dist = Vector3.DistanceSquared(p, q);
                        if (dist >= best) continue;
                        Vector3 n = Vector3.Cross(pb - pa, pc - pa);
                        if (n.LengthSquared() < 1e-18f) continue;
                        best = dist; bestQ = q; bestN = Vector3.Normalize(n) * bf.Outward;
                    }
                }
                if (best == float.MaxValue) continue;
                float signed = Vector3.Dot(p - bestQ, bestN);
                float push = MathF.Min(clearanceCap - signed, clearanceCap);
                if (push > 0f) p += bestN * push;
                if (coarse) { p.X *= 1.17f; p.Z *= 1.17f; }
                else if (Kind == Kind.Coat) { p.X *= 1.02f; p.Z *= 1.02f; }
                fitted[vi] = p;
            }
            return fitted;
        }

        private static (Vector3 Q, float U, float V, float W) ClosestBary(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return (a, 1f, 0f, 0f);
            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return (b, 0f, 1f, 0f);
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f)
            {
                float t = d1 / (d1 - d3);
                return (a + ab * t, 1f - t, t, 0f);
            }
            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return (c, 0f, 0f, 1f);
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f)
            {
                float t = d2 / (d2 - d6);
                return (a + ac * t, 1f - t, 0f, t);
            }
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
            {
                float t = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                return (b + (c - b) * t, 0f, 1f - t, t);
            }
            float denom = 1f / (va + vb + vc);
            float v = vb * denom, w = vc * denom;
            return (a + ab * v + ac * w, 1f - v - w, v, w);
        }

        /// <summary>The garment's own four bones and weights at each vertex: the body weights under the fitted surface,
        /// blended over the same nearby anchors, so cloth and body bend together in every pose. Nonnegative, sum one,
        /// four heaviest kept as Filament expects.</summary>
        public (int[] BoneIndices, float[] BoneWeights) SkinWeights
        {
            get
            {
                _skin ??= new(() =>
                {
                    var d = Human.Data.Value;
                    var seats = Seats;
                    var bones = new int[Vertices.Length * 4];
                    var weights = new float[Vertices.Length * 4];
                    var sum = new Dictionary<int, float>();
                    for (int v = 0; v < Vertices.Length; v++)
                    {
                        sum.Clear();
                        var s = seats[v];
                        foreach (var (ids, share) in new[] { (s.A, s.U), (s.B, s.V), (s.C, s.W) })
                            foreach (var (bone, weight) in d.VertexWeights[ids])
                                sum[bone] = sum.GetValueOrDefault(bone) + weight * share;
                        var top = sum.Where(x => x.Value > 0f).OrderByDescending(x => x.Value).ThenBy(x => x.Key).Take(4).ToArray();
                        float total = top.Sum(x => x.Value);
                        for (int k = 0; k < 4; k++)
                        {
                            bones[v * 4 + k] = k < top.Length ? top[k].Key : 0;
                            weights[v * 4 + k] = k < top.Length && total > 0f ? top[k].Value / total : 0f;
                        }
                    }
                    return (bones, weights);
                }, LazyThreadSafetyMode.ExecutionAndPublication);
                return _skin.Value;
            }
        }

        private sealed class BodyField
        {
            public required Vector3[] A;
            public required int[] Anchors;
            public required Vector3[] APos;
            public required int[] Tri;
            public required Dictionary<(int, int, int), List<int>> TriGrid;
            public required float Outward;
            public const float Cell = 0.06f;

            public float Nearest(Vector3 x)
            {
                float best = float.MaxValue;
                for (int a = 0; a < Anchors.Length; a++) best = MathF.Min(best, Vector3.Distance(x, APos[a]));
                return best;
            }

            public (int A, int B, int C, float U, float V, float W, Vector3 Q, Vector3 N) Closest(Vector3 x, float reach)
            {
                int cx = (int)MathF.Floor(x.X / Cell), cy = (int)MathF.Floor(x.Y / Cell), cz = (int)MathF.Floor(x.Z / Cell);
                int rad = (int)MathF.Ceiling(reach / Cell) + 1;
                int ba = 0, bb = 0, bc = 0; float bu = 0f, bv = 0f, bw = 0f; Vector3 bq = x, bn = Vector3.UnitY;
                float best = float.MaxValue;
                for (int dx = -rad; dx <= rad; dx++)
                for (int dy = -rad; dy <= rad; dy++)
                for (int dz = -rad; dz <= rad; dz++)
                {
                    if (!TriGrid.TryGetValue((cx + dx, cy + dy, cz + dz), out var list)) continue;
                    foreach (int t in list)
                    {
                        int a = Tri[t * 3], b = Tri[t * 3 + 1], c = Tri[t * 3 + 2];
                        Vector3 pa = A[a], pb = A[b], pc = A[c];
                        var (q, u, v, w) = ClosestBary(x, pa, pb, pc);
                        float d = Vector3.DistanceSquared(x, q);
                        if (d >= best) continue;
                        Vector3 n = Vector3.Cross(pb - pa, pc - pa);
                        if (n.LengthSquared() < 1e-18f) continue;
                        best = d; ba = a; bb = b; bc = c; bu = u; bv = v; bw = w; bq = q; bn = Vector3.Normalize(n) * Outward;
                    }
                }
                return (ba, bb, bc, bu, bv, bw, bq, bn);
            }
        }

        private static readonly Lazy<BodyField> MaleField = new(() => MakeField(Garments.Kind.Coat), LazyThreadSafetyMode.ExecutionAndPublication);
        private static readonly Lazy<BodyField> FemaleField = new(() => MakeField(Garments.Kind.Skirt), LazyThreadSafetyMode.ExecutionAndPublication);
        private static BodyField Field(Kind kind)
            => (kind == Kind.Skirt ? FemaleField : MaleField).Value;

        private static BodyField MakeField(Kind kind)
        {
            var d = Human.Data.Value;
            var A = (Vector3[])d.Base.Clone();
            string targetName = kind == Kind.Skirt ? "caucasian-female-young" : "caucasian-male-young";
            if (d.Targets.TryGetValue(targetName, out var target))
                for (int i = 0; i < target.Vertices.Length; i++) A[target.Vertices[i]] += target.Offsets[i];
            var cells = new Dictionary<(int, int, int), int>();
            var anchors = new List<int>();
            const float Cell = 0.04f;
            foreach (int v in d.Drawn)
            {
                var p = A[v];
                var key = ((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell), (int)MathF.Floor(p.Z / Cell));
                if (cells.TryAdd(key, anchors.Count)) anchors.Add(v);
            }
            Vector3 centre = default;
            foreach (int v in d.Drawn) centre += A[v];
            centre /= d.Drawn.Length;
            float outSign = 0f;
            var tri = new List<int>(d.Quads.Length * 6);
            foreach (var q in d.Quads)
            {
                int[] c = { q.A, q.B, q.C, q.D };
                Vector3 p0 = A[c[0]], p1 = A[c[1]], p2 = A[c[2]], p3 = A[c[3]];
                Vector3 n = Vector3.Cross(p1 - p0, p2 - p0) + Vector3.Cross(p2 - p0, p3 - p0);
                outSign += Vector3.Dot(n, (p0 + p1 + p2 + p3) * 0.25f - centre);
                tri.Add(c[0]); tri.Add(c[1]); tri.Add(c[2]);
                tri.Add(c[0]); tri.Add(c[2]); tri.Add(c[3]);
            }
            float outward = outSign < 0f ? -1f : 1f;
            var triArr = tri.ToArray();
            var grid = new Dictionary<(int, int, int), List<int>>();
            for (int t = 0; t < triArr.Length / 3; t++)
            {
                Vector3 cen = (A[triArr[t * 3]] + A[triArr[t * 3 + 1]] + A[triArr[t * 3 + 2]]) / 3f;
                var key = ((int)MathF.Floor(cen.X / BodyField.Cell), (int)MathF.Floor(cen.Y / BodyField.Cell), (int)MathF.Floor(cen.Z / BodyField.Cell));
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new();
                list.Add(t);
            }
            return new BodyField
            {
                A = A,
                Anchors = anchors.ToArray(),
                APos = anchors.Select(v => A[v]).ToArray(),
                Tri = triArr,
                TriGrid = grid,
                Outward = outward,
            };
        }
        /// <summary>
        /// The fitted vertices' normals, from the given triangles, smooth over the whole garment. A fitted triangle's
        /// geometric normal follows the source triangle's side, so a fold in the fitted cloth cannot turn a closed
        /// source surface into a back face the picture culls (robe front, round 3). </summary>
        public static Vector3[] Normals(Vector3[] fitted, Vector3[] rest, int[] triangles)
        {
            var normals = new Vector3[fitted.Length];
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                var n = Vector3.Cross(fitted[b] - fitted[a], fitted[c] - fitted[a]);
                var source = Vector3.Cross(rest[b] - rest[a], rest[c] - rest[a]);
                if (Vector3.Dot(n, source) < 0f) n = -n;
                normals[a] += n; normals[b] += n; normals[c] += n;
            }
            for (int i = 0; i < normals.Length; i++)
                normals[i] = normals[i].LengthSquared() > 0f ? Vector3.Normalize(normals[i]) : Vector3.UnitY;
            return normals;
        }

        /// <summary>
        /// The garment at <paramref name="lod"/> (0 full, 1 the quarter mesh) fitted to the body, as a skinned mesh
        /// whose corners carry the item's UVs, so a UV seam can hold two UVs on one position. Returns its shape,
        /// normals and four-bone data, in per-corner vertices; the shape's single surface is the garment's slot.
        /// </summary>
        public (MeshAsset Shape, Vector3[] Normals, int[] BoneIndices, float[] BoneWeights, Vector2[] Uvs) Mesh(
            Vector3[] basePositions, int lod)
        {
            var fitted = Fit(basePositions, lod);
            int[] tris = lod == 0 ? Triangles : Lod1Triangles;
            int[] uvTris = lod == 0 ? UvTriangles : Lod1UvTriangles;
            var normals = Normals(fitted, Vertices, tris);
            var (bones, weights) = SkinWeights;
            int corners = tris.Length;
            var positions = new Vector3[corners];
            var cornerNormals = new Vector3[corners];
            var cornerUvs = new Vector2[corners];
            var indices = new int[corners];
            var cornerBones = new int[corners * 4];
            var cornerWeights = new float[corners * 4];
            var surfaces = new byte[corners / 3];
            byte slot = (byte)Surface;
            for (int i = 0; i < corners; i++)
            {
                int v = tris[i];
                positions[i] = fitted[v];
                cornerNormals[i] = normals[v];
                cornerUvs[i] = Uvs[uvTris[i]];
                indices[i] = i;
                for (int k = 0; k < 4; k++)
                {
                    cornerBones[i * 4 + k] = bones[v * 4 + k];
                    cornerWeights[i * 4 + k] = weights[v * 4 + k];
                }
            }
            // A triangle whose smooth normals sum past its source side would be wound back by the renderer and culled
            // from outside. Bias its three corner normals by the smallest common amount along the source side, so it
            // keeps its smooth cloth shading instead of being flattened to a dark facet.
            for (int t = 0; t < corners; t += 3)
            {
                Vector3 raw = Vector3.Cross(positions[t + 1] - positions[t], positions[t + 2] - positions[t]);
                if (raw.LengthSquared() < 1e-18f) continue;
                Vector3 source = Vector3.Cross(Vertices[tris[t + 1]] - Vertices[tris[t]], Vertices[tris[t + 2]] - Vertices[tris[t]]);
                float want = Vector3.Dot(raw, source);
                Vector3 side = Vector3.Normalize(raw) * (want >= 0f ? 1f : -1f);
                Vector3 bias = side * 0.001f;
                for (int pass = 0; pass < 24; pass++)
                {
                    Vector3 sum = cornerNormals[t] + cornerNormals[t + 1] + cornerNormals[t + 2];
                    float s = Vector3.Dot(sum, side);
                    if (s > 1e-3f) break;
                    bias *= 2f;
                    cornerNormals[t] = Vector3.Normalize(cornerNormals[t] + bias);
                    cornerNormals[t + 1] = Vector3.Normalize(cornerNormals[t + 1] + bias);
                    cornerNormals[t + 2] = Vector3.Normalize(cornerNormals[t + 2] + bias);
                }
            }
            Array.Fill(surfaces, slot);
            var shape = new MeshAsset(positions, indices, surfaces, closed: false, convex: false);
            return (shape, cornerNormals, cornerBones, cornerWeights, cornerUvs);
        }
    }

    /// <summary>All baked garments, read once.</summary>
    public static readonly Lazy<IReadOnlyList<Garment>> All = new(Read, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The garments the outfit asks for: a coat for a coat top, a skirt for a skirt, a hood for the rain layer.</summary>
    public static Garment[] For(Wardrobe.Outfit outfit)
    {
        var wanted = new List<Garment>(2);
        foreach (var g in All.Value)
            if (g.Kind == Kind.Coat && outfit.Top == Wardrobe.TopKind.Coat
                || g.Kind == Kind.Skirt && outfit.Bottoms == Wardrobe.BottomKind.Skirt
                || g.Kind == Kind.Hood && outfit.RainLayer)
                wanted.Add(g);
        return wanted.ToArray();
    }

    private static IReadOnlyList<Garment> Read()
    {
        using var packed = typeof(Garments).Assembly.GetManifestResourceStream("Garments.bin.br")
            ?? throw new InvalidOperationException("Garments.bin.br is not in the assembly");
        using var stream = new BrotliStream(packed, CompressionMode.Decompress);
        using var r = new BinaryReader(stream);
        if (new string(r.ReadChars(4)) != "OFGP") throw new InvalidDataException("Garments.bin.br is not garment data");
        if (r.ReadUInt32() != 1) throw new InvalidDataException("Garments.bin.br is of another version");
        int count = (int)r.ReadUInt32();
        var list = new List<Garment>(count);
        for (int g = 0; g < count; g++)
        {
            var kind = (Kind)r.ReadByte();
            string name = new(r.ReadChars(r.ReadByte()));
            int nv = (int)r.ReadUInt32();
            var vertices = new Vector3[nv];
            for (int i = 0; i < nv; i++) vertices[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            int nu = (int)r.ReadUInt32();
            var uvs = new Vector2[nu];
            for (int i = 0; i < nu; i++) uvs[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
            int nt = (int)r.ReadUInt32();
            var tris = new int[nt * 3];
            var uvTris = new int[nt * 3];
            for (int t = 0; t < nt; t++)
            {
                for (int k = 0; k < 3; k++) tris[t * 3 + k] = (int)r.ReadUInt32();
                for (int k = 0; k < 3; k++) uvTris[t * 3 + k] = (int)r.ReadUInt32();
            }
            float uvMetres = r.ReadSingle();
            var scaleA = new int[3];
            var scaleB = new int[3];
            var scaleRef = new float[3];
            for (int a = 0; a < 3; a++)
            {
                scaleA[a] = r.ReadUInt16();
                scaleB[a] = r.ReadUInt16();
                scaleRef[a] = r.ReadSingle();
            }
            var bound = new int[nv * 3];
            var weights = new float[nv * 3];
            var offsets = new Vector3[nv];
            for (int v = 0; v < nv; v++)
            {
                for (int k = 0; k < 3; k++) bound[v * 3 + k] = r.ReadUInt16();
                for (int k = 0; k < 3; k++) weights[v * 3 + k] = r.ReadSingle();
                offsets[v] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            }
            int nd = (int)r.ReadUInt32();
            var deletes = new int[nd];
            for (int i = 0; i < nd; i++) deletes[i] = r.ReadUInt16();
            int nt1 = (int)r.ReadUInt32();
            var lod1 = new int[nt1 * 3];
            var lod1uv = new int[nt1 * 3];
            for (int t = 0; t < nt1; t++)
            {
                for (int k = 0; k < 3; k++) lod1[t * 3 + k] = (int)r.ReadUInt32();
                for (int k = 0; k < 3; k++) lod1uv[t * 3 + k] = (int)r.ReadUInt32();
            }
            list.Add(new Garment
            {
                Kind = kind,
                Name = name,
                Vertices = vertices,
                Uvs = uvs,
                Triangles = tris,
                UvTriangles = uvTris,
                UvMetres = uvMetres,
                DeleteBody = deletes,
                Bound = bound,
                Weights = weights,
                Offsets = offsets,
                ScaleA = scaleA,
                ScaleB = scaleB,
                ScaleRef = scaleRef,
                Lod1Triangles = lod1,
                Lod1UvTriangles = lod1uv,
            });
        }
        return list;
    }
}
