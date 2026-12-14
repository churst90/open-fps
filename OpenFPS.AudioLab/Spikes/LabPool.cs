using OpenFPS.Native.Platform;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// The work pool as the game starts it, for the spikes that measure the game's threads. OPENFPS_POOL_FLOOR, a whole
/// number, sets the floor for a run (the default is Cody's, half the workers); at exit the pool says how many jobs
/// of each class it ran and how many ended after their deadline, which the lab's own tables do not carry.
/// </summary>
internal static class LabPool
{
    public static WorkPool Start()
    {
        int? floor = int.TryParse(System.Environment.GetEnvironmentVariable("OPENFPS_POOL_FLOOR"), out int f) ? f : null;
        var pool = WorkPool.Start(WorkPool.DefaultCores(), new WorkPoolOptions { Floor = floor });
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            var parts = new List<string>();
            foreach (JobClass c in Enum.GetValues<JobClass>())
                parts.Add($"{c} {pool.Completed(c)} done, {pool.Late(c)} late, {pool.Dropped(c)} dropped");
            Console.WriteLine($"work pool at exit: {pool.Cores} workers, floor {pool.Floor}; " + string.Join("; ", parts) + $"; failed {pool.Failed}");
        };
        return pool;
    }
}
