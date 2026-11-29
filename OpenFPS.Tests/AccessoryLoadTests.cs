using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Tests;

/// <summary>Lab lever Accessories (docs/EXHAUST_CARDS.md, The idle's body): the alternator is a constant electrical
/// load, so the torque it asks of the crank is that power over the shaft speed and the machine's efficiency.</summary>
public class AccessoryLoadTests
{
    private const int Sr = VehicleSynth.SampleRate;

    private static EngineSynth Make(string preset, bool on) =>
        new(VehicleProfile.ByName(preset).Engine, Sr, 7) { Lab = new LabLevers { Accessories = on } };

    [Fact]
    public void TheLeverIsOffByDefault() => Assert.False(new LabLevers().Accessories);

    [Fact]
    public void WithTheLeverOffThereIsNoTorque() => Assert.Equal(0f, Make("i4_economy", false).AccessoryTorque(750f));

    [Fact]
    public void AMachineWithNoElectricalLoadAsksNothing()
    {
        var e = Make("sportbike", true);
        if (e.Profile.ElectricalLoadW <= 0f) Assert.Equal(0f, e.AccessoryTorque(1300f));
        else Assert.True(e.AccessoryTorque(1300f) > 0f);
        Assert.Equal(0f, Make("i4_economy", true).AccessoryTorque(0f));
    }

    [Fact]
    public void ItIsAConstantPowerLoad_SoTheTorqueFallsWithSpeedAndMatchesTheWatts()
    {
        var e = Make("i4_economy", true);
        float lo = e.AccessoryTorque(800f), hi = e.AccessoryTorque(2400f);
        Assert.InRange(lo, 1.5f, 6f);
        Assert.True(hi < lo / 2f, $"800 rpm {lo:F2} Nm, 2400 rpm {hi:F2} Nm");
        // Mechanical power at the crank is the electrical power over an efficiency between 40 and 61 per cent.
        float w = hi * 2400f * MathF.PI / 30f;
        Assert.InRange(w / e.Profile.ElectricalLoadW, 1f / 0.61f - 0.01f, 1f / 0.40f + 0.01f);
    }

    [Fact]
    public void WhileCranking_TheAlternatorIsNotYetExcited() => Assert.Equal(0f, Make("i4_economy", true).AccessoryTorque(120f));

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
