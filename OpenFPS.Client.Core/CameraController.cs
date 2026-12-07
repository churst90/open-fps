using System.Numerics;
using OpenFPS.Client.Core.Platform;
using OpenFPS.Common;
using OpenFPS.Physics;

namespace OpenFPS.Client.Core;

/// <summary>
/// The audio camera's own state and movement (docs/OPEN_WORLD.md 7.1): a listening point apart from the
/// body, which the session raises with =, moves with the movement keys, turns with the turn keys and brings
/// home with =, - or Escape. It holds no world: each step is asked of <see cref="CameraRules"/> over the
/// physics world it is handed, the same rules the server holds the place to. A tap moves it
/// <see cref="CameraRules.TapMetres"/>; a key held past <see cref="HoldBeforeGlide"/> glides.
/// </summary>
public sealed class CameraController
{
    /// <summary>How long a movement key must be down before a tap becomes a glide, seconds.</summary>
    public const double HoldBeforeGlide = 0.35;

    /// <summary>A glide's speed, metres a second: a brisk walk, so the world goes by at the pace it is learned at.</summary>
    public const float GlideMetresPerSecond = 4f;

    /// <summary>A turn of the pitch stops short of straight up or down.</summary>
    public const float MaxPitch = 1.5f;

    private readonly Dictionary<GameKey, double> _downAt = new();

    public bool Up { get; private set; }
    public Vector3 Position { get; private set; }
    public float Yaw { get; set; }
    public float Pitch { get; set; }

    /// <summary>What the last <see cref="Step"/> did.</summary>
    public readonly record struct Result(bool Moved, bool Blocked);

    /// <summary>Raises the camera at the body's eyes, facing where the body does.</summary>
    public void Raise(Vector3 eye, float yaw, float pitch)
    {
        Up = true;
        Position = eye;
        Yaw = yaw;
        Pitch = pitch;
        _downAt.Clear();
    }

    /// <summary>Brings it home: nothing is held up, and the keys start afresh.</summary>
    public void Lower()
    {
        Up = false;
        _downAt.Clear();
    }

    /// <summary>The horizontal way the camera faces, as the body's forward is (yaw only).</summary>
    public Vector3 Forward => Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromYawPitchRoll(Yaw, 0f, 0f));

    /// <summary>The way it looks, pitch included.</summary>
    public Vector3 Look => Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromYawPitchRoll(Yaw, Pitch, 0f));

    private static readonly (GameKey Key, float Right, float Ahead, float Rise)[] Axes =
    {
        (GameKey.W, 0f, 1f, 0f), (GameKey.Up, 0f, 1f, 0f),
        (GameKey.S, 0f, -1f, 0f), (GameKey.Down, 0f, -1f, 0f),
        (GameKey.A, -1f, 0f, 0f), (GameKey.Left, -1f, 0f, 0f),
        (GameKey.D, 1f, 0f, 0f), (GameKey.Right, 1f, 0f, 0f),
        (GameKey.PageUp, 0f, 0f, 1f), (GameKey.PageDown, 0f, 0f, -1f),
    };

    /// <summary>
    /// What the keys ask of the camera this tick, in metres, in the world: a press this tick is a tap (a
    /// press between two ticks counts, as the body's does), and a key held past <see cref="HoldBeforeGlide"/>
    /// glides at <see cref="GlideMetresPerSecond"/>. W and the up arrow are the same key held together, as on
    /// foot.
    /// </summary>
    public Vector3 Wanted(IReadOnlySet<GameKey> held, IReadOnlyCollection<GameKey> justPressed, double now, float dt)
    {
        float right = 0f, ahead = 0f, rise = 0f;
        // Each of the three pairs counts once however many of its keys are down.
        bool tapAhead = false, tapBack = false, tapLeft = false, tapRight = false, tapUp = false, tapDown = false;
        bool glideAhead = false, glideBack = false, glideLeft = false, glideRight = false, glideUp = false, glideDown = false;
        foreach (var (key, r, a, v) in Axes)
        {
            if (!held.Contains(key)) { _downAt.Remove(key); continue; }
            bool tap = false, glide = false;
            if (justPressed.Contains(key)) { _downAt[key] = now; tap = true; }
            else if (now - _downAt.GetValueOrDefault(key, now) >= HoldBeforeGlide) glide = true;
            if (a > 0f) { tapAhead |= tap; glideAhead |= glide; }
            else if (a < 0f) { tapBack |= tap; glideBack |= glide; }
            else if (r < 0f) { tapLeft |= tap; glideLeft |= glide; }
            else if (r > 0f) { tapRight |= tap; glideRight |= glide; }
            else if (v > 0f) { tapUp |= tap; glideUp |= glide; }
            else { tapDown |= tap; glideDown |= glide; }
        }
        // A key that went down and up between ticks was never held: it is in justPressed alone.
        foreach (var key in justPressed)
        {
            if (held.Contains(key)) continue;
            foreach (var (k, r, a, v) in Axes)
            {
                if (k != key) continue;
                if (a > 0f) tapAhead = true; else if (a < 0f) tapBack = true;
                else if (r < 0f) tapLeft = true; else if (r > 0f) tapRight = true;
                else if (v > 0f) tapUp = true; else tapDown = true;
            }
        }
        float glideStep = GlideMetresPerSecond * dt;
        float Along(bool tap, bool glideKey) => (tap ? CameraRules.TapMetres : 0f) + (glideKey ? glideStep : 0f);
        ahead = Along(tapAhead, glideAhead) - Along(tapBack, glideBack);
        right = Along(tapRight, glideRight) - Along(tapLeft, glideLeft);
        rise = Along(tapUp, glideUp) - Along(tapDown, glideDown);
        var plan = Vector3.Transform(new Vector3(right, 0f, ahead), Quaternion.CreateFromYawPitchRoll(Yaw, 0f, 0f));
        return plan + new Vector3(0f, rise, 0f);
    }

    /// <summary>
    /// Moves the camera by what the keys asked: <see cref="CameraRules.Move"/> stops it at a solid, a closed
    /// door, a fence or glass, holds it within 30 m of the body's <paramref name="eye"/> and keeps it where the
    /// eyes can see. Blocked is said when it was asked to move and could not.
    /// </summary>
    public Result Step(IPhysicsWorld world, int bodyId, Vector3 eye, Vector3 wanted)
    {
        if (!Up || wanted.LengthSquared() < 1e-8f) return default;
        var from = Position;
        var to = CameraRules.Move(world, bodyId, eye, from, wanted);
        Position = to;
        float got = Vector3.Distance(to, from), asked = wanted.Length();
        // Asked to go and given under half of it: it met something, or the reach.
        return new Result(got > 1e-3f, got < asked * 0.5f);
    }

    /// <summary>Turns the camera by <paramref name="yawRadians"/> and <paramref name="pitchRadians"/> (the body's signs).</summary>
    public void Turn(float yawRadians, float pitchRadians)
    {
        Yaw += yawRadians;
        Pitch = Math.Clamp(Pitch + pitchRadians, -MaxPitch, MaxPitch);
    }
}
