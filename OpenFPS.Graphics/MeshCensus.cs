using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// What a scene holds, counted from C# for the lab (AudioLab --busy-street ... window=, docs/GRAPHICS.md stage 9): each mesh's
/// bounding sphere, whether it casts shadows and what kind of thing it is, and each spot's cone. Off unless a scene is
/// given one (<see cref="Scene.Census"/>); the game never does.
/// </summary>
public sealed class MeshCensus
{
    private sealed class Mesh { public Vector3 Local, At; public float Radius; public int Triangles; public bool Casts, Skinned, Unseen, Parked; public string Kind = ""; }
    private sealed record Spot(Vector3 At, Vector3 Axis, float OuterRadians, float Reach, bool Shadows, string Kind);

    private readonly object _lock = new();
    private readonly Dictionary<int, Mesh> _meshes = new();
    private readonly Dictionary<int, Spot> _spots = new();

    internal void Added(int handle, Vector3[] positions, int indices, bool casts, bool skinned, string? kind)
    {
        if (positions.Length == 0) return;
        Vector3 lo = positions[0], hi = positions[0];
        foreach (var p in positions) { lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
        var centre = (lo + hi) * 0.5f;
        lock (_lock)
            _meshes[handle] = new Mesh { Local = centre, At = centre, Radius = (hi - lo).Length() * 0.5f, Triangles = indices / 3, Casts = casts, Skinned = skinned, Kind = kind ?? "other" };
    }

    internal void Placed(int handle, Vector3 position, Quaternion rotation)
    {
        lock (_lock)
            if (_meshes.TryGetValue(handle, out var m)) { m.At = position + Vector3.Transform(m.Local, rotation); m.Parked = position == Scene.ParkedAt; }
    }

    internal void Removed(int handle) { lock (_lock) _meshes.Remove(handle); }

    // A body's shadow alone is its own kind, and never in the view.
    internal void Casts(int handle, bool casts)
    {
        lock (_lock)
            if (_meshes.TryGetValue(handle, out var m)) m.Casts = casts;
    }

    internal void ShadowOnly(int handle)
    {
        lock (_lock)
            if (_meshes.TryGetValue(handle, out var m)) { m.Kind = "shadow"; m.Unseen = true; }
    }

    internal void Spotted(int id, Vector3 at, Vector3 axis, float outerRadians, float reach, bool shadows, string? kind)
    {
        lock (_lock) _spots[id] = new Spot(at, Vector3.Normalize(axis), outerRadians, reach, shadows, kind ?? "other");
    }

    internal void SpotRemoved(int id) { lock (_lock) _spots.Remove(id); }

    /// <summary>A kind's meshes: all, those in view, those casting shadows, the triangles of all, and those parked out of every pass.</summary>
    public readonly record struct KindCount(int Meshes, int InView, int Casting, long Triangles, int Parked = 0);

    /// <summary>One shadowed spot's pass: how many shadow casters its cone holds, and their triangles.</summary>
    public readonly record struct Pass(string Kind, int Casters, int Triangles, IReadOnlyDictionary<string, int> ByKind);

    /// <summary>
    /// Counts from an eye looking along <paramref name="forward"/>: each kind's meshes (a mesh whose sphere is in the view's
    /// cone, 60 degrees tall at 16:10, is "in view": an upper bound, as nothing is culled against the real frustum or occluded),
    /// and for each spot with shadows the meshes that cast shadows whose sphere meets its cone and reach.
    /// </summary>
    public (SortedDictionary<string, KindCount> Kinds, List<Pass> Passes, int Spots) Count(Vector3 eye, Vector3 forward)
    {
        var kinds = new SortedDictionary<string, KindCount>(StringComparer.Ordinal);
        var passes = new List<Pass>();
        float half = MathF.Atan(MathF.Tan(30f * MathF.PI / 180f) * MathF.Sqrt(1f + 1.6f * 1.6f));
        forward = Vector3.Normalize(forward);
        lock (_lock)
        {
            foreach (var m in _meshes.Values)
            {
                kinds.TryGetValue(m.Kind, out var k);
                bool seen = !m.Unseen && InCone(m, eye, forward, half, 2000f);
                kinds[m.Kind] = new KindCount(k.Meshes + 1, k.InView + (seen ? 1 : 0), k.Casting + (m.Casts && !m.Parked ? 1 : 0), k.Triangles + m.Triangles, k.Parked + (m.Parked ? 1 : 0));
            }
            foreach (var s in _spots.Values)
            {
                if (!s.Shadows) continue;
                int n = 0, tris = 0;
                var byKind = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var m in _meshes.Values)
                    if (m.Casts && InCone(m, s.At, s.Axis, s.OuterRadians, s.Reach))
                    {
                        n++; tris += m.Triangles;
                        byKind[m.Kind] = byKind.GetValueOrDefault(m.Kind) + 1;
                    }
                passes.Add(new Pass(s.Kind, n, tris, byKind));
            }
            return (kinds, passes, _spots.Count);
        }
    }

    private static bool InCone(Mesh m, Vector3 apex, Vector3 axis, float halfAngle, float reach)
    {
        var to = m.At - apex;
        float d = to.Length();
        if (d - m.Radius > reach) return false;
        if (d <= m.Radius) return true;
        float angle = MathF.Acos(Math.Clamp(Vector3.Dot(to / d, axis), -1f, 1f));
        return angle - MathF.Asin(Math.Min(1f, m.Radius / d)) <= halfAngle;
    }
}
