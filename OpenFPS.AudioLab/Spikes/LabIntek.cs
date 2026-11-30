using OpenFPS.Sound;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// intek_zero, intek_prod, intek_int, intek_max: the Briggs and Stratton Intek 110600 single of B. P. Albert's Wisconsin thesis (2004), "Residual gas
/// effects on combustion in an air-cooled utility engine" (minds.wisc.edu), on its four cam timings, so the model's residual and burn
/// variation can be checked against what that engine measured (docs/EXHAUST_CARDS.md section 29). Lab only; no game preset changes.
/// From the thesis: bore 68.26 mm, stroke 46.00 mm, rod 88.57 mm, compression 7.0 (Table 3.1); the four cams' events at 0.254 mm lift
/// (Table 4.2) and peak lifts of 5.8 mm exhaust and 6.1 mm intake (Fig. 4.1); exhaust into a surge tank held at 1 bar, so no silencer.
/// Both valves 23.4 mm: the one seat diameter that gives Table 4.2's overlap factors (0.11, 3.66, 12.31, 27.26 deg/m) from the
/// lift curves of Fig. 4.1 between the 0.254 mm events, to within 4 % on each cam. The rest is the mower single's (a 163 cc OHV
/// engine of the same class): ports, runner, friction.
/// The volume between throttle and valve is the thesis's own: it puts the small engine's throttle "as close as 10 cm" from the valve and
/// says that small volume "negates some of the potential for exhaust to backflow". The mower's 6 cm runner of 20 mm bore takes 6 of the
/// 10 cm, so the plenum is the other 4 cm of the same bore, 12.6 cc. The mower's 0.15 L plenum put the residual 1.5 times the measured
/// at low load: a large volume stays near manifold pressure through the overlap, so more exhaust flows back into it.
/// Mapping: the model's lobe is seat to seat, lift = max * cos^2(pi/2 * u)^(0.6 + 2 ramp); with the preset ramp of 0.25 the seat
/// duration is the tabulated 0.254 mm duration over the u at which lift falls to 0.254 mm, and the centre is the events' midpoint.
/// The thesis's intermediate and max lobes are two halves with a dip at the top; one symmetric lobe of the same events is the nearest
/// the model's single lobe comes. The idle bypass is sized near zero, and residualcard sets each run's IdleRpm to its own speed so
/// the governor neither adds air nor trims spark on the dyno.
/// </summary>
public static class LabIntek
{
    private const float ExhaustLiftMm = 5.8f, IntakeLiftMm = 6.1f, RefLiftMm = 0.254f, Ramp = 0.25f, SeatMm = 23.4f;
    private const float ThrottleToValveMetres = 0.10f;

    // Case: IVO, IVC, EVO, EVC, crank degrees after firing TDC (Table 4.2).
    private static readonly Dictionary<string, (float Ivo, float Ivc, float Evo, float Evc)> Cases = new()
    {
        ["intek_zero"] = (358f, 629f, 79f, 361f),
        ["intek_prod"] = (335f, 602f, 106f, 385f),
        ["intek_int"] = (311f, 602f, 106f, 406f),
        ["intek_max"] = (297f, 602f, 106f, 425f),
    };

    /// <summary>One measured case of the thesis's appendix (HMS fuel system, production spark): speed, load, the fresh mixture per cycle
    /// (m_air + m_fuel), the measured residual, COV of IMEP in percent, mean intake pressure in bar, and IMEP in bar.</summary>
    public sealed record Measured(string Name, float Rpm, int LoadPct, float MixtureMg, float Residual, float CovPct, float MapBar, float ImepBar);

    /// <summary>The part-load cases of the thesis's appendix tables for the four cams.</summary>
    public static readonly Measured[] MeasuredCases =
    [
        new("intek_zero", 3060f, 25, 92.7f, 0.136f, 4.2f, 0.480f, 2.77f),   // case 11
        new("intek_zero", 3060f, 10, 77.5f, 0.155f, 9.4f, 0.392f, 1.91f),   // case 12
        new("intek_zero", 1750f, 25, 92.3f, 0.161f, 4.1f, 0.443f, 2.63f),   // case 13
        new("intek_zero", 1750f, 10, 72.1f, 0.208f, 9.7f, 0.341f, 1.71f),   // case 14
        new("intek_zero", 1200f, 25, 99.4f, 0.184f, 2.2f, 0.459f, 2.37f),   // case 15
        new("intek_zero", 1200f, 10, 75.8f, 0.227f, 8.0f, 0.325f, 1.32f),   // case 16
        new("intek_prod", 3060f, 25, 90.3f, 0.135f, 6.6f, 0.458f, 2.74f),   // case 46
        new("intek_prod", 3060f, 10, 76.4f, 0.160f, 11.9f, 0.389f, 1.85f),   // case 47
        new("intek_prod", 1750f, 25, 89.1f, 0.174f, 4.1f, 0.426f, 2.57f),   // case 48
        new("intek_prod", 1750f, 10, 72.3f, 0.214f, 10.6f, 0.338f, 1.53f),   // case 49
        new("intek_prod", 1200f, 25, 94.5f, 0.195f, 3.1f, 0.422f, 2.46f),   // case 50
        new("intek_prod", 1200f, 10, 76.5f, 0.251f, 10.8f, 0.335f, 1.40f),   // case 51
        new("intek_int", 3060f, 25, 87.6f, 0.149f, 6.1f, 0.463f, 2.74f),   // case 81
        new("intek_int", 3060f, 10, 75.8f, 0.173f, 14.7f, 0.405f, 1.67f),   // case 82
        new("intek_int", 1750f, 25, 90.0f, 0.212f, 5.5f, 0.478f, 2.51f),   // case 83
        new("intek_int", 1750f, 10, 73.9f, 0.249f, 17.1f, 0.395f, 1.38f),   // case 84
        new("intek_int", 1200f, 25, 94.3f, 0.244f, 5.8f, 0.477f, 2.33f),   // case 85
        new("intek_int", 1200f, 10, 81.5f, 0.280f, 19.9f, 0.416f, 1.30f),   // case 86
        new("intek_max", 3060f, 25, 92.0f, 0.182f, 9.6f, 0.535f, 2.73f),   // case 116
        new("intek_max", 3060f, 10, 77.1f, 0.232f, 18.7f, 0.458f, 1.73f),   // case 117
        new("intek_max", 1750f, 25, 92.9f, 0.298f, 10.6f, 0.551f, 2.47f),   // case 118
        new("intek_max", 1750f, 10, 80.0f, 0.331f, 20.1f, 0.489f, 1.49f),   // case 119
        new("intek_max", 1200f, 25, 98.6f, 0.314f, 10.9f, 0.557f, 2.31f),   // case 120
        new("intek_max", 1200f, 10, 87.3f, 0.345f, 43.9f, 0.504f, 1.05f),   // case 121
    ];

    /// <summary>Called once from Program; registers the four engines only when one is named, so no other run sees them.</summary>
    public static void Apply(string[] args)
    {
        if (!args.Any(a => a.Contains("intek_", StringComparison.Ordinal))) return;
        var table = (Dictionary<string, Func<VehicleProfile>>)VehicleProfile.Presets;
        foreach (var (name, c) in Cases)
        {
            var engine = EngineProfile.MowerSingle with
            {
                Name = "Intek 110600, " + name["intek_".Length..] + " cam",
                BoreMm = 68.26f, StrokeMm = 46.00f, RodRatio = 88.57f / 46.00f, CompressionRatio = 7.0f,
                ExhaustCam = Lobe(c.Evo, c.Evc, ExhaustLiftMm),
                IntakeCam = Lobe(c.Ivo, c.Ivc, IntakeLiftMm),
                ExhaustValve = EngineProfile.MowerSingle.ExhaustValve with { DiameterMm = SeatMm },
                IntakeValve = EngineProfile.MowerSingle.IntakeValve with { DiameterMm = SeatMm },
                IdleMapBar = 0.05f,
                Intake = EngineProfile.MowerSingle.Intake with { PlenumLitres = PlenumLitres(EngineProfile.MowerSingle.Intake) },
                Exhaust = EngineProfile.MowerSingle.Exhaust with
                {
                    Muffler = EngineProfile.MowerSingle.Exhaust.Muffler with { Kind = MufflerKind.None },
                },
            };
            var car = VehicleProfile.Presets["i4_economy"]() with { Engine = engine };
            table[name] = () => car;
        }
    }

    /// <summary>The bore-sized length of duct from throttle to valve that the runner does not already hold, in litres.</summary>
    private static float PlenumLitres(IntakeSpec s)
    {
        float r = 0.5e-3f * s.RunnerDiameterMm;
        return MathF.PI * r * r * (ThrottleToValveMetres - s.RunnerLengthMetres) * 1e3f;
    }

    private static CamLobe Lobe(float opens, float closes, float liftMm)
    {
        float q = 0.6f + 2f * Ramp;
        float u = 2f / MathF.PI * MathF.Acos(MathF.Sqrt(MathF.Pow(RefLiftMm / liftMm, 1f / q)));
        return new CamLobe { DurationDegrees = (closes - opens) / u, MaxLiftMm = liftMm, RampFraction = Ramp, CentrelineDegrees = 0.5f * (opens + closes) };
    }
}
