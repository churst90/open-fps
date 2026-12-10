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
    public sealed record Body(MeshAsset Shape, WorldPicture.Ready Ready, Population.Person Person);

    /// <summary>How many bodies are kept at once.</summary>
    public int Kept { get; init; } = 48;

    /// <summary>Runs a body's making: a niced thread in the game, in place in a test.</summary>
    public Action<Action> Runner { get; init; } = work => OpenFPS.Native.Platform.BackgroundPriority.RunLowered("People", work);

    private readonly Dictionary<int, Body> _made = new();
    // How near each id was when last asked for, this round and the last: the round a body was last wanted.
    private readonly Dictionary<int, (float Distance, long Round)> _asked = new();
    private long _round;
    private Job? _job;

    /// <summary>Bodies made and kept.</summary>
    public int Made => _made.Count;

    /// <summary>
    /// Starts a round of asking: call once a frame, before <see cref="Of"/> for each person in it. The farthest bodies
    /// past the cap are let go, and the nearest wanted last round is started.
    /// </summary>
    public void Round()
    {
        Take();
        foreach (int id in _asked.Where(a => a.Value.Round < _round).Select(a => a.Key).ToList()) _asked.Remove(id);
        if (_made.Count > Kept)
            foreach (int id in _made.Keys.OrderByDescending(Farness).Take(_made.Count - Kept).ToList()) _made.Remove(id);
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

    // Starts the nearest body asked for last round and not yet made.
    private void Start()
    {
        int next = -1;
        float nearest = float.MaxValue;
        foreach (var (id, a) in _asked)
            if (!_made.ContainsKey(id) && a.Distance < nearest) { next = id; nearest = a.Distance; }
        if (next < 0) return;
        // Past the cap, a body farther than every kept one would only be let go again.
        if (_made.Count >= Kept && _made.Keys.All(k => Farness(k) <= nearest)) return;
        var job = _job = new Job(next);
        Runner(job.Run);
    }

    /// <summary>Makes <paramref name="id"/>'s body where it is called: fitted, stood, and its meshes.</summary>
    public static Body Make(int id)
    {
        var person = Population.Of(id);
        var (_, human) = Human.Fit(person);
        var (shape, normals) = Human.Drawn(human.Standing());
        return new Body(shape, WorldPicture.Ready.Of(shape, normals, Human.Materials), person);
    }

    private sealed class Job(int id)
    {
        public readonly int Id = id;
        public Body? Made;
        private volatile bool _done;
        public bool Done => _done;

        public void Run()
        {
            try { Made = Make(Id); }
            catch (Exception) { Made = null; }
            _done = true;
        }
    }
}
