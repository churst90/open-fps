using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Fmod;
using OpenFPS.Client.Core;
using OpenFPS.Client.Services;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Server.Core;
using OpenFPS.Models;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --car-door-world [out=DIR] [mech=0|1] [listen=outside|seat] [at=x,y,z] [stand=x,y,z] [root=DIR/] [nowarm] [debug]:
/// a car door opened and shut 1.3 s later on a city street, through the whole client path (the mixer and its HRTF), at the game's levels
/// with no gain added: the mechanism's economy car (the default, LabLevers.CarDoorMechanism) or the door fitted to one recording (mech=0).
/// The sounds are the server's (OccupancyService.CarDoorSounds), said from the car at its driver's door. The car is
/// parked in Main Street against its east kerb, nose north (at= moves it). listen=outside stands in the road 1.5 m out
/// from the door (/tp 2.4 60.3 0.1), or at stand= (the feet, engine coordinates); listen=seat sits in the driver's seat,
/// in the cabin the game gives the car (as DrivingSpike lays it). The door is heard twice, 4 s apart, and the second is
/// the take: the ear model measures a new buffer on its first play, so a first hearing is placed without its timbre
/// (about 5 dB louder here); nowarm leaves out the first. Writes DIR/capture-float.wav.
/// </summary>
public static class CarDoorWorldSpike
{
    private static readonly OpenFPS.Sound.Hearing.HearingSettings LabHearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();

    public static int Run(string[] args)
    {
        string outDir = Arg(args, "out") ?? "/tmp/openfps-car-door";
        string root = Arg(args, "root") ?? AppContext.BaseDirectory;
        bool mech = Arg(args, "mech") != "0";
        bool seat = Arg(args, "listen") == "seat";
        var spot = new Vector3(5f, 0.1f, 60f);   // in Main Street against its east kerb, nose north
        if (Arg(args, "at") is { } at) spot = Parse(at);
        Directory.CreateDirectory(outDir);
        AcousticRegistry.Initialize();
        if (!args.Contains("debug")) Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();

        var snapshot = OpenFPS.AudioLab.Spikes.PathProbeSpike.LoadAsClient(root, "city");
        var world = new ClientWorldState();
        world.Clear(new Vector3(4000, 400, 4000));
        foreach (var e in snapshot.Entities.Values) world.RegisterDefinition(e.Definition, deferAcoustics: true);
        world.SetAcousticMap(snapshot.AcousticMap!);

        string wav = Path.Combine(outDir, "capture-float.wav");
        System.Environment.SetEnvironmentVariable("OPENFPS_AUDIO_CAPTURE", wav);
        System.Environment.SetEnvironmentVariable("OPENFPS_AUDIO_CAPTURE_FLOAT", "1");
        var provider = new FmodAudioProvider { Hearing = LabHearing };
        provider.Lab.CarDoorMechanism = mech;
        var facade = new AudioEngineFacade(provider);
        string sounds = LabPaths.Sounds();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        facade.InitializeSteppedByHand(sounds);
        if (!facade.IsInitialized) { Console.WriteLine("FAIL: provider init failed"); return 1; }
        var player = new LocalPlayerState();
        var mapping = new SoundMappingService(player);
        mapping.Initialize(sounds);
        var beacons = BeaconPreferences.InMemory();
        foreach (var category in Beacons.Categories) beacons.Set(category, false);
        world.Clock = facade.Clock; world.Hearing = facade.Hearing;
        var audio = new ClientAudioSystem(facade, mapping, player, () => clock.Elapsed.TotalSeconds, beacons: beacons);
        const int Self = 990_003;
        audio.WorldAudio.Sounds.SelfId = Self;
        audio.WorldAudio.Sounds.Self = () => (player.Position, player.Rotation);

        // The car faces north (+z); its left door's latch end is the door's rear edge, the hinge 0.5 m ahead of it.
        var heading = Quaternion.Identity;
        var v = MachineRegistry.VehicleFor("i4_economy");
        var g = VehicleCabin.Measure(v)!.Value;
        // Where the server puts the driver's door (OccupancyService.CarDoor): 0.75 m out from the seat, at hip height.
        var seatAt = spot + CabinSpike.Seat(v, "driver");
        var doorCentre = seatAt + new Vector3(-0.75f, 0.55f, 0f);
        var latch = doorCentre - Vector3.UnitZ * 0.5f;
        // The car and its cabin, as the game has them parked (DrivingSpike's AddVehicle and AddRoom), whether or not you sit in it.
        int carId = 990_010, roomId = 990_011;
        world.RegisterDefinition(new EntityDefinition
        {
            EntityId = carId, Type = EntityType.NPC, Moves = true,
            Transform = new Transform { Position = spot, Rotation = heading },
            Collider = new ColliderComponent { Shape = ColliderShape.Box, IsSolid = true, Size = new Vector3(v.WidthMetres, v.HeightMetres, v.LengthMetres) },
        });
        var centre = new Vector3(0f, g.FloorTop + g.Hc * 0.5f, g.Cz);
        var size = new Vector3(g.Wc, g.Hc, g.Lc);
        string lining = VehicleCabin.MaterialOf((v.Body ?? VehicleBody.Saloon).CabinAbsorption >= 0.25f ? VehicleCabin.Carpet : VehicleCabin.Steel);
        int I(string m) => AcousticRegistry.TryGetResonanceIndex(m, out int k) ? k : 0;
        world.RegisterDefinition(new EntityDefinition
        {
            EntityId = roomId, Type = EntityType.Trigger, Moves = true,
            Transform = new Transform { Position = spot + centre, Rotation = heading, Scale = Vector3.One },
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = false },
            Region = new RegionComponent
            {
                FriendlyName = v.Name, IsIndoor = true, RoomSize = size, ReverbTimeScale = 1f,
                Materials = new[] { I(lining), I(lining), I("Glass"), I("Glass"), I("Glass"), I("Glass") },
            },
        });
        world.SyncState(new[]
        {
            new EntityState { EntityId = carId, Transform = QuantizedTransform.FromTransform(new Transform { Position = spot, Rotation = heading }) },
            new EntityState { EntityId = roomId, Transform = QuantizedTransform.FromTransform(new Transform { Position = spot + centre, Rotation = heading, Scale = Vector3.One }) },
        });
        if (seat)
        {
            player.RidingEntityId = carId;
            player.Position = seatAt;
            player.Yaw = 0f;
            player.Rotation = heading;
        }
        else
        {
            player.Position = Arg(args, "stand") is { } st
                ? Parse(st)
                : new Vector3(doorCentre.X - 1.5f, spot.Y, doorCentre.Z);
            var toDoor = latch - (player.Position + new Vector3(0f, 1.2f, 0f));
            player.Yaw = MathF.Atan2(toDoor.X, toDoor.Z);
            player.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, player.Yaw);
        }

        var door = OccupancyService.CarDoorSounds(doorCentre, Vector3.UnitZ, 1.3f);
        var ev = new WorldAudioEvent { SourceEntityId = carId, Label = "car door", Seed = 3, Sounds = door };
        int noHrtf = 0;
        void Pump(double seconds)
        {
            var until = clock.Elapsed.TotalSeconds + seconds;
            while (clock.Elapsed.TotalSeconds < until)
            {
                audio.Update(world.GetSnapshot());
                facade.StepByHand();
                noHrtf = Math.Max(noHrtf, provider.VoiceCensus().NoHrtf);
                Thread.Sleep(4);
            }
        }
        try
        {
            Pump(8.0);
            // Once to make the renders and have the ear measure them, as the game has them the second time.
            if (!args.Contains("nowarm")) audio.WorldAudio.Receive(ev, provider.Clock.Now);
            Pump(4.0);
            Console.WriteLine($"  open {door[0].LevelDb:F1} dB, shut {door[1].LevelDb:F1} dB at 1 m; listener {player.Position}, door latch {latch}, mechanism {(mech ? "on" : "off")}");
            Console.WriteLine($"  the take starts at: {clock.Elapsed.TotalSeconds:F2} s of the capture (the first, warm-up door is before it)");
            audio.WorldAudio.Receive(ev, provider.Clock.Now);
            Pump(3.5);
            Console.WriteLine($"  mixer: {noHrtf} direct voice(s) without HRTF at most");
        }
        finally { facade.Dispose(); }
        return 0;
    }

    private static Vector3 Parse(string xyz)
    {
        var p = xyz.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        return new Vector3(p[0], p[1], p[2]);
    }

    private static string? Arg(string[] args, string key)
    {
        foreach (var a in args) if (a.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) return a[(key.Length + 1)..];
        return null;
    }
}
