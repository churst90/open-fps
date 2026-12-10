using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Physics;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A hand reaches a thing only with nothing solid between (<see cref="HandReach"/>): a ground-floor flat's hob was
/// named and lit from the pavement through the outer wall (Cody, 2026-12-10). Hand-built sheets; the body stands
/// at the origin.
/// </summary>
public class HandReachTests
{
    private sealed class OnlyTriangles : IPhysicsWorld
    {
        public TriangleWorld? Built { get; init; }
        public TriangleWorld? Triangles => Built;
        public IReadOnlySet<int>? Stale => null;
        public void Near(Vector3 at, float reach, List<PhysicsBody> into) => into.Clear();
        public void Everything(List<PhysicsBody> into) => into.Clear();
        public void Boxes(Vector3 at, float radius, List<PhysicsBody> into) => into.Clear();
    }

    private static readonly Surface Brick = new("Brick", new Construction(Vector3.One, new WallBuild(0f, 0f, 0)),
        GeometryLayers.Physical | GeometryLayers.Acoustics, SurfaceFlags.None, 0f);

    private static SolidSpec Sheet(int owner, Vector3 at, Vector3[] corners)
    {
        var idx = new int[corners.Length];
        for (int i = 0; i < idx.Length; i++) idx[i] = i;
        var mesh = new MeshAsset(corners, idx, new byte[corners.Length / 3], closed: false, convex: false);
        return new SolidSpec(owner, at, Quaternion.Identity, Vector3.One, Brick, mesh);
    }

    /// <summary>A wall across the way, 10 m wide and 3 m tall, at <paramref name="z"/>.</summary>
    private static SolidSpec Wall(int owner, float z) => Sheet(owner, new Vector3(0, 0, z), new Vector3[]
    {
        new(-5, 0, 0), new(-5, 3, 0), new(5, 0, 0),
        new(5, 0, 0), new(-5, 3, 0), new(5, 3, 0),
    });

    /// <summary>A worktop, a level sheet 2 m square, at <paramref name="height"/>.</summary>
    private static SolidSpec Worktop(int owner, float height) => Sheet(owner, new Vector3(0, height, 0), new Vector3[]
    {
        new(-1, 0, -1), new(-1, 0, 1), new(1, 0, -1),
        new(1, 0, -1), new(-1, 0, 1), new(1, 0, 1),
    });

    private static OnlyTriangles WorldOf(params SolidSpec[] solids)
        => new() { Built = new TriangleWorldBuilder(250f).Build(solids, Array.Empty<SolidSpec>()) };

    private const int Body = 1, Hob = 50;

    [Fact]
    public void AWallBetweenStopsTheHand()
    {
        // The flat's hob 1 m off, 0.3 m inside the outer wall: from the pavement the wall is between.
        var hob = new Vector3(0f, 0.9f, 1f);
        Assert.False(HandReach.Clear(WorldOf(Wall(9, 0.7f)), Body, Vector3.Zero, Hob, hob, 0.05f));
        Assert.True(HandReach.Clear(WorldOf(), Body, Vector3.Zero, Hob, hob, 0.05f));
    }

    [Fact]
    public void AHobSetInAWorktopIsReachedFromAbove()
    {
        // Its middle is under the worktop's face; its top is not.
        var hob = new Vector3(0f, 0.89f, 0.6f);
        Assert.True(HandReach.Clear(WorldOf(Worktop(9, 0.9f)), Body, Vector3.Zero, Hob, hob, 0.05f));
    }

    [Fact]
    public void TheThingItselfAndYourOwnBodyNeverStopIt()
    {
        // A door is a sheet of its own: the hand reaching it is not stopped by it.
        var door = new Vector3(0f, 1.05f, 1f);
        Assert.True(HandReach.Clear(WorldOf(Wall(Hob, 1f)), Body, Vector3.Zero, Hob, door, 2.1f));
        Assert.True(HandReach.Clear(WorldOf(Wall(Body, 0.5f)), Body, Vector3.Zero, Hob, door, 2.1f));
    }
}

/// <summary>
/// Every gas hob in the city, from just outside the wall nearest it and from its own kitchen floor: the pavement
/// no longer reaches it, the cook still does.
/// </summary>
[Collection("EdgeWarnings")]
public class HandReachCityTests : IClassFixture<EdgeWarningsTests.City>
{
    private readonly EdgeWarningsTests.City _city;
    private readonly ITestOutputHelper _o;
    private const int Body = 4242;

    public HandReachCityTests(EdgeWarningsTests.City city, ITestOutputHelper o)
    {
        _city = city;
        _o = o;
    }

    [Fact]
    public void NoHobIsReachedThroughItsWallAndEveryOneFromItsKitchen()
    {
        var snap = _city.Snapshot;
        var view = SnapshotPhysicsView.Of(snap);
        var filter = new BodyFilter(view, Body);
        int hobs = 0, walled = 0;
        foreach (var e in snap.Entities.Values)
        {
            if (e.Definition.Identity.Name != "Gas hob") continue;
            hobs++;
            var at = e.Transform.Position;
            float height = e.Definition.Collider.Size.Y;
            float floor = GroundAhead.At(snap, at + new Vector3(0f, 0.5f, 0f), 2f, Body).Height;
            // The wall it stands against: the nearest of the four ways, within an arm.
            Vector3 outward = default;
            float nearest = 1f;
            foreach (var way in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
                if (snap.Geometry!.Closest(at + new Vector3(0f, 0.3f, 0f), way, nearest, GeometryLayers.Movement, RayFaces.Both, ref filter, out var hit))
                { nearest = hit.T; outward = way; }
            Assert.True(nearest < 1f, $"hob {e.Id} at {at} stands against no wall");
            walled++;
            var kitchen = new Vector3(at.X, floor, at.Z) - outward * 0.7f;
            var outside = new Vector3(at.X, floor, at.Z) + outward * (nearest + 0.6f);
            Assert.True(HandReach.Clear(view, Body, kitchen, e.Id, at, height), $"hob {e.Id} at {at} not reached from {kitchen}");
            Assert.False(HandReach.Clear(view, Body, outside, e.Id, at, height), $"hob {e.Id} at {at} reached through its wall from {outside}");
            if (hobs == 1) _o.WriteLine($"hob {at}, kitchen {kitchen}, outside {outside}");
        }
        _o.WriteLine($"{hobs} hobs, {walled} against a wall");
        Assert.True(hobs > 0);
    }
}
