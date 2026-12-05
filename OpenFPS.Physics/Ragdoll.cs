using System.Numerics;
using JoltPhysicsSharp;

namespace OpenFPS.Physics;

/// <summary>What a person's parts are doing (docs/PHYSICS_BOUNDARY.md 18.16).</summary>
public enum RagdollMode : byte
{
    /// <summary>Every part is moved to the pose the walk gives it (kinematic): a part that is struck is not yet a body.</summary>
    Following,
    /// <summary>Struck, not felled: the hips follow the walk, every other part is a body and the joints hold the pose.</summary>
    Held,
    /// <summary>Knocked down or dead: the motors have let go and the body falls as one.</summary>
    Down,
}

/// <summary>
/// The shapes and the group table every person of one height and mass shares (docs/PHYSICS_BOUNDARY.md 18.16): made once for
/// a world, so a person costs eleven bodies and ten joints and no shapes.
/// </summary>
public sealed class RagdollKit
{
    public BodyWorld World { get; }
    public PartPlan[] Plan { get; }
    public float HeightMetres { get; }
    public float MassKg { get; }
    internal int[] Shapes { get; } = new int[BodyPlan.Count];
    internal GroupFilterTable Table { get; }

    public RagdollKit(BodyWorld world, float heightMetres = BodyConstants.PersonHeight, float massKg = BodyConstants.PersonMassKg)
    {
        World = world;
        HeightMetres = heightMetres;
        MassKg = massKg;
        Plan = BodyPlan.For(heightMetres, massKg);
        for (int i = 0; i < Plan.Length; i++)
        {
            ref readonly var p = ref Plan[i];
            int shape = p.IsBox ? world.AddBox(p.BoxHalf) : world.AddCapsule(p.HalfCylinder, p.Radius);
            Shapes[i] = p.ComOffset == Vector3.Zero ? shape : world.AddWithCentreOfMass(shape, p.ComOffset);
        }
        // A joint's two parts do not collide with each other: a thigh does not push the hips it hangs from.
        Table = world.NewGroupTable(BodyPlan.Count);
        for (int i = 0; i < Plan.Length; i++)
            if (Plan[i].Parent is { } parent) Table.DisableCollision((uint)i, (uint)parent);
    }

    /// <summary>The whole of what a person weighs: the sum of the parts.</summary>
    public float TotalMassKg => Plan.Sum(p => p.MassKg);
}

/// <summary>
/// One person as eleven parts in the body world (docs/PHYSICS_BOUNDARY.md 18.16). Following the walk, the parts are kinematic
/// and are moved to the pose; struck, the parts but the hips become bodies the joints and a drive hold in the pose; knocked
/// down or dead, the drive lets go and the parts fall as one. The drive is a spring and a damper at each joint, torque
/// limited to what the muscle can hold (<see cref="BodyPlan.TorqueLimit"/>), applied before every step.
/// </summary>
public sealed class Ragdoll : IDisposable
{
    private readonly RagdollKit _kit;
    private readonly BodyWorld _world;
    private readonly int[] _body = new int[BodyPlan.Count];
    private readonly int[] _joint = new int[BodyPlan.Count];
    private readonly Vector3[] _pos = new Vector3[BodyPlan.Count];
    private readonly Quaternion[] _rot = new Quaternion[BodyPlan.Count];
    private readonly Vector3[] _principal = new Vector3[BodyPlan.Count];
    private readonly float[] _limit = new float[BodyPlan.Count];
    private BodyPose _pose = BodyPose.Standing();
    private float _heldSeconds;
    private float _stillSeconds;
    private bool _disposed;

    /// <summary>The hold's natural frequency, Hz: how fast a limb comes back to its pose (an assumption; a person's arm
    /// recovers a perturbation in about a quarter of a second).</summary>
    public const float HoldHz = 4f;

    /// <summary>The drive's damping as a fraction of critical while held, and the joint's own while limp: muscle tone and soft
    /// tissue (an assumption).</summary>
    public const float HeldDamping = 1f, LimpDamping = 0.15f;

    /// <summary>How long a struck person holds the pose with the joints before the parts follow the walk again, seconds.</summary>
    public const float HeldSeconds = 0.6f;

    /// <summary>How long a fallen body must be still, seconds, before it counts as at rest.</summary>
    public const float RestSeconds = 1.0f;

    /// <summary>Slower than this, every part, is still, m/s.</summary>
    public const float StillSpeed = 0.05f;

    public RagdollMode Mode { get; private set; }

    /// <summary>Where the feet are and which way the person faces, as last given.</summary>
    public Vector3 Feet { get; private set; }
    public float Yaw { get; private set; }

    /// <summary>The body ids of the parts, in <see cref="PartId"/> order.</summary>
    public IReadOnlyList<int> Bodies => _body;

    public PartPlan[] Plan => _kit.Plan;

    /// <summary>True once the person has fallen and every part has been still for <see cref="RestSeconds"/>.</summary>
    public bool AtRest => Mode == RagdollMode.Down && _stillSeconds >= RestSeconds;

    public Ragdoll(RagdollKit kit, Vector3 feet, float yaw, uint group)
    {
        _kit = kit;
        _world = kit.World;
        Feet = feet;
        Yaw = yaw;
        var plan = kit.Plan;
        BodyPose.Place(plan, feet, yaw, _pose, _pos, _rot);
        for (int i = 0; i < plan.Length; i++)
        {
            _body[i] = _world.Add(kit.Shapes[i], BodyMotion.Dynamic, _pos[i], _rot[i], BodyConstants.PersonMaterial, plan[i].MassKg);
            _world.SetGroup(_body[i], kit.Table, group, (uint)i);
            _world.SetMotion(_body[i], BodyMotion.Kinematic);
            _joint[i] = -1;
            _principal[i] = PrincipalInertia(plan[i]);
            _limit[i] = BodyPlan.TorqueLimit(plan[i]);
        }
        var heading = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
        for (int i = 0; i < plan.Length; i++)
        {
            if (plan[i].Parent is not { } parent) continue;
            var anchor = feet + Vector3.Transform(plan[i].JointAt, heading);
            _joint[i] = _world.AddJoint(_body[(int)parent], _body[i], anchor,
                Vector3.Transform(plan[i].TwistAxis, heading), Vector3.Transform(plan[i].SwingAxis, heading), plan[i].Limits);
        }
        Mode = RagdollMode.Following;
    }

    /// <summary>The body id of a part.</summary>
    public int BodyOf(PartId part) => _body[(int)part];

    /// <summary>Which part a body id is, or null.</summary>
    public PartId? PartOf(int bodyId)
    {
        for (int i = 0; i < _body.Length; i++) if (_body[i] == bodyId) return (PartId)i;
        return null;
    }

    /// <summary>The mass the whole person weighs, kilograms.</summary>
    public float MassKg => _kit.TotalMassKg;

    /// <summary>The centre of mass of the whole person, from the parts as they are now.</summary>
    public Vector3 CentreOfMass()
    {
        var sum = Vector3.Zero;
        for (int i = 0; i < _body.Length; i++)
        {
            var com = _world.Position(_body[i]) + Vector3.Transform(_kit.Plan[i].ComOffset, _world.Orientation(_body[i]));
            sum += com * _kit.Plan[i].MassKg;
        }
        return sum / MassKg;
    }

    /// <summary>The velocity of the whole person, from the parts' momentum.</summary>
    public Vector3 Velocity()
    {
        var sum = Vector3.Zero;
        for (int i = 0; i < _body.Length; i++) sum += _world.Velocity(_body[i]) * _kit.Plan[i].MassKg;
        return sum / MassKg;
    }

    // ── Following ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Moves the parts to where the walk puts them, over <paramref name="seconds"/> (one tick). Only while following the walk
    /// or held: a fallen body is no longer the walker's. Held, the hips alone follow and the rest are driven toward the pose.
    /// </summary>
    public void Follow(Vector3 feet, float yaw, BodyPose pose, float seconds)
    {
        if (Mode == RagdollMode.Down) return;
        Feet = feet;
        Yaw = yaw;
        _pose = pose;
        BodyPose.Place(_kit.Plan, feet, yaw, pose, _pos, _rot);
        if (Mode == RagdollMode.Following)
        {
            for (int i = 0; i < _body.Length; i++) _world.MoveKinematic(_body[i], _pos[i], _rot[i], seconds);
            return;
        }
        _world.MoveKinematic(_body[0], _pos[0], _rot[0], seconds);
        _heldSeconds -= seconds;
        if (_heldSeconds <= 0f) Release();
    }

    /// <summary>The held parts go back to the walk: put where it has them and made kinematic again.</summary>
    private void Release()
    {
        for (int i = 1; i < _body.Length; i++)
        {
            _world.SetMotion(_body[i], BodyMotion.Kinematic);
            _world.SetVelocity(_body[i], Vector3.Zero);
            _world.SetAngularVelocity(_body[i], Vector3.Zero);
            _world.SetPose(_body[i], _pos[i], _rot[i]);
        }
        Mode = RagdollMode.Following;
    }

    // ── Struck ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// A blow of <paramref name="impulse"/> (N s, the world's axes) at <paramref name="point"/>. The part nearest the point takes
    /// it, and the joints hold the pose against it; the whole person is felled if the blow sends their centre of mass beyond
    /// where a step can recover it (<see cref="Falls"/>). Returns whether they fell and the part struck.
    /// </summary>
    public bool Strike(Vector3 impulse, Vector3 point, Vector3 walkingVelocity, out PartId struck)
    {
        struck = Nearest(point);
        float dv = impulse.Length() / MassKg;
        var after = walkingVelocity + (impulse / MassKg);
        bool fell = Falls(after, _kit.HeightMetres) && dv > 0f;
        if (fell) Fall(after);
        else Hold();
        // The part takes the whole of the blow (the joints then pass what they can to the rest); a part that was just made
        // dynamic carries the walk's velocity.
        _world.AddImpulse(_body[(int)struck], impulse, point);
        return fell;
    }

    /// <summary>Whether a person moving at <paramref name="velocity"/> (their centre of mass's) is past recovery: the
    /// extrapolated centre of mass, x + v / w0 with w0 = sqrt(g / l) and l the height of the centre of mass (0.55 of the height
    /// for a person standing, Winter 2009 table 4.1's whole-body figure), has left the foot by more than a step can reach. A
    /// person at a walk is on that edge by design: the step is how they stay up.</summary>
    public static bool Falls(Vector3 velocity, float heightMetres)
    {
        float l = 0.55f * heightMetres;
        float w0 = MathF.Sqrt(Earth.StandardGravity / l);
        float horizontal = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
        return horizontal / w0 > BodyPlan.StepReach(heightMetres);
    }

    /// <summary>The part nearest a point in the world: by distance to the part's centre less its own reach.</summary>
    public PartId Nearest(Vector3 point)
    {
        int best = 0;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < _body.Length; i++)
        {
            float d = MathF.Max(0f, (_world.Position(_body[i]) - point).Length() - _kit.Plan[i].Reach);
            if (d < bestDistance) { bestDistance = d; best = i; }
        }
        return (PartId)best;
    }

    private void Hold()
    {
        if (Mode == RagdollMode.Down) return;
        _heldSeconds = HeldSeconds;
        if (Mode == RagdollMode.Held) return;
        var walk = Velocity();
        for (int i = 1; i < _body.Length; i++)
        {
            _world.SetMotion(_body[i], BodyMotion.Dynamic);
            _world.SetVelocity(_body[i], walk);
            _world.SetAngularVelocity(_body[i], Vector3.Zero);
        }
        Mode = RagdollMode.Held;
    }

    /// <summary>
    /// Knocked down: every part is a body, moving at <paramref name="velocity"/>, the drive off but for the joints' own damping
    /// (<see cref="LimpDamping"/>). A person killed is limp in the same way.
    /// </summary>
    public void Fall(Vector3 velocity)
    {
        if (Mode == RagdollMode.Down) return;
        for (int i = 0; i < _body.Length; i++)
        {
            if (_world.MotionOf(_body[i]) != BodyMotion.Dynamic) _world.SetMotion(_body[i], BodyMotion.Dynamic);
            _world.SetVelocity(_body[i], velocity);
            _world.SetAngularVelocity(_body[i], Vector3.Zero);
        }
        Mode = RagdollMode.Down;
        _stillSeconds = 0f;
    }

    // ── The drive ────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Applies the muscles' torques for the next step: a spring toward the pose and a damper across each joint while held, the
    /// damper alone (<see cref="LimpDamping"/>) once fallen. The torque on a part is taken off its parent too, so the pair
    /// together push nothing. Called before every step; torque is for one step only.
    /// </summary>
    public void Drive(float stepSeconds)
    {
        if (Mode == RagdollMode.Following) return;
        bool held = Mode == RagdollMode.Held;
        float w0 = 2f * MathF.PI * HoldHz;
        var stillNow = true;
        for (int i = 1; i < _body.Length; i++)
        {
            int parent = (int)_kit.Plan[i].Parent!.Value;
            var childRot = _world.Orientation(_body[i]);
            var relative = _world.AngularVelocity(_body[i]) - _world.AngularVelocity(_body[parent]);
            Vector3 wanted;
            if (held)
            {
                var target = _world.Orientation(_body[parent]) * _pose.Joint[i];
                var error = RotationVector(target * Quaternion.Inverse(childRot));
                wanted = w0 * w0 * error - 2f * HeldDamping * w0 * relative;
            }
            else
            {
                wanted = -2f * LimpDamping * w0 * relative;
                if (_world.Velocity(_body[i]).LengthSquared() > StillSpeed * StillSpeed) stillNow = false;
            }
            float magnitude = wanted.Length();
            if (magnitude < 1e-6f) continue;
            // The torque that gives the pair that relative acceleration: the effective inertia of the two about that axis (a limb
            // is a hundred times slower to turn about its length than about its middle, so a torque by the joint's mass would
            // spin it).
            var axis = wanted / magnitude;
            bool childMoves = _world.MotionOf(_body[i]) == BodyMotion.Dynamic;
            bool parentMoves = _world.MotionOf(_body[parent]) == BodyMotion.Dynamic;
            float inverse = 0f;
            if (childMoves) inverse += 1f / About(axis, childRot, _principal[i]);
            if (parentMoves) inverse += 1f / About(axis, _world.Orientation(_body[parent]), _principal[parent]);
            if (inverse <= 0f) continue;
            var torque = wanted / inverse;
            // A muscle can hold only so much; a stiff spring against a hard blow gives.
            float length = torque.Length();
            if (length > _limit[i]) torque *= _limit[i] / length;
            if (childMoves) _world.AddTorque(_body[i], torque);
            if (parentMoves) _world.AddTorque(_body[parent], -torque);
        }
        if (!held)
        {
            if (_world.Velocity(_body[0]).LengthSquared() > StillSpeed * StillSpeed) stillNow = false;
            _stillSeconds = stillNow ? _stillSeconds + stepSeconds : 0f;
        }
    }

    /// <summary>A body's inertia about a world axis: its principal moments, turned to the world by its orientation.</summary>
    private static float About(Vector3 axis, Quaternion orientation, Vector3 principal)
    {
        var local = Vector3.Transform(axis, Quaternion.Inverse(orientation));
        return MathF.Max(1e-5f, principal.X * local.X * local.X + principal.Y * local.Y * local.Y + principal.Z * local.Z * local.Z);
    }

    /// <summary>The moments about a part's own axes (its centre of mass; a capsule is taken as the cylinder of its whole length):
    /// a box's m (b² + c²) / 12, a cylinder's m r² / 2 about its length and m (3 r² + L²) / 12 across it.</summary>
    private static Vector3 PrincipalInertia(in PartPlan part)
    {
        float m = part.MassKg;
        if (part.IsBox)
        {
            var a = part.BoxHalf * 2f;
            return new Vector3(m * (a.Y * a.Y + a.Z * a.Z) / 12f, m * (a.X * a.X + a.Z * a.Z) / 12f, m * (a.X * a.X + a.Y * a.Y) / 12f);
        }
        float r = part.Radius, length = 2f * (part.HalfCylinder + part.Radius);
        float across = m * (3f * r * r + length * length) / 12f;
        return new Vector3(across, m * r * r / 2f, across);
    }

    /// <summary>The rotation vector (axis times angle, the short way round) of a rotation.</summary>
    public static Vector3 RotationVector(Quaternion q)
    {
        if (q.W < 0f) q = new Quaternion(-q.X, -q.Y, -q.Z, -q.W);
        var v = new Vector3(q.X, q.Y, q.Z);
        float s = v.Length();
        if (s < 1e-6f) return v * 2f;
        float angle = 2f * MathF.Atan2(s, q.W);
        return v / s * angle;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        for (int i = 0; i < _joint.Length; i++) if (_joint[i] >= 0) _world.RemoveJoint(_joint[i]);
        for (int i = 0; i < _body.Length; i++) _world.Remove(_body[i]);
    }
}
