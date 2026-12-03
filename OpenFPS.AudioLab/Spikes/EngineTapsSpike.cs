using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

// --engine-taps <preset ...> [rpm=] [thrs=0.06,0.25,0.5,1] [sec=10] [last=2]: stage 2 of docs/SOUND_FROM_PHYSICS.md.
// The engine held at one rpm on the dyno (a viscous brake, so the throttle decides the load), at each throttle in
// turn, with LabLevers.Taps on: what the exhaust network carries at each stage from the valves to the open end, the
// intake before and after its airbox, and each mechanism of the block. Levels are mean-square over the last
// seconds, dB re 20 micropascals, and the exhaust stages before the open end are waves in the pipe, not pressure at a
// metre. It changes no sound; it only reads.
public static class EngineTapsSpike
{
    private const int Sr = 44100;

    public static int Run(string[] args)
    {
        float rpm = 0f, seconds = 10f, last = 2f;
        float[] thrs = { 0.06f, 0.25f, 0.5f, 1f };
        var names = new List<string>();
        foreach (var arg in args)
        {
            if (arg.StartsWith("--")) continue;
            int eq = arg.IndexOf('=');
            if (eq > 0)
            {
                string k = arg[..eq], val = arg[(eq + 1)..];
                if (k == "rpm") rpm = float.Parse(val);
                else if (k == "sec") seconds = float.Parse(val);
                else if (k == "last") last = float.Parse(val);
                else if (k == "thrs") thrs = val.Split(',').Select(float.Parse).ToArray();
            }
            else if (VehicleProfile.Presets.ContainsKey(arg)) names.Add(arg);
        }
        if (names.Count == 0) names.Add("i4_economy");

        Console.WriteLine("dB re 20 uPa; exhaust stages before 'open end' are waves in the pipe, 'exh1m' is the radiated pressure at 1 m (free field, unweighted).");
        Console.WriteLine($"{"preset",-14} {"rpm",5} {"thr",5} {"Nm",6} {"MAP",5} {"load",5}  {"port",6} {"merge",6} {"preM",6} {"postM",6} {"direct",6} {"jet",6} {"shell",6} {"exh1m",6}  {"inRaw",6} {"intake",6}  {"knock",6} {"thud",6} {"valve",6} {"whine",6} {"block",6}");
        foreach (string name in names)
        {
            var v = VehicleProfile.ByName(name);
            float target = rpm > 0 ? rpm : v.Engine.RedlineRpm * 0.3f;
            foreach (float thr in thrs)
            {
                var taps = new EngineTaps();
                var lab = new LabLevers { Taps = taps };
                LoadSweepSpike.ApplyEnv(lab, v);
                var engine = new EngineSynth(v.Engine, Sr, 7) { Lab = lab };
                var dl = new Driveline(v);
                var driver = new Driver(dl, engine);
                var orders = new List<DriveOrder>
                {
                    new(DriverAction.Cranking, 0.5f), new(DriverAction.Idling, 1.5f), new(DriverAction.Holding, seconds, target, thr),
                };
                float dt = 1f / Sr;
                double tq = 0, ex = 0, rpmAcc = 0; long n = 0;
                float t = 0f, from = 2f + seconds - last;
                foreach (var order in orders)
                {
                    int len = (int)(order.Seconds * Sr);
                    float phase = 0f;
                    for (int i = 0; i < len; i++, phase += dt, t += dt)
                    {
                        if (t < from) taps.Clear();
                        driver.Apply(order, phase, dt);
                        dl.Step(engine, dt);
                        if (t >= from) { tq += engine.Torque; ex += (double)engine.Exhaust * engine.Exhaust; rpmAcc += engine.Rpm; n++; }
                    }
                }
                double c = Math.Max(1, taps.Samples);
                string D(double s) => taps.Db(s).ToString("F1").PadLeft(6);
                Console.WriteLine($"{name,-14} {rpmAcc / n,5:F0} {thr,5:F2} {tq / n,6:F0} {taps.Charge / c / 1e5,5:F2} {taps.Load / c,5:F2}  "
                                + $"{D(taps.Port)} {D(taps.Merge)} {D(taps.BeforeMuffler)} {D(taps.AfterMuffler)} {D(taps.Direct)} {D(taps.Jet)} {D(taps.Shell)} "
                                + $"{(10 * Math.Log10(Math.Max(1e-30, ex / n) / 4e-10)),6:F1}  {D(taps.IntakeRaw)} {D(taps.Intake)}  "
                                + $"{D(taps.Knock)} {D(taps.Thud)} {D(taps.Valves)} {D(taps.Whine)} {D(taps.Block)}");
            }
        }
        return 0;
    }
}
