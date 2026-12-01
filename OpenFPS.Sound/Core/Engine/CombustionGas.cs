namespace OpenFPS.Sound.Core.Engine;

/// <summary>
/// The heat a trapped charge releases and the specific heats of the gas that carries it, from the fuel rather
/// than a fitted scale (docs/ENGINE_TUNE.md stage 3). Heat is the trapped fuel's lower heating value times the
/// combustion efficiency at the charge's equivalence ratio; the unburned and burned gas specific heats are the
/// NASA seven-coefficient polynomials for N2, O2, CO2, H2O and iso-octane vapour, mixed by mass.
///
/// Fuel data: gasoline's lower heating value is 44 MJ/kg and its stoichiometric air/fuel ratio 14.6 (Heywood,
/// Internal Combustion Engine Fundamentals, 1988, Problem 9.1 table p. 478 and section 7.2 p. 281); diesel's
/// lower heating value is 42.5 MJ/kg (Heywood, Problem 5.4 p. 190) and its stoichiometric ratio 14.5 (the same
/// reaction arithmetic). The combustion efficiency is read from Heywood's Fig. 3-9, p. 82, the spark-ignition
/// points: lean is 95 to 98 per cent, and it falls as the mixture becomes richer (section 3.5.5 pp. 81-83).
///
/// Gas properties: the NASA7 coefficients of Gordon and McBride, NASA RP-1311 and NASA TM-4513, Table II
/// pp. 10-73; the coefficients are the public NASA thermodynamic database (the Caltech SDT nasa_gas.yaml
/// transcription of that table). The low range is 200 to 1000 K and the high 1000 to 6000 K. The gas constant
/// is held at the model's 288 J/kg K, so cp and cv differ by R exactly as the cylinder's pressure law assumes;
/// the fuel is iso-octane C8H18 and air is 0.79 N2 and 0.21 O2 by volume (Heywood p. 68).
/// </summary>
public static class CombustionGas
{
    /// <summary>The cylinder's gas constant, J/kg K: the model's burnt petrol-air and air share it.</summary>
    public const double R = 288.0;

    /// <summary>Gasoline's lower heating value, J/kg (Heywood 1988, Problem 9.1 table p. 478).</summary>
    public const double PetrolLhv = 44.0e6;

    /// <summary>Diesel's lower heating value, J/kg (Heywood 1988, Problem 5.4 p. 190).</summary>
    public const double DieselLhv = 42.5e6;

    /// <summary>Gasoline's stoichiometric air/fuel ratio (Heywood 1988, section 7.2 p. 281).</summary>
    public const double PetrolAfr = 14.6;

    /// <summary>Diesel's stoichiometric air/fuel ratio, from the same C/H reaction arithmetic.</summary>
    public const double DieselAfr = 14.5;

    private const double UniversalGasConstant = 8314.462618; // J/kmol K

    private readonly record struct Species(double MolarMass, double[] Low, double[] High);

    // NASA7 coefficients a1..a7, Table II of NASA TM-4513, in the order the NASA program prints them
    // (cp/R = a1 + a2 T + ... + a5 T^4; the sensible energy uses a1..a5 only).
    private static readonly Species N2 = new(28.01348,
        new[] { 3.53100528, -1.23660987e-04, -5.02999437e-07, 2.43530612e-09, -1.40881235e-12, -1046.97628, 2.96747468 },
        new[] { 2.95257626, 1.39690057e-03, -4.92631691e-07, 7.86010367e-11, -4.60755321e-15, -923.948645, 5.87189252 });
    private static readonly Species O2 = new(31.99880,
        new[] { 3.78245636, -2.99673415e-03, 9.847302e-06, -9.68129508e-09, 3.24372836e-12, -1063.94356, 3.65767573 },
        new[] { 3.66096083, 6.56365523e-04, -1.41149485e-07, 2.05797658e-11, -1.29913248e-15, -1215.97725, 3.41536184 });
    private static readonly Species CO2 = new(44.00980,
        new[] { 2.35677352, 8.98459677e-03, -7.12356269e-06, 2.45919022e-09, -1.43699548e-13, -4.83719697e+04, 9.90105222 },
        new[] { 4.63659493, 2.74131991e-03, -9.95828531e-07, 1.60373011e-10, -9.16103468e-15, -4.90249341e+04, -1.93534855 });
    private static readonly Species H2O = new(18.01528,
        new[] { 4.19864056, -2.0364341e-03, 6.52040211e-06, -5.48797062e-09, 1.77197817e-12, -3.02937267e+04, -0.849032208 },
        new[] { 2.67703787, 2.97318329e-03, -7.7376969e-07, 9.44336689e-11, -4.26900959e-15, -2.98858938e+04, 6.88255571 });
    private static readonly Species C8H18 = new(114.23092,
        new[] { 0.815737338, 0.0732643959, 1.78300688e-05, -6.9358962e-08, 3.21629382e-11, -3.04772862e+04, 24.1509994 },
        new[] { 15.9899273, 0.055318479, -1.95267072e-05, 3.11779172e-09, -1.85312577e-13, -3.58757973e+04, -60.1161414 });

    // The mass fractions of dry air: 0.79 N2 and 0.21 O2 by volume (Heywood 1988, p. 68).
    private const double AirNitrogen = 0.79 * 28.01348;
    private const double AirOxygen = 0.21 * 31.99880;
    private const double AirMass = AirNitrogen + AirOxygen;

    /// <summary>The lower heating value of the fuel a preset burns, J/kg.</summary>
    public static double LowerHeatingValue(FuelType fuel) => fuel == FuelType.Diesel ? DieselLhv : PetrolLhv;

    /// <summary>The stoichiometric air/fuel ratio of the fuel a preset burns.</summary>
    public static double StoichiometricAfr(FuelType fuel) => fuel == FuelType.Diesel ? DieselAfr : PetrolAfr;

    /// <summary>The trapped fuel mass in a fresh charge, kg: the charge at the stoichiometric ratio, scaled by
    /// the fuel the engine's metering gives (a diesel's pedal; a petrol engine's is 1).</summary>
    public static double TrappedFuelKg(double freshChargeKg, FuelType fuel, double fuelFraction)
        => Math.Max(0.0, freshChargeKg) / (1.0 + StoichiometricAfr(fuel)) * Math.Clamp(fuelFraction, 0.0, 1.0);

    /// <summary>The fuel mass in a fresh charge at a fuel/air equivalence ratio: F = fresh phi / (AFR + phi),
    /// which is <see cref="TrappedFuelKg"/> at phi 1 and can go rich, for the dyno's full-load enrichment
    /// (docs/ENGINE_TUNE.md stage 4).</summary>
    public static double TrappedFuelKgAtPhi(double freshChargeKg, FuelType fuel, double phi)
        => Math.Max(0.0, freshChargeKg) * Math.Max(0.0, phi) / (StoichiometricAfr(fuel) + Math.Max(0.0, phi));

    /// <summary>Combustion efficiency at a fuel/air equivalence ratio: the spark-ignition points of Heywood
    /// Fig. 3-9 p. 82, joined linearly. Lean is 95 to 98 per cent; rich falls as oxygen runs short.</summary>
    public static double CombustionEfficiency(double equivalenceRatio)
    {
        double p = Math.Max(0.0, equivalenceRatio);
        // Points read from Fig. 3-9 (spark-ignition diamonds): 0.60 0.95, 0.70 0.97, 0.80 0.98,
        // 0.90 0.98, 1.00 0.98, 1.05 0.96, 1.10 0.93, 1.15 0.89, 1.20 0.84, 1.25 0.78, 1.30 0.73,
        // 1.40 0.63, 1.50 0.56, 1.60 0.50. Diesels always run lean and sit near 98 per cent (p. 82).
        if (p <= 0.60) return 0.95;
        if (p <= 0.70) return Lerp(0.95, 0.97, (p - 0.60) / 0.10);
        if (p <= 0.80) return Lerp(0.97, 0.98, (p - 0.70) / 0.10);
        if (p <= 1.00) return 0.98;
        if (p <= 1.05) return Lerp(0.98, 0.96, (p - 1.00) / 0.05);
        if (p <= 1.10) return Lerp(0.96, 0.93, (p - 1.05) / 0.05);
        if (p <= 1.15) return Lerp(0.93, 0.89, (p - 1.10) / 0.05);
        if (p <= 1.20) return Lerp(0.89, 0.84, (p - 1.15) / 0.05);
        if (p <= 1.25) return Lerp(0.84, 0.78, (p - 1.20) / 0.05);
        if (p <= 1.30) return Lerp(0.78, 0.73, (p - 1.25) / 0.05);
        if (p <= 1.40) return Lerp(0.73, 0.63, (p - 1.30) / 0.10);
        if (p <= 1.50) return Lerp(0.63, 0.56, (p - 1.40) / 0.10);
        if (p <= 1.60) return Lerp(0.56, 0.50, (p - 1.50) / 0.10);
        return 0.50;
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * Math.Clamp(t, 0.0, 1.0);

    /// <summary>Specific heat at constant pressure of the charge at a temperature, J/kg K. The charge is the
    /// unburned air and fuel vapour and the burned products, mixed by mass; an equivalence ratio above one is
    /// held at one for the products, the excess fuel being the unburned part the efficiency already takes.</summary>
    public static double Cp(double kelvin, FuelType fuel, double equivalenceRatio, double burntFraction)
    {
        double b = Math.Clamp(burntFraction, 0.0, 1.0);
        double t = Math.Clamp(kelvin, 200.0, 6000.0);
        double unburned = CpUnburned(t, fuel, equivalenceRatio);
        if (b <= 0.0) return unburned;
        double burned = CpBurned(t, equivalenceRatio);
        return unburned + (burned - unburned) * b;
    }

    /// <summary>Specific heat at constant volume, J/kg K: cp less the model's gas constant.</summary>
    public static double Cv(double kelvin, FuelType fuel, double equivalenceRatio, double burntFraction)
        => Cp(kelvin, fuel, equivalenceRatio, burntFraction) - R;

    /// <summary>Sensible internal energy above 0 K, J/kg, for the charge at a temperature.</summary>
    public static double InternalEnergy(double kelvin, FuelType fuel, double equivalenceRatio, double burntFraction)
    {
        double b = Math.Clamp(burntFraction, 0.0, 1.0);
        double t = Math.Clamp(kelvin, 200.0, 6000.0);
        double unburned = EnergyUnburned(t, fuel, equivalenceRatio);
        if (b <= 0.0) return unburned;
        double burned = EnergyBurned(t, equivalenceRatio);
        return unburned + (burned - unburned) * b;
    }

    /// <summary>Sensible enthalpy above 0 K, J/kg: internal energy plus R T.</summary>
    public static double Enthalpy(double kelvin, FuelType fuel, double equivalenceRatio, double burntFraction)
        => InternalEnergy(kelvin, fuel, equivalenceRatio, burntFraction) + R * kelvin;

    /// <summary>The temperature whose sensible internal energy is a value, K. Newton from the last temperature,
    /// five steps; the cylinder clamps the answer afterwards.</summary>
    public static double Temperature(double internalEnergy, double guessKelvin, FuelType fuel, double equivalenceRatio, double burntFraction)
    {
        double t = Math.Clamp(guessKelvin, 200.0, 3200.0);
        for (int i = 0; i < 5; i++)
        {
            double f = InternalEnergy(t, fuel, equivalenceRatio, burntFraction) - internalEnergy;
            double cv = Cv(t, fuel, equivalenceRatio, burntFraction);
            if (Math.Abs(f) <= 1.0 + 1e-6 * Math.Abs(internalEnergy)) break;
            t -= f / Math.Max(1.0, cv);
            if (t < 150.0) t = 150.0;
            else if (t > 3400.0) t = 3400.0;
        }
        return t;
    }

    private static double CpUnburned(double t, FuelType fuel, double phi)
    {
        double f = FuelMassFraction(fuel, phi);
        double air = 1.0 - f;
        return air * (AirNitrogen / AirMass * CpSpecies(N2, t) + AirOxygen / AirMass * CpSpecies(O2, t))
            + f * CpSpecies(C8H18, t);
    }

    private static double CpBurned(double t, double phi)
    {
        Products(phi, out double mass, out double yN2, out double yO2, out double yCO2, out double yH2O);
        return yN2 * CpSpecies(N2, t) + yO2 * CpSpecies(O2, t)
            + yCO2 * CpSpecies(CO2, t) + yH2O * CpSpecies(H2O, t);
    }

    private static double EnergyUnburned(double t, FuelType fuel, double phi)
    {
        double f = FuelMassFraction(fuel, phi);
        double air = 1.0 - f;
        return air * (AirNitrogen / AirMass * EnergySpecies(N2, t) + AirOxygen / AirMass * EnergySpecies(O2, t))
            + f * EnergySpecies(C8H18, t);
    }

    private static double EnergyBurned(double t, double phi)
    {
        Products(phi, out double mass, out double yN2, out double yO2, out double yCO2, out double yH2O);
        return yN2 * EnergySpecies(N2, t) + yO2 * EnergySpecies(O2, t)
            + yCO2 * EnergySpecies(CO2, t) + yH2O * EnergySpecies(H2O, t);
    }

    private static double FuelMassFraction(FuelType fuel, double phi)
    {
        double far = Math.Max(0.0, phi) / StoichiometricAfr(fuel);
        return far / (1.0 + far);
    }

    /// <summary>The complete-combustion products of one mole of iso-octane per unit mass: mass and the mass
    /// fractions of N2, O2 (lean only), CO2 and H2O. Rich mixtures use the stoichiometric products.</summary>
    private static void Products(double phi, out double mass, out double yN2, out double yO2, out double yCO2, out double yH2O)
    {
        double p = Math.Clamp(phi, 1e-3, 1.0);
        double stoichO2 = 8.0 + 18.0 / 4.0;
        double o2 = stoichO2 / p;
        double n2 = 3.76 * o2;
        double co2 = 8.0;
        double h2o = 9.0;
        double excessO2 = Math.Max(0.0, o2 - stoichO2);
        double mN2 = n2 * N2.MolarMass, mO2 = excessO2 * O2.MolarMass;
        double mCO2 = co2 * CO2.MolarMass, mH2O = h2o * H2O.MolarMass;
        mass = mN2 + mO2 + mCO2 + mH2O;
        yN2 = mN2 / mass; yO2 = mO2 / mass; yCO2 = mCO2 / mass; yH2O = mH2O / mass;
    }

    /// <summary>The five species the law mixes, for the tests that check the polynomials against the source.</summary>
    public enum SpeciesName { N2, O2, CO2, H2O, C8H18 }

    /// <summary>The NASA polynomial's cp/R for one species at a temperature, for the tests.</summary>
    public static double CpPerR(SpeciesName name, double kelvin)
    {
        Species s = name switch
        {
            SpeciesName.N2 => N2,
            SpeciesName.O2 => O2,
            SpeciesName.CO2 => CO2,
            SpeciesName.H2O => H2O,
            _ => C8H18,
        };
        return CpOverR(s, Math.Clamp(kelvin, 200.0, 6000.0));
    }

    private static double CpSpecies(in Species s, double t)
        => CpOverR(s, t) * UniversalGasConstant / s.MolarMass;

    private static double EnergySpecies(in Species s, double t)
    {
        double[] a = t < 1000.0 ? s.Low : s.High;
        double hOverR = t * (a[0] + t * (a[1] * 0.5 + t * (a[2] / 3.0 + t * (a[3] * 0.25 + t * a[4] * 0.2))));
        double uOverR = hOverR - t;
        return uOverR * UniversalGasConstant / s.MolarMass;
    }

    private static double CpOverR(in Species s, double t)
    {
        double[] a = t < 1000.0 ? s.Low : s.High;
        return a[0] + t * (a[1] + t * (a[2] + t * (a[3] + t * a[4])));
    }
}
