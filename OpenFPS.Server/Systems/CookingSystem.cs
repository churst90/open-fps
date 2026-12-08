using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Environment;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;

namespace OpenFPS.Server.Systems;

/// <summary>
/// Every pan's heat, a second at a time (docs/COOKING.md 3): the burner under it, the lid on it and the food in
/// it, stepped by the one cooking law (<see cref="Cooking"/>). Whoever is near is told when the water boils, the
/// pan boils dry, and the food is cooked or burning; a food is renamed as it cooks.
/// </summary>
public static class CookingSystem
{
    /// <summary>How far a cook hears what a pan is doing, m: across a kitchen [game figure].</summary>
    public const float TellMetres = 6f;

    /// <summary>A food starts to smell of burning at this much char, 0..1 [game figure].</summary>
    public const float BurningChar = 0.3f;

    private static readonly QueryDescription Pans = new QueryDescription().WithAll<Transform, PanComponent>();

    private static readonly List<(Vector3 At, string Text)> Said = new();
    private static readonly List<int> Renamed = new();
    private static readonly List<Entity> FoodBodies = new();
    private static (FoodCooking Food, float MassKg, FoodState State)[] _foods = new (FoodCooking, float, FoodState)[8];

    public static void Update(World world, Dictionary<int, Entity> lookup, IReadOnlyDictionary<string, PrefabTemplate> prefabs,
                              float dt, Action<Vector3, string> tellNear, Action<int> renamed)
    {
        if (dt <= 0f) return;
        Said.Clear();
        Renamed.Clear();
        world.Query(in Pans, (Entity e, ref Transform t, ref PanComponent pan) =>
        {
            pan.Owed += dt;
            if (pan.Owed < 1f) return;
            float seconds = pan.Owed;
            pan.Owed = 0f;
            if (!prefabs.TryGetValue(PrefabOf(world, e), out var template) || Cookware.BodyOf(template) is not { } body) return;
            string panName = NameOf(world, e);

            float watts = 0f;
            if (pan.HobEntityId >= 0)
            {
                // Lifted, carried off or slid away: off its burner, and the burner heats nothing.
                bool on = lookup.TryGetValue(pan.HobEntityId, out var hob) && world.IsAlive(hob)
                          && !world.Has<HeldComponent>(e) && !world.Has<ContainedComponent>(e)
                          && Cookware.TryHob(world, hob, out var spec, out _) && pan.Burner < spec.Burners.Length
                          && Vector3.Distance(Cookware.BurnerAt(world, hob, spec.Burners[pan.Burner]), t.Position) <= Cookware.OnBurnerMetres;
                if (on) watts = Cookware.BurnerWatts(world, hob, pan.Burner);
                else { pan.HobEntityId = -1; pan.Burner = -1; }
            }

            bool lidded = false;
            FoodBodies.Clear();
            int n = 0;
            if (world.Has<ContainerComponent>(e) && world.Get<ContainerComponent>(e).ItemEntityIds is { } inside)
                foreach (int id in inside)
                {
                    if (!lookup.TryGetValue(id, out var thing) || !world.IsAlive(thing)) continue;
                    if (!prefabs.TryGetValue(PrefabOf(world, thing), out var what)) continue;
                    if (Cookware.IsLid(what)) { lidded = true; continue; }
                    if (what.Cooking is not { } cooking || !world.Has<CookingFoodComponent>(thing)) continue;
                    if (n == _foods.Length) Array.Resize(ref _foods, n * 2);
                    _foods[n++] = (cooking, MathF.Max(0.01f, what.ItemWeight ?? 1f), world.Get<CookingFoodComponent>(thing).State);
                    FoodBodies.Add(thing);
                }

            var state = new PanState { Celsius = pan.Celsius, WaterKg = pan.WaterKg, Lidded = lidded };
            Cooking.Step(body, ref state, _foods.AsSpan(0, n), watts, Cookware.RoomCelsius, seconds);
            pan.Celsius = state.Celsius;
            pan.WaterKg = state.WaterKg;
            if (world.Has<ItemComponent>(e))
                world.Get<ItemComponent>(e).MassKg = body.MassKg + state.WaterKg;

            bool boiling = state.WaterKg > 0f && state.Celsius >= Cooking.BoilingCelsius - 0.05f;
            if (boiling && !pan.Boiling) Said.Add((t.Position, $"The water in the {panName} is boiling."));
            pan.Boiling = boiling;
            bool dry = state.WaterKg <= 0f;
            if (dry && !pan.Dry && watts > 0f) Said.Add((t.Position, $"The {panName} has boiled dry."));
            pan.Dry = dry;

            for (int i = 0; i < n; i++)
            {
                var thing = FoodBodies[i];
                ref var food = ref world.Get<CookingFoodComponent>(thing);
                food.State = _foods[i].State;
                if (world.Has<ItemComponent>(thing))
                    world.Get<ItemComponent>(thing).MassKg = MathF.Max(0.01f, _foods[i].MassKg + food.State.AbsorbedKg - food.State.LostKg);
                string foodName = NameOf(world, thing);
                if (food.State.Char >= BurningChar && !food.Burning)
                {
                    food.Burning = true;
                    if (food.State.Char < 1f) Said.Add((t.Position, $"The {foodName} is burning. You can smell it."));
                }
                var now = Cooking.Of(_foods[i].Food, food.State);
                if (now <= food.Told) continue;
                food.Told = now;
                if (now is not (Doneness.Cooked or Doneness.Burnt)) continue;
                Said.Add((t.Position, now == Doneness.Cooked ? $"The {foodName} is cooked." : $"The {foodName} is burnt."));
                if (world.Has<IdentityComponent>(thing) && prefabs.TryGetValue(PrefabOf(world, thing), out var raw))
                {
                    world.Get<IdentityComponent>(thing).Name = Cookware.NameFor(raw.Name, now);
                    Renamed.Add(thing.Id);
                }
            }
        });
        foreach (var (at, text) in Said) tellNear(at, text);
        foreach (int id in Renamed) renamed(id);
    }

    private static string PrefabOf(World world, Entity e)
        => world.Has<IdentityComponent>(e) ? world.Get<IdentityComponent>(e).PrefabId ?? "" : "";

    private static string NameOf(World world, Entity e)
        => world.Has<IdentityComponent>(e) && !string.IsNullOrWhiteSpace(world.Get<IdentityComponent>(e).Name)
            ? world.Get<IdentityComponent>(e).Name.ToLowerInvariant() : "pan";
}
