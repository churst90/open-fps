using System.Numerics;
using Arch.Core;
using OpenFPS.Audio.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Sound.Core;

namespace OpenFPS.Tests;

/// <summary>
/// Taking one thing from among several and shop shelves' stock (docs/OPEN_WORLD.md 4.2 and 4.3), on the real
/// town the generators make: one thing is taken at once, several open a list most nearly in front first, a
/// chosen thing is taken directly, a shelf's count falls and rises, and a cart is a container whose load is
/// its contents.
/// </summary>
public class TakeFromSeveralTests : IClassFixture<RealPlaceMapTests.Loaded>
{
    private readonly RealPlaceMapTests.Loaded _places;
    private readonly string _id = "magnolia_tx";
    private static int _next = 1000;

    public TakeFromSeveralTests(RealPlaceMapTests.Loaded places) => _places = places;

    private (MapManager Maps, World World, Dictionary<int, Entity> Lookup, HandsService Hands) Place()
    {
        var p = _places.Get(_id);
        return (p.Manager, p.Ecs, LoadLookup(p.Ecs), new HandsService(p.Manager));
    }

    private static Dictionary<int, Entity> LoadLookup(World world)
    {
        var lookup = new Dictionary<int, Entity>();
        world.Query(new QueryDescription().WithAll<Transform>(), (Entity e) => lookup[e.Id] = e);
        return lookup;
    }

    private UserSession Player(World world, MapManager maps, Vector3 feet, float yaw, string? name = null)
    {
        int connection = Interlocked.Increment(ref _next);
        string username = name ?? $"taker{connection}";
        var entity = world.Create(
            new PlayerComponent { ConnectionId = connection, Username = username, Yaw = yaw },
            EntityType.Player,
            new Transform { Position = feet, Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0f, 0f) },
            new Velocity { Linear = Vector3.Zero },
            new MaterialComponent { Material = "Generic" },
            new NameComponent { Name = username },
            new HandsComponent(),
            new ColliderComponent
            {
                Shape = ColliderShape.Cylinder,
                Size = new Vector3(PhysicsConstants.PlayerRadius * 2, PhysicsConstants.PlayerHeight,
                                   PhysicsConstants.PlayerRadius * 2),
                IsSolid = true,
            });
        maps.IndexEntity(_id, entity);
        return new UserSession { ConnectionId = connection, Username = username, Entity = entity, CurrentMapId = _id };
    }

    private static Entity Shelf(World world, string shop)
    {
        Entity found = Entity.Null;
        world.Query(new QueryDescription().WithAll<StockComponent, Transform, NameComponent>(),
            (Entity e, ref StockComponent _, ref Transform _, ref NameComponent name) =>
            { if (found == Entity.Null && name.Name.Contains(shop, StringComparison.OrdinalIgnoreCase)) found = e; });
        Assert.NotEqual(Entity.Null, found);
        return found;
    }

    private static void SetStock(World world, Entity shelf, params int[] counts)
    {
        ref var stock = ref world.Get<StockComponent>(shelf);
        for (int i = 0; i < stock.Lines.Count; i++)
            stock.Lines[i].Count = i < counts.Length ? counts[i] : 0;
    }

    /// <summary>Stands a player in front of a shelf, facing the shelf or one of its product slots.</summary>
    private UserSession AtShelf(World world, MapManager maps, Entity shelf, int faceSlot = -1, int offset = 0)
    {
        var t = world.Get<Transform>(shelf);
        var collider = world.Get<ColliderComponent>(shelf);
        var rotation = t.Rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : t.Rotation;
        var front = Vector3.Transform(Vector3.UnitZ, rotation);
        float foot = t.Position.Y - collider.Size.Y / 2f;
        var stand = t.Position + front * (collider.Size.Z / 2f + 1.0f) + new Vector3(offset * 0.2f, 0f, 0f);
        stand.Y = foot;

        Vector3 target = t.Position;
        if (faceSlot >= 0)
        {
            int n = world.Get<StockComponent>(shelf).Lines.Count;
            float across = n <= 1 ? 0f : (faceSlot - (n - 1) / 2f) * (collider.Size.X * 0.6f / (n - 1));
            target = t.Position + Vector3.Transform(
                new Vector3(across, collider.Size.Y * 0.3f, collider.Size.Z * 0.25f), rotation);
        }
        var direction = target - stand;
        direction.Y = 0f;
        float yaw = MathF.Atan2(direction.X, direction.Z);
        return Player(world, maps, stand, yaw);
    }

    private static Entity LooseItem(World world, MapManager maps, string name, Vector3 at, float massKg = 1f)
    {
        var entity = world.Create(
            new Transform { Position = at, Rotation = Quaternion.Identity },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.2f, 0.1f, 0.2f), IsSolid = false },
            new MaterialComponent { Material = "Metal", Variant = "0" },
            new IdentityComponent { Name = name },
            new ItemComponent { MassKg = massKg, Hands = 1, WorthCents = 0 },
            EntityType.StaticObject);
        maps.IndexEntity("magnolia_tx", entity);
        return entity;
    }

    [Fact]
    public void One_thing_in_reach_is_taken_at_once()
    {
        var (maps, world, lookup, hands) = Place();
        var shelf = Shelf(world, "Dollar General");
        SetStock(world, shelf, 1, 0, 0);
        var product = world.Get<StockComponent>(shelf).Lines[0].Product;
        var player = AtShelf(world, maps, shelf);

        var options = hands.ListInReach(player, -1, out string message);

        Assert.Null(options);
        Assert.Contains("You take the", message);
        Assert.Contains(maps.Prefabs[product].Name, message);
        Assert.Equal(0, world.Get<StockComponent>(shelf).Lines[0].Count);
        var right = world.Get<HandsComponent>(player.Entity).RightEntityId;
        Assert.True(right >= 0);
        maps.TryGetMap(_id, out _, out _, out _, out var fresh);
        Assert.Equal(product, world.Get<IdentityComponent>(fresh[right]).PrefabId);
    }

    [Fact]
    public void Three_things_open_a_list_ordered_by_facing()
    {
        var (maps, world, _, hands) = Place();
        var shelf = Shelf(world, "Dollar General");
        SetStock(world, shelf, 3, 2, 1);
        var stock = world.Get<StockComponent>(shelf);
        var names = stock.Lines.Select(l => maps.Prefabs[l.Product].Name).ToList();
        var player = AtShelf(world, maps, shelf, faceSlot: 0);

        var options = hands.ListInReach(player, -1, out string message);

        Assert.NotNull(options);
        var fromShelf = options.Where(o => o.Kind == ReachTake.Shelf && o.EntityId == shelf.Id).ToList();
        Assert.Equal(3, fromShelf.Count);
        Assert.Equal(stock.Lines[0].Product, fromShelf[0].Product);
        Assert.Contains(names[0], fromShelf[0].Label);
        Assert.Contains("shelf", fromShelf[0].Label);
        Assert.Contains("3", fromShelf[0].Label);
        // Facing the first slot, the other two are further round: the list is by facing, not by slot order.
        Assert.Equal(stock.Lines[1].Product, fromShelf[1].Product);
        Assert.Equal(stock.Lines[2].Product, fromShelf[2].Product);
    }

    [Fact]
    public void A_chosen_thing_is_taken_directly()
    {
        var (maps, world, _, hands) = Place();
        var at = new Vector3(400f, 0f, 400f);
        var first = LooseItem(world, maps, "Torch", at + new Vector3(0f, 0f, 0.4f), 0.4f);
        var chosen = LooseItem(world, maps, "Crowbar", at + new Vector3(0f, 0f, 1.5f), 2f);
        float yaw = 0f;
        var player = Player(world, maps, at, yaw);

        var options = hands.ListInReach(player, chosen.Id, out string message);

        Assert.Null(options);
        Assert.Contains("Crowbar", message);
        Assert.Equal(chosen.Id, world.Get<HandsComponent>(player.Entity).RightEntityId);
        Assert.False(world.Has<HeldComponent>(first));
    }

    [Fact]
    public void A_shelfs_count_falls_by_one_per_take_and_rises_when_one_goes_back()
    {
        var (maps, world, lookup, hands) = Place();
        var shelf = Shelf(world, "KC's Convenience");
        SetStock(world, shelf, 2, 0, 0);
        var product = world.Get<StockComponent>(shelf).Lines[0].Product;
        var player = AtShelf(world, maps, shelf);

        Assert.True(hands.TakeOption(player, ReachTake.Shelf, shelf.Id, product, out string took), took);
        Assert.Equal(1, world.Get<StockComponent>(shelf).Lines[0].Count);
        maps.TryGetMap(_id, out _, out _, out _, out var fresh);
        var held = HandsService.Holding(world, player.Entity, fresh).Right;
        Assert.NotNull(held);

        Assert.True(hands.Drop(player, "", out string put), put);
        Assert.Contains("back on the shelf", put);
        Assert.Equal(2, world.Get<StockComponent>(shelf).Lines[0].Count);
        Assert.False(world.IsAlive(held!.Value));
        Assert.Equal(-1, world.Get<HandsComponent>(player.Entity).RightEntityId);
    }

    [Fact]
    public void Taking_while_holding_a_cart_puts_it_in_and_says_so()
    {
        var (maps, world, _, hands) = Place();
        var shelf = Shelf(world, "Country Food Market");
        SetStock(world, shelf, 1, 0, 0);
        var product = world.Get<StockComponent>(shelf).Lines[0].Product;
        var player = AtShelf(world, maps, shelf, offset: 2);
        var cart = maps.SpawnPrefab(_id, "shopping_cart", world.Get<Transform>(player.Entity).Position + new Vector3(0.5f, 0f, 0.5f));
        world.Add(player.Entity, new PushingComponent { Thing = cart.Id });

        var options = hands.ListInReach(player, -1, out string message);

        Assert.Null(options);
        Assert.Contains("Into the shopping cart", message);
        Assert.Contains("1 thing in it", message);
        Assert.Equal(0, world.Get<StockComponent>(shelf).Lines[0].Count);
        Assert.Equal(-1, world.Get<HandsComponent>(player.Entity).RightEntityId);
        Assert.Single(world.Get<ContainerComponent>(cart).ItemEntityIds);
        var read = hands.ReadContainer(player, cart);
        Assert.Contains(maps.Prefabs[product].Name, read);
        Assert.Contains("1 thing in it", read);
    }

    [Fact]
    public void Letting_go_and_pressing_G_at_the_cart_lists_its_contents()
    {
        var (maps, world, _, hands) = Place();
        var shelf = Shelf(world, "Country Food Market");
        SetStock(world, shelf, 0, 0, 0);
        var player = AtShelf(world, maps, shelf, offset: 2);
        var cart = maps.SpawnPrefab(_id, "shopping_cart", world.Get<Transform>(player.Entity).Position + new Vector3(0.5f, 0f, 0.5f));
        world.Add(player.Entity, new PushingComponent { Thing = cart.Id });
        SetStock(world, shelf, 1, 0, 0);
        var product = world.Get<StockComponent>(shelf).Lines[0].Product;
        Assert.True(hands.ListInReach(player, -1, out string put) == null && put.Contains("Into the shopping cart"), put);
        world.Remove<PushingComponent>(player.Entity);
        SetStock(world, shelf, 0, 0, 0);

        var options = hands.ListInReach(player, -1, out string message);

        Assert.NotNull(options);
        var ours = world.Get<ContainerComponent>(cart).ItemEntityIds.ToHashSet();
        var inCart = Assert.Single(options, o => o.Kind == ReachTake.Cart && ours.Contains(o.EntityId));
        Assert.Contains(maps.Prefabs[product].Name, inCart.Label);
        Assert.Contains("in the shopping cart", inCart.Label);
        Assert.True(hands.TakeOption(player, inCart.Kind, inCart.EntityId, inCart.Product, out message), message);
        Assert.Equal(-1, world.Get<HandsComponent>(player.Entity).LeftEntityId);
        Assert.Equal(product, world.Get<IdentityComponent>(HandsService.Holding(world, player.Entity, Live(maps)).Right!.Value).PrefabId);
        Assert.Empty(world.Get<ContainerComponent>(cart).ItemEntityIds);
    }

    private static Dictionary<int, Entity> Live(MapManager maps)
    {
        Assert.True(maps.TryGetMap("magnolia_tx", out _, out _, out _, out var lookup));
        return lookup;
    }

    [Fact]
    public void A_full_cart_refuses_by_mass_with_a_spoken_reason()
    {
        var (maps, world, lookup, hands) = Place();
        var shelf = Shelf(world, "Country Food Market");
        SetStock(world, shelf, 1, 0, 0);
        var product = world.Get<StockComponent>(shelf).Lines[0].Product;
        var player = AtShelf(world, maps, shelf);

        var cart = maps.SpawnPrefab(_id, "shopping_cart", player.Entity == Entity.Null ? Vector3.Zero : world.Get<Transform>(player.Entity).Position + new Vector3(1f, 0f, 0f));
        var weight = LooseItem(world, maps, "Test weight", world.Get<Transform>(cart).Position, massKg: 39.8f);
        maps.TryGetMap(_id, out _, out _, out _, out var fresh);
        Containers.Put(world, cart, weight, fresh);
        world.Add(player.Entity, new PushingComponent { Thing = cart.Id });

        Assert.Null(hands.ListInReach(player, -1, out string message));
        Assert.Contains("kilograms", message);
        Assert.Contains("will not go in", message);
        Assert.Equal(1, world.Get<StockComponent>(shelf).Lines[0].Count);
        Assert.Single(world.Get<ContainerComponent>(cart).ItemEntityIds);
    }

    [Fact]
    public void A_full_cart_refuses_by_volume_with_a_spoken_reason()
    {
        var (maps, world, lookup, hands) = Place();
        var shelf = Shelf(world, "Country Food Market");
        SetStock(world, shelf, 1, 0, 0);
        var player = AtShelf(world, maps, shelf);

        var cart = maps.SpawnPrefab(_id, "shopping_cart", world.Get<Transform>(player.Entity).Position + new Vector3(1f, 0f, 0f));
        var bulky = world.Create(
            new Transform { Position = world.Get<Transform>(cart).Position, Rotation = Quaternion.Identity },
            new MaterialComponent { Material = "Generic", Variant = "0" },
            new IdentityComponent { Name = "Test crate" },
            new ItemComponent
            {
                MassKg = 1f, Hands = 1, ShapeKind = OpenFPS.Acoustics.ItemShapeKind.Block,
                ShapeSize = new Vector3(1f, 1f, 1f),
            },
            EntityType.StaticObject);
        maps.IndexEntity(_id, bulky);
        maps.TryGetMap(_id, out _, out _, out _, out var fresh);
        Containers.Put(world, cart, bulky, fresh);
        world.Add(player.Entity, new PushingComponent { Thing = cart.Id });

        Assert.Null(hands.ListInReach(player, -1, out string message));
        Assert.Contains("litres", message);
        Assert.Contains("will not go in", message);
        Assert.Equal(1, world.Get<StockComponent>(shelf).Lines[0].Count);
        Assert.Single(world.Get<ContainerComponent>(cart).ItemEntityIds);
    }

    [Fact]
    public void A_carts_load_follows_its_contents()
    {
        var (maps, world, lookup, _) = Place();
        var cart = maps.SpawnPrefab(_id, "shopping_cart", new Vector3(420f, 0f, 420f));
        Assert.Equal(0f, EntityDefinitionFactory.From(world, cart).LoadKg);
        Assert.Equal("empty", CartLoad.NameFor("cart", EntityDefinitionFactory.From(world, cart).LoadKg));

        var weight = LooseItem(world, maps, "Test weight", new Vector3(420f, 0f, 420f), massKg: 4f);
        maps.TryGetMap(_id, out _, out _, out _, out var fresh);
        Containers.Put(world, cart, weight, fresh);

        Assert.Equal(4f, world.Get<ContainerComponent>(cart).LoadKg, 2);
        Assert.Equal(4f, EntityDefinitionFactory.From(world, cart).LoadKg, 2);
        // Heard as the loaded cart, whose takes the game stores; a thing with no basket stays empty, never a load key
        // it would have to solve live.
        Assert.Equal("loaded", CartLoad.NameFor("cart", EntityDefinitionFactory.From(world, cart).LoadKg));
        Assert.Equal("empty", CartLoad.NameFor("bed", EntityDefinitionFactory.From(world, cart).LoadKg));

        maps.TryGetMap(_id, out _, out _, out _, out fresh);
        Containers.Take(world, cart, weight, fresh);
        Assert.Equal(0f, world.Get<ContainerComponent>(cart).LoadKg, 2);
        Assert.Equal("empty", CartLoad.NameFor("cart", EntityDefinitionFactory.From(world, cart).LoadKg));
    }

    [Fact]
    public void Two_players_taking_the_last_tin_one_gets_it()
    {
        var (maps, world, _, hands) = Place();
        var shelf = Shelf(world, "Dollar General");
        SetStock(world, shelf, 1, 0, 0);
        var product = world.Get<StockComponent>(shelf).Lines[0].Product;
        var first = AtShelf(world, maps, shelf);
        var second = AtShelf(world, maps, shelf, offset: 1);

        Assert.True(hands.TakeOption(first, ReachTake.Shelf, shelf.Id, product, out string won), won);
        Assert.False(hands.TakeOption(second, ReachTake.Shelf, shelf.Id, product, out string lost));
        Assert.Contains("no longer", lost);
        Assert.Equal(0, world.Get<StockComponent>(shelf).Lines[0].Count);
        Assert.True(world.Get<HandsComponent>(first.Entity).RightEntityId >= 0);
        Assert.Equal(-1, world.Get<HandsComponent>(second.Entity).RightEntityId);
    }
}
