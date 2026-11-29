using System.Numerics;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

// --overrun-trace <preset ...> [rpm=3600] [thr=0,1] [sec=5] [win=1]: docs/EXHAUST_CARDS.md, "Overrun". The engine held at
// one rpm on the dyno at each throttle; the exhaust network's stages as they pass (port sum, before and after the
// muffler, the open end's direct radiation, the jet), each as rms, extremes and octave bands, in pascals (dB re 20 uPa)
// in the pipe, not at a metre. It reads only: it is for telling which stage a state differs at.
public static class OverrunTraceSpike
{
    private const int Sr = 44100;
    private static readonly float[] Centres = { 31.5f, 63f, 125f, 250f, 500f, 1000f, 2000f, 4000f, 8000f };
    private static readonly string[] StageNames = { "port", "preM", "postM", "direct", "jet" };

    public static int Run(string[] args)
    {
        float rpm = 3600f, seconds = 5f, window = 1f;
        float[] thrs = { 0f, 1f };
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
                else if (k == "win") window = float.Parse(val);
                else if (k == "thr") thrs = val.Split(',').Select(float.Parse).ToArray();
            }
            else if (VehicleProfile.Presets.ContainsKey(arg)) names.Add(arg);
        }
        if (names.Count == 0) names.Add("i4_economy");
        Console.WriteLine("Stages in the pipe (not at a metre), dB re 20 uPa: rms, then the extremes in kPa, then octave bands 31.5 Hz to 8 kHz.");
        foreach (string name in names)
        {
            var v = VehicleProfile.ByName(name);
            foreach (float thr in thrs)
            {
                var taps = new EngineTaps { Trace = Enumerable.Range(0, 5).Select(_ => new List<float>()).ToArray() };
                var lab = new LabLevers { Taps = taps };
                LoadSweepSpike.ApplyEnv(lab, null);
                var engine = new EngineSynth(v.Engine, Sr, 7) { Lab = lab };
                var dl = new Driveline(v);
                var driver = new Driver(dl, engine);
                float dt = 1f / Sr;
                foreach (var order in new[] { new DriveOrder(DriverAction.Cranking, 0.5f), new DriveOrder(DriverAction.Idling, 1.5f), new DriveOrder(DriverAction.Holding, seconds, rpm, thr) })
                {
                    int len = (int)(order.Seconds * Sr);
                    float phase = 0f;
                    int from = (int)((seconds - window) * Sr);
                    for (int k = 0; k < len; k++, phase += dt)
                    {
                        if (order.Action == DriverAction.Holding && k == from) foreach (var t in taps.Trace!) t.Clear();
                        driver.Apply(order, phase, dt);
                        dl.Step(engine, dt);
                    }
                }
                Console.WriteLine($"{name} {engine.Rpm:F0} rpm thr {thr:F2}");
                for (int s = 0; s < 5; s++)
                {
                    var x = taps.Trace![s].ToArray();
                    double ms = 0; float lo = 0, hi = 0;
                    foreach (float f in x) { ms += f * (double)f; lo = Math.Min(lo, f); hi = Math.Max(hi, f); }
                    ms /= Math.Max(1, x.Length);
                    Console.WriteLine($"  {StageNames[s],-7} {10 * Math.Log10(Math.Max(ms, 1e-20) / 4e-10),6:F1} dB  min {lo / 1000f,7:F1} max {hi / 1000f,7:F1} kPa  bands " + string.Join(" ", Bands(x).Select(b => $"{b,5:F1}")));
                }
            }
        }
        return 0;
    }

    private static float[] Bands(float[] x)
    {
        int n = 1 << 14;
        var res = new float[Centres.Length];
        if (x.Length < n) return res;
        var c = new Complex[n];
        double wsum = 0;
        for (int i = 0; i < n; i++)
        {
            double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n);
            c[i] = x[x.Length - n + i] * w; wsum += w * w;
        }
        Spectrum.Fft(c);
        for (int b = 0; b < Centres.Length; b++)
        {
            double lo = Centres[b] / Math.Sqrt(2), hi = Centres[b] * Math.Sqrt(2), e = 0;
            for (int k = 1; k < n / 2; k++)
            {
                double f = (double)k * Sr / n;
                if (f >= lo && f < hi) e += (c[k].Real * c[k].Real + c[k].Imaginary * c[k].Imaginary) * 2.0 / ((double)n * wsum);
            }
            res[b] = (float)(10 * Math.Log10(Math.Max(e, 1e-20) / 4e-10));
        }
        return res;
    }
}
