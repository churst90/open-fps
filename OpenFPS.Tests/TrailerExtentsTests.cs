using System.Numerics;
using System.Text.Json;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;

namespace OpenFPS.Tests;

/// <summary>
/// Traffic extents (docs/TRAILER.md section 3, stage 3): the gap is anchored on a vehicle's origin
/// plus its front and rear extents, half its own length for a car or a bobtail and with the trailer's
/// rear behind the tractor when hitched.
/// </summary>
public class TrailerExtentsTests
{
    private const string MapId = "extents_test";

    private sealed class Rig : IDisposable
    {
        public readonly string Dir;
        public readonly MapManager Maps;
        public readonly World World;
        public readonly VehicleSystem Vehicles = new();

        public Rig(params VehicleData[] vehicles)
        {
            Dir = Path.Combine(Path.GetTempPath(), "openfps-extents-" + Guid.NewGuid().ToString("N"));
            string mapsDir = Path.Combine(Dir, "maps");
            Directory.CreateDirectory(mapsDir);
            var map = new MapData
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
                        Waypoints = Enumerable.Range(0, 64).Select(k =>
                        {
                            double a = 2 * Math.PI * k / 64;
                            return new Vector3((float)(100 * Math.Sin(a)), 0.05f, (float)(100 * Math.Cos(a)));
                        }).ToList(),
                    },
                },
            };
            File.WriteAllText(Path.Combine(mapsDir, MapId + ".json"), JsonSerializer.Serialize(map, MapRepository.JsonOptions));
            var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
            Maps = new MapManager(new MapRepository(mapsDir), prefabs);
            Maps.Initialize();
            Assert.True(Maps.TryGetMap(MapId, out World world, out _, out _, out _));
            World = world;
            Vehicles.Spawn(Maps);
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

        public (float Front, float Rear, float Gap) Of(string name)
        {
            var row = Vehicles.ExtentsAndGapForTest(MapId).Single(r => r.Name == name);
            return (row.FrontMetres, row.RearMetres, row.Gap);
        }

        public void Dispose()
        {
            try { World.Destroy(World); } catch { }
            Maps.Shutdown();
            try { Directory.Delete(Dir, true); } catch { }
        }
    }

    private static VehicleData OnLoop(string name, string preset, float start) => new()
    {
        Name = name, Preset = preset, Track = "loop", TopSpeedKmh = 40f, CorneringG = 0.5f,
        StartOffsetMetres = start,
    };

    private static readonly float TruckHalf = 0.5f * MachineRegistry.VehicleFor("diesel_truck").LengthMetres;
    private static readonly float CarHalf = 0.5f * MachineRegistry.VehicleFor("i4_economy").LengthMetres;
    private static readonly float CombinationRear =
        TrailerGeometry.BodyCentreBehindKingpinMetres - TrailerGeometry.RearZ - TrailerGeometry.TractorKingpinZ;

    [Fact]
    public void ACarGapIsAnchoredOnItsOriginPlusHalfItsLengths()
    {
        using var r = new Rig(OnLoop("Follower", "i4_economy", 0f), OnLoop("Lead", "i4_economy", 50f));
        var lead = r.Of("Lead");
        var follow = r.Of("Follower");
        Assert.Equal(CarHalf, lead.Front, 3);
        Assert.Equal(CarHalf, lead.Rear, 3);
        Assert.Equal(CarHalf, follow.Front, 3);
        Assert.Equal(CarHalf, follow.Rear, 3);
        Assert.Equal("Lead", r.Vehicles.ExtentsAndGapForTest(MapId).Single(x => x.Name == "Follower").Lead);
        Assert.Equal(50f - lead.Rear - follow.Front, follow.Gap, 3);
    }

    [Fact]
    public void ABobtailTruckGapUsesHalfItsOwnLengthAtBothEnds()
    {
        using var r = new Rig(OnLoop("Follower", "i4_economy", 0f), OnLoop("Bobtail", "diesel_truck", 50f));
        var bobtail = r.Of("Bobtail");
        var follow = r.Of("Follower");
        Assert.Equal(TruckHalf, bobtail.Front, 3);
        Assert.Equal(TruckHalf, bobtail.Rear, 3);
        Assert.Equal(4.25f, bobtail.Front, 4);
        Assert.Equal(4.25f, bobtail.Rear, 4);
        Assert.Equal(50f - bobtail.Rear - follow.Front, follow.Gap, 3);
    }

    [Fact]
    public void ACombinationFollowerUsesItsTractorNoseNotHalfTheWholeCombination()
    {
        using var r = new Rig(OnLoop("Follower", "diesel_truck", 0f), OnLoop("Lead", "i4_economy", 50f));
        var trailer = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Named("Follower"), "dry_van_48");
        Assert.NotEqual(Entity.Null, trailer);
        var combo = r.Of("Follower");
        var lead = r.Of("Lead");
        Assert.Equal(TruckHalf, combo.Front, 3);
        Assert.Equal(CombinationRear, combo.Rear, 3);
        Assert.Equal(4.25f, combo.Front, 4);
        Assert.Equal(16.343f, combo.Rear, 3);
        Assert.Equal(50f - lead.Rear - combo.Front, combo.Gap, 3);
    }

    [Fact]
    public void ACarBehindACombinationClearstheTrailerRearBehindTheTractorOrigin()
    {
        using var r = new Rig(OnLoop("Follower", "i4_economy", 0f), OnLoop("Combination", "diesel_truck", 50f));
        var trailer = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Named("Combination"), "dry_van_48");
        Assert.NotEqual(Entity.Null, trailer);
        var combo = r.Of("Combination");
        var follow = r.Of("Follower");
        Assert.Equal(4.25f, combo.Front, 4);
        Assert.Equal(16.343f, combo.Rear, 3);
        Assert.Equal(50f - combo.Rear - follow.Front, follow.Gap, 3);
        Assert.True(follow.Gap < 50f - TruckHalf - follow.Front - 10f,
                    $"the gap {follow.Gap:F2} m did not allow for the trailer's rear");
    }

    [Fact]
    public void AttachingATrailerMovesTheRearExtentAndDetachingRestoresHalfTheLength()
    {
        using var r = new Rig(OnLoop("Truck", "diesel_truck", 0f));
        var half = r.Of("Truck");
        Assert.Equal(TruckHalf, half.Front, 3);
        Assert.Equal(TruckHalf, half.Rear, 3);
        var entity = r.Named("Truck");
        Assert.NotEqual(Entity.Null, r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, entity, "dry_van_48"));
        var hitched = r.Of("Truck");
        Assert.Equal(TruckHalf, hitched.Front, 3);
        Assert.Equal(CombinationRear, hitched.Rear, 3);
        Assert.True(r.Vehicles.DetachTrailer(r.Maps, MapId, r.World, entity));
        var detached = r.Of("Truck");
        Assert.Equal(TruckHalf, detached.Front, 3);
        Assert.Equal(TruckHalf, detached.Rear, 3);
    }

    /// <summary>The symmetric call shapes stay bit-identical for a car; the front-extent forms use the nose.</summary>
    [Fact]
    public void CrossingRulesFrontExtentFormsKeepTheSymmetricCallShapes()
    {
        for (float length = 1f; length < 25f; length += 0.37f)
        {
            float half = 0.5f * length;
            Assert.Equal(0.5f * length + 0.3f + 0.5f, CrossingRules.Reach(length, 0.3f));
            Assert.Equal(CrossingRules.Reach(length, 0.3f), CrossingRules.ReachFront(half, 0.3f));
            Assert.Equal(CrossingRules.Stand(12.5f, 0.3f, length), CrossingRules.StandFront(12.5f, 0.3f, half));
        }
        Assert.Equal(4.25f + 0.3f + 0.5f, CrossingRules.ReachFront(4.25f, 0.3f), 5);
        Assert.Equal(12.5f - 0.3f - CrossingRules.StandOffMetres - 4.25f, CrossingRules.StandFront(12.5f, 0.3f, 4.25f), 5);
    }
}
