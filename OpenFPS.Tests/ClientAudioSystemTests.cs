using OpenFPS.Audio.Core;
using System.Numerics;
using OpenFPS.Models;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// What ClientAudioSystem tells the mixer about cars: which ones get a voice, which kind, at what
/// level, and with which acoustic path. Driven through <see cref="ClientAudioHarness"/>, so the
/// budget, the facade and the acoustic worker are the real ones.
/// </summary>
public class ClientAudioSystemTests
{
    /// <summary>The law as a world with the shipped hearing places by.</summary>
    private static readonly OpenFPS.Sound.Hearing.HearingSettings Law = new();

    private readonly ITestOutputHelper _o;
    public ClientAudioSystemTests(ITestOutputHelper o) => _o = o;

    private const string Preset = "v6";
    private const int NearCar = 1;
    private const int DistantNear = 1001;    // voiced from afar, 45 m out
    private const int DistantFar = 1002;     // voiced from afar, 110 m out

    /// <summary>
    /// A full live budget of cars in a ring 20 m round the listener, and two more of the same kind
    /// further out, which can only be voiced by borrowing. Air absorption saturates a little past
    /// 130 m, so the two outliers sit inside that for their paths to be told apart.
    /// </summary>
    private static ClientAudioHarness Field()
    {
        var h = new ClientAudioHarness();
        h.StandAt(Vector3.Zero);
        int budget = new VoiceBudgets().Engines;
        for (int i = 0; i < budget; i++)
        {
            float a = i * 2f * MathF.PI / budget;
            h.AddCar(NearCar + i, Preset, new Vector3(20f * MathF.Cos(a), 0f, 20f * MathF.Sin(a)));
        }
        h.AddCar(DistantNear, Preset, new Vector3(0f, 0f, -45f));
        h.AddCar(DistantFar, Preset, new Vector3(0f, 0f, -110f));
        return h;
    }

    /// <summary>
    /// Every voice started for a vehicle (live engine, borrowed voice, horn) gets an acoustic path. A
    /// voice with no path is never occluded or darkened: before d538b01 every car voiced from afar was,
    /// heard as a white-noise wash from the edge of the city.
    /// </summary>
    [Fact]
    public void EveryVoiceOfEveryCarIsGivenAnAcousticPath()
    {
        var h = Field();
        h.Honk(NearCar);
        h.Honk(DistantNear);

        int[] voices =
        {
            NearCar,
            h.HornVoice(NearCar),
            h.DistantVoice(DistantNear),
            h.HornVoice(DistantNear),
            h.DistantVoice(DistantFar),
        };
        bool allStarted = h.TickUntil(() => voices.All(h.Mixer.WasStarted), 120);
        Assert.True(allStarted, "not started: " + string.Join(", ", voices.Where(v => !h.Mixer.WasStarted(v))));

        // Each in its own emitter, from the registry's pass: the voices of a moving thing have no other writer.
        bool allPathed = h.TickUntil(() => voices.All(h.Mixer.HasCarried), 300);
        _o.WriteLine(string.Join("\n", voices.Select(v => $"{v}: started {h.Mixer.WasStarted(v)}, paths {h.Mixer.Carried.GetValueOrDefault(v)?.Count ?? 0}")));
        Assert.True(allPathed, "no acoustic path for: " + string.Join(", ", voices.Where(v => !h.Mixer.HasCarried(v))));
        Assert.DoesNotContain(voices, h.Mixer.HasPath);

        // A borrowed voice and a horn are behind whatever their car is behind: the car's own path.
        h.Tick();
        var borrowed = h.Mixer.LastCarried(h.DistantVoice(DistantNear));
        var horn = h.Mixer.LastCarried(h.HornVoice(DistantNear));
        Assert.Equal(borrowed.Occlusion, horn.Occlusion);
        Assert.Equal(borrowed.AirHighDb, horn.AirHighDb);
        Assert.Equal(borrowed.EqMid, horn.EqMid);
    }

    /// <summary>A car voiced from afar is darkened by the air with distance (110 m more than 45 m, both more
    /// than a live engine at 20 m), not arriving with its high band intact.</summary>
    [Fact]
    public void ADistantVoiceIsDarkenedByTheAirInProportionToItsDistance()
    {
        var h = Field();
        int nearVoice = h.DistantVoice(DistantNear), farVoice = h.DistantVoice(DistantFar);
        Assert.True(h.TickUntil(() => h.Mixer.HasCarried(nearVoice) && h.Mixer.HasCarried(farVoice) && h.Mixer.HasCarried(NearCar), 300),
            "the borrowed voices were never given a path");

        float live = h.Mixer.LastCarried(NearCar).AirHighDb;
        float at45 = h.Mixer.LastCarried(nearVoice).AirHighDb;
        float at110 = h.Mixer.LastCarried(farVoice).AirHighDb;
        _o.WriteLine($"air, high band: live at 20 m {live:F2} dB, borrowed at 45 m {at45:F2} dB, borrowed at 110 m {at110:F2} dB");

        Assert.True(at45 > live, $"45 m ({at45}) should be darker than 20 m ({live})");
        Assert.True(at110 > at45 + 3f, $"110 m ({at110}) should be clearly darker than 45 m ({at45})");
    }

    /// <summary>A car's voice is placed by its own declared level and size, Law.Place(SourceLevelDb,
    /// outlet separation), live or borrowed; presets 20 dB apart must not come out the same.</summary>
    [Theory]
    [InlineData("v6")]
    [InlineData("school_bus")]
    [InlineData("nascar_v8")]
    public void AnEngineIsPlacedAtItsOwnDeclaredLevel(string preset)
    {
        var h = new ClientAudioHarness();
        h.StandAt(Vector3.Zero);
        h.AddCar(NearCar, preset, new Vector3(30f, 0f, 0f));
        // Enough of the same kind that the last one has to borrow.
        for (int i = 1; i <= new VoiceBudgets().Engines; i++)
            h.AddCar(NearCar + i, preset, new Vector3(30f + i * 0.5f, 0f, 40f + i));
        int last = NearCar + new VoiceBudgets().Engines;
        int borrowed = h.DistantVoice(last);
        Assert.True(h.TickUntil(() => h.Mixer.WasStarted(NearCar) && h.Mixer.WasStarted(borrowed), 120));

        var profile = MachineRegistry.VehicleFor(preset);
        Assert.True(profile.SourceLevelDb > 0f, "every preset declares its level");
        float extent = Vector3.Distance(new Vector3(0f, profile.ExhaustHeight, profile.ExhaustOffsetZ),
                                        new Vector3(0f, profile.IntakeHeight, profile.IntakeOffsetZ));
        // The engine's kind declares a working distance (ISO 362-1); the placement takes it unless the switch is off.
        float w = Law.InForce(OpenFPS.Models.ModelKindTable.WorkingDistanceOf("engine:" + preset));
        var (gain, reference) = Law.PlaceWorking(profile.SourceLevelDb, extent, w);

        var live = h.Mixer.Latest[NearCar];
        _o.WriteLine($"{preset}: {profile.SourceLevelDb} dB, extent {extent:F2} m -> gain {gain:F4}, reference {reference:F2} m; "
                   + $"live {live.Volume:F4}/{live.MinDistance:F2}, borrowed {h.Mixer.Latest[borrowed].Volume:F4}/{h.Mixer.Latest[borrowed].MinDistance:F2}");
        Assert.Equal(preset, live.EngineKey);
        if (live.ExtentMetres == 0f)
        {
            // A voice at each end (a bus at 30 m): the length is where the ends are, not widened as well.
            var (pointGain, pointReference) = Law.PlaceWorking(profile.SourceLevelDb, w);
            Assert.Equal(pointGain, live.Volume, 5);
            Assert.Equal(pointReference, live.MinDistance, 4);
        }
        else
        {
            Assert.Equal(gain, live.Volume, 5);
            Assert.Equal(reference, live.MinDistance, 4);
            Assert.Equal(extent, live.ExtentMetres, 4);
        }
        // Either way the same level beyond the car's length: Widen holds gain times reference.
        Assert.Equal(gain * reference, live.Volume * live.MinDistance, 3);
        Assert.Equal(Law.AudibleRange(profile.SourceLevelDb, w), live.Range, 2);

        var far = h.Mixer.Latest[borrowed];
        Assert.Equal(gain, far.Volume, 5);
        Assert.Equal(reference, far.MinDistance, 4);

        if (MathF.Abs(profile.SourceLevelDb - AudioWorld.EngineSourceLevelDb) > 3f)
        {
            var (fallbackGain, fallbackRef) = Law.Place(AudioWorld.EngineSourceLevelDb, extent);
            Assert.False(MathF.Abs(fallbackGain * fallbackRef - live.Volume * live.MinDistance) < 1e-4f,
                "placed at the fallback level, not the preset's own");
        }
    }

    /// <summary>With more cars than the live budget the nearest get live engines and the next borrow; walk
    /// to the other end of the line and the two sets swap.</summary>
    [Fact]
    public void TheNearestCarsAreSynthesizedAndTheRestBorrowAndMovingSwapsThem()
    {
        var h = new ClientAudioHarness();
        int budget = new VoiceBudgets().Engines;
        const int extra = 8;
        int n = budget + extra;
        for (int i = 0; i < n; i++) h.AddCar(i + 1, Preset, new Vector3(10f + i * 10f, 0f, 0f));
        int CarAt(int index) => index + 1;

        h.StandAt(Vector3.Zero);
        h.Tick(budget);      // engines are admitted two an update
        for (int i = 0; i < budget; i++)
            Assert.True(h.Mixer.Live.Contains(CarAt(i)), $"car {i} ({10 + i * 10} m) should have a live engine");
        for (int i = budget; i < n; i++)
        {
            Assert.False(h.Mixer.Live.Contains(CarAt(i)), $"car {i} ({10 + i * 10} m) is outside the budget but has a live engine");
            Assert.True(h.Mixer.Live.Contains(h.DistantVoice(CarAt(i))), $"car {i} should be voiced from afar");
        }

        // To the far end, past the hold that stops an engine being dropped the moment it started.
        h.StandAt(new Vector3(10f + n * 10f, 0f, 0f));
        h.Wait(3.0);
        h.Tick(budget);

        for (int i = budget; i < n; i++)
        {
            Assert.True(h.Mixer.Live.Contains(CarAt(i)), $"car {i}, now among the nearest, should have a live engine");
            Assert.False(h.Mixer.Live.Contains(h.DistantVoice(CarAt(i))), $"car {i} kept its borrowed voice as well as its engine");
        }
        for (int i = 0; i < extra; i++)
        {
            Assert.False(h.Mixer.Live.Contains(CarAt(i)), $"car {i}, now the furthest, kept its live engine");
            Assert.True(h.Mixer.Live.Contains(h.DistantVoice(CarAt(i))), $"car {i}, now the furthest, should borrow");
        }
        int liveEngines = Enumerable.Range(0, n).Count(i => h.Mixer.Live.Contains(CarAt(i)));
        Assert.Equal(budget, liveEngines);
    }

    /// <summary>
    /// A car that wins a live voice starts behind whatever it is behind. With no worker answer yet its
    /// first frames went out as nothing in the way, at full level for a fifth of a second: each of the
    /// city's 359 engine starts in one session, unseen by [POP], which ignores a voice's first half second.
    /// </summary>
    [Fact]
    public void AnEngineStartsBehindTheWallItIsBehind()
    {
        var h = new ClientAudioHarness();
        h.StandAt(Vector3.Zero);
        // Brick, 60 m long and 10 m high, 10 m north of the listener; the car 40 m north.
        h.AddWall(9001, new Vector3(0f, 5f, -10f), new Vector3(60f, 10f, 0.35f));
        h.AddCar(NearCar, Preset, new Vector3(0f, 0f, -40f));
        Assert.True(h.TickUntil(() => h.Mixer.WasStarted(NearCar), 120), "the car never got a voice");

        var first = h.Mixer.Started.First(e => e.EntityId == NearCar);
        _o.WriteLine($"started with occlusion {first.Occlusion:F2}, bands {Db(first.EqLow):F1}/{Db(first.EqMid):F1}/{Db(first.EqHigh):F1} dB");
        Assert.True(Db(first.EqMid) < -15f, $"started at {Db(first.EqMid):F1} dB in the mid band behind a 10 m brick wall");
        Assert.True(first.Occlusion > 0.5f, $"started with occlusion {first.Occlusion:F2}");

        // Where the worker then puts it, so the start is not an answer of its own.
        Assert.True(h.TickUntil(() => h.Mixer.HasCarried(NearCar), 300), "the worker never answered");
        var worker = h.Mixer.LastCarried(NearCar);
        _o.WriteLine($"worker: occlusion {worker.Occlusion:F2}, bands {Db(worker.EqLow):F1}/{Db(worker.EqMid):F1}/{Db(worker.EqHigh):F1} dB");
        Assert.True(Db(first.EqMid) <= Db(worker.EqMid) + 6f,
            $"started {Db(first.EqMid) - Db(worker.EqMid):F1} dB above the worker's answer in the mid band");
    }

    private static float Db(float g) => 20f * MathF.Log10(MathF.Max(1e-5f, g));

    /// <summary>
    /// When the server says a car is gone every voice it had stops (engine and borrowed voice from
    /// ForgetEntity, a blowing horn on the next update) and none restarts: a voice keyed by a gone id
    /// plays for the rest of the session.
    /// </summary>
    [Fact]
    public void AForgottenCarLosesEveryVoiceItHad()
    {
        var h = Field();
        h.Honk(DistantNear);
        int borrowed = h.DistantVoice(DistantNear), horn = h.HornVoice(DistantNear);
        Assert.True(h.TickUntil(() => h.Mixer.Live.Contains(NearCar) && h.Mixer.Live.Contains(borrowed) && h.Mixer.Live.Contains(horn), 120));

        foreach (int id in h.World.RemoveEntities(new[] { NearCar, DistantNear })) h.Audio.ForgetEntity(id);
        int startedBefore = h.Mixer.Started.Count;
        // The mixer's own thread runs before the next audio update does.
        h.Facade.StepByHand();
        h.Facade.StepByHand();
        Assert.DoesNotContain(NearCar, h.Mixer.Live);
        Assert.DoesNotContain(borrowed, h.Mixer.Live);

        h.Tick(30);

        foreach (int v in new[] { NearCar, borrowed, horn })
        {
            Assert.Contains(v, h.Mixer.Stopped);
            Assert.DoesNotContain(v, h.Mixer.Live);
            Assert.DoesNotContain(h.Mixer.Started.Skip(startedBefore), e => e.EntityId == v);
        }
    }
}
