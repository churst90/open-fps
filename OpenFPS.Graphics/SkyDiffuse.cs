namespace OpenFPS.Graphics;

/// <summary>
/// The light a clear daytime sky sheds on a level surface, lux (docs/GRAPHICS.md, "Sky light, as built"): the one
/// figure the sky cube, the exposure meter and the street lights' photocells all read, through
/// <see cref="Sunlight.SkyHorizontalLux"/>. It is the diffuse irradiance of Bird and Hulstrom's clear-sky model
/// (SERI/TR-642-761, 1981, a U.S. government report, free from NREL) times the diffuse luminous efficacy of Perez
/// et al. (Solar Energy 44, 1990, as Radiance's gendaylit uses it). The haze comes from the one turbidity of
/// <see cref="Sunlight.ClearSkyTurbidity"/>, so it is the same air the sun's colour and the sky cube are made in. Pure.
/// </summary>
public static class ClearSkyDiffuse
{
    /// <summary>The solar constant Bird and Hulstrom use, W/m2.</summary>
    public const double SolarConstant = 1367.0;

    /// <summary>The model's own ozone column, atm-cm, and precipitable water, cm: Bird and Hulstrom's example values.</summary>
    public const double OzoneCm = 0.3, WaterCm = 1.5;

    /// <summary>The ratio of forward to total scattering by the haze, Bird and Hulstrom's 0.85.</summary>
    public const double ForwardScatter = 0.85;

    /// <summary>The model is fitted for a sun above this height, degrees; below it Sunlight carries the USNO's fall on.</summary>
    public const double FloorDegrees = 3.0;

    /// <summary>Perez's diffuse efficacy coefficients by clearness bin (a, b, c, d of
    /// a + b w + c cos Z + d ln(brightness), w the precipitable water in cm); the bins' edges are in <see cref="BinOf"/>.</summary>
    private static readonly double[] EffA = { 97.24, 107.22, 104.97, 102.39, 100.71, 106.42, 141.88, 152.23 };
    private static readonly double[] EffB = { -0.46, 1.15, 2.96, 5.59, 5.94, 3.83, 1.90, 0.35 };
    private static readonly double[] EffC = { 12.00, 0.59, -5.53, -13.95, -22.75, -36.15, -53.24, -45.27 };
    private static readonly double[] EffD = { -8.91, -3.95, -8.77, -13.90, -23.74, -28.83, -14.03, -7.98 };

    private static readonly double[] BinEdges = { 1.065, 1.230, 1.500, 1.950, 2.800, 4.500, 6.200 };

    private static int BinOf(double clearness)
    {
        int bin = 0;
        foreach (double edge in BinEdges) if (clearness >= edge) bin++;
        return bin;
    }

    /// <summary>
    /// The clear sky's diffuse illuminance on a level surface, lux, for a sun height of at least
    /// <see cref="FloorDegrees"/> degrees (lower heights are held at the floor's value).
    /// </summary>
    public static double HorizontalLux(double elevationDegrees)
    {
        double e = Math.Max(elevationDegrees, FloorDegrees);
        const double Rad = Math.PI / 180.0;
        double z = (90.0 - e) * Rad;
        double m = Sunlight.AirMass(e);

        // Bird and Hulstrom's transmittances: Rayleigh, ozone, mixed gases, water vapour, aerosol.
        double tauR = Math.Exp(-0.0903 * Math.Pow(m, 0.84) * (1.0 + m - Math.Pow(m, 1.01)));
        double xo = OzoneCm * m;
        double tauO = 1.0 - 0.1611 * xo * Math.Pow(1.0 + 139.48 * xo, -0.3035)
                      - 0.002715 * xo / (1.0 + 0.044 * xo + 0.0003 * xo * xo);
        double tauG = Math.Exp(-0.0127 * Math.Pow(m, 0.26));
        double aw = WaterCm * m;
        double tauW = 1.0 - 2.4959 * aw / (Math.Pow(1.0 + 79.034 * aw, 0.6828) + 6.385 * aw);

        // The haze's optical depths at 380 and 500 nm from the turbidity: (T - 1) times the molecules' at 550 nm,
        // with the same Angstrom exponent (1.3) the sun's colour uses.
        double tauHaze = (Sunlight.ClearSkyTurbidity - 1.0) * Sunlight.RayleighOpticalDepth(0.550);
        double t500 = tauHaze * Math.Pow(0.500 / 0.550, -1.3), t380 = tauHaze * Math.Pow(0.380 / 0.550, -1.3);
        double ta = 0.2758 * t380 + 0.35 * t500;
        double tauA = Math.Exp(-Math.Pow(ta, 0.873) * (1.0 + ta - Math.Pow(ta, 0.7088)) * Math.Pow(m, 0.9108));
        double tauAa = 1.0 - 0.1 * (1.0 - m + Math.Pow(m, 1.06)) * (1.0 - tauA);
        double tauAs = tauA / tauAa;

        double direct = 0.9662 * SolarConstant * tauR * tauO * tauG * tauW * tauA;   // W/m2 on a card facing the sun
        double diffuse = SolarConstant * Math.Cos(z) * 0.79 * tauO * tauG * tauW * tauAa
                         * (0.5 * (1.0 - tauR) + ForwardScatter * (1.0 - tauAs)) / (1.0 - m + Math.Pow(m, 1.02));

        // Perez's clearness and brightness, then the efficacy of the diffuse light in lumens a watt.
        double z3 = 1.041 * z * z * z;
        double clearness = ((diffuse + direct) / diffuse + z3) / (1.0 + z3);
        double brightness = diffuse * m / SolarConstant;
        int bin = BinOf(clearness);
        double efficacy = EffA[bin] + EffB[bin] * WaterCm + EffC[bin] * Math.Cos(z) + EffD[bin] * Math.Log(brightness);
        return diffuse * efficacy;
    }
}
