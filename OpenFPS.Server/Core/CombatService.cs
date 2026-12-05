using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Server.Systems;
using Serilog;
using OpenFPS.Geometry;
using OpenFPS.Sound;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Environment;
using OpenFPS.Models;

namespace OpenFPS.Server.Core;

/// <summary>
/// Firing, reloading, wounds and death.
///
/// A gun fires one round per press, no faster than its action can be worked; empty, it clicks. A reload
/// is the routine of a pair of hands (<see cref="WeaponHandling"/>) and the gun is ready when the routine
/// everybody near hears is over: the bolt going home and the moment you can fire are one moment.
///
/// A hit on a person takes health and only the shooter is told (<see cref="HitConfirm"/>, a chime). At
/// no health they fall, heard by everyone near, and the body stays as something that can be picked up
/// (<see cref="Bodies"/>). A player gets up at the spawn after <see cref="PlayerRespawnSeconds"/>; after
/// <see cref="WalkerRespawnSeconds"/> somebody else walks a killed pedestrian's way, out of sight of the body.
/// </summary>
public sealed partial class CombatService
{
    private readonly MapManager _maps;
    private readonly GameServer _server;
    private readonly SessionManager _sessions;

    /// <summary>Seconds, monotonic: the server's clock (GameServer.Clock). A test sets its own.</summary>
    public Func<double> Clock { get; set; }

    /// <summary>The world time the wind's eddies are read at (WindField.Now), the server's and every client's, so
    /// a round feels the gust the ears hear at the same place and moment. A test sets its own.</summary>
    public Func<double> WorldClock { get; set; }

    /// <summary>Takes a dead pedestrian off the street, if they are one of the map's walkers (or a driver
    /// out of a parked car): true when somebody is to walk the same way again later, by
    /// <see cref="ReplaceWalker"/> with the dead one's id. Null where nobody walks (a test, a map without
    /// traffic). The server hands this to the vehicle system.</summary>
    public Func<string, World, Entity, bool>? RetireWalker { get; set; }

    /// <summary>Puts somebody new walking where a retired walker walked, given the dead one's id, and
    /// returns them (<see cref="Entity.Null"/> if that id was not retired).</summary>
    public Func<string, World, int, Entity>? ReplaceWalker { get; set; }

    /// <summary>The hands, to put what somebody killed was carrying into a bag beside their body. Without
    /// them (a test that does not need it), the dead keep what they carried.</summary>
    public HandsService? Possessions { get; set; }

    /// <summary>
    /// Seconds a killed player waits before getting up again at the spawn. Cody (2026-10-05): "they
    /// should wait like a minute or so before respawning again".
    /// </summary>
    public const double PlayerRespawnSeconds = 60;

    /// <summary>Seconds before somebody new walks where a killed pedestrian walked; the same minute.</summary>
    public const double WalkerRespawnSeconds = 60;

    /// <summary>A dead player is told once more how long is left, at this many seconds.</summary>
    public const double RespawnReminderSeconds = 10;

    /// <summary>Walkers taken off the street, and when somebody walks their way again.</summary>
    private readonly List<(string MapId, int DeadId, double DueAt)> _comingBack = new();
    /// <summary>Dead players already told the last ten seconds, by map and entity id.</summary>
    private readonly HashSet<(string MapId, int Id)> _reminded = new();

    private sealed class Reloading
    {
        public required string MapId;
        public required int ItemId;
        public required WeaponDefinition Weapon;
        public required int Rounds;
        public required double DoneAt;
    }

    private readonly Dictionary<UserSession, Reloading> _reloads = new();
    private readonly Dictionary<UserSession, double> _lastShot = new();

    public CombatService(MapManager maps, GameServer server, SessionManager sessions)
    {
        _maps = maps;
        _server = server;
        _sessions = sessions;
        Clock = () => server.Clock.Now;
        WorldClock = () => server.Clock.WorldTime;
    }

    private static void Say(Action<IMessage> reply, string text) => reply(new TextEvent { Text = text });

    private bool TryGetBody(UserSession session, Action<IMessage> reply, out World world,
                            out SpatialGrid<Entity> grid, out Dictionary<int, Entity> lookup, out Vector3 position)
    {
        position = default;
        if (!_maps.TryGetMap(session.CurrentMapId, out world, out _, out grid, out lookup))
        {
            Say(reply, $"Map '{session.CurrentMapId}' is not loaded.");
            return false;
        }
        if (session.Entity == Entity.Null || !world.IsAlive(session.Entity) || !world.Has<Transform>(session.Entity))
        {
            Say(reply, "You are not in the world yet. Type 'ready' to enter it first.");
            return false;
        }
        position = world.Get<Transform>(session.Entity).Position;
        return true;
    }

    /// <summary>Whether a player is reloading now. Their client is told nothing of it; this is for
    /// the server's own refusals and for tests.</summary>
    public bool IsReloading(UserSession session) => _reloads.ContainsKey(session);

    // ── Firing ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// /fire [weapon]: fires what is in your hands. The weapon is the held item's WeaponId, so picking a
    /// gun up arms you and putting it down disarms you. Naming a weapon needs fire-any (for hearing a
    /// model without finding a gun) and spends no rounds.
    /// </summary>
    public void Fire(UserSession session, string[] args, Action<IMessage> reply, bool canNameAny)
    {
        if (!TryGetBody(session, reply, out var world, out var grid, out var lookup, out var position)) return;
        if (world.Has<DeadComponent>(session.Entity)) { Say(reply, "You are dead."); return; }

        // The admin gun fires the calibre it is set to and its round does its mode's (CombatService.AdminGun.cs).
        if (!(canNameAny && args.Length > 0) && HoldsAdminGun(world, session.Entity, lookup, out var adminGun))
        {
            FireAdminGun(session, world, grid, adminGun, position, reply);
            return;
        }

        bool armed = HandsService.TryGetHeldWeapon(world, session.Entity, lookup, out var weapon, out var item);
        bool fromTheAir = false;

        // Naming one is the whole of the fire-any exemption: empty hands must never be armed out of the
        // air, or a shot sounds and the player cannot tell why (the same fault as a trigger on a screen
        // reader's key).
        if (canNameAny && args.Length > 0)
        {
            string id = args[0];
            if (!WeaponRegistry.TryGet(id, out weapon))
            {
                Say(reply, $"No weapon called '{id}'. Try: {string.Join(", ", WeaponRegistry.All.Select(w => w.Id))}");
                return;
            }
            fromTheAir = true;
        }
        else if (!armed)
        {
            Say(reply, "You are not holding anything you can fire.");
            return;
        }

        var rotation = world.Get<Transform>(session.Entity).Rotation;
        var forward = Vector3.Transform(new Vector3(0, 0, 1), rotation);
        var muzzle = position + new Vector3(0, HipHeight, 0) + forward * 0.5f;

        if (!fromTheAir && !SpendRound(session, world, weapon, item, position, forward, reply)) return;

        Shoot(session, world, grid, weapon, position, forward, muzzle, cycle: !fromTheAir);
        // On automatic it fires on until "cease", an empty magazine, or a change of hands (UpdateAutomatic).
        if (!fromTheAir && !session.IsTextClient && SelectorOf(world, item, weapon) == FireMode.Auto)
            StartAutomatic(session, item, weapon);
        if (session.IsTextClient) Say(reply, $"You fire the {weapon.DisplayName}.");
    }

    /// <summary>
    /// One round out of the barrel: the report (or <paramref name="reportKey"/>'s, for the admin gun),
    /// the aim assisted and scattered, and the round flown. Spending it is the caller's.
    /// </summary>
    private void Shoot(UserSession session, World world, SpatialGrid<Entity> grid, WeaponDefinition weapon,
                       Vector3 position, Vector3 forward, Vector3 muzzle, bool cycle,
                       string? reportKey = null, AdminGunMode? admin = null, bool assist = true, float? dispersion = null)
    {
        EmitReport(session, weapon, position, forward, muzzle, cycle, reportKey);

        // The round is flown from the body's axis at the gun's height, so a wall between you and the
        // muzzle is the first thing it meets; never a hit-scan (docs/GUNFIRE.md, "Rounds are flown").
        // The assist turns the aim, then the hip's scatter, then the world decides.
        Vector3 from = position + new Vector3(0f, HipHeight, 0f);
        Vector3 aim = forward;
        if (assist && session.AimAssist && Assist(session, world, grid, weapon, from, forward, out var onto, out var whom))
        {
            aim = onto;
            Log.Information("{User}'s aim assisted onto {Whom} ({Id}), {Degrees:F1} degrees off.", session.Username,
                            NameOf(world, whom), whom.Id, MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(forward), onto), -1f, 1f)) * 180f / MathF.PI);
        }
        aim = Disperse(aim, dispersion ?? HipDispersionRadians);
        Launch(session, world, grid, weapon, from, aim * weapon.MuzzleVelocity, from, forward, targetId: -1, admin);
    }

    // ── Aim assistance ──────────────────────────────────────────────────────────────────────────

    /// <summary>The widest the assist reaches either side of the aim, measured flat: 14 degrees (a dot of 0.97).</summary>
    public static readonly float AssistHalfAngle = MathF.Acos(0.97f);

    /// <summary>
    /// Past about 16 m the cone stops widening: the assist reaches this far either side of the aim line
    /// and no further, about nine torso widths. At 37 m that is 6 degrees (a body is 0.7 degrees
    /// across there and a fine turn is 1), at 100 m 2.3, at 300 m 0.8: a person standing a street's
    /// width from where you point is not "near the aim" however far off they are.
    /// </summary>
    public const float AssistHalfWidthMetres = 4f;

    /// <summary>Nobody further than this is assisted onto: past it a shot from the hip is a guess.</summary>
    public const float AssistRangeMetres = 300f;

    /// <summary>Centre mass, above the feet: the middle of the chest.</summary>
    public const float CentreMassHeight = 1.2f;
    /// <summary>The middle of the head, above the feet.</summary>
    public const float HeadHeight = 1.67f;

    /// <summary>
    /// Console-style aim assistance from the hip. Of the living people inside the assist cone and in plain
    /// view of the muzzle (glass does not block), the one nearest the aim line, then nearest in distance.
    /// The gun is turned onto their chest, or their head if the aim passed above their shoulders, led for
    /// their walk and held up for the drop in still air (the wind is the shooter's). The round is unchanged.
    /// </summary>
    private bool Assist(UserSession session, World world, SpatialGrid<Entity> grid, WeaponDefinition weapon,
                        Vector3 from, Vector3 forward, out Vector3 aim, out Entity target)
    {
        aim = forward; target = Entity.Null;
        Vector3 flat = new(forward.X, 0f, forward.Z);
        if (flat.LengthSquared() < 1e-6f) return false;
        flat = Vector3.Normalize(flat);
        Vector3 f = Vector3.Normalize(forward);
        int self = session.Entity.Id;
        int ride = world.Has<OccupantComponent>(session.Entity) ? world.Get<OccupantComponent>(session.Entity).RootEntityId : -1;

        var candidates = new List<(Entity E, float Angle, float Distance, Vector3 Point)>();
        world.Query(new QueryDescription().WithAll<Transform>(), (Entity e, ref Transform t) =>
        {
            if (e.Id == self || !IsPerson(world, e) || world.Has<DeadComponent>(e)) return;
            Vector3 toward = t.Position - from;
            Vector3 across = new(toward.X, 0f, toward.Z);
            float d = across.Length();
            if (d < 0.3f || d > AssistRangeMetres) return;
            float angle = MathF.Acos(Math.Clamp(Vector3.Dot(across / d, flat), -1f, 1f));
            float reach = MathF.Min(AssistHalfAngle, MathF.Atan(AssistHalfWidthMetres / d));
            if (angle > reach) return;
            // Where the aim passes them, in height: above their shoulders means the head.
            float aimHeight = from.Y + f.Y / MathF.Max(1e-4f, new Vector2(f.X, f.Z).Length()) * d - t.Position.Y;
            float height = aimHeight >= ExternalBallistics.HeadFrom ? HeadHeight : CentreMassHeight;
            candidates.Add((e, angle, d, t.Position + new Vector3(0f, height, 0f)));
        });
        // Nearest the aim line first, a quarter of a degree being as near as makes no difference; then nearest.
        foreach (var c in candidates.OrderBy(c => MathF.Round(c.Angle / (0.25f * MathF.PI / 180f))).ThenBy(c => c.Distance))
        {
            if (!InPlainView(self, ride, world, grid, from, c.Point, c.E)) continue;
            target = c.E;
            Vector3 vel = world.Has<Velocity>(c.E) ? world.Get<Velocity>(c.E).Linear : Vector3.Zero;
            aim = Onto(weapon, from, c.Point, vel, AirOn(session.CurrentMapId), PhysicsConstants.GravityOf(world));
            return true;
        }
        return false;
    }

    /// <summary>Whether a round from <paramref name="from"/> would reach <paramref name="target"/> at
    /// <paramref name="point"/> with nothing but glass in the way: the flight's own test, in 8 m pieces.</summary>
    private bool InPlainView(int self, int ride, World world, SpatialGrid<Entity> grid, Vector3 from, Vector3 point, Entity target)
    {
        var passed = new HashSet<int>();
        Vector3 dir = point - from;
        float length = dir.Length();
        if (length < 1e-4f) return true;
        dir /= length;
        double now = Clock();
        for (float s = 0f; s < length; s += 8f)
        {
            Vector3 a = from + dir * s, b = from + dir * MathF.Min(length, s + 8f);
            while (FirstHit(self, ride, world, grid, a, b, 0f, now, now, passed, out var hit, out _, out _, out _))
            {
                if (hit == target) return true;
                if (!IsGlass(world, hit)) return false;
                passed.Add(hit.Id);
            }
        }
        return true;
    }

    /// <summary>
    /// The direction that puts a round from <paramref name="from"/> onto <paramref name="point"/> on a
    /// body walking at <paramref name="velocity"/>: aimed at where they will be when it arrives, and above
    /// it by what it drops on the way. Three passes of flying it and moving the aim by the miss.
    /// </summary>
    internal static Vector3 Onto(WeaponDefinition weapon, Vector3 from, Vector3 point, Vector3 velocity, Air air,
                                 float gravity = Earth.StandardGravity)
    {
        float bc = ExternalBallistics.CoefficientOf(weapon.Projectile);
        Vector3 aimAt = point;
        for (int pass = 0; pass < 3; pass++)
        {
            Vector3 dir = Vector3.Normalize(aimAt - from);
            var s = new BulletState { Position = from, Velocity = dir * weapon.MuzzleVelocity };
            Vector3 flat = Vector3.Normalize(new Vector3(dir.X, 0f, dir.Z) + new Vector3(0f, 0f, 1e-6f));
            float range = Vector3.Dot(new Vector3(point.X - from.X, 0f, point.Z - from.Z), flat);
            BulletState before = s;
            while (Vector3.Dot(s.Position - from, flat) < range && s.Seconds < MaxFlightSeconds)
            {
                before = s;
                ExternalBallistics.Advance(ref s, 0.002f, bc, air, Vector3.Zero, gravity);
            }
            float da = Vector3.Dot(before.Position - from, flat), db = Vector3.Dot(s.Position - from, flat);
            float u = Math.Clamp((range - da) / MathF.Max(1e-6f, db - da), 0f, 1f);
            Vector3 there = Vector3.Lerp(before.Position, s.Position, u);
            float seconds = before.Seconds + u * (s.Seconds - before.Seconds);
            Vector3 target = point + velocity * seconds;
            aimAt += target - there;
        }
        return Vector3.Normalize(aimAt - from);
    }

    /// <summary>How high above the feet a gun fired from the hip is held, and where its report comes from.</summary>
    public const float HipHeight = 1.5f;

    /// <summary>
    /// How far a shot from the hip strays from where the body points, radians, one standard deviation on
    /// each axis. Point shooting (unsighted, the gun held where the body faces) is trained to an 8-inch
    /// group at 7 yards, nearly all inside 10 cm of the point of aim at 6.4 m; a round Gaussian puts 90 %
    /// inside 2.15 σ, so σ = 0.10 / 2.15 / 6.4 = 7 mrad, 0.4°. The gun's own precision (2-4 MOA, about
    /// 1 mrad) is lost under it. A test sets its own.
    /// </summary>
    public float HipDispersionRadians { get; set; } = 0.007f;

    /// <summary>The scatter's dice. A test sets its own.</summary>
    public Random Scatter { get; set; } = new();

    /// <summary>A direction turned off by a Gaussian error of <paramref name="sigma"/> radians on each
    /// of its two cross axes.</summary>
    private Vector3 Disperse(Vector3 direction, float sigma) => Disperse(direction, sigma, Scatter);

    internal static Vector3 Disperse(Vector3 direction, float sigma, Random scatter)
    {
        direction = Vector3.Normalize(direction);
        if (sigma <= 0f) return direction;
        Vector3 right = Vector3.Cross(Vector3.UnitY, direction);
        right = right.LengthSquared() < 1e-8f ? Vector3.UnitX : Vector3.Normalize(right);
        Vector3 up = Vector3.Cross(direction, right);
        float Gauss() => (float)(Math.Sqrt(-2 * Math.Log(1 - scatter.NextDouble())) * Math.Cos(2 * Math.PI * scatter.NextDouble()));
        return Vector3.Normalize(direction + right * (sigma * Gauss()) + up * (sigma * Gauss()));
    }

    /// <summary>
    /// The trigger, for a gun in the hands: refused while reloading or faster than the action can be
    /// worked, a dry click when empty, and otherwise one round spent. False when no shot is fired.
    /// </summary>
    private bool SpendRound(UserSession session, World world, WeaponDefinition weapon, Entity item,
                            Vector3 position, Vector3 forward, Action<IMessage> reply)
    {
        double now = Clock();
        // On safe the trigger does not move: nothing happens, and nothing is heard but the word.
        if (SelectorOf(world, item, weapon) == FireMode.Safe) { Say(reply, "Safe."); return false; }
        if (_reloads.TryGetValue(session, out var pending))
        {
            if (now < pending.DoneAt) { Say(reply, $"Still reloading the {weapon.DisplayName}."); return false; }
            FinishReload(session, pending, reply);
        }
        // Faster than the action: no round is chambered yet, and the missing shot is the answer.
        if (_lastShot.TryGetValue(session, out double last) && now - last < weapon.SecondsBetweenShots - 1e-6) return false;
        _lastShot[session] = now;

        ref var ammo = ref Arms.Ammo(world, item, weapon);
        if (ammo.Rounds <= 0)
        {
            // The empty click is heard by everyone near: it matters most to the one not holding the gun.
            _server.EmitWorldAudio(session.CurrentMapId, session.Entity.Id, "dry fire", new[]
            {
                HandSound(position, forward, WeaponHandling.DryFireKey(weapon),
                          new HandlingSpec(weapon.Id, IsReload: false, 0, false)),
            });
            Say(reply, "Empty. R to reload.");
            return false;
        }
        ammo.Rounds--;
        return true;
    }

    /// <summary>
    /// The report at the muzzle, and for a gun worked by hand the bolt worked after it: the sound of
    /// the next round going in is part of a bolt gun's shot, and the gap before the next is that long.
    /// </summary>
    private void EmitReport(UserSession session, WeaponDefinition weapon, Vector3 feet, Vector3 forward, Vector3 muzzle, bool cycle,
                            string? reportKey = null)
    {
        var sounds = new List<TransientSound>
        {
            new TransientSound
            {
                Character = SoundCharacter.Knock,
                Position = muzzle,
                // On the shooter's body as it is when heard: placed where the server had it, a shot fired
                // walking came from a step behind (Cody, 2026-10-04).
                OnBody = true,
                BodyOffset = BodyPoints.Muzzle,
                LevelDb = Loudness.MuzzleBlastDb(weapon),
                SynthKey = reportKey ?? "weapon:" + weapon.Id,
                DecaySeconds = reportKey == null ? 0.6f : 1.8f,
            },
        };
        if (cycle && WeaponHandling.CyclesByHand(weapon))
        {
            var spec = new HandlingSpec(weapon.Id, IsReload: false, 0, false, IsCycle: true);
            var bolt = HandSound(feet, forward, WeaponHandling.CycleKey(weapon), spec);
            bolt.DelaySeconds = WeaponHandling.CycleAfterShotSeconds;
            sounds.Add(bolt);
        }
        _server.EmitWorldAudio(session.CurrentMapId, session.Entity.Id, weapon.DisplayName, sounds);
    }

    // ── A flown bullet ──────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The air and the wind on a map now: temperature (°C), pressure (mb), the sustained wind and its
    /// gustiness. The server hands this over from its weather; a test sets its own. Null is a still,
    /// standard day.
    /// </summary>
    public Func<string, OutdoorAir>? Weather { get; set; }

    /// <summary>How far off the server's own heading a scoped shot's aim may be, radians, before the
    /// server keeps its own: a few degrees, the lag of the look inputs plus the sway, and no more.</summary>
    public const float MaxAimDisagreement = 5f * MathF.PI / 180f;

    /// <summary>How long a bullet is followed, seconds: well past 1500 m for a .308.</summary>
    public const float MaxFlightSeconds = 4f;

    /// <summary>The segment a bullet is tested over, seconds: 8 m of a .308's flight, in which a
    /// walking person moves a centimetre.</summary>
    public const float SegmentSeconds = 0.01f;

    /// <summary>The eye above the feet when looking through a scope: the client's eye height.</summary>
    public const float EyeHeight = 1.7f;

    private sealed class Flight
    {
        public required string MapId;
        public required UserSession Shooter;
        public required int ShooterId;
        public required WeaponDefinition Weapon;
        public BulletState State;
        public required Vector3 Eye;            // where it is measured from: the scope's eye, or the hip
        public required Vector3 Sight;          // the line of sight, unit
        public required double At;              // server time the state is true at
        /// <summary>The wind it flies through, and the world time and the shooter's ground it is read from
        /// (<see cref="WindAt"/>).</summary>
        public required WindWeather Wind;
        public required double FiredAtWorld;
        public required float Ground;
        public int TargetId = -1;               // whom the crosshair was nearest, for the spotter's call
        public int RideId = -1;                 // what the shooter is riding in, which the round leaves
        public bool Called;
        public readonly HashSet<int> BrokenGlass = new();
        /// <summary>What it is now: the bullet, or after a ricochet a tumbling slug.</summary>
        public Slug Slug;
        /// <summary>How many times it has ricocheted.</summary>
        public int Bounces;
        /// <summary>The dice for its ricochets, so the flight flown ahead and the real one agree.</summary>
        public int Seed;
        /// <summary>Its energy at the muzzle, J: what a ricochet's slug is weighed against when it hits.</summary>
        public float MuzzleJoules;
        /// <summary>A round from the admin gun, and what it does to what it meets; null for any other.</summary>
        public AdminGunMode? Admin;
    }

    /// <summary>How many times one round may ricochet: a slug that has skipped twice has little left.</summary>
    public const int MaxBounces = 2;

    private readonly List<Flight> _flights = new();
    private readonly List<Entity> _near = new();
    private readonly HashSet<Entity> _nearSeen = new();

    /// <summary>Bullets in the air now. For tests.</summary>
    public int BulletsInFlight => _flights.Count;

    /// <summary>One line a minute per player about an aim the server did not take, not one per shot.</summary>
    private static readonly RateLimiter AimLog = new(capacity: 1, refillPerSecond: 1.0 / 60);

    /// <summary>
    /// A shot through a scope, flown: raised over the line of sight by the zero and the turret, slowed by
    /// its ballistic coefficient, dropping and carried by the wind; what it meets is hit when it gets
    /// there (0.8 s at 600 m, a walker's metre). Leading and dialling the drop are the shooter's.
    /// </summary>
    public void FireScoped(UserSession session, ScopedShot shot, Action<IMessage> reply)
    {
        if (!TryGetBody(session, reply, out var world, out _, out var lookup, out var position)) return;
        if (world.Has<DeadComponent>(session.Entity)) { Say(reply, "You are dead."); return; }
        if (!HandsService.TryGetHeldWeapon(world, session.Entity, lookup, out var weapon, out var item))
        { Say(reply, "You are not holding anything you can fire."); return; }
        if (!ScopeRegistry.TryGet(ScopeOf(weapon), out var scope))
        {
            // No scope on it: an ordinary shot from the hip.
            Fire(session, Array.Empty<string>(), reply, canNameAny: false);
            return;
        }

        // The aim: the client's, unless it is further from the server's own than lag and sway explain.
        float yaw = shot.Yaw, pitch = shot.Pitch;
        if (world.Has<PlayerComponent>(session.Entity))
        {
            var p = world.Get<PlayerComponent>(session.Entity);
            bool finite = float.IsFinite(yaw) && float.IsFinite(pitch);
            if (!finite || MathF.Abs(MathHelper.WrapAngle(yaw - p.Yaw)) > MaxAimDisagreement
                        || MathF.Abs(pitch - p.Pitch) > MaxAimDisagreement)
            {
                if (AimLog.TryConsume(session.Username))
                    Log.Warning("{User}'s scoped aim {Yaw:F4},{Pitch:F4} is too far from the server's {SYaw:F4},{SPitch:F4}; using the server's.",
                                session.Username, yaw, pitch, p.Yaw, p.Pitch);
                yaw = p.Yaw; pitch = p.Pitch;
            }
        }
        Vector3 sight = ScopeMath.Forward(yaw, pitch);
        Vector3 flatForward = Vector3.Normalize(new Vector3(sight.X, 0f, sight.Z) + new Vector3(0f, 0f, 1e-6f));
        if (!SpendRound(session, world, weapon, item, position, flatForward, reply)) return;

        Vector3 eye = position + new Vector3(0f, EyeHeight, 0f);
        float elevation = Math.Clamp(float.IsFinite(shot.ElevationMil) ? shot.ElevationMil : 0f, 0f, scope.MaxElevationMil);
        float angle = ExternalBallistics.ZeroAngle(weapon.Projectile, scope.BaseZeroMetres, scope.SightHeightMetres) + elevation / 1000f;
        Vector3 barrel = ExternalBallistics.Raise(sight, angle);
        // The bore is under the scope, and the muzzle most of a metre ahead of the eye.
        Vector3 down = -Vector3.Normalize(Vector3.Cross(sight, Vector3.Normalize(Vector3.Cross(Vector3.UnitY, sight) + new Vector3(1e-6f, 0f, 0f))));
        Vector3 bore = eye + down * scope.SightHeightMetres;

        EmitReport(session, weapon, position, flatForward, bore + sight * 0.7f, cycle: true);

        _maps.TryGetMap(session.CurrentMapId, out _, out _, out SpatialGrid<Entity> grid, out _);
        Launch(session, world, grid, weapon, bore, barrel * weapon.MuzzleVelocity, eye, sight,
               NearestToCrosshair(world, session.Entity.Id, eye, yaw, pitch, scope.FieldOfViewDegrees(shot.Magnification)));
        Log.Information("{User} fires the {Weapon} through the scope at {Mag}x, {Mil:F1} mil up; aim {Yaw:F4},{Pitch:F4}.",
                        session.Username, weapon.DisplayName, shot.Magnification, elevation, yaw, pitch);
    }

    /// <summary>
    /// A round leaves the gun: it is put in the air to be flown a tick at a time (FlyBullets), and
    /// everybody else near where it is going is sent what they will hear of it go by.
    /// </summary>
    private void Launch(UserSession session, World world, SpatialGrid<Entity> grid, WeaponDefinition weapon,
                        Vector3 from, Vector3 velocity, Vector3 eye, Vector3 sight, int targetId, AdminGunMode? admin = null)
    {
        double worldNow = WorldClock();
        var flight = new Flight
        {
            Wind = WindOn(session.CurrentMapId, worldNow),
            FiredAtWorld = worldNow,
            Ground = world.Get<Transform>(session.Entity).Position.Y,
            MapId = session.CurrentMapId,
            Shooter = session,
            ShooterId = session.Entity.Id,
            Weapon = weapon,
            State = new BulletState { Position = from, Velocity = velocity },
            Eye = eye,
            Sight = sight,
            At = Clock(),
            TargetId = targetId,
            RideId = world.Has<OccupantComponent>(session.Entity) ? world.Get<OccupantComponent>(session.Entity).RootEntityId : -1,
            Slug = weapon.Slug,
            Seed = Scatter.Next(),
            Admin = admin,
        };
        flight.MuzzleJoules = 0.5f * flight.Slug.MassKg * velocity.LengthSquared();
        _flights.Add(flight);
        PassingSounds(flight, world, grid);
    }

    // ── What the others hear go by ──────────────────────────────────────────────────────────────

    /// <summary>
    /// The crack or whizz of a round going by, for every other player near its path, sent with the trigger:
    /// the round is flown ahead against the world as it stands (<see cref="FlyAhead"/>) and each sound
    /// carries its delay from the shot (<see cref="BulletFlyby"/>), so the gap after the report is exact
    /// rather than a tick late. If the real flight stops sooner (somebody stepped in), a crack further on
    /// was heard anyway: rare, and the lesser fault.
    /// </summary>
    private void PassingSounds(Flight f, World world, SpatialGrid<Entity> grid)
    {
        List<UserSession>? listeners = null;
        foreach (var s in _sessions.GetSessionsInMap(f.MapId))
        {
            if (s.IsTextClient || s.Entity == Entity.Null || !world.IsAlive(s.Entity) || !world.Has<Transform>(s.Entity)) continue;
            (listeners ??= new()).Add(s);
        }
        if (listeners == null) return;

        var air = AirOn(f.MapId);
        var legs = FlyAhead(f, world, grid, air);
        foreach (var s in listeners)
        {
            Vector3 ear = world.Get<Transform>(s.Entity).Position + new Vector3(0f, EyeHeight, 0f);
            // The round from the muzzle goes by everybody but the shooter; a ricochet's slug flies off
            // somewhere new, and the shooter may be anywhere near that.
            var sounds = s == f.Shooter ? new List<TransientSound>() : BulletFlyby.Sounds(legs[0].Path, ear, f.Weapon, air);
            for (int i = 1; i < legs.Count; i++) sounds.AddRange(RicochetSounds(legs[i], ear, air));
            if (sounds.Count == 0) continue;
            _server.SendToSession(s, new WorldAudioEvent
            {
                SourceEntityId = -1,
                Label = "a bullet going by",
                Sounds = sounds,
                Seed = _passSeed++,
            });
            Log.Information("{User} hears the {Weapon}'s round go by: {Keys}.", s.Username, f.Weapon.DisplayName,
                            string.Join(", ", sounds.Select(x => $"{x.SynthKey} {x.LevelDb:F0} dB at +{x.DelaySeconds:F3} s")));
        }
    }

    private int _passSeed = 1;

    private OutdoorAir WeatherOn(string mapId)
        => Weather?.Invoke(mapId) ?? new OutdoorAir(Air.Standard.TemperatureC, 0f, Air.Standard.PressureMb, Vector3.Zero, 0f);

    /// <summary>The air on a map now: its temperature and pressure.</summary>
    private Air AirOn(string mapId) => WeatherOn(mapId).Air;

    /// <summary>
    /// The wind a round fired now on a map flies through: the server's wind with the eddy pattern carried as far as
    /// the server has carried it and broadcasts, read as the fire's spread reads it (FireSystem.WindFor). Steady over
    /// a flight of at most <see cref="MaxFlightSeconds"/>, in which a front's wind turns by nothing.
    /// </summary>
    private WindWeather WindOn(string mapId, double worldNow)
    {
        var weather = WeatherOn(mapId);
        var (east, north) = _server.WorldEnvironment.WindTravel;
        return WindWeather.Steady(WindAir.FromBroadcast(weather.Wind, weather.Gustiness, worldNow, east, north));
    }

    /// <summary>The wind where a round is now: the one field the ears hear (WindField), at its place, its height
    /// over the ground its shooter stands on (as the ears are), and the world time it is there.</summary>
    private static Vector3 WindOn(Flight f, in BulletState s) => WindAt(f.Wind, f.FiredAtWorld, f.Ground, s);

    /// <summary>The wind at a round's place and moment, read once a segment (8 m of a rifle's flight): the
    /// eddies are 5 to 180 m, and a round crosses the larger ones in a fraction of its flight.</summary>
    internal static Vector3 WindAt(WindWeather wind, double firedAtWorld, float ground, in BulletState s)
        => AirSample.Of(wind, s.Position, s.Position.Y - ground, firedAtWorld + s.Seconds).Velocity;

    /// <summary>One stretch of a round's flight between ricochets: its samples (times from the shot),
    /// and for a stretch after a ricochet the slug it is, where it left the face, how and when.</summary>
    private sealed record Leg(List<FlightSample> Path, Slug Slug, Vector3 From, Vector3 Velocity, float Seconds);

    /// <summary>
    /// A round's whole flight, flown ahead against the world as it stands (people carried on at their
    /// walking pace) to where it stops: through glass as the real one goes, with nothing broken or hurt.
    /// </summary>
    private List<Leg> FlyAhead(Flight f, World world, SpatialGrid<Entity> grid, Air air)
    {
        var state = f.State;
        float t0 = state.Seconds;
        float gravity = PhysicsConstants.GravityOf(world);
        var slug = f.Slug;
        int bounces = f.Bounces;
        var legs = new List<Leg> { new(new List<FlightSample> { new(0f, state.Position, state.Velocity) }, slug, state.Position, state.Velocity, 0f) };
        var path = legs[0].Path;
        var glass = new HashSet<int>();
        double now = f.At;
        while (state.Seconds - t0 < MaxFlightSeconds && state.Position.Y >= PhysicsConstants.MapMinimumY)
        {
            var before = state;
            Fly(ref state, slug, f.Weapon, SegmentSeconds, air, WindOn(f, state), gravity);
            double segStart = now + (before.Seconds - t0);
            if (FirstHit(f, world, grid, before.Position, state.Position, SegmentSeconds, segStart, now, glass,
                         out var hit, out float along, out bool body, out _))
            {
                float length = Vector3.Distance(before.Position, state.Position);
                float u = along / MathF.Max(1e-6f, length);
                var at = new FlightSample(before.Seconds - t0 + u * SegmentSeconds,
                                          Vector3.Lerp(before.Position, state.Position, u), Vector3.Lerp(before.Velocity, state.Velocity, u));
                if (!body && !IsGlass(world, hit) && (f.Admin is null or AdminGunMode.Kill) && TryRicochet(f.Seed, bounces, slug, world, GeometryOf(grid), hit, at.Position, at.Velocity, out var o, out var normal, out _))
                {
                    path.Add(at);
                    slug = o.Slug;
                    bounces++;
                    state = new BulletState { Position = at.Position + normal * 0.002f, Velocity = o.Velocity,
                                              Seconds = t0 + at.Seconds, Travelled = before.Travelled + along };
                    var leg = new Leg(new List<FlightSample> { new(at.Seconds, state.Position, state.Velocity) }, slug, state.Position, state.Velocity, at.Seconds);
                    legs.Add(leg);
                    path = leg.Path;
                    continue;
                }
                if (body || !IsGlass(world, hit)) { path.Add(at); return legs; }
                glass.Add(hit.Id);
                state.Velocity *= 0.9f;
            }
            path.Add(new FlightSample(state.Seconds - t0, state.Position, state.Velocity));
            if (slug.Tumbling && state.Velocity.LengthSquared() < MinSlugSpeed * MinSlugSpeed) return legs;
        }
        return legs;
    }

    /// <summary>A tumbling slug slower than this is followed no further: it is falling, not flying.</summary>
    public const float MinSlugSpeed = 15f;

    /// <summary>Flies a round on: a bullet by its ballistic coefficient, a tumbling slug by its own drag, both
    /// falling at the map's gravity.</summary>
    private static void Fly(ref BulletState state, Slug slug, WeaponDefinition weapon, float seconds, Air air, Vector3 wind, float gravity)
    {
        if (slug.Tumbling) RicochetLaw.Advance(ref state, seconds, slug, air, wind, gravity);
        else ExternalBallistics.Advance(ref state, seconds, ExternalBallistics.CoefficientOf(weapon.Projectile), air, wind, gravity);
    }

    /// <summary>What one listener hears of a ricochet's slug: its crack while it is still faster than
    /// sound (Whitham's law on the flattened slug, an estimate for a blunt body), and its whine.</summary>
    private static List<TransientSound> RicochetSounds(Leg leg, Vector3 ear, Air air)
    {
        var sounds = BulletFlyby.CrackSounds(leg.Path, ear, leg.Slug.Across, leg.Slug.Length, air);
        float range = 0f;
        for (int i = 1; i < leg.Path.Count; i++) range += Vector3.Distance(leg.Path[i - 1].Position, leg.Path[i].Position);
        sounds.AddRange(Ricochet.WhineSounds(leg.From, leg.Velocity, leg.Slug, range, leg.Seconds, ear, air));
        return sounds;
    }

    /// <summary>
    /// Whether a round meeting <paramref name="hit"/> at <paramref name="at"/> ricochets off it: by the
    /// face's material and the grazing angle (<see cref="RicochetLaw.TryBounce"/>), with dice that are the
    /// flight's own for this bounce, so the flight flown ahead and the real one bounce alike.
    /// </summary>
    private static bool TryRicochet(int seed, int bounces, Slug slug, World world, OpenFPS.Geometry.TriangleWorld? geometry, Entity hit,
                                    Vector3 at, Vector3 velocity, out RicochetLaw.Outcome outcome, out Vector3 normal, out Vector3 face)
    {
        outcome = default;
        Face(world, hit, at, velocity, out normal, out face, geometry);
        if (bounces >= MaxBounces || IsPerson(world, hit)) return false;
        var dice = new Random((int)(BulletFlyby.Mix((uint)seed, (uint)bounces + 1u) & 0x7fffffff));
        return RicochetLaw.TryBounce(MaterialOf(world, hit), velocity, normal, slug, dice, out outcome);
    }

    private static string MaterialOf(World world, Entity e)
        => world.Has<MaterialComponent>(e) ? world.Get<MaterialComponent>(e).Material ?? "Generic" : "Generic";

    /// <summary>
    /// The face of a part a round met at <paramref name="at"/>: its outward normal (against the round's
    /// way), and its size as width, height and thickness, the thickness being the part's extent along
    /// the normal (a wall's face is its length by its height, a floor's its length by its depth).
    /// </summary>
    internal static void Face(World world, Entity e, Vector3 at, Vector3 velocity, out Vector3 normal, out Vector3 size,
                              OpenFPS.Geometry.TriangleWorld? geometry = null)
    {
        normal = -Vector3.Normalize(velocity + new Vector3(0f, 0f, 1e-9f));
        size = new Vector3(1f, 1f, 0.1f);
        if (!world.Has<Transform>(e) || !world.Has<ColliderComponent>(e)) return;
        var t = world.Get<Transform>(e);
        var c = world.Get<ColliderComponent>(e);
        Vector3 rel = at - t.Position;
        // The face from the triangle it met (docs/GEOMETRY.md 3.6), right at an edge and on any shape: a
        // box's largest axis guessed the end of a long wall near its edge rather than its face.
        if (c.Shape == ColliderShape.Box && geometry != null && TriangleNormal(geometry, e.Id, at, velocity, out var met))
        {
            var local = Vector3.Transform(met, Quaternion.Inverse(t.Rotation));
            float ax = MathF.Abs(local.X), ay = MathF.Abs(local.Y), az = MathF.Abs(local.Z);
            if (ax >= ay && ax >= az) size = new Vector3(c.Size.Z, c.Size.Y, c.Size.X);
            else if (ay >= az) size = new Vector3(c.Size.X, c.Size.Z, c.Size.Y);
            else size = new Vector3(c.Size.X, c.Size.Y, c.Size.Z);
            normal = met;
            if (Vector3.Dot(normal, velocity) > 0f) normal = -normal;
            return;
        }
        if (c.Shape == ColliderShape.Box)
        {
            var inverse = Quaternion.Inverse(t.Rotation);
            Vector3 local = Vector3.Transform(rel, inverse);
            Vector3 half = Vector3.Max(c.Size * 0.5f, new Vector3(1e-4f));
            float ex = MathF.Abs(local.X) / half.X, ey = MathF.Abs(local.Y) / half.Y, ez = MathF.Abs(local.Z) / half.Z;
            Vector3 axis;
            if (ex >= ey && ex >= ez) { axis = new Vector3(MathF.Sign(local.X), 0f, 0f); size = new Vector3(c.Size.Z, c.Size.Y, c.Size.X); }
            else if (ey >= ez) { axis = new Vector3(0f, MathF.Sign(local.Y), 0f); size = new Vector3(c.Size.X, c.Size.Z, c.Size.Y); }
            else { axis = new Vector3(0f, 0f, MathF.Sign(local.Z)); size = new Vector3(c.Size.X, c.Size.Y, c.Size.Z); }
            if (axis == Vector3.Zero) axis = Vector3.UnitY;
            normal = Vector3.Normalize(Vector3.Transform(axis, t.Rotation));
        }
        else if (c.Shape is ColliderShape.Cylinder or ColliderShape.Cone)
        {
            float halfHeight = c.Size.Y * 0.5f;
            Vector3 radial = new(rel.X, 0f, rel.Z);
            if (MathF.Abs(rel.Y) >= halfHeight - 1e-3f || radial.LengthSquared() < 1e-8f)
            { normal = new Vector3(0f, MathF.Sign(rel.Y) == 0 ? 1f : MathF.Sign(rel.Y), 0f); size = new Vector3(c.Size.X, c.Size.X, c.Size.Y); }
            else { normal = Vector3.Normalize(radial); size = new Vector3(MathF.PI * c.Size.X * 0.5f, c.Size.Y, c.Size.X); }
        }
        else
        {
            if (rel.LengthSquared() > 1e-8f) normal = Vector3.Normalize(rel);
            size = new Vector3(c.Size.X, c.Size.X, c.Size.X);
        }
        if (Vector3.Dot(normal, velocity) > 0f) normal = -normal;
    }

    /// <summary>The triangle world a map's grid has when the game builds one.</summary>
    private static OpenFPS.Geometry.TriangleWorld? GeometryOf(SpatialGrid<Entity> grid) => grid.Geometry;

    /// <summary>The outward normal of the face of <paramref name="owner"/>'s solid a round met at
    /// <paramref name="at"/>: a short ray along its way, from just before the point to just past it.</summary>
    internal static bool TriangleNormal(OpenFPS.Geometry.TriangleWorld geometry, int owner, Vector3 at, Vector3 velocity, out Vector3 normal)
    {
        normal = default;
        float speed = velocity.Length();
        if (speed < 1e-6f) return false;
        var d = velocity / speed;
        var only = new OnlyOwner(owner);
        if (!geometry.Closest(at - d * 0.05f, d, 0.1f, OpenFPS.Geometry.GeometryLayers.Bullets, OpenFPS.Geometry.RayFaces.Front,
                              ref only, out var hit)) return false;
        normal = hit.Normal;
        return true;
    }

    private readonly struct OnlyOwner : OpenFPS.Geometry.IGeometryFilter
    {
        private readonly int _owner;
        public OnlyOwner(int owner) => _owner = owner;
        public bool Accept(int owner, in OpenFPS.Geometry.Surface surface) => owner == _owner;
    }

    private static bool IsGlass(World world, Entity e)
        => world.Has<MaterialComponent>(e) && AcousticRegistry.IsGlass(world.Get<MaterialComponent>(e).Material);

    /// <summary>The scope on a weapon: its own, for now. An attachment would be looked up here.</summary>
    public static string ScopeOf(WeaponDefinition weapon) => weapon.ScopeId;

    /// <summary>The person or player nearest the crosshair inside the scope's view, or -1.</summary>
    private static int NearestToCrosshair(World world, int self, Vector3 eye, float yaw, float pitch, float fovDegrees)
    {
        int best = -1;
        float bestAngle = float.MaxValue;
        world.Query(new QueryDescription().WithAll<Transform>(), (Entity e, ref Transform t) =>
        {
            if (e.Id == self || !IsPerson(world, e) || world.Has<DeadComponent>(e)) return;
            var (r, u, ahead) = ScopeMath.Offset(eye, yaw, pitch, t.Position + new Vector3(0f, 1.2f, 0f));
            if (ahead > 2000f || !ScopeMath.InView(r, u, ahead, MathF.Max(1f, fovDegrees))) return;
            float a = r * r + u * u;
            if (a < bestAngle) { bestAngle = a; best = e.Id; }
        });
        return best;
    }

    /// <summary>Flies every bullet on this map on to now, and resolves what each meets.</summary>
    private void FlyBullets(string mapId)
    {
        if (_flights.Count == 0) return;
        if (!_maps.TryGetMap(mapId, out var world, out _, out var grid, out var lookup)) return;
        double now = Clock();
        var air = AirOn(mapId);
        float gravity = PhysicsConstants.GravityOf(world);

        for (int i = _flights.Count - 1; i >= 0; i--)
        {
            var f = _flights[i];
            if (f.MapId != mapId) continue;
            bool done = false;
            while (!done && f.At < now - 1e-6)
            {
                float dt = (float)Math.Min(SegmentSeconds, now - f.At);
                var before = f.State;
                Fly(ref f.State, f.Slug, f.Weapon, dt, air, WindOn(f, f.State), gravity);
                double segStart = f.At;
                f.At += dt;
                done = Segment(f, world, grid, lookup, before, f.State, segStart, dt, now);
                if (!done && (f.State.Seconds > MaxFlightSeconds || f.State.Position.Y < PhysicsConstants.MapMinimumY
                              || (f.Slug.Tumbling && f.State.Velocity.LengthSquared() < MinSlugSpeed * MinSlugSpeed)))
                    done = true;
            }
            // A round that met nothing says nothing: the silence after the shot is the answer.
            if (done) _flights.RemoveAt(i);
        }
    }

    /// <summary>
    /// One stretch of a bullet's flight: what it hits first along it, if anything. True when the
    /// bullet has stopped. Glass is broken and passed through; the bullet goes on.
    /// </summary>
    private bool Segment(Flight f, World world, SpatialGrid<Entity> grid, Dictionary<int, Entity> lookup,
                         BulletState before, BulletState after, double segStart, float dt, double now)
    {
        Vector3 a = before.Position, b = after.Position;
        Vector3 path = b - a;
        float length = path.Length();
        if (length < 1e-5f) return false;
        Vector3 dir = path / length;

        bool struck = FirstHit(f, world, grid, a, b, dt, segStart, now, f.BrokenGlass,
                               out var hitEntity, out float nearest, out bool hitBody, out float bodyHeight);
        // The spotter watches where it passes the target, over as much of this stretch as it flew
        // before it struck anything. A hit on the target itself is answered by the chime instead.
        if (!f.Called && f.TargetId >= 0 && !(hitBody && hitEntity.Id == f.TargetId)
            && lookup.TryGetValue(f.TargetId, out var target) && world.IsAlive(target))
        {
            float flown = !struck ? 1f : nearest / length;
            WatchPass(f, world, target, a, a + path * flown, segStart, dt * flown, now);
        }
        if (!struck) return false;

        Vector3 at = a + dir * nearest;
        float metres = Vector3.Distance(f.Eye, at);
        float seconds = before.Seconds + dt * nearest / length;
        // The admin gun's round does what its mode says to whatever it meets first: vaporize, freeze or
        // inspect (CombatService.AdminGun.cs). On kill it is an ordinary round that kills whoever it
        // hits; a freezing round goes through glass as any round does.
        if (f.Admin is { } mode && mode != AdminGunMode.Kill
            && !(mode == AdminGunMode.Freeze && !hitBody && IsGlass(world, hitEntity)))
            return AdminStrike(f, mode, world, grid, lookup, hitEntity, hitBody, at, metres);
        if (hitBody)
        {
            bool head = bodyHeight >= ExternalBallistics.HeadFrom;
            int damage = f.Admin == AdminGunMode.Kill ? AdminKillDamage : f.Weapon.DamageAt(metres) * (head ? 2 : 1);
            if (f.Bounces > 0 && f.Admin == null)
            {
                // A ricochet's slug: flattened, tumbling and slower, it does what its energy does
                // against the round's at the muzzle, and a deformed, yawing body wounds less than a
                // bullet arriving point first (taken as seven tenths).
                float speedNow = MathHelper.Lerp(before.Velocity.Length(), after.Velocity.Length(), nearest / length);
                float joules = 0.5f * f.Slug.MassKg * speedNow * speedNow;
                damage = Math.Max(1, (int)MathF.Round(damage * 0.7f * MathF.Min(1f, joules / MathF.Max(1f, f.MuzzleJoules))));
            }
            string whom = NameOf(world, hitEntity);
            var shooter = f.Shooter;
            // The chime when the bullet gets there: at 400 m that is over half a second after the shot.
            bool killed = Wound(shooter, world, grid, hitEntity, damage, f.Weapon,
                                m => _server.SendToSession(shooter, m), head);
            _server.SendToSession(shooter, new TextEvent { Text = HitWords(world, hitEntity, killed, head, metres, shooter.Units) });
            // The round's momentum goes into the part it hit (a bullet lodges or passes; all of it is the upper bound): a
            // person it does not kill jolts, and a heavy enough blow would fell them (docs/PHYSICS_BOUNDARY.md 18.16).
            if (!killed && world.IsAlive(hitEntity))
                BodyWorldSystem.TryStrike(world, hitEntity,
                    Vector3.Lerp(before.Velocity, after.Velocity, nearest / length) * f.Slug.MassKg, at, out _, out _);
            f.Called = true;   // the chime is the call
            Log.Information("{User}'s {Weapon} round hit {Whom} at {Metres:F0} m after {Seconds:F2} s{Head}.",
                            f.Shooter.Username, f.Weapon.DisplayName, whom, metres, seconds, head ? ", in the head" : "");
            return true;
        }

        var tr = world.Get<Transform>(hitEntity);
        var col = world.Get<ColliderComponent>(hitEntity);
        string material = world.Has<MaterialComponent>(hitEntity)
            ? world.Get<MaterialComponent>(hitEntity).Material ?? "Generic" : "Generic";
        if (AcousticRegistry.IsGlass(material))
        {
            // A rifle bullet goes through a window and on, a little slower; the window does not.
            f.BrokenGlass.Add(hitEntity.Id);
            BreakGlass(f.Shooter, world, grid, lookup, hitEntity, tr, col, f.Weapon, f.State.Velocity.Length());
            f.State.Velocity *= 0.9f;
            return false;
        }
        Vector3 velocity = Vector3.Lerp(before.Velocity, after.Velocity, nearest / length);
        float speed = velocity.Length();
        float frac = nearest / length;
        if (TryRicochet(f.Seed, f.Bounces, f.Slug, world, GeometryOf(grid), hitEntity, at, velocity, out var bounce, out var normal, out var face))
        {
            // It skips: the strike is heard at the face with the energy it left there, and the slug
            // flies on from just off the face, tumbling, to be met by whatever is in its new way.
            EmitStrike(f, world, grid, hitEntity, material, at, normal, face, speed, bounce.GrazeRadians, bounce.Kept, f.Slug);
            f.Slug = bounce.Slug;
            f.Bounces++;
            f.State = new BulletState
            {
                Position = at + normal * 0.002f,
                Velocity = bounce.Velocity,
                Seconds = before.Seconds + dt * frac,
                Travelled = before.Travelled + nearest,
            };
            f.At = segStart + dt * frac;
            f.Called = true;
            _server.SendToSession(f.Shooter, new TextEvent { Text = $"Ricochet off {ThingName(world, hitEntity)}." });
            Log.Information("{User}'s {Weapon} round ricocheted off {What} ({Material}) at {Graze:F1} degrees, {Speed:F0} to {Out:F0} m/s.",
                            f.Shooter.Username, f.Weapon.DisplayName, ThingName(world, hitEntity), material,
                            bounce.GrazeRadians * 180f / MathF.PI, speed, bounce.Velocity.Length());
            return false;
        }
        float graze = MathF.Asin(Math.Clamp(-Vector3.Dot(Vector3.Normalize(velocity), normal), 0f, 1f));
        EmitStrike(f, world, grid, hitEntity, material, at, normal, face, speed, graze, 0f, f.Slug);
        // What it ended in, for the shooter alone, by the name the map gives it, never the material
        // (a sofa's is "Audience"; Cody, 2026-10-04).
        f.Called = true;
        _server.SendToSession(f.Shooter, new TextEvent { Text = StruckWords(world, hitEntity, metres, f.Shooter.Units) });
        Log.Information("{User}'s {Weapon} round hit {What} ({Id}) at {Metres:F0} m after {Seconds:F2} s.",
                        f.Shooter.Username, f.Weapon.DisplayName, ThingName(world, hitEntity), hitEntity.Id, metres, seconds);
        return true;
    }

    /// <summary>
    /// The sound of a round striking a part (<see cref="BulletImpact"/>): the strike at the face, from
    /// the part's material and the size of the face it met, and what it throws off landing on the floor
    /// below. <paramref name="kept"/> is the share of its speed it went on with: nought for one that
    /// stopped there.
    /// </summary>
    private void EmitStrike(Flight f, World world, SpatialGrid<Entity> grid, Entity hit, string material, Vector3 at,
                            Vector3 normal, Vector3 face, float speed, float graze, float kept, Slug slug)
    {
        // Where what it throws off comes down: the floor under a point just off the face.
        Vector3 off = at + normal * 0.3f;
        float ground = PhysicsUtils.GetGroundHeight(world, grid, off + new Vector3(0f, 0.05f, 0f), out string floor);
        if (!float.IsFinite(ground) || ground > at.Y + 0.05f || ground < at.Y - 60f) { ground = at.Y; floor = material; }
        var strike = BulletImpact.From(material, speed, f.Weapon, graze, kept, face, string.IsNullOrEmpty(floor) ? material : floor,
                                       at.Y - ground, slug.MassKg, slug.Across, slug.Length);
        var foot = new Vector3(off.X, ground, off.Z);
        _server.EmitWorldAudio(f.MapId, hit.Id, kept > 0f ? "a ricochet" : "a bullet striking", BulletImpact.Sounds(strike, at, foot));
    }

    /// <summary>
    /// What a stretch of a round's flight meets first, if anything: a person, where the path enters the
    /// upright body (in the body's own frame, so one who is walking has to be led), or anything solid,
    /// where the path enters its box, cylinder or sphere. Nearest along the path wins, whatever the
    /// distance between centres. Not the shooter, not what they are riding in, not a carried thing, not
    /// a body already down, and not a pane this round has already gone through.
    /// </summary>
    private bool FirstHit(Flight f, World world, SpatialGrid<Entity> grid, Vector3 a, Vector3 b, float dt,
                          double segStart, double now, HashSet<int> passed,
                          out Entity hit, out float nearest, out bool hitBody, out float bodyHeight)
        => FirstHit(f.ShooterId, f.RideId, world, grid, a, b, dt, segStart, now, passed, out hit, out nearest, out hitBody, out bodyHeight);

    private bool FirstHit(int shooterId, int rideId, World world, SpatialGrid<Entity> grid, Vector3 a, Vector3 b, float dt,
                          double segStart, double now, HashSet<int> passed,
                          out Entity hit, out float nearest, out bool hitBody, out float bodyHeight)
    {
        hit = Entity.Null; nearest = float.MaxValue; hitBody = false; bodyHeight = 0f;
        Vector3 path = b - a;
        float length = path.Length();
        if (length < 1e-5f) return false;
        Vector3 dir = path / length;
        var geometry = grid.Geometry;
        if (geometry != null && LookupFor(world) is { } lookup)
        {
            // The static solids from the triangle world (docs/GEOMETRY.md 3.6): where the path enters the
            // nearest one, or at once if it starts inside one, as the box test had it.
            var filter = new StaticStrike { Shooter = shooterId, Ride = rideId, Passed = passed, World = world, Lookup = lookup };
            if (StaticFirstHit(geometry, a, dir, length, ref filter, out var s, out float d) && lookup.TryGetValue(s, out var struck))
            {
                nearest = d; hit = struck; hitBody = false; bodyHeight = 0f;
            }
            grid.CollectDynamicInRadius(a + path * 0.5f, length * 0.5f + 3f, _near, _nearSeen);
        }
        else grid.CollectInRadius(a + path * 0.5f, length * 0.5f + 3f, _near, _nearSeen);
        foreach (var e in _near)
        {
            if (e.Id == shooterId || !world.IsAlive(e) || !world.Has<Transform>(e)) continue;
            if (rideId >= 0 && PartOf(world, e, rideId)) continue;
            var t = world.Get<Transform>(e);
            if (IsPerson(world, e))
            {
                if (world.Has<DeadComponent>(e)) continue;
                Vector3 vel = world.Has<Velocity>(e) ? world.Get<Velocity>(e).Linear : Vector3.Zero;
                // Where they stood when this stretch began: they have moved on to here by now (or, flown
                // ahead, will have got there by then).
                Vector3 feet = t.Position - vel * (float)(now - segStart);
                if (ExternalBallistics.SegmentHitsBody(a, b, dt, feet, vel, ExternalBallistics.BodyRadius,
                                                       ExternalBallistics.BodyHeight, out float frac, out float h)
                    && frac * length < nearest)
                {
                    nearest = frac * length; hit = e; hitBody = true; bodyHeight = h;
                }
                continue;
            }
            if (!world.Has<ColliderComponent>(e) || world.Has<ItemComponent>(e)) continue;
            var c = world.Get<ColliderComponent>(e);
            if (!c.IsSolid || passed.Contains(e.Id)) continue;
            bool crossed; float d;
            if (c.Shape == ColliderShape.Box)
                crossed = GeometryUtils.RayIntersectsOBB(a, dir, t.Position, c.Size, t.Rotation, out d);
            else if (c.Shape is ColliderShape.Cylinder or ColliderShape.Cone)
                crossed = GeometryUtils.RayIntersectsCylinder(a, dir, t.Position, c.Size.X * 0.5f, c.Size.Y, out d);
            else
                crossed = GeometryUtils.RayIntersectsSphere(a, dir, t.Position, c.Size.X * 0.5f, out d, out _);
            if (crossed && d >= 0f && d <= length && d < nearest) { nearest = d; hit = e; hitBody = false; bodyHeight = 0f; }
        }
        return hit != Entity.Null;
    }

    /// <summary>
    /// The first static solid a round's straight path from <paramref name="a"/> along <paramref name="dir"/>
    /// meets within <paramref name="length"/>: its owner and how far along. Public for the parity harness.
    /// </summary>
    public static bool StaticFirstHit<F>(OpenFPS.Geometry.TriangleWorld geometry, Vector3 a, Vector3 dir, float length,
                                         ref F filter, out int owner, out float distance)
        where F : OpenFPS.Geometry.IGeometryFilter
    {
        owner = -1; distance = float.MaxValue;
        if (!geometry.Enter(a, dir, length, OpenFPS.Geometry.GeometryLayers.Bullets, ref filter, out var h)) return false;
        owner = h.Owner; distance = h.T;
        return true;
    }

    /// <summary>What a round strikes among the static solids: not its shooter, not what they ride in,
    /// not a pane it has already gone through.</summary>
    public struct StaticStrike : OpenFPS.Geometry.IGeometryFilter
    {
        public int Shooter, Ride;
        public HashSet<int>? Passed;
        public World World;
        public Dictionary<int, Entity> Lookup;
        public readonly bool Accept(int owner, in OpenFPS.Geometry.Surface surface)
        {
            if (owner == Shooter) return false;
            if (Passed != null && Passed.Contains(owner)) return false;
            if (Ride >= 0)
            {
                if (owner == Ride) return false;
                if (Lookup.TryGetValue(owner, out var e) && World.IsAlive(e) && PartOf(World, e, Ride)) return false;
            }
            return true;
        }
    }

    /// <summary>The id-to-entity table of the map a world belongs to.</summary>
    private Dictionary<int, Entity>? LookupFor(World world)
    {
        if (ReferenceEquals(_lookupWorld, world)) return _lookup;
        foreach (var kv in _maps.GetAllMaps())
            if (ReferenceEquals(kv.Value.world, world)) { _lookupWorld = world; _lookup = kv.Value.lookup; return _lookup; }
        return null;
    }
    private World? _lookupWorld;
    private Dictionary<int, Entity>? _lookup;

    /// <summary>Whether an entity is a composite or one of its parts.</summary>
    private static bool PartOf(World world, Entity e, int rootId)
        => e.Id == rootId || (world.Has<ParentComponent>(e) && world.Get<ParentComponent>(e).ParentEntityId == rootId);

    /// <summary>
    /// Watches the bullet pass the target's distance, and calls where it went against the target's
    /// chest: the spotter's call, which is what a shooter who cannot see the strike needs to correct.
    /// </summary>
    private void WatchPass(Flight f, World world, Entity target, Vector3 a, Vector3 b, double segStart, float dt, double now)
    {
        var t = world.Get<Transform>(target);
        Vector3 vel = world.Has<Velocity>(target) ? world.Get<Velocity>(target).Linear : Vector3.Zero;
        Vector3 chestStart = t.Position - vel * (float)(now - segStart) + new Vector3(0f, 1.2f, 0f);
        Vector3 chestEnd = chestStart + vel * dt;
        float alongA = Vector3.Dot(a - f.Eye, f.Sight) - Vector3.Dot(chestStart - f.Eye, f.Sight);
        float alongB = Vector3.Dot(b - f.Eye, f.Sight) - Vector3.Dot(chestEnd - f.Eye, f.Sight);
        if (alongA > 0f || alongB < 0f) return;
        float s = alongA / MathF.Min(-1e-6f, alongA - alongB);
        Vector3 bullet = Vector3.Lerp(a, b, s);
        Vector3 chest = Vector3.Lerp(chestStart, chestEnd, s);
        f.Called = true;
        Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, f.Sight) + new Vector3(1e-6f, 0f, 0f));
        Vector3 up = Vector3.Cross(f.Sight, right);
        Vector3 off = bullet - chest;
        _server.SendToSession(f.Shooter, new TextEvent { Text = SpotterCall(Vector3.Dot(off, right), Vector3.Dot(off, up), f.Shooter.Units) });
    }


    /// <summary>"Miss. 40 centimetres low, 20 left." Each part only when it is more than a few
    /// centimetres, and in metres past one. A US shooter hears inches and feet.</summary>
    public static string SpotterCall(float right, float up, UnitSystem units = UnitSystem.Metric)
    {
        string Size(float m)
        {
            float a = MathF.Abs(m);
            return a >= 1f ? units == UnitSystem.US ? UnitWords.Distance(a, units) : $"{a:0.#} metres"
                           : UnitWords.ShortDistance(a, units);
        }
        var parts = new List<string>();
        if (MathF.Abs(up) >= 0.05f) parts.Add($"{Size(up)} {(up > 0f ? "high" : "low")}");
        if (MathF.Abs(right) >= 0.05f) parts.Add($"{Size(right)} {(right > 0f ? "right" : "left")}");
        return parts.Count == 0 ? "Miss, just past the edge." : "Miss. " + string.Join(", ", parts) + ".";
    }

    /// <summary>A person: a player, or somebody walking in the street. Things with health that are not
    /// people (a destructible crate) are not wounded or killed by this.</summary>
    public static bool IsPerson(World world, Entity e)
        => world.Has<PlayerComponent>(e) || world.Has<Pedestrian>(e);

    /// <summary>
    /// A window going out: the break up at the window, then the glass landing at the foot of the wall,
    /// sqrt(2h/g) later, which tells a listener which floor the shot was on.
    /// </summary>
    private void BreakGlass(UserSession session, World world, SpatialGrid<Entity> grid, Dictionary<int, Entity> lookup,
                            Entity pane, Transform t, ColliderComponent collider, WeaponDefinition weapon, float speed)
    {
        // The pane is the box's two larger sides, and it faces along the thinnest: a car's side glass is a box
        // thin across the car, a windscreen thin along it.
        Vector3 box = collider.Size;
        Vector3 axis = box.X <= box.Y && box.X <= box.Z ? Vector3.UnitX : box.Y <= box.Z ? Vector3.UnitY : Vector3.UnitZ;
        Vector2 face = axis == Vector3.UnitX ? new Vector2(box.Z, box.Y) : axis == Vector3.UnitY ? new Vector2(box.X, box.Z) : new Vector2(box.X, box.Y);
        var glass = new GlassPane(
            Centre: t.Position,
            Size: new Vector2(MathF.Max(0.3f, face.X), MathF.Max(0.3f, face.Y)),
            Normal: Vector3.Transform(axis, t.Rotation),
            // What kind of glass it is, from what the map says the part is (GlassKind): a house window
            // annealed, a shop front, a door, a shelter or a car's side window tempered, a windscreen laminated.
            Type: GlassKind.Of(GlazedPartOf(world, lookup, pane, box, _maps.Prefabs)),
            HeightAboveGround: MathF.Max(0f, t.Position.Y - collider.Size.Y * 0.5f));

        Span<GlassEvent> buffer = stackalloc GlassEvent[48];
        int count = GlassBreak.Resolve(glass, t.Position, weapon, pane.Id, buffer);
        if (count == 0) return;

        var events = new List<GlassEvent>(count);
        for (int i = 0; i < count; i++) events.Add(buffer[i]);

        // The pane's own thickness where the prefab says how it is built (a glazing box is two leaves with
        // the depth of the box between them), else the box's depth; and what the glass lands on.
        float thickness = world.Has<AcousticComponent>(pane) && world.Get<AcousticComponent>(pane).LeafMetres > 0f
            ? world.Get<AcousticComponent>(pane).LeafMetres : MathF.Max(0.003f, collider.Size.Z);
        Vector3 foot = t.Position - new Vector3(0f, glass.HeightAboveGround + collider.Size.Y * 0.5f, 0f) + glass.Normal * 0.8f;
        PhysicsUtils.GetGroundHeight(world, grid, foot + new Vector3(0f, 0.5f, 0f), new[] { pane }, out string ground);
        _server.EmitWorldAudio(session.CurrentMapId, pane.Id, "glass",
                               GlassSound.From(events, glass, weapon, thickness,
                                               string.IsNullOrEmpty(ground) ? "Concrete" : ground, pane.Id, speed));
        // A pane that only took a hole stays where it is: a laminated windscreen cracks round the hole and
        // holds, and a fast rifle round drills annealed glass. Only a pane that fails comes out of its frame.
        if (!GlassBreak.Shatters(glass.Type, weapon)) return;
        _maps.DestroyEntity(session.CurrentMapId, pane);
        _server.BroadcastRemoval(session.CurrentMapId, pane.Id);
    }

    /// <summary>A glass entity as the glass kind needs it: its prefab and the glazing that declares, and, when it is a
    /// part of a composite, the composite's template and where the part sits in it.</summary>
    private static GlazedPart GlazedPartOf(World world, Dictionary<int, Entity> lookup, Entity pane, Vector3 size,
                                           IReadOnlyDictionary<string, OpenFPS.Server.Repositories.PrefabTemplate> prefabs)
    {
        string prefab = world.Has<IdentityComponent>(pane) ? world.Get<IdentityComponent>(pane).PrefabId ?? "" : "";
        string owner = "";
        Vector3 local = Vector3.Zero;
        if (world.Has<ParentComponent>(pane))
        {
            var parent = world.Get<ParentComponent>(pane);
            local = parent.LocalPosition;
            if (lookup.TryGetValue(parent.ParentEntityId, out var whole) && world.Has<CompositeComponent>(whole))
                owner = world.Get<CompositeComponent>(whole).TemplateId ?? "";
        }
        var glazing = prefabs.TryGetValue(prefab.ToLowerInvariant(), out var t) ? t.Glazing : null;
        return new GlazedPart(prefab, glazing, owner, local, size);
    }

    // ── Wounds and death ────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Takes health from a person, tells the shooter (and nobody else) by a <see cref="HitConfirm"/>,
    /// and kills them at none. A player who is hit is told so, with what they have left, because
    /// otherwise they cannot know: there is no red edge to the screen.
    /// </summary>
    public bool Wound(UserSession shooter, World world, SpatialGrid<Entity> grid, Entity target, int damage,
                      WeaponDefinition weapon, Action<IMessage> replyToShooter, bool headshot = false)
    {
        if (!world.Has<HealthComponent>(target)) world.Add(target, new HealthComponent { Current = 100, Max = 100 });
        ref var health = ref world.Get<HealthComponent>(target);
        if (health.Max <= 0) health.Max = 100;
        int before = health.Current;
        health.Current = Math.Max(0, health.Current - Math.Max(1, damage));
        bool killed = health.Current == 0;
        int left = health.Current, max = health.Max;

        replyToShooter(new HitConfirm { TargetEntityId = target.Id, Killed = killed, Headshot = headshot });
        Log.Information("{Shooter} hit {Target} ({Id}) with the {Weapon} for {Damage}: {Before} to {After}.",
                        shooter.Username, NameOf(world, target), target.Id, weapon.DisplayName, damage, before, left);

        var victim = SessionOf(world, target);
        if (victim != null && !killed)
            _server.SendToSession(victim, new TextEvent { Text = $"You are hit. {left * 100 / Math.Max(1, max)} percent." });
        if (killed) Kill(shooter.CurrentMapId, world, grid, target, victim);
        return killed;
    }

    private void Kill(string mapId, World world, SpatialGrid<Entity> grid, Entity target, UserSession? victim)
    {
        double now = Clock();
        world.Add(target, new DeadComponent { DiedAt = now });
        if (world.Has<Velocity>(target)) world.Get<Velocity>(target).Linear = Vector3.Zero;
        var body = Bodies.Lay(_maps, mapId, world, grid, target, now);
        // What they carried stays where they fell, beside the body: a body they had over their shoulder
        // let go of, and everything else in a bag of their belongings (Bodies.LeaveBelongings), so they
        // get up again with nothing. What the bag cannot hold is put down on the ground there.
        if (_maps.TryGetMap(mapId, out _, out _, out _, out var lookup))
        {
            foreach (var let in HandsService.LetGo(world, grid, target, lookup, bodiesOnly: true))
                _server.SyncAudioComponent(let.Id);
            if (Possessions != null)
            {
                Bodies.LeaveBelongings(_maps, Possessions, mapId, world, grid, lookup, target, now, out var gone);
                foreach (int id in gone) _server.BroadcastRemoval(mapId, id);
                foreach (var let in HandsService.LetGo(world, grid, target, lookup, bodiesOnly: false))
                    _server.SyncAudioComponent(let.Id);
            }
        }
        if (victim != null)
        {
            _reloads.Remove(victim);
            _server.SendToSession(victim, new TextEvent
            {
                Text = $"You are dead. You come back in {PlayerRespawnSeconds:0} seconds.",
            });
            // Their beacon goes quiet while they are dead (EntityDefinitionFactory): the body lies there now.
            _server.SyncAudioComponent(target.Id);
        }
        Log.Information("{Target} ({Id}) died.", NameOf(world, target), target.Id);
        // As parts (the lever, BodyWorldSystem.BodyFalls) the fall's sound is each part's own contact, heard as the parts land;
        // otherwise, or while the map's ground is still being made, the scripted two thuds.
        var going = world.Has<Velocity>(target) ? world.Get<Velocity>(target).Linear : Vector3.Zero;
        if (!BodyWorldSystem.TryFell(world, target, going))
            _server.EmitWorldAudio(mapId, body != Entity.Null ? body.Id : target.Id, "a body falling",
                                   BodyFall(world, grid, world.Get<Transform>(target).Position));
    }

    /// <summary>
    /// A person going down: knees and hips from about half a metre, then the trunk from about a metre
    /// nearly half a second later, through the impact model every dropped thing uses.
    /// </summary>
    /// <param name="lowered">Set down from somebody's shoulder rather than collapsing: the same two
    /// contacts, legs then trunk, from a fifth of the height.</param>
    public static List<TransientSound> BodyFall(World world, SpatialGrid<Entity> grid, Vector3 at, bool lowered = false)
    {
        float legs = lowered ? 0.1f : 0.5f, trunk = lowered ? 0.2f : 1.0f;
        float ground = PhysicsUtils.GetGroundHeight(world, grid, at + new Vector3(0, 0.5f, 0), out string floor);
        // No floor found (a height far below the world): they fall where they stand.
        if (!float.IsFinite(ground) || ground < at.Y - 3f) { ground = at.Y; floor = "Generic"; }
        var where = new Vector3(at.X, ground, at.Z);
        var body = AcousticRegistry.GetProperties("Skin");
        var under = AcousticRegistry.GetProperties(string.IsNullOrEmpty(floor) ? "Generic" : floor);
        var sounds = new List<TransientSound>();
        float g = PhysicsConstants.GravityOf(world);
        sounds.AddRange(ImpactAcoustics.Between(body, under, where, MathF.Sqrt(2f * g * legs),
                                                35f, 5000f, 2f, 2f, 0.2f));
        foreach (var s in ImpactAcoustics.Between(body, under, where + new Vector3(0, 0, 0.6f),
                                                  MathF.Sqrt(2f * g * trunk), 40f, 5000f, 2f, 2f, 0.2f))
        {
            var later = s;
            later.DelaySeconds += 0.45f;
            sounds.Add(later);
        }
        return sounds;
    }

    // ── Reloading ───────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// /reload: fills the gun in your hands from what you carry spare, as long as the hands' routine takes
    /// (<see cref="WeaponHandling"/>; quicker with a round still chambered). The rounds move when it
    /// ends, so a reload abandoned by putting the gun away moves none.
    /// </summary>
    public void Reload(UserSession session, Action<IMessage> reply)
    {
        if (!TryGetBody(session, reply, out var world, out _, out var lookup, out var position)) return;
        if (world.Has<DeadComponent>(session.Entity)) { Say(reply, "You are dead."); return; }
        if (HoldsAdminGun(world, session.Entity, lookup, out _)) { Say(reply, "The admin gun never runs dry."); return; }
        if (!HandsService.TryGetHeldWeapon(world, session.Entity, lookup, out var weapon, out var item))
        { Say(reply, "You are not holding anything to reload."); return; }

        double now = Clock();
        if (_reloads.TryGetValue(session, out var pending))
        {
            if (now < pending.DoneAt) { Say(reply, $"You are already reloading the {pending.Weapon.DisplayName}."); return; }
            FinishReload(session, pending, reply);
        }

        var ammo = Arms.Ammo(world, item, weapon);
        var kind = Ammunition.Get(weapon.AmmoId);
        string spoken = kind?.SpokenName ?? weapon.AmmoId;
        if (ammo.Rounds >= ammo.Capacity)
        { Say(reply, $"The {weapon.DisplayName} is full, {Arms.RoundsWords(weapon, ammo.Rounds)}."); return; }
        int reserve = Arms.Reserve(world, session.Entity, weapon.AmmoId);
        if (reserve <= 0)
        { Say(reply, $"You have no {spoken} {kind?.Unit ?? "rounds"} left."); return; }

        int load = Math.Min(ammo.Capacity - ammo.Rounds, reserve);
        bool fromEmpty = ammo.Rounds == 0;
        float seconds = WeaponHandling.ReloadSeconds(weapon, load, fromEmpty);
        _reloads[session] = new Reloading
        {
            MapId = session.CurrentMapId, ItemId = item.Id, Weapon = weapon, Rounds = load, DoneAt = now + seconds,
        };

        var forward = Vector3.Transform(new Vector3(0, 0, 1), world.Get<Transform>(session.Entity).Rotation);
        var key = WeaponHandling.ReloadKey(weapon, load, fromEmpty);
        _server.EmitWorldAudio(session.CurrentMapId, session.Entity.Id, "reload", new[]
        {
            HandSound(position, forward, key, new HandlingSpec(weapon.Id, IsReload: true, load, fromEmpty)),
        });
        // The routine's last click is the gun being ready; a text player hears none, so is told.
        if (session.IsTextClient) Say(reply, $"You start reloading the {weapon.DisplayName}.");
    }

    /// <summary>A handling sound at the hands, following the body while it plays.</summary>
    private static TransientSound HandSound(Vector3 feet, Vector3 forward, string key, HandlingSpec spec) => new()
    {
        Character = SoundCharacter.Knock,
        Position = feet + new Vector3(0f, BodyPoints.Hands.Y, 0f) + forward * BodyPoints.Hands.Z,
        OnBody = true,
        BodyOffset = BodyPoints.Hands,
        LevelDb = WeaponHandling.LevelDb(spec),
        SynthKey = key,
        DecaySeconds = WeaponHandling.Seconds(spec) + 0.25f,
        Noisiness = 1f,
    };

    /// <summary>
    /// The end of a reload: the rounds move from the reserve into the gun, as many as are still there
    /// and still fit. Abandoned if the gun is no longer in the player's hands.
    /// </summary>
    private void FinishReload(UserSession session, Reloading r, Action<IMessage>? reply)
    {
        _reloads.Remove(session);
        void Tell(string text)
        {
            if (reply != null) Say(reply, text);
            else _server.SendToSession(session, new TextEvent { Text = text });
        }
        if (!_maps.TryGetMap(r.MapId, out var world, out _, out _, out var lookup)) return;
        if (session.CurrentMapId != r.MapId || session.Entity == Entity.Null || !world.IsAlive(session.Entity)) return;
        if (!HandsService.TryGetHeldWeapon(world, session.Entity, lookup, out _, out var item) || item.Id != r.ItemId)
        { Tell($"You stop reloading the {r.Weapon.DisplayName}."); return; }

        ref var ammo = ref Arms.Ammo(world, item, r.Weapon);
        int reserve = Arms.Reserve(world, session.Entity, r.Weapon.AmmoId);
        int moved = Math.Min(r.Rounds, Math.Min(reserve, ammo.Capacity - ammo.Rounds));
        ammo.Rounds += Math.Max(0, moved);
        int rounds = ammo.Rounds;
        Arms.AddReserve(world, session.Entity, r.Weapon.AmmoId, -Math.Max(0, moved));
        int spare = Arms.Reserve(world, session.Entity, r.Weapon.AmmoId);
        Tell($"{Arms.RoundsWords(r.Weapon, rounds)}, {spare} spare.");
    }

    /// <summary>/ammo: what is in the gun in your hands, and what you carry spare.</summary>
    public string AmmoReadout(UserSession session)
    {
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out _, out var lookup)
            || session.Entity == Entity.Null || !world.IsAlive(session.Entity))
            return "You are not in the world yet.";
        string spare = Arms.ReserveWords(world, session.Entity);
        string carried = spare.Length == 0 ? "You carry no spare ammunition." : $"You carry {spare}.";
        if (!HandsService.TryGetHeldWeapon(world, session.Entity, lookup, out var weapon, out var item))
            return $"You are not holding a gun. {carried}";
        int rounds = Arms.Ammo(world, item, weapon).Rounds;
        string reloading = _reloads.TryGetValue(session, out var r) && r.ItemId == item.Id ? " You are reloading it." : "";
        return $"The {weapon.DisplayName} has {(rounds <= 0 ? "nothing in it" : Arms.RoundsWords(weapon, rounds))}.{reloading} {carried}";
    }

    // ── Ammunition given by staff ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Reads "/give [NAME] [ammo] KIND [COUNT]": "9mm 60", "ammo 9mm 60", "sean 12 gauge 25". The
    /// count defaults to a box. False when the words do not name ammunition, so the caller can try
    /// them as an item instead.
    /// </summary>
    public static bool TryParseAmmo(IReadOnlyList<string> words, out AmmoType ammo, out int count)
    {
        ammo = null!; count = 0;
        var rest = words.Where(w => !string.IsNullOrWhiteSpace(w)).ToList();
        if (rest.Count > 0 && rest[0].ToLowerInvariant() is "ammo" or "ammunition" or "rounds") rest.RemoveAt(0);
        int? n = null;
        if (rest.Count >= 2 && int.TryParse(rest[^1], out int parsed)) { n = parsed; rest.RemoveAt(rest.Count - 1); }
        if (rest.Count == 0) return false;
        if (!Ammunition.TryFind(string.Join(" ", rest), out ammo) && !Ammunition.TryFind(string.Concat(rest), out ammo)) return false;
        count = n ?? ammo.BoxRounds;
        return true;
    }

    /// <summary>Gives a player spare rounds, said in the same words as an item given.</summary>
    public bool GiveAmmo(UserSession giver, UserSession receiver, AmmoType ammo, int count, out string message)
    {
        message = "";
        if (count < 1 || count > 10000) { message = "Give between 1 and 10000 rounds."; return false; }
        if (!_maps.TryGetMap(receiver.CurrentMapId, out var world, out _, out _, out _)
            || receiver.Entity == Entity.Null || !world.IsAlive(receiver.Entity))
        { message = $"{receiver.Username} is not in the world just now."; return false; }
        Arms.AddReserve(world, receiver.Entity, ammo.Id, count);
        string what = Ammunition.Count(ammo, count);
        Log.Information("{Giver} gave {Receiver} {What}.", giver.Username, receiver.Username, what);
        if (receiver == giver) { message = $"You gave yourself {what}."; return true; }
        _server.SendToSession(receiver, new TextEvent { Text = $"{giver.Username} gave you {what}." });
        message = $"You gave {receiver.Username} {what}.";
        return true;
    }

    // ── Every tick ──────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Finishes the reloads that are due on a map, gets dead players up again and takes dead
    /// pedestrians away. Run on the tick thread, once per map per tick.
    /// </summary>
    public void Update(string mapId, World world)
    {
        FlyBullets(mapId);
        UpdateAutomatic(mapId, world);
        Thaw(world);
        double now = Clock();
        if (_reloads.Count > 0)
            foreach (var (session, r) in _reloads.Where(kv => kv.Value.MapId == mapId && now >= kv.Value.DoneAt).ToList())
                FinishReload(session, r, null);

        List<Entity>? due = null, remind = null;
        world.Query(new QueryDescription().WithAll<DeadComponent>(), (Entity e, ref DeadComponent dead) =>
        {
            // Anybody but a player is taken off at once: their body already lies there.
            if (!world.Has<PlayerComponent>(e)) { (due ??= new List<Entity>()).Add(e); return; }
            double left = dead.DiedAt + PlayerRespawnSeconds - now;
            if (left <= 0) (due ??= new List<Entity>()).Add(e);
            else if (left <= RespawnReminderSeconds && !_reminded.Contains((mapId, e.Id))) (remind ??= new List<Entity>()).Add(e);
        });
        // Somebody who left dead leaves no reminder behind for whoever is given their id next.
        if (_reminded.Count > 0 && LookupFor(world) is { } byId)
            _reminded.RemoveWhere(k => k.MapId == mapId
                && !(byId.TryGetValue(k.Id, out var p) && world.IsAlive(p) && world.Has<DeadComponent>(p)));
        if (remind != null)
            foreach (var e in remind)
            {
                _reminded.Add((mapId, e.Id));
                if (SessionOf(world, e) is { } s)
                    _server.SendToSession(s, new TextEvent { Text = $"You come back in {RespawnReminderSeconds:0} seconds." });
            }
        if (due != null)
            foreach (var e in due)
            {
                if (!world.IsAlive(e)) continue;
                if (world.Has<PlayerComponent>(e)) Respawn(mapId, world, e);
                else TakeAway(mapId, world, e, world.Get<DeadComponent>(e).DiedAt);
            }

        // Somebody new walking where a walker was killed, a minute on.
        for (int i = _comingBack.Count - 1; i >= 0; i--)
        {
            var (map, deadId, dueAt) = _comingBack[i];
            if (map != mapId || now < dueAt) continue;
            _comingBack.RemoveAt(i);
            ReplaceWalker?.Invoke(mapId, world, deadId);
        }

        // Bodies left too long, or too many.
        foreach (var body in Bodies.Due(world, now))
        {
            Log.Information("Map {Map}: the {Name} ({Id}) is taken away.", mapId, NameOf(world, body), body.Id);
            int id = body.Id;
            _maps.DestroyEntity(mapId, body);
            _server.BroadcastRemoval(mapId, id);
        }
    }

    /// <summary>A dead player up again at the spawn, whole.</summary>
    private void Respawn(string mapId, World world, Entity e)
    {
        world.Remove<DeadComponent>(e);
        _reminded.Remove((mapId, e.Id));
        // A player beacon again (EntityDefinitionFactory).
        _server.SyncAudioComponent(e.Id);
        if (world.Has<HealthComponent>(e))
        {
            ref var h = ref world.Get<HealthComponent>(e);
            h.Current = h.Max > 0 ? h.Max : 100;
        }
        if (world.Has<OccupantComponent>(e)) CompositeService.Disembark(world, e);
        ref var t = ref world.Get<Transform>(e);
        t.Position = _maps.GetSpawnPoint(mapId).Position;
        t.IsDirty = true;
        var session = SessionOf(world, e);
        if (session == null) return;
        _server.SendToSession(session, new PlayerSpawned { EntityId = e.Id, SpawnTransform = t });
        _server.SendToSession(session, new TextEvent { Text = "You are back on your feet at the start." });
        Log.Information("{User} respawned.", session.Username);
    }

    /// <summary>
    /// A dead pedestrian taken off the street (their body is already lying there as a body), and, when
    /// they were one of the map's walkers, somebody else walking their way <see cref="WalkerRespawnSeconds"/>
    /// after they died.
    /// </summary>
    private void TakeAway(string mapId, World world, Entity e, double diedAt)
    {
        int id = e.Id;
        if (RetireWalker != null && world.Has<Pedestrian>(e) && RetireWalker(mapId, world, e))
            _comingBack.Add((mapId, id, diedAt + WalkerRespawnSeconds));
        if (!world.IsAlive(e)) return;
        // Whatever the traffic was moving lets go of it, or the next entity given this id inherits it.
        ForgetVehicle?.Invoke(mapId, id);
        _maps.DestroyEntity(mapId, e);
        _server.BroadcastRemoval(mapId, id);
    }

    private UserSession? SessionOf(World world, Entity e)
        => world.Has<PlayerComponent>(e) && _sessions.TryGetSession(world.Get<PlayerComponent>(e).ConnectionId, out var s) ? s : null;

    /// <summary>"Hit pedestrian at 17 metres.", "Killed sean in the head at 340 metres.": what the shot
    /// struck, by name for a player and by what they are for anyone else, and how far.</summary>
    internal static string HitWords(World world, Entity e, bool killed, bool head, float metres, UnitSystem units = UnitSystem.Metric)
    {
        string whom = world.Has<PlayerComponent>(e) ? world.Get<PlayerComponent>(e).Username
                    : world.Has<IdentityComponent>(e) && world.Get<IdentityComponent>(e).Named ? NameOf(world, e)
                    : world.Has<Pedestrian>(e) ? "pedestrian"
                    : NameOf(world, e);
        return $"{(killed ? "Killed" : "Hit")} {whom}{(head ? " in the head" : "")} at {UnitWords.Distance(metres, units, 0)}.";
    }

    /// <summary>"Hit the ground at 120 metres.", "Hit Brandt Court roof at 40 metres.": what a round
    /// ended in that is not a person, by the name the map gives it.</summary>
    internal static string StruckWords(World world, Entity e, float metres, UnitSystem units = UnitSystem.Metric)
        => $"Hit {ThingName(world, e)} at {UnitWords.Distance(metres, units, 0)}.";

    /// <summary>
    /// A thing by the map's name for the part ("Kestrel House north wall"), or its prefab's ("Brick
    /// Wall"), and "the ground" for the ground. Never its material: a sofa's is "Audience".
    /// </summary>
    internal static string ThingName(World world, Entity e)
    {
        string? name = world.Has<IdentityComponent>(e) && !string.IsNullOrWhiteSpace(world.Get<IdentityComponent>(e).Name)
            ? world.Get<IdentityComponent>(e).Name
            : world.Has<NameComponent>(e) && !string.IsNullOrWhiteSpace(world.Get<NameComponent>(e).Name)
                ? world.Get<NameComponent>(e).Name : null;
        if (name == null) return "something";
        return name.Trim().Equals("Ground", StringComparison.OrdinalIgnoreCase) ? "the ground" : name.Trim();
    }

    private static string NameOf(World world, Entity e)
        => world.Has<IdentityComponent>(e) && !string.IsNullOrWhiteSpace(world.Get<IdentityComponent>(e).Name)
            ? world.Get<IdentityComponent>(e).Name
            : world.Has<NameComponent>(e) && !string.IsNullOrWhiteSpace(world.Get<NameComponent>(e).Name)
                ? world.Get<NameComponent>(e).Name
                : world.Has<PlayerComponent>(e) ? world.Get<PlayerComponent>(e).Username : "someone";

    /// <summary>Forgets a player who has gone: their reload and their last shot.</summary>
    public void Forget(UserSession session)
    {
        _reloads.Remove(session);
        _lastShot.Remove(session);
        _automatic.Remove(session);
        _flights.RemoveAll(f => f.Shooter == session);
    }

    /// <summary>The weapon in a player's hands, its rounds and its scope, for the client's keys:
    /// ("", -1, "") with none.</summary>
    public static (string WeaponId, int Rounds, string ScopeId) Held(World world, Entity player, Dictionary<int, Entity> lookup)
        => HandsService.TryGetHeldWeapon(world, player, lookup, out var weapon, out var item)
            ? (weapon.Id, Arms.Ammo(world, item, weapon).Rounds, ScopeOf(weapon))
            : HoldsAdminGun(world, player, lookup, out _) ? (AdminGun.WeaponId, AdminGunRounds, "")
            : ("", -1, "");
}
