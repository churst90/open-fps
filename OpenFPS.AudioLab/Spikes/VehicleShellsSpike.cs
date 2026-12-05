using System.Diagnostics;
using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Models;
using OpenFPS.Native.SteamAudio;
using OpenFPS.Materials;
using OpenFPS.Acoustics;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// What 40 moving vehicle shells cost in the acoustic scene, on a real map's boxes (docs/PHYSICS_BOUNDARY.md 18.15):
/// the commit of the vehicles' moves each step, and one run of the direct stage with and without them.
///
///   --vehicle-shells [map=city] [vehicles=40] [sources=48] [steps=200]
/// </summary>
public static class VehicleShellsSpike
{
    public static int Run(string[] args)
    {
        string Arg(string name, string fallback) => args.FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..] ?? fallback;
        string mapId = Arg("map", "city");
        int count = int.Parse(Arg("vehicles", "40")), sourceCount = int.Parse(Arg("sources", "48")), steps = int.Parse(Arg("steps", "200"));
        AcousticRegistry.Initialize();
        MachineRegistry.EnsureLoaded(Path.Combine(AppContext.BaseDirectory, "machines"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs")));
        maps.Initialize();
        if (!maps.TryGetMap(mapId, out var ecs, out var size, out _, out _)) { Console.WriteLine($"FAIL: no map {mapId}"); return 1; }
        var world = new WorldSnapshot();
        foreach (var def in EntityDefinitionFactory.StaticDefinitions(ecs))
            world.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
        var boxes = AcousticBoxes.FromWorld(world);
        var spawn = maps.GetSpawnPoint(mapId).Position;
        Console.WriteLine($"  {mapId}: {world.Entities.Count} entities, {boxes.Count} boxes, spawn {spawn}");

        var cs = Phonon.DefaultContextSettings();
        Phonon.iplContextCreate(ref cs, out IntPtr ctx);
        if (!SteamAudioScene.UseEmbree(ctx)) { Console.WriteLine("FAIL: Embree did not start"); return 1; }
        var set = new TileSceneSet(ctx, 64f, withVehicles: true);
        set.Update(boxes);
        set.Assemble();
        if (set.Direct == null) { Console.WriteLine("FAIL: no direct scene"); return 1; }

        var kinds = new[] { "school_bus", "diesel_truck", "boxer4", "step_van", "v10" };
        var rng = new Random(5);
        var start = new Vector3[count]; var heading = new float[count];
        for (int i = 0; i < count; i++)
        {
            float a = (float)(rng.NextDouble() * Math.PI * 2), r = 5f + (float)rng.NextDouble() * 110f;
            start[i] = spawn + new Vector3(MathF.Cos(a) * r, 0f, MathF.Sin(a) * r);
            heading[i] = (float)(rng.NextDouble() * Math.PI * 2);
        }
        TileSceneSet.VehiclePose[] Poses(int step) => Enumerable.Range(0, count).Select(i =>
        {
            var d = new Vector3(MathF.Sin(heading[i]), 0, MathF.Cos(heading[i]));
            return new TileSceneSet.VehiclePose(i + 1, kinds[i % kinds.Length], MachineRegistry.Shell(kinds[i % kinds.Length]),
                start[i] + d * (step * 0.5f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading[i]));
        }).ToArray();

        var listener = spawn + new Vector3(0, 1.7f, 0);
        var at = Enumerable.Range(0, sourceCount).Select(_ =>
        {
            float a = (float)(rng.NextDouble() * Math.PI * 2), r = 3f + (float)rng.NextDouble() * 100f;
            return listener + new Vector3(MathF.Cos(a) * r, (float)rng.NextDouble() * 2f - 0.5f, MathF.Sin(a) * r);
        }).ToArray();

        using var sim = new SteamAudioSimulator(ctx, sourceCount);
        sim.SetScene(set.Assemble().Full);
        var src = at.Select(_ => sim.AcquireSource()).ToArray();
        double RunOnce()
        {
            sim.SetListener(listener);
            for (int i = 0; i < at.Length; i++) sim.SetSourceInputs(src[i], at[i], 0.3f);
            var t = Stopwatch.StartNew(); sim.Run(); return t.Elapsed.TotalMilliseconds;
        }
        static (double Mean, double Worst) Stats(List<double> v) => (v.Average(), v.Max());

        // Without vehicles: the full scene.
        sim.SetScene(set.Assemble().Full);
        RunOnce();
        var plain = new List<double>(); for (int i = 0; i < steps; i++) plain.Add(RunOnce());
        var withoutResults = src.Select(sim.GetResult).ToArray();

        // With: the direct scene, vehicles moved and committed before each run.
        sim.SetScene(set.Direct!);
        var syncs = new List<double>(); var runs = new List<double>();
        set.SyncVehicles(Poses(0));
        RunOnce();
        for (int s = 1; s <= steps; s++)
        {
            set.SyncVehicles(Poses(s));
            syncs.Add(set.LastSyncMs);
            runs.Add(RunOnce());
        }
        var withResults = src.Select(sim.GetResult).ToArray();
        int blocked = 0;
        for (int i = 0; i < src.Length; i++) if (withResults[i].Visibility < withoutResults[i].Visibility - 0.3f) blocked++;
        var p = Stats(plain); var sy = Stats(syncs); var ru = Stats(runs);
        Console.WriteLine($"  {count} vehicles, {sourceCount} sources, {steps} steps");
        Console.WriteLine($"  run without vehicles: mean {p.Mean:F2} ms, worst {p.Worst:F2} ms");
        Console.WriteLine($"  move and commit {count} vehicles: mean {sy.Mean:F2} ms, worst {sy.Worst:F2} ms");
        Console.WriteLine($"  run with vehicles: mean {ru.Mean:F2} ms, worst {ru.Worst:F2} ms; {blocked} of {sourceCount} sources lose more than 0.3 visibility to a vehicle");
        set.Dispose();
        return 0;
    }
}
