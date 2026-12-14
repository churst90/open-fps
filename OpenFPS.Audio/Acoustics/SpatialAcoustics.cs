using System.Numerics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Acoustics;

namespace OpenFPS.Audio.Acoustics;

/// <summary>
/// The acoustic paths a voice takes without the Steam Audio simulator: through the walls, by the
/// openings, and off the surfaces, from the world input's geometry (<see cref="AcousticRays"/>).
/// </summary>
public class SpatialAcoustics
{
    /// <summary>What the world's dispose waits on for this one's background tasks; null when made alone.</summary>
    internal OpenFPS.Audio.Core.BackgroundWork? Work { get; set; }

    /// <summary>
    /// The first solid along a ray and its material (<see cref="AcousticRays.FirstMaterial"/>), for a caller that
    /// needs one plain ray: neither <paramref name="ignoreEntityId"/> nor the listener's own body (<see cref="ListenerBodyId"/>)
    /// counts.
    /// </summary>
    public bool RaycastMaterial(IAcousticWorld world, Vector3 start, Vector3 dir, float maxDist, out float distance, out Vector3 normal,
                                out string material, int ignoreEntityId = -1)
        => AcousticRays.FirstMaterial(world, start, dir, maxDist, out distance, out normal, out material, ignoreEntityId, ListenerBodyId);

    /// <summary>The main path and the separate early reflections.</summary>
    public List<AcousticPathData> CalculateAcousticPaths(IAcousticWorld world, int entityId, Vector3 listenerPos, Vector3 sourcePos)
    {
        var rawResults = new List<AcousticPathData>();
        rawResults.Add(CalculateMainPath(world, entityId, listenerPos, sourcePos, ListenerBody));

        // Early reflections: one image-source model, shared with the Steam Audio path
        // (AsyncAcousticWorker.AddEarlyReflections), the same every tick for the same geometry. A ray
        // solve seeded from the clock here once moved every wall's reflection from frame to frame.
        _reflectionScratch ??= new List<EarlyReflections.Arrival>();
        FindReflections(world, sourcePos, listenerPos, _reflectionScratch, Atmosphere.SpeedOfSound);
        for (int i = 0; i < _reflectionScratch.Count; i++)
        {
            var a = _reflectionScratch[i];
            // Same rule as the simulator path: a fused arrival is the room, not an event. See
            // EarlyReflections.FusionSeconds.
            if (!EarlyReflections.IsSeparateEvent(a)) continue;
            rawResults.Add(new AcousticPathData
            {
                IsReflection = true,
                ReflectionId = a.SurfaceId,
                ApparentPosition = a.ImagePosition,
                EffectiveDistance = a.PathLength,
                ReflectionDelayMs = a.ExtraDelaySeconds * 1000f,
                Occlusion = 0f,
                EqLow = a.GainLow,
                EqMid = a.GainMid,
                EqHigh = a.GainHigh,
                MaterialAbsorption = 1f - a.GainMid,
                Scattering = a.Scattering,
                Spread = a.Scattering * 90f,
                ApertureFactor = 1f,
                RoomGain = 1f,
                RegionId = GetRegionAt(world, listenerPos),
            });
        }

        return rawResults;
    }

    private List<EarlyReflections.Arrival>? _reflectionScratch;
    private object? _reflectionSolidsFor;
    private long _reflectionSolidsVersion;
    private IReadOnlyList<EarlyReflections.Solid> _reflectionSolids = System.Array.Empty<EarlyReflections.Solid>();

    // The occlusion worker's acoustic triangle world (AcousticGeometry, geometry stage 2): the boxes
    // ReflectionSolids lists, as a tree the image-source search asks what is near a path, instead of
    // testing every leg against every near solid (a one-off call in dense woods grew with the square of
    // what was near). A snapshot of another map is answered from the list until the worker catches up.
    private sealed record ReflectionScene(OpenFPS.Geometry.TriangleWorld World, object? Map);
    private volatile ReflectionScene? _reflectionWorld;

    public void PublishReflectionWorld(OpenFPS.Geometry.TriangleWorld? world, object? map)
        => _reflectionWorld = world == null ? null : new ReflectionScene(world, map);

    /// <summary>The acoustic triangle world for this snapshot's map, if the worker has one built.</summary>
    public OpenFPS.Geometry.TriangleWorld? ReflectionWorldFor(IAcousticWorld world)
    {
        var r = _reflectionWorld;
        return r != null && ReferenceEquals(r.Map, world.Rooms) ? r.World : null;
    }

    /// <summary>The lab's levers on this world's searches: passed to every ray and route graph it makes, so
    /// an instrument that flips one reaches no other.</summary>
    public AcousticsLevers Levers { get; set; } = new();

    /// <summary>
    /// The copies of a sound off the surfaces (EarlyReflections.Find): asked of the worker's acoustic
    /// triangle world when it has one for this map, of the list of boxes otherwise.
    /// </summary>
    public void FindReflections(IAcousticWorld world, Vector3 source, Vector3 listener, List<EarlyReflections.Arrival> into,
                                float speedOfSound, int maxOrder = 1, bool separateFirst = false, bool flutter = false, int keep = 0,
                                float maxExtraPathMetres = EarlyReflections.RangeMetres)
    {
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        var geo = ReflectionWorldFor(world);
        if (LabTiming) { LabFindWorld = geo != null; LabWorldMs = Ms(began); }
        if (geo != null)
        {
            EarlyReflections.Find(source, listener, geo, into, speedOfSound, maxOrder, separateFirst, flutter, keep, maxExtraPathMetres, Levers.FlutterTrace);
            if (LabTiming) LabFindMs = Ms(began);
            return;
        }
        long solidsAt = System.Diagnostics.Stopwatch.GetTimestamp();
        var solids = ReflectionSolids(world);
        if (LabTiming) LabSolidsMs = Ms(solidsAt);
        EarlyReflections.Find(source, listener, solids, into, speedOfSound, maxOrder, separateFirst, flutter, keep, maxExtraPathMetres, Levers.FlutterTrace);
        if (LabTiming) LabFindMs = Ms(began);
    }

    /// <summary>Whether the city-load lab times these searches on this thread (off in the game and replays;
    /// per thread, since the worker searches with the same instance).</summary>
    [ThreadStatic] private static bool _labTiming;
    internal static bool LabTiming { get => _labTiming; set => _labTiming = value; }

    /// <summary>The lab's split of the last search: getting the triangle world, building the solid list,
    /// and the search itself; whether the world or the list answered it.</summary>
    internal double LabWorldMs, LabSolidsMs, LabFindMs;
    internal bool LabFindWorld;

    private static double Ms(long since)
        => (System.Diagnostics.Stopwatch.GetTimestamp() - since) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    /// <summary>The world's solid boxes for the reflection model, rebuilt when the map or its geometry
    /// changes: the simulator scene's own boxes, so the two paths agree about what a wall is.</summary>
    public IReadOnlyList<EarlyReflections.Solid> ReflectionSolids(IAcousticWorld world)
    {
        // The version too: tiles of a streamed map arrive and leave under the same map object.
        if (ReferenceEquals(_reflectionSolidsFor, world.Rooms) && _reflectionSolidsVersion == world.GeometryVersion
            && _reflectionSolids.Count > 0)
            return _reflectionSolids;
        var boxes = AcousticBoxes.FromWorld(world);
        var solids = new List<EarlyReflections.Solid>(boxes.Count);
        foreach (var b in boxes) solids.Add(new EarlyReflections.Solid(b.Center, b.Size, b.Rotation, b.Material));
        _reflectionSolids = solids;
        _reflectionSolidsFor = world.Rooms;
        _reflectionSolidsVersion = world.GeometryVersion;
        return solids;
    }

    // ── The routes through the openings ─────────────────────────────────────────────────────────
    //
    // One graph for every voice, the occlusion worker's when it has one. Until then, or with no
    // simulator, one is built here: at once for a new map, and in the background when a door near the
    // listener moves, the old graph answering meanwhile (the city's takes a few hundred milliseconds,
    // and its walkers open doors all day). The same rules as the worker's door rebuilds.
    private volatile OpeningRoutes? _routes;
    private volatile OpeningRoutes? _localRoutes;
    private object? _localRoutesMap;
    private long _localRoutesDoors;
    private long _localRoutesVersion;
    private long _localRoutesStartedAt;

    /// <summary>The clock of the world it answers about, which its host gives it (AudioEngineFacade.Clock): how
    /// often the routes are made again after a door moves is told on it. One of its own until then.</summary>
    public OpenFPS.Sound.IAudioClock Clock { get; set; } = new OpenFPS.Sound.StopwatchAudioClock();

    /// <summary>The air of the world it answers about (AudioEngineFacade.Atmosphere): the speed of sound its
    /// reflections and the bends over the ground are timed at. One of its own until it is given one.</summary>
    public OpenFPS.Sound.Core.Atmosphere Atmosphere { get; set; } = new();
    private System.Threading.Tasks.Task? _localRoutesBuild;
    private readonly object _localRoutesLock = new();
    /// <summary>Metres: only doors this near the listener count (as AsyncAcousticWorker's).</summary>
    private const float DoorNearMetres = 50f;
    /// <summary>Seconds between two door rebuilds while a door swings (as the worker's).</summary>
    private const double DoorRebuildSeconds = 0.3;

    /// <summary>The graph the occlusion worker built with its scene. Null hands it back to the local one.</summary>
    public OpeningRoutes? Routes { get => _routes; set => _routes = value; }

    /// <summary>The graph to ask: the worker's, or one built from this world, with the door leaves near
    /// <paramref name="listener"/> (all of them when not given) where they stand.</summary>
    public OpeningRoutes? RoutesFor(IAcousticWorld world, Vector3? listener = null)
    {
        var shared = _routes;
        if (shared != null) return shared;
        var map = world.Rooms;
        if (map == null) return null;
        long doors = DoorPoses(world, listener);
        System.Threading.Tasks.Task first;
        lock (_localRoutesLock)
        {
            var current = _localRoutes;
            if (current != null && ReferenceEquals(_localRoutesMap, map))
            {
                // Tiles arriving or leaving count as a door moving: the graph is rebuilt in the background,
                // the old one answering meanwhile.
                if (_localRoutesVersion != world.GeometryVersion) { _localRoutesVersion = world.GeometryVersion; _localRoutesDoors = ~doors; }
                if (_localRoutesDoors == doors || _localRoutesBuild is { IsCompleted: false }) return current;
                long now = OpenFPS.Sound.AudioClockStamps.StampMs(Clock);
                if (now - _localRoutesStartedAt < DoorRebuildSeconds * 1000) return current;
                _localRoutesStartedAt = now;
                _localRoutesDoors = doors;
                _localRoutesBuild = BackgroundWork.Run(Work, "Routes through openings", () =>
                {
                    var built = BuildLocalRoutes(world);
                    lock (_localRoutesLock)
                        if (ReferenceEquals(_localRoutesMap, map)) _localRoutes = built;
                });
                return current;
            }
            // A new map's graph, made once in the background. On a thread that places sounds the voices that
            // ask meanwhile are heard without the openings (200 ms on an open lot, more on the city): made
            // there, it held every source still that long. Anywhere else the asker waits for it.
            if (!ReferenceEquals(_firstRoutesMap, map))
            {
                _firstRoutesMap = map;
                long version = world.GeometryVersion;
                _firstRoutes = BackgroundWork.Run(Work, "First routes", () =>
                {
                    var built = BuildLocalRoutes(world);
                    lock (_localRoutesLock)
                    {
                        if (!ReferenceEquals(_firstRoutesMap, map)) return;
                        _localRoutes = built;
                        _localRoutesMap = map;
                        _localRoutesDoors = doors;
                        _localRoutesVersion = version;
                    }
                });
            }
            if (PlacementThread.IsCurrent) return null;
            first = _firstRoutes!;
        }
        PlacementThread.Heavy("Waiting for a map's routes through its openings");
        first.Wait();
        lock (_localRoutesLock)
            return ReferenceEquals(_localRoutesMap, map) ? _localRoutes : null;
    }

    /// <summary>The map whose first graph is being made or was, and the making.</summary>
    private object? _firstRoutesMap;
    private System.Threading.Tasks.Task? _firstRoutes;

    private OpeningRoutes BuildLocalRoutes(IAcousticWorld world)
    {
        PlacementThread.Heavy("A map's routes through its openings");
        return OpeningGraph.Build(world, AcousticBoxes.FromWorld(world),
                                  p => GetRegionAt(world, p), world.TerrainSolids(), Levers);
    }

    /// <summary>Where the door leaves near the listener stand, folded into one number.</summary>
    private static long DoorPoses(IAcousticWorld world, Vector3? listener)
    {
        long doors = 17;
        var leaves = _leaves ??= new List<DoorLeaf>();
        world.DoorLeaves(leaves);
        foreach (var leaf in leaves)
        {
            var p = leaf.Position; var q = leaf.Rotation;
            if (listener is { } l && Vector3.DistanceSquared(p, l) > DoorNearMetres * DoorNearMetres) continue;
            doors = doors * 31 + leaf.Id;
            doors = doors * 31 + (long)MathF.Round(p.X * 100f); doors = doors * 31 + (long)MathF.Round(p.Z * 100f);
            doors = doors * 31 + (long)MathF.Round(q.Y * 100f); doors = doors * 31 + (long)MathF.Round(q.W * 100f);
        }
        return doors;
    }

    /// <summary>Per thread: routes are asked for from the game thread and the worker at once.</summary>
    [ThreadStatic] private static List<DoorLeaf>? _leaves;

    /// <summary>
    /// The path work of a voice run once for the warm-up, its answer thrown away. Routes are never built
    /// here: a map's first graph made off the placement thread would change what the placement pass finds,
    /// so this asks only for the worker's graph or one already made.
    /// </summary>
    internal void WarmPath(IAcousticWorld world, Vector3 listenerPos, Vector3 sourcePos)
    {
        // The graph the placement pass would ask for: the worker's, or one already made. Never build one.
        var routes = _routes ?? _localRoutes;
        if (routes != null)
        {
            CalculateMainPath(world, -1, listenerPos, sourcePos, ListenerBody);
            return;
        }
        PathData(world, listenerPos, sourcePos, -1,
                 ListenerBody != AcousticConstants.GlobalRegionId ? ListenerBody : -1,
                 GetRegionAt(world, listenerPos), null);
    }

    private AcousticPathData CalculateMainPath(IAcousticWorld world, int entityId, Vector3 listenerPos, Vector3 sourcePos, int localPlayerId)
    {
        // The emitter and the local player are both left out of every ray, so occlusion is symmetric.
        int ignoreA = entityId != AcousticConstants.GlobalRegionId ? entityId : -1;
        int ignoreB = localPlayerId != AcousticConstants.GlobalRegionId ? localPlayerId : -1;
        // The region before the graph is asked for, as the local graph left it: a doorway's side belongs
        // to the graph the voice asks, not one built while it asks.
        int listenerRegion = GetRegionAt(world, listenerPos);
        var routes = RoutesFor(world, listenerPos);
        return PathData(world, listenerPos, sourcePos, ignoreA, ignoreB, listenerRegion, routes);
    }

    private AcousticPathData PathData(IAcousticWorld world, Vector3 listenerPos, Vector3 sourcePos,
                                      int ignoreA, int ignoreB, int listenerRegion, OpeningRoutes? routes)
    {
        var answer = OpenFPS.Acoustics.MainPath.Calculate(world, listenerPos, sourcePos, ignoreA, ignoreB, routes,
            p => p == listenerPos ? listenerRegion : GetRegionAt(world, p), Atmosphere.SpeedOfSound, Levers);
        var pathData = new AcousticPathData(answer.Occlusion, answer.ApparentPosition, answer.EffectiveDistance, 0f, 1f,
            answer.TransmissionBleed, answer.RegionId, answer.GainLow, answer.GainMid, answer.GainHigh);
        pathData.RoomGain = answer.RoomGain;
        (pathData.AirLowDb, pathData.AirMidDb, pathData.AirHighDb) = (answer.AirLowDb, answer.AirMidDb, answer.AirHighDb);
        return pathData;
    }

    /// <summary>
    /// The place a point is in, for sound: the smallest box that holds it, and in a doorway between two
    /// rooms, the room on its side (<see cref="Regions.RoomInOpening"/>), never the outdoors. Uses the graph
    /// already built, never builds one: the build asks this, about points outside every opening.
    /// </summary>
    public int GetRegionAt(IAcousticWorld world, Vector3 position)
        => OpenFPS.Acoustics.Regions.At(world, _routes ?? _localRoutes, position);

    /// <summary>The region a point is in by the boxes alone, leaving out named places: the room you are
    /// in, as a crossing between rooms is counted. A doorway is in none.</summary>
    public int GetRoomAt(IAcousticWorld world, Vector3 position) => AcousticRays.RegionAt(world, position);

    public AcousticPathData CalculateAcousticPath(IAcousticWorld world, int entityId, Vector3 listenerPos, Vector3 sourcePos)
        => CalculateMainPath(world, entityId, listenerPos, sourcePos, ListenerBody);

    /// <summary>The listener's own body, left out of every ray: the one the client says is theirs
    /// (ClientAudioSystem.OwnEntityId), not the first player found within 2 m of the ear, which with two
    /// people standing together could be the other one (S23). -1: none.</summary>
    public int ListenerBodyId { get; set; } = -1;

    private int ListenerBody => ListenerBodyId >= 0 ? ListenerBodyId : AcousticConstants.GlobalRegionId;
}
