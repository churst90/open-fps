using System.Numerics;
using OpenFPS.Physics;
using OpenFPS.Sound;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A swinging leaf as a body on a hinge (docs/PHYSICS_BOUNDARY.md 18.19): the closer's law shuts a push-bar leaf from fully
/// open in the time and at the latch speed the law gives, and the push-bar sound model's own closer agrees; a hand's
/// path is followed; a body in the swing stops it; a hold holds. The scenes are small and run on the calling thread.
/// </summary>
public class HingedLeafTests
{
    private readonly ITestOutputHelper _out;
    public HingedLeafTests(ITestOutputHelper output) { _out = output; }

    private const float Width = 1.0f, Height = 2.1f, Thick = 0.08f;

    private static (BodyWorld World, HingedLeaf Leaf) Scene(float openness, float width = Width, float mass = 0f, float thick = Thick, float swing = MathF.PI / 2f)
    {
        var world = new BodyWorld();
        var kit = new HingedLeafKit(world);
        // Hinge at the origin, shut leaf along +X, swinging toward +Z (sign +1 turns +X toward -Z under a right-handed yaw, so -1).
        var hinge = Vector3.Zero;
        float m = mass > 0 ? mass : (float)PushBarDoor.LeafMassKg(width, Height);
        float yaw = -MathF.PI / 2f * 0f;
        float theta = openness * swing;
        var centre = new Vector3(MathF.Cos(-theta) * width / 2f, 1.05f, MathF.Sin(-theta) * -width / 2f);
        var leaf = new HingedLeaf(kit, hinge, centre, yaw, sign: -1f, swing, openness, new Vector3(width / 2f, Height / 2f - 0.01f, thick / 2f), m, "Metal");
        return (world, leaf);
    }

    private static void Run(BodyWorld world, HingedLeaf leaf, double seconds, Func<double, bool>? stop = null)
    {
        int steps = (int)(seconds / BodyWorld.StepSeconds);
        for (int i = 0; i < steps; i++)
        {
            leaf.BeforeStep();
            world.Step();
            if ((i + 1) % BodyWorld.StepsPerTick == 0)
            {
                leaf.Observe();
                if (stop != null && stop((i + 1) * BodyWorld.StepSeconds)) return;
            }
        }
    }

    [Fact]
    public void ALeafOnAHingeTurnsTheWayTheJointLimitsAllow()
    {
        var (world, leaf) = Scene(0.5f);
        leaf.Drive = LeafDrive.Free;
        Run(world, leaf, 1.0);
        Assert.InRange(leaf.Theta, Math.PI / 4 - 0.01, Math.PI / 4 + 0.01);
        // Driven shut by a closer-less hand path, it stops at shut and no further.
        leaf.Drive = LeafDrive.Hand; leaf.HandAngle = -0.2; leaf.HandRate = 0;
        Run(world, leaf, 2.0);
        Assert.InRange(leaf.Theta, 0, HingedLeaf.StopRadians * 2);
        world.Dispose();
    }

    [Fact]
    public void ACloserShutsAPushBarLeafFromFullyOpenInItsTimeAtItsLatchSpeed()
    {
        const int variant = 1;
        var (world, leaf) = Scene(1f);
        leaf.Drive = LeafDrive.Closer;
        leaf.Closer = DoorCloser.PushBar;
        leaf.LatchSpeed = PushBarDoor.LatchSpeed(variant);
        leaf.CloseSeconds = 4.5;
        double at = -1;
        Run(world, leaf, 8.0, t => { if (leaf.Latched) { at = t; return true; } return false; });
        _out.WriteLine($"latched at {at:F3} s, edge {leaf.LatchEdgeSpeed:F3} m/s, inertia {leaf.InertiaKgM2:F1}");
        Assert.True(at > 0, "never latched");
        // The law: the sweep over 88 percent of the swing at the swing's mean rate, then the latch zone at the latch speed.
        double sweep = (1 - DoorCloser.LatchZoneShare) * 4.5;
        double zone = DoorCloser.LatchZoneShare * (Math.PI / 2) * Width / PushBarDoor.LatchSpeed(variant);
        Assert.InRange(at, sweep + zone - 0.3, sweep + zone + 0.3);
        Assert.InRange(leaf.LatchEdgeSpeed, 0.35 * 0.9, 0.35 * 1.1);
        world.Dispose();
    }

    [Fact]
    public void TheSoundModelsOwnCloserComesIntoItsLatchAtTheSpeedAndTimeTheBodyDoes()
    {
        const int variant = 1;
        // The model starts its leaf this far from shut, at the latch speed, and reports its first contact.
        var report = new PushBarDoor.Report();
        var door = new PushBarDoor.Door { Variant = variant, Seed = 2 };
        PushBarDoor.RenderClose(door, 48000, report);
        foreach (var e in report.Events) _out.WriteLine(e);
        var first = report.Events.Select(e => e).FirstOrDefault(e => e.Contains("bevel:") || e.Contains("silencer:"));
        Assert.NotNull(first);
        double modelFirst = double.Parse(first!.Trim().Split(' ')[0]) / 1000.0;

        // The body starts where the model does: keeper play + throw - gap + 15 mm from shut, at the latch rate.
        double speed = PushBarDoor.LatchSpeed(variant);
        double keeperPlay = Math.Max(0.0025 - 0.0004, 0.001);
        double start = (keeperPlay + (0.019 - 0.004) + 0.015) / Width;
        var (world, leaf) = Scene((float)(start / (Math.PI / 2)));
        leaf.Drive = LeafDrive.Closer; leaf.Closer = DoorCloser.PushBar; leaf.LatchSpeed = speed; leaf.CloseSeconds = 4.5;
        leaf.Start(-speed / Width);
        double at = -1;
        Run(world, leaf, 1.0, t => { if (leaf.Latched) { at = t; return true; } return false; });
        var bolt = report.Events.First(e => e.Contains("bolt in"));
        double modelIn = double.Parse(bolt.Trim().Split(' ')[0]) / 1000.0;
        _out.WriteLine($"model: first contact {modelFirst * 1000:F1} ms, bolt in {modelIn * 1000:F1} ms, latch speed {speed:F2} m/s");
        _out.WriteLine($"body: stop at {at * 1000:F1} ms, edge {leaf.LatchEdgeSpeed:F3} m/s");
        world.Dispose();
        // The body has no silencers or bolt, so it reaches shut a little after the model's bolt is in; within one server tick.
        Assert.InRange(at, modelIn - 0.034, modelIn + 0.034);
        Assert.InRange(leaf.LatchEdgeSpeed, speed * 0.95, speed * 1.05);
        Assert.True(modelFirst > 0);
    }

    [Fact]
    public void ABodyInTheSwingStopsAClosingLeaf()
    {
        var (world, leaf) = Scene(1f);
        int floor = world.AddBox(new Vector3(20f, 0.5f, 20f));
        world.Add(floor, BodyMotion.Static, new Vector3(0f, -0.5f, 0f), Quaternion.Identity, "Concrete");
        // Half way round, on the floor, where the leaf's middle crosses.
        double theta = Math.PI / 4;
        int shape = world.AddBox(new Vector3(0.2f, 0.2f, 0.2f));
        int crate = world.Add(shape, BodyMotion.Dynamic,
            new Vector3((float)(Math.Cos(theta) * 0.5), 0.2f, (float)(Math.Sin(theta) * 0.5)), Quaternion.Identity, "Wood", 80f);
        leaf.Drive = LeafDrive.Closer; leaf.Closer = DoorCloser.PushBar; leaf.LatchSpeed = 0.35; leaf.CloseSeconds = 4.5;
        Run(world, leaf, 8.0);
        _out.WriteLine($"leaf stopped at {leaf.Theta:F3} rad, latched {leaf.Latched}; crate at {world.Position(crate)}");
        Assert.InRange(leaf.Theta, 0.3, 1.45);
        world.Dispose();
    }
}
