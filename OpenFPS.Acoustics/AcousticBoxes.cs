using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Acoustics;

/// <summary>
/// An axis-box collider in world space (size = full extents) with an acoustic material name, and how it
/// is built (solid, or two leaves over a cavity: <see cref="WallBuild"/>). <paramref name="EntityId"/>
/// is the entity it was taken from, 0 for one made by hand. <paramref name="Hung"/>: a door leaf, which
/// hangs in its frame and is never a layer of the wall round it (LayeredFaces). <paramref name="Rests"/>: the
/// local axes it rests on another solid along, bit k for axis k (<see cref="Resting"/>), 0 for most.
/// </summary>
public readonly record struct AcousticBox(Vector3 Center, Vector3 Size, Quaternion Rotation, string Material,
                                          WallBuild Build = default, int EntityId = 0,
                                          ShapeSpec? Form = null, bool Hung = false, int Rests = 0);

/// <summary>
/// The world's solid box colliders as geometry, one <see cref="AcousticBox"/> each: what the opening graph,
/// the reflection search and the client's simulator scene are built from. Plain geometry, so it lives with
/// the acoustics and the server can ask it without the mixer or a native library.
/// </summary>
public static class AcousticBoxes
{

    /// <summary>
    /// The solid box colliders of a world as scene geometry, one <see cref="AcousticBox"/> each where it stands
    /// with its material; non-box solids are skipped. The one definition of what counts as audio geometry,
    /// for the worker, the opening graph and the lab. A sound source is not occluding geometry, and nor is
    /// anything that moves: the scene is built once, and a car's panels would stay in the bay after it drove
    /// away.
    /// </summary>
    public static List<AcousticBox> FromWorld(IAcousticWorld world)
    {
        var boxes = new List<AcousticBox>();
        if (world == null) return boxes;
        var all = new List<AcousticBody>(world.BodyCount);
        world.AllBodies(all);
        foreach (var body in all)
        {
            if (!body.Solid || body.Shape != ColliderShape.Box) continue;
            // A sound source is not occluding geometry: its own collider sits at its emission point and
            // occludes itself (a solid beacon went permanently silent). They are small next to walls.
            if (!string.IsNullOrEmpty(body.SoundId)) continue;
            if (body.Moves) continue;
            var size = body.Size;
            if (size.X <= 0 || size.Y <= 0 || size.Z <= 0) continue;
            boxes.Add(new AcousticBox(body.Position, size, body.Rotation, body.Material, body.Build, body.Id, body.Form, body.DoorLeaf));
        }
        // In id order, not the order the world listed them in (a ConcurrentDictionary's, which follows the
        // processor count): a box's place in the list is its surfaces' ids (EarlyReflections.SurfaceId),
        // and so which wall each reflection voice is and which of two equal walls is kept.
        boxes.Sort(static (a, b) => a.EntityId.CompareTo(b.EntityId));
        return WithResting(boxes, world.TerrainSolids());
    }

    /// <summary>The boxes with <see cref="AcousticBox.Rests"/> filled in, worked out once for the scene: which
    /// of the posts among them lie on another solid or on <paramref name="terrains"/>, the ground that is no box.</summary>
    public static List<AcousticBox> WithResting(List<AcousticBox> boxes, IReadOnlyList<SolidSpec>? terrains = null)
    {
        var bodies = new Resting.Body[boxes.Count];
        for (int i = 0; i < bodies.Length; i++)
        {
            var b = boxes[i];
            bodies[i] = new Resting.Body(b.Center, b.Size, b.Rotation, b.Form == null && !b.Hung && Resting.IsCandidate(b.Material, b.Size));
        }
        var axes = Resting.Axes(bodies, Resting.GroundOf(terrains));
        for (int i = 0; i < axes.Length; i++)
            if (axes[i] != 0) boxes[i] = boxes[i] with { Rests = axes[i] };
        return boxes;
    }
}
