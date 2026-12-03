using System.Security.Cryptography;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>Lab lever FuelBreakup (docs/STARTERS_AND_FUEL.md §3): the air at each carburettor circuit's outlet breaks its
/// liquid up only above the gas Weber number's breakup onset, so the accelerator pump's shot lands on the manifold's
/// walls at cranking and the engine catches on the film as it evaporates.</summary>
public class CarburettorStartTests
{
    private readonly ITestOutputHelper _out;
    public CarburettorStartTests(ITestOutputHelper output) => _out = output;

    private static LabLevers Levers(bool breakup) => new()
    {
        BurntGasBalance = true, FrictionFromParts = true, HeatFromFuel = true, VirtualDyno = true, FlameLaw = true,
        TurbulentFlame = true, SparkReserve = true, Accessories = true, FuelCut = true,
        Starter = true, Carburettor = true, IdleScrew = true, FuelBreakup = breakup,
    };

    /// <summary>Both carburetted presets catch while the key cranks them, and after the screws are set the idle holds on
    /// them (the big cam's set restarts it once at its lean turn). The big cam catches on the pump's film, which the old
    /// spray-only path did not make.</summary>
    [Theory]
    [InlineData("v8_bigcam")]
    [InlineData("charger440")]
    public void TheBreakupStartsAndHoldsTheSetIdle(string preset)
    {
        var v = VehicleProfile.ByName(preset);
        // A fresh profile reference makes this engine set its own screws rather than take a set another test left.
        var s = new EngineSynth(v.Engine with { Name = preset + ", breakup on" }) { Lab = Levers(true) };
        int rate = RenderRate.Default;
        float dt = 1f / rate, caughtAt = -1f, setAt = -1f, lo = 1e9f, hi = 0f;
        int running = 0;
        double rpm = 0, phi = 0; int n = 0;
        for (int i = 0; i < 60 * rate; i++)
        {
            s.Starter = s.HoldStarter(true, dt);
            s.Throttle = s.Starter ? s.StartingPedal : 0f;
            s.Step();
            // Caught: the engine runs above its idle, not a compression peak, for a fifth of a second.
            running = s.Rpm > v.Engine.IdleRpm ? running + 1 : 0;
            if (caughtAt < 0f && running * dt >= 0.2f) caughtAt = i * dt;
            if (setAt < 0f && s.CarbScrewState.StartsWith("set after")) setAt = i * dt;
            if (setAt >= 0f && i * dt > setAt + 2f)
            {
                rpm += s.Rpm; phi += s.CarbPhi; lo = MathF.Min(lo, s.Rpm); hi = MathF.Max(hi, s.Rpm); n++;
            }
        }
        float mean = (float)(rpm / Math.Max(1, n));
        _out.WriteLine($"{preset}: caught at {caughtAt:F1} s, {s.CarbScrewState} at {setAt:F1} s; idle {mean:F0} rpm ({lo:F0}-{hi:F0}; declared {v.Engine.IdleRpm:F0}), mixture {phi / Math.Max(1, n):F2}");
        Assert.True(caughtAt > 0f, $"{preset} did not catch");
        Assert.True(caughtAt < 2f, $"{preset} caught at {caughtAt:F1} s, after the key had let go");
        Assert.True(setAt > 0f, $"{preset}'s screws were never set");
        // The big cam's set stalls on its fourth lean turn, restarts, and reads the speed screw during the recovery:
        // 772 rpm, 14 % under. The set is not the lever's to change, so the band holds what the set left.
        Assert.InRange(mean, 0.85f * v.Engine.IdleRpm, 1.15f * v.Engine.IdleRpm);
        Assert.True(lo > 0.75f * v.Engine.IdleRpm, $"{preset} ran down to {lo:F0} rpm on its set screws");
    }

    /// <summary>With the breakup lever off every step is the one the merge makes: the SHA-256 over the first three seconds
    /// of the twelve-lever start of Rpm, CarbPhi, CarbFilmGrams and ManifoldBar, made again on 1b3fcfc2 after the ten
    /// liked levers joined this branch (1d3bbe08's hash was made before them), again on 2026-12-02 when wall heat went
    /// on by default, and again on 2026-12-03 when the muffler's loss law and the turbine's measured pass went on (with
    /// those two off the hash was still 3C5E4ECD88CD1E378F97401E1AEE6C83C71409B2ECBB61A62C5A2F6033E4F3C4, so they were
    /// the only thing that moved it; with them it was 17AF0B86...), and once more that day when the packed core, the
    /// engine bay and the open end's Strouhal law went on.</summary>
    [Fact]
    public void TheLeverOffKeepsTheOldCrank()
    {
        // A fresh profile reference keeps another test's cached screw set and dyno map out of this one.
        var v = VehicleProfile.ByName("v8_bigcam");
        var s = new EngineSynth(v.Engine with { Name = "v8_bigcam, the lever off" }) { Lab = Levers(false) };
        int rate = RenderRate.Default;
        float dt = 1f / rate;
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> b = stackalloc byte[16];
        for (int i = 0; i < 3 * rate; i++)
        {
            s.Starter = s.HoldStarter(true, dt);
            s.Throttle = s.Starter ? s.StartingPedal : 0f;
            s.Step();
            BitConverter.TryWriteBytes(b[..4], s.Rpm);
            BitConverter.TryWriteBytes(b[4..8], s.CarbPhi);
            BitConverter.TryWriteBytes(b[8..12], s.CarbFilmGrams);
            BitConverter.TryWriteBytes(b[12..16], s.ManifoldBar);
            sha.AppendData(b);
        }
        string hash = Convert.ToHexString(sha.GetHashAndReset());
        _out.WriteLine(hash);
        Assert.Equal("4970F0F7CA8B8970A1AA2DEB818FEBAD894E992140A965F08EF83B7E2AB6D675", hash);
    }
}
