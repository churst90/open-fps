using System.Numerics;
using System.Text;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Fitted MakeHuman garments (docs/GRAPHICS.md, stage 7, step 3, step 6): the baked CC0 items, their .mhclo binding on
/// the base and default bodies, the extreme-body clearance, the coverage hiding and skirt's bare legs, the robe's
/// source-facing closed front (the hood keeps delete_verts), the quarter LOD 1 mesh, shadows, weather remakes, and
/// the cost and shares of the wardrobe rule.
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

    // The authored delete_verts list's mask: a drawn vertex is named, and a cut point is hidden if either end is.
    private static bool[] HiddenShape(MeshAsset shape, IReadOnlyCollection<int> hidden)
    {
        var d = Human.Data.Value;
        var mask = new bool[shape.Vertices.Length];
        for (int i = 0; i < d.Drawn.Length; i++) mask[i] = hidden.Contains(d.Drawn[i]);
        for (int c = 0; c < d.Cuts.Length; c++)
            mask[d.Drawn.Length + c] = hidden.Contains(d.Cuts[c].A) || hidden.Contains(d.Cuts[c].B);
        return mask;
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

    private static readonly Vector3[] IndependentDirs = BuildIndependentDirs();
    private static Vector3[] BuildIndependentDirs()
    {
        var dirs = new List<Vector3> { Vector3.UnitY, -Vector3.UnitY };
        for (int k = 0; k < 8; k++)
        {
            float a = (k + 0.5f) * MathF.PI / 4f;
            dirs.Add(new Vector3(MathF.Cos(a), 0f, MathF.Sin(a)));
        }
        return dirs.ToArray();
    }

    private static (int CoatId, Wardrobe.Outfit Coat, int SkirtId, Wardrobe.Outfit Skirt) StillOutfits()
    {
        var (coatId, coat) = Find(o => o.WantsCoat, Winter);
        var (skirtId, skirt) = Find(o => o.WantsSkirt && !o.RainLayer, Summer);
        return (coatId, coat, skirtId, skirt);
    }

    private static (string Name, Population.Person Person)[] RuleBodies()
    {
        var (coatId, _, skirtId, _) = StillOutfits();
        return new (string, Population.Person)[]
        {
            ("coat still", Population.Of(coatId)),
            ("skirt still", Population.Of(skirtId)),
            ("thinnest", Extreme(p => p.BodyMassIndex, false)),
            ("heaviest", Extreme(p => p.BodyMassIndex, true)),
            ("tallest", Extreme(p => p.Metres, true)),
            ("shortest", Extreme(p => p.Metres, false)),
        };
    }

    private static (MeshAsset Cut, Vector3[] Normals, int[] Bones, float[] Weights, Vector3[] Standing, Garments.Garment[] Wanted)
        Prepare(Population.Person person, Wardrobe.Outfit outfit, int lod)
    {
        var (_, human) = Human.Fit(person);
        var standing = human.Standing();
        MeshAsset shape; Vector3[] normals; int[] bones; float[] weights;
        if (lod == 0) (shape, normals, bones, weights) = Human.DrawnSkinned(standing);
        else (shape, normals, bones, weights) = PeopleLod.DrawnSkinned(standing, PeopleLevels.Levels[0]);
        var cut = Wardrobe.Recut(shape, bones, weights, outfit.Cut);
        return (cut, normals, bones, weights, standing, Garments.For(outfit));
    }

    private static WorldPicture.Ready Dress(Population.Person person, Wardrobe.Outfit outfit, int lod,
        out MeshAsset cut, out Vector3[] normals, out Vector3[] standing, out Garments.Garment[] wanted)
    {
        int[] bones; float[] weights;
        (cut, normals, bones, weights, standing, wanted) = Prepare(person, outfit, lod);
        return Crowd.DressedWithGarments(cut, normals, bones, weights, lod, null, wanted, standing, PeopleLook.Of(0, outfit));
    }

    private static IEnumerable<(int A, int B, int C)> FlatTriangles(WorldPicture.Flat part)
    {
        var idx = part.Indices;
        for (int t = 0; t < part.Triangles; t++) yield return (idx[t * 3], idx[t * 3 + 1], idx[t * 3 + 2]);
    }

    private sealed class GarmentProbe
    {
        private const float Band = 0.04f;
        private readonly Vector3[] _fitted;
        private readonly int[] _tris;
        private readonly Dictionary<int, List<int>> _bands = new();
        private readonly int[] _seen;
        private int _stamp;
        public readonly float Hem;

        public GarmentProbe(Garments.Garment g, Vector3[] standing, int lod)
        {
            _fitted = g.Fit(standing, lod);
            _tris = lod == 0 ? g.Triangles : g.Lod1Triangles;
            _seen = new int[_tris.Length / 3];
            float hem = float.MaxValue;
            for (int t = 0, nt = _tris.Length / 3; t < nt; t++)
            {
                Vector3 a = _fitted[_tris[t * 3]], b = _fitted[_tris[t * 3 + 1]], c = _fitted[_tris[t * 3 + 2]];
                float lo = MathF.Min(a.Y, MathF.Min(b.Y, c.Y)), hi = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
                hem = MathF.Min(hem, lo);
                for (int k = (int)MathF.Floor(lo / Band); k <= (int)MathF.Floor(hi / Band); k++)
                {
                    if (!_bands.TryGetValue(k, out var list)) _bands[k] = list = new List<int>();
                    list.Add(t);
                }
            }
            Hem = hem;
        }

        private (Vector3 A, Vector3 B, Vector3 C) At(int t) => (_fitted[_tris[t * 3]], _fitted[_tris[t * 3 + 1]], _fitted[_tris[t * 3 + 2]]);

        private static bool Hit(Vector3 o, Vector3 d, float max, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            var e1 = b - a; var e2 = c - a;
            var h = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, h);
            if (MathF.Abs(det) < 1e-12f) return false;
            float f = 1f / det;
            var s = o - a;
            float u = f * Vector3.Dot(s, h);
            if (u < -1e-6f || u > 1f + 1e-6f) return false;
            var q = Vector3.Cross(s, e1);
            float v = f * Vector3.Dot(d, q);
            if (v < -1e-6f || u + v > 1f + 1e-6f) return false;
            t = f * Vector3.Dot(e2, q);
            return t > 0.0005f && t <= max;
        }

        private IEnumerable<int> Along(float y0, float y1, float half)
        {
            int k0 = (int)MathF.Floor((MathF.Min(y0, y1) - half) / Band);
            int k1 = (int)MathF.Floor((MathF.Max(y0, y1) + half) / Band);
            int stamp = ++_stamp;
            for (int k = k0; k <= k1; k++)
                if (_bands.TryGetValue(k, out var list))
                    foreach (int t in list)
                        if (_seen[t] != stamp) { _seen[t] = stamp; yield return t; }
        }

        public bool RayHits(Vector3 origin, Vector3 dir, float max)
        {
            float y1 = origin.Y + dir.Y * max;
            foreach (int t in Along(origin.Y, y1, 0.001f))
            {
                var (a, b, c) = At(t);
                if (Hit(origin, dir, max, a, b, c, out _)) return true;
            }
            return false;
        }

        public float OuterRadius(Vector3 p)
        {
            float r = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
            if (r < 1e-4f) return -1f;
            var o = new Vector3(0f, p.Y, 0f);
            var d = new Vector3(p.X / r, 0f, p.Z / r);
            float far = -1f;
            if (!_bands.TryGetValue((int)MathF.Floor(p.Y / Band), out var list)) return -1f;
            foreach (int t in list)
            {
                var (a, b, c) = At(t);
                if (Hit(o, d, 0.85f, a, b, c, out float h) && h > far) far = h;
            }
            return far;
        }

        public bool Blocked(Vector3 p, Vector3 dir, float hem)
        {
            float maxT = 0.85f;
            if (dir.Y < -1e-4f)
            {
                float toHem = (p.Y - hem) / -dir.Y;
                if (toHem < maxT) maxT = toHem;
            }
            if (maxT <= 0.001f) return true;
            if (RayHits(p, dir, maxT)) return true;
            return maxT < 0.85f;
        }

        public float Nearest(Vector3 p, float within)
        {
            float best = float.MaxValue;
            foreach (int t in Along(p.Y, p.Y, within))
            {
                var (a, b, c) = At(t);
                var q = ClosestOnTriangle(p, a, b, c);
                float d = Vector3.DistanceSquared(p, q);
                if (d < best) best = d;
            }
            return best == float.MaxValue ? float.MaxValue : MathF.Sqrt(best);
        }

        public float NearestDistance(Vector3 p, float within = 0.05f) => Nearest(p, within);
    }

    [Fact]
    public void Garments_hide_covered_body_above_the_hem_and_keep_shadows_the_body()
    {
        var (coatId, coatOutfit, skritId, skirtOutfit) = StillOutfits();
        foreach (var (kind, id, outfit, weather, tris) in new[]
                 {
                     (Garments.Kind.Coat, coatId, coatOutfit, Winter, 19820),
                     (Garments.Kind.Skirt, skritId, skirtOutfit, Summer, 5576),
                 })
        {
            var body = Crowd.Make(id, null, weather);
            Assert.Equal(outfit, body.Outfit);
            Assert.True(outfit.WantsStep6);
            var g = Assert.Single(Garments.For(outfit));
            Assert.Equal(kind, g.Kind);
            Assert.NotNull(body.Ready.ShadowParts);
            Assert.All(body.Ready.ShadowParts!, p => Assert.False(p.HasUv));
            var (_, human) = Human.Fit(body.Person);
            var (shape, _, bi, bw) = Human.DrawnSkinned(human.Standing());
            shape = Wardrobe.Recut(shape, bi, bw, outfit.Cut);
            Assert.Equal(shape.TriangleCount, body.Ready.ShadowParts!.Sum(p => p.Triangles));
            int garmentTris = body.Ready.Parts.Where(p => p.HasUv).Sum(p => p.Triangles);
            Assert.Equal(tris, garmentTris);
            output.WriteLine($"{g.Name} id {id}: {body.Ready.Triangles} triangles; body parts " +
                             string.Join(", ", body.Ready.Parts.Where(p => !p.HasUv).Select(p => $"{p.Surface}:{p.Triangles}")));
            if (kind == Garments.Kind.Coat)
                Assert.Contains(body.Ready.Parts, p => !p.HasUv && p.Surface == (int)Human.Surface.Top && p.Triangles > 0);
        }

        // The hood keeps its round 2 authored delete_verts rule exactly (round 3 leaves the approved hood alone).
        var (hoodId, hoodOutfit) = Find(o => o.WantsHood && !o.WantsSkirt, Rain);
        var hoodBody = Crowd.Make(hoodId, null, Rain);
        Assert.Equal(hoodOutfit, hoodBody.Outfit);
        var hood = Assert.Single(Garments.For(hoodOutfit));
        Assert.Equal(Garments.Kind.Hood, hood.Kind);
        Assert.Equal(12582, hoodBody.Ready.Parts.Single(p => !p.HasUv && p.Surface == (int)Human.Surface.Skin).Triangles);
        Assert.Equal(5160, hoodBody.Ready.Parts.Single(p => !p.HasUv && p.Surface == (int)Human.Surface.Top).Triangles);
        Assert.Equal(2916, hoodBody.Ready.Parts.Single(p => !p.HasUv && p.Surface == (int)Human.Surface.Bottoms).Triangles);
        Assert.Equal(3004, hoodBody.Ready.Parts.Where(p => p.HasUv).Sum(p => p.Triangles));
        Assert.Equal(28292, hoodBody.Ready.Triangles);

        var (plainId, plain) = Find(o => !o.WantsStep6, new Wardrobe.Weather(20f, 0f));
        var plainBody = Crowd.Make(plainId, null, new Wardrobe.Weather(20f, 0f));
        Assert.False(plain.WantsStep6);
        Assert.False(HasGarment(plainBody.Ready));
        Assert.Null(plainBody.Ready.ShadowParts);
        foreach (var g in Garments.All.Value) Assert.Empty(Garments.For(plain));
    }

    [Fact]
    public void Hidden_body_triangles_are_above_the_garment_hem_and_covered_from_every_visible_side()
    {
        var (_, coatOutfit, _, skirtOutfit) = StillOutfits();
        var cases = new (string Name, Wardrobe.Outfit Outfit, Garments.Kind Kind)[]
        {
            ("coat", coatOutfit, Garments.Kind.Coat),
            ("skirt", skirtOutfit, Garments.Kind.Skirt),
        };
        foreach (var (bodyName, person) in RuleBodies())
        {
            foreach (var c in cases)
            {
                for (int lod = 0; lod < 2; lod++)
                {
                    var (cut, normals, _, _, standing, wanted) = Prepare(person, c.Outfit, lod);
                    var g = Assert.Single(wanted);
                    Assert.Equal(c.Kind, g.Kind);
                    var probe = new GarmentProbe(g, standing, lod);
                    var mask = Crowd.CoveredMask(cut, normals, wanted, standing, lod);
                    var indices = cut.Indices;
                    int hidden = 0;
                    bool rayCheck = bodyName == (c.Kind == Garments.Kind.Coat ? "coat still" : "skirt still");
                    var checkedHidden = new HashSet<int>();
                    for (int t = 0; t < cut.TriangleCount; t++)
                    {
                        if (cut.TriangleSurface[t] > (byte)Human.Surface.Bottoms) continue;
                        int a = indices[t * 3], b = indices[t * 3 + 1], d = indices[t * 3 + 2];
                        if (!(mask[a] && mask[b] && mask[d])) continue;
                        hidden++;
                        if (!rayCheck) continue;
                        foreach (int v in new[] { a, b, d })
                        {
                            Vector3 p = cut.Vertices[v];
                            Assert.True(p.Y >= probe.Hem - 1e-4f,
                                $"{c.Name} on {bodyName} LOD {lod}: hides a body vertex {p.Y - probe.Hem:F4} m below the hem");
                            if (!checkedHidden.Add(v)) continue;
                            Vector3 n = normals[v];
                            if (n.LengthSquared() < 1e-8f) continue;
                            n = Vector3.Normalize(n);
                            Vector3 p0 = p - n * Crowd.CoverMargin;
                            foreach (var dir in IndependentDirs)
                            {
                                if (Vector3.Dot(n, dir) <= 0.5f) continue;
                                Assert.True(probe.Blocked(p0, dir, probe.Hem),
                                    $"{c.Name} on {bodyName} LOD {lod}: hides surface {cut.TriangleSurface[t]} vertex ({p.X:F3},{p.Y:F3},{p.Z:F3}) normal ({n.X:F2},{n.Y:F2},{n.Z:F2}) visible along ({dir.X:F2},{dir.Y:F2},{dir.Z:F2})");
                            }
                            Assert.True(probe.Blocked(p0, n, probe.Hem), $"{c.Name} on {bodyName} LOD {lod}: hides vertex visible along its normal");
                        }
                    }
                    if (!rayCheck)
                    {
                        // Hem bound applies on every body and LOD, including the extremes.
                        for (int t = 0; t < cut.TriangleCount; t++)
                        {
                            if (cut.TriangleSurface[t] > (byte)Human.Surface.Bottoms) continue;
                            int a = indices[t * 3], b = indices[t * 3 + 1], d = indices[t * 3 + 2];
                            if (!(mask[a] && mask[b] && mask[d])) continue;
                            foreach (int v in new[] { a, b, d })
                            {
                                Vector3 p = cut.Vertices[v];
                                Assert.True(p.Y >= probe.Hem - 1e-4f,
                                    $"{c.Name} on {bodyName} LOD {lod}: hides a body vertex {p.Y - probe.Hem:F4} m below the hem");
                            }
                        }
                    }
                    Assert.True(hidden > 0, $"{c.Name} on {bodyName} LOD {lod}: no body hidden");
                    output.WriteLine($"{c.Name} {bodyName} LOD {lod}: hides {hidden} body triangles");
                }
            }
        }
    }

    [Fact]
    public void Drawn_cloth_has_no_poke_outside_its_garment_within_one_millimetre()
    {
        // Two cloth shells differ by at most 0.2 mm (jersey 0.7 mm, twill 0.9 mm) and float rounding is far below
        // a tenth; one millimetre is the allowance for a still-drawn cloth point outside the garment's surface.
        const float tolerance = 0.001f;
        const float span = Crowd.CoverSpan;
        var (_, coatOutfit, _, skirtOutfit) = StillOutfits();
        var cases = new (string Name, Wardrobe.Outfit Outfit, Garments.Kind Kind)[]
        {
            ("coat", coatOutfit, Garments.Kind.Coat),
            ("skirt", skirtOutfit, Garments.Kind.Skirt),
        };
        foreach (var (bodyName, person) in RuleBodies())
        {
            foreach (var c in cases)
            {
                for (int lod = 0; lod < 2; lod++)
                {
                    var ready = Dress(person, c.Outfit, lod, out _, out _, out var standing, out var wanted);
                    var g = Assert.Single(wanted);
                    var probe = new GarmentProbe(g, standing, lod);
                    int checkedVertices = 0, misses = 0;
                    float worst = 0f;
                    var impossible = new List<string>();
                    void CheckSample(Vector3 p, Vector3 n, string what, int surface)
                    {
                        float r = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
                        float outer = probe.OuterRadius(p);
                        if (r < 0.04f || outer < 0f || r > outer + span || r < outer - Crowd.CoverMargin) return;
                        if (!probe.RayHits(p, Vector3.UnitY, 0.85f)) return;
                        if (n.LengthSquared() < 1e-8f) return;
                        n = Vector3.Normalize(n);
                        if (probe.RayHits(p, n, 0.85f)) return;
                        float d = probe.NearestDistance(p);
                        if (d > span) return;
                        misses++;
                        if (d > worst) worst = d;
                        if (d > tolerance) impossible.Add($"{c.Name} on {bodyName} LOD {lod}: surface {surface} {what} ({p.X:F3},{p.Y:F3},{p.Z:F3}) normal ({n.X:F2},{n.Y:F2},{n.Z:F2}) r {r:F3} outer {outer:F3} nearest {d * 1000:F2} mm");
                    }
                    foreach (var part in ready.Parts)
                    {
                        if (part.HasUv || (part.Surface != (int)Human.Surface.Top && part.Surface != (int)Human.Surface.Bottoms)) continue;
                        var pos = part.Positions;
                        var nor = part.Normals;
                        var tri = part.Indices;
                        var outerCache = new float[pos.Length];
                        var done = new bool[pos.Length];
                        bool NearVertex(int i)
                        {
                            if (!done[i])
                            {
                                done[i] = true;
                                var p = pos[i];
                                outerCache[i] = probe.OuterRadius(p);
                            }
                            var q = pos[i];
                            float r = MathF.Sqrt(q.X * q.X + q.Z * q.Z);
                            float outer = outerCache[i];
                            return r >= 0.04f && outer >= 0f && r <= outer + span && r >= outer - Crowd.CoverMargin - 1e-4f;
                        }
                        for (int t = 0; t < part.Triangles; t++)
                        {
                            int ia = tri[t * 3], ib = tri[t * 3 + 1], ic = tri[t * 3 + 2];
                            if (!NearVertex(ia) && !NearVertex(ib) && !NearVertex(ic)) continue;
                            Vector3 pa = pos[ia], pb = pos[ib], pc = pos[ic];
                            Vector3 na = nor[ia], nb = nor[ib], nc = nor[ic];
                            checkedVertices += 3;
                            CheckSample(pa, na, "vertex", part.Surface);
                            CheckSample(pb, nb, "vertex", part.Surface);
                            CheckSample(pc, nc, "vertex", part.Surface);
                            CheckSample((pa + pb) * 0.5f, na + nb, "edge midpoint", part.Surface);
                            CheckSample((pb + pc) * 0.5f, nb + nc, "edge midpoint", part.Surface);
                            CheckSample((pc + pa) * 0.5f, nc + na, "edge midpoint", part.Surface);
                            CheckSample((pa + pb + pc) / 3f, na + nb + nc, "centroid", part.Surface);
                        }
                    }
                    output.WriteLine($"{c.Name} {bodyName} LOD {lod}: checked {checkedVertices} drawn cloth vertices, {misses} samples unsupported, worst {worst * 1000:F2} mm, over tolerance {impossible.Count}");
                    foreach (var line in impossible.Take(8)) output.WriteLine("  " + line);
                    Assert.Empty(impossible);
                }
            }
        }
    }

    [Fact]
    public void Skirt_keeps_bare_legs_below_its_hem_without_a_hole()
    {
        var (_, _, _, skirtOutfit) = StillOutfits();
        foreach (var (bodyName, person) in RuleBodies())
        {
            for (int lod = 0; lod < 2; lod++)
            {
                var ready = Dress(person, skirtOutfit, lod, out var cut, out _, out var standing, out var wanted);
                var g = Assert.Single(wanted);
                Assert.Equal(Garments.Kind.Skirt, g.Kind);
                var probe = new GarmentProbe(g, standing, lod);
                var idx = cut.Indices;
                int expected = 0;
                for (int t = 0; t < cut.TriangleCount; t++)
                {
                    byte s = cut.TriangleSurface[t];
                    if (s != (byte)Human.Surface.Skin && s != (byte)Human.Surface.Bottoms) continue;
                    Vector3 a = cut.Vertices[idx[t * 3]], b = cut.Vertices[idx[t * 3 + 1]], c = cut.Vertices[idx[t * 3 + 2]];
                    if (a.Y < probe.Hem || b.Y < probe.Hem || c.Y < probe.Hem) expected++;
                }
                int drawn = 0;
                var bands = new HashSet<int>();
                foreach (var part in ready.Parts)
                {
                    if (part.HasUv || part.Surface != (int)Human.Surface.Skin) continue;
                    var pos = part.Positions;
                    foreach (var (a, b, c) in FlatTriangles(part))
                    {
                        Vector3 pa = pos[a], pb = pos[b], pc = pos[c];
                        if (pa.Y < probe.Hem || pb.Y < probe.Hem || pc.Y < probe.Hem) drawn++;
                        float cy = (pa.Y + pb.Y + pc.Y) / 3f;
                        if (cy <= probe.Hem && cy >= probe.Hem - 0.20f) bands.Add((int)MathF.Floor((probe.Hem - cy) / 0.02f));
                    }
                }
                Assert.Equal(expected, drawn);
                Assert.True(drawn > 50, $"skirt on {bodyName} LOD {lod}: only {drawn} skin triangles below the hem");
                for (int b = 0; b < 10; b++)
                    Assert.Contains(b, bands);
                output.WriteLine($"skirt {bodyName} LOD {lod}: hem {probe.Hem:F3} m, {drawn} drawn skin triangles below the hem, bands {bands.Count}");
            }
        }
    }

    [Fact]
    public void Robe_front_is_closed_and_every_fitted_triangle_faces_its_source_side()
    {
        var g = Assert.Single(Garments.All.Value, x => x.Kind == Garments.Kind.Coat);
        var edges = new Dictionary<(int, int), int>();
        foreach (var (a, b, c) in Enumerable.Range(0, g.TriangleCount).Select(t => (g.Triangles[t * 3], g.Triangles[t * 3 + 1], g.Triangles[t * 3 + 2])))
            foreach (var (u, v) in new[] { (a, b), (b, c), (c, a) })
            {
                var e = u < v ? (u, v) : (v, u);
                edges[e] = edges.GetValueOrDefault(e) + 1;
            }
        int openFront = 0;
        foreach (var (e, count) in edges)
        {
            if (count != 1) continue;
            Vector3 p = g.Vertices[e.Item1], q = g.Vertices[e.Item2];
            if (Vector3.Distance(p, q) < 1e-5f) continue;
            static bool Front(Vector3 v) => MathF.Abs(v.X) < 0.09f && v.Y < 0.0f && v.Z > 0.08f;
            if (Front(p) && Front(q)) openFront++;
        }
        Assert.Equal(0, openFront);

        foreach (var (bodyName, person) in RuleBodies())
        {
            var (_, human) = Human.Fit(person);
            var standing = human.Standing();
            for (int lod = 0; lod < 2; lod++)
            {
                var (shape, normals, _, _, _) = g.Mesh(standing, lod);
                int[] tris = lod == 0 ? g.Triangles : g.Lod1Triangles;
                var pos = shape.Vertices;
                int wrong = 0, total = 0;
                for (int t = 0; t < tris.Length; t += 3)
                {
                    Vector3 raw = Vector3.Cross(pos[t + 1] - pos[t], pos[t + 2] - pos[t]);
                    if (raw.LengthSquared() < 1e-18f) continue;
                    Vector3 src = Vector3.Cross(g.Vertices[tris[t + 1]] - g.Vertices[tris[t]], g.Vertices[tris[t + 2]] - g.Vertices[tris[t]]);
                    if (src.LengthSquared() < 1e-18f) continue;
                    total++;
                    Vector3 sum = normals[t] + normals[t + 1] + normals[t + 2];
                    if (Vector3.Dot(raw, sum) * Vector3.Dot(raw, src) <= 0f) wrong++;
                }
                Assert.Equal(0, wrong);
                output.WriteLine($"robe {bodyName} LOD {lod}: {total} non-degenerate triangles, {wrong} facing opposite the source");
            }
        }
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
            var parts = body.Reduced[0].Parts.Where(p => p.HasUv).Sum(p => p.Triangles);
            Assert.Equal(g.Lod1TriangleCount, parts);
            Assert.Equal(body.Reduced[0].Parts.Sum(p => p.Triangles), body.Reduced[0].Triangles);
            output.WriteLine($"{g.Name} id {id} LOD 1: draws {parts} garment triangles, {body.Reduced[0].Triangles} in all; body parts " +
                             string.Join(", ", body.Reduced[0].Parts.Where(p => !p.HasUv).Select(p => $"{p.Surface}:{p.Triangles}")));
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

    private static Vector3 PosedPosition(Vector3 p, int[] bi, float[] bw, int i, IReadOnlyList<int> bonePart, Matrix4x4[] parts)
    {
        Vector3 sum = default;
        for (int k = 0; k < 4; k++)
        {
            float w = bw[i * 4 + k];
            if (w == 0f) continue;
            sum += Vector3.Transform(p, parts[bonePart[bi[i * 4 + k]]]) * w;
        }
        return sum;
    }

    private static Vector3 PosedNormal(Vector3 n, int[] bi, float[] bw, int i, IReadOnlyList<int> bonePart, Matrix4x4[] parts)
    {
        Vector3 sum = default;
        for (int k = 0; k < 4; k++)
        {
            float w = bw[i * 4 + k];
            if (w == 0f) continue;
            sum += Vector3.TransformNormal(n, parts[bonePart[bi[i * 4 + k]]]) * w;
        }
        return sum.LengthSquared() > 0f ? Vector3.Normalize(sum) : Vector3.UnitY;
    }

    private static Matrix4x4[] PoseMatrices(Population.Person person, Vector3[] joints, float phase)
    {
        var parts = new Matrix4x4[BodyPlan.Count];
        var pose = phase <= 0f ? BodyPose.Standing()
            : BodyPose.Walking(phase, Gait.StepLength(1.4f, Gait.LegOf(person.Metres)), HumanWalk.LawHeight(joints));
        HumanWalk.Parts(pose, joints, parts);
        return parts;
    }

    [Fact]
    public void Fitted_cloth_folds_stay_small_on_stills_and_extreme_bodies()
    {
        var bodies = RuleBodies();
        foreach (var (bodyName, person) in bodies)
        {
            var (_, human) = Human.Fit(person);
            var standing = human.Standing();
            foreach (var kind in new[] { Garments.Kind.Coat, Garments.Kind.Skirt })
            {
                var g = Garments.All.Value.Single(x => x.Kind == kind);
                var fitted = g.Fit(standing);
                float area = 0f, maxArea = 0f, maxStretch = 0f;
                int folds = 0;
                var tris = g.Triangles;
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    Vector3 fa = fitted[a], fb = fitted[b], fc = fitted[c];
                    Vector3 raw = Vector3.Cross(fb - fa, fc - fa);
                    Vector3 src = Vector3.Cross(g.Vertices[b] - g.Vertices[a], g.Vertices[c] - g.Vertices[a]);
                    if (raw.LengthSquared() < 1e-18f || src.LengthSquared() < 1e-18f) continue;
                    float triArea = 0.5f * raw.Length();
                    maxArea = MathF.Max(maxArea, triArea);
                    float eF = MathF.Max(Vector3.Distance(fa, fb), MathF.Max(Vector3.Distance(fb, fc), Vector3.Distance(fc, fa)));
                    float eS = MathF.Max(Vector3.Distance(g.Vertices[a], g.Vertices[b]),
                        MathF.Max(Vector3.Distance(g.Vertices[b], g.Vertices[c]), Vector3.Distance(g.Vertices[c], g.Vertices[a])));
                    if (eS > 1e-5f) maxStretch = MathF.Max(maxStretch, eF / eS);
                    if (Vector3.Dot(raw, src) < 0f) { folds++; area += triArea; }
                }
                float areaCm2 = area * 1e4f, maxAreaCm2 = maxArea * 1e4f;
                output.WriteLine($"folds {bodyName} {kind}: {folds} tris, {areaCm2:F1} cm2, max tri {maxAreaCm2:F1} cm2, max stretch {maxStretch:F2}");
                if (kind == Garments.Kind.Coat)
                {
                    Assert.True(areaCm2 <= 250f, $"{bodyName} coat folded area {areaCm2:F1} cm2");
                    Assert.True(maxAreaCm2 <= 35f, $"{bodyName} coat folded triangle {maxAreaCm2:F1} cm2");
                    Assert.True(maxStretch <= 14f, $"{bodyName} coat stretch {maxStretch:F2}");
                }
                else
                {
                    Assert.True(areaCm2 <= 10f, $"{bodyName} skirt folded area {areaCm2:F1} cm2");
                    Assert.True(maxAreaCm2 <= 15f, $"{bodyName} skirt folded triangle {maxAreaCm2:F1} cm2");
                    Assert.True(maxStretch <= 6f, $"{bodyName} skirt stretch {maxStretch:F2}");
                }
            }
        }
    }

    [Fact]
    public void Folded_cloth_keeps_smooth_shading_instead_of_a_flat_face_normal()
    {
        foreach (var (bodyName, person) in RuleBodies())
        {
            var (_, human) = Human.Fit(person);
            var standing = human.Standing();
            foreach (var g in Garments.All.Value.Where(x => x.Kind != Garments.Kind.Hood))
                for (int lod = 0; lod < 2; lod++)
                {
                    var tris = lod == 0 ? g.Triangles : g.Lod1Triangles;
                    var fitted = g.Fit(standing, lod);
                    var smooth = Garments.Garment.Normals(fitted, g.Vertices, tris);
                    var (_, meshNormals, _, _, _) = g.Mesh(standing, lod);
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        Vector3 raw = Vector3.Cross(fitted[tris[t + 1]] - fitted[tris[t]], fitted[tris[t + 2]] - fitted[tris[t]]);
                        if (raw.LengthSquared() < 1e-18f) continue;
                        Vector3 sa = smooth[tris[t]], sb = smooth[tris[t + 1]], sc = smooth[tris[t + 2]];
                        float spreadS = MathF.Max(Vector3.Distance(sa, sb), MathF.Max(Vector3.Distance(sb, sc), Vector3.Distance(sc, sa)));
                        if (spreadS <= 0.02f) continue;
                        Vector3 ma = meshNormals[t], mb = meshNormals[t + 1], mc = meshNormals[t + 2];
                        float spreadM = MathF.Max(Vector3.Distance(ma, mb), MathF.Max(Vector3.Distance(mb, mc), Vector3.Distance(mc, ma)));
                        Assert.True(spreadM > 1e-5f, $"{g.Name} {bodyName} lod{lod}: triangle {t / 3} smooth spread {spreadS:F3} flattened");
                    }
                }
        }
    }

    [Fact]
    public void Posed_garments_keep_the_body_cloth_under_them_outside()
    {
        var (_, coatOutfit, _, _) = StillOutfits();
        var (_, _, _, skirtOutfit) = StillOutfits();
        var stills = new[]
        {
            ("coat still", Population.Of(Find(o => o.WantsCoat, Winter).Id), coatOutfit),
            ("skirt still", Population.Of(Find(o => o.WantsSkirt && !o.RainLayer, Summer).Id), skirtOutfit),
            ("thinnest", Extreme(p => p.BodyMassIndex, false), coatOutfit),
            ("heaviest", Extreme(p => p.BodyMassIndex, true), coatOutfit),
            ("thinnest skirt", Extreme(p => p.BodyMassIndex, false), skirtOutfit),
            ("heaviest skirt", Extreme(p => p.BodyMassIndex, true), skirtOutfit),
        };
        var phases = new[] { 0f, 0.125f, 0.375f, 0.625f, 0.875f };
        foreach (var (name, person, outfit) in stills)
        {
            var (_, human) = Human.Fit(person);
            var joints = human.PartJoints();
            for (int lod = 0; lod < 2; lod++)
            {
                var ready = Dress(person, outfit, lod, out _, out _, out _, out _);
                var garment = ready.Parts.Single(p => p.HasUv);
                int[] gidx = garment.Indices;
                var gpos = garment.Positions; var gnor = garment.Normals;
                var clothParts = ready.Parts.Where(p => !p.HasUv && (p.Surface == (int)Human.Surface.Top || p.Surface == (int)Human.Surface.Bottoms)).ToList();
                // Filter by the bind ray passing through an interior triangle point, away from collar and hem edges.
                var parts0 = PoseMatrices(person, joints, 0f);
                var gp0 = new Vector3[gpos.Length]; var gn0 = new Vector3[gnor.Length];
                for (int i = 0; i < gp0.Length; i++)
                {
                    gp0[i] = PosedPosition(gpos[i], garment.BoneIndices, garment.BoneWeights, i, ready.BonePart, parts0);
                    gn0[i] = PosedNormal(gnor[i], garment.BoneIndices, garment.BoneWeights, i, ready.BonePart, parts0);
                }
                var ggrid = new PoseRayGrid(gp0, gidx);
                var edgeCount = new Dictionary<(int, int), int>();
                for (int t = 0; t < gidx.Length; t += 3)
                {
                    int a = gidx[t], b = gidx[t + 1], c = gidx[t + 2];
                    foreach (var (u, v) in new[] { (a, b), (b, c), (c, a) })
                    {
                        var e = u < v ? (u, v) : (v, u);
                        edgeCount[e] = edgeCount.GetValueOrDefault(e) + 1;
                    }
                }
                var rim = new List<int>();
                foreach (var (e, count) in edgeCount) if (count == 1) { rim.Add(e.Item1); rim.Add(e.Item2); }
                var samples = new List<(int Part, int V, int A, int B, int C, float U, float Vv, float W)>();
                for (int ci = 0; ci < clothParts.Count; ci++)
                {
                    var part = clothParts[ci];
                    for (int i = 0; i < part.Positions.Length; i++)
                    {
                        Vector3 n = part.Normals[i];
                        if (n.LengthSquared() < 1e-8f) continue;
                        n = Vector3.Normalize(n);
                        var p0 = part.Positions[i];
                        var hits = ggrid.RaySpan(p0 + n * 1e-3f, n, 0.05f);
                        if (hits.Count == 0) continue;
                        hits.Sort((x, y) => x.T.CompareTo(y.T));
                        int tri = hits[0].Tri;
                        int ia = gidx[tri * 3], ib = gidx[tri * 3 + 1], ic = gidx[tri * 3 + 2];
                        Vector3 at = p0 + n * (1e-3f + hits[0].T);
                        Bary(at, gp0[ia], gp0[ib], gp0[ic], out float u, out float v, out float w);
                        if (MathF.Min(u, MathF.Min(v, w)) < 0.08f) continue;
                        Vector3 hitPoint = gp0[ia] * u + gp0[ib] * v + gp0[ic] * w;
                        bool nearRim = false;
                        foreach (int rv in rim)
                            if (Vector3.DistanceSquared(hitPoint, gp0[rv]) < 0.06f * 0.06f) { nearRim = true; break; }
                        if (nearRim) continue;
                        samples.Add((ci, i, ia, ib, ic, u, v, w));
                    }
                }
                foreach (float phase in phases)
                {
                    var parts = PoseMatrices(person, joints, phase);
                    var posedG = new Dictionary<int, Vector3>();
                    Vector3 PosedG(int i)
                    {
                        if (!posedG.TryGetValue(i, out var q))
                            posedG[i] = q = PosedPosition(gpos[i], garment.BoneIndices, garment.BoneWeights, i, ready.BonePart, parts);
                        return q;
                    }
                    foreach (var s in samples)
                    {
                        var part = clothParts[s.Part];
                        Vector3 p = PosedPosition(part.Positions[s.V], part.BoneIndices, part.BoneWeights, s.V, ready.BonePart, parts);
                        Vector3 n = PosedNormal(part.Normals[s.V], part.BoneIndices, part.BoneWeights, s.V, ready.BonePart, parts);
                        Vector3 q = PosedG(s.A) * s.U + PosedG(s.B) * s.Vv + PosedG(s.C) * s.W;
                        float gap = Vector3.Dot(q - p, n);
                        Assert.True(gap >= -0.0015f,
                            $"{name} {outfit.Top}/{outfit.Bottoms} LOD {lod} phase {phase:F3}: body cloth part{s.Part} v{s.V} at ({p.X:F3},{p.Y:F3},{p.Z:F3}) is {-gap * 1000f:F1} mm outside garment");
                    }
                }
            }
        }
    }


    private sealed class PoseRayGrid
    {
        private const float Cell = 0.05f;
        private readonly Vector3[] _p;
        private readonly int[] _idx;
        private readonly Dictionary<(int, int, int), List<int>> _grid = new();
        private int[] _seen = new int[0];
        private int _stamp;

        public PoseRayGrid(Vector3[] p, int[] idx)
        {
            _p = p; _idx = idx;
            for (int t = 0; t < idx.Length / 3; t++)
            {
                Vector3 a = p[idx[t * 3]], b = p[idx[t * 3 + 1]], c = p[idx[t * 3 + 2]];
                Vector3 lo = Vector3.Min(a, Vector3.Min(b, c)), hi = Vector3.Max(a, Vector3.Max(b, c));
                int x0 = (int)MathF.Floor(lo.X / Cell), x1 = (int)MathF.Floor(hi.X / Cell);
                int y0 = (int)MathF.Floor(lo.Y / Cell), y1 = (int)MathF.Floor(hi.Y / Cell);
                int z0 = (int)MathF.Floor(lo.Z / Cell), z1 = (int)MathF.Floor(hi.Z / Cell);
                for (int x = x0; x <= x1; x++)
                    for (int y = y0; y <= y1; y++)
                        for (int z = z0; z <= z1; z++)
                        {
                            var key = (x, y, z);
                            if (!_grid.TryGetValue(key, out var list)) _grid[key] = list = new List<int>();
                            list.Add(t);
                        }
            }
        }

        public List<(float T, int Tri)> RaySpan(Vector3 origin, Vector3 dir, float maxDist)
        {
            if (_seen.Length != _idx.Length / 3) _seen = new int[_idx.Length / 3];
            _stamp++;
            int stamp = _stamp;
            var hits = new List<(float T, int Tri)>();
            int x = (int)MathF.Floor(origin.X / Cell), y = (int)MathF.Floor(origin.Y / Cell), z = (int)MathF.Floor(origin.Z / Cell);
            int sx = dir.X > 0f ? 1 : dir.X < 0f ? -1 : 0;
            int sy = dir.Y > 0f ? 1 : dir.Y < 0f ? -1 : 0;
            int sz = dir.Z > 0f ? 1 : dir.Z < 0f ? -1 : 0;
            float dx = sx != 0 ? MathF.Abs(Cell / dir.X) : float.PositiveInfinity;
            float dy = sy != 0 ? MathF.Abs(Cell / dir.Y) : float.PositiveInfinity;
            float dz = sz != 0 ? MathF.Abs(Cell / dir.Z) : float.PositiveInfinity;
            float nx = sx > 0 ? ((x + 1) * Cell - origin.X) / dir.X : sx < 0 ? (x * Cell - origin.X) / dir.X : float.PositiveInfinity;
            float ny = sy > 0 ? ((y + 1) * Cell - origin.Y) / dir.Y : sy < 0 ? (y * Cell - origin.Y) / dir.Y : float.PositiveInfinity;
            float nz = sz > 0 ? ((z + 1) * Cell - origin.Z) / dir.Z : sz < 0 ? (z * Cell - origin.Z) / dir.Z : float.PositiveInfinity;
            float t = 0f;
            while (t <= maxDist)
            {
                if (_grid.TryGetValue((x, y, z), out var list))
                    foreach (int ti in list)
                    {
                        if (_seen[ti] == stamp) continue;
                        _seen[ti] = stamp;
                        Vector3 a = _p[_idx[ti * 3]], b = _p[_idx[ti * 3 + 1]], c = _p[_idx[ti * 3 + 2]];
                        Vector3 e1 = b - a, e2 = c - a, h = Vector3.Cross(dir, e2);
                        float det = Vector3.Dot(e1, h);
                        if (MathF.Abs(det) < 1e-12f) continue;
                        float f = 1f / det;
                        Vector3 s = origin - a;
                        float u = f * Vector3.Dot(s, h);
                        if (u < -1e-6f || u > 1f + 1e-6f) continue;
                        Vector3 q = Vector3.Cross(s, e1);
                        float v = f * Vector3.Dot(dir, q);
                        if (v < -1e-6f || u + v > 1f + 1e-6f) continue;
                        float hit = f * Vector3.Dot(e2, q);
                        if (hit >= 0f && hit <= maxDist) hits.Add((hit, ti));
                    }
                if (nx < ny && nx < nz) { t = nx; nx += dx; x += sx; }
                else if (ny < nz) { t = ny; ny += dy; y += sy; }
                else { t = nz; nz += dz; z += sz; }
                if (float.IsPositiveInfinity(t)) break;
            }
            return hits;
        }
    }
    private static void Bary(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out float u, out float v, out float w)
    {
        Vector3 v0 = b - a, v1 = c - a, v2 = p - a;
        float d00 = Vector3.Dot(v0, v0), d01 = Vector3.Dot(v0, v1), d11 = Vector3.Dot(v1, v1);
        float d20 = Vector3.Dot(v2, v0), d21 = Vector3.Dot(v2, v1);
        float den = d00 * d11 - d01 * d01;
        v = den != 0f ? (d11 * d20 - d01 * d21) / den : 0f;
        w = den != 0f ? (d00 * d21 - d01 * d20) / den : 0f;
        u = 1f - v - w;
    }
}
