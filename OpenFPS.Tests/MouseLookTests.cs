using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Input;
using OpenFPS.Client.Core.Platform;
using OpenFPS.Client.Core.Session;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Materials;

namespace OpenFPS.Tests;

/// <summary>
/// Mouse look with the pictures on: counts to the server's turn for several sensitivities and inversion,
/// motion summed once over several ticks, riding ignored, the scope's power dividing it, the camera taking
/// it, the capture state's start and every release, and the buttons doing Enter's and the scope's work.
/// </summary>
[Collection(nameof(PicturesSwitch))]
public class MouseLookTests : IDisposable
{
    private const float Dt = PhysicsConstants.FixedDeltaTime;

    private readonly bool _wasOn, _wasInvert;
    private readonly string? _wasFailed;
    private readonly float _wasSensitivity;

    public MouseLookTests()
    {
        _wasOn = Pictures.On;
        _wasFailed = Pictures.Failed;
        _wasSensitivity = MouseLookSettings.Sensitivity;
        _wasInvert = MouseLookSettings.InvertY;
        Pictures.On = false;
        Pictures.Failed = null;
        MouseLookSettings.Sensitivity = MouseLookSettings.DefaultSensitivity;
        MouseLookSettings.InvertY = false;
    }

    public void Dispose()
    {
        Pictures.On = _wasOn;
        Pictures.Failed = _wasFailed;
        MouseLookSettings.Sensitivity = _wasSensitivity;
        MouseLookSettings.InvertY = _wasInvert;
    }

    // ── The conversion ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void CountsTurnTheAngleTheServerTurnsForSeveralSensitivitiesAndInversion()
    {
        Vector2 counts = new(120f, -40f);
        foreach (float sensitivity in new[] { 0.02f, 0.07f, 0.12f })
        {
            Vector2 normal = MouseLook.ToLookDelta(counts, magnification: 1f, Dt, sensitivity, invertY: false);
            Vector2 inverted = MouseLook.ToLookDelta(counts, magnification: 1f, Dt, sensitivity, invertY: true);

            // The server turns by LookDelta * RotationSpeed * dt (ClientPhysicsSystem / MovementSystem).
            float yawNormal = -normal.X * PhysicsConstants.RotationSpeed * Dt * (180f / MathF.PI);
            float pitchNormal = normal.Y * PhysicsConstants.RotationSpeed * Dt * (180f / MathF.PI);
            float yawInverted = -inverted.X * PhysicsConstants.RotationSpeed * Dt * (180f / MathF.PI);
            float pitchInverted = inverted.Y * PhysicsConstants.RotationSpeed * Dt * (180f / MathF.PI);

            // Mouse right turns right; mouse down (negative count here) looks up.
            Assert.Equal(counts.X * sensitivity, yawNormal, 3);
            Assert.Equal(counts.Y * sensitivity, pitchNormal, 3);
            Assert.Equal(yawNormal, yawInverted, 3);
            Assert.Equal(-pitchNormal, pitchInverted, 3);
        }
    }

    [Fact]
    public void MotionBetweenTicksIsSummedOnceAndNeverDoubled()
    {
        var mouse = new MouseLook();
        EnablePictures(mouse);
        Assert.True(mouse.LeftDown());
        Assert.True(mouse.Captured);

        mouse.AddMotion(3, 4);
        mouse.AddMotion(5, -2);
        var first = mouse.Take();
        Assert.Equal(new Vector2(8f, 2f), first.Motion);
        Assert.False(first.LeftPressed);
        Assert.False(first.RightPressed);

        var second = mouse.Take();
        Assert.Equal(Vector2.Zero, second.Motion);
    }

    [Fact]
    public void TheSessionAddsTheSummedCountsToItsTickLook()
    {
        var (session, sent, speech, shell) = NewClient();
        Spawn(session);
        Capture(session);
        sent.Clear();

        // Two motions before one tick are one turn; a third before the next is exactly its own.
        session.MouseLook.AddMotion(10, -4);
        session.MouseLook.AddMotion(5, 3);
        session.SimStep(Dt);
        var first = Assert.Single(sent.OfType<ClientInputUpdate>());
        Assert.Equal(15f * MouseLookSettings.Sensitivity, YawDegrees(first), 3);
        Assert.Equal(-1f * MouseLookSettings.Sensitivity, PitchDegrees(first), 3);

        sent.Clear();
        session.MouseLook.AddMotion(-5, 10);
        session.SimStep(Dt);
        var second = Assert.Single(sent.OfType<ClientInputUpdate>());
        Assert.Equal(-5f * MouseLookSettings.Sensitivity, YawDegrees(second), 3);
        Assert.Equal(10f * MouseLookSettings.Sensitivity, PitchDegrees(second), 3);

        // A tick with no new motion has no look at all: nothing was kept to repeat.
        sent.Clear();
        session.SimStep(Dt);
        Assert.DoesNotContain(sent.OfType<ClientInputUpdate>(), i => i.LookDelta != Vector2.Zero);

        // The setting is live: sensitivity and inversion change the same counts' turn.
        MouseLookSettings.Sensitivity = 0.12f;
        MouseLookSettings.InvertY = true;
        sent.Clear();
        session.MouseLook.AddMotion(0, 10);
        session.SimStep(Dt);
        var third = Assert.Single(sent.OfType<ClientInputUpdate>());
        Assert.Equal(-10f * 0.12f, PitchDegrees(third), 3);
        Assert.Equal(0f, YawDegrees(third), 3);
    }

    [Fact]
    public void RidingIgnoresTheMouseAsItIgnoresTheTurnKeys()
    {
        var (session, sent, _, _) = NewClient();
        Spawn(session);
        session.PlayerState.RidingEntityId = 9;
        Capture(session);
        sent.Clear();

        session.MouseLook.AddMotion(80, 30);
        for (int i = 0; i < 10; i++) session.SimStep(Dt);
        Assert.DoesNotContain(sent.OfType<ClientInputUpdate>(), i => i.LookDelta != Vector2.Zero);

        // Leave the seat: the motion consumed in it is gone, not waiting to turn the body.
        session.PlayerState.RidingEntityId = -1;
        sent.Clear();
        for (int i = 0; i < 10; i++) session.SimStep(Dt);
        Assert.DoesNotContain(sent.OfType<ClientInputUpdate>(), i => i.LookDelta != Vector2.Zero);
    }

    [Fact]
    public void TheScopeDividesMouseLookByItsPowerAsItsFineKeysAre()
    {
        var (session, sent, _, _) = NewClient();
        Spawn(session, heldWeaponId: "m700", heldScopeId: "scope_4_12");
        session.Press(GameKey.NumpadMultiply);
        Assert.True(session.Scope.Raised);
        Assert.Equal(4f, session.Scope.Magnification);
        Capture(session);

        float at4 = LookDegrees(session, sent, new Vector2(120f, 0f));
        Assert.Equal(120f * MouseLookSettings.Sensitivity / 4f, at4, 3);

        session.Press(GameKey.NumpadAdd);
        session.Press(GameKey.NumpadAdd);
        Assert.Equal(12f, session.Scope.Magnification);
        float at12 = LookDegrees(session, sent, new Vector2(120f, 0f));
        Assert.Equal(120f * MouseLookSettings.Sensitivity / 12f, at12, 3);
        Assert.Equal(at4 / 3f, at12, 4);
    }

    [Fact]
    public void TheCameraTakesMouseLookWhenItIsRaised()
    {
        var (session, sent, _, _) = NewClient();
        Spawn(session);
        session.MouseLook.PicturesRunning = true;
        Pictures.On = true;
        session.Press(GameKey.Equal);
        Assert.True(session.CameraUp);
        sent.Clear();
        session.MouseLook.LeftDown();
        Assert.True(session.MouseLook.Captured);
        session.MouseLook.LeftUp();
        session.MouseLook.AddMotion(100, 0);
        session.SimStep(Dt);
        var place = Assert.Single(sent.OfType<CameraPlace>(), p => p.Up);
        Assert.Equal(100f * MouseLookSettings.Sensitivity * (MathF.PI / 180f), place.Yaw, 4);
        // The body gets none of it while the camera has it.
        Assert.DoesNotContain(sent.OfType<ClientInputUpdate>(), i => i.LookDelta != Vector2.Zero);
    }

    // ── The capture state ────────────────────────────────────────────────────────────────────

    [Fact]
    public void OnlyRunningPicturesAllowCaptureAndTheClickDoesNotFire()
    {
        var (session, sent, speech, shell) = NewClient();
        Spawn(session, heldWeaponId: "akm");
        sent.Clear();

        // Pictures off, failed, or on but not drawn: nothing captures and nothing fires.
        Pictures.On = false;
        session.MouseLook.PicturesRunning = true;
        Assert.False(session.MouseLook.LeftDown());
        Pictures.On = true;
        Pictures.Failed = "no driver";
        Assert.False(session.MouseLook.LeftDown());
        Pictures.Failed = null;
        session.MouseLook.PicturesRunning = false;
        Assert.False(session.MouseLook.LeftDown());
        Assert.False(session.MouseLook.Captured);
        session.MouseLook.AddMotion(50, 0);
        session.SimStep(Dt);
        Assert.DoesNotContain(sent, m => m is TextCommand { Command: "fire" });

        // Pictures on and running: the first left click captures without also firing.
        session.MouseLook.PicturesRunning = true;
        Assert.True(session.MouseLook.LeftDown());
        Assert.True(session.MouseLook.Captured);
        session.MouseLook.LeftUp();
        Assert.Contains("Mouse look on. Escape releases.", speech.Said);
        session.SimStep(Dt);
        Assert.DoesNotContain(sent, m => m is TextCommand { Command: "fire" });
        Assert.Single(speech.Said, s => s == "Mouse look on. Escape releases.");

        // While captured, the next left press fires like Enter.
        Assert.False(session.MouseLook.LeftDown());
        session.SimStep(Dt);
        Assert.Contains(sent, m => m is TextCommand { Command: "fire" });
    }

    [Fact]
    public void EveryReleaseReasonReleasesOnceAndMotionAfterNeedsANewClick()
    {
        // Escape.
        var (session, _, speech, shell) = NewClient();
        Spawn(session);
        Capture(session);
        speech.Said.Clear();
        session.Input.SetKey(GameKey.Escape, true);
        session.SimStep(Dt);
        Assert.False(session.MouseLook.Captured);
        Assert.Equal(1, speech.Said.Count(s => s == "Mouse look off."));
        session.SimStep(Dt);
        Assert.Equal(1, speech.Said.Count(s => s == "Mouse look off."));
        AssertNoMotionAfterRelease(session);

        // Window lost focus or a modal dialog opened: the shell says input is not live.
        (session, _, speech, shell) = NewClient();
        Spawn(session);
        Capture(session);
        speech.Said.Clear();
        shell.IsGameInputActive = false;
        session.SimStep(Dt);
        Assert.False(session.MouseLook.Captured);
        Assert.Equal(1, speech.Said.Count(s => s == "Mouse look off."));

        // A list opened in game.
        (session, _, speech, shell) = NewClient();
        Spawn(session);
        Capture(session);
        speech.Said.Clear();
        session.Menus.Show(new ListMenu("Nearby", new[] { new MenuItem("One") }));
        session.SimStep(Dt);
        Assert.False(session.MouseLook.Captured);
        Assert.Equal(1, speech.Said.Count(s => s == "Mouse look off."));

        // The command console (slash).
        (session, _, speech, shell) = NewClient();
        Spawn(session);
        Capture(session);
        speech.Said.Clear();
        session.Press(GameKey.Slash);
        Assert.False(session.MouseLook.Captured);
        Assert.Equal(1, speech.Said.Count(s => s == "Mouse look off."));
        Assert.Equal(1, shell.ConsoleOpened);

        // Settings (F2).
        (session, _, speech, shell) = NewClient();
        Spawn(session);
        Capture(session);
        speech.Said.Clear();
        session.Press(GameKey.F2);
        Assert.False(session.MouseLook.Captured);
        Assert.Equal(1, speech.Said.Count(s => s == "Mouse look off."));
        Assert.Equal(1, shell.SettingsShown);

        // Pictures turned off, and the renderer stopping.
        (session, _, speech, shell) = NewClient();
        Spawn(session);
        Capture(session);
        speech.Said.Clear();
        Pictures.On = false;
        session.SimStep(Dt);
        Assert.False(session.MouseLook.Captured);
        Assert.Equal(1, speech.Said.Count(s => s == "Mouse look off."));
        Pictures.On = true;
        session.MouseLook.PicturesRunning = true;
        Assert.True(session.MouseLook.LeftDown());
        session.MouseLook.LeftUp();
        speech.Said.Clear();
        session.MouseLook.PicturesRunning = false;
        Assert.False(session.MouseLook.Captured);
        Assert.Equal(1, speech.Said.Count(s => s == "Mouse look off."));

        // Leaving the game: the world is left even if the menu click already released once.
        (session, _, speech, shell) = NewClient();
        Spawn(session);
        Capture(session);
        session.Input.SetKey(GameKey.Escape, true);
        session.SimStep(Dt);
        Assert.NotNull(shell.Menu);
        Assert.True(session.MouseLook.LeftDown());
        session.MouseLook.LeftUp();
        speech.Said.Clear();
        shell.Menu!(GameMenuChoice.MainMenu);
        session.Tick();
        Assert.False(session.IsInGame);
        Assert.False(session.MouseLook.Captured);
        Assert.Equal(1, speech.Said.Count(s => s == "Mouse look off."));
    }

    [Fact]
    public void RightButtonRaisesAndLowersTheScopeAndCaptureDoesNeither()
    {
        var (session, sent, speech, _) = NewClient();
        Spawn(session, heldWeaponId: "m700", heldScopeId: "scope_4_12");
        Capture(session);
        Assert.False(session.Scope.Raised);

        session.MouseLook.RightDown();
        session.SimStep(Dt);
        Assert.True(session.Scope.Raised);
        Assert.Contains(speech.Said, s => s.StartsWith("Scope up", StringComparison.Ordinal));

        session.MouseLook.RightDown();
        session.SimStep(Dt);
        Assert.False(session.Scope.Raised);
        Assert.Contains("Scope down.", speech.Said);
    }

    [Fact]
    public void TheLeftButtonFiresWithAGunInteractsWithEmptyHandsAndCeasesOnRelease()
    {
        // Automatic gun: press fires once, holding does not repeat, releasing sends cease.
        var (session, sent, _, _) = NewClient();
        Spawn(session, heldWeaponId: "akm");
        Capture(session);
        sent.Clear();
        session.SimStep(Dt);
        Assert.DoesNotContain(sent, m => m is TextCommand { Command: "fire" });

        Assert.False(session.MouseLook.LeftDown());
        session.SimStep(Dt);
        Assert.Contains(sent, m => m is TextCommand { Command: "fire" });
        int fires = sent.Count(m => m is TextCommand { Command: "fire" });
        Assert.Equal(1, fires);
        session.SimStep(Dt);
        Assert.Equal(fires, sent.Count(m => m is TextCommand { Command: "fire" }));
        Assert.DoesNotContain(sent, m => m is TextCommand { Command: "cease" });

        session.MouseLook.LeftUp();
        session.SimStep(Dt);
        Assert.Contains(sent, m => m is TextCommand { Command: "cease" });

        // Empty hands: Enter interacts, and so does the left button.
        var (empty, sentEmpty, speech, _) = NewClient();
        Spawn(empty, heldWeaponId: "");
        Capture(empty);
        sentEmpty.Clear();
        empty.MouseLook.LeftDown();
        empty.SimStep(Dt);
        Assert.DoesNotContain(sentEmpty, m => m is TextCommand { Command: "fire" });
        Assert.Contains("Nothing within reach.", speech.Said);
    }

    // ── Settings ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void MouseLookSettingsAreSavedAppliedAndHeldToTheirRange()
    {
        string dir = Path.Combine(Path.GetTempPath(), "openfps-mouse-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "client.json");
        try
        {
            var fresh = new ClientSettings();
            Assert.Equal(MouseLookSettings.DefaultSensitivity, fresh.MouseLookSensitivity);
            Assert.False(fresh.InvertMouseY);

            MouseLookSettings.Sensitivity = 0.15f;
            MouseLookSettings.InvertY = true;
            new ClientSettings().Save(path);
            var loaded = ClientSettings.Load(path);
            Assert.Equal(0.15f, loaded.MouseLookSensitivity, 4);
            Assert.True(loaded.InvertMouseY);

            MouseLookSettings.Sensitivity = MouseLookSettings.DefaultSensitivity;
            MouseLookSettings.InvertY = false;
            loaded.ApplyNavigationAids();
            Assert.Equal(0.15f, MouseLookSettings.Sensitivity, 4);
            Assert.True(MouseLookSettings.InvertY);

            // A hand-edited number is held to the range it can be set in.
            loaded.MouseLookSensitivity = 99f;
            loaded.ApplyNavigationAids();
            Assert.Equal(MouseLookSettings.MaxSensitivity, MouseLookSettings.Sensitivity);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    // ── Harness ──────────────────────────────────────────────────────────────────────────────

    private static void EnablePictures(MouseLook mouse, bool paint = true)
    {
        Pictures.On = true;
        Pictures.Failed = null;
        mouse.PicturesRunning = true;
    }

    private static void Capture(ClientGameSession session) => Capture(session.MouseLook);

    private static void Capture(MouseLook mouse)
    {
        EnablePictures(mouse);
        Assert.True(mouse.LeftDown());
        Assert.True(mouse.Captured);
        mouse.LeftUp();   // the click's release is swallowed
    }

    private static void AssertNoMotionAfterRelease(ClientGameSession session)
    {
        session.MouseLook.AddMotion(40, 20);
        var sample = session.MouseLook.Take();
        Assert.Equal(Vector2.Zero, sample.Motion);
        Assert.False(sample.LeftPressed);
        Assert.False(session.MouseLook.Captured);
        Assert.True(session.MouseLook.LeftDown());   // only a new click captures again
        Assert.True(session.MouseLook.Captured);
    }

    private static float LookDegrees(ClientGameSession session, List<IMessage> sent, Vector2 counts)
    {
        sent.Clear();
        session.MouseLook.AddMotion((int)counts.X, (int)counts.Y);
        session.SimStep(Dt);
        var input = Assert.Single(sent.OfType<ClientInputUpdate>());
        return YawDegrees(input);
    }

    private static float YawDegrees(ClientInputUpdate input)
        => -input.LookDelta.X * PhysicsConstants.RotationSpeed * input.DeltaTime * (180f / MathF.PI);

    private static float PitchDegrees(ClientInputUpdate input)
        => input.LookDelta.Y * PhysicsConstants.RotationSpeed * input.DeltaTime * (180f / MathF.PI);

    private static void Spawn(ClientGameSession session, string heldWeaponId = "", string heldScopeId = "")
    {
        session.HandleMessage(new PlayerSpawned
        {
            EntityId = 1,
            SpawnTransform = new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity },
        });
        session.HandleMessage(new StatsUpdate
        {
            Health = 100, MaxHealth = 100, HeldWeaponId = heldWeaponId, HeldRounds = heldWeaponId.Length > 0 ? 30 : -1,
            HeldScopeId = heldScopeId,
        });
    }

    private static (ClientGameSession, List<IMessage>, Speech, Shell) NewClient()
    {
        AcousticRegistry.Initialize();
        var network = new ClientNetworkService();
        var sent = new List<IMessage>();
        network.Sending = sent.Add;
        var speech = new Speech();
        var shell = new Shell();
        var session = new ClientGameSession(network, speech, shell, new AudioEngineFacade(),
            microphone: new NullMicrophoneCapture("none"), enableAudio: false);
        return (session, sent, speech, shell);
    }

    private sealed class Speech : ISpeechOutput
    {
        public readonly List<string> Said = new();
        public string BackendName => "test";
        public bool Initialize() => true;
        public void Speak(string text, bool interrupt = true) => Said.Add(text);
        public void Interrupt() { }
        public void Dispose() { }
    }

    private sealed class Shell : IClientShell
    {
        public bool IsGameInputActive { get; set; } = true;
        public bool? NumLockOn => true;
        public Action<GameMenuChoice>? Menu;
        public int ConsoleOpened, SettingsShown;
        public event Action<string>? CommandEntered { add { } remove { } }
        public void ShowLoading(string status, bool speak = true) { }
        public void UpdateLoadingStatus(string text, int percent) { }
        public void EnterGame() { }
        public void OpenCommandConsole() => ConsoleOpened++;
        public void ShowGameMenu(Action<GameMenuChoice> chosen) => Menu = chosen;
        public void ShowSettings() => SettingsShown++;
        public void ReturnToMenu() { }
        public void Quit() { }
    }
}
