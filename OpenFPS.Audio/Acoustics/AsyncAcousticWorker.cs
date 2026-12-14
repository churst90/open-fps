using System.Collections.Concurrent;
using System.Numerics;
using OpenFPS.Materials;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Geometry;
using OpenFPS.Acoustics;
using OpenFPS.Native.SteamAudio;

namespace OpenFPS.Audio.Acoustics;

public struct AcousticRequest
{
    public int EntityId;
    public Vector3 ListenerPos;
    /// <summary>Where the sound comes out (<see cref="AudioEmission.PointFor"/>), not the entity's origin.</summary>
    public Vector3 SourcePos;
    /// <summary>The sphere probed round it: per source, by the room the emitter has above what it rests on
    /// (<see cref="AudioEmission.OcclusionRadiusFor"/>).</summary>
    public float SourceRadius;
    /// <summary>The body whose sound it is, left out of the hand-rolled tracer's rays, when the question is
    /// asked under a probe id (a talker's mouth is inside the talker); null: <see cref="EntityId"/>.</summary>
    public int? LeaveOut;
    /// <summary>The vehicle whose own sound it is (its engine, its tyres), when its body is in the scene
    /// (<see cref="VehicleShells"/>); 0 for any other. The worker puts the source where <see cref="OwnerLocal"/> is
    /// on the body as the scene has it, so the point stays on the shell's outside whatever frame it was asked in.</summary>
    public int OwnerBody;
    /// <summary>The source's point in the owner's own frame.</summary>
    public Vector3 OwnerLocal;
}

/// <summary>
/// The acoustic paths of every voice, worked out off the game thread: Steam Audio's direct stage with the
/// barrier search, the routes through openings and image-source early reflections where the phonon library
/// is present, the hand-rolled tracer (SpatialAcoustics) where it is not or has no answer. Every Phonon
/// object lives on this worker's thread only, never on the mixer's.
/// </summary>
public class AsyncAcousticWorker : IDisposable
{
    private readonly SpatialAcoustics _acoustics;
    private readonly ConcurrentQueue<AcousticRequest> _requestQueue = new();
    private readonly ConcurrentDictionary<int, List<AcousticPathData>> _results = new();
    private readonly CancellationTokenSource _cts = new();
    private Thread? _workerThread;

    private IAcousticWorld? _latestWorld;
    private readonly object _worldLock = new();

    // ── Steam Audio ─────────────────────────────────────────────────────────────────────────────
    // Every Phonon object lives on this worker's thread only: made in WorkerLoop, freed in Dispose after
    // the thread joins, never touched from another thread or the mixer. OPENFPS_STEAMAUDIO_SIM=0 forces the
    // hand-rolled tracer.
    private static readonly bool _saDisabled = System.Environment.GetEnvironmentVariable("OPENFPS_STEAMAUDIO_SIM") == "0";
    private static readonly bool _saDebug = System.Environment.GetEnvironmentVariable("OPENFPS_AUDIO_DEBUG") == "1";
    private int _lastSceneBoxes;

    // OPENFPS_AUDIO_DEBUG=1: one line a second per source, and one summary. A line per source per tick
    // was over a thousand a second on the speedway, flooding the log and slowing the thread it measured.
    private const long SaDebugIntervalMs = 1000;
    private readonly Dictionary<int, long> _saDebugLastPrint = new();
    private long _saSummaryLastPrint;
    private const int SaMaxSources = 64;
    internal const long SaSourceTtlMs = 5000; // a source not asked about for 5 s is released

    private bool _saTried;
    private bool _saEnabled;
    private IntPtr _saContext;
    private SteamAudioScene? _saScene;
    /// <summary>The same scene without its open ground, for the trace from the listener's head.</summary>
    private SteamAudioScene? _saListenerScene;
    private SteamAudioSimulator? _saSim;
    private AcousticMap? _saSceneMap; // the map the current scene was built for

    private volatile float _listenerReverbMs;  // 0 = no simulated reverb available yet
    private volatile float _listenerEnclosure; // 0..1, how closed-in the listener is; see Enclosure
    private volatile float _listenerHfDecayRatio = 1f;  // RT60(high)/RT60(mid)
    private volatile float _listenerLfDecayRatio = 1f;  // RT60(low)/RT60(mid)
    private int _reverbTick;
    private const int ReverbEveryNTicks = 6;

    /// <summary>Steam Audio's simulation is running; the client then makes none of the hand-rolled
    /// reflection emitters.</summary>
    public bool SteamAudioActive => _saEnabled;

    /// <summary>The surveyed decay for the listener's room, ms, or false without one. Game thread.</summary>
    public bool TryGetListenerReverbDecayMs(out float ms)
    {
        ms = _listenerReverbMs;
        return _saEnabled && ms > 0f;
    }

    /// <summary>
    /// 0 (open field) to 1 (sealed box): the fraction of what leaves that comes back off geometry near
    /// enough to be a room. The decay says how long a tail lasts; this says whether there is one
    /// (<see cref="Enclosure"/>).
    /// </summary>
    public float ListenerEnclosure => _listenerEnclosure;

    /// <summary>The high band's decay over the middle's, and the low band's: how the listener's room colours
    /// its tail (1, even).</summary>
    public float ListenerHfDecayRatio => _listenerHfDecayRatio;
    public float ListenerLfDecayRatio => _listenerLfDecayRatio;
    private readonly Dictionary<int, IntPtr> _saSources = new();   // entity id -> IPLSource
    private readonly Dictionary<int, long> _saLastSeen = new();     // entity id -> when it last asked, ms on the world's clock
    private readonly Dictionary<int, AcousticRequest> _pending = new(); // the latest request per entity
    private List<int>? _evictScratch;

    public AsyncAcousticWorker(SpatialAcoustics acoustics) : this(acoustics, null) { }

    /// <summary>A worker whose places are traced into <paramref name="traced"/>: the provider's set, so its
    /// reverb buses play what this worker's context traces. Null: a set of the worker's own.</summary>
    /// <param name="clock">The clock of the world it answers about (AudioEngineFacade.Clock): how long an answer
    /// is held, how long a route is reused and how often the doors' scene is made again are told on it. None:
    /// one of its own.</param>
    internal AsyncAcousticWorker(SpatialAcoustics acoustics, TracedReverbSet? traced, OpenFPS.Sound.IAudioClock? clock = null)
    {
        _acoustics = acoustics;
        _clock = clock ?? new OpenFPS.Sound.StopwatchAudioClock();
        Traced = traced ?? new TracedReverbSet { Clock = _clock, Atmosphere = acoustics.Atmosphere };
    }

    /// <summary>The world's clock. What only waits on real work (a retired scene's five seconds, a build's
    /// duration) reads RealTime instead.</summary>
    private readonly OpenFPS.Sound.IAudioClock _clock;

    /// <summary>The traced places on this worker's Steam Audio context. Released with the worker.</summary>
    internal TracedReverbSet Traced { get; }

    /// <summary>
    /// For the emitter-stream replay (EmitterStreamReplayTests): no thread; requests are answered when the
    /// test calls <see cref="StepForTest"/>, so an answer lands on the same frame every run. Steam Audio is
    /// never started: the answers are the hand-rolled tracer's.
    /// </summary>
    internal bool Manual { get; init; }

    public void Start()
    {
        if (_workerThread != null || Manual || _poolStarted) return;
        // With a host-started pool the worker is a job of it, not a thread (see PoolStep). A manual pool runs a job on
        // the caller's thread, to its end, which a request must never do on the game thread: that one keeps the thread.
        if (OpenFPS.Native.Platform.WorkPool.IsStarted && !OpenFPS.Native.Platform.WorkPool.Current.Manual)
        {
            _poolStarted = _pooled = true;
            Kick();
            return;
        }
        _workerThread = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "AcousticWorkerThread",
            // Below the game and well below the engine producers and the mixer: this thread's answers may
            // arrive late, a mixer block may not. At AboveNormal it fought the audio for cores at a map
            // load, and the audio cut out.
            Priority = ThreadPriority.BelowNormal
        };
        _workerThread.Start(); OpenFPS.Audio.Core.Shutdown.Started(_workerThread);
    }

    public void UpdateWorld(IAcousticWorld world)
    {
        lock (_worldLock)
        {
            _latestWorld = world;
        }
    }

    public void EnqueueRequest(AcousticRequest req)
    {
        _requestQueue.Enqueue(req);
        // Counted after it is queued: a run that reads the count finds every request it counts.
        Interlocked.Increment(ref _asked);
        // The first request since the last run took them: how long it waited is the answer's age (Stats).
        if (Interlocked.Read(ref _firstAskedAt) == 0) Interlocked.CompareExchange(ref _firstAskedAt, System.Diagnostics.Stopwatch.GetTimestamp(), 0);
        if (_pooled) Kick();
        else if (!_requested.IsSet) _requested.Set();
    }

    // Lab instrument: runs of the worker, their thread time, and how old the oldest request of a run was when its
    // answers were stored (asked to answered, so any wait for a thread counts). Ticks of Stopwatch.
    private long _firstAskedAt;
    private static long _statRuns, _statBusyTicks, _statAgeTicks, _statAgeMaxTicks;

    /// <summary>Runs, their total thread time and their answers' age, since the process began (or <see cref="ResetStats"/>).</summary>
    public static (long Runs, double BusySeconds, double MeanAgeMs, double MaxAgeMs) Stats()
    {
        long n = Interlocked.Read(ref _statRuns);
        double f = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        return (n, Interlocked.Read(ref _statBusyTicks) / (double)System.Diagnostics.Stopwatch.Frequency,
                n == 0 ? 0 : Interlocked.Read(ref _statAgeTicks) * f / n, Interlocked.Read(ref _statAgeMaxTicks) * f);
    }

    /// <summary>Starts the tally again, at the end of a lab's warm-up.</summary>
    public static void ResetStats()
    {
        Interlocked.Exchange(ref _statRuns, 0); Interlocked.Exchange(ref _statBusyTicks, 0);
        Interlocked.Exchange(ref _statAgeTicks, 0); Interlocked.Exchange(ref _statAgeMaxTicks, 0);
    }

    private static void Tally(long busyTicks, long ageTicks)
    {
        Interlocked.Increment(ref _statRuns);
        Interlocked.Add(ref _statBusyTicks, busyTicks);
        Interlocked.Add(ref _statAgeTicks, ageTicks);
        long seen;
        while (ageTicks > (seen = Interlocked.Read(ref _statAgeMaxTicks)) && Interlocked.CompareExchange(ref _statAgeMaxTicks, ageTicks, seen) != seen) { }
    }

    /// <summary>Set when a request is queued; the idle worker waits on it rather than looking every millisecond.</summary>
    private readonly ManualResetEventSlim _requested = new(false);

    /// <summary>Requests queued, and of those the ones a finished run has taken: a test ticking without real
    /// time waits on them (<see cref="WaitForAnswers"/>).</summary>
    private long _asked, _answered;

    /// <summary>Waits until every request queued so far has been through a run, or the timeout; whether it
    /// was. For a test ticking without real time, where a frame on the clock would give the worker that
    /// moment.</summary>
    internal bool WaitForAnswers(int timeoutMs)
    {
        long asked = Interlocked.Read(ref _asked);
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (Interlocked.Read(ref _answered) < asked)
        {
            if (waited.ElapsedMilliseconds > timeoutMs) return false;
            Thread.Sleep(1);
        }
        return true;
    }

    /// <summary>Lab only (--pop-hunt): fills <see cref="Provenance"/>. Off in the game.</summary>
    public bool TraceProvenance => Lab.TraceProvenance;

    /// <summary>The lab's levers on this worker (where a path came from, the routes kept, the tile scenes held):
    /// its world's (AudioEngineFacade.Lab), or the game's.</summary>
    public OpenFPS.Sound.Core.LabLevers Lab
    {
        get => _lab;
        set { _lab = value; _routeCache.Retain = () => _lab.RetainSupersededRoutes; }
    }
    private OpenFPS.Sound.Core.LabLevers _lab = new();

    /// <summary>Whether vehicles are bodies in the scene (<see cref="VehicleShells"/>).</summary>
    public bool VehicleShellsOn => VehicleShells.Enabled(_lab);

    private volatile VehicleShells.Snapshot _vehicles = VehicleShells.Snapshot.Empty;

    /// <summary>The last time the vehicles' bodies took to move into the scene and commit, ms.</summary>
    public double SceneVehiclesMs { get; private set; }

    /// <summary>Where the vehicles are, as the game thread has them this frame; the worker moves their shells to
    /// it before its next run. Ignored with the lever off.</summary>
    public void SetVehicles(VehicleShells.Snapshot snapshot) => _vehicles = snapshot;

    /// <summary>The vehicles the worker last moved into the scene: what the game thread leaves out of the Maekawa
    /// barrier is what the scene holds.</summary>
    public VehicleShells.Snapshot VehiclesInScene => _vehiclesMoved;
    private volatile VehicleShells.Snapshot _vehiclesMoved = VehicleShells.Snapshot.Empty;

    /// <summary>Whether this worker answers from triangle worlds (the host's OPENFPS_TRIANGLES): off, every
    /// search is the box path as before geometry stage 1.</summary>
    public bool TrianglesOn { get; set; } = true;

    /// <summary>The lab's levers on this worker's acoustic searches: its world's (SpatialAcoustics.Levers),
    /// passed to every ray and route graph it makes. Nothing in the game sets one.</summary>
    public AcousticsLevers Levers
    {
        get => _acoustics.Levers;
        set => _acoustics.Levers = value;
    }

    /// <summary>What produced each source's last direct answer, when <see cref="TraceProvenance"/> is on.</summary>
    public readonly ConcurrentDictionary<int, string> Provenance = new();

    /// <summary>Each source's last Steam Audio answer and when, for a tick the pool had no room for it.</summary>
    private readonly Dictionary<int, (List<AcousticPathData> Paths, long At)> _lastSimPath = new();
    /// <summary>Well past a tick, well short of anything moving far.</summary>
    private const long HeldSimPathMs = 1000;
    /// <summary>Requests the pool had no room for this tick, asked first on the next.</summary>
    private readonly List<AcousticRequest> _carried = new();
    /// <summary>The sources given a place in the pool this tick: the first SaMaxSources in line.</summary>
    private readonly HashSet<int> _served = new();
    /// <summary>The sources whose inputs were staged this tick: the only ones whose results are this tick's.
    /// Every source in the pool is traced every run, staged or not, from the inputs it was last given.</summary>
    private readonly HashSet<int> _staged = new();
    private readonly List<int> _earScratch = new();
    /// <summary>The simulator's answers for one tick, kept: the worker's own thread, cleared each tick.</summary>
    private readonly Dictionary<int, SaResult> _simResults = new();
    /// <summary>Whose source each source was lent this tick, for the provenance trace.</summary>
    private readonly Dictionary<int, int> _lentFrom = new();
    /// <summary>Simulator ticks run (lab instrument).</summary>
    public long Ticks;

    /// <summary>
    /// Stamps a result with the request it answers (<see cref="AcousticPathData.SourcePosition"/>, so a
    /// pooled id's next occupant can tell it is not its own) and with what traced it from where: a held
    /// answer keeps the source and ear it was traced for, so an asker can refuse it
    /// (<see cref="AcousticPathData.Answers"/>).
    /// </summary>
    private void Store(AcousticRequest req, List<AcousticPathData> paths, PathProvenance made)
    {
        for (int i = 0; i < paths.Count; i++)
        {
            var p = paths[i];
            p.SourcePosition = req.SourcePos;
            if (made != PathProvenance.Held) { p.SimulatedFrom = req.SourcePos; p.ListenerPosition = req.ListenerPos; }
            p.Provenance = made;
            paths[i] = p;
        }
        _results[req.EntityId] = paths;
        // Only the simulator's own answer stands in for a source near it (TryGetNearby).
        if (made == PathProvenance.Simulated)
            foreach (var p in paths)
                if (!p.IsReflection) { Remember(req, p); break; }
    }

    // ── What was heard near here a moment ago ─────────────────────────────────────────────────
    //
    // A one-shot's voice id is new, so the simulator has never been asked about it when it starts. On the
    // hand-rolled tracer's guess, a walker outside a flat came through the brick wall at -4 dB where the
    // simulator said -24, for every step's attack ("I still hear people walking outside to my right"). The
    // previous step, 0.7 m back, has the real answer: an answer for a nearby point, whatever made it.
    private const int RecentCapacity = 256;
    private const long RecentMaxAgeMs = 1500;
    private readonly (Vector3 Listener, Vector3 Source, long At, AcousticPathData Path)[] _recent = new (Vector3, Vector3, long, AcousticPathData)[RecentCapacity];
    private int _recentNext;
    private readonly object _recentLock = new();

    private void Remember(AcousticRequest req, AcousticPathData path)
    {
        lock (_recentLock)
        {
            _recent[_recentNext] = (req.ListenerPos, req.SourcePos, OpenFPS.Sound.AudioClockStamps.StampMs(_clock), path);
            _recentNext = (_recentNext + 1) % RecentCapacity;
        }
    }

    /// <summary>
    /// The simulator's direct-path answer for the nearest source it was asked about recently, if one
    /// was near enough to stand for this one: the listener within half a metre of where they were, the
    /// source within a metre (or a tenth of its distance, far off). False when nothing qualifies.
    /// </summary>
    public bool TryGetNearby(Vector3 listener, Vector3 source, out AcousticPathData path)
    {
        path = default;
        if (!_saEnabled) return false;
        long now = OpenFPS.Sound.AudioClockStamps.StampMs(_clock);
        float tolerance = MathF.Max(1f, 0.1f * Vector3.Distance(listener, source));
        float best = float.MaxValue;
        bool found = false;
        lock (_recentLock)
        {
            foreach (var r in _recent)
            {
                if (r.At == 0 || now - r.At > RecentMaxAgeMs) continue;
                if (Vector3.DistanceSquared(r.Listener, listener) > 0.25f) continue;
                float d = Vector3.Distance(r.Source, source);
                if (d > tolerance || d >= best) continue;
                best = d; path = r.Path; found = true;
            }
        }
        return found;
    }

    public bool TryGetResult(int entityId, out List<AcousticPathData> paths)
    {
        return _results.TryGetValue(entityId, out paths!);
    }

    /// <summary>The result for this id only if it was traced for this source and this ear
    /// (<see cref="AcousticPathData.Answers"/>): the rule every asker uses.</summary>
    public bool TryGetResultFor(int entityId, Vector3 source, float sourceSpeed, Vector3 ear, float earSpeed,
                                out List<AcousticPathData> paths)
    {
        if (!_results.TryGetValue(entityId, out paths!)) return false;
        foreach (var p in paths)
            if (!p.IsReflection) return p.Answers(source, sourceSpeed, ear, earSpeed);
        return false;
    }

    /// <summary>The direct path of <see cref="TryGetResultFor"/>.</summary>
    public bool TryGetDirectFor(int entityId, Vector3 source, float sourceSpeed, Vector3 ear, float earSpeed,
                                out AcousticPathData direct)
    {
        direct = default;
        if (!TryGetResultFor(entityId, source, sourceSpeed, ear, earSpeed, out var paths)) return false;
        foreach (var p in paths)
            if (!p.IsReflection) { direct = p; return true; }
        return false;
    }

    /// <summary>Drops a removed entity's result; its Steam Audio source goes with the idle sweep.</summary>
    public void Forget(int entityId)
    {
        _results.TryRemove(entityId, out _);
    }

    public IAcousticWorld? GetLastWorld()
    {
        lock (_worldLock) { return _latestWorld; }
    }

    private void WorkerLoop()
    {
        EnsureSteamAudio();
        Run(once: false);
    }

    /// <summary>One pass of the worker, on the caller's thread: everything asked since the last. Only
    /// for a worker made <see cref="Manual"/>.</summary>
    internal void StepForTest()
    {
        if (!Manual) throw new InvalidOperationException("StepForTest drives a Manual worker only.");
        _saTried = true;
        Run(once: true);
    }

    /// <summary>
    /// The thread's loop, and the manual worker's one pass: the parts of a run in order, one after the other. A pool
    /// job (<see cref="PoolStep"/>) runs the same parts, one to a step.
    /// </summary>
    private void Run(bool once)
    {
        while (!_cts.Token.IsCancellationRequested)
        {
            switch (BeginRun())
            {
                case RunBegin.Idle:
                    if (once) return;
                    _requested.Wait(50);
                    continue;
                case RunBegin.NoWorld:
                    if (once) return;
                    continue;
            }
            WholeRun();
            if (once) return;
        }
    }

    // ── A run as parts ────────────────────────────────────────────────────────────────────────────
    //
    // Begin (what was asked, one ear), Solve (the scene and the simulator's trace), Read (the barriers and routes of
    // each source), Answer (each source's paths, the early reflections the dear part) and Finish, one after the other.
    // A pool job does not end between them: steps requeued alone waited behind aged Trace and Build jobs and left
    // answers seven times older on the busy street, and a Query job never holds a floor worker a Mix job needs.

    /// <summary>One run after <see cref="BeginRun"/> found work: the thread's and the pool job's alike.</summary>
    private void WholeRun()
    {
        if (_saEnabled && _saSim != null)
        {
            SolveRun();
            ReadRun();
            while (!AnswerRun(long.MaxValue)) { }
            FinishRun();
        }
        else HandRolledRun();
    }

    private enum RunBegin { Work, Idle, NoWorld }

    private IAcousticWorld? _runWorld;
    private long _runAsked, _runFirstAsked, _runBegan;
    private bool _runAny;
    private Dictionary<int, SaResult>? _runSim;
    private readonly List<AcousticRequest> _runRequests = new();
    private int _runNext, _runDegraded;

    /// <summary>Takes every queued request, the latest per entity, so the direct stage runs once a tick for all of
    /// them. What the pool had no room for last tick is still first in _pending.</summary>
    private RunBegin BeginRun()
    {
        bool any = false;
        AcousticRequest newest = default;
        long asked = Interlocked.Read(ref _asked);
        // Cleared before the queue is read: a request queued after this sets it again.
        _requested.Reset();
        _runFirstAsked = Interlocked.Exchange(ref _firstAskedAt, 0);
        _runBegan = System.Diagnostics.Stopwatch.GetTimestamp();
        while (_requestQueue.TryDequeue(out var req)) { _pending[req.EntityId] = req; newest = req; any = true; }
        // Nothing waiting: whatever was counted was taken by an earlier run, even one counted after it was taken.
        if (!any && _pending.Count == 0) { Interlocked.Exchange(ref _answered, asked); return RunBegin.Idle; }
        // One ear a tick, the newest: the simulator runs against one listener, and an answer is stamped
        // with the ear it was traced for. Taken from whichever request came first, a tick that drained
        // requests from both sides of a teleport traced them all from the old place. A carried request
        // is answered for where the listener is now.
        if (any)
        {
            _earScratch.Clear();
            foreach (var kv in _pending)
                if (kv.Value.ListenerPos != newest.ListenerPos) _earScratch.Add(kv.Key);
            foreach (int id in _earScratch)
                _pending[id] = _pending[id] with { ListenerPos = newest.ListenerPos };
        }

        IAcousticWorld? world;
        lock (_worldLock) { world = _latestWorld; }
        if (world == null) { _pending.Clear(); Interlocked.Exchange(ref _answered, asked); return RunBegin.NoWorld; }
        _runWorld = world; _runAsked = asked; _runAny = any;
        return RunBegin.Work;
    }

    /// <summary>The simulator's trace for every pending source. A source it gave no answer (a failed tick, no scene yet,
    /// a full pool) falls back to the hand-rolled tracer, never to DirectResult.Clear: "no result" heard as "nothing in
    /// the way" makes every wall disappear, the worst answer in a game played by ear.</summary>
    private void SolveRun()
    {
        _runSolved = SolveDirect(_runWorld!);
    }
    private bool _runSolved;

    /// <summary>What the trace found for each source, and the sources' list for <see cref="AnswerRun"/>.</summary>
    private void ReadRun()
    {
        _runSim = _runSolved ? ReadResults(_runWorld!) : null;
        _runRequests.Clear();
        foreach (var kv in _pending) _runRequests.Add(kv.Value);
        _runNext = 0; _runDegraded = 0;
        _carried.Clear();
    }

    /// <summary>Builds and stores the paths of the sources not yet answered, until <paramref name="budgetTicks"/>
    /// (Stopwatch ticks) are spent. True when every source has been.</summary>
    private bool AnswerRun(long budgetTicks)
    {
        var world = _runWorld!;
        var sim = _runSim;
        long until = budgetTicks == long.MaxValue ? long.MaxValue : System.Diagnostics.Stopwatch.GetTimestamp() + budgetTicks;
        while (_runNext < _runRequests.Count)
        {
            var req = _runRequests[_runNext++];
            if (sim != null && sim.TryGetValue(req.EntityId, out var r))
            {
                var built = BuildSimPath(world, req, r);
                Store(req, built, PathProvenance.Simulated);
                _lastSimPath[req.EntityId] = (built, OpenFPS.Sound.AudioClockStamps.StampMs(_clock));
            }
            else if (sim != null && _lastSimPath.ContainsKey(req.EntityId))
            {
                // No room in the pool this tick: it keeps its last answer and is asked first next
                // tick. Not the hand-rolled tracer, a different model: it put a car behind a
                // building at -15 dB where the simulator said -63, a pop every time the pool ran
                // over (2026-10-03, --pop-hunt extra=40).
                _carried.Add(req);
                if (_lastSimPath.TryGetValue(req.EntityId, out var held)
                    && OpenFPS.Sound.AudioClockStamps.StampMs(_clock) - held.At < HeldSimPathMs)
                {
                    // Moved with the source: a bus at 15 m/s held for a second would be heard 15 m
                    // behind itself.
                    var moved = new List<AcousticPathData>(held.Paths.Count);
                    foreach (var hp in held.Paths)
                    {
                        var m = hp;
                        m.ApparentPosition += req.SourcePos - hp.SourcePosition;
                        moved.Add(m);
                    }
                    Store(req, moved, PathProvenance.Held);
                    if (TraceProvenance) Provenance[req.EntityId] = "held";
                }
            }
            else
            {
                // Never answered by the simulator: the tracer stands in, and a source the pool
                // refused is asked first next tick.
                if (HandRolledPath(world, req) is { } traced) Store(req, traced, PathProvenance.HandRolled);
                if (TraceProvenance) Provenance[req.EntityId] = "hand-rolled";
                if (sim != null) _carried.Add(req);
                _runDegraded++;
            }
            if (until != long.MaxValue && System.Diagnostics.Stopwatch.GetTimestamp() >= until) break;
        }
        return _runNext >= _runRequests.Count;
    }

    /// <summary>The run's bookkeeping, once every source is answered.</summary>
    private void FinishRun()
    {
        ReportSimCoverage(_runDegraded, _pending.Count, _runSim == null);
        Ticks++;
        // Transient sounds get a new id each time: drop the held answers nobody can use.
        if (_lastSimPath.Count > 512)
        {
            long stale = OpenFPS.Sound.AudioClockStamps.StampMs(_clock) - HeldSimPathMs;
            foreach (var id in _lastSimPath.Where(e => e.Value.At < stale).Select(e => e.Key).ToList())
                _lastSimPath.Remove(id);
        }
        ReportRayBudget(_pending.Count);
        _pending.Clear();
        foreach (var c in _carried) _pending[c.EntityId] = c;
        Interlocked.Exchange(ref _answered, _runAsked);
        if (_runAny) { long ended = System.Diagnostics.Stopwatch.GetTimestamp(); Tally(ended - _runBegan, ended - (_runFirstAsked != 0 ? _runFirstAsked : _runBegan)); }
        _runSim = null; _runWorld = null;
    }

    /// <summary>No simulator (no phonon library, or OPENFPS_STEAMAUDIO_SIM=0): the hand-rolled tracer.</summary>
    private void HandRolledRun()
    {
        var world = _runWorld!;
        foreach (var kv in _pending)
            if (HandRolledPath(world, kv.Value) is { } traced) Store(kv.Value, traced, PathProvenance.HandRolled);
        _pending.Clear();
        Interlocked.Exchange(ref _answered, _runAsked);
        _runWorld = null;
    }

    // ── On the shared pool ────────────────────────────────────────────────────────────────────────
    //
    // With a host-started pool (WorkPool.IsStarted) the worker has no thread: its runs are one Query job, the class of
    // "a source is answered a little later, carried meanwhile" and the answers placement polls. A step is whole runs
    // for up to HeldRunTicks; it returns true until the queue is empty and is queued again at once, as the thread
    // looped, and a request that arrives while nothing is queued or running queues it (EnqueueRequest). One job at a time, so the
    // simulator and every Phonon object are used by one thread at a time, each step after the one before (the pool's
    // lock orders them). The simulator's own numThreads was 1 already: Steam Audio runs on the calling thread.

    private bool _pooled, _poolStarted;
    private volatile bool _stopRequested;
    private int _scheduled, _stepping;
    private bool _saTriedOnPool;

    /// <summary>The longest one step runs whole runs back to back before it yields its worker.</summary>
    private static readonly long HeldRunTicks = System.Diagnostics.Stopwatch.Frequency * 30 / 1000;

    /// <summary>True when this worker has no thread of its own: a host started the pool.</summary>
    internal bool Pooled => _pooled;

    private void Kick()
    {
        if (Interlocked.CompareExchange(ref _scheduled, 1, 0) != 0) return;
        if (!OpenFPS.Native.Platform.WorkPool.Current.SubmitSteps(OpenFPS.Native.Platform.JobClass.Query, PoolStep, name: "Acoustic worker"))
            Volatile.Write(ref _scheduled, 0);
    }

    private bool PoolStep()
    {
        Interlocked.Exchange(ref _stepping, 1);
        try
        {
            if (_stopRequested) { Volatile.Write(ref _scheduled, 0); return false; }
            return PoolStepInner();
        }
        catch (Exception ex)
        {
            // The thread's loop had no net here; a pool job that threw would end with the worker never queued again.
            Serilog.Log.Warning(ex, "Acoustic worker: a run failed.");
            _pending.Clear(); _runWorld = null; _runSim = null;
            Interlocked.Exchange(ref _answered, Interlocked.Read(ref _asked));
            return true;
        }
        finally { Volatile.Write(ref _stepping, 0); }
    }

    private bool PoolStepInner()
    {
        if (!_saTriedOnPool)
        {
            EnsureSteamAudio();
            _saTriedOnPool = true;
            return true;
        }
        // Runs follow each other within one step, as the thread looped, until the queue is empty or the step has held
        // its worker HeldRunTicks: a run requeued alone waited behind aged Trace and Build jobs.
        long until = System.Diagnostics.Stopwatch.GetTimestamp() + HeldRunTicks;
        while (true)
        {
            switch (BeginRun())
            {
                case RunBegin.Idle:
                    // Nothing waits. A request queued after the look is seen by the second one, or finds the job
                    // unscheduled and queues it.
                    Volatile.Write(ref _scheduled, 0);
                    if (!_requestQueue.IsEmpty && Interlocked.CompareExchange(ref _scheduled, 1, 0) == 0) return true;
                    return false;
                case RunBegin.NoWorld: return true;
            }
            WholeRun();
            if (_stopRequested || System.Diagnostics.Stopwatch.GetTimestamp() >= until) return true;
        }
    }

    /// <summary>
    /// The hand-rolled tracer's paths for one source: a worse model than the simulator's, but always better
    /// than "clear". If it throws, the source keeps its last result (null); only one that never had any gets
    /// a clear path, and that is logged.
    /// </summary>
    private List<AcousticPathData>? HandRolledPath(IAcousticWorld world, AcousticRequest req)
    {
        try
        {
            return _acoustics.CalculateAcousticPaths(world, req.LeaveOut ?? req.EntityId, req.ListenerPos, req.SourcePos);
        }
        catch (Exception ex)
        {
            ReportTracerFailure(req.EntityId, ex);
            if (_results.TryGetValue(req.EntityId, out var previous) && previous.Count > 0) return null;
            return new List<AcousticPathData>
            {
                new()
                {
                    Occlusion = 0f, EqLow = 1f, EqMid = 1f, EqHigh = 1f, TransmissionBleed = 0f,
                    ApparentPosition = req.SourcePos,
                    EffectiveDistance = Vector3.Distance(req.ListenerPos, req.SourcePos),
                    ApertureFactor = 1f, RoomGain = 1f, RegionId = -1, IsReflection = false,
                }
            };
        }
    }

    // ── Degradation reporting ────────────────────────────────────────────────────────────────────
    // Logged on the change (healthy to degraded and back), not every tick: readable, and never hiding that
    // the simulator stopped answering.
    private bool _simDegradedLogged;
    private long _lastDegradeLogTicks;
    private const long DegradeLogIntervalMs = 10_000;
    private readonly HashSet<int> _tracerFailuresReported = new();

    /// <summary>The simulator is on but some sources this tick came from the hand-rolled tracer.</summary>
    public bool IsDegraded { get; private set; }

    private void ReportSimCoverage(int degraded, int total, bool wholeTickFailed)
    {
        bool nowDegraded = degraded > 0;
        IsDegraded = nowDegraded;

        if (!nowDegraded)
        {
            if (_simDegradedLogged)
            {
                Console.WriteLine("[AcousticWorker] Steam Audio simulation recovered; all sources are geometry-simulated again.");
                _simDegradedLogged = false;
            }
            return;
        }

        long now = OpenFPS.Sound.AudioClockStamps.StampMs(_clock);
        if (_simDegradedLogged && now - _lastDegradeLogTicks < DegradeLogIntervalMs) return;

        _simDegradedLogged = true;
        _lastDegradeLogTicks = now;
        string cause = wholeTickFailed
            ? "the simulation tick produced no results at all"
            : $"the simulator had no result for some sources (more than {SaMaxSources} wanted in one tick)";
        Console.WriteLine($"[AcousticWorker] DEGRADED: {degraded}/{total} sources fell back to the hand-rolled ray-tracer — {cause}.");
    }

    // ── Ray budget ───────────────────────────────────────────────────────────────────────────────
    // The simulator times its own runs (rays times bounces times sources); this reports them, loudly when a
    // run costs more than an audio frame: a worker that cannot keep up does not fail, it delivers older and
    // older acoustics.
    private long _lastRayBudgetReportTicks;
    private long _lastRayBudgetWarnTicks;
    private const long RayBudgetReportIntervalMs = 30_000;

    /// <summary>One audio frame at ClientAudioSystem's 60 Hz cap: what a run should stay under.</summary>
    private const double RayBudgetFrameMs = 1000.0 / 60.0;

    /// <summary>The last measured simulation cost, for display.</summary>
    public string RayBudgetSummary { get; private set; } = "no simulation runs yet";

    private void ReportRayBudget(int sources)
    {
        if (_saSim == null || _saSim.RunCount == 0) return;

        long now = OpenFPS.Sound.AudioClockStamps.StampMs(_clock);

        if (_saSim.MaxRunMs > RayBudgetFrameMs && now - _lastRayBudgetWarnTicks >= DegradeLogIntervalMs)
        {
            _lastRayBudgetWarnTicks = now;
            Console.WriteLine($"[AcousticWorker] RAY BUDGET EXCEEDED: a simulation run took {_saSim.MaxRunMs:F1}ms " +
                              $"against a {RayBudgetFrameMs:F1}ms audio frame ({_saSim.RaysPerRun} rays x " +
                              $"{_saSim.BouncesPerRun} bounce(s), {sources} sources). Acoustics are lagging what is heard.");
        }

        if (now - _lastRayBudgetReportTicks < RayBudgetReportIntervalMs) return;
        _lastRayBudgetReportTicks = now;
        RayBudgetSummary = _saSim.DescribeRayBudget();
        if (_saDebug || PerfProbe.Enabled)
            Console.WriteLine($"[AcousticWorker] ray budget: {RayBudgetSummary}");
        _saSim.ResetRayBudgetStats();
    }

    private string? _lastSimTickFailure;
    private long _lastSimTickFailureTicks;

    /// <summary>Why a whole tick produced nothing: logged on a change of cause, then once per interval.</summary>
    private void ReportSimTickFailure(string reason)
    {
        long now = OpenFPS.Sound.AudioClockStamps.StampMs(_clock);
        if (reason == _lastSimTickFailure && now - _lastSimTickFailureTicks < DegradeLogIntervalMs) return;
        _lastSimTickFailure = reason;
        _lastSimTickFailureTicks = now;
        Console.WriteLine($"[AcousticWorker] Steam Audio simulation tick produced no results — {reason}. Falling back to the hand-rolled ray-tracer.");
    }

    private void ReportTracerFailure(int entityId, Exception ex)
    {
        if (!_tracerFailuresReported.Add(entityId)) return;
        Console.WriteLine($"[AcousticWorker] Hand-rolled acoustic tracer failed for entity {entityId} (reported once): {ex.Message}");
    }

    /// <summary>What the simulator says about one source this tick.</summary>
    /// <param name="Direct">The direct stage's occlusion and transmission.</param>
    /// <param name="ApparentPosition">Where the sound is heard from when it arrives round an edge or through
    /// an opening (world space).</param>
    /// <param name="HasApparent">Whether <paramref name="ApparentPosition"/> is set.</param>
    /// <param name="BarrierDelta">How far out of its way sound bent past the worst thing in the line, metres
    /// (negative: nothing in the way); measured once, since it decides both the bearing and the level.</param>
    /// <param name="BarrierVerified">The route round the barrier box is clear of everything else; when not,
    /// the route does not exist and its level must not be used (BuildSimPath).</param>
    /// <param name="Route">What came by the openings (OpeningRoutes), when source and listener are in
    /// different places and a route joins them.</param>
    /// <param name="Round">What bends round the things in the way, per band, spreading included
    /// (OpeningRoutes.BarrierGains): round everything clear, or round one thing and through the rest.</param>
    /// <param name="RoundFound">Whether there is any such way.</param>
    private readonly record struct SaResult(SteamAudioSimulator.DirectResult Direct, Vector3 ApparentPosition,
                                            bool HasApparent, float BarrierDelta,
                                            bool BarrierVerified = true,
                                            OpeningRoutes.Answer? Route = null,
                                            Vector3 Round = default, bool RoundFound = false);

    // Below this visibility a source is heard from where it arrives (an edge, an opening), not through the wall.
    private const float PathRedirectVisibility = 0.5f;

    // What one run says about the pending sources, in two halves a pool job can end between: the simulator's run
    // (the scene, the inputs, the trace), then what is read back of it (the barriers and routes). The first leaves
    // the listener, the time and the room here for the second.
    private Vector3 _tickListener;
    private long _tickNow;
    private int _tickHereRegion;

    /// <summary>The simulator's run for every pending source: false with no simulator, no scene or no listener.</summary>
    private bool SolveDirect(IAcousticWorld world)
    {
        if (!_saEnabled || _saSim == null) return false;
        try
        {
            RebuildSceneIfNeeded(world);
            if (_saScene == null || !_saScene.IsBuilt)
            {
                ReportSimTickFailure("the Steam Audio scene is not built");
                return false;
            }

            long now = OpenFPS.Sound.AudioClockStamps.StampMs(_clock);
            Vector3 listener = default;
            bool haveListener = false;
            // More asked about than the pool holds: the first SaMaxSources in line are served, the line
            // starting with last tick's turned-away, and a source held by someone further back is lent.
            // With every source keeping its own, the same sixteen of eighty were turned away for good and
            // popped between -63 and -15 dB through the hand-rolled tracer.
            Serve(_pending.Keys, SaMaxSources, _served);
            // The bodies of the vehicles, moved into the scene the simulator traces and committed once, before
            // anything is placed against them.
            // While a build holds the scenes the bodies stay where they were, and so does what is said to be in the scene.
            var moved = VehicleShells.Snapshot.Empty;
            bool synced = true;
            if (_tileScenes is { WithVehicles: true } withVehicles && withVehicles.Direct is { IsBuilt: true })
            {
                moved = _vehicles;
                synced = withVehicles.SyncVehicles(moved.Poses, _directTraced);
                SceneVehiclesMs = withVehicles.LastSyncMs;
            }
            if (synced) _vehiclesMoved = moved;
            _staged.Clear();
            _lentFrom.Clear();
            foreach (var kv in _pending)
            {
                // The listener from the first request, served or not: else a full pool drops the whole tick.
                if (!haveListener) { listener = kv.Value.ListenerPos; haveListener = true; _lastListenerPos = listener; _haveLastListener = true; }

                if (!_served.Contains(kv.Key)) continue;   // asked first next tick (WorkerLoop)
                IntPtr src = GetOrAcquireSource(kv.Key);
                if (src == IntPtr.Zero) continue;
                float radius = kv.Value.SourceRadius > 0f ? kv.Value.SourceRadius : AudioEmission.DefaultOcclusionRadius;
                var placed = kv.Value.SourcePos;
                // A vehicle's own sound sits on the outside of the body as it is in the scene (which is not where
                // it was when asked: a car moves its length in a tenth of a second), and probes only that clear of it.
                if (kv.Value.OwnerBody != 0 && moved.TryPlace(kv.Value.OwnerBody, kv.Value.OwnerLocal, out var onBody))
                {
                    placed = onBody;
                    radius = MathF.Min(radius, 0.8f * OpenFPS.Geometry.BodyShell.SourceClearance);
                }
                _saSim.SetSourceInputs(src, placed, radius);
                _staged.Add(kv.Key);
                _saLastSeen[kv.Key] = now;
            }
            if (!haveListener) return false;   // nothing pending; not a degradation
            // The traced reverb runs its own trace on its own thread; the region tells it when you have gone
            // into another room, so its averaged tail starts again.
            int hereRegion = _acoustics.GetRegionAt(world, listener);
            Traced.SetListener(listener, hereRegion);

            _saSim.SetListener(listener);
            _saSim.Run();
            _tickListener = listener; _tickNow = now; _tickHereRegion = hereRegion;
            return true;
        }
        catch (Exception ex)
        {
            ReportSimTickFailure($"the simulation threw: {ex.Message}");
            return false;
        }
    }

    /// <summary>What the run found for each pending source that was staged in it, or null when there was no run.</summary>
    private Dictionary<int, SaResult>? ReadResults(IAcousticWorld world)
    {
        try
        {
            Vector3 listener = _tickListener;
            long now = _tickNow;
            int hereRegion = _tickHereRegion;
            int blocked = 0, viaEdge = 0, reflections = 0;
            // The worker's one dictionary, cleared: its answers are copied out before the next tick.
            var results = _simResults;
            results.Clear();
            var routes = _routes;
            _routeTicksThisTick = 0;
            int listenerRegion = routes != null ? hereRegion : AcousticConstants.GlobalRegionId;
            foreach (var kv in _pending)
            {
                // Only what was staged this tick. Every source in the pool is traced every run from the inputs
                // it last had, so one held but not staged reads back an answer from where it was then.
                if (!_staged.Contains(kv.Key) || !_saSources.TryGetValue(kv.Key, out var src)) continue;
                var direct = _saSim!.GetResult(src);
                // Steam Audio's faces each carry their solid's panel figure, so a line into a floor slab by its
                // edge paid 15 cm of concrete crossed face to face where it ran through nearly a metre of it.
                // The panel model's figure for what the line runs through, as a share of the panels' own
                // (Constructions, "A solid gone into by its edge"). Its ground's faces carry their land cover's
                // porous figure, so a line through a hill passed grass twice; through the earth it is nothing.
                if (routes != null && direct.Visibility < 1f)
                {
                    var k = routes.SimulatorCorrection(kv.Value.SourcePos, kv.Value.ListenerPos);
                    if (k != Vector3.One)
                        direct = direct with { TransLow = direct.TransLow * k.X, TransMid = direct.TransMid * k.Y, TransHigh = direct.TransHigh * k.Z };
                }

                if (_saDebug && kv.Key >= 0)
                {
                    _saDebugLastPrint.TryGetValue(kv.Key, out long lastPrint);
                    if (now - lastPrint >= SaDebugIntervalMs)
                    {
                        _saDebugLastPrint[kv.Key] = now;
                        var sp = kv.Value.SourcePos; var lp = kv.Value.ListenerPos;
                        Console.WriteLine($"[SAWORKER] e{kv.Key} vis={direct.Visibility:F2} src=({sp.X:F1},{sp.Y:F1},{sp.Z:F1}) reqLis=({lp.X:F1},{lp.Y:F1},{lp.Z:F1}) runLis=({listener.X:F1},{listener.Y:F1},{listener.Z:F1}) sceneBoxes={_lastSceneBoxes}");
                    }
                }

                // Over the thing or round it: the routes compete for the bearing on the same terms as for
                // the level (BuildSimPath), whichever delivers more energy. See docs/CLIENT_NOTES.md,
                // "The bearing follows the level".
                Vector3 edge = kv.Value.ListenerPos;
                bool edgeVerified = false, roundFound = false;
                float barrierDelta = -1f;
                Vector3 round = Vector3.Zero;
                if (routes != null)
                    round = routes.BarrierGains(kv.Value.SourcePos, kv.Value.ListenerPos, _acoustics.Atmosphere.SpeedOfSound,
                                                out barrierDelta, out edgeVerified, out edge, out roundFound);
                if (_saDebug && edgeVerified)
                    Console.WriteLine($"[ROUTE] {kv.Value.SourcePos} -> {kv.Value.ListenerPos}: {barrierDelta:F2} m round one box, edge {edge}");
                Vector3 apparent = default;
                bool hasApparent = false;
                if (direct.Visibility < PathRedirectVisibility)
                {
                    float dist = Vector3.Distance(kv.Value.ListenerPos, kv.Value.SourcePos);
                    // A way that is partly through walls is heard from its edge only when it delivers more
                    // than the straight line through them all.
                    var through = SteamAudioSimulator.ToAcousticParams(direct);
                    bool roundWins = roundFound && Vector3.Dot(round, round)
                        > through.EqLow * through.EqLow + through.EqMid * through.EqMid + through.EqHigh * through.EqHigh;
                    if (edgeVerified || roundWins)
                    {
                        // The edge is the secondary source, placed on its bearing at the real source's
                        // distance: the level has paid for the detour already.
                        Vector3 toEdge = edge - kv.Value.ListenerPos;
                        if (toEdge.LengthSquared() > 1e-6f)
                        {
                            apparent = kv.Value.ListenerPos + Vector3.Normalize(toEdge) * dist;
                            hasApparent = true; viaEdge++;
                        }
                    }
                    // No verified route: the level is what comes through the wall, so the bearing is the
                    // source's own.
                }
                // And by the openings, a route with corners in it (the street to a corridor by way of the
                // front door): without it an open front door changed nothing ("only when a loud source
                // passes does it come inside"). BuildSimPath lets it compete band by band.
                OpeningRoutes.Answer? viaOpenings = routes != null
                    ? AskRoutes(routes, world, kv.Key, kv.Value.SourcePos, kv.Value.ListenerPos, listenerRegion)
                    : null;
                results[kv.Key] = new SaResult(direct, apparent, hasApparent, barrierDelta, edgeVerified, viaOpenings, round, roundFound);
                if (direct.Visibility < PathRedirectVisibility) blocked++;
                reflections += _lastReflectionCount;
            }

            RunListenerReverb(listener);
            EvictStaleSources(now);

            if (_saDebug && now - _saSummaryLastPrint >= SaDebugIntervalMs)
            {
                _saSummaryLastPrint = now;
                Console.WriteLine($"[SASUMMARY] sources={results.Count}/{_pending.Count} blocked={blocked} viaEdge={viaEdge} " +
                                  $"refl={reflections} sceneBoxes={_lastSceneBoxes} " +
                                  $"reverb={_listenerReverbMs:F0}ms lis=({listener.X:F1},{listener.Y:F1},{listener.Z:F1})");
            }
            return results;
        }
        catch (Exception ex)
        {
            ReportSimTickFailure($"the simulation threw: {ex.Message}");
            return null;
        }
    }

    /// <summary>One source's paths from the simulator's answer: Steam Audio's visibility turned into the
    /// engine's "fraction blocked" and band gains, the better of the routes over an edge and by the openings,
    /// air, and the early reflections (<see cref="AddEarlyReflections"/>).</summary>
    private List<AcousticPathData> BuildSimPath(IAcousticWorld world, AcousticRequest req, SaResult sr)
    {
        var ap = SteamAudioSimulator.ToAcousticParams(sr.Direct);
        float visible = Math.Clamp(sr.Direct.Visibility, 0f, 1f);
        string? trace = TraceProvenance
            ? $"sim vis {sr.Direct.Visibility:F2} through {Db(ap.EqLow):F0}/{Db(ap.EqMid):F0}/{Db(ap.EqHigh):F0}" : null;
        if (_saDebug) Console.WriteLine($"[SAPATH] e{req.EntityId} vis {sr.Direct.Visibility:F3} trans {sr.Direct.TransLow:F3}/{sr.Direct.TransMid:F3}/{sr.Direct.TransHigh:F3} barrierDelta {sr.BarrierDelta:F3} verified {sr.BarrierVerified}");
        float occ = Math.Clamp(ap.Occlusion, 0f, AcousticConstants.OcclusionCap);
        Vector3 apparent = sr.HasApparent ? sr.ApparentPosition : req.SourcePos;
        float dist = Vector3.Distance(req.ListenerPos, req.SourcePos);

        // What gets past the thing in the way. The direct stage has no edge diffraction: taken as the
        // answer, a 0.9 m pit wall silenced a car twenty metres behind it (26 dB, the top three octaves
        // gone). So what arrives is the better of through it and round it, the second by the detour.
        if (occ > 0f)
        {
            // Measured once, in RunSteamAudio, where the same number decides the bearing: two measurements
            // could have the level "over the wall" and the bearing "through a door".
            // Only a route that exists: round a shut door's edge is eight centimetres and straight into the
            // wall it hangs in, and would pass -7/-11/-19 dB (--path-probe). A way round one thing that runs
            // on through another pays that other's transmission (OpeningRoutes.BarrierGains).
            if (sr.RoundFound)
            {
                // The longer route's spreading is in it, which the barrier loss stops paying at its 24 dB
                // ceiling: a walker 8 m through a brick wall and 164 m round the building (Marlow flat 01F)
                // would beat the wall's -24/-30/-36 and be heard through it. 26 dB there; under half a dB for a kerb.
                float dLow = sr.Round.X, dMid = sr.Round.Y, dHigh = sr.Round.Z;
                // Per band, the better of what the material lets through and what came round the edge.
                ap = new SteamAudioSimulator.AcousticParams(
                    ap.Occlusion,
                    MathF.Max(ap.EqLow, dLow),
                    MathF.Max(ap.EqMid, dMid),
                    MathF.Max(ap.EqHigh, dHigh),
                    ap.Bleed);
                // A source arriving round an edge is quieter, not absent.
                float throughput = MathF.Max(dLow, MathF.Max(dMid, dHigh));
                occ = Math.Clamp(MathF.Min(occ, 1f - throughput), 0f, AcousticConstants.OcclusionCap);
                if (trace != null)
                    trace += sr.BarrierVerified && sr.BarrierDelta >= 0f
                        ? $"; over an edge {sr.BarrierDelta:F1} m {Db(dLow):F0}/{Db(dMid):F0}/{Db(dHigh):F0}"
                        : $"; round one, through the rest {Db(dLow):F0}/{Db(dMid):F0}/{Db(dHigh):F0}";
            }
            else if (trace != null && sr.BarrierDelta >= 0f) trace += $"; edge {sr.BarrierDelta:F1} m not verified";
        }

        // By the openings, the same rule and graph as SpatialAcoustics.CalculateMainPath: per band the
        // better way, and heard from the last opening, at the source's own distance, when it delivers more.
        if (sr.Route is { } viaOpenings)
        {
            var g = OpeningRoutes.Better(new Vector3(ap.EqLow, ap.EqMid, ap.EqHigh), viaOpenings, out bool routeWins);
            if (trace != null)
                trace += $"; openings {Db(viaOpenings.Low):F0}/{Db(viaOpenings.Mid):F0}/{Db(viaOpenings.High):F0} via {viaOpenings.Via}{(routeWins ? " (wins)" : "")}";
            ap = new SteamAudioSimulator.AcousticParams(ap.Occlusion, g.X, g.Y, g.Z, ap.Bleed);
            occ = Math.Clamp(MathF.Min(occ, 1f - MathF.Max(g.X, MathF.Max(g.Y, g.Z))), 0f, AcousticConstants.OcclusionCap);
            Vector3 toOpening = viaOpenings.Apparent - req.ListenerPos;
            if (routeWins && toOpening.LengthSquared() > 1e-6f)
                apparent = req.ListenerPos + Vector3.Normalize(toOpening) * dist;
        }

        int region = -1;
        if (world.Rooms != null)
        {
            try { region = _acoustics.GetRegionAt(world, req.SourcePos); }
            catch { region = -1; }
        }

        var path = new AcousticPathData
        {
            Occlusion = occ,
            EqLow = ap.EqLow,
            EqMid = ap.EqMid,
            EqHigh = ap.EqHigh,
            TransmissionBleed = ap.Bleed,
            ApparentPosition = apparent,
            EffectiveDistance = dist,
            // The band gains carry the barrier already; the aperture low-pass is for a small opening.
            ApertureFactor = 1f,
            RoomGain = 1f,
            RegionId = region,
            IsReflection = false,
            SceneVisibility = visible,
            ThroughLow = (1f - visible) * Math.Clamp(sr.Direct.TransLow, 0f, 1f),
            ThroughMid = (1f - visible) * Math.Clamp(sr.Direct.TransMid, 0f, 1f),
            ThroughHigh = (1f - visible) * Math.Clamp(sr.Direct.TransHigh, 0f, 1f),
        };
        // The air, per band (ISO 9613-1). Once zero here, and a shot two streets away arrived quiet but
        // bright, which reads as small and near.
        var air = world.Air;
        (path.AirLowDb, path.AirMidDb, path.AirHighDb) = AirAbsorption.LossDb(
            dist, air.Humidity, air.Celsius, air.PressureMillibars, air.AbsorptionMultiplier);

        if (trace != null && _lentFrom.TryGetValue(req.EntityId, out int lender)) trace += $"; on e{lender}'s source";
        if (trace != null) Provenance[req.EntityId] = trace;
        var paths = new List<AcousticPathData>(1 + EarlyReflections.MaxArrivals) { path };
        AddEarlyReflections(paths, world, req, region);
        return paths;
    }

    /// <summary>
    /// The copies of this source the surfaces send back, as first-order image sources from the scene's
    /// boxes: the loud, early, directional part. The simulator's parametric reflections give a decay time
    /// and no directions, a blanket in which a doorway cannot be heard from outside. The copies of copies
    /// are the reverb's, its level from how enclosed the place is (Enclosure).
    /// </summary>
    private void AddEarlyReflections(List<AcousticPathData> into, IAcousticWorld world,
                                     AcousticRequest req, int region)
    {
        var geometry = _enclosureWorld;
        var solids = geometry != null && TrianglesOn ? null : ReflectionSolids();
        if (solids != null && solids.Count == 0) return;

        _reflectionScratch ??= new List<EarlyReflections.Arrival>();
        // First order only, for a sound that goes on: at third order a jet's and a bus's hiss became
        // copies of themselves standing in the distance, cutting in and out, and a far siren's image
        // stood in front of you. Copies of copies belong to one-off sounds (WorldAudioPlayer).
        if (solids != null) EarlyReflections.Find(req.SourcePos, req.ListenerPos, solids, _reflectionScratch, _acoustics.Atmosphere.SpeedOfSound);
        else EarlyReflections.Find(req.SourcePos, req.ListenerPos, geometry!, _reflectionScratch, _acoustics.Atmosphere.SpeedOfSound);

        _lastReflectionCount = 0;
        var air = world.Air;
        for (int i = 0; i < _reflectionScratch.Count; i++)
        {
            var a = _reflectionScratch[i];

            // Only an arrival the ear hears apart gets a voice: a second voice of a sustained sound is a
            // second copy (a megaphone's announcement heard twice), and inside the fusion window the ear
            // hears one wider event. Its energy is the room's tail, which the survey measured.
            if (!EarlyReflections.IsSeparateEvent(a)) continue;

            var reflected = new AcousticPathData
            {
                IsReflection = true,
                // The surface's identity: a wall keeps one voice as the listener moves.
                ReflectionId = a.SurfaceId,
                ApparentPosition = a.ImagePosition,
                EffectiveDistance = a.PathLength,
                ReflectionDelayMs = a.ExtraDelaySeconds * 1000f,
                // Found means it got here: what it lost is per band, by the surface and the extra distance.
                Occlusion = 0f,
                EqLow = a.GainLow,
                EqMid = a.GainMid,
                EqHigh = a.GainHigh,
                MaterialAbsorption = 1f - a.GainMid,
                Scattering = a.Scattering,
                // A rough surface returns a wider copy: the arrival's angular width.
                Spread = a.Scattering * 90f,
                ApertureFactor = 1f,
                RoomGain = 1f,
                TransmissionBleed = 0f,
                RegionId = region,
            };
            (reflected.AirLowDb, reflected.AirMidDb, reflected.AirHighDb) = AirAbsorption.LossDb(
                a.PathLength, air.Humidity, air.Celsius, air.PressureMillibars, air.AbsorptionMultiplier);
            into.Add(reflected);
            _lastReflectionCount++;
        }
    }

    private List<EarlyReflections.Arrival>? _reflectionScratch;

    /// <summary>The last source's arrivals, for the summary line.</summary>
    private int _lastReflectionCount;

    /// <summary>The scene's boxes for the reflection model, rebuilt only with the scene: this runs per
    /// source per tick.</summary>
    private IReadOnlyList<EarlyReflections.Solid> ReflectionSolids()
    {
        var boxes = _barrierBoxes;
        if (ReferenceEquals(_reflectionSolidsFor, boxes)) return _reflectionSolids;
        var solids = new List<EarlyReflections.Solid>(boxes.Count);
        for (int i = 0; i < boxes.Count; i++)
            solids.Add(new EarlyReflections.Solid(boxes[i].Center, boxes[i].Size, boxes[i].Rotation, boxes[i].Material));
        _reflectionSolids = solids;
        _reflectionSolidsFor = boxes;
        return solids;
    }

    private object? _reflectionSolidsFor;
    private IReadOnlyList<EarlyReflections.Solid> _reflectionSolids = Array.Empty<EarlyReflections.Solid>();

    /// <summary>The current scene's boxes, for the barrier search. Replaced whole on a rebuild and only
    /// read afterwards, so no lock.</summary>
    private List<AcousticBox> _barrierBoxes = new();

    // ── Routes by the openings, and what they cost ────────────────────────────────────────────
    //
    // The graph is built with each scene, door leaves where the scene has them, and handed to
    // SpatialAcoustics so every voice asks the same one. Dozens of sources a tick: an answer is kept
    // while neither end has moved enough to change it.
    private volatile OpeningRoutes? _routes;
    private readonly RouteAnswers _routeCache = new();
    /// <summary>Metres either end may move before the route is asked again: well under a doorway's width,
    /// so the crossing cannot be a different opening.</summary>
    private const float RouteReuseMetres = 0.25f;
    private const long RouteReuseMs = 500;
    /// <summary>
    /// Milliseconds of a tick route queries may take (a new query can cost a millisecond or more in the
    /// city). Past it, a source with an answer keeps it this tick and only one with none is asked: the
    /// answer comes a tick later.
    /// </summary>
    private const double RouteBudgetMs = 4.0;
    /// <summary>The oldest answer the budget may stand on, ms.</summary>
    private const long RouteHeldMaxMs = 2000;
    private long _routeTicksThisTick;
    private long _routeQueries, _routeTicks, _routeReused;
    private long _lastRouteReport;

    /// <summary>How many route queries, and the mean per query.</summary>
    public string RouteCostSummary =>
        _routeQueries == 0 ? "no route queries yet"
        : $"{_routeQueries} route queries, {_routeTicks * 1e6 / System.Diagnostics.Stopwatch.Frequency / _routeQueries:F0} µs each, {_routeReused} reused";

    private static float Db(float gain) => 20f * MathF.Log10(MathF.Max(1e-5f, gain));

    private OpeningRoutes.Answer? AskRoutes(OpeningRoutes routes, IAcousticWorld world, int id, Vector3 source, Vector3 listener, int listenerRegion)
    {
        long now = OpenFPS.Sound.AudioClockStamps.StampMs(_clock);
        if (_routeCache.TryGet(id, routes, out var held))
        {
            bool still = now - held.At < RouteReuseMs
                         && Vector3.DistanceSquared(held.Source, source) < RouteReuseMetres * RouteReuseMetres
                         && Vector3.DistanceSquared(held.Listener, listener) < RouteReuseMetres * RouteReuseMetres;
            bool overBudget = _routeTicksThisTick * 1000.0 / System.Diagnostics.Stopwatch.Frequency > RouteBudgetMs
                              && now - held.At < RouteHeldMaxMs;
            if (still || overBudget)
            {
                _routeReused++;
                return held.Answer;
            }
        }
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        OpeningRoutes.Answer? answer = null;
        try
        {
            if (routes.Route(source, _acoustics.GetRegionAt(world, source), listener, listenerRegion, out var a)) answer = a;
        }
        catch (Exception ex) { ReportTracerFailure(id, ex); }
        long spent = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        _routeTicks += spent;
        _routeTicksThisTick += spent;
        _routeQueries++;
        _routeCache.Put(id, new RouteAnswers.Held(routes, source, listener, answer, now));
        _routeCache.Trim(now, RouteReuseMs, 1024);
        if ((_saDebug || PerfProbe.Enabled) && now - _lastRouteReport > 30_000)
        {
            _lastRouteReport = now;
            Console.WriteLine($"[AcousticWorker] routes: {RouteCostSummary}; {routes.Openings.Count} openings.");
        }
        return answer;
    }

    /// <summary>
    /// The routes through openings for a scene: with the acoustic triangle store (<paramref name="geometry"/>)
    /// built tile by tile, each tile and opening kept in <paramref name="cache"/> while nothing round it
    /// changed. The openings' sides are checked against the places only when <paramref name="report"/>: the
    /// check only ever wrote the report. <paramref name="terrains"/> are the world's tiles of ground, for the
    /// box list (the triangle store has its own).
    /// </summary>
    private OpeningRoutes BuildRoutes(IAcousticWorld world, List<AcousticBox> boxes, List<OpenFPS.Geometry.SolidSpec> terrains,
                                      OpenFPS.Geometry.TriangleWorld? geometry, OpeningRoutes.TileCache? cache, bool report)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Func<Vector3, int> regionAt = p => _acoustics.GetRegionAt(world, p);
        var model = geometry != null && cache != null && TrianglesOn
            ? OpeningGraph.Build(world, geometry, report ? regionAt : null, cache, Levers)
            : OpeningGraph.Build(world, boxes, regionAt, terrains, Levers);
        if (!report) return model;
        Console.WriteLine($"[AcousticWorker] Openings: {model.Openings.Count} from the map, {model.Problems.Count} disagreeing with the geometry ({sw.ElapsedMilliseconds} ms).");
        foreach (var problem in model.Problems.Take(20)) Console.WriteLine($"[AcousticWorker]   opening {problem}");
        if (model.Problems.Count > 20) Console.WriteLine($"[AcousticWorker]   ...and {model.Problems.Count - 20} more.");
        return model;
    }

    private void PublishRoutes(OpeningRoutes model)
    {
        _routes = model;
        _acoustics.Routes = model;
        // Answers about the old graph are no use, and each holds that graph and its scene.
        _routeCache.Published(model);
    }

    private void EnsureSteamAudio()
    {
        if (_saTried) return;
        _saTried = true;
        if (_saDisabled) { Console.WriteLine("[AcousticWorker] Steam Audio sim disabled by OPENFPS_STEAMAUDIO_SIM=0; using the hand-rolled ray-tracer for occlusion, portals and reverb."); return; }
        if (_lab.WithoutSteamAudio) return;
        try
        {
            // Idempotent. Uninitialised, every material lookup in the scene build throws and the simulator
            // falls back to no occlusion.
            AcousticRegistry.Initialize();

            var cs = Phonon.DefaultContextSettings();
            string simd = Phonon.SimdLevelName(cs.simdLevel);
            if (Phonon.iplContextCreate(ref cs, out _saContext) != Phonon.IPL_STATUS_SUCCESS)
            { _saContext = IntPtr.Zero; Console.WriteLine($"[AcousticWorker] DEGRADED: Steam Audio context create failed (SIMD {simd}); using the hand-rolled ray-tracer."); return; }

            // Embree, where it starts: a sub-scene per tile and per door leaf (TileSceneSet), so a tile
            // arriving or a door swinging rebuilds none of the rest. First, since the simulators are made
            // for the context's scene type. OPENFPS_EMBREE=0 keeps the default tracer and whole rebuilds;
            // OPENFPS_TILE_SCENES=0 keeps Embree with whole scenes.
            _embree = System.Environment.GetEnvironmentVariable("OPENFPS_EMBREE") != "0"
                      && OpenFPS.Audio.SteamAudio.SteamAudioScene.UseEmbree(_saContext);
            Console.WriteLine(_embree
                ? "[AcousticWorker] Steam Audio scenes use Embree: a sub-scene per tile and per door leaf."
                : "[AcousticWorker] Embree did not start here; Steam Audio scenes use the default tracer and are rebuilt whole.");
            _saSim = new SteamAudioSimulator(_saContext, SaMaxSources, samplingRate: Traced.MixerRate);
            if (!_saSim.IsValid)
            {
                _saSim.Dispose(); _saSim = null;
                Phonon.iplContextRelease(ref _saContext);
                Console.WriteLine("[AcousticWorker] DEGRADED: Steam Audio simulator create failed; using the hand-rolled ray-tracer.");
                return;
            }
            _saScene = new SteamAudioScene(_saContext);

            _saEnabled = true;
            Console.WriteLine($"[AcousticWorker] Steam Audio simulation enabled (SIMD {simd}; per-source occlusion and transmission). " +
                              "Reflections and room response are measured from the scene's own surfaces.");
        }
        catch (DllNotFoundException)
        {
            Console.WriteLine($"[AcousticWorker] DEGRADED: {OpenFPS.Native.Platform.NativeAudioLibraries.PhononFileName} not found; using the hand-rolled ray-tracer for occlusion, portals and reverb.");
        }
        catch (Exception ex) { Console.WriteLine($"[AcousticWorker] DEGRADED: Steam Audio sim init failed; using the hand-rolled ray-tracer: {ex.Message}"); }
    }

    // ── Doors are part of the geometry, where they are now ────────────────────────────────────────
    //
    // When a leaf near the listener has moved, the scene is rebuilt with it there, at most every
    // DoorRebuildSeconds while it swings and once more when it settles; Steam Audio's reference counting
    // keeps the old scene alive until every simulator has let go. Built once per map, an open door stayed
    // a wall to occlusion, diffraction and the traces.
    private long _lastDoorRebuildTicks;
    private const double DoorRebuildSeconds = 0.3;
    /// <summary>Only doors this near the listener count: on the city walkers open doors all day.</summary>
    private const float DoorNearMetres = 50f;
    private Vector3 _lastListenerPos;
    private bool _haveLastListener;

    /// <summary>Where each door leaf stood when the scene in use was built, by entity.</summary>
    private readonly Dictionary<int, long> _builtDoorPoses = new();

    /// <summary>The world's door leaves (IAcousticWorld.DoorLeaves: a solid that is also a doorway; telling a
    /// door by its sides differing missed every door on the city). The worker's thread only.</summary>
    private readonly List<DoorLeaf> _leaves = new();

    /// <summary>A leaf's pose to the centimetre and the degree, folded into one number.</summary>
    private static long DoorPose(in DoorLeaf leaf)
    {
        var p = leaf.Position; var q = leaf.Rotation;
        long h = 17;
        h = h * 31 + (long)MathF.Round(p.X * 100f); h = h * 31 + (long)MathF.Round(p.Y * 100f); h = h * 31 + (long)MathF.Round(p.Z * 100f);
        h = h * 31 + (long)MathF.Round(q.Y * 100f); h = h * 31 + (long)MathF.Round(q.W * 100f);
        return h;
    }

    /// <summary>A leaf near the listener stands somewhere other than the scene in use has it. Only a leaf
    /// that moved: a hash of the doors within 50 m changed whenever one crossed the radius as you walked.
    /// A far leaf that moved waits until you come near.</summary>
    private bool NearDoorMoved(IAcousticWorld world)
    {
        world.DoorLeaves(_leaves);
        foreach (var leaf in _leaves)
        {
            if (_haveLastListener && Vector3.DistanceSquared(leaf.Position, _lastListenerPos) > DoorNearMetres * DoorNearMetres) continue;
            if (!_builtDoorPoses.TryGetValue(leaf.Id, out long was) || was != DoorPose(leaf)) return true;
        }
        return false;
    }

    /// <summary>Records where every leaf is, for the scene about to be built from this world.</summary>
    private void RecordDoorPoses(IAcousticWorld world)
    {
        _builtDoorPoses.Clear();
        world.DoorLeaves(_leaves);
        foreach (var leaf in _leaves) _builtDoorPoses[leaf.Id] = DoorPose(leaf);
    }

    // A door's rebuild is made off this thread and swapped in when ready: the city's two scenes take
    // about 120 ms (--scene-cost), and occlusion would stand still that long, several times a swing.
    // Replaced scenes are released a few seconds later, once every simulator has the new one.
    private System.Threading.Tasks.Task<(SteamAudioScene Full, SteamAudioScene Listener, List<AcousticBox> Boxes, AcousticMap? Map, OpeningRoutes Routes, OpenFPS.Geometry.TriangleWorld? Geometry)>? _doorBuild;
    private readonly List<(SteamAudioScene Scene, long At)> _retiredScenes = new();

    // ── Tiles arriving and leaving ─────────────────────────────────────────────────────────────
    //
    // On a streamed map the acoustic map object stays while its contents follow the player, and each
    // refresh bumps GeometryVersion (ClientWorldState.RefreshAcousticsNow). A new version rebuilds the
    // scene as a door does, on a niced thread of its own; sources keep their last answers meanwhile.
    private long _builtGeometryVersion;
    private bool _buildIsForTiles;
    /// <summary>Embree started on this context: scenes are assembled from tiles (TileSceneSet).</summary>
    private bool _embree;
    /// <summary>This map's sub-scenes. Replaced on a new map; the old set is let go once no build uses it.</summary>
    private TileSceneSet? _tileScenes;
    /// <summary>Without a tile set, this map's acoustic triangle store: a new one each map, since a build
    /// for the last may still use the old.</summary>
    private AcousticGeometry? _acousticStore;
    /// <summary>The acoustic scene as triangles, swapped in with <see cref="_barrierBoxes"/>: what the
    /// enclosure survey casts against.</summary>
    private OpenFPS.Geometry.TriangleWorld? _enclosureWorld;
    /// <summary>This map's routes kept tile by tile: one build at a time uses it.</summary>
    private OpeningRoutes.TileCache? _routeTiles;
    private double _lastScenesMs, _lastRoutesMs;
    private object? _routesPortals;
    private long _routesBuiltTicks;
    /// <summary>The longest the routes go unmade while only walls and roads change, seconds.</summary>
    private const double RoutesEverySeconds = 3.0;
    private readonly List<(TileSceneSet Set, long At)> _retiredTileSets = new();

    /// <summary>Earlier maps' tile sets go once no build uses one, no tracer is being handed over, and five
    /// seconds have passed.</summary>
    private void ReleaseRetiredTileSets()
    {
        if (_doorBuild != null || _retiredTileSets.Count == 0) return;
        if (Traced.Reconfiguring) return;
        long cutoff = OpenFPS.Sound.RealTime.Ticks - 5 * TimeSpan.TicksPerSecond;
        for (int i = _retiredTileSets.Count - 1; i >= 0; i--)
            if (_retiredTileSets[i].At < cutoff) { _retiredTileSets[i].Set.Dispose(); _retiredTileSets.RemoveAt(i); }
    }

    /// <summary>The two scenes for a world: assembled from the tile set's sub-scenes (only the tiles
    /// that changed are built), or, without Embree, built whole.</summary>
    private static (SteamAudioScene Full, SteamAudioScene Listener) ScenesFor(IntPtr ctx, TileSceneSet? set,
                                                                             List<AcousticBox> boxes, ISet<int>? leaves,
                                                                             List<OpenFPS.Geometry.SolidSpec> terrains)
    {
        if (set != null)
        {
            set.Update(boxes, leaves, terrains);
            return set.Assemble();
        }
        var full = new SteamAudioScene(ctx);
        full.Build(boxes, terrains);
        var listener = new SteamAudioScene(ctx);
        listener.Build(SteamAudioScene.WithoutOpenGround(boxes, new GroundHeights(terrains)));
        return (full, listener);
    }

    /// <summary>
    /// The acoustic scene as triangles (docs/GEOMETRY.md stage 1), what the enclosure survey casts against:
    /// the tile set's store, or without Embree a store of the map's own brought up to the same boxes.
    /// </summary>
    private OpenFPS.Geometry.TriangleWorld? GeometryFor(TileSceneSet? set, AcousticGeometry? store,
                                                                      List<AcousticBox> boxes, ISet<int>? leaves,
                                                                      List<OpenFPS.Geometry.SolidSpec> terrains)
    {
        if (!TrianglesOn) return null;
        if (set != null) return set.Geometry;
        return store?.Update(boxes, leaves, terrains);
    }
    private long _buildStartedTicks;

    /// <summary>Tile rebuilds swapped in. Diagnostic.</summary>
    public int TileSceneBuilds { get; private set; }
    /// <summary>Background rebuilds (doors and tiles) swapped in so far. Diagnostic.</summary>
    public int SceneSwaps { get; private set; }
    /// <summary>The tile scenes' state, or null without them. Diagnostic: read while no build runs
    /// (<see cref="SceneBuildPending"/>).</summary>
    public string? TileScenesState
    {
        get
        {
            try { return _tileScenes?.Describe(); }
            catch (InvalidOperationException) { return "a build is changing them"; }
        }
    }
    /// <summary>A background rebuild (a door, tiles) is being made. Diagnostic.</summary>
    public bool SceneBuildPending => _doorBuild != null;
    /// <summary>How long the last tile rebuild took, ms.</summary>
    public double LastTileSceneBuildMs { get; private set; }
    /// <summary>Every background build so far (tiles and doors), ms of wall time in all.</summary>
    public double SceneBuildMsTotal { get; private set; }
    /// <summary>Of those: making the Steam Audio scenes, and making the routes through openings, ms in all.</summary>
    public double SceneOnlyMsTotal, RoutesMsTotal;

    private static System.Threading.Tasks.Task<T> RunLowered<T>(string name, Func<T> work)
    {
        var done = new System.Threading.Tasks.TaskCompletionSource<T>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
        OpenFPS.Audio.Core.Shutdown.Started(OpenFPS.Native.Platform.BackgroundPriority.RunLowered(name, () =>
        {
            try { done.SetResult(work()); }
            catch (Exception ex) { done.SetException(ex); }
        }));
        return done.Task;
    }

    /// <summary>The scene the simulator traces: the tile set's direct scene (the full scene and the vehicles' bodies)
    /// when it has one, else the full scene. Only this thread traces and commits it.</summary>
    private SteamAudioScene TracedDirect(SteamAudioScene full)
    {
        var direct = _tileScenes?.Direct;
        _directTraced = direct is { IsBuilt: true } ? direct : null;
        return _directTraced ?? full;
    }
    private SteamAudioScene? _directTraced;

    private void SwapInDoorBuild()
    {
        if (_doorBuild is not { IsCompleted: true } t || _saSim == null) return;
        _doorBuild = null;
        if (t.Status != System.Threading.Tasks.TaskStatus.RanToCompletion) return;
        var (full, listener, boxes, map, routes, geometry) = t.Result;
        if (!ReferenceEquals(map, _saSceneMap) || !full.IsBuilt)
        {
            full.Dispose(); listener.Dispose();        // the map changed meanwhile
            return;
        }
        long now = OpenFPS.Sound.RealTime.Ticks;
        if (_saScene != null) _retiredScenes.Add((_saScene, now));
        if (_saListenerScene != null) _retiredScenes.Add((_saListenerScene, now));
        _saScene = full; _saListenerScene = listener;
        _saSim.SetScene(TracedDirect(full));
        Traced.ConfigureInBackground(_saContext, full, listener.IsBuilt ? listener : null);
        _barrierBoxes = boxes;
        _enclosureWorld = geometry;
        _acoustics.PublishReflectionWorld(geometry, map);
        _lastSceneBoxes = boxes.Count;
        PublishRoutes(routes);
        SceneSwaps++;
        SceneBuildMsTotal += (OpenFPS.Sound.RealTime.Ticks - _buildStartedTicks) / (double)TimeSpan.TicksPerMillisecond;
        if (_buildIsForTiles)
        {
            TileSceneBuilds++;
            LastTileSceneBuildMs = (OpenFPS.Sound.RealTime.Ticks - _buildStartedTicks) / (double)TimeSpan.TicksPerMillisecond;
            Console.WriteLine($"[AcousticWorker] Tiles changed: the scene now has {boxes.Count} boxes ({LastTileSceneBuildMs:F0} ms, off this thread"
                + $"; scenes {_lastScenesMs:F0} ms, routes {_lastRoutesMs:F0} ms"
                + (_tileScenes != null ? $"; {_tileScenes.LastBuilt} tile(s) built, update {_tileScenes.LastUpdateMs:F0} ms, assembled in {_tileScenes.LastAssembleMs:F1} ms)." : ")."));
        }
        else Console.WriteLine("[AcousticWorker] A door moved: the scene now has the leaves where they are.");
    }

    private void ReleaseRetiredScenes()
    {
        // Not while the tracers are still being handed the new scenes: until then they trace the old.
        if (Traced.Reconfiguring) return;
        long cutoff = OpenFPS.Sound.RealTime.Ticks - 5 * TimeSpan.TicksPerSecond;
        for (int i = _retiredScenes.Count - 1; i >= 0; i--)
            if (_retiredScenes[i].At < cutoff) { _retiredScenes[i].Scene.Dispose(); _retiredScenes.RemoveAt(i); }
    }

    /// <summary>A new scene for a new map at once; for a door or tiles, a background build.</summary>
    private void RebuildSceneIfNeeded(IAcousticWorld world)
    {
        if (_saScene == null || _saSim == null) return;
        SwapInDoorBuild();
        ReleaseRetiredScenes();
        ReleaseRetiredTileSets();
        bool mapChanged = !_saScene.IsBuilt || !ReferenceEquals(world.Rooms, _saSceneMap);
        if (!mapChanged)
        {
            if (_doorBuild != null) return;
            // The tile set assembles into the pair of scenes not in use, which is only free once the last
            // pair handed over has reached every tracer.
            if (_tileScenes != null && Traced.Reconfiguring) return;
            bool tiles = world.GeometryVersion != _builtGeometryVersion;
            if (!tiles)
            {
                if ((OpenFPS.Sound.AudioClockStamps.StampTicks(_clock) - _lastDoorRebuildTicks) < DoorRebuildSeconds * TimeSpan.TicksPerSecond) return;
                if (!NearDoorMoved(world)) return;
            }
            _builtGeometryVersion = world.GeometryVersion;
            _lastDoorRebuildTicks = OpenFPS.Sound.AudioClockStamps.StampTicks(_clock);
            _buildStartedTicks = OpenFPS.Sound.RealTime.Ticks;
            _buildIsForTiles = tiles;
            RecordDoorPoses(world);
            var doorBoxes = AcousticBoxes.FromWorld(world);
            var doorTerrains = world.TerrainSolids();
            var ctx = _saContext; var forMap = _saSceneMap; var set = _tileScenes;
            // The routes are made again when the openings changed, otherwise at most every few seconds: the
            // coarse ring moving as you drive changes their far barriers, not their doorways, and making
            // them is most of a tile's cost.
            var portals = world.Rooms?.Portals;
            bool routesDue = !tiles || _routes == null || !ReferenceEquals(portals, _routesPortals)
                             || OpenFPS.Sound.AudioClockStamps.StampTicks(_clock) - _routesBuiltTicks > RoutesEverySeconds * TimeSpan.TicksPerSecond;
            var keptRoutes = _routes;
            if (routesDue) { _routesPortals = portals; _routesBuiltTicks = OpenFPS.Sound.AudioClockStamps.StampTicks(_clock); }
            var store = _acousticStore;
            var routeCache = _routeTiles;
            Func<(SteamAudioScene, SteamAudioScene, List<AcousticBox>, AcousticMap?, OpeningRoutes, OpenFPS.Geometry.TriangleWorld?)> build = () =>
            {
                var parts = System.Diagnostics.Stopwatch.StartNew();
                var leaves = OpeningGraph.LeavesOf(world);
                var (full, listener) = ScenesFor(ctx, set, doorBoxes, leaves, doorTerrains);
                var geometry = GeometryFor(set, store, doorBoxes, leaves, doorTerrains);
                _lastScenesMs = parts.Elapsed.TotalMilliseconds;
                SceneOnlyMsTotal += _lastScenesMs;
                parts.Restart();
                var routes = routesDue || keptRoutes == null ? BuildRoutes(world, doorBoxes, doorTerrains, geometry, routeCache, report: false) : keptRoutes;
                _lastRoutesMs = parts.Elapsed.TotalMilliseconds;
                RoutesMsTotal += _lastRoutesMs;
                return (full, listener, doorBoxes, forMap, routes, geometry);
            };
            _doorBuild = tiles ? RunLowered("TileScene", build) : System.Threading.Tasks.Task.Run(build);
            return;
        }
        _builtGeometryVersion = world.GeometryVersion;
        _lastDoorRebuildTicks = OpenFPS.Sound.AudioClockStamps.StampTicks(_clock);
        RecordDoorPoses(world);
        var built = System.Diagnostics.Stopwatch.StartNew();

        var boxes = AcousticBoxes.FromWorld(world);
        var terrains = world.TerrainSolids();
        var mapLeaves = OpeningGraph.LeavesOf(world);
        _lastSceneBoxes = boxes.Count;
        // A new map gets new scene objects; the old are retired, not rebuilt in place: the tracers may
        // still run on them, and freeing a native scene under a running trace is a crash.
        if (_saScene.IsBuilt)
        {
            long now = OpenFPS.Sound.RealTime.Ticks;
            _retiredScenes.Add((_saScene, now));
            _saScene = new SteamAudioScene(_saContext);
            if (_saListenerScene != null) { _retiredScenes.Add((_saListenerScene, now)); _saListenerScene = null; }
        }
        if (_saDebug)
            foreach (var b in boxes)
                Console.WriteLine($"[SABOX] center=({b.Center.X:F1},{b.Center.Y:F1},{b.Center.Z:F1}) size=({b.Size.X:F1},{b.Size.Y:F1},{b.Size.Z:F1}) mat={b.Material}");
        if (_embree)
        {
            if (_tileScenes != null) _retiredTileSets.Add((_tileScenes, OpenFPS.Sound.RealTime.Ticks));
            // On unless OPENFPS_TILE_SCENES=0. Off for a day (2026-10-06): the second pair of scenes, handed
            // over at the first door swing, traced as empty and every wall stopped occluding (Cody: traffic
            // heard inside Selby House). TileSceneSet's remarks say why; they now answer as the whole-scene
            // build does through any number of swings and tile changes (AudioLab --path-probe door=
            // swings=, --stream-walk stops=).
            _tileScenes = System.Environment.GetEnvironmentVariable("OPENFPS_TILE_SCENES") == "0" ? null : new TileSceneSet(_saContext, world.TileMetres, withVehicles: VehicleShells.Enabled(_lab)) { Lab = _lab };
            _acousticStore = _tileScenes == null ? new AcousticGeometry(world.TileMetres) : null;
            var (assembledFull, assembledListener) = ScenesFor(_saContext, _tileScenes, boxes, mapLeaves, terrains);
            _saScene.Dispose();
            _saScene = assembledFull;
            _saListenerScene?.Dispose();
            _saListenerScene = assembledListener;
            if (_tileScenes != null)
            {
                Console.WriteLine($"[AcousticWorker] {_tileScenes.TileCount} tile sub-scene(s) built in {_tileScenes.LastUpdateMs:F0} ms, assembled in {_tileScenes.LastAssembleMs:F1} ms.");
                var layers = _tileScenes.LayerPlan;
                Console.WriteLine($"[AcousticWorker] {layers.Constructions} construction(s) of layers in contact, {layers.Members.Count} layer(s), "
                                + $"{layers.Faces} face(s) ({layers.Milliseconds:F0} ms).");
            }
        }
        else
        {
            _acousticStore = new AcousticGeometry(world.TileMetres);
            _saScene.Build(boxes, terrains);
        }
        _enclosureWorld = GeometryFor(_tileScenes, _acousticStore, boxes, mapLeaves, terrains);
        _acoustics.PublishReflectionWorld(_enclosureWorld, world.Rooms);
        _routeTiles = new OpeningRoutes.TileCache();
        _saSceneMap = world.Rooms;
        if (_saScene.IsBuilt)
        {
            _saSim.SetScene(TracedDirect(_saScene));
            // The places traced (TracedReverbSet): from where the listener stands, and from the middle of
            // each other room heard. The listener's trace has no open ground (SteamAudioScene.WithoutOpenGround).
            if (!_embree)
            {
                _saListenerScene ??= new SteamAudioScene(_saContext);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var withoutGround = SteamAudioScene.WithoutOpenGround(boxes, new GroundHeights(terrains));
                _saListenerScene.Build(withoutGround);
                if (mapChanged)
                    Console.WriteLine($"[AcousticWorker] Listener trace scene: {boxes.Count - withoutGround.Count} open-ground slab(s) left out "
                                    + $"of {boxes.Count} ({sw.ElapsedMilliseconds} ms).");
            }
            Traced.Configure(_saContext, _saScene,
                _saListenerScene is { IsBuilt: true } ? _saListenerScene : null);
        }
        // The scene's own boxes, so diffraction and occlusion cannot disagree about what is there.
        _barrierBoxes = boxes;
        PublishRoutes(BuildRoutes(world, boxes, terrains, _enclosureWorld, _routeTiles, report: mapChanged));
        Console.WriteLine($"[AcousticWorker] Built Steam Audio scene from {boxes.Count} solid box colliders ({built.ElapsedMilliseconds} ms).");
    }

    /// <summary>
    /// What the room round the listener does to sound, every few ticks, from the enclosure survey's sphere
    /// of rays: its mean free path and absorption per band make the decay, so a carpeted half of a hall
    /// answers dull and short and the concrete half bright and long. Steam Audio's reflection stage, which
    /// this replaced, fitted a roofless box a longer tail than a roofed one (docs/COMMON_NOTES.md,
    /// "Reverberation").
    /// </summary>
    private void RunListenerReverb(Vector3 listener)
    {
        if (++_reverbTick % ReverbEveryNTicks != 0) return;

        var geometry = _enclosureWorld;
        var survey = geometry != null && TrianglesOn
            ? Enclosure.Look(listener, geometry)
            : Enclosure.Look(listener, EnclosureSolids());
        var (low, mid, high) = Enclosure.DecaySeconds(survey);

        _listenerEnclosure = survey.Enclosure;
        _listenerReverbMs = Math.Clamp(mid * 1000f, AcousticConstants.MinReverbDecayMs,
                                                    AcousticConstants.MaxReverbDecayMs);
        // The tilt is the audible half of a material: carpet takes the high band four times harder than
        // the low and sounds like cloth; concrete barely tilts and rings.
        _listenerHfDecayRatio = Math.Clamp(high / MathF.Max(0.01f, mid), 0.1f, 2.0f);
        _listenerLfDecayRatio = Math.Clamp(low / MathF.Max(0.01f, mid), 0.1f, 4.0f);
    }

    /// <summary>The scene's boxes for the enclosure measure, rebuilt only with the scene.</summary>
    private IReadOnlyList<Enclosure.Solid> EnclosureSolids()
    {
        var boxes = _barrierBoxes;
        if (ReferenceEquals(_enclosureSolidsFor, boxes)) return _enclosureSolids;
        var solids = new List<Enclosure.Solid>(boxes.Count);
        for (int i = 0; i < boxes.Count; i++)
            solids.Add(new Enclosure.Solid(boxes[i].Center, boxes[i].Size, boxes[i].Rotation, boxes[i].Material));
        _enclosureSolids = solids;
        _enclosureSolidsFor = boxes;
        return solids;
    }

    private object? _enclosureSolidsFor;
    private IReadOnlyList<Enclosure.Solid> _enclosureSolids = Array.Empty<Enclosure.Solid>();

    private IntPtr GetOrAcquireSource(int entityId)
    {
        if (_saSources.TryGetValue(entityId, out var s)) return s;
        IntPtr src = _saSim!.AcquireSource();
        if (src == IntPtr.Zero)
        {
            // A full pool lends out a source nobody asks about this tick: inputs are staged fresh every run,
            // so nothing is lost. First come, first served, the last sound to start (a door, a footstep) was
            // refused and heard through the hand-rolled tracer, the city's pool past 64 within five seconds.
            int victim = PickSourceToReclaim(_saSources, _saLastSeen, _served);
            if (victim != int.MinValue && _saSources.Remove(victim, out src))
            {
                _saLastSeen.Remove(victim);   // its last result stays in _results until it asks again
                // Handed on clean, as a released one is: nothing of the last owner's goes with it.
                _saSim.ClearSource(src);
                if (TraceProvenance) _lentFrom[entityId] = victim;
            }
            else
                return IntPtr.Zero;
        }
        _saSources[entityId] = src;
        return src;
    }

    /// <summary>The first <paramref name="capacity"/> in line, the line headed by last tick's turned-away,
    /// so nobody is turned away two ticks running.</summary>
    internal static void Serve(IEnumerable<int> line, int capacity, HashSet<int> served)
    {
        served.Clear();
        foreach (int id in line)
        {
            if (served.Count >= capacity) break;
            served.Add(id);
        }
    }

    /// <summary>The held source that has gone longest without a request and is not wanted this tick,
    /// or <see cref="int.MinValue"/> when every held source is wanted now.</summary>
    internal static int PickSourceToReclaim<TSrc, TReq>(IReadOnlyDictionary<int, TSrc> held,
        IReadOnlyDictionary<int, long> lastSeen, IReadOnlyDictionary<int, TReq> wantedThisTick)
        => PickSourceToReclaim(held, lastSeen, wantedThisTick.ContainsKey);

    /// <summary>The same, for the sources served this tick (RunSteamAudio).</summary>
    internal static int PickSourceToReclaim<TSrc>(IReadOnlyDictionary<int, TSrc> held,
        IReadOnlyDictionary<int, long> lastSeen, IReadOnlySet<int> servedThisTick)
        => PickSourceToReclaim(held, lastSeen, servedThisTick.Contains);

    private static int PickSourceToReclaim<TSrc>(IReadOnlyDictionary<int, TSrc> held,
        IReadOnlyDictionary<int, long> lastSeen, Func<int, bool> wantedThisTick)
    {
        int victim = int.MinValue;
        long oldest = long.MaxValue;
        foreach (var kv in held)
        {
            if (wantedThisTick(kv.Key)) continue;
            long seen = lastSeen.TryGetValue(kv.Key, out long t) ? t : long.MinValue;
            if (seen < oldest || victim == int.MinValue) { oldest = seen; victim = kv.Key; }
        }
        return victim;
    }

    private void EvictStaleSources(long now)
    {
        _evictScratch ??= new List<int>();
        _evictScratch.Clear();
        foreach (var kv in _saLastSeen)
            if (now - kv.Value > SaSourceTtlMs) _evictScratch.Add(kv.Key);

        foreach (int id in _evictScratch)
        {
            if (_saSources.TryGetValue(id, out var src))
            {
                _saSim!.ClearSource(src); // stop tracing it
                _saSim.ReleaseSource(src);
                _saSources.Remove(id);
            }
            _saLastSeen.Remove(id);
            _saDebugLastPrint.Remove(id);
            _results.TryRemove(id, out _);
            _routeCache.Forget(id);
        }
    }

    public void Dispose()
    {
        Stop(int.MaxValue);
        Free();
    }

    private bool _stopped, _freed, _stoppedClean;

    /// <summary>Stops the worker thread and waits for the scene builds and the hand-over of rebuilds; frees
    /// nothing, because the mixer may still read the traces. True when all of it stopped in <paramref name="waitMs"/>.</summary>
    internal bool Stop(int waitMs)
    {
        if (_stopped) return _stoppedClean;
        _stopped = true;
        _cts.Cancel();
        _stopRequested = true;
        _requested.Set();
        bool ok = OpenFPS.Audio.Core.Shutdown.Join(_workerThread, "AcousticWorkerThread", waitMs == int.MaxValue ? Timeout.Infinite : waitMs);
        // A pool job in a step finishes it; one not yet running finds the stop first and touches nothing.
        if (_pooled)
        {
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (Volatile.Read(ref _stepping) != 0 && (waitMs == int.MaxValue || waited.ElapsedMilliseconds < waitMs)) Thread.Sleep(1);
            if (Volatile.Read(ref _stepping) != 0) { ok = false; Serilog.Log.Warning("Audio shutdown: the acoustic worker's pool job did not stop within {Ms} ms.", waitMs); }
        }
        // Both touch scenes: the scene build and the rebuild handed to the tracers.
        ok &= OpenFPS.Audio.Core.Shutdown.Wait(_doorBuild, "Scene build", waitMs == int.MaxValue ? Timeout.Infinite : waitMs);
        _stoppedClean = ok;
        return ok;
    }

    /// <summary>Frees the traces, the Steam Audio simulator, scenes and context. Once only, and only after
    /// <see cref="Stop"/> found everything stopped: past a thread that did not stop, they are left to the process.</summary>
    internal void Free()
    {
        if (_freed) return;
        _freed = true;
        if (!_stopped) Stop(int.MaxValue);
        if (!_stoppedClean)
        {
            Serilog.Log.Warning("Audio shutdown: the acoustic worker's Steam Audio objects are left to the process exit, a thread using them did not stop.");
            return;
        }
        Traced.Release();
        // A build that finished after the last swap: its scenes were never handed to anyone.
        if (_doorBuild is { IsCompletedSuccessfully: true } built)
        {
            var (full, listener, _, _, _, _) = built.Result;
            full.Dispose(); listener.Dispose();
        }
        _doorBuild = null;
        if (_saSim != null) { _saSim.Dispose(); _saSim = null; }
        if (_saScene != null) { _saScene.Dispose(); _saScene = null; }
        foreach (var (retired, _) in _retiredScenes) retired.Dispose();
        _retiredScenes.Clear();
        if (_saListenerScene != null) { _saListenerScene.Dispose(); _saListenerScene = null; }
        _tileScenes?.Dispose(); _tileScenes = null;
        foreach (var (set, _) in _retiredTileSets) set.Dispose();
        _retiredTileSets.Clear();
        if (_saContext != IntPtr.Zero) Phonon.iplContextRelease(ref _saContext);

        _cts.Dispose();
    }
}
