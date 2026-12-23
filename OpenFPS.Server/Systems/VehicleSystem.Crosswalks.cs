using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Server.Core;
using Serilog;

namespace OpenFPS.Server.Systems;

/// <summary>
/// Somebody on foot crossing a road (CrossingRules): the map's crossings, found at load from its walkers and
/// roads, who is on each and waiting at its kerbs this tick, and the walkers and drivers deciding by the rules.
/// </summary>
public sealed partial class VehicleSystem
{
    /// <summary>One crossing: a road, and the kerb-to-kerb line across it that walkers take.</summary>
    private sealed class Crosswalk
    {
        public required string MapId;
        public required RoadData Road;
        /// <summary>The two kerbs, on the walkers' line.</summary>
        public required Vector3 A, B;
        /// <summary>Half the width of the strip walkers use, along the road, metres.</summary>
        public float HalfBand = 0.5f;
        /// <summary>Route vehicles whose line crosses this one, and where, in their line's metres.</summary>
        public readonly List<(DemoVehicle V, float At)> Traffic = new();

        // This tick.
        public int OnIt;
        public float LongestWait;

        public float Length => Vector3.Distance(CrossingRules.Flat(A), CrossingRules.Flat(B));
    }

    private readonly List<Crosswalk> _crosswalks = new();

    /// <summary>Finds every crossing on a map from its walkers and roads, and tells both sides.</summary>
    private void BuildCrosswalks(MapManager maps, string mapId)
    {
        if (!maps.TryGetRoads(mapId, out var net) || net.Roads.Count == 0) return;
        int before = _crosswalks.Count;
        foreach (var w in _vehicles)
        {
            if (w.MapId != mapId || !w.IsWalker || w.Line != null) continue;
            var found = new List<(Crosswalk, float, float)>();
            foreach (var road in net.Roads)
                foreach (var (from, to) in CrossingRules.InsideCarriageway(road, w.A, w.B))
                {
                    if (to - from > CrossingRules.LongestCrossingMetres) continue;
                    var dir = Vector3.Normalize(w.B - w.A);
                    Vector3 ka = w.A + dir * from, kb = w.A + dir * to;
                    var cw = FindOrAddCrosswalk(mapId, road, ka, kb);
                    found.Add((cw, from, to));
                }
            w.Crossings = found.OrderBy(c => c.Item2).ToArray();
        }
        var mine = _crosswalks.Skip(before).ToList();
        if (mine.Count == 0) return;

        // On the line each vehicle actually drives, every half metre: the route's points, scaled onto the
        // smoothed line, are out by metres at a corner, which is where every crossing is. A fixed track
        // through the streets crosses them too: the looping tunnel truck drove through people waiting.
        foreach (var v in _vehicles)
        {
            if (v.MapId != mapId || v.IsWalker || v.Line == null) continue;
            var pts = new List<Vector3>();
            for (float d = 0f; d < v.Line.Length; d += 0.5f)
            {
                v.Line.Sample(d, out var p, out _, out _);
                pts.Add(p);
            }
            var events = new List<(float, Crosswalk)>();
            foreach (var cw in mine)
            {
                // Out past the kerbs too: a car turning a corner cuts across the pavement's edge, and a
                // walker waiting stands at it.
                var across = Vector3.Normalize(CrossingRules.Flat(cw.B - cw.A));
                Vector3 ka = cw.A - across * CrossingRules.KerbOverrunMetres, kb = cw.B + across * CrossingRules.KerbOverrunMetres;
                float reach = cw.Length * 0.5f + CrossingRules.KerbOverrunMetres + 1f;
                var mid = (cw.A + cw.B) * 0.5f;
                for (int i = 0; i < pts.Count; i++)
                {
                    Vector3 p = pts[i], q = pts[(i + 1) % pts.Count];
                    if (MathF.Abs(p.X - mid.X) > reach || MathF.Abs(p.Z - mid.Z) > reach) continue;
                    if (!CrossingRules.Meet(p, q, ka, kb, out float t)) continue;
                    float at = (i + t) * 0.5f;
                    events.Add((at, cw));
                    cw.Traffic.Add((v, at));
                }
            }
            v.Crosswalks = events.OrderBy(e => e.Item1).ToArray();
        }
        Log.Information("Map {Map}: {Count} pedestrian crossing(s), taken by {Walkers} walker(s).",
                        mapId, mine.Count, _vehicles.Count(w => w.MapId == mapId && w.Crossings.Length > 0));
    }

    private Crosswalk FindOrAddCrosswalk(string mapId, RoadData road, Vector3 a, Vector3 b)
    {
        var mid = (a + b) * 0.5f;
        float along = RoadNetwork.Project(road.Centreline, mid).Along;
        foreach (var cw in _crosswalks)
        {
            if (cw.MapId != mapId || cw.Road != road) continue;
            float there = RoadNetwork.Project(road.Centreline, (cw.A + cw.B) * 0.5f).Along;
            if (MathF.Abs(there - along) > CrossingRules.SameCrossingMetres) continue;
            // Widen the strip to take this line too.
            cw.HalfBand = MathF.Max(cw.HalfBand, MathF.Abs(there - along) + 0.5f);
            return cw;
        }
        var made = new Crosswalk { MapId = mapId, Road = road, A = a, B = b };
        _crosswalks.Add(made);
        return made;
    }

    /// <summary>Who is on each crossing, and how long anyone has waited at its kerbs, this tick.</summary>
    private void IndexCrosswalks(string mapId)
    {
        foreach (var cw in _crosswalks)
            if (cw.MapId == mapId) { cw.OnIt = 0; cw.LongestWait = 0f; }
        foreach (var w in _vehicles)
        {
            if (w.MapId != mapId || w.Crossings.Length == 0) continue;
            if (w.ClearedFor != null) w.ClearedFor.OnIt++;
            if (w.WaitingFor != null) w.WaitingFor.LongestWait = MathF.Max(w.WaitingFor.LongestWait, w.KerbWait);
        }
    }

    /// <summary>
    /// A walker coming up to a crossing: the fastest it may walk to stand at the kerb, m/s, or MaxValue
    /// if it has the crossing (or none is ahead). Decides at the kerb whether to go.
    /// </summary>
    private float KerbHold(DemoVehicle w, float total, float dt)
    {
        bool outward = w.Pass % 2 == 0;
        // The next crossing not yet behind it, in this direction's metres.
        Crosswalk? cw = null;
        float from = 0f, to = 0f;
        foreach (var (c, f, t) in outward ? w.Crossings : Enumerable.Reverse(w.Crossings))
        {
            float cf = outward ? f : total - t, ct = outward ? t : total - f;
            if (ct <= w.Progress) continue;
            cw = c; from = cf; to = ct;
            break;
        }
        if (w.ClearedFor != null && w.ClearedFor != cw) w.ClearedFor = null;       // over it
        w.OnCarriageway = cw != null && w.Progress >= from && w.Progress <= to;
        if (cw == null || w.ClearedFor == cw) return float.MaxValue;

        float stand = from - CrossingRules.KerbStandBackMetres;
        // Already on it (it started there): carry on across.
        if (w.Progress > stand + 0.1f) { w.ClearedFor = cw; w.WaitingFor = null; return float.MaxValue; }
        float left = MathF.Max(0f, stand - w.Progress);
        if (left < 0.1f && w.Speed < 0.2f)
        {
            if (w.WaitingFor != cw) { w.WaitingFor = cw; w.KerbWait = 0f; }
            w.KerbWait += dt;
            float pace = w.SpeedsMetresPerSecond[w.Pass % w.SpeedsMetresPerSecond.Length];
            if (GapToCross(w, cw, (to - from) / MathF.Max(0.3f, pace)))
            {
                w.ClearedFor = cw;
                w.WaitingFor = null;
                w.KerbWait = 0f;
                return float.MaxValue;
            }
        }
        return CrossingRules.KerbApproach(w.Brake, left);
    }

    /// <summary>Whether nothing will reach the crossing before somebody taking this long has crossed it.</summary>
    private bool GapToCross(DemoVehicle w, Crosswalk cw, float walkSeconds)
    {
        if (!_streetLife.TryGetValue(w.MapId, out var life)) return true;
        float need = CrossingRules.WalkerNeeds(life, walkSeconds, w.KerbWait);
        foreach (var (v, at) in cw.Traffic)
        {
            if (!InLane(v) || v.Line == null) continue;
            float ahead = CrossingRules.Ahead(at, v.Lap, v.Line.Length);
            // Its body over the crossing, or about to be.
            float reach = CrossingRules.ReachFront(v.FrontMetres, cw.HalfBand);
            if (ahead < -reach) continue;                               // gone past
            if (ahead <= reach) return false;                           // on it
            // Stopping for us; but one that has stood there a while gets its turn, and nobody new steps out.
            if (v.StoppingFor == cw) { if (CrossingRules.TurnTaken(life, v.CrosswalkWait)) return false; continue; }
            if (CrossingRules.ArrivesWithin(ahead, reach, v.Speed, need)) return false;
        }
        return true;
    }

    /// <summary>
    /// How far a route vehicle may still go before it must be standing short of a crossing somebody is
    /// on, metres, or MaxValue; and how hard it may brake to stand there, m/s^2.
    ///
    /// The nearest of all of them: across the lap's seam the first in the list is not the nearest.
    /// A driver already stopping keeps stopping, braking harder up to an emergency stop if it runs past
    /// its mark, because the walkers stepped out on the strength of it (both traced 2026-10-02).
    /// </summary>
    private float CrosswalkHold(DemoVehicle v, float dt, out float decel)
    {
        var was = v.StoppingFor;
        v.StoppingFor = null;
        decel = v.Brake;
        if (v.Crosswalks.Length == 0 || !_streetLife.TryGetValue(v.MapId, out var life)) return float.MaxValue;
        var line = v.Line!;
        float stopping = v.Speed * v.Speed / (2f * MathF.Max(0.1f, v.Brake));
        float look = stopping + 30f;
        // Somebody waiting at a kerb is let across only before the junction: a driver stopping inside one
        // for the far kerb locked the whole junction (traced 2026-09-28).
        float laneLeft = -1f;
        if (v.Route != null)
        {
            var (leg, along) = WhereOnLane(v);
            if (along >= 0f) laneLeft = v.Route.Legs[leg].Segment.LengthMetres - along + 2f;
        }
        Crosswalk? stopFor = null;
        float nearest = float.MaxValue;
        foreach (var (at, cw) in v.Crosswalks)
        {
            float ahead = CrossingRules.Ahead(at, v.Lap, line.Length);
            if (ahead < 0f || ahead > look) continue;
            bool somebody = cw.OnIt > 0 || CrossingRules.LetsAcross(life, ahead, laneLeft, v.CrosswalkWait, cw.LongestWait);
            if (!somebody) continue;
            float stand = CrossingRules.StandFront(ahead, cw.HalfBand, v.FrontMetres);
            float brake = v.Brake;
            if (cw == was)
                brake = CrossingRules.StoppingBrake(stand, v.Speed, v.Brake, StreetEvents.HardestBrake(v.Grip, v.Gravity));
            else
            {
                if (stand < -0.5f) continue;                             // its nose is already over
                // Too close to stop at its ordinary braking: through it goes (the walker checked for this).
                if (stand < stopping - 0.5f) continue;
            }
            if (stand < nearest) { nearest = stand; stopFor = cw; decel = brake; }
        }
        if (stopFor == null)
        {
            v.CrosswalkWait = 0f;
            decel = v.Brake;
            return float.MaxValue;
        }
        v.StoppingFor = stopFor;
        v.CrosswalkWait = was != null ? v.CrosswalkWait + (v.Speed < 0.3f ? dt : 0f) : 0f;
        return MathF.Max(0f, nearest);
    }

    /// <summary>Where a vehicle waiting at a junction line must stand instead, to keep off a crossing
    /// that lies before the line; MaxValue if none does.</summary>
    private float ShortOfCrosswalk(DemoVehicle v, float toLine)
    {
        float best = float.MaxValue;
        if (v.Line == null) return best;
        foreach (var (at, cw) in v.Crosswalks)
        {
            float ahead = CrossingRules.Ahead(at, v.Lap, v.Line.Length);
            if (ahead < toLine - 8f || ahead > toLine + 2f) continue;
            float stand = CrossingRules.StandFront(ahead, cw.HalfBand, v.FrontMetres);
            if (stand >= 0f) best = MathF.Min(best, stand);
        }
        return best;
    }

    /// <summary>Tests: every walker, where it is, and the crossing it is on or waiting at.</summary>
    internal IEnumerable<(string Name, Vector3 Position, bool Crossing, bool OnCarriageway, bool Waiting, float Waited, int Crossings)> WalkersForTest(string mapId, Arch.Core.World world)
    {
        foreach (var w in _vehicles)
        {
            if (w.MapId != mapId || !w.IsWalker || !world.IsAlive(w.Entity)) continue;
            var t = world.Get<OpenFPS.Common.Components.Transform>(w.Entity);
            yield return (w.DisplayName, t.Position, w.ClearedFor != null, w.OnCarriageway, w.WaitingFor != null, w.KerbWait, w.Crossings.Length);
        }
    }

    /// <summary>Tests: what the traffic at the crossing nearest a point is doing.</summary>
    internal IEnumerable<string> CrosswalkStateForTest(string mapId, Vector3 near)
    {
        var cw = _crosswalks.Where(c => c.MapId == mapId).OrderBy(c => Vector3.Distance(CrossingRules.Flat((c.A + c.B) * 0.5f), CrossingRules.Flat(near))).FirstOrDefault();
        if (cw == null) yield break;
        yield return $"crossing of {cw.Road.Id} {cw.A} -> {cw.B}, half band {cw.HalfBand:F1}, on it {cw.OnIt}, longest wait {cw.LongestWait:F0} s";
        foreach (var (v, at) in cw.Traffic)
        {
            float ahead = at - v.Lap;
            if (ahead < -v.Line!.Length * 0.5f) ahead += v.Line.Length;
            if (MathF.Abs(ahead) > 60f) continue;
            yield return $"  {v.DisplayName}: ahead {ahead:F1} m, {v.Speed:F1} m/s, stopping for it {v.StoppingFor == cw} ({v.CrosswalkWait:F0} s), "
                       + $"holding at junction {v.Holding} ({v.WaitingAt} {v.WaitedSeconds:F0} s), dwell {v.DwellLeft:F1}, park {v.Park?.Phase}";
            if (v.WaitingAt != null && _atJunction.TryGetValue((mapId, v.WaitingAt), out var here))
                foreach (var (o, m) in here.Inside)
                    yield return $"    inside {v.WaitingAt}: {o.DisplayName} {o.Speed:F1} m/s, stopping for a crossing {o.StoppingFor != null} ({o.CrosswalkWait:F0} s), "
                               + $"on it {o.StoppingFor?.OnIt}, waited at kerb {o.StoppingFor?.LongestWait:F0}, holding {o.Holding}";
        }
    }

    /// <summary>Tests: every crossing's two kerbs and the half-width of its strip.</summary>
    internal IEnumerable<(Vector3 A, Vector3 B, float HalfBand)> CrosswalksForTest(string mapId)
        => _crosswalks.Where(c => c.MapId == mapId).Select(c => (c.A, c.B, c.HalfBand));
}
