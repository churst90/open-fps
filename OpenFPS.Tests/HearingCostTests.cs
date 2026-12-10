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

    /// <summary>A door's swing starts a new hearing: the tick reads the map's entities and goes on, and the regions
    /// are made off it. Made on the tick, the city's held it 0.5 to 0.8 s at every swing (Cody, 2026-12-09: the
    /// server dropped ticks and his position snapped back).</summary>
    [Fact]
    public void A_new_hearing_does_not_hold_the_tick_for_the_regions()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        Assert.True(maps.TryGetMap("city", out var world, out _, out _, out _));
        Assert.True(maps.TryGetMapData("city", out var data));

        // Warm both paths once, so neither pays the first call's loading.
        var definitions = EntityDefinitionFactory.StaticDefinitions(world);
        OpenFPS.Common.EntityAcoustics.GenerateRegions(definitions, data.Size, data.MinBound, data.VoxelResolution,
                                                      data.OcclusionFloor, report: false, floods: maps.RoomsOf("city"));
        var clock = Stopwatch.StartNew();
        OpenFPS.Common.EntityAcoustics.GenerateRegions(EntityDefinitionFactory.StaticDefinitions(world), data.Size, data.MinBound,
                                                      data.VoxelResolution, data.OcclusionFloor, report: false, floods: maps.RoomsOf("city"));
        double regions = clock.Elapsed.TotalMilliseconds;

        var hearing = new ServerHearing(maps);
        clock.Restart();
        hearing.For("city");
        double tick = clock.Elapsed.TotalMilliseconds;
        Assert.True(SpinWait.SpinUntil(() => hearing.For("city") != null, TimeSpan.FromMinutes(2)), "the city's hearing was not made");

        _o.WriteLine($"city: a new hearing held the tick {tick:F1} ms; the regions alone take {regions:F1} ms");
        Assert.True(tick < regions / 4, $"the tick waited {tick:F1} ms of the regions' {regions:F1} ms");
    }
}
