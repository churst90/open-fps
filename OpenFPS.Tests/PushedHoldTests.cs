using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Sound.Core;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Taking hold of a pushed thing on the server (docs/CONTACT_IN_TIME.md section 11, step 4): a placed cart is its parts
/// list, it moves, and its emitter names the parts list for the client. E beside its handle takes hold and E again lets
/// go; W pushes it at a walk and Shift at a run, A and D steer it as a car's keys do, a wall stops it and the person
/// behind it, and let go it rolls on and stops.
/// </summary>
public class PushedHoldTests
{
    private readonly ITestOutputHelper _o;
    public PushedHoldTests(ITestOutputHelper o) => _o = o;

    private static readonly Vector3 W = new(0f, 0f, 1f), S = new(0f, 0f, -1f), A = new(-1f, 0f, 0f), D = new(1f, 0f, 0f);
    private static PrefabRepository Prefabs()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        prefabs.LoadAll();
        return prefabs;
    }

    [Fact]
    public void A_placed_cart_is_its_parts_list()
    {
        var prefabs = Prefabs();
        Assert.True(prefabs.Prefabs.TryGetValue("shopping_cart", out var t));
        Assert.Equal(PushedBuild.ShoppingCart.ColliderSize, t!.ColliderSize);

        using var world = World.Create();
        var cart = prefabs.Spawn(world, "shopping_cart", new Vector3(3f, 0.55f, 4f));
        Assert.Equal("cart", world.Get<PushedComponent>(cart).Key);
        Assert.True(world.Has<Velocity>(cart), "a pushed thing must be filed as moving, never as static geometry");
        var emitter = world.Get<SoundEmitterComponent>(cart);
        Assert.Equal("pushed:cart", emitter.SoundId);
        Assert.False(emitter.RunsOnItsOwn());
    }

    [Fact]
    public void A_pushed_prefab_must_name_a_parts_list_and_not_its_own_box()
    {
        Assert.Throws<ArgumentException>(() => PrefabLibrary.FromJson(
            """{"Id":"x","Name":"X","Material":"Metal","Type":"StaticObject","Pushed":"wheelbarrow"}"""));
        Assert.Throws<ArgumentException>(() => PrefabLibrary.FromJson(
            """{"Id":"x","Name":"X","Material":"Metal","Type":"StaticObject","Pushed":"cart","ColliderSize":{"X":1,"Y":1,"Z":1}}"""));
        Assert.Equal(PushedBuild.WheelieBin.ColliderSize, PrefabLibrary.FromJson(
            """{"Id":"x","Name":"X","Material":"Metal","Type":"StaticObject","Pushed":"bin"}""").ColliderSize);
    }

    // ═══ Taking hold on the server ═════════════════════════════════════════════════════════════

    [Fact]
    public void E_at_the_handle_takes_hold_W_pushes_at_a_walk_and_E_again_lets_go()
    {
        using var r = new Rig(_o);
        var cart = r.Cart(new Vector3(0f, 0f, 12f));
        var person = r.Person(new Vector3(0.2f, 0f, 11.2f));
        Assert.True(r.Pushing.TakeNearest(person, out string took), "no handle in reach");
        _o.WriteLine(took);
        Assert.StartsWith("You take hold of the shopping cart", took);
        Assert.True(PushingService.Holding(r.World, person.Entity));

        var from = r.At(cart);
        r.Tick(Rig.TicksOf(4f), W);
        float walked = r.At(cart).Z - from.Z;
        float speed = r.World.Get<Velocity>(cart).Linear.Z;
        _o.WriteLine($"4 s pushed: {walked:F2} m, at {speed:F2} m/s, drifted {r.At(cart).X - from.X:F3} m");
        Assert.InRange(speed, 0.9f * Pusher.WalkPace, 1.1f * Pusher.WalkPace);
        Assert.True(MathF.Abs(r.At(cart).X - from.X) < 0.05f, "it drifted sideways");
        // The person walks behind it, facing it, and reports the cart's wheels on the floor.
        var behind = r.At(cart) - r.World.Get<Transform>(person.Entity).Position;
        Assert.InRange(behind.Z, 0.4f, 1.6f);
        Assert.Equal(4, BodyWorldSystem.WheelsOf(r.World, cart).Length);
        foreach (var wheel in BodyWorldSystem.WheelsOf(r.World, cart).ToArray()) Assert.True(wheel.Grounded);
        // ...and the same four go on the wire as a car's do: each carrying a share, rolling at the walk.
        Assert.True(BodyWorldSystem.TryGetWheels(r.World, cart, out var wire));
        Assert.Equal(4, wire!.Length);
        float load = 0f;
        foreach (var w in wire)
        {
            load += w.LoadNewtons;
            _o.WriteLine($"wire wheel: {w.LoadNewtons:F0} N, {w.AngularSpeedRadPerSec:F1} rad/s, swivel {w.SwivelRad * 180f / MathF.PI:F1} deg, surface {w.Surface}");
            Assert.True(w.AngularSpeedRadPerSec > 5f, "a wheel on the wire does not roll");
        }
        Assert.InRange(load, 50f, 500f);

        Assert.True(r.Pushing.LetGo(person, out string letGo));
        _o.WriteLine(letGo);
        Assert.False(PushingService.Holding(r.World, person.Entity));
        var at = r.At(cart);
        r.Tick(Rig.TicksOf(6f));
        float rolled = r.At(cart).Z - at.Z;
        _o.WriteLine($"let go: rolled {rolled:F2} m");
        Assert.InRange(rolled, 0.05f, 4f);
        Assert.True(BodyWorldSystem.WheelsOf(r.World, cart).IsEmpty, "a cart at rest is still a body");
        Assert.False(BodyWorldSystem.TryGetWheels(r.World, cart, out _), "a cart at rest still sends its wheels");
        Assert.Equal(0f, r.World.Get<Velocity>(cart).Linear.Length());
    }

    /// <summary>Every build can be taken hold of, pushed at a walk and let go, the two-wheeled hand truck and the bin
    /// included (docs/CONTACT_IN_TIME.md section 21).</summary>
    [Theory]
    [InlineData("shopping_cart", "cart")]
    [InlineData("hand_truck", "handtruck")]
    [InlineData("wheelie_bin", "bin")]
    [InlineData("flatbed_trolley", "flatbed")]
    [InlineData("pram", "pram")]
    [InlineData("luggage_trolley", "luggage")]
    [InlineData("hospital_bed", "bed")]
    public void Any_build_is_taken_hold_of_pushed_and_let_go(string prefab, string key)
    {
        var build = PushedBuild.Named(key)!;
        using var r = new Rig(_o);
        var thing = r.Cart(new Vector3(0f, 0f, 12f), prefab, build);
        var person = r.Person(new Vector3(0f, 0f, 12f + build.Handle - 0.5f));
        Assert.True(r.Pushing.TakeNearest(person, out string took), $"{key}: no handle in reach");
        _o.WriteLine(took);
        Assert.True(PushingService.Holding(r.World, person.Entity));
        Assert.Equal(key, r.World.Get<PushedComponent>(thing).Key);

        var from = r.At(thing);
        r.Tick(Rig.TicksOf(4f), W);
        float walked = r.At(thing).Z - from.Z;
        float speed = r.World.Get<Velocity>(thing).Linear.Z;
        _o.WriteLine($"{key}: 4 s pushed {walked:F2} m at {speed:F2} m/s, drifted {r.At(thing).X - from.X:F3} m, wheels {BodyWorldSystem.WheelsOf(r.World, thing).Length}");
        Assert.InRange(speed, 0.9f * Pusher.WalkPace, 1.1f * Pusher.WalkPace);
        Assert.True(MathF.Abs(r.At(thing).X - from.X) < 0.1f, "it drifted sideways");
        Assert.Equal(build.Casters.Length, BodyWorldSystem.WheelsOf(r.World, thing).Length);
        foreach (var wheel in BodyWorldSystem.WheelsOf(r.World, thing).ToArray()) Assert.True(wheel.Grounded, $"{key}: a wheel is off the floor");

        Assert.True(r.Pushing.LetGo(person, out _));
        Assert.False(PushingService.Holding(r.World, person.Entity));
        r.Tick(Rig.TicksOf(8f));
        Assert.Equal(0f, r.World.Get<Velocity>(thing).Linear.Length());
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.5f)]
    [InlineData(-2.5f)]
    [InlineData(3.1f)]
    [InlineData(-3.1f)]
    public void A_castors_swivel_goes_on_the_wire_to_a_step_and_a_half(float angle)
    {
        var w = OpenFPS.Physics.WheelState.Encode(300f, 10f, 0f, 0f, 0, 0f, swivel: angle);
        Assert.True(MathF.Abs(w.SwivelRad - angle) <= MathF.PI / 127f, $"{angle} came back {w.SwivelRad}");
    }

    [Fact]
    public void Shift_runs_with_it()
    {
        using var r = new Rig(_o);
        var cart = r.Cart(new Vector3(0f, 0f, 12f));
        var person = r.Person(new Vector3(0f, 0f, 11.2f));
        Assert.True(r.Pushing.TakeNearest(person, out _));
        r.Tick(Rig.TicksOf(3f), W, sprint: true);
        float speed = r.World.Get<Velocity>(cart).Linear.Z;
        _o.WriteLine($"at a run: {speed:F2} m/s");
        Assert.InRange(speed, 0.85f * Pusher.RunPace, 1.1f * Pusher.RunPace);
    }

    [Fact]
    public void A_and_D_steer_as_a_cars_keys_do_and_J_and_L_do_not()
    {
        using var r = new Rig(_o);
        var cart = r.Cart(new Vector3(0f, 0f, 12f));
        var person = r.Person(new Vector3(0f, 0f, 11.2f));
        Assert.True(r.Pushing.TakeNearest(person, out _));
        r.Tick(Rig.TicksOf(1f), W);
        // W and D together: on and round to the right, which in the game's yaw is from +Z toward +X.
        r.Tick(Rig.TicksOf(1f), W + D);
        float right = r.Yaw(cart);
        float personYaw = r.World.Get<PlayerComponent>(person.Entity).Yaw;
        _o.WriteLine($"after a second of D: cart {right * 180f / MathF.PI:F1} degrees, person {personYaw * 180f / MathF.PI:F1}");
        Assert.InRange(right * 180f / MathF.PI, 35f, 70f);
        Assert.True(MathF.Abs(personYaw - right) < 15f * MathF.PI / 180f, "the person does not face the way they steer");
        Assert.True(r.At(cart).X > 0.1f, "it did not go off to the right");

        r.Tick(Rig.TicksOf(1f), W + A);
        _o.WriteLine($"and a second of A: {r.Yaw(cart) * 180f / MathF.PI:F1} degrees");
        Assert.True(MathF.Abs(r.Yaw(cart)) < 15f * MathF.PI / 180f, "A did not steer it back");

        // The look keys turn nobody while both hands are on the handle.
        float before = r.Yaw(cart);
        r.Tick(Rig.TicksOf(1f), W, look: new Vector2(1f, 0f));
        Assert.True(MathF.Abs(r.Yaw(cart) - before) < 3f * MathF.PI / 180f, "the look turned the cart");
    }

    [Fact]
    public void A_wall_stops_the_cart_and_the_person_behind_it()
    {
        using var r = new Rig(_o);
        var cart = r.Cart(new Vector3(0f, 0f, 12f));
        r.Wall(new Vector3(0f, 0f, 15f));
        var person = r.Person(new Vector3(0f, 0f, 11.2f));
        Assert.True(r.Pushing.TakeNearest(person, out _));
        r.Tick(Rig.TicksOf(8f), W);
        var nose = r.At(cart).Z + PushedBuild.ShoppingCart.LengthMetres / 2f;
        var body = r.World.Get<Transform>(person.Entity).Position;
        _o.WriteLine($"nose at {nose:F2} (wall face at {15f - 0.25f:F2}), person at {body.Z:F2}, cart {r.World.Get<Velocity>(cart).Linear.Length():F3} m/s");
        Assert.InRange(nose, 14.6f, 14.8f);
        Assert.True(r.World.Get<Velocity>(cart).Linear.Length() < 0.05f, "it is still moving against the wall");
        Assert.True(body.Z < r.At(cart).Z - 0.3f, "the person walked into the cart");
        Assert.True(PushingService.Holding(r.World, person.Entity), "pressing into a wall pulled it out of the hands");
    }

    [Fact]
    public void Carried_off_from_it_the_person_lets_go_and_is_told()
    {
        using var r = new Rig(_o);
        r.Cart(new Vector3(0f, 0f, 12f));
        var person = r.Person(new Vector3(0f, 0f, 11.2f));
        Assert.True(r.Pushing.TakeNearest(person, out _));
        r.Tick(Rig.TicksOf(0.5f), W);
        // Somewhere else at once, as a /tp or a fall puts them: the handle is out of reach.
        var t = r.World.Get<Transform>(person.Entity);
        t.Position += new Vector3(0f, 0f, -3f);
        r.World.Set(person.Entity, t);
        r.Tick(1);
        Assert.False(PushingService.Holding(r.World, person.Entity));
        Assert.Contains("The shopping cart is pulled out of your hands.", r.Told);
    }

    [Fact]
    public void Hands_full_cannot_take_the_handle()
    {
        using var r = new Rig(_o);
        r.Cart(new Vector3(0f, 0f, 12f));
        var person = r.Person(new Vector3(0f, 0f, 11.2f));
        var hands = new HandsService(r.Maps);
        Assert.True(hands.Give(person, "crowbar", 1, out _, out _, out string given), given);
        Assert.True(r.Pushing.TakeNearest(person, out string refused));
        _o.WriteLine(refused);
        Assert.Contains("hands are full", refused);
        Assert.False(PushingService.Holding(r.World, person.Entity));
    }

    [Fact]
    public void Nothing_in_reach_leaves_E_to_the_rest()
    {
        using var r = new Rig(_o);
        r.Cart(new Vector3(0f, 0f, 12f));
        var person = r.Person(new Vector3(0f, 0f, 8f));
        Assert.False(r.Pushing.TakeNearest(person, out _));
        Assert.False(r.Pushing.LetGo(person, out _));
    }

    /// <summary>The default map with its bodies up, a person and the server's movement and bodies each tick.</summary>
    private sealed class Rig : IDisposable
    {
        public const string MapId = "default";
        public readonly MapManager Maps;
        public readonly PushingService Pushing;
        public readonly World World;
        public readonly SpatialGrid<Entity> Grid;
        public readonly Dictionary<int, Entity> Lookup;
        private readonly SessionManager _sessions = new();
        private readonly TriangleWorld _geometry;
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "openfps-pushed-" + Guid.NewGuid());
        private readonly ITestOutputHelper _o;
        private AcceptAll _any = new();
        private UserSession? _person;
        public readonly List<string> Told = new();
        private long _sequence;

        public static int TicksOf(float seconds) => (int)MathF.Round(seconds / PhysicsConstants.FixedDeltaTime);

        public Rig(ITestOutputHelper o)
        {
            _o = o;
            string mapDir = Path.Combine(_dir, "maps");
            Directory.CreateDirectory(mapDir);
            foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "maps"), "*.json"))
                File.Copy(file, Path.Combine(mapDir, Path.GetFileName(file)), overwrite: true);
            Maps = new MapManager(new MapRepository(mapDir), new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs")));
            Maps.Initialize();
            Pushing = new PushingService(Maps);
            Assert.True(Maps.TryGetMap(MapId, out World, out _, out Grid, out Lookup));
            Assert.True(Maps.TryGetGeometry(MapId, out var geometry));
            _geometry = geometry.World;
            Ready();
        }

        public float Floor(float x, float z) => _geometry.FloorAt(x, z, 1000f, GeometryLayers.Ground, ref _any, out _);

        public Entity Cart(Vector3 at, string prefab = "shopping_cart", PushedBuild? build = null)
        {
            float h = (build ?? PushedBuild.ShoppingCart).HeightMetres;
            var cart = Maps.SpawnPrefab(MapId, prefab, at with { Y = Floor(at.X, at.Z) + h / 2f });
            Assert.NotEqual(Entity.Null, cart);
            return cart;
        }

        public void Wall(Vector3 at)
        {
            var wall = Maps.SpawnPrefab(MapId, "concrete_wall", at with { Y = Floor(at.X, at.Z) + 1.5f });
            Assert.NotEqual(Entity.Null, wall);
            Maps.SyncGeometry(MapId);
            Ready();
        }

        public UserSession Person(Vector3 at)
        {
            var entity = World.Create(
                new PlayerComponent { ConnectionId = 1, Username = "cody" },
                EntityType.Player,
                new Transform { Position = at with { Y = Floor(at.X, at.Z) + 0.01f }, Rotation = Quaternion.Identity },
                new Velocity { Linear = Vector3.Zero },
                new MaterialComponent { Material = "Generic" },
                new NameComponent { Name = "cody" },
                new HandsComponent(),
                new ColliderComponent
                {
                    Shape = ColliderShape.Cylinder,
                    Size = new Vector3(PhysicsConstants.PlayerRadius * 2, PhysicsConstants.PlayerHeight, PhysicsConstants.PlayerRadius * 2),
                    IsSolid = true,
                });
            Maps.IndexEntity(MapId, entity);
            _person = new UserSession { ConnectionId = 1, Username = "cody", Entity = entity, CurrentMapId = MapId };
            _sessions.AddSession(1, _person);
            return _person;
        }

        public Vector3 At(Entity e) => World.Get<Transform>(e).Position;

        /// <summary>A thing's yaw as the game's: from +Z toward +X.</summary>
        public float Yaw(Entity e)
        {
            var forward = Vector3.Transform(Vector3.UnitZ, World.Get<Transform>(e).Rotation);
            return MathF.Atan2(forward.X, forward.Z);
        }

        /// <summary>Ticks the server's own systems in its order with the person's keys held.</summary>
        public void Tick(int ticks, Vector3 move = default, bool sprint = false, Vector2 look = default)
        {
            float dt = PhysicsConstants.FixedDeltaTime;
            Assert.True(Maps.TryGetMapData(MapId, out var data));
            for (int i = 0; i < ticks; i++)
            {
                _person?.InputQueue.Enqueue(new ClientInputUpdate
                {
                    SequenceId = ++_sequence, MoveDirection = move, Sprint = sprint, LookDelta = look, DeltaTime = dt,
                });
                Grid.Clear();
                World.Query(new QueryDescription().WithAll<Transform, ColliderComponent>().WithAny<Velocity, PlayerComponent>(),
                    (Entity e, ref Transform t, ref ColliderComponent c) => Grid.AddOverlapping(t.Position, c.Size, t.Rotation, e, false));
                var contacts = ContactStreams.Of(World);
                contacts.Begin();
                MovementSystem.Update(World, data.WalkMin, data.WalkMax, Grid, Lookup, _sessions, Maps, dt);
                Maps.SyncGeometry(MapId);
                Maps.TryGetGeometry(MapId, out var geometry);
                BodyWorldSystem.Update(MapId, World, geometry, contacts, told: (_, text) => { Told.Add(text); _o.WriteLine($"told: {text}"); });
                contacts.Close();
            }
        }

        private void Ready()
        {
            for (int i = 0; i < 2000; i++)
            {
                Tick(1);
                if (BodyWorldSystem.IsReady(World)) return;
                Thread.Sleep(5);
            }
            Assert.Fail("the default map's body world was not ready in ten seconds");
        }

        public void Dispose()
        {
            BodyWorldSystem.Forget(World);
            try { Directory.Delete(_dir, true); } catch (IOException) { }
        }
    }
}
