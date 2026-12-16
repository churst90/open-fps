using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// People's bodies, each made from its id (docs/GRAPHICS.md, stage 7): the person <see cref="Population"/> draws for it,
/// fitted (<see cref="Human.Fit"/>), stood and made meshes off the caller's thread, one at a time, the nearest asked for
/// first. A fit takes a tenth to four tenths of a second, so a body asked for is drawn as a stand-in until it is made.
///
/// <para>At most <see cref="Kept"/> bodies are kept, the nearest: each is twenty-six thousand triangles, and the city
/// has hundreds of people in sight. The rest are drawn as stand-ins until distance detail (step 7).</para>
/// </summary>
public sealed class Crowd
{
    /// <summary>A body made: its shape, to place and measure it by, and its meshes.</summary>
    public sealed record Body(MeshAsset Shape, WorldPicture.Ready Ready, Population.Person Person, Vector3[]? Joints = null,
                      WorldPicture.Ready[]? Reduced = null, int[]? ReducedTriangles = null, IReadOnlyList<PeopleLod.Level>? Levels = null,
                      Wardrobe.Outfit? Outfit = null);

    /// <summary>
    /// Builds the reduced levels (docs/GRAPHICS.md, stage 9), which takes seconds: run once on <see cref="LevelRunner"/>
    /// from the first <see cref="Round"/>. Until it returns, bodies are made and drawn at the full skin; then every such
    /// body is made again with its levels, in the body queue, and drawn as before until the new one is ready. Null: no levels.
    /// </summary>
    public Func<IReadOnlyList<PeopleLod.Level>>? LevelBuild { get; init; }

    /// <summary>Runs the level build; the body runner unless set (a test sets it to block the build).</summary>
    public Action<Action>? LevelRunner { get; init; }

    private volatile IReadOnlyList<PeopleLod.Level>? _levels;
    private bool _levelsStarted;

    /// <summary>The levels once built, else null.</summary>
    public IReadOnlyList<PeopleLod.Level>? Levels => _levels;

    /// <summary>The picture's vertical field of view the level rule projects with, degrees (Scene.Camera's default; the scope's own field of view does not change the picture's camera, so 60 is right).</summary>
    public const float FovDegrees = 60f;

    /// <summary>Set only by AudioLab to draw every person at the full skin, to cost the levels.</summary>
    public static bool LabFullSkins { get; set; }

    // The level each person was last drawn at, for the rule's dead band.
    private readonly Dictionary<int, int> _chosen = new();

    /// <summary>The level <paramref name="id"/> was last drawn at, 0 for the full skin.</summary>
    public int LevelOf(int id) => _chosen.GetValueOrDefault(id);

    /// <summary>
    /// The meshes to draw <paramref name="id"/>'s <paramref name="body"/> with at <paramref name="distance"/>: the level
    /// <see cref="PeopleLod.ChooseForScreen"/> gives, held across the rule's dead band. The meshes were made with the body,
    /// so a switch builds nothing. The shadow passes cast what the picture draws: the engine gives no shadow texel size here.
    /// </summary>
    public WorldPicture.Ready Draw(int id, Body body, float distance, int pictureHeight)
    {
        if (body.Levels is not { } levels || body.Reduced is not { } reduced || pictureHeight <= 0 || LabFullSkins) return body.Ready;
        int level = PeopleLod.ChooseForScreen(levels, body.Person.Metres, distance, FovDegrees, pictureHeight, _chosen.GetValueOrDefault(id));
        _chosen[id] = level;
        return level == 0 ? body.Ready : reduced[level - 1];
    }

    /// <summary>
    /// The weather people dress for (<see cref="Wardrobe"/>), as the client knows it each frame. A new value is taken
    /// only when the air has moved half a degree, the rain has started or stopped or moved a quarter millimetre an
    /// hour, so a reading that wobbles never changes anyone twice; then each kept person is dressed again: in new
    /// colours at once, and in a new cut (sleeves, legs) when their body is made again, nearest first.
    /// </summary>
    public Wardrobe.Weather Weather
    {
        get => _weather;
        set
        {
            var w = _weather;
            if (MathF.Abs(value.TemperatureC - w.TemperatureC) < 0.5f && (value.RainMmPerHour > 0f) == (w.RainMmPerHour > 0f)
                && MathF.Abs(value.RainMmPerHour - w.RainMmPerHour) < 0.25f) return;
            _weather = value;
            _dirty = true;
        }
    }
    private Wardrobe.Weather _weather = Wardrobe.Weather.Mild;
    private bool _dirty;
    // Made bodies whose cut is not the one the weather asks for.
    private readonly HashSet<int> _stale = new();
    private readonly List<int> _dressing = new();

    // Dresses each kept body for the weather: a new look in the colours the body has, or marks it for making again.
    private void Redress()
    {
        _dirty = false;
        _dressing.Clear();
        _dressing.AddRange(_made.Keys);
        foreach (int id in _dressing)
        {
            var body = _made[id];
            if (body.Outfit is not { } old) continue;
            var outfit = Wardrobe.Of(id, body.Person, _weather);
            if (outfit == old) { _stale.Remove(id); continue; }
            if (outfit.Cut != old.Cut || outfit.GarmentSet != old.GarmentSet) { _stale.Add(id); continue; }
            _stale.Remove(id);
            var dress = PeopleLook.Of(id, outfit);
            _made[id] = body with
            {
                Ready = body.Ready.Dressed(dress),
                Reduced = body.Reduced?.Select(r => r.Dressed(dress)).ToArray(),
                Outfit = outfit,
            };
        }
    }

    /// <summary>How many bodies are kept at once.</summary>
    public int Kept { get => LabKept ?? _kept; init => _kept = value; }
    private readonly int _kept = 48;

    /// <summary>Set only by AudioLab to cost the count (docs/GRAPHICS.md, stage 9).</summary>
    public static int? LabKept { get; set; }

    /// <summary>Runs a body's making: a niced thread in the game, in place in a test.</summary>
    public Action<Action> Runner { get; init; } = work => OpenFPS.Native.Platform.BackgroundPriority.RunLowered("People", work);

    private readonly Dictionary<int, Body> _made = new();
    // How near each id was when last asked for, this round and the last: the round a body was last wanted.
    private readonly Dictionary<int, (float Distance, long Round)> _asked = new();
    private long _round;
    private Job? _job;
    // Reused each round, so a frame makes no garbage here.
    private readonly List<int> _gone = new();

    /// <summary>Bodies made and kept.</summary>
    public int Made => _made.Count;

    /// <summary>
    /// Starts a round of asking: call once a frame, before <see cref="Of"/> for each person in it. The farthest bodies
    /// past the cap are let go, and the nearest wanted last round is started.
    /// </summary>
    public void Round()
    {
        if (!_levelsStarted && LevelBuild is { } build)
        {
            _levelsStarted = true;
            (LevelRunner ?? Runner)(() => { try { _levels = build(); } catch (Exception) { } });
        }
        Take();
        if (_dirty) Redress();
        _gone.Clear();
        foreach (var (id, a) in _asked)
            if (a.Round < _round) _gone.Add(id);
        foreach (int id in _gone) { _asked.Remove(id); _chosen.Remove(id); }
        while (_made.Count > Kept) _made.Remove(Farthest());
        if (_job == null) Start();
        _round++;
    }

    /// <summary>The body for <paramref name="id"/>, <paramref name="distance"/> metres away, or null until it is made.</summary>
    public Body? Of(int id, float distance)
    {
        _asked[id] = (distance, _round);
        Take();
        return _made.GetValueOrDefault(id);
    }

    private void Take()
    {
        if (_job is not { Done: true } job) return;
        _job = null;
        if (job.Made is { } made) { _made[job.Id] = made; _stale.Remove(job.Id); if (job.Weather != _weather) _dirty = true; }
    }

    // How far a body is, as last asked; one not asked for last round is farthest.
    private float Farness(int id) => _asked.TryGetValue(id, out var a) ? a.Distance : float.MaxValue;

    // The kept body farthest away; one not asked for last round is farthest of all.
    private int Farthest()
    {
        int far = -1;
        float most = float.MinValue;
        foreach (int id in _made.Keys)
            if (Farness(id) > most) { far = id; most = Farness(id); }
        return far;
    }

    // Starts the nearest body asked for last round and not yet made.
    private void Start()
    {
        int next = -1;
        float nearest = float.MaxValue;
        foreach (var (id, a) in _asked)
            if (!_made.ContainsKey(id) && a.Distance < nearest) { next = id; nearest = a.Distance; }
        if (next >= 0)
        {
            // Past the cap, a body farther than every kept one would only be let go again.
            if (_made.Count >= Kept && Farness(Farthest()) <= nearest) return;
        }
        else if (_levels != null)
        {
            // Nobody waits for a first body: make again, nearest first, those made before the levels were built.
            foreach (var (id, a) in _asked)
                if (_made.TryGetValue(id, out var old) && old.Reduced == null && a.Distance < nearest) { next = id; nearest = a.Distance; }
        }
        if (next < 0 && _stale.Count > 0)
        {
            // Nobody else waits: a body in the wrong cut for the weather is made again, nearest first.
            foreach (int id in _stale)
                if (_made.ContainsKey(id) && _asked.TryGetValue(id, out var a) && a.Distance < nearest) { next = id; nearest = a.Distance; }
        }
        if (next < 0) return;
        var job = _job = new Job(next) { Levels = _levels, Weather = _weather };
        Runner(job.Run);
    }

    /// <summary>Makes <paramref name="id"/>'s body where it is called: fitted, stood, and its meshes, with the skeleton
    /// its walk rides.</summary>
    public static Body Make(int id) => Make(id, (IReadOnlyList<PeopleLod.Level>?)null);

    /// <summary>The same with the reduced levels made too, when <paramref name="levels"/> are built, on a dry mild day.</summary>
    public static Body Make(int id, IReadOnlyList<PeopleLod.Level>? levels) => Make(id, levels, Wardrobe.Weather.Mild);

    /// <summary>The same dressed for <paramref name="weather"/> (<see cref="Wardrobe"/>): the colours and materials of the
    /// clothes, and the sleeves and legs cut to the garments by which triangles of the skin are cloth.</summary>
    public static Body Make(int id, IReadOnlyList<PeopleLod.Level>? levels, Wardrobe.Weather weather)
    {
        var person = Population.Of(id);
        var outfit = Wardrobe.Of(id, person, weather);
        var dress = PeopleLook.Of(id, outfit);
        var (_, human) = Human.Fit(person);
        var standing = human.Standing();
        var (shape, normals, boneIndices, boneWeights) = Human.DrawnSkinned(standing);
        var wanted = outfit.WantsStep6 ? Garments.For(outfit) : Array.Empty<Garments.Garment>();
        var cut = Wardrobe.Recut(shape, boneIndices, boneWeights, outfit.Cut);
        var hoodDelete = new HashSet<int>();
        foreach (var g in wanted)
            if (g.Kind == Garments.Kind.Hood)
                foreach (int v in g.DeleteBody) hoodDelete.Add(v);
        WorldPicture.Ready ready;
        if (wanted.Length == 0)
            ready = WorldPicture.Ready.OfSkinned(cut, normals, Human.Materials, boneIndices, boneWeights,
                                                 Human.BoneCount, Human.BoneParts.ToArray()).Dressed(dress);
        else
            ready = DressedWithGarments(cut, normals, boneIndices, boneWeights, 0,
                                        hoodDelete.Count > 0 ? HiddenDrawn(cut, hoodDelete) : null, wanted, standing, dress);
        if (levels is not { Count: > 0 }) return new Body(shape, ready, person, human.PartJoints(), Outfit: outfit);
        var reduced = new WorldPicture.Ready[levels.Count];
        var triangles = new int[levels.Count];
        for (int i = 0; i < levels.Count; i++)
        {
            var (s, n, bi, bw) = PeopleLod.DrawnSkinned(standing, levels[i]);
            var levelCut = Wardrobe.Recut(s, bi, bw, outfit.Cut);
            // Garments are drawn at LOD 0 and LOD 1 only; at LOD 2 and beyond the shell stands in as before.
            if (i == 0 && wanted.Length > 0)
                reduced[i] = DressedWithGarments(levelCut, n, bi, bw, 1,
                                                 hoodDelete.Count > 0 ? HiddenLevel(levels[i], hoodDelete) : null, wanted, standing, dress);
            else
                reduced[i] = WorldPicture.Ready.OfSkinned(levelCut, n, Human.Materials, bi, bw,
                                                          Human.BoneCount, Human.BoneParts.ToArray()).Dressed(dress);
            triangles[i] = levels[i].Triangles;
        }
        return new Body(shape, ready, person, human.PartJoints(), reduced, triangles, levels, outfit);
    }

    // The hood keeps its round 2 delete_verts rule: the fitted hood sits inside the ears and scalp, so its authored
    // delete list, not coverage, is what makes it read as a balaclava (round 3 leaves the hood as approved).
    private static bool[] HiddenDrawn(MeshAsset shape, IReadOnlyCollection<int> hidden)
    {
        var d = Human.Data.Value;
        var mask = new bool[shape.Vertices.Length];
        for (int i = 0; i < d.Drawn.Length; i++) mask[i] = hidden.Contains(d.Drawn[i]);
        for (int c = 0; c < d.Cuts.Length; c++)
            mask[d.Drawn.Length + c] = hidden.Contains(d.Cuts[c].A) || hidden.Contains(d.Cuts[c].B);
        return mask;
    }

    private static bool[] HiddenLevel(PeopleLod.Level level, IReadOnlyCollection<int> hidden)
    {
        var mask = new bool[level.Vertices.Length];
        for (int i = 0; i < mask.Length; i++) mask[i] = hidden.Contains(level.Vertices[i]);
        return mask;
    }

    // A body vertex is covered when the garment lies outside it in every direction an eye can see it from without
    // looking up from below the hem. The margin is the skirt waistband's worst fitted poke (6.0 mm along the body
    // normal) plus the two cloth shells (0.7 and 0.9 mm), rounded up: the garment is meant to cover there. A covered
    // vertex that is still drawn (a triangle reaching out of a garment opening) is pulled in by the same margin so it
    // cannot poke back through the cloth; it stays drawn only where an eye can still see it past the garment's edge.
    internal const float CoverMargin = 0.008f;
    // A drawn cloth vertex outside the garment's horizontal silhouette by more than this is in an opening (a sleeve
    // cuff or the shirt above a waistband); within it, near the silhouette, the vertex is a poke or an edge and is
    // pulled inside the margin.
    internal const float CoverSpan = 0.02f;
    private const float CoverCell = 0.08f;
    private static readonly Vector3[] CoverDirs = BuildCoverDirs();

    private static Vector3[] BuildCoverDirs()
    {
        var dirs = new List<Vector3> { Vector3.UnitY, -Vector3.UnitY };
        foreach (float rise in new[] { -1f, 0f, 1f })
            for (int k = 0; k < 16; k++)
            {
                float a = k * MathF.PI / 8f;
                var h = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
                dirs.Add(Vector3.Normalize(new Vector3(h.X, rise, h.Z)));
            }
        return dirs.ToArray();
    }

    // A drawn cloth triangle whose corners sit inside can still bridge a pleat and poke through; hide it when its
    // corners, edge midpoints and centroid are all covered, so the garment behind shows instead.
    private static bool PokesThrough(CoverField field, Vector3[] positions, Vector3[] normals, int a, int b, int c)
    {
        Vector3 pa = positions[a], pb = positions[b], pc = positions[c];
        Vector3 na = normals[a], nb = normals[b], nc = normals[c];
        (Vector3 P, Vector3 N)[] samples =
        {
            ((pa + pb + pc) / 3f, na + nb + nc),
            ((pa + pb) * 0.5f, na + nb), ((pb + pc) * 0.5f, nb + nc), ((pc + pa) * 0.5f, nc + na),
            (pa, na), (pb, nb), (pc, nc),
        };
        foreach (var (p, n) in samples)
        {
            if (n.LengthSquared() < 1e-10f) return false;
            var u = Vector3.Normalize(n);
            if (!field.Covers(p - u * CoverMargin, u)) return false;
        }
        return true;
    }

    private sealed class CoverField
    {
        private readonly List<(Vector3 A, Vector3 B, Vector3 C)> _tris = new();
        private readonly Dictionary<(int, int, int), List<int>> _grid = new();
        private readonly int[] _seen;
        private readonly Vector3 _lo, _hi;
        private readonly float _hem;
        private readonly float _inv = 1f / CoverCell;
        private int _stamp;

        public bool Empty => _tris.Count == 0;

        public CoverField(IReadOnlyList<Garments.Garment> wanted, Vector3[] standing, int lod)
        {
            Vector3 lo = new(1e9f), hi = new(-1e9f);
            foreach (var g in wanted)
            {
                var fitted = g.Fit(standing, lod);
                int[] gt = lod == 0 ? g.Triangles : g.Lod1Triangles;
                for (int t = 0; t + 2 < gt.Length; t += 3)
                {
                    var a = fitted[gt[t]]; var b = fitted[gt[t + 1]]; var c = fitted[gt[t + 2]];
                    _tris.Add((a, b, c));
                    lo = Vector3.Min(lo, Vector3.Min(a, Vector3.Min(b, c)));
                    hi = Vector3.Max(hi, Vector3.Max(a, Vector3.Max(b, c)));
                }
            }
            _seen = new int[_tris.Count];
            _hem = lo.Y;
            _lo = lo - new Vector3(0.12f);
            _hi = hi + new Vector3(0.12f);
            for (int t = 0; t < _tris.Count; t++)
            {
                var (a, b, c) = _tris[t];
                int x0 = (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)) / CoverCell);
                int x1 = (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, c.X)) / CoverCell);
                int y0 = (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) / CoverCell);
                int y1 = (int)MathF.Floor(MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) / CoverCell);
                int z0 = (int)MathF.Floor(MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) / CoverCell);
                int z1 = (int)MathF.Floor(MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) / CoverCell);
                for (int x = x0; x <= x1; x++)
                    for (int y = y0; y <= y1; y++)
                        for (int z = z0; z <= z1; z++)
                        {
                            var key = (x, y, z);
                            if (!_grid.TryGetValue(key, out var list)) _grid[key] = list = new List<int>();
                            list.Add(t);
                        }
            }
        }

        public bool InRange(Vector3 p) => p.X >= _lo.X && p.X <= _hi.X && p.Y >= _lo.Y && p.Y <= _hi.Y && p.Z >= _lo.Z && p.Z <= _hi.Z;

        public bool Covers(Vector3 p, Vector3 n)
        {
            if (p.Y < _hem) return false;
            bool covered = true;
            for (int d = 0; d < CoverDirs.Length && covered; d++)
            {
                var dir = CoverDirs[d];
                if (Vector3.Dot(n, dir) <= 0.5f) continue;
                if (!Blocked(p, dir)) covered = false;
            }
            // The normal ray catches a poke aligned between the sampled directions.
            if (covered && !Blocked(p, n)) covered = false;
            return covered;
        }

        // A view ray that drops below the garment's hem before it can be seen is no side an eye above the hem can
        // see from: the hem bounds what may be hidden. Otherwise the garment must lie in front of the body point.
        private bool Blocked(Vector3 p, Vector3 dir)
        {
            float maxT = 0.85f;
            if (dir.Y < -1e-4f)
            {
                float toHem = (p.Y - _hem) / -dir.Y;
                if (toHem < maxT) maxT = toHem;
            }
            if (maxT <= 0.001f) return true;
            if (RayHits(p, dir, maxT)) return true;
            // It left through the bottom opening before any eye above the hem could see the point.
            return maxT < 0.85f;
        }

        public bool[] Mask(MeshAsset shape, Vector3[] normals)
        {
            var mask = new bool[shape.Vertices.Length];
            for (int i = 0; i < shape.Vertices.Length; i++)
            {
                var p = shape.Vertices[i];
                if (!InRange(p)) continue;
                var n = normals[i];
                if (n.LengthSquared() < 1e-8f) continue;
                n = Vector3.Normalize(n);
                mask[i] = Covers(p - n * CoverMargin, n);
            }
            return mask;
        }

        public bool RayHits(Vector3 origin, Vector3 dir, float maxDistance)
        {
            RaySpan(origin, dir, maxDistance, out float nearest, out _);
            return nearest >= 0f;
        }

        // Outer silhouette radius of the garment at this height and azimuth, from the body's vertical axis.
        public float OuterRadius(Vector3 p)
        {
            float r = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
            if (r < 1e-4f) return -1f;
            RaySpan(new Vector3(0f, p.Y, 0f), new Vector3(p.X / r, 0f, p.Z / r), 0.85f, out _, out float farthest);
            return farthest;
        }

        private void RaySpan(Vector3 origin, Vector3 dir, float maxDistance, out float nearest, out float farthest)
        {
            _stamp++;
            int stamp = _stamp;
            int x = (int)MathF.Floor(origin.X * _inv), y = (int)MathF.Floor(origin.Y * _inv), z = (int)MathF.Floor(origin.Z * _inv);
            int stepX = dir.X > 0f ? 1 : dir.X < 0f ? -1 : 0;
            int stepY = dir.Y > 0f ? 1 : dir.Y < 0f ? -1 : 0;
            int stepZ = dir.Z > 0f ? 1 : dir.Z < 0f ? -1 : 0;
            float deltaX = stepX != 0 ? MathF.Abs(1f / (dir.X * _inv)) : float.PositiveInfinity;
            float deltaY = stepY != 0 ? MathF.Abs(1f / (dir.Y * _inv)) : float.PositiveInfinity;
            float deltaZ = stepZ != 0 ? MathF.Abs(1f / (dir.Z * _inv)) : float.PositiveInfinity;
            float nextX = stepX > 0 ? ((x + 1) * CoverCell - origin.X) / dir.X : stepX < 0 ? (x * CoverCell - origin.X) / dir.X : float.PositiveInfinity;
            float nextY = stepY > 0 ? ((y + 1) * CoverCell - origin.Y) / dir.Y : stepY < 0 ? (y * CoverCell - origin.Y) / dir.Y : float.PositiveInfinity;
            float nextZ = stepZ > 0 ? ((z + 1) * CoverCell - origin.Z) / dir.Z : stepZ < 0 ? (z * CoverCell - origin.Z) / dir.Z : float.PositiveInfinity;
            float t = 0f;
            nearest = -1f; farthest = -1f;
            while (t <= maxDistance)
            {
                if (_grid.TryGetValue((x, y, z), out var list))
                    for (int k = 0; k < list.Count; k++)
                    {
                        int ti = list[k];
                        if (_seen[ti] == stamp) continue;
                        _seen[ti] = stamp;
                        var (a, b, c) = _tris[ti];
                        var e1 = b - a; var e2 = c - a;
                        var h = Vector3.Cross(dir, e2);
                        float det = Vector3.Dot(e1, h);
                        if (MathF.Abs(det) < 1e-12f) continue;
                        float f = 1f / det;
                        var s = origin - a;
                        float u = f * Vector3.Dot(s, h);
                        if (u < -1e-6f || u > 1f + 1e-6f) continue;
                        var q = Vector3.Cross(s, e1);
                        float v = f * Vector3.Dot(dir, q);
                        if (v < -1e-6f || u + v > 1f + 1e-6f) continue;
                        float hit = f * Vector3.Dot(e2, q);
                        if (hit > 0.001f && hit <= maxDistance)
                        {
                            if (nearest < 0f || hit < nearest) nearest = hit;
                            if (hit > farthest) farthest = hit;
                        }
                    }
                if (nextX < nextY && nextX < nextZ)
                {
                    t = nextX; nextX += deltaX; x += stepX;
                }
                else if (nextY < nextZ)
                {
                    t = nextY; nextY += deltaY; y += stepY;
                }
                else
                {
                    t = nextZ; nextZ += deltaZ; z += stepZ;
                }
                if (float.IsPositiveInfinity(t)) break;
            }
        }
    }

    internal static bool[] CoveredMask(MeshAsset cut, Vector3[] normals, IReadOnlyList<Garments.Garment> wanted, Vector3[] standing, int lod)
    {
        var coveredBy = wanted.Where(g => g.Kind != Garments.Kind.Hood).ToArray();
        if (coveredBy.Length == 0) return new bool[cut.Vertices.Length];
        var field = new CoverField(coveredBy, standing, lod);
        return field.Empty ? new bool[cut.Vertices.Length] : field.Mask(cut, normals);
    }

    internal static WorldPicture.Ready DressedWithGarments(MeshAsset cut, Vector3[] normals, int[] boneIndices, float[] boneWeights,
        int lod, bool[]? hoodMask, IReadOnlyList<Garments.Garment> wanted, Vector3[] standing, PeopleLook.Dress dress)
    {
        var coveredBy = wanted.Where(g => g.Kind != Garments.Kind.Hood).ToArray();
        var field = coveredBy.Length > 0 ? new CoverField(coveredBy, standing, lod) : null;
        var covered = field is { Empty: false } ? field.Mask(cut, normals) : new bool[cut.Vertices.Length];
        bool skirt = wanted.Any(g => g.Kind == Garments.Kind.Skirt);
        var indices = cut.Indices;
        var surfaces = cut.TriangleSurface;
        var candidates = new List<(int A, int B, int C, byte S)>(surfaces.Length);
        var usedCloth = new bool[cut.Vertices.Length];
        var nearCloth = new bool[cut.Vertices.Length];
        bool changed = false;
        for (int t = 0; t < surfaces.Length; t++)
        {
            int a = indices[t * 3], b = indices[t * 3 + 1], c = indices[t * 3 + 2];
            byte s = surfaces[t];
            if (hoodMask != null && (hoodMask[a] || hoodMask[b] || hoodMask[c])) { changed = true; continue; }
            if (s <= (byte)Human.Surface.Bottoms && covered[a] && covered[b] && covered[c]) { changed = true; continue; }
            candidates.Add((a, b, c, s));
            bool cloth = s == (byte)Human.Surface.Top || s == (byte)Human.Surface.Bottoms;
            if (cloth) usedCloth[a] = usedCloth[b] = usedCloth[c] = true;
        }
        Vector3[] positions = cut.Vertices;
        if (field is { Empty: false })
        {
            // A still-drawn cloth vertex sitting on or just outside the garment's silhouette (within the coverage
            // margin, e.g. the shirt at the skirt's pleated waistband) is pulled the margin inside it, so a mixed
            // triangle at a garment edge cannot show through the cloth while the visible shirt above the edge stays.
            for (int i = 0; i < usedCloth.Length; i++)
            {
                if (!usedCloth[i]) continue;
                var p = positions[i];
                float r = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
                if (r < 1e-4f) continue;
                float outer = field.OuterRadius(p);
                if (outer < 0f || r <= outer - CoverMargin || r > outer + CoverSpan) continue;
                nearCloth[i] = true;
                float scale = MathF.Max(0f, outer - CoverMargin) / r;
                if (ReferenceEquals(positions, cut.Vertices)) positions = (Vector3[])cut.Vertices.Clone();
                positions[i] = new Vector3(p.X * scale, p.Y, p.Z * scale);
                changed = true;
            }
        }
        var keep = new List<int>(indices.Length);
        var keepSurface = new List<byte>(surfaces.Length);
        foreach (var (a, b, c, s) in candidates)
        {
            bool cloth = s == (byte)Human.Surface.Top || s == (byte)Human.Surface.Bottoms;
            if (cloth && field is { Empty: false } && (nearCloth[a] || nearCloth[b] || nearCloth[c])
                && PokesThrough(field, positions, normals, a, b, c))
            {
                changed = true;
                continue;
            }
            keep.Add(a); keep.Add(b); keep.Add(c);
            // A skirt's bare legs below its hem are skin, not the body's trouser slot.
            keepSurface.Add(skirt && s == (byte)Human.Surface.Bottoms ? (byte)Human.Surface.Skin : s);
        }
        var viewBody = changed || skirt
            ? new MeshAsset(positions, keep.ToArray(), keepSurface.ToArray(), cut.Closed, cut.Convex)
            : cut;
        var bodyParts = WorldPicture.Flat.Indexed(viewBody, normals, Human.Materials, boneIndices, boneWeights, Human.BoneCount);
        var shadowParts = WorldPicture.Flat.Indexed(cut, normals, Human.Materials, boneIndices, boneWeights, Human.BoneCount);
        var parts = new List<WorldPicture.Flat>(bodyParts);
        foreach (var g in wanted)
        {
            var (gs, gn, gb, gw, guv) = g.Mesh(standing, lod);
            parts.AddRange(WorldPicture.Flat.Indexed(gs, gn, Human.Materials, gb, gw, Human.BoneCount, guv, g.UvMetres));
        }
        return WorldPicture.Ready.OfSkinnedParts(parts, Human.BoneCount, Human.BoneParts.ToArray(), shadowParts).Dressed(dress);
    }

    private sealed class Job(int id)
    {
        public readonly int Id = id;
        public Body? Made;
        public IReadOnlyList<PeopleLod.Level>? Levels;
        public Wardrobe.Weather Weather = Wardrobe.Weather.Mild;
        private volatile bool _done;
        public bool Done => _done;

        public void Run()
        {
            try { Made = Make(Id, Levels, Weather); }
            catch (Exception) { Made = null; }
            _done = true;
        }
    }
}
