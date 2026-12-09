using System.Numerics;
using Arch.Core;
using MemoryPack;
using OpenFPS.Acoustics;
using OpenFPS.Common.Components;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// Items that declare a shape and resonate as what they are (docs/PHYSICS_BOUNDARY.md 18.12-18.13): the beam's
/// mode ratios, a tube's note above a bar of its own length and mass, steel resonating longer than wood, a free
/// resonance longer than a mounted one, the Hertz contact shorter for steel than for wood, a slender bar's low
/// bending mode far below its kHz modes in radiation, the surface's support loss in the struck material's order,
/// the half-sine blow's spectrum, a thing lying on a few points, the floor's ring under the thing's, a hollow box's
/// walls (18.21), the shape and its modes crossing the wire, and the old `Between` and the old
/// Ring and Knock renders staying byte for byte as they were.
/// </summary>
public class ItemShapeTests
{
    public ItemShapeTests() => AcousticRegistry.Initialize();

    private static MaterialProperties Of(string name) => AcousticRegistry.GetProperties(name);

    private static readonly ItemShape SteelBar = new(ItemShapeKind.Bar, new Vector3(1f, 0.025f, 0.025f));
    private static readonly ItemShape WoodBar = new(ItemShapeKind.Bar, new Vector3(1f, 0.1f, 0.025f));
    private static readonly ItemShape SteelTube = new(ItemShapeKind.Tube, new Vector3(1f, 0.04f, 0.04f));

    /// <summary>The modes of a steel bar dropped on concrete: what a render's predictions and the level tests use.</summary>
    private static List<ItemModes.Mode> SteelBarOnConcrete(float speed = 4.4f, int seed = 1)
    {
        var bar = Of("Metal");
        var floor = Of("Concrete");
        float contact = ItemModes.ContactSeconds(bar, floor, 4.9f, 1e6f, SteelBar.ContactRadiusMetres, speed);
        float reduced = 4.9f * 1e6f / (4.9f + 1e6f);
        return ItemModes.Free(bar, SteelBar, 4.9f, floor, contact, reduced, seed);
    }

    // ── The laws ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>A free-free beam's first four roots give ratios 1, 2.756, 5.404, 8.933 (Rayleigh I section 170);
    /// the section's small irregularity moves them by only a few parts in a thousand.</summary>
    [Fact]
    public void AFreeBeamRingsAtTheFreeFreeRatios()
    {
        var modes = ItemModes.Free(Of("Metal"), SteelBar, 4.9f, seed: 1);
        Assert.True(modes.Count >= 4, $"{modes.Count} modes");
        float[] expected = { 1f, 2.7559f, 5.4039f, 8.9329f };
        for (int i = 0; i < expected.Length; i++)
            Assert.True(MathF.Abs(expected[i] - modes[i].Hz / modes[0].Hz) < expected[i] * 0.02f,
                        $"mode {i}: {modes[i].Hz / modes[0].Hz:F4} against {expected[i]:F4}");
    }

    /// <summary>Steel's loss is 0.0002 against wood's 0.03: the same shape resonates longer on the same floor.</summary>
    [Fact]
    public void SteelResonatesLongerThanWoodOfTheSameShape()
    {
        var steel = ItemModes.Free(Of("Metal"), SteelBar, 4.9f, seed: 1);
        var wood = ItemModes.Free(Of("Wood"), WoodBar, 1.63f, seed: 1);
        Assert.NotEmpty(steel);
        Assert.NotEmpty(wood);
        Assert.True(steel[0].Loss < wood[0].Loss,
            $"steel loss {steel[0].Loss:F4} against wood {wood[0].Loss:F4}");
        Assert.True(steel[^1].Seconds > wood[^1].Seconds * 2f,
            $"steel {steel[^1].Seconds:F3} s at {steel[^1].Hz:F0} Hz against wood {wood[^1].Seconds:F3} s at {wood[^1].Hz:F0} Hz");
    }

    /// <summary>Nothing holds a dropped thing: its resonance is the material's loss alone, not a mounting's.</summary>
    [Fact]
    public void AFreeResonanceIsLongerThanAMountedOne()
    {
        float free = PanelAcoustics.RingSeconds(Of("Metal"), 500f, mountingLoss: 0f);
        float mounted = PanelAcoustics.RingSeconds(Of("Metal"), 500f, PanelAcoustics.MountedLoss);
        Assert.True(free > mounted, $"{free:F3} s free against {mounted:F3} s mounted");
    }

    /// <summary>A tube of the same length and mass has its material farther from the axis than a solid bar, so its
    /// radius of gyration is larger and its bending note higher: I/A is what a tube spends its mass on.</summary>
    [Fact]
    public void ATubeResonatesHigherThanABarOfTheSameLengthAndMass()
    {
        var bar = ItemModes.Free(Of("Metal"), SteelBar, 4.9f, seed: 1);
        var tube = ItemModes.Free(Of("Metal"), SteelTube, 4.9f, seed: 1);
        Assert.NotEmpty(bar);
        Assert.NotEmpty(tube);
        Assert.True(tube[0].Hz > bar[0].Hz, $"tube {tube[0].Hz:F0} Hz against bar {bar[0].Hz:F0} Hz");
    }

    /// <summary>Hertz: 1/E* is the pair's, so steel on concrete is a shorter contact than wood on concrete.</summary>
    [Fact]
    public void SteelOnConcreteIsAShorterContactThanWoodOnConcrete()
    {
        float steel = ItemModes.ContactSeconds(Of("Metal"), Of("Concrete"), 4.9f, 1e6f, 0.0125f, 3.1f);
        float wood = ItemModes.ContactSeconds(Of("Wood"), Of("Concrete"), 1.63f, 1e6f, 0.0125f, 3.1f);
        Assert.True(steel < wood, $"steel {steel * 1e6:F0} us against wood {wood * 1e6:F0} us");
        Assert.True(ItemModes.ContactHz(steel) > ItemModes.ContactHz(wood));
    }

    /// <summary>The blow is the pair's, not the softer material's: steel on concrete is brighter than wood on
    /// concrete, and the same drop carries its own modes beside the floor's ring.</summary>
    [Fact]
    public void ADropTakesItsBrightnessFromBothMaterialsAndCarriesItsModes()
    {
        var steel = ImpactAcoustics.Dropped(Of("Metal"), Of("Concrete"), SteelBar, Vector3.Zero, 4.4f, 4.9f, 1e6f,
                                            2f, 2f, 0.2f, struckIsFixed: true);
        var wood = ImpactAcoustics.Dropped(Of("Wood"), Of("Concrete"), WoodBar, Vector3.Zero, 4.4f, 1.63f, 1e6f,
                                           2f, 2f, 0.2f, struckIsFixed: true);
        var steelKnock = steel.First(s => s.Character == SoundCharacter.Knock);
        var woodKnock = wood.First(s => s.Character == SoundCharacter.Knock);
        Assert.True(steelKnock.Hz > woodKnock.Hz, $"steel {steelKnock.Hz:F0} Hz against wood {woodKnock.Hz:F0} Hz");
        Assert.Contains(steel, s => s.Character == SoundCharacter.Ring && s.ModeRatios is { Length: > 0 });
        Assert.Contains(steel, s => s.Character == SoundCharacter.Ring && s.ModeRatios is null);
    }

    /// <summary>A slender bar in bending is a line dipole, nearly silent at 130 Hz and loud at kHz: the low mode
    /// is at least 12 dB below the strongest (Fahy section 4.5; measured near 19 dB).</summary>
    [Fact]
    public void TheBarsLowBendingModeRadiatesFarBelowItsKilohertzModes()
    {
        var modes = SteelBarOnConcrete();
        var low = modes.MinBy(m => m.Hz);
        var strong = modes.MaxBy(m => m.Gain);
        Assert.True(low.Hz < 200f, $"lowest mode {low.Hz:F0} Hz");
        Assert.True(strong.Hz > 1000f, $"strongest mode {strong.Hz:F0} Hz");
        float db = 20f * MathF.Log10(MathF.Max(1e-6f, low.Gain) / MathF.Max(1e-6f, strong.Gain));
        Assert.True(db < -12f, $"{db:F1} dB");
    }

    /// <summary>The surface a thing lands on takes its vibration in the struck material's own order: carpet's
    /// loss is 0.4, concrete's 0.015, metal's 0.0002 (Ungar and Kerwin's modal strain energy share).</summary>
    [Fact]
    public void CarpetTakesMoreThanConcreteThanMetal()
    {
        float carpet = ItemModes.SupportLoss(Of("Metal"), Of("Carpet"), 500f);
        float concrete = ItemModes.SupportLoss(Of("Metal"), Of("Concrete"), 500f);
        float metal = ItemModes.SupportLoss(Of("Metal"), Of("Metal"), 500f);
        Assert.True(carpet > concrete * 10f, $"carpet {carpet:F3} against concrete {concrete:F3}");
        Assert.True(concrete > metal, $"concrete {concrete:F4} against metal {metal:F5}");

        var onCarpet = ItemModes.Free(Of("Metal"), SteelBar, 4.9f, Of("Carpet"), 0.0006f, 4.9f, seed: 1);
        var onConcrete = SteelBarOnConcrete();
        Assert.True(onCarpet[0].Seconds < onConcrete[0].Seconds * 0.2f,
            $"carpet {onCarpet[0].Seconds:F3} s against concrete {onConcrete[0].Seconds:F3} s");
    }

    /// <summary>A half-sine contact's spectrum is one at zero and falls above 1/tau (Harris and Crede ch. 8).</summary>
    [Fact]
    public void TheBlowsSpectrumFallsAboveTheContact()
    {
        const float contact = 0.0006f;
        Assert.Equal(1f, ItemModes.ForceSpectrum(0f, contact));
        Assert.Equal(1f, ItemModes.ForceSpectrum(100f, 0f));
        Assert.True(ItemModes.ForceSpectrum(200f, contact) > ItemModes.ForceSpectrum(5000f, contact));
        Assert.True(ItemModes.ForceSpectrum(5000f, contact) < 0.2f);
    }

    /// <summary>The blow and the resonance take the same impact energy: neither is a fixed -5 dB, and each
    /// mode's own amplitude comes from its radiation and the blow's spectrum at it.</summary>
    [Fact]
    public void TheBlowAndTheResonanceTakeTheImpactsEnergy()
    {
        var sounds = ImpactAcoustics.Dropped(Of("Metal"), Of("Concrete"), SteelBar, Vector3.Zero, 4.4f, 4.9f, 1e6f,
                                             2f, 2f, 0.2f, struckIsFixed: true);
        var knock = sounds.First(s => s.Character == SoundCharacter.Knock);
        var own = sounds.First(s => s.Character == SoundCharacter.Ring && s.ModeRatios is { Length: > 0 });
        float db = PanelAcoustics.ImpactDb(PanelAcoustics.ImpactJoules(4.9f, 1e6f, 4.4f));
        Assert.Equal(db, knock.LevelDb, 0.01f);
        Assert.Equal(db, own.LevelDb, 0.01f);
        Assert.NotEqual(db - 5f, own.LevelDb);

        Assert.NotNull(own.ModeGains);
        Assert.Equal(own.ModeRatios!.Length, own.ModeGains!.Length);
        Assert.All(own.ModeGains, g => Assert.InRange(g, 0f, 1f));
        Assert.Equal(1f, own.ModeGains.Max(), 1e-4f);
        Assert.True(own.ModeGains.Min() < 0.1f, $"quietest mode {own.ModeGains.Min():F3}");

        // Glass radiates a far larger share of its impact than steel: the share is the physics behind the
        // mode levels, and the reason a bottle is heard and a bar on concrete is a clank.
        var bottle = new ItemShape(ItemShapeKind.Shell, new Vector3(0.28f, 0.08f, 0.08f));
        float glassContact = ItemModes.ContactSeconds(Of("Glass"), Of("Concrete"), 0.5f, 1e6f,
                                                      bottle.ContactRadiusMetres, 4.4f);
        var glass = ItemModes.Free(Of("Glass"), bottle, 0.5f, Of("Concrete"), glassContact, 0.5f, seed: 1);
        Assert.True(glass.Sum(m => m.RadiatedShare) > SteelBarOnConcrete().Sum(m => m.RadiatedShare) * 3f,
            $"glass {glass.Sum(m => m.RadiatedShare):F3} against steel {SteelBarOnConcrete().Sum(m => m.RadiatedShare):F3}");
    }

    // ── Lying on the floor (18.21) ─────────────────────────────────────────────────────────────────

    /// <summary>A bar lying on concrete touches it at a few Hertz points, not along its length: the joint's share of a
    /// kHz mode's strain is small, so the mode rings for most of a second where the whole-joint law gave 0.13 s.</summary>
    [Fact]
    public void ABarLyingOnConcreteRingsLongerThanOneHeldAlongItsLength()
    {
        var bar = Of("Metal");
        var floor = Of("Concrete");
        float contact = ItemModes.ContactSeconds(bar, floor, 4.9f, 1e6f, SteelBar.ContactRadiusMetres, 4.4f);
        float reduced = 4.9f * 1e6f / (4.9f + 1e6f);
        var landed = ItemModes.Landed(bar, SteelBar, 4.9f, floor, 0.2f, 4.9f * Earth.StandardGravity, contact, reduced, 1, out _);
        var held = SteelBarOnConcrete();
        var bright = landed.Where(m => m.Hz > 1000f).ToList();
        Assert.NotEmpty(bright);
        Assert.All(bright, m => Assert.True(m.Seconds > 0.5f, $"{m.Hz:F0} Hz rings {m.Seconds:F2} s"));
        Assert.True(bright[0].Seconds > held.First(m => m.Hz > 1000f).Seconds * 3f);

        float resting = ItemModes.RestingLoss(bar, floor, 0.2f, 4.9f * Earth.StandardGravity, SteelBar.ContactRadiusMetres,
                                              1f, 1f, 1000f);
        Assert.True(resting < ItemModes.SupportLoss(bar, floor, 1000f), $"resting {resting:F5}");
    }

    /// <summary>Carpet holds a thing along its whole face, so the pile keeps the whole-joint law and a bar on it
    /// stays short.</summary>
    [Fact]
    public void ABarOnCarpetStaysHeldByThePile()
    {
        var bar = Of("Metal");
        var carpet = Of("Carpet");
        var landed = ItemModes.Landed(bar, SteelBar, 4.9f, carpet, 0.2f, 4.9f * Earth.StandardGravity, 0.0006f, 4.9f, 1, out _);
        var free = ItemModes.Free(bar, SteelBar, 4.9f, carpet, 0.0006f, 4.9f, seed: 1);
        Assert.Equal(free.Count, landed.Count);
        for (int i = 0; i < free.Count; i++) Assert.Equal(free[i].Seconds, landed[i].Seconds);
        Assert.Equal(ItemModes.SupportLoss(bar, carpet, 500f),
                     ItemModes.RestingLoss(bar, carpet, 0.2f, 48f, 0.0125f, 1f, 1f, 500f));
    }

    /// <summary>The floor's ring takes the same blow through the same gain law as the thing's modes: a 2 m slab of
    /// concrete weighs nearly two tonnes and barely moves under a crowbar, so its ring is far under the bar's.</summary>
    [Fact]
    public void TheSlabsRingIsFarUnderTheBarsOwn()
    {
        var sounds = ImpactAcoustics.Dropped(Of("Metal"), Of("Concrete"), SteelBar, Vector3.Zero, 4.4f, 4.9f, 1e6f,
                                             2f, 2f, 0.2f, struckIsFixed: true);
        var own = sounds.First(s => s.Character == SoundCharacter.Ring && s.ModeRatios is { Length: > 0 });
        var slab = sounds.First(s => s.Character == SoundCharacter.Ring && s.ModeRatios is null);
        Assert.True(slab.LevelDb < own.LevelDb - 20f, $"slab {slab.LevelDb - own.LevelDb:F1} dB under the bar");

        // A thinner, lighter floor moves more under the same blow.
        var onBoards = ImpactAcoustics.Dropped(Of("Metal"), Of("Wood"), SteelBar, Vector3.Zero, 4.4f, 4.9f, 1e6f,
                                               2f, 2f, 0.2f, struckIsFixed: true);
        var boards = onBoards.First(s => s.Character == SoundCharacter.Ring && s.ModeRatios is null);
        var bar = onBoards.First(s => s.Character == SoundCharacter.Ring && s.ModeRatios is { Length: > 0 });
        Assert.True(boards.LevelDb - bar.LevelDb > slab.LevelDb - own.LevelDb,
            $"boards {boards.LevelDb - bar.LevelDb:F1} dB against slab {slab.LevelDb - own.LevelDb:F1} dB");
    }

    /// <summary>A plastic box is thin walls round air, not a solid block: its face rings as a simply supported plate
    /// from about 140 Hz (Leissa, the shut-in air's stiffness on the odd modes after Pretlove) with several modes under
    /// 2 kHz, where the same box as a solid block has one mode near 7.7 kHz.</summary>
    [Fact]
    public void AHollowBoxRingsAsItsWalls()
    {
        var size = new Vector3(0.2f, 0.2f, 0.2f);
        var box = ItemModes.Free(Of("Plastic"), new ItemShape(ItemShapeKind.Box, size), 1f, seed: 1);
        var block = ItemModes.Free(Of("Plastic"), new ItemShape(ItemShapeKind.Block, size), 1f, seed: 1);
        Assert.True(box.Count(m => m.Hz < 2000f) >= 4, string.Join(", ", box.Select(m => $"{m.Hz:F0}")));
        float lowest = box.Min(m => m.Hz);
        Assert.InRange(lowest, 120f, 180f);
        Assert.True(block.Min(m => m.Hz) > 4000f, $"block's lowest {block.Min(m => m.Hz):F0} Hz");
    }

    // ── The data ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>A shaped ring's gains cross the wire with its ratios and lengths.</summary>
    [Fact]
    public void ModeGainsRoundTrip()
    {
        var sound = new TransientSound
        {
            Character = SoundCharacter.Ring, Hz = 130f, DecaySeconds = 1f, Noisiness = 0.12f,
            ModeRatios = new[] { 1f, 2.76f, 5.4f }, ModeDecaySeconds = new[] { 1f, 0.4f, 0.2f },
            ModeGains = new[] { 0.01f, 0.7f, 1f },
        };
        var back = MemoryPackSerializer.Deserialize<TransientSound>(MemoryPackSerializer.Serialize(sound));
        Assert.Equal(sound.ModeGains, back.ModeGains);
        Assert.Equal(sound.ModeRatios, back.ModeRatios);
    }

    /// <summary>A declared shape survives the wire exactly, extents and wall included.</summary>
    [Fact]
    public void ShapeDataRoundTrips()
    {
        var original = new ItemComponent
        {
            MassKg = 2.74f,
            Hands = 1,
            WeaponId = "",
            ShapeKind = ItemShapeKind.Tube,
            ShapeSize = new Vector3(1f, 0.04f, 0.04f),
            ShapeWallMetres = 0.003f,
        };
        var bytes = MemoryPackSerializer.Serialize(original);
        var back = MemoryPackSerializer.Deserialize<ItemComponent>(bytes);
        Assert.Equal(original.ShapeKind, back.ShapeKind);
        Assert.Equal(original.ShapeSize, back.ShapeSize);
        Assert.Equal(original.ShapeWallMetres, back.ShapeWallMetres);
        Assert.Equal(original.MassKg, back.MassKg);
    }

    /// <summary>Every shipped item's prefab declares a shape and extents, and the item that reaches the world carries
    /// them; an item that declares nothing still falls as the old cube.</summary>
    [Fact]
    public void EveryShippedItemDeclaresAShapeAndTheCubeRemainsTheFallback()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "prefabs");
        var repo = new PrefabRepository(dir);
        foreach (var (id, template) in repo.Prefabs)
        {
            if (!template.IsItem) continue;
            Assert.True(template.ItemShape.HasValue, $"{id} declares no ItemShape");
            Assert.True(template.ItemSize.HasValue, $"{id} declares no ItemSize");
        }

        using var world = World.Create();
        var spawned = repo.Spawn(world, "crowbar", Vector3.Zero);
        Assert.True(world.Has<ItemComponent>(spawned));
        var carried = world.Get<ItemComponent>(spawned);
        Assert.Equal(ItemShapeKind.Bar, carried.ShapeKind);
        Assert.Equal(new Vector3(1f, 0.025f, 0.025f), carried.ShapeSize);

        var crowbar = world.Create(
            new ItemComponent { MassKg = 5f, Hands = 1, WeaponId = "", ShapeKind = ItemShapeKind.Bar,
                                ShapeSize = new Vector3(1f, 0.025f, 0.025f) },
            new MaterialComponent { Material = "Metal" });
        Assert.True(DroppedThings.TryBody(world, crowbar, out ItemShape shape, out float mass, out string material));
        Assert.Equal(ItemShapeKind.Bar, shape.Kind);
        Assert.Equal(new Vector3(1f, 0.025f, 0.025f), shape.Size);
        Assert.Equal(5f, mass);
        Assert.Equal("Metal", material);

        var lump = world.Create(new ItemComponent { MassKg = 5f, Hands = 1, WeaponId = "" },
                                new MaterialComponent { Material = "Metal" });
        Assert.True(DroppedThings.TryBody(world, lump, out ItemShape cube, out _, out _));
        Assert.Equal(ItemShapeKind.Block, cube.Kind);
        Assert.Equal(MathF.Cbrt(5f / 7850f), cube.Size.X, 1e-4f);

        Assert.Equal(ItemShapeKind.Box, repo.Prefabs["first_aid_kit"].ItemShape);
        Assert.Equal(ItemShapeKind.Box, repo.Prefabs["cardboard_box"].ItemShape);
    }

    // ── Nothing approved moves ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Every non-drop caller of `Between` (WallBumps, DrivingSystem's crashes, CombatService's falls, FireSynth's
    /// table and the lab's old bump) still gets the old law's answer: this is that law, copied, and the public one
    /// must match it field for field over the materials, masses, sizes and speeds they use.
    /// </summary>
    [Fact]
    public void EveryNonDropCallerOfBetweenReturnsWhatItDidBefore()
    {
        string[] materials = { "Metal", "Wood", "Glass", "Concrete", "Carpet", "Plastic", "Generic" };
        float[] masses = { 0.02f, 4f, 75f, 1500f, 14000f };
        float[] sizes = { 0.05f, 0.3f, 1f, 2f, 4f };
        foreach (string hitter in materials)
            foreach (string struck in materials)
                foreach (float mass in masses)
                    foreach (float size in sizes)
                        foreach (float speed in new[] { 0.1f, 1.2f, 5f, 12f })
                            foreach (bool fixedThing in new[] { true, false })
                            {
                                var before = BetweenBeforeShapes(Of(hitter), Of(struck), new Vector3(1, 2, 3), speed,
                                                                 mass, mass * 500f, size, size, size / 10f, fixedThing);
                                var now = ImpactAcoustics.Between(Of(hitter), Of(struck), new Vector3(1, 2, 3), speed,
                                                                  mass, mass * 500f, size, size, size / 10f, fixedThing);
                                Assert.Equal(before.Count, now.Count);
                                for (int i = 0; i < before.Count; i++)
                                {
                                    Assert.Equal(before[i].Character, now[i].Character);
                                    Assert.Equal(before[i].DelaySeconds, now[i].DelaySeconds);
                                    Assert.Equal(before[i].Position, now[i].Position);
                                    Assert.Equal(before[i].LevelDb, now[i].LevelDb);
                                    Assert.Equal(before[i].Hz, now[i].Hz);
                                    Assert.Equal(before[i].DecaySeconds, now[i].DecaySeconds);
                                    Assert.Equal(before[i].Noisiness, now[i].Noisiness);
                                    Assert.Null(now[i].ModeRatios);
                                }
                            }
    }

    /// <summary>The old Ring and Knock render byte for byte: a copy of the old synthesiser alongside the shipped one.</summary>
    [Fact]
    public void ExistingRingAndKnockRenderAsBefore()
    {
        var sounds = new[]
        {
            new TransientSound { Character = SoundCharacter.Ring, Hz = 1400f, DecaySeconds = 1.2f, Noisiness = 0.2f },
            new TransientSound { Character = SoundCharacter.Ring, Hz = 120f, DecaySeconds = 2.5f, Noisiness = 0.12f },
            new TransientSound { Character = SoundCharacter.Knock, Hz = 220f, DecaySeconds = 0.4f, Noisiness = 0.6f },
            new TransientSound { Character = SoundCharacter.Knock, Hz = 3500f, DecaySeconds = 0.02f, Noisiness = 0.9f },
        };
        int seed = 1;
        foreach (var sound in sounds)
        {
            var now = TransientSynth.Render(sound, seed);
            var before = RenderBeforeShapes(sound, seed++);
            Assert.Equal(before.Length, now.Length);
            for (int i = 0; i < before.Length; i++) Assert.Equal(before[i], now[i]);
        }
    }

    /// <summary>A shaped ring with no gains is the equal-amplitude ring of round 1, byte for byte: a copy of that
    /// synthesiser alongside the shipped one.</summary>
    [Fact]
    public void AModedRingWithoutGainsRendersAsBefore()
    {
        var sound = new TransientSound
        {
            Character = SoundCharacter.Ring, Hz = 130f, DecaySeconds = 2.5f, Noisiness = 0.12f,
            ModeRatios = new[] { 1f, 2.7559f, 5.4039f, 8.9329f },
            ModeDecaySeconds = new[] { 2.5f, 1.2f, 0.6f, 0.3f },
        };
        var now = TransientSynth.Render(sound, 7);
        var before = RenderModedBefore(sound, 7);
        Assert.Equal(before.Length, now.Length);
        for (int i = 0; i < before.Length; i++) Assert.Equal(before[i], now[i]);
    }

    private static List<TransientSound> BetweenBeforeShapes(MaterialProperties hitter, MaterialProperties struck, Vector3 where,
                                                            float closingSpeed, float hitterMassKg, float struckMassKg,
                                                            float struckWidth, float struckHeight, float struckThickness,
                                                            bool struckIsFixed)
    {
        var sounds = new List<TransientSound>(2);
        if (closingSpeed < ImpactAcoustics.MinimumSpeed) return sounds;
        float joules = PanelAcoustics.ImpactJoules(hitterMassKg, struckMassKg, closingSpeed);
        float db = PanelAcoustics.ImpactDb(joules);
        var softer = hitter.YoungsModulusGPa <= struck.YoungsModulusGPa ? hitter : struck;
        float softness = 1f / (1f + MathF.Max(0f, softer.YoungsModulusGPa));
        float reduced = PanelAcoustics.ImpactJoules(hitterMassKg, struckMassKg, 1f) * 2f;
        float sizeScale = 1f / MathF.Pow(MathF.Max(0.02f, reduced), 0.28f);
        float lengthScale = MathF.Pow(MathF.Max(0.02f, reduced), 0.18f);
        sounds.Add(new TransientSound
        {
            Character = SoundCharacter.Knock, DelaySeconds = 0f, Position = where, LevelDb = db,
            Hz = Math.Clamp((1400f * (1f - softness) + 70f) * sizeScale, 45f, 3000f),
            DecaySeconds = Math.Clamp((0.02f + softness * 0.25f) * lengthScale, 0.02f, 0.6f),
            Noisiness = 0.85f,
        });
        float hz = PanelAcoustics.RingHz(struck, struckWidth, struckHeight, struckThickness);
        if (hz > 0f)
        {
            float mounting = struckIsFixed ? PanelAcoustics.MountedLoss : 0f;
            float seconds = PanelAcoustics.RingSeconds(struck, hz, mounting);
            if (PanelAcoustics.RingsAudibly(struck, hz, mounting))
                sounds.Add(new TransientSound
                {
                    Character = SoundCharacter.Ring, DelaySeconds = 0.003f, Position = where, LevelDb = db - 5f,
                    Hz = hz, DecaySeconds = seconds, Noisiness = 0.12f,
                });
        }
        return sounds;
    }

    // ── The old synthesiser, copied for the byte-for-byte guard ───────────────────────────────────

    private static float[] RenderBeforeShapes(TransientSound sound, int seed)
    {
        float seconds = Math.Clamp(sound.DecaySeconds, 0.005f, 3f);
        int samples = Math.Max(16, (int)(seconds * TransientSynth.SampleRate));
        var buffer = new float[samples];
        var rng = new Random(seed);
        float hz = MathF.Max(20f, sound.Hz * (0.97f + 0.06f * (float)rng.NextDouble()));
        if (sound.Character == SoundCharacter.Ring) RingBefore(buffer, hz, seconds, sound.Noisiness, rng);
        else KnockBefore(buffer, hz, seconds, sound.Noisiness, rng);
        float peak = 0f;
        foreach (float v in buffer) peak = MathF.Max(peak, MathF.Abs(v));
        if (peak >= 1e-6f)
        {
            float gain = 0.98f / peak;
            for (int i = 0; i < buffer.Length; i++) buffer[i] *= gain;
        }
        return buffer;
    }

    private static void KnockBefore(float[] buffer, float hz, float seconds, float noisiness, Random rng)
    {
        Span<float> ratios = stackalloc float[] { 1f, 1.71f, 2.63f, 4.07f, 6.2f };
        Span<float> gains = stackalloc float[] { 1f, 0.72f, 0.5f, 0.31f, 0.17f };
        float noise = Math.Clamp(noisiness, 0f, 1f);
        float q = 2.5f + 24f * (1f - noise);
        Span<ResonatorBefore> modes = stackalloc ResonatorBefore[5];
        int used = 0;
        for (int m = 0; m < 5; m++)
        {
            float f = hz * ratios[m];
            if (f > TransientSynth.SampleRate * 0.45f) break;
            modes[m] = new ResonatorBefore(f, q);
            used++;
        }
        if (used == 0) { modes[0] = new ResonatorBefore(hz, q); used = 1; }
        float k = 6.9f / (seconds * TransientSynth.SampleRate);
        float contact = MathF.Max(1f, 0.0018f * TransientSynth.SampleRate);
        float bright = 1f - MathF.Exp(-2f * MathF.PI * MathF.Min(hz * 6f, TransientSynth.SampleRate * 0.45f) / TransientSynth.SampleRate);
        float lp = 0f;
        for (int i = 0; i < buffer.Length; i++)
        {
            float raw = i == 0 ? 1f : (float)(rng.NextDouble() * 2.0 - 1.0) * MathF.Exp(-i / contact);
            lp += bright * (raw - lp);
            float v = 0f;
            for (int m = 0; m < used; m++)
                v += modes[m].Process(raw) * gains[m] * MathF.Exp(-k * i * (1f + m * 0.55f));
            buffer[i] = v + lp * noise * 0.6f * MathF.Exp(-k * i * 3f);
        }
    }

    private static float[] RenderModedBefore(TransientSound sound, int seed)
    {
        float seconds = Math.Clamp(sound.DecaySeconds, 0.005f, 3f);
        int samples = Math.Max(16, (int)(seconds * TransientSynth.SampleRate));
        var buffer = new float[samples];
        var rng = new Random(seed);
        float hz = MathF.Max(20f, sound.Hz * (0.97f + 0.06f * (float)rng.NextDouble()));
        var ratios = sound.ModeRatios!;
        var decays = sound.ModeDecaySeconds!;
        int count = Math.Min(ratios.Length, 24);
        var phases = new float[count];
        var ks = new float[count];
        for (int p = 0; p < count; p++)
        {
            phases[p] = (float)(rng.NextDouble() * Math.Tau);
            ks[p] = 6.9f / (Math.Clamp(decays[p], 0.005f, 3f) * TransientSynth.SampleRate);
        }
        float noiseK = ks[0];
        float twoPiOverSr = MathF.Tau / TransientSynth.SampleRate;
        for (int i = 0; i < buffer.Length; i++)
        {
            float v = 0f;
            for (int p = 0; p < count; p++)
            {
                float f = hz * ratios[p];
                if (f <= 0f || f > TransientSynth.SampleRate * 0.45f) continue;
                v += MathF.Sin(phases[p]) * MathF.Exp(-ks[p] * i);
                phases[p] += twoPiOverSr * f;
            }
            if (sound.Noisiness > 0f)
                v += (float)(rng.NextDouble() * 2.0 - 1.0) * sound.Noisiness * MathF.Exp(-noiseK * i * 8f);
            buffer[i] = v;
        }
        float peak = 0f;
        foreach (float v in buffer) peak = MathF.Max(peak, MathF.Abs(v));
        if (peak >= 1e-6f)
        {
            float gain = 0.98f / peak;
            for (int i = 0; i < buffer.Length; i++) buffer[i] *= gain;
        }
        return buffer;
    }

    private static void RingBefore(float[] buffer, float hz, float seconds, float noisiness, Random rng)
    {
        Span<float> partials = stackalloc float[] { 1f, 2.39f, 4.11f };
        Span<float> gains = stackalloc float[] { 1f, 0.42f, 0.18f };
        Span<float> phases = stackalloc float[3];
        for (int p = 0; p < 3; p++) phases[p] = (float)(rng.NextDouble() * Math.Tau);
        float k = 6.9f / (seconds * TransientSynth.SampleRate);
        float twoPiOverSr = MathF.Tau / TransientSynth.SampleRate;
        for (int i = 0; i < buffer.Length; i++)
        {
            float v = 0f;
            for (int p = 0; p < 3; p++)
            {
                v += gains[p] * MathF.Sin(phases[p]) * MathF.Exp(-k * i * (1f + p * 0.8f));
                phases[p] += twoPiOverSr * hz * partials[p];
            }
            if (noisiness > 0f) v += (float)(rng.NextDouble() * 2.0 - 1.0) * noisiness * MathF.Exp(-k * i * 8f);
            buffer[i] = v;
        }
    }

    private struct ResonatorBefore
    {
        private readonly float _a1, _a2, _gain;
        private float _z1, _z2;
        public ResonatorBefore(float hz, float q)
        {
            float r = MathF.Exp(-MathF.PI * MathF.Max(1f, hz / MathF.Max(0.2f, q)) / TransientSynth.SampleRate);
            float theta = MathF.Tau * Math.Clamp(hz, 20f, TransientSynth.SampleRate * 0.45f) / TransientSynth.SampleRate;
            _a1 = 2f * r * MathF.Cos(theta);
            _a2 = -r * r;
            _gain = (1f - r) * MathF.Sqrt(1f - 2f * r * MathF.Cos(2f * theta) + r * r);
            _z1 = _z2 = 0f;
        }
        public float Process(float x)
        {
            float y = _gain * x + _a1 * _z1 + _a2 * _z2;
            _z2 = _z1;
            _z1 = y;
            return y;
        }
    }

    /// <summary>The body a contact is solved on rests by the same law as a drop: <see cref="ItemModes.Rested"/> adds
    /// <see cref="ItemModes.RestingLoss"/> to each mode, so a pile floor adds the whole-joint figure it always did and a
    /// hard floor adds less to a kilohertz mode.</summary>
    [Fact]
    public void ABodyRestsByTheLawADropDoes()
    {
        var bar = Of("Metal");
        var touch = new[] { new System.Numerics.Vector2(0.2f, 0.5f) };
        var concrete = ItemModes.Rested(ItemModes.Body(bar, SteelBar, 4.9f, touch, 1), bar, Of("Concrete"), 0.2f,
                                        4.9f * Earth.StandardGravity, SteelBar.ContactRadiusMetres);
        var carpet = ItemModes.Rested(ItemModes.Body(bar, SteelBar, 4.9f, touch, 1), bar, Of("Carpet"), 0.2f,
                                      4.9f * Earth.StandardGravity, SteelBar.ContactRadiusMetres);
        var bare = ItemModes.Body(bar, SteelBar, 4.9f, touch, 1);
        for (int i = 0; i < bare.Count; i++)
        {
            Assert.Equal(bare[i].Loss + ItemModes.SupportLoss(bar, Of("Carpet"), bare[i].Hz), carpet[i].Loss, 6);
            if (bare[i].Hz > 1000f) Assert.True(concrete[i].Loss - bare[i].Loss < ItemModes.SupportLoss(bar, Of("Concrete"), bare[i].Hz));
        }
    }
}
