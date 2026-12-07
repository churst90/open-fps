using System.Numerics;
using Arch.Core;
using OpenFPS.Audio.Core;
using OpenFPS.Common.Components;
using OpenFPS.Materials;
using OpenFPS.Server.Core;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;

namespace OpenFPS.Tests;

/// <summary>
/// The shopping cart heard from stored takes (docs/CONTACT_IN_TIME.md section 20): the key space holds every cart the maps
/// place on every floor the game can put under one, the cache gives back what it was given and clears only its own
/// stale builds, and a loop made of takes has no seam. No test renders a take (a core's ten to twenty seconds each).
/// </summary>
public class CartTakesTests : IClassFixture<RealPlaceMapTests.Loaded>
{
    private readonly Xunit.Abstractions.ITestOutputHelper _o;
    private readonly RealPlaceMapTests.Loaded _places;

    public CartTakesTests(Xunit.Abstractions.ITestOutputHelper o, RealPlaceMapTests.Loaded places)
    {
        _o = o; _places = places;
        AcousticRegistry.Initialize();
    }

    [Fact]
    public void Every_key_is_one_take_of_one_family_and_reads_back()
    {
        var keys = CartTakes.GameKeys().ToList();
        Assert.Equal(CartTakes.GameBuilds.Sum(b => CartTakes.LoadsOf(b).Count) * CartTakes.GameFloors.Length
                     * CartTakes.Paces.Length * CartTakes.Takes, keys.Count);
        // Only a thing with a basket carries a load; the cart does.
        Assert.Contains("loaded", CartTakes.LoadsOf("cart"));
        Assert.Equal(new[] { "empty" }, CartTakes.LoadsOf("bed"));
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.True(CartTakes.Takes >= 3, "a loop of fewer than three takes repeats itself within a minute");
        var seeds = new HashSet<int>();
        foreach (string key in keys)
        {
            Assert.True(CartTakes.TryParse(key, out var build, out var floor, out var load, out var pace, out int take), key);
            Assert.Equal(key, CartTakes.Key(build, floor, load, pace, take));
            Assert.StartsWith(CartTakes.FamilyKey(build, floor, load, pace), key);
            Assert.True(seeds.Add(CartTakes.SeedOf(build, floor, load, pace, take)), $"{key} has another take's seed");
        }
        Assert.False(CartTakes.TryParse("cart:cart|carpark|empty|walk", out _, out _, out _, out _, out _));
        Assert.False(CartTakes.TryParse("door:x", out _, out _, out _, out _, out _));
    }

    /// <summary>The floor is a rule over the material the ray finds, never a map's: every material the registry names has a
    /// floor the game has takes of, tile is tile, and concrete and what is not stone is the car park's.</summary>
    [Fact]
    public void Every_material_the_registry_names_has_a_floor_the_game_has_takes_of()
    {
        Assert.Equal("tile", CartTakes.FloorFor(AcousticRegistry.Canonical("Tile")));
        Assert.Equal("tile", CartTakes.FloorFor(AcousticRegistry.Canonical("Marble")));
        Assert.Equal("flags", CartTakes.FloorFor(AcousticRegistry.Canonical("Brick")));
        Assert.Equal("carpark", CartTakes.FloorFor(AcousticRegistry.Canonical("Concrete")));
        Assert.Equal("carpark", CartTakes.FloorFor(AcousticRegistry.Canonical("Grass")));
        Assert.Equal("carpark", CartTakes.FloorFor(null));
        Assert.Equal("carpark", CartTakes.FloorFor("Asphalt"));
        Assert.Equal("carpark", CartTakes.FloorFor("NoSuchMaterialAnywhere"));
        var seen = new SortedSet<string>();
        foreach (string name in AcousticRegistry.KnownMaterials())
        {
            string floor = CartTakes.FloorFor(name);
            Assert.Contains(floor, CartTakes.GameFloors);
            seen.Add(floor);
        }
        _o.WriteLine("floors the registry's materials come to: " + string.Join(", ", seen));
    }

    /// <summary>Every pushed thing a map places is one the game has takes of, on the sound id the client reads it by.</summary>
    [Theory]
    [InlineData("magnolia_tx")]
    [InlineData("albany_or")]
    [InlineData("city")]
    public void Every_cart_a_map_places_is_a_build_the_game_has_takes_of(string id)
    {
        var maps = id == "city" ? DoorChoiceTests.Maps : _places.Get(id).Manager;
        Assert.True(maps.TryGetMap(id, out World world, out _, out _, out _));
        int carts = 0;
        world.Query(new QueryDescription().WithAll<PushedComponent, SoundEmitterComponent>(),
            (Entity e, ref PushedComponent pushed, ref SoundEmitterComponent emitter) =>
            {
                carts++;
                Assert.Contains(pushed.Key, CartTakes.GameBuilds);
                Assert.Equal(PushedComponent.SoundPrefix + pushed.Key, emitter.SoundId);
                Assert.True(CartVoices.TryBuild(emitter.SoundId, out string build), emitter.SoundId);
                Assert.Equal(pushed.Key, build);
            });
        _o.WriteLine($"{id}: {carts} carts");
    }

    [Fact]
    public void The_client_reads_the_servers_prefix_and_the_headroom_the_voices_share()
    {
        Assert.Equal(PushedComponent.SoundPrefix, CartTakes.PushedPrefix);
        Assert.Equal(VehicleProfile.PeakHeadroomDb, CartTakes.HeadroomDb);
        Assert.False(CartVoices.TryBuild("pushed:trolley", out _));
        Assert.False(CartVoices.TryBuild("machine:cart", out _));
        Assert.False(CartVoices.TryBuild(null, out _));
    }

    [Fact]
    public void A_kept_take_comes_back_as_it_went_from_the_shipped_folder_first_and_prunes_only_carts()
    {
        string root = Path.Combine(Path.GetTempPath(), "openfps-cartcache-" + Guid.NewGuid().ToString("N"), "rendercache");
        try
        {
            string mine = Path.Combine(root, CartRenderCache.Name);
            string shipped = Path.Combine(root, "shipped", CartRenderCache.Name);
            string staleCart = Path.Combine(root, "cart-000000000000-v0");
            string door = Path.Combine(root, "abcdef012345-v2");
            foreach (string d in new[] { staleCart, door }) { Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "x.pcm"), "x"); }
            var cache = new CartRenderCache(mine, shipped);
            string key = CartTakes.Key("cart", "tile", "empty", "walk", 1);
            Assert.False(cache.TryLoad(key, out _));
            var pcm = new[] { 0f, 0.5f, -1f, 0.25f };
            cache.Store(key, new CartTakes.Take(pcm, 101.5f));
            Assert.True(cache.TryLoad(key, out var back));
            Assert.Equal(101.5f, back.FullScaleDb);
            Assert.Equal(pcm.Length, back.Pcm.Length);
            for (int i = 0; i < pcm.Length; i++) Assert.InRange(back.Pcm[i], pcm[i] - 1e-4f, pcm[i] + 1e-4f);
            Assert.False(cache.TryLoad(CartTakes.Key("cart", "tile", "empty", "walk", 2), out _));
            // A cart cache clears the carts' stale builds and leaves the doors' (their own cache's to clear), and the
            // doors' cache leaves the carts'.
            Assert.False(Directory.Exists(staleCart));
            Assert.True(Directory.Exists(door));
            Assert.True(Directory.Exists(mine));
            var doors = new DoorRenderCache(Path.Combine(root, DoorRenderCache.Name), shippedFolder: null);
            doors.Store(OpenFPS.Sound.KnobDoor.Key(false, KnobDoor.Construction.HollowCore, 1, 0.9f, KnobDoor.Shut.Normal, 1.1f, 2.1f), new[] { 0.5f, 0.25f }, 90f);
            Assert.True(Directory.Exists(mine));
            Assert.False(Directory.Exists(door));
            // The shipped folder is read before the player's.
            var shippedOnly = new CartRenderCache(Path.Combine(root, "nowhere"), mine);
            Assert.True(shippedOnly.TryLoad(key, out _));
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(root)!, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>A loop of takes has no seam: its end runs into its start as any two neighbouring samples do, its length is
    /// what the takes add up to less the crossfades, and it is never over full scale.</summary>
    [Fact]
    public void A_loop_of_takes_has_no_seam_and_no_over_full_scale()
    {
        var takes = new List<CartTakes.Take>();
        for (int t = 0; t < CartTakes.Takes; t++)
        {
            var rng = new Random(100 + t);
            var pcm = new float[(int)(CartTakes.TakeSeconds * CartTakes.Rate)];
            float lp = 0f;
            for (int i = 0; i < pcm.Length; i++)
            {
                lp += 0.05f * ((float)rng.NextDouble() * 2f - 1f - lp);
                pcm[i] = lp * 3f;
            }
            takes.Add(new CartTakes.Take(pcm, 100f + t));
        }
        var loop = CartTakes.Loop(takes);
        int fade = (int)(CartTakes.FadeSeconds * CartTakes.Rate);
        Assert.Equal(takes.Sum(t => t.Pcm.Length - fade), loop.Pcm.Length);
        Assert.True(loop.Pcm.Max(MathF.Abs) <= 1f);
        // A loop brought down to stay under full scale has a higher full-scale level, never a lower one.
        Assert.True(loop.FullScaleDb >= takes.Max(t => t.FullScaleDb) - 1e-3f);
        // The wrap is as smooth as the signal is anywhere else.
        double step = 0; int n = 0;
        for (int i = 1; i < loop.Pcm.Length; i += 7) { step += MathF.Abs(loop.Pcm[i] - loop.Pcm[i - 1]); n++; }
        float typical = (float)(step / n);
        float wrap = MathF.Abs(loop.Pcm[0] - loop.Pcm[^1]);
        _o.WriteLine($"typical step {typical:E2}, wrap step {wrap:E2}");
        Assert.True(wrap < typical * 8f, $"wrap step {wrap}, typical {typical}");
        // And no seam inside it either: the equal-power crossings keep the level (no dip of more than 3 dB).
        double Rms(int from, int len) { double s = 0; for (int i = 0; i < len; i++) s += loop.Pcm[from + i] * (double)loop.Pcm[from + i]; return Math.Sqrt(s / len); }
        double body = Rms(fade * 2, CartTakes.Rate), cross = Rms(takes[0].Pcm.Length - 2 * fade + fade / 2, fade / 2);
        Assert.True(cross > body * 0.5, $"crossfade {cross:E2} against body {body:E2}");
    }
}
