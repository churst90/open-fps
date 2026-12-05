using System.Numerics;
using OpenFPS.Environment;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>Alex has a mind too: a shot near him sends the homeless man running for somewhere else, and his
/// traits are the ones his own data gives him rather than a walker's draw.</summary>
public class AlexMindTests
{
    [Fact]
    public void AShotSendsAlexRunning()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        Assert.True(maps.TryGetMap("city", out var world, out _, out var grid, out _));
        var characters = new CharacterSystem(20261006);
        characters.Spawn(maps);
        var env = new OpenFPS.Common.Components.WorldEnvironmentComponent { GameTime = 12f, Temperature = 20f, DayOfYear = 40 };
        double now = 0;
        for (int tick = 0; tick < 240; tick++, now += 1f / 30f)
            characters.Update("city", world, grid, 1f / 30f, env, WeatherType.Clear, now);

        var him = characters.Find("Alex");
        Assert.NotNull(him);
        var mind = characters.Minds.For("city", him!.Value.Body.Id, "alex");
        Assert.InRange(mind.Traits.Courage, 0.15f, 0.85f);
        var before = world.Get<OpenFPS.Common.Components.Transform>(him.Value.Body).Position;
        mind.Perceive(new Witnessed(WitnessKind.LoudSound, before + new Vector3(10f, 0f, 0f), -1,
                                    Certainty.Heard, 0.8f, 125f, Sudden: true, now), now);
        for (int tick = 0; tick < 30; tick++, now += 1f / 30f)
            characters.Update("city", world, grid, 1f / 30f, env, WeatherType.Clear, now);

        Assert.Equal(Drive.Flee, mind.Drive);
        var after = world.Get<OpenFPS.Common.Components.Transform>(him.Value.Body).Position;
        Assert.True(Vector3.Distance(before, after) > 1.5f,
                    $"Alex moved {Vector3.Distance(before, after):F2} m in a second of fleeing");
    }
}
