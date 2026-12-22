using System.Numerics;
using System.Text;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Server.Systems;
using OpenFPS.Geometry;
using OpenFPS.Physics;
using OpenFPS.Models;

namespace OpenFPS.Instruments;

/// <summary>The driving, traffic and rail replays: state tracks of what the server's vehicle steppers do.</summary>
public static partial class PhysicsReplays
{
    /// <summary>
    /// One drive. <see cref="At"/> is in player coordinates; a NaN height is the floor there. Script steps
    /// are a count of ticks after the keys held: <c>w</c> throttle, <c>s</c> brake (reverse once stopped),
    /// <c>a</c>/<c>d</c> steer, <c>j</c> the handbrake key, <c>-</c> hands off; <c>wd40</c> is throttle and
    /// right for 40 ticks. The engine is switched on at the first tick and cranks for its second.
    /// </summary>
    public sealed record DriveScript(string Name, string Map, Vector3 At, float Heading, string Preset, string Script, string Note,
                                     string? TrailerPreset = null);

    public static readonly DriveScript[] Drives =
    {
        new("city_main_street", "city", new(3f, -120f, 0.05f), 0f, "i4_economy", "-30 w240 -60 s90 -15 s60 -15",
            "up Main Street northbound: crank, eight seconds' throttle, coast, brake to a stop, reverse"),
        new("city_turn", "city", new(3f, -40f, 0.05f), 0f, "i4_economy", "-30 w90 wd30 w45 wa20 -30 s60 -15",
            "away from a standstill, right across the Central Street junction at speed, and a correction left"),
        new("city_wall", "city", new(-3f, -200f, 0.05f), 180f, "v6", "-30 w90 -15 wd60 -30",
            "south on Main Street and steered into the tunnel's west wall: the stop and the impact"),
        new("magnolia_hill", "magnolia_tx", new(-66.2f, 213.2f, float.NaN), 0f, "i4_economy", "-30 w120 -30 s45 -15",
            "up the steepest smooth ground near Magnolia's spawn (7 % on dirt), the pose pitching with it"),
    };

    /// <summary>
    /// Driven tractor-and-trailer rigs: a separate set and stored file from <see cref="Drives"/>, with the
    /// trailer's pose and four wheel states appended, so the four existing drive tracks and their header
    /// stay untouched (docs/TRAILER.md section 2, stage 2).
    /// </summary>
    public static readonly DriveScript[] TrailerDrives =
    {
        new("city_trailer_turn", "city", new(3f, -160f, 0.05f), 0f, "diesel_truck",
            "-30 w150 wd15 w20 wa20 w40 -30",
            "the long-nosed tractor away from a standstill up Main Street with the 48 ft dry van hitched, a right turn and a correction left",
            TrailerPreset: "dry_van_48"),
    };

    public const string TrailerDriveHeader = "tick\tkeys\tx\ty\tz\theading\tspeed\tvx\tvy\tvz\tqx\tqy\tqz\tqw\tthen per wheel: load_daN angular slip_ratio slip_angle surface demand water travel travel_speed";

    public const string DriveHeader = "tick\tkeys\tx\ty\tz\theading\tspeed\tsteer\tthrottle\tbrake\tqx\tqy\tqz\tqw\tdemand\tthen per wheel: load_daN angular slip_ratio slip_angle surface demand water travel travel_speed";

    /// <summary>One wheel as the wire carries it: load daN, angular speed, slip ratio and angle, surface, demand, water,
    /// spring travel and its speed.</summary>
    private static string Wheel(in WheelState w) => $"{w.LoadDaN}\t{w.AngularSpeed}\t{w.SlipRatio}\t{w.SlipAngle}\t{w.Surface}\t{w.Demand}\t{w.Water}\t{w.Travel}\t{w.TravelSpeed}";

    private static string Wheels(WheelState[]? wheels) => wheels == null ? "-" : string.Join('\t', wheels.Select(w => Wheel(w)));

    /// <summary>A drive taken through DrivingSystem.Update, as the server's tick runs it for a seated driver.</summary>
    public static string Drive(LoadedMap map, DriveScript script)
    {
        var ecs = map.World;
        var grid = map.Grid;
        var start = StartOf(map, script.At);
        float yaw = script.Heading * MathF.PI / 180f;
        var profile = MachineRegistry.VehicleFor(script.Preset);
        var car = ecs.Create(
            new Transform { Position = start, Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0), Scale = Vector3.One },
            new DriveComponent { Preset = script.Preset, Heading = yaw },
            new Velocity(), new MaterialComponent { Material = "Metal" },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(profile.WidthMetres, profile.HeightMetres, profile.LengthMetres), IsSolid = true });
        map.Maps.IndexEntity(map.Id, car);
        var driver = ecs.Create(new Transform { Position = start, Rotation = Quaternion.Identity, Scale = Vector3.One },
                                new OccupantComponent { RootEntityId = car.Id, SeatIndex = 0, Controls = true });
        var sb = new StringBuilder();
        sb.Append("# ").Append(script.Name).Append(": ").Append(script.Note).Append('\n');
        sb.Append("# map ").Append(script.Map).Append(", ").Append(script.Preset).Append(", start ").Append(F(start.X, 3)).Append(' ')
          .Append(F(start.Y, 3)).Append(' ').Append(F(start.Z, 3)).Append(", heading ").Append(F(script.Heading, 0))
          .Append(", script ").Append(script.Script).Append('\n');
        sb.Append(DriveHeader).Append('\n');
        try
        {
            DrivingSystem.SetIgnition(ecs, car, true, null);
            float dt = PhysicsConstants.FixedDeltaTime;
            int tick = 0;
            foreach (var token in script.Script.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                int digits = token.Length;
                while (digits > 0 && char.IsDigit(token[digits - 1])) digits--;
                string keys = token[..digits];
                int n = int.Parse(token[digits..], Inv);
                var move = Vector3.Zero;
                foreach (char k in keys)
                    move += k switch { 'w' => Vector3.UnitZ, 's' => -Vector3.UnitZ, 'a' => -Vector3.UnitX, 'd' => Vector3.UnitX, _ => Vector3.Zero };
                for (int i = 0; i < n; i++)
                {
                    tick++;
                    grid.Clear();
                    ecs.Query(new QueryDescription().WithAll<Transform, ColliderComponent>().WithAny<Velocity, PlayerComponent>(),
                        (Entity e, ref Transform t, ref ColliderComponent c) => grid.AddOverlapping(t.Position, c.Size, t.Rotation, e, false));
                    DrivingSystem.ApplyControls(ecs, car, new ClientInputUpdate { SequenceId = tick, DeltaTime = dt, MoveDirection = move, Jump = keys.Contains('j') });
                    DrivingSystem.Update(ecs, grid, map.Data.WalkMin, map.Data.WalkMax, dt);
                    var t = ecs.Get<Transform>(car);
                    var d = ecs.Get<DriveComponent>(car);
                    DrivingSystem.TryGetWheels(ecs, car, out var wheels);
                    sb.Append(tick).Append('\t').Append(keys).Append('\t')
                      .Append(F(t.Position.X, 4)).Append('\t').Append(F(t.Position.Y, 4)).Append('\t').Append(F(t.Position.Z, 4)).Append('\t')
                      .Append(F(d.Heading, 5)).Append('\t').Append(F(d.Speed, 4)).Append('\t').Append(F(d.Steer, 4)).Append('\t')
                      .Append(F(d.Throttle, 3)).Append('\t').Append(F(d.Brake, 3)).Append('\t')
                      .Append(F(t.Rotation.X, 5)).Append('\t').Append(F(t.Rotation.Y, 5)).Append('\t').Append(F(t.Rotation.Z, 5)).Append('\t')
                      .Append(F(t.Rotation.W, 5)).Append('\t').Append(F(d.TyreDemand, 4)).Append('\t').Append(Wheels(wheels)).Append('\n');
                }
            }
        }
        finally
        {
            ecs.Destroy(driver);
            ecs.Destroy(car);
            grid.Clear();
            DrivingSystem.Update(ecs, grid, map.Data.WalkMin, map.Data.WalkMax, PhysicsConstants.FixedDeltaTime);   // forgets the car
        }
        return sb.ToString();
    }

    /// <summary>
    /// One driven trailer replay through DriverSystem.Update and the server's attach helper, with the
    /// tractor's command script and the trailer's pose and wheel states in the same fixed units. A separate
    /// parser path from <see cref="Drive"/> keeps the existing four tracks byte-identical.
    /// </summary>
    public static string TrailerDrive(LoadedMap map, DriveScript script, Func<int, float>? stepOf = null)
    {
        var ecs = map.World;
        var grid = map.Grid;
        var start = StartOf(map, script.At);
        float yaw = script.Heading * MathF.PI / 180f;
        var profile = MachineRegistry.VehicleFor(script.Preset);
        var car = ecs.Create(
            new Transform { Position = start, Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0), Scale = Vector3.One },
            new DriveComponent { Preset = script.Preset, Heading = yaw },
            new Velocity(), new MaterialComponent { Material = "Metal" },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(profile.WidthMetres, profile.HeightMetres, profile.LengthMetres), IsSolid = true });
        map.Maps.IndexEntity(map.Id, car);
        var driver = ecs.Create(new Transform { Position = start, Rotation = Quaternion.Identity, Scale = Vector3.One },
                                new OccupantComponent { RootEntityId = car.Id, SeatIndex = 0, Controls = true });
        Entity trailer = Entity.Null;
        var trailers = new VehicleSystem();
        var sb = new StringBuilder();
        sb.Append("# ").Append(script.Name).Append(": ").Append(script.Note).Append('\n');
        sb.Append("# map ").Append(script.Map).Append(", ").Append(script.Preset)
          .Append(script.TrailerPreset is { Length: > 0 } tp ? " + trailer " + tp : "")
          .Append(", start ").Append(F(start.X, 3)).Append(' ')
          .Append(F(start.Y, 3)).Append(' ').Append(F(start.Z, 3)).Append(", heading ").Append(F(script.Heading, 0))
          .Append(", script ").Append(script.Script).Append('\n');
        sb.Append(TrailerDriveHeader).Append('\n');
        try
        {
            DrivingSystem.SetIgnition(ecs, car, true, null);
            if (script.TrailerPreset is { Length: > 0 } preset)
            {
                trailer = trailers.AttachTrailer(map.Maps, map.Id, ecs, car, preset);
                if (trailer == Entity.Null) throw new InvalidOperationException($"trailer preset '{preset}' could not be attached");
            }
            float fixedDt = PhysicsConstants.FixedDeltaTime;
            int tick = 0;
            foreach (var token in script.Script.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                int digits = token.Length;
                while (digits > 0 && char.IsDigit(token[digits - 1])) digits--;
                string keys = token[..digits];
                int n = int.Parse(token[digits..], Inv);
                var move = Vector3.Zero;
                foreach (char k in keys)
                    move += k switch { 'w' => Vector3.UnitZ, 's' => -Vector3.UnitZ, 'a' => -Vector3.UnitX, 'd' => Vector3.UnitX, _ => Vector3.Zero };
                for (int i = 0; i < n; i++)
                {
                    tick++;
                    float dt = stepOf?.Invoke(tick) ?? fixedDt;
                    grid.Clear();
                    ecs.Query(new QueryDescription().WithAll<Transform, ColliderComponent>().WithAny<Velocity, PlayerComponent>(),
                        (Entity e, ref Transform t, ref ColliderComponent c) => grid.AddOverlapping(t.Position, c.Size, t.Rotation, e, false));
                    DrivingSystem.ApplyControls(ecs, car, new ClientInputUpdate { SequenceId = tick, DeltaTime = dt, MoveDirection = move, Jump = keys.Contains('j') });
                    DrivingSystem.Update(ecs, grid, map.Data.WalkMin, map.Data.WalkMax, dt);
                    if (trailer == Entity.Null) continue;
                    var t = ecs.Get<Transform>(trailer);
                    var vel = ecs.Get<Velocity>(trailer);
                    MathHelper.ToYawPitch(t.Rotation, out float heading, out _);
                    var forward = new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading));
                    float speed = Vector3.Dot(vel.Linear, forward);
                    DrivingSystem.TryGetWheels(ecs, trailer, out var wheels);
                    sb.Append(tick).Append('\t').Append(keys).Append('\t')
                      .Append(F(t.Position.X, 4)).Append('\t').Append(F(t.Position.Y, 4)).Append('\t').Append(F(t.Position.Z, 4)).Append('\t')
                      .Append(F(heading, 5)).Append('\t').Append(F(speed, 4)).Append('\t')
                      .Append(F(vel.Linear.X, 4)).Append('\t').Append(F(vel.Linear.Y, 4)).Append('\t').Append(F(vel.Linear.Z, 4)).Append('\t')
                      .Append(F(t.Rotation.X, 5)).Append('\t').Append(F(t.Rotation.Y, 5)).Append('\t').Append(F(t.Rotation.Z, 5)).Append('\t')
                      .Append(F(t.Rotation.W, 5)).Append('\t').Append(Wheels(wheels)).Append('\n');
                }
            }
        }
        finally
        {
            if (trailer != Entity.Null) trailers.DetachTrailer(map.Maps, map.Id, ecs, car);
            ecs.Destroy(driver);
            ecs.Destroy(car);
            grid.Clear();
            DrivingSystem.Update(ecs, grid, map.Data.WalkMin, map.Data.WalkMax, PhysicsConstants.FixedDeltaTime);   // forgets the car
        }
        return sb.ToString();
    }

    public const string MoverHeader = "second\tmover\tname\tx\ty\tz\tyaw\tspeed\tthen per wheel: load_daN angular slip_ratio slip_angle surface demand water travel travel_speed";

    /// <summary>
    /// The city's traffic for <paramref name="seconds"/> on a freshly loaded map, through VehicleSystem as
    /// the server's tick runs it; every moving thing sampled once a second. <paramref name="stepOf"/> gives a
    /// tick's step instead of the fixed one (PhysicsCrossMachineTests rounds it differently every tick).
    /// </summary>
    public static string Traffic(LoadedMap map, double seconds = 60, Func<int, float>? stepOf = null)
    {
        var vehicles = new VehicleSystem();
        vehicles.Spawn(map.Maps);
        return Movers(map, seconds, dt => vehicles.Update(map.Id, map.World, dt), id => vehicles.TryGetWheels(map.Id, id, out var w) ? w : null, stepOf);
    }

    /// <summary>The city's trains alone, through RailSystem, sampled the same way.</summary>
    public static string Rail(LoadedMap map, double seconds = 90)
    {
        var rail = new RailSystem();
        rail.Spawn(map.Maps);
        return Movers(map, seconds, dt => rail.Update(map.Id, map.World, dt), _ => null, null);
    }

    /// <summary>
    /// The movers' rows, each mover named by its ordinal among the movers (1 up): by the second it was first
    /// sampled, then by the order the world made it in. Not by its entity id, which counts every entity made
    /// before it: a map edit that adds things ahead of the movers (Elm Park's fountain taps, 2026-10-17) moved
    /// every id and rewrote the stored tracks with nothing else changed.
    /// </summary>
    private static string Movers(LoadedMap map, double seconds, Action<float> step, Func<int, WheelState[]?> wheels, Func<int, float>? stepOf)
    {
        var ecs = map.World;
        float dt = PhysicsConstants.FixedDeltaTime;
        var rows = new List<(int Second, (int Id, int Version) Who, string Line)>();
        // Keyed by id and version: a mover made mid-run (a driver out of a parked car) may be given a freed id.
        var first = new Dictionary<(int, int), (int Second, Vector3 At)>();
        var moved = new HashSet<(int, int)>();
        int ticks = (int)Math.Round(seconds * PhysicsConstants.TickRate);
        for (int tick = 1; tick <= ticks; tick++)
        {
            step(stepOf?.Invoke(tick) ?? dt);
            if (tick % PhysicsConstants.TickRate != 0) continue;
            int second = tick / PhysicsConstants.TickRate;
            ecs.Query(new QueryDescription().WithAll<Transform, Velocity>().WithNone<PlayerComponent>(), (Entity e, ref Transform t, ref Velocity v) =>
            {
                var who = (e.Id, e.Version);
                if (!first.TryAdd(who, (second, t.Position)) && Vector3.DistanceSquared(first[who].At, t.Position) > 1e-6f) moved.Add(who);
                string name = ecs.Has<NameComponent>(e) ? ecs.Get<NameComponent>(e).Name : ecs.Has<IdentityComponent>(e) ? ecs.Get<IdentityComponent>(e).Name : "";
                var f = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                float yaw = MathF.Atan2(f.X, f.Z);
                rows.Add((second, who, $"\t{name}\t{F(t.Position.X, 3)}\t{F(t.Position.Y, 3)}\t{F(t.Position.Z, 3)}\t{F(yaw, 4)}\t{F(v.Linear.Length(), 3)}\t{Wheels(wheels(e.Id))}"));
            });
        }
        // The world hands out ids in the order it makes things, so among the movers first seen together the
        // id's order is their spawn order, and anything made ahead of them all moves every id alike.
        var ordinal = moved.OrderBy(w => first[w].Second).ThenBy(w => w.Item1).ThenBy(w => w.Item2)
            .Select((w, i) => (Who: w, Ordinal: i + 1)).ToDictionary(p => p.Who, p => p.Ordinal);
        var sb = new StringBuilder(MoverHeader).Append('\n');
        foreach (var r in rows.Where(r => moved.Contains(r.Who)).OrderBy(r => r.Second).ThenBy(r => ordinal[r.Who]))
            sb.Append(r.Second).Append('\t').Append(ordinal[r.Who]).Append(r.Line).Append('\n');
        return sb.ToString();
    }
}
