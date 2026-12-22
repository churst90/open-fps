using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Sound;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The trailer's wheels (docs/TRAILER.md sections 1 and 5, stage 8): two dual axles where the follower puts
/// them, duals and Budd wheels as the tractor's drive tandem has them.
/// </summary>
public class TrailerWheelsTests
{
    [Fact]
    public void The_trailer_wheels_are_two_dual_axles_where_the_follower_puts_them()
    {
        var f = TrailerPicture.Figures;
        var fits = TrailerWheels.Of();
        Assert.Equal(4, fits.Length);
        float halfTrack = TrailerGeometry.WheelTrackMetres / 2f;
        var expected = new[]
        {
            (X: -halfTrack, Z: TrailerGeometry.TandemAxleForwardZ),
            (X: halfTrack, Z: TrailerGeometry.TandemAxleForwardZ),
            (X: -halfTrack, Z: TrailerGeometry.TandemAxleRearZ),
            (X: halfTrack, Z: TrailerGeometry.TandemAxleRearZ),
        };
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(expected[i].X, fits[i].X, 4);
            Assert.Equal(expected[i].Z, fits[i].Z, 4);
            Assert.Equal(TrailerGeometry.TyreUnloadedRadiusMetres, fits[i].Y, 4);
            Assert.Equal(TrailerGeometry.TyreUnloadedRadiusMetres, fits[i].Radius, 4);
            Assert.Equal(0.295f, fits[i].Width, 4);
            Assert.Equal(0.28575f, fits[i].RimRadius, 4);
            Assert.False(fits[i].Steered);
            Assert.Equal(2, fits[i].Tyres);
        }
        Assert.Equal(fits, TrailerWheels.Of(TrailerProfile.ByName("dry_van_48")));

        var follower = new TrailerFollower();
        var state = new TrailerFollowerState();
        var pose = follower.Reset(ref state, new TractorPose(new Vector3(5f, 0f, -3f), 0.7f));
        var forward = new Vector3(MathF.Sin(pose.Heading), 0f, MathF.Cos(pose.Heading));
        var right = new Vector3(MathF.Cos(pose.Heading), 0f, -MathF.Sin(pose.Heading));
        var followerWheels = new[] { pose.FrontLeftWheel, pose.FrontRightWheel, pose.RearLeftWheel, pose.RearRightWheel };
        for (int i = 0; i < 4; i++)
        {
            var local = followerWheels[i] - pose.Centre;
            Assert.Equal(fits[i].X, Vector3.Dot(local, right), 3);
            Assert.Equal(fits[i].Z, Vector3.Dot(local, forward), 3);
        }
        Assert.Equal(TrailerGeometry.WheelTrackMetres, f.WheelTrack, 4);
    }

    [Fact]
    public void The_trailer_tyre_marks_follow_the_four_dual_positions()
    {
        var profile = TrailerProfile.ByName("dry_van_48");
        var fits = TrailerWheels.Of();
        byte asphalt = RoadSurfaces.IndexOf("Asphalt");
        var sliding = new WheelState[4];
        for (int i = 0; i < 4; i++)
            sliding[i] = WheelState.Encode(15000f, 20f, -0.5f, 0f, asphalt, 1.3f, 0f);
        var marks = new TyreMarks();
        marks.Lay(9, Vector3.Zero, Quaternion.Identity, profile.Tyres.Mechanics, fits, sliding, 0.0);
        marks.Lay(9, new Vector3(0f, 0f, 0.5f), Quaternion.Identity, profile.Tyres.Mechanics, fits, sliding, 0.05);
        var quads = new List<TyreMarks.Quad>();
        marks.Take(quads);
        Assert.Equal(4, quads.Count);
        foreach (var fit in fits)
        {
            var q = Assert.Single(quads, q =>
                MathF.Abs(0.5f * (q.EndLeft.X + q.EndRight.X) - fit.X) < 0.01f
                && MathF.Abs(0.5f * (q.EndLeft.Z + q.EndRight.Z) - (fit.Z + 0.5f)) < 0.01f);
            Assert.Equal(fit.Width, Vector3.Distance(q.EndLeft, q.EndRight), 4);
            Assert.Equal(TyreMarks.LiftMetres, q.EndLeft.Y, 5);
            Assert.True(q.EndCover > TyreMarks.LeastCover, "a sliding trailer wheel lays rubber on asphalt");
        }
    }
}
