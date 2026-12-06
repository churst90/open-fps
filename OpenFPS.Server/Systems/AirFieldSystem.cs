using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Physics;

namespace OpenFPS.Server.Systems;

/// <summary>
/// Feeds each map's air field (docs/PHYSICS_BOUNDARY.md 5.2 and 18.20) from the bodies the server
/// moves: its vehicles first, then the people running. It runs after the last movement of the tick and
/// reads only what the server already holds; nothing makes sound from it yet, so it is the reference
/// the cost is measured against and the list a reader will one day ask for.
///
/// One field per map, seeded from the map's id. A body's box stands on its transform (the road under
/// a car, the feet under a person), so its middle is half its height up; its velocity is the one its
/// step wrote, with a stopped body's stale speed not inventing a wind.
/// </summary>
public sealed class AirFieldSystem
{
    /// <summary>Below this a body is standing, not running, m/s: the air it moves is not worth a mover.</summary>
    public const float RunningSpeed = 2f;

    private readonly Dictionary<string, AirField> _fields = new(StringComparer.Ordinal);

    /// <summary>The map's field, with its stable seed. Made on first ask and kept.</summary>
    public AirField Of(string mapId)
    {
        if (!_fields.TryGetValue(mapId, out var field))
            _fields[mapId] = field = new AirField(AirField.SeedOf(mapId));
        return field;
    }

    /// <summary>Refills the map's field from its moving vehicles and its moving people.</summary>
    public void Update(string mapId, World world)
    {
        var field = Of(mapId);
        field.Clear();

        var vehicles = new QueryDescription().WithAll<Transform, ColliderComponent, Velocity, VehicleComponent>();
        world.Query(in vehicles, (Entity e, ref Transform t, ref ColliderComponent c, ref Velocity v, ref VehicleComponent vehicle) =>
        {
            var forward = Vector3.Transform(Vector3.UnitZ, t.Rotation);
            float heading = MathF.Atan2(forward.X, forward.Z);
            Vector3 velocity = v.Linear;
            if (velocity.LengthSquared() < 0.25f && MathF.Abs(vehicle.Speed) > AirField.MinimumSpeed)
                velocity = new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading)) * vehicle.Speed;
            if (velocity.LengthSquared() < AirField.MinimumSpeed * AirField.MinimumSpeed) return;
            field.Add(AirMover.Of(e.Id, CentreOf(t.Position, c.Size), c.Size, heading, velocity));
        });

        var people = new QueryDescription().WithAll<Transform, ColliderComponent, Velocity, PlayerComponent>();
        world.Query(in people, (Entity e, ref Transform t, ref ColliderComponent c, ref Velocity v, ref PlayerComponent player) =>
        {
            if (player.IsInVehicle) return;
            Vector3 velocity = v.Linear;
            if (velocity.LengthSquared() < RunningSpeed * RunningSpeed) return;
            float heading = MathF.Atan2(velocity.X, velocity.Z);
            field.Add(AirMover.Of(e.Id, CentreOf(t.Position, c.Size), c.Size, heading, velocity));
        });
    }

    private static Vector3 CentreOf(Vector3 feet, Vector3 size)
        => new(feet.X, feet.Y + MathF.Max(0f, size.Y) * 0.5f, feet.Z);
}
