using System.Numerics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// A walker's mind on the city: a shot the timid one hears sends it running along its own line, away from
/// where the sound came from, at a run rather than the day's walk. The day of every other walker is left
/// exactly as it was.
/// </summary>
public class WalkerMindTests
{
    [Fact]
    public void AShotSendsATimidWalkerRunningAway()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        var vehicles = new VehicleSystem();
        vehicles.Spawn(maps);
        Assert.True(maps.TryGetMap("city", out var world, out _, out var grid, out _));
        vehicles.Update("city", world, 0f, 0);

        var walkers = vehicles.WalkerMindsForTest("city", world).ToList();
        Assert.True(walkers.Count > 200);
        var timid = walkers.First(w => vehicles.Minds.For("city", w.Id, w.Voice).Traits.Courage < 0.35f);
        var start = timid.At;
        var shot = start + new Vector3(12f, 0f, 0f);
        vehicles.Minds.Witness("city", timid.Id, timid.Voice,
            new Witnessed(WitnessKind.LoudSound, shot, -1, Certainty.Heard, 0.8f, 125f, Sudden: true, 0), 0);

        for (int tick = 1; tick <= 30; tick++)
            vehicles.Update("city", world, 1f / 30f, tick / 30.0);

        var after = vehicles.WalkerMindsForTest("city", world).Single(w => w.Id == timid.Id);
        Assert.Equal(Drive.Flee, after.Drive);
        float moved = Vector3.Distance(new Vector3(start.X, 0f, start.Z), new Vector3(after.At.X, 0f, after.At.Z));
        Assert.True(moved > 2.0f, $"the walker moved {moved:F2} m in one second");
        Assert.True(Vector3.Distance(after.At, shot) > Vector3.Distance(start, shot),
                    "the walker did not run away from the sound");
    }
}
