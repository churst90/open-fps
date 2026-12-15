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

    /// <summary>
    /// How far the fixed world stands from a shut leaf's middle, metres, toward its hinge, toward its free edge, up and down:
    /// the jambs, head and floor of its opening, or infinity where nothing fixed is within reach. Asked just off both faces,
    /// so the leaf's own mesh is not what answers.
    /// </summary>
    public (float Hinge, float Free, float Head, float Floor) Opening(Vector3 middle, Quaternion shut, float hingeSide, float halfThick,
                                                          float across, float up)
    {
        var x = Vector3.Transform(Vector3.UnitX, shut) * hingeSide;
        var z = Vector3.Transform(Vector3.UnitZ, shut);
        float hinge = float.PositiveInfinity, free = float.PositiveInfinity, head = float.PositiveInfinity, floor = float.PositiveInfinity;
        for (int face = -1; face <= 1; face += 2)
        {
            var from = middle + z * (face * (halfThick + 0.02f));
            hinge = MathF.Min(hinge, Fixed(from, x * across));
            free = MathF.Min(free, Fixed(from, -x * across));
            head = MathF.Min(head, Fixed(from, Vector3.UnitY * up));
            floor = MathF.Min(floor, Fixed(from, -Vector3.UnitY * up));
        }
        return (hinge, free, head, floor);
    }

    /// <summary>How far down from <paramref name="hinge"/>'s height the highest fixed floor under a leaf's swing stands,
    /// metres: out of the doorway the floor's finish (carpet, tile, a pavement) is higher than the slab under the leaf.</summary>
    public float FloorUnderSwing(Vector3 hinge, float shutYaw, float sign, float swingRadians, float hingeSide, float width, float down)
    {
        float floor = float.PositiveInfinity;
        for (int a = 1; a <= SweepSteps; a++)
        {
            var along = Vector3.Transform(new Vector3(-hingeSide, 0f, 0f),
                                          Quaternion.CreateFromYawPitchRoll(shutYaw + sign * swingRadians * a / SweepSteps, 0f, 0f));
            for (int r = 1; r <= SweepSteps; r++)
                floor = MathF.Min(floor, Fixed(hinge + along * (width * r / SweepSteps), -Vector3.UnitY * down));
        }
        return floor;
    }

    /// <summary>Angles and radii a swing is sampled at; the first angle is a quarter swing, clear of the leaf's own mesh.</summary>
    private const int SweepSteps = 4;

    private float Fixed(Vector3 from, Vector3 along)
        => _world.CastRay(from, along, -1, out var hit) && _world.MotionOf(hit.Body) == BodyMotion.Static
            ? hit.Fraction * along.Length()
            : float.PositiveInfinity;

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
