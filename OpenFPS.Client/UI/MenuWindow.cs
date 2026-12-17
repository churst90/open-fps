using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Input;
using OpenFPS.Client.Services;
using OpenFPS.Common;

namespace OpenFPS.Client.UI;

/// <summary>
/// The main menu and its windows (Connect, Saved Servers, Settings), over the same
/// <see cref="ClientSettings"/> file the Linux head uses. Native controls with accessible names, so
/// NVDA announces each; the game adds the interface cues, and speaks names only with no screen reader
/// running, since each would cut the other off.
/// </summary>
public sealed class MenuWindow : Form
{
    protected override void OnPaintBackground(PaintEventArgs e) => Scene.Paint(e.Graphics, ClientRectangle);

    private readonly NvdaSpeechOutput _speech;
    private readonly ClientSettings _settings;
    private readonly MenuServices _services;

    // The connect form stays up until the server has answered: closed on submit, the menu's focus
    // announcement cut off the spoken rejection of a wrong password.
    private Form? _loginForm;
    private TextBox? _loginStatus;
    private TextBox? _loginUser;
    private PendingLogin? _pending;
    private bool _loginRegister;
    /// <summary>The server's shortest password (AuthService.MinPasswordLength).</summary>
    private const int MinPassword = 8;

    private sealed record PendingLogin(string Address, string User, string Pass, bool Remember);

    // The last connect attempt, whether or not it came from the login form, so a refusal that needs a
    // new password can open the Change Password dialog for it.
    private string _attemptAddress = "", _attemptUser = "", _attemptPass = "", _attemptServerName = "";

    private Form? _changeForm;
    private TextBox? _changeStatus;
    private bool _changeBusy;
    private string _changeAddress = "", _changeUser = "", _changeNewPassword = "";

    public MenuWindow(NvdaSpeechOutput speech, ClientSettings settings, MenuServices services)
    {
        _speech = speech;
        _settings = settings;
        _services = services;

        Text = "OpenFPS";
        ClientSize = new Size(420, 320);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        ResizeRedraw = true;

        var layout = Column();
        layout.Controls.Add(new Label { Text = "OpenFPS — Main Menu", AutoSize = true });
        layout.Controls.Add(MenuButton("Connect", ConnectPreferred));
        layout.Controls.Add(MenuButton("Create account", CreateAccountPreferred));
        layout.Controls.Add(MenuButton("Saved Servers", ShowServers));
        layout.Controls.Add(MenuButton("Settings", ShowSettings));
        layout.Controls.Add(MenuButton("Quit", () => { _speech.Speak("Goodbye."); Close(); }));
        Controls.Add(layout);
        Scene.Style(this);

        Shown += (_, _) =>
        {
            // NVDA reads the window and the first button; the hint is the part it cannot know.
            _speech.Speak("Open F P S main menu. Tab or arrow keys to move, Enter to select.", interrupt: false);
            if (_services.MissingAudioReport.Length > 0) _speech.Speak("Warning. " + _services.MissingAudioReport, interrupt: false);
        };
    }

    // ── Connect ────────────────────────────────────────────────────────────────────────────────

    /// <summary>Connect goes to the preferred server: straight in with a remembered password, or asking
    /// only for the password. With none saved yet it opens the list to add one.</summary>
    private void ConnectPreferred()
    {
        var server = _settings.Preferred;
        if (server == null)
        {
            _speech.Speak("No preferred server yet. Add one in Saved Servers.", true);
            ShowServers();
            return;
        }
        ConnectTo(server);
    }

    /// <summary>Create account makes a new account on the preferred server: the form for that server, blank,
    /// with Create account first. The saved account there is neither used nor touched; a new account is
    /// saved as its own entry once it is made. With none saved yet it opens the list to add one.</summary>
    private void CreateAccountPreferred()
    {
        var server = _settings.Preferred;
        if (server == null)
        {
            _speech.Speak("No preferred server yet. Add one in Saved Servers.", true);
            ShowServers();
            return;
        }
        ShowLoginForm(server, register: true);
    }

    /// <summary>Whether Connect goes straight in, with no form to ask for the password.</summary>
    private static bool CanConnectAtOnce(SavedServer server)
        => server.RememberPassword && server.Password.Length > 0 && server.Username.Length > 0;

    private void ConnectTo(SavedServer server)
    {
        _attemptAddress = $"{server.Host}:{server.Port}";
        _attemptUser = server.Username;
        _attemptPass = server.Password;
        _attemptServerName = server.Name;
        if (CanConnectAtOnce(server))
        {
            _pending = null;   // already saved: nothing to remember afterwards
            _services.Connect(_attemptAddress, _attemptUser, _attemptPass, false, server.Name);
            return;
        }
        ShowLoginForm(server);
    }

    // Saved Servers stays up while it connects, so a connect that fails or is cancelled puts focus back
    // on the server that was chosen; it closes once the login is accepted.
    private Form? _serversForm;

    /// <summary>The Connect form; with <paramref name="register"/> it is the same form for making a new
    /// account, with Create account first (and the default) and focus on the username.</summary>
    private void ShowLoginForm(SavedServer? saved, bool register = false)
    {
        if (_loginForm is { IsDisposed: false })
        {
            // Asked for the other form: that one goes. Asked for the same one: it comes back.
            if (_loginRegister != register) _loginForm.Close();
            else { _loginForm.Activate(); return; }
        }
        _loginRegister = register;

        var form = Dialog(register ? "Create Account" : "Connect to Server", 440, 400);
        var layout = Column();

        // The last outcome, in a field that can be focused and re-read rather than speech gone by.
        var status = Field(layout, "Status", "No messages.", readOnly: true);
        var server = Field(layout, "Server address", saved != null ? $"{saved.Host}:{saved.Port}" : "127.0.0.1:33288");
        // A new account starts blank: the saved account's name is not the one being made.
        var user = Field(layout, "Username", register ? "" : saved?.Username ?? "");
        // The server's own rule, said before it can refuse.
        var pass = Field(layout, register ? $"Password, at least {MinPassword} characters" : "Password", "", password: true);
        var remember = Check(layout, "Remember password", saved?.RememberPassword ?? false);

        void Submit(bool register)
        {
            _pending = new PendingLogin(server.Text.Trim(), user.Text.Trim(), pass.Text, remember.Checked);
            _attemptAddress = _pending.Address;
            _attemptUser = _pending.User;
            _attemptPass = _pending.Pass;
            _attemptServerName = saved != null && _pending.Address == $"{saved.Host}:{saved.Port}" ? saved.Name : "";
            status.Text = register ? "Creating the account..." : "Connecting...";
            _services.Connect(_pending.Address, _pending.User, _pending.Pass, register,
                _attemptServerName.Length > 0 ? _attemptServerName : null);
        }
        var connect = MenuButton("Connect", () => Submit(register: false));
        var create = MenuButton("Create account", () => Submit(register: true));
        // The Create Account form only creates: a Connect button there logged in as the account that had
        // just failed to be made.
        if (register) layout.Controls.Add(create);
        else { layout.Controls.Add(connect); layout.Controls.Add(create); }
        var cancel = MenuButton("Cancel", () => form.Close());
        layout.Controls.Add(cancel);
        form.AcceptButton = register ? create : connect;
        form.CancelButton = cancel;
        form.Controls.Add(layout);

        _loginForm = form; _loginStatus = status; _loginUser = user;
        form.FormClosed += (_, _) => { _loginForm = null; _loginStatus = null; _loginUser = null; };
        form.Shown += (_, _) =>
        {
            if (register && saved != null)
            {
                user.Focus();
                if (!_speech.ScreenReaderRunning)
                    _speech.Speak($"Create an account on {(saved.Name.Length > 0 ? saved.Name : saved.Host)}. Username.", true);
            }
            else if (saved != null && saved.Username.Length > 0)
            {
                pass.Focus();
                if (!_speech.ScreenReaderRunning) _speech.Speak($"Connect to {saved.Name} as {saved.Username}. Password.", true);
            }
            else
            {
                server.Focus();
                if (!_speech.ScreenReaderRunning) _speech.Speak("Connect dialog. Server address, username, and password fields.", true);
            }
        };
        form.Show(this);
    }

    /// <summary>
    /// A connect or login outcome. The reason has already been spoken; on a failure focus goes to the
    /// status field, so NVDA reads the reason again from the form and it stays there to re-read.
    /// </summary>
    public void ReportLoginOutcome(string message, bool success)
    {
        if (success)
        {
            if (_pending is { } p && _loginForm != null) RememberServer(p);
            _pending = null;
            if (_loginForm != null) { _loginForm.DialogResult = DialogResult.OK; _loginForm.Close(); }
            if (_serversForm is { IsDisposed: false } servers) { servers.DialogResult = DialogResult.OK; servers.Close(); }
            return;
        }
        if (_loginForm == null || _loginStatus == null) return;
        _loginStatus.Text = message;
        if (_speech.ScreenReaderRunning) _loginStatus.Focus();
        else _loginUser?.Focus();
    }

    /// <summary>A connect cancelled with Escape: already said, so the form only shows it.</summary>
    public void ShowConnectCancelled()
    {
        if (_loginStatus is { IsDisposed: false }) _loginStatus.Text = "Cancelled.";
    }

    /// <summary>A login refused because a one-time password needs a new one: open the Change Password
    /// dialog for the attempt that was just refused.</summary>
    public void ShowNewPasswordPrompt()
    {
        if (_attemptAddress.Length == 0) return;
        ShowChangePasswordDialog(_loginForm ?? _serversForm ?? this, _attemptAddress, _attemptUser, _attemptPass, _attemptServerName);
    }

    /// <summary>
    /// The Change Password dialog, shared by Saved Servers and a login that needs a new password. It
    /// connects, changes the password, says the result and disconnects; on success a remembered password
    /// for that server is updated and the dialog closes.
    /// </summary>
    private void ShowChangePasswordDialog(Form? owner, string address, string user, string currentPassword, string? serverName,
        bool inGame = false, Action<Form>? opened = null)
    {
        if (_changeForm is { IsDisposed: false }) { _changeForm.Activate(); return; }
        var form = Dialog("Change Password", 460, 430);
        var layout = Column();
        var status = Field(layout, "Status", "No messages.", readOnly: true);
        var current = Field(layout, "Current password or one-time password", currentPassword, password: true);
        var newPass = Field(layout, "New password, at least 8 characters", "", password: true);
        var again = Field(layout, "New password again", "", password: true);

        void Submit()
        {
            if (_changeBusy) return;
            if (newPass.Text != again.Text)
            {
                const string mismatch = "The two new passwords do not match. Type the new password again.";
                status.Text = mismatch;
                if (_speech.ScreenReaderRunning) status.Focus();
                else { _speech.Speak(mismatch, true); again.Focus(); }
                return;
            }
            _changeBusy = true;
            _changeAddress = address;
            _changeUser = user;
            _changeNewPassword = newPass.Text;
            status.Text = inGame ? "Changing password..." : "Connecting...";
            if (inGame) _services.ChangePasswordInGame(current.Text, newPass.Text);
            else _services.ChangePassword(address, user, current.Text, newPass.Text, serverName);
        }
        var change = MenuButton("Change password", Submit);
        var cancel = MenuButton("Cancel", () => form.Close());
        layout.Controls.Add(change);
        layout.Controls.Add(cancel);
        form.AcceptButton = change;
        form.CancelButton = cancel;
        form.Controls.Add(layout);
        _changeForm = form;
        _changeStatus = status;
        form.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(_changeForm, form)) { _changeForm = null; _changeStatus = null; }
            _changeBusy = false;
        };
        form.Shown += (_, _) =>
        {
            current.Focus();
            if (currentPassword.Length > 0) current.SelectAll();
            if (!_speech.ScreenReaderRunning)
            {
                string where = string.IsNullOrWhiteSpace(serverName) ? address : serverName;
                _speech.Speak($"Change password for {user} on {where}. Current password or one-time password.", true);
            }
        };
        opened?.Invoke(form);
        form.ShowDialog(owner ?? this);
    }

    internal void ShowInGameChangePassword(Form owner, Action<Form>? opened = null)
        => ShowChangePasswordDialog(owner, _services.ConnectedAddress(), _services.ConnectedUser(), "", null, inGame: true, opened: opened);

    /// <summary>A password change outcome. On success the remembered password is updated and the dialog
    /// closes; on failure the reason stays in the status field and is focused for a screen reader.</summary>
    public void ReportPasswordChangeOutcome(bool success, string message)
    {
        if (_changeForm is not { IsDisposed: false }) return;
        _changeBusy = false;
        if (success)
        {
            _settings.UpdateRememberedPassword(_changeAddress, _changeUser, _changeNewPassword);
            _changeForm.DialogResult = DialogResult.OK;
            _changeForm.Close();
            return;
        }
        if (_changeStatus != null) _changeStatus.Text = message;
        if (_speech.ScreenReaderRunning) _changeStatus?.Focus();
    }

    /// <summary>A server logged in to by hand is remembered, so Connect can go straight back.</summary>
    private void RememberServer(PendingLogin login) => _settings.Remember(login.Address, login.User, login.Pass, login.Remember);

    // ── Saved servers ──────────────────────────────────────────────────────────────────────────

    private void ShowServers()
    {
        var form = Dialog("Saved Servers", 520, 480);
        var layout = Column();
        layout.Controls.Add(new Label { Text = "Servers", AutoSize = true });
        var list = new ListBox { Width = 480, Height = 160, AccessibleName = "Servers", IntegralHeight = false };
        layout.Controls.Add(list);

        void Refill()
        {
            int at = list.SelectedIndex;
            list.Items.Clear();
            foreach (var s in _settings.Servers) list.Items.Add(s.ToString());
            if (_settings.Servers.Count == 0) list.Items.Add("No servers saved. Use Add.");
            list.SelectedIndex = Math.Clamp(at, 0, list.Items.Count - 1);
        }
        SavedServer? Selected()
        {
            int i = list.SelectedIndex;
            return i >= 0 && i < _settings.Servers.Count ? _settings.Servers[i] : null;
        }
        void Need(Action<SavedServer> act)
        {
            if (Selected() is { } s) act(s);
            else _speech.Speak("Choose a server first.", true);
        }
        Refill();

        var connect = MenuButton("Connect", () => Need(s =>
        {
            if (!CanConnectAtOnce(s)) { form.DialogResult = DialogResult.OK; form.Close(); }
            ConnectTo(s);
        }));
        layout.Controls.Add(connect);
        layout.Controls.Add(MenuButton("Set as preferred", () => Need(s =>
        {
            _settings.SetPreferred(s);
            _settings.Save();
            Refill();
            _speech.Speak($"{s.Name} is now your preferred server.", true);
        })));
        layout.Controls.Add(MenuButton("Add", () => EditServer(form, null, Refill)));
        layout.Controls.Add(MenuButton("Edit", () => Need(s => EditServer(form, s, Refill))));
        layout.Controls.Add(MenuButton("Remove", () => Need(s =>
        {
            bool wasPreferred = s.Preferred;
            _settings.Servers.Remove(s);
            if (wasPreferred && _settings.Servers.Count > 0) _settings.Servers[0].Preferred = true;
            _settings.Save();
            Refill();
            _speech.Speak($"Removed {s.Name}.", true);
        })));
        layout.Controls.Add(MenuButton("Change password", () => Need(s =>
            ShowChangePasswordDialog(form, $"{s.Host}:{s.Port}", s.Username, s.Password, s.Name))));
        var close = MenuButton("Close", () => form.Close());
        layout.Controls.Add(close);
        // Enter on the list connects to the server under the cursor.
        form.AcceptButton = connect;
        form.CancelButton = close;
        form.Controls.Add(layout);
        _serversForm = form;
        form.FormClosed += (_, _) => { if (ReferenceEquals(_serversForm, form)) _serversForm = null; };
        form.Shown += (_, _) =>
        {
            list.Focus();
            _speech.Speak($"Saved servers. {_settings.Servers.Count} saved. Arrow keys to choose, Enter to connect.", false);
        };
        form.ShowDialog(this);
    }

    private void EditServer(Form owner, SavedServer? existing, Action changed)
    {
        var form = Dialog(existing == null ? "Add Server" : "Edit Server", 440, 400);
        var layout = Column();
        var name = Field(layout, "Name", existing?.Name ?? "");
        var address = Field(layout, "Server address", existing != null ? $"{existing.Host}:{existing.Port}" : "127.0.0.1:33288");
        var user = Field(layout, "Username", existing?.Username ?? "");
        var pass = Field(layout, "Password", existing?.Password ?? "", password: true);
        var remember = Check(layout, "Remember password", existing?.RememberPassword ?? false);

        var save = MenuButton("Save", () =>
        {
            var s = existing ?? new SavedServer();
            ServerAddress.Parse(address.Text, out string host, out int port);
            s.Host = host; s.Port = port;
            s.Name = name.Text.Trim().Length > 0 ? name.Text.Trim() : host;
            s.Username = user.Text.Trim();
            s.RememberPassword = remember.Checked;
            s.Password = s.RememberPassword ? pass.Text : "";
            if (existing == null)
            {
                _settings.Servers.Add(s);
                if (_settings.Servers.Count == 1) s.Preferred = true;
            }
            _settings.Save();
            changed();
            form.DialogResult = DialogResult.OK;
            form.Close();
            _speech.Speak($"Saved {s.Name}.", true);
        });
        layout.Controls.Add(save);
        var cancel = MenuButton("Cancel", () => form.Close());
        layout.Controls.Add(cancel);
        form.AcceptButton = save;
        form.CancelButton = cancel;
        form.Controls.Add(layout);
        form.Shown += (_, _) => name.Focus();
        form.ShowDialog(owner);
    }

    // ── Settings ───────────────────────────────────────────────────────────────────────────────

    private void ShowSettings() => ShowSettings(this, null);

    internal void ShowSettingsOver(Form owner, Action<Form>? opened = null) => ShowSettings(owner, opened);

    private void ShowSettings(Form owner, Action<Form>? opened)
    {
        var form = Dialog("Settings", 460, 540);
        var layout = Column();

        var outputs = new List<string> { "System default" };
        outputs.AddRange(_services.OutputDevices());
        var inputs = new List<string> { "System default" };
        inputs.AddRange(_services.InputDevices());

        var output = Choice(layout, "Output device", outputs, _settings.OutputDevice);
        var input = Choice(layout, "Input device, for voice chat", inputs, _settings.InputDevice);
        // The player's units, said and read only: /units in game (Cody, 2026-11-17).
        var units = Choice(layout, "Units", new List<string> { "US", "Metric" },
                           NavigationAids.Units == UnitSystem.US ? "US" : "Metric");
        // The mouse when the pictures are on: how far a count turns, and which way down looks.
        layout.Controls.Add(new Label { Text = "Mouse look sensitivity, degrees per count", AutoSize = true });
        var lookSensitivity = new NumericUpDown
        {
            Minimum = (decimal)MouseLookSettings.MinSensitivity, Maximum = (decimal)MouseLookSettings.MaxSensitivity,
            Increment = 0.01m, DecimalPlaces = 2, Width = 120,
            Value = Math.Round((decimal)MouseLookSettings.Sensitivity, 2),
            AccessibleName = "Mouse look sensitivity, degrees per count",
        };
        lookSensitivity.Enter += (_, _) => Cue(UiCue.MenuMove);
        layout.Controls.Add(lookSensitivity);
        var invertLook = Check(layout, "Invert mouse up and down", MouseLookSettings.InvertY);
        var uiSounds = Check(layout, "Interface sounds", _settings.UiSounds);
        // Apart from the interface sounds: somebody arriving or leaving is not a menu tick, and a busy
        // server can want one off and the other on. The notices are spoken either way.
        var presenceSounds = Check(layout, "Online and offline sounds", _settings.PresenceSounds);
        // The navigation aids. N switches the first in game, and /bumps and /edges the others.
        var narration = Check(layout, "Say what is ahead as you turn and move", NavigationAids.TurnNarration);
        var bumps = Check(layout, "Bump and name what you walk into", NavigationAids.WallBumps);
        var edges = Check(layout, "Warn when walking toward a drop", NavigationAids.EdgeWarnings);
        // Aim assistance from the hip, which the server applies; /aimassist in game.
        var assist = Check(layout, "Aim assistance from the hip", NavigationAids.AimAssist);
        // The driving sounds, one each (docs/DRIVING_AIDS.md). Shift+K switches all of them in a car.
        var driveChecks = new List<(string Name, CheckBox Box)>();
        foreach (var (name, label) in new[]
                 {
                     ("all", "Driving sounds"), ("guide", "Driving: guide beep"), ("lines", "Driving: line beeps and rumble"),
                     ("clicks", "Driving: turn clicks"), ("brake", "Driving: brake cue"), ("speed", "Driving: speed limit warning"),
                 })
            driveChecks.Add((name, Check(layout, label, DrivingCues.Get(name))));
        // The pictures (docs/GRAPHICS.md section 4): /graphics in game, and F11 for full screen.
        var graphics = Check(layout, "Graphics: draw the world in the game window", Pictures.On);
        var fullScreen = Check(layout, "Game window full screen", Pictures.FullScreen);
        // What draws them, from the next time they start (/graphics auto, opengl or vulkan).
        var backends = new List<string> { Pictures.Auto, Pictures.OpenGL, Pictures.Vulkan };
        var backend = Choice(layout, "Graphics drawn with, from the next time they start", backends, Pictures.Backend);
        // OpenGL on the fast card of a machine with two (/graphics gpu fast or system).
        var fastGpu = Check(layout, "OpenGL on the fast graphics card, from the next time they start", Pictures.FastGpu);
        // How the exposure follows the light (/exposure).
        var exposures = Pictures.Exposures.Select(Pictures.Describe).ToList();
        var exposure = Choice(layout, "Graphics exposure", exposures, Pictures.Describe(Pictures.Exposure));
        var glare = Check(layout, "Glare round bright lights", Pictures.Glare);
        // How much of the picture is drawn (/graphics quality).
        var qualities = Pictures.Qualities.Select(q => q.ToString()).ToList();
        var quality = Choice(layout, "Picture quality", qualities, Pictures.Quality.ToString());
        // The most frames a second they draw (/graphics fps).
        string RateName(int fps) => fps == 0 ? "No limit" : fps.ToString();
        var rates = new List<int>(Pictures.FrameRates);
        if (!rates.Contains(Pictures.Fps)) rates.Add(Pictures.Fps);
        var fps = Choice(layout, "Frame rate limit", rates.Select(RateName).ToList(), RateName(Pictures.Fps));
        // How many of the window's pixels they draw (/graphics scale).
        layout.Controls.Add(new Label { Text = "Graphics render scale, percent", AutoSize = true });
        var scale = new NumericUpDown
        {
            Minimum = Pictures.LowestScalePercent, Maximum = Pictures.HighestScalePercent, Increment = 5, Width = 120,
            Value = Pictures.ScalePercent,
            AccessibleName = "Graphics render scale, percent",
        };
        scale.Enter += (_, _) => Cue(UiCue.MenuMove);
        layout.Controls.Add(scale);

        layout.Controls.Add(new Label { Text = "Interface sound volume, percent", AutoSize = true });
        var volume = new NumericUpDown
        {
            Minimum = 0, Maximum = 100, Increment = 10, Width = 120,
            Value = (decimal)Math.Clamp(Math.Round(_settings.UiVolume * 100), 0, 100),
            AccessibleName = "Interface sound volume, percent",
        };
        volume.Enter += (_, _) => Cue(UiCue.MenuMove);
        layout.Controls.Add(volume);

        layout.Controls.Add(MenuButton("Open log folder", OpenLogFolder));

        var save = MenuButton("Save", () =>
        {
            _settings.OutputDevice = output.SelectedIndex <= 0 ? "" : outputs[output.SelectedIndex];
            _settings.InputDevice = input.SelectedIndex <= 0 ? "" : inputs[input.SelectedIndex];
            NavigationAids.Units = units.SelectedIndex == 1 ? UnitSystem.Metric : UnitSystem.US;
            _settings.MouseLookSensitivity = (float)lookSensitivity.Value;
            _settings.InvertMouseY = invertLook.Checked;
            MouseLookSettings.Sensitivity = _settings.MouseLookSensitivity;
            MouseLookSettings.InvertY = _settings.InvertMouseY;
            _settings.UiSounds = uiSounds.Checked;
            _settings.PresenceSounds = presenceSounds.Checked;
            _settings.UiVolume = (float)volume.Value / 100f;
            NavigationAids.TurnNarration = narration.Checked;
            NavigationAids.WallBumps = bumps.Checked;
            NavigationAids.EdgeWarnings = edges.Checked;
            NavigationAids.AimAssist = assist.Checked;
            foreach (var (name, box) in driveChecks) DrivingCues.Set(name, box.Checked);
            // Saved with the pictures on, they are tried again after a failure.
            if (graphics.Checked) Pictures.Failed = null;
            Pictures.On = graphics.Checked;
            Pictures.FullScreen = fullScreen.Checked;
            string chosen = backends[Math.Clamp(backend.SelectedIndex, 0, backends.Count - 1)];
            if (chosen != Pictures.Backend) Pictures.BackendFromEnvironment = false;
            Pictures.Backend = chosen;
            Pictures.ScalePercent = (int)scale.Value;
            Pictures.Exposure = Pictures.Exposures[Math.Clamp(exposure.SelectedIndex, 0, exposures.Count - 1)];
            Pictures.Glare = glare.Checked;
            Pictures.FastGpu = fastGpu.Checked;
            Pictures.Quality = Pictures.ParseQuality(qualities[Math.Clamp(quality.SelectedIndex, 0, qualities.Count - 1)])
                               ?? PictureQuality.High;
            if (!Pictures.FpsFromEnvironment)
                Pictures.Fps = rates[Math.Clamp(fps.SelectedIndex, 0, rates.Count - 1)];
            _settings.Save();
            _services.ApplySettings();
            form.DialogResult = DialogResult.OK;
            form.Close();
            _speech.Speak("Settings saved.", true);
        });
        layout.Controls.Add(save);
        var cancel = MenuButton("Cancel", () => form.Close());
        layout.Controls.Add(cancel);
        form.AcceptButton = save;
        form.CancelButton = cancel;
        form.Controls.Add(layout);
        form.Shown += (_, _) => output.Focus();
        opened?.Invoke(form);
        form.ShowDialog(owner);
    }

    private void OpenLogFolder()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{Program.LogDirectory}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "Could not open the log folder.");
            _speech.Speak($"Could not open the log folder. It is {Program.LogDirectory}", true);
        }
    }

    // ── Building blocks ────────────────────────────────────────────────────────────────────────

    private void Cue(UiCue cue) => _services.Cue(cue);

    private Form Dialog(string title, int width, int height)
    {
        var form = new Form
        {
            Text = title,
            ClientSize = new Size(width, height),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
        };
        // Escape (the CancelButton) and the close box both leave with the falling cue.
        form.FormClosed += (_, _) => { if (form.DialogResult != DialogResult.OK) Cue(UiCue.MenuBack); };
        return form;
    }

    private static FlowLayoutPanel Column() => new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoScroll = true,
        Padding = new Padding(12),
    };

    private Button MenuButton(string text, Action onClick)
    {
        var button = new Button { Text = text, Width = 300, Height = 32, FlatStyle = FlatStyle.System };
        button.Click += (_, _) => { Cue(UiCue.MenuSelect); onClick(); };
        button.Enter += (_, _) => OnControlFocused(text);
        return button;
    }

    private TextBox Field(Control parent, string label, string initial, bool password = false, bool readOnly = false)
    {
        parent.Controls.Add(new Label { Text = label, AutoSize = true });
        var box = new TextBox { Text = initial, Width = 380, AccessibleName = label, UseSystemPasswordChar = password, ReadOnly = readOnly };
        box.Enter += (_, _) => OnControlFocused(password || box.Text.Length == 0 ? label : $"{label}, {box.Text}");
        parent.Controls.Add(box);
        return box;
    }

    private CheckBox Check(Control parent, string label, bool initial)
    {
        var box = new CheckBox { Text = label, Checked = initial, AutoSize = true };
        box.Enter += (_, _) => OnControlFocused($"{label}, {(box.Checked ? "checked" : "not checked")}");
        box.CheckedChanged += (_, _) => { if (!_speech.ScreenReaderRunning) _speech.Speak(box.Checked ? "Checked" : "Not checked", true); };
        parent.Controls.Add(box);
        return box;
    }

    private ComboBox Choice(Control parent, string label, List<string> options, string current)
    {
        parent.Controls.Add(new Label { Text = label, AutoSize = true });
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 380, AccessibleName = label };
        combo.Items.AddRange(options.Cast<object>().ToArray());
        combo.SelectedIndex = current.Length == 0 ? 0 : Math.Max(0, options.IndexOf(current));
        combo.Enter += (_, _) => OnControlFocused($"{label}, {combo.SelectedItem}");
        combo.SelectedIndexChanged += (_, _) => { if (!_speech.ScreenReaderRunning && combo.Focused) _speech.Speak($"{combo.SelectedItem}", true); };
        parent.Controls.Add(combo);
        return combo;
    }

    /// <summary>A control took focus: the tick always, and its name only when no screen reader will say it.</summary>
    private void OnControlFocused(string name)
    {
        Cue(UiCue.MenuMove);
        if (!_speech.ScreenReaderRunning) _speech.Speak(name, true);
    }
}

/// <summary>What the menu needs from the rest of the client, so it does not reach into the session.</summary>
public sealed class MenuServices
{
    /// <summary>Address, username, password, whether to create the account, and the saved server's name or null.</summary>
    public required Action<string, string, string, bool, string?> Connect { get; init; }
    /// <summary>Address, username, current password, new password, and the saved server's name or null.</summary>
    public required Action<string, string, string, string, string?> ChangePassword { get; init; }
    /// <summary>Current and new password, over the live connection.</summary>
    public required Action<string, string> ChangePasswordInGame { get; init; }
    public required Func<string> ConnectedAddress { get; init; }
    public required Func<string> ConnectedUser { get; init; }
    public required Action<UiCue> Cue { get; init; }
    public required Func<IReadOnlyList<string>> OutputDevices { get; init; }
    public required Func<IReadOnlyList<string>> InputDevices { get; init; }
    public required Action ApplySettings { get; init; }
    public string MissingAudioReport { get; init; } = "";
}
