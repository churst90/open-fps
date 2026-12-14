using System.Numerics;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Native.Platform;
using Box = OpenFPS.Acoustics.AcousticBox;

namespace OpenFPS.Tests;

/// <summary>
/// With the host's WorkPool started, the traced echoes are Trace jobs of the pool and own no thread (docs/BAKE_AND_SCHEDULE.md,
/// stage 1 step 9). Needs Steam Audio (SteamAudioEmbreeFact).
/// </summary>
[Collection(nameof(TracedEchoesPoolTests))]
public class TracedEchoesPoolTests
{
    private static SteamAudioScene Room(IntPtr ctx)
    {
        var q = Quaternion.Identity;
        var scene = new SteamAudioScene(ctx);
        scene.Build(new List<Box>
        {
            new(new Vector3(0, -0.1f, 0), new Vector3(6, 0.2f, 8), q, "Concrete"),
            new(new Vector3(0, 3.1f, 0), new Vector3(6, 0.2f, 8), q, "Plaster"),
            new(new Vector3(-3.1f, 1.5f, 0), new Vector3(0.2f, 3, 8), q, "Plaster"),
            new(new Vector3(3.1f, 1.5f, 0), new Vector3(0.2f, 3, 8), q, "Plaster"),
            new(new Vector3(0, 1.5f, -4.1f), new Vector3(6, 3, 0.2f), q, "Plaster"),
            new(new Vector3(0, 1.5f, 4.1f), new Vector3(6, 3, 0.2f), q, "Plaster"),
        });
        return scene;
    }

    [SteamAudioEmbreeFact]
    public void PooledEchoesAreTracedByTheWorkPoolAndStopWithTheirTracer()
    {
        // Starting a pool replaces the process's own, so this test runs alone and puts the process back after.
        var pool = WorkPool.Start(3);
        try
        {
            IntPtr ctx = SteamAudioForTests.EmbreeContext;
            using var scene = Room(ctx);
            long done0 = pool.Completed(JobClass.Trace);
            int runs;
            using (var echoes = new TracedEchoes(ctx, 48000, 1024, order: 1, refreshMs: 20))
            {
                echoes.SetScene(scene);
                int slot = echoes.Acquire(new Vector3(1.5f, 1.2f, -2f));
                Assert.True(slot >= 0);
                echoes.SetListener(new Vector3(0f, 1.6f, 0f));
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while ((Volatile.Read(ref echoes.BankGeneration[0]) < 2 || Volatile.Read(ref echoes.BankGeneration[1]) < 2) && sw.ElapsedMilliseconds < 30000)
                    Thread.Sleep(10);
                Assert.True(Volatile.Read(ref echoes.BankGeneration[0]) >= 2 && Volatile.Read(ref echoes.BankGeneration[1]) >= 2, "both banks should have been traced twice");
                Assert.True(pool.Completed(JobClass.Trace) > done0, "the traces should have been jobs of the pool");
                if (OperatingSystem.IsLinux())
                    foreach (var task in Directory.EnumerateDirectories("/proc/self/task"))
                        Assert.NotEqual("TracedEchoes", File.ReadAllText(Path.Combine(task, "comm")).Trim());
                Assert.True(echoes.TryGetParams(slot, echoes.NewestBank, out _));
            }
            // Disposed: the timer is gone and a job still queued does nothing, so the count of traces stops.
            Thread.Sleep(100);
            runs = (int)pool.Completed(JobClass.Trace);
            Thread.Sleep(200);
            Assert.Equal(runs, (int)pool.Completed(JobClass.Trace));
        }
        finally { WorkPool.ResetForTests(); }
    }
}

[CollectionDefinition(nameof(TracedEchoesPoolTests), DisableParallelization = true)]
public sealed class TracedEchoesPoolCollection { }
