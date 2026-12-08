using System.Numerics;
using OpenFPS.Astronomy;
using OpenFPS.Client.Core;
using OpenFPS.Environment;
using OpenFPS.Graphics;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// Stage 3 step 1 of docs/GRAPHICS.md: the sun's and the moon's light from their heights, the moon's phase and
/// distance, against the U.S. Naval Observatory's printed figures (Janiczek and DeYoung, USNO Circular 171,
/// 1987), and the host's rule that the moon takes Filament's one sun when it is the brighter.
/// </summary>
public class SunMoonLightTests
{
    // USNO Circular 171, Table A (page 15): a sun 90 degrees up gives 123 786 lux on a level surface, one on the
    // horizon 697. The circular's example of 1987 May 11 at -4 degrees, 58 degrees north (Figure 3) has the sun
    // 10 degrees below the horizon (printed to whole degrees) and 0.0278 lux; the moon 97 per cent lit 18
    // degrees up gives 0.0317 lux. Its BASIC run (page 30) has a 79 per cent moon 24 degrees up at 0.020 lux.
    // The moon's distance at those instants is not printed: the tests use the mean distance, and allow the
    // circular's two significant figures plus the printed whole-degree heights.

    [Theory]
    [InlineData(90.0, 123_786.0, 0.01)]
    [InlineData(0.0, 697.0, 0.10)]      // the table's altitude is whole degrees; the exact one is about -0.15
    [InlineData(-10.0, 0.0278, 0.45)]   // likewise, about -10.3 degrees
    public void The_sun_meets_the_Naval_Observatorys_horizontal_figures(double height, double lux, double tolerance)
    {
        double got = Sunlight.HorizontalLux(height);
        Assert.InRange(got, lux * (1.0 - tolerance), lux * (1.0 + tolerance));
    }

    [Theory]
    [InlineData(18.0, 0.97, 0.0317, 0.10)]
    [InlineData(24.0, 0.79, 0.020, 0.10)]
    public void The_moon_meets_the_Naval_Observatorys_horizontal_figures(double height, double illuminated, double lux, double tolerance)
    {
        double got = Moonlight.HorizontalLux(height, illuminated, Moonlight.MeanDistanceKm);
        Assert.InRange(got, lux * (1.0 - tolerance), lux * (1.0 + tolerance));
    }

    [Fact]
    public void A_high_full_moon_gives_a_tenth_to_a_third_of_a_lux_on_the_ground()
    {
        // The handoff's and the circular's range for a high full moon on a level surface; 40 degrees is a high
        // moon, and the USNO law gives 0.225 lux there (0.397 at the zenith).
        Assert.InRange(Moonlight.HorizontalLux(40.0, 1.0, Moonlight.MeanDistanceKm), 0.1, 0.3);
        Assert.True(Moonlight.HorizontalLux(90.0, 1.0, Moonlight.MeanDistanceKm) > 0.3);
    }

    [Fact]
    public void A_new_moon_is_dark_and_distance_falls_with_the_square()
    {
        Assert.True(Moonlight.HorizontalLux(40.0, 0.0, Moonlight.MeanDistanceKm) < 1e-6);
        double near = Moonlight.HorizontalLux(40.0, 1.0, Moonlight.MeanDistanceKm * 0.9);
        double far = Moonlight.HorizontalLux(40.0, 1.0, Moonlight.MeanDistanceKm * 1.1);
        Assert.True(near > far * 1.4, $"a nearer moon is brighter: {near} against {far}");
    }

    [Fact]
    public void The_sun_is_white_high_and_red_low_and_its_colour_carries_unit_luminance()
    {
        Vector3 noon = Sunlight.Color(70.0), low = Sunlight.Color(1.0);
        float Luma(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
        Assert.Equal(1f, Luma(noon), 3);
        Assert.Equal(1f, Luma(low), 3);
        Assert.True(noon.X > 0.9f && noon.Z > 0.7f, $"a high sun is near white: {noon}");
        Assert.True(low.X > low.Y && low.Y > low.Z, $"a low sun is redder: {low}");
        Assert.True(low.X > low.Z * 2f, $"a one-degree sun is warm: {low}");
        // Below the horizon the light is nearly gone; the colour still has to be finite.
        Assert.True(Sunlight.DirectNormalLux(-6.0) < 1e-6);
    }

    [Fact]
    public void The_air_mass_grows_from_one_at_the_zenith_to_the_horizons()
    {
        Assert.Equal(1.0, Sunlight.AirMass(90.0), 2);
        Assert.InRange(Sunlight.AirMass(0.0), 35.0, 40.0);
        Assert.True(Sunlight.AirMass(10.0) > Sunlight.AirMass(45.0));
    }

    [Fact]
    public void The_brighter_body_is_filaments_one_sun()
    {
        var sun = new SkyLight(Vector3.UnitY, 100_000, Vector3.One, new Vector3(0, 0.5f, 0.5f), 0.2, Vector3.One);
        Assert.False(sun.MoonIsTheLight);
        Assert.Equal(100_000, sun.Lux);
        var moon = new SkyLight(new Vector3(0, -0.5f, 0.5f), 1e-8, Vector3.One, Vector3.UnitY, 0.2, Vector3.One);
        Assert.True(moon.MoonIsTheLight);
        Assert.Equal(0.2, moon.Lux);
        Assert.Equal(Vector3.UnitY, moon.To);
    }

    [Fact]
    public void The_host_lights_the_day_with_the_sun_and_a_full_moon_night_with_the_moon()
    {
        var noon = ClientGraphicsSystem.LightAt(12f, 172);   // the June solstice, noon
        Assert.False(noon.MoonIsTheLight);
        Assert.True(noon.Lux > 50_000, $"the noon sun is bright: {noon.Lux}");
        Assert.True(noon.SunTo.Y > 0.5f, $"the June noon sun is high at 45 degrees north: {noon.SunTo}");

        // A full moon at a moment it is high: at some hour of its day the moon is the light.
        var full = Moon.NextPhase(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), MoonPhase.Full);
        bool found = false;
        for (int h = 0; h < 24; h++)
            if (ClientGraphicsSystem.LightAt(h, full.DayOfYear) is { MoonIsTheLight: true, Lux: > 0.05 })
                found = true;
        Assert.True(found, $"a full moon night is lit by the moon (full moon on day {full.DayOfYear})");
    }

    [Fact]
    public void The_hour_is_carried_forward_at_the_rate_the_last_two_updates_show()
    {
        var pictures = new ClientGraphicsSystem(new LocalPlayerState());
        pictures.SetWorldTime(12.0f, 80, nowSeconds: 0.0);
        pictures.SetWorldTime(12.1f, 80, nowSeconds: 6.0);   // 0.1 hour in 6 s: the default minute a second
        var (hour, day) = pictures.EffectiveHour(12.0);
        Assert.Equal(12.2f, hour, 3);
        Assert.Equal(80, day);

        // Midnight is a wrap into the next day, not the sun going backwards.
        pictures.SetWorldTime(23.99f, 80, nowSeconds: 100.0);
        pictures.SetWorldTime(0.01f, 81, nowSeconds: 102.0);
        var (after, nextDay) = pictures.EffectiveHour(103.0);
        Assert.Equal(0.02f, after, 3);
        Assert.Equal(81, nextDay);
        Assert.True(pictures.EffectiveHour(103.0).Hour > 0f);
    }

    [Fact]
    public void The_pictures_moment_is_the_sounds_hour_and_the_shared_latitude()
    {
        // The same equinox noon both languages use: local solar noon at 45 degrees north puts the sun due south
        // and about 45 degrees up.
        var light = ClientGraphicsSystem.LightAt(12f, AirLayers.EquinoxDay);
        Assert.True(light.SunTo.Z < -0.6f, $"due south is -z: {light.SunTo}");
        Assert.InRange(Math.Asin(light.SunTo.Y) * 180.0 / Math.PI, 40.0, 50.0);
    }
}
