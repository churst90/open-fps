using System.Diagnostics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Environment;
using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Physics;

namespace OpenFPS.Server.Systems;

/// <summary>
/// The server's leaf-litter layer (docs/PHYSICS_BOUNDARY.md 5.3 and 18.20, decisions 5 and 6): seeded once per map
/// from the land cover its ground tiles carry (Foliage becomes dry broadleaf litter) and from the crowns, hedges and
/// woods standing on it, and stepped once a second, not every tick. The grid is built and stepped off the tick
/// thread; the step is arithmetic over the litter cells and one air sample per 64 m of ground. The server owns what
/// lies where; each client seeds the same layer from the same map data, and no layer or air goes on the wire.
/// </summary>
public sealed class LitterSystem
{
    /// <summary>Whether the server keeps the layer: OPENFPS_MOVING_AIR=1, the lever the clients' readers use.</summary>
    public static readonly bool Running = System.Environment.GetEnvironmentVariable("OPENFPS_MOVING_AIR") == "1";

    /// <summary>How often the layer is stepped, s: litter moves at metres a second.</summary>
    public const float StepSeconds = 1f;

    private sealed class MapLitter
    {
        public LitterField? Field;
        public Task<LitterField>? Seeding;
        public Task? Stepping;
        public float Waited;
        public double LastStepMs;
    }

    private readonly Dictionary<string, MapLitter> _maps = new(StringComparer.Ordinal);

    /// <summary>A map's layer, once its ground has been seeded; null before.</summary>
    public LitterField? Of(string mapId) => _maps.TryGetValue(mapId, out var m) ? m.Field : null;

    /// <summary>The map's last step, ms: the cost, and what a test reads.</summary>
    public double LastStepMs(string mapId) => _maps.TryGetValue(mapId, out var m) ? m.LastStepMs : 0;

    /// <summary>Seeds a map now, on the calling thread: for a server that wants the layer before the
    /// first tick, and for tests.</summary>
    public LitterField SeedNow(string mapId, World world)
    {
        if (!_maps.TryGetValue(mapId, out var m)) _maps[mapId] = m = new MapLitter();
        m.Seeding = null;
        return m.Field = LitterField.Seed(Patches(world), Sources(world));
    }

    /// <summary>
    /// One tick of a map's litter. The first call starts the seed off the tick thread; a step follows
    /// once a second, in the map's weather (the wind the clients hear, so the same gust lifts the same
    /// leaves that shake the same trees) and the air of the bodies the map moves (<paramref name="movers"/>,
    /// AirFieldSystem's), copied when a step starts.
    /// </summary>
    public void Update(string mapId, World world, in WorldEnvironmentComponent env, float rainMmPerHour,
                       double now, (double East, double North) windTravel, float dt, AirField? movers = null)
    {
        if (!_maps.TryGetValue(mapId, out var m)) _maps[mapId] = m = new MapLitter();
        if (m.Field == null)
        {
            if (m.Seeding == null)
            {
                var patches = Patches(world);
                var sources = Sources(world);
                m.Seeding = Task.Run(() => LitterField.Seed(patches, sources));
            }
            if (!m.Seeding.IsCompleted) return;
            m.Field = m.Seeding.IsCompletedSuccessfully ? m.Seeding.Result : LitterField.Seed(Array.Empty<GroundPatch>());
            m.Seeding = null;
            if (m.Field.LitterCells == 0) return;
        }

        m.Waited += dt;
        if (m.Waited < StepSeconds || m.Stepping is { IsCompleted: false }) return;
        float step = m.Waited;
        m.Waited = 0f;
        var wind = FireSystem.WindFor(env, now, windTravel);
        // A wood's layer is tens of thousands of cells, milliseconds a step: off the tick, one step at a time.
        var field = m.Field;
        var bodies = movers?.Movers.ToArray();
        m.Stepping = Task.Run(() =>
        {
            var clock = Stopwatch.StartNew();
            field.Step(wind, air: null, now, step, rainMmPerHour, bodies);
            m.LastStepMs = clock.Elapsed.TotalMilliseconds;
        });
    }

    private static readonly QueryDescription Movers = new QueryDescription().WithAll<Transform, EntityType>().WithAny<Velocity, PlayerComponent>();

    /// <summary>
    /// The vehicles' wheels over a map's leaves where they are now, at the map's clock <paramref name="now"/>, s
    /// (docs/SNOW_AND_TRACTION.md 3): they crush and throw the cells they cross at the next step. Each client rolls its
    /// own layer the same way from what the server sends it. Nothing before the layer is seeded.
    /// </summary>
    public void Roll(string mapId, World world, double now)
    {
        if (Of(mapId) is not { LitterCells: > 0 } field) return;
        world.Query(in Movers, (Entity e, ref Transform t, ref EntityType type) =>
        {
            if (type is not (EntityType.Player or EntityType.NPC) || !world.Has<SoundEmitterComponent>(e)) return;
            string sound = world.Get<SoundEmitterComponent>(e).SoundId;
            if (SnowFootprints.Of(sound, onFoot: false) is { } wheels)
                field.Roll(e.Id, now, t.Position, t.Rotation, wheels, SnowFootprints.TreadsOf(sound));
        });
        field.Rolled(now);
    }

    /// <summary>Waits for a map's step in flight: for tests.</summary>
    public void Settle(string mapId)
    {
        if (_maps.TryGetValue(mapId, out var m)) m.Stepping?.Wait();
    }

    /// <summary>The map's ground tiles as litter patches, in a stable order so two servers seed alike.</summary>
    public static List<GroundPatch> Patches(World world)
    {
        var patches = new List<GroundPatch>();
        var query = new QueryDescription().WithAll<TerrainTileComponent, Transform>();
        world.Query(in query, (Entity e, ref TerrainTileComponent t, ref Transform transform) =>
        {
            if (t.Posts < 2 || !(t.Spacing > 0f) || t.Cells.Length == 0) return;
            float size = (t.Posts - 1) * t.Spacing;
            patches.Add(new GroundPatch(transform.Position.X - size * 0.5f, transform.Position.Z - size * 0.5f,
                                        t.Posts - 1, t.Posts - 1, t.Spacing, t.Cells, t.Materials));
        });
        patches.Sort(static (a, b) => a.X0 != b.X0 ? a.X0.CompareTo(b.X0) : a.Z0.CompareTo(b.Z0));
        return patches;
    }

    /// <summary>The map's bodies of leaves (not solid, the table's leaves property) as the litter's sources, in a stable
    /// order. The seed keeps the most any source gives a cell, so the order is for tidiness, not for the answer.</summary>
    public static List<LeafSource> Sources(World world)
    {
        var sources = new List<LeafSource>();
        var query = new QueryDescription().WithAll<MaterialComponent, ColliderComponent, Transform>();
        world.Query(in query, (Entity e, ref MaterialComponent m, ref ColliderComponent c, ref Transform t) =>
        {
            if (c.IsSolid || !AcousticRegistry.IsLeaves(m.Material)) return;
            sources.Add(LeafSource.Of(t.Position, t.Rotation, c.Size));
        });
        sources.Sort(static (a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
        return sources;
    }
}
