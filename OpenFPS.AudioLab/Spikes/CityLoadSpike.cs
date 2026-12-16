using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using Arch.Core;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.Fmod;
using OpenFPS.Client.Core;
using OpenFPS.Client.Services;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Native.Platform;
using OpenFPS.Server;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --city-load [out=DIR] [at=x,y,z] [sec=30] [repeat=2] [prerun=20] [warm=1] [plays=1] [warmup=0] [budgets=on]: the city arriving at a login,
/// as the client receives it (BusyStreetSpike's server, the whole map sent at once, then the client world,
/// its acoustic bake, the spawn, and ClientAudioSystem through the real mixer), reported second by second:
/// the mixer's load and overrun blocks, capture gaps, the worst placement pass and client loop iteration
/// with their named parts, voices started by kind, and garbage collection pauses. repeat=2 loads the city
/// again in the same process: the difference between the two is first-time cost. warm=1 runs AudioWarmUp,
/// as the login screen does, before the first load. tables=DIR keeps far engines' tables in DIR, as the client keeps
/// them beside its door renders: a first run records them, a later one reads them back. engines=1 prints the render
/// pool's cores and how its engines run each second, and every engine's cost at the end of each load.
/// plays=1 times every one-off by its sound id (first of a kind against later ones); warmup=0 turns off the
/// map-arrival warm-up of the one-off placement code.
/// </summary>
public static class CityLoadSpike
{
    private static readonly OpenFPS.Sound.Hearing.HearingSettings LabHearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();

    private static readonly string[] LoopNames = { "messages", "interpolate", "snapshot", "others", "player", "audio", "pump" };
    private const int LoopMessages = 0, LoopInterpolate = 1, LoopSnapshot = 2, LoopOthers = 3,
                      LoopPlayer = 4, LoopAudio = 5, LoopPump = 6;

    private sealed class NoUsers : IUserRepository
    {
        public UserData? GetUser(string username) => null;
        public bool AddUser(string username, string password, UserRole role) => false;
        public bool VerifyPassword(string username, string password) => false;
        public bool SetPassword(string username, string newPassword) => false;
    }

    private static string? Arg(string[] args, string key)
    {
        foreach (var a in args) if (a.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) return a[(key.Length + 1)..];
        return null;
    }

    private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>One second of one load.</summary>
    private sealed class SecondRow
    {
        public int Second;
        public double StartedAt;
        public double MixerMax, MixerSum;
        public int MixerSamples, MixerOverSamples;
        public long LateBlocks;
        public int Starves;
        public double WorstBlockGapMs;
        public long FrameGap;
        public double WorstPassMs, WorstGapMs, WorstEmittersMs, WorstPartPassMs;
        public double TickSumMs;
        public int TickCount;
        public readonly double[] PassStages;
        public readonly double[] PassParts;
        public double WorstHeadMs;
        public readonly double[] HeadParts = new double[AudioWorld.LabHeadNames.Length];
        public double WorstLoopMs;
        public readonly double[] WorstLoopParts;
        public readonly double[] WorstLoopOtherParts;
        public int OtherLandCount, OtherStepCount;
        public double OtherWorstLandMs, OtherWorstStepMs;
        public double AudioOtherStepsMs;
        public int AudioOtherStepsCount;
        public int Started;
        public string StartedKinds = "";
        public int GcCount, GcGen2;
        public double GcPauseMs, GcLongestMs;
        public int Active, NoHrtf, Refused, BinauralFree;
        public int StagesMax, StagesRunningMax, EchoRigsMax;

        public SecondRow(int second, double startedAt, int stages, int parts)
        {
            Second = second;
            StartedAt = startedAt;
            PassStages = new double[stages];
            PassParts = new double[parts];
            WorstLoopParts = new double[LoopNames.Length];
            WorstLoopOtherParts = new double[OtherBodies.LabPartCount];
        }
    }

    private static string Registration(OneOffSounds oneOffs)
        => $"renders registered {oneOffs.LabRegistered} in {oneOffs.LabRegisterMs:F1} ms; "
         + $"worst update {oneOffs.LabRegisterWorstUpdateMs:F1} ms ({oneOffs.LabRegisterWorstUpdateCount} render(s)), dearest one {oneOffs.LabRegisterWorstOneMs:F1} ms; "
         + $"dearest update {oneOffs.LabWorstUpdateMs:F1} ms (registering {oneOffs.LabWorstUpdateParts[0]:F1}, bodies {oneOffs.LabWorstUpdateParts[1]:F1}, copies {oneOffs.LabWorstUpdateParts[2]:F1}, kept true {oneOffs.LabWorstUpdateParts[3]:F1}, early echoes {oneOffs.LabWorstUpdateParts[4]:F1}, reflections {oneOffs.LabWorstUpdateParts[5]:F1}, higher-order {oneOffs.LabWorstUpdateParts[6]:F1}, path {oneOffs.LabWorstUpdateParts[7]:F1}, last sound placed {oneOffs.LabWorstUpdateId}, JIT {oneOffs.LabWorstJitMs:F1} (update start {oneOffs.LabWorstStartJitMs:F1}), the rest {oneOffs.LabWorstUpdateMs - oneOffs.LabWorstUpdateParts.Sum():F1}); worst follow steps: bodies {oneOffs.LabFollowWorstMs[0]:F1} ms, copies {oneOffs.LabFollowWorstMs[1]:F1} ms, kept true {oneOffs.LabFollowWorstMs[2]:F1} ms";

    /// <summary>Every one-off the lab timed in this load: its first occurrence against the ones after it,
    /// and the first one's search split to the method that took the time.</summary>
    private static string OneOffCosts(OneOffSounds oneOffs)
    {
        var plays = oneOffs.LabPlays.Where(p => !p.IsCopy).ToList();
        if (plays.Count == 0) return "  one-offs by sound: none placed\n";
        var firsts = new List<(string Id, OneOffSounds.LabPlay First, int Later, double LaterAvg)>();
        foreach (var group in plays.GroupBy(p => p.SoundId, StringComparer.Ordinal))
        {
            var first = group.First();
            int later = group.Count() - 1;
            double avg = later > 0 ? group.Skip(1).Average(p => p.Ms) : double.NaN;
            firsts.Add((group.Key, first, later, avg));
        }
        firsts.Sort((a, b) => b.First.Ms.CompareTo(a.First.Ms));
        var sb = new StringBuilder();
        sb.AppendLine("  one-offs by sound, dearest first occurrence first (copies left out; later is the mean):");
        foreach (var (id, first, later, avg) in firsts.Take(10))
            sb.AppendLine($"    {id}: first {first.Ms:F1} ms"
                        + (later > 0 ? $", later {avg:F1} ms over {later}" : ", no later one"));
        var dearest = firsts[0];
        var f = dearest.First;
        if (f.ReflectFind is { } rf)
            sb.AppendLine($"    its parts: early echoes {f.EarlyMs:F1} ms (search {f.EarlyFindMs:F1}: "
                        + $"{(f.EarlyWorld ? "triangle world" : "solid list")}, list build {f.EarlySolidsMs:F1}, "
                        + $"plan {f.EarlyPlanMs:F1}, queue {f.EarlyQueueMs:F1}); reflections {f.ReflectionsMs:F1} ms (search {rf.TotalMs:F1}: "
                        + $"faces {rf.FacesMs:F1}, near filter {rf.NearMs:F1} of {rf.NearCount}, image sources {rf.FirstMs:F1} "
                        + $"with leg tests {rf.BlockedMs:F1} on {rf.BlockedCalls} call(s); queue {f.ReflectionQueueMs:F1}, "
                        + $"JIT {f.ReflectionJitMs:F1}); higher {f.HigherMs:F1}; path {f.PathMs:F1}; the play's JIT {f.JitMs:F1}");
        else
            sb.AppendLine($"    its parts: early echoes {f.EarlyMs:F1} ms (search {f.EarlyFindMs:F1}, plan {f.EarlyPlanMs:F1}); "
                        + $"reflections {f.ReflectionsMs:F1}; higher {f.HigherMs:F1}; path {f.PathMs:F1}; JIT {f.JitMs:F1}");
        // Seed variants share a kind: a weapon's four seeds are four first hearings, but the second shot
        // of the same weapon is the one "later" cost the task is about.
        var kinds = plays.GroupBy(p => KindOf(p.SoundId), StringComparer.Ordinal)
                         .Select(g => (Kind: g.Key, First: g.First(), Later: g.Skip(1).ToList()))
                         .OrderByDescending(k => k.First.Ms).ToList();
        sb.AppendLine("  by kind, first sound against the ones after it (the play, and its whole update):");
        foreach (var (kind, first, later) in kinds.Take(12))
            sb.AppendLine($"    {kind,-26} first {first.Ms,6:F1} ms play / {first.UpdateMs,5:F1} update"
                        + (later.Count > 0
                            ? $", later {later.Average(p => p.Ms),5:F1} play / {later.Average(p => p.UpdateMs),5:F1} update over {later.Count}"
                            : ", no later one"));
        sb.AppendLine("  every one-off in order (" + plays.Count + "):");
        foreach (var p in plays.Take(60))
            sb.AppendLine($"    {p.At,7:F2} s  {p.SoundId,-30} {p.Ms,6:F1} ms (pre {p.PreMs:F1} JIT {p.PreJitMs:F1}, "
                        + $"ground {p.GroundMs:F1}, early {p.EarlyMs:F1}, reflections {p.ReflectionsMs:F1}, "
                        + $"higher {p.HigherMs:F1}, path {p.PathMs:F1}, JIT {p.JitMs:F1}, post JIT {p.PostJitMs:F1})");
        return sb.ToString();
    }

    private static string KindOf(string id)
    {
        if (id.StartsWith("synth:weapon:", StringComparison.Ordinal))
        {
            string rest = id["synth:weapon:".Length..];
            int colon = rest.LastIndexOf(':');
            return "weapon:" + (colon > 0 ? rest[..colon] : rest);
        }
        if (id.StartsWith("synth:cardoor:", StringComparison.Ordinal))
        {
            string rest = id["synth:cardoor:".Length..];
            int colon = rest.LastIndexOf(':');
            return "cardoor:" + (colon > 0 ? rest[..colon] : rest);
        }
        return id;
    }

    private sealed class LoadReport
    {
        public int Load;
        public double RegistrationMs, BakeMs;
        public int Definitions;
        public double SpawnAt;
        public double MinBinauralFree = double.MaxValue;
        public int MaxNoHrtf;
        public int RefusedAtEnd;
        public long LateBlocks;
        public int Starves;
        public long FrameGap;
        public double WorstBlockGapMs;
        public double MixerMax;
        public long GcCount, GcGen2;
        public double GcPauseMs, GcLongestMs;
        public long Snapshots, SnapshotBases;
        public int StartedTotal;
        public string Registration = "", RegistrationFirst10 = "", OneOffCosts = "";
        public readonly Dictionary<string, int> StartedKinds = new(StringComparer.Ordinal);
        public readonly List<SecondRow> Seconds = new();
    }

    private sealed class BakeState
    {
        public volatile bool Done;
        public double Ms;
        public string? Error;
    }

    public static int Run(string[] args)
    {
        var processStart = Process.GetCurrentProcess();
        double firstPassAt = -1, firstPassCpu = -1;
        DateTime firstPassWall = default;
        string outDir = Arg(args, "out") ?? Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".cache", "openfps-build", "warm1", "city-load");
        double seconds = double.Parse(Arg(args, "sec") ?? "30", CultureInfo.InvariantCulture);
        double prerun = double.Parse(Arg(args, "prerun") ?? "20", CultureInfo.InvariantCulture);
        int repeat = int.Parse(Arg(args, "repeat") ?? "2", CultureInfo.InvariantCulture);
        Directory.CreateDirectory(outDir);

        // The capture files sit in the run's own folder: /tmp is RAM, and the handoff keeps every artifact
        // under the build cache.
        System.Environment.SetEnvironmentVariable("OPENFPS_FMOD_WAV", Path.Combine(outDir, "mix.wav"));
        System.Environment.SetEnvironmentVariable("OPENFPS_AUDIO_CAPTURE", Path.Combine(outDir, "capture-float.wav"));
        System.Environment.SetEnvironmentVariable("OPENFPS_AUDIO_CAPTURE_FLOAT", "1");
        System.Environment.SetEnvironmentVariable("OPENFPS_DITHER", "0");

        AcousticRegistry.Initialize();
        if (Arg(args, "tables") is { } tables) OpenFPS.Sound.Core.Engine.EngineTables.Folder = tables;

        // The login screen's warm-up, before the real mixer: every kind of voice rendered once and thrown
        // away, so load 1 is measured against load 2 rather than against the JIT.
        if (args.Contains("warm=1"))
        {
            var warm = new AudioWarmUp(new AudioDataPaths(LabPaths.Sounds(), null, null));
            var warmClock = Stopwatch.StartNew();
            bool completed = warm.RunToCompletion();
            Console.WriteLine($"  warm-up: {(completed ? "completed" : "stopped")} in {warmClock.Elapsed.TotalSeconds:F1} s");
        }

        string baseDir = AppContext.BaseDirectory;
        var prefabs = new PrefabRepository(Path.Combine(baseDir, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(baseDir, "maps")), prefabs);
        maps.Initialize();
        if (!maps.TryGetMap("city", out var ecs, out var size, out var grid, out var lookup) || !maps.TryGetMapData("city", out var data))
        { Console.WriteLine("FAIL: no city map"); return 1; }

        var composites = new CompositeService(maps, prefabs,
            new CompositeRepository(Path.Combine(outDir, "no-composites-" + Guid.NewGuid().ToString("N"))));
        composites.PlaceRecorded(maps);
        var sessions = new SessionManager();
        var server = new GameServer(new NoUsers());
        server.Attach(maps, sessions, new OccupancyService(maps), new HandsService(maps));
        server.Vehicles.Spawn(maps, composites);
        server.Rail.Spawn(maps);
        server.Vehicles.Heard = (map, id, label, sounds) => server.EmitWorldAudio(map, id, label, sounds);
        server.Rail.Heard = (map, id, label, sounds) => server.EmitWorldAudio(map, id, label, sounds);
        maps.RefreshEarshotRanges();

        // Brandt Court's stairwell, floor 0, from the map's own region and standing-spot rule. at= is
        // typed as /tp takes it: east, north, floor height.
        Vector3 feet;
        string spotNote;
        if (Arg(args, "at") is { } atArg)
        {
            var p = atArg.Split(',');
            feet = PlayerCoordinates.ToWorld(F(p[0]), F(p[1]), F(p[2]));
            spotNote = "at= override";
        }
        else
        {
            Entity stair = Entity.Null;
            ecs.Query(new QueryDescription().WithAll<RegionComponent>(),
                (Entity e, ref RegionComponent r) =>
                {
                    if (r.FriendlyName.Equals("Brandt Court stairwell, floor 0", StringComparison.OrdinalIgnoreCase))
                        stair = e;
                });
            if (stair == Entity.Null)
            {
                Console.WriteLine("FAIL: no Brandt Court stairwell, floor 0 region");
                return 1;
            }
            feet = StandingSpots.InRoom(ecs, grid, stair)
                   ?? throw new InvalidOperationException("Brandt Court stairwell floor 0 has no standing spot");
            spotNote = "StandingSpots.InRoom over the stairwell's region and boxes";
        }

        var body = ecs.Create(
            new PlayerComponent { ConnectionId = 1, Username = "listener" },
            EntityType.Player,
            new Transform { Position = feet, Rotation = Quaternion.Identity },
            new Velocity(), new MaterialComponent { Material = "Generic" },
            new NameComponent { Name = "listener" },
            new HealthComponent { Current = 100, Max = 100 },
            new ColliderComponent
            {
                Shape = ColliderShape.Cylinder,
                Size = new Vector3(PhysicsConstants.PlayerRadius * 2, PhysicsConstants.PlayerHeight, PhysicsConstants.PlayerRadius * 2),
                IsSolid = false,
            });
        maps.IndexEntity("city", body);
        var session = new UserSession { ConnectionId = 1, Username = "listener", Entity = body, CurrentMapId = "city", Welcomed = true };
        sessions.AddSession(1, session);
        int self = body.Id;

        // The client, silent: FMOD's real-time WAV writer in place of the sound card, a master tap for the
        // capture's cadence. Nothing is prewarmed: the browser's thunder and the map's doors are start-up
        // work, and the lab keeps no render cache to make the doors cheap.
        var provider = new FmodAudioProvider { Hearing = LabHearing, Lab = new LabLevers() };
        string sounds = LabPaths.Sounds();
        // The pool the game starts first, so the census and the jobs see the same workers.
        OpenFPS.AudioLab.Spikes.LabPool.Start();
        var facade = new AudioEngineFacade(provider, paths: new AudioDataPaths(sounds, null, null));
        facade.InitializeSteppedByHand(sounds);
        if (!facade.IsInitialized) { Console.WriteLine("FAIL: provider init failed"); return 1; }
        if (Arg(args, "budgets") == "on") facade.SetStageBudgets(true);

        var player = new LocalPlayerState { Position = feet };
        player.Rotation = Quaternion.Identity;
        var mapping = new SoundMappingService(player);
        mapping.Initialize(sounds);
        var beacons = BeaconPreferences.InMemory();
        foreach (var category in Beacons.Categories) beacons.Set(category, false);

        var clock = Stopwatch.StartNew();
        var audio = new ClientAudioSystem(facade, mapping, player, () => clock.Elapsed.TotalSeconds,
                                          prewarm: false, beacons: beacons);
        // plays=1: every one-off placed is timed by its sound id, so the first of each kind can be compared
        // with the ones after it (the first-shot task). Off for a timing run: the clocks cost a little.
        audio.World.OneOffs.LabTiming = args.Contains("plays=1");
        // warmup=0: the branch's map-arrival warm-up off, so a run can stand in for main's code.
        if (args.Contains("warmup=0")) audio.World.OneOffs.WarmUp = false;
        audio.WorldAudio.Sounds.SelfId = self;
        audio.WorldAudio.Sounds.Self = () => (player.Position, player.Rotation);
        var others = new OtherBodies { Clock = facade.Clock };
        others.OnStepTriggered += audio.OnPlayerFootstep;
        others.OnLandTriggered += audio.OnPlayerLand;
        var controller = new LocalPlayerController(player) { Clock = facade.Clock };
        controller.OnStepTriggered += audio.OnOwnFootstep;
        controller.OnLandTriggered += audio.OnOwnLand;

        // What the broadcast sends this one player, handed over at once, as off the socket.
        var inbox = new System.Collections.Concurrent.ConcurrentQueue<IMessage>();
        void Deliver(UserSession to, IMessage message)
        {
            if (to != session) return;
            if (message is ServerStateUpdate update)
                foreach (var piece in NetworkService.Pieces(update, 1431))
                    inbox.Enqueue(MemoryPack.MemoryPackSerializer.Deserialize<IMessage>(MemoryPack.MemoryPackSerializer.Serialize<IMessage>(piece))!);
            else inbox.Enqueue(MemoryPack.MemoryPackSerializer.Deserialize<IMessage>(MemoryPack.MemoryPackSerializer.Serialize(message))!);
        }
        server.Sent = Deliver;
        server.Broadcasted = Deliver;

        string KindOf(int id) => audio.World.Voices.TryKeyOf(id, out var key) ? key.Kind.ToString() : id >= 0 ? "Entity" : "unregistered";

        var reports = new List<LoadReport>();
        long tick = 0;
        var occupancy = new OccupancySystem();
        void ServerTick()
        {
            tick++;
            MovementSystem.Update(ecs, data.WalkMin, data.WalkMax, grid, lookup, sessions, maps, PhysicsConstants.FixedDeltaTime);
            server.Vehicles.Update("city", ecs, PhysicsConstants.FixedDeltaTime);
            server.Rail.Update("city", ecs, PhysicsConstants.FixedDeltaTime);
            DrivingSystem.Update(ecs, grid, data.WalkMin, data.WalkMax, PhysicsConstants.FixedDeltaTime);
            ParentSystem.Update(ecs, lookup);
            occupancy.Update(ecs, lookup);
            server.BroadcastForTest(tick);
        }
        // The street already under way when the login arrives, as it is on the server.
        for (int i = 0; i < prerun / PhysicsConstants.FixedDeltaTime; i++) ServerTick();
        while (inbox.TryDequeue(out _)) { }

        Console.WriteLine($"city load: feet at ({feet.X:F2}, {feet.Y:F2}, {feet.Z:F2}), yaw 0, {seconds} s after each spawn, "
                        + $"repeat {repeat}; /tp {StandingSpots.Typed(feet)}");
        Console.WriteLine($"  spot: {spotNote}");

        // engines=1: where the render pool's time goes, voice by voice, and how each engine is run.
        bool engines = args.Contains("engines=1");
        var costs = new System.Collections.Concurrent.ConcurrentDictionary<IRenderedVoice, long>();
        var costsAtLoad = new Dictionary<IRenderedVoice, long>();
        long poolTicksSeen = 0;
        if (engines) EngineRenderPool.LabCost = (v, t) => costs.AddOrUpdate(v, t, (_, had) => had + t);
        void EngineSecond(int second, double span)
        {
            long all = 0;
            foreach (var c in costs.Values) all += c;
            double cores = (all - poolTicksSeen) / (double)Stopwatch.Frequency / Math.Max(0.05, span);
            poolTicksSeen = all;
            var census = provider.EngineCensus();
            var byState = census.GroupBy(r => r.State).OrderBy(g => g.Key)
                                .Select(g => $"{g.Key} {g.Count()}");
            int near = census.Count(r => r.UnderDb < 15f);
            int dormant = census.Count(r => r.Voice is EngineVoiceState { IsDormant: true });
            Console.WriteLine($"    s{second,3}: pool {cores:F2} cores; {census.Count} voices ({string.Join(", ", byState)}); "
                            + $"{near} within 15 dB of the loudest; {dormant} dormant");
            Console.WriteLine($"          pool jobs: {WorkPool.Current.Census(8)}");
        }
        void EngineTable(int load, double span)
        {
            var census = provider.EngineCensus();
            Console.WriteLine($"  load {load}: engines by cost over {span:F0} s (cores), loudest first within ties");
            foreach (var r in census.OrderByDescending(r => costs.GetValueOrDefault(r.Voice) - costsAtLoad.GetValueOrDefault(r.Voice)))
            {
                double c = (costs.GetValueOrDefault(r.Voice) - costsAtLoad.GetValueOrDefault(r.Voice)) / (double)Stopwatch.Frequency / span;
                Console.WriteLine($"    {c,5:F3}  {r.Sound,-34} #{r.Id,-6} {r.Distance,6:F1} m  {r.UnderDb,5:F1} dB under  {r.State,-8} "
                                + $"{(r.Voice is EngineVoiceState { IsDormant: true } ? "dormant " : "")}fade {r.Fade:F1}  starves {r.Starves}");
            }
            costsAtLoad = new Dictionary<IRenderedVoice, long>(costs);
        }

        for (int load = 1; load <= repeat; load++)
        {
            if (load > 1)
            {
                // The next load starts from the last one torn down, as /join does, not from its refuse.
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            var report = new LoadReport { Load = load };
            reports.Add(report);
            // A fresh client world for each load: the map's own acoustic map is made again, and nothing of
            // the last load's rooms, woods or geometry is left to be cleared while this one arrives.
            var world = new ClientWorldState { Clock = facade.Clock, Hearing = facade.Hearing };
            world.Clear(size);
            var bake = new BakeState();
            int definitions = 0;
            double arrivalAt = clock.Elapsed.TotalSeconds;
            bool mapLoaded = false;

            long startedThisRun = 0;
            var startedKindsThisRun = new Dictionary<string, int>(StringComparer.Ordinal);
            provider.VoiceStartedForLab = (id, sound) =>
            {
                string kind = KindOf(id);
                // A voice started from the queues can outlive the registry entry the naming reads; its sound
                // id still says what kind of thing it is.
                if (kind is "Entity" or "unregistered") kind = SoundKind(sound);
                startedThisRun++;
                startedKindsThisRun[kind] = startedKindsThisRun.GetValueOrDefault(kind) + 1;
            };

            void Receive(IMessage message)
            {
                switch (message)
                {
                    case MapManifest manifest:
                        arrivalAt = clock.Elapsed.TotalSeconds;
                        world.Clear(manifest.WorldSize);
                        world.ConfigureAcoustics(manifest.MapMin, manifest.VoxelResolution, manifest.OcclusionFloor, manifest.TileMetres);
                        world.ApplyManifestAtmosphere(manifest);
                        player.MapMin = manifest.PlayMin;
                        player.MapMax = manifest.PlayMax;
                        break;

                    case EntityDefinition def:
                        world.RegisterDefinition(def);
                        definitions++;
                        break;

                    case EntityDefinitionBatch batch:
                        foreach (var d in batch.Definitions) world.RegisterDefinition(d);
                        definitions += batch.Definitions.Count;
                        break;

                    case EntityDefinitionPack pack:
                        if (pack.Unpack() is { } unpacked) Receive(unpacked);
                        break;

                    case MapRoads roads:
                        {
                            var roadsData = OpenFPS.Common.RoadMapData.FromJson(roads.Json);
                            audio.Driving.SetRoads(roadsData);
                            audio.SetCrossings(roadsData?.Crossings);
                            audio.SetCovers(roadsData?.Covers);
                            audio.SetJoints(roadsData?.Joints);
                        }
                        break;

                    case MapLoadComplete:
                        mapLoaded = true;
                        audio.NoteSceneLoading();
                        var bakeClock = Stopwatch.StartNew();
                        BackgroundPriority.RunOnPool("AcousticBake", () =>
                        {
                            try
                            {
                                var snapshot = world.GetSnapshot();
                                var map = ClientWorldState.BuildAcousticMap(
                                    snapshot.Entities.Values.Select(e => e.Definition),
                                    size, data.MinBound, data.VoxelResolution, data.OcclusionFloor,
                                    streamed: false, report: true);
                                world.SetAcousticMap(map);
                            }
                            catch (Exception ex)
                            {
                                bake.Error = ex.Message;
                            }
                            finally
                            {
                                bake.Ms = bakeClock.Elapsed.TotalMilliseconds;
                                bake.Done = true;
                            }
                        });
                        break;

                    case PlayerSpawned spawn:
                        audio.NoteSceneLoading();
                        self = spawn.EntityId;
                        audio.OwnEntityId = self;
                        audio.WorldAudio.Sounds.SelfId = self;
                        player.Position = spawn.SpawnTransform.Position;
                        player.Rotation = spawn.SpawnTransform.Rotation;
                        world.ArrivedAt(spawn.SpawnTransform.Position);
                        OpenFPS.Geometry.MathHelper.ToYawPitch(player.Rotation, out player.Yaw, out player.Pitch);
                        player.Velocity = Vector3.Zero;
                        controller.Teleported();
                        world.SyncState(new[] { new EntityState { EntityId = self, Transform = QuantizedTransform.FromTransform(spawn.SpawnTransform) } });
                        break;

                    case ServerStateUpdate update:
                        world.SyncState(update);
                        break;

                    case EntityRemoved removed:
                        foreach (int gone in world.RemoveEntities(removed.EntityIds))
                            audio.ForgetEntity(gone);
                        break;

                    case WorldAudioEvent heard:
                        audio.WorldAudio.Receive(heard, facade.Clock.Now);
                        break;

                    case WorldStateUpdate weather:
                        world.UpdateAtmosphere(weather);
                        facade.Weather.Wind = world.Wind;
                        facade.Weather.Ground.Load(weather.GroundWater);
                        facade.Weather.Layers = AirLayers.From(weather.GameTime,
                            weather.DayOfYear > 0 ? weather.DayOfYear : AirLayers.EquinoxDay,
                            RoadDrainageSpec.Default.LatitudeDegrees, weather.PrecipitationIntensity,
                            weather.Humidity, weather.Temperature, weather.AirPressure,
                            new Vector2(weather.WindVelocity.X, weather.WindVelocity.Z).Length(), weather.WindGustiness);
                        break;

                    case StatsUpdate stats:
                        player.CurrentMaterial = stats.CurrentMaterial;
                        player.CurrentVariant = stats.CurrentVariant;
                        audio.NotifyMaterialChange(stats.CurrentMaterial);
                        break;
                }
            }

            // The manifest, the whole map (statics), the roads and MapLoadComplete, then the dynamics and
            // the weather: the server's own join data, built exactly as SendMapData builds it.
            var manifest = new MapManifest
            {
                MapName = "city",
                WorldSize = size,
                MapMin = data.MinBound,
                MapMax = data.MaxBound,
                PlayMin = data.WalkMin,
                PlayMax = data.WalkMax,
                SpawnPoint = new Transform { Position = feet, Rotation = Quaternion.Identity },
                ExpectedEntityCount = 0,
                VoxelResolution = data.VoxelResolution,
                OcclusionFloor = data.OcclusionFloor,
                Temperature = data.Temperature,
                Humidity = data.Humidity,
                AirPressure = data.AirPressure,
                AirAbsorptionMultiplier = data.AirAbsorptionMultiplier,
                Gravity = data.Gravity,
                // No door renders: this lab has no render cache and the load under test is the voices'.
                DoorRenderKeys = Array.Empty<string>(),
            };
            server.SendToSession(session, manifest);
            server.SendMapData(session, new MapDataRequest { MapName = "city" });
            server.BroadcastEnvironment();
            server.BroadcastForTest(tick);

            long receiveAt = Stopwatch.GetTimestamp();
            while (!mapLoaded)
            {
                if (!inbox.TryDequeue(out var message))
                {
                    if (clock.Elapsed.TotalSeconds - arrivalAt > 120)
                    {
                        Console.WriteLine("FAIL: the map did not finish arriving in 120 s");
                        return 1;
                    }
                    Thread.Sleep(1);
                    continue;
                }
                Receive(message);
            }
            report.RegistrationMs = Stopwatch.GetElapsedTime(receiveAt).TotalMilliseconds;
            report.Definitions = definitions;

            while (!bake.Done)
            {
                while (inbox.TryDequeue(out var message)) Receive(message);
                Thread.Sleep(1);
            }
            report.BakeMs = bake.Ms;
            if (bake.Error != null) Console.WriteLine($"  acoustic bake failed: {bake.Error}");

            // The spawn the server sends once the client says it is ready, after the bake.
            Receive(new PlayerSpawned { EntityId = self, SpawnTransform = new Transform { Position = feet, Rotation = Quaternion.Identity } });
            double t0 = clock.Elapsed.TotalSeconds;
            double end = t0 + seconds;
            report.SpawnAt = t0 - arrivalAt;
            audio.World.OneOffs.LabResetPlays();

            var parts = audio.World.LabPartLastMs;
            var stages = audio.World.LabStageLastMs;
            var row = new SecondRow(0, t0, stages.Length, parts.Length);
            double rowBoundary = t0 + 1;
            long lastStarted = 0;
            var lastKinds = new Dictionary<string, int>(StringComparer.Ordinal);
            int lastGc = GC.CollectionCount(0), lastGen2 = GC.CollectionCount(2);
            double lastPause = GC.GetTotalPauseDuration().TotalMilliseconds;
            long lastLateBlocks = 0, lastFrames = 0;
            int seenGc = lastGc;
            double rowLongestGc = 0;
            double lastInterpolation = t0;
            var iterationParts = new double[LoopNames.Length];

            bool running = true;
            var serverThread = new Thread(() =>
            {
                double next = clock.Elapsed.TotalSeconds;
                while (Volatile.Read(ref running))
                {
                    ServerTick();
                    next += PhysicsConstants.FixedDeltaTime;
                    double wait = next - clock.Elapsed.TotalSeconds;
                    if (wait > 0) Thread.Sleep(TimeSpan.FromSeconds(wait));
                    else if (wait < -PhysicsConstants.FixedDeltaTime) next = clock.Elapsed.TotalSeconds;
                }
            }) { IsBackground = true, Name = "server" };
            serverThread.Start();

            var tap = provider.MasterTapForLab;
            double captureRate = facade.MixerRate;
            if (tap != null)
            {
                var cadence = tap.LabCadence;
                lastLateBlocks = cadence.LateBlocks;
                lastFrames = cadence.Frames;
            }
            _lastStarves = AllStarves();
            try
            {
                while (clock.Elapsed.TotalSeconds < end)
                {
                    double itStart = clock.Elapsed.TotalSeconds;
                    while (itStart >= rowBoundary)
                    {
                        CloseRow(row, clock.Elapsed.TotalSeconds, provider, tap, captureRate, ref lastStarted, startedThisRun,
                                 startedKindsThisRun, lastKinds, ref lastGc, ref lastGen2, ref lastPause,
                                 ref lastLateBlocks, ref lastFrames, ref rowLongestGc);
                        report.Seconds.Add(row);
                        if (engines) EngineSecond(row.Second, clock.Elapsed.TotalSeconds - row.StartedAt);
                        row = new SecondRow(row.Second + 1, rowBoundary, stages.Length, parts.Length);
                        if (row.Second == 10)
                        {
                            report.RegistrationFirst10 = Registration(audio.World.OneOffs);
                            audio.World.OneOffs.LabResetWorst();
                        }
                        rowBoundary += 1;
                    }

                    long loopAt = Stopwatch.GetTimestamp();
                    long partAt2 = loopAt;
                    while (inbox.TryDequeue(out var message)) Receive(message);
                    iterationParts[LoopMessages] = Ms(partAt2);

                    partAt2 = Stopwatch.GetTimestamp();
                    double now = clock.Elapsed.TotalSeconds;
                    world.UpdateInterpolation((float)(now - lastInterpolation), self);
                    lastInterpolation = now;
                    iterationParts[LoopInterpolate] = Ms(partAt2);

                    partAt2 = Stopwatch.GetTimestamp();
                    var snapshot = world.GetSnapshot();
                    iterationParts[LoopSnapshot] = Ms(partAt2);

                    partAt2 = Stopwatch.GetTimestamp();
                    others.Update(snapshot, self);
                    iterationParts[LoopOthers] = Ms(partAt2);

                    partAt2 = Stopwatch.GetTimestamp();
                    controller.Update(player.Position, player.Velocity);
                    iterationParts[LoopPlayer] = Ms(partAt2);

                    partAt2 = Stopwatch.GetTimestamp();
                    int tickBefore = audio.World.LabTickCount;
                    if (load == 1 && firstPassAt < 0)
                    {
                        firstPassWall = DateTime.Now;
                        firstPassAt = (firstPassWall - processStart.StartTime).TotalSeconds;
                        firstPassCpu = processStart.TotalProcessorTime.TotalSeconds;
                    }
                    audio.Update(snapshot);
                    iterationParts[LoopAudio] = Ms(partAt2);

                    partAt2 = Stopwatch.GetTimestamp();
                    facade.StepByHand();
                    iterationParts[LoopPump] = Ms(partAt2);

                    double loopMs = Ms(loopAt);
                    if (loopMs > row.WorstLoopMs)
                    {
                        row.WorstLoopMs = loopMs;
                        Array.Copy(iterationParts, row.WorstLoopParts, iterationParts.Length);
                        Array.Copy(others.LabPartLastMs, row.WorstLoopOtherParts, others.LabPartLastMs.Length);
                        row.OtherLandCount = others.LabLandCount;
                        row.OtherStepCount = others.LabStepCount;
                        row.OtherWorstLandMs = others.LabWorstLandMs;
                        row.OtherWorstStepMs = others.LabWorstStepMs;
                        row.AudioOtherStepsMs = audio.LabOtherStepsLastMs;
                        row.AudioOtherStepsCount = audio.LabOtherStepsLastCount;
                    }

                    if (audio.World.LabTickCount != tickBefore)
                    {
                        double tickMs = audio.World.LabLastTickMs;
                        row.TickSumMs += tickMs;
                        row.TickCount++;
                        row.WorstGapMs = Math.Max(row.WorstGapMs, audio.World.LabLastGapMs);
                        if (tickMs > row.WorstPassMs)
                        {
                            row.WorstPassMs = tickMs;
                            row.WorstEmittersMs = audio.World.LabStageLastMs[3];
                            row.WorstPartPassMs = audio.World.LabLastPartPassMs;
                            Array.Copy(audio.World.LabStageLastMs, row.PassStages, row.PassStages.Length);
                            Array.Copy(audio.World.LabPartLastMs, row.PassParts, row.PassParts.Length);
                        }
                        if (audio.World.LabStageLastMs[0] > row.WorstHeadMs)
                        {
                            row.WorstHeadMs = audio.World.LabStageLastMs[0];
                            Array.Copy(audio.World.LabHeadLastMs, row.HeadParts, row.HeadParts.Length);
                        }
                    }

                    float mixer = provider.MixerLoad;
                    row.MixerMax = Math.Max(row.MixerMax, mixer);
                    row.MixerSum += mixer;
                    row.MixerSamples++;
                    if (mixer >= 1f) row.MixerOverSamples++;
                    row.StagesMax = Math.Max(row.StagesMax, provider.TracedStageCountForLab);
                    row.StagesRunningMax = Math.Max(row.StagesRunningMax, provider.TracedStagesRunningForLab);
                    row.EchoRigsMax = Math.Max(row.EchoRigsMax, provider.EchoRigsTakenForLab);
                    if (tap != null)
                    {
                        var cadence = tap.LabCadence;
                        row.WorstBlockGapMs = Math.Max(row.WorstBlockGapMs, cadence.WorstGapMs);
                    }

                    int gc = GC.CollectionCount(0);
                    if (gc != seenGc)
                    {
                        seenGc = gc;
                        var info = GC.GetGCMemoryInfo();
                        foreach (var pause in info.PauseDurations)
                            rowLongestGc = Math.Max(rowLongestGc, pause.TotalMilliseconds);
                    }

                    Thread.Sleep(2);
                }
            }
            finally
            {
                Volatile.Write(ref running, false);
                serverThread.Join();
                CloseRow(row, clock.Elapsed.TotalSeconds, provider, tap, captureRate, ref lastStarted, startedThisRun,
                         startedKindsThisRun, lastKinds, ref lastGc, ref lastGen2, ref lastPause,
                         ref lastLateBlocks, ref lastFrames, ref rowLongestGc);
                report.Seconds.Add(row);
                if (engines) EngineTable(load, Math.Max(1, clock.Elapsed.TotalSeconds - t0));
                provider.VoiceStartedForLab = null;
                while (inbox.TryDequeue(out _)) { }
                audio.LeaveWorld(world.GetSnapshot().Entities.Keys.ToList());
            }

            // Totals, for the report.
            foreach (var s in report.Seconds)
            {
                report.MixerMax = Math.Max(report.MixerMax, s.MixerMax);
                report.MinBinauralFree = Math.Min(report.MinBinauralFree, s.BinauralFree);
                report.MaxNoHrtf = Math.Max(report.MaxNoHrtf, s.NoHrtf);
                report.RefusedAtEnd = Math.Max(report.RefusedAtEnd, s.Refused);
                report.LateBlocks += s.LateBlocks;
                report.Starves += s.Starves;
                report.FrameGap += s.FrameGap;
                report.WorstBlockGapMs = Math.Max(report.WorstBlockGapMs, s.WorstBlockGapMs);
                report.GcCount += s.GcCount;
                report.GcGen2 += s.GcGen2;
                report.GcPauseMs += s.GcPauseMs;
                report.GcLongestMs = Math.Max(report.GcLongestMs, s.GcLongestMs);
            }
            report.Snapshots = world.SnapshotBuilds;
            report.SnapshotBases = world.SnapshotBases;
            report.StartedTotal = (int)startedThisRun;
            var oneOffs = audio.World.OneOffs;
            report.Registration = Registration(oneOffs);
            report.OneOffCosts = OneOffCosts(oneOffs);
            foreach (var (kind, count) in startedKindsThisRun) report.StartedKinds[kind] = count;
            if (report.MinBinauralFree == double.MaxValue) report.MinBinauralFree = 0;
            Console.WriteLine($"  load {load}: {OpenFPS.Sound.Core.Engine.EngineTables.Status()}");
        }

        WriteCsv(outDir, reports);
        if (firstPassAt >= 0)
            Console.WriteLine($"start: {firstPassWall:HH:mm:ss.fff} first placement pass at {firstPassAt:F3} s from process start, process CPU {firstPassCpu:F3} s");
        string text = BuildReport(outDir, reports, feet, spotNote, args);
        File.WriteAllText(Path.Combine(outDir, "report.txt"), text);
        Console.Write(text);
        var starts = provider.StartCheck;
        Console.WriteLine($"recordings: {starts.Watched} started, {starts.Checked} judged by their play position, {starts.NeverStarted} never started");
        facade.Dispose();
        return 0;
    }

    /// <summary>Blocks an engine or machine voice ramped to silence because its producer had not filled them.</summary>
    private static int AllStarves() => EngineVoiceState.GlobalStarves + PhysicalVoiceState.GlobalStarves;

    private static int _lastStarves;

    private static void CloseRow(SecondRow row, double now, FmodAudioProvider provider, MasterTap? tap, double captureRate,
                                 ref long lastStarted, long startedTotal, Dictionary<string, int> startedKinds,
                                 Dictionary<string, int> lastKinds, ref int lastGc, ref int lastGen2,
                                 ref double lastPause, ref long lastLateBlocks, ref long lastFrames,
                                 ref double longestGc)
    {
        row.Started = (int)(startedTotal - lastStarted);
        lastStarted = startedTotal;
        int starves = AllStarves();
        row.Starves = starves - _lastStarves;
        _lastStarves = starves;
        var parts = new List<string>();
        foreach (var (kind, count) in startedKinds)
        {
            int had = lastKinds.GetValueOrDefault(kind);
            int delta = count - had;
            if (delta > 0) parts.Add($"{kind} {delta}");
        }
        row.StartedKinds = string.Join(";", parts);
        foreach (var (kind, count) in startedKinds) lastKinds[kind] = count;

        int gc = GC.CollectionCount(0), gen2 = GC.CollectionCount(2);
        row.GcCount = gc - lastGc;
        row.GcGen2 = gen2 - lastGen2;
        lastGc = gc; lastGen2 = gen2;
        double pause = GC.GetTotalPauseDuration().TotalMilliseconds;
        row.GcPauseMs = pause - lastPause;
        lastPause = pause;
        row.GcLongestMs = longestGc;
        longestGc = 0;

        if (tap != null)
        {
            var cadence = tap.LabCadence;
            row.LateBlocks = cadence.LateBlocks - lastLateBlocks;
            lastLateBlocks = cadence.LateBlocks;
            long frames = cadence.Frames - lastFrames;
            lastFrames = cadence.Frames;
            double elapsed = Math.Max(0.05, now - row.StartedAt);
            row.FrameGap = Math.Max(0, (long)(elapsed * captureRate) - frames);
        }

        var census = provider.VoiceCensus();
        row.Active = census.Active;
        row.NoHrtf = census.NoHrtf;
        row.Refused = census.Refused;
        row.BinauralFree = census.BinauralFree;
    }

    private static void WriteCsv(string outDir, List<LoadReport> reports)
    {
        var sb = new StringBuilder();
        sb.Append("load,second,mixer_max,mixer_avg,mixer_over_samples,blocks_late,worst_block_gap_ms,capture_gap_frames,");
        sb.Append("worst_pass_ms,worst_gap_ms,worst_emitters_ms,worst_loop_ms,voices_started,started_kinds,");
        sb.Append("gc_count,gc_gen2,gc_pause_ms,gc_longest_ms,active,no_hrtf,refused,binaural_free");
        foreach (string name in AudioWorld.LabPartNames) sb.Append(',').Append(name.Replace(' ', '_').Replace('/', '_'));
        foreach (string name in LoopNames) sb.Append(",loop_").Append(name);
        sb.AppendLine();
        foreach (var load in reports)
            foreach (var s in load.Seconds)
            {
                sb.Append(load.Load).Append(',').Append(s.Second)
                  .Append(',').Append(N(s.MixerMax)).Append(',').Append(N(s.MixerSamples > 0 ? s.MixerSum / s.MixerSamples : 0))
                  .Append(',').Append(s.MixerOverSamples)
                  .Append(',').Append(s.LateBlocks).Append(',').Append(N(s.WorstBlockGapMs))
                  .Append(',').Append(s.FrameGap)
                  .Append(',').Append(N(s.WorstPassMs)).Append(',').Append(N(s.WorstGapMs)).Append(',').Append(N(s.WorstEmittersMs))
                  .Append(',').Append(N(s.WorstLoopMs))
                  .Append(',').Append(s.Started).Append(',').Append(Quote(s.StartedKinds))
                  .Append(',').Append(s.GcCount).Append(',').Append(s.GcGen2).Append(',').Append(N(s.GcPauseMs)).Append(',').Append(N(s.GcLongestMs))
                  .Append(',').Append(s.Active).Append(',').Append(s.NoHrtf).Append(',').Append(s.Refused).Append(',').Append(s.BinauralFree);
                foreach (double v in s.PassParts) sb.Append(',').Append(N(v));
                foreach (double v in s.WorstLoopParts) sb.Append(',').Append(N(v));
                sb.AppendLine();
            }
        File.WriteAllText(Path.Combine(outDir, "seconds.csv"), sb.ToString());
    }

    private static string BuildReport(string outDir, List<LoadReport> reports, Vector3 feet, string spotNote, string[] args)
    {
        var sb = new StringBuilder();
        sb.AppendLine("city load: the city arriving at a login, through the client's audio world");
        sb.AppendLine($"  command: OpenFPS.AudioLab --city-load {string.Join(" ", args.Where(a => !a.Equals("--city-load")))}");
        sb.AppendLine($"  build {BuildKind()}; {ProcessorCount()} cores available to this process; spawn {spotNote}");
        sb.AppendLine($"  feet at ({feet.X:F2}, {feet.Y:F2}, {feet.Z:F2}); /tp {StandingSpots.Typed(feet)}");
        sb.AppendLine($"  out {outDir}; mix.wav is FMOD's writer, capture-float.wav the master tap");
        sb.AppendLine();
        foreach (var load in reports)
        {
            sb.AppendLine($"load {load.Load}: {load.Definitions} definitions, registration {load.RegistrationMs:F0} ms, "
                        + $"acoustic bake {load.BakeMs:F0} ms, spawn {load.SpawnAt:F2} s after the manifest arrived");
            sb.AppendLine("  one-offs, first 10 s: " + load.RegistrationFirst10);
            sb.AppendLine("  one-offs, from 10 s: " + load.Registration);
            sb.Append(load.OneOffCosts);
            sb.AppendLine($"  voices started {load.StartedTotal}: {Kinds(load.StartedKinds)}");
            sb.AppendLine($"  mixer at most {100 * load.MixerMax:F0} %, {load.LateBlocks} block(s) late (worst gap {load.WorstBlockGapMs:F0} ms), {load.Starves} starve(s), "
                        + $"capture {load.FrameGap} frame(s) short; position held up to {load.Seconds.Max(s => s.WorstGapMs):F0} ms; "
                        + $"binaural free at least {load.MinBinauralFree}, direct without HRTF at most {load.MaxNoHrtf}, refused {load.RefusedAtEnd}");
            sb.AppendLine($"  gc {load.GcCount} collection(s) ({load.GcGen2} gen2), paused {load.GcPauseMs:F0} ms, longest {load.GcLongestMs:F0} ms; "
                          + $"{load.Snapshots} snapshot(s) built over {load.SnapshotBases} copies of the definitions");
            sb.AppendLine();
            sb.AppendLine("  sec | mixer max | blocks late | starves | worst pass | emitters | held | worst loop | voices | gc pauses | reverbs running/made, echoes");
            foreach (var s in load.Seconds)
            {
                if (s.Second >= 10 && s.Second % 5 != 0 && s.Second != load.Seconds.Count - 1) continue;
                sb.AppendLine($"  {s.Second,3} | {100 * s.MixerMax,8:F0} % | {s.LateBlocks,11} | {s.Starves,7} | {s.WorstPassMs,9:F0} ms | {s.WorstEmittersMs,7:F0} ms | {s.WorstGapMs,6:F0} ms | {s.WorstLoopMs,9:F0} ms | {s.Started,6} | {s.GcCount} / {s.GcPauseMs:F0} ms | {s.StagesRunningMax}/{s.StagesMax}, {s.EchoRigsMax}");
            }
            var steady = load.Seconds.Where(s => s.Second >= 10).ToList();
            if (steady.Count > 0)
            {
                sb.AppendLine($"  steady state (from 10 s): mixer at most {100 * steady.Max(s => s.MixerMax):F0} %, worst pass {steady.Max(s => s.WorstPassMs):F0} ms, "
                            + $"worst loop {steady.Max(s => s.WorstLoopMs):F0} ms, {steady.Sum(s => s.Started)} voice(s) started, {steady.Sum(s => s.GcCount)} collection(s)");
            }
            var worst = load.Seconds.OrderByDescending(s => s.WorstPassMs).FirstOrDefault();
            if (worst != null && worst.WorstPassMs > 0)
            {
                sb.AppendLine($"  worst placement pass ({worst.Second} s, {worst.WorstPassMs:F0} ms): " + Parts(worst.PassStages, worst.PassParts, worst.WorstEmittersMs, worst.WorstPassMs));
            }
            var worstHead = load.Seconds.OrderByDescending(s => s.WorstHeadMs).FirstOrDefault();
            if (worstHead != null && worstHead.WorstHeadMs > 0)
            {
                sb.AppendLine($"  worst listener+map ({worstHead.Second} s, {worstHead.WorstHeadMs:F1} ms): "
                            + string.Join(", ", AudioWorld.LabHeadNames.Select((n, i) => $"{n} {worstHead.HeadParts[i]:F1}")));
                // Each second's worst, so a first-time cost tells itself from a steady one.
                sb.AppendLine("  listener+map by second: " + string.Join("; ", load.Seconds.Where(s => s.WorstHeadMs > 5).Select(s =>
                    $"{s.Second} s {s.WorstHeadMs:F0} ms ({AudioWorld.LabHeadNames[Array.IndexOf(s.HeadParts, s.HeadParts.Max())]} {s.HeadParts.Max():F0})")));
            }
            var worstLoop = load.Seconds.OrderByDescending(s => s.WorstLoopMs).FirstOrDefault();
            if (worstLoop != null && worstLoop.WorstLoopMs > 0)
            {
                double named = worstLoop.WorstLoopParts.Sum();
                sb.AppendLine($"  worst client loop iteration ({worstLoop.Second} s, {worstLoop.WorstLoopMs:F0} ms): "
                            + string.Join(", ", LoopNames.Select((n, i) => $"{n} {worstLoop.WorstLoopParts[i]:F0}"))
                            + $"; unnamed {worstLoop.WorstLoopMs - named:F1} ms");
                double namedOther = worstLoop.WorstLoopOtherParts.Sum();
                sb.AppendLine($"    others inside: "
                            + string.Join(", ", OtherBodies.LabPartNames.Select((n, i) => $"{n} {worstLoop.WorstLoopOtherParts[i]:F0}"))
                            + $"; unnamed {worstLoop.WorstLoopParts[LoopOthers] - namedOther:F1} ms");
                sb.AppendLine($"    others events: {worstLoop.OtherStepCount} step(s), worst {worstLoop.OtherWorstStepMs:F0} ms; "
                            + $"{worstLoop.OtherLandCount} land(s), worst {worstLoop.OtherWorstLandMs:F0} ms");
                sb.AppendLine($"    audio's other steps: {worstLoop.AudioOtherStepsCount} played in {worstLoop.AudioOtherStepsMs:F0} ms "
                            + $"of the {worstLoop.WorstLoopParts[LoopAudio]:F0} ms audio part");
            }
            var firstOthers = load.Seconds.Where(s => s.Second < 10).OrderByDescending(s => s.WorstLoopParts[LoopOthers]).FirstOrDefault();
            var steadyOthers = load.Seconds.Where(s => s.Second >= 10).OrderByDescending(s => s.WorstLoopParts[LoopOthers]).FirstOrDefault();
            if (firstOthers != null && steadyOthers != null)
            {
                sb.AppendLine($"  other bodies' worst pass: first ten seconds {firstOthers.WorstLoopParts[LoopOthers]:F0} ms "
                            + $"(second {firstOthers.Second}, loop {firstOthers.WorstLoopMs:F0} ms), steady state "
                            + $"{steadyOthers.WorstLoopParts[LoopOthers]:F0} ms (second {steadyOthers.Second}, loop {steadyOthers.WorstLoopMs:F0} ms)");
            }
            sb.AppendLine();
        }
        if (reports.Count >= 2)
        {
            sb.AppendLine("first-time cost against making-many-voices cost (repeat=2):");
            var a = reports[0];
            var b = reports[1];
            double FirstTotal(LoadReport r) => r.Seconds.Where(s => s.Second < 10).Sum(s => s.TickSumMs);
            int FirstPasses(LoadReport r) => r.Seconds.Where(s => s.Second < 10).Sum(s => s.TickCount);
            double FirstAvg(LoadReport r) => FirstPasses(r) > 0 ? FirstTotal(r) / FirstPasses(r) : 0;
            double FirstLoop(LoadReport r) => r.Seconds.Where(s => s.Second < 10).Select(s => s.WorstLoopMs).DefaultIfEmpty(0).Max();
            double FirstPass(LoadReport r) => r.Seconds.Where(s => s.Second < 10).Select(s => s.WorstPassMs).DefaultIfEmpty(0).Max();
            sb.AppendLine($"  worst placement pass: load 1 {FirstPass(a):F0} ms, load 2 {FirstPass(b):F0} ms; "
                        + $"first-time cost {FirstPass(a) - FirstPass(b):F0} ms, the rest {FirstPass(b):F0} ms is making the voices");
            sb.AppendLine($"  placement per pass in the first ten seconds: load 1 {FirstAvg(a):F1} ms over {FirstPasses(a)} pass(es), "
                        + $"load 2 {FirstAvg(b):F1} ms over {FirstPasses(b)}; the pass counts differ because the first load's stalls take wall time");
            sb.AppendLine($"  placement in the first ten seconds in all: load 1 {FirstTotal(a):F0} ms, load 2 {FirstTotal(b):F0} ms");
            sb.AppendLine($"  worst client loop iteration: load 1 {FirstLoop(a):F0} ms, load 2 {FirstLoop(b):F0} ms; "
                        + $"first-time cost {FirstLoop(a) - FirstLoop(b):F0} ms");
            sb.AppendLine();
        }
        sb.AppendLine("what the named parts say to move first: the largest part of the worst pass, and the largest part of the worst loop iteration, above.");
        return sb.ToString();
    }

    private static string Parts(double[] stages, double[] parts, double emittersMs, double passMs)
    {
        string[] stageNames = { "listener+map", "paths", "budget", "emitters", "mixer" };
        string stagesText = string.Join(", ", stageNames.Select((n, i) => $"{n} {stages[i]:F0}"));
        double named = parts.Sum();
        string partsText = string.Join(", ", AudioWorld.LabPartNames.Select((n, i) => $"{n} {parts[i]:F0}"));
        double unnamedEmitters = Math.Max(0, emittersMs - named);
        double unnamedPass = Math.Max(0, passMs - stages.Sum());
        return stagesText + "; inside emitters " + partsText
             + $"; unnamed in emitters {unnamedEmitters:F1} ms of {emittersMs:F0} ({(emittersMs > 0 ? 100 * unnamedEmitters / emittersMs : 0):F0} %), "
             + $"unnamed in the pass {unnamedPass:F1} ms of {passMs:F0} ({(passMs > 0 ? 100 * unnamedPass / passMs : 0):F0} %)";
    }

    private static string SoundKind(string sound)
    {
        if (sound.StartsWith("engine:", StringComparison.OrdinalIgnoreCase)) return "Engine";
        if (sound.Equals("engine-distant", StringComparison.OrdinalIgnoreCase)) return "Borrowed";
        if (sound.StartsWith("machine:", StringComparison.OrdinalIgnoreCase)) return "Machine";
        if (sound.StartsWith("train", StringComparison.OrdinalIgnoreCase)) return "Train";
        if (sound.Contains("voice chat", StringComparison.OrdinalIgnoreCase)) return "Talker";
        if (sound.StartsWith("bird", StringComparison.OrdinalIgnoreCase)) return "Bird";
        if (sound.StartsWith("synth:rain", StringComparison.OrdinalIgnoreCase)) return "Rain";
        if (sound.StartsWith("foliage", StringComparison.OrdinalIgnoreCase)) return "Tree";
        return "Entity";
    }

    private static string Kinds(Dictionary<string, int> kinds)
        => kinds.Count == 0 ? "none" : string.Join(", ", kinds.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value}"));

    private static string Quote(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";

    private static string N(double v) => v.ToString("F3", CultureInfo.InvariantCulture);

    private static double Ms(long from) => (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency;

    private static string BuildKind()
    {
#if DEBUG
        return "Debug";
#else
        return "Release";
#endif
    }

    private static int ProcessorCount() => System.Environment.ProcessorCount;
}
