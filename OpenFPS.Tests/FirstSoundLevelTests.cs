using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Fmod;
using OpenFPS.Client.Core;
using OpenFPS.Client.Services;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Acoustics;
using OpenFPS.Sound;
using OpenFPS.Materials;
using OpenFPS.Audio.Acoustics;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The first sound in a new world is heard at its level, as a replay of it is (Resonance's item D, measured headless in
/// a test house of two rooms: a hiss played just after the world was made was 8 dB down for 2 to 3 s, then stepped up).
/// The mixer tests run headless on FMOD's no-sound output; run them with
/// <c>-e OPENFPS_FMOD_TESTS=1 -e LD_LIBRARY_PATH=&lt;repo&gt;/lib</c>.
/// </summary>
public class FirstSoundLevelTests : IDisposable
{
    private readonly ITestOutputHelper _o;
    private readonly string _dir;
    private static readonly Vector3 Ear = new(3f, 1.7f, 3f);
    private static readonly Vector3 Source = new(3f, 1.7f, 5f);

    public FirstSoundLevelTests(ITestOutputHelper o)
    {
        _o = o;
        string home = System.Environment.GetEnvironmentVariable("HOME") ?? Path.GetTempPath();
        _dir = Path.Combine(home, ".cache", "openfps-build", "first-sound", "testdata", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static Transform At(Vector3 p) => new() { Position = p, Rotation = Quaternion.Identity, Scale = Vector3.One };

    private static void Box(ClientWorldState w, int id, Vector3 centre, Vector3 size, string material) =>
        w.RegisterDefinition(new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject, Transform = At(centre),
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = true },
            Material = new MaterialComponent { Material = material },
        });

    private static void Room(ClientWorldState w, int id, Vector3 centre, Vector3 size) =>
        w.RegisterDefinition(new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject, Transform = At(centre),
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size },
            Region = new RegionComponent { FriendlyName = "Room " + id, IsIndoor = true, RoomSize = size },
        });

    /// <summary>Two 6 m rooms side by side with a doorway between them, as a host's test house.</summary>
    private static void House(ClientWorldState w)
    {
        Box(w, 9001, new Vector3(6f, -0.1f, 3f), new Vector3(14f, 0.2f, 8f), "Concrete");
        Box(w, 9002, new Vector3(6f, 3.1f, 3f), new Vector3(14f, 0.2f, 8f), "Concrete");
        Box(w, 9003, new Vector3(-0.1f, 1.5f, 3f), new Vector3(0.2f, 3f, 8f), "Brick");
        Box(w, 9004, new Vector3(12.1f, 1.5f, 3f), new Vector3(0.2f, 3f, 8f), "Brick");
        Box(w, 9005, new Vector3(6f, 1.5f, -1.1f), new Vector3(12f, 3f, 0.2f), "Brick");
        Box(w, 9006, new Vector3(6f, 1.5f, 7.1f), new Vector3(12f, 3f, 0.2f), "Brick");
        Box(w, 9007, new Vector3(6f, 2.5f, 3f), new Vector3(0.2f, 1f, 8f), "Brick");
        Box(w, 9008, new Vector3(6f, 1.0f, 0.2f), new Vector3(0.2f, 2f, 2.4f), "Brick");
        Box(w, 9009, new Vector3(6f, 1.0f, 5.8f), new Vector3(0.2f, 2f, 2.4f), "Brick");
        Room(w, 9010, new Vector3(3f, 1.5f, 3f), new Vector3(6f, 3f, 8f));
        Room(w, 9011, new Vector3(9f, 1.5f, 3f), new Vector3(6f, 3f, 8f));
    }

    private static byte[] Hiss(float seconds, int rate = 44100)
    {
        var rng = new Random(7);
        int n = (int)(seconds * rate);
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(n * 2);
        for (int i = 0; i < n; i++) w.Write((short)((rng.NextDouble() * 2 - 1) * 0.3 * 32767));
        return ms.ToArray();
    }

    /// <summary>A mixer on FMOD's no-sound output with a world made just now, frames stepped by hand in real time.</summary>
    private sealed class Host
    {
        public readonly FmodAudioProvider Provider = new() { NoSound = true };
        public readonly AudioEngineFacade Facade;
        public readonly ClientAudioSystem Audio;
        public readonly ClientWorldState World = new();
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

        public Host(string soundsFolder, bool house)
        {
            AcousticRegistry.Initialize();
            Facade = new AudioEngineFacade(Provider, paths: new AudioDataPaths(soundsFolder, null, null));
            Facade.InitializeSteppedByHand();
            World.Clear(new Vector3(400, 100, 400));
            if (house) House(World);
            World.Clock = Facade.Clock;
            World.Hearing = Facade.Hearing;
            var player = new LocalPlayerState { Position = new Vector3(Ear.X, 0f, Ear.Z) };
            Audio = new ClientAudioSystem(Facade, new SoundMappingService(player), player, () => _clock.Elapsed.TotalSeconds, prewarm: false);
        }

        public AudioWorld Place => Audio.World;

        public void Run(double seconds)
        {
            var until = System.Diagnostics.Stopwatch.StartNew();
            while (until.Elapsed.TotalSeconds < seconds)
            {
                Audio.Update(World.GetSnapshot());
                Facade.StepByHand();
                Thread.Sleep(10);
            }
        }

        /// <summary>The mix's level in dBFS per <paramref name="window"/> seconds over <paramref name="seconds"/>.</summary>
        public double[] Curve(string path, double seconds, double window = 0.1)
        {
            Facade.FmodSystem.getMasterChannelGroup(out var master);
            var tap = MasterTap.Attach(Facade.FmodSystem, master, path, Facade.MixerRate, asFloat: true);
            Assert.NotNull(tap);
            Run(seconds);
            tap!.Dispose();
            var x = HostVolumeTests.ReadWav(path);
            int w = (int)(window * Facade.MixerRate), n = x[0].Length / w;
            var db = new double[n];
            for (int k = 0; k < n; k++)
            {
                double p = 0;
                foreach (var ch in x) for (int i = 0; i < w; i++) { double s = ch[k * w + i]; p += s * s; }
                db[k] = 10 * Math.Log10(Math.Max(p / (w * x.Length), 1e-20));
            }
            return db;
        }
    }

    private static double Median(IEnumerable<double> v) { var a = v.OrderBy(d => d).ToArray(); return a[a.Length / 2]; }

    [FmodFact]
    public void The_first_sound_in_a_house_of_two_rooms_is_at_its_level_from_half_a_second_on() => FirstIsAtItsLevel(true);

    [FmodFact]
    public void The_first_sound_in_an_empty_world_is_at_its_level_from_half_a_second_on() => FirstIsAtItsLevel(false);

    private void FirstIsAtItsLevel(bool house)
    {
        string empty = Path.Combine(_dir, "none");
        Directory.CreateDirectory(empty);
        var host = new Host(empty, house);
        Assert.True(host.Facade.AddSound("hiss", Hiss(1.0f)));

        var first = host.Place.Play("hiss", Source, loop: true);
        var firstCurve = host.Curve(Path.Combine(_dir, "first.wav"), 5.0);
        first.Stop();
        host.Run(1.0);
        var second = host.Place.Play("hiss", Source, loop: true);
        var secondCurve = host.Curve(Path.Combine(_dir, "second.wav"), 5.0);

        _o.WriteLine("first play, dBFS per 100 ms: " + string.Join(" ", firstCurve.Select(d => d.ToString("0.0"))));
        _o.WriteLine("replay,     dBFS per 100 ms: " + string.Join(" ", secondCurve.Select(d => d.ToString("0.0"))));
        double steady = Median(secondCurve.Skip(20));
        // The first voice is heard 0.25 to 0.4 s after the call (cold code in the first update), so the first half second
        // is left out and the next second is judged: the level, not the start.
        double firstAfterHalfSecond = Median(firstCurve.Skip(5).Take(10));
        _o.WriteLine($"steady {steady:0.0}, first 0.5-1.5 s {firstAfterHalfSecond:0.0}, replay 0.5-1.5 s {Median(secondCurve.Skip(5).Take(10)):0.0}");
        Assert.InRange(firstAfterHalfSecond, steady - 1.0, steady + 1.0);
        Assert.InRange(Median(firstCurve.Skip(20)), steady - 1.0, steady + 1.0);
        second.Stop();
        host.Facade.Dispose();
    }
}
