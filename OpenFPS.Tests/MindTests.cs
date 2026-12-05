using System.Numerics;
using OpenFPS.Server.Systems;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The mind (docs/LIVING_WORLD.md section 4): traits fixed by the person's seed, states that decay,
/// memory that forgets small things and keeps serious ones, and drives chosen by state with hysteresis.
/// The host gives the time and what the person can do; nothing here reads a clock or environment.
/// </summary>
public class MindTests
{
    private static readonly Vector3 Here = new(10f, 0f, 20f);

    private static MindSituation Situation(bool canFlee = true, bool canHide = true, bool phone = false)
        => new(canFlee, canHide, phone, Here);

    private static Witnessed Shot(double when, Vector3? at = null)
        => new(WitnessKind.LoudSound, at ?? Here, -1, Certainty.Heard, 0.8f, 125f, Sudden: true, when);

    private static Mind Timid(int seed = 1) => new(new MindTraits(0.1f, 0.5f, 0.6f, 0.5f, 0.3f), seed);

    [Fact]
    public void TraitsAreTheSameEveryRunAndInRange()
    {
        var a = MindTraits.FromSeed(123456);
        var b = MindTraits.FromSeed(123456);
        Assert.Equal(a, b);
        foreach (float t in new[] { a.Courage, a.Temper, a.Honesty, a.Sociability, a.Attachment })
            Assert.InRange(t, 0.15f, 0.85f);
        Assert.NotEqual(a, MindTraits.FromSeed(123457));
    }

    [Fact]
    public void NothingPerceivedLeavesTheDayAlone()
    {
        var mind = new Mind(MindTraits.FromSeed(7), 7);
        for (double t = 0; t <= 120; t += 1)
            Assert.Equal(Drive.GoAboutTheDay, mind.Tick(t, Situation()));
        Assert.Empty(mind.Memory);
    }

    [Fact]
    public void AShotSendsTheTimidRunningAndTheBraveToLook()
    {
        var timid = Timid();
        timid.Perceive(Shot(0), 0);
        Assert.Equal(Drive.Flee, timid.Tick(0.1, Situation(phone: false)));

        var brave = new Mind(new MindTraits(0.85f, 0.5f, 0.6f, 0.5f, 0.3f), 2);
        brave.Perceive(Shot(0), 0);
        Assert.Equal(Drive.GoAboutTheDay, brave.Tick(0.1, Situation(phone: false)));
    }

    [Fact]
    public void TheFearFallsAndTheDayComesBack()
    {
        var mind = Timid();
        mind.Perceive(Shot(0), 0);
        Assert.Equal(Drive.Flee, mind.Tick(0.1, Situation()));
        for (double t = 1; t <= 600; t += 1) mind.Tick(t, Situation());
        Assert.True(mind.Fear < 0.05f, $"fear {mind.Fear}");
        Assert.Equal(Drive.GoAboutTheDay, mind.Drive);
    }

    [Fact]
    public void AThreatNearKeepsItFleeingUntilTheHostHasNoWayOut()
    {
        var mind = Timid();
        mind.Perceive(Shot(0), 0);
        Assert.Equal(Drive.Flee, mind.Tick(1, Situation(canFlee: true)));
        Assert.Equal(Drive.Hide, mind.Tick(1.1, Situation(canFlee: false, canHide: true)));
        Assert.Equal(Drive.CallForHelp, mind.Tick(1.2, Situation(canFlee: false, canHide: false, phone: true)));
        mind.MarkCalled(1.2);
        Assert.Equal(Drive.GoAboutTheDay, mind.Tick(1.3, Situation(canFlee: false, canHide: false, phone: true)));
    }

    [Fact]
    public void SmallThingsAreForgottenAndSeriousOnesAreNot()
    {
        var mind = Timid();
        mind.Perceive(new Witnessed(WitnessKind.LoudSound, Here, -1, Certainty.Heard, 0.2f, 95f, Sudden: false, 0), 0);
        mind.Tick(1, Situation());
        mind.Tick(Mind.MemorySeconds + 60, Situation());
        Assert.Empty(mind.Memory);

        mind.Perceive(Shot(Mind.MemorySeconds + 61), Mind.MemorySeconds + 61);
        mind.Tick(Mind.MemorySeconds + 61 + 100_000, Situation());
        Assert.Single(mind.Memory);
        Assert.True(mind.Memory[0].Serious);
    }

    [Fact]
    public void RunningSpendsStaminaAndWalkingBackGetsItBack()
    {
        var mind = Timid();
        mind.Perceive(Shot(0), 0);
        Assert.Equal(Drive.Flee, mind.Tick(0.1, Situation()));
        Assert.Equal(Mind.SprintMetresPerSecond, mind.MoveSpeed, 3);

        for (double t = 1; t <= 20; t += 1)
        {
            if (t % 10 == 0) mind.Perceive(Shot(t), t);
            mind.Tick(t, Situation());
        }
        Assert.True(mind.Fatigue > 0.5f, $"fatigue {mind.Fatigue}");
        Assert.Equal(Mind.RunMetresPerSecond, mind.MoveSpeed, 3);

        for (double t = 21; t <= 75; t += 1)
        {
            if (t % 10 == 0) mind.Perceive(Shot(t), t);
            mind.Tick(t, Situation());
        }
        Assert.True(mind.Fatigue > 0.9f, $"fatigue {mind.Fatigue}");
        Assert.Equal(Mind.WalkMetresPerSecond, mind.MoveSpeed, 3);

        // The day out of danger: no threat near, the mind stops fleeing and the stamina comes back.
        for (double t = 76; t <= 500; t += 1) mind.Tick(t, new MindSituation(true, true, false, Here + new Vector3(500f, 0f, 0f)));
        Assert.True(mind.Fatigue < 0.2f, $"fatigue {mind.Fatigue}");
    }
}

/// <summary>A call for help is kept as an event a later dispatch can read, and uses the walkers' own phone
/// lines when somebody is near enough to hear it. Nothing answers it yet.</summary>
public class HelpCallTests
{
    [Fact]
    public void ACallIsRecordedWithWhatWasPerceived()
    {
        var speech = new PedestrianSpeech(new Random(1));
        speech.RequestHelp("city", 42, "joel", new Vector3(3f, 0f, 4f), "a loud sound", 12.5);
        var call = Assert.Single(speech.HelpCalls);
        Assert.Equal(("city", 42, "joel", 12.5), (call.MapId, call.PersonId, call.Voice, call.When));
        Assert.Equal(new Vector3(3f, 0f, 4f), call.At);
        Assert.Equal("a loud sound", call.Report);
    }
}
