using System.Numerics;
using System.Runtime.CompilerServices;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Sound;
using Serilog;

namespace OpenFPS.Server.Systems;

/// <summary>
/// Trailers attached behind tractors (docs/TRAILER.md section 3, stage 2): the compose pose, the
/// follower state per pair and the four wire wheel states. The follower is the physics' one law
/// (<see cref="TrailerFollower"/>); a trailer is an entity of its own and never a second half of the
/// tractor's collider.
/// </summary>
public sealed partial class VehicleSystem
{
    private sealed class TrailerHitch
    {
        public required Entity Tractor;
        public required int TractorId;
        public DemoVehicle? Towed;
        public required Entity Trailer;
        public required string Preset;
        public TrailerFollowerState Follower;
        public Vector3 LastTractorPosition;
        public float LastTractorHeading;
        public bool Started;
        public OpenFPS.Physics.WheelState[] Wheels = System.Array.Empty<OpenFPS.Physics.WheelState>();
        public bool Overlapping;
    }

    private sealed class MapTrailers
    {
        public readonly Dictionary<int, TrailerHitch> ByTractor = new();
        public readonly Dictionary<int, TrailerHitch> ByTrailer = new();
    }

    private static readonly ConditionalWeakTable<World, MapTrailers> _trailers = new();
    private static readonly TrailerFollower _follower = new();

    /// <summary>The trailer's rear behind the tractor origin when coupled straight, derived from the geometry.</summary>
    private static float CombinationRearMetres
        => TrailerGeometry.BodyCentreBehindKingpinMetres - TrailerGeometry.RearZ - TrailerGeometry.TractorKingpinZ;

    /// <summary>Drops a hitch and puts its traffic tractor's rear extent back to half its own length.</summary>
    private static void ForgetHitch(MapTrailers state, TrailerHitch hitch)
    {
        state.ByTractor.Remove(hitch.TractorId);
        state.ByTrailer.Remove(hitch.Trailer.Id);
        if (hitch.Towed != null && hitch.Towed.Entity == hitch.Tractor)
            hitch.Towed.RearMetres = 0.5f * hitch.Towed.LengthMetres;
    }

    /// <summary>
    /// Removes an attached trailer when its tractor is destroyed outside VehicleSystem.Forget
    /// (MapManager.DestroyEntity): removing a tractor takes its trailer by the same rule.
    /// </summary>
    public static void OnEntityDestroyed(MapManager maps, string mapId, World world, Entity entity)
    {
        if (!_trailers.TryGetValue(world, out var state)) return;
        if (state.ByTractor.TryGetValue(entity.Id, out var hitch) && hitch.Tractor == entity)
        {
            ForgetHitch(state, hitch);
            if (hitch.Trailer != entity && world.IsAlive(hitch.Trailer)) maps.DestroyEntity(mapId, hitch.Trailer);
            return;
        }
        if (state.ByTrailer.TryGetValue(entity.Id, out var hit) && hit.Trailer == entity)
            ForgetHitch(state, hit);
    }

    [ThreadStatic] private static List<PhysicsBody>? _overlapBodies;

    /// <summary>
    /// Spawns a trailer coupled behind <paramref name="tractor"/> on <paramref name="mapId"/> and
    /// starts its follower aligned behind the tractor's current pose. Returns Entity.Null, with a
    /// warning, for an unknown preset, a second trailer on the same tractor, or a traffic shuttle
    /// whose in-place turn has no closed route to follow.
    /// </summary>
    public Entity AttachTrailer(MapManager maps, string mapId, Entity tractor, string preset = "dry_van_48")
    {
        if (!maps.TryGetMap(mapId, out var world, out _, out _, out _))
        {
            Log.Warning("Map {Map}: trailer attach refused for entity {Tractor}: no such loaded map.", mapId, tractor.Id);
            return Entity.Null;
        }
        return AttachTrailer(maps, mapId, world, tractor, preset);
    }

    /// <summary>Spawns and attaches a trailer in the already resolved world of <paramref name="mapId"/>.</summary>
    public Entity AttachTrailer(MapManager maps, string mapId, World world, Entity tractor, string preset = "dry_van_48")
    {
        if (!world.IsAlive(tractor) || !world.Has<Transform>(tractor))
        {
            Log.Warning("Map {Map}: trailer attach refused: tractor entity {Tractor} is not alive with a transform.", mapId, tractor.Id);
            return Entity.Null;
        }
        if (!TrailerProfile.Knows(preset))
        {
            Log.Warning("Map {Map}: trailer attach refused: trailer preset '{Preset}' is not known.", mapId, preset);
            return Entity.Null;
        }
        if (_byEntity.TryGetValue((mapId, tractor.Id), out var traffic) && traffic.Line == null)
        {
            Log.Warning("Map {Map}: trailer attach refused for '{Name}': its shuttle has no closed route and turns in place.", mapId, traffic.DisplayName);
            return Entity.Null;
        }
        var state = _trailers.GetValue(world, static _ => new MapTrailers());
        if (state.ByTractor.TryGetValue(tractor.Id, out var existing))
        {
            if (world.IsAlive(existing.Trailer))
            {
                Log.Warning("Map {Map}: tractor entity {Tractor} already pulls a trailer; second attach refused.", mapId, tractor.Id);
                return Entity.Null;
            }
            ForgetHitch(state, existing);
        }

        var profile = TrailerProfile.ByName(preset);
        var transform = world.Get<Transform>(tractor);
        MathHelper.ToYawPitch(transform.Rotation, out float heading, out _);
        var pace = new TractorPose(transform.Position, heading);
        var follower = new TrailerFollowerState();
        var pose = _follower.Reset(ref follower, pace);
        string soundId = ModelKindTable.IdOf(ModelSynth.Trailer, preset);
        float range = Loudness.AudibleRange(profile.SourceLevelDb, Loudness.ShippedCompression,
                                            Loudness.WorkingDistanceInForce(ModelKindTable.WorkingDistanceOf(soundId)));
        var trailer = maps.SpawnEntity(mapId, w => w.Create(
            EntityType.NPC,
            new Transform { Position = pose.Centre, Rotation = Quaternion.CreateFromYawPitchRoll(pose.Heading, 0f, 0f), IsDirty = true },
            new Velocity { Linear = pose.CentreVelocity },
            new ColliderComponent
            {
                Shape = ColliderShape.Box,
                Size = new Vector3(TrailerGeometry.BodyWidthMetres, TrailerGeometry.BodyHeightMetres, TrailerGeometry.BodyLengthMetres),
                IsSolid = true,
            },
            new NameComponent { Name = profile.Name },
            new IdentityComponent { Name = profile.Name, Description = profile.Description, Announce = true },
            new TrailerComponent { Preset = preset, TowedById = tractor.Id },
            new SoundEmitterComponent
            {
                IsSynth = true,
                SoundId = soundId,
                Mode = PlaybackMode.LoopOne,
                Volume = 1f,
                Range = range,
                MinDistance = 3f,
            }));
        if (trailer == Entity.Null) return Entity.Null;

        _byEntity.TryGetValue((mapId, tractor.Id), out var towed);
        var hitch = new TrailerHitch
        {
            Tractor = tractor,
            TractorId = tractor.Id,
            Towed = towed,
            Trailer = trailer,
            Preset = preset,
            Follower = follower,
            LastTractorPosition = pace.Position,
            LastTractorHeading = pace.Heading,
            Started = true,
        };
        hitch.Wheels = new OpenFPS.Physics.WheelState[TrailerGeometry.WheelPositions];
        EncodeTrailerWheels(world, hitch, pose.WheelSpinRadPerSec);
        state.ByTractor[tractor.Id] = hitch;
        state.ByTrailer[trailer.Id] = hitch;
        if (towed != null) towed.RearMetres = CombinationRearMetres;
        CheckTrailerOverlap(world, hitch, pose, null);
        Log.Information("Map {Map}: trailer '{Preset}' (entity {Trailer}) attached behind entity {Tractor}.", mapId, preset, trailer.Id, tractor.Id);
        return trailer;
    }

    /// <summary>Removes the trailer and its follower from the tractor; the trailer entity is destroyed.</summary>
    public bool DetachTrailer(MapManager maps, string mapId, World world, Entity tractor)
    {
        if (!_trailers.TryGetValue(world, out var state) || !state.ByTractor.TryGetValue(tractor.Id, out var hitch)) return false;
        ForgetHitch(state, hitch);
        if (world.IsAlive(hitch.Trailer)) maps.DestroyEntity(mapId, hitch.Trailer);
        return true;
    }

    /// <summary>The trailer attached behind <paramref name="tractor"/>, or false when it pulls none.</summary>
    public static bool TryGetTrailer(World world, Entity tractor, out Entity trailer)
    {
        if (_trailers.TryGetValue(world, out var state)
            && state.ByTractor.TryGetValue(tractor.Id, out var hitch)
            && hitch.Tractor == tractor && world.IsAlive(hitch.Trailer))
        {
            trailer = hitch.Trailer;
            return true;
        }
        trailer = Entity.Null;
        return false;
    }

    /// <summary>A trailer's wheels as the wire sends them (four positions, dual wheels), if it is attached.</summary>
    public static bool TryGetTrailerWheels(World world, Entity trailer, out OpenFPS.Physics.WheelState[]? wheels)
    {
        if (_trailers.TryGetValue(world, out var state)
            && state.ByTrailer.TryGetValue(trailer.Id, out var hitch)
            && hitch.Trailer == trailer && world.IsAlive(trailer))
        {
            wheels = hitch.Wheels;
            return true;
        }
        wheels = null;
        return false;
    }

    /// <summary>
    /// Steps the trailer behind <paramref name="tractor"/> from its end-of-tick pose and body-origin
    /// velocity, writing the trailer's transform, rotation, velocity and wheel states. A first step
    /// or a jump in the tractor's pose (a teleport) resets the follower straight behind it.
    /// <paramref name="view"/> is the map's physics view for the overlap check when available.
    /// </summary>
    public static void StepAttachedTrailer(World world, Entity tractor, TractorPose pose, Vector3 velocity, float dt,
                                           ServerPhysicsView? view = null,
                                           Action<int, string, IReadOnlyList<TransientSound>>? heard = null)
    {
        if (!_trailers.TryGetValue(world, out var state) || !state.ByTractor.TryGetValue(tractor.Id, out var hitch)) return;
        if (!world.IsAlive(tractor) || hitch.Tractor != tractor)
        {
            ForgetHitch(state, hitch);
            return;
        }
        if (!world.IsAlive(hitch.Trailer))
        {
            ForgetHitch(state, hitch);
            return;
        }

        float moved = Vector3.Distance(pose.Position, hitch.LastTractorPosition);
        float speed = velocity.Length();
        float headingChange = MathHelper.WrapAngle(pose.Heading - hitch.LastTractorHeading);
        bool teleport = !hitch.Started
                        || moved > MathF.Max(1f, speed * dt * 2f + 0.5f)
                        || MathF.Abs(headingChange) > MathF.PI * 0.5f;
        TrailerPose trailerPose;
        if (teleport)
        {
            trailerPose = _follower.Reset(ref hitch.Follower, pose);
            hitch.Started = true;
        }
        else
        {
            float yawRate = dt > 0f ? headingChange / dt : 0f;
            trailerPose = _follower.Step(ref hitch.Follower, pose, velocity, yawRate, dt);
        }

        hitch.LastTractorPosition = pose.Position;
        hitch.LastTractorHeading = pose.Heading;
        WriteTrailer(world, hitch, trailerPose);
        CheckTrailerOverlap(world, hitch, trailerPose, view);
        if (trailerPose.LashTakenUp && trailerPose.LashTakeUpSpeed > 0f && heard != null)
        {
            float tractorMass = TractorMassKg(world, tractor);
            float trailerMass = TrailerProfile.ByName(hitch.Preset).EmptyMassKg;
            var sounds = FifthWheelClunk.At(pose, trailerPose.LashTakeUpSpeed, tractorMass, trailerMass);
            if (sounds.Count > 0) heard(tractor.Id, "fifth wheel", sounds);
        }
    }

    /// <summary>The tractor's mass for the hitch contact's reduced mass, from its driven or traffic preset.</summary>
    private static float TractorMassKg(World world, Entity tractor)
    {
        string? preset = world.Has<DriveComponent>(tractor) ? world.Get<DriveComponent>(tractor).Preset
                       : world.Has<VehicleComponent>(tractor) ? world.Get<VehicleComponent>(tractor).VehicleType
                       : null;
        return !string.IsNullOrEmpty(preset) && VehicleProfile.Presets.ContainsKey(preset)
            ? VehicleProfile.ByName(preset).MassKg
            : VehicleProfile.Truck.MassKg;
    }

    private static void WriteTrailer(World world, TrailerHitch hitch, in TrailerPose pose)
    {
        ref var t = ref world.Get<Transform>(hitch.Trailer);
        t.Position = pose.Centre;
        t.Rotation = Quaternion.CreateFromYawPitchRoll(pose.Heading, 0f, 0f);
        t.IsDirty = true;
        world.Get<Velocity>(hitch.Trailer).Linear = pose.CentreVelocity;
        EncodeTrailerWheels(world, hitch, pose.WheelSpinRadPerSec);
    }

    private static void EncodeTrailerWheels(World world, TrailerHitch hitch, float spin)
    {
        float gravity = PhysicsConstants.GravityOf(world);
        // Four positions, each a dual pair; the empty trailer's mass is shared evenly over them.
        float load = TrailerGeometry.EmptyMassKg * gravity / TrailerGeometry.WheelPositions;
        byte surface = RoadSurfaces.IndexOf(RoadSurfaces.Default);
        for (int i = 0; i < hitch.Wheels.Length; i++)
            hitch.Wheels[i] = OpenFPS.Physics.WheelState.Encode(load, spin, 0f, 0f, surface, 0f);
    }

    // The follower does not test walls or drive its own collision: a trailer overlapping a solid is
    // detected and logged here, the deliberate limit of stage 2 (docs/TRAILER.md section 3).
    private static void CheckTrailerOverlap(World world, TrailerHitch hitch, in TrailerPose pose, ServerPhysicsView? view)
    {
        float height = TrailerGeometry.BodyHeightMetres;
        float clearance = MathF.Min(0.35f, height * 0.5f);
        float boxHeight = MathF.Max(0.3f, height - clearance);
        var centre = pose.Centre + new Vector3(0f, clearance + boxHeight * 0.5f, 0f);
        var size = new Vector3(TrailerGeometry.BodyWidthMetres, boxHeight, TrailerGeometry.BodyLengthMetres);
        var rotation = Quaternion.CreateFromYawPitchRoll(pose.Heading, 0f, 0f);
        int other = -1;
        if (view != null)
        {
            var bodies = _overlapBodies ??= new List<PhysicsBody>(64);
            view.Boxes(centre, TrailerGeometry.BodyLengthMetres * 0.5f + 1f, bodies);
            foreach (var body in bodies)
            {
                if (body.Id == hitch.TractorId || body.Id == hitch.Trailer.Id) continue;
                if (!view.TryEntity(body.Id, out var entity) || IsOfTractor(world, entity, hitch.TractorId)) continue;
                if (BoxesOverlap(centre, size, rotation, body.Centre, body.Size, body.Rotation)) { other = body.Id; break; }
            }
        }
        else
        {
            world.Query(new QueryDescription().WithAll<Transform, ColliderComponent>(), (Entity e, ref Transform t, ref ColliderComponent c) =>
            {
                if (other >= 0 || !c.IsSolid || e.Id == hitch.TractorId || e.Id == hitch.Trailer.Id) return;
                if (IsOfTractor(world, e, hitch.TractorId)) return;
                if (BoxesOverlap(centre, size, rotation, t.Position, c.Size, t.Rotation)) other = e.Id;
            });
        }
        if (other >= 0 && !hitch.Overlapping)
            Log.Warning("Trailer {Trailer} (preset {Preset}, behind tractor {Tractor}) overlaps solid entity {Other} at {At}: the follower does not test walls in this stage (docs/TRAILER.md section 3).",
                        hitch.Trailer.Id, hitch.Preset, hitch.TractorId, other, pose.Centre);
        hitch.Overlapping = other >= 0;
    }

    private static bool IsOfTractor(World world, Entity e, int tractorId)
    {
        if (e.Id == tractorId) return true;
        if (world.Has<OccupantComponent>(e) && world.Get<OccupantComponent>(e).RootEntityId == tractorId) return true;
        if (world.Has<ParentComponent>(e) && world.Get<ParentComponent>(e).ParentEntityId == tractorId) return true;
        return false;
    }

    // Separating-axis test for two oriented boxes in 3D, so the trailer's long turned box is tested
    // against the solid boxes as they stand.
    private static bool BoxesOverlap(Vector3 centreA, Vector3 sizeA, Quaternion rotationA,
                                     Vector3 centreB, Vector3 sizeB, Quaternion rotationB)
    {
        var ma = Matrix4x4.CreateFromQuaternion(rotationA);
        var mb = Matrix4x4.CreateFromQuaternion(rotationB);
        Span<Vector3> axesA = stackalloc Vector3[3]
        {
            new(ma.M11, ma.M12, ma.M13), new(ma.M21, ma.M22, ma.M23), new(ma.M31, ma.M32, ma.M33),
        };
        Span<Vector3> axesB = stackalloc Vector3[3]
        {
            new(mb.M11, mb.M12, mb.M13), new(mb.M21, mb.M22, mb.M23), new(mb.M31, mb.M32, mb.M33),
        };
        var halfA = sizeA * 0.5f;
        var halfB = sizeB * 0.5f;
        var delta = centreB - centreA;
        for (int i = 0; i < 3; i++)
        {
            if (Separated(axesA[i], axesA, axesB, halfA, halfB, delta)) return false;
            if (Separated(axesB[i], axesA, axesB, halfA, halfB, delta)) return false;
        }
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
            {
                var axis = Vector3.Cross(axesA[i], axesB[j]);
                if (axis.LengthSquared() < 1e-12f) continue;
                if (Separated(axis, axesA, axesB, halfA, halfB, delta)) return false;
            }
        return true;
    }

    private static bool Separated(Vector3 axis, ReadOnlySpan<Vector3> axesA, ReadOnlySpan<Vector3> axesB,
                                  Vector3 halfA, Vector3 halfB, Vector3 delta)
    {
        float radiusA = MathF.Abs(Vector3.Dot(axis, axesA[0])) * halfA.X
                      + MathF.Abs(Vector3.Dot(axis, axesA[1])) * halfA.Y
                      + MathF.Abs(Vector3.Dot(axis, axesA[2])) * halfA.Z;
        float radiusB = MathF.Abs(Vector3.Dot(axis, axesB[0])) * halfB.X
                      + MathF.Abs(Vector3.Dot(axis, axesB[1])) * halfB.Y
                      + MathF.Abs(Vector3.Dot(axis, axesB[2])) * halfB.Z;
        return MathF.Abs(Vector3.Dot(delta, axis)) > radiusA + radiusB;
    }
}
