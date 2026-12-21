using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Serilog;

namespace OpenFPS.Native.Platform;

/// <summary>
/// What a job is for, highest first. A worker takes from the highest class that has work it may serve: sound that
/// is already playing, then the pass that places sounds, then the answers that pass waits for, then the traces
/// that colour a place, then everything that can wait.
/// </summary>
public enum JobClass
{
    /// <summary>Work the mixer will read soon: an engine's next slice, a convolver block. Late is a gap.</summary>
    Mix,
    /// <summary>The helpers of the placement pass, which has a frame to meet.</summary>
    Placement,
    /// <summary>Acoustic queries: a source is answered a little later, carried meanwhile. And a voice's model that
    /// the voice waits on to sound (FlushToZero.Awaited).</summary>
    Query,
    /// <summary>Reverb, echo and late-field traces and the step tracer: each holds a core lease while it runs.</summary>
    Trace,
    /// <summary>Voice builds, loaders, tables, pictures' meshes: last of all.</summary>
    Build,
}

/// <summary>The settings a <see cref="WorkPool"/> is made with. Every default is Cody's (2026-12-13, decision 6).</summary>
public sealed class WorkPoolOptions
{
    /// <summary>Workers that serve only Mix and Placement, so a pile of traces can never starve the engines.
    /// Null: half the cores. Never above cores - 1: one worker always serves everything.</summary>
    public int? Floor { get; init; }

    /// <summary>How long a Trace job may wait before it is served as a Query job. Zero or less: never promoted.</summary>
    public TimeSpan TraceAge { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>How long a Build job may wait before it is served as a Trace job. Zero or less: never promoted.</summary>
    public TimeSpan BuildAge { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Trace jobs that may run at once. Null: the cores the floor leaves.</summary>
    public int? TraceLeases { get; init; }

    /// <summary>Nice value of the workers outside the floor on Linux; on Windows they run BelowNormal.</summary>
    public int NonFloorNice { get; init; } = 10;

    /// <summary>For replays and tests: no threads, Submit runs the job on the caller's thread, in submission order.</summary>
    public bool Manual { get; init; }

    /// <summary>The clock in <see cref="Stopwatch"/> ticks; a test moves it by hand to age a job.</summary>
    public Func<long>? Clock { get; init; }

    /// <summary>How long <see cref="WorkPool.Stop"/> waits for a running job before it gives up on the thread.</summary>
    public TimeSpan StopWait { get; init; } = TimeSpan.FromSeconds(5);
}

/// <summary>
/// One set of workers for everything the process builds, traces or renders ahead, sized to the cores left after
/// the threads that own a deadline (the mixer, the audio thread, the placement pass, the game loop, the render
/// thread, Filament's two). Later stages of docs/BAKE_AND_SCHEDULE.md move the separate pools onto it; this is the
/// pool alone.
/// </summary>
/// <remarks>
/// The pool cannot preempt: a worker runs a job to its end. Long work is therefore written as steps, each short,
/// that return true while there is more to do and are queued again at their class (<see cref="SubmitSteps"/>), so a
/// Mix job waits for a floor worker's current step and never for a whole trace. A job's output belongs to its unit
/// of work, never to the worker or to how many there are: the pool promises no order between jobs, so a job that
/// feeds a stored stream is submitted in units and read in unit order.
///
/// Workers set flush-to-zero once as they start. Off the floor they are niced (BelowNormal on Windows, where the
/// managed priority is real); the floor stays at normal.
///
/// A job may not throw past the pool: an exception is counted and logged and the worker goes on. A job must not
/// free what a mixer callback still reads (memory "mixer-callbacks-must-not-free"): stop the mixer, then the pool.
/// The queues sit under one lock held for a few instructions; a job costs the delegate and a struct in a heap.
/// </remarks>
public sealed class WorkPool
{
    private const int Classes = 5;

    private readonly struct Key : IComparable<Key>
    {
        private readonly long _deadline, _seq;
        public Key(long deadline, long seq) { _deadline = deadline == 0 ? long.MaxValue : deadline; _seq = seq; }
        public int CompareTo(Key o) => _deadline != o._deadline ? _deadline.CompareTo(o._deadline) : _seq.CompareTo(o._seq);
    }

    private struct Job
    {
        public Action? Once;
        public Func<bool>? Steps;
        public long Deadline, QueuedAt;
        public JobClass Class;
        public string? Name;
    }

    private sealed class Worker
    {
        public Thread Thread = null!;
        public readonly ManualResetEventSlim Wake = new(false);
        public bool Floor, Idle;
    }

    private readonly object _lock = new();
    private readonly PriorityQueue<Job, Key>[] _queues = new PriorityQueue<Job, Key>[Classes];
    private readonly Worker[] _workers;
    private readonly WorkPoolOptions _options;
    private readonly Func<long> _clock;
    private readonly long _traceAge, _buildAge;
    private readonly int _floor, _traceLeases;
    private long _seq;
    private int _leases, _deadlineQueued, _deadlineRunning;
    private bool _stopping, _dropAll;

    private readonly long[] _late = new long[Classes], _done = new long[Classes], _dropped = new long[Classes];
    private long _failed;
    private readonly List<Thread> _laneThreads = new();
    private volatile bool _lanesStop;

    /// <summary>The cores this pool was made for: its workers.</summary>
    public int Cores { get; }

    /// <summary>Workers that serve only Mix and Placement.</summary>
    public int Floor => _floor;

    /// <summary>Trace jobs that may run at once.</summary>
    public int TraceLeases => _traceLeases;

    /// <summary>Whether Submit runs jobs inline (replays and tests).</summary>
    public bool Manual => _options.Manual;

    /// <summary>Jobs that threw, ever. Each was logged (the first twenty, then one in a thousand).</summary>
    public long Failed => Interlocked.Read(ref _failed);

    /// <summary>Jobs of this class finished after their deadline, ever, as TailWorkers counts late blocks.</summary>
    public long Late(JobClass c) => Interlocked.Read(ref _late[(int)c]);

    /// <summary>Jobs of this class run to their end (a step that asks for more is not counted until its last).</summary>
    public long Completed(JobClass c) => Interlocked.Read(ref _done[(int)c]);

    /// <summary>Jobs of this class refused because the pool was stopping, or dropped from its queue by a stop.</summary>
    public long Dropped(JobClass c) { lock (_lock) return _dropped[(int)c]; }

    /// <summary>Jobs waiting in this class.</summary>
    public int Queued(JobClass c) { lock (_lock) return _queues[(int)c].Count; }

    /// <summary>
    /// 0 to 1: the jobs with a deadline, queued or running, against the workers there are to meet them. At 1 every
    /// worker has deadline work or more is waiting; later stages drop quality here, not frames.
    /// </summary>
    public double Pressure
    {
        get
        {
            int n = Volatile.Read(ref _deadlineQueued) + Volatile.Read(ref _deadlineRunning);
            return Math.Min(1.0, n / (double)Cores);
        }
    }

    /// <summary>Stopwatch ticks now, on the pool's clock: what a deadline is made from.</summary>
    public long Now => _clock();

    /// <summary>A deadline this long from now.</summary>
    public long After(TimeSpan span) => _clock() + (long)(span.TotalSeconds * Stopwatch.Frequency);

    public WorkPool(int cores, WorkPoolOptions? options = null)
    {
        _options = options ?? new WorkPoolOptions();
        Cores = Math.Max(1, cores);
        _floor = Math.Clamp(_options.Floor ?? Cores / 2, 0, Cores - 1);
        _traceLeases = Math.Max(1, _options.TraceLeases ?? (Cores - _floor));
        _clock = _options.Clock ?? Stopwatch.GetTimestamp;
        _traceAge = _options.TraceAge > TimeSpan.Zero ? (long)(_options.TraceAge.TotalSeconds * Stopwatch.Frequency) : 0;
        _buildAge = _options.BuildAge > TimeSpan.Zero ? (long)(_options.BuildAge.TotalSeconds * Stopwatch.Frequency) : 0;
        for (int i = 0; i < Classes; i++) _queues[i] = new PriorityQueue<Job, Key>();
        if (_options.Manual) { _workers = Array.Empty<Worker>(); return; }
        _workers = new Worker[Cores];
        for (int i = 0; i < Cores; i++)
        {
            var w = new Worker { Floor = i < _floor };
            int n = i;
            // Not Thread.Priority, a placebo on Unix: the niceness is set on the worker's own thread, in Loop.
            w.Thread = new Thread(() => Loop(w, n)) { IsBackground = true, Name = "WorkPool." + n };
            _workers[i] = w;
        }
        foreach (var w in _workers) w.Thread.Start();
    }

    /// <summary>Real-time lane threads running now (they are not part of <see cref="Cores"/>).</summary>
    public int Lanes { get { lock (_lock) return _lanesStop ? 0 : _laneThreads.Count; } }

    /// <summary>True once <see cref="Stop"/> has begun: nothing more will run here.</summary>
    public bool Stopping => Volatile.Read(ref _stopping);

    /// <summary>
    /// Starts <paramref name="count"/> real-time lane threads: the pool's place for work that feeds the mixer and
    /// cannot wait behind a queue, nor be niced like a worker (the reverb tails' convolutions). They are not workers
    /// and are not counted in <see cref="Cores"/>: they come out of the cores the host keeps for threads with
    /// their own deadlines. Each thread sets flush-to-zero, takes the mixer's own claim (one step under it, on any core)
    /// and calls <paramref name="poll"/> (its argument is the lane's number) over and over: true means it did some
    /// work and is called again at once, false that the lane sleeps a millisecond. A poll must not throw past itself
    /// (an exception is logged and the lane goes on). The lanes end with <see cref="Stop"/>. False, and no thread,
    /// when the pool is manual, stopping, or already has lanes.
    /// </summary>
    public bool StartLanes(string name, int count, Func<int, bool> poll)
    {
        if (_options.Manual || count < 1) return false;
        lock (_lock)
        {
            if (_stopping || _laneThreads.Count > 0) return false;
            for (int i = 0; i < count; i++)
            {
                int id = i; string who = name + id;
                var t = new Thread(() => RunLane(who, id, poll)) { IsBackground = true, Name = who, Priority = ThreadPriority.Highest };
                _laneThreads.Add(t);
            }
            foreach (var t in _laneThreads) t.Start();
        }
        return true;
    }

    private void RunLane(string who, int id, Func<int, bool> poll)
    {
        // A tail ringing down reaches subnormal numbers, a hundred times slower on an Intel processor.
        FlushToZero.ThisThread(who);
        // Under the mixer's own priority, so a busy machine cannot hold a block past the mixer's next call.
        MixerThread.ClaimWorker(who);
        while (!_lanesStop)
        {
            bool any = false;
            try { any = poll(id); }
            catch (Exception ex) { Log.Error(ex, "{Who}: a lane poll failed.", who); }
            // Short against the 160 ms a tail block is due after it is handed over.
            if (!any) Thread.Sleep(1);
        }
    }

    /// <summary>Queues a job. False if the pool is stopping (it is counted as dropped and not run).</summary>
    public bool Submit(JobClass cls, Action job, long deadline = 0, string? name = null)
        => Enqueue(new Job { Once = job, Class = cls, Deadline = deadline, Name = name });

    /// <summary>
    /// Queues a job cut into steps: it runs, and while it returns true it is queued again at the same class and
    /// deadline, behind what is waiting there. It counts as one job, late if its last step ends after the deadline.
    /// </summary>
    public bool SubmitSteps(JobClass cls, Func<bool> step, long deadline = 0, string? name = null)
        => Enqueue(new Job { Steps = step, Class = cls, Deadline = deadline, Name = name });

    /// <summary>
    /// A job with a result, for what now uses Task.Run. The task faults with the job's exception (the pool does not
    /// count that as a failed job: the caller has it) and is cancelled if the pool is stopping.
    /// </summary>
    public Task<T> Run<T>(JobClass cls, Func<T> job, long deadline = 0, string? name = null)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool queued = Submit(cls, () =>
        {
            try { tcs.SetResult(job()); }
            catch (Exception ex) { tcs.SetException(ex); }
        }, deadline, name);
        if (!queued) tcs.TrySetCanceled();
        return tcs.Task;
    }

    private bool Enqueue(Job job)
    {
        if (_options.Manual)
        {
            if (Volatile.Read(ref _stopping)) { Interlocked.Increment(ref _dropped[(int)job.Class]); return false; }
            Execute(job);
            return true;
        }
        lock (_lock)
        {
            if (_stopping) { _dropped[(int)job.Class]++; return false; }
            Push(job);
            WakeOne(job.Class);
        }
        return true;
    }

    private void Push(Job job)
    {
        job.QueuedAt = _clock();
        _queues[(int)job.Class].Enqueue(job, new Key(job.Deadline, ++_seq));
        if (job.Deadline != 0) _deadlineQueued++;
    }

    /// <summary>Caller holds the lock. Wakes an idle worker that may serve the class: a floor worker first for Mix and Placement.</summary>
    private void WakeOne(JobClass cls)
    {
        bool floorMay = cls <= JobClass.Placement;
        Worker? pick = null;
        foreach (var w in _workers)
        {
            if (!w.Idle || (w.Floor && !floorMay)) continue;
            pick = w;
            if (w.Floor == floorMay) break;
        }
        if (pick == null) return;
        pick.Idle = false;
        pick.Wake.Set();
    }

    private void Loop(Worker w, int n)
    {
        FlushToZero.ThisThread("WorkPool");
        if (!w.Floor) BackgroundPriority.LowerThisThread("WorkPool." + n, _options.NonFloorNice);
        while (true)
        {
            // Reset before looking: a wake is only sent to a worker that is Idle, and Idle is set under the lock
            // after a look that found nothing, so no wake can fall between the look and the wait.
            w.Wake.Reset();
            Job job;
            bool took;
            lock (_lock)
            {
                took = TryTake(w.Floor, out job);
                if (!took)
                {
                    if (_stopping) return;
                    w.Idle = true;
                }
            }
            if (!took) { w.Wake.Wait(); continue; }
            RunOne(job);
        }
    }

    /// <summary>
    /// Caller holds the lock. Where a waiting class stands: twice its number, so that a class which has waited past its
    /// age limit can stand between its own place and the one above (it is served as the class above, and wins a tie
    /// there, having waited longest). Lower is served first.
    /// </summary>
    private int Rank(int c, long now)
    {
        long age = c == (int)JobClass.Trace ? _traceAge : c == (int)JobClass.Build ? _buildAge : 0;
        if (age == 0) return 2 * c;
        // The oldest waiter, not the head: the head is chosen by deadline and may be new. The queues are short.
        long oldest = long.MaxValue;
        foreach (var (j, _) in _queues[c].UnorderedItems) if (j.QueuedAt < oldest) oldest = j.QueuedAt;
        return now - oldest > age ? 2 * c - 3 : 2 * c;
    }

    private bool TryTake(bool floor, out Job job)
    {
        long now = _clock();
        int best = -1, bestRank = int.MaxValue;
        int last = floor ? (int)JobClass.Placement : Classes - 1;
        for (int c = 0; c <= last; c++)
        {
            if (_queues[c].Count == 0) continue;
            if (c == (int)JobClass.Trace && _leases >= _traceLeases) continue;
            int rank = Rank(c, now);
            if (rank < bestRank) { best = c; bestRank = rank; }
        }
        if (best < 0) { job = default; return false; }
        job = _queues[best].Dequeue();
        if (job.Deadline != 0) { _deadlineQueued--; _deadlineRunning++; }
        if (best == (int)JobClass.Trace) _leases++;
        return true;
    }

    // Time on a worker per job name since the last Census: where the pool's cores go. Two interlocked adds a job.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, long[]> _spent = new();
    private long _censusAt = Stopwatch.GetTimestamp();
    // Census names for unnamed jobs, made once so timing a job allocates nothing.
    private static readonly string[] Unnamed = Enum.GetNames<JobClass>().Select(n => n + " (unnamed)").ToArray();

    /// <summary>
    /// Where the workers' time went since the last call, as "name 1.23 cores (456 runs)" for the busiest <paramref name="top"/>
    /// names, and the sum. A job's own wall time, so a job blocked on a lock counts too. Empty when nothing ran.
    /// </summary>
    public string Census(int top = 6)
    {
        long now = Stopwatch.GetTimestamp();
        double seconds = Math.Max(1e-3, (now - Interlocked.Exchange(ref _censusAt, now)) / (double)Stopwatch.Frequency);
        var rows = new List<(string Name, double Cores, long Runs)>();
        foreach (var (name, t) in _spent)
        {
            long ticks = Interlocked.Exchange(ref t[0], 0), runs = Interlocked.Exchange(ref t[1], 0);
            if (runs > 0) rows.Add((name, ticks / (double)Stopwatch.Frequency / seconds, runs));
        }
        if (rows.Count == 0) return "";
        rows.Sort((a, b) => b.Cores.CompareTo(a.Cores));
        return $"{rows.Sum(r => r.Cores):0.0} cores in jobs: " + string.Join(", ", rows.Take(top).Select(r => $"{r.Name} {r.Cores:0.00} ({r.Runs} runs)"));
    }

    private void RunOne(Job job)
    {
        bool more = false;
        long began = Stopwatch.GetTimestamp();
        try
        {
            if (job.Once != null) job.Once();
            else more = job.Steps!();
        }
        catch (Exception ex) { Failure(job, ex); }
        var spent = _spent.GetOrAdd(job.Name ?? Unnamed[(int)job.Class], _ => new long[2]);
        Interlocked.Add(ref spent[0], Stopwatch.GetTimestamp() - began);
        Interlocked.Increment(ref spent[1]);
        if (!more) Finished(job);
        lock (_lock)
        {
            if (job.Deadline != 0) _deadlineRunning--;
            if (job.Class == JobClass.Trace) _leases--;
            if (!more) return;
            if (_dropAll) { _dropped[(int)job.Class]++; return; }
            Push(job);
            WakeOne(job.Class);
        }
    }

    private void Finished(Job job)
    {
        Interlocked.Increment(ref _done[(int)job.Class]);
        if (job.Deadline != 0 && _clock() > job.Deadline) Interlocked.Increment(ref _late[(int)job.Class]);
    }

    /// <summary>Manual mode: the job and its steps run here, in order, to the end.</summary>
    private void Execute(Job job)
    {
        bool more;
        do
        {
            more = false;
            try
            {
                if (job.Once != null) job.Once();
                else more = job.Steps!();
            }
            catch (Exception ex) { Failure(job, ex); }
        } while (more);
        Finished(job);
    }

    private void Failure(Job job, Exception ex)
    {
        long n = Interlocked.Increment(ref _failed);
        if (n <= 20 || n % 1000 == 0)
            Log.Warning(ex, "A {Class} job {Name} threw in the work pool ({Count} so far); the worker goes on.", job.Class, job.Name ?? "(unnamed)", n);
    }

    /// <summary>
    /// Stops the pool and waits for its workers. With <paramref name="drain"/> the queued jobs (and the steps they ask
    /// for) run first; without, they are dropped and only the jobs running now finish. Submit after this is refused.
    /// False if a worker was still inside a job when the wait ended. Call it after the mixer has stopped.
    /// </summary>
    public bool Stop(bool drain = true)
    {
        lock (_lock)
        {
            if (_stopping) return true;
            _stopping = true;
            _lanesStop = true;
            _dropAll = !drain;
            if (!drain)
            {
                for (int c = 0; c < Classes; c++) { _dropped[c] += _queues[c].Count; _queues[c].Clear(); }
                _deadlineQueued = 0;
            }
            foreach (var w in _workers) { w.Idle = false; w.Wake.Set(); }
        }
        bool all = true;
        long end = Stopwatch.GetTimestamp() + (long)(_options.StopWait.TotalSeconds * Stopwatch.Frequency);
        foreach (var w in _workers)
        {
            int left = (int)Math.Max(1, (end - Stopwatch.GetTimestamp()) * 1000 / Stopwatch.Frequency);
            if (!w.Thread.Join(left)) all = false;
        }
        Thread[] lanes;
        lock (_lock) lanes = _laneThreads.ToArray();
        foreach (var t in lanes)
        {
            int left = (int)Math.Max(1, (end - Stopwatch.GetTimestamp()) * 1000 / Stopwatch.Frequency);
            if (!t.Join(left)) all = false;
        }
        return all;
    }

    // ---- The process's pool ----

    /// <summary>Cores the host keeps for itself on a large machine: the mixer, the audio thread, AudioUpdate, the game
    /// loop, the render thread and two for Filament (Cody, 2026-12-13). Cody's 2026-12-14 decision: a small machine
    /// keeps fewer, a third of its CPUs and at least 3 (<see cref="ReservedFor"/>), so a 12-thread CPU gets 8 workers.
    /// Change it here or by <see cref="DefaultCores"/>'s argument.</summary>
    public const int DefaultReserved = 7;

    /// <summary>Fewest workers a pool made by default has.</summary>
    public const int DefaultMinimum = 2;

    private static WorkPool? _current;
    private static readonly object CurrentLock = new();
    private static volatile bool _started;

    /// <summary>
    /// True once a host has called <see cref="Start"/>. <see cref="Current"/> makes a pool for whoever asks, so it cannot
    /// tell a host from a test: work that keeps a thread of its own where no host started the pool asks this.
    /// </summary>
    public static bool IsStarted => _started;

    /// <summary>
    /// The process's pool. Not started: made at the default size on first use, so a lab or a test that never heard of
    /// the host still has one; the host calls <see cref="Start"/> first.
    /// </summary>
    public static WorkPool Current
    {
        get
        {
            var p = Volatile.Read(ref _current);
            if (p != null) return p;
            lock (CurrentLock) return _current ??= new WorkPool(DefaultCores());
        }
    }

    /// <summary>The host, once, before the audio engine: makes the process's pool. A second call drains the first.</summary>
    public static WorkPool Start(int cores, WorkPoolOptions? options = null)
    {
        var made = new WorkPool(cores, options);
        WorkPool? old;
        lock (CurrentLock) { old = _current; _current = made; _started = true; }
        old?.Stop();
        Log.Information("Work pool: {Cores} workers, {Floor} on the floor for Mix and Placement, {Leases} trace leases{Manual}.",
                        made.Cores, made.Floor, made.TraceLeases, made.Manual ? ", manual" : "");
        return made;
    }

    /// <summary>A test that started a pool puts the process back as it was: the pool stopped, none current, none started.</summary>
    internal static void ResetForTests()
    {
        WorkPool? old;
        lock (CurrentLock) { old = _current; _current = null; _started = false; }
        old?.Stop();
    }

    /// <summary>
    /// Workers to make: the CPUs this process may run on (the affinity mask on Linux, so taskset is honest, and no
    /// more than .NET reports, which follows DOTNET_PROCESSOR_COUNT) less <paramref name="reserved"/> (by default <see cref="ReservedFor"/>), never fewer than
    /// <see cref="DefaultMinimum"/>. OPENFPS_POOL_CORES, a whole number, overrides it.
    /// </summary>
    public static int DefaultCores(int reserved = -1)
    {
        string? env = Environment.GetEnvironmentVariable("OPENFPS_POOL_CORES");
        if (int.TryParse(env, out int forced) && forced >= 1) return forced;
        int cpus = AvailableCpus();
        return CoresFor(cpus, reserved < 0 ? ReservedFor(cpus) : reserved);
    }

    /// <summary>CPUs kept back from the pool: a third of them, at least 3 and at most <see cref="DefaultReserved"/>.</summary>
    public static int ReservedFor(int cpus) => Math.Clamp(cpus / 3, 3, DefaultReserved);

    /// <summary>Workers for a machine of <paramref name="cpus"/> with <paramref name="reserved"/> kept back, never fewer than <see cref="DefaultMinimum"/>.</summary>
    public static int CoresFor(int cpus, int reserved) => Math.Max(DefaultMinimum, cpus - Math.Max(0, reserved));

    /// <summary>The CPUs this process may run on.</summary>
    public static int AvailableCpus()
    {
        int n = Environment.ProcessorCount;
        if (!OperatingSystem.IsLinux()) return n;
        try
        {
            unsafe
            {
                byte* mask = stackalloc byte[128];
                if (sched_getaffinity(0, 128, mask) != 0) return n;
                int bits = 0;
                for (int i = 0; i < 128; i++) bits += BitOperations.PopCount(mask[i]);
                return bits > 0 ? Math.Min(n, bits) : n;
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return n;
        }
    }

    [DllImport("libc", SetLastError = true)] private static extern unsafe int sched_getaffinity(int pid, nuint size, byte* mask);
}
