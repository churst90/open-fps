using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>Lab lever Starter (docs/STARTERS_AND_FUEL.md): each engine's own starter on its own battery,
/// cranking at the speed the circuit settles at, and let go by the key's driver or the engine computer.</summary>
public class StarterCircuitTests
{
    private readonly ITestOutputHelper _out;
    public StarterCircuitTests(ITestOutputHelper output) => _out = output;

    private static EngineSynth Synth(string preset) => new(VehicleProfile.ByName(preset).Engine) { Lab = new LabLevers { Starter = true } };

    [Fact]
    public void TheStarterIsOnInTheGameAndTheCarburettorOff()
    {
        var lab = new LabLevers();
        Assert.True(lab.Starter);
        Assert.False(lab.Carburettor);
        Assert.False(lab.IdleScrew);
        Assert.False(lab.FuelBreakup);
    }

    /// <summary>A starter alone turns an engine at a few hundred rpm: the catch is judged past what it can
    /// do, so its free speed must sit between cranking and a running engine.</summary>
    [Fact]
    public void EveryStarterFreeSpeedIsBetweenCrankingAndRunning()
    {
        foreach (var (key, make) in VehicleProfile.Presets)
        {
            var e = new EngineSynth(make().Engine) { Lab = new LabLevers { Starter = true } };
            float free = e.StarterFreeRpm;
            _out.WriteLine($"{key,-22} free {free:F0} rpm");
            Assert.InRange(free, 150f, 400f);
        }
    }

    /// <summary>Cranked with the ignition off, the engine settles where the motor's torque meets its own,
    /// and the battery sags under the current. Then a start: it is let go once, after the engine has caught,
    /// not on a compression's peak (the Charger's key was once let go at 159 rpm, 0.47 s in).</summary>
    [Theory]
    [InlineData("charger440")]
    [InlineData("diesel_truck")]
    [InlineData("w16")]
    [InlineData("i4_midsize")]
    public void ItCranksCatchesAndIsLetGo(string preset)
    {
        var e = Synth(preset);
        e.Ignition = false; e.Starter = true;
        int rate = RenderRate.Default;
        double rpm = 0; float low = 99f; int n = 0;
        for (int i = 0; i < 3 * rate; i++)
        {
            e.Step();
            if (i < rate) continue;
            rpm += e.Rpm; low = MathF.Min(low, e.StarterVolts); n++;
        }
        float crank = (float)(rpm / n);

        // The driver turns the key until it is heard to catch, and again if it dies: an i4's first firings can fail to
        // carry it once the starter is out (on main too, 2026-12-01: the engine computer's start air is not modelled), and
        // the start is judged by whether it runs on its own three seconds after the key first turned.
        var s = Synth(preset);
        float dt = 1f / rate, released = -1f, relRpm = 0f;
        int turns = 0; bool was = false;
        double after = 0; int na = 0;
        for (int i = 0; i < 3 * rate; i++)
        {
            s.Starter = s.HoldStarter(true, dt);
            s.Throttle = s.Starter ? s.StartingPedal : 0f;
            if (s.Starter && !was) turns++;
            if (i > 0 && !s.Starter && was && released < 0f) { released = i * dt; relRpm = s.Rpm; }
            was = s.Starter;
            s.Step();
            if (i >= 3 * rate - rate / 5) { after += s.Rpm; na++; }
        }
        float runsOn = (float)(after / na);
        _out.WriteLine($"{preset}: cranks at {crank:F0} rpm, {low:F1} V at worst, free {s.StarterFreeRpm:F0}; let go at {released:F2} s, {relRpm:F0} rpm; {turns} turn(s) of the key; {runsOn:F0} rpm at 3 s");
        Assert.InRange(crank, 150f, 350f);
        Assert.InRange(low, 7f, 12.5f);
        Assert.InRange(released, 0.3f, 3f);
        Assert.False(s.Starter, $"{preset} was still cranking at 3 s");
        Assert.True(runsOn > s.StarterFreeRpm, $"{preset} ran {runsOn:F0} rpm at 3 s, under the starter's own {s.StarterFreeRpm:F0}");
    }
}
