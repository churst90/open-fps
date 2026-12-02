using System.Numerics;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

// --exhaust-cards [preset ...] [swap] [parts] [source [pipes=preset]] [rpm=N|idle]: docs/EXHAUST_CARDS.md. Measures what ISO 5130 / EU 540/2014 measure: the
// engine in neutral at the rule's speed (3/4 of rated speed when rated is 5000 rpm or less, 1/2 above), 0.5 m from
// the outlet at 45 degrees, hard ground. Each pipe alone, then the whole, as dB(A) and unweighted, with octave bands
// 63 Hz to 8 kHz. With "swap" the same engine gets each muffler kind in turn (the kind's default spec) and the table
// gives the model's insertion loss per band against the straight pipe. Lab only: it changes no sound.
public static class ExhaustCardsSpike
{
    private static readonly float[] Centres = { 63f, 125f, 250f, 500f, 1000f, 2000f, 4000f, 8000f };
    private static readonly float Ground = 10f * MathF.Log10(2f);

    private static double AWeightDb(double f)
    {
        double f2 = f * f;
        double ra = 12194.0 * 12194.0 * f2 * f2 / ((f2 + 20.6 * 20.6) * Math.Sqrt((f2 + 107.7 * 107.7) * (f2 + 737.9 * 737.9)) * (f2 + 12194.0 * 12194.0));
        return 20 * Math.Log10(ra) + 2.0;
    }

    /// <summary>The lab's levers this instrument reads from the environment, as the other instruments do (LAB_ACCESSORIES, LAB_BURNHEAT, LAB_FUELCUT).</summary>
    private static LabLevers ExhaustLab(int solo)
    {
        var l = new LabLevers { SoloTailpipe = solo };
        LoadSweepSpike.ApplyEnv(l, null);
        return l;
    }

    private sealed record Level(float A, float Flat, float[] Bands, float Rpm, float[] PortBands);

    private static Level Measure(VehicleProfile v, float rpm, Vector3 at, int solo, int branches)
    {
        var orders = new List<DriveOrder>
        {
            new(DriverAction.Cranking, 0.5f), new(DriverAction.Idling, 1.5f), new(DriverAction.Holding, 2.5f, rpm, -1f),
        };
        var r = VehicleSynth.Render(v, orders, seed: 7, listener: at, lab: ExhaustLab(solo));
        int rate = VehicleSynth.SampleRate;
        var pa = new float[r.Exhaust.Length];
        for (int i = 0; i < pa.Length; i++) pa[i] = r.Exhaust[i] * r.PascalsPerUnit;
        var aw = OpenFPS.Sound.StruckThings.AWeighted(pa, rate);
        int from = pa.Length - rate;
        double msA = 0, ms = 0;
        for (int i = from; i < pa.Length; i++) { msA += aw[i] * (double)aw[i]; ms += pa[i] * (double)pa[i]; }
        msA /= pa.Length - from; ms /= pa.Length - from;
        float trim = -20f * MathF.Log10(Math.Max(1, solo >= 0 ? branches : 1)) * 0f;
        float adj = solo >= 0 ? -20f * MathF.Log10(Math.Max(1, branches)) : 0f;
        float[] bands = OctaveBands(pa, rate).Select(x => x + adj + trim).ToArray();
        float acc = 0; int cnt = 0;
        for (int i = pa.Length - rate; i < r.Rpm.Length; i++) { acc += r.Rpm[i]; cnt++; }
        return new Level((float)(10 * Math.Log10(Math.Max(msA, 1e-20) / 4e-10)) + adj + Ground,
                         (float)(10 * Math.Log10(Math.Max(ms, 1e-20) / 4e-10)) + adj + Ground,
                         bands.Select(x => x + Ground).ToArray(), acc / Math.Max(1, cnt), OctaveBands(r.Port, rate));
    }

    /// <summary>Octave bands, dB re 20 uPa, from a 2^15-sample Hann window at the end of <paramref name="pa"/> (pascals).</summary>
    private static float[] OctaveBands(float[] pa, int rate)
    {
        int n = 1 << 15;
        var c = new Complex[n];
        double wsum = 0;
        for (int i = 0; i < n; i++)
        {
            double w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n);
            c[i] = pa[pa.Length - n + i] * w; wsum += w * w;
        }
        Spectrum.Fft(c);
        var bands = new float[Centres.Length];
        for (int b = 0; b < Centres.Length; b++)
        {
            double lo = Centres[b] / Math.Sqrt(2), hi = Centres[b] * Math.Sqrt(2), e = 0;
            for (int k = 1; k < n / 2; k++)
            {
                double f = (double)k * rate / n;
                if (f >= lo && f < hi) e += (c[k].Real * c[k].Real + c[k].Imaginary * c[k].Imaginary) * 2.0 / ((double)n * wsum);
            }
            bands[b] = (float)(10 * Math.Log10(Math.Max(e, 1e-20) / 4e-10));
        }
        return bands;
    }

    private static float PowerSum(IEnumerable<float> db) => 10f * MathF.Log10(db.Sum(d => MathF.Pow(10f, d / 10f)));

    private static string Bands(float[] b) => string.Join(" ", b.Select(x => $"{x,5:F1}"));

    public static int Run(string[] args)
    {
        var names = args.Where(x => !x.StartsWith("--") && !x.Contains('=') && x is not "swap" && x is not "parts" && x is not "source").ToArray();
        if (names.Length == 0) names = new[] { "i4_economy", "i4_midsize", "v6", "pickup_v8", "diesel_i4", "sportbike", "transit_bus" };
        bool swap = args.Contains("swap");
        // "parts": the preset's own muffler with one of its losses taken out at a time, to say which one sets its level.
        bool parts = args.Contains("parts");
        float az = 45f * MathF.PI / 180f;
        var at = new Vector3(0.5f * MathF.Sin(az), 0f, -0.5f * MathF.Cos(az));
        Console.WriteLine($"ISO 5130 rule, 0.5 m, 45 deg, hard ground +{Ground:F1} dB, steady rms over 1 s (the standard reads the maximum)");
        Console.WriteLine($"{"preset",-14} {"case",-22} {"rpm",5} {"dB(A)",6} {"dB",6}  bands(dB, unweighted): {string.Join(" ", Centres.Select(c => $"{c,5:F0}"))}");
        foreach (var name in names)
        {
            var v0 = VehicleProfile.ByName(name);
            float rated = EngineRating.RatedRpm(v0.Engine);
            float rpm = rated <= 5000f ? 0.75f * rated : 0.5f * rated;
            // rpm= holds a published card's own speed when the preset's rating puts the rule elsewhere; rpm=idle, its idle.
            if (args.FirstOrDefault(a => a.StartsWith("rpm=")) is { } ra)
                rpm = ra == "rpm=idle" ? v0.Engine.IdleRpm : float.Parse(ra[4..], System.Globalization.CultureInfo.InvariantCulture);
            int branches = v0.Engine.Exhaust.TailpipeMetres.Length;
            var cases = new List<(string Label, VehicleProfile V)>();
            if (!swap) cases.Add(("own", v0));
            if (swap)
            {
                foreach (var (lbl, m) in new[] { ("straight", MufflerSpec.StraightPipe), ("chambered", MufflerSpec.Chambered40), ("glasspack", MufflerSpec.Glasspack), ("stock", MufflerSpec.Stock) })
                    cases.Add((lbl, v0 with { Engine = v0.Engine with { Exhaust = v0.Engine.Exhaust with { Muffler = m } } }));
                cases.Add(("own", v0));
            }
            if (parts)
            {
                var own = v0.Engine.Exhaust.Muffler;
                cases.Insert(0, ("straight", v0 with { Engine = v0.Engine with { Exhaust = v0.Engine.Exhaust with { Muffler = MufflerSpec.StraightPipe } } }));
                foreach (var (lbl, m) in new[] { ("no baffle", own with { BaffleLoss = 0f }), ("no packing", own with { Absorption = 0f }), ("no resonator", own with { ResonatorHz = 0f }) })
                    cases.Add((lbl, v0 with { Engine = v0.Engine with { Exhaust = v0.Engine.Exhaust with { Muffler = m } } }));
            }
            // "source": the straight pipe with one of the source's settings set to the stock petrol's, to say which one
            // sets the pipe's level before any muffler.
            if (args.Contains("source"))
            {
                var e0 = v0.Engine; var x0 = e0.Exhaust with { Muffler = MufflerSpec.StraightPipe };
                cases.Clear();
                cases.Add(("straight", v0 with { Engine = e0 with { Exhaust = x0 } }));
                cases.Add(("no turbine", v0 with { Engine = e0 with { Induction = Induction.NaturallyAspirated, Exhaust = x0 } }));
                cases.Add(("gas 330 C", v0 with { Engine = e0 with { Exhaust = x0 with { GasCelsiusIdle = 330f } } }));
                cases.Add(("wall 1.8", v0 with { Engine = e0 with { Exhaust = x0 with { WallLossMultiplier = 1.8f } } }));
                cases.Add(("short mid", v0 with { Engine = e0 with { Exhaust = x0 with { MidPipeMetres = 1.2f } } }));
                // pipes=<preset>: another engine's whole exhaust, straight, with no turbine, to say whether the cylinder
                // or what it opens into sets the pulse.
                if (args.FirstOrDefault(a => a.StartsWith("pipes=")) is { } pp)
                {
                    var other = VehicleProfile.ByName(pp[6..]).Engine.Exhaust with { Muffler = MufflerSpec.StraightPipe };
                    cases.Add(("pipes " + pp[6..], v0 with { Engine = e0 with { Induction = Induction.NaturallyAspirated, Exhaust = other } }));
                }
            }
            Level? straight = null;
            foreach (var (lbl, v) in cases)
            {
                var pipes = new List<Level>();
                int count = v.Engine.Exhaust.TailpipeMetres.Length;
                if (!swap && !parts && !args.Contains("source")) for (int p = 0; p < count; p++) pipes.Add(Measure(v, rpm, at, p, count));
                var whole = Measure(v, rpm, at, -1, count);
                for (int p = 0; p < pipes.Count; p++)
                    Console.WriteLine($"{name,-14} {lbl + " pipe " + (p + 1) + "/" + count,-22} {pipes[p].Rpm,5:F0} {pipes[p].A,6:F1} {pipes[p].Flat,6:F1}  {Bands(pipes[p].Bands)}");
                Console.WriteLine($"{name,-14} {lbl + " whole",-22} {whole.Rpm,5:F0} {whole.A,6:F1} {whole.Flat,6:F1}  {Bands(whole.Bands)}");
                // The sum of the pressures at the valves, before any pipe: where the source is weak, it is weak here.
                if (args.Contains("source")) Console.WriteLine($"{name,-14} {lbl + " at the valves",-22} {"",5} {"",6} {"",6}  {Bands(whole.PortBands)}");
                if (swap || parts || args.Contains("source"))
                {
                    if (lbl == "straight") straight = whole;
                    else if (straight != null)
                        Console.WriteLine($"{name,-14} {"IL vs straight " + lbl,-22} {"",5} {straight.A - whole.A,6:F1} {straight.Flat - whole.Flat,6:F1}  {Bands(straight.Bands.Zip(whole.Bands, (a, b) => a - b).ToArray())}");
                }
            }
            Console.WriteLine($"{name,-14} rated {rated:F0} rpm, rule rpm {rpm:F0}, {branches} outlet(s)");
        }
        return 0;
    }
}
