using System.Numerics;
using OpenFPS.Geometry;
using OpenFPS.Physics;

namespace OpenFPS.Common;

/// <summary>
/// Where the audio camera may be (docs/OPEN_WORLD.md 7.1): within <see cref="Reach"/> of the body's eyes,
/// out of every solid, in a place the eyes can see through open air or glass. The client moves the camera by
/// these rules and the server holds what the client sends to the same ones, so one class answers both.
/// It reads the triangle world only (<see cref="IPhysicsWorld.Triangles"/>): walls, doors, fences and glass are
/// in it; a car or a passer-by is a box the camera passes through, as a hand does.
/// </summary>
public static class CameraRules
{
    /// <summary>How far from the eyes, straight, the camera may be: Cody's 30 m.</summary>
    public const float Reach = 30f;

    /// <summary>The camera's own size: a ball this wide stops at a wall rather than in it.</summary>
    public const float Radius = 0.2f;

    /// <summary>The room the server gives a camera the client placed a tick or two ago, in metres.</summary>
    public const float ServerSlack = 0.6f;

    /// <summary>A tap on W, A, S, D or an arrow moves the camera this far; holding glides.</summary>
    public const float TapMetres = 1f;

    /// <summary>Whether the camera may be at <paramref name="at"/> with the body's eyes at <paramref name="eye"/>.</summary>
    public static bool Allows(IPhysicsWorld world, int bodyId, Vector3 eye, Vector3 at, float slack = 0f)
    {
        if (!Finite(at) || !Finite(eye)) return false;
        float distance = Vector3.Distance(eye, at);
        if (distance > Reach + slack) return false;
        var triangles = world.Triangles;
        if (triangles == null) return true;
        var filter = new BodyFilter(world, bodyId);
        var inside = new List<SolidRef>(4);
        triangles.Containing(at, GeometryLayers.Movement, ref filter, inside);
        if (inside.Count > 0) return false;
        return Sees(triangles, filter, eye, at);
    }

    /// <summary>Whether a look from the eyes reaches the point: glass is seen through (it is not in the sight
    /// layer), a wall or a closed door is not.</summary>
    private static bool Sees(TriangleWorld triangles, BodyFilter body, Vector3 eye, Vector3 at)
    {
        Vector3 d = at - eye;
        float length = d.Length();
        if (length < 0.05f) return true;
        var filter = new ThroughGlass { Body = body };
        return !triangles.Any(eye, d / length, length - 0.02f, GeometryLayers.Sight, RayFaces.Both, ref filter);
    }

    /// <summary>The body's own filter, and a pane of glass is not counted: it is seen through.</summary>
    private struct ThroughGlass : IGeometryFilter
    {
        public BodyFilter Body;
        public readonly bool Accept(int owner, in Surface surface) => !surface.Is(SurfaceFlags.Glass) && Body.Accept(owner, surface);
    }

    /// <summary>
    /// Where the camera ends up when moved by <paramref name="delta"/> from <paramref name="from"/>: stopped at
    /// the first solid (glass and fences stop it: they are in the movement layer), held inside the reach, and
    /// kept where the eyes can see. It never ends anywhere <see cref="Allows"/> would refuse.
    /// </summary>
    public static Vector3 Move(IPhysicsWorld world, int bodyId, Vector3 eye, Vector3 from, Vector3 delta)
    {
        if (!Finite(delta) || delta.LengthSquared() < 1e-10f) return from;
        Vector3 target = from + delta;
        Vector3 off = target - eye;
        if (off.Length() > Reach) target = eye + Vector3.Normalize(off) * Reach;
        Vector3 step = target - from;
        var triangles = world.Triangles;
        if (triangles != null && step.LengthSquared() > 1e-10f)
        {
            var filter = new BodyFilter(world, bodyId);
            if (triangles.Sweep(SweptShape.Sphere(from, Radius), step, GeometryLayers.Movement, ref filter, out var hit))
                target = from + step * MathF.Max(0f, hit.Fraction);
        }
        return Allows(world, bodyId, eye, target) ? target : from;
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
