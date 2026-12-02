using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Tests;

/// <summary>Lab lever GasExchangeHeat (docs/EXHAUST_CARDS.md, The idle's charge and its ticking): the gas swept out past the open
/// valves gives its heat to the walls at Woschni's gas-exchange velocity, so the exhaust kept in the clearance is cooler and denser
/// and the residual rises toward the Fox, Cheng and Heywood card.</summary>
public class IdleResidualTests
{
    private const int Sr = VehicleSynth.SampleRate;

    // Against the base the lever was written on: with wall heat on the v6's idle residual is already 36 per cent and the
    // lever takes it to 29, so the two are not yet one law (docs/EXHAUST_CARDS.md 13).
    private static EngineSynth Make(string preset, bool on) =>
        new(VehicleProfile.ByName(preset).Engine, Sr, 7) { Lab = new LabLevers { GasExchangeHeat = on, WallHeat = false } };

    /// <summary>The mean residual fraction at intake closing over a second at the engine's idle.</summary>
    private static float IdleResidual(string preset, bool on)
    {
        var e = Make(preset, on);
        e.SpinTo(e.Profile.IdleRpm);
        for (int i = 0; i < Sr; i++) e.Step();
        double sum = 0; int n = 0; float last = e.LastDilution;
        for (int i = 0; i < Sr; i++)
        {
            e.Step();
            if (e.LastDilution != last) { last = e.LastDilution; sum += last; n++; }
        }
        Assert.True(n > 5, "the idle fired");
        return (float)(sum / n);
    }

    [Fact]
    public void TheLeverIsOffByDefault() => Assert.False(new LabLevers().GasExchangeHeat);

    [Theory]
    [InlineData("i4_economy")]
    [InlineData("v6")]
    public void WithTheLeverOn_TheIdlesResidualRises_AndStaysBelowTheCard(string preset)
    {
        float off = IdleResidual(preset, false), on = IdleResidual(preset, true);
        Assert.True(on > off + 0.015f, $"{preset}: residual {off:P1} off, {on:P1} on");
        // The card's residual at the same manifold pressure is above 20 per cent; the gas-exchange heat alone must not overshoot it.
        Assert.InRange(on, 0.10f, 0.35f);
    }

    [Fact]
    public void TheLeverChangesTheRunAndTheOffRunIsRepeatable()
    {
        float[] Run(bool on)
        {
            var e = Make("i4_economy", on);
            e.SpinTo(750f);
            var o = new float[Sr / 2];
            for (int i = 0; i < o.Length; i++) { e.Step(); o[i] = e.ExhaustPipe; }
            return o;
        }
        Assert.Equal(Run(false), Run(false));
        Assert.NotEqual(Run(false), Run(true));
    }
}
