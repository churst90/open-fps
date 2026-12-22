using System.Numerics;
using Arch.Core;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Server.Systems;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Wheels and feet pack the snow (docs/SNOW_AND_TRACTION.md 2, step 3): a few hundred passes press a lane, a thaw
/// wets it and a frost turns it to ice where the loose snow beside stays snow; new snow covers it; with no snow
/// nothing is kept. The server and a client press the same cells from the same things.
/// </summary>
public class SnowTracksTests(ITestOutputHelper output)
{
    private const float Hour = 3600f;
    private const float Moderate = 0.5f;

    /// <summary>The weather for <paramref name="hours"/> on a pack and the tracks pressed in it, as the server steps them.</summary>
    private static void Weather(SnowPack pack, SnowTracks tracks, float snowIntensity, float celsius, float hours)
    {
        float snow = snowIntensity > 0f ? Rainfall.RateFromIntensity(snowIntensity) : 0f;
        for (float t = 0f; t < hours * Hour; t += 60f)
        {
            pack.Step(snow, 0f, celsius, 60f);
            tracks.Step(pack[SnowBed.Open], pack[SnowBed.Road], celsius, 60f);
        }
    }

    /// <summary>A walker up and down the lane x = 0.5 from z = 0 to 10, <paramref name="passes"/> times at 2 m/s.</summary>
    private static double Walk(SnowTracks tracks, int passes, double time = 0)
    {
        for (int k = 0; k <= passes; k++)
        {
            tracks.Press(7, time, new Vector3(0.5f, 0f, k % 2 == 0 ? 0f : 10f), Quaternion.Identity, SnowFootprints.OnFoot);
            time += 5;
        }
        return time;
    }

    [Fact]
    public void With_no_snow_nothing_is_pressed()
    {
        var pack = new SnowPack();
        var tracks = new SnowTracks();
        Weather(pack, tracks, 0f, -5f, 0.1f);
        Assert.False(tracks.Lying);
        Walk(tracks, 10);
        Assert.Equal(0, tracks.CellCount);
        Assert.Same(SnowLying.None, SnowLying.Of(pack, null, tracks));
    }

    [Fact]
    public void A_few_hundred_passes_pack_a_lane_and_leave_the_snow_beside_it()
    {
        var pack = new SnowPack();
        var tracks = new SnowTracks();
        Weather(pack, tracks, Moderate, -5f, 1f);
        Walk(tracks, 30);
        var (tenth, _) = tracks.At(SnowBed.Open, 0.5f, 5.5f);
        Walk(tracks, 270, 1000);
        var (packed, iced) = tracks.At(SnowBed.Open, 0.5f, 5.5f);
        output.WriteLine($"packed {tenth:P0} after 30 passes, {packed:P0} after 300");
        Assert.InRange(tenth, 0.2f, 0.3f);
        Assert.InRange(packed, 0.94f, 0.96f);
        Assert.Equal(0f, iced);
        Assert.Equal((0f, 0f), tracks.At(SnowBed.Open, 2.5f, 5.5f));
        Assert.Equal("Snow", SnowLying.Of(pack, null, tracks).At("Grass", 0.5f, 5.5f));
    }

    [Fact]
    public void A_jump_presses_nothing_between()
    {
        var pack = new SnowPack();
        var tracks = new SnowTracks();
        Weather(pack, tracks, Moderate, -5f, 1f);
        tracks.Press(1, 0, Vector3.Zero, Quaternion.Identity, SnowFootprints.OnFoot);
        tracks.Press(1, 1, new Vector3(500f, 0f, 0f), Quaternion.Identity, SnowFootprints.OnFoot);
        Assert.Equal(0, tracks.CellCount);
        // The same state folded twice is one sample.
        tracks.Press(1, 2, new Vector3(502f, 0f, 0f), Quaternion.Identity, SnowFootprints.OnFoot);
        float once = tracks.At(SnowBed.Open, 501.5f, 0f).Packed;
        tracks.Press(1, 2, new Vector3(502f, 0f, 0f), Quaternion.Identity, SnowFootprints.OnFoot);
        Assert.Equal(once, tracks.At(SnowBed.Open, 501.5f, 0f).Packed);
    }

    /// <summary>
    /// The black ice of a lane: packed, wetted in a thaw and frozen overnight, it reads Ice where the loose snow beside
    /// it is still snow; the next snowfall covers it again.
    /// </summary>
    [Fact]
    public void A_thaw_then_a_frost_turns_the_packed_lane_to_ice()
    {
        var pack = new SnowPack();
        var tracks = new SnowTracks();
        Weather(pack, tracks, Moderate, -5f, 2f);
        Walk(tracks, 300);
        Weather(pack, tracks, 0f, 2f, 3f);
        var thawed = pack[SnowBed.Open];
        Weather(pack, tracks, 0f, -8f, 12f);
        var frozen = pack[SnowBed.Open];
        var lying = SnowLying.Of(pack, null, tracks);
        var (packed, iced) = tracks.At(SnowBed.Open, 0.5f, 5.5f);
        output.WriteLine($"thawed: snow {thawed.SnowMm:F2} mm water, liquid {thawed.LiquidMm:F2}; frozen: liquid {frozen.LiquidMm:F2}, ice {frozen.IceMm:F2}");
        output.WriteLine($"lane packed {packed:P0}, iced {iced:P0}: {lying.At("Grass", 0.5f, 5.5f)}; beside: {lying.At("Grass", 2.5f, 5.5f)}");
        Assert.True(thawed.LiquidMm > 0f, "the thaw left no water in the snow");
        Assert.Equal("Ice", lying.At("Grass", 0.5f, 5.5f));
        Assert.Equal("Snow", lying.At("Grass", 2.5f, 5.5f));
        Assert.Null(lying.At("Water", 0.5f, 5.5f));
        // Traffic reads the cell each wheel last pressed.
        Assert.Equal("Ice", tracks.TopUnder(7, 0, SnowBed.Open, "Snow"));
        Assert.Equal("Snow", tracks.TopUnder(8, 0, SnowBed.Open, "Snow"));

        Weather(pack, tracks, Moderate, -5f, 2f);
        Assert.Equal("Snow", SnowLying.Of(pack, null, tracks).At("Grass", 0.5f, 5.5f));
    }

    /// <summary>A driven car standing in a walked lane that has frozen meets ice under its wheels, as the grip reads it.</summary>
    [Fact]
    public void A_driven_cars_tyres_meet_the_black_ice()
    {
        const string map = "snow_tracks_black_ice";
        var world = World.Create();
        var grid = new SpatialGrid<Entity>(10f);
        try
        {
            var ground = world.Create(new Transform { Position = new Vector3(0, -0.5f, 0), Rotation = Quaternion.Identity, Scale = Vector3.One },
                new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(100, 1, 100), IsSolid = true },
                new MaterialComponent { Material = "Concrete" });
            grid.AddOverlapping(new Vector3(0, -0.5f, 0), new Vector3(100, 1, 100), ground, isStatic: true);
            var profile = MachineRegistry.VehicleFor("i4_economy");
            var car = world.Create(
                new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One },
                new DriveComponent { Preset = "i4_economy", Speed = 1f, EngineOn = true, EngineOnFor = 10f },
                new Velocity { Linear = new Vector3(0, 0, 1f) }, new MaterialComponent { Material = "Metal" },
                new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(profile.WidthMetres, profile.HeightMetres, profile.LengthMetres), IsSolid = true });
            world.Create(new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One },
                         new OccupantComponent { RootEntityId = car.Id, SeatIndex = 0, Controls = true });
            new OpenFPS.Server.Core.ServerGeometry(250f).Rebuild(world, grid);

            void Weather(float intensity, float celsius, float hours)
            {
                float snow = intensity > 0f ? Rainfall.RateFromIntensity(intensity) : 0f;
                for (float t = 0f; t < hours * Hour; t += 60f) SnowSystem.Update(map, snow, 0f, celsius, 60f);
            }
            Weather(Moderate, -5f, 2f);
            // Walkers up and down every half metre across where the car stands.
            var tracks = SnowSystem.TracksOf(map)!;
            for (int k = 0; k <= 300; k++)
                for (int lane = 0; lane < 12; lane++)
                    tracks.Press(100 + lane, k * 5, new Vector3(-3f + 0.5f * lane, 0f, k % 2 == 0 ? -5f : 5f), Quaternion.Identity, SnowFootprints.OnFoot);
            Weather(0f, 2f, 3f);
            Weather(0f, -8f, 12f);

            for (int i = 0; i < 3; i++)
                DrivingSystem.Update(world, grid, new Vector3(-50, -10, -50), new Vector3(50, 50, 50), PhysicsConstants.FixedDeltaTime, mapId: map);
            Assert.True(DrivingSystem.TryGetWheels(world, car, out var wire));
            foreach (var w in wire!) Assert.Equal("Ice", RoadSurfaces.NameOf(w.Surface));
        }
        finally { World.Destroy(world); }
    }

    [Fact]
    public void A_thaw_that_takes_the_snow_takes_the_lanes()
    {
        var pack = new SnowPack();
        var tracks = new SnowTracks();
        Weather(pack, tracks, Moderate, -5f, 0.5f);
        Walk(tracks, 20);
        Assert.True(tracks.CellCount > 0);
        Weather(pack, tracks, 0f, 10f, 48f);
        Assert.Equal(0f, pack[SnowBed.Open].SnowMm);
        Assert.Equal(0, tracks.CellCount);
        Assert.False(tracks.Lying);
    }

    [Fact]
    public void A_vehicle_presses_at_its_wheels_a_walker_at_its_feet_and_a_trailer_not_yet()
    {
        var wheels = SnowFootprints.Of("engine:i4_economy", onFoot: false)!;
        var running = MachineRegistry.VehicleFor("i4_economy").Mechanics.Running;
        Assert.Equal(4, wheels.Length);
        Assert.True(wheels[0].X < 0f && wheels[1].X > 0f && wheels[0].Y > wheels[2].Y, "front axle first, left before right");
        Assert.Equal(running.Axles[0].TrackMetres, wheels[1].X - wheels[0].X, 3);
        Assert.Same(wheels, SnowFootprints.Of("engine:i4_economy", onFoot: true));
        Assert.Same(SnowFootprints.OnFoot, SnowFootprints.Of(null, onFoot: true));
        Assert.Null(SnowFootprints.Of(null, onFoot: false));
        Assert.Null(SnowFootprints.Of("trailer:dry_van_48", onFoot: true));
    }

    /// <summary>
    /// The server presses a car's four wheel tracks and a walker's one, but not a seated rider nor a player in the air;
    /// a client fed the same states presses the same cells.
    /// </summary>
    [Fact]
    public void The_server_and_a_client_press_the_same_cells()
    {
        const string map = "snow_tracks_press";
        var world = World.Create();
        try
        {
            for (int i = 0; i < 60; i++) SnowSystem.Update(map, Rainfall.RateFromIntensity(Moderate), 0f, -5f, 60f);
            var car = world.Create(new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One },
                new Velocity(), EntityType.NPC, new SoundEmitterComponent { SoundId = "engine:i4_economy" });
            var walker = world.Create(new Transform { Position = new Vector3(10f, 0f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One },
                new Velocity(), EntityType.NPC);
            var rider = world.Create(new Transform { Position = new Vector3(20f, 0f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One },
                new Velocity(), EntityType.NPC, new OccupantComponent { RootEntityId = car.Id });
            var jumper = world.Create(new Transform { Position = new Vector3(30f, 0f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One },
                new Velocity(), EntityType.Player, new PlayerComponent { IsGrounded = false });
            var movers = new[] { car, walker, rider, jumper };

            var client = new ClientWorldState();
            client.UpdateAtmosphere(new WorldStateUpdate { Snow = SnowSystem.PackOf(map)!.Save(), Temperature = -5f });
            foreach (var e in movers)
            {
                var def = new EntityDefinition { EntityId = e.Id, Type = world.Get<EntityType>(e), Transform = world.Get<Transform>(e) };
                if (world.Has<SoundEmitterComponent>(e)) def.SoundEmitter = world.Get<SoundEmitterComponent>(e);
                if (world.Has<OccupantComponent>(e)) def.RidingEntityId = car.Id;
                client.RegisterDefinition(def);
            }

            // Twenty metres north at 10 m/s, turning a little, one state a tick.
            const int Ticks = 60;
            for (int k = 0; k <= Ticks; k++)
            {
                var states = new List<EntityState>();
                var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.004f * k);
                foreach (var e in movers)
                {
                    ref var t = ref world.Get<Transform>(e);
                    t.Position = new Vector3(t.Position.X, 0f, k * PhysicsConstants.FixedDeltaTime * 10f);
                    t.Rotation = turn;
                    var state = new EntityState { EntityId = e.Id, Transform = QuantizedTransform.FromTransform(t) };
                    if (world.Has<PlayerComponent>(e)) state.Grounding = Grounding.Airborne;
                    states.Add(state);
                }
                SnowSystem.Press(map, world, k * PhysicsConstants.FixedDeltaTime);
                client.SyncState(new ServerStateUpdate { Tick = k, States = states });
                client.UpdateInterpolation(PhysicsConstants.FixedDeltaTime, -1);
            }

            var server = SnowSystem.TracksOf(map)!;
            output.WriteLine($"server cells {server.CellCount}, client cells {client.SnowTracks.CellCount}");
            Assert.True(server.CellCount > 0);
            foreach (var (x, pressed) in new[] { (-0.7f, true), (0.7f, true), (10.2f, true), (20.2f, false), (30.2f, false) })
            {
                var s = server.At(SnowBed.Open, x, 5.5f);
                var c = client.SnowTracks.At(SnowBed.Open, x, 5.5f);
                output.WriteLine($"x {x}: server {s.Packed:F4}, client {c.Packed:F4}");
                Assert.Equal(pressed, s.Packed > 0f);
                Assert.Equal(s.Packed, c.Packed, 4);
            }
            Assert.Equal(0f, server.At(SnowBed.Open, 2.5f, 5.5f).Packed);
        }
        finally { World.Destroy(world); }
    }
}
