using System.Diagnostics;
using OpenFPS.Client.Core;
using OpenFPS.Environment;
using OpenFPS.Physics;
using OpenFPS.Server.Systems;

namespace OpenFPS.Tests;

/// <summary>
/// Leaf litter on a real place (docs/PHYSICS_BOUNDARY.md 18.20): its woods drop litter, the server and a client lay
/// the same layer from the same map, and the seed and the step are timed on a town's woods.
/// </summary>
public partial class RealPlaceMapTests
{
    [Theory]
    [InlineData("magnolia_tx")]
    public void APlacesWoodsDropTheSameLitterOnServerAndClient(string id)
    {
        var place = _maps.Get(id);
        var clock = Stopwatch.StartNew();
        var server = new LitterSystem().SeedNow(id, place.Ecs);
        double seedMs = clock.Elapsed.TotalMilliseconds;
        var client = ClientAudioSystem.SeedLitter(place.World);
        var wind = WindWeather.Steady(9f, 200f, 0.3f);
        server.Step(wind, null, 1000.0);
        clock.Restart();
        server.Step(wind, null, 1001.0);
        double stepMs = clock.Elapsed.TotalMilliseconds;
        _o.WriteLine($"{id}: {server.LitterCells} litter cells of {server.NX * server.NZ}, seeded in {seedMs:F0} ms, " +
                     $"a step {stepMs:F1} ms; the client laid {client.LitterCells}");
        Assert.True(server.LitterCells > 1000, "a town's woods should drop litter");
        Assert.Equal(server.LitterCells, client.LitterCells);
        Assert.Equal(server.NX, client.NX);
        Assert.Equal(server.NZ, client.NZ);
        var fresh = LitterField.Seed(LitterSystem.Patches(place.Ecs), LitterSystem.Sources(place.Ecs));
        for (int j = 0; j < client.NZ; j += 7)
            for (int i = 0; i < client.NX; i += 7)
            {
                float x = client.X0 + (i + 0.5f) * client.CellMetres, z = client.Z0 + (j + 0.5f) * client.CellMetres;
                Assert.Equal(fresh.CoverAt(x, z), client.CoverAt(x, z));
            }
    }
}
