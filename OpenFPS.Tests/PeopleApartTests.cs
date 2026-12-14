using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// People never stand in each other (docs/GRAPHICS.md, stage 7): over the city's walkers stepped by the real systems,
/// no two come nearer than their two radii on the ground, standing or walking, and the step aside is smooth.
/// </summary>
[Collection(PeopleReplayCollection.Name)]
public class PeopleApartTests
{
    private const float Dt = 1f / 30f;
    private const double Settle = 15.0;
    private const string Map = "city";
    private readonly ITestOutputHelper _o;

    public PeopleApartTests(ITestOutputHelper o) { _o = o; AcousticRegistry.Initialize(); }

    private static (MapManager Maps, World World) Load()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        Assert.True(maps.TryGetMapData(Map, out var data));
        data.StreetLife = new StreetLifeData { ParkEverySeconds = 20 };
        Assert.True(maps.TryGetMap(Map, out var world, out _, out _, out _));
        return (maps, world);
    }

    /// <summary>The nearest any two people came on the ground over <paramref name="seconds"/> of the city's day (and
    /// where), and the biggest step any one of them took in a tick.</summary>
    private (float Nearest, string Where, float Step, string StepWhere, int Pairs) Run(double seconds, float within)
    {
        var (maps, world) = Load();
        var vehicles = new VehicleSystem();
        vehicles.Spawn(maps);
        var people = new List<(string Name, Vector3 At)>();
        var last = new List<Vector3>();
        float nearest = float.MaxValue, step = 0f;
        string where = "", stepWhere = "";
        var pairs = new HashSet<(int, int)>();
        for (int tick = 0; tick < seconds / Dt; tick++)
        {
            double now = tick * Dt;
            vehicles.Update(Map, world, Dt);
            people.Clear();
            foreach (var w in vehicles.WalkersForTest(Map, world)) people.Add((w.Name, w.Position));
            // The first seconds are the crowd settling off its stacked starts, before anybody is in the world to see.
            if (now > Settle && last.Count == people.Count)
                for (int i = 0; i < people.Count; i++)
                {
                    float moved = Vector3.Distance(people[i].At, last[i]);
                    if (moved > step) { step = moved; stepWhere = $"{people[i].Name} at {now:F1} s near {people[i].At}"; }
                }
            var prior = new List<Vector3>(last);
            last.Clear();
            foreach (var p in people) last.Add(p.At);
            for (int i = 0; i < people.Count; i++)
                for (int j = i + 1; j < people.Count; j++)
                {
                    float d = MathF.Sqrt(MathF.Pow(people[i].At.X - people[j].At.X, 2) + MathF.Pow(people[i].At.Z - people[j].At.Z, 2));
                    if (d > within || now <= Settle) continue;
                    pairs.Add((i, j));
                    if (d < nearest) { nearest = d; where = $"{people[i].Name} and {people[j].Name} at {now:F1} s near {people[i].At} and {people[j].At}, before {(prior.Count > j ? prior[i] : default)} and {(prior.Count > j ? prior[j] : default)}"; }
                }
        }
        return (nearest, where, step, stepWhere, pairs.Count);
    }

    [Fact]
    public void No_two_people_come_nearer_than_their_two_radii()
    {
        float apart = 2f * VehicleSystem.PersonRadius;
        var (nearest, where, step, stepWhere, close) = Run(900, apart + 0.3f);
        _o.WriteLine($"{close} pairs came within {apart + 0.3f:F2} m; nearest {nearest:F3} m (two radii {apart:F2}): {where}");
        _o.WriteLine($"biggest step in a tick {step:F3} m: {stepWhere}");
        // A hair under: the sidestep is found in a few passes, not solved exactly.
        Assert.True(nearest >= apart - 0.05f, $"nearest {nearest:F3} m: {where}");
    }

    [Fact]
    public void Stepping_aside_is_smooth()
    {
        var (_, _, step, stepWhere, _) = Run(900, 1f);
        _o.WriteLine($"biggest step in a tick {step:F3} m: {stepWhere}");
        // A walker's own step is 1.5 m/s * 1/30 s = 0.05 m; the sidestep adds a little as two meet, never a jump.
        Assert.True(step < 0.2f, $"biggest step in a tick {step:F3} m: {stepWhere}");
    }
}
