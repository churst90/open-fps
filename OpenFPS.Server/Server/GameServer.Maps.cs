// Maps to players: manifests, map data, tile streaming, moving between maps and arriving.
using System.Diagnostics;
using System.Numerics;
using LiteNetLib;
using Serilog;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Server.Core;
using OpenFPS.Server.Systems;
using OpenFPS.Geometry;
using static OpenFPS.Common.PhysicsConstants;

namespace OpenFPS.Server;

public partial class GameServer
{
    /// <summary>A player into a frame of the world, stood where they arrive.</summary>
    private void ArriveInWorld(UserSession session, string mapId, Vector3 at)
    {
        session.ArriveAt = (mapId, at, true);
        MoveToMap(session, mapId);
    }

    /// <summary>The map a session is on, described: what the client clears its world for and answers with
    /// a MapDataRequest. Internal so a test can start a join without a socket (the <see cref="Sent"/> hook).</summary>
    internal void SendManifest(UserSession session)
    {
        string mapId = session.CurrentMapId;
        if (!_maps.TryGetMap(mapId, out var world, out var mapSize, out var _, out var _))
        {
            Log.Error("Login for {User}: map '{Map}' is not loaded; no manifest sent.", session.Username, mapId);
            SendToSession(session, new TextEvent { Text = $"Map '{mapId}' is not loaded on this server." });
            return;
        }

        // The world editor's changed models first, at this map's pins or else current: every one is sent,
        // so a model pinned on the map just left is put back.
        foreach (var model in Models.UpdatesFor(_maps.Overlays?.Get(mapId).Pins)) SendToSession(session, model);

        int staticCount = 0;
        bool streamed = _maps.TryGetTiles(mapId, out var tiles);
        if (streamed)
        {
            // The count the client waits for: the tiles round where they will stand (worked out again,
            // with its own detail setting, when the data is asked for).
            var probe = new TileInterest { Radii = session.Tiles.Radii };
            staticCount = TileStreamer.Begin(probe, tiles, ArrivalPoint(session, mapId)).Count;
        }
        else world.Query(new QueryDescription().WithAll<Transform>(), (Entity e, ref Transform t) => {
            if (!world.Has<PlayerComponent>(e) && !world.Has<Velocity>(e)) staticCount++;
        });

        var manifest = new MapManifest
        {
            MapName = mapId,
            Checksum = _maps.GetMapChecksum(mapId),
            WorldSize = mapSize,
            ExpectedEntityCount = staticCount,
            SpawnPoint = new Transform { Position = new Vector3(0, 5, 0) },
            MapMin = new Vector3(-50, 0, -50),
            MapMax = new Vector3(50, 20, 50),
            TileMetres = streamed ? tiles.TileMetres : 0f,
            DoorRenderKeys = OpenFPS.Server.Systems.DoorSystem.RenderKeys(world),
        };

        if (_maps.TryGetMapData(mapId, out var mapData))
        {
            manifest.VoxelResolution = mapData.VoxelResolution;
            manifest.OcclusionFloor = mapData.OcclusionFloor;
            manifest.SpawnPoint = new Transform { Position = mapData.SpawnPoint.Position, Rotation = mapData.SpawnPoint.Rotation };
            manifest.MinimumY = mapData.MinimumY;
            manifest.OwnerId = mapData.OwnerId ?? "";
            manifest.IsPublic = mapData.IsPublic;
            manifest.MapMin = mapData.MinBound;
            manifest.MapMax = mapData.MaxBound;
            manifest.PlayMin = mapData.WalkMin;
            manifest.PlayMax = mapData.WalkMax;
            manifest.Gravity = mapData.Gravity;
            manifest.BeaconPolicy = mapData.BeaconPolicy == null ? Array.Empty<string>()
                : mapData.BeaconPolicy.Select(kv => $"{kv.Key}={kv.Value}").ToArray();
            manifest.Temperature = mapData.Temperature;
            manifest.Humidity = mapData.Humidity;
            manifest.AirPressure = mapData.AirPressure;
            manifest.AirAbsorptionMultiplier = mapData.AirAbsorptionMultiplier;
        }
        if (World != null && World.TryGetFrame(mapId, out var frame))
        {
            manifest.IsWorld = true;
            manifest.WorldZone = frame.Origin.Zone;
            manifest.WorldNorth = frame.Origin.North;
            manifest.FrameEasting = frame.Origin.Easting;
            manifest.FrameNorthing = frame.Origin.Northing;
            manifest.FrameBaseY = frame.BaseY;
        }
        else
        {
            Log.Warning("Login for {User}: no authored data for map '{Map}'; sending defaults.", session.Username, mapId);
        }

        session.AwaitingMapData = true;
        SendToSession(session, manifest);
        Log.Information("Manifest sent to {User}. Waiting for data request or ready.", session.Username);
    }

    private void HandleMapDataRequest(NetPeer peer, MapDataRequest request)
    {
        if (!_sessions.TryGetSession(peer.Id, out var session)) return;
        MapDataAsked(session, request);
    }

    /// <summary>A client asking for the map's data, as it does once after each manifest.</summary>
    internal void MapDataAsked(UserSession session, MapDataRequest request)
    {
        // Each asking sends the whole map; a client asks once per manifest.
        if (!session.AwaitingMapData)
        {
            _dispatcher.Limits.Abuse.Note(session.Username, "mapdata", "asked for map data with no manifest outstanding");
            return;
        }
        session.AwaitingMapData = false;
        if (request.FullDetailMetres > 0f || request.FarMetres > 0f)
            session.Tiles.Radii = StreamRadii.Clamp(request.FullDetailMetres, request.FarMetres);
        // On the world the join waits, on the loading screen, for the tiles round where they will stand.
        if (World != null && World.Hold(session, ArrivalPoint(session, session.CurrentMapId),
                                        () => SendMapData(session, request), (done, total, speak) => SayWorldLoading(session, done, total, speak)))
            return;
        SendMapData(session, request);
    }

    /// <summary>How far the building of the world round an arriving player has got: on the loading screen,
    /// said aloud when <paramref name="speak"/>; to a text session, only what is said.</summary>
    private void SayWorldLoading(UserSession session, int done, int total, bool speak)
    {
        string text = done >= total ? "The world is built round you." : $"Building the world: {done} of {total} tiles.";
        if (_mudGateway?.IsMudConnection(session.ConnectionId) != true)
            SendToSession(session, new WorldLoading { Done = done, Total = total, Text = text, Speak = speak });
        else if (speak) SendToSession(session, new TextEvent { Text = text });
    }

    /// <summary>
    /// The map's fixed entities, in batches, then MapLoadComplete: the whole map, or on a map streamed in
    /// tiles, the tiles round where the player will arrive (TileStreamer), and a TileStreamUpdate saying
    /// which. Runs on the tick thread (the dispatcher's). Internal so a test can drive a join without a
    /// socket: the messages go through <see cref="SendToSession"/> and its <see cref="Sent"/> hook.
    /// </summary>
    internal void SendMapData(UserSession session, MapDataRequest request)
    {
        // Only the map you are on, or a private map's layout goes to somebody it refuses at the door.
        if (!string.Equals(request.MapName, session.CurrentMapId, StringComparison.OrdinalIgnoreCase)) return;
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out var _, out var _, out var lookup)) return;
        var started = Stopwatch.StartNew();

        // The client cleared its world on the manifest; the record of what it knows starts over with it.
        session.KnownEntities.Clear();
        session.VisibleDynamicEntities.Clear();
        session.SentStates.Clear();
        session.LastStats = null;
        var keepRadii = session.Tiles.Radii;
        session.Tiles.Reset();
        session.Tiles.Radii = keepRadii;

        long bytes = 0;
        bool streamed = _maps.TryGetTiles(session.CurrentMapId, out var tiles);
        if (!streamed)
        {
            var cache = StaticMapCacheFor(session.CurrentMapId, world);
            Log.Information("Streaming {Count} entities to {User}...", cache.EntityIds.Length, session.Username);
            foreach (int id in cache.EntityIds) session.KnownEntities.Add(id);
            foreach (var pack in cache.Packs)
                bytes += SendCounted(session, pack, NetworkService.MapStreamChannel);
            Log.Information("Join of {Map} for {User}: {Count} entities, {KB:F0} KB, {Ms} ms.",
                             session.CurrentMapId, session.Username, cache.EntityIds.Length, bytes / 1024.0, started.ElapsedMilliseconds);
            bytes += SendCounted(session, RoadsFor(session.CurrentMapId), NetworkService.MapStreamChannel);
            SendToSession(session, new MapLoadComplete(), channel: NetworkService.MapStreamChannel);
            return;
        }

        if (request.FullDetailMetres > 0f || request.FarMetres > 0f)
            session.Tiles.Radii = StreamRadii.Clamp(request.FullDetailMetres, request.FarMetres);
        var ids = TileStreamer.Begin(session.Tiles, tiles, ArrivalPoint(session, session.CurrentMapId));
        var staticEntities = new List<Entity>(ids.Count);
        foreach (int id in ids)
            if ((lookup.TryGetValue(id, out var e) || tiles.TryGetGlobal(id, out e)) && world.IsAlive(e)) staticEntities.Add(e);

        Log.Information("Streaming {Count} entities to {User}...", staticEntities.Count, session.Username);

        // In batches: one reliable message per definition made the load wait on round trips.
        var batch = new EntityDefinitionBatch();
        foreach (var e in staticEntities)
        {
            batch.Definitions.Add(TileStreamer.Definition(world, e, tiles, session.Tiles));
            session.KnownEntities.Add(e.Id);
            if (batch.Definitions.Count < EntityDefinitionBatch.Size) continue;
            bytes += SendCounted(session, EntityDefinitionPack.Pack(batch), NetworkService.MapStreamChannel);
            batch = new EntityDefinitionBatch();
        }
        if (batch.Definitions.Count > 0) bytes += SendCounted(session, EntityDefinitionPack.Pack(batch), NetworkService.MapStreamChannel);

        bytes += SendCounted(session, TileStreamer.Snapshot(session.Tiles, tiles, staticEntities.Count), NetworkService.MapStreamChannel);
        session.Tiles.DefinitionsSent = staticEntities.Count;
        session.Tiles.BytesSent = bytes;
        int full = session.Tiles.Levels.Count(kv => kv.Value == TileDetail.Full);
        Log.Information("Join of {Map} for {User}: {Full} full and {Coarse} coarse tile(s) of {All} ({FullM:F0} m and {FarM:F0} m), "
                      + "{Count} of {Total} entities, {KB:F0} KB, {Ms} ms.",
                        session.CurrentMapId, session.Username, full, session.Tiles.Levels.Count - full, tiles.Tiles.Count(),
                        session.Tiles.Radii.FullMetres, session.Tiles.Radii.FarMetres,
                        staticEntities.Count, tiles.TiledCount + tiles.Global.Count, bytes / 1024.0, started.ElapsedMilliseconds);
        bytes += SendCounted(session, RoadsFor(session.CurrentMapId), NetworkService.MapStreamChannel);
        SendToSession(session, new MapLoadComplete(), channel: NetworkService.MapStreamChannel);
    }

    private sealed class StaticMapCache
    {
        public long GeometryVersion, DefinitionVersion, ContentVersion;
        public int[] EntityIds = Array.Empty<int>();
        public List<EntityDefinitionPack> Packs = new();
    }

    private StaticMapCache StaticMapCacheFor(string mapId, World world)
    {
        long geometry = _maps.SoundGeometryVersion(mapId);
        long content = _maps.ContentVersion(mapId);
        if (_staticMapCaches.TryGetValue(mapId, out var cached)
            && cached.GeometryVersion == geometry
            && cached.DefinitionVersion == _definitionVersion
            && cached.ContentVersion == content)
        {
            return cached;
        }
        var entities = EntityDefinitionFactory.StaticEntities(world);
        var ids = new int[entities.Count];
        var packs = new List<EntityDefinitionPack>();
        var batch = new EntityDefinitionBatch();
        for (int i = 0; i < entities.Count; i++)
        {
            var e = entities[i];
            ids[i] = e.Id;
            batch.Definitions.Add(CreateDefinition(world, e));
            if (batch.Definitions.Count < EntityDefinitionBatch.Size) continue;
            packs.Add(EntityDefinitionPack.Pack(batch));
            batch = new EntityDefinitionBatch();
        }
        if (batch.Definitions.Count > 0) packs.Add(EntityDefinitionPack.Pack(batch));
        cached = new StaticMapCache
        {
            GeometryVersion = geometry,
            DefinitionVersion = _definitionVersion,
            ContentVersion = content,
            EntityIds = ids,
            Packs = packs,
        };
        _staticMapCaches[mapId] = cached;
        return cached;
    }

    /// <summary>The map's roads, junctions, level crossings and drivable tracks, for a driver's cues.</summary>
    internal MapRoads RoadsFor(string mapId)
    {
        _maps.TryGetMapData(mapId, out var map);
        // A server built without its systems (the tests' rig) has no crossings: the roads go without them.
        var data = MapRoadsBuilder.Build(map, _crossings?.Rails(mapId) ?? Array.Empty<CrossingRails>());
        return new MapRoads { MapName = mapId, Json = data.IsEmpty ? "" : data.ToJson() };
    }

    /// <summary>
    /// Where a player arriving on a map will stand: the spot a teleport named, else where they left it
    /// if that is still somewhere to stand, else its spawn. The same choice <see cref="HandlePlayerReady"/>
    /// makes, asked earlier so a streamed map can send the tiles round it first.
    /// </summary>
    internal Vector3 ArrivalPoint(UserSession session, string mapId)
    {
        if (session.ArriveAt is { } arrive && arrive.MapId.Equals(mapId, StringComparison.OrdinalIgnoreCase)) return arrive.At;
        if (_store != null) return _store.Arrival(mapId, session.Saved, out _).At.Position;
        return _maps.GetSpawnPoint(mapId).Position;
    }

    /// <summary>A message to a session as <see cref="SendToSession"/> sends it, and its size on the wire
    /// (0 with no socket).</summary>
    private int SendCounted(UserSession session, IMessage message, byte channel = 0)
    {
        Sent?.Invoke(session, message);
        var peer = _network.GetPeer(session.ConnectionId);
        if (peer != null)
        {
            using (PerfProbe.Measure(channel == NetworkService.MapStreamChannel ? "server.broadcast.stream-send" : "server.broadcast.message-send"))
                return _network.SendMessage(peer, message, DeliveryMethod.ReliableOrdered, channel);
        }
        _mudGateway?.TrySend(session.ConnectionId, message);
        return 0;
    }

    /// <summary>
    /// /detail: how far round this player a streamed map is sent in full and in its coarse layer. Takes
    /// effect at the next tick (TileStreamer). Returns what is now in force, to be said.
    /// </summary>
    public string SetStreamRadii(UserSession session, StreamRadii? asked)
    {
        if (asked is { } r)
        {
            session.Tiles.Radii = StreamRadii.Clamp(r.FullMetres, r.FarMetres);
            session.Tiles.Stale = true;
        }
        var now = session.Tiles.Radii;
        string what = $"World detail: everything to {UnitWords.Distance(now.FullMetres, session.Units, 0)}, buildings and roads to {UnitWords.Distance(now.FarMetres, session.Units, 0)}.";
        return _maps.TryGetTiles(session.CurrentMapId, out _) ? what : what + " This map is sent whole, so it applies on maps that stream.";
    }

    internal void HandlePlayerReady(int connectionId)
    {
        if (!_sessions.TryGetSession(connectionId, out var session)) return;
        if (session.Entity != Entity.Null) return; // already in the world
        string mapId = session.CurrentMapId;
        if (!_maps.TryGetMap(mapId, out var world, out var _, out var _, out var _))
        {
            Log.Error("Player {User} sent ready for map '{Map}', which is not loaded.", session.Username, mapId);
            return;
        }

        _commandBuffer.Enqueue(() => {
            // Checked again here, where it counts: two 'ready's in one tick, or a 'ready' that raced a
            // change of map, would otherwise put a second body in the world.
            if (session.Entity != Entity.Null || session.CurrentMapId != mapId) return;
            // Where they were on this map when they last left it, if that is still somewhere to stand;
            // the map's spawn if not, or if they have never been here.
            bool remembered = false;
            var (spawnPoint, spawnYaw) = _store != null
                ? _store.Arrival(mapId, session.Saved, out remembered)
                : (_maps.GetSpawnPoint(mapId), 0f);
            // Sent here by a teleporter (or anything else that names the spot): there, once.
            bool teleported = false;
            if (session.ArriveAt is { } arrive && arrive.MapId.Equals(mapId, StringComparison.OrdinalIgnoreCase))
            {
                spawnPoint.Position = arrive.At;
                teleported = arrive.Teleported;
                remembered = false;
            }
            session.ArriveAt = null;
            while (session.InputQueue.TryDequeue(out _)) { }
            session.GroundProbe.Invalidate();
            session.Entity = world.Create();
            world.Add(session.Entity, new PlayerComponent { 
                    ConnectionId = connectionId, 
                    Username = session.Username, 
                    Role = session.Role,
                    Yaw = spawnYaw,
                    Pitch = 0,
                    // Born wearing its team, so the first definition anybody is sent already says it.
                    Team = Teams?.NameOf(session.Username) ?? "",
                });
            world.Add(session.Entity, EntityType.Player);
            world.Add(session.Entity, spawnPoint);
            world.Add(session.Entity, new Velocity { Linear = Vector3.Zero });
            world.Add(session.Entity, new NameComponent { Name = session.Username });
            world.Add(session.Entity, new InventoryComponent { ItemEntityIds = new List<int>() });
            world.Add(session.Entity, new HealthComponent { Current = 100, Max = 100 });
            // A day's food, until the store says what they left with (PlayerStore.Arrive).
            world.Add(session.Entity, new EnergyComponent(BodyEnergy.StoreKcal));
            // What they are made of, for whatever meets them: a body, not the floor they stand on.
            world.Add(session.Entity, new MaterialComponent { Material = PhysicsConstants.PersonMaterial });
            world.Add(session.Entity, new ColliderComponent { Shape = ColliderShape.Cylinder, Size = new Vector3(PlayerRadius * 2, PlayerHeight, PlayerRadius * 2), IsSolid = true });

            // The one registration path: lookup, spatial index, dirty flag.
            _maps.IndexEntity(mapId, session.Entity);
            // Health as it was, and the things they were carrying, back in their hands and on their back.
            _store?.Arrive(session, mapId, world, session.Entity);
            if (remembered) Log.Information("{User} is back where they left {Map}.", session.Username, mapId);
            if (world.Has<DeadComponent>(session.Entity))
            {
                double left = world.Get<DeadComponent>(session.Entity).DiedAt + CombatService.PlayerRespawnSeconds - Clock.Now;
                SendToSession(session, new TextEvent { Text = $"You are dead. You come back in {Math.Max(1, Math.Ceiling(left)):0} seconds." });
            }

            var t = world.Get<Transform>(session.Entity);
            SendToSession(session, new PlayerSpawned { EntityId = session.Entity.Id, SpawnTransform = t });
            if (teleported) EmitWorldAudio(mapId, session.Entity.Id, Teleporter.Arrive, Teleporter.Sound(Teleporter.Arrive, t.Position));
            // Once per session: a change of map spawns you again, and the MOTD is a greeting.
            if (!session.Welcomed && ReadMotd() is { Length: > 0 } motd)
                SendToSession(session, new ChatMessage { Sender = "Server", Text = motd, Channel = ChatChannel.Server });
            session.Welcomed = true;
            Log.Information("Spawned player {User} as Entity {Id}", session.Username, session.Entity.Id);
        });
    }

    /// <summary>
    /// Moves a player to another loaded map, at its spawn or where they last left it. Queued for the tick
    /// thread. The old body leaves its seat, is stored with what it carried (which comes along) and is
    /// destroyed; what the client was sent is forgotten, and the new map goes out as at login. Access is
    /// the caller's to check (<see cref="DiscoveryService.CanEnter"/>).
    /// </summary>
    public void MoveToMap(UserSession session, string mapId, Action<IMessage>? reply = null)
    {
        EnqueueCommand(() => MoveToMapNow(session, mapId, reply));
    }

    private void MoveToMapNow(UserSession session, string mapId, Action<IMessage>? reply)
    {
        void Say(string text)
        {
            var message = new TextEvent { Text = text };
            if (reply != null) reply(message); else SendToSession(session, message);
        }

        if (!_maps.TryGetMap(mapId, out _, out _, out _, out _))
        {
            Say($"There is no map called {mapId} on this server.");
            return;
        }
        string from = session.CurrentMapId;
        if (from.Equals(mapId, StringComparison.OrdinalIgnoreCase) && session.Entity != Entity.Null)
        {
            Say($"You are already on {_maps.DisplayName(mapId)}.");
            return;
        }

        LeaveWorld(session);

        session.CurrentMapId = mapId;
        _maps.Arrived(mapId);
        session.Tiles.Reset();
        session.KnownEntities.Clear();
        session.VisibleDynamicEntities.Clear();
        session.SentStates.Clear();
        session.LastStats = null;
        while (session.InputQueue.TryDequeue(out _)) { }
        session.InputBudget = 0;
        session.InputCredit = 0;
        session.GroundProbe.Invalidate();
        session.Build.Reset();

        Log.Information("{User} moved from map '{From}' to '{To}'.", session.Username, from, mapId);

        foreach (var other in _sessions.GetSessionsInMap(from))
            if (other.ConnectionId != session.ConnectionId)
                SendToSession(other, new ChatMessage { Sender = "Server", Text = $"{session.Username} left for {_maps.DisplayName(mapId)}.", Channel = ChatChannel.Server });
        foreach (var other in _sessions.GetSessionsInMap(mapId))
            if (other.ConnectionId != session.ConnectionId)
                SendToSession(other, new ChatMessage { Sender = "Server", Text = $"{session.Username} arrived from {_maps.DisplayName(from)}.", Channel = ChatChannel.Server });

        Say($"Travelling to {_maps.DisplayName(mapId)}.");

        var peer = _network.GetPeer(session.ConnectionId);
        if (peer != null) SendManifest(session);
        // A text session has nothing to load, but on the world it waits for the ground round it all the same.
        else if (World == null || !World.Hold(session, ArrivalPoint(session, mapId), () => HandlePlayerReady(session.ConnectionId),
                                              (done, total, speak) => SayWorldLoading(session, done, total, speak)))
            HandlePlayerReady(session.ConnectionId);
    }

    /// <summary>One tick of the tile streamer for one player (TileStreamer.Update), with what it sends
    /// counted and each finished set of tiles logged.</summary>
    private void StreamTiles(NetPeer? peer, UserSession session, MapTiles tiles, World world,
                             Dictionary<int, Entity> lookup, Vector3 at)
    {
        TileStreamer.Update(session, tiles, world, lookup, at, message =>
        {
            Broadcasted?.Invoke(session, message);
            int bytes;
            using (PerfProbe.Measure("server.broadcast.stream-send"))
                bytes = peer != null ? _network.SendMessage(peer, message, DeliveryMethod.ReliableOrdered, NetworkService.MapStreamChannel) : 0;
            session.Tiles.BytesSent += bytes;
            session.Tiles.BytesSinceUpdate += bytes;
            if (message is not TileStreamUpdate update) return;
            int full = 0, coarse = 0, dropped = 0;
            foreach (var tile in update.Tiles)
                if (tile.Detail == TileDetail.Full) full++; else if (tile.Detail == TileDetail.Coarse) coarse++; else dropped++;
            Log.Information("Tiles for {User} at ({X:F0}, {Z:F0}): {Full} now full, {Coarse} now coarse, {Dropped} dropped; "
                          + "{Defs} definitions, {Removed} removed, {KB:F0} KB. Holding {Held} tile(s).",
                            session.Username, at.X, at.Z, full, coarse, dropped, update.Definitions, update.Removed,
                            session.Tiles.BytesSinceUpdate / 1024.0, session.Tiles.Levels.Count);
            session.Tiles.BytesSinceUpdate = 0;
        });
    }
}
