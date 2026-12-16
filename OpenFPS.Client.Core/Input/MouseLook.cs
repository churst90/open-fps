using System.Numerics;
using OpenFPS.Common;

namespace OpenFPS.Client.Core.Input;

/// <summary>
/// The mouse look settings in force for this run, written by the settings windows (see
/// <see cref="ClientSettings"/>). Static for the same reason as <see cref="Pictures"/> and
/// <see cref="NavigationAids"/>: a shell's UI thread changes a setting and the game loop reads it.
/// </summary>
public static class MouseLookSettings
{
    /// <summary>Degrees the player turns per mouse count, 0.07 (about shooters' 0.05 to 0.1).</summary>
    public const float DefaultSensitivity = 0.07f;

    /// <summary>The bounds a setting or a hand-edited file is held to, degrees per count.</summary>
    public const float MinSensitivity = 0.01f, MaxSensitivity = 0.5f;

    private static volatile float _sensitivity = DefaultSensitivity;
    private static volatile bool _invertY;

    /// <summary>Degrees per mouse count, between <see cref="MinSensitivity"/> and <see cref="MaxSensitivity"/>.</summary>
    public static float Sensitivity
    {
        get => _sensitivity;
        set => _sensitivity = float.IsFinite(value) ? Math.Clamp(value, MinSensitivity, MaxSensitivity) : DefaultSensitivity;
    }

    /// <summary>Whether moving the mouse down looks up (invert mouse up and down), off by default.</summary>
    public static bool InvertY
    {
        get => _invertY;
        set => _invertY = value;
    }
}

/// <summary>
/// The mouse's share of the look and its capture state, shared between a shell's UI thread and the game
/// loop. A shell feeds relative counts and button presses; the session takes them once per tick and adds
/// the counts to <c>GatherLook</c>. Nothing happens until a left click in the game window while the pictures
/// are on and running captures it, and a release is never undone without a new click.
/// </summary>
public sealed class MouseLook
{
    /// <summary>One tick's mouse: the summed raw counts since the last take, the button edges, and whether the
    /// left button is still held.</summary>
    public readonly record struct Sample(Vector2 Motion, bool LeftPressed, bool LeftHeld, bool RightPressed);

    private readonly object _lock = new();
    private bool _captured, _picturesRunning;
    private int _motionX, _motionY;
    private bool _leftPressed, _leftHeld, _rightPressed, _swallowLeftUp;

    /// <summary>Raised once for each change of capture, with whether it is now captured.</summary>
    public event Action<bool>? Changed;

    /// <summary>The shell's pointer grab and hide; false when it cannot capture.</summary>
    public Func<bool>? CapturePointer { get; set; }

    /// <summary>The shell's ungrab and cursor restore; called on every release.</summary>
    public Action? ReleasePointer { get; set; }

    public bool Captured
    {
        get { lock (_lock) return _captured; }
    }

    /// <summary>Whether the shell is actually drawing the pictures (its renderer has started and is not stopped).</summary>
    public bool PicturesRunning
    {
        get { lock (_lock) return _picturesRunning; }
        set
        {
            lock (_lock) _picturesRunning = value;
            if (!value) ReleaseIfInactive();
        }
    }

    /// <summary>Whether a left click may capture: the pictures are on, have not failed, and are being drawn.</summary>
    public bool CanCapture
    {
        get { lock (_lock) return ActiveLocked; }
    }

    private bool ActiveLocked => Pictures.On && Pictures.Failed == null && _picturesRunning;

    /// <summary>Drops capture when the pictures stop being on and drawn, without a click.</summary>
    public void ReleaseIfInactive()
    {
        bool release;
        lock (_lock) release = _captured && !ActiveLocked;
        if (release) Release();
    }

    /// <summary>
    /// The left button went down. Not captured and pictures drawn: captures, swallowing this click so it is
    /// not also a shot. Already captured: a press, held until <see cref="LeftUp"/>. Returns whether it captured.
    /// </summary>
    public bool LeftDown()
    {
        Action<bool>? changed;
        lock (_lock)
        {
            if (!ActiveLocked) return false;
            if (_captured)
            {
                _leftPressed = true;
                _leftHeld = true;
                return false;
            }
        }
        if (CapturePointer != null && !CapturePointer()) return false;
        lock (_lock)
        {
            if (_captured || !ActiveLocked) return false;
            _captured = true;
            _motionX = _motionY = 0;
            _leftPressed = _leftHeld = _rightPressed = false;
            _swallowLeftUp = true;
            changed = Changed;
        }
        changed?.Invoke(true);
        return true;
    }

    /// <summary>The left button came up: the capture click's release is swallowed; otherwise the press ends.</summary>
    public void LeftUp()
    {
        lock (_lock)
        {
            if (!_captured) return;
            if (_swallowLeftUp) { _swallowLeftUp = false; return; }
            _leftHeld = false;
        }
    }

    /// <summary>The right button went down: while captured it asks for the scope's own key.</summary>
    public void RightDown()
    {
        lock (_lock)
        {
            if (_captured) _rightPressed = true;
        }
    }

    /// <summary>Adds raw relative counts (positive right and down). Ignored unless captured.</summary>
    public void AddMotion(int dx, int dy)
    {
        if (dx == 0 && dy == 0) return;
        lock (_lock)
        {
            if (!_captured) return;
            _motionX += dx;
            _motionY += dy;
        }
    }

    /// <summary>Takes the summed motion and the button edges since the last call, leaving the held button as it is.</summary>
    public Sample Take()
    {
        lock (_lock)
        {
            var sample = new Sample(new Vector2(_motionX, _motionY), _leftPressed, _leftHeld, _rightPressed);
            _motionX = _motionY = 0;
            _leftPressed = false;
            _rightPressed = false;
            return sample;
        }
    }

    /// <summary>Lets go: drops pending motion and presses, restores the shell's pointer and says once.</summary>
    public void Release()
    {
        Action<bool>? changed;
        lock (_lock)
        {
            if (!_captured) return;
            _captured = false;
            _motionX = _motionY = 0;
            _leftPressed = _leftHeld = _rightPressed = _swallowLeftUp = false;
            changed = Changed;
        }
        ReleasePointer?.Invoke();
        changed?.Invoke(false);
    }

    /// <summary>
    /// Counts to the tick's LookDelta exactly as <c>GatherLook</c> converts its degrees: a positive X turns
    /// left and a positive Y looks down, so a mouse right turns right (negative X) and a mouse down looks
    /// down (positive Y) unless inverted. A scope divides both by its power as its fine keys are divided.
    /// </summary>
    public static Vector2 ToLookDelta(Vector2 counts, float magnification, float dt)
        => ToLookDelta(counts, magnification, dt, MouseLookSettings.Sensitivity, MouseLookSettings.InvertY);

    internal static Vector2 ToLookDelta(Vector2 counts, float magnification, float dt, float sensitivity, bool invertY)
    {
        float perTick = PhysicsConstants.RotationSpeed * MathF.Max(dt, 1e-4f);
        float radiansPerDegree = MathF.PI / 180f;
        float degreesPerCount = sensitivity / MathF.Max(1f, magnification);
        float x = -counts.X * degreesPerCount * radiansPerDegree / perTick;
        float y = (invertY ? -counts.Y : counts.Y) * degreesPerCount * radiansPerDegree / perTick;
        return new Vector2(x, y);
    }
}
