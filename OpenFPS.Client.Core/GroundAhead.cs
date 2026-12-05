using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Physics;
using static OpenFPS.Physics.BodyConstants;

namespace OpenFPS.Client.Core;

/// <summary>
/// The ground under a point, for the client's own questions: the highest floor of the same collision
/// geometry the movement walks, no higher than a caller's limit. The edge warning asks it along the way
/// ahead; the audio camera's ground readout will ask it below the camera. It runs on the game thread and
/// allocates nothing.
/// </summary>
public static class GroundAhead
{
    // The query runs on the game thread and in tests; a thread's own list keeps it allocation-free.
    [ThreadStatic] private static List<PhysicsBody>? _boxes;
    private static List<PhysicsBody> Boxes => _boxes ??= new List<PhysicsBody>(16);

    /// <summary>The floor under a point and what it is. <see cref="Found"/> is false where there is none
    /// within the probe's reach (the triangle world looks 40 km down).</summary>
    public readonly record struct Spot(float Height, string Material)
    {
        public bool Found => Height > -900f;

        /// <summary>Open water standing as the ground: its own words when an edge falls to it.</summary>
        public bool Water => Found && AcousticRegistry.IsLiquid(Material);
    }

    /// <summary>
    /// The floor under <paramref name="point"/> whose top is no higher than <paramref name="top"/>: the
    /// triangle world's ground faces and the top of every solid box near it (a body on a parked car
    /// stands on its roof), the higher of the two. <paramref name="ownEntityId"/> is the body's own, never
    /// counted. The solid boxes are asked through the same snapshot view the movement uses, each by its
    /// definition, so a moving thing is where this snapshot says. <paramref name="footprint"/> reads the
    /// highest floor under the body's five probe points, as the movement stands; false reads the single
    /// point under <paramref name="point"/>, for following a path cheaply.
    /// </summary>
    public static Spot At(WorldSnapshot snapshot, Vector3 point, float top, int ownEntityId, bool footprint = true)
    {
        var view = SnapshotPhysicsView.Of(snapshot);
        var filter = new BodyFilter(view, ownEntityId);
        float best = -1000f;
        string material = "Generic";

        if (view.Triangles is { InstanceCount: > 0 } geo)
        {
            if (footprint)
            {
                float step = MathF.Max(0f, top - point.Y);
                float y = geo.Ground(point, PlayerRadius, step, GeometryLayers.Ground, ref filter, out var solid, out _);
                if (y > best)
                {
                    best = y;
                    var raw = geo.SurfaceOf(solid).Material;
                    if (!string.IsNullOrEmpty(raw)) material = raw;
                }
            }
            else
            {
                float y = geo.FloorAt(point.X, point.Z, top, GeometryLayers.Ground, ref filter, out var hit);
                if (y > best)
                {
                    best = y;
                    var raw = geo.SurfaceOf(hit).Material;
                    if (!string.IsNullOrEmpty(raw)) material = raw;
                }
            }
        }

        var boxes = Boxes;
        view.Near(point, PlayerRadius, boxes);
        // BoxFloor asks no higher than its pos.Y + a step, so hand it a pos a step under the limit.
        var under = new Vector3(point.X, top - StepHeight, point.Z);
        float boxesTop = Footing.BoxFloor(boxes, under, filter, out string boxMaterial);
        if (boxesTop > best) { best = boxesTop; material = boxMaterial; }
        // Nothing near (a stale grid, a body far out on a vehicle): every solid is asked, as the ground
        // probe does (Footing.GroundOn).
        if (best < -900f)
        {
            view.Everything(boxes);
            boxesTop = Footing.BoxFloor(boxes, under, filter, out boxMaterial);
            if (boxesTop > best) { best = boxesTop; material = boxMaterial; }
        }
        return new Spot(best, material);
    }

    /// <summary>
    /// Whether something a body cannot step over stands in the way: a wall, a parapet, a closed door or a
    /// fence, met by three rays just over a step's height on the body's own line and at its two sides.
    /// Only the movement layer is asked, so a floor under the rays is not in the way. Used to keep a
    /// parapet from being heard as a cliff.
    /// </summary>
    public static bool Blocked(WorldSnapshot snapshot, Vector3 feet, Vector3 direction, float distance, int ownEntityId)
    {
        var view = SnapshotPhysicsView.Of(snapshot);
        if (view.Triangles is not { InstanceCount: > 0 } geo) return false;
        var d = new Vector3(direction.X, 0f, direction.Z);
        if (d.LengthSquared() < 1e-8f) return false;
        d = Vector3.Normalize(d);
        var filter = new BodyFilter(view, ownEntityId);
        var origin = feet + new Vector3(0f, StepHeight + 0.05f, 0f);
        var side = new Vector3(-d.Z, 0f, d.X) * (PlayerRadius * 0.8f);
        return geo.Any(origin, d, distance, GeometryLayers.Movement, RayFaces.Front, ref filter)
            || geo.Any(origin + side, d, distance, GeometryLayers.Movement, RayFaces.Front, ref filter)
            || geo.Any(origin - side, d, distance, GeometryLayers.Movement, RayFaces.Front, ref filter);
    }
}
