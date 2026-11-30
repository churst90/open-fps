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
