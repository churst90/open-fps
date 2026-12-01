using OpenFPS.Materials;

namespace OpenFPS.Sound;

/// <summary>
/// A car door as a mechanism made of parts in data (docs/VEHICLE_PARTS.md stage 5): the leaf's mass and closing speed,
/// the seal's compression, the latch catching, the skin's loss, the cabin's air pushed out through its vents. The economy
/// car's parts reproduce the approved <see cref="CarDoor"/> (fitted to one recording, approved 2026-09-28), which is
/// this mechanism's test (CarDoorMechanismTests); a heavier door, a stiffer seal or a worn latch is another set of values.
/// Every number says where it comes from: SOURCED (a named open source), MEASURED (from the door's geometry in the game),
/// ASSUMED (a plain assumption), or ANCHORED (set from the approved door, which the recording fixed; the plan lists them).
/// </summary>
public sealed record CarDoorParts
{
    public string Name { get; init; } = "economy car";

    // ── The leaf ─────────────────────────────────────────────────────────────────────────────────────────
    /// <summary>MEASURED: the game's door, OccupancyService.CarDoorKg (about a metre square of steel on a frame).</summary>
    public float LeafMassKg { get; init; } = 22f;
    /// <summary>MEASURED: OccupancyService's door, 1.0 m wide at the hinge-to-latch line.</summary>
    public float WidthM { get; init; } = 1.0f;
    /// <summary>MEASURED: OccupancyService's door, 1.1 m tall.</summary>
    public float HeightM { get; init; } = 1.1f;
    /// <summary>MEASURED: OccupancyService's skin, 0.8 mm steel (outer panels run 0.65 to 0.8 mm).</summary>
    public float SkinM { get; init; } = 0.0008f;
    /// <summary>ANCHORED: the skin's loss factor at 500 Hz. T60 = 2.2 / (eta f) is the law for a panel whose modes overlap;
    /// the approved door's 0.157 s at 500 Hz is eta 0.028, in the range of a painted steel panel with deadening pad (ASSUMED
    /// range 0.02 to 0.05).</summary>
    public float SkinLoss500 { get; init; } = 2.2f / (500f * 0.157f);
    /// <summary>ANCHORED: the loss factor falls as f^-0.282, so T60 = 2.2 / (eta f) falls as f^-0.718 as the fit has it, not f^-1.</summary>
    public float SkinLossSlope { get; init; } = -0.282f;
    /// <summary>ANCHORED: no band rings longer than this (the door's structure, not the skin, ends it).</summary>
    public float SkinT60MaxS { get; init; } = 0.294f;

    // ── Closing: the seal and the latch ─────────────────────────────────────────────────────────────────
    /// <summary>ASSUMED: the leaf's speed at the latch edge when it first touches, a firm close. The same order as the
    /// 3.5 ft/s (1.07 m/s) closing target in US patent 6,081,654, and above the speed the seal alone stops (about 0.9 m/s for
    /// the energy below).</summary>
    public float CloseSpeed { get; init; } = 0.9f;
    /// <summary>SOURCED: the seal system takes about 2.78 J to close a side door (SAE 2014-36-0207, its abstract's figure).</summary>
    public float SealEnergyJ { get; init; } = 2.78f;
    /// <summary>ANCHORED: how far the door travels from first touch to the full-latch face, m; the seal's compression
    /// stroke (door seals compress 12 to 18 mm, ASSUMED). With the energy it gives the seal's stiffness, E = k X^2 / 2.</summary>
    public float StrokeM { get; init; } = 0.017f;
    /// <summary>ASSUMED: a fork-bolt's half-latch detent stands a few millimetres short of the full-latch face.</summary>
    public float HalfLatchBackM { get; init; } = 0.006f;
    /// <summary>ANCHORED: the share of the door's momentum the half-latch detent takes (its click against the first touch's).</summary>
    public float DetentShare { get; init; } = 0.282f;
    /// <summary>ASSUMED: restitution of the door against its stop, 0.2 (a rubber-cushioned latch: velocity after over before).</summary>
    public float Restitution { get; init; } = 0.2f;
    /// <summary>ANCHORED: the latch, striker and pillar's stiffness in parallel with the seal, N/m, which the leaf bounces
    /// on after the catch; it sets the rebound's 45 ms (an 11 Hz bounce).</summary>
    public float LatchBodyStiffness { get; init; } = 15.7e3f;

    // ── The cabin's air ──────────────────────────────────────────────────────────────────────────────────
    /// <summary>MEASURED: VehicleBody's default cabin, 2.4 x 1.45 x 1.15 m inside, m^3.</summary>
    public float CabinVolumeM3 { get; init; } = 2.4f * 1.45f * 1.15f;
    /// <summary>ASSUMED: air the leaf's inner trim pushes into the cabin past the seal plane: about 20 mm over 0.6 m^2.</summary>
    public float PushedVolumeM3 { get; init; } = 0.012f;
    /// <summary>ASSUMED: the air extractors and body leakage together, m^2 (US 6,081,654 and 9,656,534 name these as the
    /// areas that set the cabin's pressure).</summary>
    public float VentAreaM2 { get; init; } = 0.012f;
    /// <summary>ASSUMED: the cabin's mean absorption at 30 to 250 Hz (hard surfaces, thin seats): Sabine's T60 = 55.3 V / (c S a).</summary>
    public float CabinAbsorption { get; init; } = 0.068f;
    /// <summary>MEASURED: the same box's surface, m^2.</summary>
    public float CabinSurfaceM2 { get; init; } = 2f * (2.4f * 1.45f + 2.4f * 1.15f + 1.45f * 1.15f);
    /// <summary>ANCHORED: the cabin's level in the three lowest bands at the economy car's own peak pressure, dB (the fit's boom).</summary>
    public float[] BoomDb { get; init; } = { -11.88f, -12.64f, -10.10f };

    // ── Opening ─────────────────────────────────────────────────────────────────────────────────────────
    /// <summary>ASSUMED: how far the handle and rod travel before the latch lets go, m.</summary>
    public float HandleStrokeM { get; init; } = 0.020f;
    /// <summary>ASSUMED: a hand's pull on a handle, m/s.</summary>
    public float HandleSpeed { get; init; } = 0.195f;
    /// <summary>ANCHORED: the latch lets go in two hits this far apart (the pawl lifting, the bolt springing open), s.</summary>
    public float UnlatchGapS { get; init; } = 0.008f;
    /// <summary>MEASURED: the game's opening swing, OccupancyService: a quarter turn in 0.8 s.</summary>
    public float OpenSwingRadPerS { get; init; } = MathF.PI / 2f / 0.8f;
    /// <summary>ASSUMED: the check strap's first detent, rad from shut (43 degrees; straps hold at about 30 to 45).</summary>
    public float DetentAngleRad { get; init; } = 0.75f;

    // ── The approved door's measured spectra: what each part's strike sounds like, dB per octave band 30 Hz to 16 kHz ──
    // ANCHORED: measured from the recording by tools/car_door_fit (the "card"); a heavier or lighter door moves them by
    // the leaf's momentum, not by new spectra, until another recording or a model of the contact exists.
    public float[] SeatingSpectrum { get; init; } = { 6.0f, -24.0f, -8.59f, -8.66f, -4.28f, -7.92f, -10.42f, -13.01f, -17.35f };
    public float[] HandleSpectrum { get; init; } = { -20f, -4.54f, 10f, -18.31f, 10f, -20f, -8.65f, -20f, -20f };
    public float[] UnlatchSpectrum { get; init; } = { -30f, -30f, 6f, -30f, -0.09f, -2.98f, -14.85f, -22.44f, -30f };
    public float[] DetentSpectrum { get; init; } = { -9.91f, 7.11f, -10.14f, -18.96f, 10f, -5.86f, -0.66f, -4.31f, -9.87f };
    /// <summary>ANCHORED: the handle's four ticks, dB each against the first, and the level of all of them.</summary>
    public float[] HandleSteps { get; init; } = { -4f, 0f, 4f, -2f };
    public float HandleDb { get; init; } = -16f;
    public float HandleT60 { get; init; } = 0.03f;
    public float DetentDb { get; init; } = -0.06f;
    public float DetentT60 { get; init; } = 0.081f;
    public float UnlatchT60 { get; init; } = 0.157f;
    /// <summary>ANCHORED: the loose trim knocks after the bounces: four, in dB steps, the level, the tilt per band, the gaps (s).</summary>
    public float[] SettleSteps { get; init; } = { 0f, -6f, -10f, -16f };
    public float SettleDb { get; init; } = -15f;
    public float SettleTilt { get; init; } = 1.79f;

    /// <summary>The economy car: the parts that reproduce the approved door.</summary>
    public static readonly CarDoorParts Economy = new();
}

/// <summary>What the parts make of one shutting: when each strike lands, how hard, and the cabin's swell.</summary>
public sealed record CarDoorClosing(
    float EffectiveMassKg, float SealStiffness, float SealOmega,
    float TouchAt, float HalfLatchAt, float SeatingAt, float ReboundAt, float SettleAt, float BounceHalfPeriodS,
    float TouchDb, float HalfLatchDb, float SeatingDb, float ReboundDb,
    float BoomRiseS, float BoomT60S, float PeakPressurePa, bool Latches);

public static class CarDoorMechanism
{
    /// <summary>Air's ratio of heats; the rest of the cabin's air is the heard laws' reference air (Air.Reference).</summary>
    private const float Gamma = 1.4f;
    private static readonly float P0 = Air.Reference.PressureMb * 100f, Rho = Air.Reference.Density, C0 = Air.ReferenceSpeedOfSound;

    /// <summary>The momentum the leaf brings to the seal, kg m/s: the scale every strike is measured against.</summary>
    private static float Momentum(CarDoorParts p) => EffectiveMass(p) * p.CloseSpeed;

    /// <summary>A leaf hinged at one edge, struck or stopped at the other: its mass is a third of the whole, I / w^2.</summary>
    private static float EffectiveMass(CarDoorParts p) => p.LeafMassKg / 3f;

    /// <summary>The seal as a spring, and the door's shut: from first touch the leaf moves as m x'' = -k x, k from the seal's
    /// energy over its stroke. The half-latch is reached on the way to the full-latch face, the seating there; the leaf
    /// then bounces on the seal and the latch together, and each half cycle taps the stop again.</summary>
    public static CarDoorClosing Close(CarDoorParts p)
    {
        float m = EffectiveMass(p);
        float k = 2f * p.SealEnergyJ / (p.StrokeM * p.StrokeM);
        float w = MathF.Sqrt(k / m), v0 = p.CloseSpeed;
        // The door carries enough energy to turn the seal at its stroke, or it comes back off the seal unlatched.
        bool latches = 0.5f * m * v0 * v0 >= 0.5f * k * p.StrokeM * p.StrokeM;
        float ratio = MathF.Min(1f, w * p.StrokeM / v0);
        float seatAt = MathF.Asin(ratio) / w;
        float xHalf = MathF.Max(0f, p.StrokeM - p.HalfLatchBackM);
        float halfAt = MathF.Asin(MathF.Min(1f, w * xHalf / v0)) / w;
        float bounceHalf = MathF.PI * MathF.Sqrt(m / (k + p.LatchBodyStiffness));
        // Every strike is the door's momentum, which the seal returns whole at the far end of its stroke; the half-latch takes a share.
        float touchDb = 0f, seatDb = 0f;
        float halfDb = 20f * MathF.Log10(p.DetentShare);
        float reboundDb = 20f * MathF.Log10(p.Restitution);
        // The cabin: the leaf's inner trim pushes air in over the stroke, the extractors and leaks let it out.
        float peak = PeakPressure(p, v0, w, seatAt, out float riseS);
        // Sabine: the cabin's bottom end dies away as its absorption allows.
        float t60 = 55.3f * p.CabinVolumeM3 / (C0 * p.CabinAbsorption * p.CabinSurfaceM2);
        return new CarDoorClosing(m, k, w, 0f, halfAt, seatAt, seatAt + bounceHalf, seatAt + 2f * bounceHalf, bounceHalf,
                                  touchDb, halfDb, seatDb, reboundDb, riseS, t60, peak, latches);
    }

    /// <summary>The cabin's pressure from a control-volume balance: dp/dt = gamma P0 / V (inflow - outflow), the inflow the
    /// pushed volume over the stroke (shaped as the door's speed on the seal), the outflow an orifice, Q = A sqrt(2 p / rho)
    /// (US 6,081,654's model: volume, extractor and leak area, the door's closing speed). Returns the peak and the time it
    /// peaks, from first touch.</summary>
    private static float PeakPressure(CarDoorParts p, float v0, float w, float seatAt, out float riseS)
    {
        double dt = 1e-4, pr = 0, peak = 0, tPeak = 0;
        double inflowScale = p.PushedVolumeM3 / Math.Max(1e-6, (v0 / w));    // m^3 per metre of door travel
        for (int i = 0; i < 4000; i++)
        {
            double t = i * dt;
            double v = t < seatAt ? v0 * Math.Cos(w * t) : 0.0;
            double qIn = inflowScale * v;
            double qOut = 0.6 * p.VentAreaM2 * Math.Sign(pr) * Math.Sqrt(2.0 * Math.Abs(pr) / Rho);
            pr += Gamma * P0 / p.CabinVolumeM3 * (qIn - qOut) * dt;
            if (pr > peak) { peak = pr; tPeak = t; }
        }
        riseS = (float)tPeak;
        return (float)peak;
    }

    /// <summary>Renders one, normalised to a peak of one, as <see cref="CarDoor.Render"/> does: the same noise, the same
    /// bands, so what differs from the approved door is what the parts make of the leaf and the cabin.</summary>
    public static float[] Render(bool closing, CarDoorParts p, int sampleRate, int seed)
    {
        var rng = new Random(seed);
        float sr = sampleRate;
        int n = (int)((closing ? 1.15f : 0.95f) * sr);
        var band = CarDoor.BandNoise(n, sr, rng);
        var outp = new float[n];
        const int Bands = 9;
        float Centre(int b) => MathF.Sqrt(CarDoor.Edges[b] * CarDoor.Edges[b + 1]);
        float Gain(float db) => MathF.Pow(10f, db / 20f);
        float SkinT60(int b)
        {
            float f = Centre(b);
            float eta = p.SkinLoss500 * MathF.Pow(f / 500f, p.SkinLossSlope);
            return MathF.Min(p.SkinT60MaxS, 2.2f / (eta * f));
        }

        if (closing)
        {
            var c = Close(p);
            // The leaf's momentum against the economy car's: a heavier or faster leaf strikes harder, in proportion.
            float scale = 20f * MathF.Log10(Momentum(p) / Momentum(CarDoorParts.Economy));
            float t0 = 0.005f;
            // Seating strikes full, the touch the same; a leaf that does not latch comes back off the seal with no seating.
            var hits = new List<(float At, float Db)> { (c.TouchAt, c.TouchDb), (c.HalfLatchAt, c.HalfLatchDb) };
            if (c.Latches) { hits.Add((c.SeatingAt, c.SeatingDb)); hits.Add((c.ReboundAt, c.ReboundDb)); }
            foreach (var (at, db) in hits)
                for (int b = 0; b < Bands; b++)
                    CarDoor.AddHit(outp, band[b], sr, t0 + at, SkinT60(b), Gain(scale + db + p.SeatingSpectrum[b]));
            // The cabin: pressure's own peak against the economy car's sets the level, the stroke time its rise.
            float pressureDb = 20f * MathF.Log10(c.PeakPressurePa / Close(CarDoorParts.Economy).PeakPressurePa);
            for (int b = 0; b < 3; b++)
                AddSwell(outp, band[b], sr, t0, c.BoomRiseS, c.BoomT60S, Gain(p.BoomDb[b] + pressureDb));
            // After the bounces, the loose trim knocks: the first as the bounce's next half cycle.
            float tt = c.SettleAt;
            foreach (float step in p.SettleSteps)
            {
                for (int b = 0; b < Bands; b++)
                    CarDoor.AddHit(outp, band[b], sr, t0 + tt, MathF.Min(0.15f, 0.08f * MathF.Sqrt(500f / Centre(b))),
                                   Gain(scale + step + p.SettleDb + p.SeatingSpectrum[b] - p.SettleTilt * b));
                tt += 0.04f + 0.08f * (float)rng.NextDouble();
            }
        }
        else
        {
            float lead = p.HandleStrokeM / p.HandleSpeed;
            float t0 = lead + 0.01f;
            float tt = t0 - lead;
            foreach (float step in p.HandleSteps)
            {
                for (int b = 0; b < Bands; b++)
                    CarDoor.AddHit(outp, band[b], sr, tt, p.HandleT60, Gain(step + p.HandleDb + p.HandleSpectrum[b]));
                tt += 0.015f + 0.02f * (float)rng.NextDouble();
            }
            foreach (var (at, db) in new[] { (0f, 0f), (p.UnlatchGapS, -6f) })
                for (int b = 0; b < Bands; b++)
                    CarDoor.AddHit(outp, band[b], sr, t0 + at, MathF.Min(0.3f, p.UnlatchT60 * MathF.Pow(500f / Centre(b), 0.4f)), Gain(db + p.UnlatchSpectrum[b]));
            // The check strap's first detent, when the swing reaches its angle.
            float detentAt = p.DetentAngleRad / p.OpenSwingRadPerS;
            for (int b = 0; b < Bands; b++)
                CarDoor.AddHit(outp, band[b], sr, t0 + detentAt, MathF.Min(0.2f, p.DetentT60 * MathF.Pow(500f / Centre(b), 0.3f)), Gain(p.DetentDb + p.DetentSpectrum[b]));
        }

        float peak = 0f;
        foreach (float v in outp) peak = MathF.Max(peak, MathF.Abs(v));
        if (peak > 1e-9f) for (int i = 0; i < n; i++) outp[i] /= peak;
        return outp;
    }

    /// <summary>Air pushed into a closed space: a swell over <paramref name="rise"/>, then a decay.</summary>
    private static void AddSwell(float[] outp, float[] band, float sr, float at, float rise, float t60, float gain)
    {
        int a = (int)(at * sr);
        for (int i = Math.Max(0, a); i < outp.Length; i++)
        {
            float t = (i - a) / sr;
            float r = MathF.Min(1f, t / rise), s = MathF.Sin(0.5f * MathF.PI * r);
            outp[i] += band[i] * gain * s * s * MathF.Exp(-6.9f * MathF.Max(0f, t - rise) / t60);
        }
    }
}
