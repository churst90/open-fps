using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using OpenFPS.Audio.SteamAudio;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>The trace, its band energies and the room-acoustic metrics read from them (docs/BAKE_AND_SCHEDULE.md stage 0).</summary>
public static partial class BakeTailSpike
{
    private const int Fs = OpenFPS.Audio.Fmod.MixerQuality.DefaultRate;
    private const int Nb = 9;                                   // SmoothTail's bands: 63 Hz .. 16 kHz
    private const int Frame = 256;
    private static readonly int Ir = (int)(TracedReverb.DurationSeconds * Fs);
    private static readonly int Fr = (Ir + Frame - 1) / Frame;
    private const double Dt = (double)Frame / Fs;
    private static readonly string[] BandName = { "63", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };
    private const float EarlyEnd = 0.080f, DirEnd = 0.35f;

    /// <summary>One trace, per band: the omni channel's energy per frame, and the first-order intensity of two windows
    /// (0-80 ms, 80-350 ms) as a world vector.</summary>
    internal sealed class Td
    {
        public float[] E = new float[Nb * Fr];
        public Vector3[] V = new Vector3[Nb * 2];
    }

    /// <summary>One simulator of the game's settings, driven by hand.</summary>
    internal sealed class Tracer : IDisposable
    {
        public readonly TracedReverb Tr;
        public readonly float[][] Cap = new float[TracedReverb.Channels][];
        private readonly SmoothTail.Splitter[] _sp = new SmoothTail.Splitter[2];
        private readonly float[][] _bandW = new float[Nb][];
        private readonly double[] _buf = new double[Nb];
        private readonly (Vector3 A1, Vector3 A2, Vector3 A3) _axes;
        /// <summary>Of the last trace: the simulation alone, the game's whole trace (simulation and read-back), and this lab's band analysis.</summary>
        public double LastMs, TraceMs, ReadMs;

        public Tracer(Env e, SteamAudioScene scene, int rays, int threads, bool smooth = false, bool convolution = true)
        {
            // The game's own read-back is the private convolution here: on this branch the first direct read of
            // the simulator's buffer comes back empty, so the game's first checked trace turns it off for the
            // session (TracedReverb.ReadChecked). The lab reads what the game then reads, call for call.
            Tr = new TracedReverb(e.Ctx, Fs, rays: rays, numThreads: threads) { ExtractLate = true, Manual = true, SmoothInLab = smooth, ForceConvolutionRead = convolution };
            for (int c = 0; c < Cap.Length; c++) Cap[c] = new float[Ir];
            Tr.CaptureChannels = Cap;
            Tr.SetScene(scene);
            for (int b = 0; b < Nb; b++) _bandW[b] = new float[Ir];
            _sp[0] = new SmoothTail.Splitter(Fs); _sp[1] = new SmoothTail.Splitter(Fs);
            // The first trace sets the axes (the read-back calibrates them once); trace anywhere to learn them.
            Tr.TraceAt(new Vector3(0f, 50f, 0f));
            var a = Tr.LabAxes;
            _axes = (a.C1, a.C2, a.C3);
        }

        /// <summary>One trace from <paramref name="ear"/>, read as <see cref="Td"/>.</summary>
        public Td? Trace(Vector3 ear)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var w = Tr.TraceAt(ear);
            TraceMs = sw.Elapsed.TotalMilliseconds;
            LastMs = Tr.LastRunMs;
            if (w == null) return null;
            sw.Restart();
            var td = Read();
            ReadMs = sw.Elapsed.TotalMilliseconds;
            return td;
        }

        public Td ReadLast() => Read();

        /// <summary>The same analysis over given channels (a baked response), in the last trace's place.</summary>
        public Td ReadChannels(float[][] channels)
        {
            for (int c = 0; c < Cap.Length && c < channels.Length; c++)
                Array.Copy(channels[c], Cap[c], Math.Min(channels[c].Length, Cap[c].Length));
            return Read();
        }

        /// <summary>The nine channels of the last trace as band energies and intensities.</summary>
        private Td Read()
        {
            var td = new Td();
            _sp[0].Reset();
            var w = Cap[0];
            for (int i = 0; i < Ir; i++)
            {
                _sp[0].Run(w[i], _buf);
                int f = i / Frame;
                for (int b = 0; b < Nb; b++) { float x = (float)_buf[b]; _bandW[b][i] = x; td.E[b * Fr + f] += x * x; }
            }
            int early = (int)(EarlyEnd * Fs), late = (int)(DirEnd * Fs);
            var axes = new[] { _axes.A1, _axes.A2, _axes.A3 };
            for (int k = 0; k < 3; k++)
            {
                _sp[1].Reset();
                var c = Cap[k + 1];
                var acc = new double[Nb * 2];
                for (int i = 0; i < late; i++)
                {
                    _sp[1].Run(c[i], _buf);
                    int win = i < early ? 0 : 1;
                    for (int b = 0; b < Nb; b++) acc[b * 2 + win] += _bandW[b][i] * _buf[b];
                }
                for (int j = 0; j < Nb * 2; j++) td.V[j] += axes[k] * (float)acc[j];
            }
            return td;
        }

        /// <summary>All nine channels' cross-energies with the omni one, per band and 10 ms bin: the field a baked reflection
        /// keeps. [channel][band][bin].</summary>
        public float[][][] Field()
        {
            const int bins = 200, per = Fs / 100;
            var field = new float[TracedReverb.Channels][][];
            _sp[0].Reset();
            var w = Cap[0];
            for (int i = 0; i < Ir; i++)
            {
                _sp[0].Run(w[i], _buf);
                for (int b = 0; b < Nb; b++) _bandW[b][i] = (float)_buf[b];
            }
            for (int ch = 0; ch < TracedReverb.Channels; ch++)
            {
                field[ch] = new float[Nb][];
                for (int b = 0; b < Nb; b++) field[ch][b] = new float[bins];
                _sp[1].Reset();
                var c = Cap[ch];
                for (int i = 0; i < Ir; i++)
                {
                    _sp[1].Run(c[i], _buf);
                    int bin = Math.Min(bins - 1, i / per);
                    for (int b = 0; b < Nb; b++) field[ch][b][bin] += _bandW[b][i] * (float)_buf[b];
                }
            }
            return field;
        }

        public void Dispose() => Tr.Dispose();
    }

    /// <summary>Several tracers, each its own simulator, run side by side.</summary>
    internal sealed class Pool : IDisposable
    {
        private readonly ConcurrentBag<Tracer> _free = new();
        private readonly List<Tracer> _all = new();
        public readonly int Workers, Threads, Rays;
        public Pool(Env e, SteamAudioScene scene, int workers, int threads, int rays, bool smooth = false)
        {
            Workers = workers; Threads = threads; Rays = rays;
            for (int i = 0; i < workers; i++) { var t = new Tracer(e, scene, rays, threads, smooth); _all.Add(t); _free.Add(t); }
        }
        public void Each<T>(IReadOnlyList<T> jobs, Action<Tracer, int, T> run)
        {
            Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = Workers }, i =>
            {
                Tracer t;
                while (!_free.TryTake(out t!)) Thread.Yield();
                try { run(t, i, jobs[i]); } finally { _free.Add(t); }
            });
        }
        public void Dispose() { foreach (var t in _all) t.Dispose(); }
    }

    // ── Metrics ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>One band's room-acoustic figures from its energy per step. Energy is a response to an impulse of one,
    /// time zero the ray's start at the listener (the direct sound is not in it).</summary>
    internal readonly record struct Mt(double Lev, double Edt, double T20, double C80, double C50)
    {
        public static readonly Mt None = new(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);
    }

    private static double Cum(double[] e, double dt, double t)
    {
        double f = t / dt;
        int i = (int)f;
        double sum = 0;
        for (int k = 0; k < i && k < e.Length; k++) sum += e[k];
        if (i < e.Length) sum += e[i] * (f - i);
        return sum;
    }

    private static double Db(double x) => 10.0 * Math.Log10(Math.Max(x, 1e-30));

    internal static Mt Measure(double[] e, double dt)
    {
        int n = e.Length;
        var s = new double[n + 1];
        for (int i = n - 1; i >= 0; i--) s[i] = s[i + 1] + e[i];
        double total = s[0];
        if (!(total > 1e-24)) return Mt.None;
        var l = new double[n];
        for (int i = 0; i < n; i++) l[i] = Db(s[i] / total);
        double edt = Decay(l, dt, 0, -10), t20 = Decay(l, dt, -5, -25);
        double early80 = Cum(e, dt, EarlyEnd), early50 = Cum(e, dt, 0.050);
        double c80 = Db(early80) - Db(total - early80), c50 = Db(early50) - Db(total - early50);
        return new Mt(Db(total), edt, t20, Math.Clamp(c80, -60, 60), Math.Clamp(c50, -60, 60));
    }

    /// <summary>The time 60 dB of decay takes, from the line fitted to the backward-integrated curve between two levels;
    /// NaN when the curve does not get there before the end of the response (the response is cut at 2 s).</summary>
    private static double Decay(double[] l, double dt, double hi, double lo)
    {
        int a = -1, b = -1;
        for (int i = 0; i < l.Length; i++)
        {
            if (a < 0 && l[i] <= hi) a = i;
            if (l[i] <= lo) { b = i; break; }
        }
        if (a < 0 || b < 0 || b - a < 2 || b >= l.Length - 2) return double.NaN;
        double sx = 0, sy = 0, sxx = 0, sxy = 0; int m = b - a + 1;
        for (int i = a; i <= b; i++) { double x = i * dt; sx += x; sy += l[i]; sxx += x * x; sxy += x * l[i]; }
        double den = m * sxx - sx * sx;
        if (den <= 0) return double.NaN;
        double slope = (m * sxy - sx * sy) / den;
        return slope < 0 ? 60.0 / -slope : double.NaN;
    }

    /// <summary>The frame energies of a band as doubles, or the same rebinned to 10 ms (what a field of bins keeps).</summary>
    internal static double[] Band(float[] e, int band, bool tenMs, out double dt)
    {
        var f = new double[Fr];
        for (int i = 0; i < Fr; i++) f[i] = e[band * Fr + i];
        if (!tenMs) { dt = Dt; return f; }
        dt = 0.01;
        int bins = (int)Math.Round(TracedReverb.DurationSeconds / 0.01);
        var r = new double[bins];
        double prev = 0;
        for (int j = 0; j < bins; j++) { double c = Cum(f, Dt, (j + 1) * 0.01); r[j] = c - prev; prev = c; }
        return r;
    }

    internal static Mt[] Measure(Td t, bool tenMs = false)
    {
        var m = new Mt[Nb];
        for (int b = 0; b < Nb; b++) { var e = Band(t.E, b, tenMs, out double dt); m[b] = Measure(e, dt); }
        return m;
    }

    private static double Early(float[] e, int band) => Cum(Band(e, band, false, out double dt), dt, EarlyEnd);
    private static double Rest(float[] e, int band) { var f = Band(e, band, false, out double dt); return Cum(f, dt, DirEnd) - Cum(f, dt, EarlyEnd); }

    /// <summary>Weighted sums of traces' energies and intensities: the blend of the incoherent field.</summary>
    internal static Td Blend(IReadOnlyList<(Td T, double W)> parts)
    {
        var o = new Td();
        double sum = parts.Sum(p => p.W);
        foreach (var (t, w) in parts)
        {
            float k = (float)(w / sum);
            for (int i = 0; i < o.E.Length; i++) o.E[i] += t.E[i] * k;
            for (int i = 0; i < o.V.Length; i++) o.V[i] += t.V[i] * k;
        }
        return o;
    }

    /// <summary>Angle between two intensity vectors, degrees; NaN when either is too weak to point anywhere.</summary>
    internal static double Angle(Vector3 a, Vector3 b)
    {
        float la = a.Length(), lb = b.Length();
        if (la < 1e-12f || lb < 1e-12f) return double.NaN;
        return Math.Acos(Math.Clamp(Vector3.Dot(a, b) / (la * lb), -1f, 1f)) * 180.0 / Math.PI;
    }

    /// <summary>How directed the field is: the intensity over the energy of the window (0 even, about 0.6 one-sided).</summary>
    internal static double Directed(Td t, int band, int win)
    {
        double e = win == 0 ? Early(t.E, band) : Rest(t.E, band);
        return e > 1e-24 ? t.V[band * 2 + win].Length() / e : double.NaN;
    }

    // ── What the figures are held to ───────────────────────────────────────────────────────────

    /// <summary>ISO 3382-1's just-noticeable differences: 1 dB of level and of clarity, 5 % of a decay time. Direction has none
    /// in the standard; 20 degrees is a figure of this lab (a source's bearing under a wall's scatter is not heard finer).</summary>
    internal const double JndLevelDb = 1.0, JndClarityDb = 1.0, JndDecayFraction = 0.05, DirectionDeg = 20.0;

    /// <summary>The columns every comparison reports.</summary>
    internal static readonly string[] MetricNames = { "level", "EDT", "T20", "C80", "C50", "dir 0-80", "dir 80-350" };

    /// <summary>Per metric and band: the differences of many comparisons, to give the share inside the JND and the spread.</summary>
    internal sealed class Compare
    {
        public readonly List<double>[,] Diff = new List<double>[MetricNames.Length, Nb];
        public readonly List<double>[,] Rel = new List<double>[MetricNames.Length, Nb];
        public Compare() { for (int m = 0; m < MetricNames.Length; m++) for (int b = 0; b < Nb; b++) { Diff[m, b] = new(); Rel[m, b] = new(); } }

        public readonly object Lock = new();

        /// <summary>Adds one pair; returns for each metric and band whether the pair is inside its JND (null where undefined).</summary>
        public void Add(Mt[] a, Td ta, Mt[] r, Td tr)
        {
            lock (Lock)
                for (int b = 0; b < Nb; b++)
                {
                    Put(0, b, a[b].Lev - r[b].Lev, 0);
                    Put(1, b, a[b].Edt - r[b].Edt, r[b].Edt);
                    Put(2, b, a[b].T20 - r[b].T20, r[b].T20);
                    Put(3, b, a[b].C80 - r[b].C80, 0);
                    Put(4, b, a[b].C50 - r[b].C50, 0);
                    for (int w = 0; w < 2; w++) Put(5 + w, b, Angle(ta.V[b * 2 + w], tr.V[b * 2 + w]), 0);
                }
        }

        private void Put(int m, int b, double d, double reference)
        {
            if (double.IsNaN(d)) return;
            Diff[m, b].Add(m >= 5 ? d : Math.Abs(d));
            Rel[m, b].Add(m is 1 or 2 && reference > 0 ? Math.Abs(d) / reference : double.NaN);
        }

        public static bool Inside(int m, double absDiff, double rel) => m switch
        {
            0 => absDiff <= JndLevelDb,
            1 or 2 => rel <= JndDecayFraction,
            3 or 4 => absDiff <= JndClarityDb,
            _ => absDiff <= DirectionDeg,
        };

        public double Share(int m, int b)
        {
            var d = Diff[m, b]; if (d.Count == 0) return double.NaN;
            int ok = 0;
            for (int i = 0; i < d.Count; i++) if (Inside(m, d[i], Rel[m, b][i])) ok++;
            return 100.0 * ok / d.Count;
        }

        /// <summary>Median and 90th percentile of the absolute difference (dB, degrees; for the decay times, per cent).</summary>
        public (double Median, double P90, int N) Spread(int m, int b)
        {
            var d = (m is 1 or 2 ? Rel[m, b].Where(x => !double.IsNaN(x)).Select(x => x * 100) : Diff[m, b]).OrderBy(x => x).ToList();
            if (d.Count == 0) return (double.NaN, double.NaN, 0);
            return (d[d.Count / 2], d[(int)(d.Count * 0.9)], d.Count);
        }

        public void Print(string title, int[] bands)
        {
            Console.WriteLine($"\n  {title}");
            Console.WriteLine("  band |" + string.Join("|", MetricNames.Select(n => $" {n,-17}")));
            Console.WriteLine("       |" + string.Join("|", MetricNames.Select(_ => " in JND  median p90")));
            foreach (int b in bands)
            {
                var sb = new System.Text.StringBuilder($"  {BandName[b],4} |");
                for (int m = 0; m < MetricNames.Length; m++)
                {
                    var (med, p90, n) = Spread(m, b);
                    sb.Append(n == 0 ? "   -" : $" {Share(m, b),4:F0}% {med,6:F1} {p90,5:F1}").Append(" |");
                }
                Console.WriteLine(sb.ToString());
            }
            Console.WriteLine("       (medians and p90 in dB, per cent for EDT and T20, degrees for the directions; JND: 1 dB level and clarity, 5 % decay time, 20 degrees)");
        }
    }

    internal static string F(double v, int d = 1) => double.IsNaN(v) ? "-" : v.ToString("F" + d, CultureInfo.InvariantCulture);
}
