using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;
using static OpenFPS.Graphics.MeasuredBody;

namespace OpenFPS.Tests;

/// <summary>
/// The trailer in the world (docs/TRAILER.md section 5, stage 8 item 3): the client draws a trailer entity from
/// its TrailerComponent at the wire pose with its wheels, liveries and tyre marks, and a car is not given a
/// trailer body.
/// </summary>
public class TrailerPictureTests
{
    private readonly ITestOutputHelper _out;
    public TrailerPictureTests(ITestOutputHelper output) => _out = output;

    private static WorldSnapshot Trailer(Vector3 at, int id, int wheels = 4, float spin = 0f, bool sliding = false,
                                         byte surface = 0, string preset = "dry_van_48", float rotation = 0f)
    {
        var def = new EntityDefinition
        {
            EntityId = id, Type = EntityType.NPC,
            Collider = new ColliderComponent
            {
                Shape = ColliderShape.Box,
                Size = new Vector3(TrailerGeometry.BodyWidthMetres, TrailerGeometry.BodyHeightMetres, TrailerGeometry.BodyLengthMetres),
                IsSolid = true,
            },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = "trailer:dry_van_48" },
            Trailer = new TrailerComponent { Preset = preset, TowedById = -1 },
        };
        var states = new WheelState[wheels];
        for (int i = 0; i < wheels; i++)
            states[i] = sliding
                ? WheelState.Encode(15000f, 20f, -0.5f, 0f, surface, 1.3f)
                : WheelState.Encode(0f, spin, 0f, 0f, surface, 0f);
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(new EntitySnapshot
        {
            Id = id, Definition = def,
            Transform = new Transform { Position = at, Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, rotation) },
            Wheels = states,
        });
        return snap;
    }

    private static WorldSnapshot Car(Vector3 at, int id = 9)
    {
        var def = new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(1.95f, 1.3f, 5.1f), IsSolid = false },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = "engine:nascar_v8" },
        };
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(new EntitySnapshot
        {
            Id = id, Definition = def, Transform = new Transform { Position = at, Rotation = Quaternion.Identity },
            Wheels = Enumerable.Range(0, 4).Select(_ => WheelState.Encode(0f, 0f, 0f, 0f, 0, 0f)).ToArray(),
        });
        return snap;
    }

    [Fact]
    public void A_trailer_entity_gets_its_body_and_wheels_at_its_wire_pose()
    {
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        var at = new Vector3(3f, 0f, 20f);
        var body = graphics.BodiesOf(Trailer(at, 42, rotation: 0.4f), ownId: -1, eye: Vector3.Zero).Single();
        var f = TrailerPicture.Figures;
        Assert.Equal(at, body.Position);
        Assert.Equal(Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.4f), body.Rotation);
        var all = body.Shape.Vertices.Concat(body.Parts!.Where(p => p.Shape != null)
            .SelectMany(p => p.Shape!.Mesh.Vertices)).ToList();
        var lo = new Vector3(all.Min(v => v.X), all.Min(v => v.Y), all.Min(v => v.Z));
        var hi = new Vector3(all.Max(v => v.X), all.Max(v => v.Y), all.Max(v => v.Z));
        Assert.InRange(lo.X, -f.Width / 2f - 0.001f, -f.Width / 2f + 0.001f);
        Assert.InRange(hi.X, f.Width / 2f - 0.001f, f.Width / 2f + 0.001f);
        Assert.InRange(body.Shape.BoundsMin.Y, f.Underside - 0.001f, f.Underside + 0.001f);
        Assert.InRange(lo.Y, 0f, f.Underside - 0.10f);
        Assert.InRange(hi.Y, f.Height - 0.001f, f.Height + 0.001f);
        Assert.InRange(lo.Z, f.RearZ - 0.001f, f.RearZ + 0.001f);
        Assert.InRange(hi.Z, f.NoseZ - 0.001f, f.NoseZ + 0.001f);

        Assert.NotNull(body.Wheels);
        Assert.Equal(4, body.Wheels!.Count);
        var fits = TrailerWheels.Of();
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(fits[i].X, body.Wheels[i].Centre.X, 4);
            Assert.Equal(fits[i].Y, body.Wheels[i].Centre.Y, 4);
            Assert.Equal(fits[i].Z, body.Wheels[i].Centre.Z, 4);
            Assert.Equal(0.507f, body.Wheels[i].Radius, 4);
            Assert.Equal(0.295f, body.Wheels[i].Width, 4);
            Assert.Equal(0.28575f, body.Wheels[i].RimRadius, 4);
            Assert.Equal(2, body.Wheels[i].Tyres);
            Assert.Equal(0f, body.Wheels[i].Steer);
        }
        Assert.Equal(RimKind.Budd, body.Rim!.Value.Kind);
        Assert.NotNull(body.Parts);
        _out.WriteLine($"the trailer draws {body.Parts!.Count} mounted part groups and {body.Wheels!.Count} wheel positions");
        Assert.True(body.Parts!.Count >= 10, $"the trailer's mounted parts are drawn: {body.Parts!.Count}");
        Assert.Equal(0u, body.PaintedSurfaces);
        Assert.NotNull(body.Coats);
    }

    [Fact]
    public void A_vehicle_does_not_get_a_trailer_body_and_a_trailer_needs_its_preset()
    {
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        var trailer = graphics.BodiesOf(Trailer(Vector3.Zero, 42), ownId: -1, eye: new Vector3(8f, 1f, 0f)).Single();
        var car = graphics.BodiesOf(Car(Vector3.Zero), ownId: -1, eye: new Vector3(8f, 1f, 0f)).Single();
        Assert.NotEqual(trailer.Shape.Hash, car.Shape.Hash);
        Assert.True(car.Shape.BoundsMax.Z - car.Shape.BoundsMin.Z < 6f, "the car keeps its own 5.1 m body");
        Assert.Equal(4, car.Wheels!.Count);
        Assert.All(car.Wheels!, w => Assert.Equal(1, w.Tyres));

        // The trailer body is keyed by TrailerComponent, not by the sound id: without its preset it is a box.
        var noPreset = graphics.BodiesOf(Trailer(Vector3.Zero, 43, preset: ""), ownId: -1, eye: new Vector3(8f, 1f, 0f)).Single();
        Assert.NotEqual(trailer.Shape.Hash, noPreset.Shape.Hash);
        Assert.Null(noPreset.Wheels);
    }

    [Fact]
    public void The_trailer_wears_white_aluminium_or_a_coloured_stripe_by_its_id()
    {
        int whiteId = Enumerable.Range(1, 600).First(id => TrailerBody.LiveryNameFor(id) == "trailer white");
        int whiteId2 = Enumerable.Range(1, 600).Last(id => TrailerBody.LiveryNameFor(id) == "trailer white");
        int aluminiumId = Enumerable.Range(1, 600).First(id => TrailerBody.LiveryNameFor(id) == "natural aluminium");
        int stripeId = Enumerable.Range(1, 600).First(id => TrailerBody.LiveryNameFor(id) == "fleet blue stripe");
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        var eye = new Vector3(8f, 1f, 0f);
        WorldPicture.Body Of(int id) => graphics.BodiesOf(Trailer(Vector3.Zero, id), -1, eye).Single();
        var white = Of(whiteId);
        var white2 = Of(whiteId2);
        var aluminium = Of(aluminiumId);
        var coloured = Of(stripeId);

        uint panel = 1u << (int)Slot.Panel, stripe = 1u << (int)Slot.Stripe;
        string CoatOf(WorldPicture.Body body, uint surface)
            => body.Coats!.Single(c => (c.Surfaces & surface) != 0).Paint.Name;
        Assert.Equal("fleet white", CoatOf(white, panel));
        Assert.Equal("fleet white", CoatOf(white, stripe));
        Assert.Equal("bare aluminium", CoatOf(aluminium, panel));
        Assert.Equal("bare aluminium", CoatOf(aluminium, stripe));
        Assert.Equal("fleet blue", CoatOf(coloured, panel));
        Assert.Equal("fleet white", CoatOf(coloured, stripe));
        Assert.All(new[] { white, aluminium, coloured }, b =>
        {
            Assert.Equal(0u, b.PaintedSurfaces);
            Assert.NotNull(b.Coats);
            Assert.DoesNotContain(b.Coats!, c => c.Paint.Name == "Glass");
        });
        Assert.Same(white.Shape, white2.Shape);
        Assert.Equal(white.Shape.Hash, coloured.Shape.Hash);
    }

    [Fact]
    public void The_trailer_wheels_carry_spin_and_lay_marks_from_its_wire_wheels()
    {
        byte asphalt = RoadSurfaces.IndexOf("Asphalt");
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        for (int f = 0; f <= 30; f++)
        {
            var snap = Trailer(new Vector3(0f, 0f, f / 6f), 7, sliding: true, surface: asphalt);
            var body = graphics.BodiesOf(snap, -1, Vector3.Zero, f / 60.0).Single();
            Assert.Equal(4, body.Wheels!.Count);
            Assert.All(body.Wheels!, w => Assert.Equal(2, w.Tyres));
        }
        var quads = new List<TyreMarks.Quad>();
        graphics.Marks.Take(quads);
        _out.WriteLine($"{quads.Count} quads laid by the trailer's four dual positions");
        Assert.InRange(quads.Count, 4 * 13, 4 * 15);
        foreach (var fit in TrailerWheels.Of())
        {
            var on = quads.Where(q => MathF.Abs(0.5f * (q.EndLeft.X + q.EndRight.X) - fit.X) < 0.02f).ToList();
            Assert.NotEmpty(on);
            Assert.Contains(on, q => MathF.Abs(0.5f * (q.EndLeft.Z + q.EndRight.Z) - (fit.Z + 5f)) < 0.2f);
            Assert.All(on, q => Assert.Equal(fit.Width, Vector3.Distance(q.EndLeft, q.EndRight), 4));
        }

        var spinGraphics = new ClientGraphicsSystem(new LocalPlayerState());
        var rolling = Trailer(Vector3.Zero, 8, spin: 3f, surface: asphalt);
        var first = spinGraphics.BodiesOf(rolling, -1, Vector3.Zero, 10.0).Single();
        var second = spinGraphics.BodiesOf(rolling, -1, Vector3.Zero, 11.0).Single();
        Assert.Equal(first.Wheels![0].Spin + 3f, second.Wheels![0].Spin, 3);
    }

    // ── A picture: the trailer's road shadow beside a car's (docs/TRAILER.md section 5) ──────────

    private const int W = 640, H = 360;

    private static TriangleWorld Road()
    {
        var surface = new Surface("Asphalt", new Construction(Vector3.One, new WallBuild(0f, 0f, 0)),
                                  GeometryLayers.Physical | GeometryLayers.Acoustics, SurfaceFlags.None, 0f);
        var solid = SolidSpec.OfShape(1, new Vector3(0f, -0.05f, 0f), Quaternion.Identity, new Vector3(120f, 0.1f, 120f),
                                      surface, null, AcousticRegistry.IsGlass);
        return new TriangleWorldBuilder(250f).Build(new[] { solid }, Array.Empty<SolidSpec>());
    }

    private static byte[] Shadow(bool trailer, bool withBody)
    {
        var light = ClientGraphicsSystem.LightAt(15f, OpenFPS.Environment.AirLayers.EquinoxDay);
        var eye = new Vector3(-12f, 2f, 0f);
        var target = new Vector3(0f, 0.8f, 0f);
        var world = Road();
        var bodies = withBody
            ? trailer
                ? new ClientGraphicsSystem(new LocalPlayerState()).BodiesOf(Trailer(Vector3.Zero, 7), -1, eye)
                : new ClientGraphicsSystem(new LocalPlayerState()).BodiesOf(Car(Vector3.Zero), -1, eye)
            : null;
        var picture = new WorldPicture { Runner = work => work(), JoinCarShadows = true };
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene, light);
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
            for (int f = 0; f < 2; f++) picture.Update(scene, world, bodies, double.MaxValue);
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
        }, out string error);
        Assert.True(rgba != null, error);
        return rgba!;
    }

    private static float Linear(float screen)
    {
        float c = screen / 255f;
        return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }

    private static float Luma(byte[] p, int i) => 0.2126f * p[i] + 0.7152f * p[i + 1] + 0.0722f * p[i + 2];

    private static (int X, int Y) Project(Vector3 p, Vector3 eye, Vector3 target)
    {
        p = Axes.ToFilament(p); eye = Axes.ToFilament(eye); target = Axes.ToFilament(target);
        var back = Vector3.Normalize(eye - target);
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back));
        var up = Vector3.Cross(back, right);
        var d = p - eye;
        float depth = Vector3.Dot(d, -back), tan = MathF.Tan(30f * MathF.PI / 180f);
        float nx = Vector3.Dot(d, right) / (depth * (W / (float)H) * tan);
        float ny = Vector3.Dot(d, up) / (depth * tan);
        return ((int)MathF.Round((nx * 0.5f + 0.5f) * W), (int)MathF.Round((0.5f - ny * 0.5f) * H));
    }

    private static float RoadLuma(byte[] rgba, Vector3 eye, Vector3 target, float x, float z)
    {
        var (px, py) = Project(new Vector3(x, 0f, z), eye, target);
        return Luma(rgba, 4 * (py * W + px));
    }

    private static int DarkPixels(byte[] plain, byte[] withBody)
    {
        int dark = 0;
        for (int i = 0; i < W * H * 4; i += 4)
            if (Luma(plain, i) - Luma(withBody, i) > 15f) dark++;
        return dark;
    }

    [GraphicsFact]
    public void The_trailer_shadow_shows_the_longer_box_and_the_road_under_its_gap()
    {
        var eye = new Vector3(-12f, 2f, 0f);
        var target = new Vector3(0f, 0.8f, 0f);
        var plain = Shadow(trailer: false, withBody: false);
        var car = Shadow(trailer: false, withBody: true);
        var trailer = Shadow(trailer: true, withBody: true);
        GraphicsForTests.Keep("trailer-shadow-car", car, W, H);
        GraphicsForTests.Keep("trailer-shadow-trailer", trailer, W, H);

        float carRatio = Linear(RoadLuma(car, eye, target, 0f, 0f)) / Linear(RoadLuma(car, eye, target, -6f, 0f));
        float trailerRatio = Linear(RoadLuma(trailer, eye, target, 0f, 0f)) / Linear(RoadLuma(trailer, eye, target, -6f, 0f));
        int carDark = DarkPixels(plain, car), trailerDark = DarkPixels(plain, trailer);
        _out.WriteLine($"road under the middle: car {carRatio:F3}, trailer {trailerRatio:F3} of open road;"
                     + $" shadowed pixels: car {carDark}, trailer {trailerDark}");
        // From the eye 2 m up, the car's side hides the road under its middle, so that pixel is its panel; the
        // trailer's 1.0668 m underside shows the road there, lying in the box's shade.
        Assert.True(carRatio > 1f, $"the car's side hides the road under its middle: {carRatio:F3}");
        Assert.InRange(trailerRatio, 0.10f, 0.80f);
        // The 14.6304 m box casts a much longer shadow than the 5.1 m car.
        Assert.True(carDark > 200, $"the car casts a shadow: {carDark} pixels");
        Assert.True(trailerDark > carDark * 1.5f, $"the longer box casts the longer shadow: {trailerDark} against {carDark} pixels");
    }

    private static WorldSnapshot Tractor(int id)
    {
        var def = new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(2.5f, 2.85f, 8.5f), IsSolid = false },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = "engine:diesel_truck" },
        };
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(new EntitySnapshot
        {
            Id = id, Definition = def, Transform = new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity },
            Wheels = Enumerable.Range(0, 6).Select(_ => WheelState.Encode(0f, 0f, 0f, 0f, 0, 0f)).ToArray(),
        });
        return snap;
    }

    /// <summary>Stills for looking at by eye (kept with OPENFPS_GRAPHICS_OUT): each livery from the front, flank,
    /// rear, close behind the doors and beside the tandem.</summary>
    [GraphicsFact]
    public void Stills_of_the_coupled_tractor_and_trailer()
    {
        var state = new TrailerFollowerState();
        var pose = new TrailerFollower().Reset(ref state, new TractorPose(Vector3.Zero, 0f));
        var at = new Vector3(pose.Centre.X, 0f, pose.Centre.Z);
        _out.WriteLine($"trailer centre {pose.Centre}, kingpin {pose.Kingpin}");
        var light = ClientGraphicsSystem.LightAt(15f, OpenFPS.Environment.AirLayers.EquinoxDay);
        var world = Road();
        const int w = 1280, h = 720;
        foreach (var livery in new[] { "trailer white", "natural aluminium", "fleet blue stripe" })
        {
            int id = Enumerable.Range(100, 600).First(i => TrailerBody.LiveryNameFor(i) == livery);
            var views = new (string Name, Vector3 Eye, Vector3 Target)[]
            {
                ("front", new Vector3(9f, 3f, 11f), new Vector3(0f, 1.8f, -6f)),
                ("flank", new Vector3(24f, 2.2f, -6f), new Vector3(0f, 1.8f, -6f)),
                ("rear", new Vector3(-7f, 2.4f, -25f), new Vector3(0f, 1.8f, -12f)),
                ("rear-close", new Vector3(-2.5f, 1.7f, -22f), new Vector3(0f, 1.5f, -16.3f)),
                ("under", new Vector3(5f, 0.9f, -9f), new Vector3(0f, 0.9f, -12f)),
            };
            foreach (var (name, eye, target) in views)
            {
                var graphics = new ClientGraphicsSystem(new LocalPlayerState());
                var bodies = graphics.BodiesOf(Tractor(7), -1, eye).Concat(graphics.BodiesOf(Trailer(at, id), -1, eye)).ToList();
                var picture = new WorldPicture { Runner = work => work(), JoinCarShadows = true };
                byte[]? rgba = Renderer.Picture(w, h, scene =>
                {
                    ClientGraphicsSystem.Build(scene, light);
                    ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
                    for (int f = 0; f < 2; f++) picture.Update(scene, world, bodies, double.MaxValue);
                    ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
                }, out string error);
                Assert.True(rgba != null, error);
                GraphicsForTests.Keep($"trailer-{livery.Replace(' ', '-')}-{name}", rgba!, w, h);
            }
        }
    }
}
