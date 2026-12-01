using System.Numerics;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// `--slap-renders [preset ...] out=DIR tag=NAME`: the engine in four states, rendered through VehicleSynth at the level the game
/// plays it 2 m from the exhaust (the vehicle's samples are pascals over its PascalsAtFullScale, then the placement gain and the
/// master, as CarFrontSpike.Spread does), mono to both channels. The levers come from the environment (LAB_SLAP=1 is slap on), so
/// one command with it off and one with it on make a pair. Prints RMS, peak, clipping and octave bands of each file.
/// </summary>
public static partial class CarFrontSpike
{
    public static int SlapRenders(string[] args)
    {
        var names = args.Where(a => !a.StartsWith("--") && !a.Contains('=') && VehicleProfile.Presets.ContainsKey(a)).ToList();
        if (names.Count == 0) names = new() { "i4_economy", "diesel_i4", "pickup_v8", "sportbike" };
        string dir = args.FirstOrDefault(a => a.StartsWith("out="))?[4..] ?? ".";
        string only = args.FirstOrDefault(a => a.StartsWith("state="))?[6..] ?? "";
        string tag = args.FirstOrDefault(a => a.StartsWith("tag="))?[4..] ?? (LabOn("LAB_SLAP") ? "slap_on" : "slap_off");
        // trim=DB lowers every file of the run alike, so a loud state does not clip the lab's 16-bit WAV while
        // the pair stays at one gain (docs/ENGINE_TUNE.md stage 4.2).
        float trim = MathF.Pow(10f, (float.TryParse(args.FirstOrDefault(a => a.StartsWith("trim="))?[5..],
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float trimDb) ? trimDb : 0f) / 20f);
        Directory.CreateDirectory(dir);
        int[] oct = { 63, 125, 250, 500, 1000, 2000, 4000, 8000 };
        Console.WriteLine($"{"file",-34} {"rms dBFS",8} {"peak",6} {"clip",4}  " + string.Join(" ", oct.Select(o => $"{o,5}")) + "   (octave bands dB re full scale)");
        foreach (var n in names)
        {
            var v = VehicleProfile.ByName(n);
            float rated = EngineRating.RatedRpm(v.Engine), idle = v.Engine.IdleRpm;
            var start = new List<DriveOrder> { new(DriverAction.Cranking, 0.8f), new(DriverAction.Idling, 1f) };
            List<DriveOrder> Make(params DriveOrder[] more) { var l = new List<DriveOrder>(start); l.AddRange(more); return l; }
            // A free rev has no starter: the driver's Revving leaves it off, so the engine must already be running when
            // the rev begins. A diesel fires only after its four cranking revolutions and then flares, and a second of
            // idling was not enough (it was still at 384 rpm, never fired, and the rev "reached 170 rpm": a silent file).
            // The big V8 petrol preset also needed more: at 1 s it was still cranking at 250 rpm, and with the three
            // engine laws on it was still cranking at 2.5 s, so every petrol preset gets the same 5 s.
            float lead = v.Engine.Fuel == FuelType.Diesel ? 3.5f : 5f;
            var revStart = new List<DriveOrder> { new(DriverAction.Cranking, 0.8f), new(DriverAction.Idling, lead) };
            var states = new (string Name, List<DriveOrder> Orders, float Skip)[]
            {
                ("idle", Make(new DriveOrder(DriverAction.Idling, 6f)), 1.8f),
                ("hold2000_noload", Make(new DriveOrder(DriverAction.Holding, 6f, MathF.Max(2000f, idle * 1.3f), 0.05f)), 1.8f),
                ("rev085", new List<DriveOrder>(revStart) { new DriveOrder(DriverAction.Revving, 8f, 0.85f * rated) }, 0.8f + lead),
                ("full075", Make(new DriveOrder(DriverAction.Holding, 6f, 0.75f * rated, 1f)), 1.8f),
            };
            foreach (var (name, orders, skip) in states)
            {
                if (only.Length > 0 && name != only) continue;
                var lab = MakeLab(v, null);
                var r = VehicleSynth.Render(v, orders, seed: 5, listener: null, mix: null, lab: lab);
                if (LabOn("LAB_SLAP_LOG")) foreach (var line in r.Log) if (line.Contains("s  ")) Console.WriteLine($"   [{n} {name}] {line}");
                int from = (int)(skip * r.SampleRate);
                int len = r.Exhaust.Length - from;
                var mono = new float[len];
                float g = r.PascalsPerUnit / MathF.Max(1f, v.PascalsAtFullScale) * Spread(v, 2f) * trim;
                for (int i = 0; i < len; i++) mono[i] = (r.Exhaust[from + i] + r.Intake[from + i]) * g;
                var st = new float[len * 2];
                for (int i = 0; i < len; i++) { st[2 * i] = mono[i]; st[2 * i + 1] = mono[i]; }
                string file = $"{n}_{name}_{tag}.wav";
                PassBySpike.Wav(Path.Combine(dir, file), st);
                double e = 0; float peak = 0; int clip = 0;
                foreach (var y in mono) { e += (double)y * y; peak = MathF.Max(peak, MathF.Abs(y)); if (MathF.Abs(y) >= 0.999f) clip++; }
                double rms = 10 * Math.Log10(e / len + 1e-30);
                var bands = OctaveBands(mono, r.SampleRate, oct);
                Console.WriteLine($"{file,-34} {rms,8:F1} {20 * Math.Log10(peak + 1e-9),6:F1} {clip,4}  " + string.Join(" ", bands.Select(b => $"{b,5:F1}")));
            }
        }
        return 0;
    }

    private static double[] OctaveBands(float[] x, int rate, int[] oct)
    {
        int n = 1; while (n * 2 <= x.Length) n *= 2;
        var re = new double[n]; var im = new double[n];
        for (int i = 0; i < n; i++) re[i] = x[i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1)));
        Fft(re, im);
        double norm = 0; for (int i = 0; i < n; i++) norm += re[i] * re[i];
        double ms = 0; for (int i = 0; i < n; i++) ms += x[i] * (double)x[i]; ms /= n;
        var p = new double[n / 2]; double sum = 0;
        for (int k = 1; k < n / 2; k++) { p[k] = re[k] * re[k] + im[k] * im[k]; sum += p[k]; }
        var bands = new double[oct.Length];
        for (int k = 1; k < n / 2; k++)
        {
            double f = k * (double)rate / n, e = p[k] / Math.Max(1e-30, sum) * ms;
            for (int b = 0; b < oct.Length; b++) if (f >= oct[b] / Math.Sqrt(2) && f < oct[b] * Math.Sqrt(2)) bands[b] += e;
        }
        return bands.Select(e => 10 * Math.Log10(e + 1e-30)).ToArray();
    }
}
