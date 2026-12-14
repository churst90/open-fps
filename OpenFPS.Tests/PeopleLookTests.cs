using System.Numerics;
using OpenFPS.Graphics;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>A person's skin and clothes (docs/GRAPHICS.md, stage 7, step 3): the anchors reproduced, an even draw, the same person everywhere.</summary>
public class PeopleLookTests
{
    // physicallybased.info, Skin I to VI, linear sRGB.
    private static readonly Vector3[] Published =
    {
        new(0.847f, 0.638f, 0.552f), new(0.799f, 0.485f, 0.347f), new(0.623f, 0.433f, 0.343f),
        new(0.436f, 0.227f, 0.131f), new(0.283f, 0.148f, 0.079f), new(0.090f, 0.050f, 0.020f),
    };

    [Fact]
    public void The_six_anchors_are_reached_exactly_without_a_blood_shift()
    {
        for (int k = 0; k < 6; k++)
        {
            var skin = PeopleLook.SkinAt(k / 5f, 0f).Albedo;
            Assert.True(Vector3.Distance(skin, Published[k]) < 1e-4f, $"Skin {k + 1}: {skin}");
        }
    }

    [Fact]
    public void Between_two_anchors_skin_is_darker_than_the_lighter_and_lighter_than_the_darker()
    {
        for (int k = 0; k < 5; k++)
        {
            var mid = PeopleLook.SkinAt((k + 0.5f) / 5f, 0f).Albedo;
            Assert.True(mid.X < Published[k].X && mid.X > Published[k + 1].X);
            Assert.True(mid.Y < Published[k].Y && mid.Y > Published[k + 1].Y);
            Assert.True(mid.Z < Published[k].Z && mid.Z > Published[k + 1].Z);
        }
    }

    [Fact]
    public void Blood_reddens_by_taking_green_and_blue_and_leaves_red()
    {
        var flat = PeopleLook.SkinAt(0.2f, 0f).Albedo;
        var flushed = PeopleLook.SkinAt(0.2f, 1f).Albedo;
        Assert.Equal(flat.X, flushed.X);
        Assert.True(flushed.Y < flat.Y && flushed.Z < flat.Z);
        Assert.True(flushed.Y > flat.Y * 0.94f, "a few percent, not a blush painted on");
    }

    [Fact]
    public void Light_through_skin_is_red_first_and_dimmer_the_more_melanin()
    {
        var pale = PeopleLook.SkinAt(0f, 0f).Subsurface;
        var dark = PeopleLook.SkinAt(1f, 0f).Subsurface;
        Assert.True(pale.X > pale.Y && pale.Y > pale.Z);
        Assert.True(dark.X < pale.X);
    }

    [Fact]
    public void The_draw_over_the_axis_is_even()
    {
        var bins = new int[6];
        const int n = 60000;
        for (int id = 0; id < n; id++) bins[Math.Min((int)(PeopleLook.MelaninOf(id) * 6f), 5)]++;
        foreach (int b in bins) Assert.InRange(b / (double)n, 1 / 6.0 - 0.01, 1 / 6.0 + 0.01);
    }

    [Fact]
    public void A_person_is_the_same_every_time_and_people_differ()
    {
        Assert.Equal(PeopleLook.Of(1234), PeopleLook.Of(1234));
        Assert.Contains(Enumerable.Range(0, 50), id => PeopleLook.Of(id).Top.Albedo != PeopleLook.Of(0).Top.Albedo);
        Assert.Contains(Enumerable.Range(0, 50), id => PeopleLook.Of(id).Bottoms.Albedo != PeopleLook.Of(0).Bottoms.Albedo);
    }

    [Fact]
    public void A_dressed_person_is_four_meshes_the_top_and_bottoms_apart_and_an_undressed_one_three()
    {
        var made = Crowd.Make(7).Ready;
        Assert.NotNull(made.Dress);
        Assert.Equal(PeopleLook.Of(7), made.Dress);
        Assert.Equal(3, WorldPicture.Alike(made.Parts, null, 0, null).Count);
        var joined = WorldPicture.Alike(made.Parts, null, 0, null, made.Dress);
        Assert.Equal(4, joined.Count);
        Assert.Equal(made.Parts.Sum(p => p.Triangles), joined.Sum(p => p.Triangles));
    }
}
