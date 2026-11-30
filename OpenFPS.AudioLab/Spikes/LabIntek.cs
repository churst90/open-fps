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
/// engine of the same class): ports, intake, friction.
/// Mapping: the model's lobe is seat to seat, lift = max * cos^2(pi/2 * u)^(0.6 + 2 ramp); with the preset ramp of 0.25 the seat
/// duration is the tabulated 0.254 mm duration over the u at which lift falls to 0.254 mm, and the centre is the events' midpoint.
/// The thesis's intermediate and max lobes are two halves with a dip at the top; one symmetric lobe of the same events is the nearest
/// the model's single lobe comes. The idle bypass is sized near zero, and residualcard sets each run's IdleRpm to its own speed so
/// the governor neither adds air nor trims spark on the dyno.
/// </summary>
public static class LabIntek
{
    private const float ExhaustLiftMm = 5.8f, IntakeLiftMm = 6.1f, RefLiftMm = 0.254f, Ramp = 0.25f, SeatMm = 23.4f;

    // Case: IVO, IVC, EVO, EVC, crank degrees after firing TDC (Table 4.2).
    private static readonly Dictionary<string, (float Ivo, float Ivc, float Evo, float Evc)> Cases = new()
    {
        ["intek_zero"] = (358f, 629f, 79f, 361f),
        ["intek_prod"] = (335f, 602f, 106f, 385f),
        ["intek_int"] = (311f, 602f, 106f, 406f),
        ["intek_max"] = (297f, 602f, 106f, 425f),
    };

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
                Exhaust = EngineProfile.MowerSingle.Exhaust with
                {
                    Muffler = EngineProfile.MowerSingle.Exhaust.Muffler with { Kind = MufflerKind.None },
                },
            };
            var car = VehicleProfile.Presets["i4_economy"]() with { Engine = engine };
            table[name] = () => car;
        }
    }

    private static CamLobe Lobe(float opens, float closes, float liftMm)
    {
        float q = 0.6f + 2f * Ramp;
        float u = 2f / MathF.PI * MathF.Acos(MathF.Sqrt(MathF.Pow(RefLiftMm / liftMm, 1f / q)));
        return new CamLobe { DurationDegrees = (closes - opens) / u, MaxLiftMm = liftMm, RampFraction = Ramp, CentrelineDegrees = 0.5f * (opens + closes) };
    }
}
