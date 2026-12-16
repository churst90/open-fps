// The interact key and what it reaches: doors, seats, taps, hobs and pushing.
using System.Numerics;
using LiteNetLib;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Systems;
using OpenFPS.Models;
using OpenFPS.Sound;

namespace OpenFPS.Server;

public partial class GameServer
{
    /// <summary>
    /// The interact key: a tap, a door, getting in or out, picking up, shutting a door, in that order.
    /// Queued for the tick thread: reading the Arch world from the network thread raced the simulation.
    /// </summary>
    private void HandleInteract(NetPeer peer, InteractRequest interact)
    {
        if (!_sessions.TryGetSession(peer.Id, out var session)) return;

        EnqueueCommand(() =>
        {
            void Say(string text) =>
                _network.SendMessage(peer, new TextEvent { Text = text }, DeliveryMethod.ReliableOrdered);

            if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out var grid, out _)
                || session.Entity == Entity.Null || !world.IsAlive(session.Entity))
            {
                Say("You are not in the world yet.");
                return;
            }

            var position = world.Get<Transform>(session.Entity).Position;

            // Holding a cart, E lets go of it before anything else, as E gets you out of a seat.
            if (_pushing.LetGo(session, out string letGo)) { Say(letGo); return; }

            // A tap you are standing at first: it needs you right beside it (TapReach), so it never takes
            // the key from a door across the room, and a door five metres off would otherwise always win.
            // Holding a pan there, E fills it instead: the tap runs until it holds what you asked (docs/COOKING.md 3).
            // A hob beside the sink takes the key when it is the nearer of the two.
            // Reach is a hand's: nothing solid between (HandReach), so a hob behind a wall is not lit from the street.
            var view = ServerPhysicsView.Of(world, grid);
            int body = session.Entity.Id;
            var tapNear = TapInReach(world, view, body, position);
            var hobNear = Cookware.HobInReach(world, view, body, position, Cookware.HobReach);
            bool hobFirst = hobNear is { } h && (tapNear is not { } tp || FlatDistance(world, h, position) < FlatDistance(world, tp, position));
            if (!hobFirst)
            {
                if (FillAtTap(session, null, Say)) return;
                if (ToggleTapInReach(world, position, Say, view, body)) return;
            }

            // A gas hob you are standing at, the same way: its knobs are under your hand. With a pan on it, E turns
            // the knob under the pan set down last: high, medium, low, off.
            if (_hands.PansAtHob(session))
            {
                _hands.Heat(session, "", -1, Clock.WorldTime, out string turned, out var turnedHob);
                if (turnedHob != Entity.Null) SyncAudioComponent(turnedHob.Id);
                if (turned.Length > 0) Say(turned);
                return;
            }
            if (TurnHobInReach(world, view, body, position, Say)) return;

            // A handle you stand at: its reach is an arm's, so it never takes the key from a door across the bay
            // (docs/CONTACT_IN_TIME.md section 11, step 4).
            if (_pushing.TakeNearest(session, out string pushed)) { Say(pushed); return; }

            float yaw = world.Has<PlayerComponent>(session.Entity) ? world.Get<PlayerComponent>(session.Entity).Yaw : 0f;

            // Then a shut door in reach, from a seat the one beside you: once to open it, again to get
            // in or out.
            var door = ShutDoorInReach(world, position, yaw, out Vector3 doorAt, out string doorName);
            if (world.Has<OccupantComponent>(session.Entity))
            {
                if (door != null && OpenDoor(world, door.Value, doorName, position, session.Entity, Say)) return;
                _seats.Exit(session, out string leaving);
                Say(leaving);
                return;
            }
            // Beside a car the client usually points at one of its doors; either names the car.
            int root = -1;
            Vector3 carAt = default;
            if (interact.TargetEntityId.HasValue) root = RootOf(session.CurrentMapId, interact.TargetEntityId.Value, out carAt);
            if (root < 0) root = _seats.NearestEnterable(session.CurrentMapId, position, OccupancyService.BoardingRange, out carAt);

            // A shut door and a car both in reach: the one you face wins, else the nearer (Cody,
            // 2026-10-08: E beside a car opened the apartment door behind him).
            if (door != null && (root < 0 || Prefer(position, yaw, doorAt, carAt))
                && OpenDoor(world, door.Value, doorName, position, session.Entity, Say)) return;

            if (root >= 0)
            {
                _seats.Enter(session, root, null, out string entering);
                Say(entering);
                return;
            }

            // Something at your feet, before shutting a door: it is far likelier what you meant (Cody,
            // 2026-10-04: a dropped gun could not be picked up with E).
            if (_hands.TakeWithin(session, PhysicsConstants.PickUpReach, out string took)) { Say(took); return; }

            // Last, an open door in reach is shut: beside a house E opens it and E again shuts it.
            if (CloseDoorInReach(world, position, yaw, session.Entity, Say)) return;

            if (interact.TargetEntityId.HasValue
                && _maps.TryGetMap(session.CurrentMapId, out var w, out _, out _, out var lookup)
                && lookup.TryGetValue(interact.TargetEntityId.Value, out var target)
                && w.Has<Transform>(target)
                && Vector3.Distance(position, w.Get<Transform>(target).Position) > PhysicsConstants.InteractionRange)
            {
                Say("Too far away.");
                return;
            }

        });
    }

    /// <summary>
    /// The shut door within arm's length that opens by hand and that you mean: the one you face, else the
    /// nearer (<see cref="Prefer"/>), measured to its doorway on your floor. Only shut doors, so once one is
    /// open the key moves on to getting in or out. Cody, 2026-10-10, in Marlow Tower's floor 3 corridor:
    /// between two flats' doors, a hand's breadth nearer the one behind him, E opened that one.
    /// </summary>
    internal static Entity? ShutDoorInReach(World world, Vector3 position, float yaw, out Vector3 at, out string name)
        => DoorInReach(world, position, yaw, open: false, out at, out name);

    /// <summary>A door that opens by hand within reach, shut or open, the one meant (see ShutDoorInReach).
    /// Measured to the doorway, where it shuts, not to the leaf where it has swung; in the world's frame, since a
    /// door in a building keeps its shut pose in the building's.</summary>
    private static Entity? DoorInReach(World world, Vector3 position, float yaw, bool open, out Vector3 at, out string name)
    {
        Entity? chosen = null;
        Vector3 found = default;
        string named = "door";
        world.Query(new QueryDescription().WithAll<Transform, DoorComponent>(), (Entity e, ref Transform t, ref DoorComponent d) =>
        {
            if ((d.Target > 0f) != open) return;          // shut and shutting, or open and opening
            if (!DoorSystem.OpensByHand(d)) return;       // it opens for you, or for the lift
            DoorSystem.Doorway(world, e, out var doorway, out _);
            float distance = MathF.Min(Vector3.Distance(position, t.Position), Vector3.Distance(position, doorway));
            if (distance > PhysicsConstants.InteractionRange) return;
            // A door on the floor above or below is not one you can reach, however near in plan.
            float up = doorway.Y - position.Y;
            if (up < -DoorBelowFeet || up > DoorFloorReach) return;
            if (chosen != null && !Prefer(position, yaw, doorway, found)) return;
            chosen = e; found = doorway;
            named = world.Has<IdentityComponent>(e) && !string.IsNullOrWhiteSpace(world.Get<IdentityComponent>(e).Name)
                  ? world.Get<IdentityComponent>(e).Name : "door";
        });
        at = found; name = named;
        return chosen;
    }

    /// <summary>Opens a door and says so.</summary>
    private static bool OpenDoor(World world, Entity door, string name, Vector3 position, Entity who, Action<string> say)
    {
        if (!DoorSystem.Set(world, door, open: true, by: position, who: who)) return false;
        var opened = world.Get<DoorComponent>(door);
        say(DoorSystem.OpenedPhrase(opened, name) + "."
            + (DoorSystem.InTheWay(world, door, 1f, who) != null ? " Someone is in the way of it." : ""));
        return true;
    }

    /// <summary>
    /// Whether <paramref name="a"/> is meant over <paramref name="b"/> by someone at <paramref name="from"/>
    /// facing <paramref name="yaw"/>: the one in front of you, and when both or neither are, the nearer.
    /// Measured across the floor, so a door's height does not count against it.
    /// </summary>
    internal static bool Prefer(Vector3 from, float yaw, Vector3 a, Vector3 b)
    {
        bool aAhead = InFront(from, yaw, a), bAhead = InFront(from, yaw, b);
        if (aAhead != bAhead) return aAhead;
        return Flat(a - from).LengthSquared() <= Flat(b - from).LengthSquared();

        static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);
    }

    /// <summary>Whether <paramref name="to"/> is in front of someone at <paramref name="from"/> facing
    /// <paramref name="yaw"/>: the same cone every "in front of you" question uses (doors, cars, taps).
    /// Measured across the floor.</summary>
    internal static bool InFront(Vector3 from, float yaw, Vector3 to)
    {
        var toward = new Vector3(to.X - from.X, 0f, to.Z - from.Z);
        if (toward.LengthSquared() < 1e-4f) return true;   // standing on it
        var forward = ScopeMath.Forward(yaw, 0f);
        return Vector3.Dot(Vector3.Normalize(toward), Vector3.Normalize(new Vector3(forward.X, 0f, forward.Z))) >= MathF.Cos(FacingHalfAngle);
    }

    /// <summary>
    /// Turns the tap you are standing at on, or off (running water with a tap: RunningWaterSpec.Tap). The
    /// tap's flow is its emitter's SynthRunning, which every client reads from the definition, so the
    /// definition goes out again; the basin under it fills and drains on each client from that one flag.
    /// The plug is its own control (Shift+E, CommandHandler.HandleKnock) and is not touched here.
    /// </summary>
    internal bool ToggleTapInReach(World world, Vector3 position, Action<string> say, IPhysicsWorld? view = null, int body = -1)
    {
        var nearest = TapInReach(world, view, body, position);
        if (nearest == null) return false;
        ref var tap = ref world.Get<SoundEmitterComponent>(nearest.Value);
        tap.SynthRunning = !tap.SynthRunning;
        SyncAudioComponent(nearest.Value.Id);
        string name = world.Has<IdentityComponent>(nearest.Value) && !string.IsNullOrWhiteSpace(world.Get<IdentityComponent>(nearest.Value).Name)
            ? world.Get<IdentityComponent>(nearest.Value).Name : "tap";
        say($"You turn the {name.ToLowerInvariant()} {(tap.SynthRunning ? "on" : "off")}.");
        return true;
    }

    private static float FlatDistance(World world, Entity e, Vector3 from)
    {
        var p = world.Get<Transform>(e).Position;
        return MathF.Sqrt((p.X - from.X) * (p.X - from.X) + (p.Z - from.Z) * (p.Z - from.Z));
    }

    /// <summary>The nearest tap within <see cref="TapReach"/> along the floor of the body <paramref name="body"/>, with
    /// no wall between (<see cref="HandReach"/>; a null <paramref name="view"/> skips that).</summary>
    private Entity? TapInReach(World world, IPhysicsWorld? view, int body, Vector3 position)
    {
        Entity? nearest = null;
        float best = TapReach;
        world.Query(new QueryDescription().WithAll<Transform, SoundEmitterComponent>(), (Entity e, ref Transform t, ref SoundEmitterComponent em) =>
        {
            if (!IsTap(em.SoundId)) return;
            float dx = t.Position.X - position.X, dz = t.Position.Z - position.Z;
            float distance = MathF.Sqrt(dx * dx + dz * dz);
            if (distance > best || MathF.Abs(t.Position.Y - position.Y) > 2.5f) return;
            if (!HandReach.Clear(view, body, position, world, e)) return;
            best = distance; nearest = e;
        });
        return nearest;
    }

    /// <summary>
    /// Fills the pan or kettle you hold at the tap you stand at (E at a tap holding one, and /fill). The tap runs
    /// at its own flow (RunningWaterSpec.Tap) for as long as the water takes, so every client hears it, and is
    /// left as it was. Without a number, three quarters of the room left. False with no pan in hand or no tap in
    /// reach; the caller then does what it would have.
    /// </summary>
    internal bool FillAtTap(UserSession session, float? litres, Action<string> say)
    {
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out var grid, out _)
            || session.Entity == Entity.Null || !world.IsAlive(session.Entity)) return false;
        if (_hands.HeldPan(session) is not { } pan) return false;
        var position = world.Get<Transform>(session.Entity).Position;
        if (TapInReach(world, ServerPhysicsView.Of(world, grid), session.Entity.Id, position) is not { } tapEntity) return false;
        string panName = world.Has<IdentityComponent>(pan) ? world.Get<IdentityComponent>(pan).Name.ToLowerInvariant() : "pan";
        if (!_filling.Add(pan.Id)) { say($"The {panName} is filling."); return true; }

        float room = _hands.PanRoom(session, pan);
        float want = MathF.Min(room, litres ?? room * 0.75f);
        if (want < 0.01f) { _filling.Remove(pan.Id); say($"The {panName} is full."); return true; }
        ref var tap = ref world.Get<SoundEmitterComponent>(tapEntity);
        float flow = TapSpec(tap.SoundId)?.Tap?.OpenLitresPerSecond ?? 0.12f;
        bool wasRunning = tap.SynthRunning;
        tap.SynthRunning = true;
        SyncAudioComponent(tapEntity.Id);
        say($"You hold the {panName} under the tap.");
        string mapId = session.CurrentMapId;
        int tapId = tapEntity.Id;
        After(TimeSpan.FromSeconds(want / MathF.Max(0.01f, flow)), () =>
        {
            _filling.Remove(pan.Id);
            if (!wasRunning && _maps.TryGetMap(mapId, out var w, out _, out _, out var lookup)
                && lookup.TryGetValue(tapId, out var t) && w.IsAlive(t) && w.Has<SoundEmitterComponent>(t))
            {
                w.Get<SoundEmitterComponent>(t).SynthRunning = false;
                SyncAudioComponent(mapId, tapId);
            }
            // Carried off or put down meanwhile: what ran went down the drain.
            if (_hands.HeldPan(session) is not { } still || still != pan) return;
            float holds = _hands.Water(session, pan, want);
            say($"The {panName} has {UnitWords.Volume(holds, session.Units)} of water in it.");
        });
        return true;
    }

    /// <summary>
    /// Lights the next burner of the hob you are standing at, or with every burner lit turns them all off
    /// (HobControls). The hob's state is its emitter's key: the settings, and when they changed on the shared
    /// clock, so every client hears the knob turned, the sparks and the light-up at the same moment.
    /// </summary>
    private bool TurnHobInReach(World world, IPhysicsWorld view, int body, Vector3 position, Action<string> say)
    {
        var nearest = Cookware.HobInReach(world, view, body, position, Cookware.HobReach);
        if (nearest == null) return false;
        ref var hob = ref world.Get<SoundEmitterComponent>(nearest.Value);
        string line;
        try { line = HobControls.Press(hob.SoundId, Clock.WorldTime, ModelLibrary.Presets, out string key); hob.SoundId = key; }
        catch (ArgumentException) { return false; }
        hob.SynthRunning = HobKey.TryParse(hob.SoundId, out var state) && state.AnyOn;
        SyncAudioComponent(nearest.Value.Id);
        if (line.Length > 0) say(line);
        return true;
    }

    /// <summary>The running water a tap's sound id names, or null for anything else. One parse per id.</summary>
    private static RunningWaterSpec? TapSpec(string? soundId)
    {
        if (!ModelKindTable.Is(soundId, ModelSynth.Flow)) return null;
        return TapSpecs.GetOrAdd(soundId!, static id =>
        {
            try
            {
                var spec = OpenFPS.Models.ModelLibrary.Presets.Flow(ModelKindTable.KindOf(id)!.Rest(id));
                return spec.Tap != null ? spec : null;
            }
            catch (Exception ex)
            {
                ModelKindTable.Fail(id, ex.Message);
                return null;
            }
        });
    }

    /// <summary>Whether a sound id is running water with a tap a person turns.</summary>
    internal static bool IsTap(string? soundId) => TapSpec(soundId) != null;

    /// <summary>Whether a tap's basin has a plug a person can work (every basin here does: a sink, a washbasin,
    /// a shower tray). A tap with no basin is not one.</summary>
    internal static bool TapHasBasin(string? soundId) => TapSpec(soundId)?.Basin != null;

    /// <summary>Shuts the open door within arm's length that you mean (the one you face, else the nearer),
    /// if there is one, unless somebody is in the way of the leaf: then says so, and leaves it open.</summary>
    private static bool CloseDoorInReach(World world, Vector3 position, float yaw, Entity who, Action<string> say)
    {
        var nearest = DoorInReach(world, position, yaw, open: true, out _, out string name);
        if (nearest == null) return false;
        if (DoorSystem.InTheWay(world, nearest.Value, 0f, who) is { } blocker)
        {
            say(DoorSystem.InTheWayLine(blocker, who, name));
            return true;
        }
        if (!DoorSystem.Set(world, nearest.Value, open: false, who: who)) return false;
        say($"You {(world.Get<DoorComponent>(nearest.Value).Slides ? "slide" : "shut")} the {name}{(world.Get<DoorComponent>(nearest.Value).Slides ? " shut" : "")}.");
        return true;
    }

    /// <summary>The composite an entity is or is part of, else -1: pointing at a door is pointing at the car,
    /// whose root is in the middle where nobody stands. <paramref name="at"/> is where the part pointed at is.</summary>
    private int RootOf(string mapId, int entityId, out Vector3 at)
    {
        at = default;
        if (!_maps.TryGetMap(mapId, out var world, out _, out _, out var lookup)) return -1;
        if (!lookup.TryGetValue(entityId, out var e) || !world.IsAlive(e)) return -1;
        if (world.Has<Transform>(e)) at = world.Get<Transform>(e).Position;
        if (world.Has<OccupancyComponent>(e)) return e.Id;
        if (world.Has<ParentComponent>(e))
        {
            int parentId = world.Get<ParentComponent>(e).ParentEntityId;
            if (lookup.TryGetValue(parentId, out var parent)
                && world.IsAlive(parent) && world.Has<OccupancyComponent>(parent)) return parentId;
        }
        return -1;
    }
}
