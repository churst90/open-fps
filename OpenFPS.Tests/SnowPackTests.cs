using OpenFPS.Common.Components;
using OpenFPS.Environment;
using OpenFPS.Server.Core;
using OpenFPS.Server.Systems;
using OpenFPS.Common;

namespace OpenFPS.Tests;

/// <summary>
/// The snow lying on the ground (docs/SNOW_AND_TRACTION.md 2, step 1): each of its laws against the figure it was
/// published with, the roads' two stand-ins, and the pack on the wire.
/// </summary>
public class SnowPackTests
{
    private const float Hour = 3600f, Day = 86400f;

    /// <summary>Hedstrom and Pomeroy's fresh snow: about 70 kg/m³ at -10 °C and 120 at 0 °C, no denser above.</summary>
    [Fact]
    public void FreshSnowIsLightInTheColdAndHeavierAtFreezing()
    {
        Assert.InRange(SnowLaw.FreshDensity(-10f), 68f, 71f);
        Assert.InRange(SnowLaw.FreshDensity(0f), 118f, 121f);
        Assert.Equal(SnowLaw.FreshDensity(0f), SnowLaw.FreshDensity(3f));
    }

    /// <summary>The degree-day law: 4 mm of water a day for each degree, so a day at 5 °C takes 20 mm off.</summary>
    [Fact]
    public void ADayAtFiveDegreesMeltsTwentyMillimetres()
    {
        var c = Fallen(50f, -5f);
        float drained = 0f;
        for (int i = 0; i < 24; i++) drained += c.Step(0f, 0f, 5f, 1f);
        Assert.InRange(c.SnowMm, 29.5f, 30.5f);
        // What melted either drained or is held in the snow, up to 5 % of its volume.
        Assert.Equal(20f, drained + c.LiquidMm, 2);
        Assert.InRange(c.LiquidMm, 0.01f, SnowLaw.LiquidHoldShare * c.DepthMm + 0.01f);
    }

    /// <summary>Rain on snow melts more: its water's heat, c_w T / L_f a mm, on top of the degree-days.</summary>
    [Fact]
    public void RainOnSnowMeltsMore()
    {
        var dry = Fallen(80f, -5f);
        var wet = Fallen(80f, -5f);
        for (int i = 0; i < 24; i++) { dry.Step(0f, 0f, 5f, 1f); wet.Step(0f, 10f, 5f, 1f); }
        Assert.Equal(10f * 5f * 24f * 4186f / 334000f, dry.SnowMm - wet.SnowMm, 1);
    }

    /// <summary>Anderson's settling: a fresh powder settles over days, faster at first, its depth falling with it.
    /// The plan's figure is 250 to 350 kg/m³ for a pack days old.</summary>
    [Fact]
    public void FreshSnowSettlesOverDays()
    {
        var c = Fallen(30f, -8f);
        float fresh = c.Density, deep = c.DepthMm;
        Hours(ref c, 24, -5f);
        float oneDay = c.Density;
        Hours(ref c, 4 * 24, -5f);
        Assert.True(oneDay - fresh > (c.Density - oneDay) / 4f, $"{fresh} -> {oneDay} -> {c.Density}");
        Assert.InRange(c.Density, 150f, 350f);
        Assert.True(c.DepthMm < deep * 0.6f);
        Assert.Equal(30f, c.SnowMm, 3);
    }

    /// <summary>A thaw's melt water held in the snow refreezes at night into ice: the crust.</summary>
    [Fact]
    public void AThawRefreezesIntoACrust()
    {
        var c = Fallen(40f, -5f);
        Hours(ref c, 6, 3f);
        Assert.Equal(3f, c.LiquidMm, 2);
        Assert.Equal("wet", CommandHandler.SnowFeel(c, 3f));
        // HBV's refreeze at -8 °C: 0.05 x 4 x 8 / 24 mm an hour, so a night freezes most of a millimetre.
        Hours(ref c, 12, -8f);
        Assert.Equal(0.8f, c.IceMm, 2);
        Assert.Equal("crusted", CommandHandler.SnowFeel(c, -8f));
        Hours(ref c, 48, -8f);
        Assert.Equal(0f, c.LiquidMm);
        Assert.Equal(3f, c.IceMm, 2);
    }

    /// <summary>/weather snow's front, 4 mm of water an hour at -6 °C: five or six centimetres of powder an hour.</summary>
    [Fact]
    public void AnHourOfTheSnowFrontIsAHandsDepthOfPowder()
    {
        var pack = new SnowPack();
        float rate = Rainfall.RateFromIntensity(0.5f);
        pack.Step(rate, 0f, -6f, Hour);
        var open = pack[SnowBed.Open];
        Assert.InRange(open.DepthMm, 50f, 65f);
        Assert.Equal("powder", CommandHandler.SnowFeel(open, -6f));
        Assert.Equal(0f, pack.OpenOutflowMmPerHour);
        // The road's warmth took the first 2 mm, which ran off it as water.
        // And the ploughs a day's share of the deepest it was, a tenth of a millimetre in the hour.
        Assert.InRange(pack[SnowBed.Road].SnowMm, open.SnowMm - SnowPack.WarmRoadMm - 0.15f, open.SnowMm - SnowPack.WarmRoadMm);
        Assert.InRange(pack.RoadOutflowMmPerHour, 1.9f, 2.1f);
    }

    /// <summary>The ploughs' stand-in: a road is clear a day after its deepest, the open ground still white.</summary>
    [Fact]
    public void TheRoadsAreClearADayAfterTheSnow()
    {
        var pack = new SnowPack();
        pack.Step(4f, 0f, -6f, 3f * Hour);
        for (float t = 0f; t < 23f * Hour; t += 60f) pack.Step(0f, 0f, -6f, 60f);
        Assert.True(pack[SnowBed.Road].SnowMm > 0f);
        for (float t = 0f; t < 2f * Hour; t += 60f) pack.Step(0f, 0f, -6f, 60f);
        Assert.Equal(0f, pack[SnowBed.Road].SnowMm + pack[SnowBed.Road].IceMm);
        Assert.InRange(pack[SnowBed.Open].SnowMm, 11.9f, 12.1f);
    }

    /// <summary>With no snow lying the rain goes straight through, to the ulp: the roads' water is as it was.</summary>
    [Fact]
    public void WithNoSnowTheRainPassesThrough()
    {
        var pack = new SnowPack();
        pack.Step(0f, 7.3f, 12f, 1f / 30f);
        Assert.Equal(7.3f, pack.OpenOutflowMmPerHour);
        Assert.Equal(7.3f, pack.RoadOutflowMmPerHour);
        Assert.Equal(0f, pack[SnowBed.Open].DepthMm);
    }

    /// <summary>A long sleep's weather is taken in ten-minute steps, so a week owed is the same as a week stepped.</summary>
    [Fact]
    public void ALongStepIsTakenInShortOnes()
    {
        var once = new SnowPack();
        var often = new SnowPack();
        once.Step(3f, 0f, -4f, 2f * Hour);
        for (int i = 0; i < 12; i++) often.Step(3f, 0f, -4f, SnowPack.StepSeconds);
        Assert.Equal(often[SnowBed.Open].Density, once[SnowBed.Open].Density, 2);
        Assert.Equal(often[SnowBed.Road].SnowMm, once[SnowBed.Road].SnowMm, 3);
    }

    /// <summary>The client has the server's snow from what is sent; an older server's nothing is no snow, and
    /// nonsense is made sane.</summary>
    [Fact]
    public void TheClientHasTheServersSnow()
    {
        var server = new SnowPack();
        server.Step(4f, 0f, -6f, 2f * Hour);
        server.Step(0f, 0f, 2f, 3f * Hour);
        var client = new SnowPack();
        client.Load(server.Save());
        Assert.Equal(server.Save(), client.Save());

        client.Load(null);
        Assert.Equal(0f, client[SnowBed.Open].DepthMm);
        client.Load(new[] { float.NaN, -3f, float.PositiveInfinity, 5f, 1f, 1f, 1f, 1f, 9f, -1f });
        Assert.All(client.Save(), v => Assert.True(float.IsFinite(v) && v >= 0f));
    }

    /// <summary>Snow set by hand is no rain however warm the map is: it used to wet the roads, the fuel and the
    /// leaves as if it were rain.</summary>
    [Fact]
    public void SnowSetByHandIsNotRain()
    {
        var env = new WorldEnvironmentSystem(new Random(3)) { FrontProbabilityPerTick = 0 };
        env.SetDate(14f, 200);
        env.PinPrecipitation(new Precipitation(PrecipitationKind.Snow, 4f));
        for (int i = 0; i < 400; i++) env.Update(0.25f);
        var state = env.GetStateForMap(new MapAtmosphere(30f, 0.5f, 1013f, 1f));
        Assert.True(env.PrecipitationFor(state).RateMmPerHour > 0f);
        Assert.Equal(PrecipitationKind.Snow, env.PrecipitationFor(state).Kind);
        Assert.Equal(0f, env.RainRate(state));
    }

    /// <summary>/weather says the snow lying, its feel and the roads, in the player's units.</summary>
    [Fact]
    public void TheWeatherSaysTheSnowLying()
    {
        var pack = new SnowPack();
        Assert.Equal("", CommandHandler.DescribeSnowLying(pack, -6f, UnitSystem.Metric));
        pack.Step(Rainfall.RateFromIntensity(0.5f), 0f, -6f, Hour);
        Assert.Equal(" Snow lying 6 centimetres deep, powder; 3 centimetres on the roads.", CommandHandler.DescribeSnowLying(pack, -6f, UnitSystem.Metric));
        Assert.Equal(" Snow lying 2.5 inches deep, powder; 1 inch on the roads.", CommandHandler.DescribeSnowLying(pack, -6f, UnitSystem.US));
        Assert.Equal("1 centimetre", UnitWords.SnowDepth(4f, UnitSystem.Metric));
        Assert.Equal("1 inch", UnitWords.SnowDepth(4f, UnitSystem.US));
    }

    /// <summary>Steps a column an hour at a time, as the pack's ten-minute steps would near enough.</summary>
    private static void Hours(ref SnowColumn c, int hours, float celsius)
    {
        for (int i = 0; i < hours; i++) c.Step(0f, 0f, celsius, 1f);
    }

    /// <summary>A column with <paramref name="waterMm"/> of fresh snow fallen in air at <paramref name="celsius"/>.</summary>
    private static SnowColumn Fallen(float waterMm, float celsius)
        => new() { SnowMm = waterMm, Density = SnowLaw.FreshDensity(celsius) };
}
