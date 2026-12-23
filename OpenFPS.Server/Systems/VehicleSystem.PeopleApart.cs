using System.Numerics;
using System.Runtime.CompilerServices;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Server.Core;

namespace OpenFPS.Server.Systems;

/// <summary>
/// People keep apart (docs/GRAPHICS.md, stage 7): two walkers are never nearer than their two radii on the ground.
/// A walker's day is a line it walks to and fro, so several share a line and stack on its start while they wait
/// their turn, and two walking opposite ways on a narrow pavement go through each other. Each tick, after the day has
/// moved everyone along their line, a pair that overlaps steps sideways, half each, just far enough to clear: so
/// two people who meet pass with a shoulder's width between them and come back to their line behind.
/// </summary>
public sealed partial class VehicleSystem
{
    /// <summary>A person's radius on the ground, metres: the player's, as everybody on foot is the same size.</summary>
    public const float PersonRadius = PhysicsConstants.PlayerRadius;

    /// <summary>The furthest the rule moves anybody off their line, metres: a crowd on one spot spreads, not far.</summary>
    private const float MostSidestep = 3f;

    /// <summary>How fast a person drifts back to their line when nobody is in the way, metres a second. Slow on purpose: a walker who
    /// started a tick later or earlier (rounding in the clock) is a tick of this drift off, and the guard for other maths allows
    /// 1.8 cm across a path, so a tick of it must stay under that (1.7 cm at 0.5 m/s; 0.8 was 2.7).</summary>
    private const float DriftBack = 0.5f;

    /// <summary>How fast a lean towards a vehicle on a crossing's road is taken back, metres per second: quick, but under the step a tick may take.</summary>
    private const float OffRoadEase = 2f;

    private const int ApartPasses = 40;

    /// <summary>Nearer than this, metres, two walkers are on one spot: which way they lie from each other is rounding, so ids decide.</summary>
    private const float SameSpot = 0.05f;

    /// <summary>How far along a line people begin to make room for each other, metres: wider than touching, so two who meet
    /// ease apart across the pavement over a step or two instead of jumping at the moment they touch.</summary>
    private const float EaseAlong = 1.2f;

    private readonly List<DemoVehicle> _folk = new();
    private readonly ApartSolver _apart = new();

    /// <summary>
    /// The arithmetic of keeping people apart, on plain arrays so a test can hold it against the all-pairs code it replaced.
    /// The pairs that can touch are found on a grid (a cell a little wider than the furthest two can be and still meet), not by
    /// testing everybody against everybody, and then settled in the same order as ever: by the two entity ids. The passes are the
    /// old ones, so the same people end the same distances apart. Nothing here allocates once the arrays have grown to the crowd.
    /// The loops are compiled fully optimised at their first call: at tier 0 the first seconds of a crowd were the slow ticks.
    /// </summary>
    internal sealed class ApartSolver
    {
        public int[] Id = Array.Empty<int>();
        public Vector2[] Base = Array.Empty<Vector2>();
        public Vector2[] At = Array.Empty<Vector2>();
        public Vector2[] Across = Array.Empty<Vector2>();
        public Vector2[] ToVehicle = Array.Empty<Vector2>();
        public float[] MayLean = Array.Empty<float>();
        public bool[] Held = Array.Empty<bool>();

        private long[] _cellKey = Array.Empty<long>();
        private int[] _cellOrder = Array.Empty<int>();
        private long[] _nearKey = new long[256];
        private long[] _nearItem = new long[256];
        private int[] _nearLo = new int[256];
        private int[] _nearHi = new int[256];
        private int _nearCount;
        private int[] _adjStart = Array.Empty<int>();
        private int[] _adjFill = Array.Empty<int>();
        private int[] _adj = new int[512];
        private int[] _anchor = Array.Empty<int>();
        private long[] _anchorKey = Array.Empty<long>();
        private bool[] _taken = Array.Empty<bool>();
        private int[] _stack = Array.Empty<int>();
        private long[] _stackKey = Array.Empty<long>();

        /// <summary>How many pairs were near enough to touch in the last Solve.</summary>
        public int NearCount => _nearCount;

        public void Ensure(int n)
        {
            if (Base.Length >= n) return;
            int size = Math.Max(n, Base.Length * 2);
            Id = new int[size];
            Base = new Vector2[size]; At = new Vector2[size]; Across = new Vector2[size];
            ToVehicle = new Vector2[size]; MayLean = new float[size]; Held = new bool[size];
            _cellKey = new long[size]; _cellOrder = new int[size];
            _adjStart = new int[size + 1]; _adjFill = new int[size];
            _anchor = new int[size]; _anchorKey = new long[size]; _taken = new bool[size];
            _stack = new int[size]; _stackKey = new long[size];
        }

        /// <summary>Settles the first <paramref name="n"/> people: At is moved to where they stand aside to. False when nobody is near anybody.</summary>
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public bool Solve(int n)
        {
            FindPairs(n);
            if (_nearCount == 0) return false;
            FanOutStacks(n);
            const float D = 2f * PersonRadius;
            for (int pass = 0; pass < ApartPasses; pass++)
            {
                bool moved = false;
                for (int k = 0; k < _nearCount; k++)
                {
                    int lo = _nearLo[k], hi = _nearHi[k];
                    // Judged along and across the line of the lower entity: closer along it than two radii, they must be
                    // far enough apart across it to clear, the higher entity on the left of the line's direction.
                    var across = Across[lo];
                    var rel = At[hi] - At[lo];
                    // Unless they are more beside each other on the higher's line: somebody walking at right angles to one
                    // standing was held back across the stander's line and hopped past it in a tick (2026-12-23).
                    if (MathF.Abs(Vector2.Dot(rel, Across[hi])) > MathF.Abs(Vector2.Dot(rel, across)) + SameSpot) across = Across[hi];
                    var along = new Vector2(across.Y, -across.X);
                    float a = Vector2.Dot(rel, along), l = Vector2.Dot(rel, across);
                    if (MathF.Abs(a) >= EaseAlong) continue;
                    // Clear of each other at touching; further out a ramp that starts at nothing, not at the circle's steep edge.
                    float need = MathF.Max(MathF.Sqrt(MathF.Max(0f, D * D - a * a)), D * (1f - MathF.Abs(a) / EaseAlong));
                    if (MathF.Abs(l) >= need - 1e-4f) continue;
                    // Within 5 cm of the line the sign of the offset is noise, so the higher entity is taken on the left of the
                    // lower: a rule of ids, which no rounding changes.
                    float delta = l > -SameSpot ? need - MathF.Max(l, 0f) : -need - l;
                    float wLo = Held[lo] ? 0f : 1f, wHi = Held[hi] ? 0f : 1f;
                    float share = wLo + wHi;
                    if (share == 0f) continue;
                    At[lo] -= across * (delta * wLo / share);
                    At[hi] += across * (delta * wHi / share);
                    moved = true;
                }
                if (!moved) break;
            }
            // A crowd stacked on one spot has no room across its line for everyone: what still overlaps is pushed apart
            // on the ground, along the line between the two.
            for (int pass = 0; pass < ApartPasses; pass++)
            {
                bool moved = false;
                for (int k = 0; k < _nearCount; k++)
                {
                    int lo = _nearLo[k], hi = _nearHi[k];
                    var rel = At[hi] - At[lo];
                    float dist = rel.Length();
                    if (dist >= D) continue;
                    var dir = dist > 1e-4f ? rel / dist : Across[lo];
                    float push = D - dist;
                    float wLo = Held[lo] ? 0f : 1f, wHi = Held[hi] ? 0f : 1f;
                    float share = wLo + wHi;
                    if (share == 0f) continue;
                    At[lo] -= dir * (push * wLo / share);
                    At[hi] += dir * (push * wHi / share);
                    moved = true;
                }
                KeepWithinReach(n);
                if (!moved) break;
            }
            return true;
        }

        /// <summary>
        /// Every pair whose bases are within reach of each other on both axes, as (lower id, higher id), in the order of the two
        /// ids. A pair is found from the person with the lower index looking at the nine cells round them; a cell is wider than
        /// the reach, so nobody within reach is missed, and the exact test is the old one.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void FindPairs(int n)
        {
            float reach = 2f * PersonRadius + 2f * MostSidestep;
            float cell = reach * 1.01f;
            const int Bias = 1 << 30;
            for (int i = 0; i < n; i++)
            {
                int cx = (int)MathF.Floor(Base[i].X / cell) + Bias, cy = (int)MathF.Floor(Base[i].Y / cell);
                _cellKey[i] = ((long)cy << 32) | (uint)cx;
                _cellOrder[i] = i;
            }
            Array.Sort(_cellKey, _cellOrder, 0, n);
            _nearCount = 0;
            for (int i = 0; i < n; i++)
            {
                int cx = (int)MathF.Floor(Base[i].X / cell) + Bias, cy = (int)MathF.Floor(Base[i].Y / cell);
                for (int dy = -1; dy <= 1; dy++)
                {
                    long first = ((long)(cy + dy) << 32) | (uint)(cx - 1), last = ((long)(cy + dy) << 32) | (uint)(cx + 1);
                    for (int k = LowerBound(first, n); k < n && _cellKey[k] <= last; k++)
                    {
                        int j = _cellOrder[k];
                        if (j <= i) continue;
                        if (MathF.Abs(Base[j].X - Base[i].X) > reach) continue;
                        if (MathF.Abs(Base[j].Y - Base[i].Y) > reach) continue;
                        if (Held[i] && Held[j]) continue;
                        if (Id[i] < Id[j]) AddNear(i, j); else AddNear(j, i);
                    }
                }
            }
            if (_nearCount == 0) return;
            Array.Sort(_nearKey, _nearItem, 0, _nearCount);
            for (int k = 0; k < _nearCount; k++) { _nearLo[k] = (int)(_nearItem[k] >> 32); _nearHi[k] = (int)(uint)_nearItem[k]; }
        }

        private int LowerBound(long key, int n)
        {
            int lo = 0, hi = n;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (_cellKey[mid] < key) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        private void AddNear(int lo, int hi)
        {
            if (_nearCount == _nearKey.Length)
            {
                int size = _nearCount * 2;
                Array.Resize(ref _nearKey, size); Array.Resize(ref _nearItem, size);
                Array.Resize(ref _nearLo, size); Array.Resize(ref _nearHi, size);
            }
            _nearKey[_nearCount] = ((long)Id[lo] << 32) | (uint)Id[hi];
            _nearItem[_nearCount] = ((long)lo << 32) | (uint)hi;
            _nearCount++;
        }

        /// <summary>
        /// People on one spot (a crowd waiting on a line's start) are spread across the line in order of entity id, centred on
        /// the spot, a shoulder's width apart, before anything is relaxed: the answer then does not depend on which pair is
        /// settled first, or on the last bits of anyone's position. Whoever stands within 5 cm of somebody is within reach of
        /// them, so each person's neighbours (the near pairs) are all that has to be looked at.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void FanOutStacks(int n)
        {
            Array.Clear(_adjFill, 0, n);
            for (int k = 0; k < _nearCount; k++) { _adjFill[_nearLo[k]]++; _adjFill[_nearHi[k]]++; }
            int total = 0;
            for (int i = 0; i < n; i++) { _adjStart[i] = total; total += _adjFill[i]; _adjFill[i] = _adjStart[i]; }
            _adjStart[n] = total;
            if (_adj.Length < total) _adj = new int[Math.Max(total, _adj.Length * 2)];
            for (int k = 0; k < _nearCount; k++)
            {
                _adj[_adjFill[_nearLo[k]]++] = _nearHi[k];
                _adj[_adjFill[_nearHi[k]]++] = _nearLo[k];
            }
            // A stack is three or more, so an anchor needs two neighbours at least; anchors are taken in order of id.
            int anchors = 0;
            for (int i = 0; i < n; i++)
            {
                if (_adjStart[i + 1] - _adjStart[i] < 2) continue;
                _anchor[anchors] = i; _anchorKey[anchors] = Id[i]; anchors++;
            }
            if (anchors == 0) return;
            Array.Sort(_anchorKey, _anchor, 0, anchors);
            Array.Clear(_taken, 0, n);
            for (int ai = 0; ai < anchors; ai++)
            {
                int anchor = _anchor[ai];
                if (_taken[anchor]) continue;
                int count = 0;
                _stack[count] = anchor; _stackKey[count] = Id[anchor]; count++;
                for (int e = _adjStart[anchor]; e < _adjStart[anchor + 1]; e++)
                {
                    int j = _adj[e];
                    if (_taken[j] || Held[j] || (At[j] - At[anchor]).LengthSquared() >= SameSpot * SameSpot) continue;
                    _stack[count] = j; _stackKey[count] = Id[j]; count++;
                }
                if (count < 3) continue;
                Array.Sort(_stackKey, _stack, 0, count);
                for (int r = 0; r < count; r++) _taken[_stack[r]] = true;
                var across = Across[anchor];
                var along = new Vector2(across.Y, -across.X);
                var centre = At[anchor];
                // One row holds as many as fit inside the furthest sidestep; the rest stand a row further along the line.
                int rowSize = (int)(2f * MostSidestep / (2f * PersonRadius)) + 1;
                for (int r = 0; r < count; r++)
                {
                    if (Held[_stack[r]]) continue;
                    int row = r / rowSize, inRow = Math.Min(rowSize, count - row * rowSize);
                    At[_stack[r]] = centre + along * (row * EaseAlong) + across * ((r % rowSize - (inRow - 1) * 0.5f) * 2f * PersonRadius);
                }
            }
        }

        /// <summary>Holds everybody inside the furthest sidestep of their line, so the passes that follow make room for the others
        /// within it: clamping only at the end left a crowd of a dozen overlapping at the edge of it.</summary>
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private void KeepWithinReach(int n)
        {
            for (int i = 0; i < n; i++)
            {
                var side = At[i] - Base[i];
                float len = side.Length();
                if (len > MostSidestep) At[i] = Base[i] + side * (MostSidestep / len);
                // Out on a crossing's road nobody is stepped towards a vehicle: the driver stopped for the crossing judged it from where
                // the day has the walker and has only a little to spare. Away from the vehicle is still free, and the one beside makes room.
                var toward = ToVehicle[i];
                if (toward != Vector2.Zero)
                {
                    float into = Vector2.Dot(At[i] - Base[i], toward);
                    if (into > MayLean[i]) At[i] -= toward * (into - MayLean[i]);
                }
            }
        }
    }

    private Vector2 TowardNearVehicle(World world, string mapId, Vector2 from)
    {
        Vector2 best = Vector2.Zero;
        float bestD2 = 16f;
        foreach (var v in _vehicles)
        {
            if (v.IsWalker || v.Gone || v.MapId != mapId || !world.IsAlive(v.Entity)) continue;
            var p = world.Get<Transform>(v.Entity).Position;
            var to = new Vector2(p.X, p.Z) - from;
            float d2 = to.LengthSquared();
            if (d2 < bestD2 && d2 > 1e-6f) { bestD2 = d2; best = to / MathF.Sqrt(d2); }
        }
        return best;
    }

    /// <summary>Puts every walker back on the line it walks, before the day moves them (the sidestep is made again each tick).</summary>
    private void RestoreWalkers(string mapId, World world)
    {
        foreach (var v in _vehicles)
        {
            if (v.Sidestep == Vector2.Zero || v.MapId != mapId) continue;
            if (!v.Gone && world.IsAlive(v.Entity))
                world.Get<Transform>(v.Entity).Position -= new Vector3(v.Sidestep.X, 0f, v.Sidestep.Y);
            v.SidePrev = v.Sidestep;
            v.Sidestep = Vector2.Zero;
        }
    }

    /// <summary>
    /// Steps overlapping walkers apart across their line, half each: a pair closer along the line than two radii is made
    /// far enough apart across it to clear, the higher entity on the left of the line's direction, the same whichever
    /// way either walks, so nobody changes sides as they pass. The step aside carries from tick to tick and drifts back to the
    /// line when nobody is in the way, so a crowd that leaves its start spreads and closes up without anyone jumping. The
    /// dead, and anybody held still by the admin gun, are not moved: the living go round them.
    /// </summary>
    private void KeepPeopleApart(string mapId, World world, float dt)
    {
        _folk.Clear();
        foreach (var v in _vehicles)
            if (v.IsWalker && v.MapId == mapId && !v.Gone && world.IsAlive(v.Entity)) _folk.Add(v);
        int n = _folk.Count;
        if (n < 2) return;
        var s = _apart;
        s.Ensure(n);
        for (int i = 0; i < n; i++)
        {
            var v = _folk[i];
            var p = world.Get<Transform>(v.Entity).Position;
            s.Id[i] = v.Entity.Id;
            s.Base[i] = new Vector2(p.X, p.Z);
            // Start from where they stood aside last tick, drifting back: a person stepping off a crowd does not make the rest jump.
            var prev = v.SidePrev;
            float pl = prev.Length();
            if (pl > 0f) prev *= MathF.Max(0f, pl - DriftBack * dt) / pl;
            v.SidePrev = Vector2.Zero;
            s.At[i] = s.Base[i] + prev;
            s.Held[i] = world.Has<DeadComponent>(v.Entity) || world.Has<FrozenComponent>(v.Entity);
            s.ToVehicle[i] = v.OnCarriageway ? TowardNearVehicle(world, mapId, s.Base[i]) : Vector2.Zero;
            // What they already leant that way eases off quickly but not in one step; more of it is refused.
            s.MayLean[i] = MathF.Max(0f, Vector2.Dot(prev, s.ToVehicle[i]) - OffRoadEase * dt);
            var along = new Vector2(v.To.X - v.From.X, v.To.Z - v.From.Z);
            along = along.LengthSquared() > 1e-6f ? Vector2.Normalize(along) : Vector2.UnitX;
            // The same side of the line whichever way it is walked.
            if (along.X < 0f || (along.X == 0f && along.Y < 0f)) along = -along;
            s.Across[i] = new Vector2(-along.Y, along.X);
        }
        if (!s.Solve(n)) return;
        for (int i = 0; i < n; i++)
        {
            var side = s.At[i] - s.Base[i];
            if (side.LengthSquared() < 1e-10f) continue;
            if (side.Length() > MostSidestep) side = Vector2.Normalize(side) * MostSidestep;
            ref var t = ref world.Get<Transform>(_folk[i].Entity);
            t.Position += new Vector3(side.X, 0f, side.Y);
            t.IsDirty = true;
            _folk[i].Sidestep = side;
        }
    }
}
