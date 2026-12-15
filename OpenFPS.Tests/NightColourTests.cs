using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Environment;
using OpenFPS.Graphics;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>The eye's low-light adaptation (docs/GRAPHICS.md, "Night colour, as built (2026-12-15)").</summary>
public class NightColourTests
{
    private static Vector3 SunAt(double elevationDegrees)
    {
        double e = elevationDegrees * Math.PI / 180.0;
        return new Vector3(0f, (float)Math.Sin(e), (float)Math.Cos(e));
    }

    private static SkyLight FullMoon()
        => new(SunAt(-30.0), 0.0, Vector3.One, SunAt(40.0), Moonlight.DirectNormalLux(40.0, 1.0, Moonlight.MeanDistanceKm),
               new Vector3(0.8f, 0.9f, 1f));

    [Fact]
    public void The_rod_share_is_the_CIE_191_mesopic_coefficient()
    {
        Assert.Equal(1.0, NightColour.Strength(NightColour.MesopicLow), 12);
        Assert.Equal(0.0, NightColour.Strength(NightColour.MesopicHigh), 12);
        // 1 lux on a matt white is 0.318 cd/m2: m = 0.767 + 0.3334 log10(L), so 0.399 of the picture is the rods'.
        double l = 1.0 / Math.PI;
        Assert.Equal(1.0 - (0.767 + 0.3334 * Math.Log10(l)), NightColour.Strength(l), 12);
        Assert.InRange(NightColour.Strength(l), 0.39, 0.41);
        Assert.True(NightColour.Strength(0.0328) > NightColour.Strength(0.318));
        Assert.Equal(1.0, NightColour.Strength(0.0), 12);
        Assert.Equal(0.0, NightColour.Strength(1000.0), 12);
    }

    [Fact]
    public void The_rod_share_is_zero_at_or_above_five_candela_for_every_scene_the_exposure_sweep_covers()
    {
        // The exposure sweep's log of lux on a matt white (ExposureTests), turned into cd/m2 by over pi.
        for (int i = 0; i <= 1000; i++)
        {
            double lux = 0.0002 * Math.Pow(100000.0 / 0.0002, i / 1000.0);
            double luminance = lux / Math.PI;
            double r = NightColour.Strength(luminance);
            if (luminance >= NightColour.MesopicHigh) Assert.Equal(0.0, r, 12);
            else Assert.True(r > 0.0, $"{lux:G3} lux is under 5 cd/m2 but gave {r}");
        }
        // Noon and a 20 lux lantern street are above the range, so the rods carry nothing there.
        var noon = ClientGraphicsSystem.LightAt(12f, AirLayers.EquinoxDay);
        double noonSky = ClearSky.Make(noon.SunTo, 16).HorizontalLux;
        Assert.Equal(0.0, NightColour.Strength(Photometer.Lux(noon, noonSky) / Math.PI), 12);
        var night = ClientGraphicsSystem.LightAt(23f, 80);
        double street = Photometer.Lux(night, 0.005, 20.0, new Photometer.Sight(1f, false, false, 1f));
        Assert.True(street / Math.PI >= NightColour.MesopicHigh);
        Assert.Equal(0.0, NightColour.Strength(street / Math.PI), 12);
        // The 40-degree full moon (0.31 lux) is inside the range: 0.57 rods.
        Assert.InRange(NightColour.Strength(Photometer.Lux(FullMoon(), Sunlight.NightSkyLux) / Math.PI), 0.5, 0.6);
    }

    [Fact]
    public void The_grading_takes_a_quarter_of_the_rod_share()
    {
        Assert.Equal(0f, NightColour.Amount(0.0));
        Assert.Equal(0.125f, NightColour.Amount(0.57));  // the 40-degree full moon: 0.1425, nearest 2/16
        Assert.Equal(0.25f, NightColour.Amount(0.97));   // the underpass: 0.2425, nearest 4/16
        Assert.Equal(0.25f, NightColour.Amount(1.0));    // starlight, the most it gives
    }

    [Fact]
    public void The_quantiser_rounds_the_rod_share_to_sixteenths()
    {
        Assert.Equal(0f, NightColour.Quantise(0.0));
        Assert.Equal(0f, NightColour.Quantise(0.031));   // 0.496 of a step
        Assert.Equal(0.0625f, NightColour.Quantise(0.032)); // 0.512 of a step
        Assert.Equal(0.5f, NightColour.Quantise(0.5));
        Assert.Equal(0.9375f, NightColour.Quantise(0.94));
        Assert.Equal(1f, NightColour.Quantise(1.0));
        Assert.Equal(1f, NightColour.Quantise(2.0));
        Assert.Equal(0f, NightColour.Quantise(-0.2));
        Assert.Equal(0f, NightColour.Quantise(double.NaN));
        Assert.Equal(0f, NightColour.Quantise(0.94, enabled: false));
        Assert.Equal(0.9375f, NightColour.Quantise(0.94, enabled: true));

        // Every value in the mesopic sweep lands on one of at most 17 exact steps.
        var steps = new HashSet<float>();
        for (int i = 0; i <= 1000; i++)
        {
            double lux = 0.0002 * Math.Pow(100000.0 / 0.0002, i / 1000.0);
            steps.Add(NightColour.Quantise(NightColour.Strength(lux / Math.PI)));
        }
        Assert.InRange(steps.Count, 2, NightColour.Steps + 1);
        foreach (float step in steps)
            Assert.Equal(0f, MathF.Abs(step * NightColour.Steps - MathF.Round(step * NightColour.Steps)), 5);
    }

    [Fact]
    public void The_first_look_is_adapted_and_later_ones_move_at_the_white_balances_pace()
    {
        var a = new NightColour.Adaptation();
        Assert.Equal(NightColour.Strength(0.1), a.Step(0.1, 0.0), 12);
        Assert.Equal(NightColour.Strength(0.1), a.Strength, 12);

        var b = new NightColour.Adaptation();
        b.Step(0.1, 0.0);
        double step = b.Step(2e-4, WhiteBalance.AdaptSeconds);
        double moved = 0.1 + (2e-4 - 0.1) * (float)(1.0 - Math.Exp(-1.0));
        Assert.Equal(NightColour.Strength(moved), step, 12);
        Assert.True(step > NightColour.Strength(0.1));
    }

    [Fact]
    public void The_client_sends_no_night_adaptation_by_day()
    {
        var noon = ClientGraphicsSystem.LightAt(12f, AirLayers.EquinoxDay);
        double noonSky = ClearSky.Make(noon.SunTo, 16).HorizontalLux;
        Assert.Equal(0f, ClientGraphicsSystem.NightStep(noon, noonSky, 0.0, null));

        // A 20 lux lantern street at night: above 5 cd/m2, so the step is zero and nothing new is sent.
        var night = ClientGraphicsSystem.LightAt(23f, 80);
        var sight = new Photometer.Sight(1f, false, false, 1f);
        Assert.Equal(0f, ClientGraphicsSystem.NightStep(night, 0.005, 20.0, sight));
        Assert.Equal(0f, ClientGraphicsSystem.NightStep(night, 0.005, 40.0, sight));

        // The full moon still sends its quantised step, so the test is not passing on a dead path.
        SkyLight moon = FullMoon();
        double moonSky = ClearSky.Make(moon.SunTo, 16).HorizontalLux;
        Assert.True(ClientGraphicsSystem.NightStep(moon, moonSky, 0.0, null) > 0f);
    }
}
