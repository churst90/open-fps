using System.Numerics;
using System.Runtime.CompilerServices;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Environment;
using OpenFPS.Materials;
using OpenFPS.Server.Systems;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Models;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The five car bodies imported from CC BY 4.0 models (docs/GRAPHICS.md, stage 6, imported bodies): what the bake left
/// in Vehicles.bin.br is each car's size, within its wheels and arches, small enough, painted, and without a maker's
/// mark; the vehicles that name them find them, and a picture of each shows its paint, its ground and its wheels.
/// </summary>
public class ImportedBodyTests
{
    // Each baked car's figures as the real car is published (length, width without mirrors, height, wheelbase, m) and the
    // presets that wear it. The figures are tools/vehicles/bake.py's own; they are the real cars' as best known, not
    // the model's, so a model that were scaled wrongly would fail here.
    private static readonly Dictionary<string, (float Length, float Width, float Height, float Wheelbase, string[] Presets)> Cars = new()
    {
        ["hellcat"] = (5.04f, 2.04f, 1.48f, 3.05f, new[] { "v8_blown", "v8_bigcam" }),
        ["cadillac"] = (5.70f, 2.00f, 1.45f, 3.09f, new[] { "i6", "v6" }),
        ["ramvan"] = (4.45f, 1.80f, 1.65f, 2.84f, new[] { "step_van" }),
        ["sports"] = (4.49f, 1.88f, 1.24f, 2.71f, new[] { "v8_sports", "v10", "v12" }),
        ["compact"] = (4.65f, 1.80f, 1.41f, 2.70f, new[] { "i4_compact", "i4_midsize" }),
    };

    public static TheoryData<string> Names => new(Cars.Keys);
    public static TheoryData<string> Presets => new(Cars.Values.SelectMany(c => c.Presets));

    // Words a maker's mark is made of: a name, a model's, a badge, a plate. The bake's list (tools/vehicles/bake.py, MAKER).
    private static readonly string[] Marks =
    {
        "dodge", "chrysler", "ram", "srt", "hellcat", "redeye", "charger", "plymouth", "cadillac", "deville", "fleetwood",
        "chevrolet", "chevy", "corvette", "stingray", "honda", "civic", "scorpion", "logo", "badge", "emblem", "plate",
        "decal", "sticker",
    };

    private static string Repo([CallerFilePath] string here = "") => Path.GetDirectoryName(Path.GetDirectoryName(here))!;

    [Fact]
    public void Every_car_the_bake_names_is_in_the_file_and_no_other()
        => Assert.Equal(Cars.Keys.Order(), ImportedBodies.Names.Order());

    [Theory, MemberData(nameof(Names))]
    public void A_car_is_within_five_per_cent_of_the_real_cars_figures(string name)
    {
        var car = ImportedBodies.Of(name)!;
        var (length, width, height, wheelbase, _) = Cars[name];
        Assert.InRange(car.Length, length * 0.95f, length * 1.05f);
        Assert.InRange(car.Width, width * 0.95f, width * 1.05f);
        Assert.InRange(car.Height, height * 0.95f, height * 1.05f);
        Assert.InRange(car.FrontZ - car.RearZ, wheelbase * 0.95f, wheelbase * 1.05f);
    }

    [Theory, MemberData(nameof(Names))]
    public void A_car_is_small_enough_and_has_paint_and_glass(string name)
    {
        var car = ImportedBodies.Of(name)!;
        Assert.InRange(car.Indices.Length / 3, 1, 40000);
        Assert.True(car.Positions.Length <= 65536, "a triangle's index is 16 bits");
        int Count(MeasuredBody.Slot s) => car.Slots.Count(x => x == (byte)s);
        // The slots' paint: what the vehicle's id picks the colour of.
        Assert.True(Count(MeasuredBody.Slot.Panel) > 0, "no panel");
        Assert.True(Count(MeasuredBody.Slot.Glass) > 0, "no glass");
        Assert.True(Count(MeasuredBody.Slot.Panel) + Count(MeasuredBody.Slot.Door) + Count(MeasuredBody.Slot.Roof) > car.Slots.Length / 3,
                    "under a third of it is paint");
        Assert.All(car.Slots, s => Assert.InRange(s, (byte)0, (byte)11));
        Assert.All(car.Indices, i => Assert.InRange(i, 0, car.Positions.Length - 1));
        Assert.All(car.Normals, n => Assert.InRange(n.Length(), 0.9f, 1.1f));
    }

    [Theory, MemberData(nameof(Names))]
    public void A_cars_wheels_sit_in_its_arches_and_no_body_is_inside_a_tyre(string name)
    {
        var car = ImportedBodies.Of(name)!;
        // The tyres stand inside the body's length and width, and under its roof.
        Assert.InRange(car.FrontZ, -car.Length / 2f, car.Length / 2f);
        Assert.InRange(car.RearZ, -car.Length / 2f, car.Length / 2f);
        Assert.InRange(car.Track / 2f + car.TyreWidth / 2f, 0f, car.Width / 2f + 0.05f);
        Assert.InRange(car.HubY + car.TyreRadius, 0f, car.Height);
        Assert.InRange(car.HubY, car.TyreRadius - 0.03f, car.TyreRadius + 0.03f);
        // An arch is empty round its tyre: no triangle of the body's has its middle in a tyre's cylinder.
        var tyres = new List<(float X, float Z)>();
        foreach (float z in new[] { car.FrontZ, car.RearZ })
            foreach (float side in new[] { -1f, 1f }) tyres.Add((side * car.Track / 2f, z));
        for (int t = 0; t < car.Indices.Length; t += 3)
        {
            var middle = (car.Positions[car.Indices[t]] + car.Positions[car.Indices[t + 1]] + car.Positions[car.Indices[t + 2]]) / 3f;
            foreach (var (x, z) in tyres)
            {
                float radial = MathF.Sqrt((middle.Y - car.HubY) * (middle.Y - car.HubY) + (middle.Z - z) * (middle.Z - z));
                Assert.False(radial < car.TyreRadius * 0.95f && MathF.Abs(middle.X - x) < car.TyreWidth / 2f * 0.95f,
                             $"{name}: a triangle at {middle} is inside the tyre at x {x}, z {z}");
            }
        }
    }

    [Theory, MemberData(nameof(Names))]
    public void No_name_that_is_kept_is_a_makers_mark(string name)
    {
        var kept = File.ReadAllLines(Path.Combine(Repo(), "tools", "vehicles", "kept_names.tsv"))
                       .Select(l => l.Split('\t')).Where(f => f[0] == name).Select(f => f[1]).ToList();
        Assert.NotEmpty(kept);
        foreach (string n in kept)
        {
            // Words are runs of letters, and a capital after a small letter starts another ("BadgeLogo").
            var words = System.Text.RegularExpressions.Regex.Matches(
                    System.Text.RegularExpressions.Regex.Replace(n, "([a-z])([A-Z])", "$1 $2"), "[A-Za-z]+")
                .Select(m => m.Value.ToLowerInvariant());
            Assert.Empty(words.Intersect(Marks));
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void A_vehicle_that_names_an_imported_body_finds_it(string preset)
    {
        Assert.True(MeasuredBody.Has(preset));
        Assert.True(MeasuredBody.IsImported(preset));
        var car = Cars.First(c => c.Value.Presets.Contains(preset));
        var (built, fit) = Build(preset);
        Assert.NotNull(built.Ready);
        // The fit takes out only what is inside the game's tyres.
        int baked = ImportedBodies.Of(car.Key)!.Indices.Length / 3;
        Assert.InRange(built.Mesh.TriangleCount, baked - 400, baked);
        // The body is its vehicle's length, width and height.
        Assert.Equal(fit.Length, built.Mesh.BoundsMax.Z - built.Mesh.BoundsMin.Z, 1);
        Assert.InRange(built.Mesh.BoundsMax.Y, fit.Height * 0.98f, fit.Height * 1.02f);
        Assert.NotEmpty(built.Fittings.Lamps);
        Assert.Contains(built.Fittings.Lamps, l => l.Kind == CarFittings.LampKind.Head);
        Assert.Contains(built.Fittings.Lamps, l => l.Kind == CarFittings.LampKind.Tail);
        // Every other vehicle keeps the body it had: a built outline, with no baked mesh.
        Assert.NotNull(MeasuredBody.StandIn(preset, fit, "Steel"));
        Assert.Null(MeasuredBody.StandIn(preset, fit, "Steel")!.Ready);
    }

    [Fact]
    public void Only_the_ten_presets_name_an_imported_body()
        => Assert.Equal(Cars.Values.SelectMany(c => c.Presets).Order(), MeasuredBody.Presets.Where(MeasuredBody.IsImported).Order());

    [Theory, MemberData(nameof(Presets))]
    public void The_games_wheels_stand_in_the_fitted_arches(string preset)
    {
        var (built, _) = Build(preset);
        var vehicle = MachineRegistry.VehicleFor(preset);
        var mesh = built.Mesh;
        // Where the game draws a wheel (the physics' own), no triangle of the body has its middle.
        foreach (var w in VehicleWheels.Of(vehicle))
            for (int t = 0; t < mesh.Indices.Length; t += 3)
            {
                var m = (mesh.Vertices[mesh.Indices[t]] + mesh.Vertices[mesh.Indices[t + 1]] + mesh.Vertices[mesh.Indices[t + 2]]) / 3f;
                float radial = MathF.Sqrt((m.Y - w.Y) * (m.Y - w.Y) + (m.Z - w.Z) * (m.Z - w.Z));
                Assert.False(radial < w.Radius * 0.95f && MathF.Abs(m.X - w.X) < w.Width / 2f * 0.95f,
                             $"{preset}: a triangle at {m} is inside the wheel at x {w.X}, z {w.Z}");
            }
    }

    private static (MeasuredBody.Built Body, MeasuredBody.Fit Fit) Build(string preset)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle));
        Assert.NotNull(fit);
        var built = MeasuredBody.For(preset, fit.Value, MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel));
        Assert.NotNull(built);
        return (built, fit.Value);
    }

    // ---- Pictures ----

    private const int W = 640, H = 400;

    // A preset to draw each car with, and the paint its id picks (Paints.Of) is whatever it is: the checks name no colour.
    private static readonly Dictionary<string, string> Drawn = new()
    {
        ["hellcat"] = "v8_blown", ["cadillac"] = "i6", ["ramvan"] = "step_van", ["sports"] = "v10", ["compact"] = "i4_compact",
    };

    /// <summary>
    /// Each car on a concrete lot at noon, seen from its side and from its front three-quarter: the ground is lit and
    /// not black or white, the flank is not the ground's colour, and the tyre is dark where the vehicle's wheel stands.
    /// The pictures are kept (OPENFPS_GRAPHICS_OUT) as imported-NAME-VIEW.png.
    /// </summary>
    [GraphicsFact] public void The_hellcat_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("hellcat");
    [GraphicsFact] public void The_cadillac_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("cadillac");
    [GraphicsFact] public void The_van_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("ramvan");
    [GraphicsFact] public void The_sports_car_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("sports");
    [GraphicsFact] public void The_compact_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("compact");

    private static void Draw(string name)
    {
        foreach (string view in new[] { "side", "three-quarter" }) Draw(name, view);
    }

    private static void Draw(string name, string view)
    {
        string preset = Drawn[name];
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Car(9, "engine:" + preset));
        var vehicle = MachineRegistry.VehicleFor(preset);
        var wheels = VehicleWheels.Of(vehicle);
        var eye = view == "side" ? new Vector3(8f, 1.1f, 0f) : new Vector3(5.2f, 1.7f, 6.5f);
        var target = new Vector3(0f, 0.7f, 0f);
        var world = new TriangleWorldBuilder(250f).Build(new[] { Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(60f, 0.1f, 60f), "Concrete") },
                                                         Array.Empty<SolidSpec>());
        // The body is made on another thread; the picture is taken when it is.
        IReadOnlyList<WorldPicture.Body> bodies;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while ((bodies = graphics.BodiesOf(snap, -1, eye, 100.0, new List<CarLights.Light>()))[0].Ready == null)
        {
            Assert.True(clock.Elapsed.TotalSeconds < 60, "the imported body was not made in a minute");
            Thread.Sleep(20);
        }
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            var picture = new WorldPicture { Runner = work => work() };
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(12f, 80));
            picture.Update(scene, world, bodies, budgetMs: double.MaxValue);
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep($"imported-{name}-{view}", rgba!, W, H);

        // The ground, in front of the car at the bottom of the picture, is lit concrete, neither black nor white.
        var ground = Pixel(rgba!, W / 2, H - 12);
        Assert.InRange(Luma(ground), 30f, 235f);
        // The flank, at the sill, is not the ground.
        var fit = VehicleWheels.BodyFitOf(vehicle, wheels)!.Value;
        var flank = Pixel(rgba!, Project(new Vector3(fit.Width / 2f - 0.02f, 0.62f, -0.2f), eye, target, W, H));
        Assert.True(Vector3.Distance(flank, ground) > 12f, $"{name} {view}: the flank {flank} is the ground's {ground}");
        // Each wheel on the near side is dark at its tread's lower rear, in the arch's shade.
        foreach (var w in wheels.Where(w => w.X > 0f))
        {
            var tyre = Pixel(rgba!, Project(new Vector3(w.X + w.Width / 2f, w.Y - w.Radius * 0.8f, w.Z), eye, target, W, H));
            Assert.True(Luma(tyre) < 90f, $"{name} {view}: the tyre at z {w.Z} is {tyre}");
        }
    }

    private static EntitySnapshot Car(int id, string sound)
    {
        var def = new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(2f, 1.55f, 5.1f), IsSolid = false },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = sound },
        };
        return new EntitySnapshot { Id = id, Definition = def, Transform = new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity } };
    }

    private static SolidSpec Box(int owner, Vector3 centre, Vector3 size, string material)
        => SolidSpec.OfShape(owner, centre, Quaternion.Identity, size,
                             new Surface(material, new Construction(Vector3.One, new WallBuild(0f, 0f, 0)),
                                         GeometryLayers.Physical | GeometryLayers.Acoustics, SurfaceFlags.None, 0f),
                             null, AcousticRegistry.IsGlass);

    private static Vector3 Pixel(byte[] rgba, int x, int y)
    {
        int i = (Math.Clamp(y, 0, H - 1) * W + Math.Clamp(x, 0, W - 1)) * 4;
        return new Vector3(rgba[i], rgba[i + 1], rgba[i + 2]);
    }

    private static Vector3 Pixel(byte[] rgba, (int X, int Y) at) => Pixel(rgba, at.X, at.Y);

    private static float Luma(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;

    // A point's pixel in a picture the camera of Scene.Camera took: a vertical field of view of 60 degrees, top row first.
    private static (int X, int Y) Project(Vector3 p, Vector3 eye, Vector3 target, int w, int h)
    {
        var back = Vector3.Normalize(eye - target);
        var right = Vector3.Normalize(Vector3.Cross(back, Vector3.UnitY));
        var up = Vector3.Cross(right, back);
        var d = p - eye;
        float depth = Vector3.Dot(d, -back), tan = MathF.Tan(30f * MathF.PI / 180f);
        return ((int)MathF.Round((Vector3.Dot(d, right) / (depth * (w / (float)h) * tan) * 0.5f + 0.5f) * w),
                (int)MathF.Round((0.5f - Vector3.Dot(d, up) / (depth * tan) * 0.5f) * h));
    }
}
