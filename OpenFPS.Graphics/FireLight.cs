using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// A fire's light and smoke as the picture draws them (docs/GRAPHICS.md 7.3, stage 5 step 5). The flames glow with the
/// share of the heat release that leaves as radiation, turned to lumens by a blackbody's luminous efficacy at the
/// temperature the visible light comes from; the smoke hides what is behind it by the soot across it.
/// </summary>
public static class FireLight
{
    /// <summary>
    /// The temperature the flames' visible light comes from, K. ESTIMATE: a flame's light is weighted to its hottest
    /// soot, since a blackbody's luminance climbs about as T^16 here, so it sits above McCaffrey's ~1200 K
    /// continuous-flame mean and below a candle's ~1800 K soot. The same law gives a candle (80 W, 0.35 radiated, at
    /// 1800 K) 1.4 cd against the 0.7-1 cd measured, so it holds to a factor of two. At 1500 K the colour is the
    /// orange-yellow of a wood fire.
    /// </summary>
    public const double VisibleKelvin = 1500.0;

    /// <summary>Lumens per radiated watt at <see cref="VisibleKelvin"/>.</summary>
    public static readonly double Efficacy = PlanckEfficacy(VisibleKelvin);

    /// <summary>The flames' linear sRGB colour at <see cref="VisibleKelvin"/>, its luminance 1.</summary>
    public static readonly Vector3 Colour = PlanckColour(VisibleKelvin);

    /// <summary>
    /// Mass-specific extinction of flame soot, m²/g: 8.7 ± 1.1 over the visible (Mulholland and Croarkin, Fire and
    /// Materials 24(5), 2000).
    /// </summary>
    public const double SootExtinction = 8.7;

    /// <summary>How fast a plume widens with height, its 1/e half-width per metre risen. ESTIMATE from Heskestad's
    /// plume relations (Fire Safety Journal, 1984), not confirmed against the paper.</summary>
    public const double PlumeSpread = 0.12;

    /// <summary>The lumens a fire radiating <paramref name="radiatedKw"/> sends out.</summary>
    public static double Lumens(double radiatedKw) => 1000.0 * radiatedKw * Efficacy;

    /// <summary>A light of <paramref name="lumens"/> shining the same every way, in candela.</summary>
    public static double Candela(double lumens) => lumens / (4.0 * Math.PI);

    /// <summary>The luminance of flames of <paramref name="surfaceM2"/> sending out <paramref name="lumens"/>, cd/m²:
    /// a diffuse surface's lumens over pi times its area.</summary>
    public static double Luminance(double lumens, double surfaceM2) => lumens / (Math.PI * Math.Max(1e-4, surfaceM2));

    /// <summary>How far a fire's light is drawn, m: where its inverse square falls to <see cref="Lamp.FadeLux"/>.</summary>
    public static double FalloffMetres(double candela) => Math.Sqrt(candela / Lamp.FadeLux);

    /// <summary>
    /// The optical depth through a plume's middle: soot leaving at <paramref name="sootGramsPerSecond"/>, carried at
    /// <paramref name="speed"/> m/s in a Gaussian profile of 1/e half-width <paramref name="halfWidth"/>, is m / (u pi
    /// b²) g/m³ on its axis, and a line through the axis crosses sqrt(pi) b of that.
    /// </summary>
    public static double SmokeDepth(double sootGramsPerSecond, double speed, double halfWidth)
        => SootExtinction * sootGramsPerSecond / (Math.Sqrt(Math.PI) * Math.Max(0.1, speed) * Math.Max(0.05, halfWidth));

    /// <summary>
    /// A blackbody's luminous efficacy, lumens per watt of all it radiates: 683 times its spectrum weighted by the
    /// eye's photopic curve, over sigma T⁴ / pi.
    /// </summary>
    public static double PlanckEfficacy(double kelvin)
    {
        var (_, y, _) = PlanckXyz(kelvin);
        const double sigma = 5.670374419e-8;
        return 683.0 * y / (sigma * Math.Pow(kelvin, 4) / Math.PI);
    }

    /// <summary>
    /// A blackbody's linear sRGB colour with its luminance at 1, from its spectrum itself, so it holds below the
    /// 1667 K the spline in <see cref="ColourTemperature"/> stops at. Negative channels (outside sRGB) are clipped.
    /// </summary>
    public static Vector3 PlanckColour(double kelvin)
    {
        var (bx, by, bz) = PlanckXyz(kelvin);
        double x = bx / by, z = bz / by;
        double r = Math.Max(0.0, 3.2406 * x - 1.5372 - 0.4986 * z);
        double g = Math.Max(0.0, -0.9689 * x + 1.8758 + 0.0415 * z);
        double b = Math.Max(0.0, 0.0557 * x - 0.2040 + 1.0570 * z);
        double luminance = 0.2126 * r + 0.7152 * g + 0.0722 * b;
        return new Vector3((float)(r / luminance), (float)(g / luminance), (float)(b / luminance));
    }

    // Planck's radiance weighted by the CIE 1931 observer from 360 to 830 nm, a nanometre a step, per steradian: the
    // observer by Wyman, Sloan and Shirley's multi-lobe fit (JCGT 2(2), 2013), within a few per cent of the table.
    private static (double X, double Y, double Z) PlanckXyz(double kelvin)
    {
        const double h = 6.62607015e-34, c = 2.99792458e8, k = 1.380649e-23;
        double sx = 0, sy = 0, sz = 0;
        for (int nm = 360; nm <= 830; nm++)
        {
            double l = nm * 1e-9;
            double radiance = 2.0 * h * c * c / Math.Pow(l, 5) / (Math.Exp(h * c / (l * k * kelvin)) - 1.0) * 1e-9;
            sx += radiance * (1.056 * Lobe(nm, 599.8, 37.9, 31.0) + 0.362 * Lobe(nm, 442.0, 16.0, 26.7)
                              - 0.065 * Lobe(nm, 501.1, 20.4, 26.2));
            sy += radiance * (0.821 * Lobe(nm, 568.8, 46.9, 40.5) + 0.286 * Lobe(nm, 530.9, 16.3, 31.1));
            sz += radiance * (1.217 * Lobe(nm, 437.0, 11.8, 36.0) + 0.681 * Lobe(nm, 459.0, 26.0, 13.8));
        }
        return (sx, sy, sz);
    }

    private static double Lobe(double nm, double mean, double below, double above)
    {
        double t = (nm - mean) / (nm < mean ? below : above);
        return Math.Exp(-0.5 * t * t);
    }
}
