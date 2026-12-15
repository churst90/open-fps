using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Models;
using OpenFPS.Server.Core;
using OpenFPS.Sound;
using Serilog;

namespace OpenFPS.Server.Systems;

/// <summary>
/// A walker's mind at work: the day it already walked, and the drives that interrupt it. A threat sends
/// the timid running along their own line; a doorway they can reach is somewhere to hide; once clear they
/// call for help on a walker's own phone line. Everything by the mind's traits and what it perceived.
/// </summary>
public sealed partial class VehicleSystem
{
    /// <summary>The server's minds, shared with the ears and with Alex.</summary>
    public PeopleMinds Minds { get; set; } = new();

    /// <summary>Makes a call for help: its recorded phone line and its record for a later dispatch.</summary>
    public Action<string, int, string, Vector3, string, double>? HelpCall { get; set; }

    private void EnsureWalkerMinds(string mapId, World world)
    {
        foreach (var v in _vehicles)
        {
            if (v.MapId != mapId || !v.IsWalker || v.Gone || !world.IsAlive(v.Entity)) continue;
            if (!world.Has<Pedestrian>(v.Entity)) continue;
            string voice = world.Get<Pedestrian>(v.Entity).Voice;
            if (string.IsNullOrEmpty(voice)) continue;
            if (v.Mind != null && v.MindEntity == v.Entity.Id && v.Voice == voice) continue;
            v.Voice = voice;
            v.MindEntity = v.Entity.Id;
            v.Mind = Minds.For(mapId, v.Entity.Id, voice);
            v.HasPhone = Speech.LinesOf(voice, "phone_answer").Count > 0;
            v.MindDrive = Drive.GoAboutTheDay;
            v.MindRoute.Clear();
            v.MindLeg = 0;
            v.MindArrived = false;
            v.MindRejoining = false;
            v.MindShelter = null;
            v.ShelterSeen = null;
            v.ShelterAskedUntil = double.NegativeInfinity;
            v.MindFleeTarget = null;
            v.MindCalled = false;
        }
    }

    /// <summary>
    /// One walker's mind this tick. False leaves the walker to its day, exactly as before; true means the
    /// body has been moved here (or is standing under a drive) and the shuttle must not move it.
    /// </summary>
    private bool WalkerMindStep(string mapId, World world, DemoVehicle v, float dt, double? nowOverride)
    {
        var mind = v.Mind;
        if (mind == null) return false;
        v.MindNow = nowOverride ?? v.MindNow + dt;
        double now = v.MindNow;
        ref var t = ref world.Get<Transform>(v.Entity);
        ref var vel = ref world.Get<Velocity>(v.Entity);
        var at = t.Position;

        bool canFlee = mind.LastThreatWhere is { } threat && Vector3.Distance(at, threat) > 3f;
        Haunt? shelter = v.MindShelter;
        if (shelter == null && (mind.Fear > 0.2f || v.MindDrive == Drive.Hide))
        {
            // Asked again every ShelterAskSeconds of the walker's own time, not every tick: under gunfire
            // dozens of walkers searched every door each tick, most of the tick (open-fps-8f's measurement).
            if (now >= v.ShelterAskedUntil)
            {
                v.ShelterSeen = FindShelter(world, at);
                v.ShelterAskedUntil = now + ShelterAskSeconds;
            }
            shelter = v.ShelterSeen;
        }
        var drive = mind.Tick(now, new MindSituation(canFlee, shelter != null, v.HasPhone, at));

        if (drive != v.MindDrive)
        {
            v.MindDrive = drive;
            v.MindRoute.Clear();
            v.MindLeg = 0;
            v.MindArrived = false;
            v.MindFleeTarget = null;
            v.MindCalled = false;
            v.MindRejoining = false;
            v.MindShelter = drive == Drive.Hide ? shelter ?? FindShelter(world, at) : null;
            if (drive == Drive.CallForHelp) v.MindCallAt = now + 2;
        }

        if (drive == Drive.GoAboutTheDay)
        {
            // Back to the walk it was on: step onto the line from wherever the drive left it.
            if (v.MindRejoining) return Rejoin(v, world, dt);
            if (Vector3.Distance(at, NearestOnLine(v, at)) > 1.5f && v.Line == null)
            {
                v.MindRejoining = true;
                v.MindRoute = new List<Vector3> { at, NearestOnLine(v, at) };
                v.MindLeg = 1;
                return Rejoin(v, world, dt);
            }
            return false;
        }

        v.MindRejoining = false;
        if (v.Line != null)
        {
            // A walker on a track keeps its own line's driving; a mind drive is for the streets below.
            return false;
        }

        switch (drive)
        {
            case Drive.Flee:
                if (v.MindArrived) { Stand(v, ref vel); return true; }
                if (v.MindFleeTarget is null)
                {
                    if (mind.LastThreatWhere is not { } from) { Stand(v, ref vel); return true; }
                    // Along the walk it already knows, away from the sound: the pavements, kerbs and
                    // crossings are the ones the day uses, not through whatever stands beside them.
                    var seg = v.To - v.From; seg.Y = 0f;
                    float length = seg.Length();
                    Vector3 target;
                    if (length > 0.5f)
                    {
                        seg /= length;
                        float ahead = Vector3.Dot(from - at, seg);
                        float sign = ahead >= 0f ? -1f : 1f;
                        float along = Vector3.Dot(at + seg * (sign * 25f) - v.From, seg);
                        along = Math.Clamp(along, 0f, length);
                        target = v.From + seg * along;
                        if (Vector3.Distance(new Vector3(target.X, 0f, target.Z), new Vector3(at.X, 0f, at.Z)) < 2f)
                            target = Vector3.Distance(v.From, at) >= Vector3.Distance(v.To, at) ? v.From : v.To;
                    }
                    else
                    {
                        var away = at - from; away.Y = 0f;
                        if (away.LengthSquared() < 1e-4f) away = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                        target = at + Vector3.Normalize(away) * 25f;
                    }
                    target.Y = at.Y;
                    v.MindFleeTarget = target;
                    v.MindRoute = new List<Vector3> { at, target };
                    v.MindLeg = 1;
                }
                if (Move(v, world, mind.MoveSpeed, dt))
                {
                    v.MindArrived = true;
                    v.MindFleeTarget = null;
                }
                return true;

            case Drive.Hide:
                v.MindShelter ??= FindShelter(world, at);
                if (v.MindShelter is not { } hide) { Stand(v, ref vel); return true; }
                if (v.MindArrived) { Stand(v, ref vel); return true; }
                if (v.MindRoute.Count == 0)
                {
                    v.MindRoute = new List<Vector3> { at, hide.Stand };
                    v.MindLeg = 1;
                }
                if (Move(v, world, mind.MoveSpeed, dt)) v.MindArrived = true;
                return true;

            case Drive.CallForHelp:
                Stand(v, ref vel);
                if (!v.MindCalled && now >= v.MindCallAt)
                {
                    v.MindCalled = true;
                    HelpCall?.Invoke(mapId, v.Entity.Id, v.Voice, at, ReportOf(mind), now);
                    mind.MarkCalled(now);
                    Log.Information("Map {Map}: {Name} calls for help.", mapId, v.DisplayName);
                }
                return true;
        }
        return true;
    }

    private static void Stand(DemoVehicle v, ref Velocity vel)
    {
        v.Speed = 0f;
        vel.Linear = Vector3.Zero;
    }

    /// <summary>One tick along a mind's short route. True once it is at the end.</summary>
    private static bool Move(DemoVehicle v, World world, float speed, float dt)
    {
        ref var t = ref world.Get<Transform>(v.Entity);
        ref var vel = ref world.Get<Velocity>(v.Entity);
        float left = speed * dt;
        while (v.MindLeg < v.MindRoute.Count)
        {
            var target = v.MindRoute[v.MindLeg];
            var to = target - t.Position; to.Y = 0f;
            float dist = to.Length();
            if (dist < 0.05f) { t.Position = target; v.MindLeg++; continue; }
            var dir = to / dist;
            float step = MathF.Min(dist, left);
            float frac = step / dist;
            t.Position = new Vector3(t.Position.X + dir.X * step, t.Position.Y + (target.Y - t.Position.Y) * frac,
                                     t.Position.Z + dir.Z * step);
            t.Rotation = Quaternion.CreateFromYawPitchRoll(MathF.Atan2(dir.X, dir.Z), 0f, 0f);
            t.IsDirty = true;
            vel.Linear = dir * speed;
            left -= step;
            if (left <= 1e-4f) return false;
        }
        vel.Linear = Vector3.Zero;
        return true;
    }

    /// <summary>Walks from wherever a drive left it back onto its line, then gives it back to the day.</summary>
    private bool Rejoin(DemoVehicle v, World world, float dt)
    {
        if (v.MindRoute.Count == 0)
        {
            v.MindRejoining = false;
            v.Current = State.Driving;
            v.Progress = Vector3.Distance(v.From, NearestOnLine(v, world.Get<Transform>(v.Entity).Position));
            v.Speed = 0f;
            return false;
        }
        if (!Move(v, world, Mind.WalkMetresPerSecond, dt)) return true;
        var p = world.Get<Transform>(v.Entity).Position;
        float total = Vector3.Distance(v.From, v.To);
        float along = Vector3.Distance(v.From, new Vector3(p.X, v.From.Y, p.Z));
        v.Progress = Math.Clamp(along, 0f, total);
        v.Current = State.Driving;
        v.MindRoute.Clear();
        v.MindLeg = 0;
        v.MindRejoining = false;
        v.Speed = 0f;
        world.Get<Velocity>(v.Entity).Linear = Vector3.Zero;
        return true;
    }

    /// <summary>The point on the walker's own line nearest where it stands now.</summary>
    private static Vector3 NearestOnLine(DemoVehicle v, Vector3 at)
    {
        var ab = v.To - v.From; ab.Y = 0f;
        float len2 = ab.LengthSquared();
        if (len2 < 1e-4f) return v.From;
        var ap = new Vector3(at.X - v.From.X, 0f, at.Z - v.From.Z);
        float u = Math.Clamp(Vector3.Dot(ap, ab) / len2, 0f, 1f);
        var p = v.From + ab * u;
        return new Vector3(p.X, at.Y, p.Z);
    }

    /// <summary>How often a frightened walker looks again for a way in, seconds of its own time: long enough that
    /// a crowd under fire costs little, short enough that a door opened since is soon found.</summary>
    public const double ShelterAskSeconds = 2.0;

    private readonly List<DoorBody> _shelterDoors = new();

    /// <summary>
    /// The nearest place a walker can get in out of what frightened them: a door it can reach that is
    /// open, or whose doorway it can stand in. Null if none is within reach.
    /// </summary>
    private Haunt? FindShelter(World world, Vector3 at)
    {
        var view = ServerPeopleView.Of(world, null);
        var doors = _shelterDoors;
        doors.Clear();
        view.Doors(doors);
        DoorBody best = default;
        float bestDistance = 30f;
        bool found = false;
        foreach (var d in doors)
        {
            if (d.Dead) continue;
            if (MathF.Abs(d.Doorway.Centre.Y - at.Y) > 2f) continue;      // an upstairs door is not reachable
            if (!view.OpenEnough(d.Id) && !view.InDoorway(d.Id, d.Doorway.Centre)) continue;
            float distance = Vector3.Distance(at, d.Doorway.Centre);
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            best = d;
            found = true;
        }
        if (!found) return null;
        var stand = best.Doorway.Centre;
        stand.Y = view.Ground(stand with { Y = 0.3f });
        return new Haunt
        {
            Name = "a doorway",
            Kind = HauntKind.Doorway,
            Stand = stand,
            Door = best.Id,
        };
    }

    /// <summary>What a call would be about: the last thing the person perceived.</summary>
    private static string ReportOf(Mind mind)
    {
        for (int i = mind.Memory.Count - 1; i >= 0; i--)
            if (mind.Memory[i].Event.Kind == WitnessKind.PersonFell) return "somebody fell";
        return "a loud sound";
    }
}

public sealed partial class VehicleSystem
{
    /// <summary>Tests: each walker's mind and where its drive has it.</summary>
    internal IEnumerable<(int Id, string Voice, Vector3 At, float Speed, Drive Drive, float Fatigue)> WalkerMindsForTest(
        string mapId, World world)
    {
        foreach (var v in _vehicles)
        {
            if (v.MapId != mapId || !v.IsWalker || v.Gone || v.Mind == null || !world.IsAlive(v.Entity)) continue;
            var t = world.Get<Transform>(v.Entity);
            var vel = world.Get<Velocity>(v.Entity);
            yield return (v.Entity.Id, v.Voice, t.Position, new Vector2(vel.Linear.X, vel.Linear.Z).Length(),
                          v.Mind.Drive, v.Mind.Fatigue);
        }
    }
}
