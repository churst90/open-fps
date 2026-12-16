using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace OpenFPS.Audio.SteamAudio;

/// <summary>
/// The tail of the place you stand in, played as a late field is: noise under the room's energy
/// envelope (Polack), arriving from where the room sends it. Measured from each trace as energy,
/// averaged over traces, and played through noise that never changes.
///
/// The trace is redone four times a second and its first-order channels are a Monte Carlo estimate
/// (8,192 rays): split sample by sample (SdmTailIr.Build), the tail's directions were shuffled each
/// trace and a steady hum's harmonics swung 2.4-3.9 dB from one 54 ms window to the next, the
/// reflections "bouncing around". The omnidirectional channel is steady (correlation 1.000 standing,
/// --tail-steady).
///
/// Each trace: (1) measure the omni channel's energy per octave band per <see cref="Frame"/>, and for
/// the directional part each sample's energy to the direction its intensity points, summed over a few
/// wide cells of time and frequency (<see cref="SegmentEdges"/>, two band groups); (2) average in
/// energy (<see cref="Add"/>): long while you stand, short while you walk, a fresh start in a new
/// room; (3) play fixed noise per band and direction under the square root of the average.
/// </summary>
internal sealed class SmoothTail
{
    /// <summary>The frame the energy is measured in: the traced block, 5.8 ms at 44.1 kHz.</summary>
    public const int Frame = 256;

    /// <summary>
    /// Band edges, Hz: octaves, centred on 63 Hz to 16 kHz. Steam Audio traces in three bands but is
    /// not flat inside them (about 5 dB down round its 800 Hz crossover): five bands put the tail up to
    /// 4.4 dB off the trace's own spectrum in third octaves (--tail-steady), octaves 1-2 dB above 200 Hz.
    /// </summary>
    public static readonly float[] EdgesHz = { 88f, 177f, 355f, 710f, 1420f, 2840f, 5680f, 11360f };
    private const int EdgeCount = 8;
    public static int Bands => EdgesHz.Length + 1;

    /// <summary>
    /// The first band whose directional part follows the trace's directions (355 Hz up); below it the
    /// directional part arrives evenly from all directions. Split by the trace, a 110 Hz hum's low
    /// harmonics swung 3 dB; played through the diffuse late path instead, the tail lost 5 dB at 250 Hz
    /// in its first 250 ms. A head tells little of where a late sound under about 350 Hz comes from.
    /// </summary>
    public const int DirFromBand = 3;
    /// <summary>The directional part's two band groups: 355 Hz-2.8 kHz and 2.8 kHz up.</summary>
    public const int DirHighBand = 6;
    public const int Groups = 2;
    /// <summary>
    /// The time cells the directions are estimated over, seconds from the sound: shorter early, where
    /// separate reflections come from separate walls, longer later, where the trace's directions are
    /// mostly noise. Each holds 1,100-5,100 samples.
    /// </summary>
    public static readonly float[] SegmentEdges = { 0f, 0.025f, 0.05f, 0.075f, 0.1f, 0.133f, 0.175f, 0.233f, 0.35f };
    public static int Segments => SegmentEdges.Length - 1;

    /// <summary>How much a new trace counts while you stand still. A quarter: a step change is
    /// 90 % in after eight traces (2 s), and the average holds about seven traces' worth.</summary>
    public const double StillWeight = 0.25;
    /// <summary>Within this of where the average stands, it is the same place.</summary>
    public const float StillMetres = 0.5f;
    /// <summary>Past this from it, the average starts again from the new trace.</summary>
    public const float MovedMetres = 1.0f;
    /// <summary>After the scene changes (a door moved), a trace counts at least this much.</summary>
    public const double SceneWeight = 0.5;
    /// <summary>A trace whose late energy is this far from the average is another room: start again.</summary>
    public const double JumpDb = 6.0;

    public readonly int SampleRate, Length, Frames, DirFrames, DirCount;
    private readonly int _dirLength;

    // The average, in energy. _omni[b * Frames + f]; _share[(g * Segments + s) * DirCount + d].
    private readonly double[] _omni, _share, _cov;
    private Vector3 _where;
    private int _place = int.MinValue;
    private bool _empty = true;
    /// <summary>The sample the response starts at: the first reflection (EarlyCopies.FirstArrival), or
    /// the trace's own first sample when the geometry is not known.</summary>
    private int _start;
    public int Start => _start;
    /// <summary>The lab's A/B: the response as it was before 2026-10-03, faded in at 50-100 ms with
    /// nothing taken out for the copies. Never set in the game (LabLevers.TailFromFiftyMs).</summary>
    public bool FromFiftyMs { get; set; }
    /// <summary>Where the played response starts, and where it is all the way in.</summary>
    private (int From, int In) EarlyWindow()
        => FromFiftyMs ? ((int)(LateTailIr.FadeInStartSeconds * SampleRate), (int)(LateTailIr.FadeInEndSeconds * SampleRate))
                       : (_start, _start);
    private static float FadeIn(int i, (int From, int In) w)
        => i < w.From ? 0f : i >= w.In ? 1f : 0.5f - 0.5f * MathF.Cos(MathF.PI * (i - w.From) / Math.Max(1, w.In - w.From));
    /// <summary>The last trace's early energy per band: what the placed copies carry, and how much of
    /// it the trace had and gave up to them (EarlyCopies.TakeFrom). For the lab and the tests.</summary>
    public double[] LastTook { get; } = new double[EdgesHz.Length + 1];
    public double[] LastCopies { get; } = new double[EdgesHz.Length + 1];

    /// <summary>What the last trace counted for (1: a fresh start). For the log and the lab.</summary>
    public double LastWeight { get; private set; }
    /// <summary>Fresh starts so far.</summary>
    public int Resets { get; private set; }

    // The fixed carriers: unit-variance noise per band, band-limited by the same filters.
    private readonly float[][] _omniCarrier;       // [b][i], i < Length
    private readonly float[][] _dirCarrier;        // [d * Bands + b][i], i < _dirLength

    // Scratch for one trace's measurement, kept from trace to trace: the tracer is its only thread.
    private readonly int[] _doa, _segOf;
    private readonly double[] _mOmni, _mShare;
    private Splitter? _splitter;
    private double[][]? _bandSmoothed;
    private int[]? _bandVersion;
    private int _version;
    private float[]? _dirWindow;
    private int _dirWindowS0 = -1;
    private bool _dirWindowFifty;
    private double[]? _diffuseSin, _diffuseCenter, _diffuseGa, _diffuseSpan;
    private const int DiffuseBlock = DiffuseLateNoise.Block;
    private static readonly double[] BlockU = BlockUs(), Block1U = Block1s();
    private static double[] BlockUs()
    {
        var u = new double[DiffuseBlock];
        for (int t = 0; t < u.Length; t++) u[t] = (t + 0.5) / DiffuseBlock;
        return u;
    }
    private static double[] Block1s()
    {
        var u = new double[DiffuseBlock];
        for (int t = 0; t < u.Length; t++) u[t] = 1 - (t + 0.5) / DiffuseBlock;
        return u;
    }

    /// <param name="sampleRate">The trace's rate.</param>
    /// <param name="length">Samples per trace (TracedReverb.IrSize).</param>
    /// <param name="directions">How many directions the directional part is split into; 0 for none.</param>
    /// <param name="seed">Fixes the carriers. One per tracer, made once.</param>
    public SmoothTail(int sampleRate, int length, int directions, int seed = 4242)
    {
        SampleRate = sampleRate; Length = length; DirCount = Math.Max(0, directions);
        Frames = (length + Frame - 1) / Frame;
        _dirLength = Math.Min(length, (int)(SdmTailIr.EndFadeEnd * sampleRate) + 1);
        DirFrames = (_dirLength + Frame - 1) / Frame;
        int nb = Bands;
        _omni = new double[nb * Frames];
        _share = new double[Groups * Segments * DirCount];
        _cov = new double[TracedReverb.Channels];
        _mOmni = new double[_omni.Length];
        _mShare = new double[_share.Length];
        _doa = new int[_dirLength];
        _segOf = new int[_dirLength];
        for (int i = 0; i < _dirLength; i++) _segOf[i] = SegmentOf(i);

        var rng = new Random(seed);
        _omniCarrier = new float[nb][];
        for (int k = 0; k < nb; k++) _omniCarrier[k] = Carrier(rng, k, length, sampleRate);
        _dirCarrier = new float[DirCount * nb][];
        for (int d = 0; d < DirCount; d++)
            for (int k = 0; k < nb; k++) _dirCarrier[d * nb + k] = Carrier(rng, k, _dirLength, sampleRate);
    }

    // ── The band filters ─────────────────────────────────────────────────────────────────────
    //
    // A tree of fourth-order Butterworth splits: the low-pass at each edge gives a band, the high-pass
    // goes on to the next edge. The two are power complementary (|L|^2 + |H|^2 = 1), so the bands'
    // energies add up to the whole and independent noise through the same filters adds back to flat.

    private struct Biquad
    {
        private double _b0, _b1, _b2, _a1, _a2, _x1, _x2, _y1, _y2;
        public static Biquad Make(bool high, double hz, double q, int rate)
        {
            double w = 2 * Math.PI * hz / rate, c = Math.Cos(w), al = Math.Sin(w) / (2 * q), a0 = 1 + al;
            var f = new Biquad();
            if (high) { f._b0 = (1 + c) / 2 / a0; f._b1 = -(1 + c) / a0; f._b2 = (1 + c) / 2 / a0; }
            else { f._b0 = (1 - c) / 2 / a0; f._b1 = (1 - c) / a0; f._b2 = (1 - c) / 2 / a0; }
            f._a1 = -2 * c / a0; f._a2 = (1 - al) / a0;
            return f;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public double Run(double x)
        {
            double y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
            return y;
        }
        /// <summary>Back to no input and no output: a filter reused for the next trace must start as a
        /// new one does.</summary>
        public void Reset() { _x1 = _x2 = _y1 = _y2 = 0; }

        /// <summary>|H|^2 at <paramref name="w"/> radians per sample.</summary>
        public double Power(double w)
        {
            double c1 = Math.Cos(w), s1 = Math.Sin(w), c2 = Math.Cos(2 * w), s2 = Math.Sin(2 * w);
            double nr = _b0 + _b1 * c1 + _b2 * c2, ni = -_b1 * s1 - _b2 * s2;
            double dr = 1 + _a1 * c1 + _a2 * c2, di = -_a1 * s1 - _a2 * s2;
            return (nr * nr + ni * ni) / (dr * dr + di * di);
        }
    }

    /// <summary>Band <paramref name="band"/>'s power gain at <paramref name="hz"/>: the filters a
    /// band's measurement and its carrier go through (see <see cref="Carrier"/>).</summary>
    public static double BandPower(int band, double hz, int rate)
    {
        double w = 2 * Math.PI * hz / rate, g = 1;
        for (int e = 0; e < band; e++) g *= Biquad.Make(true, EdgesHz[e], Q1, rate).Power(w) * Biquad.Make(true, EdgesHz[e], Q2, rate).Power(w);
        if (band < EdgesHz.Length) g *= Biquad.Make(false, EdgesHz[band], Q1, rate).Power(w) * Biquad.Make(false, EdgesHz[band], Q2, rate).Power(w);
        return g;
    }

    // The two sections of a fourth-order Butterworth.
    private static readonly double Q1 = 1 / (2 * Math.Cos(Math.PI / 8)), Q2 = 1 / (2 * Math.Cos(3 * Math.PI / 8));

    /// <summary>The band split, one sample at a time.</summary>
    public sealed class Splitter
    {
        private readonly Biquad[] _lo, _hi;
        public Splitter(int rate)
        {
            _lo = new Biquad[EdgesHz.Length * 2]; _hi = new Biquad[EdgesHz.Length * 2];
            for (int e = 0; e < EdgesHz.Length; e++)
            {
                _lo[2 * e] = Biquad.Make(false, EdgesHz[e], Q1, rate); _lo[2 * e + 1] = Biquad.Make(false, EdgesHz[e], Q2, rate);
                _hi[2 * e] = Biquad.Make(true, EdgesHz[e], Q1, rate); _hi[2 * e + 1] = Biquad.Make(true, EdgesHz[e], Q2, rate);
            }
        }
        /// <summary>As a new splitter: no state carried from the trace it last measured.</summary>
        public void Reset()
        {
            for (int i = 0; i < _lo.Length; i++) { _lo[i].Reset(); _hi[i].Reset(); }
        }

        /// <summary>One sample into <paramref name="bands"/>[b].</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Run(double x, Span<double> bands)
        {
            for (int e = 0; e < EdgeCount; e++)
            {
                ref Biquad lo0 = ref _lo[2 * e], lo1 = ref _lo[2 * e + 1];
                ref Biquad hi0 = ref _hi[2 * e], hi1 = ref _hi[2 * e + 1];
                double low = lo0.Run(x), high = hi0.Run(x);
                bands[e] = lo1.Run(low);
                x = hi1.Run(high);
            }
            bands[EdgeCount] = x;
        }
    }

    /// <summary>Unit-variance Gaussian noise in band <paramref name="band"/>, through the same filters
    /// as the measurement (the high-passes of the edges below it, the low-pass of the edge above), run
    /// in for 8,192 samples first so the filters have settled.</summary>
    private static float[] Carrier(Random rng, int band, int n, int rate)
    {
        const int pre = 8192;
        var path = new System.Collections.Generic.List<Biquad>();
        for (int e = 0; e < band; e++) { path.Add(Biquad.Make(true, EdgesHz[e], Q1, rate)); path.Add(Biquad.Make(true, EdgesHz[e], Q2, rate)); }
        if (band < EdgesHz.Length) { path.Add(Biquad.Make(false, EdgesHz[band], Q1, rate)); path.Add(Biquad.Make(false, EdgesHz[band], Q2, rate)); }
        var f = path.ToArray();
        var c = new float[n];
        double e2 = 0;
        for (int i = -pre; i < n; i++)
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            double v = Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
            for (int k = 0; k < f.Length; k++) v = f[k].Run(v);
            if (i >= 0) { c[i] = (float)v; e2 += v * v; }
        }
        float g = e2 > 0 ? (float)Math.Sqrt(n / e2) : 0f;
        for (int i = 0; i < n; i++) c[i] *= g;
        return c;
    }

    // ── 1 and 2: measure a trace and add it to the average ──────────────────────────────────

    /// <summary>
    /// Measures one trace and adds it to the average. <paramref name="w"/> is the omnidirectional
    /// channel, time zero at the direct sound; <paramref name="c1"/>..<paramref name="c3"/> the
    /// first-order ones with their world axes <paramref name="a1"/>..<paramref name="a3"/> (null
    /// directions: no directional part). <paramref name="cov"/> is the remainder's channel
    /// covariance (TracedReverb's), averaged with the rest. <paramref name="at"/> is where the
    /// trace was made from, <paramref name="place"/> the region it was in; <paramref name="sceneChanged"/>
    /// says the geometry moved since the last trace. <paramref name="copies"/>: the early energy the
    /// placed copies carry from where the trace was made; it is taken out of this trace's energies, and
    /// the response starts at its first reflection. Null: nothing is taken out and the response starts
    /// where the trace does. Tracer thread.
    /// </summary>
    public void Add(float[] w, float[]? c1, float[]? c2, float[]? c3, Vector3 a1, Vector3 a2, Vector3 a3,
                    Vector3[]? directions, double[]? cov, Vector3 at, int place, bool sceneChanged,
                    EarlyCopies? copies = null)
    {
        // A trace with a NaN or an infinity is not added: the average is recursive, it would hold the
        // NaN until the next fresh start, and every tail built from it would silence the whole mix.
        if (!Finite(w) || (directions != null && (!Finite(c1) || !Finite(c2) || !Finite(c3))) || (cov != null && !Finite(cov)))
        {
            Rejected++;
            return;
        }
        Measure(w, c1, c2, c3, a1, a2, a3, directions);
        Array.Clear(LastTook);
        if (FromFiftyMs) { _start = 0; Array.Clear(LastCopies); }
        else if (copies != null)
        {
            copies.TakeFrom(_mOmni, Frames, Frame, SampleRate, LastTook);
            copies.TotalInto(LastCopies);
            _start = Math.Min(copies.FirstArrival, Length - 1);
        }
        else
        {
            Array.Clear(LastCopies);
            int first = 0;
            while (first < w.Length - 1 && w[first] == 0f) first++;
            _start = Math.Min(first, Length - 1);
        }

        // How much this trace counts.
        double weight;
        float moved = Vector3.Distance(at, _where);
        if (_empty || place != _place || moved >= MovedMetres || IsAnotherRoom()) weight = 1.0;
        else
        {
            double t = Math.Clamp((moved - StillMetres) / (MovedMetres - StillMetres), 0.0, 1.0);
            weight = StillWeight + (1.0 - StillWeight) * t;
            if (sceneChanged) weight = Math.Max(weight, SceneWeight);
        }
        if (weight >= 1.0) Resets++;
        LastWeight = weight;

        Blend(_omni, _mOmni, weight);
        Blend(_share, _mShare, weight);
        if (cov != null)
            for (int c = 0; c < _cov.Length && c < cov.Length; c++) _cov[c] += weight * (cov[c] - _cov[c]);
        _where = weight >= 1.0 ? at : Vector3.Lerp(_where, at, (float)weight);
        _place = place;
        _empty = false;
        _version++;
    }

    /// <summary>Traces left out because something in them was not finite.</summary>
    public int Rejected { get; private set; }

    private static bool Finite(float[]? x)
    {
        if (x == null) return true;
        foreach (float v in x) if (!float.IsFinite(v)) return false;
        return true;
    }

    private static bool Finite(double[] x)
    {
        foreach (double v in x) if (!double.IsFinite(v)) return false;
        return true;
    }

    private static void Blend(double[] avg, double[] m, double weight)
    {
        for (int i = 0; i < avg.Length; i++) avg[i] += weight * (m[i] - avg[i]);
    }

    /// <summary>The new trace's late energy (50 ms to 1 s) against the average's, past <see cref="JumpDb"/>:
    /// the trace is of somewhere else. A backstop for a room change the region does not show.</summary>
    private bool IsAnotherRoom()
    {
        int f0 = (int)(LateTailIr.FadeInStartSeconds * SampleRate) / Frame, f1 = Math.Min(Frames, SampleRate / Frame);
        double a = 0, m = 0;
        for (int b = 0; b < Bands; b++)
            for (int f = f0; f < f1; f++) { a += _omni[b * Frames + f]; m += _mOmni[b * Frames + f]; }
        if (a <= 0 && m <= 0) return false;
        if (a <= 0 || m <= 0) return true;
        return Math.Abs(10 * Math.Log10(m / a)) > JumpDb;
    }

    private static int GroupOf(int band) => band >= DirHighBand ? 1 : 0;

    private int SegmentOf(int sample)
    {
        double t = sample / (double)SampleRate;
        for (int s = 0; s < Segments; s++) if (t < SegmentEdges[s + 1]) return s;
        return Segments - 1;
    }

    /// <summary>One trace's energies into the scratch (_mOmni, _mShare).</summary>
    private void Measure(float[] w, float[]? c1, float[]? c2, float[]? c3, Vector3 a1, Vector3 a2, Vector3 a3, Vector3[]? directions)
    {
        int n = Math.Min(w.Length, Length), nb = Bands;
        Array.Clear(_mOmni);
        Array.Clear(_mShare);

        // The direction each sample of the directional window comes from: the intensity over
        // DoaWindow samples, centred, snapped to the nearest direction. The same rule as SdmTailIr.
        int m = 0, s0 = (int)(SegmentEdges[0] * SampleRate);
        if (directions != null && DirCount > 0 && c1 != null && c2 != null && c3 != null)
        {
            int k = Math.Min(DirCount, directions.Length);
            m = Math.Min(Math.Min(n, _dirLength), Math.Min(c1.Length, Math.Min(c2.Length, c3.Length)));
            int half = SdmTailIr.DoaWindow / 2;
            double iy = 0, iz = 0, ix = 0;
            for (int i = 0; i < Math.Min(half, m); i++) { iy += w[i] * (double)c1[i]; iz += w[i] * (double)c2[i]; ix += w[i] * (double)c3[i]; }
            for (int i = 0; i < m; i++)
            {
                int add = i + half, drop = i - half - 1;
                if (add < m) { iy += w[add] * (double)c1[add]; iz += w[add] * (double)c2[add]; ix += w[add] * (double)c3[add]; }
                if (drop >= 0) { iy -= w[drop] * (double)c1[drop]; iz -= w[drop] * (double)c2[drop]; ix -= w[drop] * (double)c3[drop]; }
                if (i < s0) { _doa[i] = -1; continue; }
                var dir = AmbiAxes.ToGame((float)iy * a1 + (float)iz * a2 + (float)ix * a3);
                int best = 0; float bestDot = float.MinValue;
                if (dir.LengthSquared() > 1e-20f)
                    for (int d = 0; d < k; d++) { float dot = Vector3.Dot(dir, directions[d]); if (dot > bestDot) { bestDot = dot; best = d; } }
                else best = i % k;                    // no direction at all: spread, not piled on one
                _doa[i] = best;
            }
        }

        // Each band's energy per frame; and in the directional window, each band group's energy per
        // time cell, to the direction its sample came from.
        var split = _splitter ??= new Splitter(SampleRate);
        split.Reset();
        Span<double> band = stackalloc double[nb];
        Span<double> frame = stackalloc double[nb];
        frame.Clear();
        int f = 0, frameEnd = Math.Min(n, Frame);
        int groupStride = Segments * DirCount;
        for (int i = 0; i < n; i++)
        {
            split.Run(w[i], band);
            for (int b = 0; b < nb; b++) { double v = band[b]; frame[b] += v * v; }
            if (i >= s0 && i < m)
            {
                int o = _segOf[i] * DirCount + _doa[i];
                for (int b = DirFromBand; b < DirHighBand; b++) { double v = band[b]; _mShare[o] += v * v; }
                for (int b = DirHighBand; b < nb; b++) { double v = band[b]; _mShare[groupStride + o] += v * v; }
            }
            if (i + 1 == frameEnd)
            {
                for (int b = 0; b < nb; b++) _mOmni[b * Frames + f] = frame[b];
                frame.Clear();
                f++;
                frameEnd = Math.Min(n, frameEnd + Frame);
            }
        }
    }

    // ── 3: the responses to play ────────────────────────────────────────────────────────────

    /// <summary>
    /// How many frames a band's energy is smoothed over before it is played: about four periods of the
    /// band's width. A band 90 Hz wide cannot say its energy in under about 45 ms; per 5.8 ms frame it
    /// is noise, which on the carrier is a granular low end. Odd, centred; one frame from 355 Hz up.
    /// </summary>
    public static int SmoothFrames(int band, int sampleRate)
    {
        double lo = band == 0 ? 0 : EdgesHz[band - 1];
        double hi = band < EdgesHz.Length ? EdgesHz[band] : sampleRate / 2.0;
        double frames = 4.0 / (hi - lo) / ((double)Frame / sampleRate);
        return 2 * (int)(frames / 2) + 1;
    }

    /// <summary>The averaged energy, band <paramref name="band"/>, frame <paramref name="frame"/>.</summary>
    public double OmniEnergy(int band, int frame) => _omni[band * Frames + frame];
    /// <summary>The averaged share of direction <paramref name="dir"/> in band group
    /// <paramref name="group"/>, time cell <paramref name="segment"/>. Shares in a cell sum to one.</summary>
    public double Share(int group, int segment, int dir)
    {
        int o = (group * Segments + segment) * DirCount;
        double sum = 0; for (int d = 0; d < DirCount; d++) sum += _share[o + d];
        return sum > 0 ? _share[o + dir] / sum : 1.0 / Math.Max(1, DirCount);
    }
    /// <summary>The averaged remainder covariance, for TracedReverb's late shares.</summary>
    public double[] Cov => _cov;

    /// <summary>
    /// The late tail to convolve, windowed. Without a directional part (<paramref name="afterDirectional"/>
    /// false) it is the whole response from the first reflection (<see cref="Start"/>) on, the placed
    /// copies' energy already out of it. With one, it takes over across SdmTailIr's end fade in energy:
    /// the two are independent noise, so their windows' squares add to one.
    /// </summary>
    public float[] LateWindowed(bool afterDirectional) => LateWindowed(afterDirectional, new float[Length]);

    /// <summary>As above into <paramref name="x"/> (Length long, cleared here), so a build that only
    /// transforms the result can keep one array.</summary>
    private float[] LateWindowed(bool afterDirectional, float[] x)
    {
        bool late = afterDirectional && DirCount > 0;
        var early = EarlyWindow();
        int i0 = late ? (int)(SdmTailIr.EndFadeStart * SampleRate) : early.From;
        int i1 = late ? (int)(SdmTailIr.EndFadeEnd * SampleRate) : early.In;
        Array.Clear(x);
        int f0 = _start / Frame;
        for (int b = 0; b < Bands; b++) Shape(_omniCarrier[b], BandSmoothed(b), x, i0, f0);
        for (int i = i0; i < i1 && i < Length; i++)
        {
            float u = (i - i0) / (float)Math.Max(1, i1 - i0);
            x[i] *= late ? MathF.Sin(0.5f * MathF.PI * u) : FadeIn(i, early);
        }
        return x;
    }

    /// <summary>
    /// The late tail as a field (DiffuseLate): what <see cref="LateWindowed"/> plays after the
    /// directional part, given as an envelope over <paramref name="noise"/>'s fixed per-direction
    /// noise. Per band and per block of DiffuseLateNoise.Block samples from the late part's start, the
    /// amplitude at the block's start and end: the straight line nearest the windowed envelope, then
    /// scaled so the block carries the band's energy exactly. Cut where what remains is 70 dB under
    /// the whole.
    /// </summary>
    public DiffuseLateIr BuildDiffuseLate(DiffuseLateNoise noise) => BuildDiffuseLate(noise, null);

    /// <summary>As above, rebuilt in a pooled response when one is free. Tracer thread.</summary>
    internal DiffuseLateIr BuildDiffuseLate(DiffuseLateNoise noise, ResponsePool? pool)
    {
        int nb = Bands, B = DiffuseLateNoise.Block, start = noise.Start;
        // Bands whose measured decay says energy is left at the trace's end go on past it.
        var carry = _carry ??= new DecayCarry[nb];
        bool any = false;
        for (int b = 0; b < nb; b++)
        {
            carry[b] = CarryOn(BandSmoothed(b), start);
            any |= carry[b].On;
        }
        int maxP = any ? noise.Partitions : Math.Min(noise.Partitions, Math.Max(1, (Length - start + B - 1) / B));
        int i1 = (int)(SdmTailIr.EndFadeEnd * SampleRate);
        double g00 = 0, g01 = 0, g11 = 0;
        for (int t = 0; t < B; t++) { double u = (t + 0.5) / B; g00 += (1 - u) * (1 - u); g01 += (1 - u) * u; g11 += u * u; }
        double det = g00 * g11 - g01 * g01;
        int count = nb * maxP;
        if (_diffuseC0 == null || _diffuseC0.Length < count)
        { _diffuseC0 = new float[count]; _diffuseC1 = new float[count]; _diffuseEnergy = new double[maxP]; }
        var c0 = _diffuseC0; var c1 = _diffuseC1!;
        var energy = _diffuseEnergy!;
        Array.Clear(energy, 0, maxP);
        var center = _diffuseCenter ??= new double[Frames];
        var gaAt = _diffuseGa ??= new double[Frames + 2];
        var spanAt = _diffuseSpan ??= new double[Frames + 2];
        var sinAt = _diffuseSin;
        if (sinAt == null || sinAt.Length != Math.Max(0, i1 - start))
        {
            sinAt = new double[Math.Max(0, i1 - start)];
            for (int i = start; i < i1; i++)
                sinAt[i - start] = Math.Sin(0.5 * Math.PI * (i - start) / Math.Max(1, i1 - start));
            _diffuseSin = sinAt;
        }
        const double invFrame = 1.0 / Frame;
        for (int b = 0; b < nb; b++)
        {
            var e = BandSmoothed(b);
            for (int f = 0; f < Frames; f++) center[f] = Math.Sqrt(Math.Max(0.0, e[f]) / Frame);
            for (int f = -1; f <= Frames; f++)
            {
                double ga = center[Math.Clamp(f, 0, Frames - 1)];
                double gb = center[Math.Clamp(f + 1, 0, Frames - 1)];
                gaAt[f + 1] = ga; spanAt[f + 1] = gb - ga;
            }
            var cy = carry[b];
            double step = cy.On ? Math.Exp(cy.Rate) : 1, cyCur = 0;
            for (int p = 0; p < maxP; p++)
            {
                int s = start + p * B, t = 0;
                double r0 = 0, r1 = 0, tot = 0;
                int lenCount = Math.Max(0, Math.Min(B, Length - s));
                int carryAt = cy.On ? Math.Max(0, Math.Min(B, cy.From - s)) : B;
                int centerCount = Math.Min(lenCount, carryAt);
                while (t < centerCount)
                {
                    int i = s + t;
                    int f = i < Frame / 2 ? -1 : (i - Frame / 2) / Frame;
                    int baseIdx = f * Frame + Frame / 2;
                    int segEnd = Math.Min(centerCount, baseIdx + Frame - s);
                    double ga = gaAt[f + 1], span = spanAt[f + 1];
                    for (; t < segEnd; t++)
                    {
                        i = s + t;
                        double a = ga + span * ((i - baseIdx) * invFrame);
                        if (i < i1) a *= sinAt[i - start];
                        r0 += a * Block1U[t]; r1 += a * BlockU[t]; tot += a * a;
                    }
                }
                if (t < B && cy.On && s + t >= cy.From)
                {
                    // The straight line on a decibel scale: one multiply a sample, started afresh each block.
                    cyCur = cy.Amp * Math.Exp(cy.Rate * ((s + t) - cy.From));
                    for (;;)
                    {
                        int i = s + t;
                        double a = cyCur;
                        if (i < i1) a *= sinAt[i - start];
                        r0 += a * Block1U[t]; r1 += a * BlockU[t]; tot += a * a;
                        if (++t >= B) break;
                        cyCur *= step;
                    }
                }
                double x0 = (g11 * r0 - g01 * r1) / det, x1 = (g00 * r1 - g01 * r0) / det;
                if (x0 < 0) { x0 = 0; x1 = Math.Max(0, r1 / g11); }
                else if (x1 < 0) { x1 = 0; x0 = Math.Max(0, r0 / g00); }
                double fit = x0 * x0 * g00 + 2 * x0 * x1 * g01 + x1 * x1 * g11;
                double k = fit > 0 ? Math.Sqrt(tot / fit) : 0;
                c0[b * maxP + p] = (float)(x0 * k); c1[b * maxP + p] = (float)(x1 * k);
                energy[p] += tot;
            }
        }
        double total = 0; for (int p = 0; p < maxP; p++) total += energy[p];
        int used = 1; double rest = 0;
        for (int p = maxP - 1; p >= 0 && total > 0; p--) { rest += energy[p]; if (rest > total * 1e-7) { used = p + 1; break; } }
        var ir = pool?.TakeDiffuse(noise) ?? DiffuseLateIr.New(noise);
        ir.Pooled = pool != null;
        ir.Fill(used, maxP, c0, c1, total);
        return ir;
    }
    private float[]? _diffuseC0, _diffuseC1;
    private double[]? _diffuseEnergy;
    private DecayCarry[]? _carry;
    /// <summary>Per band, where the last <see cref="BuildDiffuseLate"/> took the decay on past the trace (for the lab and tests).</summary>
    internal DecayCarry[]? Carry => _carry;

    /// <summary>Where a band's late field leaves the trace for a straight decay: from sample
    /// <see cref="From"/>, amplitude per sample <see cref="Amp"/> falling by factor exp(<see cref="Rate"/>)
    /// each sample.</summary>
    internal struct DecayCarry { public bool On; public int From; public double Amp, Rate; }

    /// <summary>The span of a band's fall, dB below its level at the late part's start, over which its decay is read:
    /// from 5 to 15 dB down, the way a T10 is measured. Before it the early rooms' own structure,
    /// after it the trace thins out (a ray ends at its 64th bounce, so a room of short free paths loses
    /// the tail a second or so in, whatever the room's decay says).</summary>
    private const double FitFromDb = 5.0, FitToDb = 15.0;
    /// <summary>A decay slower than this (dB a second) is not a decay: the trace's floor.</summary>
    private const double MinDecayDbPerSecond = 3.0;
    /// <summary>The line is played on only where it still has this much of the band's level (dB down)
    /// when the trace ends: elsewhere the trace itself has already said all there is to say.</summary>
    private const double CarryIfAboveDb = -60.0;
    /// <summary>The trace must still be within this many dB of the line this many frames (about 100 ms)
    /// after the fit's end.</summary>
    private const double CheckDb = 6.0;
    private const int CheckFrames = 17;

    /// <summary>
    /// A band's decay, measured as a room's decay is: a straight line through the log of the
    /// smoothed energy between 5 and 15 dB below its level at the late part's start. The trace is
    /// followed up to the line's end and the line takes over from there, as long as it reaches the trace's
    /// end within 60 dB of where it began: a long room's tail, which the two seconds of the trace (and its
    /// 64 bounces) would cut. A band that falls faster than that has no tail past the trace to speak of.
    /// </summary>
    private DecayCarry CarryOn(double[] e, int start)
    {
        var none = new DecayCarry();
        int f0 = Math.Min(Frames - 1, start / Frame), last = Frames - 1;
        if (last - f0 < 48) return none;
        double e0 = 0; int n0 = Math.Min(8, last - f0 + 1);
        for (int f = f0; f < f0 + n0; f++) e0 += e[f];
        e0 /= n0;
        if (!(e0 > 1e-20)) return none;
        double hi = e0 * Math.Pow(10, -FitFromDb / 10), lo = e0 * Math.Pow(10, -FitToDb / 10);
        int fa = -1, fb = -1;
        for (int f = f0 + n0; f <= last; f++)
        {
            if (fa < 0) { if (e[f] < hi) fa = f; }
            else if (e[f] < lo) { fb = f; break; }
        }
        // Never down 15 dB inside the trace: read the decay to its end (a room with 20 seconds of it).
        if (fa >= 0 && fb < 0) fb = last;
        if (fa < 0 || fb - fa < 24) return none;
        double sx = 0, sy = 0, sxx = 0, sxy = 0; int m = fb - fa + 1;
        for (int f = fa; f <= fb; f++)
        {
            double y = Math.Log(e[f] + 1e-30);
            sx += f; sy += y; sxx += (double)f * f; sxy += f * y;
        }
        double den = m * sxx - sx * sx;
        if (den <= 0) return none;
        double slope = (m * sxy - sx * sy) / den;                // ln energy per frame
        double dbPerSecond = -10 / Math.Log(10) * slope * SampleRate / Frame;
        if (dbPerSecond < MinDecayDbPerSecond) return none;
        double mean = sy / m, mx = sx / m;
        double Line(double f) => mean + slope * (f - mx);
        // A decay that carries on past the fit is a decay; one that drops away just after it is the room
        // ending (a dry room's, or a band the walls take) and has nothing to carry.
        int fc = fb + CheckFrames;
        if (fc <= last)
        {
            double seen = 0; for (int f = fc - 1; f <= Math.Min(last, fc + 1); f++) seen += e[f];
            seen /= Math.Min(last, fc + 1) - fc + 2;
            if (seen < Math.Exp(Line(fc)) * Math.Pow(10, -CheckDb / 10)) return none;
        }
        // Still above the floor of what is worth playing when the trace ends?
        if (Line(last) < Math.Log(e0) + CarryIfAboveDb * Math.Log(10) / 10) return none;
        return new DecayCarry
        {
            On = true,
            From = fb * Frame + Frame / 2,
            Amp = Math.Sqrt(Math.Exp(Line(fb)) / Frame),
            Rate = 0.5 * slope / Frame,
        };
    }

    /// <summary>One band's amplitude per sample at sample <paramref name="i"/>, as <see cref="Shape"/>
    /// lays it: sqrt(energy per sample) at frame centres, straight lines between.</summary>
    private static double Amp(double[] energy, int i)
    {
        const int half = Frame / 2;
        int frames = energy.Length;
        int f = i < half ? -1 : (i - half) / Frame;
        double t = (i - (f * Frame + half)) / (double)Frame;
        double ga = Math.Sqrt(Math.Max(0.0, energy[Math.Clamp(f, 0, frames - 1)]) / Frame);
        double gb = Math.Sqrt(Math.Max(0.0, energy[Math.Clamp(f + 1, 0, frames - 1)]) / Frame);
        return ga + (gb - ga) * t;
    }

    /// <summary>The late tail to convolve, in partitions; see <see cref="LateWindowed"/>.</summary>
    public LateTailIr BuildLate(int block, int maxPartitions, bool afterDirectional)
        => LateTailIr.FromWindowed(LateWindowed(afterDirectional, _lateScratch ??= new float[Length]), block, maxPartitions);

    /// <summary>As above, rebuilt in a pooled response when one is free. Tracer thread.</summary>
    internal LateTailIr BuildLate(int block, int maxPartitions, bool afterDirectional, ResponsePool pool)
        => LateTailIr.FromWindowed(LateWindowed(afterDirectional, _lateScratch ??= new float[Length]), block, maxPartitions, 0, pool);
    // FromWindowed only reads it: the build thread's one array, not a new one per trace.
    private float[]? _lateScratch;
    private float[][]? _dirScratch;

    /// <summary>
    /// The directional part's windowed responses, one per direction, each on its own noise: per band,
    /// the band's averaged energy times the direction's averaged share (straight lines between the
    /// time cells' middles); below <see cref="DirFromBand"/> an even share. From the first reflection
    /// (<see cref="Start"/>), out over SdmTailIr's end fade.
    /// </summary>
    public float[][] DirectionalWindowed(int length) => DirectionalWindowed(length, null);

    /// <summary>As above, into <paramref name="into"/> when given (DirCount arrays of exactly the
    /// length, cleared here).</summary>
    private float[][] DirectionalWindowed(int length, float[][]? into)
    {
        int nb = Bands, n = Math.Min(length, _dirLength);
        var early = EarlyWindow();
        int s0 = early.From, f0 = _start / Frame;
        int e0 = (int)(SdmTailIr.EndFadeStart * SampleRate), e1 = (int)(SdmTailIr.EndFadeEnd * SampleRate);
        // Each frame's place between the time cells' middles: the cell before it and how far on.
        if (_dirCell == null)
        {
            _dirCell = new int[DirFrames]; _dirAlong = new double[DirFrames]; _dirMid = new double[Segments];
            _dirOmni = new double[nb][];
            for (int b = 0; b < nb; b++) _dirOmni[b] = new double[DirFrames];
            _dirShares = new double[Groups * Segments * DirCount]; _dirEnv = new double[DirFrames];
        }
        var cell = _dirCell!; var along = _dirAlong!; var mid = _dirMid!;
        for (int s = 0; s < Segments; s++) mid[s] = (SegmentEdges[s] + SegmentEdges[s + 1]) / 2 * SampleRate / Frame - 0.5;
        for (int f = 0; f < DirFrames; f++)
        {
            int s = 0; while (s < Segments - 2 && mid[s + 1] <= f) s++;
            cell[f] = s;
            along[f] = Math.Clamp((f - mid[s]) / (mid[s + 1] - mid[s]), 0.0, 1.0);
        }
        var omni = _dirOmni!;
        for (int b = 0; b < nb; b++)
        {
            var full = BandSmoothed(b);
            Array.Clear(omni[b]);
            Array.Copy(full, omni[b], Math.Min(DirFrames, full.Length));
        }
        var shares = _dirShares!;
        for (int g = 0; g < Groups; g++)
            for (int s = 0; s < Segments; s++)
                for (int d = 0; d < DirCount; d++) shares[(g * Segments + s) * DirCount + d] = Share(g, s, d);
        var env = _dirEnv!;
        var window = _dirWindow;
        if (window == null || window.Length != n || _dirWindowS0 != s0 || _dirWindowFifty != FromFiftyMs)
        {
            window = _dirWindow = new float[n];
            _dirWindowS0 = s0;
            _dirWindowFifty = FromFiftyMs;
            for (int i = 0; i < n; i++)
            {
                // From the first reflection, at once: the room answers when its nearest surface does.
                if (i < s0 || i >= e1) window[i] = 0f;
                else window[i] = FadeIn(i, early) * (i >= e0 ? MathF.Cos(0.5f * MathF.PI * (i - e0) / Math.Max(1, e1 - e0)) : 1f);
            }
        }
        var parts = into ?? new float[DirCount][];
        for (int d = 0; d < DirCount; d++)
        {
            var x = into != null ? into[d] : new float[n];
            if (into != null) Array.Clear(x);
            for (int b = 0; b < nb; b++)
            {
                int o = GroupOf(b) * Segments * DirCount + d;
                for (int f = 0; f < DirFrames; f++)
                {
                    double sh = b < DirFromBand ? 1.0 / DirCount
                              : shares[o + cell[f] * DirCount] * (1 - along[f]) + shares[o + (cell[f] + 1) * DirCount] * along[f];
                    env[f] = omni[b][f] * sh;
                }
                Shape(_dirCarrier[d * nb + b], env, x, s0, f0);
            }
            ref float xx = ref MemoryMarshal.GetArrayDataReference(x), ww = ref MemoryMarshal.GetArrayDataReference(window);
            int vec = Vector<float>.Count, wi = Math.Clamp(s0, 0, n);
            for (; wi + vec <= n; wi += vec)
                Store(ref xx, wi, Load(ref xx, wi) * Load(ref ww, wi));
            for (; wi < n; wi++) Unsafe.Add(ref xx, wi) *= Unsafe.Add(ref ww, wi);
            parts[d] = x;
        }
        return parts;
    }

    /// <summary>The directional part to convolve (SdmTailIr), from the averaged energies.</summary>
    public SdmTailIr BuildDirectional(int block) => BuildDirectional(block, null);

    /// <summary>As above, rebuilt in a pooled set when one is free. Tracer thread.</summary>
    internal SdmTailIr BuildDirectional(int block, ResponsePool? pool)
    {
        int maxP = SdmTailIr.PartitionsFor(SampleRate, block);
        int n = Math.Min(maxP * block, _dirLength);
        var scratch = _dirScratch;
        if (scratch == null || scratch[0].Length != n)
        {
            scratch = new float[DirCount][];
            for (int d = 0; d < DirCount; d++) scratch[d] = new float[n];
            _dirScratch = scratch;
        }
        // FromParts only reads them: kept for the next trace.
        return SdmTailIr.FromParts(DirectionalWindowed(maxP * block, scratch), block, maxP, SdmTailIr.LongBlock, pool);
    }
    private int[]? _dirCell;
    private double[]? _dirMid, _dirAlong, _dirShares, _dirEnv;
    private double[][]? _dirOmni;

    /// <summary>One band's frame energies, smoothed over <see cref="SmoothFrames"/> (a centred box,
    /// so the total is kept; at the ends, the mean of what there is). Nothing before the first
    /// reflection's frame: the smoothing does not reach back past it, or a low band would answer
    /// before any surface could.</summary>
    private double[] BandSmoothed(int band)
    {
        var all = _bandSmoothed;
        if (all == null)
        {
            all = _bandSmoothed = new double[Bands][];
            _bandVersion = new int[Bands];
            for (int b = 0; b < Bands; b++) { all[b] = new double[Frames]; _bandVersion[b] = -1; }
        }
        if (_bandVersion![band] == _version) return all[band];
        int k = SmoothFrames(band, SampleRate) / 2;
        int first = Math.Min(Frames - 1, _start / Frame);
        var y = all[band];
        Array.Clear(y, 0, Frames);
        int offset = band * Frames;
        for (int f = first; f < Frames; f++)
        {
            double s = 0; int c = 0;
            for (int j = Math.Max(first, f - k); j <= Math.Min(Frames - 1, f + k); j++) { s += _omni[offset + j]; c++; }
            y[f] = s / c;
        }
        _bandVersion[band] = _version;
        return y;
    }

    /// <summary>Adds carrier times sqrt(energy per sample), the energy at frame centres and straight
    /// lines between, into <paramref name="x"/> from sample <paramref name="from"/> on. Before the
    /// centre of frame <paramref name="first"/> (the first reflection's) it holds that frame's level:
    /// the response starts at once, not on a ramp up from the silence before it.</summary>
    private static readonly float[] LaneFloats = BuildLanes();
    private static float[] BuildLanes()
    {
        var a = new float[Vector<float>.Count];
        for (int i = 0; i < a.Length; i++) a[i] = i;
        return a;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<float> Load(ref float p, int off)
        => Unsafe.ReadUnaligned<Vector<float>>(ref Unsafe.As<float, byte>(ref Unsafe.Add(ref p, off)));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Store(ref float p, int off, Vector<float> v)
        => Unsafe.WriteUnaligned(ref Unsafe.As<float, byte>(ref Unsafe.Add(ref p, off)), v);

    private static void Shape(float[] carrier, double[] energy, float[] x, int from, int first = 0)
    {
        int n = Math.Min(x.Length, carrier.Length), frames = energy.Length;
        const int half = Frame / 2;
        first = Math.Clamp(first, 0, frames - 1);
        float Amp(int f) => (float)Math.Sqrt(Math.Max(0.0, energy[Math.Clamp(f, first, frames - 1)]) / Frame);
        int vec = Vector<float>.Count;
        var lanes = new Vector<float>(LaneFloats);
        float invFrame = 1f / Frame;
        ref float xr = ref MemoryMarshal.GetArrayDataReference(x), cr = ref MemoryMarshal.GetArrayDataReference(carrier);
        for (int i = Math.Max(0, from); i < n;)
        {
            // Between the centres of frames f and f + 1. Before the first centre and after the last,
            // the clamp makes the two ends equal: flat.
            int f = i < half ? -1 : (i - half) / Frame;
            int start = f * Frame + half, end = Math.Min(n, start + Frame);
            float ga = Amp(f), gb = Amp(f + 1);
            float span = gb - ga;
            var vga = new Vector<float>(ga); var vspan = new Vector<float>(span);
            for (; i + vec <= end; i += vec)
            {
                var t = (new Vector<float>((float)(i - start)) + lanes) * invFrame;
                var v = Load(ref xr, i) + Load(ref cr, i) * (vga + vspan * t);
                Store(ref xr, i, v);
            }
            for (; i < end; i++)
            {
                float t = (i - start) / (float)Frame;
                Unsafe.Add(ref xr, i) += Unsafe.Add(ref cr, i) * (ga + span * t);
            }
        }
    }
}
