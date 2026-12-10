using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Physics;

namespace OpenFPS.Common;

/// <summary>
/// Whether a hand reaches a thing: nothing solid between the shoulder and the top of it. Distance alone reached
/// through walls: a ground-floor flat's gas hob, 0.3 m inside the outer wall, was named from the pavement and lit
/// from it (Cody, 2026-12-10). The client asks before naming a thing near you and the server before the interact
/// key works one, so one class answers both, as <see cref="CameraRules"/> does. It reads the triangle world only:
/// walls, doors, fences and glass stop a hand; a car or a passer-by is a box it passes, as the camera does.
/// </summary>
public static class HandReach
{
    /// <summary>Where a reach starts, above the feet, metres: the shoulder of a 1.8 m body, where a bump's
    /// hand meets a wall (WallBumps.TouchPoint).</summary>
    public const float ShoulderHeight = 1.4f;

    /// <summary>How far over the thing's top the second aim goes, metres: a hob set into a worktop or a basin into a
    /// counter is reached from above, not through the top it sits in.</summary>
    public const float OverTop = 0.02f;

    /// <summary>
    /// Whether the body <paramref name="bodyId"/> standing at <paramref name="feet"/> reaches the thing
    /// <paramref name="thingId"/>, whose box is centred at <paramref name="centre"/> and
    /// <paramref name="height"/> tall. Distance is the caller's: this says only that nothing stands between.
    /// The hand tries the middle, then the top: a door's top is under its lintel, a hob's middle is in the worktop.
    /// </summary>
    public static bool Clear(IPhysicsWorld world, int bodyId, Vector3 feet, int thingId, Vector3 centre, float height)
    {
        var triangles = world.Triangles;
        if (triangles == null) return true;
        Vector3 from = feet + new Vector3(0f, ShoulderHeight, 0f);
        var filter = new BodyFilter(world, bodyId, new[] { thingId });
        return Open(triangles, from, centre, ref filter)
            || Open(triangles, from, centre + new Vector3(0f, MathF.Abs(height) * 0.5f + OverTop, 0f), ref filter);
    }

    private static bool Open(TriangleWorld triangles, Vector3 from, Vector3 to, ref BodyFilter filter)
    {
        Vector3 d = to - from;
        float length = d.Length();
        if (!float.IsFinite(length)) return false;
        if (length < 0.05f) return true;
        return !triangles.Any(from, d / length, length, GeometryLayers.Movement, RayFaces.Both, ref filter);
    }

    /// <summary>The server's question: whether <paramref name="body"/> standing at <paramref name="feet"/> reaches the
    /// entity <paramref name="thing"/>, by its place and its collider's height. Null <paramref name="view"/> asks
    /// nothing of the walls: a world built without a grid, as a test's.</summary>
    public static bool Clear(IPhysicsWorld? view, int body, Vector3 feet, World world, Entity thing)
    {
        if (view == null || !world.IsAlive(thing) || !world.Has<Transform>(thing)) return view == null;
        float height = world.Has<ColliderComponent>(thing) ? world.Get<ColliderComponent>(thing).Size.Y : 0f;
        return Clear(view, body, feet, thing.Id, world.Get<Transform>(thing).Position, height);
    }
}
