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
    /// <summary>`--chain-torque [preset ...] [rpm=...,...] [thrs=0.06,1] [sec=6]`: the torque that rocks the engine, split into the crank's net torque (the gas
    /// torque less friction and load) and the pistons' inertia torque, as rms and as the share of power left after they add with their phase
    /// (|net + inertia|^2 over net^2 + inertia^2; 1 is uncorrelated, under 1 they oppose and partly cancel). Section 24.</summary>
    public static int RunTorque(string[] args)
    {
        const int Sr = 44100;
        float[] rpms = { 1000f, 1500f, 2000f, 2500f, 3000f, 3500f, 4000f, 5000f, 6000f };
        float[] thrs = { 0.06f, 1f };
        float seconds = 5f;
        var names = new List<string>();
        foreach (var arg in args)
        {
            if (arg.StartsWith("--")) continue;
            int eq = arg.IndexOf('=');
            if (eq > 0)
            {
                string k = arg[..eq], val = arg[(eq + 1)..];
                if (k == "rpm") rpms = val.Split(',').Select(float.Parse).ToArray();
                else if (k == "thrs") thrs = val.Split(',').Select(float.Parse).ToArray();
                else if (k == "sec") seconds = float.Parse(val);
            }
            else if (VehicleProfile.Presets.ContainsKey(arg)) names.Add(arg);
        }
        if (names.Count == 0) names.Add("i4_economy");
        Console.WriteLine($"{"preset",-12} {"rpm",5} {"thr",5} {"net Nm",8} {"inertia Nm",10} {"net+in",8} {"corr",6} {"sum/sep",8} {"force N",8} {"chain Pa",9} {"Pa per N",9}");
        foreach (string name in names)
        {
            var v = VehicleProfile.ByName(name);
            foreach (float thr in thrs)
                foreach (float target in rpms)
                {
                    if (target > v.Engine.RedlineRpm) continue;
                    var taps = new EngineTaps();
                    var engine = new EngineSynth(v.Engine, Sr, 7) { Lab = new() { Taps = taps, InertiaChain = true, InertiaChainBody = true } };
                    var dl = new Driveline(v);
                    var driver = new Driver(dl, engine);
                    var orders = new List<DriveOrder> { new(DriverAction.Cranking, 0.5f), new(DriverAction.Idling, 1.5f), new(DriverAction.Holding, seconds, target, thr) };
                    float dt = 1f / Sr, t = 0f, from = 2f + seconds - 1.5f;
                    foreach (var order in orders)
                    {
                        int len = (int)(order.Seconds * Sr);
                        float phase = 0f;
                        for (int i = 0; i < len; i++, phase += dt, t += dt)
                        {
                            if (t < from) taps.Clear();
                            driver.Apply(order, phase, dt);
                            dl.Step(engine, dt);
                        }
                    }
                    double c = Math.Max(1, taps.Samples), n2 = taps.ChainTorqueNet / c, i2 = taps.ChainTorqueIn / c, x = taps.ChainTorqueCross / c;
                    double sum = n2 + i2 + 2 * x;
                    Console.WriteLine($"{name,-12} {engine.Rpm,5:F0} {thr,5:F2} {Math.Sqrt(n2),8:F1} {Math.Sqrt(i2),10:F1} {Math.Sqrt(Math.Max(0, sum)),8:F1} {x / Math.Sqrt(Math.Max(1e-12, n2 * i2)),6:F2} {sum / Math.Max(1e-12, n2 + i2),8:F2} {Math.Sqrt(taps.ChainForce / c),8:F1} {Math.Sqrt(taps.Chain / c),9:E2} {Math.Sqrt(taps.Chain / Math.Max(1e-12, taps.ChainForce)),9:E2}");
                }
        }
        return 0;
    }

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
            // The body law (section 24), on this car's own size.
            var shell = new CarShell(v.MassKg, v.LengthMetres, v.WidthMetres, v.HeightMetres);
            var b = new BodyChain(7100f * EngineSynth.SlapBlockFill * (4f / 3f) * MathF.PI * a * a * a, a, 48000f, Plate.CarSheet, shell);
            Console.WriteLine($"   body: curb {shell.MassKg:F0} kg, shell {shell.BodyMassKg:F0} kg, panels {shell.PanelAreaM2:F1} m2, statistical from {BodyChain.BodyStatisticalHz(shell, Plate.CarSheet):F1} Hz; "
                + $"mount {c.MountStiffnessNPerM / 1e3f:F0} N/mm, attachment |Y| at 125 Hz {b.AttachmentMobility(125f) * MathF.Sqrt(2f):E2} m/s/N (dynamic stiffness {2f * MathF.PI * 125f / (b.AttachmentMobility(125f) * MathF.Sqrt(2f)) / 1e6f:F1} N/um)");
            Console.WriteLine("   dB re 20uPa at 1 m per newton: " + string.Join(", ", fs.Where(f => f >= 25f).Select(f => $"{f:F0} Hz {20 * Math.Log10(b.BodyPressure(shell, f) / 2e-5f):F1}")));
        }
        return 0;
    }
}
