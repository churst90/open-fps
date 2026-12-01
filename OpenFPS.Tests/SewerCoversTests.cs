using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Physics;
using OpenFPS.Models;
using OpenFPS.Server.Core;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Where the roads put their sewer covers (SewerCovers), and what a wheel makes of one (AudioWorld.RoadStrikes,
/// LabLevers.SewerCovers): a wheel through a sunk cover strikes once, one beside it or over a flush cover never.
/// </summary>
public class SewerCoversTests
{
    private readonly ITestOutputHelper _o;
    public SewerCoversTests(ITestOutputHelper o) => _o = o;

    private static RoadData Road(string id, Vector3 a, Vector3 b)
        => new() { Id = id, Name = id, Centreline = new() { a, b }, WidthMetres = 10f };

    [Fact]
    public void ALineHasACoverAtEachEndEveryJunctionAndNoMoreThan120MetresBetween()
    {
        // A 500 m street with a junction 130 m along, and a side street off it there.
        var main = Road("main", new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 500f));
        var side = Road("side", new Vector3(0f, 0f, 130f), new Vector3(90f, 0f, 130f));
        var junction = new JunctionData { Id = "j", Position = new Vector3(0f, 0f, 130f) };
        var covers = SewerCovers.Derive(new[] { main, side }, new[] { junction });
        foreach (var c in covers) _o.WriteLine($"{c.Position.X:F1}, {c.Position.Z:F1}: sunk {c.SunkMetres * 1000:F1} mm");

        var along = covers.Where(c => c.Position.X == 0f).Select(c => c.Position.Z).OrderBy(z => z).ToArray();
        Assert.Equal(0f, along[0], 3);
        Assert.Equal(500f, along[^1], 3);
        Assert.Contains(along, z => MathF.Abs(z - 130f) < 0.01f);
        for (int i = 1; i < along.Length; i++) Assert.InRange(along[i] - along[i - 1], 1f, SewerCovers.MaxSpacingMetres + 0.01f);
        // The junction's cover is shared: one there, not one per road.
        Assert.Single(covers, c => Vector3.Distance(c.Position, junction.Position) < 2f);
        // The side street: its far end, nothing between (90 m is under the spacing).
        Assert.Single(covers, c => c.Position.X > 1f);
        Assert.All(covers, c => Assert.InRange(c.SunkMetres, 0f, SewerCovers.MaxSunkMetres));
    }

    [Fact]
    public void TheSameRoadsGiveTheSameCoversAndTheyReachTheClient()
    {
        var roads = new[] { Road("main", Vector3.Zero, new Vector3(0f, 0f, 300f)) };
        var a = SewerCovers.Derive(roads, Array.Empty<JunctionData>());
        var b = SewerCovers.Derive(roads, Array.Empty<JunctionData>());
        Assert.Equal(a.Select(c => (c.Position, c.SunkMetres)), b.Select(c => (c.Position, c.SunkMetres)));
        Assert.True(a.Select(c => c.SunkMetres).Distinct().Count() > 1, "every cover sat at the same depth");

        var data = new RoadMapData();
        data.Roads.AddRange(roads);
        data.Covers.AddRange(a);
        var back = RoadMapData.FromJson(data.ToJson())!;
        Assert.Equal(a.Select(c => (c.Position, c.RadiusMetres, c.SunkMetres)), back.Covers.Select(c => (c.Position, c.RadiusMetres, c.SunkMetres)));
    }

    [Fact]
    public void TheCityHasCoversOnItsStreets()
    {
        string path = System.IO.Path.Combine(AppContext.BaseDirectory, "maps", "city.json");
        if (!System.IO.File.Exists(path)) return;
        var map = System.Text.Json.JsonSerializer.Deserialize<OpenFPS.Server.Repositories.MapData>(
            System.IO.File.ReadAllText(path), OpenFPS.Server.Repositories.MapRepository.JsonOptions);
        var data = MapRoadsBuilder.Build(map, Array.Empty<CrossingRails>());
        _o.WriteLine($"{data.Roads.Count} roads, {data.Junctions.Count} junctions: {data.Covers.Count} covers");
        Assert.True(data.Covers.Count >= data.Junctions.Count);
        // Every one on a road's centreline.
        Assert.All(data.Covers, c => Assert.Contains(data.Roads, r => r.Centreline.Count >= 2 && RoadNetwork.Project(r.Centreline, c.Position).Off < 0.01f));
    }

    /// <summary>Drives a car north at 10 m/s with its middle at <paramref name="x"/>, past a cover at the origin.</summary>
    private static List<OpenFPS.Sound.Core.WheelStrike> Drive(string preset, float x, float sunk, bool lever)
    {
        var h = new ClientAudioHarness();
        h.Facade.Lab.SewerCovers = lever;
        h.Audio.SetCovers(new[] { new RoadCover { Position = Vector3.Zero, SunkMetres = sunk } });
        var strikes = new List<OpenFPS.Sound.Core.WheelStrike>();
        float v = 10f;
        for (int f = 0; f <= 360; f++)
        {
            double now = 100.0 + f / 60.0;
            var car = new OpenFPS.Audio.Data.AudioSource(77);
            car.Set(default, new OpenFPS.Audio.Data.SourceState
            {
                Position = new Vector3(x, 0f, -36f + v * (float)(f / 60.0)), Rotation = Quaternion.Identity, Velocity = new Vector3(0f, 0f, v),
            });
            if (h.Audio.World.RoadStrikes(car, preset, now) is { } batch) strikes.AddRange(batch);
            // The climbs are made on the pool, asked for 3 s out; real frames give them the time.
            h.Audio.World.CoverClimbsMade().Wait();
        }
        Assert.Equal(0, h.Audio.World.CoverStrikesMissed);
        return strikes;
    }

    [Fact]
    public void AWheelThroughASunkCoverStrikesOnceAndTheOtherSideNever()
    {
        const string preset = "i4_economy";
        var body = new WheelDynamics(MachineRegistry.VehicleFor(preset).Mechanics);
        float kerbSide = body.Wheels.Max(w => w.Y);
        // The kerb-side wheels' line through the cover's middle.
        var strikes = Drive(preset, -kerbSide, 0.013f, lever: true);
        foreach (var s in strikes.OrderBy(s => s.At))
            _o.WriteLine($"wheel {s.Wheel} at {s.At - 100.0:F3} s, {20 * Math.Log10(s.Pascals / 20e-6):F1} dB peak, contact {s.ContactSeconds * 1000:F1} ms");
        Assert.Equal(2, strikes.Count);
        Assert.All(strikes, s => Assert.True(body.Wheels[s.Wheel].Y > 0f, "a wheel on the far side struck"));
        var two = strikes.OrderBy(s => s.At).ToArray();
        Assert.True(body.Wheels[two[0].Wheel].Front);
        Assert.Equal(body.Wheelbase / 10.0, two[1].At - two[0].At, 2);
    }

    [Fact]
    public void ACarStraddlingACoverOrOverAFlushOneOrWithTheLeverOffStrikesNothing()
    {
        Assert.Empty(Drive("i4_economy", 0f, 0.013f, lever: true));
        var body = new WheelDynamics(MachineRegistry.VehicleFor("i4_economy").Mechanics);
        float kerbSide = body.Wheels.Max(w => w.Y);
        Assert.Empty(Drive("i4_economy", -kerbSide, 0f, lever: true));
        Assert.Empty(Drive("i4_economy", -kerbSide, 0.013f, lever: false));
    }
}
