using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

// --load-sweep <preset ...> [rpms=idle,2000,3500,0.85r] [sec=6] [win=2] [lever=...]: stage 3c of docs/SOUND_FROM_PHYSICS.md.
// The engine held at one rpm on the dyno (a viscous brake, as --engine-taps), stepped through overrun (throttle shut),
// zero brake torque, and 5, 10, 25, 50 and 100 % of the torque it makes wide open at that rpm. The throttle for each
// share is found first on a scan (torque against throttle, interpolated), then the states are measured on a fresh
// engine one after another, each held `sec` seconds with the last `win` read. For each state: block, intake and
// tailpipe (the engine's own outputs, Pa at 1 m, free field, no bay) and their sum, A-weighted and unweighted, and the
// cylinder's state: manifold pressure, plate, trapped mass, residual, burn quality, mean effective pressures (gross,
// pumping, friction, net), pressure at exhaust opening, peak pressure and its steepest rise, fuel flow. It reads only.
// `rpms=` takes numbers, `idle`, and `0.85r` (a share of the rated speed).
public static class LoadSweepSpike
{
    private const int Sr = 44100;

    public sealed record State(string Label, float Frac, bool Overrun);

    private static readonly State[] States =
    {
        new("overrun", 0f, true), new("zero", 0f, false), new("5%", 0.05f, false), new("10%", 0.10f, false),
        new("25%", 0.25f, false), new("50%", 0.50f, false), new("100%", 1f, false),
    };

    public sealed record Row(string Preset, float Rpm, string State, float Throttle, float Nm, float MapKpa, float Pedal, float IdleAir,
        float TrappedMg, float ResidualPct, float Quality, float ImepGross, float Pmep, float Fmep, float ImepNet,
        float EvoBar, float PeakBar, float RiseBarDeg, float FuelLh,
        float BlockA, float IntakeA, float PipeA, float WholeA, float BlockU, float IntakeU, float PipeU, float WholeU,
        float SlapA = 0f, float SlapU = 0f, float HitsPerCycle = 0f, float SlapVMean = 0f, float SlapVMax = 0f);

    public static int Run(string[] args)
    {
        float seconds = 6f, window = 2f;
        string rpmSpec = "idle,2000,3500,0.85r";
        bool revs = args.Contains("revs");
        StagesOn = args.Contains("stages");
        var names = new List<string>();
        foreach (var arg in args)
        {
            if (arg.StartsWith("--")) continue;
            int eq = arg.IndexOf('=');
            if (eq > 0)
            {
                string k = arg[..eq], val = arg[(eq + 1)..];
                if (k == "sec") seconds = float.Parse(val);
                else if (k == "win") window = float.Parse(val);
                else if (k == "rpms") rpmSpec = val;
            }
            else if (VehicleProfile.Presets.ContainsKey(arg) || EngineProfile.Presets.ContainsKey(arg)) names.Add(arg);
        }
        if (args.Contains("dyno"))
        {
            // The virtual dyno's map (docs/ENGINE_TUNE.md stage 4): the spark, the mixture and the knock integral over
            // speed and load, and the idle manifold pressure its air was sized at. The friction and heat levers come
            // from the environment (LAB_FRICTION, LAB_HEAT); the dyno is on for the instrument. Diesel presets have no
            // spark map (compression ignition keeps its injection law).
            Console.WriteLine("preset\trpm\tload\tsparkBTDC\tphi\tknockIntegral\tknockLimited\tidleMapBar");
            foreach (string name in names.Count == 0 ? new List<string> { "i4_economy" } : names)
            {
                var v = Of(name);
                var lab = new LabLevers();
                ApplyEnv(lab, v);
                lab.VirtualDyno = true;
                var engine = new EngineSynth(v.Engine, 44100, 11) { Lab = lab };
                var map = engine.DynoMapNow;
                if (map == null) { Console.WriteLine($"{name}\tcompression ignition: no spark map"); continue; }
                foreach (var c in map.Cells)
                    Console.WriteLine($"{name}\t{c.Rpm:F0}\t{c.Load:F2}\t{c.SparkBtdc:F1}\t{c.Phi:F3}\t{c.KnockIntegral:F3}\t{(c.KnockLimited ? "yes" : "no")}\t{map.IdleMapBar:F3}");
            }
            return 0;
        }
        if (args.Contains("response"))
        {
            // The radiated-pressure path's gain at 100, 300, 620, 1240 and 2500 Hz, from an impulse through the filter code (stage 3e).
            var fr = new double[] { 100, 300, 620, 1240, 2500 };
            float eta = EtaEnv() > 0f ? EtaEnv() : OpenFPS.Sound.Core.Engine.EngineSynth.DefaultBlockLossFactor;
            foreach (var n in names.Count == 0 ? new List<string> { "i4_economy" } : names)
            {
                var (f0, a, fa) = OpenFPS.Sound.Core.Engine.EngineSynth.BlockPathFor(Of(n).Engine);
                var g = OpenFPS.Sound.Core.Engine.EngineSynth.AccelPathResponseDb(f0, eta, fa, 44100f, fr);
                Console.WriteLine($"{n} mode {f0:F0} Hz eta {eta:F3} (Q {1f / eta:F0}) a {a * 100:F1} cm ka=1 at {fa:F0} Hz: " + string.Join("  ", fr.Select((f, i) => $"{f:F0} Hz {g[i]:F1} dB")));
            }
            return 0;
        }
        if (args.Contains("pressuretest"))
        {
            // The block's pressure radiation (LAB_BLOCKP) by third octave, A-weighted, dB at 1 m, at a rpm and a throttle (thr=, default 0.25), with the
            // brake mean effective pressure that gives: the check of its level against Stoffels' Fig. 3.55 (4 bar BMEP, 2000 rpm, direct combustion noise).
            float thr = 0.25f;
            foreach (var a in args) if (a.StartsWith("thr=")) thr = float.Parse(a[4..]);
            _bandHalfWidth = Math.Pow(2, 1.0 / 6);
            _octaveCentres = new[] { 100f, 125f, 160f, 200f, 250f, 315f, 400f, 500f, 630f, 800f, 1000f, 1250f, 1600f, 2000f, 2500f, 3150f };
            foreach (var n in names.Count == 0 ? new List<string> { "i4_economy" } : names)
            {
                var v = Of(n);
                foreach (string tok in rpmSpec.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    float rpm = float.Parse(tok);
                    var bench = new Bench(v, rpm, l => { ApplyEnv(l, v); l.BlockFromPressure = true; });
                    var th = new List<float>();
                    var (b, _, _, nm) = bench.Hold(thr, seconds, window, eng => th.Add(eng.PartThud));
                    var e = v.Engine;
                    float vd = MathF.PI * 0.25f * (e.BoreMm * 1e-3f) * (e.BoreMm * 1e-3f) * (e.StrokeMm * 1e-3f) * e.Cylinders;
                    float bmep = nm * e.CycleDegrees * MathF.PI / 180f / vd / 1e5f;
                    var sig = StruckThings.AWeighted(th.ToArray(), Sr);
                    Console.WriteLine($"{n} {bench.Engine.Rpm:F0} rpm thr {thr:F2} {nm:F0} Nm BMEP {bmep:F1} bar: thud A overall {Db(sig):F1}");
                    Console.WriteLine("  " + string.Join(" ", OctaveBands(sig).Select(x => $"{x.Hz:F0}:{x.Db:F1}")));
                }
            }
            return 0;
        }
        if (args.Contains("residualcard"))
        {
            // The residual card (docs/EXHAUST_CARDS.md section 29): an engine at the Wisconsin thesis's speeds and loads, the load a share of
            // the brake torque at 3060 rpm wide open, each run with IdleRpm set to its own speed so the idle governor stays out. Prints the
            // trapped residual, manifold pressure, burn quality and the cycle statistics of the cycle card.
            foreach (var n in names.Count == 0 ? new List<string> { "intek_prod" } : names)
            {
                var v0 = Of(n);
                VehicleProfile At(float rpm) => v0 with { Engine = v0.Engine with { IdleRpm = rpm } };
                float max = new Bench(At(3060f), 3060f, l => ApplyEnv(l, v0)).Hold(1f, seconds, window).Nm;
                Console.WriteLine($"{n}: {max:F2} Nm at 3060 rpm wide open; rpm load throttle MAP residual quality IMEP COV partial misfire lag-1");
                foreach (float rpm in new[] { 1200f, 1750f, 3060f })
                    foreach (float load in new[] { 0.10f, 0.25f })
                    {
                        var v = At(rpm);
                        var (sg, sn) = Scan(v, rpm, l => ApplyEnv(l, v));
                        float t = ThrottleFor(sg, sn, load * max);
                        var bench = new Bench(v, rpm, l => ApplyEnv(l, v));
                        bench.Taps.Cycles = new List<EngineTaps.CycleRecord>();
                        double map = 0; int k = 0;
                        float nm = bench.Hold(t, seconds, window, e => { map += e.ManifoldBar; k++; }).Nm;
                        var tp = bench.Taps;
                        double c = Math.Max(1, tp.TrappedCount);
                        var imep = tp.Cycles.Skip(1).Select(r => (double)r.ImepBar).ToArray();
                        double mean = imep.Length > 0 ? imep.Average() : 0, sd = imep.Length > 0 ? Math.Sqrt(imep.Select(x => (x - mean) * (x - mean)).Average()) : 0;
                        double num = 0, den = 0;
                        for (int j = 0; j < imep.Length; j++) { double d = imep[j] - mean; den += d * d; if (j > 0) num += d * (imep[j - 1] - mean); }
                        Console.WriteLine($"  {rpm,5:F0} {100 * nm / max,4:F0}% {t:F3} {map / Math.Max(1, k):F3} {tp.Residual / c:F3} {tp.Quality / c:F2} {mean:F2} {100 * sd / Math.Max(1e-9, mean):F1}% "
                                          + $"{100.0 * imep.Count(x => x < 0.75 * mean && x >= 0.1 * mean) / Math.Max(1, imep.Length):F1}% {100.0 * imep.Count(x => x < 0.1 * mean) / Math.Max(1, imep.Length):F1}% {num / Math.Max(1e-12, den):F2} ({imep.Length} cycles)");
                        if (args.Contains("gx")) Console.WriteLine(GasExchange(v, new Bench(v, rpm, l => ApplyEnv(l, v)), t, seconds, window, n, rpm));
                        if (args.Contains("gxtrace")) Console.WriteLine(GasTrace(v, new Bench(v, rpm, l => ApplyEnv(l, v)), t, seconds, window));
                    }
            }
            return 0;
        }
        if (args.Contains("aircard"))
        {
            // The thesis's cases matched by fresh charge (docs/EXHAUST_CARDS.md section 29): the thesis's loads are shares of its own engine's
            // wide-open torque, which the model does not make, so each case is run at the throttle that traps the measured mixture per cycle.
            // Prints the model's residual, pressure at intake closing, CA50, COV of IMEP and IMEP beside the measured.
            // CA50 is the spark plus the Wiebe's (a=5, m=2) half-burned point of the mean burn length; P_IVC is the cylinder at intake closing.
            Console.WriteLine("case rpm load | mixture mg model/measured | residual | P_IVC kPa | CA50 deg | COV % | IMEP bar net model/measured | IMEPg J/g model/measured | IMEPnet J/g model/measured | heat scale (share of LHV) | partial misfire");
            foreach (var m in LabIntek.MeasuredCases.Where(m => names.Count == 0 || names.Contains(m.Name)))
            {
                var v0 = Of(m.Name);
                var v = v0 with { Engine = v0.Engine with { IdleRpm = m.Rpm } };
                var scan = new Bench(v, m.Rpm, l => ApplyEnv(l, v));
                var mix = new float[ScanGrid.Length];
                for (int k = 0; k < ScanGrid.Length; k++)
                {
                    scan.Hold(ScanGrid[k], 1.6f, 0.4f);
                    mix[k] = (float)(scan.Taps.FreshKg / Math.Max(1, scan.Taps.TrappedCount) * 1e6);
                }
                float t = ThrottleFor(ScanGrid, mix, m.MixtureMg);
                var bench = new Bench(v, m.Rpm, l => ApplyEnv(l, v));
                bench.Taps.Cycles = new List<EngineTaps.CycleRecord>();
                bench.Hold(t, seconds, window);
                var tp = bench.Taps;
                double c = Math.Max(1, tp.TrappedCount);
                var imep = tp.Cycles.Skip(1).Select(r => (double)r.ImepBar).ToArray();
                double mean = imep.Length > 0 ? imep.Average() : 0, sd = imep.Length > 0 ? Math.Sqrt(imep.Select(x => (x - mean) * (x - mean)).Average()) : 0;
                float vd = MathF.PI * 0.25f * MathF.Pow(v.Engine.BoreMm * 1e-3f, 2) * v.Engine.StrokeMm * 1e-3f;
                double fresh = tp.FreshKg / c, gross = tp.WorkGross / c, net = (tp.WorkGross + tp.WorkPump) / c;
                double grossPerG = fresh > 0 ? gross / fresh / 1000.0 : 0, netPerG = fresh > 0 ? net / fresh / 1000.0 : 0;
                double measPerG = m.ImepBar * 1e5 * vd / (m.MixtureMg * 1e-3);
                Console.WriteLine($"{m.Name} {m.Rpm,5:F0} {m.LoadPct,3}% | {tp.FreshKg / c * 1e6,5:F1} / {m.MixtureMg,5:F1} | {tp.Residual / c:F3} / {m.Residual:F3} | {tp.PIvc / c / 1e3,5:F1} / {m.PIvcKpa,5:F1} | {(tp.SparkDeg + 0.517 * tp.BurnDeg) / c,5:F1} / {m.Ca50Deg,5:F1} | spark {tp.PSparkBar / c:F2} bar {tp.TSpark / c:F0} K | "
                                  + $"{100 * sd / Math.Max(1e-9, mean),5:F1} / {m.CovPct,5:F1} | {mean:F2} / {m.ImepBar:F2} | {grossPerG:F0} / {measPerG:F0} | {netPerG:F0} / {measPerG:F0} | {bench.Engine.HeatScaleInUse:F2} ({100 * 0.92 * bench.Engine.HeatScaleInUse:F0}%) | "
                                  + $"{100.0 * imep.Count(x => x < 0.75 * mean && x >= 0.1 * mean) / Math.Max(1, imep.Length):F1}% {100.0 * imep.Count(x => x < 0.1 * mean) / Math.Max(1, imep.Length):F1}% ({imep.Length} cycles, throttle {t:F3})");
            }
            return 0;
        }
        if (args.Contains("fch"))
        {
            // The idle's trapped residual against Fox, Cheng and Heywood's correlation (SAE 931025, as quoted in B. P. Albert's Wisconsin
            // thesis, 2004, eq. 2.2 and 2.3), fitted on engines with an overlap factor of 0.52 to 1.43 deg/m: the model at the zero-torque
            // throttle at idle rpm, and the correlation at the model's own manifold pressure, with the overlap factor from the model's lobes.
            foreach (var n in names.Count == 0 ? new List<string> { "i4_economy" } : names)
            {
                var v = Of(n);
                var e = v.Engine;
                float of = OverlapFactor(e);
                foreach (float rpm in Rpms(e, rpmSpec))
                {
                    var (sg, sn) = Scan(v, rpm, l => ApplyEnv(l, v));
                    float t = ThrottleFor(sg, sn, 0f);
                    var bench = new Bench(v, rpm, l => ApplyEnv(l, v));
                    double map = 0; int k = 0;
                    float nm = bench.Hold(t, seconds, window, x => { map += x.ManifoldBar; k++; }).Nm;
                    var tp = bench.Taps;
                    double c = Math.Max(1, tp.TrappedCount);
                    double pi = 101.325 * map / Math.Max(1, k), pe = 101.325, r = pi / pe;
                    double first = 1.266 * of / rpm * Math.Pow(r, -0.87) * Math.Sqrt(Math.Abs(pe - pi));
                    double second = 0.632 / e.CompressionRatio * Math.Pow(r, -0.74);
                    Console.WriteLine($"{n,-14} {rpm,5:F0} rpm {nm,6:F1} Nm MAP {pi,5:F1} kPa OF {of,5:F2} deg/m: model residual {tp.Residual / c:F3}, "
                                      + $"correlation {first + second:F3} (overlap {first:F3} + clearance {second:F3}), burn quality {tp.Quality / c:F2}");
                }
            }
            return 0;
        }
        if (args.Contains("thrscan"))
        {
            // Torque against a fine throttle step at one held rpm, up and then back down on the same engine: an idle can only settle
            // where torque rises smoothly with throttle, and a jump or a loop between the two passes is where it hunts or stalls.
            foreach (var n in names.Count == 0 ? new List<string> { "i4_economy" } : names)
            {
                var v = Of(n);
                foreach (float rpm in Rpms(v.Engine, rpmSpec))
                {
                    var bench = new Bench(v, rpm, l => ApplyEnv(l, v));
                    Console.WriteLine($"{n} at {rpm:F0} rpm: pass, throttle, Nm, residual, burn quality, misfires per cycle and cylinder");
                    var grid = Enumerable.Range(0, 21).Select(k => k * 0.004f).ToList();
                    foreach (var (pass, list) in new[] { ("up", grid), ("down", Enumerable.Reverse(grid).ToList()) })
                        foreach (float t in list)
                        {
                            double map = 0; int k = 0;
                            float nm = bench.Hold(t, seconds, window, e => { map += e.ManifoldBar; k++; }).Nm;
                            var tp = bench.Taps;
                            double c = Math.Max(1, tp.TrappedCount), s = Math.Max(1, tp.Samples);
                            Console.WriteLine($"  {pass,-4} {t:F3} {nm,7:F1} {tp.Residual / c,5:F2} {tp.Quality / c,5:F2} {tp.Misfires / c,5:F2} MAP {map / Math.Max(1, k):F3} plate {tp.PlateAir / s:F4}");
                        }
                }
            }
            return 0;
        }
        if (args.Contains("gasexchange"))
        {
            // The cylinders' gas exchange at the throttle that gives zero brake torque at each rpm (docs/EXHAUST_CARDS.md, The idle's
            // charge): per cycle and cylinder, the state at intake opening, overlap top dead centre, exhaust closing and intake closing,
            // and what each valve passed between intake opening and exhaust closing. Levers from the environment.
            foreach (var n in names.Count == 0 ? new List<string> { "i4_economy" } : names)
            {
                var v = Of(n);
                foreach (float rpm in Rpms(v.Engine, rpmSpec))
                {
                    var (sg, sn) = Scan(v, rpm, l => ApplyEnv(l, v));
                    float t = ThrottleFor(sg, sn, 0f);
                    var bench = new Bench(v, rpm, l => ApplyEnv(l, v));
                    Console.WriteLine(GasExchange(v, bench, t, seconds, window, n, rpm));
                }
            }
            return 0;
        }
        if (args.Contains("idlebalance"))
        {
            // The idle's energy balance per cycle in bar of mean effective pressure (docs/EXHAUST_CARDS.md section 14), at the zero-torque
            // throttle: the fuel's energy, the heat the model releases, gross work, pumping, friction by its parts, accessories, and what is
            // left for the exhaust and the walls. Levers from the environment.
            foreach (var n in names.Count == 0 ? new List<string> { "i4_economy" } : names)
            {
                var v = Of(n);
                var e = v.Engine;
                foreach (float rpm in Rpms(e, rpmSpec))
                {
                    var (sg, sn) = Scan(v, rpm, l => ApplyEnv(l, v));
                    float t = ThrottleFor(sg, sn, 0f);
                    var bench = new Bench(v, rpm, l => ApplyEnv(l, v));
                    bench.Hold(t, seconds, window);
                    var tp = bench.Taps;
                    float swept = MathF.PI * 0.25f * (e.BoreMm * 1e-3f) * (e.BoreMm * 1e-3f) * (e.StrokeMm * 1e-3f);
                    float vd = swept * e.Cylinders;
                    float cycles = (float)(tp.Degrees / e.CycleDegrees);
                    float perBar = 1f / MathF.Max(1e-9f, cycles * vd) / 1e5f;
                    double ev = Math.Max(1, tp.TrappedCount);
                    float cylBar = e.Cylinders / vd / 1e5f;
                    float fuelBar = (float)(tp.FuelKg / ev) * (e.Fuel == FuelType.Diesel ? 42.5e6f : 44e6f) * cylBar;
                    float heatBar = (float)(tp.HeatJ / ev) * cylBar;
                    float gross = (float)tp.WorkGross * perBar, pump = (float)tp.WorkPump * perBar;
                    float rad = bench.Engine.Rpm;
                    float cyc = e.CycleDegrees * MathF.PI / 180f / vd / 1e5f;
                    float fConst = e.FrictionNm * cyc, fSpeed = e.FrictionNmPerKrpm * rad * 1e-3f * cyc, acc = bench.Engine.AccessoryTorque(rad) * cyc;
                    float net = gross + pump - fConst - fSpeed - acc;
                    Console.WriteLine($"{n} {rad:F0} rpm thr {t:F3} MAP {tp.Charge / Math.Max(1, tp.Samples) / 1000:F1} kPa: fuel {fuelBar:F2} heat {heatBar:F2} gross {gross:F2} pump {pump:F2} fric-const {fConst:F2} fric-speed {fSpeed:F2} acc {acc:F2} net {net:F2} bar; gross/fuel {gross / Math.Max(1e-6f, fuelBar):P0} gross/heat {gross / Math.Max(1e-6f, heatBar):P0} heat-gross {heatBar - gross:F2} bar");
                    // The fuel's energy as shares (no wall heat unless LAB_WALL): work on the piston, unburned, heat left in the gas at exhaust opening
                    // (heat released less gross work; with LAB_WALL the walls' share is inside it), and the gas there.
                    float fb = MathF.Max(1e-6f, fuelBar);
                    double evn = Math.Max(1, tp.EvoCount);
                    Console.WriteLine($"   shares of fuel: work {gross / fb:P0} unburned {(fuelBar - heatBar) / fb:P0} left at exhaust opening {(heatBar - gross) / fb:P0}; at exhaust opening p {tp.EvoBar / evn:F2} bar T {tp.EvoTemp / evn:F0} K mass {tp.EvoMass / evn * 1e6:F1} mg (residual {100 * tp.Residual / Math.Max(1, tp.TrappedCount):F0} % of the charge at intake closing)");
                    // Cylinder 0's cycle-averaged trace (docs/EXHAUST_CARDS.md section 25): peak and its angle, the pressure at exhaust opening
                    // and its angle, and the expansion polytrope n = -ln(p2/p1)/ln(V2/V1) from the peak to exhaust opening and from 20 degrees
                    // after the peak (past the burn) to it. Phase 0 is firing top dead centre. Also the compression polytrope, 90 degrees before
                    // top dead centre to 20 before.
                    {
                        float r = e.StrokeMm * 0.5e-3f, bo = e.BoreMm * 1e-3f, L = r * e.RodRatio;
                        float sw = MathF.PI * 0.25f * bo * bo * 2f * r, vc = sw / MathF.Max(1.5f, e.CompressionRatio - 1f);
                        double Vol(double deg) { double t = deg * Math.PI / 180; return vc + MathF.PI * 0.25 * bo * bo * (r * (1 - Math.Cos(t)) + L - Math.Sqrt(L * L - r * r * Math.Sin(t) * Math.Sin(t))); }
                        double P(int k) => tp.TraceN[k] > 0 ? tp.TraceP[k] / tp.TraceN[k] : double.NaN;
                        double Pa(double deg) => P((int)(deg * 2));
                        int pk = 0; for (int k = 0; k < 360; k++) { if (tp.TraceN[k] > 0 && (tp.TraceN[pk] == 0 || P(k) > P(pk))) pk = k; }
                        double evoPh = tp.EvoPhase / evn, evoP = Pa(Math.Round(evoPh));
                        double Poly(double a, double b) => -Math.Log(Pa(b) / Pa(a)) / Math.Log(Vol(b) / Vol(a));
                        double pkDeg = pk / 2.0;
                        Console.WriteLine($"   cylinder 0: peak {P(pk) / 1e5:F2} bar at {pkDeg:F1} deg ATDC; exhaust opens at {evoPh:F1} deg ({(evoPh <= 180 ? evoPh : evoPh - 360):F0} deg after TDC), p {evoP / 1e5:F2} bar, V ratio to TDC {Vol(evoPh) / vc:F2}; "
                                          + $"expansion n peak to EVO {Poly(pkDeg, Math.Round(evoPh)):F2}, from peak+20 {Poly(pkDeg + 20, Math.Round(evoPh)):F2}; compression n 90 to 20 deg before TDC: {Poly(e.CycleDegrees - 90, e.CycleDegrees - 20):F2}; p at -20 deg {Pa(e.CycleDegrees - 20) / 1e5:F2} bar, p at -90 deg {Pa(e.CycleDegrees - 90) / 1e5:F2} bar");
                    }
                }
            }
            return 0;
        }
        if (args.Contains("cyclecard"))
        {
            // The cycle card (docs/EXHAUST_CARDS.md section 26): every completed cycle of every cylinder at the zero-torque throttle, its net
            // indicated pressure (IMEP, bar), the peak pressure's angle, and the pressure at exhaust opening. COV is the standard deviation
            // over the mean of IMEP; partial burns are cycles under 75 % of the mean IMEP and over 10 % of it, misfires under 10 %; lag 1 is
            // the correlation of a cylinder's IMEP with its previous cycle's. Levers from the environment (LAB_CYCLEVAR).
            foreach (var n in names.Count == 0 ? new List<string> { "i4_economy" } : names)
            {
                var v = Of(n);
                foreach (float rpm in Rpms(v.Engine, rpmSpec))
                {
                    var (sg, sn) = Scan(v, rpm, l => ApplyEnv(l, v));
                    float t = ThrottleFor(sg, sn, 0f);
                    var bench = new Bench(v, rpm, l => ApplyEnv(l, v));
                    bench.Taps.Cycles = new List<EngineTaps.CycleRecord>();
                    bench.Hold(t, seconds, window);
                    var all = bench.Taps.Cycles;
                    int nc = v.Engine.Cylinders;
                    var per = new List<EngineTaps.CycleRecord>[nc];
                    for (int c = 0; c < nc; c++) per[c] = all.Where(r => r.Cyl == c).Skip(1).ToList();
                    var imep = per.SelectMany(l => l.Select(r => (double)r.ImepBar)).ToArray();
                    if (imep.Length < 4) { Console.WriteLine($"{n} {rpm:F0} rpm: only {imep.Length} cycles"); continue; }
                    double mean = imep.Average(), sd = Math.Sqrt(imep.Select(x => (x - mean) * (x - mean)).Average());
                    int partial = imep.Count(x => x < 0.75 * mean && x >= 0.1 * mean), mis = imep.Count(x => x < 0.1 * mean);
                    double num = 0, den = 0;
                    foreach (var l in per)
                    {
                        if (l.Count < 3) continue;
                        double m = l.Average(r => (double)r.ImepBar);
                        for (int k = 0; k < l.Count; k++) { double d = l[k].ImepBar - m; den += d * d; if (k > 0) num += d * (l[k - 1].ImepBar - m); }
                    }
                    var pk = per.SelectMany(l => l.Where(r => r.ImepBar >= 0.1 * mean).Select(r => (double)(r.PeakAt > 360f ? r.PeakAt - 720f : r.PeakAt))).ToArray();
                    double pkm = pk.Length > 0 ? pk.Average() : 0, pksd = pk.Length > 0 ? Math.Sqrt(pk.Select(x => (x - pkm) * (x - pkm)).Average()) : 0;
                    var evo = per.Select(l => l.Count > 0 ? l.Average(r => (double)r.EvoBar) : 0).ToArray();
                    var peakBar = per.SelectMany(l => l.Select(r => (double)r.PeakBar)).ToArray();
                    Console.WriteLine($"{n} {bench.Engine.Rpm:F0} rpm thr {t:F3}: {imep.Length} cycles, IMEP {mean:F2} bar, COV {100 * sd / Math.Max(1e-9, mean):F1} %, partial {100.0 * partial / imep.Length:F1} %, misfire {100.0 * mis / imep.Length:F1} %, lag-1 {num / Math.Max(1e-12, den):F2}, "
                                      + $"peak {peakBar.Average():F1} bar (sd {Math.Sqrt(peakBar.Select(x => (x - peakBar.Average()) * (x - peakBar.Average())).Average()):F1}) at {pkm:F1} deg (sd {pksd:F1}), Pevo per cylinder {evo.Min():F2}..{evo.Max():F2} bar");
                }
            }
            return 0;
        }
        if (args.Contains("idleparts"))
        {
            // The block split into its parts by octave (docs/EXHAUST_CARDS.md, The idle's charge and its ticking), unweighted and A-weighted, dB re
            // 20 uPa at 1 m, at the idle's zero-torque throttle (rpms=idle) or at another rpm with no load (rpms=2000). Parts: structure knock, thud
            // (the low-passed gas force), valves (impacts through the head), whine, and the rest of the block (starter, turbo, slap, if on).
            _octaveCentres = new[] { 31.5f, 63f, 125f, 250f, 500f, 1000f, 2000f, 4000f, 8000f };
            foreach (var n in names.Count == 0 ? new List<string> { "i4_economy" } : names)
            {
                var v = Of(n);
                foreach (string tok in rpmSpec.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    float rpm = tok == "idle" ? v.Engine.IdleRpm : float.Parse(tok);
                    var (sg, sn) = Scan(v, rpm, l => ApplyEnv(l, v));
                    float t = ThrottleFor(sg, sn, 0f);
                    var bench = new Bench(v, rpm, l => ApplyEnv(l, v));
                    var kn = new List<float>(); var th = new List<float>(); var va = new List<float>(); var wh = new List<float>();
                    var (b, _, _, _) = bench.Hold(t, seconds, window, eng => { kn.Add(eng.PartKnock); th.Add(eng.PartThud); va.Add(eng.PartValves); wh.Add(eng.PartWhine); });
                    var rest = new float[b.Length];
                    for (int k = 0; k < b.Length; k++) rest[k] = b[k] - kn[k] - th[k] - va[k] - wh[k];
                    Console.WriteLine($"{n} {bench.Engine.Rpm:F0} rpm, throttle {t:F3}; bands 31.5 63 125 250 500 1k 2k 4k 8k Hz");
                    foreach (var (label, sig) in new[] { ("block", b), ("knock", kn.ToArray()), ("thud", th.ToArray()), ("valves", va.ToArray()), ("whine", wh.ToArray()), ("rest", rest) })
                    {
                        Console.WriteLine($"  {label,-6} U {Db(sig),5:F1} | " + string.Join(" ", OctaveBands(sig).Select(x => $"{x.Db,5:F1}")));
                        Console.WriteLine($"  {label,-6} A {Db(StruckThings.AWeighted(sig, Sr)),5:F1} | " + string.Join(" ", OctaveBands(StruckThings.AWeighted(sig, Sr)).Select(x => $"{x.Db,5:F1}")));
                    }
                }
            }
            return 0;
        }
        if (args.Contains("idlebands"))
        {
            // The engine's own idle by octave from 31.5 Hz to 8 kHz (docs/EXHAUST_CARDS.md, The idle's body): block, intake and
            // tailpipe and their sum, unweighted then A-weighted, dB re 20 uPa at 1 m, free field, at the throttle that gives zero brake torque
            // at idle. Levers read from the environment (LAB_ACCESSORIES, LAB_BURNHEAT, LAB_FUELCUT).
            _octaveCentres = new[] { 31.5f, 63f, 125f, 250f, 500f, 1000f, 2000f, 4000f, 8000f };
            foreach (var n in names.Count == 0 ? new List<string> { "i4_economy" } : names)
            {
                var v = Of(n);
                float rpm = v.Engine.IdleRpm;
                var (sg, sn) = Scan(v, rpm, l => ApplyEnv(l, v));
                float t = ThrottleFor(sg, sn, 0f);
                var bench = new Bench(v, rpm, l => ApplyEnv(l, v));
                var (b, i, p, _) = bench.Hold(t, seconds, window);
                var whole = new float[b.Length];
                for (int k = 0; k < b.Length; k++) whole[k] = b[k] + i[k] + p[k];
                Console.WriteLine($"{n} idle {bench.Engine.Rpm:F0} rpm, throttle {t:F3}, MAP {bench.Taps.Charge / Math.Max(1, bench.Taps.Samples) / 1000.0:F1} kPa; bands 31.5 63 125 250 500 1k 2k 4k 8k Hz");
                foreach (var (label, sig) in new[] { ("block", b), ("intake", i), ("pipe", p), ("whole", whole) })
                {
                    Console.WriteLine($"  {label,-6} U {Db(sig),5:F1} | " + string.Join(" ", OctaveBands(sig).Select(x => $"{x.Db,5:F1}")));
                    Console.WriteLine($"  {label,-6} A {Db(StruckThings.AWeighted(sig, Sr)),5:F1} | " + string.Join(" ", OctaveBands(StruckThings.AWeighted(sig, Sr)).Select(x => $"{x.Db,5:F1}")));
                }
            }
            return 0;
        }
        if (args.Contains("bands"))
        {
            // Octave band levels of the block at full load at nnorm 0.9 (stage 3e round three): unweighted dB at 1 m, same reference as the rows.
            foreach (var n in names.Count == 0 ? new List<string> { "i4_economy" } : names)
            {
                var v = Of(n);
                foreach (float nn in new[] { 0.1f, 0.9f })
                    foreach (float thr in new[] { 0f, 1f })
                    {
                        float rpm = EngineRating.RpmAt(v.Engine, nn);
                        // No load is the throttle that gives zero brake torque (the card's state), not a closed throttle, where the
                        // engine is motoring and the gas force is a fraction of what it is when the engine only carries itself.
                        float t = thr;
                        if (thr == 0f) { var (sg, sn) = Scan(v, rpm, l => ApplyEnv(l, v)); t = ThrottleFor(sg, sn, 0f); }
                        var bench = new Bench(v, rpm, l => ApplyEnv(l, v));
                        var (b, _, _, _) = bench.Hold(t, seconds, window);
                        Console.WriteLine($"{n} nnorm {nn:F1} {rpm:F0} rpm {(thr > 0 ? "full" : "no")} load (throttle {t:F2}), peak gas {bench.Taps.GasPeakN:F0} N, peak inertia {bench.Taps.InertiaPeakN:F0} N, slap hits {bench.Taps.SlapHits:F0}, slap own {bench.Taps.Db(bench.Taps.Slap):F1} dB, slap v mean {bench.Taps.SlapV / Math.Max(1, bench.Taps.SlapHits):F3} max {bench.Taps.SlapVMax:F3} m/s, block: " + string.Join("  ", OctaveBands(b).Select(x => $"{x.Hz:F0} Hz {x.Db:F1}")));
                    }
            }
            return 0;
        }
        if (args.Contains("slapkeep"))
        {
            foreach (var n in names.Count == 0 ? VehicleProfile.Presets.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList() : names)
                Console.WriteLine($"{n} {SlapKeepFor(Of(n)):R}");
            return 0;
        }
        if (args.Contains("anchors"))
        {
            // The BlockAcceleration anchor of each engine, as "preset anchor" lines (stage 3e).
            foreach (var n in names.Count == 0 ? VehicleProfile.Presets.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList() : names)
                Console.WriteLine($"{n} {AccelAnchorFor(Of(n)):R}");
            return 0;
        }
        if (args.Contains("grid")) return Grid(names.Count == 0 ? new List<string> { "i4_economy" } : names, rpmSpec == "idle,2000,3500,0.85r" ? "idle,1000,1500,2000,3000,4000" : rpmSpec, seconds, window);
        if (args.Contains("scan")) return ScanTable(names.Count == 0 ? new List<string> { "i4_economy" } : names, rpmSpec == "idle,2000,3500,0.85r" ? "idle,2000,3500" : rpmSpec);
        if (args.Contains("ledger")) return Ledger(names.Count == 0 ? new List<string> { "i4_economy" } : names, rpmSpec == "idle,2000,3500,0.85r" ? "idle,1000,1500,2000,3000,4000" : rpmSpec, seconds, window);
        if (args.Contains("friction")) return FrictionTable(names.Count == 0 ? new List<string> { "i4_economy" } : names,
            rpmSpec == "idle,2000,3500,0.85r" ? "idle,1000,1500,2000,3000,4000,5000,redline" : rpmSpec);
        if (revs) return RevCard(names.Count == 0 ? new List<string> { "i4_economy" } : names, Arg(args, "rev=") is { } rv ? rv.Split(',').Select(float.Parse).ToArray() : new[] { 2f, 5f, 10f });
        if (names.Count == 0) names.AddRange(new[] { "i4_economy", "i4_midsize", "v6", "pickup_v8", "diesel_i4" });

        Console.WriteLine("Load sweep: the engine held at one rpm on the dyno. Levels are the engine's own outputs at 1 m, free field, no bay or cabin; dB re 20 uPa, A-weighted (A) and unweighted (U).");
        Console.WriteLine("Nm is the torque the engine delivers to the brake (gas torque less mechanical friction, pumping inside the gas). MAP in kPa. thr is the pedal asked; plate is the pedal after its lag (a diesel's is fuel).");
        Console.WriteLine("IMEPg gross is the compression and expansion strokes, PMEP the exhaust and intake strokes (negative is a loss), FMEP the mechanical friction model, net = g + p - f; all bar over the swept volume of every cylinder.");
        Console.WriteLine($"{"preset",-12} {"rpm",5} {"state",-8} {"thr",5} {"Nm",6} {"MAP",5} {"plate",5} {"idleA",5} {"trapmg",6} {"res%",5} {"qual",5} {"IMEPg",6} {"PMEP",6} {"FMEP",5} {"net",6} {"Pevo",5} {"Ppk",5} {"dp/dθ",5} {"fuel",5}   "
                        + $"{"blockA",6} {"intkA",6} {"pipeA",6} {"wholeA",6}   {"blockU",6} {"intkU",6} {"pipeU",6} {"wholeU",6}   {"slapA",5} {"slapU",5} {"hit/cy",6} {"vMean",5} {"vMax",5}");
        foreach (string name in names)
        {
            var v = Of(name);
            foreach (float rpm in Rpms(v.Engine, rpmSpec))
                foreach (var r in Sweep(name, v, rpm, seconds, window, l => ApplyEnv(l, null))) Print(r);
        }
        return 0;
    }

    /// <summary>Cylinder 0 through the overlap, averaged over cycles in 4 degree bins: lifts, cylinder pressure, the two ports' wave sums
    /// (gauge), each valve's flow (positive out of the cylinder) and the cylinder's mass and burnt mass.</summary>
    private static string GasTrace(VehicleProfile v, Bench bench, float throttle, float settle, float window)
    {
        const int bins = 60; const float from = 270f, w = 4f;
        var acc = new double[bins, 9]; var n = new int[bins];
        float dt = 1f / Sr, last = 0f; int cycles = 0;
        bench.Hold(throttle, settle, window, eng =>
        {
            var cv = eng.ViewCylinder(0);
            if (cv.Phase < last) cycles++;
            last = cv.Phase;
            int k = (int)((cv.Phase - from) / w);
            if (k < 0 || k >= bins) return;
            acc[k, 0] += cv.LiftE * 1e3; acc[k, 1] += cv.LiftI * 1e3; acc[k, 2] += cv.Pressure / 1e5; acc[k, 3] += cv.PortE / 1e5; acc[k, 4] += cv.PortI / 1e5;
            acc[k, 5] += cv.FlowE * dt * 1e6; acc[k, 6] += cv.FlowI * dt * 1e6; acc[k, 7] += cv.Mass * 1e6; acc[k, 8] += cv.Burnt * 1e6;
            n[k]++;
        });
        double cyc = Math.Max(1, cycles);
        var sb = new System.Text.StringBuilder($"  cylinder 0 over {cycles} cycles; deg liftE liftI (mm) p (bar) portE portI (bar, gauge wave sums) flowE flowI (mg per bin, + out) mass burnt (mg)\n");
        for (int k = 0; k < bins; k++)
        {
            if (n[k] == 0) continue;
            double m = n[k];
            sb.AppendLine($"  {from + w * k,4:F0} {acc[k, 0] / m,5:F2} {acc[k, 1] / m,5:F2} {acc[k, 2] / m,6:F3} {acc[k, 3] / m,6:F3} {acc[k, 4] / m,6:F3} {acc[k, 5] / cyc,7:F2} {acc[k, 6] / cyc,7:F2} {acc[k, 7] / m,6:F1} {acc[k, 8] / m,6:F1}");
        }
        return sb.ToString();
    }

    private static string GasExchange(VehicleProfile v, Bench bench, float throttle, float settle, float window, string name, float rpm)
    {
        var e = v.Engine;
        int nc = e.Cylinders;
        var prev = new EngineSynth.CylinderView[nc];
        double[] acc = new double[24]; int cycles = 0;
        // per cylinder running values for the cycle in progress
        var inOverlap = new bool[nc]; var flowE = new double[nc]; var flowI = new double[nc]; var pE = new double[nc]; var pI = new double[nc]; var nO = new int[nc];
        var gotIvo = new bool[nc]; var gotTdc = new bool[nc]; var gotEvc = new bool[nc]; var gotIvc = new bool[nc];
        var rec = new double[nc][];
        for (int c = 0; c < nc; c++) rec[c] = new double[24];
        float dt = 1f / Sr;
        var (b, i, p, nm) = bench.Hold(throttle, settle, window, eng =>
        {
            for (int c = 0; c < nc; c++)
            {
                var cv = eng.ViewCylinder(c);
                var pv = prev[c];
                var r = rec[c];
                bool wrapped = cv.Phase < pv.Phase;
                if (wrapped)
                {
                    if (gotIvc[c] && gotEvc[c])
                    {
                        for (int k = 0; k < 24; k++) acc[k] += r[k];
                        cycles++;
                    }
                    Array.Clear(r); flowE[c] = flowI[c] = pE[c] = pI[c] = 0; nO[c] = 0; gotIvo[c] = gotTdc[c] = gotEvc[c] = gotIvc[c] = false;
                }
                // overlap: both valves off the seat
                bool both = cv.LiftE > 1e-5f && cv.LiftI > 1e-5f;
                if (both)
                {
                    if (!gotIvo[c]) { gotIvo[c] = true; r[0] = cv.Pressure; r[1] = cv.Temp; r[2] = cv.Mass; r[3] = cv.Burnt; }
                    flowE[c] += cv.FlowE * dt; flowI[c] += cv.FlowI * dt; pE[c] += cv.PortE; pI[c] += cv.PortI; nO[c]++;
                    r[8] = flowE[c]; r[9] = flowI[c];
                    r[10] = nO[c] > 0 ? pE[c] / nO[c] : 0; r[11] = nO[c] > 0 ? pI[c] / nO[c] : 0;
                    r[12] = nO[c] * dt * 1000.0;
                }
                if (!gotTdc[c] && pv.Phase < 360f && cv.Phase >= 360f) { gotTdc[c] = true; r[4] = cv.Pressure; r[5] = cv.Temp; r[6] = cv.Mass; r[7] = cv.Burnt; }
                if (!gotEvc[c] && pv.LiftE > 1e-5f && cv.LiftE <= 1e-5f && cv.Phase > 300f) { gotEvc[c] = true; r[13] = cv.Pressure; r[14] = cv.Temp; r[15] = cv.Mass; r[16] = cv.Burnt; }
                if (!gotIvc[c] && pv.LiftI > 1e-5f && cv.LiftI <= 1e-5f && cv.Phase > 360f) { gotIvc[c] = true; r[17] = cv.Pressure; r[18] = cv.Temp; r[19] = cv.Mass; r[20] = cv.Burnt; }
                prev[c] = cv;
            }
        });
        double d = Math.Max(1, cycles);
        string Mg(double x) => (x * 1e6 / d).ToString("F1");
        string Bar(double x) => (x / 1e5 / d).ToString("F3");
        double map = bench.Taps.Charge / Math.Max(1, bench.Taps.Samples) / 1000.0;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"{name} {bench.Engine.Rpm:F0} rpm, throttle {throttle:F3}, MAP {map:F1} kPa, {cycles} cycles of {nc} cylinders, overlap open {acc[12] / d:F1} ms");
        sb.AppendLine($"  at intake opening  : p {Bar(acc[0])} bar  T {acc[1] / d:F0} K  mass {Mg(acc[2])} mg  burnt {Mg(acc[3])} mg");
        sb.AppendLine($"  at overlap TDC     : p {Bar(acc[4])} bar  T {acc[5] / d:F0} K  mass {Mg(acc[6])} mg  burnt {Mg(acc[7])} mg");
        sb.AppendLine($"  at exhaust closing : p {Bar(acc[13])} bar  T {acc[14] / d:F0} K  mass {Mg(acc[15])} mg  burnt {Mg(acc[16])} mg");
        sb.AppendLine($"  at intake closing  : p {Bar(acc[17])} bar  T {acc[18] / d:F0} K  mass {Mg(acc[19])} mg  burnt {Mg(acc[20])} mg  residual {(acc[20] / Math.Max(1e-12, acc[19])) * 100:F1} %");
        sb.AppendLine($"  through overlap    : exhaust valve {Mg(acc[8])} mg (positive out of the cylinder), intake valve {Mg(acc[9])} mg (positive out of the cylinder); mean port pressure, exhaust {acc[10] / d / 1000:F1} kPa, intake {acc[11] / d / 1000:F1} kPa (gauge sums of the two waves)");
        return sb.ToString().TrimEnd();
    }

    private static void Print(Row r)
        => Console.WriteLine($"{r.Preset,-12} {r.Rpm,5:F0} {r.State,-8} {r.Throttle,5:F3} {r.Nm,6:F1} {r.MapKpa,5:F1} {r.Pedal,5:F3} {r.IdleAir,5:F3} {r.TrappedMg,6:F1} {r.ResidualPct,5:F1} {r.Quality,5:F2} "
                           + $"{r.ImepGross,6:F2} {r.Pmep,6:F2} {r.Fmep,5:F2} {r.ImepNet,6:F2} {r.EvoBar,5:F2} {r.PeakBar,5:F1} {r.RiseBarDeg,5:F2} {r.FuelLh,5:F2}   "
                           + $"{r.BlockA,6:F1} {r.IntakeA,6:F1} {r.PipeA,6:F1} {r.WholeA,6:F1}   {r.BlockU,6:F1} {r.IntakeU,6:F1} {r.PipeU,6:F1} {r.WholeU,6:F1}   {r.SlapA,5:F1} {r.SlapU,5:F1} {r.HitsPerCycle,6:F2} {r.SlapVMean,5:F3} {r.SlapVMax,5:F3}");

    private static IEnumerable<float> Rpms(EngineProfile e, string spec)
    {
        var seen = new List<float>();
        float rated = EngineRating.RatedRpm(e);
        foreach (string tok in spec.Split(','))
        {
            float rpm = tok == "idle" ? e.IdleRpm : tok == "peak" ? e.PeakTorqueRpm : tok == "redline" ? 0.95f * e.RedlineRpm
                : tok.EndsWith('r') ? float.Parse(tok[..^1]) * rated : float.Parse(tok);
            rpm = Math.Min(rpm, 0.95f * e.RedlineRpm);
            if (seen.Any(s => MathF.Abs(s - rpm) < 0.05f * rpm)) continue;
            seen.Add(rpm);
            yield return rpm;
        }
    }

    /// <summary>A fresh engine, cranked, idled, and put on the dyno at a speed; the driver steps it.</summary>
    private sealed class Bench
    {
        public readonly EngineSynth Engine;
        public readonly EngineTaps Taps = new();
        public float[] LastSlap = Array.Empty<float>();
        private readonly Driveline _dl;
        private readonly Driver _driver;
        private readonly float _rpm;
        public Bench(VehicleProfile v, float rpm, Action<LabLevers>? lever)
        {
            var lab = new LabLevers { Taps = Taps };
            lever?.Invoke(lab);
            if (lab.BlockAcceleration && lab.AccelAnchor == 0f) lab.AccelAnchor = AccelAnchorFor(v);
            if (lab.PistonSlap && lab.SlapKeep == 1f && !_findingKeep && !CarFrontSpike.LabOn("LAB_SLAP_NOKEEP")) lab.SlapKeep = SlapKeepFor(v);
            Engine = new EngineSynth(v.Engine, Sr, 7) { Lab = lab };
            _dl = new Driveline(v);
            _driver = new Driver(_dl, Engine);
            _rpm = rpm;
            Advance(new DriveOrder(DriverAction.Cranking, 0.5f), 0.5f);
            Advance(new DriveOrder(DriverAction.Idling, 1.5f), 1.5f);
        }

        /// <summary>Idle with no load for a while with the taps cleared, so the instrument can read what the engine does at its own idle.</summary>
        public void IdleTaps(float seconds)
        {
            Taps.Clear();
            Advance(new DriveOrder(DriverAction.Idling, seconds), seconds);
        }

        public (float[] Block, float[] Intake, float[] Pipe, float Nm) Hold(float throttle, float settle, float window, Action<EngineSynth>? each = null)
        {
            var order = new DriveOrder(DriverAction.Holding, settle + window, _rpm, throttle);
            int n = (int)((settle + window) * Sr), from = (int)(settle * Sr);
            var b = new float[n - from]; var i = new float[n - from]; var p = new float[n - from];
            LastSlap = new float[n - from];
            double tq = 0;
            float dt = 1f / Sr, phase = 0f;
            for (int k = 0; k < n; k++, phase += dt)
            {
                if (k == from) Taps.Clear();
                _driver.Apply(order, phase, dt);
                _dl.Step(Engine, dt);
                if (k >= from) { each?.Invoke(Engine); b[k - from] = Engine.Block; i[k - from] = Engine.Intake; p[k - from] = Engine.Exhaust; LastSlap[k - from] = Engine.SlapOut; tq += Engine.Torque; }
            }
            return (b, i, p, (float)(tq / (n - from)));
        }

        /// <summary>A free rev in neutral, idle to rated and back, the engine loaded only by its own inertia: the throttle follows a
        /// linear rpm ramp up over <paramref name="seconds"/>. Returns, for each nnorm, what the engine did on the way up while
        /// within 0.04 of it.</summary>
        public List<(float N, float Rpm, float Thr, float Nm, float[] B, float[] I, float[] P)> Rev(float seconds, float[] nnorms, float rated)
        {
            float idle = Engine.Profile.IdleRpm, span = rated - idle;
            var res = new List<(float, float, float, float, float[], float[], float[])>();
            float dt = 1f / Sr, integral = 0f;
            int total = (int)(seconds * Sr);
            foreach (float nn in nnorms)
            {
                // Run the whole ramp again for each bin so each starts from the same cold state and taps are cleared on entry.
                var b = new List<float>(); var i = new List<float>(); var p = new List<float>();
                double tq = 0, th = 0, rp = 0; int cnt = 0; bool taps = false;
                for (int k = 0; k < total; k++)
                {
                    float t = k * dt, target = idle + span * t / seconds;
                    _driver.Apply(new DriveOrder(DriverAction.Idling, 1f), 10f, dt);
                    float err = (target - Engine.Rpm) / span;
                    integral = Math.Clamp(integral + err * 1.2f * dt, 0f, 1f);
                    Engine.Throttle = Math.Clamp(0.10f + integral + err * 1.2f, 0f, 1f);
                    _dl.Step(Engine, dt);
                    float n = (Engine.Rpm - idle) / span;
                    if (MathF.Abs(n - nn) < 0.04f)
                    {
                        if (!taps) { Taps.Clear(); taps = true; }
                        b.Add(Engine.Block); i.Add(Engine.Intake); p.Add(Engine.Exhaust); tq += Engine.Torque; th += Engine.Throttle; rp += Engine.Rpm; cnt++;
                    }
                    else if (taps && n > nn) break;
                }
                res.Add((nn, (float)(rp / Math.Max(1, cnt)), (float)(th / Math.Max(1, cnt)), (float)(tq / Math.Max(1, cnt)), b.ToArray(), i.ToArray(), p.ToArray()));
                lastTaps.Add(CloneTaps());
                // Back to idle before the next ramp.
                for (int k = 0; k < (int)(2.5f * Sr); k++) { _driver.Apply(new DriveOrder(DriverAction.Idling, 1f), 10f, dt); _dl.Step(Engine, dt); }
                integral = 0f;
            }
            return res;
        }
        public readonly List<EngineTaps> lastTaps = new();
        private EngineTaps CloneTaps() => (EngineTaps)Taps.GetType().GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(Taps, null)!;

        private void Advance(DriveOrder order, float seconds)
        {
            int n = (int)(seconds * Sr);
            float dt = 1f / Sr, phase = 0f;
            for (int k = 0; k < n; k++, phase += dt) { _driver.Apply(order, phase, dt); _dl.Step(Engine, dt); }
        }
    }

    private static float EtaEnv() => float.TryParse(System.Environment.GetEnvironmentVariable("LAB_ETA"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float e) ? e : 0f;

    /// <summary>Octave band levels, 63 Hz to 8 kHz (edges at the centre over and times the square root of two), unweighted, dB re the rows' reference.</summary>
    private static float[] _octaveCentres = { 63f, 125f, 250f, 500f, 1000f, 2000f, 4000f, 8000f };

    private static double _bandHalfWidth = Math.Sqrt(2);
    private static List<(float Hz, float Db)> OctaveBands(float[] x)
    {
        int n = 1; while (n * 2 <= x.Length) n *= 2;
        var re = new double[n]; var im = new double[n];
        double win = 0;
        for (int i = 0; i < n; i++) { double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n); re[i] = x[i] * w; win += w * w; }
        for (int i = 1, j = 0; i < n; i++) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) (re[i], re[j]) = (re[j], re[i]); }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len;
            for (int i = 0; i < n; i += len)
                for (int k = 0; k < len / 2; k++)
                {
                    double wr = Math.Cos(ang * k), wi = Math.Sin(ang * k);
                    int p = i + k, q = i + k + len / 2;
                    double tr = re[q] * wr - im[q] * wi, ti = re[q] * wi + im[q] * wr;
                    re[q] = re[p] - tr; im[q] = im[p] - ti; re[p] += tr; im[p] += ti;
                }
        }
        var res = new List<(float, float)>();
        foreach (float fc in _octaveCentres)
        {
            double half = _bandHalfWidth, lo = fc / half, hi = fc * half, ms = 0;
            for (int k = 1; k < n / 2; k++)
            {
                double f = k * (double)Sr / n;
                if (f >= lo && f < hi) ms += 2 * (re[k] * re[k] + im[k] * im[k]) / ((double)n * win);
            }
            res.Add((fc, (float)(10 * Math.Log10(Math.Max(ms, 1e-20) / 4e-10))));
        }
        return res;
    }

    private static readonly Dictionary<string, float> AnchorCache = new();
    private static readonly Dictionary<string, float> KeepCache = new();
    private static bool _findingKeep;

    /// <summary>The scale the block's other parts take with PistonSlap on, so the block at the engine's own idle, no load, keeps the
    /// level that was approved: sqrt(1 - slap power / (block power - slap power)) over 6 s of idle, from the engine's own state.
    /// Printed by `--load-sweep slapkeep`; 0 means the slap alone is louder than the approved idle block.</summary>
    public static float SlapKeepFor(VehicleProfile v)
    {
        string key = v.Name ?? v.Engine.GetHashCode().ToString();
        if (KeepCache.TryGetValue(key, out float k)) return k;
        _findingKeep = true;
        try
        {
            var bench = new Bench(v, v.Engine.IdleRpm, l => { ApplyEnv(l, null); l.PistonSlap = true; l.SlapKeep = 1f; });
            bench.IdleTaps(6f);
            double slap = bench.Taps.Slap, others = bench.Taps.Block - slap;
            k = others <= 0 ? 0f : (float)Math.Sqrt(Math.Max(0.0, 1.0 - slap / others));
        }
        finally { _findingKeep = false; }
        KeepCache[key] = k;
        return k;
    }

    /// <summary>The scale that gives the acceleration thud the old thud's level at this engine's own idle, no load (stage 3e):
    /// sqrt(sum of the old thud squared / sum of the acceleration signal squared) over 6 s of idle, from the engine's own
    /// state, one number per engine and not a table.</summary>
    public static float AccelAnchorFor(VehicleProfile v)
    {
        string key = v.Name ?? v.Engine.GetHashCode().ToString();
        if (AnchorCache.TryGetValue(key, out float a)) return a;
        var bench = new Bench(v, v.Engine.IdleRpm, l => { l.BlockAcceleration = true; l.AccelAnchor = 1f; l.BlockLossFactor = EtaEnv(); l.AccelRoundOne = System.Environment.GetEnvironmentVariable("LAB_ACCEL") == "r1"; l.Inertia = CarFrontSpike.LabOn("LAB_INERTIA"); l.PistonSlap = CarFrontSpike.LabOn("LAB_SLAP"); });
        bench.IdleTaps(6f);
        a = (float)Math.Sqrt(bench.Taps.ThudRef / Math.Max(1e-30, bench.Taps.ThudAcc));
        AnchorCache[key] = a;
        return a;
    }

    /// <summary>Sets the lab levers every instrument reads from the environment (LAB_IMPACT, LAB_WALL, LAB_ACCEL).</summary>
    public static void ApplyEnv(LabLevers l, VehicleProfile? v)
    {
        l.ImpactSpeed = CarFrontSpike.LabOn("LAB_IMPACT");
        l.WallHeat = System.Environment.GetEnvironmentVariable("LAB_WALL") != "0";
        l.MufflerLossLaw = System.Environment.GetEnvironmentVariable("LAB_MUFFLER") != "0";
        l.KeepPackingFlat = System.Environment.GetEnvironmentVariable("LAB_MUFFLER") == "baffle";
        l.TurbineLossMeasured = System.Environment.GetEnvironmentVariable("LAB_TURBINE") != "0";
        l.PackedCoreLaw = CarFrontSpike.LabOn("LAB_PACKED", byDefault: true);
        l.BayCompartmentLaw = CarFrontSpike.LabOn("LAB_BAY", byDefault: true);
        l.EndStrouhalLaw = CarFrontSpike.LabOn("LAB_ENDST", byDefault: true);
        l.GasExchangeHeat = CarFrontSpike.LabOn("LAB_GASHEAT");
        l.FrictionFromParts = System.Environment.GetEnvironmentVariable("LAB_FRICTION") != "0";
        l.HeatFromFuel = System.Environment.GetEnvironmentVariable("LAB_HEAT") != "0";
        l.VirtualDyno = System.Environment.GetEnvironmentVariable("LAB_DYNO") != "0";
        l.BurntGasBalance = System.Environment.GetEnvironmentVariable("LAB_BALANCE") != "0";
        l.Inertia = CarFrontSpike.LabOn("LAB_INERTIA");
        l.PistonSlap = CarFrontSpike.LabOn("LAB_SLAP");
        if (l.PistonSlap && v != null && !_findingKeep && !CarFrontSpike.LabOn("LAB_SLAP_NOKEEP")) l.SlapKeep = SlapKeepFor(v);
        l.BurnHeatsPipe = CarFrontSpike.LabOn("LAB_BURNHEAT");
        l.FuelCut = System.Environment.GetEnvironmentVariable("LAB_FUELCUT") != "0";
        l.TurbulentFlame = System.Environment.GetEnvironmentVariable("LAB_TURBULENT") != "0";
        l.IdleControl = CarFrontSpike.LabOn("LAB_IDLECTL");
        l.Starter = System.Environment.GetEnvironmentVariable("LAB_STARTER") != "0";
        l.Carburettor = CarFrontSpike.LabOn("LAB_CARB");
        l.IdleScrew = CarFrontSpike.LabOn("LAB_SCREW");
        l.FuelBreakup = CarFrontSpike.LabOn("LAB_BREAKUP");
        l.RollingByOctave = System.Environment.GetEnvironmentVariable("LAB_ROLL") != "0";
        // LAB_TREAD=share of the rolling power from the tread's blocks; LAB_TREAD_EVEN=1 spaces them evenly.
        if (float.TryParse(System.Environment.GetEnvironmentVariable("LAB_TREAD"), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var tread)) l.TreadShare = Math.Clamp(tread, 0f, 1f);
        l.TreadUniform = CarFrontSpike.LabOn("LAB_TREAD_EVEN");
        l.CavityRing = System.Environment.GetEnvironmentVariable("LAB_CAVITY") != "0";
        l.Accessories = System.Environment.GetEnvironmentVariable("LAB_ACCESSORIES") != "0";
        l.GasExchangeHeat = CarFrontSpike.LabOn("LAB_GASHEAT");
        l.SparkReserve = System.Environment.GetEnvironmentVariable("LAB_SPARK") != "0";
        l.CycleVariation = CarFrontSpike.LabOn("LAB_CYCLEVAR");
        l.FlameLaw = System.Environment.GetEnvironmentVariable("LAB_FLAME") != "0";
        l.FixedSparkBtdc = float.TryParse(System.Environment.GetEnvironmentVariable("LAB_SPARKFIX"), System.Globalization.CultureInfo.InvariantCulture, out float sf) ? sf : 0f;
        l.BlockFromPressure = CarFrontSpike.LabOn("LAB_BLOCKP");
        l.FlameConstant = float.TryParse(System.Environment.GetEnvironmentVariable("LAB_FLAMEK"), System.Globalization.CultureInfo.InvariantCulture, out float fk) ? fk : 0f;
        l.FlameSpeedPower = float.TryParse(System.Environment.GetEnvironmentVariable("LAB_FLAMEE"), System.Globalization.CultureInfo.InvariantCulture, out float fe) ? fe : 0f;
        ApplyChain(l, v);
        string body = System.Environment.GetEnvironmentVariable("LAB_BODY") ?? "";
        if (body is "1" or "force" or "roll") { l.BlockBody = true; l.BlockBodyDrive = body == "roll" ? 1 : 0; }
        if (CarFrontSpike.LabOn("LAB_ACCEL") || System.Environment.GetEnvironmentVariable("LAB_ACCEL") == "r1") { l.BlockAcceleration = true; l.AccelRoundOne = System.Environment.GetEnvironmentVariable("LAB_ACCEL") == "r1"; l.BlockLossFactor = EtaEnv(); if (v != null) l.AccelAnchor = AccelAnchorFor(v); }
    }

    /// <summary>LAB_CHAIN: 1 / gas / inertia (section 23, the old sheet), body (section 24, the derived body law), body-nothud (the same, thud removed).</summary>
    public static void ApplyChain(LabLevers l, VehicleProfile? v)
    {
        string chain = System.Environment.GetEnvironmentVariable("LAB_CHAIN") ?? "";
        l.InertiaChain = chain is "1" or "gas" or "inertia" or "body" or "body-nothud";
        l.InertiaChainParts = chain == "gas" ? 1 : chain == "inertia" ? 2 : 3;
        l.InertiaChainBody = chain is "body" or "body-nothud";
        l.InertiaChainNoThud = chain == "body-nothud";
        if (v != null && l.InertiaChainBody) { l.ChainCarMassKg = v.MassKg; l.ChainCarLengthM = v.LengthMetres; l.ChainCarWidthM = v.WidthMetres; l.ChainCarHeightM = v.HeightMetres; }
    }

    private static readonly float[] ScanGrid =
    {
        0f, 0.02f, 0.035f, 0.045f, 0.055f, 0.065f, 0.08f, 0.10f, 0.12f, 0.15f, 0.18f, 0.22f, 0.27f, 0.33f, 0.40f, 0.50f, 0.62f, 0.75f, 0.88f, 1f,
    };

    /// <summary>Throttle against brake torque at one rpm, on one engine run through the grid.</summary>
    /// <summary>Fox, Cheng and Heywood's overlap factor in deg/m from the model's own lift law (EngineSynth.Lift): the intake valves'
    /// diameter times lift from intake opening to where the two lifts cross, plus the exhaust's from there to exhaust closing, over one
    /// cylinder's displacement. The head diameter stands in for the inner seat diameter.</summary>
    public static float OverlapFactor(EngineProfile e)
    {
        static double Lift(CamLobe lobe, double deg)
        {
            double d = deg - lobe.CentrelineDegrees;
            if (d > 360) d -= 720; else if (d < -360) d += 720;
            double u = Math.Abs(d) / (lobe.DurationDegrees * 0.5);
            if (u >= 1) return 0;
            double w = Math.Cos(Math.PI * 0.5 * u);
            return lobe.MaxLiftMm * 1e-3 * Math.Pow(w * w, 0.6 + 2 * lobe.RampFraction);
        }
        double di = e.IntakeValve.DiameterMm * 1e-3 * e.IntakeValve.Count, de = e.ExhaustValve.DiameterMm * 1e-3 * e.ExhaustValve.Count;
        double sum = 0, step = 0.05;
        for (double th = 180; th < 540; th += step)
        {
            double li = Lift(e.IntakeCam, th), le = Lift(e.ExhaustCam, th);
            if (li <= 0 || le <= 0) continue;
            sum += (li < le ? di * li : de * le) * step;
        }
        double vd = Math.PI / 4 * Math.Pow(e.BoreMm * 1e-3, 2) * e.StrokeMm * 1e-3;
        return (float)(sum / vd);
    }

    public static (float[] Thr, float[] Nm) Scan(VehicleProfile v, float rpm, Action<LabLevers>? lever = null)
    {
        var bench = new Bench(v, rpm, lever);
        var nm = new float[ScanGrid.Length];
        for (int k = 0; k < ScanGrid.Length; k++) nm[k] = bench.Hold(ScanGrid[k], 1.6f, 0.4f).Nm;
        return (ScanGrid, nm);
    }

    /// <summary>`scan`: the torque the bench holds at each throttle of the scan grid, and its share of wide open, at
    /// each speed: how far a throttle's travel is from its torque, which a governor's droop is set across.</summary>
    private static int ScanTable(List<string> names, string rpmSpec)
    {
        Console.WriteLine("preset\trpm\tthrottle\tNm\tshareOfFull");
        foreach (string name in names)
        {
            var v = Of(name);
            foreach (float rpm in Rpms(v.Engine, rpmSpec))
            {
                var (thr, nm) = Scan(v, rpm, l => ApplyEnv(l, null));
                for (int k = 0; k < thr.Length; k++)
                    Console.WriteLine($"{name}\t{rpm:F0}\t{thr[k]:F3}\t{nm[k]:F2}\t{nm[k] / MathF.Max(1e-6f, nm[^1]):F2}");
            }
        }
        return 0;
    }

    /// <summary>The throttle that gives a torque, linearly between scan points (torque rises with throttle).</summary>
    private static float ThrottleFor(float[] thr, float[] nm, float target)
    {
        if (target <= nm[0]) return thr[0];
        for (int k = 1; k < nm.Length; k++)
            if (nm[k] >= target)
            {
                float f = (target - nm[k - 1]) / MathF.Max(1e-6f, nm[k] - nm[k - 1]);
                return thr[k - 1] + f * (thr[k] - thr[k - 1]);
            }
        return thr[^1];
    }

    /// <summary>`stages` on the command line: one line per state of what the exhaust network carries at each stage (EngineTaps).</summary>
    public static bool StagesOn;

    public static IEnumerable<Row> Sweep(string name, VehicleProfile v, float rpm, float seconds, float window, Action<LabLevers>? lever = null)
    {
        var (thr, nm) = Scan(v, rpm, lever);
        float full = nm[^1];
        var bench = new Bench(v, rpm, lever);
        // Highest load first would leave the exhaust hot for the light states; the other way leaves it cool for the heavy
        // ones. Down from full, as a vehicle backing off, and long enough (sec) for the gas to follow.
        var order = States.Reverse().ToArray();
        var rows = new List<Row>();
        foreach (var s in order)
        {
            float t = s.Overrun ? 0f : s.Frac == 0f ? ThrottleFor(thr, nm, 0f) : ThrottleFor(thr, nm, s.Frac * full);
            var (b, i, p, tq) = bench.Hold(t, seconds, window);
            rows.Add(Measure(name, v, rpm, s.Label, t, tq, bench, b, i, p));
            if (StagesOn)
            {
                var k = bench.Taps;
                Console.WriteLine($"  stages {name} {bench.Engine.Rpm:F0} {s.Label,-8} port {k.Db(k.Port):F1} merge {k.Db(k.Merge):F1} preM {k.Db(k.BeforeMuffler):F1} postM {k.Db(k.AfterMuffler):F1} direct {k.Db(k.Direct):F1} jet {k.Db(k.Jet):F1} shell {k.Db(k.Shell):F1} dB re 20 uPa in the pipe");
            }
        }
        rows.Reverse();
        return rows;
    }

    /// <summary>`grid`: the engine held at the brake mean effective pressures an engine map is taken at (0, 1, 2, 4, 8 bar and full
    /// load), one line per point, with what a map reports (fuel flow, brake thermal efficiency, MAP) and the model's gross indicated
    /// efficiency, FMEP and PMEP, so the model can be set beside EPA's engine maps (stage 3d of docs/SOUND_FROM_PHYSICS.md). A point
    /// above what the engine makes at that speed is left out. Tab separated, for a script.</summary>
    private static int Grid(List<string> names, string rpmSpec, float seconds, float window)
    {
        Action<LabLevers> lever = l => ApplyEnv(l, null);
        Console.WriteLine("preset\trpm\tbmepAsk\tbmep\tNm\tMAPkPa\tfuelGs\tfuelLhPerL\tbtePct\titeGrossPct\tIMEPg\tPMEP\tFMEP\tevoBar\tqual\tres%");
        foreach (string name in names)
        {
            var v = Of(name);
            var e = v.Engine;
            float vd = MathF.PI * 0.25f * MathF.Pow(e.BoreMm * 1e-3f, 2) * e.StrokeMm * 1e-3f * e.Cylinders;
            float k = (e.Strokes == 2 ? 2f : 4f) * MathF.PI;
            float lhv = e.Fuel == FuelType.Diesel ? 42.5e6f : 44e6f;
            float rho = e.Fuel == FuelType.Diesel ? 0.83f : 0.74f;
            foreach (float rpm in Rpms(e, rpmSpec))
            {
                var (thr, nm) = Scan(v, rpm, lever);
                float full = nm[^1];
                var bench = new Bench(v, rpm, lever);
                foreach (float ask in new[] { 99f, 8f, 4f, 2f, 1f, 0f })
                {
                    float target = ask >= 99f ? full : ask * 1e5f * vd / k;
                    if (ask < 99f && target > 0.97f * full) continue;
                    float t = ask >= 99f ? 1f : ThrottleFor(thr, nm, target);
                    var (b, i, p, tq) = bench.Hold(t, seconds, window);
                    var r = Measure(name, v, rpm, "g", t, tq, bench, b, i, p);
                    float rps = bench.Engine.Rpm;
                    float fuelKgS = r.FuelLh * rho / 3600f;
                    float brakeW = tq * 2f * MathF.PI * rps / 60f;
                    float indW = r.ImepGross * 1e5f * vd * rps / (e.Strokes == 2 ? 60f : 120f);
                    float bmep = tq * k / vd / 1e5f;
                    Console.WriteLine($"{name}\t{rps:F0}\t{(ask >= 99f ? "full" : ask.ToString("F0"))}\t{bmep:F2}\t{tq:F1}\t{r.MapKpa:F1}\t{fuelKgS * 1000f:F3}\t{r.FuelLh / (vd * 1000f):F3}\t{100f * brakeW / MathF.Max(1e-9f, fuelKgS * lhv):F1}\t{100f * indW / MathF.Max(1e-9f, fuelKgS * lhv):F1}\t{r.ImepGross:F2}\t{r.Pmep:F2}\t{r.Fmep:F2}\t{r.EvoBar:F2}\t{r.Quality:F2}\t{r.ResidualPct:F1}");
                }
            }
        }
        return 0;
    }

    /// <summary>`ledger`: the energy ledger of one cylinder-cycle at each point of the map grid (docs/ENGINE_TUNE.md
    /// stage 1). The fuel's energy (trapped fuel times heating value) is split into brake work, friction by its three
    /// parts, wall heat, the net enthalpy the exhaust carries out, the net enthalpy the intake brings in, and unburned
    /// fuel; the gas closure is what the heat released, the indicated work, the wall and the two enthalpy flows do not
    /// account for. The gross indicated work and the pumping work are printed as the parts of the brake work. Also the
    /// trapped fresh mass, its fuel, the residual, the indicated work per gram of fresh charge, MAP, spark, CA50, the
    /// burn length, and the heat scale in use as a share of the heating value. A separate mode from `grid` so the stage
    /// 3d map table keeps its columns.</summary>
    private static int Ledger(List<string> names, string rpmSpec, float seconds, float window)
    {
        Action<LabLevers> lever = l => ApplyEnv(l, null);
        Console.WriteLine("preset\trpm\tbmepAsk\tbmep\tNm\tMAPkPa\tfreshMg\tcalMg\tcalRatio\tfuelMg\tres%\tIMEPgJperG\tIMEPnetJperG\tspark\tCA50\tburn\theatScale\tscaleOfLHVpct\t"
                        + "fuelJ\theatJ\tunburnedJ\tbrakeJ\tfricConstJ\tfricSpeedJ\tfricAccJ\tgrossJ\tpumpJ\twallJ\texhJ\tintJ\tclampJ\tclosureJ\tclosurePct\tevoDUJ\tevoUJ\tivcUJ\twall\tflame");
        foreach (string name in names)
        {
            var v = Of(name);
            var e = v.Engine;
            float vd = MathF.PI * 0.25f * MathF.Pow(e.BoreMm * 1e-3f, 2) * e.StrokeMm * 1e-3f * e.Cylinders;
            float k = (e.Strokes == 2 ? 2f : 4f) * MathF.PI;
            float lhv = e.Fuel == FuelType.Diesel ? 42.5e6f : 44e6f;
            float cycleRad = e.CycleDegrees * MathF.PI / 180f;
            foreach (float rpm in Rpms(e, rpmSpec))
            {
                var (thr, nm) = Scan(v, rpm, lever);
                float full = nm[^1];
                var bench = new Bench(v, rpm, lever);
                foreach (float ask in new[] { 99f, 8f, 4f, 2f, 1f, 0f })
                {
                    float target = ask >= 99f ? full : ask * 1e5f * vd / k;
                    if (ask < 99f && target > 0.97f * full) continue;
                    float t = ask >= 99f ? 1f : ThrottleFor(thr, nm, target);
                    var (b, i, p, tq) = bench.Hold(t, seconds, window);
                    var tp = bench.Taps;
                    double ev = Math.Max(1, tp.TrappedCount);
                    double fresh = tp.FreshKg / ev, fuel = tp.FuelKg / ev;
                    float rps = bench.Engine.Rpm, bmep = tq * k / vd / 1e5f;
                    double fuelJ = fuel * lhv, heatJ = tp.HeatJ / ev;
                    double grossJ = tp.WorkGross / ev, pumpJ = tp.WorkPump / ev;
                    // With LAB_FRICTION the law's whole rubbing friction is in fricConstJ; the split is the fitted model's.
                    bool law = bench.Engine.Lab.FrictionFromParts;
                    double fConstJ = (law ? bench.Engine.FrictionTorque(rps) : e.FrictionNm) * cycleRad / e.Cylinders;
                    double fSpeedJ = law ? 0 : e.FrictionNmPerKrpm * rps * 1e-3f * cycleRad / e.Cylinders;
                    double fAccJ = bench.Engine.AccessoryTorque(rps) * cycleRad / e.Cylinders;
                    double fricJ = fConstJ + fSpeedJ + fAccJ;
                    double wallJ = tp.WallJ / ev, exhJ = (tp.HoutE - tp.HinE) / ev, intJ = (tp.HoutI - tp.HinI) / ev, clampJ = tp.ClampJ / ev;
                    double brakeJ = grossJ + pumpJ - fricJ;
                    double closureJ = heatJ - grossJ - pumpJ - wallJ - exhJ - intJ - clampJ;
                    double imepg = fresh > 0 ? grossJ / fresh / 1000.0 : 0, imepnet = fresh > 0 ? (grossJ + pumpJ) / fresh / 1000.0 : 0;
                    double spark = tp.SparkDeg / ev, burn = tp.BurnDeg / ev, ca50 = (tp.SparkDeg + 0.5175 * tp.BurnDeg) / ev;
                    float scale = bench.Engine.HeatScaleInUse;
                    Console.WriteLine($"{name}\t{rps:F0}\t{(ask >= 99f ? "full" : ask.ToString("F0"))}\t{bmep:F2}\t{tq:F1}\t{tp.Charge / Math.Max(1, tp.Samples) / 1000:F1}\t{fresh * 1e6:F1}\t{bench.Engine.ClosedCycleChargeKg * 1e6:F1}\t{bench.Engine.ClosedCycleChargeKg / Math.Max(1e-12, fresh):F3}\t{fuel * 1e6:F2}\t{100 * tp.Residual / ev:F1}\t"
                                     + $"{imepg:F0}\t{imepnet:F0}\t{spark:F1}\t{ca50:F1}\t{burn:F1}\t{scale:F2}\t{100 * heatJ / Math.Max(1e-9, fuelJ):F0}\t"
                                    + $"{fuelJ:F1}\t{heatJ:F1}\t{fuelJ - heatJ:F1}\t{brakeJ:F1}\t{fConstJ:F2}\t{fSpeedJ:F2}\t{fAccJ:F2}\t{grossJ:F1}\t{pumpJ:F1}\t{wallJ:F1}\t{exhJ:F1}\t{intJ:F1}\t{clampJ:F1}\t{closureJ:F1}\t{100 * closureJ / Math.Max(1e-9, fuelJ):F1}\t"
                                    + $"{(tp.EvoJ - tp.IvcJ) / ev:F1}\t{tp.EvoJ / ev:F1}\t{tp.IvcJ / ev:F1}\t{(bench.Engine.Lab.WallHeat ? 1 : 0)}\t{(bench.Engine.Lab.FlameLaw ? 1 : 0)}");
                }
            }
        }
        return 0;
    }



    /// <summary>`friction`: the preset's fitted friction and the law's, N m and bar of FMEP, and the law's terms one by
    /// one (docs/ENGINE_TUNE.md stage 2). The law is asked at a standard atmosphere, the pressure the EPA motored sheet
    /// is taken at; the live engine asks it at its own manifold pressure. The rows are idle, 1000, 1500, 2000, 3000,
    /// 4000, 5000 rpm and 0.95 of the redline. Tab separated, for a script.</summary>
    private static int FrictionTable(List<string> names, string rpmSpec)
    {
        Console.WriteLine("preset\trpm\tfittedNm\tfittedBar\tlawNm\tlawBar\tcrankMain\tcrankSeal\tcrankTurb\trodBearing\tskirt\tringTension\tringGas\tcamshaft\tfollower\toscHydro\toscMixed\tauxiliary");
        foreach (string name in names)
        {
            var e = Of(name).Engine;
            var p = FrictionFromParts.Parts(e);
            Console.WriteLine($"{name}\tparts\tB={e.BoreMm:F1}\tmainJournalMm={p.MainJournalMm:F1}\tmainLengthMm={p.MainLengthMm:F1}"
                            + $"\tmainBearings={p.MainBearings}\trodJournalMm={p.RodJournalMm:F1}\trodLengthMm={p.RodLengthMm:F1}"
                            + $"\trodBearings={p.RodBearings}\tvalvesTotal={p.ValvesTotal}\tmaxLiftMm={p.MaxLiftMm:F1}"
                            + $"\tcamBearings={p.CamBearings}\tvalvetrain={p.Valvetrain}");
            float vd = e.DisplacementLitres * 1e-3f;
            float toBar = (e.CycleDegrees * MathF.PI / 180f) / vd / 1e5f;   // N m -> bar of FMEP
            foreach (float rpm in Rpms(e, rpmSpec))
            {
                float fittedNm = e.FrictionNm + e.FrictionNmPerKrpm * rpm * 1e-3f;
                float lawNm = (float)FrictionFromParts.TorqueNm(e, rpm, FrictionFromParts.StandardAmbientBar);
                var t = FrictionFromParts.At(e, rpm, FrictionFromParts.StandardAmbientBar);
                Console.WriteLine($"{name}\t{rpm:F0}\t{fittedNm:F1}\t{fittedNm * toBar:F3}\t{lawNm:F1}\t{t.Total / 100:F3}"
                                + $"\t{t.CrankMain / 100:F3}\t{t.CrankSeal / 100:F3}\t{t.CrankTurbulent / 100:F3}"
                                + $"\t{t.RodBearing / 100:F3}\t{t.PistonSkirt / 100:F3}\t{t.RingTension / 100:F3}"
                                + $"\t{t.RingGasLoad / 100:F3}\t{t.Camshaft / 100:F3}\t{t.Follower / 100:F3}"
                                + $"\t{t.OscillatingHydrodynamic / 100:F3}\t{t.OscillatingMixed / 100:F3}\t{t.Auxiliary / 100:F3}");
            }
        }
        return 0;
    }

    /// <summary>A vehicle preset, or an engine preset (a mower's, a generator's) on the economy car's driveline, which the
    /// bench only uses to hold the revs.</summary>
    private static VehicleProfile Of(string name)
        => VehicleProfile.Presets.ContainsKey(name) || !EngineProfile.Presets.TryGetValue(name, out var make)
            ? VehicleProfile.ByName(name)
            : VehicleProfile.ByName("i4_economy") with { Name = name, EngineKey = name, Engine = make() };

    private static string? Arg(string[] args, string key) => args.FirstOrDefault(a => a.StartsWith(key))?[key.Length..];

    /// <summary>The RWTUV low-load state: a free rev from idle to rated, measured on the way up at each nnorm, against the
    /// engine held at the same rpm unloaded and at full load. Prints the load the rev carries (IMEP, net torque share).</summary>
    private static int RevCard(List<string> names, float[] revSeconds)
    {
        Action<LabLevers> lever = l => ApplyEnv(l, null);
        float[] nns = { 0.1f, 0.3f, 0.5f, 0.7f, 0.9f };
        Console.WriteLine("Free rev idle -> rated in neutral (the engine loaded by its own inertia), levels on the way up within 0.04 nnorm; held = dyno at that rpm. dB(A) at 1 m, whole.");
        Console.WriteLine($"{"preset",-11} {"rev s",5} {"nnorm",5} {"rpm",5} {"thr",5} {"Nm",6} {"share%",6} {"IMEPg",6} {"PMEP",6} {"revWhole",8} {"revBlk",6} {"revPipe",7} | {"heldZeroWhole",13} {"blk",5} {"pipe",5} {"zeroIMEPg",9} | {"heldFullWhole",13} {"fullNm",6}");
        foreach (string name in names)
        {
            var v = Of(name);
            float rated = EngineRating.RatedRpm(v.Engine);
            var held = new Dictionary<float, (Row Zero, Row Full)>();
            foreach (float nn in nns)
            {
                float rpm = v.Engine.IdleRpm + nn * (rated - v.Engine.IdleRpm);
                var (thr, nm) = Scan(v, rpm, lever);
                var bench = new Bench(v, rpm, lever);
                float full = nm[^1];
                var (b2, i2, p2, tq2) = bench.Hold(1f, 4f, 1.5f);
                var fullRow = Measure(name, v, rpm, "100%", 1f, tq2, bench, b2, i2, p2);
                var (b, i, p, tq) = bench.Hold(ThrottleFor(thr, nm, 0f), 4f, 1.5f);
                held[nn] = (Measure(name, v, rpm, "zero", ThrottleFor(thr, nm, 0f), tq, bench, b, i, p), fullRow);
            }
            foreach (float T in revSeconds)
            {
                var bench = new Bench(v, v.Engine.IdleRpm, lever);
                var bins = bench.Rev(T, nns, rated);
                for (int k = 0; k < bins.Count; k++)
                {
                    var (nn, rpm, thr, nm, b, i, p) = bins[k];
                    if (b.Length < 200) { Console.WriteLine($"{name,-11} {T,5:F0} {nn,5:F1} (no samples: the ramp did not reach this bin)"); continue; }
                    var r = Measure(name, v, rpm, "rev", thr, nm, bench, b, i, p, bench.lastTaps[k]);
                    var (z, f) = held[nn];
                    Console.WriteLine($"{name,-11} {T,5:F0} {nn,5:F1} {rpm,5:F0} {thr,5:F2} {nm,6:F1} {100f * nm / MathF.Max(1f, f.Nm),6:F1} {r.ImepGross,6:F2} {r.Pmep,6:F2} {r.WholeA,8:F1} {r.BlockA,6:F1} {r.PipeA,7:F1} | {z.WholeA,13:F1} {z.BlockA,5:F1} {z.PipeA,5:F1} {z.ImepGross,9:F2} | {f.WholeA,13:F1} {f.Nm,6:F1}");
                }
            }
        }
        return 0;
    }

    private static Row Measure(string name, VehicleProfile v, float rpm, string label, float thr, float nm, Bench bench, float[] b, float[] i, float[] p, EngineTaps? taps = null)
    {
        var e = v.Engine;
        var t = taps ?? bench.Taps;
        double samples = Math.Max(1, t.Samples);
        float cycles = (float)(t.Degrees / e.CycleDegrees);
        float swept = MathF.PI * 0.25f * (e.BoreMm * 1e-3f) * (e.BoreMm * 1e-3f) * (e.StrokeMm * 1e-3f);   // one cylinder, m^3
        float vd = swept * e.Cylinders;
        float perBar = 1f / MathF.Max(1e-9f, cycles * vd) / 1e5f;
        float gross = (float)t.WorkGross * perBar, pump = (float)t.WorkPump * perBar;
        // Friction as the engine charges it (the law under LAB_FRICTION): torque times the angle turned, over the cycle's swept volume.
        float fricNm = bench.Engine.FrictionTorque(rpm) + bench.Engine.AccessoryTorque(rpm);
        float fmep = fricNm * (e.CycleDegrees * MathF.PI / 180f) / vd / 1e5f;
        double ev = t.Samples == 0 ? 0 : t.TrappedCount;
        float eventsPerSec = e.Cylinders * rpm / (e.Strokes == 2 ? 60f : 120f);
        float fuelKgS = ev > 0 ? (float)(t.FuelKg / ev) * eventsPerSec : 0f;
        float fuelLh = fuelKgS * 3600f / (e.Fuel == FuelType.Diesel ? 0.83f : 0.74f);
        var wholeSig = new float[b.Length];
        for (int k = 0; k < b.Length; k++) wholeSig[k] = b[k] + i[k] + p[k];
        float L(float[] x, bool a) => Db(a ? StruckThings.AWeighted(x, Sr) : x);
        return new Row(name, bench.Engine.Rpm, label, thr, nm, (float)(t.Charge / samples) / 1000f, (float)(t.Pedal / samples), (float)(t.PlateAir / samples),
            ev > 0 ? (float)(t.Trapped / ev) * 1e6f : 0f, ev > 0 ? (float)(t.Residual / ev) * 100f : 0f, ev > 0 ? (float)(t.Quality / ev) : 0f,
            gross, pump, fmep, gross + pump - fmep,
            t.EvoCount > 0 ? (float)(t.EvoBar / t.EvoCount) : 0f, t.PeakCount > 0 ? (float)(t.PeakBar / t.PeakCount) : 0f, t.PeakCount > 0 ? (float)(t.PeakRise / t.PeakCount) : 0f, fuelLh,
            L(b, true), L(i, true), L(p, true), L(wholeSig, true), L(b, false), L(i, false), L(p, false), L(wholeSig, false),
            bench.Engine.Lab.PistonSlap ? L(bench.LastSlap, true) : 0f, bench.Engine.Lab.PistonSlap ? L(bench.LastSlap, false) : 0f,
            t.Degrees > 0 ? (float)(t.SlapHits / (t.Degrees / e.CycleDegrees) / e.Cylinders) : 0f, t.SlapHits > 0 ? (float)(t.SlapV / t.SlapHits) : 0f, (float)t.SlapVMax);
    }

    private static float Db(float[] x)
    {
        double ms = 0;
        foreach (float s in x) ms += s * (double)s;
        return (float)(10 * Math.Log10(Math.Max(ms / Math.Max(1, x.Length), 1e-20) / 4e-10));
    }
}
