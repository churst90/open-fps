using OpenFPS.Environment;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The ripples a wind raises on water for the pictures (docs/GRAPHICS.md 7.2, step 5): capillary-gravity
/// dispersion, the sea's variance shared over the trains, and trains that run downwind whichever way it blows.
/// </summary>
public class WindRipplesTests
{
    private const double G = WindWaves.Gravity, Tension = WindRipples.WaterSurfaceTension / WindRipples.WaterDensity;

    [Fact]
    public void A_long_wave_on_deep_water_is_a_gravity_wave()
    {
        // 0.6 Hz: k = ω² / g, surface tension adding two parts in ten thousand.
        float omega = 2f * MathF.PI * 0.6f;
        Assert.Equal(omega * omega / G, WindRipples.Wavenumber(omega), 1e-3 * omega * omega / G);
    }

    [Fact]
    public void The_slowest_ripple_is_the_one_tension_and_gravity_share()
    {
        // The phase speed is least, (4 g σ / ρ)^¼ = 0.231 m/s, at k = √(g ρ / σ) = 367 rad/m: a 1.7 cm ripple.
        double k = Math.Sqrt(G / Tension), c = Math.Pow(4 * G * Tension, 0.25);
        Assert.InRange(k, 360, 372);
        Assert.InRange(c, 0.229, 0.233);
        Assert.Equal(k, WindRipples.Wavenumber((float)(c * k)), 0.002 * k);
    }

    [Fact]
    public void Shallow_water_shortens_a_long_wave()
    {
        float omega = 2f * MathF.PI * 0.6f, h = 0.09f;
        float k = WindRipples.Wavenumber(omega, h);
        Assert.True(k > 2f * WindRipples.Wavenumber(omega), $"k {k} in a pond 9 cm deep");
        Assert.Equal(omega * omega, (G * k + Tension * k * k * k) * Math.Tanh(k * h), 1e-3 * omega * omega);
    }

    [Fact]
    public void Below_the_onset_the_water_is_glass()
    {
        var waves = new WindRipples.Wave[WindRipples.Count];
        WindRipples.Raise(WindWaves.OnsetWind, 1f, 0f, 10f, 0.35f, waves);
        Assert.All(waves, w => Assert.Equal(0f, w.Amplitude));
    }

    [Theory]
    [InlineData(4.5f, 10.4f, 0.35f)]
    [InlineData(8f, 40f, 0.09f)]
    [InlineData(15f, 100f, 2f)]
    public void The_trains_carry_the_seas_variance_whichever_way_the_wind_blows(float u10, float fetch, float depth)
    {
        var (hm0, _) = WindWaves.FetchLimited(u10, fetch, depth);
        double m0 = hm0 * hm0 / 16.0, first = double.NaN;
        var waves = new WindRipples.Wave[WindRipples.Count];
        for (int deg = 0; deg < 360; deg += 23)
        {
            float a = deg * MathF.PI / 180f, east = MathF.Sin(a), north = MathF.Cos(a);
            WindRipples.Raise(u10, east, north, fetch, depth, waves);
            double variance = waves.Sum(w => 0.5 * w.Amplitude * w.Amplitude);
            if (double.IsNaN(first)) first = variance;
            // Each pair carries its frequency's share whatever the wind's bearing.
            Assert.Equal(first, variance, 1e-4 * first);
            // A train runs downwind, or across it with nothing.
            Assert.All(waves, w => Assert.True(w.East * east + w.North * north >= -1e-6f));
        }
        // What the grid leaves out is the low tail of a larger water's sea and the far high tail.
        Assert.InRange(first / m0, 0.85, 1.0001);
    }
}
