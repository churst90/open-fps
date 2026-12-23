using System.Numerics;
using OpenFPS.Server.Systems;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// Keeping people apart finds who can touch on a grid instead of testing everybody against everybody. The answer must be
/// the all-pairs code's, to the last bit: here the old code (kept below as it was) and the solver settle the same crowds.
/// </summary>
public class PeopleApartGridTests
{
    private const float PersonRadius = VehicleSystem.PersonRadius;
    private const float MostSidestep = 3f;
    private const float DriftBack = 0.5f;
    private const int ApartPasses = 40;
    private const float SameSpot = 0.05f;
    private const float EaseAlong = 1.2f;

    private sealed class Crowd
    {
        public int N;
        public int[] Id = Array.Empty<int>();
        public Vector2[] Base = Array.Empty<Vector2>(), At = Array.Empty<Vector2>(), Across = Array.Empty<Vector2>(), ToVehicle = Array.Empty<Vector2>();
        public float[] MayLean = Array.Empty<float>();
        public bool[] Held = Array.Empty<bool>();

        public Crowd(int n)
        {
            N = n; Id = new int[n]; Base = new Vector2[n]; At = new Vector2[n]; Across = new Vector2[n];
            ToVehicle = new Vector2[n]; MayLean = new float[n]; Held = new bool[n];
        }
    }

    /// <summary>A crowd with the things that matter: dense blocks, stacks on one spot, people either side of a grid cell's edge
    /// at about the furthest two can be and still meet, the held, people leaning towards a vehicle, negative coordinates.</summary>
    private static Crowd MakeCrowd(int seed)
    {
        var rng = new Random(seed);
        var list = new List<(Vector2 Base, Vector2 At)>();
        float reach = 2f * PersonRadius + 2f * MostSidestep;
        float cell = reach * 1.01f;
        // Dense scatter over a patch that straddles the origin.
        for (int i = 0; i < 120; i++)
        {
            var b = new Vector2((float)rng.NextDouble() * 50f - 25f, (float)rng.NextDouble() * 50f - 25f);
            list.Add((b, b + Offset(rng, 1.5f)));
        }
        // Stacks: several people whose days put them on one spot, from bases up to a few metres apart.
        for (int s = 0; s < 6; s++)
        {
            var spot = new Vector2((float)rng.NextDouble() * 80f - 40f, (float)rng.NextDouble() * 80f - 40f);
            int size = 3 + rng.Next(8);
            for (int k = 0; k < size; k++)
            {
                var off = Offset(rng, 2.9f);
                var at = spot + new Vector2((float)rng.NextDouble() * 0.04f - 0.02f, (float)rng.NextDouble() * 0.04f - 0.02f);
                list.Add((at - off, at));
            }
        }
        // Pairs either side of a cell edge, at distances from touching to a little over the furthest reach.
        for (int p = 0; p < 40; p++)
        {
            float edgeX = (rng.Next(-4, 5)) * cell, edgeY = (rng.Next(-4, 5)) * cell;
            float gap = reach * (0.2f + 0.9f * (float)rng.NextDouble());
            var a = new Vector2(edgeX - 0.001f - (float)rng.NextDouble() * 0.2f, edgeY + (float)rng.NextDouble() * 4f);
            var b = rng.Next(2) == 0 ? new Vector2(edgeX + 0.001f + (float)rng.NextDouble() * 0.2f, a.Y + gap - reach * 0.5f)
                                     : new Vector2(a.X + gap, edgeY + (rng.Next(2) == 0 ? -0.001f : 0.001f));
            list.Add((a, a + Offset(rng, 0.5f)));
            list.Add((b, b + Offset(rng, 0.5f)));
        }
        // Exactly at the reach, on both axes.
        for (int p = 0; p < 6; p++)
        {
            var a = new Vector2((float)rng.NextDouble() * 20f, (float)rng.NextDouble() * 20f);
            list.Add((a, a));
            list.Add((a + new Vector2(reach, (float)rng.NextDouble()), a + new Vector2(reach, 0.2f)));
            list.Add((a + new Vector2(0.2f, reach), a + new Vector2(0.2f, reach)));
        }
        var ids = Enumerable.Range(1, list.Count).OrderBy(_ => rng.Next()).ToArray();
        var c = new Crowd(list.Count);
        for (int i = 0; i < c.N; i++)
        {
            c.Id[i] = ids[i] * 3;
            c.Base[i] = list[i].Base; c.At[i] = list[i].At;
            float ang = (float)(rng.NextDouble() * Math.PI);
            var along = new Vector2(MathF.Cos(ang), MathF.Sin(ang));
            if (rng.Next(5) == 0) along = Vector2.UnitX;
            c.Across[i] = new Vector2(-along.Y, along.X);
            c.Held[i] = rng.Next(12) == 0;
            if (rng.Next(6) == 0)
            {
                var to = Offset(rng, 1f); if (to != Vector2.Zero) to = Vector2.Normalize(to);
                c.ToVehicle[i] = to;
                c.MayLean[i] = (float)rng.NextDouble() * 0.5f;
            }
        }
        return c;
    }

    private static Vector2 Offset(Random rng, float most)
    {
        float a = (float)(rng.NextDouble() * Math.PI * 2), r = (float)rng.NextDouble() * most;
        return new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
    }

    /// <summary>The all-pairs code before the grid: every person against every other along X, the fan-out over everybody, the
    /// passes as they were.</summary>
    private static bool OldSettle(Crowd c)
    {
        int n = c.N;
        var order = new int[n];
        for (int i = 0; i < n; i++) order[i] = i;
        Array.Sort(order, 0, n, Comparer<int>.Create((a, b) => c.Base[a].X.CompareTo(c.Base[b].X)));
        float reach = 2f * PersonRadius + 2f * MostSidestep;
        var near = new List<(int Lo, int Hi)>();
        for (int s = 0; s < n; s++)
        {
            int i = order[s];
            for (int u = s + 1; u < n; u++)
            {
                int j = order[u];
                if (c.Base[j].X - c.Base[i].X > reach) break;
                if (MathF.Abs(c.Base[j].Y - c.Base[i].Y) > reach) continue;
                if (c.Held[i] && c.Held[j]) continue;
                near.Add(c.Id[i] < c.Id[j] ? (i, j) : (j, i));
            }
        }
        if (near.Count == 0) return false;
        near.Sort((a, b) => c.Id[a.Lo] != c.Id[b.Lo] ? c.Id[a.Lo].CompareTo(c.Id[b.Lo]) : c.Id[a.Hi].CompareTo(c.Id[b.Hi]));
        const float D = 2f * PersonRadius;
        OldFanOut(c);
        for (int pass = 0; pass < ApartPasses; pass++)
        {
            bool moved = false;
            foreach (var (lo, hi) in near)
            {
                var across = c.Across[lo];
                var rel = c.At[hi] - c.At[lo];
                // The frame rule of 2026-12-23, kept in step with the solver.
                if (MathF.Abs(Vector2.Dot(rel, c.Across[hi])) > MathF.Abs(Vector2.Dot(rel, across)) + SameSpot) across = c.Across[hi];
                var along = new Vector2(across.Y, -across.X);
                float a = Vector2.Dot(rel, along), l = Vector2.Dot(rel, across);
                if (MathF.Abs(a) >= EaseAlong) continue;
                float need = MathF.Max(MathF.Sqrt(MathF.Max(0f, D * D - a * a)), D * (1f - MathF.Abs(a) / EaseAlong));
                if (MathF.Abs(l) >= need - 1e-4f) continue;
                float delta = l > -SameSpot ? need - MathF.Max(l, 0f) : -need - l;
                float wLo = c.Held[lo] ? 0f : 1f, wHi = c.Held[hi] ? 0f : 1f;
                float share = wLo + wHi;
                if (share == 0f) continue;
                c.At[lo] -= across * (delta * wLo / share);
                c.At[hi] += across * (delta * wHi / share);
                moved = true;
            }
            if (!moved) break;
        }
        for (int pass = 0; pass < ApartPasses; pass++)
        {
            bool moved = false;
            foreach (var (lo, hi) in near)
            {
                var rel = c.At[hi] - c.At[lo];
                float dist = rel.Length();
                if (dist >= D) continue;
                var dir = dist > 1e-4f ? rel / dist : c.Across[lo];
                float push = D - dist;
                float wLo = c.Held[lo] ? 0f : 1f, wHi = c.Held[hi] ? 0f : 1f;
                float share = wLo + wHi;
                if (share == 0f) continue;
                c.At[lo] -= dir * (push * wLo / share);
                c.At[hi] += dir * (push * wHi / share);
                moved = true;
            }
            OldKeepWithinReach(c);
            if (!moved) break;
        }
        return true;
    }

    private static void OldFanOut(Crowd c)
    {
        int n = c.N;
        var byId = new List<int>(n);
        for (int i = 0; i < n; i++) byId.Add(i);
        byId.Sort((a, b) => c.Id[a].CompareTo(c.Id[b]));
        var taken = new bool[n];
        var stack = new List<int>();
        foreach (int anchor in byId)
        {
            if (taken[anchor]) continue;
            stack.Clear();
            foreach (int j in byId)
                if (!taken[j] && !(c.Held[j] && j != anchor) && (c.At[j] - c.At[anchor]).LengthSquared() < SameSpot * SameSpot) stack.Add(j);
            if (stack.Count < 3) continue;
            foreach (int j in stack) taken[j] = true;
            var across = c.Across[anchor];
            var along = new Vector2(across.Y, -across.X);
            var centre = c.At[anchor];
            int rowSize = (int)(2f * MostSidestep / (2f * PersonRadius)) + 1;
            for (int r = 0; r < stack.Count; r++)
            {
                if (c.Held[stack[r]]) continue;
                int row = r / rowSize, inRow = Math.Min(rowSize, stack.Count - row * rowSize);
                c.At[stack[r]] = centre + along * (row * EaseAlong) + across * ((r % rowSize - (inRow - 1) * 0.5f) * 2f * PersonRadius);
            }
        }
    }

    private static void OldKeepWithinReach(Crowd c)
    {
        for (int i = 0; i < c.N; i++)
        {
            var side = c.At[i] - c.Base[i];
            float len = side.Length();
            if (len > MostSidestep) c.At[i] = c.Base[i] + side * (MostSidestep / len);
            var toward = c.ToVehicle[i];
            if (toward != Vector2.Zero)
            {
                float into = Vector2.Dot(c.At[i] - c.Base[i], toward);
                if (into > c.MayLean[i]) c.At[i] -= toward * (into - c.MayLean[i]);
            }
        }
    }

    private static VehicleSystem.ApartSolver Load(Crowd c)
    {
        var s = new VehicleSystem.ApartSolver();
        s.Ensure(c.N);
        for (int i = 0; i < c.N; i++)
        {
            s.Id[i] = c.Id[i]; s.Base[i] = c.Base[i]; s.At[i] = c.At[i]; s.Across[i] = c.Across[i];
            s.ToVehicle[i] = c.ToVehicle[i]; s.MayLean[i] = c.MayLean[i]; s.Held[i] = c.Held[i];
        }
        return s;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void The_grid_settles_a_crowd_to_the_bit_as_the_all_pairs_code_did(int seed)
    {
        var old = MakeCrowd(seed);
        var solver = Load(MakeCrowd(seed));
        bool oldMoved = OldSettle(old);
        bool newMoved = solver.Solve(old.N);
        Assert.Equal(oldMoved, newMoved);
        Assert.True(solver.NearCount > 100, $"the crowd should have many near pairs, had {solver.NearCount}");
        int changed = 0;
        for (int i = 0; i < old.N; i++)
        {
            Assert.True(old.At[i].X == solver.At[i].X && old.At[i].Y == solver.At[i].Y,
                $"person {i} (id {old.Id[i]}) ended {old.At[i]} before and {solver.At[i]} now");
            if (old.At[i] != MakeCrowd(seed).At[i]) changed++;
        }
        Assert.True(changed > old.N / 10, $"the crowd should have made room for itself, only {changed} of {old.N} moved");
    }

    [Fact]
    public void Nobody_near_nobody_is_left_alone_and_solving_again_does_not_grow_anything()
    {
        var c = new Crowd(3);
        for (int i = 0; i < 3; i++) { c.Id[i] = i + 1; c.Base[i] = new Vector2(i * 100f, 0); c.At[i] = c.Base[i]; c.Across[i] = Vector2.UnitY; }
        var s = Load(c);
        Assert.False(s.Solve(3));
        Assert.False(OldSettle(c));
        var crowd = MakeCrowd(1);
        var again = Load(crowd);
        again.Solve(crowd.N);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int k = 0; k < 20; k++)
        {
            for (int i = 0; i < crowd.N; i++) again.At[i] = crowd.At[i];
            again.Solve(crowd.N);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
