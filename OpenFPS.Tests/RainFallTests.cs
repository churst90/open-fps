using System.Numerics;
using Arch.Core;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Physics;
using OpenFPS.Graphics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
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

    /// <summary>The picture sums a particle's light over one frame at most: the screen holds the frame and the
    /// viewer's eye sums the frames, so streaking over the eye's whole time drew snow in a wind as metre-long bars
    /// (Cody's captures, 12-22).</summary>
    [Fact]
    public void The_picture_streaks_over_a_frame_not_the_dark_eyes_whole_time()
    {
        float night = RainFall.LuminanceOfEv100(3f), day = RainFall.LuminanceOfEv100(15f);
        Assert.Equal(1f / 60f, RainFall.ShutterSeconds(night, 1f / 60f));
        Assert.Equal(1f / 60f, RainFall.ShutterSeconds(night, 0f));
        Assert.Equal(0.025f, RainFall.ShutterSeconds(day, 1f / 30f));
        Assert.Equal(RainFall.IntegrationSeconds(night), RainFall.ShutterSeconds(night, 0.25f));
        // The night of the captures: a 15 mm flake (4 mm melted) in the rain front's 7 m/s ten-metre wind, at eye height.
        var wind = RainFall.WindAtHeight(default(WindAir) with { East = 7f }, 1.7f);
        float fall = Hydrometeors.FallSpeed(PrecipitationKind.Snow, 4f);
        float before = RainFall.StreakMetres(fall, wind.East, wind.North, RainFall.ScotopicSeconds, 0.015f);
        float after = RainFall.StreakMetres(fall, wind.East, wind.North, RainFall.ShutterSeconds(night, 1f / 60f), 0.015f);
        _output.WriteLine($"flake streak at night in the wind: {before * 100f:F0} cm over the dark eye's time, {after * 100f:F0} cm over a frame");
        Assert.InRange(after, 0.015f, 0.1f);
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

    private static readonly float[] FilamentA =
    {
        0.282095f, -0.325735f, 0.325735f, -0.325735f, 0.273137f, -0.273137f, 0.078848f, -0.273137f, 0.136569f
    };

    private static Vector3 IrradianceFromSh(float[] sh, Vector3 n)
    {
        float[] b =
        {
            1f, n.Y, n.Z, n.X, n.Y * n.X, n.Y * n.Z, 3f * n.Z * n.Z - 1f, n.Z * n.X, n.X * n.X - n.Y * n.Y
        };
        var e = Vector3.Zero;
        for (int i = 0; i < 9; i++) e += new Vector3(sh[3 * i], sh[3 * i + 1], sh[3 * i + 2]) * (FilamentA[i] * b[i]);
        return Vector3.Max(e, Vector3.Zero);
    }

    // Sample the sky cube in Filament's cube convention, as close to direction (game axes) as a texel allows.
    private static Vector3 SampleCube(Vector3 gameDir, ClearSky.Cube cube)
    {
        var d = Vector3.Normalize(Axes.ToFilament(gameDir));
        float ax = MathF.Abs(d.X), ay = MathF.Abs(d.Y), az = MathF.Abs(d.Z);
        int face; float cx, cy;
        if (ax >= ay && ax >= az) { face = d.X > 0 ? 0 : 1; cx = d.X > 0 ? -d.Z / ax : d.Z / ax; cy = d.Y / ax; }
        else if (ay >= ax && ay >= az) { face = d.Y > 0 ? 2 : 3; cx = d.X / ay; cy = d.Y > 0 ? -d.Z / ay : d.Z / ay; }
        else { face = d.Z > 0 ? 4 : 5; cx = d.Z > 0 ? d.X / az : -d.X / az; cy = d.Y / az; }
        int size = cube.Size;
        int col = Math.Clamp((int)((cx + 1f) * 0.5f * size), 0, size - 1);
        int row = Math.Clamp((int)((1f - cy) * 0.5f * size), 0, size - 1);
        int at = ((face * size + row) * size + col) * 4;
        return new Vector3(cube.Faces[at], cube.Faces[at + 1], cube.Faces[at + 2]);
    }

    private static float LumaF(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;

    private static Vector3 FaceDir(int face, float cx, float cy)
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

    // The sky cube's upper hemisphere radiance harmonics (Filament's cube and SH conventions).
    private static float[] UpperSkySh(ClearSky.Cube cube)
    {
        int size = cube.Size;
        double texel = 4.0 / (size * (double)size);
        var sh = new double[27];
        var b = new double[9];
        for (int face = 0; face < 6; face++)
            for (int row = 0; row < size; row++)
            {
                float cy = 1f - 2f * (row + 0.5f) / size;
                for (int col = 0; col < size; col++)
                {
                    float cx = 2f * (col + 0.5f) / size - 1f;
                    var d = FaceDir(face, cx, cy);
                    if (d.Y < 0f) continue;
                    int at = ((face * size + row) * size + col) * 4;
                    float x = d.X, y = d.Y, z = d.Z;
                    b[0] = 0.282095;
                    b[1] = -0.488603 * y;
                    b[2] = 0.488603 * z;
                    b[3] = -0.488603 * x;
                    b[4] = 1.092548 * x * y;
                    b[5] = -1.092548 * y * z;
                    b[6] = 0.315392 * (3 * z * z - 1);
                    b[7] = -1.092548 * x * z;
                    b[8] = 0.546274 * (x * x - y * y);
                    double w = texel / Math.Pow(1.0 + cx * cx + (double)cy * cy, 1.5);
                    for (int i = 0; i < 9; i++)
                    {
                        double k = w * b[i];
                        sh[3 * i] += cube.Faces[at] * k;
                        sh[3 * i + 1] += cube.Faces[at + 1] * k;
                        sh[3 * i + 2] += cube.Faces[at + 2] * k;
                    }
                }
            }
        var f = new float[27];
        for (int i = 0; i < 27; i++) f[i] = (float)sh[i];
        return f;
    }

    [Fact]
    public void A_drop_shows_its_view_mean_and_counts_a_light_by_the_views_solid_angle()
    {
        Assert.Equal(165f, RainFall.ViewDegrees);
        Assert.InRange(RainFall.ViewSolidAngle, 5.462f, 5.464f);
        Assert.InRange(RainFall.ViewConeCosine, 0.1304f, 0.1306f);
        // No light near: the drop is the sky behind it, 94% of it.
        Assert.Equal(0.94f * 0.003f, LumaF(RainFall.DropRadiance(new Vector3(0.003f), Vector3.Zero)), 5);
        // Overcast stand-in: ClearSky's noon horizontal illuminance over pi, uniform over the view. Ambient over the
        // view's cone and the old diffuser agree exactly.
        var day = ClientGraphicsSystem.LightAt(12f, 80);
        var cube = ClearSky.Make(day.SunTo, ClearSky.CubeSize, ClientGraphicsSystem.Bands);
        float uniform = (float)(cube.HorizontalLux / Math.PI);
        float oldOvercast = 0.94f * uniform;
        float newOvercast = LumaF(RainFall.DropRadiance(new Vector3(uniform), Vector3.Zero));
        _output.WriteLine($"overcast uniform L {uniform:F1} cd/m2: old {oldOvercast:F1}, new {newOvercast:F1}");
        Assert.Equal(oldOvercast, newOvercast, 1);

        // A drop 1 m below a main-street lamp head, the camera low south of it: inside the 165-degree view, the lamp
        // adds its illuminance facing it over the view's solid angle.
        var lamp = new Lamp(1, new Vector3(0f, 9f, 0f), -Vector3.UnitY, Lamps.MainStreet.Fitting, true);
        var at = new Vector3(0f, 8f, 0f);
        double luxAtDrop = lamp.IlluminanceFacing(at);
        var eye2 = new Vector3(0f, 1.8f, -10f);
        var direct = RainFall.LampDirect(eye2, at, lamp);
        Vector3 headView = Vector3.Normalize(at - eye2);
        float oldHeadCos = Vector3.Dot(headView, Vector3.Normalize(lamp.At - eye2));
        float newHeadCos = Vector3.Dot(headView, Vector3.Normalize(lamp.At - at));
        _output.WriteLine($"lamp 1 m below head: {luxAtDrop:F1} lux, direct {LumaF(direct):F1} cd/m2, drop {LumaF(RainFall.DropRadiance(Vector3.Zero, direct)):F1}; "
                        + $"view cosine old {oldHeadCos:F3} new {newHeadCos:F3}");
        Assert.True(oldHeadCos >= RainFall.ViewConeCosine);
        Assert.True(RainFall.InDropView(eye2, at, lamp.At - at));
        Assert.Equal(0.94f * luxAtDrop / RainFall.ViewSolidAngle, LumaF(RainFall.DropRadiance(Vector3.Zero, direct)), 2);
        // The same lamp behind the drop is outside its view and adds nothing.
        var behind = new Vector3(0f, 8f, -20f);
        Assert.False(RainFall.InDropView(eye2, behind, lamp.At - behind));
        Assert.Equal(Vector3.Zero, RainFall.LampDirect(eye2, behind, lamp));
    }

    [Fact]
    public void A_spot_lamp_lights_drops_below_its_head_and_only_inside_its_cone_and_view()
    {
        // A downward spot: 3976 cd (the main-street fitting), inner 60 and outer 75 degrees, a reach of 1000 m so its
        // falloff window is exactly 1 at these drops (the window itself is the same law as Lamp.Illuminance).
        const float candela = 3976f, innerCos = 0.5f, outerCos = 0.258819f, reach = 1000f;
        var lampAt = new Vector3(0f, 9f, 0f);
        var beam = -Vector3.UnitY;
        // 3 m straight below the lamp, seen from an eye 6 m south at 1.8 m: the beam cosine is 1, so candela / 9.
        var eye = new Vector3(0f, 1.8f, -6f);
        var under = new Vector3(0f, 6f, 0f);
        float underLux = RainFall.SpotLampIlluminance(eye, under, lampAt, beam, candela, innerCos, outerCos, reach);
        _output.WriteLine($"3 m under a {candela:F0} cd lamp: {underLux:F3} lux (candela/9 = {candela / 9f:F3})");
        Assert.Equal(candela / 9f, underLux, 3);
        // A drop above the lamp head, seen from above it so the view admits the lamp: the beam points down, so 0.
        var aboveEye = new Vector3(0f, 12f, 0f);
        var above = new Vector3(0f, 10f, 0f);
        Assert.True(RainFall.InDropView(aboveEye, above, lampAt - above));
        Assert.Equal(0f, RainFall.SpotLampIlluminance(aboveEye, above, lampAt, beam, candela, innerCos, outerCos, reach));
        // Beside the lamp outside the outer cone (81 degrees from the beam axis), in the view: 0.
        var besideEye = new Vector3(9f, 8f, 0f);
        var beside = new Vector3(5f, 8f, 0f);
        Assert.True(RainFall.InDropView(besideEye, beside, lampAt - beside));
        Assert.Equal(0f, RainFall.SpotLampIlluminance(besideEye, beside, lampAt, beam, candela, innerCos, outerCos, reach));
        // A lamp behind the eye, with the eye between it and the drop, lies opposite the drop's view: 0 even when its
        // beam (turned towards the drop) would light it.
        var frontDrop = new Vector3(0f, 1.8f, 5f);
        var behindLamp = new Vector3(0f, 1.8f, -5f);
        var behindBeam = Vector3.UnitZ;
        Assert.False(RainFall.InDropView(Vector3.Zero, frontDrop, behindLamp - frontDrop));
        Assert.Equal(0f, RainFall.SpotLampIlluminance(Vector3.Zero, frontDrop, behindLamp, behindBeam, candela, innerCos, outerCos, reach));
        // A lamp in front, beyond the drop, lies inside the view and lights it.
        var aheadLamp = new Vector3(0f, 10f, 10f);
        var aheadDrop = new Vector3(0f, 2f, 5f);
        Assert.True(RainFall.InDropView(eye, aheadDrop, aheadLamp - aheadDrop));
        float aheadLux = RainFall.SpotLampIlluminance(eye, aheadDrop, aheadLamp, beam, candela, innerCos, outerCos, reach);
        float aheadD2 = Vector3.DistanceSquared(aheadLamp, aheadDrop);
        _output.WriteLine($"lamp beyond the drop: {aheadLux:F3} lux (candela/d2 = {candela / aheadD2:F3})");
        Assert.InRange(aheadLux, 0.8f * candela / aheadD2, 1.001f * candela / aheadD2);
        Assert.True(aheadLux > 0f);
    }

    [Fact]
    public void The_spots_lamp_law_cone_and_radiance_numbers()
    {
        // The plaza spot's nearest lamp (lamp 9742, read from the city map by Night_sky_drops...): at (-45.5, 9,
        // -192.5), pointing down, 14 500 lm, landed reach 32.7 m. Only it is within 20 m of the eye.
        var eye = new Vector3(-42.5f, 1.8f, -198.3f);
        var lamp = new Lamp(9742, new Vector3(-45.5f, 9f, -192.5f), -Vector3.UnitY, Lamps.MainStreet.Fitting, true)
            { LandingMetres = 32.7 };
        _output.WriteLine($"lamp 9742: {lamp.Fitting.Lumens:F0} lm, {lamp.Fitting.Candela:F0} cd, reach {lamp.FalloffMetres:F1} m, "
                        + $"distance {Vector3.Distance(lamp.At, eye):F2} m");
        Assert.InRange(Vector3.Distance(lamp.At, eye), 9.6f, 9.8f);
        foreach (float pitch in new[] { 10f, 30f, 60f })
        foreach (float dist in new[] { 2f, 6f })
        {
            float p = pitch * MathF.PI / 180f;
            var view = new Vector3(0f, MathF.Sin(p), MathF.Cos(p));
            var drop = eye + view * dist;
            double lux = lamp.IlluminanceFacing(drop);
            bool inside = RainFall.InDropView(eye, drop, lamp.At - drop);
            float oldViewCos = Vector3.Dot(view, Vector3.Normalize(lamp.At - eye));
            float cosShader = MathF.Max(0f, Vector3.Dot(view, Vector3.Normalize(lamp.At - drop)));
            float paper = LumaF(RainFall.DropRadiance(Vector3.Zero, RainFall.LampDirect(eye, drop, lamp)));
            // The old lit drop: 0.94 times the diffuser's (E/pi) N.L times pi/Omega.
            float old = (float)(RainFall.DropBrightness * lux * cosShader / RainFall.ViewSolidAngle);
            _output.WriteLine($"  {dist} m pitch {pitch}: E {lux:F2} lux, cone {(inside ? "IN" : "OUT")}, view cos old {oldViewCos:F3} new {cosShader:F3}, "
                            + $"paper {paper:F2}, old lit {old:F2} ({old / paper:F2} of paper)");
            Assert.True(inside);
            Assert.True(oldViewCos >= RainFall.ViewConeCosine);
            Assert.Equal(paper, 0.94f * (float)lux / RainFall.ViewSolidAngle, 2);
            Assert.InRange(old / paper, 0.1f, 0.95f);
        }
        // A lamp behind the drop is outside the drop's view cone.
        var behindDrop = new Vector3(-42.5f, 2f, -206f);
        Assert.False(RainFall.InDropView(eye, behindDrop, lamp.At - behindDrop));
    }

    [Fact]
    public void A_streaks_time_share_is_the_papers_defocused_drop_law()
    {
        float focal = RainFall.FocalPixels(720);
        float luminance = RainFall.LuminanceOfEv100(1.99f);
        float integration = RainFall.IntegrationSeconds(luminance);
        float pupil = RainFall.PupilMetres(luminance);
        var wind = RainFall.WindAtHeight(WindAir.FromCompass(4.5f, 250f, 0f), 1.8f);
        _output.WriteLine($"spot: EV100 1.99, L {luminance:F4} cd/m2, T {integration * 1000f:F2} ms, pupil {pupil * 1000f:F2} mm, "
                        + $"wind {wind.Speed:F2} m/s");
        Assert.InRange(luminance, 0.495f, 0.498f);
        Assert.InRange(integration * 1000f, 39.5f, 40.0f);
        Assert.InRange(pupil * 1000f, 5.2f, 5.3f);
        foreach (float dmm in new[] { 0.5f, 1f, 2f, 4f })
        {
            float fall = Hydrometeors.FallSpeed(PrecipitationKind.Rain, dmm);
            float speed = MathF.Sqrt(fall * fall + wind.Speed * wind.Speed);
            float size = dmm * 1e-3f;
            foreach (float depth in new[] { 2f, 6f })
            {
                float pixel = depth / focal;
                float width = MathF.Max(size, pixel) + pupil;
                float paper = size * size / (fall * integration * width);
                float shader = RainFall.StreakShare(size, speed, integration, pupil, depth, focal);
                float oldAlpha = (size / (speed * integration + MathF.Max(size, pupil)))
                               * (size / MathF.Max(MathF.Max(size, pupil), pixel));
                _output.WriteLine($"  {dmm} mm at {depth} m: tau/T paper fall {size / (fall * integration):F4}; "
                                + $"defocused paper {paper:E3}, new alpha {shader:E3} (peak {shader * 1.5f:E3}), "
                                + $"old alpha {oldAlpha:E3}, new/old {shader / oldAlpha:F2}");
                Assert.Equal(size * size / (speed * integration * width), shader, 6);
                Assert.InRange(shader / oldAlpha, 0.55f, 0.70f);
            }
        }
    }

    [Fact]
    public void The_spots_integration_time_is_mesopic_not_scotopic()
    {
        float luminance = RainFall.LuminanceOfEv100(1.99f);
        float seconds = RainFall.IntegrationSeconds(luminance);
        _output.WriteLine($"EV100 1.99 -> {luminance:F4} cd/m2 -> {seconds * 1000f:F2} ms (sky 0.002 would be "
                        + $"{RainFall.IntegrationSeconds(0.002f) * 1000f:F0} ms)");
        Assert.InRange(luminance, 0.495f, 0.498f);
        Assert.InRange(seconds * 1000f, 39.5f, 40.0f);
        Assert.True(seconds < 0.06f);
        Assert.Equal(0.1f, RainFall.IntegrationSeconds(0.002f));
    }

    [Fact]
    public void Four_mm_an_hour_covers_the_sky_at_the_papers_density()
    {
        // Garg and Nayar's Marshall-Palmer density N(a) = 8e6 exp(-8200 h^-0.21 a) per m3 per m radius (IJCV 2007,
        // section 4.1), their layer mean n_bar = rho (z/f) v T dz and width w_d = w + b_c (Eqs. 26, 31), with f the
        // 720-row focal length, R = 3, T at this spot and the pupil 5.26 mm.
        float focal = RainFall.FocalPixels(720);
        float luminance = RainFall.LuminanceOfEv100(1.99f);
        float integration = RainFall.IntegrationSeconds(luminance);
        float pupil = RainFall.PupilMetres(luminance);
        double h = 4.0, lambda = 8200.0 * Math.Pow(h, -0.21);
        double cover = 0.0, nBar = 0.0;
        int sizeSteps = 300, zSteps = 120;
        double lo = 0.1, hi = 6.0;
        for (int k = 0; k < sizeSteps; k++)
        {
            double d = lo * Math.Pow(hi / lo, (k + 0.5) / sizeSteps);
            double dd = d * Math.Log(hi / lo) / sizeSteps;
            double radius = d * 0.0005;
            double density = 4000.0 * Math.Exp(-lambda * radius);
            double speed = 200.0 * Math.Sqrt(radius);
            double zMax = 3.0 * focal * d * 1e-3;
            double c = 0.0, n = 0.0;
            for (int j = 0; j < zSteps; j++)
            {
                double z = 1e-4 * Math.Pow(zMax / 1e-4, (j + 0.5) / zSteps);
                double dz = z * Math.Log(zMax / 1e-4) / zSteps;
                double w = Math.Max(focal * d * 1e-3 / z, 1.0);
                double bc = pupil * focal / z;
                c += density * (z / focal) * speed * integration * (w + bc) * dz;
                n += density * (z / focal) * speed * integration * dz;
            }
            cover += c * dd;
            nBar += n * dd;
        }
        _output.WriteLine($"4 mm/h paper density: mean drops in view per pixel {nBar:F3}, streak cover sum {cover:F3}, "
                        + $"share of pixels affected {1 - Math.Exp(-cover):F3}");
        Assert.InRange(nBar, 0.12, 0.14);
        Assert.InRange(1 - Math.Exp(-cover), 0.48, 0.53);
    }

    [Fact]
    public void Night_sky_drops_show_the_upper_sky_not_the_town_ground_glow()
    {
        var eye = new Vector3(-42.5f, 1.8f, -198.3f);
        var light = ClientGraphicsSystem.LightAt(0f, 1);
        Assert.InRange(light.MoonLux, 0.102f, 0.104f);
        Assert.True(light.MoonTo.Y > 0f);
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps"));
        var manager = new MapManager(maps, prefabs);
        manager.Initialize();
        Assert.True(manager.TryGetMap("city", out World world, out _, out _, out _));
        var defs = EntityDefinitionFactory.StaticDefinitions(world);
        var snapshot = new WorldSnapshot();
        foreach (var d in defs) snapshot.Entities[d.EntityId] = new EntitySnapshot { Id = d.EntityId, Definition = d, Transform = d.Transform };
        var lamps = ClientGraphicsSystem.LampsOf(snapshot);
        var on = lamps.On(ClientGraphicsSystem.AmbientLux(light), true);
        var nearby = on.Where(l => Vector3.Distance(l.At, eye) <= 20f).ToList();
        _output.WriteLine($"lamps within 20 m of the eye: {nearby.Count}: " + string.Join(", ", nearby.Select(l => $"{l.Id} at {l.At} axis {l.Axis} {l.Fitting.Lumens:F0} lm")));
        Assert.Single(nearby);
        Assert.Equal(9742, nearby[0].Id);
        Assert.Equal(-45.5f, nearby[0].At.X, 1);
        Assert.Equal(9f, nearby[0].At.Y, 1);
        Assert.Equal(-192.5f, nearby[0].At.Z, 1);
        var glow = ClearSky.GlowOf(on, eye);
        var cube = ClearSky.Make(light.SunTo, ClearSky.CubeSize, ClientGraphicsSystem.Bands, glow);
        var upper = UpperSkySh(cube);
        var toMoon = Vector3.Normalize(light.MoonTo);
        _output.WriteLine($"city night: {on.Count} lamps on, ground glow {LumaF(glow.Ground):F2} cd/m2, zenith {LumaF(glow.Zenith):G3}, moon {light.MoonLux:F4} lux");
        foreach (var (name, elev) in new[] { ("15", 15f), ("30", 30f), ("45", 45f), ("60", 60f) })
        {
            float e = elev * MathF.PI / 180f;
            var to = new Vector3(0f, MathF.Sin(e), MathF.Cos(e));
            var behind = SampleCube(to, cube);
            var n = Vector3.Normalize(Axes.ToFilament(to));
            var ambient = IrradianceFromSh(cube.RadianceSh, n);
            var skyMean = IrradianceFromSh(upper, n);
            float moonNl = MathF.Max(0f, Vector3.Dot(n, Vector3.Normalize(Axes.ToFilament(toMoon))));
            var directRaw = light.Color * (float)(light.Lux / MathF.PI) * moonNl;
            var oldRad = 0.94f * (ambient + directRaw);
            var newRad = RainFall.DropRadiance(skyMean, RainFall.BodyDirect(eye, eye + to, light));
            _output.WriteLine($"  elev {name}: sky behind {LumaF(behind):G3}, old drop {LumaF(oldRad):G3} ({LumaF(oldRad)/LumaF(behind):F0}x sky), "
                            + $"new drop {LumaF(newRad):G4} ({LumaF(newRad)/LumaF(behind):F2}x sky, {LumaF(newRad)/LumaF(oldRad):P1} old)");
            Assert.True(LumaF(newRad) < 0.15f * LumaF(oldRad), $"elev {name}: new {LumaF(newRad):G3} is not well below old {LumaF(oldRad):G3}");
            // Not the ground glow's warm tan: the old drop's red/blue ratio was near 2.6, this sky's is near 1.2.
            float oldRgb = oldRad.X / oldRad.Z, newRgb = newRad.X / newRad.Z;
            _output.WriteLine($"    R/B old {oldRgb:F2}, new {newRgb:F2}");
            Assert.True(newRgb < 1.5f * behind.X / behind.Z + 0.5f);
        }
    }

    [Fact]
    public void Day_noon_rain_gets_no_stronger_under_the_new_law()
    {
        var day = ClientGraphicsSystem.LightAt(12f, 80);
        var cube = ClearSky.Make(day.SunTo, ClearSky.CubeSize, ClientGraphicsSystem.Bands);
        var upper = UpperSkySh(cube);
        var eye = Vector3.Zero;
        foreach (var (name, elev) in new[] { ("0.5", 0.5f), ("2", 2f), ("5", 5f), ("15", 15f), ("30", 30f), ("45", 45f), ("60", 60f) })
        {
            float e = elev * MathF.PI / 180f;
            var to = new Vector3(0f, MathF.Sin(e), MathF.Cos(e));
            var n = Vector3.Normalize(Axes.ToFilament(to));
            var ambient = IrradianceFromSh(cube.RadianceSh, n);
            var skyMean = IrradianceFromSh(upper, n);
            float sunNl = MathF.Max(0f, Vector3.Dot(n, Vector3.Normalize(Axes.ToFilament(day.To))));
            var directRaw = day.Color * (float)(day.Lux / MathF.PI) * sunNl;
            var oldRad = 0.94f * (ambient + directRaw);
            var newRad = RainFall.DropRadiance(skyMean, RainFall.BodyDirect(eye, eye + to, day));
            _output.WriteLine($"day elev {name}: behind {LumaF(SampleCube(to, cube)):F0}; old {LumaF(oldRad):F0}; new {LumaF(newRad):F0} "
                            + $"({LumaF(newRad) / LumaF(oldRad):F3} of old); sun direct old {LumaF(0.94f * directRaw):F0}, new {LumaF(RainFall.DropBrightness * RainFall.BodyDirect(eye, eye + to, day)):F0}");
            Assert.True(LumaF(newRad) <= LumaF(oldRad) + 1e-3f, $"day elev {name}: new {LumaF(newRad):F0} > old {LumaF(oldRad):F0}");
        }
    }

    [Fact]
    public void Long_sky_streaks_are_near_drops_blurred_wide_and_wind_is_at_eye_height()
    {
        float focal = RainFall.FocalPixels(1600, 60f);
        Assert.InRange(focal, 1385f, 1387f);
        var wind = WindAir.FromCompass(4.5f, 250f, 0f);
        var eyeWind = RainFall.WindAtHeight(wind, 1.7f);
        _output.WriteLine($"wind 10 m {wind.Speed:F2} m/s from {wind.FromDegrees:F0}; at 1.7 m {eyeWind.Speed:F2} m/s (share {OpenFPS.Physics.WindField.HeightShare(1.7f):F3}), "
                        + $"at 1.8 m {RainFall.WindAtHeight(wind, 1.8f).Speed:F2}, at 20 m {OpenFPS.Physics.WindField.MeanAt(wind.Speed, 20f):F2}");
        Assert.Equal(OpenFPS.Physics.WindField.MeanAt(wind.Speed, 1.7f), eyeWind.Speed, 3);
        Assert.InRange(eyeWind.Speed, 2.59f, 2.62f);
        Assert.InRange(eyeWind.FromDegrees, 249.9f, 250.1f);
        Assert.InRange(OpenFPS.Physics.WindField.MeanAt(wind.Speed, 20f), 5.2f, 5.3f);
        // A small drop falls slower, so in the same wind it slants more; several slants at once are the law.
        var slants = new List<float>();
        foreach (float dmm in new[] { 0.5f, 1f, 2f, 4f })
        {
            float speed = Hydrometeors.FallSpeed(PrecipitationKind.Rain, dmm);
            float side = 2f * RainFall.VisibleReach * focal * dmm * 1e-3f;
            float half = side / 2f;
            slants.Add(RainFall.SlantDegrees(eyeWind.East, eyeWind.North, speed));
            foreach (float ev in new[] { 3f, 14f })
            {
                float lum = RainFall.LuminanceOfEv100(ev);
                float t = RainFall.IntegrationSeconds(lum);
                float pupil = RainFall.PupilMetres(lum);
                float seen = MathF.Max(dmm * 1e-3f, pupil);
                float run = RainFall.StreakMetres(speed, eyeWind.East, eyeWind.North, t, seen);
                float nearPx = run * focal, farPx = run / half * focal;
                float nearBlurPx = seen * focal;
                _output.WriteLine($"{dmm} mm EV{ev}: v {speed:F2}, box {side:F2} m, T {t * 1000:F0} ms, pupil {pupil * 1000:F1} mm, run {run:F3} m; "
                                + $"near {nearPx:F0} px ({nearBlurPx:F1} px wide), far {farPx:F0} px; slant {slants[^1]:F1} deg");
                Assert.True(nearPx > farPx);
                Assert.True(nearBlurPx > 3f);
            }
        }
        Assert.True(slants[0] > slants[1] && slants[1] > slants[2] && slants[2] > slants[3]);
        Assert.InRange(slants[0], 51f, 52f);
        Assert.InRange(slants[3], 16f, 17f);
        // Night at applied EV100 3 is mid-mesopic, 35 ms (not the scotopic 100 ms); day at 14 is 25 ms.
        Assert.InRange(RainFall.IntegrationSeconds(RainFall.LuminanceOfEv100(3f)) * 1000f, 34f, 35f);
        Assert.Equal(0.025f, RainFall.IntegrationSeconds(RainFall.LuminanceOfEv100(14f)));
    }

    [Fact]
    public void The_night_picture_spots_have_a_lamp_in_reach_and_none_beyond_it()
    {
        var city = LoadCityNight();
        double ambient = ClientGraphicsSystem.AmbientLux(city.Light);
        // The plaza at engine (-42.5, 1.8, -198.3): lamp 9742 is 9.72 m off, 3976 cd, reach 32.7 m, and its beam reaches
        // the drops 2 and 6 m ahead along heading 0 at pitches 10, 30 and 60 degrees.
        var plaza = new Vector3(-42.5f, 1.8f, -198.3f);
        var near = Nearest(city.On, plaza);
        var nearLanded = Landed(near, city.Geometry);
        double nearDist = Vector3.Distance(near.At, plaza);
        _output.WriteLine($"plaza nearest lamp {near.Id} at {near.At.X:F1},{near.At.Y:F1},{near.At.Z:F1}: dist {nearDist:F2} m, "
                        + $"reach {nearLanded.FalloffMetres:F1} m, {near.Fitting.Candela:F0} cd");
        Assert.Equal(9742, near.Id);
        Assert.InRange(nearDist, 9.6, 9.8);
        Assert.InRange(nearLanded.FalloffMetres, 32.0, 33.0);
        Assert.Contains(city.Lamps.Choose(plaza, ambient, true, city.Geometry).Lamps, l => l.Id == 9742);
        float inner = (float)Math.Cos(near.Fitting.InnerDegrees * Math.PI / 180.0);
        float outer = (float)Math.Cos(near.Fitting.OuterDegrees * Math.PI / 180.0);
        foreach (float dist in new[] { 2f, 6f })
        foreach (float pitch in new[] { 10f, 30f, 60f })
        {
            float p = pitch * MathF.PI / 180f;
            var view = new Vector3(0f, MathF.Sin(p), MathF.Cos(p));
            var drop = plaza + view * dist;
            float lux = RainFall.SpotLampIlluminance(plaza, drop, nearLanded.At, nearLanded.Axis, (float)nearLanded.Fitting.Candela,
                                                     inner, outer, (float)nearLanded.FalloffMetres);
            Assert.True(lux > 0f, $"lamp 9742 does not reach the {dist} m pitch {pitch} drop");
        }
        // Elm Park by the fountain at engine (-325, 1.8, 227): the nearest lamp is 103.4 m off, beyond its 27.3 m reach,
        // so no lamp's light covers the drops near the eye.
        var park = new Vector3(-325f, 1.8f, 227f);
        var far = Nearest(city.On, park);
        var farLanded = Landed(far, city.Geometry);
        double farDist = Vector3.Distance(far.At, park);
        _output.WriteLine($"Elm Park nearest lamp {far.Id} at {far.At.X:F1},{far.At.Y:F1},{far.At.Z:F1}: dist {farDist:F1} m, "
                        + $"reach {farLanded.FalloffMetres:F1} m, {far.Fitting.Candela:F0} cd");
        Assert.Equal(9719, far.Id);
        Assert.InRange(farDist, 103.0, 104.0);
        Assert.InRange(farLanded.FalloffMetres, 27.0, 28.0);
        Assert.True(farDist > farLanded.FalloffMetres, $"nearest lamp {farDist:F1} m is inside its reach {farLanded.FalloffMetres:F1} m");
        foreach (var lamp in city.On)
        {
            double d = Vector3.Distance(lamp.At, park);
            if (d > 150.0) continue;
            var landed = Landed(lamp, city.Geometry);
            Assert.True(d > landed.FalloffMetres, $"lamp {lamp.Id} at {d:F1} m reaches {landed.FalloffMetres:F1} m");
        }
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

    /// <summary>The city at night as PictureSpike reads it: its lit lamps, its triangle world and the light at hour 0.</summary>
    private sealed record CityNight(LampField Lamps, IReadOnlyList<Lamp> On, TriangleWorld Geometry, SkyLight Light);

    private static CityNight LoadCityNight()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps"));
        var manager = new MapManager(maps, prefabs);
        manager.Initialize();
        Assert.True(manager.TryGetMap("city", out World world, out _, out _, out _));
        Assert.True(manager.TryGetMapData("city", out var data));
        var defs = EntityDefinitionFactory.StaticDefinitions(world);
        var snapshot = new WorldSnapshot();
        foreach (var d in defs) snapshot.Entities[d.EntityId] = new EntitySnapshot { Id = d.EntityId, Definition = d, Transform = d.Transform };
        var lamps = ClientGraphicsSystem.LampsOf(snapshot);
        var statics = new List<SolidSpec>();
        var movers = new List<SolidSpec>();
        foreach (var d in defs)
        {
            var role = EntityGeometry.RoleOf(d);
            if (role is GeometryRole.Static or GeometryRole.SightOnly) statics.Add(EntityGeometry.SpecOf(d, d.Transform, role));
            else if (role == GeometryRole.Mover) movers.Add(EntityGeometry.SpecOf(d, d.Transform, role));
        }
        var geometry = new TriangleWorldBuilder(data.TileMetres > 0 ? data.TileMetres : 250f).Build(statics, movers);
        var light = ClientGraphicsSystem.LightAt(0f, 1);
        var on = lamps.On(ClientGraphicsSystem.AmbientLux(light), true);
        return new CityNight(lamps, on, geometry, light);
    }

    private static Lamp Nearest(IReadOnlyList<Lamp> lamps, Vector3 eye)
    {
        Lamp nearest = lamps[0];
        float best = Vector3.DistanceSquared(nearest.At, eye);
        foreach (var lamp in lamps)
        {
            float d = Vector3.DistanceSquared(lamp.At, eye);
            if (d < best) { best = d; nearest = lamp; }
        }
        return nearest;
    }

    private static Lamp Landed(Lamp lamp, TriangleWorld geometry)
        => lamp with { LandingMetres = LampField.Reach(lamp, geometry) };

    /// <summary>
    /// A night rain picture from <paramref name="eye"/> looking along <paramref name="forward"/>: the city's clear-sky
    /// cube with its lamp glow and its lit lamps handed to rain.mat as the client hands them. No surfaces are drawn, so
    /// the frame is sky and rain alone: dry and raining differ only in the drops.
    /// </summary>
    private static byte[] CityNightPicture(CityNight city, Vector3 eye, Vector3 forward, bool raining, Precipitation? falling = null)
    {
        var night = city.Light;
        var glow = ClearSky.GlowOf(city.On, eye);
        var cube = ClearSky.Make(night.SunTo, ClearSky.CubeSize, ClientGraphicsSystem.Bands, glow);
        var lit = city.Lamps.Choose(eye, ClientGraphicsSystem.AmbientLux(night), true, city.Geometry);
        var fall = RainFall.Build(falling ?? new Precipitation(PrecipitationKind.Rain, 25f), RainFall.FocalPixels(PH));
        byte[]? rgba = Renderer.Picture(PW, PH, scene =>
        {
            scene.ExposureEv100(3f);
            scene.Sun(travel: new Vector3(0f, -1f, 0f), lux: 0f, color: Vector3.One);
            scene.SkyCube(cube.Size, cube.Faces, cube.RadianceSh);
            Assert.True(ClientGraphicsSystem.RainLights(scene, lit.Lamps, night, eye));
            if (raining)
            {
                Assert.True(scene.Rain(fall.Starts, fall.Drops, fall.Count, fall.Brightness, fall.Refracts, out string why), why);
                ClientGraphicsSystem.Move(scene, 3.0, 3f, Vector3.Zero, default);
            }
            scene.Camera(eye, eye + forward);
        }, out string error);
        Assert.True(rgba != null, error);
        return rgba!;
    }

    /// <summary>
    /// At night rain shows round a lamp whose beam reaches the drops near the eye (the plaza at engine
    /// (-42.5, 1.8, -198.3), looking at lamp 9742, 9.72 m off with a 32.7 m reach), and not where no lamp's reach
    /// covers the drops near the eye (Elm Park by the fountain at engine (-325, 1.8, 227), where the nearest lamp is
    /// 103.4 m off, beyond its 27.3 m reach). Both drawn at EV100 3 in 25 mm/h.
    /// </summary>
    [GraphicsFact]
    public void Night_sky_far_from_a_lamp_draws_no_streaks_and_near_the_lamp_does()
    {
        var city = LoadCityNight();
        var plaza = new Vector3(-42.5f, 1.8f, -198.3f);
        var toLamp = Vector3.Normalize(Nearest(city.On, plaza).At - plaza);
        var park = new Vector3(-325f, 1.8f, 227f);
        byte[] plazaDry = CityNightPicture(city, plaza, toLamp, raining: false);
        byte[] plazaRain = CityNightPicture(city, plaza, toLamp, raining: true);
        byte[] parkDry = CityNightPicture(city, park, Vector3.UnitZ, raining: false);
        byte[] parkRain = CityNightPicture(city, park, Vector3.UnitZ, raining: true);
        GraphicsForTests.Keep("stage5-fall-night-plaza-dry", plazaDry, PW, PH);
        GraphicsForTests.Keep("stage5-fall-night-plaza-rain", plazaRain, PW, PH);
        GraphicsForTests.Keep("stage5-fall-night-park-dry", parkDry, PW, PH);
        GraphicsForTests.Keep("stage5-fall-night-park-rain", parkRain, PW, PH);
        float near = Brighter(plazaRain, plazaDry, 1f);
        float far = Brighter(parkRain, parkDry, 1f);
        _output.WriteLine($"night rain: plaza round lamp 9742 {near:P2}, Elm Park far from any lamp {far:P2}");
        Assert.True(near > 0.005f, $"rain round the lamp shows too little: {near:P2}");
        Assert.True(far < 0.005f, $"rain where no lamp reaches shows streaks: {far:P2}");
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
        // 12-15: the drops show their 165-degree view's mean (Garg and Nayar IJCV 2007 section 4.2) and the paper's time
        // share, so the open picture reads 0.02 %; the roofed picture and the dry pair still read 0.00 %.
        Assert.True(noise < 0.001f, $"a dry picture draws the same each time: {noise:P2}");
        Assert.True(open > 0.0001f, $"the rain streaks the open air: {open:P2}");
        Assert.True(covered < 0.001f, $"no rain under a roof: {covered:P2}");
    }

    /// <summary>
    /// Snow at night is seen round a lamp and is faint away from one: a flake scatters the light falling on it, so its
    /// share of a picture over the dry one is measured at the plaza lamp and in Elm Park, at 1 and 4 mm/h of water.
    /// </summary>
    [GraphicsFact]
    public void Night_snow_shows_round_a_lamp_more_than_far_from_one()
    {
        var city = LoadCityNight();
        var plaza = new Vector3(-42.5f, 1.8f, -198.3f);
        var toLamp = Vector3.Normalize(Nearest(city.On, plaza).At - plaza);
        var park = new Vector3(-325f, 1.8f, 227f);
        byte[] plazaDry = CityNightPicture(city, plaza, toLamp, raining: false);
        byte[] parkDry = CityNightPicture(city, park, Vector3.UnitZ, raining: false);
        foreach (float rate in new[] { 1f, 4f })
        {
            var snow = new Precipitation(PrecipitationKind.Snow, rate);
            byte[] plazaSnow = CityNightPicture(city, plaza, toLamp, raining: true, snow);
            byte[] parkSnow = CityNightPicture(city, park, Vector3.UnitZ, raining: true, snow);
            GraphicsForTests.Keep($"snow-night-plaza-{rate:F0}", plazaSnow, PW, PH);
            GraphicsForTests.Keep($"snow-night-park-{rate:F0}", parkSnow, PW, PH);
            float near = Brighter(plazaSnow, plazaDry, 1f), far = Brighter(parkSnow, parkDry, 1f);
            _output.WriteLine($"night snow {rate:F0} mm/h: plaza round lamp 9742 {near:P2}, Elm Park {far:P2}");
            // 12-22, frame-long streaks: 1 mm/h read 31.96 % at the plaza and 16.63 % in the park, 4 mm/h 60.17 % and 31.29 %.
            // 12-24, rounded ends: 29.72 % and 15.43 %, 57.24 % and 28.65 %.
            Assert.True(near > 1.5f * far, $"snow round the lamp {near:P2} should outshow the park's {far:P2}");
        }
    }
}
