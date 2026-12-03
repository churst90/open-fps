using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Tests;

/// <summary>Stage 5, second round: the turbulent flame's carrying past Rhodes and Keck's laminar stop, and the stock engines'
/// idle with every stage-5 lever on (docs/EXHAUST_CARDS.md section 30).</summary>
public class EngineIdleStage5bTests
{
    private const int Sr = VehicleSynth.SampleRate;

    /// <summary>The stage-5 set: everything that was on for the 5b idle measurements. Wall heat was off for them; it is on by
    /// default since 2026-12-02 and takes the pickup's idle to 39 per cent burnt gas, under the stop this test reaches past.</summary>
    private static LabLevers AllOnWith(bool turbulent) => new()
    {
        WallHeat = false,
        BurntGasBalance = true,
        FrictionFromParts = true,
        HeatFromFuel = true,
        VirtualDyno = true,
        FlameLaw = true,
        TurbulentFlame = turbulent,
        SparkReserve = true,
        Accessories = true,
        FuelCut = true,
    };
    private static LabLevers AllOn => AllOnWith(true);

    [Theory]
    [InlineData("i4_economy")]
    [InlineData("i4_midsize")]
    [InlineData("v6")]
    [InlineData("i6")]
    [InlineData("pickup_v8")]
    [InlineData("v8_mild")]
    [InlineData("boxer4")]
    public void NoStockPresetStallsAtIdleWithEveryLeverOn(string preset)
    {
        var v = VehicleProfile.ByName(preset);
        var e = new EngineSynth(v.Engine, Sr, 7) { Lab = AllOn };
        var dl = new Driveline(v);
        var driver = new Driver(dl, e);
        float dt = 1f / Sr, t = 0f;
        foreach (var order in new[] { new DriveOrder(DriverAction.Cranking, 0.6f), new DriveOrder(DriverAction.Idling, 12f) })
        {
            int len = (int)(order.Seconds * Sr);
            float phase = 0f;
            for (int i = 0; i < len; i++, phase += dt, t += dt)
            {
                driver.Apply(order, phase, dt);
                dl.Step(e, dt);
            }
        }
        Assert.True(e.Rpm > 400f, $"{preset}: {e.Rpm:F0} rpm at {t:F1} s, dilution {e.LastDilution:P0}, MAP {e.ManifoldBar * 101.325f:F1} kPa");
    }

    /// <summary>The pickup's idle carries more than 39 per cent burnt gas. With the turbulent flame on it keeps burning; with the
    /// lever off the laminar stop must still take the charge, as it did before this round.</summary>
    [Fact]
    public void TheTurbulentFlameCarriesThePickupsDilutionPastTheLaminarStop()
    {
        static EngineSynth Make(bool turbulent)
        {
            var v = VehicleProfile.ByName("pickup_v8");
            var e = new EngineSynth(v.Engine, Sr, 7) { Lab = AllOnWith(turbulent) };
            e.SpinTo(e.Profile.IdleRpm);
            for (int i = 0; i < Sr * 3; i++) e.Step();
            return e;
        }
        var on = Make(true);
        // Over two seconds, not one instant: a single cycle read wherever the idle's swing stood, 45.4 per cent under the
        // governor that let it swing 380 to 815 rpm and 39.9 once the rate term held it to 565 to 704, whose two-second
        // mean is 40.5 (2026-12-02).
        double dilution = 0; int cycles = 0;
        for (int i = 0; i < Sr * 2; i++) { on.Step(); if (i % 64 == 0) { dilution += on.LastDilution; cycles++; } }
        dilution /= cycles;
        Assert.True(dilution > 0.40, $"the pickup's idle is only {dilution:P0} burnt gas; the test needs past 40 %");
        Assert.True(on.LastBurnQuality > 0.2f, $"the turbulent flame misfired a {dilution:P0} diluted charge");

        var off = Make(false);
        Assert.True(off.Rpm < 400f || off.LastBurnQuality < 0.2f,
            $"the laminar stop was not taken: {off.Rpm:F0} rpm, dilution {off.LastDilution:P0}, quality {off.LastBurnQuality:F2}");
    }
}
