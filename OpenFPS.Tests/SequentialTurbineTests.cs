using OpenFPS.Sound;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Tests;

/// <summary>
/// Bugatti's W16 pulls away on one turbine a bank and brings in the other two at about 3,800 rpm. Cody, 2026-12-02:
/// "make the w16 have a turbo per pipe if this is how it is done in real life".
/// </summary>
public class SequentialTurbineTests
{
    private const int Rate = 44100;

    private static ExhaustNetwork Network(bool sequential, float rpm)
    {
        var e = EngineProfile.W16QuadTurbo;
        if (!sequential) e = e with { Exhaust = e.Exhaust with { SequentialTurbineRpm = null } };
        var x = new ExhaustNetwork(e, Rate);
        x.UpdateGas(900f, 0.05f, rpm);
        return x;
    }

    /// <summary>Pulses into every port, firing order ignored: what matters is that both networks hear the same.</summary>
    private static float[] Drive(ExhaustNetwork x, int steps)
    {
        var heard = new float[steps];
        for (int i = 0; i < steps; i++)
        {
            for (int c = 0; c < 16; c++)
            {
                x.ArrivedAtValve(c);
                x.PushFromValve(c, (i + 173 * c) % 441 < 20 ? 3000f : 0f);
            }
            x.Step();
            heard[i] = x.Radiated;
        }
        return heard;
    }

    [Fact]
    public void AtSpeedEveryTurbineWorksAsBefore()
    {
        var withFlaps = Drive(Network(true, 5000f), 8000);
        var without = Drive(Network(false, 5000f), 8000);
        Assert.Equal(without, withFlaps);
    }

    [Fact]
    public void AtIdleEachBankBreathesThroughOneTurbine()
    {
        var shut = Drive(Network(true, 800f), 8000);
        var open = Drive(Network(false, 800f), 8000);
        Assert.NotEqual(open, shut);
        Assert.All(shut, s => Assert.True(float.IsFinite(s)));
        // Groups 0 and 1 are the left bank, 2 and 3 the right; the first of each bank works alone.
        var x = Network(true, 800f);
        Assert.Equal(0f, x.FlapOpen);
        Assert.Equal(0.025f, x.BranchFlow(0), 5); Assert.Equal(0f, x.BranchFlow(1));
        Assert.Equal(0.025f, x.BranchFlow(2), 5); Assert.Equal(0f, x.BranchFlow(3));
        x.UpdateGas(900f, 0.05f, 5000f, 0.1f);
        Assert.Equal(0.5f, x.FlapOpen, 3);
        x.UpdateGas(900f, 0.05f, 5000f, 0.1f);
        x.UpdateGas(900f, 0.05f, 3700f, 0.1f);    // inside the hysteresis: stays open
        Assert.Equal(1f, x.FlapOpen, 3);
        Assert.Equal(0.0125f, x.BranchFlow(1), 5);
    }

    [Fact]
    public void OnlyTheW16IsSequential()
    {
        foreach (var (name, make) in EngineProfile.Presets.Where(p => p.Key != "w16"))
            Assert.Null(make().Exhaust.SequentialTurbineRpm);
    }
}
