using OpenFPS.Sound;

namespace OpenFPS.Tests;

/// <summary>A door render runs on until it is 60 dB under its peak, keeping the samples its script made
/// (docs/LISTEN_QUEUE.md; Cody, 2026-12-03).</summary>
public class DoorRingOutTests
{
    private const int Rate = 48000 * DoorPhysics.Oversample;

    /// <summary>A 33 Hz ring decaying 30 dB a second, the knob door frame's, cut 20 dB under its start.</summary>
    private static (List<float> Hi, Action Tick) Ring(double decayDbPerSecond = 30)
    {
        var hi = new List<float>();
        double k = decayDbPerSecond / 20 * Math.Log(10);
        Action tick = () => { double t = hi.Count / (double)Rate; hi.Add((float)(Math.Exp(-k * t) * Math.Sin(2 * Math.PI * 33 * t))); };
        while (hi.Count < Rate * 20 / decayDbPerSecond) tick();
        return (hi, tick);
    }

    /// <summary>The heard level of the last window against the heard peak, in dB.</summary>
    private static double EndDb(List<float> hi)
    {
        var y = DoorPhysics.Decimate(hi, Rate, 1, out double peak);
        int window = (int)(DoorPhysics.RingOutWindowSeconds * 48000), edge = 49;
        double m = 0;
        for (int i = y.Length - edge - window; i < y.Length - edge; i++) m = Math.Max(m, Math.Abs(y[i]));
        return 20 * Math.Log10(m / peak);
    }

    [Fact]
    public void ARingCutWhileLoudRunsOnTo60DbUnderItsPeak()
    {
        var (hi, tick) = Ring();
        var script = hi.ToArray();
        Assert.True(EndDb(hi) > -25);
        var log = new List<string>();
        double added = DoorPhysics.RingOut(hi, Rate, tick, log.Add);
        Assert.InRange(added, 1.3, 1.5);   // 40 dB more at 30 dB a second
        Assert.True(EndDb(hi) <= -DoorPhysics.RingOutDb, $"ends {EndDb(hi):F1} dB");
        Assert.Equal(script, hi.Take(script.Length).ToArray());
        Assert.Single(log, l => l.StartsWith("rang on"));
    }

    [Fact]
    public void ARenderAlreadyQuietGetsNothingAdded()
    {
        var (hi, tick) = Ring();
        DoorPhysics.RingOut(hi, Rate, tick, _ => { });
        int n = hi.Count;
        var log = new List<string>();
        Assert.Equal(0, DoorPhysics.RingOut(hi, Rate, tick, log.Add));
        Assert.Equal(n, hi.Count);
        Assert.Empty(log);
    }

    [Fact]
    public void ASoundThatDoesNotDieStopsAtTheLongestAndSaysSo()
    {
        var (hi, tick) = Ring(decayDbPerSecond: 2);
        var log = new List<string>();
        double added = DoorPhysics.RingOut(hi, Rate, tick, log.Add);
        Assert.InRange(added, DoorPhysics.RingOutLongestSeconds, DoorPhysics.RingOutLongestSeconds + DoorPhysics.RingOutWindowSeconds);
        Assert.Contains("still sounds", Assert.Single(log));
    }

    [Fact]
    public void AKnobDoorCloseEndsInSilence()
    {
        // The render fingerprint's close. Before the run-on, 73 of the 78 knob door closes in the cache ended less than 60 dB under their peak.
        var pcm = KnobDoor.RenderGameClose(new KnobDoor.Door { Width = 1.1f, HingeWear = KnobDoor.WearOf(0), Seed = 1 }, 48000, KnobDoor.Shut.Normal);
        double peak = pcm.Max(v => Math.Abs(v));
        int window = (int)(DoorPhysics.RingOutWindowSeconds * 48000), edge = 49;
        double end = 0;
        for (int i = pcm.Length - edge - window; i < pcm.Length - edge; i++) end = Math.Max(end, Math.Abs(pcm[i]));
        Assert.True(20 * Math.Log10(end / peak) <= -DoorPhysics.RingOutDb + 0.5, $"ends {20 * Math.Log10(end / peak):F1} dB under its peak");
    }
}
