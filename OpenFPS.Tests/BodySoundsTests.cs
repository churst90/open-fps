using System.Diagnostics;
using System.Numerics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Sound;

namespace OpenFPS.Tests;

/// <summary>
/// A sound a body makes is made by the body, not by the patch of street it stood on: a shot's tail, a clap's
/// ring, a spoken line. Every one-off a body makes follows that body for as long as it sounds, at its point
/// on the body, turned as the body turns; its echo copies stay on the walls that answered it. Your own are
/// placed on your head like your own steps, so no wall is ever between your hands and your ears.
/// Coordinates are the engine's: x east, y up, z north.
/// </summary>
public class BodySoundsTests
{
    internal const int WalkerId = 41;
    private const int WallId = 42;

    private static readonly Vector3 Ears = new(0f, 1.7f, 0f);
    private static readonly Quaternion North = Quaternion.Identity;

    public BodySoundsTests() { AcousticRegistry.EnsureInitialized(); }

    private static Transform At(Vector3 p, Quaternion? r = null) => new()
    {
        Position = p, Rotation = r ?? Quaternion.Identity, Scale = Vector3.One,
    };

    /// <summary>A walker at x = 10 facing north, and a brick wall 4 m north of them to answer a sound: the
    /// way from the walker to the listener at the origin stays clear as they walk east.</summary>
    internal static ClientWorldState Street()
    {
        var world = new ClientWorldState();
        world.Geometry.Runner = work => work();
        world.Clear(new Vector3(200f, 40f, 200f));
        world.RegisterDefinition(new EntityDefinition
        {
            EntityId = WallId, Type = EntityType.StaticObject, Transform = At(new Vector3(10f, 10f, 4f)),
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(20f, 20f, 0.2f), IsSolid = true },
            Material = new MaterialComponent { Material = "Brick" },
        });
        world.RegisterDefinition(new EntityDefinition
        {
            EntityId = WalkerId, Type = EntityType.NPC, Moves = true, Transform = At(new Vector3(10f, 0f, 0f)),
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.6f, 1.8f, 0.5f), IsSolid = false },
            Material = new MaterialComponent { Material = "Skin" },
        });
        return world;
    }

    internal static void Move(ClientWorldState world, Vector3 position, Quaternion rotation)
        => world.SyncState(new[]
        {
            new EntityState { EntityId = WalkerId, Transform = QuantizedTransform.FromTransform(At(position, rotation)) },
        });

    /// <summary>The one-off player over a mixer that records what it is asked to play and where it is put.</summary>
    internal sealed class Rig
    {
        public readonly SteelDoorSoundTests.CapturingProvider Provider = new();
        public readonly AudioEngineFacade Facade;
        public readonly OneOffSounds Player;
        public readonly ClientWorldState World;
        public readonly WorldAudioPlayer Wire;

        public Rig(ClientWorldState world)
        {
            World = world;
            Facade = new AudioEngineFacade(Provider);
            Facade.InitializeSteppedByHand();
            Player = new OneOffSounds(Facade, new SpatialAcoustics(), prewarm: false);
            Wire = new WorldAudioPlayer(Player);
        }

        /// <summary>One update at <paramref name="at"/>, then the audio thread's turn.</summary>
        public void Step(Vector3 ears, Quaternion rotation, double at)
        {
            Facade.UpdateListener(ears, rotation, Vector3.Zero, -1);
            var snap = World.GetSnapshot();
            Player.Update(snap, ears, at, air: snap.Outdoors);
            Facade.StepByHand();
            Facade.StepByHand();
        }

        public void Play(int source, TransientSound sound, double at = 0.0)
            => Wire.Receive(new WorldAudioEvent
            {
                SourceEntityId = source, Label = "test", Sounds = new() { sound }, Seed = 1,
            }, at);

        /// <summary>Steps at one moment until a voice of this key has started: its first render is on a
        /// worker.</summary>
        public SpatialEmitter WaitForStart(string key, Vector3 ears, Quaternion rotation, double at = 0.0)
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed < TimeSpan.FromSeconds(20))
            {
                Step(ears, rotation, at);
                if (Started(key) is { } started) return started;
                Thread.Sleep(2);
            }
            throw new Xunit.Sdk.XunitException($"'{key}' never started");
        }

        public SpatialEmitter? Started(string key, bool reflection = false)
        {
            foreach (var e in Provider.Emitters)
                if (e.SoundId is not null && e.SoundId.Contains(key) && e.IsReflection == reflection) return e;
            return null;
        }

        /// <summary>Where a voice is now: its latest placement, or where it started.</summary>
        public SpatialEmitter LatestVoice(int voice)
        {
            for (int i = Provider.Updates.Count - 1; i >= 0; i--)
                if (Provider.Updates[i].EntityId == voice) return Provider.Updates[i];
            foreach (var e in Provider.Emitters) if (e.EntityId == voice) return e;
            throw new Xunit.Sdk.XunitException($"voice {voice} was never played");
        }

        /// <summary>Every voice of this key other than <paramref name="direct"/>, and where it was placed:
        /// the echo copies.</summary>
        public List<(int Voice, Vector3 Position)> Copies(string key, int direct)
            => Provider.Emitters.Where(e => e.SoundId is not null && e.SoundId.Contains(key) && e.EntityId != direct)
                             .Select(e => (e.EntityId, e.Position)).ToList();

        public bool WasPlacedAgain(int voice) => Provider.Updates.Exists(u => u.EntityId == voice);
    }

    private static TransientSound Shot(Vector3 feet, Vector3 bodyOffset, string key = "test:shot") => new()
    {
        Character = SoundCharacter.Knock, LevelDb = 112f, Hz = 100f,
        DecaySeconds = 1.8f, Noisiness = 1f,
        Position = feet + bodyOffset,
        OnBody = true, BodyOffset = bodyOffset,
        SynthKey = key,
    };

    /// <summary>
    /// Somebody else fires while walking sideways: a second later the shot's voice is at their hands, a
    /// second and a half of tail on, not where it began; the wall's copies have not moved.
    /// </summary>
    [Fact]
    public void SomebodyElsesShotWalksWithThemAndItsCopiesStayOnTheWall()
    {
        var world = Street();
        var rig = new Rig(world);
        var muzzle = new Vector3(0f, 1.5f, 0.5f);
        rig.Play(WalkerId, Shot(new Vector3(10f, 0f, 0f), muzzle));
        var first = rig.WaitForStart("test:shot", Ears, North);
        Assert.False(first.IsReflection);
        Assert.True(Vector3.Distance(first.Position, new Vector3(10f, 1.5f, 0.5f)) < 0.05f, $"began at {first.Position}");

        // The wall's copy starts as it is answered, a moment after the shot.
        for (int i = 1; i <= 12; i++) rig.Step(Ears, North, i * 0.005);
        var copies = rig.Copies("test:shot", first.EntityId);
        Assert.True(copies.Count > 0, "no copies; played: " + string.Join(", ",
            rig.Provider.Emitters.Select(e => $"{e.SoundId} refl={e.IsReflection} at {e.Position}")));

        // A second of the game's walk (4.5 m/s), east, while facing north.
        for (int i = 1; i <= 60; i++)
        {
            float seconds = i / 60f;
            Move(world, new Vector3(10f + PhysicsConstants.WalkSpeed * seconds, 0f, 0f), North);
            rig.Step(Ears, North, 0.06 + seconds);
        }

        var hands = new Vector3(10f + PhysicsConstants.WalkSpeed, 1.5f, 0.5f);
        var last = rig.LatestVoice(first.EntityId);
        Assert.True(Vector3.Distance(last.Position, hands) < 0.3f,
            $"a second on, the shot is at {last.Position}, not at the hands at {hands}");
        foreach (var (voice, position) in copies)
        {
            Assert.False(rig.WasPlacedAgain(voice), $"the copy {voice} was moved");
            Assert.Equal(position, rig.Provider.Emitters.Find(e => e.EntityId == voice).Position);
        }
    }

    /// <summary>
    /// You fire while walking sideways: the voice is part of you, placed from your ears at your muzzle, and
    /// turning 90 degrees in the tail turns it with you. No wall is between your hands and your ears.
    /// </summary>
    [Fact]
    public void YourOwnShotIsOnYouAndTurnsWithYou()
    {
        var world = Street();
        var rig = new Rig(world);
        var muzzle = new Vector3(0f, 1.5f, 0.5f);
        var feet = new Vector3(10f, 0f, 0f);
        var facing = North;
        rig.Player.SelfId = 7;
        rig.Player.Self = () => (feet, facing);
        var ears = feet + new Vector3(0f, 1.7f, 0f);

        rig.Play(7, Shot(feet, muzzle));
        var first = rig.WaitForStart("test:shot", ears, facing);
        Assert.True(first.FollowsListener);
        Assert.True(Vector3.Distance(ears + first.ListenerOffset, feet + muzzle) < 0.01f,
            $"began at {ears + first.ListenerOffset}, not the muzzle at {feet + muzzle}");
        Assert.Equal(0f, first.Occlusion);

        for (int i = 1; i <= 60; i++)
        {
            float seconds = i / 60f;
            feet = new Vector3(10f + PhysicsConstants.WalkSpeed * seconds, 0f, 0f);
            ears = feet + new Vector3(0f, 1.7f, 0f);
            rig.Step(ears, facing, seconds);
        }
        var last = rig.LatestVoice(first.EntityId);
        Assert.True(last.FollowsListener);
        Assert.True(Vector3.Distance(ears + last.ListenerOffset, feet + muzzle) < 0.01f,
            $"a second on, your shot is at {ears + last.ListenerOffset}, not the muzzle at {feet + muzzle}");
        Assert.Equal(0f, last.Occlusion);
        Assert.Equal(1f, last.EqMid);

        // Turn east in the tail: the muzzle swings from north to east.
        facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        rig.Step(ears, facing, 1.1);
        var turned = rig.LatestVoice(first.EntityId);
        var swung = feet + Vector3.Transform(muzzle, facing);
        Assert.True(turned.FollowsListener);
        Assert.True(Vector3.Distance(ears + turned.ListenerOffset, swung) < 0.01f,
            $"turned, your shot is at {ears + turned.ListenerOffset}, not the muzzle at {swung}");
    }

    /// <summary>A knock on a door is the door's: the walker who knocked moves on, the knock stays.</summary>
    [Fact]
    public void AKnockAtAThingDoesNotFollowAnybody()
    {
        var world = Street();
        var rig = new Rig(world);
        var at = new Vector3(10f, 1.2f, 3.9f);
        rig.Play(WalkerId, new TransientSound
        {
            Character = SoundCharacter.Knock, LevelDb = 80f, Hz = 400f, DecaySeconds = 0.9f, Noisiness = 1f,
            Position = at, SynthKey = "test:knock",
        });
        var first = rig.WaitForStart("test:knock", Ears, North);
        Assert.True(Vector3.Distance(first.Position, at) < 0.01f);

        for (int i = 1; i <= 60; i++)
        {
            float seconds = i / 60f;
            Move(world, new Vector3(10f + PhysicsConstants.WalkSpeed * seconds, 0f, 0f), North);
            rig.Step(Ears, North, seconds);
        }
        var last = rig.LatestVoice(first.EntityId);
        Assert.True(Vector3.Distance(last.Position, at) < 0.01f,
            $"the knock moved to {last.Position} with the walker");
    }
}
