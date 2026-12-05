using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Server.Systems;
using OpenFPS.Sound.Core;

namespace OpenFPS.Server.Core;

/// <summary>
/// Taking hold of a pushed thing and letting go (docs/CONTACT_IN_TIME.md section 11, step 4; Cody, 2026-12-04): E
/// beside its handle takes it in both hands, E again lets go, as E gets into a seat and out again. The pushing itself
/// is BodyWorldSystem's and MovementSystem's.
/// </summary>
public sealed class PushingService
{
    /// <summary>How far from a handle E takes it, metres: an arm's length and a half step, so a handle you stand at is
    /// taken and one across an aisle is not.</summary>
    public const float HandleReach = 1f;

    private readonly MapManager _maps;

    public PushingService(MapManager maps) => _maps = maps;

    /// <summary>Whether the person has hold of something.</summary>
    public static bool Holding(World world, Entity person) => world.IsAlive(person) && world.Has<PushingComponent>(person);

    /// <summary>Lets go of what the person holds. False when they hold nothing.</summary>
    public bool LetGo(UserSession session, out string message)
    {
        message = "";
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out _, out var lookup) || !Holding(world, session.Entity)) return false;
        int id = world.Get<PushingComponent>(session.Entity).Thing;
        BodyWorldSystem.LetGo(world, session.Entity);
        message = $"You let go of the {Name(world, lookup, id)}.";
        return true;
    }

    /// <summary>Takes hold of the nearest handle within <see cref="HandleReach"/>. False when none is in reach; true with
    /// the reason when one is and it cannot be taken.</summary>
    public bool TakeNearest(UserSession session, out string message)
    {
        message = "";
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out var grid, out var lookup)) return false;
        var person = session.Entity;
        if (!world.IsAlive(person)) return false;
        var at = world.Get<Transform>(person).Position;

        Entity nearest = Entity.Null;
        float best = HandleReach;
        world.Query(new QueryDescription().WithAll<PushedComponent, Transform>(), (Entity e, ref PushedComponent pushed) =>
        {
            if (PushedBuild.Named(pushed.Key) is not { } build) return;
            var handle = BodyWorldSystem.HandleOf(world, e, build);
            // Along the floor; the handle is at hip height and the person's position is their feet.
            float d = Vector2.Distance(new Vector2(handle.X, handle.Z), new Vector2(at.X, at.Z));
            if (d <= best && MathF.Abs(handle.Y - at.Y) < 2f) { best = d; nearest = e; }
        });
        if (nearest == Entity.Null) return false;

        string name = Name(world, lookup, nearest.Id);
        var (right, left) = HandsService.Holding(world, person, lookup);
        if (right != null || left != null)
        {
            message = $"Your hands are full. Put away what you are holding to take the {name}.";
            return true;
        }
        if (!BodyWorldSystem.TryTakeHold(world, nearest, person, out string why))
        {
            message = $"You cannot take the {name}: {why}.";
            return true;
        }
        // Behind the handle, where the hands put you; refused if that is in a wall.
        var stand = world.Get<PushingComponent>(person).Stand;
        stand.Y = at.Y;
        if (MovementSystem.CheckCollision(world, grid, stand, PhysicsConstants.PlayerRadius, PhysicsConstants.PlayerHeight, person))
        {
            BodyWorldSystem.LetGo(world, person);
            message = $"There is no room behind the {name}'s handle.";
            return true;
        }
        var t = world.Get<Transform>(person);
        t.Position = stand;
        t.IsDirty = true;
        world.Set(person, t);
        message = $"You take hold of the {name}.";
        return true;
    }

    private static string Name(World world, Dictionary<int, Entity> lookup, int id)
        => lookup.TryGetValue(id, out var e) && world.IsAlive(e) && world.Has<NameComponent>(e)
            ? world.Get<NameComponent>(e).Name.ToLowerInvariant()
            : "thing";
}
