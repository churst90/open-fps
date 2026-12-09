using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Sound.Core;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// Lasting contacts (docs/PHYSICS_BOUNDARY.md 18.2 step 8, 18.14): the voice plays the pressure it is given, sliding
/// grows with speed and roughness, a soft pair loses its top, a carpet radiates through what it lies on, a mode rings
/// on after the rubbing stops, nothing rolls at rest, and a rolled thing pulls no harder than its weight.
/// </summary>
public class ContactNoiseTests
{
    private static readonly ItemShape Block = new(ItemShapeKind.Block, new Vector3(0.2f, 0.2f, 0.2f));
    private static readonly ItemShape Bar = new(ItemShapeKind.Bar, new Vector3(1f, 0.025f, 0.025f));
    private static readonly ItemShape Drum = new(ItemShapeKind.Shell, new Vector3(0.88f, 0.57f, 0.57f), 0.0012f);

    public ContactNoiseTests() => AcousticRegistry.Initialize();

    private static MaterialProperties P(string name) => AcousticRegistry.GetProperties(name);

    private static ContactNoise.Pair Pair(string item, float mass, ItemShape shape, string floor, string? beneath = "Concrete")
        => ContactNoise.Prepare(P(item), mass, shape, P(floor), 0.2f, beneath is null ? null : P(beneath), seed: 3);

    private static double Rms(ReadOnlySpan<float> x)
    {
        double sum = 0;
        foreach (float v in x) sum += (double)v * v;
        return Math.Sqrt(sum / x.Length);
    }

    private static float[] Play(ContactNoiseVoice voice, ContactNoise.Spectrum spectrum, int ticks)
    {
        const int perTick = 1600;
        var pcm = new float[ticks * perTick];
        for (int t = 0; t < ticks; t++)
        {
            voice.Set(spectrum);
            voice.Render(pcm.AsSpan(t * perTick, perTick));
        }
        return pcm;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    public void TheVoicePlaysABandAtThePressureItWasSet(int band)
    {
        var pair = Pair("Wood", 2f, Block, "Wood");
        var voice = new ContactNoiseVoice(pair, seed: 5);
        var spectrum = new ContactNoise.Spectrum(pair.Modes.Length);
        spectrum.BandPascals[band] = 0.5f;
        var pcm = Play(voice, spectrum, 90);
        double db = 20 * Math.Log10(Rms(pcm.AsSpan(pcm.Length / 2)) / 0.5);
        Assert.InRange(db, -1.5, 1.5);
    }

    [Fact]
    public void TheVoicePlaysAModeAtThePressureItWasSet()
    {
        // A mode wide enough to settle in the time: a steel mode a fifth of a hertz wide takes seconds to fill.
        var pair = Pair("Plastic", 1f, Block, "Wood");
        Assert.NotEmpty(pair.Modes);
        int widest = 0;
        for (int i = 1; i < pair.Modes.Length; i++)
            if (pair.Modes[i].Loss * pair.Modes[i].Hz > pair.Modes[widest].Loss * pair.Modes[widest].Hz) widest = i;
        Assert.True(pair.Modes[widest].Loss * pair.Modes[widest].Hz > 20f);
        var voice = new ContactNoiseVoice(pair, seed: 5);
        var spectrum = new ContactNoise.Spectrum(pair.Modes.Length);
        spectrum.ModePascals[widest] = 0.2f;
        var pcm = Play(voice, spectrum, 150);
        double db = 20 * Math.Log10(Rms(pcm.AsSpan(pcm.Length / 2)) / 0.2);
        Assert.InRange(db, -1.5, 1.5);
    }

    [Fact]
    public void SlidingGrowsWithSpeedAndWithRoughness()
    {
        var onWood = Pair("Metal", 4.9f, Bar, "Wood");
        var onSteel = Pair("Metal", 4.9f, Bar, "Metal");
        Assert.True(onWood.RaMicrons > onSteel.RaMicrons);
        float slow = ContactNoise.SlidingWatts(onWood, 48f, 0.03f, 0.5f);
        float fast = ContactNoise.SlidingWatts(onWood, 48f, 0.1f, 0.5f);
        Assert.True(fast > 2f * slow, $"slow {slow:E2} W, fast {fast:E2} W");
        Assert.True(ContactNoise.SlidingWatts(onWood, 48f, 0.1f, 0.5f) > ContactNoise.SlidingWatts(onSteel, 48f, 0.1f, 0.5f));
        Assert.True(ContactNoise.SlidingWatts(onWood, 96f, 0.1f, 0.5f) > fast);
    }

    [Fact]
    public void SlidingNeverPutsInMoreThanItsShareOfTheFrictionPower()
    {
        var pair = Pair("Metal", 4.9f, Bar, "Concrete");
        foreach (float speed in new[] { 0.05f, 0.5f, 5f, 50f })
        {
            float watts = ContactNoise.SlidingWatts(pair, 48f, speed, 0.6f);
            Assert.True(watts <= ContactNoise.MaxShare * 0.6f * 48f * speed * 1.0001f, $"{speed} m/s: {watts} W");
        }
        Assert.Equal(0f, ContactNoise.SlidingWatts(pair, 48f, 0f, 0.6f));
        Assert.Equal(0f, ContactNoise.SlidingWatts(pair, 0f, 0.5f, 0.6f));
    }

    [Fact]
    public void ASofterPairsShocksLastLongerAndLoseTheTop()
    {
        var steel = Pair("StainlessSteel", 4.9f, Bar, "StainlessSteel");
        var wood = Pair("Wood", 2f, Block, "Wood");
        var carpet = Pair("Wood", 2f, Block, "Carpet");
        Assert.Equal(ContactNoise.ShockSeconds, steel.ShockSeconds, 6);
        Assert.True(wood.ShockSeconds > steel.ShockSeconds);
        Assert.True(carpet.ShockSeconds > wood.ShockSeconds);

        var onWood = new ContactNoise.Spectrum(wood.Modes.Length);
        var onCarpet = new ContactNoise.Spectrum(carpet.Modes.Length);
        ContactNoise.Hear(wood, 20f, 0.5f, 0f, 0.4f, 0f, 0f, onWood);
        ContactNoise.Hear(carpet, 20f, 0.5f, 0f, 0.4f, 0f, 0f, onCarpet);
        int top = ContactNoise.Bands - 2;
        Assert.True(onCarpet.BandPascals[top] < 0.1f * onWood.BandPascals[top],
                    $"2 kHz on carpet {onCarpet.BandPascals[top]:E2} Pa, on wood {onWood.BandPascals[top]:E2} Pa");
        Assert.True(onCarpet.LevelDb < onWood.LevelDb);
    }

    [Fact]
    public void ACarpetRadiatesThroughWhatItLiesOn()
    {
        Assert.True(P("Carpet").Porous);
        var laid = Pair("Wood", 2f, Block, "Carpet", beneath: "Concrete");
        var alone = Pair("Wood", 2f, Block, "Carpet", beneath: null);
        var slab = Pair("Wood", 2f, Block, "Concrete");
        Assert.Equal(slab.FloorMobility, laid.FloorMobility, 9);
        Assert.All(alone.FloorRadiation, r => Assert.Equal(0f, r));
        Assert.Contains(laid.FloorRadiation, r => r > 0f);
        // A hard floor is its own plate whatever is said to be under it.
        var wood = Pair("Wood", 2f, Block, "Wood", beneath: "Concrete");
        var woodAlone = Pair("Wood", 2f, Block, "Wood", beneath: null);
        Assert.Equal(woodAlone.FloorMobility, wood.FloorMobility, 9);
    }

    [Fact]
    public void AModeRingsOnAfterTheRubbingStops()
    {
        // Steel on steel, which holds a mode least: held at the sliding contact's width, the modes would be four
        // thousand times down a tick later.
        var pair = Pair("Metal", 4.9f, Bar, "Metal");
        var voice = new ContactNoiseVoice(pair, seed: 9);
        var spectrum = new ContactNoise.Spectrum(pair.Modes.Length);
        ContactNoise.Hear(pair, 48f, 0.5f, 0f, 0.4f, 0f, 0f, spectrum);
        Assert.Contains(spectrum.ModePascals, p => p > 0f);
        var driven = Play(voice, spectrum, 30);
        spectrum.Clear();
        var after = Play(voice, spectrum, 1);
        double before = Rms(driven.AsSpan(driven.Length - 1600));
        double ringing = Rms(after.AsSpan(after.Length - 400));
        Assert.True(voice.Sounding);
        Assert.True(ringing > 0.1 * before, $"driven {before:E2}, a tick later {ringing:E2}");
    }

    [Fact]
    public void NothingIsHeardAtRest()
    {
        var pair = Pair("Metal", 19f, Drum, "Concrete");
        var spectrum = new ContactNoise.Spectrum(pair.Modes.Length);
        ContactNoise.Hear(pair, 186f, 0f, 0f, 0.6f, 0.285f, 0.31f, spectrum);
        Assert.Equal(0f, spectrum.LevelDb);
        var voice = new ContactNoiseVoice(pair, seed: 1);
        voice.Set(spectrum);
        Assert.False(voice.Sounding);
    }

    [Fact]
    public void ARolledThingPullsNoHarderThanItsWeight()
    {
        var pair = Pair("Metal", 19f, Drum, "Concrete");
        var rough = pair with { RqMetres = 1e-3f };
        var rougher = pair with { RqMetres = 1e-2f };
        var a = new ContactNoise.Spectrum(pair.Modes.Length);
        var b = new ContactNoise.Spectrum(pair.Modes.Length);
        ContactNoise.Hear(rough, 186f, 0f, 1f, 0.6f, 0.285f, 0.31f, a);
        ContactNoise.Hear(rougher, 186f, 0f, 1f, 0.6f, 0.285f, 0.31f, b);
        // Past the weight the roughness is not followed: ten times rougher is not louder, only shaped differently.
        Assert.InRange(b.LevelDb - a.LevelDb, -6f, 1f);

        var gentle = pair with { RqMetres = 1e-6f };
        var c = new ContactNoise.Spectrum(pair.Modes.Length);
        ContactNoise.Hear(gentle, 186f, 0f, 1f, 0.6f, 0.285f, 0.31f, c);
        Assert.True(c.LevelDb < a.LevelDb - 20f, $"1 µm {c.LevelDb:F1} dB, 1 mm {a.LevelDb:F1} dB");
    }

    [Fact]
    public void EveryPressureIsFinite()
    {
        foreach (var floor in new[] { "Wood", "Concrete", "Carpet", "Metal" })
        foreach (var (item, mass, shape) in new[] { ("Wood", 2f, Block), ("Metal", 4.9f, Bar), ("Metal", 19f, Drum) })
        {
            var pair = Pair(item, mass, shape, floor);
            var spectrum = new ContactNoise.Spectrum(pair.Modes.Length);
            ContactNoise.Hear(pair, mass * Earth.StandardGravity, 0.3f, 0.7f, 0.5f, 0.05f, 0.2f, spectrum);
            Assert.All(spectrum.ModePascals, p => Assert.True(float.IsFinite(p) && p >= 0f));
            Assert.All(spectrum.BandPascals, p => Assert.True(float.IsFinite(p) && p >= 0f));
        }
    }

    // ── Resting on points (docs/PHYSICS_BOUNDARY.md 18.24) ───────────────────────────────────────────

    /// <summary>The loss each mode carried before the resting law: the material's, the whole joint's and the air's.</summary>
    private static float[] WholeJointLosses(string item, float mass, ItemShape shape, string floor)
        => ItemModes.Free(P(item), shape, mass, P(floor), 0f, mass, 3).Select(m => m.Loss).ToArray();

    /// <summary>A steel bar lying on concrete rests on three points, so its kilohertz modes keep more of their ring than
    /// the whole joint left them, and its lowest mode, which the points pin, loses nearly what it did.</summary>
    [Fact]
    public void ASteelBarsKilohertzRingLastsLongerOnPointsThanInAWholeJoint()
    {
        var pair = Pair("Metal", 4.9f, Bar, "Concrete");
        var whole = WholeJointLosses("Metal", 4.9f, Bar, "Concrete");
        Assert.Equal(whole.Length, pair.Modes.Length);
        var bright = Enumerable.Range(0, whole.Length).Where(i => pair.Modes[i].Hz > 1000f).ToList();
        Assert.NotEmpty(bright);
        foreach (int i in bright)
            Assert.True(pair.Modes[i].Loss < 0.5f * whole[i],
                        $"{pair.Modes[i].Hz:F0} Hz loss {pair.Modes[i].Loss:G3} against whole joint {whole[i]:G3}");
    }

    /// <summary>A pile takes the thing along its face, so carpet keeps the whole-joint law, mode for mode.</summary>
    [Fact]
    public void ACarpetTakesAThingAlongItsFaceAsBefore()
    {
        var pair = Pair("Metal", 4.9f, Bar, "Carpet");
        var whole = WholeJointLosses("Metal", 4.9f, Bar, "Carpet");
        Assert.Equal(whole.Length, pair.Modes.Length);
        for (int i = 0; i < whole.Length; i++) Assert.Equal(whole[i], pair.Modes[i].Loss, 5);
    }

    /// <summary>The weight is the map's: a thing lighter on its points pins its modes less, so on the moon a bar rings
    /// at least as long as on Earth.</summary>
    [Fact]
    public void ALighterThingRestsLessHeavilyOnItsPoints()
    {
        var earth = ContactNoise.Prepare(P("Metal"), 4.9f, Bar, P("Concrete"), 0.2f, P("Concrete"), seed: 3);
        var moon = ContactNoise.Prepare(P("Metal"), 4.9f, Bar, P("Concrete"), 0.2f, P("Concrete"), seed: 3, gravity: 1.62f);
        Assert.Equal(earth.Modes.Length, moon.Modes.Length);
        for (int i = 0; i < earth.Modes.Length; i++) Assert.True(moon.Modes[i].Loss <= earth.Modes[i].Loss + 1e-7f);
        Assert.Contains(Enumerable.Range(0, earth.Modes.Length), i => moon.Modes[i].Loss < earth.Modes[i].Loss);
    }
}
