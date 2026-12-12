using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using Xunit;
using Xunit.Abstractions;
using GShapes = OpenFPS.Graphics.Shapes;

namespace OpenFPS.Tests;

/// <summary>
/// Stage 5 step 6 of docs/GRAPHICS.md: dirt and worn paths. The wet map finds the ground under each cover and which of
/// it is out of doors, so an eave keeps its dirt and a room, even behind a wall thinner than a cell, keeps none;
/// traffic soils what is near the road and low; the map's walks wear the grass, and only the grass; and the pictures
/// show it, each measured against the same scene clean.
/// </summary>
public class SoilingTests
{
    private readonly ITestOutputHelper _output;
    public SoilingTests(ITestOutputHelper output) => _output = output;

    private static SolidSpec Box(int owner, Vector3 at, Vector3 size, string material = "Concrete")
        => new(owner, at, Quaternion.Identity, size,
               EntityGeometry.SurfaceOf(material, size, 0, 0, false, 0, 0, emitter: false, moves: false, doorLeaf: false));

    private static TriangleWorld World(IEnumerable<(Vector3 At, Vector3 Size, string Material)> boxes)
        => new TriangleWorldBuilder(250f).Build(boxes.Select((b, i) => Box(i + 1, b.At, b.Size, b.Material)).ToArray(),
                                                Array.Empty<SolidSpec>());

    /// <summary>A box from its low and high corners.</summary>
    private static (Vector3 At, Vector3 Size, string Material) Span(Vector3 lo, Vector3 hi, string material = "Concrete")
        => ((lo + hi) * 0.5f, hi - lo, material);

    /// <summary>
    /// A ground, and a room of 0.2 m walls on x 4..10, z -3..3, 3 m high, whose roof reaches 2 m west past its wall
    /// over z -4..0 (an eave over a pavement) and ends at the wall over z 0..4; and a bench, its seat 0.45 m up.
    /// </summary>
    private static List<(Vector3 At, Vector3 Size, string Material)> Room()
        => new()
        {
            Span(new(-20f, -0.1f, -20f), new(20f, 0f, 20f)),
            Span(new(4f, 0f, -3f), new(4.2f, 3f, 3f)),
            Span(new(9.8f, 0f, -3f), new(10f, 3f, 3f)),
            Span(new(4f, 0f, -3f), new(10f, 3f, -2.8f)),
            Span(new(4f, 0f, 2.8f), new(10f, 3f, 3f)),
            Span(new(2f, 3f, -4f), new(10f, 3.2f, 0f)),
            Span(new(4f, 3f, 0f), new(10f, 3.2f, 4f)),
            Span(new(-6f, 0.4f, 6f), new(-4f, 0.45f, 6.5f)),
        };

    private static int Cell(WetMap map, float x, float z)
    {
        Assert.True(map.CellOf(new Vector3(x, 0f, z), out int c, out int r));
        return r * map.Size + c;
    }

    [Fact]
    public void Covered_ground_under_an_eave_keeps_dirt_and_a_room_behind_a_thin_wall_keeps_none()
    {
        var world = World(Room());
        var map = WetMap.Build(world, new Vector3(0f, 1.6f, 0f), soiling: Soiling.None, size: 64, cellMetres: 0.5f);
        int eave = Cell(map, 3f, -2f), room = Cell(map, 7f, 0f), open = Cell(map, 0f, 0f);
        int northOfEave = Cell(map, 3f, 2f), bench = Cell(map, -5f, 6.25f);
        _output.WriteLine($"floor under the eave {map.Floor[eave] + map.BaseY:F2} m, in the room {map.Floor[room] + map.BaseY:F2} m; "
                          + $"dirt under the eave {map.Sheltered[eave]:F3}, in the room {map.Sheltered[room]:F3}, "
                          + $"on the open ground {map.Exposed[open]:F3}");
        Assert.Equal(0f, map.Floor[eave] + map.BaseY, 2);
        Assert.Equal(0f, map.Floor[room] + map.BaseY, 2);
        Assert.True(float.IsNaN(map.Floor[open]), "open ground has no cover");
        Assert.True(float.IsNaN(map.Floor[northOfEave]), "where the roof ends at the wall, the ground is open");
        Assert.True(float.IsNaN(map.Floor[bench]), "a bench's seat is too low to be a cover");
        Assert.Equal(Soiling.Background, map.Sheltered[eave], 3);
        Assert.Equal(0f, map.Sheltered[room]);
        Assert.Equal(Soiling.Background, map.Exposed[open], 3);
        // Every covered cell inside the walls is swept.
        for (float x = 4.5f; x < 9.8f; x += 0.5f)
            for (float z = -2.5f; z < 2.8f; z += 0.5f)
                Assert.Equal(0f, map.Sheltered[Cell(map, x, z)]);
    }

    [Fact]
    public void Traffic_soils_what_is_near_the_road_and_low()
    {
        var road = new Soiling.Line(new[] { new Vector3(-10f, 0f, -40f), new Vector3(-10f, 0f, 40f) }, 6f);
        var soiling = new Soiling(new[] { road }, Array.Empty<Soiling.Line>());
        var boxes = Room();
        boxes.Add(Span(new(20f, 0f, -2f), new(22f, 12f, 2f)));
        var map = WetMap.Build(World(boxes), new Vector3(0f, 1.6f, 0f), soiling: soiling, size: 128, cellMetres: 0.5f);
        float kerb = map.Exposed[Cell(map, -6.75f, 0f)], ten = map.Exposed[Cell(map, 3f, 10f)];
        float far = map.Exposed[Cell(map, 18f, 10f)], roof = map.Exposed[Cell(map, 21f, 0f)];
        _output.WriteLine($"settling on the ground at the kerb {kerb:F3}, 10 m on {ten:F3}, 25 m on {far:F3}; on a roof 12 m up {roof:F3}; "
                          + $"under the eave 10 m from the kerb {map.Sheltered[Cell(map, 3f, -2f)]:F3}");
        Assert.Equal(Soiling.Background + Soiling.Traffic * MathF.Exp(-0.25f / Soiling.TrafficReachMetres), kerb, 3);
        Assert.True(kerb > ten && ten > far && far > Soiling.Background);
        Assert.True(roof < map.Exposed[Cell(map, 19f, 0f)], "a roof 12 m up takes less than the ground beside it");
        int eave = Cell(map, 3f, -2f);
        float middle = map.Origin.X + (eave % map.Size + 0.5f) * map.CellMetres;
        Assert.Equal(Soiling.Deposit(middle + 7f, 0f, 0f), map.Sheltered[eave], 3);
    }

    [Fact]
    public void A_walk_wears_the_grass_along_it_and_not_the_paving()
    {
        var boxes = new List<(Vector3 At, Vector3 Size, string Material)>
        {
            Span(new(-20f, -0.1f, -20f), new(0f, 0f, 20f), "Grass"),
            Span(new(0f, -0.1f, -20f), new(20f, 0f, 20f)),
        };
        // The walk runs along a row of cells' middles, so the next row's middles are half a metre off it.
        var world = World(boxes);
        float z = WetMap.Build(world, new Vector3(0f, 1.6f, 0f), size: 64, cellMetres: 0.5f).Origin.Y + 16.25f;
        var walk = new Soiling.Line(new[] { new Vector3(-15f, 0f, z), new Vector3(15f, 0f, z) }, 0f);
        var soiling = new Soiling(Array.Empty<Soiling.Line>(), new[] { walk });
        var map = WetMap.Build(world, new Vector3(0f, 1.6f, 0f), soiling: soiling, size: 64, cellMetres: 0.5f);
        float on = map.Exposed[Cell(map, -5f, z)], edge = map.Exposed[Cell(map, -5f, z + 0.5f)];
        float off = map.Exposed[Cell(map, -5f, z + 2f)], paved = map.Exposed[Cell(map, 5f, z)];
        _output.WriteLine($"grass on the walk {on:F3}, half a metre off {edge:F3}, two metres off {off:F3}; paving on the walk {paved:F3}");
        Assert.Equal(-Soiling.Worn, on, 3);
        Assert.Equal(-Soiling.Wear(0.5f), edge, 3);
        Assert.Equal(Soiling.Background, off, 3);
        Assert.Equal(Soiling.Background, paved, 3);
    }

    [Fact]
    public void The_map_holds_no_dirt_without_soiling_and_packs_four_halves_a_cell()
    {
        var map = WetMap.Build(World(Room()), new Vector3(0f, 1.6f, 0f), size: 16, cellMetres: 0.5f);
        Assert.All(map.Sheltered, v => Assert.Equal(0f, v));
        Assert.All(map.Exposed, v => Assert.Equal(0f, v));
        var soiled = WetMap.Build(World(Room()), new Vector3(0f, 1.6f, 0f), soiling: Soiling.None, size: 16, cellMetres: 0.5f);
        var halves = soiled.Halves();
        Assert.Equal(16 * 16 * 4, halves.Length);
        int i = Cell(soiled, 0f, 0f);
        Assert.Equal(soiled.Exposed[i], (float)BitConverter.UInt16BitsToHalf(halves[4 * i + 3]), 3);
    }

    [Fact]
    public void Deposit_and_wear_follow_their_laws()
    {
        Assert.Equal(Soiling.Background + Soiling.Traffic, Soiling.Deposit(0f, 0f, 0f), 5);
        Assert.Equal(Soiling.Background + Soiling.Traffic / MathF.E, Soiling.Deposit(Soiling.TrafficReachMetres, 0f, 0f), 5);
        Assert.Equal(Soiling.Background + Soiling.Traffic / MathF.E, Soiling.Deposit(0f, 5f + Soiling.TrafficHeightMetres, 5f), 5);
        Assert.Equal(Soiling.Background, Soiling.Deposit(float.PositiveInfinity, 0f, float.NaN));
        Assert.Equal(Soiling.Worn, Soiling.Wear(0f));
        Assert.Equal(Soiling.Worn, Soiling.Wear(Soiling.WornHalfWidthMetres));
        Assert.Equal(0f, Soiling.Wear(Soiling.WornHalfWidthMetres + Soiling.WornFadeMetres));
    }

    private static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string here = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, ".."));

    [Fact]
    public void The_shader_keeps_the_dirts_height_and_the_soils_colour_in_step()
    {
        string fs = File.ReadAllText(Path.Combine(RepoRoot(), "OpenFPS.Native", "Filament", "native", "wet.fs"));
        static float Const(string text, string name)
        {
            var m = System.Text.RegularExpressions.Regex.Match(text, $@"const float {name} = ([0-9.]+);");
            Assert.True(m.Success, name);
            return float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        }
        Assert.Equal(Soiling.TrafficHeightMetres, Const(fs, "grimeHeight"));
        var soil = System.Text.RegularExpressions.Regex.Match(fs, @"const vec3 soilColor = vec3\(([0-9.]+), ([0-9.]+), ([0-9.]+)\);");
        Assert.True(soil.Success);
        var dirt = LightCards.Of("Dirt").Color;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal(dirt, new Vector3(float.Parse(soil.Groups[1].Value, inv), float.Parse(soil.Groups[2].Value, inv),
                                       float.Parse(soil.Groups[3].Value, inv)));
    }

    [Fact]
    public void The_roads_message_carries_the_maps_walks_and_the_client_soils_by_them()
    {
        var map = new MapData
        {
            Roads = new List<RoadData> { new() { Id = "a", Centreline = new() { new(0f, 0f, 0f), new(0f, 0f, 50f) }, WidthMetres = 7f } },
            Vehicles = new List<VehicleData>
            {
                new() { Preset = "walker", RoadStart = new(1f, 0f, 2f), RoadEnd = new(30f, 0f, 2f) },
                new() { Preset = "i4_economy", RoadStart = new(0f, 0f, 0f), RoadEnd = new(0f, 0f, 50f) },
                new() { Preset = "walker", Track = "loop" },
            },
        };
        var data = RoadMapData.FromJson(MapRoadsBuilder.Build(map, Array.Empty<CrossingRails>()).ToJson())!;
        var only = Assert.Single(data.Walks);
        Assert.Equal(new Vector3(1f, 0f, 2f), only.Start);
        Assert.Equal(new Vector3(30f, 0f, 2f), only.End);
        var soiling = ClientGraphicsSystem.SoilingOf(data);
        Assert.Equal(7f, Assert.Single(soiling.Roads).WidthMetres);
        Assert.Equal(2, Assert.Single(soiling.Walks).Points.Count);
    }

    // ── Pictures ────────────────────────────────────────────────────────────────────────────────

    private const int W = 128, H = 96;

    private static float Luma(byte[] rgba, int x, int y)
    {
        int i = (y * W + x) * 4;
        return 0.2126f * rgba[i] + 0.7152f * rgba[i + 1] + 0.0722f * rgba[i + 2];
    }

    /// <summary>The mean of a box of pixels, red, green and blue.</summary>
    private static Vector3 Mean(byte[] rgba, int x0, int y0, int x1, int y1)
    {
        var sum = Vector3.Zero;
        int n = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++, n++)
            {
                int i = (y * W + x) * 4;
                sum += new Vector3(rgba[i], rgba[i + 1], rgba[i + 2]);
            }
        return sum / n;
    }

    private static float Luma(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;

    /// <summary>A scene drawn at noon with its map soiled or clean, each box a light grey or its material's colour.</summary>
    private static byte[] Draw(List<(Vector3 At, Vector3 Size, string Material)> boxes, Vector3 eye, Vector3 forward,
                               Soiling? soiling)
    {
        var world = World(boxes);
        var map = WetMap.Build(world, eye, soiling: soiling, size: 128, cellMetres: 0.5f);
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(12f, 80), world, eye);
            foreach (var (at, size, material) in boxes)
            {
                var (p, n, i) = GShapes.Box(size);
                var colour = material == "Concrete" ? new Vector3(0.5f) : LightCards.Of(material).Color;
                int mesh = scene.Mesh(p, n, i, baseColor: colour, roughness: 0.9f, metallic: 0f);
                scene.Place(mesh, at, Quaternion.Identity);
            }
            Assert.True(scene.WetCells(map.Halves(), map.Size));
            scene.Wet(Wetness.Of(0f, 0f, Vector2.Zero, map));
            scene.Camera(eye, eye + forward);
        }, out string error);
        Assert.True(rgba != null, error);
        return rgba!;
    }

    /// <summary>
    /// The room's west wall seen from the west, a road 14 m off: its southern half under the eave, its northern half
    /// open. Dirt darkens both, the half under the eave most, measured as each half's brightness soiled over its brightness clean.
    /// </summary>
    [GraphicsFact]
    public void The_wall_under_the_eave_is_dirtier_than_the_open_wall()
    {
        var boxes = Room();
        var road = new Soiling.Line(new[] { new Vector3(-10f, 0f, -40f), new Vector3(-10f, 0f, 40f) }, 6f);
        var soiling = new Soiling(new[] { road }, Array.Empty<Soiling.Line>());
        Vector3 eye = new(-4f, 1.5f, 0f), forward = new(1f, 0f, 0f);
        byte[] clean = Draw(boxes, eye, forward, null), soiled = Draw(boxes, eye, forward, soiling);
        GraphicsForTests.Keep("stage5-eave-clean", clean, W, H);
        GraphicsForTests.Keep("stage5-eave-soiled", soiled, W, H);
        // Looking east, north is on the left: the open half there, the eave's half on the right. The wall fills the
        // middle band between the ground and the roof.
        float Ratio(int x0, int x1) => Luma(Mean(soiled, x0, H / 3, x1, H / 2)) / MathF.Max(1f, Luma(Mean(clean, x0, H / 3, x1, H / 2)));
        float open = Ratio(W / 8, W * 3 / 8), sheltered = Ratio(W * 5 / 8, W * 7 / 8);
        _output.WriteLine($"soiled over clean: the open wall {open:F3}, under the eave {sheltered:F3}; "
                          + $"clean levels {Luma(Mean(clean, W / 8, H / 3, W * 3 / 8, H / 2)):F1} and {Luma(Mean(clean, W * 5 / 8, H / 3, W * 7 / 8, H / 2)):F1}");
        Assert.True(open < 0.99f, $"the open wall takes some dirt: {open:F3}");
        Assert.True(sheltered < open - 0.03f, $"the wall under the eave takes more: {sheltered:F3} against {open:F3}");
    }

    /// <summary>A tall wall at a road's kerb: soot darkens its foot more than its top.</summary>
    [GraphicsFact]
    public void Soot_from_the_road_darkens_a_walls_foot_more_than_its_top()
    {
        var boxes = new List<(Vector3 At, Vector3 Size, string Material)>
        {
            Span(new(-40f, -0.1f, -40f), new(40f, 0f, 40f)),
            Span(new(4f, 0f, -20f), new(5f, 14f, 20f)),
        };
        var road = new Soiling.Line(new[] { new Vector3(0f, 0f, -40f), new Vector3(0f, 0f, 40f) }, 7f);
        var soiling = new Soiling(new[] { road }, Array.Empty<Soiling.Line>());
        Vector3 eye = new(-14f, 7f, 0f), forward = new(1f, 0f, 0f);
        byte[] clean = Draw(boxes, eye, forward, null), soiled = Draw(boxes, eye, forward, soiling);
        GraphicsForTests.Keep("stage5-soot-clean", clean, W, H);
        GraphicsForTests.Keep("stage5-soot-soiled", soiled, W, H);
        float Ratio(int y0, int y1) => Luma(Mean(soiled, W / 4, y0, W * 3 / 4, y1)) / MathF.Max(1f, Luma(Mean(clean, W / 4, y0, W * 3 / 4, y1)));
        // The wall spans the picture's height from 14 m 18 m off; its foot is low in the picture, its top high.
        float top = Ratio(H / 8, H / 4), foot = Ratio(H * 5 / 8, H * 3 / 4);
        _output.WriteLine($"soiled over clean: the wall's upper part {top:F3}, its lower part {foot:F3}");
        Assert.True(foot < top - 0.03f, $"the foot is darker: {foot:F3} against {top:F3}");
    }

    /// <summary>A lawn with a walk across it, seen from above: the walk shows the soil, browner than the grass beside it.</summary>
    [GraphicsFact]
    public void A_walk_across_a_lawn_shows_the_soil()
    {
        var boxes = new List<(Vector3 At, Vector3 Size, string Material)> { Span(new(-30f, -0.1f, -30f), new(30f, 0f, 30f), "Grass") };
        var walk = new Soiling.Line(new[] { new Vector3(-30f, 0f, 0f), new Vector3(30f, 0f, 0f) }, 0f);
        var soiling = new Soiling(Array.Empty<Soiling.Line>(), new[] { walk });
        Vector3 eye = new(0f, 6f, 0f), forward = Vector3.Normalize(new Vector3(0.001f, -1f, 0f));
        byte[] soiled = Draw(boxes, eye, forward, soiling);
        GraphicsForTests.Keep("stage5-walk", soiled, W, H);
        // Looking straight down with north up the picture, the walk runs east and west across its middle row.
        int[] rows = Enumerable.Range(0, H).ToArray();
        float Redness(int y) { var c = Mean(soiled, W / 4, y, W * 3 / 4, y + 1); return c.X / MathF.Max(1f, c.Y); }
        int middle = rows.OrderByDescending(Redness).First();
        float onWalk = Redness(middle), lawn = Redness(H / 8);
        _output.WriteLine($"red over green on the walk (row {middle}) {onWalk:F2}, on the lawn {lawn:F2}; "
                          + $"walk {Mean(soiled, W / 4, middle, W * 3 / 4, middle + 1)}, lawn {Mean(soiled, W / 4, H / 8, W * 3 / 4, H / 8 + 1)}");
        Assert.InRange(middle, H / 2 - 6, H / 2 + 6);
        // 12-12: PBR Neutral keeps the grass's own hue where ACES pushed it, so the gap fell from over 0.3 to 0.26
        // (1.05 against 0.79); the walk is still the redder by a fifth of the grass's ratio.
        Assert.True(onWalk > lawn + 0.2f, $"the walk is browner: {onWalk:F2} against {lawn:F2}");
    }
}
