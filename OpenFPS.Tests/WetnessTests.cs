using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using Xunit;
using Xunit.Abstractions;
using GShapes = OpenFPS.Graphics.Shapes;

namespace OpenFPS.Tests;

/// <summary>
/// Stage 5 steps 1 and 2 of docs/GRAPHICS.md: rain on the surfaces. Water in a texture darkens it by Lekner and
/// Dorf's law, white staying white; a wall takes the driving rain ISO 15927-3 gives; the wet map finds what a roof
/// covers and the water standing on a road; a wet picture is darker than a dry one but for what a roof keeps dry; and
/// the rain rings standing water at the slowest group speed of its ripples, as often as the sound's drops fall.
/// </summary>
public class WetnessTests
{
    private readonly ITestOutputHelper _output;
    public WetnessTests(ITestOutputHelper output) => _output = output;

    private static SolidSpec Box(int owner, Vector3 at, Vector3 size, string material = "Concrete")
        => new(owner, at, Quaternion.Identity, size,
               EntityGeometry.SurfaceOf(material, size, 0, 0, false, 0, 0, emitter: false, moves: false, doorLeaf: false));

    private static TriangleWorld World(params SolidSpec[] solids)
        => new TriangleWorldBuilder(250f).Build(solids, Array.Empty<SolidSpec>());

    [Fact]
    public void Water_turns_back_about_half_the_light_reaching_its_top_from_inside()
    {
        float outside = Wetness.DiffuseReflectance(Wetness.WaterIor);
        float inside = Wetness.InternalReflectance(Wetness.WaterIor);
        _output.WriteLine($"water n {Wetness.WaterIor}: diffuse reflectance outside {outside:F4}, inside {inside:F4}");
        // Lekner and Dorf's figures for water: 0.066 and 0.47 (from n = 1.33).
        Assert.InRange(outside, 0.064f, 0.068f);
        Assert.InRange(inside, 0.46f, 0.48f);
        Assert.Equal(inside, Wetness.WaterInternal, 4);
    }

    [Fact]
    public void Wet_darkens_a_dark_surface_most_and_leaves_white_white()
    {
        float r = Wetness.WaterInternal;
        Assert.Equal(1f, Wetness.Soaked(1f, r), 5);
        Assert.Equal(0f, Wetness.Soaked(0f, r), 5);
        float dark = Wetness.Soaked(0.1f, r) / 0.1f, mid = Wetness.Soaked(0.5f, r) / 0.5f;
        _output.WriteLine($"a 0.1 surface keeps {dark:P0} of its light wet, a 0.5 one {mid:P0}");
        Assert.True(dark < mid && mid < 1f);
        Assert.InRange(dark, 0.5f, 0.6f);
    }

    [Fact]
    public void A_wall_takes_the_driving_rain_the_wind_brings()
    {
        Assert.Equal(0f, Wetness.WallShare(0f, 5f));
        // ISO 15927-3: (2/9) U R^(8/9) over R; 4 m/s through 5 mm/h is 0.74 of what the ground takes.
        Assert.Equal(2f / 9f * 4f * MathF.Pow(5f, -1f / 9f), Wetness.WallShare(4f, 5f), 4);
        Assert.Equal(1f, Wetness.WallShare(20f, 5f));
        // A shower that has stopped leaves the wall as wet as at a millimetre an hour.
        Assert.Equal(Wetness.WallShare(3f, 1f), Wetness.WallShare(3f, 0f));
    }

    [Fact]
    public void The_globals_turn_the_wind_into_Filaments_frame_and_carry_the_map()
    {
        var g = Wetness.Of(0.6f, 4f, new Vector2(0f, 3f), null, 5f);
        // Blowing north is Filament's -z.
        Assert.Equal(0.6f, g.Rain.X);
        Assert.Equal(0f, g.Rain.Z, 5);
        Assert.Equal(-1f, g.Rain.W, 5);
        Assert.Equal(0f, g.Map.Z);
        var map = WetMap.Build(null, new Vector3(10f, 2f, -4f), size: 8, cellMetres: 1f);
        var m = Wetness.Of(1f, 0f, Vector2.Zero, map).Map;
        Assert.Equal(new Vector4(map.Origin.X, map.Origin.Y, 1f, 8f), m);
        Assert.Equal(0f, Wetness.Globals.Dry.Rain.X);
    }

    [Fact]
    public void The_wet_map_finds_what_a_roof_keeps_dry()
    {
        var world = World(
            Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(40f, 0.1f, 40f)),   // a lawn
            Box(2, new Vector3(5f, 3.05f, 0f), new Vector3(6f, 0.1f, 6f)));     // a canopy over x 2..8
        var map = WetMap.Build(world, new Vector3(0f, 1.6f, 0f), size: 64, cellMetres: 0.5f);
        Assert.True(map.Open(new Vector3(-5f, 0f, 0f)), "the open lawn takes the rain");
        Assert.False(map.Open(new Vector3(5f, 0f, 0f)), "the lawn under the canopy is dry");
        Assert.True(map.Open(new Vector3(5f, 3.1f, 0f)), "the canopy's own top takes it");
        Assert.True(map.Open(new Vector3(100f, 0f, 0f)), "past the map everything is open");
        Assert.True(map.CellOf(new Vector3(5f, 0f, 0f), out int c, out int r));
        Assert.Equal(3.1f - 1.6f, map.Top[r * map.Size + c], 3);
    }

    [Fact]
    public void The_wet_map_carries_a_puddle_on_a_road_and_none_on_the_grass()
    {
        // A road 10 m wide running east along z = 0, grass either side.
        var road = new Carriageway("wet-test", new[] { new Vector3(-100f, 0f, 0f), new Vector3(100f, 0f, 0f) }, 10f);
        var puddles = new PuddleField(new[] { road });
        var puddle = puddles.PuddlesOn(0)[0];
        // Right of a road heading east is south; the deepest point is at the kerb, a little inside it.
        var at = new Vector3(-100f + puddle.Along, 0f, -puddle.Side * (5f - 0.05f));
        var world = World(Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(200f, 0.1f, 10f), "Asphalt"),
                          Box(2, new Vector3(0f, -0.05f, -10f), new Vector3(200f, 0.1f, 10f), "Grass"),
                          Box(3, new Vector3(0f, -0.05f, 10f), new Vector3(200f, 0.1f, 10f), "Grass"));
        var water = new RoadWater();
        water.Settle(20f, 0f);
        var map = WetMap.Build(world, at, (p, material) => ClientGraphicsSystem.StandingMm(puddles, water, p, material),
                               size: 64, cellMetres: 0.5f);
        Assert.True(map.CellOf(at, out int c, out int r));
        float inPuddle = map.WaterMm[r * map.Size + c];
        Assert.True(map.CellOf(at + new Vector3(0f, 0f, -puddle.Side * 3f), out c, out r));
        float lawn = map.WaterMm[r * map.Size + c];
        _output.WriteLine($"20 mm/h: {inPuddle:F1} mm in a puddle {puddle.DepthMm:F1} mm deep at its deepest, {lawn:F2} mm on the grass");
        Assert.InRange(inPuddle, 0.8f * puddle.DepthMm, puddle.DepthMm);
        Assert.Equal(0f, lawn);
        Assert.Equal(1f, ClientGraphicsSystem.TextureFill(water));
    }

    [Fact]
    public void A_rings_edge_runs_at_the_slowest_group_speed_of_waters_ripples()
    {
        var slowest = RainRings.Slowest;
        float wavelengthMm = 2000f * MathF.PI / slowest.Wavenumber;
        _output.WriteLine($"slowest group: {slowest.GroupSpeed:F4} m/s at {wavelengthMm:F1} mm; crests {slowest.PhaseSpeed:F4} m/s; "
                        + $"a ring lives {RainRings.LifeSeconds:F2} s");
        // Lighthill, Waves in Fluids (1978) 3.7: about 0.178 m/s at a wavelength of about 44 mm.
        Assert.InRange(slowest.GroupSpeed, 0.175f, 0.181f);
        Assert.InRange(wavelengthMm, 42f, 46f);
        // Either side of it the groups are faster, and the crests overtake the edge.
        Assert.True(RainRings.GroupSpeed(0.8f * slowest.Wavenumber) > slowest.GroupSpeed);
        Assert.True(RainRings.GroupSpeed(1.25f * slowest.Wavenumber) > slowest.GroupSpeed);
        Assert.True(slowest.PhaseSpeed > slowest.GroupSpeed);
        // On the same dispersion law the ripples use.
        Assert.Equal(slowest.Wavenumber, WindRipples.Wavenumber(slowest.Omega), 2);
    }

    [Fact]
    public void Rings_fall_as_often_as_the_sounds_drops_of_a_millimetre_and_up()
    {
        // From the smallest drop the count is the sound's own.
        Assert.Equal(Rainfall.DropsPerSquareMetreSecond(8f), RainRings.DropsFrom(8f, Rainfall.SmallestDropMm), 2);
        float light = RainRings.PerSquareMetreSecond(1f), moderate = RainRings.PerSquareMetreSecond(8f);
        float full = 1f;
        while (RainRings.Globals(full).Chance < 1f && full < 100f) full += 0.5f;
        _output.WriteLine($"rings a m² a second: {light:F0} at 1 mm/h, {moderate:F0} at 8 mm/h; "
                        + $"the shader draws at most {RainRings.MostPerSquareMetreSecond:F0}, reached at {full:F1} mm/h");
        Assert.InRange(moderate, 0.2f * Rainfall.DropsPerSquareMetreSecond(8f), 0.4f * Rainfall.DropsPerSquareMetreSecond(8f));
        Assert.True(light < moderate);
        Assert.Equal(0f, RainRings.Globals(0f).Chance);
        Assert.InRange(RainRings.Globals(8f).Chance, 0.3f, 1f);
        Assert.Equal(1f, RainRings.Globals(60f).Chance);
        var rings = ClientGraphicsSystem.RingsIn(8f);
        var g = Wetness.Of(1f, 0f, Vector2.Zero, null, 8f, rings);
        Assert.Equal(new Vector4(rings.Chance, RainRings.VisibleRadiusMetres, RainRings.Slowest.Wavenumber, RainRings.LifeSeconds), g.Rings);
        Assert.Equal(RainRings.Slowest.PhaseSpeed, g.Water.Z);
        Assert.Equal(Vector4.Zero, Wetness.Globals.Dry.Rings);
    }

    // ── Pictures ────────────────────────────────────────────────────────────────────────────────

    private const int W = 96, H = 64;

    private static Vector3 At(byte[] rgba, int x, int y)
    {
        int i = (y * W + x) * 4;
        return new Vector3(rgba[i], rgba[i + 1], rgba[i + 2]);
    }

    private static float Luma(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;

    /// <summary>A grey floor under a roof that covers x 0..10, seen from under its edge looking down at both halves.</summary>
    private static byte[] Floor(bool wet)
    {
        var boxes = new (Vector3 At, Vector3 Size)[]
        {
            (new Vector3(0f, -0.05f, 0f), new Vector3(20f, 0.1f, 20f)),
            (new Vector3(5f, 4.05f, 0f), new Vector3(10f, 0.1f, 20f)),
        };
        var world = World(boxes.Select((b, i) => Box(i + 1, b.At, b.Size)).ToArray());
        Vector3 eye = new(0f, 2f, -3f);
        var map = WetMap.Build(world, eye, size: 64, cellMetres: 0.5f);
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            // The game always gives Build the way the camera looks. Without it the meter reads only where the eye
            // stands, which is in the roof's shade (no sun, half the sky: EV 11.8), and the sunlit floor, 0.3 grey in
            // 91 klx, came out at 246 of 255 where no darkening could show. Looking at the floor, half of it open, the
            // meter reads EV 13.7 and the open floor draws 195 dry, 147 wet.
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(12f, 80), world, eye, forward: new Vector3(0f, 0f, 1f) - eye);
            foreach (var (at, size) in boxes)
            {
                var (p, n, i) = GShapes.Box(size);
                int mesh = scene.Mesh(p, n, i, baseColor: new Vector3(0.3f, 0.3f, 0.3f), roughness: 0.9f, metallic: 0f);
                scene.Place(mesh, at, Quaternion.Identity);
            }
            if (wet)
            {
                Assert.True(scene.WetCells(map.Halves(), map.Size));
                scene.Wet(Wetness.Of(1f, 0f, Vector2.Zero, map, 2f));
            }
            scene.Camera(eye, new Vector3(0f, 0f, 1f));
        }, out string error);
        Assert.True(rgba != null, error);
        return rgba!;
    }

    /// <summary>
    /// Stage 5 step 1: the same floor dry and after rain. Its open half (west of the roof's edge, on the left) is
    /// darker wet; under the roof (on the right) the floor is as it was dry.
    /// </summary>
    [GraphicsFact]
    public void Rain_darkens_the_open_floor_and_not_the_floor_under_a_roof()
    {
        byte[] dry = Floor(wet: false), wet = Floor(wet: true);
        GraphicsForTests.Keep("stage5-floor-dry", dry, W, H);
        GraphicsForTests.Keep("stage5-floor-wet", wet, W, H);
        Vector3 openDry = At(dry, W / 6, H - 8), openWet = At(wet, W / 6, H - 8);
        Vector3 coveredDry = At(dry, W * 5 / 6, H - 8), coveredWet = At(wet, W * 5 / 6, H - 8);
        _output.WriteLine($"open {openDry} dry, {openWet} wet; covered {coveredDry} dry, {coveredWet} wet");
        Assert.True(Luma(openWet) + 5 < Luma(openDry), $"the open floor is darker wet: {openWet} against {openDry}");
        Assert.True(MathF.Abs(Luma(coveredWet) - Luma(coveredDry)) < 3, $"the covered floor is dry: {coveredWet} against {coveredDry}");
    }

    private const int PW = 256, PH = 160;

    /// <summary>
    /// A grey floor with 3 mm of water standing on it and a white wall three metres off, seen from half a metre up
    /// along the water to the wall's reflection in it, in rain or not.
    /// </summary>
    private static byte[] Puddle(float rainMmPerHour)
    {
        var boxes = new (Vector3 At, Vector3 Size, float Grey)[]
        {
            (new Vector3(0f, -0.05f, 0f), new Vector3(20f, 0.1f, 20f), 0.3f),
            (new Vector3(0f, 2f, 3f), new Vector3(20f, 4f, 0.2f), 0.9f),
        };
        var world = World(boxes.Select((b, i) => Box(i + 1, b.At, b.Size)).ToArray());
        Vector3 eye = new(0f, 0.5f, 0f);
        var map = WetMap.Build(world, eye, (_, _) => 3f, size: 64, cellMetres: 0.5f);
        byte[]? rgba = Renderer.Picture(PW, PH, scene =>
        {
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(12f, 80), world, eye);
            foreach (var (at, size, grey) in boxes)
            {
                var (p, n, i) = GShapes.Box(size);
                int mesh = scene.Mesh(p, n, i, baseColor: new Vector3(grey), roughness: 0.9f, metallic: 0f);
                scene.Place(mesh, at, Quaternion.Identity);
            }
            Assert.True(scene.WetCells(map.Halves(), map.Size));
            scene.Wet(Wetness.Of(1f, 0f, Vector2.Zero, map, rainMmPerHour, ClientGraphicsSystem.RingsIn(rainMmPerHour)));
            scene.Camera(eye, new Vector3(0f, 0f, 1.5f));
        }, out string error);
        Assert.True(rgba != null, error);
        return rgba!;
    }

    /// <summary>The share of the picture's lower half (the water) whose brightness differs between two pictures by
    /// more than two levels.</summary>
    private static float Changed(byte[] one, byte[] two)
    {
        int changed = 0, count = 0;
        for (int y = PH / 2; y < PH; y++)
            for (int x = 0; x < PW; x++, count++)
            {
                int i = (y * PW + x) * 4;
                float a = Luma(new Vector3(one[i], one[i + 1], one[i + 2])), b = Luma(new Vector3(two[i], two[i + 1], two[i + 2]));
                if (MathF.Abs(a - b) > 2f) changed++;
            }
        return (float)changed / count;
    }

    /// <summary>
    /// Stage 5 step 2: standing water is still once the rain has stopped and ringed while it falls. Filament's clear
    /// coat mirrors the sky's light, not the wall, so the rings show as the sky's gradient bent; measured 7 per cent of
    /// the water changed, by up to 18 levels.
    /// </summary>
    [GraphicsFact]
    public void Rain_rings_the_standing_water()
    {
        byte[] still = Puddle(0f), ringed = Puddle(8f), stillAgain = Puddle(0f);
        GraphicsForTests.Keep("stage5-puddle-still", still, PW, PH);
        GraphicsForTests.Keep("stage5-puddle-rain", ringed, PW, PH);
        float rings = Changed(still, ringed), noise = Changed(still, stillAgain);
        _output.WriteLine($"water changed by the rain: {rings:P1}; between two still pictures: {noise:P1}");
        Assert.True(noise < 0.005f, $"still water draws the same each time: {noise:P1} changed");
        // 12-12: the rings are the bright sky's gradient bent, and PBR Neutral's shoulder (it compresses above 0.76)
        // flattens it: 0.6 per cent of the water changed by more than 2 levels against 7 per cent under ACES. Still water
        // changes by none, so the rings still show; the limit moves from 3 to 0.3 per cent.
        // 12-14: the sky in axes and physical colour is a gentler gradient to bend: 0.1 per cent of the water changed by
        // more than 2 levels (0.2 before). Still water reads 0.0 per cent. The limit moves from 0.3 to 0.05 per cent.
        Assert.True(rings > 0.0005f, $"the rain rings the water: {rings:P1} changed");
    }
}
