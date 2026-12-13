using System.Numerics;

namespace OpenFPS.Geometry;

/// <summary>
/// Which room's flood holds a point (docs/GEOMETRY.md 2.7, 12.6): every flooded room's air and the wall cells round
/// it, as runs of cells along x, sorted so a point is a binary search. Where no flood holds a point it is in no
/// flooded room, whatever their boxes say; a room that did not flood (its middle in a solid) is not here.
/// </summary>
public sealed class RoomCells
{
    public static readonly RoomCells Empty = new(Array.Empty<Span>(), new HashSet<int>(), new Dictionary<int, RoomFlood.Lining>(), Vector3.Zero,
                                                 new List<FloodOpenings.Frame>(), new Dictionary<int, (Vector3, Vector3, float)>());

    /// <summary>Cells x0 to x1 of row (y, z), the room's id, and whether they are its walls' cells next to its air (an
    /// opening's too) rather than its air.</summary>
    private readonly record struct Span(long Row, int X0, int X1, int Room, bool Wall = false);

    private readonly Span[] _spans;
    private readonly HashSet<int> _flooded;
    private readonly Dictionary<int, RoomFlood.Lining> _linings;

    public Vector3 Origin { get; }
    /// <summary>The rooms that flooded: their floods, not their boxes, say where they are.</summary>
    public IReadOnlySet<int> Flooded => _flooded;
    public int SpanCount => _spans.Length;

    private RoomCells(Span[] spans, HashSet<int> flooded, Dictionary<int, RoomFlood.Lining> linings, Vector3 origin,
                      List<FloodOpenings.Frame> openings, Dictionary<int, (Vector3 Min, Vector3 Max, float Volume)> air)
    { _spans = spans; _flooded = flooded; _linings = linings; Origin = origin; Openings = openings; _air = air; }

    private readonly Dictionary<int, (Vector3 Min, Vector3 Max, float Volume)> _air;

    /// <summary>The height of a flooded room's floor: the top of the lowest of its cells in most of its columns (a
    /// stair down through it, or a step, is the fewer), or null for a room that did not flood.</summary>
    public float? FloorOf(int room)
    {
        var lowest = new Dictionary<(int, int), int>();
        foreach (var s in _spans)
        {
            if (s.Room != room) continue;
            int y = (int)(uint)(s.Row & 0xFFFFFFFF), z = (int)(s.Row >> 32);
            for (int x = s.X0; x <= s.X1; x++)
                if (!lowest.TryGetValue((x, z), out int y0) || y < y0) lowest[(x, z)] = y;
        }
        if (lowest.Count == 0) return null;
        int floor = lowest.Values.GroupBy(y => y).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
        return RoomFlood.CentreOf(0, floor, 0, Origin).Y + RoomFlood.Cell * 0.5f;
    }

    /// <summary>A flooded room's air: the bounds of its cells' middles, and its volume (its cells), m³.</summary>
    public bool TryAir(int room, out Vector3 min, out Vector3 max, out float volume)
    {
        if (_air.TryGetValue(room, out var a)) { (min, max, volume) = a; return true; }
        min = max = default; volume = 0f;
        return false;
    }

    /// <summary>The openings as the floods met them, and where a flood met the open sky (<see cref="FloodOpenings"/>).</summary>
    public IReadOnlyList<FloodOpenings.Frame> Openings { get; }

    /// <summary>What lines a flooded room's air, where the flood measured it.</summary>
    public bool TryLining(int room, out RoomFlood.Lining lining) => _linings.TryGetValue(room, out lining!);

    private static long RowOf(int y, int z) => ((long)z << 32) | (uint)y;

    /// <summary>The floods of <paramref name="rooms"/> (RoomFlood.Flood), all from one origin, and the openings they
    /// met framed (<paramref name="barriers"/>, the ones they were flooded with).</summary>
    public static RoomCells From(IReadOnlyDictionary<int, RoomFlood.Room> rooms, IReadOnlyList<RoomFlood.Barrier>? barriers = null)
    {
        // Each list made its size at once: grown by doubling, a city's were hundreds of megabytes a flood. The lists'
        // rooms are the worker's scratch, kept from one flood to the next; only the spans handed out are new.
        Vector3 floodOrigin = rooms.Count > 0 ? rooms.Values.First().Origin : Vector3.Zero;
        var scratch = ScratchPool.Rent(floodOrigin);
        try
        {
            int airCount = 0, edgeCount = 0;
            foreach (var room in rooms.Values) { airCount += room.AirRuns.Count; edgeCount += room.EdgeRuns.Count; }
            var spans = scratch.Air;
            spans.Clear();
            if (spans.Capacity < airCount) spans.Capacity = airCount;
            var flooded = new HashSet<int>();
            var linings = new Dictionary<int, RoomFlood.Lining>();
            Vector3 origin = Vector3.Zero;
            var edges = scratch.Edges;
            edges.Clear();
            if (edges.Capacity < edgeCount) edges.Capacity = edgeCount;
            var air = new Dictionary<int, (Vector3, Vector3, float)>();
            foreach (var (id, room) in rooms)
            {
                if (room.Unseeded || room.AirCount == 0) continue;
                flooded.Add(id);
                var lo = new Vector3(float.MaxValue); var hi = new Vector3(float.MinValue);
                foreach (var r in room.AirRuns)
                {
                    lo = Vector3.Min(lo, RoomFlood.CentreOf(r.X, r.Y, r.Z, room.Origin));
                    hi = Vector3.Max(hi, RoomFlood.CentreOf(r.X + r.Length - 1, r.Y, r.Z, room.Origin));
                }
                air[id] = (lo, hi, room.Volume);
                if (room.Lining != null) linings[id] = room.Lining;
                origin = room.Origin;
                foreach (var r in room.AirRuns) spans.Add(new Span(RowOf(r.Y, r.Z), r.X, r.X + r.Length - 1, id));
                foreach (var r in room.EdgeRuns) edges.Add(new Span(RowOf(r.Y, r.Z), r.X, r.X + r.Length - 1, id, true));
            }
            // Rooms flooded apart can both hold a wall's or an opening's cells between them: the air's first, then the
            // lower id, so whoever floods with whatever else, a cell is one room's.
            var seedOf = new Dictionary<int, Vector3>();
            foreach (var (id, room) in rooms) seedOf[id] = room.Seed;
            Disjoint(spans, edges, seedOf, origin, scratch.Result, scratch.Cuts, scratch.Over);
            // A room's air side by side in a row is one span, and so are its wall cells: merged in place.
            var all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(scratch.Result);
            int kept = 0;
            foreach (var s in all)
            {
                if (kept > 0 && all[kept - 1] is var last && last.Row == s.Row && last.Room == s.Room && last.Wall == s.Wall && last.X1 + 1 == s.X0)
                    all[kept - 1] = last with { X1 = s.X1 };
                else all[kept++] = s;
            }
            return new RoomCells(all[..kept].ToArray(), flooded, linings, origin, FloodOpenings.From(rooms, barriers ?? Array.Empty<RoomFlood.Barrier>()), air);
        }
        finally { ScratchPool.Return(scratch); }
    }

    /// <summary>The air spans as they are (no two rooms' air is the same cell), and the wall spans cut to what the air
    /// does not hold, a cell two rooms' walls both hold going to the room whose seed is nearer (then the lower id), as
    /// a flood of the two together would give it to the first to reach it. Sorted by row and x.</summary>
    private static void Disjoint(List<Span> air, List<Span> edges, IReadOnlyDictionary<int, Vector3> seedOf, Vector3 origin,
                                 List<Span> result, List<int> cuts, List<int> over)
    {
        static int Order(Span a, Span b) => a.Row != b.Row ? a.Row.CompareTo(b.Row) : a.X0 != b.X0 ? a.X0.CompareTo(b.X0) : a.Room.CompareTo(b.Room);
        air.Sort(Order);
        edges.Sort(Order);
        result.Clear();
        if (result.Capacity < air.Count + edges.Count) result.Capacity = air.Count + edges.Count;
        result.AddRange(air);
        // One row at a time, both lists sorted: the row cut at every span's ends, each piece held by the spans over it.
        // A piece lies between two cuts, so a span over its first cell is over all of it.
        int ai = 0;
        for (int e0 = 0, e1; e0 < edges.Count; e0 = e1)
        {
            long r = edges[e0].Row;
            for (e1 = e0 + 1; e1 < edges.Count && edges[e1].Row == r; e1++) { }
            while (ai < air.Count && air[ai].Row < r) ai++;
            int a0 = ai, a1 = ai;
            while (a1 < air.Count && air[a1].Row == r) a1++;
            int y = (int)(uint)(r & 0xFFFFFFFF), z = (int)(r >> 32);
            cuts.Clear();
            for (int i = e0; i < e1; i++) { cuts.Add(edges[i].X0); cuts.Add(edges[i].X1 + 1); }
            for (int i = a0; i < a1; i++) { cuts.Add(air[i].X0); cuts.Add(air[i].X1 + 1); }
            cuts.Sort();
            for (int b = 0; b + 1 < cuts.Count; b++)
            {
                int x0 = cuts[b], next = cuts[b + 1];
                if (next == x0) continue;
                int x1 = next - 1;
                if (Holds(air, a0, a1, x0)) continue;
                over.Clear();
                for (int i = e0; i < e1 && edges[i].X0 <= x0; i++)
                    if (edges[i].X1 >= x1 && !over.Contains(edges[i].Room)) over.Add(edges[i].Room);
                if (over.Count == 0) continue;
                if (over.Count == 1) { result.Add(new Span(r, x0, x1, over[0], true)); continue; }
                over.Sort();
                for (int x = x0; x <= x1; x++)
                {
                    var c = RoomFlood.CentreOf(x, y, z, origin);
                    int best = over[0];
                    float bd = Vector3.DistanceSquared(c, seedOf.GetValueOrDefault(best));
                    for (int k = 1; k < over.Count; k++)
                    {
                        float d = Vector3.DistanceSquared(c, seedOf.GetValueOrDefault(over[k]));
                        if (d < bd) { bd = d; best = over[k]; }
                    }
                    result.Add(new Span(r, x, x, best, true));
                }
            }
        }
        result.Sort(Order);
    }

    /// <summary>Whether one of the sorted spans from..to of a row holds cell x.</summary>
    private static bool Holds(List<Span> spans, int from, int to, int x)
    {
        for (int i = from; i < to && spans[i].X0 <= x; i++)
            if (spans[i].X1 >= x) return true;
        return false;
    }

    /// <summary>The lists a flood's cells are built through, kept for the next flood: the air's and walls' spans, the
    /// cut and result rows. Only the spans handed out are new; the scratch is one caller's at a time.</summary>
    private sealed class Scratch
    {
        public Vector3 Origin;
        public readonly List<Span> Air = new(), Edges = new(), Result = new();
        public readonly List<int> Cuts = new(), Over = new();
        public void Clear() { Air.Clear(); Edges.Clear(); Result.Clear(); Cuts.Clear(); Over.Clear(); }
        public long Bytes => 24L * (Air.Capacity + Edges.Capacity + Result.Capacity) + 4L * (Cuts.Capacity + Over.Capacity);
    }

    /// <summary>The cells' kept scratch, one per caller between floods, dropped when the origin (another map's grid)
    /// changes: a city's spans are worth keeping for its own next flood, not for every map a server holds.</summary>
    private static class ScratchPool
    {
        private const int MaxIdle = 6;
        private const long KeepBytes = 1024L << 20;
        private static readonly object Lock = new();
        private static readonly Stack<Scratch> Idle = new();
        private static long _bytes;
        private static Vector3 _origin;
        private static bool _originSet;

        public static Scratch Rent(Vector3 origin)
        {
            lock (Lock)
            {
                if (!_originSet || origin != _origin) { Idle.Clear(); _bytes = 0; _origin = origin; _originSet = true; }
                if (Idle.Count > 0) { var s = Idle.Pop(); _bytes -= s.Bytes; s.Clear(); return s; }
            }
            return new Scratch { Origin = origin };
        }

        public static void Return(Scratch scratch)
        {
            lock (Lock)
            {
                if (!_originSet || scratch.Origin != _origin) return;
                long bytes = scratch.Bytes;
                if (Idle.Count >= MaxIdle || _bytes + bytes > KeepBytes) return;
                Idle.Push(scratch);
                _bytes += bytes;
            }
        }
    }

    /// <summary>Every span: its room, its row's y and z, and its first and last x, in cells from the origin.</summary>
    public void ForEachSpan(Action<int, int, int, int, int> each)
    {
        foreach (var s in _spans) each(s.Room, (int)(uint)(s.Row & 0xFFFFFFFF), (int)(s.Row >> 32), s.X0, s.X1);
    }

    /// <summary>The flooded room whose cells hold <paramref name="p"/> (its air or its walls' cells next to it), or false.</summary>
    public bool TryRoomAt(Vector3 p, out int room) => TryAt(p, wallsToo: true, out room);

    /// <summary>The flooded room whose air holds <paramref name="p"/>, or false: not a cell of its walls (a wall's cell
    /// is solid only for most of it: a wall at an angle to the grid holds cells whose middles are just outside it).</summary>
    public bool TryAirAt(Vector3 p, out int room) => TryAt(p, wallsToo: false, out room);

    private bool TryAt(Vector3 p, bool wallsToo, out int room)
    {
        room = 0;
        if (_spans.Length == 0) return false;
        var (x, y, z) = RoomFlood.CellOf(p, Origin);
        long row = RowOf(y, z);
        // The last span starting at or before x in this row.
        int lo = 0, hi = _spans.Length - 1, at = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            ref readonly var s = ref _spans[mid];
            if (s.Row < row || (s.Row == row && s.X0 <= x)) { at = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        if (at < 0) return false;
        ref readonly var hit = ref _spans[at];
        if (hit.Row != row || x > hit.X1 || (hit.Wall && !wallsToo)) return false;
        room = hit.Room;
        return true;
    }
}
