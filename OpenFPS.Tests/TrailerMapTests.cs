using System.Numerics;
using System.Text.Json;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace OpenFPS.Tests;

/// <summary>
/// A map's own TrailerPreset field (docs/TRAILER.md section 3, stage 3): spawn attaches the named
/// trailer, refuses an unknown preset with a log, and the load refusal for a shuttle whose turn is in place.
/// </summary>
public class TrailerMapTests
{
    private const string MapId = "map_field_test";

    private sealed class Rig : IDisposable
    {
        public readonly string Dir;
        public readonly MapManager Maps;
        public readonly World World;
        public readonly VehicleSystem Vehicles = new();

        public Rig(MapData map, bool spawn = true)
        {
            Dir = Path.Combine(Path.GetTempPath(), "openfps-trailermap-" + Guid.NewGuid().ToString("N"));
            string mapsDir = Path.Combine(Dir, "maps");
            Directory.CreateDirectory(mapsDir);
            File.WriteAllText(Path.Combine(mapsDir, MapId + ".json"), JsonSerializer.Serialize(map, MapRepository.JsonOptions));
            var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
            Maps = new MapManager(new MapRepository(mapsDir), prefabs);
            Maps.Initialize();
            Assert.True(Maps.TryGetMap(MapId, out World world, out _, out _, out _));
            World = world;
            if (spawn) Vehicles.Spawn(Maps);
        }

        public Entity Named(string name)
        {
            Entity found = Entity.Null;
            World.Query(new QueryDescription().WithAll<NameComponent>(), (Entity e, ref NameComponent n) =>
            {
                if (n.Name == name) found = e;
            });
            Assert.NotEqual(Entity.Null, found);
            return found;
        }

        public void Dispose()
        {
            try { World.Destroy(World); } catch { }
            Maps.Shutdown();
            try { Directory.Delete(Dir, true); } catch { }
        }
    }

    private static MapData TrackMap(params VehicleData[] vehicles) => new()
    {
        Id = MapId, Name = MapId,
        MinBound = new Vector3(-300, -10, -300), MaxBound = new Vector3(300, 50, 300),
        GroundPrefab = "asphalt_road",
        StreetLife = new StreetLifeData(),
        Vehicles = vehicles.ToList(),
        Tracks = new List<TrackData>
        {
            new()
            {
                Id = "loop", WidthMetres = 12f,
                Waypoints = Enumerable.Range(0, 48).Select(k =>
                {
                    double a = 2 * Math.PI * k / 48;
                    return new Vector3((float)(60 * Math.Sin(a)), 0.05f, (float)(60 * Math.Cos(a)));
                }).ToList(),
            },
        },
    };

    private static VehicleData LoopTruck(string name, string? trailer) => new()
    {
        Name = name, Preset = "diesel_truck", Track = "loop", TopSpeedKmh = 30f, CorneringG = 0.5f,
        AccelerationMps2 = 1.5f, BrakingMps2 = 2.5f, TrailerPreset = trailer,
    };

    private static VehicleData ShuttleTruck(string name, string? trailer) => new()
    {
        Name = name, Preset = "diesel_truck",
        RoadStart = new Vector3(0f, 0.15f, -60f), RoadEnd = new Vector3(0f, 0.15f, 60f),
        SpeedsKmh = new[] { 20f }, AccelerationMps2 = 1.5f, BrakingMps2 = 2.5f, TrailerPreset = trailer,
    };

    private static RoadData Road(string id, Vector3 a, Vector3 b) => new()
    {
        Id = id, Name = id, Centreline = { a, b }, WidthMetres = 7f,
        Lanes =
        {
            new LaneData { OffsetMetres = 1.75f, Direction = 1, WidthMetres = 3.5f },
            new LaneData { OffsetMetres = -1.75f, Direction = -1, WidthMetres = 3.5f },
        },
    };

    private static JunctionData Junction(string id, float x, float z) => new()
    {
        Id = id, Name = id, Position = new Vector3(x, 0.05f, z), RadiusMetres = 8f,
    };

    private static MapData RouteMap(params VehicleData[] vehicles)
    {
        const float L = 80f;
        Vector3 P(float x, float z) => new(x, 0.05f, z);
        return new MapData
        {
            Id = MapId, Name = MapId,
            MinBound = new Vector3(-200, -10, -200), MaxBound = new Vector3(200, 50, 200),
            GroundPrefab = "asphalt_road",
            StreetLife = new StreetLifeData(),
            Vehicles = vehicles.ToList(),
            Entities = new(),
            Roads = new List<RoadData>
            {
                Road("west", P(-L, -L), P(-L, L)), Road("north", P(-L, L), P(L, L)),
                Road("east", P(L, -L), P(L, L)), Road("south", P(-L, -L), P(L, -L)),
            },
            Junctions = new List<JunctionData>
            {
                Junction("sw", -L, -L), Junction("nw", -L, L), Junction("ne", L, L), Junction("se", L, -L),
            },
        };
    }

    private static VehicleData LoopRouteTruck(string name, string? trailer) => new()
    {
        Name = name, Preset = "diesel_truck", TopSpeedKmh = 30f, CorneringG = 0.5f, GripG = 0.7f,
        AccelerationMps2 = 1.5f, BrakingMps2 = 2.5f, TrailerPreset = trailer,
        Route = new RouteData { Via = new List<string> { "sw", "nw", "ne", "se" } },
    };

    private sealed class Capture : ILogEventSink, IDisposable
    {
        private readonly List<LogEvent> _events = new();
        private readonly ILogger _before;
        public IReadOnlyList<LogEvent> Events { get { lock (_events) return _events.ToList(); } }
        public Capture()
        {
            _before = Log.Logger;
            Log.Logger = new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(this).CreateLogger();
        }
        public void Emit(LogEvent e) { lock (_events) _events.Add(e); }
        public void Dispose() => Log.Logger = _before;
    }

    /// <summary>A map's vehicle names a trailer and spawn attaches that trailer entity behind it.</summary>
    [Fact]
    public void TheMapTrailerFieldAttachesTheNamedTrailerAtSpawn()
    {
        using var r = new Rig(TrackMap(LoopTruck("Map truck", "dry_van_48")));
        var tractor = r.Named("Map truck");
        Assert.True(VehicleSystem.TryGetTrailer(r.World, tractor, out var trailer));
        Assert.True(r.World.IsAlive(trailer));
        var component = r.World.Get<TrailerComponent>(trailer);
        Assert.Equal("dry_van_48", component.Preset);
        Assert.Equal(tractor.Id, component.TowedById);
        var extents = r.Vehicles.ExtentsAndGapForTest(MapId).Single(e => e.Name == "Map truck");
        Assert.Equal(4.25f, extents.FrontMetres, 3);
        Assert.Equal(16.343f, extents.RearMetres, 3);
    }

    /// <summary>A map shuttle whose turn is in place loads bobtail: one warning, no trailer entity.</summary>
    [Fact]
    public void AShuttleNamingATrailerLoadsBobtailWithOneWarning()
    {
        using var capture = new Capture();
        using var r = new Rig(TrackMap(ShuttleTruck("Tunnel truck", "dry_van_48")));
        var tractor = r.Named("Tunnel truck");
        Assert.False(VehicleSystem.TryGetTrailer(r.World, tractor, out _));
        int trailers = 0;
        r.World.Query(new QueryDescription().WithAll<TrailerComponent>(), (ref TrailerComponent _) => trailers++);
        Assert.Equal(0, trailers);
        var warnings = capture.Events.Where(e => e.Level == LogEventLevel.Warning).Select(e => e.RenderMessage()).ToList();
        var warning = Assert.Single(warnings);
        Assert.Contains("turns in place", warning);
        var extents = r.Vehicles.ExtentsAndGapForTest(MapId).Single(e => e.Name == "Tunnel truck");
        Assert.Equal(4.25f, extents.RearMetres, 3);
    }

    /// <summary>A map vehicle on a closed route loads with the trailer its map names.</summary>
    [Fact]
    public void AClosedRouteNamingATrailerLoadsWithItsTrailer()
    {
        using var r = new Rig(RouteMap(LoopRouteTruck("Loop truck", "dry_van_48")));
        var tractor = r.Named("Loop truck");
        Assert.True(VehicleSystem.TryGetTrailer(r.World, tractor, out var trailer));
        Assert.True(r.World.IsAlive(trailer));
        Assert.Equal("dry_van_48", r.World.Get<TrailerComponent>(trailer).Preset);
        Assert.Equal(tractor.Id, r.World.Get<TrailerComponent>(trailer).TowedById);
        var extents = r.Vehicles.ExtentsAndGapForTest(MapId).Single(e => e.Name == "Loop truck");
        Assert.Equal(4.25f, extents.FrontMetres, 3);
        Assert.Equal(16.343f, extents.RearMetres, 3);
    }

    /// <summary>The shipped city's Tunnel truck carries the dry van on its own closed loop, through the
    /// tunnel, with every bend above the 15 m the trailer refuses a tighter turn for.</summary>
    [Fact]
    public void TheCityTunnelTruckHasItsTrailerOnALoopWhoseCornersAreAllOver15Metres()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        try
        {
            maps.Initialize();
            Assert.True(maps.TryGetMapData("city", out var city));
            var vd = Assert.Single(city.Vehicles!, v => v.Name == "Tunnel truck");
            Assert.Equal("dry_van_48", vd.TrailerPreset);
            Assert.Null(vd.Route);
            Assert.False(string.IsNullOrWhiteSpace(vd.Track));
            var track = Assert.Single(city.Tracks!, t => t.Id == vd.Track);
            Assert.True(track.Waypoints.Count >= 3);
            Assert.Contains(track.Waypoints, p => MathF.Abs(p.X) <= 6f && p.Z >= -300f && p.Z <= -200f);

            var vehicles = new VehicleSystem();
            var tractor = vehicles.SpawnOne(maps, null, "city", vd);
            Assert.NotEqual(Entity.Null, tractor);
            Assert.True(maps.TryGetMap("city", out World world, out _, out _, out _));
            Assert.True(VehicleSystem.TryGetTrailer(world, tractor, out var trailer));
            Assert.Equal("dry_van_48", world.Get<TrailerComponent>(trailer).Preset);

            var w = track.Waypoints;
            int n = w.Count;
            int bends = 0;
            double tightest = double.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = w[(i + n - 1) % n], b = w[i], c = w[(i + 1) % n];
                double cross = Math.Abs((b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z));
                if (cross < 1e-9) continue;                      // a straight
                double ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c), ca = Vector3.Distance(c, a);
                double radius = ab * bc * ca / (2.0 * cross);
                Assert.True(radius > 15.0, $"the loop bends to {radius:F2} m at waypoint {i} ({b.X:F1}, {b.Z:F1})");
                bends++;
                tightest = Math.Min(tightest, radius);
            }
            Assert.True(bends > 0, "the loop has no corner at all");
            Assert.True(tightest > 15.0);
        }
        finally { maps.Shutdown(); }
    }

    /// <summary>An unknown trailer preset is refused with a warning and the vehicle still loads bobtail.</summary>
    [Fact]
    public void AnUnknownTrailerPresetIsRefusedWithALogAndTheVehicleStillLoads()
    {
        using var capture = new Capture();
        using var r = new Rig(TrackMap(LoopTruck("Map truck", "no_such_trailer")));
        var tractor = r.Named("Map truck");
        Assert.False(VehicleSystem.TryGetTrailer(r.World, tractor, out _));
        int trailers = 0;
        r.World.Query(new QueryDescription().WithAll<TrailerComponent>(), (ref TrailerComponent _) => trailers++);
        Assert.Equal(0, trailers);
        var warnings = capture.Events.Where(e => e.Level == LogEventLevel.Warning).Select(e => e.RenderMessage()).ToList();
        Assert.True(warnings.Any(w => w.Contains("no_such_trailer") && w.Contains("is not known")),
                    "warnings: " + string.Join(" || ", warnings));
        var extents = r.Vehicles.ExtentsAndGapForTest(MapId).Single(e => e.Name == "Map truck");
        Assert.Equal(4.25f, extents.FrontMetres, 3);
        Assert.Equal(4.25f, extents.RearMetres, 3);
    }
}
