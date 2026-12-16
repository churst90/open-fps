using System.Diagnostics;
using System.Numerics;
using OpenFPS.Astronomy;
using OpenFPS.Graphics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Stage 3 step 2 of docs/GRAPHICS.md: the clear sky of Preetham, Shirley and Smits (1999) at turbidity 2.5, its
/// zenith luminance against the paper's formula, its blue zenith and brighter sun side, its cube map and the
/// harmonics the indirect light takes, and the cost of making them.
/// </summary>
public class ClearSkyTests
{
    private readonly ITestOutputHelper _output;
    public ClearSkyTests(ITestOutputHelper output) => _output = output;

    private const double T = ClearSky.Turbidity;

    [Theory]
    [InlineData(10.0)]
    [InlineData(45.0)]
    [InlineData(80.0)]
    public void The_zenith_luminance_follows_the_papers_formula(double sunElevation)
    {
        // Preetham 1999, Appendix A.2: Yz = (4.0453T - 4.9710) tan(chi) - 0.2155T + 2.4192 kcd/m2,
        // chi = (4/9 - T/120)(pi - 2 theta_s).
        double thetaS = Math.PI / 2.0 - sunElevation * Math.PI / 180.0;
        double chi = (4.0 / 9.0 - T / 120.0) * (Math.PI - 2.0 * thetaS);
        double expected = ((4.0453 * T - 4.9710) * Math.Tan(chi) - 0.2155 * T + 2.4192) * 1000.0;
        Assert.Equal(expected, ClearSky.ZenithLuminanceCdM2(sunElevation), 1);
    }

    [Fact]
    public void The_sky_is_bluer_at_the_zenith_than_at_the_horizon_at_noon_and_brightest_near_the_sun()
    {
        // The June solstice at noon at 45 degrees north: the sun about 68 degrees up in the south.
        var sun = Vector3.Normalize(new Vector3(0.0f, 0.93f, -0.37f));
        var zenith = new Vector3(0f, 1f, 0f);
        var northHorizon = new Vector3(0f, 0.02f, -1f);
        Vector3 z = ClearSky.Radiance(sun, zenith);
        Vector3 h = ClearSky.Radiance(sun, Vector3.Normalize(northHorizon));
        Vector3 toSun = ClearSky.Radiance(sun, sun);
        _output.WriteLine($"zenith {z}, north horizon {h}, toward the sun {toSun}");

        Assert.True(z.Z > z.X, $"the zenith is blue: {z}");
        Assert.True(BlueShare(z) > BlueShare(h) + 0.03, $"the zenith is bluer than the horizon: {BlueShare(z)} against {BlueShare(h)}");
        Assert.True(Luma(toSun) > Luma(h) * 1.5f, $"the sky is brightest near the sun: {Luma(toSun)} against {Luma(h)}");
        Assert.True(ClearSky.ZenithLuminanceCdM2(30.0) > ClearSky.ZenithLuminanceCdM2(5.0),
                    "a higher sun makes a brighter zenith");
    }

    [Fact]
    public void The_cube_covers_the_sphere_and_matches_the_model()
    {
        var sun = Vector3.Normalize(new Vector3(0.3f, 0.8f, 0.5f));
        var cube = ClearSky.Make(sun, 16);
        Assert.Equal(6 * 16 * 16 * 4, cube.Faces.Length);
        Assert.Equal(27, cube.RadianceSh.Length);

        // The texel directions and their solid angles must cover the sphere: 4 pi steradians.
        double total = 0;
        float size = cube.Size;
        for (int face = 0; face < 6; face++)
            for (int row = 0; row < size; row++)
            {
                float cy = 1f - 2f * (row + 0.5f) / size;
                for (int column = 0; column < size; column++)
                {
                    float cx = 2f * (column + 0.5f) / size - 1f;
                    total += 4.0 / (size * size) / Math.Pow(1.0 + cx * cx + cy * cy, 1.5);
                }
            }
        // A cube's texels sum to the sphere within their own discretisation: under a tenth of a per cent at 16.
        Assert.InRange(total, 4.0 * Math.PI * 0.999, 4.0 * Math.PI * 1.001);

        // The +y face's middle looks up: face 2 in Filament's order is the sky above, and its texel holds the
        // model's radiance there (the first row of a face is its top, as Filament's cubemap reader takes it).
        int midRow = cube.Size / 2, midColumn = cube.Size / 2;
        float midCy = 1f - 2f * (midRow + 0.5f) / cube.Size, midCx = 2f * (midColumn + 0.5f) / cube.Size - 1f;
        var direction = Vector3.Normalize(new Vector3(midCx, 1f, -midCy));
        int at = ((2 * cube.Size + midRow) * cube.Size + midColumn) * 4;
        var texel = new Vector3(cube.Faces[at], cube.Faces[at + 1], cube.Faces[at + 2]);
        Assert.True(Vector3.Distance(direction, Vector3.UnitY) < 0.1f, $"the +y face's middle is the zenith: {direction}");
        Assert.True(Vector3.Distance(texel, ClearSky.Radiance(sun, Axes.ToGame(direction))) < 1f, $"{texel}");

        // The first harmonic is the average radiance over the sphere.
        double averageLuma = cube.RadianceSh[0] * 0.2126 + cube.RadianceSh[1] * 0.7152 + cube.RadianceSh[2] * 0.0722;
        double mean = averageLuma / (0.282095 * 4.0 * Math.PI);
        Assert.True(mean > 0, "the sky carries light");
    }

    private static Vector3 SunAt(double elevationDegrees)
    {
        double e = elevationDegrees * Math.PI / 180.0;
        return new Vector3(0f, (float)Math.Sin(e), (float)Math.Cos(e));
    }

    [Theory]
    [InlineData(20.0)]
    [InlineData(60.0)]
    public void The_ground_under_the_horizon_is_a_lambertian_one_lit_by_the_sun_and_the_sky(double elevation)
    {
        // Straight down is the -y face's middle: its radiance is the reflectance times the light on a level surface over pi.
        var cube = ClearSky.Make(SunAt(elevation), 32);
        int mid = cube.Size / 2;
        int at = ((3 * cube.Size + mid) * cube.Size + mid) * 4;
        double luma = cube.Faces[at] * 0.2126 + cube.Faces[at + 1] * 0.7152 + cube.Faces[at + 2] * 0.0722;
        double level = Sunlight.DirectNormalLux(elevation) * Math.Sin(elevation * Math.PI / 180.0) + Sunlight.SkyHorizontalLux(elevation);
        double expected = ClearSky.GroundReflectance * level / Math.PI;
        _output.WriteLine($"down {luma:F1} cd/m2, expected {expected:F1} from {level:F0} lux");
        Assert.InRange(luma / expected, 0.99, 1.01);
        double hidden = cube.HiddenLight.X * 0.2126 + cube.HiddenLight.Y * 0.7152 + cube.HiddenLight.Z * 0.0722;
        Assert.InRange(hidden / expected, 0.99, 1.01);
    }

    [Fact]
    public void The_skys_light_is_continuous_through_sunset()
    {
        var above = ClearSky.Make(SunAt(0.01), 16);
        var below = ClearSky.Make(SunAt(-0.01), 16);
        Assert.InRange(below.HorizontalLux / above.HorizontalLux, 0.98, 1.02);
        // The same holds for a direction's radiance, where the two sides use the model's horizon.
        var direction = Vector3.Normalize(new Vector3(0f, 0.5f, 1f));
        Assert.InRange(ClearSky.Radiance(SunAt(-0.01), direction).Length(),
                       0.95f * ClearSky.Radiance(SunAt(0.01), direction).Length(),
                       1.05f * ClearSky.Radiance(SunAt(0.01), direction).Length());
    }

    [Fact]
    public void Twilight_falls_as_the_Naval_Observatorys_tables_between_its_bands()
    {
        // The circular's sky illuminance ratio at civil (-6) and nautical (-12) twilight, and the natural night
        // floor beyond astronomical (-18). The factors are the USNO twilight's own curve, anchored at the bands
        // Astronomy names.
        var bands = new ClearSky.Twilight(Sun.CivilAltitude, Sun.NauticalAltitude, Sun.AstronomicalAltitude);
        Assert.Equal(Sunlight.TwilightLux(Sun.CivilAltitude) / Sunlight.TwilightLux(0.0),
                     ClearSky.TwilightFactor(Sun.CivilAltitude, bands), 12);
        Assert.Equal(Sunlight.TwilightLux(Sun.NauticalAltitude) / Sunlight.TwilightLux(0.0),
                     ClearSky.TwilightFactor(Sun.NauticalAltitude, bands), 12);
        Assert.Equal(1.0, ClearSky.TwilightFactor(0.0, bands), 12);

        var day = ClearSky.Make(SunAt(0.0), 16, bands);
        var civil = ClearSky.Make(SunAt(Sun.CivilAltitude), 16, bands);
        var nautical = ClearSky.Make(SunAt(Sun.NauticalAltitude), 16, bands);
        var astronomical = ClearSky.Make(SunAt(Sun.AstronomicalAltitude), 16, bands);
        var night = ClearSky.Make(SunAt(-30.0), 16, bands);
        Assert.InRange(civil.HorizontalLux / day.HorizontalLux, 0.0034, 0.0046);
        Assert.InRange(nautical.HorizontalLux / day.HorizontalLux, 4.0e-6, 8.0e-6);
        Assert.InRange(astronomical.HorizontalLux, 5.0e-4, 8.0e-4);
        Assert.InRange(night.HorizontalLux, 5.0e-4, 8.0e-4);
        Assert.True(civil.HorizontalLux > nautical.HorizontalLux && nautical.HorizontalLux > astronomical.HorizontalLux);
    }

    [Fact]
    public void A_moonless_night_sky_is_a_dark_sites_two_hundred_microlamberts()
    {
        var cube = ClearSky.Make(SunAt(-30.0), 8);
        // Every texel is the natural night sky, 2e-4 cd/m2, and its horizontal illuminance is pi times it.
        int mid = ((2 * cube.Size + cube.Size / 2) * cube.Size + cube.Size / 2) * 4;
        Assert.Equal((float)ClearSky.NightRadianceCdM2, cube.Faces[mid], 6);
        Assert.Equal(Math.PI * ClearSky.NightRadianceCdM2, cube.HorizontalLux, 4);
    }

    [Fact]
    public void The_sky_cube_costs_a_few_milliseconds()
    {
        var sun = Vector3.Normalize(new Vector3(0.2f, 0.7f, -0.6f));
        ClearSky.Make(sun, 8);   // warm up the code paths and the JIT
        var clock = Stopwatch.StartNew();
        var cube = ClearSky.Make(sun);
        clock.Stop();
        _output.WriteLine($"a {cube.Size}x{cube.Size} face cube and its harmonics: {clock.Elapsed.TotalMilliseconds:F2} ms, "
                          + $"{cube.HorizontalLux:F0} lux horizontal");
        Assert.True(cube.HorizontalLux > 1000, $"a daylit sky sheds thousands of lux: {cube.HorizontalLux}");
        Assert.True(clock.Elapsed.TotalMilliseconds < 1000, "a cube is not a frame's work");
    }

    // A town of street lamps 30 m apart filling 600 m by 600 m north of the eye, which stands at its southern edge.
    private static List<Lamp> Town(double lumens, bool photocell = true)
    {
        var lamps = new List<Lamp>();
        for (int i = 0; i < 20; i++)
            for (int j = 0; j < 20; j++)
                lamps.Add(new Lamp(lamps.Count, new Vector3(-300f + 30f * i, 9f, -20f - 30f * j), -Vector3.UnitY,
                                   new Luminaire(lumens, 4000.0, 60.0, 75.0), photocell));
        return lamps;
    }

    [Fact]
    public void A_lit_town_glows_in_its_sky_lowest_over_it_and_bluer_than_its_lamps()
    {
        var eye = new Vector3(0f, 1.7f, 0f);
        var clock = Stopwatch.StartNew();
        var glow = ClearSky.GlowOf(Town(14_500), eye);
        clock.Stop();
        var overTown = Vector3.Normalize(new Vector3(0f, 0.035f, -1f));
        var away = Vector3.Normalize(new Vector3(0f, 0.035f, 1f));
        float zenith = Luma(glow.Zenith), low = Luma(glow.Toward(overTown)), behind = Luma(glow.Toward(away));
        _output.WriteLine($"400 lamps: overhead {zenith:G3} cd/m2, low over the town {low:G3}, low away {behind:G3}, "
                          + $"colour {glow.Zenith}, {clock.Elapsed.TotalMilliseconds:F0} ms");

        // Five to a hundred times a dark site's 2e-4: a suburb to a town centre (Kyba et al. 2015 measure 1 to 25 mcd/m2
        // under cities' clear skies).
        Assert.InRange(zenith, 1e-3f, 2e-2f);
        Assert.True(low > zenith, $"the glow is brightest low over the town: {low} against {zenith}");
        Assert.True(low > 1.5f * behind, $"and dimmer low on the far side: {low} against {behind}");
        Assert.True(BlueShare(glow.Zenith) > BlueShare(ColourTemperature.Linear(4000.0)),
                    "the air scatters the lamps' blue the most");
        Assert.Equal(2f * zenith, Luma(ClearSky.GlowOf(Town(29_000), eye).Zenith), 2f * zenith * 1e-4f);
        Assert.True(clock.Elapsed.TotalMilliseconds < 2000, "found on the sky's own thread, a few times a minute at most");
    }

    [Fact]
    public void Lamps_under_a_roof_and_a_dark_town_leave_the_night_sky_a_dark_sites()
    {
        var eye = new Vector3(0f, 1.7f, 0f);
        Assert.Equal(Vector3.Zero, ClearSky.GlowOf(Town(14_500, photocell: false), eye).Zenith);
        Assert.Equal(Vector3.Zero, ClearSky.GlowOf(new List<Lamp>(), eye).Zenith);

        var night = ClearSky.Make(SunAt(-30.0), 16);
        var glow = ClearSky.GlowOf(Town(14_500), eye);
        var lit = ClearSky.Make(SunAt(-30.0), 16, glow: glow);
        Assert.Equal(night.HorizontalLux, ClearSky.Make(SunAt(-30.0), 16, glow: ClearSky.GlowOf(new List<Lamp>(), eye)).HorizontalLux, 12);
        Assert.True(lit.HorizontalLux > night.HorizontalLux + Math.PI * Luma(glow.Zenith) * 0.9,
                    $"the town's glow lights the ground: {lit.HorizontalLux} against {night.HorizontalLux}");
    }

    [Fact]
    public void A_lamp_lights_the_ground_and_the_ground_sends_GroundReflectance_of_it_back_down_the_cube()
    {
        // The bus's far side at night (12-14 capture): nothing bounced, so a face turned from every lamp was lit by the dark
        // site's sky alone and read darker than the road. The lit ground under the horizon is the light it takes.
        var eye = new Vector3(0f, 1.7f, 0f);
        var lamp = new Lamp(1, new Vector3(0f, 9f, 0f), -Vector3.UnitY, new Luminaire(14_500, 4000.0, 60.0, 75.0), true);
        var glow = ClearSky.GlowOf(new List<Lamp> { lamp }, eye);
        double lux = lamp.Illuminance(eye, Vector3.UnitY);
        float expected = (float)(lux * ClearSky.GroundReflectance / Math.PI);
        _output.WriteLine($"{lux:F1} lux on the ground under a lamp, so {Luma(glow.Ground):G3} cd/m2 sent back up; a dark site's is {ClearSky.NightRadianceCdM2:G3}");
        Assert.Equal(expected, Luma(glow.Ground), expected * 1e-3f);
        Assert.True(Luma(glow.Ground) > 1000.0 * ClearSky.NightRadianceCdM2);

        var plain = ClearSky.Make(SunAt(-30.0), 8);
        var lit = ClearSky.Make(SunAt(-30.0), 8, glow: glow);
        int down = 3 * 8 * 8 * 4 + 4 * 4 + 4 * 4 * 4;   // the -y face's middle texel
        Assert.True(Luma(new Vector3(lit.Faces[down], lit.Faces[down + 1], lit.Faces[down + 2])) > 100f * Luma(new Vector3(plain.Faces[down], plain.Faces[down + 1], plain.Faces[down + 2])));
        Assert.Equal(Vector3.Zero, ClearSky.GlowOf(new List<Lamp> { lamp with { Photocell = false } }, eye).Ground);
        Assert.Equal(Vector3.Zero, ClearSky.GlowOf(new List<Lamp>(), eye).Ground);
    }

    [Fact]
    public void A_sun_a_third_of_the_way_up_leaves_a_neutral_horizon_and_a_low_sun_an_orange_one()
    {
        // Preetham's own colour put a peach band at the horizon at a sun 21 degrees up; the reference sky (tools/sky_chroma.py)
        // is near white there (Rayleigh's blue from a long path is balanced by the haze's and the ground's light)
        // and still orange toward a sun at 5 degrees.
        var high = SunAt(21.0);
        var away = Vector3.Normalize(new Vector3(0f, 0.02f, -1f));
        var cool = ClearSky.Radiance(high, away);
        Assert.InRange(cool.X / cool.Z, 0.8f, 1.3f);
        var low = SunAt(5.0);
        var toward = Vector3.Normalize(new Vector3(0f, 0.02f, 1f));
        var warm = ClearSky.Radiance(low, toward);
        Assert.True(warm.X > 2.5f * warm.Z, $"a low sun's horizon is orange: {warm}");
        var zenith = ClearSky.Radiance(high, Vector3.UnitY);
        Assert.True(zenith.Z > 1.4f * zenith.X, "and the zenith stays blue");
    }

    [Fact]
    public void The_sun_has_an_aureole_in_the_picture_and_not_in_the_light()
    {
        // Forward scattering puts about 2 per cent of the direct beam in the sky within 20 degrees of the sun. The renderer
        // draws it per pixel (aureole.mat) from the figures the cube hands over; the cube's faces, the reflections and the
        // light keep the plain sky, and the aureole is absent at night.
        var sun = SunAt(21.0);
        var cube = ClearSky.Make(sun);
        var plain = ClearSky.Radiance(sun, sun);
        Assert.NotNull(cube.Aureole);
        var a = cube.Aureole!;
        Assert.Equal(8, a.Length);
        // The sun is to the game's north (+z), which is Filament's -z: the aureole's direction is in Filament's axes.
        Assert.True(a[2] < -0.9f * 0.93f, $"the aureole's direction is Filament's: {a[0]} {a[1]} {a[2]}");
        Assert.Equal((float)ClearSky.AureoleRadius, a[6]);
        Assert.Equal((float)ClearSky.AureoleReach, a[7]);
        // Its peak is far brighter than the sky round it.
        Assert.True(Luma(new Vector3(a[3], a[4], a[5])) > 100f * Luma(plain), "the aureole's peak stands out from the sky");
        // The faces stay the plain sky: no texel is brighter than the model's own sky at the sun, a little over.
        float brightest = 0f;
        for (int at = 0; at < cube.Faces.Length; at += 4)
            brightest = MathF.Max(brightest, Luma(new Vector3(cube.Faces[at], cube.Faces[at + 1], cube.Faces[at + 2])));
        Assert.True(brightest < 3f * Luma(plain), $"the faces carry no aureole: {brightest} against {Luma(plain)}");
        Assert.InRange(cube.HorizontalLux / Sunlight.SkyHorizontalLux(21.0), 0.9, 1.1);

        var night = ClearSky.Make(SunAt(-30.0));
        Assert.Null(night.Aureole);
    }

    [Fact]
    public void The_aureoles_law_falls_to_nothing_at_its_reach_without_a_step()
    {
        // Cut off at its reach the law still held 1.8e-4 of its peak, a few thousand cd/m2: a circle with a hard edge round the
        // sun. The window brings it to zero with no slope, and leaves the inner half as it was.
        Assert.Equal(1.0, ClearSky.AureoleShape(0.0), 12);
        Assert.Equal(0.5, ClearSky.AureoleShape(ClearSky.AureoleRadius), 12);
        double inner = ClearSky.AureoleReach * 0.5;
        Assert.Equal(1.0 / (1.0 + inner * inner / (ClearSky.AureoleRadius * ClearSky.AureoleRadius)), ClearSky.AureoleShape(inner), 12);
        Assert.Equal(0.0, ClearSky.AureoleShape(ClearSky.AureoleReach), 12);
        double previous = ClearSky.AureoleShape(0.0);
        for (int i = 1; i <= 2000; i++)
        {
            double share = ClearSky.AureoleShape(ClearSky.AureoleReach * i / 2000.0);
            Assert.True(share <= previous, $"the aureole never brightens going outward: {share} after {previous} at step {i}");
            previous = share;
        }
        double nearReach = ClearSky.AureoleShape(ClearSky.AureoleReach * 0.999);
        Assert.True(nearReach < 1e-8, $"no step at the reach: {nearReach} left a thousandth short of it");
    }

    [Fact]
    public void Leaving_out_the_ground_bounce_keeps_the_towns_sky_glow()
    {
        var eye = new Vector3(0f, 1.7f, 0f);
        var lamp = new Lamp(1, new Vector3(0f, 9f, 0f), -Vector3.UnitY, new Luminaire(14_500, 4000.0, 60.0, 75.0), true);
        var all = ClearSky.GlowOf(new List<Lamp> { lamp }, eye);
        var old = ClearSky.LabNoGroundBounce;
        try
        {
            ClearSky.LabNoGroundBounce = true;
            var noBounce = ClearSky.GlowOf(new List<Lamp> { lamp }, eye);
            Assert.Equal(Vector3.Zero, noBounce.Ground);
            Assert.Equal(all.Zenith, noBounce.Zenith);
        }
        finally { ClearSky.LabNoGroundBounce = old; }
    }

    private static float Luma(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
    private static float BlueShare(Vector3 c) => c.Z / MathF.Max(1e-6f, c.X + c.Y + c.Z);
}
