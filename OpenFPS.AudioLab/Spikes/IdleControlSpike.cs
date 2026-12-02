using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;
using OpenFPS.Physics;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// `--idle-control [preset ...] [sec=] [win=] [step=] [ac=Nm] [fan=Nm] [ext=Nm] [gear] [watch]`: a free idle measured
/// for the controller report (docs/ENGINE_TUNE.md stage 5c). A steady run prints the mean, the band, the cycle-to-cycle
/// spread, the manifold pressure, the idle air, the spark the charges actually got, the residual and the misfire rate;
/// with a load the run prints the dip and the time back into 25 and 50 rpm of the speed it held before the step. The
/// gear step is the driveline's own rolling resistance at idle speed in first, reflected to the crank, so it is the load
/// the Driveline would put on the engine at that speed. Levers, including LAB_IDLECTL, come through ApplyEnv.
/// </summary>
public static class IdleControlSpike
{
    private const int Sr = 44100;

    public static int Run(string[] args)
    {
        float seconds = 20f, window = 10f, stepAt = float.NaN, ac = 0f, fan = 0f, ext = 0f, acFrac = 0f;
        bool gear = args.Contains("gear"), watch = args.Contains("watch");
        var names = new List<string>();
        foreach (var arg in args)
        {
            if (arg.StartsWith("--")) continue;
            int eq = arg.IndexOf('=');
            if (eq > 0)
            {
                string k = arg[..eq], v = arg[(eq + 1)..];
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                if (k == "sec") seconds = float.Parse(v, ci);
                else if (k == "win") window = float.Parse(v, ci);
                else if (k == "step") stepAt = float.Parse(v, ci);
                else if (k == "ac") ac = float.Parse(v, ci);
                else if (k == "fan") fan = float.Parse(v, ci);
                else if (k == "ext") ext = float.Parse(v, ci);
                else if (k == "acfrac") acFrac = float.Parse(v, ci);
            }
            else if (VehicleProfile.Presets.ContainsKey(arg)) names.Add(arg);
        }
        if (names.Count == 0) names = new() { "i4_economy", "i4_midsize", "v6", "i6", "v8_mild", "pickup_v8", "boxer4" };
        bool loadStep = ac > 0f || acFrac > 0f || fan > 0f || ext > 0f || gear;
        if (float.IsNaN(stepAt)) stepAt = loadStep ? MathF.Max(2f, seconds * 0.5f) : 0f;

        Console.WriteLine(loadStep
            ? "idle controller, load step: base speed, dip, time back into 25 and 50 rpm, then the settled speed"
            : "idle controller, steady: mean speed, band, cycle-to-cycle spread, manifold, idle air, spark, residual, misfires");
        foreach (string name in names)
        {
            var v = VehicleProfile.ByName(name);
            var taps = new EngineTaps();
            var engine = new EngineSynth(v.Engine, Sr, 7) { Lab = new() { Taps = taps } };
            LoadSweepSpike.ApplyEnv(engine.Lab, v);
            engine.Lab = engine.Lab;
            if (acFrac > 0f) ac = acFrac * (engine.FrictionTorque(v.Engine.IdleRpm) + engine.AccessoryTorque(v.Engine.IdleRpm));
            var dl = new Driveline(v);
            var driver = new Driver(dl, engine);
            float dt = 1f / Sr, t = 0f;
            var orders = new[] { new DriveOrder(DriverAction.Cranking, 0.6f), new DriveOrder(DriverAction.Idling, seconds) };
            var before = new List<Sample>();
            var after = new List<Sample>();
            bool applied = false;
            float gearNm = 0f;
            if (gear)
            {
                // The driveline's rolling resistance at the speed idle in first would make, reflected through the ratio.
                float i = v.Gearbox.Ratios[0] * v.Gearbox.FinalDrive;
                float omega = v.Engine.IdleRpm * 2f * MathF.PI / 60f;
                float speed = omega * v.Gearbox.WheelRadiusMetres / i;
                float roll = RoadLoad.Rolling(v.RollingResistance, v.MassKg, Earth.StandardGravity);
                gearNm = speed > 0.05f ? roll * v.Gearbox.WheelRadiusMetres / i : 0f;
            }
            float nextWatch = 0f, lastSpark = float.NaN;
            float beforeFrom = stepAt > 0f ? MathF.Max(0.6f, stepAt - 2f) : 0.6f + seconds - window;
            foreach (var order in orders)
            {
                int len = (int)(order.Seconds * Sr);
                float phase = 0f;
                for (int i = 0; i < len; i++, phase += dt, t += dt)
                {
                    bool stepNow = t >= stepAt;
                    if (stepNow && !applied)
                    {
                        engine.AirConditionerLoadTorque = ac;
                        engine.FanLoadTorque = fan;
                        engine.ExternalLoadTorque = ext + gearNm;
                        applied = true;
                    }
                    driver.Apply(order, phase, dt);
                    dl.Step(engine, dt);
                    if (t < 0.6f) { taps.Clear(); continue; }
                    float spark = taps.TrappedCount > 0 ? (float)(taps.SparkDeg / taps.TrappedCount) : lastSpark;
                    if (!float.IsNaN(spark)) lastSpark = spark;
                    var s = new Sample(t, engine.Rpm, engine.IdleRpmSlow, engine.ManifoldBar * 101.325f, engine.IdleAir, spark,
                        engine.LastDilution, (int)taps.Misfires);
                    if (loadStep && t >= stepAt) after.Add(s);
                    else if (loadStep && t >= beforeFrom && t < stepAt) before.Add(s);
                    else if (!loadStep && t >= beforeFrom) before.Add(s);
                    if (watch && t >= nextWatch)
                    {
                        nextWatch += 0.25f;
                        Console.WriteLine($"{name}\t{t:F2}\t{engine.Rpm:F0}\t{engine.ManifoldBar * 101.325f:F1}\t{engine.IdleAir:F5}\t{engine.IdleSparkTrimDegrees:+0.0;-0.0}\t{spark:F1}\t{100 * engine.LastDilution:F0}");
                    }
                    taps.Clear();
                }
            }
            if (watch) continue;
            if (loadStep)
            {
                if (before.Count < 4) { Console.WriteLine($"{name}\ttoo short"); continue; }
                var baseRpm = Mean(before.Select(x => x.Slow));
                int dipAt = after.Count == 0 ? 0 : Enumerable.Range(0, after.Count).MinBy(i => after[i].Slow);
                int i25 = Settled(after, baseRpm, 25f, dipAt), i50 = Settled(after, baseRpm, 50f, dipAt);
                float settled = after.Count == 0 ? float.NaN : (float)Mean(after.Skip(after.Count / 2).Select(x => x.Slow));
                Console.WriteLine($"{name}\tbase {baseRpm:F0}\tdip {after[dipAt].Slow:F0}\tt25 {(i25 < 0 ? -1f : after[i25].T):F2}\tt50 {(i50 < 0 ? -1f : after[i50].T):F2}\tsettled {settled:F0}\tair {Mean(after.Select(x => x.Air)):F5} ({after.Min(x => x.Air):F5}..{after.Max(x => x.Air):F5})\tspark {Mean(after.Select(x => x.Spark)):F1} ({after.Min(x => x.Spark):F1}..{after.Max(x => x.Spark):F1})");
            }
            else
            {
                if (before.Count < 4) { Console.WriteLine($"{name}\ttoo short"); continue; }
                var rpm = before.Select(x => x.Rpm).ToArray();
                double mean = Mean(rpm), sd = Math.Sqrt(rpm.Sum(x => (x - mean) * (x - mean)) / rpm.Length);
                var p = engine.IdleControlPlantInfo;
                Console.WriteLine($"{name}\trpm {mean:F0} ({rpm.Min():F0}..{rpm.Max():F0})\tcov {100 * sd / mean:F2}%\tslow {Mean(before.Select(x => x.Slow)):F0}\tMAP {Mean(before.Select(x => x.Map)):F1}\tair {Mean(before.Select(x => x.Air)):F5} ({before.Min(x => x.Air):F5}..{before.Max(x => x.Air):F5})\tspark {Mean(before.Select(x => x.Spark)):F1} ({before.Min(x => x.Spark):F1}..{before.Max(x => x.Spark):F1})\tdil {100 * Mean(before.Select(x => x.Dil)):F0}%\tmisf {1000.0 * before.Sum(x => (double)x.Misfires) / Math.Max(1, before.Count):F1}\tplant {(p is null ? "none" : $"J {p.Value.InertiaKgM2:F2} tau {p.Value.TauFillSeconds:F2} Kt {p.Value.TorquePerKg:F0} Ks {p.Value.SparkNmPerDeg:F2} MBT {p.Value.MbtBtdc:F0} base {p.Value.ReserveBtdc:F0}")}");
            }
        }
        return 0;
    }

    private readonly record struct Sample(float T, float Rpm, float Slow, float Map, float Air, float Spark, float Dil, int Misfires);

    private static double Mean(IEnumerable<float> x) { double s = 0; int n = 0; foreach (var v in x) { s += v; n++; } return n == 0 ? 0 : s / n; }

    /// <summary>The first sample after which the speed has stayed inside the band for a quarter second.</summary>
    private static int Settled(List<Sample> after, double baseRpm, float band, int from)
    {
        int held = (int)(0.25f * Sr), run = 0;
        for (int i = Math.Max(0, from); i < after.Count; i++)
        {
            run = MathF.Abs(after[i].Slow - (float)baseRpm) <= band ? run + 1 : 0;
            if (run >= held) return i - held + 1;
        }
        return -1;
    }
}
