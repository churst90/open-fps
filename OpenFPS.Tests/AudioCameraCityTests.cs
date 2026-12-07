using System.Diagnostics;
using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Session;
using OpenFPS.Common;
using OpenFPS.Words;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The audio camera on the city's own geometry (docs/OPEN_WORLD.md 7.7): it never ends inside a solid or past the
/// reach however it is walked, says the ground below over a roof's edge, and costs a small part of a frame.
/// </summary>
[Collection("EdgeWarnings")]
public class AudioCameraCityTests : IClassFixture<EdgeWarningsTests.City>
{
    private readonly EdgeWarningsTests.City _city;
    private readonly ITestOutputHelper _o;
    private const int Body = 4242;
    private const float Eyes = LocalPlayerState.StandingEyeHeight;

    public AudioCameraCityTests(EdgeWarningsTests.City city, ITestOutputHelper o)
    {
        _city = city;
        _o = o;
    }

    private float Ground(float x, float z, float top = 3f) => GroundAhead.At(_city.Snapshot, new Vector3(x, top, z), top, Body).Height;

    [Fact]
    public void OverTheEdgeOfAFlatRoofItSaysTheGroundBelow()
    {
        float roof = Ground(-413f, 109.45f);
        // Over the roof itself: nothing to say. Past its east edge: the lawn, 2.8 m down.
        var over = new Vector3(-413f, roof + Eyes, 109.45f);
        Assert.Equal("", ClientGameSession.GroundBelow(_city.Snapshot, over, Eyes, Body, UnitSystem.Metric));
        var past = new Vector3(-406f, roof + Eyes, 109.45f);
        string words = ClientGameSession.GroundBelow(_city.Snapshot, past, Eyes, Body, UnitSystem.Metric);
        _o.WriteLine(words);
        Assert.StartsWith(", ground ", words);
        Assert.EndsWith(" down", words);
        Assert.Contains("3 metres", words);
        // In the player's units.
        Assert.Contains("feet", ClientGameSession.GroundBelow(_city.Snapshot, past, Eyes, Body, UnitSystem.US));
    }

    [Fact]
    public void WalkedEveryWayItNeverEndsInsideAnythingOrPastTheReach()
    {
        float street = Ground(4f, 120f, 1f);
        var eye = new Vector3(4f, street + Eyes, 120f);
        var view = SnapshotPhysicsView.Of(_city.Snapshot);
        int moved = 0;
        for (int heading = 0; heading < 8; heading++)
        {
            var dir = new Vector3(MathF.Sin(heading * MathF.PI / 4f), 0f, MathF.Cos(heading * MathF.PI / 4f));
            var camera = new CameraController();
            camera.Raise(eye, 0f, 0f);
            for (int tap = 0; tap < 45; tap++)
            {
                if (camera.Step(SnapshotPhysicsView.Of(_city.Snapshot), Body, eye, dir).Moved) moved++;
                Assert.True(CameraRules.Allows(SnapshotPhysicsView.Of(_city.Snapshot), Body, eye, camera.Position),
                    $"heading {heading} tap {tap} at {camera.Position}");
                Assert.True(Vector3.Distance(camera.Position, eye) <= CameraRules.Reach + 1e-3f);
            }
        }
        Assert.True(moved > 20, "the camera went somewhere");
        Assert.NotNull(view);
    }

    /// <summary>What the session does each frame with the camera up: the step, the guard questions and the ground below,
    /// all on the city. Budget: under a tenth of a millisecond a frame on average.</summary>
    [Fact]
    public void TheCameraCostsLittleOfAFrameOnTheCity()
    {
        float street = Ground(4f, 120f, 1f);
        var eye = new Vector3(4f, street + Eyes, 120f);
        var camera = new CameraController();
        camera.Raise(eye, 0.3f, 0f);
        var body = new Vector3(4f, street, 120f);
        var snapshot = _city.Snapshot;

        void Frame(int i)
        {
            // A step in a changing direction, as a held key glides, and the guard questions asked each frame.
            var wanted = new Vector3(MathF.Sin(i * 0.05f), 0f, MathF.Cos(i * 0.05f)) * 0.13f;
            camera.Step(SnapshotPhysicsView.Of(snapshot), Body, eye, wanted);
            CameraGuard.Touched(100, 100, body, body);
            CameraGuard.CarComingAt(snapshot, body, Body);
            CameraGuard.NearestPerson(snapshot, body, Body);
        }

        for (int i = 0; i < 300; i++) Frame(i);
        var watch = new Stopwatch();
        double total = 0, worst = 0;
        const int frames = 3000;
        for (int i = 0; i < frames; i++)
        {
            watch.Restart();
            Frame(i);
            watch.Stop();
            double ms = watch.Elapsed.TotalMilliseconds;
            total += ms;
            worst = Math.Max(worst, ms);
        }
        // The words once a stop, on the city: the ground below the camera.
        watch.Restart();
        for (int i = 0; i < 200; i++) ClientGameSession.GroundBelow(snapshot, camera.Position, Eyes, Body, UnitSystem.Metric);
        double wordsMs = watch.Elapsed.TotalMilliseconds / 200;
        _o.WriteLine($"[CAMERA] per frame on the city: mean {total / frames:F4} ms, worst {worst:F3} ms; ground words {wordsMs:F4} ms");
        Assert.True(total / frames < 0.1, $"mean {total / frames:F4} ms a frame");
        Assert.True(wordsMs < 0.5, $"ground words {wordsMs:F4} ms");
    }
}
