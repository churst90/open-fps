// The server's state, start and shutdown, and the helpers every part shares.
using System.Diagnostics;
using System.Numerics;
using LiteNetLib;
using Serilog;
using Arch.Core;
using NetworkEntityState = OpenFPS.Common.Networking.EntityState;
using OpenFPS.Common;
using OpenFPS.Physics;
using OpenFPS.Common.Networking;
using OpenFPS.Common.Components;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Server.Services;
using OpenFPS.Geometry;
using OpenFPS.Acoustics;
using OpenFPS.Sound;
using OpenFPS.Environment;
using OpenFPS.Models;
using static OpenFPS.Common.PhysicsConstants;

namespace OpenFPS.Server;

public partial class GameServer
{
    /// <summary>The server's clock: seconds, monotonic, never reset. What stamps a moment here (a death, a line
    /// spoken, a crowd's reaction) and what later asks how long ago it was read this one.</summary>
    public IAudioClock Clock { get; } = new StopwatchAudioClock();

    private readonly NetworkService _network = new();
    private SessionManager _sessions = new();
    private readonly WorldEnvironmentSystem _environment = new();

    /// <summary>The weather: time, season, sky and wind, for every map (/weather sets it).</summary>
    public WorldEnvironmentSystem WorldEnvironment => _environment;
    /// <summary>When and where the storm flashes. The thunder is each client's own (see EmitStrike).</summary>
    private readonly LightningSystem _lightning = new();

    private FireSystem? _fires;
    /// <summary>Fire on every map: what can burn, what is burning and what catches (docs/FIRE.md 12).</summary>
    public FireSystem Fires => _fires ??= new FireSystem(SyncAudioComponent);
    private MapRepository _mapRepo = null!;
    private MapManager _maps = null!;
    private readonly IUserRepository _userRepo;
    /// <summary>The accounts and entries money moves between; null in a test rig that has no database.</summary>
    private readonly MoneyLedger? _ledger;
    private CommandHandler _commands = null!;
    /// <summary>Definitions to send again at the next broadcast, by map and entity id; a null map is the
    /// id on whichever map has it, for a caller that does not say.</summary>
    private readonly System.Collections.Concurrent.ConcurrentQueue<(string? MapId, int Id)> _dirtyAudioEntities = new();
    private readonly VehicleSystem _vehicles = new();
    private readonly PedestrianSpeech _speech = new();
    /// <summary>The server's hearing and sight, one graph per map, made from its own fixed things.</summary>
    private Core.ServerHearing? _hearing;
    /// <summary>The minds of every person, shared by the ears, the walkers and Alex.</summary>
    private readonly PeopleMinds _minds = new();
    private readonly CharacterSystem _characters = new() { FindInSteps = true };
    private readonly RailSystem _rail = new();
    private CrossingSystem _crossings = null!;

    private readonly OccupancySystem _occupancy = new();
    private readonly DoorSystem _doors = new();
    /// <summary>Each map's moving air, fed after its last movement; no reader makes sound from it yet.</summary>
    private readonly AirFieldSystem _airFields = new();
    /// <summary>Each map's leaf litter, seeded from its land cover and stepped once a second.</summary>
    private readonly LitterSystem _litter = new();
    private CompositeService _composites = null!;
    private OccupancyService _seats = null!;
    private HandsService _hands = null!;
    private CameraService _camera = null!;
    private PushingService _pushing = null!;
    /// <summary>Where a player was, their health and their things, kept while they are away. Null in a
    /// test rig until Attach.</summary>
    private PlayerStore? _store;
    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _commandBuffer = new();

    private readonly MessageDispatcher _dispatcher = new();

    // Who may log in and create accounts, and how often: the limits and the lockout live there. See
    // docs/SERVER_SECURITY.md.
    private readonly AuthService _auth;

    /// <summary>Logins being checked off the tick thread now. Past <see cref="MaxPendingLogins"/> a new one
    /// is told the server is busy, not queued: bcrypt is slow on purpose, and a queue is something an
    /// attacker can fill.</summary>
    private int _pendingLogins;
    public const int MaxPendingLogins = 8;

    /// <summary>A connection that has not logged in by now is closed.</summary>
    public static readonly TimeSpan LoginTimeout = TimeSpan.FromSeconds(120);
    private FriendRepository _friends = null!;
    /// <summary>Roles administrators made (/role). In memory until Run gives it its file.</summary>
    public RoleRepository Roles { get; private set; } = new RoleRepository(null);
    /// <summary>The teams players have made (teams.json). Null in a test rig that has none; Start()
    /// always makes one. Read at spawn, so a body is born wearing its team.</summary>
    public TeamRepository? Teams { get; set; }
    private MudGateway _mudGateway = null!;
    private readonly ServerStateUpdate _reusableBroadcast = new();
    private readonly ServerStateUpdate _reliableBroadcast = new();

    public GameServer(IUserRepository userRepo, MoneyLedger? ledger = null)
    {
        _userRepo = userRepo;
        _ledger = ledger;
        _auth = new AuthService(userRepo);
        // Nothing but a login or a registration is heard from a connection that has not logged in.
        _dispatcher.IsAuthenticated = id => _sessions.TryGetSession(id, out _);
        // Limits follow the account, so reconnecting does not refill them.
        _dispatcher.KeyOf = id => _sessions.TryGetSession(id, out var s) ? s.Username : null;
    }

    /// <summary>The login rules and their state, for the admin's commands.</summary>
    public AuthService Auth => _auth;

    /// <summary>Every message sent to a session, as it is sent. Tests watch it; nothing else should.</summary>
    internal Action<UserSession, IMessage>? Sent;

    /// <summary>Every message the world-state broadcast sends, as it is sent. Tests watch it; with it set,
    /// a session with no socket is broadcast to as well, so the broadcast can be run without one.</summary>
    internal Action<UserSession, IMessage>? Broadcasted;

    /// <summary>One world-state broadcast, as the tick runs it. For tests.</summary>
    internal void BroadcastForTest(long tick) => BroadcastWorldState(tick);

    public void EnqueueCommand(Action action) => _commandBuffer.Enqueue(action);

    /// <summary>Things to do on the tick thread a while from now (a teleporter's charge), by when.</summary>
    private readonly List<(DateTime DueUtc, Action Run)> _later = new();

    /// <summary>Runs <paramref name="action"/> on the tick thread once <paramref name="delay"/> has passed:
    /// at the first command drain after it. A zero delay runs it in the drain that is running now.</summary>
    public void After(TimeSpan delay, Action action)
    {
        lock (_later) _later.Add((DateTime.UtcNow + delay, action));
    }

    /// <summary>The traffic, walkers and parked aircraft: what /spawn and /give add to.</summary>
    public VehicleSystem Vehicles => _vehicles;
    /// <summary>People with names on the maps (Alex), and what the street says.</summary>
    public CharacterSystem Characters => _characters;
    public PedestrianSpeech StreetSpeech => _speech;
    /// <summary>The trains: what /spawn train adds to.</summary>
    public RailSystem Rail => _rail;

    /// <summary>Takes out the delayed actions that are due, in the order they were asked for.</summary>
    private List<Action> TakeDue()
    {
        var due = new List<Action>();
        lock (_later)
        {
            if (_later.Count == 0) return due;
            var now = DateTime.UtcNow;
            for (int i = 0; i < _later.Count; i++)
                if (_later[i].DueUtc <= now) { due.Add(_later[i].Run); _later.RemoveAt(i--); }
        }
        return due;
    }

    /// <summary>The one world (docs/WORLD_STREAMING.md, stage 2): its frames, tiles and places. Null on a
    /// server started without it (a test's).</summary>
    public OpenFPS.Server.OneWorld.WorldMaps? World { get; private set; }

    /// <summary>The world's store and the service that makes its tiles, from the server's world.json. A test
    /// gives its own survey, land cover and features; with no survey given, the real ones are asked over the
    /// network (and the land cover and roads too, as world.json says).</summary>
    public void StartWorld(OpenFPS.Server.OneWorld.WorldSettings settings, OpenFPS.Server.OneWorld.IElevationSource? survey = null,
                           OpenFPS.Server.OneWorld.ILandCoverSource? landCover = null, OpenFPS.Server.OneWorld.WorldFeatures? features = null)
    {
        try
        {
            var store = new OpenFPS.Server.OneWorld.WorldStore(Roots.Store(settings), settings.CapBytes);
            bool real = survey == null && settings.Generate;
            survey ??= settings.Generate ? new OpenFPS.Server.OneWorld.Usgs3Dep() : new OpenFPS.Server.OneWorld.NoNewTiles();
            var service = new OpenFPS.Server.OneWorld.WorldTileService(store, survey, settings.MaxAtOnce);
            // The ground's materials from ESA WorldCover, its blocks kept in the store's regional cache.
            if (landCover == null && real && settings.LandCover)
                landCover = new OpenFPS.Server.OneWorld.EsaWorldCover(Path.Combine(store.Root, "sources", "worldcover"));
            service.LandCover = landCover;
            // The roads from OpenStreetMap and the buildings from Overture, their regions kept in the same cache.
            if (features == null && real && settings.OpenStreetMap)
                features = new OpenFPS.Server.OneWorld.WorldFeatures(
                    new OpenFPS.Server.OneWorld.OverpassRegions(Path.Combine(store.Root, "sources", "osm")),
                    _maps!.Prefabs.ToDictionary(kv => kv.Key, kv => kv.Value.ColliderSize ?? Vector3.One, StringComparer.OrdinalIgnoreCase),
                    settings.Buildings ? new OpenFPS.Server.OneWorld.OvertureBuildings(Path.Combine(store.Root, "sources", "overture")) : null,
                    OpenFPS.Server.OneWorld.WorldBuildings.PrefabsFrom(_maps.Prefabs));
            // The maps of real places, copied into the world's tiles; tiles copied from an older map go.
            var copied = OpenFPS.Server.OneWorld.WorldPlaces.FromMaps(_maps);
            if (features != null) features.IsPlaced = k => copied.TryGetPlace(k, out _);
            service.Features = features;
            int stale = copied.DropStale(store);
            if (stale > 0) Log.Information("World: {Count} stored tile(s) of the places will be copied again from their maps.", stale);
            World = new OpenFPS.Server.OneWorld.WorldMaps(_maps, service, () => _sessions.GetAllSessions(),
                                                        OpenFPS.Server.OneWorld.WorldMaps.LoadPlaces(_maps, Roots.Places), copied);
            // A frame over a real place has its traffic.
            World.FrameMade += mapId => EnqueueCommand(() => _vehicles?.SpawnMap(_maps, _composites, mapId));
            // The rings round the listed places, made after anything a player wants.
            if (settings.Generate && settings.Prebuild) World.Prebuild();
            Log.Information("World: tiles kept in {Path}, at most {Cap:F1} GB ({Have:F2} GB in {Count} tiles now); {Places} place(s) to arrive at; {Making}.",
                            store.Root, store.CapBytes / 1073741824.0, store.TotalBytes / 1073741824.0, store.Count, World.Places.Count,
                            !settings.Generate ? "no new tiles made"
                            : "new tiles made from USGS 3DEP" + (service.LandCover != null ? ", ESA WorldCover" : "") + (features != null ? " and OpenStreetMap" : "") + (features?.Buildings != null ? ", buildings from Overture" : ""));
            // A cap the disk cannot hold fills the disk before the cap is reached.
            try
            {
                long free = new DriveInfo(store.Root).AvailableFreeSpace;
                if (free + store.TotalBytes < store.CapBytes)
                    Log.Warning("World: the disk under {Path} has {Free:F1} GB free, less than the store's cap of {Cap:F1} GB; "
                                + "set CapGigabytes in world.json below what the disk can spare, or StorePath to a bigger disk.",
                                store.Root, free / 1073741824.0, store.CapBytes / 1073741824.0);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "World: could not be started; the maps work as before.");
            World = null;
        }
    }

    /// <summary>The world's part of a tick, and the commands it queues: for a test without the loop.</summary>
    internal void WorldTickForTest()
    {
        DrainCommandBuffer();
        World?.Update(ArriveInWorld);
        World?.SettleForTest();
        DrainCommandBuffer();
    }

    /// <summary>Gives an unstarted server the maps and sessions a test built, so <see cref="MoveToMap"/>
    /// and spawning run without a socket.</summary>
    public void Attach(MapManager maps, SessionManager sessions, OccupancyService? seats = null, HandsService? hands = null)
    {
        _maps = maps;
        _sessions = sessions;
        _seats = seats!;
        _hands = hands!;
        _store = new PlayerStore(_userRepo, maps, hands ?? new HandsService(maps), Clock);
    }

    /// <summary>Runs everything queued for the tick thread, the only place other threads' world changes
    /// (the MUD gateway, commands, despawns) may happen. Returns how many ran.</summary>
    public int DrainCommandBuffer()
    {
        int ran = 0;
        // The queue, then whatever is due (which may queue more), until both are empty: a few rounds
        // at most, so a delayed action that queues a change of map has it done in the same drain.
        for (int round = 0; round < 4; round++)
        {
            while (_commandBuffer.TryDequeue(out var cmd))
            {
                ran++;
                try { cmd(); }
                catch (Exception ex) { Log.Error(ex, "Buffered command threw."); }
            }
            var due = TakeDue();
            if (due.Count == 0) break;
            foreach (var action in due)
            {
                ran++;
                try { action(); }
                catch (Exception ex) { Log.Error(ex, "Delayed command threw."); }
            }
        }
        return ran;
    }

    private volatile bool _isRunning = true;
    private long _currentTick = 0;

    /// <summary>The tick the simulation has reached. A ledger entry's time is this, passed in by the command.</summary>
    public long CurrentTick => _currentTick;

    /// <summary>Asks the loop to finish the tick and shut down. Safe from a signal handler on any thread:
    /// teardown runs on the loop thread, so nothing is disposed under a simulation step.</summary>
    public void Stop() => _isRunning = false;

    private long _definitionVersion;

    /// <summary>The models the world editor has changed, every version kept (model_versions/). In memory
    /// only until <see cref="Start"/> gives it its folder.</summary>
    public OpenFPS.Server.Editor.ModelStore Models { get; set; } = new(null);

    /// <summary>The entities whose definitions go out again at the next broadcast. For tests.</summary>
    internal IReadOnlyCollection<int> PendingDefinitionResends => _dirtyAudioEntities.Select(x => x.Id).ToArray();

    /// <summary>
    /// Puts a player's team on their body and re-sends its definition, which carries the team and is
    /// otherwise sent once: without it a teammate's beacon would keep its old tone until they rejoined.
    /// On the tick thread.
    /// </summary>
    public void RefreshTeam(string username)
    {
        if (Teams == null) return;
        var session = _sessions.GetAllSessions().FirstOrDefault(s => s.Username.Equals(username, StringComparison.OrdinalIgnoreCase));
        if (session == null || session.Entity == Entity.Null) return;
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out _, out _) || !world.IsAlive(session.Entity)) return;
        if (!world.Has<PlayerComponent>(session.Entity)) return;
        ref var player = ref world.Get<PlayerComponent>(session.Entity);
        string team = Teams.NameOf(session.Username);
        if (player.Team == team) return;
        player.Team = team;
        SyncAudioComponent(session.Entity.Id);
    }

    private readonly List<LiteNetLib.NetPeer> _voicePeers = new();

    // The sessions told of a slide last tick, by connection: the one each is told once that its last slide stopped.
    private readonly HashSet<int> _toldSlides = new();

    private readonly List<HeldSky> _heldSkies = new();

    /// <summary>Travels with every event so two of the same thing do not render bit-identically (twenty
    /// identical rounds read as a recording). One for all clients, so players together hear the same.</summary>
    private int _audioEventSeed = 1;

    // The tick rate lives in PhysicsConstants — the client predicts against the same number.
    private const double TickTimeMs = 1000.0 / PhysicsConstants.TickRate;

    /// <summary>Ticks one pass of the loop may run back to back. Six, each with its broadcast, took long enough
    /// to bank the next six (docs/SERVER_PLAN.md); time beyond this is dropped and credited to the players' inputs.</summary>
    public const int MaxCatchUpTicks = 3;

    /// <summary>
    /// Where the world is read from and kept (OpenFPS.World reads only what it is told): the maps, prefabs and
    /// composites folders, world.json and world_places.json, from the working folder. Started from the
    /// repository's root instead, the maps and the composites are found under OpenFPS.Server, as they always were.
    /// </summary>
    public OpenFPS.Server.OneWorld.WorldRoots Roots { get; set; } = ServerRoots();

    internal static OpenFPS.Server.OneWorld.WorldRoots ServerRoots()
    {
        static string Found(string folder)
            => !Directory.Exists(folder) && Directory.Exists(Path.Combine("OpenFPS.Server", folder)) ? Path.Combine("OpenFPS.Server", folder) : folder;
        return new OpenFPS.Server.OneWorld.WorldRoots(Found("maps"), "prefabs", Found("composites"), "world.json", "world_places.json");
    }

    /// <summary>The map players land on, from <c>--map</c>; null leaves it to whichever claims IsDefault.</summary>
    public string? RequestedMapId { get; set; }

    public void Start(int port)
    {
        // Machines an author has written, before anything asks what a vehicle name means: a map's
        // cars, a composite made drivable, and /drivable all resolve through the registry.
        OpenFPS.Models.MachineRegistry.EnsureLoaded();
        OpenFPS.Models.ModelLibrary.EnsureLoaded();
        var prefabRepo = new PrefabRepository(Roots.Prefabs);
        // The world editor's changed models, over the library and the prefabs, before anything asks what
        // a model is or a map is built from them. Prefabs and groups are kinds of the server's own.
        Models = new OpenFPS.Server.Editor.ModelStore("model_versions");
        Models.Catalog.Add(new OpenFPS.Server.Editor.PrefabKind(prefabRepo));
        Models.Catalog.Add(new OpenFPS.Server.Editor.GroupKind(Models, prefabRepo));
        Models.LoadAll();
        // Imported meshes (tools/import_mesh, docs/AUTHORING.md), before a map names one.
        var (meshCount, meshProblems) = OpenFPS.Geometry.MeshLibrary.Shared.LoadFolder("meshes");
        foreach (var problem in meshProblems) Log.Warning("Meshes: {Problem}", problem);
        if (meshCount > 0) Log.Information("Meshes: {Count} mesh assets", meshCount);
        _mapRepo = new MapRepository(Roots.Maps);
        // Who owns each map, whether it is public and who is invited: beside teams.json, and laid over
        // each map's own file as it loads (MapAccessRepository). The world editor's edits are laid over
        // it too, from maps/overlays (docs/WORLD_EDITOR.md section 7).
        _maps = new MapManager(_mapRepo, prefabRepo)
        {
            RequestedMapId = RequestedMapId,
            Access = new MapAccessRepository("map_access.json"),
            Overlays = new OpenFPS.Server.Editor.MapOverlayStore(_mapRepo.OverlayDirectory),
            PrefetchRooms = true,
        };
        // Rooms flood on the maps people are on, and the one a new player lands on, from the start.
        _maps.Occupied = id => id.Equals(_maps.DefaultMapId, StringComparison.OrdinalIgnoreCase)
            || _sessions.GetAllSessions().Any(s => s.CurrentMapId.Equals(id, StringComparison.OrdinalIgnoreCase));
        _maps.Initialize();
        // The landing map is settled only once every map has loaded (--map names it last).
        _maps.Arrived(_maps.DefaultMapId);
        // Composites BEFORE vehicles and before the earshot pass: a placed building is geometry that
        // the acoustic scene, the spatial grid and the broadcast radius all have to account for.
        _composites = new CompositeService(_maps, prefabRepo, new CompositeRepository(Roots.Composites));
        _composites.PlaceRecorded(_maps);
        _vehicles.Spawn(_maps, _composites);
        // Somebody with a name and a day of their own (Alex): made once the map's places are known.
        _characters.Spawn(_maps);
        _speech.CharacterView = _characters.ViewOf;
        _speech.FaceCharacter = _characters.Face;
        _rail.Spawn(_maps);
        _crossings = new CrossingSystem(_rail, SyncAudioComponent);
        _rail.CrossingsOn = _crossings.PositionsOn;
        _rail.Heard = (map, id, label, sounds) => EmitWorldAudio(map, id, label, sounds);
        // After the rail: a crossing derives its geometry from the lines the trains are on, so
        // those lines have to exist first.
        _crossings.Spawn(_maps);
        // And the road has to be able to ask a crossing whether it is closed.
        _vehicles.SetCrossings(_crossings);
        // Horns, and anything else the drivers do, go out on the one channel every short sound uses.
        _vehicles.Heard = (map, id, label, sounds) => EmitWorldAudio(map, id, label, sounds);
        _vehicles.Removed = BroadcastRemoval;
        _vehicles.AudioChanged = SyncAudioComponent;
        // Now that every sound source exists, size each map's broadcast radius from it.
        _maps.RefreshEarshotRanges();
        // What reaches a person's ear, from the same paths the client's voices take. The first graph of
        // each map is made in the background; the last good one answers until a new one lands.
        _hearing = new Core.ServerHearing(_maps);
        _speech.HearingFor = _hearing.For;
        _speech.SightFor = _hearing.SightFor;
        // One mind per person, shared so the ear that hears the shot and the legs that run are one person.
        _speech.Minds = _minds;
        _vehicles.Minds = _minds;
        _characters.Minds = _minds;
        _vehicles.HelpCall = _speech.RequestHelp;
        _characters.HelpCall = _speech.RequestHelp;
        _hearing.Prepare();
        _seats = new OccupancyService(_maps, EmitWorldAudio);
        _camera = new CameraService(_maps, _dispatcher.Limits.Abuse);
        _hands = new HandsService(_maps) { Carried = SyncAudioComponent, Removed = BroadcastRemoval };
        _pushing = new PushingService(_maps);
        _store = new PlayerStore(_userRepo, _maps, _hands, Clock);
        StartWorld(OpenFPS.Server.OneWorld.WorldSettings.Load(Roots.Settings));
        // Beside openfps.db and motd.txt, in the server's working folder. See FriendRepository for
        // why this is a file and not a table.
        _friends = new FriendRepository("friends.json");
        _auth.ResetPasswords = new PasswordResetRepository("password_resets.json");
        Roles = new RoleRepository("roles.json");
        // Beside it, and a file for the same reason. See TeamRepository.
        Teams = new TeamRepository("teams.json");
        // A pedestrian shot dead is taken off the street (their body stays, as an item), and a minute
        // later somebody else walks their walk.
        var combat = new CombatService(_maps, this, _sessions)
        {
            RetireWalker = _vehicles.RetireWalker,
            ReplaceWalker = _vehicles.ReplaceWalker,
            Possessions = _hands,
            // The admin gun freezes what the traffic moves, and forgets a vehicle before vaporizing it.
            MovedByTraffic = _vehicles.Moves,
            ForgetVehicle = _vehicles.Forget,
        };
        // A flown bullet slows in the map's air and drifts in the server's wind.
        combat.Weather = mapId =>
        {
            var state = _environment.GetStateForMap(_maps.TryGetMapData(mapId, out var m)
                ? MapAtmosphere.Of(m)
                : MapAtmosphere.Default);
            return state.Outdoors;
        };
        _commands = new CommandHandler(_sessions, _maps, this, _composites, _seats, _hands, _userRepo, _friends, combat, _ledger);
        // Vehicles parked with the world editor are kept in its overlays, not the map files.
        _commands.Editor.ParkKeptVehicles();
        // ...and the people the maps' settings set walking their pavements.
        _commands.Editor.WalkKeptWalkers();

        // These register their handlers with the dispatcher, which is what keeps them alive.
        _ = new DiscoveryService(_dispatcher, _sessions, _maps, () => World);
        _ = new SocialService(_dispatcher, _sessions, _friends);
        
        RegisterHandlers();

        // The MUD gateway listens on the next port up.
        _mudGateway = new MudGateway(port + 1, _dispatcher);
        _mudGateway.OnDisconnected = HandleMudDisconnected;
        _mudGateway.Start();

        _network.OnConnected = (peer) => Log.Information("Peer connected: {Id}", peer.Id);
        // Voice is relayed the moment it comes in, not at the next tick: same dispatcher, same thread.
        _network.HandleNow = (peer, msg) =>
        {
            if (msg is not VoiceData) return false;
            _dispatcher.Dispatch(peer.Id, msg, reply => _network.SendMessage(peer, reply, DeliveryMethod.ReliableOrdered));
            return true;
        };
        _network.OnDisconnected = HandlePeerDisconnected;
        foreach (var entry in _maps.GetAllMaps())
        {
            if (_maps.TryGetGeometry(entry.Key, out var bodyGeometry))
                BodyWorldSystem.Prepare(entry.Key, entry.Value.world, bodyGeometry);
            _vehicles.PrepareParking(entry.Key, entry.Value.world);
        }
        _network.Start(port);
        // The players are stored whatever ended the loop; a throw still reaches Main, which exits 1.
        try { RunLoop(); }
        finally { Shutdown(); }
    }

    /// <summary>Ordered teardown, on the loop thread after the last tick: store and tell the players, then
    /// close the sockets, then destroy the worlds.</summary>
    private void Shutdown()
    {
        Log.Information("Server shutting down: {Count} session(s) connected.", _sessions.Count);

        // Everybody's place and things into the store before the worlds go. What is still queued runs
        // first: a disconnect waiting in the buffer is a body still to be stored.
        try { DrainCommandBuffer(); }
        catch (Exception ex) { Log.Warning(ex, "Error running the last queued commands."); }
        foreach (var session in _sessions.GetAllSessions())
        {
            try { LeaveWorld(session); }
            catch (Exception ex) { Log.Error(ex, "Could not store {User} at shutdown.", session.Username); }
        }

        foreach (var session in _sessions.GetAllSessions())
        {
            try { SendToSession(session, new TextEvent { Text = "Server is shutting down." }); }
            catch (Exception ex) { Log.Debug(ex, "Shutdown notice failed for {User}.", session.Username); }
        }

        try { _mudGateway?.Stop(); }
        catch (Exception ex) { Log.Warning(ex, "Error stopping the MUD gateway."); }

        try { _network.Stop(); }
        catch (Exception ex) { Log.Warning(ex, "Error stopping the network service."); }

        try { _maps?.Shutdown(); }
        catch (Exception ex) { Log.Warning(ex, "Error tearing down map worlds."); }

        // When each tile was last visited, for the store's cap after the restart.
        try { World?.Service.Store.SaveIndex(); }
        catch (Exception ex) { Log.Warning(ex, "Error writing the world store's index."); }

        Log.Information("Server stopped cleanly.");
    }

    /// <summary>
    /// The message of the day: motd.txt in the server's working folder, beside maps/ and prefabs/ —
    /// OpenFPS.Server/motd.txt under run-server.sh. Read when it is asked for, so an edit (or
    /// /setmotd) takes effect without a restart. Sent to each player as they arrive in the world,
    /// from "Server", into the server buffer, and spoken.
    /// </summary>
    public static string MotdPath => Path.GetFullPath("motd.txt");

    public static string ReadMotd()
    {
        try { return File.Exists(MotdPath) ? File.ReadAllText(MotdPath).Trim() : ""; }
        catch (IOException) { return ""; }
    }

    public static void WriteMotd(string text) => File.WriteAllText(MotdPath, text.Trim() + System.Environment.NewLine);

    /// <summary>Voice traffic per sender, logged every ten seconds while they talk, so "he could not hear
    /// me" can be checked against whether the frames arrived.</summary>
    private readonly Dictionary<string, (int Frames, long Bytes, int RelayedTo, DateTime Since)> _voiceTally = new();

    /// <summary>One voice packet: an Opus frame is at most 1275 bytes, and a packet carries one.</summary>
    public const int MaxVoiceBytes = 4000;

    private int _behindTicks, _behindPasses;
    private DateTime _behindSaidAt = DateTime.MinValue;

    /// <summary>The minute's health line: players, tick time, drops, batch 2's faults and awake maps.</summary>
    public static readonly TimeSpan HealthEvery = TimeSpan.FromMinutes(1);
    private long _healthTicks;
    private double _healthTotalMs, _healthWorstMs;
    private long _healthDroppedTicks, _healthDroppedInputs;
    private int _healthFaultsSeen;
    private DateTime _healthSinceUtc = DateTime.UtcNow;

    /// <summary>How often each player is written to the store while they play. One a second at most, so a
    /// full server's writes are spread out rather than all at once.</summary>
    public static readonly TimeSpan AutosaveEvery = TimeSpan.FromMinutes(5);

    /// <summary>The most dropped time a player is owed: a long stall is not a second of free movement.</summary>
    public const float MaxInputCreditSeconds = 1f;

    /// <summary>Which maps are stepped, and each one's own clock.</summary>
    private readonly MapSleep _sleep = new();
    /// <summary>One error boundary for each system on each map.</summary>
    private readonly SystemFaults _faults = new((ex, text) =>
    {
        if (ex != null) Log.Error(ex, "{Text}", text);
        else Log.Warning("{Text}", text);
    });
    private readonly HashSet<string> _occupied = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How long a login back into the world waits for the ground where they left before landing them
    /// on the landing map instead.</summary>
    private static readonly TimeSpan LoginToWorldTimeout = TimeSpan.FromSeconds(30);

    private readonly Dictionary<string, StaticMapCache> _staticMapCaches = new(StringComparer.OrdinalIgnoreCase);

    // One implementation for the broadcast, the streamer and the tests: a divergence would only show as a
    // wrong-sounding room.
    private EntityDefinition CreateDefinition(World world, Entity e) => EntityDefinitionFactory.From(world, e);

    private readonly HashSet<int> _visibleDynamicBuffer = new();
    /// <summary>What a tick's broadcast chooses from, gathered once for the map rather than once for
    /// every player: each collidable entity, whether it moves, and whether it moved this tick.</summary>
    /// <summary>The old broadcast's cell margin, still used by the physics replay's own client world.</summary>
    internal const float BroadcastCellMetres = 10f;
    private readonly List<(Entity Entity, bool Dynamic, bool Dirty)> _broadcastCandidates = new();
    private readonly List<(Entity Entity, bool Dynamic, bool Dirty)> _broadcastSelected = new();
    private readonly Dictionary<string, PerceptionGrid> _perceptionGrids = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, EntityDefinition> _broadcastDefinitions = new();
    private readonly HashSet<(string? MapId, int Id)> _dirtyAudioBuffer = new();
    private readonly List<int> _removedBuffer = new();

    /// <summary>How far a doorway's middle may be above your feet, and below them, and be on your floor, metres:
    /// a door's middle is a metre or so over its threshold, and Marlow Tower's storeys are three apart, so the
    /// door below is two metres under your feet and the one above four over them.</summary>
    internal const float DoorFloorReach = 2.5f, DoorBelowFeet = 0.75f;

    /// <summary>How far either side of where you face something counts as in front of you, radians.</summary>
    internal const float FacingHalfAngle = MathF.PI / 3f;

    /// <summary>How close you must stand to a tap to turn it, m, measured along the floor: at the sink.</summary>
    internal const float TapReach = 1.3f;

    /// <summary>The pans filling at a tap now, so a second press does not run the tap twice.</summary>
    private readonly HashSet<int> _filling = new();

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, RunningWaterSpec?> TapSpecs = new(StringComparer.OrdinalIgnoreCase);

}
