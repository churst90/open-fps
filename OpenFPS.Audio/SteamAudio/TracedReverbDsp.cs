using System.Runtime.InteropServices;
using FMOD;
using OpenFPS.Audio.Fmod;   // DspCallback.UserData
using OpenFPS.Native.SteamAudio;
using Thread = System.Threading.Thread;

namespace OpenFPS.Audio.SteamAudio;

/// <summary>
/// One reverb bus's traced stage: what the bus's sends carry, played through the place's measured
/// impulse response (TracedReverb) and rendered round the listener's head. It sits just after the
/// bus's SFXREVERB, which in traced mode passes its input through dry; in room mode this stage is
/// bypassed and the SFXREVERB is the tail.
/// </summary>
internal sealed class TracedReverbState : ITailJob
{
    public int FrameSize;
    /// <summary>The traced response's own block (TracedReverb.TracedFrame): the mixer's block is run
    /// through the convolution in pieces of this size.</summary>
    public int SubFrame;
    public IntPtr WorkerContext;          // the tracer's context: the effect must be of the IR's context
    public IntPtr Effect;                 // IPLReflectionEffect (convolution: the whole traced response)
    /// <summary>Play the tail only: the room the listener is in, where the early part is placed
    /// copies (WorldAudioPlayer.QueueEarlyEchoes). Game thread writes.</summary>
    public volatile bool TailOnly;
    /// <summary>The tail: the trace's own late part (LateTailIr), convolved here.</summary>
    public LateTailConvolver? LateConv;
    /// <summary>The directional part's twenty responses against the send (SdmTailIr).</summary>
    public SharedInputConvolver? SdmConv;
    /// <summary>The late part as a field, one independent noise per direction (DiffuseLate). Made by
    /// the game thread when this stage first plays the room you are in; null until then.</summary>
    public volatile DiffuseLateConvolver? DiffuseLateConv;
    public float[] LateOut = Array.Empty<float>();
    public IntPtr Decode;                 // IPLAmbisonicsDecodeEffect (provider context)
    public IntPtr Hrtf;
    public Phonon.IPLAudioBuffer Mono, Ambi, Stereo;
    public float[] MonoScratch = Array.Empty<float>(), StereoScratch = Array.Empty<float>();
    public Phonon.IPLCoordinateSpace3 Orientation;
    public IntPtr ProviderContext;
    /// <summary>Which place this bus is played through: the listener's trace for the room they are
    /// in, the room's own for any other. Game thread writes; the mixer reads it once a block.</summary>
    public volatile TracedReverb? Trace;
    /// <summary>This stage's reader in whatever trace it plays (TracedReverb.MaxReaders).</summary>
    public int Reader;
    /// <summary>Output trim, linear. Game thread writes.</summary>
    public volatile float Gain = 1f;
    /// <summary>What the bus's input waits so the room lines up with the voices it answers
    /// (TracedReverbDsp.StagePreDelay). Null: none.</summary>
    public PreDelay? Delay;

    /// <summary>The region this stage's bus is, for the [NONFINITE] line.</summary>
    public int Region = int.MinValue;
    /// <summary>Set once this stage (its output, its input) has been reported (NonFinite).</summary>
    public int NonFiniteReported, NonFiniteInputReported;

    /// <summary>
    /// Everything the stage holds, forgotten: after a block that was not finite, so a NaN in a
    /// convolution's input ring or a filter cannot come out again on every block after. Mixer thread;
    /// allocation-free.
    /// </summary>
    public void ResetAfterFault()
    {
        LateConv?.Reset();
        SdmConv?.Reset();
        DiffuseLateConv?.Reset();
        Diffuse?.Reset();
        Delay?.Reset();
        if (Offload)
        {
            // The convolution, the decode and the ear filters are the worker's: it forgets them at the next
            // block it takes, and the answer in flight is let go.
            _epoch++; _nPlayed = _nSubmitted;
            return;
        }
        Left.Reset(); Right.Reset();
        if (Effect != IntPtr.Zero) Phonon.iplReflectionEffectReset(Effect);
        if (Decode != IntPtr.Zero) Phonon.iplAmbisonicsDecodeEffectReset(Decode);
    }

    // ── Offloaded (OPENFPS_OFFMIX_REST) ──────────────────────────────────────────────────────────
    //
    // The other rooms' reverb: the convolution at order 2 (nine channels, two seconds), the decode and the ear
    // filters run on a TailWorkers thread. The mixer copies the block's input (already down to one channel and
    // waited by the pre-delay) to a slot and plays the answer to the block before: one block, 21.3 ms, later.
    // A block the worker is late with is silence and is counted, never a click.

    /// <summary>Whether this stage's non-TailOnly path runs on a worker. Set by <see cref="StartOffload"/>.</summary>
    public bool Offload;
    private const int Slots = 4;
    private float[][]? _jIn, _jOut;                   // per slot: one block of the stage's mono in, stereo (L, R) out
    private TracedReverb?[]? _jReverb;
    private int[]? _jReader, _jEpoch;
    private float[]? _jGain, _jOutSum;
    private bool[]? _jProduced;
    private Phonon.IPLCoordinateSpace3[]? _jOri;
    private int _nSubmitted, _nPlayed, _epoch;        // mixer's
    private int _submittedV, _completedV;             // published to the worker, and back
    private int _wEpoch = -1;                         // worker's

    /// <summary>Makes the slots and puts the stage where a worker finds it. Not from the mixer thread.</summary>
    public void StartOffload()
    {
        _jIn = new float[Slots][]; _jOut = new float[Slots][];
        for (int i = 0; i < Slots; i++) { _jIn[i] = new float[FrameSize]; _jOut[i] = new float[FrameSize * 2]; }
        _jReverb = new TracedReverb?[Slots]; _jReader = new int[Slots]; _jEpoch = new int[Slots];
        _jGain = new float[Slots]; _jOutSum = new float[Slots]; _jProduced = new bool[Slots];
        _jOri = new Phonon.IPLCoordinateSpace3[Slots];
        Staging = new float[FrameSize];
        Offload = true;
        TailWorkers.Register(this);
    }

    /// <summary>True while the worker has a block it has not finished. Mixer thread.</summary>
    public bool InFlight => Offload && Volatile.Read(ref _completedV) < _nSubmitted;

    /// <summary>The block's input is complete in <see cref="Staging"/>: hands it to the worker. Mixer thread: a
    /// copy, no wait.</summary>
    public void Submit(TracedReverb reverb, float gain)
    {
        if (_nSubmitted - Volatile.Read(ref _completedV) >= Slots) { TailWorkers.CountLate(); return; }
        int s = _nSubmitted % Slots;
        Array.Copy(Staging, _jIn![s], FrameSize);
        _jReverb![s] = reverb; _jReader![s] = Reader; _jEpoch![s] = _epoch; _jGain![s] = gain;
        _jOri![s] = Orientation;
        _nSubmitted++;
        Volatile.Write(ref _submittedV, _nSubmitted);
    }

    /// <summary>One block of the mono the worker is handed, filled by the mixer before <see cref="Submit"/>.</summary>
    public float[] Staging = Array.Empty<float>();

    /// <summary>The answer in flight is given up (the stage went to another path or another place).</summary>
    public void Discard() { if (Offload) _nPlayed = _nSubmitted; }

    /// <summary>Writes the answer to the block handed over last time into <paramref name="o"/> (every channel, as
    /// the inline stage does); silence if the worker does not have it, counted. Returns its output energy.</summary>
    public unsafe double PlayPending(float* o, int outCh, int n)
    {
        for (int k = 0; k < n * outCh; k++) o[k] = 0f;
        if (_nPlayed >= _nSubmitted) return 0.0;
        int t = _nSubmitted - 1;
        _nPlayed = _nSubmitted;
        if (t >= Volatile.Read(ref _completedV)) { TailWorkers.CountLate(); return 0.0; }
        int s = t % Slots;
        if (!_jProduced![s]) { Bailed++; return 0.0; }
        var st = _jOut![s];
        for (int k = 0; k < n; k++)
        {
            o[k * outCh] = st[k * 2];
            if (outCh > 1) o[k * outCh + 1] = st[k * 2 + 1];
        }
        return _jOutSum![s];
    }

    /// <summary>Worker thread: the next handed-over block, through the convolution, the decode and the ears.</summary>
    public bool TryRun()
    {
        int done = Volatile.Read(ref _completedV);
        if (done >= Volatile.Read(ref _submittedV)) return false;
        int s = done % Slots;
        if (_jEpoch![s] != _wEpoch)
        {
            if (Effect != IntPtr.Zero) Phonon.iplReflectionEffectReset(Effect);
            if (Decode != IntPtr.Zero) Phonon.iplAmbisonicsDecodeEffectReset(Decode);
            Left.Reset(); Right.Reset();
            _wEpoch = _jEpoch[s];
        }
        bool produced = false; double outSum = 0;
        var reverb = _jReverb![s];
        if (reverb != null && Effect != IntPtr.Zero && reverb.TryGetParams(_jReader![s], out var prm))
        {
            produced = true;
            int sub = SubFrame > 0 ? SubFrame : FrameSize;
            var inp = _jIn![s]; var outp = _jOut![s];
            var mono = MonoScratch; var st = StereoScratch;
            float g = _jGain![s];
            var dp = new Phonon.IPLAmbisonicsDecodeEffectParams
            {
                order = TracedReverb.Order, hrtf = Hrtf, orientation = _jOri![s], binaural = Phonon.IPL_TRUE,
            };
            for (int at = 0; at + sub <= FrameSize; at += sub)
            {
                Array.Copy(inp, at, mono, 0, sub);
                Phonon.iplAudioBufferDeinterleave(WorkerContext, mono, ref Mono);
                Phonon.iplReflectionEffectApply(Effect, ref prm, ref Mono, ref Ambi, IntPtr.Zero);
                Phonon.iplAmbisonicsDecodeEffectApply(Decode, ref dp, ref Ambi, ref Stereo);
                Phonon.iplAudioBufferInterleave(ProviderContext, ref Stereo, st);
                for (int k = 0; k < sub; k++)
                {
                    float l = Left.Process(st[k * 2]) * g;
                    float r = Right.Process(st[k * 2 + 1]) * g;
                    outSum += l * (double)l + r * (double)r;
                    outp[(at + k) * 2] = l; outp[(at + k) * 2 + 1] = r;
                }
            }
        }
        _jProduced![s] = produced; _jOutSum![s] = (float)(outSum / 2); _jReverb[s] = null;
        Volatile.Write(ref _completedV, done + 1);
        return true;
    }

    /// <summary>Tests and the lab: waits until the worker has answered everything handed over.</summary>
    public void Drain()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (Volatile.Read(ref _completedV) < _nSubmitted && sw.ElapsedMilliseconds < 5000) Thread.Sleep(0);
    }

    /// <summary>One per ear: the tail the trace hands back is the same in both, and a room is not.
    /// Made for the stage's rate (<see cref="SampleRate"/>): their all-passes are times.</summary>
    public EarDecorrelator Left { get; private set; } = new(0, OpenFPS.Audio.Fmod.MixerQuality.DefaultRate);
    public EarDecorrelator Right { get; private set; } = new(1, OpenFPS.Audio.Fmod.MixerQuality.DefaultRate);

    /// <summary>The rate the stage runs at: the trace's, which is the mixer's.</summary>
    public int SampleRate
    {
        get => _sampleRate;
        init { _sampleRate = value; Left = new EarDecorrelator(0, value); Right = new EarDecorrelator(1, value); }
    }
    private readonly int _sampleRate = OpenFPS.Audio.Fmod.MixerQuality.DefaultRate;

    /// <summary>Running totals of the energy in (mono) and out (per ear), for the lab.</summary>
    public double InEnergy, OutEnergy, ChannelEnergy;
    public int Channels;
    public volatile int Bailed;

    /// <summary>The listener's own room's late tail as a field round the head; null (Steam Audio
    /// would not make its ears) renders it through the ear decorrelators. See <see cref="DiffuseTail"/>.</summary>
    public DiffuseTail? Diffuse;
    /// <summary>The whole soundfield, interleaved, one block of <see cref="SubFrame"/>.</summary>
    public float[] AmbiScratch = Array.Empty<float>();
}

/// <summary>
/// The late tail of the room you are in, rendered as the diffuse field it is: energy from every
/// direction at once, each direction a different signal through its own head response, turned into
/// the head's frame every block. One channel in both ears sits inside the head however it is
/// decorrelated.
///
/// The late part normally arrives as twenty independent signals (DiffuseLate) and goes through
/// <see cref="RenderLate"/>. A trace without directions, and the lab's A/B, take one channel through
/// twenty velvet branches (DiffuseBranch) instead (<see cref="RenderBinaural"/>), with the low end
/// below <see cref="SplitHz"/> to both ears as it is and each ear made its own above
/// <see cref="EarSplitHz"/>. The directional part (SdmTailIr) is added from the walls it came off
/// (<see cref="AddDirectional"/>).
/// </summary>
internal sealed class DiffuseTail
{
    public readonly DiffuseBranch[] Branches = new DiffuseBranch[DiffuseBranch.Count];
    public float[] W = Array.Empty<float>(), Branch = Array.Empty<float>();
    /// <summary>The tail below the split, one block: added to both ears as it is.</summary>
    public float[] Low = Array.Empty<float>();
    public Phonon.IPLAudioBuffer Mono;
    public IntPtr Context;

    /// <summary>
    /// Which way the late energy leans, game world, length its |I|/E (0 from everywhere, 1 from one
    /// way): set from each source's own trace (LateField). A room's is near zero and the twenty
    /// directions stay equal; in a tunnel or a street it points back toward the cars, and each
    /// direction's share becomes max(0, 1 + 3 cos), renormalised so the tail's energy is unchanged.
    /// Game thread writes; read once a block.
    /// </summary>
    public void SetBias(System.Numerics.Vector3 bias)
    {
        Volatile.Write(ref _biasX, bias.X); Volatile.Write(ref _biasY, bias.Y); Volatile.Write(ref _biasZ, bias.Z);
    }
    private float _biasX, _biasY, _biasZ;
    private readonly float[] _branchGain = System.Linq.Enumerable.Repeat(1f, DiffuseBranch.Count).ToArray();
    private readonly float[] _branchTarget = new float[DiffuseBranch.Count];

    /// <summary>
    /// Where the trace's own remainder arrives from, direction by direction (SdmTailIr.LateShare):
    /// the diffuse part is weighted by it before the sources' lean, so a corridor's late sound runs
    /// along it and a room's stays even. Null: even. Copied when set (mixer thread), so the response it
    /// came from may be pooled as soon as its convolver has let go; read once a block.
    /// </summary>
    public float[]? LateShares
    {
        set
        {
            _haveLateShares = value != null;
            if (value == null) return;
            int n = Math.Min(value.Length, _lateShares.Length);
            Array.Copy(value, _lateShares, n);
            for (int i = n; i < _lateShares.Length; i++) _lateShares[i] = 1f;
        }
    }
    private readonly float[] _lateShares = System.Linq.Enumerable.Repeat(1f, DiffuseBranch.Count).ToArray();
    private bool _haveLateShares;

    private void UpdateBranchGains()
    {
        var bias = new System.Numerics.Vector3(Volatile.Read(ref _biasX), Volatile.Read(ref _biasY), Volatile.Read(ref _biasZ));
        float sum = 0f;
        for (int b = 0; b < DiffuseBranch.Count; b++)
        {
            float place = _haveLateShares ? _lateShares[b] * DiffuseBranch.Count : 1f;
            float w = place * MathF.Max(0f, 1f + 3f * System.Numerics.Vector3.Dot(bias, Direction(b)));
            _branchTarget[b] = w; sum += w;
        }
        float norm = sum > 1e-6f ? DiffuseBranch.Count / sum : 1f;
        // A block is 6 ms; moving an eighth of the way each block is a 50 ms glide, no zipper.
        for (int b = 0; b < DiffuseBranch.Count; b++)
        {
            float target = sum > 1e-6f ? MathF.Sqrt(_branchTarget[b] * norm) : 1f;
            _branchGain[b] += (target - _branchGain[b]) * 0.125f;
        }
    }

    /// <summary>Below this the one-channel tail goes straight to both ears (a diffuse field on a head is
    /// nearly alike there). Not the ear decorrelator's 300 Hz: a step on carpet is nearly all below
    /// 300 Hz, and a tail alike in both ears there sits in the head however diffuse the rest is.</summary>
    public const float SplitHz = 120f;
    private readonly float _lpA;
    private float _a1, _a2, _b1;
    /// <summary>The rate the tail runs at: the mixer's.</summary>
    public readonly int SampleRate;

    // ── Straight to the ears ─────────────────────────────────────────────────────────────────
    //
    // Not a second-order soundfield decoded through the HRTF: that decode cannot make the ears
    // independent at high frequencies (the tail's interaural coherence measured 0.60 at 2 kHz and 0.34
    // at 4 kHz, where a diffuse field gives under about 0.15; Zaunschirm et al. 2018), and coherent ears
    // put the tail in the middle of the head. Each direction has its own binaural effect.
    public readonly IntPtr[] Ears = new IntPtr[DiffuseBranch.Count];
    public Phonon.IPLAudioBuffer EarBuf;
    public IntPtr EarContext, EarHrtf;
    /// <summary>The directions' ears, summed, interleaved L/R, one block: the tail above the split.</summary>
    public float[] Stereo = Array.Empty<float>();
    private float[] _earScratch = Array.Empty<float>();
    /// <summary>A trim on the ears; 1, see CalibrateBinaural.</summary>
    public float BinauralTrim = 1f;
    /// <summary>What the head's responses do to a field from everywhere, measured at creation.</summary>
    public float DiffuseFieldGainDb;
    private float _rx, _ry, _rz, _rw = 1f;

    /// <summary>
    /// Above this each ear's share of the one-channel tail is made its own (<see cref="_earL"/>,
    /// <see cref="_earR"/>). Twenty directions leave the ears about 1/sqrt(20) alike up there (0.2-0.3
    /// from 1 to 4 kHz, where two hundred read 0.03, --tail-iacc); above where this head's diffuse
    /// field stops being alike (0.70 at 250 Hz, 0.10 at 500) each ear goes through a velvet filter of
    /// its own, the same energy, so the level difference that carries the tail's lean survives.
    /// </summary>
    public const float EarSplitHz = 400f;
    // A fourth-order Linkwitz-Riley split (two Butterworth sections each side): steep, so the
    // decorrelation above does not leak into the band below, where the ears should stay alike.
    private readonly Biquad _loL1, _loL2, _hiL1, _hiL2, _loR1, _loR2, _hiR1, _hiR2;
    private readonly DiffuseBranch _earL, _earR;

    /// <summary>A Butterworth biquad section, direct form I, allocation-free.</summary>
    private sealed class Biquad
    {
        private readonly float _b0, _b1, _b2, _a1, _a2;
        private float _x1, _x2, _y1, _y2;
        private Biquad(float b0, float b1, float b2, float a1, float a2) { _b0 = b0; _b1 = b1; _b2 = b2; _a1 = a1; _a2 = a2; }
        private static (double c, double al) W(float hz, int rate) { double w = 2 * Math.PI * hz / rate; return (Math.Cos(w), Math.Sin(w) / (2 * Math.Sqrt(0.5))); }
        public static Biquad LowPass(float hz, int rate) { var (c, al) = W(hz, rate); double a0 = 1 + al; return new((float)((1 - c) / 2 / a0), (float)((1 - c) / a0), (float)((1 - c) / 2 / a0), (float)(-2 * c / a0), (float)((1 - al) / a0)); }
        public static Biquad HighPass(float hz, int rate) { var (c, al) = W(hz, rate); double a0 = 1 + al; return new((float)((1 + c) / 2 / a0), (float)(-(1 + c) / a0), (float)((1 + c) / 2 / a0), (float)(-2 * c / a0), (float)((1 - al) / a0)); }
        public float Process(float x)
        {
            float y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
            return y;
        }
        public void Reset() { _x1 = _x2 = _y1 = _y2 = 0f; }
    }

    /// <summary>The listener's rotation, game world. Game thread writes; read once a block.</summary>
    public void SetListenerRotation(System.Numerics.Quaternion q)
    {
        Volatile.Write(ref _rx, q.X); Volatile.Write(ref _ry, q.Y); Volatile.Write(ref _rz, q.Z); Volatile.Write(ref _rw, q.W);
    }

    private bool CreateEars(IntPtr context, int sub, IntPtr hrtf)
    {
        EarContext = context; EarHrtf = hrtf;
        var au = new Phonon.IPLAudioSettings { samplingRate = SampleRate, frameSize = sub };
        var bs = new Phonon.IPLBinauralEffectSettings { hrtf = hrtf };
        for (int i = 0; i < DiffuseBranch.Count; i++)
            if (Phonon.iplBinauralEffectCreate(context, ref au, ref bs, out Ears[i]) != Phonon.IPL_STATUS_SUCCESS) return false;
        Phonon.iplAudioBufferAllocate(context, 2, sub, ref EarBuf);
        Stereo = new float[sub * 2]; _earScratch = new float[sub * 2];
        return true;
    }

    /// <summary>
    /// The tail's W, one block, through the directions' own head responses into
    /// <see cref="Stereo"/>; the part below the split into <see cref="Low"/> as before.
    /// </summary>
    public void RenderBinaural(float[] ambiInterleaved, int sub, int channels)
    {
        for (int k = 0; k < sub; k++)
        {
            float x = ambiInterleaved[k * channels];
            _a1 += _lpA * (x - _a1);
            _a2 += _lpA * (_a1 - _a2);
            float h1 = x - _a1;
            _b1 += _lpA * (h1 - _b1);
            Low[k] = _a2;
            W[k] = h1 - _b1;
        }
        Array.Clear(Stereo, 0, sub * 2);
        UpdateBranchGains();
        var rot = new System.Numerics.Quaternion(Volatile.Read(ref _rx), Volatile.Read(ref _ry), Volatile.Read(ref _rz), Volatile.Read(ref _rw));
        var toHead = System.Numerics.Quaternion.Conjugate(rot);
        float baseGain = BinauralTrim / MathF.Sqrt(DiffuseBranch.Count);
        for (int b = 0; b < DiffuseBranch.Count; b++)
        {
            var branch = Branches[b];
            float gain = baseGain * _branchGain[b];
            for (int k = 0; k < sub; k++) Branch[k] = branch.Process(W[k]) * gain;
            Phonon.iplAudioBufferDeinterleave(EarContext, Branch, ref Mono);
            // The branch's world direction in the head's frame, as a voice's is (Steam Audio: -z ahead).
            var local = Phonon.SafeDirection(System.Numerics.Vector3.Transform(Direction(b), toHead));
            var ep = new Phonon.IPLBinauralEffectParams
            {
                direction = new Phonon.IPLVector3 { x = local.X, y = local.Y, z = -local.Z },
                interpolation = Phonon.IPL_HRTFINTERPOLATION_BILINEAR, spatialBlend = 1f, hrtf = EarHrtf,
            };
            Phonon.iplBinauralEffectApply(Ears[b], ref ep, ref Mono, ref EarBuf);
            Phonon.iplAudioBufferInterleave(EarContext, ref EarBuf, _earScratch);
            for (int i = 0; i < sub * 2; i++) Stereo[i] += _earScratch[i];
        }
        // Each ear its own above the split: low (two one-poles) plus the exact remainder, decorrelated.
        for (int k = 0; k < sub; k++)
        {
            float l = Stereo[k * 2], r = Stereo[k * 2 + 1];
            float lowL = _loL2.Process(_loL1.Process(l)), highL = _hiL2.Process(_hiL1.Process(l));
            float lowR = _loR2.Process(_loR1.Process(r)), highR = _hiR2.Process(_hiR1.Process(r));
            Stereo[k * 2] = lowL + _earL.Process(highL);
            Stereo[k * 2 + 1] = lowR + _earR.Process(highR);
        }
    }

    // ── The late part as a field (DiffuseLate) ─────────────────────────────────────────────────
    //
    // Each direction's own independent late signal (DiffuseLateConvolver), with no velvet branch and no
    // ear velvet: three random spectra multiplied were the ring. The ears come out as unlike as with
    // the velvet (--tail-iacc, 500 Hz-4 kHz: 0.11 0.07 0.17 0.13 against 0.25 0.16 0.16 0.12); an
    // all-pass chain per ear changed nothing measurable. No split at SplitHz: the head alone makes the
    // low end alike (0.91 at 125 Hz), and split, the two halves met in phase opposition at 120 Hz, a
    // notch of 1.3-2.5 dB in the 125 Hz octave.

    /// <summary>One block per direction: the late field's signals, filled by DiffuseLateConvolver.</summary>
    public float[][] LateIn = Array.Empty<float[]>();
    /// <summary>The lab's A/B: the ear velvet on the field as well. Never set in the game.</summary>
    public bool LateEarVelvet { get; set; }

    /// <summary>
    /// The late field (<see cref="LateIn"/>) through the directions' own head responses into
    /// <see cref="Stereo"/>, each weighted as the branches are (where the late energy comes from,
    /// and the sources' lean). <see cref="Low"/> is left silent: the low end is in the head responses.
    /// With <paramref name="directional"/>, each direction's part of the directional tail
    /// (<see cref="SdmOut"/>) goes through the same head response with it: the effect is linear and
    /// both turn with the head alike, so one effect does what <see cref="AddDirectional"/>'s second
    /// twenty did (the head responses 285 us a 256-sample piece before, 126 after, --tail-cost).
    /// </summary>
    public void RenderLate(int sub, bool directional = false)
    {
        Array.Clear(Stereo, 0, sub * 2);
        Array.Clear(Low, 0, sub);
        UpdateBranchGains();
        var rot = new System.Numerics.Quaternion(Volatile.Read(ref _rx), Volatile.Read(ref _ry), Volatile.Read(ref _rz), Volatile.Read(ref _rw));
        var toHead = System.Numerics.Quaternion.Conjugate(rot);
        float baseGain = BinauralTrim / MathF.Sqrt(DiffuseBranch.Count);
        for (int b = 0; b < DiffuseBranch.Count; b++)
        {
            var src = LateIn[b];
            float gain = baseGain * _branchGain[b];
            if (directional)
            {
                var dir = SdmOut[b];
                for (int k = 0; k < sub; k++) Branch[k] = src[k] * gain + dir[k];
            }
            else for (int k = 0; k < sub; k++) Branch[k] = src[k] * gain;
            Phonon.iplAudioBufferDeinterleave(EarContext, Branch, ref Mono);
            var local = Phonon.SafeDirection(System.Numerics.Vector3.Transform(Direction(b), toHead));
            var ep = new Phonon.IPLBinauralEffectParams
            {
                direction = new Phonon.IPLVector3 { x = local.X, y = local.Y, z = -local.Z },
                interpolation = Phonon.IPL_HRTFINTERPOLATION_BILINEAR, spatialBlend = 1f, hrtf = EarHrtf,
            };
            Phonon.iplBinauralEffectApply(Ears[b], ref ep, ref Mono, ref EarBuf);
            Phonon.iplAudioBufferInterleave(EarContext, ref EarBuf, _earScratch);
            for (int i = 0; i < sub * 2; i++) Stereo[i] += _earScratch[i];
        }
        if (!LateEarVelvet) return;
        for (int k = 0; k < sub; k++)
        {
            float l = Stereo[k * 2], r = Stereo[k * 2 + 1];
            float lowL = _loL2.Process(_loL1.Process(l)), highL = _hiL2.Process(_hiL1.Process(l));
            float lowR = _loR2.Process(_loR1.Process(r)), highR = _hiR2.Process(_hiR1.Process(r));
            Stereo[k * 2] = lowL + _earL.Process(highL);
            Stereo[k * 2 + 1] = lowR + _earR.Process(highR);
        }
    }

    /// <summary>Noise through the whole binaural path, each ear's energy against the noise's: the trim
    /// that makes the tail at the ears as strong as the tail that went in.</summary>
    private void CalibrateBinaural(int sub, int channels)
    {
        var inter = new float[sub * channels];
        var rng = new Random(17);
        double eIn = 0, eEar = 0;
        int blocks = Math.Max(12, SampleRate / sub);
        for (int b = 0; b < blocks; b++)
        {
            Array.Clear(inter);
            for (int k = 0; k < sub; k++) inter[k * channels] = (float)(rng.NextDouble() * 2 - 1) * 0.3f;
            RenderBinaural(inter, sub, channels);
            if (b < 4) continue;
            for (int k = 0; k < sub; k++)
            {
                eIn += inter[k * channels] * (double)inter[k * channels];
                double l = Stereo[k * 2] + Low[k], r = Stereo[k * 2 + 1] + Low[k];
                eEar += (l * l + r * r) / 2;
            }
        }
        // Measured, and not applied: it is the head's diffuse-field gain, which the direct sounds keep
        // too, so only the 1/sqrt(N) split is trimmed. Trimming it away put the tail 2.5 dB under the
        // voices it belongs to.
        if (eEar > 0 && eIn > 0) DiffuseFieldGainDb = (float)(10 * Math.Log10(eEar / eIn));
        BinauralTrim = 1f;
        foreach (var e in Ears) if (e != IntPtr.Zero) Phonon.iplBinauralEffectReset(e);
        foreach (var br in Branches) br.Reset();
        _earL.Reset(); _earR.Reset();
        foreach (var bq in new[] { _loL1, _loL2, _hiL1, _hiL2, _loR1, _loR2, _hiR1, _hiR2 }) bq.Reset();
        _a1 = _a2 = _b1 = 0f;
    }

    // ── The directional part (SdmTailIr) ──────────────────────────────────────────────────────
    //
    // Each direction's own response through that direction's head response, turned with the head every
    // block, and not through the ear decorrelation, which would scramble the interaural timing that
    // says where it comes from. Its own twenty binaural effects: an effect carries state.
    public readonly IntPtr[] SdmEars = new IntPtr[DiffuseBranch.Count];
    public float[][] SdmOut = Array.Empty<float[]>();
    public bool SdmReady;

    private bool CreateSdmEars(int sub)
    {
        var au = new Phonon.IPLAudioSettings { samplingRate = SampleRate, frameSize = sub };
        var bs = new Phonon.IPLBinauralEffectSettings { hrtf = EarHrtf };
        for (int i = 0; i < DiffuseBranch.Count; i++)
            if (Phonon.iplBinauralEffectCreate(EarContext, ref au, ref bs, out SdmEars[i]) != Phonon.IPL_STATUS_SUCCESS) return false;
        SdmOut = new float[DiffuseBranch.Count][];
        for (int i = 0; i < SdmOut.Length; i++) SdmOut[i] = new float[sub];
        return true;
    }

    /// <summary>Adds the directional part (<see cref="SdmOut"/>, one block per direction) into
    /// <see cref="Stereo"/>, each from its own direction in the head's frame.</summary>
    public void AddDirectional(int sub)
    {
        var rot = new System.Numerics.Quaternion(Volatile.Read(ref _rx), Volatile.Read(ref _ry), Volatile.Read(ref _rz), Volatile.Read(ref _rw));
        var toHead = System.Numerics.Quaternion.Conjugate(rot);
        for (int b = 0; b < DiffuseBranch.Count; b++)
        {
            var src = SdmOut[b];
            bool any = false;
            for (int k = 0; k < sub && !any; k++) any = src[k] != 0f;
            if (!any) continue;
            Phonon.iplAudioBufferDeinterleave(EarContext, src, ref Mono);
            var local = Phonon.SafeDirection(System.Numerics.Vector3.Transform(Direction(b), toHead));
            var ep = new Phonon.IPLBinauralEffectParams
            {
                direction = new Phonon.IPLVector3 { x = local.X, y = local.Y, z = -local.Z },
                interpolation = Phonon.IPL_HRTFINTERPOLATION_BILINEAR, spatialBlend = 1f, hrtf = EarHrtf,
            };
            Phonon.iplBinauralEffectApply(SdmEars[b], ref ep, ref Mono, ref EarBuf);
            Phonon.iplAudioBufferInterleave(EarContext, ref EarBuf, _earScratch);
            for (int i = 0; i < sub * 2; i++) Stereo[i] += _earScratch[i];
        }
    }

    /// <summary>
    /// The directions the tail arrives from: the twenty vertices of a regular dodecahedron, game world.
    /// Not fewer: N directions leave the ears about 1/sqrt(N) coherent at high frequencies, and eight
    /// (a cube's corners) measured 0.4-0.6 above 1.2 kHz.
    /// </summary>
    public static System.Numerics.Vector3 Direction(int i) => Dodecahedron[i % Dodecahedron.Length];

    private static readonly System.Numerics.Vector3[] Dodecahedron = MakeDodecahedron();

    private static System.Numerics.Vector3[] MakeDodecahedron()
    {
        float phi = (1f + MathF.Sqrt(5f)) / 2f, inv = 1f / phi;
        var v = new System.Collections.Generic.List<System.Numerics.Vector3>();
        for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2) v.Add(new(x, y, z));
        for (int a = -1; a <= 1; a += 2) for (int b = -1; b <= 1; b += 2)
        {
            v.Add(new(0, a * inv, b * phi));
            v.Add(new(a * inv, b * phi, 0));
            v.Add(new(a * phi, 0, b * inv));
        }
        // Tilted off every axis the game lines a head up with: as generated, four vertices lie in the
        // median plane when you face north (turns snap to 45 degrees), and a fifth of the tail arriving
        // from there held the ears' coherence up.
        var tilt = System.Numerics.Quaternion.CreateFromYawPitchRoll(17f * MathF.PI / 180f, 11f * MathF.PI / 180f, 0f);
        for (int i = 0; i < v.Count; i++) v[i] = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Transform(v[i], tilt));
        return v.ToArray();
    }

    /// <param name="sampleRate">The mixer's rate. Every filter and every velvet tap is laid out in time,
    /// so the tail is the same tail at any rate.</param>
    public DiffuseTail(int sampleRate)
    {
        SampleRate = sampleRate > 0 ? sampleRate : OpenFPS.Audio.Fmod.MixerQuality.DefaultRate;
        _lpA = 1f - MathF.Exp(-2f * MathF.PI * SplitHz / SampleRate);
        _loL1 = Biquad.LowPass(EarSplitHz, SampleRate); _loL2 = Biquad.LowPass(EarSplitHz, SampleRate);
        _hiL1 = Biquad.HighPass(EarSplitHz, SampleRate); _hiL2 = Biquad.HighPass(EarSplitHz, SampleRate);
        _loR1 = Biquad.LowPass(EarSplitHz, SampleRate); _loR2 = Biquad.LowPass(EarSplitHz, SampleRate);
        _hiR1 = Biquad.HighPass(EarSplitHz, SampleRate); _hiR2 = Biquad.HighPass(EarSplitHz, SampleRate);
        (_earL, _earR) = DiffuseBranch.EarPair(101, rate: SampleRate);
    }

    /// <summary>Forgets everything it holds: the branches, the split filters, the ears. Mixer thread
    /// (after a non-finite block, NonFinite); allocation-free.</summary>
    public void Reset()
    {
        foreach (var e in Ears) if (e != IntPtr.Zero) Phonon.iplBinauralEffectReset(e);
        foreach (var e in SdmEars) if (e != IntPtr.Zero) Phonon.iplBinauralEffectReset(e);
        foreach (var br in Branches) br?.Reset();
        _earL.Reset(); _earR.Reset();
        _loL1.Reset(); _loL2.Reset(); _hiL1.Reset(); _hiL2.Reset();
        _loR1.Reset(); _loR2.Reset(); _hiR1.Reset(); _hiR2.Reset();
        _a1 = _a2 = _b1 = 0f;
        for (int b = 0; b < _branchGain.Length; b++) _branchGain[b] = 1f;
        Array.Clear(Stereo); Array.Clear(Low);
        foreach (var x in LateIn) Array.Clear(x);
        foreach (var x in SdmOut) Array.Clear(x);
    }

    /// <summary>The tail's renderer, or null when Steam Audio will not make its ears. It plays through
    /// <paramref name="hrtf"/>; <paramref name="calibrateWith"/> (the same head, another Steam Audio
    /// object) is what its calibration applies, when it is made on another thread than the one that plays
    /// <paramref name="hrtf"/>: an HRTF applied from two threads at once gives both garbage (two
    /// calibrations at once measured the head's diffuse-field gain at +17 to +30 dB, alone -0.64).</summary>
    public static DiffuseTail? Create(IntPtr context, int subFrame, int channels, IntPtr hrtf, int sampleRate, IntPtr calibrateWith = default)
    {
        if (hrtf == IntPtr.Zero) return null;
        // Its ears are calibrated on a second of noise: 100-450 ms, made where a room's reverb stage is added.
        OpenFPS.Audio.Core.PlacementThread.Heavy("A room's traced tail");
        var d = new DiffuseTail(sampleRate) { Context = context };
        for (int i = 0; i < DiffuseBranch.Count; i++) d.Branches[i] = new DiffuseBranch(i, rate: d.SampleRate);
        d.W = new float[subFrame]; d.Branch = new float[subFrame]; d.Low = new float[subFrame];
        d.LateIn = new float[DiffuseBranch.Count][];
        for (int i = 0; i < DiffuseBranch.Count; i++) d.LateIn[i] = new float[subFrame];
        Phonon.iplAudioBufferAllocate(context, 1, subFrame, ref d.Mono);
        if (!d.CreateEars(context, subFrame, calibrateWith != IntPtr.Zero ? calibrateWith : hrtf)) { d.Release(); return null; }
        d.CalibrateBinaural(subFrame, channels);
        d.SdmReady = d.CreateSdmEars(subFrame);
        d.EarHrtf = hrtf;
        return d;
    }

    public void Release()
    {
        for (int i = 0; i < Ears.Length; i++)
            if (Ears[i] != IntPtr.Zero) Phonon.iplBinauralEffectRelease(ref Ears[i]);
        for (int i = 0; i < SdmEars.Length; i++)
            if (SdmEars[i] != IntPtr.Zero) Phonon.iplBinauralEffectRelease(ref SdmEars[i]);
        if (EarBuf.data != IntPtr.Zero) Phonon.iplAudioBufferFree(EarContext, ref EarBuf);
        if (Mono.data != IntPtr.Zero) Phonon.iplAudioBufferFree(Context, ref Mono);
    }
}

/// <summary>A fixed delay, a sample at a time. Allocation-free after construction; never throws.</summary>
internal sealed class PreDelay
{
    private readonly float[] _line;
    private int _w;
    public readonly int Samples;

    public PreDelay(int samples) { Samples = Math.Max(0, samples); _line = new float[Samples + 1]; }

    public void Reset() { Array.Clear(_line); _w = 0; }

    public float Process(float x)
    {
        if (Samples == 0) return x;
        _line[_w] = x;
        _w = _w + 1 == _line.Length ? 0 : _w + 1;
        return _line[_w];       // written Samples samples ago
    }
}

internal static class TracedReverbDsp
{
    private static readonly FMOD.DSP_READ_CALLBACK _read = Read;

    /// <summary>Mixer callbacks that have started and that have finished, ever. A response published
    /// after a volatile write is stamped with the started count read then: every callback that could
    /// have read the old one had started by then, so once the finished count reaches the stamp, all of
    /// them are done with it. The mixer writes both (Interlocked), the tracer reads them; no one waits.</summary>
    private static int _started, _finished;
    public static int Started => System.Threading.Volatile.Read(ref _started);
    public static int Finished => System.Threading.Volatile.Read(ref _finished);

    /// <summary>Whether every callback that had started by <paramref name="started"/> has finished.</summary>
    public static bool BlocksPassed(int started, int finished) => finished - started >= 0;

    // ── Lining the room up with the voices ─────────────────────────────────────────────────────
    //
    // Steam Audio's binaural effect delays by its frame: an impulse ahead comes out 289 samples late at
    // the voices' 1,024 and 97 at the traced stage's 256 (--early-tail hrtf). A voice and its send leave
    // the channel together, so the room came 192 samples (4.4 ms) before the sound it answers (a click
    // 30 ms into the response landed at 25.5 ms, --clap-room probe=30). The stage's input waits the
    // difference.

    /// <summary>Where an impulse straight ahead first comes out of a binaural effect of this HRTF and
    /// frame at <paramref name="sampleRate"/>, samples: the first sample at a tenth of the peak. -1 if Steam Audio
    /// will not make one.</summary>
    public static int BinauralOnset(IntPtr context, IntPtr hrtf, int frame, int sampleRate)
    {
        if (context == IntPtr.Zero || hrtf == IntPtr.Zero || frame <= 0) return -1;
        var au = new Phonon.IPLAudioSettings { samplingRate = sampleRate, frameSize = frame };
        var bs = new Phonon.IPLBinauralEffectSettings { hrtf = hrtf };
        if (Phonon.iplBinauralEffectCreate(context, ref au, ref bs, out IntPtr fx) != Phonon.IPL_STATUS_SUCCESS) return -1;
        var inB = new Phonon.IPLAudioBuffer(); var outB = new Phonon.IPLAudioBuffer();
        Phonon.iplAudioBufferAllocate(context, 1, frame, ref inB);
        Phonon.iplAudioBufferAllocate(context, 2, frame, ref outB);
        var mono = new float[frame]; var st = new float[2 * frame];
        var y = new float[3 * frame];
        for (int b = 0; b < 4; b++)
        {
            Array.Clear(mono);
            if (b == 1) mono[0] = 1f;               // the first block warms the effect
            Phonon.iplAudioBufferDeinterleave(context, mono, ref inB);
            var p = new Phonon.IPLBinauralEffectParams
            {
                direction = new Phonon.IPLVector3 { x = 0, y = 0, z = -1 }, interpolation = Phonon.IPL_HRTFINTERPOLATION_BILINEAR,
                spatialBlend = 1f, hrtf = hrtf,
            };
            Phonon.iplBinauralEffectApply(fx, ref p, ref inB, ref outB);
            Phonon.iplAudioBufferInterleave(context, ref outB, st);
            if (b == 0) continue;
            for (int k = 0; k < frame; k++) y[(b - 1) * frame + k] = MathF.Abs(st[2 * k]) + MathF.Abs(st[2 * k + 1]);
        }
        Phonon.iplBinauralEffectRelease(ref fx);
        Phonon.iplAudioBufferFree(context, ref inB); Phonon.iplAudioBufferFree(context, ref outB);
        float pk = 0f; foreach (float v in y) pk = MathF.Max(pk, v);
        if (pk <= 0f) return -1;
        for (int i = 0; i < y.Length; i++) if (y[i] >= 0.1f * pk) return i;
        return -1;
    }

    /// <summary>How long the traced stage's input waits, samples: what the voices' binaural rendering
    /// delays a sound by, less what the stage's own does. Never negative; zero if either is unknown.</summary>
    /// <param name="noPreDelay">The lab's A/B (LabLevers.NoPreDelay): no wait, as before 2026-10-03.</param>
    public static int StagePreDelay(int voiceOnset, int stageOnset, bool noPreDelay = false)
        => noPreDelay || voiceOnset < 0 || stageOnset < 0 ? 0 : Math.Max(0, voiceOnset - stageOnset);

    public static RESULT Create(FMOD.System system, TracedReverbState state, out FMOD.DSP dsp, out GCHandle handle)
    {
        var desc = new FMOD.DSP_DESCRIPTION
        {
            pluginsdkversion = FMOD.VERSION.number,
            numinputbuffers = 1,
            numoutputbuffers = 1,
            read = _read,
        };
        RESULT res = system.createDSP(ref desc, out dsp);
        if (res == RESULT.OK)
        {
            handle = GCHandle.Alloc(state);
            dsp.setUserData(GCHandle.ToIntPtr(handle));
            dsp.setChannelFormat(0, 0, SPEAKERMODE.STEREO);
        }
        else handle = default;
        return res;
    }

    private static RESULT Read(ref DSP_STATE dsp_state, IntPtr inbuffer, IntPtr outbuffer, uint length, int inchannels, ref int outchannels)
    {
        System.Threading.Interlocked.Increment(ref _started);
        long profiled = MixerProfile.Start();
        try
        {
            // A callback on FMOD's mixer thread must never throw: the process aborts.
            try
            {
                var r = ReadCore(ref dsp_state, inbuffer, outbuffer, length, inchannels, ref outchannels);
                Guard(ref dsp_state, inbuffer, outbuffer, (int)length, inchannels, outchannels > 0 ? outchannels : 2);
                return r;
            }
            catch
            {
                unsafe
                {
                    int ch = outchannels > 0 ? outchannels : 2;
                    if (outbuffer != IntPtr.Zero) new Span<float>((void*)outbuffer, (int)length * ch).Clear();
                }
                return RESULT.OK;
            }
        }
        finally
        {
            MixerProfile.Stop(MixerProfile.Kind.TracedReverb, profiled);
            System.Threading.Interlocked.Increment(ref _finished);
        }
    }

    /// <summary>
    /// What the stage puts into the mix is always finite (NonFinite): a block with a NaN or an
    /// infinity in it, in or out, is silence, and everything the stage holds is forgotten so the
    /// next block starts clean.
    /// </summary>
    private static unsafe void Guard(ref DSP_STATE dsp_state, IntPtr inbuffer, IntPtr outbuffer, int n, int inCh, int outCh)
    {
        if (outbuffer == IntPtr.Zero) return;
        IntPtr userData = DspCallback.UserData(ref dsp_state);
        if (userData == IntPtr.Zero || GCHandle.FromIntPtr(userData).Target is not TracedReverbState s) return;
        // A bad input is reported as the input: the fault is upstream, in whatever sent it.
        bool badIn = inbuffer != IntPtr.Zero && !NonFinite.AllFinite((float*)inbuffer, n * Math.Max(1, inCh));
        if (badIn)
        {
            new Span<float>((void*)outbuffer, n * outCh).Clear();
            NonFinite.Report(ref s.NonFiniteInputReported, "traced reverb stage's input (a send into it)", null, s.Region);
        }
        if (NonFinite.Scrub((float*)outbuffer, n * outCh, ref s.NonFiniteReported, "traced reverb stage", null, s.Region) || badIn)
            s.ResetAfterFault();
    }

    /// <summary>
    /// What the bus's channels are summed with to make the tracer's one: 1/sqrt(channels), FMOD's own
    /// constant-power law. A bus is mono until a stereo voice sends to it, and then FMOD upmixes each mono
    /// send at -3.01 dB a channel (--probable-bugs scene=upmix); averaging the two took every mono source's
    /// tail 3 dB down for as long as a stereo voice was in the room.
    /// </summary>
    internal static float DownmixGain(int channels) => 1f / MathF.Sqrt(Math.Max(1, channels));

    /// <summary>
    /// The offloaded stage, a block: plays the answer to the block before, then hands this block's input (the
    /// bus's sends down to one channel, waited by the pre-delay) to the worker. Mixer thread.
    /// </summary>
    private static unsafe RESULT OffloadedBlock(TracedReverbState s, TracedReverb reverb, float* i, float* o, int n, int inchannels, int outCh)
    {
        double outSum = s.PlayPending(o, outCh, n);
        int inCh = Math.Max(1, inchannels);
        float down = DownmixGain(inCh);
        var mono = s.Staging;
        double inSum = 0, chSum = 0;
        for (int k = 0; k < n; k++)
        {
            float v = 0f;
            for (int c = 0; c < inCh; c++) { float x = i[k * inCh + c]; v += x; chSum += x * (double)x; }
            v *= down;
            if (s.Delay != null) v = s.Delay.Process(v);
            mono[k] = v;
            inSum += v * (double)v;
        }
        s.Submit(reverb, s.Gain);
        s.InEnergy += inSum; s.OutEnergy += outSum; s.ChannelEnergy += chSum / inCh; s.Channels = inCh;
        return RESULT.OK;
    }

    private static unsafe RESULT ReadCore(ref DSP_STATE dsp_state, IntPtr inbuffer, IntPtr outbuffer, uint length, int inchannels, ref int outchannels)
    {
        if (outchannels == 0) outchannels = 2;
        int outCh = outchannels, n = (int)length;
        float* o = (float*)outbuffer;
        float* i = (float*)inbuffer;

        IntPtr userData = DspCallback.UserData(ref dsp_state);
        TracedReverb? reverb = userData != IntPtr.Zero && GCHandle.FromIntPtr(userData).Target is TracedReverbState own ? own.Trace : null;
        Phonon.IPLReflectionEffectParams prm = default;
        if (userData == IntPtr.Zero || GCHandle.FromIntPtr(userData).Target is not TracedReverbState s
            || reverb == null || n != s.FrameSize || s.Effect == IntPtr.Zero
            // Offloaded, the worker reads the IR (an update goes to the first effect that reads it) and the mixer
            // does not; the listener's own room (TailOnly) is the mixer's, and waits, as silence, for a block the
            // worker still has of the time before (the buffers and the effect are one thread's at a time).
            || (s.Offload && s.TailOnly && s.InFlight)
            || (!(s.Offload && !s.TailOnly) && !reverb.TryGetParams(s.Reader, out prm)))
        {
            if (userData != IntPtr.Zero && GCHandle.FromIntPtr(userData).Target is TracedReverbState b) { b.Bailed++; b.Discard(); }
            for (int k = 0; k < n * outCh; k++) o[k] = 0f;
            return RESULT.OK;
        }
        if (s.Offload && !s.TailOnly) return OffloadedBlock(s, reverb, i, o, n, inchannels, outCh);
        s.Discard();

        // The bus's sends, down to one channel (the tracer's source is a point at the listener), run
        // through the convolution a SubFrame at a time: it answers one of ITS blocks late, and that
        // block is the room's pre-delay (TracedReverb.TracedFrame).
        var mono = s.MonoScratch;
        var st = s.StereoScratch;
        int sub = s.SubFrame > 0 ? s.SubFrame : n;
        int inCh = Math.Max(1, inchannels);
        float down = DownmixGain(inCh);
        float g = s.Gain;
        double inSum = 0, outSum = 0, chSum = 0;
        var dp = new Phonon.IPLAmbisonicsDecodeEffectParams
        {
            order = TracedReverb.Order, hrtf = s.Hrtf, orientation = s.Orientation, binaural = Phonon.IPL_TRUE,
        };
        for (int at = 0; at + sub <= n; at += sub)
        {
            for (int k = 0; k < sub; k++)
            {
                float v = 0f;
                for (int c = 0; c < inCh; c++) { float x = i[(at + k) * inCh + c]; v += x; chSum += x * (double)x; }
                v *= down;
                if (s.Delay != null) v = s.Delay.Process(v);
                mono[k] = v;
                inSum += v * (double)v;
            }
            Phonon.iplAudioBufferDeinterleave(s.WorkerContext, mono, ref s.Mono);
            if (s.TailOnly && s.Diffuse is { } dff && s.DiffuseLateConv is { } lfc && reverb.DiffuseLate is { } field)
            {
                // The late part as a field: each direction its own noise (DiffuseLate), straight to
                // the ears through its own head response, and the directional part as below.
                lfc.Set(field);
                lfc.Process(mono.AsSpan(0, sub), dff.LateIn);
                dff.LateShares = reverb.LateSdm?.LateShare;
                bool directional = dff.SdmReady && s.SdmConv != null;
                if (directional)
                {
                    s.SdmConv!.Set(reverb.LateSdm);
                    s.SdmConv.Process(mono.AsSpan(0, sub), dff.SdmOut);
                }
                dff.RenderLate(sub, directional);
                for (int k = 0; k < sub; k++)
                {
                    float l = (dff.Stereo[k * 2] + dff.Low[k]) * g, r = (dff.Stereo[k * 2 + 1] + dff.Low[k]) * g;
                    outSum += l * (double)l + r * (double)r;
                    int ok = (at + k) * outCh;
                    o[ok] = l;
                    if (outCh > 1) o[ok + 1] = r;
                    for (int c = 2; c < outCh; c++) o[ok + c] = 0f;
                }
                continue;
            }
            if (s.TailOnly && s.LateConv is { } lc)
            {
                // The traced late part itself, convolved: its level, its envelope and its decay are
                // the room's. Silent until the first trace has been read back, a fraction of a second.
                lc.SetIr(reverb.Late);
                if (s.LateOut.Length < sub) { for (int k = 0; k < n * outCh; k++) o[k] = 0f; return RESULT.OK; }
                lc.Process(mono.AsSpan(0, sub), s.LateOut.AsSpan(0, sub));
                Array.Clear(s.AmbiScratch, 0, sub * TracedReverb.Channels);
                for (int k = 0; k < sub; k++) s.AmbiScratch[k * TracedReverb.Channels] = s.LateOut[k];
                if (s.Diffuse is { } dfb)
                {
                    // Straight to the ears (DiffuseTail.RenderBinaural): no soundfield, no decode.
                    dfb.RenderBinaural(s.AmbiScratch, sub, TracedReverb.Channels);
                    // And the directional part from the walls it came off (SdmTailIr).
                    if (dfb.SdmReady && s.SdmConv is { } sc)
                    {
                        dfb.LateShares = reverb.LateSdm?.LateShare;
                        sc.Set(reverb.LateSdm);
                        sc.Process(mono.AsSpan(0, sub), dfb.SdmOut);
                        dfb.AddDirectional(sub);
                    }
                    for (int k = 0; k < sub; k++)
                    {
                        float l = (dfb.Stereo[k * 2] + dfb.Low[k]) * g, r = (dfb.Stereo[k * 2 + 1] + dfb.Low[k]) * g;
                        outSum += l * (double)l + r * (double)r;
                        int ok = (at + k) * outCh;
                        o[ok] = l;
                        if (outCh > 1) o[ok + 1] = r;
                        for (int c = 2; c < outCh; c++) o[ok + c] = 0f;
                    }
                    continue;
                }
                Phonon.iplAudioBufferDeinterleave(s.WorkerContext, s.AmbiScratch, ref s.Ambi);
            }
            else Phonon.iplReflectionEffectApply(s.Effect, ref prm, ref s.Mono, ref s.Ambi, IntPtr.Zero);
            Phonon.iplAmbisonicsDecodeEffectApply(s.Decode, ref dp, ref s.Ambi, ref s.Stereo);
            Phonon.iplAudioBufferInterleave(s.ProviderContext, ref s.Stereo, st);
            for (int k = 0; k < sub; k++)
            {
                float l = s.Left.Process(st[k * 2]) * g;
                float r = s.Right.Process(st[k * 2 + 1]) * g;
                outSum += l * (double)l + r * (double)r;
                int ok = (at + k) * outCh;
                o[ok] = l;
                if (outCh > 1) o[ok + 1] = r;
                for (int c = 2; c < outCh; c++) o[ok + c] = 0f;
            }
        }
        s.InEnergy += inSum; s.OutEnergy += outSum / 2; s.ChannelEnergy += chSum / inCh; s.Channels = inCh;
        return RESULT.OK;
    }
}
