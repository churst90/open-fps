using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// The sun's light on the ground (docs/GRAPHICS.md, stage 3 step 1): its illuminance and colour from its apparent
/// height through a clear atmosphere. The figures and the atmosphere are the U.S. Naval Observatory's
/// (Janiczek and DeYoung, "Computer Programs for Sun and Moon Illuminance with Contingent Tables and Diagrams",
/// USNO Circular 171, 1987, public domain). All the functions are pure, so a test checks them against the
/// circular's printed values.
/// </summary>
public static class Sunlight
{
    /// <summary>The circular's clear-atmosphere top: the horizontal illuminance at the top of the air, lux
    /// (133 775 in the program, which prints 123 786 lux for a sun at 90 degrees).</summary>
    public const double TopOfAtmosphereLux = 133_775.0;

    /// <summary>How much haze is in the clear sky this stage draws, in the turbidity of Preetham, Shirley and
    /// Smits (1999). 2.5 is a clear day: the review of that model (Zotti, Wilkie and Purgathofer, WSCG 2007)
    /// finds the CIE's clear-sky distribution best matched at 2.3 to 2.5, and the model was fitted for 2 to 6.</summary>
    public const double ClearSkyTurbidity = 2.5;

    private const double Rad = Math.PI / 180.0;

    /// <summary>The three wavelengths, micrometres, standing for the eye's red, green and blue: near the
    /// dominant wavelengths of the sRGB primaries.</summary>
    internal static readonly double[] WavelengthsUm = { 0.600, 0.550, 0.450 };

    /// <summary>
    /// The sun's direct illuminance on a surface facing it, lux, for its apparent height in degrees: the
    /// circular's direct term at that height. Filament applies the cosine to the surface, so this is the light
    /// to give its sun.
    /// </summary>
    public static double DirectNormalLux(double elevationDegrees)
        => TopOfAtmosphereLux * DirectTransmission(elevationDegrees);

    /// <summary>
    /// The sun's and the sky's illuminance together on a level surface, lux, for the sun's apparent height:
    /// the circular's printed figure (123 786 lux at 90 degrees, 697 at 0, 0.028 at -10).
    /// </summary>
    public static double HorizontalLux(double elevationDegrees)
        => TopOfAtmosphereLux * AtmosphericFactor(elevationDegrees);

    /// <summary>The sky's share of <see cref="HorizontalLux"/>, lux, without the night sky's background: what the
    /// sun does not send straight down. The twilight's fall uses this ratio.</summary>
    public static double TwilightLux(double elevationDegrees)
    {
        double h = elevationDegrees * Rad;
        double direct = Math.Exp(-0.21 * ModifiedAirMass(elevationDegrees)) * Math.Sin(h);
        return TopOfAtmosphereLux * Math.Max(0.0, AtmosphericFactor(elevationDegrees) - direct);
    }

    /// <summary>
    /// The sky's light on a level surface, lux, the one figure for it (docs/GRAPHICS.md, "Sky light, as built"): the
    /// clear sky's diffuse illuminance (<see cref="ClearSkyDiffuse"/>, Bird and Hulstrom with Perez's efficacy) from
    /// <see cref="ClearSkyDiffuse.FloorDegrees"/> up, and below that the USNO's own fall (<see cref="TwilightLux"/>)
    /// scaled to meet it, plus the natural night sky. The sky cube, the exposure meter, the photocells and the
    /// first frame's sky all read this and nothing else.
    /// </summary>
    public static double SkyHorizontalLux(double elevationDegrees)
    {
        double floor = ClearSkyDiffuse.FloorDegrees;
        double day = elevationDegrees >= floor
            ? ClearSkyDiffuse.HorizontalLux(elevationDegrees)
            : ClearSkyDiffuse.HorizontalLux(floor) * TwilightLux(elevationDegrees) / TwilightLux(floor);
        return day + NightSkyLux;
    }

    /// <summary>The light on the open ground, lux: the sun's direct normal illuminance times the sine of its height,
    /// plus <see cref="SkyHorizontalLux"/>. What a street light's photocell reads.</summary>
    public static double GroundLux(double elevationDegrees)
        => DirectNormalLux(elevationDegrees) * Math.Max(0.0, Math.Sin(elevationDegrees * Rad)) + SkyHorizontalLux(elevationDegrees);

    /// <summary>The night sky's horizontal illuminance with the moon down, lux: a dark site's 22 magnitudes a
    /// square arcsecond (2e-4 cd/m2, Cinzano, Falchi and Elvidge, Mon. Not. R. Astron. Soc. 328, 2001) over the
    /// half of the sky a level surface sees.</summary>
    public const double NightSkyLux = 2e-4 * Math.PI;

    /// <summary>
    /// The sun's linear colour for its apparent height, with the luminance (0.2126 R + 0.7152 G + 0.0722 B) held
    /// at 1: reddened by the air mass along the light's way (Kasten and Young, Applied Optics 28, 1989) through
    /// Rayleigh scattering (Hansen and Travis, J. Atmos. Sci. 31, 1974) and the clear sky's haze, whose optical
    /// depth at 550 nm is the turbidity's share of the molecules' ((T - 1) times it, as turbidity is defined).
    /// </summary>
    public static Vector3 Color(double elevationDegrees)
    {
        double airMass = AirMass(elevationDegrees);
        double tauMolecules = RayleighOpticalDepth(0.550);
        double tauHaze = (ClearSkyTurbidity - 1.0) * tauMolecules;
        var c = new double[3];
        for (int i = 0; i < 3; i++)
        {
            double tau = RayleighOpticalDepth(WavelengthsUm[i]) + tauHaze * Math.Pow(WavelengthsUm[i] / 0.550, -1.3);
            c[i] = Math.Exp(-tau * airMass);
        }
        double luminance = 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
        if (!(luminance > 0)) return new Vector3(1f, 0f, 0f);
        return new Vector3((float)(c[0] / luminance), (float)(c[1] / luminance), (float)(c[2] / luminance));
    }

    /// <summary>Relative air mass along a line at an apparent height in degrees: Kasten and Young's formula
    /// (Applied Optics 28, 1989), 1 at the zenith and about 38 at the horizon. Below the horizon it grows
    /// without meaning (the sun is not seen), so it is held at -1 degree's value.</summary>
    public static double AirMass(double elevationDegrees)
    {
        double h = Math.Max(elevationDegrees, -1.0);
        return 1.0 / (Math.Sin(h * Rad) + 0.50572 * Math.Pow(h + 6.07995, -1.6364));
    }

    /// <summary>The circular's atmospheric factor for a height in degrees: its direct and diffuse terms.</summary>
    internal static double AtmosphericFactor(double elevationDegrees)
    {
        double h = elevationDegrees * Rad;
        double u = Math.Sin(h);
        double m = ModifiedAirMass(elevationDegrees);
        return Math.Exp(-0.21 * m) * u + 0.0289 * Math.Exp(-0.042 * m) * (1.0 + (h + Math.PI / 2.0) * u);
    }

    /// <summary>The circular's air mass for its exponential, after its fit of Bemporad's values.</summary>
    internal static double ModifiedAirMass(double elevationDegrees)
    {
        double h = elevationDegrees * Rad;
        double u = Math.Sin(h);
        const double X = 753.66156;   // the circular's curvature constant (Appendix B, ATMOS)
        double s = Math.Asin(X * Math.Cos(h) / (X + 1.0));
        return X * (Math.Cos(s) - u) + Math.Cos(s);
    }

    /// <summary>The direct term's transmission through the circular's air mass.</summary>
    internal static double DirectTransmission(double elevationDegrees)
        => Math.Exp(-0.21 * ModifiedAirMass(elevationDegrees));

    /// <summary>Rayleigh optical depth at sea level for a wavelength in micrometres (Hansen and Travis 1974).</summary>
    internal static double RayleighOpticalDepth(double wavelengthUm)
    {
        double inverse = 1.0 / (wavelengthUm * wavelengthUm);
        return 0.008569 * inverse * inverse * (1.0 + 0.0113 * inverse + 0.00013 * inverse * inverse);
    }
}

/// <summary>
/// The moon's light on the ground (docs/GRAPHICS.md, stage 3 step 1): the U.S. Naval Observatory's law
/// (Janiczek and DeYoung, USNO Circular 171, 1987) for its apparent height, illuminated fraction and distance.
/// The phase function is Lumme and Bowell's (Astron. J. 86, 1981) as the circular uses it. Pure functions.
/// </summary>
public static class Moonlight
{
    /// <summary>The moon's mean distance, km (Meeus, Astronomical Algorithms, 2nd ed., the lunar series' mean).</summary>
    public const double MeanDistanceKm = 385_000.56;

    /// <summary>
    /// The moon's illuminance on a level surface, lux, for its apparent height in degrees, its illuminated
    /// fraction (0 new to 1 full) and its distance in km. The circular prints 0.0317 lux for a 97 per cent moon
    /// 18 degrees up, and 0.020 for a 79 per cent one 24 degrees up.
    /// </summary>
    public static double HorizontalLux(double elevationDegrees, double illuminated, double distanceKm)
    {
        double p = Phase(elevationDegrees, illuminated);
        return p * Sunlight.AtmosphericFactor(elevationDegrees) * DistanceFactor(distanceKm);
    }

    /// <summary>The moon's direct illuminance on a surface facing it, lux, for Filament's directional light.</summary>
    public static double DirectNormalLux(double elevationDegrees, double illuminated, double distanceKm)
        => Phase(elevationDegrees, illuminated) * Sunlight.DirectTransmission(elevationDegrees) * DistanceFactor(distanceKm);

    /// <summary>The moon's linear colour: reflected sunlight, reddened by the same air as the sun.</summary>
    public static Vector3 Color(double elevationDegrees) => Sunlight.Color(elevationDegrees);

    /// <summary>The circular's phase and brightness term: Lumme and Bowell's opposition surge and the
    /// Lommel-Seeliger disc, with the circular's fit of 0.418 for a full moon.</summary>
    private static double Phase(double elevationDegrees, double illuminated)
    {
        double e = Math.Acos(Math.Clamp(1.0 - 2.0 * illuminated, -1.0, 1.0));   // radians from the sun
        double p = 0.892 * Math.Exp(-3.343 / Math.Pow(Math.Tan(e / 2.0), 0.632)) + 0.0344 * (Math.Sin(e) - e * Math.Cos(e));
        return 0.418 * p / (1.0 - 0.005 * Math.Cos(e) - 0.03 * Math.Sin(elevationDegrees * Math.PI / 180.0));
    }

    /// <summary>Illuminance falls with the square of the distance, about a mean-distance moon.</summary>
    private static double DistanceFactor(double distanceKm)
    {
        if (!(distanceKm > 0)) return 1.0;
        double r = MeanDistanceKm / distanceKm;
        return r * r;
    }
}

/// <summary>
/// The sun's or the moon's light as the picture needs it (docs/GRAPHICS.md, stage 3 step 1): which body travels
/// in which direction, in lux and colour. The host fills it from <see cref="OpenFPS.Astronomy"/>; the picture
/// only applies it.
/// </summary>
public sealed record SkyLight(Vector3 SunTo, double SunLux, Vector3 SunColor,
                               Vector3 MoonTo, double MoonLux, Vector3 MoonColor)
{
    /// <summary>Filament has one shadowed sun. The moon takes it when it sends more light than the sun, which
    /// is the case once the sun is below the horizon far enough; the rule is in <see cref="To"/>.</summary>
    public bool MoonIsTheLight => MoonLux > SunLux;

    /// <summary>The body that lights the scene: the brighter of the two, so the moon takes over at night.</summary>
    public Vector3 To => MoonIsTheLight ? MoonTo : SunTo;

    /// <summary>The lighting body's direct illuminance, lux.</summary>
    public double Lux => MoonIsTheLight ? MoonLux : SunLux;

    /// <summary>The lighting body's linear colour, its luminance 1.</summary>
    public Vector3 Color => MoonIsTheLight ? MoonColor : SunColor;
}
