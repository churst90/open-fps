using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Physics;
using OpenFPS.Sound;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The snapshot entries stage 14 made small: what the server moved is held as its motion over a frame the snapshots
/// share (<see cref="EntityTable.Move"/>, <see cref="EntityFrame"/>), and every reader must still read the whole
/// entry the old copy made, field for field. The run below builds the same world twice, once the new way and once
/// with a base rebuilt from every definition each step (the full copy the old build stored), and compares every
/// entity, the moving things, the audible, region and marker lists and the slides.
/// </summary>
public class SnapshotDeltaTests
{
    private const float Dt = PhysicsConstants.FixedDeltaTime;

    /// <summary>A table's motion entry reads as the whole entry it stands in for, and a whole entry still wins.</summary>
    [Fact]
    public void AMotionEntryReadsAsTheWholeEntryItReplaced()
    {
        var def = Def(7, EntityType.Item, new Vector3(1, 2, 3), moves: true);
        var shared = new Dictionary<int, EntitySnapshot> { [7] = new EntitySnapshot { Id = 7, Definition = def, Transform = def.Transform, Unplaced = true } };
        var wheels = new[] { new WheelState { LoadDaN = 10 } };
        var frame = new EntityFrame(new Transform { Scale = new Vector3(2, 3, 4), IsDirty = true }, unplaced: false,
                                    tyreDemand: 0.75f, signals: 0x21, lever: 0.5f, grounding: Grounding.Grounded, wheels);
        var at = new Vector3(10, 0.5f, -20);
        var rotation = Quaternion.CreateFromYawPitchRoll(0.3f, 0.1f, -0.2f);
        var velocity = new Vector3(2, 0, 7);

        var table = new EntityTable(shared, capacity: 4);
        table.Move(7, at, rotation, velocity, frame);
        table.Seal();

        Assert.Single(table);
        Assert.True(table.TryGetValue(7, out var got));
        Assert.Equal(7, got.Id);
        Assert.Same(def, got.Definition);
        Assert.Equal(at, got.Transform.Position);
        Assert.Equal(rotation, got.Transform.Rotation);
        Assert.Equal(new Vector3(2, 3, 4), got.Transform.Scale);
        Assert.True(got.Transform.IsDirty);
        Assert.Equal(velocity, got.Velocity);
        Assert.False(got.Unplaced);
        Assert.Equal(0.75f, got.TyreDemand);
        Assert.Equal((ushort)0x21, got.Signals);
        Assert.Equal(0.5f, got.Lever);
        Assert.Equal(Grounding.Grounded, got.Grounding);
        Assert.Same(wheels, got.Wheels);
        Assert.Null(got.Slide);
        Assert.Equal(Vector3.Zero, got.SlideOffset);

        // A slide (or a hand-built test world) writes the whole entry, and it is what a reader gets.
        var slid = got;
        slid.Slide = "contact:1";
        slid.SlideOffset = new Vector3(0.1f, 0, 0);
        table[7] = slid;
        Assert.Equal(slid, table[7]);
        Assert.Equal("contact:1", table[7].Slide);

        // Removing the id hides the base's and the motion's entry alike.
        Assert.True(table.Remove(7));
        Assert.False(table.ContainsKey(7));
        Assert.Empty(table);
    }

    /// <summary>The copies a base rebuilt from every definition holds, to the bit, for a run of snapshots: every
    /// entity and field, the moving list, the three id lists and the slides.</summary>
    [Fact]
    public void ARunOfSnapshotsReadsAsTheFullCopiesTheOldBuildHeld()
    {
        var oursClock = new SteppedAudioClock();
        var fullClock = new SteppedAudioClock();
        var ours = new ClientWorldState { Clock = oursClock };
        var full = new ClientWorldState { Clock = fullClock };
        // The same definition objects in both worlds, so an entity's Definition is the same reference to both.
        var definitions = new List<EntityDefinition>
        {
            Wall(900, new Vector3(0, 2, 40)), Room(901, new Vector3(20, 2, 20)), Marker(902, new Vector3(5, 1, 5)),
            Noise(903, new Vector3(7, 1, 121)), Mover(5, new Vector3(-8, 0, 20)),
        };
        for (int id = 1; id <= 4; id++) definitions.Add(Mover(id, new Vector3(id * 5f, 0, id * 3f)));
        for (int id = 11; id <= 12; id++) definitions.Add(Mover(id, new Vector3(id * 4f, 0, -id), wheels: true));
        var wall = definitions[0];
        var movedFour = Mover(4, new Vector3(25, 0.3f, 40));
        var movedFive = definitions[4];
        foreach (var world in new[] { ours, full })
        {
            world.Clear(new Vector3(200, 50, 200));
            foreach (var def in definitions)
                if (def != movedFive) world.RegisterDefinition(def);
            world.UpdateAtmosphere(new WorldStateUpdate
            {
                Temperature = 14f, Humidity = 0.7f, AirPressure = 1010f, WindVelocity = new Vector3(2, 0, 1),
                WindGustiness = 0.4f, PrecipitationIntensity = 0.5f, RainRateMmPerHour = 6f,
            });
        }

        // The reference's base is made fresh each step by registering a thing to both worlds: the full copies
        // then come from the same EntityOf the old build used for every entry over its base.
        var (o, f) = (ours, full);
        long tick = 0;
        for (int step = 0; step < 48; step++)
        {
            double now = step * Dt;
            oursClock.Now = now; fullClock.Now = now;

            // A state for every mover, changing as the server sends them, and wheels every so often.
            var states = new List<EntityState>();
            for (int id = 1; id <= 4; id++)
                states.Add(State(id, new Vector3(id * 5f + step * 0.2f, 0.1f, id * 3f - step * 0.1f),
                                 new Vector3(0.2f, 0, -0.1f),
                                 tyre: (byte)(id * 10 + step % 3), signals: (ushort)(step % 4), lever: (byte)(step % 7),
                                 grounding: step % 5 == 0 ? Grounding.Airborne : Grounding.Grounded));
            for (int id = 11; id <= 12; id++)
                states.Add(State(id, new Vector3(id * 4f + step * 0.3f, 0.2f, -id + step * 0.05f),
                                 new Vector3(0.3f, 0, 0.05f), tyre: (byte)(step % 40),
                                 signals: (ushort)(step % 2 == 0 ? 1 : 0), grounding: Grounding.Unknown,
                                 wheels: new[] { new WheelState { LoadDaN = (ushort)(500 + step), SlipRatio = 12 }, new WheelState { LoadDaN = 400 } }));
            var update = new ServerStateUpdate { Tick = ++tick, States = states };
            foreach (var world in new[] { o, f }) world.SyncState(update);

            foreach (var world in new[] { o, f }) world.UpdateInterpolation(Dt, localPlayerId: -1);

            // A slide now and then, said again so it stays held, and one that is not said and goes quiet.
            if (step % 6 is 1 or 2)
            {
                var slides = new ContactSlides();
                slides.Slides.Add(new ContactSlide { EntityId = 1 + step % 4, Key = $"contact:{step}", Slip = 0.4f + step * 0.01f });
                foreach (var world in new[] { o, f }) world.SetSlides(slides, Vector3.Zero);
            }

            // Definitions landing mid-run (a base rebuilt under the new entries), and one leaving.
            if (step == 10)
                foreach (var world in new[] { o, f }) world.RegisterDefinition(movedFive);
            if (step == 20)
            {
                var moved = State(4, new Vector3(25, 0.3f, 40), new Vector3(0, 0, 1));
                foreach (var world in new[] { o, f })
                {
                    world.RegisterDefinition(movedFour);
                    world.SyncState(new[] { moved });
                }
            }
            if (step == 30)
                foreach (var world in new[] { o, f }) world.RemoveEntities(new[] { 2 });

            // The reference reads the full copy: its base is rebuilt from every definition as the old build's own
            // entries were made, so its table holds no motion entries at all.
            if (step % 2 == 0) f.RegisterDefinition(wall);

            var mine = o.GetSnapshot();
            var want = f.GetSnapshot();
            Compare(want, mine, step);
        }
    }

    private static void Compare(WorldSnapshot want, WorldSnapshot got, int step)
    {
        Assert.Equal(want.Entities.Count, got.Entities.Count);
        Assert.Equal(want.Entities.Keys.ToList(), got.Entities.Keys.ToList());
        foreach (var (id, expected) in want.Entities)
        {
            Assert.True(got.Entities.TryGetValue(id, out var actual), $"step {step}: entity {id} missing");
            CompareEntity(expected, actual, step);
        }

        Assert.Equal(want.DynamicEntities.Count, got.DynamicEntities.Count);
        for (int i = 0; i < want.DynamicEntities.Count; i++)
            CompareEntity(want.DynamicEntities[i], got.DynamicEntities[i], step);

        Assert.Equal(want.AudioEntityIds, got.AudioEntityIds);
        Assert.Equal(want.RegionEntityIds, got.RegionEntityIds);
        Assert.Equal(want.MarkerEntityIds, got.MarkerEntityIds);
        Assert.Equal(want.PositionsSampledAt, got.PositionsSampledAt);
        Assert.Equal(want.Temperature, got.Temperature);
        Assert.Equal(want.Humidity, got.Humidity);
        Assert.Equal(want.AirPressure, got.AirPressure);
        Assert.Equal(want.WindVelocity, got.WindVelocity);
        Assert.Equal(want.WindGustiness, got.WindGustiness);
        Assert.Equal(want.PrecipitationIntensity, got.PrecipitationIntensity);
        Assert.Equal(want.RainRateMmPerHour, got.RainRateMmPerHour);
    }

    private static void CompareEntity(in EntitySnapshot want, in EntitySnapshot got, int step)
    {
        Assert.Equal(want.Id, got.Id);
        Assert.Same(want.Definition, got.Definition);
        Assert.True(SameBits(want.Transform.Position, got.Transform.Position), $"step {step}: entity {want.Id} position");
        Assert.True(SameBits(want.Transform.Rotation, got.Transform.Rotation), $"step {step}: entity {want.Id} rotation");
        Assert.True(SameBits(want.Transform.Scale, got.Transform.Scale), $"step {step}: entity {want.Id} scale");
        Assert.Equal(want.Transform.IsDirty, got.Transform.IsDirty);
        Assert.True(SameBits(want.Velocity, got.Velocity), $"step {step}: entity {want.Id} velocity");
        Assert.Equal(want.Unplaced, got.Unplaced);
        Assert.True(SameBits(want.TyreDemand, got.TyreDemand), $"step {step}: entity {want.Id} tyre demand");
        Assert.Equal(want.Signals, got.Signals);
        Assert.True(SameBits(want.Lever, got.Lever), $"step {step}: entity {want.Id} lever");
        Assert.Equal(want.Grounding, got.Grounding);
        Assert.Same(want.Wheels, got.Wheels);
        Assert.Equal(want.Slide, got.Slide);
        Assert.True(SameBits(want.SlideOffset, got.SlideOffset), $"step {step}: entity {want.Id} slide offset");
    }

    private static bool SameBits(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);
    private static bool SameBits(Vector3 a, Vector3 b) => SameBits(a.X, b.X) && SameBits(a.Y, b.Y) && SameBits(a.Z, b.Z);
    private static bool SameBits(Quaternion a, Quaternion b) => SameBits(a.X, b.X) && SameBits(a.Y, b.Y) && SameBits(a.Z, b.Z) && SameBits(a.W, b.W);

    private static EntityState State(int id, Vector3 at, Vector3 velocity, byte tyre = 0, ushort signals = 0, byte lever = 0,
                                     Grounding grounding = Grounding.Unknown, WheelState[]? wheels = null) => new()
    {
        EntityId = id,
        Transform = QuantizedTransform.FromTransform(new Transform
        {
            Position = at,
            Rotation = Quaternion.CreateFromYawPitchRoll(at.Z * 0.01f, at.X * 0.005f, 0f),
        }),
        LinearVelocity = velocity,
        TyreDemand = tyre,
        Signals = signals,
        Lever = lever,
        Grounding = grounding,
        Wheels = wheels,
    };

    private static EntityDefinition Def(int id, EntityType type, Vector3 at, bool moves = false) => new()
    {
        EntityId = id,
        Type = type,
        Moves = moves,
        Transform = new Transform { Position = at, Rotation = Quaternion.Identity, Scale = new Vector3(1, 1, 1) },
        Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.5f), IsSolid = false },
        Identity = new IdentityComponent { Name = $"{type} {id}" },
    };

    private static EntityDefinition Mover(int id, Vector3 at, bool wheels = false)
    {
        var def = Def(id, EntityType.NPC, at, moves: true);
        def.SoundEmitter = new SoundEmitterComponent { SoundId = wheels ? "engine:v8_muscle" : "bird:sparrow", IsSynth = true };
        return def;
    }

    private static EntityDefinition Wall(int id, Vector3 at)
    {
        var def = Def(id, EntityType.StaticObject, at);
        def.Transform.Scale = new Vector3(8, 4, 1);
        def.Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(8, 4, 1), IsSolid = true };
        return def;
    }

    private static EntityDefinition Room(int id, Vector3 at)
    {
        var def = Def(id, EntityType.StaticObject, at);
        def.Region = new RegionComponent { RoomSize = new Vector3(6, 3, 6), FriendlyName = "Room" };
        return def;
    }

    private static EntityDefinition Marker(int id, Vector3 at)
    {
        var def = Def(id, EntityType.StaticObject, at);
        def.Identity = new IdentityComponent { Name = "Stair marker", BeaconCategory = Beacons.Item };
        return def;
    }

    private static EntityDefinition Noise(int id, Vector3 at)
    {
        var def = Def(id, EntityType.StaticObject, at);
        def.SoundEmitter = new SoundEmitterComponent { SoundId = "foliage:park_tree", Mode = PlaybackMode.LoopOne };
        return def;
    }
}
