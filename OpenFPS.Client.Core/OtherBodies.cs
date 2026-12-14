using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Sound;
using OpenFPS.Physics;
using OpenFPS.Models;

namespace OpenFPS.Client.Core;

/// <summary>
/// Everybody else's feet (and lungs), derived from their interpolated transforms.
///
/// <para>Derived rather than sent: a footstep would be a reliable packet per body per half metre, and
/// would arrive describing a position the listener has already heard the body leave. From the
/// interpolated transform the step is exactly where this client has the body.</para>
///
/// <para>What counts as a stride is <see cref="StrideAccumulator"/>'s, shared with the local player.</para>
/// </summary>
public sealed class OtherBodies
{
    /// <summary>The clock other bodies' steps and breath are timed on: the audio world's, given by the session.
    /// One of its own until then.</summary>
    public IAudioClock Clock { get; set; } = new StopwatchAudioClock();

    // Timing only: the parts of one update, copied out for the city-load instrument (--city-load), which
    // asks which of them a first pass spends its hundreds of milliseconds in.
    internal static readonly string[] LabPartNames = { "classify", "breath", "stride", "ground", "foot", "land", "step", "depart" };
    internal const int LabClassify = 0, LabBreath = 1, LabStride = 2, LabGround = 3, LabFoot = 4, LabLand = 5, LabStep = 6, LabDepart = 7;
    internal const int LabPartCount = 8;
    internal readonly double[] LabPartLastMs = new double[LabPartCount];
    internal double LabLastMs;
    internal int LabLandCount, LabStepCount;
    internal double LabWorstLandMs, LabWorstStepMs;
    private readonly double[] _partMs = new double[LabPartCount];

    private static double Ms(long fromTicks)
        => (System.Diagnostics.Stopwatch.GetTimestamp() - fromTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    /// <summary>
    /// How fast a body no step stands (a walker placed on its path) may be moving vertically and still be
    /// standing on something, m/s: one tick of free fall is about 0.3 m/s. A player's body says whether it
    /// stands (EntityState.Grounding, physics stage 3); before that every body was read this way, and a jump's
    /// top, where the vertical speed passes zero, read as standing.
    /// </summary>
    public const float GroundedVerticalSpeed = 0.15f;

    /// <summary>Whether a body stands: as the server's step says, or from its vertical speed where no step
    /// stands it.</summary>
    public static bool Grounded(in EntitySnapshot body) => body.Grounding switch
    {
        Grounding.Grounded => true,
        Grounding.Airborne => false,
        _ => MathF.Abs(body.Velocity.Y) < GroundedVerticalSpeed,
    };

    /// <summary>Head above feet, metres: where a breath comes from, audible in the elevation.</summary>
    public const float HeadHeight = OpenFPS.Models.Speech.MouthHeight;

    /// <summary>One body's physical state: where its feet are in its gait, and how hard it is working.</summary>
    private sealed class Body
    {
        public readonly StrideAccumulator Stride = new();
        public readonly Breathing Lungs = new();
        public double LastSeenAt = -1;
        // 1 while walking, easing to 0 over <see cref="StandSeconds"/> once stopped, so the picture's legs come
        // together over about a step rather than snapping.
        public float PoseBlend;
    }

    /// <summary>
    /// Where a body is in its stride, for the picture (docs/GRAPHICS.md, stage 7 step 2): the accumulator's phase and
    /// step, and how far the walk has eased towards standing. A body never seen walking has blend 0.
    /// </summary>
    public readonly record struct Walk(float Phase, float StepMetres, float Blend);

    /// <summary>Seconds a stopped body's walk eases to standing: one step at the 1.4 m/s walk, about 0.5 s.</summary>
    public const float StandSeconds = 0.5f;

    /// <summary>Where <paramref name="id"/> is in its stride, or null if this client is not listening to its feet.</summary>
    public Walk? WalkOf(int id)
    {
        // The pictures' thread fills frames while this thread updates strides: the walks are published whole.
        lock (_walkLock) return _walks.TryGetValue(id, out var walk) ? walk : null;
    }

    private readonly Dictionary<int, Body> _bodies = new();
    private readonly List<int> _departed = new();

    // Each walking body's stride as last published, for the pictures' thread (WalkOf). The updates write into a
    // reused list and are applied under the lock once an update, so a walk read is always a whole one.
    private readonly Dictionary<int, Walk> _walks = new();
    private readonly object _walkLock = new();
    private readonly List<(int Id, Walk Walk)> _walkNow = new();
    private readonly List<int> _walkGone = new();

    /// <summary>A body put a foot down: where, on what, the variant, up or down, and whose body (the step
    /// is heard from inside that body's own collider, which must not occlude it; see
    /// ClientAudioSystem.OnPlayerFootstep).</summary>
    public event Action<Vector3, string, string, StepSlope, int>? OnStepTriggered;
    public event Action<Vector3, string, string>? OnLandTriggered;

    /// <summary>A body took a breath: who, from where, and what kind. Nothing subscribes: the voice was
    /// rejected by ear (see ClientGameSession).</summary>
    public event Action<int, Vector3, Breath>? OnBreath;

    /// <summary>Bodies being listened to. Diagnostic. The audio update thread runs the updates and publishes the
    /// count, so a lab's loop reads a whole one without touching the table.</summary>
    public int Count => Volatile.Read(ref _count);
    private int _count;

    public void Clear()
    {
        _bodies.Clear();
        Volatile.Write(ref _count, 0);
        lock (_walkLock) _walks.Clear();
    }

    /// <summary>How far through a step a body first heard walking is, from its id: the same on every
    /// machine and every run, and spread, so a crowd heard at once does not march in step.</summary>
    internal static float StridePhase(int id) => (uint)id * 2654435761u / 4294967296f;

    public void Update(WorldSnapshot snapshot, int localPlayerId)
    {
        long updateAt = System.Diagnostics.Stopwatch.GetTimestamp();
        double now = Clock.Now;
        LabLandCount = LabStepCount = 0;
        LabWorstLandMs = LabWorstStepMs = 0;
        _walkNow.Clear();
        _walkGone.Clear();

        foreach (var body in snapshot.DynamicEntities)
        {
            long partAt = System.Diagnostics.Stopwatch.GetTimestamp();
            if (body.Id == localPlayerId)
            {
                _partMs[LabClassify] += Ms(partAt);
                continue;
            }

            // Anything that walks: players and NPCs.
            var type = body.Definition.Type;
            if (type != EntityType.Player && type != EntityType.NPC)
            {
                _partMs[LabClassify] += Ms(partAt);
                continue;
            }

            // Only a body that walks has legs. A car IS an NPC to the server, and without this every car
            // trailed footsteps ("footsteps being drug behind it", sixteen a second at 30 km/h); then the
            // resolved spelling "ENGINE/", never on a snapshot, let cars walk again. The model table
            // reads the raw id the server writes: an aircraft, a bogie, a riding mower has no legs, a
            // push mower has its walker's (SmallMachineSpec.WalkedBehind).
            if (ModelKindTable.BodyOf(body.Definition.SoundEmitter.SoundId) is { } kind && kind != ModelBody.Walks)
            {
                _partMs[LabClassify] += Ms(partAt);
                continue;
            }

            // Nor somebody sitting in one: OccupancySystem gives an occupant the vehicle's velocity, heard
            // (Cody and Sean, 2026-10-05) as running footsteps from the driver's seat. The stride is
            // forgotten, so getting out does not finish a walk that started where they got in.
            if (body.Definition.RidingEntityId >= 0)
            {
                _bodies.Remove(body.Id);
                _walkGone.Add(body.Id);
                _partMs[LabClassify] += Ms(partAt);
                continue;
            }

            // Nobody is heard before the server has said where they are.
            if (body.Unplaced)
            {
                _partMs[LabClassify] += Ms(partAt);
                continue;
            }

            if (!_bodies.TryGetValue(body.Id, out var state))
            {
                _bodies[body.Id] = state = new Body();
                state.Stride.LegMetres = Gait.LegOf(OpenFPS.Graphics.Population.Of(body.Id).Metres);
                state.Stride.JoinMidStride(StridePhase(body.Id));
            }
            _partMs[LabClassify] += Ms(partAt);

            // Lungs run on elapsed time; a body just seen (or back after an absence) gets none.
            partAt = System.Diagnostics.Stopwatch.GetTimestamp();
            float dt = state.LastSeenAt < 0 ? 0f : (float)(now - state.LastSeenAt);
            state.LastSeenAt = now;
            if (dt > 0f && dt < 1f)
            {
                float speed = new Vector2(body.Velocity.X, body.Velocity.Z).Length();
                if (state.Lungs.Update(speed, dt, out var breath))
                    OnBreath?.Invoke(body.Id, body.Transform.Position + new Vector3(0, HeadHeight, 0), breath);
            }
            _partMs[LabBreath] += Ms(partAt);

            partAt = System.Diagnostics.Stopwatch.GetTimestamp();
            bool grounded = Grounded(body);
            var fall = state.Stride.Update(body.Transform.Position, body.Velocity, grounded, body.Transform.Rotation);
            _partMs[LabStride] += Ms(partAt);
            // The picture eases a stopped walk to standing over about a step; a walk that starts is at once at its
            // first footfall, because that footfall is heard at once.
            if (state.Stride.Walking) state.PoseBlend = 1f;
            else if (dt > 0f && dt < 1f) state.PoseBlend = MathF.Max(0f, state.PoseBlend - dt / StandSeconds);
            _walkNow.Add((body.Id, new Walk(state.Stride.StridePhase, state.Stride.StepMetres, state.PoseBlend)));
            if (!fall.Anything) continue;

            // The floor is asked only when a foot meets it: twice a second at a walk, not every frame.
            partAt = System.Diagnostics.Stopwatch.GetTimestamp();
            PhysicsUtils.GetGroundHeight(snapshot, body.Transform.Position, body.Id, out string material);
            _partMs[LabGround] += Ms(partAt);
            if (string.IsNullOrEmpty(material) || material == "None") material = "Generic";

            if (fall.Landed)
            {
                partAt = System.Diagnostics.Stopwatch.GetTimestamp();
                OnLandTriggered?.Invoke(body.Transform.Position, material, "0");
                double landMs = Ms(partAt);
                _partMs[LabLand] += landMs;
                LabLandCount++;
                if (landMs > LabWorstLandMs) LabWorstLandMs = landMs;
            }
            if (fall.Stepped)
            {
                partAt = System.Diagnostics.Stopwatch.GetTimestamp();
                var at = PhysicsUtils.FootOnFloor(snapshot, fall.StepPosition, body.Transform.Position, body.Velocity, body.Id, out var footMaterial);
                _partMs[LabFoot] += Ms(partAt);
                if (!string.IsNullOrEmpty(footMaterial) && footMaterial != "None") material = footMaterial;
                partAt = System.Diagnostics.Stopwatch.GetTimestamp();
                OnStepTriggered?.Invoke(at, material, "0", fall.Slope, body.Id);
                double stepMs = Ms(partAt);
                _partMs[LabStep] += stepMs;
                LabStepCount++;
                if (stepMs > LabWorstStepMs) LabWorstStepMs = stepMs;
            }
        }

        // Somebody who has gone loses their half-finished stride: back somewhere else, the distance
        // between is not something they walked.
        if (_bodies.Count == 0)
        {
            LabLastMs = Ms(updateAt);
            Array.Clear(_partMs);
            Array.Clear(LabPartLastMs);
            Volatile.Write(ref _count, 0);
            lock (_walkLock) _walks.Clear();
            return;
        }
        long departAt = System.Diagnostics.Stopwatch.GetTimestamp();
        _departed.Clear();
        foreach (var id in _bodies.Keys)
            if (!snapshot.Entities.ContainsKey(id)) _departed.Add(id);
        foreach (var id in _departed) _bodies.Remove(id);
        lock (_walkLock)
        {
            foreach (int id in _walkGone) _walks.Remove(id);
            foreach (int id in _departed) _walks.Remove(id);
            foreach (var (id, walk) in _walkNow) _walks[id] = walk;
        }
        _partMs[LabDepart] += Ms(departAt);

        Volatile.Write(ref _count, _bodies.Count);
        LabLastMs = Ms(updateAt);
        Array.Copy(_partMs, LabPartLastMs, _partMs.Length);
        Array.Clear(_partMs);
    }
}
