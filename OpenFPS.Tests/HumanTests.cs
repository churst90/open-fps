using System.Numerics;
using OpenFPS.Graphics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// People's bodies (docs/GRAPHICS.md, stage 7 step 1): MakeHuman's mesh shaped to a height and a mass drawn from the
/// measured population, stood with arms down, feet on the ground and facing +z.
/// </summary>
public class HumanTests(ITestOutputHelper output)
{
    [Fact]
    public void The_baked_data_reads_whole()
    {
        var d = Human.Data.Value;
        Assert.Equal(53, d.Bones.Length);
        Assert.Equal(212, d.Targets.Count);
        Assert.Equal(-1, d.Bones[0].Parent);
        for (int b = 1; b < d.Bones.Length; b++) Assert.InRange(d.Bones[b].Parent, 0, b - 1);
        // Every vertex drawn is carried by the skeleton.
        var carried = new HashSet<int>(d.Bones.SelectMany(b => b.Weights.Select(w => w.Vertex)));
        Assert.All(d.Drawn, v => Assert.Contains(v, carried));
        output.WriteLine($"{Human.Size.Vertices} vertices, {Human.Size.Triangles} triangles");
    }

    [Fact]
    public void The_skin_is_closed_so_its_volume_is_a_mass()
    {
        // The volume about two different points agrees only if the skin closes; the eyes' holes are the leak.
        var body = Human.Of(new Human.Build(0.5f, 0.5f, 0.5f, 0.5f, 0.5f));
        float about = body.Litres;
        var moved = Human.Of(new Human.Build(0.5f, 0.5f, 0.5f, 0.5f, 0.5f));
        for (int i = 0; i < moved.Positions.Length; i++) moved.Positions[i] += new Vector3(3f, 7f, -5f);
        output.WriteLine($"average body {body.Height:F3} m, {about:F1} L");
        Assert.InRange(MathF.Abs(moved.Litres - about), 0f, 0.01f * about);
    }

    [Fact]
    public void A_body_stands_on_its_feet_facing_forward_with_its_left_at_plus_x()
    {
        var body = Human.Of(new Human.Build(0f, 0.5f, 0.5f, 0.5f, 0.5f));
        var d = Human.Data.Value;
        Assert.InRange(d.Drawn.Min(v => body.Positions[v].Y), -1e-6f, 1e-6f);
        Vector3 Joint(string name) => body.Heads[d.Named(name)];
        Assert.True(Joint("upperarm_l").X > 0.1f, "the left shoulder is at +x");
        Assert.True(Joint("upperarm_r").X < -0.1f, "the right shoulder is at -x");
        // The toes are ahead of the ankles.
        Assert.True(Joint("ball_l").Z > Joint("foot_l").Z + 0.05f);
        Assert.True(Joint("head").Y > 1.4f);
    }

    [Theory]
    [InlineData(false, 25f, 1.628f, 75.0f, 0.889f, 0.306f)]   // women's medians, 20 to 29
    [InlineData(true, 35f, 1.767f, 90.2f, 0.999f, 0.352f)]    // men's, 30 to 39
    [InlineData(false, 45f, 1.51f, 45f, 0.75f, 0.255f)]       // a small, light woman
    [InlineData(true, 50f, 1.88f, 145f, 1.35f, 0.43f)]        // a tall man, BMI 41, at the 95th percentiles
    [InlineData(false, 75f, 1.58f, 105f, 1.24f, 0.41f)]       // an older woman, BMI 42
    [InlineData(true, 22f, 1.75f, 57f, 0.73f, 0.265f)]        // a thin young man, BMI 18.6
    public void A_body_is_fitted_to_its_height_and_girths_and_weighs_what_they_make(bool male, float years, float metres,
                                                                                     float kilograms, float waist, float arm)
    {
        var (build, body) = Human.Fit(new Population.Person(male, years, metres, kilograms, waist, arm));
        output.WriteLine($"{(male ? "man" : "woman")} {years}: wanted {metres:F3} m {kilograms:F1} kg waist {waist:F3} arm {arm:F3}, "
                         + $"got {body.Height:F3} m {body.Kilograms:F1} kg waist {body.WaistGirth(build.Male):F3} arm {body.ArmGirth:F3} "
                         + $"by {build}");
        Assert.InRange(body.Height, metres - 0.01f, metres + 0.01f);
        // Mass is not fitted but follows from the girths: within a tenth, the surveys and the mesh agree.
        Assert.InRange(body.Kilograms, kilograms * 0.9f, kilograms * 1.1f);
        Assert.InRange(body.WaistGirth(build.Male), waist - 0.02f, waist + 0.02f);
        Assert.InRange(body.ArmGirth, arm - 0.01f, arm + 0.01f);
        var want = Population.Girths(new Population.Person(male, years, metres, kilograms, waist, arm));
        var got = body.Girths(build.Male);
        output.WriteLine($"  chest {got.Chest:F3}/{want.Chest:F3} buttocks {got.Buttocks:F3}/{want.Buttocks:F3} thigh {got.Thigh:F3}/{want.Thigh:F3} "
                         + $"calf {got.Calf:F3}/{want.Calf:F3} neck {got.Neck:F3}/{want.Neck:F3} depth {body.WaistDepth(build.Male):F3}/{want.WaistDepth:F3}");
        Assert.InRange(got.Chest, want.Chest - 0.02f, want.Chest + 0.02f);
        Assert.InRange(got.Buttocks, want.Buttocks - 0.02f, want.Buttocks + 0.02f);
        Assert.InRange(got.Thigh, want.Thigh - 0.02f, want.Thigh + 0.02f);
        Assert.InRange(got.Calf, want.Calf - 0.015f, want.Calf + 0.015f);
        Assert.InRange(got.Neck, want.Neck - 0.015f, want.Neck + 0.015f);
        // Past BMI 40 the belly cannot flatten enough, and the waist is kept over its depth: up to 6 cm deep.
        Assert.InRange(body.WaistDepth(build.Male), want.WaistDepth - 0.01f, want.WaistDepth + 0.06f);
    }

    [Fact]
    public void How_far_the_sliders_reach()
    {
        foreach (bool male in new[] { false, true })
            foreach (float w in new[] { 0f, 0.5f, 1f })
                foreach (float h in new[] { 0f, 0.5f, 1f })
                {
                    var b = Human.Of(new Human.Build(male ? 1f : 0f, 0.5f, 0.5f, w, h));
                    var d = Human.Data.Value;
                    var waist = b.Heads[d.Named("spine_01")];
                    float girth = b.Girth(waist, Vector3.UnitY, "pelvis", "spine_01", "spine_02", "spine_03");
                    var shoulder = b.Heads[d.Named("upperarm_l")];
                    var elbow = b.Heads[d.Named("lowerarm_l")];
                    float arm = b.Girth((shoulder + elbow) / 2f, elbow - shoulder, "upperarm_l");
                    output.WriteLine($"{(male ? "man" : "woman")} weight {w} height {h}: {b.Height:F3} m {b.Kilograms:F1} kg "
                                     + $"BMI {b.Kilograms / (b.Height * b.Height):F1}, waist at {waist.Y / b.Height:F3} of height "
                                     + $"{girth * 100f:F1} cm, arm {arm * 100f:F1} cm");
                }
    }

    [Fact]
    public void Standing_brings_the_arms_down_to_hang_by_the_sides()
    {
        foreach (var weight in new[] { 0.2f, 0.5f, 1f })
        {
            var body = Human.Of(new Human.Build(1f, 0.5f, 0.5f, weight, 0.5f));
            var d = Human.Data.Value;
            var stood = body.Standing();
            int hand = d.Named("hand_l"), shoulder = d.Named("upperarm_l");
            // The hand's skin, where it was and where it is.
            var handSkin = d.Bones[hand].Weights.Where(w => w.Weight > 0.9f).Select(w => w.Vertex).ToArray();
            Vector3 Mean(Vector3[] p) => handSkin.Aggregate(Vector3.Zero, (s, v) => s + p[v]) / handSkin.Length;
            Vector3 was = Mean(body.Positions), now = Mean(stood), top = body.Heads[shoulder];
            float angle(Vector3 h) => MathF.Atan2(h.X - top.X, top.Y - h.Y) * 180f / MathF.PI;
            output.WriteLine($"weight {weight}: hand {angle(was):F0} degrees out from the shoulder, now {angle(now):F0}; at y {now.Y:F2}");
            Assert.InRange(angle(now), -5f, 25f);
            Assert.True(angle(now) < angle(was) - 15f);
            // Nothing of the arm is drawn inside the trunk at the hand's height: the hand is beside the hip.
            Assert.InRange(now.Y / body.Height, 0.45f, 0.58f);
        }
    }

    [Fact]
    public void Every_drawn_vertex_is_carried_by_at_most_four_bones_that_sum_to_one()
    {
        var d = Human.Data.Value;
        foreach (int v in d.Drawn)
        {
            var weights = d.VertexWeights[v];
            Assert.InRange(weights.Length, 1, 4);
            float sum = weights.Sum(w => w.Weight);
            Assert.InRange(sum, 1f - 1e-4f, 1f + 1e-4f);
            Assert.All(weights, w => Assert.True(w.Weight > 0f));
        }
    }

    [Fact]
    public void A_fitted_bodys_knee_and_hip_joints_lie_inside_its_skin()
    {
        var d = Human.Data.Value;
        var people = new[]
        {
            new Population.Person(true, 30f, 1.75f, 70f, 0.85f, 0.32f),
            new Population.Person(false, 45f, 1.62f, 95f, 1.02f, 0.36f),
            new Population.Person(true, 60f, 1.90f, 110f, 1.05f, 0.34f),
        };
        foreach (var person in people)
        {
            var (_, body) = Human.Fit(person);
            foreach (string joint in new[] { "calf_l", "calf_r", "thigh_l", "thigh_r", "pelvis" })
            {
                Vector3 at = body.Heads[d.Named(joint)];
                float nearest = NearestSkin(body, at, out int bone);
                Assert.True(InsideSkin(body, at), $"{joint} at {at} is inside the skin of {person.Metres} m");
                Assert.InRange(nearest, 0f, 0.15f);
                string carried = d.Bones[bone].Name;
                Assert.True(carried is "thigh_l" or "thigh_r" or "calf_l" or "calf_r" or "pelvis",
                            $"{joint}'s nearest skin is carried by {carried}");
            }
        }
    }

    [Fact]
    public void Joint_heights_are_the_published_fractions_of_height_at_any_height()
    {
        // The fractions the ragdoll's body plan is built on (Drillis and Contini 1966 in Winter 2009, figure 4.1): hip
        // 0.530, knee 0.285, ankle 0.039. A fitted skeleton's joints follow the targets, so the legs' must stay within
        // two per cent of height of these, at a small and a tall body alike. (The shoulder is left out: the skeleton's
        // arm bone starts at the joint inside the shoulder, 2.8 per cent of height under Winter's shoulder height.) (Comparing two bodies' joint
        // heights to each other is no test: MakeHuman's height target changes the proportions as a real range of
        // people's differ, so a knee's ratio between 1.6 and 1.9 m is 1.12 against the body's 1.19.)
        var d = Human.Data.Value;
        var people = new[]
        {
            new Population.Person(true, 30f, 1.60f, 58f, 0.80f, 0.30f),
            new Population.Person(true, 30f, 1.90f, 82f, 0.95f, 0.36f),
            new Population.Person(false, 40f, 1.55f, 60f, 0.82f, 0.28f),
        };
        foreach (var person in people)
        {
            var body = Human.Fit(person).Body;
            foreach (var (joint, fraction) in new[] { ("thigh_l", 0.530f), ("calf_l", 0.285f), ("foot_l", 0.039f) })
            {
                float at = body.Heads[d.Named(joint)].Y / body.Height;
                output.WriteLine($"{body.Height:F3} m: {joint} at {at:F4} of height, the plan's {fraction:F3}");
                Assert.InRange(at, fraction - 0.02f, fraction + 0.02f);
            }
        }
    }

    // Whether a point is inside the closed skin, by the parity of a ray along +x through it.
    private static bool InsideSkin(Human body, Vector3 at)
    {
        var d = Human.Data.Value;
        int crossings = 0;
        foreach (var q in d.Quads)
        {
            if (Hits(at, body.Positions[q.A], body.Positions[q.B], body.Positions[q.C])) crossings++;
            if (Hits(at, body.Positions[q.A], body.Positions[q.C], body.Positions[q.D])) crossings++;
        }
        return (crossings & 1) == 1;

        // Möller-Trumbore, ray +x.
        static bool Hits(Vector3 origin, Vector3 a, Vector3 b, Vector3 c)
        {
            var e1 = b - a; var e2 = c - a;
            var p = Vector3.Cross(Vector3.UnitX, e2);
            float det = Vector3.Dot(e1, p);
            if (MathF.Abs(det) < 1e-12f) return false;
            float inv = 1f / det;
            var s = origin - a;
            float u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f) return false;
            var q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(Vector3.UnitX, q) * inv;
            if (v < 0f || u + v > 1f) return false;
            return Vector3.Dot(e2, q) * inv > 1e-6f;
        }
    }

    // How far the nearest skin face is, and the bone most of its corners are carried by.
    private static float NearestSkin(Human body, Vector3 at, out int bone)
    {
        var d = Human.Data.Value;
        float best = float.MaxValue;
        bone = 0;
        foreach (var q in d.Quads)
        {
            foreach (var (a, b, c) in new[] { (q.A, q.B, q.C), (q.A, q.C, q.D) })
            {
                float distance = DistanceToTriangle(at, body.Positions[a], body.Positions[b], body.Positions[c]);
                if (distance >= best) continue;
                best = distance;
                var votes = new Dictionary<int, int>();
                foreach (int v in new[] { a, b, c })
                {
                    votes[d.Heaviest[v]] = votes.GetValueOrDefault(d.Heaviest[v]) + 1;
                }
                bone = votes.MaxBy(p => p.Value).Key;
            }
        }
        return best;
    }

    private static float DistanceToTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        // Closest point on a triangle (Ericson, Real-Time Collision Detection, 5.1.5), then its distance.
        var ab = b - a; var ac = c - a; var ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f) return Vector3.Distance(p, a);
        var bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) return Vector3.Distance(p, b);
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f) return Vector3.Distance(p, a + ab * (d1 / (d1 - d3)));
        var cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) return Vector3.Distance(p, c);
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f) return Vector3.Distance(p, a + ac * (d2 / (d2 - d6)));
        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return Vector3.Distance(p, b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6))));
        var closest = a + ab * (vb / (va + vb + vc)) + ac * (vc / (va + vb + vc));
        return Vector3.Distance(p, closest);
    }

    [Fact]
    public void A_drawn_body_has_its_surfaces_and_smooth_normals()
    {
        var body = Human.Of(new Human.Build(0f, 0.5f, 0.5f, 0.5f, 0.5f));
        var (shape, normals) = Human.Drawn(body.Standing());
        Assert.Equal(shape.Vertices.Length, normals.Length);
        var count = new int[Human.Materials.Count];
        foreach (byte s in shape.TriangleSurface) count[s]++;
        output.WriteLine(string.Join(", ", Enum.GetNames<Human.Surface>().Select((n, i) => $"{n} {count[i]}")));
        Assert.All(count, c => Assert.True(c > 100));
        // Normals point out: on the front of the chest, forward.
        int chest = Enumerable.Range(0, shape.Vertices.Length)
            .Where(v => MathF.Abs(shape.Vertices[v].X) < 0.02f && shape.Vertices[v].Y is > 1.2f and < 1.3f)
            .MaxBy(v => shape.Vertices[v].Z);
        Assert.True(normals[chest].Z > 0.8f);
    }

    [Fact]
    public void A_crowd_is_the_us_adult_population()
    {
        const int People = 20_000;
        var all = Enumerable.Range(1, People).Select(Population.Of).ToArray();
        double men = all.Count(p => p.Male) / (double)People;
        // 124.0 million men of 253.3 million adults (Census, 2023).
        Assert.InRange(men, 0.49 - 0.015, 0.49 + 0.015);
        var women = all.Where(p => !p.Male && p.Years < 30).Select(p => p.Metres).OrderBy(x => x).ToArray();
        float median = women[women.Length / 2];
        Assert.InRange(median, 1.618f, 1.638f);
        var bmi = all.Where(p => p.Male && p.Years is >= 40 and < 50).Select(p => p.BodyMassIndex).OrderBy(x => x).ToArray();
        Assert.InRange(bmi[bmi.Length / 2], 28.5f, 29.7f);
        Assert.All(all, p => Assert.InRange(p.Years, 20f, Population.Oldest));
        Assert.Equal(Population.Of(77), Population.Of(77));
    }

    [Fact]
    public void Anyone_the_crowd_draws_is_fitted()
    {
        // Thirty as they come, then the five thinnest and five heaviest by BMI of the first 2,000, past the 99.7th
        // percentile: there MakeHuman's targets run out, and at BMI 50 a waist is drawn 9 cm small and an arm 4 cm.
        var drawn = Enumerable.Range(1, 2_000).Select(Population.Of).OrderBy(p => p.BodyMassIndex).ToArray();
        var people = Enumerable.Range(1, 30).Select(Population.Of).Select(p => (p, Slack: 1f))
            .Concat(drawn.Take(5).Concat(drawn.TakeLast(5)).Select(p => (p, Slack: 3.5f)));
        foreach (var (person, slack) in people)
        {
            var (build, body) = Human.Fit(person);
            output.WriteLine($"{person} -> {body.Height:F3} m {body.Kilograms:F1} kg waist {body.WaistGirth(build.Male):F3} arm {body.ArmGirth:F3}");
            Assert.InRange(body.Height, person.Metres - 0.01f, person.Metres + 0.01f);
            Assert.InRange(body.WaistGirth(build.Male), person.Waist - 0.03f * slack, person.Waist + 0.03f);
            Assert.InRange(body.ArmGirth, person.Arm - 0.015f * slack, person.Arm + 0.015f);
            Assert.InRange(body.Kilograms, person.Kilograms * 0.85f, person.Kilograms * 1.15f);
        }
    }
}

/// <summary>Pictures of bodies to look at, written only when OPENFPS_PEOPLE_SKETCH names a folder.</summary>
public class HumanSketches(ITestOutputHelper output)
{
    [Fact]
    public void Fitted_bodies_thin_to_heavy()
    {
        if (System.Environment.GetEnvironmentVariable("OPENFPS_PEOPLE_SKETCH") is not { Length: > 0 } dir) return;
        foreach (bool male in new[] { false, true })
        {
            var row = new List<(OpenFPS.Geometry.MeshAsset, Vector3[])>();
            // The 5th, 25th, 50th, 75th and 95th percentiles of BMI, waist and arm at 40 to 49, at median height.
            foreach (float u in new[] { 0.05f, 0.25f, 0.5f, 0.75f, 0.95f })
            {
                var person = male
                    ? new Population.Person(true, 45f, 1.765f, 0f, 0f, 0f)
                    : new Population.Person(false, 45f, 1.626f, 0f, 0f, 0f);
                person = person with
                {
                    Kilograms = Population.BmiAt(male, 2, u) * person.Metres * person.Metres,
                    Waist = Population.WaistAt(male, 2, u), Arm = Population.ArmAt(male, 2, u),
                };
                var (build, body) = Human.Fit(person);
                output.WriteLine($"{person} -> {body.Height:F2} m {body.Kilograms:F0} kg waist {body.WaistGirth(build.Male):F2} "
                                 + $"arm {body.ArmGirth:F3} by {build}");
                row.Add(Human.Drawn(body.Standing()));
            }
            BodySketch.Save(Path.Combine(dir, $"fitted-{(male ? "men" : "women")}.png"), row);
        }
    }
}
