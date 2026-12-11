using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// What the picture shows between the game loop's frames. The game loop runs from 7 to 60 times a second and the
/// picture is drawn up to 60, so a body placed only where each frame has it slides in steps. Here each body slides
/// from where it is shown to where the newest frame has it, over the time frames have lately taken to arrive, and the
/// camera eases round to where the player faces instead of jumping there. The picture runs about one frame behind the
/// game loop, as any smoothing between known places must; the ears do not wait for it. On the render thread only.
/// </summary>
public sealed class Glide
{
    /// <summary>
    /// Faster than anything moves on a map, m/s: an aircraft lands at about 70. A body or eye that jumps faster
    /// than this between frames was moved there (a teleport, a respawn), and is shown there at once.
    /// </summary>
    public const float FastestMetresPerSecond = 150f;

    /// <summary>
    /// How the camera eases into a turn, s: each drawing covers 1 - e^(-dt/tau) of the turn left, so a 45-degree tap
    /// comes within a degree of its mark in 0.23 s and a held sweep is followed about 0.06 s behind.
    /// </summary>
    public const double TurnSeconds = 0.06;

    // The gap between frames is averaged so that one late frame does not slow every slide after it. The longest is
    // a quarter of a second: a game loop slower than 4 Hz is stalled, and its bodies are shown where they are.
    private const double GapWeight = 0.25, ShortestGapSeconds = 1.0 / 240.0, LongestGapSeconds = 0.25;

    private struct Track
    {
        public Vector3 From, To;
        public Quaternion FromTurn, ToTurn;
    }

    private readonly Dictionary<int, Track> _tracks = new();
    private readonly HashSet<int> _seen = new();
    private readonly List<int> _gone = new();
    private object? _frame;
    private double _arrivedAt = double.NaN, _gap = 1.0 / 30.0;
    private Track _eye;
    private bool _hasEye;
    private Vector3 _forward;
    private double _lookedAt = double.NaN;

    /// <summary>The time frames have lately taken to arrive, s.</summary>
    public double Gap => _gap;

    /// <summary>
    /// Takes a new frame: each of its bodies slides from where it is shown at <paramref name="now"/> (seconds on any
    /// steady clock) to where the frame has it, and so does the eye when the frame was filled from one. The same
    /// frame again changes nothing.
    /// </summary>
    public void Arrive(object frame, IReadOnlyList<WorldPicture.Body> bodies, Vector3? eye, double now)
    {
        if (ReferenceEquals(frame, _frame)) return;
        float shown = Progress(now);
        double since = double.IsNaN(_arrivedAt) ? _gap : now - _arrivedAt;
        if (!double.IsNaN(_arrivedAt))
            _gap = Math.Clamp(_gap + GapWeight * (since - _gap), ShortestGapSeconds, LongestGapSeconds);
        // A slide may be at most as long as the gap it covers allows at the fastest speed anything moves.
        float reach = FastestMetresPerSecond * (float)Math.Max(since, _gap);
        _seen.Clear();
        for (int i = 0; i < bodies.Count; i++)
        {
            var b = bodies[i];
            _seen.Add(b.Id);
            _tracks[b.Id] = _tracks.TryGetValue(b.Id, out var was) ? Next(was, shown, b.Position, b.Rotation, reach)
                                                                    : Still(b.Position, b.Rotation);
        }
        _gone.Clear();
        foreach (int id in _tracks.Keys) if (!_seen.Contains(id)) _gone.Add(id);
        for (int i = 0; i < _gone.Count; i++) _tracks.Remove(_gone[i]);
        if (eye is { } at)
        {
            _eye = _hasEye ? Next(_eye, shown, at, Quaternion.Identity, reach) : Still(at, Quaternion.Identity);
            _hasEye = true;
        }
        _frame = frame;
        _arrivedAt = now;
    }

    /// <summary>How far through its slide everything is at <paramref name="now"/>, 0 to 1.</summary>
    public float Progress(double now)
        => double.IsNaN(_arrivedAt) ? 1f : (float)Math.Clamp((now - _arrivedAt) / _gap, 0.0, 1.0);

    /// <summary><paramref name="body"/> where it is shown at <paramref name="progress"/>; as the frame has it if it
    /// arrived after the frame was taken.</summary>
    public WorldPicture.Body Shown(in WorldPicture.Body body, float progress)
    {
        if (!_tracks.TryGetValue(body.Id, out var t)) return body;
        return body with { Position = Vector3.Lerp(t.From, t.To, progress), Rotation = Quaternion.Slerp(t.FromTurn, t.ToTurn, progress) };
    }

    /// <summary>
    /// A point and direction carried on body <paramref name="id"/> (a lamp's), moved from where the frame has the body
    /// to where it is shown at <paramref name="progress"/>.
    /// </summary>
    public (Vector3 At, Vector3 Axis) Carried(int id, Vector3 at, Vector3 axis, float progress)
    {
        if (!_tracks.TryGetValue(id, out var t)) return (at, axis);
        var turn = Quaternion.Slerp(t.FromTurn, t.ToTurn, progress) * Quaternion.Conjugate(t.ToTurn);
        return (Vector3.Lerp(t.From, t.To, progress) + Vector3.Transform(at - t.To, turn), Vector3.Transform(axis, turn));
    }

    /// <summary>
    /// The camera at <paramref name="now"/>: the eye slid as the bodies are (or <paramref name="eye"/> itself before
    /// any frame brought one), and the view turned part of the way from where it was drawn towards
    /// <paramref name="forward"/>, the way the player now faces.
    /// </summary>
    public (Vector3 Eye, Vector3 Forward) Look(Vector3 eye, Vector3 forward, double now)
    {
        var shownEye = _hasEye ? Vector3.Lerp(_eye.From, _eye.To, Progress(now)) : eye;
        forward = Vector3.Normalize(forward);
        if (double.IsNaN(_lookedAt) || _forward == Vector3.Zero) _forward = forward;
        else _forward = Turn(_forward, forward, 1f - (float)Math.Exp(-Math.Max(0.0, now - _lookedAt) / TurnSeconds));
        _lookedAt = now;
        return (shownEye, _forward);
    }

    /// <summary>Forgets everything shown: the next frame and look are drawn where they are.</summary>
    public void Reset()
    {
        _tracks.Clear();
        _frame = null;
        _arrivedAt = _lookedAt = double.NaN;
        _hasEye = false;
        _forward = Vector3.Zero;
    }

    private static Track Still(Vector3 at, Quaternion turn) => new() { From = at, To = at, FromTurn = turn, ToTurn = turn };

    private static Track Next(in Track was, float shown, Vector3 to, Quaternion toTurn, float reach)
    {
        var from = Vector3.Lerp(was.From, was.To, shown);
        if (Vector3.Distance(from, to) > reach) return Still(to, toTurn);
        return new Track { From = from, To = to, FromTurn = Quaternion.Slerp(was.FromTurn, was.ToTurn, shown), ToTurn = toTurn };
    }

    // Turns a unit direction a share of the way to another, round the shortest arc; a half turn goes round the
    // vertical, as a turn on the spot does.
    private static Vector3 Turn(Vector3 from, Vector3 to, float share)
    {
        float cos = Math.Clamp(Vector3.Dot(from, to), -1f, 1f);
        float angle = MathF.Acos(cos);
        if (angle < 1e-4f) return to;
        var axis = Vector3.Cross(from, to);
        axis = axis.LengthSquared() > 1e-12f ? Vector3.Normalize(axis) : Vector3.UnitY;
        return Vector3.Normalize(Vector3.Transform(from, Quaternion.CreateFromAxisAngle(axis, angle * share)));
    }
}
