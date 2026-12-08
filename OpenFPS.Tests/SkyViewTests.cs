using System.Diagnostics;
using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Stage 3 step 5 of docs/GRAPHICS.md: the sky view factor by rays over the world's triangles. A lawn sees the
/// whole sky, a sealed room none, and an eye beside a tall wall the half-space's 0.5; no world means the open sky.
/// </summary>
public class SkyViewTests
{
    private readonly ITestOutputHelper _output;
    public SkyViewTests(ITestOutputHelper output) => _output = output;

    private static SolidSpec Box(int owner, Vector3 at, Vector3 size)
        => new(owner, at, Quaternion.Identity, size,
               EntityGeometry.SurfaceOf("Concrete", size, 0, 0, false, 0, 0, emitter: false, moves: false, doorLeaf: false));

    private static TriangleWorld World(params SolidSpec[] solids)
        => new TriangleWorldBuilder(250f).Build(solids, Array.Empty<SolidSpec>());

    [Fact]
    public void A_lawn_sees_the_whole_sky()
    {
        var world = World(Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(40f, 0.1f, 40f)));
        Assert.Equal(1f, SkyView.Factor(world, new Vector3(0f, 2f, 0f)));
        Assert.Equal(1f, SkyView.Factor(null, Vector3.Zero));
    }

    [Fact]
    public void A_sealed_room_sees_none()
    {
        var world = World(
            Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(4f, 0.1f, 4f)),      // floor
            Box(2, new Vector3(0f, 3.05f, 0f), new Vector3(4f, 0.1f, 4f)),       // ceiling
            Box(3, new Vector3(-2.05f, 1.5f, 0f), new Vector3(0.1f, 3f, 4f)),    // walls
            Box(4, new Vector3(2.05f, 1.5f, 0f), new Vector3(0.1f, 3f, 4f)),
            Box(5, new Vector3(0f, 1.5f, -2.05f), new Vector3(4f, 3f, 0.1f)),
            Box(6, new Vector3(0f, 1.5f, 2.05f), new Vector3(4f, 3f, 0.1f)));
        Assert.Equal(0f, SkyView.Factor(world, new Vector3(0f, 1.5f, 0f)));
    }

    [Fact]
    public void Beside_a_tall_wall_is_the_half_spaces_half()
    {
        var world = World(Box(1, new Vector3(1f, 100f, 0f), new Vector3(0.2f, 200f, 200f)));
        float factor = SkyView.Factor(world, new Vector3(0f, 1.5f, 0f));
        Assert.InRange(factor, 0.44f, 0.56f);
    }

    [Fact]
    public void The_roof_over_half_the_sky_halves_it()
    {
        var world = World(Box(1, new Vector3(100f, 3f, 0f), new Vector3(200f, 0.2f, 200f)));
        Assert.InRange(SkyView.Factor(world, new Vector3(0f, 1.5f, 0f)), 0.44f, 0.56f);
    }

    [Fact]
    public void The_factor_is_resolved_to_a_sixty_fourth()
    {
        var world = World(Box(1, new Vector3(1f, 100f, 0f), new Vector3(0.2f, 200f, 200f)));
        float factor = SkyView.Factor(world, new Vector3(0f, 1.5f, 0f), rays: 64);
        Assert.Equal(MathF.Round(factor * SkyView.Rays) / SkyView.Rays, factor, 6);
    }

    [Fact]
    public void The_view_factor_costs_well_under_a_millisecond()
    {
        var world = World(Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(400f, 0.1f, 400f)),
                          Box(2, new Vector3(20f, 5f, 0f), new Vector3(10f, 10f, 40f)));
        SkyView.Factor(world, new Vector3(0f, 1.6f, 0f));
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < 1000; i++) SkyView.Factor(world, new Vector3(i * 0.01f, 1.6f, 0f));
        clock.Stop();
        _output.WriteLine($"64 rays, 1000 looks: {clock.Elapsed.TotalMilliseconds:F2} ms, "
                          + $"{clock.Elapsed.TotalMilliseconds / 1000:F4} ms a look");
        Assert.True(clock.Elapsed.TotalMilliseconds / 1000 < 1.0, "a look is not a frame's work");
    }
}
