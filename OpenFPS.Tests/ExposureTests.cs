using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Graphics;
using OpenFPS.Common;
using OpenFPS.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Stage 3 step 4 of docs/GRAPHICS.md: the incident meter's EV100 = log2(E x 100 / 250) at noon, at civil
/// twilight and under a full moon; the eye's adaptation (Krawczyk, Myszkowski and Seidel 2005) faster to brighter
/// than to darker; and the night's low key, which keeps it dim instead of lifting it to daylight.
/// </summary>
public class ExposureTests
{
    private readonly ITestOutputHelper _out;
    public ExposureTests(ITestOutputHelper output) => _out = output;

    private static Vector3 SunAt(double elevationDegrees)
    {
        double e = elevationDegrees * Math.PI / 180.0;
        return new Vector3(0f, (float)Math.Sin(e), (float)Math.Cos(e));
    }

    private static SkyLight Light(double sunElevation, double sunLux, double moonLux = 0.0)
        => new(SunAt(sunElevation), sunLux, new Vector3(1f, 1f, 1f),
               SunAt(-sunElevation), moonLux, new Vector3(0.8f, 0.9f, 1f));

    [Fact]
    public void The_meter_at_noon_civil_twilight_and_a_full_moon_is_the_formula()
    {
        var noon = ClientGraphicsSystem.LightAt(12f, 80);
        var noonSky = ClearSky.Make(noon.SunTo, 16).HorizontalLux;
        double noonLux = Photometer.Lux(noon, noonSky);
        Assert.Equal(Math.Log2(noonLux * 100.0 / 250.0), Photometer.Ev100(noonLux), 9);
        Assert.InRange(Photometer.Ev100(noonLux), 15.0, 16.0);

        var twilight = Light(-6.0, Sunlight.DirectNormalLux(-6.0));
        var twilightSky = ClearSky.Make(twilight.SunTo, 16).HorizontalLux;
        double twilightLux = Photometer.Lux(twilight, twilightSky);
        Assert.Equal(Math.Log2(twilightLux * 100.0 / 250.0), Photometer.Ev100(twilightLux), 9);
        // The drawn sky at civil twilight is the sky model's own horizon brightness fallen by the USNO ratio.
        // 12-11: was 30..60, the Preetham cube's own fall; the one sky figure (USNO diffuse, Bird and Hulstrom + Perez) gives
        // 2.6 lux, and civil twilight on a clear night is about 3.4 lux (the usual figure), so the new number is the true one.
        Assert.InRange(twilightSky, 1.5, 6.0);
        // Was 3.5..5.0 with the 30..60 lux sky; the meter is the formula of the new lux.
        Assert.InRange(Photometer.Ev100(twilightLux), -0.5, 0.8);

        var moon = Light(-30.0, 0.0, Moonlight.DirectNormalLux(40.0, 1.0, Moonlight.MeanDistanceKm));
        double moonLux = Photometer.Lux(moon, Sunlight.NightSkyLux);
        Assert.Equal(Math.Log2(moonLux * 100.0 / 250.0), Photometer.Ev100(moonLux), 9);
        Assert.InRange(Photometer.Ev100(moonLux), -3.5, -2.5);
    }

    [Fact]
    public void The_eye_adapts_faster_to_brighter_light_than_to_darker()
    {
        double brighten = Photometer.Adapt(0.0, 1.0, 0.1);
        double darken = Photometer.Adapt(0.0, -1.0, 0.1);
        Assert.Equal(1.0 - Math.Exp(-1.0), brighten, 9);
        Assert.Equal(-(1.0 - Math.Exp(-0.1 / 0.4)), darken, 9);
        Assert.True(Math.Abs(brighten) > Math.Abs(darken) * 2.5,
                    $"cones in 0.1 s take {brighten:F2} of a stop, rods {darken:F2}");
        Assert.Equal(1.0 - Math.Exp(-1.0), Photometer.Adapt(0.0, -1.0, 0.4) / -1.0, 9);
        Assert.Equal(3.0, Photometer.Adapt(double.NaN, 3.0, 0.0), 9);
    }

    [Fact]
    public void Night_is_dimmer_than_the_meter_exposure_never_lifted_to_daylight()
    {
        var moon = Light(-30.0, 0.0, Moonlight.DirectNormalLux(40.0, 1.0, Moonlight.MeanDistanceKm));
        double nightLux = Photometer.Lux(moon, Sunlight.NightSkyLux);
        double meter = Photometer.Ev100(nightLux);
        double applied = Photometer.AppliedEv100(moon, Sunlight.NightSkyLux);
        // A higher EV100 is a smaller exposure (Filament: 1 / (1.2 x 2^EV100)), so the dark's key raises it.
        Assert.True(applied > meter + 0.5, $"the dark's key raises the exposure: {applied:F2} against {meter:F2}");
        Assert.InRange(applied, -2.5, -0.5);

        var noon = ClientGraphicsSystem.LightAt(12f, 80);
        double noonApplied = Photometer.AppliedEv100(noon, ClearSky.Make(noon.SunTo, 16).HorizontalLux);
        Assert.Equal(Photometer.Ev100(Photometer.Lux(noon, ClearSky.Make(noon.SunTo, 16).HorizontalLux)),
                     noonApplied, 9);
        Assert.True(noonApplied > 15.0, $"noon is exposed as the meter says: {noonApplied:F2}");
    }

    [Fact]
    public void The_key_raises_the_exposure_in_the_dark_and_never_moves_a_scene_at_or_above_the_cap()
    {
        // A moonless sky with no lamp: Photometer.Lux is the sky's lux itself, so the sweep is exact.
        var dark = Light(-30.0, 0.0, 0.0);
        for (int i = 0; i <= 1000; i++)
        {
            double lux = 0.0002 * Math.Pow(100000.0 / 0.0002, i / 1000.0);
            double meter = Photometer.Ev100(lux);
            double applied = Photometer.AppliedEv100(dark, lux);
            Assert.True(applied >= meter, $"{lux:G3} lux: applied {applied:F4} below the meter {meter:F4}");
            // Krawczyk's key reaches the 0.18 cap at 1.254 cd/m2, 3.94 lux: from there the picture is the meter's.
            if (lux >= 3.94) Assert.Equal(meter, applied, 12);
        }
        // The low end is a real lift, and the cap's edges are exact.
        Assert.True(Photometer.AppliedEv100(dark, 0.0002) > Photometer.Ev100(0.0002) + 2.0);
        Assert.Equal(Photometer.Ev100(3.94), Photometer.AppliedEv100(dark, 3.94), 12);
        Assert.Equal(Photometer.Ev100(20.0), Photometer.AppliedEv100(dark, 20.0), 12);
    }

    [Fact]
    public void The_key_is_the_papers_value_at_a_mid_grey_scene_and_falls_in_the_dark()
    {
        // Krawczyk et al. 2005 equation 11: 1.03 - 2/(2 + log10(Y + 1)).
        Assert.Equal(1.03 - 2.0 / (2.0 + Math.Log10(0.18 + 1.0)), Photometer.Key(0.18), 12);
        Assert.Equal(0.03, Photometer.Key(0.0), 12);
        Assert.True(Photometer.Key(0.0) < Photometer.PhotopicKey);
        Assert.True(Photometer.Key(5000.0) > Photometer.PhotopicKey);
    }
    [Fact]
    public void A_lit_street_does_not_light_the_sky_the_eye_looks_up_at()
    {
        // Hour 21 on day 345 in the city: 40 lux of lamps at the eye, the sky's horizontal light with the town's glow 0.005 lux.
        var night = ClientGraphicsSystem.LightAt(21f, 345);
        double sky = 0.005, lamps = 40.0;
        var level = new Photometer.Sight(1f, false, false, 1f);
        double blind = Photometer.Lux(night, sky, lamps, level);
        Assert.Equal(blind, Photometer.Lux(night, sky, lamps, level with { OpenShare = 0f }), 9);
        // A view that is a quarter sky takes a quarter of the logarithm from the sky's light: a lit street seen with sky above it
        // is adapted a stop or two lower, a view of nothing but sky to the dark site's own light.
        double third = Photometer.Lux(night, sky, lamps, level with { OpenShare = 0.25f });
        Assert.Equal(0.25 * Math.Log(Photometer.GroundLux(night, sky)) + 0.75 * Math.Log(Photometer.GroundLux(night, sky) + lamps), Math.Log(third), 6);
        double allSky = Photometer.Lux(night, sky, lamps, level with { OpenShare = 1f });
        Assert.Equal(Photometer.GroundLux(night, sky), allSky, 9);
        Assert.True(Photometer.Ev100(blind) - Photometer.Ev100(allSky) > 10.0);
        // No lamps, no change: the day and the dark site are the numbers they were.
        var noon = ClientGraphicsSystem.LightAt(12f, 80);
        Assert.Equal(Photometer.Lux(noon, 20000.0, 0.0, level), Photometer.Lux(noon, 20000.0, 0.0, level with { OpenShare = 0.6f }), 9);
    }

    [Fact]
    public void The_meter_stands_where_the_eye_does_and_reads_the_log_average_of_its_light_and_its_view()
    {
        var noon = ClientGraphicsSystem.LightAt(12f, 80);
        double sky = ClearSky.Make(noon.SunTo, 16).HorizontalLux;
        Assert.Equal(Photometer.Lux(noon, sky, 5.0), Photometer.Lux(noon, sky, 5.0, Photometer.Sight.Open), 9);

        double sealed_ = Photometer.Lux(noon, sky, 5.0, new Photometer.Sight(0f, false, false, 0f));
        Assert.Equal(5.0, sealed_, 9);
        double shaded = Photometer.Lux(noon, sky, 0.0, new Photometer.Sight(0.5f, false, false, 0f));
        Assert.Equal(1.0, shaded / (sky * 0.5), 6);
        // In a lobby looking out of its door the view's daylight darkens the exposure by its share of the logarithms.
        double lobby = Photometer.Lux(noon, sky, 0.0, new Photometer.Sight(0.02f, false, false, 0f));
        double street = Photometer.GroundLux(noon, sky);
        double doorway = Photometer.Lux(noon, sky, 0.0, new Photometer.Sight(0.02f, false, false, 0.3f));
        Assert.Equal(0.7 * Math.Log(lobby) + 0.3 * Math.Log(street), Math.Log(doorway), 6);
        Assert.True(Photometer.Ev100(doorway) > Photometer.Ev100(lobby) + 2.0);
        // A garage's lamps under a thin strip of its open side: the strip moves the exposure under an EV.
        double garage = Photometer.Lux(noon, sky, 200.0, new Photometer.Sight(0f, false, false, 0.03f));
        Assert.True(Photometer.Ev100(garage) - Photometer.Ev100(200.0) < 1.0);
    }

    [Fact]
    public void Steady_never_follows_the_view_and_gentle_goes_half_as_far()
    {
        var noon = ClientGraphicsSystem.LightAt(12f, 80);
        double sky = ClearSky.Make(noon.SunTo, 16).HorizontalLux;
        var inside = new Photometer.Sight(0.02f, false, false, 0f);
        var atTheDoor = inside with { Ahead = 0.3f };
        double eyeIn = Photometer.TargetEv100(ExposureMode.Eye, noon, sky, 0.0, inside);
        double eyeOut = Photometer.TargetEv100(ExposureMode.Eye, noon, sky, 0.0, atTheDoor);
        Assert.Equal(Photometer.AppliedEv100(noon, sky, 0.0, atTheDoor), eyeOut, 9);
        Assert.True(eyeOut > eyeIn + 2.0);

        // Turning to the door moves Steady not at all, Gentle half as far as the eye.
        double steadyIn = Photometer.TargetEv100(ExposureMode.Steady, noon, sky, 0.0, inside);
        double steadyOut = Photometer.TargetEv100(ExposureMode.Steady, noon, sky, 0.0, atTheDoor);
        Assert.Equal(steadyIn, steadyOut, 9);
        double gentleIn = Photometer.TargetEv100(ExposureMode.Gentle, noon, sky, 0.0, inside);
        double gentleOut = Photometer.TargetEv100(ExposureMode.Gentle, noon, sky, 0.0, atTheDoor);
        Assert.Equal(0.5 * (eyeOut - eyeIn), gentleOut - gentleIn, 9);

        // Out in the open the view is all daylight whichever way you look, so the three agree; and a roof still
        // darkens Steady, since the place, not the look, sets it.
        var open = Photometer.Sight.Open;
        foreach (var mode in Enum.GetValues<ExposureMode>())
            Assert.Equal(Photometer.AppliedEv100(noon, sky, 0.0, open), Photometer.TargetEv100(mode, noon, sky, 0.0, open), 9);
        Assert.True(steadyIn < Photometer.TargetEv100(ExposureMode.Steady, noon, sky, 0.0, open) - 2.0);
    }

    [Fact]
    public void Gentle_and_steady_settle_slower_than_the_eye()
    {
        // After 0.4 s towards 4 stops brighter the eye is nearly there; Gentle a third of the way, Steady a twentieth.
        double eye = Photometer.Adapt(0.0, 4.0, 0.4, ExposureMode.Eye);
        double gentle = Photometer.Adapt(0.0, 4.0, 0.4, ExposureMode.Gentle);
        double steady = Photometer.Adapt(0.0, 4.0, 0.4, ExposureMode.Steady);
        Assert.Equal(Photometer.Adapt(0.0, 4.0, 0.4), eye, 12);
        Assert.Equal(4.0 * (1.0 - Math.Exp(-0.4 / Photometer.GentleBrightenSeconds)), gentle, 9);
        Assert.Equal(4.0 * (1.0 - Math.Exp(-0.4 / Photometer.SteadySeconds)), steady, 9);
        Assert.True(eye > 3.9 && gentle < 1.5 && steady < 0.25);
        // Gentle darkens slower than it brightens, as the eye does; Steady drifts the same both ways.
        Assert.True(Photometer.Adapt(4.0, 0.0, 0.4, ExposureMode.Gentle) > 4.0 - gentle);
        Assert.Equal(4.0 - steady, Photometer.Adapt(4.0, 0.0, 0.4, ExposureMode.Steady), 9);
        // The first look starts adapted in every mode.
        foreach (var mode in Enum.GetValues<ExposureMode>()) Assert.Equal(4.0, Photometer.Adapt(double.NaN, 4.0, 0.0, mode));
    }

    private static TriangleWorld Canyon()
    {
        SolidSpec Box(int owner, Vector3 at, Vector3 size) => new(owner, at, Quaternion.Identity, size,
            EntityGeometry.SurfaceOf("Concrete", size, 0, 0, false, 0, 0, emitter: false, moves: false, doorLeaf: false));
        // A street along east-west, 16 m between two 30 m fronts, so the winter sun (22 degrees up) never reaches the road.
        return new TriangleWorldBuilder(250f).Build(new[]
        {
            Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(400f, 0.1f, 400f)),
            Box(2, new Vector3(0f, 15f, 8f), new Vector3(400f, 30f, 2f)),
            Box(3, new Vector3(0f, 15f, -8f), new Vector3(400f, 30f, 2f)),
        }, Array.Empty<SolidSpec>());
    }

    private static (SkyLight Light, double Sky) Day(float hour, int day)
    {
        var light = ClientGraphicsSystem.LightAt(hour, day);
        return (light, ClearSky.Make(light.SunTo, 16).HorizontalLux);
    }

    [Fact]
    public void The_open_reference_is_the_ground_the_sun_falls_on_not_a_card_turned_to_it()
    {
        // 11 December 13:00 at 45 N: the sun 20 degrees up, 73 klux on a card facing it, 25 klux on the ground. The
        // old meter read the normal figure and exposed the open street 15.18 stops, a stop too dark; now 14.14.
        var (winter, sky) = Day(13f, 345);
        double elevation = Math.Asin(winter.SunTo.Y) * 180.0 / Math.PI;
        Assert.InRange(elevation, 19.0, 22.0);
        Assert.Equal(winter.SunLux * winter.SunTo.Y, Photometer.SunOnGround(winter), 6);
        Assert.Equal(Photometer.SunOnGround(winter) + sky, Photometer.GroundLux(winter, sky), 1);
        foreach (var mode in Enum.GetValues<ExposureMode>())
            Assert.InRange(Photometer.TargetEv100(mode, winter, sky, 0.0, Photometer.Sight.Open), 13.9, 14.4);

        // Summer noon (21 June, sun 65 degrees up) hardly moves: the normal and the ground differ by 9 %. 15.71 before.
        var (summer, summerSky) = Day(13f, 172);
        double summerEv = Photometer.TargetEv100(ExposureMode.Eye, summer, summerSky, 0.0, Photometer.Sight.Open);
        _out.WriteLine($"winter open EV {Photometer.TargetEv100(ExposureMode.Eye, winter, sky, 0.0, Photometer.Sight.Open):F2}, summer open EV {summerEv:F2}, winter sky {sky:F0} lux");
        Assert.InRange(summerEv, 15.4, 15.8);
        Assert.True(Math.Abs(summerEv - Photometer.Ev100(summer.SunLux + summer.MoonLux + summerSky)) < 0.25);
    }

    [Fact]
    public void A_winter_street_in_the_shade_looking_along_it_is_exposed_up_by_what_its_walls_receive()
    {
        var (winter, sky) = Day(13f, 345);
        var world = Canyon();
        var eye = new Vector3(0f, 1.7f, 0f);
        var (share, gain) = SkyView.Seen(world, eye, Vector3.UnitX, winter, skyLux: sky);
        Assert.Equal(1f, share);
        // The walls get the sky alone, 13.9 klux of the open ground's 39: about a stop under it, which is the light
        // the picture's shade is lit by (the sky cube), not a figure of the meter's own.
        _out.WriteLine($"winter canyon gain {gain:F3}");
        Assert.InRange(gain, 0.35f, 0.6f);
        var seen = SkyView.SightOf(world, eye, winter, Vector3.UnitX, sky);
        Assert.Equal(gain, seen.AheadGain);

        double open = Photometer.TargetEv100(ExposureMode.Eye, winter, sky, 0.0, Photometer.Sight.Open);
        double eyeEv = Photometer.TargetEv100(ExposureMode.Eye, winter, sky, 0.0, seen);
        Assert.InRange(open - eyeEv, 0.9, 1.4);
        // 15.18 before: the street drew 2.1 stops darker than it now does, of which 1.0 is the ground's own figure.
        // 12-11: was 12.7..13.4 on the cube's 19.5 klux; the walls now get the one 13.9 klux sky figure, EV 12.60.
        Assert.InRange(eyeEv, 12.3, 13.0);

        // Steady stands where it is and ignores the view; Gentle is halfway; neither reads the gain.
        double steady = Photometer.TargetEv100(ExposureMode.Steady, winter, sky, 0.0, seen);
        _out.WriteLine($"winter street: open EV {open:F2}, street EV {eyeEv:F2} (Gentle {0.5 * (eyeEv + steady):F2}, Steady {steady:F2}), gain {gain:F3}");
        Assert.Equal(steady, Photometer.TargetEv100(ExposureMode.Steady, winter, sky, 0.0, seen with { AheadGain = 1f }), 9);
        Assert.Equal(0.5 * (eyeEv + steady), Photometer.TargetEv100(ExposureMode.Gentle, winter, sky, 0.0, seen), 9);
    }

    [Fact]
    public void The_summer_street_in_the_shade_gains_less_than_a_stop_over_the_ground_it_would_have_seen()
    {
        var (summer, sky) = Day(13f, 172);
        var (_, gain) = SkyView.Seen(Canyon(), new Vector3(0f, 1.7f, 0f), Vector3.UnitX, summer, skyLux: sky);
        _out.WriteLine($"summer canyon gain {gain:F3}");
        Assert.InRange(gain, 0.2f, 0.45f);
    }

    [Fact]
    public void Night_and_a_room_are_exposed_as_they_were()
    {
        // No sun above the horizon: the ground term is the moon's direct figure and the sky, as before.
        var moon = Light(-30.0, 0.0, Moonlight.DirectNormalLux(40.0, 1.0, Moonlight.MeanDistanceKm));
        Assert.Equal(0.0, Photometer.SunOnGround(moon));
        Assert.Equal(moon.MoonLux + Sunlight.NightSkyLux, Photometer.Lux(moon, Sunlight.NightSkyLux), 12);
        Assert.Equal(moon.MoonLux + Sunlight.NightSkyLux, Photometer.Lux(moon, Sunlight.NightSkyLux, 0.0, Photometer.Sight.Open), 12);
        // Dusk with the sun on the horizon: the 13 lux of its disc at -0.4 degrees falls out, 0.003 of a stop.
        var (dusk, duskSky) = Day(16.3f, 345);
        Assert.True(Photometer.SunOnGround(dusk) == 0.0 || dusk.SunTo.Y > 0f);
        _out.WriteLine($"dusk EV {Photometer.TargetEv100(ExposureMode.Eye, dusk, duskSky, 0.0, Photometer.Sight.Open):F2}, dusk sky {duskSky:F1} lux");
        // 12-11: was 11.4..11.7, a dusk sky of ~5 klux off the Preetham horizon; the one figure gives 490 lux at the
        // horizon sun (a clear sunset is a few hundred lux), EV 7.61.
        Assert.InRange(Photometer.TargetEv100(ExposureMode.Eye, dusk, duskSky, 0.0, Photometer.Sight.Open), 7.3, 7.9);

        // A room: lamps alone, whatever the day. 300 lux is EV 6.91 in every mode.
        var (noon, sky) = Day(13f, 345);
        var room = new Photometer.Sight(0f, false, false, 0f);
        Assert.Equal(300.0, Photometer.Lux(noon, sky, 300.0, room), 9);
        foreach (var mode in Enum.GetValues<ExposureMode>())
            Assert.Equal(Photometer.Ev100(300.0), Photometer.TargetEv100(mode, noon, sky, 300.0, room), 9);
    }

    [Fact]
    public void The_eye_never_adapts_below_the_night_skys_light_with_the_view_open()
    {
        // The moon down, no lamp, nothing daylit: the open-view branch used to return the bare sum, which could be 0
        // and so floored at 1e-9 lux (EV -31), far below starlight and airglow (2e-4 cd/m2, Cinzano et al. 2001).
        var dark = ClientGraphicsSystem.LightAt(0f, 345);
        double lux = Photometer.Lux(dark, 0.0, 0.0, new Photometer.Sight(1f, false, false, 1f, 0f, 0f));
        Assert.True(lux >= Sunlight.NightSkyLux * 0.999, $"{lux} lux");
    }
}
