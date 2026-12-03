using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

// --engine-taps <preset ...> [rpm=] [thrs=0.06,0.25,0.5,1] [sec=10] [last=2] [bands]: stage 2 of docs/SOUND_FROM_PHYSICS.md.
// The engine held at one rpm on the dyno (a viscous brake, so the throttle decides the load), at each throttle in
// turn, with LabLevers.Taps on: what the exhaust network carries at each stage from the valves to the open end, the
// intake before and after its airbox, and each mechanism of the block. Levels are mean-square over the last
// seconds, dB re 20 micropascals, and the exhaust stages before the open end are waves in the pipe, not pressure at a
// metre. `bands` adds the wave after the muffler and the open end's radiation by octave, at the mixer's rate, to show
// which bands carry a change of load out of the pipe. It changes no sound; it only reads.
public static class EngineTapsSpike
{
    public static int Run(string[] args)
    {
        bool bands = args.Contains("bands");
        int Sr = bands ? OpenFPS.Audio.Fmod.MixerQuality.DefaultRate : 44100;
        var banded = new List<string>();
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
                if (bands) taps.Trace = Enumerable.Range(0, 5).Select(_ => new List<float>()).ToArray();
                if (bands) taps.FirstPort = Enumerable.Range(0, 3).Select(_ => new List<float>()).ToArray();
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
                        if (t < from) { taps.Clear(); if (taps.Trace != null) foreach (var l in taps.Trace) l.Clear(); if (taps.FirstPort != null) foreach (var l in taps.FirstPort) l.Clear(); taps.PortCapped = taps.PortOpen = 0; }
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
                if (taps.Trace != null)
                    banded.Add($"{name,-14} {thr,5:F2} EVO {taps.EvoBar / Math.Max(1, taps.EvoCount):F2} bar, {taps.EvoTemp / Math.Max(1, taps.EvoCount):F0} K;"
                             + $" fresh {taps.FreshKg / Math.Max(1, taps.TrappedCount) * 1e6:F0} mg, exhaust back in {taps.ExhaustRevertKg / Math.Max(1, taps.TrappedCount) * 1e6:F0} mg a cycle;"
                             + $" residual {100.0 * taps.Residual / Math.Max(1, taps.TrappedCount):F1} %; intake back {taps.IntakeRevertKg / Math.Max(1, taps.TrappedCount) * 1e6:F0} mg; misfires {100.0 * taps.Misfires / Math.Max(1, taps.TrappedCount):F1} %");
                if (taps.Trace != null)
                {
                    var port = taps.Trace[0].ToArray();
                    var sorted = port.OrderBy(x => x).ToArray();
                    double mean = port.Average();
                    if (taps.FirstPort is { } fp && fp[0].Count > 0)
                        banded.Add($"{name,-14} {thr,5:F2} first port while open: {fp[0].Max() / 1e5:F3} to {fp[0].Min() / 1e5:F3} bar, flow {fp[1].Max() * 1e3:F0} out to {fp[1].Min() * 1e3:F0} g/s,"
                                 + $" cylinder {fp[2].Max() / 1e5:F2} to {fp[2].Min() / 1e5:F2} bar; flow at the cap {100 * taps.PortCapped / Math.Max(1, taps.PortOpen):F1} % of open samples");
                    banded.Add($"{name,-14} {thr,5:F2} port pressure, all valves summed: mean {mean / 1e5:F3} bar, 1st {(sorted[sorted.Length / 100] - mean) / 1e5:F3},"
                             + $" 99th {(sorted[sorted.Length * 99 / 100] - mean) / 1e5:F3}, min {(sorted[0] - mean) / 1e5:F3}, max {(sorted[^1] - mean) / 1e5:F3} bar about the mean");
                }
                if (taps.Trace != null)
                    foreach (var (stage, k) in new[] { ("port", 0), ("preM", 1), ("postM", 2), ("direct", 3) })
                    {
                        var (hz, flat, _) = IdleCardMeasure.OctaveLevels(taps.Trace[k].ToArray());
                        if (banded.Count == 0) banded.Add($"{"preset",-14} {"thr",5} {"stage",-6} " + string.Join(" ", hz.Select(h => $"{h,6}")));
                        banded.Add($"{name,-14} {thr,5:F2} {stage,-6} " + string.Join(" ", flat.Select(d => $"{d,6:F1}")));
                    }
            }
        }
        if (banded.Count > 0)
        {
            Console.WriteLine("\nBy octave, dB re 20 uPa (port the valves summed, preM and postM waves either side of the muffler, direct the open end's radiation at 1 m):");
            foreach (var line in banded) Console.WriteLine(line);
        }
        return 0;
    }
}
