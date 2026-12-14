using System.Numerics;
using OpenFPS.Graphics;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>A person's skin and clothes (docs/GRAPHICS.md, stage 7, step 3): the anchors reproduced, a Census draw, the same person everywhere.</summary>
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

    // Census NC-EST2025-SR11H, July 1, 2025, the exclusive groups in percent: Hispanic, White, Black, Asian, other.
    private static readonly double[] Groups = { 20.52, 56.11, 12.26, 6.65, 4.46 };

    // He et al. 2014 Table II, percent by type I to VI: Latino, White, Black, Asian.
    private static readonly double[][] HeEtAl =
    {
        new[] { 7.9, 10.8, 18.7, 27.8, 22.5, 11.7 }, new[] { 9.5, 21.7, 29.5, 21.4, 12.3, 5.5 },
        new[] { 1.4, 3.0, 6.5, 11.5, 29.1, 48.4 }, new[] { 1.3, 5.9, 13.0, 26.2, 33.5, 19.9 },
    };

    [Fact]
    public void The_draw_follows_the_census_groups_and_the_type_shares_inside_each()
    {
        const int n = 10000;
        // The group is not stored, so read it back the way the draw makes it: from the type shares, a group is the
        // one whose cumulative bound holds the first unit. Counting types over all ids is checked against the mix.
        var types = new int[6];
        for (int id = 0; id < n; id++) types[PeopleLook.TypeOf(id)]++;
        for (int t = 0; t < 6; t++)
        {
            double expected = 0;
            for (int g = 0; g < 4; g++) expected += Groups[g] * HeEtAl[g][t];
            expected += Groups[4] * Enumerable.Range(0, 4).Sum(g => Groups[g] * HeEtAl[g][t]) / Groups.Take(4).Sum();
            expected /= 100 * 100;
            Assert.InRange(types[t] / (double)n, expected - 0.01, expected + 0.01);
        }
    }

    [Fact]
    public void Each_groups_types_follow_the_table_within_one_percent()
    {
        // 1,000,000 ids, not 10,000: a hashed draw has sampling noise, and a group of 660 people (Asian) moves a
        // type's share by about 1 point on its own. At this size the noise is under 0.2 point, so 1 point is a real bound.
        const int n = 1000000;
        var counts = new int[5, 6];
        var size = new int[5];
        for (int id = 0; id < n; id++)
        {
            int g = PeopleLook.GroupOf(id);
            size[g]++;
            counts[g, PeopleLook.TypeOf(id)]++;
        }
        for (int g = 0; g < 5; g++) Assert.InRange(size[g] / (double)n * 100, Groups[g] - 1, Groups[g] + 1);
        for (int g = 0; g < 4; g++)
            for (int t = 0; t < 6; t++)
                Assert.InRange(counts[g, t] / (double)size[g] * 100, HeEtAl[g][t] - 1, HeEtAl[g][t] + 1);
    }

    [Fact]
    public void A_person_sits_inside_the_band_of_their_type_and_the_whole_axis_is_used()
    {
        float min = 1f, max = 0f;
        for (int id = 0; id < 10000; id++)
        {
            float m = PeopleLook.MelaninOf(id);
            int t = PeopleLook.TypeOf(id);
            Assert.InRange(m, Math.Max(t / 5f - 0.1f, 0f) - 1e-5f, Math.Min(t / 5f + 0.1f, 1f) + 1e-5f);
            min = Math.Min(min, m);
            max = Math.Max(max, m);
        }
        Assert.True(min < 0.02f && max > 0.98f);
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
