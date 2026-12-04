using System.Diagnostics;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The cost the design asks of the perception query (docs/SOUND_LIBRARY_BOUNDARY.md 23.4): a sudden sound
/// and 30 ears on the city, under a millisecond on the server's tick. Measured, not promised.
/// </summary>
public class HearingCostTests
{
    private readonly ITestOutputHelper _o;

    public HearingCostTests(ITestOutputHelper o) { _o = o; }

    [Fact]
    public void ASuddenSoundAndThirtyEarsOnTheCity()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        var hearing = new ServerHearing(maps);
        hearing.Prepare();
        Hearing? graph = null;
        Assert.True(SpinWait.SpinUntil(() => (graph = hearing.For("city")) != null, TimeSpan.FromMinutes(2)),
                    "the city's hearing was not made");
        Assert.NotNull(graph);

        var spawn = maps.GetSpawnPoint("city").Position + new Vector3(0f, 1.5f, 0f);
        var ears = new Vector3[30];
        var rng = new Random(7);
        for (int i = 0; i < ears.Length; i++)
        {
            float angle = (float)(rng.NextDouble() * Math.PI * 2), radius = 2f + (float)rng.NextDouble() * 60f;
            ears[i] = new Vector3(spawn.X + MathF.Cos(angle) * radius, spawn.Y + 1.1f,
                                  spawn.Z + MathF.Sin(angle) * radius);
        }
        var into = new Heard[ears.Length];
        var level = new SourceLevel(140f, 140f, 140f);

        // Warm the graph's own search scratch, then measure the many-ears call on the server's tick.
        graph!.At(9001, spawn, level, ears, into);
        const int runs = 10;
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < runs; i++) graph.At(9001, spawn, level, ears, into);
        clock.Stop();
        double after = clock.Elapsed.TotalMilliseconds / runs;
        clock.Restart();
        for (int i = 0; i < runs; i++) graph.At(9001, spawn, level, ears[0]);
        clock.Stop();
        double one = clock.Elapsed.TotalMilliseconds / runs;
        clock.Restart();
        for (int i = 0; i < runs * 10; i++) graph.At(9001, spawn, level, ears.AsSpan(0, 4), into.AsSpan(0, 4));
        clock.Stop();
        double four = clock.Elapsed.TotalMilliseconds / (runs * 10);

        // What the old reaction did for the same ears: a distance each, and the nearest three.
        var points = new (float Distance, int Id)[ears.Length];
        clock.Restart();
        for (int i = 0; i < runs * 100; i++)
        {
            for (int e = 0; e < ears.Length; e++) points[e] = (Vector3.Distance(ears[e], spawn), e);
            Array.Sort(points, static (a, b) => a.Distance.CompareTo(b.Distance));
        }
        clock.Stop();
        double before = clock.Elapsed.TotalMilliseconds / (runs * 100);

        _o.WriteLine($"city: 30 ears, one sound: before (distance and nearest) {before * 1000:F1} us, "
                   + $"after (Hearing, openings and walls) {after * 1000:F1} us; one ear {one * 1000:F1} us, "
                   + $"four (a tick's share when spread) {four * 1000:F1} us, "
                   + $"{graph.At(9001, spawn, level, ears[0]).Occlusion:F2} occlusion on the first");
    }
}
