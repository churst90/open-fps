using System.Numerics;
using OpenFPS.Sound;
using OpenFPS.Native.SteamAudio;

namespace OpenFPS.Audio.SteamAudio;

/// <summary>
/// How much late sound each source raises where the listener stands, and from which way it comes:
/// traced from where each source really is, energy only, against a source at the listener's own
/// position in the same simulation (so the ratio needs no other calibration).
///
/// The tail is one response traced from the listener (TracedReverb). In a room that is nearly right
/// (late energy from everywhere, |I|/E 0.07 in flat 01F); in a tunnel or street the late energy falls
/// along the length and comes from the source's side (|I|/E 0.4-0.85), and without this a car 45 m
/// down the tunnel rang 1.8 dB under one at 5 m where the trace says 7, from all round the head
/// (2026-09-29).
///
/// The rays are shot once from the listener and serve every source (as in TracedEchoes); each IR is
/// read back through a private convolution (as TracedReverb.ExtractLate).
/// </summary>
internal sealed class LateField : IDisposable
{
    public const int MaxSources = 16;
    public const float DurationSeconds = 1.0f;
    public const int Order = 1, Channels = 4;
    /// <summary>Enough bounces for a second in a long concrete space (a 7 m mean free path).</summary>
    private const int Rays = 4096, Bounces = 48;
    private const int RefreshMs = 400;
    private const int Frame = 1024;

    /// <summary>One source's answer. <see cref="Ratio"/>: its late energy against a source at the
    /// listener's position. <see cref="Direction"/>: the way it arrives, game world, unit.
    /// <see cref="Directivity"/>: |I|/E, 0 from everywhere, 1 from one way. <see cref="Place"/>: the place
    /// the listener stood in for it, whose answer it is.</summary>
    public readonly record struct Answer(int Id, float Ratio, Vector3 Direction, float Directivity, Vector3 At, long When, int Place);

    public IntPtr Context { get; }
    public int SampleRate { get; }
    public int IrSize => (int)(DurationSeconds * SampleRate);

    private IntPtr _simulator;
    // Slot 0 is the reference, at the listener; slots 1.. the requested sources.
    private readonly IntPtr[] _sources = new IntPtr[MaxSources + 1];
    private readonly object _gate = new(), _simGate = new();
    private Vector3 _listener;
    private int _place;
    private readonly int[] _wantId = new int[MaxSources];
    private readonly Vector3[] _wantAt = new Vector3[MaxSources];
    private int _wantCount;
    private readonly Answer[] _answers = new Answer[MaxSources];
    private readonly int[] _answerId = new int[MaxSources];
    private volatile int _answerCount;
    private Thread? _thread;
    private volatile bool _running;
    // Pooled: a host started the WorkPool, so each trace is a stepped Trace job and this class owns no thread. Its
    // two steps are the simulator's run and the read-back, so the read-back (most of the thread's time) stays off the
    // floor workers and off the placement pass. Not pooled (tests, labs that never started a pool): the thread as before.
    private readonly bool _pooled = OpenFPS.Native.Platform.WorkPool.IsStarted;
    private System.Threading.Timer? _timer;
    private readonly object _schedLock = new();
    private bool _jobActive, _wakeNext;
    private int _stepping, _phase;
    private readonly int[] _jobIds = new int[MaxSources];
    private readonly Vector3[] _jobAt = new Vector3[MaxSources];
    private Vector3 _jobListener;
    private int _jobPlace, _jobCount;
    private long _jobStart;
    private bool _haveScene;
    private IntPtr _effect;
    private Phonon.IPLAudioBuffer _in, _out;
    private float[] _mono = Array.Empty<float>(), _inter = Array.Empty<float>(), _w = Array.Empty<float>(), _y = Array.Empty<float>(), _z = Array.Empty<float>(), _x = Array.Empty<float>();
    private double[] _win = Array.Empty<double>();
    /// <summary>First-order channels to a direction in Steam Audio's world, measured through its own
    /// encoder at creation rather than assumed (<see cref="CalibrateAxes"/>).</summary>
    private Vector3 _axisY, _axisZ, _axisX;

    public int Runs;
    public double LastRunMs;
    /// <summary>Lab only: time the last PublishAnswers and, inside it, the ReadBack calls.</summary>
    public bool ProfileParts;
    public double LastReadBackMs, LastPublishAnswersMs;
    private long _profileReadBackTicks;
    private static double ProfileMs(long from)
        => (System.Diagnostics.Stopwatch.GetTimestamp() - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    private long _jobBusyTicks;
    private static long _statRuns, _statBusyTicks;
    /// <summary>Traces and the wall time they held a thread so far (StageBudgets' measurement).</summary>
    public static (long Runs, double BusySeconds) Stats()
        => (Interlocked.Read(ref _statRuns), Interlocked.Read(ref _statBusyTicks) / (double)System.Diagnostics.Stopwatch.Frequency);
    private static void Tally(long ticks)
    {
        Interlocked.Increment(ref _statRuns);
        Interlocked.Add(ref _statBusyTicks, ticks);
    }
    /// <summary>Tests: called where the read-back answers are taken, on the thread they are read on.</summary>
    internal Action? ReadBackForTests;
    private readonly OpenFPS.Sound.IAudioClock _clock;

    /// <summary>A simulator of its own on <paramref name="context"/>, at <paramref name="sampleRate"/>
    /// (0: MixerQuality.DefaultRate; the mixer's is TracedReverbSet.MixerRate).</summary>
    /// <param name="clock">The clock its answers are stamped on, the one their reader ages them on
    /// (FmodAudioProvider.Clock). None: one of its own.</param>
    public LateField(IntPtr context, int sampleRate = 0, OpenFPS.Sound.IAudioClock? clock = null)
    {
        _clock = clock ?? new OpenFPS.Sound.StopwatchAudioClock();
        if (sampleRate <= 0) sampleRate = OpenFPS.Audio.Fmod.MixerQuality.DefaultRate;
        Context = context; SampleRate = sampleRate;
        var s = new Phonon.IPLSimulationSettings
        {
            flags = Phonon.IPL_SIMULATIONFLAGS_REFLECTIONS,
            sceneType = SteamAudioScene.TypeFor(context),
            reflectionType = Phonon.IPL_REFLECTIONEFFECTTYPE_CONVOLUTION,
            maxNumOcclusionSamples = 16, maxNumRays = Rays, numDiffuseSamples = 32,
            maxDuration = DurationSeconds, maxOrder = Order, maxNumSources = MaxSources + 1, numThreads = 1,
            rayBatchSize = 16, numVisSamples = 4, samplingRate = sampleRate, frameSize = Frame,
        };
        if (Phonon.iplSimulatorCreate(context, ref s, out _simulator) != Phonon.IPL_STATUS_SUCCESS)
            _simulator = IntPtr.Zero;
        if (IsValid) CalibrateAxes();
    }

    public bool IsValid => _simulator != IntPtr.Zero;

    public void SetScene(SteamAudioScene scene)
    {
        if (!IsValid || !scene.IsBuilt) return;
        lock (_simGate)
        {
            Phonon.iplSimulatorSetScene(_simulator, scene.Handle);
            for (int i = 0; i <= MaxSources; i++)
            {
                if (_sources[i] != IntPtr.Zero) continue;
                var ss = new Phonon.IPLSourceSettings { flags = Phonon.IPL_SIMULATIONFLAGS_REFLECTIONS };
                if (Phonon.iplSourceCreate(_simulator, ref ss, out IntPtr src) != Phonon.IPL_STATUS_SUCCESS) continue;
                Phonon.iplSourceAdd(src, _simulator);
                _sources[i] = src;
            }
            Phonon.iplSimulatorCommit(_simulator);
            _haveScene = true;
        }
        if (_thread == null)
        {
            if (_pooled)
            {
                lock (_schedLock)
                {
                    if (_timer == null)
                    {
                        _running = true;
                        _timer = new System.Threading.Timer(static o => ((LateField)o!).QueueNow(), this, 0, Timeout.Infinite);
                    }
                }
            }
            else
            {
                _running = true;
                _thread = new Thread(Loop) { IsBackground = true, Name = "LateField", Priority = ThreadPriority.BelowNormal };
                _thread.Start(); OpenFPS.Audio.Core.Shutdown.Started(_thread);
            }
        }
    }

    /// <summary>Where the listener is, the place they stand in (stamped on the answers), and which
    /// sources to trace, loudest first. Game or audio thread; takes only the request lock.</summary>
    public void Want(Vector3 listener, int place, ReadOnlySpan<int> ids, ReadOnlySpan<Vector3> at)
    {
        lock (_gate)
        {
            _listener = listener; _place = place;
            _wantCount = Math.Min(MaxSources, Math.Min(ids.Length, at.Length));
            for (int i = 0; i < _wantCount; i++) { _wantId[i] = ids[i]; _wantAt[i] = at[i]; }
        }
    }

    /// <summary>The latest answer for a source, if it was traced.</summary>
    public bool TryGet(int id, out Answer a)
    {
        int n = _answerCount;
        for (int i = 0; i < n; i++)
            if (Volatile.Read(ref _answerId[i]) == id) { a = _answers[i]; return a.When != 0; }
        a = default;
        return false;
    }

    /// <summary>Every current answer, for fitting the place's own law to the sources not traced.</summary>
    public int CopyAnswers(Span<Answer> into)
    {
        int n = Math.Min(_answerCount, into.Length);
        for (int i = 0; i < n; i++) into[i] = _answers[i];
        return n;
    }

    /// <summary>Pooled: queues a trace cycle now, or brings the next one forward if one is running. Timer callback.</summary>
    private void QueueNow()
    {
        lock (_schedLock)
        {
            if (!_running) return;
            if (_jobActive) { _wakeNext = true; return; }
            _jobActive = true; _phase = 0;
            if (!OpenFPS.Native.Platform.WorkPool.Current.SubmitSteps(OpenFPS.Native.Platform.JobClass.Trace, PoolStep, name: "Late field"))
            { _jobActive = false; _running = false; }
        }
    }

    private void EndJob()
    {
        lock (_schedLock)
        {
            _jobActive = false;
            if (!_running) return;
            if (_wakeNext)
            {
                _wakeNext = false; _jobActive = true; _phase = 0;
                if (!OpenFPS.Native.Platform.WorkPool.Current.SubmitSteps(OpenFPS.Native.Platform.JobClass.Trace, PoolStep, name: "Late field"))
                { _jobActive = false; _running = false; }
                return;
            }
            try { _timer?.Change(RefreshMs, Timeout.Infinite); } catch (ObjectDisposedException) { }
        }
    }

    /// <summary>One trace as two steps of one Trace job: the simulator's run, then the read-back and answers.</summary>
    private bool PoolStep()
    {
        lock (_schedLock)
        {
            if (!_running) { _jobActive = false; return false; }
            _stepping++;
        }
        bool more = false;
        try
        {
            more = _phase == 0 ? PoolTraceStep() : PoolMeasureStep();
        }
        catch (Exception ex) { Serilog.Log.Warning(ex, "Late field: a trace failed."); _phase = 0; more = false; }
        finally { lock (_schedLock) _stepping--; }
        if (more) return true;
        EndJob();
        return false;
    }

    private bool PoolTraceStep()
    {
        if (!_running || !_haveScene) return false;
        Vector3 listener; int place, count;
        lock (_gate)
        {
            listener = _listener; place = _place; count = _wantCount;
            Array.Copy(_wantId, _jobIds, count); Array.Copy(_wantAt, _jobAt, count);
        }
        if (count == 0) return false;
        _jobListener = listener; _jobPlace = place; _jobCount = count;
        _jobStart = System.Diagnostics.Stopwatch.GetTimestamp();
        _jobBusyTicks = 0;
        lock (_simGate) RunTrace(listener, place, _jobIds, _jobAt, count);
        _jobBusyTicks += System.Diagnostics.Stopwatch.GetTimestamp() - _jobStart;
        _phase = 1;
        return true;
    }

    private bool PoolMeasureStep()
    {
        if (!_running) return false;
        long x0 = System.Diagnostics.Stopwatch.GetTimestamp();
        lock (_simGate) PublishAnswers(_jobListener, _jobPlace, _jobIds, _jobAt, _jobCount);
        LastRunMs = (System.Diagnostics.Stopwatch.GetTimestamp() - _jobStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        Runs++;
        _jobBusyTicks += System.Diagnostics.Stopwatch.GetTimestamp() - x0;
        Tally(_jobBusyTicks);
        _jobBusyTicks = 0;
        _phase = 0;
        return false;
    }

    private void Loop()
    {
        // Priority = BelowNormal is a placebo on Linux; nice the thread so tracing loses to the mixer.
        OpenFPS.Native.Platform.BackgroundPriority.LowerThisThread("LateField");
        var ids = new int[MaxSources];
        var at = new Vector3[MaxSources];
        while (_running)
        {
            long t0 = 0; bool ran = false;
            try
            {
                Vector3 listener; int place, count;
                lock (_gate)
                {
                    listener = _listener; place = _place; count = _wantCount;
                    Array.Copy(_wantId, ids, count); Array.Copy(_wantAt, at, count);
                }
                if (!_haveScene || count == 0) { Thread.Sleep(RefreshMs); continue; }
                t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                lock (_simGate) Trace(listener, place, ids, at, count);
                LastRunMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Runs++;
                ran = true;
            }
            catch (Exception ex) { Serilog.Log.Warning(ex, "Late field: a trace failed."); }
            if (ran) Tally(System.Diagnostics.Stopwatch.GetTimestamp() - t0);
            Thread.Sleep(RefreshMs);
        }
    }

    private void Trace(Vector3 listener, int place, int[] ids, Vector3[] at, int count)
    {
        RunTrace(listener, place, ids, at, count);
        PublishAnswers(listener, place, ids, at, count);
    }

    /// <summary>Lab only: one trace and its read-back answers on the caller's thread, under the simulator lock.</summary>
    internal void TraceInLab(Vector3 listener, int place, int[] ids, Vector3[] at, int count)
    {
        lock (_simGate)
        {
            RunTrace(listener, place, ids, at, count);
            PublishAnswers(listener, place, ids, at, count);
        }
    }

    /// <summary>The simulator's run and its inputs, under <c>_simGate</c>.</summary>
    private void RunTrace(Vector3 listener, int place, int[] ids, Vector3[] at, int count)
    {
        var shared = new Phonon.IPLSimulationSharedInputs
        {
            listener = Coord(listener), numRays = Rays, numBounces = Bounces,
            duration = DurationSeconds, order = Order, irradianceMinDistance = 1.0f,
        };
        for (int i = 0; i <= MaxSources; i++)
        {
            if (_sources[i] == IntPtr.Zero) continue;
            bool live = i == 0 || i - 1 < count;
            var inputs = new Phonon.IPLSimulationInputs
            {
                flags = live ? Phonon.IPL_SIMULATIONFLAGS_REFLECTIONS : 0,
                source = Coord(i == 0 ? listener : at[i - 1]),
                reverbScale0 = 1f, reverbScale1 = 1f, reverbScale2 = 1f,
                hybridReverbTransitionTime = DurationSeconds, hybridReverbOverlapPercent = 0.25f,
            };
            Phonon.iplSourceSetInputs(_sources[i], Phonon.IPL_SIMULATIONFLAGS_REFLECTIONS, ref inputs);
        }
        Phonon.iplSimulatorSetSharedInputs(_simulator, Phonon.IPL_SIMULATIONFLAGS_REFLECTIONS, ref shared);
        Phonon.iplSimulatorRunReflections(_simulator);
    }

    /// <summary>The read-back of every source's late energy and direction, under <c>_simGate</c>.</summary>
    private void PublishAnswers(Vector3 listener, int place, int[] ids, Vector3[] at, int count)
    {
        if (!ProfileParts) { PublishAnswersCore(listener, place, ids, at, count); return; }
        long t = System.Diagnostics.Stopwatch.GetTimestamp();
        _profileReadBackTicks = 0;
        PublishAnswersCore(listener, place, ids, at, count);
        LastReadBackMs = _profileReadBackTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        LastPublishAnswersMs = ProfileMs(t);
    }

    private void PublishAnswersCore(Vector3 listener, int place, int[] ids, Vector3[] at, int count)
    {
        ReadBackForTests?.Invoke();
        if (!Measure(0, out float eRef, out _, out _) || eRef <= 1e-12f) return;
        long now = OpenFPS.Sound.AudioClockStamps.StampTicks(_clock);
        int written = 0;
        for (int i = 0; i < count; i++)
        {
            if (!Measure(i + 1, out float e, out Vector3 dir, out float directivity)) continue;
            _answers[written] = new Answer(ids[i], e / eRef, dir, directivity, at[i], now, place);
            Volatile.Write(ref _answerId[written], ids[i]);
            written++;
        }
        _answerCount = written;
    }

    /// <summary>
    /// One source's late energy (the omnidirectional channel, in the late tail's own window, from
    /// LateTailIr's fade-in on) and the direction of its late intensity, read back through the
    /// private convolution.
    /// </summary>
    private bool Measure(int slot, out float energy, out Vector3 direction, out float directivity)
    {
        energy = 0f; direction = Vector3.Zero; directivity = 0f;
        var src = _sources[slot];
        if (src == IntPtr.Zero) return false;
        var outs = new Phonon.IPLSimulationOutputs();
        Phonon.iplSourceGetOutputs(src, Phonon.IPL_SIMULATIONFLAGS_REFLECTIONS, ref outs);
        var prm = outs.reflections;
        if (prm.ir == IntPtr.Zero) return false;
        prm.type = Phonon.IPL_REFLECTIONEFFECTTYPE_CONVOLUTION; prm.numChannels = Channels; prm.irSize = IrSize;
        long rb = ProfileParts ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        bool read = ReadBack(prm);
        if (ProfileParts) _profileReadBackTicks += System.Diagnostics.Stopwatch.GetTimestamp() - rb;
        if (!read) return false;

        int a = (int)(LateTailIr.FadeInStartSeconds * SampleRate), b = (int)(LateTailIr.FadeInEndSeconds * SampleRate);
        if (_win.Length != b - a)
        {
            _win = new double[b - a];
            for (int i = a; i < b; i++)
                _win[i - a] = 0.5 - 0.5 * Math.Cos(Math.PI * (i - a) / Math.Max(1, b - a));
        }
        double e = 0, iy = 0, iz = 0, ix = 0;
        int ramp = Math.Min(b, _w.Length);
        for (int i = a; i < ramp; i++)
        {
            double win = _win[i - a], wv = _w[i] * win;
            e += wv * wv;
            iy += wv * _y[i] * win; iz += wv * _z[i] * win; ix += wv * _x[i] * win;
        }
        for (int i = Math.Max(a, b); i < _w.Length; i++)
        {
            double wv = _w[i];
            e += wv * wv;
            iy += wv * _y[i]; iz += wv * _z[i]; ix += wv * _x[i];
        }
        energy = (float)e;
        if (e <= 0) return true;
        var saDir = (float)(iy / e) * _axisY + (float)(iz / e) * _axisZ + (float)(ix / e) * _axisX;
        float len = saDir.Length();
        // Steam Audio's world back to the game's (Phonon.World mirrors z).
        var game = new Vector3(saDir.X, saDir.Y, Phonon.WorldZ(saDir.Z));
        direction = len > 1e-6f ? game / len : Vector3.Zero;
        directivity = Math.Clamp(len, 0f, 1f);
        return true;
    }

    /// <summary>
    /// The four channels of the source's result from the late window's block on (the energy and intensity
    /// start at <see cref="LateTailIr.FadeInStartSeconds"/>), into <c>_w _y _z _x</c>. They come straight from
    /// the simulator's buffer (<see cref="IrSpectrum"/>): the private convolution that was the only documented
    /// way out costs its partitions squared, and it has to run from the first block whatever the window.
    /// </summary>
    private bool ReadBack(Phonon.IPLReflectionEffectParams prm)
    {
        int n = (IrSize / Frame) * Frame;
        if (_w.Length != n) { _w = new float[n]; _y = new float[n]; _z = new float[n]; _x = new float[n]; }
        int from = (int)(LateTailIr.FadeInStartSeconds * SampleRate) / Frame;
        if (!IrSpectrum.Allowed) return ReadConvolved(prm);
        // The first source of the process, and every one in the lab's comparison, reads the one handle both ways.
        if (LabCheckBoth || IrSpectrum.ClaimFirstCheck(ref _firstCheckTaken)) return ReadChecked(prm, n, from);
        if (!ReadSpectrum(prm.ir, n, from)) return ReadConvolved(prm);
        Adopt(prm);
        return true;
    }

    private static int _firstCheckTaken;

    private bool ReadChecked(Phonon.IPLReflectionEffectParams prm, int n, int from)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        bool ok = ReadSpectrum(prm.ir, n, from);
        LabDirectMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        if (!ok) { IrSpectrum.Disable("the buffer is not laid out as expected"); return ReadConvolved(prm); }
        var d = new[] { (float[])_w.Clone(), (float[])_y.Clone(), (float[])_z.Clone(), (float[])_x.Clone() };
        t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        bool r = ReadConvolved(prm);
        LabConvolvedMs += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        var c = new[] { _w, _y, _z, _x };
        float pk = 0; for (int i = from * Frame; i < n; i++) pk = Math.Max(pk, Math.Abs(c[0][i]));
        double worst = 0;
        if (pk > 0)
            for (int k = 0; k < 4; k++)
                for (int i = from * Frame; i < n; i++) worst = Math.Max(worst, Math.Abs(d[k][i] - c[k][i]) / pk);
        LabMaxRel = Math.Max(LabMaxRel, worst); LabReads++;
        if (!(worst <= IrSpectrum.Tolerance)) IrSpectrum.Disable($"the two reads of one source differ by {worst:G3} of the omni peak");
        return r;
    }

    /// <summary>Lab only: read each source both ways, leaving the convolved one in place, and count the difference.</summary>
    public bool LabCheckBoth;
    public double LabMaxRel, LabDirectMs, LabConvolvedMs; public int LabReads;
    private float[] _fre = Array.Empty<float>(), _fim = Array.Empty<float>();

    private bool ReadSpectrum(IntPtr ir, int n, int fromPart)
    {
        if (!IrSpectrum.TryOpen(ir, Channels, Frame, n, out var data, out int parts)) return false;
        if (_fre.Length != 2 * Frame) { _fre = new float[2 * Frame]; _fim = new float[2 * Frame]; }
        int blocks = n / Frame;
        IrSpectrum.ReadPair(data, parts, blocks, Frame, 0, 1, fromPart, _w, _y, _fre, _fim);
        IrSpectrum.ReadPair(data, parts, blocks, Frame, 2, 3, fromPart, _z, _x, _fre, _fim);
        return true;
    }

    private bool EnsureEffect()
    {
        if (_effect != IntPtr.Zero) return true;
        var au = new Phonon.IPLAudioSettings { samplingRate = SampleRate, frameSize = Frame };
        var es = new Phonon.IPLReflectionEffectSettings { type = Phonon.IPL_REFLECTIONEFFECTTYPE_CONVOLUTION, irSize = IrSize, numChannels = Channels };
        if (Phonon.iplReflectionEffectCreate(Context, ref au, ref es, out _effect) != Phonon.IPL_STATUS_SUCCESS) { _effect = IntPtr.Zero; return false; }
        Phonon.iplAudioBufferAllocate(Context, 1, Frame, ref _in);
        Phonon.iplAudioBufferAllocate(Context, Channels, Frame, ref _out);
        _mono = new float[Frame]; _inter = new float[Frame * Channels];
        return true;
    }

    /// <summary>Takes the result just read off the handle's ready buffer (see TracedReverb.Adopt): a source no stage
    /// plays stayed on its first result. One block of silence through the one effect all the sources share, after
    /// the read. LateField thread.</summary>
    private bool Adopt(Phonon.IPLReflectionEffectParams prm)
    {
        if (!EnsureEffect()) return false;
        Array.Clear(_mono);
        Phonon.iplAudioBufferDeinterleave(Context, _mono, ref _in);
        Phonon.iplReflectionEffectApply(_effect, ref prm, ref _in, ref _out, IntPtr.Zero);
        return true;
    }

    /// <summary>The convolution read, from the first block (an effect has to run through them all); the fallback.</summary>
    private bool ReadConvolved(Phonon.IPLReflectionEffectParams prm)
    {
        if (!EnsureEffect()) return false;
        Phonon.iplReflectionEffectReset(_effect);
        int frames = IrSize / Frame;
        for (int b = -4; b < frames; b++)
        {
            Array.Clear(_mono);
            if (b == 0) _mono[0] = 1f;
            Phonon.iplAudioBufferDeinterleave(Context, _mono, ref _in);
            Phonon.iplReflectionEffectApply(_effect, ref prm, ref _in, ref _out, IntPtr.Zero);
            if (b < 0) continue;
            Phonon.iplAudioBufferInterleave(Context, ref _out, _inter);
            for (int k = 0; k < Frame; k++)
            {
                int i = b * Frame + k, o = k * Channels;
                _w[i] = _inter[o]; _y[i] = _inter[o + 1]; _z[i] = _inter[o + 2]; _x[i] = _inter[o + 3];
            }
        }
        return true;
    }

    private void CalibrateAxes() => (_axisY, _axisZ, _axisX) = AmbiAxes.Calibrate(Context, SampleRate);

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
        if (_pooled)
        {
            lock (_schedLock) { _timer?.Dispose(); _timer = null; _wakeNext = false; }
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                lock (_schedLock) { if (_stepping == 0) break; }
                if (wait.ElapsedMilliseconds >= 2000) { Serilog.Log.Warning("Audio shutdown: a Late field pool step did not stop within 2000 ms."); break; }
                Thread.Sleep(1);
            }
        }
        OpenFPS.Audio.Core.Shutdown.Join(_thread, "LateField thread", 2000);
        lock (_simGate)
        {
            for (int i = 0; i <= MaxSources; i++)
                if (_sources[i] != IntPtr.Zero) { Phonon.iplSourceRelease(ref _sources[i]); _sources[i] = IntPtr.Zero; }
            if (_effect != IntPtr.Zero)
            {
                Phonon.iplReflectionEffectRelease(ref _effect);
                Phonon.iplAudioBufferFree(Context, ref _in); Phonon.iplAudioBufferFree(Context, ref _out);
            }
            if (_simulator != IntPtr.Zero) Phonon.iplSimulatorRelease(ref _simulator);
        }
    }
}
