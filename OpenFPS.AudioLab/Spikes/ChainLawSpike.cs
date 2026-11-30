using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// `--chain-law [preset ...]`: the laws of the inertia chain (docs/EXHAUST_CARDS.md section 23) without running an engine: the engine on its mounts
/// (mass, modes, share of a force that gets through) and the pressure at a metre per newton the car's sheet and the block's wall radiate, from the
/// same plate formulas, so the two can be compared.
/// </summary>
public static class ChainLawSpike
{
    public static int Run(string[] args)
    {
        var names = args.Where(x => !x.StartsWith("--")).ToList();
        if (names.Count == 0) names = new List<string> { "i4_economy", "v6", "pickup_v8", "diesel_i4", "transit_bus" };
        float[] fs = { 12.5f, 25f, 63f, 125f, 250f, 500f, 1000f };
        foreach (var plate in new[] { ("car sheet", Plate.CarSheet), ("block wall", Plate.BlockWall) })
        {
            var p = plate.Item2;
            Console.WriteLine($"{plate.Item1}: h {p.ThicknessM * 1e3f:F2} mm, A {p.AreaM2} m2, eta {p.LossFactor}; critical {p.CriticalHz:F0} Hz, modes/Hz {p.ModalDensity:F3}, statistical from {p.StatisticalHz:F0} Hz, point mobility {BodyChain.PointMobility(p):F4} m/s/N");
            Console.WriteLine("  f Hz   sigma      dB re 20uPa at 1 m per newton (rms)");
            foreach (float f in fs)
                Console.WriteLine($"  {f,5:F1} {BodyChain.RadiationEfficiency(p, f),8:F5} {10 * Math.Log10(BodyChain.PressureSquaredPerNewton(p, f) / (4e-10)),9:F1}");
        }
        foreach (var n in names)
        {
            var v = VehicleProfile.ByName(n);
            float a = EngineSynth.BlockRadius(v.Engine.BoreMm * 1e-3f, v.Engine.StrokeMm * 1e-3f, Math.Max(1, v.Engine.Cylinders));
            var c = new BodyChain(7100f * EngineSynth.SlapBlockFill * (4f / 3f) * MathF.PI * a * a * a, a, 48000f, Plate.CarSheet);
            Console.WriteLine($"{n}: engine {c.EngineMassKg:F0} kg, radius {a:F3} m, bounce {c.BounceHz:F1} Hz, roll {c.RollHz:F1} Hz; share of a force through the mounts "
                + string.Join(", ", fs.Select(f => $"{f:F1} Hz {c.Transmissibility(f):F3}")));
        }
        return 0;
    }
}
