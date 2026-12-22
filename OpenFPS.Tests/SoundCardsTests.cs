using OpenFPS.Audio.Fmod;
using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Sound;

namespace OpenFPS.Tests;

/// <summary>
/// The sound cards (docs/SOUND_FROM_PHYSICS.md, stage 1): the data reads, every road preset has a card or a
/// borrowed card for each of its sources, every card cites its source, and the failing states in the results
/// table only shrink. The instrument that fills the table is AudioLab's --cards.
/// </summary>
public class SoundCardsTests
{
    /// <summary>The states that fail against their card now (SoundCards/ratchet.tsv, from AudioLab --cards all).
    /// It may only fall: lower it with the file when a model is fixed.</summary>
    private const int FailingStates = 739;

    /// <summary>The cards whose figures are borrowed. It may only fall as sources are found.</summary>
    private const int BorrowedCards = 13;

    private static string RatchetPath([System.Runtime.CompilerServices.CallerFilePath] string here = "")
        => Path.Combine(Path.GetDirectoryName(here)!, "SoundCards", "ratchet.tsv");

    [Fact]
    public void TheCardDataParses()
    {
        var cards = SoundCards.All;
        Assert.NotEmpty(cards);
        Assert.Equal(cards.Count, cards.Select(c => c.Id).Distinct().Count());
        foreach (var c in cards)
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Applies), $"{c.Id}: says what it applies to");
            Assert.NotEmpty(c.States);
            Assert.InRange(c.TopState, 0, c.States.Count - 1);
            foreach (var s in c.States)
            {
                Assert.True(s.DistanceM > 0f, $"{c.Id}: a state has a distance");
                Assert.True(s.Weighting is "A" or "Z", $"{c.Id}: weighting is A or Z");
                if (c.LevelKind != CardLevelKind.None) Assert.NotNull(s.LevelDb);
                if (s.RangeLowDb is { } lo && s.RangeHighDb is { } hi) Assert.True(lo <= hi, $"{c.Id}: range runs low to high");
            }
        }
    }

    [Fact]
    public void EveryCardCitesItsSource()
    {
        foreach (var c in SoundCards.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Citation.Source), $"{c.Id}: source");
            Assert.False(string.IsNullOrWhiteSpace(c.Citation.Locator), $"{c.Id}: table or clause");
            Assert.False(string.IsNullOrWhiteSpace(c.Citation.Read), $"{c.Id}: how much of it was read");
            if (c.Borrowed) Assert.False(string.IsNullOrWhiteSpace(c.BorrowedFrom), $"{c.Id}: says what it is borrowed from");
        }
    }

    [Fact]
    public void EveryPresetHasACardOrABorrowedCardForEachSource()
    {
        foreach (var (name, v) in VehicleProfile.Presets.Select(p => (p.Key, VehicleProfile.ByName(p.Key))))
        {
            var cls = VehicleClass.Of(v);
            Assert.NotNull(SoundCards.Find(CardKind.Tyre, cls.TyreClass.Length > 0 ? cls.TyreClass : "tyre-none"));
            Assert.NotNull(SoundCards.Find(CardKind.Vehicle, cls.VehicleCardClass.Length > 0 ? cls.VehicleCardClass : "none"));
            Assert.NotNull(SoundCards.Find(CardKind.Engine, cls.Cnossos == 1 ? "engine-ceiling-1" : "engine-none"));
            Assert.NotNull(SoundCards.Find(CardKind.Exhaust, cls.Cnossos == 1 ? "exhaust-ceiling-1" : "exhaust-none"));
            Assert.NotNull(SoundCards.Find(CardKind.Exhaust, "exhaust-iso5130"));
            Assert.NotNull(SoundCards.Find(CardKind.Propulsion, VehicleClass.PropulsionClass(v, EngineRating.RatedKilowatts(v.Engine)).Class));
            if (cls.Cnossos is >= 1 and <= 3) Assert.NotNull(SoundCards.Find(CardKind.Vehicle, $"r51-{cls.Cnossos}"));
        }
    }

    [Fact]
    public void EveryGroundATyreRollsOnHasACard()
    {
        for (byte i = 1; RoadSurfaces.NameOf(i).Length > 0; i++)
        {
            string surface = RoadSurfaces.NameOf(i);
            // Asphalt is the reference track of the tyre cards (UN R117 / ISO 10844); the others have a card of their own.
            if (surface == RoadSurfaces.Default) continue;
            Assert.NotNull(SoundCards.Find(CardKind.Tyre, "surface-" + surface.ToLowerInvariant()));
        }
    }

    [Fact]
    public void VehicleClassIsReadFromWhatTheVehicleIsNotItsName()
    {
        Assert.Equal(1, VehicleClass.Of(VehicleProfile.ByName("i4_economy")).Cnossos);
        Assert.Equal(2, VehicleClass.Of(VehicleProfile.ByName("transit_bus")).Cnossos);
        Assert.Equal(3, VehicleClass.Of(VehicleProfile.ByName("diesel_truck")).Cnossos);
        Assert.Equal(4, VehicleClass.Of(VehicleProfile.ByName("vtwin_stock")).Cnossos);
        Assert.Equal(0, VehicleClass.Of(VehicleProfile.ByName("f1_v10")).Cnossos);
    }

    /// <summary>The 18-to-10 tyre split classifies the tractor on its ten tyres and the trailer on its own
    /// eight: both heavy road tyres and CNOSSOS category 3, the tractor as the rwtuv-trailer power unit and
    /// the trailer with only the cards that mean anything for it (tyre and vehicle class, no engine card).</summary>
    [Fact]
    public void TheSplitClassifiesTheTractorAndTrailerExplicitly()
    {
        var tractor = VehicleProfile.ByName("diesel_truck");
        var tc = VehicleClass.Of(tractor);
        Assert.Equal((3, "tyre-c3"), (tc.Cnossos, tc.TyreClass));
        Assert.Contains("10 tyres", tc.Reason);
        var (pclass, preason) = VehicleClass.PropulsionClass(tractor, EngineRating.RatedKilowatts(tractor.Engine));
        Assert.Equal("rwtuv-trailer", pclass);
        Assert.Contains("10 tyres", preason);
        Assert.NotNull(SoundCards.Find(CardKind.Tyre, tc.TyreClass));
        Assert.NotNull(SoundCards.Find(CardKind.Vehicle, tc.VehicleCardClass));
        Assert.NotNull(SoundCards.Find(CardKind.Propulsion, pclass));

        var trailer = TrailerProfile.ByName("dry_van_48");
        var vc = VehicleClass.Of(trailer);
        Assert.Equal((3, "tyre-c3"), (vc.Cnossos, vc.TyreClass));
        Assert.Contains("8 tyres", vc.Reason);
        Assert.NotNull(SoundCards.Find(CardKind.Tyre, vc.TyreClass));
        Assert.NotNull(SoundCards.Find(CardKind.Vehicle, vc.VehicleCardClass));
    }

    [Fact]
    public void PropulsionClassIsReadFromWhatTheVehicleIsNotItsName()
    {
        Assert.Equal("rwtuv-car-petrol-1.4-2", VehicleClass.PropulsionClass(VehicleProfile.ByName("i4_economy"), EngineRating.RatedKilowatts(VehicleProfile.ByName("i4_economy").Engine)).Class);
        Assert.Equal("rwtuv-car-petrol-gt2", VehicleClass.PropulsionClass(VehicleProfile.ByName("i4_midsize"), EngineRating.RatedKilowatts(VehicleProfile.ByName("i4_midsize").Engine)).Class);
        Assert.Equal("rwtuv-car-diesel-gt2", VehicleClass.PropulsionClass(VehicleProfile.ByName("diesel_i4"), EngineRating.RatedKilowatts(VehicleProfile.ByName("diesel_i4").Engine)).Class);
        Assert.Equal("rwtuv-ldv-diesel", VehicleClass.PropulsionClass(VehicleProfile.ByName("diesel_cummins"), EngineRating.RatedKilowatts(VehicleProfile.ByName("diesel_cummins").Engine)).Class);
        Assert.Equal("rwtuv-bus", VehicleClass.PropulsionClass(VehicleProfile.ByName("transit_bus"), EngineRating.RatedKilowatts(VehicleProfile.ByName("transit_bus").Engine)).Class);
        Assert.Equal("rwtuv-trailer", VehicleClass.PropulsionClass(VehicleProfile.ByName("diesel_truck"), EngineRating.RatedKilowatts(VehicleProfile.ByName("diesel_truck").Engine)).Class);
        Assert.Equal("rwtuv-moto-gt150", VehicleClass.PropulsionClass(VehicleProfile.ByName("sportbike"), EngineRating.RatedKilowatts(VehicleProfile.ByName("sportbike").Engine)).Class);
        Assert.Equal("propulsion-none", VehicleClass.PropulsionClass(VehicleProfile.ByName("f1_v10"), EngineRating.RatedKilowatts(VehicleProfile.ByName("f1_v10").Engine)).Class);
    }

    [Fact]
    public void RatedSpeedLiesBetweenIdleAndRedline()
    {
        foreach (var (name, _) in VehicleProfile.Presets)
        {
            var e = VehicleProfile.ByName(name).Engine;
            float rated = EngineRating.RatedRpm(e);
            Assert.InRange(rated, e.IdleRpm, e.RedlineRpm);
            Assert.Equal(e.IdleRpm + 0.5f * (rated - e.IdleRpm), EngineRating.RpmAt(e, 0.5f), 1);
        }
    }

    [Fact]
    public void TheFailingStatesOnlyShrink()
    {
        var failing = File.ReadAllLines(RatchetPath()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToArray();
        Assert.Equal(failing.Length, failing.Distinct().Count());
        foreach (string line in failing)
            Assert.True(VehicleProfile.Presets.ContainsKey(line.Split('|')[0]), $"ratchet names a preset that is gone: {line}");
        Assert.True(failing.Length <= FailingStates, $"{failing.Length} failing states, ceiling {FailingStates}: a state must not start failing");
        Assert.True(failing.Length == FailingStates, $"{failing.Length} failing states, ceiling {FailingStates}: lower FailingStates with the file");
        int borrowed = SoundCards.All.Count(c => c.Borrowed);
        Assert.True(borrowed <= BorrowedCards, $"{borrowed} borrowed cards, ceiling {BorrowedCards}");
        Assert.True(borrowed == BorrowedCards, $"{borrowed} borrowed cards, ceiling {BorrowedCards}: lower BorrowedCards");
    }

    /// <summary>The economy car at 50 km/h, live: its whole vehicle at 7.5 m against CNOSSOS category 1's 72.9
    /// dB(A). The model is free field and the card was measured over hard ground, so 10 lg 2 is added to the model
    /// (SOUND_FROM_PHYSICS.md, Stage 1 results). It was 1.9 dB under with a driver that floored the car to catch up with
    /// the speed it was placed at; cruising there, 2.35 under, and 2.7 with the liked levers and the rings' blow-by on
    /// (2026-12-02). It may come nearer and must not go further.</summary>
    [Fact]
    public void TheEconomyCarAtFiftyHasNotMovedAwayFromItsCard()
    {
        var v = VehicleProfile.ByName("i4_economy");
        const int rate = MixerQuality.DefaultRate, block = 512;
        float speed = 50f / 3.6f;
        var voice = new EngineVoiceState(v, rate, 11)
        {
            Hearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment(), TargetSpeed = speed, CompensateLevel = false,
        };
        voice.PlaceAtSpeed(speed);
        voice.Revive();
        var tap = new EngineTapState(voice);
        var fb = new float[block]; var rb = new float[block];
        int warm = (int)(1.5f * rate / block), blocks = (int)(0.6f * rate / block);
        var x = new float[blocks * block];
        for (int b = 0; b < warm + blocks; b++)
        {
            voice.SetListener(new System.Numerics.Vector3(1f, 0f, 0f) - v.ExhaustOffset);
            voice.Produce();
            tap.Render(fb);
            voice.Consume(rb);
            if (b >= warm) Array.Copy(rb, 0, x, (b - warm) * block, block);
        }
        var a = StruckThings.AWeighted(x, rate);
        int n = (int)(0.25f * rate), from = a.Length / 2 - n / 2;
        double ms = 0;
        for (int i = 0; i < n; i++) ms += a[from + i] * (double)a[from + i];
        float total = (float)(10 * Math.Log10(ms / n / 4e-10)) + 20f * MathF.Log10(v.PascalsAtFullScale) - 20f * MathF.Log10(7.5f) + 10f * MathF.Log10(2f);
        float gap = total - 72.9f;
        Assert.True(MathF.Abs(gap) <= 2.7f + 0.5f, $"economy car at 50 km/h, 7.5 m: {total:F1} dB(A), {gap:+0.0;-0.0} against the card; it was -2.7");
    }
}
