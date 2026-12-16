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

        /// <summary>The garment's vertices in the body's own fitted, stood position, metres.</summary>
        public Vector3[] Fit(Vector3[] basePositions)
        {
            var scale = new Vector3(
                ScaleRef[0] > 0f ? MathF.Abs(basePositions[ScaleA[0]].X - basePositions[ScaleB[0]].X) / ScaleRef[0] : 1f,
                ScaleRef[1] > 0f ? MathF.Abs(basePositions[ScaleA[1]].Y - basePositions[ScaleB[1]].Y) / ScaleRef[1] : 1f,
                ScaleRef[2] > 0f ? MathF.Abs(basePositions[ScaleA[2]].Z - basePositions[ScaleB[2]].Z) / ScaleRef[2] : 1f);
            var fitted = new Vector3[Vertices.Length];
            for (int v = 0; v < fitted.Length; v++)
            {
                int b = v * 3;
                Vector3 p = basePositions[Bound[b]] * Weights[b]
                          + basePositions[Bound[b + 1]] * Weights[b + 1]
                          + basePositions[Bound[b + 2]] * Weights[b + 2];
                fitted[v] = p + Offsets[v] * scale;
            }
            return fitted;
        }

        /// <summary>The garment's own four bones and weights at each vertex: the mhclo barycentric weights over its three
        /// bound body vertices' own skinning, kept to the four heaviest positive shares and renormalised like the body's.
        /// Negative binding weights extrapolate the item past the base triangles; a negative skin weight would make the
        /// fourth weight negative, which Filament reads as more than four bones.</summary>
        public (int[] BoneIndices, float[] BoneWeights) SkinWeights
        {
            get
            {
                _skin ??= new(() =>
                {
                    var baseWeights = Human.Data.Value.VertexWeights;
                    var bones = new int[Vertices.Length * 4];
                    var weights = new float[Vertices.Length * 4];
                    var sum = new Dictionary<int, float>();
                    for (int v = 0; v < Vertices.Length; v++)
                    {
                        sum.Clear();
                        int b = v * 3;
                        for (int k = 0; k < 3; k++)
                        {
                            float w = Weights[b + k];
                            if (w == 0f) continue;
                            var bw = baseWeights[Bound[b + k]];
                            for (int j = 0; j < bw.Length; j++)
                            {
                                int bone = bw[j].Bone;
                                sum[bone] = sum.GetValueOrDefault(bone) + bw[j].Weight * w;
                            }
                        }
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
            var fitted = Fit(basePositions);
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
            // Folded fitted triangles can have smooth normals past the source side, so single-sided rendering culls
            // them (the robe's front crease); give those the flat normal on the source side.
            for (int t = 0; t < corners; t += 3)
            {
                Vector3 raw = Vector3.Cross(positions[t + 1] - positions[t], positions[t + 2] - positions[t]);
                if (raw.LengthSquared() < 1e-18f) continue;
                Vector3 source = Vector3.Cross(Vertices[tris[t + 1]] - Vertices[tris[t]], Vertices[tris[t + 2]] - Vertices[tris[t]]);
                float want = Vector3.Dot(raw, source);
                float got = Vector3.Dot(raw, cornerNormals[t] + cornerNormals[t + 1] + cornerNormals[t + 2]);
                if ((want >= 0f) == (got >= 0f)) continue;
                Vector3 flat = Vector3.Normalize(raw) * (want >= 0f ? 1f : -1f);
                cornerNormals[t] = flat; cornerNormals[t + 1] = flat; cornerNormals[t + 2] = flat;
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
