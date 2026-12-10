using System.Numerics;
using Arch.Core;
using OpenFPS.Acoustics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Server;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A body resting on another solid is no post (Resting, WallTransmission.IsPost): a kerb's shadow closes only
/// from above and the ground mirrors it, so it screens like a body twice its height; a post standing on the
/// ground is still one.
/// </summary>
public class RestingPostTests
{
    private readonly ITestOutputHelper _o;
    public RestingPostTests(ITestOutputHelper o) => _o = o;

    private static Resting.Body Body(float x, float y, float z, float sx, float sy, float sz, string material = "Concrete")
    {
        var size = new Vector3(sx, sy, sz);
        return new Resting.Body(new Vector3(x, y, z), size, Quaternion.Identity, Resting.IsCandidate(material, size));
    }

    private static readonly Resting.Body Road = new(new Vector3(0, -0.1f, 0), new Vector3(40, 0.2f, 40), Quaternion.Identity, false);

    [Fact]
    public void A_kerb_on_a_road_rests_along_its_height_and_is_no_post()
    {
        // 12 cm high, 15 cm wide, 6 m long: a post by size (its two narrower sides are 12 and 15 cm).
        var kerb = Body(0, 0.06f, 0, 0.15f, 0.12f, 6f);
        Assert.True(kerb.Candidate);
        var axes = Resting.Axes(new[] { Road, kerb });
        Assert.Equal(1 << 1, axes[1]);
        Assert.False(WallTransmission.IsPost(kerb.Size, axes[1]));
        // What a footstep or tyre at ground level behind it hears: the band gains through the kerb, before and after.
        var before = WallTransmission.BandGains("Concrete", kerb.Size, default);
        var after = WallTransmission.BandGains("Concrete", kerb.Size, default, axes[1]);
        _o.WriteLine($"kerb band gains before {before}, after {after}");
        Assert.NotEqual(before, after);
    }

    [Fact]
    public void A_kerb_sunk_into_the_road_still_rests()
    {
        var kerb = Body(0, 0.02f, 0, 0.15f, 0.12f, 6f);   // underside 4 cm under the road's top
        Assert.Equal(1 << 1, Resting.Axes(new[] { Road, kerb })[1]);
    }

    [Fact]
    public void A_post_on_the_ground_is_still_a_post()
    {
        var post = Body(3, 0.8f, 3, 0.18f, 1.6f, 0.18f, "Metal");
        var axes = Resting.Axes(new[] { Road, post });
        Assert.NotEqual(0, axes[1] & 2);
        Assert.True(WallTransmission.IsPost(post.Size, axes[1]));
        Assert.Equal(WallTransmission.BandGains("Metal", post.Size, default), WallTransmission.BandGains("Metal", post.Size, default, axes[1]));
    }

    [Fact]
    public void A_rail_let_into_a_taller_post_does_not_rest()
    {
        var post = Body(0, 1f, 0, 0.3f, 2f, 0.3f);
        // 4 cm square, 1 m long, its end let 10 cm into the post's side, at mid height: all inside it
        // across, and nothing of the post's below or above it to rest on.
        var rail = Body(0.6f, 1f, 0, 1f, 0.04f, 0.04f);
        var axes = Resting.Axes(new[] { Road with { Center = new Vector3(0, -5, 0) }, post, rail });
        Assert.Equal(0, axes[2] & (1 << 1));
        Assert.Equal(0, axes[2] & (1 << 2));
    }

    [Fact]
    public void A_kerb_on_terrain_rests_on_the_ground_that_is_no_box()
    {
        var kerb = Body(0, 0.06f, 0, 0.15f, 0.12f, 6f);
        Assert.Equal(1 << 1, Resting.Axes(new[] { kerb }, (x, z) => 0f)[0]);
        Assert.Equal(0, Resting.Axes(new[] { kerb }, (x, z) => -1f)[0]);   // hangs 1 m clear
    }

    [Fact]
    public void Doubling_a_side_never_makes_a_post()
    {
        var rng = new Random(11);
        for (int n = 0; n < 2000; n++)
        {
            var s = new Vector3(0.02f + (float)rng.NextDouble() * 3f, 0.02f + (float)rng.NextDouble() * 3f, 0.02f + (float)rng.NextDouble() * 3f);
            for (int mask = 1; mask < 8; mask++)
                if (!WallTransmission.IsPost(s.X, s.Y, s.Z)) Assert.False(WallTransmission.IsPost(s, mask));
        }
    }

    /// <summary>The city, counted: how many boxes were posts, and how many still are.</summary>
    [Fact]
    public void The_city_loses_its_kerbs_as_posts_and_no_other_post()
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapManager(new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps")), prefabs);
        maps.Initialize();
        Assert.True(maps.TryGetMap("city", out var world, out _, out _, out _));
        var client = new ClientWorldState();
        foreach (var e in EntityDefinitionFactory.StaticEntities(world)) client.RegisterDefinition(EntityDefinitionFactory.From(world, e));
        var boxes = AcousticBoxes.FromWorld(client.GetSnapshot());

        int posts = 0, still = 0, changed = 0, rose = 0;
        var byMaterial = new SortedDictionary<string, int>();
        var changedSizes = new List<string>();
        foreach (var b in boxes)
        {
            var p = AcousticRegistry.GetProperties(string.IsNullOrEmpty(b.Material) ? "Generic" : b.Material);
            bool dense = !p.Porous && p.DensityKgM3 > 0f;
            bool was = dense && b.Form == null && WallTransmission.IsPost(b.Size.X, b.Size.Y, b.Size.Z);
            bool now = dense && b.Form == null && WallTransmission.IsPost(b.Size, b.Rests);
            if (was) posts++;
            if (now) still++;
            if (was && !now)
            {
                changed++;
                byMaterial[b.Material] = byMaterial.GetValueOrDefault(b.Material) + 1;
                changedSizes.Add($"{b.Material} {b.Size.X:F2}x{b.Size.Y:F2}x{b.Size.Z:F2} at ({b.Center.X:F0},{b.Center.Z:F0},{b.Center.Y:F2}) rests {b.Rests}");
            }
            if (!was && now) rose++;
        }
        _o.WriteLine($"boxes {boxes.Count}, posts by size {posts}, posts still {still}, post to not-post {changed}, not-post to post {rose}");
        foreach (var kv in byMaterial) _o.WriteLine($"  {kv.Key}: {kv.Value}");
        foreach (var s in changedSizes.Take(40)) _o.WriteLine("  " + s);
        // The count is also written where the OPENFPS_RESTING_REPORT variable says, for the commit message.
        if (System.Environment.GetEnvironmentVariable("OPENFPS_RESTING_REPORT") is { Length: > 0 } report)
            File.WriteAllText(report, $"boxes {boxes.Count}, posts by size {posts}, posts still {still}, post to not-post {changed}, not-post to post {rose}\n"
                + string.Join("\n", byMaterial.Select(kv => $"{kv.Key}: {kv.Value}")) + "\n" + string.Join("\n", changedSizes) + "\n");
        Assert.Equal(0, rose);
    }
}
