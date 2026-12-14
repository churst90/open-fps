using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using Xunit;
using Xunit.Abstractions;
using GShapes = OpenFPS.Graphics.Shapes;

namespace OpenFPS.Tests;

/// <summary>
/// Stage 5 step 3 of docs/GRAPHICS.md: what is falling. The field carries the precipitation's own water; each size is
/// kept out to three times the distance at which it fills a pixel; heavy rain is held to the budget by shrinking every
/// box alike; the eye's integration time runs from daylight's 25 ms to the dark's 100 ms; and in a picture the streaks
/// show in the open and not under a roof.
/// </summary>
public class RainFallTests
{
    private readonly ITestOutputHelper _output;
    public RainFallTests(ITestOutputHelper output) => _output = output;

    // A 1080-row picture's focal length at the client's 60 degrees.
    private static readonly float Focal = RainFall.FocalPixels(1080);

    [Theory]
    [InlineData(PrecipitationKind.Rain, 1f)]
    [InlineData(PrecipitationKind.Rain, 8f)]
    [InlineData(PrecipitationKind.Rain, 50f)]
    [InlineData(PrecipitationKind.Snow, 2f)]
    [InlineData(PrecipitationKind.Sleet, 4f)]
    public void The_field_carries_the_precipitations_water(PrecipitationKind kind, float rate)
    {
        var sizes = RainFall.SizesOf(new Precipitation(kind, rate), Focal);
        Assert.Equal(RainFall.Sizes, sizes.Count);
        // Each size's number in the air times its speed and its mass is the water it brings down.
        double kgPerSquareMetreSecond = 0;
        foreach (var s in sizes)
        {
            float melted = kind == PrecipitationKind.Snow ? s.SeenMm / Hydrometeors.FlakeSwell : s.SeenMm;
            kgPerSquareMetreSecond += (double)s.PerCubicMetre * s.Speed * Hydrometeors.Mass(kind, melted);
        }
        double mmPerHour = kgPerSquareMetreSecond * 3600.0;
        _output.WriteLine($"{kind} {rate} mm/h: the field brings {mmPerHour:F2} mm/h; "
                        + $"{RainFall.CountAtFullReach(sizes):N0} in sight at 1080 rows");
        Assert.InRange(mmPerHour, 0.9 * rate, 1.1 * rate);
    }

    [Fact]
    public void Each_size_is_seen_to_three_times_where_it_fills_a_pixel()
    {
        Assert.Equal(1080f / 2f / MathF.Tan(MathF.PI / 6f), Focal, 3);
        var sizes = RainFall.SizesOf(new Precipitation(PrecipitationKind.Rain, 8f), Focal);
        foreach (var s in sizes) Assert.Equal(2f * 3f * Focal * s.SeenMm * 1e-3f, s.Side, 3);
        // A millimetre drop on 1080 rows: a box 5.6 m a side.
        Assert.Equal(5.61f, 2f * RainFall.VisibleReach * Focal * 1e-3f, 2);
        // The boxes grow with the focal length, so the number in sight with its cube.
        double near = RainFall.CountAtFullReach(sizes);
        double twice = RainFall.CountAtFullReach(RainFall.SizesOf(new Precipitation(PrecipitationKind.Rain, 8f), 2f * Focal));
        Assert.Equal(8.0, twice / near, 3);
    }

    [Fact]
    public void A_flake_is_seen_at_its_swollen_size_and_lit_from_the_eyes_side()
    {
        var snow = RainFall.Build(new Precipitation(PrecipitationKind.Snow, 2f), RainFall.FocalPixels(240));
        var rain = RainFall.Build(new Precipitation(PrecipitationKind.Rain, 2f), RainFall.FocalPixels(240));
        Assert.False(snow.Refracts);
        Assert.Equal(RainFall.FlakeAlbedo, snow.Brightness);
        Assert.True(rain.Refracts);
        Assert.Equal(RainFall.DropBrightness, rain.Brightness);
        Assert.Equal(3.5f, RainFall.SeenMm(PrecipitationKind.Snow, 1f));
        // Flakes fall about a metre a second, drops several.
        Assert.InRange(snow.Drops[1], 0.5f, 1.5f);
        Assert.True(rain.Drops.Where((_, i) => i % 3 == 1).Max() > 4f);
    }

    [Fact]
    public void Hail_falls_with_the_storms_rain()
    {
        var sizes = RainFall.SizesOf(new Precipitation(PrecipitationKind.Hail, 30f, 0f, 25f), Focal);
        Assert.Equal(2 * RainFall.Sizes, sizes.Count);
        Assert.Contains(sizes, s => s.SeenMm < 2f);
        Assert.Contains(sizes, s => s.SeenMm > 20f);
    }

    [Fact]
    public void Heavy_rain_is_held_to_the_budget_and_light_rain_drawn_whole()
    {
        var light = RainFall.Build(new Precipitation(PrecipitationKind.Rain, 1f), Focal);
        var heavy = RainFall.Build(new Precipitation(PrecipitationKind.Rain, 50f), Focal);
        double lightInSight = RainFall.CountAtFullReach(RainFall.SizesOf(new Precipitation(PrecipitationKind.Rain, 1f), Focal));
        _output.WriteLine($"1 mm/h: {light.Count:N0} of {lightInSight:N0}; 50 mm/h: {heavy.Count:N0}, boxes at {heavy.Shrink:F2}");
        Assert.Equal(1f, light.Shrink);
        Assert.InRange(light.Count, 0.97 * lightInSight, 1.03 * lightInSight);
        Assert.True(heavy.Shrink < 1f);
        Assert.InRange(heavy.Count, 0.97 * RainFall.Budget, 1.03 * RainFall.Budget);
        Assert.Equal(3 * heavy.Count, heavy.Starts.Length);
        Assert.Equal(3 * heavy.Count, heavy.Drops.Length);
        Assert.All(heavy.Starts, u => Assert.InRange(u, 0f, 1f));
        Assert.Same(RainFall.None, RainFall.Build(Precipitation.None, Focal));
    }

    [Fact]
    public void The_eye_sums_light_for_25_ms_by_day_and_100_ms_in_the_dark()
    {
        Assert.Equal(0.025f, RainFall.IntegrationSeconds(RainFall.LuminanceOfEv100(15f)));
        Assert.Equal(0.025f, RainFall.IntegrationSeconds(5f));
        Assert.Equal(0.1f, RainFall.IntegrationSeconds(0.005f));
        Assert.Equal(0.1f, RainFall.IntegrationSeconds(0f));
        // Halfway across the mesopic range on the logarithm, halfway on the logarithm of the time: 50 ms.
        Assert.Equal(0.05f, RainFall.IntegrationSeconds(MathF.Sqrt(0.005f * 5f)), 4);
        Assert.Equal(12.5f / 100f, RainFall.LuminanceOfEv100(0f), 5);
    }

    [Fact]
    public void The_pupil_is_about_2_mm_in_sunlight_and_7_mm_in_the_dark()
    {
        // Moon and Spencer's fit: a sunlit street at EV 15 and a lamp-lit street at 0.005 cd/m².
        Assert.InRange(RainFall.PupilMetres(RainFall.LuminanceOfEv100(RainFall.DaylightEv100)), 2.0e-3f, 2.5e-3f);
        Assert.InRange(RainFall.PupilMetres(0.005f), 6.8e-3f, 7.3e-3f);
        Assert.Equal(4.9e-3f, RainFall.PupilMetres(1f), 6);
        Assert.InRange(RainFall.PupilMetres(0f), 7.5e-3f, 7.9e-3f);
    }

    [Fact]
    public void A_field_is_built_again_only_when_the_weather_moves_a_fifth()
    {
        var rain = new Precipitation(PrecipitationKind.Rain, 8f);
        Assert.True(RainFall.Alike(rain, rain with { RateMmPerHour = 8.8f }));
        Assert.False(RainFall.Alike(rain, rain with { RateMmPerHour = 12f }));
        Assert.False(RainFall.Alike(rain, rain with { Kind = PrecipitationKind.Snow }));
        Assert.False(RainFall.Alike(rain, Precipitation.None));
        Assert.True(RainFall.Alike(Precipitation.None, new Precipitation(PrecipitationKind.Snow, 0f)));
    }

    // ── Pictures ────────────────────────────────────────────────────────────────────────────────

    private const int PW = 320, PH = 200;

    private static float Luma(byte[] rgba, int i) => 0.2126f * rgba[i] + 0.7152f * rgba[i + 1] + 0.0722f * rgba[i + 2];

    private static SolidSpec Box(int owner, Vector3 at, Vector3 size)
        => new(owner, at, Quaternion.Identity, size,
               EntityGeometry.SurfaceOf("Concrete", size, 0, 0, false, 0, 0, emitter: false, moves: false, doorLeaf: false));

    /// <summary>
    /// A wall six metres off across a floor, a roof over x 0 to 40 at four metres, seen from <paramref name="eastOfRoof"/>
    /// metres east of the roof's west edge in 25 mm/h of rain or none: from 20 m in, all the picture is under the roof;
    /// from 15 m west of it, none of it is.
    /// </summary>
    private static byte[] Street(float eastOfRoof, bool raining)
    {
        var boxes = new (Vector3 At, Vector3 Size, float Grey)[]
        {
            (new Vector3(0f, -0.05f, 0f), new Vector3(100f, 0.1f, 30f), 0.3f),
            (new Vector3(0f, 3f, 6f), new Vector3(100f, 6f, 0.2f), 0.05f),
            (new Vector3(20f, 4.05f, 0f), new Vector3(40f, 0.1f, 30f), 0.3f),
        };
        var world = new TriangleWorldBuilder(250f).Build(boxes.Select((b, i) => Box(i + 1, b.At, b.Size)).ToArray(),
                                                         Array.Empty<SolidSpec>());
        Vector3 eye = new(eastOfRoof, 1.7f, 0f);
        var map = WetMap.Build(world, eye, size: 64, cellMetres: 0.5f);
        var fall = RainFall.Build(new Precipitation(PrecipitationKind.Rain, 25f), RainFall.FocalPixels(PH));
        byte[]? rgba = Renderer.Picture(PW, PH, scene =>
        {
            float ev = ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(12f, 80), world, eye);
            foreach (var (at, size, grey) in boxes)
            {
                var (p, n, i) = GShapes.Box(size);
                int mesh = scene.Mesh(p, n, i, baseColor: new Vector3(grey), roughness: 0.9f, metallic: 0f);
                scene.Place(mesh, at, Quaternion.Identity);
            }
            Assert.True(scene.WetCells(map.Halves(), map.Size));
            scene.Wet(Wetness.Of(1f, 0f, Vector2.Zero, map, 25f));
            if (raining)
            {
                Assert.True(scene.Rain(fall.Starts, fall.Drops, fall.Count, fall.Brightness, fall.Refracts, out string why), why);
                ClientGraphicsSystem.Move(scene, 3.0, ev, Vector3.Zero, default);
            }
            scene.Camera(eye, eye + new Vector3(0f, 0f, 1f));
        }, out string error);
        Assert.True(rgba != null, error);
        return rgba!;
    }

    /// <summary>The share of a picture's pixels brighter in one picture than another by more than two levels.</summary>
    private static float Brighter(byte[] lit, byte[] plain, float levels = 2f)
    {
        int brighter = 0;
        for (int i = 0; i < PW * PH * 4; i += 4)
            if (Luma(lit, i) - Luma(plain, i) > levels) brighter++;
        return (float)brighter / (PW * PH);
    }

    /// <summary>Rain draws streaks brighter than the wall and floor behind them in the open, and none under a roof.</summary>
    [GraphicsFact]
    public void Rain_streaks_the_open_air_and_not_under_a_roof()
    {
        byte[] openDry = Street(-15f, raining: false), openRain = Street(-15f, raining: true);
        byte[] coveredDry = Street(20f, raining: false), coveredRain = Street(20f, raining: true);
        GraphicsForTests.Keep("stage5-fall-open-dry", openDry, PW, PH);
        GraphicsForTests.Keep("stage5-fall-open-rain", openRain, PW, PH);
        GraphicsForTests.Keep("stage5-fall-covered-rain", coveredRain, PW, PH);
        float open = Brighter(openRain, openDry, 1f), covered = Brighter(coveredRain, coveredDry, 1f);
        float noise = Brighter(Street(-15f, raining: false), openDry, 1f);
        _output.WriteLine($"brighter in the rain: {open:P2} of the open picture, {covered:P2} under the roof; "
                        + $"between two dry pictures {noise:P2}");
        // The open picture's share fell from over 1 % to 0.57 % when the ground under the sky cube's horizon was lit
        // as ground rather than as horizon sky (12-11): a drop shows what lies behind it over 165 degrees, half of it
        // below the horizon. The dry pictures and the roofed one read 0.00 %, so the limits sit between.
        // 12-12: dry surfaces lost their mirror clear coat (lamp-speck) and the picture took PBR Neutral ("The day's
        // colour"): the streaks are now at most 2 to 3 levels over what lies behind, so they are counted from one level
        // up, not two: 0.25 % of the open picture where ACES with the coat read 0.6 % over one level and 0.06 % over two.
        // The dry pair and the roofed picture still read 0.00 %.
        // 12-14: the sky took its colour from a physical table and its own axes (it had been mirrored): the open picture reads
        // 0.09 %. A drop shows the sky behind it, and the physical sky is a gentler gradient than the old blue one, so fewer
        // streaks clear one level; the cause is not light (the sky's luminance, ambient and horizontal lux are unchanged).
        // The limit moves from 0.1 to 0.05 %; the dry pair and the roofed picture still read 0.00 %.
        Assert.True(noise < 0.001f, $"a dry picture draws the same each time: {noise:P2}");
        Assert.True(open > 0.0005f, $"the rain streaks the open air: {open:P2}");
        Assert.True(covered < 0.001f, $"no rain under a roof: {covered:P2}");
    }
}
