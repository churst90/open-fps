using System.Numerics;
using System.Reflection;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>Each driver is a person in a seat; the voices are static, so these run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DriverSeatCollection
{
    public const string Name = "Driver seats";
}

/// <summary>
/// A street vehicle's driver is a person in its controlling seat (docs/LIVING_WORLD.md section 14, stage 1):
/// their voice is the voice the car used to carry, they yell from the old driver's window, they ride with
/// the car, they go when the car goes, and they are not walkers until stage 3.
/// </summary>
[Collection(DriverSeatCollection.Name)]
public class DriverSeatTests
{
    private readonly ITestOutputHelper _o;
    public DriverSeatTests(ITestOutputHelper o) { _o = o; }

    private const float Dt = 1f / 30f;

    private sealed class City
    {
        public MapManager Maps = null!;
        public World World = null!;
        public Dictionary<int, Entity> Lookup = null!;
        public readonly VehicleSystem Traffic = new();
        public readonly OccupancySystem Occupancy = new();
        public readonly List<(int Id, string Label, TransientSound Sound)> Heard = new();

        public void Tick(int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                Traffic.Update("city", World, Dt);
                Occupancy.Update(World, Lookup);
            }
        }

        public Entity DriverOf(Entity vehicle)
        {
            Entity found = Entity.Null;
            World.Query(new QueryDescription().WithAll<OccupantComponent, VehicleDriver>(),
                (Entity e, ref OccupantComponent o) => { if (o.RootEntityId == vehicle.Id) found = e; });
            return found;
        }

        public List<(Entity Car, Entity Driver, string Voice)> Drivers()
        {
            var found = new List<(Entity, Entity, string)>();
            World.Query(new QueryDescription().WithAll<OccupantComponent, VehicleDriver>(),
                (Entity e, ref OccupantComponent o, ref VehicleDriver d) =>
                {
                    if (Lookup.TryGetValue(o.RootEntityId, out var root)) found.Add((root, e, d.Voice));
                });
            return found.OrderBy(d => d.Item1.Id).ToList();
        }

        public List<Entity> StreetVehicles()
        {
            var found = new List<Entity>();
            World.Query(new QueryDescription().WithAll<VehicleComponent, OccupancyComponent>(),
                (Entity e, ref OccupancyComponent o) => { if (o.Seats.Exists(s => s.Controls)) found.Add(e); });
            return found.OrderBy(e => e.Id).ToList();
        }
    }

    private static City Load(StreetLifeData? life = null)
    {
        var city = new City();
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        city.Maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        city.Maps.Initialize();
        Assert.True(city.Maps.TryGetMapData("city", out var data));
        data.StreetLife = life ?? new StreetLifeData { HornEverySeconds = 0f, HardBrakeEverySeconds = 0f, ParkEverySeconds = 0f, GunfireEverySeconds = 0f, AlarmEverySeconds = 0f };
        city.Traffic.Spawn(city.Maps);
        Assert.True(city.Maps.TryGetMap("city", out city.World, out _, out _, out city.Lookup));
        return city;
    }

    /// <summary>The voices NextDriverVoice hands out, in the same order, for the map.</summary>
    private static List<string> DriverVoices()
        => Speech.VoicesWith("yell").Where(v => !PedestrianSpeech.IsCharacterVoice(v)).ToList();

    private static void ResetVoices()
    {
        var field = typeof(PedestrianSpeech).GetField("_nextVoice", BindingFlags.NonPublic | BindingFlags.Static);
        if (field?.GetValue(null) is System.Collections.IDictionary counter) counter.Clear();
    }

    [Fact]
    public void EveryStreetVehicleHasADriverInItsSeatWithTheVoiceItHad()
    {
        ResetVoices();
        var city = Load();
        city.Tick(1);

        var cars = city.StreetVehicles();
        var drivers = city.Drivers();
        Assert.NotEmpty(cars);
        Assert.Equal(cars.Count, drivers.Count);
        var voices = DriverVoices();
        Assert.NotEmpty(voices);
        for (int i = 0; i < cars.Count; i++)
        {
            var (car, driver, voice) = drivers[i];
            Assert.Equal(cars[i], car);
            Assert.Equal(voices[i % voices.Count], voice);
            var seats = city.World.Get<OccupancyComponent>(car).Seats;
            int seatIndex = city.World.Get<OccupantComponent>(driver).SeatIndex;
            Assert.True(seats[seatIndex].Controls);
            Assert.True(city.World.Get<OccupantComponent>(driver).Controls);
            var health = city.World.Get<HealthComponent>(driver);
            Assert.Equal((100f, 100f), (health.Current, health.Max));
        }
        _o.WriteLine($"{cars.Count} street vehicles, first voice {drivers[0].Voice}, last {drivers[^1].Voice}");
    }

    [Fact]
    public void TheDriverYellsFromTheOldWindowInTheirOwnVoice()
    {
        var city = Load(new StreetLifeData
        {
            HornEverySeconds = 0f, HardBrakeEverySeconds = 0.5f, ParkEverySeconds = 0f,
            GunfireEverySeconds = 0f, AlarmEverySeconds = 0f,
        });
        Vector3 expected = default;
        int atCar = -1;
        string driverVoice = "";
        city.Traffic.Heard = (map, id, label, sounds) =>
        {
            if (!label.StartsWith("speech: ") || city.Heard.Count > 0) return;
            foreach (var sound in sounds) city.Heard.Add((id, label, sound));
            if (!city.Lookup.TryGetValue(id, out var car)) return;
            var t = city.World.Get<Transform>(car);
            var forward = Vector3.Transform(Vector3.UnitZ, t.Rotation);
            var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, forward));
            expected = t.Position + new Vector3(0f, 1.2f, 0f) - right * 0.9f + forward * 0.3f;
            atCar = id;
            var driver = city.DriverOf(car);
            if (driver != Entity.Null) driverVoice = city.World.Get<VehicleDriver>(driver).Voice;
        };
        for (int i = 0; i < 30 * 30 && city.Heard.Count == 0; i++) city.Tick(1);

        var yell = Assert.Single(city.Heard, h => h.Sound.SynthKey.Contains("/yell_"));
        Assert.Equal(atCar, yell.Id);
        Assert.False(string.IsNullOrEmpty(driverVoice));
        Assert.StartsWith("voice:" + driverVoice + "/yell_", yell.Sound.SynthKey);
        Assert.Equal(expected, yell.Sound.Position);
        Assert.True(yell.Sound.OnBody);
        Assert.Equal(new Vector3(-0.9f, 1.2f, 0.3f), yell.Sound.BodyOffset);
        _o.WriteLine($"the driver ({driverVoice}) yelled \"{yell.Label}\" from {yell.Sound.Position}");
    }

    [Fact]
    public void TheDriverRidesWithTheCar()
    {
        var city = Load();
        city.Tick(1);
        var (car, driver, _) = city.Drivers()[0];
        var seats = city.World.Get<OccupancyComponent>(car).Seats;
        var seat = seats[city.World.Get<OccupantComponent>(driver).SeatIndex];
        city.Tick(30);
        var expected = OccupancyService.SeatPosition(city.World.Get<Transform>(car), seat);
        Assert.Equal(expected, city.World.Get<Transform>(driver).Position);
        Assert.Equal(OccupancyService.SeatYaw(city.World.Get<Transform>(car), seat),
                     Yaw(city.World.Get<Transform>(driver).Rotation), 4);
    }

    private static float Yaw(Quaternion q)
    {
        var f = Vector3.Transform(Vector3.UnitZ, q);
        return MathF.Atan2(f.X, f.Z);
    }

    [Fact]
    public void RemovingTheCarTakesItsDriver()
    {
        var city = Load();
        city.Tick(1);
        var (car, driver, _) = city.Drivers()[0];
        var removed = new List<int>();
        city.Traffic.Removed = (_, id) => removed.Add(id);
        Assert.True(city.Traffic.Forget("city", car.Id));
        Assert.False(city.World.IsAlive(driver));
        Assert.Contains(driver.Id, removed);
    }

    [Fact]
    public void ADriverIsNotAWalker()
    {
        var city = Load();
        city.Tick(1);
        var (car, driver, voice) = city.Drivers()[0];
        Assert.False(city.World.Has<Pedestrian>(driver));
        Assert.False(city.Traffic.Moves("city", driver.Id));

        var people = new List<PersonBody>();
        ServerPeopleView.Of(city.World, null).People(people);
        var person = Assert.Single(people, p => p.Id == driver.Id);
        Assert.Equal(voice, person.Voice);
        Assert.False(person.OnFoot);
        Assert.Equal((car.Id, city.World.Get<OccupantComponent>(driver).SeatIndex), (person.RootId, person.SeatIndex));
    }

    [Fact]
    public void AnEmptyDriversSeatIsNotDriven()
    {
        var city = Load();
        city.Tick(1);
        Entity car = Entity.Null;
        for (int i = 0; i < 30 * 30 && car == Entity.Null; i++)
        {
            city.Tick(1);
            foreach (var (c, _, _) in city.Drivers())
                if (city.World.Get<VehicleComponent>(c).Speed > 3f) { car = c; break; }
        }
        Assert.NotEqual(Entity.Null, car);
        var driver = city.DriverOf(car);
        Assert.NotEqual(Entity.Null, driver);
        city.Maps.DestroyEntity("city", driver);
        city.Tick(1);
        Assert.Equal(0f, city.World.Get<VehicleComponent>(car).Speed);
        var stopped = city.World.Get<Transform>(car).Position;
        city.Tick(30);
        Assert.Equal(0f, city.World.Get<VehicleComponent>(car).Speed);
        Assert.Equal(stopped, city.World.Get<Transform>(car).Position);
        Assert.Equal(Entity.Null, city.DriverOf(car));
    }
}
