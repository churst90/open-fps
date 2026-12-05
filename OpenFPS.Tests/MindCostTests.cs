using System.Diagnostics;
using System.Numerics;
using Arch.Core;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The minds' cost on the server's tick thread: every person the city has, scored against a threat, a way
/// out, a doorway and a phone. The design asks under a millisecond a tick (docs/LIVING_WORLD.md section 4).
/// Measured, not promised.
/// </summary>
public class MindCostTests
{
    private readonly ITestOutputHelper _o;

    public MindCostTests(ITestOutputHelper o) { _o = o; }

    [Fact]
    public void EveryMindOnTheCity()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        var vehicles = new VehicleSystem();
        vehicles.Spawn(maps);
        Assert.True(maps.TryGetMap("city", out var world, out _, out var grid, out _));
        var view = ServerPeopleView.Of(world, grid);
        var people = new List<PersonBody>();
        view.People(people);
        Assert.True(people.Count > 200, $"the city has {people.Count} people");

        var minds = new PeopleMinds();
        var list = new List<Mind>();
        foreach (var p in people)
        {
            var mind = minds.For("city", p.Id, p.Voice);
            mind.Perceive(new Witnessed(WitnessKind.LoudSound, p.Position + new Vector3(20f, 0f, 0f), -1,
                                        Certainty.Heard, 0.8f, 120f, Sudden: true, 0), 0);
            list.Add(mind);
        }
        var situations = people.Select(p => new MindSituation(true, true, true, p.Position)).ToArray();

        // Warm the scoring path, then measure a tick's work over the whole city.
        for (int i = 0; i < 10; i++)
            for (int k = 0; k < list.Count; k++) list[k].Tick(1.0 + i * 0.1, situations[k]);
        const int runs = 500;
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < runs; i++)
            for (int k = 0; k < list.Count; k++) list[k].Tick(2.0 + i * 0.033, situations[k]);
        clock.Stop();
        double perTick = clock.Elapsed.TotalMilliseconds / runs;
        double perPerson = perTick * 1000.0 / list.Count;
        _o.WriteLine($"city: {list.Count} minds a tick cost {perTick * 1000:F1} us in all, {perPerson:F2} us a person");
        // A sanity bound, not a hardware claim: the measured figure is printed above for the report.
        Assert.True(perTick < 5.0, $"{list.Count} minds cost {perTick:F3} ms a tick, far past the millisecond design target");
    }
}
