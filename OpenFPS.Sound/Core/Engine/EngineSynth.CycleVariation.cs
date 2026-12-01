namespace OpenFPS.Sound.Core.Engine;

// Cycle-to-cycle variation of a petrol charge from the cylinder's own state (docs/EXHAUST_CARDS.md section 26).
// Behind LabLevers.CycleVariation; off, DecideCharge is what it was.
public sealed partial class EngineSynth
{
    /// <summary>Rhodes and Keck's laminar flame speed against the burnt mass fraction x of the charge, S/S0 = 1 - 2.06 x^0.77 (quoted in
    /// Heywood, Internal Combustion Engine Fundamentals). It reaches zero at x = (1/2.06)^(1/0.77) = 0.39: the flame cannot be kept going.</summary>
    private const float FlameSpeedCoefficient = 2.06f, FlameSpeedExponent = 0.77f;

    /// <summary>The heat released varies by 2 % where nothing is diluted, as uncorrelated noise (Maldonado and Kaul, ORNL 2020, the nominal
    /// gross heat noise of their cycle model). What correlates one cycle with the next at high dilution is the residual the valves carry, not a walk.</summary>
    private const float HeatReleaseCov = 0.02f;

    /// <summary>The flame development's relative spread where the flame runs at its undiluted speed. Not found in an open source for a
    /// whole engine (Johansson, SAE 962084, gives it as 0.5 to 0.6 deg on a 0-0.5 % burn at full load); it is set so the undiluted engine's
    /// COV of IMEP is near the 2 % of a stable engine, see section 26.</summary>
    private const float KernelSpread = 0.05f;

    /// <summary>The flame is judged no nearer the stopping dilution than this share of it, so the spread stays finite.</summary>
    private const float DilutionLimitShare = 0.9f;

    /// <summary>The residual at which Rhodes and Keck's flame speed reaches zero: no flame can run, the charge does not light.</summary>
    private static readonly float FlameStopDilution = MathF.Pow(1f / FlameSpeedCoefficient, 1f / FlameSpeedExponent);

    /// <summary>Metghalchi and Keck's laminar flame speed of isooctane at the Wisconsin engine's air-fuel ratio of 12 (equivalence 1.22), as quoted
    /// in Heywood: S0 = 0.263 - 0.847 (phi - 1.13)^2 m/s at 298 K and 1 atm, times (T/298)^alpha (p/1 atm)^beta, alpha = 2.18 - 0.8 (phi - 1),
    /// beta = -0.16 + 0.22 (phi - 1).</summary>
    private const float FlameSpeedRef = 0.2561f, FlameTempExponent = 2.004f, FlamePressureExponent = -0.1116f;

    /// <summary>The burn's length from Hires, Tabaczynski and Novak (SAE 780232, as quoted in Heywood ch. 9): crank degrees go as N^(1/3) nu^(1/3)
    /// S^(-2/3), the eddies' size and speed scaling with the engine and the flame eating them at its laminar speed S, nu the unburnt gas's
    /// kinematic viscosity (as T^1.7 / p). The one constant is the Wisconsin Intek's card (B. P. Albert's thesis, 2004, appendix A.7): its 50
    /// homogeneous cases at 19 degrees fixed spark, the length taken as the Wiebe (a=5, m=2) that puts half the mass burned at the measured CA50,
    /// the gas at the spark compressed from the measured pressure at intake closing at n = 1.3 with the fresh charge at 350 K and the residual
    /// at 1000 K. That constant predicts all 50 within 12 % rms; a free fit of the three exponents gets 10 %, with speed's at 0.30.</summary>
    private const float FlameLawDegrees = 5.84f;

    /// <summary>This charge's mean burn length, degrees, from the gas trapped at intake closing compressed to the spark.</summary>
    private float FlameBurnDegrees(float rpm, float dilution, float pIvc, float vIvc, float tIvc, float sparkDeg)
    {
        float r = vIvc / VolumeAt(sparkDeg);
        float pBar = MathF.Max(0.05f, pIvc * MathF.Pow(r, 1.3f) / 1e5f), t = MathF.Max(250f, tIvc * MathF.Pow(r, 0.3f));
        float s = FlameSpeedRef * MathF.Pow(t / 298f, FlameTempExponent) * MathF.Pow(pBar / 1.01325f, FlamePressureExponent) * FlameSpeedRatio(dilution);
        if (_lab.TurbulentFlame)
        {
            // Damkohler's turbulent flame speed, S_T = S_L + u', keeps a diluted flame alight that the laminar speed alone would
            // stop: at 31 per cent burnt gas Rhodes and Keck's factor is 0.21, but the eddies add u' = S_p/2 (Heywood's Fig. 8-11).
            // Their share grows as the laminar flame is diluted, so an undiluted charge burns exactly as it did.
            float meanPiston = 2f * Profile.StrokeMm * 1e-3f * rpm / 60f;
            float uPrime = 0.5f * meanPiston;
            s += uPrime * (1f - FlameSpeedRatio(dilution));
        }
        float nu = MathF.Pow(t / 300f, 1.7f) / pBar;
        float k = _lab.FlameConstant > 0f ? _lab.FlameConstant : FlameLawDegrees, power = _lab.FlameSpeedPower > 0f ? _lab.FlameSpeedPower : 2f / 3f;
        return Math.Clamp(k * MathF.Cbrt(MathF.Max(100f, rpm) * nu) * MathF.Pow(s, -power), 20f, 400f);
    }

    /// <summary>The flame's speed against its undiluted speed at a burnt fraction of the charge.</summary>
    private static float FlameSpeedRatio(float x)
    {
        float limit = MathF.Pow(1f / FlameSpeedCoefficient, 1f / FlameSpeedExponent);
        float xc = Math.Clamp(x, 0f, DilutionLimitShare * limit);
        return 1f - FlameSpeedCoefficient * MathF.Pow(xc, FlameSpeedExponent);
    }

    /// <summary>The share of a Wiebe burn (a=5, m=2) done after <paramref name="availableDeg"/> degrees of a burn lasting <paramref name="durationDeg"/>.</summary>
    private static float BurnedBy(float availableDeg, float durationDeg)
        => 1f - MathF.Exp(-5f * MathF.Pow(MathF.Max(0f, availableDeg) / MathF.Max(1f, durationDeg), 3f));

    /// <summary>This cycle's burn length, scaled by the kernel's spread over the flame's speed, and the share of the heat that is out
    /// before the exhaust valve opens against the share the mean burn gets (the late burn's loss).</summary>
    private float VaryBurn(float dilution, float burnDeg, float sparkDeg, out float completeness)
    {
        float spread = KernelSpread / FlameSpeedRatio(dilution);
        float f = Math.Clamp(1f + spread * Gaussian(), 0.5f, 2.5f);
        float available = Profile.ExhaustCam.OpensDegrees - sparkDeg;
        completeness = BurnedBy(available, burnDeg * f) / BurnedBy(available, burnDeg);
        return burnDeg * f;
    }
}
