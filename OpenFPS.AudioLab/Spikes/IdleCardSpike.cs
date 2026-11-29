using OpenFPS.Sound;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// `--idle-card [preset ...] [sec=S]`: each car standing warm at idle, as the game places its parts, at the microphones of
/// SAE J2889-1, by octave in dB(A), beside the Volpe fleet's minimum, median and maximum (idle_octave_card.json; docs/EXHAUST_CARDS.md
/// sections 16 and 17). The rendering is IdleCardMeasure's. Levers come from the environment as `--load-sweep` reads them, plus
/// LAB_IDLEBODY (the idle's body). The machines Volpe has no figures for (a diesel bus, a motorcycle) print without a card.
/// </summary>
public static class IdleCardSpike
{
    public static int Run(string[] args)
    {
        var names = args.Where(x => !x.StartsWith("--") && !x.Contains('=')).ToList();
        if (names.Count == 0) names = new List<string> { "i4_economy", "i4_midsize", "v6", "pickup_v8", "sportbike", "diesel_i4", "transit_bus" };
        float seconds = float.TryParse(args.FirstOrDefault(x => x.StartsWith("sec="))?[4..], out var s) ? s : 8f;
        var card = IdleCardMeasure.LoadCard();
        var bands = IdleCardMeasure.Bands;
        Console.WriteLine("Idle at the J2889-1 microphones (2 m either side of the front, 1.2 m up), dB(A) by octave, two microphones by energy.");
        Console.WriteLine("Path: the engine voice as the game builds it, front tap (block, intake) and rear tap (pipe, shell) from their places on the body, 1/d;");
        Console.WriteLine("'ground' adds a rigid plane (each tap mirrored in it, coherent), as the asphalt test pad; 'free' is without. Deficit is the model minus the Volpe median.");
        foreach (var n in names)
        {
            var v = VehicleProfile.ByName(n);
            var r = IdleCardMeasure.Measure(v, vv => CarFrontSpike.MakeLab(vv, null), seconds);
            bool has = IdleCardMeasure.HasCard(v);
            Console.WriteLine();
            Console.WriteLine($"{n} idle {v.Engine.IdleRpm:F0} rpm{(has ? "" : "  (no Volpe card: not a petrol car or light truck)")}");
            Console.WriteLine($"  {"band",-8} {"free",6} {"ground",7} {"front",6} {"rear",6} | {"min",5} {"median",6} {"max",5} | {"free-med",8} {"gnd-med",8}");
            for (int b = 0; b < bands.Length; b++)
            {
                string c = has ? $"{card.Min(b),5:F1} {card.Median(b),6:F1} {card.Max(b),5:F1} | {r.Free[b] - card.Median(b),8:+0.0;-0.0} {r.Ground[b] - card.Median(b),8:+0.0;-0.0}" : "";
                Console.WriteLine($"  {bands[b],-8} {r.Free[b],6:F1} {r.Ground[b],7:F1} {r.FrontTap[b],6:F1} {r.RearTap[b],6:F1} | {c}");
            }
            string o = has ? $"{card.Overall.Min(),5:F1} {card.OverallMedian(),6:F1} {card.Overall.Max(),5:F1} | {r.OverallFree - card.OverallMedian(),8:+0.0;-0.0} {r.OverallGround - card.OverallMedian(),8:+0.0;-0.0}" : "";
            Console.WriteLine($"  {"overall",-8} {r.OverallFree,6:F1} {r.OverallGround,7:F1} {"",6} {"",6} | {o}");
        }
        return 0;
    }
}
