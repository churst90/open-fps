using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using Xunit;
using Xunit.Abstractions;
using GShapes = OpenFPS.Graphics.Shapes;

namespace OpenFPS.Tests;

/// <summary>
/// A box on a wall, clear of the ground (a window air conditioner): the wall under it and beside it is the same wall.
/// The 12-13 fault was a box-wide band down the brick, covered ground's dirt read from the box's column; the box's
/// underside as an occluder must not darken the wall either (docs/GRAPHICS.md, "A box on a wall"). The ground under a
/// raised body still darkening is CarShadowPictureTests.TheRoadUnderACarIsDark.
/// </summary>
public class WallUnderBoxPictureTests
{
    private readonly ITestOutputHelper _out;
    public WallUnderBoxPictureTests(ITestOutputHelper output) => _out = output;

    private const int W = 640, H = 360;

    private static SolidSpec Box(int owner, Vector3 at, Vector3 size, string material = "Concrete")
        => new(owner, at, Quaternion.Identity, size,
               EntityGeometry.SurfaceOf(material, size, 0, 0, false, 0, 0, emitter: false, moves: false, doorLeaf: false));

    private static float Luma(byte[] p, (int X, int Y) at)
    {
        int i = (Math.Clamp(at.Y, 0, H - 1) * W + Math.Clamp(at.X, 0, W - 1)) * 4;
        return 0.2126f * p[i] + 0.7152f * p[i + 1] + 0.0722f * p[i + 2];
    }

    private static float Linear(float screen)
    {
        float c = screen / 255f;
        return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }

    // The camera Scene.Camera makes: a vertical field of view of 60 degrees, the top row first.
    private static (int X, int Y) Project(Vector3 p, Vector3 eye, Vector3 target)
    {
        p = Axes.ToFilament(p); eye = Axes.ToFilament(eye); target = Axes.ToFilament(target);
        var back = Vector3.Normalize(eye - target);
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back));
        var up = Vector3.Cross(back, right);
        var d = p - eye;
        float depth = Vector3.Dot(d, -back), tan = MathF.Tan(30f * MathF.PI / 180f);
        float nx = Vector3.Dot(d, right) / (depth * (W / (float)H) * tan);
        float ny = Vector3.Dot(d, up) / (depth * tan);
        return ((int)MathF.Round((nx * 0.5f + 0.5f) * W), (int)MathF.Round((0.5f - ny * 0.5f) * H));
    }

    /// <summary>
    /// A brick wall on its x = 5 line, 6 m of road beside it, the box 0.56 by 0.4 by 0.62 on its face at 1.6 to 2 m,
    /// seen square on from the road; with the box's underside given to the sky shader as a body's is.
    /// </summary>
    private byte[] WallWithBox(string name, bool occluder)
    {
        var solids = new (Vector3 At, Vector3 Size, Vector3 Grey)[]
        {
            (new Vector3(0f, -0.05f, 0f), new Vector3(40f, 0.1f, 40f), new Vector3(0.3f)),
            (new Vector3(5.2f, 4f, 0f), new Vector3(0.8f, 8f, 30f), new Vector3(0.45f, 0.2f, 0.15f)),
            (new Vector3(4.52f, 1.8f, 0f), new Vector3(0.56f, 0.4f, 0.62f), new Vector3(0.5f)),
        };
        var world = new TriangleWorldBuilder(250f).Build(
            solids.Select((b, i) => Box(i + 1, b.At, b.Size, i == 2 ? "Metal" : "Concrete")).ToArray(), Array.Empty<SolidSpec>());
        var road = new Soiling.Line(new[] { new Vector3(2.5f, 0f, -15f), new Vector3(2.5f, 0f, 15f) }, 5f);
        var eye = new Vector3(1.5f, 1.2f, 0f);
        var target = new Vector3(5f, 1.2f, 0f);
        var map = WetMap.Build(world, eye, null, new Soiling(new[] { road }, Array.Empty<Soiling.Line>()), size: 64, cellMetres: 0.5f);
        var rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(13f, 80), world, eye);
            foreach (var (at, size, grey) in solids)
            {
                var (p, n, i) = GShapes.Box(size);
                scene.Place(scene.Mesh(p, n, i, baseColor: grey, roughness: 0.9f, metallic: 0f), at, Quaternion.Identity);
            }
            Assert.True(scene.WetCells(map.Halves(), map.Size));
            scene.Wet(Wetness.Of(0f, 0f, Vector2.Zero, map));
            if (occluder)
                scene.Occluders(new[] { 4.52f, 1.6f, 0f, 0.28f, 0f, 0f, 0f, 0f, 0.31f }, 1);
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep(name, rgba!, W, H);
        return rgba!;
    }

    /// <summary>
    /// The wall under the box is as bright as the wall a metre and a half beside it: the box's column
    /// is not covered ground, and its underside, a body's, hides next to nothing of the sky from a face that stands.
    /// Before 12-13 the wall under it was a box-wide band down to the ground, 0.84 of its neighbour at 0.3 m.
    /// </summary>
    [GraphicsFact]
    public void TheWallUnderABoxIsTheWallBesideIt()
    {
        foreach (bool occluder in new[] { false, true })
        {
            var rgba = WallWithBox(occluder ? "wallbox-occluder" : "wallbox", occluder);
            var eye = new Vector3(1.5f, 1.2f, 0f);
            var target = new Vector3(5f, 1.2f, 0f);
            // Beside is taken on the side the picture shows to the right: the box's own sun shadow falls to the left of it.
            float side = Project(new Vector3(4.8f, 1f, 1.5f), eye, target).X > Project(new Vector3(4.8f, 1f, -1.5f), eye, target).X ? 1.5f : -1.5f;
            foreach (float y in new[] { 0.3f, 0.7f })
            {
                float at = 0f, beside = 0f;
                // Four spots across the box's width, four across the same width a metre and a half off.
                foreach (float z in new[] { -0.2f, -0.1f, 0.1f, 0.2f })
                {
                    at += Linear(Luma(rgba, Project(new Vector3(4.8f, y, z), eye, target)));
                    beside += Linear(Luma(rgba, Project(new Vector3(4.8f, y, z + side), eye, target)));
                }
                float ratio = at / beside;
                _out.WriteLine($"occluder {occluder}, height {y}: under the box {at / 4:F4}, beside {beside / 4:F4}, {ratio:F3}");
                Assert.InRange(ratio, 0.93f, 1.07f);
            }
        }
    }
}
