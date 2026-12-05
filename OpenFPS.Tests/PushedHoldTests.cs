using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Sound.Core;

namespace OpenFPS.Tests;

/// <summary>
/// Taking hold of a pushed thing on the server (docs/CONTACT_IN_TIME.md section 11, step 4): a placed cart is its parts
/// list, it moves, and its emitter names the parts list for the client.
/// </summary>
public class PushedHoldTests
{
    private static PrefabRepository Prefabs()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        prefabs.LoadAll();
        return prefabs;
    }

    [Fact]
    public void A_placed_cart_is_its_parts_list()
    {
        var prefabs = Prefabs();
        Assert.True(prefabs.Prefabs.TryGetValue("shopping_cart", out var t));
        Assert.Equal(PushedBuild.ShoppingCart.ColliderSize, t!.ColliderSize);

        using var world = World.Create();
        var cart = prefabs.Spawn(world, "shopping_cart", new Vector3(3f, 0.55f, 4f));
        Assert.Equal("cart", world.Get<PushedComponent>(cart).Key);
        Assert.True(world.Has<Velocity>(cart), "a pushed thing must be filed as moving, never as static geometry");
        var emitter = world.Get<SoundEmitterComponent>(cart);
        Assert.Equal("pushed:cart", emitter.SoundId);
        Assert.False(emitter.RunsOnItsOwn());
    }

    [Fact]
    public void A_pushed_prefab_must_name_a_parts_list_and_not_its_own_box()
    {
        Assert.Throws<ArgumentException>(() => PrefabLibrary.FromJson(
            """{"Id":"x","Name":"X","Material":"Metal","Type":"StaticObject","Pushed":"wheelbarrow"}"""));
        Assert.Throws<ArgumentException>(() => PrefabLibrary.FromJson(
            """{"Id":"x","Name":"X","Material":"Metal","Type":"StaticObject","Pushed":"cart","ColliderSize":{"X":1,"Y":1,"Z":1}}"""));
        Assert.Equal(PushedBuild.WheelieBin.ColliderSize, PrefabLibrary.FromJson(
            """{"Id":"x","Name":"X","Material":"Metal","Type":"StaticObject","Pushed":"bin"}""").ColliderSize);
    }
}
