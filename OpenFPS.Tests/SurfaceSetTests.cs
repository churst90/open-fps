using OpenFPS.Materials;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>Every light card has a texture set or says why not (docs/GRAPHICS.md section 5).</summary>
public class SurfaceSetTests
{
    [Fact]
    public void Every_card_has_a_set_or_a_reason_and_not_both()
    {
        foreach (string name in LightCards.Names)
        {
            bool has = SurfaceSets.TryGet(name, out _);
            string? why = SurfaceSets.WhyNone(name);
            Assert.True(has ^ why != null, $"{name}: a set, or a reason for none, and only one");
        }
        var stray = SurfaceSets.Names.Where(n => !LightCards.Has(n)).ToList();
        Assert.True(stray.Count == 0, "a set for no card: " + string.Join(", ", stray));
    }

    [Fact]
    public void A_clear_or_invisible_card_has_no_set()
    {
        foreach (string name in LightCards.Names)
        {
            var card = LightCards.Of(name);
            if (card.Invisible || card.Transmission > 0f) Assert.False(SurfaceSets.TryGet(name, out _), name);
        }
    }

    [Fact]
    public void An_alias_is_drawn_with_its_material_s_set()
    {
        // Prefabs say "Steel" and "Plasterboard"; the cards and sets are under the table's own names.
        foreach (var (alias, real) in new[] { ("Steel", "Metal"), ("Plasterboard", "Plaster"), ("Soil", "Dirt") })
        {
            Assert.True(SurfaceSets.TryGet(real, out var set), real);
            Assert.True(SurfaceSets.TryGet(alias, out var aliased), alias);
            Assert.Equal(set, aliased);
        }
    }

    [Fact]
    public void Sets_are_public_domain_and_at_a_real_scale()
    {
        foreach (var set in SurfaceSets.Distinct)
        {
            Assert.True(set.Id.StartsWith("polyhaven/", StringComparison.Ordinal)
                        || set.Id.StartsWith("ambientcg/", StringComparison.Ordinal), set.Id);
            // From a weave a quarter of a metre across to a stretch of road three or four.
            Assert.InRange(set.SizeMetres, 0.2f, 4f);
            Assert.False(string.IsNullOrWhiteSpace(set.Note), set.Id);
        }
    }
}
