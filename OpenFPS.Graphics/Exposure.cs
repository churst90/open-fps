namespace OpenFPS.Graphics;

/// <summary>
/// The physical camera exposed like an eye (docs/GRAPHICS.md, stage 3 step 4): an incident meter on the light
/// reaching it, EV100 = log2(E x 100 / 250), and the eye's adaptation as Krawczyk, Myszkowski and Seidel model it
/// ("Perceptual effects in real-time tone mapping", SCCG 2005): a cone time constant of 0.1 s to brighter light,
/// a rod time constant of 0.4 s to darker (their equations 5 and 6), and their key value from the adapting
/// luminance (equation 11). The key is held at the photopic 0.18, so the dark's low key keeps night dim instead of
/// lifting it to a daylight exposure; their paper does not simulate the minutes of dark adaptation either. The meter
/// stands where the eye does: in a room it reads the sky the room sees, not the street's.
/// </summary>
public static class Photometer
{
    /// <summary>The incident meter's constant, 250, as the EV100 formula uses it (ISO 2720's incident calibration).</summary>
    public const double MeterConstant = 250.0;

    /// <summary>The photographic key of a well lit scene: 0.18, the middle grey of the tone reproduction.</summary>
    public const double PhotopicKey = 0.18;

    /// <summary>The eye's time constants, seconds: cones adapt to brighter light in 0.1, rods to darker in 0.4
    /// (Krawczyk, Myszkowski and Seidel 2005, equation 6).</summary>
    public const double ConeSeconds = 0.1, RodSeconds = 0.4;

    /// <summary>
    /// What reaches the eye where it stands: the share of the sky it sees (<see cref="SkyView"/>), whether the sun and
    /// the moon reach it, and the share of the view ahead that is daylit, the sky or a surface out of doors. The eye
    /// adapts to the light it stands in or to the daylight it looks at, whichever is brighter: in a room it sees the
    /// room, and turning to the door it adapts to the street, which shows through it instead of a white glare.
    /// </summary>
    public sealed record Sight(float Sky, bool Sun, bool Moon, float Ahead)
    {
        /// <summary>Out in the open: the whole sky, the sun and the moon, and daylight ahead.</summary>
        public static readonly Sight Open = new(1f, true, true, 1f);
    }

    /// <summary>
    /// The light on the camera, lux: the sun on a surface facing it, the moon on one, the sky, and the lamps' light where
    /// the eye stands. With <paramref name="sight"/>, the light it stands in and the daylight of the view ahead are
    /// averaged as logarithms, weighted by the share of the view that is daylit: Krawczyk, Myszkowski and Seidel adapt to
    /// the log-average of the luminance in view (their equation 1), so a strip of street through a garage's open side
    /// darkens the garage a little, not to black (12-10). Out of doors both are all of it.
    /// </summary>
    public static double Lux(SkyLight light, double skyLux, double lampLux = 0.0, Sight? sight = null)
    {
        double daylight = light.SunLux + light.MoonLux + skyLux;
        if (sight == null) return daylight + lampLux;
        double standing = (sight.Sun ? light.SunLux : 0.0) + (sight.Moon ? light.MoonLux : 0.0) + skyLux * sight.Sky + lampLux;
        double ahead = Math.Clamp(sight.Ahead, 0.0, 1.0);
        if (ahead <= 0.0) return standing;
        if (ahead >= 1.0) return daylight + lampLux;
        return Math.Exp((1.0 - ahead) * Math.Log(Math.Max(standing, Sunlight.NightSkyLux))
                        + ahead * Math.Log(Math.Max(daylight + lampLux, Sunlight.NightSkyLux)));
    }

    /// <summary>The incident meter's exposure value at ISO 100: EV100 = log2(E x 100 / 250).</summary>
    public static double Ev100(double lux) => Math.Log2(Math.Max(lux, 1e-9) * 100.0 / MeterConstant);

    /// <summary>
    /// Krawczyk, Myszkowski and Seidel's key value for an adapting luminance in cd/m2 (their equation 11):
    /// 1.03 - 2 / (2 + log10(Y + 1)), about 0.18 at a bright interior's few hundred cd/m2 and 0.03 in the dark.
    /// </summary>
    public static double Key(double adaptingLuminance)
        => 1.03 - 2.0 / (2.0 + Math.Log10(Math.Max(0.0, adaptingLuminance) + 1.0));

    /// <summary>
    /// The exposure the picture is given: the meter's EV100 with the eye's key folded in. The key is capped at
    /// 0.18, so brighter than that changes nothing (a sunny day is exposed as the meter says) and the dark's low
    /// key makes the night darker, never a daylight exposure. The luminance the key reads is the meter's
    /// illuminance over pi, a Lambertian scene's average, since the renderer has no frame buffer to average.
    /// </summary>
    public static double AppliedEv100(SkyLight light, double skyLux, double lampLux = 0.0, Sight? sight = null)
    {
        double lux = Lux(light, skyLux, lampLux, sight);
        double key = Math.Min(PhotopicKey, Key(lux / Math.PI));
        return Ev100(lux) + Math.Log2(key / PhotopicKey);
    }

    /// <summary>
    /// One step of the eye's adaptation towards a target exposure value: every step covers 1 - e^(-dt/tau) of
    /// the way, with the cone time constant when the light is brightening and the rod's when it dims. A NaN
    /// current value is the first look: it starts adapted.
    /// </summary>
    public static double Adapt(double current, double target, double seconds)
        => Adapt(current, target, seconds, ExposureMode.Eye);

    /// <summary>
    /// <see cref="Adapt(double, double, double)"/> at the pace <paramref name="mode"/> sets: the eye's own time
    /// constants, Gentle's slower ones, or Steady's one slow drift both ways.
    /// </summary>
    public static double Adapt(double current, double target, double seconds, ExposureMode mode)
    {
        if (double.IsNaN(current)) return target;
        bool brighter = target > current;
        double tau = mode switch
        {
            ExposureMode.Gentle => brighter ? GentleBrightenSeconds : GentleDarkenSeconds,
            ExposureMode.Steady => SteadySeconds,
            _ => brighter ? ConeSeconds : RodSeconds,
        };
        double step = 1.0 - Math.Exp(-Math.Max(0.0, seconds) / tau);
        return current + (target - current) * step;
    }

    /// <summary>Gentle's time constants, seconds: brightening in 1 and darkening in 2.5, a choice, slow enough that
    /// a step through a door is a soft change rather than a flash.</summary>
    public const double GentleBrightenSeconds = 1.0, GentleDarkenSeconds = 2.5;

    /// <summary>Steady's time constant both ways, seconds, a choice: a drift over passing lamps and doorways.</summary>
    public const double SteadySeconds = 8.0;

    /// <summary>
    /// The exposure <paramref name="mode"/> aims at. Eye is <see cref="AppliedEv100"/>. Steady leaves out what the
    /// eye looks at: the daylit share of the view is taken as the share of the sky where it stands, so turning the
    /// head never changes it, while the time of day, a roof overhead and the lamps around still do. Gentle is
    /// halfway between them in stops, so looking out of a door lifts it half as far.
    /// </summary>
    public static double TargetEv100(ExposureMode mode, SkyLight light, double skyLux, double lampLux = 0.0,
                                     Sight? sight = null)
    {
        double eye = AppliedEv100(light, skyLux, lampLux, sight);
        if (mode == ExposureMode.Eye || sight == null) return eye;
        double steady = AppliedEv100(light, skyLux, lampLux, sight with { Ahead = sight.Sky });
        return mode == ExposureMode.Steady ? steady : 0.5 * (eye + steady);
    }
}

/// <summary>
/// How the picture's exposure follows the light (/exposure): as the eye does, quickly and wherever it looks; gently,
/// slower and half as far when the view changes; or steadily, by the time of day and the place alone. Gentle is the
/// default (Cody, 2026-12-10): the eye's own pace made the picture brighten and darken with every turn.
/// </summary>
public enum ExposureMode { Eye, Gentle, Steady }
