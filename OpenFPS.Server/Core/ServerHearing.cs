using Arch.Core;
using OpenFPS.Acoustics;
using OpenFPS.Common;
using OpenFPS.Geometry;

namespace OpenFPS.Server.Core;

/// <summary>
/// The server's hearing, one per map, made from its own fixed things: the same solids, rooms, openings and
/// doors a client builds its sound world from, so a walker hears what a player would. It is read-only over
/// the snapshot it was made with; a change to the fixed geometry or a door's swing, or a flood of its rooms landing,
/// starts a new one in the background, and the last good one answers until it lands.
/// </summary>
public sealed class ServerHearing
{
    private sealed class Entry
    {
        public (long Geometry, long Rooms) Key = (long.MinValue, long.MinValue);
        public Hearing? Hearing;
        public Sight? Sight;
        public (long Geometry, long Rooms) BuildingKey = (long.MinValue, long.MinValue);
        public Task? Build;
        public long LandedMs = long.MinValue;
    }

    /// <summary>How long a new hearing waits after the last one landed. NPCs swing the city's doors every few seconds and
    /// each swing asked for a new one, so the regions were made again back to back (0.7 to 1.2 s each, a core held on an
    /// empty server, 2026-12-10); the last good one answers in between, as it does while one is being made.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(5);

    private readonly MapManager _maps;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public ServerHearing(MapManager maps) => _maps = maps;

    /// <summary>This map's hearing, as fresh as the last graph made. Null while the first is being made.</summary>
    public Hearing? For(string mapId)
    {
        Entry entry;
        lock (_lock) entry = _entries.TryGetValue(mapId, out var found) ? found : _entries[mapId] = new Entry();
        var key = (_maps.SoundGeometryVersion(mapId), _maps.RoomsVersion(mapId));
        if (entry.Hearing != null && entry.Key == key) return entry.Hearing;
        lock (_lock)
        {
            if (entry.Build is { IsCompleted: false }) return entry.Hearing;
            if (entry.Hearing != null && System.Environment.TickCount64 - entry.LandedMs < (long)Gap.TotalMilliseconds) return entry.Hearing;
            if (!_maps.TryGetMap(mapId, out var world, out _, out _, out _)
                || !_maps.TryGetMapData(mapId, out var data)) return entry.Hearing;
            // The entities are read on the tick thread; the regions and the graph over them are made off it. Made
            // on the tick, the city's regions held it 0.5 to 0.8 s at each door's swing, and the server dropped ticks.
            var read = Read(mapId, world);
            entry.BuildingKey = key;
            entry.Build = Task.Run(() =>
            {
                var snapshot = Snapshot(read, data, key.Item1);
                var hearing = new Hearing(snapshot);
                WarmUp(hearing, data);
                var sight = new Sight(snapshot);
                lock (_lock)
                {
                    if (entry.BuildingKey != key) return;     // a newer geometry already asked
                    entry.Hearing = hearing;
                    entry.Sight = sight;
                    entry.Key = key;
                    entry.LandedMs = System.Environment.TickCount64;
                }
            });
            return entry.Hearing;
        }
    }

    /// <summary>
    /// Asks the new hearing one question off the tick thread. The first question costs tens of milliseconds the
    /// once (code compiled on first use, first-touched tables), and the first shot's reactions were asking it on
    /// the tick; asked here, the tick finds it warm.
    /// </summary>
    private static void WarmUp(Hearing hearing, OpenFPS.Server.Repositories.MapData data)
    {
        try
        {
            // Y is height. A ring of ears near and far, so the code and tables a question touches are all warm.
            var at = new System.Numerics.Vector3(0f, 1.5f, 0f);
            var ears = new System.Numerics.Vector3[16];
            for (int i = 0; i < ears.Length; i++)
            {
                float angle = i * 0.7854f * 0.5f, reach = 4f + 8f * i;
                ears[i] = new System.Numerics.Vector3(MathF.Cos(angle) * reach, 1.6f, MathF.Sin(angle) * reach);
            }
            var into = new Heard[ears.Length];
            hearing.At(-1, at, new SourceLevel(90f, 90f, 90f), ears, into);
        }
        catch (Exception)
        {
            // only a warm-up: the real questions answer for themselves
        }
    }

    /// <summary>This map's sight, made beside its hearing from the same world. Null while the first is
    /// being made.</summary>
    public Sight? SightFor(string mapId)
    {
        For(mapId);
        lock (_lock) return _entries.TryGetValue(mapId, out var entry) ? entry.Sight : null;
    }

    /// <summary>Makes the first hearing of every loaded map whose rooms are wanted in the background (the server's
    /// start); the rest are made when first asked.</summary>
    public void Prepare()
    {
        foreach (string mapId in _maps.LoadedMapIds.ToList())
            if (_maps.RoomsWanted(mapId)) For(mapId);
    }

    /// <summary>What a hearing is made from, read from the map's entities on the tick thread.</summary>
    private sealed record Reading(List<OpenFPS.Common.Networking.EntityDefinition> Definitions, RoomCells? Rooms, TriangleWorld? Geometry,
                                  List<int> Unindexed);

    private Reading Read(string mapId, World world)
    {
        var unindexed = new List<int>();
        TriangleWorld? triangles = null;
        if (_maps.TryGetGeometry(mapId, out var geometry))
        {
            triangles = geometry.World;
            if (_maps.TryGetMap(mapId, out _, out _, out var mapGrid, out _))
                foreach (var e in mapGrid.Unindexed) unindexed.Add(e.Id);
        }
        return new Reading(EntityDefinitionFactory.StaticDefinitions(world), _maps.RoomsOf(mapId), triangles, unindexed);
    }

    /// <summary>The server's fixed things as the client would hold them, with the map's rooms, air and bounds.</summary>
    private static WorldSnapshot Snapshot(Reading read, OpenFPS.Server.Repositories.MapData data, long version)
    {
        var definitions = read.Definitions;
        var snapshot = new WorldSnapshot
        {
            AcousticMap = EntityAcoustics.GenerateRegions(definitions, data.Size, data.MinBound, data.VoxelResolution,
                                                          data.OcclusionFloor, report: false, floods: read.Rooms),
            GeometryVersion = version,
            TileMetres = data.TileMetres,
            Temperature = data.Temperature,
            Humidity = data.Humidity,
            AirPressure = data.AirPressure,
            AirAbsorptionMultiplier = data.AirAbsorptionMultiplier,
        };
        foreach (var def in definitions)
            snapshot.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
        // The static solids as triangles, as the client holds them: a ray tests the tiles, not every box.
        if (read.Geometry != null)
        {
            snapshot.Geometry = read.Geometry;
            foreach (int id in read.Unindexed) snapshot.UnindexedStatics.Add(id);
        }
        // The fixed solids in the static grid a client has, for the box path (no triangle world).
        var grid = new SpatialGrid<int>(10f, 400);
        foreach (var def in definitions)
            if (def.Type == OpenFPS.Common.Components.EntityType.StaticObject && !def.Moves && def.Collider.IsSolid)
                grid.AddOverlapping(def.Transform.Position, def.Collider.Size, def.Transform.Rotation, def.EntityId, isStatic: true);
        snapshot.StaticGrid = grid;
        return snapshot;
    }
}
