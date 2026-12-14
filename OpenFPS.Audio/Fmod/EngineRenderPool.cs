using Serilog;
using OpenFPS.Audio.Core;
using OpenFPS.Native.Platform;

namespace OpenFPS.Audio.Fmod;

/// <summary>
/// Renders every live engine ahead of the mixer, across cores. One engine is a serial integration
/// and cannot be split, but thirty engines are thirty independent ones; each fills its own ring from
/// a worker and the mixer callback only copies out of it. Rendered inside the FMOD callback, all of
/// them ran on one core against the mixer's deadline. See docs/CLIENT_NOTES.md, "Engine render pool".
/// </summary>
/// <remarks>
/// With a started <see cref="WorkPool"/> a visit is one Mix job on the floor: one voice, one slice, queued by deadline
/// (when the mixer will have played what is in its ring), and the pool has no render threads of its own. Without one
/// (tests, labs that did not start it) it runs threads as it always did.
/// </remarks>
public sealed class EngineRenderPool : IDisposable
{
    private readonly Func<List<IRenderedVoice>> _snapshot;
    private readonly Thread[] _workers;
    private readonly Thread _coordinator;
    private readonly WorkPool? _shared;
    private readonly Thread? _ticker;
    private volatile bool _running = true;

    /// <summary>
    /// The voices to render, republished as a whole array, never mutated: workers read the reference
    /// without a lock. If it is swapped between two workers' reads, two may reach for one voice and the
    /// second finds its producer already claimed. Sorted loudest at the ear first, so when the machine cannot
    /// fill every ring in time the cars it fills are the ones you can hear.
    /// </summary>
    private volatile IRenderedVoice[] _voices = Array.Empty<IRenderedVoice>();

    public EngineRenderPool(Func<List<IRenderedVoice>> snapshot, WorkPool? shared = null)
    {
        _snapshot = snapshot;
        _shared = shared;
        if (shared != null)
        {
            _workers = Array.Empty<Thread>();
            _coordinator = new Thread(Refresh) { IsBackground = true, Priority = ThreadPriority.Normal, Name = "EngineRenderList" };
            _coordinator.Start(); Shutdown.Started(_coordinator);
            _ticker = new Thread(Tick) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "EngineRenderTick" };
            _ticker.Start(); Shutdown.Started(_ticker);
            Log.Information("Engine rendering moved off the mixer: Mix jobs on the shared work pool ({Floor} floor workers of {Cores}), {Lead:F0}-{Max:F0} ms ahead.",
                            shared.Floor, shared.Cores, EngineVoiceState.MinLeadSeconds * 1000f, EngineVoiceState.MaxLeadSeconds * 1000f);
            return;
        }

        // Dedicated threads, never the .NET thread pool: at a map load the pool is saturated by the
        // acoustic bake, the scene build and the sample decodes, and on Parallel.For the producers
        // starved exactly then (audio choppy for the first seconds in a map).
        // Half the machine, up to twelve: with forty engines on the city at 0.1-0.23 of a core each
        // (--tap-balance cost), six threads were short and the nearest cars starved. ProcessorCount is the
        // machine's unless DOTNET_PROCESSOR_COUNT says otherwise: the build and test scripts set it, the
        // client's start scripts do not (24 cores, 12 workers, on Cody's 2026-10-07 log).
        int count = Math.Clamp(System.Environment.ProcessorCount / 2, 2, 12);
        _workers = new Thread[count];
        for (int i = 0; i < count; i++)
        {
            int id = i;
            _workers[i] = new Thread(() => Work(id, count))
            {
                IsBackground = true,
                // Windows only. On Linux raising a priority needs CAP_SYS_NICE and CoreCLR ignores it
                // silently; what works there is lowering the loader's threads, done where they start.
                // Nothing about this pool's behaviour is explained by this line (docs/AUDIO_LOAD_DROPOUTS.md).
                Priority = ThreadPriority.Highest,
                Name = $"EngineRender{id}",
            };
            _workers[i].Start(); Shutdown.Started(_workers[i]);
        }

        _coordinator = new Thread(Refresh)
        {
            IsBackground = true,
            Priority = ThreadPriority.Normal,
            Name = "EngineRenderList",
        };
        _coordinator.Start(); Shutdown.Started(_coordinator);

        Log.Information("Engine rendering moved off the mixer: {Threads} dedicated thread(s) of {Cores} cores, {Lead:F0}-{Max:F0} ms ahead.",
                        count, System.Environment.ProcessorCount,
                        EngineVoiceState.MinLeadSeconds * 1000f, EngineVoiceState.MaxLeadSeconds * 1000f);
    }

    /// <summary>Republishes the voice list. Separate from the workers so taking the provider's lock
    /// can never stall one of them mid-render.</summary>
    private void Refresh()
    {
        while (_running)
        {
            try
            {
                var list = _snapshot();
                _voices = list.ToArray();
                if (_shared != null) PublishSlots(list);
            }
            catch (Exception ex) { Log.Error(ex, "EngineRenderPool: could not list the live engines."); }
            Thread.Sleep(20);
        }
    }

    // ---- On the shared pool ----

    /// <summary>One voice's place in the queue: its visit is a Mix job, never two at once.</summary>
    private sealed class Slot
    {
        public readonly IRenderedVoice Voice;
        public int Rank, Flight;
        public long NotBefore;
        public Action Visit = null!;
        public Slot(IRenderedVoice voice) { Voice = voice; }
    }

    private volatile Slot[] _slots = Array.Empty<Slot>();
    private readonly Dictionary<IRenderedVoice, Slot> _slotOf = new();      // the Refresh thread only
    private int _inFlight;

    /// <summary>
    /// Ticks between a visit's end and the voice's next (8 ms). The mixer takes a voice's ring a block (21 ms) at a time,
    /// so a visit sooner than that mostly finds nothing to render; at the threads' two milliseconds, with the pool's
    /// workers to spare, it was 8,000 queued jobs a second for 40 voices, and the lock and wake of each cost cores.
    /// </summary>
    private static readonly long Gap = System.Diagnostics.Stopwatch.Frequency / 125;

    /// <summary>
    /// Ticks of deadline each place down the list adds (10 ms). Without it, a pool too short of workers serves the
    /// voice that has run driest first, and every ring stays near empty: all voices starve at once (measured on the
    /// lab's five-worker pool). With it the loudest voices keep their rings full and the quietest are given up,
    /// as the sweep down the list did, and a quiet voice that is starved still comes before a loud one that is
    /// a lead of 0.4 s ahead.
    /// </summary>
    private static readonly long RankTicks = System.Diagnostics.Stopwatch.Frequency / 100;

    /// <summary>Refresh thread: the list as slots, each voice keeping its own across lists.</summary>
    private void PublishSlots(List<IRenderedVoice> list)
    {
        var slots = new Slot[list.Count];
        for (int i = 0; i < slots.Length; i++)
        {
            if (!_slotOf.TryGetValue(list[i], out var slot))
            {
                slot = new Slot(list[i]);
                var s = slot;
                slot.Visit = () => VisitOnPool(s);
                _slotOf[list[i]] = slot;
            }
            slot.Rank = i;
            slots[i] = slot;
        }
        if (_slotOf.Count > slots.Length + 8)
        {
            var keep = new HashSet<IRenderedVoice>(list);
            foreach (var v in _slotOf.Keys.Where(v => !keep.Contains(v)).ToList()) _slotOf.Remove(v);
        }
        _slots = slots;
    }

    /// <summary>
    /// Queues a visit for each voice that is due and has none queued or running. The deadline is when the mixer will
    /// have played what is in the ring, so the voice nearest running dry is served first and a Late count is a ring
    /// that emptied. A thread of its own because nothing on the pool can wait two milliseconds.
    /// </summary>
    private void Tick()
    {
        var pool = _shared!;
        while (_running)
        {
            long now = pool.Now;
            var slots = _slots;
            foreach (var slot in slots)
            {
                if (Volatile.Read(ref slot.Flight) != 0 || now < Volatile.Read(ref slot.NotBefore)) continue;
                slot.Flight = 1;
                Interlocked.Increment(ref _inFlight);
                long deadline = now + (long)(slot.Voice.AheadSeconds * System.Diagnostics.Stopwatch.Frequency) + slot.Rank * RankTicks;
                if (!pool.Submit(JobClass.Mix, slot.Visit, deadline, "engine"))
                {
                    Volatile.Write(ref slot.Flight, 0);
                    Interlocked.Decrement(ref _inFlight);
                }
            }
            Thread.Sleep(slots.Length > 0 ? 2 : 20);
        }
    }

    /// <summary>One visit on a floor worker: a slice of one voice, as the threads rendered it.</summary>
    private void VisitOnPool(Slot slot)
    {
        try
        {
            if (!_running) return;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            slot.Voice.Produce(SliceSeconds);
            long spent = System.Diagnostics.Stopwatch.GetTimestamp() - start;
            Interlocked.Add(ref _busyTicks, spent);
            LabCost?.Invoke(slot.Voice, spent);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "EngineRenderPool: error while rendering ahead.");
        }
        finally
        {
            Volatile.Write(ref slot.NotBefore, _shared!.Now + Gap);
            Volatile.Write(ref slot.Flight, 0);
            Interlocked.Decrement(ref _inFlight);
        }
    }

    /// <summary>
    /// The most lead one visit builds, seconds, beyond what the mixer played since the last. A new engine's first
    /// fill (warm-up and a quarter-second lead) took 80-290 ms in one go at a city login, 2026-12-10; with 37
    /// arriving at once every worker was inside one, and voices already playing went unvisited for up to 450 ms
    /// and starved. A slice is 4-40 ms of work, so the sweep comes back round well inside a lead.
    /// </summary>
    public const float SliceSeconds = 0.05f;

    /// <summary>The next voice of the current sweep a worker may take.</summary>
    private int _next;
    /// <summary>Stopwatch ticks the workers spent rendering, for <see cref="TakeBusy"/>.</summary>
    private long _busyTicks;
    private long _busySince = System.Diagnostics.Stopwatch.GetTimestamp();

    /// <summary>
    /// Every worker takes the next voice of one shared sweep down the list, loudest first, rather than a
    /// fixed share of it: with fixed shares, a worker held up by one slow voice starves every voice in its
    /// share while the others have time. When the pool cannot fill every ring in time, the voices at the
    /// end of the list, the quietest, are the ones that starve, and the budget gives those up.
    /// </summary>
    private void Work(int id, int stride)
    {
        // A voice ringing down to silence reaches subnormal numbers, a hundred times slower on an Intel
        // processor; flushed, it cannot starve the others (docs/AUDIO_QUALITY_2026-10-06.md, row 14).
        OpenFPS.Native.Platform.FlushToZero.ThisThread($"EngineRender{id}");
        while (_running)
        {
            var voices = _voices;
            try
            {
                for (int i = Interlocked.Increment(ref _next) - 1; i < voices.Length; i = Interlocked.Increment(ref _next) - 1)
                {
                    long start = System.Diagnostics.Stopwatch.GetTimestamp();
                    voices[i].Produce(SliceSeconds);
                    long spent = System.Diagnostics.Stopwatch.GetTimestamp() - start;
                    Interlocked.Add(ref _busyTicks, spent);
                    LabCost?.Invoke(voices[i], spent);
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "EngineRenderPool: error while rendering ahead.");
            }
            // The sweep is done: the next starts from the top. Two workers may both start it; a voice
            // already being rendered is passed over (Produce's own guard).
            if (Volatile.Read(ref _next) >= voices.Length) Interlocked.Exchange(ref _next, 0);
            // Short enough to stay well ahead of the lead, long enough not to spin a core. A worker beyond the list's
            // length has nothing to take and looks again when the next list is due, so twelve workers do not wake
            // 6,000 times a second with no engine in earshot.
            Thread.Sleep(id < voices.Length ? 2 : 20);
        }
    }

    /// <summary>Each visit's cost, stopwatch ticks, by voice: the lab's census of where the pool's time goes
    /// (--city-load engines=1). Null in the game.</summary>
    internal static Action<IRenderedVoice, long>? LabCost;

    /// <summary>The share of the workers' time spent rendering since the last call, 0 to 1, smoothed over
    /// a few calls: a long render is counted when it ends, all in one interval. For the log.</summary>
    public float TakeBusy()
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        long busy = Interlocked.Exchange(ref _busyTicks, 0);
        long span = now - Interlocked.Exchange(ref _busySince, now);
        float share = span > 0 ? (float)busy / (span * (float)Workers) : 0f;
        _busySmoothed += (share - _busySmoothed) * 0.3f;
        return _busySmoothed;
    }
    private float _busySmoothed;

    /// <summary>The cores <see cref="TakeBusy"/>'s share is of: the pool's, or the pool's own threads.</summary>
    public int Workers => _shared?.Cores ?? _workers.Length;

    public void Dispose()
    {
        _running = false;
        foreach (var t in _workers) Shutdown.Join(t, "EngineRenderPool worker", 500);
        Shutdown.Join(_coordinator, "EngineRenderPool coordinator", 500);
        if (_ticker != null) Shutdown.Join(_ticker, "EngineRenderPool ticker", 500);
        // A visit queued or running may still hold a voice: wait for the last (queued ones return at once).
        for (int i = 0; i < 500 && Volatile.Read(ref _inFlight) > 0; i++) Thread.Sleep(1);
    }
}
