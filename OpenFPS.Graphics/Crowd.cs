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
                      WorldPicture.Ready[]? Reduced = null, int[]? ReducedTriangles = null, IReadOnlyList<PeopleLod.Level>? Levels = null);

    /// <summary>
    /// The reduced levels bodies are made with (docs/GRAPHICS.md, stage 9), asked for on the thread that makes a body, so
    /// the seconds they take to build are never a frame's; null makes bodies at the full skin only.
    /// </summary>
    public Func<IReadOnlyList<PeopleLod.Level>>? LevelSource { get; init; }

    /// <summary>The picture's vertical field of view the level rule projects with, degrees (Scene.Camera's default).</summary>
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
        Take();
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
        if (job.Made is { } made) _made[job.Id] = made;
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
        if (next < 0) return;
        // Past the cap, a body farther than every kept one would only be let go again.
        if (_made.Count >= Kept && Farness(Farthest()) <= nearest) return;
        var job = _job = new Job(next) { Levels = LevelSource };
        Runner(job.Run);
    }

    /// <summary>Makes <paramref name="id"/>'s body where it is called: fitted, stood, and its meshes, with the skeleton
    /// its walk rides.</summary>
    public static Body Make(int id) => Make(id, null);

    /// <summary>The same with the reduced levels made too, when <paramref name="levelSource"/> gives them.</summary>
    public static Body Make(int id, Func<IReadOnlyList<PeopleLod.Level>>? levelSource)
    {
        var person = Population.Of(id);
        var (_, human) = Human.Fit(person);
        var standing = human.Standing();
        var (shape, normals, boneIndices, boneWeights) = Human.DrawnSkinned(standing);
        var ready = WorldPicture.Ready.OfSkinned(shape, normals, Human.Materials, boneIndices, boneWeights,
                                                 Human.BoneCount, Human.BoneParts.ToArray());
        if (levelSource?.Invoke() is not { Count: > 0 } levels) return new Body(shape, ready, person, human.PartJoints());
        var reduced = new WorldPicture.Ready[levels.Count];
        var triangles = new int[levels.Count];
        for (int i = 0; i < levels.Count; i++)
        {
            var (s, n, bi, bw) = PeopleLod.DrawnSkinned(standing, levels[i]);
            reduced[i] = WorldPicture.Ready.OfSkinned(s, n, Human.Materials, bi, bw, Human.BoneCount, Human.BoneParts.ToArray());
            triangles[i] = levels[i].Triangles;
        }
        return new Body(shape, ready, person, human.PartJoints(), reduced, triangles, levels);
    }

    private sealed class Job(int id)
    {
        public readonly int Id = id;
        public Body? Made;
        public Func<IReadOnlyList<PeopleLod.Level>>? Levels;
        private volatile bool _done;
        public bool Done => _done;

        public void Run()
        {
            try { Made = Make(Id, Levels); }
            catch (Exception) { Made = null; }
            _done = true;
        }
    }
}
