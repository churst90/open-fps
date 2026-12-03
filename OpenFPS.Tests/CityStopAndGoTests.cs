using System.Collections.Concurrent;
using OpenFPS.Audio.Fmod;
using OpenFPS.Models;
using OpenFPS.Sound.Core;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>Every city vehicle through a street's stops: away, cruise, a stop, a light, a creep, a hard stop. Reports the
/// lowest rpm the engine reaches while it should be running, against its own idle.</summary>
public class CityStopAndGoTests
{
    private readonly ITestOutputHelper _o;
    public CityStopAndGoTests(ITestOutputHelper o) => _o = o;
    private const int Sr = 44100, Block = 512;

    /// <summary>Target speeds, m/s, as (seconds, from, to) ramps.</summary>
    private static readonly (float Sec, float From, float To)[] Cycle =
    {
        (4f, 0f, 0f), (7f, 0f, 13.9f), (5f, 13.9f, 13.9f), (4.6f, 13.9f, 0f), (15f, 0f, 0f),
        (2.5f, 0f, 3f), (1.5f, 3f, 3f), (1.5f, 3f, 0f), (4f, 0f, 0f), (2.5f, 0f, 3f), (1.5f, 3f, 0f), (6f, 0f, 0f),
        (6f, 0f, 8.3f), (1.7f, 8.3f, 0f), (12f, 0f, 0f), (8f, 0f, 11f), (3f, 11f, 11f), (8f, 11f, 0f), (10f, 0f, 0f),
    };

    internal static (float Idle, float Lowest, float LowestAt, float Below, float Swing) Run(string key, bool wallHeat)
    {
        var v = MachineRegistry.VehicleFor(key);
        var voice = new EngineVoiceState(v, Sr, 11);
        voice.Engine.Lab = new LabLevers { WallHeat = wallHeat };
        voice.Revive();
        var buf = new float[Block];
        float dt = Block / (float)Sr, t = 0f;
        var trace = new List<(float T, float Rpm)>();
        foreach (var (sec, from, to) in Cycle)
            for (float s = 0f; s < sec; s += dt, t += dt)
            {
                voice.TargetSpeed = from + (to - from) * s / sec;
                voice.Render(buf);
                trace.Add((t, voice.Engine.Rpm));
            }
        // Its own idle is the one it has settled to by the end of the long stop, not the start's fast idle: measured
        // against a cold 928 rpm, the police car's warm 680 sagging a fifth as the throttle came on read as a stall.
        var idles = trace.Where(p => p.T > 30f && p.T < 35.5f).Select(p => p.Rpm).OrderBy(r => r).ToList();
        float idle = idles[idles.Count / 2], lowest = float.MaxValue, lowestAt = 0f, below = 0f, hi = 0f, lo = float.MaxValue;
        foreach (var (pt, rpm) in trace)
        {
            if (pt > 96f) { hi = MathF.Max(hi, rpm); lo = MathF.Min(lo, rpm); }
            if (pt < 4f) continue;
            if (rpm < lowest) { lowest = rpm; lowestAt = pt; }
            if (rpm < 0.6f * idle) below += dt;
        }
        return (idle, lowest, lowestAt, below, (hi - lo) / idle);
    }

    [Fact]
    public void NoCityEngineDiesInTraffic()
    {
        var got = new ConcurrentDictionary<(string, bool), (float Idle, float Lowest, float LowestAt, float Below, float Swing)>();
        var keys = CityFleetVoiceTests.CityTraffic.ToArray();
        Parallel.ForEach(keys.SelectMany(k => new[] { (k, true), (k, false) }),
                         p => got[p] = Run(p.k, p.Item2));
        var bad = new List<string>();
        foreach (var k in keys)
        {
            var on = got[(k, true)]; var off = got[(k, false)];
            _o.WriteLine($"{k,-22} wall on: idle {on.Idle,5:F0} lowest {on.Lowest,5:F0} at {on.LowestAt,5:F1} s, {on.Below,4:F1} s under 60 %, settled swing {on.Swing * 100f,3:F0} %"
                       + $"   off: idle {off.Idle,5:F0} lowest {off.Lowest,5:F0} at {off.LowestAt,5:F1} s, {off.Below,4:F1} s, swing {off.Swing * 100f,3:F0} %");
            // The clutch going in at a stop sags any idle for a block or two, with wall heat off as well; a stall was
            // seconds under, down to nothing (i4_sport_street 11.4 s, police_interceptor 4.1 s, 2026-12-02).
            if (on.Below > 0.5f || on.Lowest < 0.45f * on.Idle) bad.Add(k);
        }
        Assert.True(bad.Count == 0, "stalled or near it with wall heat on: " + string.Join(", ", bad));
    }
}
