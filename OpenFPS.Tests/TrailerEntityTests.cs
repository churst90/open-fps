using System.Numerics;
using System.Text.Json;
using Arch.Core;
using OpenFPS.Acoustics;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace OpenFPS.Tests;

/// <summary>
/// The trailer as an entity on the wire and in the world (docs/TRAILER.md section 3, stage 2): the
/// component, its definition copy, and the server's attach, step, detach and refusal paths.
/// </summary>
public class TrailerEntityTests
{
    private const float Dt = PhysicsConstants.FixedDeltaTime;
    private const string MapId = "trailer_test";

    /// <summary>The 48 ft profile is two tandem dual axles on 295/75R22.5 tyres, eight TruckOnAsphalt tyres in all,
    /// and its level follows the same reference-plus-count law as the vehicles' rolling noise.</summary>
    [Fact]
    public void TheProfileHoldsItsEightTruckTyresOnTwoDualAxles()
    {
        var profile = TrailerProfile.ByName("dry_van_48");
        Assert.Equal(8, profile.TyreCount);
        Assert.Equal(TyreProfile.TruckOnAsphalt, profile.Tyres);
        Assert.Equal(2, profile.Axles.Count);
        Assert.Equal(TrailerGeometry.TandemAxleForwardZ, profile.Axles[0].Z);
        Assert.Equal(TrailerGeometry.TandemAxleRearZ, profile.Axles[1].Z);
        Assert.All(profile.Axles, axle =>
        {
            Assert.Equal(TrailerGeometry.WheelTrackMetres, axle.TrackMetres);
            Assert.Equal(TrailerGeometry.Tyre, axle.Tyre);
            Assert.Equal("295/75R22.5", axle.Tyre.Code);
            Assert.Equal(2, axle.TyresPerWheel);
            Assert.Equal(2, axle.Wheels);
        });
        Assert.Equal(profile.TyreCount, profile.Axles.Sum(a => a.Wheels * a.TyresPerWheel));
        float expected = TyreProfile.TruckOnAsphalt.ReferenceDb + 10f * MathF.Log10(8f);
        Assert.Equal(expected, profile.SourceLevelDb, 4);
        Assert.False(VehicleProfile.Presets.ContainsKey("dry_van_48"));
    }

    /// <summary>The definition a client is sent carries the trailer's preset and tractor.</summary>
    [Fact]
    public void TheFactoryCopiesTheTrailerComponent()
    {
        var world = World.Create();
        try
        {
            var e = world.Create(new TrailerComponent { Preset = "dry_van_48", TowedById = 17 });
            var def = EntityDefinitionFactory.From(world, e);
            Assert.Equal("dry_van_48", def.Trailer.Preset);
            Assert.Equal(17, def.Trailer.TowedById);
        }
        finally { World.Destroy(world); }
    }

    /// <summary>
    /// Attaching spawns an NPC entity of its own at the coupled pose: trailer component, solid box,
    /// sound emitter, name and identity, and no drive, seats, engine or occupant. Detaching destroys it.
    /// </summary>
    [Fact]
    public void AttachingATrailerSpawnsItsOwnEntityAndDetachingRemovesIt()
    {
        using var r = new Rig();
        var trailer = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Tractor);
        Assert.NotEqual(Entity.Null, trailer);
        Assert.True(r.World.IsAlive(trailer));
        Assert.True(VehicleSystem.TryGetTrailer(r.World, r.Tractor, out var attached));
        Assert.Equal(trailer, attached);

        var def = EntityDefinitionFactory.From(r.World, trailer);
        Assert.Equal("dry_van_48", def.Trailer.Preset);
        Assert.Equal(r.Tractor.Id, def.Trailer.TowedById);
        Assert.Equal(EntityType.NPC, r.World.Get<EntityType>(trailer));
        Assert.False(r.World.Has<DriveComponent>(trailer));
        Assert.False(r.World.Has<VehicleComponent>(trailer));
        Assert.False(r.World.Has<OccupantComponent>(trailer));

        var collider = r.World.Get<ColliderComponent>(trailer);
        Assert.True(collider.IsSolid);
        Assert.Equal(ColliderShape.Box, collider.Shape);
        Assert.Equal(new Vector3(TrailerGeometry.BodyWidthMetres, TrailerGeometry.BodyHeightMetres, TrailerGeometry.BodyLengthMetres), collider.Size);
        var emitter = r.World.Get<SoundEmitterComponent>(trailer);
        Assert.True(emitter.IsSynth);
        Assert.Equal("trailer:dry_van_48", emitter.SoundId);
        Assert.Equal(PlaybackMode.LoopOne, emitter.Mode);
        var profile = TrailerProfile.ByName("dry_van_48");
        Assert.Equal(profile.Name, r.World.Get<NameComponent>(trailer).Name);
        Assert.Equal(profile.Name, r.World.Get<IdentityComponent>(trailer).Name);
        Assert.Equal(profile.Description, r.World.Get<IdentityComponent>(trailer).Description);

        // Reset aligned straight behind the tractor: the kingpin is 2.627 m behind its origin and the
        // body centre is 6.4008 m behind the kingpin.
        var pose = r.World.Get<Transform>(trailer);
        var tractor = r.World.Get<Transform>(r.Tractor);
        Assert.Equal(tractor.Position.X, pose.Position.X, 3);
        Assert.Equal(tractor.Position.Z - (TrailerGeometry.TractorKingpinZ * -1f + TrailerGeometry.BodyCentreBehindKingpinMetres), pose.Position.Z, 3);
        Assert.Equal(Vector3.Zero, r.World.Get<Velocity>(trailer).Linear);

        Assert.True(r.Vehicles.DetachTrailer(r.Maps, MapId, r.World, r.Tractor));
        Assert.False(r.World.IsAlive(trailer));
        Assert.False(VehicleSystem.TryGetTrailer(r.World, r.Tractor, out _));
        Assert.False(VehicleSystem.TryGetTrailerWheels(r.World, trailer, out _));
    }

    /// <summary>A second attach on the same tractor is refused with a warning; the first stays hitched.</summary>
    [Fact]
    public void ASecondTrailerOnTheSameTractorIsRefusedWithALog()
    {
        using var r = new Rig();
        var first = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Tractor);
        Assert.NotEqual(Entity.Null, first);
        using var capture = new Capture();
        var second = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Tractor);
        Assert.Equal(Entity.Null, second);
        Assert.Contains(capture.Events, e => e.Level == LogEventLevel.Warning && e.RenderMessage().Contains("second attach refused"));
        Assert.True(VehicleSystem.TryGetTrailer(r.World, r.Tractor, out var still));
        Assert.Equal(first, still);
    }

    /// <summary>A traffic shuttle with no closed route turns in place, so it refuses a trailer with a log.</summary>
    [Fact]
    public void AShuttleWithNoClosedRouteRefusesATrailerWithALog()
    {
        var shuttle = new VehicleData
        {
            Name = "Tunnel truck", Preset = "diesel_truck",
            RoadStart = new Vector3(0f, 0.05f, -60f), RoadEnd = new Vector3(0f, 0.05f, 60f),
            SpeedsKmh = new[] { 20f },
        };
        using var r = new Rig(shuttle);
        r.Vehicles.Spawn(r.Maps);
        var tractor = Named(r.World, "Tunnel truck");
        using var capture = new Capture();
        var trailer = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, tractor);
        Assert.Equal(Entity.Null, trailer);
        Assert.Contains(capture.Events, e => e.Level == LogEventLevel.Warning && e.RenderMessage().Contains("turns in place"));
        int trailers = 0;
        r.World.Query(new QueryDescription().WithAll<TrailerComponent>(), (ref TrailerComponent _) => trailers++);
        Assert.Equal(0, trailers);
    }

    /// <summary>A traffic vehicle on a closed loop may pull a trailer; VehicleSystem steps it after the tractor.</summary>
    [Fact]
    public void ATrafficVehicleOnAClosedLoopPullsItsTrailer()
    {
        var truck = new VehicleData
        {
            Name = "Loop truck", Preset = "diesel_truck", Track = "loop", TopSpeedKmh = 30f,
            CorneringG = 0.5f, AccelerationMps2 = 2f, BrakingMps2 = 4f,
        };
        using var r = new Rig(truck);
        r.Vehicles.Spawn(r.Maps);
        var tractor = Named(r.World, "Loop truck");
        var trailer = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, tractor);
        Assert.NotEqual(Entity.Null, trailer);
        var before = r.World.Get<Transform>(trailer).Position;
        for (int i = 0; i < 60; i++)
        {
            r.Refresh();
            r.Vehicles.Update(MapId, r.World, Dt, null, r.Grid);
        }
        var after = r.World.Get<Transform>(trailer).Position;
        Assert.True(Vector3.Distance(before, after) > 0.5f, "the trailer did not follow the loop truck");
        Assert.True(DrivingSystem.TryGetWheels(r.World, trailer, out var wheels));
        Assert.Contains(wheels!, w => w.AngularSpeedRadPerSec > 0.5f);
    }

    /// <summary>Removing a tractor outside traffic (MapManager.DestroyEntity, not VehicleSystem.Forget)
    /// takes its trailer with it, never leaving it standing.</summary>
    [Fact]
    public void DestroyingATractorOutsideTrafficTakesItsTrailer()
    {
        using var r = new Rig();
        var trailer = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Tractor);
        Assert.NotEqual(Entity.Null, trailer);
        r.Maps.DestroyEntity(MapId, r.Tractor);
        Assert.False(r.World.IsAlive(trailer), "the trailer was left standing when its tractor was destroyed");
        Assert.False(VehicleSystem.TryGetTrailer(r.World, r.Tractor, out _));
        int trailers = 0;
        r.World.Query(new QueryDescription().WithAll<TrailerComponent>(), (ref TrailerComponent _) => trailers++);
        Assert.Equal(0, trailers);
    }

    /// <summary>Driving on, then a jump in the tractor's pose resets the follower straight behind it.</summary>
    [Fact]
    public void TheFollowerResetsOnATractorTeleport()
    {
        using var r = new Rig();
        var trailer = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Tractor);
        var start = r.World.Get<Transform>(trailer).Position;
        r.Drive(60, Vector3.UnitZ);
        Assert.True(Vector3.Distance(start, r.World.Get<Transform>(trailer).Position) > 1f, "the trailer did not follow the driven tractor");

        var target = new Vector3(120f, 0.05f, -80f);
        const float heading = 1.0f;
        ref var tt = ref r.World.Get<Transform>(r.Tractor);
        tt.Position = target;
        tt.Rotation = Quaternion.CreateFromYawPitchRoll(heading, 0f, 0f);
        tt.IsDirty = true;
        ref var drive = ref r.World.Get<DriveComponent>(r.Tractor);
        drive.Heading = heading;
        drive.Speed = 0f;
        r.World.Get<Velocity>(r.Tractor).Linear = Vector3.Zero;
        r.Step(Vector3.Zero);

        var after = r.World.Get<Transform>(trailer);
        var tractor = r.World.Get<Transform>(r.Tractor);
        var forward = new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading));
        var expected = tractor.Position - (TrailerGeometry.BodyCentreBehindKingpinMetres - TrailerGeometry.TractorKingpinZ) * forward;
        Assert.Equal(expected.X, after.Position.X, 2);
        Assert.Equal(expected.Z, after.Position.Z, 2);
        MathHelper.ToYawPitch(after.Rotation, out float trailerHeading, out _);
        Assert.Equal(heading, trailerHeading, 3);
        Assert.Equal(Vector3.Zero, r.World.Get<Velocity>(trailer).Linear);
    }

    /// <summary>
    /// The attached trailer's four positions go on the wire, through the same lookup the broadcast uses:
    /// a load from the empty mass over four dual-wheel positions, spinning at the trailer's tandem speed.
    /// </summary>
    [Fact]
    public void TrailerWheelsGoOnTheWire()
    {
        using var r = new Rig();
        var trailer = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Tractor);
        r.Drive(60, Vector3.UnitZ);
        Assert.False(r.Vehicles.TryGetWheels(MapId, trailer.Id, out _), "a trailer is not a traffic DemoVehicle");
        Assert.True(DrivingSystem.TryGetWheels(r.World, trailer, out var wheels), "the broadcast's wheel lookup missed the trailer");
        Assert.NotNull(wheels);
        Assert.Equal(TrailerGeometry.WheelPositions, wheels!.Length);
        float expectedLoad = TrailerGeometry.EmptyMassKg * PhysicsConstants.GravityOf(r.World) / TrailerGeometry.WheelPositions;
        Assert.All(wheels, w =>
        {
            Assert.InRange(w.LoadNewtons, expectedLoad - 5f, expectedLoad + 5f);
            Assert.True(w.AngularSpeedRadPerSec > 1f, $"trailer wheel spin {w.AngularSpeedRadPerSec} rad/s");
            Assert.Equal(RoadSurfaces.IndexOf(RoadSurfaces.Default), w.Surface);
            Assert.Equal(0f, w.SwivelRad);
        });
        Assert.True(VehicleSystem.TryGetTrailerWheels(r.World, trailer, out var direct));
        Assert.Same(wheels, direct);
    }

    /// <summary>
    /// At spawn the trailer box overlaps the tractor's rear, so without the tractor's aboard list
    /// VehicleStep would stop the truck dead. With it the loaded truck pulls away and the trailer follows.
    /// </summary>
    [Fact]
    public void TheTractorIgnoresItsOwnTrailerAndDrivesOn()
    {
        using var r = new Rig();
        var trailer = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Tractor);
        r.Drive(90, Vector3.UnitZ);
        var drive = r.World.Get<DriveComponent>(r.Tractor);
        var tractor = r.World.Get<Transform>(r.Tractor);
        Assert.True(drive.Speed > 4f, $"the truck was held at {drive.Speed:F2} m/s by its own trailer");
        Assert.True(tractor.Position.Z > 2f, $"the truck only moved to z={tractor.Position.Z:F2}");
        var trailerAt = r.World.Get<Transform>(trailer);
        Assert.True(trailerAt.Position.Z > 0f, "the trailer did not follow the loaded truck");
    }

    /// <summary>The trailer box is a solid filed in the grid: a player at it is blocked, and a car drives into it.</summary>
    [Fact]
    public void TheTrailerIsASolidThatBlocksPlayersAndOtherBodies()
    {
        using var r = new Rig();
        var trailer = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Tractor);
        r.Refresh();
        var t = r.World.Get<Transform>(trailer);
        var c = r.World.Get<ColliderComponent>(trailer);
        var feet = new Vector3(t.Position.X, 0f, t.Position.Z);
        var back = Vector3.Transform(new Vector3(0f, 0f, -1f), t.Rotation);
        var justInside = feet + back * (c.Size.Z * 0.5f - 0.3f);
        var clear = feet + back * (c.Size.Z * 0.5f + 1.5f);
        Assert.True(TouchesOnly(r.World, r.Grid, trailer, justInside), "a player at the trailer is not touching it");
        Assert.False(TouchesOnly(r.World, r.Grid, trailer, clear), "a player behind the trailer is inside it");

        var otherProfile = MachineRegistry.VehicleFor("i4_economy");
        var other = r.World.Create(
            new Transform { Position = new Vector3(6f, 0.05f, t.Position.Z), Rotation = Quaternion.CreateFromYawPitchRoll(-MathF.PI * 0.5f, 0f, 0f), Scale = Vector3.One },
            new DriveComponent { Preset = "i4_economy", Heading = -MathF.PI * 0.5f, Speed = 8f, EngineOn = true, EngineOnFor = 10f },
            new Velocity { Linear = new Vector3(-8f, 0f, 0f) },
            new MaterialComponent { Material = "Metal" },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(otherProfile.WidthMetres, otherProfile.HeightMetres, otherProfile.LengthMetres), IsSolid = true });
        bool struck = false;
        for (int tick = 0; tick < 30 && !struck; tick++)
        {
            r.Refresh();
            DrivingSystem.Update(r.World, r.Grid, r.Data.WalkMin, r.Data.WalkMax, Dt,
                (id, label, _) => { if (id == other.Id && label == "impact") struck = true; });
        }
        Assert.True(struck, "a car drove into the trailer and nothing was heard");
        Assert.Equal(0f, r.World.Get<DriveComponent>(other).Speed, 3);
    }

    /// <summary>A trailer body overlapping a solid is detected and logged once: stage 2's deliberate limit.</summary>
    [Fact]
    public void ATrailerOverlappingASolidIsLogged()
    {
        using var r = new Rig();
        var trailer = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Tractor);
        var at = r.World.Get<Transform>(trailer).Position;
        r.Maps.SpawnEntity(MapId, w => w.Create(
            EntityType.StaticObject,
            new Transform { Position = at + new Vector3(0f, 2f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(1f, 1f, 1f), IsSolid = true },
            new MaterialComponent { Material = "Brick" }));
        using var capture = new Capture();
        r.Step(Vector3.Zero);
        Assert.Contains(capture.Events, e => e.Level == LogEventLevel.Warning && e.RenderMessage().Contains("overlaps solid"));
    }

    /// <summary>Straight-line drive/brake/steady/drive profile for the fifth-wheel lash and its clunk.</summary>
    private static (Vector3 Position, Vector3 Velocity) ClunkTractor(float t)
    {
        float speed, z;
        if (t < 1f) { speed = 10f; z = 10f * t; }
        else if (t < 1.5f) { float u = t - 1f; speed = 10f + 2f * u; z = 10f + 10f * u + u * u; }
        else if (t < 2.5f) { float u = t - 1.5f; speed = 11f - 2f * u; z = 15.25f + 11f * u - u * u; }
        else if (t < 3f) { float u = t - 2.5f; speed = 9f; z = 25.25f + 9f * u; }
        else { float u = t - 3f; speed = 9f + 2f * u; z = 29.75f + 9f * u + u * u; }
        return (new Vector3(0f, 0.05f, z), new Vector3(0f, 0f, speed));
    }

    /// <summary>
    /// The fifth-wheel clunk is silent in steady drive, sounds once per lash reversal, sits at the tractor's
    /// fifth wheel (2.627 m behind it, 1.1938 m up) and rides with the tractor.
    /// </summary>
    [Fact]
    public void TheFifthWheelClunkIsSilentInSteadyDriveAndSoundsOncePerReversal()
    {
        using var r = new Rig();
        var trailer = r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Tractor);
        Assert.NotEqual(Entity.Null, trailer);
        var events = new List<(float T, int Id, string Label, IReadOnlyList<TransientSound> Sounds, Vector3 Expected)>();
        for (int i = 1; i <= 120; i++)
        {
            float t = i * Dt;
            var (pos, vel) = ClunkTractor(t);
            var pose = new TractorPose(pos, 0f);
            Vector3 expected = FifthWheelClunk.At(pose);
            VehicleSystem.StepAttachedTrailer(r.World, r.Tractor, pose, vel, Dt, view: null,
                heard: (id, label, sounds) => events.Add((t, id, label, sounds, expected)));
        }
        Assert.Equal(2, events.Count);
        Assert.InRange(events[0].T, 1.5f, 2.5f); // drive to brake
        Assert.InRange(events[1].T, 3f, 4f);     // brake to drive
        bool steady = events.Any(e => e.T < 1f || (e.T > 2.6f && e.T < 3f));
        Assert.False(steady, "steady drive clunked");
        foreach (var e in events)
        {
            Assert.Equal(r.Tractor.Id, e.Id);
            Assert.Equal("fifth wheel", e.Label);
            Assert.NotEmpty(e.Sounds);
            foreach (var s in e.Sounds)
            {
                Assert.True(s.OnBody, "the clunk did not ride with the tractor");
                Assert.Equal(new Vector3(0f, TrailerGeometry.FifthWheelHeightMetres, TrailerGeometry.TractorKingpinZ), s.BodyOffset);
                Assert.Equal(e.Expected.X, s.Position.X, 4);
                Assert.Equal(e.Expected.Y, s.Position.Y, 4);
                Assert.Equal(e.Expected.Z, s.Position.Z, 4);
            }
        }
        // The clunk really is at the fifth wheel, 2.627 m behind the tractor origin and 1.1938 m up.
        var first = events[0];
        Assert.Equal(-2.627f, first.Sounds[0].Position.Z - ClunkTractor(first.T).Position.Z, 3);
        Assert.Equal(1.1938f, first.Sounds[0].Position.Y - ClunkTractor(first.T).Position.Y, 3);
    }

    /// <summary>The clunk's level comes from the reduced mass and take-up speed by ImpactAcoustics' existing law.</summary>
    [Fact]
    public void TheClunkLevelRisesWithTakeUpSpeedAndMatchesTheContactLaw()
    {
        var pose = new TractorPose(new Vector3(1f, 2f, 3f), 0.4f);
        Vector3 where = FifthWheelClunk.At(pose);
        Assert.Equal(new Vector3(1f, 2f, 3f) + Vector3.Transform(FifthWheelClunk.TractorLocal,
            Quaternion.CreateFromYawPitchRoll(0.4f, 0f, 0f)), where);
        float old = float.NegativeInfinity;
        foreach (float speed in new[] { 0.05f, 0.1f, 0.2f, 0.4f })
        {
            var sounds = FifthWheelClunk.At(pose, speed, 14000f, TrailerGeometry.EmptyMassKg);
            Assert.NotEmpty(sounds);
            float law = PanelAcoustics.ImpactDb(PanelAcoustics.ImpactJoules(14000f, TrailerGeometry.EmptyMassKg, speed));
            Assert.Equal(law, sounds[0].LevelDb, 3);
            Assert.True(sounds[0].Character == SoundCharacter.Knock);
            Assert.True(sounds[0].LevelDb > old, "the clunk did not rise with take-up speed");
            old = sounds[0].LevelDb;
            Assert.All(sounds, s =>
            {
                Assert.True(s.OnBody);
                Assert.Equal(FifthWheelClunk.TractorLocal, s.BodyOffset);
                Assert.Equal(where, s.Position);
            });
        }
    }

    /// <summary>Driving a hitched truck through a brake reversal reaches the clunk through DrivingSystem's heard callback.</summary>
    [Fact]
    public void DrivingReversalHearsTheFifthWheelClunk()
    {
        using var r = new Rig();
        Assert.NotEqual(Entity.Null, r.Vehicles.AttachTrailer(r.Maps, MapId, r.World, r.Tractor));
        var sounds = new List<TransientSound>();
        for (int i = 0; i < 200 && sounds.Count == 0; i++)
        {
            r.Refresh();
            float dir = i < 120 ? 1f : -1f;
            DrivingSystem.ApplyControls(r.World, r.Tractor,
                new ClientInputUpdate { SequenceId = i + 1, DeltaTime = Dt, MoveDirection = new Vector3(0f, 0f, dir) });
            DrivingSystem.Update(r.World, r.Grid, r.Data.WalkMin, r.Data.WalkMax, Dt,
                (id, label, list) => { if (id == r.Tractor.Id && label == "fifth wheel") sounds.AddRange(list); });
        }
        Assert.NotEmpty(sounds);
        var tractor = r.World.Get<Transform>(r.Tractor);
        Vector3 local = TrailerGeometry.TractorKingpinZ * Vector3.Transform(Vector3.UnitZ, tractor.Rotation)
                      + Vector3.UnitY * TrailerGeometry.FifthWheelHeightMetres;
        Vector3 expected = tractor.Position + local;
        Assert.All(sounds, s =>
        {
            Assert.True(s.OnBody);
            Assert.Equal(FifthWheelClunk.TractorLocal, s.BodyOffset);
            Assert.InRange(Vector3.Distance(s.Position, expected), 0f, 0.5f);
        });
    }

    private static Entity Named(World world, string name)
    {
        Entity found = Entity.Null;
        world.Query(new QueryDescription().WithAll<NameComponent>(), (Entity e, ref NameComponent n) =>
        {
            if (n.Name == name) found = e;
        });
        Assert.NotEqual(Entity.Null, found);
        return found;
    }

    private static bool TouchesOnly(World world, SpatialGrid<Entity> grid, Entity target, Vector3 feet)
    {
        foreach (var e in grid.GetItemsInRadius(feet, PhysicsConstants.CollisionSearchRadius))
        {
            if (e != target) continue;
            var t = world.Get<Transform>(e);
            var c = world.Get<ColliderComponent>(e);
            float h = PhysicsConstants.PlayerHeight - 0.4f;
            var centre = feet + new Vector3(0f, 0.4f + h / 2f, 0f);
            var local = Vector3.Transform(centre - t.Position, Matrix4x4.CreateFromQuaternion(Quaternion.Inverse(t.Rotation)));
            if (GeometryUtils.AABBIntersectsCylinder(-c.Size / 2f, c.Size / 2f, local, PhysicsConstants.PlayerRadius, h)) return true;
        }
        return false;
    }

    private sealed class Rig : IDisposable
    {
        public readonly string Dir;
        public readonly MapManager Maps;
        public readonly MapData Data;
        public readonly World World;
        public readonly SpatialGrid<Entity> Grid;
        public readonly VehicleSystem Vehicles = new();
        public readonly Entity Tractor;
        public readonly Entity Driver;

        public Rig(params VehicleData[] vehicles)
        {
            Dir = Path.Combine(Path.GetTempPath(), "openfps-trailer-" + Guid.NewGuid().ToString("N"));
            string mapsDir = Path.Combine(Dir, "maps");
            Directory.CreateDirectory(mapsDir);
            var map = new MapData
            {
                Id = MapId, Name = MapId,
                MinBound = new Vector3(-200, -10, -200), MaxBound = new Vector3(200, 50, 200),
                GroundPrefab = "asphalt_road",
                Vehicles = vehicles.Length > 0 ? vehicles.ToList() : null,
            };
            if (vehicles.Any(v => v.Track == "loop"))
            {
                map.Tracks = new List<TrackData>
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
                };
            }
            File.WriteAllText(Path.Combine(mapsDir, MapId + ".json"), JsonSerializer.Serialize(map, MapRepository.JsonOptions));
            var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
            Maps = new MapManager(new MapRepository(mapsDir), prefabs);
            Maps.Initialize();
            Assert.True(Maps.TryGetMap(MapId, out World world, out _, out var grid, out _));
            Assert.True(Maps.TryGetMapData(MapId, out var data));
            World = world; Grid = grid; Data = data;

            var profile = MachineRegistry.VehicleFor("diesel_truck");
            Tractor = World.Create(
                new Transform { Position = new Vector3(0f, 0.05f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One },
                new DriveComponent { Preset = "diesel_truck", Heading = 0f, EngineOn = true, EngineOnFor = 10f },
                new Velocity(), new MaterialComponent { Material = "Metal" },
                new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(profile.WidthMetres, profile.HeightMetres, profile.LengthMetres), IsSolid = true });
            Driver = World.Create(
                new Transform { Position = new Vector3(0f, 0.05f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One },
                new OccupantComponent { RootEntityId = Tractor.Id, SeatIndex = 0, Controls = true });
        }

        public void Refresh()
        {
            Grid.Clear();
            World.Query(new QueryDescription().WithAll<Transform, ColliderComponent>().WithAny<Velocity, PlayerComponent>(),
                (Entity e, ref Transform t, ref ColliderComponent c) => Grid.AddOverlapping(t.Position, c.Size, t.Rotation, e, false));
        }

        public void Step(Vector3 move, float dt = Dt)
        {
            Refresh();
            DrivingSystem.ApplyControls(World, Tractor, new ClientInputUpdate { SequenceId = 1, DeltaTime = dt, MoveDirection = move });
            DrivingSystem.Update(World, Grid, Data.WalkMin, Data.WalkMax, dt);
        }

        public void Drive(int ticks, Vector3 move, float dt = Dt)
        {
            for (int i = 0; i < ticks; i++)
            {
                Refresh();
                DrivingSystem.ApplyControls(World, Tractor, new ClientInputUpdate { SequenceId = i + 1, DeltaTime = dt, MoveDirection = move });
                DrivingSystem.Update(World, Grid, Data.WalkMin, Data.WalkMax, dt);
            }
        }

        public void Dispose()
        {
            try { World.Destroy(World); } catch { }
            Maps.Shutdown();
            try { Directory.Delete(Dir, true); } catch { }
        }
    }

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
}
