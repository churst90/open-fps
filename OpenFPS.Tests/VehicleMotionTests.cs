using System.Numerics;
using System.Text.Json;
using Arch.Core;
using OpenFPS.Models;
using OpenFPS.Common.Components;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using OpenFPS.Physics;
using EntityData = OpenFPS.Server.Repositories.EntityData;

namespace OpenFPS.Tests;

/// <summary>
/// How a vehicle on a route moves, one at a time on a map made for the test: the corner speed the friction
/// circle allows, braking along v = sqrt(2 a s) no harder than its brake, stops and dwells, laps, and what a
/// hard stop asks of the tyres. Written for the survivors of the 2026-09-24 mutation run over VehicleSystem.
/// </summary>
public class VehicleMotionTests : IDisposable
{
    /// <summary>The law as a world with the shipped hearing places by.</summary>
    private static readonly OpenFPS.Sound.Hearing.HearingSettings Law = new();

    private const float Dt = 1f / 30f;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "openfps-motion-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    // ── The test map ──────────────────────────────────────────────────────────────────────────

    private static List<Vector3> Circle(float r, int n = 48)
        => Enumerable.Range(0, n).Select(k =>
        {
            double a = 2 * Math.PI * k / n;
            return new Vector3((float)(r * Math.Sin(a)), 0.1f, (float)(r * Math.Cos(a)));
        }).ToList();

    /// <summary>Two 200 m straights joined by two half-circles of radius <paramref name="r"/>; the
    /// first waypoint is the start of the first straight.</summary>
    private static List<Vector3> Stadium(float r, float straight = 200f)
    {
        var pts = new List<Vector3>();
        for (int k = 0; k < 20; k++) pts.Add(new Vector3(r, 0.1f, straight * k / 20f));                       // north
        for (int k = 0; k < 24; k++) { double a = Math.PI * k / 24; pts.Add(new Vector3((float)(r * Math.Cos(a)), 0.1f, straight + (float)(r * Math.Sin(a)))); }
        for (int k = 0; k < 20; k++) pts.Add(new Vector3(-r, 0.1f, straight - straight * k / 20f));           // south
        for (int k = 0; k < 24; k++) { double a = Math.PI * k / 24; pts.Add(new Vector3(-(float)(r * Math.Cos(a)), 0.1f, -(float)(r * Math.Sin(a)))); }
        return pts;
    }

    private sealed class Rig
    {
        public required VehicleSystem Vehicles;
        public required World World;
        public required int Id;
        public required Entity Entity;
        public VehicleSystem.Inspection State
        {
            get { Assert.True(Vehicles.TryInspect("motion", Id, out var s)); return s; }
        }
        public Vector3 Position => World.Get<Transform>(Entity).Position;
        /// <summary>The map's doors, when a test needs them to move (a door with a sensor or a closer).</summary>
        public DoorSystem? Doors;
        public void Tick(int n = 1)
        {
            for (int i = 0; i < n; i++)
            {
                Vehicles.Update("motion", World, Dt);
                Doors?.Update(World, Dt, _ => { });
            }
        }
    }

    private Rig Build(List<Vector3> track, VehicleData vehicle, List<TrackStopData>? stops = null, float width = 12f,
                      List<VehicleData>? more = null, bool shuttle = false, StreetLifeData? life = null,
                      List<EntityData>? entities = null)
    {
        string maps = Path.Combine(_dir, "maps");
        Directory.CreateDirectory(maps);
        if (!shuttle) vehicle.Track ??= "loop";
        var vehicles = new List<VehicleData> { vehicle };
        if (more != null) vehicles.AddRange(more);
        var data = new MapData
        {
            Id = "motion",
            MinBound = new Vector3(-400, -10, -400),
            MaxBound = new Vector3(400, 50, 600),
            Tracks = new List<TrackData> { new() { Id = "loop", Waypoints = track, WidthMetres = width, Stops = stops ?? new() } },
            Vehicles = vehicles,
            StreetLife = life,
            Entities = entities ?? new(),
        };
        File.WriteAllText(Path.Combine(maps, "motion.json"), JsonSerializer.Serialize(data, MapRepository.JsonOptions));
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var manager = new MapManager(new MapRepository(maps), prefabs);
        manager.Initialize();
        var system = new VehicleSystem();
        system.Spawn(manager);
        Assert.True(manager.TryGetMap("motion", out World world, out _, out _, out _));
        Entity found = Entity.Null;
        world.Query(new QueryDescription().WithAll<NameComponent>(), (Entity e, ref NameComponent n) =>
        {
            if (n.Name == vehicle.Name) found = e;
        });
        Assert.True(found != Entity.Null, "the vehicle was not spawned");
        _lastWorld = world;
        return new Rig { Vehicles = system, World = world, Id = found.Id, Entity = found };
    }

    private World? _lastWorld;

    /// <summary>Every entity the last map spawned, by name.</summary>
    private Dictionary<string, Entity> Spawned()
    {
        var all = new Dictionary<string, Entity>();
        _lastWorld!.Query(new QueryDescription().WithAll<NameComponent>(), (Entity e, ref NameComponent n) => all[n.Name] = e);
        return all;
    }

    private static VehicleData Car(string name = "Car", float topKmh = 250f, float corneringG = 0.5f, float gripG = 0f,
                                   float accel = 3f, float brake = 4f, float start = 0f, string preset = "i4_economy", float lane = 0f)
        => new()
        {
            Name = name, Preset = preset, TopSpeedKmh = topKmh, CorneringG = corneringG, GripG = gripG,
            AccelerationMps2 = accel, BrakingMps2 = brake, StartOffsetMetres = start, LaneOffsetMetres = lane,
        };

    // ── Cornering ─────────────────────────────────────────────────────────────────────────────

    /// <summary>Round a constant bend a car settles at sqrt(mu G R), using all of its cornering and
    /// all of its tyres when the map gives no separate grip.</summary>
    [Fact]
    public void RoundABendACarHoldsTheSpeedItsCorneringAllows()
    {
        var rig = Build(Circle(60f), Car(corneringG: 0.5f));
        rig.Tick(600);
        var s = rig.State;
        float limit = MathF.Sqrt(0.5f * Earth.StandardGravity * 60f);
        Assert.InRange(s.Speed, limit * 0.95f, limit * 1.02f);
        Assert.InRange(s.TyreDemand, 0.9f, 1.05f);
    }

    /// <summary>A car with more grip than it corners on uses only that share of its tyres: the rule that
    /// stopped every city vehicle screeching through every junction.</summary>
    [Fact]
    public void GripAboveTheCorneringNumberIsHeadroom()
    {
        var rig = Build(Circle(60f), Car(corneringG: 0.4f, gripG: 0.8f));
        rig.Tick(600);
        var s = rig.State;
        Assert.InRange(s.Speed, MathF.Sqrt(0.4f * Earth.StandardGravity * 60f) * 0.95f, MathF.Sqrt(0.4f * Earth.StandardGravity * 60f) * 1.02f);
        Assert.InRange(s.TyreDemand, 0.45f, 0.55f);
    }

    /// <summary>A top speed below the corner's is the one it holds.</summary>
    [Fact]
    public void TheTopSpeedCapsIt()
    {
        var rig = Build(Circle(60f), Car(topKmh: 36f, corneringG: 1.0f));
        rig.Tick(600);
        Assert.InRange(rig.State.Speed, 9.9f, 10.01f);
        // Under its corner limit it uses (v / limit)^2 of its tyres, not all of them.
        float share = 10f / MathF.Sqrt(1.0f * Earth.StandardGravity * 60f);
        Assert.InRange(rig.State.TyreDemand, share * share * 0.9f, share * share * 1.1f);
    }

    /// <summary>Into a bend off a straight it has already slowed to the corner's speed, braking no harder
    /// than its brake: it reads the line a braking distance (v^2/2a) ahead.</summary>
    [Fact]
    public void ItBrakesForABendBeforeReachingIt()
    {
        const float r = 30f, brake = 3f;
        var rig = Build(Stadium(r), Car(topKmh: 90f, corneringG: 0.5f, brake: brake));
        float bend = MathF.Sqrt(0.5f * Earth.StandardGravity * r);
        float prev = rig.State.Speed, worstDecel = 0f, fastestInBend = 0f;
        for (int i = 0; i < 30 * 60; i++)
        {
            rig.Tick();
            var s = rig.State;
            worstDecel = MathF.Max(worstDecel, (prev - s.Speed) / Dt);
            prev = s.Speed;
            // Well inside a bend: past its first ten metres, on the northern half-circle.
            var p = rig.Position;
            if (p.Z > 212f) fastestInBend = MathF.Max(fastestInBend, s.Speed);
        }
        Assert.True(worstDecel <= brake + 0.05f, $"it braked at {worstDecel:F2} m/s^2 on a {brake} m/s^2 brake");
        Assert.True(fastestInBend <= bend * 1.06f, $"it was doing {fastestInBend:F1} m/s in a {bend:F1} m/s bend");
        Assert.True(fastestInBend >= bend * 0.9f, $"it crawled round a {bend:F1} m/s bend at {fastestInBend:F1}");
    }

    // ── Laps ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void LapsAreCountedOnceEachAndTheDistanceWrapsRound()
    {
        var rig = Build(Circle(40f), Car(topKmh: 72f, corneringG: 1.5f));
        double travelled = 0;
        float lapLength = rig.State.LapLength;
        for (int i = 0; i < 30 * 120; i++)
        {
            float lapBefore = rig.State.Lap;
            int lapsBefore = rig.State.Laps;
            rig.Tick();
            travelled += rig.State.Speed * Dt;
            var s = rig.State;
            Assert.InRange(s.Lap, 0f, lapLength);
            // A lap is counted on the tick the distance wraps, and on no other.
            Assert.Equal(lapsBefore + (s.Lap < lapBefore ? 1 : 0), s.Laps);
        }
        Assert.Equal((int)(travelled / lapLength), rig.State.Laps);
        Assert.True(rig.State.Laps >= 4);
    }

    // ── Stops ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>It stops where the map says, stands for the dwell, and brakes in by v = sqrt(2 a s): still
    /// near that curve twenty metres out, and never harder than its brake.</summary>
    [Fact]
    public void AStopIsMadeWhereAndForAsLongAsTheMapSays()
    {
        const float brake = 3f, at = 180f, dwell = 5f;
        var rig = Build(Circle(80f), Car(topKmh: 70f, corneringG: 1.0f, brake: brake),
                        new() { new TrackStopData { AtMetres = at, DwellSeconds = dwell, Kind = "stop" } });
        float prev = rig.State.Speed, worstDecel = 0f, at20 = -1f, haltedAt = -1f;
        int stillTicks = 0;
        for (int i = 0; i < 30 * 40 && (haltedAt < 0 || rig.State.Speed == 0f); i++)
        {
            rig.Tick();
            var s = rig.State;
            worstDecel = MathF.Max(worstDecel, (prev - s.Speed) / Dt);
            prev = s.Speed;
            if (at20 < 0 && s.Lap >= at - 20f) at20 = s.Speed;
            if (s.Speed == 0f) { stillTicks++; if (haltedAt < 0) haltedAt = s.Lap; }
        }
        // Braking at its own rate in 1/30 s steps it rolls a little past the ideal curve's end.
        Assert.InRange(haltedAt, at - 0.4f, at + 0.4f);
        Assert.InRange(stillTicks * Dt, dwell - 0.1f, dwell + 0.2f);
        float curve = MathF.Sqrt(2f * brake * 20f);
        Assert.InRange(at20, curve * 0.8f, curve * 1.05f);
        Assert.True(worstDecel <= brake + 0.05f, $"it braked at {worstDecel:F2} m/s^2 on a {brake} m/s^2 brake");
    }

    /// <summary>Having served a stop it pulls away and does not serve it again, until next lap.</summary>
    [Fact]
    public void AStopIsServedOnceALap()
    {
        var rig = Build(Circle(40f), Car(topKmh: 50f, corneringG: 1.0f),
                        new() { new TrackStopData { AtMetres = 100f, DwellSeconds = 2f, Kind = "stop" } });
        int halts = 0;
        bool still = false;
        float lapLength = rig.State.LapLength;
        for (int guard = 0; rig.State.Laps < 2; guard++)
        {
            Assert.True(guard < 30 * 120, "two laps never came");
            rig.Tick();
            bool now = rig.State.Speed == 0f;
            if (now && !still) halts++;
            still = now;
        }
        Assert.Equal(2, halts);
        Assert.True(lapLength > 200f);
    }

    /// <summary>A vehicle that starts past a stop goes to the next one ahead, not back round.</summary>
    [Fact]
    public void ItHeadsForTheStopAheadOfWhereItStarts()
    {
        var rig = Build(Circle(60f), Car(start: 150f, corneringG: 1.0f, topKmh: 50f),
                        new() { new TrackStopData { AtMetres = 100f, DwellSeconds = 3f },
                                new TrackStopData { AtMetres = 300f, DwellSeconds = 3f } });
        Assert.Equal(1, rig.State.NextStop);
        for (int guard = 0; rig.State.Speed > 0f; guard++) { Assert.True(guard < 30 * 60, "it never stopped"); rig.Tick(); }
        Assert.InRange(rig.State.Lap, 299.6f, 300.4f);
    }

    /// <summary>A bus stop is for buses: a car on the same route drives past it.</summary>
    [Fact]
    public void ABusStopStopsBusesAndNotCars()
    {
        var stops = new List<TrackStopData> { new() { AtMetres = 120f, DwellSeconds = 4f, Kind = "bus_stop", ForPreset = "bus" } };
        var car = Build(Circle(60f), Car(topKmh: 50f, corneringG: 1.0f), stops);
        car.Tick(30 * 30);
        Assert.True(car.State.Laps >= 1 && car.State.DwellLeft <= 0f);

        var bus = Build(Circle(60f), Car(name: "Bus", preset: "school_bus_na", topKmh: 50f, corneringG: 1.0f), stops);
        bool stopped = false;
        for (int i = 0; i < 30 * 30 && !stopped; i++) { bus.Tick(); stopped = bus.State.DwellLeft > 0f; }
        Assert.True(stopped, "the bus drove past its own stop");
        Assert.InRange(bus.State.Lap, 119.6f, 120.4f);
    }

    // ── What the map leaves out ───────────────────────────────────────────────────────────────

    /// <summary>A vehicle given no brake or acceleration gets 5.5 and 3.2 m/s^2, and one given no
    /// grip corners and grips on its cornering number.</summary>
    [Fact]
    public void DefaultsForWhatTheMapDoesNotSay()
    {
        var rig = Build(Circle(60f), Car(accel: 0f, brake: 0f, corneringG: 0.5f, gripG: 0f));
        Assert.Equal(5.5f, rig.State.Brake);
        Assert.Equal(3.2f, rig.State.Accel);
        // It starts at speed: a lap in progress, not a standing start.
        Assert.InRange(rig.State.Speed, MathF.Sqrt(0.5f * Earth.StandardGravity * 60f) * 0.95f, MathF.Sqrt(0.5f * Earth.StandardGravity * 60f) * 1.02f);
    }

    /// <summary>A lane offset wider than the road is held to the road: no further out than half the
    /// width less a car's clearance.</summary>
    [Fact]
    public void ALaneIsHeldToTheRoad()
    {
        var rig = Build(Circle(60f), Car(lane: 100f, corneringG: 1.0f, topKmh: 40f), width: 12f);
        rig.Tick(30);
        var p = rig.Position;
        float radius = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
        // Half the road less 1.2 m is 4.8 m; the polygon's chords and the line's smoothing sit about
        // 0.3 m inside a true circle.
        Assert.InRange(radius, 60f - 5.3f, 60f + 5.3f);
        Assert.True(MathF.Abs(radius - 60f) > 4f, $"it is {radius:F1} m out: the lane was not used at all");
    }

    // ── Standing on the brakes ────────────────────────────────────────────────────────────────

    /// <summary>A hard stop sheds speed at 0.92 of the tyres' grip down to the speed asked for, with the
    /// tyres reported near their limit meanwhile.</summary>
    [Fact]
    public void AHardStopBrakesAtWhatTheTyresGive()
    {
        var rig = Build(Stadium(200f, 400f), Car(topKmh: 60f, corneringG: 0.5f, gripG: 0.8f, brake: 2f));
        rig.Tick(30 * 3);
        float from = rig.State.Speed;
        Assert.True(from > 15f);
        Assert.True(rig.Vehicles.BrakeHard("motion", rig.Id, 3f));
        float prev = from, worstDecel = 0f, worstDemand = 0f, lowest = from;
        for (int i = 0; i < 30 * 4; i++)
        {
            rig.Tick();
            var s = rig.State;
            worstDecel = MathF.Max(worstDecel, (prev - s.Speed) / Dt);
            worstDemand = MathF.Max(worstDemand, s.TyreDemand);
            lowest = MathF.Min(lowest, s.Speed);
            prev = s.Speed;
        }
        float expected = 0.92f * 0.8f * Earth.StandardGravity;
        Assert.InRange(worstDecel, expected * 0.97f, expected * 1.01f);
        Assert.InRange(lowest, 2.9f, 3.3f);
        Assert.InRange(worstDemand, 0.85f, 1.0f);
        Assert.False(rig.Vehicles.BrakeHard("motion", -12345, 1f));
        // A moment, not a new speed limit: it gets going again.
        rig.Tick(30 * 12);
        Assert.True(rig.State.Speed > from * 0.9f, $"still at {rig.State.Speed:F1} m/s twelve seconds after a hard stop from {from:F1}");
    }

    // ── What a preset becomes ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// A map names a preset and gets the right kind of thing (road vehicle, aircraft, small machine or person),
    /// each with its own voice prefix, size, solidity and description; an unknown preset, or a missing or too
    /// short track, spawns nothing.
    /// </summary>
    [Fact]
    public void APresetBecomesTheRightKindOfThing()
    {
        var road = new Vector3(0, 0.1f, 0); var end = new Vector3(0, 0.1f, 50);
        var rig = Build(Circle(60f), Car(name: "Car", corneringG: 1f), more: new()
        {
            new() { Name = "Plane", Preset = "airliner", RoadStart = road + new Vector3(0, 300, 0), RoadEnd = end + new Vector3(0, 300, 0) },
            new() { Name = "Mower", Preset = "mower_push", RoadStart = road, RoadEnd = end },
            new() { Name = "Person", Preset = "walker", RoadStart = road, RoadEnd = end },
            new() { Name = "Nothing", Preset = "no_such_machine", RoadStart = road, RoadEnd = end },
            new() { Name = "Lost", Preset = "i4_economy", Track = "no_such_track" },
            new() { Name = "Nowhere", Preset = "i4_economy", RoadStart = road, RoadEnd = road },
        });
        var w = rig.World;
        var all = Spawned();
        Assert.False(all.ContainsKey("Nothing"));
        Assert.False(all.ContainsKey("Lost"));
        Assert.False(all.ContainsKey("Nowhere"));      // no track and no road: its heading would be NaN

        var car = all["Car"]; var plane = all["Plane"]; var mower = all["Mower"]; var person = all["Person"];
        var profile = OpenFPS.Models.MachineRegistry.VehicleFor("i4_economy");
        var air = OpenFPS.Sound.AircraftProfile.ByName("airliner");

        Assert.Equal("engine:i4_economy", w.Get<SoundEmitterComponent>(car).SoundId);
        Assert.Equal("aircraft:airliner", w.Get<SoundEmitterComponent>(plane).SoundId);
        Assert.Equal("machine:mower_push", w.Get<SoundEmitterComponent>(mower).SoundId);
        Assert.False(w.Has<SoundEmitterComponent>(person));
        Assert.False(w.Has<VehicleComponent>(person));
        foreach (var e in new[] { car, plane, mower })
        {
            var em = w.Get<SoundEmitterComponent>(e);
            Assert.True(em.IsSynth);
            Assert.Equal(3f, em.MinDistance);
            Assert.Equal(OpenFPS.Sound.PlaybackMode.LoopOne, em.Mode);
        }
        Assert.Equal(Law.AudibleRange(profile.SourceLevelDb, Law.InForce(OpenFPS.Models.ModelKindTable.WorkingDistanceOf("engine:i4_economy"))), w.Get<SoundEmitterComponent>(car).Range);
        Assert.Equal(Law.AudibleRange(air.SourceLevelDb), w.Get<SoundEmitterComponent>(plane).Range);

        Assert.Equal(new Vector3(profile.WidthMetres, profile.HeightMetres, profile.LengthMetres), w.Get<ColliderComponent>(car).Size);
        Assert.Equal(new Vector3(air.WingspanMetres, 6f, air.LengthMetres), w.Get<ColliderComponent>(plane).Size);
        Assert.Equal(new Vector3(0.6f, 1.0f, 0.9f), w.Get<ColliderComponent>(mower).Size);
        Assert.Equal(new Vector3(0.5f, 1.8f, 0.5f), w.Get<ColliderComponent>(person).Size);
        Assert.True(w.Get<ColliderComponent>(car).IsSolid);
        Assert.True(w.Get<ColliderComponent>(mower).IsSolid);
        Assert.False(w.Get<ColliderComponent>(plane).IsSolid);
        Assert.False(w.Get<ColliderComponent>(person).IsSolid);

        Assert.Equal(2, w.Get<VehicleComponent>(car).MaxSeats);
        Assert.Equal(0, w.Get<VehicleComponent>(plane).MaxSeats);
        Assert.Equal(0, w.Get<VehicleComponent>(mower).MaxSeats);
        Assert.Equal("i4_economy", w.Get<VehicleComponent>(car).VehicleType);

        Assert.Equal($"{profile.Engine.Name}, driving the road", w.Get<IdentityComponent>(car).Description);
        Assert.Equal($"{air.Name}, in the air", w.Get<IdentityComponent>(plane).Description);
        Assert.EndsWith(", being worked", w.Get<IdentityComponent>(mower).Description);
        Assert.Equal("walking", w.Get<IdentityComponent>(person).Description);
        Assert.Equal("Person", w.Get<IdentityComponent>(person).Name);

        // A shuttle starts at its road's start, facing its end.
        var mt = w.Get<Transform>(mower);
        Assert.Equal(road, mt.Position);
        Assert.Equal(Quaternion.CreateFromYawPitchRoll(0f, 0f, 0f), mt.Rotation);
    }

    [Fact]
    public void ATrackOfFewerThanThreePointsSpawnsNothing()
    {
        string maps = Path.Combine(_dir, "maps");
        Directory.CreateDirectory(maps);
        var data = new MapData
        {
            Id = "motion",
            Tracks = new List<TrackData> { new() { Id = "loop", Waypoints = new() { Vector3.Zero, Vector3.UnitZ * 50 } } },
            Vehicles = new List<VehicleData> { Car() },
        };
        data.Vehicles[0].Track = "loop";
        File.WriteAllText(Path.Combine(maps, "motion.json"), JsonSerializer.Serialize(data, MapRepository.JsonOptions));
        var manager = new MapManager(new MapRepository(maps), new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs")));
        manager.Initialize();
        var system = new VehicleSystem();
        system.Spawn(manager);
        Assert.Equal(0, system.Count);
    }

    /// <summary>A road vehicle on a map with street life is on the street and carries its horn;
    /// without street life, or as a mower, it is not.</summary>
    [Fact]
    public void OnlyRoadVehiclesOnAStreetMapAreOnTheStreet()
    {
        var road = new Vector3(0, 0.1f, 0); var end = new Vector3(0, 0.1f, 50);
        var rig = Build(Circle(60f), Car(corneringG: 1f), life: new StreetLifeData(),
                        more: new() { new() { Name = "Mower", Preset = "mower_push", RoadStart = road, RoadEnd = end } });
        Assert.True(rig.Vehicles.TryInspect("motion", rig.Id, out var car));
        Assert.True(car.OnStreet);
        Assert.Equal(OpenFPS.Sound.VehicleProfile.HornFor(OpenFPS.Models.MachineRegistry.VehicleFor("i4_economy")), car.Horn);
        Assert.True(rig.Vehicles.TryInspect("motion", Spawned()["Mower"].Id, out var mower));
        Assert.False(mower.OnStreet);
        Assert.Equal("", mower.Horn);

        var quiet = Build(Circle(60f), Car(corneringG: 1f));
        Assert.False(quiet.State.OnStreet);
    }

    // ── Shuttles ──────────────────────────────────────────────────────────────────────────────

    /// <summary>A shuttle runs out and back along a straight road: up to speed, braking by v = sqrt(2 a s) to
    /// stop at the end, turning round over 2.5 s, waiting, and back at the next speed in its list.</summary>
    [Fact]
    public void AShuttleRunsOutTurnsWaitsAndComesBack()
    {
        var a = new Vector3(0, 0.1f, 0); var b = new Vector3(0, 0.1f, 100);
        var rig = Build(Circle(60f), new VehicleData
        {
            Name = "Van", Preset = "diesel_i4", RoadStart = a, RoadEnd = b, SpeedsKmh = new[] { 36f, 18f },
            AccelerationMps2 = 2f, BrakingMps2 = 3f, WaitSeconds = 1f, StartDelaySeconds = 0.5f,
        }, shuttle: true);
        float prev = 0f, top = 0f, worstUp = 0f, worstDown = 0f;
        int firstMove = -1, arrived = -1, leftAgain = -1;
        float returnTop = 0f;
        for (int i = 0; i < 30 * 40; i++)
        {
            rig.Tick();
            var s = rig.State;
            var p = rig.Position;
            if (firstMove < 0 && s.Speed > 0f) firstMove = i;
            worstUp = MathF.Max(worstUp, (s.Speed - prev) / Dt);
            worstDown = MathF.Max(worstDown, (prev - s.Speed) / Dt);
            if (arrived < 0) top = MathF.Max(top, s.Speed);
            if (arrived < 0 && firstMove >= 0 && s.Speed == 0f)
            {
                arrived = i;
                Assert.InRange(p.Z, 99.9f, 100.01f);
            }
            if (arrived >= 0 && leftAgain < 0 && s.Speed > 0f) leftAgain = i;
            if (leftAgain >= 0) returnTop = MathF.Max(returnTop, s.Speed);
            prev = s.Speed;
        }
        // The start delay, then the wait, before it moves at all.
        Assert.InRange(firstMove * Dt, 1.5f - 0.1f, 1.5f + 0.1f);
        Assert.InRange(top, 9.9f, 10.01f);
        Assert.True(worstUp <= 2f + 0.01f, $"accelerated at {worstUp:F2} m/s^2 on 2");
        Assert.True(worstDown <= 3f + 0.01f, $"braked at {worstDown:F2} m/s^2 on 3");
        // 2.5 s turning round and 1 s waiting.
        Assert.InRange((leftAgain - arrived) * Dt, 3.5f - 0.1f, 3.5f + 0.15f);
        Assert.InRange(returnTop, 4.9f, 5.01f);
        Assert.True(rig.Position.Z < 99f, "it did not come back");
    }

    /// <summary>Turned round, it faces the other way; half way through the turn it is side-on.</summary>
    [Fact]
    public void AShuttleTurnsRoundSmoothly()
    {
        var rig = Build(Circle(60f), new VehicleData
        {
            Name = "Van", Preset = "diesel_i4", RoadStart = new Vector3(0, 0.1f, 0), RoadEnd = new Vector3(0, 0.1f, 20),
            SpeedsKmh = new[] { 18f }, AccelerationMps2 = 2f, BrakingMps2 = 3f, WaitSeconds = 0.1f,
        }, shuttle: true);
        float Yaw() { var q = rig.World.Get<Transform>(rig.Entity).Rotation; return MathF.Atan2(2f * (q.W * q.Y), 1f - 2f * q.Y * q.Y); }
        for (int guard = 0; !(rig.State.Speed == 0f && rig.Position.Z > 19.9f); guard++) { Assert.True(guard < 30 * 20); rig.Tick(); }
        Assert.InRange(MathF.Abs(Yaw()), 0f, 0.01f);
        // It eases in (smoothstep): 0.156 of the half-turn at a quarter of the time.
        rig.Tick((int)(0.625f / Dt));
        Assert.InRange(MathF.Abs(Yaw()), MathF.PI * 0.12f, MathF.PI * 0.2f);
        rig.Tick((int)(0.625f / Dt));
        Assert.InRange(MathF.Abs(Yaw()), MathF.PI / 2 - 0.1f, MathF.PI / 2 + 0.1f);
        rig.Tick((int)(1.5f / Dt));
        Assert.InRange(MathF.Abs(Yaw()), MathF.PI - 0.01f, MathF.PI + 0.01f);
    }

    /// <summary>A shuttle given no speeds or wait gets 30/60/90 km/h and four seconds.</summary>
    [Fact]
    public void AShuttlesDefaults()
    {
        var rig = Build(Circle(60f), new VehicleData
        {
            Name = "Van", Preset = "diesel_i4", RoadStart = new Vector3(0, 0.1f, 0), RoadEnd = new Vector3(0, 0.1f, 300),
            AccelerationMps2 = 5f, BrakingMps2 = 5f,
        }, shuttle: true);
        Assert.Equal(4f, rig.State.Wait);
        int moved = -1; float top = 0f;
        for (int i = 0; i < 30 * 30; i++) { rig.Tick(); if (moved < 0 && rig.State.Speed > 0f) moved = i; top = MathF.Max(top, rig.State.Speed); }
        Assert.InRange(moved * Dt, 3.9f, 4.1f);
        Assert.InRange(top, 30f / 3.6f - 0.01f, 30f / 3.6f + 0.01f);
    }

    // ── Parking ───────────────────────────────────────────────────────────────────────────────

    /// <summary>A door eight metres to the kerb side of the first straight of a 400 m stadium, facing
    /// the road.</summary>
    private static EntityData DoorAt(float x, float z, float y = 0.1f, string prefab = "door")
        => new() { EntityId = 9000 + (int)z, PrefabId = prefab, Position = new Vector3(x, y + 1.05f, z),
                   Rotation = Quaternion.CreateFromYawPitchRoll(MathF.PI / 2, 0f, 0f) };

    private static readonly StreetLifeData ParkNow = new() { ParkEverySeconds = 0.001f, HornEverySeconds = 0f, HardBrakeEverySeconds = 0f };

    /// <summary>
    /// Somebody parks by a door, goes in and comes back, in order and on time: pull in two metres toward the
    /// kerb, key off, car door, round the back at a walking pace, the building's door, in, shut; later the
    /// same the other way, and ease back into the lane over eighteen metres.
    /// </summary>
    [Fact]
    public void SomebodyParksGoesInAndComesBack()
    {
        var rig = Build(Stadium(60f, 400f), Car(topKmh: 40f, corneringG: 1.0f, brake: 3f), life: ParkNow,
                        entities: new() { DoorAt(68f, 200f) });
        var heard = new List<(string Label, int Tick)>();
        int tick = 0;
        rig.Vehicles.Heard = (map, id, label, sounds) => heard.Add((label, tick));
        rig.Tick(66);                                            // doors are looked for two seconds in
        Assert.Equal(1, rig.State.Spots);
        var door = Spawned().Values.First(e => rig.World.Has<DoorComponent>(e));

        // Pulling in.
        float prev = rig.State.Speed, worstDecel = 0f;
        for (; rig.State.Park != "Parked"; tick++)
        {
            Assert.True(tick < 30 * 120, "it never parked");
            rig.Tick();
            worstDecel = MathF.Max(worstDecel, (prev - rig.State.Speed) / Dt);
            prev = rig.State.Speed;
        }
        var s = rig.State;
        Assert.True(worstDecel <= 3.05f, $"it braked at {worstDecel:F2} m/s^2 to park");
        Assert.InRange(s.Lap, s.SpotAt - 0.4f, s.SpotAt + 0.6f);
        Assert.Equal(2f, s.KerbShift, 2);
        Assert.InRange(rig.Position.X, 61.9f, 62.1f);           // two metres toward the kerb
        int parked = tick;

        // Everything after, timed from stopping.
        int keyOff = -1, carDoor = -1, outOfCar = -1, doorOpen = -1, indoors = -1, doorShut = -1, keyOn = -1, pullOut = -1;
        float walkTop = 0f, halfway = -1f; Vector3 lastPerson = default; bool hadPerson = false;
        for (; rig.State.Park != "" && tick < parked + 30 * 400; tick++)
        {
            rig.Tick();
            var st = rig.State;
            bool running = rig.World.Get<SoundEmitterComponent>(rig.Entity).SynthRunning;
            if (keyOff < 0 && !running) keyOff = tick;
            if (keyOff >= 0 && keyOn < 0 && running) keyOn = tick;
            if (carDoor < 0 && heard.Exists(h => h.Label == "car door")) carDoor = tick;
            var person = Spawned().TryGetValue("driver of Car", out var pe) && rig.World.IsAlive(pe) ? pe : Entity.Null;
            if (person != Entity.Null)
            {
                var pp = rig.World.Get<Transform>(person).Position;
                if (outOfCar < 0) outOfCar = tick;
                if (hadPerson) walkTop = MathF.Max(walkTop, Vector3.Distance(pp, lastPerson) / Dt);
                lastPerson = pp; hadPerson = true;
            }
            else if (hadPerson && indoors < 0) { indoors = tick; hadPerson = false; }
            else hadPerson = false;
            float target = rig.World.Get<DoorComponent>(door).Target;
            if (doorOpen < 0 && target > 0f) doorOpen = tick;
            if (doorOpen >= 0 && doorShut < 0 && target <= 0f) doorShut = tick;
            if (pullOut < 0 && st.Park == "PullOut") pullOut = tick;
            if (st.Park == "PullOut" && halfway < 0f && st.Lap - st.SpotAt >= 9f) halfway = st.KerbShift;
        }
        float T(int t) => (t - parked) * Dt;
        Assert.InRange(T(keyOff), 1.1f, 1.35f);
        Assert.InRange(T(carDoor), 2.1f, 2.35f);
        Assert.InRange(T(outOfCar), 2.9f, 3.15f);
        Assert.InRange(walkTop, 1.3f, 1.4f);
        Assert.True(doorOpen > outOfCar && doorShut > doorOpen && indoors > doorOpen,
                    $"out {T(outOfCar):F1}, door open {T(doorOpen):F1}, indoors {T(indoors):F1}, shut {T(doorShut):F1}");
        Assert.True(keyOn > doorShut && pullOut > keyOn, $"key on {T(keyOn):F1}, pulled out {T(pullOut):F1}");
        // Away for sixty seconds or more.
        Assert.True(T(keyOn) > 60f, $"back after only {T(keyOn):F0} s");
        Assert.Equal(2, heard.FindAll(h => h.Label == "car door").Count);

        // Back into the lane over eighteen metres — half way out at nine — then free of the spot.
        Assert.InRange(halfway, 0.85f, 1.15f);
        Assert.Equal("", rig.State.Park);
        Assert.Equal(0f, rig.State.KerbShift);
    }

    /// <summary>
    /// An outside door found open is shut behind them, whoever is about (Cody, 2026-10-08: "An outside door
    /// without a closer: an NPC shuts it behind them"; 2026-10-10: "regardless of a player is around or
    /// not"). This reverses 2026-10-02, when a door found open was left because a rider had shut Brandt
    /// Court's front door on Cody, who had opened it to listen to the street. Only a body in the doorway
    /// holds it, and a player five metres in from it is not in the doorway.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADoorFoundOpenIsShutBehindThemWhoeverIsAbout(bool playerNear)
    {
        var rig = Build(Stadium(60f, 400f), Car(topKmh: 40f, corneringG: 1.0f, brake: 3f), life: ParkNow,
                        entities: new() { DoorAt(68f, 200f) });
        rig.Tick(66);
        var door = Spawned().Values.First(e => rig.World.Has<DoorComponent>(e));
        int tick = 0;
        for (; rig.State.Park != "Parked"; tick++) { Assert.True(tick < 30 * 120, "it never parked"); rig.Tick(); }
        Assert.True(DoorSystem.Set(rig.World, door, open: true));
        // Inside, five metres in from the doorway, listening to the street.
        if (playerNear)
            rig.World.Create(new PlayerComponent { Username = "cody" }, new Transform { Position = new Vector3(73f, 0.1f, 200f), Rotation = Quaternion.Identity });
        bool wentIn = false, everShut = false;
        for (int t = 0; rig.State.Park != "" && t < 30 * 400; t++)
        {
            rig.Tick();
            if (!Spawned().TryGetValue("driver of Car", out var pe) || !rig.World.IsAlive(pe)) wentIn = true;
            everShut |= rig.World.Get<DoorComponent>(door).Target <= 0f;
        }
        Assert.True(wentIn);
        Assert.Equal("", rig.State.Park);
        Assert.True(everShut, "an outside door found open was left open");
    }

    /// <summary>An automatic door opens for the driver coming up to it, either way, and shuts itself; a door
    /// with a closer is left to its closer.</summary>
    [Theory]
    [InlineData("auto_sliding_door")]
    [InlineData("steel_door")]
    [InlineData("glass_front_door")]
    public void ADoorThatShutsItselfIsLeftToDoSo(string prefab)
    {
        var rig = Build(Stadium(60f, 400f), Car(topKmh: 40f, corneringG: 1.0f, brake: 3f), life: ParkNow,
                        entities: new() { DoorAt(68f, 200f, prefab: prefab) });
        rig.Doors = new DoorSystem();
        rig.Tick(66);
        Assert.Equal(1, rig.State.Spots);
        var door = Spawned().Values.First(e => rig.World.Has<DoorComponent>(e));
        for (int t = 0; rig.State.Park != "Parked"; t++) { Assert.True(t < 30 * 120, "it never parked"); rig.Tick(); }

        int opened = 0;
        bool wasOpen = false, wentIn = false, cameOut = false, shutWhileIndoors = false;
        float openWhenThrough = 0f;
        for (int t = 0; rig.State.Park != "" && t < 30 * 400; t++)
        {
            rig.Tick();
            var d = rig.World.Get<DoorComponent>(door);
            if (d.Openness >= 1f && !wasOpen) opened++;
            wasOpen = d.Openness >= 1f || (wasOpen && d.Openness > 0f);
            bool person = Spawned().TryGetValue("driver of Car", out var pe) && rig.World.IsAlive(pe);
            if (person)
            {
                var at = rig.World.Get<Transform>(pe).Position;
                DoorSystem.Doorway(rig.World, door, out var doorway, out var facing);
                // Crossing the doorway's plane: the door must be open for them.
                if (MathF.Abs(Vector3.Dot(at - doorway, Vector3.Transform(Vector3.UnitZ, facing))) < 0.1f)
                    openWhenThrough = MathF.Max(openWhenThrough, d.Openness);
                if (wentIn) cameOut = true;
            }
            else if (opened > 0 && !wentIn) wentIn = true;
            if (wentIn && !cameOut && d.Openness <= 0f) shutWhileIndoors = true;
        }
        string said = $"{prefab}: opened {opened} time(s), open {openWhenThrough:F2} as they went through";
        Assert.True(wentIn && cameOut, "the driver never went in and came back out; " + said);
        Assert.True(shutWhileIndoors, "it never shut behind them; " + said);
        Assert.True(opened >= 2, "it did not open for them on the way out; " + said);
        Assert.True(openWhenThrough >= 0.9f, "they walked through a door not open; " + said);
        Assert.Equal(0f, rig.World.Get<DoorComponent>(door).Openness);
        Assert.Equal(prefab == "auto_sliding_door", !DoorSystem.OpensByHand(rig.World.Get<DoorComponent>(door)));
    }

    /// <summary>A door is a place to park only on the kerb side, near enough, at street level, and
    /// with nothing solid between the kerb and it.</summary>
    [Fact]
    public void OnlyAReachableStreetDoorIsAPlaceToPark()
    {
        var wall = new EntityData { EntityId = 9500, PrefabId = "brick_wall", Position = new Vector3(64.5f, 1.5f, 340f),
                                    Scale = new Vector3(0.5f, 3f, 10f) };
        var rig = Build(Stadium(60f, 400f), Car(topKmh: 40f, corneringG: 1.0f), life: ParkNow, entities: new()
        {
            DoorAt(52f, 100f),            // the other side of the road
            DoorAt(80f, 180f),            // twenty metres off
            DoorAt(68f, 260f, y: 4f),     // upstairs
            DoorAt(68f, 340f),            // behind a wall
            wall,
        });
        rig.Tick(30 * 3);
        Assert.Equal(0, rig.State.Spots);

        var near = Build(Stadium(60f, 400f), Car(topKmh: 40f, corneringG: 1.0f), life: ParkNow,
                         entities: new() { DoorAt(64f, 100f), DoorAt(75f, 180f) });
        near.Tick(30 * 3);
        Assert.Equal(2, near.State.Spots);
    }

    // ── Street life ───────────────────────────────────────────────────────────────────────────

    private (Rig Rig, List<(int Id, string Label, TransientSound Sound, int Tick)> Heard) Street(StreetLifeData life, int cars = 3)
    {
        var more = new List<VehicleData>();
        for (int i = 1; i < cars; i++)
        {
            var c = Car(name: $"Car {i}", topKmh: 50f, corneringG: 1.0f, start: i * 90f);
            c.Track = "loop";
            more.Add(c);
        }
        var rig = Build(Circle(60f), Car(topKmh: 50f, corneringG: 1.0f), life: life, more: more);
        var heard = new List<(int, string, TransientSound, int)>();
        rig.Vehicles.Heard = (map, id, label, sounds) => { foreach (var x in sounds) heard.Add((id, label, x, _tick)); };
        return (rig, heard);
    }

    private int _tick;

    private void Run(Rig rig, int ticks)
    {
        for (int i = 0; i < ticks; i++) { _tick++; rig.Tick(); }
    }

    /// <summary>
    /// "Every now and then have an npc fire a couple round." A walker fires two or three rounds at about the
    /// declared rate, each the weapon's own synthesis at the cartridge's level; the traffic never fires.
    /// </summary>
    [Fact]
    public void SomebodyWalkingFiresAFewRoundsNowAndThen()
    {
        var walker = new VehicleData
        {
            Name = "Walker", Preset = "walker", RoadStart = new Vector3(20, 0.1f, 0), RoadEnd = new Vector3(20, 0.1f, 100),
            SpeedsKmh = new[] { 5f }, AccelerationMps2 = 1f, BrakingMps2 = 1f,
        };
        var rig = Build(Circle(60f), Car(topKmh: 50f, corneringG: 1.0f),
                        life: new StreetLifeData { GunfireEverySeconds = 10f }, more: new List<VehicleData> { walker });
        var heard = new List<(int Id, string Label, TransientSound Sound)>();
        rig.Vehicles.Heard = (map, id, label, sounds) => { foreach (var x in sounds) heard.Add((id, label, x)); };
        Run(rig, 30 * 300);
        var shots = heard.FindAll(h => h.Sound.SynthKey.StartsWith("weapon:"));
        // Thirty bursts expected in five minutes, two or three rounds each; random, so a band.
        Assert.InRange(shots.Count, 30, 160);
        Assert.Single(shots.Select(h => h.Id).Distinct());
        Assert.DoesNotContain(heard, h => h.Label == "horn");
        foreach (var s in shots)
        {
            var gun = OpenFPS.Sound.WeaponRegistry.All.First(w => "weapon:" + w.Id == s.Sound.SynthKey);
            Assert.Equal(OpenFPS.Sound.Loudness.MuzzleBlastDb(gun), s.Sound.LevelDb);
        }
    }

    /// <summary>Horns at about the declared mean interval, from more than one vehicle, each carrying its
    /// horn's own level, its pattern's length and a key the client can play, just above the car.</summary>
    [Fact]
    public void HornsComeAtTheDeclaredRateAndCarryTheirHorn()
    {
        var (rig, heard) = Street(new StreetLifeData { HornEverySeconds = 5f, HardBrakeEverySeconds = 0f, ParkEverySeconds = 0f });
        Run(rig, 30 * 300);
        var horns = heard.FindAll(h => h.Label == "horn");
        // 60 expected in five minutes; random, so a band.
        Assert.InRange(horns.Count, 35, 90);
        Assert.True(horns.Select(h => h.Id).Distinct().Count() >= 2, "one car does all the honking");
        string horn = OpenFPS.Sound.VehicleProfile.HornFor(OpenFPS.Models.MachineRegistry.VehicleFor("i4_economy"));
        foreach (var h in horns)
        {
            Assert.True(OpenFPS.Sound.Honk.TryParse(h.Sound.SynthKey, out var kind, out var pattern), h.Sound.SynthKey);
            Assert.Equal(horn, kind);
            Assert.Equal(OpenFPS.Sound.Honk.LevelDb(horn, ModelLibrary.Presets), h.Sound.LevelDb);
            Assert.InRange(h.Sound.DecaySeconds - OpenFPS.Sound.Honk.Duration(pattern), -0.01f, 0.01f);   // the key rounds the pattern
            Assert.Equal(SoundCharacter.Ring, h.Sound.Character);
            float r = MathF.Sqrt(h.Sound.Position.X * h.Sound.Position.X + h.Sound.Position.Z * h.Sound.Position.Z);
            Assert.InRange(r, 55f, 65f);                                    // at a car on the circle
            Assert.InRange(h.Sound.Position.Y, 0.65f, 0.75f);               // 0.6 m above its road
        }
    }

    [Fact]
    public void ARateOfZeroIsNever()
    {
        var (rig, heard) = Street(new StreetLifeData { HornEverySeconds = 0f, HardBrakeEverySeconds = 0f, ParkEverySeconds = 0f });
        Run(rig, 30 * 120);
        Assert.Empty(heard);
    }

    /// <summary>A hard stop is chosen from moving traffic, takes it to a fifth to two fifths of its speed
    /// (never under 1.5 m/s), and about half the time a startled honk answers it.</summary>
    [Fact]
    public void AHardStopTakesTrafficDownAndIsOftenAnsweredWithTheHorn()
    {
        var (rig, heard) = Street(new StreetLifeData { HornEverySeconds = 0f, HardBrakeEverySeconds = 4f, ParkEverySeconds = 0f }, cars: 1);
        int stops = 0; float before = rig.State.Speed; bool braking = false; float lowest = 99f; int began = 0;
        var gaps = new List<float>();
        for (int i = 0; i < 30 * 600; i++)
        {
            Run(rig, 1);
            var s = rig.State;
            bool now = s.Speed < before - 0.15f;             // shedding more than its service brake would in a tick
            if (now && !braking) { stops++; began = _tick; lowest = s.Speed; }
            if (braking) lowest = MathF.Min(lowest, s.Speed);
            braking = now || (braking && s.Speed < before);
            if (!braking && lowest < 99f)
            {
                Assert.InRange(lowest, 1.4f, 13.9f * 0.42f);
                lowest = 99f;
            }
            before = s.Speed;
        }
        var horns = heard.FindAll(h => h.Label == "horn");
        Assert.InRange(stops, 60, 240);
        Assert.InRange((float)horns.Count / stops, 0.3f, 0.8f);
        foreach (var h in horns)
            Assert.True(OpenFPS.Sound.Honk.TryParse(h.Sound.SynthKey, out _, out _));
    }
}
