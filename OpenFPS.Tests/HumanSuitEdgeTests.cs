using System.Numerics;
using OpenFPS.Graphics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>The border between the suit and the skin (docs/GRAPHICS.md, stage 7) is a line through the triangles, not
/// the triangles' own edges.</summary>
public class HumanSuitEdgeTests(ITestOutputHelper output)
{
    [Fact]
    public void BorderPointsLieWhereTheTwoSurfacesAreEven()
    {
        var d = Human.Data.Value;
        Assert.NotEmpty(d.Cuts);
        float worst = 0f;
        foreach (var c in d.Cuts)
        {
            // Each end's weight on the surface of its side, against the other: the cut is where they cross.
            float Diff(int v, Human.Surface s) =>
                d.VertexWeights[v].Where(x => Surfaces(d, x.Bone) == s).Sum(x => x.Weight);
            var sa = Owner(d, c.A);
            var sb = Owner(d, c.B);
            float at(int v) => Diff(v, sa) - Diff(v, sb);
            float value = at(c.A) * (1f - c.T) + at(c.B) * c.T;
            // A clamped cut (the edge never crossed even) sits at an end; the rest are even there.
            if (c.T > 0f && c.T < 1f) worst = MathF.Max(worst, MathF.Abs(value));
        }
        output.WriteLine($"{d.Cuts.Length} border points, worst imbalance at an interior cut {worst:F5}");
        Assert.True(worst < 1e-3f);
    }

    [Fact]
    public void TheSkinStaysClosedAndTheDrawsAreTheSame()
    {
        var d = Human.Data.Value;
        var edges = new Dictionary<(int, int), int>();
        for (int i = 0; i < d.TriSurface.Length; i++)
            for (int k = 0; k < 3; k++)
            {
                int a = d.Tris[i * 3 + k], b = d.Tris[i * 3 + (k + 1) % 3];
                var key = a < b ? (a, b) : (b, a);
                edges[key] = edges.GetValueOrDefault(key) + 1;
            }
        // Every edge is used by at most two triangles, and the open ones are the same count as the quads' own
        // (the eyes and the neck, hands and ankles holes of the mesh), not new cracks.
        int open = edges.Values.Count(n => n == 1);
        var quadEdges = new Dictionary<(int, int), int>();
        foreach (var q in d.Quads)
            foreach (var (a, b) in new[] { (q.A, q.B), (q.B, q.C), (q.C, q.D), (q.D, q.A) })
            {
                var key = a < b ? (a, b) : (b, a);
                quadEdges[key] = quadEdges.GetValueOrDefault(key) + 1;
            }
        int openBefore = quadEdges.Values.Count(n => n == 1);
        output.WriteLine($"{d.TriSurface.Length} triangles (was {d.Quads.Length * 2}), {open} open edges (was {openBefore})");
        Assert.All(edges.Values, n => Assert.True(n <= 2));
        // A cut edge is split in two halves, each open where the whole was.
        Assert.True(open <= openBefore * 2);

        // The surfaces drawn are the ones the quads were: one draw each.
        var before = d.QuadSurface.Distinct().OrderBy(s => s).ToArray();
        var after = d.TriSurface.Distinct().OrderBy(s => s).ToArray();
        Assert.Equal(before, after);
    }

    [Fact]
    public void TheNeckBorderIsLevelerThanTheOldVote()
    {
        // The border round the neck: how much its points' height wanders. A border that follows the triangles
        // steps up and down with the mesh rows; one cut where the weights cross is as level as the weights are.
        var d = Human.Data.Value;
        var (_, body) = Human.Fit(Population.Of(7));
        var pose = body.Standing();
        var (shape, _, _, _) = Human.DrawnSkinned(pose);
        float top = pose.Max(p => p.Y);
        bool Neck(Vector3 p) => p.Y > top * 0.80f && MathF.Abs(p.X) < 0.12f;

        var now = BorderMidpoints(shape.Indices, shape.TriangleSurface, shape.Vertices).Where(Neck).ToList();
        // The old border: edges between quads of Top and Skin.
        var old = new List<Vector3>();
        var seen = new Dictionary<(int, int), Human.Surface>();
        for (int i = 0; i < d.Quads.Length; i++)
        {
            var q = d.Quads[i];
            foreach (var (a, b) in new[] { (q.A, q.B), (q.B, q.C), (q.C, q.D), (q.D, q.A) })
            {
                var key = a < b ? (a, b) : (b, a);
                if (seen.TryGetValue(key, out var other))
                {
                    if (other != d.QuadSurface[i] && (other == Human.Surface.Skin || d.QuadSurface[i] == Human.Surface.Skin)
                        && (other == Human.Surface.Top || d.QuadSurface[i] == Human.Surface.Top))
                    {
                        var m = (pose[a] + pose[b]) * 0.5f;
                        if (Neck(m)) old.Add(m);
                    }
                }
                else seen[key] = d.QuadSurface[i];
            }
        }
        float Wander(List<Vector3> pts)
        {
            float mean = pts.Average(p => p.Y);
            return MathF.Sqrt(pts.Average(p => (p.Y - mean) * (p.Y - mean)));
        }
        Assert.NotEmpty(now);
        Assert.NotEmpty(old);
        output.WriteLine($"neck border height wander: old {Wander(old) * 1000f:F1} mm over {old.Count} edges, new {Wander(now) * 1000f:F1} mm over {now.Count}");
        Assert.True(Wander(now) <= Wander(old));
    }

    private static IEnumerable<Vector3> BorderMidpoints(int[] indices, byte[] surfaces, Vector3[] positions)
    {
        var first = new Dictionary<(int, int), byte>();
        for (int i = 0; i < surfaces.Length; i++)
            for (int k = 0; k < 3; k++)
            {
                int a = indices[i * 3 + k], b = indices[i * 3 + (k + 1) % 3];
                var key = a < b ? (a, b) : (b, a);
                if (!first.TryGetValue(key, out byte other)) { first[key] = surfaces[i]; continue; }
                bool pair = (other == (byte)Human.Surface.Skin && surfaces[i] == (byte)Human.Surface.Top)
                         || (other == (byte)Human.Surface.Top && surfaces[i] == (byte)Human.Surface.Skin);
                if (pair) yield return (positions[a] + positions[b]) * 0.5f;
            }
    }

    private static Human.Surface Owner(Human.Baked d, int v)
    {
        var m = new float[5];
        foreach (var (b, w) in d.VertexWeights[v]) m[(int)Surfaces(d, b)] += w;
        int best = 0;
        for (int k = 1; k < 4; k++) if (m[k] >= m[best]) best = k;
        return (Human.Surface)best;
    }

    private static Human.Surface Surfaces(Human.Baked d, int bone) => Human.SurfaceOf(d.Bones[bone].Name);
}
