using System.Numerics;
using OpenFPS.Graphics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// docs/GRAPHICS.md, "Covered spaces by day": a covered floor takes the daylight its openings see reflected off the
/// outdoor surfaces, so a roofed room with a door open on a sunlit lawn is lit by the lawn near the door and less deeper
/// in, a room whose door is shut takes none, and at night nothing is added.
/// </summary>
public class CoveredDaylightTests
{
    private readonly ITestOutputHelper _output;
    public CoveredDaylightTests(ITestOutputHelper output) => _output = output;

    private static readonly CoveredDaylight.Figures Noon = new(Vector3.Normalize(new Vector3(0.3f, 0.9f, 0.2f)), 90000.0, 20000.0);

    private static int Cell(SkyMap map, float x, float z)
        => Math.Clamp((int)MathF.Floor((z - map.Origin.Y) / map.CellMetres), 0, map.Size - 1) * map.Size
           + Math.Clamp((int)MathF.Floor((x - map.Origin.X) / map.CellMetres), 0, map.Size - 1);

    private static (SkyMap Plain, SkyMap Lit) Both(string doorMaterial, CoveredDaylight.Figures day)
    {
        var world = SkyMapTests.RoomWithADoor(doorMaterial);
        var eye = new Vector3(-2f, 1.7f, 0f);
        var plain = SkyMap.Build(world, eye, size: 48);
        var lit = SkyMap.Build(world, eye, size: 48);
        CoveredDaylight.Add(lit, world, eye, day);
        return (plain, lit);
    }

    [Fact]
    public void An_open_door_lets_the_lawns_light_in_and_less_of_it_the_deeper_you_go()
    {
        var (plain, lit) = Both("", Noon);
        int byDoor = Cell(lit, 3f, 0f), middle = Cell(lit, 0f, 0f), back = Cell(lit, -3f, 0f);
        _output.WriteLine($"floor takes by the door {lit.Returned[byDoor]:F0}, middle {lit.Returned[middle]:F0}, back {lit.Returned[back]:F0} lux; "
                        + $"the roof's underside {lit.Bounce[byDoor]:F0}, {lit.Bounce[middle]:F0}, {lit.Bounce[back]:F0}");
        Assert.True(lit.Returned[byDoor] > 50f, $"by the door {lit.Returned[byDoor]:F0} lux");
        Assert.True(lit.Returned[byDoor] > lit.Returned[back], "the back takes less than the door");
        Assert.True(lit.Bounce[byDoor] > plain.Bounce[byDoor] + 50f, "the underside of the roof takes the lawn's light too");
    }

    [Fact]
    public void A_shut_door_lets_none_in_and_neither_does_night()
    {
        var (plain, shut) = Both("Wood", Noon);
        Assert.Equal(plain.Returned, shut.Returned);
        Assert.Equal(plain.Bounce, shut.Bounce);
        var (plain2, night) = Both("", CoveredDaylight.Figures.None);
        Assert.Equal(plain2.Returned, night.Returned);
        Assert.Equal(plain2.Bounce, night.Bounce);
    }

    [Fact]
    public void The_open_lawn_is_not_changed()
    {
        var (plain, lit) = Both("", Noon);
        int lawn = Cell(lit, 30f, 0f);
        Assert.Equal(plain.Returned[lawn], lit.Returned[lawn]);
        Assert.Equal(plain.Bounce[lawn], lit.Bounce[lawn]);
    }

    [Fact]
    public void Less_sky_lights_it_less()
    {
        var (_, full) = Both("", Noon);
        var (_, third) = Both("", Noon with { SkyHorizontalLux = Noon.SkyHorizontalLux / 3.0 });
        int byDoor = Cell(full, 3f, 0f);
        _output.WriteLine($"by the door {full.Returned[byDoor]:F0} lux, and with a third of the sky {third.Returned[byDoor]:F0}");
        Assert.True(third.Returned[byDoor] < full.Returned[byDoor]);
        Assert.True(third.Returned[byDoor] > 0.4f * full.Returned[byDoor], "the sun's share stays");
    }
}
