using System.Diagnostics;
using OpenFPS.Client.Core.Session;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>The game loop's pace: a deadline a period on from the last, not a sleep of a fixed millisecond count.</summary>
public class GameLoopPacerTests
{
    [Fact]
    public void Wait_keeps_the_loop_to_its_rate_without_drifting_under_it()
    {
        // 50 Hz is 20 ms: three waits are about 60 ms, and never less by a whole period.
        var pacer = new GameLoopPacer(50.0);
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < 3; i++) pacer.Wait();
        double ms = clock.Elapsed.TotalMilliseconds;
        Assert.InRange(ms, 45.0, 3000.0);
    }

    [Fact]
    public void An_iteration_late_by_more_than_a_period_does_not_run_the_missed_ones_back_to_back()
    {
        var pacer = new GameLoopPacer(1000.0); // a period of 1 ms
        Thread.Sleep(30);
        var clock = Stopwatch.StartNew();
        pacer.Wait();              // late: the schedule starts again from now, so this does not sleep
        Assert.InRange(clock.Elapsed.TotalMilliseconds, 0.0, 500.0);
        clock.Restart();
        pacer.Wait();              // and the next iteration is a whole period again
        Assert.InRange(clock.Elapsed.TotalMilliseconds, 0.5, 500.0);
    }
}
