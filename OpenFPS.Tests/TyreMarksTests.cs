using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Sound;
using Xunit;
using Xunit.Abstractions;
using GShapes = OpenFPS.Graphics.Shapes;

namespace OpenFPS.Tests;

/// <summary>
/// Stage 5 step 4 of docs/GRAPHICS.md: tyre marks. A wheel lays rubber only while it slides on a coherent surface, as
/// much as its friction work on the road; its strip follows its contact point, the tyre's width, unbroken while it
/// slides; the marks wear by half each half-life, faster in rain; and in a picture a strip darkens the road under it.
/// </summary>
public class TyreMarksTests
{
    private readonly ITestOutputHelper _output;
    public TyreMarksTests(ITestOutputHelper output) => _output = output;

    private static readonly byte Asphalt = RoadSurfaces.IndexOf("Asphalt");
    private static readonly TyreMechanics Tyre = TyreMechanics.SportsOnAsphalt;
    private const float Width = 0.205f;

    /// <summary>A wheel loaded with <paramref name="newtons"/> at a slip ratio and angle, its demand given.</summary>
    private static WheelState Wheel(float newtons, float slipRatio, float slipAngle, float demand, byte surface,
                                    float waterMm = 0f)
        => WheelState.Encode(newtons, 20f, slipRatio, slipAngle, surface, demand, waterMm);

    [Fact]
    public void A_wheel_lays_rubber_only_while_it_slides_on_a_coherent_surface()
    {
        float locked = TyreMarks.Cover(Wheel(3500f, -1f, 0f, 1.3f, Asphalt), Tyre, Width, 14f);
        float gripping = TyreMarks.Cover(Wheel(3500f, -0.1f, 0f, 0.95f, Asphalt), Tyre, Width, 14f);
        _output.WriteLine($"a car's locked wheel on dry asphalt covers {locked:P0} of the road; gripping {gripping:P0}");
        Assert.Equal(0f, gripping);
        Assert.InRange(locked, 0.4f, 0.8f);
        foreach (string loose in new[] { "Gravel", "Dirt", "Snow", "Ice" })
            Assert.Equal(0f, TyreMarks.Cover(Wheel(3500f, -1f, 0f, 1.3f, RoadSurfaces.IndexOf(loose)), Tyre, Width, 14f));
        // Off the ground nothing is laid, however it spins.
        Assert.Equal(0f, TyreMarks.Cover(Wheel(0f, 1f, 0f, 1.5f, Asphalt), Tyre, Width, 14f));
    }

    [Fact]
    public void The_cover_follows_the_friction_work_on_the_road()
    {
        // One locked wheel is worked as hard as its load and its grip: twice the load does twice the work.
        float light = TyreMarks.Cover(Wheel(2000f, -1f, 0f, 1.3f, Asphalt), Tyre, Width, 14f);
        float heavy = TyreMarks.Cover(Wheel(4000f, -1f, 0f, 1.3f, Asphalt), Tyre, Width, 14f);
        Assert.Equal(1f - (1f - light) * (1f - light), heavy, 2);
        // A wheel just past its peak sideways slides little for each metre it goes; one locked slides all of it.
        float drifting = TyreMarks.Cover(Wheel(3500f, 0f, 0.15f, 1.05f, Asphalt), Tyre, Width, 14f);
        float locked = TyreMarks.Cover(Wheel(3500f, -1f, 0f, 1.3f, Asphalt), Tyre, Width, 14f);
        _output.WriteLine($"drifting at 0.15 rad covers {drifting:P0}, locked {locked:P0}");
        Assert.InRange(drifting, 0.05f, locked * 0.5f);
        // On a wet road the friction, and so the work, is less.
        float wet = TyreMarks.Cover(Wheel(3500f, -1f, 0f, 1.3f, Asphalt, waterMm: 1.5f), Tyre, Width, 25f);
        float dry = TyreMarks.Cover(Wheel(3500f, -1f, 0f, 1.3f, Asphalt), Tyre, Width, 25f);
        _output.WriteLine($"locked at 90 km/h: dry {dry:P0}, under 1.5 mm of water {wet:P0}");
        Assert.True(wet < 0.8f * dry, $"a wet road takes less rubber: {wet:P0} against {dry:P0}");
    }

    private static readonly VehicleWheels.Fit[] OneWheel = { new(0.8f, 0.3f, 1.3f, 0.3f, Width, 0.19f, true) };

    [Fact]
    public void A_sliding_wheel_lays_one_unbroken_strip_the_tyres_width()
    {
        var marks = new TyreMarks();
        var sliding = new[] { Wheel(3500f, -1f, 0f, 1.3f, Asphalt) };
        // North at 10 m/s for a second, a frame each 1/60 s.
        for (int f = 0; f <= 60; f++)
            marks.Lay(1, new Vector3(0f, 0f, f / 6f), Quaternion.Identity, Tyre, OneWheel, sliding, f / 60.0);
        var quads = new List<TyreMarks.Quad>();
        marks.Take(quads);
        float laid = quads.Sum(q => Vector3.Distance(q.StartLeft, q.EndLeft));
        _output.WriteLine($"10 m slid, {laid:F2} m laid as {quads.Count} quads");
        Assert.InRange(laid, 10f - 2f * TyreMarks.StepMetres, 10f);
        for (int i = 0; i < quads.Count; i++)
        {
            var q = quads[i];
            Assert.InRange(Vector3.Distance(q.StartLeft, q.EndLeft), TyreMarks.StepMetres, 2f * TyreMarks.StepMetres);
            Assert.Equal(Width, Vector3.Distance(q.EndLeft, q.EndRight), 4);
            // On the wheel's track, a centimetre over the road.
            Assert.Equal(0.8f, 0.5f * (q.EndLeft.X + q.EndRight.X), 4);
            Assert.Equal(TyreMarks.LiftMetres, q.EndLeft.Y, 5);
            if (i > 0)
            {
                Assert.Equal(quads[i - 1].EndLeft, q.StartLeft);
                Assert.Equal(quads[i - 1].EndRight, q.StartRight);
            }
        }
        // Once it grips again the strip ends: nothing more, and the next slide starts its own.
        var rolling = new[] { Wheel(3500f, 0f, 0f, 0.4f, Asphalt) };
        marks.Lay(1, new Vector3(0f, 0f, 10.5f), Quaternion.Identity, Tyre, OneWheel, rolling, 1.05);
        marks.Lay(1, new Vector3(0f, 0f, 11f), Quaternion.Identity, Tyre, OneWheel, sliding, 1.1);
        marks.Lay(1, new Vector3(0f, 0f, 11.3f), Quaternion.Identity, Tyre, OneWheel, sliding, 1.13);
        quads.Clear();
        marks.Take(quads);
        var only = Assert.Single(quads);
        Assert.Equal(11f + 1.3f, only.StartLeft.Z, 3);
    }

    [Fact]
    public void A_turned_body_lays_its_wheels_where_they_stand()
    {
        var marks = new TyreMarks();
        var sliding = new[] { Wheel(3500f, -1f, 0f, 1.3f, Asphalt) };
        // Facing east: the body's forward is the engine's +x, its right the engine's -z.
        var east = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        marks.Lay(2, new Vector3(5f, 0f, 0f), east, Tyre, OneWheel, sliding, 0.0);
        marks.Lay(2, new Vector3(5.5f, 0f, 0f), east, Tyre, OneWheel, sliding, 0.05);
        var quads = new List<TyreMarks.Quad>();
        marks.Take(quads);
        var q = Assert.Single(quads);
        var end = 0.5f * (q.EndLeft + q.EndRight);
        var expected = new Vector3(5.5f, 0f, 0f) + Vector3.Transform(new Vector3(0.8f, 0f, 1.3f), east);
        Assert.Equal(expected.X, end.X, 4);
        Assert.Equal(expected.Z, end.Z, 4);
    }

    [Fact]
    public void A_jump_starts_a_new_strip_and_a_vehicle_gone_from_view_ends_its_own()
    {
        var marks = new TyreMarks();
        var sliding = new[] { Wheel(3500f, -1f, 0f, 1.3f, Asphalt) };
        marks.Lay(3, Vector3.Zero, Quaternion.Identity, Tyre, OneWheel, sliding, 0.0);
        marks.Lay(3, new Vector3(0f, 0f, 5f), Quaternion.Identity, Tyre, OneWheel, sliding, 0.1);
        marks.Lay(3, new Vector3(0f, 0f, 5.3f), Quaternion.Identity, Tyre, OneWheel, sliding, 0.13);
        marks.Keep(new HashSet<int>());
        marks.Lay(3, new Vector3(0f, 0f, 5.6f), Quaternion.Identity, Tyre, OneWheel, sliding, 0.16);
        var quads = new List<TyreMarks.Quad>();
        marks.Take(quads);
        var q = Assert.Single(quads);
        Assert.Equal(5f + 1.3f, q.StartLeft.Z, 3);
    }

    [Fact]
    public void Marks_wear_with_the_games_days_and_faster_in_rain()
    {
        var marks = new TyreMarks();
        marks.Advance(2.0, 0f);
        Assert.Equal(2.0, marks.Wear, 6);
        marks.Advance(1.0, 4f);
        Assert.Equal(2.0 + TyreMarks.RainWear, marks.Wear, 6);
        var sliding = new[] { Wheel(3500f, -1f, 0f, 1.3f, Asphalt) };
        marks.Lay(4, Vector3.Zero, Quaternion.Identity, Tyre, OneWheel, sliding, 0.0);
        marks.Lay(4, new Vector3(0f, 0f, 0.5f), Quaternion.Identity, Tyre, OneWheel, sliding, 0.05);
        var quads = new List<TyreMarks.Quad>();
        marks.Take(quads);
        Assert.Equal((float)marks.Wear, Assert.Single(quads).LaidAt);
        marks.Clear();
        Assert.Equal(1, marks.Generation);
    }

    /// <summary>A car sliding in the client's snapshots lays its four wheels' strips, and one rolling lays none.</summary>
    [Fact]
    public void The_client_lays_marks_from_the_wires_wheels()
    {
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        for (int f = 0; f <= 30; f++)
        {
            var snap = new WorldSnapshot();
            snap.DynamicEntities.Add(Car(new Vector3(0f, 0f, f / 6f), sliding: true, id: 7));
            snap.DynamicEntities.Add(Car(new Vector3(10f, 0f, f / 6f), sliding: false, id: 8));
            graphics.BodiesOf(snap, -1, Vector3.Zero, f / 60.0);
        }
        var quads = new List<TyreMarks.Quad>();
        graphics.Marks.Take(quads);
        _output.WriteLine($"{quads.Count} quads laid");
        // Five metres each, laid a third of a metre at a time (two frames' travel, past the step).
        Assert.InRange(quads.Count, 4 * 13, 4 * 15);
        Assert.All(quads, q => Assert.InRange(q.EndLeft.X, -2f, 2f));
    }

    private static EntitySnapshot Car(Vector3 at, bool sliding, int id)
    {
        var def = new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(1.95f, 1.3f, 5.1f), IsSolid = false },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = "engine:nascar_v8" },
        };
        var wheels = new WheelState[4];
        for (int i = 0; i < wheels.Length; i++)
            wheels[i] = sliding ? Wheel(3500f, -1f, 0f, 1.3f, Asphalt) : Wheel(3500f, 0f, 0f, 0.3f, Asphalt);
        return new EntitySnapshot
        {
            Id = id, Definition = def, Transform = new Transform { Position = at, Rotation = Quaternion.Identity },
            Wheels = wheels,
        };
    }

    // ── Pictures ────────────────────────────────────────────────────────────────────────────────

    private const int PW = 320, PH = 200;

    private static float Luma(byte[] rgba, int i) => 0.2126f * rgba[i] + 0.7152f * rgba[i + 1] + 0.0722f * rgba[i + 2];

    /// <summary>
    /// A grey road seen from 1.7 m over it, looking north and down, with a strip laid 4 to 12 m ahead in the middle of
    /// the view, worn <paramref name="halfLives"/> half-lives; none at all when <paramref name="marked"/> is false.
    /// </summary>
    private static byte[] Road(bool marked, float halfLives = 0f)
    {
        var marks = new TyreMarks();
        var sliding = new[] { Wheel(3500f, -1f, 0f, 1.3f, Asphalt) };
        var wheel = new[] { new VehicleWheels.Fit(0f, 0.3f, 0f, 0.3f, Width, 0.19f, true) };
        for (int f = 0; f <= 48; f++)
            marks.Lay(1, new Vector3(0f, 0f, 4f + f / 6f), Quaternion.Identity, Tyre, wheel, sliding, f / 60.0);
        var quads = new List<TyreMarks.Quad>();
        marks.Take(quads);
        Vector3 eye = new(0f, 1.7f, 0f);
        byte[]? rgba = Renderer.Picture(PW, PH, scene =>
        {
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(12f, 80), null, eye);
            var (p, n, i) = GShapes.Box(new Vector3(40f, 0.1f, 60f));
            int mesh = scene.Mesh(p, n, i, baseColor: new Vector3(0.1f), roughness: 0.9f, metallic: 0f);
            scene.Place(mesh, new Vector3(0f, -0.05f, 20f), Quaternion.Identity);
            if (marked)
            {
                Assert.True(ClientGraphicsSystem.MakeMarks(scene, out string made), made);
                int next = 0;
                Assert.True(ClientGraphicsSystem.LayMarks(scene, quads, ref next, out string laid), laid);
                scene.MarksWear(halfLives * TyreMarks.HalfLifeDays, TyreMarks.HalfLifeDays);
            }
            scene.Camera(eye, eye + new Vector3(0f, -0.25f, 1f));
        }, out string error);
        Assert.True(rgba != null, error);
        return rgba!;
    }

    /// <summary>How much darker a picture is than another, on the mean over <paramref name="pixels"/>.</summary>
    private static float Darker(byte[] marked, byte[] plain, IReadOnlyList<int> pixels)
        => pixels.Count == 0 ? 0f : pixels.Average(i => Luma(plain, i) - Luma(marked, i));

    /// <summary>A fresh strip darkens the road under it; worn two half-lives it darkens it less.</summary>
    [GraphicsFact]
    public void A_strip_darkens_the_road_and_fades_as_it_wears()
    {
        byte[] plain = Road(marked: false), fresh = Road(marked: true), worn = Road(marked: true, halfLives: 2f);
        GraphicsForTests.Keep("stage5-marks-plain", plain, PW, PH);
        GraphicsForTests.Keep("stage5-marks-fresh", fresh, PW, PH);
        GraphicsForTests.Keep("stage5-marks-worn", worn, PW, PH);
        // The strip is the pixels the fresh one darkened past the picture's own noise.
        var strip = new List<int>();
        for (int i = 0; i < PW * PH * 4; i += 4)
            if (Luma(plain, i) - Luma(fresh, i) > 2f) strip.Add(i);
        float freshly = Darker(fresh, plain, strip), wornly = Darker(worn, plain, strip);
        float outside = 0f;
        for (int y = PH / 2; y < PH; y++)
            for (int x = 0; x < PW / 5; x++)
            {
                int i = 4 * (y * PW + x);
                outside = MathF.Max(outside, MathF.Abs(Luma(plain, i) - Luma(fresh, i)));
            }
        _output.WriteLine($"{strip.Count} pixels of strip, darker by {freshly:F1} levels fresh, {wornly:F1} worn two half-lives;"
                        + $" the road beside it changed by at most {outside:F1}");
        Assert.True(strip.Count > 200, $"the strip covers a band of the road: {strip.Count} pixels");
        Assert.True(freshly > 8f, $"a fresh strip darkens the road: {freshly:F1}");
        Assert.InRange(wornly, 0.1f * freshly, 0.6f * freshly);
        Assert.True(outside <= 2f, $"the road beside the strip is untouched: {outside:F1}");
    }
}
