using OpenFPS.Models;
using OpenFPS.Audio.Fmod;
using Xunit.Abstractions;
using OpenFPS.Materials;

namespace OpenFPS.Tests;

/// <summary>
/// The inside of a car: the same machine through a different path. A steel body stops the top end far
/// more than the bottom (the mass law), the seals let a little of everything in, the cabin booms, and
/// the wind, the one new source, rises steeply with speed.
/// </summary>
public class CabinTests
{
    /// <summary>The law as a world with the shipped hearing places by.</summary>
    private static readonly OpenFPS.Sound.Hearing.HearingSettings Law = new();

    private const int Rate = 44100;
    private readonly ITestOutputHelper _o;
    public CabinTests(ITestOutputHelper o) { _o = o; AcousticRegistry.Initialize(); }

    private readonly record struct Heard(float Db, float HighShareDb);

    /// <summary>Two seconds at a steady speed, after one to settle. Level in dB SPL, and how much of
    /// it is above two kilohertz, in dB against the whole.</summary>
    private static Heard Listen(string preset, float speed, bool inside)
    {
        var v = MachineRegistry.VehicleFor(preset);
        var voice = new EngineVoiceState(v, Rate, 7) { Interior = inside };
        voice.PlaceAtSpeed(speed);
        voice.TargetSpeed = speed;
        voice.Revive();
        var buf = new float[1024];
        for (int i = 0; i < Rate / 1024; i++) voice.Render(buf);

        double all = 0, high = 0; long n = 0;
        float hpA = MathF.Exp(-2f * MathF.PI * 2000f / Rate), hp = 0f, prev = 0f;
        for (int b = 0; b < 2 * Rate / 1024; b++)
        {
            voice.Render(buf);
            foreach (float s in buf)
            {
                float pa = s * voice.PascalsAtFullScale;
                hp = hpA * (hp + pa - prev); prev = pa;
                all += (double)pa * pa; high += (double)hp * hp; n++;
            }
        }
        float db = 10f * MathF.Log10((float)(all / n) / (20e-6f * 20e-6f));
        return new Heard(db, 10f * MathF.Log10((float)(high / Math.Max(1e-30, all))));
    }

    /// <summary>
    /// A voice made while the car is parked, engine off, then the key turned: it cranks, catches and runs
    /// ("I press T to start and the car doesn't sound like it's running").
    /// </summary>
    [Fact]
    public void AVoiceStartedWithTheEngineOffStartsWhenTheKeyIsTurned()
    {
        var v = MachineRegistry.VehicleFor("i4_economy");
        var voice = new EngineVoiceState(v, Rate, 7) { Running = false };
        voice.PlaceAtSpeed(0f);
        voice.TargetSpeed = 0f;
        voice.Revive();
        var buf = new float[1024];
        float Db(int blocks)
        {
            double sum = 0; long n = 0;
            for (int b = 0; b < blocks; b++)
            {
                voice.Render(buf);
                foreach (float s in buf) { float pa = s * voice.PascalsAtFullScale; sum += pa * pa; n++; }
            }
            return 10f * MathF.Log10((float)(sum / n) / (20e-6f * 20e-6f) + 1e-12f);
        }
        float off = Db(Rate / 1024 * 2);
        voice.Running = true;
        float cranking = Db(Rate / 1024);
        float running = Db(Rate / 1024 * 3);
        _o.WriteLine($"off {off:F1} dB, first second after the key {cranking:F1} dB, then {running:F1} dB (rpm {voice.Engine.Rpm:F0})");
        Assert.True(running > 60f, $"the engine was started and measures {running:F1} dB at 1 m");
        Assert.True(voice.Engine.Rpm > v.Engine.IdleRpm * 0.7f, $"the engine is turning at {voice.Engine.Rpm:F0} rpm");
    }

    /// <summary>
    /// The loudness law applies to what the engine is doing now: a car is declared at full load, and
    /// idling 25 dB under it went uncompressed, under a window air conditioner. With the ear model off, idle
    /// lands 0.45 of the way down. With it on, the lift also counts the idle's tone: the muffler's laws
    /// leave an idle mostly bass the ear barely hears, so it is lifted further, never less.
    /// </summary>
    [Fact]
    public void AnIdlingEngineIsLiftedByTheLoudnessLaw()
    {
        var v = MachineRegistry.VehicleFor("i4_economy");
        float Idle(bool live, bool ear)
        {
            var voice = new EngineVoiceState(v, Rate, 7)
            {
                CompensateLevel = live,
                Hearing = new OpenFPS.Sound.Hearing.HearingSettings { EarModelOn = ear },
            };
            voice.PlaceAtSpeed(0f);
            voice.TargetSpeed = 0f;
            voice.Revive();
            var buf = new float[1024];
            for (int i = 0; i < 2 * Rate / 1024; i++) voice.Render(buf);
            double sum = 0; long n = 0;
            for (int b = 0; b < 2 * Rate / 1024; b++)
            {
                voice.Render(buf);
                foreach (float s in buf) { float pa = s * voice.PascalsAtFullScale; sum += pa * pa; n++; }
            }
            return 10f * MathF.Log10((float)(sum / n) / (20e-6f * 20e-6f));
        }
        float trueIdle = Idle(false, false), unweighted = Idle(true, false), heard = Idle(true, true);
        float expected = (v.SourceLevelDb - trueIdle) * (1f - Law.Compression);
        _o.WriteLine($"idle {trueIdle:F1} dB true, {unweighted:F1} dB under the unweighted law (lifted {unweighted - trueIdle:F1}, "
                     + $"the law says {expected:F1}), {heard:F1} dB with the ear model (lifted {heard - trueIdle:F1})");
        Assert.InRange(unweighted - trueIdle, expected - 3f, expected + 3f);
        Assert.True(heard >= unweighted - 0.5f, $"the ear model lifts the idle {heard - trueIdle:F1} dB, less than the unweighted law's {unweighted - trueIdle:F1}");
    }

    [Fact]
    public void InsideIsQuieterAndDarkerThanOutside()
    {
        var outside = Listen("i4_economy", 20f, inside: false);
        var inside = Listen("i4_economy", 20f, inside: true);
        _o.WriteLine($"72 km/h: outside at 1 m {outside.Db:F1} dB (top end {outside.HighShareDb:F1}), "
                   + $"inside {inside.Db:F1} dB (top end {inside.HighShareDb:F1})");
        Assert.True(inside.Db < outside.Db - 12f, $"inside {inside.Db:F1} against outside {outside.Db:F1}");
        Assert.True(inside.HighShareDb < outside.HighShareDb - 6f, "the body took nothing off the top");
    }

    /// <summary>
    /// A small car inside, unweighted: about 60 dB idling and the mid-seventies at motorway speed. Quoted
    /// figures are A-weighted (40-50 dBA, 65-70 at 110 km/h), and A takes 20 dB off the boom under 100 Hz.
    /// Wide bands: this catches a path out by a factor of ten, not a tuning.
    /// </summary>
    [Fact]
    public void AHatchbackInsideIsAsLoudAsOne()
    {
        float idle = Listen("i4_economy", 0f, inside: true).Db;
        float town = Listen("i4_economy", 14f, inside: true).Db;
        float motorway = Listen("i4_economy", 30.6f, inside: true).Db;
        _o.WriteLine($"inside: idle {idle:F1}, 50 km/h {town:F1}, 110 km/h {motorway:F1} dB SPL");
        Assert.InRange(idle, 45f, 70f);
        Assert.InRange(motorway, 65f, 85f);
        Assert.True(motorway > town + 3f, "going twice as fast inside was not louder");
    }
}
