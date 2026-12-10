using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Environment;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Common;
using OpenFPS.Physics;
using Serilog;

namespace OpenFPS.Server.Core;

/// <summary>
/// Cooking with your hands (docs/COOKING.md 3): put a pan down at a hob and it goes on the burner that suits it,
/// a lid onto a pan without one, food into a pan; turn a burner's knob; fill a pan at a tap; and hear what is on
/// the hob.
/// </summary>
public partial class HandsService
{
    /// <summary>
    /// Puts something down at a hob you stand at, if it belongs there: a pan on the free burner that suits it, a
    /// lid on the newest pan without one, food into the newest pan with room. False when there is no hob in
    /// reach or it is not a thing for one; the caller then drops it as anything else.
    /// </summary>
    private bool OntoHob(World world, IPhysicsWorld view, Dictionary<int, Entity> lookup, Entity player, Entity item, Vector3 at, out string said)
    {
        said = "";
        if (Cookware.HobInReach(world, view, player.Id, at, Cookware.HobReach) is not { } hob
            || !Cookware.TryHob(world, hob, out var spec, out _)) return false;
        _maps.Prefabs.TryGetValue(PrefabOf(world, item), out var template);
        string name = NameOf(world, item).ToLowerInvariant();
        var pans = Cookware.PansOn(world, hob);

        if (world.Has<PanComponent>(item) && template != null && Cookware.BodyOf(template) is { } body)
        {
            var taken = pans.Select(p => p.Burner).ToHashSet();
            int burner = Cookware.BestBurner(spec, body.BaseMetres, taken);
            if (burner < 0) { said = "Every burner on the hob has a pan on it."; return true; }
            LetGo(world, player, item);
            if (world.Has<ParentComponent>(item)) world.Remove<ParentComponent>(item);
            ref var t = ref world.Get<Transform>(item);
            t.Position = Cookware.BurnerAt(world, hob, spec.Burners[burner]);
            t.Rotation = world.Get<Transform>(hob).Rotation;
            t.IsDirty = true;
            if (world.Has<Velocity>(item)) world.Set(item, new Velocity());
            ref var pan = ref world.Get<PanComponent>(item);
            pan.HobEntityId = hob.Id;
            pan.Burner = burner;
            pan.PlacedAt = ++_panOrder;
            Carried?.Invoke(item.Id);
            said = $"You set the {name} on {Cookware.BurnerName(spec, burner)}.";
            return true;
        }

        bool lid = Cookware.IsLid(template);
        bool food = world.Has<CookingFoodComponent>(item) && template?.Cooking != null;
        if (!lid && !food) return false;
        Entity? into = null;
        double newest = double.MinValue;
        foreach (var (p, _) in pans)
        {
            if (!world.Has<ContainerComponent>(p)) continue;
            bool fits = lid ? !HasLid(world, lookup, p) : RoomInPan(world, lookup, p) >= Containers.MassKg(world, item);
            double placed = world.Get<PanComponent>(p).PlacedAt;
            if (fits && placed > newest) { newest = placed; into = p; }
        }
        if (into is not { } target)
        {
            if (pans.Count == 0) return false;
            said = lid ? "Every pan on the hob has its lid on." : $"There is no room for the {name} in the pans on the hob.";
            return true;
        }
        LetGo(world, player, item);
        Containers.Put(world, target, item, lookup);
        Carried?.Invoke(item.Id);
        Carried?.Invoke(target.Id);
        string panName = NameOf(world, target).ToLowerInvariant();
        said = lid ? $"You put the {name} on the {panName}." : $"You put the {name} in the {panName}.";
        return true;
    }

    /// <summary>Orders pans by when they were set on a burner: E turns the newest one's knob.</summary>
    private static double _panOrder;

    /// <summary>Takes a thing out of the player's hands and bag, as putting it down does.</summary>
    private static void LetGo(World world, Entity player, Entity item)
    {
        ClearFromHands(world, player, item.Id);
        if (world.Has<InventoryComponent>(player)) Bag(world, player).Remove(item.Id);
        if (world.Has<HeldComponent>(item)) world.Remove<HeldComponent>(item);
    }

    private bool HasLid(World world, Dictionary<int, Entity> lookup, Entity pan)
    {
        foreach (int id in world.Get<ContainerComponent>(pan).ItemEntityIds ?? new List<int>())
            if (lookup.TryGetValue(id, out var thing) && world.IsAlive(thing)
                && _maps.Prefabs.TryGetValue(PrefabOf(world, thing), out var t) && Cookware.IsLid(t))
                return true;
        return false;
    }

    /// <summary>The room left in a pan, litres: to the brim, less its water and its food at about water's density
    /// (food in a pan is out of its packet, so the packet's size does not count).</summary>
    private float RoomInPan(World world, Dictionary<int, Entity> lookup, Entity pan)
    {
        if (!_maps.Prefabs.TryGetValue(PrefabOf(world, pan), out var t) || Cookware.BodyOf(t) is not { } body) return 0f;
        float used = world.Has<PanComponent>(pan) ? world.Get<PanComponent>(pan).WaterKg : 0f;
        foreach (int id in world.Get<ContainerComponent>(pan).ItemEntityIds ?? new List<int>())
            if (lookup.TryGetValue(id, out var thing) && world.IsAlive(thing) && world.Has<CookingFoodComponent>(thing))
                used += Containers.MassKg(world, thing);
        return body.CapacityKg - used;
    }

    /// <summary>
    /// Turns the knob of the burner under a pan at the hob you stand at (/heat, and E at a hob with pans on it).
    /// <paramref name="which"/> names a burner ("front left") or a pan ("saucepan"), or is empty for the pan set
    /// down last; <paramref name="setting"/> is 0 off to 3 high, or -1 to step down from high as E does: off,
    /// high, medium, low, off. The hob's new key is the caller's to send out.
    /// </summary>
    public bool Heat(UserSession session, string which, int setting, double now, out string message, out Entity hob)
    {
        message = "";
        hob = Entity.Null;
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out var grid, out _)
            || session.Entity == Entity.Null || !world.IsAlive(session.Entity))
        { message = "You are not in the world yet."; return false; }
        var at = world.Get<Transform>(session.Entity).Position;
        if (Cookware.HobInReach(world, ServerPhysicsView.Of(world, grid), session.Entity.Id, at, Cookware.HobReach) is not { } found
            || !Cookware.TryHob(world, found, out var spec, out var key))
        { message = "There is no hob within reach."; return false; }
        hob = found;

        int burner = -1;
        string w = which.Trim();
        if (w.Length > 0)
        {
            for (int i = 0; i < spec.Burners.Length; i++)
                if (spec.Burners[i].Name.Equals(w, StringComparison.OrdinalIgnoreCase)
                    || $"{spec.Burners[i].Name} burner".Equals(w, StringComparison.OrdinalIgnoreCase)) burner = i;
            if (burner < 0)
                foreach (var (p, b) in Cookware.PansOn(world, found))
                    if (Matches(world, p, w)) { burner = b; break; }
            if (burner < 0) { message = $"There is no {w} on this hob."; return false; }
        }
        else
        {
            double newest = double.MinValue;
            foreach (var (p, b) in Cookware.PansOn(world, found))
                if (world.Get<PanComponent>(p).PlacedAt > newest) { newest = world.Get<PanComponent>(p).PlacedAt; burner = b; }
            if (burner < 0) { message = "There is no pan on the hob. Name a burner, as /heat front left high."; return false; }
        }

        if (setting < 0)
            setting = key.Setting(burner) switch { 0 => 3, 3 => 2, 2 => 1, _ => 0 };
        ref var em = ref world.Get<SoundEmitterComponent>(found);
        message = HobControls.Set(em.SoundId, burner, setting, now, ModelLibrary.Presets, out string newKey);
        if (newKey == em.SoundId) return message.Length > 0;
        em.SoundId = newKey;
        em.SynthRunning = HobKey.TryParse(newKey, out var after) && after.AnyOn;
        Log.Information("{User} turned {Burner} to {Setting}.", session.Username, Cookware.BurnerName(spec, burner), HobControls.SettingName(setting));
        return true;
    }

    /// <summary>Whether any pan stands on the hob within reach: E then turns a knob rather than lighting the next
    /// burner.</summary>
    public bool PansAtHob(UserSession session)
    {
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out var grid, out _)
            || session.Entity == Entity.Null || !world.IsAlive(session.Entity)) return false;
        var at = world.Get<Transform>(session.Entity).Position;
        return Cookware.HobInReach(world, ServerPhysicsView.Of(world, grid), session.Entity.Id, at, Cookware.HobReach) is { } hob && Cookware.PansOn(world, hob).Count > 0;
    }

    /// <summary>
    /// What is on the hob you stand at, in one sentence a pan (Shift+I at a hob): each pan, its burner and the
    /// knob, how hot it is, its water, its lid, and its food as a cook would say it. Null with no pan on a hob in
    /// reach.
    /// </summary>
    public string? ReadHob(UserSession session)
    {
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out var grid, out var lookup)
            || session.Entity == Entity.Null || !world.IsAlive(session.Entity)) return null;
        var at = world.Get<Transform>(session.Entity).Position;
        if (Cookware.HobInReach(world, ServerPhysicsView.Of(world, grid), session.Entity.Id, at, Cookware.HobReach) is not { } hob
            || !Cookware.TryHob(world, hob, out var spec, out var key)) return null;
        var pans = Cookware.PansOn(world, hob);
        if (pans.Count == 0) return null;
        var lines = new List<string>();
        foreach (var (p, b) in pans.OrderBy(x => x.Burner))
        {
            var pan = world.Get<PanComponent>(p);
            string burner = Cookware.BurnerName(spec, b);
            string knob = key.Setting(b) == 0 ? "off" : HobControls.SettingName(key.Setting(b));
            string line = $"The {NameOf(world, p).ToLowerInvariant()} on {burner}, {knob}, {UnitWords.Temperature(pan.Celsius, session.Units)}";
            if (pan.WaterKg > 0f)
                line += $", {UnitWords.Volume(pan.WaterKg, session.Units)} of water{(pan.Boiling ? " boiling" : "")}";
            if (HasLid(world, lookup, p)) line += ", lid on";
            var foods = new List<string>();
            foreach (int id in world.Get<ContainerComponent>(p).ItemEntityIds ?? new List<int>())
                if (lookup.TryGetValue(id, out var thing) && world.IsAlive(thing) && world.Has<CookingFoodComponent>(thing)
                    && _maps.Prefabs.TryGetValue(PrefabOf(world, thing), out var t) && t.Cooking is { } cooking)
                    foods.Add(FoodWords(t.Name, cooking, world.Get<CookingFoodComponent>(thing).State, session.Units));
            if (foods.Count > 0) line += $", with {Joined(foods)}";
            lines.Add(line + ".");
        }
        return string.Join(" ", lines);
    }

    /// <summary>A food as a cook would say it: raw, cooking with its middle's heat, cooked, burnt.</summary>
    private static string FoodWords(string rawName, FoodCooking cooking, FoodState s, UnitSystem units)
    {
        string name = rawName.ToLowerInvariant();
        return Cooking.Of(cooking, s) switch
        {
            Doneness.Burnt => $"burnt {name}",
            Doneness.Cooked => s.Char >= OpenFPS.Server.Systems.CookingSystem.BurningChar ? $"cooked {name}, burning" : $"cooked {name}",
            _ when cooking.NeedsWater => s.Simmered > 0f ? $"{name}, {(int)(s.Simmered * 100f)} percent cooked" : $"raw {name}",
            Doneness.PartlyCooked => $"{name}, {UnitWords.Temperature(s.CoreCelsius, units)} in the middle",
            _ => $"raw {name}",
        };
    }

    /// <summary>The pan or kettle in the player's hands, if they hold one.</summary>
    public Entity? HeldPan(UserSession session)
    {
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out _, out var lookup)
            || session.Entity == Entity.Null || !world.IsAlive(session.Entity)) return null;
        foreach (var item in InHands(world, session.Entity, lookup, "all"))
            if (world.Has<PanComponent>(item)) return item;
        return null;
    }

    /// <summary>The water a held pan can still take, litres.</summary>
    public float PanRoom(UserSession session, Entity pan)
    {
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out _, out var lookup) || !world.IsAlive(pan)) return 0f;
        return world.Has<ContainerComponent>(pan) ? MathF.Max(0f, RoomInPan(world, lookup, pan))
             : _maps.Prefabs.TryGetValue(PrefabOf(world, pan), out var t) && Cookware.BodyOf(t) is { } body
                 ? MathF.Max(0f, body.CapacityKg - world.Get<PanComponent>(pan).WaterKg) : 0f;
    }

    /// <summary>Adds water to a pan at the tap's temperature, mixing its heat in; or with a negative amount pours
    /// it out. Returns the litres it holds after.</summary>
    public float Water(UserSession session, Entity pan, float litres)
    {
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out _, out _)
            || !world.IsAlive(pan) || !world.Has<PanComponent>(pan)) return 0f;
        ref var p = ref world.Get<PanComponent>(pan);
        if (litres > 0f)
        {
            // The new water's heat mixed with the pan's and the old water's [mixing by heat capacity].
            float panHeat = _maps.Prefabs.TryGetValue(PrefabOf(world, pan), out var t) && Cookware.BodyOf(t) is { } body
                ? body.MassKg * body.SpecificHeat : 500f;
            float oldHeat = panHeat + p.WaterKg * Cooking.Water;
            float newHeat = litres * Cooking.Water;
            p.Celsius = (oldHeat * p.Celsius + newHeat * Cookware.RoomCelsius) / (oldHeat + newHeat);
        }
        p.WaterKg = MathF.Max(0f, p.WaterKg + litres);
        p.Dry = p.WaterKg <= 0f;
        if (p.WaterKg <= 0f) p.Boiling = false;
        Carried?.Invoke(pan.Id);
        return p.WaterKg;
    }

    /// <summary>Writes down how far a food got, or a pan's water, to be kept while its owner is away.</summary>
    private static void KeepCooking(World world, Entity item, SavedItem saved)
    {
        if (world.Has<CookingFoodComponent>(item))
        {
            var state = world.Get<CookingFoodComponent>(item).State;
            saved.PeakCoreCelsius = state.PeakCoreCelsius;
            saved.Simmered = state.Simmered;
            saved.Char = state.Char;
        }
        if (world.Has<PanComponent>(item) && world.Get<PanComponent>(item).WaterKg > 0f)
            saved.WaterKg = world.Get<PanComponent>(item).WaterKg;
    }

    /// <summary>Gives a food back how far it got, and its cooked or burnt name; and a pan its water. It comes
    /// back at room heat: it has been away.</summary>
    private void RestoreCooking(World world, Entity item, SavedItem saved)
    {
        if (saved.WaterKg is float water && world.Has<PanComponent>(item))
        {
            ref var pan = ref world.Get<PanComponent>(item);
            pan.WaterKg = water;
            pan.Dry = false;
        }
        if (saved.PeakCoreCelsius is not float peak || !world.Has<CookingFoodComponent>(item)
            || !_maps.Prefabs.TryGetValue(PrefabOf(world, item), out var t) || t.Cooking is not { } cooking) return;
        ref var food = ref world.Get<CookingFoodComponent>(item);
        food.State.PeakCoreCelsius = peak;
        food.State.Simmered = saved.Simmered ?? 0f;
        food.State.Char = saved.Char ?? 0f;
        food.Told = Cooking.Of(cooking, food.State);
        food.Burning = food.State.Char >= OpenFPS.Server.Systems.CookingSystem.BurningChar;
        if (world.Has<IdentityComponent>(item)) world.Get<IdentityComponent>(item).Name = Cookware.NameFor(t.Name, food.Told);
    }
}
