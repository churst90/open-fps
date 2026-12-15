namespace OpenFPS.Graphics;

/// <summary>
/// The physical camera exposed like an eye (docs/GRAPHICS.md, stage 3 step 4): an incident meter on the light
/// reaching it, EV100 = log2(E x 100 / 250), and the eye's adaptation as Krawczyk, Myszkowski and Seidel model it
/// ("Perceptual effects in real-time tone mapping", SCCG 2005): a cone time constant of 0.1 s to brighter light,
/// a rod time constant of 0.4 s to darker (their equations 5 and 6), and their key value from the adapting
/// luminance (equation 11). The key is capped at the photopic 0.18, so the dark's low key raises the applied EV100
/// (a darker picture) instead of lifting it to a daylight exposure; their paper does not simulate the minutes of
/// dark adaptation either. The meter stands where the eye does: in a room it reads the sky the room sees, not the
/// street's.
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
    /// the moon reach it, and the share of the view ahead that is daylit, the sky or a surface out of doors, with the
    /// geometric mean of the daylight on those surfaces against the open ground's (<paramref name="AheadGain"/>: a street
    /// in the shade of its buildings is a fraction of 1, a wall facing the low sun more, and a view of the open ground or sky 1). The eye adapts to
    /// the light it stands in or to the daylight it looks at, whichever is brighter: in a room it sees the room, and
    /// turning to the door it adapts to the street, which shows through it instead of a white glare.
    /// </summary>
    /// <param name="OpenShare">The share of the view that meets nothing within a hundred metres, the sky and the far
    /// distance. Lamps near the eye light the surfaces in view and not these, so the lamp light counts in the log-average
    /// for the rest of the view only (<see cref="Lux"/>); 0 where the view is not known.</param>
    /// <param name="PoolLux">The light the lamp pools in sight send to the eye, lux (<see cref="LampField.Lit.PoolLux"/>); the eye adapts to what it
    /// looks at as well as to the floor under it, so a dark gap between lit pools is metered near the pools. 0 where none is in sight.</param>
    public sealed record Sight(float Sky, bool Sun, bool Moon, float Ahead, float AheadGain = 1f, float OpenShare = 0f, double PoolLux = 0.0)
    {
        /// <summary>Out in the open: the whole sky, the sun and the moon, and daylight ahead.</summary>
        public static readonly Sight Open = new(1f, true, true, 1f);
    }

    /// <summary>
    /// The sun's light on the open ground, lux: its direct normal illuminance times the sine of its height. A camera
    /// averaging the view sees what a level surface gets, not what a card turned to the sun does (12-11: with the
    /// winter sun 22 degrees up the normal figure was 2.7 times the ground's and the street drew dim). Zero when the
    /// sun is not above the horizon.
    /// </summary>
    public static double SunOnGround(SkyLight light) => light.SunLux * Math.Max(0.0, light.SunTo.Y);

    /// <summary>The light on the open ground, lux: the sun on it, the moon (its direct figure, which the night's
    /// exposure was set by and is kept as it was) and the sky's horizontal illuminance.</summary>
    public static double GroundLux(SkyLight light, double skyLux) => SunOnGround(light) + light.MoonLux + skyLux;

    /// <summary>
    /// The light on the camera, lux: the sun on the ground, the moon, the sky, and the lamps' light where
    /// the eye stands. With <paramref name="sight"/>, the light it stands in and the daylight of the view ahead are
    /// averaged as logarithms, weighted by the share of the view that is daylit: Krawczyk, Myszkowski and Seidel adapt to
    /// the log-average of the luminance in view (their equation 1), so a strip of street through a garage's open side
    /// darkens the garage a little, not to black (12-10). Out of doors both are all of it.
    /// </summary>
    public static double Lux(SkyLight light, double skyLux, double lampLux = 0.0, Sight? sight = null)
    {
        double daylight = GroundLux(light, skyLux);
        if (sight == null) return daylight + lampLux;
        // The lamp light is what lights the floor under the eye or what the pools in sight send to it, whichever is more: an
        // incident meter facing the view, so a dark gap between lit pools meters near the pools (12-13: -6.8 beside lit
        // pavement), and so does a walled-in spot with lit walls in sight, where the starlight it stood in left them white.
        double viewLamps = Math.Max(lampLux, sight.PoolLux);
        double standing = (sight.Sun ? SunOnGround(light) : 0.0) + (sight.Moon ? light.MoonLux : 0.0) + skyLux * sight.Sky + viewLamps;
        double ahead = Math.Clamp(sight.Ahead, 0.0, 1.0);
        if (ahead <= 0.0) return standing;
        double lit = daylight * Math.Clamp(sight.AheadGain, 0.0, 8.0);
        double seen = lit + viewLamps;
        // Krawczyk, Myszkowski and Seidel's equation 1 again: the eye adapts to the log-average of the view's luminance. A
        // lamp lights the street and the walls, not the sky behind them, so a view that is mostly sky is adapted to the
        // sky: looking up from a lit street the eye opens, as it does on a dark site, and the sky is seen (12-12). Without
        // lamps this is the same number, so no daylit picture moves.
        double open = Math.Clamp(sight.OpenShare, 0.0, 1.0);
        if (viewLamps > 0.0 && open > 0.0)
            seen = Math.Exp(open * Math.Log(Math.Max(lit, Sunlight.NightSkyLux)) + (1.0 - open) * Math.Log(seen));
        // The eye never adapts below the night sky's own light (Cinzano et al. 2001, 2e-4 cd/m2): starlight and airglow.
        if (ahead >= 1.0) return Math.Max(seen, Sunlight.NightSkyLux);
        return Math.Exp((1.0 - ahead) * Math.Log(Math.Max(standing, Sunlight.NightSkyLux))
                        + ahead * Math.Log(Math.Max(seen, Sunlight.NightSkyLux)));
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
    /// key raises the EV100, a darker picture, never a daylight exposure. A higher EV100 is a smaller exposure
    /// (Filament's exposure is 1 / (1.2 x 2^EV100)), so the key is subtracted in stops. The luminance the key
    /// reads is the meter's illuminance over pi, a Lambertian scene's average, since the renderer has no frame
    /// buffer to average.
    /// </summary>
    public static double AppliedEv100(SkyLight light, double skyLux, double lampLux = 0.0, Sight? sight = null)
    {
        double lux = Lux(light, skyLux, lampLux, sight);
        double key = Math.Min(PhotopicKey, Key(lux / Math.PI));
        return Ev100(lux) - Math.Log2(key / PhotopicKey);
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
        double steady = AppliedEv100(light, skyLux, lampLux, sight with { Ahead = sight.Sky, AheadGain = 1f, OpenShare = 0f });
        return mode == ExposureMode.Steady ? steady : 0.5 * (eye + steady);
    }
}

/// <summary>
/// How the picture's exposure follows the light (/exposure): as the eye does, quickly and wherever it looks; gently,
/// slower and half as far when the view changes; or steadily, by the time of day and the place alone. Gentle is the
/// default (Cody, 2026-12-10): the eye's own pace made the picture brighten and darken with every turn.
/// </summary>
public enum ExposureMode { Eye, Gentle, Steady }
