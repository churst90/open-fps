using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Tests;

/// <summary>
/// A packed silencer's core is a lined duct: the can's air slows the wave in it, and the fibre takes the top. Cody,
/// 2026-12-03: the single "sounds a bit too hollow ... like it's coming through a straw", which was its silencer built
/// as a plain pipe.
/// </summary>
public class PackedCoreTests
{
    private const float Core = 0.0225f, Hot = 550f;

    [Fact]
    public void ACanNoWiderThanItsCoreIsAPipe()
    {
        var (slow, gain, _) = PackedCore.Fit(Core, 1f, 0.15f, Hot, 1.33f);
        Assert.Equal(1f, slow);
        Assert.Equal(1f, gain);
    }

    [Theory]
    [InlineData(2f)]
    [InlineData(6f)]
    [InlineData(9f)]
    public void TheWholeCanSlowsTheWave(float ratio)
    {
        // The can's gas is between adiabatic (a bare chamber) and isothermal (fibre holds its heat): the core's wave is
        // slowed by the square root of the compliance that adds.
        var (slow, _, _) = PackedCore.Fit(Core, ratio, 0.15f, Hot, 1.33f);
        Assert.InRange(slow, MathF.Sqrt(ratio), MathF.Sqrt(1.33f * ratio));
    }

    [Fact]
    public void PackingTakesTheTopNotTheBass()
    {
        var (_, gain, corner) = PackedCore.Fit(Core, 6f, 0.15f, Hot, 1.33f);
        Assert.InRange(20f * MathF.Log10(gain), -1f, 0f);
        Assert.InRange(corner, 200f, 2000f);
    }

    [Fact]
    public void ALongerSectionTakesFromLower()
    {
        float Corner(float length) => PackedCore.Fit(Core, 6f, length, Hot, 1.33f).CornerHz;
        Assert.True(Corner(0.5f) < Corner(0.3f));
        Assert.True(Corner(0.3f) < Corner(0.15f));
    }
}
