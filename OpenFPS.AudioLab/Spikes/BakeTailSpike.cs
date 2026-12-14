using System.Globalization;
using System.Numerics;
using Arch.Core;
using OpenFPS.Acoustics;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Native.SteamAudio;
using OpenFPS.Server.Core;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --bake-tail mode=grid|cost|live|baked|reach [map=city] [out=DIR] ...: stage 0 of docs/BAKE_AND_SCHEDULE.md for
/// the tail. Would a response held per point of a grid, blended between the nearest points, stand for the trace
/// TracedReverb makes from the listener four times a second? Read-only: it traces with the game's TracedReverb (its
/// simulator settings, rays, bounces and duration; TraceAt is its lab entry) over the city's listener scene, on the
/// feet the server's StandingSpots would let a body stand on.
///
///   mode=grid              standable points at 2, 4 and 8 m, per cell of 32 and 64 m, indoors and out
///   mode=readback [points=36]  each trace read two ways, the game's direct read of the simulator's buffer and the private convolution: max difference, octave bands, decay, covariance, ms
///   mode=cost              one trace's milliseconds by threads and rays; what a point holds, in three forms, and its bytes
///   mode=live  [n=50 reps=4 smooth=30]      the spread between traces at one point, raw and as the game plays it
///   mode=baked [n=200 hard=40 rays=1 first=0 count=N]   the blend of grid points against a live trace at off-grid and hard points
///   mode=reach [n=12]      how far out the geometry matters to a point's tail
///
/// Metrics are per octave band of SmoothTail's own band filters, from the omnidirectional channel's energy: level,
/// EDT, T20, C80 and C50 (time zero is the ray's start at the listener, the source being the listener, so the direct
/// sound is not in it), and the first-order intensity's direction in 0-80 ms and after.
/// </summary>
public static partial class BakeTailSpike
{
    private const float EarHeight = 1.7f;               // LocalPlayerState.StandingEyeHeight

    internal static string? Arg(string[] args, string key) => args.FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..];
    private static int IArg(string[] a, string k, int d) => Arg(a, k) is { } s ? int.Parse(s, CultureInfo.InvariantCulture) : d;

    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        string mode = Arg(args, "mode") ?? "grid";
        string outDir = Arg(args, "out") ?? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".cache", "openfps-build", "bake-tail");
        Directory.CreateDirectory(outDir);
        var env = Env.Load(Arg(args, "map") ?? "city");
        if (env == null) return 1;
        switch (mode)
        {
            case "grid": return GridMode(env, outDir, args);
            case "cost": return CostMode(env, outDir, args);
            case "readback": return ReadBackMode(env, outDir, args);
            case "live": return LiveMode(env, outDir, args);
            case "baked": return BakedMode(env, outDir, args);
            case "make": return MakeMode(env, outDir, args);
            case "sabake": return SaBakeMode(env, outDir, args);
            case "cells": return CellsMode(env, outDir, args);
            case "reach": return ReachMode(env, outDir, args);
            default: Console.WriteLine("mode= grid|cost|live|baked|reach|readback"); return 1;
        }
    }

    // ── The map ─────────────────────────────────────────────────────────────────────────────────

    internal sealed class Env
    {
        public string MapId = "";
        public MapManager Maps = null!;
        public World Ecs = null!;
        public SpatialGrid<Entity> Grid = null!;
        public Vector3 Min, Max;
        public List<AcousticBox> Boxes = null!, Kept = null!;
        public float TileMetres;
        public IntPtr Ctx;
        public RoomCells? Floods;
        public float Top;

        public static Env? Load(string mapId)
        {
            var e = new Env { MapId = mapId };
            if (!WalkPairSpike.Load(mapId, out e.Maps)) return null;
            e.Maps.TryGetMap(mapId, out e.Ecs, out _, out e.Grid, out _);
            e.Maps.TryGetMapData(mapId, out var data);
            e.TileMetres = data.TileMetres;
            e.Min = data.WalkMin; e.Max = data.WalkMax;
            e.Floods = MapManager.RoomsOf(e.Ecs);
            var world = PathProbeSpike.LoadAsClient(AppContext.BaseDirectory, mapId);
            e.Boxes = AcousticBoxes.FromWorld(world);
            e.Kept = SteamAudioScene.WithoutOpenGround(e.Boxes, new GroundHeights(world.TerrainSolids()));
            foreach (var b in e.Boxes) e.Top = MathF.Max(e.Top, SteamAudioScene.WorldExtents(b).Max.Y);
            var cs = Phonon.DefaultContextSettings();
            if (Phonon.iplContextCreate(ref cs, out e.Ctx) != Phonon.IPL_STATUS_SUCCESS) { Console.WriteLine("FAIL: no Steam Audio context"); return null; }
            Console.WriteLine($"{mapId}: embree {(SteamAudioScene.UseEmbree(e.Ctx) ? "on" : "off")}; walkable x {e.Min.X:F0}..{e.Max.X:F0}, z {e.Min.Z:F0}..{e.Max.Z:F0} (tallest box {e.Top:F0} m); {e.Boxes.Count:N0} acoustic boxes, "
                            + $"{e.Boxes.Count - e.Kept.Count:N0} open-ground slabs left out of the listener's trace; rooms: {(e.Floods == null ? "none" : "flooded")}");
            return e;
        }
    }

    internal readonly record struct Pt(float X, float Y, float Z, int Room)
    {
        public Vector3 Feet => new(X, Y, Z);
        public Vector3 Ear => new(X, Y + EarHeight, Z);
        public bool Indoors => Room >= 0 && Room != AcousticConstants.GlobalRegionId;
        public string Tp => PlayerCoordinates.Format(Feet);
    }

    /// <summary>Every floor a body stands on over (x, z): StandingSpots' test (the ground within a step, nothing solid
    /// in the body's cylinder), from the top of the map down, a floor within 0.6 m of the one above it not counted
    /// again (a carpet on a slab).</summary>
    internal static void Floors(Env e, float x, float z, List<Pt> into)
    {
        float y = e.Top + 2f, last = float.MaxValue;
        for (int guard = 0; guard < 40; guard++)
        {
            float g = PhysicsUtils.GetGroundHeight(e.Ecs, e.Grid, new Vector3(x, y, z), out _);
            if (g < -500f) return;
            y = g - PhysicsConstants.StepHeight - 0.05f;
            if (g > last - 0.6f) continue;
            float feetY = MathF.Ceiling((g + 0.02f) * 10f - 1e-3f) / 10f;
            var feet = new Vector3(x, feetY, z);
            if (OpenFPS.Server.Systems.MovementSystem.CheckCollision(e.Ecs, e.Grid, feet, PhysicsConstants.PlayerRadius, PhysicsConstants.PlayerHeight)) continue;
            last = g;
            int room = -1;
            if (e.Floods != null && e.Floods.TryRoomAt(feet + new Vector3(0f, PhysicsConstants.PlayerHeight * 0.5f, 0f), out int r)) room = r;
            into.Add(new Pt(x, feetY, z, room));
        }
    }

    private static List<Pt> Enumerate(Env e, float spacing, out double seconds)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int ix0 = (int)MathF.Ceiling(e.Min.X / spacing), ix1 = (int)MathF.Floor(e.Max.X / spacing);
        int iz0 = (int)MathF.Ceiling(e.Min.Z / spacing), iz1 = (int)MathF.Floor(e.Max.Z / spacing);
        var rows = new List<Pt>[ix1 - ix0 + 1];
        Parallel.For(0, rows.Length, new ParallelOptions { MaxDegreeOfParallelism = 10 }, i =>
        {
            var l = new List<Pt>();
            for (int k = iz0; k <= iz1; k++) Floors(e, (ix0 + i) * spacing, k * spacing, l);
            rows[i] = l;
        });
        seconds = sw.Elapsed.TotalSeconds;
        return rows.SelectMany(r => r).ToList();
    }

    private static List<Pt>? _points;
    /// <summary>The 2 m grid of the whole map, kept in out/points2-MAP.tsv once made.</summary>
    internal static List<Pt> Grid2(Env e, string outDir, out double seconds)
    {
        seconds = 0;
        if (_points != null) return _points;
        string file = Path.Combine(outDir, $"points2-{e.MapId}.tsv");
        var ci = CultureInfo.InvariantCulture;
        if (File.Exists(file))
        {
            _points = File.ReadLines(file).Select(l => l.Split('\t')).Select(p => new Pt(float.Parse(p[0], ci), float.Parse(p[1], ci), float.Parse(p[2], ci), int.Parse(p[3]))).ToList();
            return _points;
        }
        _points = Enumerate(e, 2f, out seconds);
        File.WriteAllLines(file, _points.Select(p => string.Join('\t', p.X.ToString("R", ci), p.Y.ToString("R", ci), p.Z.ToString("R", ci), p.Room)));
        return _points;
    }


    private static bool OnGrid(Pt p, int s) => (int)MathF.Round(p.X) % s == 0 && (int)MathF.Round(p.Z) % s == 0;

    private static int GridMode(Env e, string outDir, string[] args)
    {
        var pts = Grid2(e, outDir, out double secs);
        Console.WriteLine($"2 m grid of the walkable extent: {pts.Count:N0} standable points ({(secs > 0 ? $"enumerated in {secs:F0} s on 10 threads" : "read from the kept file")})");
        var floors = pts.GroupBy(p => (p.X, p.Z)).Select(g => g.Count()).GroupBy(n => n).OrderBy(g => g.Key);
        Console.WriteLine("  floors a column holds: " + string.Join(", ", floors.Select(g => $"{g.Key} floor(s) x {g.Count():N0}")));
        Console.WriteLine("\n  spacing | points | indoors (in a room's flood) | outdoors | feet below 1 m | above");
        foreach (int s in new[] { 2, 4, 8 })
        {
            var sub = pts.Where(p => OnGrid(p, s)).ToList();
            int ind = sub.Count(p => p.Indoors);
            Console.WriteLine($"  {s,5} m | {sub.Count,8:N0} | {ind,8:N0} ({100.0 * ind / sub.Count:F0} %) | {sub.Count - ind,8:N0} | {sub.Count(p => p.Y < 1f),8:N0} | {sub.Count(p => p.Y >= 1f),8:N0}");
        }
        Console.WriteLine("\n  per cell (cells counted from the origin): non-empty cells; points per cell min / median / p90 / max");
        foreach (int c in new[] { 32, 64 })
            foreach (int s in new[] { 2, 4, 8 })
            {
                var cells = pts.Where(p => OnGrid(p, s)).GroupBy(p => ((int)MathF.Floor(p.X / c), (int)MathF.Floor(p.Z / c))).Select(g => g.Count()).OrderBy(n => n).ToList();
                Console.WriteLine($"  cell {c,2} m, spacing {s} m: {cells.Count,5:N0} cells; {cells[0]} / {cells[cells.Count / 2]} / {cells[(int)(cells.Count * 0.9)]} / {cells[^1]}");
            }
        double all = Math.Ceiling((e.Max.X - e.Min.X) / 64) * Math.Ceiling((e.Max.Z - e.Min.Z) / 64);
        Console.WriteLine($"  64 m cells over the walkable extent: about {all:N0}");
        return 0;
    }
}
