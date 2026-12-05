using System.Globalization;
using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.Fmod;
using OpenFPS.Client.Core;
using OpenFPS.Client.Services;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// Vehicles as bodies in the acoustic scene, rendered through the whole client (docs/PHYSICS_BOUNDARY.md 18.15): a
/// scripted street of cars played in real time to FMOD's file writer, one scenario a run. The shells are on when
/// LabLevers.VehicleShells is on (the default) and OPENFPS_VEHICLE_SHELLS is not 0.
///
///   --vehicle-shells-render scenario=bus|lorry|cab|open out=file.wav [sec=14] [warm=8]
///
/// The file holds the warming too (the scene is built in the first seconds): the first <c>warm</c> seconds are to be
/// cut off.
/// </summary>
public static class VehicleShellsRender
{
    private static readonly OpenFPS.Sound.Hearing.HearingSettings LabHearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();

    private sealed class Car
    {
        public int Id; public string Preset = ""; public Func<double, (Vector3 At, float Heading, Vector3 V)> Path = _ => default;
        public float Length = 4.5f, Width = 1.9f, Height = 1.5f;
    }

    public static int Run(string[] args)
    {
        string Arg(string name, string fallback) => args.FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..] ?? fallback;
        string scenario = Arg("scenario", "bus");
        string outPath = Arg("out", "/tmp/vehicle-shells.wav");
        double seconds = double.Parse(Arg("sec", "14"), CultureInfo.InvariantCulture);
        double warm = double.Parse(Arg("warm", "12"), CultureInfo.InvariantCulture);
        if (!args.Contains("debug")) Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();
        OpenFPS.Materials.AcousticRegistry.Initialize();
        MachineRegistry.EnsureLoaded(Path.Combine(AppContext.BaseDirectory, "machines"));

        // Positions are x east, y up, z north. A heading is the turn about up from north (z) towards east (x).
        (Vector3 At, float Heading, Vector3 V) Along(Vector3 from, Vector3 to, double t0, double speed, double t)
        {
            var d = Vector3.Normalize(to - from);
            double along = Math.Max(0, t - t0) * speed;
            double total = Vector3.Distance(from, to);
            var at = from + d * (float)Math.Min(along, total);
            return (at, MathF.Atan2(d.X, d.Z), along < total && t >= t0 ? d * (float)speed : Vector3.Zero);
        }
        var cars = new List<Car>();
        Vector3 feet = new(0, 0.05f, 0);
        int ridden = -1;
        switch (scenario)
        {
            case "bus":
                // You stand at the kerb. A car is 35 m up the road, driving across your view; a bus crosses
                // between you at 14 m, the same way, a little behind it and then past it.
                cars.Add(new Car { Id = 20, Preset = "boxer4", Path = t => Along(new(-60, 0, 35), new(90, 0, 35), warm, 9.0, t) });
                cars.Add(new Car { Id = 21, Preset = "school_bus", Length = 12f, Width = 2.5f, Height = 3.2f, Path = t => Along(new(-70, 0, 14), new(70, 0, 14), warm, 7.0, t) });
                break;
            case "lorry":
                // You stand 1 m from the side of a parked lorry, idling. A car drives past on its far side, 7 m off.
                feet = new Vector3(-2.2f, 0.05f, 0);
                cars.Add(new Car { Id = 20, Preset = "diesel_truck", Length = 8f, Width = 2.5f, Height = 3.3f, Path = _ => (new Vector3(0.2f, 0, 0), 0f, Vector3.Zero) });
                cars.Add(new Car { Id = 21, Preset = "boxer4", Path = t => Along(new(8, 0, -60), new(8, 0, 60), warm, 11.0, t) });
                break;
            case "cab":
                // You sit in a parked bus's seat, engine idling; two cars go by in the street beside it.
                ridden = Arg("ride", "1") == "1" ? 20 : -1;
                feet = new Vector3(-0.4f, 0.9f, 2.5f);
                cars.Add(new Car { Id = 20, Preset = Arg("cab", "school_bus"), Length = 12f, Width = 2.5f, Height = 3.2f, Path = _ => (new Vector3(0, 0, 0), 0f, Vector3.Zero) });
                cars.Add(new Car { Id = 21, Preset = "boxer4", Path = t => Along(new(9, 0, -60), new(9, 0, 60), warm, 10.0, t) });
                cars.Add(new Car { Id = 22, Preset = "v10", Path = t => Along(new(-11, 0, 70), new(-11, 0, -50), warm + 2, 12.0, t) });
                break;
            case "open":
                // A car passes 4 m from you on an empty road.
                cars.Add(new Car { Id = 20, Preset = "boxer4", Path = t => Along(new(4, 0, -55), new(4, 0, 55), warm, 12.0, t) });
                break;
            default:
                Console.WriteLine($"FAIL: no scenario {scenario}");
                return 1;
        }

        var world = new ClientWorldState();
        world.Clear(new Vector3(4000, 400, 4000));
        world.SetAcousticMap(new AcousticMap(new Vector3(1200, 100, 1200), new Vector3(-600, -10, -600)) { GlobalEnvironmentId = AcousticConstants.GlobalRegionId });
        world.RegisterDefinition(new EntityDefinition
        {
            EntityId = 1, Type = EntityType.StaticObject,
            Transform = new Transform { Position = new Vector3(0, -0.1f, 0), Rotation = Quaternion.Identity, Scale = Vector3.One },
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(400, 0.2f, 400), IsSolid = true },
            Material = new MaterialComponent { Material = "Asphalt" },
        });

        System.Environment.SetEnvironmentVariable("OPENFPS_FMOD_WAV", outPath);
        // The file starts with the mixer, and the street moves on the file's own time, not the loop's: the scene's
        // first build takes a few seconds that differ run to run, and a pass-by must land at the same second in each.
        var fileClock = System.Diagnostics.Stopwatch.StartNew();
        var provider = new FmodAudioProvider { Hearing = LabHearing, Lab = new LabLevers() };
        string sounds = LabPaths.Sounds();
        var facade = new AudioEngineFacade(provider, paths: new AudioDataPaths(sounds, null, null));
        facade.InitializeSteppedByHand(sounds);
        if (!facade.IsInitialized) { Console.WriteLine("FAIL: provider init failed"); return 1; }
        var player = new LocalPlayerState { Position = feet, Yaw = 0f };
        player.Rotation = Quaternion.Identity;
        var mapping = new SoundMappingService(player);
        mapping.Initialize(sounds);
        var beacons = BeaconPreferences.InMemory();
        foreach (var category in Beacons.Categories) beacons.Set(category, false);
        world.Clock = facade.Clock; world.Hearing = facade.Hearing;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var audio = new ClientAudioSystem(facade, mapping, player, () => clock.Elapsed.TotalSeconds, beacons: beacons);
        const int self = 9999;
        audio.WorldAudio.Sounds.SelfId = self;
        audio.WorldAudio.Sounds.Self = () => (player.Position, player.Rotation);

        foreach (var car in cars)
        {
            var profile = MachineRegistry.VehicleFor(car.Preset);
            var def = new EntityDefinition
            {
                EntityId = car.Id, Type = EntityType.NPC, Moves = true,
                Transform = new Transform { Position = new Vector3(0, 0, 0), Rotation = Quaternion.Identity },
                Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(car.Width, car.Height, car.Length), IsSolid = true },
            };
            def.SoundEmitter = new SoundEmitterComponent();
            def.SoundEmitter.IsSynth = true;
            def.SoundEmitter.SoundId = "engine:" + car.Preset;
            def.SoundEmitter.Mode = PlaybackMode.LoopOne;
            // mute=ID keeps a body in the street and takes its voice away, to hear what the others lose behind it.
            def.SoundEmitter.Volume = Arg("mute", "") == car.Id.ToString(CultureInfo.InvariantCulture) ? 0.0001f : 1f;
            def.SoundEmitter.Range = facade.Hearing.AudibleRange(profile.SourceLevelDb);
            def.SoundEmitter.MinDistance = 3f;
            world.RegisterDefinition(def);
        }
        void Place(double t)
        {
            var states = new List<EntityState>();
            foreach (var car in cars)
            {
                var (at, heading, v) = car.Path(t);
                var rot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading);
                // A vehicle's position is on the road (the server places it from its road point; the shell's frame
                // is y up from the road), not at its hull's centre.
                var transform = new Transform { Position = at, Rotation = rot, Scale = Vector3.One };
                states.Add(new EntityState { EntityId = car.Id, Transform = QuantizedTransform.FromTransform(transform), LinearVelocity = v });
                if (car.Id == ridden)
                {
                    player.RidingEntityId = car.Id;
                    player.Position = at + new Vector3(-0.4f, 0.9f, 2.5f);
                    player.Rotation = rot;
                }
            }
            world.SyncState(states.ToArray());
        }

        Console.WriteLine($"scenario {scenario}, shells {(OpenFPS.Audio.Acoustics.VehicleShells.Enabled(new LabLevers()) ? "on" : "off")}, {warm} s warming then {seconds} s");
        Place(0);
        for (int i = 0; i < 3; i++) { audio.Update(world.GetSnapshot()); facade.StepByHand(); }
        double start = clock.Elapsed.TotalSeconds, last = start;
        Console.WriteLine($"scene ready {fileClock.Elapsed.TotalSeconds:F1} s into the file");
        try
        {
            while (fileClock.Elapsed.TotalSeconds < warm + seconds)
            {
                double now = clock.Elapsed.TotalSeconds;
                Place(fileClock.Elapsed.TotalSeconds);
                world.UpdateInterpolation((float)(now - last), self);
                last = now;
                audio.Update(world.GetSnapshot());
                facade.StepByHand();
                Thread.Sleep(2);
            }
        }
        finally { facade.Dispose(); }
        return 0;
    }
}
