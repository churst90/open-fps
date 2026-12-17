using Gtk;
using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Input;
using OpenFPS.Common;



/// <summary>
/// The main menu's windows, Saved Servers and Settings, and the sounds every menu makes: a tick as
/// focus lands, a confirm on a press, a falling cue on Escape. The data (<see cref="ClientSettings"/>)
/// is in the shared client core, so the Windows head reads the same file.
/// </summary>
internal static partial class GtkClientProgram
{
    private static ClientSettings _settings = new();

    /// <summary>Applies what the settings file says once the audio engine is running.</summary>
    private static void ApplyAudioSettings()
    {
        _session.Ui.Enabled = _settings.UiSounds;
        _session.Ui.PresenceEnabled = _settings.PresenceSounds;
        _session.Ui.Volume = _settings.UiVolume;
        if (_settings.OutputDevice.Length > 0 && !_session.Audio.SetOutputDevice(_settings.OutputDevice))
            _speech.Speak($"The saved output device, {_settings.OutputDevice}, is not connected. Using the default.", false);
    }

    private static void Cue(UiCue cue) => _session?.Ui.Play(cue);

    /// <summary>Escape closes the window, with the falling "back" cue.</summary>
    private static void CloseOnEscape(Window window)
    {
        var keys = EventControllerKey.New();
        keys.SetPropagationPhase(PropagationPhase.Capture);
        keys.OnKeyPressed += (_, e) =>
        {
            if (e.Keyval != 0xff1b) return false;   // GDK_Escape
            Cue(UiCue.MenuBack);
            window.Close();
            return true;
        };
        window.AddController(keys);
    }

    /// <summary>
    /// Tab leaves a list for <paramref name="next"/> instead of stepping to the next row: the selection
    /// follows focus in a GTK list, so Tab chose the server below and "Set as preferred" set the wrong
    /// one (Cody, 2026-10-03). Arrows move within the list.
    /// </summary>
    private static void TabLeavesList(ListBox list, Widget next)
    {
        var keys = EventControllerKey.New();
        keys.SetPropagationPhase(PropagationPhase.Capture);
        keys.OnKeyPressed += (_, e) =>
        {
            if (e.Keyval != 0xff09) return false;   // GDK_Tab; Shift+Tab is ISO_Left_Tab and leaves backwards as usual
            next.GrabFocus();
            return true;
        };
        list.AddController(keys);
    }

    private static Window Dialog(string title, int width, int height, Window? parent = null)
    {
        var w = Window.New();
        w.Title = title;
        w.SetTransientFor(parent ?? _mainWindow);
        w.SetModal(true);
        w.SetDefaultSize(width, height);
        CloseOnEscape(w);
        return w;
    }

    /// <summary>A masked entry whose label is the accessible name and what the reader says on focus.</summary>
    private static Entry LabeledPasswordEntry(Box parent, string label, string initial)
    {
        var name = Label.New(label);
        name.SetXalign(0);
        parent.Append(name);
        var entry = Entry.New();
        if (initial.Length > 0) entry.SetText(initial);
        entry.SetVisibility(false);
        name.SetMnemonicWidget(entry);
        SpeakOnFocus(entry, label);
        parent.Append(entry);
        return entry;
    }

    // ── Connect ────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Connect goes to the preferred server. With its password remembered it logs straight in; without
    /// one it asks only for the password. With no server saved yet it opens the list to add one.
    /// </summary>
    private static void ConnectPreferred()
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

    /// <summary>Whether Connect goes straight in, with no form to ask for the password.</summary>
    private static bool CanConnectAtOnce(SavedServer server)
        => server.RememberPassword && server.Password.Length > 0 && server.Username.Length > 0;

    private static void ConnectTo(SavedServer server)
    {
        _pendingAddress = $"{server.Host}:{server.Port}";
        _pendingUser = server.Username;
        _pendingPass = server.Password;
        _pendingRemember = server.RememberPassword;
        _pendingServerName = server.Name;
        if (CanConnectAtOnce(server))
        {
            _session.Connect(_pendingAddress, _pendingUser, _pendingPass, register: false, server.Name);
            return;
        }
        ShowLoginDialog(server);
    }

    // Saved Servers stays up while it connects, so a connect that fails or is cancelled puts focus back
    // on the server that was chosen; it closes once the login is accepted.
    private static Window? _serversWindow;

    private static void CloseServersWindow()
    {
        var window = _serversWindow;
        _serversWindow = null;
        window?.Close();
    }

    /// <summary>Connect from Saved Servers: straight in with the window kept, or the password form in its place.</summary>
    private static void ConnectFromServers(Window window, SavedServer server)
    {
        if (!CanConnectAtOnce(server)) window.Close();
        ConnectTo(server);
    }

    /// <summary>
    /// Create account makes a new account on the preferred server: the form for that server, blank, with
    /// Create account first. The saved account there is neither used nor touched; a new account is saved
    /// as its own entry once it is made. With no server saved it opens the list.
    /// </summary>
    private static void CreateAccountPreferred()
    {
        var server = _settings.Preferred;
        if (server == null)
        {
            _speech.Speak("No preferred server yet. Add one in Saved Servers.", true);
            ShowServers();
            return;
        }
        ShowLoginDialog(server, register: true);
    }

    /// <summary>After a successful login from the Connect dialog, the server is remembered.</summary>
    private static void RememberServer(string address, string user, string pass, bool rememberPassword)
        => _settings.Remember(address, user, pass, rememberPassword);

    // ── Saved servers ──────────────────────────────────────────────────────────────────────────

    private static void ShowServers()
    {
        var window = Dialog("Saved Servers", 520, 420);
        _serversWindow = window;
        window.OnCloseRequest += (_, _) => { if (ReferenceEquals(_serversWindow, window)) _serversWindow = null; return false; };
        var box = VBox(16);
        var list = ListBox.New();
        list.SetSelectionMode(SelectionMode.Single);

        void Refill()
        {
            while (list.GetFirstChild() is { } child) list.Remove(child);
            foreach (var s in _settings.Servers)
            {
                var row = ListBoxRow.New();
                row.SetChild(Label.New(s.ToString()));
                var captured = s;
                SpeakOnFocus(row, () => captured.ToString());
                list.Append(row);
            }
            if (_settings.Servers.Count == 0)
            {
                var row = ListBoxRow.New();
                row.SetChild(Label.New("No servers saved. Use Add."));
                SpeakOnFocus(row, "No servers saved. Use Add.");
                list.Append(row);
            }
        }
        SavedServer? Selected()
        {
            var row = list.GetSelectedRow();
            if (row == null) return null;
            int i = row.GetIndex();
            return i >= 0 && i < _settings.Servers.Count ? _settings.Servers[i] : null;
        }
        Refill();
        // Enter on a row connects to it.
        list.OnRowActivated += (_, e) =>
        {
            int i = e.Row.GetIndex();
            if (i < 0 || i >= _settings.Servers.Count) return;
            Cue(UiCue.MenuSelect);
            ConnectFromServers(window, _settings.Servers[i]);
        };
        box.Append(list);

        var connect = MenuButton("Connect", () =>
        {
            if (Selected() is not { } s) { _speech.Speak("Choose a server first.", true); return; }
            ConnectFromServers(window, s);
        });
        box.Append(connect);
        TabLeavesList(list, connect);
        box.Append(MenuButton("Set as preferred", () =>
        {
            if (Selected() is not { } s) { _speech.Speak("Choose a server first.", true); return; }
            _settings.SetPreferred(s);
            _settings.Save();
            Refill();
            _speech.Speak($"{s.Name} is now your preferred server.", true);
        }));
        box.Append(MenuButton("Add", () => EditServer(null, Refill)));
        box.Append(MenuButton("Edit", () =>
        {
            if (Selected() is not { } s) { _speech.Speak("Choose a server first.", true); return; }
            EditServer(s, Refill);
        }));
        box.Append(MenuButton("Remove", () =>
        {
            if (Selected() is not { } s) { _speech.Speak("Choose a server first.", true); return; }
            bool wasPreferred = s.Preferred;
            _settings.Servers.Remove(s);
            if (wasPreferred && _settings.Servers.Count > 0) _settings.Servers[0].Preferred = true;
            _settings.Save();
            Refill();
            _speech.Speak($"Removed {s.Name}.", true);
        }));
        box.Append(MenuButton("Change password", () =>
        {
            if (Selected() is not { } s) { _speech.Speak("Choose a server first.", true); return; }
            ShowChangePasswordDialog(window, $"{s.Host}:{s.Port}", s.Username, s.Password, s.Name);
        }));
        box.Append(MenuButton("Close", () => { Cue(UiCue.MenuBack); window.Close(); }));

        window.SetChild(box);
        window.Present();
        list.GrabFocus();
        _speech.Speak($"Saved servers. {_settings.Servers.Count} saved. Arrow keys to choose, Enter to connect.", true);
    }

    private static void EditServer(SavedServer? existing, Action changed)
    {
        var window = Dialog(existing == null ? "Add Server" : "Edit Server", 420, 380);
        var box = VBox(16);
        var name = LabeledEntry(box, "Name", existing?.Name ?? "", false);
        var address = LabeledEntry(box, "Server address", existing != null ? $"{existing.Host}:{existing.Port}" : "127.0.0.1:33288", false);
        var user = LabeledEntry(box, "Username", existing?.Username ?? "", false);
        var pass = LabeledEntry(box, "Password", existing?.Password ?? "", true);
        var remember = CheckButton.NewWithLabel("Remember password");
        remember.SetActive(existing?.RememberPassword ?? false);
        SpeakOnFocus(remember, () => $"Remember password, {(remember.GetActive() ? "checked" : "not checked")}");
        box.Append(remember);

        box.Append(MenuButton("Save", () =>
        {
            var s = existing ?? new SavedServer();
            ServerAddress.Parse(address.GetText(), out string host, out int port);
            s.Host = host; s.Port = port;
            s.Name = name.GetText().Trim().Length > 0 ? name.GetText().Trim() : host;
            s.Username = user.GetText().Trim();
            s.RememberPassword = remember.GetActive();
            s.Password = s.RememberPassword ? pass.GetText() : "";
            if (existing == null)
            {
                _settings.Servers.Add(s);
                if (_settings.Servers.Count == 1) s.Preferred = true;
            }
            _settings.Save();
            changed();
            window.Close();
            _speech.Speak($"Saved {s.Name}.", true);
        }));
        box.Append(MenuButton("Cancel", () => { Cue(UiCue.MenuBack); window.Close(); }));
        window.SetChild(box);
        window.Present();
        name.GrabFocus();
    }

    // ── Change password ────────────────────────────────────────────────────────

    /// <summary>
    /// The Change Password dialog, shared by Saved Servers and a login that was refused because a
    /// one-time password needs a new one. It connects, changes the password, says the result and
    /// disconnects; on success a remembered password for that server is updated and the dialog closes.
    /// </summary>
    private static Window ShowChangePasswordDialog(Window? parent, string address, string user, string currentPassword,
        string? serverName, bool inGame = false, Action? closed = null)
    {
        var window = Dialog("Change Password", 440, 360, parent);
        var box = VBox(16);

        string statusText = "";
        var status = Label.New("");
        status.SetWrap(true);
        status.SetFocusable(true);
        SpeakOnFocus(status, () => statusText.Length > 0 ? statusText : "No messages.");
        box.Append(status);

        var current = LabeledPasswordEntry(box, "Current password or one-time password", currentPassword);
        var newPass = LabeledPasswordEntry(box, "New password, at least 8 characters", "");
        var again = LabeledPasswordEntry(box, "New password again", "");

        bool busy = false, ended = false;
        string submittedNew = "";
        void Finished(bool success, string message)
        {
            if (ended) return;
            busy = false;
            if (success)
            {
                _settings.UpdateRememberedPassword(address, user, submittedNew);
                if (!inGame) _focusSpeechFollows = true;
                window.Close();
                return;
            }
            statusText = message;
            status.SetText(message);
            _focusSpeechFollows = false;
            _suppressFocusSpeech = true;
            status.GrabFocus();
        }
        _session.PasswordChangeFinished += Finished;
        window.OnCloseRequest += (_, _) =>
        {
            ended = true;
            _session.PasswordChangeFinished -= Finished;
            closed?.Invoke();
            return false;
        };

        void Submit()
        {
            if (busy) return;
            string newValue = newPass.GetText();
            if (newValue != again.GetText())
            {
                statusText = "The two new passwords do not match. Type the new password again.";
                status.SetText(statusText);
                _speech.Speak(statusText, true);
                _focusSpeechFollows = false;
                _suppressFocusSpeech = true;
                status.GrabFocus();
                return;
            }
            busy = true;
            submittedNew = newValue;
            statusText = inGame ? "Changing password..." : "Connecting...";
            status.SetText(statusText);
            if (inGame) _session.ChangePassword(current.GetText(), newValue);
            else _session.ChangePassword(address, user, current.GetText(), newValue, serverName);
        }

        box.Append(MenuButton("Change password", Submit));
        box.Append(MenuButton("Cancel", () => { Cue(UiCue.MenuBack); window.Close(); }));

        window.SetChild(box);
        window.Present();
        if (currentPassword.Length > 0) current.SelectRegion(0, -1);
        _suppressFocusSpeech = true;
        current.GrabFocus();
        string where = string.IsNullOrWhiteSpace(serverName) ? address : serverName;
        _speech.Speak($"Change password for {user} on {where}. Current password or one-time password.", true);
        return window;
    }

    private static void ShowChangePasswordPrompt(Window? parent, string address, string user, string currentPassword, string? serverName)
        => ShowChangePasswordDialog(parent, address, user, currentPassword, serverName);

    internal static Window ShowInGameChangePassword(Window? parent, Action closed)
        => ShowChangePasswordDialog(parent, _session.ConnectedAddress, _session.ConnectedUser, "", null, inGame: true, closed: closed);

    // ── Settings ───────────────────────────────────────────────────────────────────────────────

    private static void ShowSettings() => ShowSettings(null, null);

    internal static Window ShowSettingsWindow(Window? parent, Action? closed) => ShowSettings(parent, closed);

    private static Window ShowSettings(Window? parent, Action? closed)
    {
        var window = Dialog("Settings", 460, 570, parent);
        window.OnCloseRequest += (_, _) => { closed?.Invoke(); return false; };
        var box = VBox(16);

        var outputs = new List<string> { "System default" };
        outputs.AddRange(_session.Audio.OutputDevices());
        var inputs = new List<string> { "System default" };
        inputs.AddRange(_session.Audio.InputDevices());

        var output = Choice(box, "Output device", outputs, _settings.OutputDevice);
        var input = Choice(box, "Input device, for voice chat", inputs, _settings.InputDevice);
        // The player's units, said and read only: /units in game (Cody, 2026-11-17).
        var units = Choice(box, "Units", new List<string> { "US", "Metric" },
                           NavigationAids.Units == UnitSystem.US ? "US" : "Metric");

        // The mouse when the pictures are on: how far a count turns, and which way down looks.
        box.Append(Label.New("Mouse look sensitivity, degrees per count"));
        var lookSensitivity = SpinButton.NewWithRange(MouseLookSettings.MinSensitivity, MouseLookSettings.MaxSensitivity, 0.01);
        lookSensitivity.SetDigits(2);
        lookSensitivity.SetValue(MouseLookSettings.Sensitivity);
        SpeakOnFocus(lookSensitivity, () => $"Mouse look sensitivity, {lookSensitivity.GetValue():F2} degrees per count");
        box.Append(lookSensitivity);

        var invertLook = CheckButton.NewWithLabel("Invert mouse up and down");
        invertLook.SetActive(MouseLookSettings.InvertY);
        SpeakOnFocus(invertLook, () => $"Invert mouse up and down, {(invertLook.GetActive() ? "on" : "off")}");
        invertLook.OnToggled += (_, _) => _speech.Speak(invertLook.GetActive() ? "On" : "Off", true);
        box.Append(invertLook);

        var uiSounds = CheckButton.NewWithLabel("Interface sounds");
        uiSounds.SetActive(_settings.UiSounds);
        SpeakOnFocus(uiSounds, () => $"Interface sounds, {(uiSounds.GetActive() ? "on" : "off")}");
        uiSounds.OnToggled += (_, _) => _speech.Speak(uiSounds.GetActive() ? "On" : "Off", true);
        box.Append(uiSounds);

        // Apart from the interface sounds: somebody arriving or leaving is not a menu tick, and a busy
        // server can want one off and the other on. The notices are spoken either way.
        var presenceSounds = CheckButton.NewWithLabel("Online and offline sounds");
        presenceSounds.SetActive(_settings.PresenceSounds);
        SpeakOnFocus(presenceSounds, () => $"Online and offline sounds, {(presenceSounds.GetActive() ? "on" : "off")}");
        presenceSounds.OnToggled += (_, _) => _speech.Speak(presenceSounds.GetActive() ? "On" : "Off", true);
        box.Append(presenceSounds);

        // The navigation aids. N switches the first in game, and /bumps and /edges the others.
        var narration = CheckButton.NewWithLabel("Say what is ahead as you turn and move");
        narration.SetActive(NavigationAids.TurnNarration);
        SpeakOnFocus(narration, () => $"Say what is ahead as you turn and move, {(narration.GetActive() ? "on" : "off")}");
        narration.OnToggled += (_, _) => _speech.Speak(narration.GetActive() ? "On" : "Off", true);
        box.Append(narration);

        var bumps = CheckButton.NewWithLabel("Bump and name what you walk into");
        bumps.SetActive(NavigationAids.WallBumps);
        SpeakOnFocus(bumps, () => $"Bump and name what you walk into, {(bumps.GetActive() ? "on" : "off")}");
        bumps.OnToggled += (_, _) => _speech.Speak(bumps.GetActive() ? "On" : "Off", true);
        box.Append(bumps);

        var edges = CheckButton.NewWithLabel("Warn when walking toward a drop");
        edges.SetActive(NavigationAids.EdgeWarnings);
        SpeakOnFocus(edges, () => $"Warn when walking toward a drop, {(edges.GetActive() ? "on" : "off")}");
        edges.OnToggled += (_, _) => _speech.Speak(edges.GetActive() ? "On" : "Off", true);
        box.Append(edges);

        // Aim assistance from the hip, which the server applies; /aimassist in game.
        var assist = CheckButton.NewWithLabel("Aim assistance from the hip");
        assist.SetActive(NavigationAids.AimAssist);
        SpeakOnFocus(assist, () => $"Aim assistance from the hip, {(assist.GetActive() ? "on" : "off")}");
        assist.OnToggled += (_, _) => _speech.Speak(assist.GetActive() ? "On" : "Off", true);
        box.Append(assist);

        // The driving sounds, one each (docs/DRIVING_AIDS.md). Shift+K switches all of them in a car.
        var driveChecks = new List<(string Name, CheckButton Box)>();
        foreach (var (name, label) in new[]
                 {
                     ("all", "Driving sounds"), ("guide", "Driving: guide beep"), ("lines", "Driving: line beeps and rumble"),
                     ("clicks", "Driving: turn clicks"), ("brake", "Driving: brake cue"), ("speed", "Driving: speed limit warning"),
                 })
        {
            var check = CheckButton.NewWithLabel(label);
            check.SetActive(DrivingCues.Get(name));
            SpeakOnFocus(check, () => $"{label}, {(check.GetActive() ? "on" : "off")}");
            check.OnToggled += (_, _) => _speech.Speak(check.GetActive() ? "On" : "Off", true);
            box.Append(check);
            driveChecks.Add((name, check));
        }

        // The pictures (docs/GRAPHICS.md section 4): /graphics in game, and F11 for full screen.
        var graphics = CheckButton.NewWithLabel("Graphics: draw the world in the game window");
        graphics.SetActive(Pictures.On);
        SpeakOnFocus(graphics, () => $"Graphics: draw the world in the game window, {(graphics.GetActive() ? "on" : "off")}");
        graphics.OnToggled += (_, _) => _speech.Speak(graphics.GetActive() ? "On" : "Off", true);
        box.Append(graphics);

        var fullScreen = CheckButton.NewWithLabel("Game window full screen");
        fullScreen.SetActive(Pictures.FullScreen);
        SpeakOnFocus(fullScreen, () => $"Game window full screen, {(fullScreen.GetActive() ? "on" : "off")}");
        fullScreen.OnToggled += (_, _) => _speech.Speak(fullScreen.GetActive() ? "On" : "Off", true);
        box.Append(fullScreen);

        // What draws them, from the next time they start (/graphics auto, opengl or vulkan).
        var backends = new List<string> { Pictures.Auto, Pictures.OpenGL, Pictures.Vulkan };
        var backend = Choice(box, "Graphics drawn with, from the next time they start", backends, Pictures.Backend);

        // OpenGL on the fast card of a machine with two (/graphics gpu fast or system).
        var fastGpu = CheckButton.NewWithLabel("OpenGL on the fast graphics card, from the next time they start");
        fastGpu.SetActive(Pictures.FastGpu);
        SpeakOnFocus(fastGpu, () => $"OpenGL on the fast graphics card, from the next time they start, {(fastGpu.GetActive() ? "on" : "off")}");
        fastGpu.OnToggled += (_, _) => _speech.Speak(fastGpu.GetActive() ? "On" : "Off", true);
        box.Append(fastGpu);

        // How the exposure follows the light (/exposure).
        var exposures = Pictures.Exposures.Select(Pictures.Describe).ToList();
        var exposure = Choice(box, "Graphics exposure", exposures, Pictures.Describe(Pictures.Exposure));

        // The halo round bright lights (/glare).
        var glare = CheckButton.NewWithLabel("Glare round bright lights");
        glare.SetActive(Pictures.Glare);
        SpeakOnFocus(glare, () => $"Glare round bright lights, {(glare.GetActive() ? "on" : "off")}");
        glare.OnToggled += (_, _) => _speech.Speak(glare.GetActive() ? "On" : "Off", true);
        box.Append(glare);

        // How much of the picture is drawn (/graphics quality).
        var qualities = Pictures.Qualities.Select(q => q.ToString()).ToList();
        var quality = Choice(box, "Picture quality", qualities, Pictures.Quality.ToString());

        // The most frames a second they draw (/graphics fps).
        string RateName(int fps) => fps == 0 ? "No limit" : fps.ToString();
        var rates = new List<int>(Pictures.FrameRates);
        if (!rates.Contains(Pictures.Fps)) rates.Add(Pictures.Fps);
        var fps = Choice(box, "Frame rate limit", rates.Select(RateName).ToList(), RateName(Pictures.Fps));

        // How many of the window's pixels they draw (/graphics scale).
        box.Append(Label.New("Graphics render scale, percent"));
        var scale = SpinButton.NewWithRange(Pictures.LowestScalePercent, Pictures.HighestScalePercent, 5);
        scale.SetValue(Pictures.ScalePercent);
        SpeakOnFocus(scale, () => $"Graphics render scale, {scale.GetValue():F0} percent");
        box.Append(scale);

        box.Append(Label.New("Interface sound volume, percent"));
        var volume = SpinButton.NewWithRange(0, 100, 10);
        volume.SetValue(Math.Round(_settings.UiVolume * 100));
        SpeakOnFocus(volume, () => $"Interface sound volume, {volume.GetValue():F0} percent");
        box.Append(volume);

        box.Append(MenuButton("Open log folder", OpenLogFolder));

        box.Append(MenuButton("Save", () =>
        {
            _settings.OutputDevice = output.GetSelected() == 0 ? "" : outputs[(int)output.GetSelected()];
            _settings.InputDevice = input.GetSelected() == 0 ? "" : inputs[(int)input.GetSelected()];
            NavigationAids.Units = units.GetSelected() == 1 ? UnitSystem.Metric : UnitSystem.US;
            _settings.MouseLookSensitivity = (float)lookSensitivity.GetValue();
            _settings.InvertMouseY = invertLook.GetActive();
            MouseLookSettings.Sensitivity = _settings.MouseLookSensitivity;
            MouseLookSettings.InvertY = _settings.InvertMouseY;
            _settings.UiSounds = uiSounds.GetActive();
            _settings.PresenceSounds = presenceSounds.GetActive();
            _settings.UiVolume = (float)(volume.GetValue() / 100.0);
            NavigationAids.TurnNarration = narration.GetActive();
            NavigationAids.WallBumps = bumps.GetActive();
            NavigationAids.EdgeWarnings = edges.GetActive();
            NavigationAids.AimAssist = assist.GetActive();
            foreach (var (name, check) in driveChecks) DrivingCues.Set(name, check.GetActive());
            // Saved with the pictures on, they are tried again after a failure.
            if (graphics.GetActive()) Pictures.Failed = null;
            Pictures.On = graphics.GetActive();
            Pictures.FullScreen = fullScreen.GetActive();
            string chosen = backends[(int)Math.Min(backend.GetSelected(), (uint)(backends.Count - 1))];
            if (chosen != Pictures.Backend) Pictures.BackendFromEnvironment = false;
            Pictures.Backend = chosen;
            Pictures.ScalePercent = (int)scale.GetValue();
            Pictures.Exposure = Pictures.Exposures[(int)Math.Min(exposure.GetSelected(), (uint)(exposures.Count - 1))];
            Pictures.Glare = glare.GetActive();
            Pictures.FastGpu = fastGpu.GetActive();
            Pictures.Quality = Pictures.ParseQuality(qualities[(int)Math.Min(quality.GetSelected(), (uint)(qualities.Count - 1))])
                               ?? PictureQuality.High;
            if (!Pictures.FpsFromEnvironment)
                Pictures.Fps = rates[(int)Math.Min(fps.GetSelected(), (uint)(rates.Count - 1))];
            _settings.Save();
            _shell?.ApplyGraphics();
            _session.SendAimAssist();
            _session.SendUnits();
            _session.Audio.SetOutputDevice(_settings.OutputDevice);
            ApplyAudioSettings();
            Cue(UiCue.MenuSelect);
            window.Close();
            _speech.Speak("Settings saved.", true);
        }));
        box.Append(MenuButton("Cancel", () => { Cue(UiCue.MenuBack); window.Close(); }));

        window.SetChild(box);
        window.Present();
        output.GrabFocus();
        _speech.Speak("Settings.", true);
        return window;
    }

    /// <summary>A labelled drop-down that says its value as it gains focus and as it changes.</summary>
    private static DropDown Choice(Box parent, string label, List<string> options, string current)
    {
        parent.Append(Label.New(label));
        var dd = DropDown.NewFromStrings(options.ToArray());
        int at = current.Length == 0 ? 0 : Math.Max(0, options.IndexOf(current));
        dd.SetSelected((uint)at);
        SpeakOnFocus(dd, () => $"{label}, {options[(int)Math.Min(dd.GetSelected(), (uint)(options.Count - 1))]}");
        dd.OnNotify += (_, e) =>
        {
            if (e.Pspec.GetName() == "selected")
                _speech.Speak(options[(int)Math.Min(dd.GetSelected(), (uint)(options.Count - 1))], true);
        };
        parent.Append(dd);
        return dd;
    }
}
