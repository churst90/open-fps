using System.Diagnostics;

namespace OpenFPS.Client.Core.Session;

/// <summary>
/// The game loop's pace: each iteration's deadline is one period on from the last, so the loop neither spins a
/// core while it waits nor drifts slower than the rate the sounds and input need. Both heads share this.
///
/// <para>The period is 5 ms (200 Hz). Placement is capped at 60 Hz and the fixed step is 30 Hz, so the rate is
/// set by the socket and by how fresh the snapshot is when a sound is placed: 200 Hz is what the old 5 ms
/// sleep reached (161 to 183 Hz after its own 0.9 ms of lateness) and does not drift under it. A wait is a
/// timed sleep, never a poll of the clock, and an iteration late by more than a period starts the next period
/// from now rather than running the missed ones back to back.</para>
/// </summary>
public sealed class GameLoopPacer
{
    /// <summary>The iterations a second the loop keeps: the old 5 ms sleep's rate, to a deadline.</summary>
    public const double DefaultHz = 200.0;

    private readonly long _period;
    private long _due;

    public GameLoopPacer(double hz = DefaultHz)
    {
        if (!(hz > 0)) throw new ArgumentOutOfRangeException(nameof(hz), "the loop's rate must be positive");
        _period = Math.Max(1, (long)Math.Round(Stopwatch.Frequency / hz));
        _due = Stopwatch.GetTimestamp() + _period;
    }

    /// <summary>Waits out the rest of this iteration's period; a late iteration starts the next period from now.</summary>
    public void Wait()
    {
        long now = Stopwatch.GetTimestamp();
        long left = _due - now;
        if (left > 0)
        {
            // Whole milliseconds, rounded up: a timed sleep of at least the rest of the period, and no spin.
            int ms = (int)Math.Ceiling(left * 1000.0 / Stopwatch.Frequency);
            if (ms > 0) Thread.Sleep(ms);
            now = Stopwatch.GetTimestamp();
        }
        _due += _period;
        if (now - _due >= _period) _due = now + _period;
    }
}
