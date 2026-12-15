using OpenFPS.Audio.Core;
using Xunit;

namespace OpenFPS.Tests;

public class StageBudgetTests
{
    [Fact]
    public void Off_is_the_identity_everywhere()
    {
        var b = new StageBudgets();
        Assert.False(b.On);
        Assert.Equal(1, b.PathsStride(0.001f, 1f));
        Assert.Equal(6, b.EchoesAllowed(6));
        Assert.Equal(16, b.LateCandidates(16));
        Assert.Equal(1, b.ReverbRefreshScale);
        b.Update(1000, 1000, 1000, 1000);
        Assert.Equal(0, b.PathsLevel);
        Assert.Equal(0, b.EchoesLevel);
        Assert.Equal(0, b.LateFieldLevel);
        Assert.Equal(0, b.ReverbLevel);
    }

    [Fact]
    public void Quiet_sources_are_slowed_first_and_the_quietest_most()
    {
        var b = new StageBudgets { On = true };
        b.Update(12, 0.5, 0.5, 1);      // paths over its share: level 1
        Assert.Equal(1, b.PathsLevel);
        Assert.Equal(1, b.PathsStride(1f, 1f));          // loudest: base rate
        Assert.Equal(2, b.PathsStride(0.14f, 1f));       // 17 dB under: slowed at level 1
        Assert.Equal(2, b.PathsStride(0.10f, 1f));       // 20 dB under: 2x
        Assert.Equal(1, b.PathsStride(0.20f, 1f));       // 14 dB under: not yet

        b.Update(12, 0.5, 0.5, 1);      // level 2
        Assert.Equal(2, b.PathsLevel);
        Assert.Equal(2, b.PathsStride(0.20f, 1f));       // 14 dB under now slowed
        Assert.Equal(4, b.PathsStride(0.10f, 1f));       // 20 dB under slower again
        Assert.True(b.PathsStride(0.001f, 1f) >= b.PathsStride(0.01f, 1f));
    }

    [Fact]
    public void Each_system_sheds_by_its_own_significance_and_returns_when_under()
    {
        var b = new StageBudgets { On = true };
        b.Update(20, 2, 3, 4);
        Assert.Equal(1, b.PathsLevel);
        Assert.Equal(1, b.EchoesLevel);
        Assert.Equal(1, b.LateFieldLevel);
        Assert.Equal(1, b.ReverbLevel);
        Assert.Equal(5, b.EchoesAllowed(6));
        Assert.Equal(14, b.LateCandidates(16));
        Assert.Equal(2, b.ReverbRefreshScale);

        for (int i = 0; i < 6; i++) b.Update(20, 2, 3, 4);
        Assert.Equal(StageBudgets.PathsMaxLevel, b.PathsLevel);
        Assert.Equal(StageBudgets.EchoesMaxLevel, b.EchoesLevel);
        Assert.Equal(StageBudgets.LateFieldMaxLevel, b.LateFieldLevel);
        Assert.Equal(StageBudgets.ReverbMaxLevel, b.ReverbLevel);
        Assert.Equal(2, b.EchoesAllowed(6));
        Assert.Equal(8, b.LateCandidates(16));
        Assert.Equal(4, b.ReverbRefreshScale);

        // Under the share by more than the band: one level back per report.
        b.Update(1, 0.1, 0.1, 0.1);
        Assert.Equal(StageBudgets.PathsMaxLevel - 1, b.PathsLevel);
        Assert.Equal(StageBudgets.ReverbMaxLevel - 1, b.ReverbLevel);

        // Inside the hysteresis band (80-105 % of the share): holds.
        b.Update(b.PathsMs * 0.90, b.EchoesMs * 0.90, b.LateFieldMs * 0.90, b.ReverbMs * 0.90);
        int held = b.PathsLevel;
        b.Update(b.PathsMs * 0.90, b.EchoesMs * 0.90, b.LateFieldMs * 0.90, b.ReverbMs * 0.90);
        Assert.Equal(held, b.PathsLevel);

        b.On = false;
        Assert.Equal(0, b.PathsLevel);
        Assert.Equal(1, b.ReverbRefreshScale);
        Assert.Equal(6, b.EchoesAllowed(6));
    }
}
