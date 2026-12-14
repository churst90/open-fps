using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// The eye's chromatic adaptation (docs/GRAPHICS.md, "White balance"). The screen's white is D65; a street under 4000 K
/// lanterns is lit by light whose linear sRGB colour is (1.41, 0.92, 0.53), and drawn as it is, with nothing taking it
/// back, every pale surface in it is peach (12-14: the whole night picture was sepia). An eye does not see it so: it
/// adapts, as a von Kries transform in a sharpened cone-like space, to the light it stands in, and a camera does the same
/// with its white balance.
///
/// <para>The rule. The light the eye is adapted to is the illuminance-weighted mean of what lights its view: daylight
/// (and the moon's light), taken as the display's own white, because the picture's day colours were made against it and
/// a low sun's or a sunset's warmth is not adapted away (the eye does not do that either), and the lamps and fires in
/// sight at their own colours, by the light they send to the eye (the same illuminances the exposure meters,
/// <see cref="Photometer"/>). So by day the matrix is the identity, at night under lanterns it takes most of the
/// lanterns' colour out, and at dusk it passes between.</para>
///
/// <para>How far it goes. Adaptation to a self-luminous or dim scene is incomplete: CIECAM02's degree
/// D = F (1 - e^(-(LA + 42) / 92) / 3.6) (Moroney, Fairchild, Hunt, Li, Luo and Newman 2002, "The CIECAM02 color appearance
/// model", IS&amp;T/SID 10th Color Imaging Conference), with the surround factor F of a dim surround, 0.9, since the picture
/// is looked at on a screen in a room, and LA a fifth of the white's luminance. By day LA is thousands of cd/m2 and D is F; at
/// night under lanterns, 20 lux, a white of 6.4 cd/m2, D is 0.74, and the picture keeps a quarter of the lanterns' warmth.
/// The transform is CAT02's (the same paper): XYZ to the CAT02 cone space, each channel scaled by D x (reference / source)
/// + (1 - D), and back, then scaled so the illuminant keeps its luminance, which the exposure has already set.</para>
/// </summary>
public static class WhiteBalance
{
    /// <summary>The surround factor of a dim surround, CIECAM02's F: 1 average, 0.9 dim, 0.8 dark.</summary>
    public const double Surround = 0.9;

    /// <summary>
    /// The seconds the eye takes to move 63 % of the way to a new illuminant. A choice, much shorter than the minute the eye's
    /// own adaptation takes to settle (Fairchild and Reniff 1995, "Time course of chromatic adaptation for color-appearance
    /// judgments", JOSA A 12, 824-833: about 90 % complete in 60 s), so that stepping from a lit street into a room is not a
    /// wait; the picture changes colour over several seconds, not at once.
    /// </summary>
    public const double AdaptSeconds = 2.0;

    /// <summary>The identity: nothing taken out of the light.</summary>
    public static readonly float[] Identity = { 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f };

    /// <summary>Off for one picture (the instruments' before pictures): <see cref="Rows"/> then gives the identity.</summary>
    public static bool Enabled { get; set; } = System.Environment.GetEnvironmentVariable("OPENFPS_WHITE_BALANCE")?.ToLowerInvariant() != "off";

    /// <summary>
    /// CIECAM02's degree of adaptation for a scene whose white is <paramref name="lux"/> on a level surface: the white
    /// is lux over pi in cd/m2 (a matt white) and the adapting luminance LA a fifth of it.
    /// </summary>
    public static double Degree(double lux)
    {
        double la = 0.2 * Math.Max(lux, 0.0) / Math.PI;
        return Surround * (1.0 - Math.Exp(-(la + 42.0) / 92.0) / 3.6);
    }

    /// <summary>
    /// The light the eye is adapted to, linear sRGB with luminance 1: daylight (white) of <paramref name="daylightLux"/>
    /// mixed with the lamps' and fires' light, <paramref name="lampLux"/> of colour <paramref name="lampColour"/>, by illuminance.
    /// </summary>
    public static Vector3 Illuminant(double daylightLux, double lampLux, Vector3 lampColour)
    {
        double day = Math.Max(daylightLux, 0.0), lamp = Math.Max(lampLux, 0.0);
        double total = day + lamp;
        if (total <= 0.0 || lamp <= 0.0) return Vector3.One;
        float share = (float)(lamp / total);
        return Vector3.One * (1f - share) + lampColour * share;
    }

    /// <summary>
    /// What the eye is adapted to where it looks, as the exposure's meter sees the view: the daylight reaching it (the sun
    /// and the moon if in sight, the sky's share), against the light the lamps and fires in sight send, <paramref name="lampLux"/>
    /// of <paramref name="lampColour"/> (never less than the pools in sight, as <see cref="Photometer.Lux"/>). Gives the
    /// illuminant (luminance 1) and the total lux, from which <see cref="Degree"/> follows.
    /// </summary>
    public static (Vector3 Illuminant, double Lux) OfView(SkyLight light, double skyLux, double lampLux, Vector3 lampColour,
                                                         Photometer.Sight? sight = null)
    {
        double day = sight == null
            ? Photometer.GroundLux(light, skyLux)
            : (sight.Sun ? Photometer.SunOnGround(light) : 0.0) + (sight.Moon ? light.MoonLux : 0.0) + skyLux * sight.Sky;
        double lamps = Math.Max(lampLux, sight?.PoolLux ?? 0.0);
        return (Illuminant(day, lamps, lampColour), day + lamps);
    }

    /// <summary>The illuminant the eye has settled to, moved towards the one it sees over time (<see cref="AdaptSeconds"/>).</summary>
    public sealed class Adaptation
    {
        private Vector3 _illuminant = Vector3.One;
        private double _lux = double.NaN;

        /// <summary>The matrix for now, after a step of <paramref name="seconds"/> towards the view's own. The first call takes it whole.</summary>
        public float[] Step(Vector3 target, double lux, double seconds)
        {
            if (double.IsNaN(_lux)) { _illuminant = target; _lux = lux; }
            else
            {
                float k = (float)(1.0 - Math.Exp(-Math.Max(seconds, 0.0) / AdaptSeconds));
                _illuminant += (target - _illuminant) * k;
                _lux += (lux - _lux) * k;
            }
            return Rows(_illuminant, Degree(_lux));
        }
    }

    // XYZ of linear sRGB (IEC 61966-2-1) and CAT02's cone matrix (Moroney et al. 2002), as rows.
    private static readonly Matrix4x4 ToXyz = new(
        0.4124564f, 0.3575761f, 0.1804375f, 0f,
        0.2126729f, 0.7151522f, 0.0721750f, 0f,
        0.0193339f, 0.1191920f, 0.9503041f, 0f,
        0f, 0f, 0f, 1f);
    private static readonly Matrix4x4 FromXyz = new(
        3.2404542f, -1.5371385f, -0.4985314f, 0f,
        -0.9692660f, 1.8760108f, 0.0415560f, 0f,
        0.0556434f, -0.2040259f, 1.0572252f, 0f,
        0f, 0f, 0f, 1f);
    private static readonly Matrix4x4 Cat02 = new(
        0.7328f, 0.4296f, -0.1624f, 0f,
        -0.7036f, 1.6975f, 0.0061f, 0f,
        0.0030f, 0.0136f, 0.9834f, 0f,
        0f, 0f, 0f, 1f);

    private static Matrix4x4 Invert(Matrix4x4 m) { Matrix4x4.Invert(m, out var r); return r; }
    private static Vector3 Apply(Matrix4x4 m, Vector3 v) => new(
        m.M11 * v.X + m.M12 * v.Y + m.M13 * v.Z, m.M21 * v.X + m.M22 * v.Y + m.M23 * v.Z, m.M31 * v.X + m.M32 * v.Y + m.M33 * v.Z);

    /// <summary>
    /// The 3x3 in linear sRGB, row by row (nine floats), that takes the light <paramref name="illuminant"/> the eye is
    /// adapted to <paramref name="degree"/> of the way to the display's white: a von Kries scaling in CAT02's cone space,
    /// kept to the illuminant's luminance. The identity for white light or no adaptation.
    /// </summary>
    public static float[] Rows(Vector3 illuminant, double degree)
    {
        if (!Enabled) return Identity;
        double d = Math.Clamp(degree, 0.0, 1.0);
        var cone = Mul(Cat02, ToXyz);
        var back = Mul(FromXyz, Invert(Cat02));
        Vector3 source = Apply(cone, illuminant), reference = Apply(cone, Vector3.One);
        var gain = new Vector3(
            (float)(d * reference.X / source.X + 1.0 - d),
            (float)(d * reference.Y / source.Y + 1.0 - d),
            (float)(d * reference.Z / source.Z + 1.0 - d));
        var scale = new Matrix4x4(gain.X, 0, 0, 0, 0, gain.Y, 0, 0, 0, 0, gain.Z, 0, 0, 0, 0, 1);
        var m = Mul(back, Mul(scale, cone));
        // The illuminant keeps its luminance: what the exposure set stands.
        Vector3 seen = Apply(m, illuminant);
        float keep = Luminance(illuminant) / Luminance(seen);
        return new[]
        {
            m.M11 * keep, m.M12 * keep, m.M13 * keep,
            m.M21 * keep, m.M22 * keep, m.M23 * keep,
            m.M31 * keep, m.M32 * keep, m.M33 * keep,
        };
    }

    // The matrices are read as acting on column vectors (Apply), so a x b is the plain matrix product: b first, then a.
    private static Matrix4x4 Mul(Matrix4x4 a, Matrix4x4 b) => a * b;

    private static float Luminance(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;

    /// <summary>What a colour becomes under <paramref name="rows"/>, linear.</summary>
    public static Vector3 Through(float[] rows, Vector3 c) => new(
        rows[0] * c.X + rows[1] * c.Y + rows[2] * c.Z, rows[3] * c.X + rows[4] * c.Y + rows[5] * c.Z, rows[6] * c.X + rows[7] * c.Y + rows[8] * c.Z);
}
