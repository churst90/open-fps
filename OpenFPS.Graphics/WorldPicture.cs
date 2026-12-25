using System.Diagnostics;
using System.Numerics;
using OpenFPS.Geometry;
using OpenFPS.Materials;

namespace OpenFPS.Graphics;

/// <summary>
/// The world in flat colours (docs/GRAPHICS.md, stage 2): every piece of a <see cref="TriangleWorld"/> as meshes, one
/// for each material in it coloured by the material's <see cref="LightCard"/>, and the moving bodies (people, vehicles)
/// placed where they are. Only on the render thread: it owns the scene's meshes.
///
/// <para>A piece arriving costs its triangles once, sorted off the render thread and handed to Filament under a time
/// budget a frame, so a city streaming in never holds a frame long; a piece that only moves (a door, a lift) is placed
/// again, never rebuilt.</para>
///
/// <para>With <see cref="Textures"/>, a surface whose material has a texture set (<see cref="SurfaceSets"/>) is drawn
/// with it once the set has arrived (stage 4), and in its card's flat colour until then.</para>
///
/// <para>Water is drawn as the bodies it fills, each its own mesh, rippled by what the host raises on it
/// (<see cref="Ripple"/>).</para>
/// </summary>
public sealed partial class WorldPicture
{
    /// <summary>Something that moves, drawn as its shape at its pose. A person's position is their feet.</summary>
    /// <param name="Id">The host's id for it, which keeps its meshes from frame to frame.</param>
    /// <param name="Shape">Its triangles in its own frame; each triangle's surface indexes <paramref name="Materials"/>.</param>
    /// <param name="Paint">The paint its <paramref name="PaintedSurfaces"/> are drawn in, over their material's look; a
    /// surface light passes through is never painted.</param>
    /// <param name="PaintedSurfaces">A bit for each surface index painted (<see cref="Paints.BodyFaces"/> for a body
    /// shell).</param>
    /// <param name="Wheels">Its wheels in its own frame (stage 6), or null for anything without.</param>
    /// <param name="Coats">A livery (a measured body's, stage 6): each coat's paint on its surfaces, the first coat
    /// that covers a surface the one it is drawn in, before <paramref name="Paint"/>.</param>
    /// <param name="Parts">Boxes drawn on it over its shape (stage 6): its lamps' faces, a light bar, a door swung open.</param>
    /// <param name="Rim">Its wheels' rims, spoked and painted; null for plain discs in its panels' material.</param>
    /// <param name="Ready">Its shape's meshes made off the render thread (<see cref="Ready"/>), drawn in place of
    /// <paramref name="Shape"/>'s; null to make them from it.</param>
    /// <param name="Walk">Where its parts are in its stride (stage 7, step 2): one matrix a BodyPlan part, in
    /// <c>PartId</c> order, taking the bind skin to the pose; null for a body standing still.</param>
    /// <param name="Hidden">True for a body nothing shows this frame (stage 9): its meshes are parked out of every view
    /// and shadow pass and nothing else is done for it, and the first frame it is not hidden places it, and sets the walk
    /// it is given, as any body.</param>
    public readonly record struct Body(int Id, MeshAsset Shape, IReadOnlyList<string> Materials, Vector3 Position, Quaternion Rotation,
                                       Paint? Paint = null, uint PaintedSurfaces = 0, IReadOnlyList<Wheel>? Wheels = null,
                                       IReadOnlyList<Coat>? Coats = null, IReadOnlyList<Part>? Parts = null, Rim? Rim = null,
                                       Ready? Ready = null, Walk? Walk = null, bool Hidden = false);

    /// <summary>Where a walking body's parts are: one matrix a BodyPlan part, in BodyPose's part order.</summary>
    public readonly record struct Walk(Matrix4x4[] Parts);

    /// <summary>
    /// A shape's meshes made ahead, on whatever thread makes the shape: each surface its own vertices, with the normals
    /// given, shared between the triangles on them. A person's body is twenty-six thousand triangles; made on the render
    /// thread, as a vehicle's few hundred are, it would hold a frame.
    /// </summary>
    public sealed class Ready
    {
        internal readonly List<Flat> Parts;
        // The bones its meshes are skinned with and which part each rides; zero for a shape not skinned.
        internal readonly int BoneCount;
        internal readonly int[] BonePart;

        // What its person is drawn in (skin and clothes in their own materials), or null for flat card colours.
        internal readonly PeopleLook.Dress? Dress;

        // For a person with fitted garments: the full body's parts, which cast the body's shadow proxy unchanged, while
        // the garments themselves cast none.
        internal readonly List<Flat>? ShadowParts;

        private Ready(List<Flat> parts, int boneCount = 0, int[]? bonePart = null, PeopleLook.Dress? dress = null,
                      List<Flat>? shadowParts = null)
        {
            Parts = parts; BoneCount = boneCount; BonePart = bonePart ?? Array.Empty<int>(); Dress = dress; ShadowParts = shadowParts;
        }

        /// <summary>The same meshes drawn in <paramref name="dress"/>: the skin, top and bottoms of a person
        /// (<see cref="Human.Surface"/>) in the skin and cloth materials, shoes and eyes as they were.</summary>
        public Ready Dressed(PeopleLook.Dress dress) => new(Parts, BoneCount, BonePart, dress, ShadowParts);

        /// <summary>A person's view parts with a separate body shadow proxy (when fitted garments are drawn).</summary>
        internal static Ready OfSkinnedParts(List<Flat> parts, int boneCount, int[] bonePart, List<Flat> shadowParts)
            => new(parts, boneCount, bonePart, null, shadowParts);

        /// <summary><paramref name="shape"/> with a normal at each of its vertices, each surface the material at its
        /// index in <paramref name="materials"/>.</summary>
        public static Ready Of(MeshAsset shape, Vector3[] normals, IReadOnlyList<string> materials)
            => new(Flat.Indexed(shape, normals, materials));

        /// <summary>
        /// The same, skinned: four bone indices and weights at each vertex, in the skeleton's order, and which body
        /// part each bone rides, so a pose's eleven part matrices become the skeleton's bones on the render thread.
        /// </summary>
        public static Ready OfSkinned(MeshAsset shape, Vector3[] normals, IReadOnlyList<string> materials,
                                      int[] boneIndices, float[] boneWeights, int boneCount, int[] bonePart)
            => new(Flat.Indexed(shape, normals, materials, boneIndices, boneWeights, boneCount), boneCount, bonePart);

        /// <summary>The meshes it makes, and their triangles in all.</summary>
        public int Meshes => Parts.Count;
        public int Triangles => Parts.Sum(p => p.Triangles);
    }

    // A piece's meshes and where they were last put. Keyed by the piece itself (pieces are shared between worlds
    // made from one another) and by which copy of it this is, for a piece placed twice.
    private sealed class Drawn
    {
        public int[] Meshes = Array.Empty<int>();
        // Made, though perhaps no meshes: a piece of boundaries alone has nothing to draw.
        public bool Built;
        public Vector3 Position;
        public Quaternion Rotation;
        // Where it is in the world, so a body standing on or against it waits until it is drawn.
        public Vector3 Min, Max;
        public bool Seen;
        // Something that moves (a door leaf), not a tile's still geometry.
        public bool Moves;
        // Who every solid in the piece belongs to, -1 for a tile's still geometry.
        public int Owner;
        // Its groups' shadow proxy casts for it, so its own meshes stay out of the shadow passes.
        public bool StopsCasting;
        // The meshes that cast for it until the proxy does: its opaque surfaces and its own joined shadow, not glass.
        public int[] Casting = Array.Empty<int>();
    }

    private readonly Dictionary<(GeometryPiece Piece, int Copy), Drawn> _pieces = new();
    private readonly Queue<(GeometryPiece Piece, int Copy)> _waiting = new();
    private readonly Dictionary<int, Held> _bodies = new();
    private readonly HashSet<int> _bodiesSeen = new();
    // The wheel shapes made for each tyre size, and the one being made on the niced thread now.
    private readonly Dictionary<(float Radius, float Width, float Rim, RimKind Kind, int Tyres), Wheels.Geometry> _wheelShapes = new();
    private readonly Queue<(float Radius, float Width, float Rim, RimKind Kind, int Tyres)> _wheelWaiting = new();
    private readonly HashSet<(float Radius, float Width, float Rim, RimKind Kind, int Tyres)> _wheelWanted = new();
    private WheelJob? _wheelJob;
    private TriangleWorld? _world;
    private Job? _job;
    // Each set's two textures in the scene, once it has arrived; and the meshes made before their set arrived.
    private readonly Dictionary<string, (int Color, int Normal, SurfaceTextures.Tier Tier)> _sets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<(int Mesh, LightCard Card, SurfaceSet Set)>> _flatUntil = new(StringComparer.Ordinal);
    private readonly List<string> _textureFailures = new();
    // Each body of water drawn, by its mesh; and the trains of waves a ripple is worked out in.
    private readonly Dictionary<int, Water> _waters = new();
    private readonly Vector4[] _trains = new Vector4[Scene.MaxWaves];

    private sealed class Water(Flat body, Drawn? owner)
    {
        public readonly Flat Body = body;
        // The piece it is part of, whose turn decides which way its fetch runs; null for a body moved on its own.
        public readonly Drawn? Owner = owner;
        public Vector4[] Set = Array.Empty<Vector4>();
    }

    // A moving body's meshes: its shape's, and a tyre and a rim for each of its wheels. Kept for as long as it is handed
    // the same shape, or the same meshes made ahead.
    private sealed class Held(object shape)
    {
        public readonly object Shape = shape;
        public int[] Meshes = Array.Empty<int>();
        public WheelMesh[] Wheels = Array.Empty<WheelMesh>();
        public string RimMaterial = "Metal";
        public Rim? Rim;
        public readonly Dictionary<int, PartMesh> Parts = new();
        // Skinned: which body part each of its shape's bones rides, and how many bones.
        public int[] BonePart = Array.Empty<int>();
        public int BoneCount;
        // Its meshes sit where Scene.Park puts them, until a frame shows it.
        public bool Parked;
        // The body's joined shadow, as made for it and as a mesh, which a car's proxy casts in place of.
        public Flat? BodyShadow;
        public int BodyShadowMesh;
        // The car's one joined shadow (docs/GRAPHICS.md stage 9): body and wheels in a skinned mesh, 0 until made.
        public int CarMesh;
        public CarShadowJob? CarJob;
        public Matrix4x4[] CarInverse = Array.Empty<Matrix4x4>();
        public Matrix4x4[] CarBones = Array.Empty<Matrix4x4>();
        public bool Gone, CarFailed;
    }

    // One body's bones, reused a frame at a time on the render thread: no list a frame.
    private readonly Matrix4x4[] _bones = new Matrix4x4[256];

    // Door leaves by neighbourhood (docs/GRAPHICS.md stage 9): each group's shadow is one skinned mesh whose bones
    // are the leaves' poses. The render thread groups, sets bones and installs a finished proxy; a Runner thread only
    // joins triangles for a job and publishes it whole through the job's done flag.
    private sealed class LeafMover
    {
        public required (GeometryPiece Piece, int Copy) Key;
        public int Owner;
        // Its own number while it is in the world, which the grouping sorts and finds it by.
        public int Id;
        // Where it first stood, which keeps its group while it swings.
        public Vector3 Anchor;
        public LeafGroup? Group;
        public int Bone = -1;
        // The inverse of the pose its bone binds it at, in the game's axes.
        public Matrix4x4 BindInverse;
    }

    private sealed class LeafGroup
    {
        public int X, Z, Part;
        public int Generation;
        public List<LeafMover> Members = new();
        // The members' ids, which is what says whether the group still holds the same leaves.
        public int[] Ids = Array.Empty<int>();
        public int Mesh;
        public int Bones;
        public int Triangles;
        public Matrix4x4[] Matrices = Array.Empty<Matrix4x4>();
    }

    private readonly Dictionary<(GeometryPiece Piece, int Copy), LeafMover> _leafMovers = new();
    private readonly Dictionary<int, LeafMover> _leafById = new();
    private int _leafIds;
    private readonly Dictionary<(int X, int Z, int Part), LeafGroup> _leafGroups = new();
    private readonly Queue<LeafGroup> _leafWanted = new();
    private readonly HashSet<LeafGroup> _leafDirty = new();
    private LeafJob? _leafJob;
    private bool _leafSetChanged;
    private int _leafGeneration;

    // A group's joined shadow made off the render thread: the leaves and their bind poses are copied when the job is
    // made, so the job reads nothing the render thread can change, and Done is set only after the mesh is whole.
    private sealed class LeafJob(LeafGroup group, DoorShadows.Leaf[] leaves)
    {
        public readonly LeafGroup Group = group;
        public readonly int Generation = group.Generation;
        private readonly DoorShadows.Leaf[] _leaves = leaves;
        public DoorShadows.Proxy? Made;
        private volatile bool _done;
        public bool Done => _done;

        public void Run()
        {
            try { Made = DoorShadows.Build(_leaves); }
            catch (Exception) { Made = null; }
            _done = true;
        }
    }

    // A part's mesh and what it was made and last glowed as: a lamp switched changes only its glow.
    private sealed class PartMesh(int mesh, Part made)
    {
        public readonly int Mesh = mesh;
        public readonly Part Made = made;
        public Vector3 Glow = made.Glow;
        public float Luminance = float.NaN;
        public bool Seen;
    }

    // The scene's two meshes for one wheel; 0 until its size's shape has been made.
    private readonly record struct WheelMesh(int Tyre, int Rim, int Trim = 0);

    /// <summary>Fills <paramref name="waves"/> with the trains a wind raises over <paramref name="fetchMetres"/> of
    /// water <paramref name="depthMetres"/> deep: each its wavevector in the ground plane (x and z, rad/m), its
    /// amplitude (m, in Z) and its angular frequency (rad/s, in W). Trains left at nought are still.</summary>
    public delegate void RaiseWaves(float fetchMetres, float depthMetres, Span<Vector4> waves);

    /// <summary>Runs a piece's sorting off the render thread: a niced thread in the game, in place in a test.</summary>
    public Action<Action> Runner { get; init; } = work => OpenFPS.Native.Platform.BackgroundPriority.RunLowered("Pictures", work);

    /// <summary>Pieces drawn, and pieces still waiting for their meshes.</summary>
    public int PiecesDrawn => _pieces.Values.Count(d => d.Built);
    public int PiecesWaiting => _pieces.Count - PiecesDrawn;

    /// <summary>The texture sets surfaces are drawn with; null draws every surface in its card's flat colour. One
    /// store for one scene: the store hands each set over once.</summary>
    public SurfaceTextures? Textures { get; init; }

    /// <summary>Since it was made: worlds followed, pieces removed because a world lacked them, pieces new to a
    /// world, and pieces made meshes. Diagnostic: a piece removed and built again is a gap in the picture meanwhile.</summary>
    public long Worlds, PiecesGone, PiecesNew, PiecesBuilt;

    /// <summary>The moving pieces as the leaves' grouping holds them: whose each is, and where it arrived.</summary>
    internal IEnumerable<(int Owner, Vector3 Anchor)> Leaves => _leafMovers.Values.Select(l => (l.Owner, l.Anchor));

    /// <summary>Sets in the scene, and why any could not be drawn with.</summary>
    public int SetsDrawn => _sets.Count;
    public IReadOnlyList<string> TextureFailures => _textureFailures;

    /// <summary>
    /// Brings the scene up to <paramref name="world"/> and <paramref name="bodies"/>: pieces gone are removed, pieces
    /// moved are placed, and new pieces sorted off this thread, one at a time, and made meshes while the budget lasts.
    /// With <paramref name="glide"/>, each body is placed where it is shown <paramref name="progress"/> of the way
    /// through its slide, not where the frame has it.
    /// </summary>
    public void Update(Scene scene, TriangleWorld? world, IReadOnlyList<Body>? bodies, double budgetMs = 4.0,
                       Glide? glide = null, float progress = 1f)
    {
        long t0 = Stopwatch.GetTimestamp();
        if (!ReferenceEquals(world, _world))
        {
            _world = world;
            Interlocked.Increment(ref Worlds);
            Follow(scene, world ?? TriangleWorld.Empty);
        }
        long t1 = Stopwatch.GetTimestamp();
        Build(scene, budgetMs);
        long t2 = Stopwatch.GetTimestamp();
        BuildWheels(bodies ?? Array.Empty<Body>());
        long t3 = Stopwatch.GetTimestamp();
        Move(scene, bodies ?? Array.Empty<Body>(), glide, progress);
        long t4 = Stopwatch.GetTimestamp();
        BuildLeaves(scene);
        Arrive(scene);
        long t5 = Stopwatch.GetTimestamp();
        Spent.Follow += t1 - t0; Spent.Build += t2 - t1; Spent.Wheels += t3 - t2; Spent.Move += t4 - t3; Spent.Rest += t5 - t4;
    }

    /// <summary>
    /// Where <see cref="Update"/>'s time went since <see cref="Spent"/> was last taken, in Stopwatch ticks, so the
    /// client's log can say which part of a slow frame hook it was.
    /// </summary>
    public sealed class UpdateTimes
    {
        public long Follow, Build, Wheels, Move, Rest;
        public string Take(double frames)
        {
            double ms = 1000.0 / Stopwatch.Frequency / Math.Max(1, frames);
            string text = $"world {Follow * ms:F2}, pieces {Build * ms:F2}, wheels {Wheels * ms:F2}, bodies {Move * ms:F2}, leaves and textures {Rest * ms:F2}";
            Follow = Build = Wheels = Move = Rest = 0;
            return text;
        }
    }
    public readonly UpdateTimes Spent = new();

    /// <summary>
    /// Waits until every set asked for has arrived or failed and is uploaded, so a picture taken next is drawn with
    /// them: the camera instrument's, never the game's (it blocks).
    /// </summary>
    public void Settle(Scene scene, double timeoutSeconds = 300)
    {
        if (Textures == null) return;
        var clock = Stopwatch.StartNew();
        while (Textures.Busy && clock.Elapsed.TotalSeconds < timeoutSeconds) Thread.Sleep(10);
        Arrive(scene);
        scene.WaitForTextures();
    }

    // Puts the sets that have arrived into the scene, and draws with them the meshes that were waiting.
    private void Arrive(Scene scene)
    {
        if (Textures == null) return;
        foreach (var ready in Textures.TakeReady())
        {
            if (_sets.ContainsKey(ready.Id)) continue;
            int color = scene.Texture(ready.Color, srgb: true, out string why);
            int normal = color == 0 ? 0 : scene.Texture(ready.Normal, srgb: false, out why);
            if (normal == 0) { _textureFailures.Add($"{ready.Id}: {why}"); continue; }
            _sets[ready.Id] = (color, normal, ready.Tier);
            if (!_flatUntil.Remove(ready.Id, out var waiting)) continue;
            foreach (var (mesh, card, set) in waiting) Pattern(scene, mesh, card, set);
        }
        foreach (string failed in Textures.Failures)
            if (!_textureFailures.Contains(failed)) _textureFailures.Add(failed);
    }

    // Draws a mesh with its set, which has arrived. One repeat is the set's size across, and as high as its picture
    // is tall for its width.
    // Patterns a mesh now if its set is in, else once it arrives; it keeps its flat look until then.
    private void PatternOrWait(Scene scene, int mesh, LightCard card, SurfaceSet set)
    {
        if (_sets.ContainsKey(set.Id)) { Pattern(scene, mesh, card, set); return; }
        if (!_flatUntil.TryGetValue(set.Id, out var waiting)) _flatUntil[set.Id] = waiting = new();
        waiting.Add((mesh, card, set));
    }

    private void Pattern(Scene scene, int mesh, LightCard card, SurfaceSet set)
    {
        var (color, normal, tier) = _sets[set.Id];
        var (c, rough, metal) = Look(card);
        var repeat = new Vector2(set.SizeMetres, set.SizeMetres * tier.Height / tier.Width);
        scene.Pattern(mesh, color, normal, c, rough, metal, tier.MeanColor, tier.MeanRoughness, repeat);
    }

    /// <summary>Removes every mesh this made, as when the pictures stop or the map changes.</summary>
    public void Clear(Scene scene)
    {
        foreach (var d in _pieces.Values) Remove(scene, d.Meshes);
        foreach (var b in _bodies.Values) RemoveBody(scene, b);
        foreach (var g in _leafGroups.Values) if (g.Mesh != 0) scene.Remove(g.Mesh);
        _waters.Clear();
        // The sets stay in the scene for whatever is drawn next; the meshes waiting for them are gone.
        _pieces.Clear(); _waiting.Clear(); _bodies.Clear(); _flatUntil.Clear();
        _leafMovers.Clear(); _leafById.Clear(); _leafGroups.Clear(); _leafWanted.Clear(); _leafDirty.Clear();
        _leafJob = null; _leafSetChanged = false;
        _job = null;
        _world = null;
    }

    private void Follow(Scene scene, TriangleWorld world)
    {
        foreach (var d in _pieces.Values) d.Seen = false;
        var copies = new Dictionary<GeometryPiece, int>(ReferenceEqualityComparer.Instance);
        var moverKeys = new HashSet<(GeometryPiece, int)>();
        foreach (ref readonly var inst in world.Instances)
        {
            if (inst.Piece.IsEmpty) continue;
            // Alike doors share a piece, and the world streams them in and out as the eye moves, so a mover is known
            // by its owner: a count of copies would hand one door's leaf, and its shadow's bone, to another door.
            (GeometryPiece Piece, int Copy) key = (inst.Piece, -1 - inst.Owner);
            if (inst.Owner < 0 || !moverKeys.Add(key))
            {
                copies.TryGetValue(inst.Piece, out int copy);
                copies[inst.Piece] = copy + 1;
                key = (inst.Piece, copy);
            }
            if (!_pieces.TryGetValue(key, out var d))
            {
                _pieces[key] = d = new Drawn { Position = inst.Position, Rotation = inst.Rotation, Min = inst.Min, Max = inst.Max,
                                               Moves = inst.Owner >= 0, Owner = inst.Owner };
                _waiting.Enqueue(key);
                Interlocked.Increment(ref PiecesNew);
                if (d.Moves) AddLeaf(key, inst.Owner, inst.Position);
            }
            d.Seen = true;
            if (d.Position != inst.Position || d.Rotation != inst.Rotation)
            {
                d.Position = inst.Position; d.Rotation = inst.Rotation; d.Min = inst.Min; d.Max = inst.Max;
                foreach (int m in d.Meshes) scene.Place(m, d.Position, d.Rotation);
                // Its group's bones follow the leaf; the whole group is set again once, below.
                if (d.Moves && _leafMovers.TryGetValue(key, out var leaf) && leaf.Group is { Mesh: not 0 } group)
                    _leafDirty.Add(group);
            }
        }
        List<(GeometryPiece, int)>? gone = null;
        foreach (var (key, d) in _pieces)
            if (!d.Seen) { Remove(scene, d.Meshes); (gone ??= new()).Add(key); }
        if (gone != null)
        {
            foreach (var key in gone) { _pieces.Remove(key); RemoveLeaf(key); }
            Interlocked.Add(ref PiecesGone, gone.Count);
        }
        if (_leafSetChanged) GroupLeaves(scene);
    }

    // A moving piece joins the leaves' grouping: its anchor keeps it in one group while it swings.
    private void AddLeaf((GeometryPiece Piece, int Copy) key, int owner, Vector3 at)
    {
        var leaf = new LeafMover { Key = key, Owner = owner, Anchor = at, Id = ++_leafIds };
        _leafMovers[key] = leaf;
        _leafById[leaf.Id] = leaf;
        _leafSetChanged = true;
    }

    private void RemoveLeaf((GeometryPiece Piece, int Copy) key)
    {
        if (!_leafMovers.Remove(key, out var leaf)) return;
        _leafById.Remove(leaf.Id);
        _leafSetChanged = true;
    }

    // Puts every moving piece in its cell's chunk, and a chunk made again when its leaves changed. A group whose
    // leaves are gone is taken down first: until its replacement is made, the leaves it had cast on their own.
    private void GroupLeaves(Scene scene)
    {
        _leafSetChanged = false;
        var movers = new List<DoorShadows.Mover>(_leafMovers.Count);
        foreach (var leaf in _leafMovers.Values) movers.Add(new DoorShadows.Mover(leaf.Id, leaf.Anchor));
        var chunks = DoorShadows.Groups(movers);
        var wanted = new HashSet<(int, int, int)>(chunks.Count);
        foreach (var chunk in chunks)
        {
            var at = (chunk.X, chunk.Z, chunk.Part);
            wanted.Add(at);
            if (_leafGroups.TryGetValue(at, out var kept) && Holds(kept, chunk)) continue;
            if (kept != null) Dismantle(scene, kept);
            var group = new LeafGroup { X = chunk.X, Z = chunk.Z, Part = chunk.Part, Ids = chunk.Ids,
                                        Generation = ++_leafGeneration };
            _leafGroups[at] = group;
            foreach (int id in chunk.Ids)
            {
                var leaf = _leafById[id];
                leaf.Group = group;
                group.Members.Add(leaf);
            }
            _leafWanted.Enqueue(group);
        }
        List<(int, int, int)>? gone = null;
        foreach (var (at, group) in _leafGroups)
            if (!wanted.Contains(at)) (gone ??= new()).Add(at);
        if (gone != null) foreach (var at in gone) Dismantle(scene, _leafGroups[at]);
    }

    // Whether a group still holds the same leaves: an id is never given twice, so the same ids are the same leaves.
    private static bool Holds(LeafGroup group, DoorShadows.Chunk chunk) => group.Ids.AsSpan().SequenceEqual(chunk.Ids);

    // Removes a group's proxy and gives each leaf its own shadow back: the picture until its next proxy is ready.
    private void Dismantle(Scene scene, LeafGroup group)
    {
        if (group.Mesh != 0)
        {
            foreach (var member in group.Members)
            {
                if (!_pieces.TryGetValue(member.Key, out var d)) continue;
                d.StopsCasting = false;
                foreach (int m in d.Casting) scene.Casts(m);
            }
            scene.Remove(group.Mesh);
            group.Mesh = 0;
        }
        _leafDirty.Remove(group);
        _leafGroups.Remove((group.X, group.Z, group.Part));
        foreach (var member in group.Members) { member.Group = null; member.Bone = -1; }
    }

    // One finished group's proxy into the scene, its leaves' own shadows out, and the bones from where the leaves
    // stand now; or the next group's joining started on the Runner thread.
    private void BuildLeaves(Scene scene)
    {
        if (!scene.ShadowsApart) return;
        if (_leafJob is { Done: true } job)
        {
            _leafJob = null;
            var group = job.Group;
            bool current = _leafGroups.TryGetValue((group.X, group.Z, group.Part), out var now)
                           && ReferenceEquals(now, group) && group.Generation == job.Generation;
            if (current && group.Mesh == 0 && job.Made is { } made) Install(scene, group, made);
        }
        if (_leafJob == null)
        {
            // A group waits until its leaves' own meshes are in the scene: taken down before that, a leaf whose
            // piece is still being made would lose the proxy's shadow and have none to cast with.
            for (int i = _leafWanted.Count; i > 0 && _leafJob == null; i--)
            {
                var group = _leafWanted.Dequeue();
                bool current = _leafGroups.TryGetValue((group.X, group.Z, group.Part), out var now)
                               && ReferenceEquals(now, group) && group.Mesh == 0;
                if (!current) continue;
                var leaves = new DoorShadows.Leaf[group.Members.Count];
                bool ready = true;
                for (int m = 0; m < leaves.Length && ready; m++)
                {
                    var member = group.Members[m];
                    ready = _pieces.TryGetValue(member.Key, out var d) && d.Built;
                    if (ready) leaves[m] = new DoorShadows.Leaf(member.Owner, member.Key.Piece, d!.Position, d.Rotation);
                }
                if (!ready) { _leafWanted.Enqueue(group); continue; }
                var started = _leafJob = new LeafJob(group, leaves);
                Runner(() => started.Run());
            }
        }
        if (_leafDirty.Count > 0)
        {
            foreach (var group in _leafDirty) SetBones(scene, group);
            _leafDirty.Clear();
        }
    }

    private void Install(Scene scene, LeafGroup group, DoorShadows.Proxy proxy)
    {
        var mesh = proxy.Mesh;
        scene.CensusKind = "shadow";
        int drawn = scene.SkinnedMesh(mesh.Positions, mesh.Normals, mesh.BoneIndices, mesh.BoneWeights, mesh.Indices,
                                      mesh.BoneCount, Vector3.One, 1f, 0f);
        // An older library without skinning keeps every leaf casting on its own, as ShadowsApart does without proxies.
        if (drawn == 0) return;
        scene.ShadowOnly(drawn);
        group.Mesh = drawn;
        group.Bones = proxy.Bones;
        group.Triangles = mesh.Triangles;
        group.Matrices = new Matrix4x4[proxy.Bones];
        for (int i = 0; i < group.Members.Count; i++)
        {
            var leaf = group.Members[i];
            leaf.Bone = proxy.BoneOfLeaf[i];
            leaf.BindInverse = proxy.BindInverse[i];
            if (!_pieces.TryGetValue(leaf.Key, out var d)) continue;
            d.StopsCasting = true;
            foreach (int m in d.Casting) scene.CastsNone(m);
        }
        SetBones(scene, group);
    }

    // A group's bones from where its leaves stand: each bone the pose's transform from the bind pose, turned into
    // Filament's axes as Place turns a mesh (z mirrored either side).
    private void SetBones(Scene scene, LeafGroup group)
    {
        if (group.Mesh == 0 || group.Bones == 0) return;
        var axes = Matrix4x4.CreateScale(1f, 1f, -1f);
        for (int i = 0; i < group.Members.Count; i++)
        {
            var leaf = group.Members[i];
            if (leaf.Bone < 0 || !_pieces.TryGetValue(leaf.Key, out var d)) continue;
            var pose = Matrix4x4.CreateFromQuaternion(d.Rotation) * Matrix4x4.CreateTranslation(d.Position);
            group.Matrices[leaf.Bone] = axes * (leaf.BindInverse * pose) * axes;
        }
        scene.Bones(group.Mesh, ref group.Matrices[0], group.Bones);
    }

    private void Build(Scene scene, double budgetMs)
    {
        long start = Stopwatch.GetTimestamp();
        while (true)
        {
            if (_job != null)
            {
                if (!_job.Done) return;
                var (key, parts) = (_job.Key, _job.Parts!);
                _job = null;
                if (_pieces.TryGetValue(key, out var d) && !d.Built)
                {
                    d.Meshes = Add(scene, parts, d);
                    d.Built = true;
                    Interlocked.Increment(ref PiecesBuilt);
                    foreach (int m in d.Meshes) scene.Place(m, d.Position, d.Rotation);
                    // Its group's proxy may have been installed while this piece was still being made.
                    if (d.StopsCasting) foreach (int m in d.Casting) scene.CastsNone(m);
                }
                if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= budgetMs) return;
            }
            if (!Next(out var next)) return;
            var job = _job = new Job(next);
            Runner(() => job.Run());
        }
    }

    // The next piece still held and not yet drawn; a piece gone before it was built leaves its key behind.
    private bool Next(out (GeometryPiece Piece, int Copy) key)
    {
        while (_waiting.TryDequeue(out key))
            if (_pieces.TryGetValue(key, out var d) && !d.Built) return true;
        return false;
    }

    /// <summary>A piece's triangles sorted into meshes, off the render thread: a city tile is a hundred thousand.</summary>
    private sealed class Job((GeometryPiece Piece, int Copy) key)
    {
        public readonly (GeometryPiece Piece, int Copy) Key = key;
        public List<Flat>? Parts;
        private volatile bool _done;
        public bool Done => _done;

        public void Run()
        {
            try { Parts = Flat.Of(Key.Piece); }
            catch (Exception) { Parts = new(); }
            _done = true;
        }
    }

    private void Move(Scene scene, IReadOnlyList<Body> bodies, Glide? glide, float progress)
    {
        _bodiesSeen.Clear();
        _parked = 0;
        _waitingBodies = 0;
        _unbuilt.Clear();
        foreach (var d in _pieces.Values) if (!d.Built) _unbuilt.Add((d.Min - new Vector3(Mounted), d.Max + new Vector3(Mounted)));
        // Indexed, not foreach: an interface's enumerator is an object a frame, as is each body's parts'.
        for (int i = 0; i < bodies.Count; i++)
        {
            var b = glide == null ? bodies[i] : glide.Shown(bodies[i], progress);
            _bodiesSeen.Add(b.Id);
            object shape = (object?)b.Ready ?? b.Shape;
            bool known = _bodies.TryGetValue(b.Id, out var held);
            // The wall before what hangs on it: at a join, window units stood in rows in the empty sky (Cody, 12-25).
            if (!known && OnUnbuilt(b.Position)) { _waitingBodies++; continue; }
            if (!known || !ReferenceEquals(held!.Shape, shape))
            {
                if (held != null) RemoveBody(scene, held);
                var meshes = Add(scene, b.Ready?.Parts ?? Flat.Of(b.Shape, b.Materials), paint: b.Paint, painted: b.PaintedSurfaces,
                                 coats: b.Coats, dress: b.Ready?.Dress, shadowParts: b.Ready?.ShadowParts);
                _bodies[b.Id] = held = new Held(shape)
                {
                    RimMaterial = b.Materials.Count > (int)BodyFace.Panel ? b.Materials[(int)BodyFace.Panel] ?? "Metal" : "Metal",
                    Rim = b.Rim,
                    BonePart = scene.SkinningMissing ? Array.Empty<int>() : b.Ready?.BonePart ?? Array.Empty<int>(),
                    BoneCount = scene.SkinningMissing ? 0 : b.Ready?.BoneCount ?? 0,
                    Meshes = meshes,
                    BodyShadow = _madeShadow,
                    BodyShadowMesh = _madeShadowMesh,
                };
            }
            if (b.Hidden)
            {
                if (!held.Parked) { Park(scene, held); held.Parked = true; }
                _parked++;
                continue;
            }
            held.Parked = false;
            foreach (int m in held.Meshes) scene.Place(m, b.Position, b.Rotation);
            if (held.CarMesh != 0) scene.Place(held.CarMesh, b.Position, b.Rotation);
            if (held.BoneCount > 0 && b.Walk is { } walk) SetBones(scene, held, walk);
            if (b.Wheels is { Count: > 0 } wheels)
            {
                if (held.Wheels.Length != wheels.Count)
                {
                    DropCarShadow(scene, held);
                    RemoveWheels(scene, held.Wheels);
                    held.Wheels = AddWheels(scene, wheels, held);
                }
                PlaceWheels(scene, b, held);
            }
            else if (held.Wheels.Length > 0)
            {
                DropCarShadow(scene, held);
                RemoveWheels(scene, held.Wheels);
                held.Wheels = Array.Empty<WheelMesh>();
            }
            CarShadow(scene, b, held);
            PlaceParts(scene, b, held);
            Underside(b);
        }
        List<int>? gone = null;
        foreach (var (id, held) in _bodies)
            if (!_bodiesSeen.Contains(id)) { RemoveBody(scene, held); (gone ??= new()).Add(id); }
        if (gone != null) foreach (int id in gone) _bodies.Remove(id);
        Shade(scene);
    }

    private int _parked;
    private int _waitingBodies;
    // The world bounds of the pieces not drawn yet, widened by Mounted; made again each frame while any wait.
    private readonly List<(Vector3 Min, Vector3 Max)> _unbuilt = new();

    /// <summary>Metres beyond a piece's bounds that a body counts as on or against it: what hangs on a wall stands out
    /// from its face by its own depth, a window unit 0.18 m and its case 0.56 m deep.</summary>
    public const float Mounted = 1f;

    /// <summary>Bodies the last frame held back until the pieces they stand on or against are drawn.</summary>
    public int BodiesWaiting => _waitingBodies;

    // Whether a body at this point stands on, in or against a piece not drawn yet.
    private bool OnUnbuilt(Vector3 at)
    {
        foreach (var (lo, hi) in _unbuilt)
            if (at.X >= lo.X && at.X <= hi.X && at.Y >= lo.Y && at.Y <= hi.Y && at.Z >= lo.Z && at.Z <= hi.Z) return true;
        return false;
    }
    // What the last Add joined for the shadow of its body, and the mesh it made of it.
    private Flat? _madeShadow;
    private int _madeShadowMesh;

    /// <summary>Bodies the last frame left parked (<see cref="Body.Hidden"/>).</summary>
    public int BodiesParked => _parked;

    // Takes every mesh of a body out of the views and the shadow passes: Filament culls what is far outside the frustum
    // before any per-frame work, and the graphics library has no call to take a mesh out of the scene and back that does
    // not make its buffers again.
    private static void Park(Scene scene, Held held)
    {
        foreach (int m in held.Meshes) scene.Park(m);
        if (held.CarMesh != 0) scene.Park(held.CarMesh);
        foreach (var w in held.Wheels)
        {
            if (w.Tyre != 0) scene.Park(w.Tyre);
            if (w.Rim != 0) scene.Park(w.Rim);
            if (w.Trim != 0) scene.Park(w.Trim);
        }
        foreach (var part in held.Parts.Values) scene.Park(part.Mesh);
    }

    private const int ShadingMax = 16;
    private readonly float[] _undersides = new float[ShadingMax * 9];
    private readonly List<(float Away, Vector3 Centre, Vector3 U, Vector3 W)> _clear = new();
    private bool _shading;

    // Notes a body's underside where it stands clear of its own base (the shell's bottom, 2 cm or more over the origin,
    // which is where the body stands), placed where the body is shown this frame, so a moving car's shade keeps up.
    private void Underside(Body b)
    {
        var lo = b.Shape.BoundsMin; var hi = b.Shape.BoundsMax;
        float hx = 0.5f * (hi.X - lo.X), hz = 0.5f * (hi.Z - lo.Z);
        if (lo.Y < Clearance || hx <= 0f || hz <= 0f) return;
        var centre = b.Position + Vector3.Transform(new Vector3(0.5f * (lo.X + hi.X), lo.Y, 0.5f * (lo.Z + hi.Z)), b.Rotation);
        _clear.Add((0f, centre, Vector3.Transform(new Vector3(hx, 0f, 0f), b.Rotation),
                    Vector3.Transform(new Vector3(0f, 0f, hz), b.Rotation)));
    }

    /// <summary>
    /// Tells the scene the undersides noted this frame, so the sky's light is cut off the ground beneath each as the body
    /// cuts off the sky: under a car the road is darker than beside it. Any body alike; the 16 nearest the camera are
    /// kept, since a street of buses must not take the shade from the car beside the player.
    /// </summary>
    private void Shade(Scene scene)
    {
        if (_clear.Count == 0 && !_shading) return;
        var eye = scene.Eye;
        for (int i = 0; i < _clear.Count; i++)
            _clear[i] = _clear[i] with { Away = Vector3.DistanceSquared(eye, _clear[i].Centre) };
        _clear.Sort(static (a, b) => a.Away.CompareTo(b.Away));
        int n = Math.Min(_clear.Count, ShadingMax);
        for (int i = 0; i < n; i++)
        {
            var (_, c, u, w) = _clear[i];
            c.CopyTo(_undersides, 9 * i); u.CopyTo(_undersides, 9 * i + 3); w.CopyTo(_undersides, 9 * i + 6);
        }
        scene.Occluders(_undersides, n);
        _shading = n > 0;
        _clear.Clear();
    }

    /// <summary>The least height, over a body's origin, of an underside that shades the ground below it (m): under it the
    /// ground is a surface the sky reaches round the edges. Estimate: a tyre's tread is 8 mm deep.</summary>
    private const float Clearance = 0.02f;


    // A walking body's skin: each bind bone's matrix is its part's, and every surface is given them. The only work a
    // frame does for a walker on the render thread, and the matrices come ready-made with the frame.
    private void SetBones(Scene scene, Held held, in Walk walk)
    {
        int count = Math.Min(held.BoneCount, _bones.Length);
        for (int b = 0; b < count; b++)
        {
            int part = held.BonePart[b];
            if ((uint)part < (uint)walk.Parts.Length) _bones[b] = walk.Parts[part];
        }
        foreach (int m in held.Meshes) scene.Bones(m, ref _bones[0], count);
    }

    // Makes the tyre shape of every size a body's wheels ask for, one at a time on the niced thread; the render
    // thread only ever sees a finished shape.
    private void BuildWheels(IReadOnlyList<Body> bodies)
    {
        for (int i = 0; i < bodies.Count; i++)
            if (bodies[i] is { Wheels: { } wheels } b)
                for (int j = 0; j < wheels.Count; j++)
                {
                    var w = wheels[j];
                    var key = (w.Radius, w.Width, w.RimRadius, b.Rim?.Kind ?? RimKind.Disc, Math.Max(1, w.Tyres));
                    if (!_wheelShapes.ContainsKey(key) && _wheelWanted.Add(key)) _wheelWaiting.Enqueue(key);
                }
        while (true)
        {
            if (_wheelJob != null)
            {
                if (!_wheelJob.Done) return;
                if (_wheelJob.Shape is { } made) _wheelShapes[_wheelJob.Key] = made;
                _wheelWanted.Remove(_wheelJob.Key);
                _wheelJob = null;
            }
            if (!_wheelWaiting.TryDequeue(out var next)) return;
            if (_wheelShapes.ContainsKey(next) || !_wheelWanted.Contains(next)) continue;
            var job = _wheelJob = new WheelJob(next);
            Runner(() => job.Run());
        }
    }

    private WheelMesh[] AddWheels(Scene scene, IReadOnlyList<Wheel> wheels, Held held)
    {
        var made = new WheelMesh[wheels.Count];
        for (int i = 0; i < wheels.Count; i++) made[i] = MakeWheel(scene, wheels[i], held);
        return made;
    }

    // A wheel's scene meshes from its size's shape (a third for a style's trim); zero until that shape has been made.
    // A rim of the body's own is in its paint under a clear coat; a plain disc is in the panels' material.
    private WheelMesh MakeWheel(Scene scene, in Wheel wheel, Held held)
    {
        var kind = held.Rim?.Kind ?? RimKind.Disc;
        if (!_wheelShapes.TryGetValue((wheel.Radius, wheel.Width, wheel.RimRadius, kind, Math.Max(1, wheel.Tyres)), out var shape)) return default;
        var rubber = LightCards.Of("Rubber");
        scene.CensusKind = "wheel";
        int tyre = scene.Mesh(shape.TyrePositions, shape.TyreNormals, shape.TyreIndices,
                              rubber.Color, rubber.Roughness, rubber.Metallic);
        if (tyre == 0) return default;
        var rim = LightCards.Of(held.RimMaterial);
        int disc = scene.Mesh(shape.RimPositions, shape.RimNormals, shape.RimIndices, rim.Color, rim.Roughness, rim.Metallic);
        if (disc == 0) { scene.Remove(tyre); return default; }
        if (held.Rim is { Paint: var paint })
            scene.Paint(disc, paint.Color, paint.Roughness, paint.Metallic, Paints.ClearCoatRoughness);
        int bright = 0;
        if (shape.TrimIndices.Length > 0)
        {
            var finish = held.Rim?.TrimPaint ?? default;
            bright = scene.Mesh(shape.TrimPositions, shape.TrimNormals, shape.TrimIndices, finish.Color, finish.Roughness, finish.Metallic);
            if (bright != 0) scene.Paint(bright, finish.Color, finish.Roughness, finish.Metallic, Paints.ClearCoatRoughness);
        }
        return new WheelMesh(tyre, disc, bright);
    }

    private void PlaceWheels(Scene scene, in Body b, Held held)
    {
        if (b.Wheels is not { } wheels) return;
        for (int i = 0; i < wheels.Count && i < held.Wheels.Length; i++)
        {
            if (held.Wheels[i].Tyre == 0) held.Wheels[i] = MakeWheel(scene, wheels[i], held);
            if (held.Wheels[i].Tyre == 0) continue;
            var turn = b.Rotation * Wheels.Rotation(wheels[i]);
            var at = b.Position + Vector3.Transform(wheels[i].Centre, b.Rotation);
            scene.Place(held.Wheels[i].Tyre, at, turn);
            scene.Place(held.Wheels[i].Rim, at, turn);
            if (held.Wheels[i].Trim != 0) scene.Place(held.Wheels[i].Trim, at, turn);
        }
    }

    private void RemoveBody(Scene scene, Held held)
    {
        held.Gone = true;
        if (held.CarMesh != 0) { scene.Remove(held.CarMesh); held.CarMesh = 0; }
        Remove(scene, held.Meshes);
        RemoveWheels(scene, held.Wheels);
        foreach (var part in held.Parts.Values) scene.Remove(part.Mesh);
        held.Parts.Clear();
    }

    // Draws a body's parts where it is: a part is made the first time it is asked for or when its size or look
    // changes, a lamp's glow is set only when it changes, and a part no longer asked for is taken away.
    private void PlaceParts(Scene scene, in Body b, Held held)
    {
        if (b.Parts is not { Count: > 0 } && held.Parts.Count == 0) return;
        foreach (var made in held.Parts.Values) made.Seen = false;
        if (b.Parts is { } parts)
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                if (held.Parts.TryGetValue(part.Key, out var drawn) && !SameMake(drawn.Made, part))
                {
                    scene.Remove(drawn.Mesh);
                    held.Parts.Remove(part.Key);
                    drawn = null;
                }
                if (drawn == null)
                {
                    int mesh = MakePart(scene, b, part);
                    if (mesh == 0) continue;
                    held.Parts[part.Key] = drawn = new PartMesh(mesh, part);
                }
                drawn.Seen = true;
                if (part.Kind == PartKind.Lamp && (part.Luminance != drawn.Luminance || part.Glow != drawn.Glow))
                {
                    scene.Lamp(drawn.Mesh, part.Colour, part.Roughness, part.Glow, part.Luminance);
                    drawn.Luminance = part.Luminance;
                    drawn.Glow = part.Glow;
                }
                scene.Place(drawn.Mesh, b.Position + Vector3.Transform(part.At, b.Rotation), b.Rotation * part.Turn);
            }
        List<int>? gone = null;
        foreach (var (key, made) in held.Parts)
            if (!made.Seen) { scene.Remove(made.Mesh); (gone ??= new()).Add(key); }
        if (gone != null) foreach (int key in gone) held.Parts.Remove(key);
    }

    private static bool SameMake(Part a, Part b)
        => a.Kind == b.Kind && a.Size == b.Size && a.Colour == b.Colour && a.Roughness == b.Roughness
           && a.CastsShadow == b.CastsShadow && a.Slot == b.Slot && Equals(a.Shape, b.Shape);

    // A part's box: a door in the body's door face's look, a lamp as its lens until its glow is set, anything else flat;
    // a mounted body part its own mesh in its slot's material and coat.
    private int MakePart(Scene scene, in Body b, Part part)
    {
        if (part.Kind == PartKind.Mounted && part.Shape is { } shapeRef)
        {
            var shape = shapeRef.Mesh;
            string mountedMaterial = part.Slot < b.Materials.Count ? b.Materials[part.Slot] ?? "Metal" : "Metal";
            var mountedCard = LightCards.Of(mountedMaterial);
            var mountedCoat = CoatOf(part.Slot, b.Paint, b.PaintedSurfaces, b.Coats);
            // A named surface, as a cabin's cloth or leather names Fabric or Leather, is drawn with that texture set at
            // the coat's own colour and roughness, flat in the coat's colour until the set arrives (PatternOrWait).
            var printed = mountedCoat is { Surface: { } named } && Textures != null
                          && SurfaceSets.TryGet(named, out var mountedSet) && Textures.Want(mountedSet.Id)
                ? (Coat: mountedCoat.Value, Set: mountedSet) : ((Paint Coat, SurfaceSet Set)?)null;
            var (mountedColor, mountedRough, mountedMetal) = printed is { } pc
                ? (pc.Coat.Color, pc.Coat.Roughness, pc.Coat.Metallic)
                : mountedCoat is { } flat ? (flat.Color, flat.Roughness, flat.Metallic)
                : (mountedCard.Color, mountedCard.Roughness, mountedCard.Metallic);
            scene.CensusKind = "part";
            var (cornerAt, cornerNormal, cornerOrder) = Flat.Corners(shape);
            int mountedMesh = scene.Mesh(cornerAt, cornerNormal, cornerOrder, mountedColor, mountedRough, mountedMetal,
                                         part.CastsShadow);
            if (mountedMesh == 0) return mountedMesh;
            if (printed is { } film)
                PatternOrWait(scene, mountedMesh, mountedCard with
                {
                    Color = film.Coat.Color, Roughness = film.Coat.Roughness, Metallic = film.Coat.Metallic,
                }, film.Set);
            else if (mountedCoat is { } mountedFlat)
                scene.Paint(mountedMesh, mountedFlat.Color, mountedFlat.Roughness, mountedFlat.Metallic, Paints.ClearCoatRoughness);
            return mountedMesh;
        }
        var (positions, normals, indices) = Shapes.Box(part.Size);
        scene.CensusKind = "part";
        if (part.Kind != PartKind.Door)
            return scene.Mesh(positions, normals, indices, part.Colour, part.Roughness, 0f, part.CastsShadow);
        string material = b.Materials.Count > (int)BodyFace.Door ? b.Materials[(int)BodyFace.Door] ?? "Metal" : "Metal";
        var card = LightCards.Of(material);
        int mesh = scene.Mesh(positions, normals, indices, card.Color, card.Roughness, card.Metallic);
        if (mesh != 0 && CoatOf((int)BodyFace.Door, b.Paint, b.PaintedSurfaces, b.Coats) is { } coat)
            scene.Paint(mesh, coat.Color, coat.Roughness, coat.Metallic, Paints.ClearCoatRoughness);
        return mesh;
    }

    private static void RemoveWheels(Scene scene, WheelMesh[] wheels)
    {
        foreach (var w in wheels)
        {
            if (w.Tyre != 0) scene.Remove(w.Tyre);
            if (w.Rim != 0) scene.Remove(w.Rim);
            if (w.Trim != 0) scene.Remove(w.Trim);
        }
    }

    private sealed class WheelJob((float Radius, float Width, float Rim, RimKind Kind, int Tyres) key)
    {
        public readonly (float Radius, float Width, float Rim, RimKind Kind, int Tyres) Key = key;
        public Wheels.Geometry? Shape;
        private volatile bool _done;
        public bool Done => _done;

        public void Run()
        {
            try { Shape = Wheels.Geometry.Of(Key.Radius, Key.Width, Key.Rim, Key.Kind, Key.Tyres); }
            catch (Exception) { }
            _done = true;
        }
    }

    /// <summary>Bodies of water drawn, each its own mesh.</summary>
    public int WatersDrawn => _waters.Count;

    /// <summary>
    /// Raises ripples on every body of water drawn for a wind blowing toward <paramref name="downwind"/> (the engine's
    /// x and z): each body's fetch is its length along the wind, and its depth its own. A body whose trains have not
    /// changed is left alone. Ice stays still.
    /// </summary>
    public void Ripple(Scene scene, Vector2 downwind, RaiseWaves raise)
    {
        float len = downwind.Length();
        downwind = len > 1e-6f ? downwind / len : Vector2.UnitX;
        foreach (var (mesh, water) in _waters)
        {
            if (!Rippled(water.Body.Material)) continue;
            Vector2 along = downwind;
            if (water.Owner is { } owner)
            {
                // The wind in the piece's own frame, where its footprint is.
                var back = Vector3.Transform(new Vector3(downwind.X, 0f, downwind.Y), Quaternion.Inverse(owner.Rotation));
                along = new Vector2(back.X, back.Z);
            }
            Array.Clear(_trains);
            raise(water.Body.FetchAlong(along), water.Body.Depth, _trains);
            if (Same(water.Set, _trains)) continue;
            water.Set = (Vector4[])_trains.Clone();
            scene.Waves(mesh, water.Set);
        }
    }

    // Trains the same to a fiftieth of the largest amplitude: a wind that has barely changed leaves a pond alone.
    private static bool Same(Vector4[] was, Vector4[] now)
    {
        if (was.Length != now.Length) return false;
        float largest = 0f;
        foreach (var w in now) largest = MathF.Max(largest, MathF.Abs(w.Z));
        float tolerance = MathF.Max(largest * 0.02f, 1e-6f);
        for (int i = 0; i < now.Length; i++)
        {
            if (MathF.Abs(was[i].Z - now[i].Z) > tolerance) return false;
            if (was[i].Z != 0f && (was[i].X != now[i].X || was[i].Y != now[i].Y || was[i].W != now[i].W)) return false;
        }
        return true;
    }

    private int[] Add(Scene scene, List<Flat> parts, Drawn? owner = null, Paint? paint = null, uint painted = 0,
                      IReadOnlyList<Coat>? coats = null, PeopleLook.Dress? dress = null, IReadOnlyList<Flat>? shadowParts = null)
    {
        parts = Alike(parts, paint, painted, coats, dress);
        _madeShadow = null; _madeShadowMesh = 0;
        var meshes = new List<int>(parts.Count + 1);
        // The meshes that cast for it today, so a group's proxy can take them out and give them back.
        var casting = owner == null ? null : new List<int>(parts.Count + 1);
        var shadow = scene.ShadowsApart ? Shadow(shadowParts ?? parts) : null;
        foreach (var p in parts)
        {
            var (color, rough, metal) = Look(p.Card);
            // A printed finish (a woodgrain film) is drawn flat in its own colour until its set is in, then patterned.
            var printed = CoatOf(p.Surface, paint, painted, coats) is { Surface: { } named } printedCoat
                          && Textures != null && SurfaceSets.TryGet(named, out var printedSet) && Textures.Want(printedSet.Id)
                ? (Coat: printedCoat, Set: printedSet) : ((Paint Coat, SurfaceSet Set)?)null;
            if (printed is { } pc) (color, rough, metal) = (pc.Coat.Color, pc.Coat.Roughness, pc.Coat.Metallic);
            // A body's skin is skinned on the GPU where the library has the call; an older library keeps the standing
            // mesh, so its people stand rather than vanish.
            scene.CensusKind = owner != null ? owner.Moves ? "mover" : "world" : p.Skinned ? "person" : "body";
            bool casts = shadow == null || !InShadow(p, shadow);
            int m = p.Skinned
                ? scene.SkinnedMesh(p.Positions, p.Normals, p.BoneIndices, p.BoneWeights, p.Indices, p.BoneCount, color, rough, metal, p.Uvs)
                : 0;
            if (m != 0 && !casts) scene.CastsNone(m);
            if (m == 0) m = scene.Mesh(p.Positions, p.Normals, p.Indices, color, rough, metal, casts);
            if (m == 0) continue;
            meshes.Add(m);
            if (casts && casting != null && Clearness(p.Material, p.Card) == Seen.Opaque) casting.Add(m);
            switch (Clearness(p.Material, p.Card))
            {
                case Seen.Sheet: scene.ClearSheet(m, p.Card.Color, p.Card.Roughness, p.Card.Transmission, p.Card.Ior); continue;
                case Seen.Body:
                    scene.Water(m, Absorption(p.Material), MathF.Max(p.Depth, 0.001f), p.Card.Roughness, p.Card.Transmission, p.Card.Ior);
                    _waters[m] = new Water(p, owner);
                    continue;
            }
            if (printed is { } film)
            {
                PatternOrWait(scene, m, p.Card with { Color = film.Coat.Color, Roughness = film.Coat.Roughness,
                                                      Metallic = film.Coat.Metallic }, film.Set);
                continue;
            }
            if (CoatOf(p.Surface, paint, painted, coats) is { } coat)
            {
                scene.Paint(m, coat.Color, coat.Roughness, coat.Metallic, Paints.ClearCoatRoughness);
                continue;
            }
            if (dress is { } d && p.Skinned && p.Surface <= (int)Human.Surface.Bottoms && DressMesh(scene, m, p.Surface, d, p.Uvs, p.UvMetres)) continue;
            if (Textures == null || !SurfaceSets.TryGet(p.Material, out var set) || !Textures.Want(set.Id)) continue;
            PatternOrWait(scene, m, p.Card, set);
        }
        if (shadow != null)
        {
            scene.CensusKind = "shadow";
            int cast = shadow.Skinned
                ? scene.SkinnedMesh(shadow.Positions, shadow.Normals, shadow.BoneIndices, shadow.BoneWeights, shadow.Indices,
                                    shadow.BoneCount, Vector3.One, 1f, 0f)
                : 0;
            if (cast == 0) cast = scene.Mesh(shadow.Positions, shadow.Normals, shadow.Indices, Vector3.One, 1f, 0f);
            if (cast != 0) { scene.ShadowOnly(cast); meshes.Add(cast); casting?.Add(cast); _madeShadow = shadow; _madeShadowMesh = cast; }
        }
        if (owner != null) owner.Casting = casting?.ToArray() ?? Array.Empty<int>();
        return meshes.ToArray();
    }

    // A person's skin, top or bottoms drawn in the skin or cloth material; false where the library has neither, and the
    // mesh keeps its card's flat colour.
    private static bool DressMesh(Scene scene, int mesh, int surface, PeopleLook.Dress d, Vector2[]? uvs, float uvMetres)
    {
        if (surface == (int)Human.Surface.Skin)
            return scene.Person(mesh, false, d.Skin.Albedo, d.Skin.Roughness, d.Skin.Subsurface, d.Skin.Thickness);
        var c = surface == (int)Human.Surface.Top ? d.Top : d.Bottoms;
        if (!scene.Person(mesh, true, c.Albedo, c.Roughness, c.Sheen, c.Wrap)) return false;
        var cloth = ClothWeave.Of(surface);
        if (uvs != null && uvMetres > 0f) scene.WeaveUv(mesh, (int)cloth.Weave, 1f, cloth.ThicknessMetres, uvMetres);
        else scene.Weave(mesh, (int)cloth.Weave, 1f, cloth.ThicknessMetres);
        return true;
    }

    // Surfaces placed together (a body's, a door leaf's, a tile's) cast their shadow as one: their opaque surfaces joined,
    // a draw in each lamp's shadow pass in place of one a surface. A person's skinned surfaces join apart from anything
    // that does not bend, and ride the same bones. Null when fewer than two would join.
    internal static Flat? Shadow(IReadOnlyList<Flat> parts)
    {
        List<Flat>? still = null, bent = null;
        foreach (var p in parts)
            if (Clearness(p.Material, p.Card) == Seen.Opaque) (p.Skinned ? bent ??= new() : still ??= new()).Add(p);
        var joined = still is { Count: >= 2 } ? still : bent is { Count: >= 2 } ? bent : null;
        return joined == null ? null : Flat.Joined(joined);
    }

    // Glass and water cast no shadow (ofg_mesh_clear, ofg_mesh_water), so they stay out of the joined one.
    internal static bool InShadow(Flat p, Flat shadow) =>
        p.Skinned == shadow.Skinned && Clearness(p.Material, p.Card) == Seen.Opaque;

    // A shape's surfaces that are drawn alike, joined into one mesh: the same material under the same coat, skinned to
    // the same skeleton, look the same, and each mesh is a draw in the view and again in every lamp's shadow pass. A
    // person's two cloths and two leathers are three meshes, not five. Each body of water keeps its own depth.
    internal static List<Flat> Alike(List<Flat> parts, Paint? paint, uint painted, IReadOnlyList<Coat>? coats,
                                     PeopleLook.Dress? dress = null)
    {
        if (parts.Count < 2) return parts;
        var groups = new List<List<Flat>>(parts.Count);
        var by = new Dictionary<(string, Paint?, int, int), List<Flat>>();
        foreach (var p in parts)
        {
            if (p.Surface < 0 || Clearness(p.Material, p.Card) == Seen.Body) { groups.Add(new() { p }); continue; }
            // A dressed person's skin, top and bottoms are three materials though two are both Fabric.
            string material = dress != null && p.Skinned && p.Surface <= (int)Human.Surface.Bottoms ? p.Material + "#" + p.Surface : p.Material;
            var key = (material, CoatOf(p.Surface, paint, painted, coats), p.Skinned ? p.BoneCount : -1,
                       p.HasUv ? BitConverter.SingleToInt32Bits(p.UvMetres) : 0);
            if (!by.TryGetValue(key, out var same)) { by[key] = same = new(); groups.Add(same); }
            same.Add(p);
        }
        if (groups.Count == parts.Count) return parts;
        var joined = new List<Flat>(groups.Count);
        foreach (var g in groups) joined.Add(Flat.Joined(g));
        return joined;
    }

    // The paint a body's surface is drawn in, if any: its livery's first coat over it, else the body's paint.
    private static Paint? CoatOf(int surface, Paint? paint, uint painted, IReadOnlyList<Coat>? coats)
    {
        if (surface is < 0 or >= 32) return null;
        uint bit = 1u << surface;
        if (coats != null)
            foreach (var c in coats)
                if ((c.Surfaces & bit) != 0) return c.Paint;
        return (painted & bit) != 0 ? paint : null;
    }

    private void Remove(Scene scene, int[] meshes)
    {
        foreach (int m in meshes) { scene.Remove(m); _waters.Remove(m); }
    }

    /// <summary>How something light passes through is drawn.</summary>
    internal enum Seen
    {
        /// <summary>Light does not pass through it.</summary>
        Opaque,
        /// <summary>A sheet: two parallel faces close together, as glass and clear plastic are made and fitted, whatever
        /// depth the box it is built as has for its sound (a glazing box is two 6 mm leaves with air between).</summary>
        Sheet,
        /// <summary>A body that fills its shape, as water fills a basin and ice the water it froze from.</summary>
        Body,
    }

    private static readonly HashSet<string> Bodies = new(StringComparer.OrdinalIgnoreCase) { "Water", "Ice" };

    /// <summary>Pure water's absorption, per metre, at the dominant wavelengths of sRGB's red, green and blue (610, 550
    /// and 465 nm): Pope and Fry (1997). Over a metre it takes a
    /// quarter of the red and a hundredth of the blue, which is why deep clear water is blue.</summary>
    public static readonly Vector3 WaterAbsorption = new(0.264f, 0.0565f, 0.0101f);

    /// <summary>What a body of <paramref name="material"/> absorbs per metre: water's, and nothing for ice, whose
    /// figure this has not found.</summary>
    internal static Vector3 Absorption(string material)
        => Rippled(material) ? WaterAbsorption : Vector3.Zero;

    // A liquid ripples in a wind; ice does not.
    private static bool Rippled(string material) => AcousticRegistry.IsLiquid(material);

    /// <summary>How a surface of <paramref name="material"/> with <paramref name="card"/> is drawn: a liquid, or the
    /// solid it freezes to, fills its shape; anything else light passes through is a sheet.</summary>
    internal static Seen Clearness(string material, LightCard card)
    {
        if (card.Transmission <= 0f) return Seen.Opaque;
        return Bodies.Contains(material) || Bodies.Contains(AcousticRegistry.Canonical(material)) ? Seen.Body : Seen.Sheet;
    }

    /// <summary>
    /// What a surface is drawn as in flat colours. Something light passes through is drawn as only what its surface
    /// reflects, Fresnel's ((n - 1) / (n + 1))^2 of its index on black, until it is drawn clear as a sheet or a body.
    /// </summary>
    internal static (Vector3 Color, float Roughness, float Metallic) Look(LightCard card)
    {
        if (card.Transmission <= 0f) return (card.Color, card.Roughness, card.Metallic);
        float f0 = (card.Ior - 1f) / (card.Ior + 1f);
        return (new Vector3(f0 * f0), card.Roughness, 0f);
    }

    /// <summary>One material's triangles as a mesh with flat faces: three vertices of its own a triangle.</summary>
    internal sealed class Flat
    {
        public readonly LightCard Card;
        public readonly string Material;
        /// <summary>The shape's surface index its triangles came from; -1 for a piece's, which are by material.</summary>
        public readonly int Surface;
        /// <summary>For a body: how deep it is, m (the mean height of its top less that of its bottom, by area), and
        /// its top's corners in the ground plane (x, z), which its fetch is measured over.</summary>
        public float Depth { get; private set; }
        public Vector2[] Footprint { get; private set; } = Array.Empty<Vector2>();
        private readonly List<Vector3> _p = new(), _n = new();
        // Set for a shape made with shared vertices (Indexed); otherwise each triangle has three of its own.
        private int[]? _indices;
        // Set for a skinned shape: four bones and weights a vertex, in the skeleton's order, and its bone count.
        private List<int>? _boneIndices;
        private List<float>? _boneWeights;
        private List<Vector2>? _uvs;
        public int BoneCount { get; private set; }
        public bool Skinned => _boneIndices != null;
        public bool HasUv => _uvs != null;
        public Vector2[]? Uvs => _uvs?.ToArray();
        public float UvMetres { get; private set; }
        public Vector3[] Positions => _p.ToArray();
        public Vector3[] Normals => _n.ToArray();
        public int[] Indices => _indices ?? Enumerable.Range(0, _p.Count).ToArray();
        public int[] BoneIndices => _boneIndices?.ToArray() ?? Array.Empty<int>();
        public float[] BoneWeights => _boneWeights?.ToArray() ?? Array.Empty<float>();
        public int Triangles => _indices != null ? _indices.Length / 3 : _p.Count / 3;

        private Flat(LightCard card, string material, int surface = -1) { Card = card; Material = material; Surface = surface; }

        /// <summary>Triangles with the vertices and normals given, as they are: a wheel's tyre, rim or trim.</summary>
        internal static Flat Solid(LightCard card, string material, Vector3[] positions, Vector3[] normals, int[] indices)
        {
            var flat = new Flat(card, material);
            flat._p.AddRange(positions);
            flat._n.AddRange(normals);
            flat._indices = indices;
            return flat;
        }

        /// <summary>Surfaces of one look as one: each keeps its own vertices, indexed after those before it. The first
        /// surface's index stands for them all, which is how their coat is found.</summary>
        public static Flat Joined(IReadOnlyList<Flat> same)
        {
            if (same.Count == 1) return same[0];
            var first = same[0];
            var joined = new Flat(first.Card, first.Material, first.Surface) { BoneCount = first.BoneCount, UvMetres = first.UvMetres };
            if (first.Skinned) { joined._boneIndices = new(); joined._boneWeights = new(); }
            if (first.HasUv) joined._uvs = new();
            var indices = new List<int>();
            foreach (var f in same)
            {
                int at = joined._p.Count;
                joined._p.AddRange(f._p);
                joined._n.AddRange(f._n);
                foreach (int i in f.Indices) indices.Add(at + i);
                if (joined.Skinned) { joined._boneIndices!.AddRange(f._boneIndices!); joined._boneWeights!.AddRange(f._boneWeights!); }
                if (joined.HasUv) joined._uvs!.AddRange(f._uvs!);
            }
            joined._indices = indices.ToArray();
            return joined;
        }

        /// <summary>
        /// Door leaves' opaque triangles as one skinned shadow: each leaf's surface moved by its bind pose and its
        /// vertices weighted wholly to that leaf's bone, in the order given. Four corners a leaf size the box skinning
        /// culling reads (<c>ofg_skinned_mesh_add</c> takes it from every vertex, indexed or not) to one and a half
        /// widths around the bind centre, which holds the whole of a swing about a hinge or a slide of a width.
        /// </summary>
        internal static Flat SkinnedProxy(IReadOnlyList<(Flat Parts, Matrix4x4 Bind, Vector3 Centre, float Width)> leaves)
        {
            var first = leaves[0].Parts;
            var proxy = new Flat(first.Card, first.Material, first.Surface) { BoneCount = leaves.Count };
            proxy._boneIndices = new List<int>();
            proxy._boneWeights = new List<float>();
            var indices = new List<int>();
            for (int bone = 0; bone < leaves.Count; bone++)
            {
                var (parts, bind, centre, width) = leaves[bone];
                int at = proxy._p.Count;
                for (int v = 0; v < parts._p.Count; v++)
                {
                    proxy._p.Add(Vector3.Transform(parts._p[v], bind));
                    proxy._n.Add(Vector3.TransformNormal(parts._n[v], bind));
                    proxy._boneIndices.Add(bone); proxy._boneIndices.Add(bone); proxy._boneIndices.Add(bone); proxy._boneIndices.Add(bone);
                    proxy._boneWeights.Add(1f); proxy._boneWeights.Add(0f); proxy._boneWeights.Add(0f); proxy._boneWeights.Add(0f);
                }
                foreach (int i in parts.Indices) indices.Add(at + i);
                float reach = 1.5f * width;
                for (int c = 0; c < 4; c++)
                {
                    proxy._p.Add(centre + new Vector3((c & 1) == 0 ? -reach : reach, 0f, (c & 2) == 0 ? -reach : reach));
                    proxy._n.Add(Vector3.UnitY);
                    proxy._boneIndices.Add(bone); proxy._boneIndices.Add(bone); proxy._boneIndices.Add(bone); proxy._boneIndices.Add(bone);
                    proxy._boneWeights.Add(1f); proxy._boneWeights.Add(0f); proxy._boneWeights.Add(0f); proxy._boneWeights.Add(0f);
                }
            }
            proxy._indices = indices.ToArray();
            return proxy;
        }

        private void Add(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            float len = n.Length();
            if (len < 1e-9f) return;
            n /= len;
            _p.Add(a); _p.Add(b); _p.Add(c);
            _n.Add(n); _n.Add(n); _n.Add(n);
        }

        // A triangle with a normal at each corner.
        private void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
        {
            if (Vector3.Cross(b - a, c - a).LengthSquared() < 1e-18f) return;
            _p.Add(a); _p.Add(b); _p.Add(c);
            _n.Add(na); _n.Add(nb); _n.Add(nc);
        }

        /// <summary>How far the body's top runs along <paramref name="direction"/> (a unit vector in x and z), m.</summary>
        public float FetchAlong(Vector2 direction)
        {
            if (Footprint.Length == 0) return 0f;
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var c in Footprint) { float d = Vector2.Dot(c, direction); lo = MathF.Min(lo, d); hi = MathF.Max(hi, d); }
            return hi - lo;
        }

        /// <summary>
        /// A body's triangles parted into the bodies they make, each the triangles that share corners with one
        /// another: a river is a string of boxes, and each pool its own depth and fetch.
        /// </summary>
        public static List<Flat> Bodies(Flat all)
        {
            int n = all.Triangles;
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            var corner = new Dictionary<(long, long, long), int>();
            for (int t = 0; t < n; t++)
                for (int c = 0; c < 3; c++)
                {
                    var v = all._p[3 * t + c];
                    var key = ((long)MathF.Round(v.X * 1000f), (long)MathF.Round(v.Y * 1000f), (long)MathF.Round(v.Z * 1000f));
                    if (corner.TryGetValue(key, out int other)) parent[Find(t)] = Find(other);
                    else corner[key] = t;
                }
            var by = new Dictionary<int, Flat>();
            for (int t = 0; t < n; t++)
            {
                int root = Find(t);
                if (!by.TryGetValue(root, out var body)) by[root] = body = new Flat(all.Card, all.Material, all.Surface);
                for (int c = 0; c < 3; c++) { body._p.Add(all._p[3 * t + c]); body._n.Add(all._n[3 * t + c]); }
            }
            foreach (var body in by.Values) body.Measure();
            return by.Values.ToList();
        }

        // Depth and footprint from the faces that look up and down.
        private void Measure()
        {
            double upArea = 0, upHeight = 0, downArea = 0, downHeight = 0;
            var top = new List<Vector2>();
            for (int t = 0; t < Triangles; t++)
            {
                Vector3 a = _p[3 * t], b = _p[3 * t + 1], c = _p[3 * t + 2];
                float area = Vector3.Cross(b - a, c - a).Length() / 2f, ny = _n[3 * t].Y, mid = (a.Y + b.Y + c.Y) / 3f;
                if (ny > 0.5f)
                {
                    upArea += area; upHeight += area * mid;
                    top.Add(new Vector2(a.X, a.Z)); top.Add(new Vector2(b.X, b.Z)); top.Add(new Vector2(c.X, c.Z));
                }
                else if (ny < -0.5f) { downArea += area; downHeight += area * mid; }
            }
            Depth = upArea > 0 && downArea > 0 ? (float)Math.Max(0.0, upHeight / upArea - downHeight / downArea) : 0f;
            Footprint = top.ToArray();
        }

        /// <summary>A piece's triangles, boxes and terrain, by material, in the piece's frame, each body of water
        /// its own.</summary>
        public static List<Flat> Of(GeometryPiece piece)
        {
            var by = new Dictionary<string, Flat>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0, n = piece.TriangleCount; i < n; i++)
            {
                string material = piece.SurfaceOfTriangle(i).Material ?? "";
                if (!by.TryGetValue(material, out var flat))
                {
                    var card = LightCards.Of(material);
                    if (card.Invisible) continue;
                    by[material] = flat = new Flat(card, material);
                }
                var t = piece.TriangleAt(i);
                flat.Add(t.V0, t.V0 + t.E1, t.V0 + t.E2);
            }
            return Parted(by.Values);
        }

        /// <summary>The cosine of the sharpest edge a shape is drawn smooth across: 30 degrees, so a lofted body's
        /// curves are curves and a box's edges stay edges.</summary>
        public const float SmoothCosine = 0.866f;

        /// <summary>A shape's triangles by surface, each surface the material at its index. Where triangles share a
        /// corner and meet at under 30 degrees, the corner's normal is theirs averaged by area, so it is drawn smooth.</summary>
        public static List<Flat> Of(MeshAsset shape, IReadOnlyList<string> materials)
        {
            var by = new Dictionary<int, Flat>();
            var v = shape.Vertices;
            var idx = shape.Indices;
            var normals = CornerNormals(shape);
            for (int t = 0; t < shape.TriangleCount; t++)
            {
                int s = shape.TriangleSurface.Length > t ? shape.TriangleSurface[t] : 0;
                if (!by.TryGetValue(s, out var flat))
                {
                    string material = s < materials.Count ? materials[s] ?? "" : "";
                    var card = LightCards.Of(material);
                    if (card.Invisible) continue;
                    by[s] = flat = new Flat(card, material, s);
                }
                flat.Add(v[idx[t * 3]], v[idx[t * 3 + 1]], v[idx[t * 3 + 2]], normals[t * 3], normals[t * 3 + 1], normals[t * 3 + 2]);
            }
            return Parted(by.Values);
        }

        /// <summary>A shape's triangles by surface, each surface its own vertices with the normals given, shared by the
        /// triangles on them: smooth as the shape's maker made it, and a third the vertices. With bone data, each
        /// surface also carries four bone indices and weights a vertex.</summary>
        public static List<Flat> Indexed(MeshAsset shape, Vector3[] normals, IReadOnlyList<string> materials,
                                         int[]? boneIndices = null, float[]? boneWeights = null, int boneCount = 0,
                                         Vector2[]? uvs = null, float uvMetres = 0f)
        {
            var by = new Dictionary<int, (Flat Flat, Dictionary<int, int> At, List<int> Indices)>();
            var idx = shape.Indices;
            for (int t = 0; t < shape.TriangleCount; t++)
            {
                int s = shape.TriangleSurface.Length > t ? shape.TriangleSurface[t] : 0;
                if (!by.TryGetValue(s, out var part))
                {
                    string material = s < materials.Count ? materials[s] ?? "" : "";
                    var card = LightCards.Of(material);
                    if (card.Invisible) continue;
                    by[s] = part = (new Flat(card, material, s) { BoneCount = boneCount, UvMetres = uvMetres },
                                    new Dictionary<int, int>(), new List<int>());
                    if (boneIndices != null) { part.Flat._boneIndices = new List<int>(); part.Flat._boneWeights = new List<float>(); }
                    if (uvs != null) part.Flat._uvs = new List<Vector2>();
                }
                for (int k = 0; k < 3; k++)
                {
                    int v = idx[t * 3 + k];
                    if (!part.At.TryGetValue(v, out int i))
                    {
                        part.At[v] = i = part.Flat._p.Count;
                        part.Flat._p.Add(shape.Vertices[v]);
                        part.Flat._n.Add(normals[v]);
                        if (uvs != null) part.Flat._uvs!.Add(uvs[v]);
                        if (boneIndices != null)
                        {
                            for (int b = 0; b < 4; b++)
                            {
                                part.Flat._boneIndices!.Add(boneIndices[v * 4 + b]);
                                part.Flat._boneWeights!.Add(boneWeights![v * 4 + b]);
                            }
                        }
                    }
                    part.Indices.Add(i);
                }
            }
            foreach (var part in by.Values) part.Flat._indices = part.Indices.ToArray();
            return by.Values.Select(p => p.Flat).Where(f => f.Triangles > 0).ToList();
        }

        // Each triangle corner's normal: the area-weighted normals of the triangles on that vertex that face within
        // SmoothCosine of this one's.
        /// <summary>A shape laid out three vertices a triangle with <see cref="CornerNormals"/>, which are a corner's,
        /// not a shared vertex's: given against the shared vertices, a vertex took another corner's normal and the
        /// winding that follows the normals turned triangles away, so a mounted part lost half its faces.</summary>
        internal static (Vector3[] Positions, Vector3[] Normals, int[] Indices) Corners(MeshAsset shape)
        {
            var normals = CornerNormals(shape);
            var positions = new Vector3[shape.Indices.Length];
            var indices = new int[shape.Indices.Length];
            for (int c = 0; c < indices.Length; c++)
            {
                positions[c] = shape.Vertices[shape.Indices[c]];
                indices[c] = c;
            }
            return (positions, normals, indices);
        }

        internal static Vector3[] CornerNormals(MeshAsset shape)
        {
            var v = shape.Vertices;
            var idx = shape.Indices;
            int count = shape.TriangleCount;
            var face = new Vector3[count];
            var on = new List<int>?[v.Length];
            for (int t = 0; t < count; t++)
            {
                face[t] = Vector3.Cross(v[idx[t * 3 + 1]] - v[idx[t * 3]], v[idx[t * 3 + 2]] - v[idx[t * 3]]);
                for (int k = 0; k < 3; k++) (on[idx[t * 3 + k]] ??= new()).Add(t);
            }
            var corners = new Vector3[count * 3];
            for (int t = 0; t < count; t++)
            {
                var unit = face[t].LengthSquared() > 0f ? Vector3.Normalize(face[t]) : Vector3.UnitY;
                for (int k = 0; k < 3; k++)
                {
                    var sum = Vector3.Zero;
                    foreach (int u in on[idx[t * 3 + k]]!)
                        if (face[u].LengthSquared() > 0f && Vector3.Dot(Vector3.Normalize(face[u]), unit) >= SmoothCosine) sum += face[u];
                    corners[t * 3 + k] = sum.LengthSquared() > 0f ? Vector3.Normalize(sum) : unit;
                }
            }
            return corners;
        }

        private static List<Flat> Parted(IEnumerable<Flat> flats)
        {
            var parts = new List<Flat>();
            foreach (var f in flats)
            {
                if (f.Triangles == 0) continue;
                if (Clearness(f.Material, f.Card) == Seen.Body) parts.AddRange(Bodies(f));
                else parts.Add(f);
            }
            return parts;
        }
    }
}
