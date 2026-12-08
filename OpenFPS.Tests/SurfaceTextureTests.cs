using OpenFPS.Graphics;
using OpenFPS.Materials;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>The packed texture sets' manifest and the store that fetches them (docs/GRAPHICS.md section 5, stage 4).</summary>
public class SurfaceTextureTests
{
    [Fact]
    public void The_manifest_packs_every_set_and_no_other()
    {
        var named = SurfaceSets.Distinct.Select(s => s.Id).OrderBy(s => s).ToList();
        var packed = SurfaceTextures.Manifest.Keys.OrderBy(s => s).ToList();
        Assert.Equal(named, packed);
    }

    [Fact]
    public void Every_set_has_both_tiers_checked_by_hash()
    {
        foreach (var set in SurfaceTextures.Manifest.Values)
        {
            Assert.True(set.Page.StartsWith("https://", StringComparison.Ordinal), set.Id);
            foreach (var (name, width) in new[] { (SurfaceTextures.Full, 2048), (SurfaceTextures.Light, 1024) })
            {
                Assert.True(set.Tiers.TryGetValue(name, out var tier), $"{set.Id} has no {name}");
                Assert.Equal(width, tier!.Width);
                Assert.InRange(tier.Height, width / 2, width * 2);
                foreach (var map in new[] { tier.Color, tier.Normal })
                {
                    Assert.StartsWith(name + "/", map.File);
                    Assert.EndsWith(".ktx2", map.File);
                    Assert.Matches("^[0-9a-f]{64}$", map.Sha256);
                    Assert.True(map.Bytes > 0, map.File);
                }
                // The shader divides by these, so none may be zero; a scan's mean is never white or black.
                foreach (float c in new[] { tier.MeanColor.X, tier.MeanColor.Y, tier.MeanColor.Z })
                    Assert.InRange(c, 0.002f, 0.98f);
                Assert.InRange(tier.MeanRoughness, 0.02f, 1f);
            }
        }
    }

    [Fact]
    public void Without_a_host_nothing_arrives()
    {
        var store = new SurfaceTextures { Host = null, Folder = null, Runner = Inline };
        Assert.True(store.Want(SurfaceTextures.Manifest.Keys.First()));
        Assert.Empty(store.TakeReady());
        Assert.Single(store.Failures);
        Assert.False(store.Want("polyhaven/no_such_set"));
    }

    [Fact]
    public void A_file_that_is_not_the_one_named_is_refused_and_not_kept()
    {
        string root = Path.Combine(Path.GetTempPath(), "openfps-textures-" + Guid.NewGuid().ToString("N"));
        try
        {
            var set = SurfaceTextures.Manifest.Values.First();
            var tier = set.Tiers[SurfaceTextures.Light];
            string host = Path.Combine(root, "host"), cache = Path.Combine(root, "cache");
            foreach (var map in new[] { tier.Color, tier.Normal })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(host, map.File))!);
                File.WriteAllBytes(Path.Combine(host, map.File), new byte[map.Bytes]);
            }
            var store = new SurfaceTextures { Host = host, Folder = cache, TierName = SurfaceTextures.Light, Runner = Inline };
            store.Want(set.Id);
            Assert.Empty(store.TakeReady());
            Assert.Contains("not the file the manifest names", Assert.Single(store.Failures));
            Assert.False(Directory.Exists(cache) && Directory.EnumerateFiles(cache).Any());
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    // Runs the fetch to its end before returning, so the test sees what it left.
    private static Task Inline(Func<Task> work)
    {
        work().GetAwaiter().GetResult();
        return Task.CompletedTask;
    }
}
