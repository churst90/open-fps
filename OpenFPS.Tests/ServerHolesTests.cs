using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using Arch.Core;
using Microsoft.EntityFrameworkCore;
using MemoryPack;
using OpenFPS.Audio.Core;
using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Platform;
using OpenFPS.Client.Core.Session;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Server;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Geometry;
using OpenFPS.Sound;
using OpenFPS.Acoustics;
using OpenFPS.Models;
using OpenFPS.Materials;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The server's structural holes (engineering audit, step 4): entities removed from clients, the tick
/// accumulator clamped, registration that tells the truth, commands on one thread from both transports,
/// one spawn path, finite movement input. The Ctrl-C / SIGTERM handlers in <c>Program.Main</c> and the
/// socket delivery of <see cref="EntityRemoved"/> are checked by inspection only.
/// </summary>
public class ServerHolesTests
{
    private readonly ITestOutputHelper _o;

    public ServerHolesTests(ITestOutputHelper o) => _o = o;

    // ── The despawn protocol ────────────────────────────────────────────────────────────────────

    [Fact]
    public void EntityRemoved_IsPartOfTheMessageUnion()
    {
        // A union tag that was never registered fails at runtime on the first send, not at compile time.
        IMessage message = new EntityRemoved { EntityIds = new List<int> { 7, 11 } };
        var bytes = MemoryPackSerializer.Serialize(message);
        var decoded = MemoryPackSerializer.Deserialize<IMessage>(bytes);

        var removed = Assert.IsType<EntityRemoved>(decoded);
        Assert.Equal(new[] { 7, 11 }, removed.EntityIds);
    }

    [Fact]
    public void RemovedEntitiesLeaveTheClientWorldEntirely()
    {
        var world = new ClientWorldState();
        world.Clear(new Vector3(100, 20, 100));

        world.RegisterDefinition(StaticWall(id: 42, new Vector3(5, 1, 5)));
        world.RegisterDefinition(NoisyProp(id: 43, new Vector3(6, 1, 6)));

        Assert.Equal(2, world.GetSnapshot().Entities.Count);
        Assert.Contains(43, world.GetSnapshot().AudioEntityIds);

        var removed = world.RemoveEntities(new[] { 43 });

        Assert.Equal(new[] { 43 }, removed);
        var after = world.GetSnapshot();
        Assert.DoesNotContain(43, after.Entities.Keys);
        Assert.DoesNotContain(43, after.AudioEntityIds);
        Assert.Contains(42, after.Entities.Keys); // the wall is untouched
    }

    [Fact]
    public void RemovingAnEntityDropsItFromTheCollisionGrid()
    {
        var world = new ClientWorldState();
        world.Clear(new Vector3(100, 20, 100));
        world.RegisterDefinition(StaticWall(id: 42, new Vector3(5, 1, 5)));

        var grid = world.GetSnapshot().StaticGrid!;
        Assert.Contains(42, grid.GetItemsInRadius(new Vector3(5, 1, 5), 2f));

        world.RemoveEntities(new[] { 42 });

        // A ghost left in the grid keeps blocking movement through empty space.
        grid = world.GetSnapshot().StaticGrid!;
        Assert.DoesNotContain(42, grid.GetItemsInRadius(new Vector3(5, 1, 5), 2f));
    }

    [Fact]
    public void RemovingAnUnknownEntityReportsNothingRemoved()
    {
        var world = new ClientWorldState();
        world.Clear(new Vector3(100, 20, 100));

        Assert.Empty(world.RemoveEntities(new[] { 999 }));
    }

    // ── Area-of-interest bookkeeping ────────────────────────────────────────────────────────────

    [Fact]
    public void DepartedEntitiesAreExactlyWhatWasVisibleAndIsNot()
    {
        var previously = new HashSet<int> { 1, 2, 3 };
        var now = new HashSet<int> { 2, 3, 4 };
        var departed = new List<int>();

        GameServer.CollectDeparted(previously, now, departed);

        Assert.Equal(new[] { 1 }, departed);
    }

    [Fact]
    public void DepartedIsClearedBeforeUse()
    {
        var departed = new List<int> { 99 }; // stale content from a previous session's pass
        GameServer.CollectDeparted(new HashSet<int> { 5 }, new HashSet<int> { 5 }, departed);

        Assert.Empty(departed);
    }

    // ── The accumulator clamp ───────────────────────────────────────────────────────────────────

    [Fact]
    public void ANormalFrameIsNotClamped()
    {
        double kept = GameServer.ClampAccumulatorMs(40.0, out int dropped);

        Assert.Equal(40.0, kept);
        Assert.Equal(0, dropped);
    }

    [Fact]
    public void ALongStallIsCappedAndReported()
    {
        // Five seconds banked (a GC pause, a laptop lid): unclamped, 150 catch-up ticks.
        double kept = GameServer.ClampAccumulatorMs(5000.0, out int dropped);

        Assert.Equal(GameServer.MaxCatchUpTicks * 1000.0 / PhysicsConstants.TickRate, kept, 6);
        Assert.True(dropped > 100, $"expected the dropped ticks to be reported, got {dropped}");
        Assert.True(kept / (1000.0 / PhysicsConstants.TickRate) < 3.5,
            "the clamp must leave at most three ticks to catch up on (docs/SERVER_PLAN.md)");
    }

    // ── The input queue ─────────────────────────────────────────────────────────────────────────

    /// <summary>A full queue loses its oldest input, not the one that says where the keys are now
    /// (Cody's queue stood full for minutes on 2026-12-14, dropping the newest).</summary>
    [Fact]
    public void AFullInputQueueDropsItsOldest()
    {
        var s = new UserSession { ConnectionId = 1, Username = "tester" };
        for (long seq = 1; seq <= PhysicsConstants.MaxQueuedInputs; seq++)
            Assert.False(GameServer.QueueInput(s, new ClientInputUpdate { SequenceId = seq }));

        Assert.True(GameServer.QueueInput(s, new ClientInputUpdate { SequenceId = PhysicsConstants.MaxQueuedInputs + 1 }));

        Assert.Equal(PhysicsConstants.MaxQueuedInputs, s.InputQueue.Count);
        Assert.True(s.InputQueue.TryPeek(out var oldest));
        Assert.Equal(2, oldest!.SequenceId);
        Assert.Equal(PhysicsConstants.MaxQueuedInputs + 1, s.InputQueue.Last().SequenceId);
        Assert.Equal(1, s.DroppedInputs);
    }

    /// <summary>A packet older than one already queued is late or repeated, and is not queued behind it.</summary>
    [Fact]
    public void ALateOrRepeatedInputIsRefused()
    {
        var s = new UserSession { ConnectionId = 1, Username = "tester" };
        GameServer.QueueInput(s, new ClientInputUpdate { SequenceId = 5 });

        Assert.True(GameServer.IsStaleInput(s, new ClientInputUpdate { SequenceId = 5 }));
        Assert.True(GameServer.IsStaleInput(s, new ClientInputUpdate { SequenceId = 4 }));
        Assert.False(GameServer.IsStaleInput(s, new ClientInputUpdate { SequenceId = 6 }));
    }

    // ── The log writer ──────────────────────────────────────────────────────────────────────────

    /// <summary>Lines logged on the tick reach the writer off it, and closing writes every one still queued.</summary>
    [Fact]
    public void TheLogWriterWritesEveryLineBeforeItCloses()
    {
        var seen = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var writer = new Serilog.LoggerConfiguration().WriteTo.Sink(new Collect(seen)).CreateLogger();
        var sink = new BackgroundLogSink(writer);
        var log = new Serilog.LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();

        for (int i = 0; i < 500; i++) log.Information("line {N}", i);
        sink.Dispose();

        Assert.Equal(500, seen.Count);
        Assert.Equal("line 499", seen.Last());
    }

    [Fact]
    public void TheHealthLineReportsPlayersTickDropsFaultsAndAwakeMaps()
    {
        string line = GameServer.HealthLine(12, 1800, 1.25, 8.5, 3, 7, 2, 4, 5);

        Assert.Contains("12 player(s)", line);
        Assert.Contains("mean 1.25 ms", line);
        Assert.Contains("worst 8.50 ms", line);
        Assert.Contains("over 1800 ticks", line);
        Assert.Contains("drops 3 loop tick(s), 7 input(s)", line);
        Assert.Contains("2 fault(s)", line);
        Assert.Contains("maps 4/5 awake", line);
        Assert.Equal(TimeSpan.FromMinutes(1), GameServer.HealthEvery);
    }

    [Fact]
    public void TheServerLogIsRolledAtTenMegabytesAndKeepsSevenFiles()
    {
        Assert.Equal(10L * 1024 * 1024, Program.LogFileSizeLimitBytes);
        Assert.Equal(7, Program.LogFilesKept);
    }

    private sealed class Collect(System.Collections.Concurrent.ConcurrentQueue<string> into) : Serilog.Core.ILogEventSink
    {
        public void Emit(Serilog.Events.LogEvent e) => into.Enqueue(e.RenderMessage());
    }

    // ── Auth rate limiting ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void ABurstIsAllowedAndThenRefused()
    {
        var limiter = new RateLimiter(capacity: 3, refillPerSecond: 0.0001);

        Assert.True(limiter.TryConsume("10.0.0.1"));
        Assert.True(limiter.TryConsume("10.0.0.1"));
        Assert.True(limiter.TryConsume("10.0.0.1"));
        Assert.False(limiter.TryConsume("10.0.0.1"));
    }

    [Fact]
    public void OneAddressCannotExhaustAnother()
    {
        var limiter = new RateLimiter(capacity: 1, refillPerSecond: 0.0001);

        Assert.True(limiter.TryConsume("10.0.0.1"));
        Assert.False(limiter.TryConsume("10.0.0.1"));
        Assert.True(limiter.TryConsume("10.0.0.2"));
    }

    [Fact]
    public void TheBucketRefills()
    {
        var limiter = new RateLimiter(capacity: 1, refillPerSecond: 200.0); // one token per 5 ms
        Assert.True(limiter.TryConsume("10.0.0.1"));
        Assert.False(limiter.TryConsume("10.0.0.1"));

        Thread.Sleep(60);

        Assert.True(limiter.TryConsume("10.0.0.1"));
    }

    // ── Registration tells the truth ────────────────────────────────────────────────────────────

    [Fact]
    public void RegisteringADuplicateUsernameFails()
    {
        using var db = new TempDatabase();
        var repo = new SqliteUserRepository(db.Options);

        Assert.True(repo.AddUser("newcomer", "hunter2", UserRole.Player));
        // The server used to reply Success regardless, and the player could not log in.
        Assert.False(repo.AddUser("newcomer", "different-password", UserRole.Player));

        // And the original password still works, so the second attempt did not overwrite it.
        Assert.True(repo.VerifyPassword("newcomer", "hunter2"));
    }

    [Fact]
    public void UsernamesAreFoldedInvariantly()
    {
        using var db = new TempDatabase();
        var repo = new SqliteUserRepository(db.Options);

        Assert.True(repo.AddUser("Istanbul", "hunter2", UserRole.Player));
        Assert.False(repo.AddUser("istanbul", "hunter2", UserRole.Player));
        Assert.True(repo.VerifyPassword("ISTANBUL", "hunter2"));
    }

    // ── One spawn path ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void SpawnEntityRegistersIndexesAndFlagsForBroadcast()
    {
        var maps = LoadShippedMaps();
        Assert.True(maps.TryGetMap("default", out var world, out _, out var grid, out var lookup));

        var position = new Vector3(20, 1, -20);
        var spawned = maps.SpawnEntity("default", w => w.Create(
            new Transform { Position = position, Rotation = Quaternion.Identity },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(1, 1, 1), IsSolid = true },
            new MaterialComponent { Material = "Metal", Variant = "0" },
            new IdentityComponent { Name = "Test Pillar" },
            EntityType.StaticObject));

        Assert.NotEqual(Entity.Null, spawned);
        // What a bare world.Create left out: the lookup (/scan, interaction), the grid (collision,
        // broadcast) and the dirty flag (the client's first sight of it).
        Assert.True(lookup.ContainsKey(spawned.Id), "spawned entity is missing from the map's id lookup");
        Assert.Contains(spawned, grid.GetItemsInRadius(position, 2f));
        Assert.True(world.Get<Transform>(spawned).IsDirty, "spawned entity was not flagged for broadcast");
    }

    [Fact]
    public void DestroyEntityRemovesItFromTheLookupAndTheGrid()
    {
        var maps = LoadShippedMaps();
        Assert.True(maps.TryGetMap("default", out var world, out _, out var grid, out var lookup));

        var position = new Vector3(-22, 1, 22);
        var spawned = maps.SpawnEntity("default", w => w.Create(
            new Transform { Position = position, Rotation = Quaternion.Identity },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(1, 1, 1), IsSolid = true },
            EntityType.StaticObject));

        maps.DestroyEntity("default", spawned);

        Assert.False(lookup.ContainsKey(spawned.Id));
        Assert.DoesNotContain(spawned, grid.GetItemsInRadius(position, 2f));
        Assert.False(world.IsAlive(spawned));
    }

    // ── Commands: one thread, both transports ───────────────────────────────────────────────────

    [Fact]
    public void CommandsDoNotTouchTheWorldUntilTheTickThreadRunsThem()
    {
        var (server, commands, maps, sessions) = BuildCommandStack();
        var session = SpawnTestPlayer(maps, sessions, connectionId: 1, UserRole.Admin);
        Assert.True(maps.TryGetMap("default", out var world, out _, out _, out var lookup));
        int before = lookup.Count;

        var replies = new List<IMessage>();
        commands.HandleTextCommand(session.ConnectionId,
            new TextCommand { Command = "spawn", Args = new[] { "Box", "Metal", "1", "1", "1" } }, replies.Add);

        // The MUD gateway calls this from its own TCP task: the command must be queued for the tick, not
        // run against the Arch world there.
        Assert.Empty(replies);
        Assert.Equal(before, lookup.Count);

        server.DrainCommandBuffer();

        Assert.Equal(before + 1, lookup.Count);
        Assert.Contains(replies, m => m is TextEvent t && t.Text.Contains("Spawned"));
    }

    [Fact]
    public void ATextClientConnectionIdIsNoLongerSilentlyDropped()
    {
        var (server, commands, maps, sessions) = BuildCommandStack();
        // MUD connection ids start at 10000 and have no LiteNetLib peer; handlers that began with a peer
        // lookup did nothing for them.
        var session = SpawnTestPlayer(maps, sessions, connectionId: 10001, UserRole.Player);
        session.IsTextClient = true;

        var replies = new List<IMessage>();
        commands.HandleTextCommand(session.ConnectionId, new TextCommand { Command = "scan" }, replies.Add);
        server.DrainCommandBuffer();

        Assert.NotEmpty(replies);
        Assert.All(replies, m => Assert.IsType<TextEvent>(m));
    }

    [Fact]
    public void ACommandFromAPlayerWithNoBodySaysSoInsteadOfThrowing()
    {
        var (server, commands, _, sessions) = BuildCommandStack();
        var session = new UserSession { ConnectionId = 10002, Username = "lurker", IsTextClient = true };
        sessions.AddSession(session.ConnectionId, session); // authenticated, never sent 'ready'

        var replies = new List<IMessage>();
        commands.HandleTextCommand(session.ConnectionId, new TextCommand { Command = "scan" }, replies.Add);
        server.DrainCommandBuffer();

        var text = Assert.IsType<TextEvent>(Assert.Single(replies));
        Assert.Contains("ready", text.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ElevatedCommandsAreStillRefusedToPlayers()
    {
        var (server, commands, maps, sessions) = BuildCommandStack();
        var session = SpawnTestPlayer(maps, sessions, connectionId: 2, UserRole.Player);
        Assert.True(maps.TryGetMap("default", out _, out _, out _, out var lookup));
        int before = lookup.Count;

        var replies = new List<IMessage>();
        commands.HandleTextCommand(session.ConnectionId,
            new TextCommand { Command = "spawn", Args = new[] { "Box", "Metal", "1", "1", "1" } }, replies.Add);
        server.DrainCommandBuffer();

        Assert.Equal(before, lookup.Count);
        var text = Assert.IsType<TextEvent>(Assert.Single(replies));
        Assert.Contains("permission", text.Text, StringComparison.OrdinalIgnoreCase);
    }

    // ── Movement input is finite ────────────────────────────────────────────────────────────────

    /// <summary>A client's move and look reach the simulation only if finite: a NaN direction is not
    /// "over one" so it skipped normalising into the position and grid, and Math.Clamp passes NaN, which
    /// left the yaw NaN for good.</summary>
    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Input_that_is_not_a_number_reaches_nothing(float bad)
    {
        var dispatcher = new MessageDispatcher();
        ClientInputUpdate? seen = null;
        dispatcher.RegisterHandler<ClientInputUpdate>((_, input, _) => seen = input);

        dispatcher.Dispatch(1, new ClientInputUpdate
        {
            SequenceId = 1,
            MoveDirection = new Vector3(bad, 0f, 1f),
            LookDelta = new Vector2(0.5f, bad),
            DeltaTime = bad,
        }, _ => { });

        Assert.NotNull(seen);
        Assert.Equal(Vector3.Zero, seen!.MoveDirection);
        Assert.Equal(Vector2.Zero, seen.LookDelta);
        Assert.True(float.IsFinite(seen.DeltaTime) && seen.DeltaTime > 0f, $"DeltaTime {seen.DeltaTime}");
    }

    [Fact]
    public void Ordinary_input_passes_the_gate_as_it_was()
    {
        var dispatcher = new MessageDispatcher();
        ClientInputUpdate? seen = null;
        dispatcher.RegisterHandler<ClientInputUpdate>((_, input, _) => seen = input);

        // A coarse turn is 45 degrees in one tick, a LookDelta far over one: the gate leaves a finite
        // look alone.
        var look = new Vector2(15.7f, -0.2f);
        dispatcher.Dispatch(1, new ClientInputUpdate
        {
            SequenceId = 1, MoveDirection = new Vector3(3f, 0f, 4f), LookDelta = look, DeltaTime = 0.033f,
        }, _ => { });

        Assert.NotNull(seen);
        Assert.Equal(1f, seen!.MoveDirection.Length(), 4);
        Assert.Equal(look, seen.LookDelta);
        Assert.Equal(0.033f, seen.DeltaTime);
    }

    // ── Perception: what a player is sent is what they can hear or see ───────────────────────────

    [Fact]
    public void AVoicesReachIsTensOfMetresAndAJetsIsKilometres()
    {
        Assert.InRange(Perception.ReachOf(Speech.NormalDb), 35f, 45f);
        Assert.Equal(3000f, Perception.ReachOf(160f));
        Assert.Equal(Perception.ReachOf(160f), Perception.ReachOf(180f));
        Assert.InRange(Perception.AudibleDb, 29f, 32f);
    }

    [Fact]
    public void AWallCutsAVoiceOnTheFarSide()
    {
        AcousticRegistry.EnsureInitialized();
        var open = new WorldSnapshot();
        var wall = new WorldSnapshot();
        var transform = new Transform { Position = new Vector3(5f, 1.5f, 0f), Rotation = Quaternion.Identity };
        wall.Entities[1] = new EntitySnapshot
        {
            Id = 1,
            Transform = transform,
            Definition = new EntityDefinition
            {
                EntityId = 1,
                Type = EntityType.StaticObject,
                Transform = transform,
                Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.6f, 3f, 20f), IsSolid = true },
                Material = new MaterialComponent { Material = "Concrete" },
            },
        };
        var source = new Vector3(0f, 1.6f, 0f);
        var ear = new Vector3(10f, 1.6f, 0f);
        float level = Speech.NormalDb, distance = Vector3.Distance(source, ear);

        Assert.True(Perception.Audible(new Hearing(open), -1, source, level, ear, distance));
        var h = new Hearing(wall).At(-1, source, new SourceLevel(level, level, level), ear);
        Assert.False(Perception.Audible(new Hearing(wall), -1, source, level, ear, distance),
                    $"blocked levels {h.LowDb:F1}/{h.MidDb:F1}/{h.HighDb:F1}, threshold {Perception.AudibleDb:F1}");
    }

    [Fact]
    public void VoiceChatReachesNeighbouringEarsAndAWallCutsIt()
    {
        AcousticRegistry.EnsureInitialized();
        var open = new WorldSnapshot();
        var wall = new WorldSnapshot();
        var transform = new Transform { Position = new Vector3(5f, 1.5f, 0f), Rotation = Quaternion.Identity };
        wall.Entities[1] = new EntitySnapshot
        {
            Id = 1,
            Transform = transform,
            Definition = new EntityDefinition
            {
                EntityId = 1,
                Type = EntityType.StaticObject,
                Transform = transform,
                Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.6f, 3f, 20f), IsSolid = true },
                Material = new MaterialComponent { Material = "Concrete" },
            },
        };
        var sourceEar = new Vector3(0f, 1.6f, 0f);
        Assert.True(Perception.VoiceAudible(new Hearing(open), -1, sourceEar, new Vector3(20f, 1.6f, 0f)));
        Assert.False(Perception.VoiceAudible(new Hearing(open), -1, sourceEar, new Vector3(45f, 1.6f, 0f)));
        Assert.False(Perception.VoiceAudible(new Hearing(wall), -1, sourceEar, new Vector3(10f, 1.6f, 0f)));
    }

    [Fact]
    public void AJetAcrossTheCityIsStillSent()
    {
        var maps = LoadShippedMaps();
        Assert.True(maps.TryGetMap("city", out var world, out _, out _, out _));
        var sessions = new SessionManager();
        var server = new GameServer(new StubUserRepository());
        server.Attach(maps, sessions);
        var spawn = maps.GetSpawnPoint("city").Position;
        var body = world.Create(
            new Transform { Position = spawn, Rotation = Quaternion.Identity },
            new Velocity(),
            new PlayerComponent { ConnectionId = 1, Username = "alice" }, EntityType.Player);
        maps.IndexEntity("city", body);
        var alice = new UserSession { ConnectionId = 1, Username = "alice", Entity = body, CurrentMapId = "city", Welcomed = true };
        sessions.AddSession(1, alice);

        var jet = world.Create(
            new Transform { Position = spawn + new Vector3(0f, 300f, 1200f), Rotation = Quaternion.Identity },
            new Velocity(),
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(20f, 4f, 20f), IsSolid = false },
            new SoundEmitterComponent { IsSynth = true, SoundId = "aircraft:airliner", Mode = PlaybackMode.LoopOne, Range = 3000f, SynthRunning = true });
        maps.IndexEntity("city", jet);

        var got = new List<IMessage>();
        server.Broadcasted = (to, message) => { if (to == alice) got.Add(message); };
        server.BroadcastForTest(1);
        Assert.Contains(got.OfType<EntityDefinitionBatch>().SelectMany(b => b.Definitions), d => d.EntityId == jet.Id);
        Assert.Contains(got, m => m is ServerStateUpdate u && u.States.Any(s => s.EntityId == jet.Id));
    }

    [Fact]
    public void AFarVoiceIsNotSentAndAFirstWordComesAfterTheTalkersDefinition()
    {
        var maps = LoadShippedMaps();
        Assert.True(maps.TryGetMap("default", out var world, out _, out _, out _));
        var sessions = new SessionManager();
        var server = new GameServer(new StubUserRepository());
        server.Attach(maps, sessions);
        var listener = world.Create(
            new Transform { Position = new Vector3(0f, 1f, 0f), Rotation = Quaternion.Identity },
            new Velocity(),
            new PlayerComponent { ConnectionId = 1, Username = "alice" }, EntityType.Player);
        maps.IndexEntity("default", listener);
        var alice = new UserSession { ConnectionId = 1, Username = "alice", Entity = listener, CurrentMapId = "default", Welcomed = true };
        sessions.AddSession(1, alice);
        var talker = world.Create(
            new Transform { Position = new Vector3(0f, 1f, 0f), Rotation = Quaternion.Identity },
            new Velocity(),
            new ColliderComponent { Shape = ColliderShape.Cylinder, Size = new Vector3(0.6f, 1.8f, 0.6f), IsSolid = true },
            new PlayerComponent { ConnectionId = 2, Username = "talker" }, EntityType.Player);
        maps.IndexEntity("default", talker);

        var sent = new List<IMessage>();
        server.Sent = (to, message) => { if (to == alice) sent.Add(message); };
        var worldAt = world.Get<Transform>(talker).Position;
        TransientSound Word() => new()
        {
            Character = SoundCharacter.Hiss, Position = worldAt + new Vector3(0f, 1.6f, 0f),
            LevelDb = Speech.LevelDb(Speech.NormalDb), SynthKey = Speech.Key("maria", "greet_hi"),
            DecaySeconds = 1f, Noisiness = 0.5f,
        };

        // 45 m away, within the old map earshot but beyond a normal voice's reach: not sent.
        world.Get<Transform>(listener).Position = worldAt + new Vector3(45f, 0f, 0f);
        server.EmitWorldAudio("default", talker.Id, "speech: hello", new[] { Word() });
        Assert.DoesNotContain(sent, m => m is WorldAudioEvent);

        // Walk up to 20 m: the first word is sent, and the talker's definition is delivered before it.
        world.Get<Transform>(listener).Position = worldAt + new Vector3(20f, 0f, 0f);
        server.EmitWorldAudio("default", talker.Id, "speech: hello", new[] { Word() });
        int defAt = sent.FindIndex(m => m is EntityDefinitionBatch b && b.Definitions.Any(d => d.EntityId == talker.Id));
        int eventAt = sent.FindIndex(m => m is WorldAudioEvent);
        Assert.True(defAt >= 0 && eventAt > defAt, "the talker must arrive whole before the first word");
    }

    [Fact]
    public void NewEntitiesAreSentInOneBatch()
    {
        var maps = LoadShippedMaps();
        Assert.True(maps.TryGetMap("default", out var world, out _, out _, out _));
        var sessions = new SessionManager();
        var server = new GameServer(new StubUserRepository());
        server.Attach(maps, sessions);
        var listener = world.Create(
            new Transform { Position = new Vector3(0f, 1f, 0f), Rotation = Quaternion.Identity },
            new Velocity(),
            new PlayerComponent { ConnectionId = 1, Username = "alice" }, EntityType.Player);
        maps.IndexEntity("default", listener);
        var alice = new UserSession { ConnectionId = 1, Username = "alice", Entity = listener, CurrentMapId = "default", Welcomed = true };
        sessions.AddSession(1, alice);
        var a = world.Create(
            new Transform { Position = new Vector3(5f, 1f, 0f), Rotation = Quaternion.Identity },
            new Velocity(),
            new ColliderComponent { Shape = ColliderShape.Box, Size = Vector3.One, IsSolid = true }, EntityType.StaticObject);
        var b = world.Create(
            new Transform { Position = new Vector3(7f, 1f, 0f), Rotation = Quaternion.Identity },
            new Velocity(),
            new ColliderComponent { Shape = ColliderShape.Box, Size = Vector3.One, IsSolid = true }, EntityType.StaticObject);
        maps.IndexEntity("default", a);
        maps.IndexEntity("default", b);

        var got = new List<IMessage>();
        server.Broadcasted = (to, message) => { if (to == alice) got.Add(message); };
        server.BroadcastForTest(1);
        Assert.DoesNotContain(got, m => m is EntityDefinition);
        var batch = Assert.Single(got.OfType<EntityDefinitionBatch>());
        Assert.False(batch.DeferredAcoustics);
        Assert.Contains(batch.Definitions, d => d.EntityId == a.Id);
        Assert.Contains(batch.Definitions, d => d.EntityId == b.Id);
    }

    /// <summary>What a real game client on Main Street gets from the city's broadcast: its people and its
    /// vehicles, through the manifest, map data, ready and first ticks, as the client's session handles them.</summary>
    [Fact]
    public void AClientOnMainStreetIsSentTheCitysPeopleAndTraffic()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        Assert.True(maps.TryGetMap("city", out var world, out _, out var grid, out var lookup));
        Assert.True(maps.TryGetMapData("city", out var data));
        var composites = new CompositeService(maps, prefabs,
            new CompositeRepository(Path.Combine(AppContext.BaseDirectory, "no-composites")));
        composites.PlaceRecorded(maps);
        var sessions = new SessionManager();
        var server = new GameServer(new StubUserRepository());
        server.Attach(maps, sessions, new OccupancyService(maps), new HandsService(maps));
        server.Vehicles.Spawn(maps, composites);
        server.Rail.Spawn(maps);
        maps.RefreshEarshotRanges();

        var network = new ClientNetworkService();
        var speech = new TestSpeech();
        var shell = new TestShell();
        using var client = new ClientGameSession(network, speech, shell, new AudioEngineFacade(),
            microphone: new NullMicrophoneCapture("no microphone here"), enableAudio: false);
        network.OnMessageReceived += client.HandleMessage;
        var toServer = new ConcurrentQueue<IMessage>();
        var toClient = new ConcurrentQueue<IMessage>();
        network.Sending = m => toServer.Enqueue(m);

        var session = new UserSession
        {
            ConnectionId = 1,
            Username = "listener",
            CurrentMapId = "city",
            Welcomed = true,
            ArriveAt = ("city", new Vector3(2f, 0.1f, 132f), false),
        };
        sessions.AddSession(1, session);
        void Deliver(IMessage m)
        {
            if (m is ServerStateUpdate update)
                foreach (var piece in NetworkService.Pieces(update, 1431))
                    toClient.Enqueue(MemoryPackSerializer.Deserialize<IMessage>(MemoryPackSerializer.Serialize<IMessage>(piece))!);
            else
                toClient.Enqueue(MemoryPackSerializer.Deserialize<IMessage>(MemoryPackSerializer.Serialize<IMessage>(m))!);
        }
        server.Sent = (to, m) => { if (to == session) Deliver(m); };
        server.Broadcasted = (to, m) => { if (to == session) Deliver(m); };
        server.SendManifest(session);

        void Pump()
        {
            while (toServer.TryDequeue(out var m))
            {
                switch (m)
                {
                    case MapDataRequest req: server.MapDataAsked(session, req); break;
                    case TextCommand { Command: "ready" }: server.HandlePlayerReady(1); break;
                }
            }
            server.DrainCommandBuffer();
            while (toClient.TryDequeue(out var m)) client.HandleMessage(m);
        }

        var deadline = Stopwatch.StartNew();
        while (!client.IsInGame && deadline.Elapsed.TotalSeconds < 20)
        {
            Pump();
            Thread.Sleep(5);
        }
        Assert.True(client.IsInGame, "the client never spawned on the city");
        Assert.True(world.IsAlive(session.Entity));
        var stood = world.Get<Transform>(session.Entity).Position;
        Assert.InRange(stood.X, 1.9f, 2.1f);
        Assert.InRange(stood.Z, 131.9f, 132.1f);

        var occupancy = new OccupancySystem();
        float dt = PhysicsConstants.FixedDeltaTime;
        long tick = 512;
        int npcs = 0, vehicles = 0;
        var arrival = Stopwatch.StartNew();
        while (arrival.Elapsed.TotalSeconds < 5 && (npcs == 0 || vehicles == 0))
        {
            MovementSystem.Update(world, data.WalkMin, data.WalkMax, grid, lookup, sessions, maps, dt);
            server.Vehicles.Update("city", world, dt);
            server.Rail.Update("city", world, dt);
            DrivingSystem.Update(world, grid, data.WalkMin, data.WalkMax, dt);
            ParentSystem.Update(world, lookup);
            occupancy.Update(world, lookup);
            server.BroadcastForTest(tick++);
            Pump();
            var snapshot = client.World.GetSnapshot();
            npcs = 0; vehicles = 0;
            foreach (var e in snapshot.DynamicEntities)
            {
                if (e.Definition.Type != EntityType.NPC) continue;
                npcs++;
                if (ModelKindTable.BodyOf(e.Definition.SoundEmitter.SoundId) is { } body && body != ModelBody.Walks)
                    vehicles++;
            }
            Thread.Sleep(10);
        }
        _o.WriteLine($"on Main Street at (2, 132): client sees {npcs} NPCs, {vehicles} vehicles after {arrival.Elapsed.TotalSeconds:F2} s");
        Assert.True(npcs > 0, "no NPCs arrived at the client on Main Street");
        Assert.True(vehicles > 0, "no vehicles arrived at the client on Main Street");
    }

    private sealed class TestSpeech : ISpeechOutput
    {
        public string BackendName => "test";
        public bool Initialize() => true;
        public void Speak(string text, bool interrupt = true) { }
        public void Interrupt() { }
        public void Dispose() { }
    }

    private sealed class TestShell : IClientShell
    {
        public bool IsGameInputActive { get; set; } = true;
        public event Action<string>? CommandEntered { add { } remove { } }
        public void ShowLoading(string status, bool speak = true) { }
        public void UpdateLoadingStatus(string text, int percent) { }
        public void EnterGame() { }
        public void OpenCommandConsole() { }
        public void ShowGameMenu(Action<GameMenuChoice> chosen) { }
        public void ReturnToMenu() { }
        public void Quit() { }
    }

    [Fact]
    public void SendFramesAreWrittenIntoAReusedPooledBuffer()
    {
        var message = new ServerStateUpdate { Tick = 7, Packed = new byte[900] };
        const int frames = 1000;
        _ = MemoryPackSerializer.Serialize<IMessage>(message);
        var writer = new PooledBufferWriter();
        NetworkService.SerializeFrame(message, writer);
        writer.Reset();
        long oldBefore = GC.GetAllocatedBytesForCurrentThread();
        int oldSize = 0;
        for (int i = 0; i < frames; i++) oldSize = MemoryPackSerializer.Serialize<IMessage>(message).Length;
        long oldAllocated = GC.GetAllocatedBytesForCurrentThread() - oldBefore;

        NetworkService.SerializeFrame(message, writer);
        writer.Reset();
        long newBefore = GC.GetAllocatedBytesForCurrentThread();
        int newSize = 0;
        for (int i = 0; i < frames; i++)
        {
            writer.Reset();
            NetworkService.SerializeFrame(message, writer);
            newSize = writer.WrittenSpan.Length;
        }
        long newAllocated = GC.GetAllocatedBytesForCurrentThread() - newBefore;
        _o.WriteLine($"send frame {oldSize} bytes: old {oldAllocated} bytes allocated over {frames}, pooled {newAllocated} bytes");
        Assert.Equal(oldSize, newSize);
        Assert.True(oldAllocated >= frames * 900L, $"old path allocated only {oldAllocated}");
        Assert.True(newAllocated <= 512, $"pooled path allocated {newAllocated} bytes over {frames} frames");
        writer.Dispose();
    }

    // ── Fixtures ────────────────────────────────────────────────────────────────────────────────

    private static MapManager LoadShippedMaps()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps"));
        var manager = new MapManager(maps, prefabs);
        manager.Initialize();
        return manager;
    }

    private static (GameServer server, CommandHandler commands, MapManager maps, SessionManager sessions) BuildCommandStack()
    {
        var maps = LoadShippedMaps();
        var sessions = new SessionManager();
        // Never started: no socket is bound, only the command buffer and the reply callback run.
        var server = new GameServer(new StubUserRepository());
        return (server, new CommandHandler(sessions, maps, server), maps, sessions);
    }

    private static UserSession SpawnTestPlayer(MapManager maps, SessionManager sessions, int connectionId, UserRole role)
    {
        Assert.True(maps.TryGetMap("default", out var world, out _, out _, out _));
        var entity = world.Create(
            new Transform { Position = new Vector3(0, 2, 0), Rotation = Quaternion.Identity },
            new Velocity { Linear = Vector3.Zero },
            new PlayerComponent { ConnectionId = connectionId, Username = "tester", Role = role },
            EntityType.Player);
        maps.IndexEntity("default", entity);

        var session = new UserSession { ConnectionId = connectionId, Username = "tester", Role = role, Entity = entity };
        sessions.AddSession(connectionId, session);
        return session;
    }

    private static EntityDefinition StaticWall(int id, Vector3 position) => new()
    {
        EntityId = id,
        Type = EntityType.StaticObject,
        Transform = new Transform { Position = position, Rotation = Quaternion.Identity },
        Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(2, 3, 2), IsSolid = true }
    };

    private static EntityDefinition NoisyProp(int id, Vector3 position)
    {
        var def = StaticWall(id, position);
        def.SoundEmitter = new SoundEmitterComponent { SoundId = "hum", Mode = PlaybackMode.LoopOne, Volume = 1f, Range = 20f };
        return def;
    }

    private sealed class StubUserRepository : IUserRepository
    {
        public UserData? GetUser(string username) => null;
        public bool AddUser(string username, string password, UserRole role) => true;
        public bool VerifyPassword(string username, string password) => false;
        public bool SetPassword(string username, string newPassword) => false;
    }

    private sealed class TempDatabase : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"openfps-test-{Guid.NewGuid():N}.db");

        public DbContextOptions<AppDbContext> Options =>
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_path}").Options;

        public void Dispose()
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(_path)) File.Delete(_path); } catch { /* the OS will get it */ }
        }
    }
}
