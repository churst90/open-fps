using System.Numerics;
using JoltPhysicsSharp;

namespace OpenFPS.Physics;

/// <summary>Where a ray met a body: the body's handle, how far along the ray (0 at its start, 1 at its end), the point,
/// the face's outward normal and the body's material.</summary>
public readonly record struct RayHit(int Body, float Fraction, Vector3 Point, Vector3 Normal, string Material);

/// <summary>
/// Forces and rays (docs/CONTACT_IN_TIME.md section 15): what a thing that stands on wheels needs from the world. A
/// force pushes a body for the next step only, as the solver clears forces after each, so a host that pushes adds its
/// forces before every step. A ray finds what is under a wheel among the same bodies everything else meets.
/// </summary>
public sealed partial class BodyWorld
{
    /// <summary>Passes every body but one: a thing's own rays must not find the thing.</summary>
    private sealed class AllBut : JoltPhysicsSharp.BodyFilter
    {
        public uint Skip = uint.MaxValue;
        protected override bool ShouldCollide(BodyID bodyID) => bodyID.ID != Skip;
        protected override bool ShouldCollideLocked(Body body) => body.ID.ID != Skip;
    }

    private AllBut? _allBut;

    /// <summary>Pushes a dynamic body with <paramref name="force"/> (newtons, the world's axes) at
    /// <paramref name="point"/> for the next step; off its centre of mass it also turns it.</summary>
    public void AddForce(int bodyId, Vector3 force, Vector3 point)
    {
        var e = Get(bodyId);
        if (e.Motion != BodyMotion.Dynamic) throw new InvalidOperationException($"body {bodyId} is not dynamic");
        var id = e.Body.ID;
        _system.BodyInterface.AddForce(id, force, point);
    }

    /// <summary>How fast a point fixed to the body moves, m/s: its velocity and its turning about its centre of mass.
    /// A static body's points stand still. Worked here: the binding's GetPointVelocity answered 4.2 m/s along x for a
    /// point 1 m along x of a body turning at about 0.4 rad/s about z.</summary>
    public Vector3 PointVelocity(int bodyId, Vector3 point)
    {
        var e = Get(bodyId);
        if (e.Motion == BodyMotion.Static) return Vector3.Zero;
        var id = e.Body.ID;
        var bi = _system.BodyInterface;
        return bi.GetLinearVelocity(id) + Vector3.Cross(bi.GetAngularVelocity(id), point - bi.GetCenterOfMassPosition(id));
    }

    /// <summary>Where the body's centre of mass is, metres.</summary>
    public Vector3 CentreOfMass(int bodyId)
    {
        var id = Get(bodyId).Body.ID;
        return _system.BodyInterface.GetCenterOfMassPosition(id);
    }

    /// <summary>The inverse of the body's inertia about its centre of mass, in the world's axes as it stands now: zero
    /// for a body force cannot turn.</summary>
    public Matrix4x4 InverseInertia(int bodyId)
    {
        var e = Get(bodyId);
        if (e.Motion != BodyMotion.Dynamic) return default;
        var id = e.Body.ID;
        return _system.BodyInterface.GetInverseInertia(id);
    }

    /// <summary>The first body a ray from <paramref name="from"/> along <paramref name="along"/> (its whole length,
    /// metres) meets, passing through <paramref name="skip"/>, or false.</summary>
    public bool CastRay(Vector3 from, Vector3 along, int skip, out RayHit hit)
    {
        Check();
        _allBut ??= new AllBut();
        _allBut.Skip = _bodies.TryGetValue(skip, out var own) ? own.Body.ID.ID : uint.MaxValue;
        var ray = new Ray(from, along);
        if (!_system.NarrowPhaseQuery.CastRay(ray, out RayCastResult result, null, null, _allBut)
            || !_byJolt.TryGetValue(result.BodyID.ID, out var met))
        {
            hit = default;
            return false;
        }
        var point = from + along * result.Fraction;
        var normal = met.Entry.Body.GetWorldSpaceSurfaceNormal(new SubShapeID(result.subShapeID2), point);
        hit = new RayHit(met.Id, result.Fraction, point, normal, met.Entry.Material);
        return true;
    }
}
