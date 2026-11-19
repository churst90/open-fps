using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Networking;
using OpenFPS.Server.OneWorld;
using OpenFPS.Server.Services;

namespace OpenFPS.Server.Core;

/// <summary>
/// Maps of your own: /map new, public, private, invite, uninvite, /maps and /join. Every player's. On a
/// map you own you build, spawn, move yourself and save as staff do anywhere (<see cref="Permissions.OnOwnMap"/>).
/// </summary>
public partial class CommandHandler
{
    private const string MapUsage =
        "Usage: /map on its own says where you are; /map new NAME, /map public, /map private, "
        + "/map invite PLAYER, /map uninvite PLAYER, /map editor add PLAYER, /map editor remove PLAYER. "
        + "/maps lists the maps you can go to, /maps mine your own.";

    private void HandleMap(UserSession session, string[] args, Action<IMessage> reply)
    {
        string sub = args.Length > 0 ? args[0].ToLowerInvariant() : "";
        switch (sub)
        {
            case "":
            case "info":
                Say(reply, DescribeMap(session, session.CurrentMapId));
                return;

            case "new":
            case "create":
            {
                if (args.Length < 2) { Say(reply, "Usage: /map new NAME. A name is 2 to 24 lower-case letters, digits, '_' or '-', starting with a letter."); return; }
                string id = args[1].ToLowerInvariant();
                if (!MapTemplates.IsValidId(id))
                { Say(reply, "A map name is 2 to 24 lower-case letters, digits, '_' or '-', starting with a letter."); return; }
                var mine = _maps.OwnedBy(session.Username);
                if (mine.Count >= MapManager.MaxMapsPerOwner)
                { Say(reply, $"You have {mine.Count} maps, the most one person may have: {string.Join(", ", mine)}."); return; }
                int made = _maps.LoadedMapIds.Count(m => _maps.TryGetMapData(m, out var d) && !string.IsNullOrWhiteSpace(d.OwnerId));
                if (made >= MapManager.MaxPlayerMaps)
                { Say(reply, "This server has as many player maps as it can hold."); return; }
                if (!_maps.CreateMap(MapTemplates.Flat(id, session.Username), out string error))
                { Say(reply, $"Could not make the map: {error}."); return; }
                string ground = session.Units == UnitSystem.US ? $"{UnitWords.Distance(100f, UnitSystem.US)} square" : "a hundred metres square";
                Say(reply, $"Made your map {id}: flat ground {ground}, private, yours to build on. Travelling there.");
                _server.MoveToMap(session, id, reply);
                return;
            }

            case "public":
            case "private":
            {
                string mapId = args.Length > 1 ? args[1] : session.CurrentMapId;
                if (!TryManageMap(session, mapId, reply, out var data)) return;
                bool open = sub == "public";
                if (data.IsPublic == open) { Say(reply, $"{data.Id} is already {sub}."); return; }
                data.IsPublic = open;
                _maps.RecordAccess(data.Id);
                Say(reply, open ? $"{data.Id} is public: anybody may come in."
                                : $"{data.Id} is private: only you and the people you invite may come in.");
                return;
            }

            case "invite":
            case "uninvite":
            {
                if (args.Length < 2) { Say(reply, $"Usage: /map {sub} PLAYER"); return; }
                string mapId = args.Length > 2 ? args[2] : session.CurrentMapId;
                if (!TryManageMap(session, mapId, reply, out var data)) return;
                if (!TryFindUser(args[1], out var username, out _)) { Say(reply, $"There is no player called {args[1]}."); return; }
                bool invite = sub == "invite";
                int at = data.Invited.FindIndex(n => n.Equals(username, StringComparison.OrdinalIgnoreCase));
                if (invite)
                {
                    if (username.Equals(data.OwnerId, StringComparison.OrdinalIgnoreCase)) { Say(reply, $"{data.Id} is {username}'s own map."); return; }
                    if (at >= 0) { Say(reply, $"{username} is already invited to {data.Id}."); return; }
                    data.Invited.Add(username);
                }
                else
                {
                    if (at < 0) { Say(reply, $"{username} is not invited to {data.Id}."); return; }
                    data.Invited.RemoveAt(at);
                }
                _maps.RecordAccess(data.Id);
                if (OnlineSession(username) is { } online && online != session)
                    _server.SendToSession(online, new TextEvent
                    {
                        Text = invite ? $"{session.Username} invited you to the map {data.Id}. /join {data.Id} goes there."
                                      : $"{session.Username} took back your invitation to the map {data.Id}.",
                    });
                Say(reply, invite ? $"{username} may come into {data.Id}." + (data.IsPublic ? " It is public, so anybody may anyway." : "")
                                  : $"{username} is no longer invited to {data.Id}.");
                return;
            }

            // Who may edit the map with the world editor (docs/WORLD_EDITOR.md): the owner names them.
            case "editor":
            case "editors":
            {
                string action = args.Length > 1 ? args[1].ToLowerInvariant() : "";
                if (action is not ("add" or "remove"))
                {
                    if (!_maps.TryGetMapData(session.CurrentMapId, out var here)) { Say(reply, $"Map '{session.CurrentMapId}' is not loaded."); return; }
                    Say(reply, here.Editors.Count == 0
                        ? $"Nobody besides its owner edits {here.Id}. /map editor add PLAYER asks somebody to."
                        : $"Editors of {here.Id}: {string.Join(", ", here.Editors)}.");
                    return;
                }
                if (args.Length < 3) { Say(reply, $"Usage: /map editor {action} PLAYER"); return; }
                string mapId = args.Length > 3 ? args[3] : session.CurrentMapId;
                if (!TryManageMap(session, mapId, reply, out var data)) return;
                if (!TryFindUser(args[2], out var username, out _)) { Say(reply, $"There is no player called {args[2]}."); return; }
                int at = data.Editors.FindIndex(n => n.Equals(username, StringComparison.OrdinalIgnoreCase));
                bool add = action == "add";
                if (add)
                {
                    if (username.Equals(data.OwnerId, StringComparison.OrdinalIgnoreCase)) { Say(reply, $"{data.Id} is {username}'s own map."); return; }
                    if (at >= 0) { Say(reply, $"{username} already edits {data.Id}."); return; }
                    data.Editors.Add(username);
                    // An editor has to be able to come in.
                    if (!data.Invited.Any(n => n.Equals(username, StringComparison.OrdinalIgnoreCase))) data.Invited.Add(username);
                }
                else
                {
                    if (at < 0) { Say(reply, $"{username} does not edit {data.Id}."); return; }
                    data.Editors.RemoveAt(at);
                }
                _maps.RecordAccess(data.Id);
                if (OnlineSession(username) is { } online && online != session)
                    _server.SendToSession(online, new TextEvent
                    {
                        Text = add ? $"{session.Username} asked you to edit the map {data.Id}. On it, F12 opens the world editor."
                                   : $"{session.Username} took back your editing of the map {data.Id}.",
                    });
                Say(reply, add ? $"{username} may edit {data.Id} with the world editor." : $"{username} no longer edits {data.Id}.");
                return;
            }

            default:
                Say(reply, MapUsage);
                return;
        }
    }

    /// <summary>/maps: the maps you can go to. /maps mine: the ones you own, and who may come in.</summary>
    private void HandleMaps(UserSession session, string[] args, Action<IMessage> reply)
    {
        if (args.Length > 0 && args[0].Equals("mine", StringComparison.OrdinalIgnoreCase))
        {
            var mine = _maps.OwnedBy(session.Username);
            if (mine.Count == 0) { Say(reply, "You have no maps. /map new NAME makes one."); return; }
            Say(reply, "Your maps: " + string.Join("; ", mine.Select(id =>
            {
                _maps.TryGetMapData(id, out var d);
                string who = d.Invited.Count == 0 ? "" : $", invited: {string.Join(", ", d.Invited)}";
                return $"{id}, {(d.IsPublic ? "public" : "private")}{who}";
            })) + ".");
            return;
        }
        var enterable = _maps.LoadedMapIds.Where(id => DiscoveryService.CanEnter(_maps, id, session))
                                          .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                                          .Select(id =>
                                          {
                                              _maps.TryGetMapData(id, out var d);
                                              string owner = string.IsNullOrWhiteSpace(d.OwnerId) ? ""
                                                  : d.OwnerId.Equals(session.Username, StringComparison.OrdinalIgnoreCase) ? ", yours" : $", {d.OwnerId}'s";
                                              return $"{d.DisplayName}{owner}{(d.IsPublic ? "" : ", private")}";
                                          });
        Say(reply, "Maps you can go to: " + string.Join("; ", enterable) + ". /join MAP goes there.");
    }

    /// <summary>"You are on cody-yard, your map, private. Invited: sean." What /map says on its own.</summary>
    private string DescribeMap(UserSession session, string mapId)
    {
        if (_server.World is { } world && world.TryGetFrame(mapId, out var frame))
        {
            // Where, not which map: a frame of the world is the world (Cody, 2026-10-08: places by name;
            // builders also get the grid square).
            var at = session.Entity != Entity.Null && _maps.TryGetMap(mapId, out var w, out _, out _, out _) && w.IsAlive(session.Entity)
                ? w.Get<OpenFPS.Common.Components.Transform>(session.Entity).Position : default;
            string square = session.Can(Permissions.Edit) || session.Can(Permissions.MapsAny)
                ? $" Grid square {frame.WorldKeyOf(OpenFPS.Geometry.TileKey.Of(at, (float)WorldTileKey.TileMetres))}." : "";
            return $"You are in {world.Describe(frame, at, session.Units)}.{square}";
        }
        if (!_maps.TryGetMapData(mapId, out var d)) return $"Map '{mapId}' is not loaded.";
        bool mine = _maps.IsOwner(mapId, session.Username);
        string owner = mine ? "your map" : string.IsNullOrWhiteSpace(d.OwnerId) ? "a map of the server's" : $"{d.OwnerId}'s map";
        string invited = (mine || session.Can(Permissions.MapsAny)) && d.Invited.Count > 0 ? $" Invited: {string.Join(", ", d.Invited)}." : "";
        string build = mine ? " You can build, spawn, move and save here." : "";
        return $"You are on {d.DisplayName}, {owner}, {(d.IsPublic ? "public" : "private")}.{invited}{build}";
    }

    /// <summary>A map whose access this session may change: their own, or any with maps-any.</summary>
    private bool TryManageMap(UserSession session, string mapId, Action<IMessage> reply, out OpenFPS.Server.Repositories.MapData data)
    {
        string? id = _maps.LoadedMapIds.FirstOrDefault(m => m.Equals(mapId, StringComparison.OrdinalIgnoreCase));
        if (id == null || !_maps.TryGetMapData(id, out data!))
        {
            data = null!;
            Say(reply, $"There is no map called {mapId}.");
            return false;
        }
        if (!_maps.IsOwner(id, session.Username) && !session.Can(Permissions.MapsAny))
        {
            Say(reply, $"{id} is not yours.");
            return false;
        }
        return true;
    }

    /// <summary>
    /// /join world PLACE: arrive at a place in the one world (docs/WORLD_STREAMING.md, stage 2). A place by
    /// name ("magnolia"), an address ("address 1042 Belmont Ave SW, Albany, OR"), or for builders a
    /// latitude and longitude. The world is built there the first time anyone goes.
    /// </summary>
    private void HandleJoinWorld(UserSession session, string[] args, Action<IMessage> reply)
    {
        if (_server.World is not { } world) { Say(reply, "The world is not open on this server."); return; }
        var places = string.Join("; ", world.Places.Select(p => p.Name));
        if (args.Length == 0)
        {
            Say(reply, $"Places in the world: {places}. /join world PLACE, or /join world address STREET, TOWN, STATE.");
            return;
        }
        void Tell(string text) => _server.SendToSession(session, new TextEvent { Text = text });
        if (args[0].Equals("address", StringComparison.OrdinalIgnoreCase))
        {
            string address = string.Join(" ", args.Skip(1));
            if (address.Length < 5) { Say(reply, "Usage: /join world address STREET, TOWN, STATE."); return; }
            Say(reply, $"Looking up {address}.");
            _ = Task.Run(async () =>
            {
                WorldPlace? found = null;
                string? error = null;
                try { found = await OpenFPS.Server.OneWorld.Geocoder.FindAsync(address); }
                catch (Exception ex) { error = ex.Message; }
                _server.EnqueueCommand(() =>
                {
                    if (error != null) Tell("The address could not be looked up just now. Try again.");
                    else if (found == null) Tell($"No address matches {address}.");
                    else world.Arrive(session, found, Tell);
                });
            });
            return;
        }
        var place = world.FindPlace(string.Join(" ", args));
        if (place == null) { Say(reply, $"There is no place called {string.Join(" ", args)} in the world. Places: {places}."); return; }
        // Coordinates are for builders; everybody else goes by name (Cody, 2026-10-08).
        if (!world.Places.Contains(place) && !session.Can(Permissions.Edit) && !session.Can(Permissions.MapsAny))
        {
            Say(reply, $"Places in the world: {places}.");
            return;
        }
        Say(reply, $"Going to {place.Name}.");
        world.Arrive(session, place, Tell);
    }

    /// <summary>/join MAP: another loaded map, if it is public, yours, or you are staff.</summary>
    private void HandleJoin(UserSession session, string[] args, Action<IMessage> reply)
    {
        var enterable = _maps.LoadedMapIds.Where(id => OpenFPS.Server.Services.DiscoveryService.CanEnter(_maps, id, session))
                                          .OrderBy(id => id, StringComparer.OrdinalIgnoreCase).Select(_maps.DisplayName).ToList();
        if (args.Length < 1) { Say(reply, $"Usage: /join [map], or /join world [place]. Maps: {string.Join(", ", enterable)}."); return; }

        // By id or by the listed name, which may be several words ("/join magnolia tx").
        string said = string.Join(" ", args);
        var words = said.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words[0].Equals("world", StringComparison.OrdinalIgnoreCase))
        {
            HandleJoinWorld(session, words.Skip(1).ToArray(), reply);
            return;
        }
        string? mapId = _maps.ResolveMapId(said) ?? _maps.ResolveMapId(args[0]);
        if (mapId == null)
        {
            Say(reply, $"There is no map called {said}. Maps: {string.Join(", ", enterable)}.");
            return;
        }
        string named = _maps.DisplayName(mapId);
        if (!OpenFPS.Server.Services.DiscoveryService.CanEnter(_maps, mapId, session))
        {
            Say(reply, $"{named} is private.");
            return;
        }
        if (mapId.Equals(session.CurrentMapId, StringComparison.OrdinalIgnoreCase) && session.Entity != Entity.Null)
        {
            Say(reply, $"You are already on {named}.");
            return;
        }
        _server.MoveToMap(session, mapId, reply);
    }
}
