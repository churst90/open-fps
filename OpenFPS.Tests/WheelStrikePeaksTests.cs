using System.Security.Cryptography;
using OpenFPS.Sound.Core;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A tyre size's strike peaks are worked out once and shared (found in Resonance, 2026-12-10: 30 to 40 ms of every
/// vehicle's making), and every strike is the same to the sample as when each tyre stepped its own.
/// </summary>
public class WheelStrikePeaksTests
{
    private readonly ITestOutputHelper _o;
    public WheelStrikePeaksTests(ITestOutputHelper o) => _o = o;

    /// <summary>Taken from the strikes before the table was shared: a small tyre clamped to 0.15 m, a car's and a
    /// truck's, each at 44.1 and 48 kHz, struck slow and fast, the street's sound and the cabin's.</summary>
    private const string Fingerprint = "556327587fa4dfcc376c412c5155d3761f0480d2585083825a1ec74089429372";

    [Fact]
    public void EveryStrikeIsTheSameToTheSample()
    {
        using var sha = SHA256.Create();
        foreach (int rate in new[] { 44100, 48000 })
            foreach (float radius in new[] { 0.10f, 0.33f, 0.52f })
                foreach (float kmh in new[] { 15f, 60f })
                {
                    float v = kmh / 3.6f;
                    var strikes = new WheelStrikes(new[] { radius, radius }, rate);
                    float pa = WheelStrikes.PeakPascals(v, 4000f, WheelStrikes.CrossingStepMetres);
                    float tc = WheelStrikes.ContactSeconds(v, radius);
                    strikes.Queue(new[] { new WheelStrike(0, 0.0, pa, tc), new WheelStrike(1, 0.05, pa * 0.5f, tc * 2f) });
                    strikes.Drain(0, 0, 0.0, rate, 1f);
                    var bytes = new byte[rate / 4 * 4 * 4];
                    for (int i = 0; i < rate / 4; i++)
                    {
                        strikes.Advance(i);
                        BitConverter.TryWriteBytes(bytes.AsSpan(i * 16), strikes.Out(0));
                        BitConverter.TryWriteBytes(bytes.AsSpan(i * 16 + 4), strikes.Out(1));
                        BitConverter.TryWriteBytes(bytes.AsSpan(i * 16 + 8), strikes.Cab(0));
                        BitConverter.TryWriteBytes(bytes.AsSpan(i * 16 + 12), strikes.Cab(1));
                    }
                    sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
                }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        string hash = Convert.ToHexString(sha.Hash!).ToLowerInvariant();
        _o.WriteLine(hash);
        Assert.Equal(Fingerprint, hash);
    }

    [Fact]
    public void TyresOfOneSizeShareOneTable()
    {
        var a = new WheelStrikes(new[] { 0.31f, 0.47f }, 48000);
        var b = new WheelStrikes(new[] { 0.31f }, 48000);
        var c = new WheelStrikes(new[] { 0.31f }, 44100);
        Assert.Same(a.StrikePeaksOf(0), b.StrikePeaksOf(0));
        Assert.NotSame(a.StrikePeaksOf(0), a.StrikePeaksOf(1));
        Assert.NotSame(b.StrikePeaksOf(0), c.StrikePeaksOf(0));
        // Under the clamp every tyre is a 0.15 m one.
        Assert.Same(new WheelStrikes(new[] { 0.08f }, 48000).StrikePeaksOf(0), new WheelStrikes(new[] { 0.12f }, 48000).StrikePeaksOf(0));
    }

    [Fact]
    public async Task TheTyresOctaveBandsAreBuiltAheadOnce()
    {
        // A rate no other test uses, so the build is this test's own.
        const float rate = 37800f;
        Assert.False(RollingOctaves.Ready(rate));
        var soon = RollingOctaves.PrepareSoon(rate);
        // A bank made meanwhile waits for that build rather than making its own.
        var bank = new RollingOctaves.Bank(rate);
        await soon.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(RollingOctaves.Ready(rate));
        Assert.Equal(rate, bank.Rate);
    }
}
