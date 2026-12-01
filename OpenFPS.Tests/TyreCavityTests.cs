using OpenFPS.Physics;
using OpenFPS.Sound.Core;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>The tyre's air cavity (TyreCavity, docs/VEHICLE_PARTS.md stage 1).</summary>
public class TyreCavityTests
{
    private const float Rate = 48000f;
    private readonly ITestOutputHelper _o;
    public TyreCavityTests(ITestOutputHelper o) => _o = o;

    private static float Radius(string size)
    {
        var t = TyreSize.Parse(size);
        return TyreCavity.MeanRadius(t.RimInches * 0.0254f * 0.5f, t.UnloadedRadiusMetres);
    }

    // Choi, Purdue 2023, table 5.6: the two peaks at the hub at 30 mph.
    [Theory]
    [InlineData("235/50R18", 195.0, 208.0)]
    [InlineData("255/40R19", 198.0, 210.0)]
    [InlineData("265/35R20", 194.0, 210.0)]
    [InlineData("235/45R18", 198.0, 210.0)]
    [InlineData("205/65R16", 209.0, 227.0)]
    public void TheSplitAt30MphIsChoisAndThePitchALittleUnder(string size, double lo, double hi)
    {
        var c = new TyreCavity(new[] { Radius(size) }, Rate);
        var (l, h) = c.Hz(0, 30f * 0.44704f);
        _o.WriteLine($"{size}: {l:F1} and {h:F1} Hz, split {h - l:F1}; measured {lo} and {hi}, split {hi - lo}; centre {(l + h) / 2 / ((lo + hi) / 2):P1} of measured");
        // The rolling law carries the load's split too: within 4 Hz of every tyre's measured split.
        Assert.InRange(h - l - (hi - lo), -4.0, 4.0);
        // c / L sits 5 to 11 % under these tyres (the cavity's section is not the rim-to-tread annulus).
        Assert.InRange((l + h) / (lo + hi), 0.88, 0.96);
    }

    [Fact]
    public void AtRestTheTwoWavesAreOne()
    {
        var c = new TyreCavity(new[] { Radius("205/55R16") }, Rate);
        var (l, h) = c.Hz(0, 0f);
        Assert.Equal(l, h);
        Assert.InRange(l, 190f, 215f);
    }

    [Fact]
    public void EachPeakStandsItsAmountOverTheWheelAndIsChoisWidth()
    {
        const float Speed = 80f / 3.6f;
        var c = new TyreCavity(new[] { Radius("205/55R16") }, Rate);
        var (lo, hi) = c.Hz(0, Speed);
        _o.WriteLine($"205/55R16 at 80 km/h: {lo:F1} and {hi:F1} Hz");
        // A tone through it: the gain at each centre, and how far off the upper centre it falls 3 dB from its peak.
        double Gain(float hz)
        {
            var cav = new TyreCavity(new[] { Radius("205/55R16") }, Rate);
            double e = 0;
            int settle = (int)(2 * Rate), n = (int)(2 * Rate);
            for (int i = 0; i < settle + n; i++)
            {
                cav.Step(Speed);
                float y = cav.Process(0, MathF.Sin(2f * MathF.PI * hz * i / Rate));
                if (i >= settle) e += y * y;
            }
            return 10 * Math.Log10(e / (n * 0.5));
        }
        double gLo = Gain(lo), gHi = Gain(hi);
        _o.WriteLine($"lower {gLo:F2} dB, upper {gHi:F2} dB");
        // Each centre has a little of the other's skirt under it.
        Assert.InRange(gLo, TyreCavity.LowerDb - 0.5, TyreCavity.LowerDb + 1.5);
        Assert.InRange(gHi, TyreCavity.UpperDb - 0.5, TyreCavity.UpperDb + 1.0);
        // Half-power width of the upper ring's own added part: f / Q, about 3 Hz.
        double half = hi / TyreCavity.Q / 2;
        double edge = Gain((float)(hi + half));
        double gainRing = Math.Pow(10, TyreCavity.UpperDb / 20) - 1;
        double expect = 20 * Math.Log10(System.Numerics.Complex.Abs(1 + gainRing / new System.Numerics.Complex(1, 1)));
        _o.WriteLine($"{half:F2} Hz above the upper centre: {edge:F2} dB (a lone ring: {expect:F2})");
        Assert.InRange(edge, expect - 1.0, expect + 1.0);
        // Far away it leaves the wheel alone.
        Assert.InRange(Gain(100f), -0.5, 0.5);
        Assert.InRange(Gain(1000f), -0.5, 0.5);
    }
}
