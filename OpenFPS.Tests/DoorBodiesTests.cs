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
        public readonly string Map;
        public readonly MapManager Maps;
        public readonly World World;
        public readonly DoorSystem Doors = new();
        public readonly List<(int Tick, string Label, IReadOnlyList<TransientSound> Sounds)> Heard = new();
        public readonly Dictionary<int, Entity> Lookup;
        public readonly TriangleWorld Geometry;
        public int Ticks;
        private AcceptAll _any = new();

        public Rig(string dir, string map = MapId)
        {
            string mapDir = Path.Combine(dir, "maps");
            Directory.CreateDirectory(mapDir);
            foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "maps"), "*.json"))
                File.Copy(file, Path.Combine(mapDir, Path.GetFileName(file)), overwrite: true);
            var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
            Maps = new MapManager(new MapRepository(mapDir), prefabs);
            Maps.Initialize();
            Assert.True(Maps.TryGetMap(Map = map, out World, out _, out _, out Lookup));
            Assert.True(Maps.TryGetGeometry(Map, out var geometry));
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
            // A collider's transform is its middle: the leaf stands on the floor.
            var e = Maps.SpawnPrefab(Map, prefab, new Vector3(x, Floor(x, z) + Maps.Prefabs[prefab].ColliderSize!.Value.Y * 0.5f, z));
            Assert.NotEqual(Entity.Null, e);
            return e;
        }

        public void Tick()
        {
            float dt = PhysicsConstants.FixedDeltaTime;
            int tick = Ticks;
            Doors.Update(World, dt, _ => { }, (id, label, sounds) => Heard.Add((tick, label, sounds)));
            ParentSystem.Update(World, Lookup);
            Maps.SyncGeometry(Map);
            var contacts = ContactStreams.Of(World);
            contacts.Begin();
            Maps.TryGetGeometry(Map, out var geometry);
            BodyWorldSystem.Update(Map, World, geometry, contacts);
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
        var crate = SpawnCrate(rig, new Vector3(centre.X, rig.Floor(centre.X, centre.Z) + 0.3f, centre.Z), 80f);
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

    [Theory]
    [InlineData("glass_front_door", 0.3f, -0.3f, 0.5f)]
    [InlineData("glass_front_door", 0f, 0f, 0.5f)]
    [InlineData("glass_front_door", 0.9f, -0.9f, 0.5f)]
    [InlineData("glass_front_door", 0.3f, -0.3f, 2f)]
    [InlineData("steel_door", 0.3f, -0.3f, 0.5f)]
    public void ACloserHeldPartWayByPeopleWhoStepInShutsOnceTheyLeave(string prefab, float first, float second, float after)
    {
        // Cody's server, 2026-12-14: two walkers hid in the Selby House doorway while its closer was shutting the glass
        // door, then went on their way, and the door was still open three hours later.
        using var rig = new Rig(_dir);
        var door = rig.Door(prefab, 0f, -20f);
        rig.Tick();
        OpenFully(rig, door);
        rig.D(door).Target = 0f; rig.D(door).SelfClosing = true;
        for (int i = 0; i < (int)(after / Dt); i++) rig.Tick();
        float caught = rig.D(door).Openness;
        DoorSystem.Doorway(rig.World, door, out var centre, out var rotation);
        var through = Vector3.Transform(Vector3.UnitZ, rotation);
        var people = new[] { first, second }.Select(o => rig.World.Create(
            new Pedestrian { Voice = "", Pair = "" }, new Transform { Position = centre + through * o, Rotation = Quaternion.Identity },
            new Velocity())).ToList();
        for (int i = 0; i < 300; i++) rig.Tick();
        _out.WriteLine($"{prefab}: caught at {caught:F3}, held at {rig.D(door).Openness:F3} with two people {first} and {second} m through the doorway");
        foreach (var p in people) rig.World.Get<Transform>(p).Position = centre + new Vector3(20f, 0f, 0f);
        int shut = -1;
        for (int i = 0; i < 600 && shut < 0; i++) { rig.Tick(); if (rig.D(door).Openness <= 0f) shut = i; }
        var d = rig.D(door);
        BodyWorldSystem.DoorLeaves(rig.World)!.TryGet(door.Id, out var live);
        _out.WriteLine($"they leave: shut after {shut * Dt:F2} s; openness {d.Openness:F3} target {d.Target} selfClosing {d.SelfClosing} " +
                       $"leaf {(live == null ? "none" : $"theta {live.Leaf.Theta:F3} drive {live.Leaf.Drive} rate {live.Leaf.Rate:F3}")}");
        Assert.True(shut >= 0, "the closer never shut the door after they left");
    }

    [Fact]
    public void ALeafStoppedShortOfFullyOpenIsShutByItsCloser()
    {
        // Cody's city, 2026-12-14: the Selby House front door came to rest part open against its jambs, and its closer only
        // started from fully open, so it stood open for hours and the stairwell's reverb was out on the street.
        using var rig = new Rig(_dir);
        var door = rig.Door("steel_door", 0f, -20f);
        rig.Tick();
        // Where the leaf's middle passes half way open, the way it opens; then shut, and a crate put there.
        OpenFully(rig, door);
        var (centre, _) = DoorSystem.LeafAt(rig.World, door, rig.D(door), 0.5f);
        DoorSystem.Set(rig.World, door, open: false);
        for (int i = 0; i < 150; i++) rig.Tick();
        Assert.Equal(0f, rig.D(door).Openness);
        SpawnCrate(rig, new Vector3(centre.X, rig.Floor(centre.X, centre.Z) + 0.3f, centre.Z), 80f);
        for (int i = 0; i < 90; i++) rig.Tick();
        DoorSystem.Set(rig.World, door, open: true);
        int shut = -1; float most = 0f;
        for (int i = 0; i < 900 && shut < 0; i++)
        {
            rig.Tick();
            most = MathF.Max(most, rig.D(door).Openness);
            if (most > 0f && rig.D(door).Openness <= 0f) shut = i;
        }
        _out.WriteLine($"stopped at {most:F3} open by the crate; shut after {shut * Dt:F2} s");
        Assert.InRange(most, 0.1f, 0.95f);
        Assert.True(shut >= 0, "the closer never shut a leaf that stopped short");
    }

    [Fact]
    public void EveryCloserOnTheCityOpensFullyAndShutsAgainWithNobodyNear()
    {
        // Every leaf laps its jambs and head and stands in its floor's finish; a body as big as the leaf was set in the wall
        // and wedged, and 46 of the city's 51 closer doors never shut again (2026-12-14).
        using var rig = new Rig(_dir, "city");
        var doors = CityLeaves(rig, d => d.CloseAfterSeconds > 0f);
        Assert.Equal(51, doors.Count);
        var (most, shut) = SwingAll(rig, doors, pullTo: false);
        Assert.Empty(doors.Where(d => most[d.Id] < 1f).Select(Named(rig)));
        Assert.Empty(doors.Where(d => !shut.Contains(d.Id)).Select(Named(rig)));
    }

    [Fact]
    public void EveryHingedLeafOnTheCityOpensFullyAndShutsWhenPulledTo()
    {
        using var rig = new Rig(_dir, "city");
        var doors = CityLeaves(rig, d => true);
        _out.WriteLine($"{doors.Count} hinged leaves");
        var (most, shut) = SwingAll(rig, doors, pullTo: true);
        Assert.Empty(doors.Where(d => most[d.Id] < 1f).Select(Named(rig)));
        Assert.Empty(doors.Where(d => !shut.Contains(d.Id)).Select(Named(rig)));
    }

    private static Func<Entity, string> Named(Rig rig)
        => d => $"{rig.World.Get<NameComponent>(d).Name} at {rig.World.Get<Transform>(d).Position}, now {rig.D(d).Openness:F3}";

    // The city's swinging leaves that are bodies, and of those the ones a test asks for.
    private static List<Entity> CityLeaves(Rig rig, Func<DoorComponent, bool> which)
    {
        rig.Tick();
        var doors = new List<Entity>();
        rig.World.Query(new QueryDescription().WithAll<Transform, DoorComponent, NameComponent>(), (Entity e) =>
        {
            ref var d = ref rig.D(e);
            if (!d.Slides && !d.Powered && (DoorKind)d.Kind is DoorKind.Hinged or DoorKind.PushBar or DoorKind.GlassPushBar or DoorKind.GlassPull
                && which(d)) doors.Add(e);
        });
        return doors;
    }

    // Pushes every leaf open from its push side and, once they have had time to open, pulls them to or leaves them to their
    // closers: how far each opened, and which shut again.
    private (Dictionary<int, float> Most, HashSet<int> Shut) SwingAll(Rig rig, List<Entity> doors, bool pullTo)
    {
        foreach (var d in doors)
        {
            DoorSystem.Doorway(rig.World, d, out var centre, out var rotation);
            DoorSystem.Set(rig.World, d, open: true, by: centre + Vector3.Transform(Vector3.UnitZ, rotation) * 1.2f);
        }
        var most = new Dictionary<int, float>();
        var shut = new HashSet<int>();
        for (int i = 0; i < 1200; i++)
        {
            rig.Tick();
            if (pullTo && i == 300)
                foreach (var d in doors)
                {
                    DoorSystem.Doorway(rig.World, d, out var centre, out var rotation);
                    DoorSystem.Set(rig.World, d, open: false, by: centre + Vector3.Transform(Vector3.UnitZ, rotation) * 1.2f);
                }
            foreach (var d in doors)
            {
                float o = rig.D(d).Openness;
                most[d.Id] = MathF.Max(most.GetValueOrDefault(d.Id), o);
                if (most[d.Id] > 0f && o <= 0f) shut.Add(d.Id);
            }
        }
        _out.WriteLine($"{doors.Count} leaves: {doors.Count(d => most[d.Id] >= 1f)} opened fully, {shut.Count} shut again");
        return (most, shut);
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

    /// <summary>
    /// The body world follows the geometry only while it changes: a door opened after a long rest (the sets kept
    /// across ticks) swings, is left open, and shuts again, with its leaf body left at no speed when it stops.
    /// </summary>
    [Fact]
    public void ADoorOpenedAfterALongRestSwingsAndStopsAndShutsAgain()
    {
        using var rig = new Rig(_dir);
        var door = rig.Door("door", 0f, -20f);
        for (int i = 0; i < 120; i++) rig.Tick();
        DoorSystem.Set(rig.World, door, open: true);
        for (int i = 0; i < 90; i++) rig.Tick();
        Assert.Equal(1f, rig.D(door).Openness, 2);
        for (int i = 0; i < 120; i++) rig.Tick();           // open and left: the geometry does not change
        Assert.Equal(1f, rig.D(door).Openness, 2);
        Assert.Equal(0, BodyWorldSystem.DoorLeaves(rig.World)!.Count);
        DoorSystem.Set(rig.World, door, open: false);
        for (int i = 0; i < 120; i++) rig.Tick();
        Assert.Equal(0f, rig.D(door).Openness, 2);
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
