using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Server.Core;
using System.Numerics;
using Serilog;
using OpenFPS.Geometry;
using OpenFPS.Physics;
using static OpenFPS.Common.PhysicsConstants;

namespace OpenFPS.Server.Systems;

/// <summary>
/// Moves players from their queued inputs, through the same SharedMovementEngine the client predicts with.
/// </summary>
public static class MovementSystem
{
    private static MapManager _maps = null!;

    // Tick thread only: reused for every player and input so the step allocates nothing.
    private static readonly OnFoot.Scratch _scratch = new();
    /// <summary>The thing in a pushing person's hands, which their body does not meet (the arms keep it off).</summary>
    private static readonly int[] _held = new int[1];

    /// <summary>Faster across the ground than any person moves on foot, m/s: a sprint is about 6.</summary>
    public const float FlingSpeed = 12f;
    private static readonly Dictionary<string, DateTime> _lastFlingLog = new();

    /// <summary>
    /// Logs a player on foot moved faster than anybody can run, at most once a second. Cody, 2026-10-04:
    /// Sean went from a roof to the map's edge, half a kilometre, and nothing in the log said how.
    /// </summary>
    private static void NoteFling(string user, Vector3 from, Vector3 to, float dt,
                                  ClientInputUpdate input, float groundY, int colliders)
    {
        if (dt <= 0f) return;
        float flat = new Vector2(to.X - from.X, to.Z - from.Z).Length() / dt;
        if (flat < FlingSpeed) return;
        var now = DateTime.UtcNow;
        if (_lastFlingLog.TryGetValue(user, out var last) && (now - last).TotalSeconds < 1) return;
        _lastFlingLog[user] = now;
        Log.Warning("MovementSystem: {User} moved {Speed:F0} m/s across the ground on foot, {From} to {To} (map x y z), " +
                    "input {Move}, jump {Jump}, ground under them {Ground:F2}, {Colliders} collider(s) near.",
                    user, flat, from, to, input.MoveDirection, input.Jump, groundY, colliders);
    }

    /// <summary>A key's axis as on, back or none: the client may send the move normalised, so W and D together are
    /// both on.</summary>
    private static float Axis(float value) => value > 0.1f ? 1f : value < -0.1f ? -1f : 0f;

    /// <summary>A yaw turned by a look input, kept within one turn. In double: a huge finite look times
    /// the turn rate overflows a float to infinity, and the yaw to NaN.</summary>
    private static float Turned(float yaw, float look, float dt)
        => (float)Math.IEEERemainder(yaw - (double)look * RotationSpeed * dt, 2.0 * Math.PI);

    public static void Update(World world, Vector3 mapMin, Vector3 mapMax, SpatialGrid<Entity> grid,
                              Dictionary<int, Entity> lookup, SessionManager sessions, MapManager maps, float dt)
    {
        _maps = maps;
        
        float mapMinimumY = MapMinimumY; 
        float mapGravity = Gravity;

        string? mapId = null;
        world.Query(new QueryDescription().WithAll<ZoneComponent>(), (ref ZoneComponent zone) => {
            mapMinimumY = zone.MinimumY;
            mapGravity = zone.Gravity;
            mapId = zone.MapId;
        });
        // On the world, a body stays in the tiles that are there (docs/WORLD_STREAMING.md, At an edge that is not ready).
        Func<TileKey, bool>? tileReady = null;
        float tileMetres = 0f;
        if (mapId != null && maps.TryGetTiles(mapId, out var worldTiles) && worldTiles.Dynamic)
        {
            tileReady = worldTiles.IsReady;
            tileMetres = worldTiles.TileMetres;
        }

        // A margin below the map's floor, so a fall is not cut short by the respawn.
        float voidThreshold = mapMinimumY - 5.0f;
        // What the bodies press into this tick, for whoever reads the map's contacts.
        var contacts = ContactStreams.Of(world);

        world.Query(new QueryDescription().WithAll<PlayerComponent, Transform, Velocity, MaterialComponent>(), (Entity e, ref PlayerComponent player, ref Transform transform, ref Velocity velocity, ref MaterialComponent material) =>
        {
            if (!sessions.TryGetSession(player.ConnectionId, out var session)) return;

            // Each tick grants one tick of simulated time (plus a small backlog) and each input spends
            // what it claims; inputs beyond the budget wait for a later tick. That closes the speed hack
            // of sending inputs faster than real time: extra packets buy latency, never distance.
            session.InputBudget = MathF.Min(session.InputBudget + dt, FixedDeltaTime * MaxInputBudgetTicks);

            int processedInputs = 0;
            while (processedInputs < MaxInputsPerTick && session.InputQueue.TryPeek(out var next))
            {
                // The client's claimed step is clamped. An input the budget cannot pay for in full stays
                // queued: trimmed to the budget, the rest of the step was lost and the client, which had
                // predicted all of it, was pulled back.
                float stepDt = next.DeltaTime > 0f ? MathF.Min(next.DeltaTime, MaxInputDeltaTime) : dt;
                if (stepDt > session.InputBudget + session.InputCredit + 1e-5f) break;
                if (!session.InputQueue.TryDequeue(out var input)) break;
                processedInputs++;
                session.LastProcessedSequenceId = input.SequenceId;
                // The tick's own time first; what is left comes out of time the server dropped.
                float fromBudget = MathF.Min(session.InputBudget, stepDt);
                session.InputBudget -= fromBudget;
                session.InputCredit = MathF.Max(0f, session.InputCredit - (stepDt - fromBudget));

                // Dead or frozen: the input is still acknowledged, so the client is not left waiting,
                // but it moves nothing.
                if (world.Has<DeadComponent>(e))
                {
                    velocity.Linear = Vector3.Zero;
                    continue;
                }
                if (world.Has<OpenFPS.Server.Core.FrozenComponent>(e))
                {
                    velocity.Linear = Vector3.Zero;
                    continue;
                }
                // Seated: the seat owns the body (OccupancySystem places it after the vehicles move), so
                // only the look and, in a control seat, the controls are theirs. Driving comes through
                // this same input budget, so a driver cannot outrun it by sending packets faster either.
                if (world.Has<OccupantComponent>(e))
                {
                    if (input.LookDelta != Vector2.Zero)
                    {
                        player.Yaw = Turned(player.Yaw, input.LookDelta.X, stepDt);
                        player.Pitch = Math.Clamp(player.Pitch + (input.LookDelta.Y * RotationSpeed * stepDt), -1.5f, 1.5f);
                    }

                    var occupant = world.Get<OccupantComponent>(e);
                    if (occupant.Controls
                        && lookup.TryGetValue(occupant.RootEntityId, out var vehicle)
                        && world.IsAlive(vehicle))
                    {
                        DrivingSystem.ApplyControls(world, vehicle, input);
                        VehicleSignals.Horn(world, vehicle, input.Horn);
                        VehicleSignals.Indicate(world, vehicle, input.Indicator);
                    }
                    continue;
                }

                if (transform.Position.Y < voidThreshold)
                {
                    Log.Warning("MovementSystem: Player {User} fell into void at Y={Y}. Respawning.", player.Username, transform.Position.Y);
                    var sp = _maps.GetSpawnPoint(session.CurrentMapId);
                    transform.Position = sp.Position;
                    transform.Rotation = sp.Rotation;
                    velocity.Linear = Vector3.Zero;
                    transform.IsDirty = true;
                    
                    // The rest of the queue goes, or the player walks off the spawn point before the
                    // client has acknowledged the teleport.
                    while (session.InputQueue.TryDequeue(out _)) { }
                    session.GroundProbe.Invalidate(); // the remembered floor is at the old position
                    break; 
                }

                // Both hands on a pushed thing's handle: W and S push and pull, A and D steer as a car's do, Shift
                // runs with it (Cody, 2026-12-04). The body walks to where the hands put it (BodyWorldSystem), facing
                // the way they steer; only the look up and down stays the person's own.
                bool pushing = world.Has<PushingComponent>(e);
                if (pushing)
                {
                    ref var hold = ref world.Get<PushingComponent>(e);
                    hold.Forward = Axis(input.MoveDirection.Z);
                    hold.Turn = Axis(input.MoveDirection.X);
                    hold.Run = input.Sprint;
                    player.Yaw = MathF.Atan2(hold.Way.X, hold.Way.Z);
                    player.Pitch = Math.Clamp(player.Pitch + (input.LookDelta.Y * RotationSpeed * stepDt), -1.5f, 1.5f);
                    transform.Rotation = Quaternion.CreateFromYawPitchRoll(player.Yaw, player.Pitch, 0);
                    transform.IsDirty = true;
                }
                else if (input.LookDelta != Vector2.Zero)
                {
                    player.Yaw = Turned(player.Yaw, input.LookDelta.X, stepDt);
                    player.Pitch = Math.Clamp(player.Pitch + (input.LookDelta.Y * RotationSpeed * stepDt), -1.5f, 1.5f);
                    transform.Rotation = Quaternion.CreateFromYawPitchRoll(player.Yaw, player.Pitch, 0);
                    transform.IsDirty = true;
                }

                // Never write the floor's material into the player's: a person on a concrete roof was
                // concrete to anything that met them. Footsteps probe the ground themselves.
                float groundY = GroundProbeMemo.GetGroundHeight(world, grid, transform.Position, e.Id, ref session.GroundProbe, out _);

                Vector3 inputDir = Vector3.Zero;
                float speed = FootSpeed(input.Sprint, HandsService.SpeedLimit(world, e, lookup));
                if (pushing)
                {
                    // Straight to the place behind the hands, no faster than a run: the walls still hold the body,
                    // and a body held back holds the thing back (Pusher.Stood).
                    var to = world.Get<PushingComponent>(e).Stand - transform.Position;
                    to.Y = 0f;
                    float need = to.Length() / stepDt;
                    if (need > 1e-4f) inputDir = to / to.Length();
                    speed = MathF.Min(need, SprintSpeed);
                }
                else if (input.MoveDirection != Vector3.Zero)
                {
                    // A direction, not a speed: the client sends it normalised on foot, and a longer
                    // one from anywhere else would be a run faster than SprintSpeed.
                    var move = input.MoveDirection;
                    if (move.LengthSquared() > 1f) move = Vector3.Normalize(move);
                    inputDir = Vector3.Transform(move, Quaternion.CreateFromYawPitchRoll(player.Yaw, 0, 0));
                }

                var ctx = new SharedMovementEngine.MovementContext
                {
                    Position = transform.Position,
                    Velocity = velocity.Linear,
                    InputDirection = inputDir,
                    DeltaTime = stepDt,
                    GroundHeight = groundY,
                    Gravity = mapGravity,
                    JumpForce = JumpPower,
                    Speed = speed,
                    PlayerRadius = PlayerRadius,
                    PlayerHeight = PlayerHeight,
                    StepHeight = StepHeight,
                    IsJumpRequested = input.Jump && !pushing,
                    MapMin = mapMin,
                    MapMax = mapMax,
                    TileReady = tileReady,
                    TileMetres = tileMetres,
                };

                // The same step a client predicts with, over the server's view of the world (OnFoot): one
                // gather, in one order, for both.
                if (pushing) _held[0] = world.Get<PushingComponent>(e).Thing;
                var step = OnFoot.Step(ServerPhysicsView.Of(world, grid), e.Id, ctx, _scratch, pushing ? _held : null);
                NoteFling(player.Username, transform.Position, step.Position, stepDt, input, groundY, _scratch.Gathered.Count);

                transform.Position = step.Position;
                velocity.Linear = step.Velocity;
                player.IsGrounded = step.Grounded;
                transform.IsDirty = true;
                if (OnFoot.ContactOf(e.Id, material.Material, step) is { } contact) contacts.Add(contact);
                if (OnFoot.SecondContactOf(e.Id, material.Material, step) is { } second) contacts.Add(second);
            }
            // Dropped time is owed only to inputs that were waiting through it: kept, it would be a second of
            // free movement to spend later.
            if (session.InputQueue.IsEmpty) session.InputCredit = 0f;
        });
    }

    /// <summary>Whether a body-sized cylinder standing at <paramref name="pos"/> overlaps anything solid:
    /// the check before a teleport.</summary>
    public static bool CheckCollision(World world, SpatialGrid<Entity> grid, Vector3 pos, float radius, float height, Entity? ignoreEntity = null)
    {
        float footPadding = 0.4f;
        float checkHeight = height - footPadding;
        Vector3 checkCylCenter = pos + new Vector3(0, footPadding + (checkHeight / 2f), 0);

        IEnumerable<Entity> candidates;
        var geometry = grid.Geometry;
        if (geometry != null)
        {
            var near = new List<OpenFPS.Geometry.SolidRef>();
            var filter = new OpenFPS.Geometry.ExceptOwners(ignoreEntity?.Id ?? int.MinValue);
            var reach = new Vector3(radius, checkHeight * 0.5f, radius);
            geometry.Overlapping(checkCylCenter - reach, checkCylCenter + reach, OpenFPS.Geometry.GeometryLayers.Movement, ref filter, near);
            foreach (var s in near)
                if (OpenFPS.Geometry.SolidContact.CylinderIntersects(geometry, s, checkCylCenter, radius, checkHeight)) return true;
            var others = new List<Entity>();
            grid.CollectDynamicInRadius(pos, 10.0f, others, new HashSet<Entity>());
            candidates = others;
        }
        else candidates = grid.GetItemsInRadius(pos, 10.0f);

        foreach (var e in candidates)
        {
            if (ignoreEntity.HasValue && e.Id == ignoreEntity.Value.Id) continue;
            if (!world.Has<ColliderComponent>(e)) continue;
            
            ref var t = ref world.Get<Transform>(e);
            ref var c = ref world.Get<ColliderComponent>(e);
            if (!c.IsSolid) continue;

            Matrix4x4 worldToLocal = Matrix4x4.CreateFromQuaternion(Quaternion.Inverse(SharedMovementEngine.StandingRotation(c.Shape, t.Rotation)));
            Vector3 localPos = Vector3.Transform(checkCylCenter - t.Position, worldToLocal);
            
            if (GeometryUtils.AABBIntersectsCylinder(-c.Size/2f, c.Size/2f, localPos, radius, checkHeight))
            {
                return true;
            }
        }
        return false;
    }
}
