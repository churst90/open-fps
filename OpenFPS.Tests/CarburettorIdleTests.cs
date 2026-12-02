using System.Diagnostics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>Lab lever IdleScrew (docs/STARTERS_AND_FUEL.md §2): the carburettor's screws set once on the running idle to
/// lean best idle, then left alone, and the idle holds on them.</summary>
public class CarburettorIdleTests
{
    private readonly ITestOutputHelper _out;
    public CarburettorIdleTests(ITestOutputHelper output) => _out = output;

    /// <summary>The engine levers the idle was tuned on (docs/ENGINE_TUNE.md, stage 5b) with the starter and the carburettor.</summary>
    private static LabLevers Levers() => new()
    {
        BurntGasBalance = true, FrictionFromParts = true, HeatFromFuel = true, VirtualDyno = true, FlameLaw = true,
        TurbulentFlame = true, SparkReserve = true, Accessories = true, FuelCut = true,
        Starter = true, Carburettor = true, IdleScrew = true,
    };

    /// <summary>Started on the key and left at idle with the pedal up: the screws are set, and once set the idle holds near
    /// the declared speed with no stall. Locked on the best reading's own air, the big cam once ran down from 900 to a stall
    /// in two seconds.</summary>
    [Theory]
    [InlineData("v8_bigcam")]
    [InlineData("charger440")]
    public void TheSetIdleHolds(string preset)
    {
        var v = VehicleProfile.ByName(preset);
        // A fresh profile reference makes this engine set its own screws rather than take a set another test left.
        var s = new EngineSynth(v.Engine with { Name = preset + ", the set live" }) { Lab = Levers() };
        int rate = RenderRate.Default;
        float dt = 1f / rate, setAt = -1f, lo = 1e9f;
        double rpm = 0, phi = 0; int n = 0;
        for (int i = 0; i < 75 * rate; i++)
        {
            s.Starter = s.HoldStarter(true, dt);
            s.Throttle = s.Starter ? s.StartingPedal : 0f;
            s.Step();
            if (setAt < 0f && s.CarbScrewState.StartsWith("set after")) setAt = i * dt;
            if (setAt >= 0f && i * dt > setAt + 2f) { rpm += s.Rpm; phi += s.CarbPhi; lo = MathF.Min(lo, s.Rpm); n++; }
        }
        float mean = (float)(rpm / Math.Max(1, n));
        _out.WriteLine($"{preset}: {s.CarbScrewState} at {setAt:F1} s; idle {mean:F0} rpm (lowest {lo:F0}; declared {v.Engine.IdleRpm:F0}), mixture {phi / Math.Max(1, n):F2}");
        Assert.True(setAt > 0f, $"{preset}'s screws were never set");
        Assert.InRange(mean, 0.9f * v.Engine.IdleRpm, 1.1f * v.Engine.IdleRpm);
        Assert.True(lo > 0.75f * v.Engine.IdleRpm, $"{preset} ran down to {lo:F0} rpm on its set screws");
    }

    /// <summary>A voice built after the bench has its screws already set: it reports the set from its first idle and never
    /// turns them (the game would make the set in VoiceBuilds, docs/STARTERS_AND_FUEL.md §3; the lever is off in the game
    /// until the launch is fixed, so the lab turns it on here).</summary>
    [Theory]
    [InlineData("v8_bigcam")]
    [InlineData("charger440")]
    public void AVoiceStartsAlreadySetWhenTheBenchHasOne(string preset)
    {
        var v = VehicleProfile.ByName(preset);
        var engine = v.Engine with { Name = preset + ", the set ahead" };
        var bench = new EngineSynth(engine) { Lab = Levers() };
        var watch = Stopwatch.StartNew();
        bench.MakeScrewSetAhead();
        watch.Stop();

        var voice = new EngineSynth(engine) { Lab = Levers() };
        int rate = RenderRate.Default;
        float dt = 1f / rate;
        bool set = false;
        for (int i = 0; i < 5 * rate && !set; i++)
        {
            voice.Starter = voice.HoldStarter(true, dt);
            voice.Throttle = voice.Starter ? voice.StartingPedal : 0f;
            voice.Step();
            string state = voice.CarbScrewState;
            Assert.False(state.StartsWith("setting") || state.StartsWith("warming"), $"{preset} turned its screws after the build: {state}");
            set = state.StartsWith("set after");
        }
        _out.WriteLine($"{preset}: the set ahead took {watch.Elapsed.TotalSeconds:F1} s; the voice: {voice.CarbScrewState}");
        Assert.True(set, $"{preset}'s voice did not start on the bench's set");
    }
}
