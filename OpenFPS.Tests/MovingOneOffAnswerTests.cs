using System.Diagnostics;
using System.Numerics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Core;
using OpenFPS.Client.Core;
using OpenFPS.Materials;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Sound;

namespace OpenFPS.Tests;

/// <summary>
/// A one-off that moves as it plays (a sliding door's run, carried by its handle) keeps the simulator's last answer
/// while the next is on its way, as far as it can have gone meanwhile. Told it stood still, a handle a metre from
/// where it was asked about fell to the hand-rolled tracer until the worker answered again: at City Hall's entrance
/// the four voices of a pair of leaves rose 12-17 dB for 170 ms, 1.6 s into their run (2026-12-16).
/// Coordinates are the engine's: x east, y up, z north.
/// </summary>
public class MovingOneOffAnswerTests
{
    public MovingOneOffAnswerTests() { AcousticRegistry.EnsureInitialized(); }

    private static readonly Vector3 Ears = new(0f, 1.6f, 0f);
    /// <summary>The handle's run: 3 m east, 4 m north of the ears, over three seconds.</summary>
    private static readonly Vector3 From = new(-1.5f, 1.6f, 4f), To = new(1.5f, 1.6f, 4f);
    private const float MoveSeconds = 3f;
    private const int Door = 50, Wall = 1;

    /// <summary>An open floor; with <paramref name="wall"/>, a brick wall across it 2 m north of the ears.</summary>
    private static ClientWorldState Floor(bool wall)
    {
        var world = new ClientWorldState();
        world.Geometry.Runner = work => work();
        world.Clear(new Vector3(200, 40, 200));
        if (wall)
            world.RegisterDefinition(new EntityDefinition
            {
                EntityId = Wall,
                Type = EntityType.StaticObject,
                Transform = new Transform { Position = new Vector3(0f, 1.5f, 2f), Rotation = Quaternion.Identity, Scale = Vector3.One },
                Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(20f, 20f, 0.2f), IsSolid = true },
                Material = new MaterialComponent { Material = "Brick" },
            });
        return world;
    }

    /// <summary>
    /// The worker is shown the wall and the game is not, so a voice placed by the worker's answer is behind brick and
    /// one placed by the tracer is in the open. Answered once, at the start of the run: two seconds on, the handle is
    /// 2 m from where it was asked about, within the 2.5 m a sound going 1 m/s can have gone in an answer's age.
    /// </summary>
    [Fact]
    public void AMovingOneOffKeepsTheSimulatorsAnswerWhileTheNextIsOnItsWay()
    {
        var mixer = new RecordingMixer();
        var facade = new AudioEngineFacade(mixer);
        facade.InitializeSteppedByHand();
        using var worker = new AsyncAcousticWorker(new SpatialAcoustics()) { Manual = true };
        var player = new OneOffSounds(facade, new SpatialAcoustics(), prewarm: false) { Worker = worker };
        var game = Floor(wall: false);
        worker.UpdateWorld(Floor(wall: true).GetSnapshot());

        void Hear(double now)
        {
            facade.UpdateListener(Ears, Quaternion.Identity, Vector3.Zero, -1);
            var snap = game.GetSnapshot();
            player.Update(snap, Ears, now, air: snap.Outdoors);
            facade.StepByHand();
            facade.StepByHand();
        }

        var run = new TransientSound
        {
            Character = SoundCharacter.Ring, Hz = 900f, LevelDb = 80f, DecaySeconds = 4f, Noisiness = 0.2f,
            Position = From, MovesTo = To, MoveSeconds = MoveSeconds,
        };
        new WorldAudioPlayer(player).Receive(new WorldAudioEvent { SourceEntityId = Door, Label = "run", Sounds = new() { run }, Seed = 1 }, 0.0);
        var clock = Stopwatch.StartNew();
        while (mixer.Started.Count == 0 && clock.Elapsed < TimeSpan.FromSeconds(60))
        {
            Hear(0.0);
            Thread.Sleep(2);
        }
        Assert.NotEmpty(mixer.Started);
        int voice = mixer.Started[0].EntityId;

        // Asked about from the start of the run, and answered once.
        worker.StepForTest();
        Hear(0.05);
        Assert.True(mixer.Latest[voice].Occlusion > 0.1f, $"the worker's answer was not taken at the start: occlusion {mixer.Latest[voice].Occlusion:F2}");

        Hear(2.0);
        var late = mixer.Latest[voice];
        Assert.Equal(0.5f, late.Position.X, 2);
        Assert.True(late.Occlusion > 0.1f,
                    $"2 m along its run the handle fell to the tracer (occlusion {late.Occlusion:F2}): told it stood still, it outran its answer");
    }
}
