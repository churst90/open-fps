using OpenFPS.Geometry;
using System.Buffers;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using LiteNetLib;
using MemoryPack;
using OpenFPS.Common.Networking;
using Serilog;

namespace OpenFPS.Server.Core;

/// <summary>The UDP side: LiteNetLib peers, admission limits, received messages queued for the tick, and sends.</summary>
public class NetworkService : INetEventListener
{
    private NetManager _netManager = null!;
    private readonly ConcurrentQueue<(NetPeer peer, IMessage message)> _incomingMessages = new();

    /// <summary>
    /// The largest message a client may send. The biggest a client sends in play is a voice packet,
    /// which is one unreliable datagram; LiteNetLib reassembles reliable messages of almost any size,
    /// and anything over this is dropped before it is deserialised.
    /// </summary>
    public const int MaxMessageBytes = 16 * 1024;
    /// <summary>Connections from one address (an IPv6 /64) at once. A household behind one router
    /// fits; a script opening hundreds does not.</summary>
    public const int MaxPeersPerAddress = 4;
    /// <summary>Connections at once, all addresses together.</summary>
    public const int MaxPeers = 200;
    /// <summary>Map data and tile streaming travel on their own reliable channel so a lost map packet
    /// cannot hold up chat, moves or new entities on the default channel.</summary>
    public const byte MapStreamChannel = 1;

    private readonly ConcurrentDictionary<int, DateTime> _connectedAt = new();
    private readonly FragmentGuard _fragments = new();

    /// <summary>Messages one connection may send: a burst, then a steady rate, far above any client's.</summary>
    public const int MessageBurst = 600;
    public const double MessagesPerSecond = 400;
    // Per peer, on the loop thread only (PollEvents): no string per packet.
    private readonly Dictionary<int, (double Tokens, long AtMs)> _budget = new();
    // New connections per address: a burst of 10, then one every 2 seconds.
    private readonly RateLimiter _connectLimiter = new(capacity: 10, refillPerSecond: 0.5);
    // One warning per address a minute, so a flood of refusals cannot flood the log as well.
    private readonly RateLimiter _logLimiter = new(capacity: 1, refillPerSecond: 1.0 / 60);
    
    /// <summary>
    /// Offered each message as it is received, during <see cref="PollEvents"/> on the loop thread; true
    /// means handled and not queued for the tick. For voice, which would otherwise wait up to 33 ms.
    /// </summary>
    public Func<NetPeer, IMessage, bool>? HandleNow;

    public Action<NetPeer>? OnConnected;
    public Action<NetPeer, DisconnectInfo>? OnDisconnected;

    public void Start(int port)
    {
        // The guard sees every datagram before LiteNetLib holds any fragment of it (FragmentGuard).
        _netManager = new NetManager(this, _fragments) { AutoRecycle = true, ChannelsCount = 2 };
        _netManager.Start(port);
        Log.Information("NetworkService started on port {Port}", port);
    }

    public void PollEvents() => _netManager?.PollEvents();

    /// <summary>Whether any client is connected over UDP.</summary>
    public bool HasPeers => _netManager?.ConnectedPeersCount > 0;

    /// <summary>The port it listens on (Start(0) picks one).</summary>
    public int LocalPort => _netManager?.LocalPort ?? 0;

    /// <summary>Closes the socket. Safe before Start and safe to call twice.</summary>
    public void Stop()
    {
        if (_netManager == null || !_netManager.IsRunning) return;
        _netManager.DisconnectAll();
        _netManager.Stop();
        Log.Information("NetworkService stopped.");
    }
    public bool TryDequeueMessage(out (NetPeer peer, IMessage message) item) => _incomingMessages.TryDequeue(out item);

    /// <summary>
    /// Sends what is queued now rather than at the library's next update, up to 15 ms away. For voice:
    /// frames held to the update leave in bunches, and every jitter buffer must grow to match.
    /// </summary>
    public void Flush() => _netManager.TriggerUpdate();

    [ThreadStatic] private static PooledBufferWriter? _sendWriter;
    private static PooledBufferWriter SendWriter => _sendWriter ??= new PooledBufferWriter();

    /// <summary>Writes a message into a reusable pooled frame buffer, the one path every send uses.</summary>
    internal static void SerializeFrame(IMessage message, IBufferWriter<byte> writer)
    {
        using var _ = PerfProbe.Measure("server.broadcast.pool");
        MemoryPackSerializer.Serialize<IMessage, IBufferWriter<byte>>(writer, message);
    }

    /// <summary>Sends one message; returns its size in bytes (0 if it could not be sent).</summary>
    public int SendMessage(NetPeer peer, IMessage message, DeliveryMethod deliveryMethod, byte channel = 0)
    {
        try
        {
            var writer = SendWriter;
            writer.Reset();
            SerializeFrame(message, writer);
            int length = writer.WrittenSpan.Length;
            peer.Send(writer.WrittenSpan, channel, deliveryMethod);
            return length;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "FAILED to serialize/send message of type {Type} to peer {Id}", message.GetType().Name, peer.Id);
            return 0;
        }
    }

    /// <summary>Writes one frame once into the reusable buffer and sends it to every peer in
    /// <paramref name="peers"/>; returns the frame's size in bytes.</summary>
    public int SendMessageToPeers(IMessage message, IReadOnlyList<NetPeer> peers, DeliveryMethod deliveryMethod, byte channel = 0)
    {
        if (peers.Count == 0) return 0;
        try
        {
            var writer = SendWriter;
            writer.Reset();
            SerializeFrame(message, writer);
            var span = writer.WrittenSpan;
            foreach (var peer in peers) peer.Send(span, channel, deliveryMethod);
            return span.Length;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "FAILED to serialize/send message of type {Type} to {Count} peer(s)", message.GetType().Name, peers.Count);
            return 0;
        }
    }

    /// <summary>Sends an already written message frame to one peer; a voice frame pays serialization once
    /// however many listeners it reaches.</summary>
    public int SendSerialized(NetPeer peer, byte[] data, DeliveryMethod deliveryMethod, byte channel = 0)
    {
        try
        {
            peer.Send(data, channel, deliveryMethod);
            return data.Length;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "FAILED to send a {Bytes}-byte message to peer {Id}", data.Length, peer.Id);
            return 0;
        }
    }

    /// <summary>
    /// Sends a world-state update split into as many packets as it takes to fit, each with the same Tick
    /// for the client to reassemble. LiteNetLib does not fragment unreliable packets: one too big throws
    /// and the whole tick is lost for that client (docs/AUDIO_LOAD_DROPOUTS.md, section 2). The states go
    /// packed (<see cref="StatePacking"/>), cut at state boundaries into packets filled as far as allowed.
    /// </summary>
    [ThreadStatic] private static byte[]? _statePackBuffer;
    [ThreadStatic] private static int[]? _stateOffsets;
    [ThreadStatic] private static ServerStateUpdate? _statePiece;
    [ThreadStatic] private static Dictionary<int, byte[]>? _stateSlices;
    private const int MaxCachedStateSlices = 1024;

    public void SendStateUpdate(NetPeer peer, ServerStateUpdate update, DeliveryMethod deliveryMethod)
    {
        try
        {
            int max = peer.GetMaxSinglePacketSize(deliveryMethod);
            var writer = SendWriter;
            var piece = _statePiece ??= new ServerStateUpdate();
            FillPiece(piece, update, Array.Empty<byte>());
            writer.Reset();
            MemoryPackSerializer.Serialize<IMessage, IBufferWriter<byte>>(writer, piece);
            // What a piece costs besides its states: the message's own fields, and room for the length of
            // the packed array to grow by a few bytes.
            int budget = max - writer.WrittenSpan.Length - 8;
            int count = update.States.Count;
            int[] offsets = EnsureOffsets(count + 1);
            byte[] packed = EnsurePackBuffer(PackBound(update.States));
            int at = 0;
            for (int i = 0; i < count; i++)
            {
                offsets[i] = at;
                at += StatePacking.Write(packed.AsSpan(at), update.States[i]);
            }
            offsets[count] = at;
            int first = 0;
            while (first < count)
            {
                int last = first + 1;
                while (last < count && offsets[last + 1] - offsets[first] <= budget) last++;
                if (offsets[last] - offsets[first] > budget)
                {
                    Log.Warning("A single entity state is larger than the packet limit ({Max} bytes); dropped.", max);
                    first = last;
                    continue;
                }
                int length = offsets[last] - offsets[first];
                var slice = SliceBuffer(length);
                Buffer.BlockCopy(packed, offsets[first], slice, 0, length);
                FillPiece(piece, update, slice);
                SendStatePiece(peer, piece, writer, deliveryMethod);
                first = last;
            }
            if (count == 0)
            {
                FillPiece(piece, update, Array.Empty<byte>());
                SendStatePiece(peer, piece, writer, deliveryMethod);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "FAILED to send a world state update of {Count} entities to peer {Id}", update.States.Count, peer.Id);
        }
    }

    private static byte[] SliceBuffer(int length)
    {
        if (length == 0) return Array.Empty<byte>();
        var cache = _stateSlices ??= new Dictionary<int, byte[]>();
        if (cache.TryGetValue(length, out var buffer)) return buffer;
        buffer = new byte[length];
        if (cache.Count < MaxCachedStateSlices) cache[length] = buffer;
        return buffer;
    }

    private static void SendStatePiece(NetPeer peer, ServerStateUpdate piece, PooledBufferWriter writer, DeliveryMethod deliveryMethod)
    {
        writer.Reset();
        SerializeFrame(piece, writer);
        int length = writer.WrittenSpan.Length;
        PerfProbe.Count("net.state-bytes", length);
        PerfProbe.Count("net.state-packets");
        peer.Send(writer.WrittenSpan, deliveryMethod);
    }

    private static int PackBound(List<EntityState> states)
    {
        int wheelBytes = System.Runtime.CompilerServices.Unsafe.SizeOf<OpenFPS.Physics.WheelState>();
        long bound = (long)states.Count * 64;
        for (int i = 0; i < states.Count; i++)
            bound += (long)(states[i].Wheels?.Length ?? 0) * wheelBytes;
        return (int)Math.Min(int.MaxValue, bound);
    }

    private static byte[] EnsurePackBuffer(int bound)
    {
        if (_statePackBuffer == null || _statePackBuffer.Length < bound)
            _statePackBuffer = new byte[Math.Max(bound, 4096)];
        return _statePackBuffer;
    }

    private static int[] EnsureOffsets(int length)
    {
        if (_stateOffsets == null || _stateOffsets.Length < length)
            _stateOffsets = new int[Math.Max(length, 1024)];
        return _stateOffsets;
    }

    private static void FillPiece(ServerStateUpdate piece, ServerStateUpdate update, byte[] packed)
    {
        piece.Tick = update.Tick;
        piece.LastProcessedSequenceId = update.LastProcessedSequenceId;
        piece.States = NoStates;
        piece.RidingEntityId = update.RidingEntityId;
        piece.RidingControls = update.RidingControls;
        piece.Packed = packed;
        piece.Held = update.Held;
        piece.PushingEntityId = update.PushingEntityId;
    }

    private static readonly List<EntityState> NoStates = new();

    /// <summary>A tick's update as the packets it goes in, each no bigger than <paramref name="maxBytes"/> serialised.</summary>
    public static List<ServerStateUpdate> Pieces(ServerStateUpdate update, int maxBytes)
    {
        var offsets = new List<int>();
        var packed = StatePacking.Pack(update.States, 0, update.States.Count, offsets);
        // What a piece costs besides its states: the message's own fields, and room for the length of
        // the packed array to grow by a few bytes.
        int budget = maxBytes - MemoryPackSerializer.Serialize<IMessage>(Piece(update, Array.Empty<byte>())).Length - 8;
        var pieces = new List<ServerStateUpdate>();
        int first = 0, count = update.States.Count;
        while (first < count)
        {
            int last = first + 1;
            while (last < count && offsets[last + 1] - offsets[first] <= budget) last++;
            if (offsets[last] - offsets[first] > budget)
            {
                // One entity that will not fit on its own is not a splitting problem: said, not looped on.
                Log.Warning("A single entity state is larger than the packet limit ({Max} bytes); dropped.", maxBytes);
                first = last;
                continue;
            }
            pieces.Add(Piece(update, packed.AsSpan(offsets[first], offsets[last] - offsets[first]).ToArray()));
            first = last;
        }
        // A tick with no states still says what the client is riding in and which input it has had.
        if (count == 0) pieces.Add(Piece(update, Array.Empty<byte>()));
        return pieces;
    }

    /// <summary>
    /// One packet of a tick: everything the client is told about itself, and some of the states. Every
    /// piece carries all of the update's own fields; a piece without RidingEntityId told a driver every
    /// tick that they were on foot, and one without PushingEntityId let go of a cart every packet.
    /// </summary>
    public static ServerStateUpdate Piece(ServerStateUpdate whole, byte[] packed) => new()
    {
        Tick = whole.Tick,
        LastProcessedSequenceId = whole.LastProcessedSequenceId,
        States = NoStates,
        RidingEntityId = whole.RidingEntityId,
        RidingControls = whole.RidingControls,
        Packed = packed,
        Held = whole.Held,
        PushingEntityId = whole.PushingEntityId,
    };

    public NetPeer? GetPeer(int id) => _netManager?.GetPeerById(id);

    /// <summary>Closes a connection from this end. The usual disconnect event follows.</summary>
    public void Disconnect(int id)
    {
        if (GetPeer(id) is { } peer) _netManager.DisconnectPeer(peer);
    }

    /// <summary>One-way latency in milliseconds, or null if there is no such connection.</summary>
    public int? PingOf(int id) => GetPeer(id)?.Ping;

    /// <summary>When a connection was accepted, or null if it is not open.</summary>
    public DateTime? ConnectedSince(int id) => _connectedAt.TryGetValue(id, out var at) ? at : null;

    /// <summary>Every open connection and when it was accepted.</summary>
    public IEnumerable<(int Id, DateTime SinceUtc)> Connections() => _connectedAt.Select(kv => (kv.Key, kv.Value));

    public void OnPeerConnected(NetPeer peer)
    {
        _connectedAt[peer.Id] = DateTime.UtcNow;
        OnConnected?.Invoke(peer);
    }

    public void OnPeerDisconnected(NetPeer peer, DisconnectInfo info)
    {
        _connectedAt.TryRemove(peer.Id, out _);
        _budget.Remove(peer.Id);
        _fragments.Forget(peer.Address is { } a ? new IPEndPoint(a, peer.Port) : null);
        OnDisconnected?.Invoke(peer, info);
    }

    public void OnNetworkReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod delivery)
    {
        if (reader.AvailableBytes > MaxMessageBytes)
        {
            if (_logLimiter.TryConsume("big:" + RateLimiter.AddressKey(peer.Address)))
                Log.Warning("Dropped a {Bytes}-byte message from peer {Id} ({EndPoint}): over the {Max}-byte limit.",
                    reader.AvailableBytes, peer.Id, peer.Address, MaxMessageBytes);
            return;
        }
        if (!Spend(peer.Id, System.Environment.TickCount64))
        {
            if (_logLimiter.TryConsume("flood:" + RateLimiter.AddressKey(peer.Address)))
                Log.Warning("Peer {Id} ({EndPoint}) is sending more than {Rate} messages a second; dropping the excess.", peer.Id, peer.Address, MessagesPerSecond);
            return;
        }
        if (!TryDecode(reader.GetRemainingBytes(), out var msg, out string? problem))
        {
            if (problem != null && _logLimiter.TryConsume("bad:" + RateLimiter.AddressKey(peer.Address)))
                Log.Warning("Packet from peer {Id} ({EndPoint}) discarded: {Error}", peer.Id, peer.Address, problem);
            return;
        }
        if (HandleNow?.Invoke(peer, msg!) != true) _incomingMessages.Enqueue((peer, msg!));
    }

    /// <summary>Whether a message's first byte (its union tag) is one of the messages a client sends.</summary>
    public static bool IsClientMessage(byte tag) => ClientTags[tag];

    private static readonly bool[] ClientTags = BuildClientTags();

    private static bool[] BuildClientTags()
    {
        var tags = new bool[256];
        foreach (MemoryPackUnionAttribute a in typeof(IMessage).GetCustomAttributes(typeof(MemoryPackUnionAttribute), false))
            if (a.Tag < 250 && MessageDispatcher.SentByClients.Contains(a.Type)) tags[a.Tag] = true;
        return tags;
    }

    /// <summary>Takes one message from a peer's budget; false if it has none left.</summary>
    internal bool Spend(int peerId, long nowMs)
    {
        var (tokens, at) = _budget.TryGetValue(peerId, out var b) ? b : (MessageBurst, nowMs);
        tokens = Math.Min(MessageBurst, tokens + Math.Max(0, nowMs - at) * MessagesPerSecond / 1000.0);
        bool ok = tokens >= 1;
        _budget[peerId] = (ok ? tokens - 1 : tokens, nowMs);
        return ok;
    }

    /// <summary>
    /// One message as a client sent it, read; or why not. Never throws: whatever arrives, the network
    /// thread carries on.
    /// </summary>
    public static bool TryDecode(byte[] bytes, out IMessage? message, out string? problem)
    {
        message = null; problem = null;
        // The server's own messages sent back at it are not read at all: reading one runs its code.
        if (bytes.Length == 0 || !IsClientMessage(bytes[0])) { problem = "not a message a client sends"; return false; }
        if (!WireCheck.IsSafe(bytes)) { problem = "a length that does not fit the message"; return false; }
        try
        {
            message = MemoryPackSerializer.Deserialize<IMessage>(bytes);
            if (message == null) { problem = "empty"; return false; }
            return true;
        }
        catch (Exception ex)
        {
            problem = ex.Message;
            return false;
        }
    }

    public void OnNetworkError(IPEndPoint endPoint, SocketError socketError) => Log.Error("Network Error {Error} on {EndPoint}", socketError, endPoint);
    public void OnNetworkReceiveUnconnected(IPEndPoint remoteEndPoint, NetPacketReader reader, UnconnectedMessageType messageType) { }
    public void OnNetworkLatencyUpdate(NetPeer peer, int latency) { }
    /// <summary>
    /// Accepts a connection unless its address is connecting too often, already has
    /// <see cref="MaxPeersPerAddress"/> open, or the server is full. Every connection is a peer
    /// LiteNetLib keeps state for, logged in or not.
    /// </summary>
    public void OnConnectionRequest(ConnectionRequest request)
    {
        string key = RateLimiter.AddressKey(request.RemoteEndPoint.Address);
        int fromThere = 0;
        foreach (var peer in _netManager.ConnectedPeerList)
            if (RateLimiter.AddressKey(peer.Address) == key) fromThere++;

        string? refusal = _connectLimiter.TryConsume(key)
            ? Refusal(_netManager.ConnectedPeersCount, fromThere)
            : "connecting too often";
        if (refusal == null) { request.Accept(); return; }

        request.Reject();
        if (_logLimiter.TryConsume("refused:" + key))
            Log.Warning("Refused a connection from {Address}: {Reason}.", request.RemoteEndPoint, refusal);
    }

    /// <summary>Why a new connection is refused given how many are open, or null to accept it.</summary>
    public static string? Refusal(int connectedNow, int fromThisAddress)
    {
        if (connectedNow >= MaxPeers) return $"the server has {MaxPeers} connections";
        if (fromThisAddress >= MaxPeersPerAddress) return $"{MaxPeersPerAddress} connections are already open from there";
        return null;
    }
}

/// <summary>A growable byte buffer used for one outgoing frame at a time; its array is rented once and
/// reused for later messages, returning the old one to the pool when it grows.</summary>
internal sealed class PooledBufferWriter : IBufferWriter<byte>, IDisposable
{
    private byte[] _buffer = Array.Empty<byte>();
    private int _written;

    public ReadOnlySpan<byte> WrittenSpan => _buffer.AsSpan(0, _written);

    public void Reset() => _written = 0;

    public void Advance(int count)
    {
        if (count < 0 || _written + count > _buffer.Length)
            throw new ArgumentOutOfRangeException(nameof(count));
        _written += count;
    }

    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        Ensure(sizeHint < 1 ? 1 : sizeHint);
        return _buffer.AsMemory(_written, _buffer.Length - _written);
    }

    public Span<byte> GetSpan(int sizeHint = 0)
    {
        Ensure(sizeHint < 1 ? 1 : sizeHint);
        return _buffer.AsSpan(_written, _buffer.Length - _written);
    }

    private void Ensure(int sizeHint)
    {
        if (_written + sizeHint <= _buffer.Length) return;
        int wanted = Math.Max(Math.Max(sizeHint, 4096), _written + sizeHint);
        if (_buffer.Length > 0) wanted = Math.Max(wanted, _buffer.Length * 2);
        byte[] next = ArrayPool<byte>.Shared.Rent(wanted);
        if (_written > 0) Buffer.BlockCopy(_buffer, 0, next, 0, _written);
        if (_buffer.Length > 0) ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = next;
    }

    public void Dispose()
    {
        if (_buffer.Length > 0) ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = Array.Empty<byte>();
        _written = 0;
    }
}
