using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Arch.Core;
using OpenFPS.Acoustics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Materials;
using OpenFPS.Geometry;
using OpenFPS.Native.SteamAudio;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --bake-field mode=direction [map=city] [pairs=201] [tests=8] [seed=1] [lspacing=4] [sspacing=8]
/// [classes=small,hall] [out=DIR]: stage 3, step 2 of docs/BAKE_AND_SCHEDULE.md, how a baked answer should
/// give the late direction: stage 0's room pairs at the game's 4096 rays, each choice's direction within
/// the live-live spread, its directivity and its cost. Read only.
/// </summary>
public static partial class BakeFieldSpike
{
    internal static string? Arg(string[] args, string key)
        => args.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))?[(key.Length + 1)..];

    internal static int IArg(string[] args, string key, int fallback)
        => Arg(args, key) is { } s ? int.Parse(s, CultureInfo.InvariantCulture) : fallback;

    internal static float FArg(string[] args, string key, float fallback)
        => Arg(args, key) is { } s ? float.Parse(s, CultureInfo.InvariantCulture) : fallback;

    internal static string V(Vector3 v) => FormattableString.Invariant($"({v.X:F1}, {v.Y:F1}, {v.Z:F1})");
    internal static string Tp(Vector3 feet) => StandingSpots.Typed(feet);

    internal static double Angle(Vector3 a, Vector3 b)
    {
        if (a.LengthSquared() < 1e-9f || b.LengthSquared() < 1e-9f) return double.NaN;
        float d = Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f);
        return Math.Acos(d) * 180.0 / Math.PI;
    }

    internal static double Db(float gain) => 10.0 * Math.Log10(Math.Max(gain, 1e-9f));

    internal static (Vector3 Lo, Vector3 Hi) Extents(Vector3 centre, Vector3 size, Quaternion rotation)
        => TailBakeKey.Extents(centre, size, rotation);

    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();
        string mode = Arg(args, "mode") ?? "direction";
        string mapId = Arg(args, "map") ?? "city";
        string outDir = Arg(args, "out")
            ?? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".cache", "openfps-build", "bake-field");
        Directory.CreateDirectory(outDir);
        using var env = FieldEnv.Load(mapId, outDir, scene: true);
        if (env == null) return 1;
        return mode == "direction" ? DirectionMode(env, args) : Fail(mode);
    }

    private static int Fail(string mode)
    {
        Console.WriteLine($"mode={mode}: say mode=direction");
        return 1;
    }

    /// <summary>The city as the client sees it, its opening graph, and the listener's Steam Audio scene: the
    /// same inputs stage 0's --bake-pairs used.</summary>
    internal sealed class FieldEnv : IDisposable
    {
        public string MapId = "";
        public string OutDir = "";
        public MapManager Maps = null!;
        public World Ecs = null!;
        public SpatialGrid<Entity> Grid = null!;
        public Dictionary<int, Entity> Lookup = null!;
        public MapData Data = null!;
        public Vector3 Size;
        public WorldSnapshot World = null!;
        public SpatialAcoustics Acoustics = new();
        public List<EntityDefinition> Defs = null!;
        public List<AcousticBox> Boxes = null!, Kept = null!;
        public OpeningRoutes Routes = null!;
        public IntPtr Ctx;
        public SteamAudioScene? Scene;
        public List<EarlyReflections.Solid> ListenerSolids = null!;
        public List<EarlyReflections.Solid> BoxSolids = null!;
        public double LoadMs;

        public static FieldEnv? Load(string mapId, string outDir, bool scene)
        {
            var clock = Stopwatch.StartNew();
            var e = new FieldEnv { MapId = mapId, OutDir = outDir };
            string root = AppContext.BaseDirectory;
            e.Maps = new MapManager(new MapRepository(Path.Combine(root, "maps")), new PrefabRepository(Path.Combine(root, "prefabs")));
            e.Maps.Initialize();
            if (!e.Maps.TryGetMap(mapId, out var ecs, out var size, out var grid, out var lookup)
                || !e.Maps.TryGetMapData(mapId, out var data) || !e.Maps.TryGetGeometry(mapId, out var geo))
            {
                Console.WriteLine($"no map {mapId}");
                return null;
            }
            e.Ecs = ecs; e.Grid = grid; e.Lookup = lookup; e.Data = data; e.Size = size;
            e.Defs = EntityDefinitionFactory.StaticDefinitions(ecs);
            var world = new WorldSnapshot { StaticGrid = new SpatialGrid<int>(10f) };
            foreach (var def in e.Defs)
            {
                world.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
                if (def.Type == EntityType.StaticObject && !def.Moves && def.Collider.IsSolid)
                    world.StaticGrid.AddOverlapping(def.Transform.Position, def.Collider.Size, def.Transform.Rotation, def.EntityId, isStatic: true);
                if (def.Region.RoomSize.X > 0) world.RegionEntityIds.Add(def.EntityId);
            }
            world.TileMetres = data.TileMetres;
            world.AcousticMap = ClientWorldState.BuildAcousticMap(e.Defs, size, data.MinBound, data.VoxelResolution, data.OcclusionFloor,
                streamed: false, report: false, geometry: geo.World);
            e.World = world;
            e.Boxes = AcousticBoxes.FromWorld(world);
            e.BoxSolids = e.Boxes.Select(b => new EarlyReflections.Solid(b.Center, b.Size, b.Rotation, b.Material)).ToList();
            e.Routes = OpeningGraph.Build(world, e.Boxes, p => e.Acoustics.GetRegionAt(world, p), world.TerrainSolids());
            if (scene)
            {
                var cs = Phonon.DefaultContextSettings();
                if (Phonon.iplContextCreate(ref cs, out e.Ctx) != Phonon.IPL_STATUS_SUCCESS) { Console.WriteLine("FAIL: no Steam Audio context"); return null; }
                SteamAudioScene.UseEmbree(e.Ctx);
                e.Kept = SteamAudioScene.WithoutOpenGround(e.Boxes);
                e.Scene = new SteamAudioScene(e.Ctx);
                e.Scene.Build(e.Kept);
                e.ListenerSolids = e.Scene.Solids as List<EarlyReflections.Solid> ?? e.Scene.Solids.ToList();
            }
            e.LoadMs = clock.Elapsed.TotalMilliseconds;
            Console.WriteLine($"{mapId}: {e.Defs.Count:N0} static definitions, {e.Boxes.Count:N0} acoustic boxes, "
                            + $"{e.Routes.Openings.Count} openings, {e.Routes.Problems.Count} graph problems; loaded in {e.LoadMs:F0} ms");
            return e;
        }

        /// <summary>The kind of room a region entity is, by its size (stage 0's classes).</summary>
        public string RoomClass(int region)
        {
            if (!World.Entities.TryGetValue(region, out var e)) return "none";
            var s = e.Definition.Region.RoomSize;
            if (s.X <= 0) return "none";
            float lo = Math.Min(s.X, s.Z), hi = Math.Max(s.X, s.Z), foot = s.X * s.Z;
            if (s.Y > 5f && foot < 60f) return "stairwell";
            if (lo < 3.5f && hi > 3f * lo) return "corridor";
            if (foot >= 150f) return "hall";
            return "small";
        }

        public bool IsRoom(int region) => RoomClass(region) is "small" or "hall";

        public void Dispose()
        {
            Scene?.Dispose();
            if (Ctx != IntPtr.Zero) { var c = Ctx; Phonon.iplContextRelease(ref c); Ctx = IntPtr.Zero; }
        }
    }

    /// <summary>A standable point on a floor in a region: feet and ear, as stage 0's spots.</summary>
    internal readonly record struct Spot(Vector3 Feet, int Region, int Node, bool Indoors)
    {
        public Vector3 Ear => Feet + new Vector3(0f, 1.6f, 0f);
        public Vector3 Src => Feet + new Vector3(0f, 1.2f, 0f);
    }

    internal static Spot? SpotAt(FieldEnv e, float x, float z, float feetY, float half)
    {
        var feet = StandingSpots.In(e.Ecs, e.Grid, new Vector3(x, feetY + 1.4f, z), Quaternion.Identity, new Vector3(half * 2f, 3f, half * 2f));
        if (feet is not { } f) return null;
        int region = e.Acoustics.GetRegionAt(e.World, f + new Vector3(0f, 1.2f, 0f));
        int node = e.Routes.NodeOf(region);
        bool indoors = !e.Routes.IsOpenAir(node);
        return new Spot(f, region, node, indoors);
    }

    internal static Spot? SpotAround(FieldEnv e, Spot from, float distance, Random rng)
    {
        double a = rng.NextDouble() * Math.PI * 2;
        float x = from.Feet.X + (float)Math.Cos(a) * distance, z = from.Feet.Z + (float)Math.Sin(a) * distance;
        return SpotAt(e, x, z, from.Feet.Y, 1.5f);
    }
}
