using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Physics;
using OpenFPS.Server.Core;

namespace OpenFPS.Server.Systems;

/// <summary>
/// Every player's food energy, a tick at a time (<see cref="BodyEnergy"/>): spent by being alive and by the
/// distance their legs covered, after movement has moved them. A seat carries a body for free, and a jump
/// no legs could make (a teleport, a map's arrival) costs nothing. The dead spend nothing.
/// </summary>
public static class EnergySystem
{
    private static readonly QueryDescription Bodies =
        new QueryDescription().WithAll<Transform, EnergyComponent, PlayerComponent>().WithNone<DeadComponent>();

    private static readonly List<(Entity Who, string Text)> Said = new();

    public static void Update(World world, float dt, Action<Entity, string> tell)
    {
        if (dt <= 0f) return;
        Said.Clear();
        world.Query(in Bodies, (Entity e, ref Transform t, ref EnergyComponent energy) =>
        {
            float ran = 0f;
            bool seated = world.Has<OccupantComponent>(e);
            if (energy.HasLast && !seated)
            {
                var step = t.Position - energy.Last;
                ran = new Vector2(step.X, step.Z).Length();
                // Farther than a run could take it in the tick: carried there, not walked.
                if (ran > BodyConstants.SprintSpeed * dt * 2f + 1f) ran = 0f;
            }
            energy.Last = t.Position;
            energy.HasLast = !seated;
            if (BodyEnergy.Spend(ref energy, dt, ran, ran / dt) is { } text) Said.Add((e, text));
        });
        foreach (var (who, text) in Said) tell(who, text);
    }
}
