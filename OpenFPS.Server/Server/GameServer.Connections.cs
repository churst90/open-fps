// Connections, login, sessions and leaving: handlers, logins, kick, disconnect and body teardown.
using System.Numerics;
using LiteNetLib;
using Serilog;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Server.Core;
using OpenFPS.Server.Systems;
using static OpenFPS.Common.PhysicsConstants;

namespace OpenFPS.Server;

public partial class GameServer
{
    /// <summary>Sends to a session over whichever transport it has: a MUD session has no UDP peer.</summary>
    public void SendToSession(UserSession session, IMessage message, DeliveryMethod delivery = DeliveryMethod.ReliableOrdered,
                              byte channel = 0)
    {
        Sent?.Invoke(session, message);
        var peer = _network.GetPeer(session.ConnectionId);
        if (peer != null) { _network.SendMessage(peer, message, delivery, channel); return; }
        _mudGateway?.TrySend(session.ConnectionId, message);
    }

    /// <summary>
    /// The remote address of a connection, whichever transport it is on: what the rate limits count
    /// and what the admin's commands show. A reconnecting attacker cannot cycle it for free.
    /// </summary>
    public string RemoteAddressOf(int connectionId)
    {
        var peer = _network.GetPeer(connectionId);
        if (peer != null) return peer.Address?.ToString() ?? $"peer:{connectionId}";
        return _mudGateway?.GetRemoteAddress(connectionId) ?? $"conn:{connectionId}";
    }

    /// <summary>One-way latency in milliseconds for a UDP session; null for a MUD session.</summary>
    public int? PingOf(int connectionId) => _network.PingOf(connectionId);

    /// <summary>When a connection was opened, by either transport; null if it is not open.</summary>
    public DateTime? ConnectedSince(int connectionId)
        => _network.ConnectedSince(connectionId) ?? _mudGateway?.ConnectedSince(connectionId);

    /// <summary>Open connections, by either transport, that have not logged in.</summary>
    public List<(int Id, string Transport, string Address, DateTime SinceUtc)> PendingConnections()
    {
        var list = new List<(int, string, string, DateTime)>();
        foreach (var (id, since) in _network.Connections())
            if (!HasSession(id)) list.Add((id, "UDP", RemoteAddressOf(id), since));
        if (_mudGateway != null)
            foreach (var (id, since) in _mudGateway.Connections())
                if (!HasSession(id)) list.Add((id, "MUD", RemoteAddressOf(id), since));
        list.Sort((a, b) => a.Item4.CompareTo(b.Item4));
        return list;
    }

    /// <summary>
    /// Marks a session as doing something, which is what /sessions reports as idle time and what
    /// ends being away. Called for what a player does, not for what their client sends on its own.
    /// </summary>
    private void Touch(int connectionId)
    {
        if (!_sessions.TryGetSession(connectionId, out var s)) return;
        s.LastActivityUtc = DateTime.UtcNow;
        s.Away = false;
        // Only queued when there is something to say: this runs for every input frame that moves.
        if (s.AnnouncedAway) EnqueueCommand(() => UpdatePresence(s, DateTime.UtcNow));
    }

    /// <summary>An input already processed or older than one queued: a late or repeated packet.</summary>
    public static bool IsStaleInput(UserSession s, ClientInputUpdate req)
        => req.SequenceId <= Math.Max(s.LastProcessedSequenceId, s.LastQueuedSequenceId);

    /// <summary>Queues an input; true when the queue was full and its oldest went to make room. Bounded:
    /// MovementSystem spends real time, not queue depth, so a flood gains nothing, and the newest is where
    /// the player's keys are now.</summary>
    public static bool QueueInput(UserSession s, ClientInputUpdate req)
    {
        bool dropped = false;
        if (s.InputQueue.Count >= MaxQueuedInputs)
        {
            s.InputQueue.TryDequeue(out _);
            s.DroppedInputs++;
            dropped = true;
        }
        s.InputQueue.Enqueue(req);
        s.LastQueuedSequenceId = req.SequenceId;
        return dropped;
    }

    private void RegisterHandlers()
    {
        _dispatcher.RegisterHandler<LoginRequest>(HandleLogin);
        _dispatcher.RegisterHandler<RegisterRequest>(HandleRegister);
        _dispatcher.RegisterHandler<ChangePasswordRequest>(HandleChangePassword);
        _dispatcher.RegisterHandler<LogoutRequest>((id, req, reply) => LogOut(id));
        _dispatcher.RegisterHandler<MapDataRequest>((id, req, reply) => {
            var peer = _network.GetPeer(id);
            if (peer != null) HandleMapDataRequest(peer, req);
        });
        _dispatcher.RegisterHandler<ClientInputUpdate>((id, req, reply) => {
            if (!_sessions.TryGetSession(id, out var s)) return;
            if (IsStaleInput(s, req)) return;
            // A client sends input every frame whether or not anyone is at the keys; only input that
            // asks for something counts as the player being there.
            if (req.MoveDirection != Vector3.Zero || req.LookDelta != Vector2.Zero || req.Jump) Touch(id);
            if (QueueInput(s, req))
            {
                _healthDroppedInputs++;
                _dispatcher.Limits.Abuse.Note(s.Username, "input", $"input queue full; dropping inputs ({s.DroppedInputs} so far)");
            }
        });
        _dispatcher.RegisterHandler<TextCommand>((id, req, reply) => {
            // No UDP peer lookup: a MUD session has none, and the guard would drop its every command.
            if (req.Command.TrimStart('/').Equals("ready", StringComparison.OrdinalIgnoreCase)) HandlePlayerReady(id);
            else _commands.HandleTextCommand(id, req, reply);
        });
        // A shot through a scope carries its own aim; see ScopedShot.
        _dispatcher.RegisterHandler<ScopedShot>((id, req, reply) => {
            if (!_sessions.TryGetSession(id, out var shooter)) return;
            Touch(id);
            _commands.Combat.FireScoped(shooter, req, reply);
        });
        _dispatcher.RegisterHandler<ChatMessage>((id, req, reply) => {
            if (!_sessions.TryGetSession(id, out var sess)) return;
            Touch(id);
            Chat(sess, req.Text, req.Channel is ChatChannel.All or ChatChannel.Team ? req.Channel : ChatChannel.Map);
        });
        _dispatcher.RegisterHandler<InventoryRequest>((id, req, reply) => {
            if (!_sessions.TryGetSession(id, out var sess)) return;
            Touch(id);
            EnqueueCommand(() => reply(_hands.List(sess)));
        });
        // G: the server decides what is in reach, takes the one thing or the chosen one, or answers with a
        // short list. The client only shows the list (docs/OPEN_WORLD.md 4.2).
        _dispatcher.RegisterHandler<ReachRequest>((id, req, reply) => {
            if (!_sessions.TryGetSession(id, out var sess)) return;
            Touch(id);
            EnqueueCommand(() =>
            {
                var options = _hands.ListInReach(sess, req.SelectedEntityId, out string message);
                if (options != null) reply(new ReachList { Options = options });
                else reply(new TextEvent { Text = message });
            });
        });
        // The audio camera's place, held to the rules the client moves it by; nothing goes back.
        _dispatcher.RegisterHandler<CameraPlace>((id, req, reply) => {
            if (!_sessions.TryGetSession(id, out var sess)) return;
            Touch(id);
            EnqueueCommand(() => _camera.Accept(sess, req));
        });
        _dispatcher.RegisterHandler<ReachTake>((id, req, reply) => {
            if (!_sessions.TryGetSession(id, out var sess)) return;
            Touch(id);
            EnqueueCommand(() =>
            {
                _hands.TakeOption(sess, req.Kind, req.EntityId, req.Product, out string message);
                reply(new TextEvent { Text = message });
            });
        });
        // Mesh assets a client's definitions name and it has not got (docs/GEOMETRY.md 4.4): read only, so
        // answered off the game loop.
        _dispatcher.RegisterHandler<MeshAssetRequest>((id, req, reply) => {
            if (!_sessions.TryGetSession(id, out _)) return;
            reply(MeshAssetBatch.Answer(req, OpenFPS.Geometry.MeshLibrary.Shared));
        });
        _dispatcher.RegisterHandler<InteractRequest>((id, req, reply) => {
            var peer = _network.GetPeer(id);
            Touch(id);
            if (peer != null) HandleInteract(peer, req);
        });
        _dispatcher.RegisterHandler<VoiceData>((id, req, reply) => {
            if (!_sessions.TryGetSession(id, out var senderSession)) return;
            // The sender is the session, not the packet's SenderId: listeners place the voice at that
            // entity, and a forged id would put your words in somebody else's mouth.
            if (senderSession.Entity == Entity.Null || req.OpusData.Length > MaxVoiceBytes) return;
            req.SenderId = senderSession.Entity.Id;
            Touch(id);
            // Relayed to everyone else on the same map who can hear a normal voice, at once; each listener
            // places it at the sender. The frame is written once for all of them and one flush sends the pass.
            int relayed = 0;
            if (_maps.TryGetMap(senderSession.CurrentMapId, out var world, out _, out _, out _)
                && world.IsAlive(senderSession.Entity))
            {
                Vector3 sourceEar = world.Get<Transform>(senderSession.Entity).Position
                                  + new Vector3(0f, PedestrianSpeech.EarHeight, 0f);
                var hearing = HearingFor(senderSession.CurrentMapId);
                _voicePeers.Clear();
                foreach (var s in _sessions.GetAllSessions())
                {
                    if (s.ConnectionId == id) continue;
                    if (s.CurrentMapId != senderSession.CurrentMapId) continue;
                    if (s.Entity == Entity.Null || !world.IsAlive(s.Entity)) continue;
                    var peer = _network.GetPeer(s.ConnectionId);
                    if (peer == null) continue;
                    Vector3 listenerEar = world.Get<Transform>(s.Entity).Position
                                        + new Vector3(0f, PedestrianSpeech.EarHeight, 0f);
                    if (!Perception.VoiceAudible(hearing, senderSession.Entity.Id, sourceEar, listenerEar)) continue;
                    _voicePeers.Add(peer);
                }
                if (_voicePeers.Count > 0)
                {
                    _network.SendMessageToPeers(req, _voicePeers, LiteNetLib.DeliveryMethod.Unreliable);
                    _network.Flush();
                    relayed = _voicePeers.Count;
                }
            }
            NoteVoice(senderSession, req.OpusData.Length, relayed);
        });
    }

    private void NoteVoice(UserSession sender, int bytes, int relayedTo)
    {
        var now = DateTime.UtcNow;
        var t = _voiceTally.TryGetValue(sender.Username, out var had) ? had : (0, 0L, 0, now);
        t = (t.Item1 + 1, t.Item2 + bytes, relayedTo, t.Item4);
        if ((now - t.Item4).TotalSeconds >= 10)
        {
            double seconds = Math.Max(1, (now - t.Item4).TotalSeconds);
            Log.Information("Voice: {User} sent {Frames} frames ({Kbps:F0} kbit/s) on {Map}, relayed to {Players} player(s).",
                            sender.Username, t.Item1, t.Item2 * 8 / seconds / 1000, sender.CurrentMapId, relayedTo);
            t = (0, 0L, relayedTo, now);
        }
        _voiceTally[sender.Username] = t;
    }

    private void HandleLogin(int connectionId, LoginRequest request, Action<IMessage> reply)
        => _ = Login(connectionId, request, reply);

    /// <summary>
    /// A login, from either transport. The cheap refusals happen here; the password is checked on the
    /// thread pool (bcrypt on the tick thread stalled the world a tenth of a second a login), and the
    /// session is made on the tick thread. The task completes once that last step is queued.
    /// </summary>
    internal Task Login(int connectionId, LoginRequest request, Action<IMessage> reply)
    {
        if (_sessions.TryGetSession(connectionId, out var already))
        {
            // Replacing a live session here left its body in the world with nobody attached.
            reply(new LoginResponse { Success = false, Message = $"You are already logged in as {already.Username}." });
            return Task.CompletedTask;
        }

        string address = RemoteAddressOf(connectionId);
        if (!_auth.Admit(address))
        {
            reply(new LoginResponse { Success = false, Message = AuthService.TooManyAttempts });
            return Task.CompletedTask;
        }

        // A client built from a different OpenFPS.Common misreads every message after this one and
        // spawns into nonsense, so refuse it by name. The MUD gateway speaks text and has no contract.
        var peer = _network.GetPeer(connectionId);
        if (peer != null && request.Build != WireContract.Hash)
        {
            string theirs = request.Build.Length > 0 ? AuthService.ForLog(request.Build) : "an older one";
            Log.Warning("Login REFUSED for user '{User}' on connection {Id}: client build {Client}, server build {Server}.",
                AuthService.ForLog(request.Username), connectionId, theirs, WireContract.Hash);
            reply(new LoginResponse { Success = false, Message =
                $"This client does not match the server. Your build is {theirs}, the server's is {WireContract.Hash}. Get the client built from the same version as the server." });
            return Task.CompletedTask;
        }

        if (Interlocked.Increment(ref _pendingLogins) > MaxPendingLogins)
        {
            Interlocked.Decrement(ref _pendingLogins);
            Log.Warning("Login from {Address} refused: {Max} logins already being checked.", address, MaxPendingLogins);
            reply(new LoginResponse { Success = false, Message = "The server is busy. Try again in a few seconds." });
            return Task.CompletedTask;
        }

        string username = request.Username ?? "", password = request.Password ?? "", newPassword = request.NewPassword ?? "";
        return Task.Run(() => _auth.Check(address, username, password, newPassword)).ContinueWith(checking =>
        {
            Interlocked.Decrement(ref _pendingLogins);
            AuthOutcome outcome;
            if (checking.IsCompletedSuccessfully) outcome = checking.Result;
            else
            {
                Log.Error(checking.Exception, "Login check for {Address} failed.", address);
                outcome = new AuthOutcome(false, "The server could not check that login. Try again.");
            }
            EnqueueCommand(() => FinishLogin(connectionId, peer, address, outcome, reply));
        }, TaskScheduler.Default);
    }

    /// <summary>The tick-thread half of a login: the session, the takeover, and the map.</summary>
    private void FinishLogin(int connectionId, NetPeer? peer, string address, AuthOutcome outcome, Action<IMessage> reply)
    {
        // The connection may have gone while its password was being checked; a UDP id may even have
        // been handed to somebody else.
        bool gone = peer != null
            ? !ReferenceEquals(_network.GetPeer(connectionId), peer)
            : _mudGateway != null && !_mudGateway.IsMudConnection(connectionId);
        if (gone) { Log.Information("Login for connection {Id} finished after it closed; dropped.", connectionId); return; }

        if (!outcome.Success)
        {
            reply(new LoginResponse { Success = false, Message = outcome.Message, NewPasswordNeeded = outcome.NewPasswordNeeded });
            return;
        }
        if (_sessions.TryGetSession(connectionId, out var already))
        {
            // Two logins sent on one connection before either finished.
            reply(new LoginResponse { Success = false, Message = $"You are already logged in as {already.Username}." });
            return;
        }

        var user = outcome.User!;

        // One session per account, the newest winning: LiteNetLib takes seconds to notice a dropped
        // connection, and two bodies with one name confuse every command that finds a player by name.
        bool replacing = false;
        foreach (var old in _sessions.GetAllSessions()
                     .Where(s => s.Username.Equals(user.Username, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            EndSession(old, "Your account has logged in from somewhere else, so this session has been closed.");
            // Now and not when the queue gets to it: the old body's place and things go into the store
            // before this login reads them back out. The queued despawn then finds no body.
            LeaveWorld(old);
            replacing = true;
        }

        var now = DateTime.UtcNow;
        var session = new UserSession
        {
            ConnectionId = connectionId,
            Username = user.Username,
            Role = user.Role,
            Grants = OpenFPS.Server.Core.Permissions.Parse(user.Permissions),
            CustomRole = user.CustomRole is { } custom && Roles.Exists(custom) ? custom : "",
            RolePermissions = Roles.PermissionsOf(user.CustomRole),
            IsTextClient = peer == null,
            // Where a new player lands: the map that claims IsDefault, not the one named "default".
            CurrentMapId = _maps.DefaultMapId,
            RemoteAddress = address,
            LoggedInUtc = now,
            LastActivityUtc = now,
        };
        // Back where they left from: the map now, the place when the body is made (HandlePlayerReady).
        // Read here on the tick thread, not from the record the password check fetched: a body of this
        // account leaving in between has written a newer one.
        if (_store != null)
        {
            session.Saved = _store.Load(user.Username);
            session.CurrentMapId = _store.LandingMap(session, session.Saved, session.CurrentMapId);
        }
        _sessions.AddSession(connectionId, session);
        _maps.Arrived(session.CurrentMapId);

        Log.Information("User {User} authenticated ({Transport}) from {Address}, landing on map '{Map}'.",
                        user.Username, peer == null ? "MUD" : "UDP", address, session.CurrentMapId);
        // Taking over your own session is not arriving: no notice.
        if (!replacing) AnnouncePresence(session, PresenceKind.LoggedIn);

        reply(new LoginResponse
        {
            Success = true,
            Message = "Authenticated",
            Username = user.Username,
            Role = user.Role
        });

        // A text client has no geometry to load — it goes straight to 'ready'.
        if (peer == null)
        {
            reply(new TextEvent { Text = "Type 'ready' to enter the world, then 'scan' to look around." });
            return;
        }

        // Left in the world: back to the same spot, through the loading screen, or the landing map if it
        // cannot be built in time.
        if (World != null && session.Saved?.Map is { } left && session.Saved.PlaceOn(left) is { } saved
            && OpenFPS.Server.OneWorld.WorldMaps.WhereSaved(left, new Vector3(saved.X, saved.Y, saved.Z), (float)(World.BaseYOf(left) ?? 0)) is { } spot)
        {
            Log.Information("{User} left in the world at {Frame}; arriving there again.", session.Username, left);
            // Under the height they left at if the frame's base is known; on top of whatever is there if not.
            World.ArriveAt(session, World.NearestPlace(spot.Zone, spot.North, spot.Easting, spot.Northing), spot.Zone, spot.North,
                           spot.Easting, spot.Northing, World.BaseYOf(left) is null ? null : spot.OverSea, LoginToWorldTimeout,
                           text => SendToSession(session, new TextEvent { Text = text }), () => SendManifest(session));
            return;
        }

        SendManifest(session);
    }

    /// <summary>Leaving on purpose: the clean-up of a dropped connection, now rather than at the timeout,
    /// so everyone is told they logged out rather than lost the connection.</summary>
    internal void LogOut(int connectionId)
    {
        if (!_sessions.TryRemoveSession(connectionId, out var s)) return;
        Log.Information("Peer {Id} ({User}) logged out.", connectionId, s.Username);
        AnnouncePresence(s, PresenceKind.LoggedOut);
        DespawnSession(s);
        _network.Disconnect(connectionId);
        _mudGateway?.Disconnect(connectionId);
    }

    /// <summary>A moderator's /kick: the session ends as a duplicate login does, with the reason said,
    /// and everyone else is told that they were removed but not why.</summary>
    public void Kick(UserSession session, string reason)
        => EndSession(session, reason, $"{session.Username} was removed from the server.");

    /// <summary>
    /// Ends a session from the server's side: tells the player why, takes their body out as a disconnect
    /// does, and closes the connection (whose own disconnect event then finds no session). Everyone else
    /// hears the notice if there is one; a session replaced by a new login has none.
    /// </summary>
    private void EndSession(UserSession session, string reason, string? notice = null)
    {
        if (!_sessions.TryRemoveSession(session.ConnectionId, out _)) return;
        Log.Information("Session {Id} ({User}) ended by the server: {Reason}", session.ConnectionId, session.Username, reason);
        SendToSession(session, new TextEvent { Text = reason });
        if (notice != null) AnnouncePresence(session, PresenceKind.LoggedOut, notice);
        DespawnSession(session);
        _network.Disconnect(session.ConnectionId);
        _mudGateway?.Disconnect(session.ConnectionId);
    }

    /// <summary>Closes connections, by either transport, open for <see cref="LoginTimeout"/> without
    /// logging in.</summary>
    private void CloseConnectionsThatNeverLoggedIn()
    {
        var now = DateTime.UtcNow;
        foreach (int id in StaleUnauthenticated(_network.Connections(), HasSession, now))
        {
            Log.Information("Closing UDP connection {Id} from {Address}: no login within {Seconds} s.",
                            id, RemoteAddressOf(id), LoginTimeout.TotalSeconds);
            _network.Disconnect(id);
        }
        if (_mudGateway == null) return;
        foreach (int id in StaleUnauthenticated(_mudGateway.Connections(), HasSession, now))
        {
            Log.Information("Closing MUD connection {Id} from {Address}: no login within {Seconds} s.",
                            id, RemoteAddressOf(id), LoginTimeout.TotalSeconds);
            _mudGateway.Disconnect(id, "No login within two minutes. Goodbye.");
        }
    }

    private bool HasSession(int connectionId) => _sessions.TryGetSession(connectionId, out _);

    /// <summary>The connections opened longer than <see cref="LoginTimeout"/> ago that have no session.</summary>
    public static List<int> StaleUnauthenticated(IEnumerable<(int Id, DateTime SinceUtc)> connections,
                                                 Func<int, bool> hasSession, DateTime nowUtc)
        => connections.Where(c => nowUtc - c.SinceUtc > LoginTimeout && !hasSession(c.Id)).Select(c => c.Id).ToList();

    /// <summary>A telnet connection closed: how a text player leaves, so it is announced as logging out.</summary>
    internal void HandleMudDisconnected(int connectionId)
    {
        if (!_sessions.TryRemoveSession(connectionId, out var s)) return;
        Log.Information("MUD session {Id} ({User}) ended.", connectionId, s.Username);
        AnnouncePresence(s, PresenceKind.LoggedOut);
        DespawnSession(s);
    }

    private void HandlePeerDisconnected(NetPeer peer, DisconnectInfo info)
        => PeerDisconnected(peer.Id, info.Reason);

    /// <summary>A UDP connection ended without a logout first. Split out so a test can drive it.</summary>
    internal void PeerDisconnected(int connectionId, DisconnectReason reason)
    {
        if (!_sessions.TryRemoveSession(connectionId, out var s)) return;
        Log.Information("Peer {Id} ({User}) disconnected: {Reason}", connectionId, s.Username, reason);
        AnnouncePresence(s, PresenceFor(reason));
        DespawnSession(s);
    }

    /// <summary>What a dropped connection tells everyone: a client that closed its own connection left on
    /// purpose; anything else is a lost connection, and that player is probably on their way back.</summary>
    internal static PresenceKind PresenceFor(DisconnectReason reason)
        => reason is DisconnectReason.RemoteConnectionClose or DisconnectReason.DisconnectPeerCalled
            ? PresenceKind.LoggedOut
            : PresenceKind.WentOffline;

    /// <summary>Takes a disconnected session's body out of the world, on the tick thread. Queued even with no
    /// body yet: a 'ready' queued just before the disconnect spawns one first.</summary>
    internal void DespawnSession(UserSession session)
    {
        _commandBuffer.Enqueue(() => LeaveWorld(session));
    }

    /// <summary>
    /// Takes a session's body off its map: out of any seat, stored with its place, health and things
    /// (PlayerStore), destroyed and announced as gone. On the tick thread. Every way of leaving comes
    /// through here, so a player comes back the same way whichever it was.
    ///
    /// The seat and the things go first, while there is a body: destroyed while carrying, the things kept
    /// a holder that no longer exists and a parent id Arch would reuse. What the store will not keep is
    /// put down where the body stood. Unannounced, every other client keeps the corpse forever.
    /// </summary>
    private void LeaveWorld(UserSession session)
    {
        var body = session.Entity;
        string mapId = session.CurrentMapId;
        // A reload in progress does not follow anybody to another map.
        _commands?.Combat.Forget(session);
        if (body != Entity.Null && _maps.TryGetMap(mapId, out var world, out _, out _, out _))
        {
            if (world.IsAlive(body))
            {
                // Leaving the map is not a request: a moving vehicle or shut doors do not refuse it.
                // Without the seat service (a test rig), unseated where they sit.
                if (world.Has<OccupantComponent>(body) && (_seats == null || !_seats.Exit(session, out _, leavingWorld: true)))
                    CompositeService.Disembark(world, body);
                // Whatever the store will not keep is put down.
                if (_store != null && _maps.TryGetMap(mapId, out _, out _, out _, out var lookup))
                    foreach (int gone in _store.Leave(session, mapId, world, body, lookup))
                        BroadcastEntityRemoved(mapId, gone);
                _hands?.Drop(session, "all", out _);
            }
            session.Entity = Entity.Null;
            _maps.DestroyEntity(mapId, body);
            BroadcastEntityRemoved(mapId, body.Id);
        }
        session.Entity = Entity.Null;
    }

    private void HandleChangePassword(int connectionId, ChangePasswordRequest request, Action<IMessage> reply)
        => _ = ChangePassword(connectionId, request, reply);

    /// <summary>A logged-in player's password change: the old password is checked on the pool with the
    /// login's limits (bcrypt never on the tick thread), and the answer carries the reason in words.</summary>
    internal Task ChangePassword(int connectionId, ChangePasswordRequest request, Action<IMessage> reply)
    {
        if (!_sessions.TryGetSession(connectionId, out var session))
        {
            reply(new ChangePasswordResponse { Success = false, Message = "You are not logged in." });
            return Task.CompletedTask;
        }
        string address = session.RemoteAddress.Length > 0 ? session.RemoteAddress : RemoteAddressOf(connectionId);
        if (!_auth.Admit(address))
        {
            reply(new ChangePasswordResponse { Success = false, Message = AuthService.TooManyAttempts });
            return Task.CompletedTask;
        }
        if (Interlocked.Increment(ref _pendingLogins) > MaxPendingLogins)
        {
            Interlocked.Decrement(ref _pendingLogins);
            reply(new ChangePasswordResponse { Success = false, Message = "The server is busy. Try again in a few seconds." });
            return Task.CompletedTask;
        }

        string username = session.Username;
        string oldPassword = request.OldPassword ?? "", newPassword = request.NewPassword ?? "";
        return Task.Run(() => _auth.CheckChangePassword(address, username, oldPassword, newPassword)).ContinueWith(checking =>
        {
            Interlocked.Decrement(ref _pendingLogins);
            AuthOutcome outcome;
            if (checking.IsCompletedSuccessfully) outcome = checking.Result;
            else
            {
                Log.Error(checking.Exception, "Password change check for user '{User}' failed.", username);
                outcome = new AuthOutcome(false, "The server could not change that password. Try again.");
            }
            EnqueueCommand(() => reply(new ChangePasswordResponse { Success = outcome.Success, Message = outcome.Message }));
        }, TaskScheduler.Default);
    }

    private void HandleRegister(int connectionId, RegisterRequest request, Action<IMessage> reply)
        => _ = Register(connectionId, request, reply);

    /// <summary>
    /// Creating an account: the same limits as a login, the account rules, and a limit of its own on
    /// how many accounts one address may make. Hashed off the tick thread like a login.
    /// </summary>
    internal Task Register(int connectionId, RegisterRequest request, Action<IMessage> reply)
    {
        if (_sessions.TryGetSession(connectionId, out _))
        {
            reply(new RegisterResponse { Success = false, Message = "Log out before creating another account." });
            return Task.CompletedTask;
        }
        string address = RemoteAddressOf(connectionId);
        if (!_auth.Admit(address))
        {
            reply(new RegisterResponse { Success = false, Message = AuthService.TooManyAttempts });
            return Task.CompletedTask;
        }
        if (Interlocked.Increment(ref _pendingLogins) > MaxPendingLogins)
        {
            Interlocked.Decrement(ref _pendingLogins);
            reply(new RegisterResponse { Success = false, Message = "The server is busy. Try again in a few seconds." });
            return Task.CompletedTask;
        }

        string username = request.Username ?? "", password = request.Password ?? "";
        return Task.Run(() => _auth.CheckRegistration(address, username, password)).ContinueWith(checking =>
        {
            Interlocked.Decrement(ref _pendingLogins);
            var outcome = checking.IsCompletedSuccessfully
                ? checking.Result
                : new AuthOutcome(false, "The server could not create that account. Try again.");
            if (checking.IsFaulted) Log.Error(checking.Exception, "Registration check for {Address} failed.", address);
            // A duplicate username must not be told its account was created.
            EnqueueCommand(() => reply(new RegisterResponse { Success = outcome.Success, Message = outcome.Message }));
        }, TaskScheduler.Default);
    }
}
