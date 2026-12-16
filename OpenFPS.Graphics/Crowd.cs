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
        var hidden = HiddenBase(wanted);
        WorldPicture.Ready ready;
        if (wanted.Length == 0)
            ready = WorldPicture.Ready.OfSkinned(cut, normals, Human.Materials, boneIndices, boneWeights,
                                                 Human.BoneCount, Human.BoneParts.ToArray()).Dressed(dress);
        else
            ready = DressedWithGarments(cut, normals, boneIndices, boneWeights, 0, HiddenDrawn(cut, hidden), wanted, standing, dress);
        if (levels is not { Count: > 0 }) return new Body(shape, ready, person, human.PartJoints(), Outfit: outfit);
        var reduced = new WorldPicture.Ready[levels.Count];
        var triangles = new int[levels.Count];
        for (int i = 0; i < levels.Count; i++)
        {
            var (s, n, bi, bw) = PeopleLod.DrawnSkinned(standing, levels[i]);
            var levelCut = Wardrobe.Recut(s, bi, bw, outfit.Cut);
            // Garments are drawn at LOD 0 and LOD 1 only; at LOD 2 and beyond the shell stands in as before.
            if (i == 0 && wanted.Length > 0)
                reduced[i] = DressedWithGarments(levelCut, n, bi, bw, 1, HiddenLevel(levels[i], hidden), wanted, standing, dress);
            else
                reduced[i] = WorldPicture.Ready.OfSkinned(levelCut, n, Human.Materials, bi, bw,
                                                          Human.BoneCount, Human.BoneParts.ToArray()).Dressed(dress);
            triangles[i] = levels[i].Triangles;
        }
        return new Body(shape, ready, person, human.PartJoints(), reduced, triangles, levels, outfit);
    }

    private static HashSet<int> HiddenBase(IReadOnlyList<Garments.Garment> wanted)
    {
        var hidden = new HashSet<int>();
        foreach (var g in wanted)
            foreach (int v in g.DeleteBody) hidden.Add(v);
        return hidden;
    }

    // A skin vertex is hidden when delete_verts names it; a cut point along an edge is hidden if either end is.
    // The level's own shape vertices map straight to its kept base vertices.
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

    private static MeshAsset HideTouched(MeshAsset shape, bool[] hidden, byte hideA = 255, byte hideB = 255)
    {
        var indices = shape.Indices;
        var surfaces = shape.TriangleSurface;
        var keep = new List<int>(indices.Length);
        var keepSurface = new List<byte>(surfaces.Length);
        bool changed = false;
        for (int t = 0; t < surfaces.Length; t++)
        {
            int a = indices[t * 3], b = indices[t * 3 + 1], c = indices[t * 3 + 2];
            byte s = surfaces[t];
            if (hidden[a] || hidden[b] || hidden[c] || s == hideA || s == hideB) { changed = true; continue; }
            keep.Add(a); keep.Add(b); keep.Add(c); keepSurface.Add(s);
        }
        return changed
            ? new MeshAsset(shape.Vertices, keep.ToArray(), keepSurface.ToArray(), shape.Closed, shape.Convex)
            : shape;
    }

    private static WorldPicture.Ready DressedWithGarments(MeshAsset cut, Vector3[] normals, int[] boneIndices, float[] boneWeights,
        int lod, bool[] mask, IReadOnlyList<Garments.Garment> wanted, Vector3[] standing, PeopleLook.Dress dress)
    {
        // A coat replaces the shell top and a skirt replaces the shell bottoms; the hood sits over the rain top.
        byte hideTop = wanted.Any(g => g.Kind == Garments.Kind.Coat) ? (byte)Human.Surface.Top : (byte)255;
        byte hideBottoms = wanted.Any(g => g.Kind == Garments.Kind.Skirt) ? (byte)Human.Surface.Bottoms : (byte)255;
        var viewBody = HideTouched(cut, mask, hideTop, hideBottoms);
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
