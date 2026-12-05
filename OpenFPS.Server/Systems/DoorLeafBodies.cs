using System.Numerics;
using OpenFPS.Physics;

namespace OpenFPS.Server.Systems;

/// <summary>
/// The swinging door leaves of a map that are moving as bodies (docs/PHYSICS_BOUNDARY.md 18.19). A leaf is made when something
/// starts it moving and dropped when it has come to rest, so standing leaves cost nothing; at rest it is its kinematic mesh.
/// <see cref="DoorSystem"/> sets what drives each leaf before the tick and reads where it got to; the body world turns it in
/// between, so a leaf lags its drive by a tick.
/// </summary>
public sealed class DoorLeafBodies : IDisposable
{
    /// <summary>One leaf in the world: its body, and what a hand does to it.</summary>
    public sealed class Live
    {
        public required HingedLeaf Leaf;
        /// <summary>Where the hand's path is, as an openness 0 to 1.</summary>
        public double Path;
        /// <summary>The speed this hand will bring the free edge up to the latch at, m/s (a person shuts a door differently each time).</summary>
        public double HandLatchSpeed;
        public bool Quieted;
        /// <summary>+1 opening, -1 shutting, 0 not yet driven.</summary>
        public int Dir;
    }

    private readonly BodyWorld _world;
    private readonly PieceBodies _pieces;
    private readonly HingedLeafKit _kit;
    private readonly Dictionary<int, Live> _live = new();

    public DoorLeafBodies(BodyWorld world, PieceBodies pieces)
    {
        _world = world;
        _pieces = pieces;
        _kit = new HingedLeafKit(world);
    }

    public int Count => _live.Count;

    public bool TryGet(int entityId, out Live live) => _live.TryGetValue(entityId, out live!);

    public Live Make(int entityId, Vector3 hinge, Vector3 centre, float shutYaw, float sign, float swing, float openness,
                     Vector3 halfSize, float massKg, string material)
    {
        Drop(entityId);
        var leaf = new HingedLeaf(_kit, hinge, centre, shutYaw, sign, swing, openness, halfSize, massKg, material);
        var live = new Live { Leaf = leaf, Path = openness };
        _live[entityId] = live;
        Quiet(entityId, live);
        return live;
    }

    /// <summary>The leaf's own mesh stays off its box; the mesh may arrive a tick after the leaf is wanted.</summary>
    public void Quiet(int entityId, Live live)
    {
        if (live.Quieted) return;
        var bodies = _pieces.LeafBodies(entityId);
        if (bodies.Count == 0) return;
        _kit.Quiet(bodies);
        live.Quieted = true;
    }

    public void Drop(int entityId)
    {
        if (!_live.Remove(entityId, out var live)) return;
        live.Leaf.Dispose();
    }

    /// <summary>Whether <paramref name="p"/> is within <paramref name="margin"/> of the ground a moving leaf sweeps (a disc about its hinge).</summary>
    public bool Near(Vector3 p, float margin)
    {
        foreach (var live in _live.Values)
        {
            var d = p - live.Leaf.Hinge;
            if (MathF.Abs(d.Y) > 2.5f) continue;
            float reach = (float)live.Leaf.WidthMetres + margin;
            if (d.X * d.X + d.Z * d.Z <= reach * reach) return true;
        }
        return false;
    }

    /// <summary>Before each step: what turns each leaf.</summary>
    public void Drive()
    {
        foreach (var live in _live.Values) live.Leaf.BeforeStep();
    }

    /// <summary>After the tick: where each leaf got to, and whether it latched.</summary>
    public void Observe()
    {
        foreach (var live in _live.Values) live.Leaf.Observe();
    }

    public void Dispose()
    {
        foreach (var live in _live.Values) live.Leaf.Dispose();
        _live.Clear();
    }
}
