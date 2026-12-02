using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Tests;

/// <summary>The friction law from the parts, and the promise that its lever off leaves the fitted friction exactly as it was
/// (docs/ENGINE_TUNE.md stage 2).</summary>
public class EngineFrictionFromPartsTests
{
    /// <summary>The Patton, Nitschke and Heywood case in Kamil et al. 2014, Table 4: 86 x 86 mm, four cylinders, CR 9,
    /// five main bearings 56 x 21 mm, four rod bearings 48 x 42 mm, sixteen valves, 11 mm lift, SOHC direct acting,
    /// five camshaft bearings. Table 5 is its worked FMEP breakdown at 3000 rpm.</summary>
    private static FrictionFromParts.Geometry Patton1989Case => new(
        BoreMm: 86, StrokeMm: 86, Cylinders: 4, CompressionRatio: 9,
        MainBearings: 5, MainJournalMm: 56, MainLengthMm: 21,
        RodBearings: 4, RodJournalMm: 48, RodLengthMm: 42,
        ValvesTotal: 16, MaxLiftMm: 11, CamBearings: 5, Valvetrain: "SOHC direct");

    [Fact]
    public void PattonWorkedFigure_TheTermsAgreeWhereTheUpdateDoesNotChangeThem()
    {
        var t = FrictionFromParts.At(Patton1989Case, 3000f, FrictionFromParts.StandardAmbientBar);
        // Kamil et al. Table 5 reference values (EFLP in brackets), kPa.
        Assert.InRange(t.CrankMain, 6.55, 6.63);                 // 6.59 (6.5881)
        Assert.InRange(t.CrankSeal, 2.63, 2.74);                 // 2.64 (2.6853)
        Assert.InRange(t.CrankTurbulent, 4.70, 4.82);            // the equation's term, not in the 1989 table
        Assert.InRange(t.RodBearing, 6.60, 6.68);                // 6.64 (6.6381)
        Assert.InRange(t.PistonSkirt, 29.3, 29.5);               // 29.4
        Assert.InRange(t.RingGasLoad, 20.25, 20.39);             // 20.32
        Assert.InRange(t.Camshaft, 5.50, 5.62);                  // 5.56 (reference; n_b = 5)
        Assert.InRange(t.OscillatingHydrodynamic, 0.52, 0.56);   // 0.54
        Assert.InRange(t.Auxiliary, 20.55, 20.66);               // 20.28 (20.6059)
    }

    [Fact]
    public void PattonWorkedFigure_TheThreeSpeedTermsUseSandovalsFiveHundredOverN()
    {
        var t = FrictionFromParts.At(Patton1989Case, 3000f, FrictionFromParts.StandardAmbientBar);
        // The 1989 table is 7.32, 12.40 and 7.30 kPa at 1+1000/N; Sandoval's update is 1+500/N, so each
        // is lower by (1 + 500/3000) / (1 + 1000/3000) = 0.875.
        Assert.InRange(t.RingTension, 6.36, 6.45);
        Assert.InRange(t.Follower, 10.80, 10.91);
        Assert.InRange(t.OscillatingMixed, 6.34, 6.43);
    }

    [Fact]
    public void PartsComeFromTheDeclaredEngine()
    {
        var i4 = FrictionFromParts.Parts(EngineProfile.Inline4Midsize25);
        Assert.Equal(5, i4.MainBearings);                        // inline four: one per cylinder plus one
        Assert.InRange(i4.MainJournalMm, 58.499, 58.501);         // 0.65 x 90 mm
        Assert.InRange(i4.MainLengthMm, 32.174, 32.176);         // 0.55 x the journal
        Assert.Equal(4, i4.RodBearings);
        Assert.InRange(i4.RodJournalMm, 58.949, 58.951);         // 0.655 x 90 mm
        Assert.InRange(i4.RodLengthMm, 32.422, 32.423);          // 0.55 x the journal
        Assert.Equal(16, i4.ValvesTotal);
        Assert.Equal(10, i4.CamBearings);                        // two cams, five bearings each
        Assert.Equal("DOHC direct", i4.Valvetrain);

        var v8 = FrictionFromParts.Parts(EngineProfile.PickupV8Stock);
        Assert.Equal(5, v8.MainBearings);                        // vee eight: one plus half the cylinders
        Assert.Equal("OHV", v8.Valvetrain);
        Assert.Equal(5, v8.CamBearings);                         // one cam in the block, five bearings

        var boxer = FrictionFromParts.Parts(EngineProfile.Boxer4);
        Assert.Equal("DOHC direct", boxer.Valvetrain);
        Assert.Equal(12, boxer.CamBearings);                     // four cams, three bearings each
    }

    [Fact]
    public void LeverOff_LeavesTheFittedFrictionExactlyAsBefore()
    {
        var profile = EngineProfile.Inline4Economy;
        // On in the game since 2026-12-01; the fitted friction is the lever off.
        var engine = new EngineSynth(profile, 44100, 1) { Lab = new LabLevers { FrictionFromParts = false } };
        foreach (float rpm in new[] { 0f, 750f, 3000f, 6000f })
            Assert.Equal(profile.FrictionNm + profile.FrictionNmPerKrpm * rpm * 1e-3f, engine.FrictionTorque(rpm));

        engine.Lab = new LabLevers { FrictionFromParts = true };
        foreach (float rpm in new[] { 750f, 3000f, 6000f })
            Assert.Equal((float)FrictionFromParts.TorqueNm(profile, rpm, 101325f / 1e5f), engine.FrictionTorque(rpm), 3);

        engine.Lab = new LabLevers { FrictionFromParts = false };
        foreach (float rpm in new[] { 0f, 750f, 3000f, 6000f })
            Assert.Equal(profile.FrictionNm + profile.FrictionNmPerKrpm * rpm * 1e-3f, engine.FrictionTorque(rpm));
    }

    [Fact]
    public void TheLawAsTorqueUsesTheCyclesAngle()
    {
        var e = EngineProfile.Inline4Midsize25;
        var t = FrictionFromParts.At(e, 3000f, FrictionFromParts.StandardAmbientBar);
        double expected = t.Total * 1000.0 * (e.DisplacementLitres * 1e-3) / (4.0 * Math.PI);
        Assert.Equal(expected, FrictionFromParts.TorqueNm(e, 3000f, FrictionFromParts.StandardAmbientBar), 6);
    }
}
