using OpenFPS.Audio.Data;
using OpenFPS.Audio.Fmod;
using OpenFPS.Models;
using OpenFPS.Native.Platform;
using OpenFPS.Sound;

namespace OpenFPS.Tests;

/// <summary>
/// A voice waiting on its model is served before the map's loaders and tables. Its build was a Build job, queued
/// behind everything a load had queued, and served as a Trace only after 10 s: cars given 3 s after a load had no
/// voice for 7.9 to 8.7 s, from 373 m to 140 m (Resonance's traffic report 1.11, 42 jobs queued).
/// </summary>
[Collection(nameof(AsyncAcousticWorkerPoolTests))]
public class VoiceBuildQueueTests
{
    private const int Rate = 48000;

    /// <summary>
    /// One worker off the floor, held by a loader, five more loaders queued behind it, each of which would hold it as
    /// long again. A car then asks for its engine and a horn for its model: both are made as soon as the first
    /// loader lets go, with the five still waiting. A model made ahead of its signal still waits its turn.
    /// </summary>
    [Fact]
    public void A_voices_build_goes_ahead_of_the_loads_queue()
    {
        // Starting a pool replaces the process's own, so this runs alone (the collection) and puts the process back.
        var pool = WorkPool.Start(2, new WorkPoolOptions { Floor = 1, BuildAge = TimeSpan.Zero, TraceAge = TimeSpan.Zero });
        var first = new ManualResetEventSlim();
        var rest = new ManualResetEventSlim();
        try
        {
            var running = new ManualResetEventSlim();
            pool.Submit(JobClass.Build, () => { running.Set(); first.Wait(); }, name: "a loader");
            Assert.True(running.Wait(10_000), "the loader never started");
            int loadersDone = 0;
            for (int i = 0; i < 5; i++)
                pool.Submit(JobClass.Build, () => { rest.Wait(); Interlocked.Increment(ref loadersDone); }, name: "a loader");

            var builds = new VoiceBuilds(new StopwatchAudioClock());
            var car = new SpatialEmitter { EntityId = 4, IsSynth = true, EngineKey = "i4_economy", Seed = 14 };
            var horn = new SpatialEmitter { EntityId = 5, IsSynth = true, Seed = 15, EngineRunning = true,
                                            PhysicalKey = Honk.Key("air:bus_horn", new[] { 0.4f, 0.2f, 0.4f }) };
            Assert.Equal(VoiceBuilds.Taken.Making, builds.TakeEngine(car, Rate, out _, out _));
            Assert.Equal(VoiceBuilds.Taken.Making, builds.Take(horn, ModelSynth.Horn, Rate, out _, out _));
            builds.Prepare(ModelSynth.Bell, "bell:crossing_gong", 21, Rate);
            first.Set();

            var waited = System.Diagnostics.Stopwatch.StartNew();
            EngineVoiceState? engine = null;
            PhysicalVoiceState? model = null;
            while (waited.Elapsed < TimeSpan.FromSeconds(20) && (engine == null || model == null))
            {
                if (engine == null) builds.TakeEngine(car, Rate, out engine, out _);
                if (model == null) builds.Take(horn, ModelSynth.Horn, Rate, out model, out _);
                Thread.Sleep(5);
            }
            Assert.True(engine != null, "the car's engine waited behind the loaders");
            Assert.True(model != null, "the horn waited behind the loaders");
            Assert.Equal(0, Volatile.Read(ref loadersDone));
            Assert.Equal(VoiceBuilds.Taken.Making,
                         builds.Take(new SpatialEmitter { EntityId = 6, IsSynth = true, Seed = 21, PhysicalKey = "bell:crossing_gong" },
                                     ModelSynth.Bell, Rate, out _, out _));
        }
        finally
        {
            first.Set();
            rest.Set();
            WorkPool.ResetForTests();
        }
    }
}
