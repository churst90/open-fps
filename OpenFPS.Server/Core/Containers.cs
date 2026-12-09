using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Server.Systems;

namespace OpenFPS.Server.Core;

/// <summary>
/// A container's room and its contents (docs/OPEN_WORLD.md 4.3): a cart, a basket or a bag holds things by
/// volume and by mass, and the things inside ride with it. Its contents' mass is its load. One rule for
/// every container; which container a person means comes from what they hold, never from a name.
/// </summary>
public static class Containers
{
    /// <summary>How much room a thing takes, litres: its declared outer shape, or the old cube of its mass at
    /// its material's density when it declares none.</summary>
    public static float VolumeLitres(World world, Entity item)
    {
        var shape = DroppedThings.ShapeOf(world, item);
        var s = shape.Size;
        float a = MathF.Abs(s.X), b = MathF.Abs(s.Y), c = MathF.Abs(s.Z);
        float longSide = MathF.Max(a, MathF.Max(b, c));
        float shortSide = MathF.Min(a, MathF.Min(b, c));
        float middle = a + b + c - longSide - shortSide;
        if (!(longSide > 0f)) return 0.001f;
        return shape.Kind is OpenFPS.Acoustics.ItemShapeKind.Tube or OpenFPS.Acoustics.ItemShapeKind.Shell
            ? MathF.PI / 4f * middle * middle * longSide * 1000f
            : longSide * middle * shortSide * 1000f;
    }

    /// <summary>What a thing weighs, kilograms.</summary>
    public static float MassKg(World world, Entity item)
        => world.Has<ItemComponent>(item) ? MathF.Max(0.01f, world.Get<ItemComponent>(item).MassKg) : 1f;

    /// <summary>What is in a container now: litres of its room taken and kilograms it carries, from the things
    /// that are still there.</summary>
    public static (float Litres, float Kg) Load(World world, ContainerComponent container, Dictionary<int, Entity> lookup)
    {
        float litres = 0f, kg = 0f;
        if (container.ItemEntityIds == null) return (0f, 0f);
        foreach (int id in container.ItemEntityIds)
            if (lookup.TryGetValue(id, out var item) && world.IsAlive(item))
            {
                litres += VolumeLitres(world, item);
                kg += MassKg(world, item);
            }
        return (litres, kg);
    }

    /// <summary>Whether a thing fits, and if not what to say: the arithmetic, so a player can put something
    /// back and try again.</summary>
    public static bool TryRoom(World world, ContainerComponent container, Dictionary<int, Entity> lookup,
                               Entity item, string containerName, out string reason)
    {
        reason = "";
        var (usedLitres, usedKg) = Load(world, container, lookup);
        float kg = MassKg(world, item);
        float litres = VolumeLitres(world, item);
        string name = NameOf(world, item);
        if (usedKg + kg > container.MassKg + 1e-3f)
        {
            reason = $"The {name} will not go in: {usedKg:F1} plus {kg:F1} is over the {container.MassKg:F0} kilograms "
                   + $"the {containerName} will carry.";
            return false;
        }
        if (usedLitres + litres > container.VolumeLitres + 1e-3f)
        {
            reason = $"The {name} will not go in: {usedLitres:F0} plus {litres:F0} litres is over the "
                   + $"{container.VolumeLitres:F0} litres the {containerName} holds.";
            return false;
        }
        return true;
    }

    /// <summary>Puts a thing in a container: it is no longer loose, and rides at the container's middle. The
    /// caller has checked the room; this only moves it.</summary>
    public static void Put(World world, Entity container, Entity item, Dictionary<int, Entity> lookup)
    {
        if (!world.Has<ContainerComponent>(container) || !world.IsAlive(item)) return;
        ref var c = ref world.Get<ContainerComponent>(container);
        c.ItemEntityIds ??= new List<int>();
        if (!c.ItemEntityIds.Contains(item.Id)) c.ItemEntityIds.Add(item.Id);
        if (world.Has<ContainedComponent>(item)) world.Set(item, new ContainedComponent { ContainerEntityId = container.Id });
        else world.Add(item, new ContainedComponent { ContainerEntityId = container.Id });
        if (world.Has<ParentComponent>(item)) world.Set(item, new ParentComponent
        {
            ParentEntityId = container.Id,
            LocalPosition = new Vector3(0f, 0.25f, 0f),
            LocalRotation = Quaternion.Identity,
        });
        else world.Add(item, new ParentComponent
        {
            ParentEntityId = container.Id,
            LocalPosition = new Vector3(0f, 0.25f, 0f),
            LocalRotation = Quaternion.Identity,
        });
        // Inside a container it moves; without a velocity the grid files it as fixed, and it would be left behind.
        if (!world.Has<Velocity>(item)) world.Add(item, new Velocity());
        var t = world.Get<Transform>(container);
        ref var it = ref world.Get<Transform>(item);
        it.Position = t.Position + Vector3.Transform(new Vector3(0f, 0.25f, 0f), t.Rotation);
        it.Rotation = t.Rotation;
        it.IsDirty = true;
        c.LoadKg = Load(world, c, lookup).Kg;
    }

    /// <summary>Takes a thing out of a container; it is loose again where the container stands.</summary>
    public static void Take(World world, Entity container, Entity item, Dictionary<int, Entity> lookup)
    {
        if (world.Has<ContainerComponent>(container))
        {
            ref var c = ref world.Get<ContainerComponent>(container);
            c.ItemEntityIds?.Remove(item.Id);
            c.LoadKg = Load(world, c, lookup).Kg;
        }
        if (world.Has<ContainedComponent>(item)) world.Remove<ContainedComponent>(item);
        // Only the container's own parent link: the thing may already be in a hand, which is its parent now.
        if (world.Has<ParentComponent>(item) && world.Get<ParentComponent>(item).ParentEntityId == container.Id)
            world.Remove<ParentComponent>(item);
    }

    private static readonly Arch.Core.QueryDescription Contained = new Arch.Core.QueryDescription().WithAll<ContainedComponent, Transform>();

    /// <summary>A container that broke: whatever was in it is loose where it broke, and nothing holds it any more.</summary>
    public static void Spill(World world, Entity container, Vector3 at)
    {
        var inside = new List<Entity>();
        int id = container.Id;
        world.Query(in Contained, (Entity e, ref ContainedComponent c) => { if (c.ContainerEntityId == id) inside.Add(e); });
        foreach (var item in inside)
        {
            Take(world, container, item, new Dictionary<int, Entity>());
            ref var t = ref world.Get<Transform>(item);
            t.Position = at;
            t.IsDirty = true;
        }
    }

    /// <summary>A thing's spoken name: its identity's, else its name's, else "thing".</summary>
    private static string NameOf(World world, Entity e)
        => world.Has<IdentityComponent>(e) && !string.IsNullOrWhiteSpace(world.Get<IdentityComponent>(e).Name)
            ? world.Get<IdentityComponent>(e).Name
            : world.Has<NameComponent>(e) && !string.IsNullOrWhiteSpace(world.Get<NameComponent>(e).Name)
                ? world.Get<NameComponent>(e).Name
                : "thing";
}
