using System.Diagnostics;
using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Graphics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

// The reduced people (docs/GRAPHICS.md, stage 9). No graphics card: the levels are arrays, and the picture's side
// of them is a later step. The levels are made once for the whole class (some seconds), then every test reads them.
public class PeopleLodTests(ITestOutputHelper output)
{
    // Bodies the build never saw, at phases it never saw: a flip or an error here is a rule failing, not a fit.
    private static readonly Population.Person[] HeldOut =
    {
        new(true, 35f, 1.767f, 90.2f, 0.999f, 0.352f),
        new(false, 60f, 1.65f, 70f, 0.9f, 0.3f),
        new(true, 28f, 1.95f, 100f, 0.95f, 0.33f),
        new(false, 19f, 1.55f, 40f, 0.66f, 0.22f),
    };
    private static readonly float?[] HeldOutPoses = { null, 0.1f, 0.37f, 0.62f, 0.88f };

    private static IReadOnlyList<PeopleLod.Level> Levels => PeopleLevels.Levels;

    [Fact]
    public void LevelsKeepBaseVerticesOnlyAndTheTriangleTargets()
    {
        var (vertices, triangles) = Human.Size;
        Assert.Equal(2, Levels.Count);
        int[] divisor = { 4, 16 };
        for (int i = 0; i < Levels.Count; i++)
        {
            var level = Levels[i];
            output.WriteLine($"level {level.Number}: {level.Vertices.Length} vertices, {level.Triangles} triangles");
            Assert.True(level.Triangles <= triangles / divisor[i], "reaches its target");
            Assert.True(level.Triangles >= triangles / divisor[i] * 0.97, "does not overshoot it");
            int previous = -1;
            foreach (int raw in level.Vertices)
            {
                Assert.True(raw > previous, "kept vertices are ascending raw indices, each once");
                previous = raw;
            }
            Assert.Equal(level.Triangles, level.Surfaces.Length);
            var used = new bool[level.Vertices.Length];
            for (int t = 0; t < level.Triangles; t++)
            {
                int a = level.Indices[t * 3], b = level.Indices[t * 3 + 1], c = level.Indices[t * 3 + 2];
                Assert.True(a != b && b != c && a != c, "no degenerate triangle");
                used[a] = used[b] = used[c] = true;
            }
            Assert.All(used, u => Assert.True(u, "every kept vertex is used"));
            Assert.Equal(level.Vertices.Length * 4, level.BoneIndices.Length);
            Assert.Equal(level.Vertices.Length * 4, level.BoneWeights.Length);
        }
        Assert.True(Levels[0].Vertices.Length < vertices);
        Assert.True(Levels[1].Triangles < Levels[0].Triangles);
    }

    [Fact]
    public void ABodyAtALevelIsItsOwnPositionsAndWeights()
    {
        var (_, body) = Human.Fit(HeldOut[0]);
        var positions = PeopleLevels.Posed(body, 0.37f);
        var (full, _, _, _) = Human.DrawnSkinned(positions);
        Assert.NotNull(full);
        foreach (var level in Levels)
        {
            var (shape, normals, bones, weights) = PeopleLod.DrawnSkinned(positions, level);
            Assert.Equal(level.Vertices.Length, shape.Vertices.Length);
            Assert.Equal(level.Vertices.Length, normals.Length);
            for (int i = 0; i < level.Vertices.Length; i++)
                Assert.Equal(positions[level.Vertices[i]], shape.Vertices[i]);
            Assert.Same(level.BoneIndices, bones);
            Assert.Same(level.BoneWeights, weights);
            Assert.All(normals, n => Assert.InRange(n.Length(), 0.99f, 1.01f));
        }
    }

    [Fact]
    public void NoTriangleFlipsOnBodiesAndPosesTheBuildNeverSaw()
    {
        var d = Human.Data.Value;
        var at = new int[d.Base.Length];
        Array.Fill(at, -1);
        for (int i = 0; i < d.Drawn.Length; i++) at[d.Drawn[i]] = i;
        foreach (var person in HeldOut)
        {
            var (_, body) = Human.Fit(person);
            foreach (var phase in HeldOutPoses)
            {
                var positions = PeopleLevels.Posed(body, phase);
                foreach (var level in Levels)
                {
                    var (shape, _) = PeopleLod.Drawn(positions, level);
                    int flips = 0;
                    for (int t = 0; t < level.Triangles; t++)
                    {
                        var before = SourceNormal(d, at, positions, level.Sources[t]);
                        var now = Vector3.Cross(shape.Vertices[level.Indices[t * 3 + 1]] - shape.Vertices[level.Indices[t * 3]],
                                                shape.Vertices[level.Indices[t * 3 + 2]] - shape.Vertices[level.Indices[t * 3]]);
                        if (before.LengthSquared() < 1e-14f || now.LengthSquared() == 0f) continue;
                        if (Vector3.Dot(Vector3.Normalize(before), Vector3.Normalize(now)) <= 0f) flips++;
                    }
                    Assert.True(flips == 0, $"{person.Metres} m {person.Kilograms} kg, phase {phase}, level {level.Number}: {flips} flipped");
                }
            }
        }
    }

    // The first or second triangle of a quad as the full skin draws it, by the level's source number.
    private static Vector3 SourceNormal(Human.Baked d, int[] at, Vector3[] p, int source)
    {
        var quad = d.Quads[source / 2];
        int x = quad.A, y = source % 2 == 0 ? quad.B : quad.C, z = source % 2 == 0 ? quad.C : quad.D;
        return Vector3.Cross(p[d.Drawn[at[y]]] - p[d.Drawn[at[x]]], p[d.Drawn[at[z]]] - p[d.Drawn[at[x]]]);
    }

    [Fact]
    public void SurfaceErrorOnUnseenBodiesStaysUnderTheLevelsFigure()
    {
        // Measured on the first build: largest 0.89 % and 2.3 % of height over the spread; asserted a little above.
        foreach (var level in Levels)
            output.WriteLine($"level {level.Number}: largest {level.ErrorPerHeight * 100:F2} % of height, mean {level.MeanErrorPerHeight * 100:F3} %");
        Assert.InRange(Levels[0].ErrorPerHeight, 0.004f, 0.0107f);
        Assert.InRange(Levels[1].ErrorPerHeight, 0.01f, 0.028f);
        var worst = new float[Levels.Count];
        foreach (var person in HeldOut)
        {
            var (_, body) = Human.Fit(person);
            foreach (var phase in HeldOutPoses)
            {
                var positions = PeopleLevels.Posed(body, phase);
                for (int i = 0; i < Levels.Count; i++)
                {
                    var (max, _, _) = PeopleLod.SurfaceDistance(Levels[i], positions);
                    worst[i] = MathF.Max(worst[i], max / person.Metres);
                }
            }
        }
        for (int i = 0; i < Levels.Count; i++)
        {
            output.WriteLine($"held-out largest, level {i + 1}: {worst[i] * 100:F2} % of height");
            Assert.True(worst[i] <= Levels[i].ErrorPerHeight * 1.2f, $"level {i + 1} held-out error {worst[i]}");
        }
    }

    [Fact]
    public void BiggerOnScreenNeverGivesACoarserLevel()
    {
        int last = 0;
        for (float metres = 0.5f; metres < 400f; metres *= 1.01f)
        {
            int level = PeopleLod.ChooseForScreen(Levels, 1.75f, metres, 60f, 1600);
            Assert.True(level >= last, $"at {metres} m the level fell from {last} to {level}");
            last = level;
        }
        Assert.Equal(Levels.Count, last);
        Assert.Equal(0, PeopleLod.ChooseForScreen(Levels, 1.75f, 2f, 60f, 1600));
        // A taller person at one distance is bigger on screen and never coarser; a bigger picture likewise.
        for (float metres = 5f; metres < 200f; metres *= 1.1f)
        {
            Assert.True(PeopleLod.ChooseForScreen(Levels, 1.9f, metres, 60f, 1600) <= PeopleLod.ChooseForScreen(Levels, 1.5f, metres, 60f, 1600));
            Assert.True(PeopleLod.ChooseForScreen(Levels, 1.75f, metres, 60f, 3200) <= PeopleLod.ChooseForScreen(Levels, 1.75f, metres, 60f, 1600));
        }
        // The shadow rule is the same rule on a texel.
        Assert.Equal(PeopleLod.Choose(Levels, 1.75f, 0.05f), PeopleLod.ChooseForShadow(Levels, 1.75f, 0.05f));
        Assert.True(PeopleLod.ChooseForShadow(Levels, 1.75f, 0.2f) >= PeopleLod.ChooseForShadow(Levels, 1.75f, 0.02f));
    }

    [Fact]
    public void ASwitchDistanceHasADeadBand()
    {
        // Walking out switches once per level, and a body jittering about a switch distance does not flicker.
        var switches = new List<(float Metres, int Level)>();
        int level = 0;
        for (float metres = 1f; metres < 200f; metres *= 1.002f)
        {
            int next = PeopleLod.ChooseForScreen(Levels, 1.75f, metres, 60f, 1600, level);
            if (next != level) switches.Add((metres, next));
            level = next;
        }
        Assert.Equal(Levels.Count, switches.Count);
        foreach (var (metres, to) in switches)
        {
            output.WriteLine($"1.75 m person, 2560x1600, 60 degrees: level {to} from {metres:F1} m");
            int current = to, changes = 0;
            for (int k = 0; k < 2000; k++)
            {
                float jitter = metres * (1f + 0.04f * MathF.Sin(k * 0.7f));
                int next = PeopleLod.ChooseForScreen(Levels, 1.75f, jitter, 60f, 1600, current);
                if (next != current) changes++;
                current = next;
            }
            Assert.True(changes <= 2, $"{changes} changes about {metres} m");
        }
        // Back in, the coarsest level is held a little past the distance it was taken at.
        var (m, _) = switches[^1];
        Assert.Equal(Levels.Count, PeopleLod.ChooseForScreen(Levels, 1.75f, m * 0.95f, 60f, 1600, Levels.Count));
        Assert.True(PeopleLod.ChooseForScreen(Levels, 1.75f, m * 0.95f, 60f, 1600, 0) < Levels.Count);
    }

    [Fact]
    public void TheBuildIsTheSameWhateverThreadMakesIt()
    {
        // A small spread keeps this quick; two builds on two threads at once must agree to the last index.
        var spread = PeopleLevels.Spread(1);
        PeopleLod.Level[] a = null!, b = null!;
        var first = new Thread(() => a = PeopleLod.Build(spread));
        var second = new Thread(() => b = PeopleLod.Build(spread));
        first.Start(); second.Start(); first.Join(); second.Join();
        for (int i = 0; i < a.Length; i++)
        {
            Assert.Equal(a[i].Vertices, b[i].Vertices);
            Assert.Equal(a[i].Indices, b[i].Indices);
            Assert.Equal(a[i].Surfaces, b[i].Surfaces);
            Assert.Equal(a[i].ErrorPerHeight, b[i].ErrorPerHeight);
        }
    }

    [Fact]
    public void TheLevelsAreSmallAndAPersonsMeshIsCheap()
    {
        long bytes = 0;
        foreach (var l in Levels)
            bytes += (long)l.Vertices.Length * 4 + l.Indices.Length * 4 + l.Surfaces.Length + l.BoneIndices.Length * 4
                   + l.BoneWeights.Length * 4 + l.Sources.Length * 4;
        output.WriteLine($"levels hold {bytes / 1024} KiB");
        Assert.True(bytes < 1_000_000);
        var (_, body) = Human.Fit(HeldOut[0]);
        var positions = PeopleLevels.Posed(body, 0.3f);
        PeopleLod.Drawn(positions, Levels[0]);
        var watch = Stopwatch.StartNew();
        const int Repeats = 50;
        for (int i = 0; i < Repeats; i++) PeopleLod.DrawnSkinned(positions, Levels[0]);
        double each = watch.Elapsed.TotalMilliseconds / Repeats;
        output.WriteLine($"a person's level 1 mesh: {each:F3} ms");
        Assert.True(each < 5.0);
    }
}
