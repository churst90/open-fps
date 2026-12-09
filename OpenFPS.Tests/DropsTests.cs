using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Sound;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A thing landing on a floor as built (docs/PHYSICS_BOUNDARY.md 18.22): which layer is the floor, the key the
/// client renders from, and what the contact solved in time makes heard: the floor's knock on a light floor, the
/// thing's ring on a massive one, a hollow thing giving way through its wall.
/// </summary>
public class DropsTests
{
    private const int Rate = 48000;
    private readonly ITestOutputHelper _out;

    public DropsTests(ITestOutputHelper output) { _out = output; AcousticRegistry.Initialize(); }

    private static readonly FloorLayer[] Deck = { new("Wood", new Vector3(4.2f, 0.2635f, 4.2f), -Vector3.UnitY, 0.2635f, 0.016f, 0.4f) };
    private static readonly FloorLayer Ground = new("Dirt", Vector3.Zero, -Vector3.UnitY, 1f, Ground: true);
    private static readonly FloorLayer Slab = new("Concrete", new Vector3(6f, 0.12f, 6f), -Vector3.UnitY, 0.12f);
    private static readonly FloorLayer Carpet = new("Carpet", new Vector3(6f, 0.01f, 6f), -Vector3.UnitY, 0.01f);

    private static readonly ItemShape SteelBar = new(ItemShapeKind.Bar, new Vector3(1f, 0.025f, 0.025f));
    private static readonly ItemShape CardboardBox = new(ItemShapeKind.Box, new Vector3(0.4f, 0.3f, 0.3f), 0.004f);

    private static Drop DropOn(IReadOnlyList<FloorLayer> layers, string material, ItemShape shape, float kg)
    {
        Assert.True(Drops.TryFloor(layers, out var floor, out var face, out var faceM, out var under, out bool onGround));
        return new Drop(floor, face, faceM, under, onGround, material, shape, kg, 4.4f, Earth.StandardGravity, 1);
    }

    // ── Which layer is the floor ───────────────────────────────────────────────────────────────

    [Fact]
    public void A_deck_is_its_leaf_on_joists()
    {
        Assert.True(Drops.TryFloor(Deck, out var floor, out var face, out var faceM, out var under, out bool onGround));
        Assert.Equal(StruckSupport.Built, floor.Support);
        Assert.Equal("Wood", face);
        Assert.Null(under);
        Assert.False(onGround);
        Assert.Equal(floor.Thickness, faceM);
    }

    [Fact]
    public void A_slab_on_the_ground_is_carried_by_it()
    {
        Assert.True(Drops.TryFloor(new[] { Slab, Ground }, out var floor, out var face, out _, out _, out bool onGround));
        Assert.Equal("Concrete", floor.Material);
        Assert.Equal("Concrete", face);
        Assert.True(onGround);
        Assert.True(Drops.TryFloor(new[] { Slab }, out _, out _, out _, out _, out bool suspended));
        Assert.False(suspended);
    }

    [Fact]
    public void Carpet_is_a_pad_over_the_slab()
    {
        Assert.True(Drops.TryFloor(new[] { Carpet, Slab, Ground }, out var floor, out var face, out var faceM, out var under, out _));
        Assert.Equal("Concrete", floor.Material);
        Assert.Equal("Carpet", face);
        Assert.Equal("Concrete", under);
        Assert.Equal(0.01f, faceM, 4);
    }

    [Fact]
    public void The_ground_and_soft_heaps_keep_the_drop_law()
    {
        Assert.False(Drops.TryFloor(Array.Empty<FloorLayer>(), out _, out _, out _, out _, out _));
        Assert.False(Drops.TryFloor(new[] { Ground }, out _, out _, out _, out _, out _));
        Assert.False(Drops.TryFloor(new[] { Carpet, Ground }, out _, out _, out _, out _, out _));
    }

    [Fact]
    public void The_key_carries_the_whole_drop()
    {
        var d = DropOn(new[] { Carpet, Slab, Ground }, "Cardboard", CardboardBox, 0.8f) with { Gravity = 1.62f, Seed = 3 };
        string key = Drops.Key(d);
        Assert.True(Drops.TryParseKey(key, out var back));
        Assert.Equal(key, Drops.Key(back));
        Assert.Equal(1.62f, back.Gravity, 3);
        Assert.Equal("Concrete", back.UnderMaterial);
        Assert.Equal(ItemShapeKind.Box, back.Item.Kind);
        // A key is the server's word: a still thing or a missing field is no drop.
        var fields = key.Split('|');
        fields[23] = "0";
        Assert.False(Drops.TryParseKey(string.Join("|", fields), out _));
        Assert.False(Drops.TryParseKey(key[..key.LastIndexOf('|')], out _));
        Assert.False(Drops.TryParseKey("drop:nonsense", out _));
    }

    // ── What is heard ───────────────────────────────────────────────────────────────────────────

    /// <summary>The floor's part over the thing's ring, dB of peak (all of it less the ring, against the ring).</summary>
    private static double FloorOverRing(in Drop d)
    {
        var all = Drops.RenderPascals(d, Rate, out _);
        var ring = Drops.RenderPascals(d, Rate, out _, heard: 64);
        double floor = 0, r = 0;
        for (int i = 0; i < all.Length; i++)
        {
            double ri = i < ring.Length ? ring[i] : 0;
            floor = Math.Max(floor, Math.Abs(all[i] - ri));
            r = Math.Max(r, Math.Abs(ri));
        }
        return 20 * Math.Log10(Math.Max(1e-12, floor) / Math.Max(1e-12, r));
    }

    [Fact]
    public void A_bar_on_a_deck_is_the_decks_knock_and_on_a_slab_it_rings()
    {
        double deck = FloorOverRing(DropOn(Deck, "Metal", SteelBar, 4.9f));
        double slab = FloorOverRing(DropOn(new[] { Slab, Ground }, "Metal", SteelBar, 4.9f));
        _out.WriteLine($"floor over ring: deck {deck:F1} dB, slab on the ground {slab:F1} dB");
        Assert.True(deck > 20, $"the deck's knock should rule the bar's ring, {deck:F1} dB");
        Assert.True(deck - slab > 20, $"the slab should leave the bar ringing: deck {deck:F1}, slab {slab:F1} dB");
    }

    [Fact]
    public void A_hollow_thing_gives_way_through_its_wall()
    {
        var slab = new[] { Slab, Ground };
        Drops.RenderPascals(DropOn(slab, "Cardboard", CardboardBox, 0.8f), Rate, out float box, heard: 4);
        Drops.RenderPascals(DropOn(slab, "Wood", new ItemShape(ItemShapeKind.Block, new Vector3(0.2f, 0.2f, 0.2f)), 2f),
                            Rate, out float block, heard: 4);
        double gap = 20 * Math.Log10(block / Math.Max(1e-12f, box));
        _out.WriteLine($"stop on the slab: block over cardboard box {gap:F1} dB");
        Assert.True(gap > 30, $"a cardboard box should stop far softer than a solid block, {gap:F1} dB");
    }

    [Fact]
    public void Every_drop_is_finite()
    {
        foreach (var layers in new[] { Deck, new[] { Slab, Ground }, new[] { Carpet, Slab, Ground } })
        foreach (var (m, s, kg) in new[] { ("Metal", SteelBar, 4.9f), ("Cardboard", CardboardBox, 0.8f),
                                           ("Glass", new ItemShape(ItemShapeKind.Shell, new Vector3(0.08f, 0.28f, 0.08f)), 0.5f) })
        {
            var p = Drops.Render(DropOn(layers, m, s, kg), Rate, out float peakDb);
            Assert.All(p, v => Assert.True(float.IsFinite(v)));
            Assert.InRange(peakDb, 40f, 150f);
        }
    }

    [Fact]
    public void Gravity_sets_the_resting_weight()
    {
        var d = DropOn(new[] { Slab, Ground }, "Metal", SteelBar, 4.9f);
        var earth = Drops.RenderPascals(d, Rate, out _);
        var moon = Drops.RenderPascals(d with { Gravity = 1.62f }, Rate, out _);
        double diff = 0;
        for (int i = 0; i < Math.Min(earth.Length, moon.Length); i++) diff = Math.Max(diff, Math.Abs(earth[i] - moon[i]));
        Assert.True(diff > 0, "the same landing under the moon's gravity should not render the same");
    }

    // ── The wall a hollow thing gives through ──────────────────────────────────────────────────

    [Fact]
    public void A_solid_has_no_wall_and_a_box_has_its_own()
    {
        var wood = AcousticRegistry.GetProperties("Wood");
        var card = AcousticRegistry.GetProperties("Cardboard");
        Assert.Equal(0f, ItemModes.WallOf(wood, new ItemShape(ItemShapeKind.Block, new Vector3(0.2f, 0.2f, 0.2f)), 2f));
        Assert.Equal(0.004f, ItemModes.WallOf(card, CardboardBox, 0.8f), 5);
        // Undeclared, the wall is what the mass spreads over the six faces.
        float spread = ItemModes.WallOf(card, new ItemShape(ItemShapeKind.Box, new Vector3(0.4f, 0.3f, 0.3f)), 0.8f);
        float faces = 2f * (0.4f * 0.3f + 0.4f * 0.3f + 0.3f * 0.3f);
        Assert.Equal(0.8f / (card.DensityKgM3 * faces), spread, 5);
    }
}
