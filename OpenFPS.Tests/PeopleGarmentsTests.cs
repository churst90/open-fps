using System.Numerics;
using System.Text;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Fitted MakeHuman garments (docs/GRAPHICS.md, stage 7, step 3, step 6): the baked CC0 items, their .mhclo binding on
/// the base and default bodies, the extreme-body clearance, the skin delete_verts hides, the quarter LOD 1 mesh,
/// shadows, weather remakes, and the cost and shares of the wardrobe rule.
/// </summary>
public class PeopleGarmentsTests(ITestOutputHelper output)
{
    private static readonly Wardrobe.Weather Winter = new(3f, 0f);
    private static readonly Wardrobe.Weather Rain = new(14f, 3f);
    private static readonly Wardrobe.Weather Summer = new(29f, 0f);

    private static Population.Person Extreme(Func<Population.Person, float> key, bool most)
    {
        Population.Person? best = null;
        float at = 0f;
        for (int id = 0; id < 20000; id++)
        {
            var p = Population.Of(id);
            float k = key(p);
            if (best is null || (most ? k > at : k < at)) { best = p; at = k; }
        }
        return best!.Value;
    }

    private static (int Id, Wardrobe.Outfit Outfit) Find(Func<Wardrobe.Outfit, bool> want, Wardrobe.Weather weather)
    {
        for (int id = 0; id < 20000; id++)
        {
            var o = Wardrobe.Of(id, weather);
            if (want(o)) return (id, o);
        }
        throw new InvalidOperationException("no id matches the outfit rule");
    }

    private static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f) return a;
        Vector3 bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) return b;
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
        Vector3 cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) return c;
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
        float denom = 1f / (va + vb + vc);
        return a + ab * (vb * denom) + ac * (vc * denom);
    }

    private static readonly (int, int, int)[] Neighbours = BuildNeighbours();
    private static (int, int, int)[] BuildNeighbours()
    {
        var l = new List<(int, int, int)>();
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++) l.Add((x, y, z));
        return l.ToArray();
    }

    private static int[] RawToShape()
    {
        var d = Human.Data.Value;
        var at = new int[d.Base.Length];
        Array.Fill(at, -1);
        for (int i = 0; i < d.Drawn.Length; i++) at[d.Drawn[i]] = i;
        return at;
    }

    // A body vertex is hidden if delete_verts lists it; a cut point is hidden if either end is. A triangle is not drawn
    // when any of its corners is hidden, as Crowd.HideTouched does.
    private static bool[] HiddenShape(MeshAsset shape, IReadOnlyCollection<int> hidden)
    {
        var d = Human.Data.Value;
        var mask = new bool[shape.Vertices.Length];
        for (int i = 0; i < d.Drawn.Length; i++) mask[i] = hidden.Contains(d.Drawn[i]);
        for (int c = 0; c < d.Cuts.Length; c++)
            mask[d.Drawn.Length + c] = hidden.Contains(d.Cuts[c].A) || hidden.Contains(d.Cuts[c].B);
        return mask;
    }

    private static int RemovedTriangles(MeshAsset shape, bool[] mask, byte hideA = 255, byte hideB = 255)
    {
        int removed = 0;
        var idx = shape.Indices;
        for (int t = 0; t < shape.TriangleCount; t++)
            if (mask[idx[t * 3]] || mask[idx[t * 3 + 1]] || mask[idx[t * 3 + 2]]
                || shape.TriangleSurface[t] == hideA || shape.TriangleSurface[t] == hideB) removed++;
        return removed;
    }

    private readonly record struct Clearance(float MinSigned, int OutsideAll, int OutsideDrawn, float MinDistance, float Median, int Covered, int DrawnCovered);

    private static Clearance Measure(Garments.Garment g, Vector3[] standing, bool[] drawn)
    {
        var fitted = g.Fit(standing);
        var tris = g.Triangles;
        int nt = tris.Length / 3;
        var grid = new Dictionary<(int, int, int), List<int>>();
        const float Cell = 0.08f;
        (int, int, int) Key(Vector3 v) => ((int)MathF.Floor(v.X / Cell), (int)MathF.Floor(v.Y / Cell), (int)MathF.Floor(v.Z / Cell));
        for (int t = 0; t < nt; t++)
        {
            Vector3 a = fitted[tris[t * 3]], b = fitted[tris[t * 3 + 1]], c = fitted[tris[t * 3 + 2]];
            Vector3 lo = Vector3.Min(a, Vector3.Min(b, c)), hi = Vector3.Max(a, Vector3.Max(b, c));
            var k0 = Key(lo); var k1 = Key(hi);
            for (int x = k0.Item1; x <= k1.Item1; x++)
                for (int y = k0.Item2; y <= k1.Item2; y++)
                    for (int z = k0.Item3; z <= k1.Item3; z++)
                    {
                        var key = (x, y, z);
                        if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                        list.Add(t);
                    }
        }
        var hidden = new HashSet<int>(g.DeleteBody);
        var shape = Human.DrawnSkinned(standing).Shape;
        var mask = HiddenShape(shape, hidden);
        var visible = new bool[standing.Length];
        var idx = shape.Indices;
        for (int t = 0; t < shape.TriangleCount; t++)
        {
            int a = idx[t * 3], b = idx[t * 3 + 1], c = idx[t * 3 + 2];
            if (mask[a] || mask[b] || mask[c]) continue;
            var d = Human.Data.Value;
            if (a < d.Drawn.Length) visible[d.Drawn[a]] = true;
            if (b < d.Drawn.Length) visible[d.Drawn[b]] = true;
            if (c < d.Drawn.Length) visible[d.Drawn[c]] = true;
        }
        var covered = new List<int>();
        foreach (int v in g.DeleteBody)
            if (v >= 0 && v < drawn.Length && drawn[v]) covered.Add(v);
        float minSigned = float.MaxValue, minDist = float.MaxValue;
        var clearances = new List<float>(covered.Count);
        int outsideAll = 0, outsideDrawn = 0, drawnCovered = 0;
        foreach (int raw in covered)
        {
            Vector3 p = standing[raw];
            float best = float.MaxValue;
            int bestTri = -1;
            Vector3 bestPt = default;
            var k = Key(p);
            bool found = false;
            foreach (var (dx, dy, dz) in Neighbours)
            {
                if (!grid.TryGetValue((k.Item1 + dx, k.Item2 + dy, k.Item3 + dz), out var list)) continue;
                foreach (int t in list)
                {
                    Vector3 a = fitted[tris[t * 3]], b = fitted[tris[t * 3 + 1]], c = fitted[tris[t * 3 + 2]];
                    var q = ClosestOnTriangle(p, a, b, c);
                    float d = Vector3.Distance(p, q);
                    if (d < best) { best = d; bestTri = t; bestPt = q; found = true; }
                }
            }
            if (!found)
            {
                for (int t = 0; t < nt; t++)
                {
                    Vector3 a = fitted[tris[t * 3]], b = fitted[tris[t * 3 + 1]], c = fitted[tris[t * 3 + 2]];
                    var q = ClosestOnTriangle(p, a, b, c);
                    float d = Vector3.Distance(p, q);
                    if (d < best) { best = d; bestTri = t; bestPt = q; }
                }
            }
            Vector3 n = Vector3.Cross(fitted[tris[bestTri * 3 + 1]] - fitted[tris[bestTri * 3]],
                                      fitted[tris[bestTri * 3 + 2]] - fitted[tris[bestTri * 3]]);
            if (n.LengthSquared() > 0f) n = Vector3.Normalize(n);
            float signed = Vector3.Dot(bestPt - p, n);
            clearances.Add(signed);
            minSigned = MathF.Min(minSigned, signed);
            minDist = MathF.Min(minDist, best);
            if (signed < -0.0005f) outsideAll++;
            if (visible[raw])
            {
                drawnCovered++;
                if (signed < -0.0005f) outsideDrawn++;
            }
        }
        clearances.Sort();
        float median = clearances.Count > 0 ? clearances[clearances.Count / 2] : 0f;
        return new Clearance(minSigned, outsideAll, outsideDrawn, minDist, median, covered.Count, drawnCovered);
    }

    private static bool HasGarment(WorldPicture.Ready ready) => ready.Parts.Any(p => p.HasUv);

    private static string Snapshot(WorldPicture.Ready ready)
    {
        var sb = new StringBuilder();
        foreach (var p in ready.Parts)
        {
            sb.Append(p.Triangles).Append('|');
            foreach (var v in p.Positions) sb.Append(v.X.ToString("R")).Append(',').Append(v.Y.ToString("R")).Append(',').Append(v.Z.ToString("R")).Append(';');
            foreach (var v in p.Normals) sb.Append(v.X.ToString("R")).Append(',').Append(v.Y.ToString("R")).Append(',').Append(v.Z.ToString("R")).Append(';');
            if (p.Uvs is { } uvs) foreach (var v in uvs) sb.Append(v.X.ToString("R")).Append(',').Append(v.Y.ToString("R")).Append(';');
        }
        return sb.ToString();
    }

    private static (string Name, Vector3[] Standing)[] GarmentTestBodies()
    {
        var people = new List<(string Name, Population.Person Person)>
        {
            ("thinnest", Extreme(p => p.BodyMassIndex, false)),
            ("heaviest", Extreme(p => p.BodyMassIndex, true)),
            ("tallest", Extreme(p => p.Metres, true)),
            ("shortest", Extreme(p => p.Metres, false)),
        };
        for (int id = 30; id < 40; id++) people.Add(($"row-{id}", Population.Of(id)));
        people.Add(("coat", Population.Of(Find(o => o.WantsCoat, Winter).Id)));
        people.Add(("skirt", Population.Of(Find(o => o.WantsSkirt && !o.RainLayer, Summer).Id)));
        people.Add(("hood", Population.Of(Find(o => o.WantsHood && !o.WantsSkirt, Rain).Id)));
        var seen = new HashSet<Population.Person>();
        var bodies = new List<(string Name, Vector3[] Standing)>();
        foreach (var (name, person) in people)
            if (seen.Add(person)) bodies.Add((name, Human.Fit(person).Item2.Standing()));
        return bodies.ToArray();
    }

    // One string per fault, empty when the drawn flat is whole: finite positions within 3 m of the body origin, unit
    // normals, in-range indices, finite UVs matching the vertices, and nonnegative weights summing to one.
    private static string Problems(WorldPicture.Flat p)
    {
        var pos = p.Positions; var nor = p.Normals; var idx = p.Indices;
        var bi = p.BoneIndices; var bw = p.BoneWeights; var uvs = p.Uvs;
        int n = pos.Length;
        if (n == 0) return "no vertices";
        if (nor.Length != n) return $"normals {nor.Length} vs {n}";
        if (p.Skinned && (bi.Length != n * 4 || bw.Length != n * 4)) return $"bones {bi.Length}/{bw.Length} vs {n}";
        if (!p.Skinned && (bi.Length != 0 || bw.Length != 0)) return "unskinned bones";
        if (uvs != null && uvs.Length != n) return $"uvs {uvs.Length} vs {n}";
        if (idx.Length % 3 != 0) return $"indices {idx.Length} not threes";
        for (int v = 0; v < n; v++)
        {
            var q = pos[v];
            if (!float.IsFinite(q.X) || !float.IsFinite(q.Y) || !float.IsFinite(q.Z)) return $"v{v} non-finite position";
            if (q.Length() > 3f) return $"v{v} position {q.Length():F3} m from the body origin";
            var nn = nor[v];
            if (!float.IsFinite(nn.X) || !float.IsFinite(nn.Y) || !float.IsFinite(nn.Z)) return $"v{v} non-finite normal";
            float nl = nn.Length();
            if (nl < 0.999f || nl > 1.001f) return $"v{v} normal length {nl}";
            if (uvs != null) { var uv = uvs[v]; if (!float.IsFinite(uv.X) || !float.IsFinite(uv.Y)) return $"v{v} non-finite UV"; }
            if (p.Skinned)
            {
                float sum = 0f;
                for (int k = 0; k < 4; k++)
                {
                    int b = bi[v * 4 + k];
                    float w = bw[v * 4 + k];
                    if (b < 0 || b >= p.BoneCount) return $"v{v} bone {b}";
                    if (!float.IsFinite(w) || w < 0f || w > 1f) return $"v{v} weight {k} is {w}";
                    sum += w;
                }
                if (sum < 0.999f || sum > 1.001f) return $"v{v} weights sum {sum}";
            }
        }
        foreach (int i in idx) if (i < 0 || i >= n) return $"index {i} vs {n}";
        return "";
    }

    private static string Problems(Garments.Garment g, string name, int lod, MeshAsset shape, Vector3[] normals,
                                   int[] bones, float[] weights, Vector2[] uvs)
    {
        int n = shape.Vertices.Length;
        string at = $"{g.Name} {name} lod{lod}";
        if (n == 0) return $"{at}: no vertices";
        if (normals.Length != n || uvs.Length != n || bones.Length != n * 4 || weights.Length != n * 4)
            return $"{at}: lengths pos {n} nor {normals.Length} uv {uvs.Length} bones {bones.Length} weights {weights.Length}";
        if (!(g.UvMetres > 0f)) return $"{at}: uvMetres {g.UvMetres}";
        for (int v = 0; v < n; v++)
        {
            var q = shape.Vertices[v];
            if (!float.IsFinite(q.X) || !float.IsFinite(q.Y) || !float.IsFinite(q.Z)) return $"{at}: v{v} non-finite position";
            if (q.Length() > 3f) return $"{at}: v{v} position {q.Length():F3} m from the body origin";
            var nn = normals[v];
            if (!float.IsFinite(nn.X) || !float.IsFinite(nn.Y) || !float.IsFinite(nn.Z)) return $"{at}: v{v} non-finite normal";
            float nl = nn.Length();
            if (nl < 0.999f || nl > 1.001f) return $"{at}: v{v} normal length {nl}";
            var uv = uvs[v];
            if (!float.IsFinite(uv.X) || !float.IsFinite(uv.Y)) return $"{at}: v{v} non-finite UV";
            float sum = 0f;
            for (int k = 0; k < 4; k++)
            {
                int b = bones[v * 4 + k];
                float w = weights[v * 4 + k];
                if (b < 0 || b >= Human.BoneCount) return $"{at}: v{v} bone {b}";
                if (!float.IsFinite(w) || w < 0f || w > 1f) return $"{at}: v{v} weight {k} is {w}";
                sum += w;
            }
            if (sum < 0.999f || sum > 1.001f) return $"{at}: v{v} weights sum {sum}";
        }
        foreach (int i in shape.Indices) if (i < 0 || i >= n) return $"{at}: index {i} vs {n}";
        return "";
    }

    [Fact]
    public void Every_fitted_garment_mesh_is_finite_and_complete_at_both_lods()
    {
        var bodies = GarmentTestBodies();
        foreach (var g in Garments.All.Value)
            foreach (var (name, standing) in bodies)
                for (int lod = 0; lod <= 1; lod++)
                {
                    var (shape, normals, bones, weights, uvs) = g.Mesh(standing, lod);
                    string bad = Problems(g, name, lod, shape, normals, bones, weights, uvs);
                    Assert.True(bad.Length == 0, bad);
                    var parts = WorldPicture.Flat.Indexed(shape, normals, Human.Materials, bones, weights, Human.BoneCount, uvs, g.UvMetres);
                    Assert.Single(parts);
                    var flat = parts[0];
                    Assert.True(flat.Skinned && flat.HasUv, $"{g.Name} {name} lod{lod}: no UV-skinned flat");
                    Assert.Equal(g.UvMetres, flat.UvMetres);
                    Assert.Equal(shape.Indices.Length, flat.Indices.Length);
                    bad = Problems(flat);
                    Assert.True(bad.Length == 0, $"{g.Name} {name} lod{lod}: {bad}");
                }
    }

    [Fact]
    public void Dressed_bodies_and_their_garments_are_finite_and_complete_at_lod_0_and_1()
    {
        foreach (var (id, weather) in new[]
        {
            (Find(o => o.WantsCoat, Winter).Id, Winter),
            (Find(o => o.WantsSkirt && !o.RainLayer, Summer).Id, Summer),
            (Find(o => o.WantsHood && !o.WantsSkirt, Rain).Id, Rain),
        })
        {
            var body = Crowd.Make(id, PeopleLevels.Levels, weather);
            foreach (var ready in new[] { body.Ready, body.Reduced![0] })
            {
                var covers = ready.Parts.Count(p => p.HasUv);
                Assert.Equal(1, covers);
                foreach (var p in ready.Parts)
                {
                    string bad = Problems(p);
                    Assert.True(bad.Length == 0, $"id {id}: part {p.Material}/{p.Surface}: {bad}");
                }
                Assert.NotNull(ready.ShadowParts);
                foreach (var p in ready.ShadowParts!)
                {
                    string bad = Problems(p);
                    Assert.True(bad.Length == 0, $"id {id}: shadow part {p.Material}/{p.Surface}: {bad}");
                }
            }
        }
    }

    [Fact]
    public void The_three_items_are_baked_with_their_counts_and_quarter_lods()
    {
        var all = Garments.All.Value;
        Assert.Equal(3, all.Count);
        var expected = new (Garments.Kind Kind, string Name, int Verts, int Tris, int Lod1, int Deletes, float UvMetres)[]
        {
            (Garments.Kind.Coat, "donitz_monk_robe", 10233, 19820, 4954, 2590, 2.366f),
            (Garments.Kind.Skirt, "toigo_skirt_with_lace_ruffle", 2856, 5576, 1394, 554, 0.831f),
            (Garments.Kind.Hood, "culturalibre_hero-heroine_hood_1", 1502, 3004, 750, 1195, 0.572f),
        };
        foreach (var e in expected)
        {
            var g = all.Single(x => x.Kind == e.Kind);
            Assert.Equal(e.Name, g.Name);
            Assert.Equal(e.Verts, g.Vertices.Length);
            Assert.Equal(e.Tris, g.TriangleCount);
            Assert.Equal(e.Lod1, g.Lod1TriangleCount);
            Assert.Equal(e.Deletes, g.DeleteBody.Length);
            Assert.InRange(g.UvMetres, e.UvMetres - 0.002f, e.UvMetres + 0.002f);
            Assert.InRange(g.Lod1TriangleCount, (int)(g.TriangleCount * 0.24f), (int)(g.TriangleCount * 0.26f));
            Assert.All(g.Vertices, v => Assert.True(float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z)));
            Assert.All(g.Uvs, v => Assert.True(float.IsFinite(v.X) && float.IsFinite(v.Y)));
            var (bones, weights) = g.SkinWeights;
            Assert.Equal(g.Vertices.Length * 4, bones.Length);
            Assert.Equal(g.Vertices.Length * 4, weights.Length);
            for (int v = 0; v < g.Vertices.Length; v++)
            {
                float sum = 0f;
                for (int k = 0; k < 4; k++) sum += weights[v * 4 + k];
                Assert.InRange(sum, 0.999f, 1.001f);
            }
            foreach (int v in g.DeleteBody) Assert.InRange(v, 0, Human.Data.Value.Base.Length - 1);
        }
    }

    [Fact]
    public void Garment_skin_weights_are_nonnegative_and_sum_to_one()
    {
        foreach (var g in Garments.All.Value)
        {
            var (bones, weights) = g.SkinWeights;
            int n = g.Vertices.Length;
            Assert.Equal(n * 4, bones.Length);
            Assert.Equal(n * 4, weights.Length);
            for (int v = 0; v < n; v++)
            {
                float sum = 0f;
                for (int k = 0; k < 4; k++)
                {
                    float w = weights[v * 4 + k];
                    Assert.True(float.IsFinite(w), $"{g.Name} v{v} weight {k} is not finite: {w}");
                    Assert.True(w >= 0f && w <= 1f, $"{g.Name} v{v} weight {k} is {w}, outside 0..1");
                    Assert.InRange(bones[v * 4 + k], 0, Human.BoneCount - 1);
                    sum += w;
                }
                Assert.InRange(sum, 0.999f, 1.001f);
                Assert.True(weights[v * 4 + 3] >= 0f, $"{g.Name} v{v} fourth weight is negative: {weights[v * 4 + 3]}");
            }
        }
    }

    private static (float Rms, float Max) Error(Garments.Garment g, Vector3[] positions)
    {
        var fit = g.Fit(positions);
        float sum = 0f, max = 0f;
        for (int i = 0; i < fit.Length; i++)
        {
            float e = Vector3.Distance(fit[i], g.Vertices[i]);
            sum += e * e;
            max = MathF.Max(max, e);
        }
        return (MathF.Sqrt(sum / fit.Length), max);
    }

    [Fact]
    public void The_bind_reproduces_the_items_on_the_base_and_the_author_default_bodies()
    {
        var data = Human.Data.Value;
        foreach (var g in Garments.All.Value)
        {
            var neutral = Error(g, data.Base);
            output.WriteLine($"{g.Name} neutral base: rms {neutral.Rms:F4} m, max {neutral.Max:F4} m");
            Assert.True(neutral.Max < 0.12f, $"{g.Name} on the neutral base: {neutral.Max:F4} m");

            // MakeHuman's default young caucasian target is the shape these items were put on: the face and body
            // targets are the same shape the asset author exported, so the bind reaches the item's own vertices there.
            string targetName = g.Kind == Garments.Kind.Skirt ? "caucasian-female-young" : "caucasian-male-young";
            var target = data.Targets[targetName];
            var body = (Vector3[])data.Base.Clone();
            for (int i = 0; i < target.Vertices.Length; i++) body[target.Vertices[i]] += target.Offsets[i];
            var (rms, max) = Error(g, body);
            output.WriteLine($"{g.Name} on {targetName}: rms {rms:F6} m, max {max:F6} m");
            float limit = g.Kind == Garments.Kind.Coat ? 0.03f : 0.0001f;
            Assert.True(max < limit, $"{g.Name} on {targetName}: {max:F6} m (limit {limit})");
        }
    }

    [Fact]
    public void Garments_follow_the_extreme_bodies_without_drawn_skin_outside_them()
    {
        var bodies = new (string Name, Population.Person Person)[]
        {
            ("thinnest", Extreme(p => p.BodyMassIndex, false)),
            ("heaviest", Extreme(p => p.BodyMassIndex, true)),
            ("tallest", Extreme(p => p.Metres, true)),
            ("shortest", Extreme(p => p.Metres, false)),
        };
        foreach (var (name, person) in bodies)
            output.WriteLine($"body {name}: {(person.Male ? "male" : "female")}, {person.Years:F0} y, {person.Metres:F3} m, {person.Kilograms:F1} kg, BMI {person.BodyMassIndex:F1}, waist {person.Waist:F3} m, arm {person.Arm:F3} m");
        var drawn = new bool[Human.Data.Value.Base.Length];
        foreach (int v in Human.Data.Value.Drawn) drawn[v] = true;
        foreach (var g in Garments.All.Value)
        {
            foreach (var (name, person) in bodies)
            {
                var (_, human) = Human.Fit(person);
                var standing = human.Standing();
                var m = Measure(g, standing, drawn);
                output.WriteLine($"{g.Name} on {name}: covered {m.Covered} (drawn {m.DrawnCovered}), min clearance {m.MinSigned:F4} m, median {m.Median:F4} m, least distance {m.MinDistance:F4} m, outside {m.OutsideAll}, drawn outside {m.OutsideDrawn}");
                Assert.Equal(0, m.OutsideDrawn);
                Assert.True(m.MinDistance < 0.005f, $"{g.Name} does not sit close to {name}: {m.MinDistance:F4} m");
                Assert.True(m.MinSigned > -0.10f, $"{g.Name} trails {name} by {-m.MinSigned:F4} m");
            }
        }
    }

    [Fact]
    public void Delete_verts_hides_only_skin_under_the_garment_and_shadows_stay_the_body()
    {
        var cases = new (Garments.Kind Kind, Wardrobe.Weather Weather, Func<Wardrobe.Outfit, bool> Wants, int Triangles)[]
        {
            (Garments.Kind.Coat, Winter, o => o.WantsCoat, 19820),
            (Garments.Kind.Skirt, new Wardrobe.Weather(32f, 0f), o => o.WantsSkirt && !o.RainLayer, 5576),
            (Garments.Kind.Hood, Rain, o => o.WantsHood && !o.WantsSkirt, 3004),
        };
        foreach (var c in cases)
        {
            var (id, outfit) = Find(c.Wants, c.Weather);
            var body = Crowd.Make(id, null, c.Weather);
            Assert.Equal(outfit, body.Outfit);
            Assert.True(outfit.WantsStep6);
            var wanted = Assert.Single(Garments.For(outfit));
            Assert.Equal(c.Kind, wanted.Kind);
            Assert.True(HasGarment(body.Ready));
            var (_, human) = Human.Fit(body.Person);
            var (shape, _, bi, bw) = Human.DrawnSkinned(human.Standing());
            shape = Wardrobe.Recut(shape, bi, bw, outfit.Cut);
            Assert.NotNull(body.Ready.ShadowParts);
            Assert.All(body.Ready.ShadowParts!, p => Assert.False(p.HasUv));
            Assert.Equal(shape.TriangleCount, body.Ready.ShadowParts!.Sum(p => p.Triangles));

            var g = wanted;
            var mask = HiddenShape(shape, new HashSet<int>(g.DeleteBody));
            byte hideA = c.Kind == Garments.Kind.Coat ? (byte)Human.Surface.Top : c.Kind == Garments.Kind.Skirt ? (byte)Human.Surface.Bottoms : (byte)255;
            int removed = RemovedTriangles(shape, mask, hideA);
            int garmentTris = body.Ready.Parts.Where(p => p.HasUv).Sum(p => p.Triangles);
            Assert.Equal(c.Triangles, garmentTris);
            Assert.Equal(shape.TriangleCount - removed + garmentTris, body.Ready.Triangles);
            Assert.DoesNotContain(body.Ready.Parts, p => !p.HasUv && p.Surface == hideA);
            if (c.Kind == Garments.Kind.Hood)
                Assert.Contains(body.Ready.Parts, p => !p.HasUv && p.Surface == (int)Human.Surface.Top);
            output.WriteLine($"{g.Name} id {id}: removes {removed} of {shape.TriangleCount} skin triangles, draws {garmentTris} garment triangles, {body.Ready.Triangles} in all; body parts " + string.Join(", ", body.Ready.Parts.Where(p => !p.HasUv).Select(p => $"{p.Surface}:{p.Triangles}")) + "; garment parts " + string.Join(", ", body.Ready.Parts.Where(p => p.HasUv).Select(p => $"{p.Surface}:{p.Triangles}")));

            // Every skin triangle hidden is touched by a delete_verts vertex or belongs to the replaced shell.
            var idx = shape.Indices;
            int touched = 0;
            for (int t = 0; t < shape.TriangleCount; t++)
                if (mask[idx[t * 3]] || mask[idx[t * 3 + 1]] || mask[idx[t * 3 + 2]] || shape.TriangleSurface[t] == hideA) touched++;
            Assert.Equal(removed, touched);
            Assert.True(removed > 0);
        }

        var (plainId, plain) = Find(o => !o.WantsStep6, new Wardrobe.Weather(20f, 0f));
        var plainBody = Crowd.Make(plainId, null, new Wardrobe.Weather(20f, 0f));
        Assert.False(plain.WantsStep6);
        Assert.False(HasGarment(plainBody.Ready));
        Assert.Null(plainBody.Ready.ShadowParts);
        foreach (var g in Garments.All.Value)
            Assert.Empty(Garments.For(plain));
    }

    [Fact]
    public void Garments_appear_only_for_wants_step6_and_at_lod_0_and_1()
    {
        foreach (int id in Enumerable.Range(0, 3000))
        {
            foreach (var w in new[] { Winter, Rain, Summer, new Wardrobe.Weather(20f, 0f) })
            {
                var o = Wardrobe.Of(id, w);
                Assert.Equal(o.WantsStep6, Garments.For(o).Length > 0);
            }
        }

        var levels = PeopleLevels.Levels;
        Assert.True(levels.Count >= 2);
        var cases = new (Garments.Kind Kind, Wardrobe.Weather Weather, Func<Wardrobe.Outfit, bool> Wants)[]
        {
            (Garments.Kind.Coat, Winter, o => o.WantsCoat),
            (Garments.Kind.Skirt, new Wardrobe.Weather(32f, 0f), o => o.WantsSkirt && !o.RainLayer),
            (Garments.Kind.Hood, Rain, o => o.WantsHood && !o.WantsSkirt),
        };
        foreach (var c in cases)
        {
            var (id, outfit) = Find(c.Wants, c.Weather);
            var body = Crowd.Make(id, levels, c.Weather);
            Assert.Equal(outfit, body.Outfit);
            var g = Garments.For(outfit)[0];
            Assert.True(HasGarment(body.Ready));
            Assert.True(HasGarment(body.Reduced![0]));
            for (int i = 1; i < levels.Count; i++)
                Assert.False(HasGarment(body.Reduced[i]), $"{g.Name} at LOD {i + 1}");
            Assert.NotNull(body.Reduced[0].ShadowParts);
            Assert.Equal(levels[0].Triangles, body.Reduced[0].ShadowParts!.Sum(p => p.Triangles));
            Assert.True(body.Reduced[1].ShadowParts is null);
            var (_, human) = Human.Fit(body.Person);
            var standing = human.Standing();
            var (lod1Shape, _, lb1, lw1) = PeopleLod.DrawnSkinned(standing, levels[0]);
            lod1Shape = Wardrobe.Recut(lod1Shape, lb1, lw1, outfit.Cut);
            var hidden = new HashSet<int>(g.DeleteBody);
            var mask = new bool[lod1Shape.Vertices.Length];
            for (int i = 0; i < mask.Length; i++) mask[i] = hidden.Contains(levels[0].Vertices[i]);
            int removed = RemovedTriangles(lod1Shape, mask);
            var parts = body.Reduced[0].Parts.Where(p => p.HasUv).Sum(p => p.Triangles);
            byte hideA = g.Kind == Garments.Kind.Coat ? (byte)Human.Surface.Top : g.Kind == Garments.Kind.Skirt ? (byte)Human.Surface.Bottoms : (byte)255;
            int removedAll = RemovedTriangles(lod1Shape, mask, hideA);
            Assert.Equal(g.Lod1TriangleCount, parts);
            Assert.Equal(lod1Shape.TriangleCount - removedAll + parts, body.Reduced[0].Triangles);
            Assert.DoesNotContain(body.Reduced[0].Parts, p => !p.HasUv && p.Surface == hideA);
            output.WriteLine($"{g.Name} id {id} LOD 1: removes {removedAll} of {lod1Shape.TriangleCount} skin triangles, draws {parts} garment triangles, {body.Reduced[0].Triangles} in all");
        }
    }

    [Fact]
    public void A_weather_change_that_adds_or_removes_a_garment_makes_the_body_again()
    {
        int id = Enumerable.Range(0, 2000).First(i => !Wardrobe.Of(i, new Wardrobe.Weather(20f, 0f)).WantsStep6
                                                    && Wardrobe.Of(i, Rain).WantsHood
                                                    && !Wardrobe.Of(i, Rain).WantsSkirt);
        var crowd = new Crowd { Runner = work => work(), Weather = new Wardrobe.Weather(20f, 0f) };
        Crowd.Body? Settle()
        {
            Crowd.Body? b = null;
            for (int k = 0; k < 6; k++) { crowd.Round(); b = crowd.Of(id, 4f); }
            return b;
        }
        var mild = Settle()!;
        Assert.False(mild.Outfit!.Value.WantsStep6);
        Assert.False(HasGarment(mild.Ready));

        crowd.Weather = new Wardrobe.Weather(20.2f, 0f);
        Assert.Same(mild, Settle());

        crowd.Weather = Rain;
        var wet = Settle()!;
        Assert.Equal(Wardrobe.Of(id, Rain), wet.Outfit);
        Assert.NotSame(mild, wet);
        Assert.True(wet.Outfit!.Value.WantsStep6);
        Assert.True(HasGarment(wet.Ready));
        Assert.NotEqual(mild.Ready.Triangles, wet.Ready.Triangles);

        crowd.Weather = new Wardrobe.Weather(20f, 0f);
        var dry = Settle()!;
        Assert.False(dry.Outfit!.Value.WantsStep6);
        Assert.False(HasGarment(dry.Ready));
        Assert.NotSame(wet, dry);
    }

    [Fact]
    public void Garments_are_deterministic_in_any_order_and_the_cost_is_counted()
    {
        var (id, outfit) = Find(o => o.WantsCoat, Winter);
        var first = Snapshot(Crowd.Make(id, null, Winter).Ready);
        for (int other = 0; other < 20; other++) Crowd.Make(other, null, new Wardrobe.Weather(other % 2 == 0 ? 3f : 29f, other % 3 == 0 ? 3f : 0f));
        var second = Snapshot(Crowd.Make(id, null, Winter).Ready);
        Assert.Equal(first, second);

        foreach (var (name, weather) in new[] { ("winter 3C", Winter), ("rain 14C 3 mm/h", Rain), ("summer 29C", Summer) })
        {
            int coat = 0, skirt = 0, hood = 0, both = 0;
            for (int i = 0; i < 3000; i++)
            {
                var o = Wardrobe.Of(i, weather);
                if (o.WantsCoat) coat++;
                if (o.WantsSkirt) skirt++;
                if (o.WantsHood) hood++;
                if (o.GarmentSet == 6) both++;
            }
            output.WriteLine($"{name} of 3000 ids: coat {coat}, skirt {skirt}, hood {hood}, skirt+hood {both}");
        }
    }
}
