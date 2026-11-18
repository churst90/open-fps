using System.Diagnostics;
using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Client.Core;
using OpenFPS.Sound;
using OpenFPS.Common;
using OpenFPS.Common.Networking;

namespace OpenFPS.Tests;

/// <summary>
/// "When I'm walking sidewalks and clapping, the clap sounds off to the side where I just came from"
/// (Cody, 2026-10-03). The server places a clap where it last had the body; walking, that is a step
/// behind the client. A sound made on a body is placed on the body as it is now.
/// </summary>
public class OwnClapTests
{
    [Trait("Category", "Timing")] // depends on this machine's speed or on real time; not run on CI
    [Fact]
    public void YourOwnClapIsOnYouWhereYouAreNow()
    {
        var provider = new SteelDoorSoundTests.CapturingProvider();
        var facade = new AudioEngineFacade(provider);
        facade.InitializeSteppedByHand();
        var player = new OneOffSounds(facade, new OpenFPS.Audio.Acoustics.SpatialAcoustics(), prewarm: false);
        // The client has you 1.4 m further along than the server did, facing east (+x).
        var feet = new Vector3(11.4f, 0f, 5f);
        var east = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        player.SelfId = 7;
        player.Self = () => (feet, east);
        var ear = feet + new Vector3(0, 1.7f, 0);
        facade.UpdateListener(ear, east, Vector3.Zero, -1);

        var clap = new TransientSound
        {
            Character = SoundCharacter.Knock, LevelDb = Applause.SingleClapDb, SynthKey = Applause.ClapKey,
            DecaySeconds = 0.15f, Noisiness = 1f,
            Position = new Vector3(10f, 1.25f, 5f) + new Vector3(0.3f, 0f, 0f),     // where the server had you
            OnBody = true, BodyOffset = new Vector3(0f, 1.25f, 0.3f),
        };
        var client = new ClientWorldState();
        client.Clear(new Vector3(100, 20, 100));
        var clock = Stopwatch.StartNew();
        new WorldAudioPlayer(player).Receive(new WorldAudioEvent { SourceEntityId = 7, Label = "clap", Sounds = new() { clap }, Seed = 1 }, clock.Elapsed.TotalSeconds);
        // Rendered off the game thread: ten seconds, since a busy full run took longer than one.
        double until = clock.Elapsed.TotalSeconds + 10.0;
        while (clock.Elapsed.TotalSeconds < until && provider.Emitters.Count == 0)
        {
            var snap = client.GetSnapshot();
            player.Update(snap, ear, clock.Elapsed.TotalSeconds, air: snap.Outdoors);
            facade.StepByHand();
            System.Threading.Thread.Sleep(5);
        }
        var played = provider.Emitters.Find(e => e.SoundId.Contains("clap") && !e.IsReflection);
        Assert.NotNull(played.SoundId);
        // In front of your chest, where you are now: 0.3 m east of your feet, 1.25 m up.
        Assert.True(Vector3.Distance(played.Position, new Vector3(11.7f, 1.25f, 5f)) < 0.01f, $"played at {played.Position}");
    }

    /// <summary>
    /// Your clap is on your hands for all of its ring, not only where your hands were when it began: a
    /// step walked in its tail carries it, and a turn in its tail swings it round you.
    /// </summary>
    [Fact]
    public void YourOwnClapFollowsYouAndTurnsWithYou()
    {
        var world = BodySoundsTests.Street();
        var rig = new BodySoundsTests.Rig(world);
        var hands = new Vector3(0f, 1.25f, 0.3f);
        var feet = new Vector3(10f, 0f, 0f);
        var facing = Quaternion.Identity;
        rig.Player.SelfId = 7;
        rig.Player.Self = () => (feet, facing);
        var ears = feet + new Vector3(0f, 1.7f, 0f);
        rig.Play(7, Clap(feet, hands));
        var first = rig.WaitForStart("test:clap", ears, facing);
        Assert.True(first.FollowsListener);
        Assert.True(Vector3.Distance(ears + first.ListenerOffset, feet + hands) < 0.01f);

        // A step in the clap's 0.05 s tail; the game's walk is 4.5 m/s.
        feet += new Vector3(PhysicsConstants.WalkSpeed * 0.04f, 0f, 0f);
        ears = feet + new Vector3(0f, 1.7f, 0f);
        rig.Step(ears, facing, 0.04);
        var walked = rig.LatestVoice(first.EntityId);
        Assert.True(walked.FollowsListener);
        Assert.True(Vector3.Distance(ears + walked.ListenerOffset, feet + hands) < 0.01f,
            $"walked, your clap is at {ears + walked.ListenerOffset}, not the hands at {feet + hands}");

        // And turned east it swings to the new front.
        facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        rig.Step(ears, facing, 0.044);
        var turned = rig.LatestVoice(first.EntityId);
        var swung = feet + Vector3.Transform(hands, facing);
        Assert.True(turned.FollowsListener);
        Assert.True(Vector3.Distance(ears + turned.ListenerOffset, swung) < 0.01f,
            $"turned, your clap is at {ears + turned.ListenerOffset}, not the hands at {swung}");
    }

    /// <summary>Somebody else's clap is on their hands while they walk: a step in its tail carries it.</summary>
    [Fact]
    public void SomebodyElsesClapFollowsThem()
    {
        var world = BodySoundsTests.Street();
        var rig = new BodySoundsTests.Rig(world);
        var hands = new Vector3(0f, 1.25f, 0.3f);
        rig.Play(BodySoundsTests.WalkerId, Clap(new Vector3(10f, 0f, 0f), hands));
        var first = rig.WaitForStart("test:clap", new Vector3(0f, 1.7f, 0f), Quaternion.Identity);
        Assert.True(Vector3.Distance(first.Position, new Vector3(10f, 1.25f, 0.3f)) < 0.01f);

        BodySoundsTests.Move(world, new Vector3(10f + PhysicsConstants.WalkSpeed * 0.04f, 0f, 0f), Quaternion.Identity);
        rig.Step(new Vector3(0f, 1.7f, 0f), Quaternion.Identity, 0.04);
        var last = rig.LatestVoice(first.EntityId);
        var moved = new Vector3(10f + PhysicsConstants.WalkSpeed * 0.04f, 1.25f, 0.3f);
        Assert.True(Vector3.Distance(last.Position, moved) < 0.01f,
            $"walked, their clap is at {last.Position}, not the hands at {moved}");
    }

    private static TransientSound Clap(Vector3 feet, Vector3 hands) => new()
    {
        Character = SoundCharacter.Knock, LevelDb = Applause.SingleClapDb, SynthKey = "test:clap",
        DecaySeconds = 0.15f, Noisiness = 1f,
        Position = feet + hands,
        OnBody = true, BodyOffset = hands,
    };
}
