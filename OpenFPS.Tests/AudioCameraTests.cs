using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Platform;
using OpenFPS.Client.Core.Session;
using OpenFPS.Client.Gtk.Game;
using OpenFPS.Common;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Physics;
using OpenFPS.Server.Core;

namespace OpenFPS.Tests;

/// <summary>
/// The audio camera (docs/OPEN_WORLD.md 7.7): where it may be (<see cref="CameraRules"/>), how the keys move it
/// (<see cref="CameraController"/>), what brings it home (<see cref="CameraGuard"/>), and the keys and the limit that
/// carry it. Hand-built walls, a glass pane and a fence; the body's eyes at the origin, 1.7 m up.
/// </summary>
public class AudioCameraTests
{
    private sealed class OnlyTriangles : IPhysicsWorld
    {
        public TriangleWorld? Built { get; init; }
        public TriangleWorld? Triangles => Built;
        public IReadOnlySet<int>? Stale => null;
        public void Near(Vector3 at, float reach, List<PhysicsBody> into) => into.Clear();
        public void Everything(List<PhysicsBody> into) => into.Clear();
        public void Boxes(Vector3 at, float radius, List<PhysicsBody> into) => into.Clear();
    }

    private static Surface Make(string material, SurfaceFlags flags = SurfaceFlags.None)
        => new(material, new Construction(Vector3.One, new WallBuild(0f, 0f, 0)), GeometryLayers.Physical | GeometryLayers.Acoustics, flags, 0f);

    /// <summary>A wall facing the origin: a 40 m wide, 10 m tall sheet at <paramref name="z"/>, owned by <paramref name="owner"/>.</summary>
    private static SolidSpec Wall(int owner, float z, Surface surface)
    {
        Vector3[] c =
        {
            new(-20, 0, 0), new(-20, 10, 0), new(20, 0, 0),
            new(20, 0, 0), new(-20, 10, 0), new(20, 10, 0),
        };
        var idx = new int[c.Length];
        for (int i = 0; i < idx.Length; i++) idx[i] = i;
        var mesh = new MeshAsset(c, idx, new byte[c.Length / 3], closed: false, convex: false);
        return new SolidSpec(owner, new Vector3(0, 0, z), Quaternion.Identity, Vector3.One, surface, mesh);
    }

    private static OnlyTriangles WorldOf(params SolidSpec[] solids)
        => new() { Built = new TriangleWorldBuilder(250f).Build(solids, Array.Empty<SolidSpec>()) };

    private static readonly Vector3 Eye = new(0f, 1.7f, 0f);
    private static readonly Surface Brick = Make("Brick");
    private static readonly Surface Glass = Make("Glass", SurfaceFlags.Glass);

    // ── Where it may be ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ItReachesThirtyMetresAndNoFurther()
    {
        var open = WorldOf();
        Assert.True(CameraRules.Allows(open, 1, Eye, Eye + new Vector3(0, 0, 29.9f)));
        Assert.False(CameraRules.Allows(open, 1, Eye, Eye + new Vector3(0, 0, 30.5f)));
        Assert.True(CameraRules.Allows(open, 1, Eye, Eye + new Vector3(0, 0, 30.5f), CameraRules.ServerSlack));
        // A step from the eyes never takes it past the reach, whatever was asked.
        var at = CameraRules.Move(open, 1, Eye, Eye + new Vector3(0, 0, 29.5f), new Vector3(0, 0, 5f));
        Assert.True(Vector3.Distance(at, Eye) <= CameraRules.Reach + 1e-3f);
    }

    [Fact]
    public void ItStopsAtAWallAndCannotBeBehindOne()
    {
        var world = WorldOf(Wall(7, 5f, Brick));
        var at = CameraRules.Move(world, 1, Eye, Eye, new Vector3(0, 0, 8f));
        Assert.InRange(at.Z, 4.4f, 4.9f);
        // Behind it is out of sight of the eyes, so it is refused even where nothing is solid.
        Assert.False(CameraRules.Allows(world, 1, Eye, new Vector3(0, 1.7f, 8f)));
        Assert.True(CameraRules.Allows(world, 1, Eye, new Vector3(0, 1.7f, 3f)));
    }

    [Fact]
    public void ItCannotGoThroughASolid()
    {
        var world = WorldOf(Wall(7, 5f, Brick));
        var at = CameraRules.Move(world, 1, Eye, new Vector3(0, 1.7f, 4.5f), new Vector3(0, 0, 2f));
        Assert.True(at.Z < 5f);
    }

    [Fact]
    public void GlassStopsItButIsSeenThrough()
    {
        var world = WorldOf(Wall(8, 5f, Glass));
        // It cannot go through the pane (glass is in the movement layer) ...
        var at = CameraRules.Move(world, 1, Eye, Eye, new Vector3(0, 0, 8f));
        Assert.True(at.Z < 5f, $"stopped at {at.Z}");
        // ... but a place the eyes see beyond it is one the server holds to.
        Assert.True(CameraRules.Allows(world, 1, Eye, new Vector3(0, 1.7f, 8f)));
    }

    [Fact]
    public void TheBodysOwnSolidsDoNotStopIt()
    {
        var world = WorldOf(Wall(1, 5f, Brick));
        var at = CameraRules.Move(world, 1, Eye, Eye, new Vector3(0, 0, 8f));
        Assert.True(at.Z > 7.9f);
    }

    [Fact]
    public void NonsenseIsNotAPlace()
    {
        var world = WorldOf();
        Assert.False(CameraRules.Allows(world, 1, Eye, new Vector3(float.NaN, 1, 1)));
        Assert.Equal(Eye, CameraRules.Move(world, 1, Eye, Eye, new Vector3(float.PositiveInfinity, 0, 0)));
    }

    // ── The keys ─────────────────────────────────────────────────────────────────────────────────

    private static readonly HashSet<GameKey> None = new();
    private static readonly GameKey[] NoPress = Array.Empty<GameKey>();

    private static CameraController Raised()
    {
        var c = new CameraController();
        c.Raise(Eye, 0f, 0f);
        return c;
    }

    [Fact]
    public void ATapIsOneMetreAndHoldingGlides()
    {
        var c = Raised();
        var held = new HashSet<GameKey> { GameKey.W };
        var tap = c.Wanted(held, new[] { GameKey.W }, 10.0, 0.033f);
        Assert.Equal(1f, tap.Z, 3);
        // Still inside the tap the press paid for.
        Assert.Equal(Vector3.Zero, c.Wanted(held, NoPress, 10.2, 0.033f));
        // Past a third of a second: a glide, a few metres a second.
        var glide = c.Wanted(held, NoPress, 10.5, 0.033f);
        Assert.InRange(glide.Z, 0.05f, 0.2f);
    }

    [Fact]
    public void WAndTheUpArrowTogetherAreOneKeyAndAPressBetweenTicksCounts()
    {
        var c = Raised();
        var both = c.Wanted(new HashSet<GameKey> { GameKey.W, GameKey.Up }, new[] { GameKey.W, GameKey.Up }, 1.0, 0.033f);
        Assert.Equal(1f, both.Z, 3);
        // A key that went down and up between two ticks was never held, and moved the camera a metre.
        var between = c.Wanted(None, new[] { GameKey.D }, 2.0, 0.033f);
        Assert.Equal(1f, between.X, 3);
    }

    [Fact]
    public void KeysMoveItRelativeToWhereItFacesAndPageKeysRaiseAndLower()
    {
        var c = new CameraController();
        c.Raise(Eye, MathF.PI / 2f, 0f);   // facing east
        var ahead = c.Wanted(new HashSet<GameKey> { GameKey.W }, new[] { GameKey.W }, 1.0, 0.033f);
        Assert.Equal(1f, ahead.X, 3);
        Assert.Equal(0f, ahead.Z, 3);
        var up = c.Wanted(new HashSet<GameKey> { GameKey.PageUp }, new[] { GameKey.PageUp }, 5.0, 0.033f);
        Assert.Equal(1f, up.Y, 3);
        var down = c.Wanted(new HashSet<GameKey> { GameKey.PageDown }, new[] { GameKey.PageDown }, 8.0, 0.033f);
        Assert.Equal(-1f, down.Y, 3);
    }

    [Fact]
    public void AStepAtAWallSaysItWasBlocked()
    {
        var world = WorldOf(Wall(7, 5f, Brick));
        var c = Raised();
        c.Step(world, 1, Eye, new Vector3(0, 0, 4f));
        var result = c.Step(world, 1, Eye, new Vector3(0, 0, 3f));
        Assert.True(result.Blocked);
        Assert.True(c.Position.Z < 5f);
        var free = c.Step(world, 1, Eye, new Vector3(0, 0, -1f));
        Assert.True(free.Moved);
        Assert.False(free.Blocked);
    }

    [Fact]
    public void TurningKeepsThePitchShortOfStraightUpOrDown()
    {
        var c = Raised();
        c.Turn(0.3f, 9f);
        Assert.Equal(CameraController.MaxPitch, c.Pitch);
        c.Turn(0f, -99f);
        Assert.Equal(-CameraController.MaxPitch, c.Pitch);
        Assert.Equal(0.3f, c.Yaw, 4);
    }

    [Fact]
    public void LoweringIsHomeAndMovesNothingMore()
    {
        var world = WorldOf();
        var c = Raised();
        c.Lower();
        Assert.False(c.Up);
        Assert.False(c.Step(world, 1, Eye, new Vector3(0, 0, 1f)).Moved);
    }

    // ── What brings it home ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void AHitOrAShoveBringsItHome()
    {
        var at = new Vector3(3, 0, 3);
        Assert.Null(CameraGuard.Touched(100, 100, at, at));
        Assert.NotNull(CameraGuard.Touched(100, 80, at, at));
        Assert.NotNull(CameraGuard.Touched(100, 100, at, at + new Vector3(0.6f, 0, 0)));
        // Health regained is not a touch; a hair of drift is not a shove.
        Assert.Null(CameraGuard.Touched(80, 100, at, at + new Vector3(0.05f, 0, 0)));
    }

    // ── The keys and the limit ───────────────────────────────────────────────────────────────────

    [Fact]
    public void TheNewKeysAreMappedAndNoScreenReadersKey()
    {
        const uint minus = 0x2d, equal = 0x3d, pageUp = 0xff55, pageDown = 0xff56;
        Assert.Equal(GameKey.Minus, GtkKeyMap.Map(minus));
        Assert.Equal(GameKey.Equal, GtkKeyMap.Map(equal));
        Assert.Equal(GameKey.PageUp, GtkKeyMap.Map(pageUp));
        Assert.Equal(GameKey.PageDown, GtkKeyMap.Map(pageDown));
        foreach (var k in new[] { GameKey.Minus, GameKey.Equal, GameKey.PageUp, GameKey.PageDown })
            Assert.DoesNotContain(k, ClientGameSession.ScreenReaderKeys);
    }

    [Fact]
    public void TheCameraMessageIsAClientsAndIsLimited()
    {
        Assert.Contains(typeof(CameraPlace), MessageDispatcher.SentByClients);
        long now = 0;
        var d = new MessageDispatcher { Limits = new MessageLimits(() => now), KeyOf = _ => "tester" };
        int handled = 0;
        d.RegisterHandler<CameraPlace>((_, _, _) => handled++);
        for (int i = 0; i < 100; i++) d.Dispatch(1, new CameraPlace { Up = true, At = Vector3.One }, _ => { });
        Assert.Equal(40, handled);
        now += 1000;
        d.Dispatch(1, new CameraPlace { Up = false }, _ => { });
        Assert.True(handled > 40);
    }
}
