using System.Diagnostics;
using OpenFPS.Audio.Core;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Hearing;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --prerender-carts out=DIR [threads=N] [only=WORD] [hear=DIR]: every take of every cart key the game can ask for
/// (CartTakes.GameKeys), as CartRenderCache files for this build; keys already in DIR are kept. Each take is one
/// single-threaded solver, so they run side by side, one per core but one (threads=). publish-windows.sh ships the folder
/// as ASSETS/rendercache/cart-HASH-vN, and run-gtk-client.sh makes it once in the player's own cache.
/// "only=" keeps the keys whose text contains the word. "hear=DIR" also writes what the game plays: each family's takes
/// crossed into one loop (CartTakes.Loop) at game level, as the contact lab's files are, named by build, floor, load and
/// pace, so a family can be heard as it will be, seams and all.
/// </summary>
public static class PrerenderCartsSpike
{
    public static int Run(string[] args)
    {
        string? outDir = Arg(args, "out=");
        if (string.IsNullOrWhiteSpace(outDir)) { Console.Error.WriteLine("--prerender-carts needs out=DIR"); return 2; }
        int threads = Math.Max(1, System.Environment.ProcessorCount - 1);
        if (Arg(args, "threads=") is { } t && int.TryParse(t, out int n)) threads = Math.Max(1, n);
        string? only = Arg(args, "only=");
        string? hearDir = Arg(args, "hear=");
        OpenFPS.Materials.AcousticRegistry.Initialize();
        Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();

        var cache = new CartRenderCache(outDir, outDir);
        var keys = CartTakes.GameKeys().Where(k => only == null || k.Contains(only, StringComparison.Ordinal)).ToList();
        int done = 0, failed = 0, rendered = 0;
        var clock = Stopwatch.StartNew();
        var seconds = new System.Collections.Concurrent.ConcurrentDictionary<string, double>();
        Console.WriteLine($"Cart model {CartRenderCache.Name}: {keys.Count} takes into {outDir}, {threads} at a time.");
        Parallel.ForEach(keys, new ParallelOptions { MaxDegreeOfParallelism = threads }, key =>
        {
            try
            {
                if (cache.TryLoad(key, out var kept) && kept.Pcm.Length > 0) { /* already there */ }
                else
                {
                    var one = Stopwatch.StartNew();
                    var take = CartTakes.Render(key);
                    seconds[key] = one.Elapsed.TotalSeconds;
                    Interlocked.Increment(ref rendered);
                    if (take.Pcm.Length <= 16 || take.Pcm.Any(v => !float.IsFinite(v)) || take.FullScaleDb <= 0f)
                    {
                        Interlocked.Increment(ref failed);
                        Console.Error.WriteLine($"!! {key}: silent, empty or not finite");
                    }
                    else cache.Store(key, take);
                }
            }
            catch (Exception ex) { Interlocked.Increment(ref failed); Console.Error.WriteLine($"!! {key}: {ex.Message}"); }
            int d = Interlocked.Increment(ref done);
            Console.WriteLine($"  {d}/{keys.Count} after {clock.Elapsed.TotalSeconds:F0} s: {key}");
        });
        long bytes = Directory.Exists(outDir) ? Directory.EnumerateFiles(outDir, "*.pcm").Sum(f => new FileInfo(f).Length) : 0;
        Console.WriteLine($"Done: {keys.Count - failed} kept ({rendered} rendered now, {seconds.Values.DefaultIfEmpty(0).Average():F0} s of a core each on average), " +
                          $"{failed} failed, {bytes / 1048576.0:F1} MB, {clock.Elapsed.TotalSeconds:F0} s.");

        if (hearDir != null && failed == 0) failed += Hear(hearDir, cache, only);
        return failed == 0 ? 0 : 1;
    }

    /// <summary>Each family's loop at game level: the takes as the cache holds them, crossed into one (CartTakes.Loop),
    /// placed by the loudest second's level as the game's voice is (HearingSettings.Place).</summary>
    private static int Hear(string dir, CartRenderCache cache, string? only)
    {
        Directory.CreateDirectory(dir);
        var hearing = HearingSettings.FromEnvironment();
        int bad = 0;
        foreach (string build in CartTakes.GameBuilds)
        foreach (string floor in CartTakes.GameFloors)
        foreach (string load in CartTakes.LoadsOf(build))
        foreach (string pace in CartTakes.Paces)
        {
            string family = CartTakes.FamilyKey(build, floor, load, pace);
            if (only != null && !family.Contains(only, StringComparison.Ordinal)) continue;
            var takes = new List<CartTakes.Take>();
            for (int i = 0; i < CartTakes.Takes; i++)
                if (cache.TryLoad(CartTakes.Key(build, floor, load, pace, i), out var take)) takes.Add(take);
            if (takes.Count != CartTakes.Takes) { Console.Error.WriteLine($"!! {family}: {takes.Count} takes kept"); bad++; continue; }
            var loop = CartTakes.Loop(takes);
            float gain = hearing.Place(loop.DeclaredDb).Gain;
            var pcm = loop.Pcm.Select(v => v * gain).ToArray();
            bad += DropsSpike.Write(dir, $"{build}-{floor}-{load}-{pace}-loop.wav", pcm, new List<(float, float, float)>());
            Console.WriteLine($"      loop {loop.Pcm.Length / (float)CartTakes.Rate:F1} s, {loop.DeclaredDb:F1} dB at a metre");
        }
        return bad;
    }

    private static string? Arg(string[] args, string name)
        => args.FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
}
