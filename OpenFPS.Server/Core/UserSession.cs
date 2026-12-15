using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using System.Numerics;

namespace OpenFPS.Server.Core;

/// <summary>A logged-in connection: who it is, where their body is, and what they have been sent.</summary>
public class UserSession
{
    public int ConnectionId { get; set; }
    public string Username { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Player;
    /// <summary>Single permissions given to this account on top of its role (/grant). See Permissions.</summary>
    public HashSet<string> Grants { get; set; } = new();
    /// <summary>Chat refused until then (/mute). Not kept past the session.</summary>
    public DateTime MutedUntilUtc { get; set; } = DateTime.MinValue;
    /// <summary>A role an administrator made, on top of Player (RoleRepository), and what it allows.</summary>
    public string CustomRole { get; set; } = "";
    public HashSet<string> RolePermissions { get; set; } = new();
    public bool Can(string permission) => Permissions.Has(Role, Grants, permission) || RolePermissions.Contains(permission);
    public string CurrentMapId { get; set; } = "default";

    /// <summary>
    /// Where this player's next body on a map is to stand, instead of where they last were on it: a
    /// teleport to another map (CommandHandler's /tp) sets it before the map change, and the spawn takes
    /// it once. <c>Teleported</c> says the arrival is a teleporter's, so its arrival is heard.
    /// </summary>
    public (string MapId, Vector3 At, bool Teleported)? ArriveAt { get; set; }
    public Entity Entity { get; set; } = Entity.Null;
    public long LastProcessedSequenceId { get; set; } = -1;

    /// <summary>Where this player's audio camera is, when it is up and the server has accepted the place
    /// (CameraRules); null at home. Nothing reads it back to the client.</summary>
    public System.Numerics.Vector3? CameraAt { get; set; }

    /// <summary>Which way the camera faces, radians; meaningful while <see cref="CameraAt"/> is set.</summary>
    public float CameraYaw { get; set; }

    /// <summary>
    /// Entities this client has been sent a definition for: one not in here gets its definition before
    /// any state that references it, and one removed from the world is announced and struck off.
    /// </summary>
    public HashSet<int> KnownEntities { get; } = new();

    /// <summary>
    /// The dynamic entities inside this client's area of interest at the last broadcast; anything that
    /// drops out is announced as removed. Static geometry is not tracked here: evicting a distant wall
    /// would change how the world sounds (a streamed map's tiles are <see cref="Tiles"/>' to send and take).
    /// </summary>
    public HashSet<int> VisibleDynamicEntities { get; } = new();

    /// <summary>On a map streamed in tiles, which tiles this client has and what it is still owed
    /// (TileStreamer). Empty on a map sent whole.</summary>
    public TileInterest Tiles { get; } = new();

    /// <summary>What this client was last sent about each moving thing, so a thing at rest is not sent
    /// again every tick (<see cref="RestingStates"/>).</summary>
    public Dictionary<int, SentState> SentStates { get; } = new();

    /// <summary>Whether far moving things go to this client less often (<see cref="OpenFPS.Common.Networking.DistantMotion"/>).
    /// From <see cref="RestingStates.DistantLessOften"/>; an instrument turns it off for one client to compare.</summary>
    public bool DistantLessOften { get; set; } = RestingStates.DistantLessOften;

    /// <summary>The last StatsUpdate this client was sent; another goes only when it would differ.</summary>
    public StatsUpdate? LastStats { get; set; }

    public ClientInputUpdate LastInput { get; set; } = new();
    public System.Collections.Concurrent.ConcurrentQueue<ClientInputUpdate> InputQueue { get; } = new();

    /// <summary>True for a MUD (telnet) session: no UDP peer, so no state stream and no voice.</summary>
    public bool IsTextClient { get; set; }

    /// <summary>Aim assistance for a shot from the hip (CombatService.Assist): on unless the player turns
    /// it off. The client sends its saved choice when it enters the world, and /aimassist changes it.</summary>
    public bool AimAssist { get; set; } = true;

    /// <summary>The units this session's own sentences use (/units). Metric in code, unlike the client's
    /// settings file default: the client always says its choice when it enters the world, and a text
    /// player who says nothing keeps the words the server has always used.</summary>
    public UnitSystem Units { get; set; } = UnitSystem.Metric;

    /// <summary>Where the connection came from, as the transport reported it at login.</summary>
    public string RemoteAddress { get; set; } = "";

    /// <summary>When this session logged in.</summary>
    public DateTime LoggedInUtc { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// The last time the player did something: moved, looked, typed, spoke, used something. Input the
    /// client sends with nobody at the keys does not count.
    /// </summary>
    public DateTime LastActivityUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Set by /afk, cleared by the next thing the player does.</summary>
    public bool Away { get; set; }

    /// <summary>Idle this long and a profile says so, and everyone is told you are away.</summary>
    public static readonly TimeSpan IdleAfter = TimeSpan.FromMinutes(5);

    /// <summary>Away by /afk, or by having done nothing for <see cref="IdleAfter"/>.</summary>
    public bool IsAway(DateTime nowUtc) => Away || nowUtc - LastActivityUtc >= IdleAfter;

    /// <summary>
    /// Whether everyone was last told this player is away. Kept apart from <see cref="IsAway"/> so
    /// that each change is announced once: an idle player is away every second after the fifth
    /// minute, and must not be said to be away every second.
    /// </summary>
    public bool AnnouncedAway { get; set; }

    /// <summary>"online", "away", or "idle for N minutes" — what other players are told.</summary>
    public string Status(DateTime nowUtc)
    {
        if (Away) return "away";
        var idle = nowUtc - LastActivityUtc;
        if (idle < IdleAfter) return "online";
        int minutes = (int)idle.TotalMinutes;
        return $"idle for {minutes} minute{(minutes == 1 ? "" : "s")}";
    }

    /// <summary>
    /// Simulated seconds this player is still owed. Each tick grants one tick's worth (capped),
    /// and every input consumes what it claims — so a client cannot buy extra distance by sending
    /// inputs faster than real time, however large a DeltaTime it forges.
    /// </summary>
    public float InputBudget { get; set; }

    /// <summary>Seconds of input time owed for ticks the server dropped when it fell behind. The player's
    /// keys were down through them; without it a dropped tick stayed in the queue as latency for good.</summary>
    public float InputCredit { get; set; }

    /// <summary>When this player was last written to the store; the autosave takes the longest unsaved first.</summary>
    public DateTime StoredAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>The newest input queued, so a late or repeated packet is not queued behind it.</summary>
    public long LastQueuedSequenceId { get; set; } = -1;

    /// <summary>A manifest has been sent and its map data not yet asked for. One asking per manifest.</summary>
    public bool AwaitingMapData { get; set; }

    /// <summary>Inputs discarded because the queue was full — flood diagnostics.</summary>
    public long DroppedInputs { get; set; }

    /// <summary>
    /// This player's memory of where the floor was: the ground probe runs once per input, and several
    /// inputs in one tick barely move. See <see cref="OpenFPS.Common.GroundProbeMemo"/>.
    /// </summary>
    public OpenFPS.Common.GroundProbeMemo GroundProbe;

    /// <summary>
    /// Set once this session has had its first spawn and the message of the day with it. A change of
    /// map spawns you again, and the MOTD must not come round a second time.
    /// </summary>
    public bool Welcomed { get; set; }

    /// <summary>
    /// What the server keeps about this player between visits (where they were on each map, health,
    /// stats), read at login and written each time their body leaves the world (PlayerStore). Null
    /// until read; a test rig that never logs in leaves it so.
    /// </summary>
    public PlayerState? Saved { get; set; }

    /// <summary>Where this player is building and what they have put there. Not kept: a build cursor is
    /// a place you are working, like a caret, and goes when you do.</summary>
    public BuildSession Build { get; } = new();
}
