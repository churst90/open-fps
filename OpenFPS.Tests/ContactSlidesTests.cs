using System.Numerics;
using MemoryPack;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Models;
using OpenFPS.Sound;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// Slides on the wire and in the client (docs/PHYSICS_BOUNDARY.md 18.25): the message, the nearest slides heard
/// on their things as a contact voice at the slip the server sent, a slide no longer said heard at no slip a little
/// longer and then let go, and an empty message stopping them all.
/// </summary>
public class ContactSlidesTests
{
    private const string Key = "contact:0|Concrete|2|400000|400000|1000|0|3|0|0|0||0|Concrete|1000||0|Wood|1|2000|1000|10000|0|500|979|9807|2";

    [Fact]
    public void A_slide_crosses_the_wire_whole()
    {
        IMessage message = new ContactSlides { Slides = { new ContactSlide { EntityId = 7, Key = Key, Slip = 3.5f } } };
        var decoded = Assert.IsType<ContactSlides>(MemoryPackSerializer.Deserialize<IMessage>(MemoryPackSerializer.Serialize(message)));
        var slide = Assert.Single(decoded.Slides);
        Assert.Equal((7, Key, 3.5f), (slide.EntityId, slide.Key, slide.Slip));
        Assert.True(ModelKindTable.Is(Key, ModelSynth.Contact));
        Assert.True(LooseContacts.TryParseKey(Key, out _));
    }

    [Fact]
    public void The_nearest_slides_are_heard_on_their_things_at_the_slip_sent()
    {
        var clock = new SteppedAudioClock();
        var world = new ClientWorldState { Clock = clock };
        world.Clear(new Vector3(100, 20, 100));
        for (int id = 1; id <= 3; id++) world.RegisterDefinition(Thing(id, new Vector3(id * 10f, 0f, 0f)));

        world.SetSlides(new ContactSlides
        {
            Slides =
            {
                new ContactSlide { EntityId = 3, Key = Key, Slip = 1f },
                new ContactSlide { EntityId = 1, Key = Key, Slip = 2f },
                new ContactSlide { EntityId = 2, Key = Key, Slip = 3f },
            },
        }, listener: Vector3.Zero);
        var snap = world.GetSnapshot();
        Assert.Contains(1, snap.AudioEntityIds);
        Assert.Contains(2, snap.AudioEntityIds);
        Assert.DoesNotContain(3, snap.AudioEntityIds);
        Assert.Equal(Key, snap.Entities[1].Slide);
        Assert.Equal(2f, snap.Entities[1].Lever);
        Assert.Null(snap.Entities[3].Slide);

        var sources = new SnapshotSources();
        sources.Refill(snap);
        Assert.True(sources.TryGet(2, out var source));
        Assert.Equal(Key, source.Spec.SoundId);
        Assert.True(source.Spec.IsSynth && source.Spec.SynthRunning);
        Assert.Equal(3f, source.State.Lever);
        Assert.True(source.Spec.Range > 10f);
    }

    [Fact]
    public void A_slide_not_said_is_heard_at_no_slip_and_then_let_go()
    {
        var clock = new SteppedAudioClock();
        var world = new ClientWorldState { Clock = clock };
        world.Clear(new Vector3(100, 20, 100));
        world.RegisterDefinition(Thing(1, new Vector3(5f, 0f, 0f)));
        world.SetSlides(new ContactSlides { Slides = { new ContactSlide { EntityId = 1, Key = Key, Slip = 2f } } }, Vector3.Zero);

        clock.Now = ContactSlides.HeldSeconds + 0.01;
        var lingering = Fresh(world);
        Assert.Contains(1, lingering.AudioEntityIds);
        Assert.Equal(0f, lingering.Entities[1].Lever);

        clock.Now = ContactSlides.HeldSeconds + ClientWorldState.SlideLingerSeconds + 0.01;
        var gone = Fresh(world);
        Assert.DoesNotContain(1, gone.AudioEntityIds);
        Assert.Null(gone.Entities[1].Slide);
    }

    [Fact]
    public void An_empty_message_stops_every_slide()
    {
        var clock = new SteppedAudioClock();
        var world = new ClientWorldState { Clock = clock };
        world.Clear(new Vector3(100, 20, 100));
        world.RegisterDefinition(Thing(1, new Vector3(5f, 0f, 0f)));
        world.SetSlides(new ContactSlides { Slides = { new ContactSlide { EntityId = 1, Key = Key, Slip = 2f } } }, Vector3.Zero);
        clock.Now = 0.05;
        world.SetSlides(new ContactSlides(), Vector3.Zero);
        Assert.Equal(0f, world.GetSnapshot().Entities[1].Lever);
        clock.Now = 0.05 + ClientWorldState.SlideLingerSeconds + 0.01;
        Assert.DoesNotContain(1, Fresh(world).AudioEntityIds);
    }

    [Fact]
    public void A_slides_voice_plays_its_slide_and_falls_quiet_when_the_slip_stops()
    {
        // The voice the client builds from the key: finite, under full scale with the shared headroom given back, heard
        // while the slip is sent and quieter once it falls to nothing (the hand stopped, the thing's last skid ringing out).
        const int rate = 48000;
        var voice = OpenFPS.Audio.Fmod.ContactVoiceState.Begin(Key, rate);
        Assert.NotNull(voice);
        var block = new float[rate / 2];
        voice!.Render(block);
        voice.Render(block);
        float sliding = Rms(block), peak = block.Max(MathF.Abs);
        voice.TargetSlip = 0f;
        voice.Render(block);
        voice.Render(block);
        float stopped = Rms(block);
        Assert.All(block, x => Assert.True(float.IsFinite(x)));
        Assert.InRange(peak, 1e-5f, 1f);
        Assert.True(sliding > 1e-5f, $"the slide is silent: rms {sliding}");
        Assert.True(stopped < sliding * 0.5f, $"a second after the slip stopped it is still at {stopped / sliding:F2} of the slide");
    }

    private static float Rms(float[] x) => MathF.Sqrt(x.Sum(v => v * v) / x.Length);

    /// <summary>A snapshot built now: the clock moving is not a change the cache sees, a state arriving is.</summary>
    private static WorldSnapshot Fresh(ClientWorldState world)
    {
        world.SyncState(Array.Empty<EntityState>());
        return world.GetSnapshot();
    }

    private static EntityDefinition Thing(int id, Vector3 at) => new()
    {
        EntityId = id,
        Type = EntityType.Item,
        Transform = new Transform { Position = at, Rotation = Quaternion.Identity },
        Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.1f, 0.02f, 0.6f), IsSolid = false },
    };
}
