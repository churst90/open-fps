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
/// docs/GRAPHICS.md, "Each cell's own colour": what a covered cell's thrown light is made of at noon on the city,
/// measured on the sky map the client builds at the tunnel and beside the garage. The tunnel's ceiling is a single
/// colour for the whole map before the fix, so it takes the daylight's blue at noon though it has no daylight.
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
    public void MeasureTheCityMapAtNoonBeforeTheFix()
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
                           + $"(daylight {map.Returned[i] - lampReturned[i]:F1}), covered share {map.Covered[i]:F3}");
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
                           + $"(daylight {garage.Returned[i] - garageLampReturned[i]:F1}), covered share {garage.Covered[i]:F3}");
        }
    }
    private static Vector3 Luminous(Vector3 c)
    {
        float y = 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
        return y > 1e-6f ? c / y : Vector3.One;
    }

    [Fact]
    public void MeasureAfterFixAndUpDownDifference()
    {
        var city = City.Value;
        foreach (var (name, eye) in new[] { ("tunnel", new Vector3(0f, 1.8f, -250f)), ("garage", new Vector3(9.2f, 1.8f, 72.4f)) })
        {
            var light = ClientGraphicsSystem.LightAt(12f, 80);
            double ambient = ClientGraphicsSystem.AmbientLux(light);
            var on = city.Field.On(ambient, false);
            var sky = ClearSky.Make(light.SunTo, ClearSky.CubeSize, ClientGraphicsSystem.Bands, ClearSky.GlowOf(on, eye));
            var day = ClientGraphicsSystem.DaylightOf(light, sky.HorizontalLux, sky.HorizontalColour);
            var lampMap = SkyMap.Build(city.World, eye, lamps: on);
            var dayMap = SkyMap.Build(city.World, eye, lamps: Array.Empty<Lamp>());
            CoveredDaylight.Add(dayMap, city.World, eye, day);
            var map = SkyMap.Build(city.World, eye, lamps: on);
            CoveredDaylight.Add(map, city.World, eye, day);
            _out.WriteLine($"{name} after fix: fallback {map.BounceColour}");
            if (name == "tunnel")
                foreach (float z in new[] { -290f, -280f, -270f, -260f, -250f })
                {
                    int i = Cell(map, 0f, z);
                    _out.WriteLine($"  tunnel z {z}: colour {map.ThrownColour[i]} bounce {map.Bounce[i]:F1} returned {map.Returned[i]:F1}");
                }
            else
                foreach (float x in new[] { -13f, -15f, -17f, -19f, -21f, -23f })
                {
                    int i = Cell(map, x, 73f);
                    _out.WriteLine($"  garage x {x}: colour {map.ThrownColour[i]} bounce {map.Bounce[i]:F1} returned {map.Returned[i]:F1}");
                }
            float maxDiff = 0f;
            double sumDiff = 0; int count = 0;
            Vector3? worstUp = null, worstDown = null; float worst = 0f; int worstI = -1;
            for (int i = 0; i < map.Bounce.Length; i++)
            {
                float ul = lampMap.Bounce[i], dl = lampMap.Returned[i], ud = dayMap.Bounce[i], dd = dayMap.Returned[i];
                if (ul + dl + ud + dd <= 0f) continue;
                var lc = lampMap.ThrownColour[i];
                var up = Luminous(lc * ul + day.Colour * ud);
                var down = Luminous(lc * dl + day.Colour * dd);
                float d = MathF.Max(MathF.Abs(up.X - down.X), MathF.Max(MathF.Abs(up.Y - down.Y), MathF.Abs(up.Z - down.Z)));
                maxDiff = MathF.Max(maxDiff, d);
                sumDiff += d; count++;
                if (d > worst) { worst = d; worstUp = up; worstDown = down; worstI = i; }
            }
            _out.WriteLine($"  {name}: up/down colour difference over {count} lit cells: mean {sumDiff / Math.Max(1, count):F4}, max {maxDiff:F4} "
                           + $"at cell ({worstI % map.Size}, {worstI / map.Size}) up {worstUp} down {worstDown}");
        }
    }

}
