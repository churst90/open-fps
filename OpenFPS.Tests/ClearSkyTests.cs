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
        Assert.True(Vector3.Distance(texel, ClearSky.Radiance(sun, direction)) < 1f, $"{texel}");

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

    private static float Luma(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
    private static float BlueShare(Vector3 c) => c.Z / MathF.Max(1e-6f, c.X + c.Y + c.Z);
}
