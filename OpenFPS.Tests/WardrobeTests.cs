using System.Numerics;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>What people wear (docs/GRAPHICS.md, stage 7, step 3, step 3): a pure function of id and weather, a mix that
/// follows Schiavon and Lee's insulation, more cover in rain, and no flicker as the weather sweeps.</summary>
public class WardrobeTests
{
    private const int Many = 10_000;

    private static Wardrobe.Outfit[] Mix(float celsius, float rain)
        => Enumerable.Range(0, Many).Select(id => Wardrobe.Of(id, new Wardrobe.Weather(celsius, rain))).ToArray();

    [Fact]
    public void An_outfit_is_a_pure_function_of_id_person_and_weather()
    {
        var w = new Wardrobe.Weather(12f, 0.7f);
        var first = Enumerable.Range(0, 200).Select(id => Wardrobe.Of(id, w)).ToArray();
        // Another order, another weather in between: the same answers.
        for (int id = 199; id >= 0; id--)
        {
            Wardrobe.Of(id, new Wardrobe.Weather(30f, 0f));
            Assert.Equal(first[id], Wardrobe.Of(id, w));
            Assert.Equal(first[id], Wardrobe.Of(id, Population.Of(id), w));
        }
    }

    [Fact]
    public void A_summer_day_is_about_half_a_clo_and_a_winter_day_adds_a_coat()
    {
        // Schiavon and Lee 2013: medians 0.50 clo in summer and 0.66 in winter.
        var summer = Mix(22f, 0f);
        Assert.InRange(summer.Average(o => o.Clo), 0.42f, 0.58f);
        Assert.InRange(summer.Count(o => !o.LongSleeves) / (float)Many, 0.75f, 0.97f);
        Assert.True(summer.Count(o => o.Top == Wardrobe.TopKind.Coat) < Many / 100);

        var winter = Mix(2f, 0f);
        Assert.True(winter.Count(o => o.LongSleeves) > Many * 0.99);
        Assert.InRange(winter.Count(o => o.Top == Wardrobe.TopKind.Coat) / (float)Many, 0.55f, 0.85f);
        // What is worn without the coat is Schiavon and Lee's winter figure.
        var indoor = winter.Select(o => o.Top == Wardrobe.TopKind.Coat ? o.Clo - 0.60f : o.Clo).Average();
        Assert.InRange(indoor, 0.55f, 0.75f);
        Assert.True(winter.Average(o => o.Clo) > summer.Average(o => o.Clo) + 0.45f);

        var heat = Mix(32f, 0f);
        Assert.True(heat.Count(o => o.BareLegs) > Many * 0.5);
        Assert.True(heat.Average(o => o.Clo) < summer.Average(o => o.Clo));
    }

    [Fact]
    public void Rain_raises_cover()
    {
        foreach (float celsius in new[] { 8f, 16f, 22f, 30f })
        {
            var dry = Mix(celsius, 0f);
            var wet = Mix(celsius, 4f);
            Assert.Equal(0, dry.Count(o => o.RainLayer));
            Assert.True(wet.Count(o => o.RainLayer) > Many * 0.15, $"{celsius} C");
            Assert.True(wet.Average(o => o.Clo) > dry.Average(o => o.Clo), $"{celsius} C");
            Assert.True(wet.Count(o => o.LongSleeves) >= dry.Count(o => o.LongSleeves), $"{celsius} C");
        }
        // Cool rain is dressed for more than warm rain.
        Assert.True(Mix(16f, 4f).Count(o => o.RainLayer) > Mix(30f, 4f).Count(o => o.RainLayer));
    }

    [Fact]
    public void A_person_changes_only_where_the_weather_crosses_their_own_cut_off_and_never_back()
    {
        var ids = Enumerable.Range(0, 3000).ToArray();
        var last = ids.Select(id => Wardrobe.Of(id, new Wardrobe.Weather(35f, 0f))).ToArray();
        var changes = new int[ids.Length];
        for (float t = 34.9f; t > -15f; t -= 0.1f)
            for (int id = 0; id < ids.Length; id++)
            {
                var now = Wardrobe.Of(id, new Wardrobe.Weather(t, 0f));
                // Colder never means less on.
                Assert.True(now.Clo >= last[id].Clo - 1e-4f, $"id {id} at {t}");
                Assert.True(!(last[id].LongSleeves && !now.LongSleeves) && !(!last[id].BareLegs && now.BareLegs), $"id {id} at {t}");
                if (now.Top != last[id].Top || now.Bottoms != last[id].Bottoms) changes[id]++;
                last[id] = now;
            }
        // Top: tee or shirt, shirt, jumper, coat; bottoms: shorts to trousers or jeans: at most five changes in all.
        Assert.True(changes.Max() <= 5, $"{changes.Max()}");
        // More and more rain: the same one-way change, and what was not the top stays.
        for (int id = 0; id < 1000; id++)
        {
            var before = Wardrobe.Of(id, new Wardrobe.Weather(14f, 0f));
            bool worn = false;
            for (float rain = 0f; rain <= 6f; rain += 0.05f)
            {
                var now = Wardrobe.Of(id, new Wardrobe.Weather(14f, rain));
                if (worn) Assert.True(now.RainLayer, $"id {id} at {rain}");
                worn |= now.RainLayer;
                Assert.Equal(before.BottomColour, now.BottomColour);
                Assert.Equal(before.Bottoms, now.Bottoms);
            }
        }
    }

    [Fact]
    public void Colours_are_plain_and_cloth_takes_its_light_card()
    {
        foreach (float celsius in new[] { 0f, 15f, 30f })
            foreach (var o in Mix(celsius, 0f).Concat(Mix(celsius, 3f)).Take(6000))
            {
                foreach (var c in new[] { o.TopColour, o.BottomColour })
                {
                    Assert.InRange(c.X, 0.01f, 0.65f); Assert.InRange(c.Y, 0.01f, 0.65f); Assert.InRange(c.Z, 0.01f, 0.65f);
                }
                Assert.Contains(o.TopMaterial, new[] { "Cotton", "Wool", "Fabric" });
                Assert.Contains(o.BottomMaterial, new[] { "Cotton", "Wool", "Denim" });
                if (o.Bottoms == Wardrobe.BottomKind.Jeans) Assert.Equal("Denim", o.BottomMaterial);
            }
        // Jeans are the denim card's blue unless black.
        var jeans = Mix(15f, 0f).Where(o => o.Bottoms == Wardrobe.BottomKind.Jeans).ToArray();
        Assert.True(jeans.Count(o => o.BottomColour == OpenFPS.Materials.LightCards.Of("Denim").Color) > jeans.Length * 0.7);
    }

    [Fact]
    public void Cloth_is_drawn_by_its_material()
    {
        Assert.Equal(PeopleLook.Of(5), PeopleLook.Of(5, Wardrobe.Weather.Mild));
        var wool = PeopleLook.ClothOf(new Vector3(0.2f), "Wool");
        var cotton = PeopleLook.ClothOf(new Vector3(0.2f));
        var nylon = PeopleLook.ClothOf(new Vector3(0.2f), "Fabric");
        Assert.True(wool.Roughness > cotton.Roughness && cotton.Roughness > nylon.Roughness);
    }

    [Fact]
    public void A_cut_moves_triangles_between_skin_and_cloth_and_leaves_the_geometry_alone()
    {
        var person = Population.Of(11);
        var (_, human) = Human.Fit(person);
        var (shape, _, bi, bw) = Human.DrawnSkinned(human.Standing());
        int Count(MeshAsset m, Human.Surface s) => m.TriangleSurface.Count(x => x == (byte)s);

        Assert.Same(shape, Wardrobe.Recut(shape, bi, bw, new Wardrobe.Cut(false, false)));
        var sleeves = Wardrobe.Recut(shape, bi, bw, new Wardrobe.Cut(true, false));
        Assert.Same(shape.Vertices, sleeves.Vertices);
        Assert.Same(shape.Indices, sleeves.Indices);
        int gained = Count(sleeves, Human.Surface.Top) - Count(shape, Human.Surface.Top);
        Assert.True(gained > 200, $"{gained}");
        Assert.Equal(Count(shape, Human.Surface.Skin) - gained, Count(sleeves, Human.Surface.Skin));
        Assert.True(Count(sleeves, Human.Surface.Skin) > 1000, "the head, neck and hands stay skin");
        Assert.Equal(Count(shape, Human.Surface.Bottoms), Count(sleeves, Human.Surface.Bottoms));

        var legs = Wardrobe.Recut(shape, bi, bw, new Wardrobe.Cut(false, true));
        Assert.True(Count(legs, Human.Surface.Bottoms) < Count(shape, Human.Surface.Bottoms) - 200);
        Assert.True(Count(legs, Human.Surface.Bottoms) > 200, "the thigh stays cloth");
        Assert.Equal(Count(shape, Human.Surface.Shoes), Count(legs, Human.Surface.Shoes));
        Assert.Equal(Count(shape, Human.Surface.Top), Count(legs, Human.Surface.Top));
    }

    [Fact]
    public void A_long_sleeve_leaves_no_ring_of_skin_at_the_old_cut()
    {
        // The elbow border was cut as a line, so its vertices weigh the upper and lower arm alike; judged by each corner's top
        // bone, the triangles along it stayed skin and showed as a pale dotted ring under the wool.
        var (_, human) = Human.Fit(Population.Of(24));
        var (shape, _, bi, bw) = Human.DrawnSkinned(human.Standing());
        var sleeves = Wardrobe.Recut(shape, bi, bw, new Wardrobe.Cut(true, false));
        float Forearm(int v)
        {
            float s = 0f;
            for (int k = 0; k < 4; k++) if (Human.BoneName(bi[v * 4 + k]) is "lowerarm_l" or "lowerarm_r") s += bw[v * 4 + k];
            return s;
        }
        int skinBefore = 0, skinAfter = 0, ring = 0;
        for (int t = 0; t < shape.TriangleCount; t++)
        {
            float mean = (Forearm(shape.Indices[t * 3]) + Forearm(shape.Indices[t * 3 + 1]) + Forearm(shape.Indices[t * 3 + 2])) / 3f;
            if (shape.TriangleSurface[t] == (byte)Human.Surface.Skin && mean >= 0.45f) skinBefore++;
            if (sleeves.TriangleSurface[t] == (byte)Human.Surface.Skin && mean >= 0.45f) skinAfter++;
            if (sleeves.TriangleSurface[t] == (byte)Human.Surface.Top && shape.TriangleSurface[t] == (byte)Human.Surface.Top) continue;
            if (shape.TriangleSurface[t] == (byte)Human.Surface.Skin && sleeves.TriangleSurface[t] == (byte)Human.Surface.Top && mean < 0.7f) ring++;
        }
        Assert.True(skinBefore > 200);
        Assert.Equal(0, skinAfter);
        Assert.True(ring > 0, "the triangles on the cut line are cloth now");
    }

    [Fact]
    public void A_crowd_dresses_again_when_the_weather_crosses_a_cut_off_and_makes_the_body_again_for_a_new_cut()
    {
        int id = Enumerable.Range(0, 200).First(i => Wardrobe.Of(i, new Wardrobe.Weather(32f, 0f)).BareLegs
                                                    && !Wardrobe.Of(i, new Wardrobe.Weather(2f, 0f)).BareLegs);
        var crowd = new Crowd { Runner = work => work(), Weather = new Wardrobe.Weather(32f, 0f) };
        Crowd.Body? Settle()
        {
            Crowd.Body? b = null;
            for (int k = 0; k < 6; k++) { crowd.Round(); b = crowd.Of(id, 4f); }
            return b;
        }
        var summer = Settle()!;
        Assert.Equal(Wardrobe.Of(id, new Wardrobe.Weather(32f, 0f)), summer.Outfit);

        // A wobble of the reading changes no one.
        crowd.Weather = new Wardrobe.Weather(32.3f, 0f);
        Assert.Same(summer, Settle());

        crowd.Weather = new Wardrobe.Weather(2f, 0f);
        var winter = Settle()!;
        Assert.Equal(Wardrobe.Of(id, new Wardrobe.Weather(2f, 0f)), winter.Outfit);
        Assert.NotSame(summer, winter);
        Assert.False(winter.Outfit!.Value.BareLegs);
        Assert.Equal(PeopleLook.Of(id, winter.Outfit.Value), winter.Ready.Dress);
        // A new cut or a fitted garment changes the drawn meshes, while the underlying body shape keeps its count.
        Assert.Equal(summer.Shape.TriangleCount, winter.Shape.TriangleCount);
    }
}
