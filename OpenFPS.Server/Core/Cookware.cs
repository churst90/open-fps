using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Physics;
using OpenFPS.Environment;
using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Server.Repositories;
using OpenFPS.Sound;

namespace OpenFPS.Server.Core;

/// <summary>
/// On a pan or a kettle (PrefabTemplate.Cookware): its heat and its water, and the burner it stands on. The
/// server's alone; a client hears what it does through the lines the cooking system says (docs/COOKING.md 3).
/// </summary>
public struct PanComponent
{
    /// <summary>The pan's temperature, and its water's, °C.</summary>
    public float Celsius;

    /// <summary>The water in it, kg.</summary>
    public float WaterKg;

    /// <summary>The hob it stands on and which burner, or -1 for neither.</summary>
    public int HobEntityId;
    public int Burner;

    /// <summary>When it was set on its burner, the server's clock: E at a hob turns the knob of the latest.</summary>
    public double PlacedAt;

    /// <summary>Time not yet stepped, s: the law steps a second at a time.</summary>
    public float Owed;

    /// <summary>What it was last said to be doing, so each is said once.</summary>
    public bool Boiling, Dry;

    public PanComponent(float celsius)
    {
        Celsius = celsius;
        WaterKg = 0f;
        HobEntityId = -1;
        Burner = -1;
        PlacedAt = 0.0;
        Owed = 0f;
        Boiling = false;
        Dry = true;
    }
}

/// <summary>On a food that must be cooked (PrefabTemplate.Cooking): how far it has got, and what it was last
/// said to be, so each change is said once.</summary>
public struct CookingFoodComponent
{
    public FoodState State;
    public Doneness Told;
    public bool Burning;

    public CookingFoodComponent(float celsius)
    {
        State = FoodState.At(celsius);
        Told = Doneness.Raw;
        Burning = false;
    }
}

/// <summary>
/// Pans, lids, food and hobs as the cooking law reads them (docs/COOKING.md): a pan's body from its prefab, a
/// burner's heat from the hob's key, the burner a pan is set on, and what a food is called as it cooks.
/// </summary>
public static class Cookware
{
    /// <summary>The kitchen's air, °C: one room temperature until the world has its own (docs/BACKLOG.md).</summary>
    public const float RoomCelsius = 20f;

    /// <summary>How close you stand to a hob to work it, m along the floor: at the cooker, as at a sink.</summary>
    public const float HobReach = 1.3f;

    /// <summary>A pan sits this far off the burner's middle before it is off it, m.</summary>
    public const float OnBurnerMetres = 0.1f;

    /// <summary>The pan's body: its base from ItemSize, its depth and surface from Cookware, its mass, and its
    /// material's specific heat.</summary>
    public static PanBody? BodyOf(PrefabTemplate t)
    {
        if (t.Cookware is not { IsLid: false } ware || t.ItemSize is not { } size) return null;
        float c = AcousticRegistry.GetProperties(string.IsNullOrEmpty(t.Material) ? "Metal" : t.Material).SpecificHeatJKgK;
        return new PanBody
        {
            BaseMetres = size.X,
            DepthMetres = ware.DepthMetres,
            MassKg = MathF.Max(0.1f, t.ItemWeight ?? 1f),
            SpecificHeat = c > 0f ? c : 500f,
            Emissivity = ware.Emissivity,
        };
    }

    /// <summary>Whether a prefab is a lid.</summary>
    public static bool IsLid(PrefabTemplate? t) => t?.Cookware is { IsLid: true };

    /// <summary>The nearest hob within reach along the floor of the body <paramref name="body"/> at <paramref name="position"/>,
    /// with no wall between (<see cref="HandReach"/>; a null <paramref name="view"/> skips that), as E finds it.</summary>
    public static Entity? HobInReach(World world, IPhysicsWorld? view, int body, Vector3 position, float reach)
    {
        Entity? nearest = null;
        float best = reach;
        world.Query(new QueryDescription().WithAll<Transform, SoundEmitterComponent>(), (Entity e, ref Transform t, ref SoundEmitterComponent em) =>
        {
            if (!HobKey.IsKey(em.SoundId)) return;
            float dx = t.Position.X - position.X, dz = t.Position.Z - position.Z;
            float distance = MathF.Sqrt(dx * dx + dz * dz);
            if (distance > best || MathF.Abs(t.Position.Y - position.Y) > 2.5f) return;
            if (!HandReach.Clear(view, body, position, world, e)) return;
            best = distance; nearest = e;
        });
        return nearest;
    }

    /// <summary>The hob's spec and key, or false for an entity that is not a hob.</summary>
    public static bool TryHob(World world, Entity hob, out GasHobSpec spec, out HobKey key)
    {
        spec = null!; key = default;
        if (!world.IsAlive(hob) || !world.Has<SoundEmitterComponent>(hob)) return false;
        if (!HobKey.TryParse(world.Get<SoundEmitterComponent>(hob).SoundId, out key)) return false;
        try { spec = ModelLibrary.Presets.GasHob(key.Preset); }
        catch (ArgumentException) { return false; }
        return true;
    }

    /// <summary>The heat a burner gives now, W, from the hob's key.</summary>
    public static float BurnerWatts(World world, Entity hob, int burner)
    {
        if (!TryHob(world, hob, out var spec, out var key) || burner < 0 || burner >= spec.Burners.Length) return 0f;
        return spec.HeatWatts(spec.Burners[burner], key.Setting(burner));
    }

    /// <summary>Where a burner's middle is in the world: the hob's own axes, x to the right as you face it and
    /// z away from you (GasBurnerSpec), a pan's base on the cap.</summary>
    public static Vector3 BurnerAt(World world, Entity hob, GasBurnerSpec b)
    {
        var t = world.Get<Transform>(hob);
        return t.Position + Vector3.Transform(new Vector3(b.RightMetres, 0.03f, b.BackMetres), t.Rotation);
    }

    /// <summary>
    /// The free burner that suits a pan best: the one whose crown is nearest a third of the pan's base, so a
    /// 24 cm frying pan takes the 85 mm crown and an 18 cm saucepan a 65 mm one [a cook's rule, estimate: the
    /// flame should not lick up the sides]. -1 when every burner has a pan.
    /// </summary>
    public static int BestBurner(GasHobSpec spec, float panBaseMetres, IReadOnlySet<int> taken)
    {
        int best = -1;
        float bestGap = float.MaxValue;
        for (int i = 0; i < spec.Burners.Length; i++)
        {
            if (taken.Contains(i)) continue;
            float gap = MathF.Abs(spec.Burners[i].CrownMm * 1e-3f - panBaseMetres / 3f);
            if (gap < bestGap - 1e-6f) { bestGap = gap; best = i; }
        }
        return best;
    }

    /// <summary>The pans standing on a hob now, with their burners.</summary>
    public static List<(Entity Pan, int Burner)> PansOn(World world, Entity hob)
    {
        var on = new List<(Entity, int)>();
        int hobId = hob.Id;
        world.Query(new QueryDescription().WithAll<PanComponent>(), (Entity e, ref PanComponent p) =>
        {
            if (p.HobEntityId == hobId && p.Burner >= 0) on.Add((e, p.Burner));
        });
        return on;
    }

    /// <summary>The name a food goes by as it cooks: "Cooked chicken breast", "Burnt rice".</summary>
    public static string NameFor(string rawName, Doneness d) => d switch
    {
        Doneness.Cooked => "Cooked " + Lower(rawName),
        Doneness.Burnt => "Burnt " + Lower(rawName),
        _ => rawName,
    };

    private static string Lower(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];

    /// <summary>A burner's name in a sentence: "the front left burner", or "the burner" on a hob with one.</summary>
    public static string BurnerName(GasHobSpec spec, int burner)
        => spec.Burners.Length == 1 || burner < 0 || burner >= spec.Burners.Length
            ? "the burner" : $"the {spec.Burners[burner].Name} burner";
}
