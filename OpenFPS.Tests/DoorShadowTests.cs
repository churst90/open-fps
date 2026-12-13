using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Door leaves' shadows as one skinned mesh a neighbourhood (docs/GRAPHICS.md stage 9): the grouping, the joined
/// triangles and their bones, the culling box the leaves can swing within, and the city's own count. Needs no
/// graphics card: the proxies are built by the same pure functions the render thread uses.
/// </summary>
public class DoorShadowTests
{
    private readonly ITestOutputHelper _o;
    public DoorShadowTests(ITestOutputHelper o) => _o = o;

    private static Surface Make(string material)
        => new(material, new Construction(Vector3.One, new WallBuild(0f, 0f, 0)), GeometryLayers.Physical | GeometryLayers.Acoustics,
               SurfaceFlags.None, 0f);

    private static SolidSpec Box(int owner, Vector3 centre, Vector3 size, string material)
        => SolidSpec.OfShape(owner, centre, Quaternion.Identity, size, Make(material), null, AcousticRegistry.IsGlass);

    private static TriangleWorld Movers(params SolidSpec[] movers)
        => new TriangleWorldBuilder(250f).Build(Array.Empty<SolidSpec>(), movers);

    private static List<DoorShadows.Leaf> Leaves(TriangleWorld world)
        => world.Instances.ToArray().Where(i => i.Owner >= 0)
                .Select(i => new DoorShadows.Leaf(i.Owner, i.Piece, i.Position, i.Rotation)).ToList();

    // The corners the leaf's own meshes have at a pose, in triangle order, each triangle once.
    private static List<Vector3> Corners(GeometryPiece piece, Vector3 at, Quaternion rotation)
    {
        var pose = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(at);
        var corners = new List<Vector3>();
        foreach (var p in WorldPicture.Flat.Of(piece))
        {
            if (p.Triangles == 0 || WorldPicture.Clearness(p.Material, p.Card) != WorldPicture.Seen.Opaque) continue;
            foreach (int i in p.Indices) corners.Add(Vector3.Transform(p.Positions[i], pose));
        }
        return corners;
    }

    private static void Near(Vector3 expected, Vector3 actual, string what)
        => Assert.True(Vector3.Distance(expected, actual) < 2e-4f, $"{what}: expected {expected}, got {actual}");

    [Fact]
    public void Leaves_are_grouped_by_cell_and_a_cell_is_split_at_the_bone_limit()
    {
        var movers = new List<DoorShadows.Mover>();
        for (int i = 0; i < 600; i++) movers.Add(new DoorShadows.Mover(1000 + i, new Vector3(i * 0.01f, 1f, 0.5f)));
        movers.Add(new DoorShadows.Mover(2, new Vector3(1000f, 1f, 0.5f)));

        var groups = DoorShadows.Groups(movers);
        // One cell's 600 leaves are two full chunks and a remainder; the other is a cell of its own.
        Assert.Equal(4, groups.Count);
        Assert.Equal(new[] { 255, 255, 90, 1 }, groups.Select(g => g.Ids.Length).ToArray());
        Assert.All(groups, g => Assert.InRange(g.Ids.Length, 1, DoorShadows.MaxBones));
        Assert.Equal(movers.Count, groups.Sum(g => g.Ids.Length));
        Assert.Equal(movers.Select(m => m.Id).OrderBy(o => o), groups.SelectMany(g => g.Ids).OrderBy(o => o));

        // The same leaves in another order, each at the same place it arrived: the same chunks.
        var shuffled = movers.OrderByDescending(m => m.Id * 7919 % 101).ToList();
        var again = DoorShadows.Groups(shuffled);
        Assert.Equal(groups.Select(g => (g.X, g.Z, g.Part, string.Join(",", g.Ids))),
                     again.Select(g => (g.X, g.Z, g.Part, string.Join(",", g.Ids))));
    }

    [Fact]
    public void A_groups_proxy_has_every_opaque_triangle_once_weighted_to_its_own_leaf_and_no_glass()
    {
        var world = Movers(
            Box(11, new Vector3(0f, 1.05f, 0f), new Vector3(1.1f, 2.1f, 0.06f), "Wood"),
            Box(12, new Vector3(3f, 1.05f, 0f), new Vector3(1.1f, 2.1f, 0.06f), "Wood"),
            Box(13, new Vector3(6f, 1.05f, 0f), new Vector3(1.1f, 2.1f, 0.06f), "Glass"));
        var leaves = Leaves(world);
        Assert.Equal(3, leaves.Count);

        var proxy = DoorShadows.Build(leaves);
        Assert.NotNull(proxy);
        // Two boxes of twelve triangles; the glass leaf has no opaque surface and rides no bone.
        Assert.Equal(2, proxy!.Bones);
        Assert.Equal(new[] { 0, 1, -1 }, proxy.BoneOfLeaf);
        Assert.Equal(24, proxy.Mesh.Triangles);

        var positions = proxy.Mesh.Positions;
        var indices = proxy.Mesh.Indices;
        var bones = proxy.Mesh.BoneIndices;
        var weights = proxy.Mesh.BoneWeights;
        var expected = leaves.Select(l => Corners(l.Piece, l.Position, l.Rotation)).ToList();
        var next = new int[2];
        for (int t = 0; t < indices.Length; t += 3)
        {
            int bone = bones[4 * indices[t]];
            Assert.Contains(bone, new[] { 0, 1 });
            for (int c = 0; c < 3; c++)
            {
                int v = indices[t + c];
                Assert.All(new[] { 0, 1, 2, 3 }, k => Assert.Equal(k == 0 ? 1f : 0f, weights[4 * v + k]));
                Assert.All(new[] { 1, 2, 3 }, k => Assert.Equal(bone, bones[4 * v + k]));
            }
            // Every triangle of a leaf appears in its own leaf's order, once.
            int owner = bone;
            Assert.True(next[owner] + 3 <= expected[owner].Count);
            for (int c = 0; c < 3; c++) Near(expected[owner][next[owner]++], positions[indices[t + c]], "a joined corner");
        }
        Assert.Equal(new[] { expected[0].Count, expected[1].Count }, next);

        // A leaf with no opaque surface alone makes no proxy: its own clear meshes cast nothing.
        Assert.Null(DoorShadows.Build(new[] { leaves[2] }));
        Assert.Null(DoorShadows.Build(new[] { leaves[0] }));
    }

    [GraphicsFact]
    public void Alike_doors_streaming_in_and_out_keep_each_leaf_its_own_door()
    {
        // Three doors alike share one piece; the world streams the first out, then back in. Each leaf the grouping
        // holds must stay its own door's, at that door's place: numbered by copy, the second door took the first's.
        SolidSpec Door(int owner, float x) => Box(owner, new Vector3(x, 1.05f, 0f), new Vector3(1.1f, 2.1f, 0.06f), "Wood");
        var all = Movers(Door(10, 0f), Door(11, 3f), Door(12, 6f));
        var fewer = Movers(Door(11, 3f), Door(12, 6f));
        var back = Movers(Door(12, 6f), Door(10, 0f), Door(11, 3f));
        var picture = new WorldPicture { Runner = work => work() };
        var rgba = Renderer.Picture(64, 48, scene =>
        {
            ClientGraphicsSystem.Build(scene);
            foreach (var world in new[] { all, fewer, back, fewer, all })
            {
                picture.Update(scene, world, null, budgetMs: double.MaxValue);
                var doors = world.Instances.ToArray().Where(i => i.Owner >= 0).ToDictionary(i => i.Owner, i => i.Position);
                var held = picture.Leaves.ToList();
                Assert.Equal(doors.Keys.OrderBy(o => o), held.Select(l => l.Owner).OrderBy(o => o));
                Assert.All(held, l => Near(doors[l.Owner], l.Anchor, $"door {l.Owner}'s leaf"));
            }
        }, out string error);
        Assert.True(rgba != null, error);
        Assert.Equal(0, picture.PiecesWaiting);
    }

    [Fact]
    public void A_bone_puts_each_leaf_where_its_own_mesh_stands_closed_swung_and_slid()
    {
        var world = Movers(
            Box(21, new Vector3(0f, 1.05f, 0f), new Vector3(1.1f, 2.1f, 0.06f), "Wood"),
            Box(22, new Vector3(3f, 1.05f, 0f), new Vector3(1.1f, 2.1f, 0.06f), "Wood"));
        var leaves = Leaves(world);
        var proxy = DoorShadows.Build(leaves);
        Assert.NotNull(proxy);

        // A hinge at the leaf's +x end, a quarter turn, and a slide of its own width along +x.
        var hinge = new Vector3(0.55f, 0f, 0f);
        var open = Quaternion.CreateFromYawPitchRoll(MathF.PI / 2f, 0f, 0f);
        var swungCentre = hinge + Vector3.Transform(-hinge, open);
        var slidCentre = leaves[0].Position + new Vector3(1.1f, 0f, 0f);
        var poses = new[]
        {
            ("closed", leaves[0].Position, Quaternion.Identity),
            ("swung", swungCentre, open),
            ("open", leaves[0].Position + new Vector3(0.55f, 0f, -0.55f), open),
            ("slid", slidCentre, Quaternion.Identity),
        };

        var axes = Matrix4x4.CreateScale(1f, 1f, -1f);
        var positions = proxy!.Mesh.Positions;
        var indices = proxy.Mesh.Indices;
        var bones = proxy.Mesh.BoneIndices;
        foreach (var (name, at, rotation) in poses)
        {
            var current = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(at);
            var bone = axes * (proxy.BindInverse[0] * current) * axes;
            var expected = Corners(leaves[0].Piece, at, rotation);
            int seen = 0;
            for (int t = 0; t < indices.Length; t += 3)
            {
                if (bones[4 * indices[t]] != 0) continue;
                for (int c = 0; c < 3; c++)
                {
                    // The proxy holds the bind pose: what Filament skins it to, in the game's axes, is the leaf's
                    // own mesh at the pose.
                    var skinned = Vector3.Transform(Axes.ToFilament(positions[indices[t + c]]), bone);
                    Near(expected[seen++], Axes.ToGame(skinned), $"{name} corner");
                }
            }
            Assert.Equal(expected.Count, seen);
        }
    }

    [Fact]
    public void A_groups_culling_box_holds_every_pose_a_leaf_can_swing_or_slide_to()
    {
        var world = Movers(
            Box(31, new Vector3(0f, 1.05f, 0f), new Vector3(1.25f, 2.1f, 0.08f), "Metal"),
            Box(32, new Vector3(3f, 1.05f, 0f), new Vector3(1.1f, 2.1f, 0.06f), "Wood"));
        var leaves = Leaves(world);
        var proxy = DoorShadows.Build(leaves)!;
        var positions = proxy.Mesh.Positions;
        var lo = positions.Aggregate(Vector3.Min);
        var hi = positions.Aggregate(Vector3.Max);

        // The box the mesh is given is widened by the C face's fixed 0.75 m swing, which the dummy corners must
        // not rely on: every pose is inside the corners already.
        var leaf = leaves[0];
        float half = 1.25f * 0.5f;
        foreach (int hingeSide in new[] { -1, 1 })
            for (float degrees = -90f; degrees <= 90f; degrees += 5f)
            {
                // The hinge is at one end of the width, and the leaf turns about it by the swing.
                var lever = new Vector3(hingeSide * half, -1.05f, 0f);
                var hinge = leaf.Position + Vector3.Transform(lever, leaf.Rotation);
                var turn = Quaternion.CreateFromYawPitchRoll(degrees * MathF.PI / 180f, 0f, 0f);
                var centre = hinge - Vector3.Transform(lever, turn);
                foreach (var corner in Corners(leaf.Piece, centre, turn))
                {
                    Assert.True(corner.X >= lo.X - 1e-4f && corner.X <= hi.X + 1e-4f
                                && corner.Y >= lo.Y - 1e-4f && corner.Y <= hi.Y + 1e-4f
                                && corner.Z >= lo.Z - 1e-4f && corner.Z <= hi.Z + 1e-4f,
                                $"a swung corner at {degrees} degrees left the box: {corner} not in {lo}..{hi}");
                }
            }
        for (float slide = -1.25f; slide <= 1.25f; slide += 0.05f)
            foreach (var corner in Corners(leaf.Piece, leaf.Position + new Vector3(slide, 0f, 0f), Quaternion.Identity))
                Assert.True(corner.X >= lo.X - 1e-4f && corner.X <= hi.X + 1e-4f,
                            $"a slid corner left the box: {corner} not in {lo}..{hi}");
    }

    [Fact]
    public void On_the_city_the_moving_pieces_group_within_the_bone_limit_and_their_proxies_hold_every_opaque_triangle()
    {
        AcousticRegistry.Initialize();
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        Assert.True(maps.TryGetMap("city", out var ecs, out _, out _, out _));

        var movers = new List<SolidSpec>();
        foreach (var def in EntityDefinitionFactory.StaticDefinitions(ecs))
            if (EntityGeometry.RoleOf(def) == GeometryRole.Mover)
                movers.Add(EntityGeometry.SpecOf(def, def.Transform, GeometryRole.Mover));
        var world = new TriangleWorldBuilder(250f).Build(Array.Empty<SolidSpec>(), movers);
        var leaves = Leaves(world);
        var byOwner = leaves.ToDictionary(l => l.Owner);

        var chunks = DoorShadows.Groups(leaves.Select(l => new DoorShadows.Mover(l.Owner, l.Position)).ToList());
        int opaque = 0, proxies = 0, proxyTriangles = 0, largestMembers = 0, largestBones = 0, unproxied = 0;
        int aloneOpaque = 0;
        foreach (var chunk in chunks)
        {
            var mine = chunk.Ids.Select(o => byOwner[o]).ToList();
            largestMembers = Math.Max(largestMembers, mine.Count);
            var proxy = DoorShadows.Build(mine);
            if (proxy == null)
            {
                unproxied += mine.Count;
                aloneOpaque += mine.Count(l => WorldPicture.Flat.Of(l.Piece)
                                        .Any(p => p.Triangles > 0 && WorldPicture.Clearness(p.Material, p.Card) == WorldPicture.Seen.Opaque));
                continue;
            }
            proxies++;
            opaque += proxy.Bones;
            largestBones = Math.Max(largestBones, proxy.Bones);
            proxyTriangles += proxy.Mesh.Triangles;
            Assert.InRange(proxy.Bones, 1, DoorShadows.MaxBones);
        }
        // Every moving piece is in exactly one chunk, and every opaque leaf rides exactly one bone.
        Assert.Equal(leaves.Count, chunks.Sum(c => c.Ids.Length));
        Assert.Equal(leaves.Count, chunks.SelectMany(c => c.Ids).Distinct().Count());
        int opaqueLeaves = leaves.Count(l => WorldPicture.Flat.Of(l.Piece)
                                     .Any(p => p.Triangles > 0 && WorldPicture.Clearness(p.Material, p.Card) == WorldPicture.Seen.Opaque));
        Assert.Equal(opaqueLeaves, opaque + aloneOpaque);
        Assert.True(proxyTriangles >= opaque * 12, "a proxy lost an opaque triangle");

        _o.WriteLine($"city: {leaves.Count} moving pieces ({opaqueLeaves} opaque, {aloneOpaque} alone), {chunks.Count} groups "
                   + $"({proxies} proxies, {unproxied} leaves in groups without one), largest group {largestMembers} leaves "
                   + $"and {largestBones} bones, proxies {proxyTriangles} triangles");
    }
}
