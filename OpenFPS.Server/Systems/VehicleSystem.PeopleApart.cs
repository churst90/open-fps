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

    /// <summary>How fast a person drifts back to their line when nobody is in the way, metres a second.</summary>
    private const float DriftBack = 0.8f;

    private const int ApartPasses = 24;

    /// <summary>How far along a line people begin to make room for each other, metres: wider than touching, so two who meet
    /// ease apart across the pavement over a step or two instead of jumping at the moment they touch.</summary>
    private const float EaseAlong = 1.2f;

    private readonly List<DemoVehicle> _folk = new();
    private readonly List<(int Lo, int Hi)> _near = new();
    private Vector2[] _folkBase = Array.Empty<Vector2>();
    private Vector2[] _folkAt = Array.Empty<Vector2>();
    private Vector2[] _folkAcross = Array.Empty<Vector2>();
    private bool[] _folkHeld = Array.Empty<bool>();
    private int[] _folkOrder = Array.Empty<int>();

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
            _folkHeld = new bool[size]; _folkOrder = new int[size];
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
                // Within a hand's breadth of the line counts as on it, so noise in the last bits does not flip a pair's side.
                float delta = l > -0.02f ? need - MathF.Max(l, 0f) : -need - l;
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
                float wLo = _folkHeld[lo] ? 0f : 1f, wHi = _folkHeld[hi] ? 0f : 1f;
                float share = wLo + wHi;
                if (share == 0f) continue;
                float push = D - dist;
                _folkAt[lo] -= dir * (push * wLo / share);
                _folkAt[hi] += dir * (push * wHi / share);
                moved = true;
            }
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
