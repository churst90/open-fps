using OpenFPS.Sound;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// `--bay-law [preset ...]` (every preset when none is named): the engine bay's per-band law (BayCompartment) beside the flat share it replaces: what
/// gets out in dB, the share of it that left on its first flight, and how long the bay rings.
/// </summary>
public static class BayLawSpike
{
    public static int Run(string[] args)
    {
        var names = args.Where(x => !x.StartsWith("--") && !x.Contains('=')).ToList();
        if (names.Count == 0) names = VehicleProfile.Presets.Keys.Order().ToList();
        Console.WriteLine("Engine bay per band (BayCompartment): escape dB / direct share / T60 ms; 'flat' is the leak the law replaces.");
        Console.WriteLine($"{"preset",-20} {"flat",6} | " + string.Join(" | ", BayCompartment.Centres.Select(c => $"{c,5:F0} Hz       ")));
        foreach (var n in names)
        {
            var v = VehicleProfile.ByName(n);
            if (v == null) { Console.WriteLine($"{n}: no such preset"); continue; }
            string flat = $"{20f * MathF.Log10(MathF.Max(1e-6f, v.EngineBayLeakage)),6:F1}";
            if (v.Compartment is not { } bay) { Console.WriteLine($"{n,-20} {flat} | no compartment"); continue; }
            var bands = BayCompartment.Law(bay);
            Console.WriteLine($"{n,-20} {flat} | " + string.Join(" | ",
                bands.Select(b => $"{10f * MathF.Log10(MathF.Max(1e-12f, b.Escape)),5:F1} {b.Direct,4:F2} {b.T60 * 1000f,3:F0}")));
        }
        Console.WriteLine();
        Console.WriteLine("Liner absorption (random incidence) and bonnet transmission by band:");
        foreach (var (t, m) in new[] { (0.015f, 0.9f), (0.02f, 0.45f), (0.025f, 0.8f), (0.04f, 1.6f) })
            Console.WriteLine($"  liner {t * 1000f,3:F0} mm {m,4:F2} kg/m2: " + string.Join("  ", BayCompartment.Centres.Select(c => $"{BayCompartment.LinerAbsorption(t, m, c),4:F2}")));
        foreach (var m in new[] { 3.2f, 6.3f, 13.4f })
            Console.WriteLine($"  cover {m,4:F1} kg/m2 TL dB: " + string.Join("  ", BayCompartment.Centres.Select(c => $"{-10f * MathF.Log10(BayCompartment.CoverTransmission(m, c)),5:F1}")));
        return 0;
    }
}
