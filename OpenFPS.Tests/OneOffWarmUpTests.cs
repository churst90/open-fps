using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Core;
using OpenFPS.Client.Core;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Sound;

namespace OpenFPS.Tests;

/// <summary>
/// The map's arrival warms the one-off placement code on a Build job (OneOffSounds.WarmPlacement): the
/// searches, the copy queues and the path run once with a throwaway source. Warming places nothing, and the
/// first real one-off queues exactly the copies it queued before, so the fix cannot change what is heard.
/// </summary>
public class OneOffWarmUpTests
{
    public OneOffWarmUpTests() { AcousticRegistry.EnsureInitialized(); }

    private static readonly Vector3 Ears = new(0f, 1.6f, 0f);
    private static readonly Vector3 Ahead = new(0f, 1.6f, 3f);

    /// <summary>A brick wall whose face is the plane x = 4: the first knock's copies come off it.</summary>
    private static ClientWorldState Room()
    {
        var world = new ClientWorldState();
        world.Geometry.Runner = work => work();
        world.Clear(new Vector3(200, 40, 200));
        world.RegisterDefinition(new EntityDefinition
        {
            EntityId = 1,
            Type = EntityType.StaticObject,
            Transform = new Transform { Position = new Vector3(4.1f, 1.5f, 0f), Rotation = Quaternion.Identity, Scale = Vector3.One },
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.2f, 20f, 40f), IsSolid = true },
            Material = new MaterialComponent { Material = "Brick" },
        });
        return world;
    }

    /// <summary>Starts a knock at <see cref="Ahead"/> and pumps until it plays; returns every voice started.</summary>
    private static List<string> FirstKnock(bool warm)
    {
        var world = Room();
        var snapshot = world.GetSnapshot();
        var mixer = new RecordingMixer();
        var facade = new AudioEngineFacade(mixer);
        facade.InitializeSteppedByHand();
        var player = new OneOffSounds(facade, new SpatialAcoustics(), prewarm: false);
        var echoes = new EngineReflections();
        echoes.SyncGeometry(snapshot);

        if (warm)
        {
            player.WarmPlacement(snapshot, Ears, echoes);
            Assert.Empty(mixer.Started);
            Assert.Equal(0, player.Pending_Count);
        }

        player.Receive(new[]
        {
            new TransientSound
            {
                Character = SoundCharacter.Knock, Hz = 140f, LevelDb = 95f, DecaySeconds = 0.5f,
                Noisiness = 0.5f, Position = Ahead,
            },
        }, -1, 1, "knock", 0.0);

        var clock = Stopwatch.StartNew();
        while (mixer.Started.Count == 0 && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            facade.UpdateListener(Ears, Quaternion.Identity, Vector3.Zero, -1);
            player.Update(snapshot, Ears, 0.0, echoes, snapshot.Outdoors);
            facade.StepByHand();
            facade.StepByHand();
            if (mixer.Started.Count == 0) System.Threading.Thread.Sleep(1);
        }
        Assert.NotEmpty(mixer.Started);
        Assert.DoesNotContain(mixer.Started, e => e.SoundId == "synth:warm");
        return mixer.Started.Select(e => string.Create(CultureInfo.InvariantCulture,
            $"{e.EntityId}|{e.SoundId}|{e.Position.X:F4},{e.Position.Y:F4},{e.Position.Z:F4}|"
            + $"{e.Volume:R}|{e.EqLow:R}|{e.EqMid:R}|{e.EqHigh:R}|{e.DelayMs:R}")).ToList();
    }

    [Fact]
    public void TheFirstOneOffQueuesTheSameCopiesWarmedOrNot()
    {
        var cold = FirstKnock(warm: false);
        var warm = FirstKnock(warm: true);
        Assert.Equal(cold, warm);
        Assert.True(cold.Count > 1, "the knock should have copies off the wall");
    }
}
