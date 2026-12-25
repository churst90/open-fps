using OpenFPS.Audio.Core;

namespace OpenFPS.Audio.SteamAudio;

/// <summary>Work a convolver hands to a worker thread, so the mixer's callback only copies a block in and
/// out (the way EngineRenderPool moved the engines).</summary>
internal interface ITailJob
{
    /// <summary>Does the next piece of queued work, if any. True when it did some. Any worker thread; never
    /// two at once on one job (TailWorkers claims it).</summary>
    bool TryRun();
}

/// <summary>
/// The threads the traced tails' convolutions run on, off FMOD's one mixer thread. Jobs register once
/// and are held weakly, so a stage that is dropped needs no unregistering. A worker polls: the mixer
/// never waits on a lock or a semaphore for it. A block a worker was too slow with is counted
/// (<see cref="Late"/>) and the mixer plays silence for the missing part, never a click.
/// </summary>
internal static class TailWorkers
{
    private sealed class Entry { public WeakReference<ITailJob> Job = null!; public int Busy; }

    private static Entry[] _entries = Array.Empty<Entry>();
    private static readonly object Gate = new();
    private static Thread[]? _threads;
    private static long _late;
    private static volatile bool _stop;

    /// <summary>Blocks (or parts of one) a worker had not finished when the mixer needed them, ever.</summary>
    public static long Late => Interlocked.Read(ref _late);

    /// <summary>
    /// Whether the other rooms' traced reverb stages and the traced echo rigs run on a worker, a block (21.3 ms)
    /// behind, instead of on the mixer thread in their own block. On unless OPENFPS_OFFMIX_REST=0, or the lab's
    /// lever (<see cref="OpenFPS.Sound.Core.LabLevers.OffMixRest"/>) says otherwise for its world.
    /// </summary>
    public static bool OffMixRest(OpenFPS.Sound.Core.LabLevers? lab = null)
        => lab?.OffMixRest ?? EnvOffMixRest;
    private static readonly bool EnvOffMixRest = System.Environment.GetEnvironmentVariable("OPENFPS_OFFMIX_REST") != "0";

    /// <summary>The mixer counts one.</summary>
    public static void CountLate() => Interlocked.Increment(ref _late);

    private static OpenFPS.Native.Platform.WorkPool? _lanePool;
    private static int _holders;

    /// <summary>A mixer that may register jobs is up. The threads stop when the last one calls <see cref="Release"/>.</summary>
    public static void Acquire() { lock (Gate) _holders++; }

    /// <summary>
    /// A mixer is down (its FMOD system is closed, so no callback hands a job work). The last one out stops the
    /// threads this class started and joins them, and forgets the jobs; a later <see cref="Register"/> starts them again.
    /// Lanes on a host's pool belong to the pool and end with it. Not from the mixer thread.
    /// </summary>
    public static void Release()
    {
        Thread[]? stopping;
        lock (Gate)
        {
            if (_holders > 0 && --_holders > 0) return;
            _stop = true;
            stopping = _threads; _threads = null;
            Volatile.Write(ref _entries, Array.Empty<Entry>());
        }
        if (stopping == null) return;
        foreach (var t in stopping) OpenFPS.Audio.Core.Shutdown.Join(t, t.Name ?? "TailWorker", 2000);
    }

    /// <summary>Starts watching a job. Not from the mixer thread.</summary>
    public static void Register(ITailJob job)
    {
        lock (Gate)
        {
            var live = new List<Entry>();
            foreach (var e in _entries) if (e.Job.TryGetTarget(out _)) live.Add(e);
            live.Add(new Entry { Job = new WeakReference<ITailJob>(job) });
            Volatile.Write(ref _entries, live.ToArray());
            if (_threads != null) return;
            // Two: the listener's room and the others' run side by side; more would only take the engines' cores.
            int count = Math.Clamp(System.Environment.ProcessorCount / 4, 1, 2);
            // With a host-started pool the pool owns the threads, as its real-time lane beside the mixer; a pool
            // that was stopped (a test's) or never started leaves the old threads, so nothing stored moves.
            if (OpenFPS.Native.Platform.WorkPool.IsStarted)
            {
                var pool = OpenFPS.Native.Platform.WorkPool.Current;
                if (_lanePool == pool && !pool.Stopping) return;
                if (pool.StartLanes("TailWorker", count, Pass)) { _lanePool = pool; return; }
            }
            _stop = false;
            _threads = new Thread[count];
            for (int i = 0; i < count; i++)
            {
                int id = i;
                _threads[i] = new Thread(() => Work(id)) { IsBackground = true, Name = $"TailWorker{id}", Priority = ThreadPriority.Highest };
                _threads[i].Start(); Shutdown.Started(_threads[i]);
            }
        }
    }

    private static void Work(int id)
    {
        // A tail ringing down reaches subnormal numbers, a hundred times slower on an Intel processor.
        OpenFPS.Native.Platform.FlushToZero.ThisThread($"TailWorker{id}");
        // Under the mixer's own priority, so a busy machine cannot hold a block past the mixer's next call.
        OpenFPS.Native.Platform.MixerThread.ClaimWorker($"TailWorker{id}");
        while (!_stop)
        {
            // Short against the 160 ms a tail block is due after it is handed over.
            if (!Pass(id)) Thread.Sleep(1);
        }
    }

    /// <summary>One look over every job: runs what each has queued. True when anything ran. Either lane, or a thread.</summary>
    private static bool Pass(int id)
    {
        bool any = false;
        var entries = Volatile.Read(ref _entries);
        foreach (var e in entries)
        {
            if (!e.Job.TryGetTarget(out var job)) continue;
            if (Interlocked.CompareExchange(ref e.Busy, 1, 0) != 0) continue;
            try { while (job.TryRun()) any = true; }
            catch (Exception ex) { Serilog.Log.Error(ex, "TailWorkers: a convolution failed."); }
            finally { Volatile.Write(ref e.Busy, 0); }
        }
        return any;
    }
}
