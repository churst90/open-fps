using System.Globalization;
using System.Numerics;
using System.Text;
using Arch.Core;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.Fmod;
using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Session;
using OpenFPS.Client.Services;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Server;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Geometry;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Materials;
using OpenFPS.Models;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --busy-street [out=DIR] [at=x,z] [yaw=DEG] [sec=40] [warm=10] [rain=10] [every=1] [prerun=20] [rule=old] [all] [debug] [info]: the city's street as the
/// server runs it (its traffic, walkers and trains, the horns its drivers sound), handed to a client's world as the
/// broadcast sends it, heard through the whole client (ClientAudioSystem, other bodies' steps, the rain, the
/// FmodAudioProvider and Steam Audio's binaural stages) in real time, by somebody standing where Cody stood on Main
/// Street on 2026-10-17 (game x 7, z 121). Each <c>every</c> seconds after <c>warm</c>: the binaural pool (free, reverb
/// buses and their heads), the mixer's load, and a census of who holds a stage and who was refused one, by kind
/// (VoiceRegistry's), with the loudest and quietest of each at the ear (dB under the loudest voice playing).
/// rule=old: the binaural pool first come, first served, as before 2026-10-17 (LabLevers.FirstComeStages).
/// Writes DIR/census.txt, the last census printed with the run's totals, and the CPU each thread group used after
/// warming (ThreadCpu). info: the provider's five-second "Mixer load" and budget lines to the lab log. graphics: the
/// pictures' CPU side with a renderer (needs a GPU); graphics=cpu: the same per-tick work with no renderer, each frame
/// taken as drawn when published, on the game's old 5 ms loop; hour=12 or 22 sets the light. With OPENFPS_PROFILE=1
/// the loop's parts are timed (PerfProbe's loop.* names). budgets=on turns stage 2's tracing and engine budgets on
/// (off by default; docs/BAKE_AND_SCHEDULE.md), the same lever as the game's /budgets. blocks: the mixer's blocks after
/// warming and how many came late, a dropout each, timed through a capture of the mix (DIR/capture.wav).
/// </summary>
public static class BusyStreetSpike
{
    private static readonly OpenFPS.Sound.Hearing.HearingSettings LabHearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();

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
    private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);
    private static int I(string s) => int.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>One kind's tally in a census.</summary>
    private sealed class Tally
    {
        public int Staged, Panned, Refused, Unheard, Outranked;
        public float Loudest, Quietest = float.MaxValue, RefusedLoudest;
        public double Distance;
    }

    public static int Run(string[] args)
    {
        if (args.Contains("cost")) return Cost(args);
        if (args.Contains("handover")) return Handover(args);
        string outDir = Arg(args, "out") ?? "/tmp/openfps-busy-street";
        double seconds = double.Parse(Arg(args, "sec") ?? "40", CultureInfo.InvariantCulture);
        double warm = double.Parse(Arg(args, "warm") ?? "10", CultureInfo.InvariantCulture);
        double every = double.Parse(Arg(args, "every") ?? "1", CultureInfo.InvariantCulture);
        bool windowed = args.Contains("window"), quiet = args.Contains("quiet");
        float rain = F(Arg(args, "rain") ?? (windowed ? "0" : "10"));
        float yawDeg = F(Arg(args, "yaw") ?? "0");
        var spotXz = new Vector2(7f, 121f);
        if (Arg(args, "at") is { } at) { var p = at.Split(','); spotXz = new Vector2(F(p[0]), F(p[1])); }
        Directory.CreateDirectory(outDir);
        AcousticRegistry.Initialize();
        // info: the provider's five-second mixer and budget lines, to the lab log (OPENFPS_LAB_LOG), not the terminal.
        if (args.Contains("info"))
        {
            var info = new Serilog.LoggerConfiguration().MinimumLevel.Information();
            Serilog.FileLoggerConfigurationExtensions.File(info.WriteTo,
                System.Environment.GetEnvironmentVariable("OPENFPS_LAB_LOG") ?? "/tmp/openfps-lab.log", shared: true);
            Serilog.Log.Logger = info.CreateLogger();
        }
        else if (!args.Contains("debug")) Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();

        // The server: the city with its traffic, walkers and trains, as DistantUpdatesRig runs it.
        string baseDir = AppContext.BaseDirectory;
        var prefabs = new PrefabRepository(Path.Combine(baseDir, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(baseDir, "maps")), prefabs);
        maps.Initialize();
        if (!maps.TryGetMap("city", out var ecs, out var size, out var grid, out var lookup) || !maps.TryGetMapData("city", out var data))
        { Console.WriteLine("FAIL: no city map"); return 1; }

        // The client's world: the map's static things and the acoustic map the client makes of them, before
        // anything moves on it (PathProbeSpike.LoadAsClient).
        var statics = EntityDefinitionFactory.StaticDefinitions(ecs);
        var world = new ClientWorldState();
        world.Clear(size);
        foreach (var def in statics) world.RegisterDefinition(def, deferAcoustics: true);
        world.SetAcousticMap(EntityAcoustics.GenerateRegions(statics, size, data.MinBound, data.VoxelResolution, data.OcclusionFloor));
        world.UpdateAtmosphere(new WorldStateUpdate
        {
            Temperature = 15f, Humidity = 0.8f, AirPressure = 1013.25f, AirAbsorptionMultiplier = 1f,
            PrecipitationIntensity = rain > 0f ? 0.5f : 0f, RainRateMmPerHour = rain,
        });

        var composites = new CompositeService(maps, prefabs,
            new CompositeRepository(Path.Combine(Path.GetTempPath(), "openfps-no-composites-" + Guid.NewGuid())));
        composites.PlaceRecorded(maps);
        var sessions = new SessionManager();
        var server = new GameServer(new NoUsers());
        server.Attach(maps, sessions, new OccupancyService(maps), new HandsService(maps));
        server.Vehicles.Spawn(maps, composites);
        server.Rail.Spawn(maps);
        // extra-cars=N adds traffic on Main Street through the same route spawn the map's cars use.
        int extraCars = Arg(args, "extra-cars") is { } extra ? I(extra) : 0;
        for (int i = 0; i < extraCars; i++)
        {
            string preset = (i % 3) switch { 0 => "i4_midsize", 1 => "v6", _ => "i4_compact" };
            server.Vehicles.SpawnOne(maps, composites, "city", new VehicleData
            {
                Name = $"Extra traffic {i + 1}", Preset = preset,
                Route = new RouteData { StartRoad = "main_street", Direction = i % 2 == 0 ? 1 : -1, Seed = 9000 + i, WanderMetres = 900f },
            });
        }
        server.Vehicles.Heard = (map, id, label, sounds) => server.EmitWorldAudio(map, id, label, sounds);
        server.Rail.Heard = (map, id, label, sounds) => server.EmitWorldAudio(map, id, label, sounds);
        maps.RefreshEarshotRanges();

        // Standing on the street: the ground under the spot, as /tp puts a body there.
        var feet = StandingSpots.In(ecs, grid, new Vector3(spotXz.X, 1.4f, spotXz.Y), Quaternion.Identity, new Vector3(1.2f, 3f, 1.2f))
                   ?? new Vector3(spotXz.X, 0.1f, spotXz.Y);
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

        // The client, silent: FMOD's real-time file writer in place of the sound card.
        System.Environment.SetEnvironmentVariable("OPENFPS_FMOD_WAV", Path.Combine(outDir, "mix.wav"));
        // blocks: the mixer's own blocks are timed through the master tap, which only a capture attaches.
        bool countBlocks = args.Contains("blocks");
        if (countBlocks) System.Environment.SetEnvironmentVariable("OPENFPS_AUDIO_CAPTURE", Path.Combine(outDir, "capture.wav"));
        // Lab switches set the game's limits here; anything unset is the shipped value.
        var baseOptions = AudioWorldOptions.FromEnvironment();
        var budgets = baseOptions.Budgets;
        if (Arg(args, "engine-echoes") is { } echoCount) budgets = budgets with { Echoes = I(echoCount) };
        if (Arg(args, "engine-voices") is { } engineCount) budgets = budgets with { Engines = I(engineCount) };
        var baseStages = baseOptions.StageBudgets;
        var stages = new StageBudgets
        {
            PathsShare = Arg(args, "paths-share") is { } ps ? D(ps) : baseStages.PathsShare,
            EchoesShare = Arg(args, "echoes-share") is { } es ? D(es) : baseStages.EchoesShare,
            LateFieldShare = Arg(args, "late-share") is { } ls ? D(ls) : baseStages.LateFieldShare,
            ReverbShare = Arg(args, "reverb-share") is { } rs ? D(rs) : baseStages.ReverbShare,
            EnginesShare = Arg(args, "engines-share") is { } gs ? D(gs) : baseStages.EnginesShare,
        };
        var options = new AudioWorldOptions
        {
            WideSources = baseOptions.WideSources, TrianglesOn = baseOptions.TrianglesOn,
            CabinPathsOn = baseOptions.CabinPathsOn, CabinOnePlace = baseOptions.CabinOnePlace,
            Budgets = budgets, Trace = baseOptions.Trace, TailBakeFolder = baseOptions.TailBakeFolder,
            TailBakeOn = baseOptions.TailBakeOn, StageBudgets = stages,
        };
        int echoOrder = Arg(args, "echo-order") is { } eo ? I(eo) : 1;
        // rule=old: the pool first come, first served, as before 2026-10-17.
        var provider = new FmodAudioProvider
        {
            Hearing = LabHearing, Options = options,
            Lab = new LabLevers { FirstComeStages = Arg(args, "rule") == "old", EchoOrder = echoOrder },
        };
        string sounds = LabPaths.Sounds();
        // The pool the game starts first, so the census and the jobs see the same workers.
        OpenFPS.AudioLab.Spikes.LabPool.Start();
        var facade = new AudioEngineFacade(provider, paths: new AudioDataPaths(sounds, null, null));
        if (Arg(args, "bake") == "on") facade.SetTailBake(true);
        if (Arg(args, "budgets") == "on") facade.SetStageBudgets(true);
        facade.InitializeSteppedByHand(sounds);
        if (!facade.IsInitialized) { Console.WriteLine("FAIL: provider init failed"); return 1; }
        var player = new LocalPlayerState { Position = feet, Yaw = yawDeg * MathF.PI / 180f };
        player.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, player.Yaw);
        var mapping = new SoundMappingService(player);
        mapping.Initialize(sounds);
        var beacons = BeaconPreferences.InMemory();
        // beacons=on: the game's defaults, as a player has them; off, the street is measured without them.
        if (Arg(args, "beacons") != "on")
            foreach (var category in Beacons.Categories) beacons.Set(category, false);
        world.Clock = facade.Clock; world.Hearing = facade.Hearing;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // The game's shape: the audio update and everybody else's steps on the audio update thread, the loop
        // publishing the newest handoff as the heads do.
        var audio = new ClientAudioSystem(facade, mapping, player, () => clock.Elapsed.TotalSeconds, beacons: beacons,
                                          threaded: true);
        audio.WorldAudio.Sounds.SelfId = self;
        audio.WorldAudio.Sounds.Self = () => (player.Position, player.Rotation);
        // graphics: the pictures drawn as the game draws them, off screen, so their cost is measured with the rest.
        // graphics=cpu: no renderer (this sandbox has no graphics card); the pictures' CPU side runs as the game's
        // loop makes it, each frame taken as drawn the moment it is published.
        ClientGraphicsSystem? graphics = null;
        OpenFPS.Graphics.Renderer? renderer = null;
        bool cpuGraphics = string.Equals(Arg(args, "graphics"), "cpu", StringComparison.OrdinalIgnoreCase);
        OpenFPS.Graphics.MeshCensus? meshCensus = null;
        IntPtr display = IntPtr.Zero; ulong topWindow = 0;
        uint pictureWidth = 2560, pictureHeight = 1600;
        if (args.Contains("graphics") || cpuGraphics || windowed)
        {
            if (windowed) ApplyWithout(args);
            graphics = new ClientGraphicsSystem(player);
            graphics.SetRoads(MapRoadsBuilder.Build(data, Array.Empty<CrossingRails>()));
            graphics.SetWorldTime(F(Arg(args, "hour") ?? (windowed ? "23" : "12")), 172, facade.Clock.Now);
            if (cpuGraphics) graphics.AttachCpu();
            else if (windowed)
            {
                // window: the game's own picture in a real X window, as PictureSpike's window mode draws it, with the
                // world the server runs (docs/GRAPHICS.md stage 9).
                if (Arg(args, "size") is { } sz && sz.Split('x') is [var sw, var sh]) { pictureWidth = uint.Parse(sw); pictureHeight = uint.Parse(sh); }
                OpenFPS.Graphics.Scene.FastGpu = args.Contains("fastgpu");
                Pictures.ScalePercent = int.Parse(Arg(args, "scale") ?? "75", CultureInfo.InvariantCulture);
                Pictures.Quality = Pictures.ParseQuality(Arg(args, "quality") ?? "high") ?? PictureQuality.High;
                (display, topWindow, ulong win) = PictureSpike.OpenWindow(pictureWidth, pictureHeight);
                renderer = new OpenFPS.Graphics.Renderer { FrameCap = int.Parse(Arg(args, "cap") ?? "60", CultureInfo.InvariantCulture), Intervals = new List<float>() };
                meshCensus = new OpenFPS.Graphics.MeshCensus();
                var counted = meshCensus;
                var cascades = Arg(args, "cascades");
                bool noSunShadows = Omitted(args, "sunshadows"), noAo = Omitted(args, "ao");
                renderer.Post(scene =>
                {
                    scene.Census = counted;
                    ClientGraphicsSystem.Build(scene);
                    if (cascades != null) scene.SunShadows(cascades: uint.Parse(cascades, CultureInfo.InvariantCulture));
                    // The sun's shadow map cannot be switched off from here: one 64-texel cascade a metre deep stands for off.
                    if (noSunShadows) scene.SunShadows(64, 1, 1f);
                    if (noAo) scene.AmbientOcclusion(false);
                });
                int backend = args.Contains("vulkan") ? OpenFPS.Native.Filament.Filament.BackendVulkan : OpenFPS.Native.Filament.Filament.BackendOpenGL;
                if (!renderer.Start(win, pictureWidth, pictureHeight, backend, readable: false)) { Console.WriteLine($"FAIL: {renderer.Failure}"); return 1; }
                graphics.Attach(renderer);
            }
            else
            {
                renderer = new OpenFPS.Graphics.Renderer();
                if (!renderer.Start(0, 1280, 720, OpenFPS.Graphics.Renderer.OpenGL)) { Console.WriteLine($"FAIL: {renderer.Failure}"); return 1; }
                graphics.Attach(renderer);
            }
        }
        bool people = Arg(args, "people") != "off", speech = Arg(args, "speech") != "off";
        var others = new OtherBodies { Clock = facade.Clock };
        long steps = 0;
        if (people)
        {
            audio.Bodies = others;
            others.OnStepTriggered += audio.OnPlayerFootstep;
            others.OnStepTriggered += (_, _, _, _, _) => Interlocked.Increment(ref steps);
            others.OnLandTriggered += audio.OnPlayerLand;
        }
        long audioEvents = 0, speechEvents = 0, audioSounds = 0;
        long audioEventsAtWarm = 0, speechEventsAtWarm = 0, audioSoundsAtWarm = 0;
        long stepsAtWarm = 0;
        int starvesAtWarm = 0;

        // What the broadcast sends this one player, handed over at once.
        // The server runs on a thread of its own, as on the server's machine; what it sends waits in a queue for the
        // client's frame, as off the socket.
        var inbox = new System.Collections.Concurrent.ConcurrentQueue<IMessage>();
        void Deliver(UserSession to, IMessage message)
        {
            if (to != session) return;
            if (message is ServerStateUpdate update)
                foreach (var piece in NetworkService.Pieces(update, 1431))
                    inbox.Enqueue(MemoryPack.MemoryPackSerializer.Deserialize<IMessage>(MemoryPack.MemoryPackSerializer.Serialize<IMessage>(piece))!);
            else inbox.Enqueue(MemoryPack.MemoryPackSerializer.Deserialize<IMessage>(MemoryPack.MemoryPackSerializer.Serialize(message))!);
        }
        void Receive(IMessage message)
        {
            switch (message)
            {
                case ServerStateUpdate update: world.SyncState(update); break;
                case EntityDefinition def: world.RegisterDefinition(def); break;
                case EntityDefinitionBatch batch:
                    foreach (var def in batch.Definitions) world.RegisterDefinition(def);
                    break;
                case EntityRemoved gone: world.RemoveEntities(gone.EntityIds); break;
                case WorldAudioEvent heard:
                    audioEvents++;
                    audioSounds += heard.Sounds?.Count ?? 0;
                    if (heard.Label.StartsWith("speech: ", StringComparison.Ordinal))
                    {
                        speechEvents++;
                        if (!speech) break;
                    }
                    audio.ReceiveWorldAudio(heard);
                    break;
            }
        }
        server.Broadcasted = Deliver;
        server.Sent = Deliver;

        // Who was refused a stage since the last census, by kind.
        var refused = new Dictionary<string, Tally>();
        string KindOf(int id) => audio.World.Voices.TryKeyOf(id, out var key) ? key.Kind.ToString() : id >= 0 ? "Entity" : "unregistered";
        long refusedAll = 0, shortAll = 0;
        provider.RefusedForLab = (e, heard, why) =>
        {
            refusedAll++;
            if (why == BinauralStages.Answer.Short) shortAll++;
            string k = KindOf(e.EntityId);
            if (!refused.TryGetValue(k, out var t)) refused[k] = t = new Tally();
            switch (why)
            {
                case BinauralStages.Answer.Unheard: t.Unheard++; break;
                case BinauralStages.Answer.Outranked: t.Outranked++; break;
                default: t.Refused++; t.RefusedLoudest = MathF.Max(t.RefusedLoudest, heard); break;
            }
        };

        var report = new StringBuilder();
        void Say(string line) { Console.WriteLine(line); report.AppendLine(line); }
        Say($"busy street: feet at ({feet.X:F2}, {feet.Y:F2}, {feet.Z:F2}), yaw {yawDeg}, rain {rain} mm/h, {seconds} s after {warm} s warming; "
          + $"/tp {StandingSpots.Typed(feet)}");

        float dt = PhysicsConstants.FixedDeltaTime;
        long tick = 0;
        var occupancy = new OccupancySystem();
        // window: the eye walks a straight route at walking pace from the spot along the heading (the body on the server
        // is put along it, so the server streams what the walker sees).
        double routeStart = double.NaN;
        float pace = Omitted(args, "still") ? 0f : F(Arg(args, "walk") ?? (windowed ? "1.4" : "0"));
        Vector3[] route = Array.Empty<Vector3>();
        if (pace > 0f)
        {
            var heading = new Vector3(MathF.Sin(yawDeg * MathF.PI / 180f), 0f, MathF.Cos(yawDeg * MathF.PI / 180f));
            route = new Vector3[(int)(pace * (warm + seconds + 60.0)) + 2];
            var floor = feet;
            for (int i = 0; i < route.Length; i++)
            {
                var step = feet + heading * i;
                floor = StandingSpots.In(ecs, grid, new Vector3(step.X, floor.Y + 1.4f, step.Z), Quaternion.Identity, new Vector3(1.2f, 3f, 1.2f)) ?? new Vector3(step.X, floor.Y, step.Z);
                route[i] = floor;
            }
        }
        Vector3 RouteAt(double t)
        {
            double along = Math.Clamp(t * pace, 0.0, route.Length - 1.001);
            int i = (int)along;
            return Vector3.Lerp(route[i], route[i + 1], (float)(along - i));
        }
        void ServerTick()
        {
            tick++;
            if (route.Length > 0 && !double.IsNaN(Volatile.Read(ref routeStart)))
                ecs.Get<Transform>(body).Position = RouteAt(clock.Elapsed.TotalSeconds - routeStart);
            MovementSystem.Update(ecs, data.WalkMin, data.WalkMax, grid, lookup, sessions, maps, dt);
            server.Vehicles.Update("city", ecs, dt);
            server.Rail.Update("city", ecs, dt);
            DrivingSystem.Update(ecs, grid, data.WalkMin, data.WalkMax, dt);
            ParentSystem.Update(ecs, lookup);
            occupancy.Update(ecs, lookup);
            server.BroadcastForTest(tick);
        }
        // The street already under way: walkers part way along their walks, the traffic spread out.
        double prerun = double.Parse(Arg(args, "prerun") ?? "20", CultureInfo.InvariantCulture);
        for (int i = 0; i < prerun / dt; i++) ServerTick();
        while (inbox.TryDequeue(out var early)) Receive(early);
        // The first updates build the scenes and the worker's world (seconds): the street starts after them.
        // On the audio update thread they are waited for, so the street begins on a world already built.
        for (int i = 0; i < 3; i++)
        {
            audio.Update(world.GetSnapshot());
            audio.WaitAudioForTest();
            facade.StepByHand();
        }
        double start = clock.Elapsed.TotalSeconds;
        Volatile.Write(ref routeStart, start);
        double nextCensus = start + warm, end = start + warm + seconds;
        warm += start;
        int worstFree = int.MaxValue, censuses = 0;
        double loadSum = 0, loadMax = 0, refusedAudible = 0;
        long refusedAtWarm = -1;
        Dictionary<string, double>? threadsAtWarm = null;
        double warmedAt = 0;
        long blocksAtWarm = 0, lateBlocksAtWarm = 0;
        var graphicsCensus = new OpenFPS.Native.Platform.ThreadCensus();
        (int, int, int) gcAtWarm = default;
        long framesAtWarm = 0;
        System.Diagnostics.Stopwatch? measuring = null;
        // What the process allocated, collected and paused from the end of warming, and what the snapshots cost.
        long allocAtWarm = 0, buildsAtWarm = 0, entriesAtWarm = 0;
        int gen0AtWarm = 0, gen1AtWarm = 0, gen2AtWarm = 0;
        TimeSpan pausedAtWarm = default;
        // The slowest loop iterations after warming, with how much of each a collection paused the process and which
        // part took the time: a stall with no pause in it is the machine's, not the loop's own work.
        var slow = new List<(double Ms, double Paused, string Parts)>();
        var partMs = new double[7];
        long Part(ref long at) { long now = System.Diagnostics.Stopwatch.GetTimestamp(); double ms = (now - at) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; at = now; return (long)ms; }
        bool running = true;
        var serverThread = new Thread(() =>
        {
            double next = clock.Elapsed.TotalSeconds;
            while (Volatile.Read(ref running))
            {
                ServerTick();
                next += dt;
                double wait = next - clock.Elapsed.TotalSeconds;
                if (wait > 0) Thread.Sleep(TimeSpan.FromSeconds(wait));
                else if (wait < -dt) next = clock.Elapsed.TotalSeconds;
            }
        }) { IsBackground = true, Name = "server" };
        serverThread.Start();
        // The game's audio thread runs the facade's frame at 250 Hz beside the game loop. In the benches the loop
        // steps it; the loop measured here is the game's, so with the pictures the audio frame gets its own thread
        // and the loop keeps only what the game's loop does.
        Thread? audioThread = null;
        if (graphics != null && !quiet)
        {
            audioThread = new Thread(() =>
            {
                long period = System.Diagnostics.Stopwatch.Frequency * 4 / 1000;
                long due = System.Diagnostics.Stopwatch.GetTimestamp();
                while (Volatile.Read(ref running))
                {
                    try { facade.StepByHand(); }
                    catch (Exception ex) { Serilog.Log.Error(ex, "Audio step failed."); }
                    due += period;
                    long now = System.Diagnostics.Stopwatch.GetTimestamp();
                    if (now - due > period) due = now;
                    Thread.Sleep(Math.Max(1, (int)((due - now) * 1000 / System.Diagnostics.Stopwatch.Frequency)));
                }
            }) { IsBackground = true, Name = "AudioEngineThread" };
            audioThread.Start();
        }
        double lastInterpolation = clock.Elapsed.TotalSeconds;
        // With the pictures the lab keeps the game's loop shape: its deadline (200 Hz), not the audio benches'
        // 2 ms sleep, so the pictures' per-iteration cost is measured at the rate the game ran them at.
        var pacer = graphics != null ? new GameLoopPacer() : null;
        // Placement pass mean/worst and gap, sampled once per LabTickCount increment after warming.
        int seenTicks = 0, passCount = 0; double passSum = 0, passWorst = 0, passGapWorst = 0;
        var stagedSum = new Dictionary<string, long>(StringComparer.Ordinal);
        var lateAtWarm = default((long Runs, double BusySeconds));
        try
        {
            while (clock.Elapsed.TotalSeconds < end)
            {
                var work = OpenFPS.Geometry.PerfProbe.Measure("loop.work");
                long iterAt = System.Diagnostics.Stopwatch.GetTimestamp();
                long pausedAt = GC.GetTotalPauseDuration().Ticks;
                bool censused = false;
                double now = clock.Elapsed.TotalSeconds;
                if (route.Length > 0) player.Position = RouteAt(now - start);
                long partAt = iterAt;
                using (OpenFPS.Geometry.PerfProbe.Measure("loop.messages"))
                    while (inbox.TryDequeue(out var message)) Receive(message);
                partMs[0] = Part(ref partAt);
                using (OpenFPS.Geometry.PerfProbe.Measure("loop.interpolate"))
                {
                    world.UpdateInterpolation((float)(now - lastInterpolation), self);
                    lastInterpolation = now;
                }
                partMs[1] = Part(ref partAt);
                WorldSnapshot snapshot;
                using (OpenFPS.Geometry.PerfProbe.Measure("loop.snapshot"))
                    snapshot = world.GetSnapshot();
                partMs[2] = Part(ref partAt);
                using (OpenFPS.Geometry.PerfProbe.Measure("loop.others"))
                {
                    // Quiet, the audio update never runs, so it cannot keep them; people=off leaves no other feet.
                    if (people && (!audio.OwnsOtherBodies || quiet)) others.Update(snapshot, self);
                }
                partMs[3] = Part(ref partAt);
                using (OpenFPS.Geometry.PerfProbe.Measure("loop.audio"))
                    if (!quiet) audio.Update(snapshot);
                // The loop's half of the split, as the session does it.
                if (!quiet) audio.PublishPlaceTo(player);
                partMs[4] = Part(ref partAt);
                using (OpenFPS.Geometry.PerfProbe.Measure("loop.pictures"))
                    graphics?.Update(null, snapshot, self, facade.Clock.Now, world.Wind.At(world.Clock.WorldTime), world.Clock.WorldTime);
                partMs[5] = Part(ref partAt);
                if (audioThread == null && !quiet)
                    using (OpenFPS.Geometry.PerfProbe.Measure("loop.pump"))
                        facade.StepByHand();
                partMs[6] = Part(ref partAt);
                if (audio.World.LabTickCount != seenTicks)
                {
                    seenTicks = audio.World.LabTickCount;
                    if (refusedAtWarm >= 0)
                    {
                        double tickMs = audio.World.LabLastTickMs;
                        passCount++;
                        passSum += tickMs;
                        if (tickMs > passWorst) passWorst = tickMs;
                        if (audio.World.LabLastGapMs > passGapWorst) passGapWorst = audio.World.LabLastGapMs;
                    }
                }

                if (now >= nextCensus)
                {
                    if (refusedAtWarm < 0)
                    {
                        refusedAtWarm = shortAll;
                        // What the warm-up cost is left out of the thread table and the probes.
                        threadsAtWarm = ThreadCpu.Read();
                        OpenFPS.Audio.SteamAudio.TracedEchoes.ResetStats();
                        OpenFPS.Audio.Acoustics.AsyncAcousticWorker.ResetStats();
                        lateAtWarm = OpenFPS.Audio.SteamAudio.LateField.Stats();
                        audioEventsAtWarm = audioEvents; speechEventsAtWarm = speechEvents; audioSoundsAtWarm = audioSounds;
                        stepsAtWarm = Interlocked.Read(ref steps);
                        starvesAtWarm = OpenFPS.Audio.Fmod.EngineVoiceState.GlobalStarves + OpenFPS.Audio.Fmod.PhysicalVoiceState.GlobalStarves;
                        Serilog.Log.Information("Busy street: measurement begins at {At:F2} s", now);
                        seenTicks = audio.World.LabTickCount; passCount = 0; passSum = passWorst = passGapWorst = 0;
                        warmedAt = now;
                        if (provider.MasterTapForLab is { } warmTap) (blocksAtWarm, lateBlocksAtWarm, _, _, _) = warmTap.LabCadence;
                        allocAtWarm = GC.GetTotalAllocatedBytes(precise: false);
                        gen0AtWarm = GC.CollectionCount(0); gen1AtWarm = GC.CollectionCount(1); gen2AtWarm = GC.CollectionCount(2);
                        pausedAtWarm = GC.GetTotalPauseDuration();
                        buildsAtWarm = world.SnapshotBuilds;
                        entriesAtWarm = world.SnapshotOwnEntries;
                        // The warm-up's own probes are not the street's: the loop's numbers start now.
                        OpenFPS.Geometry.PerfProbe.Reset();
                        slow.Clear();
                        // frames=N: the next N pictures saved once warm, to see what the game's own drawing shows.
                        if (renderer != null && Arg(args, "frames") is { } frames)
                            renderer.Capture(int.Parse(frames, CultureInfo.InvariantCulture), Path.Combine(outDir, "frames"), Console.WriteLine);
                        OpenFPS.Geometry.PerfProbe.Drain();
                        if (windowed && renderer != null)
                        {
                            renderer.TakeStats();
                            renderer.Intervals = new List<float>();
                            gcAtWarm = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
                            framesAtWarm = Interlocked.Read(ref renderer.Frames);
                            graphicsCensus.Since(8);
                            measuring = System.Diagnostics.Stopwatch.StartNew();
                        }
                    }
                    nextCensus += every;
                    censuses++;
                    censused = true;
                    var census = Census(provider, KindOf, refused, out int free, out float load, out string headline, out int audibleRefused, stagedSum);
                    worstFree = Math.Min(worstFree, free);
                    loadSum += load; loadMax = Math.Max(loadMax, load);
                    refusedAudible += audibleRefused;
                    Console.WriteLine($"{now - warm,5:F0} s  {headline}");
                    if (censuses == 1)
                    {
                        int npcs = 0, moving = 0, walkers = 0, near = 0;
                        foreach (var b in snapshot.DynamicEntities)
                        {
                            if (b.Definition.Type != EntityType.NPC) continue;
                            npcs++;
                            if (b.Velocity.Length() > 0.3f) moving++;
                            if (ModelKindTable.BodyOf(b.Definition.SoundEmitter.SoundId) is not { } k || k == ModelBody.Walks)
                            {
                                walkers++;
                                if (Vector3.Distance(b.Transform.Position, feet) < 200f) near++;
                            }
                        }
                        Console.WriteLine($"      the client sees {npcs} NPCs, {moving} moving, {walkers} with legs ({near} within 200 m); {others.Count} bodies listened to; {steps} steps so far; {tick} server ticks in {now - start:F1} s");
                    }
                    if (clock.Elapsed.TotalSeconds + every >= end || args.Contains("all")) { report.AppendLine($"at {now - warm:F0} s: {headline}"); report.Append(census); if (args.Contains("all") || clock.Elapsed.TotalSeconds + every >= end) Console.Write(census); }
                    refused.Clear();
                }
                work.Dispose();
                // The census writes and reads more threads: not the loop's own iterations (and once a second).
                if (!censused && refusedAtWarm >= 0)
                {
                    double iterMs = (System.Diagnostics.Stopwatch.GetTimestamp() - iterAt) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    double pausedMs = (GC.GetTotalPauseDuration().Ticks - pausedAt) / (double)TimeSpan.TicksPerMillisecond;
                    if (slow.Count < 8 || iterMs > slow[^1].Ms)
                    {
                        string parts = $"messages {partMs[0]}, interpolate {partMs[1]}, snapshot {partMs[2]}, others {partMs[3]}, "
                                     + $"audio {partMs[4]}, pictures {partMs[5]}, pump {partMs[6]}";
                        slow.Add((iterMs, pausedMs, parts));
                        slow.Sort(static (a, b) => b.Ms.CompareTo(a.Ms));
                        if (slow.Count > 8) slow.RemoveAt(8);
                    }
                }
                using (OpenFPS.Geometry.PerfProbe.Measure("loop.wait"))
                {
                    if (pacer != null) pacer.Wait();
                    else Thread.Sleep(2);
                }
            }
        }
        finally
        {
            // Read while every thread is still alive: a joined thread's time leaves /proc with it.
            if (threadsAtWarm != null)
                Say(ThreadCpu.Between(threadsAtWarm, ThreadCpu.Read(), clock.Elapsed.TotalSeconds - warmedAt).TrimEnd());
            if (threadsAtWarm != null && warmedAt > 0)
            {
                var echoes = OpenFPS.Audio.SteamAudio.TracedEchoes.Stats();
                double echoWindow = Math.Max(1e-9, clock.Elapsed.TotalSeconds - warmedAt);
                Say($"traced echoes: {echoes.Runs} traces in {echoWindow:F0} s, {echoes.BusySeconds / echoWindow:F2} cores of thread time, "
                  + $"answer age {echoes.MeanAgeMs:F0} ms on average, {echoes.MaxAgeMs:F0} ms at most (due to finished)");
                var acoustic = OpenFPS.Audio.Acoustics.AsyncAcousticWorker.Stats();
                Say($"acoustic worker: {acoustic.Runs} runs in {echoWindow:F0} s, {acoustic.BusySeconds / echoWindow:F2} cores of run time, "
                  + $"answer age {acoustic.MeanAgeMs:F0} ms on average, {acoustic.MaxAgeMs:F0} ms at most (oldest request of a run to its answers stored)");
                var late = OpenFPS.Audio.SteamAudio.LateField.Stats();
                double lateRuns = late.Runs - lateAtWarm.Runs, lateBusy = late.BusySeconds - lateAtWarm.BusySeconds;
                Say($"late field: {lateRuns} traces in {echoWindow:F0} s, {lateBusy / echoWindow:F2} cores of thread time, mean {1000 * lateBusy / Math.Max(1, lateRuns):F1} ms a trace");
                long stepsSince = Interlocked.Read(ref steps) - stepsAtWarm;
                int starvesNow = OpenFPS.Audio.Fmod.EngineVoiceState.GlobalStarves + OpenFPS.Audio.Fmod.PhysicalVoiceState.GlobalStarves;
                Say($"placement: {passCount} passes, mean {passSum / Math.Max(1, passCount):F2} ms, worst {passWorst:F1} ms, worst gap {passGapWorst:F1} ms; "
                  + $"other-body step events {stepsSince} ({stepsSince / echoWindow:F1} a second)");
                Say($"starves: {starvesNow - starvesAtWarm} after warming ({1000.0 * (starvesNow - starvesAtWarm) / (echoWindow * 1000.0):F2} a second)");
                Say($"audio events: {(audioEvents - audioEventsAtWarm) / echoWindow:F1} a second, {(speechEvents - speechEventsAtWarm) / echoWindow:F2} speech; "
                  + $"one-off sounds {(audioSounds - audioSoundsAtWarm) / echoWindow:F1} a second, staged mean by kind: "
                  + string.Join(", ", stagedSum.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key} {k.Value / (double)Math.Max(1, censuses):F1}")));
                var alive = ThreadCpu.Alive();
                Say($"threads alive: {alive.Total} ({alive.ByName})");
                var pool = OpenFPS.Native.Platform.WorkPool.Current;
                Say("work pool, jobs late of done: " + string.Join(", ", Enum.GetValues<OpenFPS.Native.Platform.JobClass>()
                    .Select(c => $"{c} {pool.Late(c)}/{pool.Completed(c)}")) + $"; failed {pool.Failed}");
                double window = Math.Max(1e-9, clock.Elapsed.TotalSeconds - warmedAt);
                long alloc = GC.GetTotalAllocatedBytes(precise: false) - allocAtWarm;
                long builds = world.SnapshotBuilds - buildsAtWarm;
                long entries = world.SnapshotOwnEntries - entriesAtWarm;
                Say($"garbage: {alloc / 1048576.0 / window:F1} MB/s allocated over {window:F0} s ({alloc / 1048576.0:F0} MB); "
                  + $"collections {(GC.CollectionCount(0) - gen0AtWarm) / window:F2}/{(GC.CollectionCount(1) - gen1AtWarm) / window:F2}/{(GC.CollectionCount(2) - gen2AtWarm) / window:F2} "
                  + $"a second (gen0/1/2); paused {(GC.GetTotalPauseDuration() - pausedAtWarm).TotalMilliseconds / window:F1} ms a second");
                Say($"snapshots: {builds / window:F1} built a second ({builds} in {window:F0} s), "
                  + $"{entries / (double)Math.Max(1, builds):F1} entries over the base each on average, {world.SnapshotOwnEntriesMax} at most");
                if (slow.Count > 0)
                    Say("slowest iterations: " + string.Join("; ", slow.Select(static w => $"{w.Ms:F1} ms ({w.Paused:F1} paused; {w.Parts})")));
            }
            foreach (var line in OpenFPS.Geometry.PerfProbe.Drain()) Say("[perf] " + line);
            // What the render pool holds now: engines and machines, at which detail, how far off.
            var allRanks = provider.Ranks().Voices;
            var ranks = allRanks.Where(v => v.Detail != null).ToList();
            int reduced = ranks.Count(v => v.Detail == OpenFPS.Sound.Core.Engine.EngineDetail.Reduced);
            Say("engine tables: " + OpenFPS.Sound.Core.Engine.EngineTables.Status());
            Say($"render pool: {ranks.Count} engine(s) and machine(s), {reduced} at reduced detail; "
              + $"{ranks.Count(v => v.Distance < 50f)} within 50 m, {ranks.Count(v => v.Distance >= 150f)} past 150 m");
            Say($"voices at the end: {allRanks.Count}, late field {allRanks.Count(v => v.LateField)}, traced echoes {allRanks.Count(v => v.Echoes)}; "
              + $"sound kinds: {string.Join(", ", allRanks.GroupBy(v => v.Sound.Split(':', 2)[0]).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}"))}");
            if (windowed && renderer != null && measuring != null) ReportWindow(Say, renderer, meshCensus, measuring.Elapsed.TotalSeconds, Interlocked.Read(ref renderer.Frames) - framesAtWarm,
                gcAtWarm, graphicsCensus, player, pictureWidth, pictureHeight);
            if (renderer != null) Say($"pictures: {Interlocked.Read(ref renderer.Frames)} frames drawn");
            else if (cpuGraphics) Say("pictures: CPU side only, every published frame taken as drawn");
            graphics?.Detach(); renderer?.Dispose();
            if (display != IntPtr.Zero) PictureSpike.CloseWindow(display, topWindow);
            Volatile.Write(ref running, false); serverThread.Join(); audioThread?.Join();
            Say($"audio update: {audio.LabCommandsRun} command(s), waited {audio.LabCommandWaitMeanMs:F2} ms each "
              + $"({audio.LabCommandWaitLastMs:F2} ms last, {audio.LabCommandWaitWorstMs:F1} ms at most) between the "
              + "loop's call and the pass that applied it");
            if (countBlocks && provider.MasterTapForLab is { } tap)
            {
                var cadence = tap.LabCadence;
                Say($"mixer blocks after warming: {cadence.Blocks - blocksAtWarm}, {cadence.LateBlocks - lateBlocksAtWarm} late "
                  + $"(more than one and a half blocks after the last); the longest gap over the whole run {cadence.WorstGapMs:F1} ms");
            }
            Say($"tail bake: {facade.TailBakeStatus()}");
            Say($"reverb: {facade.TracedReverbStatus()}");
            audio.Dispose();
            facade.Dispose();
        }
        Say($"totals: {censuses} censuses; binaural free at least {worstFree}; mixer {100 * loadSum / Math.Max(1, censuses):F0} % on average, "
          + $"{100 * loadMax:F0} % at most; {shortAll - Math.Max(0, refusedAtWarm)} refused short of a stage after warming, "
          + $"{refusedAudible} of them within 30 dB of the loudest voice playing");
        var starts = provider.StartCheck;
        Say($"recordings: {starts.Watched} started, {starts.Checked} judged by their play position, {starts.NeverStarted} never started");
        File.WriteAllText(Path.Combine(outDir, "census.txt"), report.ToString());
        return 0;
    }

    // without=a,b,c names what window mode leaves out (docs/GRAPHICS.md stage 9); each name is one feature of the picture.
    private static readonly string[] Switches =
        { "people", "bones", "hiding", "cars", "carlights", "carshadow", "beamshadows", "lampshadows", "lamps", "fire", "sunshadows", "ao", "glare", "sky", "moon", "still", "adapt", "cover",
          "nightcolour", "bounce", "whitebalance", "garagelamps", "buildinglamps", "saloon", "rainlights" };

    private static bool Omitted(string[] args, string name)
        => (Arg(args, "without") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Contains(name, StringComparer.OrdinalIgnoreCase);

    private static void ApplyWithout(string[] args)
    {
        var parts = LightParts.None;
        var omit = ClientGraphicsSystem.LabOmit.None;
        foreach (var name in (Arg(args, "without") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            switch (name.ToLowerInvariant())
            {
                case "people": omit |= ClientGraphicsSystem.LabOmit.People; break;
                case "hiding": ClientGraphicsSystem.NoHiding = true; break;
                case "bones": omit |= ClientGraphicsSystem.LabOmit.Bones; break;
                case "cars": omit |= ClientGraphicsSystem.LabOmit.Vehicles; break;
                case "carlights": parts |= LightParts.Cars; break;
                case "carshadow": OpenFPS.Graphics.WorldPicture.LabJoinCarShadows = false; break;
                case "beamshadows": omit |= ClientGraphicsSystem.LabOmit.BeamShadows; break;
                case "lampshadows": ClientGraphicsSystem.LampShadows = false; break;
                case "lamps": parts |= LightParts.Lamps; break;
                case "fire": parts |= LightParts.Fires; break;
                case "glare": Pictures.Glare = false; break;
                case "sky": parts |= LightParts.Sky; break;
                case "moon": parts |= LightParts.Moon; break;
                case "adapt": parts |= LightParts.Adapt; break;
                case "cover": parts |= LightParts.Cover; break;
                case "nightcolour": OpenFPS.Graphics.NightColour.Enabled = false; break;
                case "bounce": OpenFPS.Graphics.ClearSky.LabNoGroundBounce = true; break;
                case "whitebalance": OpenFPS.Graphics.WhiteBalance.Enabled = false; break;
                case "garagelamps": omit |= ClientGraphicsSystem.LabOmit.GarageLamps; break;
                case "buildinglamps": omit |= ClientGraphicsSystem.LabOmit.BuildingLamps; break;
                case "saloon": OpenFPS.Graphics.CarLights.LabNoSaloon = true; break;
                case "rainlights": omit |= ClientGraphicsSystem.LabOmit.RainLights; break;
                case "sunshadows": case "ao": case "still": break; // done where they act
                default: throw new ArgumentException($"without={name}: not one of {string.Join(", ", Switches)}");
            }
        }
        Pictures.Without = parts;
        if (Arg(args, "kept") is { } kept) OpenFPS.Graphics.Crowd.LabKept = int.Parse(kept);
        OpenFPS.Graphics.Crowd.LabFullSkins = args.Contains("fullskins");
        ClientGraphicsSystem.Omit = omit;
    }

    /// <summary>The window run's figures: what the game logs ("Graphics:"), the intervals' median and 95th percentile, and the census.</summary>
    private static void ReportWindow(Action<string> say, OpenFPS.Graphics.Renderer renderer, OpenFPS.Graphics.MeshCensus? census, double secs, long frames,
                                     (int, int, int) gc0, OpenFPS.Native.Platform.ThreadCensus threads, LocalPlayerState player, uint width, uint height)
    {
        var s = renderer.TakeStats();
        var iv = (renderer.Intervals ?? new List<float>()).OrderBy(x => x).ToList();
        double n = Math.Max(1, s.Frames);
        string Q(double q) => iv.Count == 0 ? "n/a" : $"{iv[Math.Min(iv.Count - 1, (int)(iv.Count * q))]:F1}";
        say($"Graphics: {frames / secs:F1} frames a second at {width}x{height} ({renderer.Backend}); a frame in ms: commands {s.Commands / n:F1}, hook {s.Every / n:F1}, "
          + $"textures {s.Pump / n:F1}, begin {s.Begin / n:F1}, render {s.Render / n:F1}, end {s.End / n:F1}, sleep {s.Sleep / n:F1}; "
          + $"{s.Slow} frames over 50 ms; {s.Refused} refused; GPU {s.Gpu / Math.Max(1, s.GpuFrames):F1} mean; "
          + $"GC {GC.CollectionCount(0) - gc0.Item1}/{GC.CollectionCount(1) - gc0.Item2}/{GC.CollectionCount(2) - gc0.Item3}.");
        say($"interval ms: median {Q(0.5)} p95 {Q(0.95)} p99 {Q(0.99)} max {Q(1.0)} over {iv.Count} frames in {secs:F1} s");
        say($"people poses: {ClientGraphicsSystem.PoseCounts.Set} set, {ClientGraphicsSystem.PoseCounts.Skipped} left alone, over the whole run");
        say($"threads, in cores: {threads.Since(8, "Render", "FEngine::loop", "JobSystem::loop")}");
        if (census == null) return;
        var eye = player.VisualPosition + new Vector3(0f, player.EyeHeight, 0f);
        var (kinds, passes, spots) = census.Count(eye, Vector3.Transform(Vector3.UnitZ, player.Rotation));
        var sb = new StringBuilder("census (meshes, in the view's cone, casting shadows, triangles, parked):");
        long inView = 0;
        foreach (var (kind, c) in kinds) { sb.Append($" {kind} {c.Meshes}/{c.InView}/{c.Casting}/{c.Triangles}/{c.Parked};"); inView += c.InView; }
        say(sb.ToString());
        say($"draws a frame: {inView} meshes in the view's cone by kind (above, in view), plus {passes.Sum(p => p.Casters)} shadow-caster draws in {passes.Count} shadowed spots' passes of {spots} spots");
        foreach (var group in passes.GroupBy(p => p.Kind))
        {
            var c = group.Select(p => p.Casters).OrderBy(x => x).ToList();
            say($"  {group.Key} shadow passes: {c.Count}, casters per pass min {c[0]} median {c[c.Count / 2]} max {c[^1]}, total {c.Sum()} meshes, {group.Sum(p => p.Triangles)} triangles");
            var byKind = group.SelectMany(p => p.ByKind).GroupBy(k => k.Key).OrderByDescending(k => k.Sum(x => x.Value));
            say($"    by kind: {string.Join(", ", byKind.Select(k => $"{k.Key} {k.Sum(x => x.Value)}"))}");
        }
    }

    /// <summary>
    /// --busy-street cost [stages=160] [blocks=2000]: what one binaural stage costs the mixer, as the provider builds
    /// them (Steam Audio's binaural effect at 48 kHz and 1024 samples, bilinear, and the ground image's second effect),
    /// each stage a moving direction, one thread, timed over every stage's block in turn: microseconds a block, and the
    /// share of the block's real time.
    /// </summary>
    private static int Cost(string[] args)
    {
        int stages = int.Parse(Arg(args, "stages") ?? "160", CultureInfo.InvariantCulture);
        int blocks = int.Parse(Arg(args, "blocks") ?? "2000", CultureInfo.InvariantCulture);
        const int Frame = 1024, Rate = 48000;
        var cs = OpenFPS.Native.SteamAudio.Phonon.DefaultContextSettings();
        if (OpenFPS.Native.SteamAudio.Phonon.iplContextCreate(ref cs, out IntPtr ctx) != 0) { Console.WriteLine("FAIL: no Steam Audio"); return 1; }
        var au = new OpenFPS.Native.SteamAudio.Phonon.IPLAudioSettings { samplingRate = Rate, frameSize = Frame };
        var hs = new OpenFPS.Native.SteamAudio.Phonon.IPLHRTFSettings { type = OpenFPS.Native.SteamAudio.Phonon.IPL_HRTFTYPE_DEFAULT, volume = 1f, normType = OpenFPS.Native.SteamAudio.Phonon.IPL_HRTFNORMTYPE_NONE };
        OpenFPS.Native.SteamAudio.Phonon.iplHRTFCreate(ctx, ref au, ref hs, out IntPtr hrtf);
        var es = new OpenFPS.Native.SteamAudio.Phonon.IPLBinauralEffectSettings { hrtf = hrtf };
        var effects = new IntPtr[stages * 2];
        for (int i = 0; i < effects.Length; i++) OpenFPS.Native.SteamAudio.Phonon.iplBinauralEffectCreate(ctx, ref au, ref es, out effects[i]);
        var inB = new OpenFPS.Native.SteamAudio.Phonon.IPLAudioBuffer(); var outB = new OpenFPS.Native.SteamAudio.Phonon.IPLAudioBuffer();
        OpenFPS.Native.SteamAudio.Phonon.iplAudioBufferAllocate(ctx, 1, Frame, ref inB);
        OpenFPS.Native.SteamAudio.Phonon.iplAudioBufferAllocate(ctx, 2, Frame, ref outB);
        var mono = new float[Frame]; var rng = new Random(1);
        for (int i = 0; i < Frame; i++) mono[i] = (float)(rng.NextDouble() * 2 - 1) * 0.1f;
        OpenFPS.Native.SteamAudio.Phonon.iplAudioBufferDeinterleave(ctx, mono, ref inB);
        var watch = new System.Diagnostics.Stopwatch();
        void Apply(IntPtr effect, float angle)
        {
            var prm = new OpenFPS.Native.SteamAudio.Phonon.IPLBinauralEffectParams
            {
                direction = new OpenFPS.Native.SteamAudio.Phonon.IPLVector3 { x = MathF.Sin(angle), y = -0.1f, z = -MathF.Cos(angle) },
                interpolation = OpenFPS.Native.SteamAudio.Phonon.IPL_HRTFINTERPOLATION_BILINEAR, spatialBlend = 1f, hrtf = hrtf, peakDelays = IntPtr.Zero,
            };
            OpenFPS.Native.SteamAudio.Phonon.iplBinauralEffectApply(effect, ref prm, ref inB, ref outB);
        }
        for (int b = 0; b < 50; b++) for (int i = 0; i < effects.Length; i++) Apply(effects[i], b * 0.01f + i);
        foreach (bool ground in new[] { false, true })
        {
            watch.Restart();
            for (int b = 0; b < blocks; b++)
                for (int i = 0; i < stages; i++)
                {
                    Apply(effects[2 * i], b * 0.01f + i);
                    if (ground) Apply(effects[2 * i + 1], -b * 0.01f + i);
                }
            double us = watch.Elapsed.TotalMilliseconds * 1000.0 / (blocks * (double)stages);
            double block = Frame * 1e6 / Rate;
            Console.WriteLine($"  a stage {(ground ? "with its ground image" : "alone")}: {us:F1} us a block of {Frame}, {100 * us / block:F3} % of the block's {block:F0} us; "
                            + $"{stages} stages {100 * us * stages / block:F1} % of one core");
        }
        return 0;
    }

    /// <summary>
    /// --busy-street handover [out=DIR]: whether a voice let go of its binaural stage leaves click-free, through the
    /// whole mixer. A 440 Hz tone 2 m off holds a stage for 1.5 s, then the pool is held down to 10 free (under its
    /// headroom), so the rank lets the tone go: faded and stopped. For comparison a second tone is stopped outright, as
    /// nothing in the rule does. Each end is measured in the master capture: how long the fall took (-1 to -60 dB under
    /// its level) and the largest second difference (a step's mark) within 5 ms of the end against the tone's own
    /// before it. A click stands tens of decibels over the tone's own; a fade adds nothing.
    /// </summary>
    private static int Handover(string[] args)
    {
        string outDir = Arg(args, "out") ?? "/tmp/openfps-handover";
        Directory.CreateDirectory(outDir);
        if (!args.Contains("debug")) Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();
        string wav = Path.Combine(outDir, "capture-float.wav");
        System.Environment.SetEnvironmentVariable("OPENFPS_FMOD_WAV", Path.Combine(outDir, "mix.wav"));
        System.Environment.SetEnvironmentVariable("OPENFPS_AUDIO_CAPTURE", wav);
        System.Environment.SetEnvironmentVariable("OPENFPS_AUDIO_CAPTURE_FLOAT", "1");
        System.Environment.SetEnvironmentVariable("OPENFPS_DITHER", "0");
        AcousticRegistry.Initialize();
        // Its comparison is a voice stopped outright, which StopSound no longer does (LabLevers.HardStops).
        var provider = new FmodAudioProvider { Hearing = LabHearing, Lab = new LabLevers { HardStops = true } };
        string sounds = LabPaths.Sounds();
        // The pool the game starts first, so the census and the jobs see the same workers.
        OpenFPS.AudioLab.Spikes.LabPool.Start();
        var facade = new AudioEngineFacade(provider, paths: new AudioDataPaths(sounds, null, null));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        facade.InitializeSteppedByHand(sounds);
        if (!facade.IsInitialized) { Console.WriteLine("FAIL: provider init failed"); return 1; }
        double tapStart = clock.Elapsed.TotalSeconds;
        const int Rate = 48000;
        var tone = new float[Rate * 2];
        for (int i = 0; i < tone.Length; i++) tone[i] = 0.3f * MathF.Sin(2f * MathF.PI * 440f * i / Rate);
        facade.RegisterSynthesisedSoundFloat("lab:tone", tone, Rate);
        var ear = new Vector3(0f, 1.6f, 0f);
        facade.UpdateListener(ear, Quaternion.Identity, Vector3.Zero, -1);
        SpatialEmitter Tone(int id) => new()
        {
            EntityId = id, SoundId = "lab:tone", Type = EmitterType.WorldLocked, Mode = PlaybackMode.LoopOne,
            Position = ear + new Vector3(1.4f, 0f, 1.4f), Volume = 0.5f, MinDistance = 1f, Range = 200f, Pitch = 1f,
            EqLow = 1f, EqMid = 1f, EqHigh = 1f, ApertureFactor = 1f,
        };
        void Pump(double seconds)
        {
            double until = clock.Elapsed.TotalSeconds + seconds;
            while (clock.Elapsed.TotalSeconds < until) { facade.StepByHand(); Thread.Sleep(2); }
        }
        double letGoAt, stoppedAt;
        try
        {
            Pump(0.5);
            facade.PlayPhysicalSoundDirect(Tone(7001));
            Pump(1.5);
            letGoAt = clock.Elapsed.TotalSeconds - tapStart;
            provider.HoldBinauralVoicesForLab(10);
            Pump(1.0);
            Console.WriteLine($"  the first tone {(provider.IsPlaying(7001) ? "still plays: FAIL" : "was let go")}");
            provider.ReleaseHeldBinauralVoicesForLab();
            facade.PlayPhysicalSoundDirect(Tone(7002));
            Pump(1.5);
            stoppedAt = clock.Elapsed.TotalSeconds - tapStart;
            provider.StopSound(7002);
            Pump(1.0);
        }
        finally { facade.Dispose(); }
        var (l, r, sr) = OpenFPS.AudioLab.Spikes.ClapRoomSpike.ReadStereo(wav);
        Console.WriteLine("  end              | fall -1 to -60 dB | largest second difference within 5 ms of the end, dB over the tone's own");
        foreach (var (name, at) in new[] { ("let go (rule)", letGoAt), ("stopped outright", stoppedAt) })
        {
            int from = Math.Max(2, (int)((at - 0.4) * sr)), to = Math.Min(l.Length, (int)((at + 0.8) * sr));
            double level = 0, own = 0;
            int n0 = (int)(0.1 * sr);
            for (int i = from; i < from + n0; i++)
            {
                level = Math.Max(level, Math.Abs(l[i]) + Math.Abs(r[i]));
                own = Math.Max(own, Math.Abs(l[i] - 2 * l[i - 1] + l[i - 2]) + Math.Abs(r[i] - 2 * r[i - 1] + r[i - 2]));
            }
            if (level < 1e-6) { Console.WriteLine($"  {name,-16} | no tone found"); continue; }
            int w = sr / 1000, fallFrom = -1, fallTo = -1;
            for (int i = from; i + w < to; i += w)
            {
                double pk = 0; for (int j = i; j < i + w; j++) pk = Math.Max(pk, Math.Abs(l[j]) + Math.Abs(r[j]));
                if (fallFrom < 0 && pk < level * 0.891) fallFrom = i;
                if (fallFrom >= 0 && pk < level * 0.001) { fallTo = i; break; }
            }
            if (fallTo < 0) { Console.WriteLine($"  {name,-16} | never fell to -60 dB"); continue; }
            double worst = 0;
            for (int i = Math.Max(2, fallTo - 5 * w); i < Math.Min(l.Length, fallTo + 5 * w); i++)
                worst = Math.Max(worst, Math.Abs(l[i] - 2 * l[i - 1] + l[i - 2]) + Math.Abs(r[i] - 2 * r[i - 1] + r[i - 2]));
            Console.WriteLine($"  {name,-16} | {(fallTo - fallFrom) * 1000.0 / sr,8:F0} ms         | {20 * Math.Log10(worst / own + 1e-12),6:F1}");
        }
        return 0;
    }

    /// <summary>Who holds a binaural stage now and who was refused one since the last census, by kind.</summary>
    private static string Census(FmodAudioProvider provider, Func<int, string> kindOf, Dictionary<string, Tally> refused,
                                 out int free, out float load, out string headline, out int audibleRefused,
                                 Dictionary<string, long>? stagedSum = null)
    {
        var holders = provider.StagesForLab();
        free = provider.SpatialVoicesFree;
        load = provider.MixerLoad;
        var (buses, heads) = provider.ReverbHeadsForLab;
        float loudest = 1e-12f;
        foreach (var h in holders) if (!h.Reflection) loudest = MathF.Max(loudest, h.Heard);
        var kinds = new SortedDictionary<string, Tally>(StringComparer.Ordinal);
        int staged = 0, panned = 0;
        foreach (var h in holders)
        {
            string k = kindOf(h.Id) + (h.Reflection ? " (copy)" : "");
            if (!kinds.TryGetValue(k, out var t)) kinds[k] = t = new Tally();
            if (h.Stage) { t.Staged++; staged++; } else { t.Panned++; panned++; }
            t.Loudest = MathF.Max(t.Loudest, h.Heard);
            t.Quietest = MathF.Min(t.Quietest, h.Heard);
            t.Distance += h.Distance;
        }
        audibleRefused = 0;
        foreach (var (k, r) in refused)
        {
            if (!kinds.TryGetValue(k, out var t)) kinds[k] = t = new Tally();
            t.Refused = r.Refused; t.Unheard = r.Unheard; t.Outranked = r.Outranked;
            t.RefusedLoudest = r.RefusedLoudest;
            if (r.RefusedLoudest > loudest * 0.0316f) audibleRefused += r.Refused;
        }
        static string Db(float level, float loudest) => level <= 0f || level == float.MaxValue ? "   -" : $"{20f * MathF.Log10(MathF.Max(level, 1e-12f) / loudest),5:F0}";
        var sb = new StringBuilder();
        sb.AppendLine("    kind                  staged  panned  short unheard outranked | loudest quietest short-loudest dB under the loudest | mean m");
        foreach (var (k, t) in kinds)
        {
            int n = t.Staged + t.Panned;
            sb.AppendLine($"    {k,-22} {t.Staged,6} {t.Panned,7} {t.Refused,6} {t.Unheard,7} {t.Outranked,9} | {Db(t.Loudest, loudest),7} {Db(t.Quietest, loudest),8} {Db(t.RefusedLoudest, loudest),13} | {(n > 0 ? t.Distance / n : 0),6:F0}");
        }
        if (stagedSum != null)
            foreach (var (k, t) in kinds)
                if (t.Staged > 0) stagedSum[k] = stagedSum.GetValueOrDefault(k) + t.Staged;
        int refusedNow = 0, unheard = 0, outranked = 0;
        foreach (var r in refused.Values) { refusedNow += r.Refused; unheard += r.Unheard; outranked += r.Outranked; }
        headline = $"{holders.Count} playing, {staged} with a stage, {panned} without, {refusedNow} refused short ({audibleRefused} within 30 dB of the loudest), {unheard} unheard, {outranked} outranked; "
                 + $"{free} free; {heads} of {buses} reverb buses with a head; mixer {100 * load:F0} %";
        return sb.ToString();
    }
}
