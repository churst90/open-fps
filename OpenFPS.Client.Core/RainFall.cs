using System.Numerics;
using OpenFPS.Environment;
using OpenFPS.Graphics;
using OpenFPS.Physics;

namespace OpenFPS.Client.Core;

/// <summary>
/// What is falling, for the pictures to draw (docs/GRAPHICS.md 7.3, stage 5 step 3): every drop, pellet and flake near
/// enough to be seen, each a streak as long as it falls while the eye integrates (Garg and Nayar, "When Does a Camera
/// See Rain?", ICCV 2005, section 2, and "Vision and Rain", IJCV 75, 2007, section 4.3). Only the picture reads it, so
/// it is the client's and not in the wire's hash.
///
/// <para>The sizes are the precipitation's own spectrum (<see cref="ParticleSpectrum"/>), the one the sound counts.
/// Its share is by arrivals, so the number in the air of each size is its flux over its fall speed. A particle is
/// seen out to <see cref="VisibleReach"/> times the distance at which it fills a pixel, f D for focal length f
/// (pixels) and size D; past that its streak is too faint to tell from the haze. Each size is kept in a box round the
/// eye twice that a side, so a big drop is drawn tens of metres out and a drizzle droplet within a metre, and the
/// shader wraps each one across its box as it falls and the eye moves.</para>
/// </summary>
public static class RainFall
{
    /// <summary>A drop passes on 94% of the light over its 165-degree view, so it shows the mean of what lies behind
    /// it, nearly whatever that is (IJCV 2007, section 4.2.3).</summary>
    public const float DropBrightness = 0.94f;

    /// <summary>The field of view a drop refracts into the eye, degrees (IJCV 2007, section 4.2.2).</summary>
    public const float ViewDegrees = 165f;

    /// <summary>The solid angle of the drop's view, sr: a cone of half-angle 82.5 degrees, 2 pi (1 - cos 82.5).</summary>
    public static readonly float ViewSolidAngle = 2f * MathF.PI * (1f - MathF.Cos(ViewDegrees * MathF.PI / 360f));

    /// <summary>The cosine of the drop view's half-angle, 82.5 degrees: a light whose direction from the drop lies
    /// inside this cone about the direction from the eye through the drop is in its view (IJCV 2007, section 4.2.2).</summary>
    public static readonly float ViewConeCosine = MathF.Cos(ViewDegrees * MathF.PI / 360f);

    /// <summary>An estimate, for the eye to judge: a flake's albedo, nearly snow's own.</summary>
    public const float FlakeAlbedo = 0.9f;

    /// <summary>How far past f D a streak still shows: Garg and Nayar measured about three for their camera (ICCV 2005,
    /// section 2), where the change it makes falls to the noise.</summary>
    public const float VisibleReach = 3f;

    /// <summary>The most particles drawn: a heavy rain seen to its full reach is near a million, so past this every
    /// box shrinks alike and the farthest streaks go first.</summary>
    public const int Budget = 100_000;

    /// <summary>Sizes taken from the spectrum, each at the middle of an equal share of the arrivals.</summary>
    public const int Sizes = 64;

    /// <summary>
    /// How long the eye sums light, s: about 25 ms in daylight (cones; Webvision, Kalloniatis and Luu, "Temporal
    /// Resolution", after 25,000 trolands) and about 100 ms in the dark (rods), between them across the mesopic range
    /// CIE 191:2010 gives (0.005 to 5 cd/m²), on the logarithm of the luminance.
    /// </summary>
    public const float PhotopicSeconds = 0.025f, ScotopicSeconds = 0.1f;
    public const float MesopicLow = 0.005f, MesopicHigh = 5f;

    /// <summary>The seconds and metres the motion is wrapped at, so the shader's single floats stay to the millimetre;
    /// the whole field moves once each wrap, to positions as random as before.</summary>
    public const float WrapSeconds = 1000f, WrapMetres = 1000f;

    /// <summary>What the shader draws: each particle's start in its box (0..1, three floats) and its size (m), fall
    /// speed (m/s) and box side (m), three floats; how bright and lit from which side; and how much the boxes were
    /// shrunk to keep within <see cref="Budget"/> (1 none).</summary>
    public sealed record Field(float[] Starts, float[] Drops, int Count, float Brightness, bool Refracts, float Shrink);

    /// <summary>Nothing falling.</summary>
    public static readonly Field None = new(Array.Empty<float>(), Array.Empty<float>(), 0, 0f, true, 1f);

    /// <summary>How far the rate moves before the field is built again: a fifth, a step the eye barely tells from
    /// the streaks' own chance (an estimate). A new field is a few megabytes uploaded, so it is not built for
    /// every second's drift in the server's weather.</summary>
    public const float RebuildShare = 0.2f;

    /// <summary>Whether two precipitations draw alike: one kind, and rates and sizes within <see cref="RebuildShare"/>.</summary>
    public static bool Alike(Precipitation a, Precipitation b)
        => a.Falling == b.Falling && (!a.Falling || a.Kind == b.Kind && Near(a.RateMmPerHour, b.RateMmPerHour)
                                      && Near(a.EffectiveMedianMm, b.EffectiveMedianMm) && Near(a.HailMm, b.HailMm));

    private static bool Near(float a, float b) => MathF.Abs(a - b) <= RebuildShare * MathF.Max(MathF.Abs(a), MathF.Abs(b));

    /// <summary>The focal length in pixels of a picture <paramref name="heightPixels"/> high with a vertical field of
    /// <paramref name="fovDegrees"/>.</summary>
    public static float FocalPixels(int heightPixels, float fovDegrees = 60f)
        => heightPixels / 2f / MathF.Tan(fovDegrees * MathF.PI / 360f);

    /// <summary>The luminance the exposure takes for mid-grey, cd/m²: L = 2^EV100 K / 100, K = 12.5.</summary>
    public static float LuminanceOfEv100(float ev100) => MathF.Pow(2f, ev100) * 12.5f / 100f;

    /// <summary>The exposure taken for daylight when none is known, EV100: a sunlit scene.</summary>
    public const float DaylightEv100 = 15f;

    /// <summary>
    /// The eye's pupil at an adapting luminance, m: Moon and Spencer's D = 4.9 - 3 tanh(0.4 log10 L) mm (J. Opt. Soc.
    /// Am. 34, 1944, as Watson and Yellott review it, Journal of Vision 12(10), 2012), about 2 mm in sunlight and 7 mm
    /// in the dark. The eye is focused far off, so a point near it is blurred over a disc this wide where it is.
    /// </summary>
    public static float PupilMetres(float luminance)
        => 1e-3f * (4.9f - 3f * MathF.Tanh(0.4f * MathF.Log10(MathF.Max(luminance, 1e-6f))));

    /// <summary>The eye's integration time at a luminance, s.</summary>
    public static float IntegrationSeconds(float luminance)
    {
        if (!(luminance > MesopicLow)) return ScotopicSeconds;
        if (luminance >= MesopicHigh) return PhotopicSeconds;
        float t = MathF.Log(luminance / MesopicLow) / MathF.Log(MesopicHigh / MesopicLow);
        return ScotopicSeconds * MathF.Pow(PhotopicSeconds / ScotopicSeconds, t);
    }

    /// <summary>A display's frame, s, when the frame's own time is not known (a still, a test): 60 frames a second.</summary>
    public const float DisplayFrameSeconds = 1f / 60f;

    /// <summary>
    /// How long a picture sums a particle's light, s: the eye's integration time, but never longer than the frame. The
    /// screen holds each frame that long and the viewer's own eye sums the frames, so a picture streaked over the
    /// whole 100 ms of the dark-adapted eye was streaked twice; snow in a wind drew metre-long bars (12-22).
    /// </summary>
    public static float ShutterSeconds(float luminance, float frameSeconds)
        => MathF.Min(IntegrationSeconds(luminance), frameSeconds > 0f ? frameSeconds : DisplayFrameSeconds);

    /// <summary>The size a particle is seen at, mm: a flake its swollen size, anything else its own.</summary>
    public static float SeenMm(PrecipitationKind kind, float diameterMm)
        => kind == PrecipitationKind.Snow ? diameterMm * Hydrometeors.FlakeSwell : diameterMm;

    /// <summary>
    /// The wind at a height above the ground from the ten-metre wind the server sends: the log profile of
    /// <see cref="WindField.HeightShare"/> (roughness 0.15 m, at least a tenth of the ten-metre wind). The rain field is
    /// built round the eye, so drops near the eye take the wind there, not the ten-metre wind overhead.
    /// </summary>
    public static WindAir WindAtHeight(WindAir tenMetre, float heightMetres)
    {
        float share = WindField.HeightShare(heightMetres);
        return tenMetre with { East = tenMetre.East * share, North = tenMetre.North * share };
    }

    /// <summary>
    /// Whether a light lies inside the drop's 165-degree view as seen from <paramref name="eye"/>: the cone centred on
    /// the direction from the eye through <paramref name="drop"/>, with <paramref name="towardLight"/> the direction
    /// from the drop to the light, or the direction to a body at infinity (IJCV 2007, section 4.2.2).
    /// </summary>
    public static bool InDropView(Vector3 eye, Vector3 drop, Vector3 towardLight)
    {
        Vector3 view = drop - eye, light = towardLight;
        if (view.LengthSquared() < 1e-12f || light.LengthSquared() < 1e-12f) return false;
        return Vector3.Dot(Vector3.Normalize(view), Vector3.Normalize(light)) >= ViewConeCosine;
    }

    /// <summary>The radiance one lamp adds to a drop's view mean, cd/m2, before <see cref="DropBrightness"/>: its
    /// illuminance facing the lamp over the view's solid angle, zero when the lamp is outside the view.</summary>
    public static Vector3 LampDirect(Vector3 eye, Vector3 drop, Lamp lamp)
    {
        double cosInner = Math.Cos(lamp.Fitting.InnerDegrees * Math.PI / 180.0);
        double cosOuter = Math.Cos(lamp.Fitting.OuterDegrees * Math.PI / 180.0);
        float lux = SpotLampIlluminance(eye, drop, lamp.At, lamp.Axis, (float)lamp.Fitting.Candela,
                                        (float)cosInner, (float)cosOuter, (float)lamp.FalloffMetres);
        return ColourTemperature.Linear(lamp.Fitting.Kelvin) * (lux / ViewSolidAngle);
    }

    /// <summary>The radiance the lighting body (sun or moon) adds to a drop's view mean, before
    /// <see cref="DropBrightness"/>: its directional light over the view's solid angle, weighted by the cosine of
    /// its angle to the drop's view. Unlike the local fittings, the directional sun and moon stay on this law so the
    /// day's broad direct beam does not grow (the day picture must not get stronger); the moon's share is below the
    /// eye's threshold against the night sky.</summary>
    public static Vector3 BodyDirect(Vector3 eye, Vector3 drop, SkyLight light)
    {
        Vector3 view = drop - eye;
        if (view.LengthSquared() < 1e-12f || light.To.LengthSquared() < 1e-12f) return Vector3.Zero;
        float along = MathF.Max(0f, Vector3.Dot(Vector3.Normalize(view), Vector3.Normalize(light.To)));
        return light.Color * (float)(light.Lux * along / ViewSolidAngle);
    }

    /// <summary>
    /// The radiance a drop shows, cd/m2: 94% of the environment behind it plus the lights in its view, each taken as
    /// its illuminance over the view's solid angle (IJCV 2007, section 4.2.3).
    /// </summary>
    public static Vector3 DropRadiance(Vector3 behind, Vector3 directInView)
        => DropBrightness * (behind + directInView);

    /// <summary>
    /// The illuminance a spot lamp puts on a drop, lux, zero when the lamp lies outside the drop's 165-degree view:
    /// candela times the fitting's squared cone ramp against the cosine from the lamp towards the drop, over the
    /// square of the distance with Filament's falloff window (IJCV 2007, section 4.2.2; rain.mat's directInView).
    /// </summary>
    public static float SpotLampIlluminance(Vector3 eye, Vector3 drop, Vector3 lampPosition, Vector3 beamAxis,
                                            float candela, float innerCos, float outerCos, float reach)
    {
        Vector3 toLamp = lampPosition - drop;
        if (!InDropView(eye, drop, toLamp)) return 0f;
        float d2 = MathF.Max(toLamp.LengthSquared(), 1e-4f);
        float d = MathF.Sqrt(d2);
        float axisLength = beamAxis.Length();
        if (axisLength < 1e-6f) return 0f;
        float cosOut = Vector3.Dot(drop - lampPosition, beamAxis) / (d * axisLength);
        if (cosOut <= 0f) return 0f;
        float ramp = Math.Clamp((cosOut - outerCos) / MathF.Max(innerCos - outerCos, 1e-4f), 0f, 1f);
        float r2 = reach * reach;
        float window = Math.Clamp(1f - d2 * d2 / MathF.Max(r2 * r2, 1e-6f), 0f, 1f);
        return candela * ramp * ramp / d2 * window * window;
    }

    /// <summary>
    /// The share of a pixel a drop's light covers over the integration time (IJCV 2007, sections 4.3 and 10.3): the
    /// time share D / (v T) times the defocused width D / (max(D, pixel) + pupil), where one pixel at the drop's
    /// depth is depth / focalPixels metres and the defocus kernel adds the pupil to the larger of drop and pixel.
    /// </summary>
    public static float StreakShare(float sizeMetres, float speed, float integrationSeconds, float pupilMetres,
                                    float depthMetres, float focalPixels)
    {
        float travel = speed * integrationSeconds;
        float pixel = depthMetres / focalPixels;
        float width = MathF.Max(sizeMetres, pixel) + pupilMetres;
        return travel > 1e-9f && width > 1e-9f ? sizeMetres * sizeMetres / (travel * width) : 0f;
    }

    /// <summary>The streak's length in metres: its speed (fall and wind) over the eye's integration time, plus the
    /// larger of its size and the pupil blur it is seen across.</summary>
    public static float StreakMetres(float fallSpeed, float windEast, float windNorth, float integrationSeconds, float seenMetres)
        => MathF.Sqrt(fallSpeed * fallSpeed + windEast * windEast + windNorth * windNorth) * integrationSeconds + seenMetres;

    /// <summary>The slant from the vertical of a drop falling in a wind, degrees: atan(wind speed / fall speed).</summary>
    public static float SlantDegrees(float windEast, float windNorth, float fallSpeed)
        => MathF.Atan2(MathF.Sqrt(windEast * windEast + windNorth * windNorth), fallSpeed) * 180f / MathF.PI;

    /// <summary>One size of the field: its seen size and fall speed, its number in the air (per m³) and its box's side
    /// at full reach (m).</summary>
    public readonly record struct Size(float SeenMm, float Speed, float PerCubicMetre, float Side);

    /// <summary>The sizes falling in <paramref name="p"/>: hail's stones and the heavy rain that comes with them.</summary>
    public static List<Size> SizesOf(Precipitation p, float focalPixels)
    {
        var sizes = new List<Size>();
        if (!p.Falling) return sizes;
        var spectrum = new ParticleSpectrum();
        if (p.Kind == PrecipitationKind.Hail)
        {
            // The rain the stones fall in, at the storm's own rate as the server's weather takes it.
            float rain = p.RateMmPerHour > 0f ? p.RateMmPerHour : Hydrometeors.HailRainRate;
            spectrum.Build(PrecipitationKind.Rain, rain, Hydrometeors.MarshallPalmerMedianMm(rain));
            Add(sizes, spectrum, PrecipitationKind.Rain, focalPixels);
            spectrum = new ParticleSpectrum();
        }
        spectrum.Build(p);
        Add(sizes, spectrum, p.Kind, focalPixels);
        return sizes;
    }

    private static void Add(List<Size> sizes, ParticleSpectrum spectrum, PrecipitationKind kind, float focalPixels)
    {
        float flux = spectrum.PerSquareMetreSecond;
        if (!(flux > 0f)) return;
        for (int k = 0; k < Sizes; k++)
        {
            float d = spectrum.Draw((k + 0.5f) / Sizes);
            float speed = Hydrometeors.FallSpeed(kind, d);
            float seen = SeenMm(kind, d);
            sizes.Add(new Size(seen, speed, flux / Sizes / MathF.Max(0.05f, speed),
                               2f * VisibleReach * focalPixels * seen * 1e-3f));
        }
    }

    /// <summary>How many particles the sizes hold in their boxes at full reach.</summary>
    public static double CountAtFullReach(IReadOnlyList<Size> sizes)
        => sizes.Sum(s => (double)s.PerCubicMetre * s.Side * s.Side * s.Side);

    /// <summary>
    /// The field for <paramref name="p"/> seen at <paramref name="focalPixels"/>, its starts drawn from
    /// <paramref name="seed"/>. Each size gets its number in the air times its box's volume, the remainder by chance.
    /// </summary>
    public static Field Build(Precipitation p, float focalPixels, int seed = 1, int budget = Budget)
    {
        var sizes = SizesOf(p, focalPixels);
        double full = CountAtFullReach(sizes);
        if (sizes.Count == 0 || !(full > 0.0)) return None;
        float shrink = full > budget ? (float)Math.Cbrt(budget / full) : 1f;
        var random = new Random(seed);
        var starts = new List<float>();
        var drops = new List<float>();
        foreach (var s in sizes)
        {
            float side = s.Side * shrink;
            double expected = (double)s.PerCubicMetre * side * side * side;
            int n = (int)expected + (random.NextDouble() < expected - Math.Floor(expected) ? 1 : 0);
            for (int i = 0; i < n; i++)
            {
                starts.Add(random.NextSingle()); starts.Add(random.NextSingle()); starts.Add(random.NextSingle());
                drops.Add(s.SeenMm * 1e-3f); drops.Add(s.Speed); drops.Add(side);
            }
        }
        bool refracts = p.Kind != PrecipitationKind.Snow;
        return new Field(starts.ToArray(), drops.ToArray(), starts.Count / 3,
                         refracts ? DropBrightness : FlakeAlbedo, refracts, shrink);
    }
}
