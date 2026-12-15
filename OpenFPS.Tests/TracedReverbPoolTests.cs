using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Fmod;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Native.Platform;
using Box = OpenFPS.Acoustics.AcousticBox;

namespace OpenFPS.Tests;

/// <summary>
/// With the host's WorkPool started, the traced reverb and the late field are Trace jobs of the pool and own no
/// thread (docs/BAKE_AND_SCHEDULE.md, stage 1's last pieces), and their read-back runs as a Trace step, never on a
/// floor worker or on a placement thread. Needs Steam Audio (SteamAudioEmbreeFact).
/// </summary>
[Collection(nameof(TracedReverbPoolTests))]
public class TracedReverbPoolTests
{
    private static readonly Quaternion Q = Quaternion.Identity;

    private static SteamAudioScene Room(IntPtr ctx)
    {
        var scene = new SteamAudioScene(ctx);
        scene.Build(new List<Box>
        {
            new(new Vector3(0, -0.1f, 0), new Vector3(6, 0.2f, 8), Q, "Concrete"),
            new(new Vector3(0, 3.1f, 0), new Vector3(6, 0.2f, 8), Q, "Plaster"),
            new(new Vector3(-3.1f, 1.5f, 0), new Vector3(0.2f, 3, 8), Q, "Plaster"),
            new(new Vector3(3.1f, 1.5f, 0), new Vector3(0.2f, 3, 8), Q, "Plaster"),
            new(new Vector3(0, 1.5f, -4.1f), new Vector3(6, 3, 0.2f), Q, "Plaster"),
            new(new Vector3(0, 1.5f, 4.1f), new Vector3(6, 3, 0.2f), Q, "Plaster"),
        });
        return scene;
    }

    private static void Await(Func<bool> done, string what)
    {
        for (int i = 0; i < 6000; i++)
        {
            if (done()) return;
            Thread.Sleep(5);
        }
        Assert.Fail("the tracer never " + what);
    }

    private static void AssertNoOwnThread(string name)
    {
        if (!OperatingSystem.IsLinux()) return;
        foreach (var task in Directory.EnumerateDirectories("/proc/self/task"))
            Assert.NotEqual(name, File.ReadAllText(Path.Combine(task, "comm")).Trim());
    }

    [SteamAudioEmbreeFact]
    public void PooledReverbTracesAndReadsBackAsTraceJobsOffTheFloor()
    {
        // Starting a pool replaces the process's own, so this test runs alone and puts the process back after.
        var pool = WorkPool.Start(3, new WorkPoolOptions { Floor = 1 });
        try
        {
            IntPtr ctx = SteamAudioForTests.EmbreeContext;
            using var scene = Room(ctx);
            long done0 = pool.Completed(JobClass.Trace);
            var readThread = "";
            var onPlacement = true;
            using (var tr = new TracedReverb(ctx, 48000, refreshMs: 30, rays: 512, numThreads: 1) { ExtractLate = true })
            {
                tr.ReadBackForTests = () => { readThread = Thread.CurrentThread.Name ?? ""; onPlacement = PlacementThread.IsCurrent; };
                tr.SetListener(new Vector3(0f, 1.6f, 0f), 0);
                tr.SetScene(scene);
                Await(() => tr.Runs >= 2 && tr.Late != null && tr.LastReadBack != null, "traced and published its tail");
                Assert.StartsWith("WorkPool.", readThread);
                Assert.NotEqual("WorkPool.0", readThread);
                Assert.False(onPlacement, "the read-back ran on a placement thread");
                Assert.True(pool.Completed(JobClass.Trace) > done0, "the traces should be jobs of the pool");
                AssertNoOwnThread("TracedReverb");
            }
            // Disposed: a queued step does nothing, so the count of traces stops.
            Thread.Sleep(100);
            long runs = pool.Completed(JobClass.Trace);
            Thread.Sleep(200);
            Assert.Equal(runs, pool.Completed(JobClass.Trace));
        }
        finally { WorkPool.ResetForTests(); }
    }

    [SteamAudioEmbreeFact]
    public void TheReverbStagesBuilderIsABuildJobOnThePool()
    {
        var pool = WorkPool.Start(3, new WorkPoolOptions { Floor = 1 });
        try
        {
            IntPtr ctx = SteamAudioForTests.EmbreeContext;
            var stages = new TracedStages(ctx, 1024);
            int rate = 48000, sub = TracedReverb.TracedFrame, irSize = (int)(TracedReverb.DurationSeconds * rate);
            var shape = new TracedStages.Shape(ctx, rate, irSize, irSize / sub + 1, sub);
            long done0 = pool.Completed(JobClass.Build);
            try
            {
                Assert.Null(stages.Take(shape));
                stages.WaitForMaking(30000);
                Assert.Equal(TracedStages.Spare, stages.Ready);
                Assert.True(pool.Completed(JobClass.Build) > done0, "the stage builder should be a Build job of the pool");
                AssertNoOwnThread("TracedStages");
            }
            finally { stages.Release(); }
        }
        finally { WorkPool.ResetForTests(); }
    }

    [SteamAudioEmbreeFact]
    public void PooledLateFieldTracesAndReadsBackAsTraceJobsOffTheFloor()
    {
        var pool = WorkPool.Start(3, new WorkPoolOptions { Floor = 1 });
        try
        {
            IntPtr ctx = SteamAudioForTests.EmbreeContext;
            using var scene = Room(ctx);
            long done0 = pool.Completed(JobClass.Trace);
            var readThread = "";
            var onPlacement = true;
            using (var lf = new LateField(ctx))
            {
                lf.ReadBackForTests = () => { readThread = Thread.CurrentThread.Name ?? ""; onPlacement = PlacementThread.IsCurrent; };
                lf.SetScene(scene);
                lf.Want(new Vector3(-2f, 1.5f, -1f), 0, new[] { 1, 2 }, new[] { new Vector3(3f, 1.2f, 2f), new Vector3(0f, 1.0f, 3f) });
                Await(() => lf.Runs >= 2 && lf.TryGet(1, out _) && lf.TryGet(2, out _), "traced and answered its sources");
                Assert.StartsWith("WorkPool.", readThread);
                Assert.NotEqual("WorkPool.0", readThread);
                Assert.False(onPlacement, "the read-back ran on a placement thread");
                Assert.True(pool.Completed(JobClass.Trace) > done0, "the traces should be jobs of the pool");
                AssertNoOwnThread("LateField");
            }
        }
        finally { WorkPool.ResetForTests(); }
    }
}

[CollectionDefinition(nameof(TracedReverbPoolTests), DisableParallelization = true)]
public sealed class TracedReverbPoolCollection { }
