using OpenFPS.Sound;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// cam=NAME on any instrument: v8_bigcam runs a named big-block cam card instead of its own lobes
/// (docs/EXHAUST_CARDS.md section 28). Lab only; no game preset changes.
/// A card gives advertised and 0.050 in duration, gross lift and lobe separation for each lobe. The mapping
/// to CamLobe takes only those: duration is the advertised figure, lift is the gross lift in millimetres,
/// the lobe centres come from the separation angle with the preset's own 6 degrees of intake advance, and
/// RampFraction is solved so that the model's lift law gives exactly the card's 0.050 in duration
/// (lift = max * cos^2(pi/2 * u)^(0.6 + 2 ramp), u = angle / half duration). The card's 0.050 in lift at the
/// valve is 0.050 in times 1.7 rocker, the ratio the Crane tables list for these cams.
/// Idle rpm and manifold pressure stay the preset's: no open source states them for these cams.
/// </summary>
public static class LabCams
{
    private sealed record Card(string Source, float AdvInt, float AdvExh, float D50Int, float D50Exh,
                               float LiftInInt, float LiftInExh, float Lsa);

    private static readonly Dictionary<string, Card> Cards = new(StringComparer.OrdinalIgnoreCase)
    {
        // Lunati Drag Race Big Block Chevy 40110927: 330/340 advertised, 279/289 at 0.050, 0.680/0.695, 110 LSA, 4400-8200 rpm.
        ["lunati"] = new("Lunati 40110927 drag race BBC", 330f, 340f, 279f, 289f, 0.680f, 0.695f, 110f),
        // Comp Cams 11-752-14 drag race BBC: 318/338 advertised, 285/300 at 0.050, 0.824/0.800, 114 LSA, 5000-9000 rpm.
        ["comp"] = new("Comp Cams 11-752-14 drag race BBC", 318f, 338f, 285f, 300f, 0.824f, 0.800f, 114f),
    };

    public static string? Active { get; private set; }

    /// <summary>Called once from Program before any instrument resolves a vehicle.</summary>
    public static void Apply(string[] args)
    {
        string? name = args.FirstOrDefault(a => a.StartsWith("cam=", StringComparison.Ordinal))?["cam=".Length..];
        if (name == null || name == "current") return;
        if (!Cards.TryGetValue(name, out var c))
            throw new ArgumentException($"No cam card '{name}'. Known: current, {string.Join(", ", Cards.Keys)}");
        var baseEngine = EngineProfile.V8BigCam;
        float icl = c.Lsa - 6f, ecl = c.Lsa + 6f;
        var engine = baseEngine with
        {
            IntakeCam = Lobe(c.AdvInt, c.D50Int, c.LiftInInt, 360f + icl),
            ExhaustCam = Lobe(c.AdvExh, c.D50Exh, c.LiftInExh, 360f - ecl),
            Name = baseEngine.Name + " on " + c.Source,
        };
        var table = (Dictionary<string, Func<VehicleProfile>>)VehicleProfile.Presets;
        var car = VehicleProfile.BigCamMuscle with { Engine = engine };
        table["v8_bigcam"] = () => car;
        Active = name;
        Console.WriteLine($"cam={name}: {c.Source}. Intake {engine.IntakeCam.DurationDegrees:F0} deg, lift {engine.IntakeCam.MaxLiftMm:F2} mm, "
                          + $"ramp {engine.IntakeCam.RampFraction:F3}, centre {engine.IntakeCam.CentrelineDegrees:F0}; exhaust {engine.ExhaustCam.DurationDegrees:F0} deg, "
                          + $"lift {engine.ExhaustCam.MaxLiftMm:F2} mm, ramp {engine.ExhaustCam.RampFraction:F3}, centre {engine.ExhaustCam.CentrelineDegrees:F0}; overlap {engine.OverlapDegrees:F0} deg.");
    }

    private static CamLobe Lobe(float adv, float d50, float liftIn, float centre)
    {
        float max = liftIn * 25.4f, at50 = 0.050f * 1.7f * 25.4f;
        float u = d50 / adv;
        float c2 = MathF.Pow(MathF.Cos(MathF.PI / 2f * u), 2f);
        float q = MathF.Log(at50 / max) / MathF.Log(c2);
        float ramp = Math.Clamp((q - 0.6f) / 2f, 0f, 0.5f);
        return new CamLobe { DurationDegrees = adv, MaxLiftMm = max, RampFraction = ramp, CentrelineDegrees = centre };
    }
}
