namespace OpenFPS.Graphics;

/// <summary>
/// The eye's low-light adaptation (docs/GRAPHICS.md, "Night colour, as built (2026-12-15)"): CIE 191:2010's rod
/// share for the light the eye is adapted to, which Filament's colour grading uses per pixel to shift dark tones
/// toward blue and brighten them while lamp-lit pixels keep their colour.
/// </summary>
public static class NightColour
{
    /// <summary>The mesopic range's ends, cd/m2: below 0.005 the rods alone see, above 5 the cones alone (CIE 191:2010).</summary>
    public const double MesopicLow = 0.005, MesopicHigh = 5.0;

    /// <summary>The adaptation steps: 1/16 is exact in a float and leaves at most 17 gradings to cache.</summary>
    public const int Steps = 16;

    /// <summary>
    /// How much of the rod share drives Filament's night adaptation: Cody's pick (2026-12-15) from underpass stills at
    /// a quarter, a half and all of it (blue over red in the bright quartile +14.6, +24.4 and +36.7 levels; -0.2 off).
    /// </summary>
    public const double Share = 0.25;

    /// <summary>Off for one picture (the instruments' before pictures): <see cref="Quantise(double)"/> then gives 0.</summary>
    public static bool Enabled { get; set; } = System.Environment.GetEnvironmentVariable("OPENFPS_NIGHT_COLOUR")?.ToLowerInvariant() != "off";

    /// <summary>
    /// The rods' share of vision at an adapting luminance in cd/m2: 0 above the mesopic range, 1 below it, and
    /// CIE 191:2010's MES2 coefficient 1 - m in between. The meter gives a white-normalized luminance, so the
    /// scotopic adaptation luminance is the photopic one and the closed form is exact.
    /// </summary>
    public static double Strength(double adaptingLuminance)
    {
        if (!(adaptingLuminance > MesopicLow)) return 1.0;
        if (adaptingLuminance >= MesopicHigh) return 0.0;
        double m = Math.Clamp(0.767 + 0.3334 * Math.Log10(adaptingLuminance), 0.0, 1.0);
        return 1.0 - m;
    }

    /// <summary>
    /// The rod share rounded to <see cref="Steps"/> steps of 1/16 for the grading table, which is rebuilt at each new
    /// step: at most 3.1 hundredths of a step's error, and 0 when switched off or a hair of rods.
    /// </summary>
    public static float Quantise(double strength) => Quantise(strength, Enabled);

    /// <summary>The grading step sent for a rod share: <see cref="Share"/> of it, quantised.</summary>
    public static float Amount(double strength) => Quantise(strength * Share);

    internal static float Quantise(double strength, bool enabled)
    {
        if (!enabled || !(strength > 0.0)) return 0f;
        int step = (int)Math.Clamp(Math.Floor(strength * Steps + 0.5), 0, Steps);
        return step / (float)Steps;
    }

    /// <summary>
    /// The eye's rod share moved towards the view's at the white balance's pace (WhiteBalance.AdaptSeconds), never
    /// from nothing: the first look starts adapted, as the white balance does. Pure arithmetic, no allocation.
    /// </summary>
    public sealed class Adaptation
    {
        private double _luminance = double.NaN;

        /// <summary>The rod share after a step of <paramref name="seconds"/> towards <paramref name="adaptingLuminance"/> cd/m2.</summary>
        public double Step(double adaptingLuminance, double seconds)
        {
            if (double.IsNaN(_luminance)) _luminance = adaptingLuminance;
            else
            {
                float k = (float)(1.0 - Math.Exp(-Math.Max(seconds, 0.0) / WhiteBalance.AdaptSeconds));
                _luminance += (adaptingLuminance - _luminance) * k;
            }
            return Strength(_luminance);
        }

        /// <summary>The rod share the eye has settled to, 0 before the first look.</summary>
        public double Strength => double.IsNaN(_luminance) ? 0.0 : NightColour.Strength(_luminance);
    }
}
