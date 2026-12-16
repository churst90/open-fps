using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Server.Core;

namespace OpenFPS.AudioLab.Spikes;

public static partial class BakeFieldSpike
{
    private static int _nextTraceId = 1_000_000;

    /// <summary>One synchronous late-field run on the caller's thread: the answers in request order, or
    /// null when the reference gathered nothing and no fresh answer came back.</summary>
    internal static LateField.Answer[]? TraceSync(LateField lf, Vector3 ear, int place, Vector3[] at, out double ms)
    {
        int n = at.Length;
        var ids = new int[n];
        var atPad = new Vector3[LateField.MaxSources];
        for (int i = 0; i < n; i++) { ids[i] = _nextTraceId++; atPad[i] = at[i]; }
        var clock = Stopwatch.StartNew();
        lf.TraceInLab(ear, place, ids, atPad, n);
        ms = clock.Elapsed.TotalMilliseconds;
        var buf = new LateField.Answer[LateField.MaxSources];
        int m = lf.CopyAnswers(buf);
        if (m < n) return null;
        var res = new LateField.Answer[n];
        for (int i = 0; i < n; i++)
        {
            if (buf[i].Id != ids[i] || Vector3.DistanceSquared(buf[i].At, at[i]) > 1e-4f) return null;
            res[i] = buf[i];
        }
        return res;
    }

    private static double Pct(List<double> sorted, double p)
        => sorted.Count == 0 ? double.NaN : sorted[(int)Math.Min(sorted.Count - 1, Math.Floor(p * (sorted.Count - 1) + 0.5))];

    internal static string Dist(IEnumerable<double> values, string unit = "")
    {
        var s = values.Where(v => !double.IsNaN(v)).OrderBy(v => v).ToList();
        if (s.Count == 0) return "none";
        return FormattableString.Invariant($"n {s.Count}: median {Pct(s, 0.5):F2}{unit}, p90 {Pct(s, 0.9):F2}{unit}, max {s[^1]:F2}{unit}");
    }

    internal sealed class DirectionRow
    {
        public string Class = "";
        public string ListenerTp = "", SourceTp = "";
        public float Dist;
        public double LiveRatioDb, LiveLiveRatioDb;
        public double LiveAngle, LiveLiveAngle;
        public float LiveDirectivity, LiveLiveDirectivity;
        public double BakedRatioDb, BakedDirectivity;
        public Vector3 BakedDir;
        public double BakedAngle, BakedDirectivityErr, BakedDirectivityLive;
        public float BakedDirectivityBlended;
        public Vector3 StraightDir, ArrivalDir, DirByRatio, DirByRatioDir, EarlyDir, EarlyNegDir, RoomDir, RoomDirNeg;
        public double StraightAngle, ArrivalAngle, DirByRatioAngle, DirByRatioDirectivity, DirByRatioDirAngle, DirByRatioDirDirectivity, EarlyAngle, EarlyNegAngle, RoomDirAngle, RoomDirNegAngle;
        public float MaxCornerDirectivity, MinCornerDirectivity;
        public Vector3 LiveDirVec, LiveLiveDirVec, BakedDirVec;
        public double VectorErr, LiveLiveVecErr;
        public Vector3 BakedDirectionalDir;
        public double BakedDirectionalDirectivity, BakedDirectionalAngle;
        public Vector3 NearestDir;
        public double NearestDirectivity, NearestAngle;
        public bool Scored;
        public string Flag = "";
    }

    private static readonly float[] Thresholds = { 0f, 0.05f, 0.075f, 0.1f, 0.15f, 0.2f, 0.3f, 0.5f };

    private static int DirectionMode(FieldEnv e, string[] args)
    {
        int want = IArg(args, "pairs", 201), perListener = IArg(args, "tests", 8), maxListeners = IArg(args, "maxlisteners", 120);
        int seed = IArg(args, "seed", 1);
        float ls = FArg(args, "lspacing", 4f), ss = FArg(args, "sspacing", 8f);
        var classFilter = (Arg(args, "classes") ?? "small,hall").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var rng = new Random(seed);
        var roomsByClass = e.World.RegionEntityIds
            .Where(id => e.Lookup.ContainsKey(id) && !e.Routes.IsOpenAir(e.Routes.NodeOf(id)))
            .GroupBy(id => e.RoomClass(id))
            .Where(g => g.Key != "none" && classFilter.Contains(g.Key))
            .ToDictionary(g => g.Key, g => g.ToList());
        var classes = roomsByClass.Keys.OrderBy(k => k).ToList();
        if (classes.Count == 0) { Console.WriteLine("no room classes to sample"); return 1; }
        Console.WriteLine($"direction: listener grid {ls:F0} m, source grid {ss:F0} m, {want} pairs from up to {perListener} sources a listener, "
                        + $"classes {string.Join(", ", classes.Select(k => $"{k} {roomsByClass[k].Count}"))}, seed {seed}, {LateField.MaxSources} sources a trace, "
                        + $"4096 rays");

        using var lf = new LateField(e.Ctx) { LabManual = true };
        lf.SetScene(e.Scene!);
        var rows = new List<DirectionRow>();
        var liveRuns = new List<double>();
        var pairLiveMs = new List<double>();
        var routeUs = new List<double>();
        int listenersDone = 0, silentListeners = 0, cornerSkips = 0;
        int rr = 0;
        while (rows.Count(r => r.Scored) < want && listenersDone < maxListeners)
        {
            string cls = classes[rr++ % classes.Count];
            var list = roomsByClass[cls];
            var roomEntity = e.Lookup[list[rng.Next(list.Count)]];
            if (StandingSpots.InRoom(e.Ecs, e.Grid, roomEntity) is not { } feet) continue;
            int region = e.Acoustics.GetRegionAt(e.World, feet + new Vector3(0f, 1.2f, 0f));
            if (e.Routes.IsOpenAir(e.Routes.NodeOf(region))) continue;
            if (e.RoomClass(region) != cls) continue;
            var p = new Spot(feet, region, e.Routes.NodeOf(region), true);
            listenersDone++;
            var tests = new List<Spot>();
            for (int k = 0; k < perListener * 6 && tests.Count < perListener; k++)
                if (SpotAround(e, p, 1.5f + (float)rng.NextDouble() * 25f, rng) is { } t && t.Region == region && MathF.Abs(t.Feet.Y - p.Feet.Y) < 0.5f)
                    tests.Add(t);
            if (tests.Count == 0) { cornerSkips++; continue; }

            // Grid listener corners.
            float gx = p.Feet.X / ls, gz = p.Feet.Z / ls;
            int ix = (int)MathF.Floor(gx), iz = (int)MathF.Floor(gz);
            float fx = gx - ix, fz = gz - iz;
            var lc = new List<(Spot S, float W)>();
            foreach (var (dx, dz) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
            {
                float w = (dx == 0 ? 1 - fx : fx) * (dz == 0 ? 1 - fz : fz);
                if (w > 1e-4f && SpotAt(e, (ix + dx) * ls, (iz + dz) * ls, p.Feet.Y, 0.05f) is { } s
                    && s.Region == region && MathF.Abs(s.Feet.Y - p.Feet.Y) < 0.5f) lc.Add((s, w));
            }
            // Distinct source corners over the tests.
            var corners = new Dictionary<(int, int, int), Spot>();
            var testCorners = new List<List<((int, int, int) Key, float W)>>();
            foreach (var t in tests)
            {
                float sx = t.Feet.X / ss, sz = t.Feet.Z / ss;
                int jx = (int)MathF.Floor(sx), jz = (int)MathF.Floor(sz);
                float ex = sx - jx, ez = sz - jz;
                var mine = new List<((int, int, int), float)>();
                foreach (var (dx, dz) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
                {
                    float w = (dx == 0 ? 1 - ex : ex) * (dz == 0 ? 1 - ez : ez);
                    if (w <= 1e-4f) continue;
                    var key = (jx + dx, jz + dz, (int)MathF.Round(t.Feet.Y * 10f));
                    if (!corners.ContainsKey(key))
                    {
                        if (SpotAt(e, key.Item1 * ss, key.Item2 * ss, t.Feet.Y, 0.05f) is { } s
                            && s.Region == region && MathF.Abs(s.Feet.Y - p.Feet.Y) < 0.5f) corners[key] = s;
                        else continue;
                    }
                    mine.Add((key, w));
                }
                testCorners.Add(mine);
            }
            if (lc.Count == 0 || corners.Count == 0 || testCorners.All(m => m.Sum(x => x.W) < 0.5f)) { cornerSkips++; continue; }

            var roomAnswer = TraceSync(lf, p.Ear, region, new[] { p.Src }, out _);
            Vector3 roomDir = roomAnswer != null ? roomAnswer[0].Direction : Vector3.Zero;
            var liveA = TraceSync(lf, p.Ear, region, tests.Select(t => t.Src).ToArray(), out double msA);
            double msB = 0;
            var liveB = liveA == null ? null : TraceSync(lf, p.Ear, region, tests.Select(t => t.Src).ToArray(), out msB);
            if (liveA == null || liveB == null) { silentListeners++; continue; }
            liveRuns.Add(msA); liveRuns.Add(msB);
            pairLiveMs.Add((msA + msB) / tests.Count);

            var keys = corners.Keys.ToList();
            var value = new Dictionary<((int, int, int) L, (int, int, int) S), LateField.Answer>();
            bool failed = false;
            foreach (var (cs, _) in lc)
            {
                var lkey = ((int)MathF.Round(cs.Feet.X / ls), (int)MathF.Round(cs.Feet.Z / ls), (int)MathF.Round(cs.Feet.Y * 10f));
                for (int off = 0; off < keys.Count && !failed; off += LateField.MaxSources)
                {
                    var chunk = keys.Skip(off).Take(LateField.MaxSources).ToList();
                    var ans = TraceSync(lf, cs.Ear, region, chunk.Select(k => corners[k].Src).ToArray(), out double cms);
                    if (ans == null) { failed = true; break; }
                    liveRuns.Add(cms);
                    for (int i = 0; i < chunk.Count; i++) value[(lkey, chunk[i])] = ans[i];
                }
                if (failed) break;
            }
            if (failed) { cornerSkips++; continue; }

            for (int ti = 0; ti < tests.Count; ti++)
            {
                if (rows.Count(r => r.Scored) >= want) break;
                var row = new DirectionRow
                {
                    Class = cls, ListenerTp = Tp(p.Feet), SourceTp = Tp(tests[ti].Feet),
                    Dist = Vector3.Distance(p.Feet, tests[ti].Feet),
                };
                // Live-live reference pair.
                if (liveA[ti].Ratio <= 1e-9f || liveB[ti].Ratio <= 1e-9f) { row.Flag = "live zero"; rows.Add(row); continue; }
                row.LiveRatioDb = Db(liveA[ti].Ratio);
                row.LiveLiveRatioDb = Math.Abs(Db(liveA[ti].Ratio) - Db(liveB[ti].Ratio));
                row.LiveDirectivity = liveA[ti].Directivity;
                row.LiveLiveDirectivity = MathF.Abs(liveA[ti].Directivity - liveB[ti].Directivity);
                row.LiveAngle = Angle(liveA[ti].Direction, liveB[ti].Direction);
                row.LiveLiveAngle = Angle(liveA[ti].Direction, liveB[ti].Direction);
                if (double.IsNaN(row.LiveLiveAngle)) row.LiveLiveAngle = liveA[ti].Directivity < 1e-4f && liveB[ti].Directivity < 1e-4f ? 0 : 180;

                double dbsum = 0, dirsum = 0, dsum = 0;
                row.MaxCornerDirectivity = 0; row.MinCornerDirectivity = 1;
                Vector3 dir = Vector3.Zero;
                int zeros = 0, some = 0;
                foreach (var (cs, wl) in lc)
                    foreach (var (key, ws) in testCorners[ti])
                    {
                        var lkey = ((int)MathF.Round(cs.Feet.X / ls), (int)MathF.Round(cs.Feet.Z / ls), (int)MathF.Round(cs.Feet.Y * 10f));
                        if (!value.TryGetValue((lkey, key), out var a)) continue;
                        double w = wl * ws;
                        bool none = a.Ratio <= 1e-9f;
                        if (none) zeros++; else some++;
                        if (!none) { dirsum += w; dbsum += w * Db(a.Ratio); dir += (float)w * a.Direction; dsum += w * a.Directivity;
                            if (a.Directivity > row.MaxCornerDirectivity) row.MaxCornerDirectivity = a.Directivity;
                            if (a.Directivity < row.MinCornerDirectivity) row.MinCornerDirectivity = a.Directivity; }
                    }
                double cover = lc.Sum(x => x.W) * testCorners[ti].Sum(x => x.W);
                if (cover < 0.5 || zeros + some == 0) { row.Flag = "no corners"; rows.Add(row); continue; }
                if (some == 0) { row.Flag = "all zero"; rows.Add(row); continue; }
                if (zeros > 0) { row.Flag = "corners disagree"; rows.Add(row); continue; }
                row.BakedRatioDb = dbsum / dirsum;
                row.BakedDirectivity = dsum / dirsum;
                row.BakedDirectivityBlended = (float)row.BakedDirectivity;
                float len = dir.Length();
                row.BakedDir = len > 1e-6f ? dir / len : Vector3.Zero;
                row.BakedAngle = Angle(row.BakedDir, liveA[ti].Direction);
                // The corner pair with the largest bilinear weight, unblended.
                double bestW = -1; Vector3 bestDir = Vector3.Zero; double bestD = 0;
                foreach (var (cs, wl) in lc)
                    foreach (var (key, ws) in testCorners[ti])
                    {
                        var lkey = ((int)MathF.Round(cs.Feet.X / ls), (int)MathF.Round(cs.Feet.Z / ls), (int)MathF.Round(cs.Feet.Y * 10f));
                        if (!value.TryGetValue((lkey, key), out var a) || wl * ws <= bestW) continue;
                        bestW = wl * ws; bestDir = a.Direction; bestD = a.Directivity;
                    }
                row.NearestDir = bestDir; row.NearestDirectivity = bestD; row.NearestAngle = Angle(bestDir, liveA[ti].Direction);
                row.BakedDirectivityErr = Math.Abs(row.BakedDirectivity - row.LiveDirectivity);
                row.BakedDirectivityLive = row.BakedDirectivity;
                // The physically blended directional energy: sum of w * (Directivity * Direction), its length |I|/E.
                Vector3 dirVec = Vector3.Zero;
                foreach (var (cs, wl) in lc)
                    foreach (var (key, ws) in testCorners[ti])
                    {
                        var lkey = ((int)MathF.Round(cs.Feet.X / ls), (int)MathF.Round(cs.Feet.Z / ls), (int)MathF.Round(cs.Feet.Y * 10f));
                        if (!value.TryGetValue((lkey, key), out var a)) continue;
                        dirVec += (float)(wl * ws) * a.Directivity * a.Direction;
                    }
                row.BakedDirVec = dirVec / (float)dirsum;
                float dlen = dirVec.Length();
                row.BakedDirectionalDirectivity = dlen / dirsum;
                row.BakedDirectionalDir = dlen > 1e-8f ? dirVec / dlen : Vector3.Zero;
                row.BakedDirectionalAngle = Angle(row.BakedDirectionalDir, liveA[ti].Direction);
                row.LiveDirVec = liveA[ti].Directivity * liveA[ti].Direction;
                row.LiveLiveDirVec = liveB[ti].Directivity * liveB[ti].Direction;
                row.VectorErr = Vector3.Distance(row.BakedDirVec, row.LiveDirVec);
                row.LiveLiveVecErr = Vector3.Distance(row.LiveDirVec, row.LiveLiveDirVec);
                var straight = tests[ti].Src - p.Ear;
                row.StraightDir = straight.LengthSquared() > 1e-8f ? Vector3.Normalize(straight) : Vector3.Zero;
                row.StraightAngle = Angle(row.StraightDir, liveA[ti].Direction);
                row.ArrivalDir = -row.StraightDir;
                row.ArrivalAngle = Angle(row.ArrivalDir, liveA[ti].Direction);
                var arrivals = new List<EarlyReflections.Arrival>();
                EarlyReflections.Find(tests[ti].Src, p.Ear, e.BoxSolids, arrivals, 343f);
                Vector3 early = Vector3.Zero, earlyNeg = Vector3.Zero;
                foreach (var ar in arrivals)
                {
                    var toImage = ar.ImagePosition - p.Ear;
                    if (toImage.LengthSquared() < 1e-8f) continue;
                    toImage = Vector3.Normalize(toImage);
                    float g = ar.GainMid * ar.GainMid;
                    early += g * toImage; earlyNeg -= g * toImage;
                }
                row.EarlyDir = early.LengthSquared() > 1e-10f ? Vector3.Normalize(early) : Vector3.Zero;
                row.EarlyNegDir = earlyNeg.LengthSquared() > 1e-10f ? Vector3.Normalize(earlyNeg) : Vector3.Zero;
                row.EarlyAngle = Angle(row.EarlyDir, liveA[ti].Direction);
                row.EarlyNegAngle = Angle(row.EarlyNegDir, liveA[ti].Direction);
                row.RoomDir = roomDir; row.RoomDirNeg = -roomDir;
                row.RoomDirAngle = Angle(row.RoomDir, liveA[ti].Direction);
                row.RoomDirNegAngle = Angle(row.RoomDirNeg, liveA[ti].Direction);
                // Blend variants: weighted by ratio, and by ratio*directivity (the provider's lean weight).
                double rsum = 0, rdsum = 0; Vector3 rdir = Vector3.Zero, rddir = Vector3.Zero;
                foreach (var (cs, wl) in lc)
                    foreach (var (key, ws) in testCorners[ti])
                    {
                        var lkey = ((int)MathF.Round(cs.Feet.X / ls), (int)MathF.Round(cs.Feet.Z / ls), (int)MathF.Round(cs.Feet.Y * 10f));
                        if (!value.TryGetValue((lkey, key), out var a) || a.Ratio <= 1e-9f) continue;
                        double w = wl * ws * a.Ratio;
                        rsum += w; rdir += (float)w * a.Direction;
                        double wd = w * a.Directivity;
                        rdsum += w; rddir += (float)wd * a.Direction;
                    }
                row.DirByRatio = rdir.LengthSquared() > 1e-10f ? Vector3.Normalize(rdir) : Vector3.Zero;
                row.DirByRatioAngle = Angle(row.DirByRatio, liveA[ti].Direction);
                row.DirByRatioDirectivity = row.DirByRatioDirectivity = rdir.Length() / Math.Max(1e-9, rsum);
                row.DirByRatioDir = rddir.LengthSquared() > 1e-10f ? Vector3.Normalize(rddir) : Vector3.Zero;
                row.DirByRatioDirAngle = Angle(row.DirByRatioDir, liveA[ti].Direction);
                row.DirByRatioDirDirectivity = rddir.Length() / Math.Max(1e-9, rdsum);
                row.Scored = true;
                rows.Add(row);

                // Route query cost on this same-place pair (a route needs two places, so this is the cheap refusal).
                var sw = Stopwatch.StartNew();
                int nq = 0;
                while (sw.Elapsed.TotalMilliseconds < 0.5 || nq < 3) { e.Routes.Route(tests[ti].Src, region, p.Ear, region, out _); nq++; }
                routeUs.Add(sw.Elapsed.TotalMilliseconds * 1000 / nq);
            }
            if (listenersDone % 10 == 0)
                Console.WriteLine($"  {listenersDone} listeners, {rows.Count(r => r.Scored)} scored pairs, {rows.Count(r => r.Flag != "")} flagged, {silentListeners} silent");
        }

        var scored = rows.Where(r => r.Scored).ToList();
        // Blend cost: time the lookup and blend arithmetic on the collected rows.
        var blendT = Stopwatch.StartNew();
        int nb = 0;
        while (blendT.Elapsed.TotalMilliseconds < 100 || nb < 1000) { foreach (var r in scored) _ = r.BakedDir + r.StraightDir; nb++; }
        double blendUs = blendT.Elapsed.TotalMilliseconds * 1000 / Math.Max(1, nb * Math.Max(1, scored.Count));
        Console.WriteLine($"\n  sampled {listenersDone} listeners, {silentListeners} silent, {cornerSkips} with no usable corners; "
                        + $"pairs {rows.Count} ({scored.Count} scored; flags {string.Join(", ", rows.Where(r => r.Flag != "").GroupBy(r => r.Flag).Select(g => $"{g.Key} {g.Count()}"))})");
        if (scored.Count == 0) return 0;
        Console.WriteLine($"  live-live: ratio {Dist(scored.Select(r => r.LiveLiveRatioDb), " dB")}; "
                        + $"within 1 dB {scored.Count(r => r.LiveLiveRatioDb <= 1.0) * 100.0 / scored.Count:F0} %; "
                        + $"direction {Dist(scored.Select(r => r.LiveLiveAngle), " deg")}; "
                        + $"directivity difference {Dist(scored.Select(r => (double)r.LiveLiveDirectivity))}; "
                        + $"ratio range {Dist(scored.Select(r => r.LiveRatioDb), " dB")}; directivity live {Dist(scored.Select(r => (double)r.LiveDirectivity))}");
        Console.WriteLine($"  baked ratio vs live: within 1 dB {scored.Count(r => Math.Abs(r.BakedRatioDb - r.LiveRatioDb) <= 1.0) * 100.0 / scored.Count:F0} % "
                        + $"({Dist(scored.Select(r => Math.Abs(r.BakedRatioDb - r.LiveRatioDb)), " dB")})");
        Console.WriteLine($"  baked directivity: within the live-live difference {scored.Count(r => r.BakedDirectivityErr <= r.LiveLiveDirectivity + 1e-6) * 100.0 / scored.Count:F0} % "
                        + $"({Dist(scored.Select(r => r.BakedDirectivityErr))} vs live-live {Dist(scored.Select(r => (double)r.LiveLiveDirectivity))})");
        Console.WriteLine($"  directional energy |I|/E vector (Directivity*Direction): error {Dist(scored.Select(r => r.VectorErr))}, "
                        + $"live-live difference {Dist(scored.Select(r => r.LiveLiveVecErr))}, within live-live {scored.Count(r => r.VectorErr <= r.LiveLiveVecErr + 1e-6) * 100.0 / scored.Count:F0} %; "
                        + $"baked |I|/E vector length error {Dist(scored.Select(r => Math.Abs(r.BakedDirectionalDirectivity - r.LiveDirectivity)))}");

        // Direction choices.
        void Report(string name, Func<DirectionRow, Vector3> dir, Func<DirectionRow, double> deg, string cost)
        {
            var angles = scored.Select(r => deg(r)).ToList();
            int within = 0, bad = 0;
            foreach (var r in scored)
            {
                double d = deg(r);
                if (double.IsNaN(d)) d = 180;
                if (d <= r.LiveLiveAngle + 1e-6) within++; else bad++;
            }
            var wrong = scored.Where(r => { double d = deg(r); if (double.IsNaN(d)) d = 180; return d > r.LiveLiveAngle + 1e-6; }).ToList();
            Console.WriteLine($"  ({name}) direction {Dist(angles, " deg")}; within the live-live spread {within * 100.0 / scored.Count:F0} % ({bad} wrong); "
                            + $"wrong pairs' baked directivity {Dist(wrong.Select(r => r.BakedDirectivity))}, live directivity {Dist(wrong.Select(r => (double)r.LiveDirectivity))}; cost {cost}");
            foreach (var cls in scored.Select(r => r.Class).Distinct().OrderBy(x => x))
            {
                var set = scored.Where(r => r.Class == cls).ToList();
                int w = set.Count(r => { double d = deg(r); if (double.IsNaN(d)) d = 180; return d <= r.LiveLiveAngle + 1e-6; });
                Console.WriteLine($"      {cls,-8} {set.Count,4}: within {w * 100.0 / set.Count:F0} %; error {Dist(set.Select(deg), " deg")}");
            }
        }

        Report("a", r => r.BakedDir, r => r.BakedAngle, $"no trace, blend ~{blendUs:F2} us");
        Report("a energy-weighted", r => r.BakedDirectionalDir, r => r.BakedDirectionalAngle, $"no trace, blend ~{blendUs:F2} us");
        Report("d nearest corner", r => r.NearestDir, r => r.NearestAngle, $"no trace, blend ~{blendUs:F2} us; nearest directivity err {Dist(scored.Select(r => Math.Abs(r.NearestDirectivity - r.LiveDirectivity)))}");
        Report("b straight", r => r.StraightDir, r => r.StraightAngle, $"no trace, ~0 (route query {Dist(routeUs, " us")})");
        Report("b arrival (-straight)", r => r.ArrivalDir, r => r.ArrivalAngle, $"no trace, ~0");
        Report("d ratio-weighted", r => r.DirByRatio, r => r.DirByRatioAngle, $"no trace; directivity err {Dist(scored.Select(r => Math.Abs(r.DirByRatioDirectivity - r.LiveDirectivity)))}");
        Report("d ratio*directivity-weighted", r => r.DirByRatioDir, r => r.DirByRatioDirAngle, $"no trace; directivity err {Dist(scored.Select(r => Math.Abs(r.DirByRatioDirDirectivity - r.LiveDirectivity)))}");
        Report("d early reflections", r => r.EarlyDir, r => r.EarlyAngle, $"early reflections ~363 us a pair");
        Report("d -early reflections", r => r.EarlyNegDir, r => r.EarlyNegAngle, $"early reflections ~363 us a pair");
        Report("d room's own late direction", r => r.RoomDir, r => r.RoomDirAngle, "from the listener's existing tail trace, no per-source trace");
        Report("d -room's own late direction", r => r.RoomDirNeg, r => r.RoomDirNegAngle, "from the listener's existing tail trace, no per-source trace");
        Console.WriteLine($"  corner directivity range: max corner {Dist(scored.Select(r => (double)r.MaxCornerDirectivity))}; min corner {Dist(scored.Select(r => (double)r.MinCornerDirectivity))}");

        Console.WriteLine("  threshold on baked directivity: traced live at/above, baked answer below. Errors are vs live A; live-live spread is the bar.");
        Console.WriteLine("    T      traced %   ratio<=1dB   dir median  dir p90  dir<=spread  directivity med  p90  <=spread  vec med  p90  <=spread  max live|I|/E untraced  max dir err where live>=.15 untraced");
        foreach (float th in new[] { 0f, 0.05f, 0.06f, 0.07f, 0.075f, 0.08f, 0.1f, 0.12f, 0.15f, 0.2f, 0.3f })
        {
            var dirs = new List<double>(); var dds = new List<double>(); var vecs = new List<double>();
            var dirsWithin = new List<double>(); var ddWithin = new List<double>(); var vecWithin = new List<double>();
            int traced = 0, ratioOk = 0;
            float maxUntracedLive = 0; double maxUntracedHighDirErr = 0;
            foreach (var r in scored)
            {
                bool live = r.BakedDirectivity >= th;
                if (live) traced++;
                double de = live ? 0 : r.BakedAngle; if (double.IsNaN(de)) de = 180;
                double dd = live ? 0 : r.BakedDirectivityErr;
                var cvec = live ? r.LiveDirVec : (float)r.BakedDirectivity * r.BakedDir;
                double ve = Vector3.Distance(cvec, r.LiveDirVec);
                double ratErr = live ? 0 : Math.Abs(r.BakedRatioDb - r.LiveRatioDb);
                if (ratErr <= 1.0) ratioOk++;
                dirs.Add(de); dds.Add(dd); vecs.Add(ve);
                if (de <= r.LiveLiveAngle + 1e-6) dirsWithin.Add(1);
                if (dd <= r.LiveLiveDirectivity + 1e-6) ddWithin.Add(1);
                if (ve <= r.LiveLiveVecErr + 1e-6) vecWithin.Add(1);
                if (!live)
                {
                    if (r.LiveDirectivity > maxUntracedLive) maxUntracedLive = r.LiveDirectivity;
                    if (r.LiveDirectivity >= 0.15f && de > maxUntracedHighDirErr) maxUntracedHighDirErr = de;
                }
            }
            List<double> S(IEnumerable<double> v) => v.OrderBy(x => x).ToList();
            string Med(IEnumerable<double> v, Func<List<double>, double> f) => FormattableString.Invariant($"{f(S(v)):F2}");
            double P(List<double> x, double p) => x[(int)Math.Min(x.Count - 1, Math.Floor(p * (x.Count - 1) + 0.5))];
            Console.WriteLine($"    {th,5:F3}  {traced * 100.0 / scored.Count,4:F0} %     {ratioOk * 100.0 / scored.Count,4:F0} %     "
                            + $"{Med(dirs, x => P(x, .5)),6}  {Med(dirs, x => P(x, .9)),6}  {dirsWithin.Count * 100.0 / scored.Count,4:F0} %     "
                            + $"{Med(dds, x => P(x, .5)),6}  {Med(dds, x => P(x, .9)),4}  {ddWithin.Count * 100.0 / scored.Count,4:F0} %    "
                            + $"{Med(vecs, x => P(x, .5)),5}  {Med(vecs, x => P(x, .9)),4}  {vecWithin.Count * 100.0 / scored.Count,4:F0} %    "
                            + $"{maxUntracedLive,5:F2}          {maxUntracedHighDirErr,5:F0}");
        }
        Console.WriteLine("  errors by live directivity band (baked and straight direction, vector, directivity):");
        foreach (var (lo, hi) in new[] { (0f, 0.05f), (0.05f, 0.08f), (0.08f, 0.12f), (0.12f, 0.2f), (0.2f, 1.01f) })
        {
            var set = scored.Where(r => r.LiveDirectivity >= lo && r.LiveDirectivity < hi).ToList();
            if (set.Count == 0) continue;
            int wb = set.Count(r => r.BakedAngle <= r.LiveLiveAngle + 1e-6), ws = set.Count(r => r.StraightAngle <= r.LiveLiveAngle + 1e-6);
            int wv = set.Count(r => r.VectorErr <= r.LiveLiveVecErr + 1e-6);
            Console.WriteLine($"    live |I|/E [{lo:F2}, {MathF.Min(hi, 1f):F2}): {set.Count,4} pairs, live-live {Dist(set.Select(r => r.LiveLiveAngle), " deg")}; "
                            + $"baked within {wb * 100.0 / set.Count:F0} % ({Dist(set.Select(r => r.BakedAngle), " deg")}); straight within {ws * 100.0 / set.Count:F0} % ({Dist(set.Select(r => r.StraightAngle), " deg")}); "
                            + $"vec within {wv * 100.0 / set.Count:F0} % ({Dist(set.Select(r => r.VectorErr))}); directivity err {Dist(set.Select(r => r.BakedDirectivityErr))}");
        }
        Console.WriteLine("  pairs with live directivity >= 0.15:");
        foreach (var r in scored.Where(r => r.LiveDirectivity >= 0.15f).OrderByDescending(r => r.LiveDirectivity))
            Console.WriteLine($"    live |I|/E {r.LiveDirectivity:F2} baked {r.BakedDirectivity:F2} (corners {r.MinCornerDirectivity:F2}-{r.MaxCornerDirectivity:F2}), baked angle {r.BakedAngle:F0}, straight {r.StraightAngle:F0}, live-live {r.LiveLiveAngle:F0}, ratio err {Math.Abs(r.BakedRatioDb - r.LiveRatioDb):F2} dB, {r.Class}, /tp {r.ListenerTp} -> {r.SourceTp}");
        Console.WriteLine("  threshold on max corner directivity (live at/above):");
        foreach (float th in new[] { 0.08f, 0.1f, 0.12f, 0.15f, 0.2f, 0.25f })
        {
            int traced = scored.Count(r => r.MaxCornerDirectivity >= th);
            var un = scored.Where(r => r.MaxCornerDirectivity < th).ToList();
            double maxLive = un.Count == 0 ? 0 : un.Max(r => r.LiveDirectivity);
            double maxErrHigh = un.Count == 0 ? 0 : un.Where(r => r.LiveDirectivity >= 0.15f).Select(r => double.IsNaN(r.BakedAngle) ? 180 : r.BakedAngle).DefaultIfEmpty(0).Max();
            Console.WriteLine($"    max corner >= {th:F2}: traces {traced,3} ({traced * 100.0 / scored.Count,3:F0} %), untraced max live {maxLive:F2}, max dir err where live>=.15 {maxErrHigh:F0} deg");
        }
        Console.WriteLine("  pairs with baked directivity >= 0.15:");
        foreach (var r in scored.Where(r => r.BakedDirectivity >= 0.15f).OrderByDescending(r => r.BakedDirectivity))
            Console.WriteLine($"    baked |I|/E {r.BakedDirectivity:F2} live {r.LiveDirectivity:F2}, baked angle {r.BakedAngle:F0}, straight {r.StraightAngle:F0}, live-live {r.LiveLiveAngle:F0}, ratio err {Math.Abs(r.BakedRatioDb - r.LiveRatioDb):F2} dB, {r.Class}, /tp {r.ListenerTp} -> {r.SourceTp}");
        Console.WriteLine("  ten worst straight-line pairs:");
        foreach (var r in scored.OrderByDescending(r => double.IsNaN(r.StraightAngle) ? 180 : r.StraightAngle).Take(10))
            Console.WriteLine($"    straight {r.StraightAngle,5:F0} deg vs live-live {r.LiveLiveAngle,5:F0}, |I|/E {r.BakedDirectivity:F2}, {r.Class}, /tp {r.ListenerTp} -> {r.SourceTp} ({r.Dist:F1} m)");

        Console.WriteLine($"  trace time: one live trace of the listener's sources {Dist(liveRuns, " ms")}; two live traces a pair split over sources {Dist(pairLiveMs, " ms")}");
        // Cost by number of sources in one trace, at a warm room point.
        var probe = scored[0];
        var probeSpot = SpotAt(e, float.Parse(probe.ListenerTp.Split(' ')[0], CultureInfo.InvariantCulture),
                                    float.Parse(probe.ListenerTp.Split(' ')[1], CultureInfo.InvariantCulture),
                                    float.Parse(probe.ListenerTp.Split(' ')[2], CultureInfo.InvariantCulture), 0.3f);
        if (probeSpot is { } pp)
        {
            var rng2 = new Random(7);
            var ats = new List<Vector3>();
            for (int k = 0; k < 64 && ats.Count < 16; k++)
                if (SpotAround(e, pp, 1.5f + (float)rng2.NextDouble() * 20f, rng2) is { } s) ats.Add(s.Src);
            foreach (int n in new[] { 1, 4, 8, 16 }.Where(n => n <= ats.Count))
            {
                var ts = new List<double>();
                for (int r = 0; r < 3; r++)
                {
                    TraceSync(lf, pp.Ear, pp.Region, ats.Take(n).ToArray(), out double t);
                    if (r > 0) ts.Add(t);
                }
                Console.WriteLine($"    trace of {n,2} source(s) + reference: {Dist(ts, " ms")}");
            }
        }
        return 0;
    }
}
