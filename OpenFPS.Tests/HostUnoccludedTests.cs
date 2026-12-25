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
using OpenFPS.Materials;

namespace OpenFPS.Tests;

/// <summary>
/// A played sound the host marks <see cref="PlacedSound.Unoccluded"/> is heard through a wall as if nothing stood in the
/// way, while the same sound unmarked is blocked by it; one played as the listener's own (<see cref="AudioWorld.PlayOwn"/>)
/// goes with them. The mixer tests run headless on FMOD's no-sound output; run them
/// with <c>-e OPENFPS_FMOD_TESTS=1 -e LD_LIBRARY_PATH=&lt;repo&gt;/lib</c>.
/// </summary>
public class HostUnoccludedTests : IDisposable
{
    private readonly string _dir;
    private static readonly Vector3 Ear = new(0f, 1.7f, 0f);
    private static readonly Vector3 Beyond = new(0f, 1.7f, 6f);

    public HostUnoccludedTests()
    {
        string home = System.Environment.GetEnvironmentVariable("HOME") ?? Path.GetTempPath();
        _dir = Path.Combine(home, ".cache", "openfps-build", "unoccluded", "testdata", Guid.NewGuid().ToString("N"));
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

    /// <summary>A mixer on FMOD's no-sound output over ground and one brick wall with no way round it, between the ear
    /// and <see cref="Beyond"/>.</summary>
    private sealed class Host
    {
        public readonly FmodAudioProvider Provider = new() { NoSound = true };
        public readonly AudioEngineFacade Facade;
        public readonly ClientAudioSystem Audio;
        public readonly ClientWorldState World = new();
        public readonly LocalPlayerState Player = new() { Position = new Vector3(Ear.X, 0f, Ear.Z) };
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

        public Host(string soundsFolder)
        {
            AcousticRegistry.Initialize();
            Facade = new AudioEngineFacade(Provider, paths: new AudioDataPaths(soundsFolder, null, null));
            Facade.InitializeSteppedByHand();
            World.Clear(new Vector3(400, 100, 400));
            Box(World, 9001, new Vector3(0f, -0.1f, 0f), new Vector3(200f, 0.2f, 200f), "Concrete");
            Box(World, 9002, new Vector3(0f, 10f, 3f), new Vector3(200f, 20f, 0.3f), "Brick");
            World.Clock = Facade.Clock;
            World.Hearing = Facade.Hearing;
            Audio = new ClientAudioSystem(Facade, new SoundMappingService(Player), Player, () => _clock.Elapsed.TotalSeconds, prewarm: false);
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

        public VoiceLevel? Voice(PlacedSound sound)
        {
            foreach (var v in Provider.LoudestVoices(16))
                if (v.EntityId == sound.Id && !v.Reflection) return v;
            return null;
        }
    }

    [FmodFact]
    public void An_unoccluded_sound_is_heard_through_a_wall_that_blocks_the_same_sound_unmarked()
    {
        string empty = Path.Combine(_dir, "none");
        Directory.CreateDirectory(empty);
        var host = new Host(empty);
        Assert.True(host.Facade.AddSound("blocked", HostSoundsTests.Wav(440f, 1.0f)));
        Assert.True(host.Facade.AddSound("through", HostSoundsTests.Wav(440f, 1.0f)));

        var blocked = host.Place.Play("blocked", Beyond, loop: true);
        var through = host.Place.Play("through", Beyond, loop: true);
        through.Unoccluded = true;
        Assert.True(through.Unoccluded);
        Assert.False(blocked.Unoccluded);
        host.Run(3.0);

        var b = host.Voice(blocked);
        var t = host.Voice(through);
        Assert.True(b.HasValue, "the blocked sound has no voice");
        Assert.True(t.HasValue, "the unoccluded sound has no voice");
        Assert.True(b!.Value.Occlusion > 0.3f, $"the wall did not block the unmarked sound: occlusion {b.Value.Occlusion}");
        Assert.Equal(0f, t!.Value.Occlusion);
        Assert.False(t.Value.Redirected, "the unoccluded sound was heard from somewhere other than its place");
        Assert.True(t.Value.High > b.Value.High + 6f, $"the wall took as much off the unoccluded sound: {t.Value.High} against {b.Value.High} dB");

        blocked.Stop(); through.Stop();
        host.Facade.Dispose();
    }

    [FmodFact]
    public void The_listeners_own_sound_goes_with_them_and_a_played_one_stays_where_it_was()
    {
        string empty = Path.Combine(_dir, "none");
        Directory.CreateDirectory(empty);
        var host = new Host(empty);
        Assert.True(host.Facade.AddSound("own", HostSoundsTests.Wav(440f, 1.0f)));
        Assert.True(host.Facade.AddSound("left", HostSoundsTests.Wav(660f, 1.0f)));
        var offset = new Vector3(0.3f, 1.2f, 0.2f);

        var own = host.Place.PlayOwn("own", offset, loop: true);
        var left = host.Place.Play("left", host.Player.Position + offset, loop: true);
        Assert.True(own.Unoccluded);
        Assert.Equal(offset, own.Carried);
        Assert.Null(left.Carried);
        host.Run(1.0);

        // Walked 20 m along the wall, a metre at a time.
        for (int m = 1; m <= 20; m++)
        {
            host.Player.Position = new Vector3(Ear.X + m, 0f, Ear.Z);
            host.Player.Velocity = new Vector3(5f, 0f, 0f);
            host.Run(0.2);
        }
        var feet = host.Player.Position;
        Assert.Equal(feet + offset, own.Position);
        Assert.Equal(new Vector3(Ear.X, 0f, Ear.Z) + offset, left.Position);
        var o = host.Voice(own);
        var l = host.Voice(left);
        Assert.True(o.HasValue, "the listener's own sound has no voice");
        Assert.True(l.HasValue, "the played sound has no voice");
        Assert.True(o!.Value.Distance < 2f, $"the listener's own sound was left behind: {o.Value.Distance} m off");
        Assert.True(l!.Value.Distance > 15f, $"the played sound followed the listener: {l.Value.Distance} m off");

        own.Carried = null;
        host.Player.Position = feet + new Vector3(5f, 0f, 0f);
        host.Run(0.3);
        Assert.Equal(feet + offset, own.Position);
        Assert.Throws<ArgumentException>(() => own.Carried = new Vector3(float.NaN, 0f, 0f));

        own.Stop(); left.Stop();
        host.Facade.Dispose();
    }
}
