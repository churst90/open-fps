using System.Globalization;
using System.Numerics;
using OpenFPS.Materials;
using OpenFPS.Sound.Core;
using OpenFPS.Acoustics;
using OpenFPS.Audio.SteamAudio;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --room-echoes [map=city] ear=x,y,z src=x,y,z [level=dB]: the placed reflections a one-off sound gets in the
/// game (WorldAudioPlayer.QueueRoomEchoes) over the real map, each with the box it came off. Written
/// when a clap in Marlow flat 01F placed its echoes in coincident pairs (two at 5.8 m, two at 4.9 m,
/// two at 2.4 m, 2026-09-29): the same wall twice is a coherent copy, a comb, and twice the energy.
/// </summary>
public static class RoomEchoesSpike
{
    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        string mapId = args.FirstOrDefault(a => a.StartsWith("map="))?[4..] ?? "city";
        Vector3 P(string s) { var f = s.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); return new Vector3(f[0], f[1], f[2]); }
        var ear = P(args.First(a => a.StartsWith("ear="))[4..]);
        var src = P(args.First(a => a.StartsWith("src="))[4..]);
        string root = OpenFPS.AudioLab.LabPaths.Server() + System.IO.Path.DirectorySeparatorChar;
        var (world, _) = SirenRouteSpike.Load(root + "maps/" + mapId + ".json", root + "prefabs", "none", 0f);
        var boxes = AcousticBoxes.FromWorld(world);
        var solids = boxes.Select(b => new EarlyReflections.Solid(b.Center, b.Size, b.Rotation, b.Material)).ToList();
        Console.WriteLine($"  {solids.Count} solids; ear ({ear.X:F2}, {ear.Y:F2}, {ear.Z:F2}), source ({src.X:F2}, {src.Y:F2}, {src.Z:F2}), direct {Vector3.Distance(ear, src):F2} m");
        var into = new List<EarlyReflections.Arrival>();
        EarlyReflections.Find(src, ear, solids, into, AudioPhysics.SpeedOfSound, maxOrder: EarlyReflections.MaxOrder, keep: 48);
        // What one search costs on the game thread, which is where every footstep runs it.
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) EarlyReflections.Find(src, ear, solids, into, AudioPhysics.SpeedOfSound, maxOrder: EarlyReflections.MaxOrder, keep: 48);
        Console.WriteLine($"  search: {sw.Elapsed.TotalMilliseconds / 20:F1} ms per sound over {solids.Count} solids (order {EarlyReflections.MaxOrder}, 200 m)");
        sw.Restart();
        for (int i = 0; i < 20; i++) EarlyReflections.Find(src, ear, solids, into, AudioPhysics.SpeedOfSound, maxOrder: EarlyReflections.MaxOrder, keep: 48, maxExtraPathMetres: 0.08f * AudioPhysics.SpeedOfSound);
        Console.WriteLine($"  search: {sw.Elapsed.TotalMilliseconds / 20:F2} ms per sound as the room echoes ask (80 ms window)");
        sw.Restart();
        for (int i = 0; i < 20; i++) EarlyReflections.Find(src, ear, solids, into, AudioPhysics.SpeedOfSound, maxOrder: 1, keep: 48);
        Console.WriteLine($"  search: {sw.Elapsed.TotalMilliseconds / 20:F1} ms per sound, first order only");
        // order=n[,m...] times one-off searches at chosen depths, as OneOffSounds asks them (separate events first, flutter for impulses).
        if (args.FirstOrDefault(a => a.StartsWith("order=")) is { } orders)
            foreach (string part in orders[6..].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                int order = int.Parse(part, CultureInfo.InvariantCulture);
                bool flutter = args.Contains("flutter");
                sw.Restart();
                for (int i = 0; i < 20; i++) EarlyReflections.Find(src, ear, solids, into, AudioPhysics.SpeedOfSound,
                    maxOrder: order, separateFirst: true, flutter: flutter, keep: 48);
                Console.WriteLine($"  search: {sw.Elapsed.TotalMilliseconds / 20:F1} ms per sound, order {order}{(flutter ? " with flutter" : "")} ({into.Count} arrivals)");
            }
        into.Sort((a, b) => a.ExtraDelaySeconds.CompareTo(b.ExtraDelaySeconds));
        float direct = MathF.Max(1f, Vector3.Distance(src, ear));
        foreach (var a in into)
        {
            float gain = Math.Clamp(a.GainMid * a.PathLength / direct, 0f, 1f);
            string box = "";
            if (a.Order == 1)
            {
                int si = a.SurfaceId / 6, face = a.SurfaceId % 6;
                if (si >= 0 && si < solids.Count)
                {
                    var s = solids[si];
                    box = $"box {si} face {face} {s.Material} at ({s.Center.X:F2}, {s.Center.Y:F2}, {s.Center.Z:F2}) size ({s.Size.X:F2}, {s.Size.Y:F2}, {s.Size.Z:F2})";
                }
            }
            Console.WriteLine($"  order {a.Order} {a.ExtraDelaySeconds * 1000,5:F1} ms  {20 * MathF.Log10(MathF.Max(1e-5f, gain)),6:F1} dB  "
                            + $"image ({a.ImagePosition.X:F1}, {a.ImagePosition.Y:F1}, {a.ImagePosition.Z:F1}) {Vector3.Distance(ear, a.ImagePosition),5:F1} m  "
                            + $"hit ({a.HitPoint.X:F2}, {a.HitPoint.Y:F2}, {a.HitPoint.Z:F2})  {box}");
        }
        if (args.FirstOrDefault(a => a.StartsWith("level=")) is { } lv)
            PrintPlan(src, ear, solids, float.Parse(lv[6..], CultureInfo.InvariantCulture));
        return 0;
    }

    /// <summary>The copies a one-off of <paramref name="levelDb"/> places at the ear, as the game plans them
    /// (QueueEarlyEchoes): arrival, what each copy and wash is placed with, per band against the direct sound.</summary>
    private static void PrintPlan(Vector3 src, Vector3 ear, List<EarlyReflections.Solid> solids, float levelDb)
    {
        var hearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();
        var mix = OpenFPS.Sound.Core.MixSettings.FromEnvironment();
        float c = AudioPhysics.SpeedOfSound, direct = Vector3.Distance(src, ear), reference = hearing.Place(levelDb).ReferenceDistance;
        var found = new List<EarlyReflections.Arrival>(); var plan = new List<RoomEcho>();
        EarlyReflections.Find(src, ear, solids, found, c, maxOrder: 2, keep: RoomEchoes.MaxEchoes * 2, maxExtraPathMetres: RoomEchoes.WindowSeconds * c);
        RoomEchoes.Plan(found, src, ear, direct, reference, mix.CopiesTrim, audible: true, plan);
        Console.WriteLine($"  plan for {levelDb:F0} dB: direct {direct:F2} m, reference distance {reference:F1} m, {plan.Count} placed ({found.Count} found), copies trim {mix.CopiesDb:F0} dB");
        double sum = 0;
        foreach (var e in plan.OrderBy(e => e.Arrival.ExtraDelaySeconds))
        {
            var a = e.Arrival;
            if (e.InVoice) { Console.WriteLine($"    order {a.Order} {a.ExtraDelaySeconds * 1000,5:F1} ms  in the voice (the floor under the source)"); continue; }
            float mirrorDb = 20 * MathF.Log10(MathF.Max(1e-6f, e.MirrorGain)), washDb = e.WashGain > 0 ? 20 * MathF.Log10(e.WashGain) : -999f;
            // The pressure at the ear against the direct sound: the placed gain over what the distance model does to path against direct.
            float heard = e.Returned * MathF.Max(direct, reference) / MathF.Max(a.PathLength, reference);
            sum += e.MirrorGain * e.MirrorGain + e.WashGain * e.WashGain;
            Console.WriteLine($"    order {a.Order} {a.ExtraDelaySeconds * 1000,5:F1} ms  path {a.PathLength,5:F1} m  surface keeps L/M/H {a.GainLow / a.GainMid,4:F2}/1/{a.GainHigh / a.GainMid,4:F2}  "
                            + $"placed copy {mirrorDb,6:F1} dB, wash {washDb,6:F1} dB  against direct at the ear {20 * MathF.Log10(MathF.Max(1e-6f, heard)),6:F1} dB");
        }
        Console.WriteLine($"  placed energy (copies and washes, as placed) {10 * Math.Log10(sum + 1e-12):F1} dB against the direct sound");
    }
}
