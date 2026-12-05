using System.Globalization;
using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Materials;

namespace OpenFPS.Client.Core;

/// <summary>
/// The edge warning (docs/OPEN_WORLD.md 7.4): walking toward ground more than half a metre below the feet,
/// the client says how far it is, once per edge. It reads the same ground the movement walks
/// (<see cref="GroundAhead"/>) and follows the way ahead in steps short enough that a kerb, a step or a
/// stair tread is never a cliff: a drop between two samples no deeper than a step, or than the movement's
/// own 45-degree slope allows over that distance, is walked, not fallen off. It speaks the player's units.
/// </summary>
public sealed class EdgeWarnings
{
    /// <summary>How far below the feet the ground at the look-ahead point must be to be an edge, metres. A
    /// step is 40 cm and a kerb 12 to 20 cm, so half a metre is deeper than either.</summary>
    public const float WarnBelowMetres = 0.5f;

    /// <summary>How far ahead the ground is read: the body's own way for a second.</summary>
    public const float LookSeconds = 1f;

    /// <summary>The shortest way ahead that is looked at, metres: a creeping walk still sees a step ahead.</summary>
    public const float MinLookMetres = 1f;

    /// <summary>How far apart the samples along the way are, metres: just under one of the game's 28 cm
    /// stair goings, so a point sample crosses at most one tread edge and a flight never reads as a
    /// cliff.</summary>
    public const float SampleMetres = 0.25f;

    /// <summary>
    /// How far a body must walk with no edge ahead before the warning may be given again, metres: about
    /// two strides at the game's 4.5 m/s walk (StrideAccumulator.StepLength), far enough that turning round
    /// at a parapet and leaning back does not say it twice.
    /// </summary>
    public const float RearmMetres = 3f;

    /// <summary>How fast the body must be moving to count as walking, m/s: the stride's own least.</summary>
    public const float MinWalkSpeed = StrideAccumulator.MinStrideSpeed;

    /// <summary>No ground found within this far below the feet is said as a long drop, metres.</summary>
    public const float LongDropMetres = 50f;

    /// <summary>A fall this steep counts as a cliff: the movement's walkable slope is 45 degrees
    /// (SolidContact.WalkableCos), a rise of one over one.</summary>
    private const float WalkableSlope = 1f;

    /// <summary>The most a sample may fall and still be walked: a step down, or the steepest walkable
    /// slope over one sample. Anything deeper between two samples is a drop, not a descent.</summary>
    public static readonly float WalkableDrop = MathF.Max(BodyStepHeight, SampleMetres * WalkableSlope);

    /// <summary>A hair of tolerance on the slope limit: a 45-degree face read as a few ten-thousandths over
    /// one over one is still the movement's own walkable face.</summary>
    private const float SlopeTolerance = 0.01f;

    private const float BodyStepHeight = OpenFPS.Physics.BodyConstants.StepHeight;

    /// <summary>An edge that was said, for the log and for tests: the words, the drop at the look-ahead
    /// point (infinite for no ground within <see cref="LongDropMetres"/>), what is below and how far it
    /// looked.</summary>
    public readonly record struct Heard(string Line, float DepthMetres, string Material, float LookMetres)
    {
        public bool Water => AcousticRegistry.IsLiquid(Material);
        public bool Long => float.IsPositiveInfinity(DepthMetres) || DepthMetres > EdgeWarnings.LongDropMetres;
    }

    private bool _warned;
    private Vector3 _lastEdgeAt;

    /// <summary>Forget the edge: a spawn, a teleport, getting into a seat.</summary>
    public void Reset()
    {
        _warned = false;
        _lastEdgeAt = default;
    }

    /// <summary>
    /// One look from the body: <paramref name="feet"/> where it stands, <paramref name="velocity"/> which
    /// way and how fast it goes, on foot and grounded. Returns the words when this look is a new edge, else
    /// null. <paramref name="enabled"/> is the player's switch, so an off aid costs nothing.
    /// </summary>
    public Heard? Update(WorldSnapshot snapshot, Vector3 feet, Vector3 velocity, bool grounded, bool riding,
                         int ownEntityId, bool enabled, UnitSystem units)
    {
        if (!enabled || riding)
        {
            Reset();
            return null;
        }
        if (!grounded) return null;

        float speed = new Vector2(velocity.X, velocity.Z).Length();
        if (speed < MinWalkSpeed) return null;
        var direction = new Vector2(velocity.X, velocity.Z) / speed;
        float look = MathF.Max(MinLookMetres, speed * LookSeconds);
        var flat = new Vector3(direction.X, 0f, direction.Y);

        // The ground at the look-ahead point first: with it no deeper than half a metre below the feet,
        // nothing along the way can be an edge, and the common frame costs one probe.
        var farPoint = feet + flat * look;
        var far = GroundAhead.At(snapshot, farPoint, feet.Y + BodyStepHeight, ownEntityId);
        float farDrop = far.Found ? feet.Y - far.Height : float.PositiveInfinity;
        if (farDrop <= WarnBelowMetres)
        {
            Cleared(feet);
            return null;
        }

        // The way to it, sample by sample, following the ground up and down: a flight's treads and a
        // walkable slope never fall more than a step between two samples, a cliff does. The path starts
        // from the point under the body, not the feet: on a flight the footprint lifts the feet onto the
        // tread behind, and counting that lift again at the first sample made a stair a cliff.
        var under = GroundAhead.At(snapshot, feet, feet.Y + BodyStepHeight, ownEntityId, footprint: false);
        float previous = under.Found ? under.Height : feet.Y;
        bool cliff = false;
        float cliffAt = float.PositiveInfinity;
        int samples = Math.Max(1, (int)MathF.Ceiling(look / SampleMetres));
        var last = far;
        for (int i = 1; i <= samples; i++)
        {
            float along = MathF.Min(i * SampleMetres, look);
            var at = feet + flat * along;
            // The limit follows the ground read so far: high enough for the next tread of a stair or a
            // 45-degree slope, low enough not to take a ceiling over the walk for the ground.
            float top = MathF.Max(previous, feet.Y) + BodyStepHeight + SampleMetres;
            var ground = GroundAhead.At(snapshot, at, top, ownEntityId, footprint: false);
            if (!ground.Found)
            {
                if (!cliff) cliffAt = along;
                cliff = true;
            }
            else
            {
                if (previous - ground.Height > WalkableDrop + SlopeTolerance)
                {
                    if (!cliff) cliffAt = along;
                    cliff = true;
                }
                previous = ground.Height;
            }
            last = ground;
        }

        float depth = last.Found ? feet.Y - last.Height : float.PositiveInfinity;
        // A parapet, a wall or a closed door between the body and the drop is something to walk into,
        // not off: no warning, and the latch is cleared by walking on as usual.
        if (!cliff || depth <= WarnBelowMetres
            || GroundAhead.Blocked(snapshot, feet, flat, cliffAt, ownEntityId))
        {
            Cleared(feet);
            return null;
        }

        _lastEdgeAt = Flat(feet);
        if (_warned) return null;
        _warned = true;

        return new Heard(Words(depth, last.Water, units), depth, last.Material, look);
    }

    /// <summary>Three metres of walking with no edge ahead clears the latch, so an edge met again after
    /// walking away is said again.</summary>
    private void Cleared(Vector3 feet)
    {
        if (_warned && new Vector2(feet.X - _lastEdgeAt.X, feet.Z - _lastEdgeAt.Z).Length() >= RearmMetres)
            _warned = false;
    }

    private static Vector3 Flat(Vector3 p) => new(p.X, 0f, p.Z);

    /// <summary>The warning's words: a long drop, water below, or a depth in the player's units.</summary>
    public static string Words(float depthMetres, bool water, UnitSystem units)
        => float.IsPositiveInfinity(depthMetres) || depthMetres > LongDropMetres
            ? "Edge ahead, a long drop"
            : water
                ? "Edge ahead, water below"
                : $"Edge ahead, {DepthWords(depthMetres, units)}";

    /// <summary>
    /// A drop in the player's units: whole metres or feet over two, halves under, as a compound number
    /// before the noun ("6 metre drop", "20 foot drop", "1.5 metre drop"). Metric and US alike.
    /// </summary>
    public static string DepthWords(float depthMetres, UnitSystem units)
    {
        float value = units == UnitSystem.US ? depthMetres / UnitWords.MetresPerFoot : depthMetres;
        float rounded = value < 2f
            ? MathF.Round(value * 2f, MidpointRounding.AwayFromZero) / 2f
            : MathF.Round(value);
        string number = rounded == MathF.Floor(rounded)
            ? rounded.ToString("0", CultureInfo.InvariantCulture)
            : rounded.ToString("0.#", CultureInfo.InvariantCulture);
        return $"{number} {(units == UnitSystem.US ? "foot" : "metre")} drop";
    }
}
