using System.Numerics;
using OpenFPS.Audio.Data;
using OpenFPS.Common;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Where a concrete road's slab joints are and how far they have faulted (SlabJoints), and what a wheel makes of
/// one (AudioWorld.RoadStrikes, LabLevers.SlabJoints).
/// </summary>
public class SlabJointsTests
{
    private readonly ITestOutputHelper _o;
    public SlabJointsTests(ITestOutputHelper o) => _o = o;

    /// <summary>A two-lane street running north, concrete from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static RoadData Street(string id, float length, float from, float to) => new()
    {
        Id = id, Name = id, WidthMetres = 7f,
        Centreline = { Vector3.Zero, new Vector3(0f, 0f, length) },
        Lanes = { new LaneData { OffsetMetres = 1.75f, Direction = 1 }, new LaneData { OffsetMetres = -1.75f, Direction = -1 } },
        Surfaces = { new SurfaceData { FromMetres = from, ToMetres = to, Material = "Concrete" } },
    };

    [Fact]
    public void JointsAreEveryFourPointSixMetresOnTheConcreteAndNowhereElse()
    {
        var joints = SlabJoints.Derive(new[] { Street("a", 300f, 50f, 150f), new RoadData { Id = "b", Centreline = { Vector3.Zero, Vector3.UnitX * 100f }, WidthMetres = 7f } });
        var z = joints.Select(j => j.Position.Z).OrderBy(v => v).ToArray();
        _o.WriteLine($"{z.Length} joints, {z[0]:F1} to {z[^1]:F1}");
        Assert.All(joints, j => Assert.Equal(0f, j.Position.X, 3));
        Assert.InRange(z[0], 50f, 50f + SlabJoints.SpacingMetres + 0.01f);
        Assert.InRange(z[^1], 150f - SlabJoints.SpacingMetres, 150f);
        for (int i = 1; i < z.Length; i++) Assert.Equal(SlabJoints.SpacingMetres, z[i] - z[i - 1], 3);
        Assert.All(joints, j =>
        {
            Assert.Equal(Vector3.UnitZ, j.Ahead);
            Assert.Equal(3.5f, j.HalfWidthMetres);
            Assert.InRange(j.RecessMetres, SlabJoints.MinRecessMetres, SlabJoints.MaxRecessMetres);
            Assert.Equal((int)MathF.Ceiling(7f / SlabJoints.StripMetres), j.Rises.Count);
        });
    }

    /// <summary>Over many joints, each lane's faults in its own direction have the Rockdale survey's mean and spread,
    /// and a lane the other way meets them reversed.</summary>
    [Fact]
    public void TheFaultsHaveTheSurveysMeanAndSpreadInEachLanesOwnDirection()
    {
        var joints = SlabJoints.Derive(new[] { Street("long", 5000f, 0f, 5000f) });
        int n = joints[0].Rises.Count;
        // Strips wholly in one lane: right of the centreline northbound, left of it southbound.
        var north = joints.SelectMany(j => j.Rises.Skip(n / 2 + 1)).Select(r => -r).ToArray();
        var south = joints.SelectMany(j => j.Rises.Take(n / 2 - 1)).ToArray();
        foreach (var (name, f) in new[] { ("northbound", north), ("southbound", south) })
        {
            double mean = f.Average(), sd = Math.Sqrt(f.Select(x => (x - mean) * (x - mean)).Average());
            double up = f.Count(x => x < 0f) / (double)f.Length;
            _o.WriteLine($"{name}: {f.Length} readings, mean {mean * 1000:F2} mm, spread {sd * 1000:F2} mm, steps up {up:P0}");
            Assert.InRange(mean, 0.00026, 0.00036);
            double expected = Math.Sqrt(SlabJoints.JointSpreadMetres * SlabJoints.JointSpreadMetres + SlabJoints.AcrossSpreadMetres * SlabJoints.AcrossSpreadMetres);
            Assert.InRange(sd, 0.9 * expected, 1.1 * expected);
            Assert.InRange(up, 0.25, 0.45);
        }
    }

    [Fact]
    public void TheSameRoadsGiveTheSameJointsAndTheyReachTheClient()
    {
        var roads = new[] { Street("main", 200f, 0f, 200f) };
        var a = SlabJoints.Derive(roads);
        var b = SlabJoints.Derive(roads);
        Assert.Equal(a.SelectMany(j => j.Rises), b.SelectMany(j => j.Rises));
        var data = new RoadMapData();
        data.Roads.AddRange(roads);
        data.Joints.AddRange(a);
        var back = RoadMapData.FromJson(data.ToJson())!;
        Assert.Equal(a.Select(j => (j.Position, j.Ahead, j.HalfWidthMetres, j.SlotMetres, j.RecessMetres)),
                     back.Joints.Select(j => (j.Position, j.Ahead, j.HalfWidthMetres, j.SlotMetres, j.RecessMetres)));
        Assert.Equal(a.SelectMany(j => j.Rises), back.Joints.SelectMany(j => j.Rises));
    }

    /// <summary>The city's concrete streets have joints, and every joint is on one of them.</summary>
    [Fact]
    public void TheCitysConcreteStreetsHaveJoints()
    {
        // The server's options: default ones read every Vector3 as the origin (CrossingTests.CityMap).
        string path = System.IO.Path.Combine(AppContext.BaseDirectory, "maps", "city.json");
        var map = System.Text.Json.JsonSerializer.Deserialize<OpenFPS.Server.Repositories.MapData>(
            System.IO.File.ReadAllText(path), OpenFPS.Server.Repositories.MapRepository.JsonOptions);
        var data = MapRoadsBuilder.Build(map, Array.Empty<CrossingRails>());
        var concrete = data.Roads.Where(r => r.Surfaces.Any(s => s.Material == "Concrete")).ToList();
        foreach (var r in concrete)
            _o.WriteLine($"{r.Name}: {data.Joints.Count(j => RoadNetwork.Project(r.Centreline, j.Position).Off < 0.01f)} joints");
        Assert.Equal(4, concrete.Count);
        Assert.True(data.Joints.Count > 80, $"{data.Joints.Count} joints");
        Assert.All(data.Joints, j => Assert.Contains(concrete, r => RoadNetwork.Project(r.Centreline, j.Position).Off < 0.01f));
    }

    /// <summary>Drives a car at 10 m/s, north or south through the origin, over one joint there whose far slab, going
    /// north, is <paramref name="rise"/> higher across the whole road.</summary>
    private static List<OpenFPS.Sound.Core.WheelStrike> Drive(float rise, bool north, bool lever)
    {
        var h = new ClientAudioHarness();
        h.Facade.Lab.SlabJoints = lever;
        h.Audio.World.SetJoints(new[] { new RoadJointAt(Vector3.Zero, Vector3.UnitZ, 3.5f, SlabJoints.WidthMetres, 0.005f, Enumerable.Repeat(rise, 22).ToArray()) });
        var strikes = new List<OpenFPS.Sound.Core.WheelStrike>();
        float v = north ? 10f : -10f;
        var rot = north ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        for (int f = 0; f <= 360; f++)
        {
            double now = 100.0 + f / 60.0;
            var car = new AudioSource(77);
            car.Set(default, new SourceState { Position = new Vector3(0f, 0f, -36f * MathF.Sign(v) + v * (float)(f / 60.0)), Rotation = rot, Velocity = new Vector3(0f, 0f, v) });
            if (h.Audio.World.RoadStrikes(car, "i4_economy", now) is { } batch) strikes.AddRange(batch);
            h.Audio.World.JointClimbsMade().Wait();
        }
        Assert.Equal(0, h.Audio.World.JointStrikesMissed);
        return strikes;
    }

    [Fact]
    public void EveryWheelStrikesAJointOnceHarderStepPingUpThanDownAndNeverRings()
    {
        var body = new WheelDynamics(MachineRegistry.VehicleFor("i4_economy").Mechanics);
        var up = Drive(0.001f, north: true, lever: true);
        var down = Drive(0.001f, north: false, lever: true);
        foreach (var s in up.Concat(down))
            _o.WriteLine($"wheel {s.Wheel} at {s.At - 100.0:F3} s, {20 * Math.Log10(s.Pascals / 20e-6):F1} dB peak, contact {s.ContactSeconds * 1000:F1} ms");
        Assert.Equal(body.Wheels.Length, up.Count);
        Assert.Equal(body.Wheels.Length, up.Select(s => s.Wheel).Distinct().Count());
        Assert.All(up.Concat(down), s => Assert.Equal(0f, s.Ring));
        // Out of the slot onto a slab a millimetre higher is a bigger climb than onto one a millimetre lower.
        Assert.True(up.Max(s => s.Pascals) > down.DefaultIfEmpty().Max(s => s.Pascals));
    }

    /// <summary>A car along a street's whole run of slabs. The tyre sinks 0.17 mm into a 13 mm slot (TyreEnvelope),
    /// so it climbs out onto a far slab up to 0.8 mm lower and only the deepest steps down are silent: most
    /// crossings strike, never all. What it strikes is printed.</summary>
    [Fact]
    public async Task AlongAStreetMostWheelCrossingsStrikeButNotAll()
    {
        var h = new ClientAudioHarness();
        h.Facade.Lab.SlabJoints = true;
        var joints = SlabJoints.Derive(new[] { Street("run", 400f, 0f, 400f) });
        h.Audio.World.SetJoints(joints.Select(j => new RoadJointAt(j.Position, j.Ahead, j.HalfWidthMetres, j.SlotMetres, j.RecessMetres, j.Rises.ToArray())).ToArray());
        var strikes = new List<OpenFPS.Sound.Core.WheelStrike>();
        const float v = 50f / 3.6f;
        for (int f = 0; f * v / 60f < 430f; f++)
        {
            double now = 100.0 + f / 60.0;
            var car = new AudioSource(77);
            car.Set(default, new SourceState { Position = new Vector3(1.75f, 0f, -50f + v * (float)(f / 60.0)), Rotation = Quaternion.Identity, Velocity = new Vector3(0f, 0f, v) });
            if (h.Audio.World.RoadStrikes(car, "i4_economy", now) is { } batch) strikes.AddRange(batch);
            await h.Audio.World.JointClimbsMade();
        }
        Assert.Equal(0, h.Audio.World.JointStrikesMissed);
        int crossings = joints.Count(j => j.Position.Z < 378f) * 4;
        var db = strikes.Select(s => 20 * Math.Log10(s.Pascals / 20e-6)).OrderBy(x => x).ToArray();
        _o.WriteLine($"{strikes.Count} strikes of {crossings} wheel crossings; peak {db.FirstOrDefault():F1} to {db.LastOrDefault():F1} dB, median {(db.Length > 0 ? db[db.Length / 2] : 0):F1} dB");
        _o.WriteLine($"contact {strikes.Min(s => s.ContactSeconds) * 1000:F1} to {strikes.Max(s => s.ContactSeconds) * 1000:F1} ms");
        Assert.InRange(strikes.Count / (double)crossings, 0.6, 0.95);
    }

    [Fact]
    public void WithTheLeverOffAJointStrikesNothing()
        => Assert.Empty(Drive(0.001f, north: true, lever: false));
}
