using System.Numerics;
using System.Runtime.InteropServices;
using OpenFPS.Materials;
using OpenFPS.Geometry;
using OpenFPS.Acoustics;
using OpenFPS.Physics;
using OpenFPS.Native.SteamAudio;
using PV = OpenFPS.Native.SteamAudio.Phonon.IPLVector3;
using Box = OpenFPS.Acoustics.AcousticBox;

namespace OpenFPS.Audio.SteamAudio;

/// <summary>
/// Builds and owns a Steam Audio <c>IPLScene</c> from the game's solid box colliders, for occlusion,
/// transmission and reflections: each box 8 vertices and 12 triangles with a material from
/// <see cref="AcousticRegistry"/>.
/// </summary>
public sealed class SteamAudioScene : IDisposable
{
    private readonly IntPtr _context;
    private IntPtr _scene;
    private IntPtr _mesh;
    /// <summary>The handle is someone else's: see <see cref="Borrowed"/>.</summary>
    private bool _borrowed;

    // ── Which ray tracer a context's scenes use ─────────────────────────────────────────────────
    //
    // Embree where it starts (docs/GEOMETRY.md 2.4 and 6.4: a quarter of the build time, faster traces,
    // and the only tracer that handles instanced tile sub-scenes), the default where it does not. Per
    // context. A simulator must be made for the type of the scenes it will be given (TypeFor).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<IntPtr, IntPtr> EmbreeDevices = new();

    /// <summary>Makes this context's scenes Embree scenes. False, and the default tracer stays, if Embree
    /// does not start here (an ARM machine: Steam Audio carries Embree for x86 and x64 only).</summary>
    public static bool UseEmbree(IntPtr context)
    {
        if (EmbreeDevices.ContainsKey(context)) return true;
        try
        {
            var settings = new Phonon.IPLEmbreeDeviceSettings();
            if (Phonon.iplEmbreeDeviceCreate(context, ref settings, out IntPtr device) != Phonon.IPL_STATUS_SUCCESS || device == IntPtr.Zero)
                return false;
            EmbreeDevices[context] = device;
            return true;
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { return false; }
    }

    /// <summary>The scene type of a context's scenes.</summary>
    public static int TypeFor(IntPtr context)
        => EmbreeDevices.ContainsKey(context) ? Phonon.IPL_SCENETYPE_EMBREE : Phonon.IPL_SCENETYPE_DEFAULT;

    /// <summary>A new, empty scene of the context's type, or zero.</summary>
    internal static IntPtr CreateScene(IntPtr context)
    {
        var settings = new Phonon.IPLSceneSettings { type = TypeFor(context) };
        if (EmbreeDevices.TryGetValue(context, out var device)) settings.embreeDevice = device;
        return Phonon.iplSceneCreate(context, ref settings, out IntPtr scene) == Phonon.IPL_STATUS_SUCCESS ? scene : IntPtr.Zero;
    }

    /// <summary>
    /// A scene whose handle belongs to someone else (TileSceneSet's top scenes, used in turn): this
    /// object carries it to the simulators and the reflection search, and never releases it.
    /// </summary>
    internal static SteamAudioScene Borrowed(IntPtr context, IntPtr scene) => new(context) { _scene = scene, _borrowed = true };

    /// <summary>
    /// A borrowed scene whose owner is about to release the handle: from now on this object is not built,
    /// so a holder that kept it past its hand-over (a retired scene, a tracer made late) gets nothing
    /// instead of a freed handle.
    /// </summary>
    internal void Revoke() { if (_borrowed) _scene = IntPtr.Zero; }

    /// <summary>The boxes a borrowed scene now holds, for <see cref="Solids"/>.</summary>
    internal void SetGeometry(IReadOnlyList<Box> boxes)
    {
        var solids = new List<EarlyReflections.Solid>(boxes.Count);
        foreach (var b in boxes)
        {
            if (b.Size.X <= 0 || b.Size.Y <= 0 || b.Size.Z <= 0) continue;
            solids.Add(new EarlyReflections.Solid(b.Center, b.Size, b.Rotation, b.Material));
        }
        Solids = solids;
    }

    public IntPtr Handle => _scene;
    public bool IsBuilt => _scene != IntPtr.Zero;

    /// <summary>The boxes the scene was built from, as the reflection search takes them
    /// (EarlyReflections): the listener's trace works out from them which of its early energy the
    /// placed copies carry (EarlyCopies). Empty before <see cref="Build"/>.</summary>
    public IReadOnlyList<EarlyReflections.Solid> Solids { get; private set; } = Array.Empty<EarlyReflections.Solid>();

    public SteamAudioScene(IntPtr context) => _context = context;

    /// <summary>
    /// The solid box colliders of a world as scene geometry, one <see cref="Box"/> each where it stands
    /// with its material; non-box solids are skipped (<see cref="AcousticBoxes.FromWorld"/>, where the rule
    /// lives so the server can ask it without this project).
    /// </summary>
    public static List<Box> BoxesFromWorld(IAcousticWorld world) => AcousticBoxes.FromWorld(world);

    /// <summary>
    /// The scene without its open ground: every thin slab at ground level with open sky over it (road,
    /// pavement, lawn, the ground itself, and the narrow or sloped ground a body steps onto: kerb, gutter,
    /// threshold, ramp). Floors under a ceiling and everything higher stay.
    ///
    /// For the trace from the listener's position (TracedReverb), which plays every sound as if from
    /// where the listener stands: its ground bounce, head to floor and back, put a copy of every voice
    /// 9-15 ms behind it at -2 to -7 dB, a small room ("they sound like they're in a room when they
    /// aren't", capture of 2026-09-27). A source's own ground reflection is modelled with the source.
    /// </summary>
    public static List<Box> WithoutOpenGround(IReadOnlyList<Box> boxes, GroundHeights? ground = null)
    {
        var ext = new (Vector3 Min, Vector3 Max)[boxes.Count];
        for (int i = 0; i < boxes.Count; i++) ext[i] = WorldExtents(boxes[i]);
        var kept = new List<Box>(boxes.Count);
        var floorAt = FloorOf(boxes);
        for (int i = 0; i < boxes.Count; i++)
            if (!IsOpenGround(boxes[i], ext[i], ext, ground, floorAt)) kept.Add(boxes[i]);
        return kept;
    }

    /// <summary>
    /// The broad level slabs of the scene filed in a grid: <c>floorAt(x, z, maxTop)</c> is the top of the
    /// highest of them under (x, z) that is no higher than <c>maxTop</c>, or minus infinity. What a kerb
    /// lies on when it lies on a road slab and not on the ground itself.
    /// </summary>
    internal static Func<float, float, float, float> FloorOf(IReadOnlyList<Box> boxes)
    {
        const float cell = 16f;
        var grid = new Dictionary<(int, int), List<(Vector3 Min, Vector3 Max)>>();
        foreach (var b in boxes)
        {
            if (b.Size.X < 1f || b.Size.Z < 1f || b.Size.Y > SlabThickness) continue;
            if (MathF.Abs(Vector3.Transform(Vector3.UnitY, b.Rotation).Y) < 0.99f) continue;
            var (lo, hi) = WorldExtents(b);
            for (int cx = (int)MathF.Floor(lo.X / cell); cx <= (int)MathF.Floor(hi.X / cell); cx++)
                for (int cz = (int)MathF.Floor(lo.Z / cell); cz <= (int)MathF.Floor(hi.Z / cell); cz++)
                {
                    if (!grid.TryGetValue((cx, cz), out var l)) grid[(cx, cz)] = l = new List<(Vector3, Vector3)>();
                    l.Add((lo, hi));
                }
        }
        return (x, z, maxTop) =>
        {
            float best = float.NegativeInfinity;
            if (grid.TryGetValue(((int)MathF.Floor(x / cell), (int)MathF.Floor(z / cell)), out var l))
                foreach (var (lo, hi) in l)
                    if (hi.Y <= maxTop && hi.Y > best && x >= lo.X && x <= hi.X && z >= lo.Z && z <= hi.Z) best = hi.Y;
            return best;
        };
    }

    /// <summary>How thin a slab is to count as a floor rather than a block, metres.</summary>
    private const float SlabThickness = 0.5f;
    /// <summary>Anything this far over a slab's top covers it; less is laid on it (a road on the ground).</summary>
    private const float Headroom = 1.5f;
    /// <summary>
    /// The highest a slab's top may be and still be the ground, metres. A roof is a thin slab with the
    /// sky over it too, and it is the ceiling of the room under it: left out, a top-floor room would
    /// lose its own ceiling from its sound.
    /// </summary>
    private const float GroundLevel = 1.0f;

    internal static bool IsOpenGround(in Box b, (Vector3 Min, Vector3 Max) own, (Vector3 Min, Vector3 Max)[] all, GroundHeights? ground = null,
                                      Func<float, float, float, float>? floorAt = null)
        => IsOpenGround(b, own, (x, z, above) =>
        {
            foreach (var (omin, omax) in all)
            {
                if (omin.Y < above) continue;
                if (x >= omin.X && x <= omax.X && z >= omin.Z && z <= omax.Z) return true;
            }
            return false;
        }, ground, floorAt);

    /// <summary>Anything this high or higher could stand over a slab of open ground (its top at most
    /// <see cref="GroundLevel"/>, cover at least <see cref="Headroom"/> over that).</summary>
    internal const float LowestCover = Headroom;

    /// <summary>The same test, asking <paramref name="coveredAt"/>(x, z, lowest) whether anything whose
    /// underside is at least <c>lowest</c> stands over the point (x, z).</summary>
    internal static bool IsOpenGround(in Box b, (Vector3 Min, Vector3 Max) own, Func<float, float, float, bool> coveredAt,
                                      GroundHeights? ground = null, Func<float, float, float, float>? floorAt = null)
    {
        if (b.Size.Y > SlabThickness) return false;
        // Turned so that a body could not walk on its top, it is not a floor (a wall, a fence panel on its side).
        // A slab turned over is the same slab: either Y face may be the top.
        var up = Vector3.Transform(Vector3.UnitY, b.Rotation);
        if (MathF.Abs(up.Y) < SolidContact.WalkableCos) return false;
        bool broadAndLevel = b.Size.X >= 1f && b.Size.Z >= 1f && MathF.Abs(up.Y) >= 0.99f;
        var (min, max) = own;
        float top = max.Y;
        if (broadAndLevel)
        {
            // At ground level where it lies: on terrain, the ground's own height under its middle.
            float groundY = ground?.At((min.X + max.X) * 0.5f, (min.Z + max.Z) * 0.5f) ?? 0f;
            if (top > groundY + GroundLevel) return false;
        }
        else if (!RestsOnGround(b, MathF.Sign(up.Y), ground, floorAt)) return false;
        // Open to the sky over most of it: the middle and four points halfway to the corners.
        var c = (min + max) * 0.5f;
        var q = (max - min) * 0.25f;
        Span<Vector2> pts = stackalloc Vector2[]
        {
            new(c.X, c.Z), new(c.X - q.X, c.Z - q.Z), new(c.X + q.X, c.Z - q.Z),
            new(c.X - q.X, c.Z + q.Z), new(c.X + q.X, c.Z + q.Z),
        };
        int open = 0;
        foreach (var p in pts)
            if (!coveredAt(p.X, p.Y, top + Headroom)) open++;
        return open >= 3;
    }

    /// <summary>
    /// Whether a narrow or sloped slab is stood on, judged where it lies: at its four top corners and its
    /// middle, each against the ground at that point. Nowhere may its top be more than <see cref="GroundLevel"/>
    /// over the ground there (a roof, a deck), and at one point at least it must rest, its underside no more
    /// than <see cref="RestGap"/> over the ground or over a broad slab lying on it (a kerb on a road; a rail on posts does not) with its
    /// top within a step of it (a body walks up onto it; the rest of a ramp may climb). A bench seat, a table
    /// top and a low wall's top are higher than a step and stay.
    /// </summary>
    private static bool RestsOnGround(in Box b, float upSign, GroundHeights? ground, Func<float, float, float, float>? floorAt)
    {
        var h = b.Size * 0.5f;
        bool rests = false;
        for (int i = 0; i < 5; i++)
        {
            float lx = i == 4 ? 0f : ((i & 1) == 0 ? -h.X : h.X);
            float lz = i == 4 ? 0f : ((i & 2) == 0 ? -h.Z : h.Z);
            var top = b.Center + Vector3.Transform(new Vector3(lx, upSign * h.Y, lz), b.Rotation);
            var under = b.Center + Vector3.Transform(new Vector3(lx, -upSign * h.Y, lz), b.Rotation);
            float g = ground?.At(top.X, top.Z) ?? 0f;
            if (top.Y > g + GroundLevel) return false;
            // What it lies on: the ground, or a broad slab laid on it (a road) that its underside meets.
            float floor = MathF.Max(g, floorAt?.Invoke(top.X, top.Z, under.Y + RestGap) ?? float.NegativeInfinity);
            if (top.Y <= floor + BodyConstants.StepHeight && under.Y <= floor + RestGap) rests = true;
        }
        return rests;
    }

    /// <summary>How far over the ground a slab's underside may be and still rest on it, metres: an eighth of a
    /// step, 5 cm, the ground's own unevenness under a piece laid on it. A kerb on a road slab, a threshold and
    /// a railway's rails on their ballast are within it; a rail on posts hangs clear and stays in the trace.</summary>
    private const float RestGap = BodyConstants.StepHeight * 0.125f;

    internal static (Vector3 Min, Vector3 Max) WorldExtents(in Box b)
    {
        var h = b.Size * 0.5f;
        var min = new Vector3(float.MaxValue); var max = new Vector3(float.MinValue);
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? -h.X : h.X, (i & 2) == 0 ? -h.Y : h.Y, (i & 4) == 0 ? -h.Z : h.Z);
            var w = b.Center + Vector3.Transform(corner, b.Rotation);
            min = Vector3.Min(min, w); max = Vector3.Max(max, w);
        }
        return (min, max);
    }

    public void Build(IReadOnlyList<Box> boxes, IReadOnlyList<OpenFPS.Geometry.SolidSpec>? terrains = null)
    {
        Release();
        _scene = CreateScene(_context);
        if (_scene == IntPtr.Zero) return;

        var solids = new List<EarlyReflections.Solid>(boxes.Count);
        foreach (var b in boxes)
            if (b.Size.X > 0 && b.Size.Y > 0 && b.Size.Z > 0) solids.Add(new EarlyReflections.Solid(b.Center, b.Size, b.Rotation, b.Material));
        Solids = solids;

        _mesh = AddMesh(_scene, boxes, terrains);
        Phonon.iplSceneCommit(_scene);
    }

    /// <summary>
    /// The boxes as one static mesh, added to <paramref name="scene"/> (not committed); zero if there are
    /// none. Vertices in Steam Audio's frame.
    /// </summary>
    internal static IntPtr AddMesh(IntPtr scene, IReadOnlyList<Box> boxes,
                                   IReadOnlyList<OpenFPS.Geometry.SolidSpec>? terrains = null)
    {
        IntPtr mesh = IntPtr.Zero;
        var verts = new List<PV>();
        var tris = new List<Phonon.IPLTriangle>();
        var triMat = new List<int>();
        var materials = new List<Phonon.IPLMaterial>();
        var matIndexByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        var plan = PlanOf(boxes);
        for (int i = 0; i < boxes.Count; i++)
        {
            var b = boxes[i];
            if (b.Size.X <= 0 || b.Size.Y <= 0 || b.Size.Z <= 0) continue;
            int mi = MaterialIndex(b, materials, matIndexByName);
            if (!plan.Members.TryGetValue(i, out var member))
            {
                AppendBox(b, verts, tris, triMat, mi);
                continue;
            }
            // A layer of a construction: its narrow sides as they are, its broad faces as the plan has them.
            AppendBox(b, verts, tris, triMat, mi, member.Axis);
            AppendFaces(b.Material, member, Vector3.Zero, verts, tris, triMat, materials, matIndexByName);
        }
        if (terrains != null)
            foreach (var t in terrains)
                if (t.Terrain != null)
                    SceneTerrain.Append(t, Vector3.Zero, verts, tris, triMat,
                                        (name, panel) => MaterialIndex(name, panel, default, materials, matIndexByName));
        if (tris.Count == 0) return IntPtr.Zero;

        var vArr = verts.ToArray();
        var tArr = tris.ToArray();
        var miArr = triMat.ToArray();
        var mArr = materials.ToArray();

        var hV = GCHandle.Alloc(vArr, GCHandleType.Pinned);
        var hT = GCHandle.Alloc(tArr, GCHandleType.Pinned);
        var hMI = GCHandle.Alloc(miArr, GCHandleType.Pinned);
        var hM = GCHandle.Alloc(mArr, GCHandleType.Pinned);
        try
        {
            var meshS = new Phonon.IPLStaticMeshSettings
            {
                numVertices = vArr.Length, numTriangles = tArr.Length, numMaterials = mArr.Length,
                vertices = hV.AddrOfPinnedObject(), triangles = hT.AddrOfPinnedObject(),
                materialIndices = hMI.AddrOfPinnedObject(), materials = hM.AddrOfPinnedObject(),
            };
            if (Phonon.iplStaticMeshCreate(scene, ref meshS, out mesh) == Phonon.IPL_STATUS_SUCCESS)
                Phonon.iplStaticMeshAdd(mesh, scene);
            else mesh = IntPtr.Zero;
        }
        finally { hV.Free(); hT.Free(); hMI.Free(); hM.Free(); }
        return mesh;
    }

    /// <summary>
    /// A tile's solids from the triangle store (docs/GEOMETRY.md stage 1) as one static mesh, added to
    /// <paramref name="scene"/> (not committed): the solids whose open-ground flag is
    /// <paramref name="openGround"/>, in the piece's own frame (an instance places it at the tile's
    /// corner), each solid's corners shared by its triangles, the same materials the boxes made. Zero if
    /// there are none. The triangles are wound as the box mesh was in Steam Audio's frame.
    /// </summary>
    internal static IntPtr AddPieceMesh(IntPtr scene, OpenFPS.Geometry.GeometryPiece piece, bool openGround, LayerLookup? layers = null)
    {
        var verts = new List<PV>();
        var tris = new List<Phonon.IPLTriangle>();
        var triMat = new List<int>();
        var materials = new List<Phonon.IPLMaterial>();
        var matIndexByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        Span<Vector3> corners = stackalloc Vector3[64];
        for (int s = 0; s < piece.SolidCount; s++)
        {
            ref readonly var rec = ref piece.Solid(s);
            var surface = piece.Surfaces[rec.Surface];
            if (surface.Is(OpenFPS.Geometry.SurfaceFlags.OpenGround) != openGround) continue;
            int mi = MaterialIndex(surface.Material, surface.Construction.PanelSize, surface.Construction.Build, materials, matIndexByName,
                                    surface.Construction.Rests);
            var member = layers?.Of(rec.Owner, rec.PlacedAt, rec.BoxSize);
            int first = verts.Count, unique = 0;
            // Traced no thinner than Steam Audio's step past a hit (MinTracedThicknessMetres).
            bool box = rec.BoxSize.X > 0f && rec.BoxSize.Y > 0f && rec.BoxSize.Z > 0f;
            Vector3 boxCentre = rec.BoxCentre, boxSize = rec.BoxSize;
            Quaternion boxTurn = rec.BoxRotation;
            int Corner(Vector3 v, Span<Vector3> seen, ref int n)
            {
                // Only the first corners are kept to share: past them a solid's corners are each its own. Read
                // past them, a solid of more than 64 (a swept kerb) threw, and no tile scene was made on the places.
                for (int k = 0; k < Math.Min(n, seen.Length); k++) if (seen[k] == v) return first + k;
                if (n < seen.Length) seen[n] = v;
                verts.Add(Phonon.World(box ? TracedPoint(v, boxCentre, boxSize, boxTurn) : v));
                return first + n++;
            }
            foreach (int t in piece.TrianglesOf(s))
            {
                ref readonly var tr = ref piece.Triangle(t);
                // A layer of a construction shows its broad faces as the plan has them (added below).
                if (member != null && Constructions.Parallel(Vector3.Normalize(tr.Normal), member.Normal)) continue;
                int a = Corner(tr.V0, corners, ref unique), b = Corner(tr.V0 + tr.E1, corners, ref unique), c = Corner(tr.V0 + tr.E2, corners, ref unique);
                // Outward in the game's frame; Steam Audio's frame is mirrored, and the box mesh was wound
                // for that frame: the same triangle the other way round.
                tris.Add(new Phonon.IPLTriangle { i0 = a, i1 = c, i2 = b });
                triMat.Add(mi);
            }
            if (member != null) AppendFaces(surface.Material, member, piece.Origin, verts, tris, triMat, materials, matIndexByName);
        }
        // The tile's ground is open ground.
        if (openGround && piece.Terrain != null)
        {
            var spec = new OpenFPS.Geometry.SolidSpec(piece.TerrainOwner, default, Quaternion.Identity, Vector3.Zero, default,
                                                             Terrain: piece.Terrain);
            // The terrain's corner in the piece's frame: the spec's corner is its position less half the tile.
            spec = spec with { Position = piece.TerrainOffset + new Vector3(piece.Terrain.Size * 0.5f, 0f, piece.Terrain.Size * 0.5f) };
            SceneTerrain.Append(spec, Vector3.Zero, verts, tris, triMat,
                                (name, panel) => MaterialIndex(name, panel, default, materials, matIndexByName));
        }
        if (tris.Count == 0) return IntPtr.Zero;
        var vArr = verts.ToArray(); var tArr = tris.ToArray(); var miArr = triMat.ToArray(); var mArr = materials.ToArray();
        var hV = GCHandle.Alloc(vArr, GCHandleType.Pinned);
        var hT = GCHandle.Alloc(tArr, GCHandleType.Pinned);
        var hMI = GCHandle.Alloc(miArr, GCHandleType.Pinned);
        var hM = GCHandle.Alloc(mArr, GCHandleType.Pinned);
        try
        {
            var meshS = new Phonon.IPLStaticMeshSettings
            {
                numVertices = vArr.Length, numTriangles = tArr.Length, numMaterials = mArr.Length,
                vertices = hV.AddrOfPinnedObject(), triangles = hT.AddrOfPinnedObject(),
                materialIndices = hMI.AddrOfPinnedObject(), materials = hM.AddrOfPinnedObject(),
            };
            if (Phonon.iplStaticMeshCreate(scene, ref meshS, out IntPtr mesh) != Phonon.IPL_STATUS_SUCCESS) return IntPtr.Zero;
            Phonon.iplStaticMeshAdd(mesh, scene);
            return mesh;
        }
        finally { hV.Free(); hT.Free(); hMI.Free(); hM.Free(); }
    }

    /// <summary>The thickness a body's panels are taken to have, metres: sheet steel and plastic of a car's skin.</summary>
    internal const float ShellPanelMetres = 0.001f;

    /// <summary>The power a shell face's wanted crossing gain is raised to for the material that gives it.</summary>
    internal const float ShellCrossingExponent = 1.5f;

    /// <summary>
    /// A vehicle's body shell (docs/GEOMETRY.md stage 6) as one static mesh in <paramref name="scene"/> (not
    /// committed), in the vehicle's own frame: an instance places it. Each face has its material at its
    /// real thickness (glass 4 mm, CarWindow.GlassThicknessM; the rest a sheet), so a sound crossing the
    /// body loses what the glass and the doors lose. Wound as the tile meshes are, for the mirrored frame.
    /// </summary>
    internal static IntPtr AddShellMesh(IntPtr scene, OpenFPS.Sound.VehicleBodyShell body,
                                        (float Low, float Mid, float High)? crossing = null)
    {
        var mesh = body.Shell.Mesh;
        var materials = new List<Phonon.IPLMaterial>();
        var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int faces = Enum.GetValues<OpenFPS.Geometry.BodyFace>().Length;
        var faceMat = new int[faces];
        for (int f = 0; f < faces; f++)
        {
            string name = body.Materials[f];
            float t = (OpenFPS.Geometry.BodyFace)f == OpenFPS.Geometry.BodyFace.Glass ? OpenFPS.Sound.CarWindow.GlassThicknessM : ShellPanelMetres;
            // With a loss given, a face lets through that and no more at one crossing: the cabin's, from the model
            // of what a body takes off the street (CabinWalls.LossDb). MaterialIndex's gains are raised to 2/3 and a
            // crossing is traced as three hits, hence the exponent (measured, docs/PHYSICS_BOUNDARY.md 18.15).
            faceMat[f] = crossing is { } c
                ? MaterialIndex(name, (MathF.Pow(c.Low, ShellCrossingExponent), MathF.Pow(c.Mid, ShellCrossingExponent),
                                       MathF.Pow(c.High, ShellCrossingExponent)), materials, byName)
                : MaterialIndex(name, new Vector3(1f, 1f, t), default, materials, byName);
        }
        var verts = new PV[mesh.Vertices.Length];
        for (int i = 0; i < verts.Length; i++) verts[i] = Phonon.World(mesh.Vertices[i]);
        int n = mesh.TriangleCount;
        var tris = new Phonon.IPLTriangle[n];
        var triMat = new int[n];
        for (int t = 0; t < n; t++)
        {
            tris[t] = new Phonon.IPLTriangle { i0 = mesh.Indices[t * 3], i1 = mesh.Indices[t * 3 + 2], i2 = mesh.Indices[t * 3 + 1] };
            triMat[t] = faceMat[Math.Min(faces - 1, (int)mesh.TriangleSurface[t])];
        }
        var mArr = materials.ToArray();
        var hV = GCHandle.Alloc(verts, GCHandleType.Pinned);
        var hT = GCHandle.Alloc(tris, GCHandleType.Pinned);
        var hMI = GCHandle.Alloc(triMat, GCHandleType.Pinned);
        var hM = GCHandle.Alloc(mArr, GCHandleType.Pinned);
        try
        {
            var meshS = new Phonon.IPLStaticMeshSettings
            {
                numVertices = verts.Length, numTriangles = n, numMaterials = mArr.Length,
                vertices = hV.AddrOfPinnedObject(), triangles = hT.AddrOfPinnedObject(),
                materialIndices = hMI.AddrOfPinnedObject(), materials = hM.AddrOfPinnedObject(),
            };
            if (Phonon.iplStaticMeshCreate(scene, ref meshS, out IntPtr made) != Phonon.IPL_STATUS_SUCCESS) return IntPtr.Zero;
            Phonon.iplStaticMeshAdd(made, scene);
            return made;
        }
        finally { hV.Free(); hT.Free(); hMI.Free(); hM.Free(); }
    }

    /// <summary>Steam Audio's three band centres (phonon.h, IPLMaterial): what its absorption figures
    /// mean. Its transmission figures are the mixer's bands instead; see MaterialIndex.</summary>
    public static readonly (float Low, float Mid, float High) SteamAudioBandsHz = (400f, 2500f, 15000f);

    /// <summary>
    /// A material per (name, what the box lets through): what a wall lets through depends on its mass,
    /// stiffness and build, not only its material
    /// (<see cref="WallTransmission.BandGains(string, Vector3, WallBuild, int)"/>, as the hand-rolled tracer).
    ///
    /// The transmission triple is the mixer's three bands (<see cref="AcousticBands"/>), not Steam
    /// Audio's: the direct simulation only multiplies these along its rays, and the engine applies the
    /// products in the mixer's EQ. Absorption is read by the reflection simulation at Steam Audio's
    /// centres.
    ///
    /// Per face, hence the power 2/3: Steam Audio's direct simulator casts transmission rays alternately
    /// from listener and source, multiplies every face's transmission and takes the square root of the
    /// product (core/src/core/direct_simulator.cpp), so a single box is three hits and one wall loses
    /// exactly its own figure. n boxes in a row lose (2n + 1)/3 of one each: two walls 5/3 (measured),
    /// not 2. (open-fps-patches 5.) Three hits only if the box is thicker than the rays' step past a hit:
    /// see <see cref="MinTracedThicknessMetres"/>.
    /// </summary>
    private static int MaterialIndex(in Box b, List<Phonon.IPLMaterial> materials, Dictionary<string, int> byName)
        => MaterialIndex(b.Material, b.Size, b.Build, materials, byName, b.Rests);

    private static int MaterialIndex(string? material, Vector3 size, WallBuild build, List<Phonon.IPLMaterial> materials, Dictionary<string, int> byName,
                                     int rests = 0)
        => MaterialIndex(material, WallTransmission.BandGains(string.IsNullOrEmpty(material) ? "Generic" : material, size, build, rests), materials, byName);

    /// <summary>A material of this name's surface letting through <paramref name="gains"/> (a construction's).</summary>
    private static int MaterialIndex(string? material, (float Low, float Mid, float High) gains, List<Phonon.IPLMaterial> materials, Dictionary<string, int> byName)
    {
        string name = string.IsNullOrEmpty(material) ? "Generic" : material;
        var (tl, tm, th) = gains;
        // Keyed on what it does, to a hundredth of a decibel: boxes that let the same through share one.
        static string Q(float g) => MathF.Round(20f * MathF.Log10(MathF.Max(1e-9f, g)), 2)
                                        .ToString(System.Globalization.CultureInfo.InvariantCulture);
        string key = name + "@" + Q(tl) + "/" + Q(tm) + "/" + Q(th);
        if (byName.TryGetValue(key, out int idx)) return idx;
        var p = AcousticRegistry.GetProperties(name);
        float Abs(float hz) => AcousticRegistry.AtFrequency(p.AbsorptionLow, p.AbsorptionMid, p.AbsorptionHigh, hz);
        materials.Add(new Phonon.IPLMaterial
        {
            absLow = Abs(SteamAudioBandsHz.Low), absMid = Abs(SteamAudioBandsHz.Mid), absHigh = Abs(SteamAudioBandsHz.High),
            scattering = p.Scattering,
            transLow = MathF.Pow(tl, 2f / 3f), transMid = MathF.Pow(tm, 2f / 3f), transHigh = MathF.Pow(th, 2f / 3f),
        });
        idx = materials.Count - 1;
        byName[key] = idx;
        return idx;
    }

    // Box corner offsets (half-extents), then the 12 triangles, wound outward in Steam Audio's frame.
    private static readonly Vector3[] _corner =
    {
        new(-1,-1,-1), new(1,-1,-1), new(1,1,-1), new(-1,1,-1),
        new(-1,-1, 1), new(1,-1, 1), new(1,1, 1), new(-1,1, 1),
    };
    private static readonly int[] _faceIdx =
    {
        0,1,2, 0,2,3,   // -Z
        4,6,5, 4,7,6,   // +Z
        0,3,7, 0,7,4,   // -X
        1,5,6, 1,6,2,   // +X
        0,4,5, 0,5,1,   // -Y
        3,2,6, 3,6,7,   // +Y
    };

    /// <summary>
    /// The thinnest a box is traced, metres. Steam Audio's transmission rays step about 2 cm past each hit
    /// (AudioLab --thin-panel: a glass panel 19 mm thick lost a third of its decibels, one 21 mm thick the
    /// whole), so a thinner box was crossed as two faces where <see cref="MaterialIndex"/> counts on three:
    /// a 12 mm glass front door passed -12/-19/-30 dB against its -18/-28/-45. A thinner box is traced this
    /// thick about its middle, which a ray at any angle crosses in more than the step; what it lets through
    /// stays its true size's.
    /// </summary>
    internal const float MinTracedThicknessMetres = 0.03f;

    /// <summary>A box's size as traced: its thinnest side raised to <see cref="MinTracedThicknessMetres"/>.</summary>
    internal static Vector3 TracedSize(Vector3 size)
    {
        if (size.X <= size.Y && size.X <= size.Z) size.X = MathF.Max(size.X, MinTracedThicknessMetres);
        else if (size.Y <= size.Z) size.Y = MathF.Max(size.Y, MinTracedThicknessMetres);
        else size.Z = MathF.Max(size.Z, MinTracedThicknessMetres);
        return size;
    }

    /// <summary>A point of a solid moved as <see cref="TracedSize"/> grows its box (centre, size and turn in
    /// one frame): stretched along the thin side about the middle, unchanged when the box is thick enough.</summary>
    internal static Vector3 TracedPoint(Vector3 point, Vector3 centre, Vector3 size, Quaternion rotation)
    {
        var traced = TracedSize(size);
        if (traced == size) return point;
        var q = rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(rotation);
        var local = Vector3.Transform(point - centre, Quaternion.Inverse(q));
        local *= new Vector3(traced.X / MathF.Max(1e-6f, size.X), traced.Y / MathF.Max(1e-6f, size.Y), traced.Z / MathF.Max(1e-6f, size.Z));
        return centre + Vector3.Transform(local, q);
    }


    /// <summary>The local axis each face of <see cref="_faceIdx"/> faces along: -Z, +Z, -X, +X, -Y, +Y.</summary>
    private static readonly int[] _faceAxis = { 2, 2, 0, 0, 1, 1 };

    /// <summary>A box's twelve triangles, or without the two faces across <paramref name="skipAxis"/> (a
    /// layer of a construction, whose broad faces come from its plan).</summary>
    private static void AppendBox(Box b, List<PV> verts, List<Phonon.IPLTriangle> tris, List<int> triMat, int mi, int skipAxis = -1)
    {
        int baseIdx = verts.Count;
        Vector3 half = TracedSize(b.Size) * 0.5f;
        for (int c = 0; c < 8; c++)
        {
            Vector3 local = _corner[c] * half;
            Vector3 world = b.Center + Vector3.Transform(local, b.Rotation);
            verts.Add(Phonon.World(world));   // Steam Audio's z runs the other way: see Phonon.World
        }
        for (int f = 0; f < _faceIdx.Length; f += 3)
        {
            if (_faceAxis[f / 6] == skipAxis) continue;
            tris.Add(new Phonon.IPLTriangle { i0 = baseIdx + _faceIdx[f], i1 = baseIdx + _faceIdx[f + 1], i2 = baseIdx + _faceIdx[f + 2] });
            triMat.Add(mi);
        }
    }

    /// <summary>
    /// A construction's layer's broad faces as its plan has them (LayeredFaces): each rectangle open to
    /// the air, with the layer's own surface and what the whole construction lets through there.
    /// <paramref name="origin"/> is subtracted (a tile's piece is in its own frame).
    /// </summary>
    private static void AppendFaces(string? material, LayeredFaces.Member member, Vector3 origin, List<PV> verts,
                                    List<Phonon.IPLTriangle> tris, List<int> triMat,
                                    List<Phonon.IPLMaterial> materials, Dictionary<string, int> byName)
    {
        foreach (var f in member.Faces)
        {
            int mi = MaterialIndex(material, (f.Gains.X, f.Gains.Y, f.Gains.Z), materials, byName);
            Vector3 a = f.A, b = f.B, c = f.C, d = f.D;
            // Wound outward in the game's frame, then turned round for Steam Audio's mirrored one.
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), f.Outward) < 0f) (b, d) = (d, b);
            int i = verts.Count;
            verts.Add(Phonon.World(a - origin)); verts.Add(Phonon.World(b - origin));
            verts.Add(Phonon.World(c - origin)); verts.Add(Phonon.World(d - origin));
            tris.Add(new Phonon.IPLTriangle { i0 = i, i1 = i + 2, i2 = i + 1 });
            tris.Add(new Phonon.IPLTriangle { i0 = i, i1 = i + 3, i2 = i + 2 });
            triMat.Add(mi); triMat.Add(mi);
        }
    }

    /// <summary>The constructions among a scene's boxes (LayeredFaces): door leaves and shaped solids are
    /// never layers.</summary>
    internal static LayeredFaces.Plan PlanOf(IReadOnlyList<Box> boxes, ISet<int>? leaves = null)
    {
        var solids = new LayeredFaces.Solid[boxes.Count];
        for (int i = 0; i < boxes.Count; i++)
        {
            var b = boxes[i];
            bool hung = b.Hung || (leaves != null && b.EntityId != 0 && leaves.Contains(b.EntityId));
            solids[i] = new LayeredFaces.Solid(b.Center, b.Size, b.Rotation, string.IsNullOrEmpty(b.Material) ? "Generic" : b.Material,
                                               b.Build, Bonds: !hung && b.Form == null);
        }
        return LayeredFaces.Make(solids);
    }

    /// <summary>
    /// A plan's layers found by the solid a tile's piece holds (its owner, where it was placed, its size),
    /// for <see cref="AddPieceMesh"/>.
    /// </summary>
    internal sealed class LayerLookup
    {
        private readonly Dictionary<(int, Vector3, Vector3), LayeredFaces.Member> _byPlace = new();
        public LayeredFaces.Plan Plan { get; }
        public static readonly LayerLookup Empty = new(new List<Box>(), LayeredFaces.Plan.Empty);

        public LayerLookup(IReadOnlyList<Box> boxes, LayeredFaces.Plan plan)
        {
            Plan = plan;
            foreach (var (i, m) in plan.Members) _byPlace[(boxes[i].EntityId, boxes[i].Center, boxes[i].Size)] = m;
        }

        public LayeredFaces.Member? Of(int owner, Vector3 placedAt, Vector3 size)
            => _byPlace.Count > 0 && _byPlace.TryGetValue((owner, placedAt, size), out var m) ? m : null;
    }

    private void Release()
    {
        if (_borrowed) return;
        if (_mesh != IntPtr.Zero) Phonon.iplStaticMeshRelease(ref _mesh);
        if (_scene != IntPtr.Zero) Phonon.iplSceneRelease(ref _scene);
        _mesh = IntPtr.Zero; _scene = IntPtr.Zero;
    }

    public void Dispose() => Release();

}
