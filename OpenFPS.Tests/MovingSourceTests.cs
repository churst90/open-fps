using System.Numerics;
using OpenFPS.Sound.Core;

namespace OpenFPS.Tests;

/// <summary>
/// A moving source is heard from where its sound left it, louder toward where it heads (docs/MOVING_SOURCES.md):
/// AudioPhysics.Emission and ConvectiveGain against the emission time solved on the path itself, and
/// nothing changed for a still source.
/// </summary>
public class MovingSourceTests
{
    private const float C = AudioPhysics.SpeedOfSound;

    /// <summary>The time a sound arriving at <paramref name="t"/> left a source at (vτ, 0, 0), heard
    /// <paramref name="miss"/> from its path: c²(t − τ)² = b² + v²τ², the earlier root.</summary>
    private static double EmissionTime(double t, double miss, double v)
    {
        double c2 = (double)C * C, v2 = v * v;
        return (c2 * t - Math.Sqrt(c2 * v2 * t * t + miss * miss * (c2 - v2))) / (c2 - v2);
    }

    [Fact]
    public void AStillSourceIsHeardWhereItIs()
    {
        var listener = new Vector3(3f, 1.2f, -7f);
        var source = new Vector3(-20f, 0.5f, 4f);
        var (point, lag) = AudioPhysics.Emission(listener, source, Vector3.Zero, C);
        Assert.Equal(source, point);
        Assert.Equal(Vector3.Distance(listener, source) / C, lag, 6);
        Assert.Equal(1f, AudioPhysics.ConvectiveGain(listener, point, Vector3.Zero, C));
    }

    [Theory]
    [InlineData(50f, 7.5f)]
    [InlineData(300f, 7.5f)]
    [InlineData(300f, 50f)]
    public void AStraightPassIsHeardFromTheEmissionPoint(float kmh, float miss)
    {
        float v = kmh / 3.6f;
        var vel = new Vector3(v, 0f, 0f);
        var listener = new Vector3(0f, 0f, -miss);
        for (float x = -150f; x <= 150f; x += 2.5f)
        {
            double t = x / v;
            double tau = EmissionTime(t, miss, v);
            var (point, lag) = AudioPhysics.Emission(listener, new Vector3(x, 0f, 0f), vel, C);
            Assert.True(MathF.Abs(point.X - (float)(v * tau)) < 0.01f, $"x {x}: heard from {point.X:F3}, exact {v * tau:F3}");
            Assert.True(Math.Abs(lag - (t - tau)) < 1e-4, $"x {x}: lag {lag:F5} s, exact {t - tau:F5}");
        }
    }

    /// <summary>The pitch from the emission point is the rate the emitted signal arrives, dτ/dt
    /// (Rienstra and Hirschberg, eq. 9.21); from the present position it fell a semitone early at 300
    /// km/h, 50 m off.</summary>
    [Fact]
    public void ThePitchFromTheEmissionPointIsTheArrivalRate()
    {
        const float miss = 50f, v = 300f / 3.6f;
        var vel = new Vector3(v, 0f, 0f);
        var listener = new Vector3(0f, 0f, -miss);
        float worstRule = 0f, worstNow = 0f;
        for (float x = -150f; x <= 150f; x += 2.5f)
        {
            double t = x / v, h = 1e-3;
            double rate = (EmissionTime(t + h, miss, v) - EmissionTime(t - h, miss, v)) / (2 * h);
            var now = new Vector3(x, 0f, 0f);
            var (point, _) = AudioPhysics.Emission(listener, now, vel, C);
            float rule = AudioPhysics.DopplerFactor(listener, Vector3.Zero, point, vel, speedOfSound: C);
            float before = AudioPhysics.DopplerFactor(listener, Vector3.Zero, now, vel, speedOfSound: C);
            worstRule = MathF.Max(worstRule, MathF.Abs(1200f * MathF.Log2(rule / (float)rate)));
            worstNow = MathF.Max(worstNow, MathF.Abs(1200f * MathF.Log2(before / (float)rate)));
        }
        Assert.True(worstRule < 1f, $"the rule's pitch is {worstRule:F2} cents off the arrival rate");
        Assert.True(worstNow > 90f, $"the present position's pitch was {worstNow:F1} cents off; the instrument expects about 105");
    }

    /// <summary>(1 − M cos θ)^-2 head on, θ at emission: +4.8 dB coming and −3.8 dB going at 300 km/h, none
    /// abeam.</summary>
    [Fact]
    public void ConvectiveGainIsTheDopplerFactorSquared()
    {
        float v = 300f / 3.6f, m = v / C;
        var vel = new Vector3(v, 0f, 0f);
        var listener = Vector3.Zero;
        float coming = AudioPhysics.ConvectiveGain(listener, new Vector3(-40f, 0f, 0f), vel, C);
        float going = AudioPhysics.ConvectiveGain(listener, new Vector3(40f, 0f, 0f), vel, C);
        float abeam = AudioPhysics.ConvectiveGain(listener, new Vector3(0f, 0f, -20f), vel, C);
        Assert.Equal(1f / ((1f - m) * (1f - m)), coming, 4);
        Assert.Equal(1f / ((1f + m) * (1f + m)), going, 4);
        Assert.Equal(1f, abeam, 5);
        Assert.InRange(20f * MathF.Log10(coming), 4.7f, 4.9f);
        Assert.InRange(20f * MathF.Log10(going), -3.9f, -3.7f);
    }

    /// <summary>Past the subsonic limit the rule holds the speed under Mach 0.95, as the Doppler factor does,
    /// so a bad velocity cannot send the point to infinity or the gain to a blow-up.</summary>
    [Fact]
    public void AnImpossibleSpeedIsHeld()
    {
        var vel = new Vector3(2000f, 0f, 0f);
        var (point, lag) = AudioPhysics.Emission(Vector3.Zero, new Vector3(-10f, 0f, 0f), vel, C);
        Assert.True(float.IsFinite(point.X) && float.IsFinite(lag) && lag > 0f);
        float gain = AudioPhysics.ConvectiveGain(Vector3.Zero, point, vel, C);
        Assert.True(gain <= 400.01f, $"gain {gain}");
    }
}
