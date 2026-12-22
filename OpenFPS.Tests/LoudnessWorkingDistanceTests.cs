using OpenFPS.Sound;
using OpenFPS.Sound.Hearing;

namespace OpenFPS.Tests;

/// <summary>
/// Rule (e) of docs/LOUDNESS_AT_THE_EAR.md: the compression taken at a kind's working distance. The table of its
/// section 4 is the check, and a source with no working distance is the law as it was, bit for bit.
/// </summary>
public class LoudnessWorkingDistanceTests
{
    private const float Car = 99.5f;

    /// <summary>What the mixer plays at a distance, dBFS (the gain of <see cref="Loudness.RenderedGain"/>, no range).</summary>
    private static float PlayedDb((float Gain, float ReferenceDistance) p, float distance)
        => 20f * MathF.Log10(Loudness.RenderedGain(p.Gain, p.ReferenceDistance, 100000f, distance));

    [Theory]
    [InlineData(0f)]
    [InlineData(0.5f)]
    [InlineData(1.2f)]
    [InlineData(-3f)]
    [InlineData(float.NaN)]
    public void NoWorkingDistanceIsTheLawAsItWas(float working)
    {
        foreach (float c in new[] { 0.2f, 0.45f, 0.75f, 1f })
            for (float level = 20f; level <= 175f; level += 0.5f)
            {
                var today = Loudness.PlaceAt(level, c);
                var with = Loudness.PlaceAt(level, c, working);
                Assert.Equal(BitConverter.SingleToInt32Bits(today.Gain), BitConverter.SingleToInt32Bits(with.Gain));
                Assert.Equal(BitConverter.SingleToInt32Bits(today.ReferenceDistance), BitConverter.SingleToInt32Bits(with.ReferenceDistance));
                Assert.Equal(Loudness.AudibleRange(level, c), Loudness.AudibleRange(level, c, working));
            }
    }

    [Fact]
    public void NoWorkingDistanceIsTheHeardLawAsItWasToo()
    {
        var bass = Bass();
        foreach (float c in new[] { 0.45f, 1f })
            for (float level = 40f; level <= 140f; level += 1f)
            {
                var today = Loudness.PlaceAt(level, bass, c, earModel: true);
                var with = Loudness.PlaceAt(level, bass, c, earModel: true, 0f);
                Assert.Equal(BitConverter.SingleToInt32Bits(today.Gain), BitConverter.SingleToInt32Bits(with.Gain));
                Assert.Equal(BitConverter.SingleToInt32Bits(today.ReferenceDistance), BitConverter.SingleToInt32Bits(with.ReferenceDistance));
            }
    }

    /// <summary>Section 4.2, car: 99.5 dB, W 7.5 m, falling 6.0 dB per doubling from -13.5 dBFS at 7.5 m.</summary>
    [Fact]
    public void TheCarTableOfSection4()
    {
        var car = Loudness.PlaceAt(Car, Loudness.ShippedCompression, Loudness.RoadVehicleWorkingMetres);
        Assert.Equal(-13.5f, PlayedDb(car, 7.5f), 0.05f);
        Assert.Equal(-19.5f, PlayedDb(car, 15f), 0.05f);
        Assert.Equal(-25.5f, PlayedDb(car, 30f), 0.05f);
        Assert.Equal(-31.6f, PlayedDb(car, 60f), 0.05f);
        Assert.Equal(-43.6f, PlayedDb(car, 240f), 0.05f);
        // Rising at the real 6 dB per doubling nearer, to full scale at 1.6 m, and flat inside.
        Assert.Equal(-8.0f, PlayedDb(car, 4f), 0.05f);
        Assert.Equal(-4.0f, PlayedDb(car, 2.5f), 0.05f);
        Assert.Equal(0f, PlayedDb(car, 1.6f), 0.1f);
        Assert.Equal(0f, PlayedDb(car, 1.2f), 1e-4f);
        Assert.Equal(1f, car.Gain);
    }

    [Theory]
    [InlineData(99.5f, 0.45f, 7.5f)]
    [InlineData(94f, 0.45f, 7.5f)]
    [InlineData(85f, 0.75f, 7.5f)]
    [InlineData(80f, 0.45f, 3f)]
    [InlineData(60f, 0.45f, 7.5f)]
    public void ItIsTheOldLawPlusOneConstantWhereNothingIsHeldAtFullScale(float level, float c, float working)
    {
        var today = Loudness.PlaceAt(level, c);
        var with = Loudness.PlaceAt(level, c, working);
        float expected = (1f - c) * 20f * MathF.Log10(working / Loudness.MinReferenceDistance);
        foreach (float d in new[] { 10f, 20f, 40f, 100f, 400f })
        {
            // Only where neither is at full scale: the old law's reference is 1.2 m for these levels.
            Assert.Equal(1.2f, today.ReferenceDistance, 1e-4f);
            Assert.Equal(expected, PlayedDb(with, d) - PlayedDb(today, d), 0.02f);
        }
    }

    /// <summary>The compression point is the farther of W and the law's own reference: a source already held at full scale
    /// past W (a siren, a rifle) is placed exactly as with no W, and the heard law the same.</summary>
    [Theory]
    [InlineData(0.45f, 7.5f)]
    [InlineData(0.45f, 3f)]
    [InlineData(0.75f, 7.5f)]
    public void ASourceHeldAtFullScalePastWIsPlacedAsWithNoW(float c, float working)
    {
        var bass = Bass();
        int checkedCount = 0;
        for (float level = 20f; level <= 175f; level += 0.5f)
        {
            var today = Loudness.PlaceAt(level, c);
            if (today.ReferenceDistance < working) continue;
            checkedCount++;
            var with = Loudness.PlaceAt(level, c, working);
            Assert.Equal(BitConverter.SingleToInt32Bits(today.Gain), BitConverter.SingleToInt32Bits(with.Gain));
            Assert.Equal(BitConverter.SingleToInt32Bits(today.ReferenceDistance), BitConverter.SingleToInt32Bits(with.ReferenceDistance));
            Assert.Equal(Loudness.AudibleRange(level, c), Loudness.AudibleRange(level, c, working));

            // The same through the ear model: its own reference past W is the old path bit for bit.
            var heard = Loudness.PlaceAt(level, bass, c, earModel: true);
            if (heard.ReferenceDistance < working) continue;
            var heardWith = Loudness.PlaceAt(level, bass, c, earModel: true, working);
            Assert.Equal(BitConverter.SingleToInt32Bits(heard.Gain), BitConverter.SingleToInt32Bits(heardWith.Gain));
            Assert.Equal(BitConverter.SingleToInt32Bits(heard.ReferenceDistance), BitConverter.SingleToInt32Bits(heardWith.ReferenceDistance));
        }
        Assert.True(checkedCount > 10, "the rule was exercised");
    }

    /// <summary>A siren (130 dB class) and a rifle (159 dB) under a vehicle's or a train's 7.5 m: unchanged.</summary>
    [Theory]
    [InlineData(130f)]
    [InlineData(140f)]
    [InlineData(159f)]
    public void LoudSourcesKeepTheirLevelUnderAVehicleDistance(float level)
    {
        var today = Loudness.PlaceAt(level, Loudness.ShippedCompression);
        Assert.True(today.ReferenceDistance > Loudness.RoadVehicleWorkingMetres);
        var with = Loudness.PlaceAt(level, Loudness.ShippedCompression, Loudness.RoadVehicleWorkingMetres);
        foreach (float d in new[] { 1f, 7.5f, 20f, 100f, 400f, 2000f })
            Assert.Equal(PlayedDb(today, d), PlayedDb(with, d), 1e-4f);
    }

    /// <summary>No jump where the law's own reference equals W: both rules give the same level beyond it.</summary>
    [Fact]
    public void ItIsContinuousWhereTheLawsReferenceIsW()
    {
        float c = Loudness.ShippedCompression, w = Loudness.RoadVehicleWorkingMetres;
        // The level whose own reference is W.
        float lo = 20f, hi = 175f;
        for (int i = 0; i < 60; i++)
        {
            float mid = (lo + hi) / 2f;
            if (Loudness.PlaceAt(mid, c).ReferenceDistance < w) lo = mid; else hi = mid;
        }
        foreach (float level in new[] { lo - 0.01f, lo, hi + 0.01f })
        {
            var law = Loudness.PlaceAt(level, c);
            var with = Loudness.PlaceAt(level, c, w);
            foreach (float d in new[] { 20f, 100f, 1000f })
                Assert.Equal(PlayedDb(law, d), PlayedDb(with, d), 0.05f);
        }
    }

    /// <summary>A quiet car still gains (1 - c) x 20 log10(W / 1.2): its reference is the floor, under W.</summary>
    [Fact]
    public void AQuietCarStillGains()
    {
        float c = Loudness.ShippedCompression;
        var today = Loudness.PlaceAt(90f, c);
        Assert.True(today.ReferenceDistance < Loudness.RoadVehicleWorkingMetres);
        var with = Loudness.PlaceAt(90f, c, Loudness.RoadVehicleWorkingMetres);
        Assert.Equal((1f - c) * 20f * MathF.Log10(Loudness.RoadVehicleWorkingMetres / 1.2f), PlayedDb(with, 30f) - PlayedDb(today, 30f), 0.02f);
    }

    [Fact]
    public void AtNoCompressionItChangesNothing()
    {
        foreach (float level in new[] { 60f, 80f, 99.5f, 120f })
            foreach (float d in new[] { 1.2f, 7.5f, 30f, 300f })
                Assert.Equal(PlayedDb(Loudness.PlaceAt(level, 1f), d),
                             PlayedDb(Loudness.PlaceAt(level, 1f, 7.5f), d), 0.01f);
    }

    [Fact]
    public void ItFallsAtTheRealRateAndNeverPastFullScale()
    {
        foreach (float level in new[] { 70f, 99.5f, 130f })
        {
            var p = Loudness.PlaceAt(level, 0.45f, 7.5f);
            Assert.InRange(p.Gain, 1e-9f, 1f);
            float prev = PlayedDb(p, 8f);
            for (float d = 16f; d <= 2048f; d *= 2f)
            {
                float now = PlayedDb(p, d);
                Assert.Equal(-6.02f, now - prev, 0.02f);
                prev = now;
            }
            for (float d = 1f; d < 3000f; d *= 1.3f) Assert.True(PlayedDb(p, d) <= 1e-4f);
        }
    }

    [Fact]
    public void ARangeGrowsWithTheLiftAndStaysUnderTheCap()
    {
        float today = Loudness.AudibleRange(70f, Loudness.ShippedCompression);
        float working = Loudness.AudibleRange(70f, Loudness.ShippedCompression, 7.5f);
        // 8.8 dB over the old law is 2.75 times the distance.
        Assert.InRange(working / today, 2.7f, 2.8f);
        Assert.True(Loudness.AudibleRange(165f, Loudness.ShippedCompression, 7.5f) <= 3000f);
    }

    [Fact]
    public void WorkingDistancesAreOffUntilShippedAndNamedByTheirStandards()
    {
        Assert.Equal(Loudness.WorkingDistancesShipped, Loudness.WorkingDistancesOn);
        Assert.Equal(Loudness.WorkingDistancesOn ? 7.5f : 0f, Loudness.WorkingDistanceInForce(7.5f));
        Assert.Equal(1.2f, Loudness.PersonWorkingMetres);
        Assert.Equal(7.5f, Loudness.RoadVehicleWorkingMetres);
        Assert.Equal(7.5f, Loudness.RailWorkingMetres);
        Assert.Equal(Loudness.MinReferenceDistance, Loudness.PersonWorkingMetres);
    }

    /// <summary>The ear model's version: the same constant for a source that is as loud as a speech line, and
    /// for any spectrum the product of gain and reference distance is the level at W.</summary>
    [Fact]
    public void TheHeardLawTakesTheSameWorkingDistance()
    {
        var bass = Bass();
        foreach (float level in new[] { 70f, 94f, 99.5f })
        {
            var today = Loudness.PlaceAt(level, bass, 0.45f, earModel: true);
            var working = Loudness.PlaceAt(level, bass, 0.45f, earModel: true, 7.5f);
            float rise = PlayedDb(working, 30f) - PlayedDb(today, 30f);
            Assert.InRange(rise, 4f, 12f);
            Assert.Equal(-6.02f, PlayedDb(working, 60f) - PlayedDb(working, 30f), 0.02f);
            Assert.InRange(working.Gain, 0f, 1f);
            // Cached per working distance: neither answer stands in for the other.
            var again = Loudness.PlaceAt(level, bass, 0.45f, earModel: true, 7.5f);
            Assert.Equal(working, again);
            Assert.Equal(today, Loudness.PlaceAt(level, bass, 0.45f, earModel: true));
        }
    }

    /// <summary>Only road vehicles (the tractor's engine and a trailer) and rolling stock declare one (Cody,
    /// 2026-11-27); a person's is the 1.2 m floor, so it needs no row, and nothing else has any.</summary>
    [Fact]
    public void OnlyVehiclesAndTrainsDeclareAWorkingDistance()
    {
        foreach (var kind in OpenFPS.Models.ModelKindTable.All)
        {
            float expected = kind.Prefix switch { "engine" or "trailer" => 7.5f, "rail" => 7.5f, _ => 0f };
            Assert.True(expected == kind.WorkingDistance, $"{kind.Prefix}: {kind.WorkingDistance} m, expected {expected}");
        }
        Assert.Equal(7.5f, OpenFPS.Models.ModelKindTable.WorkingDistanceOf("engine:school_bus"));
        Assert.Equal(7.5f, OpenFPS.Models.ModelKindTable.WorkingDistanceOf("trailer:dry_van_48"));
        Assert.Equal(0f, OpenFPS.Models.ModelKindTable.WorkingDistanceOf("siren:police"));
        Assert.Equal(0f, OpenFPS.Models.ModelKindTable.WorkingDistanceOf("footstep.wav"));
        Assert.Equal(0f, OpenFPS.Models.ModelKindTable.WorkingDistanceOf(null));
    }

    /// <summary>The world's switch: off, a declared working distance changes no placement and no range; on, it takes them.</summary>
    [Fact]
    public void TheWorldsSwitchTakesTheDeclaredDistanceOrLeavesTheLawAlone()
    {
        var off = new HearingSettings { WorkingDistancesOn = false };
        var on = new HearingSettings { WorkingDistancesOn = true };
        var bass = Bass();
        Assert.Equal(off.AudibleRange(Car), off.AudibleRange(Car, 7.5f));
        Assert.Equal(off.Place(Car), off.PlaceWorking(Car, 7.5f));
        Assert.Equal(off.Place(Car, bass), off.PlaceWorking(Car, bass, 7.5f));
        Assert.Equal(0f, off.TimbreCorrectionDb(Car, bass, 7.5f) - off.TimbreCorrectionDb(Car, bass), 1e-5f);
        Assert.Equal(on.AudibleRange(Car, 0f), on.AudibleRange(Car));
        Assert.True(on.AudibleRange(70f, 7.5f) > off.AudibleRange(70f) * 2.5f);
        Assert.Equal(Loudness.PlaceAt(Car, on.Compression, 7.5f), on.PlaceWorking(Car, 7.5f));
        // Where nothing is held at full scale the same distance on both sides of a difference cancels: the idle lift's regime.
        float lift = on.PlacedDbWorking(50f, bass, 7.5f) - on.PlacedDbWorking(60f, bass, 7.5f);
        float liftOff = off.PlacedDbWorking(50f, bass, 7.5f) - off.PlacedDbWorking(60f, bass, 7.5f);
        Assert.InRange(MathF.Abs(lift - liftOff), 0f, 0.5f);
    }

    /// <summary>The engine's lift is the difference of two placements and both take the vehicle's distance, so a parked
    /// car's idle is raised by the same 8.8 dB as its cruise and the lift itself is the law's, not the distance's.</summary>
    [Fact]
    public void TheEngineLiftTakesTheVehiclesDistanceOnBothSides()
    {
        var off = new HearingSettings { WorkingDistancesOn = false };
        var on = new HearingSettings { WorkingDistancesOn = true };
        Assert.Equal(OpenFPS.Audio.Fmod.EngineVoiceState.LiftDb(off, 61.5f, Car), OpenFPS.Audio.Fmod.EngineVoiceState.LiftDb(off, 61.5f, Car, 7.5f));
        foreach (float running in new[] { 61.5f, 75f, 90f })
        {
            float plain = OpenFPS.Audio.Fmod.EngineVoiceState.LiftDb(on, running, Car);
            float working = OpenFPS.Audio.Fmod.EngineVoiceState.LiftDb(on, running, Car, 7.5f);
            // The voice is rendered at its declared level's gain and raised to its running level's: the lift is still positive, and
            // within the cap's own difference of the old one (the old law holds a 99.5 dB car at full scale from 1.6 m).
            Assert.InRange(working, 0f, 20f);
            Assert.InRange(MathF.Abs(working - plain), 0f, 3f);
            // The idle is placed 8.8 dB higher than it was by the same distance as the cruise, not by a different one.
            float idleDelta = on.PlacedDbWorking(running, null, 7.5f) - on.PlacedDb(running);
            float declaredDelta = on.PlacedDbWorking(Car, null, 7.5f) - on.PlacedDb(Car);
            Assert.Equal(working - plain, idleDelta - declaredDelta, 1e-3f);
        }
    }

    private static Timbre Bass()
    {
        var l = new float[28];
        for (int b = 0; b < 28; b++) l[b] = b <= 6 ? 0f : -6f * (b - 6);
        return Timbre.FromBandLevels(l, "bass");
    }
}
