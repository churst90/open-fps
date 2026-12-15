using OpenFPS.Geometry;

namespace OpenFPS.Server.Core;

/// <summary>
/// One error boundary for each system on each map. A system that throws misses the rest of its own step that
/// tick and nothing else: the systems after it still run. Before, one boundary per map meant a system that threw
/// on every tick skipped every system after it, on every tick, and logged a stack every tick.
/// </summary>
public sealed class SystemFaults
{
    /// <summary>How often a system that keeps throwing is reported again, with how many times it threw.</summary>
    public static readonly TimeSpan RepeatEvery = TimeSpan.FromSeconds(10);

    private sealed class Fault
    {
        public int Since;
        public DateTime Reported;
        public string Last = "";
    }

    private readonly Dictionary<(string Map, string System), Fault> _faults = new();
    private readonly Action<Exception?, string> _log;
    private readonly Func<DateTime> _clock;

    /// <summary>How many faults have been reported since start, cheaply counted for the health line.</summary>
    public int FaultCount { get; private set; }

    /// <param name="log">Where the reports go: the first fault with its exception, the repeats with none.</param>
    public SystemFaults(Action<Exception?, string> log, Func<DateTime>? clock = null)
    {
        _log = log;
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    /// <summary>Runs one system's step on one map, timed under <paramref name="system"/> when profiling.</summary>
    public void Run(string mapId, string system, Action step)
    {
        using var _perf = PerfProbe.Measure(system);
        try { step(); }
        catch (Exception ex) { Report(mapId, system, ex); }
    }

    /// <summary>A system threw: said in full the first time, then counted and said once per <see cref="RepeatEvery"/>.</summary>
    public void Report(string mapId, string system, Exception ex)
    {
        FaultCount++;
        var now = _clock();
        if (!_faults.TryGetValue((mapId, system), out var f))
        {
            _faults[(mapId, system)] = new Fault { Reported = now, Last = ex.Message };
            _log(ex, $"{system} threw on map {mapId}; the systems after it still run.");
            return;
        }
        f.Since++;
        f.Last = ex.Message;
        if (now - f.Reported < RepeatEvery) return;
        _log(null, $"{system} threw {f.Since} more time(s) on map {mapId} in the last {(now - f.Reported).TotalSeconds:0} s; the last: {f.Last}");
        f.Since = 0;
        f.Reported = now;
    }
}
