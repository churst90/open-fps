using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Server.Core;

namespace OpenFPS.Tests;

/// <summary>
/// The generator's shop shelves have a body-sized spot on the floor in front of them, the spot the listening list
/// gives: a shelf against a wall is no use if a player cannot stand at its stock.
/// </summary>
public class ShelfStandingSpotTests : IClassFixture<RealPlaceMapTests.Loaded>
{
    private readonly RealPlaceMapTests.Loaded _places;

    public ShelfStandingSpotTests(RealPlaceMapTests.Loaded places) => _places = places;

    [Theory]
    [InlineData("magnolia_tx", "Dollar General", "-1179.1 1193.2 -2.6")]
    [InlineData("magnolia_tx", "Country Food Market", "-1033.3 1095.5 -3.0")]
    [InlineData("albany_or", "7-Eleven", "225.4 43.3 -0.5")]
    public void A_shop_shelf_has_a_standing_spot_in_front(string id, string shop, string typed)
    {
        var place = _places.Get(id);
        Assert.True(place.Manager.TryGetMap(id, out var world, out _, out var grid, out _));
        Entity shelf = Entity.Null;
        world.Query(new QueryDescription().WithAll<StockComponent, Transform, ColliderComponent, NameComponent>(),
            (Entity e, ref StockComponent _, ref Transform _, ref ColliderComponent _, ref NameComponent name) =>
            { if (shelf == Entity.Null && name.Name.Contains(shop, StringComparison.OrdinalIgnoreCase)) shelf = e; });
        Assert.NotEqual(Entity.Null, shelf);

        var t = world.Get<Transform>(shelf);
        var collider = world.Get<ColliderComponent>(shelf);
        var rotation = t.Rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : t.Rotation;
        var front = Vector3.Transform(Vector3.UnitZ, rotation);
        float foot = t.Position.Y - collider.Size.Y / 2f;
        var inFront = t.Position + front * (collider.Size.Z / 2f + 1.0f);
        var spot = StandingSpots.In(world, grid, new Vector3(inFront.X, foot + 1.2f, inFront.Z),
                                    Quaternion.Identity, new Vector3(1f, 2.4f, 1f));

        Assert.NotNull(spot);
        Assert.Equal(typed, StandingSpots.Typed(spot.Value));
    }
}
