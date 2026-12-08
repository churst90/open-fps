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
/// </summary>
public sealed class WorldPicture
{
    /// <summary>Something that moves, drawn as its shape at its pose. A person's position is their feet.</summary>
    /// <param name="Id">The host's id for it, which keeps its meshes from frame to frame.</param>
    /// <param name="Shape">Its triangles in its own frame; each triangle's surface indexes <paramref name="Materials"/>.</param>
    public readonly record struct Body(int Id, MeshAsset Shape, IReadOnlyList<string> Materials, Vector3 Position, Quaternion Rotation);

    // A piece's meshes and where they were last put. Keyed by the piece itself (pieces are shared between worlds
    // made from one another) and by which copy of it this is, for a piece placed twice.
    private sealed class Drawn
    {
        public int[] Meshes = Array.Empty<int>();
        // Made, though perhaps no meshes: a piece of boundaries alone has nothing to draw.
        public bool Built;
        public Vector3 Position;
        public Quaternion Rotation;
        public bool Seen;
    }

    private readonly Dictionary<(GeometryPiece Piece, int Copy), Drawn> _pieces = new();
    private readonly Queue<(GeometryPiece Piece, int Copy)> _waiting = new();
    private readonly Dictionary<int, (MeshAsset Shape, int[] Meshes)> _bodies = new();
    private readonly HashSet<int> _bodiesSeen = new();
    private TriangleWorld? _world;
    private Job? _job;
    // Each set's two textures in the scene, once it has arrived; and the meshes made before their set arrived.
    private readonly Dictionary<string, (int Color, int Normal, SurfaceTextures.Tier Tier)> _sets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<(int Mesh, LightCard Card, SurfaceSet Set)>> _flatUntil = new(StringComparer.Ordinal);
    private readonly List<string> _textureFailures = new();

    /// <summary>Runs a piece's sorting off the render thread: a niced thread in the game, in place in a test.</summary>
    public Action<Action> Runner { get; init; } = work => OpenFPS.Native.Platform.BackgroundPriority.RunLowered("Pictures", work);

    /// <summary>Pieces drawn, and pieces still waiting for their meshes.</summary>
    public int PiecesDrawn => _pieces.Values.Count(d => d.Built);
    public int PiecesWaiting => _pieces.Count - PiecesDrawn;

    /// <summary>The texture sets surfaces are drawn with; null draws every surface in its card's flat colour. One
    /// store for one scene: the store hands each set over once.</summary>
    public SurfaceTextures? Textures { get; init; }

    /// <summary>Sets in the scene, and why any could not be drawn with.</summary>
    public int SetsDrawn => _sets.Count;
    public IReadOnlyList<string> TextureFailures => _textureFailures;

    /// <summary>
    /// Brings the scene up to <paramref name="world"/> and <paramref name="bodies"/>: pieces gone are removed, pieces
    /// moved are placed, and new pieces sorted off this thread, one at a time, and made meshes while the budget lasts.
    /// </summary>
    public void Update(Scene scene, TriangleWorld? world, IReadOnlyList<Body>? bodies, double budgetMs = 4.0)
    {
        if (!ReferenceEquals(world, _world))
        {
            _world = world;
            Follow(scene, world ?? TriangleWorld.Empty);
        }
        Build(scene, budgetMs);
        Move(scene, bodies ?? Array.Empty<Body>());
        Arrive(scene);
    }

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
        foreach (var b in _bodies.Values) Remove(scene, b.Meshes);
        // The sets stay in the scene for whatever is drawn next; the meshes waiting for them are gone.
        _pieces.Clear(); _waiting.Clear(); _bodies.Clear(); _flatUntil.Clear();
        _job = null;
        _world = null;
    }

    private void Follow(Scene scene, TriangleWorld world)
    {
        foreach (var d in _pieces.Values) d.Seen = false;
        var copies = new Dictionary<GeometryPiece, int>(ReferenceEqualityComparer.Instance);
        foreach (ref readonly var inst in world.Instances)
        {
            if (inst.Piece.IsEmpty) continue;
            copies.TryGetValue(inst.Piece, out int copy);
            copies[inst.Piece] = copy + 1;
            var key = (inst.Piece, copy);
            if (!_pieces.TryGetValue(key, out var d))
            {
                _pieces[key] = d = new Drawn { Position = inst.Position, Rotation = inst.Rotation };
                _waiting.Enqueue(key);
            }
            d.Seen = true;
            if (d.Position != inst.Position || d.Rotation != inst.Rotation)
            {
                d.Position = inst.Position; d.Rotation = inst.Rotation;
                foreach (int m in d.Meshes) scene.Place(m, d.Position, d.Rotation);
            }
        }
        List<(GeometryPiece, int)>? gone = null;
        foreach (var (key, d) in _pieces)
            if (!d.Seen) { Remove(scene, d.Meshes); (gone ??= new()).Add(key); }
        if (gone == null) return;
        foreach (var key in gone) _pieces.Remove(key);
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
                    d.Meshes = Add(scene, parts);
                    d.Built = true;
                    foreach (int m in d.Meshes) scene.Place(m, d.Position, d.Rotation);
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

    private void Move(Scene scene, IReadOnlyList<Body> bodies)
    {
        _bodiesSeen.Clear();
        foreach (var b in bodies)
        {
            _bodiesSeen.Add(b.Id);
            if (!_bodies.TryGetValue(b.Id, out var held) || !ReferenceEquals(held.Shape, b.Shape))
            {
                if (held.Meshes != null) Remove(scene, held.Meshes);
                _bodies[b.Id] = held = (b.Shape, Add(scene, Flat.Of(b.Shape, b.Materials)));
            }
            foreach (int m in held.Meshes) scene.Place(m, b.Position, b.Rotation);
        }
        List<int>? gone = null;
        foreach (var (id, held) in _bodies)
            if (!_bodiesSeen.Contains(id)) { Remove(scene, held.Meshes); (gone ??= new()).Add(id); }
        if (gone != null) foreach (int id in gone) _bodies.Remove(id);
    }

    private int[] Add(Scene scene, List<Flat> parts)
    {
        var meshes = new List<int>(parts.Count);
        foreach (var p in parts)
        {
            var (color, rough, metal) = Look(p.Card);
            int m = scene.Mesh(p.Positions, p.Normals, p.Indices, color, rough, metal);
            if (m == 0) continue;
            meshes.Add(m);
            switch (Clearness(p.Material, p.Card))
            {
                case Seen.Sheet: scene.ClearSheet(m, p.Card.Color, p.Card.Roughness, p.Card.Transmission, p.Card.Ior); continue;
                case Seen.Body: continue;
            }
            if (Textures == null || !SurfaceSets.TryGet(p.Material, out var set) || !Textures.Want(set.Id)) continue;
            if (_sets.ContainsKey(set.Id)) Pattern(scene, m, p.Card, set);
            else
            {
                if (!_flatUntil.TryGetValue(set.Id, out var waiting)) _flatUntil[set.Id] = waiting = new();
                waiting.Add((m, p.Card, set));
            }
        }
        return meshes.ToArray();
    }

    private static void Remove(Scene scene, int[] meshes)
    {
        foreach (int m in meshes) scene.Remove(m);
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

    /// <summary>How a surface of <paramref name="material"/> with <paramref name="card"/> is drawn: a liquid, or the
    /// solid it freezes to, fills its shape; anything else light passes through is a sheet.</summary>
    internal static Seen Clearness(string material, LightCard card)
    {
        if (card.Transmission <= 0f) return Seen.Opaque;
        return Bodies.Contains(material) || Bodies.Contains(AcousticRegistry.Canonical(material)) ? Seen.Body : Seen.Sheet;
    }

    /// <summary>
    /// What a surface is drawn as in flat colours. Something light passes through is drawn as only what its surface
    /// reflects, Fresnel's ((n - 1) / (n + 1))^2 of its index on black, until it is drawn clear: a sheet at once, a
    /// body once stage 4's step 5 draws water.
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
        private readonly List<Vector3> _p = new(), _n = new();
        public Vector3[] Positions => _p.ToArray();
        public Vector3[] Normals => _n.ToArray();
        public int[] Indices => Enumerable.Range(0, _p.Count).ToArray();
        public int Triangles => _p.Count / 3;

        private Flat(LightCard card, string material) { Card = card; Material = material; }

        private void Add(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            float len = n.Length();
            if (len < 1e-9f) return;
            n /= len;
            _p.Add(a); _p.Add(b); _p.Add(c);
            _n.Add(n); _n.Add(n); _n.Add(n);
        }

        /// <summary>A piece's triangles, boxes and terrain, by material, in the piece's frame.</summary>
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
            return by.Values.Where(f => f.Triangles > 0).ToList();
        }

        /// <summary>A shape's triangles by surface, each surface the material at its index.</summary>
        public static List<Flat> Of(MeshAsset shape, IReadOnlyList<string> materials)
        {
            var by = new Dictionary<int, Flat>();
            var v = shape.Vertices;
            var idx = shape.Indices;
            for (int t = 0; t < shape.TriangleCount; t++)
            {
                int s = shape.TriangleSurface.Length > t ? shape.TriangleSurface[t] : 0;
                if (!by.TryGetValue(s, out var flat))
                {
                    string material = s < materials.Count ? materials[s] ?? "" : "";
                    var card = LightCards.Of(material);
                    if (card.Invisible) continue;
                    by[s] = flat = new Flat(card, material);
                }
                flat.Add(v[idx[t * 3]], v[idx[t * 3 + 1]], v[idx[t * 3 + 2]]);
            }
            return by.Values.Where(f => f.Triangles > 0).ToList();
        }
    }
}
