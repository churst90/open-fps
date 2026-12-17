using System.Text.Json;
using OpenFPS.Common;
using OpenFPS.Graphics;
using OpenFPS.Client.Core.Input;

namespace OpenFPS.Client.Core;

/// <summary>A server you have saved: where it is, and who you log in as there.</summary>
public sealed class SavedServer
{
    public string Name { get; set; } = "";
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 33288;
    public string Username { get; set; } = "";
    /// <summary>Kept only if you asked for it to be; the file is readable by you alone.</summary>
    public string Password { get; set; } = "";
    public bool RememberPassword { get; set; }
    /// <summary>The one Connect goes to.</summary>
    public bool Preferred { get; set; }

    public override string ToString()
        => $"{(Name.Length > 0 ? Name : Host)}, {Host} port {Port}{(Username.Length > 0 ? $", as {Username}" : "")}{(Preferred ? ", preferred" : "")}";
}

/// <summary>
/// Everything the client remembers between runs: interface sounds, audio devices, saved servers.
/// One file for every client head, client.json in the settings folder (<see cref="SettingsFolder"/>).
/// </summary>
public sealed class ClientSettings
{
    public bool UiSounds { get; set; } = true;
    public float UiVolume { get; set; } = 0.5f;
    /// <summary>The sounds for somebody logging in, logging out, losing connection, going away and
    /// coming back. The notices themselves are spoken either way.</summary>
    public bool PresenceSounds { get; set; } = true;
    /// <summary>Output device by name; empty is the system default.</summary>
    public string OutputDevice { get; set; } = "";
    /// <summary>Microphone by name, for voice chat; empty is the system default.</summary>
    public string InputDevice { get; set; } = "";
    public List<SavedServer> Servers { get; set; } = new();

    /// <summary>
    /// How much of the real difference in loudness reaches the mix: 1 is real life, lower squeezes loud
    /// and quiet together (HearingSettings.Compression, `/levels`). <see cref="Save"/> records the
    /// live value.
    /// </summary>
    public float LevelCompression { get; set; } = OpenFPS.Sound.Loudness.DefaultCompression;

    /// <summary>The default in force when <see cref="LevelCompression"/> was saved: a player still on it then follows
    /// the default now. Missing from files saved before it, whose default was the shipped 0.45.</summary>
    public float LevelCompressionDefault { get; set; }

    /// <summary>
    /// How loud the headphones play: dB SPL at the ears of a normal voice at arm's length as the game
    /// plays it; 62.35, the default, is as loud as life. Set by ear with `/listening`. It changes no level
    /// in the mix, only how much tone the ear model gives back (docs/EAR_MODEL.md). <see cref="Save"/>
    /// records the live value.
    /// </summary>
    public float ListeningLevelDb { get; set; } = OpenFPS.Sound.Hearing.EarModel.DefaultListeningLevelDb;

    /// <summary>Puts this file's levels and listening level into play in <paramref name="hearing"/> (the audio
    /// world's, AudioEngineFacade.Hearing), each unless the environment chose it for the run, and remembers it:
    /// <see cref="Save"/> records what is live there. Each head calls it once, after loading.</summary>
    public void ApplyHearing(OpenFPS.Sound.Hearing.HearingSettings hearing)
    {
        _hearing = hearing;
        if (!OpenFPS.Sound.Loudness.CompressionFromEnvironment)
            hearing.Compression = LevelCompression;
        if (!OpenFPS.Sound.Hearing.EarModel.ListeningFromEnvironment)
            hearing.ListeningLevelDb = ListeningLevelDb;
    }

    /// <summary>The world's hearing this copy was applied to (<see cref="ApplyHearing"/>).</summary>
    private OpenFPS.Sound.Hearing.HearingSettings? _hearing;

    /// <summary>Saying what is in front of you as you turn (N in game). See <see cref="NavigationAids"/>.</summary>
    public bool TurnNarration { get; set; } = true;
    /// <summary>The knock and the name when you walk into something (/bumps in game).</summary>
    public bool WallBumps { get; set; } = true;
    /// <summary>Walking toward a drop says its depth once (/edges in game).</summary>
    public bool EdgeWarnings { get; set; } = true;
    /// <summary>Aim assistance for shots from the hip (/aimassist in game). The server does the assisting;
    /// the client tells it this each time it enters the world.</summary>
    public bool AimAssist { get; set; } = true;
    /// <summary>The player's units, "US" or "Metric" (/units in game), US by default (Cody, 2026-11-17).
    /// What is said and read only: the engine, the wire and the maps stay SI.</summary>
    public string Units { get; set; } = "US";
    /// <summary>What comma and period step through: "Doors", "Items", "Places"... (Shift with either
    /// changes it, or /track). See <see cref="MapTracker"/>.</summary>
    public string TrackCategory { get; set; } = nameof(Core.TrackCategory.Doors);
    /// <summary>How far round you a large map is loaded: "low", "medium" or "high" (/detail in game).
    /// See <see cref="Core.WorldDetail"/>.</summary>
    public string WorldDetail { get; set; } = "medium";
    /// <summary>The driving sounds (see <see cref="DrivingCues"/>): all of them (Shift+K), and each one.</summary>
    public bool DriveCues { get; set; } = true;
    public bool DriveGuide { get; set; } = true;
    public bool DriveLineSensors { get; set; } = true;
    public bool DriveTurnClicks { get; set; } = true;
    public bool DriveBrakeCue { get; set; } = true;
    public bool DriveSpeedWarning { get; set; } = true;
    /// <summary>The world editor's direct keys (/editorkeys). Off: they are to be tried with Orca and NVDA
    /// before anybody has them on (docs/WORLD_EDITOR.md section 11.8).</summary>
    public bool EditorDirectKeys { get; set; }
    /// <summary>The world drawn in the game window (docs/GRAPHICS.md), off by default. See <see cref="Pictures"/>.</summary>
    public bool Graphics { get; set; }
    /// <summary>The game window full screen (F11 in game).</summary>
    public bool FullScreen { get; set; }
    /// <summary>What draws the pictures, "Auto", "OpenGL" or "Vulkan" (/graphics auto, opengl or vulkan), from the
    /// next time they start. See <see cref="Pictures.Backend"/>.</summary>
    public string GraphicsBackend { get; set; } = Pictures.Auto;
    /// <summary>The share of the window's pixels the pictures draw each way, in percent (/graphics scale). See
    /// <see cref="Pictures.Scale"/>.</summary>
    public int GraphicsScale { get; set; } = Pictures.DefaultScalePercent;
    /// <summary>How the pictures' exposure follows the light, "Eye", "Gentle" or "Steady" (/exposure). See
    /// <see cref="Pictures.Exposure"/>.</summary>
    public string Exposure { get; set; } = nameof(ExposureMode.Gentle);
    /// <summary>Whether bright lights wear the eye's glare (/glare). See <see cref="Pictures.Glare"/>.</summary>
    public bool Glare { get; set; } = true;
    /// <summary>OpenGL drawing on the fast graphics card when the machine has two (/graphics gpu). See
    /// <see cref="Pictures.FastGpu"/>.</summary>
    public bool GraphicsFastGpu { get; set; } = true;
    /// <summary>The most frames a second the pictures draw: 30, 60, 120, 144, 165, or 0 for no cap (/graphics fps).
    /// See <see cref="Pictures.Fps"/>.</summary>
    public int GraphicsFps { get; set; } = Pictures.DefaultFps;
    /// <summary>How much of the picture is drawn, "Low", "Medium" or "High" (/graphics quality). See
    /// <see cref="Pictures.Quality"/>.</summary>
    public string GraphicsQuality { get; set; } = nameof(PictureQuality.High);

    /// <summary>Degrees the player turns per mouse count with the pictures on; 0.07 by default, the
    /// Settings spin box's range. See <see cref="MouseLookSettings.Sensitivity"/>.</summary>
    public float MouseLookSensitivity { get; set; } = MouseLookSettings.DefaultSensitivity;

    /// <summary>Whether moving the mouse down looks up (the Settings "Invert mouse up and down"
    /// checkbox). See <see cref="MouseLookSettings.InvertY"/>.</summary>
    public bool InvertMouseY { get; set; }

    /// <summary>Puts this file's navigation aids into play. Each head calls it once, after loading.</summary>
    public void ApplyNavigationAids()
    {
        NavigationAids.TurnNarration = TurnNarration;
        EditorKeys.Enabled = EditorDirectKeys;
        NavigationAids.WallBumps = WallBumps;
        NavigationAids.EdgeWarnings = EdgeWarnings;
        NavigationAids.AimAssist = AimAssist;
        NavigationAids.Units = UnitWords.Parse(Units);
        NavigationAids.Track = MapTracker.Parse(TrackCategory) ?? Core.TrackCategory.Doors;
        MouseLookSettings.Sensitivity = MouseLookSensitivity;
        MouseLookSettings.InvertY = InvertMouseY;
        DrivingCues.Enabled = DriveCues;
        DrivingCues.Guide = DriveGuide;
        DrivingCues.LineSensors = DriveLineSensors;
        DrivingCues.TurnClicks = DriveTurnClicks;
        DrivingCues.BrakeCue = DriveBrakeCue;
        DrivingCues.SpeedWarning = DriveSpeedWarning;
        Core.WorldDetail.Level = OpenFPS.Common.StreamRadii.Named(WorldDetail) != null ? WorldDetail.Trim().ToLowerInvariant() : "medium";
        Pictures.On = Graphics;
        Pictures.FullScreen = FullScreen;
        Pictures.Backend = Pictures.ParseBackend(GraphicsBackend) ?? Pictures.Auto;
        Pictures.ScalePercent = GraphicsScale;
        Pictures.Exposure = Pictures.ParseExposure(Exposure) ?? ExposureMode.Gentle;
        Pictures.Glare = Glare;
        Pictures.FastGpu = GraphicsFastGpu;
        Pictures.Quality = Pictures.ParseQuality(GraphicsQuality) ?? PictureQuality.High;
        Pictures.Fps = Pictures.IsFrameRate(GraphicsFps) ? GraphicsFps : Pictures.DefaultFps;
        Pictures.FpsFromEnvironment = false;
        // OPENFPS_GRAPHICS_FPS, when set, makes the cap for this run alone; a number outside the setting's list is
        // taken too, since the variable is the instruments' and may be any rate at all.
        if (int.TryParse(System.Environment.GetEnvironmentVariable("OPENFPS_GRAPHICS_FPS"), out int fps) && fps >= 0)
        {
            Pictures.Fps = fps;
            Pictures.FpsFromEnvironment = true;
        }
        // OPENFPS_GRAPHICS_BACKEND=auto, vulkan or opengl chooses for this run alone, to tell a fault of one driver
        // from the scene's own.
        string? backend = Pictures.ParseBackend(System.Environment.GetEnvironmentVariable("OPENFPS_GRAPHICS_BACKEND"));
        Pictures.BackendFromEnvironment = backend != null;
        if (backend != null) Pictures.Backend = backend;
        // OPENFPS_GRAPHICS=1 (or =full) turns the pictures on for this run without touching the file:
        // ./run-gtk-client.sh graphics.
        string? asked = System.Environment.GetEnvironmentVariable("OPENFPS_GRAPHICS");
        Pictures.FromEnvironment = !string.IsNullOrEmpty(asked) && asked != "0";
        if (Pictures.FromEnvironment)
        {
            Pictures.On = true;
            Pictures.FullScreen = asked == "full";
        }
    }

    public SavedServer? Preferred => Servers.FirstOrDefault(s => s.Preferred) ?? (Servers.Count == 1 ? Servers[0] : null);

    public void SetPreferred(SavedServer server)
    {
        foreach (var s in Servers) s.Preferred = ReferenceEquals(s, server);
    }

    /// <summary>
    /// A server logged in to by hand is remembered, so Connect can go straight back: added if it is
    /// new (and preferred if it is the only one), its password kept only if asked. Saved. Each account is
    /// its own entry: a second account on a saved server is a second entry under the same name, and which
    /// one is preferred stays the player's choice.
    /// </summary>
    public void Remember(string address, string user, string pass, bool rememberPassword, string? path = null)
    {
        ServerAddress.Parse(address, out string host, out int port);
        var s = Servers.FirstOrDefault(x => x.Host == host && x.Port == port && x.Username == user);
        if (s == null)
        {
            string name = Servers.FirstOrDefault(x => x.Host == host && x.Port == port)?.Name ?? host;
            s = new SavedServer { Name = name.Length > 0 ? name : host, Host = host, Port = port, Username = user };
            Servers.Add(s);
            if (Servers.Count == 1) s.Preferred = true;
        }
        s.RememberPassword = rememberPassword;
        s.Password = rememberPassword ? pass : "";
        Save(path);
    }

    /// <summary>
    /// Updates a remembered server's password after a password change. False when no saved server with
    /// that address and username is remembering its password.
    /// </summary>
    public bool UpdateRememberedPassword(string address, string user, string password, string? path = null)
    {
        ServerAddress.Parse(address, out string host, out int port);
        var s = Servers.FirstOrDefault(x => x.Host == host && x.Port == port
            && x.Username.Equals(user.Trim(), StringComparison.OrdinalIgnoreCase));
        if (s == null || !s.RememberPassword) return false;
        s.Password = password;
        Save(path);
        return true;
    }

    // ── The file ───────────────────────────────────────────────────────────────────────────────

    public static string DefaultPath => SettingsFolder.File("client.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static ClientSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
                return FollowDefault(JsonSerializer.Deserialize<ClientSettings>(File.ReadAllText(path), Json) ?? new ClientSettings());
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Serilog.Log.Warning("Client settings at {Path} could not be read ({Error}); starting from defaults.", path, ex.Message);
        }
        return new ClientSettings();
    }

    /// <summary>A level saved at the default of its day is no choice, so it moves with the default.</summary>
    private static ClientSettings FollowDefault(ClientSettings s)
    {
        float then = s.LevelCompressionDefault > 0f ? s.LevelCompressionDefault : OpenFPS.Sound.Loudness.ShippedCompression;
        if (MathF.Abs(s.LevelCompression - then) < 0.005f) s.LevelCompression = OpenFPS.Sound.Loudness.DefaultCompression;
        return s;
    }

    /// <param name="path">The file; the player's settings file by default.</param>
    /// <param name="hearing">The world's hearing whose levels and listening level are live: the one this copy
    /// was applied to by default. With neither, this copy's own are written.</param>
    public void Save(string? path = null, OpenFPS.Sound.Hearing.HearingSettings? hearing = null)
    {
        hearing ??= _hearing;
        path ??= DefaultPath;
        // A password is written only for a server that asked to remember it.
        foreach (var s in Servers) if (!s.RememberPassword) s.Password = "";
        // What is playing, unless a run's environment chose it: that is not the player's choice.
        if (hearing != null && !OpenFPS.Sound.Loudness.CompressionFromEnvironment)
            LevelCompression = hearing.Compression;
        LevelCompressionDefault = OpenFPS.Sound.Loudness.DefaultCompression;
        if (hearing != null && !OpenFPS.Sound.Hearing.EarModel.ListeningFromEnvironment)
            ListeningLevelDb = hearing.ListeningLevelDb;
        // ...and the navigation aids as they are now: a key in game turns them, not this copy.
        TurnNarration = NavigationAids.TurnNarration;
        EditorDirectKeys = EditorKeys.Enabled;
        WallBumps = NavigationAids.WallBumps;
        EdgeWarnings = NavigationAids.EdgeWarnings;
        AimAssist = NavigationAids.AimAssist;
        Units = NavigationAids.Units == UnitSystem.US ? "US" : "Metric";
        TrackCategory = NavigationAids.Track.ToString();
        DriveCues = DrivingCues.Enabled;
        DriveGuide = DrivingCues.Guide;
        DriveLineSensors = DrivingCues.LineSensors;
        DriveTurnClicks = DrivingCues.TurnClicks;
        DriveBrakeCue = DrivingCues.BrakeCue;
        DriveSpeedWarning = DrivingCues.SpeedWarning;
        WorldDetail = Core.WorldDetail.Level;
        if (!Pictures.FromEnvironment)
        {
            Graphics = Pictures.On;
            FullScreen = Pictures.FullScreen;
        }
        if (!Pictures.BackendFromEnvironment) GraphicsBackend = Pictures.Backend;
        GraphicsScale = Pictures.ScalePercent;
        Exposure = Pictures.Exposure.ToString();
        Glare = Pictures.Glare;
        GraphicsFastGpu = Pictures.FastGpu;
        GraphicsQuality = Pictures.Quality.ToString();
        MouseLookSensitivity = MouseLookSettings.Sensitivity;
        InvertMouseY = MouseLookSettings.InvertY;
        // The run's cap is not the player's choice when the environment chose it.
        if (!Pictures.FpsFromEnvironment) GraphicsFps = Pictures.Fps;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
        if (!OperatingSystem.IsWindows())
            try { File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch (IOException) { }
    }
}

/// <summary>
/// The live switches for the navigation aids, which a key or a command flips. Static: a head
/// keeps its own copy of <see cref="ClientSettings"/> for the run, and the live value is what
/// <see cref="ClientSettings.Save"/> must write, whoever saves.
/// </summary>
public static class NavigationAids
{
    /// <summary>Say what is ahead once the heading settles after a turn.</summary>
    public static bool TurnNarration { get; set; } = true;
    /// <summary>A knock and the thing's name when you walk into it.</summary>
    public static bool WallBumps { get; set; } = true;
    /// <summary>Walking toward a drop: how far it is, said once (/edges).</summary>
    public static bool EdgeWarnings { get; set; } = true;
    /// <summary>Aim assistance for shots from the hip, which the server applies: see /aimassist.</summary>
    public static bool AimAssist { get; set; } = true;
    /// <summary>The player's units for what is said and read. Metric in code, unlike the settings file's US:
    /// a client's ApplyNavigationAids puts the file's choice into play, while tests and the stored
    /// spoken-line replays, which never load a settings file, keep the words they were recorded with.</summary>
    public static UnitSystem Units { get; set; } = UnitSystem.Metric;
    /// <summary>The kind of thing comma and period step through.</summary>
    public static TrackCategory Track { get; set; } = TrackCategory.Doors;
}

/// <summary>
/// How far round the player a map streamed in tiles is loaded (docs/WORLD_STREAMING.md): everything to
/// 150, 300 or 500 metres, and the ground, roads and building shells to 500, 800 or 1,200. Sent with each
/// map request, and to the server when /detail changes it. Static for the same reason as
/// <see cref="NavigationAids"/>.
/// </summary>
public static class WorldDetail
{
    /// <summary>"low", "medium" or "high".</summary>
    public static string Level { get; set; } = "medium";

    public static OpenFPS.Common.StreamRadii Radii => OpenFPS.Common.StreamRadii.Named(Level) ?? OpenFPS.Common.StreamRadii.Default;
}

/// <summary>The picture qualities the setting takes, cheapest first, as the Settings dialogs list them.</summary>
public enum PictureQuality { Low, Medium, High }

/// <summary>
/// The live switches for the pictures (docs/GRAPHICS.md section 4), which the settings, F11 and /graphics turn.
/// Static for the same reason as <see cref="NavigationAids"/>.
/// </summary>
public static class Pictures
{
    /// <summary>The world drawn in the game window.</summary>
    public static bool On { get; set; }
    /// <summary>The game window full screen.</summary>
    public static bool FullScreen { get; set; }
    /// <summary>
    /// Why the pictures could not start or stopped, this run, or null. They are not tried again until the player
    /// turns them on again, and the setting itself is kept: a missing driver today is not a choice to save.
    /// </summary>
    public static string? Failed { get; set; }

    /// <summary>Whether OPENFPS_GRAPHICS chose the switches for this run, so they are not saved.</summary>
    public static bool FromEnvironment { get; set; }

    /// <summary>The three names <see cref="Backend"/> takes, as said and saved.</summary>
    public const string Auto = "Auto", OpenGL = "OpenGL", Vulkan = "Vulkan";

    /// <summary>
    /// What draws the pictures the next time they start: Auto by default (Cody, 2026-12-16), which chooses Vulkan
    /// on a machine with a discrete card and OpenGL on integrated graphics only (<see cref="GraphicsCards"/>).
    /// Vulkan was the default from 2026-12-13 to then, since its driver thread keeps up at night where OpenGL's
    /// falls behind; an explicit OpenGL or Vulkan still wins. Whichever is chosen, the other is tried if it cannot
    /// start (<see cref="OpenFPS.Graphics.Renderer.FellBack"/>).
    /// </summary>
    public static string Backend { get; set; } = Auto;

    /// <summary>Whether OPENFPS_GRAPHICS_BACKEND chose <see cref="Backend"/> for this run, so it is not saved.</summary>
    public static bool BackendFromEnvironment { get; set; }

    /// <summary>"auto", "opengl" or "vulkan" in any case, as its name, or null.</summary>
    public static string? ParseBackend(string? word) => word?.Trim().ToLowerInvariant() switch
    {
        "auto" => Auto,
        "opengl" => OpenGL,
        "vulkan" => Vulkan,
        _ => null,
    };

    private static readonly object AutoLock = new();
    private static string? _autoBackend, _autoReason;

    /// <summary>The backend <see cref="Backend"/> resolves to: the setting itself when OpenGL or Vulkan, else Auto's
    /// choice, found once per run at the pictures' start and kept.</summary>
    public static string ResolvedBackend
    {
        get
        {
            if (Backend != Auto) return Backend == Vulkan ? Vulkan : OpenGL;
            lock (AutoLock) return ResolveAutoLocked();
        }
    }

    /// <summary>The setting and, for Auto, what it resolved to, in plain words: "Auto, Vulkan on the discrete card".</summary>
    public static string BackendText
    {
        get
        {
            if (Backend != Auto) return Backend;
            lock (AutoLock)
            {
                ResolveAutoLocked();
                return $"Auto, {_autoReason}";
            }
        }
    }

    private static string ResolveAutoLocked()
    {
        if (_autoBackend is { } known) return known;
        var cards = GraphicsCards.Read();
        string backend = GraphicsCards.Decide(cards);
        _autoReason = GraphicsCards.Explain(cards);
        _autoBackend = backend;
        Serilog.Log.Information("Graphics: Auto chooses {Backend} ({Why}); cards: {Cards}.", backend, _autoReason,
            GraphicsCards.Summarize(cards));
        return backend;
    }

    /// <summary>For tests: forget Auto's choice so a made-up machine's cards are read again.</summary>
    internal static void ForgetAutoForTest()
    {
        lock (AutoLock) { _autoBackend = null; _autoReason = null; }
    }

    /// <summary>The renderer's number for the resolved backend: Auto gives Vulkan on a discrete card, else OpenGL.</summary>
    public static int RendererBackend => ResolvedBackend == Vulkan ? OpenFPS.Graphics.Renderer.Vulkan : OpenFPS.Graphics.Renderer.OpenGL;

    /// <summary>
    /// The share of the window's pixels drawn each way, in percent, scaled up to fill the window. 75 by default: on
    /// the RTX 5070 laptop at 2560 by 1600 a city frame took 41 ms at every pixel, 31 at 75 and 24 at 50 (the
    /// lab's --picture frames=60, read-back included), and 75 is hard to tell from every pixel.
    /// </summary>
    public const int DefaultScalePercent = 75;

    /// <summary>The fewest and most <see cref="ScalePercent"/> takes.</summary>
    public const int LowestScalePercent = 25, HighestScalePercent = 100;

    private static volatile int _scalePercent = DefaultScalePercent;

    /// <summary>The render scale in percent, kept between the lowest and highest; the pictures take a change at
    /// their next frame.</summary>
    public static int ScalePercent
    {
        get => _scalePercent;
        set => _scalePercent = Math.Clamp(value, LowestScalePercent, HighestScalePercent);
    }

    /// <summary><see cref="ScalePercent"/> as the share the renderer takes.</summary>
    public static float Scale => ScalePercent / 100f;

    /// <summary>Whether a head should be drawing now.</summary>
    public static bool Wanted => On && Failed == null;

    /// <summary>How the exposure follows the light, Gentle by default; the pictures take a change at their next
    /// tick.</summary>
    public static ExposureMode Exposure { get; set; } = ExposureMode.Gentle;

    /// <summary>Whether bright lights wear the eye's glare, a soft halo; on by default, taken at the next frame.</summary>
    public static bool Glare { get; set; } = true;

    /// <summary>The light terms taken out of the pictures (/lights), to see which one draws what; taken at the next frame,
    /// never saved.</summary>
    public static LightParts Without { get; set; }

    /// <summary>
    /// Whether OpenGL draws on the fast graphics card when there are two, from the next time the pictures start. On
    /// by default: on the RTX 5070 laptop the system's OpenGL used the Radeon 890M, a frame of Main Street took
    /// 26 to 28 ms there and 14 to 17 on the 5070 (12-11). Only NVIDIA's offload is asked for, and only where its
    /// driver is installed; Vulkan chooses its own device, the 5070 first.
    /// </summary>
    public static bool FastGpu { get; set; } = true;

    /// <summary>The frame caps the setting takes, no limit last, as the Settings dialogs list them.</summary>
    public static readonly int[] FrameRates = { 30, 60, 120, 144, 165, 0 };

    /// <summary>The default cap: the pictures drew at most 60 a second before the setting existed.</summary>
    public const int DefaultFps = 60;

    /// <summary>Whether a number is one the setting takes; 0 is no cap.</summary>
    public static bool IsFrameRate(int fps) => fps == 0 || Array.IndexOf(FrameRates, fps) >= 0;

    private static volatile int _fps = DefaultFps;

    /// <summary>The most frames a second the pictures draw, 0 for as many as the display takes, taken at their next
    /// frame. A command or a Settings dialog writes it on another thread and the render thread reads it whole.</summary>
    public static int Fps { get => _fps; set => _fps = value >= 0 ? value : DefaultFps; }

    /// <summary>Whether OPENFPS_GRAPHICS_FPS chose <see cref="Fps"/> for this run, so the file keeps the player's
    /// number and the setting says the variable's figure when asked.</summary>
    public static bool FpsFromEnvironment { get; set; }

    /// <summary>The three picture qualities in the order the Settings dialogs list them.</summary>
    public static readonly PictureQuality[] Qualities = { PictureQuality.Low, PictureQuality.Medium, PictureQuality.High };

    private static volatile PictureQuality _quality = PictureQuality.High;

    /// <summary>How much of the picture is drawn, taken at the next frame. A command or a Settings dialog writes it on
    /// another thread and the render thread reads it whole.</summary>
    public static PictureQuality Quality { get => _quality; set => _quality = value; }

    /// <summary>"low", "medium" or "high" in any case, or null.</summary>
    public static PictureQuality? ParseQuality(string? word) => word?.Trim().ToLowerInvariant() switch
    {
        "low" => PictureQuality.Low,
        "medium" => PictureQuality.Medium,
        "high" => PictureQuality.High,
        _ => null,
    };

    /// <summary>
    /// The knobs one quality sets: how many of the drawn lamps (<see cref="LampField.Drawn"/>) keep a shadow map, the
    /// sun's shadow map size and cascades and how far they reach, screen-space ambient occlusion at today's 0.5 m and
    /// quality 1, and whether the car beams cast shadows.
    /// </summary>
    public readonly record struct QualityKnobs(int ShadowedLamps, uint SunShadowMap, uint SunCascades, float SunFarMetres,
                                               bool AmbientOcclusion, bool CarBeamShadows);

    /// <summary>
    /// What each quality sets, in one table, and why. High is the picture drawn before the setting existed, value for
    /// value. Medium and Low are first guesses for a card short of 60, not yet measured on one.
    /// </summary>
    public static readonly (PictureQuality Quality, QualityKnobs Knobs, string Why)[] QualityTable =
    {
        // Every drawn lamp keeps its map, the sun's defaults (Scene.SunShadows' 2048 over 4 cascades to 80 m), ambient
        // occlusion at its defaults and the beams' shadows on: today's picture by construction.
        (PictureQuality.High, new(LampField.Drawn, 2048, 4, 80f, true, true),
         "today's picture, value for value"),
        // Six lamps: the lamps' maps were measured at about two thirds of a night frame, and the rest still light.
        // A smaller sun: 2 cascades to 60 m; ambient occlusion and the beams' shadows stay as High.
        (PictureQuality.Medium, new(6, 2048, 2, 60f, true, false),
         "six shadowed lamps and no beam shadows, a shorter sun"),
        // None: the lamps still light, only the shadow pass goes. One small sun cascade, and no ambient occlusion
        // (1 to 2 ms) or beam shadows.
        (PictureQuality.Low, new(0, 1024, 1, 40f, false, false),
         "no lamp or beam shadows, one small sun cascade, no ambient occlusion"),
    };

    /// <summary>The knobs <paramref name="quality"/> sets, from <see cref="QualityTable"/>.</summary>
    public static QualityKnobs Knobs(PictureQuality quality)
    {
        foreach (var row in QualityTable)
            if (row.Quality == quality) return row.Knobs;
        return QualityTable[^1].Knobs;
    }

    /// <summary>What <paramref name="quality"/> draws, as the command says it.</summary>
    public static string Describe(PictureQuality quality)
    {
        var k = Knobs(quality);
        string lamps = k.ShadowedLamps == 0 ? "no shadowed lamps" : $"{k.ShadowedLamps} shadowed lamps";
        string cascades = k.SunCascades == 1 ? "1 cascade" : $"{k.SunCascades} cascades";
        string ao = k.AmbientOcclusion ? "ambient occlusion" : "no ambient occlusion";
        string beams = k.CarBeamShadows ? "the car beams' shadows" : "no car beam shadows";
        return $"{quality}: {lamps}, the sun's {cascades} to {k.SunFarMetres:0} m at {k.SunShadowMap} texels, {ao}, {beams}";
    }

    /// <summary>The three exposure settings in the order the Settings dialogs list them.</summary>
    public static readonly ExposureMode[] Exposures = { ExposureMode.Gentle, ExposureMode.Steady, ExposureMode.Eye };

    /// <summary>"eye", "gentle" or "steady" in any case, or null.</summary>
    public static ExposureMode? ParseExposure(string? word)
        => word?.Trim().ToLowerInvariant() switch
        {
            "eye" => ExposureMode.Eye,
            "gentle" => ExposureMode.Gentle,
            "steady" => ExposureMode.Steady,
            _ => null,
        };

    /// <summary>What each exposure setting does, as said and shown.</summary>
    public static string Describe(ExposureMode mode) => mode switch
    {
        ExposureMode.Eye => "Eye: brightens and darkens quickly with where you look, as an eye does",
        ExposureMode.Steady => "Steady: set by the time of day and the place, never by where you look",
        _ => "Gentle: follows the light slowly, and half as far when you look out of a door",
    };
}

/// <summary>"host:port" as typed into a connect form or saved, with the defaults filled in.</summary>
public static class ServerAddress
{
    public const string DefaultHost = "127.0.0.1";
    public const int DefaultPort = 33288;

    public static void Parse(string address, out string host, out int port)
    {
        host = DefaultHost; port = DefaultPort;
        var parts = (address ?? "").Trim().Split(':');
        if (parts.Length >= 1 && parts[0].Length > 0) host = parts[0];
        if (parts.Length >= 2 && int.TryParse(parts[1], out int p)) port = p;
    }
}

/// <summary>The terms the pictures' light is made of, each of which /lights can take out to find what a picture's
/// fault comes from.</summary>
[Flags]
public enum LightParts
{
    None = 0,
    /// <summary>The eye's local adaptation, which lifts a dark field and lowers a bright one.</summary>
    Adapt = 1,
    /// <summary>The sky's light: its cube, the ambient light and reflections every face takes by its open share.</summary>
    Sky = 2,
    /// <summary>The light under cover and beside it: the floors' bounce and the town's hidden sky.</summary>
    Cover = 4,
    /// <summary>The street and room lamps.</summary>
    Lamps = 8,
    /// <summary>The sun or the moon, whichever is the light.</summary>
    Moon = 16,
    /// <summary>The fires' glow, and their flames and smoke with it.</summary>
    Fires = 32,
    /// <summary>The vehicles' beams and flashes.</summary>
    Cars = 64,
    All = Adapt | Sky | Cover | Lamps | Moon | Fires | Cars,
}
