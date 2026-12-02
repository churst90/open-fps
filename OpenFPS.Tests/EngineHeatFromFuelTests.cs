using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Tests;

/// <summary>The heat from the fuel and the gas properties that carry it (docs/ENGINE_TUNE.md stage 3), and the
/// promise that the lever off leaves the fitted scale and the cylinder's constant-cv physics exactly as they were.</summary>
public class EngineHeatFromFuelTests
{
    /// <summary>JANAF cp/R at 300, 1000, 2000 and 3000 K, as plotted in Heywood Fig. 4-11 p. 132 and used for the
    /// NASA polynomial fits of Table 4.10 p. 131: N2, O2, CO2, H2O.</summary>
    private static readonly (double T, double N2, double O2, double CO2, double H2O)[] Janaf =
    {
        (300, 3.503, 3.533, 4.477, 4.040),
        (1000, 3.933, 4.194, 6.529, 4.964),
        (2000, 4.327, 4.545, 7.265, 6.216),
        (3000, 4.452, 4.808, 7.491, 6.839),
    };

    [Fact]
    public void CpOfEachSpeciesMatchesJanafsTabulatedValues()
    {
        foreach (var row in Janaf)
        {
            Assert.InRange(CombustionGas.CpPerR(CombustionGas.SpeciesName.N2, row.T), row.N2 - 0.02, row.N2 + 0.02);
            Assert.InRange(CombustionGas.CpPerR(CombustionGas.SpeciesName.O2, row.T), row.O2 - 0.02, row.O2 + 0.02);
            Assert.InRange(CombustionGas.CpPerR(CombustionGas.SpeciesName.CO2, row.T), row.CO2 - 0.02, row.CO2 + 0.02);
            Assert.InRange(CombustionGas.CpPerR(CombustionGas.SpeciesName.H2O, row.T), row.H2O - 0.02, row.H2O + 0.02);
        }
    }

    [Fact]
    public void TheTwoPolynomialRangesMeetAtOneThousandKelvin()
    {
        foreach (var s in new[] { CombustionGas.SpeciesName.N2, CombustionGas.SpeciesName.O2,
                                  CombustionGas.SpeciesName.CO2, CombustionGas.SpeciesName.H2O,
                                  CombustionGas.SpeciesName.C8H18 })
        {
            double below = CombustionGas.CpPerR(s, 999.999);
            double above = CombustionGas.CpPerR(s, 1000.001);
            Assert.InRange(Math.Abs(below - above), 0, 0.01);
        }
    }

    [Fact]
    public void CombustionEfficiencyFollowsHeywoodsFigureAtStoichiometricAndRich()
    {
        Assert.Equal(0.98, CombustionGas.CombustionEfficiency(0.80), 6);
        Assert.Equal(0.98, CombustionGas.CombustionEfficiency(1.00), 6);
        Assert.Equal(0.84, CombustionGas.CombustionEfficiency(1.20), 6);
        Assert.Equal(0.50, CombustionGas.CombustionEfficiency(1.60), 6);
    }

    [Fact]
    public void FuelMassAndHeatingValueAreTheSourcesForOneKilogramOfCharge()
    {
        Assert.Equal(44.0e6, CombustionGas.LowerHeatingValue(FuelType.Petrol), 0);
        Assert.Equal(42.5e6, CombustionGas.LowerHeatingValue(FuelType.Diesel), 0);
        Assert.Equal(14.6, CombustionGas.StoichiometricAfr(FuelType.Petrol), 6);
        Assert.Equal(1.0, CombustionGas.TrappedFuelKg(15.6, FuelType.Petrol, 1.0), 9);
        Assert.Equal(0.5, CombustionGas.TrappedFuelKg(15.5, FuelType.Diesel, 0.5), 9);
    }

    [Fact]
    public void EnergyAndTemperatureAreInverse()
    {
        foreach (double b in new[] { 0.0, 0.4, 1.0 })
        {
            double u = CombustionGas.InternalEnergy(1800.0, FuelType.Petrol, 1.0, b);
            double t = CombustionGas.Temperature(u, 1000.0, FuelType.Petrol, 1.0, b);
            Assert.InRange(t, 1799.5, 1800.5);
        }
    }

    [Fact]
    public void BothGasesAreAboveTheModelsConstantCpAtFullLoadTemperatures()
    {
        // The model's constant cp is 1.16 kJ/kg K; the stage 1 clamp was its symptom.
        Assert.True(CombustionGas.Cp(2500.0, FuelType.Petrol, 1.0, 1.0) > 1160.0);
        Assert.True(CombustionGas.Cp(2500.0, FuelType.Petrol, 1.0, 0.0) > 1160.0);
    }

    [Fact]
    public void LeverOffLeavesTheFittedScaleAndTheConstantCvCylinderExactly()
    {
        var profile = EngineProfile.Inline4Economy;
        // On in the game since 2026-12-01, with the friction from the parts the scale is calibrated against; stage 1's
        // scale is the fitted engine, every approved lever off.
        var engine = new EngineSynth(profile, 44100, 7) { Lab = Fitted() };
        Assert.False(engine.HeatFromFuelOn);
        // Stage 1's i4_economy scale at the stock parts (docs/ENGINE_TUNE.md Table 1).
        Assert.Equal(1.03f, engine.HeatScaleCalibrated, 2);
        Assert.Equal(engine.HeatScaleCalibrated, engine.HeatScaleInUse);

        engine.Lab = new LabLevers { HeatFromFuel = true };
        Assert.True(engine.HeatFromFuelOn);
        Assert.Equal(1f, engine.HeatScaleInUse);

        engine.Lab = Fitted();
        Assert.False(engine.HeatFromFuelOn);
        Assert.Equal(1.03f, engine.HeatScaleCalibrated, 2);
        Assert.Equal(engine.HeatScaleCalibrated, engine.HeatScaleInUse);
    }

    [Fact]
    public void TheLeverIsOnInTheGame() => Assert.True(new LabLevers().HeatFromFuel);

    /// <summary>The fitted engine the approved levers replaced: all ten off.</summary>
    private static LabLevers Fitted() => new()
    {
        BurntGasBalance = false, FrictionFromParts = false, HeatFromFuel = false, VirtualDyno = false, FuelCut = false,
        Accessories = false, SparkReserve = false, FlameLaw = false, TurbulentFlame = false, Starter = false, WallHeat = false,
    };
}
