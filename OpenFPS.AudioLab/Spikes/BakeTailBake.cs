using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Geometry;
using OpenFPS.Native.Platform;
using OpenFPS.Native.SteamAudio;
using OpenFPS.Server.Core;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// mode=make: bakes the listener's tail into a folder of 64 m cells (docs/BAKE_AND_SCHEDULE.md stage 3,
/// step 1). 2 m points in rooms and at hard places, 8 m out of doors; an outdoor point whose 1 kHz tail is
/// 45 dB under an impulse keeps its band levels only. The traces are Build jobs on the work pool, the scene
/// built once; a cell is written as its points' fields, Brotli (TailBakeFormat).
/// </summary>
public static partial class BakeTailSpike
{
    private static int MakeMode(Env e, string outDir, string[] args)
    {
        string folder = Arg(args, "bake") ?? Arg(args, "cells-out") ?? Path.Combine(outDir, $"cells-{e.MapId}");
        Directory.CreateDirectory(folder);
        int order = IArg(args, "order", 1), rays = IArg(args, "rays", TracedReverb.Rays);
        int threads = IArg(args, "threads", 12), workers = IArg(args, "workers", 1), limit = IArg(args, "limit", 0);
        var pts = Grid2(e, outDir, out _);
        var byXz = pts.GroupBy(p => (p.X, p.Z)).ToDictionary(g => g.Key, g => g.ToList());
        var byCell = pts.GroupBy(p => TailBakeFormat.CellOf(p.Feet)).ToDictionary(g => g.Key, g => g.ToList());
        var range = Cells(Arg(args, "cells"));
        var cells = byCell.Keys
            .Where(k => range == null || (k.Cx >= range.Value.X0 && k.Cx <= range.Value.X1 && k.Cz >= range.Value.Z0 && k.Cz <= range.Value.Z1))
            .OrderBy(k => k.Cz).ThenBy(k => k.Cx).ToList();
        if (cells.Count == 0) { Console.WriteLine($"no cells in {folder} to bake"); return 1; }
        Console.WriteLine($"bake: map {e.MapId}, {cells.Count:N0} cells of 64 m; order {order}, {rays} rays, {threads} threads; {folder}");
        var scene = ListenerScene(e);
        var tw = Tw(e);
        long probes = 0, written = 0, bytes = 0, indoor = 0, upper = 0, outdoor = 0;
        var clock = Stopwatch.StartNew();
        var pool = WorkPool.Start(Math.Max(1, workers), new WorkPoolOptions { Floor = 0 });
        using var done = new CountdownEvent(1);
        pool.Submit(JobClass.Build, () =>
        {
            try
            {
                foreach (var (cx, cz) in cells)
                {
                    var list = new List<Pt>();
                    foreach (var p in byCell[(cx, cz)])
                    {
                        bool hard = HardPoint(e, tw, p, byXz);
                        if (!(p.Indoors || hard || OnGrid(p, 8))) continue;
                        if (limit > 0 && list.Count >= limit) break;
                        list.Add(p);
                    }
                    if (list.Count == 0) continue;
                    long key = TailBakeKey.Of(cx, cz, e.Kept);
                    if (Phonon.iplProbeBatchCreate(e.Ctx, out IntPtr batch) != Phonon.IPL_STATUS_SUCCESS) continue;
                    try
                    {
                        foreach (var p in list)
                            Phonon.iplProbeBatchAddProbe(batch, new Phonon.IPLSphere { center = Phonon.World(p.Ear), radius = 6f });
                        Phonon.iplProbeBatchCommit(batch);
                        var id = new Phonon.IPLBakedDataIdentifier { type = Phonon.IPL_BAKEDDATATYPE_REFLECTIONS, variation = Phonon.IPL_BAKEDDATAVARIATION_REVERB };
                        var bp = new Phonon.IPLReflectionsBakeParams
                        {
                            scene = scene.Handle, probeBatch = batch, sceneType = SteamAudioScene.TypeFor(e.Ctx),
                            identifier = id, bakeFlags = Phonon.IPL_REFLECTIONSBAKEFLAGS_BAKECONVOLUTION,
                            numRays = rays, numDiffuseSamples = 32, numBounces = TracedReverb.Bounces,
                            simulatedDuration = TracedReverb.DurationSeconds, savedDuration = TracedReverb.DurationSeconds,
                            order = order, numThreads = threads, rayBatchSize = 16,
                            irradianceMinDistance = 1f, bakeBatchSize = 1,
                        };
                        Phonon.iplReflectionsBakerBake(e.Ctx, ref bp, IntPtr.Zero, IntPtr.Zero);
                        var serialized = Serialize(e, batch);
                        if (serialized == null) continue;
                        var file = TailBakeFormat.Write(key, cx, cz, Fs, order, TracedReverb.DurationSeconds, list.Count, serialized);
                        File.WriteAllBytes(Path.Combine(folder, TailBakeFormat.FileName(cx, cz)), file);
                        Interlocked.Add(ref bytes, file.Length);
                        Interlocked.Add(ref probes, list.Count);
                        Interlocked.Increment(ref written);
                        foreach (var p in list)
                        {
                            if (p.Indoors) Interlocked.Increment(ref indoor);
                            else if (p.Y >= 1f) Interlocked.Increment(ref upper);
                            else Interlocked.Increment(ref outdoor);
                        }
                        long n = Interlocked.Read(ref written);
                        if (n % 10 == 0 || n == cells.Count)
                            Console.WriteLine($"  {n}/{cells.Count} cells, {Interlocked.Read(ref probes):N0} probes, "
                                              + $"{Interlocked.Read(ref bytes) / 1048576.0:F1} MB, {clock.Elapsed.TotalSeconds:F0} s");
                    }
                    finally { Phonon.iplProbeBatchRelease(ref batch); }
                }
            }
            finally { done.Signal(); }
        }, name: "tail bake cells");
        done.Wait();
        pool.Stop(drain: true);
        Console.WriteLine($"\nthe bake: {Interlocked.Read(ref written):N0} of {cells.Count:N0} cells, {Interlocked.Read(ref probes):N0} probes, "
                          + $"{Interlocked.Read(ref bytes) / 1048576.0:F1} MB in {clock.Elapsed.TotalSeconds / 60:F1} min.");
        Console.WriteLine($"  probes: indoor {Interlocked.Read(ref indoor):N0}, upper floors {Interlocked.Read(ref upper):N0}, out of doors {Interlocked.Read(ref outdoor):N0}; "
                          + $"hard places are inside those counts.");
        return 0;
    }

    private static (int X0, int Z0, int X1, int Z1)? Cells(string? text)
    {
        if (text == null) return null;
        var p = text.Split(':');
        if (p.Length != 4) return null;
        return (int.Parse(p[0], CultureInfo.InvariantCulture), int.Parse(p[1], CultureInfo.InvariantCulture),
                int.Parse(p[2], CultureInfo.InvariantCulture), int.Parse(p[3], CultureInfo.InvariantCulture));
    }

    /// <summary>Stage 0's hard places at the bake grid: a stairwell's column, a doorway's indoor and outdoor
    /// points, something over the head outdoors, and a wall within a body's reach.</summary>
    private static bool HardPoint(Env e, TriangleWorld tw, Pt p, Dictionary<(float, float), List<Pt>> byXz)
    {
        if (byXz.TryGetValue((p.X, p.Z), out var column) && column.Count >= 4) return true;
        foreach (var (dx, dz) in new[] { (2f, 0f), (-2f, 0f), (0f, 2f), (0f, -2f) })
            if (byXz.TryGetValue((p.X + dx, p.Z + dz), out var beside)
                && beside.Any(o => o.Indoors != p.Indoors && MathF.Abs(o.Y - p.Y) < 0.3f)) return true;
        if (p.Indoors) return false;
        float up = Hit(e, p.Ear, Vector3.UnitY, 8f);
        if (up > 0.5f && up < 8f) return true;
        foreach (var d in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
        {
            float t = Hit(e, p.Ear, d, 2f);
            if (t > 0.2f && t < 1.5f) return true;
        }
        return false;
    }
}

/// <summary>
/// mode=sabake: Steam Audio's own baked reflections as the stored form, for the stage 1 comparison: the
/// probes are the 2 m grid points a query blends, its reflections baker stores an energy field at each
/// (3 bands, 10 ms bins, order 2), and the game's read-back reads the baked IR the simulator reconstructs.
/// </summary>
public static partial class BakeTailSpike
{
    private sealed record SaConfig(string Name, int Order, int Spacing, int Hard, float Duration, int Bounces);

    private static List<SaConfig> SaConfigs(string? text)
    {
        var list = new List<SaConfig>();
        foreach (var token in (text ?? "o2s2h2,o1s2h2,o2s4h2,o1s4h2,o1s4h4,o2s4h2d1,o1s4h2d1,o1s4h2b32").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            int order = 2, spacing = 2, hard = 2, bounces = TracedReverb.Bounces;
            float duration = TracedReverb.DurationSeconds;
            for (int i = 0; i < token.Length;)
            {
                char c = token[i++];
                int j = i;
                while (j < token.Length && char.IsDigit(token[j])) j++;
                if (j == i) continue;
                int v = int.Parse(token.AsSpan(i, j - i), CultureInfo.InvariantCulture);
                switch (c)
                {
                    case 'o': order = v; break;
                    case 's': spacing = v; break;
                    case 'h': hard = v; break;
                    case 'd': duration = v; break;
                    case 'b': bounces = v; break;
                }
                i = j;
            }
            list.Add(new SaConfig(token, order, spacing, hard, duration, bounces));
        }
        return list;
    }

    private static int SaBakeMode(Env e, string outDir, string[] args)
    {
        int n = IArg(args, "n", 300), hard = IArg(args, "hard", 60);
        int rays = IArg(args, "rays", TracedReverb.Rays), threads = IArg(args, "threads", 12);
        var scene = ListenerScene(e);
        var pts = Grid2(e, outDir, out _);
        var all = MakeQueries(e, pts, n * 2 / 5, n * 2 / 5, n / 5, hard, 21);
        var qs = all.Skip(IArg(args, "first", 0)).Take(IArg(args, "count", int.MaxValue)).ToList();
        var configs = SaConfigs(Arg(args, "configs"));

        // One live reference for every configuration.
        var clock = Stopwatch.StartNew();
        var live = new Td[qs.Count];
        using (var pool = new Pool(e, scene, Workers(args), Threads(args), rays))
            pool.Each(qs.Select((q, i) => (q, i)).ToList(), (t, j, job) => live[job.i] = t.Trace(job.q.P.Ear)!);
        var liveM = live.Select(x => Measure(x)).ToArray();
        var grp = qs.Select((q, i) => Grp(q, live[i])).ToArray();
        var groups = new[] { "indoor", "upper", "hard" }.Where(g => grp.Any(x => x.StartsWith(g))).ToArray();
        Console.WriteLine($"sabake: {qs.Count} off-grid points ({string.Join(", ", groups.Select(g => $"{g} {grp.Count(x => x.StartsWith(g))}"))}), "
                          + $"live reference in {clock.Elapsed.TotalSeconds:F1} s; {rays} rays, {threads} bake threads");

        // The stage-0 bake grid's hard places, classified once for the city totals.
        var byXz = pts.GroupBy(p => (p.X, p.Z)).ToDictionary(g => g.Key, g => g.ToList());
        var tw = Tw(e);
        var hardPoints = new bool[pts.Count];
        clock.Restart();
        for (int i = 0; i < pts.Count; i++) hardPoints[i] = HardPoint(e, tw, pts[i], byXz);
        Console.WriteLine($"  {pts.Count:N0} 2 m points classified in {clock.Elapsed.TotalSeconds:F1} s; "
                          + $"{hardPoints.Count(x => x):N0} are hard places");

        foreach (var cfg in configs)
        {
            var probes = SaProbes(e, pts, qs, grp, cfg);
            if (probes.Count == 0) { Console.WriteLine($"\nCONFIG {cfg.Name}: no probes near the queries"); continue; }
            int cityProbes = SaCityProbes(pts, hardPoints, cfg);
            if (Phonon.iplProbeBatchCreate(e.Ctx, out IntPtr batch) != Phonon.IPL_STATUS_SUCCESS)
            { Console.WriteLine($"CONFIG {cfg.Name}: no probe batch"); continue; }
            try
            {
                float radius = 3f * Math.Max(cfg.Spacing, cfg.Hard);
                foreach (var p in probes)
                    Phonon.iplProbeBatchAddProbe(batch, new Phonon.IPLSphere { center = Phonon.World(p.Ear), radius = radius });
                Phonon.iplProbeBatchCommit(batch);
                var id = new Phonon.IPLBakedDataIdentifier { type = Phonon.IPL_BAKEDDATATYPE_REFLECTIONS, variation = Phonon.IPL_BAKEDDATAVARIATION_REVERB };
                var bp = new Phonon.IPLReflectionsBakeParams
                {
                    scene = scene.Handle, probeBatch = batch, sceneType = SteamAudioScene.TypeFor(e.Ctx),
                    identifier = id, bakeFlags = Phonon.IPL_REFLECTIONSBAKEFLAGS_BAKECONVOLUTION,
                    numRays = rays, numDiffuseSamples = 32, numBounces = cfg.Bounces,
                    simulatedDuration = cfg.Duration, savedDuration = cfg.Duration,
                    order = cfg.Order, numThreads = threads, rayBatchSize = 16,
                    irradianceMinDistance = 1f, bakeBatchSize = 1,
                };
                clock.Restart();
                Phonon.iplReflectionsBakerBake(e.Ctx, ref bp, IntPtr.Zero, IntPtr.Zero);
                double bakeSeconds = clock.Elapsed.TotalSeconds;
                nuint data = Phonon.iplProbeBatchGetDataSize(batch, ref id);
                var (serRaw, serPacked) = SerializedProbeBytes(e, batch);
                double dataPer = (double)data / probes.Count;
                double packedPer = (double)serPacked / probes.Count;
                string head = $"\nCONFIG {cfg.Name}: order {cfg.Order}, {cfg.Spacing} m rooms, {cfg.Hard} m hard, "
                            + $"{cfg.Duration:F1} s, {cfg.Bounces} bounces; {probes.Count:N0} probes near the queries, "
                            + $"baked in {bakeSeconds:F1} s; data {dataPer:F0} B/probe, {data / 1e6:F1} MB for this set; "
                            + $"serialized {serRaw / (double)probes.Count:F0} B/probe, Brotli {packedPer:F0} B/probe; "
                            + $"city {cityProbes:N0} probes: data {dataPer * cityProbes / 1e6:F0} MB, Brotli {packedPer * cityProbes / 1e6:F0} MB";
                Console.WriteLine(head);

                var baked = new Td?[qs.Count];
                clock.Restart();
                using (var pool = new Pool(e, scene, Workers(args), Threads(args), rays))
                    pool.Each(qs.Select((q, i) => (q, i)).ToList(), (t, j, job) =>
                    {
                        t.Tr.LabAddProbeBatch(batch);
                        t.Tr.LabBaked = true;
                        baked[job.i] = t.Trace(job.q.P.Ear);
                    });
                var cmp = new Dictionary<string, Compare>();
                var at1k = new double[groups.Length, 4];
                for (int gi = 0; gi < groups.Length; gi++)
                {
                    var c = new Compare();
                    for (int i = 0; i < qs.Count; i++)
                    {
                        if (baked[i] is not { } b || !grp[i].StartsWith(groups[gi])) continue;
                        c.Add(Measure(b), b, liveM[i], live[i]);
                    }
                    cmp[groups[gi]] = c;
                }
                Console.WriteLine($"  baked answers traced in {clock.Elapsed.TotalSeconds:F1} s, "
                                  + $"{baked.Count(x => x == null)} of {qs.Count} had no IR");
                Console.WriteLine("  at 1 kHz, inside the JND (level / EDT / T20 / C80 %); stage 0's live-live floor is "
                                  + "indoor 100/84/70/99, upper 100/100/83/97, hard 100/75/69/98");
                foreach (var g in groups)
                {
                    var c = cmp[g];
                    Console.WriteLine($"  {g,-6}: {Pct(c.Share(0, 4))} / {Pct(c.Share(1, 4))} / {Pct(c.Share(2, 4))} / {Pct(c.Share(3, 4))}   "
                                      + $"(n {c.Diff[0, 4].Count}; level min across 125-4k {MinShare(c, 0)} %, C80 min {MinShare(c, 3)} %)");
                }
                foreach (var g in groups)
                {
                    Console.WriteLine($"\n===== {cfg.Name}, points of kind: {g} =====");
                    cmp[g].Print($"Steam Audio's baked reflections (order {cfg.Order}, {cfg.Spacing} m rooms / {cfg.Hard} m hard, "
                                 + $"{cfg.Duration:F1} s) vs live", ReportBands);
                }
            }
            finally { Phonon.iplProbeBatchRelease(ref batch); }
        }
        return 0;
    }

    private static string Pct(double v) => double.IsNaN(v) ? "-" : $"{v,3:F0}";

    private static string MinShare(Compare c, int metric)
    {
        double min = double.NaN;
        for (int b = 1; b <= 6; b++)
        {
            double s = c.Share(metric, b);
            if (!double.IsNaN(s) && (double.IsNaN(min) || s < min)) min = s;
        }
        return double.IsNaN(min) ? "-" : $"{min:F0}";
    }

    /// <summary>The probes near these queries at a configuration's grid: rooms at its spacing, hard places at
    /// their own, out of doors at 8 m (stage 0's grid).</summary>
    private static List<Pt> SaProbes(Env e, List<Pt> pts, List<Q> qs, string[] grp, SaConfig cfg)
    {
        var grids = new Dictionary<int, Grid>();
        Grid G(int s) { if (!grids.TryGetValue(s, out var g)) grids[s] = g = new Grid(pts, s); return g; }
        var wanted = new Dictionary<(float, float, float), Pt>();
        for (int i = 0; i < qs.Count; i++)
        {
            int spacing = grp[i].StartsWith("hard") ? cfg.Hard : qs[i].P.Indoors ? cfg.Spacing : 8;
            foreach (var (p, _) in G(spacing).Neighbours(e, qs[i].P, sameplace: true)) wanted[(p.X, p.Y, p.Z)] = p;
        }
        return wanted.Values.OrderBy(p => p.Y).ThenBy(p => p.X).ThenBy(p => p.Z).ToList();
    }

    /// <summary>The city's probe count for a configuration on stage 0's grid: rooms at the spacing, hard at
    /// their own, out of doors at 8 m.</summary>
    private static int SaCityProbes(List<Pt> pts, bool[] hardPoints, SaConfig cfg)
    {
        int count = 0;
        for (int i = 0; i < pts.Count; i++)
        {
            var p = pts[i];
            int spacing = hardPoints[i] ? cfg.Hard : p.Indoors ? cfg.Spacing : 8;
            if (OnGrid(p, spacing)) count++;
        }
        return count;
    }

    /// <summary>The probe batch as Steam Audio's own file, and the same bytes Brotli'd (quality 4, window 22).</summary>
    private static byte[]? Serialize(Env e, IntPtr batch)
    {
        var settings = new Phonon.IPLSerializedObjectSettings { data = IntPtr.Zero, size = 0 };
        if (Phonon.iplSerializedObjectCreate(e.Ctx, ref settings, out IntPtr obj) != Phonon.IPL_STATUS_SUCCESS) return null;
        try
        {
            Phonon.iplProbeBatchSave(batch, obj);
            int size = (int)Phonon.iplSerializedObjectGetSize(obj);
            var bytes = new byte[size];
            Marshal.Copy(Phonon.iplSerializedObjectGetData(obj), bytes, 0, size);
            return bytes;
        }
        finally { Phonon.iplSerializedObjectRelease(ref obj); }
    }

    private static (long Raw, long Packed) SerializedProbeBytes(Env e, IntPtr batch)
    {
        var settings = new Phonon.IPLSerializedObjectSettings { data = IntPtr.Zero, size = 0 };
        if (Phonon.iplSerializedObjectCreate(e.Ctx, ref settings, out IntPtr obj) != Phonon.IPL_STATUS_SUCCESS) return (0, 0);
        try
        {
            Phonon.iplProbeBatchSave(batch, obj);
            nuint size = Phonon.iplSerializedObjectGetSize(obj);
            if (size == 0 || size > int.MaxValue) return (0, 0);
            var bytes = new byte[(int)size];
            System.Runtime.InteropServices.Marshal.Copy(Phonon.iplSerializedObjectGetData(obj), bytes, 0, bytes.Length);
            var packed = new byte[System.IO.Compression.BrotliEncoder.GetMaxCompressedLength(bytes.Length)];
            if (!System.IO.Compression.BrotliEncoder.TryCompress(bytes, packed, out int written, 4, 22)) return (bytes.Length, 0);
            return (bytes.Length, written);
        }
        finally { Phonon.iplSerializedObjectRelease(ref obj); }
    }

    private static int CellsMode(Env e, string outDir, string[] args)
    {
        string folder = Arg(args, "bake") ?? Path.Combine(outDir, $"cells-{e.MapId}");
        int n = IArg(args, "n", 300), hard = IArg(args, "hard", 60);
        var scene = ListenerScene(e);
        var pts = Grid2(e, outDir, out _);
        var qs = MakeQueries(e, pts, n * 2 / 5, n * 2 / 5, n / 5, hard, 21)
                 .Skip(IArg(args, "first", 0)).Take(IArg(args, "count", int.MaxValue)).ToList();
        if (Arg(args, "cell") is { } ctext)
        {
            var c = ctext.Split(':');
            var cell = (int.Parse(c[0]), int.Parse(c[1]));
            qs = qs.Where(q => TailBakeFormat.CellOf(q.P.Feet) == cell).ToList();
        }
        var reader = new TailBakeReader(e.Ctx, folder, Fs, () => true, work => { work(); return true; });
        reader.SetGeometry(scene.Solids);
        foreach (var q in qs) reader.NoteListener(q.P.Ear);
        var (on, loaded, stale, missing) = reader.Status();
        Console.WriteLine($"cells: {qs.Count} points from {folder}; {on}, {loaded} cells loaded, {stale} stale, {missing} missing");
        var live = new Td?[qs.Count]; var baked = new Td?[qs.Count]; var filled = new bool[qs.Count];
        using var tr = new Tracer(e, scene, TracedReverb.Rays, 1);
        var attached = new HashSet<IntPtr>();
        for (int i = 0; i < qs.Count; i++)
        {
            tr.Tr.LabBaked = false;
            live[i] = tr.Trace(qs[i].P.Ear);
            if (!reader.TryUse(qs[i].P.Ear, out var batches)) continue;
            foreach (var b in batches) if (attached.Add(b)) tr.Tr.LabAddProbeBatch(b);
            tr.Tr.LabBaked = true;
            baked[i] = tr.Trace(qs[i].P.Ear);
            filled[i] = baked[i] != null;
        }
        var grp = qs.Select((q, i) => live[i] == null ? "?" : Grp(q, live[i]!)).ToArray();
        var worst = new List<(double Score, Q Q, string What)>();
        for (int i = 0; i < qs.Count; i++)
        {
            if (baked[i] is not { } b || live[i] is not { } l) continue;
            var reference = Measure(l); var m = Measure(b);
            if (!grp[i].EndsWith("(quiet tail)"))
            {
                double sc = 0; string what = "";
                for (int band = 1; band <= 6; band++)
                {
                    void T(string nm, double v) { if (!double.IsNaN(v) && v > sc) { sc = v; what = $"{nm} {BandName[band]} Hz"; } }
                    T($"level {m[band].Lev - reference[band].Lev:+0.0;-0.0} dB", Math.Abs(m[band].Lev - reference[band].Lev) / JndLevelDb);
                    T($"EDT {m[band].Edt:F2} vs {reference[band].Edt:F2} s", Math.Abs(m[band].Edt - reference[band].Edt) / reference[band].Edt / JndDecayFraction);
                    T($"C80 {m[band].C80 - reference[band].C80:+0.0;-0.0} dB", Math.Abs(m[band].C80 - reference[band].C80) / JndClarityDb);
                }
                worst.Add((sc, qs[i], what));
            }
        }
        Console.WriteLine($"  {filled.Count(x => x)} of {qs.Count} answered from the bake; live-live not measured in this smoke");
        var byGroup = new Dictionary<string, Compare>();
        foreach (var g in grp.Distinct().OrderBy(x => x).Append("all"))
        {
            var c = new Compare();
            for (int i = 0; i < qs.Count; i++)
                if (baked[i] is { } b2 && live[i] is { } l2 && (grp[i] == g || g == "all"))
                    c.Add(Measure(b2), b2, Measure(l2), l2);
            byGroup[g] = c;
            c.Print($"{g}: the game's reader vs live", ReportBands);
        }
        Console.WriteLine("\nThe ten points baked and live differ most (score: worst figure as multiples of its JND):");
        foreach (var (sc, q, what) in worst.OrderByDescending(x => x.Score).Take(10)) Console.WriteLine($"  {sc,6:F1}  {Where(q)}  {what}");
        Console.WriteLine("\nThe ten they agree best (not quiet tails):");
        foreach (var (sc, q, what) in worst.OrderBy(x => x.Score).Take(10)) Console.WriteLine($"  {sc,6:F1}  {Where(q)}  {what}");
        Console.WriteLine("\nStandable check (StandingSpots.In at each printed point):");
        foreach (var (_, q, _) in worst.OrderByDescending(x => x.Score).Take(10).Concat(worst.OrderBy(x => x.Score).Take(10)))
        {
            var spot = StandingSpots.In(e.Ecs, e.Grid, q.P.Feet + new Vector3(0f, 1f, 0f), Quaternion.Identity, new Vector3(1f, 2.2f, 1f));
            Console.WriteLine($"  /tp {q.P.Tp.Replace(",", "")}  {(spot is { } s && Vector3.Distance(s, q.P.Feet) < 0.3f ? "standable" : "NOT a standing spot")}");
        }
        return 0;
    }
}
