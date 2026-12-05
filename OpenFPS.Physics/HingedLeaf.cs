using System.Numerics;
using JoltPhysicsSharp;

namespace OpenFPS.Physics;

/// <summary>What is turning a hinged leaf this tick.</summary>
public enum LeafDrive : byte
{
    /// <summary>Nothing but the hinge's own friction: the leaf stays where it is.</summary>
    Free,
    /// <summary>The closer's spring and valves shut it (<see cref="DoorCloser"/>).</summary>
    Closer,
    /// <summary>A hand carries it along a path (<see cref="HingedLeaf.HandAngle"/>), as a spring and damper to the path.</summary>
    Hand,
    /// <summary>Somebody holds it where it is.</summary>
    Hold,
}

/// <summary>
/// The shared pieces of every hinged leaf in a world: the group table that keeps a leaf's own box off its mesh and its frame
/// (docs/PHYSICS_BOUNDARY.md 18.19). Sub-group 0 is a door's mesh leaf, 1 its box, 2 its frame.
/// </summary>
public sealed class HingedLeafKit
{
    public const uint Group = 1;
    public const uint MeshSub = 0, BoxSub = 1, FrameSub = 2;
    public BodyWorld World { get; }
    public GroupFilterTable Table { get; }

    public HingedLeafKit(BodyWorld world)
    {
        World = world;
        Table = world.NewGroupTable(3);
        Table.DisableCollision(BoxSub, MeshSub);
        Table.DisableCollision(BoxSub, FrameSub);
        Table.DisableCollision(MeshSub, FrameSub);
    }

    /// <summary>Puts a mesh leaf's bodies where the leaf's own box will not touch them.</summary>
    public void Quiet(IEnumerable<int> meshBodies)
    {
        foreach (int b in meshBodies) World.SetGroup(b, Table, Group, MeshSub);
    }
}

/// <summary>
/// A swinging leaf as a Jolt body on a hinge (docs/PHYSICS_BOUNDARY.md 18.19): a box of the leaf's own size, thickness and mass
/// joined to a frame at its hinge edge, free to turn about the vertical from shut (0) to <c>swingRadians</c> one way. What
/// turns it is applied before every step: the closer's law, a hand's spring and damper toward a path, or a hold. The latch is
/// the leaf meeting its stop at shut, and the speed it met it at is the speed of its free edge a step before.
/// </summary>
public sealed class HingedLeaf : IDisposable
{
    /// <summary>Hinge friction, N m s: a door's leaf does not swing for ever.</summary>
    public const double HingeFrictionNmS = 0.3;

    /// <summary>A hand's drive, as the sound models track one (<c>handK = 170 inertia</c>, damped at 0.7), and the most a hand puts on a leaf: 250 N at
    /// nine tenths of its width.</summary>
    public const double HandStiffnessPerS2 = 170, HandDamping = 0.7, HandForceN = 250, HandArmShare = 0.9;

    /// <summary>Under this angle the leaf is at its stop, radians.</summary>
    public const double StopRadians = 0.0015;

    private readonly BodyWorld _world;
    private readonly int _shape, _frameShape;
    private readonly int _box, _frame, _joint;
    private readonly Vector3 _hinge;
    private readonly double _shutYaw, _sign, _swing, _width, _inertia;
    private double _rateBefore, _approach;
    private bool _atStop;

    public HingedLeaf(HingedLeafKit kit, Vector3 hinge, Vector3 centre, float shutYaw, float sign, float swingRadians, float openness,
                      Vector3 halfSize, float massKg, string material)
    {
        _world = kit.World;
        _hinge = hinge;
        _shutYaw = shutYaw;
        _sign = sign < 0f ? -1 : 1;
        _swing = swingRadians;
        _width = halfSize.X * 2;
        _inertia = massKg * (_width * _width + 4.0 * halfSize.Z * halfSize.Z) / 3.0;
        double theta = Math.Clamp(openness, 0f, 1f) * swingRadians;
        var rotation = Quaternion.CreateFromYawPitchRoll((float)(shutYaw + _sign * theta), 0f, 0f);
        _shape = _world.AddBox(halfSize);
        _frameShape = _world.AddBox(new Vector3(0.01f));
        try
        {
            _frame = _world.Add(_frameShape, BodyMotion.Static, hinge, Quaternion.Identity, material);
            _box = _world.Add(_shape, BodyMotion.Dynamic, centre, rotation, material, massKg);
            _world.SetGroup(_box, kit.Table, HingedLeafKit.Group, HingedLeafKit.BoxSub);
            _world.SetGroup(_frame, kit.Table, HingedLeafKit.Group, HingedLeafKit.FrameSub);
            // Limits are from the pose the joint is made in, about the vertical: down to shut, up to the swing.
            double lo = _sign > 0 ? -theta : -(swingRadians - theta), hi = _sign > 0 ? swingRadians - theta : theta;
            _joint = _world.AddJoint(_frame, _box, hinge, Vector3.UnitY, Vector3.UnitX,
                                     new BodyWorld.JointLimits(new Vector3((float)lo, 0f, 0f), new Vector3((float)hi, 0f, 0f)));
        }
        catch
        {
            Dispose();
            throw;
        }
        Theta = theta;
        _approach = 0;
    }

    /// <summary>How far open it is now, radians, as the last step left it.</summary>
    public double Theta { get; private set; }

    /// <summary>How fast it is opening, rad/s (negative shutting).</summary>
    public double Rate { get; private set; }

    /// <summary>The leaf's free edge's speed at the last step before it came to its stop, m/s: its real latch speed.</summary>
    public double LatchEdgeSpeed { get; private set; }

    /// <summary>It has come to its stop at shut this tick (set by <see cref="Observe"/>).</summary>
    public bool Latched { get; private set; }

    /// <summary>Sets the leaf turning at <paramref name="rate"/> rad/s (negative shutting), as a hand or a closer has it going.</summary>
    public void Start(double rate)
    {
        // The centre of mass goes round the hinge at the same turn, or the joint would take the leaf's spin for its own.
        var w = new Vector3(0f, (float)(_sign * rate), 0f);
        _world.SetAngularVelocity(_box, w);
        _world.SetVelocity(_box, Vector3.Cross(w, _world.Position(_box) - _hinge));
        Rate = rate;
    }

    /// <summary>The leaf's inertia about its hinge, kg m^2.</summary>
    public double InertiaKgM2 => _inertia;

    public int Body => _box;

    /// <summary>The hinge, in the world.</summary>
    public Vector3 Hinge => _hinge;

    /// <summary>The leaf's width, metres.</summary>
    public double WidthMetres => _width;

    // What turns it.
    public LeafDrive Drive = LeafDrive.Free;
    public DoorCloser.Law Closer;
    public double LatchSpeed = 0.35, CloseSeconds = 4.5;
    /// <summary>The hand's path now, radians open, and how fast it goes along it, rad/s (negative shutting).</summary>
    public double HandAngle, HandRate;
    /// <summary>The angle held, while <see cref="LeafDrive.Hold"/>.</summary>
    public double HoldAngle;

    /// <summary>The torque to add before one step.</summary>
    public void BeforeStep()
    {
        ReadBack();
        _rateBefore = Rate;
        if (Theta > StopRadians) _approach = Math.Max(0, -Rate);
        double tau = -HingeFrictionNmS * Rate;
        switch (Drive)
        {
            case LeafDrive.Closer:
                tau += DoorCloser.TorqueNm(Closer, Theta, Rate, _width, LatchSpeed, _swing, CloseSeconds);
                break;
            case LeafDrive.Hand:
                tau += Hand(HandAngle, HandRate);
                break;
            case LeafDrive.Hold:
                tau += Hand(HoldAngle, 0);
                break;
        }
        _world.AddTorque(_box, new Vector3(0f, (float)(_sign * tau), 0f));
    }

    private double Hand(double angle, double rate)
    {
        double k = HandStiffnessPerS2 * _inertia, c = 2 * HandDamping * Math.Sqrt(k * _inertia);
        double limit = HandForceN * HandArmShare * _width;
        return Math.Clamp(k * (angle - Theta) + c * (rate - Rate), -limit, limit);
    }

    /// <summary>Reads the leaf after the tick's steps: where it is, and whether it came to its stop at shut.</summary>
    public void Observe()
    {
        ReadBack();
        bool at = Theta <= StopRadians;
        Latched = at && !_atStop && _approach > 0;
        if (Latched) LatchEdgeSpeed = _approach * _width;
        _atStop = at;
        if (!at) LatchEdgeSpeed = 0;
    }

    private void ReadBack()
    {
        var q = _world.Orientation(_box);
        double yaw = 2.0 * Math.Atan2(q.Y, q.W);
        double d = _sign * (yaw - _shutYaw);
        d = Math.IEEERemainder(d, 2 * Math.PI);
        Theta = Math.Clamp(d, 0, _swing);
        Rate = _sign * _world.AngularVelocity(_box).Y;
    }

    /// <summary>Where the leaf is as a pose, for the entity to take.</summary>
    public (Vector3 Position, Quaternion Rotation) Pose() => (_world.Position(_box), _world.Orientation(_box));

    public void Dispose()
    {
        if (_world.JointCount > 0) { try { _world.RemoveJoint(_joint); } catch (KeyNotFoundException) { } }
        if (_world.Has(_box)) _world.Remove(_box);
        if (_world.Has(_frame)) _world.Remove(_frame);
        _world.RemoveShape(_shape);
        _world.RemoveShape(_frameShape);
    }
}
