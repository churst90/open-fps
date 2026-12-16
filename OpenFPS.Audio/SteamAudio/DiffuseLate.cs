using System.Numerics;
using System.Threading;

namespace OpenFPS.Audio.SteamAudio;

/// <summary>
/// The late tail of the room you stand in as a field: each of the tail's directions
/// (DiffuseTail.Direction) has its own independent noise under the room's averaged energy
/// (SmoothTail), each through its own head response.
///
/// Independent noise per direction is what ended the "metallic ringing tail" (Cody, 2026-10-02): one
/// noise spread by velvet filters multiplied three random spectra, 10-11 % of bins 10 dB over their
/// local median at 400-900 ms (--tail-steady), where noise has 0.1 %. See changes.md, "The late tail
/// no longer rings".
///
/// The late part starts 250 ms in (SdmTailIr.EndFadeStart), so it is convolved in blocks of
/// <see cref="Block"/> samples: a block's answer is due two blocks later, its work is spread over the
/// next block's mixer pieces, and twenty directions cost about what one did in 256-sample blocks. The
/// noise is made once (<see cref="DiffuseLateNoise"/>, faded out and faded in across each block); a
/// trace gives only the envelope per block and bin (<see cref="DiffuseLateIr"/>, from
/// SmoothTail.BuildDiffuseLate).
/// </summary>
internal sealed class DiffuseLateNoise
{
    /// <summary>The late convolution's block, samples: at most half the late part's start (250 ms,
    /// 11,025 samples), so each block's answer is due two blocks after its input.</summary>
    public const int Block = 4096;
    public readonly int SampleRate, Start, Partitions, Directions, Bins;
    /// <summary>Per direction d and block p of the response, the noise faded out across the block
    /// (N0) and faded in (N1), each zero-padded to 2 * Block and transformed: [(d * Partitions + p) * Bins + k].</summary>
    public readonly float[] N0Re, N0Im, N1Re, N1Im;
    /// <summary>Each of SmoothTail's bands as power per bin, normalised so a unit-variance noise in
    /// that band has this spectrum: [b * Bins + k].</summary>
    public readonly float[] BandShape;

    /// <summary>The first sample of the late part in the response (SdmTailIr.EndFadeStart).</summary>
    public static int StartFor(int sampleRate) => (int)(SdmTailIr.EndFadeStart * sampleRate);
    /// <summary>Blocks of the response from its start to <paramref name="irLength"/>.</summary>
    public static int PartitionsFor(int sampleRate, int irLength) => Math.Max(1, (irLength - StartFor(sampleRate) + Block - 1) / Block);

    /// <summary>How long the late field may play, seconds from the response's start: a long room's whole
    /// decay (the City Hall lobby's RT60 is 4.2-4.5 s), not the two seconds a trace is read back over
    /// (SmoothTail.BuildDiffuseLate carries the measured decay on past the trace). A room only pays for the
    /// blocks its own decay reaches (DiffuseLateIr.Partitions); this bounds the noise made once and the
    /// convolver's input history.</summary>
    public const double LateSeconds = 4.5;
    /// <summary>The late field's length in samples.</summary>
    public static int LengthFor(int sampleRate) => (int)(LateSeconds * sampleRate);
    /// <summary>The first two seconds' blocks keep the noise they always had; blocks past them have a noise of their own.</summary>
    private static int FirstPartitions(int sampleRate) => PartitionsFor(sampleRate, 2 * sampleRate);

    public DiffuseLateNoise(int sampleRate, int irLength, int directions, int seed = 5150)
    {
        SampleRate = sampleRate; Directions = directions; Bins = Block + 1;
        Start = StartFor(sampleRate);
        if (Start < 2 * Block) throw new ArgumentException("The late part starts too early for the late field's block.");
        Partitions = PartitionsFor(sampleRate, irLength);
        int count = directions * Partitions * Bins, n = 2 * Block;
        N0Re = new float[count]; N0Im = new float[count]; N1Re = new float[count]; N1Im = new float[count];
        var fft = new Fft(n);
        var re = new float[n]; var im = new float[n];
        // Two passes so that the first two seconds' noise is the noise it was before the field was
        // extended: direction by direction through the first blocks, then the later blocks from a
        // second generator.
        int first = Math.Min(Partitions, FirstPartitions(sampleRate));
        for (int pass = 0; pass < 2; pass++)
        {
        var rng = new Random(pass == 0 ? seed : seed + 1);
        for (int d = 0; d < directions; d++)
            for (int p = pass == 0 ? 0 : first; p < (pass == 0 ? first : Partitions); p++)
            {
                // Two real signals in one transform: the faded-out noise as the real part, the
                // faded-in as the imaginary, separated after by their symmetry.
                Array.Clear(re); Array.Clear(im);
                for (int t = 0; t < Block; t++)
                {
                    double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
                    float w = (float)(Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2));
                    float u = (t + 0.5f) / Block;
                    re[t] = w * (1f - u); im[t] = w * u;
                }
                fft.Forward(re, im);
                int o = (d * Partitions + p) * Bins;
                for (int k = 0; k < Bins; k++)
                {
                    int m = (n - k) % n;
                    // X = (Z[k] + conj Z[n-k]) / 2, Y = (Z[k] - conj Z[n-k]) / 2i
                    N0Re[o + k] = 0.5f * (re[k] + re[m]); N0Im[o + k] = 0.5f * (im[k] - im[m]);
                    N1Re[o + k] = 0.5f * (im[k] + im[m]); N1Im[o + k] = -0.5f * (re[k] - re[m]);
                }
            }
        }

        // The bands' power per bin through the same Butterworth tree SmoothTail measures with.
        int nb = SmoothTail.Bands;
        BandShape = new float[nb * Bins];
        for (int b = 0; b < nb; b++)
        {
            double mean = 0;
            var pw = new double[Bins];
            for (int k = 0; k < Bins; k++)
            {
                pw[k] = SmoothTail.BandPower(b, (double)k * sampleRate / n, sampleRate);
                mean += (k == 0 || k == Block ? 1 : 2) * pw[k];
            }
            mean /= n;
            for (int k = 0; k < Bins; k++) BandShape[b * Bins + k] = mean > 0 ? (float)(pw[k] / mean) : 0f;
        }
    }

    private static readonly object Gate = new();
    private static DiffuseLateNoise? _shared;

    /// <summary>The one set of noise, made on first use (about a second; the tracer thread asks).</summary>
    public static DiffuseLateNoise Shared(int sampleRate, int irLength, int directions)
    {
        lock (Gate)
        {
            var s = _shared;
            if (s == null || s.SampleRate != sampleRate || s.Directions != directions || s.Partitions != PartitionsFor(sampleRate, irLength))
                _shared = s = new DiffuseLateNoise(sampleRate, irLength, directions);
            return s;
        }
    }
}

/// <summary>
/// One trace's late field, ready for <see cref="DiffuseLateConvolver"/>: per block of the response and
/// per frequency bin, the amplitude at the block's start (A0) and end (A1). The same for every
/// direction; how much of the field comes from each is the renderer's gain (DiffuseTail's late shares).
/// </summary>
internal sealed class DiffuseLateIr
{
    public readonly DiffuseLateNoise Noise;
    /// <summary>Blocks in use: the response is cut where what remains is 70 dB under the whole.</summary>
    public int Partitions { get; private set; }
    /// <summary>[p * Bins + k].</summary>
    public float[] A0, A1;
    /// <summary>Per band b and block p, the amplitude per sample at the block's start and end:
    /// [b * Partitions + p]. A unit-variance noise in that band times these is what is played.</summary>
    public float[] C0, C1;
    /// <summary>Each direction's energy (every direction carries the same).</summary>
    public double Energy { get; private set; }

    /// <summary>Readers holding it: see <see cref="LateTailIr.Holds"/>. Mixer and tail workers write it,
    /// the tracer reads it before pooling.</summary>
    internal int Holds;
    /// <summary>Given out by a ResponsePool: only such a response is pooled again.</summary>
    internal bool Pooled;

    public int Start => Noise.Start;
    public int Bins => Noise.Bins;

    internal static DiffuseLateIr New(DiffuseLateNoise noise) => new(noise);

    private DiffuseLateIr(DiffuseLateNoise noise)
    {
        Noise = noise;
        A0 = A1 = C0 = C1 = Array.Empty<float>();
    }

    /// <summary>A convolver takes it for reading; mixer or tail-worker thread.</summary>
    internal void Acquire() => Interlocked.Increment(ref Holds);
    /// <summary>As above, once it has moved on to another response.</summary>
    internal void Release() => Interlocked.Decrement(ref Holds);

    /// <summary>Rewrites the response from per-band amplitudes <paramref name="c0"/> and
    /// <paramref name="c1"/> of <paramref name="partitions"/> blocks, laid band after band with
    /// <paramref name="stride"/> blocks each. Tracer thread.</summary>
    internal void Fill(int partitions, int stride, float[] c0, float[] c1, double energy)
    {
        int bins = Noise.Bins, nb = SmoothTail.Bands;
        Partitions = Math.Clamp(partitions, 1, Noise.Partitions); Energy = energy;
        int need = Partitions * bins;
        if (A0.Length < need) { A0 = new float[need]; A1 = new float[need]; }
        int needC = nb * Partitions;
        if (C0.Length < needC) { C0 = new float[needC]; C1 = new float[needC]; }
        for (int b = 0; b < nb; b++)
        {
            Array.Copy(c0, b * stride, C0, b * Partitions, Partitions);
            Array.Copy(c1, b * stride, C1, b * Partitions, Partitions);
        }
        var shape = Noise.BandShape;
        Span<double> xx0 = stackalloc double[nb], xx1 = stackalloc double[nb];
        for (int p = 0; p < Partitions; p++)
        {
            for (int b = 0; b < nb; b++)
            {
                double x0 = C0[b * Partitions + p], x1 = C1[b * Partitions + p];
                xx0[b] = x0 * x0; xx1[b] = x1 * x1;
            }
            int ao = p * bins;
            for (int k = 0; k < bins; k++)
            {
                double s0 = 0, s1 = 0;
                for (int b = 0; b < nb; b++)
                {
                    double sh = shape[b * bins + k];
                    s0 += xx0[b] * sh; s1 += xx1[b] * sh;
                }
                A0[ao + k] = (float)Math.Sqrt(s0); A1[ao + k] = (float)Math.Sqrt(s1);
            }
        }
    }

    /// <summary>Direction <paramref name="dir"/>'s response in time, from the response's time zero:
    /// for the lab and the tests. Each block's spill past its end is laid after it, as the
    /// convolution plays it to within the spill's few milliseconds.</summary>
    public float[] ToTime(int dir)
    {
        int B = DiffuseLateNoise.Block, n = 2 * B, bins = Bins;
        var y = new float[Start + (Partitions + 1) * B];
        var fft = new Fft(n);
        var re = new float[n]; var im = new float[n];
        var nz = Noise;
        for (int p = 0; p < Partitions; p++)
        {
            int o = (dir * nz.Partitions + p) * bins, a = p * bins;
            for (int k = 0; k < bins; k++)
            {
                re[k] = A0[a + k] * nz.N0Re[o + k] + A1[a + k] * nz.N1Re[o + k];
                im[k] = A0[a + k] * nz.N0Im[o + k] + A1[a + k] * nz.N1Im[o + k];
            }
            for (int k = 1; k < B; k++) { re[n - k] = re[k]; im[n - k] = -im[k]; }
            fft.Inverse(re, im);
            int at = Start + p * B;
            // [0, 1.5 B) after the block's start; the last half block is before it (the spill of a
            // zero-phase shaping, wrapped).
            for (int t = 0; t < n; t++)
            {
                int i = t < n * 3 / 4 ? at + t : at + t - n;
                if (i >= 0 && i < y.Length) y[i] += re[t];
            }
        }
        return y;
    }
}

/// <summary>
/// Convolves one channel through a <see cref="DiffuseLateIr"/> into one signal per direction, in
/// blocks of <see cref="DiffuseLateNoise.Block"/> fed and read in the mixer's pieces. A complete
/// block's answer, due two blocks later, is worked out a pair of directions at a time over the next
/// block's pieces and parked in a ring per direction. A new trace takes over across one block, worked
/// out through both and crossfaded. Mixer thread: nothing allocates after construction and nothing
/// throws.
/// </summary>
internal sealed class DiffuseLateConvolver : ITailJob
{
    private readonly int _sub, _block, _bins, _steps, _maxP, _dirs, _pairs, _start, _ring;
    private readonly Fft _fft;
    private readonly float[] _frame;                 // the previous block, then the one filling
    private int _fill;
    private readonly float[] _fdlRe, _fdlIm;         // input spectra, a ring of _maxP blocks
    private int _head;
    private readonly float[][] _out;                 // per direction, a ring of _ring samples
    private long _now;                               // samples taken in so far
    private long _period = -1;                       // the block whose answer is being worked out
    private int _step, _units, _done;
    private bool _fading;
    /// <summary>The field playing and the one taken over to, each with its own hold: a fade reads the
    /// latched one for a whole block, across several mixer pieces, after Set may have moved on. Mixer thread.</summary>
    private DiffuseLateIr? _cur, _latched;
    private volatile DiffuseLateIr? _next;
    private readonly float[] _re, _im, _aRe, _aIm, _bRe, _bIm;

    // Offloaded (a worker does the transforms and the answers; the mixer copies a block in and an answer out).
    // The answer to a block is due about 160 ms after it is handed over, so a worker has that long.
    private const int Slots = 4;
    private readonly bool _offload;
    private float[][]? _jIn, _res;                   // per slot: the 2-block frame in, dirs * block answers out
    private DiffuseLateIr?[]? _jCur, _jLat;
    private bool[]? _jFading, _jLateCounted;
    private int[]? _jUnits, _jGap, _jEpoch;
    private long[]? _jT0;
    private int _nSubmitted, _nIngested, _skipped, _epoch;   // mixer's
    private int _submittedV, _completedV;            // published to the worker, and back
    private int _wEpoch = -1;             // worker's

    /// <summary>What the last block's work cost, for the lab: ticks per mixer piece, the largest.</summary>
    public long WorstTicks;

    /// <param name="offload">The transforms and answers run on a TailWorkers thread, bit for bit the same
    /// as inline; a block the worker is late with is counted and played as silence.</param>
    public DiffuseLateConvolver(int sub, int maxPartitions, int directions, int start, bool offload = false)
    {
        _sub = sub; _block = DiffuseLateNoise.Block; _bins = _block + 1;
        if (_block % sub != 0) throw new ArgumentException("The mixer's piece must divide the late block.", nameof(sub));
        if (start < 2 * _block) throw new ArgumentException("The late part starts too early.", nameof(start));
        _steps = _block / sub; _maxP = Math.Max(1, maxPartitions); _dirs = directions; _pairs = (directions + 1) / 2;
        _start = start; _ring = start + 2 * _block;
        _fft = new Fft(2 * _block);
        _frame = new float[2 * _block];
        _fdlRe = new float[_maxP * _bins]; _fdlIm = new float[_maxP * _bins];
        _out = new float[directions][];
        for (int d = 0; d < directions; d++) _out[d] = new float[_ring];
        _re = new float[2 * _block]; _im = new float[2 * _block];
        _aRe = new float[_bins]; _aIm = new float[_bins]; _bRe = new float[_bins]; _bIm = new float[_bins];
        _head = _maxP - 1;
        if (!offload) return;
        _offload = true;
        _jIn = new float[Slots][]; _res = new float[Slots][];
        for (int i = 0; i < Slots; i++) { _jIn[i] = new float[2 * _block]; _res[i] = new float[directions * _block]; }
        _jCur = new DiffuseLateIr?[Slots]; _jLat = new DiffuseLateIr?[Slots];
        _jFading = new bool[Slots]; _jLateCounted = new bool[Slots];
        _jUnits = new int[Slots]; _jGap = new int[Slots]; _jEpoch = new int[Slots]; _jT0 = new long[Slots];
        TailWorkers.Register(this);
    }

    /// <summary>The field to play from the next block on; null fades it out. Mixer thread (or the lab's
    /// one thread): it holds the response until the worker has answered the last block that references it.</summary>
    public void Set(DiffuseLateIr? ir)
    {
        if (ir != null && (ir.Start != _start || ir.Partitions > _maxP || ir.Noise.Directions < _dirs)) return;
        if (ReferenceEquals(ir, _next)) return;
        ir?.Acquire();
        var old = _next;
        _next = ir;
        old?.Release();
    }

    /// <summary>One piece of <paramref name="input"/> in; one piece per direction out, into
    /// <paramref name="outputs"/>[d].</summary>
    public void Process(ReadOnlySpan<float> input, float[][] outputs)
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_offload) Ingest();
        // What is due now: worked out at least a block ago.
        int at = (int)(_now % _ring);
        for (int d = 0; d < _dirs; d++)
        {
            var o = outputs[d]; var r = _out[d];
            for (int i = 0, j = at; i < _sub; i++, j = j + 1 == _ring ? 0 : j + 1) { o[i] = r[j]; r[j] = 0f; }
        }
        input.Slice(0, _sub).CopyTo(_frame.AsSpan(_block + _fill, _sub));
        _fill += _sub;
        _now += _sub;

        // This piece's share of the last block's answer.
        if (_offload) { }
        else if (_period >= 0)
        {
            int target = (int)((long)(_step + 1) * _units / _steps);
            while (_done < target) Unit(_done++, _cur, _latched, _fading, _period * _block + _start, _out, null);
            _step++;
        }
        if (_fill == _block)
        {
            if (_period >= 0)
            {
                if (!_offload) while (_done < _units) Unit(_done++, _cur, _latched, _fading, _period * _block + _start, _out, null);
                if (_fading)
                {
                    var old = _cur;
                    _cur = _latched;
                    if (!ReferenceEquals(old, _cur)) { _cur?.Acquire(); old?.Release(); }
                }
            }
            if (_offload) Submit(); else Begin();
            _fill = 0;
        }
        long dt = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        if (dt > WorstTicks) WorstTicks = dt;
    }

    /// <summary>Takes the newest field for the block about to be planned, holding it until the next.</summary>
    private void Latch()
    {
        var next = _next;
        if (ReferenceEquals(next, _latched)) return;
        next?.Acquire();
        _latched?.Release();
        _latched = next;
    }

    /// <summary>Drops every hold, for a stage being freed: no DSP plays it and its worker is drained, so
    /// the tracer may pool what it played. Not the mixer thread.</summary>
    public void LetGo()
    {
        _next?.Release(); _next = null;
        _latched?.Release(); _latched = null;
        _cur?.Release(); _cur = null;
    }

    /// <summary>A block of input is complete: transform it, and plan its answer.</summary>
    private void Begin()
    {
        Array.Copy(_frame, _re, 2 * _block);
        Array.Clear(_im);
        _fft.Forward(_re, _im);
        _head = (_head + 1) % _maxP;
        Array.Copy(_re, 0, _fdlRe, _head * _bins, _bins);
        Array.Copy(_im, 0, _fdlIm, _head * _bins, _bins);
        Array.Copy(_frame, _block, _frame, 0, _block);
        _period = _now / _block - 1;
        _step = 0; _done = 0;
        Latch();
        // The first field starts as it is: nothing was playing to fade from.
        _fading = !ReferenceEquals(_latched, _cur) && _cur != null;
        if (!_fading && !ReferenceEquals(_cur, _latched)) { _latched?.Acquire(); _cur = _latched; }
        _units = _cur == null && _latched == null ? 0 : _pairs * (_fading ? 2 : 1);
    }

    /// <summary>One pair of directions' answer to the block, through the current field or (while
    /// one takes over from another) through the old or the new. Into <paramref name="rings"/> (inline: each
    /// direction's ring) or <paramref name="flat"/> (offloaded: a block per direction).</summary>
    private void Unit(int u, DiffuseLateIr? cur, DiffuseLateIr? latched, bool fading, long t0, float[][]? rings, float[]? flat)
    {
        int pair = fading ? u / 2 : u;
        bool newer = !fading || u % 2 == 1;
        var ir = fading ? (newer ? latched : cur) : cur;
        int da = 2 * pair, db = da + 1;
        bool hasB = db < _dirs;
        int n = 2 * _block;
        if (ir == null) { Array.Clear(_re); Array.Clear(_im); }
        else
        {
            Spectrum(ir, da, hasB ? db : -1);
            // Two real answers in one inverse transform: C = A + iB.
            for (int k = 0; k < _bins; k++) { _re[k] = _aRe[k] - _bIm[k]; _im[k] = _aIm[k] + _bRe[k]; }
            for (int k = 1; k < _block; k++) { _re[n - k] = _aRe[k] + _bIm[k]; _im[n - k] = -_aIm[k] + _bRe[k]; }
            _fft.Inverse(_re, _im);
        }
        // Overlap-save: the second half is the answer to the block.
        if (rings != null)
        {
            Write(rings[da], 0, _ring, t0, _re, fading, newer);
            if (hasB) Write(rings[db], 0, _ring, t0, _im, fading, newer);
        }
        else
        {
            Write(flat!, da * _block, _block, 0, _re, fading, newer);
            if (hasB) Write(flat!, db * _block, _block, 0, _im, fading, newer);
        }
    }

    private void Write(float[] ring, int off, int len, long t0, float[] y, bool fading, bool newer)
    {
        int j = (int)(t0 % len);
        for (int i = 0; i < _block; i++, j = j + 1 == len ? 0 : j + 1)
        {
            float v = y[_block + i];
            if (!fading || !newer) ring[off + j] = v;
            else
            {
                float up = 0.5f - 0.5f * MathF.Cos(MathF.PI * (i + 0.5f) / _block);
                ring[off + j] = ring[off + j] * (1f - up) + v * up;
            }
        }
    }

    /// <summary>Offloaded: a block is complete. Its frame and the field go to the worker, which answers
    /// it. Mixer thread, no allocation, no wait.</summary>
    private void Submit()
    {
        _period = _now / _block - 1;
        Latch();
        _fading = !ReferenceEquals(_latched, _cur) && _cur != null;
        if (!_fading && !ReferenceEquals(_cur, _latched)) { _latched?.Acquire(); _cur = _latched; }
        _units = _cur == null && _latched == null ? 0 : _pairs * (_fading ? 2 : 1);
        if (_nSubmitted - Volatile.Read(ref _completedV) >= Slots)
        {
            // The worker is four blocks behind: this block goes unanswered, and the worker is told
            // so (its history keeps its place).
            TailWorkers.CountLate(); _skipped++;
        }
        else
        {
            int s = _nSubmitted % Slots;
            Array.Copy(_frame, _jIn![s], 2 * _block);
            _jCur![s] = _cur; _jLat![s] = _latched; _jFading![s] = _fading; _jUnits![s] = _units;
            _jCur[s]?.Acquire(); _jLat[s]?.Acquire();   // the worker holds them until the job is done
            _jGap![s] = _skipped; _skipped = 0; _jEpoch![s] = _epoch; _jLateCounted![s] = false;
            _jT0![s] = _now - _block + _start;
            _nSubmitted++;
            Volatile.Write(ref _submittedV, _nSubmitted);
        }
        Array.Copy(_frame, _block, _frame, 0, _block);
    }

    /// <summary>Offloaded: moves the answers the worker has finished into the rings. One that is late
    /// is counted, and what is left of it is played once it comes.</summary>
    private void Ingest()
    {
        while (_nIngested < _nSubmitted)
        {
            int s = _nIngested % Slots;
            long t0 = _jT0![s];
            if (t0 + _block <= _now) { if (!_jLateCounted![s] && _nIngested >= Volatile.Read(ref _completedV)) TailWorkers.CountLate(); _nIngested++; continue; }
            if (_nIngested >= Volatile.Read(ref _completedV))
            {
                if (t0 < _now + _sub && !_jLateCounted![s]) { _jLateCounted[s] = true; TailWorkers.CountLate(); }
                return;
            }
            // Only what is still ahead of the read position: behind it, a ring cell would sound a lap late.
            int i0 = t0 < _now ? (int)(_now - t0) : 0;
            var res = _res![s];
            for (int d = 0; d < _dirs; d++)
            {
                var r = _out[d]; int o = d * _block;
                int j = (int)((t0 + i0) % _ring);
                for (int i = i0; i < _block; i++, j = j + 1 == _ring ? 0 : j + 1) r[j] = res[o + i];
            }
            _nIngested++;
        }
    }

    /// <summary>Tests and the lab: waits until the worker has answered everything handed over.</summary>
    public void Drain()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (Volatile.Read(ref _completedV) < _nSubmitted && sw.ElapsedMilliseconds < 5000) Thread.Sleep(0);
    }

    /// <summary>Worker thread: the next handed-over block's transform and answers.</summary>
    public bool TryRun()
    {
        int done = Volatile.Read(ref _completedV);
        if (done >= Volatile.Read(ref _submittedV)) return false;
        int s = done % Slots;
        if (_jEpoch![s] != _wEpoch)
        {
            // A reset on the mixer: nothing before it is in the history any more.
            Array.Clear(_fdlRe); Array.Clear(_fdlIm); _head = _maxP - 1; _wEpoch = _jEpoch[s];
        }
        for (int g = Math.Min(_jGap![s], _maxP); g > 0; g--)
        {
            _head = (_head + 1) % _maxP;
            Array.Clear(_fdlRe, _head * _bins, _bins); Array.Clear(_fdlIm, _head * _bins, _bins);
        }
        Array.Copy(_jIn![s], _re, 2 * _block);
        Array.Clear(_im);
        _fft.Forward(_re, _im);
        _head = (_head + 1) % _maxP;
        Array.Copy(_re, 0, _fdlRe, _head * _bins, _bins);
        Array.Copy(_im, 0, _fdlIm, _head * _bins, _bins);
        Array.Clear(_res![s]);
        for (int u = 0; u < _jUnits![s]; u++) Unit(u, _jCur![s], _jLat![s], _jFading![s], 0, null, _res[s]);
        _jCur![s]?.Release(); _jLat![s]?.Release();
        _jCur![s] = null; _jLat![s] = null;
        Volatile.Write(ref _completedV, done + 1);
        return true;
    }

    /// <summary>Sum over the response's blocks of the delayed input spectra times directions
    /// <paramref name="da"/>'s and <paramref name="db"/>'s noise (none: -1) under the trace's
    /// envelope, into _a and _b. The two in one pass: the input and the envelope are read once.</summary>
    private void Spectrum(DiffuseLateIr ir, int da, int db)
    {
        Array.Clear(_aRe); Array.Clear(_aIm); Array.Clear(_bRe); Array.Clear(_bIm);
        var nz = ir.Noise;
        int bins = _bins, vec = Vector<float>.Count;
        bool two = db >= 0;
        for (int p = 0; p < ir.Partitions; p++)
        {
            int slot = _head - p; if (slot < 0) slot += _maxP;
            int xo = slot * bins, na = (da * nz.Partitions + p) * bins, nb = ((two ? db : da) * nz.Partitions + p) * bins, ao = p * bins, k = 0;
            for (; k + vec <= bins; k += vec)
            {
                var a0 = new Vector<float>(ir.A0, ao + k); var a1 = new Vector<float>(ir.A1, ao + k);
                var xr = new Vector<float>(_fdlRe, xo + k); var xi = new Vector<float>(_fdlIm, xo + k);
                // The envelope times the input once; then each direction's two noises.
                var ur0 = a0 * xr; var ui0 = a0 * xi; var ur1 = a1 * xr; var ui1 = a1 * xi;
                var hr0 = new Vector<float>(nz.N0Re, na + k); var hi0 = new Vector<float>(nz.N0Im, na + k);
                var hr1 = new Vector<float>(nz.N1Re, na + k); var hi1 = new Vector<float>(nz.N1Im, na + k);
                (new Vector<float>(_aRe, k) + ur0 * hr0 - ui0 * hi0 + ur1 * hr1 - ui1 * hi1).CopyTo(_aRe, k);
                (new Vector<float>(_aIm, k) + ur0 * hi0 + ui0 * hr0 + ur1 * hi1 + ui1 * hr1).CopyTo(_aIm, k);
                if (!two) continue;
                hr0 = new Vector<float>(nz.N0Re, nb + k); hi0 = new Vector<float>(nz.N0Im, nb + k);
                hr1 = new Vector<float>(nz.N1Re, nb + k); hi1 = new Vector<float>(nz.N1Im, nb + k);
                (new Vector<float>(_bRe, k) + ur0 * hr0 - ui0 * hi0 + ur1 * hr1 - ui1 * hi1).CopyTo(_bRe, k);
                (new Vector<float>(_bIm, k) + ur0 * hi0 + ui0 * hr0 + ur1 * hi1 + ui1 * hr1).CopyTo(_bIm, k);
            }
            for (; k < bins; k++)
            {
                float a0 = ir.A0[ao + k], a1 = ir.A1[ao + k], xr = _fdlRe[xo + k], xi = _fdlIm[xo + k];
                float ur0 = a0 * xr, ui0 = a0 * xi, ur1 = a1 * xr, ui1 = a1 * xi;
                _aRe[k] += ur0 * nz.N0Re[na + k] - ui0 * nz.N0Im[na + k] + ur1 * nz.N1Re[na + k] - ui1 * nz.N1Im[na + k];
                _aIm[k] += ur0 * nz.N0Im[na + k] + ui0 * nz.N0Re[na + k] + ur1 * nz.N1Im[na + k] + ui1 * nz.N1Re[na + k];
                if (!two) continue;
                _bRe[k] += ur0 * nz.N0Re[nb + k] - ui0 * nz.N0Im[nb + k] + ur1 * nz.N1Re[nb + k] - ui1 * nz.N1Im[nb + k];
                _bIm[k] += ur0 * nz.N0Im[nb + k] + ui0 * nz.N0Re[nb + k] + ur1 * nz.N1Im[nb + k] + ui1 * nz.N1Re[nb + k];
            }
        }
    }

    public void Reset()
    {
        Array.Clear(_frame);
        if (!_offload) { Array.Clear(_fdlRe); Array.Clear(_fdlIm); }
        foreach (var r in _out) Array.Clear(r);
        _fill = 0; _period = -1;
        // The worker's history is cleared by it, at the next block it takes (the epoch); what is in flight is let go.
        if (_offload) { _epoch++; _nIngested = _nSubmitted; _skipped = 0; }
    }
}
