namespace OpenFPS.Sound.Core.Engine;

/// <summary>
/// The Patton, Nitschke and Heywood spark-ignition friction correlation (SAE 890836, 1989) as updated by
/// Sandoval and Heywood (SAE 2003-01-0725): FMEP in kPa over the engine's displacement, from bore, stroke,
/// cylinder count, valves, valve lift, compression ratio, bearing sizes and speed. Constants and equations
/// are read from Kamil, Rahman and Bakar, "An Integrated Model for Predicting Engine Friction Losses in
/// Internal Combustion Engines", IJAME 9 (2014) 1695-1708, Eqs. (1), (2), (5)-(7), pp. 1695-1699, Table 3
/// p. 1698, and the Sandoval equations as printed in Seemann, "A Matlab Model of a 1.6 Liter Engine with
/// Experimental Verification" (University of Miami, 2012), pp. 33-34, Eqs. (44)-(48), Tables 3-4. The
/// worked figure is the Patton case in Kamil et al., Tables 4-5, pp. 1700-1701.
/// </summary>
public static class FrictionFromParts
{
    /// <summary>One standard atmosphere in bar, the correlation's reference pressure (Kamil et al. p. 1699).</summary>
    public const float StandardAmbientBar = 1.01325f;

    /// <summary>The geometry the law needs, derived from a preset or given by a measured case.</summary>
    public readonly record struct Geometry(
        double BoreMm, double StrokeMm, int Cylinders, double CompressionRatio,
        int MainBearings, double MainJournalMm, double MainLengthMm,
        int RodBearings, double RodJournalMm, double RodLengthMm,
        int ValvesTotal, double MaxLiftMm, int CamBearings, string Valvetrain);

    /// <summary>The correlation's terms at one speed, kPa of FMEP. The total is their sum.</summary>
    public readonly record struct Terms(
        double CrankMain, double CrankSeal, double CrankTurbulent,
        double RodBearing, double PistonSkirt, double RingTension, double RingGasLoad,
        double Camshaft, double Follower, double OscillatingHydrodynamic, double OscillatingMixed,
        double Auxiliary)
    {
        public double Total => CrankMain + CrankSeal + CrankTurbulent + RodBearing + PistonSkirt + RingTension
            + RingGasLoad + Camshaft + Follower + OscillatingHydrodynamic + OscillatingMixed + Auxiliary;
    }

    // Journal proportions: the midpoints of the ranges published for a four-cylinder petrol engine in
    // Georgiev, "Design a four-cylinder Internal Combustion Engine" (Pamplona, 2011), section 7.4 p. 40
    // (rod journal 0.56-0.75 D, width 0.45-0.90 d) and section 11.1 p. 73 (main journal 0.5-0.8 D,
    // length 0.5-0.6 d; rod journal length 0.45-0.65 d). No preset declares a journal size.
    private const double MainJournalDiameterOverBore = 0.65;
    private const double MainJournalLengthOverDiameter = 0.55;
    private const double RodJournalDiameterOverBore = 0.655;
    private const double RodJournalLengthOverDiameter = 0.55;

    // PNH/Sandoval constants, kPa-mm-min-rev, from Kamil et al. Eq. (1) p. 1695 and Eq. (2) p. 1696.
    private const double MainBearingK = 3.03e-4;
    private const double SealK = 1.22e5;
    private const double TurbulentK = 1.35e-10;
    private const double PistonSkirtK = 2.94e2;
    private const double RingTensionK = 4.06e4;
    private const double GasLoadK = 6.89;
    private const double GasLoadRise = 0.182;
    private const double GasLoadBase = 0.088;
    private const double GasLoadSpeedK = 2.38e-2;      // 1/m, K in Eq. (5) p. 1697
    private const double CamshaftK = 244;               // kPa-mm3, Eq. (6) p. 1697
    private const double CamshaftSealK = 4.12;          // kPa, Eq. (6) p. 1697
    private const double AuxK0 = 8.3155, AuxK1 = 1.86e-3, AuxK2 = 7.45e-7; // Eq. (48) p. 34 of Seemann

    // Sandoval's valvetrain rows, Table 3 p. 1698 (Cff kPa-mm, Crf kPa-mm-min/rev, Coh (kPa-mm-min/rev)^1/2,
    // Com kPa). The flat-follower Cff is used; no preset declares a roller cam, so Crf stays out.
    private readonly record struct Valvetrain(double Follower, double Roller, double OscillatingHyd, double OscillatingMixed);
    private static readonly Valvetrain Ohv = new(400, 0.0151, 0.5, 32.1);
    private static readonly Valvetrain SohcDirect = new(200, 0.0076, 0.5, 10.7);
    private static readonly Valvetrain DohcDirect = new(133, 0.0050, 0.5, 10.7);

    // 10W-30 at 100 C is the correlation's reference oil; a warm engine is that temperature, so mu/mu0 = 1.
    // Sandoval's viscosity scaling multiplies only the hydrodynamic terms (Eq. 44-47, Seemann p. 33).
    private const double ViscosityRatio = 1.0;

    /// <summary>The parts the law derives from the preset: journal sizes from the published proportions above,
    /// the main-bearing count from the layout (Singh 2013, section 6.1.1.3 p. 40), the valvetrain row from
    /// the valve count and layout, and the cam bearings from one per cylinder plus one per camshaft.</summary>
    public static Geometry Parts(EngineProfile e)
    {
        double b = e.BoreMm;
        int valvesPerCylinder = e.ExhaustValve.Count + e.IntakeValve.Count;
        int banks = e.Bank.Max() + 1;
        int cylindersPerBank = e.Cylinders / banks;
        // Four valves per cylinder is the modern twin-cam layout; a two-valve vee is the pushrod V8.
        // Everything else takes the single overhead cam the table also lists (Kamil et al. p. 1698).
        string valvetrain = valvesPerCylinder >= 4 ? "DOHC direct"
            : e.Layout == EngineLayout.Vee ? "OHV" : "SOHC direct";
        int camshaftsPerBank = valvesPerCylinder >= 4 ? 2 : 1;
        int mainBearings = e.Layout == EngineLayout.Vee ? 1 + e.Cylinders / 2 : e.Cylinders + 1;
        // A cam in the block runs the length of the crank and has its main bearings' journals; an overhead
        // cam carries one journal per cylinder in its bank plus one (the Patton case's five on a four).
        int camBearings = valvetrain == "OHV" ? mainBearings : camshaftsPerBank * banks * (cylindersPerBank + 1);
        double dbMain = MainJournalDiameterOverBore * b;
        double dbRod = RodJournalDiameterOverBore * b;
        return new Geometry(e.BoreMm, e.StrokeMm, e.Cylinders, e.CompressionRatio,
            mainBearings, dbMain, MainJournalLengthOverDiameter * dbMain,
            e.Cylinders, dbRod, RodJournalLengthOverDiameter * dbRod,
            valvesPerCylinder * e.Cylinders, Math.Max(e.ExhaustCam.MaxLiftMm, e.IntakeCam.MaxLiftMm),
            camBearings, valvetrain);
    }

    /// <summary>The terms at a speed, kPa of FMEP, at an absolute manifold pressure in bar (the ring gas
    /// loading uses it; the rest of the law does not).</summary>
    public static Terms At(EngineProfile e, float rpm, float intakeBar) => At(Parts(e), rpm, intakeBar);

    /// <summary>The terms for a geometry given directly, so a measured case can be checked as it was measured.</summary>
    public static Terms At(Geometry g, float rpm, float intakeBar)
    {
        double n = rpm, b = g.BoreMm, s = g.StrokeMm, nc = g.Cylinders;
        double sweptAll = b * b * s * nc;                        // mm3, the displacement the FMEP is over
        double sp = 2.0 * (s * 1e-3) * n / 60.0;                 // mean piston speed, m/s
        double mu = Math.Sqrt(ViscosityRatio);
        // The correlation's 1/N terms are not defined at rest; hold them at 100 rpm so a stopped crank has a
        // finite drag. The starter turns at 200 to 300 rpm, where the law is used as printed.
        double speed = Math.Max(100.0, n);

        double crankMain = MainBearingK * mu * n * g.MainJournalMm * g.MainJournalMm * g.MainJournalMm
            * g.MainLengthMm * g.MainBearings / sweptAll;
        // The seals are boundary lubricated: speed-free and not viscosity scaled (Kamil et al. p. 1696).
        double crankSeal = SealK * g.MainJournalMm / sweptAll;
        double crankTurbulent = TurbulentK * g.MainJournalMm * g.MainJournalMm * n * n * g.MainBearings / nc;

        double rodBearing = MainBearingK * mu * n * g.RodJournalMm * g.RodJournalMm * g.RodJournalMm
            * g.RodLengthMm * g.RodBearings / sweptAll;
        double pistonSkirt = PistonSkirtK * mu * sp / b;
        // Ring tension ratio Ft/Ft0 = 1: the correlation's reference ring set, because no preset declares
        // a ring tension and no published proportion converts one from the parts it does declare.
        const double ringTensionRatio = 1.0;
        double ringTension = RingTensionK * ringTensionRatio * (1.0 + 500.0 / speed) / (b * b);
        double piOverPa = Math.Max(0.0, intakeBar) / StandardAmbientBar;
        double ringGas = GasLoadK * piOverPa * (mu * GasLoadBase * g.CompressionRatio
            + GasLoadRise * ringTensionRatio * Math.Pow(g.CompressionRatio, 1.33 - GasLoadSpeedK * sp));

        Valvetrain vt = g.Valvetrain switch
        {
            "OHV" => Ohv,
            "DOHC direct" => DohcDirect,
            _ => SohcDirect,
        };
        double camshaft = CamshaftK * mu * n * g.CamBearings / sweptAll + CamshaftSealK;
        double follower = vt.Follower * (1.0 + 500.0 / speed) * g.ValvesTotal / (s * nc);
        double oscillatingHyd = vt.OscillatingHyd * mu * Math.Pow(g.MaxLiftMm, 1.5) * Math.Sqrt(n) * g.ValvesTotal / (b * s * nc);
        double oscillatingMixed = vt.OscillatingMixed * (1.0 + 500.0 / speed) * g.MaxLiftMm * g.ValvesTotal / (s * nc);

        double auxiliary = AuxK0 + AuxK1 * n + AuxK2 * n * n;

        return new Terms(crankMain, crankSeal, crankTurbulent, rodBearing, pistonSkirt, ringTension, ringGas,
            camshaft, follower, oscillatingHyd, oscillatingMixed, auxiliary);
    }

    /// <summary>The law as a crank torque, N m, at an absolute manifold pressure in bar. The FMEP is over
    /// the whole displacement per cycle, and a cycle is 4 pi radians for a four-stroke and 2 pi for a two.</summary>
    public static double TorqueNm(EngineProfile e, float rpm, float intakeBar)
    {
        double vd = e.DisplacementLitres * 1e-3;                  // m3
        double cycleRad = e.CycleDegrees * Math.PI / 180.0;
        return At(e, rpm, intakeBar).Total * 1000.0 * vd / cycleRad;
    }
}
