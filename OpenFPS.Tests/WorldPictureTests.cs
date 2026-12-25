using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The world in flat colours (docs/GRAPHICS.md, stage 2): the triangle world sorted into one mesh a material, the
/// stand-in figures, what the client hands the picture, and one picture of a lawn and a brick wall.
/// </summary>
public class WorldPictureTests
{
    private static Surface Make(string material)
        => new(material, new Construction(Vector3.One, new WallBuild(0f, 0f, 0)), GeometryLayers.Physical | GeometryLayers.Acoustics,
               SurfaceFlags.None, 0f);

    private static SolidSpec Box(int owner, Vector3 centre, Vector3 size, string material)
        => SolidSpec.OfShape(owner, centre, Quaternion.Identity, size, Make(material), null, AcousticRegistry.IsGlass);

    private static TriangleWorld WorldOf(params SolidSpec[] solids) => new TriangleWorldBuilder(250f).Build(solids, Array.Empty<SolidSpec>());

    // A lawn, a brick wall 2.5 m high 6 m north of the origin, sky above it, and a boundary nobody sees.
    private static TriangleWorld Yard() => WorldOf(
        Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(60f, 0.1f, 60f), "Grass"),
        Box(2, new Vector3(0f, 1.25f, 6f), new Vector3(8f, 2.5f, 0.3f), "Brick"),
        Box(3, new Vector3(-6f, 1f, 0f), new Vector3(1f, 2f, 1f), "None"));

    [Fact]
    public void A_piece_is_one_mesh_a_material_and_a_boundary_is_not_drawn()
    {
        var parts = Yard().Instances.ToArray().SelectMany(i => WorldPicture.Flat.Of(i.Piece)).ToList();
        Assert.Equal(2, parts.Count);
        Assert.Contains(parts, p => p.Card == LightCards.Of("Brick"));
        Assert.Contains(parts, p => p.Card == LightCards.Of("Grass"));
        // A box is twelve triangles, each with three vertices of its own.
        Assert.All(parts, p => Assert.Equal(12, p.Triangles));
        Assert.All(parts, p => Assert.Equal(p.Triangles * 3, p.Positions.Length));
    }

    [Fact]
    public void Every_face_looks_outward()
    {
        foreach (var inst in Yard().Instances.ToArray())
            foreach (var part in WorldPicture.Flat.Of(inst.Piece))
            {
                var p = part.Positions; var n = part.Normals;
                var centre = p.Aggregate(Vector3.Zero, (a, b) => a + b) / p.Length;
                for (int t = 0; t < p.Length; t += 3)
                {
                    var middle = (p[t] + p[t + 1] + p[t + 2]) / 3f;
                    Assert.True(Vector3.Dot(n[t], middle - centre) > 0f, $"a face of {part.Card.Source} looks in");
                }
            }
    }

    [Fact]
    public void Glass_in_flat_colours_is_its_reflection()
    {
        var (color, _, metal) = WorldPicture.Look(LightCards.Of("Glass"));
        // Fresnel at normal incidence for an index of 1.52: about 4 per cent.
        Assert.InRange(color.X, 0.042f, 0.044f);
        Assert.Equal(0f, metal);
        Assert.Equal(LightCards.Of("Brick").Color, WorldPicture.Look(LightCards.Of("Brick")).Color);
    }

    [Theory]
    [InlineData("Glass", "Sheet")]
    [InlineData("LaminatedGlass", "Sheet")]
    [InlineData("Acrylic", "Sheet")]
    [InlineData("Polycarbonate", "Sheet")]
    [InlineData("Water", "Body")]
    [InlineData("Ice", "Body")]
    [InlineData("Brick", "Opaque")]
    [InlineData("GlassWool", "Opaque")]
    public void Glass_and_clear_plastic_are_sheets_and_water_and_ice_fill_their_shape(string material, string drawn)
        => Assert.Equal(drawn, WorldPicture.Clearness(material, LightCards.Of(material)).ToString());

    [Fact]
    public void Each_body_of_water_is_drawn_with_its_own_depth_and_fetch()
    {
        // A pool 10 m by 4 and 0.35 deep, a second apart from it, and a third touching the second.
        var world = WorldOf(
            Box(1, new Vector3(0f, 0.175f, 0f), new Vector3(10f, 0.35f, 4f), "Water"),
            Box(1, new Vector3(20f, 0.05f, 0f), new Vector3(2f, 0.1f, 2f), "Water"),
            Box(1, new Vector3(22f, 0.05f, 0f), new Vector3(2f, 0.1f, 2f), "Water"));
        var bodies = world.Instances.ToArray().SelectMany(i => WorldPicture.Flat.Of(i.Piece))
                          .Where(p => p.Material == "Water").OrderByDescending(p => p.Depth).ToList();
        Assert.Equal(2, bodies.Count);
        Assert.Equal(0.35f, bodies[0].Depth, 0.001f);
        Assert.Equal(10f, bodies[0].FetchAlong(Vector2.UnitX), 0.001f);
        Assert.Equal(4f, bodies[0].FetchAlong(Vector2.UnitY), 0.001f);
        // The two boxes that share a face are one pond 4 m long.
        Assert.Equal(0.1f, bodies[1].Depth, 0.001f);
        Assert.Equal(4f, bodies[1].FetchAlong(Vector2.UnitX), 0.001f);
    }

    [Fact]
    public void Water_takes_more_red_than_blue()
    {
        var a = WorldPicture.WaterAbsorption;
        Assert.True(a.X > a.Y && a.Y > a.Z);
        Assert.Equal(Vector3.Zero, WorldPicture.Absorption("Ice"));
        Assert.Equal(a, WorldPicture.Absorption("Water"));
    }

    [Fact]
    public void Every_card_light_passes_through_is_drawn_clear()
    {
        foreach (string name in LightCards.Names)
        {
            var card = LightCards.Of(name);
            Assert.Equal(card.Transmission > 0f, WorldPicture.Clearness(name, card) != WorldPicture.Seen.Opaque);
        }
    }

    [Fact]
    public void A_person_stands_on_their_feet_closed_and_facing_out()
    {
        var size = new Vector3(0.5f, 1.8f, 0.35f);
        var person = Figures.Person(size);
        Assert.Equal(new Vector3(-0.25f, 0f, -0.175f), person.BoundsMin);
        Assert.Equal(new Vector3(0.25f, 1.8f, 0.175f), person.BoundsMax);
        Assert.Equal(2, person.TriangleSurface.Distinct().Count());
        // Wound outward: the signed volume of a closed, outward-wound mesh is the boxes' volume, positive.
        float volume = 0f;
        var v = person.Vertices; var idx = person.Indices;
        for (int t = 0; t < idx.Length; t += 3) volume += Vector3.Dot(v[idx[t]], Vector3.Cross(v[idx[t + 1]], v[idx[t + 2]])) / 6f;
        float head = 1.8f / 8f, wide = head * 0.75f;
        Assert.Equal(0.5f * (1.8f - head) * 0.35f + wide * head * wide, volume, 4);
    }

    private static EntitySnapshot Entity(int id, EntityType type, Vector3 at, Vector3 size, string material = "Generic",
                                         string sound = "", bool solid = true)
    {
        var def = new EntityDefinition
        {
            EntityId = id, Type = type,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = solid },
            Material = new MaterialComponent { Material = material },
            SoundEmitter = new SoundEmitterComponent { SoundId = sound },
        };
        return new EntitySnapshot { Id = id, Definition = def, Transform = new Transform { Position = at, Rotation = Quaternion.Identity } };
    }

    [Fact]
    public void The_picture_gets_everyone_but_the_player_and_nothing_that_is_not_a_thing()
    {
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Entity(1, EntityType.Player, new(0, 0, 2), new(0.5f, 1.8f, 0.5f), solid: false));   // me
        snap.DynamicEntities.Add(Entity(2, EntityType.Player, new(0, 0, 4), new(0.5f, 1.8f, 0.5f), solid: false));
        snap.DynamicEntities.Add(Entity(3, EntityType.NPC, new(2, 0, 4), new(0.5f, 1.75f, 0.35f), solid: false));
        snap.DynamicEntities.Add(Entity(4, EntityType.Trigger, new(0, 0, 8), new(4f, 4f, 4f), solid: false));
        snap.DynamicEntities.Add(Entity(5, EntityType.StaticObject, new(5, 0, 10), new(2f, 1.5f, 4.5f), "Metal", "engine:school_bus"));
        snap.DynamicEntities.Add(Entity(6, EntityType.Item, new(1, 0.5f, 3), new(0.3f, 0.3f, 0.3f), "Wood"));
        snap.DynamicEntities.Add(Entity(7, EntityType.NPC, new(900, 0, 0), new(0.5f, 1.8f, 0.5f), solid: false));   // too far

        // No body is ever made, so people stay stand-ins.
        var graphics = new ClientGraphicsSystem(new LocalPlayerState()) { People = new Crowd { Runner = _ => { } } };
        var bodies = graphics.BodiesOf(snap, ownId: 1, eye: new Vector3(0, 1.7f, 0));
        Assert.Equal(new[] { 2, 3, 5, 6 }, bodies.Select(b => b.Id));
        // People are stand-in figures their collider's height until their bodies are made; the bus is its stand-in body, the bus's own height; the crate
        // its box, in its material.
        Assert.Equal(1.8f, bodies[0].Shape.BoundsMax.Y, 4);
        Assert.Equal(1.75f, bodies[1].Shape.BoundsMax.Y, 4);
        Assert.Equal(OpenFPS.Models.MachineRegistry.VehicleFor("school_bus").HeightMetres, bodies[2].Shape.BoundsMax.Y, 3);
        Assert.NotSame(OpenFPS.Models.MachineRegistry.Shell("school_bus").Shell.Mesh, bodies[2].Shape);
        Assert.Equal(new[] { "Wood" }, bodies[3].Materials);
        // A shape is made once and kept: the picture tells a body's change of shape by the reference.
        Assert.Same(bodies[0].Shape, graphics.BodiesOf(snap, 1, new Vector3(0, 1.7f, 0))[0].Shape);
    }

    /// <summary>A walker passing through the listener is not drawn while the eye is in them: it filled the picture
    /// with skin, then black (Cody's 12-10 run, frames 26-29).</summary>
    [Fact]
    public void A_person_the_eye_is_inside_is_not_drawn()
    {
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Entity(3, EntityType.NPC, new(0, 0, 0.1f), new(0.5f, 1.8f, 0.35f), solid: false));
        snap.DynamicEntities.Add(Entity(4, EntityType.NPC, new(0, 0, 0.4f), new(0.5f, 1.8f, 0.35f), solid: false));
        snap.DynamicEntities.Add(Entity(5, EntityType.StaticObject, new(0, 0, 0f), new(1f, 2f, 1f), "Wood"));
        var graphics = new ClientGraphicsSystem(new LocalPlayerState()) { People = new Crowd { Runner = _ => { } } };
        // The eye is 10 cm into the first; the second's back is 22 cm off, past the camera's near plane; the crate the
        // eye is in is a thing, not a person, and stays.
        var bodies = graphics.BodiesOf(snap, ownId: 1, eye: new Vector3(0, 1.5f, 0f));
        Assert.Equal(new[] { 4, 5 }, bodies.Select(b => b.Id));
    }

    [Fact]
    public void A_person_is_a_stand_in_until_their_body_is_made_and_then_it()
    {
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Entity(3, EntityType.NPC, new(2, 0, 4), new(0.5f, 1.8f, 0.5f), solid: false));
        var graphics = new ClientGraphicsSystem(new LocalPlayerState()) { People = new Crowd { Runner = work => work() } };
        var eye = new Vector3(0, 1.7f, 0);
        var first = Assert.Single(graphics.BodiesOf(snap, ownId: 1, eye));
        Assert.Null(first.Ready);
        Assert.Equal(1.8f, first.Shape.BoundsMax.Y, 4);
        // Made in place, it is taken on the next frame: the person's own height, their meshes made ahead.
        var made = Assert.Single(graphics.BodiesOf(snap, ownId: 1, eye));
        Assert.NotNull(made.Ready);
        Assert.Equal(Human.Materials, made.Materials);
        Assert.Equal(Population.Of(3).Metres, made.Shape.BoundsMax.Y - made.Shape.BoundsMin.Y, 2);
        Assert.Same(made.Ready, graphics.BodiesOf(snap, 1, eye)[0].Ready);
    }

    [Fact]
    public void The_crowd_keeps_the_nearest_bodies_and_makes_the_nearest_first()
    {
        var made = new List<Action>();
        var crowd = new Crowd { Kept = 2, Runner = made.Add };
        void Frame(params (int Id, float Distance)[] asked)
        {
            crowd.Round();
            foreach (var (id, d) in asked) crowd.Of(id, d);
            foreach (var work in made) work();
            made.Clear();
        }
        // A round starts the nearest asked for in the last; each is made by the end of its frame.
        Frame((1, 30f), (2, 10f), (3, 20f));
        Frame((1, 30f), (2, 10f), (3, 20f));
        Assert.NotNull(crowd.Of(2, 10f));
        Assert.Null(crowd.Of(3, 20f));
        Frame((1, 30f), (2, 10f), (3, 20f));
        Frame((1, 30f), (2, 10f), (3, 20f));
        // Two kept: the farthest waits.
        Assert.NotNull(crowd.Of(3, 20f));
        Assert.Null(crowd.Of(1, 30f));
        Assert.Equal(2, crowd.Made);
        // The first walks up: made, and the farthest let go.
        Frame((1, 5f), (2, 10f), (3, 20f));
        Frame((1, 5f), (2, 10f), (3, 20f));
        Frame((1, 5f), (2, 10f), (3, 20f));
        Assert.NotNull(crowd.Of(1, 5f));
        Assert.Null(crowd.Of(3, 20f));
        Assert.Equal(2, crowd.Made);
    }

    [Fact]
    public void A_vehicle_in_traffic_is_drawn_as_its_body_though_it_is_an_npc_on_the_wire()
    {
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Entity(5, EntityType.NPC, new(5, 0, 10), new(2f, 1.5f, 4.5f), "Metal", "engine:school_bus", solid: true));
        var bodies = new ClientGraphicsSystem(new LocalPlayerState()) { People = null }.BodiesOf(snap, ownId: 1, eye: Vector3.Zero);
        var bus = Assert.Single(bodies);
        Assert.Equal(OpenFPS.Models.MachineRegistry.VehicleFor("school_bus").HeightMetres, bus.Shape.BoundsMax.Y, 3);
        Assert.NotNull(bus.Wheels);
    }

    [Fact]
    public void A_parked_cars_panels_are_drawn_by_its_shell_and_a_crate_beside_it_is_not()
    {
        // A parked car is a composite: the root carries the engine, its panels are boxes of their own where the
        // shell already is. Turned a quarter, as the city's are.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        var at = new Vector3(10f, 0.25f, 5f);
        var car = Entity(10, EntityType.StaticObject, at, new(2f, 1.5f, 4f), sound: "engine:i4_economy", solid: false);
        car.Transform.Rotation = turn;
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(car);
        var v = OpenFPS.Models.MachineRegistry.VehicleFor("i4_economy");
        int id = 11;
        foreach (var (prefab, centre, size) in OpenFPS.Sound.VehicleCabin.Shell(v, OpenFPS.Sound.VehicleCabin.Measure(v)!.Value))
        {
            var part = Entity(id++, EntityType.StaticObject, at + Vector3.Transform(centre, turn), size,
                              OpenFPS.Sound.VehicleCabin.MaterialOf(prefab));
            part.Transform.Rotation = turn;
            snap.DynamicEntities.Add(part);
        }
        snap.DynamicEntities.Add(Entity(id, EntityType.Item, at + new Vector3(0f, 0.2f, 2f), new(0.4f, 0.4f, 0.4f), "Wood"));

        var bodies = new ClientGraphicsSystem(new LocalPlayerState()).BodiesOf(snap, ownId: 1, eye: at);
        Assert.Equal(new[] { 10, id }, bodies.Select(b => b.Id));
    }

    // ── One picture ──────────────────────────────────────────────────────────────────────────────

    [GraphicsFact]
    public void A_person_and_a_bus_stand_on_the_lawn()
    {
        const int W = 320, H = 240;
        var picture = new WorldPicture { Runner = work => work() };
        var bus = OpenFPS.Models.MachineRegistry.Shell("school_bus");
        var bodies = new[]
        {
            new WorldPicture.Body(1, Figures.Person(Figures.PersonSize), Figures.PersonMaterials, new Vector3(-1f, 0f, 4f), Quaternion.Identity),
            new WorldPicture.Body(2, bus.Shell.Mesh, bus.Materials, new Vector3(4f, 0f, 14f), Quaternion.Identity),
        };
        var pose = new ClientGraphicsSystem.Pose(new Vector3(0f, 1.7f, 0f), Vector3.Normalize(new Vector3(0f, -0.1f, 1f)));
        var rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene);
            picture.Update(scene, WorldOf(Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(60f, 0.1f, 60f), "Grass")), bodies, double.MaxValue);
            ClientGraphicsSystem.Look(scene, pose);
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep("person-and-bus", rgba!, W, H);
    }

    // Drawn at once, a city's window units stood in rows in the empty sky until their buildings were built (Cody, 12-25).
    [GraphicsFact]
    public void A_body_against_a_wall_waits_for_the_wall()
    {
        var unit = Figures.Box(new Vector3(0.62f, 0.4f, 0.56f));
        var bodies = new[]
        {
            // Against the wall's face, 0.18 m out, at sill height.
            new WorldPicture.Body(1, unit, new[] { "Metal" }, new Vector3(0f, 4.35f, 10.2f), Quaternion.Identity),
            // Out in the open, nowhere near it.
            new WorldPicture.Body(2, unit, new[] { "Metal" }, new Vector3(0f, 0.2f, -40f), Quaternion.Identity),
        };
        var world = WorldOf(Box(1, new Vector3(0f, 6f, 11f), new Vector3(10f, 12f, 1.6f), "Brick"));
        (int Waiting, int Drawn) Frames(Action<Action> runner, int frames)
        {
            var picture = new WorldPicture { Runner = runner };
            var rgba = Renderer.Picture(64, 48, scene =>
            {
                ClientGraphicsSystem.Build(scene);
                for (int i = 0; i < frames; i++) picture.Update(scene, world, bodies, double.MaxValue);
            }, out string error);
            Assert.True(rgba != null, error);
            return (picture.BodiesWaiting, picture.PiecesDrawn);
        }
        // Its wall's piece never made: the unit waits, and the body in the open does not.
        Assert.Equal((1, 0), Frames(_ => { }, 3));
        // Made in place: the wall is drawn and the unit with it, on the same frame.
        Assert.Equal((0, 1), Frames(work => work(), 1));
    }

    [GraphicsFact]
    public void Five_people_thin_to_heavy_stand_on_the_lawn()
    {
        const int W = 480, H = 240;
        // Of the first three hundred people, five by BMI from the thinnest to the heaviest, facing the eye.
        var ids = Enumerable.Range(1, 300).OrderBy(id => Population.Of(id).BodyMassIndex).ToArray();
        var five = new[] { ids[0], ids[75], ids[150], ids[225], ids[^1] }.Select(Crowd.Make).ToArray();
        var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        var bodies = five.Select((p, i) => new WorldPicture.Body(i + 1, p.Shape, Human.Materials, new Vector3((i - 2) * 0.9f, 0f, 5f),
                                                                 facing, Ready: p.Ready)).ToArray();
        var picture = new WorldPicture { Runner = work => work() };
        var pose = new ClientGraphicsSystem.Pose(new Vector3(0f, 1.0f, 0f), Vector3.UnitZ);
        var rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene);
            picture.Update(scene, WorldOf(Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(60f, 0.1f, 60f), "Grass")), bodies, double.MaxValue);
            ClientGraphicsSystem.Look(scene, pose);
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep("five-people", rgba!, W, H);
        // Each body is drawn where it stands: its chest, 1.3 m up, is not the sky behind it. The camera's vertical
        // field is 60 degrees (Scene.Camera), the top row first; looking north, east (+x) is on the right.
        float focal = H / 2f / MathF.Tan(MathF.PI / 6f);
        var sky = Pixel(W / 2, 2);
        foreach (int i in Enumerable.Range(0, 5))
        {
            int x = W / 2 + (int)MathF.Round((i - 2) * 0.9f / 5f * focal);
            int y = H / 2 - (int)MathF.Round((1.3f - 1.0f) / 5f * focal);
            var chest = Pixel(x, y);
            Assert.True(Vector3.Distance(chest, sky) > 20f, $"body {i} at ({x}, {y}) is the sky's colour {sky}: {chest}");
        }

        Vector3 Pixel(int x, int y)
        {
            int at = (y * W + x) * 4;
            return new(rgba![at], rgba[at + 1], rgba[at + 2]);
        }
    }

    [GraphicsFact]
    public void A_lawn_and_a_brick_wall_in_their_own_colours()
    {
        const int W = 320, H = 240;
        var world = Yard();
        var picture = new WorldPicture { Runner = work => work() };
        var pose = new ClientGraphicsSystem.Pose(new Vector3(0f, 1.7f, 0f), Vector3.Normalize(new Vector3(0f, -0.15f, 1f)));
        var rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene);
            picture.Update(scene, world, null, budgetMs: double.MaxValue);
            ClientGraphicsSystem.Look(scene, pose);
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep("lawn-and-wall", rgba!, W, H);
        Assert.Equal(0, picture.PiecesWaiting);
        Assert.True(picture.PiecesDrawn > 0);

        Vector3 At(int x, int y) { int i = (y * W + x) * 4; return new(rgba![i], rgba[i + 1], rgba[i + 2]); }
        var lawn = At(W / 2, H - 10);
        var wall = At(W / 2, H / 2);
        var sky = At(W / 2, 5);
        Assert.True(lawn.Y > lawn.X && lawn.Y > lawn.Z, $"the lawn is {lawn}, not green");
        Assert.True(wall.X > wall.Y && wall.X > wall.Z, $"the wall is {wall}, not brick");
        Assert.True(sky.Z > sky.X, $"the sky is {sky}, not blue");
    }

    [GraphicsFact]
    public void A_brick_wall_is_seen_through_a_pane_of_glass()
    {
        const int W = 320, H = 240;
        var pose = new ClientGraphicsSystem.Pose(new Vector3(0f, 1.7f, 0f), Vector3.Normalize(new Vector3(0f, -0.15f, 1f)));
        // The yard alone, then with a pane of glass 3 m off, then with the same pane in an opaque plastic.
        Vector3 Wall(string? pane)
        {
            var solids = new List<SolidSpec>
            {
                Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(60f, 0.1f, 60f), "Grass"),
                Box(2, new Vector3(0f, 1.25f, 6f), new Vector3(8f, 2.5f, 0.3f), "Brick"),
            };
            if (pane != null) solids.Add(Box(3, new Vector3(0f, 1.5f, 3f), new Vector3(4f, 3f, 0.1f), pane));
            var picture = new WorldPicture { Runner = work => work() };
            var rgba = Renderer.Picture(W, H, scene =>
            {
                ClientGraphicsSystem.Build(scene);
                picture.Update(scene, WorldOf(solids.ToArray()), null, budgetMs: double.MaxValue);
                ClientGraphicsSystem.Look(scene, pose);
            }, out string error);
            Assert.True(rgba != null, error);
            GraphicsForTests.Keep("wall-through-" + (pane ?? "air"), rgba!, W, H);
            int i = (H / 2 * W + W / 2) * 4;
            return new(rgba![i], rgba[i + 1], rgba[i + 2]);
        }
        var bare = Wall(null);
        var glass = Wall("Glass");
        var plastic = Wall("Plastic");
        Assert.True(glass.X > glass.Y && glass.X > glass.Z, $"through the glass the wall is {glass}, not brick");
        Assert.False(plastic.X > plastic.Y * 1.2f, $"through an opaque pane the wall still shows: {plastic}");
        // Two faces each reflect 4 per cent away and add a little of the sky: the wall comes through a little dimmer.
        Assert.InRange(glass.X / bare.X, 0.75f, 1.1f);
    }

    [GraphicsFact]
    public void A_brick_floor_is_seen_through_a_pool_and_the_wind_ripples_it()
    {
        const int W = 320, H = 240;
        var pose = new ClientGraphicsSystem.Pose(new Vector3(0f, 1.7f, -1f), Vector3.Normalize(new Vector3(0f, -1f, 1f)));
        // A floor striped brick and concrete a quarter metre at a time, then the same floor under a pool 0.35 m deep
        // in calm and in a breeze.
        byte[] Pool(bool water, float wind)
        {
            var solids = new List<SolidSpec> { Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(60f, 0.1f, 60f), "Grass") };
            for (int i = 0; i < 40; i++)
                solids.Add(Box(3, new Vector3(0f, 0.005f, -3f + 0.25f * i + 0.125f), new Vector3(10f, 0.01f, 0.25f),
                               i % 2 == 0 ? "Brick" : "Concrete"));
            if (water) solids.Add(Box(2, new Vector3(0f, 0.175f, 2f), new Vector3(10f, 0.35f, 10f), "Water"));
            var picture = new WorldPicture { Runner = work => work() };
            var rgba = Renderer.Picture(W, H, scene =>
            {
                ClientGraphicsSystem.Build(scene);
                picture.Update(scene, WorldOf(solids.ToArray()), null, budgetMs: double.MaxValue);
                ClientGraphicsSystem.Ripple(scene, picture, OpenFPS.Physics.WindAir.FromCompass(wind, 250f, 0f));
                ClientGraphicsSystem.Look(scene, pose);
                if (water) Assert.Equal(1, picture.WatersDrawn);
            }, out string error);
            Assert.True(rgba != null, error);
            GraphicsForTests.Keep($"pool-{(water ? "water" : "dry")}-{wind:F1}", rgba!, W, H);
            return rgba!;
        }
        static Vector3 Mean(byte[] rgba)
        {
            var sum = Vector3.Zero;
            for (int i = 0; i < rgba.Length; i += 4) sum += new Vector3(rgba[i], rgba[i + 1], rgba[i + 2]);
            return sum / (rgba.Length / 4);
        }
        var dry = Pool(false, 0f);
        var calm = Pool(true, 0f);
        var breeze = Pool(true, 6f);
        var (d, c) = (Mean(dry), Mean(calm));
        // A 2 per cent reflection off the top, and the depth takes more of the red than of the blue.
        Assert.InRange(c.X / d.X, 0.75f, 1.1f);
        Assert.True(c.X / c.Z < d.X / d.Z, $"through the water the floor is {c}, dry {d}");
        // The breeze moves the floor about under the water: the picture changes, and not by a uniform shade.
        double changed = 0;
        for (int i = 0; i < calm.Length; i += 4) changed += Math.Abs(calm[i] - breeze[i]);
        // 12-12: PBR Neutral's shoulder starts lower than ACES's slope on the bright floor, so the breeze moves red by
        // 1.7 a pixel where it did by more than 2; a uniform shade would move it by none.
        Assert.True(changed / (calm.Length / 4) > 1.5, $"the breeze changed red by {changed / (calm.Length / 4):F1} a pixel");
    }

    [GraphicsFact]
    public void A_painted_car_is_its_colour_under_a_clear_coat()
    {
        const int W = 320, H = 240;
        var car = OpenFPS.Models.MachineRegistry.Shell("i4_midsize");
        var red = Paints.All.Single(p => p.Name == "red");
        var pose = new ClientGraphicsSystem.Pose(new Vector3(0f, 1.7f, 0f), Vector3.Normalize(new Vector3(0f, -0.25f, 1f)));
        // The same car in its panels' own material and in red paint, broadside 5 m off.
        byte[] Car(Paint? paint)
        {
            var body = paint is { } p
                ? new WorldPicture.Body(1, car.Shell.Mesh, car.Materials, new Vector3(0f, 0f, 5f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f), p, Paints.BodyFaces)
                : new WorldPicture.Body(1, car.Shell.Mesh, car.Materials, new Vector3(0f, 0f, 5f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f));
            var picture = new WorldPicture { Runner = work => work() };
            var rgba = Renderer.Picture(W, H, scene =>
            {
                ClientGraphicsSystem.Build(scene);
                picture.Update(scene, WorldOf(Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(60f, 0.1f, 60f), "Concrete")), new[] { body }, double.MaxValue);
                ClientGraphicsSystem.Look(scene, pose);
            }, out string error);
            Assert.True(rgba != null, error);
            GraphicsForTests.Keep("car-" + (paint?.Name.Replace(' ', '-') ?? "bare"), rgba!, W, H);
            return rgba!;
        }
        var bare = Car(null);
        var painted = Car(red);
        // Pixels that changed between the two are the paint's; most of them are red.
        int changed = 0, reddish = 0;
        for (int i = 0; i < bare.Length; i += 4)
        {
            if (Math.Abs(bare[i] - painted[i]) + Math.Abs(bare[i + 1] - painted[i + 1]) + Math.Abs(bare[i + 2] - painted[i + 2]) < 30) continue;
            changed++;
            if (painted[i] > 1.5f * painted[i + 1] && painted[i] > 1.5f * painted[i + 2]) reddish++;
        }
        Assert.True(changed > W * H / 50, $"only {changed} pixels changed: the paint was not drawn");
        Assert.True(reddish > changed / 2, $"{reddish} of {changed} painted pixels are red");
    }

    /// <summary>
    /// Stage 6 step 1: a car side on with its wheels. The stock car's tyres stand proud of its shell, so a side
    /// view sees each near wheel's own face in front of the body: at its hub the rim's colour, and just outside
    /// the rim the tyre's. The far side's wheels are behind the body, as a real car's are.
    /// </summary>
    [GraphicsFact]
    public void A_car_side_on_shows_its_rims_inside_its_tyres()
    {
        const int W = 320, H = 240;
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Entity(7, EntityType.StaticObject, Vector3.Zero, new(1.95f, 1.3f, 5.1f),
                                        sound: "engine:nascar_v8", solid: false));
        var eye = new Vector3(8f, 1.2f, 0f);
        var target = new Vector3(0f, 1.2f, 0f);
        var bodies = new ClientGraphicsSystem(new LocalPlayerState()).BodiesOf(snap, ownId: -1, eye);
        var body = Assert.Single(bodies);
        Assert.NotNull(body.Wheels);
        Assert.Equal(4, body.Wheels!.Count);
        var world = WorldOf(Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(60f, 0.1f, 60f), "Concrete"));
        var picture = new WorldPicture { Runner = work => work() };
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene);
            picture.Update(scene, world, bodies, budgetMs: double.MaxValue);
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep("car-with-wheels", rgba!, W, H);

        static Vector3 Pixel(byte[] pixels, int x, int y)
        {
            int i = (y * W + x) * 4;
            return new(pixels[i], pixels[i + 1], pixels[i + 2]);
        }
        static float Luma(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
        // The same camera the picture has (Scene.Camera): a vertical field of view of 60 degrees, the top row first.
        static (int X, int Y) Project(Vector3 p, Vector3 eye, Vector3 target)
        {
            var back = Vector3.Normalize(eye - target);
            var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back));
            var up = Vector3.Cross(back, right);
            var d = p - eye;
            float depth = Vector3.Dot(d, -back), tan = MathF.Tan(30f * MathF.PI / 180f);
            float nx = Vector3.Dot(d, right) / (depth * (W / (float)H) * tan);
            float ny = Vector3.Dot(d, up) / (depth * tan);
            return ((int)MathF.Round((nx * 0.5f + 0.5f) * W), (int)MathF.Round((0.5f - ny * 0.5f) * H));
        }

        int checkedWheels = 0;
        foreach (var wheel in body.Wheels!.Where(w => w.Centre.X > 0f))
        {
            // The near side's outer face is in front of the body, so its hub's pixel is the rim's.
            float face = wheel.Centre.X + 0.5f * wheel.Width;
            var hub = Project(new Vector3(face, wheel.Centre.Y, wheel.Centre.Z), eye, target);
            // Just outside the rim, on the sidewall, is the tyre's.
            var tyre = Project(new Vector3(face, wheel.Centre.Y + 0.5f * (wheel.RimRadius + wheel.Radius), wheel.Centre.Z),
                               eye, target);
            var rimPixel = Pixel(rgba!, hub.X, hub.Y);
            var tyrePixel = Pixel(rgba!, tyre.X, tyre.Y);
            Assert.True(Luma(rimPixel) > Luma(tyrePixel) + 15f,
                        $"wheel at z {wheel.Centre.Z:F2}: its rim {rimPixel} should be brighter than its tyre {tyrePixel}");
            Assert.True(MathF.Abs(rimPixel.X - rimPixel.Z) < 40f && MathF.Abs(tyrePixel.X - tyrePixel.Z) < 40f,
                        $"the wheel's colours are neutral: rim {rimPixel}, tyre {tyrePixel}");
            checkedWheels++;
        }
        Assert.Equal(2, checkedWheels);
    }

    [TexturedFact]
    public void Textures_give_the_pattern_and_the_card_the_level()
    {
        const int W = 320, H = 240;
        var world = Yard();
        var pose = new ClientGraphicsSystem.Pose(new Vector3(0f, 1.7f, 0f), Vector3.Normalize(new Vector3(0f, -0.15f, 1f)));
        byte[] Draw(SurfaceTextures? textures, out WorldPicture picture)
        {
            var p = picture = new WorldPicture { Runner = work => work(), Textures = textures };
            var rgba = Renderer.Picture(W, H, scene =>
            {
                ClientGraphicsSystem.Build(scene);
                p.Update(scene, world, null, budgetMs: double.MaxValue);
                p.Settle(scene);
                ClientGraphicsSystem.Look(scene, pose);
            }, out string error);
            Assert.True(rgba != null, error);
            return rgba!;
        }
        var flat = Draw(null, out _);
        var textured = Draw(new SurfaceTextures { Folder = null }, out var picture);
        GraphicsForTests.Keep("lawn-and-wall-textured", textured, W, H);
        Assert.Empty(picture.TextureFailures);
        Assert.Equal(2, picture.SetsDrawn);

        // The wall's middle and the lawn's near strip, in linear light: patterned, but as bright as the card.
        static float Linear(byte c) { float v = c / 255f; return v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f); }
        (float Mean, float Spread) Region(byte[] rgba, int x0, int y0, int x1, int y1)
        {
            var l = new List<float>();
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = (y * W + x) * 4;
                    l.Add(0.2126f * Linear(rgba[i]) + 0.7152f * Linear(rgba[i + 1]) + 0.0722f * Linear(rgba[i + 2]));
                }
            float mean = l.Average();
            return (mean, MathF.Sqrt(l.Average(v => (v - mean) * (v - mean))) / mean);
        }
        foreach (var (name, box) in new[] { ("wall", (100, 100, 220, 130)), ("lawn", (40, 215, 280, 238)) })
        {
            var f = Region(flat, box.Item1, box.Item2, box.Item3, box.Item4);
            var t = Region(textured, box.Item1, box.Item2, box.Item3, box.Item4);
            Assert.InRange(t.Mean / f.Mean, 0.85f, 1.15f);
            Assert.True(t.Spread > f.Spread + 0.05f, $"the {name} has no pattern: spread {t.Spread:F3} against {f.Spread:F3}");
        }
    }

    [Fact]
    public void A_persons_surfaces_drawn_alike_are_one_mesh_each_look_with_every_triangle_and_bone_kept()
    {
        var parts = Crowd.Make(7).Ready.Parts;
        var joined = WorldPicture.Alike(parts, null, 0, null);
        // Skin, two cloths and two leathers: three looks.
        Assert.Equal(5, parts.Count);
        Assert.Equal(3, joined.Count);
        Assert.Equal(parts.Sum(p => p.Triangles), joined.Sum(p => p.Triangles));
        Assert.Equal(parts.Sum(p => p.Positions.Length), joined.Sum(p => p.Positions.Length));
        foreach (var j in joined)
        {
            Assert.True(j.Skinned);
            Assert.Equal(4 * j.Positions.Length, j.BoneWeights.Length);
            Assert.All(j.Indices, i => Assert.InRange(i, 0, j.Positions.Length - 1));
        }
        // Each joined mesh holds its surfaces' triangles, corner for corner.
        var cloth = parts.Where(p => p.Material == "Fabric").ToList();
        var corners = cloth.SelectMany(c => c.Indices.Select(i => c.Positions[i]));
        var one = joined.Single(p => p.Material == "Fabric");
        Assert.Equal(corners, one.Indices.Select(i => one.Positions[i]));
    }

    [Fact]
    public void Surfaces_of_one_material_under_different_paint_stay_apart()
    {
        // Two triangles of steel, surfaces 0 and 1.
        var shape = new MeshAsset(new[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX + Vector3.UnitY, Vector3.UnitZ + Vector3.UnitY },
                                  new[] { 0, 2, 1, 3, 5, 4 }, new byte[] { 0, 1 }, closed: false, convex: false);
        var parts = WorldPicture.Flat.Of(shape, new[] { "Metal", "Metal" });
        Assert.Equal(2, parts.Count);
        Assert.Single(WorldPicture.Alike(parts, null, 0, null));
        Assert.Single(WorldPicture.Alike(parts, Paints.Of(3), 0b11, null));
        Assert.Equal(2, WorldPicture.Alike(parts, Paints.Of(3), 0b01, null).Count);
    }

    [Fact]
    public void A_bodys_shadow_joins_its_opaque_surfaces_and_leaves_out_glass_and_water()
    {
        // Four triangles: metal, glass, water and brick.
        var corners = Enumerable.Range(0, 4).SelectMany(k => new[] { new Vector3(k, 0, 0), new Vector3(k + 1, 0, 0), new Vector3(k, 0, 1) }).ToArray();
        var shape = new MeshAsset(corners, new[] { 0, 2, 1, 3, 5, 4, 6, 8, 7, 9, 11, 10 }, new byte[] { 0, 1, 2, 3 }, closed: false, convex: false);
        var parts = WorldPicture.Flat.Of(shape, new[] { "Metal", "Glass", "Water", "Brick" });
        Assert.Equal(4, parts.Count);
        var shadow = WorldPicture.Shadow(parts);
        Assert.NotNull(shadow);
        // Glass and water cast no shadow of their own, so the proxy holds the metal and the brick alone.
        var opaque = parts.Where(p => WorldPicture.InShadow(p, shadow!)).ToList();
        Assert.Equal(new[] { "Metal", "Brick" }, opaque.Select(p => p.Material));
        Assert.Equal(opaque.SelectMany(p => p.Indices.Select(i => p.Positions[i])), shadow!.Indices.Select(i => shadow.Positions[i]));
        // One opaque surface is its own shadow already; a person's surfaces are skinned and cast their own.
        Assert.Null(WorldPicture.Shadow(parts.Where(p => p.Material != "Brick").ToList()));

        // A person's skinned surfaces join into one that bends with the same bones.
        var person = Crowd.Make(7).Ready.Parts;
        var bent = WorldPicture.Shadow(person);
        Assert.NotNull(bent);
        Assert.True(bent!.Skinned);
        Assert.Equal(person[0].BoneCount, bent.BoneCount);
        Assert.Equal(person.Sum(p => p.Indices.Length), bent.Indices.Length);
        Assert.Equal(person.SelectMany(p => p.BoneIndices), bent.BoneIndices);
    }
}

/// <summary>A picture drawn with the texture sets: needs Filament and the packed files (OPENFPS_TEXTURES).</summary>
public sealed class TexturedFactAttribute : FactAttribute
{
    public TexturedFactAttribute()
    {
        if (!GraphicsForTests.Available)
            Skip = "Needs Filament: run on its own with OPENFPS_GRAPHICS_TESTS=1 (see GraphicsForTests).";
        else if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("OPENFPS_TEXTURES")))
            Skip = "Needs the packed texture sets: OPENFPS_TEXTURES=<host or folder> (tools/textures/pack.py).";
    }
}
