using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Tests;

/// <summary>The virtual dyno (docs/ENGINE_TUNE.md stage 4): the MBT search, the knock integral and its limit,
/// the map cache, and the promise that its lever off leaves the spark law and every engine output as before.</summary>
public class EngineVirtualDynoTests
{
    [Fact]
    public void MbtSearchFindsTheKnownPeakOfASyntheticTorqueCurve()
    {
        // A curve with its best torque at 24 degrees before top dead centre.
        static double Torque(double advance) => 120.0 - 0.4 * (advance - 24.0) * (advance - 24.0);
        double best = VirtualDyno.BestAdvance(Torque, VirtualDyno.MinAdvance, VirtualDyno.MaxAdvance, 0.01);
        Assert.InRange(best, 23.9, 24.1);
        Assert.True(Torque(best) > Torque(20.0));
        Assert.True(Torque(best) > Torque(28.0));
    }

    [Fact]
    public void TheKnockLimitRetardsToWhereTheIntegralReachesOneAndNotBefore()
    {
        // The integral is 1 exactly at 30 degrees before top dead centre.
        static double Integral(double advance) => (advance - 10.0) / 20.0;
        double limited = VirtualDyno.LargestAdvanceWithoutKnock(Integral, 0.0, 45.0, 1.0, 0.01);
        Assert.InRange(limited, 29.9, 30.0);
        Assert.True(Integral(limited) <= 1.0);
        Assert.True(Integral(limited + 0.05) >= 1.0);

        // An engine that does not knock keeps all its advance.
        Assert.Equal(45.0, VirtualDyno.LargestAdvanceWithoutKnock(_ => 0.2, 0.0, 45.0), 6);
    }

    [Fact]
    public void TheInductionTimeIsThePublishedDouaudEyzatCorrelation()
    {
        // 17.68 (ON/100)^3.402 p^-1.7 exp(3800/T) at ON 100, 10 atm and 1000 K: 15.77 ms.
        Assert.InRange(VirtualDyno.InductionTimeMs(10.0, 1000.0, 100.0), 15.70, 15.85);
        // A hotter charge lights sooner, a denser one sooner.
        Assert.True(VirtualDyno.InductionTimeMs(10.0, 1100.0) < VirtualDyno.InductionTimeMs(10.0, 1000.0));
        Assert.True(VirtualDyno.InductionTimeMs(20.0, 1000.0) < VirtualDyno.InductionTimeMs(10.0, 1000.0));
    }

    [Fact]
    public void TheMixtureIsStoichiometricAtPartLoadAndRichAtFullLoad()
    {
        Assert.Equal(1.0, VirtualDyno.PhiForLoad(0.0), 9);
        Assert.Equal(1.0, VirtualDyno.PhiForLoad(0.7), 9);
        Assert.Equal(1.1, VirtualDyno.PhiForLoad(1.0), 9);
        double last = 0.0;
        for (double load = 0.0; load <= 1.0; load += 0.05)
        {
            double phi = VirtualDyno.PhiForLoad(load);
            Assert.True(phi >= 1.0 && phi <= 1.1);
            Assert.True(phi >= last);
            last = phi;
        }
    }

    [Fact]
    public void TheMapIsBuiltWithTheEngineAndThenCachedPerPartSet()
    {
        // A profile of its own so no other test's cached map answers for it.
        var profile = EngineProfile.Inline4Economy with { Name = "dyno cache test" };
        int before = EngineSynth.DynoBuilds;

        // On in the game since 2026-12-01: the engine's constructor builds the map, off the placement thread
        // (EngineVoiceState is made in VoiceBuilds).
        var a = new EngineSynth(profile, 44100, 1);
        var map = a.DynoMapNow;
        Assert.NotNull(map);
        int afterSet = EngineSynth.DynoBuilds;
        Assert.Equal(before + 1, afterSet);
        Assert.True(map!.Cells.Count >= 30);

        // Built ahead of the placement: stepping the engine does not make it again.
        for (int i = 0; i < 2000; i++) a.Step();
        Assert.Equal(afterSet, EngineSynth.DynoBuilds);

        // Another engine on the same part set and laws reads the same cached map without a rebuild.
        var b = new EngineSynth(profile, 44100, 2);
        Assert.Same(map, b.DynoMapNow);
        Assert.Equal(afterSet, EngineSynth.DynoBuilds);

        // The lever off puts the spark law back and builds nothing.
        b.Lab = new LabLevers { VirtualDyno = false };
        Assert.Null(b.DynoMapNow);
        Assert.Equal(afterSet, EngineSynth.DynoBuilds);
    }

    [Fact]
    public void LeverOffLeavesTheSparkLawExactlyAsBefore()
    {
        var profile = EngineProfile.Inline4Economy with { Name = "dyno spark law test" };
        var engine = new EngineSynth(profile, 44100, 1) { Lab = new LabLevers { VirtualDyno = false } };
        foreach (float rpm in new[] { 750f, 1500f, 2500f, 4000f, 6000f })
            foreach (float load in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f })
            {
                float expected = 8f + 22f * MathF.Min(1f, rpm / 3200f) + 6f * (1f - load);
                Assert.Equal(expected, engine.SparkAdvanceFor(rpm, load), 5);
            }

        engine.Lab = new LabLevers { VirtualDyno = true };
        var map = engine.DynoMapNow;
        Assert.NotNull(map);
        Assert.Contains(map!.Cells, c => MathF.Abs(c.SparkBtdc - (8f + 22f * MathF.Min(1f, c.Rpm / 3200f) + 6f * (1f - c.Load))) > 0.01f);

        engine.Lab = new LabLevers { VirtualDyno = false };
        foreach (float rpm in new[] { 750f, 1500f, 2500f, 4000f, 6000f })
            foreach (float load in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f })
                Assert.Equal(8f + 22f * MathF.Min(1f, rpm / 3200f) + 6f * (1f - load),
                             engine.SparkAdvanceFor(rpm, load), 5);
    }

    [Fact]
    public void ADieselKeepsItsInjectionLawAndHasNoSparkMap()
    {
        var diesel = EngineProfile.DieselPickupI4;
        var engine = new EngineSynth(diesel, 44100, 1);
        float before = engine.SparkAdvanceFor(2000f, 0.5f);
        engine.Lab = new LabLevers { VirtualDyno = true };
        Assert.Null(engine.DynoMapNow);
        Assert.Equal(before, engine.SparkAdvanceFor(2000f, 0.5f));
    }
}
