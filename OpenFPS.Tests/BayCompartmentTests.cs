using OpenFPS.Sound;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Tests;

/// <summary>
/// The engine bay is a room per band, not one flat share. Cody, 2026-12-03: "it doesn't sound like the engine is
/// under a hood", and the clatter louder than the exhaust.
/// </summary>
public class BayCompartmentTests
{
    private const float Rate = 48000f;

    [Fact]
    public void ALinerTakesTheTopNotTheBass()
    {
        float At(float hz) => BayCompartment.LinerAbsorption(0.015f, 0.45f, hz);
        Assert.True(At(125f) < 0.15f);
        Assert.True(At(125f) < At(500f));
        Assert.True(At(500f) < At(2000f));
        Assert.True(At(2000f) > 0.6f);
    }

    [Fact]
    public void ABonnetGainsSixDecibelsAnOctave()
    {
        float Tl(float hz) => -10f * MathF.Log10(BayCompartment.CoverTransmission(6.3f, hz));
        Assert.Equal(6.02f, Tl(1000f) - Tl(500f), 0.05f);
        Assert.Equal(1f, BayCompartment.CoverTransmission(0f, 1000f));
    }

    [Fact]
    public void ASpecWithoutAnInsideLeaksItsFlatShare()
    {
        var bay = new EngineBaySpec { GrilleOpenM2 = 0.3f, UndersideOpenM2 = 0.4f, AbsorptionM2 = 1.0f };
        foreach (var (escape, direct, t60) in BayCompartment.Law(bay))
        {
            Assert.Equal(bay.Leakage * bay.Leakage, escape, 1e-5f);
            Assert.Equal(1f, direct);
            Assert.Equal(0f, t60);
        }
    }

    [Fact]
    public void ACarsBayLetsTheBodyOutAndHoldsTheClatter()
    {
        var bands = BayCompartment.Law(EngineBaySpec.Car);
        Assert.True(bands[0].Escape > bands[2].Escape);
        Assert.True(bands[0].T60 > bands[2].T60);
        Assert.InRange(bands[2].T60, 0.01f, 0.2f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoiseLeavesAtItsBandsEscapeShare(bool top)
    {
        // The field's all-passes are flat in energy and its noise is no longer the direct sound's, so the two add as
        // energies. A steady tone would not do: the field is then the same tone moved in phase, and the two comb.
        var bay = new BayCompartment(EngineBaySpec.Car, Rate, 3);
        var rng = new Random(5);
        float a = 1f - MathF.Exp(-2f * MathF.PI * (top ? 6000f : 60f) / Rate);
        float s1 = 0f, s2 = 0f;
        double inE = 0, outE = 0;
        for (int i = 0; i < 4 * (int)Rate; i++)
        {
            float n = (float)rng.NextDouble() * 2f - 1f;
            // Two poles either way: under 60 Hz for the body, over 6 kHz for the clatter's top.
            s1 += (n - s1) * a;
            float first = top ? n - s1 : s1;
            s2 += (first - s2) * a;
            float x = top ? first - s2 : s2;
            float y = bay.Process(x);
            if (i < Rate / 2) continue;
            inE += x * x;
            outE += y * y;
        }
        var band = bay.Bands[top ? 3 : 0];
        Assert.Equal(10f * MathF.Log10(band.Escape), 10f * MathF.Log10((float)(outE / inE)), 1.5f);
    }

    [Fact]
    public void EveryEnclosedEngineHasItsInsideDescribed()
    {
        foreach (var (name, make) in VehicleProfile.Presets)
        {
            var v = make();
            if (v.Compartment is not { } bay) continue;
            Assert.True(bay.VolumeM3 > 0f, $"{name}: its compartment has no volume, so it leaks the flat share");
        }
    }
}
