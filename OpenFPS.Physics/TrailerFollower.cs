using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Physics;

/// <summary>
/// The tractor pose the follower is given at the end of its tick: body origin on the road and heading
/// in radians clockwise from north (forward is sin, cos in east and north).
/// </summary>
public readonly record struct TractorPose(Vector3 Position, float Heading);

/// <summary>
/// A trailer follower's state for one tractor and trailer pair: the trailer heading, the jackknife
/// flag, and the kingpin point at the previous step. Kept in the host's map state, never static.
/// </summary>
public struct TrailerFollowerState
{
    /// <summary>Radians clockwise from north; wrapped to (-pi, pi].</summary>
    public float Heading;
    /// <summary>Whether the ±90 degree articulation clamp was reached; Reset clears it.</summary>
    public bool Jackknifed;
    /// <summary>The kingpin point at the end of the previous step, in world space.</summary>
    public Vector3 PreviousKingpin;
    /// <summary>The fifth-wheel deadband state; does not move the pose in this stage.</summary>
    public HitchLashState Lash;
}

/// <summary>
/// What one follower step leaves: the trailer heading, its body centre and velocity, tandem centre,
/// four wheel positions and wheel spin rate, and the jackknife flag.
/// </summary>
public struct TrailerPose
{
    public float Heading;
    public bool Jackknifed;
    public Vector3 Kingpin;
    public Vector3 Centre;
    public Vector3 CentreVelocity;
    public Vector3 TandemCentre;
    /// <summary>K_dot . f(phi), the trailer tandem's forward speed, m/s.</summary>
    public float TandemForwardSpeed;
    /// <summary>K_dot . f(phi) / unloaded tyre radius, rad/s, forward positive.</summary>
    public float WheelSpinRadPerSec;
    /// <summary>Wheel contact positions on the road, forward tandem axle first, left then right.</summary>
    public Vector3 FrontLeftWheel, FrontRightWheel, RearLeftWheel, RearRightWheel;
    /// <summary>Where the fifth-wheel slack sits this step, metres and radians.</summary>
    public float LashOffsetMetres, LashAngleRadians;
    /// <summary>Whether the slack reached the opposite stop this step, and at what speed.</summary>
    public bool LashTakenUp;
    public float LashTakeUpSpeed;
}

/// <summary>
/// The no-slip trailer follower of docs/TRAILER.md section 2: advances the trailer heading from the
/// tractor kingpin's actual motion over a tick. The step is stepped after the tractor, so the pose is
/// the tractor's end-of-tick pose and the previous kingpin point in the state is the start of its
/// path. Midpoint integration with a fixed substep count makes it deterministic, with no clock, thread
/// or CPU count read and no static or locked state.
/// </summary>
public sealed class TrailerFollower
{
    /// <summary>Substeps per tick, chosen in code so a 1/30 s step cannot depend on the machine.</summary>
    public const int Substeps = 8;

    /// <summary>
    /// Aligns the trailer straight behind the tractor at a pose (phi = theta, not jackknifed, previous
    /// kingpin set), for spawn and teleport; returns the aligned pose with zero speed.
    /// </summary>
    public TrailerPose Reset(ref TrailerFollowerState state, in TractorPose tractor)
    {
        state.Heading = MathHelper.WrapAngle(tractor.Heading);
        state.Jackknifed = false;
        state.PreviousKingpin = KingpinOf(tractor);
        state.Lash = default;
        return PoseOf(state.Heading, state.Jackknifed, state.PreviousKingpin, Vector3.Zero);
    }

    /// <summary>
    /// Advances the trailer heading over one tick from the tractor's end-of-tick pose, its body-origin
    /// velocity and its yaw rate. The kingpin's path over the tick is reconstructed with the tractor's
    /// constant body velocity and yaw rate, anchored to the actual previous and current kingpin points,
    /// and phi is integrated with explicit midpoint substeps. Reaching ±90 degrees of articulation sets
    /// Jackknifed, clamps the pose at the limit and stops further articulation.
    /// </summary>
    public TrailerPose Step(ref TrailerFollowerState state, in TractorPose tractor, Vector3 tractorVelocity,
                            float tractorYawRate, float dt)
    {
        float thetaEnd = tractor.Heading;
        Vector3 kingpin = KingpinOf(tractor);
        Vector3 previous = state.PreviousKingpin;
        Vector3 kingpinDot;
        float phi = state.Heading;

        if (dt > 0f)
        {
            var forwardEnd = Forward(thetaEnd);
            var rightEnd = Right(thetaEnd);
            float forward = Vector3.Dot(tractorVelocity, forwardEnd);
            float rightward = Vector3.Dot(tractorVelocity, rightEnd);
            float lateral = rightward + TrailerGeometry.TractorKingpinZ * tractorYawRate;

            // The kingpin's velocity turns with the tractor heading through the tick; the average over
            // the tick is the rotating body-frame vector times the sinc of the half turn.
            float midHeading = thetaEnd - 0.5f * tractorYawRate * dt;
            float halfTurn = 0.5f * tractorYawRate * dt;
            float sinc = MathF.Abs(halfTurn) < 1e-4f ? 1f - halfTurn * halfTurn / 6f : MathF.Sin(halfTurn) / halfTurn;
            Vector3 average = sinc * (forward * Forward(midHeading) + lateral * Right(midHeading));
            average.Y = tractorVelocity.Y;

            // Anchor the path's net displacement to the actual kingpin motion, so the follower follows
            // the server's poses and not a slightly different extrapolation.
            Vector3 correction = (kingpin - previous) / dt - average;

            Vector3 VelocityAt(float seconds)
            {
                float heading = thetaEnd + tractorYawRate * (seconds - dt);
                var at = new Vector3(forward * MathF.Sin(heading) + lateral * MathF.Cos(heading),
                                     tractorVelocity.Y,
                                     forward * MathF.Cos(heading) - lateral * MathF.Sin(heading));
                return at + correction;
            }

            if (!state.Jackknifed)
            {
                float h = dt / Substeps;
                bool hit = false;
                for (int substep = 0; substep < Substeps; substep++)
                {
                    float t0 = substep * h;
                    float k1 = Vector3.Dot(VelocityAt(t0), Right(phi)) / TrailerGeometry.KingpinToTandemMetres;
                    float phiMid = phi + 0.5f * h * k1;
                    float k2 = Vector3.Dot(VelocityAt(t0 + 0.5f * h), Right(phiMid)) / TrailerGeometry.KingpinToTandemMetres;
                    float next = MathHelper.WrapAngle(phi + h * k2);
                    float thetaSubstep = thetaEnd + tractorYawRate * (t0 + h - dt);
                    float articulation = MathHelper.WrapAngle(next - thetaSubstep);
                    if (MathF.Abs(articulation) >= TrailerGeometry.MaxArticulationRad)
                    {
                        phi = MathHelper.WrapAngle(thetaSubstep + MathF.CopySign(TrailerGeometry.MaxArticulationRad, articulation));
                        hit = true;
                        break;
                    }
                    phi = next;
                }
                if (hit)
                {
                    float articulation = MathHelper.WrapAngle(phi - thetaEnd);
                    if (MathF.Abs(articulation) > TrailerGeometry.MaxArticulationRad)
                        phi = MathHelper.WrapAngle(thetaEnd + MathF.CopySign(TrailerGeometry.MaxArticulationRad, articulation));
                    state.Jackknifed = true;
                }
                state.Heading = phi;
            }
            kingpinDot = VelocityAt(dt);
        }
        else
        {
            kingpinDot = tractorVelocity + TrailerGeometry.TractorKingpinZ * tractorYawRate * Right(thetaEnd);
        }

        state.PreviousKingpin = kingpin;
        float forwardSpeed = Vector3.Dot(tractorVelocity, Forward(thetaEnd));
        bool taken = HitchLash.Update(ref state.Lash, forwardSpeed, dt, out var takeUp);
        var pose = PoseOf(state.Heading, state.Jackknifed, kingpin, kingpinDot);
        pose.LashOffsetMetres = state.Lash.OffsetMetres;
        pose.LashAngleRadians = state.Lash.AngleRadiansNow;
        pose.LashTakenUp = taken;
        pose.LashTakeUpSpeed = taken ? takeUp.SpeedMetresPerSecond : 0f;
        return pose;
    }

    private TrailerPose PoseOf(float heading, bool jackknifed, Vector3 kingpin, Vector3 kingpinDot)
    {
        var forward = Forward(heading);
        var right = Right(heading);
        float phiDot = Vector3.Dot(kingpinDot, right) / TrailerGeometry.KingpinToTandemMetres;
        Vector3 centre = kingpin - TrailerGeometry.BodyCentreBehindKingpinMetres * forward;
        Vector3 tandem = kingpin - TrailerGeometry.KingpinToTandemMetres * forward;
        float tandemForward = Vector3.Dot(kingpinDot, forward);
        float halfTrack = 0.5f * TrailerGeometry.WheelTrackMetres;
        Vector3 wheelForward = TrailerGeometry.TandemAxleForwardZ * forward;
        Vector3 wheelRear = TrailerGeometry.TandemAxleRearZ * forward;
        Vector3 left = -halfTrack * right;
        Vector3 rightSide = halfTrack * right;
        return new TrailerPose
        {
            Heading = heading,
            Jackknifed = jackknifed,
            Kingpin = kingpin,
            Centre = centre,
            CentreVelocity = kingpinDot - TrailerGeometry.BodyCentreBehindKingpinMetres * phiDot * right,
            TandemCentre = tandem,
            TandemForwardSpeed = tandemForward,
            WheelSpinRadPerSec = tandemForward / TrailerGeometry.TyreUnloadedRadiusMetres,
            FrontLeftWheel = centre + wheelForward + left,
            FrontRightWheel = centre + wheelForward + rightSide,
            RearLeftWheel = centre + wheelRear + left,
            RearRightWheel = centre + wheelRear + rightSide,
        };
    }

    private Vector3 KingpinOf(in TractorPose tractor)
        => tractor.Position + TrailerGeometry.TractorKingpinZ * Forward(tractor.Heading);

    private Vector3 Forward(float heading) => new(MathF.Sin(heading), 0f, MathF.Cos(heading));

    private Vector3 Right(float heading) => new(MathF.Cos(heading), 0f, -MathF.Sin(heading));
}
