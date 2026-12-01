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

    /// <summary>One tyre's rolling sound at <paramref name="kmh"/> on the reference road, the tread's share
    /// <paramref name="share"/> of it, its blocks spaced as <paramref name="spacing"/>.</summary>
    private static float[] Rolling(float kmh, float share, TreadSpacing spacing, int n, int blocks = 68)
    {
        var p = new float[RollingOctaves.Bands];
        RollingOctaves.Pressures(0, RoadSurfaces.IndexOf(RoadSurfaces.Default), kmh / 3.6f, p);
        var t = TyreProfile.SportsOnAsphalt with { TreadBlocks = blocks };
        var edges = TreadPitches.Edges(spacing, blocks);
        var v = new VehicleSynth.TyreVoice();
        var rng = new Random(11);
        var x = new float[n];
        for (int i = 0; i < 9600; i++)
            VehicleSynth.Tyre(t, kmh / 3.6f, 0f, rng, ref v, 1f, 0.31f, sampleRate: Rate, octaves: p, treadShare: share, treadEdges: edges);
        for (int i = 0; i < n; i++)
            x[i] = VehicleSynth.Tyre(t, kmh / 3.6f, 0f, rng, ref v, 1f, 0.31f, sampleRate: Rate, octaves: p, treadShare: share, treadEdges: edges);
        return x;
    }

    private static double[] Power(float[] x)
    {
        var buf = new System.Numerics.Complex[x.Length];
        for (int i = 0; i < x.Length; i++) buf[i] = new System.Numerics.Complex(x[i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / x.Length)), 0);
        Spectrum.Fft(buf);
        var e = new double[x.Length / 2];
        for (int k = 1; k < e.Length; k++) e[k] = buf[k].Real * buf[k].Real + buf[k].Imaginary * buf[k].Imaginary;
        return e;
    }

    private static double Octave(double[] e, int b, int n)
    {
        double sum = 0;
        for (int k = 1; k < e.Length; k++)
        {
            double f = k * Rate / n;
            if (f >= RollingOctaves.CentreHz[b] / Math.Sqrt(2) && f < RollingOctaves.CentreHz[b] * Math.Sqrt(2)) sum += e[k];
        }
        return sum;
    }

    [Theory]
    [InlineData(TreadSpacing.Uniform, 0.3f)]
    [InlineData(TreadSpacing.Passenger, 0.3f)]
    [InlineData(TreadSpacing.Truck, 0.3f)]
    [InlineData(TreadSpacing.Uniform, 1f)]
    [InlineData(TreadSpacing.Passenger, 1f)]
    public void TheTreadsBlocksSpreadTheirToneAndKeepTheLevel(TreadSpacing spacing, float share)
    {
        int n = 1 << 18;
        var road = Power(Rolling(72f, 0f, spacing, n));
        var tread = Power(Rolling(72f, share, spacing, n));
        double all = 0, allRoad = 0;
        for (int b = 0; b < RollingOctaves.Bands; b++)
        {
            double t = Octave(tread, b, n), r = Octave(road, b, n);
            all += t; allRoad += r;
            double d = 10 * Math.Log10(t / r);
            _o.WriteLine($"{RollingOctaves.CentreHz[b],5:F0} Hz {d,6:F2} dB");
            // A sequenced tread at a third of the power moves no octave much: the card still sets the colour.
            if (spacing != TreadSpacing.Uniform && share < 0.5f) Assert.InRange(d, -1.6, 1.6);
        }
        double total = 10 * Math.Log10(all / allRoad);
        _o.WriteLine($"{spacing} at {share}: total {total:F2} dB");
        Assert.InRange(total, -0.5, 1.2);
        // The block rate at 72 km/h is 698 Hz; its strongest line against the span's power.
        double blockHz = 72f / 3.6f / (2 * Math.PI * 0.31f) * 68;
        int lo = (int)(0.7 * blockHz * n / Rate), hi = (int)(1.4 * blockHz * n / Rate);
        double span = 0, line = 0; int at = 0;
        for (int k = lo; k < hi; k++)
        {
            span += tread[k];
            double l = tread[k - 1] + tread[k] + tread[k + 1];
            if (l > line) { line = l; at = k; }
        }
        _o.WriteLine($"strongest line {at * Rate / n:F0} Hz holds {100 * line / span:F1} % of 0.7-1.4 times the block rate");
        // Even blocks put the pattern into one tone; the patent's sequence spreads it over the wheel's harmonics.
        if (spacing == TreadSpacing.Uniform) Assert.True(line / span > 0.4, $"{line / span:P0}");
        else Assert.True(line / span < 0.15, $"{line / span:P0}");
    }

    [Theory]
    [InlineData(TreadSpacing.Passenger, 64, 26.0 / 17.0)]
    [InlineData(TreadSpacing.Passenger, 68, 26.0 / 17.0)]
    [InlineData(TreadSpacing.LightTruck, 48, 25.0 / 18.0)]
    [InlineData(TreadSpacing.Truck, 96, 24.0 / 19.0)]
    [InlineData(TreadSpacing.Uniform, 68, 1.0)]
    public void TheBlocksGoRoundOnceInThePatentsLengths(TreadSpacing spacing, int blocks, double ratio)
    {
        var e = TreadPitches.Edges(spacing, blocks);
        Assert.Equal(blocks + 1, e.Length);
        Assert.Equal(0f, e[0]);
        Assert.Equal(1f, e[^1]);
        var len = Enumerable.Range(0, blocks).Select(i => (double)e[i + 1] - e[i]).ToArray();
        Assert.All(len, l => Assert.True(l > 0));
        Assert.Equal(ratio, len.Max() / len.Min(), 3);
    }
}
