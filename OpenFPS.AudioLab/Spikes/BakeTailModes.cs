using System.Diagnostics;
using System.IO.Compression;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Common;
using OpenFPS.Geometry;

namespace OpenFPS.AudioLab.Spikes;

public static partial class BakeTailSpike
{
    private static readonly int[] ReportBands = { 0, 1, 2, 3, 4, 5, 6, 7 };

    // ── Test points ────────────────────────────────────────────────────────────────────────────

    internal sealed record Q(Pt P, string Kind)
    {
        public bool Hard => Kind.StartsWith("hard");
        public string Group => Kind.StartsWith("hard") ? "hard" : Kind;
    }

    private static TriangleWorld? _tw;
    private static TriangleWorld Tw(Env e) => _tw ??= AcousticGeometry.FromBoxes(e.Kept, e.TileMetres);

    private static bool Clear(Env e, Vector3 a, Vector3 b)
    {
        var d = b - a; float len = d.Length();
        if (len < 1e-3f) return true;
        var f = new AcceptAll();
        return !Tw(e).Any(a, d / len, len - 0.02f, GeometryLayers.Acoustics, RayFaces.Both, ref f, 0.02f);
    }

    private static float Hit(Env e, Vector3 o, Vector3 d, float max)
    {
        var f = new AcceptAll();
        return Tw(e).Closest(o, d, max, GeometryLayers.Acoustics, RayFaces.Both, ref f, out var h) ? h.T : float.PositiveInfinity;
    }

    private static Pt? Standable(Env e, float x, float z, float nearY)
    {
        var l = new List<Pt>();
        Floors(e, x, z, l);
        Pt? best = null; float bd = 1.0f;
        foreach (var p in l) { float d = MathF.Abs(p.Y - nearY); if (d < bd) { bd = d; best = p; } }
        return best;
    }

    /// <summary>Points that are not on the grid: random standable places by kind, and hard places found by their geometry.</summary>
    internal static List<Q> MakeQueries(Env e, List<Pt> pts, int outdoor, int indoor, int upper, int hard, int seed)
    {
        var rng = new Random(seed);
        var res = new List<Q>();
        var seen = new HashSet<(int, int, int)>();
        void Add(Pt? p, string kind)
        {
            if (p is not { } q) return;
            var key = ((int)MathF.Round(q.X * 4), (int)MathF.Round(q.Y * 4), (int)MathF.Round(q.Z * 4));
            if (!seen.Add(key)) return;
            res.Add(new Q(q, kind));
        }
        Pt Jitter(Pt p, out float x, out float z)
        {
            // Never on a 2 m grid line of either axis: an odd offset within a metre of a grid point.
            x = p.X + (float)(rng.NextDouble() * 1.6 - 0.8) + 0.1f; z = p.Z + (float)(rng.NextDouble() * 1.6 - 0.8) - 0.1f;
            return p;
        }
        void Random(string kind, int n, Func<Pt, bool> pick)
        {
            var from = pts.Where(pick).ToList();
            for (int tries = 0, got = 0; got < n && tries < n * 40 && from.Count > 0; tries++)
            {
                var p = Jitter(from[rng.Next(from.Count)], out float x, out float z);
                var s = Standable(e, x, z, p.Y);
                if (s == null) continue;
                int before = res.Count; Add(s, kind); if (res.Count > before) got++;
            }
        }
        Random("outdoor", outdoor, p => !p.Indoors && p.Y < 1f);
        Random("indoor", indoor, p => p.Indoors);
        Random("upper", upper, p => !p.Indoors && p.Y >= 1f);
        // Hard points, a quarter each of: doorways, under a canopy, against a wall, stairwells.
        int per = Math.Max(1, hard / 4);
        var byXz = pts.GroupBy(p => (p.X, p.Z)).ToDictionary(g => g.Key, g => g.ToList());
        // doorways: the middle of an indoor point and the outdoor point 2 m beside it on the same floor
        var indoorPts = pts.Where(p => p.Indoors).ToList();
        for (int tries = 0, got = 0; got < per && tries < per * 400 && indoorPts.Count > 0; tries++)
        {
            var p = indoorPts[rng.Next(indoorPts.Count)];
            foreach (var (dx, dz) in new[] { (2f, 0f), (-2f, 0f), (0f, 2f), (0f, -2f) })
                if (byXz.TryGetValue((p.X + dx, p.Z + dz), out var l) && l.FirstOrDefault(o => !o.Indoors && MathF.Abs(o.Y - p.Y) < 0.3f) is { } o)
                {
                    var s = Standable(e, p.X + dx * 0.5f, p.Z + dz * 0.5f, p.Y);
                    if (s == null) continue;
                    int before = res.Count; Add(s, "hard doorway"); if (res.Count > before) { got++; break; }
                }
        }
        // under a canopy or overhang: outdoors, something over the head within 2.4-8 m
        var open = pts.Where(p => !p.Indoors && p.Y < 1f).ToList();
        for (int tries = 0, got = 0; got < per && tries < per * 400; tries++)
        {
            var p = Jitter(open[rng.Next(open.Count)], out float x, out float z);
            var s = Standable(e, x, z, p.Y);
            if (s == null) continue;
            float up = Hit(e, s.Value.Ear, Vector3.UnitY, 8f);
            if (up < 8f && up > 0.5f) { int before = res.Count; Add(s, "hard canopy"); if (res.Count > before) got++; }
        }
        // against a wall: walk from a point toward the nearest wall to 45 cm of it
        for (int tries = 0, got = 0; got < per && tries < per * 400; tries++)
        {
            var p = pts[rng.Next(pts.Count)];
            double a = rng.NextDouble() * Math.PI * 2;
            var d = new Vector3((float)Math.Cos(a), 0f, (float)Math.Sin(a));
            float t = Hit(e, p.Ear, d, 4f);
            if (t > 1.2f && t < 4f)
            {
                var at = p.Feet + d * (t - 0.45f);
                var s = Standable(e, at.X, at.Z, p.Y);
                if (s != null) { int before = res.Count; Add(s, "hard wall"); if (res.Count > before) got++; }
            }
        }
        // stairwells and shafts: columns of four floors or more
        var shaft = pts.Where(p => byXz[(p.X, p.Z)].Count >= 4).ToList();
        for (int tries = 0, got = 0; got < per && tries < per * 400 && shaft.Count > 0; tries++)
        {
            var p = Jitter(shaft[rng.Next(shaft.Count)], out float x, out float z);
            var s = Standable(e, x, z, p.Y);
            if (s == null) continue;
            int before = res.Count; Add(s, "hard stairwell"); if (res.Count > before) got++;
        }
        return res;
    }

    // ── The traces ──────────────────────────────────────────────────────────────────────────────

    private static SteamAudioScene? _scene;
    private static SteamAudioScene ListenerScene(Env e)
    {
        if (_scene != null) return _scene;
        var sw = Stopwatch.StartNew();
        var s = new SteamAudioScene(e.Ctx);
        s.Build(e.Kept);
        Console.WriteLine($"listener scene built in {sw.ElapsedMilliseconds} ms ({e.Kept.Count:N0} boxes)");
        return _scene = s;
    }

    private static int Workers(string[] a) => IArg(a, "workers", 6);
    private static int Threads(string[] a) => IArg(a, "threads", 2);

    private static string Where(Q q) => $"/tp {q.P.Tp.Replace(",", "")}  [{q.Kind}{(q.P.Indoors ? ", room " + q.P.Room : "")}]";

    // ── mode=readback ───────────────────────────────────────────────────────────────────────────

    /// <summary>Each trace read both ways (the direct read of the simulator's buffer, which the game uses, and the
    /// private convolution it replaced): the largest difference in every channel against the omni peak, the energy
    /// per octave band and in the late decay, the covariance the tail keeps, and each read's milliseconds.</summary>
    private static int ReadBackMode(Env e, string outDir, string[] args)
    {
        int count = int.Parse(Arg(args, "points") ?? "36");
        var scene = ListenerScene(e);
        var pts = Grid2(e, outDir, out _);
        var qs = MakeQueries(e, pts, count / 3, count / 3, count / 6, count - 2 * (count / 3) - count / 6, 11);
        using var t = new Tracer(e, scene, TracedReverb.Rays, 2, convolution: false);
        t.Tr.LabCheckBoth = true;
        var fft = Fft.Shared(131072);
        double[] Bands(float[] x)
        {
            var re = new float[131072]; var im = new float[131072];
            Array.Copy(x, re, Math.Min(x.Length, re.Length));
            fft.Forward(re, im);
            var b = new double[9];
            for (int k = 1; k < 65536; k++)
            {
                double f = k * (double)Fs / 131072;
                int o = f < 62.5 ? -1 : Math.Min(8, (int)Math.Log2(f / 62.5));
                if (o >= 0) b[o] += (double)re[k] * re[k] + (double)im[k] * im[k];
            }
            return b;
        }
        double Late(float[] x) { double s = 0; for (int i = (int)(1.5 * Fs); i < x.Length; i++) s += (double)x[i] * x[i]; return s; }
        int Onset(float[] x) { float pk = x.Max(Math.Abs) * 1e-3f; for (int i = 0; i < x.Length; i++) if (Math.Abs(x[i]) > pk) return i; return -1; }
        double worstRel = 0, worstBand = 0, worstLate = 0, worstCov = 0, worstTotal = 0; int worstOnset = 0, n = 0;
        var dms = new List<double>(); var cms = new List<double>(); var sims = new List<double>();
        foreach (var q in qs)
        {
            t.Trace(q.P.Ear);
            var d = t.Tr.LabDirect; if (d == null) { Console.WriteLine("  direct read refused: the buffer is not laid out as expected"); return 1; }
            n++; dms.Add(t.Tr.LabDirectMs); cms.Add(t.Tr.LabConvolvedMs); sims.Add(t.LastMs);
            double pk = t.Cap[0].Max(Math.Abs);
            if (pk < 1e-6) continue;       // a trace that heard nothing: both reads are rounding
            for (int c = 0; c < TracedReverb.Channels; c++)
                for (int i = 0; i < Ir; i++) worstRel = Math.Max(worstRel, Math.Abs(d[c][i] - t.Cap[c][i]) / pk);
            var bd = Bands(d[0]); var bc = Bands(t.Cap[0]);
            double tot = 0, totc = 0;
            for (int o = 0; o < 9; o++) { tot += bd[o]; totc += bc[o]; if (bc[o] > 1e-9 * totc && bc[o] > 0) worstBand = Math.Max(worstBand, Math.Abs(10 * Math.Log10(bd[o] / bc[o]))); }
            worstTotal = Math.Max(worstTotal, Math.Abs(10 * Math.Log10(tot / totc)));
            double le = Late(d[0]), lc = Late(t.Cap[0]);
            if (lc > 0) worstLate = Math.Max(worstLate, Math.Abs(10 * Math.Log10((le + 1e-30) / lc)));
            worstOnset = Math.Max(worstOnset, Math.Abs(Onset(d[0]) - Onset(t.Cap[0])));
            for (int c = 0; c < TracedReverb.Channels; c++) worstCov = Math.Max(worstCov, Math.Abs(t.Tr.LabDirectCov![c] - t.Tr.LabCov[c]) / Math.Max(1e-30, Math.Abs(t.Tr.LabCov[0])));
        }
        dms.Sort(); cms.Sort(); sims.Sort();
        Console.WriteLine($"\nread-back of {n} traces, {TracedReverb.Channels} channels, {TracedReverb.DurationSeconds} s at {Fs} Hz, direct against convolution");
        Console.WriteLine($"  max |d| over all nine channels, relative to the omni peak: {worstRel:G3}");
        Console.WriteLine($"  omni energy, whole: {worstTotal:G2} dB; worst octave band 62 Hz to 16 kHz: {worstBand:G2} dB; after 1.5 s: {worstLate:G2} dB; onset shift {worstOnset} samples");
        Console.WriteLine($"  late covariance, worst relative to the omni energy: {worstCov:G3}");
        Console.WriteLine($"  direct read median {dms[dms.Count / 2]:F2} ms (max {dms[^1]:F2}); convolution median {cms[cms.Count / 2]:F1} ms (max {cms[^1]:F1}); the simulation itself median {sims[sims.Count / 2]:F1} ms");
        return 0;
    }

    // ── mode=cost ───────────────────────────────────────────────────────────────────────────────

    private static int CostMode(Env e, string outDir, string[] args)
    {
        var scene = ListenerScene(e);
        var pts = Grid2(e, outDir, out _);
        var qs = MakeQueries(e, pts, 3, 3, 1, 4, 7);
        Console.WriteLine($"\nsimulation of the game: {Fs} Hz, {TracedReverb.Rays} rays x {TracedReverb.Bounces} bounces, {TracedReverb.DurationSeconds} s, order {TracedReverb.Order} ({TracedReverb.Channels} channels), embree: {SteamAudioScene.TypeFor(e.Ctx) != 0}");
        Console.WriteLine("\nOne trace's milliseconds (median of 10 over 6 points; the game's simulation alone, the game's read-back after it, then this lab's band analysis, which the game does not do):");
        Console.WriteLine("  rays | threads | simulate ms (open street / indoors) | read-back ms (open / indoors) | analysis ms");
        Console.WriteLine($"  (machine load average before: {File.ReadAllText("/proc/loadavg").Split(' ')[0]} on 24 logical cores; the lab runs on CPUs 12-23)");
        foreach (int rays in new[] { 8192, 16384, 32768 })
            foreach (int th in rays == 8192 ? new[] { 1, 2, 4, 12 } : new[] { 2 })
            {
                using var t = new Tracer(e, scene, rays, th);
                var sim = new List<double>[2] { new(), new() }; var rb = new List<double>[2] { new(), new() }; var rd = new List<double>();
                for (int rep = 0; rep < 6; rep++)
                    for (int i = 0; i < 6; i++)
                    {
                        t.Trace(qs[i].P.Ear);
                        if (rep == 0) continue;
                        int k = i < 3 ? 0 : 1;
                        sim[k].Add(t.LastMs); rb[k].Add(t.TraceMs - t.LastMs); rd.Add(t.ReadMs);
                    }
                double Med(List<double> l) { l.Sort(); return l[l.Count / 2]; }
                Console.WriteLine($"  {rays,5} | {th,7} | {Med(sim[0]),6:F0} / {Med(sim[1]),-6:F0} | {Med(rb[0]),6:F0} / {Med(rb[1]),-6:F0} | {Med(rd),6:F0}");
            }

        Console.WriteLine("\nThroughput of a pool of simulators side by side on the 12 cores (traces per second, 36 traces):");
        Console.WriteLine("  simulators x threads | traces/s | ms per trace (wall / simulators)");
        foreach (var (w, th) in new[] { (1, 2), (3, 4), (6, 2), (12, 1) })
        {
            using var pool = new Pool(e, scene, w, th, TracedReverb.Rays);
            var jobs = Enumerable.Range(0, 36).Select(i => qs[i % qs.Count]).ToList();
            var sw = Stopwatch.StartNew();
            pool.Each(jobs, (t, i, q) => t.Trace(q.P.Ear));
            double s = sw.Elapsed.TotalSeconds;
            Console.WriteLine($"  {w,8} x {th,-9} | {36 / s,8:F1} | {1000 * s / 36,6:F0}");
        }

        Console.WriteLine("\nSame point twice (does a trace repeat itself?), band 1k level and EDT, six points:");
        using (var t = new Tracer(e, scene, TracedReverb.Rays, 2))
            foreach (var q in qs.Take(6))
            {
                var a = Measure(t.Trace(q.P.Ear)!)[4]; var b = Measure(t.Trace(q.P.Ear)!)[4];
                Console.WriteLine($"  {Where(q)}: level {F(a.Lev, 2)} / {F(b.Lev, 2)} dB, EDT {F(a.Edt, 2)} / {F(b.Edt, 2)} s, T20 {F(a.T20, 2)} / {F(b.T20, 2)} s, C80 {F(a.C80)} / {F(b.C80)} dB");
            }

        Console.WriteLine("\nWhat a point holds, bytes (measured on 10 points, mean; Brotli quality 4):");
        var rows = new List<(string Form, long Raw, long Half, long Brotli, long Small)>();
        long a32 = 0, a16 = 0, aB = 0, b32 = 0, b16 = 0, bB = 0, b8 = 0, b8B = 0, c32 = 0, c16 = 0, cB = 0;
        int n = 0;
        using (var t = new Tracer(e, scene, TracedReverb.Rays, 2))
            foreach (var q in qs.Take(10))
            {
                t.Trace(q.P.Ear);
                // (a) the nine channels of the whole response
                var raw = new byte[TracedReverb.Channels * Ir * 4];
                for (int c = 0; c < TracedReverb.Channels; c++) Buffer.BlockCopy(t.Cap[c], 0, raw, c * Ir * 4, Ir * 4);
                var half = new Half[TracedReverb.Channels * Ir];
                for (int c = 0; c < TracedReverb.Channels; c++) for (int i = 0; i < Ir; i++) half[c * Ir + i] = (Half)t.Cap[c][i];
                var hb = new byte[half.Length * 2]; System.Runtime.InteropServices.MemoryMarshal.AsBytes(half.AsSpan()).CopyTo(hb);
                a32 += raw.Length; a16 += hb.Length; aB += Brotli(hb);
                // (b) the field: per channel, band, 10 ms bin, <W x channel> (what Steam Audio's baked reflections keep, over 9 bands)
                var fld = t.Field();
                var f32 = new float[TracedReverb.Channels * Nb * 200]; int k = 0;
                foreach (var ch in fld) foreach (var bd in ch) foreach (var v in bd) f32[k++] = v;
                var fb = new byte[f32.Length * 4]; Buffer.BlockCopy(f32, 0, fb, 0, fb.Length);
                var f16 = f32.Select(v => (Half)v).ToArray(); var f16b = new byte[f16.Length * 2]; System.Runtime.InteropServices.MemoryMarshal.AsBytes(f16.AsSpan()).CopyTo(f16b);
                var q8 = f32.Select(v => v == 0 ? (byte)0 : (byte)(((v < 0) ? 128 : 0) + Math.Clamp((int)((10 * Math.Log10(Math.Abs(v)) + 120) / 1.0), 1, 127))).ToArray();
                b32 += fb.Length; b16 += f16b.Length; bB += Brotli(f16b); b8 += q8.Length; b8B += Brotli(q8);
                // (c) the figures: per band level, EDT, T20, C80, C50; the two windows' intensity vectors; ten 10 ms early bins
                var td = Measure_(t);
                var m = Measure(td);
                var par = new List<float>();
                for (int b = 0; b < Nb; b++)
                {
                    par.AddRange(new[] { (float)m[b].Lev, (float)m[b].Edt, (float)m[b].T20, (float)m[b].C80, (float)m[b].C50 });
                    for (int w = 0; w < 2; w++) par.AddRange(new[] { td.V[b * 2 + w].X, td.V[b * 2 + w].Y, td.V[b * 2 + w].Z });
                    var eb = Band(td.E, b, true, out _);
                    for (int j = 0; j < 8; j++) par.Add((float)Db(eb[j]));
                }
                var pb = new byte[par.Count * 4]; Buffer.BlockCopy(par.ToArray(), 0, pb, 0, pb.Length);
                var ph = par.Select(v => (Half)v).ToArray(); var phb = new byte[ph.Length * 2]; System.Runtime.InteropServices.MemoryMarshal.AsBytes(ph.AsSpan()).CopyTo(phb);
                c32 += pb.Length; c16 += phb.Length; cB += Brotli(phb);
                n++;
            }
        Console.WriteLine("  form                                              | float32 | float16 | float16 + Brotli | other");
        Console.WriteLine($"  (a) the 9-channel response, 2 s, as traced        | {a32 / n,7:N0} | {a16 / n,7:N0} | {aB / n,16:N0} |");
        Console.WriteLine($"  (b) energy field, 9 bands x 200 bins x 9 channels | {b32 / n,7:N0} | {b16 / n,7:N0} | {bB / n,16:N0} | 8-bit log: {b8 / n:N0}, +Brotli {b8B / n:N0}");
        Console.WriteLine($"  (c) figures: 9 bands x (5 metrics + 2 vectors + 8 early bins) | {c32 / n,7:N0} | {c16 / n,7:N0} | {cB / n,16:N0} |");
        return 0;
    }

    private static Td Measure_(Tracer t) => t.ReadLast();

    private static long Brotli(byte[] data)
    {
        var dst = new byte[BrotliEncoder.GetMaxCompressedLength(data.Length)];
        using var enc = new BrotliEncoder(4, 22);
        enc.Compress(data, dst, out _, out int written, true);
        return written;
    }

    /// <summary>A tail 45 dB under a unit impulse at 1 kHz is a point with no building near enough to answer (the open street):
    /// its figures are about a response nobody hears, so it is reported on its own.</summary>
    private const double QuietDb = -45.0;
    private static string Grp(Q q, Td reference) => q.Group + (Measure(reference)[4].Lev < QuietDb ? " (quiet tail)" : "");
    private static Compare Get(Dictionary<string, Compare> d, string k) { if (!d.TryGetValue(k, out var c)) d[k] = c = new(); return c; }

    // ── mode=live ───────────────────────────────────────────────────────────────────────────────

    private static int LiveMode(Env e, string outDir, string[] args)
    {
        int n = IArg(args, "n", 50), reps = IArg(args, "reps", 4), smoothLen = IArg(args, "smooth", 10), rays = IArg(args, "rays", TracedReverb.Rays);
        var scene = ListenerScene(e);
        var pts = Grid2(e, outDir, out _);
        var qs = MakeQueries(e, pts, n * 2 / 5, n * 3 / 10, n / 10, n / 5, 11);
        Console.WriteLine($"live vs live: {qs.Count} points ({string.Join(", ", qs.GroupBy(q => q.Group).Select(g => $"{g.Count()} {g.Key}"))}), {reps} traces each at {rays} rays, then {smoothLen} traces through the game's SmoothTail twice");
        var cmpRaw = new Dictionary<string, Compare>(); var cmpAvg = new Dictionary<string, Compare>(); var cmpSm = new Dictionary<string, Compare>();
        var raw = new Td[qs.Count][];
        var sw = Stopwatch.StartNew();
        using (var pool = new Pool(e, scene, Workers(args), Threads(args), rays))
            pool.Each(qs, (t, i, q) =>
            {
                var r = new Td[reps];
                for (int k = 0; k < reps; k++) r[k] = t.Trace(q.P.Ear)!;
                raw[i] = r;
            });
        Console.WriteLine($"raw traces: {qs.Count * reps} in {sw.Elapsed.TotalSeconds:F0} s");
        var grp = qs.Select((q, i) => Grp(q, raw[i][0])).ToArray();
        for (int i = 0; i < qs.Count; i++)
            for (int k = 0; k + 1 < reps; k += 2)
            {
                var a = Measure(raw[i][k]); var b = Measure(raw[i][k + 1]);
                foreach (var g in new[] { grp[i], "all" }) Get(cmpRaw, g).Add(a, raw[i][k], b, raw[i][k + 1]);
            }
        // As the game plays it: ten traces through SmoothTail, twice, independently; and the plain mean of the last seven.
        var seqs = qs.SelectMany((q, i) => new[] { (q, i, s: 0), (q, i, s: 1) }).ToList();
        var avg = new Td[qs.Count, 2]; var smooth = new Td[qs.Count, 2];
        sw.Restart();
        using (var pool = new Pool(e, scene, Workers(args), Threads(args), rays, smooth: true))
            pool.Each(seqs, (t, j, job) =>
            {
                var far = job.q.P.Ear + new Vector3(60f, 0f, 60f);
                t.Trace(far);                                   // moved far: the average starts again
                var last = new List<Td>();
                for (int k = 0; k < smoothLen; k++) { last.Add(t.Trace(job.q.P.Ear)!); if (last.Count > 7) last.RemoveAt(0); }
                avg[job.i, job.s] = Blend(last.Select(x => (x, 1.0)).ToList());
                var sm = new Td();
                var st = t.Tr.Smooth!;
                for (int b = 0; b < Nb; b++) for (int f = 0; f < Fr && f < st.Frames; f++) sm.E[b * Fr + f] = (float)st.OmniEnergy(b, f);
                sm.V = avg[job.i, job.s].V;
                smooth[job.i, job.s] = sm;
            });
        Console.WriteLine($"smoothed sequences: {seqs.Count} x {smoothLen + 1} traces in {sw.Elapsed.TotalSeconds:F0} s");
        for (int i = 0; i < qs.Count; i++)
        {
            var a = Measure(avg[i, 0]); var b = Measure(avg[i, 1]);
            var sa = Measure(smooth[i, 0]); var sb = Measure(smooth[i, 1]);
            foreach (var g in new[] { grp[i], "all" })
            {
                Get(cmpAvg, g).Add(a, avg[i, 0], b, avg[i, 1]);
                Get(cmpSm, g).Add(sa, smooth[i, 0], sb, smooth[i, 1]);
            }
        }
        foreach (var g in cmpRaw.Keys.OrderBy(k => k == "all" ? "~" : k))
        {
            int cnt = g == "all" ? qs.Count : grp.Count(x => x == g);
            cmpRaw[g].Print($"[{g}, {cnt} points] one trace vs another trace of the same point (what the game's tail ran before averaging)", ReportBands);
            cmpAvg[g].Print($"[{g}, {cnt} points] mean of 7 traces vs another mean of 7 (the averaging without the game's early-copy removal)", ReportBands);
            cmpSm[g].Print($"[{g}, {cnt} points] SmoothTail's own average vs another run (what the game plays; its directions are the mean's)", ReportBands);
        }
        return 0;
    }

    // ── mode=baked ──────────────────────────────────────────────────────────────────────────────

    private sealed class Grid
    {
        public readonly int S;
        public readonly Dictionary<(int, int), List<Pt>> Cells = new();
        public Grid(List<Pt> pts, int s)
        {
            S = s;
            foreach (var p in pts.Where(p => OnGrid(p, s)))
            {
                var k = ((int)MathF.Round(p.X / s), (int)MathF.Round(p.Z / s));
                if (!Cells.TryGetValue(k, out var l)) Cells[k] = l = new();
                l.Add(p);
            }
        }

        /// <summary>The nearest points of this grid that the query can see: within 2.5 spacings, then 4, up to eight.</summary>
        public List<(Pt P, double W)> Neighbours(Env e, Pt q, bool sameplace, int k = 8)
        {
            foreach (float reach in new[] { 2.5f, 4f })
            {
                int r = (int)MathF.Ceiling(reach);
                int cx = (int)MathF.Round(q.X / S), cz = (int)MathF.Round(q.Z / S);
                var c = new List<(Pt P, float D)>();
                for (int dx = -r; dx <= r; dx++)
                    for (int dz = -r; dz <= r; dz++)
                        if (Cells.TryGetValue((cx + dx, cz + dz), out var l))
                            foreach (var p in l)
                            {
                                float d = Vector3.Distance(p.Feet, q.Feet);
                                if (d > reach * S || MathF.Abs(p.Y - q.Y) > 2.0f) continue;
                                if (sameplace && !Clear(e, q.Ear, p.Ear)) continue;
                                c.Add((p, d));
                            }
                if (c.Count == 0) continue;
                c.Sort((a, b) => a.D.CompareTo(b.D));
                return c.Take(k).Select(x => (x.P, 1.0 / (x.D * x.D + 0.04))).ToList();
            }
            return new();
        }
    }

    private static (Mt[] M, Td T) BlendMetrics(List<(Td T, double W)> parts)
    {
        var m = new Mt[Nb];
        double sum = parts.Sum(p => p.W);
        var ms = parts.Select(p => (M: Measure(p.T), p.W)).ToList();
        for (int b = 0; b < Nb; b++)
        {
            double lev = Db(ms.Sum(x => x.W / sum * Math.Pow(10, x.M[b].Lev / 10)));
            double Mean(Func<Mt, double> f)
            {
                double s = 0, w = 0;
                foreach (var x in ms) { double v = f(x.M[b]); if (!double.IsNaN(v)) { s += v * x.W; w += x.W; } }
                return w > 0 ? s / w : double.NaN;
            }
            m[b] = new Mt(lev, Mean(x => x.Edt), Mean(x => x.T20), Mean(x => x.C80), Mean(x => x.C50));
        }
        return (m, Blend(parts));
    }

    private static int BakedMode(Env e, string outDir, string[] args)
    {
        int n = IArg(args, "n", 300), hard = IArg(args, "hard", 60), bakeMul = IArg(args, "bake", 1), first = IArg(args, "first", 0), count = IArg(args, "count", int.MaxValue);
        bool leak = IArg(args, "leak", 0) == 1;
        var scene = ListenerScene(e);
        var pts = Grid2(e, outDir, out _);
        var all = MakeQueries(e, pts, n * 2 / 5, n * 2 / 5, n / 5, hard, 21);
        var qs = all.Skip(first).Take(count).ToList();
        Console.WriteLine($"baked vs live: {qs.Count} of {all.Count} off-grid points ({string.Join(", ", qs.GroupBy(q => q.Group).Select(g => $"{g.Count()} {g.Key}"))}); grid traced at {bakeMul}x rays; live reference one trace at 1x, noise floor a second live trace; blend: inverse square distance over the 8 nearest of the same place{(leak ? "; and the same without the same-place test" : "")}");
        var spacings = new[] { 2, 4, 8 };
        var grids = spacings.ToDictionary(s => s, s => new Grid(pts, s));
        // What has to be traced: every grid point any query blends.
        var need = new Dictionary<(float, float, float), Pt>();
        var neigh = new Dictionary<(int Q, int S, bool L), List<(Pt P, double W)>>();
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < qs.Count; i++)
            foreach (int s in spacings)
                foreach (bool l in leak && s == 4 ? new[] { false, true } : new[] { false })
                {
                    var nb = grids[s].Neighbours(e, qs[i].P, !l);
                    neigh[(i, s, l)] = nb;
                    foreach (var (p, _) in nb) need[(p.X, p.Y, p.Z)] = p;
                }
        Console.WriteLine($"neighbours found in {sw.Elapsed.TotalSeconds:F1} s: {need.Count:N0} grid points to trace");
        var cache = new Dictionary<(float, float, float), Td>();
        var list = need.Values.ToList();
        sw.Restart();
        using (var pool = new Pool(e, scene, Workers(args), Threads(args), TracedReverb.Rays * bakeMul))
            pool.Each(list, (t, i, p) => { var td = t.Trace(p.Ear)!; lock (cache) cache[(p.X, p.Y, p.Z)] = td; });
        Console.WriteLine($"grid traces: {list.Count:N0} in {sw.Elapsed.TotalSeconds:F0} s ({list.Count / sw.Elapsed.TotalSeconds:F1} per s)");
        var live = new Td[qs.Count][];
        sw.Restart();
        using (var pool = new Pool(e, scene, Workers(args), Threads(args), TracedReverb.Rays))
            pool.Each(qs, (t, i, q) => live[i] = new[] { t.Trace(q.P.Ear)!, t.Trace(q.P.Ear)! });
        Console.WriteLine($"live traces: {qs.Count * 2} in {sw.Elapsed.TotalSeconds:F0} s");

        var grp = qs.Select((q, i) => Grp(q, live[i][0])).ToArray();
        var groups = grp.Distinct().OrderBy(x => x).Append("all").ToList();
        var keys = new List<string>();
        var cmp = new Dictionary<string, Compare>();
        Compare C(string k) { if (!cmp.TryGetValue(k, out var c)) { cmp[k] = c = new(); keys.Add(k); } return c; }
        var worst = new Dictionary<string, List<(double Score, Q Q, string What)>>();
        var noNeighbour = new Dictionary<int, List<Q>>();
        for (int i = 0; i < qs.Count; i++)
        {
            var reference = Measure(live[i][0]);
            var q = qs[i];
            foreach (var g in new[] { grp[i], "all" }) C($"live-live|{g}").Add(Measure(live[i][1]), live[i][1], reference, live[i][0]);
            foreach (int s in spacings)
                foreach (bool l in leak && s == 4 ? new[] { false, true } : new[] { false })
                {
                    var nb = neigh[(i, s, l)];
                    if (nb.Count == 0)
                    {
                        if (!noNeighbour.TryGetValue(s, out var nl)) noNeighbour[s] = nl = new();
                        nl.Add(q); continue;
                    }
                    var parts = nb.Select(x => (cache[(x.P.X, x.P.Y, x.P.Z)], x.W)).ToList();
                    var blended = Blend(parts);
                    var mA = Measure(blended);                                 // forms (a): the response's energies as traced
                    var mB = Measure(blended, tenMs: true);                    // form (b): the same, in 10 ms bins
                    var (mC, tC) = BlendMetrics(parts);                        // form (c): the figures, blended
                    string tag = l ? "leaky" : "";
                    foreach (var g in new[] { grp[i], "all" })
                    {
                        C($"{s}m a|{g}{tag}").Add(mA, blended, reference, live[i][0]);
                        if (!l)
                        {
                            C($"{s}m b|{g}").Add(mB, blended, reference, live[i][0]);
                            C($"{s}m c|{g}").Add(mC, tC, reference, live[i][0]);
                        }
                    }
                    if (!l && !grp[i].EndsWith("(quiet tail)"))
                    {
                        // The point's worst figure (quiet-tail points left out: nothing is heard there to be wrong), as a multiple of its JND, bands 125 Hz - 4 kHz.
                        double sc = 0; string what = "";
                        for (int b = 1; b <= 6; b++)
                        {
                            void T(string nm, double v) { if (!double.IsNaN(v) && v > sc) { sc = v; what = $"{nm} {BandName[b]} Hz"; } }
                            T($"level {mA[b].Lev - reference[b].Lev:+0.0;-0.0} dB", Math.Abs(mA[b].Lev - reference[b].Lev) / JndLevelDb);
                            T($"EDT {mA[b].Edt:F2} vs {reference[b].Edt:F2} s", Math.Abs(mA[b].Edt - reference[b].Edt) / reference[b].Edt / JndDecayFraction);
                            T($"C80 {mA[b].C80 - reference[b].C80:+0.0;-0.0} dB", Math.Abs(mA[b].C80 - reference[b].C80) / JndClarityDb);
                        }
                        if (!worst.TryGetValue($"{s}", out var wl)) worst[$"{s}"] = wl = new();
                        wl.Add((sc, q, what));
                    }
                }
        }
        foreach (var g in groups)
        {
            Console.WriteLine($"\n===== points of kind: {g} ({(g == "all" ? qs.Count : grp.Count(x => x == g))}) =====");
            if (cmp.TryGetValue($"live-live|{g}", out var ll)) ll.Print("live vs live, the noise floor of the reference (one trace against another)", ReportBands);
            foreach (int s in spacings)
                foreach (var form in new[] { "a", "b", "c" })
                    if (cmp.TryGetValue($"{s}m {form}|{g}", out var c))
                        c.Print($"{s} m grid, form ({form}){(form == "a" ? " (the response as traced; the energy field in its frames)" : form == "b" ? " (energy field in 10 ms bins)" : " (figures blended)")} vs live", ReportBands);
            if (cmp.TryGetValue($"4m a|{g}leaky", out var lk)) lk.Print("4 m grid, form (a), WITHOUT the same-place test (leaks through walls)", ReportBands);
        }
        foreach (var (s, l) in noNeighbour) Console.WriteLine($"\n{s} m grid: {l.Count} of {qs.Count} points had no standable grid point in view within 4 spacings: {string.Join("; ", l.Take(8).Select(Where))}");
        foreach (var (s, l) in worst.OrderBy(k => int.Parse(k.Key)))
        {
            Console.WriteLine($"\nWorst points, {s} m grid (form (a); score = worst figure over bands 125-4k as multiples of its JND; 1.0 is the JND):");
            foreach (var (sc, q, what) in l.OrderByDescending(x => x.Score).Take(12)) Console.WriteLine($"  {sc,5:F1}  {Where(q)}  {what}");
            var sorted = l.Select(x => x.Score).OrderBy(x => x).ToList();
            Console.WriteLine($"  points with every figure inside its JND (score <= 1): {100.0 * sorted.Count(x => x <= 1) / sorted.Count:F0} %; median score {sorted[sorted.Count / 2]:F1}, p90 {sorted[(int)(sorted.Count * 0.9)]:F1}");
        }
        return 0;
    }

    // ── mode=reach ──────────────────────────────────────────────────────────────────────────────

    private static int ReachMode(Env e, string outDir, string[] args)
    {
        int n = IArg(args, "n", 12);
        var pts = Grid2(e, outDir, out _);
        var qs = MakeQueries(e, pts, n / 3, n / 3, 0, n / 3 + 1, 31).Take(n).ToList();
        var radii = new[] { 25f, 50f, 100f, 200f, 400f };
        Console.WriteLine($"reach: {qs.Count} points; scene cut to the boxes within R metres of the ear, traced twice, against the full scene's trace");
        var full = ListenerScene(e);
        var cmp = radii.ToDictionary(r => r, r => new Compare());
        var floorCmp = new Compare();
        var counts = new Dictionary<float, List<int>>();
        using var t0 = new Tracer(e, full, TracedReverb.Rays, 12);
        var fullTd = qs.Select(q => new[] { t0.Trace(q.P.Ear)!, t0.Trace(q.P.Ear)! }).ToList();
        for (int i = 0; i < qs.Count; i++) floorCmp.Add(Measure(fullTd[i][1]), fullTd[i][1], Measure(fullTd[i][0]), fullTd[i][0]);
        foreach (float r in radii)
        {
            counts[r] = new();
            for (int i = 0; i < qs.Count; i++)
            {
                var ear = qs[i].P.Ear;
                var keep = e.Kept.Where(b => { var (lo, hi) = SteamAudioScene.WorldExtents(b); var c = Vector3.Clamp(ear, lo, hi); return Vector3.Distance(c, ear) <= r; }).ToList();
                counts[r].Add(keep.Count);
                using var sc = new SteamAudioScene(e.Ctx);
                sc.Build(keep);
                using var t = new Tracer(e, sc, TracedReverb.Rays, 12);
                var td = t.Trace(ear)!;
                cmp[r].Add(Measure(td), td, Measure(fullTd[i][0]), fullTd[i][0]);
            }
            Console.WriteLine($"  R = {r,3:F0} m: boxes kept per point median {counts[r].OrderBy(x => x).ElementAt(counts[r].Count / 2):N0} of {e.Kept.Count:N0}");
        }
        floorCmp.Print("full scene vs full scene (the noise floor)", ReportBands);
        foreach (float r in radii) cmp[r].Print($"scene within {r:F0} m of the ear vs the full scene", ReportBands);
        return 0;
    }
}
