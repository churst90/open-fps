using System.Numerics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Data;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Geometry;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Native.Platform;

namespace OpenFPS.Tests;

/// <summary>
/// With the host's WorkPool started, the acoustic worker owns no thread: its runs are Query jobs of the pool, cut into
/// steps, queued by a request that finds nothing running (docs/BAKE_AND_SCHEDULE.md, stage 1 step 8).
/// </summary>
[Collection(nameof(AsyncAcousticWorkerPoolTests))]
public class AsyncAcousticWorkerPoolTests
{
    private static readonly Vector3 Ear = new(0f, 1.6f, 0f);
    private static readonly Vector3 Behind = new(0f, 1f, -40f);

    private static WorldSnapshot Walled()
    {
        OpenFPS.Materials.AcousticRegistry.Initialize();
        var w = new ClientWorldState();
        w.Clear(new Vector3(400, 100, 400));
        w.RegisterDefinition(new EntityDefinition
        {
            EntityId = 9001,
            Type = EntityType.StaticObject,
            Transform = new Transform { Position = new Vector3(0f, 5f, -10f), Rotation = Quaternion.Identity, Scale = Vector3.One },
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(60f, 10f, 0.35f), IsSolid = true },
            Material = new MaterialComponent { Material = "Brick" },
        });
        return w.GetSnapshot();
    }

    private static AcousticRequest Ask(int id, Vector3 source) => new()
    {
        EntityId = id, ListenerPos = Ear, SourcePos = source, SourceRadius = AudioEmission.MinOcclusionRadius,
    };

    private static void Await(Func<bool> done, string what)
    {
        for (int i = 0; i < 6000; i++)
        {
            if (done()) return;
            Thread.Sleep(5);
        }
        Assert.Fail("the worker never " + what);
    }

    // The process's acoustic worker threads. An earlier test's worker may still be winding down, so a test compares
    // the count across its own worker's life instead of asking for none.
    private static int OwnThreads()
    {
        if (!OperatingSystem.IsLinux()) return 0;
        int n = 0;
        foreach (var task in Directory.EnumerateDirectories("/proc/self/task"))
        {
            try { if (File.ReadAllText(Path.Combine(task, "comm")).Trim() == "AcousticWorkerT") n++; }   // comm keeps 15 characters
            catch (IOException) { }   // the thread ended while it was read
        }
        return n;
    }

    private static void AssertNoOwnThread(int before)
        => Assert.True(OwnThreads() <= before, "the pooled worker started a thread of its own");

    /// <summary>The hand-rolled tracer's worker: answered by Query jobs, asked again after it went idle, and stopped by Dispose.</summary>
    [Fact]
    public void PooledWorkerAnswersAsQueryJobsAndQueuesItselfAgainAfterIdling()
    {
        // Starting a pool replaces the process's own, so this test runs alone and puts the process back after.
        var pool = WorkPool.Start(3);
        try
        {
            var world = Walled();
            int before = OwnThreads();
            using var worker = new AsyncAcousticWorker(new SpatialAcoustics()) { Lab = new LabLevers { WithoutSteamAudio = true } };
            worker.UpdateWorld(world);
            worker.Start();
            Assert.True(worker.Pooled);
            AssertNoOwnThread(before);
            long done0 = pool.Completed(JobClass.Query);
            worker.EnqueueRequest(Ask(1, Behind));
            Await(() => worker.TryGetResult(1, out _), "answered the first request");
            // Idle: the job ended, and a later request queues it afresh.
            Await(() => pool.Completed(JobClass.Query) > done0, "went idle");
            long done1 = pool.Completed(JobClass.Query);
            worker.EnqueueRequest(Ask(2, Behind + new Vector3(3f, 0f, 0f)));
            Await(() => worker.TryGetResult(2, out _), "answered a request after idling");
            Await(() => pool.Completed(JobClass.Query) > done1, "went idle again");
            AssertNoOwnThread(before);
        }
        finally { WorkPool.ResetForTests(); }
    }

    /// <summary>With Steam Audio: the five parts of a run (the simulator's trace, the barriers, the paths in chunks)
    /// give the answers the thread gave, through the wall.</summary>
    [SteamAudioEmbreeFact]
    public void PooledWorkerWithSteamAudioAnswersThroughTheWall()
    {
        var pool = WorkPool.Start(3);
        try
        {
            var world = Walled();
            int before = OwnThreads();
            using var worker = new AsyncAcousticWorker(new SpatialAcoustics());
            worker.UpdateWorld(world);
            worker.Start();
            Assert.True(worker.Pooled);
            for (int i = 0; i < 40; i++) worker.EnqueueRequest(Ask(100 + i, Behind + new Vector3(i, 0f, 0f)));
            Await(() => worker.TryGetResult(139, out var p) && p.Count > 0 && p[0].Provenance == PathProvenance.Simulated, "simulated the last source");
            Assert.True(worker.SteamAudioActive);
            Assert.True(worker.TryGetResult(100, out var paths));
            Assert.True(paths[0].Occlusion > 0.5f, "the brick wall should block the source behind it");
            AssertNoOwnThread(before);
        }
        finally { WorkPool.ResetForTests(); }
    }
}

[CollectionDefinition(nameof(AsyncAcousticWorkerPoolTests), DisableParallelization = true)]
public sealed class AsyncAcousticWorkerPoolCollection { }
