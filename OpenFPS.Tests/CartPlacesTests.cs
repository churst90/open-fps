using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Server.Core;
using OpenFPS.Server.Systems;

namespace OpenFPS.Tests;

/// <summary>
/// Where carts are (docs/CONTACT_IN_TIME.md section 17): the place generators put shopping carts in a bay by a food
/// shop's entrance and in a car park's cart shelter, and the city's garage has a few. Every one must stand on the floor,
/// and none may be inside a wall, a kerb, a trunk or another cart.
/// </summary>
public class CartPlacesTests : IClassFixture<RealPlaceMapTests.Loaded>
{
    private readonly RealPlaceMapTests.Loaded _places;
    public CartPlacesTests(RealPlaceMapTests.Loaded places) => _places = places;

    private static List<(Entity Entity, Vector3 At, Quaternion Turn, Vector3 Size)> Carts(World world)
    {
        var found = new List<(Entity, Vector3, Quaternion, Vector3)>();
        world.Query(new QueryDescription().WithAll<PushedComponent, Transform, ColliderComponent>(),
            (Entity e, ref Transform t, ref ColliderComponent c) => found.Add((e, t.Position, t.Rotation, c.Size)));
        return found;
    }

    /// <summary>Every cart of a map stands on the floor, in clear air, and apart from the others.</summary>
    private static int Check(MapManager maps, string id)
    {
        Assert.True(maps.TryGetMap(id, out World world, out _, out var grid, out _));
        var carts = Carts(world);
        var all = carts.Select(c => c.Entity).ToList();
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
            Assert.True(under.Max() <= foot + 0.04f, $"{name}: the floor, {under.Max():F3}, stands over its foot, {foot:F3}");
            Assert.True(under.Max() >= foot - 0.04f, $"{name}: it hangs over the floor, {under.Max():F3} under a foot of {foot:F3}");

            // In clear air: thin posts through its box, a hand from its edges and from its floor and top, touch no solid.
            for (int i = 0; i <= 2; i++)
            for (int k = 0; k <= 6; k++)
            {
                var p = at + Vector3.Transform(new Vector3((i - 1) * (hw - 0.06f), 0f, (k - 3) * (hl - 0.06f) / 3f), turn);
                const float bottom = 0.08f, radius = 0.05f;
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
}
