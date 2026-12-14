using OpenFPS.Materials;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>Every material has a light card (docs/GRAPHICS.md section 5), as every model kind has a table row.</summary>
public class LightCardTests
{
    /// <summary>The estimates still waiting for a measured colour: lower it as they are measured. Raised from 31 on 2026-12-14 for Cotton, Denim and Wool, which wait for a measured cloth reflectance.</summary>
    private const int EstimatesAllowed = 34;

    [Fact]
    public void Every_material_has_a_light_card_and_every_card_a_material()
    {
        var known = AcousticRegistry.KnownMaterials();
        var uncarded = known.Where(m => !LightCards.Has(m)).ToList();
        Assert.True(uncarded.Count == 0, "no light card: " + string.Join(", ", uncarded));
        var unknown = LightCards.Names.Where(n => !AcousticRegistry.IsKnown(n)).ToList();
        Assert.True(unknown.Count == 0, "a light card for no material: " + string.Join(", ", unknown));
    }

    [Fact]
    public void Cards_are_physical()
    {
        foreach (string name in LightCards.Names)
        {
            var c = LightCards.Of(name);
            Assert.True(c.Color.X is >= 0f and <= 1f && c.Color.Y is >= 0f and <= 1f && c.Color.Z is >= 0f and <= 1f, name);
            Assert.InRange(c.Roughness, 0f, 1f);
            Assert.True(c.Metallic is 0f or 1f, $"{name}: a surface is a metal or it is not");
            Assert.InRange(c.Transmission, 0f, 1f);
            Assert.InRange(c.Ior, 1f, 2.5f);
            Assert.False(string.IsNullOrWhiteSpace(c.Source), name);
            // A dielectric darker than charcoal (0.02) or brighter than fresh snow is a mistake, not a material.
            if (c.Metallic == 0f && c.Transmission == 0f && !c.Invisible)
                Assert.InRange((c.Color.X + c.Color.Y + c.Color.Z) / 3f, 0.02f, 0.9f);
        }
    }

    [Fact]
    public void Estimates_only_go_down()
    {
        int estimates = LightCards.Names.Count(n => !LightCards.Of(n).Measured);
        Assert.True(estimates <= EstimatesAllowed, $"{estimates} estimated light cards; a new material needs a measured colour");
        Assert.True(estimates >= EstimatesAllowed, $"{estimates} estimates now: lower EstimatesAllowed to match");
    }

    [Theory]
    [InlineData("Cotton")] [InlineData("Denim")] [InlineData("Wool")]
    public void Cloth_rows_have_cards_and_sound_as_Fabric(string name)
    {
        Assert.True(AcousticRegistry.IsKnown(name));
        Assert.Equal("Fabric", AcousticRegistry.Canonical(name));
        Assert.Equal(AcousticRegistry.GetProperties("Fabric"), AcousticRegistry.GetProperties(name));
        Assert.True(LightCards.Has(name));
        Assert.NotEqual(LightCards.Of("Generic"), LightCards.Of(name));
    }

    [Fact]
    public void Aliases_and_unknown_names_read_as_they_sound()
    {
        Assert.Equal(LightCards.Of("Metal"), LightCards.Of("Steel"));
        Assert.Equal(LightCards.Of("Tile"), LightCards.Of("porcelain"));
        Assert.Equal(LightCards.Of("Generic"), LightCards.Of("Unobtainium"));
        Assert.True(LightCards.Of("None").Invisible);
    }
}
