using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

namespace OpenFPS.Geometry;

/// <summary>
/// Named timers and counters any thread can write to, and a periodic report: how long a named thing takes
/// and how often. Off unless a host turns it on from <c>OPENFPS_PROFILE=1</c>, and then every entry point is
/// a bool test and a return, so the probes can stay in the hot paths.
/// </summary>
public static class PerfProbe
{
    /// <summary>On when a host has read <c>OPENFPS_PROFILE=1</c>. Settable so a test can drive the probe directly;
    /// the library reads no environment variable.</summary>
    public static bool Enabled { get; set; }

    private sealed class Entry
    {
        public long Count;
        public long TotalTicks;
        public long MaxTicks;
        public bool IsTimer;
    }

    private static readonly ConcurrentDictionary<string, Entry> _entries = new();
    private static long _lastReportStamp = Stopwatch.GetTimestamp();
    private static readonly double _msPerTick = 1000.0 / Stopwatch.Frequency;

    /// <summary>Adds to a plain counter: calls, sources, rays, snapshot builds — anything that is a number
    /// per reporting window rather than a duration.</summary>
    public static void Count(string name, long amount = 1)
    {
        if (!Enabled) return;
        var e = _entries.GetOrAdd(name, static _ => new Entry());
        Interlocked.Add(ref e.Count, amount);
    }

    /// <summary>
    /// Times the enclosing block: <c>using (PerfProbe.Measure("audio.update")) { ... }</c>.
    /// The returned scope is inert when profiling is off, so the using-block costs nothing.
    /// </summary>
    public static Scope Measure(string name) => Enabled ? new Scope(name, Stopwatch.GetTimestamp()) : default;

    /// <summary>Records one duration that the caller timed itself, in <see cref="Stopwatch"/> ticks.</summary>
    public static void Record(string name, long elapsedTicks)
    {
        if (!Enabled) return;
        var e = _entries.GetOrAdd(name, static _ => new Entry());
        e.IsTimer = true;
        Interlocked.Increment(ref e.Count);
        Interlocked.Add(ref e.TotalTicks, elapsedTicks);

        long max = Interlocked.Read(ref e.MaxTicks);
        while (elapsedTicks > max)
        {
            long seen = Interlocked.CompareExchange(ref e.MaxTicks, elapsedTicks, max);
            if (seen == max) break;
            max = seen;
        }
    }

    /// <summary>The scope returned by <see cref="Measure"/>. A default instance does nothing.</summary>
    public readonly struct Scope : IDisposable
    {
        private readonly string? _name;
        private readonly long _start;

        internal Scope(string name, long start)
        {
            _name = name;
            _start = start;
        }

        public void Dispose()
        {
            if (_name is null) return;
            Record(_name, Stopwatch.GetTimestamp() - _start);
        }
    }

    /// <summary>
    /// Everything collected since the last report, and the counters reset: an average over a whole session
    /// hides the frame that hitched. Empty when nothing was recorded.
    /// </summary>
    public static List<string> Drain()
    {
        var lines = new List<string>();
        foreach (var name in SortedNames())
        {
            if (!_entries.TryGetValue(name, out var e)) continue;

            long count = Interlocked.Exchange(ref e.Count, 0);
            long total = Interlocked.Exchange(ref e.TotalTicks, 0);
            long max = Interlocked.Exchange(ref e.MaxTicks, 0);
            if (count == 0) continue;

            if (e.IsTimer)
            {
                double avgMs = total * _msPerTick / count;
                double maxMs = max * _msPerTick;
                lines.Add($"{name,-34} n={count,-7} avg={avgMs,7:F3}ms max={maxMs,7:F3}ms");
            }
            else
            {
                lines.Add($"{name,-34} n={count}");
            }
        }
        return lines;
    }

    private static List<string> SortedNames()
    {
        var names = new List<string>(_entries.Keys);
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    /// <summary>
    /// Emits a report through <paramref name="sink"/> at most once per <paramref name="interval"/>.
    /// Safe (and cheap) to call every frame; does nothing when profiling is off.
    /// </summary>
    public static void ReportIfDue(TimeSpan interval, Action<string> sink)
    {
        if (!Enabled) return;

        long now = Stopwatch.GetTimestamp();
        long last = Interlocked.Read(ref _lastReportStamp);
        if ((now - last) * _msPerTick < interval.TotalMilliseconds) return;
        if (Interlocked.CompareExchange(ref _lastReportStamp, now, last) != last) return;

        var lines = Drain();
        if (lines.Count == 0) return;

        var sb = new StringBuilder();
        sb.Append("[perf] ").Append(lines.Count).Append(" counters over the last ")
          .Append(interval.TotalSeconds.ToString("F0")).AppendLine("s:");
        foreach (var line in lines) sb.Append("[perf]   ").AppendLine(line);
        sb.Append("[perf]   ").AppendLine(Memory());
        sink(sb.ToString().TrimEnd());
    }

    private static int _gen0, _gen1, _gen2;
    private static TimeSpan _paused;

    /// <summary>
    /// Where the process's memory is, and what the collector did since the last call: the managed heap against
    /// the whole resident set, so a process's size can be put down to objects or to native buffers and mapped files.
    /// </summary>
    public static string Memory()
    {
        var info = GC.GetGCMemoryInfo();
        int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
        var paused = GC.GetTotalPauseDuration();
        string line = $"memory: resident {System.Environment.WorkingSet / 1048576} MB, managed heap {info.HeapSizeBytes / 1048576} MB "
                    + $"({info.TotalCommittedBytes / 1048576} MB committed, {info.FragmentedBytes / 1048576} MB of it free gaps); "
                    + $"collections {g0 - _gen0}/{g1 - _gen1}/{g2 - _gen2} (gen0/1/2), {(paused - _paused).TotalMilliseconds:F0} ms paused; "
                    + $"{GC.GetTotalAllocatedBytes() / 1048576} MB allocated since start";
        _gen0 = g0; _gen1 = g1; _gen2 = g2; _paused = paused;
        return line;
    }

    /// <summary>Forgets everything measured so far. For tests.</summary>
    public static void Reset()
    {
        _entries.Clear();
        Interlocked.Exchange(ref _lastReportStamp, Stopwatch.GetTimestamp());
    }
}
