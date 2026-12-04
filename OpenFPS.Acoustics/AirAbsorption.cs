namespace OpenFPS.Acoustics;

/// <summary>
/// The air's own law: absorption by molecular relaxation of oxygen and nitrogen, ISO 9613-1's pure-tone
/// formula, above all set by the water in the air. Indoors too. No excess for obstacles, which are modelled
/// on their own. See docs/CLIENT_NOTES.md, "Air absorption: what ISO 9613-1 replaced".
/// </summary>
public static class AirAbsorption
{
    /// <summary>
    /// Absorption of sound in air, dB per metre, by ISO 9613-1.
    /// </summary>
    /// <param name="frequency">Hz.</param>
    /// <param name="temperatureC">Air temperature, °C.</param>
    /// <param name="relativeHumidity">0..1.</param>
    /// <param name="pressureMillibars">Ambient pressure, mbar (hPa).</param>
    public static float AttenuationDbPerMetre(float frequency, float temperatureC, float relativeHumidity,
                                              float pressureMillibars = 1013.25f)
    {
        double f = Math.Max(1.0, frequency);
        double t = Math.Clamp(temperatureC, -40f, 50f) + 273.15;
        const double t0 = 293.15, t01 = 273.16, pr = 101.325;
        double pa = Math.Clamp(pressureMillibars, 500f, 1100f) / 10.0;          // kPa
        double hr = Math.Clamp(relativeHumidity, 0.001f, 1f) * 100.0;           // percent
        // Molar concentration of water vapour, from the saturation pressure.
        double c = -6.8346 * Math.Pow(t01 / t, 1.261) + 4.6151;
        double h = hr * Math.Pow(10.0, c) * (pr / pa);
        // Relaxation frequencies of oxygen and nitrogen.
        double frO = (pa / pr) * (24.0 + 4.04e4 * h * (0.02 + h) / (0.391 + h));
        double frN = (pa / pr) * Math.Pow(t / t0, -0.5) * (9.0 + 280.0 * h * Math.Exp(-4.170 * (Math.Pow(t / t0, -1.0 / 3.0) - 1.0)));
        double alpha = 8.686 * f * f * (1.84e-11 * (pr / pa) * Math.Sqrt(t / t0)
                     + Math.Pow(t / t0, -2.5) * (0.01275 * Math.Exp(-2239.1 / t) / (frO + f * f / frO)
                                               + 0.1068 * Math.Exp(-3352.0 / t) / (frN + f * f / frN)));
        return (float)alpha;
    }

    /// <summary>
    /// What the air takes off a sound over <paramref name="distance"/> metres, dB (positive), in the
    /// diffraction model's three bands (<see cref="Diffraction.LowBandHz"/> and its siblings), so the
    /// pipeline agrees on what "the high band" is.
    /// </summary>
    /// <param name="distance">Metres.</param>
    /// <param name="humidity">Relative humidity, 0..1.</param>
    /// <param name="temperatureC">Air temperature, °C.</param>
    /// <param name="airPressureMillibars">Ambient pressure, mbar; unset (0) means standard.</param>
    /// <param name="multiplier">The map's AirAbsorptionMultiplier: 1 is the standard atmosphere; an
    /// unset (zero) field means 1, not "none".</param>
    public static (float Low, float Mid, float High) LossDb(float distance, float humidity, float temperatureC,
                                                            float airPressureMillibars, float multiplier = 1f)
    {
        float d = MathF.Max(0f, distance);
        float m = multiplier > 0.01f ? multiplier : 1.0f;
        float p = airPressureMillibars > 1f ? airPressureMillibars : 1013.25f;
        return (AttenuationDbPerMetre(Diffraction.LowBandHz, temperatureC, humidity, p) * d * m,
                AttenuationDbPerMetre(Diffraction.MidBandHz, temperatureC, humidity, p) * d * m,
                AttenuationDbPerMetre(Diffraction.HighBandHz, temperatureC, humidity, p) * d * m);
    }
}
