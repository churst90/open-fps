using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Graphics;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// Stage 3 step 4 of docs/GRAPHICS.md: the incident meter's EV100 = log2(E x 100 / 250) at noon, at civil
/// twilight and under a full moon; the eye's adaptation (Krawczyk, Myszkowski and Seidel 2005) faster to brighter
/// than to darker; and the night's low key, which keeps it dim instead of lifting it to daylight.
/// </summary>
public class ExposureTests
{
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
        Assert.InRange(twilightSky, 30.0, 60.0);
        Assert.InRange(Photometer.Ev100(twilightLux), 3.5, 5.0);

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
        Assert.True(applied < meter - 0.5, $"the dark's key lowers the exposure: {applied:F2} against {meter:F2}");
        Assert.InRange(applied, -7.0, -1.0);

        var noon = ClientGraphicsSystem.LightAt(12f, 80);
        double noonApplied = Photometer.AppliedEv100(noon, ClearSky.Make(noon.SunTo, 16).HorizontalLux);
        Assert.Equal(Photometer.Ev100(Photometer.Lux(noon, ClearSky.Make(noon.SunTo, 16).HorizontalLux)),
                     noonApplied, 9);
        Assert.True(noonApplied > 15.0, $"noon is exposed as the meter says: {noonApplied:F2}");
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
        double street = noon.SunLux + noon.MoonLux + sky;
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
}
