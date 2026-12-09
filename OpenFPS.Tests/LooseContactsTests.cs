using System.Diagnostics;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A loose thing sliding on a floor (docs/PHYSICS_BOUNDARY.md 18.25): which floors a slide is heard on, the key the
/// client builds it from, the floor's build, and what the solver makes of the game's own things.
/// </summary>
public class LooseContactsTests
{
    private readonly ITestOutputHelper _out;

    public LooseContactsTests(ITestOutputHelper output) { _out = output; AcousticRegistry.Initialize(); }

    private static readonly FloorLayer[] Deck = { new("Wood", new Vector3(4.2f, 0.2635f, 4.2f), -Vector3.UnitY, 0.2635f, 0.016f, 0.4f) };
    private static readonly FloorLayer Dirt = new("Dirt", Vector3.Zero, -Vector3.UnitY, 1f, Ground: true);
    private static readonly FloorLayer Asphalt = new("Asphalt", Vector3.Zero, -Vector3.UnitY, 1f, Ground: true);
    private static readonly FloorLayer Slab = new("Concrete", new Vector3(20f, 0.12f, 20f), -Vector3.UnitY, 0.12f);
    private static readonly FloorLayer Carpet = new("Carpet", new Vector3(6f, 0.01f, 6f), -Vector3.UnitY, 0.01f);

    private static LooseContact On(IReadOnlyList<FloorLayer> layers, string material, ItemShape shape, float kg, float slip,
                                   bool sheltered = true)
    {
        Assert.True(LooseContacts.TryFloor(layers, out var floor, out var face, out var faceM, out var under, out bool onGround));
        return new LooseContact(new Drop(floor, face, faceM, under, onGround, material, shape, kg, slip, Earth.StandardGravity, 1),
                                sheltered);
    }

    // The game's own things (OpenFPS.Server/prefabs): a rifle, an axe, a tin of beans, a water bottle, a basket.
    private static readonly (string Name, string Material, ItemShape Shape, float Kg)[] Things =
    {
        ("rifle", "Wood", new(ItemShapeKind.Bar, new Vector3(0.88f, 0.1f, 0.06f)), 3.3f),
        ("axe", "Metal", new(ItemShapeKind.Bar, new Vector3(0.7f, 0.18f, 0.04f)), 0.9f),
        ("beans", "Metal", new(ItemShapeKind.Shell, new Vector3(0.11f, 0.074f, 0.074f)), 0.42f),
        ("water bottle", "Plastic", new(ItemShapeKind.Shell, new Vector3(0.21f, 0.062f, 0.062f)), 0.52f),
        ("basket", "Plastic", new(ItemShapeKind.Block, new Vector3(0.4f, 0.3f, 0.3f)), 0.8f),
    };

    // ── Which floors ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Paved_ground_is_a_slab_on_the_ground_and_soft_ground_is_not_a_floor()
    {
        Assert.True(LooseContacts.TryFloor(new[] { Asphalt }, out var floor, out var face, out _, out var under, out bool onGround));
        Assert.Equal("Asphalt", face);
        Assert.Equal("Asphalt", floor.Material);
        Assert.Null(under);
        Assert.True(onGround);
        Assert.False(LooseContacts.TryFloor(new[] { Dirt }, out _, out _, out _, out _, out _));
        Assert.False(LooseContacts.TryFloor(Array.Empty<FloorLayer>(), out _, out _, out _, out _, out _));
    }

    [Fact]
    public void A_built_floor_is_the_landings()
    {
        Assert.True(Drops.TryFloor(Deck, out var landing, out _, out _, out _, out _));
        Assert.True(LooseContacts.TryFloor(Deck, out var slide, out _, out _, out _, out _));
        Assert.Equal(landing, slide);
    }

    // ── The build ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void A_deck_on_joists_is_the_labs_timber_floor_at_the_geometrys_sizes()
    {
        var build = LooseContacts.BuildOf(On(Deck, "Wood", Things[0].Shape, 3.3f, 0.5f));
        Assert.Equal(AcousticRegistry.GetProperties("Wood"), build.Deck);
        Assert.Equal(0.016f, build.DeckThickness, 4);
        Assert.Equal(0.4f, build.JoistSpacing, 4);
        Assert.True(build.JoistDepth > 0.2f);
    }

    [Fact]
    public void A_slab_on_the_ground_rings_between_its_joints_and_is_trowelled_under_a_roof()
    {
        var inside = LooseContacts.BuildOf(On(new[] { Slab, Dirt }, "Wood", Things[0].Shape, 3.3f, 0.5f));
        Assert.Equal(FloorUnder.Ground, inside.Under);
        Assert.Equal(0.12f * LooseContacts.JointSpacingPerThickness, inside.Span, 3);
        Assert.Equal(FloorBuild.TrowelledRaMm, inside.RoughnessMm, 5);
        var outside = LooseContacts.BuildOf(On(new[] { Slab, Dirt }, "Wood", Things[0].Shape, 3.3f, 0.5f, sheltered: false));
        Assert.Equal(AcousticRegistry.GetProperties("Concrete").RoughnessMm, outside.RoughnessMm, 5);
        var held = LooseContacts.BuildOf(On(new[] { Slab }, "Wood", Things[0].Shape, 3.3f, 0.5f));
        Assert.Equal(FloorUnder.Air, held.Under);
        Assert.Equal(20f, held.Span, 3);
    }

    [Fact]
    public void Carpet_is_the_labs_pad()
    {
        var build = LooseContacts.BuildOf(On(new[] { Carpet, Slab, Dirt }, "Wood", Things[0].Shape, 3.3f, 0.5f));
        Assert.Equal(AcousticRegistry.GetProperties("Carpet"), build.Deck);
        Assert.Equal(LooseContacts.PadThicknessMetres, build.DeckThickness, 4);
    }

    // ── The key ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void The_key_carries_the_slide_and_its_shelter()
    {
        foreach (bool sheltered in new[] { true, false })
        {
            var c = On(new[] { Slab, Dirt }, "Metal", Things[2].Shape, 0.42f, 1.37f, sheltered);
            string key = LooseContacts.Key(c);
            Assert.StartsWith(LooseContacts.KeyPrefix, key);
            Assert.True(LooseContacts.TryParseKey(key, out var back));
            Assert.Equal(sheltered, back.Sheltered);
            Assert.Equal(Drops.Key(c.On), Drops.Key(back.On));
            Assert.Equal(key, LooseContacts.Key(back));
        }
        Assert.False(LooseContacts.TryParseKey("contact:2|" + Drops.Key(On(Deck, "Wood", Things[0].Shape, 3.3f, 0.5f).On)[5..], out _));
        Assert.False(LooseContacts.TryParseKey("contact:", out _));
        Assert.False(LooseContacts.TryParseKey(Drops.Key(On(Deck, "Wood", Things[0].Shape, 3.3f, 0.5f).On), out _));
        Assert.False(LooseContacts.TryParseKey(null, out _));
    }

    [Fact]
    public void The_lanes_span_the_widest_face()
    {
        var profile = new SurfaceProfile(AcousticRegistry.GetProperties("Concrete"), 1);
        var (across, touch) = LooseContacts.DragLanes(new Vector3(0.06f, 0.88f, 0.1f), profile, out float flat);
        Assert.Equal(0.88f, flat, 4);
        Assert.Equal(across.Length, touch.Length);
        Assert.InRange(across.Length, 1, 8);
        Assert.True(across.Max() <= 0.05f && across.Min() >= -0.05f);
    }

    // ── What the solver makes of the game's things ─────────────────────────────────────────────

    [Fact]
    public void A_slide_has_a_level_once_begun_and_none_before()
    {
        string key = LooseContacts.Key(On(new[] { Slab, Dirt }, "Wood", Things[0].Shape, 3.3f, 0.73f));
        Assert.Null(LooseContacts.LevelOf(key));
        var slide = LooseContacts.Begin(key);
        Assert.NotNull(slide);
        Assert.Equal(slide!.LevelDb, LooseContacts.LevelOf(key));
        Assert.Null(LooseContacts.Begin("contact:nonsense"));
    }

    /// <summary>The game's things slid on each floor the game has: the level the head measures, its crest, and what a
    /// second of it costs a core (the render pool's budget). Printed for the doc.</summary>
    [Fact]
    public void The_games_things_slide_finitely_and_their_cost_is_measured()
    {
        var floors = new (string Name, FloorLayer[] Layers, bool Sheltered)[]
        {
            ("wood deck", Deck, true), ("slab indoors", new[] { Slab, Dirt }, true), ("slab outdoors", new[] { Slab, Dirt }, false),
            ("carpet", new[] { Carpet, Slab, Dirt }, true), ("asphalt", new[] { Asphalt }, false),
        };
        var block = new float[ContactSolver.SampleRate / 2];
        double worst = 0;
        foreach (var (floorName, layers, sheltered) in floors)
            foreach (var (name, material, shape, kg) in Things)
            {
                string key = LooseContacts.Key(On(layers, material, shape, kg, 0.8f, sheltered));
                var clock = Stopwatch.StartNew();
                var slide = LooseContacts.Begin(key)!;
                double begin = clock.Elapsed.TotalSeconds;
                clock.Restart();
                slide.Solver.Render(block);
                double cost = clock.Elapsed.TotalSeconds / 0.5;
                Assert.True(float.IsFinite(slide.LevelDb), $"{name} on {floorName}");
                Assert.All(block, p => Assert.True(float.IsFinite(p)));
                double after = 10 * Math.Log10(Math.Max(1e-30, block.Average(p => (double)p * p)) / 4e-10);
                double peak = Math.Max(slide.Head.Max(MathF.Abs), block.Max(MathF.Abs));
                double over = 20 * Math.Log10(Math.Max(1e-30, peak) / 20e-6) - slide.LevelDb;
                worst = Math.Max(worst, over);
                var (bodyDb, floorDb, wholeDb) = slide.Solver.TakeSources();
                var (open, _, peakN, _, _) = slide.Solver.TakeCounts();
                _out.WriteLine($"{name,-13} on {floorName,-14} {slide.LevelDb,6:F1} dB  crest {slide.CrestDb,5:F1} dB  " +
                               $"after {after,5:F1} dB  over {over,5:F1} dB  begin {begin * 1e3,5:F0} ms  {cost,5:F2} s/s  law {LawDb(key, kg),5:F1} dB  " +
                               $"speed {slide.Solver.Motion.Speed,4:F2}  body {bodyDb,5:F1} floor {floorDb,5:F1} whole {wholeDb,5:F1}  " +
                               $"open {open,4:F2}  peak {peakN,6:F1} N");
            }
        _out.WriteLine($"highest peak over a head's level: {worst:F1} dB");
        Assert.True(worst < LooseContacts.PeakHeadroomDb, $"a peak {worst:F1} dB over its level passes the voice's headroom");
    }

    /// <summary>ContactNoise's law for the same slide (CONTACT_IN_TIME, Decision 3): the level check the solver's
    /// level is read against.</summary>
    private static float LawDb(string key, float kg)
    {
        Assert.True(LooseContacts.TryParseKey(key, out var c));
        var d = c.On;
        var item = AcousticRegistry.GetProperties(d.ItemMaterial);
        var face = AcousticRegistry.GetProperties(d.FaceMaterial);
        MaterialProperties? beneath = d.UnderMaterial is { } under ? AcousticRegistry.GetProperties(under) : d.OnGround ? null : face;
        var pair = ContactNoise.Prepare(item, kg, Drops.ShapeOf(d), face, d.FaceMetres, beneath, d.Seed, d.Gravity);
        float mu = MathF.Sqrt((item.KineticFriction ?? item.StaticFriction ?? 0.5f) * (face.KineticFriction ?? face.StaticFriction ?? 0.5f));
        var spectrum = new ContactNoise.Spectrum(pair.Modes.Length);
        ContactNoise.Hear(pair, kg * d.Gravity, d.Speed, 0f, mu, 0f, 0f, spectrum);
        return spectrum.LevelDb;
    }
}
