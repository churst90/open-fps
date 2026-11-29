using System.Numerics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

// --pipe-split <preset ...> [sec=10] [rpm= thrs=0.06,0.1]: docs/EXHAUST_CARDS.md section 21. The engine at idle (or held at rpm and
// throttle on the dyno), its exhaust valve's volume velocity split into the blowdown (out of the cylinder until it first
// reaches the port's pressure), the displacement (out, after that) and the in-rush (into the cylinder), and what each part
// is at the firing frequency and its next two harmonics at the port and at the open end. The parts are sent alone down copies
// of the exhaust network (ValveSplit); the check column is how far their sum is from the engine's own. It changes no sound.
public static class PipeSplitSpike
{
    private const int Sr = 44100;
    private static readonly string[] PartNames = { "blowdown", "displace", "in-rush", "whole" };

    public static int Run(string[] args)
    {
        float seconds = 10f, rpm = 0f;
        float[] thrs = { -1f };
        var names = new List<string>();
        foreach (var arg in args)
        {
            if (arg.StartsWith("--")) continue;
            int eq = arg.IndexOf('=');
            if (eq > 0)
            {
                string k = arg[..eq], val = arg[(eq + 1)..];
                if (k == "sec") seconds = float.Parse(val);
                else if (k == "rpm") rpm = float.Parse(val);
                else if (k == "thrs") thrs = val.Split(',').Select(float.Parse).ToArray();
            }
            else if (VehicleProfile.Presets.ContainsKey(arg)) names.Add(arg);
        }
        if (names.Count == 0) names.Add("i4_economy");
        Console.WriteLine("Levels at the firing frequency f and 2f, 3f: port is the pressure at the valve ends (dB re 20 uPa, rms of the line); open is the");
        Console.WriteLine("pipe's direct radiation at 1 m free field (dB re 20 uPa, rms of the line); flow is the valve's volume velocity summed over cylinders (dB re 1 litre/s, rms of the line).");
        foreach (string name in names)
        foreach (float thr in thrs)
        {
            var v = VehicleProfile.ByName(name);
            var split = new ValveSplit();
            var taps = new EngineTaps { Split = split };
            var engine = new EngineSynth(v.Engine, Sr, 7) { Lab = new() { Taps = taps } };
            var dl = new Driveline(v);
            var driver = new Driver(dl, engine);
            var orders = new List<DriveOrder> { new(DriverAction.Cranking, 0.5f), new(DriverAction.Idling, 1.5f) };
            orders.Add(rpm > 0 ? new(DriverAction.Holding, seconds, rpm, thr) : new(DriverAction.Idling, seconds));
            float dt = 1f / Sr, t = 0f, from = 2f;
            double rpmAcc = 0; long n = 0;
            foreach (var order in orders)
            {
                int len = (int)(order.Seconds * Sr);
                float phase = 0f;
                for (int i = 0; i < len; i++, phase += dt, t += dt)
                {
                    driver.Apply(order, phase, dt);
                    dl.Step(engine, dt);
                    if (t >= from) { rpmAcc += engine.Rpm; n++; }
                }
            }
            int skip = (int)(from * Sr);
            double meanRpm = rpmAcc / Math.Max(1, n);
            double f0 = meanRpm / 60.0 * v.Engine.Cylinders / (v.Engine.Strokes == 2 ? 1.0 : 2.0);
            Console.WriteLine($"\n{name} {(rpm > 0 ? $"held at {rpm:F0} rpm, throttle {thr:F2}" : "idling")}: mean {meanRpm:F0} rpm, firing frequency {f0:F2} Hz, {n / (double)Sr:F1} s");
            Console.WriteLine($"{"part",-9} | {"port f",7} {"2f",7} {"3f",7} | {"open f",7} {"2f",7} {"3f",7} | {"flow f",7} {"2f",7} {"3f",7}");
            var peaks = new double[3]; var exit = new Complex[4, 3]; var port = new Complex[4, 3]; var open = new Complex[4, 3]; var flow = new Complex[4, 3];
            for (int k = 0; k < 4; k++)
            {
                for (int h = 1; h <= 3; h++)
                {
                    double fh = k == 0 ? (peaks[h - 1] = Peak(split.Port[3], skip, f0 * h)) : peaks[h - 1];
                    port[k, h - 1] = LineAt(split.Port[k], skip, fh);
                    open[k, h - 1] = LineAt(split.Open[k], skip, fh);
                    flow[k, h - 1] = LineAt(split.Flow[k], skip, fh);
                    exit[k, h - 1] = LineAt(split.Exit[k], skip, fh);
                }
                string P(Complex[,] a, int h, double refv) => (20 * Math.Log10(Math.Max(1e-12, a[k, h].Magnitude / Math.Sqrt(2)) / refv)).ToString("F1").PadLeft(7);
                Console.WriteLine($"{PartNames[k],-9} | {P(port, 0, 2e-5)} {P(port, 1, 2e-5)} {P(port, 2, 2e-5)} | {P(open, 0, 2e-5)} {P(open, 1, 2e-5)} {P(open, 2, 2e-5)} | {P(flow, 0, 1e-3)} {P(flow, 1, 1e-3)} {P(flow, 2, 1e-3)}");
            }
            string Chk(Complex[,] a, int h)
            {
                var sum = a[0, h] + a[1, h] + a[2, h];
                double err = (sum - a[3, h]).Magnitude / Math.Max(1e-12, a[3, h].Magnitude);
                return (20 * Math.Log10(Math.Max(1e-6, err))).ToString("F1").PadLeft(7);
            }
            Console.WriteLine($"exit flow out of the open ends, dB re 1 litre/s: whole {ExitDb(exit[3, 0])} {ExitDb(exit[3, 1])} {ExitDb(exit[3, 2])};  displace {ExitDb(exit[1, 0])} {ExitDb(exit[1, 1])} {ExitDb(exit[1, 2])};  exit over valve flow, whole, dB: {Rat(exit[3, 0], flow[3, 0])} {Rat(exit[3, 1], flow[3, 1])} {Rat(exit[3, 2], flow[3, 2])}");
            Console.WriteLine($"{"sum-whole",-9} | {Chk(port, 0)} {Chk(port, 1)} {Chk(port, 2)} | {Chk(open, 0)} {Chk(open, 1)} {Chk(open, 2)} | {Chk(flow, 0)} {Chk(flow, 1)} {Chk(flow, 2)}   (error of the sum against the whole, dB re the whole)");
        }
        return 0;
    }

    private static string ExitDb(Complex c) => (20 * Math.Log10(Math.Max(1e-12, c.Magnitude / Math.Sqrt(2)) / 1e-3)).ToString("F1");
    private static string Rat(Complex a, Complex b) => (20 * Math.Log10(Math.Max(1e-12, a.Magnitude) / Math.Max(1e-12, b.Magnitude))).ToString("F1");

    /// <summary>The frequency within 3 % of hz where the record has most, by 0.25 % steps.</summary>
    private static double Peak(List<float> x, int skip, double hz)
    {
        double best = hz, bestMag = -1;
        for (int s = -12; s <= 12; s++)
        {
            double f = hz * (1 + 0.0025 * s);
            double m = LineAt(x, skip, f).Magnitude;
            if (m > bestMag) { bestMag = m; best = f; }
        }
        return best;
    }

    /// <summary>The complex amplitude at f of a Hann-windowed record (a sine of amplitude A reads A).</summary>
    private static Complex LineAt(List<float> x, int skip, double f)
    {
        int len = x.Count - skip;
        Complex acc = Complex.Zero; double wsum = 0;
        double w0 = 2 * Math.PI * f / Sr;
        Complex rot = Complex.FromPolarCoordinates(1, -w0), z = Complex.One;
        for (int i = 0; i < len; i++)
        {
            double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (i + 0.5) / len);
            acc += w * x[skip + i] * z;
            wsum += w;
            z *= rot;
            if ((i & 1023) == 1023) z /= z.Magnitude;
        }
        return acc * (2 / wsum);
    }
}
