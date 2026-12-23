using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using Serilog;
using OpenFPS.Geometry;
using OpenFPS.Sound;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Models;

namespace OpenFPS.Server.Systems;

/// <summary>
/// Drives the map's vehicles, aircraft, small machines and walkers along their lines. The server
/// decides only where each is and how fast it goes; the client runs the engine from the emitter's
/// preset id and that speed.
///
/// A vehicle either SHUTTLES between two points (out and back at each speed in a list) or follows a
/// <see cref="RaceLine"/>: a track or a route on the roads, whose speed at every point comes from the
/// curvature (sqrt(g G R), G standard gravity) pulled down by a backward braking pass. Nothing about a lap is
/// scripted; it falls out of the shape of the line and the grip of the car.
/// </summary>
public sealed partial class VehicleSystem
{
    private sealed class DemoVehicle
    {
        public required Entity Entity;
        public required string MapId;
        public required Vector3 A, B;
        public required float[] SpeedsMetresPerSecond;
        public required float Accel, Brake, TurnSeconds, WaitSeconds;
        public int Pass;
        public float Speed;
        public float Phase;                    // seconds in the current state
        public Vector3 From, To;
        public float Heading;                  // radians, the way the nose points
        public float HeadingFrom, HeadingTo;
        public State Current = State.Waiting;
        public float Progress;                 // metres along From -> To

        /// <summary>An aeroplane that lands: how it rolls out, turns round and takes off (from its
        /// preset), and the run it is on while its wheels are on the runway. Null for anything else.</summary>
        public GroundRunSpec? Ground;
        public float ApproachSpeed;
        public AircraftGroundRun? Run;

        /// <summary>An aircraft's model, for its power lever; null for anything else.</summary>
        public AircraftProfile? Air;
        /// <summary>An aircraft's power lever as it is flown, 0..1 (MachinePower), sent as EntityState.Lever.</summary>
        public float Lever;
        /// <summary>A patrol car's siren in traffic: the one decision of what it is doing, made here from how
        /// the car is driven and sent to every client (EntityState.Signals). Null for a vehicle with no siren.</summary>
        public SirenController? Siren;
        public SirenMode SirenMode;

        // Racing. Null for a shuttling vehicle.
        public RaceLine? Line;
        /// <summary>The tour of lanes it drives, for a vehicle on a map's roads; null on a track.</summary>
        public LaneRoute? Route;
        /// <summary>The route's metres per metre of <see cref="Line"/>, which smoothing makes a little shorter.</summary>
        public float RouteScale = 1f;
        /// <summary>The junction it is standing at, giving way, and for how long.</summary>
        public string? WaitingAt;
        public float WaitedSeconds;
        /// <summary>Waiting at a junction's line for somebody, this tick.</summary>
        public bool Holding;
        /// <summary>The track and lane it laps, which together say who is in front of it.</summary>
        public string TrackId = "";
        public float LaneOffset;
        /// <summary>Bumper to bumper, metres, from the preset.</summary>
        public float LengthMetres = 4.6f;
        /// <summary>Nose ahead of the origin, metres: half its own length.</summary>
        public float FrontMetres = 2.3f;
        /// <summary>Tail behind the origin, metres: half its own length, or the trailer's rear when hitched.</summary>
        public float RearMetres = 2.3f;
        public float Lap;                      // metres round the circuit
        public int Laps;
        public string DisplayName = "";

        /// <summary>How hard the tyres are working, 0..2, 1 being the limit. Worked out here because only
        /// the line knows the corner and its banking; a listener cannot get it from a velocity.</summary>
        public float TyreDemand;

        /// <summary>Where this vehicle stops on its route, in order round the lap.</summary>
        public (float At, float Dwell, string Kind)[] Stops = System.Array.Empty<(float, float, string)>();
        /// <summary>Which stop it is heading for, an index into <see cref="Stops"/>.</summary>
        public int NextStop;
        /// <summary>Seconds left standing. Above zero means it is AT a stop, not driving to one.</summary>
        public float DwellLeft;
        /// <summary>The stop it has just left and where, so it does not serve the one it stands on again.</summary>
        public int LeftStop = -1;
        public float LeftAtLap;
        /// <summary>How hard this vehicle CHOOSES to corner, which set its racing line. The tyres are
        /// measured against <see cref="Grip"/>, which may be more.</summary>
        public float CorneringG = 1f;

        /// <summary>Flat-ground grip in g, from the map; the lateral demand comes from the line, which knows the bank.</summary>
        public float Grip = 1f;

        /// <summary>Its map's gravity, m/s²: what a grip in g is worth, and what holds it on a bank.</summary>
        public float Gravity = Earth.StandardGravity;

        /// <summary>The vehicle preset, and the horn that comes with it ("" for none).</summary>
        public string Preset = "";
        public string Horn = "";
        /// <summary>A road vehicle on a street: something with a driver who can honk, brake hard or
        /// park. Not an aircraft, a mower, a walker or a racing car.</summary>
        public bool OnStreet;
        public bool IsWalker;
        /// <summary>How far a walker is stepped aside from where its day has it, this tick (KeepPeopleApart), x and z, metres.</summary>
        public Vector2 Sidestep;
        /// <summary>Where it was stepped aside to last tick, kept while the day moves it (KeepPeopleApart).</summary>
        public Vector2 SidePrev;
        /// <summary>A walker who was killed and has not been replaced yet: nobody is on this walk, so
        /// it is in nobody's lane (RetireWalker, ReplaceWalker).</summary>
        public bool Gone;

        /// <summary>The stop lamps: lit, and the seconds they stay lit after the last braking tick.</summary>
        public bool Braking;
        public float BrakeLampLeft;

        /// <summary>Standing on the brakes: seconds left, the speed being braked to, and how hard.</summary>
        public float HardBrakeLeft;
        public float HardBrakeTo;
        public float HardBrakeDecel;

        /// <summary>A kerb this vehicle can pull in to, near a door somebody could be going to.</summary>
        public List<ParkingSpot> Spots = new();
        /// <summary>What it is doing about parking, or null when it is simply driving.</summary>
        public ParkState? Park;
        /// <summary>How far toward the kerb it is sitting off its lane, metres.</summary>
        public float KerbShift;
        /// <summary>Standing at a bus stop, as the client's air system needs to know.</summary>
        public bool ServingStop;

        /// <summary>The person in the controlling seat: made when the map's traffic first runs, so
        /// their voices are drawn in the order the map's vehicles were made. Null with
        /// <see cref="DriverMade"/> false means not made yet; null with it true means the seat is
        /// empty, and an empty driver's seat is not driven.</summary>
        public Entity DriverPerson = Entity.Null;
        public bool DriverMade;
        /// <summary>What the driver last yelled and when, and how long they have been held at a
        /// level crossing.</summary>
        public string DriverLastLine = "";
        public double LastYellAt = double.NegativeInfinity;
        public double LastInTheWayAt = double.NegativeInfinity;
        public double HeldSince = double.NaN;
        public bool YelledThisHold;

        /// <summary>Who the walker is, for their mind and their phone: their voice.</summary>
        public string Voice = "";
        /// <summary>A walker's mind, the drive it chose, and the short walk a drive has them on.</summary>
        public Mind? Mind;
        public int MindEntity = -1;
        public Drive MindDrive = Drive.GoAboutTheDay;
        public double MindNow;
        public List<Vector3> MindRoute = new();
        public int MindLeg;
        public bool MindArrived;
        public bool MindRejoining;
        public Haunt? MindShelter;
        /// <summary>The last shelter search's answer, found or not, and when it may be asked again: a
        /// frightened walker searched every door on every tick (docs/SERVER_PLAN.md, batch 2).</summary>
        public Haunt? ShelterSeen;
        public double ShelterAskedUntil = double.NegativeInfinity;
        public Vector3? MindFleeTarget;
        public double MindCallAt;
        public bool MindCalled;
        public bool HasPhone;

        /// <summary>A walker: where its line crosses a road, metres from <see cref="A"/>, in order.</summary>
        public (Crosswalk Cw, float From, float To)[] Crossings = System.Array.Empty<(Crosswalk, float, float)>();
        /// <summary>The crossing a walker has decided to take, from the kerb until it is over.</summary>
        public Crosswalk? ClearedFor;
        /// <summary>The crossing a walker is standing at the kerb of, and for how long.</summary>
        public Crosswalk? WaitingFor;
        public float KerbWait;
        /// <summary>Out on the road, between the kerbs.</summary>
        public bool OnCarriageway;
        /// <summary>A vehicle on a route: where its line crosses a crossing, in the line's metres.</summary>
        public (float At, Crosswalk Cw)[] Crosswalks = System.Array.Empty<(float, Crosswalk)>();
        /// <summary>The crossing it is stopping for this tick, if any.</summary>
        public Crosswalk? StoppingFor;
        public float CrosswalkWait;

        /// <summary>The vehicle on its wheels (WheelDynamics), for anything with a chassis; null for
        /// aircraft, machines and people.</summary>
        public WheelDynamics? Wheels;
        /// <summary>The driver steering it along its line, for a vehicle on the roads: its body moves
        /// under its tyres. Null where the body is held to its line (a racing line, a shuttle) and
        /// the wheels only report what holding it there asks of them.</summary>
        public LineFollower? Driver;
        /// <summary>The wheels as last sent, rewritten every tick.</summary>
        public OpenFPS.Physics.WheelState[]? WireWheels;
        /// <summary>For a vehicle a driver steers: the fastest it takes a steady turn of a curvature
        /// without its tyres starting to sing (WheelDynamics.SteadyTurnSpeed at the squeal onset).</summary>
        public Func<float, float>? CornerSpeed;
    }

    private enum State { Waiting, Driving, Turning, Ground }

    private readonly List<DemoVehicle> _vehicles = new();
    /// <summary>Each vehicle and walker by its map and entity id: ids start again in every map's world.</summary>
    private readonly Dictionary<(string MapId, int Id), DemoVehicle> _byEntity = new();
    /// <summary>Walking pairs already given their first member's voice.</summary>
    private readonly HashSet<(string, string)> PairSeen = new();

    /// <summary>Spawns every vehicle a map declares. Call once after the maps are loaded.</summary>
    /// <param name="shells">Builds the body of a vehicle people can ride in; without it every vehicle
    /// is a bare moving box.</param>
    public void Spawn(MapManager maps, CompositeService? shells = null)
        => Spawn(maps, shells, null, null);

    /// <summary>
    /// One more vehicle or walker on a map that is already running (/spawn walker): the same path the
    /// map's own take, and the entity it made, or Entity.Null with the reason logged.
    /// </summary>
    /// <summary>A map made after the start (a frame of the world over a real place): its own vehicles.</summary>
    public void SpawnMap(MapManager maps, CompositeService? shells, string mapId) => Spawn(maps, shells, mapId, null);

    public Entity SpawnOne(MapManager maps, CompositeService? shells, string mapId, VehicleData vd)
    {
        int before = _vehicles.Count;
        Spawn(maps, shells, mapId, new[] { vd });
        return _vehicles.Count > before ? _vehicles[^1].Entity : Entity.Null;
    }

    /// <summary>Every map's vehicles, or only <paramref name="only"/> on <paramref name="onlyMap"/>.</summary>
    private void Spawn(MapManager maps, CompositeService? shells, string? onlyMap, IReadOnlyList<VehicleData>? only)
    {
        _maps = maps;
        foreach (var entry in maps.GetAllMaps())
        {
            string mapId = entry.Key;
            var data = entry.Value.data;
            if (onlyMap != null && !mapId.Equals(onlyMap, StringComparison.OrdinalIgnoreCase)) continue;
            var list = only ?? data.Vehicles;
            if (list == null) continue;
            foreach (var vd in list)
            {
                // Aircraft, machines and walkers are shuttles like any vehicle (RoadStart and RoadEnd
                // carry a Y, so an approach is a shuttle that ends lower). Which library holds the
                // preset decides the kind of model the client picks by its SoundId; a walker has no
                // voice, the client makes its footsteps from its movement.
                bool isAircraft = AircraftProfile.Presets.ContainsKey(vd.Preset);
                bool isMachine = !isAircraft && SmallMachineSpec.Presets.ContainsKey(vd.Preset);
                bool isWalker = string.Equals(vd.Preset, "walker", StringComparison.OrdinalIgnoreCase);
                if (!isAircraft && !isMachine && !isWalker && !MachineRegistry.Knows(vd.Preset))
                {
                    Log.Warning("Map {Map}: vehicle preset '{Preset}' is not known; known: {Known}",
                                mapId, vd.Preset, string.Join(", ", MachineRegistry.Ids));
                    continue;
                }
                var air = isAircraft ? AircraftProfile.ByName(vd.Preset) : null;
                var machine = isMachine ? ModelLibrary.Presets.SmallMachine(vd.Preset) : null;
                var profile = isAircraft || isMachine || isWalker ? null : MachineRegistry.VehicleFor(vd.Preset);
                string displayKind = isAircraft ? air!.Name : isMachine ? machine!.Name : isWalker ? "someone walking" : profile!.Engine.Name;
                float sourceLevelDb = isAircraft ? air!.SourceLevelDb : isMachine ? machine!.SourceLevelDb : isWalker ? 0f : profile!.SourceLevelDb;
                string soundId = ModelKindTable.IdOf(isAircraft ? ModelSynth.Aircraft : isMachine ? ModelSynth.Machine : ModelSynth.Engine, vd.Preset);
                // The collider carries it into a client's earshot through the spatial grid: an
                // undersized aeroplane appears late. An aeroplane is its declared wingspan by length.
                var hull = isAircraft
                    ? new Vector3(air!.WingspanMetres, 6f, air.LengthMetres)
                    : isMachine ? new Vector3(0.6f, 1.0f, 0.9f)
                    : isWalker ? new Vector3(0.5f, 1.8f, 0.5f)
                    : new Vector3(profile!.WidthMetres, profile.HeightMetres, profile.LengthMetres);
                // Not an aeroplane, whose box would wall off the air under a wing, nor a walker, who
                // steps round you. A car that drives into you only pushes you out of its way.
                bool solid = !isAircraft && !isWalker;

                // A vehicle that names a track laps it; one that does not shuttles its road.
                RaceLine? line = null;
                LaneRoute? route = null;
                float corneringG = vd.CorneringG > 0 ? vd.CorneringG : 1.0f;
                float accel = vd.AccelerationMps2 > 0 ? vd.AccelerationMps2 : 3.2f;
                float brake = vd.BrakingMps2 > 0 ? vd.BrakingMps2 : 5.5f;
                if (!string.IsNullOrEmpty(vd.Track))
                {
                    var track = data.Tracks?.Find(t => string.Equals(t.Id, vd.Track, StringComparison.OrdinalIgnoreCase));
                    if (track == null || track.Waypoints.Count < 3)
                    {
                        Log.Warning("Map {Map}: vehicle '{Name}' asks for track '{Track}', which is missing or has fewer than three waypoints; it will not be spawned.",
                                    mapId, vd.Name ?? displayKind, vd.Track);
                        continue;
                    }
                    float topSpeed = (vd.TopSpeedKmh > 0 ? vd.TopSpeedKmh : 200f) / 3.6f;
                    float grip = vd.CorneringG > 0 ? vd.CorneringG : 1.0f;
                    // A car may not pull further off the centreline than the surface it is on.
                    float half = MathF.Max(0f, track.WidthMetres * 0.5f - 1.2f);
                    float lane = Math.Clamp(vd.LaneOffsetMetres, -half, half);
                    try { line = new RaceLine(track.Waypoints, lane, topSpeed, grip, brake, track.BankingDegrees, gravity: data.Gravity); }
                    catch (Exception ex)
                    {
                        Log.Warning("Map {Map}: track '{Track}' could not be turned into a racing line: {Error}", mapId, vd.Track, ex.Message);
                        continue;
                    }
                }
                else if (vd.Route != null)
                {
                    route = BuildRoute(maps, mapId, vd);
                    if (route == null) continue;
                    float topSpeed = (vd.TopSpeedKmh > 0 ? vd.TopSpeedKmh : 200f) / 3.6f;
                    float grip = vd.CorneringG > 0 ? vd.CorneringG : 1.0f;
                    // On its own tyres a driver corners no harder than keeps them quiet: the steady
                    // turn in which the most-worked tyre reaches its squeal onset, from its chassis.
                    if (profile != null)
                    {
                        var tyres = new WheelDynamics(profile.Mechanics, vd.GripG > 0 ? vd.GripG : grip) { Gravity = data.Gravity };
                        corneringG = MathF.Min(grip, tyres.SteadyLateralLimit(TyreFriction.SquealOnset) / data.Gravity);
                        grip = corneringG;
                    }
                    line = new RaceLine(route.Points, 0f, topSpeed, grip, brake, 0f, RouteRules.LaneLimits(route), data.Gravity);
                }

                // No track and no road: a shuttle from a point to the same point, whose direction is
                // a zero vector normalised — NaN, written into its position and sent to every client.
                if (line == null && Vector3.DistanceSquared(vd.RoadStart, vd.RoadEnd) < 0.01f)
                {
                    Log.Warning("Map {Map}: vehicle '{Name}' has neither a track nor a road (RoadStart and RoadEnd are the same point); it will not be spawned.",
                                mapId, vd.Name ?? displayKind);
                    continue;
                }

                var start = vd.RoadStart;
                var heading = MathF.Atan2(vd.RoadEnd.X - vd.RoadStart.X, vd.RoadEnd.Z - vd.RoadStart.Z);
                if (line != null) line.Sample(vd.StartOffsetMetres, out start, out heading, out _);
                string description = isAircraft ? $"{displayKind}, in the air"
                                   : isMachine ? $"{displayKind}, being worked"
                                   : isWalker ? "walking"
                                   : $"{displayKind}, driving the road";
                // A vehicle that stops at a bus stop takes passengers (nothing on the map says
                // "boardable"): it gets the same shell with seats a parked car has.
                Entity e = Entity.Null;
                if (shells != null && profile != null && line != null && TakesPassengers(data, vd, route, line)
                    && maps.TryGetMap(mapId, out var shellWorld, out _, out _, out _))
                {
                    e = shells.InstantiateForTraffic(mapId, vd.Preset, start, Quaternion.CreateFromYawPitchRoll(heading, 0f, 0f));
                    if (e != Entity.Null)
                    {
                        SetOrAdd(shellWorld, e, EntityType.NPC);
                        SetOrAdd(shellWorld, e, new ColliderComponent { Shape = ColliderShape.Box, Size = hull, IsSolid = solid });
                        SetOrAdd(shellWorld, e, new NameComponent { Name = vd.Name ?? displayKind });
                        SetOrAdd(shellWorld, e, new IdentityComponent { Name = vd.Name ?? displayKind, Description = description, Announce = true });
                        SetOrAdd(shellWorld, e, new VehicleComponent { VehicleType = vd.Preset, MaxSeats = shellWorld.Get<OccupancyComponent>(e).Seats.Count });
                        SetOrAdd(shellWorld, e, new SoundEmitterComponent
                        {
                            IsSynth = true,
                            SoundId = soundId,
                            Mode = PlaybackMode.LoopOne,
                            Volume = 1f,
                            Range = Loudness.AudibleRange(sourceLevelDb, Loudness.ShippedCompression, Loudness.WorkingDistanceInForce(ModelKindTable.WorkingDistanceOf(soundId))),
                            MinDistance = 3f,
                        });
                        Log.Information("Map {Map}: {Name} takes passengers — {Seats} seat(s).",
                                        mapId, vd.Name ?? displayKind, shellWorld.Get<OccupancyComponent>(e).Seats.Count);
                    }
                }
                if (e == Entity.Null)
                e = isWalker
                    ? maps.SpawnEntity(mapId, w => w.Create(
                    EntityType.NPC,
                    new Transform { Position = start, Rotation = Quaternion.CreateFromYawPitchRoll(heading, 0f, 0f) },
                    new Velocity { Linear = Vector3.Zero },
                    new ColliderComponent { Shape = ColliderShape.Box, Size = hull, IsSolid = false },
                    new NameComponent { Name = vd.Name ?? displayKind },
                    new IdentityComponent { Name = vd.Name ?? displayKind, Description = description },
                    new MaterialComponent { Material = PhysicsConstants.PersonMaterial },
                    new Pedestrian
                    {
                        Voice = string.IsNullOrEmpty(vd.Pair) ? PedestrianSpeech.NextVoice(mapId)
                              : PedestrianSpeech.PairVoice(mapId, vd.Pair, second: !PairSeen.Add((mapId, vd.Pair))),
                        Pair = vd.Pair ?? "",
                    },
                    new HealthComponent { Current = 100, Max = 100 }))
                    : maps.SpawnEntity(mapId, w => w.Create(
                    EntityType.NPC,
                    new Transform { Position = start, Rotation = Quaternion.CreateFromYawPitchRoll(heading, 0f, 0f) },
                    new Velocity { Linear = Vector3.Zero },
                    new ColliderComponent { Shape = ColliderShape.Box, Size = hull, IsSolid = solid },
                    new NameComponent { Name = vd.Name ?? displayKind },
                    new IdentityComponent { Name = vd.Name ?? displayKind, Description = description },
                    new VehicleComponent { VehicleType = vd.Preset, MaxSeats = isAircraft || isMachine ? 0 : 2 },
                    new SoundEmitterComponent
                    {
                        IsSynth = true,
                        SoundId = soundId,
                        Mode = PlaybackMode.LoopOne,
                        Volume = 1f,
                        // From its loudness, as the client places it: the broadcast radius is sized
                        // from this, and a flat 220 m lost the cars round the back of a one-mile oval.
                        Range = Loudness.AudibleRange(sourceLevelDb, Loudness.ShippedCompression, Loudness.WorkingDistanceInForce(ModelKindTable.WorkingDistanceOf(soundId))),
                        MinDistance = 3f,
                    }));
                if (e == Entity.Null) continue;
                var speeds = vd.SpeedsKmh is { Length: > 0 } ? vd.SpeedsKmh : new[] { 30f, 60f, 90f };
                string display = vd.Name ?? displayKind;
                var v = new DemoVehicle
                {
                    Entity = e, MapId = mapId, A = vd.RoadStart, B = vd.RoadEnd, Gravity = data.Gravity,
                    SpeedsMetresPerSecond = Array.ConvertAll(speeds, k => k / 3.6f),
                    Accel = accel,
                    Brake = brake,
                    TurnSeconds = 2.5f,
                    WaitSeconds = vd.WaitSeconds > 0 ? vd.WaitSeconds : 4f,
                    From = vd.RoadStart, To = vd.RoadEnd, Heading = heading,
                    Phase = -MathF.Max(0f, vd.StartDelaySeconds),
                    Line = line,
                    Lap = vd.StartOffsetMetres,
                    DisplayName = display,
                    // The friction circle, which is NOT the cornering number unless the map says so.
                    Grip = vd.GripG > 0 ? vd.GripG : (vd.CorneringG > 0 ? vd.CorneringG : 1.0f),
                    CorneringG = corneringG,
                    Ground = air?.Ground,
                    ApproachSpeed = air?.ApproachSpeedMps ?? 0f,
                };

                // A stop names who uses it (ForPreset), so one track carries the stops for everything on it.
                if (line != null)
                {
                    var track = data.Tracks?.Find(tr => string.Equals(tr.Id, vd.Track, StringComparison.OrdinalIgnoreCase));
                    if (track is { Stops.Count: > 0 })
                    {
                        var mine = track.Stops
                            .Where(sp => string.IsNullOrEmpty(sp.ForPreset)
                                      || vd.Preset.Contains(sp.ForPreset!, StringComparison.OrdinalIgnoreCase))
                            .OrderBy(sp => sp.AtMetres)
                            .Select(sp => (At: sp.AtMetres, Dwell: sp.DwellSeconds, Kind: sp.Kind ?? "stop"))
                            .ToArray();
                        v.Stops = mine;
                        // The first stop ahead of it, not one it has already passed.
                        for (int si = 0; si < mine.Length; si++)
                            if (mine[si].At >= v.Lap) { v.NextStop = si; break; }
                        if (mine.Length > 0)
                            Log.Information("Map {Map}: {Name} stops at {Count} place(s) round '{Track}'.",
                                            mapId, display, mine.Length, vd.Track);
                    }
                }
                // Already at speed: a standing start would put every engine on the limiter at once.
                if (line != null)
                {
                    line.Sample(v.Lap, out _, out _, out float v0);
                    v.Speed = v0;
                    v.Current = State.Driving;
                }
                if (route != null && line != null)
                {
                    v.Route = route;
                    v.RouteScale = route.Length / line.Length;
                    v.Stops = RouteRules.Stops(route, line, data, vd.Preset);
                    for (int si = 0; si < v.Stops.Length; si++)
                        if (v.Stops[si].At >= v.Lap) { v.NextStop = si; break; }
                    Log.Information("Map {Map}: {Name} drives {Legs} lanes of the roads, {Length:F0} m round, stopping at {Stops} place(s).",
                                    mapId, display, route.Legs.Count, line.Length, v.Stops.Length);
                }
                v.Preset = vd.Preset;
                v.IsWalker = isWalker;
                if (profile != null)
                {
                    v.Wheels = new WheelDynamics(profile.Mechanics, v.Grip) { ForwardOnly = true, Gravity = v.Gravity };
                    v.WireWheels = new OpenFPS.Physics.WheelState[v.Wheels.Wheels.Length];
                    if (route != null)
                    {
                        v.Wheels.Modulated = true;
                        var body = v.Wheels;
                        // No faster than is comfortable (DriverSteering.ComfortTurnSpeed) nor than keeps
                        // the tyres quiet; wet, a steady turn's speed goes as the root of the grip left.
                        v.CornerSpeed = k => MathF.Min(DriverSteering.ComfortTurnSpeed(k),
                                                       body.SteadyTurnSpeed(k, TyreFriction.SquealOnset) * MathF.Sqrt(body.WetGripShare));
                        v.Driver = new LineFollower(v.Wheels);
                        v.Driver.Place(0f);
                        v.Wheels.Vx = v.Speed;
                    }
                }
                v.TrackId = vd.Track ?? "";
                v.LaneOffset = vd.LaneOffsetMetres;
                if (profile != null) v.LengthMetres = profile.LengthMetres;
                v.FrontMetres = v.RearMetres = 0.5f * v.LengthMetres;
                v.Horn = profile != null ? VehicleProfile.HornFor(profile) : "";
                v.Air = air;
                if (air != null) v.Lever = MachinePower.FlightLever(Vector3.Zero);
                if (profile?.Siren != null) v.Siren = new SirenController(e.Id);
                v.OnStreet = data.StreetLife != null && profile != null && !isAircraft && !isMachine && !isWalker;
                if (v.OnStreet && maps.TryGetMap(mapId, out var seatWorld, out _, out _, out _))
                    SeatTheDriver(seatWorld, e, profile!);
                if (data.StreetLife != null) _streetLife[mapId] = data.StreetLife;
                _vehicles.Add(v);
                _byEntity[(mapId, e.Id)] = v;
                if (!string.IsNullOrEmpty(vd.TrailerPreset))
                    AttachTrailer(maps, mapId, e, vd.TrailerPreset);
                if (line != null)
                    Log.Information("Map {Map}: {Name} (entity {Id}) laps '{Track}' — {Length:F0} m lap, {Min:F0}-{Max:F0} km/h, starting {At:F0} m round",
                                    mapId, display, e.Id, vd.Track, line.Length, line.MinSpeed * 3.6f, line.MaxSpeed * 3.6f, vd.StartOffsetMetres);
                else
                    Log.Information("Map {Map}: spawned {Name} (entity {Id}) on the road {A} -> {B}, passes at {Speeds} km/h",
                                    mapId, display, e.Id, vd.RoadStart, vd.RoadEnd, string.Join("/", speeds));
            }
            // The map's crossings are worked out once, from the walkers it starts with.
            if (only == null) BuildCrosswalks(maps, mapId);
        }
    }

    /// <summary>Whether a vehicle stops at a bus stop on its route, which is what taking passengers is.</summary>
    private static bool TakesPassengers(MapData data, VehicleData vd, LaneRoute? route, RaceLine? line)
    {
        if (route != null && line != null)
            return RouteRules.Stops(route, line, data, vd.Preset).Any(sp => string.Equals(sp.Kind, "bus_stop", StringComparison.OrdinalIgnoreCase));
        var track = data.Tracks?.Find(tr => string.Equals(tr.Id, vd.Track, StringComparison.OrdinalIgnoreCase));
        return track?.Stops != null && track.Stops.Any(sp =>
            string.Equals(sp.Kind, "bus_stop", StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrEmpty(sp.ForPreset) || vd.Preset.Contains(sp.ForPreset!, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>A street vehicle has a controlling seat: seat 0 on a bare traffic body, or one
    /// appended after a shell's passenger seats so their indices stay as they were.</summary>
    private static void SeatTheDriver(World world, Entity vehicle, VehicleProfile profile)
    {
        if (!world.Has<OccupancyComponent>(vehicle))
            world.Add(vehicle, new OccupancyComponent { Seats = new List<Seat>() });
        var seats = world.Get<OccupancyComponent>(vehicle).Seats ??= new List<Seat>();
        if (seats.Exists(s => s.Controls)) return;
        seats.Add(DriverSeat(profile));
    }

    /// <summary>Where the driver sits, as VehicleShell lays a car's driver out: the left of the front row.</summary>
    private static Seat DriverSeat(VehicleProfile profile)
        => VehicleCabin.Measure(profile) is { } g
            ? new Seat { Name = "driver", LocalPosition = new Vector3(-g.Wc * 0.25f, g.FloorTop, g.Front - 0.75f), Controls = true }
            : new Seat { Name = "rider", LocalPosition = Vector3.Zero, Controls = true };

    /// <summary>
    /// Puts a person in every street vehicle's controlling seat, once the map has made all its vehicles:
    /// their voices are drawn in that order, so each keeps the voice NextDriverVoice gives it. The person
    /// has a body, a walker's health and a voice, but is not a Pedestrian: they join no walk until stage 3.
    /// The seat carries them (OccupancySystem), and VirtualDriver stays what drives the vehicle.
    /// </summary>
    private void EnsureDrivers(string mapId, World world)
    {
        if (_maps == null) return;
        foreach (var v in _vehicles)
        {
            if (v.MapId != mapId || !v.OnStreet || v.DriverMade || !world.IsAlive(v.Entity)) continue;
            v.DriverMade = true;
            if (!world.Has<OccupancyComponent>(v.Entity)
                || world.Get<OccupancyComponent>(v.Entity).Seats is not { } seats) continue;
            int seatIndex = seats.FindIndex(s => s.Controls);
            if (seatIndex >= 0) MakeDriver(mapId, world, v, seats[seatIndex], seatIndex);
        }
    }

    // Its own method so that the closure below is made for a driver made, not for every vehicle every tick: the
    // compiler makes a loop body's closure where the body starts, before any continue.
    private void MakeDriver(string mapId, World world, DemoVehicle v, Seat seat, int seatIndex)
    {
        var t = world.Get<Transform>(v.Entity);
        var at = OccupancyService.SeatPosition(t, seat);
        var facing = Quaternion.CreateFromYawPitchRoll(OccupancyService.SeatYaw(t, seat), 0f, 0f);
        var person = _maps!.SpawnEntity(mapId, w => w.Create(
            EntityType.NPC,
            new Transform { Position = at, Rotation = facing, IsDirty = true },
            new NameComponent { Name = "the driver of " + v.DisplayName },
            new IdentityComponent { Name = "someone driving", Description = "the driver of " + v.DisplayName },
            new MaterialComponent { Material = PhysicsConstants.PersonMaterial },
            new VehicleDriver { Voice = PedestrianSpeech.NextDriverVoice(mapId) },
            new OccupantComponent { RootEntityId = v.Entity.Id, SeatIndex = seatIndex, Controls = true, BoardedFrom = at },
            new HealthComponent { Current = 100, Max = 100 }));
        if (person != Entity.Null)
        {
            v.DriverPerson = person;
            // Every person has a mind, the driver in the seat too; their drives act in the next half.
            Minds.For(mapId, person.Id, world.Get<VehicleDriver>(person).Voice);
        }
    }

    /// <summary>Takes a street vehicle's driver with it: no orphan people when a car goes.</summary>
    private void RemoveDriver(string mapId, DemoVehicle v)
    {
        var person = v.DriverPerson;
        if (person == Entity.Null) return;
        v.DriverPerson = Entity.Null;
        if (_maps == null || !_maps.TryGetMap(mapId, out var world, out _, out _, out _) || !world.IsAlive(person)) return;
        int id = person.Id;
        Minds.Forget(mapId, id);
        _maps.DestroyEntity(mapId, person);
        Removed?.Invoke(mapId, id);
    }

    private static void SetOrAdd<T>(World world, Entity e, T component)
    {
        if (world.Has<T>(e)) world.Set(e, component); else world.Add(e, component);
    }

    /// <summary>OPENFPS_TRACE_SHUTTLE, read once: it was read from the environment per vehicle per tick.</summary>
    private static readonly string? TraceShuttle = System.Environment.GetEnvironmentVariable("OPENFPS_TRACE_SHUTTLE");

    public void Update(string mapId, World world, float dt, double? now = null, SpatialGrid<Entity>? grid = null)
    {
        using (PerfProbe.Measure("traffic.ensure")) { EnsureDrivers(mapId, world); EnsureWalkerMinds(mapId, world); }
        using (PerfProbe.Measure("traffic.streetlife")) UpdateStreetLife(mapId, world, dt);
        // Building doors pulled to behind the people from parked cars.
        using (PerfProbe.Measure("traffic.manners")) _manners.Update(mapId, world, dt);
        using (PerfProbe.Measure("traffic.index")) { IndexLanes(mapId); IndexCrosswalks(mapId); }
        using (PerfProbe.Measure("traffic.restore")) RestoreWalkers(mapId, world);
        var physicsView = grid != null ? ServerPhysicsView.Of(world, grid) : null;
        using (PerfProbe.Measure("traffic.loop"))
        foreach (var v in _vehicles)
        {
            if (v.MapId != mapId) continue;
            if (!world.IsAlive(v.Entity))
            {
                if (v.OnStreet) RemoveDriver(mapId, v);
                continue;
            }
            ref var t = ref world.Get<Transform>(v.Entity);
            ref var vel = ref world.Get<Velocity>(v.Entity);
            // Somebody shot dead stops where they fell until they are taken off the street (RetireWalker).
            // Frozen by the admin gun: held still, as the dead are, until it wears off.
            if (world.Has<DeadComponent>(v.Entity) || world.Has<OpenFPS.Server.Core.FrozenComponent>(v.Entity))
            {
                v.Speed = 0f;
                vel.Linear = Vector3.Zero;
                MathHelper.ToYawPitch(t.Rotation, out float heldHeading, out _);
                StepAttachedTrailer(world, v.Entity, new TractorPose(t.Position, heldHeading), Vector3.Zero, dt, physicsView,
                                    (id, label, sounds) => Heard?.Invoke(mapId, id, label, sounds));
                continue;
            }
            if (v.IsWalker && WalkerMindStep(mapId, world, v, dt, now)) continue;
            // An empty driver's seat is not driven: the car stands where it is.
            if (v.OnStreet && (v.DriverPerson == Entity.Null || !world.IsAlive(v.DriverPerson)))
            {
                v.DriverPerson = Entity.Null;
                v.Speed = 0f;
                vel.Linear = Vector3.Zero;
                v.Wheels?.Halt();
                if (v.Wheels != null) EncodeWheels(v);
                if (world.Has<VehicleComponent>(v.Entity)) world.Get<VehicleComponent>(v.Entity).Speed = 0f;
                MathHelper.ToYawPitch(t.Rotation, out float emptyHeading, out _);
                StepAttachedTrailer(world, v.Entity, new TractorPose(t.Position, emptyHeading), Vector3.Zero, dt, physicsView,
                                    (id, label, sounds) => Heard?.Invoke(mapId, id, label, sounds));
                continue;
            }
            v.Phase += dt;

            if (v.Line != null)
            {
                float speedBefore = v.Speed;
                bool parked = HoldParked(v, world, ref t, ref vel, dt);
                if (!parked) UpdateRacer(v, ref t, ref vel, dt);
                v.Braking = StopLampsLit(ref v.BrakeLampLeft, parked, speedBefore, v.Speed, dt);
                // A patrol car's siren, from how it is being driven this tick.
                if (v.Siren != null) v.SirenMode = v.Siren.Update(v.Speed, dt);
                // An aircraft lapping a circuit is flown along it and has no ground run: its flight path's lever.
                if (v.Air != null) v.Lever = MachinePower.FlightLever(vel.Linear);
                bool serving = v.DwellLeft > 0f && v.Stops.Length > 0
                               && string.Equals(v.Stops[v.NextStop].Kind, "bus_stop", StringComparison.OrdinalIgnoreCase);
                if (serving != v.ServingStop && world.Has<SoundEmitterComponent>(v.Entity))
                {
                    v.ServingStop = serving;
                    world.Get<SoundEmitterComponent>(v.Entity).ServingStop = serving;
                    AudioChanged?.Invoke(v.MapId, v.Entity.Id);
                }
                // OPENFPS_TRACE_SHUTTLE, as for shuttles: a racer that fails to stop looks like one with no stops.
                if (TraceShuttle is { } rtrace
                    && v.DisplayName.Contains(rtrace, StringComparison.OrdinalIgnoreCase)
                    && (int)(v.Phase * 2) != (int)((v.Phase - dt) * 2))
                    Log.Information("RACER {Name}: lap {Lap:F0}/{Len:F0} m speed {Speed:F1} "
                                  + "next stop {Next} at {At:F0} m, dwell {Dwell:F1}",
                                    v.DisplayName, v.Lap, v.Line.Length, v.Speed,
                                    v.Stops.Length == 0 ? -1 : v.NextStop,
                                    v.Stops.Length == 0 ? -1f : v.Stops[v.NextStop].At, v.DwellLeft);
                if (world.Has<VehicleComponent>(v.Entity))
                {
                    ref var rvc = ref world.Get<VehicleComponent>(v.Entity);
                    rvc.Speed = v.Speed;
                }
                MathHelper.ToYawPitch(t.Rotation, out float heading, out _);
                StepAttachedTrailer(world, v.Entity, new TractorPose(t.Position, heading), vel.Linear, dt, physicsView,
                                    (id, label, sounds) => Heard?.Invoke(mapId, id, label, sounds));
                continue;
            }

            // Where a shuttle is, twice a second, for a vehicle named by a substring:
            // OPENFPS_TRACE_SHUTTLE="Mower, garden 2" ./run-server.sh city. Settles from the server
            // whether something moves, which the client cannot tell for a slow machine.
            if (TraceShuttle is { } trace
                && v.DisplayName.Contains(trace, StringComparison.OrdinalIgnoreCase)
                && (int)(v.Phase * 2) != (int)((v.Phase - dt) * 2))
                Log.Information("SHUTTLE {Name}: {State} pos {Pos} speed {Speed:F2} progress {Prog:F1}",
                                v.DisplayName, v.Current, t.Position, v.Speed, v.Progress);

            // The tick its wheels leave the runway an aeroplane is still at take-off power: its ground run is
            // over and its velocity is still the roll's, level, which read alone is cruise.
            bool liftedOff = false;
            switch (v.Current)
            {
                case State.Waiting:
                    v.Speed = 0f;
                    vel.Linear = Vector3.Zero;
                    if (v.Phase >= v.WaitSeconds)
                    {
                        v.Current = State.Driving;
                        v.Phase = 0f;
                        v.Progress = 0f;
                    }
                    break;

                case State.Driving:
                {
                    float total = Vector3.Distance(v.From, v.To);
                    float target = v.SpeedsMetresPerSecond[v.Pass % v.SpeedsMetresPerSecond.Length];
                    float remaining = MathF.Max(0f, total - v.Progress);
                    // The speed the brakes allow with this much road left.
                    float allowed = MathF.Sqrt(MathF.Max(0f, 2f * v.Brake * remaining));
                    // An aeroplane coming down onto a runway does not stop in the air: it flies the
                    // approach at its approach speed, bleeds off to touchdown speed in the flare, and
                    // lands (AircraftGroundRun).
                    bool landing = Landing(v);
                    if (landing)
                    {
                        float vtd = v.Ground!.TouchdownSpeedMps;
                        if (v.ApproachSpeed > 0f) target = v.ApproachSpeed;
                        allowed = MathF.Sqrt(vtd * vtd + 2f * FlareDecel * remaining);
                    }
                    float want = MathF.Min(target, allowed);
                    if (v.Crossings.Length > 0) want = MathF.Min(want, KerbHold(v, total, dt));
                    if (want > v.Speed) v.Speed = MathF.Min(want, v.Speed + v.Accel * dt);
                    else v.Speed = MathF.Max(want, v.Speed - v.Brake * dt);
                    v.Progress += v.Speed * dt;
                    var dir = Vector3.Normalize(v.To - v.From);
                    t.Position = v.From + dir * MathF.Min(v.Progress, total);
                    vel.Linear = dir * v.Speed;
                    if (landing && v.Progress >= total - 0.05f)
                    {
                        v.Run = new AircraftGroundRun(v.Ground!, v.To, dir, v.Speed, v.WaitSeconds);
                        v.Current = State.Ground;
                        v.Phase = 0f;
                        Log.Information("{Name} touched down at {Speed:F0} m/s.", v.DisplayName, v.Speed);
                        break;
                    }
                    // Checked AFTER this tick's braking, so it waits for the brake to reach zero:
                    // with no road left the target is nought and the speed gets there on its own.
                    if (v.Progress >= total - 0.05f && v.Speed <= 1e-3f)
                    {
                        v.Speed = 0f;
                        vel.Linear = Vector3.Zero;
                        v.Current = State.Turning;
                        v.Phase = 0f;
                        v.HeadingFrom = v.Heading;
                        v.HeadingTo = v.Heading + MathF.PI;
                        (v.From, v.To) = (v.To, v.From);
                        v.Pass++;
                        v.ClearedFor = v.WaitingFor = null;
                        v.KerbWait = 0f;
                    }
                    break;
                }

                case State.Ground:
                {
                    // On the runway: the landing roll, the turn round, the hold and the take-off roll.
                    var run = v.Run!;
                    run.Update(dt);
                    t.Position = run.Position;
                    v.Heading = run.Heading;
                    v.Speed = run.Speed;
                    vel.Linear = run.Velocity;
                    if (run.State == AircraftGroundRun.Phase.Done)
                    {
                        // Wheels off at the touchdown point: the climb-out is the approach flown back.
                        (v.From, v.To) = (v.To, v.From);
                        v.Pass++;
                        v.Progress = 0f;
                        v.Run = null;
                        v.Current = State.Driving;
                        v.Phase = 0f;
                        liftedOff = true;
                        Log.Information("{Name} lifted off at {Speed:F0} m/s.", v.DisplayName, v.Speed);
                    }
                    break;
                }

                case State.Turning:
                {
                    float f = Math.Clamp(v.Phase / v.TurnSeconds, 0f, 1f);
                    float s = f * f * (3f - 2f * f);
                    v.Heading = v.HeadingFrom + (v.HeadingTo - v.HeadingFrom) * s;
                    vel.Linear = Vector3.Zero;
                    if (f >= 1f)
                    {
                        v.Heading = MathF.IEEERemainder(v.HeadingTo, 2f * MathF.PI);
                        v.Current = State.Waiting;
                        v.Phase = 0f;
                    }
                    break;
                }
            }
            t.Rotation = Quaternion.CreateFromYawPitchRoll(v.Heading, 0f, 0f);
            t.IsDirty = true;
            if (v.Air != null) v.Lever = liftedOff ? 1f : AircraftLever(v, t.Position, vel.Linear);
            if (v.Siren != null) v.SirenMode = v.Siren.Update(v.Speed, dt);
            if (v.Wheels != null)
            {
                // A shuttle runs a straight road: the wheels carry its braking and pulling away, and
                // nothing sideways.
                v.Wheels.Hold(v.Speed, dt > 0f ? (v.Speed - v.Wheels.Vx) / dt : 0f, 0f);
                v.TyreDemand = MathF.Min(2f, v.Wheels.MaxDemand);
                EncodeWheels(v);
            }
            if (world.Has<VehicleComponent>(v.Entity))
            {
                ref var vc = ref world.Get<VehicleComponent>(v.Entity);
                vc.Speed = v.Speed;
            }
            StepAttachedTrailer(world, v.Entity, new TractorPose(t.Position, HeadingOfTransform(in t)), vel.Linear, dt, physicsView,
                                (id, label, sounds) => Heard?.Invoke(mapId, id, label, sounds));
        }
        using (PerfProbe.Measure("traffic.apart")) KeepPeopleApart(mapId, world, dt);
    }

    private static float HeadingOfTransform(in Transform t)
    {
        MathHelper.ToYawPitch(t.Rotation, out float heading, out _);
        return heading;
    }

    /// <summary>An aircraft's power lever from what it is being flown through (MachinePower.AircraftLever).</summary>
    private static float AircraftLever(DemoVehicle v, Vector3 position, Vector3 velocity)
        => MachinePower.AircraftLever(v.Air!, v.Run, v.Current == State.Driving && Landing(v), position.Y - v.To.Y, velocity);

    /// <summary>An aircraft's power lever, 0..1 (EntityState.Lever). False for anything that is not an aircraft
    /// of ours on this map.</summary>
    public bool TryGetLever(string mapId, int entityId, out float lever)
    {
        if (_byEntity.TryGetValue((mapId, entityId), out var v) && v.Air != null) { lever = v.Lever; return true; }
        lever = 0f;
        return false;
    }

    /// <summary>What a patrol car in traffic has its siren doing (EntityState.Signals). False for anything
    /// with no siren, or not ours.</summary>
    /// <summary>Whether a vehicle on a line has its stop lamps lit; false for anything not driven on one.</summary>
    public bool TryGetBraking(string mapId, int entityId, out bool braking)
    {
        if (_byEntity.TryGetValue((mapId, entityId), out var v) && v.Line != null) { braking = v.Braking; return true; }
        braking = false;
        return false;
    }

    /// <summary>Deceleration above which a driver is on the brake pedal, m/s². A car lifting off in
    /// gear slows by under this (rolling resistance, drag and engine braking); the figure is an estimate.</summary>
    internal const float StopLampDecel = 1f;

    /// <summary>Seconds the stop lamps stay lit after the last tick that braked: a tick-to-tick wobble
    /// in a driven body's speed must not flicker them.</summary>
    internal const float StopLampHold = 0.3f;

    /// <summary>
    /// The stop lamps from the speed: lit while it falls faster than a lift alone slows a car, and
    /// while the vehicle stands in traffic, as a driver holds the pedal at a light. Off once parked.
    /// <paramref name="lampLeft"/> is the hold still to run, carried from tick to tick.
    /// </summary>
    internal static bool StopLampsLit(ref float lampLeft, bool parked, float speedBefore, float speedAfter, float dt)
    {
        bool pressing = !parked && dt > 0f
                        && ((speedBefore - speedAfter) / dt > StopLampDecel || MathF.Abs(speedAfter) < VehicleStep.StandstillSpeed);
        lampLeft = pressing ? StopLampHold : MathF.Max(0f, lampLeft - dt);
        return !parked && lampLeft > 0f;
    }

    public bool TryGetSiren(string mapId, int entityId, out SirenMode mode)
    {
        if (_byEntity.TryGetValue((mapId, entityId), out var v) && v.Siren != null) { mode = v.SirenMode; return true; }
        mode = SirenMode.Off;
        return false;
    }

    /// <summary>The flare's deceleration from approach speed to touchdown speed, m/s²: the last few
    /// hundred metres of an approach, with the power coming off.</summary>
    private const float FlareDecel = 0.6f;

    /// <summary>
    /// Whether this leg is an aeroplane landing: a preset with a ground run, on a leg that comes down
    /// by more than ten metres to within a few metres of the ground. Anything else turns at the end.
    /// </summary>
    private static bool Landing(DemoVehicle v)
        => v.Ground != null && v.To.Y < v.From.Y - 10f && v.To.Y < 5f;

    /// <summary>
    /// One tick of a vehicle on a line. The target speed is read a braking distance (v^2/2a) ahead,
    /// so it lifts before a corner as a driver does, and a car that stops shorter lifts later.
    /// </summary>
    private void UpdateRacer(DemoVehicle v, ref Transform t, ref Velocity vel, float dt)
    {
        var line = v.Line!;

        // At a stop: held at exactly zero, because the spring brakes, doors and kneel are all read
        // off the speed reaching zero and staying there.
        if (v.DwellLeft > 0f)
        {
            // At a crossing the crossing releases it, not the dwell: a timer once sent a car over
            // the rails with the train 87 m out.
            if (v.Stops.Length > 0
                && string.Equals(v.Stops[v.NextStop].Kind, "crossing", StringComparison.OrdinalIgnoreCase)
                && _crossings != null)
            {
                line.Sample(v.Stops[v.NextStop].At, out var gate, out _, out _);
                v.DwellLeft = _crossings.IsClosedAt(v.MapId, gate) ? 1f : 0f;
            }
            v.DwellLeft -= dt;
            Halt(v);
            vel.Linear = Vector3.Zero;
            line.Sample(v.Lap, out Vector3 at, out float hdg, out _);
            if (v.Driver != null) v.Driver.Pose(line, v.Lap, out at, out hdg);
            t.Position = at;
            t.Rotation = Quaternion.CreateFromYawPitchRoll(hdg, 0f, 0f);
            t.IsDirty = true;
            if (v.DwellLeft <= 0f && v.Stops.Length > 0)
            {
                v.LeftStop = v.NextStop;
                v.LeftAtLap = v.Lap;
            }
            return;
        }

        float lookahead = MathF.Max(8f, v.Speed * v.Speed / (2f * v.Brake));
        line.Sample(v.Lap, out Vector3 here, out float heading, out _, out float cornerLimit);
        // The slowest of the whole stretch ahead, not its far end: see RaceLine.SlowestWithin.
        float want = line.SlowestWithin(v.Lap, lookahead);
        // A wet road, and the rain: a little slower than the road allows (StreetLife).
        if (_streetLife.TryGetValue(v.MapId, out var weatherLife)) want *= 1f - RainCaution(v.MapId, weatherLife).Speed;
        // Steered on its tyres, it looks twice its braking distance ahead: braking while cornering sheds less.
        if (v.Driver != null) want = MathF.Min(want, line.BendSpeedWithin(v.Lap, 2f * lookahead, v.CorneringG, v.Brake, v.CornerSpeed,
                                                                         DriverSteering.ComfortSideFriction));

        // Everything it stops for below slows it on v = sqrt(2 a s): the deceleration is real, and the
        // client's air system reads it as the service brakes.
        // A hard stop brakes near what the tyres give; the squeal comes from that demand, not from a cue.
        float brake = v.Brake;
        if (v.HardBrakeLeft > 0f)
        {
            v.HardBrakeLeft -= dt;
            want = MathF.Min(want, v.HardBrakeTo);
            brake = MathF.Max(v.Brake, v.HardBrakeDecel);
        }

        // Parking: over the last few car lengths it eases across to the kerb, out of the lane.
        if (v.Park is { Phase: ParkPhase.Approach } pk)
        {
            float toPark = pk.Spot.At - v.Lap;
            if (toPark < -1f) toPark += line.Length;
            want = MathF.Min(want, MathF.Sqrt(MathF.Max(0f, 2f * brake * MathF.Max(0f, toPark))));
            v.KerbShift = pk.Spot.Shift * Math.Clamp(1f - (toPark - 2f) / 22f, 0f, 1f);
            if (toPark <= 0.6f && CanHalt(v.Speed, brake, dt))
            {
                Halt(v);
                vel.Linear = Vector3.Zero;
                pk.Phase = ParkPhase.Parked;
                pk.Clock = 0f;
                return;
            }
        }
        else if (v.Park is { Phase: ParkPhase.PullOut } po)
        {
            float gone = v.Lap - po.Spot.At;
            if (gone < 0f) gone += line.Length;
            v.KerbShift = po.Spot.Shift * Math.Clamp(1f - gone / 18f, 0f, 1f);
            if (gone > 18f) { v.KerbShift = 0f; v.Park = null; }
        }

        // A junction: slow to look if it gives way, and stand at the line if it must (Junctions).
        var (toHold, look) = JunctionHold(v, dt);
        if (look < float.MaxValue && toHold == float.MaxValue)
        {
            // On the lane JunctionHold measured: the lap may already put a vehicle short of the line in the junction.
            var (leg, along) = WhereOnLane(v);
            if (along < 0f) ShortOfTheLine(v, ref leg, ref along);
            float toLine = v.Route!.Legs[leg].Segment.LengthMetres - along;
            want = MathF.Min(want, MathF.Sqrt(look * look + 2f * v.Brake * MathF.Max(0f, toLine)));
        }
        if (toHold < float.MaxValue)
        {
            want = MathF.Min(want, MathF.Sqrt(2f * v.Brake * toHold));
            if (toHold <= 0.3f && CanHalt(v.Speed, v.Brake, dt)) { Halt(v); vel.Linear = Vector3.Zero; return; }
        }

        // Somebody on a crossing ahead: past the ordinary curve, a driver who has started stopping
        // brakes harder (CrosswalkHold).
        float toCrosswalk = CrosswalkHold(v, dt, out float crosswalkBrake);
        if (toCrosswalk < float.MaxValue)
        {
            brake = MathF.Max(brake, crosswalkBrake);
            want = MathF.Min(want, MathF.Sqrt(2f * v.Brake * toCrosswalk));
            if (toCrosswalk <= 0.3f && CanHalt(v.Speed, brake, dt)) { Halt(v); vel.Linear = Vector3.Zero; return; }
        }

        float toStop = DistanceToNextStop(v, line);
        if (toStop < float.MaxValue)
        {
            want = MathF.Min(want, MathF.Sqrt(MathF.Max(0f, 2f * v.Brake * toStop)));
            if (toStop <= 0.6f && CanHalt(v.Speed, v.Brake, dt))
            {
                v.DwellLeft = MathF.Max(0.5f, v.Stops[v.NextStop].Dwell);
                Halt(v);
                vel.Linear = Vector3.Zero;
                return;
            }
        }

        float wasSpeed = v.Speed;
        float accel = v.Accel;
        // In a bend a driver pulls away only with what the cornering leaves of the comfortable
        // ellipse, as RaceLine.BendSpeedWithin plans the braking.
        if (v.Driver != null)
        {
            float lateral = MathF.Max(v.Speed * v.Speed * MathF.Abs(line.CurvatureAt(v.Lap)), MathF.Abs(v.Wheels!.Ay));
            float side = MathF.Min(v.CorneringG, DriverSteering.ComfortSideFriction(v.Speed)) * v.Gravity;
            float used = lateral / side;
            accel *= MathF.Sqrt(MathF.Max(0f, 1f - used * used));
        }
        if (want > v.Speed) v.Speed = MathF.Min(want, v.Speed + accel * dt);
        else v.Speed = MathF.Max(want, v.Speed - brake * dt);
        Follow(v, wasSpeed, dt);

        // On the roads the speed above is only what the driver asks the tyres for: the body moves
        // under them and where it ends up is read back against the line.
        if (v.Driver != null)
        {
            SurfaceUnder(v);
            float gained = v.Driver.Drive(line, v.Lap, v.Speed, v.KerbShift, dt);
            var body = v.Wheels!;
            v.Speed = body.Vx;
            v.TyreDemand = MathF.Min(2f, body.MaxDemand);
            Advance(v, line, gained);
            v.Driver.Pose(line, v.Lap, out here, out heading);
            t.Position = here;
            t.Rotation = Quaternion.CreateFromYawPitchRoll(heading, 0f, 0f);
            t.IsDirty = true;
            var fwd = new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading));
            vel.Linear = fwd * body.Vx + RightOf(heading) * body.Vy;
            EncodeWheels(v);
            return;
        }

        // The fraction of the tyres' grip in use: lateral and longitudinal in quadrature (one friction
        // circle). Lateral is (v / cornerLimit)^2 * (CorneringG / Grip): measured against the cornering
        // limit (which has the banking in it), not the speed limit, or every car flat out on a straight
        // would screech; and scaled to the grip, or every bus would screech through every junction.
        // With GripG unset the scale is one and the speedway is unchanged.
        float cornerShare = v.Grip > 0.01f ? Math.Clamp(v.CorneringG / v.Grip, 0f, 1f) : 1f;
        float latFraction = float.IsInfinity(cornerLimit) || cornerLimit < 0.5f
            ? 0f
            : (v.Speed / cornerLimit) * (v.Speed / cornerLimit) * cornerShare;
        float longFraction = v.Grip > 0.01f ? MathF.Abs(v.Speed - wasSpeed) / MathF.Max(1e-4f, dt) / (v.Grip * v.Gravity) : 0f;
        v.TyreDemand = MathF.Min(2f, MathF.Sqrt(latFraction * latFraction + longFraction * longFraction));

        Advance(v, line, v.Speed * dt);

        line.Sample(v.Lap, out here, out heading, out _);
        t.Position = here + (v.KerbShift != 0f ? RightOf(heading) * v.KerbShift : Vector3.Zero);
        t.Rotation = Quaternion.CreateFromYawPitchRoll(heading, 0f, 0f);
        t.IsDirty = true;
        vel.Linear = new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading)) * v.Speed;
        if (v.Wheels != null)
        {
            WaterUnderLine(v);
            HoldWheels(v, line, (v.Speed - wasSpeed) / MathF.Max(1e-4f, dt));
            EncodeWheels(v);
        }
    }

    /// <summary>Moves a vehicle along its line, counting the laps.</summary>
    private static void Advance(DemoVehicle v, RaceLine line, float metres)
    {
        float before = v.Lap;
        v.Lap += metres;
        if (v.Lap >= line.Length) { v.Lap -= line.Length; v.Laps++; }
        else if (v.Lap < 0f) v.Lap += line.Length;
        else if (before > v.Lap) v.Laps++;
    }

    /// <summary>Brought to rest where it is: the speed the logic reads and the body under it.</summary>
    private static void Halt(DemoVehicle v)
    {
        v.Speed = 0f;
        v.Wheels?.Halt();
    }

    /// <summary>
    /// The wheels of a vehicle held to its racing line: the loads and slips that holding the line
    /// at this speed asks of them, banking included. In the plane of a surface banked by theta
    /// toward the inside of the turn, a car cornering at a = v^2 k needs a cos(theta) - g sin(theta)
    /// from its tyres and is pressed into the road by g cos(theta) + a sin(theta): the balance
    /// <see cref="RaceLine"/> already sets its corner speeds by.
    /// </summary>
    private static void HoldWheels(DemoVehicle v, RaceLine line, float accel)
    {
        float k = line.CurvatureAt(v.Lap);
        float centripetal = v.Speed * v.Speed * MathF.Abs(k);
        // The line banks any curve; the last few metres of curvature on a straight are not a turn.
        float bank = MathF.Abs(k) > 1f / 2000f ? line.BankingDegrees * MathF.PI / 180f : 0f;
        float inPlane = centripetal * MathF.Cos(bank) - v.Gravity * MathF.Sin(bank);
        float normal = v.Gravity * MathF.Cos(bank) + centripetal * MathF.Sin(bank);
        v.Wheels!.Hold(v.Speed, accel, MathF.Sign(k) * inPlane, normal);
    }

    /// <summary>The road under each wheel of a vehicle on the roads, from the road's surface data.</summary>
    private static void SurfaceUnder(DemoVehicle v)
    {
        var body = v.Wheels!;
        if (v.Route == null) return;
        var (leg, along) = v.Route.LegAt(v.Lap * v.RouteScale);
        var seg = v.Route.Legs[leg].Segment;
        // Snow lying on the carriageway is what the tyres meet, or the ice it has been pressed and refrozen to under
        // each wheel, and the loose snow left there is what they sink into and push. The roads know no tunnels or bridges over them, as their water does not, so it lies on every lane.
        var lying = SnowSystem.LyingOn(v.MapId);
        string? snow = lying.Road;
        for (int i = 0; i < body.Wheels.Length; i++)
        {
            ref var w = ref body.Wheels[i];
            float at = along + w.X;
            // In the junction, before the lane starts or past its end: the junction's own surface.
            string material = at < 0f || at > seg.LengthMetres
                ? RoadData.DefaultSurface
                : RoadNetwork.SurfaceAt(seg.Road, seg.StartAlongRoad + seg.Lane.Direction * at);
            w.Surface = RoadSurfaces.IndexOf(material);
            w.SurfaceGrip = RoadSurfaces.GripOf(w.Surface);
            // The water under it, from where it is across the road: the lane's offset from the crown,
            // the wheel's own track and any shift toward the kerb, each on the side the lane runs.
            int dir = seg.Lane.Direction >= 0 ? 1 : -1;
            float alongRoad = seg.StartAlongRoad + dir * Math.Clamp(at, 0f, seg.LengthMetres);
            float lateral = seg.Lane.OffsetMetres + dir * (w.Y + v.KerbShift);
            body.SetWater(i, RoadWaterSystem.WaterOn(v.MapId, seg.Road, alongRoad, lateral, w.Surface));
            if (snow != null) body.SetSurface(i, RoadSurfaces.IndexOf(TopUnder(lying, v, i, snow)));
            var (loose, density) = snow != null && lying.Tracks is { } tracks
                ? tracks.LooseUnder(v.Entity.Id, i, OpenFPS.Environment.SnowBed.Road)
                : (0f, 0f);
            body.SetSnow(i, loose, density);
        }
    }

    /// <summary>The snow or ice under wheel <paramref name="i"/> of <paramref name="v"/> as it last pressed the snow
    /// (SnowSystem.Press), where the road bed's top is <paramref name="road"/>.</summary>
    private static string TopUnder(OpenFPS.Environment.SnowLying lying, DemoVehicle v, int i, string road)
        => lying.Tracks?.TopUnder(v.Entity.Id, i, OpenFPS.Environment.SnowBed.Road, road) ?? road;

    /// <summary>The water under each wheel of a vehicle held to a line off the roads (a track): the
    /// surface's own texture and a sheet a lane's width down the cross-fall.</summary>
    private static void WaterUnderLine(DemoVehicle v)
    {
        var body = v.Wheels!;
        var water = RoadWaterSystem.WaterOf(v.MapId);
        // A line is a road too: snow lying on the carriageway is its surface, gone again when the snow is, and the
        // water is the road's own (asphalt).
        var lying = SnowSystem.LyingOn(v.MapId);
        string? snow = lying.Road;
        byte road = RoadSurfaces.IndexOf(RoadSurfaces.Default);
        for (int i = 0; i < body.Wheels.Length; i++)
        {
            if (snow != null) body.SetSurface(i, RoadSurfaces.IndexOf(TopUnder(lying, v, i, snow)));
            else if (OpenFPS.Environment.SnowGround.IsSnow(RoadSurfaces.NameOf(body.Wheels[i].Surface))) body.SetSurface(i, road);
            body.SetWater(i, water?.WaterMm(snow != null ? road : body.Wheels[i].Surface, 2f, float.PositiveInfinity, 0f) ?? 0f);
        }
    }

    private static void EncodeWheels(DemoVehicle v)
    {
        var body = v.Wheels!;
        var wire = v.WireWheels!;
        for (int i = 0; i < wire.Length; i++)
        {
            ref var w = ref body.Wheels[i];
            // A steered wheel goes on the wire turned to the left of straight ahead; a fixed one is zero.
            wire[i] = OpenFPS.Physics.WheelState.Encode(w.Load, w.AngularSpeed, w.SlipRatio, w.SlipAngle, w.Surface, w.Demand, w.Water,
                                                        swivel: -w.SteerAngle);
        }
    }

    /// <summary>A vehicle's wheels as last worked out, or false for anything without them.</summary>
    public bool TryGetWheels(string mapId, int entityId, out OpenFPS.Physics.WheelState[]? wheels)
    {
        wheels = _byEntity.TryGetValue((mapId, entityId), out var v) ? v.WireWheels : null;
        return wheels != null;
    }

    /// <summary>
    /// Whether a vehicle this slow can be brought to rest in one tick on its own brake. Not a fixed
    /// release speed: zeroing 1.2 m/s in a tick is 36 m/s^2, a lurch the engine is handed as its target.
    /// </summary>
    private static bool CanHalt(float speed, float brake, float dt) => speed <= brake * dt + 1e-3f;

    /// <summary>
    /// Road left to the next stop this vehicle must actually make, metres, or MaxValue if there is
    /// none ahead. Sets <see cref="DemoVehicle.NextStop"/> to whichever that is. Scans every stop each
    /// tick: an index advanced on arrival drove over a stop while locked on to one further ahead.
    /// An open crossing is not a stop.
    /// </summary>
    private float DistanceToNextStop(DemoVehicle v, RaceLine line)
    {
        if (v.Stops.Length == 0) return float.MaxValue;
        float best = float.MaxValue;
        int bestIdx = -1;
        for (int i = 0; i < v.Stops.Length; i++)
        {
            float d = v.Stops[i].At - v.Lap;
            if (d < -1f) d += line.Length;              // it is round the other side
            if (d >= best) continue;

            // The one just served, until 25 m clear of it, or it is served again for ever.
            if (i == v.LeftStop)
            {
                float since = v.Lap - v.LeftAtLap;
                if (since < 0f) since += line.Length;
                if (since < 25f) continue;
            }

            if (string.Equals(v.Stops[i].Kind, "crossing", StringComparison.OrdinalIgnoreCase))
            {
                line.Sample(v.Stops[i].At, out var gate, out _, out _);
                if (_crossings == null || !_crossings.IsClosedAt(v.MapId, gate)) continue;
            }

            best = d; bestIdx = i;
        }
        if (bestIdx < 0) return float.MaxValue;
        v.NextStop = bestIdx;
        return MathF.Max(0f, best);
    }

    private CrossingSystem? _crossings;

    /// <summary>
    /// Hands the road the crossings, so a stop of kind "crossing" can ask whether it is closed. One
    /// way only: the road reads the crossing, the crossing reads the trains, the trains read nothing.
    /// </summary>
    public void SetCrossings(CrossingSystem crossings) => _crossings = crossings;

    /// <summary>How hard a vehicle is working its tyres, 0..2 with 1 the limit. False for anything
    /// that is not one of ours.</summary>
    public bool TryGetTyreDemand(string mapId, int entityId, out float demand)
    {
        if (_byEntity.TryGetValue((mapId, entityId), out var v)) { demand = v.TyreDemand; return true; }
        demand = 0f;
        return false;
    }

    public int Count => _vehicles.Count;

    /// <summary>What a vehicle is doing right now, for tests.</summary>
    internal readonly record struct Inspection(float Speed, float Lap, int Laps, float DwellLeft, float KerbShift,
                                               float TyreDemand, float LapLength, int NextStop, float Brake, float Accel,
                                               bool OnStreet, string Horn, float Wait,
                                               int Spots, string Park, int ParkStep, float SpotAt, float SpotShift);

    internal bool TryInspect(string mapId, int entityId, out Inspection state)
    {
        foreach (var v in _vehicles)
            if (v.MapId == mapId && v.Entity.Id == entityId)
            {
                state = new Inspection(v.Speed, v.Lap, v.Laps, v.DwellLeft, v.KerbShift, v.TyreDemand,
                                       v.Line?.Length ?? 0f, v.NextStop, v.Brake, v.Accel, v.OnStreet, v.Horn, v.WaitSeconds,
                                       v.Spots.Count, v.Park?.Phase.ToString() ?? "", v.Park?.Step ?? -1,
                                       v.Park?.Spot.At ?? -1f, v.Park?.Spot.Shift ?? 0f);
                return true;
            }
        state = default;
        return false;
    }
}
