using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using Xunit.Abstractions;
using OpenFPS.Geometry;

namespace OpenFPS.Tests;

/// <summary>
/// Boarding a bus: one that stops at a bus stop takes passengers, with a parked car's body, seats and no
/// driver's seat. Get on when it has stopped, ride, and get off at the next stop, not between.
/// </summary>
public class BusBoardingTests
{
    private readonly ITestOutputHelper _o;
    public BusBoardingTests(ITestOutputHelper o) => _o = o;

    private sealed class City
    {
        public MapManager Maps = null!;
        public World World = null!;
        public Dictionary<int, Entity> Lookup = null!;
        public OccupancyService Seats = null!;
        public readonly VehicleSystem Traffic = new();
        public readonly OccupancySystem Occupancy = new();
        public readonly SessionManager Sessions = new();

        public void Tick(int ticks)
        {
            float dt = PhysicsConstants.FixedDeltaTime;
            for (int i = 0; i < ticks; i++)
            {
                Traffic.Update("city", World, dt);
                ParentSystem.Update(World, Lookup);
                Occupancy.Update(World, Lookup);
            }
        }
    }

    private static City Load()
    {
        var c = new City();
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        c.Maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        c.Maps.Initialize();
        var composites = new CompositeService(c.Maps, prefabs,
            new CompositeRepository(Path.Combine(Path.GetTempPath(), "openfps-no-composites-" + Guid.NewGuid())));
        c.Traffic.Spawn(c.Maps, composites);
        c.Seats = new OccupancyService(c.Maps);
        Assert.True(c.Maps.TryGetMap("city", out c.World, out _, out _, out c.Lookup));
        return c;
    }

    private static Entity Bus(City c)
    {
        Entity found = Entity.Null;
        c.World.Query(new QueryDescription().WithAll<VehicleComponent, OccupancyComponent, NameComponent>(),
            (Entity e, ref NameComponent n) => { if (found == Entity.Null && n.Name == "City bus 1") found = e; });
        Assert.NotEqual(Entity.Null, found);
        return found;
    }

    private static float Speed(City c, Entity bus) => c.World.Get<VehicleComponent>(bus).Speed;

    private static UserSession Passenger(City c, Vector3 at)
    {
        var entity = c.World.Create(
            new PlayerComponent { ConnectionId = 1, Username = "rider" },
            EntityType.Player,
            new Transform { Position = at, Rotation = Quaternion.Identity },
            new Velocity { Linear = Vector3.Zero },
            new MaterialComponent { Material = "Generic" },
            new NameComponent { Name = "rider" },
            new ColliderComponent
            {
                Shape = ColliderShape.Cylinder,
                Size = new Vector3(PhysicsConstants.PlayerRadius * 2, PhysicsConstants.PlayerHeight, PhysicsConstants.PlayerRadius * 2),
                IsSolid = true,
            });
        c.Maps.IndexEntity("city", entity);
        var session = new UserSession { ConnectionId = 1, Username = "rider", Entity = entity, CurrentMapId = "city" };
        c.Sessions.AddSession(1, session);
        return session;
    }

    /// <summary>Ticks until the bus has been standing still for a second, or gives up.</summary>
    private static void UntilStopped(City c, Entity bus, int maxSeconds = 120)
    {
        int still = 0;
        for (int i = 0; i < maxSeconds * 30 && still < 30; i++)
        {
            c.Tick(1);
            still = Speed(c, bus) < 0.05f ? still + 1 : 0;
        }
        Assert.True(still >= 30, "the bus never stopped");
    }

    [Fact]
    public void ABusThatStopsAtBusStopsHasItsDriversSeatAndPassengerSeats()
    {
        var c = Load();
        var bus = Bus(c);
        c.Tick(1);                                     // the map's traffic makes its drivers on its first tick
        var seats = c.World.Get<OccupancyComponent>(bus).Seats;
        _o.WriteLine($"City bus 1: {seats.Count} seats");
        Assert.True(seats.Count >= 10, $"a bus with {seats.Count} seats");
        int driver = seats.FindIndex(s => s.Controls);
        Assert.True(driver >= 0, "the bus has no driver's seat");
        Assert.Equal(1, seats.Count(s => s.Controls));
        Entity person = Entity.Null;
        c.World.Query(new QueryDescription().WithAll<OccupantComponent, VehicleDriver>(),
            (Entity e, ref OccupantComponent o) => { if (o.RootEntityId == bus.Id) person = e; });
        Assert.NotEqual(Entity.Null, person);
        Assert.Equal(driver, c.World.Get<OccupantComponent>(person).SeatIndex);
        Assert.False(c.World.Has<Pedestrian>(person), "a driver is not a walker yet");
    }

    [Fact]
    public void WaitAtTheStopGetOnRideAndGetOffAtTheNext()
    {
        var c = Load();
        var bus = Bus(c);
        UntilStopped(c, bus);

        // Standing on the pavement beside the front of the bus: the kerb side is its right.
        var t = c.World.Get<Transform>(bus);
        var right = Vector3.Transform(Vector3.UnitX, t.Rotation);
        var ahead = Vector3.Transform(Vector3.UnitZ, t.Rotation);
        var rider = Passenger(c, t.Position + right * 2.2f + ahead * 3.5f);
        Assert.True(c.Seats.Enter(rider, bus.Id, null, out string on), on);
        _o.WriteLine(on);

        // Carried: it drives off and so do you.
        var boardedAt = c.World.Get<Transform>(rider.Entity).Position;
        int moving = 0;
        for (int i = 0; i < 60 * 30 && moving < 90; i++) { c.Tick(1); if (Speed(c, bus) > 3f) moving++; }
        Assert.True(moving >= 90, "the bus never pulled away");
        float carried = Vector3.Distance(boardedAt, c.World.Get<Transform>(rider.Entity).Position);
        Assert.True(carried > 10f, $"the passenger moved {carried:F1} m while the bus drove");
        Assert.False(c.Seats.Exit(rider, out string refused), "got off a moving bus");
        _o.WriteLine(refused);

        // Off at the next STOP. Standing still at a junction or behind a car is not one: the doors
        // stay shut, and you are told why.
        for (int stops = 0; ; stops++)
        {
            Assert.True(stops < 20, "the bus never served a stop");
            // Long enough to drive round to the next stop without being held anywhere on the way,
            // 137 s on 2026-10-02 (it used to be held by walkers stepping out in front of it).
            UntilStopped(c, bus, 240);
            bool serving = false;
            for (int i = 0; i < 90 && !serving && Speed(c, bus) < 0.05f; i++)
            {
                serving = c.World.Get<SoundEmitterComponent>(bus).ServingStop;
                if (!serving) c.Tick(1);
            }
            if (serving) break;
            Assert.False(c.Seats.Exit(rider, out string shut), "got off with the doors shut, away from a stop");
            // Held in traffic and moving off before the wait was over: refused for that, as right.
            Assert.Contains(OccupancyService.Moving(c.World, bus) ? "moving" : "stops", shut);
            _o.WriteLine(shut);
            for (int i = 0; i < 60 * 30 && Speed(c, bus) < 3f; i++) c.Tick(1);
        }
        Assert.True(c.Seats.Exit(rider, out string off), off);
        _o.WriteLine(off);
        Assert.False(c.World.Has<OccupantComponent>(rider.Entity));
    }

    [Fact]
    public void NobodyGetsOnAMovingBus()
    {
        var c = Load();
        var bus = Bus(c);
        for (int i = 0; i < 30 * 60 && Speed(c, bus) < 5f; i++) c.Tick(1);
        Assert.True(Speed(c, bus) >= 5f);
        var t = c.World.Get<Transform>(bus);
        var rider = Passenger(c, t.Position + Vector3.Transform(Vector3.UnitX, t.Rotation) * 2.2f);
        Assert.False(c.Seats.Enter(rider, bus.Id, null, out string message));
        Assert.Contains("moving", message);
    }
}
