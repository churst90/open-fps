using System.Numerics;
using OpenFPS.Materials;

namespace OpenFPS.Graphics;

/// <summary>
/// The clear sky (docs/GRAPHICS.md, stage 3 step 2): Preetham, Shirley and Smits's analytic daylight model
/// (SIGGRAPH 1999, "A Practical Analytic Model for Daylight") at the turbidity of <see cref="Sunlight.ClearSkyTurbidity"/>
/// for its luminance, in the colour of <see cref="SkyChroma"/>, with the sun's aureole added to the picture
/// per pixel by the renderer (<see cref="Cube.Aureole"/>). Both are worked out for a direction and the sun's, then written as a small cube map
/// in absolute radiance (cd/m2) and as the spherical harmonics Filament's indirect light takes. Pure functions,
/// so tests check the model against its own published zenith-luminance formula.
/// </summary>
public static class ClearSky
{
    /// <summary>The turbidity of the clear sky drawn: Preetham's own fit is for 2 to 6, and the review of the model
    /// (Zotti, Wilkie and Purgathofer, WSCG 2007) finds the CIE clear sky best matched at 2.3 to 2.5.</summary>
    public const double Turbidity = Sunlight.ClearSkyTurbidity;

    /// <summary>The cube map's edge in texels: the sky is smooth and the aureole is drawn per pixel, so the cube only has to hold its gradients (1.4 degrees a texel).</summary>
    public const int CubeSize = 64;

    /// <summary>A dark site's natural night sky, cd/m2: 22 magnitudes a square arcsecond (Cinzano, Falchi and
    /// Elvidge, Mon. Not. R. Astron. Soc. 328, 2001). The sky never falls below it.</summary>
    public const double NightRadianceCdM2 = 2e-4;

    /// <summary>How much light the town sends back up, lamps' or the day's: Garstang's average ground reflectance (PASP 98,
    /// 1986), the road, pavements and walls together. The lit ground under the cube's horizon and the town that hides an
    /// open face's sky (<see cref="TownLight"/>) are both lit by it.</summary>
    public const double GroundReflectance = 0.15;

    /// <summary>Set only by AudioLab to leave out the night ground bounce (without=bounce); off in the game.</summary>
    public static bool LabNoGroundBounce { get; set; }

    /// <summary>The scale heights of the air's molecules and its haze, metres: Garstang's 1/c and 1/a (0.104 and 0.657
    /// per km, PASP 98, 1986).</summary>
    public const double MoleculeScaleMetres = 1000.0 / 0.104, HazeScaleMetres = 1000.0 / 0.657;

    // Continental haze scatters forward, its asymmetry about 0.7 (d'Almeida, Koepke and Shettle 1991).
    private const double HazeAsymmetry = 0.7;

    /// <summary>The three twilight bands' sun heights, degrees: the civil, nautical and astronomical definitions
    /// (the U.S. Naval Observatory's and OpenFPS.Astronomy.Sun's constants). The host passes Astronomy's.</summary>
    public readonly record struct Twilight(double Civil, double Nautical, double Astronomical)
    {
        public static readonly Twilight Usno = new(-6.0, -12.0, -18.0);
    }

    /// <summary>A clear sky's cube map and the light it sheds.</summary>
    /// <param name="Size">Texels along a face's edge.</param>
    /// <param name="Faces">Six faces in Filament's order (+x, -x, +y, -y, +z, -z), RGBA floats, the first row the
    /// top of the face, in absolute radiance (cd/m2).</param>
    /// <param name="RadianceSh">Nine RGB radiance coefficients in Filament's basis (index l(l+1)+m).</param>
    /// <param name="HorizontalLux">The level surface's illuminance from the sky, lux, the model's own integral.</param>
    /// <param name="HiddenLight">The radiance of the lit ground below the horizon, linear cd/m2 (<see cref="TownLight"/>
    /// at this sun): what an open face takes from the sky the town hides, for an albedo of 1. It has only the sun's and the sky's
    /// light: the host zeroes it when the moon is the light.</param>
    /// <param name="HorizontalColour">The sky's colour on a level surface, linear, luminance 1 (zero in a cube made by hand).</param>
    /// <param name="Aureole">The sun's aureole, drawn per pixel over the sky by the renderer and not in the faces: eight floats, towards
    /// the sun in Filament's frame (3), the radiance at its centre in linear cd/m2 (3), its half-brightness radius and its reach
    /// in radians (2); null with no sun up. It is the picture's only: its light is in the sun's own, which the sun's shadows take
    /// out of shade, but light in the reflections (filtered from the faces) reaches shade unshadowed, and filled the shade under a
    /// car (docs/GRAPHICS.md, "Sky colour and the sun's aureole"). Baked into the cube its cusp drew as wobbly rings.</param>
    public sealed record Cube(int Size, float[] Faces, float[] RadianceSh, double HorizontalLux, Vector3 HiddenLight = default,
                              Vector3 HorizontalColour = default, float[]? Aureole = null);

    /// <summary>
    /// The radiance of a lambertian town lit by the day, linear cd/m2: <see cref="GroundReflectance"/> times the sun's
    /// illuminance on a level surface in its colour plus the sky's horizontal illuminance in its colour, over pi (a matt
    /// surface sends E rho / pi into every direction). Both colours have luminance 1.
    /// </summary>
    public static Vector3 TownLight(double sunLevelLux, Vector3 sunColour, double skyHorizontalLux, Vector3 skyColour)
        => (float)(GroundReflectance / Math.PI) * ((float)sunLevelLux * sunColour + (float)skyHorizontalLux * skyColour);

    /// <summary>The share of the sun's direct illuminance that lies in its aureole, the sky a few degrees round the disc where
    /// forward scattering by haze and the eye's own blur put light (measured circumsolar ratios of 1 to 5 per cent of the
    /// direct beam at turbidity 2 to 3, Grether, Hunt and Wahlig 1976; Buie, Dey and Bhatt 2003).</summary>
    public const double AureoleShare = 0.02;

    /// <summary>The aureole's half-brightness radius: the sun's own, 0.27 degrees, so it joins the disc without a step.</summary>
    public const double AureoleRadius = 0.27 * Math.PI / 180.0;

    /// <summary>The aureole's reach, the angle past which it is nothing, 20 degrees. The tail is faded out over its outer half.</summary>
    public const double AureoleReach = 20.0 * Math.PI / 180.0;

    /// <summary>
    /// The aureole's radiance at an angle from the sun's centre as a share of its peak (aureole.mat draws the same law):
    /// 1 / (1 + (g / r)^2), windowed by cos^2 over the outer half of the reach so that it falls to nothing with no slope
    /// there. Cut off where it still held 1.8e-4 of the peak, a few thousand cd/m2, it drew a circle with a hard edge.
    /// </summary>
    public static double AureoleShape(double angle)
    {
        double t = Math.Clamp((angle / AureoleReach - 0.5) * 2.0, 0.0, 1.0);
        double window = Math.Cos(Math.PI / 2.0 * t);
        return window * window / (1.0 + angle * angle / (AureoleRadius * AureoleRadius));
    }

    /// <summary>The flux of a unit-peak aureole, L = 1 / (1 + (g / r)^2), over its reach: sr. The window takes 7 per cent
    /// of that flux off, which is left out of the normalisation so the day looks as it did.</summary>
    private static readonly double AureoleFlux = Math.PI * AureoleRadius * AureoleRadius
        * Math.Log(1.0 + AureoleReach * AureoleReach / (AureoleRadius * AureoleRadius));

    /// <summary>
    /// The clear sky's cube map for a sun direction (towards the sun, unit, game axes), with the sky's radiance
    /// harmonics and the horizontal illuminance they integrate to. Off the render thread, where a cube costs its
    /// texels once.
    /// </summary>
    public static Cube Make(Vector3 sunTo, int size = CubeSize, Twilight? twilight = null, Glow? glow = null)
    {
        size = Math.Max(1, size);
        var bands = twilight ?? Twilight.Usno;
        var faces = new float[6 * size * size * 4];
        var sh = new double[9 * 3];
        Span<double> basis = stackalloc double[9];
        double horizontal = 0.0;
        double texel = 4.0 / (size * (double)size);
        // The sky first, to know its colour on a level surface; the lit ground under the horizon takes it.
        var level = Vector3.Zero;
        for (int face = 0; face < 6; face++)
            for (int row = 0; row < size; row++)
            {
                float cy = 1f - 2f * (row + 0.5f) / size;
                for (int column = 0; column < size; column++)
                {
                    float cx = 2f * (column + 0.5f) / size - 1f;
                    Vector3 to = GameDirection(face, cx, cy);
                    if (to.Y < 0f) continue;
                    Vector3 radiance = Radiance(sunTo, to, bands);
                    int at = ((face * size + row) * size + column) * 4;
                    faces[at] = radiance.X;
                    faces[at + 1] = radiance.Y;
                    faces[at + 2] = radiance.Z;
                    level += radiance * (float)(to.Y * texel / Math.Pow(1.0 + cx * cx + (double)cy * cy, 1.5));
                }
            }
        double elevation = Math.Asin(Math.Clamp(sunTo.Y, -1f, 1f)) * 180.0 / Math.PI;
        float skyLuma = Vector3.Dot(level, new Vector3(0.2126f, 0.7152f, 0.0722f));
        Vector3 skyColour = skyLuma > 1e-9f ? level / skyLuma : Vector3.One;
        double sunLevel = Sunlight.DirectNormalLux(elevation) * Math.Max(0.0, Math.Sin(elevation * Math.PI / 180.0));
        // The sun's light is only there with the sun up; the sky's horizontal figure carries the twilight's fall by itself.
        Vector3 town = TownLight(elevation > 0.0 ? sunLevel : 0.0, Sunlight.Color(Math.Max(0.0, elevation)),
                                 Sunlight.SkyHorizontalLux(elevation), skyColour);
        Vector3 ground = Vector3.Max(town, Night());
        Vector3 sunColour = Sunlight.Color(Math.Max(0.0, elevation));
        double aureoleScale = elevation > 0.0 ? AureoleShare * Sunlight.DirectNormalLux(elevation) / AureoleFlux : 0.0;
        for (int face = 0; face < 6; face++)
            for (int row = 0; row < size; row++)
            {
                float cy = 1f - 2f * (row + 0.5f) / size;
                for (int column = 0; column < size; column++)
                {
                    float cx = 2f * (column + 0.5f) / size - 1f;
                    Vector3 to = GameDirection(face, cx, cy);
                    int at = ((face * size + row) * size + column) * 4;
                    Vector3 radiance = to.Y < 0f ? ground : new Vector3(faces[at], faces[at + 1], faces[at + 2]);
                    radiance += glow?.Toward(to) ?? Vector3.Zero;
                    if (to.Y < 0f && glow != null) radiance += glow.Ground;
                    faces[at + 3] = 1f;

                    double solidAngle = texel / Math.Pow(1.0 + cx * cx + (double)cy * cy, 1.5);
                    if (to.Y > 0f) horizontal += radiance.X * 0.2126 * to.Y * solidAngle
                                             + radiance.Y * 0.7152 * to.Y * solidAngle
                                             + radiance.Z * 0.0722 * to.Y * solidAngle;
                    Basis(FaceDirection(face, cx, cy), basis);
                    for (int i = 0; i < 9; i++)
                    {
                        double weight = solidAngle * basis[i];
                        sh[i * 3] += radiance.X * weight;
                        sh[i * 3 + 1] += radiance.Y * weight;
                        sh[i * 3 + 2] += radiance.Z * weight;
                    }
                    faces[at] = radiance.X;
                    faces[at + 1] = radiance.Y;
                    faces[at + 2] = radiance.Z;
                }
            }
        var radianceSh = new float[27];
        for (int i = 0; i < 27; i++) radianceSh[i] = (float)sh[i];
        // The aureole is the renderer's, per pixel (aureole.mat); its light is in the sun's own illuminance, so the harmonics and the
        // level figure leave it out as before.
        float[]? aureole = null;
        if (aureoleScale > 0.0)
        {
            Vector3 toSun = Axes.ToFilament(sunTo);
            Vector3 peak = sunColour * (float)aureoleScale;
            aureole = new[] { toSun.X, toSun.Y, toSun.Z, peak.X, peak.Y, peak.Z, (float)AureoleRadius, (float)AureoleReach };
        }
        return new Cube(size, faces, radianceSh, horizontal, town, skyColour, aureole);
    }

    /// <summary>
    /// The sky's radiance in a direction, cd/m2: the Preetham model's luminance (its zenith luminance at the sun's height
    /// and its Perez distribution) in the colour of the physical reference (<see cref="SkyChroma"/>), linear sRGB. The model
    /// is defined while the sun is up; the twilight of step 3 scales and floors it below the horizon.
    /// </summary>
    public static Vector3 Radiance(Vector3 sunTo, Vector3 to, Twilight? twilight = null)
        => Radiance(sunTo, to, twilight, leveled: true);

    private static Vector3 Radiance(Vector3 sunTo, Vector3 to, Twilight? twilight, bool leveled)
    {
        if (to.Y < 0f) to = Vector3.Normalize(new Vector3(to.X, 0f, to.Z));
        if (to.LengthSquared() < 1e-12f) to = Vector3.UnitX;
        double sunElevation = Math.Asin(Math.Clamp(sunTo.Y, -1f, 1f));
        double thetaS = Math.PI / 2.0 - Math.Max(0.0, sunElevation);
        double theta = Math.Acos(Math.Clamp(to.Y, 0f, 1f));
        double gamma = Math.Acos(Math.Clamp(Vector3.Dot(sunTo, to), -1f, 1f));

        double yz = ZenithLuminanceKcdM2(thetaS);           // kcd/m2
        double luminance = yz * Distribution(theta, gamma, thetaS, YCoefficients) / Distribution(0, thetaS, thetaS, YCoefficients);
        if (!(luminance > 0)) return Night();

        // The model's luminance in cd/m2 with the colour of the physical reference (SkyChroma): the model's own
        // chromaticity (x, y above, xyY to XYZ to the linear sRGB primaries of IEC 61966-2-1) is too saturated and, at a
        // sun a few tens of degrees up, too warm toward the horizon: a sunset's band at one o'clock.
        double bigY = luminance * 1000.0;
        var colour = SkyChroma.Colour(sunTo, to) * (float)bigY;
        // Preetham's absolute level is not the figure the rest of the picture uses: the whole sky is scaled so its
        // light on a level surface is Sunlight.SkyHorizontalLux, the one figure (docs/GRAPHICS.md, "Sky light").
        if (leveled) colour *= (float)LevelScale(Math.Max(0.0, sunElevation) * 180.0 / Math.PI);
        if (sunElevation >= 0) return colour;

        // Below the horizon the model's sunset shape is kept but falls with the USNO twilight tables' relative
        // brightness through civil, nautical and astronomical twilight, and no direction is darker than the
        // natural night sky (step 3).
        float fall = (float)TwilightFactor(sunElevation * 180.0 / Math.PI, twilight ?? Twilight.Usno);
        return Vector3.Max(colour * fall, Night());
    }

    private const double LevelStepDegrees = 5.0;
    private static readonly Lazy<double[]> RawLevels = new(BuildRawLevels);

    /// <summary>The model's own light on a level surface, lux, for sun heights every <see cref="LevelStepDegrees"/>
    /// from 0 to 90: 24 rings by 48 azimuths over the sky. Built once, on the first sky made (off the render thread).</summary>
    private static double[] BuildRawLevels()
    {
        var raw = new double[(int)(90.0 / LevelStepDegrees) + 1];
        for (int i = 0; i < raw.Length; i++)
        {
            double e = i * LevelStepDegrees * Math.PI / 180.0;
            var sun = new Vector3((float)Math.Cos(e), (float)Math.Sin(e), 0f);
            const int rings = 24, azimuths = 48;
            double lux = 0.0;
            for (int r = 0; r < rings; r++)
            {
                double theta = (r + 0.5) / rings * Math.PI / 2.0;
                for (int a = 0; a < azimuths; a++)
                {
                    double az = (a + 0.5) / azimuths * 2.0 * Math.PI;
                    var to = new Vector3((float)(Math.Sin(theta) * Math.Cos(az)), (float)Math.Cos(theta), (float)(Math.Sin(theta) * Math.Sin(az)));
                    Vector3 c = Radiance(sun, to, null, leveled: false);
                    double luminance = 0.2126 * c.X + 0.7152 * c.Y + 0.0722 * c.Z;
                    lux += luminance * Math.Cos(theta) * Math.Sin(theta) * (Math.PI / 2.0 / rings) * (2.0 * Math.PI / azimuths);
                }
            }
            raw[i] = lux;
        }
        return raw;
    }

    /// <summary>The factor that brings Preetham's own sky to <see cref="Sunlight.SkyHorizontalLux"/> (without the night
    /// sky) for a sun height in degrees: the one figure over the model's integral, interpolated between its table.</summary>
    internal static double LevelScale(double sunElevationDegrees)
    {
        double e = Math.Clamp(sunElevationDegrees, 0.0, 90.0);
        var raw = RawLevels.Value;
        double at = e / LevelStepDegrees;
        int i = Math.Min((int)at, raw.Length - 2);
        double modelLux = raw[i] + (raw[i + 1] - raw[i]) * (at - i);
        return (Sunlight.SkyHorizontalLux(e) - Sunlight.NightSkyLux) / modelLux;
    }

    private static Vector3 Night() => new((float)NightRadianceCdM2);

    /// <summary>
    /// The town's own light in its sky, cd/m2 in linear sRGB, at a few heights and bearings round the eye. Each lit
    /// street lamp's light lands under it and <see cref="GroundReflectance"/> of it goes back up, spread as a lambertian
    /// surface spreads it; the air scatters it once toward the eye, the molecules by Rayleigh's phase function and the haze
    /// by Henyey and Greenstein's, each thinning with its own scale height. Summed along each line of sight, it is brightest
    /// low over the town and dim overhead when the town is small beside the haze's height, and bluer than the lamps since the
    /// molecules scatter blue the most. The light lost on the way is left out: the clear sky's depth is under a quarter. Only
    /// photocell lamps count, as a room's lamps light its floor under a roof. Without it the sky over a lit town was a dark
    /// site's, black in the picture.
    /// </summary>
    public static Glow GlowOf(IReadOnlyList<Lamp> lit, Vector3 eye)
    {
        var lamps = new List<(float X, float Z, Vector3 Up)>();
        foreach (var lamp in lit)
            if (lamp.Photocell)
                lamps.Add((lamp.At.X - eye.X, lamp.At.Z - eye.Z,
                           ColourTemperature.Linear(lamp.Fitting.Kelvin) * (float)(lamp.Fitting.Lumens * GroundReflectance)));
        var values = new Vector3[Glow.Heights.Length * Glow.Bearings];
        if (lamps.Count == 0) return new Glow(values);
        // The ground the eye stands on, lit by the lamps and sending GroundReflectance of it back: what the surfaces that
        // face away from every lamp (a bus's far side, a wall's dark face) are lit by, since nothing else bounces at night.
        var groundLux = Vector3.Zero;
        foreach (var lamp in lit)
            if (lamp.Photocell)
                groundLux += ColourTemperature.Linear(lamp.Fitting.Kelvin) * (float)lamp.Illuminance(eye, Vector3.UnitY);
        var groundLight = LabNoGroundBounce ? Vector3.Zero : groundLux * (float)(GroundReflectance / Math.PI);
        double tauHaze = (Sunlight.ClearSkyTurbidity - 1.0) * Sunlight.RayleighOpticalDepth(0.550);
        Span<double> molecules = stackalloc double[3], haze = stackalloc double[3];
        for (int c = 0; c < 3; c++)
        {
            double um = Sunlight.WavelengthsUm[c];
            molecules[c] = Sunlight.RayleighOpticalDepth(um) / MoleculeScaleMetres;
            haze[c] = tauHaze * Math.Pow(um / 0.550, -1.3) / HazeScaleMetres;
        }
        double g = HazeAsymmetry;
        for (int h = 0; h < Glow.Heights.Length; h++)
            for (int b = 0; b < Glow.Bearings; b++)
            {
                Vector3 to = Glow.Direction(h, b);
                double r = 0, gr = 0, bl = 0;
                double previous = 0.0;
                for (int i = 0; i <= GlowSteps; i++)
                {
                    double along = GlowNearMetres * Math.Pow(GlowFarMetres / GlowNearMetres, i / (double)GlowSteps);
                    double ds = along - previous;
                    previous = along;
                    double px = to.X * along, py = to.Y * along, pz = to.Z * along;
                    double m = Math.Exp(-py / MoleculeScaleMetres), a = Math.Exp(-py / HazeScaleMetres);
                    foreach (var (x, z, up) in lamps)
                    {
                        double vx = px - x, vz = pz - z;
                        double d2 = Math.Max(vx * vx + py * py + vz * vz, GlowPoolMetres * GlowPoolMetres);
                        double d = Math.Sqrt(d2);
                        // Lambertian: the patch's intensity toward the point is its flux / pi times the cosine.
                        double e = py / d / (Math.PI * d2) * ds;
                        double cos = -(vx * to.X + py * to.Y + vz * to.Z) / d;
                        double rayleigh = 3.0 / (16.0 * Math.PI) * (1.0 + cos * cos) * m;
                        double hg = (1.0 - g * g) / (4.0 * Math.PI * Math.Pow(1.0 + g * g - 2.0 * g * cos, 1.5)) * a;
                        r += up.X * e * (molecules[0] * rayleigh + haze[0] * hg);
                        gr += up.Y * e * (molecules[1] * rayleigh + haze[1] * hg);
                        bl += up.Z * e * (molecules[2] * rayleigh + haze[2] * hg);
                    }
                }
                values[h * Glow.Bearings + b] = new Vector3((float)r, (float)gr, (float)bl);
            }
        return new Glow(values) { Ground = groundLight };
    }

    // The line of sight is summed from a metre out to where the haze and the town's light are long gone, in steps
    // growing with distance; a lamp's light leaves a pool a few metres wide, not a point.
    private const int GlowSteps = 40;
    private const double GlowNearMetres = 1.0, GlowFarMetres = 30_000.0, GlowPoolMetres = 5.0;

    /// <summary>The town's glow at <see cref="Heights"/> by <see cref="Bearings"/> directions, read between them.</summary>
    public sealed class Glow
    {
        /// <summary>The heights it is found at, degrees: closer together low down, where it changes fastest.</summary>
        public static readonly float[] Heights = { 0.5f, 2f, 5f, 10f, 17f, 26f, 38f, 52f, 68f, 90f };

        /// <summary>How many bearings round the eye it is found at.</summary>
        public const int Bearings = 16;

        private readonly Vector3[] _values;

        internal Glow(Vector3[] values) => _values = values;

        /// <summary>The radiance of the ground under the horizon from the lamps lighting it at the eye, cd/m2: a lambertian ground of
        /// <see cref="GroundReflectance"/>, so what looks down at it (a face turned from every lamp) is lit by their light bounced.</summary>
        public Vector3 Ground { get; init; }

        /// <summary>The glow straight overhead, cd/m2.</summary>
        public Vector3 Zenith => _values[(Heights.Length - 1) * Bearings];

        internal static Vector3 Direction(int height, int bearing)
        {
            float h = Heights[height] * MathF.PI / 180f, b = bearing * 2f * MathF.PI / Bearings;
            return new Vector3(MathF.Cos(h) * MathF.Sin(b), MathF.Sin(h), -MathF.Cos(h) * MathF.Cos(b));
        }

        /// <summary>The glow toward a direction; below the horizon, the horizon's.</summary>
        public Vector3 Toward(Vector3 to)
        {
            float h = MathF.Asin(Math.Clamp(to.Y, 0f, 1f)) * 180f / MathF.PI;
            int i = 0;
            while (i < Heights.Length - 2 && h > Heights[i + 1]) i++;
            float th = Math.Clamp((h - Heights[i]) / (Heights[i + 1] - Heights[i]), 0f, 1f);
            float b = MathF.Atan2(to.X, -to.Z) / (2f * MathF.PI) * Bearings;
            if (b < 0f) b += Bearings;
            int j = (int)b % Bearings, k = (j + 1) % Bearings;
            float tb = b - MathF.Floor(b);
            Vector3 low = Vector3.Lerp(_values[i * Bearings + j], _values[i * Bearings + k], tb);
            Vector3 high = Vector3.Lerp(_values[(i + 1) * Bearings + j], _values[(i + 1) * Bearings + k], tb);
            return Vector3.Lerp(low, high, th);
        }
    }

    /// <summary>
    /// The share of the horizon model's light left at a sun height below the horizon: the USNO sky illuminance at
    /// that height over its value at the horizon, interpolated geometrically between the three twilight bands.
    /// </summary>
    internal static double TwilightFactor(double elevationDegrees, Twilight bands)
    {
        if (elevationDegrees >= 0) return 1.0;
        double e0 = Sunlight.TwilightLux(0.0);
        var anchors = new (double Height, double Factor)[]
        {
            (0.0, 1.0),
            (bands.Civil, Sunlight.TwilightLux(bands.Civil) / e0),
            (bands.Nautical, Sunlight.TwilightLux(bands.Nautical) / e0),
            (bands.Astronomical, Sunlight.TwilightLux(bands.Astronomical) / e0),
        };
        if (elevationDegrees <= anchors[3].Height) return anchors[3].Factor;
        for (int i = 0; i < 3; i++)
            if (elevationDegrees >= anchors[i + 1].Height)
            {
                double w = (elevationDegrees - anchors[i].Height) / (anchors[i + 1].Height - anchors[i].Height);
                return anchors[i].Factor * Math.Pow(anchors[i + 1].Factor / anchors[i].Factor, w);
            }
        return anchors[3].Factor;
    }

    /// <summary>The model's absolute zenith luminance in kcd/m2 (Preetham 1999, Appendix A.2).</summary>
    public static double ZenithLuminanceKcdM2(double thetaS)
    {
        double chi = (4.0 / 9.0 - Turbidity / 120.0) * (Math.PI - 2.0 * thetaS);
        return (4.0453 * Turbidity - 4.9710) * Math.Tan(chi) - 0.2155 * Turbidity + 2.4192;
    }

    /// <summary>The model's zenith luminance in cd/m2 for a sun height in degrees (the test's form).</summary>
    public static double ZenithLuminanceCdM2(double sunElevationDegrees)
        => ZenithLuminanceKcdM2(Math.PI / 2.0 - sunElevationDegrees * Math.PI / 180.0) * 1000.0;

    private readonly record struct Coefficients(double A, double B, double C, double D, double E);

    private static Coefficients YCoefficients => new(
        0.1787 * Turbidity - 1.4630, -0.3554 * Turbidity + 0.4275, -0.0227 * Turbidity + 5.3251,
        0.1206 * Turbidity - 2.5771, -0.0670 * Turbidity + 0.3703);

    private static double Distribution(double theta, double gamma, double thetaS, Coefficients c)
    {
        double cosTheta = Math.Max(Math.Cos(theta), 1e-4);
        return (1.0 + c.A * Math.Exp(c.B / cosTheta))
             * (1.0 + c.C * Math.Exp(c.D * gamma) + c.E * Math.Cos(gamma) * Math.Cos(gamma));
    }

    /// <summary>
    /// The same direction in the game's axes: the cube is sampled in Filament's frame, whose z is the game's reversed
    /// (<see cref="Axes"/>), so a sky worked out for a game-axes sun has to be read through this or it shows mirrored north to
    /// south, its bright side away from the sun the scene's light comes from.
    /// </summary>
    private static Vector3 GameDirection(int face, float cx, float cy) => Axes.ToGame(FaceDirection(face, cx, cy));

    /// <summary>
    /// A direction for a face and its coordinates in -1 to 1, in Filament's cube map convention (its ibl Cubemap's
    /// getDirectionFor): pixel row 0 is the top of the face.
    /// </summary>
    private static Vector3 FaceDirection(int face, float cx, float cy)
    {
        var d = face switch
        {
            0 => new Vector3(1f, cy, -cx),
            1 => new Vector3(-1f, cy, cx),
            2 => new Vector3(cx, 1f, -cy),
            3 => new Vector3(cx, -1f, cy),
            4 => new Vector3(cx, cy, 1f),
            _ => new Vector3(-cx, cy, -1f),
        };
        return Vector3.Normalize(d);
    }

    /// <summary>
    /// Filament's plain radiance SH basis, the polynomial its IndirectLight::Builder::radiance takes: index l(l+1)+m,
    /// with its signs (x, y, z are the direction, z the polar axis of the l=2 form).
    /// </summary>
    private static void Basis(Vector3 d, Span<double> into)
    {
        double x = d.X, y = d.Y, z = d.Z;
        into[0] = 0.282095;
        into[1] = -0.488603 * y;
        into[2] = 0.488603 * z;
        into[3] = -0.488603 * x;
        into[4] = 1.092548 * x * y;
        into[5] = -1.092548 * y * z;
        into[6] = 0.315392 * (3.0 * z * z - 1.0);
        into[7] = -1.092548 * x * z;
        into[8] = 0.546274 * (x * x - y * y);
    }
}
