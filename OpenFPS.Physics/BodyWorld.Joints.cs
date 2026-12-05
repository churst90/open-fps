using System.Numerics;
using JoltPhysicsSharp;

namespace OpenFPS.Physics;

/// <summary>
/// Joints, torques and groups (docs/PHYSICS_BOUNDARY.md 18.16): what a body made of parts needs from the world. A joint is
/// a point both parts share, with limits on how far one may turn from the other from the pose it was made in; nothing else
/// about Jolt's constraints is exposed. A torque is for the next step only, like a force. Parts of one body are one group,
/// and the pairs that are joined do not collide with each other.
/// </summary>
public sealed partial class BodyWorld
{
    /// <summary>How far a joint may turn from its made pose, radians: x the twist about the bone, y and z the two swings
    /// across it. Each may be asymmetric (a knee bends one way only).</summary>
    public readonly record struct JointLimits(Vector3 Min, Vector3 Max);

    private readonly Dictionary<int, SixDOFConstraint> _joints = new();
    private int _nextJoint = 1;
    private uint _nextGroup = 1;

    /// <summary>A new group number, for the parts of one body.</summary>
    public uint NewGroup() => _nextGroup++;

    /// <summary>A table of which sub-groups of a group may not collide, for one body's parts. Made once per kind of body
    /// and shared; the world frees it.</summary>
    public GroupFilterTable NewGroupTable(int subGroups)
    {
        Check();
        var table = new GroupFilterTable((uint)subGroups);
        _tables.Add(table);
        return table;
    }

    private readonly List<GroupFilterTable> _tables = new();

    /// <summary>Puts a body in a group at a sub-group number under the table's filter.</summary>
    public void SetGroup(int bodyId, GroupFilterTable table, uint group, uint sub)
    {
        var e = Get(bodyId);
        var id = e.Body.ID;
        var g = new CollisionGroup(table, group, sub);
        _system.BodyInterface.SetCollisionGroup(id, in g);
    }

    /// <summary>The shape with its centre of mass moved by <paramref name="offset"/> from the shape's origin (a thigh's mass is
    /// nearer the hip than its middle). A body's position is the shape's origin, not its centre of mass.</summary>
    public int AddWithCentreOfMass(int shapeId, Vector3 offset)
    {
        Check();
        if (!_shapes.TryGetValue(shapeId, out var shape)) throw new KeyNotFoundException($"no shape {shapeId}");
        return Keep(new OffsetCenterOfMassShape(in offset, shape));
    }

    /// <summary>
    /// Joins two bodies at <paramref name="anchor"/> (world metres) as they stand now: no sliding, the turn of the child from
    /// the parent held inside <paramref name="limits"/> about <paramref name="twistAxis"/> and the two axes across it
    /// (<paramref name="swingAxis"/> and their cross product). Returns the joint's handle.
    /// </summary>
    public int AddJoint(int parent, int child, Vector3 anchor, Vector3 twistAxis, Vector3 swingAxis, JointLimits limits)
    {
        var a = Get(parent);
        var b = Get(child);
        var settings = new SixDOFConstraintSettings
        {
            Space = ConstraintSpace.WorldSpace,
            Position1 = anchor, Position2 = anchor,
            AxisX1 = twistAxis, AxisX2 = twistAxis, AxisY1 = swingAxis, AxisY2 = swingAxis,
            SwingType = SwingType.Pyramid,
        };
        settings.MakeFixedAxis(SixDOFConstraintAxis.TranslationX);
        settings.MakeFixedAxis(SixDOFConstraintAxis.TranslationY);
        settings.MakeFixedAxis(SixDOFConstraintAxis.TranslationZ);
        settings.SetLimitedAxis(SixDOFConstraintAxis.RotationX, limits.Min.X, limits.Max.X);
        settings.SetLimitedAxis(SixDOFConstraintAxis.RotationY, limits.Min.Y, limits.Max.Y);
        settings.SetLimitedAxis(SixDOFConstraintAxis.RotationZ, limits.Min.Z, limits.Max.Z);
        var constraint = (SixDOFConstraint)settings.CreateConstraint(in a.Body, in b.Body);
        _system.AddConstraint(constraint);
        int id = _nextJoint++;
        _joints[id] = constraint;
        return id;
    }

    public void RemoveJoint(int jointId)
    {
        Check();
        if (!_joints.Remove(jointId, out var j)) throw new KeyNotFoundException($"no joint {jointId}");
        _system.RemoveConstraint(j);
        j.Dispose();
    }

    public int JointCount => _joints.Count;

    /// <summary>Makes a body kinematic (the host moves it, <see cref="MoveKinematic"/>) or dynamic (the solver does). A body
    /// made dynamic keeps the mass it was made with, so any dynamic body can go either way.</summary>
    public void SetMotion(int bodyId, BodyMotion motion)
    {
        var e = Get(bodyId);
        if (e.Motion == motion) return;
        if (e.KeptMassKg <= 0f) throw new InvalidOperationException($"body {bodyId} was not made dynamic, so it cannot change");
        if (motion == BodyMotion.Static) throw new ArgumentException("a part is never made static", nameof(motion));
        var id = e.Body.ID;
        _system.BodyInterface.SetMotionType(id, motion == BodyMotion.Dynamic ? MotionType.Dynamic : MotionType.Kinematic, Activation.Activate);
        e.Motion = motion;
        e.MassKg = motion == BodyMotion.Dynamic ? e.KeptMassKg : 0f;
    }

    public BodyMotion MotionOf(int bodyId) => Get(bodyId).Motion;

    /// <summary>Turns a dynamic body with <paramref name="torque"/> (N m, the world's axes) for the next step.</summary>
    public void AddTorque(int bodyId, Vector3 torque)
    {
        var e = Get(bodyId);
        if (e.Motion != BodyMotion.Dynamic) throw new InvalidOperationException($"body {bodyId} is not dynamic");
        var id = e.Body.ID;
        _system.BodyInterface.AddTorque(id, in torque);
    }

    /// <summary>Strikes a dynamic body at once: <paramref name="impulse"/> in N s at <paramref name="point"/>, so off the centre
    /// of mass it turns the body too.</summary>
    public void AddImpulse(int bodyId, Vector3 impulse, Vector3 point)
    {
        var e = Get(bodyId);
        if (e.Motion != BodyMotion.Dynamic) throw new InvalidOperationException($"body {bodyId} is not dynamic");
        var id = e.Body.ID;
        _system.BodyInterface.AddImpulse(id, in impulse, in point);
    }

    private void DisposeJoints()
    {
        foreach (var j in _joints.Values) { _system.RemoveConstraint(j); j.Dispose(); }
        _joints.Clear();
        foreach (var t in _tables) t.Dispose();
        _tables.Clear();
    }
}
