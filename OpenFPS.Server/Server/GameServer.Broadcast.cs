// The broadcast: the world state, removals and the weather sent to every player.
using System.Diagnostics;
using System.Numerics;
using LiteNetLib;
using Serilog;
using Arch.Core;
using NetworkEntityState = OpenFPS.Common.Networking.EntityState;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Acoustics;
using OpenFPS.Sound;
using OpenFPS.Server.Core;
using OpenFPS.Server.Systems;
using OpenFPS.Geometry;

namespace OpenFPS.Server;

public partial class GameServer
{
    /// <summary>What a client could see last broadcast and cannot now: ghosts on its side until it is told,
    /// since everything else about an entity is additive.</summary>
    public static void CollectDeparted(HashSet<int> previouslyVisible, HashSet<int> visibleNow, List<int> into)
    {
        into.Clear();
        foreach (int id in previouslyVisible)
            if (!visibleNow.Contains(id)) into.Add(id);
    }

    /// <summary>Whether this broadcast sends an entity's definition again: asked for on its own map, or on none.</summary>
    private bool Resent(string mapId, int id) => _dirtyAudioBuffer.Contains((mapId, id)) || _dirtyAudioBuffer.Contains((null, id));

    /// <summary>
    /// What one tick's broadcast chooses from on a map: every entity with a collider, and every item,
    /// which has none and must still reach the client or its beacon has nothing to sound from. See
    /// docs/WORLD_STREAMING.md, "What the broadcast chooses from".
    /// </summary>
    internal static void GatherBroadcastCandidates(World world, List<(Entity Entity, bool Dynamic, bool Dirty)> into)
    {
        into.Clear();
        world.Query(new QueryDescription().WithAll<Transform, ColliderComponent>(), (Entity e, ref Transform t) =>
            into.Add((e, Moves(world, e), t.IsDirty)));
        world.Query(new QueryDescription().WithAll<Transform, ItemComponent>().WithNone<ColliderComponent>(), (Entity e, ref Transform t) =>
            into.Add((e, Moves(world, e), t.IsDirty)));
    }

    /// <summary>Sent every tick, unreliably: anything with a velocity, a player, and a carried thing (as a
    /// moved static it went reliably every tick and a lost packet held up everything behind it).</summary>
    internal static bool Moves(World world, Entity e)
        => world.Has<Velocity>(e) || world.Has<PlayerComponent>(e) || world.Has<HeldComponent>(e);

    /// <summary>Whether <paramref name="e"/> is something the player <paramref name="body"/> is part of: the
    /// composite they ride or drive (<paramref name="riding"/>) and its parts, a thing in their hands, or the
    /// thing they push.</summary>
    internal static bool Involved(World world, Entity e, Entity body, int riding)
    {
        if (riding >= 0 && (e.Id == riding || world.Has<ParentComponent>(e) && world.Get<ParentComponent>(e).ParentEntityId == riding))
            return true;
        if (world.Has<PushingComponent>(body) && world.Get<PushingComponent>(body).Thing == e.Id) return true;
        return world.Has<HeldComponent>(e) && world.Get<HeldComponent>(e).HolderEntityId == body.Id;
    }

    /// <summary>One message of the broadcast, to a session's socket, and to <see cref="Broadcasted"/> when a test watches.</summary>
    private void Deliver(NetPeer? peer, UserSession session, IMessage message, DeliveryMethod delivery)
    {
        Broadcasted?.Invoke(session, message);
        if (peer != null) _network.SendMessage(peer, message, delivery);
    }

    /// <summary>The per-tick states, which go out unreliably and split to fit a packet.</summary>
    private void DeliverStates(NetPeer? peer, UserSession session, ServerStateUpdate update)
    {
        Broadcasted?.Invoke(session, update);
        if (peer != null) _network.SendStateUpdate(peer, update, DeliveryMethod.Unreliable);
    }

    private void BroadcastWorldState(long tick)
    {
        _dirtyAudioBuffer.Clear();
        while (_dirtyAudioEntities.TryDequeue(out var resend)) _dirtyAudioBuffer.Add(resend);

        foreach (var mapEntry in _maps.GetAllMaps())
        {
            var world = mapEntry.Value.world;
            var grid = mapEntry.Value.grid;
            var sessionsInMap = _sessions.GetSessionsInMap(mapEntry.Key).ToList();
            if (sessionsInMap.Count == 0) goto ClearDirty;

            // One pass over the world for the map, then a cell index carrying each cell's widest reach:
            // each player asks only the cells that can reach them. docs/WORLD_STREAMING.md, "What the
            // broadcast chooses from".
            using (PerfProbe.Measure("server.broadcast.gather"))
                GatherBroadcastCandidates(world, _broadcastCandidates);
            if (!_perceptionGrids.TryGetValue(mapEntry.Key, out var perception))
                _perceptionGrids[mapEntry.Key] = perception = new PerceptionGrid();
            using (PerfProbe.Measure("server.broadcast.grid"))
                perception.Fill(world, _broadcastCandidates);
            PerfProbe.Count("server.broadcast.grid-cells", perception.Used.Count);
            var hearing = HearingFor(mapEntry.Key);
            // A map streamed in tiles: each client is sent the tiles near it, and only what stands in them.
            _maps.TryGetTiles(mapEntry.Key, out var tiles);
            bool anyResent = _dirtyAudioBuffer.Count > 0;
            _broadcastDefinitions.Clear();

            foreach (var session in sessionsInMap)
            {
                try
                {
                    if (session.Entity == Entity.Null) continue;
                    if (!world.IsAlive(session.Entity)) continue;
                    using var _sessionPerf = PerfProbe.Measure("server.broadcast.session");
                    var pPos = world.Get<Transform>(session.Entity).Position;
                    Vector3 ear = pPos + new Vector3(0f, PedestrianSpeech.EarHeight, 0f);
                    var peer = _network.GetPeer(session.ConnectionId);
                    if (peer == null && Broadcasted == null) continue;

                    // Whether the client's position is its own to predict, a seat's, or held still.
                    int riding = world.Has<OccupantComponent>(session.Entity)
                        ? world.Get<OccupantComponent>(session.Entity).RootEntityId : -1;
                    bool driving = riding >= 0 && world.Get<OccupantComponent>(session.Entity).Controls;
                    bool heldStill = world.Has<FrozenComponent>(session.Entity) || world.Has<DeadComponent>(session.Entity);
                    int pushing = world.Has<PushingComponent>(session.Entity) ? world.Get<PushingComponent>(session.Entity).Thing : -1;

                    _reusableBroadcast.Tick = tick;
                    _reusableBroadcast.LastProcessedSequenceId = session.LastProcessedSequenceId;
                    _reusableBroadcast.RidingEntityId = riding;
                    _reusableBroadcast.RidingControls = driving;
                    _reusableBroadcast.Held = heldStill;
                    _reusableBroadcast.PushingEntityId = pushing;
                    _reusableBroadcast.States.Clear();
                    _reliableBroadcast.Tick = tick;
                    _reliableBroadcast.LastProcessedSequenceId = session.LastProcessedSequenceId;
                    _reliableBroadcast.RidingEntityId = riding;
                    _reliableBroadcast.RidingControls = driving;
                    _reliableBroadcast.Held = heldStill;
                    _reliableBroadcast.PushingEntityId = pushing;
                    _reliableBroadcast.States.Clear();
                    _visibleDynamicBuffer.Clear();

                    if (tiles != null)
                        using (PerfProbe.Measure("server.broadcast.tiles"))
                            StreamTiles(peer, session, tiles, world, mapEntry.Value.lookup, pPos);

                    List<EntityDefinition>? newDefinitions = null;
                    void FlushDefinitions()
                    {
                        if (newDefinitions == null) return;
                        using (PerfProbe.Measure("server.broadcast.definition-send"))
                            Deliver(peer, session, new EntityDefinitionBatch { Definitions = newDefinitions }, DeliveryMethod.ReliableOrdered);
                        newDefinitions = null;
                    }

                    var scan = PerfProbe.Measure("server.broadcast.scan");
                    _broadcastSelected.Clear();
                    long cellsChecked = 0, itemsChecked = 0, wallsChecked = 0, definitionsCreated = 0;
                    using (PerfProbe.Measure("server.broadcast.reach"))
                    foreach (var cell in perception.Used)
                    {
                        cellsChecked++;
                        // A cell whose widest reach does not cover the player is skipped whole.
                        if (PerceptionGrid.DistanceToCell(cell, pPos) > cell.MaxReach) continue;
                        foreach (var item in cell.Items)
                        {
                            itemsChecked++;
                            var e = item.Entity;
                            bool isDynamic = item.Dynamic;
                            // Unmoved geometry this client already has: most of the city, settled by one lookup.
                            bool known = session.KnownEntities.Contains(e.Id);
                            if (!isDynamic && !item.Dirty && known && (!anyResent || !Resent(mapEntry.Key, e.Id))) continue;
                            // On a streamed map the map's own geometry is the tile streamer's to send.
                            if (!isDynamic && !known && tiles != null && tiles.IsTiled(e.Id)) continue;
                            // Removed earlier this tick: asking a dead entity anything throws and would skip
                            // this player's whole update.
                            if (!world.IsAlive(e)) continue;
                            float apart = Vector3.Distance(item.Position, pPos);
                            float reach = MathF.Max(Sight.RangeMetres, item.SoundReach);
                            if (apart > reach) continue;
                            if (apart > Sight.RangeMetres)
                            {
                                wallsChecked++;
                                long wallStart = PerfProbe.Enabled ? Stopwatch.GetTimestamp() : 0;
                                bool audible = Perception.EmitterAudible(hearing, e.Id, item.Position,
                                    item.SoundReach, ear, apart);
                                if (PerfProbe.Enabled) PerfProbe.Record("server.broadcast.walls", Stopwatch.GetTimestamp() - wallStart);
                                if (!audible) continue;
                            }
                            // ...and everything else only while it stands in a tile this client has.
                            if (tiles != null && e != session.Entity && !tiles.IsTiled(e.Id) && !tiles.IsGlobal(e.Id)
                                && !tiles.Holds(item.Position, session.Tiles.Levels)) continue;
                            _broadcastSelected.Add((e, isDynamic, item.Dirty));
                        }
                    }
                    PerfProbe.Count("server.broadcast.cells", cellsChecked);
                    PerfProbe.Count("server.broadcast.items", itemsChecked);
                    PerfProbe.Count("server.broadcast.wall-checks", wallsChecked);
                    PerfProbe.Count("server.broadcast.selected", _broadcastSelected.Count);

                    using (PerfProbe.Measure("server.broadcast.build"))
                    foreach (var (e, isDynamic, isDirty) in _broadcastSelected)
                    {
                        ref var t = ref world.Get<Transform>(e);
                        if (isDynamic) _visibleDynamicBuffer.Add(e.Id);

                        // The definition before the first state, once: KnownEntities keeps it to once.
                        bool isNew = session.KnownEntities.Add(e.Id);
                        bool defined = isNew || (anyResent && Resent(mapEntry.Key, e.Id));
                        // Into or out of a seat: the definition says which (EntityDefinition.RidingEntityId),
                        // or a body moving at a car's speed sounds as if it is running. Noticed here
                        // rather than at each of the many ways in and out of a seat.
                        int seatedIn = isDynamic && world.Has<OccupantComponent>(e) ? world.Get<OccupantComponent>(e).RootEntityId : -1;
                        if (isDynamic && !defined && session.SentStates.TryGetValue(e.Id, out var told) && told.Riding != seatedIn)
                            defined = true;
                        if (defined)
                        {
                            if (!_broadcastDefinitions.TryGetValue(e.Id, out var definition))
                            {
                                using (PerfProbe.Measure("server.broadcast.definitions"))
                                    definition = CreateDefinition(world, e);
                                _broadcastDefinitions[e.Id] = definition;
                                definitionsCreated++;
                            }
                            newDefinitions ??= new List<EntityDefinition>();
                            newDefinitions.Add(definition);
                            if (newDefinitions.Count >= EntityDefinitionBatch.Size) FlushDefinitions();
                        }

                        if (!isDynamic && !t.IsDirty && !isNew) continue;

                        var state = new NetworkEntityState {
                            EntityId = e.Id,
                            Transform = QuantizedTransform.FromTransform(t)
                        };
                        if (world.Has<Velocity>(e)) state.LinearVelocity = world.Get<Velocity>(e).Linear;
                        // A player's body: whether it stands, as its step left it (BodyState.Grounding). Nothing
                        // else on foot is stepped (walkers are placed on their paths), so nothing else says.
                        if (world.Has<PlayerComponent>(e))
                            state.Grounding = world.Get<PlayerComponent>(e).IsGrounded ? OpenFPS.Physics.Grounding.Grounded : OpenFPS.Physics.Grounding.Airborne;
                        // How hard it works its tyres, which only the server knows: from a velocity alone
                        // every car on a banked oval reads as sliding. See EntityState.TyreDemand.
                        if (_vehicles.TryGetTyreDemand(mapEntry.Key, e.Id, out float tyreDemand))
                            state.TyreDemand = NetworkEntityState.EncodeTyreDemand(tyreDemand);
                        // ...and a car somebody is driving, which is not traffic.
                        else if (world.Has<DriveComponent>(e))
                            state.TyreDemand = NetworkEntityState.EncodeTyreDemand(world.Get<DriveComponent>(e).TyreDemand);
                        // Each wheel: its load, slip, speed and the surface under it (WheelDynamics).
                        // A pushed thing's castors too, while it is held or rolling (BodyWorldSystem).
                        if (_vehicles.TryGetWheels(mapEntry.Key, e.Id, out var wheels) || DrivingSystem.TryGetWheels(world, e, out wheels)
                            || BodyWorldSystem.TryGetWheels(world, e, out wheels))
                            state.Wheels = wheels;
                        // A driven vehicle's horn, siren and indicator switches: nothing a listener can observe
                        // says a hand is on the horn.
                        if (isDynamic) state.Signals = VehicleSignals.WireBits(world, e);
                        // A patrol car in traffic has nobody's hand on its switch: its siren is what the
                        // server's own controller has it doing, the same for every client.
                        if (state.Signals == 0 && _vehicles.TryGetSiren(mapEntry.Key, e.Id, out var sirenMode) && sirenMode != SirenMode.Off)
                            state.Signals = VehicleSignalBits.Encode(manual: false, horn: false, sirenOn: true, sirenMode);
                        // Traffic's stop lamps, from how its driver is slowing it (VehicleSystem.StopLampsLit).
                        if (_vehicles.TryGetBraking(mapEntry.Key, e.Id, out bool trafficBraking) && trafficBraking)
                            state.Signals |= VehicleSignalBits.Brake;
                        // How hard a train or an aeroplane is working, which the server knows from driving it.
                        if (_rail.TryGetLever(mapEntry.Key, e.Id, out float lever) || _vehicles.TryGetLever(mapEntry.Key, e.Id, out lever))
                            state.Lever = StatePacking.EncodeLever(lever);

                        // A dynamic entity is corrected by the next tick, so unreliable; a moved static is
                        // never resent, so reliable, or a dropped packet leaves a wall where none was. A
                        // dynamic entity at rest goes only as a few repeats and a keep-alive a second
                        // (RestingStates): two thirds of the city.
                        if (isDynamic)
                        {
                            // A far moving thing goes less often (DistantMotion); what this player rides,
                            // drives or carries always goes every tick, however far its middle is.
                            float distance = session.DistantLessOften && !Involved(world, e, session.Entity, riding)
                                ? Vector3.Distance(t.Position, pPos) : 0f;
                            if (RestingStates.ShouldSend(session.SentStates, ref state, tick, force: defined || e == session.Entity, distance))
                                _reusableBroadcast.States.Add(state);
                            else PerfProbe.Count("server.broadcast.resting");
                            session.SentStates[e.Id].Riding = seatedIn;
                        }
                        else _reliableBroadcast.States.Add(state);
                    }
                    PerfProbe.Count("server.broadcast.definitions-created", definitionsCreated);

                    scan.Dispose();
                    FlushDefinitions();
                    PerfProbe.Count("server.broadcast.states", _reusableBroadcast.States.Count);
                    PerfProbe.Count("server.broadcast.reliable-states", _reliableBroadcast.States.Count);
                    var send = PerfProbe.Measure("server.broadcast.send");
                    // Static geometry is never evicted: the client's acoustic map is built from all of it.
                    CollectDeparted(session.VisibleDynamicEntities, _visibleDynamicBuffer, _removedBuffer);
                    // A thing just put down has stopped moving, not gone: removing it would blink its beacon
                    // out as it landed.
                    var lookup = mapEntry.Value.lookup;
                    for (int i = _removedBuffer.Count - 1; i >= 0; i--)
                        if (lookup.TryGetValue(_removedBuffer[i], out var put) && world.IsAlive(put)
                            && world.Has<ItemComponent>(put) && !world.Has<HeldComponent>(put))
                        {
                            session.VisibleDynamicEntities.Remove(_removedBuffer[i]);
                            _removedBuffer.RemoveAt(i);
                        }

                    if (_removedBuffer.Count > 0)
                    {
                        foreach (int goneId in _removedBuffer)
                        {
                            session.VisibleDynamicEntities.Remove(goneId);
                            session.KnownEntities.Remove(goneId);
                            session.SentStates.Remove(goneId);
                        }
                        Deliver(peer, session, new EntityRemoved { EntityIds = new List<int>(_removedBuffer) },
                            DeliveryMethod.ReliableOrdered);
                    }

                    foreach (int id in _visibleDynamicBuffer) session.VisibleDynamicEntities.Add(id);

                    if (_reusableBroadcast.States.Count > 0)
                        DeliverStates(peer, session, _reusableBroadcast);
                    if (_reliableBroadcast.States.Count > 0)
                        Deliver(peer, session, _reliableBroadcast, DeliveryMethod.ReliableOrdered);

                    int health = 0, maxHealth = 0;
                    if (world.Has<HealthComponent>(session.Entity))
                    {
                        var h = world.Get<HealthComponent>(session.Entity);
                        health = h.Current; maxHealth = h.Max;
                    }
                    int energy = world.Has<EnergyComponent>(session.Entity)
                        ? BodyEnergy.Percent(world.Get<EnergyComponent>(session.Entity).Kcal) : 100;
                    var stats = GetMaterialUnderPlayer(world, grid, pPos);
                    // The gun in your hands, which the client's keys need: Enter fires only a gun,
                    // and R reloads one.
                    var held = CombatService.Held(world, session.Entity, mapEntry.Value.lookup);
                    // Sent only when something in it changes; reliable, so the change cannot be lost.
                    var statsNow = new StatsUpdate {
                        Health = health, MaxHealth = maxHealth,
                        CurrentMaterial = stats.matType, CurrentVariant = stats.variant,
                        HeldWeaponId = held.WeaponId, HeldRounds = held.Rounds, HeldScopeId = held.ScopeId,
                        // A body over the shoulder slows you, and the client predicts the same pace.
                        SpeedLimit = HandsService.SpeedLimit(world, session.Entity, mapEntry.Value.lookup),
                        Energy = energy,
                    };
                    if (!SameStats(session.LastStats, statsNow))
                    {
                        Deliver(peer, session, statsNow, DeliveryMethod.ReliableOrdered);
                        session.LastStats = statsNow;
                    }
                    send.Dispose();
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "BroadcastWorldState: Error broadcasting to session {User}. Skipping.", session.Username);
                }
            }

            ClearDirty:
            world.Query(new QueryDescription().WithAll<Transform>(), (ref Transform t) => { t.IsDirty = false; });
        }
    }

    /// <summary>Whether two stats updates say the same thing, field for field.</summary>
    internal static bool SameStats(StatsUpdate? a, StatsUpdate b)
        => a != null && a.Health == b.Health && a.MaxHealth == b.MaxHealth
           && a.CurrentMaterial == b.CurrentMaterial && a.CurrentVariant == b.CurrentVariant
           && a.HeldWeaponId == b.HeldWeaponId && a.HeldRounds == b.HeldRounds && a.HeldScopeId == b.HeldScopeId
           && a.SpeedLimit == b.SpeedLimit && a.Energy == b.Energy;

    private (string matType, string variant) GetMaterialUnderPlayer(World world, SpatialGrid<Entity> grid, Vector3 pos)
    {
        float groundY = PhysicsUtils.GetGroundHeight(world, grid, pos, out string floorMat);
        return (floorMat ?? "Generic", "0");
    }

    /// <summary>Tells every session on a map that an entity is gone, and forgets it for them. Anything that
    /// destroys an entity must call it: every other message is additive, and without this the entity
    /// stays on every client, occluding and answering scans.</summary>
    public void BroadcastRemoval(string mapId, int entityId) => BroadcastEntityRemoved(mapId, entityId);

    private void BroadcastEntityRemoved(string mapId, int entityId)
    {
        foreach (var other in _sessions.GetSessionsInMap(mapId))
        {
            other.VisibleDynamicEntities.Remove(entityId);
            other.SentStates.Remove(entityId);
            if (!other.KnownEntities.Remove(entityId)) continue;
            SendToSession(other, new EntityRemoved { EntityIds = new List<int> { entityId } });
        }
    }

    /// <summary>
    /// Sends the world state to every graphical session, built per map: the weather is global, but air
    /// pressure and the air-absorption multiplier are the map's. Leave <c>AirAbsorptionMultiplier</c>
    /// unset and it arrives as 0, and the client's guard turns air absorption off.
    /// </summary>
    public void BroadcastEnvironment()
    {
        var perMap = new Dictionary<string, WorldStateUpdate>();
        // One moment for every map: the wind's eddies are the server's, not a map's.
        double clock = Clock.WorldTime;
        var travel = _environment.WindTravel;

        foreach (var session in _sessions.GetAllSessions())
        {
            if (session.IsTextClient) continue; // nothing to render it with

            if (!perMap.TryGetValue(session.CurrentMapId, out var update))
            {
                var atmosphere = _maps.TryGetMapData(session.CurrentMapId, out var mapData)
                    ? MapAtmosphere.Of(mapData)
                    : MapAtmosphere.Default;

                var state = _environment.GetStateForMap(atmosphere);
                var falling = _environment.PrecipitationFor(state);
                update = new WorldStateUpdate {
                    GameTime = state.GameTime,
                    Temperature = state.Temperature, Humidity = state.Humidity,
                    AirPressure = state.AirPressure, AirAbsorptionMultiplier = state.AirAbsorptionMultiplier,
                    WindVelocity = state.WindVelocity,
                    WindGustiness = state.WindGustiness, PrecipitationIntensity = state.PrecipitationIntensity,
                    WindClock = clock, WindTravelEast = travel.East, WindTravelNorth = travel.North,
                    RainRateMmPerHour = falling.RateMmPerHour,
                    PrecipitationKind = (int)falling.Kind,
                    RainMedianDropMm = falling.MedianDropMm,
                    HailDiameterMm = falling.HailMm,
                    RoadWater = RoadWaterSystem.WaterOf(session.CurrentMapId)?.Save(),
                    GroundWater = _maps.GroundWater.WaterOf(session.CurrentMapId)?.Save(),
                    DayOfYear = state.DayOfYear,
                    Snow = SnowSystem.PackOf(session.CurrentMapId)?.Save(),
                };
                perMap[session.CurrentMapId] = update;
            }

            SendToSession(session, update);
        }
    }
}
