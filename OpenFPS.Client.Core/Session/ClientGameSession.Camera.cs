using System.Numerics;
using OpenFPS.Client.Core.Input;
using OpenFPS.Client.Core.Platform;
using OpenFPS.Common;
using OpenFPS.Common.Networking;
using OpenFPS.Words;

namespace OpenFPS.Client.Core.Session;

/// <summary>
/// The audio camera (docs/OPEN_WORLD.md 7.1 to 7.3): = raises a listening point apart from the body, the movement
/// keys move it instead of the body, and every sound for the ears is placed at it. See <see cref="CameraController"/>
/// for the keys, <see cref="CameraRules"/> for where it may go and <see cref="CameraGuard"/> for what brings it home.
/// </summary>
public sealed partial class ClientGameSession
{
    private readonly CameraController _camera = new();

    /// <summary>The seconds between the camera's place being sent to the server, so a glide is a stream the
    /// server's limit holds.</summary>
    private const double CameraSendEvery = 0.1;

    /// <summary>How long after the last step the camera is said to have stopped, seconds.</summary>
    private const double CameraStopAfter = 0.2;

    private Vector2 _cameraLook;
    private Vector3 _cameraBodyAt;
    private int _cameraHealth;
    private double _cameraLastMove = double.NegativeInfinity, _cameraSentAt = double.NegativeInfinity, _cameraCueAt = double.NegativeInfinity;
    private bool _cameraMoving, _cameraBlocked, _cameraDirty, _cameraBeside;

    /// <summary>Whether the camera is up: what the sight, the tracker and the readouts are asked from.</summary>
    internal bool CameraUp => _camera.Up;

    /// <summary>Where the ears are for what is looked at, feet-high as the body's place is: the camera's, or the body's.</summary>
    private Vector3 ListenFeet => _camera.Up ? _camera.Position - new Vector3(0f, _state.EyeHeight, 0f) : _state.Position;
    private float ListenYaw => _camera.Up ? _camera.Yaw : _state.Yaw;
    private float ListenPitch => _camera.Up ? _camera.Pitch : _state.Pitch;

    /// <summary>The body's shelter reading taken at the camera, slewed as the body's is (<see cref="SlewShelter"/>).</summary>
    private float _cameraShelter;

    /// <summary>Hands the audio thread the camera as one immutable pose: place, facing and shelter swapped together.</summary>
    private void PublishCamera() => _audioSystem.SetCamera(_camera.Position, _camera.Yaw, _camera.Pitch, _cameraShelter);

    private void RegisterCameraBindings()
    {
        _bindings.Bind(InputContext.Gameplay, GameKey.Equal, ToggleCamera);
        _bindings.Bind(InputContext.Gameplay, GameKey.Minus, () => { if (_camera.Up) LowerCamera("Camera home."); });
        // Escape brings the camera home before it opens the menu: one key out of every state.
        _bindings.Bind(InputContext.Gameplay, GameKey.Escape, () =>
        {
            if (_camera.Up) LowerCamera("Camera home."); else ShowGameMenu();
        });
    }

    private void ToggleCamera()
    {
        if (_camera.Up) { LowerCamera("Camera home."); return; }
        if (!IsInGame || _state.IsRiding || _scope.Raised || _state.Health <= 0) { Say("The camera cannot go up now."); return; }
        var eye = _state.Position + new Vector3(0f, _state.EyeHeight, 0f);
        _camera.Raise(eye, _state.Yaw, _state.Pitch);
        _cameraBodyAt = _state.Position;
        _cameraHealth = _state.Health;
        _cameraBeside = false;
        _cameraMoving = false;
        _cameraBlocked = false;
        _cameraShelter = _state.ShelterFactor;
        _cameraDirty = true;
        _cameraSentAt = double.NegativeInfinity;
        PublishCamera();
        _sight.Reset();
        Say("Camera up.");
        TickBody(_world.GetSnapshot());
    }

    /// <summary>Brings the camera home, saying <paramref name="words"/> if given, and tells the server.</summary>
    private void LowerCamera(string? words)
    {
        if (!_camera.Up) return;
        _camera.Lower();
        _audioSystem.ClearCamera();
        _sight.Reset();
        _network.Send(new CameraPlace { Up = false });
        _cameraMoving = false;
        if (words != null) Say(words);
    }

    /// <summary>The soft tick from the body, heard from the camera: where the body is that it left.</summary>
    private void TickBody(WorldSnapshot snapshot)
    {
        if (!_camera.Up || _ownEntityId < 0) return;
        _audioSystem.Beacons.PingSelf(snapshot, _ownEntityId, _state.Position, _camera.Position);
    }

    /// <summary>
    /// What the camera does in one tick of the session: the keys move it, a turn turns it, anything touching the
    /// body brings it home, and its place is said once it has stopped. The body's own input was cleared before.
    /// </summary>
    private void UpdateCamera(WorldSnapshot snapshot, HashSet<GameKey> held, IReadOnlyCollection<GameKey> justPressed,
                              float dt, bool gameplayActive)
    {
        // Out of the world, dead or in a vehicle: home.
        if (_state.IsRiding || _scope.Raised) { LowerCamera("Camera home."); return; }

        // Touched: a hit, a shot, someone with hold of the body, a car coming at it.
        if (CameraGuard.Touched(_cameraHealth, _state.Health, _cameraBodyAt, _state.Position) is { } touched)
        {
            Ui.Play(UiCue.Hit);
            LowerCamera($"Camera home, {touched}.");
            return;
        }
        if (CameraGuard.CarComingAt(snapshot, _state.Position, _ownEntityId))
        {
            Ui.Play(UiCue.MenuEdge);
            LowerCamera("Camera home, a car is coming at you.");
            return;
        }
        _cameraHealth = _state.Health;

        bool alt = InputStateBuffer.HasAlt(held);
        if (gameplayActive && !alt)
        {
            // The turn keys, as the body's: J and L the yaw, K and O the pitch, the step in a tick's units.
            if (_cameraLook != Vector2.Zero)
            {
                float perTick = PhysicsConstants.RotationSpeed * MathF.Max(dt, 1e-4f);
                _camera.Turn(-_cameraLook.X * perTick, _cameraLook.Y * perTick);
                _cameraDirty = true;
            }

            var eye = _state.Position + new Vector3(0f, _state.EyeHeight, 0f);
            var wanted = _camera.Wanted(held, justPressed, _simTime, dt);
            if (wanted != Vector3.Zero)
            {
                var result = _camera.Step(SnapshotPhysicsView.Of(snapshot), _ownEntityId, eye, wanted);
                if (result.Moved) { _cameraLastMove = _simTime; _cameraMoving = true; _cameraDirty = true; }
                if (result.Blocked)
                {
                    _cameraBlocked = true;
                    _cameraLastMove = _simTime;
                    _cameraMoving = true;
                    if (_simTime - _cameraCueAt > 0.25) { Ui.Play(UiCue.MenuEdge); _cameraCueAt = _simTime; }
                }
            }
        }

        PublishCamera();

        // The server holds the place to the same rules; sent a few times a second, and once more when it stops.
        if (_cameraDirty && _simTime - _cameraSentAt >= CameraSendEvery)
        {
            _network.Send(new CameraPlace { Up = true, At = _camera.Position, Yaw = _camera.Yaw });
            _cameraSentAt = _simTime;
            _cameraDirty = false;
        }

        // Stopped: where it is, and the body's tick so the way back is heard.
        if (_cameraMoving && _simTime - _cameraLastMove >= CameraStopAfter)
        {
            _cameraMoving = false;
            string words = CameraWords(snapshot, _cameraBlocked);
            _cameraBlocked = false;
            Say(words);
            TickBody(snapshot);
        }

        // Someone coming up to the body is said from the camera, once, as they arrive.
        float near = CameraGuard.NearestPerson(snapshot, _state.Position, _ownEntityId);
        if (!_cameraBeside && near < CameraGuard.BesideMetres)
        {
            _cameraBeside = true;
            _speech.Speak("Someone beside you.", interrupt: false);
        }
        else if (_cameraBeside && near > CameraGuard.ClearMetres) _cameraBeside = false;
    }

    /// <summary>
    /// Where the camera is: how far from the body and the place it is in, and over an edge the ground below
    /// ("camera at 12 metres, inside the shoe store's window, ground 6 metres down").
    /// </summary>
    internal string CameraWords(WorldSnapshot snapshot, bool blocked)
    {
        var units = NavigationAids.Units;
        float away = Vector3.Distance(_camera.Position, _state.Position + new Vector3(0f, _state.EyeHeight, 0f));
        string text = away < 0.5f ? "camera at the body" : $"camera at {UnitWords.Distance(away, units)}";
        if (_audioSystem.CameraRegion is { Length: > 0 } place) text += $", {place}";
        text += GroundBelow(snapshot, _camera.Position, _state.EyeHeight, _ownEntityId, units);
        if (blocked) text += ", stopped";
        return text + ".";
    }

    /// <summary>", ground 6 metres down" or ", water below" when the floor under the camera is lower than a body may step.</summary>
    internal static string GroundBelow(WorldSnapshot snapshot, Vector3 camera, float eyeHeight, int ownId, UnitSystem units)
    {
        float feetY = camera.Y - eyeHeight;
        var spot = GroundAhead.At(snapshot, new Vector3(camera.X, feetY, camera.Z), camera.Y, ownId, footprint: false);
        if (!spot.Found) return ", ground far below";
        float drop = feetY - spot.Height;
        if (drop <= EdgeWarnings.WalkableDrop) return "";
        return spot.Water ? ", water below" : $", ground {UnitWords.Distance(drop, units)} down";
    }

    /// <summary>P from the camera: what is ahead of it, looking through glass, and how far.</summary>
    private void LookAheadFromCamera()
    {
        var snapshot = _world.GetSnapshot();
        Vector3 forward = _camera.Look;
        Vector3 eyePos = _camera.Position;
        Vector3 feet = ListenFeet;
        var units = NavigationAids.Units;
        ReadOnlySpan<Vector3> eye = stackalloc Vector3[] { eyePos };
        var seen = Sightline.Ahead(snapshot, eye, forward, Sightline.NarrationRange, feet.Y, eyePos.Y, _ownEntityId);
        string through = "";
        if (seen is { } first && OpenFPS.Materials.AcousticRegistry.IsGlass(first.Body.Material))
        {
            // A window is looked through, and said to be: what lies beyond it is the answer.
            var beyond = Sightline.Ahead(snapshot, eye, forward, Sightline.NarrationRange, feet.Y, eyePos.Y, _ownEntityId,
                                         throughGlass: true);
            through = "through the window: ";
            seen = beyond;
        }
        if (seen is { } s)
        {
            string material = s.Body.Material;
            string made = string.IsNullOrEmpty(material) || material is "Generic" or "None" ? "" : $", {material.ToLowerInvariant()}";
            Say($"{through}{s.Name}{made}, {UnitWords.Distance(s.Distance, units)} ahead.");
        }
        else
        {
            string place = _audioSystem.CameraRegion is { Length: > 0 } r ? $"{r}, " : "";
            Say($"{through}Nothing ahead. {place}facing {CardinalOf(_camera.Yaw)}.");
        }
    }

    /// <summary>The eight-point compass word for a yaw, as the body's readout says it.</summary>
    private static string CardinalOf(float yaw)
    {
        var forward = Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromYawPitchRoll(yaw, 0f, 0f));
        float angle = MathF.Atan2(forward.X, forward.Z) * (180f / MathF.PI);
        if (angle < 0) angle += 360f;
        return System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(CompassWords.Of(angle, 8));
    }
}
