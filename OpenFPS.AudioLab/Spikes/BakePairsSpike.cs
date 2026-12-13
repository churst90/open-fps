using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Arch.Core;
using OpenFPS.Acoustics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Networking;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Native.SteamAudio;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Sound;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --bake-pairs [map=city] [part=a,b1,b2,b3,b4,b5] [seed=1] [n=...]: stage 0 of docs/BAKE_AND_SCHEDULE.md, the routes
/// and the per-pair parts of the acoustic worker, measured on a real map before anything is baked.
///
///   a   the routes through openings (OpeningGraph / OpeningRoutes / TileCache): build time whole and per tile, graph
///       size, what a door changes, determinism, route query cost, and how far a route reaches.
///   b1  what one (listener, source) pair costs today: the worker end to end, and each part on one thread (the
///       Steam Audio direct trace, the barrier search, the routes, the early reflections, the late field).
///   b2  the pair space on the map at 2, 4 and 8 m spacing within a stated reach, and the bake's size and time.
///   b3  the late field's spread between two live traces of the same pair (ISO 3382-1: 1 dB), and its direction.
///   b5  the late field indoors only: baked on a 4 m or 8 m listener grid and an 8 m source grid against two live traces.
///   b4  a baked answer (the nearest grid pairs blended) against the live one, off the grid and at hard points.
///
/// Read only: nothing here changes what the game, the server or the library does. Game coordinates in the code
/// (y up); every spot printed is also given as /tp types it (x east, y north, z height).
/// </summary>
public static class BakePairsSpike
{
    private static string Arg(string[] args, string name, string fallback)
        => args.FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..] ?? fallback;

    private static string V(Vector3 v) => FormattableString.Invariant($"({v.X:F1}, {v.Y:F1}, {v.Z:F1})");

    /// <summary>A spot as /tp types it: east, north, height.</summary>
    private static string Tp(Vector3 feet) => StandingSpots.Typed(feet);

    private static double Pct(List<double> sorted, double p)
        => sorted.Count == 0 ? double.NaN : sorted[(int)Math.Min(sorted.Count - 1, Math.Floor(p * (sorted.Count - 1) + 0.5))];

    private static string Dist(IEnumerable<double> values, string unit = "")
    {
        var s = values.Where(v => !double.IsNaN(v)).OrderBy(v => v).ToList();
        if (s.Count == 0) return "none";
        return FormattableString.Invariant($"n {s.Count}: median {Pct(s, 0.5):F2}{unit}, p90 {Pct(s, 0.9):F2}{unit}, p99 {Pct(s, 0.99):F2}{unit}, max {s[^1]:F2}{unit}");
    }

    private static double Db(float gain) => 20.0 * Math.Log10(Math.Max(gain, 1e-3f));

    // ═══ The map ═════════════════════════════════════════════════════════════════════════════════

    private sealed class City
    {
        public MapManager Maps = null!;
        public Arch.Core.World Ecs = null!;
        public SpatialGrid<Entity> Grid = null!;
        public Dictionary<int, Entity> Lookup = null!;
        public MapData Data = null!;
        public Vector3 Size;
        public TriangleWorld Geo = null!;
        public WorldSnapshot World = null!;
        public SpatialAcoustics Acoustics = new();
        public List<EntityDefinition> Defs = null!;
        public double LoadMs, AcousticMapMs;
    }

    private static City Load(string mapId)
    {
        var city = new City();
        var clock = Stopwatch.StartNew();
        string root = AppContext.BaseDirectory;
        var maps = new MapManager(new MapRepository(Path.Combine(root, "maps")), new PrefabRepository(Path.Combine(root, "prefabs")));
        maps.Initialize();
        if (!maps.TryGetMap(mapId, out var ecs, out var size, out var grid, out var lookup) || !maps.TryGetMapData(mapId, out var data))
            throw new InvalidOperationException($"no map {mapId}");
        if (!maps.TryGetGeometry(mapId, out var geo)) throw new InvalidOperationException("the server built no triangle world");
        city.Maps = maps; city.Ecs = ecs; city.Grid = grid; city.Lookup = lookup; city.Data = data; city.Size = size; city.Geo = geo.World;
        city.Defs = EntityDefinitionFactory.StaticDefinitions(ecs);
        var world = new WorldSnapshot { StaticGrid = new SpatialGrid<int>(10.0f) };
        foreach (var def in city.Defs)
        {
            world.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
            if (def.Type == EntityType.StaticObject && !def.Moves && def.Collider.IsSolid)
                world.StaticGrid.AddOverlapping(def.Transform.Position, def.Collider.Size, def.Transform.Rotation, def.EntityId, isStatic: true);
            if (def.Region.RoomSize.X > 0) world.RegionEntityIds.Add(def.EntityId);
        }
        world.TileMetres = data.TileMetres;
        var map = Stopwatch.StartNew();
        world.AcousticMap = ClientWorldState.BuildAcousticMap(city.Defs, size, data.MinBound, data.VoxelResolution, data.OcclusionFloor,
                                                              streamed: false, report: false, geometry: city.Geo);
        city.AcousticMapMs = map.Elapsed.TotalMilliseconds;
        city.World = world;
        city.LoadMs = clock.Elapsed.TotalMilliseconds;
        return city;
    }

    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();
        string mapId = Arg(args, "map", "city");
        var parts = Arg(args, "part", "a,b1,b2,b3,b4").Split(',').ToHashSet();
        int seed = int.Parse(Arg(args, "seed", "1"));
        var city = Load(mapId);
        Console.WriteLine($"{mapId}: {city.Defs.Count:N0} static definitions, {city.World.RegionEntityIds.Count} regions as entities, "
                        + $"play area {V(city.Data.WalkMin)} to {V(city.Data.WalkMax)}, tile {city.Data.TileMetres} m; "
                        + $"loaded in {city.LoadMs:F0} ms (acoustic map {city.AcousticMapMs:F0} ms); {System.Environment.ProcessorCount} processors, "
                        + $"threads of this run: 1 unless stated");
        if (parts.Contains("a")) PartA(city, args, seed);
        if (parts.Contains("b1") || parts.Contains("b2") || parts.Contains("b3") || parts.Contains("b4") || parts.Contains("b5"))
            PartB(city, args, parts, seed);
        return 0;
    }

    // ═══ Sampling ════════════════════════════════════════════════════════════════════════════════

    private readonly record struct Spot(Vector3 Feet, int Region, int Node, bool Indoors)
    {
        public Vector3 Ear => Feet + new Vector3(0, 1.6f, 0);
        public Vector3 Src => Feet + new Vector3(0, 1.2f, 0);
    }

    private static Spot? SpotAt(City c, OpeningRoutes? routes, float x, float z, float y, float half)
    {
        var feet = StandingSpots.In(c.Ecs, c.Grid, new Vector3(x, y + 1.4f, z), Quaternion.Identity, new Vector3(half * 2, 3f, half * 2));
        if (feet is not { } f) return null;
        int region = c.Acoustics.GetRegionAt(c.World, f + new Vector3(0, 1.2f, 0));
        int node = routes?.NodeOf(region) ?? region;
        bool indoors = routes != null && !routes.IsOpenAir(node);
        return new Spot(f, region, node, indoors);
    }

    /// <summary>Standable ground-level points over the play area, half of them where a building's room is.</summary>
    private static List<Spot> Spots(City c, OpeningRoutes? routes, Random rng, int count, bool indoorsOnly = false)
    {
        var lo = c.Data.WalkMin; var hi = c.Data.WalkMax;
        var rooms = c.World.RegionEntityIds.Where(id => c.Lookup.ContainsKey(id)).OrderBy(id => id).ToList();
        var list = new List<Spot>();
        int tries = 0;
        while (list.Count < count && tries++ < count * 40)
        {
            Spot? s;
            if (indoorsOnly || (tries % 2 == 0 && rooms.Count > 0))
            {
                var room = c.Lookup[rooms[rng.Next(rooms.Count)]];
                if (StandingSpots.InRoom(c.Ecs, c.Grid, room) is not { } f) continue;
                int region = c.Acoustics.GetRegionAt(c.World, f + new Vector3(0, 1.2f, 0));
                int node = routes?.NodeOf(region) ?? region;
                s = new Spot(f, region, node, routes != null && !routes.IsOpenAir(node));
            }
            else
                s = SpotAt(c, routes, lo.X + (float)rng.NextDouble() * (hi.X - lo.X), lo.Z + (float)rng.NextDouble() * (hi.Z - lo.Z), 0f, 0.2f);
            if (s != null) list.Add(s.Value);
        }
        return list;
    }

    /// <summary>A standable spot about <paramref name="distance"/> metres from a point, at its floor.</summary>
    private static Spot? SpotAround(City c, OpeningRoutes? routes, Spot from, float distance, Random rng)
    {
        double a = rng.NextDouble() * Math.PI * 2;
        float x = from.Feet.X + (float)Math.Cos(a) * distance, z = from.Feet.Z + (float)Math.Sin(a) * distance;
        return SpotAt(c, routes, x, z, from.Feet.Y, 1.5f);
    }

    private static readonly (float Lo, float Hi)[] Bands = { (3, 10), (10, 30), (30, 100), (100, 300) };

    private static string BandName(float d)
    {
        foreach (var (lo, hi) in Bands) if (d >= lo && d < hi) return $"{lo:F0}-{hi:F0} m";
        return d < Bands[0].Lo ? "<3 m" : ">=300 m";
    }

    /// <summary>Pairs, stratified over the distance bands, listener half out of doors and half in a room.</summary>
    private static List<(Spot L, Spot S)> Pairs(City c, OpeningRoutes? routes, Random rng, int perBand)
    {
        var listeners = Spots(c, routes, rng, perBand * Bands.Length * 2);
        var pairs = new List<(Spot, Spot)>();
        var counts = new int[Bands.Length];
        foreach (var l in listeners)
        {
            for (int b = 0; b < Bands.Length; b++)
            {
                if (counts[b] >= perBand) continue;
                float d = Bands[b].Lo + (float)rng.NextDouble() * (Bands[b].Hi - Bands[b].Lo);
                if (SpotAround(c, routes, l, d, rng) is { } s)
                {
                    float real = Vector3.Distance(l.Feet, s.Feet);
                    if (real < Bands[b].Lo || real >= Bands[b].Hi) continue;
                    pairs.Add((l, s)); counts[b]++;
                    break;
                }
            }
            if (counts.All(n => n >= perBand)) break;
        }
        return pairs;
    }

    // ═══ Part A: the routes ══════════════════════════════════════════════════════════════════════

    private sealed record Sizes(int Openings, int Nodes, int Edges, long FixedBytes, long DoorBytes, long AbsorbBytes, long Total, string Hash, string FixedHash);

    /// <summary>A plain, positional form of the graph: what a bake would store. The fixed part is what the walls and
    /// the map's declarations decide; the door part is what a leaf's place changes.</summary>
    private static Sizes Plain(OpeningRoutes g)
    {
        using var fixedMs = new MemoryStream(); using var doorMs = new MemoryStream(); using var absMs = new MemoryStream();
        using var f = new BinaryWriter(fixedMs); using var d = new BinaryWriter(doorMs); using var a = new BinaryWriter(absMs);
        void W(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        var nodes = new SortedSet<int>();
        foreach (var o in g.Openings.OrderBy(o => o.Id))
        {
            f.Write(o.Id); f.Write(Encoding.UTF8.GetBytes(o.Kind).Length > 255 ? (byte)255 : (byte)Encoding.UTF8.GetBytes(o.Kind).Length);
            f.Write(Encoding.UTF8.GetBytes(o.Kind));
            f.Write(o.RegionA); f.Write(o.RegionB); f.Write(o.NodeA); f.Write(o.NodeB);
            W(f, o.Centre); W(f, o.Normal); W(f, o.Across); W(f, o.Up);
            f.Write(o.HalfWidth); f.Write(o.HalfHeight); f.Write(o.HalfDepth); f.Write(o.ASide);
            W(d, o.Tau); d.Write(o.LeafCover); W(d, o.Gaps);
            d.Write(o.Contents.Length); foreach (int i in o.Contents) d.Write(i);
            nodes.Add(o.NodeA); nodes.Add(o.NodeB);
        }
        foreach (int n in nodes)
            if (g.TryGetAbsorption(n, out var ab)) { a.Write(n); W(a, ab); }
        f.Flush(); d.Flush(); a.Flush();
        var all = fixedMs.ToArray().Concat(doorMs.ToArray()).Concat(absMs.ToArray()).ToArray();
        return new Sizes(g.Openings.Count, nodes.Count, g.Openings.Count, fixedMs.Length, doorMs.Length, absMs.Length, all.Length,
                         Convert.ToHexString(SHA256.HashData(all))[..12], Convert.ToHexString(SHA256.HashData(fixedMs.ToArray()))[..12]);
    }

    // The cache's maps are internal to the library; the lab reads them by reflection so no hook is added.
    private static System.Collections.IDictionary CacheMap(OpeningRoutes.TileCache cache, string name)
        => (System.Collections.IDictionary)typeof(OpeningRoutes.TileCache).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!.GetValue(cache)!;

    private static List<object> CachedOpenings(OpeningRoutes.TileCache cache)
        => CacheMap(cache, "Openings").Values.Cast<object>().ToList();

    private static List<int> DoorLeafIds(WorldSnapshot world)
        => world.Entities.Values.Where(e => EntityAcoustics.IsDoorLeaf(e.Definition)).Select(e => e.Id).OrderBy(i => i).ToList();

    /// <summary>Swings the leaves a quarter turn on their hinges, as DoorSystem does (PathProbeSpike), and gives the
    /// shut transforms back to restore them with.</summary>
    private static Dictionary<int, Transform> Swing(WorldSnapshot world, IEnumerable<int> ids, bool open)
    {
        var shut = new Dictionary<int, Transform>();
        foreach (int id in ids)
        {
            var e = world.Entities[id];
            shut[id] = e.Transform;
            if (!open) continue;
            var def = e.Definition;
            var rot = e.Transform.Rotation;
            var hinge = e.Transform.Position + Vector3.Transform(new Vector3(def.Collider.Size.X * 0.5f, 0, 0), rot);
            var swung = rot * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
            var moved = e;
            moved.Transform.Rotation = swung;
            moved.Transform.Position = hinge + Vector3.Transform(new Vector3(-def.Collider.Size.X * 0.5f, 0, 0), swung);
            world.Entities[id] = moved;
        }
        return shut;
    }

    private static void Restore(WorldSnapshot world, Dictionary<int, Transform> shut)
    {
        foreach (var (id, t) in shut) { var e = world.Entities[id]; e.Transform = t; world.Entities[id] = e; }
    }

    private static void PartA(City c, string[] args, int seed)
    {
        Console.WriteLine("\n=== A. the routes through openings ===");
        var world = c.World;
        Func<Vector3, int> regionAt = p => c.Acoustics.GetRegionAt(world, p);
        var boxes = AcousticBoxes.FromWorld(world);
        var terrains = world.TerrainSolids();
        var leaves = OpeningGraph.LeavesOf(world);
        float tileM = c.Data.TileMetres;

        // Warm the JIT, then time.
        OpeningGraph.Build(world, boxes, regionAt, terrains);
        var whole = new List<double>(); OpeningRoutes g0 = null!;
        for (int i = 0; i < 5; i++)
        {
            var t = Stopwatch.StartNew();
            g0 = OpeningGraph.Build(world, boxes, regionAt, terrains);
            whole.Add(t.Elapsed.TotalMilliseconds);
        }
        var bt = g0.BuildTimes;
        whole.Sort();
        Console.WriteLine($"  {boxes.Count:N0} scene boxes ({leaves.Count} door leaves), {g0.Openings.Count} openings, {g0.Problems.Count} problems");
        Console.WriteLine($"  build, whole from the box list, one thread: median {whole[2]:F0} ms (min {whole[0]:F0}, max {whole[^1]:F0}); of the last: index {bt.IndexMs:F0}, solids {bt.SolidsMs:F0}, openings derived {bt.DeriveMs:F0}, sides {bt.SidesMs:F0} ms");

        var storeTimes = new List<double>(); var tiledTimes = new List<double>(); OpeningRoutes g1 = null!;
        OpeningRoutes.TileCache cache = null!; AcousticGeometry store = null!; TriangleWorld scene = null!;
        for (int i = 0; i < 4; i++)
        {
            store = new AcousticGeometry(tileM);
            cache = new OpeningRoutes.TileCache();
            var t = Stopwatch.StartNew();
            scene = store.Update(boxes, leaves, terrains);
            storeTimes.Add(t.Elapsed.TotalMilliseconds);
            t.Restart();
            g1 = OpeningGraph.Build(world, scene, regionAt, cache);
            tiledTimes.Add(t.Elapsed.TotalMilliseconds);
        }
        storeTimes.RemoveAt(0); tiledTimes.RemoveAt(0); storeTimes.Sort(); tiledTimes.Sort();
        int pieces = CacheMap(cache, "Pieces").Count;
        Console.WriteLine($"  build, tile by tile from the store (cold cache): {tiledTimes[1]:F0} ms median (the store itself {storeTimes[1]:F0} ms, shared with the Steam Audio tiles); "
                        + $"{scene.InstanceCount} instances, {pieces} pieces; {cache.Derived} openings derived, {cache.Kept} kept; {g1.Openings.Count} openings");
        Console.WriteLine($"  per tile: {tiledTimes[1] / Math.Max(1, scene.InstanceCount):F2} ms per instance on the cold build (mostly deriving openings); a tile has {g1.Openings.Count / (double)Math.Max(1, scene.InstanceCount):F2} openings on average");

        // Warm cache, nothing changed: the cost of asking "did anything move".
        var warm = Stopwatch.StartNew();
        var g1b = OpeningGraph.Build(world, store.Update(boxes, leaves, terrains), regionAt, cache);
        Console.WriteLine($"  build with a warm cache and nothing changed: {warm.Elapsed.TotalMilliseconds:F0} ms; derived {cache.Derived}, kept {cache.Kept}");

        // The reach of an opening: tiles within it (the key the bake's cells would hold).
        var tilesPer = CachedOpenings(cache).Select(o => (double)((Array)o.GetType().GetField("Tiles")!.GetValue(o)!).Length).ToList();
        var extent = CachedOpenings(cache).Select(o => (double)Vector3.Distance((Vector3)o.GetType().GetField("RegionMin")!.GetValue(o)!, (Vector3)o.GetType().GetField("RegionMax")!.GetValue(o)!)).ToList();
        Console.WriteLine($"  reach of an opening in the cache (the tile signatures it is keyed by): tiles per opening {Dist(tilesPer)}; its box's diagonal {Dist(extent, " m")}");

        // One box moved 0.3 m in a tile: what has to be derived again.
        var changed = boxes.ToList();
        int moved = changed.FindIndex(b => b.Size.Y > 2f && b.Size.X < 8f && b.Size.Z < 8f);
        changed[moved] = changed[moved] with { Center = changed[moved].Center + new Vector3(0.3f, 0, 0) };
        var one = Stopwatch.StartNew();
        var g2 = OpeningGraph.Build(world, store.Update(changed, leaves, terrains), regionAt, cache);
        double oneMs = one.Elapsed.TotalMilliseconds;
        Console.WriteLine($"  one box moved 0.3 m at {Tp(changed[moved].Center - new Vector3(0, changed[moved].Size.Y / 2, 0))}: rebuild {oneMs:F0} ms; derived {cache.Derived}, kept {cache.Kept}");
        OpeningGraph.Build(world, store.Update(boxes, leaves, terrains), regionAt, cache);

        // Determinism.
        var p0 = Plain(g0); var p0b = Plain(OpeningGraph.Build(world, boxes, regionAt, terrains));
        var p1 = Plain(g1); var p1b = Plain(g1b);
        var cold2 = OpeningGraph.Build(world, new AcousticGeometry(tileM).Update(boxes, leaves, terrains), regionAt, new OpeningRoutes.TileCache());
        var p1c = Plain(cold2);
        Console.WriteLine($"  determinism: whole twice {(p0.Hash == p0b.Hash ? "identical" : "DIFFERENT")} ({p0.Hash}); tiled cold twice {(p1.Hash == p1c.Hash ? "identical" : "DIFFERENT")} ({p1.Hash}, {p1c.Hash}); "
                        + $"tiled warm vs cold {(p1.Hash == p1b.Hash ? "identical" : "DIFFERENT")}; whole vs tiled {(p0.Hash == p1.Hash ? "identical" : "differ")} ({p0.Hash} vs {p1.Hash}, fixed parts {p0.FixedHash} vs {p1.FixedHash})");

        // Size.
        Console.WriteLine($"  graph size: {p0.Openings} openings, {p0.Nodes} nodes, {p0.Edges} edges (an opening is one edge); plain form {p0.Total:N0} bytes: "
                        + $"fixed geometry {p0.FixedBytes:N0}, door-dependent {p0.DoorBytes:N0}, absorption areas {p0.AbsorbBytes:N0}; "
                        + $"{p0.Total / (double)Math.Max(1, p0.Openings):F0} bytes an opening; scene solids behind it {g0.Solids.Count:N0} (the geometry's, not stored again)");
        var kinds = g0.Openings.GroupBy(o => o.Kind).OrderByDescending(k => k.Count()).Select(k => $"{k.Key} {k.Count()}");
        Console.WriteLine($"  openings by kind: {string.Join(", ", kinds)}; with a leaf in them {g0.Openings.Count(o => o.Contents.Length > 0)}");

        // What a door changes.
        var doors = DoorLeafIds(world);
        var shut = Swing(world, doors, true);
        var openBoxes = AcousticBoxes.FromWorld(world);
        var gOpen = OpeningGraph.Build(world, openBoxes, regionAt, world.TerrainSolids());
        Restore(world, shut);
        var byId = g0.Openings.ToDictionary(o => o.Id);
        int tauChanged = 0, coverChanged = 0, gapsChanged = 0, contentsChanged = 0, fixedChanged = 0, missing = 0;
        foreach (var o in gOpen.Openings)
        {
            if (!byId.TryGetValue(o.Id, out var s)) { missing++; continue; }
            if (o.Tau != s.Tau) tauChanged++;
            if (o.LeafCover != s.LeafCover) coverChanged++;
            if (o.Gaps != s.Gaps) gapsChanged++;
            if (!o.Contents.SequenceEqual(s.Contents)) contentsChanged++;
            if (o.Centre != s.Centre || o.Normal != s.Normal || o.HalfWidth != s.HalfWidth || o.HalfHeight != s.HalfHeight || o.HalfDepth != s.HalfDepth
                || o.NodeA != s.NodeA || o.NodeB != s.NodeB || o.ASide != s.ASide) fixedChanged++;
        }
        int absChanged = 0;
        foreach (int n in g0.Openings.SelectMany(o => new[] { o.NodeA, o.NodeB }).Distinct())
            if (g0.TryGetAbsorption(n, out var a0) && gOpen.TryGetAbsorption(n, out var a1) && a0 != a1) absChanged++;
        var pOpen = Plain(gOpen);
        Console.WriteLine($"  every door leaf ({doors.Count}) swung open: {gOpen.Openings.Count} openings (was {g0.Openings.Count}, {missing} new); "
                        + $"Tau changed in {tauChanged}, LeafCover {coverChanged}, Gaps {gapsChanged}, the boxes standing in it {contentsChanged}; "
                        + $"fixed geometry fields changed in {fixedChanged}; room absorption areas changed in {absChanged} of {p0.Nodes} nodes; fixed hash {p0.FixedHash} vs {pOpen.FixedHash}");
        Console.WriteLine($"  openings with a leaf: {g0.Openings.Count(o => o.LeafCover > 0)} of {g0.Openings.Count} are covered by a leaf when shut; "
                        + $"a door switch holds, per door opening: Tau (3 floats), LeafCover, Gaps (3 floats) and the room absorption of its two nodes = {12 + 4 + 12 + 2 * 12} bytes plain");

        // Route queries.
        var rng = new Random(seed);
        var pairs = Pairs(c, g0, rng, 150);
        var rows = new List<(string Band, double Us, bool Found, float Len, float Straight, int Routes, double SideUs, double ReuseUs)>();
        foreach (var (l, s) in pairs)
        {
            int n = 0; var t = Stopwatch.StartNew(); bool found = false; OpeningRoutes.Answer a = default;
            while (t.Elapsed.TotalMilliseconds < 3 || n < 3) { found = g0.Route(s.Src, s.Region, l.Ear, l.Region, out a); n++; }
            double us = t.Elapsed.TotalMilliseconds * 1000 / n;
            n = 0; t.Restart();
            while (t.Elapsed.TotalMilliseconds < 3 || n < 3) { g0.SourceAt(s.Src, s.Region); n++; }
            double side = t.Elapsed.TotalMilliseconds * 1000 / n;
            var sd = g0.SourceAt(s.Src, s.Region);
            n = 0; t.Restart();
            while (t.Elapsed.TotalMilliseconds < 3 || n < 3) { g0.Route(sd, l.Ear, l.Region, out _); n++; }
            double reuse = t.Elapsed.TotalMilliseconds * 1000 / n;
            rows.Add((BandName(Vector3.Distance(l.Feet, s.Feet)), us, found, found ? a.Length : 0f, Vector3.Distance(l.Ear, s.Src), found ? a.Routes : 0, side, reuse));
        }
        Console.WriteLine($"  route query on {rows.Count} sampled pairs (one thread; Route(...) includes the source's tree; a different place on each end is needed for a route):");
        foreach (var grp in rows.GroupBy(r => r.Band).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var found = grp.Where(r => r.Found).ToList();
            Console.WriteLine($"    {grp.Key,-9} {grp.Count(),4} pairs, route found {found.Count,4}: all pairs {Dist(grp.Select(r => r.Us), " us")}; "
                            + $"only when found {Dist(found.Select(r => r.Us), " us")}");
        }
        var foundAll = rows.Where(r => r.Found).ToList();
        Console.WriteLine($"  source's side alone {Dist(rows.Select(r => r.SideUs), " us")}; one more ear with the side held {Dist(rows.Select(r => r.ReuseUs), " us")}");
        Console.WriteLine($"  routes per answer (of 4 evaluated at most): {string.Join(", ", foundAll.GroupBy(r => r.Routes).OrderBy(g => g.Key).Select(g => $"{g.Key}: {g.Count()}"))}");
        Console.WriteLine($"  how far a route runs against the straight distance (found routes): length / straight {Dist(foundAll.Select(r => (double)(r.Len / Math.Max(1f, r.Straight))))}; "
                        + $"route length {Dist(foundAll.Select(r => (double)r.Len), " m")}");
        foreach (var grp in foundAll.GroupBy(r => r.Band).OrderBy(g => g.Key, StringComparer.Ordinal))
            Console.WriteLine($"    {grp.Key,-9} route length {Dist(grp.Select(r => (double)r.Len), " m")}; straight {Dist(grp.Select(r => (double)r.Straight), " m")}");
    }

    // ═══ Part B ══════════════════════════════════════════════════════════════════════════════════

    private static void PartB(City c, string[] args, HashSet<string> parts, int seed)
    {
        Console.WriteLine("\n=== B. the per-pair parts ===");
        var world = c.World;
        Func<Vector3, int> regionAt = p => c.Acoustics.GetRegionAt(world, p);
        var boxes = AcousticBoxes.FromWorld(world);
        var terrains = world.TerrainSolids();
        var leaves = OpeningGraph.LeavesOf(world);
        var routes = OpeningGraph.Build(world, boxes, regionAt, terrains);
        var store = new AcousticGeometry(c.Data.TileMetres);
        var scene = store.Update(boxes, leaves, terrains);
        var rng = new Random(seed);

        var cs = Phonon.DefaultContextSettings();
        Phonon.iplContextCreate(ref cs, out IntPtr ctx);
        bool embree = SteamAudioScene.UseEmbree(ctx);
        var clock = Stopwatch.StartNew();
        var full = new SteamAudioScene(ctx); full.Build(boxes, terrains);
        double fullMs = clock.Elapsed.TotalMilliseconds;
        clock.Restart();
        var listenerScene = new SteamAudioScene(ctx); listenerScene.Build(SteamAudioScene.WithoutOpenGround(boxes), terrains);
        Console.WriteLine($"  Steam Audio scene: {boxes.Count:N0} boxes, Embree {(embree ? "on" : "OFF")}; whole scene {fullMs:F0} ms, listener scene (no open ground) {clock.Elapsed.TotalMilliseconds:F0} ms");

        var pairs = Pairs(c, routes, rng, int.Parse(Arg(args, "perband", "60")));
        Console.WriteLine($"  {pairs.Count} sampled pairs; per band {string.Join(", ", pairs.GroupBy(p => BandName(Vector3.Distance(p.L.Feet, p.S.Feet))).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}"))}; "
                        + $"listeners out of doors {pairs.Count(p => !p.L.Indoors)}, in a room {pairs.Count(p => p.L.Indoors)}; sources out of doors {pairs.Count(p => !p.S.Indoors)}, in a room {pairs.Count(p => p.S.Indoors)}");

        if (parts.Contains("b1")) CostPerPair(c, routes, scene, boxes, full, ctx, pairs);
        if (parts.Contains("b2")) PairSpace(c, routes, rng, args);
        if (parts.Contains("b3") || parts.Contains("b4") || parts.Contains("b5"))
        {
            using var late = new LateField(ctx);
            late.SetScene(listenerScene);
            if (parts.Contains("b3")) LateSpread(c, routes, late, rng, args);
            if (parts.Contains("b4")) { BakedVsLive(c, routes, rng, args, late); }
            if (parts.Contains("b5")) BakedLateIndoors(c, routes, late, rng, args);
        }
    }

    // ── b1: cost ──────────────────────────────────────────────────────────────────────────────

    private static void CostPerPair(City c, OpeningRoutes routes, TriangleWorld scene, List<AcousticBox> boxes, SteamAudioScene full, IntPtr ctx,
                                    List<(Spot L, Spot S)> pairs)
    {
        Console.WriteLine("\n--- b1. cost of one pair, one thread ---");
        double Time(Action act, int minMs = 5)
        {
            act();
            int n = 0; var t = Stopwatch.StartNew();
            while (t.Elapsed.TotalMilliseconds < minMs || n < 2) { act(); n++; }
            return t.Elapsed.TotalMilliseconds * 1000 / n;
        }
        var solids = boxes.Select(b => new EarlyReflections.Solid(b.Center, b.Size, b.Rotation, b.Material)).ToList();
        var arrivals = new List<EarlyReflections.Arrival>();
        var cols = new Dictionary<string, List<(string Band, double Us)>>();
        void Add(string what, string band, double us) { if (!cols.TryGetValue(what, out var l)) cols[what] = l = new(); l.Add((band, us)); }
        foreach (var (l, s) in pairs)
        {
            string band = BandName(Vector3.Distance(l.Feet, s.Feet));
            Add("barrier search (BarrierGains)", band, Time(() => routes.BarrierGains(s.Src, l.Ear, 343f, out _, out _, out _, out _)));
            Add("SimulatorCorrection", band, Time(() => routes.SimulatorCorrection(s.Src, l.Ear)));
            if (l.Node != s.Node) Add("route (Route, different places)", band, Time(() => routes.Route(s.Src, s.Region, l.Ear, l.Region, out _)));
            Add("early reflections (triangle world)", band, Time(() => EarlyReflections.Find(s.Src, l.Ear, scene, arrivals, 343f)));
        }
        // Early reflections off the box list on a subsample (it grows with the scene).
        foreach (var (l, s) in pairs.Where((_, i) => i % 6 == 0))
            Add("early reflections (box list, subsample)", BandName(Vector3.Distance(l.Feet, s.Feet)), Time(() => EarlyReflections.Find(s.Src, l.Ear, solids, arrivals, 343f), 2));
        foreach (var (what, list) in cols)
        {
            Console.WriteLine($"  {what}: {Dist(list.Select(x => x.Us), " us")}");
            foreach (var g in list.GroupBy(x => x.Band).OrderBy(g => g.Key, StringComparer.Ordinal))
                Console.WriteLine($"      {g.Key,-9} {Dist(g.Select(x => x.Us), " us")}");
        }

        // The Steam Audio direct trace: sources in batches of 64, as the worker runs them, per listener.
        using var sim = new SteamAudioSimulator(ctx, 64, samplingRate: 48000);
        sim.SetScene(full);
        var src = Enumerable.Range(0, 64).Select(_ => sim.AcquireSource()).ToArray();
        var perPair = new List<double>(); var vis = new List<double>();
        foreach (var grp in pairs.GroupBy(p => p.L.Feet).Take(30))
        {
            var list = grp.Take(64).ToList();
            sim.SetListener(grp.Key + new Vector3(0, 1.6f, 0));
            for (int i = 0; i < list.Count; i++) sim.SetSourceInputs(src[i], list[i].S.Src, 0.3f);
            // One source's worth of work when the batch is small: report the batch's per-source share.
            sim.Run();
            var t = Stopwatch.StartNew();
            for (int rep = 0; rep < 3; rep++) sim.Run();
            double ms = t.Elapsed.TotalMilliseconds / 3;
            perPair.Add(ms / Math.Max(1, list.Count) * 1000);
        }
        // A single source on its own.
        {
            sim.SetListener(pairs[0].L.Ear);
            sim.SetSourceInputs(src[0], pairs[0].S.Src, 0.3f);
            for (int i = 1; i < 64; i++) sim.SetSourceInputs(src[i], pairs[0].S.Src + new Vector3(i, 0, 0), 0.3f);
            sim.Run();
        }
        Console.WriteLine($"  Steam Audio direct trace (16 occlusion samples, 8 transmission rays, 1 thread): per source in a batch {Dist(perPair, " us")}"
                        + $" (batches of the pairs sharing a listener: {perPair.Count})");

        // The worker, end to end, on the same pairs: what the live game pays per source.
        var worker = new AsyncAcousticWorker(c.Acoustics);
        using var _w = worker;
        worker.UpdateWorld(c.World);
        worker.Start();
        Settle(worker, pairs[0].L.Ear);
        Console.WriteLine($"  worker: Steam Audio {(worker.SteamAudioActive ? "on" : "OFF")}");
        var perQuery = new List<double>(); int id = 5000;
        var byListener = pairs.GroupBy(p => p.L.Feet).Where(g => g.Count() >= 1).Take(40).ToList();
        // Several sources against one listener, as a busy street asks them.
        var rng = new Random(3);
        foreach (var g in byListener)
        {
            var ear = g.Key + new Vector3(0, 1.6f, 0);
            // Pad the batch to 48 sources with other pairs' sources, so the tick holds a crowd.
            var srcs = g.Select(p => p.S.Src).Concat(pairs.OrderBy(_ => rng.Next()).Take(48).Select(p => p.S.Src)).Take(48).ToArray();
            for (int rep = 0; rep < 3; rep++)
            {
                var t = Stopwatch.StartNew();
                for (int i = 0; i < srcs.Length; i++)
                    worker.EnqueueRequest(new AcousticRequest { EntityId = id + i, ListenerPos = ear + new Vector3(rep * 0.4f, 0, 0), SourcePos = srcs[i] + new Vector3(rep * 0.4f, 0, 0), SourceRadius = AudioEmission.MinOcclusionRadius });
                worker.WaitForAnswers(30000);
                double ms = t.Elapsed.TotalMilliseconds;
                if (rep > 0) perQuery.Add(ms / srcs.Length * 1000);
            }
        }
        Console.WriteLine($"  worker end to end, 48 sources against one ear (direct trace, barrier, routes, early reflections, one worker thread): per source {Dist(perQuery, " us")}; routes {worker.RouteCostSummary}");
        // And a single source alone in a tick: the latency floor.
        var single = new List<double>();
        foreach (var (l, s) in pairs.Take(40))
        {
            var t = Stopwatch.StartNew();
            worker.EnqueueRequest(new AcousticRequest { EntityId = 4999, ListenerPos = l.Ear, SourcePos = s.Src, SourceRadius = AudioEmission.MinOcclusionRadius });
            worker.WaitForAnswers(30000);
            single.Add(t.Elapsed.TotalMilliseconds * 1000);
        }
        Console.WriteLine($"  worker, one source alone in a tick (the latency floor): {Dist(single, " us")}");
        Console.WriteLine($"  Steam Audio late field: see b3 (one trace of up to 16 sources per run, one thread of its own)");
    }

    private static void Settle(AsyncAcousticWorker worker, Vector3 ear)
    {
        var until = DateTime.UtcNow.AddSeconds(180);
        while (DateTime.UtcNow < until)
        {
            worker.EnqueueRequest(new AcousticRequest { EntityId = 999, ListenerPos = ear, SourcePos = ear + Vector3.UnitX, SourceRadius = 0.1f });
            Thread.Sleep(200);
            if (worker.TryGetResult(999, out var p) && p.Count > 0 && worker.SteamAudioActive) break;
        }
        Thread.Sleep(500);
    }

    // ── b2: the pair space ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Floor area from the geometry, not by sampling a point and asking whether it stands: a vertical ray down every
    /// <paramref name="cell"/>-metre column of the play area, every crossing along it (movement layer), and a crossing counts as
    /// floor when it is the top face of a solid the ray enters from outside any other solid (not inside a solid), its normal is
    /// within the walkable slope (45 degrees), and nothing counted lies within 1.8 m above it (headroom). Each floor is
    /// worth cell x cell metres of plan area. A floor is "in a room" when the region at standing height is not open air by
    /// the opening graph's own test.
    /// </summary>
    private sealed record Floors(double Cell, double OutdoorGround, double RoomGround, double OutdoorUpper, double RoomUpper,
                                 Dictionary<int, double> RoomArea, Dictionary<int, double> RoomFloorY, Dictionary<int, double> AnyArea, long Columns, double Ms,
                                 double[] StoreyOutdoor, double[] StoreyRoom);

    private const float StoreyHeight = 3.2f;

    private static Floors FloorArea(City c, OpeningRoutes routes, double cell)
    {
        var clock = Stopwatch.StartNew();
        var lo = c.Data.WalkMin; var hi = c.Data.WalkMax;
        int nx = (int)Math.Ceiling((hi.X - lo.X) / cell), nz = (int)Math.Ceiling((hi.Z - lo.Z) / cell);
        float top = Math.Max(hi.Y, 60f) + 5f;
        var found = new List<Vector3>[nz];
        Parallel.For(0, nz, new ParallelOptions { MaxDegreeOfParallelism = System.Environment.ProcessorCount }, () => new List<GeometryCrossing>(), (iz, _, hits) =>
        {
            var row = new List<Vector3>();
            float z = lo.Z + (float)((iz + 0.5) * cell);
            for (int ix = 0; ix < nx; ix++)
            {
                float x = lo.X + (float)((ix + 0.5) * cell);
                var filter = new AcceptAll();
                c.Geo.All(new Vector3(x, top, z), new Vector3(0, -1, 0), top + 50f, GeometryLayers.Movement, ref filter, hits);
                int depth = 0;
                float lastY = float.PositiveInfinity;   // the nearest counted face above
                for (int k = 0; k < hits.Count; k++)
                {
                    var h = hits[k];
                    float y = top - h.T;
                    if (h.Front)
                    {
                        var n = c.Geo.NormalOf(h.Solid, h.Triangle);
                        if (depth == 0 && n.Y >= 0.7071f && lastY - y >= 1.8f) row.Add(new Vector3(x, y, z));
                        depth++; lastY = y;
                    }
                    else { depth = Math.Max(0, depth - 1); lastY = y; }
                }
            }
            found[iz] = row;
            return hits;
        }, _ => { });
        double cellArea = cell * cell;
        double og = 0, rg = 0, ou = 0, ru = 0; long columns = (long)nx * nz;
        var roomArea = new Dictionary<int, double>(); var roomY = new Dictionary<int, double>(); var anyArea = new Dictionary<int, double>();
        var so = new double[6]; var sr = new double[6];
        foreach (var row in found)
            foreach (var f in row)
            {
                int region = c.Acoustics.GetRegionAt(c.World, f + new Vector3(0, 1.2f, 0));
                int node = routes.NodeOf(region);
                bool room = !routes.IsOpenAir(node);
                anyArea[region] = anyArea.GetValueOrDefault(region) + cellArea;
                int storey = Math.Clamp((int)MathF.Floor((f.Y + 0.5f) / StoreyHeight), 0, 5);
                bool ground = f.Y < 2.5f;
                if (room)
                {
                    if (ground) rg += cellArea; else ru += cellArea;
                    sr[storey] += cellArea;
                    roomArea[region] = roomArea.GetValueOrDefault(region) + cellArea;
                    roomY[region] = f.Y;
                }
                else
                {
                    if (ground) og += cellArea; else ou += cellArea;
                    so[storey] += cellArea;
                }
            }
        return new Floors(cell, og, rg, ou, ru, roomArea, roomY, anyArea, columns, clock.Elapsed.TotalMilliseconds, so, sr);
    }

    /// <summary>The kind of room a region entity is, by its size: the late field's behaviour differs by it.</summary>
    private static string RoomClass(City c, int region)
    {
        if (!c.World.Entities.TryGetValue(region, out var e)) return "none";
        var s = e.Definition.Region.RoomSize;
        if (s.X <= 0) return "none";
        float lo = Math.Min(s.X, s.Z), hi = Math.Max(s.X, s.Z), foot = s.X * s.Z;
        if (s.Y > 5f && foot < 60f) return "stairwell";
        if (lo < 3.5f && hi > 3f * lo) return "corridor";
        if (foot >= 150f) return "hall";
        return "small";
    }

    private static void PairSpace(City c, OpeningRoutes routes, Random rng, string[] args)
    {
        Console.WriteLine("\n--- b2. the pair space ---");
        var lo = c.Data.WalkMin; var hi = c.Data.WalkMax;
        double area = (double)(hi.X - lo.X) * (hi.Z - lo.Z);
        var fl = FloorArea(c, routes, double.Parse(Arg(args, "cell", "1"), CultureInfo.InvariantCulture));
        double outdoor = fl.OutdoorGround + fl.OutdoorUpper, room = fl.RoomGround + fl.RoomUpper, standable = outdoor + room;
        Console.WriteLine($"  floor area from the geometry ({fl.Cell:F1} m columns, {fl.Columns:N0} rays, {fl.Ms / 1000:F1} s, walkable slope 45 degrees, 1.8 m headroom, not inside a solid), play area {hi.X - lo.X:F0} x {hi.Z - lo.Z:F0} m = {area / 1e6:F2} km2:");
        Console.WriteLine($"    ground floor (below 2.5 m): out of doors {fl.OutdoorGround:N0} m2, in a room {fl.RoomGround:N0} m2; above it: out of doors {fl.OutdoorUpper:N0} m2, in a room {fl.RoomUpper:N0} m2; total standable {standable:N0} m2 = {standable / 1e6:F2} km2");
        Console.WriteLine("    per storey (3.2 m each), out of doors / in a room m2: " + string.Join("; ", Enumerable.Range(0, 6).Where(i => fl.StoreyOutdoor[i] + fl.StoreyRoom[i] > 0).Select(i => $"storey {i}: {fl.StoreyOutdoor[i]:N0} / {fl.StoreyRoom[i]:N0}")));
        double entGround = 0, entUpper = 0; int rooms = 0;
        var entByClass = new Dictionary<string, (int N, double Area)>();
        foreach (int id in c.World.RegionEntityIds)
        {
            var e = c.World.Entities[id];
            var size = e.Definition.Region.RoomSize;
            if (size.X <= 0) continue;
            rooms++;
            double a = size.X * size.Z;
            if (e.Transform.Position.Y - size.Y * 0.5f > 2.5f) entUpper += a; else entGround += a;
            string k = RoomClass(c, id);
            var cur = entByClass.GetValueOrDefault(k);
            entByClass[k] = (cur.N + 1, cur.Area + a);
        }
        // Which of the entities are rooms by the opening graph's test, and which are open-air places (a street, a park, a yard).
        double entRoomG = 0, entRoomU = 0, entOpenG = 0, entOpenU = 0, foundRoomG = 0, foundRoomU = 0, foundOpenAny = 0; int nRoom = 0, nOpen = 0, roomNoFloor = 0;
        foreach (int id in c.World.RegionEntityIds)
        {
            var e = c.World.Entities[id]; var size = e.Definition.Region.RoomSize;
            if (size.X <= 0) continue;
            double a = size.X * size.Z; bool upper = e.Transform.Position.Y - size.Y * 0.5f > 2.5f;
            bool open = routes.IsOpenAir(routes.NodeOf(id));
            double found = fl.AnyArea.GetValueOrDefault(id);
            if (open) { nOpen++; if (upper) entOpenU += a; else entOpenG += a; foundOpenAny += found; }
            else { nRoom++; if (upper) { entRoomU += a; foundRoomU += found; } else { entRoomG += a; foundRoomG += found; } if (found <= 0) roomNoFloor++; }
        }
        Console.WriteLine($"    cross-check against the {rooms} region entities' own plan areas (size.X x size.Z; they overlap, and some are open-air places): all of them ground floor {entGround:N0} m2, above {entUpper:N0} m2.");
        Console.WriteLine($"      by the opening graph's test {nRoom} are rooms ({entRoomG:N0} m2 on the ground floor, {entRoomU:N0} m2 above) and {nOpen} are open air ({entOpenG:N0} m2, {entOpenU:N0} m2 above);"
                        + $" the floor found in the rooms is {foundRoomG:N0} m2 on the ground floor ({foundRoomG / Math.Max(1, entRoomG) * 100:F0} % of theirs) and {foundRoomU:N0} m2 above ({foundRoomU / Math.Max(1, entRoomU) * 100:F0} %); {roomNoFloor} rooms have no floor found under the 1 m columns; floor found in the open-air regions {foundOpenAny:N0} m2");
        Console.WriteLine("    room classes (entities, own area / floor found in any region of the class): " + string.Join("; ", entByClass.OrderBy(k => k.Key).Select(k =>
            $"{k.Key} {k.Value.N} entities {k.Value.Area:N0} m2 / {fl.AnyArea.Where(r => RoomClass(c, r.Key) == k.Key).Sum(r => r.Value):N0} m2 (of it in rooms {fl.RoomArea.Where(r => RoomClass(c, r.Key) == k.Key).Sum(r => r.Value):N0})")));
        double f = standable / area;       // standable plan area per m2 of play area, all storeys
        double indoorShare = room / Math.Max(1, standable);
        Console.WriteLine("  Hearing reach by source class (Loudness.AudibleRange, shipped compression 0.45, capped 3000 m):");
        var reaches = new List<(string Name, float Db)> { ("footstep / voice, 60 dB at 1 m", 60), ("car / shout, 85 dB", 85), ("horn / engine at full tilt, 105 dB", 105), ("gunshot / siren, 125 dB", 125) };
        foreach (var (name, db) in reaches)
            Console.WriteLine($"    {name}: audible to {Loudness.AudibleRange(db, Loudness.ShippedCompression):F0} m");
        Console.WriteLine("  Pairs (listener points x source points within reach, source density the map-wide standable density, edges ignored); bytes per pair: barrier 5, route 7, late 4 (16 all three).");
        Console.WriteLine("  spacing  reach     listener pts   sources/listener   pairs           per 100 m cell    bake 16 B/pair    time at 1 ms/pair on 10 cores");
        foreach (float s in new[] { 2f, 4f, 8f })
        foreach (float reach in new[] { 30f, 100f, 300f })
        {
            double pts = standable / (s * s);
            double perListener = f * Math.PI * reach * reach / (s * s);
            double pairs = pts * perListener;
            double cell = 100.0 * 100.0 * f / (s * s) * perListener;
            Console.WriteLine($"  {s,3:F0} m  {reach,5:F0} m  {pts,13:N0}   {perListener,15:N0}   {pairs,13:E2}   {cell,14:E2}   {pairs * 16 / 1e9,9:F2} GB     {pairs * 1e-3 / 10 / 3600,10:N1} h");
        }
        Console.WriteLine($"  An indoor-only bake: listeners in a room only ({room:N0} m2, {indoorShare * 100:F1} % of standable), the late field alone (4 B a pair), listener grid 4 m, sources on an 8 m grid within the reach (sources in the room's own place only are far fewer; this counts every standable source point):");
        foreach (float reach in new[] { 30f, 100f })
        {
            double listeners4 = room / 16.0, listeners8 = room / 64.0;
            double sources8 = f * Math.PI * reach * reach / 64.0;
            Console.WriteLine($"    reach {reach:F0} m: listener grid 4 m {listeners4:N0} listeners x {sources8:N0} sources = {listeners4 * sources8:E2} pairs, {listeners4 * sources8 * 4 / 1e6:F0} MB at 4 B, late-field time at 10 ms a pair {listeners4 * sources8 * 0.010 / 3600:N0} core-hours ({listeners4 * sources8 * 0.010 / 3600 / 10:N1} h on 10 cores); "
                            + $"listener grid 8 m {listeners8:N0} listeners = {listeners8 * sources8:E2} pairs, {listeners8 * sources8 * 4 / 1e6:F0} MB, {listeners8 * sources8 * 0.010 / 3600 / 10:N1} h on 10 cores");
        }
    }

    // ── b3: the late field's spread ───────────────────────────────────────────────────────────

    private static bool Fresh(LateField late, int runs, int timeoutMs = 20000)
    {
        var t = Stopwatch.StartNew();
        while (late.Runs <= runs && t.ElapsedMilliseconds < timeoutMs) Thread.Sleep(5);
        return late.Runs > runs;
    }

    private static double Angle(Vector3 a, Vector3 b)
    {
        if (a.LengthSquared() < 1e-9f || b.LengthSquared() < 1e-9f) return double.NaN;
        float d = Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f);
        return Math.Acos(d) * 180.0 / Math.PI;
    }

    /// <summary>One run of the late field: answers for the sources, after the run that follows <paramref name="late"/>.Runs.</summary>
    private static LateField.Answer[]? Trace(LateField late, Spot listener, int place, Vector3[] at, out double runMs)
    {
        runMs = 0;
        var ids = Enumerable.Range(1, at.Length).ToArray();
        late.Want(listener.Ear, place, ids, at);
        // The loop reads the request when it wakes: let the run that was in flight finish, then take the next.
        int before = late.Runs;
        if (!Fresh(late, before)) return null;
        int mid = late.Runs;
        if (!Fresh(late, mid)) return null;
        runMs = late.LastRunMs;
        var answers = new LateField.Answer[at.Length];
        // A run that gathered nothing at the listener leaves the last run's answers: only the ones for these points count.
        for (int i = 0; i < at.Length; i++) if (!late.TryGet(ids[i], out answers[i]) || Vector3.DistanceSquared(answers[i].At, at[i]) > 1e-6f) return null;
        return answers;
    }

    private static void LateSpread(City c, OpeningRoutes routes, LateField late, Random rng, string[] args)
    {
        Console.WriteLine("\n--- b3. the late field: cost and the spread between two live traces of one pair ---");
        int listeners = int.Parse(Arg(args, "listeners", "14")), repeats = int.Parse(Arg(args, "repeats", "4"));
        var spots = Spots(c, routes, rng, listeners);
        var costByCount = new Dictionary<int, List<double>>();
        var ratioSpread = new List<(double Db, double Deg, double Dir, string Where, float Dist, double RatioDb)>(); int flips = 0, identical = 0;
        var rows = new List<string>(); int silentListeners = 0, silentPairs = 0, totalPairs = 0;
        foreach (var l in spots)
        {
            var at = new List<Vector3>();
            for (int i = 0; i < 16; i++)
            {
                float d = 3f + (float)rng.NextDouble() * (i < 8 ? 25f : 90f);
                if (SpotAround(c, routes, l, d, rng) is { } s) at.Add(s.Src); else at.Add(l.Src + new Vector3(2 + i, 0, 0));
            }
            var runs = new List<LateField.Answer[]>();
            for (int r = 0; r < repeats; r++)
            {
                var a = Trace(late, l, l.Region, at.ToArray(), out double ms);
                if (a == null) { silentListeners++; break; }
                runs.Add(a);
                if (r == 0) { if (!costByCount.TryGetValue(16, out var cl)) costByCount[16] = cl = new(); cl.Add(ms); }
            }
            if (runs.Count < 2) continue;
            // Cost for fewer sources.
            foreach (int n in new[] { 1, 4 })
            {
                var a = Trace(late, l, l.Region, at.Take(n).ToArray(), out double ms);
                if (a != null) { if (!costByCount.TryGetValue(n, out var cl)) costByCount[n] = cl = new(); cl.Add(ms); }
            }
            for (int i = 0; i < at.Count; i++)
            {
                totalPairs++;
                if (runs.All(r => r[i].Ratio <= 1e-9f)) { silentPairs++; continue; }
                var db = runs.Select(r => 10 * Math.Log10(Math.Max(r[i].Ratio, 1e-6f))).ToList();
                if (runs.Any(r => r[i].Ratio <= 1e-9f)) flips++;
                if (runs.All(r => r[i].Ratio == runs[0][i].Ratio && r[i].Direction == runs[0][i].Direction)) identical++;
                // Two live traces differ by this; the pair differences over every pair of repeats.
                double worst = 0;
                for (int x = 0; x < db.Count; x++) for (int y = x + 1; y < db.Count; y++) worst = Math.Max(worst, Math.Abs(db[x] - db[y]));
                var mean = Vector3.Zero; foreach (var r in runs) mean += r[i].Direction;
                double deg = runs.Max(r => Angle(r[i].Direction, mean));
                double dir = runs.Select(r => (double)r[i].Directivity).Max() - runs.Select(r => (double)r[i].Directivity).Min();
                ratioSpread.Add((worst, double.IsNaN(deg) ? 0 : deg, dir, Tp(l.Feet), Vector3.Distance(l.Feet, at[i]), db.Average()));
            }
        }
        Console.WriteLine($"  late field (4096 rays, 48 bounces, one thread of its own, scene without open ground): run time by sources traced:");
        foreach (var (n, list) in costByCount.OrderBy(k => k.Key))
            Console.WriteLine($"    {n,2} source(s) + the reference: {Dist(list, " ms")}");
        Console.WriteLine($"  of {spots.Count} listeners, {silentListeners} got no answer at all (the reference source at the listener gathered no late energy, as in the open); of {totalPairs} pairs with answers, {silentPairs} had no late energy from the source in any trace and are left out below (floor -60 dB for a trace that lost it)");
        if (ratioSpread.Count == 0) { Console.WriteLine("  no answers"); return; }
        Console.WriteLine($"  live against live over {repeats} traces of {ratioSpread.Count} pairs at {spots.Count} listeners (the answer is one broadband energy ratio plus a direction, no octave bands):");
        Console.WriteLine($"    ratio, largest difference between any two traces: {Dist(ratioSpread.Select(x => x.Db), " dB")}; share within 1 dB {ratioSpread.Count(x => x.Db <= 1.0) * 100.0 / ratioSpread.Count:F1} %, within 0.5 dB {ratioSpread.Count(x => x.Db <= 0.5) * 100.0 / ratioSpread.Count:F1} %");
        Console.WriteLine($"    direction, largest angle from the traces' mean: {Dist(ratioSpread.Select(x => x.Deg), " deg")}");
        Console.WriteLine($"    of these pairs, {flips} lost the source's energy altogether in at least one trace (these are the spread's tail), and {identical} came out bit for bit the same in every trace");
        Console.WriteLine($"    directivity, range over the traces: {Dist(ratioSpread.Select(x => x.Dir))}");
        foreach (var (lo, hi) in new[] { (0f, 10f), (10f, 30f), (30f, 100f) })
        {
            var sel = ratioSpread.Where(x => x.Dist >= lo && x.Dist < hi).ToList();
            if (sel.Count == 0) continue;
            Console.WriteLine($"    {lo:F0}-{hi:F0} m: {sel.Count} pairs, ratio spread {Dist(sel.Select(x => x.Db), " dB")}; direction {Dist(sel.Select(x => x.Deg), " deg")}; ratio itself {Dist(sel.Select(x => x.RatioDb), " dB")}");
        }
        foreach (var w in ratioSpread.OrderByDescending(x => x.Db).Take(5))
            Console.WriteLine($"    worst: listener /tp {w.Where}, source {w.Dist:F0} m away: {w.Db:F2} dB, {w.Deg:F0} deg, ratio {w.RatioDb:F1} dB");
    }

    // ── b4: baked against live ────────────────────────────────────────────────────────────────

    private sealed record Query(Spot L, Spot S, string Kind);

    private static string KindOf(City c, OpeningRoutes routes, Spot l, Spot s)
    {
        // Hard points: against a wall, in a doorway, or the line goes behind a corner or through something.
        var door = routes.Openings.Any(o => Vector3.Distance(o.Centre, l.Ear) < 1.2f || Vector3.Distance(o.Centre, s.Src) < 1.2f);
        if (door) return "doorway";
        bool Wall(Spot p)
        {
            foreach (var d in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
            {
                var all = new AcceptAll();
                if (c.Geo.Closest(p.Feet + new Vector3(0, 1.0f, 0), d, 0.6f, GeometryLayers.Physical, RayFaces.Both, ref all, out _)) return true;
            }
            return false;
        }
        if (Wall(l) || Wall(s)) return "against a wall";
        float pd = routes.BarrierPathDifference(s.Src, l.Ear, out _, out bool verified);
        if (verified && pd > 0f && pd < 3f) return "behind a corner";
        var up = new AcceptAll();
        if (c.Geo.Closest(l.Feet + new Vector3(0, 1.6f, 0), Vector3.UnitY, 6f, GeometryLayers.Physical, RayFaces.Both, ref up, out _)) return "under cover";
        return pd > 0 ? "blocked" : "clear";
    }


    private static void BakedVsLive(City c, OpeningRoutes routes, Random rng, string[] args, LateField late)
    {
        Console.WriteLine("\n--- b4. the direct answer: baked (the nearest grid pairs blended) against live ---");
        int nListeners = int.Parse(Arg(args, "blisteners", "40")), perListener = 8;
        var worker = new AsyncAcousticWorker(c.Acoustics);
        using var _w = worker;
        worker.UpdateWorld(c.World);
        worker.Start();
        var all = Spots(c, routes, rng, nListeners);
        Settle(worker, all[0].Ear);
        var queries = new List<Query>();
        foreach (var l in all)
            for (int k = 0; k < perListener; k++)
            {
                float d = k < 3 ? 3f + (float)rng.NextDouble() * 12f : k < 6 ? 12f + (float)rng.NextDouble() * 40f : 40f + (float)rng.NextDouble() * 60f;
                if (SpotAround(c, routes, l, d, rng) is { } s) queries.Add(new Query(l, s, KindOf(c, routes, l, s)));
            }
        Console.WriteLine($"  {queries.Count} off-grid pairs at {all.Count} listeners; kinds {string.Join(", ", queries.GroupBy(q => q.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))}");

        int idBase = 100;
        (float L, float M, float H, Vector3 Bearing, bool Ok) Ask(Spot ear, Vector3 earPos, Vector3 src)
        {
            // Asked alone in its own tick: slow, but nothing is carried or held.
            for (int tries = 0; tries < 3; tries++)
            {
                worker.EnqueueRequest(new AcousticRequest { EntityId = idBase, ListenerPos = earPos, SourcePos = src, SourceRadius = AudioEmission.MinOcclusionRadius });
                worker.WaitForAnswers(30000);
                if (worker.TryGetDirectFor(idBase, src, 0f, earPos, 0f, out var p))
                {
                    var toward = p.ApparentPosition - earPos;
                    return (p.EqLow, p.EqMid, p.EqHigh, toward.LengthSquared() > 1e-6f ? Vector3.Normalize(toward) : Vector3.Zero, true);
                }
            }
            return default;
        }

        // Determinism of the live direct answer first: the same pair asked twice.
        var twice = new List<double>();
        foreach (var q in queries.Take(60))
        {
            var a = Ask(q.L, q.L.Ear, q.S.Src); var b = Ask(q.L, q.L.Ear, q.S.Src);
            if (a.Ok && b.Ok) twice.Add(Math.Max(Math.Abs(Db(a.L) - Db(b.L)), Math.Max(Math.Abs(Db(a.M) - Db(b.M)), Math.Abs(Db(a.H) - Db(b.H)))));
        }
        Console.WriteLine($"  live against live, the same pair asked twice (largest band difference): {Dist(twice, " dB")}; exactly equal in {twice.Count(x => x == 0)} of {twice.Count}");

        foreach (float s in new[] { 2f, 4f, 8f })
        {
            var errs = new Dictionary<string, List<(double Low, double Mid, double High, double Deg, Query Q, double Lin)>>();
            var worst = new List<(double Err, Query Q, string Band, double Live, double Baked)>();
            int skipped = 0;
            foreach (var q in queries)
            {
                var live = Ask(q.L, q.L.Ear, q.S.Src);
                if (!live.Ok) { skipped++; continue; }
                // The grid corners round each end; with sameNode, only those in the point's own room or open air
                // (a corner through a wall carries the other side's answer), all of them when none is.
                List<(Spot Spot, float W)> Corners(Spot p, bool sameNode)
                {
                    float gx = p.Feet.X / s, gz = p.Feet.Z / s;
                    int ix = (int)MathF.Floor(gx), iz = (int)MathF.Floor(gz);
                    float fx = gx - ix, fz = gz - iz;
                    var list = new List<(Spot Spot, float W)>();
                    foreach (var (dx, dz) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
                    {
                        float w = (dx == 0 ? 1 - fx : fx) * (dz == 0 ? 1 - fz : fz);
                        if (w <= 1e-4f) continue;
                        if (SpotAt(c, routes, (ix + dx) * s, (iz + dz) * s, p.Feet.Y, 0.05f) is { } corner && MathF.Abs(corner.Feet.Y - p.Feet.Y) < 0.5f)
                            list.Add((corner, w));
                    }
                    if (sameNode)
                    {
                        var same = list.Where(x => x.Spot.Node == p.Node).ToList();
                        if (same.Count > 0) return same;
                    }
                    return list;
                }
                (double L, double M, double H, Vector3 Bearing, double W) Blend(bool sameNode)
                {
                    var lc = Corners(q.L, sameNode); var sc = Corners(q.S, sameNode);
                    double wsum = 0, dl = 0, dm = 0, dh = 0; Vector3 bear = Vector3.Zero;
                    foreach (var (a, wa) in lc)
                    foreach (var (b, wb) in sc)
                    {
                        var ans = Ask(a, a.Ear, b.Src);
                        if (!ans.Ok) continue;
                        double w = wa * wb; wsum += w;
                        dl += w * Db(ans.L); dm += w * Db(ans.M); dh += w * Db(ans.H);
                        bear += (float)w * ans.Bearing;
                    }
                    return wsum < 1e-9 ? (0, 0, 0, bear, 0) : (dl / wsum, dm / wsum, dh / wsum, bear, wsum);
                }
                var plain = Blend(false);
                if (plain.W < 0.5) { skipped++; continue; }
                var room = Blend(true);
                double dbL = plain.L, dbM = plain.M, dbH = plain.H; Vector3 bearing = plain.Bearing;
                double eL = Math.Abs(dbL - Db(live.L)), eM = Math.Abs(dbM - Db(live.M)), eH = Math.Abs(dbH - Db(live.H));
                double eLin = room.W < 0.5 ? Math.Max(eL, Math.Max(eM, eH))
                    : Math.Max(Math.Abs(room.L - Db(live.L)), Math.Max(Math.Abs(room.M - Db(live.M)), Math.Abs(room.H - Db(live.H))));
                double deg = Angle(bearing, live.Bearing);
                foreach (var key in new[] { q.Kind, "all" })
                {
                    if (!errs.TryGetValue(key, out var l)) errs[key] = l = new();
                    l.Add((eL, eM, eH, double.IsNaN(deg) ? 0 : deg, q, eLin));
                }
                worst.Add((Math.Max(eL, Math.Max(eM, eH)), q, eL >= eM && eL >= eH ? "low" : eM >= eH ? "mid" : "high", 0, 0));
            }
            Console.WriteLine($"  spacing {s:F0} m (bilinear over the grid points round each end, dB blend; {skipped} pairs skipped for want of grid points):");
            foreach (var (kind, l) in errs.OrderBy(k => k.Key == "all" ? "" : k.Key))
            {
                double within(Func<(double Low, double Mid, double High, double Deg, Query Q, double Lin), double> f) => l.Count(x => f(x) <= 1.0) * 100.0 / l.Count;
                double all3 = l.Count(x => x.Low <= 1 && x.Mid <= 1 && x.High <= 1) * 100.0 / l.Count;
                Console.WriteLine($"    {kind,-15} {l.Count,4} pairs: within 1 dB low {within(x => x.Low):F0} %, mid {within(x => x.Mid):F0} %, high {within(x => x.High):F0} %, all three {all3:F0} %; "
                                + $"worst band error p90 {Pct(l.Select(x => Math.Max(x.Low, Math.Max(x.Mid, x.High))).OrderBy(x => x).ToList(), 0.9):F1} dB, max {l.Max(x => Math.Max(x.Low, Math.Max(x.Mid, x.High))):F1} dB; "
                                + $"same-room corners only, all three within 1 dB {l.Count(x => x.Lin <= 1) * 100.0 / l.Count:F0} % (worst {l.Max(x => x.Lin):F1} dB); bearing {Dist(l.Select(x => x.Deg), " deg")}");
            }
            foreach (var w in worst.OrderByDescending(x => x.Err).Take(4))
                Console.WriteLine($"      worst: {w.Err:F1} dB ({w.Band}), {w.Q.Kind}, listener /tp {Tp(w.Q.L.Feet)}, source /tp {Tp(w.Q.S.Feet)}, {Vector3.Distance(w.Q.L.Feet, w.Q.S.Feet):F0} m apart");
        }

        // The late field, blended the same way over the source's position (listener on the grid).
        BakedLate(c, routes, late, rng, args);
    }

    private static void BakedLate(City c, OpeningRoutes routes, LateField late, Random rng, string[] args)
    {
        int nListeners = int.Parse(Arg(args, "llisteners", "10"));
        Console.WriteLine("  late field, listener on a grid point, source between four grid points (ratio in dB, direction in degrees), against a live trace and against a second live trace:");
        foreach (float s in new[] { 2f, 4f, 8f })
        {
            var errDb = new List<double>(); var errDeg = new List<double>(); var noiseDb = new List<double>(); var noiseDeg = new List<double>();
            var kinds = new List<string>(); var rows = new List<(double Db, string Where, string Src)>();
            foreach (var l0 in Spots(c, routes, rng, nListeners))
            {
                // Put the listener on the grid.
                var l = SpotAt(c, routes, MathF.Round(l0.Feet.X / s) * s, MathF.Round(l0.Feet.Z / s) * s, l0.Feet.Y, 0.05f);
                if (l == null) continue;
                var tests = new List<Spot>();
                for (int k = 0; k < 4; k++)
                    if (SpotAround(c, routes, l.Value, 4f + (float)rng.NextDouble() * 30f, rng) is { } t && MathF.Abs(t.Feet.Y - l.Value.Feet.Y) < 0.5f) tests.Add(t);
                if (tests.Count == 0) continue;
                // Corners of each test source: slots 1..16 in one run, the tests themselves in two more.
                var cornerAt = new List<(int Test, Spot Corner, float W)>();
                foreach (var (ti, t) in tests.Select((t, i) => (i, t)))
                {
                    float gx = t.Feet.X / s, gz = t.Feet.Z / s; int ix = (int)MathF.Floor(gx), iz = (int)MathF.Floor(gz); float fx = gx - ix, fz = gz - iz;
                    foreach (var (dx, dz) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
                    {
                        float w = (dx == 0 ? 1 - fx : fx) * (dz == 0 ? 1 - fz : fz);
                        if (w > 1e-4f && SpotAt(c, routes, (ix + dx) * s, (iz + dz) * s, t.Feet.Y, 0.05f) is { } corner && MathF.Abs(corner.Feet.Y - t.Feet.Y) < 0.5f)
                            cornerAt.Add((ti, corner, w));
                    }
                }
                var cornerRun = Trace(late, l.Value, l.Value.Region, cornerAt.Select(x => x.Corner.Src).Take(16).ToArray(), out _);
                var liveA = Trace(late, l.Value, l.Value.Region, tests.Select(t => t.Src).ToArray(), out _);
                var liveB = Trace(late, l.Value, l.Value.Region, tests.Select(t => t.Src).ToArray(), out _);
                if (cornerRun == null || liveA == null || liveB == null) continue;
                for (int ti = 0; ti < tests.Count; ti++)
                {
                    var mine = cornerAt.Select((x, i) => (x, i)).Where(x => x.x.Test == ti && x.i < cornerRun.Length).ToList();
                    double w = mine.Sum(x => x.x.W);
                    if (w < 0.5) continue;
                    double db = mine.Sum(x => x.x.W * 10 * Math.Log10(Math.Max(cornerRun[x.i].Ratio, 1e-9f))) / w;
                    var dir = Vector3.Zero; foreach (var x in mine) dir += x.x.W * cornerRun[x.i].Direction;
                    double a = 10 * Math.Log10(Math.Max(liveA[ti].Ratio, 1e-9f)), b = 10 * Math.Log10(Math.Max(liveB[ti].Ratio, 1e-9f));
                    errDb.Add(Math.Abs(db - a)); errDeg.Add(Angle(dir, liveA[ti].Direction));
                    noiseDb.Add(Math.Abs(a - b)); noiseDeg.Add(Angle(liveB[ti].Direction, liveA[ti].Direction));
                    rows.Add((Math.Abs(db - a), Tp(l.Value.Feet), Tp(tests[ti].Feet)));
                }
            }
            if (errDb.Count == 0) { Console.WriteLine($"    spacing {s:F0} m: no pairs"); continue; }
            Console.WriteLine($"    spacing {s:F0} m, {errDb.Count} pairs: baked vs live ratio within 1 dB {errDb.Count(x => x <= 1) * 100.0 / errDb.Count:F0} % ({Dist(errDb, " dB")}), direction {Dist(errDeg, " deg")};"
                            + $" live vs live within 1 dB {noiseDb.Count(x => x <= 1) * 100.0 / noiseDb.Count:F0} % ({Dist(noiseDb, " dB")}), direction {Dist(noiseDeg, " deg")}");
            foreach (var r in rows.OrderByDescending(x => x.Db).Take(2))
                Console.WriteLine($"      worst: {r.Db:F1} dB, listener /tp {r.Where}, source /tp {r.Src}");
        }
    }

    // ── b5: the late field indoors, baked against live ────────────────────────────────────────

    /// <summary>
    /// Listeners in rooms only, off the grid, sources in the listener's own place (the late field answers for the sources of the
    /// place the listener stands in), a listener grid of <c>lspacing</c> m and a source grid of 8 m. The baked value is the
    /// bilinear blend over the four listener corners and the four source corners, each corner a live trace from the grid
    /// listener to the grid source, in dB. A corner with no late energy is never blended with one that has some: a pair whose
    /// corners disagree is counted on its own and not scored, and a pair whose corners all have none is the flag "no late energy".
    /// </summary>
    private static void BakedLateIndoors(City c, OpeningRoutes routes, LateField late, Random rng, string[] args)
    {
        Console.WriteLine("\n--- b5. the late field indoors, baked against live ---");
        float ls = float.Parse(Arg(args, "lspacing", "4"), CultureInfo.InvariantCulture);
        const float ss = 8f;
        int wanted = int.Parse(Arg(args, "pairs", "200")), perListener = int.Parse(Arg(args, "tests", "8"));
        int maxListeners = int.Parse(Arg(args, "maxlisteners", "120"));
        var roomsByClass = c.World.RegionEntityIds.Where(id => c.Lookup.ContainsKey(id) && !routes.IsOpenAir(routes.NodeOf(id))).OrderBy(id => id)
                            .GroupBy(id => RoomClass(c, id)).Where(g => g.Key != "none").ToDictionary(g => g.Key, g => g.ToList());
        Console.WriteLine($"  listener grid {ls:F0} m, source grid {ss:F0} m, up to {perListener} sources a listener, rooms by class: "
                        + string.Join(", ", roomsByClass.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value.Count}")));
        var classes = roomsByClass.Keys.OrderBy(k => k).ToList();
        var rows = new List<(string Class, string Kind, double Db, double Deg, double LiveNoise, double Nearest, string L, string S, float Dist)>();
        int listenersDone = 0, silentListeners = 0, scored = 0, tried = 0;
        var perClass = classes.ToDictionary(k => k, _ => 0);
        var noCornersBy = classes.ToDictionary(k => k, _ => 0);
        var silentBy = classes.ToDictionary(k => k, _ => 0);
        var t0 = Stopwatch.StartNew();
        int rr = 0;
        double budgetMs = double.Parse(Arg(args, "minutes", "12"), CultureInfo.InvariantCulture) * 60000;
        while (rows.Count(r => r.Kind != "none") < wanted && listenersDone < maxListeners && t0.Elapsed.TotalMilliseconds < budgetMs)
        {
            string cls = classes[rr++ % classes.Count];
            var list = roomsByClass[cls];
            var room = c.Lookup[list[rng.Next(list.Count)]];
            if (StandingSpots.InRoom(c.Ecs, c.Grid, room) is not { } feet) continue;
            int region = c.Acoustics.GetRegionAt(c.World, feet + new Vector3(0, 1.2f, 0));
            int node = routes.NodeOf(region);
            if (routes.IsOpenAir(node)) continue;
            var p = new Spot(feet, region, node, true);
            listenersDone++;
            // The sources: standable spots in the same region, at the same floor.
            var tests = new List<Spot>();
            for (int k = 0; k < perListener * 6 && tests.Count < perListener; k++)
                if (SpotAround(c, routes, p, 1.5f + (float)rng.NextDouble() * 25f, rng) is { } t && t.Region == region && MathF.Abs(t.Feet.Y - p.Feet.Y) < 0.5f) tests.Add(t);
            if (tests.Count == 0) { noCornersBy[cls]++; continue; }
            // Listener corners.
            float gx = p.Feet.X / ls, gz = p.Feet.Z / ls; int ix = (int)MathF.Floor(gx), iz = (int)MathF.Floor(gz); float fx = gx - ix, fz = gz - iz;
            var lc = new List<(Spot S, float W)>();
            foreach (var (dx, dz) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
            {
                float w = (dx == 0 ? 1 - fx : fx) * (dz == 0 ? 1 - fz : fz);
                if (w > 1e-4f && SpotAt(c, routes, (ix + dx) * ls, (iz + dz) * ls, p.Feet.Y, 0.05f) is { } s && s.Region == region && MathF.Abs(s.Feet.Y - p.Feet.Y) < 0.5f) lc.Add((s, w));
            }
            // Source corners per test, and the distinct ones to trace.
            var corners = new Dictionary<(int, int), Spot>(); var testCorners = new List<List<((int, int) Key, float W)>>();
            foreach (var t in tests)
            {
                float sx = t.Feet.X / ss, sz = t.Feet.Z / ss; int jx = (int)MathF.Floor(sx), jz = (int)MathF.Floor(sz); float ex = sx - jx, ez = sz - jz;
                var mine = new List<((int, int), float)>();
                foreach (var (dx, dz) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
                {
                    float w = (dx == 0 ? 1 - ex : ex) * (dz == 0 ? 1 - ez : ez);
                    var key = (jx + dx, jz + dz);
                    if (w <= 1e-4f) continue;
                    if (!corners.ContainsKey(key))
                    {
                        if (SpotAt(c, routes, key.Item1 * ss, key.Item2 * ss, t.Feet.Y, 0.05f) is { } s && s.Region == region && MathF.Abs(s.Feet.Y - p.Feet.Y) < 0.5f) corners[key] = s; else continue;
                    }
                    mine.Add((key, w));
                }
                testCorners.Add(mine);
            }
            if (lc.Count == 0 || corners.Count == 0 || testCorners.All(m => m.Sum(x => x.Item2) < 0.5f)) { noCornersBy[cls]++; continue; }
            var liveA = Trace(late, p, region, tests.Select(t => t.Src).ToArray(), out _);
            var liveB = liveA == null ? null : Trace(late, p, region, tests.Select(t => t.Src).ToArray(), out _);
            if (liveA == null || liveB == null) { silentListeners++; silentBy[cls]++; continue; }
            // Each listener corner against each distinct source corner, 16 sources a run.
            var keys = corners.Keys.ToList();
            var value = new Dictionary<((int, int) L, (int, int) S), LateField.Answer>();
            bool failed = false;
            foreach (var (cs, _) in lc)
            {
                var lkey = ((int)MathF.Round(cs.Feet.X / ls), (int)MathF.Round(cs.Feet.Z / ls));
                for (int off = 0; off < keys.Count && !failed; off += 16)
                {
                    var chunk = keys.Skip(off).Take(16).ToList();
                    var ans = Trace(late, cs, region, chunk.Select(k => corners[k].Src).ToArray(), out _);
                    if (ans == null) { failed = true; break; }
                    for (int i = 0; i < chunk.Count; i++) value[(lkey, chunk[i])] = ans[i];
                }
                if (failed) break;
            }
            if (failed) { silentListeners++; silentBy[cls]++; continue; }
            for (int ti = 0; ti < tests.Count; ti++)
            {
                tried++;
                double wsum = 0, dbsum = 0; var dir = Vector3.Zero; int zeros = 0, some = 0; double nearestDb = double.NaN, nearestW = -1; bool nearestZero = false;
                foreach (var (cs, wl) in lc)
                {
                    var lkey = ((int)MathF.Round(cs.Feet.X / ls), (int)MathF.Round(cs.Feet.Z / ls));
                    foreach (var (key, wsw) in testCorners[ti])
                    {
                        if (!value.TryGetValue((lkey, key), out var a)) continue;
                        double w = wl * wsw;
                        bool none = a.Ratio <= 1e-9f;
                        if (none) zeros++; else some++;
                        if (w > nearestW) { nearestW = w; nearestZero = none; nearestDb = none ? double.NaN : 10 * Math.Log10(a.Ratio); }
                        if (!none) { wsum += w; dbsum += w * 10 * Math.Log10(a.Ratio); dir += (float)w * a.Direction; }
                    }
                }
                double cover = lc.Sum(x => x.W) * testCorners[ti].Sum(x => x.W);
                if (zeros + some == 0 || cover < 0.5) { noCornersBy[cls]++; continue; }
                bool liveNone = liveA[ti].Ratio <= 1e-9f, liveBNone = liveB[ti].Ratio <= 1e-9f;
                string kind; double db = double.NaN, deg = double.NaN, noise = double.NaN;
                if (some == 0) kind = liveNone ? "none/none" : "baked none, live some";
                else if (zeros > 0) kind = "corners disagree";
                else kind = liveNone ? "baked some, live none" : "scored";
                if (kind == "scored")
                {
                    double bdb = dbsum / wsum, adb = 10 * Math.Log10(liveA[ti].Ratio);
                    db = Math.Abs(bdb - adb); deg = Angle(dir, liveA[ti].Direction);
                    noise = liveBNone ? double.NaN : Math.Abs(10 * Math.Log10(liveB[ti].Ratio) - adb);
                    scored++;
                }
                else if (kind == "corners disagree" && !liveNone && !nearestZero) db = Math.Abs(nearestDb - 10 * Math.Log10(liveA[ti].Ratio));
                double nearestErr = nearestZero || liveNone ? double.NaN : Math.Abs(nearestDb - 10 * Math.Log10(liveA[ti].Ratio));
                rows.Add((cls, kind, db, deg, noise, nearestErr, Tp(p.Feet), Tp(tests[ti].Feet), Vector3.Distance(p.Feet, tests[ti].Feet)));
                perClass[cls]++;
            }
        }
        Console.WriteLine($"  {listenersDone} listeners tried in {t0.Elapsed.TotalSeconds:F0} s ({silentListeners} listeners gathered no late energy at the reference and gave no answer; listeners with no usable corner: {noCornersBy.Values.Sum()}), {rows.Count} pairs, {scored} scored;"
                        + $" pairs by class {string.Join(", ", perClass.Select(k => $"{k.Key} {k.Value}"))}; silent listeners by class {string.Join(", ", silentBy.Select(k => $"{k.Key} {k.Value}"))}; no-corner by class {string.Join(", ", noCornersBy.Select(k => $"{k.Key} {k.Value}"))}");
        void Summarise(string name, IEnumerable<(string Class, string Kind, double Db, double Deg, double LiveNoise, double Nearest, string L, string S, float Dist)> set)
        {
            var l = set.ToList();
            if (l.Count == 0) { Console.WriteLine($"    {name}: no pairs"); return; }
            var sc = l.Where(r => r.Kind == "scored").ToList();
            Console.WriteLine($"    {name}: {l.Count} pairs; flags: " + string.Join(", ", l.GroupBy(r => r.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")));
            if (sc.Count > 0)
                Console.WriteLine($"      scored {sc.Count}: baked vs live within 1 dB {sc.Count(r => r.Db <= 1) * 100.0 / sc.Count:F0} % ({Dist(sc.Select(r => r.Db), " dB")}), direction {Dist(sc.Select(r => r.Deg), " deg")};"
                                + $" live vs live within 1 dB {sc.Where(r => !double.IsNaN(r.LiveNoise)).Count(r => r.LiveNoise <= 1) * 100.0 / Math.Max(1, sc.Count(r => !double.IsNaN(r.LiveNoise))):F0} % ({Dist(sc.Select(r => r.LiveNoise), " dB")})");
            var dis = l.Where(r => r.Kind == "corners disagree" && !double.IsNaN(r.Nearest)).ToList();
            if (dis.Count > 0) Console.WriteLine($"      corners disagree, nearest corner alone against live: {Dist(dis.Select(r => r.Nearest), " dB")}");
        }
        Console.WriteLine($"  listener grid {ls:F0} m, all classes:");
        Summarise("all", rows);
        foreach (var cls in classes) Summarise(cls, rows.Where(r => r.Class == cls));
        Console.WriteLine("  worst five scored (baked vs live ratio, dB):");
        foreach (var r in rows.Where(x => x.Kind == "scored").OrderByDescending(x => x.Db).Take(5))
            Console.WriteLine($"      {r.Db:F1} dB, {r.Class}, listener /tp {r.L}, source /tp {r.S}, {r.Dist:F1} m apart");
        Console.WriteLine("  worst five where the flag is wrong (baked none, live some / baked some, live none):");
        foreach (var r in rows.Where(x => x.Kind == "baked none, live some" || x.Kind == "baked some, live none").Take(5))
            Console.WriteLine($"      {r.Kind}, {r.Class}, listener /tp {r.L}, source /tp {r.S}, {r.Dist:F1} m apart");
    }
}
