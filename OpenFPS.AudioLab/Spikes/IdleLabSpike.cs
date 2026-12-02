using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// `--idle-lab [preset ...] ledger|watch [sec=] [win=] [step=]`: the engine idling freely, as a car does, with no dyno
/// holding its speed. `ledger` prints the stage-1 energy split per cylinder-cycle over the last `win` seconds; `watch`
/// prints speed, manifold pressure, idle air and burn state at `step` seconds, fine enough to see a hunt.
/// Levers come from the environment through <see cref="LoadSweepSpike.ApplyEnv"/>, as every engine instrument reads them.
/// </summary>
public static class IdleLabSpike
{
    private const int Sr = 44100;

    public static int Run(string[] args)
    {
        float seconds = 10f, window = 4f, step = 0.02f;
        var names = new List<string>();
        foreach (var arg in args)
        {
            if (arg.StartsWith("--")) continue;
            int eq = arg.IndexOf('=');
            if (eq > 0)
            {
                string k = arg[..eq], v = arg[(eq + 1)..];
                if (k == "sec") seconds = float.Parse(v);
                else if (k == "win") window = float.Parse(v);
                else if (k == "step") step = float.Parse(v);
            }
            else if (VehicleProfile.Presets.ContainsKey(arg)) names.Add(arg);
        }
        if (names.Count == 0) names.Add("i4_economy");
        bool watch = args.Contains("watch");
        if (watch)
            Console.WriteLine("t\trpm\tMAPkPa\tidleAir\tthr\tNm\tdil%\tq\tsparkBTDC\tburnDeg\tCA50deg");
        else
            Console.WriteLine("preset\trpm\tMAPkPa\tfreshMg\tres%\tfuelJ\theatJ\tgrossJ\tpumpJ\twallJ\texhJ\tintJ\tclampJ\tclosureJ\tclosurePct\tfricJ\taccJ\tbrakeJ\tmisf%");
        foreach (string name in names)
        {
            var v = VehicleProfile.ByName(name);
            var taps = new EngineTaps();
            var engine = new EngineSynth(v.Engine, Sr, 7) { Lab = new() { Taps = taps } };
            LoadSweepSpike.ApplyEnv(engine.Lab, v);
            engine.Lab = engine.Lab;   // the setter is what switches wall and gas-exchange heat on
            var dl = new Driveline(v);
            var driver = new Driver(dl, engine);
            float dt = 1f / Sr, t = 0f, from = 2f + seconds - window;
            var orders = new[] { new DriveOrder(DriverAction.Cranking, 0.6f), new DriveOrder(DriverAction.Idling, seconds) };
            float nextWatch = 0f;
            foreach (var order in orders)
            {
                int len = (int)(order.Seconds * Sr);
                float phase = 0f;
                for (int i = 0; i < len; i++, phase += dt, t += dt)
                {
                    if (!watch && t < from) taps.Clear();
                    driver.Apply(order, phase, dt);
                    dl.Step(engine, dt);
                    if (watch && t >= nextWatch)
                    {
                        nextWatch += step;
                        double n = Math.Max(1, taps.TrappedCount);
                        float spark = (float)(taps.SparkDeg / n), burn = (float)(taps.BurnDeg / n);
                        Console.WriteLine($"{t:F2}\t{engine.Rpm:F0}\t{engine.ManifoldBar * 101.325f:F1}\t{engine.IdleAir:F5}\t{engine.Throttle:F2}\t{engine.Torque:F1}\t{100 * engine.LastDilution:F1}\t{engine.LastBurnQuality:F2}\t{spark:F1}\t{burn:F0}\t{spark + 0.517f * burn:F1}");
                        taps.Clear();
                    }
                }
            }
            if (!watch)
            {
                var tp = taps;
                var e = v.Engine;
                double ev = Math.Max(1, tp.TrappedCount);
                double fuel = tp.FuelKg / ev, fresh = tp.FreshKg / ev;
                double lhv = e.Fuel == FuelType.Diesel ? 42.5e6 : 44e6;
                double fuelJ = fuel * lhv, heatJ = tp.HeatJ / ev, grossJ = tp.WorkGross / ev, pumpJ = tp.WorkPump / ev;
                double wallJ = tp.WallJ / ev, exhJ = (tp.HoutE - tp.HinE) / ev, intJ = (tp.HoutI - tp.HinI) / ev, clampJ = tp.ClampJ / ev, ringJ = tp.RingJ / ev;
                double closureJ = heatJ - grossJ - pumpJ - wallJ - exhJ - intJ - clampJ - ringJ;
                float cycleRad = e.CycleDegrees * MathF.PI / 180f;
                double fricJ = engine.FrictionTorque(engine.Rpm) * cycleRad / e.Cylinders;
                double accJ = engine.AccessoryTorque(engine.Rpm) * cycleRad / e.Cylinders;
                double brakeJ = grossJ + pumpJ - fricJ - accJ;
                Console.WriteLine($"{name}\t{engine.Rpm:F0}\t{engine.ManifoldBar * 101.325f:F1}\t{fresh * 1e6:F1}\t{100 * tp.Residual / ev:F1}\t{fuelJ:F1}\t{heatJ:F1}\t{grossJ:F1}\t{pumpJ:F1}\t{wallJ:F1}\t{exhJ:F1}\t{intJ:F1}\t{clampJ:F1}\t{closureJ:F1}\t{100 * closureJ / Math.Max(1e-9, fuelJ):F1}\t{fricJ:F1}\t{accJ:F1}\t{brakeJ:F1}\t{100 * tp.Misfires / ev:F1}");
            }
        }
        return 0;
    }
}
