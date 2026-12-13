using System.Diagnostics;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Client.Core;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Sound;

namespace OpenFPS.Tests;

/// <summary>
/// The copies of copies of a clap in a street (the flutter) are searched on a worker, which takes 30-50 ms that the
/// placement thread must not spend. A copy found late starts that much early, so it is heard when the search done in
/// line would have had it heard, and with the same level, place and tone.
/// </summary>
public class OneOffEchoSearchTests
{
    public OneOffEchoSearchTests() { AcousticRegistry.EnsureInitialized(); }

    private static SolidSpec Box(int owner, Vector3 centre, Vector3 size, string material)
        => SolidSpec.OfShape(owner, centre, Quaternion.Identity, size,
                             new Surface(material, new Construction(Vector3.One, new WallBuild(0f, 0f, 0)),
                                         GeometryLayers.Physical | GeometryLayers.Acoustics, SurfaceFlags.None, 0f),
                             null, AcousticRegistry.IsGlass);

    /// <summary>Two brick facades 20 m apart, 12 m high and 120 m long, on asphalt: a street.</summary>
    private static TriangleWorld Street() => new TriangleWorldBuilder(250f).Build(new[]
    {
        Box(1, new Vector3(0f, -0.25f, 0f), new Vector3(200f, 0.5f, 300f), "Asphalt"),
        Box(2, new Vector3(-10.2f, 6f, 0f), new Vector3(0.4f, 12f, 120f), "Brick"),
        Box(3, new Vector3(10.2f, 6f, 0f), new Vector3(0.4f, 12f, 120f), "Brick"),
    }, Array.Empty<SolidSpec>());

    private sealed class Rig
    {
        public readonly RecordingMixer Mixer = new();
        public readonly OneOffSounds Player;
        public readonly AudioEngineFacade Facade;
        public readonly ClientWorldState World = new();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        /// <summary>Each voice started, with the clock of the update that started it.</summary>
        public readonly List<(SpatialEmitter Emitter, double At)> Heard = new();

        public Rig(bool worker)
        {
            World.Clear(new Vector3(200, 40, 200));
            Facade = new AudioEngineFacade(Mixer);
            Facade.InitializeSteppedByHand();
            var acoustics = new SpatialAcoustics();
            acoustics.PublishReflectionWorld(Street(), ((IAcousticWorld)World.GetSnapshot()).Rooms);
            Player = new OneOffSounds(Facade, acoustics, prewarm: false, worker ? new BackgroundWork() : null);
        }

        public double Now => _clock.Elapsed.TotalSeconds;

        public void Hear(Vector3 ears)
        {
            double now = Now;
            int before = Mixer.Started.Count;
            Facade.UpdateListener(ears, Quaternion.Identity, Vector3.Zero, -1);
            Player.Update(World.GetSnapshot(), ears, now, air: World.GetSnapshot().Outdoors);
            Facade.StepByHand();
            Facade.StepByHand();
            for (int i = before; i < Mixer.Started.Count; i++) Heard.Add((Mixer.Started[i], now));
        }

        /// <summary>A clap, pumped until its direct sound has played and then until the copies have had time to come.</summary>
        public void Clap(Vector3 at, Vector3 ears, int seed)
        {
            var clap = new TransientSound
            {
                Character = SoundCharacter.Knock, Hz = 900f, LevelDb = 110f, DecaySeconds = 0.3f, Noisiness = 0.6f, Position = at,
            };
            new WorldAudioPlayer(Player).Receive(new WorldAudioEvent { SourceEntityId = -1, Label = "clap", Sounds = new() { clap }, Seed = seed }, Now);
            var limit = Stopwatch.StartNew();
            while (!Heard.Exists(h => Vector3.Distance(h.Emitter.Position, at) < 0.01f) && limit.Elapsed < TimeSpan.FromSeconds(60))
            {
                Hear(ears);
                Thread.Sleep(2);
            }
            // Long enough for a worker's answer however slow the machine, short of a copy's own flight time.
            var wait = Stopwatch.StartNew();
            while (wait.ElapsedMilliseconds < 400) { Hear(ears); Thread.Sleep(2); }
        }

        /// <summary>When a voice is heard: its start, plus what the facade and the copy added to its delay.</summary>
        public static double HeardAt((SpatialEmitter Emitter, double At) h) => h.At + h.Emitter.DelayMs / 1000.0;
    }

    [Fact]
    public void ACopyFoundOnAWorkerIsHeardWhenTheSearchInLineWouldHaveHadItHeard()
    {
        var at = new Vector3(-7f, 1.5f, 0f);
        var ears = new Vector3(-7f, 1.6f, 4f);

        var inLine = new Rig(worker: false);
        inLine.Clap(at, ears, seed: 1);                 // the first, to warm the JIT and the render
        int first = inLine.Heard.Count;
        inLine.Clap(at, ears, seed: 1);

        var aside = new Rig(worker: true);
        aside.Clap(at, ears, seed: 1);
        int firstAside = aside.Heard.Count;
        aside.Clap(at, ears, seed: 1);

        var a = inLine.Heard.Skip(first).ToList();
        var b = aside.Heard.Skip(firstAside).ToList();
        var directA = a.First(h => Vector3.Distance(h.Emitter.Position, at) < 0.01f);
        var directB = b.First(h => Vector3.Distance(h.Emitter.Position, at) < 0.01f);
        Assert.True(a.Count > 2, "the street gave no copies of copies");
        Assert.Equal(a.Count, b.Count);
        Assert.Equal(0, aside.Player.HigherOrderLate);

        // Each copy against its twin, the two lists put in the same order (two copies can share a place, a wash and a
        // mirror): the same voice, heard at the same moment after the direct sound.
        static List<(SpatialEmitter Emitter, double At)> Ordered(List<(SpatialEmitter Emitter, double At)> l)
            => l.OrderBy(h => h.Emitter.Position.X).ThenBy(h => h.Emitter.Position.Y).ThenBy(h => h.Emitter.Position.Z)
                .ThenBy(h => h.Emitter.Volume).ThenBy(h => h.Emitter.EqLow).ThenBy(h => h.Emitter.SoundId, StringComparer.Ordinal).ToList();
        var orderedA = Ordered(a);
        var orderedB = Ordered(b);
        for (int i = 0; i < orderedA.Count; i++)
        {
            var x = orderedA[i];
            var y = orderedB[i];
            Assert.True(Vector3.Distance(x.Emitter.Position, y.Emitter.Position) < 0.001f);
            Assert.Equal(x.Emitter.Volume, y.Emitter.Volume);
            Assert.Equal(x.Emitter.LevelDb, y.Emitter.LevelDb);
            Assert.Equal(x.Emitter.EqLow, y.Emitter.EqLow);
            Assert.Equal(x.Emitter.EqMid, y.Emitter.EqMid);
            Assert.Equal(x.Emitter.EqHigh, y.Emitter.EqHigh);
            Assert.Equal(x.Emitter.SoundId, y.Emitter.SoundId);
            double inLineAfter = Rig.HeardAt(x) - Rig.HeardAt(directA);
            double asideAfter = Rig.HeardAt(y) - Rig.HeardAt(directB);
            Assert.InRange(asideAfter - inLineAfter, -0.001, 0.001);
        }
        // At least one copy really was late: the test means something only if the worker took time.
        Assert.Contains(b, h => h.At > directB.At);
    }
}
