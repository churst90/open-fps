using OpenFPS.Materials;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>Rolling noise in CNOSSOS-EU's octave bands (RollingOctaves, docs/VEHICLE_PARTS.md stage 1).</summary>
public class RollingOctavesTests
{
    private const float Rate = 48000f;
    private readonly ITestOutputHelper _o;
    public RollingOctavesTests(ITestOutputHelper o) => _o = o;

    [Fact]
    public void TheBandsSumToTheAnchorAt72KmhOnTheReferenceRoad()
    {
        byte road = RoadSurfaces.IndexOf(RoadSurfaces.Default);
        var p = new float[RollingOctaves.Bands];
        for (int table = 0; table < 3; table++)
        {
            RollingOctaves.Pressures(table, road, RollingOctaves.AnchorKmh / 3.6f, p);
            Assert.Equal(1.0, p.Sum(x => (double)x * x), 3);
        }
    }

    [Theory]
    [InlineData(0, "Asphalt", 30f)]
    [InlineData(0, "Asphalt", 50f)]
    [InlineData(0, "Asphalt", 90f)]
    [InlineData(0, "Concrete", 90f)]
    [InlineData(2, "Asphalt", 50f)]
    public void TheBankPlaysTheTablesShape(int table, string surface, float kmh)
    {
        var p = new float[RollingOctaves.Bands];
        RollingOctaves.Pressures(table, RoadSurfaces.IndexOf(surface), kmh / 3.6f, p);
        var bank = new RollingOctaves.Bank(Rate);
        var rng = new Random(7);
        int n = 1 << 18;
        var x = new float[n];
        for (int i = 0; i < 4800; i++) bank.Next((float)(rng.NextDouble() * 2 - 1), p);
        for (int i = 0; i < n; i++) x[i] = bank.Next((float)(rng.NextDouble() * 2 - 1), p);

        var buf = new System.Numerics.Complex[n];
        for (int i = 0; i < n; i++) buf[i] = new System.Numerics.Complex(x[i], 0);
        Spectrum.Fft(buf);
        double total = 0;
        var band = new double[RollingOctaves.Bands];
        for (int k = 1; k < n / 2; k++)
        {
            double f = k * Rate / n, e = buf[k].Real * buf[k].Real + buf[k].Imaginary * buf[k].Imaginary;
            total += e;
            for (int b = 0; b < band.Length; b++)
                if (f >= RollingOctaves.CentreHz[b] / Math.Sqrt(2) && f < RollingOctaves.CentreHz[b] * Math.Sqrt(2)) { band[b] += e; break; }
        }
        // The eight octaves together carry the bands' powers summed; the skirts beyond them are not the card's.
        double inside = band.Sum();
        double ms = x.Sum(v => (double)v * v) / n * inside / total;
        double want = p.Sum(v => (double)v * v);
        double loudest = p.Max(v => (double)v * v);
        _o.WriteLine($"power {10 * Math.Log10(ms):F2} dB against {10 * Math.Log10(want):F2}");
        // Where the card falls faster than the bands' skirts (concrete's 10.8 dB from 2 to 4 kHz) the bank silences
        // that octave's band and its neighbours fill it a little over the card; every other octave is exact.
        int over = 0;
        for (int b = 0; b < band.Length; b++)
        {
            double got = 10 * Math.Log10(band[b] / inside), aim = 10 * Math.Log10(p[b] * (double)p[b] / want);
            _o.WriteLine($"{RollingOctaves.CentreHz[b],5:F0} Hz {got,6:F1} against {aim,6:F1}");
            if (p[b] * (double)p[b] < loudest * 1e-3) continue;
            Assert.InRange(got - aim, -0.6, 2.0);
            if (got - aim > 0.6) over++;
        }
        Assert.True(over <= 1, $"{over} octaves over the card");
        Assert.InRange(10 * Math.Log10(ms / want), -0.5, 0.5);
    }
}
