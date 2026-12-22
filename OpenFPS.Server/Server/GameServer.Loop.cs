// The server's loop: the tick and its stages, health, autosave and map weather.
using System.Diagnostics;
using LiteNetLib;
using Serilog;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Server.Core;
using OpenFPS.Server.Systems;
using OpenFPS.Geometry;
using OpenFPS.Environment;
using OpenFPS.Sound;
using static OpenFPS.Common.PhysicsConstants;

namespace OpenFPS.Server;

public partial class GameServer
{
    /// <summary>Caps banked simulation time: the accumulator to keep, and how many ticks were thrown away
    /// (<see cref="RunLoop"/> says why they must be).</summary>
    public static double ClampAccumulatorMs(double accumulatorMs, out int droppedTicks)
    {
        const double maxMs = MaxCatchUpTicks * TickTimeMs;
        if (accumulatorMs <= maxMs) { droppedTicks = 0; return accumulatorMs; }
        droppedTicks = (int)((accumulatorMs - maxMs) / TickTimeMs);
        return maxMs;
    }

    private void RunLoop()
    {
        var stopwatch = Stopwatch.StartNew();
        double accumulator = 0;
        _healthSinceUtc = DateTime.UtcNow;

        while (_isRunning)
        {
            double elapsed = stopwatch.Elapsed.TotalMilliseconds;
            stopwatch.Restart();
            accumulator += elapsed;

            // A GC pause or a suspended host banks any amount of time. Run back to back, the catch-up teleports
            // players and banks more time itself: drop the excess.
            double banked = accumulator;
            accumulator = ClampAccumulatorMs(accumulator, out int droppedTicks);

            _network.PollEvents();
            if (banked > accumulator) FellBehind((float)((banked - accumulator) / 1000.0), droppedTicks);
            // The network is read before each tick, so an input is not held over a catch-up; the world is sent
            // after the last, since the ticks before it would be overwritten before the client used them.
            int due = (int)(accumulator / TickTimeMs);
            for (int i = 0; i < due; i++)
            {
                if (i > 0) _network.PollEvents();
                Update(_currentTick++, broadcast: i == due - 1);
                accumulator -= TickTimeMs;
            }

            // Costs nothing unless OPENFPS_PROFILE=1; see PerfProbe.
            PerfProbe.ReportIfDue(TimeSpan.FromSeconds(30), line => Log.Information("{Perf}", line));
            // A connected client's voice is relayed as it is polled, so the loop looks every millisecond. With nobody
            // connected it sleeps until the next tick: an empty server woke a thousand times a second for nothing.
            Thread.Sleep(_network.HasPeers ? 1 : Math.Max(1, (int)(TickTimeMs - accumulator - stopwatch.Elapsed.TotalMilliseconds)));
        }
    }

    internal static string HealthLine(int players, long ticks, double meanMs, double worstMs,
                                      long droppedTicks, long droppedInputs, int faults,
                                      int awakeMaps, int maps)
        => $"Health: {players} player(s) online; tick mean {meanMs:F2} ms, worst {worstMs:F2} ms over {ticks} ticks; "
         + $"drops {droppedTicks} loop tick(s), {droppedInputs} input(s); {faults} fault(s); "
         + $"maps {awakeMaps}/{maps} awake.";

    private void RecordHealthTick(long elapsedTicks)
    {
        double ms = elapsedTicks * 1000.0 / Stopwatch.Frequency;
        _healthTicks++;
        _healthTotalMs += ms;
        if (ms > _healthWorstMs) _healthWorstMs = ms;
    }

    private void MaybeLogHealth(DateTime nowUtc)
    {
        if (nowUtc - _healthSinceUtc < HealthEvery) return;
        int awake = 0, maps = 0;
        if (_maps is not null)
            foreach (var map in _maps.GetAllMaps())
            {
                maps++;
                if (!_sleep.IsAsleep(map.Key)) awake++;
            }
        int faultsNow = _faults.FaultCount;
        int faults = faultsNow - _healthFaultsSeen;
        _healthFaultsSeen = faultsNow;
        double mean = _healthTicks > 0 ? _healthTotalMs / _healthTicks : 0;
        Log.Information("{Health}", HealthLine(_sessions.Count, _healthTicks, mean, _healthWorstMs,
                                               _healthDroppedTicks, _healthDroppedInputs, faults, awake, maps));
        _healthTicks = 0;
        _healthTotalMs = _healthWorstMs = 0;
        _healthDroppedTicks = _healthDroppedInputs = 0;
        _healthSinceUtc = nowUtc;
    }

    /// <summary>Time the loop dropped: owed to every player's inputs, and said once in ten seconds, not once a
    /// pass (it was 4,000 lines on 2026-12-14, written on the tick that was already late).</summary>
    private void FellBehind(float seconds, int ticks)
    {
        foreach (var session in _sessions.GetAllSessions())
            session.InputCredit = MathF.Min(session.InputCredit + seconds, MaxInputCreditSeconds);
        _behindTicks += ticks;
        _healthDroppedTicks += ticks;
        _behindPasses++;
        var now = DateTime.UtcNow;
        if ((now - _behindSaidAt).TotalSeconds < 10) return;
        Log.Warning("Server loop fell behind {Passes} time(s); dropped {Dropped} catch-up tick(s) since the last line about it.",
                    _behindPasses, _behindTicks);
        _behindTicks = _behindPasses = 0;
        _behindSaidAt = now;
    }

    /// <summary>The player longest unsaved, if they are due: their place, health and things, left on them.</summary>
    private void Autosave(DateTime nowUtc)
    {
        if (_store == null) return;
        UserSession? due = null;
        foreach (var session in _sessions.GetAllSessions())
            if (session.Entity != Entity.Null && nowUtc - session.StoredAtUtc >= AutosaveEvery
                && (due == null || session.StoredAtUtc < due.StoredAtUtc))
                due = session;
        if (due == null) return;
        // Tried again in a minute if it cannot be stored now, not every second.
        due.StoredAtUtc = nowUtc - AutosaveEvery + TimeSpan.FromMinutes(1);
        if (!_maps.TryGetMap(due.CurrentMapId, out var world, out _, out _, out var lookup) || !world.IsAlive(due.Entity)) return;
        var watch = Stopwatch.StartNew();
        if (!_store.Checkpoint(due, due.CurrentMapId, world, due.Entity, lookup)) return;
        due.StoredAtUtc = nowUtc;
        if (watch.ElapsedMilliseconds > 20)
            Log.Warning("Storing {User} while they play took {Ms} ms on the tick.", due.Username, watch.ElapsedMilliseconds);
    }

    /// <summary>The snow and the water on a map's roads and ground in its weather now, after another <paramref name="dt"/> seconds.</summary>
    private void StepWeather(string mapId, float dt)
    {
        var weather = _environment.GetStateForMap(_maps.TryGetMapData(mapId, out var map) ? MapAtmosphere.Of(map) : MapAtmosphere.Default);
        float rain = _environment.RainRate(weather);
        var falling = _environment.PrecipitationFor(weather);
        // The snow first: what reaches the roads and the ground is the rain through it and its melt.
        var snow = SnowSystem.Update(mapId, falling.Kind == PrecipitationKind.Snow ? falling.RateMmPerHour : 0f, rain, weather.Temperature, dt);
        RoadWaterSystem.Update(mapId, weather, snow.RoadOutflowMmPerHour, _maps.TryGetRoads(mapId, out var roads) ? roads : null, dt, _maps.GroundWater);
        // And over the ground: the drainage lines, the ponds, water poured out (docs/RUNNING_WATER.md 13).
        _maps.GroundWater.Update(mapId, snow.OpenOutflowMmPerHour, RoadWaterSystem.WaterOf(mapId)?.EvaporationMmPerHour ?? 0f, dt);
    }

    private void Update(long tick, bool broadcast = true)
    {
        long healthStart = Stopwatch.GetTimestamp();
        using var _perf = PerfProbe.Measure("server.tick");
        try
        {
            DrainCommandsAndNetwork();

            float dt = FixedDeltaTime;
            StepEditorEnvironmentAndSignals(tick, dt);

            StepWorldTiles(tick);

            StepMaps(dt);

            StepOnceASecond(tick);

            StepBroadcast(tick, broadcast);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Fatal error in Update loop for tick {Tick}", tick);
        }
        finally
        {
            RecordHealthTick(Stopwatch.GetTimestamp() - healthStart);
        }
    }

    private void DrainCommandsAndNetwork()
    {
        DrainCommandBuffer();
        while (_network.TryDequeueMessage(out var item))
        {
            _dispatcher.Dispatch(item.peer.Id, item.message, msg => _network.SendMessage(item.peer, msg, DeliveryMethod.ReliableOrdered));
        }
    }

    private void StepEditorEnvironmentAndSignals(long tick, float dt)
    {
        // A road or railway being laid by walking it drops its points as the editor walks.
        if (tick % 8 == 0) _commands.Editor.Tick();
        _environment.Update(dt);
        Lightning(dt);
        // Horns whose key has not been reported down for a few ticks are let go.
        VehicleSignals.Update(dt);
    }

    private void StepWorldTiles(long tick)
    {
        // The world's tiles round its players, every quarter of a second, before the maps are walked:
        // an arrival may make a frame.
        if (World != null && tick % 8 == 0)
        {
            using var _world = PerfProbe.Measure("server.world");
            World.Update(ArriveInWorld);
            if (tick % (TickRate * 30) == 0) World.Service.Store.SaveIndex();
        }
        // Tiles read since, into their frames, a few milliseconds' worth a tick.
        if (World != null)
        {
            using var _pump = PerfProbe.Measure("server.world.pump");
            World.Pump(OpenFPS.Server.OneWorld.WorldMaps.PumpBudget);
        }
    }

    private void StepMaps(float dt)
    {
        // The maps somebody is on, this tick: only those are stepped (MapSleep).
        _occupied.Clear();
        foreach (var s in _sessions.GetAllSessions()) _occupied.Add(s.CurrentMapId);
        double serverNow = Clock.Now;

        foreach (var entry in _maps.GetAllMaps())
        {
            string mapId = entry.Key;
            bool wasAsleep = _sleep.IsAsleep(mapId);
            double slept = _sleep.AsleepFor(mapId, serverNow);
            if (!_sleep.Step(mapId, _occupied.Contains(mapId), serverNow))
            {
                if (!wasAsleep) Log.Information("Map {MapId} sleeps: nobody is on it.", mapId);
                float owed = _sleep.Weather(mapId, dt);
                if (owed > 0f) _faults.Run(mapId, "server.map.weather", () => StepWeather(mapId, owed));
                continue;
            }
            if (wasAsleep) Log.Information("Map {MapId} wakes after {Seconds:0} s asleep.", mapId, slept);

            var world = entry.Value.world;
            var grid = entry.Value.grid;
            var lookup = entry.Value.lookup;
            // The map's own clock, stopped while it slept.
            double now = _sleep.Now(mapId, serverNow);

            _faults.Run(mapId, "server.map.grid", () =>
            {
                grid.Clear();
                world.Query(new QueryDescription().WithAll<Transform, ColliderComponent>().WithAny<Velocity, PlayerComponent>(), (Entity e, ref Transform t, ref ColliderComponent c) => {
                    grid.AddOverlapping(t.Position, c.Size, t.Rotation, e, false);
                });
            });

            // This tick's contacts (ContactStream): the bodies and the cars add to it as they move.
            var contacts = ContactStreams.Of(world);
            contacts.Begin();
            try
            {
                _faults.Run(mapId, "server.map.movement", () =>
                    MovementSystem.Update(world, entry.Value.data.WalkMin, entry.Value.data.WalkMax, grid, lookup, _sessions, _maps, dt));
                var atmosphere = _maps.TryGetMapData(mapId, out var mapData) ? MapAtmosphere.Of(mapData) : MapAtmosphere.Default;
                var weather = _environment.GetStateForMap(atmosphere);
                // The water on the roads first: traffic reads it under every wheel.
                _faults.Run(mapId, "server.map.weather", () => StepWeather(mapId, dt));
                // Fire in the same weather: the rain that wets the roads wets the fuel.
                _faults.Run(mapId, "server.map.fires", () =>
                    Fires.Update(_maps, mapId, world, weather, _environment.RainRate(weather), dt, _environment.WindTravel));
                _faults.Run(mapId, "server.map.traffic", () => _vehicles.Update(mapId, world, dt, now, grid));
                // The snow pressed where the wheels and feet are now: traffic reads its wheels' cells next tick.
                _faults.Run(mapId, "server.map.snow", () => SnowSystem.Press(mapId, world, now));
                // Before the seats carry anybody: Alex gets on and off the bus here.
                if (_characters.Count > 0)
                    _faults.Run(mapId, "server.map.characters", () =>
                        _characters.Update(mapId, world, grid, dt, weather, _environment.CurrentScenario, now));
                // Reloads that are due, the dead got up again or taken away.
                _faults.Run(mapId, "server.map.combat", () => _commands.Combat.Update(mapId, world));
                _faults.Run(mapId, "server.map.rail", () => _rail.Update(mapId, world, dt));
                _faults.Run(mapId, "server.map.crossings", () => _crossings.Update(mapId, world, dt));

                // People in the street saying things to whoever they pass.
                _faults.Run(mapId, "server.map.speech", () =>
                    _speech.Update(mapId, world, now,
                                   PedestrianSpeech.Conditions(weather, _environment.CurrentScenario),
                                   (id, label, sound) => EmitWorldAudio(mapId, id, label, new[] { sound })));

                // ...and the people watching them: a source with a place and a size, no loop.
                _faults.Run(mapId, "server.map.crowd", () =>
                    CrowdSystem.Update(mapId, world, now, (crowdId, at, spec) =>
                        EmitWorldAudio(mapId, crowdId, "crowd", new[]
                        {
                            new TransientSound
                            {
                                Character = SoundCharacter.Knock,
                                Position = at,
                                LevelDb = Applause.LevelDb(spec.Clappers, spec.Intensity),
                                SynthKey = Applause.Key(spec),
                                DecaySeconds = spec.Seconds,
                                Noisiness = 1f,
                                // How far across they are: inside the patch the people fill, the level
                                // does not change as you move.
                                ExtentMetres = Applause.SpreadRadiusMetres(spec.Clappers),
                            },
                        })));
                // Order matters: driven composites move after the players steering them and before
                // anything is carried; parts follow the root exactly; occupants keep their own
                // heads, so they come last.
                // A driven car pushes through its map's air, as a bullet flies through it.
                var driveAir = _environment.GetStateForMap(MapAtmosphere.Of(entry.Value.data));
                _faults.Run(mapId, "server.map.driving", () =>
                    DrivingSystem.Update(world, grid, entry.Value.data.WalkMin, entry.Value.data.WalkMax, dt,
                                         (id, label, sounds) => EmitWorldAudio(mapId, id, label, sounds), mapId,
                                         _maps.TryGetTiles(mapId, out var driveTiles) && driveTiles.Dynamic
                                             ? new DrivingSystem.TileFence(driveTiles.IsReady, driveTiles.TileMetres) : null,
                                         root => TellDriver(world, root, "The road ahead is not built yet. Stopping here until it is."),
                                         driveAir.Outdoors.Air));
                // The glass in every car's windows, toward wherever it was last sent.
                _faults.Run(mapId, "server.map.windows", () => WindowSystem.Update(world, dt));
                // Doors swing before ParentSystem places the parts, or the swing of a door in a
                // building is overwritten. Re-sending the door's definition carries its aperture to
                // the client.
                _faults.Run(mapId, "server.map.doors", () =>
                    _doors.Update(world, dt, id => SyncAudioComponent(mapId, id),
                                  (id, label, sounds) => EmitWorldAudio(mapId, id, label, sounds)));
                _faults.Run(mapId, "server.map.parents", () => ParentSystem.Update(world, lookup));
                // Door leaves where they now are in the triangle world, and any static spawned this
                // tick taken into it (docs/GEOMETRY.md stage 1).
                _faults.Run(mapId, "server.map.geometry", () => _maps.SyncGeometry(mapId));
                // The map's own bodies (docs/PHYSICS_BOUNDARY.md 18.2 step 7): the geometry as Jolt
                // meshes, the dropped and thrown things as dynamic bodies, their impacts heard from
                // the contacts. After the doors and the parts, before the stream closes.
                _faults.Run(mapId, "server.map.bodies", () =>
                {
                    _maps.TryGetGeometry(mapId, out var bodyGeometry);
                    BodyWorldSystem.Update(mapId, world, bodyGeometry, contacts,
                                           (id, label, sounds) => EmitWorldAudio(mapId, id, label, sounds),
                                           (person, text) => TellPerson(world, person, text),
                                           thing => { int lost = thing.Id; _maps.DestroyEntity(mapId, thing); BroadcastRemoval(mapId, lost); },
                                           slides => TellSlides(mapId, slides));
                });
                _faults.Run(mapId, "server.map.occupancy", () => _occupancy.Update(world, lookup));
                // What moving and being alive cost this tick, after the last body has moved.
                _faults.Run(mapId, "server.map.energy", () =>
                    EnergySystem.Update(world, dt, (person, text) => TellPerson(world, person, text)));
                // The pans on the hobs, and the food in them (docs/COOKING.md 3).
                _faults.Run(mapId, "server.map.cooking", () =>
                    CookingSystem.Update(world, lookup, _maps.Prefabs, dt, (at, text) => TellNear(world, at, CookingSystem.TellMetres, text),
                                         id => SyncAudioComponent(mapId, id)));
                // The air the bodies moved this tick, after the last of them has moved.
                _faults.Run(mapId, "server.map.air", () => _airFields.Update(mapId, world));
                // The ground's loose layer: the wheels roll over it every tick, its step is a second's. Nothing reads
                // the server's yet, so it runs only with the moving-air lever on.
                if (LitterSystem.Running)
                    _faults.Run(mapId, "server.map.litter", () =>
                    {
                        _litter.Roll(mapId, world, now);
                        _litter.Update(mapId, world, weather, _environment.RainRate(weather),
                                       now, _environment.WindTravel, dt, _airFields.Of(mapId));
                    });
            }
            finally
            {
                contacts.Close();
            }
        }
    }

    private void StepOnceASecond(long tick)
    {
        if (tick % TickRate == 0)  // once per second
        {
            var nowUtc = DateTime.UtcNow;
            Autosave(nowUtc);
            _userRepo.BackupIfDue(nowUtc);
            BroadcastEnvironment();
            CloseConnectionsThatNeverLoggedIn();
            UpdatePresenceForAll(nowUtc);
            MaybeLogHealth(nowUtc);
        }
    }

    private void StepBroadcast(long tick, bool broadcast)
    {
        if (broadcast)
            using (PerfProbe.Measure("server.broadcast")) BroadcastWorldState(tick);
    }
}
