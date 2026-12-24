using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// docs/GRAPHICS.md section 7.3: the sky map lights each surface by its own view of the sky. A lawn's cells are all
/// open, a roofed room's floor sees none while the lawn outside its door sees all of it, and past the map's edge
/// its edge cells carry on.
/// </summary>
public class SkyMapTests
{
    private readonly ITestOutputHelper _output;
    public SkyMapTests(ITestOutputHelper output) => _output = output;

    private static SolidSpec Box(int owner, Vector3 at, Vector3 size, string material = "Concrete")
        => new(owner, at, Quaternion.Identity, size,
               EntityGeometry.SurfaceOf(material, size, 0, 0, false, 0, 0, emitter: false, moves: false, doorLeaf: false));

    private static TriangleWorld World(params SolidSpec[] solids)
        => new TriangleWorldBuilder(250f).Build(solids, Array.Empty<SolidSpec>());

    /// <summary>A lawn with a roofed 8 m room on it, its east wall open from x 4 between z -1 and 1: a door 2 m wide.</summary>
    internal static TriangleWorld RoomWithADoor(string doorMaterial = "")
        => World(RoomWithADoorBoxes(doorMaterial).Select((b, i) => Box(i + 1, b.At, b.Size, b.Material)).ToArray());

    /// <summary>The room's boxes, and with <paramref name="doorMaterial"/> a leaf of it in the doorway.</summary>
    internal static List<(Vector3 At, Vector3 Size, string Material)> RoomWithADoorBoxes(string doorMaterial = "")
    {
        var boxes = new List<(Vector3 At, Vector3 Size, string Material)>
        {
            (new Vector3(0f, -0.05f, 0f), new Vector3(80f, 0.1f, 80f), "Concrete"),     // lawn
            (new Vector3(0f, 3.05f, 0f), new Vector3(8.2f, 0.1f, 8.2f), "Concrete"),    // roof
            (new Vector3(-4.05f, 1.5f, 0f), new Vector3(0.1f, 3f, 8f), "Concrete"),     // west wall
            (new Vector3(0f, 1.5f, -4.05f), new Vector3(8f, 3f, 0.1f), "Concrete"),     // south wall
            (new Vector3(0f, 1.5f, 4.05f), new Vector3(8f, 3f, 0.1f), "Concrete"),      // north wall
            (new Vector3(4.05f, 1.5f, -2.5f), new Vector3(0.1f, 3f, 3f), "Concrete"),   // east wall, south of the door
            (new Vector3(4.05f, 1.5f, 2.5f), new Vector3(0.1f, 3f, 3f), "Concrete"),    // east wall, north of the door
            (new Vector3(4.05f, 2.5f, 0f), new Vector3(0.1f, 1f, 2f), "Concrete"),      // over the door
        };
        if (doorMaterial != "") boxes.Add((new Vector3(4.05f, 1f, 0f), new Vector3(0.05f, 2f, 2f), doorMaterial));
        return boxes;
    }

    [Fact]
    public void A_lawn_is_open_everywhere_and_no_world_is_the_open_sky()
    {
        var lawn = SkyMap.Build(World(Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(200f, 0.1f, 200f))), new Vector3(0f, 1.7f, 0f),
                                size: 16);
        Assert.All(lawn.Open, v => Assert.Equal(1f, v));
        Assert.All(lawn.Covered, v => Assert.Equal(1f, v));
        var none = SkyMap.Build(null, Vector3.Zero, size: 8);
        Assert.All(none.Open, v => Assert.Equal(1f, v));
        Assert.All(none.Covered, v => Assert.Equal(1f, v));
    }

    [Fact]
    public void A_roofed_rooms_floor_sees_little_and_the_lawn_by_its_door_all()
    {
        var world = RoomWithADoor();
        var map = SkyMap.Build(world, new Vector3(-2f, 1.7f, 0f), size: 48);
        float back = map.At(new Vector3(-3f, 0f, 1f), covered: true);
        float byDoor = map.At(new Vector3(3f, 0f, 0f), covered: true);
        float lawn = map.At(new Vector3(30f, 0f, 0f), covered: false);
        float roof = map.At(new Vector3(0f, 3.1f, 0f), covered: false);
        _output.WriteLine($"back of the room {back:F2}, by the door {byDoor:F2}, lawn {lawn:F2}, roof {roof:F2}");
        Assert.True(back < 0.05f, $"the back of the room sees almost no sky: {back:F2}");
        Assert.True(byDoor > back, $"the floor by the door sees more of it: {byDoor:F2} against {back:F2}");
        Assert.True(byDoor < 0.5f, $"but far from all: {byDoor:F2}");
        Assert.Equal(1f, lawn);
        Assert.True(roof > 0.95f, $"the roof's top is out in the open: {roof:F2}");
    }

    [Fact]
    public void Glass_lets_the_sky_into_a_room()
    {
        var eye = new Vector3(2f, 1.7f, 0f);
        float open = SkyMap.Build(RoomWithADoor(), eye, size: 16).At(new Vector3(3f, 0f, 0f), covered: true);
        float glass = SkyMap.Build(RoomWithADoor("Glass"), eye, size: 16).At(new Vector3(3f, 0f, 0f), covered: true);
        float wood = SkyMap.Build(RoomWithADoor("Wood"), eye, size: 16).At(new Vector3(3f, 0f, 0f), covered: true);
        Assert.Equal(open, glass);
        Assert.True(wood < open, $"a wooden door keeps the sky out: {wood:F2} against {open:F2}");
    }

    [Fact]
    public void Past_the_edge_the_edge_cells_carry_on_and_the_texture_holds_both_shares()
    {
        var map = SkyMap.Build(RoomWithADoor(), new Vector3(-2f, 1.7f, 0f), size: 8);
        Assert.Equal(map.At(new Vector3(map.Origin.X + 0.5f, 0f, map.Origin.Y + 0.5f), covered: true),
                     map.At(new Vector3(map.Origin.X - 500f, 0f, map.Origin.Y - 500f), covered: true));
        var halves = map.Halves();
        Assert.Equal(8 * 8 * 4, halves.Length);
        for (int i = 0; i < map.Open.Length; i++)
        {
            Assert.Equal(map.Open[i], (float)BitConverter.UInt16BitsToHalf(halves[4 * i]), 3);
            Assert.Equal(map.Covered[i], (float)BitConverter.UInt16BitsToHalf(halves[4 * i + 1]), 3);
            Assert.Equal(map.Bounce[i], (float)BitConverter.UInt16BitsToHalf(halves[4 * i + 2]), 3);
            Assert.Equal(map.Returned[i], (float)BitConverter.UInt16BitsToHalf(halves[4 * i + 3]), 3);
        }
    }

    [Fact]
    public void A_lit_floor_under_cover_throws_its_light_up_and_its_ceiling_sends_part_back()
    {
        // A panel under the room's roof and one outside its south wall (12-10: a garage's ceiling drew black between its
        // panels). The room's floor throws up what the panel puts on it, its concrete ceiling sends half of that back
        // down, the lamp outside lights nothing inside, and the lawn throws nothing up: only what is covered is lit so.
        var panel = new Luminaire(3600, 4000, 60, 80);
        var inside = new Lamp(1, new Vector3(0f, 2.95f, 0f), -Vector3.UnitY, panel, false);
        var outside = new Lamp(2, new Vector3(0f, 2.95f, -9f), -Vector3.UnitY, panel, false);
        var eye = new Vector3(-2f, 1.7f, 0f);
        var world = RoomWithADoor();
        var lit = SkyMap.Build(world, eye, size: 16, lamps: new[] { inside, outside });
        var dark = SkyMap.Build(world, eye, size: 16);
        var shut = SkyMap.Build(world, eye, size: 16, lamps: new[] { outside });
        int Cell(float x, float z) => (int)((z - lit.Origin.Y) / lit.CellMetres) * lit.Size + (int)((x - lit.Origin.X) / lit.CellMetres);

        int under = Cell(0.5f, 0.5f);
        var concrete = LightCards.Of("Concrete");
        float rho = Vector3.Dot(concrete.Color, new Vector3(0.2126f, 0.7152f, 0.0722f));
        double most = rho * inside.Illuminance(Vector3.Zero, Vector3.UnitY) / (1.0 - rho * rho);
        _output.WriteLine($"under the panel the floor throws up {lit.Bounce[under]:F1} lux, at most {most:F1}; "
                          + $"its ceiling {lit.Returned[under]:F1} back down; colour {lit.BounceColour}");
        Assert.InRange(lit.Bounce[under], 0.1 * most, most);
        Assert.Equal(rho * lit.Bounce[under], lit.Returned[under], 2);
        Assert.Equal(0f, lit.Bounce[Cell(-16f, 0.5f)]);
        Assert.All(dark.Bounce, b => Assert.Equal(0f, b));
        Assert.All(shut.Bounce, b => Assert.Equal(0f, b));
        Assert.True(lit.BounceColour.Z < lit.BounceColour.X, "4000 K on grey concrete is warm of white");
    }
    [Fact]
    public void Each_cells_colour_is_its_own_and_the_texture_holds_it_with_the_maps_colour_where_none_threw()
    {
        // Two rooms' worth of space with one warm panel in the room: the cell under it takes the panel's colour, the cell
        // far outside takes the map's fallback colour, and the colour texture carries the same cells as half floats.
        var panel = new Luminaire(3600, 2700, 60, 80);
        var lamp = new Lamp(1, new Vector3(0f, 2.95f, 0f), -Vector3.UnitY, panel, false);
        var world = RoomWithADoor();
        var eye = new Vector3(-2f, 1.7f, 0f);
        var lit = SkyMap.Build(world, eye, size: 16, lamps: new[] { lamp });
        static float Luma(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
        int Cell(float x, float z) => (int)((z - lit.Origin.Y) / lit.CellMetres) * lit.Size + (int)((x - lit.Origin.X) / lit.CellMetres);
        int under = Cell(0.5f, 0.5f), far = Cell(-16f, 0.5f);
        _output.WriteLine($"under the panel {lit.ThrownColour[under]}, far {lit.ThrownColour[far]}, map {lit.BounceColour}");
        Assert.True(lit.ThrownColour[under].Z < lit.ThrownColour[under].X, "the panel's colour is warm");
        Assert.Equal(1f, Luma(lit.ThrownColour[under]), 3);
        Assert.Equal(lit.BounceColour, lit.ThrownColour[far]);
        var colours = lit.ColourHalves();
        Assert.Equal(16 * 16 * 4, colours.Length);
        for (int i = 0; i < lit.ThrownColour.Length; i++)
        {
            Assert.InRange(MathF.Abs(lit.ThrownColour[i].X - (float)BitConverter.UInt16BitsToHalf(colours[4 * i])), 0f, 0.005f);
            Assert.InRange(MathF.Abs(lit.ThrownColour[i].Y - (float)BitConverter.UInt16BitsToHalf(colours[4 * i + 1])), 0f, 0.005f);
            Assert.InRange(MathF.Abs(lit.ThrownColour[i].Z - (float)BitConverter.UInt16BitsToHalf(colours[4 * i + 2])), 0f, 0.005f);
            Assert.Equal(1f, (float)BitConverter.UInt16BitsToHalf(colours[4 * i + 3]), 3);
        }
    }

}
