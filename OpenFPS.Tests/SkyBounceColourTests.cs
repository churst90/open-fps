using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// docs/GRAPHICS.md, "Each cell's own colour": what a covered cell's thrown light is made of on the city. The sky
/// map's single colour painted the tunnel's ceiling with the daylight's colour at noon though no daylight reached it;
/// now each cell carries the colour of the lamps and daylight that threw its light, and the tunnel stays sodium-warm
/// at noon and at night, the garage deck beside the street stays the daylight's, and a lobby stays its room lights'.
/// </summary>
public class SkyBounceColourTests
{
    private readonly ITestOutputHelper _out;
    public SkyBounceColourTests(ITestOutputHelper output) => _out = output;

    private sealed record CityData(List<EntityDefinition> Defs, TriangleWorld World, WorldSnapshot Snapshot, LampField Field);

    private static readonly Lazy<CityData> City = new(() =>
    {
        AcousticRegistry.Initialize();
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        Assert.True(maps.TryGetMap("city", out var ecs, out _, out _, out _));
        Assert.True(maps.TryGetGeometry("city", out var geometry));
        var defs = EntityDefinitionFactory.StaticDefinitions(ecs);
        var snapshot = new WorldSnapshot();
        foreach (var d in defs)
            snapshot.Entities[d.EntityId] = new EntitySnapshot { Id = d.EntityId, Definition = d, Transform = d.Transform };
        return new CityData(defs, geometry.World, snapshot, ClientGraphicsSystem.LampsOf(snapshot));
    });

    private static int Cell(SkyMap map, float x, float z)
        => Math.Clamp((int)MathF.Floor((z - map.Origin.Y) / map.CellMetres), 0, map.Size - 1) * map.Size
           + Math.Clamp((int)MathF.Floor((x - map.Origin.X) / map.CellMetres), 0, map.Size - 1);

    private static Vector3 Luminous(Vector3 c)
    {
        float y = 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
        return y > 1e-6f ? c / y : Vector3.One;
    }

    private (SkyMap Map, Vector3 LampColour, Vector3 FinalColour, float[] LampBounce, float[] LampReturned, CoveredDaylight.Figures Day)
        Build(Vector3 eye, float hour)
    {
        var city = City.Value;
        var light = ClientGraphicsSystem.LightAt(hour, 80);
        double ambient = ClientGraphicsSystem.AmbientLux(light);
        var on = city.Field.On(ambient, hour < 12f);
        var sky = ClearSky.Make(light.SunTo, ClearSky.CubeSize, ClientGraphicsSystem.Bands, ClearSky.GlowOf(on, eye));
        var day = ClientGraphicsSystem.DaylightOf(light, sky.HorizontalLux, sky.HorizontalColour);
        var map = SkyMap.Build(city.World, eye, lamps: on);
        var lampColour = map.BounceColour;
        var lampBounce = (float[])map.Bounce.Clone();
        var lampReturned = (float[])map.Returned.Clone();
        CoveredDaylight.Add(map, city.World, eye, day);
        return (map, lampColour, map.BounceColour, lampBounce, lampReturned, day);
    }

    [Fact]
    public void MeasureTheCityMapAtNoon()
    {
        var city = City.Value;
        _out.WriteLine($"city: {city.Defs.Count} definitions, {city.World.TriangleCount} triangles, {city.Field.All.Count} lamps");
        var tunnelEye = new Vector3(0f, 1.8f, -250f);
        var (map, lampColour, finalColour, lampBounce, lampReturned, day) = Build(tunnelEye, 12f);
        _out.WriteLine($"tunnel map: origin ({map.Origin.X}, {map.Origin.Y}), lamp-only colour {lampColour}, final colour {finalColour}");
        _out.WriteLine($"daylight: sun normal {day.SunNormalLux:F1} lux, sky horizontal {day.SkyHorizontalLux:F1} lux, colour {day.Colour}");
        for (float z = -290f; z <= -250f; z += 10f)
        {
            int i = Cell(map, 0f, z);
            _out.WriteLine($"  tunnel cell x 0, z {z}: bounce lamp {lampBounce[i]:F1} -> final {map.Bounce[i]:F1} "
                           + $"(daylight {map.Bounce[i] - lampBounce[i]:F1}), returned lamp {lampReturned[i]:F1} -> final {map.Returned[i]:F1} "
                           + $"(daylight {map.Returned[i] - lampReturned[i]:F1}), colour {map.ThrownColour[i]}, covered share {map.Covered[i]:F3}");
        }

        // The garage's deck beside the street: the picture spot (9.2, 72.4) at the feet height 0.1, as /tp.
        var garageEye = new Vector3(9.2f, 1.8f, 72.4f);
        var (garage, garageLamp, garageFinal, garageLampBounce, garageLampReturned, _) = Build(garageEye, 12f);
        _out.WriteLine($"garage map: origin ({garage.Origin.X}, {garage.Origin.Y}), lamp-only colour {garageLamp}, final colour {garageFinal}");
        for (float x = -13f; x >= -23f; x -= 2f)
        {
            int i = Cell(garage, x, 73f);
            _out.WriteLine($"  garage cell x {x}, z 73: bounce lamp {garageLampBounce[i]:F1} -> final {garage.Bounce[i]:F1} "
                           + $"(daylight {garage.Bounce[i] - garageLampBounce[i]:F1}), returned lamp {garageLampReturned[i]:F1} -> final {garage.Returned[i]:F1} "
                           + $"(daylight {garage.Returned[i] - garageLampReturned[i]:F1}), colour {garage.ThrownColour[i]}, covered share {garage.Covered[i]:F3}");
        }
    }

    [Fact]
    public void The_tunnels_ceiling_cells_take_the_sodium_fittings_colour_at_noon_and_at_night()
    {
        var eye = new Vector3(0f, 1.8f, -250f);
        foreach (float hour in new[] { 12f, 23f })
        {
            var (map, _, _, lampBounce, lampReturned, day) = Build(eye, hour);
            _out.WriteLine($"tunnel at hour {hour}: daylight {day.Any} ({day.Colour}), map colour {map.ThrownColour[Cell(map, 0f, -270f)]}");
            foreach (float z in new[] { -280f, -270f, -260f, -250f })
            {
                int i = Cell(map, 0f, z);
                var colour = map.ThrownColour[i];
                _out.WriteLine($"  z {z}: colour {colour}, bounce {map.Bounce[i]:F1} (lamp {lampBounce[i]:F1}), "
                               + $"returned {map.Returned[i]:F1} (lamp {lampReturned[i]:F1})");
                Assert.True(colour.Z < 0.25f * colour.X, $"hour {hour}, z {z}: blue well under red: {colour}");
                Assert.True(colour.X > colour.Y && colour.Y > colour.Z, $"hour {hour}, z {z}: sodium's warm order: {colour}");
                Assert.InRange(MathF.Abs(map.Bounce[i] - lampBounce[i]), 0f, 1e-3f);
                Assert.InRange(MathF.Abs(map.Returned[i] - lampReturned[i]), 0f, 1e-3f);
            }
        }
    }

    [Fact]
    public void The_garage_deck_cell_beside_the_street_takes_the_daylights_colour_at_noon()
    {
        var eye = new Vector3(9.2f, 1.8f, 72.4f);
        var (map, lampColour, _, _, _, day) = Build(eye, 12f);
        var dayColour = day.Colour == default ? Vector3.One : day.Colour;
        int i = Cell(map, -13f, 73f);
        var colour = map.ThrownColour[i];
        _out.WriteLine($"garage x -13, z 73: colour {colour}, daylight {dayColour}, lamps-only map colour {lampColour}, "
                       + $"bounce {map.Bounce[i]:F1} lux");
        Assert.True(map.Bounce[i] > 100f, $"the deck is lit by daylight: {map.Bounce[i]:F1} lux");
        Assert.InRange(Vector3.Distance(colour, dayColour), 0f, 0.05f);
        Assert.True(Vector3.Distance(colour, dayColour) < Vector3.Distance(colour, lampColour), "nearer the daylight than the lamps");
    }

    [Fact]
    public void A_lobby_lit_by_room_lights_alone_takes_their_colour_and_not_the_streets()
    {
        var eye = new Vector3(60f, 1.8f, 114f);
        var (map, _, _, lampBounce, lampReturned, day) = Build(eye, 12f);
        var dayColour = day.Colour == default ? Vector3.One : day.Colour;
        int i = Cell(map, 65f, 113f);
        var colour = map.ThrownColour[i];
        var tile = LightCards.Of("Tile");
        var expected = Luminous(ColourTemperature.Linear(Lamps.Panel.Kelvin)
                                * Luminous(tile.Color * (1f - tile.Metallic)));
        _out.WriteLine($"lobby x 65, z 113: colour {colour}, 4000 K panel on tile {expected}, daylight {dayColour}, "
                       + $"bounce {map.Bounce[i]:F1} (lamp {lampBounce[i]:F1}), returned {map.Returned[i]:F1} (lamp {lampReturned[i]:F1})");
        Assert.InRange(MathF.Abs(map.Bounce[i] - lampBounce[i]), 0f, 1e-3f);
        Assert.InRange(MathF.Abs(map.Returned[i] - lampReturned[i]), 0f, 1e-3f);
        Assert.InRange(Vector3.Distance(colour, expected), 0f, 0.05f);
        Assert.True(Vector3.Distance(colour, dayColour) > 0.2f, $"not the daylight's: {colour} against {dayColour}");
    }

    [Fact]
    public void A_cells_colour_is_the_same_whatever_the_order_of_building()
    {
        var city = City.Value;
        var light = ClientGraphicsSystem.LightAt(12f, 80);
        var on = city.Field.On(ClientGraphicsSystem.AmbientLux(light), false);
        var reversed = Enumerable.Reverse(on).ToList();
        var tunnelEye = new Vector3(0f, 1.8f, -250f);
        var garageEye = new Vector3(9.2f, 1.8f, 72.4f);
        SkyMap BuildAt(Vector3 eye, IReadOnlyList<Lamp> lamps)
        {
            var sky = ClearSky.Make(light.SunTo, ClearSky.CubeSize, ClientGraphicsSystem.Bands, ClearSky.GlowOf(on, eye));
            var day = ClientGraphicsSystem.DaylightOf(light, sky.HorizontalLux, sky.HorizontalColour);
            var map = SkyMap.Build(city.World, eye, lamps: lamps);
            CoveredDaylight.Add(map, city.World, eye, day);
            return map;
        }
        var tunnelFirst = BuildAt(tunnelEye, on);
        var garageSecond = BuildAt(garageEye, on);
        var garageFirst = BuildAt(garageEye, reversed);
        var tunnelSecond = BuildAt(tunnelEye, reversed);
        for (int i = 0; i < tunnelFirst.ThrownColour.Length; i++)
        {
            Assert.InRange(Vector3.Distance(tunnelFirst.ThrownColour[i], tunnelSecond.ThrownColour[i]), 0f, 1e-5f);
            Assert.InRange(Vector3.Distance(garageSecond.ThrownColour[i], garageFirst.ThrownColour[i]), 0f, 1e-5f);
        }
        _out.WriteLine($"tunnel z -270 colour {tunnelFirst.ThrownColour[Cell(tunnelFirst, 0f, -270f)]}, "
                       + $"reversed and built second {tunnelSecond.ThrownColour[Cell(tunnelSecond, 0f, -270f)]}");
    }
}
