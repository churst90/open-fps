using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using Arch.Core;
using OpenFPS.Acoustics;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using Serilog;

namespace OpenFPS.Server.Systems;

/// <summary>
/// The server's body worlds (docs/PHYSICS_BOUNDARY.md 18.2 step 7, 18.11): one per loaded map, with the map's own
/// gravity, its tiles and door leaves as Jolt meshes through <see cref="PieceBodies"/>, stepped once a server tick,
/// and its contacts delivered into the map's <see cref="ContactStream"/>. Only things that are moving live in it: a
/// dropped or thrown item is a dynamic body while it flies and bounces, and when the solver puts it to sleep the
/// body leaves the world and the item lies where it stopped, the Transform everything else reads unchanged.
///
/// <para>Heavy work is off the tick. A tile's or leaf's shapes are built on one worker thread per map
/// (<see cref="PieceBodies.Prepare"/>), and the tick only registers shapes and adds bodies four at a time
/// (<see cref="PieceBodies.Pump"/>), rebuilding the broad phase once per tile; that is the 18.7 way the 18 to 72 ms
/// first-add spikes are kept out of a tick. A map is not ready for a body until every tile it has is in and the
/// queue is empty, so a drop during the first seconds of a map is the old scripted drop, never a fall through a
/// floor that is still being made.</para>
///
/// <para>One thread owns each map's world (the tick that steps it). <see cref="TryLaunch"/> may be called from that
/// thread between ticks, as a command is handled at the top of one.</para>
/// </summary>
public static class BodyWorldSystem
{
    /// <summary>Bodies a map may add in one tick, so a tile arrives over a few ticks (18.7: 514 city leaves cost
    /// 2 ms at four a call).</summary>
    public const int BodiesPerTick = 4;

    private static readonly ConditionalWeakTable<World, MapBodies> _states = new();

    /// <summary>Swinging door leaves as hinged bodies (docs/PHYSICS_BOUNDARY.md 18.19). On since Cody approved the renders
    /// (2026-12-08); OPENFPS_DOOR_BODIES=0 turns them off and the leaves swing as the old lerp.</summary>
    public static bool DoorBodies { get; set; } = System.Environment.GetEnvironmentVariable("OPENFPS_DOOR_BODIES") != "0";

    /// <summary>The map's moving door leaves, when the lever is on and the map's world is ready; null otherwise, and the doors
    /// then move as they always did.</summary>
    public static DoorLeafBodies? DoorLeaves(World world)
        => DoorBodies && _states.TryGetValue(world, out var state) && state.Ready ? state.Doors : null;

    /// <summary>
    /// Whether people fall as parts (docs/PHYSICS_BOUNDARY.md 18.16): the sound of a body going down is then the parts' own
    /// contacts, and a hit on a person is taken by the part it lands on. Off, the scripted fall (CombatService.BodyFall) is
    /// heard as before; it stays the default until Cody has heard the parts (OPENFPS_BODY_FALLS=1 turns them on).
    /// </summary>
    public static bool BodyFalls { get; set; } = System.Environment.GetEnvironmentVariable("OPENFPS_BODY_FALLS") == "1";

    /// <summary>
    /// The person goes down as parts: limp, with the velocity they had. False (the caller keeps the scripted fall) when the lever
    /// is off or the map's ground is not all in.
    /// </summary>
    public static bool TryFell(World world, Entity person, Vector3 velocity)
    {
        if (!BodyFalls || !_states.TryGetValue(world, out var state) || !state.Ready || !world.Has<Transform>(person)) return false;
        var t = world.Get<Transform>(person);
        state.People.Fell(person, t.Position, PeopleBodies.Yaw(t), velocity);
        return true;
    }

    /// <summary>
    /// A blow of <paramref name="impulse"/> (N s) at <paramref name="point"/> on a person: the part it lands on takes it and the
    /// joints hold the rest, and they fall if it sends them past recovery. False when the lever is off or there is no body world.
    /// </summary>
    public static bool TryStrike(World world, Entity person, Vector3 impulse, Vector3 point, out PartId part, out bool fell)
    {
        part = PartId.Trunk;
        fell = false;
        if (!BodyFalls || !_states.TryGetValue(world, out var state) || !state.Ready || !world.Has<Transform>(person)) return false;
        var t = world.Get<Transform>(person);
        var walking = world.Has<Velocity>(person) ? world.Get<Velocity>(person).Linear : Vector3.Zero;
        part = state.People.Struck(person, t.Position, PeopleBodies.Yaw(t), walking, impulse, point, out fell);
        return true;
    }

    /// <summary>How many people are parts on this map now.</summary>
    public static int PeopleCount(World world) => _states.TryGetValue(world, out var state) ? state.People.Count : 0;

    /// <summary>How many item bodies are moving on this map.</summary>
    public static int MovingCount(World world) => _states.TryGetValue(world, out var state) ? state.MovingCount : 0;

    /// <summary>Whether this item is one of them, a body in the world now.</summary>
    public static bool IsMoving(World world, Entity item)
        => _states.TryGetValue(world, out var state) && state.IsMoving(item);

    /// <summary>Whether the map's body world is up, its ground and leaves all in: a drop can become a body.</summary>
    public static bool IsReady(World world) => _states.TryGetValue(world, out var state) && state.Ready;

    /// <summary>
    /// The item leaves the hand as a dynamic body at its own pose with this velocity. False (with the reason) when
    /// the map has no body world yet, its ground is not all in, or the thing is not an item: the caller keeps the
    /// old scripted drop for that one.
    /// </summary>
    public static bool TryLaunch(World world, Entity item, string name, Vector3 velocity, out string why)
    {
        why = "";
        if (!_states.TryGetValue(world, out var state)) { why = "the map has no body world"; return false; }
        if (!state.Ready) { why = "the map's ground is still being made"; return false; }
        return state.Launch(world, item, name, velocity, out why);
    }

    /// <summary>
    /// <paramref name="person"/> takes hold of the pushed thing's handle (docs/CONTACT_IN_TIME.md section 11, step 4):
    /// the thing becomes a body if it is not one, and the person gets a <see cref="PushingComponent"/>, standing where
    /// it says. False (with the reason) when the map's ground is not all in, the thing is not pushed, or somebody else
    /// has hold of it.
    /// </summary>
    public static bool TryTakeHold(World world, Entity thing, Entity person, out string why)
    {
        why = "";
        if (!_states.TryGetValue(world, out var state) || !state.Ready) { why = "the ground here is still being made"; return false; }
        return state.TakeHold(world, thing, person, out why);
    }

    /// <summary>The person lets go of what they push; it rolls on and stops by itself. Safe when they hold nothing.</summary>
    public static void LetGo(World world, Entity person)
    {
        if (_states.TryGetValue(world, out var state)) state.LetGo(world, person);
        else if (world.IsAlive(person) && world.Has<PushingComponent>(person)) world.Remove<PushingComponent>(person);
    }

    /// <summary>A pushed thing's wheels as the last step left them, or an empty span when it is not a body now (it
    /// stands still where it is).</summary>
    public static ReadOnlySpan<PushedWheelState> WheelsOf(World world, Entity thing)
        => _states.TryGetValue(world, out var state) ? state.WheelsOf(thing) : default;

    /// <summary>A pushed thing's wheels for the wire while it is held or rolling; none at rest.</summary>
    public static bool TryGetWheels(World world, Entity thing, out WheelState[]? wheels)
    {
        wheels = _states.TryGetValue(world, out var state) ? state.WireOf(thing) : null;
        return wheels is { Length: > 0 };
    }

    /// <summary>Where a pushed thing's handle is, from its entity alone (its collider is its parts list's box, its +Z
    /// along its length): the top of the frame at the handle.</summary>
    public static Vector3 HandleOf(World world, Entity thing, PushedBuild build)
    {
        var t = world.Get<Transform>(thing);
        var rotation = t.Rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : t.Rotation;
        return t.Position + Vector3.Transform(new Vector3(0f, build.HeightMetres / 2f, build.Body.HandleAlong), rotation);
    }

    /// <summary>Builds a map's body world before the tick loop starts, so the first tick does not pay for it.</summary>
    public static void Prepare(string mapId, World world, ServerGeometry? geometry)
    {
        if (geometry == null) return;
        _states.GetValue(world, w => new MapBodies(mapId, w, geometry.Builder.TileMetres));
    }

    /// <summary>
    /// One tick of a map's bodies, after the geometry has been synchronised and before the contact stream closes:
    /// the world follows the tiles and leaves, takes a few queued bodies, steps its four steps with the pushed things'
    /// wheels and hands before each, hears every contact that begins, and follows every flying item's and pushed
    /// thing's transform, letting go of the ones that have come to rest. <paramref name="told"/> says a line to a person
    /// (a cart pulled out of their hands).
    /// </summary>
    public static void Update(string mapId, World world, ServerGeometry? geometry, ContactStream contacts,
                              Action<int, string, IReadOnlyList<TransientSound>>? heard = null, Action<Entity, string>? told = null,
                              Action<Entity>? gone = null, Action<IReadOnlyList<Sliding>>? slid = null)
    {
        if (geometry == null) return;
        var state = _states.GetValue(world, w => new MapBodies(mapId, w, geometry.Builder.TileMetres));
        state.Update(world, geometry, contacts, heard, told, gone);
        slid?.Invoke(state.Slides);
    }

    /// <summary>A slide going on (18.25), and where its contact is, for who is in earshot.</summary>
    public readonly record struct Sliding(ContactSlide Slide, Vector3 At);

    /// <summary>How many ticks a thing must slip on a floor before its slide is heard: one tick of slip is a bounce's
    /// skid, already in its impact.</summary>
    public const int SlideStartTicks = 2;

    /// <summary>How many ticks a slide may lose its floor and still be the same slide: a hop over a joint.</summary>
    public const int SlideHopTicks = 3;

    /// <summary>The slides going on in a map now (a test rig's view).</summary>
    public static IReadOnlyList<Sliding> SlidesOf(World world)
        => _states.TryGetValue(world, out var state) ? state.Slides : Array.Empty<Sliding>();

    /// <summary>Frees a map's body world (a test rig, or the server's shutdown). Safe when there is none.</summary>
    public static void Forget(World world)
    {
        if (_states.TryGetValue(world, out var state) && _states.Remove(world)) state.Dispose();
    }

    private sealed class Flight
    {
        public Entity Item;
        public int Body;
        public int Shape;
        public string Name = "";
        public ItemShape ItemShape;
        public string Material = "Generic";
        public float MassKg;
        /// <summary>Its velocity at the end of the last tick: before a contact that began in this one.</summary>
        public Vector3 LastVelocity;
        /// <summary>Its slide (18.25): the key once heard ("" on a floor no slide is heard on), the ticks it has slipped
        /// and lost its floor, its fastest slip on a floor this tick (negative with none) and where.</summary>
        public string? SlideKey;
        public int SlideTicks, SlideMissing;
        public float SlipNow;
        public Vector3 SlideAt;
    }

    /// <summary>A thing that has gone into water and is being followed through it (<see cref="Immersion"/>).</summary>
    private sealed class Immersed
    {
        public Entity Item;
        public string Name = "";
        public Immersion.Body Body;
        public Immersion.State State;
        public WaterEntry.Pool Pool;
    }

    /// <summary>A pushed thing while it is a body: held, or rolling on after it was let go.</summary>
    private sealed class Ride
    {
        public Entity Thing;
        public PushedThing Body = null!;
        public Pusher? Pusher;
        public Entity Person;
        public float Still;
        /// <summary>Its wheels as the client hears them, made each tick it moves.</summary>
        public WheelState[] Wire = Array.Empty<WheelState>();
    }

    /// <summary>How far a person may be from where their hands put them before the thing is pulled out of their
    /// hands, metres: a cart that rolls away down a slope while its pusher is caught on a post.</summary>
    public const float PulledAwayMetres = 1f;

    /// <summary>How long a pushed thing let go must stand still before it stops being a body, seconds.</summary>
    public const float StillSeconds = 1f;

    /// <summary>Under this it is standing still, m/s (and rad/s turning).</summary>
    public const float StillSpeed = 0.02f;

    // An entity's +Z is along a pushed thing's length; the body's +X is (PushedThing). A quarter turn about up takes
    // one to the other.
    private static readonly Quaternion QuarterTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);

    private sealed class MapBodies : IDisposable
    {
        private readonly string _mapId;
        private readonly BodyWorld _world;
        private readonly PieceBodies _pieces;
        private readonly Dictionary<int, Flight> _flights = new();
        private readonly Dictionary<Entity, Immersed> _immersed = new();
        private readonly List<Entity> _lost = new();
        private readonly Dictionary<Entity, Ride> _rides = new();
        private readonly Action _beforeStep;
        public readonly PeopleBodies People;
        public readonly DoorLeafBodies Doors;

        // Prepared pieces, by tile (key and signature) and by a leaf build's signature, waiting for the tick that
        // hands them to the feeder. Shapes are made on the worker (PieceBodies.Prepare) and never on the tick.
        private readonly object _gate = new();
        private readonly Dictionary<(TileKey Key, ulong Signature), PreparedPiece> _tilesReady = new();
        private readonly Dictionary<ulong, PreparedPiece> _leavesReady = new();
        private readonly HashSet<(TileKey Key, ulong Signature)> _tilesComing = new();
        private readonly HashSet<ulong> _leavesComing = new();
        // What the world holds this tick: a piece is a leaf or a tile by whether an instance owns it, and the
        // prepared callback only receives the piece (PieceBodies.Follow's shape).
        private readonly HashSet<(TileKey Key, ulong Signature)> _tilesWanted = new();
        private readonly HashSet<ulong> _leavesWanted = new();
        private readonly ConcurrentQueue<PendingPiece> _work = new();
        private readonly SemaphoreSlim _wake = new(0);
        private readonly Thread _worker;
        private readonly float _minimumY;
        private int _wantedTiles;
        private long _followedVersion = -1;
        private int _followedPasses;
        private int _followedLacking;
        private volatile bool _disposed;

        private readonly record struct PendingPiece(bool Leaf, TileKey Key, ulong Signature, GeometryPiece Piece);

        public MapBodies(string mapId, World world, float tileMetres)
        {
            _mapId = mapId;
            _world = new BodyWorld(PhysicsConstants.GravityOf(world)) { ReportContacts = true };
            _pieces = new PieceBodies(_world);
            People = new PeopleBodies(_world);
            Doors = new DoorLeafBodies(_world, _pieces);
            _beforeStep = () => { PushRides(); People.Drive(); Doors.Drive(); };
            float lowest = float.MinValue;
            world.Query(new QueryDescription().WithAll<ZoneComponent>(), (ref ZoneComponent zone) => lowest = MathF.Max(lowest, zone.MinimumY));
            _minimumY = lowest;
            // One worker a map, below normal priority: building a tile's tree must not take the tick's time or a
            // player's keystroke. It ends when the map is forgotten.
            _worker = new Thread(Work) { IsBackground = true, Name = $"bodies {mapId}", Priority = ThreadPriority.BelowNormal };
            _worker.Start();
            Log.Information("Bodies on {Map}: a world at {Gravity:F3} m/s^2.", mapId, _world.Gravity);
        }

        public int MovingCount => _flights.Count;

        /// <summary>The slides after the last tick.</summary>
        public readonly List<Sliding> Slides = new();

        public bool Ready => !_disposed && _wantedTiles > 0 && _pieces.TileCount >= _wantedTiles && _pieces.PendingBodies == 0;

        public bool IsMoving(Entity item)
        {
            if (_immersed.ContainsKey(item)) return true;
            foreach (var flight in _flights.Values) if (flight.Item == item) return true;
            return false;
        }

        public int ImmersedCount => _immersed.Count;

        public void Update(World world, ServerGeometry geometry, ContactStream contacts,
                           Action<int, string, IReadOnlyList<TransientSound>>? heard, Action<Entity, string>? told,
                           Action<Entity>? gone)
        {
            if (_disposed) return;
            // The geometry is a new world only when something in it moved or came or went; the same world as the last two
            // ticks, with every piece it names in, gives the same sets and the same poses, so they are kept. Two, not
            // one: the first tick after a change still has to move the leaves to where they now stand and hold them
            // there (a leaf moved to a pose it is already at has no velocity left).
            long version = geometry.World.Version;
            bool kept = version == _followedVersion && _followedPasses >= 2 && _followedLacking == 0;
            PerfProbe.Count(kept ? "bodies.kept" : "bodies.followed");
            if (!kept)
            {
                using (PerfProbe.Measure("bodies.wanted"))
                {
                    _tilesWanted.Clear();
                    _leavesWanted.Clear();
                    int wanted = 0;
                    foreach (ref readonly var inst in geometry.World.Instances)
                    {
                        if (inst.Piece.IsEmpty) continue;
                        if (inst.Owner >= 0) _leavesWanted.Add(inst.Piece.Signature);
                        else { _tilesWanted.Add((inst.Piece.Key, inst.Piece.Signature)); wanted++; }
                    }
                    _wantedTiles = wanted;
                }
                // Nothing here is heavy: the difference to the last world, and a few bodies of the queue.
                using (PerfProbe.Measure("bodies.follow")) _followedLacking = _pieces.Follow(geometry.World, Prepared);
                _followedPasses = version == _followedVersion ? _followedPasses + 1 : 1;
                _followedVersion = version;
            }
            using (PerfProbe.Measure("bodies.pump")) _pieces.Pump(BodiesPerTick);

            Intend(world);
            if (Doors.Count > 0) WakeItemsInTheSwing(world);
            using (PerfProbe.Measure("bodies.tick")) _world.Tick(contacts, _beforeStep);
            Doors.Observe();
            using (PerfProbe.Measure("bodies.sounded")) { Sounded(world, geometry.World, contacts, heard);
            Slid(geometry.World, contacts); }
            if (heard != null) People.Sounded(contacts, heard);
            using (PerfProbe.Measure("bodies.people")) People.Follow(world);
            FollowFlights(world);
            FollowImmersed(world, gone);
            FollowRides(world, told);
        }

        // ═══ Pushed things ════════════════════════════════════════════════════════════════════════

        public bool TakeHold(World world, Entity thing, Entity person, out string why)
        {
            why = "";
            if (!world.IsAlive(thing) || !world.Has<PushedComponent>(thing) || PushedBuild.Named(world.Get<PushedComponent>(thing).Key) is not { } build)
            { why = "that is not a thing to push"; return false; }
            if (_rides.TryGetValue(thing, out var ride) && ride.Pusher != null && ride.Person != person)
            { why = "somebody else has hold of it"; return false; }
            LetGo(world, person);
            if (ride == null)
            {
                var t = world.Get<Transform>(thing);
                var rotation = t.Rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : t.Rotation;
                var up = Vector3.Transform(Vector3.UnitY, rotation);
                var heading = Vector3.Transform(Vector3.UnitZ, rotation);
                // PushedThing's yaw is to the left of +X, its heading (cos, 0, -sin).
                float yaw = MathF.Atan2(-heading.Z, heading.X);
                ride = new Ride { Thing = thing, Body = new PushedThing(_world, build.Body, t.Position - up * (build.HeightMetres / 2f), yaw) };
                _rides[thing] = ride;
            }
            ride.Pusher = new Pusher(ride.Body);
            ride.Person = person;
            ride.Still = 0f;
            var pushing = new PushingComponent { Thing = thing.Id, Stand = ride.Pusher.Stand, Way = ride.Pusher.Way };
            if (world.Has<PushingComponent>(person)) world.Set(person, pushing);
            else world.Add(person, pushing);
            return true;
        }

        public void LetGo(World world, Entity person)
        {
            foreach (var ride in _rides.Values)
                if (ride.Pusher != null && ride.Person == person) { ride.Pusher = null; ride.Person = Entity.Null; }
            if (world.IsAlive(person) && world.Has<PushingComponent>(person)) world.Remove<PushingComponent>(person);
        }

        public ReadOnlySpan<PushedWheelState> WheelsOf(Entity thing)
            => _rides.TryGetValue(thing, out var ride) ? ride.Body.Wheels : default;

        public WheelState[]? WireOf(Entity thing) => _rides.TryGetValue(thing, out var ride) ? ride.Wire : null;

        /// <summary>Each wheel as a car's goes on the wire: its load, its roll as a spin of its own radius, its sideways
        /// slip as an angle, the surface under it and its swivel.</summary>
        private static void Encode(Ride ride)
        {
            var wheels = ride.Body.Wheels;
            if (ride.Wire.Length != wheels.Length) ride.Wire = new WheelState[wheels.Length];
            for (int i = 0; i < wheels.Length; i++)
            {
                var w = wheels[i];
                float radius = ride.Body.Frame.Wheels[i].Radius;
                ride.Wire[i] = w.Grounded
                    ? WheelState.Encode(w.Load, w.Speed / radius, 0f, MathF.Atan2(w.Slip, MathF.Max(MathF.Abs(w.Speed), 0.05f)),
                                        OpenFPS.Materials.RoadSurfaces.IndexOf(w.Surface), 0f, swivel: w.Swivel)
                    : WheelState.Encode(0f, w.Speed / radius, 0f, 0f, 0, 0f, swivel: w.Swivel);
            }
        }

        /// <summary>What each person holding a thing means this tick, and where their body got to.</summary>
        private void Intend(World world)
        {
            foreach (var ride in _rides.Values)
            {
                if (ride.Pusher == null) continue;
                var person = ride.Person;
                if (!world.IsAlive(person) || !world.Has<PushingComponent>(person) || world.Get<PushingComponent>(person).Thing != ride.Thing.Id
                    || world.Has<DeadComponent>(person))
                {
                    // A pusher who died lets go, or they would come back walked to the handle.
                    if (world.IsAlive(person) && world.Has<PushingComponent>(person)
                        && world.Get<PushingComponent>(person).Thing == ride.Thing.Id) world.Remove<PushingComponent>(person);
                    ride.Pusher = null;
                    ride.Person = Entity.Null;
                    continue;
                }
                var pushing = world.Get<PushingComponent>(person);
                ride.Pusher.Forward = pushing.Forward;
                ride.Pusher.Turn = pushing.Turn;
                ride.Pusher.Run = pushing.Run;
                ride.Pusher.Stood(world.Get<Transform>(person).Position);
            }
        }

        private void PushRides()
        {
            foreach (var ride in _rides.Values) ride.Body.Push(ride.Pusher?.Next());
        }

        /// <summary>Follows every pushed thing's transform and tells its pusher where to stand; one let go and come to
        /// rest stops being a body and stands where it stopped.</summary>
        private void FollowRides(World world, Action<Entity, string>? told)
        {
            if (_rides.Count == 0) return;
            foreach (var ride in _rides.Values.ToList())
            {
                if (!world.IsAlive(ride.Thing)) { RemoveRide(world, ride); continue; }
                var state = _world.State(ride.Body.Body);
                var up = Vector3.Transform(Vector3.UnitY, state.Orientation);
                var t = world.Get<Transform>(ride.Thing);
                // The entity's box is the whole thing, wheels and all; the body is the frame above them.
                t.Position = state.Position - up * (ride.Body.Frame.MountHeight / 2f);
                t.Rotation = Quaternion.Concatenate(QuarterTurn, state.Orientation);
                t.IsDirty = true;
                world.Set(ride.Thing, t);
                if (world.Has<Velocity>(ride.Thing)) world.Set(ride.Thing, new Velocity { Linear = state.Velocity });
                Encode(ride);

                if (_minimumY > float.MinValue && state.Position.Y < _minimumY - 1f) { RemoveRide(world, ride); continue; }

                if (ride.Pusher is { } pusher)
                {
                    var person = ride.Person;
                    var stand = pusher.Stand;
                    var at = world.Get<Transform>(person).Position;
                    if (Vector2.Distance(new Vector2(at.X, at.Z), new Vector2(stand.X, stand.Z)) > PulledAwayMetres)
                    {
                        LetGo(world, person);
                        told?.Invoke(person, $"The {Named(world, ride.Thing)} is pulled out of your hands.");
                        continue;
                    }
                    ref var pushing = ref world.Get<PushingComponent>(person);
                    pushing.Stand = stand;
                    pushing.Way = pusher.Way;
                    continue;
                }

                bool still = state.Velocity.Length() < StillSpeed && state.AngularVelocity.Length() < StillSpeed;
                ride.Still = still ? ride.Still + PhysicsConstants.FixedDeltaTime : 0f;
                if (state.Sleeping || ride.Still >= StillSeconds) RemoveRide(world, ride);
            }
        }

        private static string Named(World world, Entity thing)
            => world.Has<NameComponent>(thing) ? world.Get<NameComponent>(thing).Name.ToLowerInvariant() : "thing";

        private void RemoveRide(World world, Ride ride)
        {
            if (ride.Pusher != null) LetGo(world, ride.Person);
            _rides.Remove(ride.Thing);
            ride.Body.Remove();
            if (world.IsAlive(ride.Thing) && world.Has<Velocity>(ride.Thing)) world.Set(ride.Thing, new Velocity());
        }

        // ═══ Bodies for items ═════════════════════════════════════════════════════════════════════

        public bool Launch(World world, Entity item, string name, Vector3 velocity, out string why)
        {
            why = "";
            if (!DroppedThings.TryBody(world, item, out ItemShape itemShape, out float mass, out string material))
            { why = "not an item"; return false; }
            var t = world.Get<Transform>(item);
            var rotation = t.Rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : t.Rotation;
            int shape = _world.AddBox(itemShape.Size * 0.5f);
            int body;
            try
            {
                body = _world.Add(shape, BodyMotion.Dynamic, t.Position, rotation, material, mass);
            }
            catch
            {
                _world.RemoveShape(shape);
                throw;
            }
            _world.SetVelocity(body, velocity);
            _flights[body] = new Flight { Item = item, Body = body, Shape = shape, Name = name, ItemShape = itemShape,
                                          Material = material, MassKg = mass, LastVelocity = velocity };
            return true;
        }

        private static readonly QueryDescription Items = new QueryDescription().WithAll<ItemComponent, Transform>();
        private readonly List<Entity> _lying = new();

        /// <summary>
        /// Things lying where a moving door leaf sweeps become bodies, so the leaf meets them by contact. An item at rest is not a
        /// body (it leaves the world asleep), and a leaf cannot meet what is not in it. They stay while the leaf is near.
        /// </summary>
        private void WakeItemsInTheSwing(World world)
        {
            _lying.Clear();
            world.Query(Items, (Entity e, ref Transform t) =>
            {
                if (Doors.Near(t.Position, 0.5f)) _lying.Add(e);
            });
            foreach (var item in _lying)
            {
                if (world.Has<HeldComponent>(item) || world.Has<ContainedComponent>(item) || IsMoving(item)) continue;
                Launch(world, item, "", Vector3.Zero, out _);
            }
        }

        /// <summary>Follows every flying item's transform, and lets go of the body when the solver says it rests.</summary>
        private void FollowFlights(World world)
        {
            foreach (var flight in _flights.Values.ToList())
            {
                var item = flight.Item;
                if (!world.IsAlive(item) || world.Has<HeldComponent>(item) || world.Has<ContainedComponent>(item)) { Remove(flight); continue; }

                var state = _world.State(flight.Body);
                flight.LastVelocity = state.Velocity;
                var t = world.Get<Transform>(item);
                t.Position = state.Position;
                t.Rotation = state.Orientation;
                t.IsDirty = true;
                world.Set(item, t);
                if (world.Has<Velocity>(item))
                {
                    var v = world.Get<Velocity>(item);
                    v.Linear = state.Velocity;
                    world.Set(item, v);
                }

                // A body below the map's void has fallen through ground that was taken out from under it (a world
                // tile unloaded): it is gone, and the item is left where it was last seen.
                if (_minimumY > float.MinValue && state.Position.Y < _minimumY - 1f) { Remove(flight); continue; }
                // Asleep is at rest: Jolt's own half second under its sleep speed (measured in 18.9). The transform
                // above is its last pose, where the item now lies for everything else that reads it.
                if (state.Sleeping && !Doors.Near(state.Position, 0.5f)) Remove(flight);
            }
        }

        private void Remove(Flight flight)
        {
            _flights.Remove(flight.Body);
            _world.Remove(flight.Body);
            _world.RemoveShape(flight.Shape);
        }

        // ═══ Water ════════════════════════════════════════════════════════════════════════════════

        /// <summary>
        /// A flying thing has met water: its body leaves the solver, the entry is heard as a splash of its own mass,
        /// cross-section and speed (the law a round's water entry uses), and it goes on under <see cref="Immersion"/>.
        /// Water that is no box of the map's has no depth to follow it through: the thing splashes and is gone from
        /// play. False only when the thing no longer exists.
        /// </summary>
        private bool Enter(World world, Flight flight, ContactEvent contact, Action<int, string, IReadOnlyList<TransientSound>>? heard)
        {
            if (!world.IsAlive(flight.Item)) return false;
            bool found = WaterEntry.TryFindPool(world, contact.Point, out var pool);
            if (!found) pool = new WaterEntry.Pool(new Vector3(contact.Point.X, contact.Point.Y - 0.5f, contact.Point.Z), Quaternion.Identity, new Vector3(1000f, 0.5f, 1000f));
            // What it arrived at: its velocity at the end of the last tick, the closing speed if that is more.
            var velocity = flight.LastVelocity;
            if (contact.ClosingSpeed > velocity.Length()) velocity = Vector3.Normalize(velocity.LengthSquared() > 0f ? velocity : -Vector3.UnitY) * contact.ClosingSpeed;
            var body = WaterEntry.BodyOf(flight.ItemShape, flight.MassKg, flight.Material);
            float speed = velocity.Length();
            if (heard != null && speed >= ImpactAcoustics.MinimumSpeed)
            {
                var at = new Vector3(contact.Point.X, pool.SurfaceY, contact.Point.Z);
                heard(flight.Item.Id, flight.Name, BulletImpact.Sounds(WaterEntry.HitOf(contact.OtherSurface, body, speed), at, at));
            }
            var state = Immersion.Enter(body, contact.Point, pool.SurfaceY, velocity);
            Remove(flight);
            // Water no entity lays down has no bottom to rest on: the thing is out of play once it is in.
            if (!found) { _lost.Add(flight.Item); return true; }
            _immersed[flight.Item] = new Immersed { Item = flight.Item, Name = flight.Name, Body = body, State = state, Pool = pool };
            return true;
        }

        /// <summary>Follows each thing in water a tick: its fall or float, kept within the box's sides, its transform
        /// where it is; one that comes to rest on the bottom is out of reach for good, one that floats is a loose thing
        /// at the surface.</summary>
        private void FollowImmersed(World world, Action<Entity>? gone)
        {
            foreach (var lost in _lost) if (world.IsAlive(lost)) gone?.Invoke(lost);
            _lost.Clear();
            if (_immersed.Count == 0) return;
            float seconds = BodyWorld.StepsPerTick * BodyWorld.StepSeconds;
            foreach (var thing in _immersed.Values.ToList())
            {
                var item = thing.Item;
                if (!world.IsAlive(item) || world.Has<HeldComponent>(item) || world.Has<ContainedComponent>(item)) { _immersed.Remove(item); continue; }
                Immersion.Step(ref thing.State, thing.Body, thing.Pool.SurfaceY, thing.Pool.BottomY, _world.Gravity, seconds);
                thing.State.Position = thing.Pool.Within(thing.State.Position, 0.5f * WaterEntry.DiameterOf(thing.Body), out bool wall);
                if (wall) thing.State.Velocity = new Vector3(0f, thing.State.Velocity.Y, 0f);

                var t = world.Get<Transform>(item);
                t.Position = thing.State.Position;
                t.IsDirty = true;
                world.Set(item, t);
                if (world.Has<Velocity>(item))
                {
                    var v = world.Get<Velocity>(item);
                    v.Linear = thing.State.Velocity;
                    world.Set(item, v);
                }
                if (!thing.State.AtRest) continue;
                _immersed.Remove(item);
                float top = thing.State.Position.Y + 0.5f * thing.Body.HeightMetres;
                if (top < thing.Pool.SurfaceY) world.Add(item, new SubmergedComponent { SurfaceY = thing.Pool.SurfaceY });
            }
        }

        // ═══ What a contact sounds like ═══════════════════════════════════════════════════════════

        private void Sounded(World world, TriangleWorld triangles, ContactStream contacts,
                             Action<int, string, IReadOnlyList<TransientSound>>? heard)
        {
            foreach (var contact in contacts.Events)
            {
                if (contact.Phase != ContactPhase.Began) continue;
                if (!BodyWorld.IsContactId(contact.Body)) continue;
                if (!_flights.TryGetValue(BodyWorld.BodyOfContactId(contact.Body), out var flight)) continue;

                // Water is not a floor to a thing let go: it goes in, and the splash is its sound.
                if (heard != null && BulletImpact.KindOf(contact.OtherSurface) == StrikeKind.Water && Enter(world, flight, contact, heard)) continue;

                // The other side: another flying item (its own mass and box), or a tile or leaf (fixed, a mesh with
                // no panel size of its own).
                Flight? other = null;
                bool otherIsItem = BodyWorld.IsContactId(contact.Other)
                                   && _flights.TryGetValue(BodyWorld.BodyOfContactId(contact.Other), out other);
                if (!otherIsItem && Broke(world, flight, contact, heard)) continue;
                if (heard == null) continue;
                float struckMass = otherIsItem ? _world.Mass(other!.Body) : DroppedThings.FixedMassKg;
                var struckShape = otherIsItem
                    ? other!.ItemShape
                    : new ItemShape(ItemShapeKind.Block,
                                    new Vector3(DroppedThings.FloorPanelWidthMetres, DroppedThings.FloorPanelHeightMetres,
                                                DroppedThings.FloorPanelThicknessMetres));
                var sounds = DroppedThings.Impact(contact, _world.Mass(flight.Body), struckMass,
                                                  flight.ItemShape, struckShape, struckFixed: !otherIsItem, _world.Gravity);
                // On the world's own floor, the floor as built and the contact in time (18.22).
                if (!otherIsItem)
                    sounds = DroppedThings.Landing(triangles, flight.Item.Id, contact.Point, contact.Normal, contact.Surface,
                                                   flight.ItemShape, _world.Mass(flight.Body), contact.ClosingSpeed,
                                                   _world.Gravity, sounds);
                if (sounds.Count > 0) heard(flight.Item.Id, flight.Name, sounds);
            }
        }

        /// <summary>
        /// Which flying things are sliding on a floor (docs/PHYSICS_BOUNDARY.md 18.25): each one's fastest slip this tick
        /// on something fixed that faces up as a floor does. A slide starts after <see cref="SlideStartTicks"/> ticks over
        /// <see cref="LooseContacts.StartSlipSpeed"/> and goes on until its slip falls under
        /// <see cref="LooseContacts.StopSlipSpeed"/> or it has been off its floor for <see cref="SlideHopTicks"/>; a body
        /// put to sleep or taken away ends it with its flight. Two flying things rubbing are not a floor.
        /// </summary>
        private void Slid(TriangleWorld triangles, ContactStream contacts)
        {
            foreach (var flight in _flights.Values) flight.SlipNow = -1f;
            foreach (var contact in contacts.Events)
            {
                if (contact.Phase == ContactPhase.Ended || !BodyWorld.IsContactId(contact.Body)) continue;
                if (!_flights.TryGetValue(BodyWorld.BodyOfContactId(contact.Body), out var flight)) continue;
                if (contact.Normal.Y < DroppedThings.FloorNormalY) continue;
                if (BodyWorld.IsContactId(contact.Other) && _flights.ContainsKey(BodyWorld.BodyOfContactId(contact.Other))) continue;
                if (contact.SlipSpeed > flight.SlipNow)
                {
                    flight.SlipNow = contact.SlipSpeed;
                    flight.SlideAt = contact.Point;
                }
            }
            Slides.Clear();
            foreach (var flight in _flights.Values)
            {
                bool heard = !string.IsNullOrEmpty(flight.SlideKey);
                if (flight.SlipNow >= (heard ? LooseContacts.StopSlipSpeed : LooseContacts.StartSlipSpeed))
                {
                    flight.SlideTicks++;
                    flight.SlideMissing = 0;
                }
                else if (!(heard && flight.SlipNow < 0f && ++flight.SlideMissing <= SlideHopTicks))
                {
                    flight.SlideKey = null;
                    flight.SlideTicks = flight.SlideMissing = 0;
                    continue;
                }
                if (flight.SlideKey == null && flight.SlideTicks >= SlideStartTicks) flight.SlideKey = SlideKey(triangles, flight);
                if (!string.IsNullOrEmpty(flight.SlideKey))
                    Slides.Add(new Sliding(new ContactSlide { EntityId = flight.Item.Id, Key = flight.SlideKey, Slip = MathF.Max(0f, flight.SlipNow) },
                                           flight.SlideAt));
            }
        }

        /// <summary>A slide's key: the floor as built under its contact, whether a roof is over it, the thing, its slip and
        /// the map's gravity; "" where no slide is heard (soft ground, nothing under it).</summary>
        private string SlideKey(TriangleWorld triangles, Flight flight)
        {
            var at = flight.SlideAt;
            var layers = DroppedThings.FloorUnder(triangles, at, flight.Item.Id);
            if (!LooseContacts.TryFloor(layers, out var floor, out string face, out float faceMetres, out string? under, out bool onGround))
                return "";
            var filter = new ExceptOwners(flight.Item.Id);
            bool sheltered = triangles.Any(at + Vector3.UnitY * Drops.TouchingMetres, Vector3.UnitY, AcousticConstants.ShelterRayDistance,
                                           GeometryLayers.Physical, RayFaces.Both, ref filter);
            float slip = Math.Clamp(flight.SlipNow, LooseContacts.StartSlipSpeed, LooseContacts.MaxSlipSpeed);
            var drop = new Drop(floor, face, faceMetres, under, onGround, flight.Material, flight.ItemShape, flight.MassKg, slip,
                                _world.Gravity, ImpactAcoustics.SeedFor(at, slip) & 3);
            return LooseContacts.Key(new LooseContact(drop, sheltered));
        }

        /// <summary>
        /// A brittle thing landing on something fixed breaks if the blow's stress passes its strength
        /// (BrittleFracture, docs/PHYSICS_BOUNDARY.md 18.23), at the attitude its body landed in: it is heard
        /// breaking, whatever it held is spilled where it broke, and it leaves the world (no pieces are kept as
        /// things). False when it holds.
        /// </summary>
        private bool Broke(World world, Flight flight, ContactEvent contact, Action<int, string, IReadOnlyList<TransientSound>>? heard)
        {
            var body = AcousticRegistry.GetProperties(flight.Material);
            if (!BrittleFracture.IsBrittle(body) || !world.IsAlive(flight.Item)) return false;
            var floor = AcousticRegistry.GetProperties(contact.OtherSurface);
            var landing = DroppedThings.Landing(flight.ItemShape, flight.MassKg, contact.ClosingSpeed, flight.Material);
            if (!BrittleFracture.Land(body, floor, landing, BrittleFracture.Draw(flight.Item.Id), Rise(flight, contact.Normal)).Breaks)
                return false;
            heard?.Invoke(flight.Item.Id, flight.Name,
                          DroppedThings.Broke(contact, flight.ItemShape, flight.MassKg, flight.Material, flight.Item.Id));
            Containers.Spill(world, flight.Item, contact.Point);
            Remove(flight);
            _lost.Add(flight.Item);
            return true;
        }

        /// <summary>The sine of a flight's long axis's rise off the surface it struck: its box's longest side, turned
        /// as its body is turned, against the contact's normal.</summary>
        private float Rise(Flight flight, Vector3 normal)
        {
            var size = flight.ItemShape.Size;
            var along = size.X >= size.Y && size.X >= size.Z ? Vector3.UnitX : size.Y >= size.Z ? Vector3.UnitY : Vector3.UnitZ;
            var axis = Vector3.Transform(along, _world.Orientation(flight.Body));
            return normal.LengthSquared() > 1e-12f ? MathF.Abs(Vector3.Dot(axis, Vector3.Normalize(normal))) : 1f;
        }

        // ═══ Prepared pieces ══════════════════════════════════════════════════════════════════════

        private PreparedPiece? Prepared(GeometryPiece piece)
        {
            lock (_gate)
            {
                if (_leavesWanted.Contains(piece.Signature))
                {
                    if (_leavesReady.Remove(piece.Signature, out var leaf)) return leaf;
                    if (_leavesComing.Add(piece.Signature)) Wake(new PendingPiece(true, piece.Key, piece.Signature, piece));
                    return null;
                }
                var key = (piece.Key, piece.Signature);
                if (_tilesReady.Remove(key, out var tile)) return tile;
                if (_tilesComing.Add(key)) Wake(new PendingPiece(false, piece.Key, piece.Signature, piece));
                return null;
            }
        }

        private void Wake(PendingPiece work)
        {
            _work.Enqueue(work);
            _wake.Release();
        }

        private void Work()
        {
            while (!_disposed)
            {
                _wake.Wait(TimeSpan.FromMilliseconds(100));
                while (_work.TryDequeue(out var work))
                {
                    PreparedPiece? prepared = null;
                    try { prepared = PieceBodies.Prepare(work.Piece); }
                    catch (Exception ex) { Log.Error(ex, "Bodies on {Map}: a piece could not be made.", _mapId); }
                    lock (_gate)
                    {
                        if (work.Leaf) _leavesComing.Remove(work.Signature);
                        else _tilesComing.Remove((work.Key, work.Signature));
                        if (prepared == null) continue;
                        if (work.Leaf)
                        {
                            if (_leavesReady.ContainsKey(work.Signature)) prepared.Dispose();
                            else _leavesReady[work.Signature] = prepared;
                        }
                        else if (_tilesReady.ContainsKey((work.Key, work.Signature))) prepared.Dispose();
                        else _tilesReady[(work.Key, work.Signature)] = prepared;
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _wake.Release();
            _worker.Join(TimeSpan.FromSeconds(5));
            lock (_gate)
            {
                foreach (var piece in _tilesReady.Values) piece.Dispose();
                foreach (var piece in _leavesReady.Values) piece.Dispose();
                _tilesReady.Clear();
                _leavesReady.Clear();
            }
            _flights.Clear();
            _rides.Clear();
            People.Dispose();
            Doors.Dispose();
            _pieces.Dispose();
            _world.Dispose();
            _wake.Dispose();
        }
    }
}
