using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Server.Core;
using OpenFPS.Server.Systems;
using OpenFPS.Sound.Core;

namespace OpenFPS.Tests;

/// <summary>
/// Where pushed things are (docs/CONTACT_IN_TIME.md sections 17 and 21): the place generators put shopping carts in a bay
/// by a food shop's entrance and in a car park's cart shelter, and the city's garage has a few; they put wheelie bins and
/// prams by houses, a hand truck and a flat-bed trolley at a food shop's back, and the city has luggage trolleys in its
/// terminal. Every one must stand on the floor, and none may be inside a wall, a kerb, a trunk or another thing.
/// </summary>
public class CartPlacesTests : IClassFixture<RealPlaceMapTests.Loaded>
{
    private readonly RealPlaceMapTests.Loaded _places;
    public CartPlacesTests(RealPlaceMapTests.Loaded places) => _places = places;

    /// <summary>The pushed things of one key ("cart", "bin", ...) on a map.</summary>
    private static List<(Entity Entity, Vector3 At, Quaternion Turn, Vector3 Size)> Things(World world, string key)
    {
        var found = new List<(Entity, Vector3, Quaternion, Vector3)>();
        world.Query(new QueryDescription().WithAll<PushedComponent, Transform, ColliderComponent>(),
            (Entity e, ref PushedComponent p, ref Transform t, ref ColliderComponent c) =>
            { if (p.Key == key) found.Add((e, t.Position, t.Rotation, c.Size)); });
        return found;
    }

    private static List<(Entity Entity, Vector3 At, Quaternion Turn, Vector3 Size)> Carts(World world) => Things(world, "cart");

    private static List<(Entity Entity, Vector3 At, Quaternion Turn, Vector3 Size)> AllPushed(World world)
        => PushedBuild.All.SelectMany(b => Things(world, b.Key)).ToList();

    /// <summary>Every cart of a map stands on the floor, in clear air, and apart from the others.</summary>
    private static int Check(MapManager maps, string id, string key = "cart")
    {
        Assert.True(maps.TryGetMap(id, out World world, out _, out var grid, out _));
        var carts = Things(world, key);
        var all = AllPushed(world).Select(c => c.Entity).ToList();
        foreach (var (cart, at, turn, size) in carts)
        {
            string name = $"{id} cart #{cart.Id} at {at.X:F2}, {at.Z:F2}";
            float foot = at.Y - size.Y / 2f;
            float hw = size.X / 2f, hl = size.Z / 2f;

            // On the floor: the floor under its four corners and middle never stands over its foot, and under at least
            // one it is the foot. A cart on a slope rests on its high side; the physics settles it.
            var under = new List<float>();
            foreach (var (u, v) in new[] { (-1f, -1f), (-1f, 1f), (1f, -1f), (1f, 1f), (0f, 0f) })
            {
                var p = at + Vector3.Transform(new Vector3(u * (hw - 0.05f), 0f, v * (hl - 0.05f)), turn);
                float g = PhysicsUtils.GetGroundHeight(world, grid, new Vector3(p.X, foot + 0.3f, p.Z), all, out _);
                under.Add(g);
            }
            // The server grades ground round a house's slab in a way the generator cannot repeat, so a bin or pram by a house
            // may stand a few centimetres off its floor; a cart's apron is clear of any such grade.
            float slack = key == "cart" ? 0.04f : 0.15f;
            Assert.True(under.Max() <= foot + slack, $"{name}: the floor, {under.Max():F3}, stands over its foot, {foot:F3}");
            Assert.True(under.Max() >= foot - slack, $"{name}: it hangs over the floor, {under.Max():F3} under a foot of {foot:F3}");

            // In clear air: thin posts through its box, a hand from its edges and from its floor and top, touch no solid.
            for (int i = 0; i <= 2; i++)
            for (int k = 0; k <= 6; k++)
            {
                var p = at + Vector3.Transform(new Vector3((i - 1) * (hw - 0.06f), 0f, (k - 3) * (hl - 0.06f) / 3f), turn);
                float bottom = 0.08f + (slack - 0.04f); const float radius = 0.05f;
                float height = size.Y - 0.05f - bottom;
                bool hit = MovementSystem.CheckCollision(world, grid, new Vector3(p.X, foot + bottom - 0.4f, p.Z), radius, height + 0.4f, cart);
                Assert.False(hit, $"{name}: its box is inside something solid near {p.X:F2}, {p.Z:F2}");
            }
        }

        // Apart from one another: no cart's corner inside another's box.
        for (int a = 0; a < carts.Count; a++)
        for (int b = 0; b < carts.Count; b++)
        {
            if (a == b || Vector3.Distance(carts[a].At, carts[b].At) > 3f) continue;
            var (_, at, turn, size) = carts[a];
            foreach (var (u, v) in new[] { (-1f, -1f), (-1f, 1f), (1f, -1f), (1f, 1f) })
            {
                var corner = at + Vector3.Transform(new Vector3(u * size.X / 2f, 0f, v * size.Z / 2f), turn);
                Assert.False(GeometryUtils.IsPointInOBB(corner, carts[b].At, carts[b].Size, carts[b].Turn),
                    $"{id}: carts #{carts[a].Entity.Id} and #{carts[b].Entity.Id} overlap");
            }
        }
        return carts.Count;
    }

    /// <summary>Every kind of pushed thing the generators place stands right on every map, and the rules put each where
    /// it belongs: bins and prams by homes, a hand truck and a flat-bed at Magnolia's food shop and the city's garage,
    /// luggage trolleys only in the city's terminal. No map has a hospital, so none has a hospital bed.</summary>
    [Theory]
    [InlineData("magnolia_tx", "bin", 100, 300)]
    [InlineData("magnolia_tx", "pram", 5, 100)]
    [InlineData("magnolia_tx", "handtruck", 1, 1)]
    [InlineData("magnolia_tx", "flatbed", 1, 1)]
    [InlineData("magnolia_tx", "luggage", 0, 0)]
    [InlineData("magnolia_tx", "bed", 0, 0)]
    [InlineData("albany_or", "bin", 100, 300)]
    [InlineData("albany_or", "pram", 1, 100)]
    [InlineData("albany_or", "bed", 0, 0)]
    [InlineData("city", "bin", 30, 64)]
    [InlineData("city", "pram", 3, 10)]
    [InlineData("city", "handtruck", 1, 1)]
    [InlineData("city", "flatbed", 1, 1)]
    [InlineData("city", "luggage", 8, 8)]
    [InlineData("city", "bed", 0, 0)]
    public void Every_kind_of_pushed_thing_stands_on_the_floor_where_its_rule_puts_it(string id, string key, int min, int max)
    {
        var maps = id == "city" ? DoorChoiceTests.Maps : _places.Get(id).Manager;
        Assert.InRange(Check(maps, id, key), min, max);
    }

    [Fact]
    public void Magnolias_Dollar_General_has_its_bay_of_carts()
    {
        var maps = _places.Get("magnolia_tx").Manager;
        int n = Check(maps, "magnolia_tx");
        Assert.InRange(n, 4, 6);
        // By the shop's entrance: every cart within 8 m of the door.
        Assert.True(maps.TryGetMap("magnolia_tx", out World world, out _, out _, out _));
        Vector3 door = default;
        world.Query(new QueryDescription().WithAll<NameComponent, Transform>(), (ref NameComponent name, ref Transform t) =>
        { if (name.Name == "Dollar General entrance") door = t.Position; });
        Assert.NotEqual(default, door);
        foreach (var cart in Carts(world))
            Assert.InRange(Vector3.Distance(new Vector3(cart.At.X, 0f, cart.At.Z), new Vector3(door.X, 0f, door.Z)), 0f, 8f);
    }

    /// <summary>Albany's mapped area has no supermarket (its places are an industrial estate, a college and houses; its
    /// only Target is a distribution centre), so the rule puts none there; what it did put must still stand right.</summary>
    [Fact]
    public void Albany_has_no_food_shop_and_so_no_carts_but_those_it_has_stand_right()
        => Assert.InRange(Check(_places.Get("albany_or").Manager, "albany_or"), 0, 40);

    [Fact]
    public void The_citys_garage_has_a_few_carts_on_its_ground_deck()
    {
        var maps = DoorChoiceTests.Maps;
        Assert.InRange(Check(maps, "city"), 3, 5);
        Assert.True(maps.TryGetMap("city", out World world, out _, out _, out _));
        foreach (var cart in Carts(world))
        {
            Assert.InRange(cart.At.X, -122f, -20f);
            Assert.InRange(cart.At.Z, 20f, 104f);
            Assert.InRange(cart.At.Y, 0.2f, 1.3f);
        }
    }

    /// <summary>The /tp spots handed to Cody for the carts (docs/LISTEN_QUEUE.md): a metre and a half beside the second cart
    /// of a row, on the side the carts' open air is, standable as the server's own teleport finds it.</summary>
    [Theory]
    [InlineData("magnolia_tx", 0f, -1f, "-1175.8 1171.1 -2.9")]
    [InlineData("city", 1f, 0f, "-119.6 60.0 0.3")]
    public void The_spot_beside_a_cart_is_standable(string id, float sideX, float sideZ, string typed)
    {
        var maps = id == "city" ? DoorChoiceTests.Maps : _places.Get(id).Manager;
        Assert.True(maps.TryGetMap(id, out World world, out _, out var grid, out _));
        var cart = Carts(world).OrderBy(c => c.At.X).ThenBy(c => c.At.Z).ElementAt(1);
        var at = cart.At + new Vector3(sideX, 0f, sideZ) * 1.5f;
        var spot = StandingSpots.In(world, grid, new Vector3(at.X, cart.At.Y - cart.Size.Y / 2f, at.Z), Quaternion.Identity, new Vector3(0.2f, 0.4f, 0.2f));
        Assert.Equal(typed, spot is { } s ? StandingSpots.Typed(s) : "none");
    }

    /// <summary>The /tp spots for the other pushed things (docs/LISTEN_QUEUE.md): a metre and a half beside the middle one of
    /// each kind, in the order the map lists them from the west, standable as the server's own teleport finds it.</summary>
    [Theory]
    [InlineData("magnolia_tx", "bin", 1f, 0f, "-112.9 985.2 2.4")]
    [InlineData("magnolia_tx", "pram", 1f, 0f, "88.0 1004.7 2.0")]
    [InlineData("magnolia_tx", "handtruck", 1f, 0f, "-1157.1 1180.7 -3.0")]
    [InlineData("magnolia_tx", "flatbed", 1f, 0f, "-1156.9 1187.2 -3.0")]
    [InlineData("city", "bin", 1f, 0f, "-328.0 -29.9 0.2")]
    [InlineData("city", "pram", 1f, 0f, "-343.8 -18.2 0.2")]
    [InlineData("city", "handtruck", 1f, 0f, "-119.6 63.4 0.3")]
    [InlineData("city", "flatbed", 1f, 0f, "-118.6 63.4 0.3")]
    [InlineData("city", "luggage", 1f, 0f, "198.5 66.0 0.1")]
    public void The_spot_beside_each_other_pushed_thing_is_standable(string id, string key, float sideX, float sideZ, string typed)
    {
        var maps = id == "city" ? DoorChoiceTests.Maps : _places.Get(id).Manager;
        Assert.True(maps.TryGetMap(id, out World world, out _, out var grid, out _));
        var things = Things(world, key).OrderBy(c => c.At.X).ThenBy(c => c.At.Z).ToList();
        var t = things[things.Count / 2];
        var at = t.At + new Vector3(sideX, 0f, sideZ) * 1.5f;
        var spot = StandingSpots.In(world, grid, new Vector3(at.X, t.At.Y - t.Size.Y / 2f, at.Z), Quaternion.Identity, new Vector3(0.2f, 0.4f, 0.2f));
        Assert.Equal(typed, spot is { } s ? StandingSpots.Typed(s) : "none");
    }
}
