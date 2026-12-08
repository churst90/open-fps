using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Server.Repositories;
using Serilog;

namespace OpenFPS.Server.Core;

/// <summary>
/// Using what is in your hands (docs/OPEN_WORLD.md 4.4): food is eaten and puts its energy back, a bandage or a
/// first-aid kit gives back health, a poison takes it. A thing is used up whole, and leaves the world as a thing
/// handed over does. What it does comes from its prefab (FoodKcal, FoodNeedsCooking, HealPoints).
/// </summary>
public partial class HandsService
{
    /// <summary>
    /// /use [THING] and the U key on foot: uses the named thing, or on its own the first thing in either hand
    /// that can be used. False, with the reason in words, when nothing happened.
    /// </summary>
    public bool Use(UserSession session, string which, out string message)
    {
        message = "";
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out _, out var lookup))
        { message = "The map is not loaded."; return false; }
        if (session.Entity == Entity.Null || !world.IsAlive(session.Entity))
        { message = "You are not in the world yet."; return false; }
        var body = session.Entity;
        if (world.Has<DeadComponent>(body)) { message = "You are dead."; return false; }

        var held = InHands(world, body, lookup, string.IsNullOrEmpty(which) ? "all" : which);
        if (held.Count == 0)
        {
            message = string.IsNullOrEmpty(which) ? "You are not holding anything to use." : $"You are not holding a {which}.";
            return false;
        }
        Entity item = held[0];
        PrefabTemplate? use = null;
        foreach (var h in held)
            if (UseOf(world, h) is { } t) { item = h; use = t; break; }
        string name = NameOf(world, item);
        if (use == null) { message = $"You cannot eat or use the {name}."; return false; }
        if (use.FoodNeedsCooking == true)
        {
            // Cooked is cooked through: the cooking law says so from its middle's heat or its time simmered.
            var done = use.Cooking is { } cooking && world.Has<CookingFoodComponent>(item)
                ? OpenFPS.Environment.Cooking.Of(cooking, world.Get<CookingFoodComponent>(item).State)
                : OpenFPS.Environment.Doneness.Raw;
            if (done == OpenFPS.Environment.Doneness.Burnt) { message = $"The {name} is burnt."; return false; }
            if (done != OpenFPS.Environment.Doneness.Cooked) { message = $"The {name} needs cooking first."; return false; }
        }

        float kcal = use.FoodKcal ?? 0;
        int heal = use.HealPoints ?? 0;
        bool hungry = world.Has<EnergyComponent>(body) && world.Get<EnergyComponent>(body).Kcal < BodyEnergy.StoreKcal - 1f;
        bool hurt = world.Has<HealthComponent>(body)
                    && world.Get<HealthComponent>(body).Current < world.Get<HealthComponent>(body).Max;
        // Refuse only what would do nothing at all: a full stomach is still poisoned.
        if (heal > 0 && kcal <= 0 && !hurt) { message = "You are not hurt."; return false; }
        if (kcal > 0 && heal >= 0 && !hungry && (heal == 0 || !hurt)) { message = "You are not hungry."; return false; }

        if (kcal > 0 && world.Has<EnergyComponent>(body))
            BodyEnergy.Eat(ref world.Get<EnergyComponent>(body), kcal);
        int percent = -1;
        if (heal != 0 && world.Has<HealthComponent>(body))
        {
            ref var h = ref world.Get<HealthComponent>(body);
            if (h.Max <= 0) h.Max = 100;
            // A poison makes you ill; it never kills, as hunger never does.
            h.Current = Math.Clamp(h.Current + heal, Math.Min(1, h.Current), h.Max);
            percent = h.Current * 100 / h.Max;
        }

        ClearFromHands(world, body, item.Id);
        if (world.Has<InventoryComponent>(body)) Bag(world, body).Remove(item.Id);
        int id = item.Id;
        _maps.DestroyEntity(session.CurrentMapId, item);
        Removed?.Invoke(session.CurrentMapId, id);

        message = kcal > 0 ? $"You eat the {name}." : $"You use the {name}.";
        if (heal < 0) message += $" You feel sick. {percent} percent.";
        else if (heal > 0) message += $" {percent} percent.";
        Log.Information("{User} used {Item}: {Kcal} kcal, {Heal} health.", session.Username, name, kcal, heal);
        return true;
    }

    /// <summary>What a thing does when used, from its prefab, or null for a thing that does nothing.</summary>
    private PrefabTemplate? UseOf(World world, Entity item)
        => _maps.Prefabs.TryGetValue(PrefabOf(world, item), out var t) && (t.FoodKcal.HasValue || t.HealPoints.HasValue)
            ? t : null;
}
