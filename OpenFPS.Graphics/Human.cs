using System.IO.Compression;
using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// A person's body from MakeHuman's base mesh and targets (stage 7, docs/GRAPHICS.md): the mesh moved by the targets a
/// build weights, the skeleton found in it, stood with arms down, and fitted to a height and a mass. The data is
/// MakeHuman's (CC0), baked by tools/people/bake.py; the weighting here is written from MakeHuman's description of its
/// macro sliders, not from its code.
/// </summary>
public sealed class Human
{
    /// <summary>The surfaces a body is drawn in, as <see cref="Materials"/> indexes them.</summary>
    public enum Surface : byte { Skin, Top, Bottoms, Shoes, Eyes }

    /// <summary>The materials of the <see cref="Surface"/>s, in order. Clothes are the body's own skin painted until
    /// step 3 dresses it; the eyes are brown, the commonest colour, until faces (step 6).</summary>
    public static readonly IReadOnlyList<string> Materials = new[] { "Skin", "Fabric", "Fabric", "Leather", "Leather" };

    /// <summary>
    /// A shape in MakeHuman's macro terms, each 0 to 1. <paramref name="Male"/> 0 is female; <paramref name="Age"/>
    /// 0.1875 is 11 years, 0.5 is 25 and 1 is 90; the rest are 0.5 at average. Then each part's girth beyond them,
    /// by MakeHuman's targets for it (<see cref="Parts"/>), 0 for none, less below 0.
    /// </summary>
    public readonly record struct Build(float Male, float Age, float Muscle, float Weight, float Height,
                                        float Waist = 0f, float Belly = 0f, float Arm = 0f, float Chest = 0f,
                                        float Hips = 0f, float Thigh = 0f, float Calf = 0f, float Neck = 0f)
    {
        /// <summary>The parts' girths in the order of <see cref="Parts"/>.</summary>
        public float[] Girths => new[] { Waist, Belly, Arm, Chest, Hips, Thigh, Calf, Neck };

        public Build WithGirths(float[] g)
            => this with { Waist = g[0], Belly = g[1], Arm = g[2], Chest = g[3], Hips = g[4], Thigh = g[5], Calf = g[6], Neck = g[7] };
    }

    /// <summary>
    /// The targets each of a build's girths moves, in order. The belly is MakeHuman's pregnant target, which pushes the
    /// front of the waist forward: it is what sets a waist's depth against its breadth. Limbs take MakeHuman's fat
    /// targets, which carry their bulk along the limb: its tape targets alone ballooned the thigh above a pinched knee
    /// and swelled the calf like a lifter's. The thigh takes both, since the fat target alone folds above the knee.
    /// </summary>
    public static readonly IReadOnlyList<string[]> Parts = new[]
    {
        new[] { "measure-waist-circ" }, new[] { "stomach-pregnant" },
        new[] { "l-upperarm-fat", "r-upperarm-fat", "l-lowerarm-fat", "r-lowerarm-fat" },
        new[] { "measure-bust-circ", "measure-underbust-circ" }, new[] { "measure-hips-circ", "buttocks-volume" },
        new[] { "l-upperleg-fat", "r-upperleg-fat", "measure-thigh-circ" }, new[] { "l-lowerleg-fat", "r-lowerleg-fat" }, new[] { "measure-neck-circ" },
    };

    /// <summary>
    /// The height of the waist NHANES tapes, at the top of the hip bone, as a share of standing height: ANSUR II's
    /// iliocristale height over stature, 0.604 in its 4,082 men and 0.611 in its 1,986 women (US Army, 2012).
    /// </summary>
    public static float WaistLevel(float male) => 0.611f + (0.604f - 0.611f) * male;

    /// <summary>MakeHuman's age slider for an age in years: 11 at 0.1875, 25 at 0.5, 90 at 1, straight between.</summary>
    public static float AgeSlider(float years)
    {
        if (years <= 25f) return 0.1875f + (Math.Clamp(years, 11f, 25f) - 11f) / 14f * 0.3125f;
        return 0.5f + (Math.Min(years, 90f) - 25f) / 65f * 0.5f;
    }

    /// <summary>
    /// The density of a living body's outline, kg/L: tissue at about 1.03 (Siri's 495 / (fat % + 450) at the 28 to 40 %
    /// fat NHANES measured in US adults) less the air in the lungs at rest, some 2.5 L in 75.
    /// </summary>
    public const float DensityKgPerLitre = 1.0f;

    /// <summary>Where the mesh is now, metres, y up, feet on y = 0, facing +z.</summary>
    public Vector3[] Positions { get; }

    /// <summary>The skeleton's joints where the mesh puts them: each bone's head and tail.</summary>
    public Vector3[] Heads { get; }
    public Vector3[] Tails { get; }

    private Human(Vector3[] positions, Vector3[] heads, Vector3[] tails)
    {
        Positions = positions; Heads = heads; Tails = tails;
    }

    /// <summary>The body of <paramref name="build"/>, as MakeHuman stands it, arms out at its A.</summary>
    public static Human Of(Build build)
    {
        var d = Data.Value;
        var p = (Vector3[])d.Base.Clone();
        foreach (var (target, weight) in Weights(build))
        {
            if (weight <= 0f || !d.Targets.TryGetValue(target, out var t)) continue;
            for (int i = 0; i < t.Vertices.Length; i++) p[t.Vertices[i]] += t.Offsets[i] * weight;
        }
        var heads = new Vector3[d.Bones.Length];
        var tails = new Vector3[d.Bones.Length];
        for (int b = 0; b < d.Bones.Length; b++)
        {
            heads[b] = Mean(p, d.Bones[b].Head);
            tails[b] = Mean(p, d.Bones[b].Tail);
        }
        float floor = float.MaxValue;
        foreach (int v in d.Drawn) floor = MathF.Min(floor, p[v].Y);
        var down = new Vector3(0f, floor, 0f);
        for (int i = 0; i < p.Length; i++) p[i] -= down;
        for (int b = 0; b < heads.Length; b++) { heads[b] -= down; tails[b] -= down; }
        return new Human(p, heads, tails);
    }

    /// <summary>
    /// The targets <paramref name="b"/> weights and by how much. A universal target is one corner of the grid of
    /// gender, age, muscle and weight, and is weighted by how near the build is to it along each; a height target
    /// by that and by the height slider's distance from average; a race target by gender, age and an even share of
    /// the three, as MakeHuman's default body is.
    /// </summary>
    internal static IEnumerable<(string Target, float Weight)> Weights(Build b)
    {
        var genders = new[] { ("female", 1f - b.Male), ("male", b.Male) };
        var ages = b.Age < 0.5f
            ? new[] { ("child", (0.5f - Math.Max(b.Age, 0.1875f)) / 0.3125f), ("young", 1f - (0.5f - Math.Max(b.Age, 0.1875f)) / 0.3125f) }
            : new[] { ("young", (1f - b.Age) / 0.5f), ("old", 1f - (1f - b.Age) / 0.5f) };
        var muscles = Three(b.Muscle, "minmuscle", "averagemuscle", "maxmuscle");
        var weights = Three(b.Weight, "minweight", "averageweight", "maxweight");
        var heights = b.Height < 0.5f ? ("minheight", (0.5f - b.Height) * 2f) : ("maxheight", (b.Height - 0.5f) * 2f);
        foreach (var (g, gw) in genders)
            foreach (var (a, aw) in ages)
            {
                foreach (var race in new[] { "african", "asian", "caucasian" })
                    yield return ($"{race}-{g}-{a}", gw * aw / 3f);
                foreach (var (m, mw) in muscles)
                    foreach (var (w, ww) in weights)
                    {
                        float corner = gw * aw * mw * ww;
                        yield return ($"universal-{g}-{a}-{m}-{w}", corner);
                        yield return ($"{g}-{a}-{m}-{w}-{heights.Item1}", corner * heights.Item2);
                    }
            }
        var girths = b.Girths;
        for (int part = 0; part < Parts.Count; part++)
            foreach (var name in Parts[part])
                yield return ($"{name}-{(girths[part] < 0f ? "decr" : "incr")}", MathF.Abs(girths[part]));
    }

    // A slider with an average in its middle: below it shared between min and average, above between average and max.
    private static (string, float)[] Three(float x, string min, string average, string max)
        => x < 0.5f
            ? new[] { (min, (0.5f - x) * 2f), (average, 1f - (0.5f - x) * 2f) }
            : new[] { (average, 1f - (x - 0.5f) * 2f), (max, (x - 0.5f) * 2f) };

    private static Vector3 Mean(Vector3[] p, int[] vertices)
    {
        var sum = Vector3.Zero;
        foreach (int v in vertices) sum += p[v];
        return vertices.Length > 0 ? sum / vertices.Length : Vector3.Zero;
    }

    /// <summary>Its height, m: the crown above the soles.</summary>
    public float Height
    {
        get
        {
            float top = float.MinValue;
            foreach (int v in Data.Value.Drawn) top = MathF.Max(top, Positions[v].Y);
            return top;
        }
    }

    /// <summary>
    /// The volume inside its skin, litres, by the divergence theorem over the skin's faces about its middle. The skin
    /// is open only at the eyes, whose holes are a few square centimetres; the eyes themselves fill them.
    /// </summary>
    public float Litres
    {
        get
        {
            var d = Data.Value;
            var mid = Vector3.Zero;
            foreach (int v in d.Drawn) mid += Positions[v];
            mid /= d.Drawn.Length;
            double six = 0;
            foreach (var q in d.Quads)
            {
                Vector3 a = Positions[q.A] - mid, b = Positions[q.B] - mid, c = Positions[q.C] - mid, e = Positions[q.D] - mid;
                six += Vector3.Dot(a, Vector3.Cross(b, c)) + Vector3.Dot(a, Vector3.Cross(c, e));
            }
            return (float)Math.Abs(six / 6.0 * 1000.0);
        }
    }

    /// <summary>
    /// The girth a tape around it would read, m: the skin of the bones named cut by the plane through
    /// <paramref name="point"/> square to <paramref name="normal"/>, and the length of the convex hull of the cut, as a
    /// tape spans the hollows it passes over.
    /// </summary>
    public float Girth(Vector3 point, Vector3 normal, params string[] bones)
    {
        normal = Vector3.Normalize(normal);
        var across = Vector3.Normalize(Vector3.Cross(normal, MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        var up = Vector3.Cross(normal, across);
        return Hull(Cut(point, normal, bones).Select(x => new Vector2(Vector3.Dot(x, across), Vector3.Dot(x, up))).ToList());
    }

    // Where the skin of the bones named crosses a plane, relative to a point on it.
    private List<Vector3> Cut(Vector3 point, Vector3 normal, string[] bones)
    {
        var d = Data.Value;
        var carried = new HashSet<int>(bones.Select(d.Named));
        var cut = new List<Vector3>();
        foreach (var q in d.Quads)
        {
            if (!carried.Contains(d.Heaviest[q.A]) || !carried.Contains(d.Heaviest[q.B])
                || !carried.Contains(d.Heaviest[q.C]) || !carried.Contains(d.Heaviest[q.D])) continue;
            Edge(q.A, q.B); Edge(q.B, q.C); Edge(q.C, q.D); Edge(q.D, q.A);
        }
        return cut;

        void Edge(int i, int j)
        {
            float a = Vector3.Dot(Positions[i] - point, normal), b = Vector3.Dot(Positions[j] - point, normal);
            if ((a < 0f) == (b < 0f)) return;
            cut.Add(Vector3.Lerp(Positions[i], Positions[j], a / (a - b)) - point);
        }
    }

    // The perimeter of the convex hull of points in a plane (Andrew's monotone chain).
    private static float Hull(List<Vector2> points)
    {
        if (points.Count < 3) return 0f;
        points.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        var hull = new Vector2[points.Count * 2];
        int k = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            int start = k;
            for (int n = 0; n < points.Count; n++)
            {
                var p = points[pass == 0 ? n : points.Count - 1 - n];
                while (k >= start + 2 && Cross(hull[k - 2], hull[k - 1], p) <= 0f) k--;
                hull[k++] = p;
            }
            k--;
        }
        float length = 0f;
        for (int i = 0; i < k; i++) length += Vector2.Distance(hull[i], hull[(i + 1) % k]);
        return length;

        static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
    }

    /// <summary>Its mass at <see cref="DensityKgPerLitre"/>, kg.</summary>
    public float Kilograms => Litres * DensityKgPerLitre;

    private static readonly string[] TrunkBones = { "pelvis", "spine_01", "spine_02", "spine_03", "clavicle_l", "clavicle_r" };

    /// <summary>Its waist as NHANES tapes it, m: level, round the trunk at <see cref="WaistLevel"/>.</summary>
    public float WaistGirth(float male) => Girth(Level(WaistLevel(male)), Vector3.UnitY, TrunkBones);

    /// <summary>The waist's depth there, front to back, m, as ANSUR's calipers read it.</summary>
    public float WaistDepth(float male)
    {
        var cut = Cut(Level(WaistLevel(male)), Vector3.UnitY, TrunkBones);
        return cut.Count == 0 ? 0f : cut.Max(x => x.Z) - cut.Min(x => x.Z);
    }

    // A point at a share of its height, on the middle line.
    private Vector3 Level(float share) => new(0f, share * Height, 0f);

    /// <summary>
    /// Its girths as ANSUR II tapes them, m: the chest at the nipples under the arms and the buttocks at their fullest,
    /// each level at that survey's mean height for it as a share of stature; the left thigh level just under the
    /// buttock's fold; the left calf level at its fullest; and the neck square to it below the jaw. The thigh is taken
    /// from its own crotch and the others along their bones rather than at a share of height, because where the skin
    /// is handed from one bone to the next a cut at a fixed height catches half a limb.
    /// </summary>
    public (float Chest, float Buttocks, float Thigh, float Calf, float Neck) Girths(float male)
    {
        var d = Data.Value;
        float Share(float woman, float man) => woman + (man - woman) * male;
        float chest = Girth(Level(Share(0.7194f, 0.7351f)), Vector3.UnitY, TrunkBones);
        float buttocks = Girth(Level(Share(0.5118f, 0.5054f)), Vector3.UnitY, "pelvis", "spine_01", "thigh_l", "thigh_r");
        // The calf is read from a fifth of the way down the shin, below the knee's own girth.
        float calf = 0f;
        Vector3 knee = Heads[d.Named("calf_l")], ankle = Heads[d.Named("foot_l")];
        for (int i = 4; i < 18; i++) calf = MathF.Max(calf, Girth(Vector3.Lerp(knee, ankle, i / 20f), Vector3.UnitY, "calf_l"));
        // The neck's skin goes to the head bone above halfway and to the shoulders at its foot: between, a cut is whole.
        Vector3 neckBase = Heads[d.Named("neck_01")], neckTop = Heads[d.Named("head")];
        float neck = new[] { 0.25f, 0.3f, 0.35f, 0.4f, 0.45f, 0.5f }.Max(t => Girth(Vector3.Lerp(neckBase, neckTop, t), neckTop - neckBase, "neck_01"));
        // The fold is a little under the crotch, the lowest point of the trunk's skin between the legs; there the left
        // leg is all the skin of the hip and thigh on its side.
        float crotch = d.Drawn.Where(v => MathF.Abs(Positions[v].X) < 0.01f && d.Heaviest[v] == d.Named("pelvis")).Min(v => Positions[v].Y);
        var fold = new Vector3(0f, crotch - 0.015f * Height, 0f);
        float thigh = Hull(Cut(fold, Vector3.UnitY, new[] { "pelvis", "thigh_l" }).Where(x => x.X > 0f).Select(x => new Vector2(x.X, x.Z)).ToList());
        return (chest, buttocks, thigh, calf, neck);
    }

    /// <summary>
    /// Its left upper arm's girth as NHANES tapes it, m: square to the arm, halfway from shoulder to elbow (NHANES
    /// marks halfway from the acromion to the olecranon, the bony points over those joints).
    /// </summary>
    public float ArmGirth
    {
        get
        {
            var d = Data.Value;
            Vector3 shoulder = Heads[d.Named("upperarm_l")], elbow = Heads[d.Named("lowerarm_l")];
            return Girth((shoulder + elbow) / 2f, elbow - shoulder, "upperarm_l");
        }
    }

    /// <summary>
    /// The build nearest the person, at average muscle, in two steps. First the height and weight sliders alone are
    /// fitted to the person's height and mass, as far as the weight slider reaches (about BMI 16 to 26): that sets how
    /// fat lies over the whole body, the face and back and feet included. Then, the weight slider held, the height
    /// slider and each part's girth are fitted: waist and upper arm to the person's, the rest to what ANSUR II measured
    /// on people of that sex, height and BMI (<see cref="Population.Girths"/>). Mass is not fitted the second time but
    /// follows from the girths, so the two surveys and MakeHuman's volume check one another.
    /// </summary>
    public static (Build Build, Human Body) Fit(Population.Person person)
    {
        float male = person.Male ? 1f : 0f, age = AgeSlider(person.Years);
        var whole = Newton(new[] { 0.5f, 0.5f }, new[] { 0f, 0f }, new[] { 1f, 1f },
                           at => new Build(male, age, 0.5f, at[1], at[0]),
                           h => new[] { h.Height, h.Kilograms }, new[] { person.Metres, person.Kilograms }, new[] { 0.003f, 0.3f });
        float weight = whole[1];
        var g = Population.Girths(person);
        var want = new[] { person.Metres, person.Waist, g.WaistDepth, person.Arm, g.Chest, g.Buttocks, g.Thigh, g.Calf, g.Neck };
        int n = want.Length;
        // A girth target past three times its own reach bulges.
        var low = Enumerable.Repeat(-1.5f, n).ToArray();
        var high = Enumerable.Repeat(3f, n).ToArray();
        low[0] = 0f; high[0] = 1f;
        // The waist goes further before it shows a ledge; the limbs' fat targets fold past twice their own reach.
        high[1] = 5f;
        high[3] = high[6] = high[7] = 2f;
        var start = new float[n];
        start[0] = whole[0];
        Build BuildOf(float[] at) => new Build(male, age, 0.5f, weight, at[0]).WithGirths(at[1..]);
        var x = Newton(start, low, high, BuildOf, h =>
        {
            var (chest, buttocks, thigh, calf, neck) = h.Girths(male);
            return new[] { h.Height, h.WaistGirth(male), h.WaistDepth(male), h.ArmGirth, chest, buttocks, thigh, calf, neck };
        }, want, new[] { 0.003f, 0.005f, 0.003f, 0.003f, 0.005f, 0.005f, 0.004f, 0.003f, 0.003f });
        var build = BuildOf(x);
        return (build, Of(build));
    }

    // Newton's method on the sliders x, each closing its own measure's gap, the slopes measured by moving each a little.
    // One that would pass its end is held there, its measure let go, and the rest solved again without them. The last
    // in order is held first: measures are listed from the one to give up last.
    private static float[] Newton(float[] x, float[] low, float[] high, Func<float[], Build> build, Func<Human, float[]> measure,
                                  float[] want, float[] close)
    {
        const float Step = 0.05f;
        int n = x.Length;
        var got = measure(Of(build(x)));
        for (int i = 0; i < 10; i++)
        {
            var gap = new float[n];
            for (int k = 0; k < n; k++) gap[k] = want[k] - got[k];
            if (Enumerable.Range(0, n).All(k => MathF.Abs(gap[k]) < close[k])) break;
            var slope = new float[n, n];
            for (int j = 0; j < n; j++)
            {
                var moved = (float[])x.Clone();
                moved[j] = x[j] + Step <= high[j] ? x[j] + Step : x[j] - Step;
                var m = measure(Of(build(moved)));
                for (int k = 0; k < n; k++) slope[k, j] = (m[k] - got[k]) / (moved[j] - x[j]);
            }
            var free = Enumerable.Range(0, n).ToList();
            var next = (float[])x.Clone();
            while (free.Count > 0)
            {
                var a = new float[free.Count, free.Count];
                var b = new float[free.Count];
                for (int r = 0; r < free.Count; r++)
                {
                    b[r] = gap[free[r]];
                    for (int c = 0; c < free.Count; c++) a[r, c] = slope[free[r], free[c]];
                    for (int j = 0; j < n; j++)
                        if (!free.Contains(j)) b[r] -= slope[free[r], j] * (next[j] - x[j]);
                }
                var step = Solve(a, b);
                if (step is null) break;
                int held = -1;
                for (int r = free.Count - 1; r >= 0 && held < 0; r--)
                {
                    float to = x[free[r]] + step[r];
                    if (to < low[free[r]] || to > high[free[r]]) { held = free[r]; next[held] = Math.Clamp(to, low[held], high[held]); }
                }
                if (held < 0)
                {
                    for (int r = 0; r < free.Count; r++) next[free[r]] = x[free[r]] + step[r];
                    break;
                }
                free.Remove(held);
            }
            if (Enumerable.Range(0, n).All(j => MathF.Abs(next[j] - x[j]) < 1e-4f)) break;
            x = next;
            got = measure(Of(build(x)));
        }
        return x;
    }

    // a x = b by Gaussian elimination with partial pivoting; null if a is singular.
    private static float[]? Solve(float[,] a, float[] b)
    {
        int n = b.Length;
        var m = new double[n, n + 1];
        for (int r = 0; r < n; r++) { for (int c = 0; c < n; c++) m[r, c] = a[r, c]; m[r, n] = b[r]; }
        for (int c = 0; c < n; c++)
        {
            int pivot = c;
            for (int r = c + 1; r < n; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[pivot, c])) pivot = r;
            if (Math.Abs(m[pivot, c]) < 1e-9) return null;
            for (int k = 0; k <= n; k++) (m[c, k], m[pivot, k]) = (m[pivot, k], m[c, k]);
            for (int r = 0; r < n; r++)
            {
                if (r == c) continue;
                double f = m[r, c] / m[c, c];
                for (int k = c; k <= n; k++) m[r, k] -= f * m[c, k];
            }
        }
        var x = new float[n];
        for (int r = 0; r < n; r++) x[r] = (float)(m[r, n] / m[r, r]);
        return x;
    }

    /// <summary>
    /// The body stood naturally: the arms brought down from MakeHuman's A to hang by the sides, each upper arm turned
    /// about its shoulder until its elbow clears the waist by the arm's own thickness there, so a heavy body's arms
    /// hang further out as a heavy person's do; the forearm then bent a little forward at the elbow, as a relaxed
    /// arm is. The skin follows the skeleton by MakeHuman's game-engine weights.
    /// </summary>
    public Vector3[] Standing()
    {
        var d = Data.Value;
        var pose = StandingPose();
        var skinned = new Vector3[Positions.Length];
        var weightSum = new float[Positions.Length];
        for (int b = 0; b < d.Bones.Length; b++)
            foreach (var (v, w) in d.Bones[b].Weights)
            {
                skinned[v] += Vector3.Transform(Positions[v], pose[b]) * w;
                weightSum[v] += w;
            }
        for (int v = 0; v < skinned.Length; v++)
            skinned[v] = weightSum[v] > 0f ? skinned[v] / weightSum[v] : Positions[v];
        return skinned;
    }

    /// <summary>
    /// The joint each BodyPose part turns about, in <c>PartId</c> order (hips, trunk, head, upper arms, forearms, thighs,
    /// shanks; left before right), as this body stands: the head of the part's first bone in the skeleton, which moves
    /// with the body's targets and, for the arms, with the stand. The walk turns each part about its own joint, not the
    /// ragdoll plan's, so the skin bends where the skin's hip and knee are.
    /// </summary>
    public Vector3[] PartJoints()
    {
        var d = Data.Value;
        var pose = StandingPose();
        var joints = new Vector3[PartJointBones.Length];
        for (int i = 0; i < joints.Length; i++)
        {
            int b = d.Named(PartJointBones[i]);
            joints[i] = Vector3.Transform(Heads[b], pose[b]);
        }
        return joints;
    }

    // The bone whose head is each part's joint, in PartId order: Hips, Trunk, Head, UpperArmL, UpperArmR, ForearmL,
    // ForearmR, ThighL, ThighR, ShankL, ShankR.
    private static readonly string[] PartJointBones =
    {
        "pelvis", "spine_01", "head", "upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r",
        "thigh_l", "thigh_r", "calf_l", "calf_r",
    };

    // Each bone's turn from MakeHuman's A to the natural stand: the arms only, the rest stays put.
    private Matrix4x4[] StandingPose()
    {
        var d = Data.Value;
        var pose = new Matrix4x4[d.Bones.Length];
        for (int b = 0; b < pose.Length; b++) pose[b] = Matrix4x4.Identity;
        foreach (int side in new[] { 1, -1 })
        {
            string s = side > 0 ? "_l" : "_r";
            int upper = d.Named("upperarm" + s), lower = d.Named("lowerarm" + s);
            Vector3 shoulder = Heads[upper], elbow = Heads[lower];
            // The angle the upper arm makes with straight down now, in the body's front plane, and the angle its
            // elbow should hang at to clear the waist.
            Vector3 arm = elbow - shoulder;
            float now = MathF.Atan2(MathF.Abs(arm.X), -arm.Y);
            float length = arm.Length();
            float clear = WaistHalfWidth(shoulder.Y - length) + ArmRadius(lower);
            float want = MathF.Asin(Math.Clamp((clear - MathF.Abs(shoulder.X)) / length, 0f, 0.7f));
            // The left arm (x > 0) comes down by turning about -z; the right about +z.
            var lowerUpper = About(shoulder, Quaternion.CreateFromAxisAngle(new Vector3(0f, 0f, side > 0 ? 1f : -1f), -(now - want)));
            Vector3 elbowNow = Vector3.Transform(elbow, lowerUpper);
            // A relaxed elbow bends some 15 degrees, the hand coming forward (+z), about the axis across the body.
            var bend = About(elbowNow, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -15f * MathF.PI / 180f));
            foreach (int b in d.Below(upper)) pose[b] = lowerUpper;
            foreach (int b in d.Below(lower)) pose[b] = lowerUpper * bend;
        }
        return pose;
    }

    // A rotation about a point.
    private static Matrix4x4 About(Vector3 point, Quaternion turn)
        => Matrix4x4.CreateTranslation(-point) * Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(point);

    // Half the body's width at a height, over the skin the spine and pelvis carry most of.
    private float WaistHalfWidth(float y)
    {
        var d = Data.Value;
        float half = 0f;
        foreach (int v in d.Trunk)
            if (MathF.Abs(Positions[v].Y - y) < 0.03f) half = MathF.Max(half, MathF.Abs(Positions[v].X));
        return half;
    }

    // How far the skin around a bone's head lies from it, on average: the limb's radius there.
    private float ArmRadius(int bone)
    {
        var d = Data.Value;
        Vector3 at = Heads[bone], along = Vector3.Normalize(Tails[bone] - at);
        float sum = 0f;
        int n = 0;
        foreach (var (v, w) in d.Bones[bone].Weights)
        {
            if (w < 0.5f) continue;
            var r = Positions[v] - at;
            float t = Vector3.Dot(r, along);
            if (t < 0f || t > 0.05f) continue;
            sum += (r - along * t).Length();
            n++;
        }
        return n > 0 ? sum / n : 0.04f;
    }

    /// <summary>
    /// <paramref name="positions"/> as a shape to draw: the skin's and eyes' quads as triangles, each its surface by the
    /// bone that carries most of it, and a normal at each vertex from the faces around it, smooth across the whole
    /// skin as skin is. With the same vertices' four bone indices and weights, one letter a bone and a weight, in the
    /// skeleton's bone order, for the GPU to skin with.
    /// </summary>
    public static (MeshAsset Shape, Vector3[] Normals, int[] BoneIndices, float[] BoneWeights) DrawnSkinned(Vector3[] positions)
    {
        var d = Data.Value;
        // Only the vertices the faces use, renumbered.
        var at = new int[positions.Length];
        Array.Fill(at, -1);
        var kept = new List<Vector3>(d.Drawn.Length);
        var skinIndex = new List<int>(d.Drawn.Length * 4);
        var skinWeight = new List<float>(d.Drawn.Length * 4);
        foreach (int v in d.Drawn)
        {
            at[v] = kept.Count;
            kept.Add(positions[v]);
            var weights = d.VertexWeights[v];
            for (int k = 0; k < 4; k++)
            {
                skinIndex.Add(k < weights.Length ? weights[k].Bone : 0);
                skinWeight.Add(k < weights.Length ? weights[k].Weight : 0f);
            }
        }
        // The points the surfaces' borders cut the skin's edges at: between the edge's ends, their weights blended.
        int baseCount = kept.Count;
        foreach (var c in d.Cuts)
        {
            kept.Add(Vector3.Lerp(positions[c.A], positions[c.B], c.T));
            var blend = new Dictionary<int, float>();
            foreach (var (bone, w) in d.VertexWeights[c.A]) blend[bone] = blend.GetValueOrDefault(bone) + w * (1f - c.T);
            foreach (var (bone, w) in d.VertexWeights[c.B]) blend[bone] = blend.GetValueOrDefault(bone) + w * c.T;
            var top = blend.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Take(4).ToArray();
            float total = top.Sum(x => x.Value);
            for (int k = 0; k < 4; k++)
            {
                skinIndex.Add(k < top.Length ? top[k].Key : 0);
                skinWeight.Add(k < top.Length && total > 0f ? top[k].Value / total : 0f);
            }
        }
        int At(int corner) => corner < positions.Length ? at[corner] : baseCount + corner - positions.Length;
        var indices = new int[d.Tris.Length];
        var surfaces = new byte[d.TriSurface.Length];
        var normals = new Vector3[kept.Count];
        for (int i = 0; i < d.TriSurface.Length; i++)
        {
            int a = At(d.Tris[i * 3]), b = At(d.Tris[i * 3 + 1]), c = At(d.Tris[i * 3 + 2]);
            indices[i * 3] = a; indices[i * 3 + 1] = b; indices[i * 3 + 2] = c;
            surfaces[i] = (byte)d.TriSurface[i];
            // Each face's normal, area-weighted, to its corners.
            var n = Vector3.Cross(kept[b] - kept[a], kept[c] - kept[a]);
            normals[a] += n; normals[b] += n; normals[c] += n;
        }
        for (int i = 0; i < normals.Length; i++)
            normals[i] = normals[i].LengthSquared() > 0f ? Vector3.Normalize(normals[i]) : Vector3.UnitY;
        return (new MeshAsset(kept.ToArray(), indices, surfaces, closed: true, convex: false), normals,
                skinIndex.ToArray(), skinWeight.ToArray());
    }

    /// <summary>Its triangles as a shape to draw, without the skin data: for a still picture of a shape.</summary>
    public static (MeshAsset Shape, Vector3[] Normals) Drawn(Vector3[] positions)
    {
        var (shape, normals, _, _) = DrawnSkinned(positions);
        return (shape, normals);
    }

    /// <summary>
    /// Spreads the hip's skin weights over more of the mesh: a vertex that has weight on a thigh and on the pelvis takes
    /// the mean of its neighbours' weights a few times over. MakeHuman's weights change from pelvis to thigh within a
    /// ring or two of quads, so a walking thigh that swings 30 degrees pulls the crotch and the buttock's edges to two
    /// and a half times their length (a long thin back leg on a heavy body); over a wider band the same turn is spread
    /// and the stretch falls. Only the hip band changes: every other vertex keeps its file weights.
    /// </summary>
    private static void SoftenHips((int Bone, float Weight)[][] weights, Quad[] quads, string[] names)
    {
        bool Hip(string n) => n is "pelvis" or "thigh_l" or "thigh_r";
        var neighbours = new HashSet<int>[weights.Length];
        foreach (var q in quads)
        {
            int[] c = { q.A, q.B, q.C, q.D };
            for (int i = 0; i < 4; i++)
                (neighbours[c[i]] ??= new()).UnionWith(new[] { c[(i + 1) % 4], c[(i + 3) % 4] });
        }
        var band = new bool[weights.Length];
        for (int v = 0; v < weights.Length; v++)
        {
            bool pelvis = false, thigh = false;
            foreach (var (b, _) in weights[v]) { if (names[b] == "pelvis") pelvis = true; else if (names[b].StartsWith("thigh_")) thigh = true; }
            band[v] = pelvis && thigh;
        }
        // Grow the band by the rings the blend is spread over.
        for (int ring = 0; ring < HipRings; ring++)
        {
            var next = (bool[])band.Clone();
            for (int v = 0; v < band.Length; v++)
                if (band[v] && neighbours[v] != null)
                    foreach (int n in neighbours[v])
                        if (weights[n].Length > 0 && weights[n].Any(w => Hip(names[w.Bone]))) next[n] = true;
            band = next;
        }
        for (int pass = 0; pass < HipPasses; pass++)
        {
            var now = new (int Bone, float Weight)[weights.Length][];
            for (int v = 0; v < weights.Length; v++)
            {
                if (!band[v] || neighbours[v] == null) { now[v] = weights[v]; continue; }
                var sum = new Dictionary<int, float>();
                foreach (var (b, w) in weights[v]) sum[b] = sum.GetValueOrDefault(b) + w * 0.5f;
                float share = 0.5f / neighbours[v].Count;
                foreach (int n in neighbours[v])
                    foreach (var (b, w) in weights[n]) sum[b] = sum.GetValueOrDefault(b) + w * share;
                var kept = sum.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Take(4).Select(x => (x.Key, x.Value)).ToArray();
                float total = kept.Sum(x => x.Item2);
                now[v] = kept.Select(x => (x.Item1, x.Item2 / total)).ToArray();
            }
            Array.Copy(now, weights, weights.Length);
        }
    }

    private const int HipRings = 6, HipPasses = 16;

    /// <summary>How many vertices and triangles a body is drawn with.</summary>
    public static (int Vertices, int Triangles) Size => (Data.Value.Drawn.Length + Data.Value.Cuts.Length, Data.Value.TriSurface.Length);

    /// <summary>
    /// Which BodyPlan part each skeleton bone's skin rides, in BodyPose's <c>PartId</c> order: Hips 0, Trunk 1,
    /// Head 2, UpperArmL 3, UpperArmR 4, ForearmL 5, ForearmR 6, ThighL 7, ThighR 8, ShankL 9, ShankR 10. The
    /// plan folds the hands into the forearms, the feet into the shanks and the neck and collarbones into the trunk,
    /// so their bones ride those parts. Every bone is listed once, so a bone a later bake adds fails the read rather
    /// than standing still.
    /// </summary>
    private static readonly (string Bone, int Part)[] BonePartTable =
    {
        ("Root", 0),       // the file's root, which carries no skin
        ("pelvis", 0),     // hips
        ("spine_01", 1),   // trunk
        ("spine_02", 1),   // trunk
        ("spine_03", 1),   // trunk
        ("neck_01", 1),    // the plan folds the neck into the trunk
        ("clavicle_l", 1), // collarbones stay with the trunk
        ("clavicle_r", 1),
        ("head", 2),       // head
        ("upperarm_l", 3), // upper arm left
        ("lowerarm_l", 5), // forearm left
        ("hand_l", 5),     // the plan folds the hand into the forearm
        ("upperarm_r", 4), // upper arm right
        ("lowerarm_r", 6), // forearm right
        ("hand_r", 6),
        ("thigh_l", 7),    // thigh left
        ("thigh_r", 8),    // thigh right
        ("calf_l", 9),     // shank left
        ("foot_l", 9),     // the plan folds the foot into the shank
        ("ball_l", 9),
        ("calf_r", 10),    // shank right
        ("foot_r", 10),
        ("ball_r", 10),
        ("index_01_l", 5), ("index_02_l", 5), ("index_03_l", 5),   // fingers ride their forearm
        ("middle_01_l", 5), ("middle_02_l", 5), ("middle_03_l", 5),
        ("pinky_01_l", 5), ("pinky_02_l", 5), ("pinky_03_l", 5),
        ("ring_01_l", 5), ("ring_02_l", 5), ("ring_03_l", 5),
        ("thumb_01_l", 5), ("thumb_02_l", 5), ("thumb_03_l", 5),
        ("index_01_r", 6), ("index_02_r", 6), ("index_03_r", 6),
        ("middle_01_r", 6), ("middle_02_r", 6), ("middle_03_r", 6),
        ("pinky_01_r", 6), ("pinky_02_r", 6), ("pinky_03_r", 6),
        ("ring_01_r", 6), ("ring_02_r", 6), ("ring_03_r", 6),
        ("thumb_01_r", 6), ("thumb_02_r", 6), ("thumb_03_r", 6),
    };

    /// <summary>The skeleton's bone count, and which BodyPose part (body plan order) each bone's skin rides.</summary>
    public static int BoneCount => Data.Value.Bones.Length;
    public static IReadOnlyList<int> BoneParts => Data.Value.BonePart;

    /// <summary>The name of skeleton bone <paramref name="bone"/> ("lowerarm_l", "calf_r"), for the wardrobe's cut.</summary>
    internal static string BoneName(int bone) => Data.Value.Bones[bone].Name;

    /// <summary>
    /// The body's skin as <paramref name="bones"/> move it, from the bind positions <paramref name="bind"/>: each
    /// vertex the weighted sum of its bones' transforms (linear blend skinning). A bone's matrix takes the bind
    /// position to where the pose puts it; one bone's worth of weights is that bone's rigid turn.
    /// </summary>
    public Vector3[] Skinned(Vector3[] bind, IReadOnlyList<Matrix4x4> bones)
    {
        var d = Data.Value;
        var moved = new Vector3[bind.Length];
        for (int v = 0; v < bind.Length; v++)
        {
            var sum = Vector3.Zero;
            foreach (var (b, w) in d.VertexWeights[v]) sum += Vector3.Transform(bind[v], bones[b]) * w;
            moved[v] = sum;
        }
        return moved;
    }

    internal readonly record struct Quad(int A, int B, int C, int D);

    /// <summary>A point on the edge from vertex <paramref name="A"/> to <paramref name="B"/>, <paramref name="T"/> of the way:
    /// where the weights of the two surfaces it parts are equal.</summary>
    internal readonly record struct BorderPoint(int A, int B, float T);
    internal sealed record Target(int[] Vertices, Vector3[] Offsets);
    internal sealed record Bone(string Name, int Parent, int[] Head, int[] Tail, (int Vertex, float Weight)[] Weights);

    /// <summary>The baked data, read once.</summary>
    internal sealed class Baked
    {
        public required Vector3[] Base;
        public required Quad[] Quads;
        public required Surface[] QuadSurface;
        /// <summary>The drawn triangles, three corners each, and the surface of each: the quads' halves, cut where a
        /// surface ends on a line through them (<see cref="BorderPoint"/>). A corner at or past <c>Base.Length</c> is
        /// <see cref="Cuts"/>[corner - Base.Length].</summary>
        public required int[] Tris;
        public required Surface[] TriSurface;
        /// <summary>The points the surfaces' borders cut the skin's edges at.</summary>
        public required BorderPoint[] Cuts;
        public required int[] Drawn;
        public required int[] Trunk;
        /// <summary>Each vertex's heaviest bone.</summary>
        public required int[] Heaviest;
        /// <summary>Each vertex's bones and weights, the four heaviest, summing to one.</summary>
        public required (int Bone, float Weight)[][] VertexWeights;
        /// <summary>Which BodyPose part each skeleton bone rides, in bone order.</summary>
        public required int[] BonePart;
        public required Dictionary<string, Target> Targets;
        public required Bone[] Bones;

        public int Named(string name) => Array.FindIndex(Bones, b => b.Name == name);

        // A bone and every bone it carries; the file lists parents before children.
        public IEnumerable<int> Below(int bone)
        {
            var under = new HashSet<int> { bone };
            for (int b = bone + 1; b < Bones.Length; b++)
                if (under.Contains(Bones[b].Parent)) under.Add(b);
            return under;
        }
    }

    internal static readonly Lazy<Baked> Data = new(Read, LazyThreadSafetyMode.ExecutionAndPublication);

    private static Baked Read()
    {
        using var packed = typeof(Human).Assembly.GetManifestResourceStream("People.bin.br")
            ?? throw new InvalidOperationException("People.bin.br is not in the assembly");
        using var stream = new BrotliStream(packed, CompressionMode.Decompress);
        using var r = new BinaryReader(stream);
        if (new string(r.ReadChars(4)) != "OFPP") throw new InvalidDataException("People.bin.br is not body data");
        if (r.ReadUInt32() != 1) throw new InvalidDataException("People.bin.br is of another version");

        var vertices = new Vector3[r.ReadUInt32()];
        for (int i = 0; i < vertices.Length; i++) vertices[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        var quads = new Quad[r.ReadUInt32()];
        var parts = new byte[quads.Length];
        for (int i = 0; i < quads.Length; i++)
        {
            quads[i] = new Quad(r.ReadUInt16(), r.ReadUInt16(), r.ReadUInt16(), r.ReadUInt16());
            parts[i] = r.ReadByte();
        }
        int count = (int)r.ReadUInt32();
        var targets = new Dictionary<string, Target>(count, StringComparer.Ordinal);
        for (int t = 0; t < count; t++)
        {
            string name = new(r.ReadChars(r.ReadByte()));
            int n = (int)r.ReadUInt32();
            var at = new int[n];
            for (int i = 0, v = 0; i < n; i++) at[i] = v += r.ReadUInt16();
            var x = new short[n]; var y = new short[n]; var z = new short[n];
            for (int i = 0; i < n; i++) x[i] = r.ReadInt16();
            for (int i = 0; i < n; i++) y[i] = r.ReadInt16();
            for (int i = 0; i < n; i++) z[i] = r.ReadInt16();
            var offsets = new Vector3[n];
            // Tenths of a millimetre.
            for (int i = 0; i < n; i++) offsets[i] = new Vector3(x[i], y[i], z[i]) * 1e-4f;
            targets[name] = new Target(at, offsets);
        }
        var bones = new Bone[r.ReadUInt32()];
        for (int b = 0; b < bones.Length; b++)
        {
            string name = new(r.ReadChars(r.ReadByte()));
            int parent = r.ReadInt16();
            int[] List() { var l = new int[r.ReadUInt16()]; for (int i = 0; i < l.Length; i++) l[i] = r.ReadUInt16(); return l; }
            var head = List();
            var tail = List();
            var weights = new (int, float)[r.ReadUInt32()];
            for (int i = 0; i < weights.Length; i++) weights[i] = (r.ReadUInt16(), r.ReadSingle());
            bones[b] = new Bone(name, parent, head, tail, weights);
        }

        var drawn = new SortedSet<int>();
        foreach (var q in quads) { drawn.Add(q.A); drawn.Add(q.B); drawn.Add(q.C); drawn.Add(q.D); }
        // Each vertex's bones, the four heaviest, summing to one (the bake writes no more; a file of another bake is
        // held to the same rule here), and its heaviest bone, which decides the surface it is drawn in and whether it
        // is the trunk's.
        var heaviest = new int[vertices.Length];
        var most = new float[vertices.Length];
        var skin = new List<(int Bone, float Weight)>[vertices.Length];
        Array.Fill(heaviest, -1);
        for (int b = 0; b < bones.Length; b++)
            foreach (var (v, w) in bones[b].Weights)
            {
                (skin[v] ??= new()).Add((b, w));
                if (w > most[v]) { most[v] = w; heaviest[v] = b; }
            }
        var vertexWeights = new (int Bone, float Weight)[vertices.Length][];
        for (int v = 0; v < vertices.Length; v++)
        {
            var weights = skin[v];
            if (weights == null) { vertexWeights[v] = Array.Empty<(int, float)>(); continue; }
            var kept = weights.OrderByDescending(w => w.Weight).Take(4).ToArray();
            float total = kept.Sum(w => w.Weight);
            for (int i = 0; i < kept.Length; i++) kept[i].Weight /= total;
            vertexWeights[v] = kept;
        }
        SoftenHips(vertexWeights, quads, bones.Select(b => b.Name).ToArray());
        // Every skeleton bone rides one of BodyPlan's eleven parts; the table in this file is the one place it is said.
        var bonePart = new int[bones.Length];
        Array.Fill(bonePart, -1);
        foreach (var (name, part) in BonePartTable)
        {
            int b = Array.FindIndex(bones, x => x.Name == name);
            if (b < 0) throw new InvalidDataException($"People.bin.br has no bone {name}");
            bonePart[b] = part;
        }
        for (int b = 0; b < bones.Length; b++)
            if (bonePart[b] < 0) throw new InvalidDataException($"People.bin.br's bone {bones[b].Name} rides no part");
        var surfaceOf = bones.Select(b => SurfaceOf(b.Name)).ToArray();
        var quadSurface = new Surface[quads.Length];
        for (int i = 0; i < quads.Length; i++)
        {
            if (parts[i] == 1) { quadSurface[i] = Surface.Eyes; continue; }
            // The surface most of its corners are carried in; a tie goes to the clothes, which cover more.
            var votes = new int[5];
            foreach (int v in new[] { quads[i].A, quads[i].B, quads[i].C, quads[i].D })
                votes[(int)(heaviest[v] >= 0 ? surfaceOf[heaviest[v]] : Surface.Skin)]++;
            int best = 0;
            for (int s = 1; s < votes.Length; s++) if (votes[s] >= votes[best]) best = s;
            quadSurface[i] = (Surface)best;
        }
        var (tris, triSurface, cuts) = SplitAtBorders(quads, parts, vertexWeights, surfaceOf, vertices.Length);
        var trunk = drawn.Where(v => heaviest[v] >= 0 && bones[heaviest[v]].Name is "pelvis" or "spine_01" or "spine_02" or "spine_03"
                                     ).ToArray();
        return new Baked
        {
            Base = vertices, Quads = quads, QuadSurface = quadSurface, Tris = tris, TriSurface = triSurface, Cuts = cuts, Drawn = drawn.ToArray(), Trunk = trunk, Heaviest = heaviest,
            VertexWeights = vertexWeights, BonePart = bonePart, Targets = targets, Bones = bones,
        };
    }

    /// <summary>
    /// The quads as triangles, with each border between two surfaces cut as a line instead of following the triangles.
    /// A vertex belongs to the surface its bone weights give most to; a border is where two surfaces' shares are equal,
    /// which the weights (smooth over the skin, as a body bends there) carry along the neck, the sleeves and the waist as
    /// one smooth line. A triangle whose corners are of two surfaces is cut by it into a triangle and a quad; one of
    /// three, into three corners and a middle. The cut is made once on each edge, so both triangles at it use the same
    /// point and the skin stays closed. Eyes are their own quads and are never cut. The number of surfaces, and so the
    /// draws, is the same; a few hundred triangles are added.
    /// </summary>
    private static (int[] Tris, Surface[] TriSurface, BorderPoint[] Cuts) SplitAtBorders(
        Quad[] quads, byte[] parts, (int Bone, float Weight)[][] weights, Surface[] surfaceOf, int vertexCount)
    {
        const int Surfaces = 4;   // skin, top, bottoms, shoes: the eyes are not cut
        var share = new float[vertexCount][];
        var owner = new Surface[vertexCount];
        for (int v = 0; v < vertexCount; v++)
        {
            var m = share[v] = new float[Surfaces];
            foreach (var (b, w) in weights[v])
                if ((int)surfaceOf[b] < Surfaces) m[(int)surfaceOf[b]] += w;
            int best = 0;
            // A tie goes to the clothes, which cover more.
            for (int k = 1; k < Surfaces; k++) if (m[k] >= m[best]) best = k;
            owner[v] = weights[v].Length == 0 ? Surface.Skin : (Surface)best;
        }
        var cuts = new List<BorderPoint>();
        var cutAt = new Dictionary<(int, int), int>();
        int Point(int a, int b)
        {
            var key = a < b ? (a, b) : (b, a);
            if (cutAt.TryGetValue(key, out int made)) return vertexCount + made;
            var (lo, hi) = key;
            int sa = (int)owner[lo], sb = (int)owner[hi];
            float fa = share[lo][sa] - share[lo][sb], fb = share[hi][sa] - share[hi][sb];
            float t = fa - fb > 1e-6f ? Math.Clamp(fa / (fa - fb), 0f, 1f) : 0.5f;
            cuts.Add(new BorderPoint(lo, hi, t));
            cutAt[key] = cuts.Count - 1;
            return vertexCount + cuts.Count - 1;
        }
        var tris = new List<int>(quads.Length * 6 + 3000);
        var surfaces = new List<Surface>(quads.Length * 2 + 1000);
        void Emit(int a, int b, int c, Surface s) { tris.Add(a); tris.Add(b); tris.Add(c); surfaces.Add(s); }
        void Triangle(int a, int b, int c, bool eyes)
        {
            if (eyes) { Emit(a, b, c, Surface.Eyes); return; }
            Surface sa = owner[a], sb = owner[b], sc = owner[c];
            if (sa == sb && sb == sc) { Emit(a, b, c, sa); return; }
            if (sa != sb && sb != sc && sa != sc)
            {
                int ab = Point(a, b), bc = Point(b, c), ca = Point(c, a);
                Emit(a, ab, ca, sa); Emit(b, bc, ab, sb); Emit(c, ca, bc, sc);
                // The middle belongs to the surface with most weight over the three corners.
                var mid = new float[Surfaces];
                foreach (int v in new[] { a, b, c })
                    for (int k = 0; k < Surfaces; k++) mid[k] += share[v][k];
                int best = 0;
                for (int k = 1; k < Surfaces; k++) if (mid[k] >= mid[best]) best = k;
                Emit(ab, bc, ca, (Surface)best);
                return;
            }
            // Two surfaces: rotate so that the lone corner x comes first, keeping the turn of the corners.
            int x, y, z;
            if (sa != sb && sa != sc) (x, y, z) = (a, b, c);
            else if (sb != sa && sb != sc) (x, y, z) = (b, c, a);
            else (x, y, z) = (c, a, b);
            int xy = Point(x, y), zx = Point(z, x);
            Emit(x, xy, zx, owner[x]);
            Emit(xy, y, z, owner[y]);
            Emit(xy, z, zx, owner[y]);
        }
        for (int i = 0; i < quads.Length; i++)
        {
            var q = quads[i];
            bool eyes = parts[i] == 1;
            Triangle(q.A, q.B, q.C, eyes);
            Triangle(q.A, q.C, q.D, eyes);
        }
        return (tris.ToArray(), surfaces.ToArray(), cuts.ToArray());
    }

    // What a bone's skin is drawn as until clothes (step 3): a short-sleeved top over the trunk and upper arms, long
    // bottoms over the hips and legs, shoes on the feet, and skin at the head, neck, forearms and hands.
    internal static Surface SurfaceOf(string bone)
    {
        string b = bone.EndsWith("_l") || bone.EndsWith("_r") ? bone[..^2] : bone;
        return b switch
        {
            "spine_01" or "spine_02" or "spine_03" or "clavicle" or "upperarm" => Surface.Top,
            "Root" or "pelvis" or "thigh" or "calf" => Surface.Bottoms,
            "foot" or "ball" => Surface.Shoes,
            _ => Surface.Skin,
        };
    }
}
