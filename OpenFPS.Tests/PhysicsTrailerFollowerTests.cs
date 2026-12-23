using System.Numerics;
using System.Reflection;
using OpenFPS.Geometry;
using OpenFPS.Physics;

namespace OpenFPS.Tests;

/// <summary>
/// The trailer follower's motion law (docs/TRAILER.md section 2 and stage 1): straight lines, steady
/// circles at the offtracking table's radii, the minimum radius, reverse divergence and the ±90 degree
/// clamp, reset at a pose, a 1/30 s step against a 1/3000 s reference along a city turn, and
/// bit-identical repeated runs with no static state.
/// </summary>
public class PhysicsTrailerFollowerTests
{
    private const float Dt = 1f / 30f;

    private static Vector3 Forward(float heading) => new(MathF.Sin(heading), 0f, MathF.Cos(heading));
    private static Vector3 Right(float heading) => new(MathF.Cos(heading), 0f, -MathF.Sin(heading));

    private static void Near(float expected, float actual, float tolerance, string what)
        => Assert.True(MathF.Abs(expected - actual) <= tolerance, $"{what}: {actual:F6} is not {expected:F6} within {tolerance}");

    private static void Near(Vector3 expected, Vector3 actual, float tolerance, string what)
        => Assert.True(Vector3.Distance(expected, actual) <= tolerance, $"{what}: {actual} is not {expected} within {tolerance}");

    private static void BitEqual(float a, float b, string what)
        => Assert.Equal(BitConverter.SingleToInt32Bits(a), BitConverter.SingleToInt32Bits(b));

    private static void BitEqual(TrailerPose a, TrailerPose b)
    {
        BitEqual(a.Heading, b.Heading, "heading");
        Assert.Equal(a.Jackknifed, b.Jackknifed);
        BitEqual(a.Kingpin.X, b.Kingpin.X, "kingpin x");
        BitEqual(a.Kingpin.Y, b.Kingpin.Y, "kingpin y");
        BitEqual(a.Kingpin.Z, b.Kingpin.Z, "kingpin z");
        BitEqual(a.Centre.X, b.Centre.X, "centre x");
        BitEqual(a.Centre.Y, b.Centre.Y, "centre y");
        BitEqual(a.Centre.Z, b.Centre.Z, "centre z");
        BitEqual(a.CentreVelocity.X, b.CentreVelocity.X, "centre velocity x");
        BitEqual(a.CentreVelocity.Y, b.CentreVelocity.Y, "centre velocity y");
        BitEqual(a.CentreVelocity.Z, b.CentreVelocity.Z, "centre velocity z");
        BitEqual(a.TandemCentre.X, b.TandemCentre.X, "tandem x");
        BitEqual(a.TandemCentre.Y, b.TandemCentre.Y, "tandem y");
        BitEqual(a.TandemCentre.Z, b.TandemCentre.Z, "tandem z");
        BitEqual(a.TandemForwardSpeed, b.TandemForwardSpeed, "tandem forward speed");
        BitEqual(a.WheelSpinRadPerSec, b.WheelSpinRadPerSec, "wheel spin");
        BitEqual(a.FrontLeftWheel.X, b.FrontLeftWheel.X, "front left x");
        BitEqual(a.FrontRightWheel.Z, b.FrontRightWheel.Z, "front right z");
        BitEqual(a.RearLeftWheel.Y, b.RearLeftWheel.Y, "rear left y");
        BitEqual(a.RearRightWheel.X, b.RearRightWheel.X, "rear right x");
    }

    /// <summary>A tractor driving a steady right turn: the drive-tandem centre runs at
    /// <paramref name="radiusMetres"/> round the origin at <paramref name="speedMetresPerSecond"/>.</summary>
    private static (TractorPose Pose, Vector3 Velocity, float YawRate) CircleTractor(float radiusMetres, float speedMetresPerSecond, float seconds)
    {
        float yawRate = speedMetresPerSecond / radiusMetres;
        float heading = yawRate * seconds;
        var forward = Forward(heading);
        var right = Right(heading);
        Vector3 tandem = -radiusMetres * right;
        Vector3 position = tandem - TrailerGeometry.TractorTandemCentreZ * forward;
        Vector3 velocity = speedMetresPerSecond * forward - TrailerGeometry.TractorTandemCentreZ * yawRate * right;
        return (new TractorPose(position, heading), velocity, yawRate);
    }

    /// <summary>Two seconds straight north, a right turn at 18 m radius, then straight on, ending at 9 s:
    /// every segment boundary lands on a 1/30 s and a 1/3000 s tick.</summary>
    private static (TractorPose Pose, Vector3 Velocity, float YawRate) CityTractor(float seconds)
    {
        const float speed = 6f, turnRadius = 18f, turnStart = 2f, turnEnd = 6.5f;
        float yawRate = speed / turnRadius;
        float heading, yaw;
        Vector3 tandem;
        if (seconds <= turnStart)
        {
            heading = 0f;
            yaw = 0f;
            tandem = new Vector3(0f, 0f, speed * seconds);
        }
        else if (seconds <= turnEnd)
        {
            heading = yawRate * (seconds - turnStart);
            yaw = yawRate;
            tandem = new Vector3(turnRadius - turnRadius * MathF.Cos(heading), 0f,
                                 speed * turnStart + turnRadius * MathF.Sin(heading));
        }
        else
        {
            heading = yawRate * (turnEnd - turnStart);
            yaw = 0f;
            Vector3 atEnd = new(turnRadius - turnRadius * MathF.Cos(heading), 0f,
                                speed * turnStart + turnRadius * MathF.Sin(heading));
            tandem = atEnd + speed * (seconds - turnEnd) * Forward(heading);
        }
        var forward = Forward(heading);
        var right = Right(heading);
        Vector3 position = tandem - TrailerGeometry.TractorTandemCentreZ * forward;
        Vector3 velocity = speed * forward - TrailerGeometry.TractorTandemCentreZ * yaw * right;
        return (new TractorPose(position, heading), velocity, yaw);
    }

    private static TrailerPose RunCityTurn(TrailerFollower follower, float dt)
    {
        var state = default(TrailerFollowerState);
        var start = CityTractor(0f);
        follower.Reset(ref state, start.Pose);
        TrailerPose pose = default;
        int steps = (int)MathF.Round(9f / dt);
        for (int i = 1; i <= steps; i++)
        {
            var (tractor, velocity, yawRate) = CityTractor(i * dt);
            pose = follower.Step(ref state, tractor, velocity, yawRate, dt);
        }
        return pose;
    }

    [Fact]
    public void StraightLineStaysStraightAndOutputsFollowTheGeometry()
    {
        var follower = new TrailerFollower();
        float heading = 0.7f;
        const float speed = 12f;
        var forward = Forward(heading);
        var right = Right(heading);
        Vector3 startPosition = new(5f, 0.3f, -3f);
        var state = default(TrailerFollowerState);
        var pose = follower.Reset(ref state, new TractorPose(startPosition, heading));
        float spin = speed / TrailerGeometry.TyreUnloadedRadiusMetres;
        for (int i = 1; i <= 300; i++)
        {
            float t = i * Dt;
            var tractor = new TractorPose(startPosition + forward * (speed * t), heading);
            var velocity = forward * speed;
            pose = follower.Step(ref state, tractor, velocity, 0f, Dt);
            float articulation = MathHelper.WrapAngle(state.Heading - heading);
            Assert.True(MathF.Abs(articulation) < 1e-4f, $"straight line drifted by {articulation} rad on step {i}");
            Assert.False(pose.Jackknifed);
            Assert.False(state.Jackknifed);
        }
        var trailerForward = Forward(state.Heading);
        var trailerRight = Right(state.Heading);
        Vector3 kingpin = pose.Kingpin;
        Near(startPosition + forward * (speed * 300 * Dt) + TrailerGeometry.TractorKingpinZ * forward, kingpin, 1e-3f, "kingpin");
        Near(kingpin - TrailerGeometry.BodyCentreBehindKingpinMetres * trailerForward, pose.Centre, 1e-4f, "centre");
        Near(kingpin - TrailerGeometry.KingpinToTandemMetres * trailerForward, pose.TandemCentre, 1e-4f, "tandem");
        Near(forward * speed, pose.CentreVelocity, 1e-3f, "centre velocity");
        Near(spin, pose.WheelSpinRadPerSec, 1e-2f, "wheel spin");
        Near(speed, pose.TandemForwardSpeed, 1e-3f, "tandem forward speed");
        float halfTrack = 0.5f * TrailerGeometry.WheelTrackMetres;
        Vector3 centre = pose.Centre;
        Near(centre + TrailerGeometry.TandemAxleForwardZ * trailerForward - halfTrack * trailerRight, pose.FrontLeftWheel, 1e-4f, "front left wheel");
        Near(centre + TrailerGeometry.TandemAxleForwardZ * trailerForward + halfTrack * trailerRight, pose.FrontRightWheel, 1e-4f, "front right wheel");
        Near(centre + TrailerGeometry.TandemAxleRearZ * trailerForward - halfTrack * trailerRight, pose.RearLeftWheel, 1e-4f, "rear left wheel");
        Near(centre + TrailerGeometry.TandemAxleRearZ * trailerForward + halfTrack * trailerRight, pose.RearRightWheel, 1e-4f, "rear right wheel");
    }

    [Fact]
    public void SteadyCirclesSettleToTheOfftrackingTable()
    {
        var follower = new TrailerFollower();
        float[] radii = { 12f, 15f, 20f, 25f };
        float[] tableTandemRadius = { 3.508f, 9.660f, 16.380f, 22.211f };
        float[] tableOfftracking = { 8.492f, 5.340f, 3.620f, 2.789f };
        float[] tableArticulationDegrees = { 71.2f, 48.5f, 34.0f, 26.5f };
        const float speed = 10f;
        for (int i = 0; i < radii.Length; i++)
        {
            float radius = radii[i];
            var state = default(TrailerFollowerState);
            var start = CircleTractor(radius, speed, 0f);
            follower.Reset(ref state, start.Pose);
            TrailerPose pose = default;
            float endHeading = 0f;
            for (int step = 1; step <= 1800; step++)
            {
                var (tractor, velocity, yawRate) = CircleTractor(radius, speed, step * Dt);
                pose = follower.Step(ref state, tractor, velocity, yawRate, Dt);
                endHeading = tractor.Heading;
            }
            float tandemRadius = MathF.Sqrt(pose.TandemCentre.X * pose.TandemCentre.X + pose.TandemCentre.Z * pose.TandemCentre.Z);
            float offtracking = radius - tandemRadius;
            float articulationDegrees = MathF.Abs(MathHelper.WrapAngle(state.Heading - endHeading)) * 180f / MathF.PI;
            Assert.False(state.Jackknifed);
            Near(tableTandemRadius[i], tandemRadius, 0.02f, $"R_Q at R={radius}");
            Near(tableOfftracking[i], offtracking, 0.02f, $"offtracking at R={radius}");
            Near(tableArticulationDegrees[i], articulationDegrees, 0.1f, $"articulation at R={radius}");
        }
    }

    [Fact]
    public void AtTheMinimumRadiusTheTandemRadiusGoesToZero()
    {
        var follower = new TrailerFollower();
        float radius = TrailerGeometry.MinTandemRadiusMetres;
        double minimum = Math.Sqrt((double)TrailerGeometry.KingpinToTandemMetres * TrailerGeometry.KingpinToTandemMetres
                                   - (double)TrailerGeometry.TractorKingpinLeadMetres * TrailerGeometry.TractorKingpinLeadMetres);
        Near((float)minimum, radius, 1e-4f, "minimum radius formula");
        const float speed = 10f;
        var state = default(TrailerFollowerState);
        var start = CircleTractor(radius, speed, 0f);
        follower.Reset(ref state, start.Pose);
        TrailerPose pose = default;
        float endHeading = 0f;
        for (int step = 1; step <= 36000; step++)
        {
            var (tractor, velocity, yawRate) = CircleTractor(radius, speed, step * Dt);
            pose = follower.Step(ref state, tractor, velocity, yawRate, Dt);
            endHeading = tractor.Heading;
        }
        float tandemRadius = MathF.Sqrt(pose.TandemCentre.X * pose.TandemCentre.X + pose.TandemCentre.Z * pose.TandemCentre.Z);
        float articulationDegrees = MathF.Abs(MathHelper.WrapAngle(state.Heading - endHeading)) * 180f / MathF.PI;
        Assert.False(state.Jackknifed);
        Assert.True(tandemRadius < 0.1f, $"trailer tandem radius {tandemRadius:F4} m at R={radius:F4} m");
        Assert.InRange(articulationDegrees, 87.5f, 88.5f);
    }

    [Fact]
    public void StraightReverseDivergesAtTheWheelbaseRateAndReachesTheClamp()
    {
        var follower = new TrailerFollower();
        const float speed = -8f;
        const float initialOffset = 0.01f;
        var state = default(TrailerFollowerState);
        var start = new TractorPose(Vector3.Zero, 0f);
        follower.Reset(ref state, start);
        TrailerPose pose = default;
        state.Heading = initialOffset;
        float measuredOffset = 0f;
        float clampTime = -1f;
        float clampHeading = 0f;
        for (int step = 1; step <= 600; step++)
        {
            float t = step * Dt;
            var tractor = new TractorPose(new Vector3(0f, 0f, speed * t), 0f);
            pose = follower.Step(ref state, tractor, new Vector3(0f, 0f, speed), 0f, Dt);
            if (step == 60) measuredOffset = MathF.Abs(MathHelper.WrapAngle(state.Heading));
            if (state.Jackknifed)
            {
                clampTime = t;
                clampHeading = state.Heading;
                break;
            }
        }
        float growthRate = MathF.Log(measuredOffset / initialOffset) / 2f;
        float expectedRate = MathF.Abs(speed) / TrailerGeometry.KingpinToTandemMetres;
        float eFoldSeconds = 1f / growthRate;
        Near(expectedRate, growthRate, expectedRate * 0.01f, "reverse growth rate");
        Near(TrailerGeometry.KingpinToTandemMetres / MathF.Abs(speed), eFoldSeconds, 0.02f, "reverse e-fold time");
        Assert.True(state.Jackknifed, "straight reverse never reached the articulation clamp");
        Assert.True(pose.Jackknifed);
        Near(TrailerGeometry.MaxArticulationRad, MathF.Abs(MathHelper.WrapAngle(clampHeading)), 1e-4f, "clamp articulation");
        float headingAtClamp = state.Heading;
        var after = follower.Step(ref state, new TractorPose(new Vector3(0f, 0f, speed * (clampTime + Dt)), 0f),
                                 new Vector3(0f, 0f, speed), 0f, Dt);
        Assert.True(state.Jackknifed);
        Assert.Equal(headingAtClamp, state.Heading);
        Assert.Equal(headingAtClamp, after.Heading);
    }

    [Fact]
    public void ResetAlignsBehindTheTractorAtAnyPose()
    {
        var follower = new TrailerFollower();
        float[] headings = { 0f, 0.7f, -2.1f, 3.5f, -4.2f };
        Vector3[] positions = { new(3f, 1.5f, -7f), new(-5f, 0f, 2f) };
        foreach (var heading in headings)
        {
            foreach (var position in positions)
            {
                var state = new TrailerFollowerState { Heading = 2f, Jackknifed = true, PreviousKingpin = new Vector3(9f, 9f, 9f) };
                var pose = follower.Reset(ref state, new TractorPose(position, heading));
                float wrapped = MathHelper.WrapAngle(heading);
                Near(wrapped, state.Heading, 1e-6f, "state heading");
                Near(wrapped, pose.Heading, 1e-6f, "pose heading");
                Assert.False(state.Jackknifed);
                Assert.False(pose.Jackknifed);
                var forward = Forward(heading);
                var right = Right(heading);
                Near(position + TrailerGeometry.TractorKingpinZ * forward, pose.Kingpin, 1e-4f, "reset kingpin");
                Near(position + (TrailerGeometry.TractorKingpinZ - TrailerGeometry.BodyCentreBehindKingpinMetres) * forward,
                     pose.Centre, 1e-4f, "reset centre");
                Near(position + (TrailerGeometry.TractorKingpinZ - TrailerGeometry.KingpinToTandemMetres) * forward,
                     pose.TandemCentre, 1e-4f, "reset tandem");
                Near(Vector3.Zero, pose.CentreVelocity, 1e-6f, "reset velocity");
                Near(0f, pose.WheelSpinRadPerSec, 1e-6f, "reset spin");
                float halfTrack = 0.5f * TrailerGeometry.WheelTrackMetres;
                Vector3 centre = pose.Centre;
                Near(centre + TrailerGeometry.TandemAxleForwardZ * forward - halfTrack * right, pose.FrontLeftWheel, 1e-4f, "reset front left");
                Near(centre + TrailerGeometry.TandemAxleForwardZ * forward + halfTrack * right, pose.FrontRightWheel, 1e-4f, "reset front right");
                Near(centre + TrailerGeometry.TandemAxleRearZ * forward - halfTrack * right, pose.RearLeftWheel, 1e-4f, "reset rear left");
                Near(centre + TrailerGeometry.TandemAxleRearZ * forward + halfTrack * right, pose.RearRightWheel, 1e-4f, "reset rear right");
            }
        }
    }

    [Fact]
    public void TheOneThirtiethStepMatchesAFineReferenceOnACityTurn()
    {
        var coarse = RunCityTurn(new TrailerFollower(), Dt);
        var fine = RunCityTurn(new TrailerFollower(), 1f / 3000f);
        Assert.False(coarse.Jackknifed);
        Assert.False(fine.Jackknifed);
        float difference = MathF.Abs(MathHelper.WrapAngle(coarse.Heading - fine.Heading));
        Assert.True(difference < 2e-3f, $"1/30 s heading differs from 1/3000 s by {difference} rad ({difference * 180f / MathF.PI} deg)");
        Near(fine.Centre, coarse.Centre, 5e-3f, "city turn centre");
        Near(fine.WheelSpinRadPerSec, coarse.WheelSpinRadPerSec, 5e-2f, "city turn wheel spin");
    }

    /// <summary>Straight-line drive/brake/drive profile for the hitch lash: steady 10 m/s, brake at
    /// -2 m/s², steady again, drive at +2 m/s². Position is the exact integral of the speed.</summary>
    private static (TractorPose Pose, Vector3 Velocity) LashTractor(float t)
    {
        float speed, z;
        if (t < 1f) { speed = 10f; z = 10f * t; }
        else if (t < 1.5f) { float u = t - 1f; speed = 10f + 2f * u; z = 10f + 10f * u + u * u; }
        else if (t < 2.5f) { float u = t - 1.5f; speed = 11f - 2f * u; z = 15.25f + 11f * u - u * u; }
        else if (t < 3f) { float u = t - 2.5f; speed = 9f; z = 25.25f + 9f * u; }
        else { float u = t - 3f; speed = 9f + 2f * u; z = 29.75f + 9f * u + u * u; }
        return (new TractorPose(new Vector3(0f, 0f, z), 0f), new Vector3(0f, 0f, speed));
    }

    [Fact]
    public void TheHitchDeadbandTakesUpOnAReversalAndNotInSteadyDrive()
    {
        var follower = new TrailerFollower();
        var state = default(TrailerFollowerState);
        var start = LashTractor(0f);
        follower.Reset(ref state, start.Pose);
        var takes = new List<(float T, float Speed, float Offset, float Angle)>();
        for (int i = 1; i <= 120; i++)
        {
            float t = i * Dt;
            var (pose, vel) = LashTractor(t);
            var trailer = follower.Step(ref state, pose, vel, 0f, Dt);
            if (trailer.LashTakenUp) takes.Add((t, trailer.LashTakeUpSpeed, trailer.LashOffsetMetres, trailer.LashAngleRadians));
        }
        Assert.Equal(2, takes.Count);
        Assert.InRange(takes[0].T, 1.5f, 2.5f); // drive to brake
        Assert.InRange(takes[1].T, 3f, 4f);     // brake to drive
        Assert.True(takes[0].Speed > 0f && takes[1].Speed > 0f, "a reversal took up the lash at zero speed");
        Assert.Equal(-HitchLashState.AlongMetres, takes[0].Offset, 6);
        Assert.Equal(-HitchLashState.AngleRadians, takes[0].Angle, 6);
        Assert.Equal(HitchLashState.AlongMetres, takes[1].Offset, 6);
        Assert.Equal(HitchLashState.AngleRadians, takes[1].Angle, 6);
        Assert.Equal(HitchLashState.AlongMetres, state.Lash.OffsetMetres, 6);
        Assert.Equal(1, state.Lash.Side);

        // A second run over the same inputs gives the same lash state bit for bit.
        var again = new TrailerFollower();
        var other = default(TrailerFollowerState);
        again.Reset(ref other, start.Pose);
        for (int i = 1; i <= 120; i++)
        {
            var (pose, vel) = LashTractor(i * Dt);
            again.Step(ref other, pose, vel, 0f, Dt);
        }
        Assert.Equal(state.Lash.Side, other.Lash.Side);
        BitEqual(state.Lash.OffsetMetres, other.Lash.OffsetMetres, "lash offset");
        BitEqual(state.Lash.AngleRadiansNow, other.Lash.AngleRadiansNow, "lash angle");
        BitEqual(state.Lash.ForwardAccel, other.Lash.ForwardAccel, "lash accel");
        BitEqual(state.Lash.LastForwardSpeed, other.Lash.LastForwardSpeed, "lash speed");
    }

    [Fact]
    public void RepeatedRunsAreBitIdenticalAndTheFollowerHasNoStaticState()
    {
        var first = RunCityTurn(new TrailerFollower(), Dt);
        var second = RunCityTurn(new TrailerFollower(), Dt);
        BitEqual(first, second);

        var follower = new TrailerFollower();
        var a = default(TrailerFollowerState);
        var b = default(TrailerFollowerState);
        var start = CityTractor(0f);
        follower.Reset(ref a, start.Pose);
        follower.Reset(ref b, start.Pose);
        TrailerPose poseA = default, poseB = default;
        for (int i = 1; i <= 270; i++)
        {
            var (tractor, velocity, yawRate) = CityTractor(i * Dt);
            poseA = follower.Step(ref a, tractor, velocity, yawRate, Dt);
            poseB = follower.Step(ref b, tractor, velocity, yawRate, Dt);
            BitEqual(poseA, poseB);
        }

        var mutableStatics = typeof(TrailerFollower)
            .GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Where(f => !f.IsLiteral)
            .ToList();
        Assert.Empty(mutableStatics);
        Assert.Empty(typeof(TrailerFollower).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));
    }
}
