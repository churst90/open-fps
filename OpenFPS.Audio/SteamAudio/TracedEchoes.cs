using System.Numerics;
using System.Runtime.InteropServices;
using Thread = System.Threading.Thread;
using FMOD;
using OpenFPS.Audio.Fmod;   // DspCallback.UserData
using OpenFPS.Native.SteamAudio;

namespace OpenFPS.Audio.SteamAudio;

/// <summary>
/// The echoes of a few sources, traced from where each one actually is: one simulator with a source per
/// traced sound, the rays from the listener collecting every order of reflection back to each source,
/// refreshed several times a second. A traced source's reverberation is all its own: its send to the
/// shared tail is cut and no mirror-image echoes are made (the provider's UpdateTracedEchoes).
///
/// The listener's trace (TracedReverb) is wrong for the early part, which is all about where a source
/// is; mirror images per engine jumped from facade to facade as a train moved ("I hear the reflections
/// bounce around from one building to another"). Only the loudest few sustained sources at the ear are
/// traced, as many as the mixer's headroom allows.
///
/// Two banks of sources, traced in turn: a trace is a Monte Carlo estimate, a different fine pattern
/// each time, and swapped inside one 23 ms block it was heard as the reflections "jumping and cutting
/// out a little bit". Each IR is replaced only while the mix has it faded out. Both banks are in one
/// simulator: a second simulator on the same scene traced nothing (--traced-echoes). The bank not
/// being refreshed gets no simulation flags and keeps its IR.
/// </summary>
internal sealed class TracedEchoes : IDisposable
{
    public const int MaxSources = 6;
    public const float DurationSeconds = 1.5f;
    /// <summary>The game's ambisonic order: the direction of each reflection to first order.</summary>
    public const int Order = 1;
    public const int Channels = (Order + 1) * (Order + 1);
    /// <summary>This tracer's order (the game's unless the lab asks for another, LabLevers.EchoOrder) and
    /// its channels: the rigs that play its IRs are made for it.</summary>
    public int TraceOrder { get; }
    public int TraceChannels => (TraceOrder + 1) * (TraceOrder + 1);
    /// <summary>Rays and bounces per trace. The rays are shot once from the listener and serve every
    /// source; each bounce is then checked for a line of sight to each source.</summary>
    private const int Rays = 4096, Bounces = 32;
    /// <summary>How often: a car at 15 m/s moves two metres in this time, and the effect crossfades
    /// between one IR and the next.</summary>
    private const int RefreshMs = 125;

    public IntPtr Context { get; }
    public int SampleRate { get; }
    public int FrameSize { get; }
    public int IrSize => (int)(DurationSeconds * SampleRate);

    private const int Banks = 2;
    private IntPtr _simulator;
    private readonly IntPtr[,] _sources = new IntPtr[Banks, MaxSources];
    private readonly bool[] _added = new bool[MaxSources];
    private readonly bool[] _dirtyBank = new bool[Banks];
    private int _nextBank;
    /// <summary>The bank traced most recently: the mix crossfades towards it. -1 before the first.</summary>
    public volatile int NewestBank = -1;
    /// <summary>
    /// How many times each bank has been traced. A Steam Audio IR update goes only to the first effect
    /// that reads it after the trace (measured), so a rig notes these when attached and fades to a bank
    /// only once it has moved on.
    /// </summary>
    public readonly int[] BankGeneration = new int[Banks];
    /// <summary>How long the mix takes to cross from one bank to the other, seconds: just under the
    /// refresh, so each crossfade is finished before the bank faded out is traced again.</summary>
    public const float CrossfadeSeconds = RefreshMs * 0.001f * 0.85f;
    private readonly bool[] _inUse = new bool[MaxSources];
    private readonly Vector3[] _at = new Vector3[MaxSources];
    /// <summary>
    /// Two locks, and the game thread only takes the first: <c>_gate</c> guards the requests and is held
    /// for microseconds; <c>_simGate</c> guards the simulator for a whole trace. With one lock every
    /// per-frame SetSource waited out the trace (TracedReverb.SetListener: 680 ms stalls).
    /// </summary>
    private readonly object _gate = new();
    private readonly object _simGate = new();
    private readonly bool[] _pendingAdd = new bool[MaxSources];
    // The loop thread's copy of the requests, so the trace runs without holding _gate.
    private readonly Vector3[] _atSnap = new Vector3[MaxSources];
    private readonly bool[] _addSnap = new bool[MaxSources];
    private Thread? _thread;
    private volatile bool _running;
    // Pooled: a host started the WorkPool, so a trace is a Trace job of the pool, due again a refresh after it ends,
    // and the simulator has one thread (the worker running the job). Not pooled (tests, labs that never started a
    // pool): a thread of its own and a simulator of two, as before.
    private readonly bool _pooled;
    private System.Threading.Timer? _timer;
    private long _dueAt, _stepStart, _busyTicks;
    private int _phase, _jobBank;
    private bool _jobAny;
    private Vector3 _jobListener;
    private Vector3 _listener;
    private bool _haveScene;

    public int Runs;
    public double LastRunMs;

    // What the lab reports for every tracer in the process (--busy-street): traces made, the wall time they held a thread,
    // and how stale an answer is when it lands, from the moment the tracer was due (the rest ended) to the moment the
    // trace finished, so any wait for a thread counts. Ticks of Stopwatch.
    private static long _statRuns, _statBusyTicks, _statAgeTicks, _statAgeMaxTicks;

    /// <summary>Traces, their total thread time and their answers' age, since the process began (or <see cref="ResetStats"/>).</summary>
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
    /// <summary>How long the tracer rests between traces; a test slows it to hold an IR still.</summary>
    private readonly int _refreshMs;

    /// <summary>A simulator of its own on <paramref name="context"/>, at <paramref name="sampleRate"/>
    /// (0: MixerQuality.DefaultRate; the mixer's is TracedReverbSet.MixerRate) in blocks of <paramref name="frameSize"/>.</summary>
    public TracedEchoes(IntPtr context, int sampleRate = 0, int frameSize = 1024, int order = Order, int refreshMs = RefreshMs)
    {
        _refreshMs = refreshMs;
        _pooled = OpenFPS.Native.Platform.WorkPool.IsStarted;
        if (sampleRate <= 0) sampleRate = OpenFPS.Audio.Fmod.MixerQuality.DefaultRate;
        Context = context; SampleRate = sampleRate; FrameSize = frameSize; TraceOrder = Math.Clamp(order, 1, 3);
        var s = new Phonon.IPLSimulationSettings
        {
            flags = Phonon.IPL_SIMULATIONFLAGS_REFLECTIONS,
            sceneType = SteamAudioScene.TypeFor(context),
            reflectionType = Phonon.IPL_REFLECTIONEFFECTTYPE_CONVOLUTION,
            maxNumOcclusionSamples = 16, maxNumRays = Rays, numDiffuseSamples = 32,
            maxDuration = DurationSeconds, maxOrder = TraceOrder, maxNumSources = MaxSources * Banks, numThreads = _pooled ? 1 : 2,
            rayBatchSize = 16, numVisSamples = 4, samplingRate = sampleRate, frameSize = frameSize,
        };
        if (Phonon.iplSimulatorCreate(context, ref s, out _simulator) != Phonon.IPL_STATUS_SUCCESS)
            _simulator = IntPtr.Zero;
    }

    public bool IsValid => _simulator != IntPtr.Zero;

    /// <summary>True from the first scene until disposal: the mix plays a rig's echoes only while its
    /// tracer is live.</summary>
    public bool IsLive => _live;
    private volatile bool _live;

    public void SetScene(SteamAudioScene scene)
    {
        if (!IsValid || !scene.IsBuilt) return;
        lock (_simGate)
        {
            Phonon.iplSimulatorSetScene(_simulator, scene.Handle);
            for (int b = 0; b < Banks; b++)
                for (int i = 0; i < MaxSources; i++)
                {
                    if (_sources[b, i] != IntPtr.Zero) continue;
                    var ss = new Phonon.IPLSourceSettings { flags = Phonon.IPL_SIMULATIONFLAGS_REFLECTIONS };
                    if (Phonon.iplSourceCreate(_simulator, ref ss, out IntPtr src) == Phonon.IPL_STATUS_SUCCESS)
                        _sources[b, i] = src;
                }
            Phonon.iplSimulatorCommit(_simulator);
            _haveScene = true;
        }
        if (_pooled)
        {
            if (_timer == null)
            {
                _running = true;
                _timer = new System.Threading.Timer(static o => ((TracedEchoes)o!).Due(), this, 0, Timeout.Infinite);
            }
        }
        else if (_thread == null)
        {
            _running = true;
            _thread = new Thread(Loop) { IsBackground = true, Name = "TracedEchoes", Priority = ThreadPriority.BelowNormal };
            _thread.Start(); OpenFPS.Audio.Core.Shutdown.Started(_thread);
        }
        _live = true;
    }

    /// <summary>A free slot for a source, or -1. Game thread.</summary>
    public int Acquire(Vector3 at)
    {
        lock (_gate)
        {
            for (int i = 0; i < MaxSources; i++)
            {
                if (_inUse[i] || _sources[0, i] == IntPtr.Zero || _sources[1, i] == IntPtr.Zero) continue;
                _inUse[i] = true; _at[i] = at;
                // Added to the simulator by the trace thread, before its next run: adding needs the
                // simulator, and the simulator may be mid-trace.
                if (!_added[i]) _pendingAdd[i] = true;
                return i;
            }
            return -1;
        }
    }

    /// <summary>Gives a slot back. Its source stays in the simulator (adding and removing needs a
    /// commit) and is parked far below the map, where nothing reaches it.</summary>
    public void Release(int slot)
    {
        if (slot < 0 || slot >= MaxSources) return;
        lock (_gate) { _inUse[slot] = false; _at[slot] = new Vector3(0f, -10000f, 0f); }
    }

    public void SetSource(int slot, Vector3 at) { if (slot >= 0 && slot < MaxSources) lock (_gate) _at[slot] = at; }
    public void SetListener(Vector3 at) { lock (_gate) _listener = at; }

    private void Loop()
    {
        // Priority = BelowNormal is a placebo on Linux; nice the thread so tracing loses to the mixer.
        OpenFPS.Native.Platform.BackgroundPriority.LowerThisThread("TracedEchoes");
        while (_running)
        {
            try
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                int bank = _nextBank;
                SnapshotRequests(out bool any, out Vector3 listener);
                bool ran = false;
                lock (_simGate)
                {
                    if (Prepare(bank, any, listener)) { Phonon.iplSimulatorRunReflections(_simulator); ran = true; }
                }
                if (ran) Publish(bank, t0, t0, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
            }
            catch (Exception ex) { Serilog.Log.Warning(ex, "Traced echoes: a trace failed."); }
            Thread.Sleep(_refreshMs);
        }
    }

    /// <summary>Pooled: the refresh has passed, so the next trace is queued. A timer's callback, which only queues.</summary>
    private void Due()
    {
        if (!_running) return;
        _dueAt = System.Diagnostics.Stopwatch.GetTimestamp();
        _phase = 0;
        if (!OpenFPS.Native.Platform.WorkPool.Current.SubmitSteps(OpenFPS.Native.Platform.JobClass.Trace, PoolStep, name: "Traced echoes")) _running = false;
    }

    /// <summary>
    /// A trace as two steps, each one lease of the pool: the requests, the sources added and every input set (a few
    /// milliseconds), then the one RunReflections call, which Steam Audio cannot cut and which is the unit of the job.
    /// Between them the pool may serve a Query job. The next trace is due a refresh after this one ends, as the thread
    /// slept after each.
    /// </summary>
    private bool PoolStep()
    {
        bool more = false;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            if (!_running) return false;
            if (_phase == 0)
            {
                _stepStart = t0; _busyTicks = 0;
                _jobBank = _nextBank;
                SnapshotRequests(out _jobAny, out _jobListener);
                bool ready;
                lock (_simGate) ready = _running && Prepare(_jobBank, _jobAny, _jobListener);
                if (ready) { _phase = 1; more = true; }
            }
            else
            {
                bool ran = false;
                lock (_simGate)
                {
                    if (_running && _simulator != IntPtr.Zero) { Phonon.iplSimulatorRunReflections(_simulator); ran = true; }
                }
                _phase = 0;
                if (ran)
                {
                    long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                    Publish(_jobBank, _stepStart, _dueAt, _busyTicks + (t1 - t0));
                }
            }
        }
        catch (Exception ex) { Serilog.Log.Warning(ex, "Traced echoes: a trace failed."); _phase = 0; more = false; }
        if (more) { _busyTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0; return true; }
        // Due again a refresh after this one ends, which is also what a trace that found nothing to do waits.
        try { if (_running) _timer?.Change(_refreshMs, Timeout.Infinite); } catch (ObjectDisposedException) { }
        return false;
    }

    /// <summary>Copies the game thread's requests so the trace runs without holding <c>_gate</c>.</summary>
    private void SnapshotRequests(out bool any, out Vector3 listener)
    {
        any = false;
        lock (_gate)
        {
            for (int i = 0; i < MaxSources; i++)
            {
                any |= _inUse[i];
                _atSnap[i] = _at[i];
                _addSnap[i] = _pendingAdd[i];
                _pendingAdd[i] = false;
            }
            listener = _listener;
        }
    }

    /// <summary>Caller holds <c>_simGate</c>. Adds new sources and sets every input; false if there is nothing to trace.</summary>
    private bool Prepare(int bank, bool any, Vector3 listener)
    {
        if (!_haveScene || !any || _simulator == IntPtr.Zero) return false;
        IntPtr sim = _simulator;
        bool added = false;
        for (int i = 0; i < MaxSources; i++)
        {
            if (!_addSnap[i] || _added[i]) continue;
            for (int b = 0; b < Banks; b++) Phonon.iplSourceAdd(_sources[b, i], sim);
            added = true;
        }
        if (added || _dirtyBank[0]) { Phonon.iplSimulatorCommit(sim); _dirtyBank[0] = false; }
        for (int i = 0; i < MaxSources; i++) if (_addSnap[i]) _added[i] = true;
        for (int i = 0; i < MaxSources; i++)
        {
            if (!_added[i]) continue;
            for (int b = 0; b < Banks; b++)
            {
                var inputs = new Phonon.IPLSimulationInputs
                {
                    // The bank being refreshed is traced; the other keeps its IR.
                    flags = b == bank ? Phonon.IPL_SIMULATIONFLAGS_REFLECTIONS : 0,
                    source = Coord(_atSnap[i]),
                    reverbScale0 = 1f, reverbScale1 = 1f, reverbScale2 = 1f,
                };
                Phonon.iplSourceSetInputs(_sources[b, i], Phonon.IPL_SIMULATIONFLAGS_REFLECTIONS, ref inputs);
            }
        }
        var shared = new Phonon.IPLSimulationSharedInputs
        {
            listener = Coord(listener), numRays = Rays, numBounces = Bounces,
            duration = DurationSeconds, order = TraceOrder, irradianceMinDistance = 1.0f,
        };
        Phonon.iplSimulatorSetSharedInputs(sim, Phonon.IPL_SIMULATIONFLAGS_REFLECTIONS, ref shared);
        return true;
    }

    /// <summary>A trace has finished: its bank is the newest and the other is next. <paramref name="busy"/> is the thread time it took.</summary>
    private void Publish(int bank, long started, long due, long busy)
    {
        Interlocked.Increment(ref BankGeneration[bank]);
        NewestBank = bank;
        _nextBank = bank ^ 1;
        long end = System.Diagnostics.Stopwatch.GetTimestamp();
        LastRunMs = (end - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        Tally(busy, end - due);
        Runs++;
    }

    /// <summary>The latest IR for a slot. Mixer thread; Steam Audio double-buffers it.</summary>
    public bool TryGetParams(int slot, int bank, out Phonon.IPLReflectionEffectParams p)
    {
        p = default;
        if (slot < 0 || slot >= MaxSources || bank < 0 || bank >= Banks || _sources[bank, slot] == IntPtr.Zero || !_added[slot]) return false;
        var outs = new Phonon.IPLSimulationOutputs();
        Phonon.iplSourceGetOutputs(_sources[bank, slot], Phonon.IPL_SIMULATIONFLAGS_REFLECTIONS, ref outs);
        p = outs.reflections;
        if (p.ir == IntPtr.Zero) return false;
        p.type = Phonon.IPL_REFLECTIONEFFECTTYPE_CONVOLUTION;
        p.numChannels = TraceChannels;
        p.irSize = IrSize;
        return true;
    }

    private static Phonon.IPLCoordinateSpace3 Coord(Vector3 origin) => new()
    {
        right = new Phonon.IPLVector3 { x = 1, y = 0, z = 0 },
        up = new Phonon.IPLVector3 { x = 0, y = 1, z = 0 },
        ahead = new Phonon.IPLVector3 { x = 0, y = 0, z = -1 },
        origin = Phonon.World(origin),
    };

    public void Dispose()
    {
        _running = false;
        _timer?.Dispose();
        OpenFPS.Audio.Core.Shutdown.Join(_thread, "TracedEchoes thread", 2000);
        _live = false;
        lock (_simGate)
        lock (_gate)
        {
            for (int b = 0; b < Banks; b++)
            {
                for (int i = 0; i < MaxSources; i++)
                {
                    IntPtr src = _sources[b, i];
                    if (src == IntPtr.Zero) continue;
                    if (_added[i]) Phonon.iplSourceRemove(src, _simulator);
                    Phonon.iplSourceRelease(ref src);
                    _sources[b, i] = IntPtr.Zero;
                }
            }
            if (_simulator != IntPtr.Zero) Phonon.iplSimulatorRelease(ref _simulator);
        }
    }
}

/// <summary>
/// One traced source's two stages on its own channel, made once and moved from voice to voice: a capture
/// at the head of the chain, which passes the voice through and keeps this block at the source's level,
/// and a mix at the tail, after the HRTF, which plays it through the source's traced IR, decodes it round
/// the head and adds it. Both run in the same block, head first, so the echoes are not late (the
/// mirror-image echoes read their source two blocks behind: EngineEchoState.MinDelayBlocks).
/// </summary>
internal sealed class TracedEchoRig : IGuardedUnit, ITailJob
{
    public NonFiniteUnit Guard { get; } = new();
    /// <summary>After a non-finite block: both convolutions start again on the next one.</summary>
    public void ResetAfterFault()
    {
        NeedsReset = true;
        // Offloaded, the worker owns the blend: the reset it is handed clears it.
        if (!Offload) Blend = -1f;
    }

    public int FrameSize;
    public IntPtr WorkerContext, ProviderContext;
    public IntPtr Effect, EffectB, Decode, Hrtf;
    public Phonon.IPLAudioBuffer Mono, Ambi, AmbiB, Stereo;
    public float[] Capture = Array.Empty<float>(), StereoScratch = Array.Empty<float>();
    public float[] AmbiScratchA = Array.Empty<float>(), AmbiScratchB = Array.Empty<float>();
    /// <summary>Where the crossfade stands: 0 all bank A, 1 all bank B. Mixer thread only.</summary>
    public float Blend = -1f;
    /// <summary>Each bank's generation when the rig was given its slot (TracedEchoes.BankGeneration).</summary>
    public readonly int[] AttachGeneration = new int[2];
    public float SampleRate = OpenFPS.Audio.Fmod.MixerQuality.DefaultRate;
    /// <summary>The order the rig's buffers and decode were made for: it plays only a tracer of that order.</summary>
    public int Order = TracedEchoes.Order;
    public Phonon.IPLCoordinateSpace3 Orientation;
    public FMOD.DSP CaptureDsp, MixDsp;
    public GCHandle Handle;

    /// <summary>The tracer the rig's slot is in. Game thread writes, before <see cref="Slot"/>.</summary>
    public volatile TracedEchoes? Echoes;
    /// <summary>The slot in <see cref="Echoes"/>, -1 when the rig is idle. Game thread writes.</summary>
    public volatile int Slot = -1;
    /// <summary>Gain from the voice's raw samples to the source's level at a metre, the reference the
    /// trace's paths are attenuated from. Game thread writes.</summary>
    public volatile float InputGain;
    /// <summary>The gain the capture's last block ended on (mixer thread); below zero when a new voice
    /// takes the rig, so its first block starts at its own gain.</summary>
    public volatile float LastInputGain = -1f;
    /// <summary>Set by the capture, cleared by the mix: the mix only plays a block captured this block.</summary>
    public volatile bool Fresh;
    /// <summary>The effect's convolution tail belongs to the last voice; the mix resets it on its
    /// first block with a new one.</summary>
    public volatile bool NeedsReset;
    public volatile float InRms, OutRms;

    /// <summary>
    /// The convolution and the decode run on a TailWorkers thread, a block behind (OPENFPS_OFFMIX_REST=0 keeps
    /// them on the mixer, in the block they are captured in). Set by <see cref="StartOffload"/> before the rig is used.
    /// </summary>
    public bool Offload;
    private const int Slots = 4;
    private float[][]? _jIn, _jOut;                   // per slot: the captured block in, the stereo answer out
    private TracedEchoes?[]? _jEchoes;
    private int[]? _jSlot, _jGen0, _jGen1;
    private bool[]? _jReset, _jProduced;
    private Phonon.IPLCoordinateSpace3[]? _jOri;
    private float[]? _jRms;
    private int _nSubmitted, _nPlayed;                // mixer's
    private int _submittedV, _completedV;             // published to the worker, and back
    private bool _wReset;                             // worker's

    /// <summary>Makes the slots and puts the rig where a worker finds it. Not from the mixer thread.</summary>
    public void StartOffload()
    {
        _jIn = new float[Slots][]; _jOut = new float[Slots][];
        for (int i = 0; i < Slots; i++) { _jIn[i] = new float[FrameSize]; _jOut[i] = new float[FrameSize * 2]; }
        _jEchoes = new TracedEchoes?[Slots]; _jSlot = new int[Slots]; _jGen0 = new int[Slots]; _jGen1 = new int[Slots];
        _jReset = new bool[Slots]; _jProduced = new bool[Slots]; _jOri = new Phonon.IPLCoordinateSpace3[Slots]; _jRms = new float[Slots];
        Offload = true;
        TailWorkers.Register(this);
    }

    /// <summary>Offloaded: this block's capture goes to the worker. Mixer thread: a copy, no wait.</summary>
    public void Submit(TracedEchoes echoes)
    {
        if (_nSubmitted - Volatile.Read(ref _completedV) >= Slots)
        {
            // The worker is four blocks behind: this block goes unanswered.
            TailWorkers.CountLate();
            return;
        }
        int s = _nSubmitted % Slots;
        Array.Copy(Capture, _jIn![s], FrameSize);
        _jEchoes![s] = echoes; _jSlot![s] = Slot;
        _jGen0![s] = AttachGeneration[0]; _jGen1![s] = AttachGeneration[1];
        _jOri![s] = Orientation;
        // A new voice's first block: the worker forgets the last voice's tail before it.
        _jReset![s] = NeedsReset; NeedsReset = false;
        _nSubmitted++;
        Volatile.Write(ref _submittedV, _nSubmitted);
    }

    /// <summary>Offloaded: gives up the answer in flight (a voice was taken off the rig, or a new one put on).</summary>
    public void Discard() { if (Offload) _nPlayed = _nSubmitted; }

    /// <summary>Offloaded: adds the answer to the block handed over last time into the block, if the worker has
    /// it; if not, that is counted and the block is left as it is, never a click. Mixer thread.</summary>
    public unsafe void PlayPending(float* o, int outCh, int n)
    {
        if (_nPlayed >= _nSubmitted) return;
        int t = _nSubmitted - 1;
        _nPlayed = _nSubmitted;
        if (t >= Volatile.Read(ref _completedV)) { TailWorkers.CountLate(); return; }
        int s = t % Slots;
        if (!_jProduced![s]) return;
        var st = _jOut![s];
        for (int k = 0; k < n; k++)
        {
            float l = st[k * 2], r = st[k * 2 + 1];
            if (outCh >= 2) { o[k * outCh] += l; o[k * outCh + 1] += r; }
            else o[k] += 0.5f * (l + r);
        }
        OutRms = _jRms![s];
    }

    /// <summary>Worker thread: the next handed-over block's convolutions.</summary>
    public bool TryRun()
    {
        int done = Volatile.Read(ref _completedV);
        if (done >= Volatile.Read(ref _submittedV)) return false;
        int s = done % Slots;
        _wReset |= _jReset![s];
        bool produced = false; float rms = 0f;
        var echoes = _jEchoes![s];
        if (echoes != null)
        {
            produced = Render(echoes, _jSlot![s], _jGen0![s], _jGen1![s], _jOri![s], _wReset, _jIn![s], _jOut![s], out rms, out bool resetDone);
            if (resetDone) _wReset = false;
        }
        _jProduced![s] = produced; _jRms![s] = rms;
        _jEchoes[s] = null;
        Volatile.Write(ref _completedV, done + 1);
        return true;
    }

    /// <summary>Tests and the lab: waits until the worker has answered everything handed over.</summary>
    public void Drain()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (Volatile.Read(ref _completedV) < _nSubmitted && sw.ElapsedMilliseconds < 5000) Thread.Sleep(0);
    }

    /// <summary>
    /// The block's echoes: the captured <paramref name="capture"/> through both banks' IRs, crossfaded, and
    /// decoded round the head into <paramref name="stereo"/> (interleaved). False when there is nothing to play
    /// yet. One thread at a time: the mixer inline, the worker offloaded.
    /// </summary>
    public bool Render(TracedEchoes echoes, int slot, int gen0, int gen1, in Phonon.IPLCoordinateSpace3 orientation, bool reset,
                       float[] capture, float[] stereo, out float rms, out bool resetDone)
    {
        int n = FrameSize;
        rms = 0f; resetDone = false;
        int newest = echoes.NewestBank;
        bool haveA = echoes.TryGetParams(slot, 0, out var pa);
        bool haveB = echoes.TryGetParams(slot, 1, out var pb);
        if (!haveA && !haveB) return false;
        // A bank not traced since this rig took the slot has given this rig nothing yet.
        bool readyA = haveA && Volatile.Read(ref echoes.BankGeneration[0]) > gen0;
        bool readyB = haveB && Volatile.Read(ref echoes.BankGeneration[1]) > gen1;
        if (reset)
        {
            Phonon.iplReflectionEffectReset(Effect);
            Phonon.iplReflectionEffectReset(EffectB);
            resetDone = true;
            Blend = -1f;
        }
        Phonon.iplAudioBufferDeinterleave(WorkerContext, capture, ref Mono);
        // Towards the bank traced last; a bank without an IR yet is not faded to.
        float target = newest == 1 ? 1f : 0f;
        if (!readyA && !readyB)
        {
            // Keep both convolutions fed so their histories are whole when they are faded to.
            if (haveA) Phonon.iplReflectionEffectApply(Effect, ref pa, ref Mono, ref Ambi, IntPtr.Zero);
            if (haveB) Phonon.iplReflectionEffectApply(EffectB, ref pb, ref Mono, ref AmbiB, IntPtr.Zero);
            return false;
        }
        if (!readyA) target = 1f; else if (!readyB) target = 0f;
        if (Blend < 0f) Blend = target;

        int ach = echoes.TraceChannels;
        float step = 1f / MathF.Max(1f, TracedEchoes.CrossfadeSeconds * SampleRate);
        float b0 = Blend;
        bool moving = MathF.Abs(target - b0) > 1e-6f;
        // Both banks run every block, faded out or not: a convolution left idle would come back
        // without its last second and a half of tail, a dip at every crossfade.
        float bEnd = moving ? (target > b0 ? MathF.Min(target, b0 + step * n) : MathF.Max(target, b0 - step * n)) : b0;
        bool needA = haveA, needB = haveB;
        if (needA) Phonon.iplReflectionEffectApply(Effect, ref pa, ref Mono, ref Ambi, IntPtr.Zero);
        if (needB) Phonon.iplReflectionEffectApply(EffectB, ref pb, ref Mono, ref AmbiB, IntPtr.Zero);
        if (needA && needB)
        {
            Phonon.iplAudioBufferInterleave(WorkerContext, ref Ambi, AmbiScratchA);
            Phonon.iplAudioBufferInterleave(WorkerContext, ref AmbiB, AmbiScratchB);
            var xa = AmbiScratchA; var xb = AmbiScratchB;
            float bl = b0;
            for (int k = 0; k < n; k++)
            {
                if (moving) bl = target > bl ? MathF.Min(target, bl + step) : MathF.Max(target, bl - step);
                for (int c = 0; c < ach; c++) xa[k * ach + c] = xa[k * ach + c] * (1f - bl) + xb[k * ach + c] * bl;
            }
            Phonon.iplAudioBufferDeinterleave(WorkerContext, xa, ref Ambi);
        }
        else if (needB && !needA)
        {
            Phonon.iplAudioBufferInterleave(WorkerContext, ref AmbiB, AmbiScratchB);
            Phonon.iplAudioBufferDeinterleave(WorkerContext, AmbiScratchB, ref Ambi);
        }
        Blend = bEnd;
        var dp = new Phonon.IPLAmbisonicsDecodeEffectParams
        {
            order = echoes.TraceOrder, hrtf = Hrtf, orientation = orientation, binaural = Phonon.IPL_TRUE,
        };
        Phonon.iplAmbisonicsDecodeEffectApply(Decode, ref dp, ref Ambi, ref Stereo);
        Phonon.iplAudioBufferInterleave(ProviderContext, ref Stereo, stereo);
        double sum = 0;
        for (int k = 0; k < n; k++)
        {
            float l = stereo[k * 2], r = stereo[k * 2 + 1];
            sum += l * (double)l + r * (double)r;
        }
        rms = (float)Math.Sqrt(sum / (2 * n));
        return true;
    }
}


internal static class TracedEchoDsp
{
    private static readonly FMOD.DSP_READ_CALLBACK _capture = CaptureRead, _mix = MixRead;
    private static int _nonFiniteCapture, _nonFiniteMix;

    public static RESULT Create(FMOD.System system, TracedEchoRig rig)
    {
        rig.Handle = GCHandle.Alloc(rig);
        var c = new FMOD.DSP_DESCRIPTION { pluginsdkversion = FMOD.VERSION.number, numinputbuffers = 1, numoutputbuffers = 1, read = _capture };
        RESULT r = system.createDSP(ref c, out rig.CaptureDsp);
        if (r != RESULT.OK) return r;
        rig.CaptureDsp.setUserData(GCHandle.ToIntPtr(rig.Handle));
        var m = new FMOD.DSP_DESCRIPTION { pluginsdkversion = FMOD.VERSION.number, numinputbuffers = 1, numoutputbuffers = 1, read = _mix };
        r = system.createDSP(ref m, out rig.MixDsp);
        if (r != RESULT.OK) return r;
        rig.MixDsp.setUserData(GCHandle.ToIntPtr(rig.Handle));
        return RESULT.OK;
    }

    private static TracedEchoRig? RigOf(ref DSP_STATE st)
    {
        IntPtr u = DspCallback.UserData(ref st);
        return u != IntPtr.Zero && GCHandle.FromIntPtr(u).Target is TracedEchoRig r ? r : null;
    }

    private static RESULT CaptureRead(ref DSP_STATE dsp_state, IntPtr inbuffer, IntPtr outbuffer, uint length, int inchannels, ref int outchannels)
    {
        long profiled = MixerProfile.Start();
        try
        {
            var r = CaptureReadCore(ref dsp_state, inbuffer, outbuffer, length, inchannels, ref outchannels);
            NonFinite.After(ref dsp_state, outbuffer, length, inchannels, outchannels, "traced echo's capture (the voice it rides on)", ref _nonFiniteCapture);
            return r;
        }
        finally { MixerProfile.Stop(MixerProfile.Kind.TracedEchoes, profiled); }
    }

    private static RESULT MixRead(ref DSP_STATE dsp_state, IntPtr inbuffer, IntPtr outbuffer, uint length, int inchannels, ref int outchannels)
    {
        long profiled = MixerProfile.Start();
        try
        {
            var r = MixReadCore(ref dsp_state, inbuffer, outbuffer, length, inchannels, ref outchannels);
            NonFinite.After(ref dsp_state, outbuffer, length, inchannels, outchannels, "traced echo", ref _nonFiniteMix);
            return r;
        }
        finally { MixerProfile.Stop(MixerProfile.Kind.TracedEchoes, profiled); }
    }

    private static unsafe RESULT CaptureReadCore(ref DSP_STATE dsp_state, IntPtr inbuffer, IntPtr outbuffer, uint length, int inchannels, ref int outchannels)
    {
        try
        {
            if (outchannels == 0) outchannels = inchannels;
            int n = (int)length, ch = Math.Max(1, inchannels);
            float* i = (float*)inbuffer, o = (float*)outbuffer;
            // Through, untouched.
            for (int k = 0; k < n * ch; k++) o[k] = i[k];
            var rig = RigOf(ref dsp_state);
            if (rig == null || rig.Slot < 0 || n != rig.FrameSize) return RESULT.OK;
            // Ramped across the block from the last block's gain: set once a game frame and held per
            // block, it stepped every 23 ms.
            float g = rig.InputGain;
            float g0 = rig.LastInputGain < 0f ? g : rig.LastInputGain;
            rig.LastInputGain = g;
            float gStep = (g - g0) / n;
            var cap = rig.Capture;
            double sum = 0;
            for (int k = 0; k < n; k++)
            {
                float v = 0f;
                for (int c = 0; c < ch; c++) v += i[k * ch + c];
                v = v / ch * (g0 + gStep * (k + 1));
                cap[k] = v;
                sum += v * (double)v;
            }
            rig.InRms = (float)Math.Sqrt(sum / n);
            rig.Fresh = true;
        }
        catch { }
        return RESULT.OK;
    }

    private static unsafe RESULT MixReadCore(ref DSP_STATE dsp_state, IntPtr inbuffer, IntPtr outbuffer, uint length, int inchannels, ref int outchannels)
    {
        int n = (int)length;
        try
        {
            if (outchannels == 0) outchannels = inchannels;
            int ch = Math.Max(1, inchannels), outCh = outchannels;
            float* i = (float*)inbuffer, o = (float*)outbuffer;
            for (int k = 0; k < n; k++)
                for (int c = 0; c < outCh; c++) o[k * outCh + c] = c < ch ? i[k * ch + c] : 0f;

            var rig = RigOf(ref dsp_state);
            var echoes = rig?.Echoes;
            if (rig == null || echoes is not { IsLive: true } || rig.Slot < 0 || n != rig.FrameSize || rig.Effect == IntPtr.Zero
                || echoes.TraceOrder != rig.Order)
            {
                rig?.Discard();
                return RESULT.OK;
            }
            // Offloaded: the answer to the block handed over last time, one block of delay for none of the
            // convolution here. A new voice (NeedsReset) is not played the last one's tail.
            if (rig.Offload) { if (rig.NeedsReset) rig.Discard(); else rig.PlayPending(o, outCh, n); }
            if (!rig.Fresh) return RESULT.OK;
            rig.Fresh = false;
            if (rig.Offload) { rig.Submit(echoes); return RESULT.OK; }
            bool rendered = rig.Render(echoes, rig.Slot, rig.AttachGeneration[0], rig.AttachGeneration[1], rig.Orientation, rig.NeedsReset,
                                       rig.Capture, rig.StereoScratch, out float rms, out bool resetDone);
            if (resetDone) rig.NeedsReset = false;
            if (!rendered) return RESULT.OK;
            var st = rig.StereoScratch;
            for (int k = 0; k < n; k++)
            {
                float l = st[k * 2], r = st[k * 2 + 1];
                if (outCh >= 2) { o[k * outCh] += l; o[k * outCh + 1] += r; }
                else o[k] += 0.5f * (l + r);
            }
            rig.OutRms = rms;
        }
        catch { }
        return RESULT.OK;
    }
}
