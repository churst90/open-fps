using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Sound;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// What a snapshot shares and what it keeps: its moving things read as the copy of them it used to hold (a slide put
/// on one afterwards not among them), its id lists are the shared ones until a slide adds to the audible, and a
/// thing's transform and velocity are written in place whole to readers on other threads.
/// </summary>
public class SnapshotSharingTests
{
    private const string Key = "contact:0|Concrete|2|400000|400000|1000|0|3|0|0|0||0|Concrete|1000||0|Wood|1|2000|1000|10000|0|500|979|9807|2";

    [Fact]
    public void Moving_things_read_as_the_table_held_them_and_a_slide_is_not_among_them()
    {
        var world = new ClientWorldState { Clock = new SteppedAudioClock() };
        world.Clear(new Vector3(100, 20, 100));
        for (int id = 1; id <= 3; id++) world.RegisterDefinition(Thing(id, new Vector3(id * 10f, 0f, 0f)));
        world.SyncState(new[] { State(2, new Vector3(5, 0, 0), new Vector3(1, 2, 3)) });

        var plain = world.GetSnapshot();
        Assert.Equal(3, plain.DynamicEntities.Count);
        for (int i = 0; i < plain.DynamicEntities.Count; i++)
        {
            var e = plain.DynamicEntities[i];
            Assert.Equal(plain.Entities[e.Id].Transform.Position, e.Transform.Position);
            Assert.Equal(plain.Entities[e.Id].Velocity, e.Velocity);
        }
        Assert.Equal(new Vector3(1, 2, 3), plain.DynamicEntities.First(e => e.Id == 2).Velocity);
        Assert.Same(plain.RegionEntityIds, world.GetSnapshot().RegionEntityIds);

        world.SetSlides(new ContactSlides { Slides = { new ContactSlide { EntityId = 1, Key = Key, Slip = 2f } } }, Vector3.Zero);
        var slid = world.GetSnapshot();
        Assert.Equal(Key, slid.Entities[1].Slide);
        Assert.All(slid.DynamicEntities, e => Assert.Null(e.Slide));
        Assert.Contains(1, slid.AudioEntityIds);
        Assert.DoesNotContain(1, plain.AudioEntityIds);
    }

    [Fact]
    public void A_reader_on_another_thread_never_sees_half_of_a_placement()
    {
        var world = new ClientWorldState { Clock = new SteppedAudioClock() };
        world.Clear(new Vector3(100, 20, 100));
        world.RegisterDefinition(Thing(1, Vector3.Zero));
        world.SyncState(new[] { State(1, Vector3.Zero, Vector3.Zero) });

        // Every write puts one number in all of position, velocity and the rotation's x, so any mix is torn.
        using var stop = new CancellationTokenSource();
        var writer = new Thread(() =>
        {
            for (int i = 1; !stop.IsCancellationRequested; i++)
                world.SyncState(new[] { State(1, new Vector3(i % 100), new Vector3(i % 100)) });
        });
        writer.Start();
        int torn = 0;
        for (int i = 0; i < 200000; i++)
        {
            world.TryGetInterpolatedMotion(1, out var t, out var v);
            if (t.Position.X != t.Position.Y || t.Position.X != t.Position.Z || t.Position.X != v.X || v.X != v.Y || v.X != v.Z) torn++;
        }
        stop.Cancel();
        writer.Join();
        Assert.Equal(0, torn);
    }

    private static EntityState State(int id, Vector3 at, Vector3 velocity)
        => new() { EntityId = id, Transform = QuantizedTransform.FromTransform(new Transform { Position = at, Rotation = Quaternion.Identity }), LinearVelocity = velocity };

    private static EntityDefinition Thing(int id, Vector3 at) => new()
    {
        EntityId = id,
        Type = EntityType.Item,
        Transform = new Transform { Position = at, Rotation = Quaternion.Identity },
        Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.1f, 0.02f, 0.6f), IsSolid = false },
    };
}
