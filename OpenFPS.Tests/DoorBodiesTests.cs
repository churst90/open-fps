using System.Diagnostics;
using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Door leaves as hinged bodies in the server (docs/PHYSICS_BOUNDARY.md 18.19): a closer shuts a push-bar leaf from fully open
/// in the time and at the latch speed its law gives, a hand shuts a knob door at the speed it brings it to the latch at and
/// the shut played is the nearest rendered one, something in the swing stops a leaf, somebody in the doorway holds a closer,
/// a leaf at rest is not a body, and a shut leaf's opening is sent once though it reads shut until the body world turns it.
/// </summary>
public class DoorBodiesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"openfps-doorbodies-{Guid.NewGuid():N}");
    private readonly ITestOutputHelper _out;
    private readonly bool _was = BodyWorldSystem.DoorBodies;

    public DoorBodiesTests(ITestOutputHelper output)
    {
        _out = output;
        AcousticRegistry.Initialize();
        BodyWorldSystem.DoorBodies = true;
    }

    public void Dispose()
    {
        BodyWorldSystem.DoorBodies = _was;
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
    }

    internal sealed class Rig : IDisposable
    {
        public const string MapId = "default";
        public readonly MapManager Maps;
        public readonly World World;
        public readonly DoorSystem Doors = new();
        public readonly List<(int Tick, string Label, IReadOnlyList<TransientSound> Sounds)> Heard = new();
        public readonly Dictionary<int, Entity> Lookup;
        public readonly TriangleWorld Geometry;
        public int Ticks;
        private AcceptAll _any = new();

        public Rig(string dir)
        {
            string mapDir = Path.Combine(dir, "maps");
            Directory.CreateDirectory(mapDir);
            foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "maps"), "*.json"))
                File.Copy(file, Path.Combine(mapDir, Path.GetFileName(file)), overwrite: true);
            var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
            Maps = new MapManager(new MapRepository(mapDir), prefabs);
            Maps.Initialize();
            Assert.True(Maps.TryGetMap(MapId, out World, out _, out _, out Lookup));
            Assert.True(Maps.TryGetGeometry(MapId, out var geometry));
            Geometry = geometry.World;
            for (int i = 0; i < 2000; i++)
            {
                Tick();
                if (BodyWorldSystem.IsReady(World) && BodyWorldSystem.MovingCount(World) == 0) return;
                Thread.Sleep(5);
            }
            Assert.Fail("the default map's body world was not ready in ten seconds");
        }

        public float Floor(float x, float z) => Geometry.FloorAt(x, z, 1000f, GeometryLayers.Ground, ref _any, out _) + 0.01f;

        public Entity Door(string prefab, float x, float z)
        {
            var e = Maps.SpawnPrefab(MapId, prefab, new Vector3(x, Floor(x, z), z));
            Assert.NotEqual(Entity.Null, e);
            return e;
        }

        public void Tick()
        {
            float dt = PhysicsConstants.FixedDeltaTime;
            int tick = Ticks;
            Doors.Update(World, dt, _ => { }, (id, label, sounds) => Heard.Add((tick, label, sounds)));
            ParentSystem.Update(World, Lookup);
            Maps.SyncGeometry(MapId);
            var contacts = ContactStreams.Of(World);
            contacts.Begin();
            Maps.TryGetGeometry(MapId, out var geometry);
            BodyWorldSystem.Update(MapId, World, geometry, contacts);
            contacts.Close();
            Ticks++;
        }

        public ref DoorComponent D(Entity e) => ref World.Get<DoorComponent>(e);

        public void Dispose() => BodyWorldSystem.Forget(World);
    }

    private const float Dt = 1f / 30f;

    [Fact]
    public void ACloserShutsAPushBarLeafFromFullyOpenInTheTimeAndAtTheSpeedItsLawGives()
    {
        using var rig = new Rig(_dir);
        var door = rig.Door("steel_door", 0f, -20f);
        // Shift the leaf's own settings only where the map's data leaves them: a closer with the sweep the prefab names.
        rig.Tick();
        ref var d = ref rig.D(door);
        _out.WriteLine($"kind {d.Kind} swing {d.SwingSeconds} s close {d.CloseSeconds} s closeAfter {d.CloseAfterSeconds} s");
        Assert.Equal((int)DoorKind.PushBar, d.Kind);
        d.Openness = 1f; d.Target = 1f;
        DoorSystem.Settle(rig.World, door);
        for (int i = 0; i < 5; i++) rig.Tick();
        rig.D(door).Target = 0f; rig.D(door).SelfClosing = true;
        int start = rig.Ticks, latch = -1;
        for (int i = 0; i < 400 && latch < 0; i++)
        {
            rig.Tick();
            if (rig.Heard.Any(h => h.Label.EndsWith("latch", StringComparison.OrdinalIgnoreCase) && h.Tick >= start)) latch = rig.Ticks;
        }
        Assert.True(latch > 0, "the closer never latched the leaf");
        double seconds = (latch - start) * Dt;
        double law = (1 - DoorCloser.LatchZoneShare) * rig.D(door).CloseSeconds
                     + DoorCloser.LatchZoneShare * (Math.PI / 2) * rig.World.Get<ColliderComponent>(door).Size.X / PushBarDoor.LatchSpeed(door.Id);
        _out.WriteLine($"latched after {seconds:F2} s; the law gives {law:F2} s; openness {rig.D(door).Openness}");
        Assert.InRange(seconds, law - 0.5, law + 0.5);
        Assert.Equal(0, BodyWorldSystem.DoorLeaves(rig.World)!.Count);
    }

    /// <summary>Opens a door by hand and lets it come to rest open.</summary>
    private static void OpenFully(Rig rig, Entity door)
    {
        DoorSystem.Set(rig.World, door, open: true);
        for (int i = 0; i < 150 && rig.D(door).Openness < 1f; i++) rig.Tick();
        for (int i = 0; i < 20; i++) rig.Tick();
        Assert.Equal(1f, rig.D(door).Openness, 2);
    }

    [Theory]
    [InlineData("door")]
    [InlineData("steel_door")]
    [InlineData("glass_front_door")]
    [InlineData("glass_pull_door")]
    public void OneOpeningSendsItsOpeningOnce(string prefab)
    {
        // A leaf is read back from the body world a tick late, and a push-bar leaf held by its latch for longer; the
        // opening went out on every one of those ticks, and on Cody's loaded server a glass door's for 34 s (2026-12-10).
        using var rig = new Rig(_dir);
        var door = rig.Door(prefab, 0f, -20f);
        for (int i = 0; i < 10; i++) rig.Tick();
        rig.Heard.Clear();
        OpenFully(rig, door);
        var ticks = rig.Heard.Where(h => h.Sounds.Count > 0).Select(h => h.Tick).Distinct().ToList();
        _out.WriteLine($"{prefab}: sounds sent on ticks {string.Join(", ", ticks)}");
        Assert.Single(ticks);
    }

    [Fact]
    public void AHandShutsAKnobDoorAtTheSpeedItBringsItToTheLatchAndTheShutPlayedIsTheNearestToIt()
    {
        using var rig = new Rig(_dir);
        var door = rig.Door("door", 0f, -20f);
        var seen = new HashSet<KnobDoor.Shut>();
        for (int n = 0; n < 14; n++)
        {
            OpenFully(rig, door);
            rig.Heard.Clear();
            DoorSystem.Set(rig.World, door, open: false);
            double edge = 0;
            int latchTick = -1;
            for (int i = 0; i < 300 && latchTick < 0; i++)
            {
                rig.Tick();
                if (BodyWorldSystem.DoorLeaves(rig.World)!.TryGet(door.Id, out var lv) && lv.Leaf.Latched) edge = lv.Leaf.LatchEdgeSpeed;
                if (rig.Heard.Any(h => h.Label.EndsWith("latch", StringComparison.OrdinalIgnoreCase))) latchTick = i;
            }
            Assert.True(latchTick >= 0, "the hand never shut it");
            var sound = rig.Heard.First(h => h.Label.EndsWith("latch", StringComparison.OrdinalIgnoreCase)).Sounds.Single();
            Assert.True(KnobDoor.TryParseKey(sound.SynthKey, out bool closing, out _, out _, out var how, out _));
            Assert.True(closing);
            _out.WriteLine($"shut {n}: latch edge {edge:F3} m/s, {latchTick * Dt:F2} s, played {how}");
            Assert.Equal(KnobDoor.NearestShut(edge), how);
            double asked = KnobDoor.StrikeSpeed(how);
            Assert.InRange(edge, asked * 0.7, asked * 1.3);
            seen.Add(how);
            for (int i = 0; i < 20; i++) rig.Tick();
        }
        Assert.True(seen.Count >= 2, "fourteen shuts were all one speed");
    }

    private Entity SpawnCrate(Rig rig, Vector3 at, float massKg)
    {
        var e = rig.Maps.SpawnEntity(Rig.MapId, w => w.Create(
            new Transform { Position = at, Rotation = Quaternion.Identity },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.4f, 0.4f, 0.4f), IsSolid = false },
            new MaterialComponent { Material = "Wood", Variant = "0" },
            new IdentityComponent { Name = "crate" },
            new ItemComponent { MassKg = massKg, Hands = 2, WeaponId = "" },
            EntityType.Item));
        Assert.NotEqual(Entity.Null, e);
        Assert.True(BodyWorldSystem.TryLaunch(rig.World, e, "crate", Vector3.Zero, out string why), why);
        return e;
    }

    [Fact]
    public void ACrateInTheSwingStopsAClosingLeaf()
    {
        using var rig = new Rig(_dir);
        var door = rig.Door("steel_door", 0f, -20f);
        rig.Tick();
        OpenFully(rig, door);
        // Half way through its swing the leaf's middle crosses this spot; the crate lies there.
        var (centre, _) = DoorSystem.LeafAt(rig.World, door, rig.D(door), 0.5f);
        var crate = SpawnCrate(rig, new Vector3(centre.X, rig.World.Get<Transform>(door).Position.Y + 0.3f, centre.Z), 80f);
        for (int i = 0; i < 90; i++) rig.Tick();
        _out.WriteLine($"leaf middle at half open {centre}; crate rests at {rig.World.Get<Transform>(crate).Position}");
        rig.D(door).Target = 0f; rig.D(door).SelfClosing = true;
        int closed = -1;
        for (int i = 0; i < 300 && closed < 0; i++)
        {
            rig.Tick();
            if (rig.D(door).Openness <= 0f) closed = i;
        }
        float stoppedAt = rig.D(door).Openness;
        _out.WriteLine($"after {rig.Ticks} ticks the leaf is {stoppedAt:F3} open; the crate is at {rig.World.Get<Transform>(crate).Position}");
        Assert.True(closed < 0, "the leaf shut through a crate");
        // The crate is 0.4 m across and lies at the leaf's middle when half open: the leaf meets its far edge first.
        Assert.InRange(stoppedAt, 0.5f, 0.95f);
    }

    [Fact]
    public void ASomebodyInTheDoorwayHoldsACloserUntilTheyLeave()
    {
        using var rig = new Rig(_dir);
        var door = rig.Door("steel_door", 0f, -20f);
        rig.Tick();
        OpenFully(rig, door);
        DoorSystem.Doorway(rig.World, door, out var centre, out _);
        var person = rig.World.Create(
            new PlayerComponent { ConnectionId = 7, Username = "cody" }, EntityType.Player,
            new Transform { Position = centre, Rotation = Quaternion.Identity }, new Velocity(),
            new MaterialComponent { Material = "Generic" }, new NameComponent { Name = "cody" },
            new ColliderComponent { Shape = ColliderShape.Cylinder, Size = new Vector3(0.6f, 1.8f, 0.6f), IsSolid = true });
        rig.D(door).Target = 0f; rig.D(door).SelfClosing = true;
        for (int i = 0; i < 150; i++) rig.Tick();
        _out.WriteLine($"somebody stands in the doorway: openness {rig.D(door).Openness:F3} after 5 s");
        Assert.Equal(1f, rig.D(door).Openness, 1);
        rig.World.Get<Transform>(person).Position = centre + new Vector3(20f, 0f, 0f);
        int shut = -1;
        for (int i = 0; i < 400 && shut < 0; i++) { rig.Tick(); if (rig.D(door).Openness <= 0f) shut = i; }
        _out.WriteLine($"they leave: shut after {shut * Dt:F2} s");
        Assert.True(shut > 0);
    }

    [Fact]
    public void WithTheLeverOffNothingIsABodyAndTheLerpIsTheOldOne()
    {
        BodyWorldSystem.DoorBodies = false;
        using var rig = new Rig(_dir);
        var door = rig.Door("door", 0f, -20f);
        for (int i = 0; i < 3; i++) rig.Tick();
        DoorSystem.Set(rig.World, door, open: true);
        for (int i = 0; i < 10; i++) rig.Tick();
        Assert.Null(BodyWorldSystem.DoorLeaves(rig.World));
        float swing = rig.D(door).SwingSeconds;
        Assert.Equal(10 * PhysicsConstants.FixedDeltaTime / swing, rig.D(door).Openness, 3);
    }

    [Fact]
    public void ALeafAtRestIsNotABody()
    {
        using var rig = new Rig(_dir);
        var door = rig.Door("door", 0f, -20f);
        for (int i = 0; i < 30; i++) rig.Tick();
        Assert.Equal(0, BodyWorldSystem.DoorLeaves(rig.World)!.Count);
        _out.WriteLine($"hingeSide {rig.D(door).HingeSide} pushSide {rig.D(door).PushSide} swing {rig.D(door).SwingRadians}");
        DoorSystem.Set(rig.World, door, open: true);
        rig.Tick(); rig.Tick();
        Assert.Equal(1, BodyWorldSystem.DoorLeaves(rig.World)!.Count);
        for (int i = 0; i < 90; i++)
        {
            rig.Tick();
            if (i % 10 == 0 && BodyWorldSystem.DoorLeaves(rig.World)!.TryGet(door.Id, out var lv))
                _out.WriteLine($"t{i}: theta {lv.Leaf.Theta:F3} rate {lv.Leaf.Rate:F3} path {lv.Path:F3} quiet {lv.Quieted} drive {lv.Leaf.Drive} open {rig.D(door).Openness:F3} inertia {lv.Leaf.InertiaKgM2:F2}");
        }
        _out.WriteLine($"openness {rig.D(door).Openness}");
        Assert.Equal(1f, rig.D(door).Openness, 2);
        for (int i = 0; i < 10; i++) rig.Tick();
        Assert.Equal(0, BodyWorldSystem.DoorLeaves(rig.World)!.Count);
    }

    [Fact]
    public void LeavesAtRestCostNothingMeasurableAndOneMovingLeafCostsLittle()
    {
        using var rig = new Rig(_dir);
        var door = rig.Door("door", 0f, -20f);
        for (int i = 0; i < 30; i++) rig.Tick();
        double idle = Time(rig, 200);
        Assert.Equal(0, BodyWorldSystem.DoorLeaves(rig.World)!.Count);
        rig.D(door).Openness = 1f; rig.D(door).Target = 0f; rig.D(door).SelfClosing = true;
        rig.Tick(); rig.Tick();
        Assert.Equal(1, BodyWorldSystem.DoorLeaves(rig.World)!.Count);
        double moving = Time(rig, 200);
        _out.WriteLine($"per tick: nothing moving {idle:F1} us, one leaf closing {moving:F1} us");
        // A tick is 30 ms: one closing leaf is a small part of it, and a standing one is not there to count.
        Assert.True(moving < 3000, $"one moving leaf took {moving} us a tick");
        Assert.True(idle < 3000);
    }

    private static double Time(Rig rig, int ticks)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < ticks; i++) rig.Tick();
        return sw.Elapsed.TotalMilliseconds * 1000.0 / ticks;
    }
}
