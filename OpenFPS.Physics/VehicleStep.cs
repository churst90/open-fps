using System.Numerics;
using OpenFPS.Geometry;
using OpenFPS.Materials;

namespace OpenFPS.Physics;

/// <summary>
/// One map's driven cars on their wheels (docs/PHYSICS_BOUNDARY.md stage 3): what a car does with what its
/// driver asks for. The engine's pull through the gear its speed puts it in, the air, the road and the brakes
/// holding it back, the steering held under the angle that uses all the grip, the per-wheel tyres
/// (<see cref="WheelDynamics"/>), the pose on the four wheel rays, and the test that stops it against
/// whatever it would drive into. The host keeps the controls (how keys become throttle, brake and the
/// wheel's turn), the ignition, the tile fences and the hearing of an impact.
///
/// <para>One per map: each map is its own world with its own entity ids, so a car is known by its id and the
/// version of that id. Moved out of the server's DrivingSystem line for line; the driving replay holds it to
/// the tracks it made there.</para>
/// </summary>
public sealed class VehicleStep
{
    /// <summary>How far past the angle that uses all the tyres' grip the wheel may be turned at speed: a little
    /// over, so holding the key into a bend reaches the edge and the tyres say so.</summary>
    public const float SteerPastGrip = 1.15f;

    /// <summary>How fast a thing will reverse, m/s. Reverse is one low gear and a short one.</summary>
    public const float ReverseTopSpeed = 8.0f;

    /// <summary>Below this the car is stopped, not creeping. Stops resistances oscillating about zero.</summary>
    public const float StandstillSpeed = 0.15f;

    /// <summary>How far a body is held off the floor when testing whether it has hit something.</summary>
    public const float GroundClearance = 0.35f;

    /// <summary>How much of its peak torque an engine absorbs on a closed throttle, at the redline: pumping
    /// losses and friction through the gearing. Without it a car that lifts off takes minutes to stop.</summary>
    public const float EngineBrakingFraction = 0.15f;

    /// <summary>One car on its wheels. A simulation, not something the wire or a save carries.</summary>
    public sealed class Car
    {
        public required string Preset;
        /// <summary>The entity's version: an id taken again by a new car is a new simulation.</summary>
        public required int Version;
        public required WheelDynamics Body;
        /// <summary>Each wheel as the wire carries it, as last worked out.</summary>
        public required WheelState[] Wire;
        public byte Surface = RoadSurfaces.IndexOf(RoadSurfaces.Default);
        /// <summary>The surface under each wheel from the last step's wheel rays, when the map has a triangle
        /// world; null leaves every wheel on <see cref="Surface"/>.</summary>
        public byte[]? WheelSurfaces;
        public WheelContact[]? Contacts;
        /// <summary>The body on its springs, when the map has a triangle world for its wheels to meet.</summary>
        public Suspension? Springs;
        /// <summary>Where the last step left it: moved further than its wheels could, it is put down afresh.</summary>
        public Vector3? Left;
    }

    private readonly Dictionary<int, Car> _cars = new();

    /// <summary>The cars being stepped.</summary>
    public int Count => _cars.Count;

    /// <summary>The car of entity <paramref name="id"/> (at <paramref name="version"/>) driving
    /// <paramref name="preset"/>, made on its wheels if it is new, or another car now has its id, or it was
    /// given another preset.</summary>
    public Car For(int id, int version, string preset, VehicleMechanics mechanics)
    {
        if (_cars.TryGetValue(id, out var car) && car.Preset == preset && car.Version == version) return car;
        var body = new WheelDynamics(mechanics);
        car = new Car { Preset = preset, Version = version, Body = body, Wire = new WheelState[body.Wheels.Length] };
        _cars[id] = car;
        return car;
    }

    /// <summary>A car being stepped, if <paramref name="id"/> at <paramref name="version"/> is one.</summary>
    public bool TryGet(int id, int version, out Car? car)
    {
        car = _cars.TryGetValue(id, out var c) && c.Version == version ? c : null;
        return car != null;
    }

    /// <summary>Forgets every car <paramref name="driven"/> does not say is still driven, so its id is free for
    /// whatever is made next.</summary>
    public void Keep(Func<int, int, bool> driven)
    {
        if (_cars.Count == 0) return;
        List<int>? gone = null;
        foreach (var (id, car) in _cars)
            if (!driven(id, car.Version)) (gone ??= new List<int>()).Add(id);
        if (gone != null) foreach (int id in gone) _cars.Remove(id);
    }

    /// <summary>What a car is told for one step: where it is, what its driver has on the pedals and the wheel,
    /// the world's gravity and air, and what it must not stand on or drive into.</summary>
    public struct Input
    {
        /// <summary>The car's entity, and its parts and the people in it: not the road, not an obstacle.</summary>
        public int Self;
        public IReadOnlyList<int> Aboard;
        public Vector3 Position;
        /// <summary>Its speed, heading and the steering wheel's position (already turned by the hands this
        /// step) as the last step left them.</summary>
        public float Speed, Heading, Steer;
        public float Throttle, Brake;
        /// <summary>Whether the engine is running and has caught: no engine, no drive.</summary>
        public bool EngineDrives;
        public float Gravity, AirDensity;
        public Vector3 MapMin, MapMax;
        /// <summary>Its collision box (width, height, length), or null for a car with no collider, which is
        /// never stopped.</summary>
        public Vector3? Size;
        /// <summary>What the car is made of, for its contacts.</summary>
        public string Surface;
        /// <summary>The water on the road at a point over a surface (mm), or null for a dry road.</summary>
        public Func<Vector3, byte, float>? WaterAt;
        /// <summary>The surface a tyre meets at a point over a ground surface: snow or ice where it lies under the
        /// open sky, else that surface; and the loose snow there it sinks into, metres deep and kg/m³ (SnowSinkage).
        /// Null where none lies.</summary>
        public Func<Vector3, byte, (byte Surface, float LooseMetres, float Density)>? SnowAt;
        /// <summary>Whether the car may go from where it is to where its wheels would take it (the world's
        /// tiles not built yet hold it), or null for anywhere.</summary>
        public Func<Vector3, Vector3, bool>? MayGo;
    }

    /// <summary>What one step left: the car's state, where it is now and how it is turned and moving, whether it
    /// was held where it was, and what it struck.</summary>
    public struct Output
    {
        public VehicleState State;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Velocity;
        /// <summary>Held where it was by <see cref="Input.MayGo"/>.</summary>
        public bool Held;
        /// <summary>Stopped dead against something: what, at what speed, and the contact.</summary>
        public ContactEvent? Struck;
    }

    /// <summary>One step of <paramref name="car"/> with <paramref name="mechanics"/> in <paramref name="world"/>.</summary>
    public Output Step(Car car, VehicleMechanics mechanics, in Input input, IPhysicsWorld world, float dt)
    {
        float gravity = input.Gravity;
        float throttle = input.Throttle, brake = input.Brake;
        float v = input.Speed;
        float speed = MathF.Abs(v);
        float mass = MathF.Max(1f, mechanics.MassKg);
        float capacity = Brakes.Capacity(mechanics.Tyres, gravity);

        // ── What the engine is pulling ──────────────────────────────────────────────────────────────
        var gb = mechanics.Gearbox!;
        var engine = mechanics.Engine;
        int gear = SelectGear(gb, speed);
        float rpm = MathF.Max(engine.IdleRpm, gb.RpmFor(speed, gear));
        float torque = engine.PeakTorqueNm * TorqueFraction(rpm, engine);
        float ratio = gb.Ratios[gear - 1] * gb.FinalDrive;
        float tractive = MathF.Abs(throttle) * torque * ratio / MathF.Max(0.05f, gb.WheelRadiusMetres);
        if (!input.EngineDrives) tractive = 0f;
        // Reverse is geared low and runs out early — you cannot reverse a car up to its top speed.
        if (throttle < 0f && speed > ReverseTopSpeed) tractive = 0f;

        // ── What is holding it back ─────────────────────────────────────────────────────────────────
        float drag = RoadLoad.Drag(input.AirDensity, mechanics.DragArea, v);
        float rolling = RoadLoad.Rolling(mechanics.RollingResistance, mass, gravity);
        float braking = Math.Clamp(brake, 0f, 1f) * capacity * mass;
        float engineBraking = EngineBrakingTorque(engine, throttle, rpm) * ratio / MathF.Max(0.05f, gb.WheelRadiusMetres);

        float longitudinal = MathF.Sign(throttle) * tractive / mass;
        if (speed > StandstillSpeed)
            longitudinal -= MathF.Sign(v) * (drag + rolling + braking + engineBraking) / mass;
        else if (MathF.Abs(throttle) < 0.01f) longitudinal = 0f;

        // ── How far the wheel is turned ─────────────────────────────────────────────────────────────
        var body = car.Body;
        body.Gravity = gravity;
        float wheelbase = MathF.Max(0.5f, body.Wheelbase);
        float maxSteer = body.Chassis.MaxSteerAngleRad;
        // No further than the tyres can use: the angle whose corner needs all the grip is
        // atan(wheelbase / r), r = v^2 / (grip g).
        float usableLock = maxSteer;
        if (speed > StandstillSpeed)
            usableLock = MathF.Min(maxSteer, SteerPastGrip * MathF.Atan(wheelbase * capacity / (speed * speed)));
        float steerAngle = Math.Clamp(input.Steer, -1f, 1f) * usableLock;

        // ── On its tyres ────────────────────────────────────────────────────────────────────────────
        //
        // The wheels decide how much of the asked acceleration and cornering the road gives, each from its own
        // load, slip and surface.
        body.Vx = v;
        body.ForwardOnly = false;
        if (car.WheelSurfaces is { } under && under.Length == body.Wheels.Length)
            for (int i = 0; i < under.Length; i++) body.SetSurface(i, under[i]);
        else body.SetSurface(car.Surface);
        // The water under each wheel where that wheel is: a puddle at the kerb is under the kerb-side wheels. Snow
        // lying there is what the tyre meets; the water is the ground's own surface's.
        if (input.WaterAt != null || input.SnowAt != null)
        {
            var fwd = new Vector3(MathF.Sin(input.Heading), 0f, MathF.Cos(input.Heading));
            var rgt = new Vector3(MathF.Cos(input.Heading), 0f, -MathF.Sin(input.Heading));
            float cog = body.Chassis.CentreOfGravityZ;
            for (int i = 0; i < body.Wheels.Length; i++)
            {
                ref var w = ref body.Wheels[i];
                var at = input.Position + fwd * (w.X + cog) + rgt * w.Y;
                if (input.WaterAt is { } waterAt) body.SetWater(i, waterAt(at, car.Surface));
                if (input.SnowAt is { } snowAt)
                {
                    var (top, loose, density) = snowAt(at, w.Surface);
                    if (top != w.Surface) body.SetSurface(i, top);
                    body.SetSnow(i, loose, density);
                }
            }
        }
        if (input.SnowAt == null && body.InSnow) body.ClearSnow();
        if (MathF.Abs(throttle) < 0.01f && speed <= StandstillSpeed && MathF.Abs(longitudinal) < 1e-3f)
            body.Halt();
        else
            body.Step(dt, steerAngle, longitudinal);
        float next = body.Vx;
        // Resistance may stop a car but not drag it backwards; and below a crawl with nothing driving it, it is
        // stopped, or it rolls on forever where the resistances stop being applied.
        if (MathF.Abs(throttle) < 0.01f
            && ((v != 0f && MathF.Sign(next) != MathF.Sign(v)) || MathF.Abs(next) < StandstillSpeed))
        {
            next = 0f;
            body.Halt();
        }
        float newSpeed = next;
        float demand = MathF.Min(2f, body.MaxDemand);

        // ── Where its wheels take it ────────────────────────────────────────────────────────────────
        float was = input.Heading;
        var forwardWas = new Vector3(MathF.Sin(was), 0f, MathF.Cos(was));
        var rightWas = new Vector3(MathF.Cos(was), 0f, -MathF.Sin(was));
        float newHeading = MathHelper.WrapAngle(was + body.TickYaw);
        var heading = new Vector3(MathF.Sin(newHeading), 0f, MathF.Cos(newHeading));
        var right = new Vector3(MathF.Cos(newHeading), 0f, -MathF.Sin(newHeading));
        var wanted = input.Position + forwardWas * body.TickForward + rightWas * body.TickRight;
        // Its own parts and occupants are not the road: a car would climb onto its own floor every tick.
        var scratch = _bodies;
        wanted.Y = Footing.GroundOn(world, wanted, int.MinValue, input.Aboard, scratch, out string ground);
        car.Surface = RoadSurfaces.IndexOf(ground);
        wanted = Vector3.Clamp(wanted, input.MapMin, input.MapMax);

        var output = new Output();
        // The last resort, when the brakes could not do it (a tile let go under it, or faster than the world is
        // built): held where it is, never driven onto ground that is not there.
        if (input.MayGo is { } mayGo && !mayGo(input.Position, wanted))
        {
            newSpeed = 0f;
            throttle = 0f;
            body.Halt();
            output.Held = true;
            wanted = input.Position;
        }

        // Hitting something stops it dead (stage 4 exchanges the momentum and damages it).
        var position = wanted;
        if (input.Size is { } size && Blocked(world, input, size, wanted, newHeading, out var struck))
        {
            float closing = MathF.Abs(newSpeed);
            var way = MathF.Sign(newSpeed) is var sign && sign != 0f ? heading * sign : heading;
            output.Struck = new ContactEvent(input.Self, struck.Id, wanted, -way, mass * closing, closing, 0f,
                                             string.IsNullOrEmpty(input.Surface) ? "Generic" : input.Surface, struck.Material,
                                             ContactPhase.Began);
            newSpeed = 0f;
            throttle = 0f;
            body.Halt();
            position = input.Position;
        }

        // On its wheels (docs/GEOMETRY.md 3.11): a ray down at each where the car now is, and the body on its
        // springs over them (docs/VEHICLE_PARTS.md stage 2), pitching, rolling and leaving the ground as they say.
        float pitch = 0f, roll = 0f;
        var geometry = world.Triangles;
        if (geometry != null && body.Wheels.Length > 0 && body.Wheels.Length <= 16)
        {
            int n = body.Wheels.Length;
            Span<Vector3> at = stackalloc Vector3[n];
            Span<float> along = stackalloc float[n], across = stackalloc float[n], met = stackalloc float[n];
            var contacts = car.Contacts ??= new WheelContact[n];
            var springs = car.Springs ??= new Suspension(body);
            body.LoadsGiven = true;
            float cog = body.Chassis.CentreOfGravityZ;
            // Put down afresh when it is new, or something other than its wheels moved it (a teleport).
            bool fresh = !springs.Settled || car.Left is not { } left
                         || Vector2.Distance(new(left.X, left.Z), new(input.Position.X, input.Position.Z)) > 1f
                         || MathF.Abs(left.Y - input.Position.Y) > 0.5f;
            for (int i = 0; i < n; i++)
            {
                ref var w = ref body.Wheels[i];
                along[i] = w.X + cog; across[i] = w.Y;
                at[i] = position + heading * along[i] + right * across[i];
                // Each ray from a step above where that wheel last met the ground, so a deck overhead is not it.
                at[i].Y = fresh ? position.Y : springs.Corners[i].Ground;
            }
            // The ground a car's wheels stand on: not its own parts, not who is aboard it.
            var mine = new BodyFilter(world, input.Self, input.Aboard);
            WheelRays.Contacts(geometry, ref mine, at, BodyConstants.StepHeight, contacts);
            var surfaces = car.WheelSurfaces ??= new byte[n];
            for (int i = 0; i < n; i++)
            {
                met[i] = contacts[i].Found ? contacts[i].Height : position.Y;
                surfaces[i] = contacts[i].Found ? RoadSurfaces.IndexOf(contacts[i].Material) : car.Surface;
            }
            if (fresh)
            {
                var (_, p, r) = WheelRays.Rest(contacts, along, across);
                springs.Settle(met, p, r);
            }
            else
            {
                float moved = Vector2.Distance(new(position.X, position.Z), new(input.Position.X, input.Position.Z));
                for (int i = 0; i < n; i++) met[i] = springs.Follow(i, met[i], moved);
            }
            springs.Step(dt, met, gravity, body.Ax, body.Ay);
            for (int i = 0; i < n; i++) body.Wheels[i].Load = springs.Corners[i].TyreForce;
            position.Y = springs.Z - cog * springs.Pitch;
            pitch = springs.Pitch;
            roll = springs.Roll;
        }
        car.Left = position;

        for (int i = 0; i < car.Wire.Length; i++)
        {
            ref var w = ref body.Wheels[i];
            // A steered wheel goes on the wire turned to the left of straight ahead; a fixed one is zero.
            car.Wire[i] = car.Springs is { Settled: true } sp
                ? WheelState.Encode(w.Load, w.AngularSpeed, w.SlipRatio, w.SlipAngle, w.Surface, w.Demand, w.Water,
                                    sp.Corners[i].Compression, sp.Corners[i].CompressionSpeed, swivel: -w.SteerAngle)
                : WheelState.Encode(w.Load, w.AngularSpeed, w.SlipRatio, w.SlipAngle, w.Surface, w.Demand, w.Water,
                                    swivel: -w.SteerAngle);
        }

        // Pitch about the car's own right, nose up positive; roll about its own forward, right side up. A
        // positive pitch in CreateFromYawPitchRoll tips the nose down, so the nose-up pitch goes in negated.
        output.Position = position;
        output.Rotation = Quaternion.CreateFromYawPitchRoll(newHeading, -pitch, roll);
        output.Velocity = heading * newSpeed + right * (newSpeed == 0f ? 0f : body.Vy);
        output.State = new VehicleState
        {
            Speed = newSpeed,
            Heading = newHeading,
            YawRate = dt > 0f ? body.TickYaw / dt : 0f,
            LongitudinalAcceleration = dt > 0f ? (newSpeed - v) / dt : 0f,
            LateralAcceleration = newSpeed * (dt > 0f ? body.TickYaw / dt : 0f),
            Steer = input.Steer,
            Throttle = throttle,
            Brake = brake,
            Gear = gear,
            Rpm = rpm,
            Clutch = 1f,
            LoadTorqueNm = MathF.Abs(throttle) > 0f && tractive > 0f
                ? MathF.Abs(throttle) * torque
                : -EngineBrakingTorque(engine, throttle, rpm),
            TyreDemand = demand,
            Wheels = car.Wire,
        };
        return output;
    }

    private readonly List<PhysicsBody> _bodies = new(32);

    /// <summary>What a closed throttle holds the crank back with at <paramref name="rpm"/>, Nm: a share of the
    /// peak torque, in proportion to the revs. Stage 6 gives the server the engine's own friction instead.</summary>
    private static float EngineBrakingTorque(EngineMechanics engine, float throttle, float rpm)
        => (1f - MathF.Abs(throttle)) * engine.PeakTorqueNm * EngineBrakingFraction * (rpm / MathF.Max(1f, engine.RedlineRpm));

    /// <summary>
    /// The gear a driver would be in at this speed: the lowest not yet past the upshift. The client's engine
    /// processor has the same rule, written twice on purpose: it must reach the answer from the speed alone.
    /// Keep the two in step.
    /// </summary>
    public static int SelectGear(Gearbox gb, float speed)
    {
        for (int g = 1; g <= gb.TopGear; g++)
            if (gb.RpmFor(speed, g) <= gb.UpshiftRpm) return g;
        return gb.TopGear;
    }

    /// <summary>
    /// How much of its peak torque an engine is making at this speed, 0..1: a shallow curve about the engine's
    /// peak, falling away toward the redline. Not a dyno sheet: stage 6 takes the engine's own mean torque.
    /// </summary>
    public static float TorqueFraction(float rpm, EngineMechanics e)
    {
        if (rpm <= e.IdleRpm) return 0.55f;
        if (rpm >= e.RedlineRpm) return 0.35f;
        float peak = Math.Clamp(e.PeakTorqueRpm, e.IdleRpm + 1f, e.RedlineRpm - 1f);
        if (rpm <= peak)
        {
            float t = (rpm - e.IdleRpm) / (peak - e.IdleRpm);
            return 0.55f + 0.45f * t;
        }
        float f = (rpm - peak) / (e.RedlineRpm - peak);
        return 1.0f - 0.65f * f * f;
    }

    /// <summary>
    /// Whether the car would be inside something solid at a proposed position, and what. Sampled at the nose,
    /// middle and tail, because a car is long; its own parts and occupants are not obstacles. Every solid is
    /// met as a box, those the triangles hold too (stage 4 meets them as triangles with the car as a mesh).
    /// </summary>
    private bool Blocked(IPhysicsWorld world, in Input input, Vector3 size, Vector3 position, float heading, out PhysicsBody struck)
    {
        struck = default;
        float radius = MathF.Max(0.3f, MathF.Min(size.X, size.Z) * 0.5f);
        // Lifted clear of the floor, as the player's check is, or the car is blocked by its own road.
        float clearance = MathF.Min(GroundClearance, size.Y * 0.5f);
        float height = MathF.Max(0.3f, size.Y - clearance);
        var forward = new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading));
        float reach = MathF.Max(0f, size.Z * 0.5f - radius);
        var skip = new BodyFilter { Own = input.Self, Ignore = input.Aboard is { Count: > 0 } ? input.Aboard : null };

        Span<float> samples = stackalloc float[] { reach, 0f, -reach };
        foreach (float along in samples)
        {
            var at = position + forward * along;
            var centre = at + new Vector3(0f, clearance + height * 0.5f, 0f);
            world.Boxes(at, radius + 3f, _bodies);
            foreach (var other in _bodies)
            {
                if (skip.Ignores(other.Id)) continue;
                var local = Vector3.Transform(centre - other.Centre, Matrix4x4.CreateFromQuaternion(Quaternion.Inverse(other.Rotation)));
                if (GeometryUtils.AABBIntersectsCylinder(-other.Size / 2f, other.Size / 2f, local, radius, height))
                {
                    struck = other;
                    return true;
                }
            }
        }
        return false;
    }
}
