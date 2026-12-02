namespace OpenFPS.Sound.Core.Engine;

/// <summary>
/// A starting system as a circuit: the battery's open-circuit voltage behind its own resistance and the
/// cables', driving a DC motor whose resistance, flux law and losses are fitted to its two bench tests.
/// The current is whatever the back-EMF leaves, so a compression slows the motor, the current rises and the
/// battery sags, and the cranking speed is where the motor's torque meets the engine's. Speeds, torques and
/// the armature's inertia are at the pinion; the engine reflects them through its ring gear.
/// Sources and rules: docs/STARTERS_AND_FUEL.md.
/// </summary>
internal sealed class StarterMotor
{
    /// <summary>A measured starter's two bench tests: no-load volts, amperes and pinion rpm; lock volts,
    /// amperes and pinion torque; and its rating, kW.</summary>
    private readonly record struct Bench(float V0, float I0, float N0, float VL, float IL, float TL, float Kw);

    // The 1.4 kW gear-reduction starter of the 2000 Chevrolet Tracker (its shop manual's limits).
    private static readonly Bench MagnetReference = new(11f, 90f, 3000f, 4f, 980f, 23f, 1.4f);
    // The 1954 Cadillac's Delco-Remy direct-drive starter, 12 V. Its rating is not given: it is placed on
    // the magnet starter's scale by the peak power both give on one battery (Yardstick).
    private static readonly Bench FieldReference = new(10.1f, 95f, 3500f, 5.2f, 460f, 14.9f, float.NaN);

    /// <summary>A pinion's no-load speed by drive, rpm, for a starter known only by its rating: the
    /// Cadillac's direct drive, Chrysler's offset reduction (1950-2450), the Tracker's planetary.</summary>
    private static float PinionRpm(StarterDrive d) => d switch
    {
        StarterDrive.Direct => 3500f,
        StarterDrive.OffsetReduction => 2200f,
        _ => 3000f,
    };

    /// <summary>Ring gear over pinion, and armature over pinion.</summary>
    public readonly float Ratio, Reduction;
    public readonly float RatedKw;
    public readonly StarterDrive Drive;
    /// <summary>The armature's inertia seen at the pinion, kg m^2.</summary>
    public readonly float InertiaAtPinion;
    /// <summary>The battery bank's open-circuit volts, and the source's resistance (battery and cables), ohms.</summary>
    public readonly float Ocv, SourceOhms;
    /// <summary>The pinion's free speed on this battery, rad/s.</summary>
    public readonly float FreeOmega;
    /// <summary>The current and the volts at the motor's terminal, this sample.</summary>
    public float Amps { get; private set; }
    public float Volts { get; private set; }

    private readonly StarterField _field;
    private readonly float _r, _c, _sat, _demag, _k0, _v0, _loss0, _omega0;

    public StarterMotor(EngineProfile e)
    {
        var s = e.Starting;
        Drive = s.Drive;
        _field = s.Field;
        Ratio = (float)s.RingTeeth / Math.Max(1, s.PinionTeeth);
        Reduction = s.ReductionRatio > 0f ? s.ReductionRatio
            : s.Drive switch { StarterDrive.Direct => 1f, StarterDrive.OffsetReduction => 3.5f, _ => 4.5f };
        RatedKw = s.RatedKw > 0f ? s.RatedKw : RuleKw(e);

        Bench b;
        if (s.NoLoadVolts > 0f && s.NoLoadAmps > 0f && s.NoLoadPinionRpm > 0f && s.LockVolts > 0f && s.LockAmps > 0f && s.LockNm > 0f)
            b = new(s.NoLoadVolts, s.NoLoadAmps, s.NoLoadPinionRpm, s.LockVolts, s.LockAmps, s.LockNm, RatedKw);
        else
        {
            // Scaled from the measured starter of its field: currents with the rating, the pinion's speed by
            // the drive, the lock torque with power over speed. Volts stay: both run on twelve.
            var r = s.Field == StarterField.PermanentMagnet ? MagnetReference : FieldReference;
            float refKw = float.IsNaN(r.Kw) ? MagnetReference.Kw * Yardstick(r, s.Field) / Yardstick(MagnetReference, StarterField.PermanentMagnet) : r.Kw;
            float k = RatedKw / refKw, n = PinionRpm(s.Drive);
            b = new(r.V0, r.I0 * k, n, r.VL, r.IL * k, r.TL * k * r.N0 / n, RatedKw);
        }
        (_r, _c, _sat, _demag, _k0, _v0, _loss0, _omega0) = Fit(b, _field);

        // Lead-acid: 12.6 V full and about 11.9 flat at rest; the resistance from the cold-cranking rating
        // (SAE J537: the current held 30 s at -18 C down to 7.2 V) and halving from -18 to 20 C.
        int n2 = Math.Max(1, s.Batteries);
        float cca = s.BatteryCca > 0f ? s.BatteryCca : RuleCca(e) / n2;
        float rCold = (12.6f - 7.2f) / cca;
        float rBattery = rCold * MathF.Pow(2f, -(s.TemperatureC + 18f) / 38f) / n2;
        Ocv = 11.9f + 0.7f * Math.Clamp(s.StateOfCharge, 0f, 1f);
        SourceOhms = rBattery + (s.CableMilliohms > 0f ? s.CableMilliohms : 1f) * 1e-3f;
        // Armatures are alike in shape: torque goes with the volume, inertia with the fifth power of size.
        // The Tracker's armature (5.1 N m at lock through 4.5:1) is taken as 1.5e-4 kg m^2, an estimate.
        float jArm = s.ArmatureKgM2 > 0f ? s.ArmatureKgM2 : 1.5e-4f * MathF.Pow(b.TL / Reduction / 5.1f, 5f / 3f);
        InertiaAtPinion = jArm * Reduction * Reduction;
        FreeOmega = _omega0 * MathF.Max(0.1f, (Ocv - b.I0 * (_r + SourceOhms)) / MathF.Max(0.1f, b.V0 - b.I0 * _r));
    }

    /// <summary>A starter's rating by the engine's size, kW: about 1 for a small four, 2 for a big V8, 6 or
    /// more for a bus diesel (Pearson, Diesel Engine Starting Systems).</summary>
    public static float RuleKw(EngineProfile e) => e.Fuel == FuelType.Diesel
        ? MathF.Max(2f, 0.6f * e.DisplacementLitres)
        : MathF.Max(0.8f, 1f + 0.23f * (e.DisplacementLitres - 1.6f));

    /// <summary>Cold-cranking amperes for the whole bank by the engine's size: 460 for a 1.6 litre car, 870
    /// for a 7.4 litre V8, two batteries' 1500 for a 6.7 litre diesel pickup, three's 3300 for a 15 litre truck.</summary>
    public static float RuleCca(EngineProfile e) => e.Fuel == FuelType.Diesel
        ? 220f * e.DisplacementLitres
        : 350f + 70f * e.DisplacementLitres;

    /// <summary>
    /// The motor from its tests. The lock test gives the resistance (nothing turns, so all the volts are
    /// across it) and the flux at heavy current; the no-load test the flux at light current, from the back-EMF,
    /// and the losses, which take all its torque. A series field's flux grows with current and saturates,
    /// I/(I + I_s); a magnet's falls as the armature's own field pushes back, 1 - I/I_d. Two points fit either.
    /// </summary>
    private static (float r, float c, float sat, float demag, float k0, float v0, float loss0, float omega0) Fit(Bench b, StarterField f)
    {
        float r = b.VL / b.IL;
        float omega0 = b.N0 * MathF.Tau / 60f;
        float k0 = MathF.Max(1e-5f, (b.V0 - b.I0 * r) / omega0);
        float kL = b.TL / b.IL;
        float ratio = kL / k0;
        float c = k0, sat = 0f, demag = 0f;
        if (f != StarterField.PermanentMagnet && ratio > 1.0001f && ratio * b.I0 < b.IL)
        {
            sat = b.I0 * b.IL * (1f - ratio) / (ratio * b.I0 - b.IL);
            c = kL * (b.IL + sat) / b.IL;
        }
        else if (ratio < 0.9999f)
        {
            demag = (b.IL - ratio * b.I0) / (1f - ratio);
            c = k0 / (1f - b.I0 / demag);
        }
        return (r, c, sat, demag, k0, b.V0, k0 * b.I0, omega0);
    }

    /// <summary>The flux constant at this current and terminal voltage, V s/rad (= N m/A).</summary>
    private float Flux(float i, float vt)
    {
        float k = _sat > 0f ? _c * i / (i + _sat)
                : _demag > 0f ? _c * MathF.Max(0.05f, 1f - i / _demag)
                : _c;
        // A compound motor's shunt coil holds the flux it has at no load, as the supply holds its volts.
        if (_field == StarterField.Compound) k = MathF.Max(k, _k0 * vt / _v0);
        return k;
    }

    /// <summary>Brushes, bearings and windage: all the no-load test's torque, half of it fixed and half rising with speed (estimated split).</summary>
    private float Loss(float omega) => _loss0 * (0.5f + 0.5f * MathF.Abs(omega) / _omega0);

    /// <summary>
    /// The torque at the pinion with the pinion at <paramref name="omega"/>, rad/s, net of the motor's losses;
    /// <paramref name="powered"/> false is the solenoid open, the losses alone. Solves the circuit for the current
    /// (the inductance is a millisecond and left out) by Newton's method from the last sample's.
    /// </summary>
    public float Torque(float omega, bool powered)
    {
        float loss = Loss(omega) * (omega > 0f ? 1f : 0f);
        if (!powered) { Amps = 0f; Volts = Ocv; return -loss; }
        float rt = _r + SourceOhms;
        float i = Amps > 0f ? Amps : Ocv / rt;
        for (int k = 0; k < 5; k++)
        {
            float f = i * rt + Flux(i, Ocv - i * SourceOhms) * omega - Ocv;
            float f1 = (i + 1f) * rt + Flux(i + 1f, Ocv - (i + 1f) * SourceOhms) * omega - Ocv;
            float d = f1 - f;
            if (d <= 0f) break;
            i = MathF.Max(0f, i - f / d);
        }
        Amps = i;
        Volts = Ocv - i * SourceOhms;
        float t = Flux(i, Volts) * i - loss;
        return omega <= 0f ? MathF.Max(0f, t) : t;
    }

    /// <summary>The peak shaft power on a common battery (12.6 V behind 5 mOhm), W: a scale on which two
    /// starters' tests can be compared when one has no rating.</summary>
    private static float Yardstick(Bench b, StarterField f)
    {
        var (r, c, sat, demag, k0, v0, loss0, omega0) = Fit(b, f);
        float best = 0f;
        for (int j = 1; j < 200; j++)
        {
            float w = omega0 * 1.5f * j / 200f;
            float i = 12.6f / (r + 0.005f);
            for (int k = 0; k < 30; k++)
            {
                float flux = sat > 0f ? c * i / (i + sat) : demag > 0f ? c * MathF.Max(0.05f, 1f - i / demag) : c;
                i = MathF.Max(0f, i + 0.5f * ((12.6f - flux * w) / (r + 0.005f) - i));
            }
            float fl = sat > 0f ? c * i / (i + sat) : demag > 0f ? c * MathF.Max(0.05f, 1f - i / demag) : c;
            best = MathF.Max(best, (fl * i - loss0 * (0.5f + 0.5f * w / omega0)) * w);
        }
        return best;
    }
}
