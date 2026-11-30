using System.Numerics;
using OpenFPS.Audio.Fmod;
using OpenFPS.Models;
using OpenFPS.Sound;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// `--idle-rear [preset ...] [sec=S] [swap] [flat] [free]`: the car standing warm at idle heard from the front, the rear and the side,
/// by octave from 31 Hz to 8 kHz, with the parts split out (docs/EXHAUST_CARDS.md section 27).
///
/// The path is IdleCardMeasure's: the engine voice as the game builds it, its front tap (block, intake, fan, through the bay) and rear
/// tap (pipe and shell) each from its place on the body, 1/d from a metre, over a rigid ground (each tap mirrored in it) unless `free`.
/// Microphones, 1.2 m up, car frame (x right, z forward):
///   front plane   2 m either side of the centreline at the front bumper (SAE J2889-1's pair, the Volpe card's)
///   rear plane    the same pair at the rear bumper (NHTSA's "rear plane")
///   centre front  on the centreline 2 m ahead of the front bumper
///   centre rear   on the centreline 2 m behind the rear bumper
///   side          2 m either side of the centreline at mid-length
/// Parts: pipe is the rear tap; valves is the front tap less the same voice with ValvetrainLevel 0 (the same seed, so the difference
/// is the valve part alone); block is the rest of the front tap (the block's other parts, the intake, the fan, what the bay lets out).
/// With `swap` each preset also runs with each muffler kind (straight, chambered, glasspack, stock), pipe and whole only.
/// </summary>
public static class IdleRearSpike
{
    const int Rate = MixerQuality.DefaultRate, Block = 512;
    const float C = 343f;
    static readonly int[] Oct = { 31, 63, 125, 250, 500, 1000, 2000, 4000, 8000 };

    sealed record Mic(string Name, Vector3[] At);

    static Mic[] Mics(VehicleProfile v)
    {
        float h = v.LengthMetres * 0.5f;
        return new[]
        {
            new Mic("front plane (J2889-1)", new[] { new Vector3(-2f, 1.2f, h), new Vector3(2f, 1.2f, h) }),
            new Mic("rear plane", new[] { new Vector3(-2f, 1.2f, -h), new Vector3(2f, 1.2f, -h) }),
            new Mic("centre front, 2 m", new[] { new Vector3(0f, 1.2f, h + 2f) }),
            new Mic("centre rear, 2 m", new[] { new Vector3(0f, 1.2f, -h - 2f) }),
            new Mic("side, 2 m", new[] { new Vector3(-2f, 1.2f, 0f), new Vector3(2f, 1.2f, 0f) }),
        };
    }

    /// <summary>The two taps at a metre for one listener place, physical pascals, as the voice makes them while that listener hears it.</summary>
    static (float[] Front, float[] Rear) Taps(VehicleProfile v, Vector3 mic, int n, Func<VehicleProfile, OpenFPS.Sound.Core.LabLevers>? lab)
    {
        var hearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();
        var voice = new EngineVoiceState(v, Rate, 11) { Hearing = hearing, TargetSpeed = 0f, SplitVoices = true, CompensateLevel = false };
        voice.PlaceAtSpeed(0f);
        voice.Revive();
        if (lab != null) voice.Engine.Lab = lab(v);
        var tap = new EngineTapState(voice);
        voice.SetListener(mic - v.ExhaustSlot);
        var fb = new float[Block]; var rb = new float[Block];
        var front = new float[n]; var rear = new float[n];
        int warm = 3 * Rate / Block;
        float pa = voice.PascalsAtFullScale;
        for (int b = 0; b < warm + n / Block; b++)
        {
            voice.Produce(); tap.Render(fb); voice.Consume(rb);
            if (b < warm) continue;
            for (int i = 0; i < Block; i++) { front[(b - warm) * Block + i] = fb[i] * pa; rear[(b - warm) * Block + i] = rb[i] * pa; }
        }
        return (front, rear);
    }

    static float[] Heard(float[] x, Vector3 from, Vector3 mic, bool ground)
    {
        var y = new float[x.Length];
        foreach (bool image in ground ? new[] { false, true } : new[] { false })
        {
            var p = image ? new Vector3(from.X, -from.Y, from.Z) : from;
            float d = Vector3.Distance(p, mic);
            int lag = (int)MathF.Round(d / C * Rate);
            float g = 1f / MathF.Max(0.5f, d);
            for (int i = lag; i < x.Length; i++) y[i] += x[i - lag] * g;
        }
        return y;
    }

    /// <summary>Pressure signals for the whole, the pipe, the block and the valves at one microphone place.</summary>
    static (float[] Whole, float[] Pipe, float[] Blk, float[] Valves) Parts(VehicleProfile v, VehicleProfile quiet, Vector3 mic, int n, bool ground, bool split)
    {
        var ft = new Vector3(0f, v.FrontTapHeight, v.FrontTapZ); var rt = v.ExhaustSlot;
        var (f, r) = Taps(v, mic, n, vv => CarFrontSpike.MakeLab(vv, null));
        var fh = Heard(f, ft, mic, ground); var rh = Heard(r, rt, mic, ground);
        var whole = new float[n]; for (int i = 0; i < n; i++) whole[i] = fh[i] + rh[i];
        if (!split) return (whole, rh, fh, new float[n]);
        var (fq, _) = Taps(quiet, mic, n, vv => CarFrontSpike.MakeLab(vv, null));
        var qh = Heard(fq, ft, mic, ground);
        var valves = new float[n]; var blk = new float[n];
        for (int i = 0; i < n; i++) { valves[i] = fh[i] - qh[i]; blk[i] = qh[i]; }
        return (whole, rh, blk, valves);
    }

    public static int Run(string[] args)
    {
        var names = args.Where(x => !x.StartsWith("--") && !x.Contains('=') && x is not ("swap" or "flat" or "free")).ToList();
        if (names.Count == 0) names = new List<string> { "i4_economy", "i4_midsize", "v6", "pickup_v8", "v8_mild", "v8_muscle", "v8_bigcam", "police_interceptor" };
        float seconds = float.TryParse(args.FirstOrDefault(x => x.StartsWith("sec="))?[4..], out var s) ? s : 8f;
        bool swap = args.Contains("swap"), flat = args.Contains("flat"), ground = !args.Contains("free");
        int n = (int)(seconds * Rate / Block) * Block;
        Console.WriteLine($"Idle by octave, microphones 1.2 m up, {(ground ? "over a rigid ground" : "free field")}, energy mean of each microphone group; dB re 20 uPa, A-weighted{(flat ? " then flat" : "")}.");
        Console.WriteLine("Bands: " + string.Join(" ", Oct.Select(o => $"{o,5}")) + "  overall");
        foreach (var name in names)
        {
            var v0 = VehicleProfile.ByName(name);
            var cases = new List<(string Label, VehicleProfile V)> { ("own", v0) };
            if (swap)
                foreach (var (lbl, m) in new[] { ("straight", MufflerSpec.StraightPipe), ("chambered", MufflerSpec.Chambered40), ("glasspack", MufflerSpec.Glasspack), ("stock", MufflerSpec.Stock) })
                    cases.Add((lbl, v0 with { Engine = v0.Engine with { Exhaust = v0.Engine.Exhaust with { Muffler = m } } }));
            foreach (var (label, v) in cases)
            {
                var quiet = v with { Engine = v.Engine with { Mechanical = v.Engine.Mechanical with { ValvetrainLevel = 0f } } };
                bool split = !swap;
                Console.WriteLine();
                Console.WriteLine($"{name} [{label}] idle {v.Engine.IdleRpm:F0} rpm, {v.LengthMetres:F1} m long, muffler {v.Engine.Exhaust.Muffler.Kind}, valves level {v.Engine.Mechanical.ValvetrainLevel:F2}");
                var groups = new List<(string Mic, double[][][] Power)>();      // [part][weight][band]
                foreach (var mic in Mics(v))
                {
                    var acc = new double[4][][];
                    for (int k = 0; k < 4; k++) acc[k] = new[] { new double[Oct.Length + 1], new double[Oct.Length + 1] };
                    foreach (var at in mic.At)
                    {
                        var (whole, pipe, blk, valves) = Parts(v, quiet, at, n, ground, split);
                        var sigs = new[] { whole, pipe, blk, valves };
                        for (int k = 0; k < 4; k++)
                            for (int w = 0; w < 2; w++)
                            {
                                var pw = IdleCardMeasure.OctavePower(sigs[k], Oct, w == 0);
                                for (int b = 0; b < pw.Length; b++) acc[k][w][b] += pw[b] / mic.At.Length;
                            }
                    }
                    groups.Add((mic.Name, acc));
                }
                string[] part = { "whole", "pipe", "block", "valves" };
                for (int w = 0; w < (flat ? 2 : 1); w++)
                {
                    Console.WriteLine($" {(w == 0 ? "A-weighted" : "flat")}");
                    foreach (var (mic, acc) in groups)
                        for (int k = 0; k < 4; k++)
                        {
                            if (!split && k > 1) continue;
                            if (swap && k == 2) continue;
                            Console.WriteLine($"  {mic,-22} {part[k],-6} " + string.Join(" ", acc[k][w].Select(p => $"{10 * Math.Log10(Math.Max(1e-30, p) / 4e-10),5:F1}")));
                        }
                    double[] Db(int g, int k) => groups[g].Power[k][w].Select(p => 10 * Math.Log10(Math.Max(1e-30, p) / 4e-10)).ToArray();
                    var ff = Db(0, 0); var rr = Db(1, 0); var cf = Db(2, 0); var cr = Db(3, 0);
                    Console.WriteLine($"  front plane - rear plane, whole   " + string.Join(" ", ff.Zip(rr, (a, b) => $"{a - b,5:+0.0;-0.0}")));
                    Console.WriteLine($"  centre front - centre rear, whole " + string.Join(" ", cf.Zip(cr, (a, b) => $"{a - b,5:+0.0;-0.0}")));
                }
            }
        }
        return 0;
    }
}
