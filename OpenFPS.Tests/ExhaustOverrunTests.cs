using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Tests;

/// <summary>Lab lever BurnHeatsPipe (docs/EXHAUST_CARDS.md, Overrun): the pipe's gas is heated by the charges that
/// burned, so a closed throttle at speed, where the charges miss, no longer sounds like full load.</summary>
public class ExhaustOverrunTests
{
    private const int Sr = VehicleSynth.SampleRate;

    // rpm held by re-setting the crank each tenth of a second; the pipe's wave read over the last second.
    private static double PipeDb(bool lever, float rpm, float throttle)
    {
        var e = new EngineSynth(VehicleProfile.ByName("i4_economy").Engine, Sr, 7) { Lab = new LabLevers { BurnHeatsPipe = lever } };
        e.SpinTo(rpm);
        e.Throttle = throttle;
        double sum = 0; int n = 0;
        for (int i = 0; i < 9 * Sr; i++)
        {
            if (i % (Sr / 10) == 0) e.SpinTo(rpm);
            e.Step();
            if (i >= 8 * Sr) { sum += e.ExhaustPipe * (double)e.ExhaustPipe; n++; }
        }
        return 10 * Math.Log10(sum / n / 4e-10);
    }

    [Fact]
    public void AMissedChargeHeatsNothing_SoTheClosedThrottleFallsAwayFromFullLoad()
    {
        double off = PipeDb(false, 3600f, 0f), on = PipeDb(true, 3600f, 0f);
        Assert.True(on < off - 3.0, $"closed throttle at 3600 rpm: off {off:F1} dB, on {on:F1} dB");
    }

    [Fact]
    public void FullLoadIsTheSameWithTheLeverOn()
    {
        double off = PipeDb(false, 3600f, 1f), on = PipeDb(true, 3600f, 1f);
        Assert.InRange(on - off, -0.5, 0.5);
    }

    [Fact]
    public void TheLeverIsOffByDefault() => Assert.False(new LabLevers().BurnHeatsPipe);

    // Fuel cut on overrun (docs/EXHAUST_CARDS.md, Fuel cut on overrun).
    private static (EngineSynth e, EngineTaps t) Held(bool cut, float rpm, float throttle, float seconds, string preset = "i4_economy")
    {
        var taps = new EngineTaps();
        var e = new EngineSynth(VehicleProfile.ByName(preset).Engine, Sr, 7) { Lab = new LabLevers { FuelCut = cut, Taps = taps } };
        e.SpinTo(rpm);
        e.Throttle = throttle;
        for (int i = 0; i < (int)(seconds * Sr); i++) { if (i % (Sr / 10) == 0) e.SpinTo(rpm); e.Step(); }
        return (e, taps);
    }

    [Fact]
    public void WithThePedalShutAboveTheCutInSpeedNothingBurns()
    {
        var (e, t) = Held(true, 3000f, 0f, 1.5f);
        Assert.True(e.FuelCutOn);
        t.Clear();
        for (int i = 0; i < Sr / 2; i++) { if (i % (Sr / 10) == 0) e.SpinTo(3000f); e.Step(); }
        Assert.Equal(0.0, t.HeatJ, 6);
    }

    [Fact]
    public void FuelReturnsBelowTheRestoreSpeedAndWithThePedal()
    {
        var (e, _) = Held(true, 3000f, 0f, 1.5f);
        Assert.True(e.FuelCutOn);
        e.Throttle = 0.3f;
        for (int i = 0; i < Sr / 4; i++) e.Step();
        Assert.False(e.FuelCutOn);
        var (low, _) = Held(true, VehicleProfile.ByName("i4_economy").Engine.IdleRpm + 100f, 0f, 1.5f);
        Assert.False(low.FuelCutOn);
    }

    [Fact]
    public void WithTheLeverOffTheEngineNeverCuts()
    {
        var (e, t) = Held(false, 3000f, 0f, 1.5f);
        Assert.False(e.FuelCutOn);
        Assert.True(t.HeatJ > 0.0);
        Assert.False(new LabLevers().FuelCut);
    }

    // The start flare passes the cut-in speed with the pedal shut. The idle controller used to wind its air shut
    // through the cut, so fuel came back with the plate closed, and the midsize car, pulling away half a second
    // later at 1,000 rpm, died; the controller now holds its air while the fuel is cut.
    [Fact]
    public void ACarPullsAwayAfterAStartFlareWithTheCutOn()
    {
        var v = VehicleProfile.ByName("i4_midsize");
        var orders = new List<DriveOrder>
        {
            new(DriverAction.Cranking, 0.6f), new(DriverAction.Idling, 1.5f), new(DriverAction.Accelerating, 3f, 60f / 3.6f),
        };
        var r = VehicleSynth.Render(v, orders, seed: 11, lab: new LabLevers { BurnHeatsPipe = true, FuelCut = true });
        Assert.True(r.Rpm[^1] > v.Engine.IdleRpm, $"rpm at the end {r.Rpm[^1]:F0}");
    }
}
