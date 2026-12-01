namespace OpenFPS.Sound.Core.Engine;

/// <summary>
/// The virtual dyno of docs/ENGINE_TUNE.md stage 4: the calibration procedure a real engine's computer is
/// given on a dyno, run on the model's own closed cycle. Spark is swept for the minimum advance that gives
/// the best torque (MBT); the advance is pulled back where the end gas's Livengood-Wu integral reaches one;
/// the mixture is set to the target for the load. The maps are built per engine and cached, and the engine
/// reads them in place of the spark law when <see cref="LabLevers.VirtualDyno"/> is on.
///
/// Sources: MBT is the minimum spark advance for best torque and, at optimum, half the charge is burned about
/// 10 degrees after top dead centre and the peak pressure arrives about 16 degrees after it (Heywood, Internal
/// Combustion Engine Fundamentals, 1988, section 9.1 p. 375; section 1.5 p. 19). The knock limit is Livengood
/// and Wu's integral reaching one (Khan, "Chemical kinetics modelling of combustion processes in SI engines",
/// Leeds PhD 2014, eq. 1.7 p. 13) with Douaud and Eyzat's induction time (the same thesis, eq. 1.6 p. 13;
/// Douaud and Eyzat, SAE 780080, 1978). The mixture is stoichiometric at part load (closed-loop, three-way
/// catalyst) and enriched to a fuel/air equivalence ratio of about 1.1 at wide-open throttle for maximum power
/// (Heywood section 7.2 p. 281). Idle air is a controller's, holding the preset's idle speed (Yildiz, Yanakiev,
/// Kolmanovsky and Annaswamy, "Spark Ignition Engine Idle Speed Control", IEEE TCST, pp. 1-5). The fuel is
/// 95 RON, the minimum research octane number of marketed European unleaded petrol (BS EN 228:2021, table 1).
/// </summary>
public static class VirtualDyno
{
    /// <summary>The fuel's research octane number: 95 RON, the minimum for European unleaded petrol
    /// (BS EN 228:2021, table 1). Douaud and Eyzat's correlation is fitted for octane numbers 80 to 100.</summary>
    public const double PetrolRon = 95.0;

    /// <summary>The full-load fuel/air equivalence ratio: rich of stoichiometric, about 1.1 at the maximum
    /// bmep point (Heywood 1988, section 7.2 p. 281).</summary>
    public const double FullLoadPhi = 1.1;

    /// <summary>Where the full-load enrichment starts, as the model's 0..1 load: below it the closed-loop
    /// engine holds stoichiometric (Heywood p. 281).</summary>
    public const double EnrichmentStartLoad = 0.7;

    /// <summary>The unburned charge's ratio of specific heats for the end-gas compression: the cylinder's own
    /// gamma in the model (EngineSynth), not a fitted value.</summary>
    public const double EndGasGamma = 1.33;

    /// <summary>The lowest spark advance the dyno will choose, degrees before top dead centre. A calibrated
    /// engine's full-load knock limit can reach top dead centre or a little after it; the sweep stops here.</summary>
    public const double MinAdvance = 0.0;

    /// <summary>The most advance the dyno will choose, degrees before top dead centre.</summary>
    public const double MaxAdvance = 50.0;

    /// <summary>The mixture target at a load: stoichiometric at part load, enriched to
    /// <see cref="FullLoadPhi"/> as wide-open throttle is approached (Heywood p. 281).</summary>
    public static double PhiForLoad(double load)
    {
        double x = Math.Clamp((load - EnrichmentStartLoad) / (1.0 - EnrichmentStartLoad), 0.0, 1.0);
        return 1.0 + (FullLoadPhi - 1.0) * x;
    }

    /// <summary>
    /// Douaud and Eyzat's induction time, milliseconds, at an absolute pressure in atmospheres and an end-gas
    /// temperature in kelvin (Khan 2014, eq. 1.6 p. 13; Douaud and Eyzat, SAE 780080, 1978). The published
    /// correlation is used as printed, with no fitted multiplier.
    /// </summary>
    public static double InductionTimeMs(double pressureAtm, double kelvin, double octaneRon = PetrolRon)
    {
        double p = Math.Max(1e-3, pressureAtm), t = Math.Max(200.0, kelvin), on = Math.Max(1.0, octaneRon);
        return 17.68 * Math.Pow(on / 100.0, 3.402) * Math.Pow(p, -1.7) * Math.Exp(3800.0 / t);
    }

    /// <summary>
    /// The Livengood-Wu integral over a crank-angle history: every step's time over the induction time at
    /// that step's pressure and end-gas temperature, added; autoignition is when it reaches one (Khan 2014,
    /// eq. 1.7 p. 13). <paramref name="rpm"/> turns crank degrees into milliseconds, and each history step
    /// is that many crank degrees.
    /// </summary>
    public static double KnockIntegral(IReadOnlyList<(double PressureAtm, double Kelvin)> history, double rpm,
                                       double crankStepDegrees, double octaneRon = PetrolRon)
    {
        if (rpm <= 0.0 || crankStepDegrees <= 0.0) return 0.0;
        double dtMs = crankStepDegrees * 1000.0 / (6.0 * rpm);
        double integral = 0.0;
        for (int i = 0; i < history.Count; i++)
            integral += dtMs / InductionTimeMs(history[i].PressureAtm, history[i].Kelvin, octaneRon);
        return integral;
    }

    /// <summary>
    /// The advance for best torque: the maximum of a torque curve over an advance range. A coarse scan
    /// brackets the rising and falling sides, then a golden-section search refines the peak to
    /// <paramref name="toleranceDegrees"/>; a curve that is monotone takes the end it favours.
    /// </summary>
    public static double BestAdvance(Func<double, double> torque, double lowAdvance, double highAdvance,
                                     double toleranceDegrees = 0.1)
    {
        if (highAdvance < lowAdvance) (lowAdvance, highAdvance) = (highAdvance, lowAdvance);
        const int Coarse = 10;
        double best = lowAdvance, bestTorque = torque(lowAdvance);
        int bestIndex = 0;
        var grid = new double[Coarse + 1];
        var values = new double[Coarse + 1];
        for (int i = 0; i <= Coarse; i++)
        {
            grid[i] = lowAdvance + (highAdvance - lowAdvance) * i / Coarse;
            values[i] = torque(grid[i]);
            if (values[i] > bestTorque) { bestTorque = values[i]; best = grid[i]; bestIndex = i; }
        }
        if (bestIndex == 0 || bestIndex == Coarse) return best;
        double a = grid[bestIndex - 1], b = grid[bestIndex + 1];
        const double Golden = 0.6180339887498949;
        double c = b - Golden * (b - a), d = a + Golden * (b - a);
        double fc = torque(c), fd = torque(d);
        for (int i = 0; i < 80 && b - a > toleranceDegrees; i++)
        {
            if (fc > fd)
            {
                b = d; d = c; fd = fc;
                c = b - Golden * (b - a); fc = torque(c);
            }
            else
            {
                a = c; c = d; fc = fd;
                d = a + Golden * (b - a); fd = torque(d);
            }
        }
        return 0.5 * (a + b);
    }

    /// <summary>
    /// The largest advance whose knock integral does not reach one, by bisection, given an integral that
    /// rises with advance. With the integral below one at the most advanced point the advance is kept; with
    /// it already at one at the least advanced the least advanced is returned.
    /// </summary>
    public static double LargestAdvanceWithoutKnock(Func<double, double> integral, double lowAdvance,
                                                     double highAdvance, double limit = 1.0,
                                                     double toleranceDegrees = 0.1)
    {
        if (highAdvance < lowAdvance) (lowAdvance, highAdvance) = (highAdvance, lowAdvance);
        if (integral(highAdvance) <= limit) return highAdvance;
        if (integral(lowAdvance) > limit) return lowAdvance;
        for (int i = 0; i < 80 && highAdvance - lowAdvance > toleranceDegrees; i++)
        {
            double mid = 0.5 * (lowAdvance + highAdvance);
            if (integral(mid) <= limit) lowAdvance = mid;
            else highAdvance = mid;
        }
        return lowAdvance;
    }
}

/// <summary>
/// One engine's dyno maps: the spark advance (degrees before top dead centre) and the petrol fuel/air
/// equivalence ratio over speed and load, with the idle manifold pressure the controller's air was sized at.
/// Built once and read only; the engine interpolates it where the spark law used to be
/// (<see cref="LabLevers.VirtualDyno"/>). The grid is reported by the lab's `--load-sweep ... dyno`.
/// </summary>
public sealed class DynoMap
{
    public readonly record struct Cell(float Rpm, float Load, float SparkBtdc, float Phi, double KnockIntegral, bool KnockLimited);

    private readonly float[] _rpms, _loads;
    private readonly float[,] _spark, _phi;
    private readonly double[,] _knock;
    private readonly bool[,] _limited;
    private readonly Cell[] _cells;

    public DynoMap(float[] rpms, float[] loads, float[,] spark, float[,] phi, double[,] knock, bool[,] limited,
                   float idleMapBar, int buildNumber)
    {
        _rpms = rpms; _loads = loads; _spark = spark; _phi = phi; _knock = knock; _limited = limited;
        IdleMapBar = idleMapBar; BuildNumber = buildNumber;
        var cells = new List<Cell>(rpms.Length * loads.Length);
        for (int r = 0; r < rpms.Length; r++)
            for (int l = 0; l < loads.Length; l++)
                cells.Add(new Cell(rpms[r], loads[l], spark[r, l], phi[r, l], knock[r, l], limited[r, l]));
        _cells = cells.ToArray();
    }

    /// <summary>The idle manifold pressure the dyno's idle-air solve found, bar absolute.</summary>
    public float IdleMapBar { get; }
    /// <summary>The build's number in this process, for the tests' cache check.</summary>
    public int BuildNumber { get; }
    public IReadOnlyList<float> Rpms => _rpms;
    public IReadOnlyList<float> Loads => _loads;
    public IReadOnlyList<Cell> Cells => _cells;

    /// <summary>The spark advance at a speed and load, degrees before top dead centre, bilinear on the map.</summary>
    public float SparkBtdc(float rpm, float load)
    {
        Map(rpm, load, out int r0, out int r1, out float fr, out int l0, out int l1, out float fl);
        float a = _spark[r0, l0] + (_spark[r0, l1] - _spark[r0, l0]) * fl;
        float b = _spark[r1, l0] + (_spark[r1, l1] - _spark[r1, l0]) * fl;
        return a + (b - a) * fr;
    }

    /// <summary>The petrol equivalence ratio target at a speed and load.</summary>
    public float PhiAt(float rpm, float load)
    {
        Map(rpm, load, out int r0, out int r1, out float fr, out int l0, out int l1, out float fl);
        float a = _phi[r0, l0] + (_phi[r0, l1] - _phi[r0, l0]) * fl;
        float b = _phi[r1, l0] + (_phi[r1, l1] - _phi[r1, l0]) * fl;
        return a + (b - a) * fr;
    }

    /// <summary>Whether the nearest grid point was pulled back by knock (for reading and the lab).</summary>
    public bool KnockLimitedAt(float rpm, float load)
    {
        Map(rpm, load, out int r0, out _, out float fr, out int l0, out _, out float fl);
        int r = fr < 0.5f ? r0 : Math.Min(r0 + 1, _rpms.Length - 1);
        int l = fl < 0.5f ? l0 : Math.Min(l0 + 1, _loads.Length - 1);
        return _limited[r, l];
    }

    private void Map(float rpm, float load, out int r0, out int r1, out float fr, out int l0, out int l1, out float fl)
    {
        rpm = Math.Clamp(rpm, _rpms[0], _rpms[^1]);
        load = Math.Clamp(load, _loads[0], _loads[^1]);
        r0 = 0;
        while (r0 < _rpms.Length - 2 && rpm > _rpms[r0 + 1]) r0++;
        r1 = Math.Min(r0 + 1, _rpms.Length - 1);
        fr = r1 == r0 ? 0f : (rpm - _rpms[r0]) / (_rpms[r1] - _rpms[r0]);
        l0 = 0;
        while (l0 < _loads.Length - 2 && load > _loads[l0 + 1]) l0++;
        l1 = Math.Min(l0 + 1, _loads.Length - 1);
        fl = l1 == l0 ? 0f : (load - _loads[l0]) / (_loads[l1] - _loads[l0]);
    }
}
