using OpenFPS.Server.Core;

namespace OpenFPS.Tests;

/// <summary>
/// Maps nobody is on are not stepped, and a system that throws misses only its own step (docs/SERVER_PLAN.md,
/// batch 2).
/// </summary>
public class MapSleepTests
{
    [Fact]
    public void AMapIsSteppedAtStartThenSleepsUntilSomebodyArrives()
    {
        var sleep = new MapSleep();
        Assert.True(sleep.Step("albany_or", occupied: false, now: 0));
        // Its first seconds, whoever is on it: the places to pull in beside a door are found two seconds in.
        Assert.True(sleep.Step("albany_or", occupied: false, now: 2.5));
        Assert.False(sleep.Step("albany_or", occupied: false, now: MapSleep.SettleSeconds));
        Assert.True(sleep.IsAsleep("albany_or"));
        Assert.True(sleep.Step("albany_or", occupied: true, now: 600));
        Assert.False(sleep.IsAsleep("albany_or"));
    }

    [Fact]
    public void AMapsClockStopsWhileItSleeps()
    {
        var sleep = new MapSleep();
        sleep.Step("city", occupied: true, now: 100);
        Assert.Equal(100, sleep.Now("city", 100));
        sleep.Step("city", occupied: false, now: 110);
        Assert.Equal(110, sleep.Now("city", 110));
        // An hour in the dark: the timers its people keep are where they were.
        Assert.Equal(110, sleep.Now("city", 3710));
        Assert.Equal(3600, sleep.AsleepFor("city", 3710));
        sleep.Step("city", occupied: true, now: 3710);
        Assert.Equal(110, sleep.Now("city", 3710));
        Assert.Equal(120, sleep.Now("city", 3720));
        Assert.Equal(0, sleep.AsleepFor("city", 3720));
    }

    [Fact]
    public void ASleepingMapsWeatherIsTakenASecondAtATime()
    {
        var sleep = new MapSleep();
        sleep.Step("city", occupied: false, now: 0);
        sleep.Step("city", occupied: false, now: MapSleep.SettleSeconds);
        float taken = 0f;
        int steps = 0;
        for (int i = 0; i < 90; i++)
        {
            float owed = sleep.Weather("city", 1f / 30f);
            if (owed > 0f) { taken += owed; steps++; }
        }
        Assert.Equal(3, steps);
        Assert.Equal(3f, taken, 3);
    }

    [Fact]
    public void AMapNamedInAnyCaseIsTheSameMap()
    {
        var sleep = new MapSleep();
        sleep.Step("City", occupied: false, now: 0);
        Assert.False(sleep.Step("city", occupied: false, now: MapSleep.SettleSeconds));
    }

    [Fact]
    public void ASystemThatThrowsLetsTheNextOneRun()
    {
        var said = new List<(Exception? Ex, string Text)>();
        var faults = new SystemFaults((ex, text) => said.Add((ex, text)));
        bool after = false;
        faults.Run("city", "server.map.doors", () => throw new InvalidOperationException("stuck"));
        faults.Run("city", "server.map.parents", () => after = true);
        Assert.True(after);
        Assert.Single(said);
        Assert.IsType<InvalidOperationException>(said[0].Ex);
        Assert.Contains("server.map.doors", said[0].Text);
        Assert.Contains("city", said[0].Text);
    }

    [Fact]
    public void ASystemThatKeepsThrowingIsCountedNotLoggedEveryTick()
    {
        var said = new List<(Exception? Ex, string Text)>();
        var now = new DateTime(2026, 12, 14, 22, 0, 0, DateTimeKind.Utc);
        var faults = new SystemFaults((ex, text) => said.Add((ex, text)), () => now);
        // A fault every tenth of a second for 25 s.
        for (int i = 0; i < 250; i++)
        {
            faults.Run("city", "server.map.traffic", () => throw new InvalidOperationException("lane " + i));
            now += TimeSpan.FromMilliseconds(100);
        }
        // The first with its stack, then one line every ten seconds: 25 s of faults is three lines.
        Assert.Equal(3, said.Count);
        Assert.NotNull(said[0].Ex);
        Assert.Null(said[1].Ex);
        Assert.Contains("100 more time(s)", said[1].Text);
        Assert.Contains("lane", said[1].Text);
    }

    [Fact]
    public void TheSameSystemOnAnotherMapIsItsOwnFault()
    {
        var said = new List<(Exception? Ex, string Text)>();
        var faults = new SystemFaults((ex, text) => said.Add((ex, text)));
        faults.Run("city", "server.map.rail", () => throw new InvalidOperationException());
        faults.Run("speedway", "server.map.rail", () => throw new InvalidOperationException());
        Assert.Equal(2, said.Count);
        Assert.All(said, s => Assert.NotNull(s.Ex));
    }
}
