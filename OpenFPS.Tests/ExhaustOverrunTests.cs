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
}
