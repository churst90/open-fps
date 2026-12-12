using System.Globalization;
using System.Text;

namespace OpenFPS.Native.Platform;

/// <summary>
/// The process's threads' time on a core and time waiting for one, between two readings, from the kernel's schedstat:
/// whether a thread with a deadline is slow in itself or kept off the cores by the rest of the process. Linux only.
/// </summary>
/// <remarks>
/// Made for the game's frame rate, 2026-12-11: the render thread's own work took ten times as long in the game as in
/// the camera instrument drawing the same scene, and nothing drawn explained it. Reading every thread's files takes a
/// few milliseconds, so it belongs on a thread with no deadline, every few seconds.
/// </remarks>
public sealed class ThreadCensus
{
    private readonly record struct Reading(string Name, long RunNs, long WaitNs, int Nice, int Policy);

    private readonly object _lock = new();
    private Dictionary<int, Reading>? _last;
    private long _lastAt;

    /// <summary>
    /// Since the last call: how many cores the process kept busy, each group of <paramref name="watched"/> threads'
    /// cores on and cores waiting, and the busiest groups. Threads are grouped by name without its trailing digits.
    /// Empty off Linux, on the first call, or when the kernel keeps no schedstat.
    /// </summary>
    public string Since(int busiest, params string[] watched)
    {
        if (!OperatingSystem.IsLinux()) return "";
        lock (_lock)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            var readings = Read();
            var last = _last;
            double wall = System.Diagnostics.Stopwatch.GetElapsedTime(_lastAt, now).TotalSeconds * 1e9;
            _last = readings; _lastAt = now;
            if (last == null || readings.Count == 0 || wall <= 0) return "";

            var groups = new Dictionary<string, (int Count, long Run, long Wait, int Nice, int Policy)>();
            foreach (var (tid, r) in readings)
            {
                last.TryGetValue(tid, out var before);
                long run = r.RunNs - (before.Name == null ? 0 : before.RunNs);
                long wait = r.WaitNs - (before.Name == null ? 0 : before.WaitNs);
                string name = r.Name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
                groups.TryGetValue(name, out var g);
                groups[name] = (g.Count + 1, g.Run + run, g.Wait + wait, r.Nice, r.Policy);
            }
            var s = new StringBuilder();
            s.Append(CultureInfo.InvariantCulture, $"{groups.Values.Sum(g => g.Run) / wall:F1} cores busy; ");
            foreach (string w in watched)
                if (groups.TryGetValue(w, out var g)) s.Append(CultureInfo.InvariantCulture, $"{Describe(w, g)}, ");
            s.Append("busiest: ");
            s.AppendJoin(", ", groups.OrderByDescending(kv => kv.Value.Run).Take(busiest).Select(kv => Describe(kv.Key, kv.Value)));
            return s.ToString();

            string Describe(string name, (int Count, long Run, long Wait, int Nice, int Policy) g)
                => FormattableString.Invariant($"{name}{(g.Count > 1 ? $" ({g.Count})" : "")} on {g.Run / wall:F2} waiting {g.Wait / wall:F2}")
                   + (g.Policy != 0 ? " real time" : g.Nice != 0 ? $" nice {g.Nice}" : "");
        }
    }

    // Each thread's name, nanoseconds on a core and waiting on a run queue, nice and policy. A thread that ends between
    // its files is left out.
    private static Dictionary<int, Reading> Read()
    {
        var all = new Dictionary<int, Reading>();
        string[] tasks;
        try { tasks = Directory.GetDirectories("/proc/self/task"); }
        catch (IOException) { return all; }
        foreach (string task in tasks)
        {
            try
            {
                if (!int.TryParse(Path.GetFileName(task), out int tid)) continue;
                var sched = File.ReadAllText(Path.Combine(task, "schedstat")).Split(' ');
                string stat = File.ReadAllText(Path.Combine(task, "stat"));
                int close = stat.LastIndexOf(')');
                int open = stat.IndexOf('(');
                // Fields after the name start at the third: nice is the 19th, policy the 41st.
                var fields = stat[(close + 2)..].Split(' ');
                all[tid] = new Reading(stat[(open + 1)..close], long.Parse(sched[0], CultureInfo.InvariantCulture),
                                       long.Parse(sched[1], CultureInfo.InvariantCulture),
                                       int.Parse(fields[16], CultureInfo.InvariantCulture), int.Parse(fields[38], CultureInfo.InvariantCulture));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or IndexOutOfRangeException) { }
        }
        return all;
    }
}
