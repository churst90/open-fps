// Chat, presence and lines told to players.
using System.Numerics;
using Serilog;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;

namespace OpenFPS.Server;

public partial class GameServer
{
    /// <summary>
    /// Somebody saying something: to their own map, which is what plain typing does, or to everyone
    /// on the server with /all. Private messages and the server's own announcements go elsewhere.
    /// </summary>
    public void Chat(UserSession from, string text, ChatChannel channel)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (from.MutedUntilUtc > DateTime.UtcNow)
        {
            int minutes = (int)Math.Ceiling((from.MutedUntilUtc - DateTime.UtcNow).TotalMinutes);
            SendToSession(from, new TextEvent { Text = $"You are muted for {minutes} more minute{(minutes == 1 ? "" : "s")}." });
            return;
        }
        // To your team: everyone in it who is on, on whatever map they are, and nobody else.
        TeamRepository.Team? team = null;
        if (channel == ChatChannel.Team && (team = Teams?.TeamOf(from.Username)) == null)
        {
            SendToSession(from, new TextEvent { Text = "You are not in a team." });
            return;
        }
        Log.Information("[CHAT {Channel}] {User}: {Text}", channel, from.Username, text);
        var line = ChatFrom(from, text, channel);
        var to = channel switch
        {
            ChatChannel.All => _sessions.GetAllSessions(),
            ChatChannel.Team => _sessions.GetAllSessions().Where(s => team!.Has(s.Username)),
            _ => _sessions.GetSessionsInMap(from.CurrentMapId),
        };
        foreach (var s in to) SendToSession(s, line);
    }

    /// <summary>
    /// A player's line as everybody gets it: their name, their team and their role's title, which each
    /// client puts together ("admin [Mafia] Owner: hello"). A team line leaves the team out: everybody
    /// hearing it is in it.
    /// </summary>
    public ChatMessage ChatFrom(UserSession from, string text, ChatChannel channel) => new()
    {
        Sender = from.Username, Text = text, Channel = channel,
        FromStaff = OpenFPS.Server.Core.Permissions.IsStaff(from.Role),
        Team = channel == ChatChannel.Team ? "" : Teams?.NameOf(from.Username) ?? "",
        Title = OpenFPS.Server.Core.Permissions.ChatTitle(from.Role, from.CustomRole),
    };

    /// <summary>The server speaking to everyone: an announcement, sent as "Server".</summary>
    public void Announce(string text, bool fromStaff)
    {
        var line = new ChatMessage { Sender = "Server", Text = text, Channel = ChatChannel.Server, FromStaff = fromStaff };
        foreach (var s in _sessions.GetAllSessions()) SendToSession(s, line);
    }

    /// <summary>
    /// Tells everyone else on the server that somebody came, went, or is away: a line on the All
    /// channel, marked as a presence notice so each client can play its own sound for it, or not.
    /// Not sent to the person it is about, who knows already and is told in their own words.
    /// </summary>
    internal void AnnouncePresence(UserSession who, PresenceKind kind, string? text = null)
    {
        text ??= PresenceText(who.Username, kind);
        Log.Information("[PRESENCE] {Text}", text);
        var line = new ChatMessage { Sender = who.Username, Text = text, Channel = ChatChannel.All, Presence = kind };
        foreach (var s in _sessions.GetAllSessions())
            if (s != who) SendToSession(s, line);
    }

    /// <summary>The words of a presence notice.</summary>
    public static string PresenceText(string name, PresenceKind kind) => kind switch
    {
        PresenceKind.LoggedIn => $"{name} is online.",
        PresenceKind.LoggedOut => $"{name} logged out.",
        PresenceKind.WentOffline => $"{name} lost connection.",
        PresenceKind.Away => $"{name} is away.",
        PresenceKind.Back => $"{name} is back.",
        _ => name,
    };

    /// <summary>
    /// Says a change between away and here, once. Called after anything that can change it: a
    /// command, /afk, activity after being away. And once a second for the players who have gone
    /// quiet, since doing nothing has no event of its own. On the tick thread.
    /// </summary>
    internal void UpdatePresence(UserSession s, DateTime nowUtc)
    {
        // A session that has gone is not away; it is gone, and was announced as such.
        if (!_sessions.TryGetSession(s.ConnectionId, out var current) || current != s) return;
        bool away = s.IsAway(nowUtc);
        if (away == s.AnnouncedAway) return;
        s.AnnouncedAway = away;
        AnnouncePresence(s, away ? PresenceKind.Away : PresenceKind.Back);
    }

    internal void UpdatePresenceForAll(DateTime nowUtc)
    {
        foreach (var s in _sessions.GetAllSessions()) UpdatePresence(s, nowUtc);
    }

    /// <summary>Says a line to the player whose body this is, if they are connected.</summary>
    private void TellPerson(World world, Entity person, string text)
    {
        if (world.IsAlive(person) && world.Has<PlayerComponent>(person)
            && _sessions.TryGetSession(world.Get<PlayerComponent>(person).ConnectionId, out var session))
            SendToSession(session, new TextEvent { Text = text });
    }

    /// <summary>Says a line to every connected player within a distance of a point.</summary>
    private void TellNear(World world, Vector3 at, float metres, string text)
    {
        var near = new List<int>();
        world.Query(new QueryDescription().WithAll<Transform, PlayerComponent>(), (ref Transform t, ref PlayerComponent p) =>
        {
            if (Vector3.DistanceSquared(t.Position, at) <= metres * metres) near.Add(p.ConnectionId);
        });
        foreach (int connection in near)
            if (_sessions.TryGetSession(connection, out var session))
                SendToSession(session, new TextEvent { Text = text });
    }

    /// <summary>Says something to whoever is driving a vehicle, if a player is.</summary>
    private void TellDriver(World world, int rootId, string text)
    {
        var q = new QueryDescription().WithAll<OccupantComponent, PlayerComponent>();
        int connection = -1;
        world.Query(in q, (ref OccupantComponent o, ref PlayerComponent p) =>
        {
            if (o.RootEntityId == rootId && o.Controls) connection = p.ConnectionId;
        });
        if (connection >= 0 && _sessions.TryGetSession(connection, out var session))
            SendToSession(session, new TextEvent { Text = text });
    }
}
