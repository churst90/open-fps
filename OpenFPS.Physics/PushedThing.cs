using System.Numerics;

namespace OpenFPS.Physics;

/// <summary>One wheel of a pushed thing as its body stands on it: forward of the frame's middle and to its left,
/// metres, its radius, whether it swivels and how far its wheel trails the kingpin, its tread's material and how hard it
/// rolls (<see cref="CastorTread"/>).</summary>
public readonly record struct PushedWheel(float Along, float Left, float Radius, bool Swivels, float Trail, string Tread, float Rolling);

/// <summary>
/// A pushed thing's body as the physics holds it (docs/CONTACT_IN_TIME.md section 15): its mass, its length, width and
/// height as it is pushed, its wheels, where the hand holds it and what it is made of. The frame is a box standing on
/// its wheels' tops; its weight is at the box's middle.
/// </summary>
public sealed record PushedFrame(string Name, float MassKg, float LengthMetres, float WidthMetres, float HeightMetres,
                                 PushedWheel[] Wheels, float HandleAlong, string Material)
{
    /// <summary>How high the frame's underside stands, metres: on the tops of its largest wheels.</summary>
    public float MountHeight => Wheels.Max(w => 2f * w.Radius);

    /// <summary>Whether it stands on one axle, so the hand holds up the rest of it.</summary>
    public bool OneAxle => Wheels.All(w => MathF.Abs(w.Along - Wheels[0].Along) < 1e-3f);
}

/// <summary>A wheel as the step left it: on the ground or not, what it carries (N), how fast it rolls and slips
/// sideways (m/s), its swivel (radians, to the left of straight ahead) and the surface under it.</summary>
public readonly record struct PushedWheelState(bool Grounded, float Load, float Speed, float Slip, float Swivel, string Surface);

/// <summary>Where the hands are and how fast they move, metres and m/s in the world's axes, which way the person
/// faces (along the floor), and how fast they turn, radians a second about the world's up (positive from +Z toward
/// +X). No facing, and the thing is held at one point and cannot be steered.</summary>
public readonly record struct Hold(Vector3 At, Vector3 Velocity, Vector3 Facing = default, float Turning = 0f);

/// <summary>How hard a castor's tread rolls: the steady push over the load (CasterHQ, "Rolling resistance", rolling
/// coefficients by wheel material): soft rubber 0.06 to 0.08, hard polyurethane 0.025 to 0.035, forged steel 0.01
/// to 0.015. Each is the low end, taken on a smooth floor; a joint or a rough slab costs more and is not in it yet.
/// A wheel's parts list names its figure.</summary>
public static class CastorTread
{
    public const float SoftRubber = 0.06f;
    public const float Polyurethane = 0.025f;
    public const float ForgedSteel = 0.01f;
}

/// <summary>
/// A thing a person pushes, as a body in the world (docs/CONTACT_IN_TIME.md section 11, step 3). The frame is a
/// dynamic box, so it meets walls, items, people and cars as everything else does. Before each step
/// <see cref="Push"/> adds what its wheels and the hand do to it:
///
/// <para>Under each wheel a ray finds the floor, and the wheel pushes up from it as a spring and damper, as stiff
/// as the step can carry (<see cref="Suspension.PhasePerStep"/> of a radian a step) and critically damped. A real
/// tyre is far stiffer; its bounce is the sound's (OpenFPS.Sound's carrier), not the body's.</para>
///
/// <para>Along its heading a wheel resists rolling by its tread's figure times its load; a fixed wheel also resists
/// sliding sideways up to the friction of its tread on the floor. Both are friction: they take out what motion they
/// can within their limit, solved together over the wheels (sequential impulses), so a thing at rest on a gentle
/// slope stays and one let go stops. A swivelling castor gives nothing sideways; it turns so its wheel trails its
/// kingpin, the towed wheel with a rigid tyre (Takács and Stépán's law without its delay): the angle between its
/// heading and the kingpin's path closes as tan(a/2) falls by exp(-v dt / trail), exactly for the step at any
/// speed.</para>
///
/// <para>A wheel that meets a step meets its edge, which pushes it along the line to the axle (section 18), so a
/// small wheel stops at a kerb and a large one climbs more.</para>
///
/// <para>The hands are two arms (section 13's arm, each its own), a spring and damper each to where the person holds
/// the handle; turning, the person twists it. On two axles they push along the floor and the floor carries the
/// weight; on one axle they also hold up what the axle does not, by the lever about it.</para>
/// </summary>
public sealed class PushedThing
{
    /// <summary>An arm's endpoint stiffness, N/m: a few hundred newtons a metre at rest posture (Mussa-Ivaldi, Hogan
    /// and Bizzi 1985; Tsuji et al. 1995; docs/CONTACT_IN_TIME.md section 13). Each hand is one arm.</summary>
    public const float ArmStiffness = 500f;

    /// <summary>How far each hand holds from the handle's middle, metres: about half a shoulder's breadth (biacromial
    /// breadth about 0.41 m for men and 0.37 m for women, ANSUR II 2012). The two hands push and pull against each
    /// other to twist the handle, which is how a cart is steered.</summary>
    public const float GripHalfSpan = 0.2f;

    /// <summary>Rounds of the wheels' friction a step: enough for four wheels and a hand to agree.</summary>
    private const int FrictionRounds = 8;

    private readonly BodyWorld _world;
    private readonly int _shape;
    private readonly float _halfHeight;
    private readonly float[] _swivel;
    private readonly PushedWheelState[] _states;
    private readonly float[] _rolling, _impulse;
    private readonly Contact[] _contacts;
    private readonly Edge[] _edges;
    private readonly float[] _edgeImpulse;

    private struct Contact
    {
        public bool On;
        public Vector3 Point, Normal, Heading, Side, Ground;
        public float RollLimit, SideLimit;
    }

    /// <summary>The edge of a step a wheel's tyre rests on: from the edge to the axle, how far the edge is inside the
    /// tyre, and where the axle is.</summary>
    private struct Edge
    {
        public bool On;
        public Vector3 Line, Axle;
        public float Depth;
    }

    public PushedFrame Frame { get; }

    /// <summary>The frame's body in the world.</summary>
    public int Body { get; }

    /// <summary>Each wheel as the last <see cref="Push"/> found it.</summary>
    public ReadOnlySpan<PushedWheelState> Wheels => _states;

    /// <summary>What the hand did to the thing at the last <see cref="Push"/>, newtons; the person is pushed back by
    /// as much.</summary>
    public Vector3 HandForce { get; private set; }

    /// <summary>Stands the thing on the floor at <paramref name="foot"/> (the floor under its middle), facing
    /// <paramref name="yaw"/> radians to the left of the world's +X, its castors trailing straight.</summary>
    public PushedThing(BodyWorld world, PushedFrame frame, Vector3 foot, float yaw)
    {
        if (frame.Wheels.Length == 0) throw new ArgumentException("a pushed thing stands on wheels", nameof(frame));
        if (!(frame.HeightMetres > frame.MountHeight)) throw new ArgumentException("the frame must stand above its wheels", nameof(frame));
        _world = world;
        Frame = frame;
        _halfHeight = (frame.HeightMetres - frame.MountHeight) / 2f;
        _shape = world.AddBox(new Vector3(frame.LengthMetres / 2f, _halfHeight, frame.WidthMetres / 2f));
        Body = world.Add(_shape, BodyMotion.Dynamic, foot + Vector3.UnitY * (frame.MountHeight + _halfHeight),
                         Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw), frame.Material, frame.MassKg);
        int n = frame.Wheels.Length;
        _swivel = new float[n];
        _states = new PushedWheelState[n];
        _rolling = frame.Wheels.Select(w => w.Rolling).ToArray();
        _contacts = new Contact[n];
        _impulse = new float[2 * n];
        _edges = new Edge[n];
        _edgeImpulse = new float[n];
    }

    /// <summary>Takes the thing out of the world, its body and its box; it is not used after.</summary>
    public void Remove()
    {
        _world.Remove(Body);
        _world.RemoveShape(_shape);
    }

    /// <summary>Which way the frame faces along the floor, a unit vector in the world's axes.</summary>
    public Vector3 Heading
    {
        get
        {
            var forward = Vector3.Transform(Vector3.UnitX, _world.Orientation(Body));
            forward.Y = 0f;
            return forward.LengthSquared() > 1e-8f ? Vector3.Normalize(forward) : Vector3.UnitX;
        }
    }

    /// <summary>The floor under its middle, where its wheels stand: the frame's underside less the wheels' height.</summary>
    public Vector3 Foot => PointOf(0f, 0f, 0f) - Vector3.Transform(Vector3.UnitY, _world.Orientation(Body)) * Frame.MountHeight;

    /// <summary>Where a point fixed in the frame is now: <paramref name="along"/> forward of its middle,
    /// <paramref name="left"/> to its left, <paramref name="up"/> above its underside.</summary>
    public Vector3 PointOf(float along, float left, float up)
        => _world.Position(Body) + Vector3.Transform(new Vector3(along, up - _halfHeight, -left), _world.Orientation(Body));

    /// <summary>Where the hand holds it: the top of the frame at its handle.</summary>
    public Vector3 Handle => PointOf(Frame.HandleAlong, 0f, 2f * _halfHeight);

    /// <summary>Adds what the wheels and the hand do to the frame for the next step; the host then steps the world.
    /// No hand, and it is let go.</summary>
    public void Push(Hold? hand)
    {
        var w = _world;
        int id = Body;
        float dt = BodyWorld.StepSeconds, g = w.Gravity;
        float m = w.Mass(id);
        var rotation = w.Orientation(id);
        var com = w.CentreOfMass(id);
        var inverse = w.InverseInertia(id);
        var up = Vector3.Transform(Vector3.UnitY, rotation);
        int n = Frame.Wheels.Length;

        // Each wheel a spring as stiff as the step carries and critically damped, its free length the mount and the
        // sag of the whole weight on all of them.
        float omega = Suspension.PhasePerStep / dt;
        float k = m * omega * omega / n, c = 2f * m * omega / n;
        float free = Frame.MountHeight + g / (omega * omega);
        float reach = free + Frame.Wheels.Max(x => x.Radius);

        var velocity = w.Velocity(id) + Vector3.UnitY * (-g * dt);
        var spin = w.AngularVelocity(id);
        var force = Vector3.Zero;
        var torque = Vector3.Zero;

        for (int i = 0; i < n; i++)
        {
            var wheel = Frame.Wheels[i];
            ref var contact = ref _contacts[i];
            contact.On = false;
            _edges[i].On = false;
            var kingpin = PointOf(wheel.Along, wheel.Left, 0f);
            var heading = Vector3.Transform(new Vector3(MathF.Cos(_swivel[i]), 0f, -MathF.Sin(_swivel[i])), rotation);
            // From the frame's middle, not its underside: a frame tipped onto a kerb or a slope must not cast from
            // inside the floor, where a ray meets the solid at once and its normal is any face's.
            var top = kingpin - heading * (wheel.Swivels ? wheel.Trail : 0f) + up * _halfHeight;
            if (!w.CastRay(top, -up * (_halfHeight + reach), id, out var hit))
            {
                _states[i] = new PushedWheelState(false, 0f, 0f, 0f, _swivel[i], "");
                continue;
            }
            var normal = hit.Normal;
            var ground = w.PointVelocity(hit.Body, hit.Point);
            var moving = w.PointVelocity(id, hit.Point) - ground;
            float squeeze = free - (hit.Fraction * (_halfHeight + reach) - _halfHeight);
            float load = MathF.Max(0f, k * squeeze - c * Vector3.Dot(moving, normal));
            var along = Vector3.Normalize(heading - normal * Vector3.Dot(heading, normal));
            var side = Vector3.Cross(normal, along);

            if (wheel.Swivels && wheel.Trail > 0f)
            {
                var path = w.PointVelocity(id, kingpin) - ground;
                path -= normal * Vector3.Dot(path, normal);
                float speed = path.Length();
                if (speed > 1e-4f)
                {
                    float off = MathF.Atan2(Vector3.Dot(Vector3.Cross(along, path), normal), Vector3.Dot(along, path));
                    float left = 2f * MathF.Atan(MathF.Tan(off / 2f) * MathF.Exp(-speed * dt / wheel.Trail));
                    _swivel[i] = Wrap(_swivel[i] + off - left);
                }
            }

            // The step ahead of the wheel, if any, pushes on its axle along the line from the step's edge.
            var axle = kingpin - heading * (wheel.Swivels ? wheel.Trail : 0f) - up * wheel.Radius;
            _edges[i] = KerbEdge(axle, wheel.Radius, hit.Point, normal, along, ground, id);

            if (load <= 0f)
            {
                _states[i] = new PushedWheelState(false, 0f, 0f, 0f, _swivel[i], hit.Material);
                continue;
            }
            var push = normal * load;
            w.AddForce(id, push, hit.Point);
            force += push;
            torque += Vector3.Cross(hit.Point - com, push);
            contact = new Contact
            {
                On = true, Point = hit.Point, Normal = normal, Heading = along, Side = side, Ground = ground,
                RollLimit = _rolling[i] * load,
                SideLimit = wheel.Swivels ? 0f : load * ContactMaterial.Of(wheel.Tread).Pair(ContactMaterial.Of(hit.Material)),
            };
            _states[i] = new PushedWheelState(true, load, Vector3.Dot(moving, along), wheel.Swivels ? 0f : Vector3.Dot(moving, side),
                                              _swivel[i], hit.Material);
        }

        HandForce = Vector3.Zero;
        if (hand is { } held)
        {
            // On one axle the hands also hold up what the axle does not, by the lever about it.
            var lift = Frame.OneAxle
                ? Vector3.UnitY * (m * g * (0f - Frame.Wheels[0].Along) / (Frame.HandleAlong - Frame.Wheels[0].Along))
                : Vector3.Zero;
            var facing = held.Facing with { Y = 0f };
            if (facing.LengthSquared() < 1e-6f)
            {
                var handle = Handle;
                Grip(handle, held.At, held.Velocity, 1f, lift, com, ref force, ref torque);
            }
            else
            {
                var across = Vector3.Normalize(Vector3.Cross(facing, Vector3.UnitY)) * GripHalfSpan;
                // Each hand moves as the person turns, so the arms' damping holds the twist and not the turn.
                for (int side = -1; side <= 1; side += 2)
                    Grip(PointOf(Frame.HandleAlong, -side * GripHalfSpan, 2f * _halfHeight), held.At + across * side,
                         held.Velocity + Vector3.Cross(Vector3.UnitY * held.Turning, across * side), 0.5f, lift * 0.5f,
                         com, ref force, ref torque);
            }
        }

        // Friction on the motion the step is heading for: each wheel's roll and slide taken out within its limit.
        velocity += force * (dt / m);
        spin += Vector3.TransformNormal(torque * dt, inverse);
        Array.Clear(_impulse);
        Array.Clear(_edgeImpulse);
        for (int round = 0; round < FrictionRounds; round++)
        {
            for (int i = 0; i < n; i++)
            {
                if (_edges[i].On) PushOff(ref _edges[i], ref _edgeImpulse[i], dt, m, inverse, com, ref velocity, ref spin);
            }
            for (int i = 0; i < n; i++)
            {
                ref var contact = ref _contacts[i];
                if (!contact.On) continue;
                Resist(ref contact, contact.Heading, contact.RollLimit * dt, ref _impulse[2 * i], m, inverse, com, ref velocity, ref spin);
                Resist(ref contact, contact.Side, contact.SideLimit * dt, ref _impulse[2 * i + 1], m, inverse, com, ref velocity, ref spin);
            }
        }
        for (int i = 0; i < n; i++)
        {
            if (_edges[i].On && _edgeImpulse[i] > 0f) w.AddForce(id, _edges[i].Line * (_edgeImpulse[i] / dt), _edges[i].Axle);
            ref var contact = ref _contacts[i];
            if (!contact.On) continue;
            var drag = (contact.Heading * _impulse[2 * i] + contact.Side * _impulse[2 * i + 1]) / dt;
            if (drag != Vector3.Zero) w.AddForce(id, drag, contact.Point);
        }
    }

    /// <summary>A wheel's edge ahead of it (docs/CONTACT_IN_TIME.md section 18): the step's face is found by a ray along
    /// the floor a few millimetres above it, in the way the wheel travels, and the step's top by a ray down just beyond
    /// the face. A wheel of radius r meets a step of height h at its edge, on the tyre, a horizontal sqrt(2 r h - h^2)
    /// ahead of where it touches the floor. The edge pushes on the tyre along the line to the axle, so three forces
    /// meet at the axle (the wheel's load W, the push P along the floor and the edge's N), and
    /// N = W r / (r - h), P = W sqrt(2 r h - h^2) / (r - h). That is the textbook wheel drawn over a kerb (Beer and
    /// Johnston, Vector Mechanics for Engineers: Statics, the three-force body; Meriam and Kraige, Engineering
    /// Mechanics: Statics, the wheel on a step); no wheel climbs a step as high as its radius, where the edge is level
    /// with the axle and N is horizontal. Here the edge is a hard contact along that line (<see cref="PushOff"/>), not
    /// the floor's soft spring, which a few millimetres would shift the line of; so climbing falls out of the push, the
    /// load and the radius and no height is a rule. There is no edge, and nothing here, on a floor with no step in
    /// reach.</summary>
    private Edge KerbEdge(Vector3 axle, float radius, Vector3 patch, Vector3 normal, Vector3 along, Vector3 ground, int id)
    {
        var travel = _world.PointVelocity(id, axle) - ground;
        travel -= normal * Vector3.Dot(travel, normal);
        float speed = travel.Length();
        var way = speed > 0.02f ? travel / speed : along;
        const float Above = 0.005f;
        if (!_world.CastRay(patch + normal * Above, way * radius, id, out var face)) return default;
        // From the axle's height, down: a step as high as the axle has no top there, and its face is the contact.
        float topY = axle.Y;
        var beyond = new Vector3(face.Point.X + way.X * 0.01f, axle.Y, face.Point.Z + way.Z * 0.01f);
        if (_world.CastRay(beyond, Vector3.UnitY * -(axle.Y - patch.Y + 0.05f), id, out var top) && top.Fraction > 1e-4f)
            topY = MathF.Min(topY, top.Point.Y);
        if (topY - patch.Y < 2f * Above) return default;
        var line = axle - new Vector3(face.Point.X, topY, face.Point.Z);
        float distance = line.Length();
        if (distance >= radius || distance < 1e-5f) return default;
        return new Edge { On = true, Line = line / distance, Axle = axle, Depth = radius - distance };
    }

    /// <summary>One round of an edge's push on its wheel's axle: along the line from the edge, never pulling, as much as
    /// keeps the axle from moving into the edge, and a little more to take the tyre out of it over a few steps (the
    /// edge is some millimetres inside it after a step's travel).</summary>
    private static void PushOff(ref Edge edge, ref float total, float dt, float mass, Matrix4x4 inverse, Vector3 com,
                                ref Vector3 velocity, ref Vector3 spin)
    {
        var arm = edge.Axle - com;
        float speed = Vector3.Dot(velocity + Vector3.Cross(spin, arm), edge.Line);
        float leave = MathF.Min(0.2f * MathF.Max(0f, edge.Depth - 0.0005f) / dt, 0.3f);
        var lever = Vector3.Cross(arm, edge.Line);
        float give = 1f / mass + Vector3.Dot(lever, Vector3.TransformNormal(lever, inverse));
        float was = total;
        total = MathF.Max(0f, was + (leave - speed) / give);
        float change = total - was;
        velocity += edge.Line * (change / mass);
        spin += Vector3.TransformNormal(lever, inverse) * change;
    }

    /// <summary>One hand on the handle at <paramref name="grip"/>, or both at one point (<paramref name="share"/> 1):
    /// the share of the two arms' spring toward where the hand is, and of their damping, and on one axle of the weight
    /// it holds up. On two axles the floor carries the weight and the hands hold the handle at their height: pushed
    /// hard at the top of the frame and held only along the floor, a cart pitches onto its front wheels and over.
    ///
    /// <para>The damping is critical for the thing's mass on the two arms' stiffness. An arm at rest is lightly damped
    /// (Tsuji et al. 1995: some tens of N s/m, a damping ratio near 0.1 on a cart), and so held a cart surges past
    /// the walk and back for seconds; a person pushing walks with the cart and does not let it. This is a choice, not a
    /// measurement.</para></summary>
    private void Grip(Vector3 grip, Vector3 at, Vector3 velocity, float share, Vector3 lift, Vector3 com,
                      ref Vector3 force, ref Vector3 torque)
    {
        float k = 2f * ArmStiffness, c = 2f * MathF.Sqrt(k * Frame.MassKg);
        var pull = share * (k * (at - grip) + c * (velocity - _world.PointVelocity(Body, grip))) + lift;
        _world.AddForce(Body, pull, grip);
        force += pull;
        torque += Vector3.Cross(grip - com, pull);
        HandForce += pull;
    }

    private static void Resist(ref Contact contact, Vector3 direction, float limit, ref float total, float mass, Matrix4x4 inverse,
                               Vector3 com, ref Vector3 velocity, ref Vector3 spin)
    {
        if (limit <= 0f) return;
        var arm = contact.Point - com;
        float speed = Vector3.Dot(velocity + Vector3.Cross(spin, arm) - contact.Ground, direction);
        var lever = Vector3.Cross(arm, direction);
        float give = 1f / mass + Vector3.Dot(lever, Vector3.TransformNormal(lever, inverse));
        float was = total;
        total = Math.Clamp(was - speed / give, -limit, limit);
        float change = total - was;
        velocity += direction * (change / mass);
        spin += Vector3.TransformNormal(lever, inverse) * change;
    }

    private static float Wrap(float angle)
    {
        if (angle > MathF.PI) angle -= 2f * MathF.PI;
        else if (angle <= -MathF.PI) angle += 2f * MathF.PI;
        return angle;
    }
}
