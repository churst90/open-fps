using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Session;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The audio camera hears from where it is (docs/OPEN_WORLD.md 7.7): its shelter and its indoor reading are taken at the
/// camera by the code the body uses, so a camera pushed out of a doorway is outdoors and the body is still indoors,
/// and the other way about. The camera's pose crosses to the audio thread as one object.
/// </summary>
[Collection("EdgeWarnings")]
public class AudioCameraListenerTests : IClassFixture<AudioCameraListenerTests.CityWithRooms>
{
    /// <summary>The city with its rooms flooded from the geometry, as a client has it.</summary>
    public sealed class CityWithRooms
    {
        public readonly WorldSnapshot Snapshot;

        public CityWithRooms()
        {
            AcousticRegistry.Initialize();
            var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
            var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
            maps.Initialize();
            Assert.True(maps.TryGetMap("city", out var ecs, out Vector3 size, out _, out _));
            Assert.True(maps.TryGetMapData("city", out var data));
            Assert.True(maps.TryGetGeometry("city", out var geometry));
            var defs = EntityDefinitionFactory.StaticDefinitions(ecs).ToList();
            var snap = new WorldSnapshot { Geometry = geometry.World, StaticGrid = new SpatialGrid<int>(10f) };
            foreach (var def in defs)
            {
                snap.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
                if (def.Type == EntityType.StaticObject && !def.Moves && def.Collider.IsSolid)
                    snap.StaticGrid.AddOverlapping(def.Transform.Position, def.Collider.Size, def.Transform.Rotation, def.EntityId, isStatic: true);
            }
            snap.AcousticMap = ClientWorldState.BuildAcousticMap(defs, size, data.MinBound, data.VoxelResolution, data.OcclusionFloor,
                                                                 streamed: false, report: false, geometry.World);
            Snapshot = snap;
        }
    }

    private readonly CityWithRooms _city;
    private readonly ITestOutputHelper _o;
    private const float Eyes = LocalPlayerState.StandingEyeHeight;

    public AudioCameraListenerTests(CityWithRooms city, ITestOutputHelper o)
    {
        _city = city;
        _o = o;
    }

    // 49 Alder Street's front door, as /tp spots (x east, north, floor height); inside and out are 4 m apart.
    private static readonly Vector3 Inside = PlayerCoordinates.ToWorld(-413.0f, 112.2f, 0.2f);
    private static readonly Vector3 Outside = PlayerCoordinates.ToWorld(-413.0f, 116.2f, 0.2f);

    private static Vector3 EarOf(Vector3 feet) => feet + new Vector3(0f, Eyes, 0f);

    private bool IndoorAt(Vector3 eye)
    {
        int region = new SpatialService().GetRegionAt(_city.Snapshot, eye);
        return _city.Snapshot.AcousticMap!.Regions.TryGetValue(region, out var r) && r.IsIndoor;
    }

    [Fact]
    public void A_camera_out_of_a_doorway_reads_outdoor_shelter_and_the_body_inside_reads_indoor()
    {
        var spatial = new SpatialService();
        var snap = _city.Snapshot;
        Assert.True(IndoorAt(EarOf(Inside)), "the body's spot is not indoors");
        Assert.False(IndoorAt(EarOf(Outside)), "the camera's spot is indoors");
        float body = ClientGameSession.ShelterTarget(spatial, snap, EarOf(Inside));
        float camera = ClientGameSession.ShelterTarget(spatial, snap, EarOf(Outside));
        _o.WriteLine($"shelter target: body inside {body:F2}, camera outside {camera:F2}");
        Assert.Equal(1f, body);
        Assert.InRange(camera, 0f, 0.4f);
    }

    [Fact]
    public void The_listener_follows_the_camera_and_goes_back_to_the_body()
    {
        var h = new ClientAudioHarness();
        var snap = _city.Snapshot;
        var audio = (IAudioHost)h.Audio;
        h.StandAt(Inside);
        h.Player.ShelterFactor = 1f;
        h.Tick(snap);
        var home = audio.Listener;
        Assert.True(h.Player.IsIndoor);
        Assert.True(home.Indoor);
        Assert.Equal(1f, home.Shelter);
        Assert.False(home.Away);

        h.Audio.SetCamera(EarOf(Outside), 0f, 0f, 0.1f);
        h.Tick(snap);
        var up = audio.Listener;
        Assert.True(up.Away);
        Assert.False(up.Indoor);
        Assert.Equal(0.1f, up.Shelter);
        Assert.Equal(Inside, up.Body);
        // The body's own readings did not move while the camera heard from outside.
        Assert.True(h.Player.IsIndoor);
        Assert.Equal(1f, h.Player.ShelterFactor);

        h.Audio.ClearCamera();
        h.Tick(snap);
        var back = audio.Listener;
        Assert.False(back.Away);
        Assert.True(back.Indoor);
        Assert.Equal(1f, back.Shelter);
    }

    /// <summary>The /tp spots in docs/LISTEN_QUEUE.md for the camera and the moving air: each clear to the server's own
    /// teleport check and on the ground, as /tp asks (x east, y north, z floor height).</summary>
    [Theory]
    [InlineData("-413.0 112.2 0.2")]   // 49 Alder Street, inside the front door
    [InlineData("-413.0 116.2 0.2")]   // and the pavement outside it
    [InlineData("-413.0 109.4 2.9")]   // 49 Alder Street's flat roof
    [InlineData("-12.0 40.0 8.3")]     // the parking garage's roof, by its east edge
    [InlineData("5.8 -60.0 0.2")]      // the kerb at the Main Street bus stop
    [InlineData("-340.0 168.0 0.1")]   // under a tree in Elm Park
    [InlineData("-325.0 141.0 0.1")]   // by the fire pit at 58 Alder Street
    public void A_listening_spot_can_be_stood_on(string typed)
    {
        var maps = DoorChoiceTests.Maps;
        Assert.True(maps.TryGetMap("city", out Arch.Core.World world, out _, out var grid, out _));
        var f = typed.Split(' ').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var at = PlayerCoordinates.ToWorld(f[0], f[1], f[2]);
        Assert.False(OpenFPS.Server.Systems.MovementSystem.CheckCollision(world, grid, at, PhysicsConstants.PlayerRadius, PhysicsConstants.PlayerHeight),
                     $"{typed} is solid");
        float ground = PhysicsUtils.GetGroundHeight(world, grid, at + new Vector3(0f, 0.1f, 0f), out _);
        Assert.InRange(at.Y - ground, 0f, 0.15f);
    }

    /// <summary>What the camera's own shelter reading adds to a frame on the city: the body's survey (16 rays) once more, at
    /// the camera, walking the street and the doorway. The camera's step and guard questions cost 0.010 ms before
    /// (AudioCameraCityTests). Budget (Debug build): under 0.3 ms a frame on average, on the game loop.</summary>
    [Fact]
    public void The_cameras_shelter_reading_costs_little_of_a_frame()
    {
        var spatial = new SpatialService();
        var snap = _city.Snapshot;
        float Run(int i) => ClientGameSession.ShelterTarget(spatial, snap, EarOf(PlayerCoordinates.ToWorld(-413f + (i % 40) * 0.2f, 105f + (i % 200) * 0.1f, 0.2f)));
        for (int i = 0; i < 300; i++) Run(i);
        var watch = new System.Diagnostics.Stopwatch();
        double total = 0, worst = 0;
        const int frames = 3000;
        for (int i = 0; i < frames; i++)
        {
            watch.Restart();
            Run(i);
            watch.Stop();
            double ms = watch.Elapsed.TotalMilliseconds;
            total += ms;
            worst = Math.Max(worst, ms);
        }
        _o.WriteLine($"[CAMERA SHELTER] per frame on the city: mean {total / frames:F4} ms, worst {worst:F3} ms");
        Assert.True(total / frames < 0.3, $"mean {total / frames:F4} ms a frame");
    }

    [Fact]
    public async Task The_camera_pose_is_never_read_torn()
    {
        var host = new ClientAudioHarness().Audio;
        using var stop = new CancellationTokenSource();
        int torn = 0;
        long reads = 0;
        var readers = Enumerable.Range(0, 3).Select(_ => Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                var pose = host.Camera;
                if (pose == null) continue;
                Interlocked.Increment(ref reads);
                // Every field of a pose is the same number, so a mix of two poses shows.
                if (pose.At.X != pose.At.Y || pose.At.Y != pose.At.Z || pose.At.Z != pose.Yaw || pose.Yaw != pose.Pitch || pose.Pitch != pose.Shelter)
                    Interlocked.Increment(ref torn);
            }
        })).ToArray();
        for (int k = 1; k <= 200000; k++)
            host.SetCamera(new Vector3(k, k, k), k, k, k);
        stop.Cancel();
        await Task.WhenAll(readers);
        _o.WriteLine($"{reads} reads, {torn} torn");
        Assert.Equal(0, torn);
    }
}
