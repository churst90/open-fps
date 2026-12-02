using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

// --overrun-render [preset ...] [out=dir]: docs/EXHAUST_CARDS.md, "Overrun". Each preset driven through three
// coasts, once with the BurnHeatsPipe lever alone (the state heard on 2026-11-28) and once with it and FuelCut, the car's exhaust, intake and tyres summed at the
// bench's own scale (the off render's pascals per unit, so the pair is level for level). One WAV each, the coast
// with a second of the speed before it, and the rms, peak and band shares of the coast segment printed.
public static class OverrunRenderSpike
{
    private const int Sr = VehicleSynth.SampleRate;

    private sealed record Scenario(string Name, float Kmh, float HoldSeconds, float CoastSeconds);

    private static readonly Scenario[] Scenarios =
    {
        new("lift-off-80", 80f, 1.5f, 5f),
        new("long-coast-100", 100f, 0.5f, 12f),
        new("engine-brake-50", 50f, 2f, 7f),
        // A long coast that runs on down to idle, so the fuel's return is heard.
        new("coast-to-idle-60", 60f, 1f, 45f),
    };

    public static int Run(string[] args)
    {
        string dir = args.FirstOrDefault(a => a.StartsWith("out="))?[4..] ?? "overrun-renders";
        Directory.CreateDirectory(dir);
        // scenario= keeps one scenario and tag= goes on the file names; LAB_ACCESSORIES=1 adds the alternator to both variants
        // (docs/EXHAUST_CARDS.md, The idle's body), so a pair can differ in that lever alone.
        string only = args.FirstOrDefault(a => a.StartsWith("scenario="))?[9..] ?? "";
        string tag = args.FirstOrDefault(a => a.StartsWith("tag="))?[4..] ?? "";
        bool accessories = System.Environment.GetEnvironmentVariable("LAB_ACCESSORIES") != "0";
        var names = args.Where(a => VehicleProfile.Presets.ContainsKey(a)).ToList();
        if (names.Count == 0) names.AddRange(new[] { "i4_economy", "v6", "pickup_v8", "sportbike" });
        AcousticRegistry.Initialize();
        Console.WriteLine("preset       scenario          variant    coast rms dBFS  peak dBFS  clip   share <250 Hz / 250-2k / >2k  (coast segment)");
        foreach (string name in names)
        {
            var v = VehicleProfile.ByName(name);
            foreach (var sc in Scenarios)
            {
                if (only.Length > 0 && sc.Name != only) continue;
                var orders = Orders(v, sc, out int coastOrder);
                // Both renders first: one scale for the pair, the bench's own unless that would clip either one, in
                // which case both come down by the same amount (the level between them stays what the engine made).
                var pair = new List<VehicleRender>();
                foreach (bool on in new[] { false, true })  // false: BurnHeatsPipe alone; true: plus FuelCut
                {
                    var overrunLab = new LabLevers { BurnHeatsPipe = true, FuelCut = on, Accessories = accessories, GasExchangeHeat = CarFrontSpike.LabOn("LAB_GASHEAT"), SparkReserve = System.Environment.GetEnvironmentVariable("LAB_SPARK") != "0", };
                    LoadSweepSpike.ApplyChain(overrunLab, v);
                    pair.Add(VehicleSynth.Render(v, orders, seed: 11, lab: overrunLab));
                }
                var off = pair[0];
                float pairPeak = 0f;
                foreach (var q in pair)
                {
                    float qs = q.PascalsPerUnit / off.PascalsPerUnit;
                    for (int i = 0; i < q.Exhaust.Length; i++) pairPeak = MathF.Max(pairPeak, MathF.Abs((q.Exhaust[i] + q.Intake[i] + q.Tyres[i]) * qs));
                }
                float pairGain = pairPeak > 0.89f ? 0.89f / pairPeak : 1f;
                if (pairGain < 1f) Console.WriteLine($"             (pair scaled by {20 * MathF.Log10(pairGain):F1} dB so neither clips)");
                foreach (bool on in new[] { false, true })
                {
                    var r = pair[on ? 1 : 0];
                    float scale = r.PascalsPerUnit / off.PascalsPerUnit * pairGain;
                    var mix = new float[r.Exhaust.Length];
                    for (int i = 0; i < mix.Length; i++) mix[i] = (r.Exhaust[i] + r.Intake[i] + r.Tyres[i]) * scale;
                    int from = r.OrderStart[coastOrder], to = mix.Length;
                    int listenFrom = Math.Max(0, from - Sr);
                    double sum = 0; float peak = 0f, whole = 0f;
                    for (int i = from; i < to; i++) { sum += (double)mix[i] * mix[i]; peak = MathF.Max(peak, MathF.Abs(mix[i])); }
                    foreach (float x in mix) whole = MathF.Max(whole, MathF.Abs(x));
                    var (lo, mid, hi) = Shares(mix, from, to);
                    float rms = MathF.Sqrt((float)(sum / Math.Max(1, to - from)));
                    Console.WriteLine($"{name,-12} {sc.Name,-17} {(on ? "burn+cut" : "burn only")}   {20 * MathF.Log10(MathF.Max(1e-9f, rms)),8:F1}   {20 * MathF.Log10(MathF.Max(1e-9f, peak)),8:F1}   {(whole < 1f ? "none" : "CLIPS")}   {lo:P0} / {mid:P0} / {hi:P0}");
                    // rpm through the coast: the lowest after the first second, and when it first came under idle.
                    float idle = v.Engine.IdleRpm, minRpm = float.MaxValue; int under = -1;
                    for (int i = from + Sr; i < to; i++)
                    {
                        if (r.Rpm[i] < 50f) continue;
                        minRpm = MathF.Min(minRpm, r.Rpm[i]);
                        if (under < 0 && r.Rpm[i] < 0.95f * idle) under = i;
                    }
                    Console.WriteLine($"             rpm at coast start {r.Rpm[from]:F0}, lowest after 1 s {minRpm:F0} (idle {idle:F0}), first under 95% idle: {(under < 0 ? "never" : $"{(under - from) / (float)Sr:F1} s")}");
                    var slice = new float[to - listenFrom];
                    Array.Copy(mix, listenFrom, slice, 0, slice.Length);
                    File.WriteAllBytes(Path.Combine(dir, $"{name}-{sc.Name}-{(on ? "burncut" : "burn")}{tag}.wav"), VehicleSynth.ToWav16(slice));
                }
            }
        }
        return 0;
    }

    private static List<DriveOrder> Orders(VehicleProfile v, Scenario sc, out int coastOrder)
    {
        float target = sc.Kmh / 3.6f;
        // Seconds to reach the speed, found on a scratch engine so the coast starts where the speed is reached.
        float approach = 60f;
        {
            var cal = new Driveline(v);
            var eng = new EngineSynth(v.Engine, Sr, 11);
            var drv = new Driver(cal, eng);
            float dt = 1f / Sr;
            foreach (var o in new[] { new DriveOrder(DriverAction.Cranking, 0.6f), new DriveOrder(DriverAction.Idling, 1.5f) })
                for (int i = 0, n = (int)(o.Seconds * Sr); i < n; i++) { drv.Apply(o, i * dt, dt); cal.Step(eng, dt); }
            var acc = new DriveOrder(DriverAction.Accelerating, 60f, target);
            float t = 0f;
            for (int i = 0, n = (int)(acc.Seconds * Sr); i < n; i++, t += dt)
            {
                drv.Apply(acc, i * dt, dt);
                cal.Step(eng, dt);
                if (cal.Speed >= target) { approach = t + dt; break; }
            }
        }
        var orders = new List<DriveOrder>
        {
            new(DriverAction.Cranking, 0.6f),
            new(DriverAction.Idling, 1.5f),
            new(DriverAction.Accelerating, approach, target),
            new(DriverAction.Cruising, sc.HoldSeconds, target),
            new(DriverAction.Coasting, sc.CoastSeconds),
        };
        coastOrder = 4;
        return orders;
    }

    private static (float Low, float Mid, float High) Shares(float[] x, int from, int to)
    {
        int n = 1 << 15;
        if (to - from < n) return (0, 0, 0);
        var c = new System.Numerics.Complex[n];
        for (int i = 0; i < n; i++) c[i] = x[to - n + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n));
        Spectrum.Fft(c);
        double lo = 0, mid = 0, hi = 0;
        for (int k = 1; k < n / 2; k++)
        {
            double f = (double)k * Sr / n, e = c[k].Real * c[k].Real + c[k].Imaginary * c[k].Imaginary;
            if (f < 250) lo += e; else if (f < 2000) mid += e; else hi += e;
        }
        double all = lo + mid + hi;
        return ((float)(lo / all), (float)(mid / all), (float)(hi / all));
    }
}
