using System.Numerics;

namespace OpenFPS.Geometry;

/// <summary>
/// Rooms measured from the walls (docs/GEOMETRY.md 2.7, 12.6): each room is a name and a seed point, and its shape is
/// a flood from the point through the space the solids leave, stopped by walls, floors, ceilings, shut door leaves,
/// openings (a portal with no leaf, where one room ends and the next begins with no wall between) and the open sky.
/// An L, a bay, a wing no room was named for, a room open to the next through an archway, all come out as the walls
/// and openings make them.
/// </summary>
/// <remarks>
/// Each room starts in a block of cells round its point (as far as the walls round it, StartBlock), and a block whose
/// air reaches its side grows that way, keeping what it has flooded, until all of its air lies inside it. Groups whose
/// rooms' air is the same air flood again as one, a cell to the room that reaches it first; a wall's cells two rooms
/// flooded apart both reach go to the room whose point is nearer (RoomCells). The result does not depend on how big a
/// block began. A cell is an array index in its group's dense block, not a key.
/// </remarks>
public static class RoomFlood
{
    /// <summary>The cell the flood moves in, metres: half the acoustic grid's half-metre voxel, so a 1.1 m hall
    /// between walls a quarter metre thick keeps four cells of air across.</summary>
    public const float Cell = 0.25f;

    /// <summary>How far past a room's box its rooms were grouped by when the box still said where it was (MapTiles,
    /// until the boxes go), metres.</summary>
    public const float DefaultMargin = 1.0f;

    /// <summary>How far round its point a room's block starts, metres; a room that reaches its side grows it.</summary>
    public const float StartReach = 8f;

    /// <summary>
    /// The most cells a group of rooms floods in as one block: 3 bytes a cell while it floods, so 190 MB at most. A
    /// group whose block would be bigger is not flooded and its rooms keep their boxes. The largest on the three maps
    /// is Albany's college, 52 million; Albany's 640 by 193 m footprint round 34414 Highway 99e is 88 million.
    /// </summary>
    public const long MaxBlockCells = 64_000_000;

    /// <summary>How far up nothing may be for air to be under the open sky, metres.</summary>
    public const float SkyReach = 500f;

    /// <summary>A room to flood: its id, its point, and the frame its faces are named in. <see cref="Size"/> is its
    /// box where it has one: only grouping for tiles reads it (<see cref="Groups"/>), never the flood.</summary>
    public readonly record struct Seed(int Id, Vector3 Centre, Vector3 Size, Quaternion Rotation);

    /// <summary>An opening the flood stops at (a portal with no leaf): its middle, its size (across, up, through),
    /// its frame, and whether it opens to the outdoors. Thinner than a cell, it is taken as thick as a flood needs, as
    /// a thin wall is.</summary>
    public readonly record struct Barrier(int Id, Vector3 Centre, Vector3 Size, Quaternion Rotation, bool Outdoors = false);

    /// <summary>
    /// The floods of groups of rooms kept from one flood to the next: a group whose seeds, openings and geometry
    /// (every piece of the world over its block, where it stands) are as they were, and into whose block no other
    /// room has come, is not flooded again. A flood keeps only the groups it used.
    /// </summary>
    public sealed class Cache
    {
        internal List<Kept> Groups = new();
        internal List<Kept> Used = new();
        public int Hits { get; internal set; }
        public int Misses { get; internal set; }

        /// <summary>Takes the groups another cache's last flood used, ahead of this one's: a flood of some of the rooms
        /// first (those round a listener), whose groups the flood of all of them keeps where they still hold.</summary>
        public void Take(Cache first) => Groups = first.Used.Concat(Groups).ToList();

        internal sealed class Kept
        {
            public required Seed[] Seeds;
            public required (int X, int Y, int Z) Lo, Hi, AirLo, AirHi;
            public required List<(int Seed, (int X, int Y, int Z) Lo, (int X, int Y, int Z) Hi)> Reaches;
            public required ulong Signature;
            public required Room[] Rooms;
        }
    }

    /// <summary>Cells along x from (X, Y, Z), in cells from the flood's origin.</summary>
    public readonly record struct Run(int X, int Y, int Z, int Length);

    /// <summary>One room's flood: its air, the wall cells round it, whether it meets the open sky, the rooms its air
    /// meets, the openings it stops at, and whether it could not start (its point in a solid, or under the sky).</summary>
    public sealed class Room
    {
        public required int Id { get; init; }
        public required Vector3 Origin { get; init; }
        /// <summary>Its seed's point: of two rooms flooded apart that both reach a wall's cell, the nearer has it.</summary>
        public Vector3 Seed { get; init; }
        /// <summary>The room's air: the cells the flood reached.</summary>
        public List<Run> AirRuns { get; } = new();
        /// <summary>The cells of its walls, floor and ceiling next to its air (each to the first room that reaches
        /// it): a point on a wall's face is then in the room.</summary>
        public List<Run> EdgeRuns { get; } = new();
        public int AirCount { get; internal set; }
        public int EdgeCount { get; internal set; }
        /// <summary>Its air meets air under the open sky: an open front, a doorway with nothing in it to the outdoors.</summary>
        public bool Open { get; internal set; }
        /// <summary>Where it met that air: the first few cells under the sky (to trace a way out).</summary>
        public List<Vector3> OpenAt { get; } = new();
        public bool Unseeded { get; internal set; }
        /// <summary>Its group's block was more than <see cref="MaxBlockCells"/>: not flooded, its box serves.</summary>
        public bool TooBig { get; internal set; }
        /// <summary>The rooms whose air its air meets with nothing between: an opening between them.</summary>
        public HashSet<int> Meets { get; } = new();
        /// <summary>The openings (<see cref="Barrier.Id"/>) its air stopped at.</summary>
        public HashSet<int> Openings { get; } = new();
        /// <summary>The cells of each opening its air meets (the opening's id, the cell): what the opening is framed
        /// from (<see cref="FloodOpenings"/>).</summary>
        public List<(int Opening, int X, int Y, int Z)> OpeningCells { get; } = new();
        /// <summary>The cells under the open sky its air meets, and which way from the air (0 +x, 1 -x, 2 +y, 3 -y,
        /// 4 +z, 5 -z): where it opens to the outdoors with no opening there.</summary>
        public List<(int Dir, int X, int Y, int Z)> SkyCells { get; } = new();
        public float Volume => AirCount * Cell * Cell * Cell;
        /// <summary>What lines its air, measured when the flood was asked to (<see cref="Flood"/>'s measure): null otherwise.</summary>
        public Lining? Lining { get; internal set; }
        public IEnumerable<Vector3> Cells => Centres(AirRuns);
        public IEnumerable<Vector3> Edge => Centres(EdgeRuns);

        private IEnumerable<Vector3> Centres(List<Run> runs)
        {
            foreach (var r in runs)
                for (int i = 0; i < r.Length; i++) yield return CentreOf(r.X + i, r.Y, r.Z, Origin);
        }
    }

    /// <summary>
    /// What lines a room's air (docs/GEOMETRY.md 2.7 item 4), per face of its seed's frame in RoomAcoustics' order
    /// (floor, ceiling, north +Z, south, east +X, west): from a ray out of each air cell that has a solid next to it, the
    /// surface it meets, its material, and its true area (a cell's face over the surface normal's L1 length, so a wall at
    /// 45 degrees to the grid is not counted as its staircase).
    /// </summary>
    public sealed class Lining
    {
        /// <summary>Area of each material on each face, m² (material "" where the ray met nothing it could name).</summary>
        public Dictionary<string, float>[] Surfaces { get; } = { new(), new(), new(), new(), new(), new() };
        /// <summary>Area of each face that is air under the open sky, m²: what reaches it leaves.</summary>
        public float[] Open { get; } = new float[6];
        /// <summary>Area of each face that is another room's air or an opening, m².</summary>
        public float[] Meets { get; } = new float[6];
        /// <summary>The air's volume, m³: its cells, and the air between the last cells and the surfaces the rays met.</summary>
        public float Volume { get; internal set; }
        /// <summary>The air's bounds in the world.</summary>
        public Vector3 Min { get; internal set; }
        public Vector3 Max { get; internal set; }

        public float Lined(int face) { float a = 0f; foreach (var v in Surfaces[face].Values) a += v; return a; }

        /// <summary>The face a direction from the air towards a surface is, in the room's own frame.</summary>
        public static int FaceOf(Vector3 local)
        {
            var a = Vector3.Abs(local);
            if (a.Y >= a.X && a.Y >= a.Z) return local.Y < 0f ? 0 : 1;
            if (a.Z >= a.X) return local.Z > 0f ? 2 : 3;
            return local.X > 0f ? 4 : 5;
        }
    }

    /// <summary>
    /// Runs <paramref name="work"/> on each item, taken one at a time in order (biggest first, so the biggest is never
    /// left to last behind a thread's chunk), on the calling thread and up to threads - 1 more of its own. Not the
    /// thread pool: a thread started here has its caller's priority (on Linux it is born with its parent's nice), so a
    /// client's lowered build floods lowered, and the pool stays free for the sample decodes. Parallel.ForEach ran the
    /// client's flood at full priority beside the mixer as the player was dropped in.
    /// </summary>
    private static void OnThreads<T>(List<T> items, int threads, ScratchPool pool, Vector3 origin, Action<T, Scratch> work)
    {
        int next = -1;
        Exception? failed = null;
        void Take()
        {
            var scratch = pool.Rent(origin);
            try { for (int i; Volatile.Read(ref failed) == null && (i = Interlocked.Increment(ref next)) < items.Count;) work(items[i], scratch); }
            catch (Exception e) { Interlocked.CompareExchange(ref failed, e, null); }
            finally { pool.Return(scratch); }
        }
        var helpers = new Thread[Math.Max(0, Math.Min(threads, items.Count) - 1)];
        for (int t = 0; t < helpers.Length; t++)
        {
            // Windows does not pass a priority on; there the managed one is real.
            helpers[t] = new Thread(Take) { IsBackground = true, Name = "RoomFlood", Priority = Thread.CurrentThread.Priority };
            helpers[t].Start();
        }
        Take();
        foreach (var h in helpers) h.Join();
        if (failed != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw();
    }

    /// <summary>Floods every seed through <paramref name="world"/>'s solids of <paramref name="layers"/>, stopped too by
    /// <paramref name="barriers"/>. Cells are on a grid through <paramref name="origin"/> (the acoustic map's corner, so a
    /// voxel is a whole number of cells). Groups that cannot meet flood apart, on up to <paramref name="threads"/>
    /// threads; each that takes longer than <paramref name="slowMs"/> is told to <paramref name="report"/>. With
    /// <paramref name="cache"/>, groups that have not changed since the last flood with it are taken from it. With
    /// <paramref name="measure"/>, each room's <see cref="Room.Lining"/> is measured too.</summary>
    public static Dictionary<int, Room> Flood(TriangleWorld world, IReadOnlyList<Seed> seeds, Vector3 origin,
                                              IReadOnlyList<Barrier>? barriers = null, GeometryLayers layers = GeometryLayers.Acoustics,
                                              int threads = 1, Action<string>? report = null, double slowMs = 250, Cache? cache = null,
                                              bool measure = false)
    {
        var rooms = new Dictionary<int, Room>();
        if (seeds.Count == 0) return rooms;
        // A cached flood (the server's map, the client's) keeps its workers' scratch for the next one; a flood with
        // no cache is a one-off (a test, a survey), so its scratch goes when it ends.
        var scratchPool = cache != null ? ScratchPool.Shared : new ScratchPool();
        barriers ??= Array.Empty<Barrier>();
        var store = PageStore.Acquire(world, layers, origin, barriers);
        var bars = store.Bars;
        var seedIndex = new Dictionary<int, int>();
        for (int si = 0; si < seeds.Count; si++) seedIndex[seeds[si].Id] = si;

        // Groups kept from the last flood: every seed as it was, the same geometry over the block, no other seed in it.
        var groups = new List<Cluster>();
        var taken = new bool[seeds.Count];
        if (cache != null)
        {
            cache.Used = new List<Cache.Kept>(); cache.Hits = cache.Misses = 0;
            foreach (var kept in cache.Groups)
            {
                bool same = true;
                foreach (var s in kept.Seeds)
                    if (!seedIndex.TryGetValue(s.Id, out int si) || taken[si] || seeds[si] != s) { same = false; break; }
                if (!same) continue;
                var ids = kept.Seeds.Select(s => s.Id).ToHashSet();
                for (int si = 0; si < seeds.Count && same; si++)
                    if (!ids.Contains(seeds[si].Id) && Within(CellOf(seeds[si].Centre, origin), kept.Lo, kept.Hi)) same = false;
                if (!same || Signature(world, bars, kept.Lo, kept.Hi, kept.Seeds, origin, layers, measure) != kept.Signature) continue;
                var c = new Cluster { Lo = kept.Lo, Hi = kept.Hi, Kept = kept };
                foreach (var s in kept.Seeds) { int si = seedIndex[s.Id]; taken[si] = true; c.Seeds.Add(si); }
                groups.Add(c);
            }
        }
        for (int si = 0; si < seeds.Count; si++)
        {
            if (taken[si]) continue;
            rooms[seeds[si].Id] = new Room { Id = seeds[si].Id, Origin = origin, Seed = seeds[si].Centre };
            var c = new Cluster();
            (c.Lo, c.Hi) = StartBlock(world, layers, seeds[si].Centre, origin);
            c.Seeds.Add(si);
            groups.Add(c);
        }
        foreach (var c in groups)
            if (c.Kept != null) { c.AirLo = c.Kept.AirLo; c.AirHi = c.Kept.AirHi; c.Reaches = c.Kept.Reaches; foreach (var r in c.Kept.Rooms) rooms[r.Id] = r; }

        var pending = groups.Where(c => c.Kept == null).ToList();
        for (int pass = 0; pending.Count > 0 && pass < 64; pass++)
        {
            pending.Sort((a, b) => b.Cells.CompareTo(a.Cells));
            void One(Cluster c, Scratch scratch)
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                FloodCluster(world, layers, origin, c, seeds, store, rooms, measure, scratch);
                double ms = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
                if (report == null) return;
                if (rooms[seeds[c.Seeds[0]].Id].TooBig)
                    lock (report) report($"{c.Seeds.Count} room(s) from {seeds[c.Seeds[0]].Id} reach {(c.Hi.X - c.Lo.X + 1) * Cell:F0} by {(c.Hi.Y - c.Lo.Y + 1) * Cell:F0} by "
                                         + $"{(c.Hi.Z - c.Lo.Z + 1) * Cell:F0} m: more than {MaxBlockCells:N0} cells to flood, so their boxes serve");
                else if (ms > slowMs)
                {
                    int air = c.Seeds.Sum(i => rooms[seeds[i].Id].AirCount);
                    lock (report) report($"{c.Seeds.Count} room(s) from {seeds[c.Seeds[0]].Id} in a block {(c.Hi.X - c.Lo.X + 1) * Cell:F0} by "
                                         + $"{(c.Hi.Y - c.Lo.Y + 1) * Cell:F0} by {(c.Hi.Z - c.Lo.Z + 1) * Cell:F0} m ({c.Cells:N0} cells, air {air:N0}): {ms:F0} ms");
                }
            }
            if (threads <= 1)
            {
                var scratch = scratchPool.Rent(origin);
                try { foreach (var c in pending) One(c, scratch); }
                finally { scratchPool.Return(scratch); }
            }
            else OnThreads(pending, threads, scratchPool, origin, One);
            // Groups whose rooms' air turned out to be the same air flood again as one.
            pending = Join(groups, seeds, rooms, origin);
        }
        if (cache != null)
        {
            foreach (var c in groups)
            {
                if (c.Kept != null) { cache.Hits++; cache.Used.Add(c.Kept); continue; }
                cache.Misses++;
                var mine = c.Seeds.Select(i => seeds[i]).ToArray();
                cache.Used.Add(new Cache.Kept
                {
                    Seeds = mine, Lo = c.Lo, Hi = c.Hi, AirLo = c.AirLo, AirHi = c.AirHi, Reaches = c.Reaches,
                    Signature = Signature(world, bars, c.Lo, c.Hi, mine, origin, layers, measure),
                    Rooms = c.Seeds.Select(i => rooms[seeds[i].Id]).ToArray(),
                });
            }
            cache.Groups = cache.Used;
        }
        store.Release();
        return rooms;
    }

    /// <summary>
    /// The block a room starts in: as far as the nearest surface each way along the grid's axes from its point, and a
    /// metre more (a corridor's block is the corridor's length at once, not grown to it a pass at a time). Only how
    /// big a block begins, never what floods: a room that reaches the side grows it.
    /// </summary>
    private static ((int X, int Y, int Z) Lo, (int X, int Y, int Z) Hi) StartBlock(TriangleWorld world, GeometryLayers layers, Vector3 p, Vector3 origin)
    {
        var all = new AcceptAll();
        float Reach(Vector3 d) => (world.Closest(p, d, 120f, layers, RayFaces.Both, ref all, out var hit) ? hit.T : 120f) + 1f;
        float px = Reach(Vector3.UnitX), nx = Reach(-Vector3.UnitX), py = Reach(Vector3.UnitY), ny = Reach(-Vector3.UnitY);
        float pz = Reach(Vector3.UnitZ), nz = Reach(-Vector3.UnitZ);
        float least = 2f;
        var lo = CellOf(p - new Vector3(MathF.Max(least, nx), MathF.Max(least, ny), MathF.Max(least, nz)), origin);
        var hi = CellOf(p + new Vector3(MathF.Max(least, px), MathF.Max(least, py), MathF.Max(least, pz)), origin);
        return (lo, hi);
    }

    private static bool Within((int X, int Y, int Z) p, (int X, int Y, int Z) lo, (int X, int Y, int Z) hi)
        => p.X >= lo.X && p.Y >= lo.Y && p.Z >= lo.Z && p.X <= hi.X && p.Y <= hi.Y && p.Z <= hi.Z;

    /// <summary>Which of the boxes overlap, joined into groups (each group's indices in order), groups in order of their first.</summary>
    private static List<List<int>> Overlapping(IReadOnlyList<((int X, int Y, int Z) Lo, (int X, int Y, int Z) Hi)> boxes)
    {
        int n = boxes.Count;
        var parent = Enumerable.Range(0, n).ToArray();
        int Find(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
        var order = Enumerable.Range(0, n).OrderBy(i => boxes[i].Lo.X).ToArray();
        var active = new List<int>();
        foreach (int i in order)
        {
            var (lo, hi) = boxes[i];
            active.RemoveAll(j => boxes[j].Hi.X < lo.X);
            foreach (int j in active)
            {
                var (ol, oh) = boxes[j];
                if (oh.Y < lo.Y || ol.Y > hi.Y || oh.Z < lo.Z || ol.Z > hi.Z) continue;
                int a = Find(i), b = Find(j);
                if (a != b) parent[a] = b;
            }
            active.Add(i);
        }
        var byRoot = new Dictionary<int, List<int>>();
        for (int i = 0; i < n; i++)
        {
            int r = Find(i);
            if (!byRoot.TryGetValue(r, out var l)) byRoot[r] = l = new List<int>();
            l.Add(i);
        }
        return byRoot.Values.OrderBy(l => l[0]).ToList();
    }

    /// <summary>
    /// The groups flooded whole (none growing) whose air's reach overlaps, joined in place into one each (its block
    /// the union of theirs), returned to flood again.
    /// </summary>
    private static List<Cluster> Join(List<Cluster> groups, IReadOnlyList<Seed> seeds, Dictionary<int, Room> rooms, Vector3 origin)
    {
        var done = groups.Where(g => g.Reaches.Count > 0).ToList();
        var joined = new List<Cluster>();
        // Rooms of two groups whose air is the same air flood again as one (a cell to whichever reaches it first);
        // rooms that only share a wall's or an opening's cells need not: whose those are, RoomCells settles.
        var boxes = new List<(int Group, int Seed, (int X, int Y, int Z) Lo, (int X, int Y, int Z) Hi)>();
        for (int g = 0; g < done.Count; g++)
            foreach (var (seed, lo, hi) in done[g].Reaches) boxes.Add((g, seed, lo, hi));
        var parent = Enumerable.Range(0, done.Count).ToArray();
        int Find(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
        boxes.Sort((a, b) => a.Lo.X.CompareTo(b.Lo.X));
        var active = new List<int>();
        for (int i = 0; i < boxes.Count; i++)
        {
            var bi = boxes[i];
            active.RemoveAll(j => boxes[j].Hi.X < bi.Lo.X);
            foreach (int j in active)
            {
                var bj = boxes[j];
                if (bj.Group == bi.Group || bj.Hi.Y < bi.Lo.Y || bj.Lo.Y > bi.Hi.Y || bj.Hi.Z < bi.Lo.Z || bj.Lo.Z > bi.Hi.Z) continue;
                int a = Find(bi.Group), b = Find(bj.Group);
                if (a == b) continue;
                if (SameAir(rooms[seeds[bi.Seed].Id], rooms[seeds[bj.Seed].Id])) parent[a] = b;
            }
            active.Add(i);
        }
        var byRoot = new Dictionary<int, List<int>>();
        for (int g = 0; g < done.Count; g++)
        {
            int r = Find(g);
            if (!byRoot.TryGetValue(r, out var l)) byRoot[r] = l = new List<int>();
            l.Add(g);
        }
        foreach (var members in byRoot.Values.OrderBy(l => l[0]))
        {
            if (members.Count == 1) continue;
            var c = new Cluster { Lo = done[members[0]].Lo, Hi = done[members[0]].Hi };
            foreach (int m in members)
            {
                var g = done[m];
                c.Seeds.AddRange(g.Seeds);
                c.Lo = (Math.Min(c.Lo.X, g.Lo.X), Math.Min(c.Lo.Y, g.Lo.Y), Math.Min(c.Lo.Z, g.Lo.Z));
                c.Hi = (Math.Max(c.Hi.X, g.Hi.X), Math.Max(c.Hi.Y, g.Hi.Y), Math.Max(c.Hi.Z, g.Hi.Z));
                groups.Remove(g);
            }
            c.Seeds.Sort();
            foreach (int si in c.Seeds) rooms[seeds[si].Id] = new Room { Id = seeds[si].Id, Origin = origin, Seed = seeds[si].Centre };
            groups.Add(c);
            joined.Add(c);
        }
        return joined;
    }

    /// <summary>Whether two rooms flooded apart hold any cell of air in common. Each room's runs are in row order (z,
    /// then y, then x, as FloodCluster writes them), so one walk down both answers it: a table of rows for each pair
    /// was a fifth of what the city's flood allocated.</summary>
    private static bool SameAir(Room a, Room b)
    {
        var ra = a.AirRuns; var rb = b.AirRuns;
        int i = 0, j = 0;
        while (i < ra.Count && j < rb.Count)
        {
            var p = ra[i]; var q = rb[j];
            int row = p.Z != q.Z ? p.Z.CompareTo(q.Z) : p.Y.CompareTo(q.Y);
            if (row < 0 || (row == 0 && p.X + p.Length <= q.X)) i++;
            else if (row > 0 || q.X + q.Length <= p.X) j++;
            else return true;
        }
        return false;
    }

    /// <summary>The ids of the seeds whose boxes grown by <paramref name="margin"/> overlap: rooms that went together in
    /// tiles while they had boxes (MapTiles).</summary>
    public static List<List<int>> Groups(IReadOnlyList<Seed> seeds, Vector3 origin, float margin = DefaultMargin)
    {
        var boxes = new List<((int X, int Y, int Z), (int X, int Y, int Z))>();
        foreach (var s in seeds)
        {
            var rot = s.Rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(s.Rotation);
            var g = s.Size * 0.5f + new Vector3(margin);
            var ext = Vector3.Abs(Vector3.Transform(new Vector3(g.X, 0, 0), rot)) + Vector3.Abs(Vector3.Transform(new Vector3(0, g.Y, 0), rot))
                      + Vector3.Abs(Vector3.Transform(new Vector3(0, 0, g.Z), rot));
            var lo = CellOf(s.Centre - ext, origin); var hi = CellOf(s.Centre + ext, origin);
            boxes.Add(((lo.X - 1, lo.Y - 1, lo.Z - 1), (hi.X + 1, hi.Y + 1, hi.Z + 1)));
        }
        return Overlapping(boxes).Select(l => l.Select(i => seeds[i].Id).ToList()).ToList();
    }

    /// <summary>Whether the cell holding <paramref name="p"/> is solid, as a flood would find it.</summary>
    public static bool Solid(TriangleWorld world, Vector3 p, Vector3 origin, GeometryLayers layers = GeometryLayers.Acoustics)
    {
        var (x, y, z) = CellOf(p, origin);
        var block = new Block(x, y, z, 1, 1, 1);
        var store = PageStore.Acquire(world, layers, origin, Array.Empty<Barrier>());
        new Raster(store, block).Blocked(0);
        store.Release();
        return block.State[0] == Solidity.Solid;
    }

    /// <summary>The cell holding a point, in cells from the origin.</summary>
    public static (int X, int Y, int Z) CellOf(Vector3 p, Vector3 origin)
    {
        var q = (p - origin) / Cell;
        return ((int)MathF.Floor(q.X), (int)MathF.Floor(q.Y), (int)MathF.Floor(q.Z));
    }

    public static Vector3 CentreOf(int x, int y, int z, Vector3 origin)
        => origin + new Vector3((x + 0.5f) * Cell, (y + 0.5f) * Cell, (z + 0.5f) * Cell);

    // ═══ Groups ═════════════════════════════════════════════════════════════════════════════════

    private sealed class Cluster
    {
        public readonly List<int> Seeds = new();
        public (int X, int Y, int Z) Lo, Hi;
        /// <summary>Its rooms' air's bounds, a cell further each way (the wall cells round it); empty before a flood.</summary>
        public (int X, int Y, int Z) AirLo = (int.MaxValue, 0, 0), AirHi = (int.MinValue, 0, 0);
        /// <summary>Each of its rooms' air's bounds, a cell further each way: groups whose rooms' bounds overlap flood as one.</summary>
        public List<(int Seed, (int X, int Y, int Z) Lo, (int X, int Y, int Z) Hi)> Reaches = new();
        public Cache.Kept? Kept;
        public long Cells => (long)(Hi.X - Lo.X + 1) * (Hi.Y - Lo.Y + 1) * (Hi.Z - Lo.Z + 1);
    }

    /// <summary>The openings filed by 4 m columns, to find those near a block.</summary>
    private sealed class BarrierIndex
    {
        public readonly Barrier[] All;
        public readonly (Vector3 Min, Vector3 Max)[] Bounds;
        private readonly Dictionary<(int, int), List<int>> _cells = new();
        private const float Column = 4f;

        public BarrierIndex(IReadOnlyList<Barrier> barriers, Vector3 origin)
        {
            All = barriers.ToArray();
            Bounds = new (Vector3, Vector3)[All.Length];
            for (int i = 0; i < All.Length; i++)
            {
                var b = All[i];
                var rot = b.Rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(b.Rotation);
                var h = b.Size * 0.5f + new Vector3(Cell);
                var ext = Vector3.Abs(Vector3.Transform(new Vector3(h.X, 0, 0), rot)) + Vector3.Abs(Vector3.Transform(new Vector3(0, h.Y, 0), rot))
                          + Vector3.Abs(Vector3.Transform(new Vector3(0, 0, h.Z), rot));
                Bounds[i] = (b.Centre - ext, b.Centre + ext);
                for (int x = (int)MathF.Floor(Bounds[i].Item1.X / Column); x <= (int)MathF.Floor(Bounds[i].Item2.X / Column); x++)
                    for (int z = (int)MathF.Floor(Bounds[i].Item1.Z / Column); z <= (int)MathF.Floor(Bounds[i].Item2.Z / Column); z++)
                    {
                        if (!_cells.TryGetValue((x, z), out var l)) _cells[(x, z)] = l = new List<int>();
                        l.Add(i);
                    }
            }
        }

        private Dictionary<int, bool>? _outdoors;

        /// <summary>Whether the opening of this id opens to the outdoors.</summary>
        public bool Outdoors(int id)
        {
            if (_outdoors == null)
            {
                var d = new Dictionary<int, bool>();
                foreach (var b in All) d[b.Id] = b.Outdoors;
                _outdoors = d;
            }
            return _outdoors.TryGetValue(id, out bool o) && o;
        }

        private Dictionary<int, Vector3>? _normals;

        /// <summary>The unit normal of the opening of this id (its frame's Z, through it), or zero where there is none.</summary>
        public Vector3 Normal(int id)
        {
            if (_normals == null)
            {
                var d = new Dictionary<int, Vector3>();
                foreach (var b in All)
                {
                    var rot = b.Rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(b.Rotation);
                    d[b.Id] = Vector3.Transform(Vector3.UnitZ, rot);
                }
                _normals = d;
            }
            return _normals.TryGetValue(id, out var n) ? n : Vector3.Zero;
        }

        // One thread's scratch for a block's or a page's openings: the flood asks by the million, and a set and a
        // list each time were their own garbage.
        [ThreadStatic] private static List<int>? _nearFound;
        [ThreadStatic] private static HashSet<int>? _nearSeen;

        /// <summary>The openings whose bounds meet [lo, hi], in id order, into <paramref name="into"/>: the
        /// caller's list and this thread's scratch, so a page costs no new set.</summary>
        public void Near(Vector3 lo, Vector3 hi, List<Barrier> into)
        {
            into.Clear();
            if (All.Length == 0) return;
            var found = _nearFound ??= new List<int>();
            var seen = _nearSeen ??= new HashSet<int>();
            found.Clear(); seen.Clear();
            for (int x = (int)MathF.Floor(lo.X / Column); x <= (int)MathF.Floor(hi.X / Column); x++)
                for (int z = (int)MathF.Floor(lo.Z / Column); z <= (int)MathF.Floor(hi.Z / Column); z++)
                    if (_cells.TryGetValue((x, z), out var l))
                        foreach (int i in l)
                        {
                            var (bl, bh) = Bounds[i];
                            if (bh.X >= lo.X && bl.X <= hi.X && bh.Y >= lo.Y && bl.Y <= hi.Y && bh.Z >= lo.Z && bl.Z <= hi.Z && seen.Add(i))
                                found.Add(i);
                        }
            found.Sort();
            foreach (int i in found) into.Add(All[i]);
        }
    }

    // One thread's openings for a group's signature: the cache asks for every group on every flood.
    [ThreadStatic] private static List<Barrier>? _signNear;

    /// <summary>What a group's flood depends on: its seeds, the openings and every piece of the world over its block
    /// (and up to the sky above it), where they are.</summary>
    private static ulong Signature(TriangleWorld world, BarrierIndex bars, (int X, int Y, int Z) cLo, (int X, int Y, int Z) cHi,
                                   Seed[] seeds, Vector3 origin, GeometryLayers layers, bool measure)
    {
        ulong h = 14695981039346656037UL;
        void Mix(ulong v) { h ^= v; h *= 1099511628211UL; h ^= h >> 29; }
        void MixF(float v) => Mix((ulong)BitConverter.SingleToUInt32Bits(v));
        void MixV(Vector3 v) { MixF(v.X); MixF(v.Y); MixF(v.Z); }
        void MixQ(Quaternion q) { MixF(q.X); MixF(q.Y); MixF(q.Z); MixF(q.W); }
        Mix((ulong)layers); MixV(origin); Mix(measure ? 1UL : 0UL);
        Mix((ulong)(uint)cLo.X); Mix((ulong)(uint)cLo.Y); Mix((ulong)(uint)cLo.Z); Mix((ulong)(uint)cHi.X); Mix((ulong)(uint)cHi.Y); Mix((ulong)(uint)cHi.Z);
        foreach (var s in seeds) { Mix((ulong)(uint)s.Id); MixV(s.Centre); MixQ(s.Rotation); }
        var lo = origin + new Vector3(cLo.X, cLo.Y, cLo.Z) * Cell;
        var hi = origin + new Vector3(cHi.X + 1, cHi.Y + 1, cHi.Z + 1) * Cell;
        var near = _signNear ??= new List<Barrier>();
        bars.Near(lo, hi, near);
        foreach (var b in near) { Mix((ulong)(uint)b.Id); MixV(b.Centre); MixV(b.Size); MixQ(b.Rotation); }
        var top = hi + new Vector3(0, SkyReach, 0);
        foreach (ref readonly var inst in world.Instances)
        {
            if (inst.Max.X < lo.X || inst.Max.Y < lo.Y || inst.Max.Z < lo.Z || inst.Min.X > hi.X || inst.Min.Y > top.Y || inst.Min.Z > hi.Z) continue;
            Mix(inst.Piece.Signature); Mix((ulong)(uint)inst.Owner); MixV(inst.Position); MixQ(inst.Rotation);
        }
        return h;
    }

    // ═══ The flood ══════════════════════════════════════════════════════════════════════════════

    private static void FloodCluster(TriangleWorld world, GeometryLayers layers, Vector3 origin, Cluster cluster,
                                     IReadOnlyList<Seed> seeds, PageStore store, Dictionary<int, Room> rooms, bool measure,
                                     Scratch scratch)
    {
        int start = (int)MathF.Ceiling(StartReach / Cell);
        var (lx, ly, lz) = cluster.Lo;
        int nx = cluster.Hi.X - lx + 1, ny = cluster.Hi.Y - ly + 1, nz = cluster.Hi.Z - lz + 1;
        if ((long)nx * ny * nz > MaxBlockCells || cluster.Seeds.Count >= ushort.MaxValue)
        {
            foreach (int i in cluster.Seeds) rooms[seeds[i].Id].TooBig = true;
            cluster.AirLo = (int.MaxValue, 0, 0); cluster.AirHi = (int.MinValue, 0, 0); cluster.Reaches = new();
            return;
        }
        var block = new Block(lx, ly, lz, nx, ny, nz, scratch.StateFor(nx * ny * nz));
        var raster = new Raster(store, block, scratch);
        int n = nx * ny * nz, sx = 1, sy = nx, sz = nx * ny;
        // Which seed (its index in the group, plus one) holds each cell: air, or a wall cell its air reached. Kept on
        // this worker: a block is up to megabytes, and a fresh one each flood was most of what the floods cost the
        // collector (a client floods while its mixer plays).
        var claim = scratch.ClaimFor(n);
        var local = cluster.Seeds;
        Vector3 CentreAt(int i) { int x = i % nx, y = i / nx % ny, z = i / sz; return CentreOf(lx + x, ly + y, lz + z, origin); }
        int Index(int x, int y, int z) => (x - lx) + nx * ((y - ly) + ny * (z - lz));
        bool Inside(int x, int y, int z) => x >= lx && y >= ly && z >= lz && x < lx + nx && y < ly + ny && z < lz + nz;

        // Under the open sky: nothing over it (up its column through the pages, what is found kept for the column).
        var coveredTo = scratch.CoveredFor(nx * nz);
        var openFrom = scratch.OpenFor(nx * nz);
        bool Sky(int x, int y, int z)
        {
            int col = x + nx * z;
            float h = origin.Y + (ly + y + 0.5f) * Cell;
            if (float.IsNaN(coveredTo[col])) (coveredTo[col], openFrom[col]) = (float.NegativeInfinity, float.PositiveInfinity);
            if (h < coveredTo[col]) return false;
            if (h >= openFrom[col]) return true;
            bool sky = store.Sky(lx + x, ly + y, lz + z, out float to);
            if (sky) openFrom[col] = MathF.Min(openFrom[col], h);
            else coveredTo[col] = MathF.Max(coveredTo[col], to);
            return sky;
        }

        var queue = scratch.Queue;
        queue.Clear();
        for (int k = 0; k < local.Count; k++)
        {
            var s = seeds[local[k]];
            var (x, y, z) = CellOf(s.Centre, origin);
            // A point in a solid (a column in the room, a narrow room's wall): the nearest free cell within a metre.
            bool Free(int cx, int cy, int cz)
                => Inside(cx, cy, cz) && claim[Index(cx, cy, cz)] == 0 && !raster.Blocked(Index(cx, cy, cz)) && !Sky(cx - lx, cy - ly, cz - lz);
            if (!Free(x, y, z))
            {
                bool found = false;
                int reach = (int)MathF.Ceiling(1f / Cell);
                for (int r = 1; r <= reach && !found; r++)
                    for (int dz = -r; dz <= r && !found; dz++)
                        for (int dy = -r; dy <= r && !found; dy++)
                            for (int dx = -r; dx <= r && !found; dx++)
                            {
                                if (Math.Max(Math.Abs(dx), Math.Max(Math.Abs(dy), Math.Abs(dz))) != r) continue;
                                if (!Free(x + dx, y + dy, z + dz)) continue;
                                (x, y, z) = (x + dx, y + dy, z + dz);
                                found = true;
                            }
                if (!found) { rooms[s.Id].Unseeded = true; continue; }
            }
            int i0 = Index(x, y, z);
            claim[i0] = (ushort)(k + 1);
            queue.Add(i0);
        }

        var meets = scratch.Meets;
        var touched = scratch.Touched;
        // The opening cells and the cells under the open sky each room's air meets, where in the world they are (a
        // block's indices move as it grows): what the openings are framed from (FloodOpenings).
        var openingCells = scratch.OpeningCells;
        var skyCells = scratch.SkyCells;
        // Air on the block's outermost layer: the walls past it are not known yet, so the block grows that way and
        // the flood goes on from these cells.
        var atSide = scratch.AtSide;
        atSide.Clear();
        meets.Clear(); touched.Clear(); openingCells.Clear(); skyCells.Clear();
        int grow = 0;
        void Meet(int a, int b) { if (a != b) meets.Add(a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a); }
        void Side(int c, int ax, int ay, int az)
        {
            int bits = (ax == 0 ? 2 : 0) | (ax == nx - 1 ? 1 : 0) | (ay == 0 ? 8 : 0) | (ay == ny - 1 ? 4 : 0) | (az == 0 ? 32 : 0) | (az == nz - 1 ? 16 : 0);
            if (bits == 0) return;
            grow |= bits;
            atSide.Add(c);
        }
        foreach (int c in queue) Side(c, c % nx, c / nx % ny, c / sz);
        int head = 0;
        while (true)
        {
            for (; head < queue.Count; head++)
            {
                int c = queue[head];
                int k = claim[c] - 1;
                int cx = c % nx, cy = c / nx % ny, cz = c / sz;
                for (int d = 0; d < 6; d++)
                {
                    int ax = cx, ay = cy, az = cz, step;
                    switch (d)
                    {
                        case 0: ax++; step = sx; break;
                        case 1: ax--; step = -sx; break;
                        case 2: ay++; step = sy; break;
                        case 3: ay--; step = -sy; break;
                        case 4: az++; step = sz; break;
                        default: az--; step = -sz; break;
                    }
                    if ((uint)ax >= (uint)nx || (uint)ay >= (uint)ny || (uint)az >= (uint)nz) continue;   // on from it once grown
                    int m = c + step;
                    if (raster.Blocked(m))
                    {
                        // An opening's cells, like a wall's, go to the first room to reach them: a point in a doorway is
                        // in a room, never the outdoors.
                        if (claim[m] == 0) claim[m] = (ushort)(k + 1);
                        if (raster.IsOpening(m, out int opening))
                        {
                            touched.Add(((long)k << 32) | (uint)opening);
                            // Through the opening's cells the way the air came: a solid past them (a shutter shut in
                            // a car park's bay) means the air met a wall, not an opening.
                            int bx = ax, by = ay, bz = az, b = m;
                            while (true)
                            {
                                bx += ax - cx; by += ay - cy; bz += az - cz; b += step;
                                if ((uint)bx >= (uint)nx || (uint)by >= (uint)ny || (uint)bz >= (uint)nz || !raster.IsOpening(b, out _)) break;
                            }
                            bool shut = (uint)bx < (uint)nx && (uint)by < (uint)ny && (uint)bz < (uint)nz && raster.Blocked(b);
                            if (!shut) openingCells.Add((k, opening, lx + ax, ly + ay, lz + az));
                        }
                        continue;
                    }
                    if (claim[m] != 0) { Meet(claim[m] - 1, k); continue; }
                    if (Sky(ax, ay, az))
                    {
                        var room = rooms[seeds[local[k]].Id];
                        room.Open = true;
                        lock (room) if (room.OpenAt.Count < 8) room.OpenAt.Add(CentreAt(m));
                        skyCells.Add((k, d, lx + ax, ly + ay, lz + az));
                        continue;
                    }
                    claim[m] = (ushort)(k + 1);
                    queue.Add(m);
                    Side(m, ax, ay, az);
                }
            }
            if (grow == 0) break;

            // Grow the block the ways its air reached, by half its size that way (or the start's reach), keeping all
            // of it, and go on from the air that was at its sides: nothing is flooded twice.
            int g0x = (grow & 2) != 0 ? Math.Max(start, nx / 2) : 0, g1x = (grow & 1) != 0 ? Math.Max(start, nx / 2) : 0;
            int g0y = (grow & 8) != 0 ? Math.Max(start, ny / 2) : 0, g1y = (grow & 4) != 0 ? Math.Max(start, ny / 2) : 0;
            int g0z = (grow & 32) != 0 ? Math.Max(start, nz / 2) : 0, g1z = (grow & 16) != 0 ? Math.Max(start, nz / 2) : 0;
            int mx = nx + g0x + g1x, my = ny + g0y + g1y, mz = nz + g0z + g1z;
            if ((long)mx * my * mz > MaxBlockCells)
            {
                foreach (int i in cluster.Seeds) rooms[seeds[i].Id] = new Room { Id = seeds[i].Id, Origin = origin, Seed = seeds[i].Centre, TooBig = true };
                cluster.Lo = (lx - g0x, ly - g0y, lz - g0z); cluster.Hi = (lx + nx - 1 + g1x, ly + ny - 1 + g1y, lz + nz - 1 + g1z);
                cluster.AirLo = (int.MaxValue, 0, 0); cluster.AirHi = (int.MinValue, 0, 0); cluster.Reaches = new();
                return;
            }
            int ox = nx, oy = ny, oxy = nx * ny;
            int Moved(int c) => (c % ox + g0x) + mx * ((c / ox % oy + g0y) + my * (c / oxy + g0z));
            var wasState = block.State; var wasClaim = claim; var wasCov = coveredTo; var wasOpen = openFrom;
            var nstate = scratch.GrowState(mx * my * mz, nx, ny, nz, mx, my, mz, g0x, g0y, g0z, out bool freshState);
            var nclaim = scratch.GrowClaim(mx * my * mz, nx, ny, nz, mx, my, mz, g0x, g0y, g0z, out bool freshClaim);
            var ncov = scratch.GrowCovered(mx * mz, nx, nz, mx, mz, g0x, g0z, out bool freshCov);
            var nopen = scratch.GrowOpen(mx * mz, nx, nz, mx, mz, g0x, g0z, out bool freshOpen);
            if (freshState)
                for (int z = 0; z < nz; z++)
                    for (int y = 0; y < ny; y++)
                        Array.Copy(wasState, nx * (y + ny * z), nstate, g0x + mx * ((y + g0y) + my * (z + g0z)), nx);
            if (freshClaim)
                for (int z = 0; z < nz; z++)
                    for (int y = 0; y < ny; y++)
                        Array.Copy(wasClaim, nx * (y + ny * z), nclaim, g0x + mx * ((y + g0y) + my * (z + g0z)), nx);
            if (freshCov)
                for (int z = 0; z < nz; z++)
                    for (int x = 0; x < nx; x++)
                        ncov[(x + g0x) + mx * (z + g0z)] = wasCov[x + nx * z];
            if (freshOpen)
                for (int z = 0; z < nz; z++)
                    for (int x = 0; x < nx; x++)
                        nopen[(x + g0x) + mx * (z + g0z)] = wasOpen[x + nx * z];
            var nb = new Block(lx - g0x, ly - g0y, lz - g0z, mx, my, mz, nstate);
            for (int q = 0; q < queue.Count; q++) queue[q] = Moved(queue[q]);
            var again = scratch.Again;
            again.Clear();
            foreach (int a in atSide) again.Add(Moved(a));
            var was = raster;
            block = nb; claim = nclaim; coveredTo = ncov; openFrom = nopen;
            raster = new Raster(store, block, was, ox, oy, g0x, g0y, g0z, scratch);
            (lx, ly, lz) = (block.Lx, block.Ly, block.Lz);
            nx = mx; ny = my; nz = mz; n = nx * ny * nz; sy = nx; sz = nx * ny;
            grow = 0;
            atSide.Clear();
            // Cells now inside the block go on from where they stopped; those still at a side say so again.
            foreach (int c in again) { queue.Add(c); Side(c, c % nx, c / nx % ny, c / sz); }
        }
        cluster.Lo = (lx, ly, lz); cluster.Hi = (lx + nx - 1, ly + ny - 1, lz + nz - 1);
        {
            int x0 = int.MaxValue, y0 = int.MaxValue, z0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue, z1 = int.MinValue;
            foreach (int c in queue)
            {
                int cx = c % nx, cy = c / nx % ny, cz = c / sz;
                x0 = Math.Min(x0, cx); y0 = Math.Min(y0, cy); z0 = Math.Min(z0, cz); x1 = Math.Max(x1, cx); y1 = Math.Max(y1, cy); z1 = Math.Max(z1, cz);
            }
            if (queue.Count > 0) { cluster.AirLo = (lx + x0 - 1, ly + y0 - 1, lz + z0 - 1); cluster.AirHi = (lx + x1 + 1, ly + y1 + 1, lz + z1 + 1); }
            else { cluster.AirLo = (int.MaxValue, 0, 0); cluster.AirHi = (int.MinValue, 0, 0); }
            var lo = scratch.RoomLo(local.Count);
            var hi = scratch.RoomHi(local.Count);
            foreach (int c in queue)
            {
                int k = claim[c] - 1, cx = lx + c % nx, cy = ly + c / nx % ny, cz = lz + c / sz;
                lo[k] = (Math.Min(lo[k].X, cx - 1), Math.Min(lo[k].Y, cy - 1), Math.Min(lo[k].Z, cz - 1));
                hi[k] = (Math.Max(hi[k].X, cx + 1), Math.Max(hi[k].Y, cy + 1), Math.Max(hi[k].Z, cz + 1));
            }
            cluster.Reaches = new();
            for (int k = 0; k < local.Count; k++) if (lo[k].X <= hi[k].X) cluster.Reaches.Add((local[k], lo[k], hi[k]));
        }

        foreach (long pair in meets)
        {
            int ka = (int)(pair >> 32), kb = (int)(pair & 0xFFFFFFFF);
            int a = local[ka], b = local[kb];
            rooms[seeds[a].Id].Meets.Add(seeds[b].Id);
            rooms[seeds[b].Id].Meets.Add(seeds[a].Id);
        }
        foreach (long t in touched) rooms[seeds[local[(int)(t >> 32)]].Id].Openings.Add((int)(t & 0xFFFFFFFF));
        foreach (var (k, opening, x, y, z) in openingCells) rooms[seeds[local[k]].Id].OpeningCells.Add((opening, x, y, z));
        foreach (var (k, dir, x, y, z) in skyCells) rooms[seeds[local[k]].Id].SkyCells.Add((dir, x, y, z));

        // The cells as runs along x, room by room, over the bounds of what was claimed (the air's and a cell more for
        // its walls), not the whole block, most of which a room in a big block never reaches. Counted first, so each
        // room's lists are made their size once: grown by doubling, they were 200 MB of the city's flood.
        var counts = scratch.Counts(local.Count * 2);
        var runCounts = scratch.RunCounts(local.Count * 2);
        if (queue.Count > 0)
        {
            int bx0 = Math.Max(0, cluster.AirLo.X - lx), by0 = Math.Max(0, cluster.AirLo.Y - ly), bz0 = Math.Max(0, cluster.AirLo.Z - lz);
            int bx1 = Math.Min(nx - 1, cluster.AirHi.X - lx), by1 = Math.Min(ny - 1, cluster.AirHi.Y - ly), bz1 = Math.Min(nz - 1, cluster.AirHi.Z - lz);
            for (int z = bz0; z <= bz1; z++)
                for (int y = by0; y <= by1; y++)
                {
                    int row = nx * (y + ny * z);
                    int x = bx0;
                    while (x <= bx1)
                    {
                        int c = claim[row + x];
                        if (c == 0) { x++; continue; }
                        bool edge = block.State[row + x] is Solidity.Solid or Solidity.Opening;
                        int x0 = x;
                        while (x <= bx1 && claim[row + x] == c && (block.State[row + x] is Solidity.Solid or Solidity.Opening) == edge) x++;
                        counts[(c - 1) * 2 + (edge ? 1 : 0)] += x - x0;
                        runCounts[(c - 1) * 2 + (edge ? 1 : 0)]++;
                    }
                }
            for (int k = 0; k < local.Count; k++)
            {
                var room = rooms[seeds[local[k]].Id];
                room.AirCount = counts[k * 2];
                room.EdgeCount = counts[k * 2 + 1];
                room.AirRuns.Capacity = runCounts[k * 2];
                room.EdgeRuns.Capacity = runCounts[k * 2 + 1];
            }
            for (int z = bz0; z <= bz1; z++)
                for (int y = by0; y <= by1; y++)
                {
                    int row = nx * (y + ny * z);
                    int x = bx0;
                    while (x <= bx1)
                    {
                        int c = claim[row + x];
                        if (c == 0) { x++; continue; }
                        bool edge = block.State[row + x] is Solidity.Solid or Solidity.Opening;
                        int x0 = x;
                        while (x <= bx1 && claim[row + x] == c && (block.State[row + x] is Solidity.Solid or Solidity.Opening) == edge) x++;
                        var room = rooms[seeds[local[c - 1]].Id];
                        (edge ? room.EdgeRuns : room.AirRuns).Add(new Run(lx + x0, ly + y, lz + z, x - x0));
                    }
                }
        }
        if (measure) MeasureLinings(world, layers, origin, block, raster, claim, local, seeds, rooms, queue, scratch);
    }

    /// <summary>The faces of air against a solid that one ray answers for, cells a side: the faces of a room in one grid
    /// direction within a cube this size are one sample, cast from the face nearest the cube's middle. Each ray costs
    /// about 2 µs: one for every face was 5 million rays and 13 s on the city (a cube of 4 cells, 1.5 s).</summary>
    private const int SampleCells = 4;

    private static readonly Vector3[] Dirs = { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ };

    /// <summary>One sample's faces: how many, the one nearest the cube's middle and the one furthest from it, and all
    /// of them (asked one by one where the two rays meet different faces: a corner).</summary>
    private struct Group
    {
        public int Count, Cell, Dir, Far;
        public float Distance, FarDistance;
        public List<int> Cells;
    }

    /// <summary>
    /// Each room's <see cref="Lining"/>: every face of its air against something else, a solid (a ray to the surface,
    /// one for the faces of a <see cref="SampleCells"/> cube), the open sky or another room's air. The cells stop short
    /// of a surface by up to a cell (a finish a centimetre thick fills the cell it lies in), so the rays' gaps to the
    /// surfaces are added to the volume, and each face's area is grown by the gaps across it: a 2.7 m wall over a
    /// carpet's cell was 2.5 m of cells.
    /// </summary>
    private static void MeasureLinings(TriangleWorld world, GeometryLayers layers, Vector3 origin, Block block, Raster raster,
                                       ushort[] claim, List<int> local, IReadOnlyList<Seed> seeds, Dictionary<int, Room> rooms,
                                       List<int> held, Scratch scratch)
    {
        int nx = block.Nx, ny = block.Ny, nz = block.Nz, sz = nx * ny;
        int rc = local.Count;
        // Each room's faces are named in its seed's frame.
        var inverse = scratch.Inverse(rc);
        for (int k = 0; k < rc; k++)
        {
            var q = seeds[local[k]].Rotation;
            inverse[k] = Matrix4x4.CreateFromQuaternion(Quaternion.Conjugate(q.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(q)));
        }
        var linings = scratch.Linings(rc);   // this worker's array of the answer's Lining objects, cleared before it is filled
        var air = scratch.Air(rc);
        var faces = scratch.Faces(rc * 6);   // every face of a room's air against something else, by direction
        var lo = scratch.LoV(rc);
        var hi = scratch.HiV(rc);
        for (int k = 0; k < rc; k++) { linings[k] = new Lining(); lo[k] = new Vector3(float.MaxValue); hi[k] = new Vector3(float.MinValue); }
        var groups = scratch.Groups;
        scratch.ClearGroups();
        var openings = scratch.Openings;
        openings.Clear();
        const float face = Cell * Cell, reach = 1.5f * Cell + 1e-3f;
        var dirs = Dirs;
        foreach (int c in held)
                {
                    int x = c % nx, y = c / nx % ny, z = c / sz;
                    int own = claim[c];
                    if (own == 0 || block.State[c] != Solidity.Free) continue;
                    int k = own - 1;
                    var at = CentreOf(block.Lx + x, block.Ly + y, block.Lz + z, origin);
                    lo[k] = Vector3.Min(lo[k], at); hi[k] = Vector3.Max(hi[k], at);
                    air[k]++;
                    for (int d = 0; d < 6; d++)
                    {
                        int m;
                        switch (d)
                        {
                            case 0: if (x + 1 >= nx) continue; m = c + 1; break;
                            case 1: if (x == 0) continue; m = c - 1; break;
                            case 2: if (y + 1 >= ny) continue; m = c + nx; break;
                            case 3: if (y == 0) continue; m = c - nx; break;
                            case 4: if (z + 1 >= nz) continue; m = c + sz; break;
                            default: if (z == 0) continue; m = c - sz; break;
                        }
                        if (claim[m] == own && block.State[m] == Solidity.Free) continue;
                        faces[k * 6 + d]++;
                        bool opening = raster.IsOpening(m, out int which);
                        if (opening || !raster.Blocked(m))
                        {
                            // Another room's air, or an opening between rooms: what leaves by it the routes count, at
                            // its own S·tau. Air no room holds is the open sky (the flood stops there), and an opening
                            // to the outdoors is the same sky: what reaches either leaves.
                            bool between = opening ? !raster.OpensOutdoors(which) : claim[m] != 0;
                            openings.Add((k, d, Lining.FaceOf(Vector3.TransformNormal(dirs[d], inverse[k])), between, opening ? which : 0, c));
                            continue;
                        }
                        // The cubes on the map's grid, not the block's, so a room samples the same whatever its block.
                        int ax = block.Lx + x, ay = block.Ly + y, az = block.Lz + z;
                        int gx = (int)Math.Floor(ax / (double)SampleCells), gy = (int)Math.Floor(ay / (double)SampleCells), gz = (int)Math.Floor(az / (double)SampleCells);
                        var key = (k * 6 + d, gx, gy, gz);
                        float dx = ax - (gx + 0.5f) * SampleCells + 0.5f, dy = ay - (gy + 0.5f) * SampleCells + 0.5f, dz = az - (gz + 0.5f) * SampleCells + 0.5f;
                        float distance = dx * dx + dy * dy + dz * dz;
                        groups.TryGetValue(key, out var g);
                        if (g.Count == 0 || distance < g.Distance) { g.Cell = c; g.Dir = d; g.Distance = distance; }
                        if (g.Count == 0 || distance > g.FarDistance) { g.Far = c; g.FarDistance = distance; }
                        (g.Cells ??= scratch.CellList()).Add(c);
                        g.Count++;
                        groups[key] = g;
                    }
                }

        // One ray a group: what it met, and how far short of it the cells stop.
        var all = new AcceptAll();
        var met = scratch.Met;
        met.Clear();
        var gap = scratch.Gap(rc * 6);
        var cast = scratch.Cast(rc * 6);
        foreach (var (key, g) in groups)
        {
            int k = key.Item1 / 6;
            var inv = inverse[k];
            var dir = dirs[g.Dir];
            (bool Hit, int Face, string Material, float L1, float T) Ray(int cell)
            {
                int x = cell % nx, y = cell / nx % ny, z = cell / sz;
                var at = CentreOf(block.Lx + x, block.Ly + y, block.Lz + z, origin);
                if (!world.Closest(at, dir, reach, layers, RayFaces.Both, ref all, out var hit))
                    return (false, Lining.FaceOf(Vector3.TransformNormal(dir, inv)), "", 1f, 0f);
                var n = hit.Normal;
                return (true, Lining.FaceOf(Vector3.TransformNormal(hit.Front ? -n : dir, inv)), world.SurfaceOf(hit).Material ?? "",
                        MathF.Max(1f, MathF.Abs(n.X) + MathF.Abs(n.Y) + MathF.Abs(n.Z)), hit.T);
            }
            void Add((bool Hit, int Face, string Material, float L1, float T) r, int count)
            {
                met.Add((k, g.Dir, r.Face, r.Material, count * face / r.L1));
                if (!r.Hit) return;
                gap[k * 6 + g.Dir] += count * Math.Clamp(r.T - Cell * 0.5f, -Cell * 0.5f, Cell);
                cast[k * 6 + g.Dir] += count;
            }
            var middle = Ray(g.Cell);
            // A cube round a corner of walls at an angle to the grid holds faces of both: each is asked.
            if (g.Count > 1 && Ray(g.Far).Face != middle.Face)
                foreach (int c in g.Cells) Add(Ray(c), 1);
            else Add(middle, g.Count);
        }

        // Each axis's extent, as cells (the air over its faces across that axis) and as far as the surfaces; a face
        // across one axis is grown by how much further the other two reach.
        var grow = scratch.Grow(rc * 3);
        var volume = scratch.Volume(rc);
        Span<double> stretch = stackalloc double[3];   // every element is written for each room before it is read
        for (int k = 0; k < rc; k++)
        {
            double cells = air[k] * (double)Cell * Cell * Cell;
            double volumeGap = 0;
            for (int a = 0; a < 3; a++)
            {
                double across = 0.5 * (faces[k * 6 + 2 * a] + faces[k * 6 + 2 * a + 1]) * face;
                double extent = across > 0 ? cells / across : 0;
                double gaps = 0;
                for (int side = 0; side < 2; side++)
                {
                    int i = k * 6 + 2 * a + side;
                    gaps += gap[i] / Math.Max(1, faces[i]);   // the mean gap over the side, open parts of it none
                    volumeGap += gap[i] * face;
                }
                stretch[a] = extent > 0 ? Math.Max(0.5, (extent + gaps) / extent) : 1.0;
            }
            for (int a = 0; a < 3; a++) grow[k * 3 + a] = (float)(stretch[(a + 1) % 3] * stretch[(a + 2) % 3]);
            volume[k] = cells + volumeGap;
        }
        foreach (var (k, d, f, material, area) in met)
        {
            var surfaces = linings[k].Surfaces[f];
            surfaces[material] = surfaces.GetValueOrDefault(material) + area * grow[k * 3 + d / 2];
        }
        // What leaves or meets by cell faces over a slanted plane is counted by its staircase, not its area: an opening's
        // faces over its true normal's L1 length (as the surfaces' are), and where no opening says which way the plane
        // lies (open sky, another room's air) over the L1 length the faces' own directions give, a plane's normal being
        // the direction of its faces' counts. A patch is the faces of one room and kind that touch.
        var weight = scratch.Weight(openings.Count);
        {
            var parent = scratch.Parent(openings.Count);
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            var at = scratch.At;
            at.Clear();
            for (int i = 0; i < openings.Count; i++)
            {
                var (k, d, _, meets, which, c) = openings[i];
                if (which > 0) continue;
                at[(k * 2 + (meets ? 1 : 0), d / 2, c % nx, c / nx % ny, c / sz)] = i;
            }
            for (int i = 0; i < openings.Count; i++)
            {
                var (k, _, _, meets, which, c) = openings[i];
                if (which > 0) continue;
                int x = c % nx, y = c / nx % ny, z = c / sz;
                for (int ax = -1; ax <= 1; ax++)
                    for (int ay = -1; ay <= 1; ay++)
                        for (int az = -1; az <= 1; az++)
                            for (int a2 = 0; a2 < 3; a2++)
                                if (at.TryGetValue((k * 2 + (meets ? 1 : 0), a2, x + ax, y + ay, z + az), out int j))
                                    parent[Find(i)] = Find(j);
            }
            var counts = scratch.FaceCounts;
            counts.Clear();
            for (int i = 0; i < openings.Count; i++)
            {
                if (openings[i].Which > 0) continue;
                int root = Find(i), axis = openings[i].Dir / 2;
                counts.TryGetValue(root, out var n);
                counts[root] = n + (axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ);
            }
            // Two open sides meeting at a corner touch too, and their counts read as one plane at 45 degrees, a third
            // short. A plane's faces lie within a cell of it along its normal; where a patch's spread further, its
            // faces are counted each at its own axis, as an axis-aligned side's are.
            var spread = scratch.FaceSpread;
            spread.Clear();
            for (int i = 0; i < openings.Count; i++)
            {
                if (openings[i].Which > 0) continue;
                int root = Find(i), c = openings[i].Cell;
                var where = new Vector3(c % nx, c / nx % ny, c / sz) + 0.5f * dirs[openings[i].Dir];
                float along = Vector3.Dot(where, Vector3.Normalize(counts[root]));
                spread.TryGetValue(root, out var sum);
                spread[root] = sum + new Vector3(1f, along, along * along);
            }
            for (int i = 0; i < openings.Count; i++)
            {
                if (openings[i].Which > 0)
                {
                    var n = raster.OpeningNormal(openings[i].Which);
                    float l1 = MathF.Abs(n.X) + MathF.Abs(n.Y) + MathF.Abs(n.Z);
                    weight[i] = l1 > 1f ? 1f / l1 : 1f;
                }
                else
                {
                    int root = Find(i);
                    var n = counts[root];
                    var sums = spread[root];
                    float mean = sums.Y / sums.X, flat = sums.Z / sums.X - mean * mean;
                    float l1 = n.X + n.Y + n.Z;
                    weight[i] = l1 > 0f && flat <= 1f ? n.Length() / l1 : 1f;
                }
            }
        }
        for (int i = 0; i < openings.Count; i++)
        {
            var (k, d, f, meets, _, _) = openings[i];
            if (meets) linings[k].Meets[f] += face * weight[i] * grow[k * 3 + d / 2];
            else linings[k].Open[f] += face * weight[i] * grow[k * 3 + d / 2];
        }
        for (int k = 0; k < rc; k++)
        {
            var room = rooms[seeds[local[k]].Id];
            // No air under a roof (a walled garden): an outdoor place, not a room to measure.
            if (room.AirCount == 0 || air[k] == 0) continue;
            var lining = linings[k];
            lining.Volume = (float)volume[k];
            lining.Min = lo[k] - new Vector3(Cell * 0.5f);
            lining.Max = hi[k] + new Vector3(Cell * 0.5f);
            room.Lining = lining;
        }
    }

    // ═══ The worker's scratch ═══════════════════════════════════════════════════════════════════

    /// <summary>
    /// One flood worker's scratch: every large array and grid a group is flooded with, kept from group to group and
    /// from flood to flood. A flood rents one for each thread that takes groups and returns it when that thread is
    /// done, so no two floods ever hold the same one; the worker owns it between those calls, and every element it
    /// reads is cleared or filled first. Only arrays the answer does not hold are here: runs, linings and cells are
    /// still made new.
    /// </summary>
    private sealed class Scratch
    {
        public Vector3 Origin;
        private ushort[] _claim = Array.Empty<ushort>();
        private ushort[]? _claimSpare;
        private Solidity[] _state = Array.Empty<Solidity>();
        private Solidity[]? _stateSpare;
        private float[] _covered = Array.Empty<float>(), _open = Array.Empty<float>();
        private float[]? _coveredSpare, _openSpare;
        public readonly List<int> Queue = new(), AtSide = new(), Again = new();
        public readonly Dictionary<int, int> OpeningAt0 = new(), OpeningAt1 = new();
        public readonly HashSet<(int, int, int)> Pages0 = new(), Pages1 = new();
        public readonly HashSet<long> Meets = new(), Touched = new();
        public readonly HashSet<(int Room, int Opening, int X, int Y, int Z)> OpeningCells = new();
        public readonly HashSet<(int Room, int Dir, int X, int Y, int Z)> SkyCells = new();
        private (int X, int Y, int Z)[] _roomLo = Array.Empty<(int, int, int)>(), _roomHi = Array.Empty<(int, int, int)>();
        private int[] _counts = Array.Empty<int>(), _runs = Array.Empty<int>();
        private Matrix4x4[] _inverse = Array.Empty<Matrix4x4>();
        private Lining[] _linings = Array.Empty<Lining>();
        private long[] _air = Array.Empty<long>(), _faces = Array.Empty<long>(), _cast = Array.Empty<long>();
        private Vector3[] _loV = Array.Empty<Vector3>(), _hiV = Array.Empty<Vector3>();
        private double[] _gap = Array.Empty<double>(), _volume = Array.Empty<double>();
        private float[] _grow = Array.Empty<float>(), _weight = Array.Empty<float>();
        private int[] _parent = Array.Empty<int>();
        public readonly Dictionary<(int, int, int, int), Group> Groups = new();
        private readonly Stack<List<int>> _cells = new();
        public readonly List<(int Room, int Dir, int Face, bool Meets, int Which, int Cell)> Openings = new();
        public readonly List<(int Room, int Dir, int Face, string Material, float Area)> Met = new();
        public readonly Dictionary<(int, int, int, int, int), int> At = new();
        public readonly Dictionary<int, Vector3> FaceCounts = new(), FaceSpread = new();

        private static T[] Fit<T>(T[] a, int n) => a.Length >= n ? a : new T[Math.Max(n, a.Length * 2)];

        public ushort[] ClaimFor(int n)
        {
            if (_claim.Length < n) { _claim = new ushort[n]; _claimSpare = null; }
            Array.Clear(_claim, 0, n);
            return _claim;
        }

        /// <summary>The grown block's claim: in place when the array is big enough, else from the spare where it holds
        /// the new block, cleared, with the old kept as the next spare; <paramref name="fresh"/> says which.</summary>
        public ushort[] GrowClaim(int n, int nx, int ny, int nz, int mx, int my, int mz, int g0x, int g0y, int g0z, out bool fresh)
        {
            if (_claim.Length >= n)
            {
                Remap(_claim, nx, ny, nz, mx, my, mz, g0x, g0y, g0z);
                ClearAdded(_claim, nx, ny, nz, mx, my, mz, g0x, g0y, g0z, (ushort)0);
                fresh = false;
                return _claim;
            }
            var next = _claimSpare is { } spare && spare.Length >= n ? spare : new ushort[n];
            _claimSpare = _claim;
            _claim = next;
            Array.Clear(next, 0, n);
            fresh = true;
            return next;
        }

        private static void ClearAdded<T>(T[] a, int nx, int ny, int nz, int mx, int my, int mz,
                                          int g0x, int g0y, int g0z, T fill)
        {
            for (int z = 0; z < mz; z++)
                for (int y = 0; y < my; y++)
                {
                    int row = mx * (y + my * z);
                    if (g0x > 0) Array.Fill(a, fill, row, g0x);
                    if (g0x + nx < mx) Array.Fill(a, fill, row + g0x + nx, mx - g0x - nx);
                }
            for (int z = 0; z < mz; z++)
                for (int y = 0; y < my; y++)
                {
                    if (y >= g0y && y < g0y + ny) continue;
                    Array.Fill(a, fill, mx * (y + my * z) + g0x, nx);
                }
            for (int z = 0; z < mz; z++)
            {
                if (z >= g0z && z < g0z + nz) continue;
                for (int y = g0y; y < g0y + ny; y++) Array.Fill(a, fill, mx * (y + my * z) + g0x, nx);
            }
        }

        /// <summary>Moves the old block's rows to their new indices from the top down: with the new block no smaller
        /// each row's new index is past its old one, so no row reads what a later copy wrote.</summary>
        private static void Remap<T>(T[] a, int nx, int ny, int nz, int mx, int my, int mz, int g0x, int g0y, int g0z)
        {
            for (int z = nz - 1; z >= 0; z--)
                for (int y = ny - 1; y >= 0; y--)
                    a.AsSpan(nx * (y + ny * z), nx).CopyTo(a.AsSpan(g0x + mx * ((y + g0y) + my * (z + g0z)), nx));
        }

        private static void ClearAddedColumns<T>(T[] a, int nx, int nz, int mx, int mz, int g0x, int g0z, T fill)
        {
            for (int z = 0; z < mz; z++)
            {
                int row = mx * z;
                if (g0x > 0) Array.Fill(a, fill, row, g0x);
                if (g0x + nx < mx) Array.Fill(a, fill, row + g0x + nx, mx - g0x - nx);
            }
            for (int z = 0; z < mz; z++)
            {
                if (z >= g0z && z < g0z + nz) continue;
                Array.Fill(a, fill, mx * z + g0x, nx);
            }
        }

        public Solidity[] StateFor(int n)
        {
            if (_state.Length < n) { _state = new Solidity[n]; _stateSpare = null; }
            Array.Clear(_state, 0, n);
            return _state;
        }

        /// <summary>The grown block's cells in place when the array is big enough (the added slab cleared, the old
        /// rows moved to their new indices from the top down), else a new array cleared for the caller to copy into.</summary>
        public Solidity[] GrowState(int n, int nx, int ny, int nz, int mx, int my, int mz, int g0x, int g0y, int g0z, out bool fresh)
        {
            if (_state.Length >= n)
            {
                Remap(_state, nx, ny, nz, mx, my, mz, g0x, g0y, g0z);
                ClearAdded(_state, nx, ny, nz, mx, my, mz, g0x, g0y, g0z, Solidity.Unknown);
                fresh = false;
                return _state;
            }
            var next = _stateSpare is { } spare && spare.Length >= n ? spare : new Solidity[n];
            _stateSpare = _state;
            _state = next;
            Array.Clear(next, 0, n);
            fresh = true;
            return next;
        }

        public float[] CoveredFor(int n)
        {
            _covered = Fit(_covered, n);
            Array.Fill(_covered, float.NaN, 0, n);
            return _covered;
        }

        public float[] GrowCovered(int n, int nx, int nz, int mx, int mz, int g0x, int g0z, out bool fresh)
        {
            if (_covered.Length >= n)
            {
                for (int z = nz - 1; z >= 0; z--) _covered.AsSpan(nx * z, nx).CopyTo(_covered.AsSpan(g0x + mx * (z + g0z), nx));
                ClearAddedColumns(_covered, nx, nz, mx, mz, g0x, g0z, float.NaN);
                fresh = false;
                return _covered;
            }
            var next = _coveredSpare is { } spare && spare.Length >= n ? spare : new float[n];
            _coveredSpare = _covered;
            _covered = next;
            Array.Fill(next, float.NaN, 0, n);
            fresh = true;
            return next;
        }

        public float[] OpenFor(int n)
        {
            _open = Fit(_open, n);
            Array.Clear(_open, 0, n);
            return _open;
        }

        public float[] GrowOpen(int n, int nx, int nz, int mx, int mz, int g0x, int g0z, out bool fresh)
        {
            if (_open.Length >= n)
            {
                for (int z = nz - 1; z >= 0; z--) _open.AsSpan(nx * z, nx).CopyTo(_open.AsSpan(g0x + mx * (z + g0z), nx));
                ClearAddedColumns(_open, nx, nz, mx, mz, g0x, g0z, 0f);
                fresh = false;
                return _open;
            }
            var next = _openSpare is { } spare && spare.Length >= n ? spare : new float[n];
            _openSpare = _open;
            _open = next;
            Array.Clear(next, 0, n);
            fresh = true;
            return next;
        }

        public (int X, int Y, int Z)[] RoomLo(int n)
        {
            _roomLo = Fit(_roomLo, n);
            Array.Fill(_roomLo, (int.MaxValue, int.MaxValue, int.MaxValue), 0, n);
            return _roomLo;
        }

        public (int X, int Y, int Z)[] RoomHi(int n)
        {
            _roomHi = Fit(_roomHi, n);
            Array.Fill(_roomHi, (int.MinValue, int.MinValue, int.MinValue), 0, n);
            return _roomHi;
        }

        public int[] Counts(int n)
        {
            _counts = Fit(_counts, n);
            Array.Clear(_counts, 0, n);
            return _counts;
        }

        /// <summary>How many runs each room's air and walls are, for the lists' made-to-size arrays: the counts beside
        /// these are cells, and a run is many.</summary>
        public int[] RunCounts(int n)
        {
            _runs = Fit(_runs, n);
            Array.Clear(_runs, 0, n);
            return _runs;
        }

        public Matrix4x4[] Inverse(int n) => _inverse = Fit(_inverse, n);

        /// <summary>The answer's Lining objects, one each: the array is the worker's, and cleared so the one before is
        /// not kept alive by this one.</summary>
        public Lining[] Linings(int n)
        {
            _linings = Fit(_linings, n);
            Array.Clear(_linings);
            return _linings;
        }

        public long[] Air(int n) { _air = Fit(_air, n); Array.Clear(_air, 0, n); return _air; }
        public long[] Faces(int n) { _faces = Fit(_faces, n); Array.Clear(_faces, 0, n); return _faces; }
        public long[] Cast(int n) { _cast = Fit(_cast, n); Array.Clear(_cast, 0, n); return _cast; }
        public Vector3[] LoV(int n) => _loV = Fit(_loV, n);
        public Vector3[] HiV(int n) => _hiV = Fit(_hiV, n);
        public double[] Gap(int n) { _gap = Fit(_gap, n); Array.Clear(_gap, 0, n); return _gap; }
        public double[] Volume(int n) { _volume = Fit(_volume, n); Array.Clear(_volume, 0, n); return _volume; }
        public float[] Grow(int n) { _grow = Fit(_grow, n); Array.Clear(_grow, 0, n); return _grow; }
        public float[] Weight(int n) { _weight = Fit(_weight, n); Array.Clear(_weight, 0, n); return _weight; }
        public int[] Parent(int n) { _parent = Fit(_parent, n); Array.Clear(_parent, 0, n); return _parent; }

        /// <summary>Lets go of the last call's per-sample cell lists and empties the table; the lists go back to the
        /// stack to be cleared when one is asked for again.</summary>
        public void ClearGroups()
        {
            foreach (var g in Groups.Values) if (g.Cells != null) _cells.Push(g.Cells);
            Groups.Clear();
        }

        public List<int> CellList()
        {
            var list = _cells.Count > 0 ? _cells.Pop() : new List<int>(4);
            list.Clear();
            return list;
        }

        /// <summary>Drops the spare arrays growth kept: the live ones are what a later flood grows into in place.</summary>
        public void Trim() { _claimSpare = null; _stateSpare = null; _coveredSpare = null; _openSpare = null; }

        /// <summary>What this scratch keeps alive, to bound the pool: its arrays, its lists' rooms, its hash tables'
        /// typical entries.</summary>
        public long Bytes
        {
            get
            {
                long b = 2L * (_claim.Length + (_claimSpare?.Length ?? 0))
                       + _state.Length + (_stateSpare?.Length ?? 0)
                       + 4L * (_covered.Length + (_coveredSpare?.Length ?? 0) + _open.Length + (_openSpare?.Length ?? 0))
                       + 4L * (Queue.Capacity + AtSide.Capacity + Again.Capacity)
                       + 24L * (Meets.Count + Touched.Count + OpeningCells.Count + SkyCells.Count)
                       + 24L * (_roomLo.Length + _roomHi.Length)
                       + 4L * (_counts.Length + _runs.Length) + 64L * _inverse.Length + 8L * _linings.Length
                       + 8L * (_air.Length + _faces.Length + _cast.Length)
                       + 12L * (_loV.Length + _hiV.Length) + 8L * (_gap.Length + _volume.Length)
                       + 4L * (_grow.Length + _weight.Length + _parent.Length)
                       + 32L * (Groups.Count + Openings.Capacity + Met.Capacity)
                       + 64L * (At.Count + FaceCounts.Count + FaceSpread.Count);
                foreach (var list in _cells) b += 4L * list.Capacity;
                return b;
            }
        }
    }

    /// <summary>The floods' kept scratch, one per worker between floods. A different origin (another map's grid)
    /// drops what is idle: the big arrays are worth keeping for this map's changes, not for every map a server holds.
    /// The lock is only taken when a flood's thread starts and ends, never while a sound is placed.</summary>
    private sealed class ScratchPool
    {
        public static readonly ScratchPool Shared = new();
        private const int MaxIdle = 12;
        private const long KeepBytes = 1024L << 20;
        private readonly object Lock = new();
        private readonly Stack<Scratch> Idle = new();
        private long _bytes;
        private Vector3 _origin;
        private bool _originSet;

        public Scratch Rent(Vector3 origin)
        {
            lock (Lock)
            {
                if (!_originSet || origin != _origin) { Idle.Clear(); _bytes = 0; _origin = origin; _originSet = true; }
                if (Idle.Count > 0) { var s = Idle.Pop(); _bytes -= s.Bytes; s.Origin = origin; return s; }
            }
            return new Scratch { Origin = origin };
        }

        public void Return(Scratch scratch)
        {
            lock (Lock)
            {
                if (!_originSet || scratch.Origin != _origin) return;
                scratch.Trim();
                long bytes = scratch.Bytes;
                if (Idle.Count >= MaxIdle || _bytes + bytes > KeepBytes) return;   // too much to hold: the collector has it
                Idle.Push(scratch);
                _bytes += bytes;
            }
        }
    }

    // ═══ Which cells the solids fill ════════════════════════════════════════════════════════════

    private enum Solidity : byte { Unknown, Free, Solid, Opening }


    /// <summary>A dense block of cells, x fastest; what fills each worked out a page at a time as the flood asks.</summary>
    private sealed class Block
    {
        public int Lx, Ly, Lz;
        public readonly int Nx, Ny, Nz;
        public Solidity[] State;
        /// <summary>A block whose cells are the caller's, cleared: a flood's are the worker's scratch, a page's its
        /// own for the whole flood.</summary>
        public Block(int lx, int ly, int lz, int nx, int ny, int nz, Solidity[] state)
        {
            (Lx, Ly, Lz, Nx, Ny, Nz) = (lx, ly, lz, nx, ny, nz);
            State = state;
        }

        public Block(int lx, int ly, int lz, int nx, int ny, int nz) : this(lx, ly, lz, nx, ny, nz, new Solidity[nx * ny * nz]) { }

        /// <summary>The same page's cells at another corner, for the page worker's one block.</summary>
        public void Set(int lx, int ly, int lz, Solidity[] state) { Lx = lx; Ly = ly; Lz = lz; State = state; }
    }

    /// <summary>
    /// Fills a block's cells from the solids, a page of it at a time. A box is solid where a cell's middle is in it,
    /// a box thinner than a cell along one of its axes taken as thick as a 6-connected flood needs to be stopped by
    /// it whatever its angle to the grid (a digital plane's least thickness: a cell times the largest component of
    /// the axis), and, where that axis is at an angle to the grid, as much longer along its others (so two thin walls
    /// meeting at a corner meet in cells); a shape where its convex pieces, each face put out by half that thickness, hold the cell's middle;
    /// the ground where it holds the cell's middle.
    /// </summary>
    /// <summary>
    /// What fills the cells of one flood, a page (8 cells a side, on the map's grid) at a time, each page worked out once
    /// whichever block asks for it first and kept for the rest of the flood (a block that grows floods again over pages
    /// already known), and the height of the highest surface over each column.
    /// </summary>
    private sealed class PageStore
    {
        public const int Page = 8;
        public readonly TriangleWorld World;
        public readonly GeometryLayers Layers;
        public readonly Vector3 Origin;
        public readonly BarrierIndex Bars;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<(int, int, int), (Solidity[] State, Dictionary<int, int> Openings)> _pages = new();
        /// <summary>Each shape's convex pieces once asked, from the corner of the 64 m square it is asked in.</summary>
        public readonly System.Collections.Concurrent.ConcurrentDictionary<(SolidRef, int, int, int), PageRaster.Piece[]?> Pieces = new();

        /// <summary>The highest cell anything reaches: over it is the sky.</summary>
        private readonly int _topCell;

        // The store of the last flood, kept while the same geometry, origin and openings flood again (the client's
        // near rooms, then all; the same city on the next load): its pages are what the flood asks for by the billion.
        private static readonly object Shared = new();
        private static PageStore? _kept;
        private int _refs;
        // What the store was made from, to tell the same geometry: every instance's shape, owner and place, and the
        // openings, compared exactly (a hash could say the same of two different maps).
        private readonly ulong[] _piece;
        private readonly int[] _owner;
        private readonly Vector3[] _place;
        private readonly Quaternion[] _turn;
        private readonly Barrier[] _open;

        /// <summary>Pages from stores no one uses, an array and its opening cells, to fill for the next store.</summary>
        private static readonly Stack<(Solidity[], Dictionary<int, int>)> PagePool = new();
        private const int PagePoolMax = 200_000;
        private static readonly object PoolGate = new();
        [ThreadStatic] private static Block? _pageBlock;
        [ThreadStatic] private static PageRaster? _pageRaster;
        [ThreadStatic] private static List<Barrier>? _pageNear;

        private PageStore(TriangleWorld world, GeometryLayers layers, Vector3 origin, IReadOnlyList<Barrier> barriers)
        {
            World = world; Layers = layers; Origin = origin; Bars = new BarrierIndex(barriers, origin);
            _make = Make;
            float top = origin.Y;
            var inst = world.Instances;
            _piece = new ulong[inst.Length]; _owner = new int[inst.Length];
            _place = new Vector3[inst.Length]; _turn = new Quaternion[inst.Length];
            for (int i = 0; i < inst.Length; i++)
            {
                _piece[i] = inst[i].Piece.Signature; _owner[i] = inst[i].Owner;
                _place[i] = inst[i].Position; _turn[i] = inst[i].Rotation;
                top = MathF.Max(top, inst[i].Max.Y);
            }
            _open = (Barrier[])Bars.All.Clone();
            foreach (var b in Bars.Bounds) top = MathF.Max(top, b.Max.Y);
            _topCell = (int)MathF.Floor((top - origin.Y) / Cell) + 1;
        }

        /// <summary>The pages of <paramref name="world"/> when the last store was made from the same geometry, else a
        /// new store whose pages the last one's join the pool when no flood still reads them.</summary>
        public static PageStore Acquire(TriangleWorld world, GeometryLayers layers, Vector3 origin, IReadOnlyList<Barrier> barriers)
        {
            PageStore? drop = null, store;
            lock (Shared)
            {
                if (_kept != null && _kept.Matches(world, layers, origin, barriers)) { _kept._refs++; return _kept; }
                var old = _kept;
                store = new PageStore(world, layers, origin, barriers) { _refs = 2 };
                _kept = store;
                if (old != null && --old._refs == 0) drop = old;
            }
            drop?.ReleasePages();
            return store;
        }

        public void Release()
        {
            bool zero;
            lock (Shared) zero = --_refs == 0;
            if (zero) ReleasePages();
        }

        private bool Matches(TriangleWorld world, GeometryLayers layers, Vector3 origin, IReadOnlyList<Barrier> barriers)
        {
            if (Layers != layers || Origin != origin || barriers.Count != _open.Length) return false;
            var inst = world.Instances;
            if (inst.Length != _piece.Length) return false;
            for (int i = 0; i < inst.Length; i++)
                if (inst[i].Piece.Signature != _piece[i] || inst[i].Owner != _owner[i] ||
                    inst[i].Position != _place[i] || inst[i].Rotation != _turn[i]) return false;
            for (int i = 0; i < _open.Length; i++) if (barriers[i] != _open[i]) return false;
            return true;
        }

        private void ReleasePages()
        {
            lock (PoolGate)
            {
                foreach (var (state, openings) in _pages.Values)
                {
                    openings.Clear();
                    if (PagePool.Count < PagePoolMax) PagePool.Push((state, openings));
                }
                _pages.Clear();
                Pieces.Clear();
            }
        }

        // Made once: a lambda here would be a new delegate on every call, and the sky asks for pages by the billion.
        private readonly Func<(int, int, int), (Solidity[], Dictionary<int, int>)> _make;

        public (Solidity[] State, Dictionary<int, int> Openings) Get(int px, int py, int pz) => _pages.GetOrAdd((px, py, pz), _make);

        private (Solidity[], Dictionary<int, int>) Make((int, int, int) k)
        {
            Solidity[] state; Dictionary<int, int> openings;
            lock (PoolGate)
            {
                if (PagePool.Count > 0) (state, openings) = PagePool.Pop();
                else { state = new Solidity[Page * Page * Page]; openings = new Dictionary<int, int>(); }
            }
            var block = _pageBlock ??= new Block(0, 0, 0, Page, Page, Page, state);
            block.Set(k.Item1 * Page, k.Item2 * Page, k.Item3 * Page, state);
            var lo = Origin + new Vector3(block.Lx - 1, block.Ly - 1, block.Lz - 1) * Cell;
            var hi = Origin + new Vector3(block.Lx + Page + 1, block.Ly + Page + 1, block.Lz + Page + 1) * Cell;
            var near = _pageNear ??= new List<Barrier>();
            Bars.Near(lo, hi, near);
            var raster = _pageRaster ??= new PageRaster();
            raster.Reset(this, block, near, openings);
            raster.Rasterise(0, 0, 0);
            return (state, openings);
        }

        /// <summary>Whether the cell at height index <paramref name="y"/> of column (x, z) is under the open sky: nothing
        /// over it within <see cref="SkyReach"/>. What each ray finds is kept for the column (all below the surface it
        /// met is covered; all above a point found open is open), so a column is asked once or twice.</summary>
        public bool Sky(int x, int y, int z, out float coveredTo)
        {
            float h = Origin.Y + (y + 0.5f) * Cell;
            // Up the column's cells, through the pages, to the first that is solid (or an opening's), or past everything.
            coveredTo = float.NegativeInfinity;
            bool covered = false;
            static int Floor(int a) => a >= 0 ? a / Page : -((-a + Page - 1) / Page);
            int px = Floor(x), pz = Floor(z), ix = x - px * Page, iz = z - pz * Page;
            for (int yy = y + 1; yy <= _topCell && !covered; )
            {
                int py = Floor(yy);
                var (state, _) = Get(px, py, pz);
                for (int iy = yy - py * Page; iy < Page && yy <= _topCell; iy++, yy++)
                {
                    var st = state[ix + Page * (iy + Page * iz)];
                    if (st is Solidity.Solid or Solidity.Opening) { covered = true; coveredTo = Origin.Y + yy * Cell; break; }
                }
            }
            return !covered;
        }
    }

    /// <summary>A block's cells as the store has them: each page copied in the first time a cell of it is asked.</summary>
    private sealed class Raster
    {
        private const int Page = PageStore.Page;
        private readonly PageStore _store;
        private readonly Block _b;
        private readonly Dictionary<int, int> _openingAt = new();
        private readonly HashSet<(int, int, int)> _done = new();

        public Raster(PageStore store, Block block) { _store = store; _b = block; _openingAt = new(); _done = new(); }

        public Raster(PageStore store, Block block, Scratch scratch)
        {
            _store = store; _b = block;
            _openingAt = scratch.OpeningAt0; _openingAt.Clear();
            _done = scratch.Pages0; _done.Clear();
        }

        /// <summary>The view of a block grown from <paramref name="was"/>'s (old sizes nx, ny; moved by g0): the pages it
        /// had copied in are in the new block already, their openings moved with them; a page is copied in whole again
        /// the first time a cell of it the old block did not hold is asked.</summary>
        public Raster(PageStore store, Block block, Raster was, int nx, int ny, int g0x, int g0y, int g0z, Scratch scratch)
        {
            _store = store; _b = block;
            bool second = ReferenceEquals(was._openingAt, scratch.OpeningAt0);
            _openingAt = second ? scratch.OpeningAt1 : scratch.OpeningAt0;
            _done = second ? scratch.Pages1 : scratch.Pages0;
            _openingAt.Clear(); _done.Clear();
            foreach (var (i, id) in was._openingAt)
            {
                int x = i % nx, y = i / nx % ny, z = i / (nx * ny);
                _openingAt[(x + g0x) + block.Nx * ((y + g0y) + block.Ny * (z + g0z))] = id;
            }
        }

        public bool Blocked(int i)
        {
            var s = _b.State[i];
            if (s == Solidity.Unknown)
            {
                int x = i % _b.Nx, y = i / _b.Nx % _b.Ny, z = i / (_b.Nx * _b.Ny);
                Load(_b.Lx + x, _b.Ly + y, _b.Lz + z);
                s = _b.State[i];
            }
            return s == Solidity.Solid || s == Solidity.Opening;
        }

        private static int Floor(int a) => a >= 0 ? a / Page : -((-a + Page - 1) / Page);

        private void Load(int gx, int gy, int gz)
        {
            var key = (Floor(gx), Floor(gy), Floor(gz));
            if (!_done.Add(key)) return;
            var (state, openings) = _store.Get(key.Item1, key.Item2, key.Item3);
            int ox = key.Item1 * Page, oy = key.Item2 * Page, oz = key.Item3 * Page;
            for (int z = 0; z < Page; z++)
            {
                int bz = oz + z - _b.Lz;
                if ((uint)bz >= (uint)_b.Nz) continue;
                for (int y = 0; y < Page; y++)
                {
                    int by = oy + y - _b.Ly;
                    if ((uint)by >= (uint)_b.Ny) continue;
                    for (int x = 0; x < Page; x++)
                    {
                        int bx = ox + x - _b.Lx;
                        if ((uint)bx >= (uint)_b.Nx) continue;
                        int pi = x + Page * (y + Page * z), bi = bx + _b.Nx * (by + _b.Ny * bz);
                        _b.State[bi] = state[pi];
                        if (state[pi] == Solidity.Opening && openings.TryGetValue(pi, out int id)) _openingAt[bi] = id;
                    }
                }
            }
        }

        /// <summary>Whether the opening of this id opens to the outdoors.</summary>
        public bool OpensOutdoors(int id) => _store.Bars.Outdoors(id);

        /// <summary>The opening's normal, to correct the cells' staircase over it to its true area.</summary>
        public Vector3 OpeningNormal(int id) => _store.Bars.Normal(id);

        /// <summary>Whether a cell is an opening's (the flood stops there, but it is not a surface), and whose.</summary>
        public bool IsOpening(int i, out int id)
        {
            id = 0;
            Blocked(i);
            return _b.State[i] == Solidity.Opening && _openingAt.TryGetValue(i, out id);
        }
    }

    private sealed class PageRaster
    {
        private const int Page = PageStore.Page;
        private PageStore _store = null!;
        private TriangleWorld _world = null!;
        private GeometryLayers _layers;
        private Block _b = null!;
        /// <summary>The page's corner: what cells and boxes are worked from (near, so a far map keeps its precision).</summary>
        private Vector3 _base;
        /// <summary>The corner of the 64 m square the page is in: what shapes' planes are worked from, shared by its pages.</summary>
        private Vector3 _pieceBase;
        private (int, int, int) _square;
        private readonly List<SolidRef> _refs = new();
        // Scratch for a shape's planes and corners, one pair a thread: a page is 8 cells a side, and the floods make
        // millions of them, so a pair each was gigabytes.
        [ThreadStatic] private static Vector4[]? _planes;
        [ThreadStatic] private static Vector3[]? _corners;

        public readonly record struct Piece(Vector4[] Planes, Vector3 Lo, Vector3 Hi);

        /// <summary>The openings over the page, and which one each opening cell is.</summary>
        private IReadOnlyList<Barrier> _barriers = null!;
        public Dictionary<int, int> OpeningAt = null!;

        /// <summary>One page's work on this thread's raster: its arrays are the page's, from the store's pool.</summary>
        public void Reset(PageStore store, Block block, IReadOnlyList<Barrier> barriers, Dictionary<int, int> openings)
        {
            _store = store; _world = store.World; _layers = store.Layers; _b = block;
            _barriers = barriers; OpeningAt = openings; openings.Clear();
            _base = store.Origin + new Vector3(block.Lx, block.Ly, block.Lz) * Cell;
            const int square = 256;
            static int Sq(int a) => a >= 0 ? a / square : -((-a + square - 1) / square);
            _square = (Sq(block.Lx), Sq(block.Ly), Sq(block.Lz));
            _pieceBase = store.Origin + new Vector3(_square.Item1, _square.Item2, _square.Item3) * (square * Cell);
        }

        public void Rasterise(int px, int py, int pz)
        {
            int ex = Math.Min(px + Page, _b.Nx), ey = Math.Min(py + Page, _b.Ny), ez = Math.Min(pz + Page, _b.Nz);
            for (int z = pz; z < ez; z++)
                for (int y = py; y < ey; y++)
                    for (int x = px; x < ex; x++)
                        _b.State[x + _b.Nx * (y + _b.Ny * z)] = Solidity.Free;
            var lo = _base + new Vector3(px - 1, py - 1, pz - 1) * Cell;
            var hi = _base + new Vector3(ex + 1, ey + 1, ez + 1) * Cell;
            _refs.Clear();
            var all = new AcceptAll();
            _world.Overlapping(lo, hi, _layers, ref all, _refs);
            var page = (Lo: (X: px, Y: py, Z: pz), Hi: (X: ex - 1, Y: ey - 1, Z: ez - 1));
            foreach (var r in _refs)
            {
                var (centre, size, rot) = _world.BoxOf(r);
                bool terrain = size.X <= 0f || size.Y <= 0f || size.Z <= 0f;
                if (terrain || _world.ShapeOf(r) != null)
                {
                    var key = (r, _square.Item1, _square.Item2, _square.Item3);
                    if (!_store.Pieces.TryGetValue(key, out var pieces)) _store.Pieces[key] = pieces = PiecesOf(r, thicken: !terrain);
                    // A shape with no planes to ask is taken as its box.
                    if (pieces != null) { foreach (var piece in pieces) Fill(piece, page); continue; }
                    if (terrain) continue;
                }
                Mark(centre - _base, size, rot, page, Solidity.Solid);
            }
            // The openings, in what the solids left free, a cell wider and taller than they are: where an opening's
            // side meets its jamb at an angle to the grid, a cell between the two would let the flood round it, and
            // into the jamb it changes nothing (a solid's cell stays the solid's).
            foreach (var b in _barriers)
                Mark(b.Centre - _base, b.Size + new Vector3(2f * Cell, 2f * Cell, 0f), b.Rotation, page, Solidity.Opening, b.Id);
        }

        /// <summary>The cells of the page whose middles lie in [lo, hi] (from the block's corner).</summary>
        private static bool Range(Vector3 lo, Vector3 hi, ((int X, int Y, int Z) Lo, (int X, int Y, int Z) Hi) page,
                                  out int x0, out int x1, out int y0, out int y1, out int z0, out int z1)
        {
            x0 = Math.Max(page.Lo.X, (int)MathF.Ceiling(lo.X / Cell - 0.5f)); x1 = Math.Min(page.Hi.X, (int)MathF.Floor(hi.X / Cell - 0.5f));
            y0 = Math.Max(page.Lo.Y, (int)MathF.Ceiling(lo.Y / Cell - 0.5f)); y1 = Math.Min(page.Hi.Y, (int)MathF.Floor(hi.Y / Cell - 0.5f));
            z0 = Math.Max(page.Lo.Z, (int)MathF.Ceiling(lo.Z / Cell - 0.5f)); z1 = Math.Min(page.Hi.Z, (int)MathF.Floor(hi.Z / Cell - 0.5f));
            return x0 <= x1 && y0 <= y1 && z0 <= z1;
        }

        /// <summary>The cells of the page a box holds, made <paramref name="what"/>: a solid's over anything, an
        /// opening's only where nothing solid is.</summary>
        private void Mark(Vector3 centre, Vector3 size, Quaternion rot, ((int X, int Y, int Z) Lo, (int X, int Y, int Z) Hi) page,
                          Solidity what, int opening = 0)
        {
            rot = rot.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(rot);
            var inv = Quaternion.Conjugate(rot);
            var half = size * 0.5f;
            static float Largest(Vector3 axis) => MathF.Max(MathF.Abs(axis.X), MathF.Max(MathF.Abs(axis.Y), MathF.Abs(axis.Z)));
            Vector3 ax = Vector3.Transform(Vector3.UnitX, rot), ay = Vector3.Transform(Vector3.UnitY, rot), az = Vector3.Transform(Vector3.UnitZ, rot);
            var grown = Vector3.Max(half, new Vector3(Largest(ax), Largest(ay), Largest(az)) * (Cell * 0.5f) + new Vector3(1e-4f));
            if (what == Solidity.Solid)
            {
                // A solid grown through a thin side at an angle to the grid is grown along its others by as much: two
                // such meeting at a corner (a timber house's 12 cm walls at 45 degrees to the grid) left a corner less
                // than a cell across between their grown faces, and a flood got out of it. Square to the grid, a thin
                // side's growth closes every corner as it is, and nothing else moves.
                float pad = 0f;
                if (grown.X > half.X && Largest(ax) < 0.999f) pad = MathF.Max(pad, grown.X - half.X);
                if (grown.Y > half.Y && Largest(ay) < 0.999f) pad = MathF.Max(pad, grown.Y - half.Y);
                if (grown.Z > half.Z && Largest(az) < 0.999f) pad = MathF.Max(pad, grown.Z - half.Z);
                if (pad > 0f)
                    grown = new Vector3(grown.X > half.X ? grown.X : grown.X + pad, grown.Y > half.Y ? grown.Y : grown.Y + pad,
                                        grown.Z > half.Z ? grown.Z : grown.Z + pad);
            }
            half = grown;
            var ext = Vector3.Abs(Vector3.Transform(new Vector3(half.X, 0, 0), rot)) + Vector3.Abs(Vector3.Transform(new Vector3(0, half.Y, 0), rot))
                      + Vector3.Abs(Vector3.Transform(new Vector3(0, 0, half.Z), rot));
            if (!Range(centre - ext, centre + ext, page, out int x0, out int x1, out int y0, out int y1, out int z0, out int z1)) return;
            for (int z = z0; z <= z1; z++)
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int i = x + _b.Nx * (y + _b.Ny * z);
                        if (_b.State[i] == Solidity.Solid || (what == Solidity.Opening && _b.State[i] == Solidity.Opening)) continue;
                        var p = new Vector3((x + 0.5f) * Cell, (y + 0.5f) * Cell, (z + 0.5f) * Cell);
                        var l = Vector3.Abs(Vector3.Transform(p - centre, inv));
                        if (l.X > half.X || l.Y > half.Y || l.Z > half.Z) continue;
                        if (what == Solidity.Solid && _b.State[i] == Solidity.Opening) OpeningAt.Remove(i);
                        _b.State[i] = what;
                        if (what == Solidity.Opening) OpeningAt[i] = opening;
                    }
        }

        /// <summary>A shape's convex pieces, each face out by a digital plane's half thickness for its angle and each
        /// piece within its bounds grown by half a cell: a roof's eave, a wedge thinning to nothing, still stops a
        /// flood. The ground's prisms as they are: the ground is never thin.</summary>
        private Piece[]? PiecesOf(SolidRef r, bool thicken)
        {
            int parts = _world.PartCountOf(r);
            int need = _world.TriangleCountOf(r) + 8;
            if (_planes == null || _planes.Length < need) _planes = new Vector4[Math.Max(64, need)];
            if (_corners == null || _corners.Length < 3 * need) _corners = new Vector3[Math.Max(192, 3 * need)];
            var list = new List<Piece>(Math.Max(1, parts));
            for (int part = 0; part < Math.Max(1, parts); part++)
            {
                int count = parts == 0 ? _world.PlanesOf(r, _pieceBase, _planes) : _world.PartPlanesOf(r, part, _pieceBase, _planes);
                if (count == 0) continue;
                int tris = parts == 0 ? _world.TrianglesOf(r, _pieceBase, _corners) : _world.PartTrianglesOf(r, part, _pieceBase, _corners);
                var lo = new Vector3(float.MaxValue); var hi = new Vector3(float.MinValue);
                for (int k = 0; k < 3 * tris; k++) { lo = Vector3.Min(lo, _corners[k]); hi = Vector3.Max(hi, _corners[k]); }
                var planes = _planes.AsSpan(0, count).ToArray();
                if (thicken)
                {
                    lo -= new Vector3(Cell * 0.5f); hi += new Vector3(Cell * 0.5f);
                    for (int k = 0; k < count; k++)
                    {
                        var q = planes[k];
                        float len = MathF.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z);
                        if (len < 1e-12f) continue;
                        float most = MathF.Max(MathF.Abs(q.X), MathF.Max(MathF.Abs(q.Y), MathF.Abs(q.Z))) / len;
                        planes[k] = new Vector4(q.X, q.Y, q.Z, q.W + len * (most * Cell * 0.5f + 1e-4f));
                    }
                }
                list.Add(new Piece(planes, lo, hi));
            }
            return list.Count > 0 ? list.ToArray() : null;
        }

        private void Fill(in Piece piece, ((int X, int Y, int Z) Lo, (int X, int Y, int Z) Hi) page)
        {
            // The piece is from the square's corner; the cells from the page's.
            var off = _base - _pieceBase;
            if (!Range(piece.Lo - off, piece.Hi - off, page, out int x0, out int x1, out int y0, out int y1, out int z0, out int z1)) return;
            var planes = piece.Planes;
            for (int z = z0; z <= z1; z++)
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int i = x + _b.Nx * (y + _b.Ny * z);
                        if (_b.State[i] == Solidity.Solid) continue;
                        if (Holds(planes, new Vector3((x + 0.5f) * Cell, (y + 0.5f) * Cell, (z + 0.5f) * Cell) + off)) _b.State[i] = Solidity.Solid;
                    }
        }

        private static bool Holds(Vector4[] planes, Vector3 p)
        {
            foreach (var q in planes)
                if (q.X * p.X + q.Y * p.Y + q.Z * p.Z - q.W > TriangleWorld.InsideSlack) return false;
            return true;
        }
    }
}
