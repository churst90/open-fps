using OpenFPS.Sound;

namespace OpenFPS.AudioLab.Spikes;

// --residual-card [preset ...] [map=15,20,35,60,100] [pe=101.3]: docs/EXHAUST_CARDS.md, "The idle's charge and its ticking".
// Fox, Cheng and Heywood's residual gas fraction (SAE 931025, as quoted in a thesis, see the doc) for each preset's cam and valves:
// the overlap factor OF, then the correlation at a list of manifold pressures. It reads only; the model's own residual comes
// from `--load-sweep`. OF is taken in degrees, centimetres and cubic centimetres, N in rpm, pressures in kPa (units not
// confirmed against the paper; the doc says so).
public static class ResidualCardSpike
{
    // The model's valve lift (EngineSynth.Lift) at an angle from the lobe's centre, metres.
    private static double Lift(CamLobe lobe, double deg)
    {
        double u = Math.Abs(deg) / (lobe.DurationDegrees * 0.5);
        if (u >= 1) return 0;
        double w = Math.Cos(Math.PI * 0.5 * u);
        double q = 0.6 + 2.0 * lobe.RampFraction;
        return lobe.MaxLiftMm * 1e-3 * Math.Pow(w * w, q);
    }

    /// <summary>Fox's overlap factor: each valve's seat diameter times its lift integrated over its share of the overlap
    /// (intake from opening to the crossing of the two lifts, exhaust from the crossing to closing), over the displaced volume
    /// of the cylinder. Degrees times centimetres over cubic centimetres.</summary>
    public static double OverlapFactor(EngineProfile e, out double crossDeg)
    {
        double io = e.IntakeCam.OpensDegrees, ec = e.ExhaustCam.ClosesDegrees;
        double cross = io, best = double.MaxValue;
        for (double a = io; a <= ec; a += 0.25)
        {
            double d = Math.Abs(Lift(e.IntakeCam, a - e.IntakeCam.CentrelineDegrees) - Lift(e.ExhaustCam, a - e.ExhaustCam.CentrelineDegrees));
            if (d < best) { best = d; cross = a; }
        }
        crossDeg = cross;
        double di = e.IntakeValve.DiameterMm * 0.1 * e.IntakeValve.Count, de = e.ExhaustValve.DiameterMm * 0.1 * e.ExhaustValve.Count;
        double sumI = 0, sumE = 0;
        for (double a = io; a < cross; a += 0.25) sumI += Lift(e.IntakeCam, a - e.IntakeCam.CentrelineDegrees) * 100.0 * 0.25;
        for (double a = cross; a < ec; a += 0.25) sumE += Lift(e.ExhaustCam, a - e.ExhaustCam.CentrelineDegrees) * 100.0 * 0.25;
        double vdis = e.DisplacementLitres * 1000.0 / e.Cylinders;
        return (di * sumI + de * sumE) / vdis;
    }

    /// <summary>The correlation, equation 2.2 of the thesis that quotes it: a fraction.</summary>
    public static double Fox(double of, double rpm, double pInt, double pExh, double phi, double rc)
        => 1.266 * of / rpm * Math.Pow(pInt / pExh, -0.87) * Math.Sqrt(Math.Abs(pExh - pInt))
         + 0.632 * Math.Pow(phi * pInt / pExh, -0.74) / rc;

    public static int Run(string[] args)
    {
        var maps = new List<double> { 15, 20, 35, 60, 100 };
        double pe = 101.3;
        var names = new List<string>();
        foreach (var a in args)
        {
            if (a.StartsWith("--")) continue;
            int eq = a.IndexOf('=');
            if (eq > 0)
            {
                if (a[..eq] == "map") maps = a[(eq + 1)..].Split(',').Select(double.Parse).ToList();
                else if (a[..eq] == "pe") pe = double.Parse(a[(eq + 1)..]);
            }
            else names.Add(a);
        }
        if (names.Count == 0) names.AddRange(new[] { "i4_economy", "i4_midsize", "v6", "pickup_v8", "diesel_i4", "sportbike", "transit_bus" });
        Console.WriteLine($"Fox, Cheng, Heywood residual (SAE 931025 form): OF in deg*cm/cm3 per cylinder, N rpm, kPa, phi 1, exhaust {pe} kPa");
        Console.WriteLine("preset          overlap  cross  OF      rc    idle   " + string.Join("  ", maps.Select(m => $"y@{m:F0}kPa")) + "   (first term / second term at 15 kPa)");
        foreach (var n in names)
        {
            var e = VehicleProfile.Presets[n]().Engine;
            double of = OverlapFactor(e, out double cross);
            string row = $"{n,-15} {e.OverlapDegrees,6:F0}  {cross,5:F0}  {of,6:F3}  {e.CompressionRatio,4:F1}  {e.IdleRpm,5:F0}  ";
            foreach (var m in maps) row += $" {Fox(of, e.IdleRpm, m, pe, 1.0, e.CompressionRatio) * 100,7:F1}%";
            double t2 = 0.632 * Math.Pow(15.0 / pe, -0.74) / e.CompressionRatio;
            double t1 = Fox(of, e.IdleRpm, 15, pe, 1, e.CompressionRatio) - t2;
            row += $"   {t1 * 100:F1}% / {t2 * 100:F1}%";
            Console.WriteLine(row);
        }
        return 0;
    }
}
