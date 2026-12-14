using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// The CPU each of this process's threads has used, read from /proc/self/task, grouped by thread name with the
/// numbers taken off (so the render pool's workers are one row): where a run's cores go, not just how many.
/// Linux only; elsewhere every reading is empty.
/// </summary>
public static class ThreadCpu
{
    private static readonly double TicksPerSecond = 100.0; // USER_HZ, 100 on every Linux the game runs on

    /// <summary>CPU seconds by thread group, user and system together, since each thread started.</summary>
    public static Dictionary<string, double> Read()
    {
        var by = new Dictionary<string, double>(StringComparer.Ordinal);
        if (!Directory.Exists("/proc/self/task")) return by;
        foreach (var task in Directory.EnumerateDirectories("/proc/self/task"))
        {
            string stat;
            try { stat = File.ReadAllText(Path.Combine(task, "stat")); }
            catch (IOException) { continue; }
            // The name is in brackets and may hold spaces; the fields after it are space-separated.
            int open = stat.IndexOf('('), close = stat.LastIndexOf(')');
            if (open < 0 || close < open) continue;
            string name = Regex.Replace(stat[(open + 1)..close], @"[\d#]+", "").Trim();
            if (name.Length == 0) name = "(unnamed)";
            var fields = stat[(close + 2)..].Split(' ');
            // utime and stime are the 14th and 15th fields, the 12th and 13th after the name.
            double seconds = (double.Parse(fields[11], CultureInfo.InvariantCulture)
                            + double.Parse(fields[12], CultureInfo.InvariantCulture)) / TicksPerSecond;
            by[name] = by.GetValueOrDefault(name) + seconds;
        }
        return by;
    }

    /// <summary>The threads alive now by group name, and their total.</summary>
    public static (int Total, string ByName) Alive()
    {
        var by = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!Directory.Exists("/proc/self/task")) return (0, "");
        foreach (var task in Directory.EnumerateDirectories("/proc/self/task"))
        {
            string stat;
            try { stat = File.ReadAllText(Path.Combine(task, "stat")); }
            catch (IOException) { continue; }
            int open = stat.IndexOf('('), close = stat.LastIndexOf(')');
            if (open < 0 || close < open) continue;
            string name = Regex.Replace(stat[(open + 1)..close], @"[\d#]+", "").Trim();
            by[name] = by.GetValueOrDefault(name) + 1;
        }
        return (by.Values.Sum(), string.Join(", ", by.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value}")));
    }

    /// <summary>A table of the cores each group used between two readings over <paramref name="seconds"/> of wall
    /// time, the busiest first, with the process's total.</summary>
    public static string Between(Dictionary<string, double> before, Dictionary<string, double> after, double seconds)
    {
        var rows = after.Select(kv => (Name: kv.Key, Used: kv.Value - before.GetValueOrDefault(kv.Key)))
                        .Where(r => r.Used > 0.005).OrderByDescending(r => r.Used).ToList();
        var sb = new StringBuilder();
        sb.AppendLine($"threads over {seconds:F1} s (cores = CPU seconds a second):");
        foreach (var (name, used) in rows) sb.AppendLine($"  {name,-24} {used / seconds,6:F3} cores");
        sb.AppendLine($"  {"all",-24} {rows.Sum(r => r.Used) / seconds,6:F3} cores");
        return sb.ToString();
    }
}
