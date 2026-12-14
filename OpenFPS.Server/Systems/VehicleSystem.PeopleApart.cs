using System.Numerics;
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
    private readonly List<(int Lo, int Hi)> _near = new();
    private Vector2[] _folkBase = Array.Empty<Vector2>();
    private Vector2[] _folkAt = Array.Empty<Vector2>();
    private Vector2[] _folkAcross = Array.Empty<Vector2>();
    private Vector2[] _folkToVehicle = Array.Empty<Vector2>();
    private float[] _folkMayLean = Array.Empty<float>();
    private bool[] _folkHeld = Array.Empty<bool>();
    private int[] _folkOrder = Array.Empty<int>();

    /// <summary>
    /// People on one spot (a crowd waiting on a line's start) are spread across the line in order of entity id, centred on
    /// the spot, a shoulder's width apart, before anything is relaxed: the answer then does not depend on which pair is
    /// settled first, or on the last bits of anyone's position.
    /// </summary>
    private void FanOutStacks(int n)
    {
        var byId = new List<int>(n);
        for (int i = 0; i < n; i++) byId.Add(i);
        byId.Sort((a, b) => _folk[a].Entity.Id.CompareTo(_folk[b].Entity.Id));
        var taken = new bool[n];
        var stack = new List<int>();
        foreach (int anchor in byId)
        {
            if (taken[anchor]) continue;
            stack.Clear();
            foreach (int j in byId)
                if (!taken[j] && !(_folkHeld[j] && j != anchor) && (_folkAt[j] - _folkAt[anchor]).LengthSquared() < SameSpot * SameSpot) stack.Add(j);
            if (stack.Count < 3) continue;
            foreach (int j in stack) taken[j] = true;
            var across = _folkAcross[anchor];
            var along = new Vector2(across.Y, -across.X);
            var centre = _folkAt[anchor];
            // One row holds as many as fit inside the furthest sidestep; the rest stand a row further along the line.
            int rowSize = (int)(2f * MostSidestep / (2f * PersonRadius)) + 1;
            for (int r = 0; r < stack.Count; r++)
            {
                if (_folkHeld[stack[r]]) continue;
                int row = r / rowSize, inRow = Math.Min(rowSize, stack.Count - row * rowSize);
                _folkAt[stack[r]] = centre + along * (row * EaseAlong) + across * ((r % rowSize - (inRow - 1) * 0.5f) * 2f * PersonRadius);
            }
        }
    }

    /// <summary>Holds everybody inside the furthest sidestep of their line, so the passes that follow make room for the others
    /// within it: clamping only at the end left a crowd of a dozen overlapping at the edge of it.</summary>
    private void KeepWithinReach(int n)
    {
        for (int i = 0; i < n; i++)
        {
            var side = _folkAt[i] - _folkBase[i];
            float len = side.Length();
            if (len > MostSidestep) _folkAt[i] = _folkBase[i] + side * (MostSidestep / len);
            // Out on a crossing's road nobody is stepped towards a vehicle: the driver stopped for the crossing judged it from where
            // the day has the walker and has only a little to spare. Away from the vehicle is still free, and the one beside makes room.
            var toward = _folkToVehicle[i];
            if (toward != Vector2.Zero)
            {
                float into = Vector2.Dot(_folkAt[i] - _folkBase[i], toward);
                if (into > _folkMayLean[i]) _folkAt[i] -= toward * (into - _folkMayLean[i]);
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
        if (_folkBase.Length < n)
        {
            int size = Math.Max(n, _folkBase.Length * 2);
            _folkBase = new Vector2[size]; _folkAt = new Vector2[size]; _folkAcross = new Vector2[size];
            _folkToVehicle = new Vector2[size]; _folkMayLean = new float[size]; _folkHeld = new bool[size]; _folkOrder = new int[size];
        }
        for (int i = 0; i < n; i++)
        {
            var v = _folk[i];
            var p = world.Get<Transform>(v.Entity).Position;
            _folkBase[i] = new Vector2(p.X, p.Z);
            // Start from where they stood aside last tick, drifting back: a person stepping off a crowd does not make the rest jump.
            var prev = v.SidePrev;
            float pl = prev.Length();
            if (pl > 0f) prev *= MathF.Max(0f, pl - DriftBack * dt) / pl;
            v.SidePrev = Vector2.Zero;
            _folkAt[i] = _folkBase[i] + prev;
            _folkHeld[i] = world.Has<DeadComponent>(v.Entity) || world.Has<FrozenComponent>(v.Entity);
            _folkToVehicle[i] = v.OnCarriageway ? TowardNearVehicle(world, mapId, _folkBase[i]) : Vector2.Zero;
            // What they already leant that way eases off quickly but not in one step; more of it is refused.
            _folkMayLean[i] = MathF.Max(0f, Vector2.Dot(prev, _folkToVehicle[i]) - OffRoadEase * dt);
            var along = new Vector2(v.To.X - v.From.X, v.To.Z - v.From.Z);
            along = along.LengthSquared() > 1e-6f ? Vector2.Normalize(along) : Vector2.UnitX;
            // The same side of the line whichever way it is walked.
            if (along.X < 0f || (along.X == 0f && along.Y < 0f)) along = -along;
            _folkAcross[i] = new Vector2(-along.Y, along.X);
            _folkOrder[i] = i;
        }
        Array.Sort(_folkOrder, 0, n, Comparer<int>.Create((a, b) => _folkBase[a].X.CompareTo(_folkBase[b].X)));
        float reach = 2f * PersonRadius + 2f * MostSidestep;
        _near.Clear();
        for (int s = 0; s < n; s++)
        {
            int i = _folkOrder[s];
            for (int u = s + 1; u < n; u++)
            {
                int j = _folkOrder[u];
                if (_folkBase[j].X - _folkBase[i].X > reach) break;
                if (MathF.Abs(_folkBase[j].Y - _folkBase[i].Y) > reach) continue;
                if (_folkHeld[i] && _folkHeld[j]) continue;
                _near.Add(_folk[i].Entity.Id < _folk[j].Entity.Id ? (i, j) : (j, i));
            }
        }
        if (_near.Count == 0) return;
        _near.Sort((a, b) => _folk[a.Lo].Entity.Id != _folk[b.Lo].Entity.Id
            ? _folk[a.Lo].Entity.Id.CompareTo(_folk[b.Lo].Entity.Id) : _folk[a.Hi].Entity.Id.CompareTo(_folk[b.Hi].Entity.Id));

        const float D = 2f * PersonRadius;
        FanOutStacks(n);
        for (int pass = 0; pass < ApartPasses; pass++)
        {
            bool moved = false;
            foreach (var (lo, hi) in _near)
            {
                // Judged along and across the line of the lower entity: closer along it than two radii, they must be
                // far enough apart across it to clear, the higher entity on the left of the line's direction.
                var across = _folkAcross[lo];
                var along = new Vector2(across.Y, -across.X);
                var rel = _folkAt[hi] - _folkAt[lo];
                float a = Vector2.Dot(rel, along), l = Vector2.Dot(rel, across);
                if (MathF.Abs(a) >= EaseAlong) continue;
                // Clear of each other at touching; further out a ramp that starts at nothing, not at the circle's steep edge.
                float need = MathF.Max(MathF.Sqrt(MathF.Max(0f, D * D - a * a)), D * (1f - MathF.Abs(a) / EaseAlong));
                if (MathF.Abs(l) >= need - 1e-4f) continue;
                // Within 5 cm of the line the sign of the offset is noise, so the higher entity is taken on the left of the
                // lower: a rule of ids, which no rounding changes.
                float delta = l > -SameSpot ? need - MathF.Max(l, 0f) : -need - l;
                float wLo = _folkHeld[lo] ? 0f : 1f, wHi = _folkHeld[hi] ? 0f : 1f;
                float share = wLo + wHi;
                if (share == 0f) continue;
                _folkAt[lo] -= across * (delta * wLo / share);
                _folkAt[hi] += across * (delta * wHi / share);
                moved = true;
            }
            if (!moved) break;
        }
        // A crowd stacked on one spot has no room across its line for everyone: what still overlaps is pushed apart
        // on the ground, along the line between the two.
        for (int pass = 0; pass < ApartPasses; pass++)
        {
            bool moved = false;
            foreach (var (lo, hi) in _near)
            {
                var rel = _folkAt[hi] - _folkAt[lo];
                float dist = rel.Length();
                if (dist >= D) continue;
                var dir = dist > 1e-4f ? rel / dist : _folkAcross[lo];
                float push = D - dist;
                float wLo = _folkHeld[lo] ? 0f : 1f, wHi = _folkHeld[hi] ? 0f : 1f;
                float share = wLo + wHi;
                if (share == 0f) continue;
                _folkAt[lo] -= dir * (push * wLo / share);
                _folkAt[hi] += dir * (push * wHi / share);
                moved = true;
            }
            KeepWithinReach(n);
            if (!moved) break;
        }
        for (int i = 0; i < n; i++)
        {
            var side = _folkAt[i] - _folkBase[i];
            if (side.LengthSquared() < 1e-10f) continue;
            if (side.Length() > MostSidestep) side = Vector2.Normalize(side) * MostSidestep;
            ref var t = ref world.Get<Transform>(_folk[i].Entity);
            t.Position += new Vector3(side.X, 0f, side.Y);
            t.IsDirty = true;
            _folk[i].Sidestep = side;
        }
    }
}
