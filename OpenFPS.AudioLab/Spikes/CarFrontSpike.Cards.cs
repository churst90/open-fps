using System.Numerics;
using System.Text.RegularExpressions;
using OpenFPS.Audio.Fmod;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

// --cards [preset ... | all] [facts] [nopipe] [nolive]: stage 1 of docs/SOUND_FROM_PHYSICS.md. For each preset it
// finds the cards that fit it by what it is (VehicleClass), runs the model in each card state with the live
// voice's parts (the tyres, the engine, the exhaust, the whole) and the bench for each exhaust pipe on its own,
// and prints the model against the card, the gap, and pass or fail. It changes no sound; it measures.
public static partial class CarFrontSpike
{
    /// <summary>The tolerance of a typical-value card without a range of its own, decibels.</summary>
    private const float CardToleranceDb = 3f;

    /// <summary>The 7.5 m level of a source whose 1 m level is known: 20 lg 7.5 below, spherical spreading
    /// (CNOSSOS's Adiv = 20 lg d + 11). The ground is not in it; see HardGroundDb.</summary>
    private static readonly float To7_5m = 20f * MathF.Log10(KerbMetres);

    /// <summary>The model is metered free field (the lab voice's ground reflection is never set, so
    /// GroundReflection.Process returns its input); every card here was measured or derived over a hard
    /// reflecting ground: CNOSSOS's Lp = LW - 8 - 20 lg r is a hemisphere, Adiv = 20 lg d + 11 plus Aground,
    /// 3 dB under the sphere's LW - 11; R51 and R117 are run on an ISO 10844 track; ISO 5130 stands the
    /// microphone over the ground. So every model level compared with a card is raised by the reflecting
    /// ground's incoherent broadband +10 lg 2 first. Gaps (propulsion minus rolling) are differences and
    /// take none.</summary>
    private static readonly float HardGroundDb = 10f * MathF.Log10(2f);

    private sealed record CardRow(string Preset, string Source, string State, string Card, float Model, float? Target, float? Gap, string Result, string Note);

    public static int RunCards(string[] args)
    {
        var all = VehicleProfile.Presets.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var names = args.Where(x => !x.StartsWith("--") && !x.Contains('=') && x is not ("all" or "facts" or "nopipe" or "nolive")).ToArray();
        if (names.Length == 0 || args.Contains("all")) names = all;
        if (args.Contains("facts")) return Facts(names);

        Console.WriteLine($"Sound cards: model against card, per source and state. Level at 1 m is the voice's own signal in dB(A) free field "
                          + $"(PascalsAtFullScale), 7.5 m is 1 m less {To7_5m:F1} dB, and every model level is shown with the reflecting ground's "
                          + $"+{HardGroundDb:F1} dB added, because every card was measured over hard ground (not on gaps). Tolerance {CardToleranceDb:F0} dB for a typical value; a limit passes at or under it.");
        Console.WriteLine($"{"preset",-22} {"source",-9} {"state",-34} {"model",7} {"card",7} {"gap",6}  result  note");
        var rows = new List<CardRow>();
        foreach (string name in names)
        {
            var v = VehicleProfile.ByName(name);
            foreach (var r in MeasureCards(name, v, args.Contains("nopipe"), args.Contains("nolive")))
            {
                rows.Add(r);
                Console.WriteLine($"{r.Preset,-22} {r.Source,-9} {r.State,-34} {r.Model,7:F1} {(r.Target is { } t ? t.ToString("F1") : "-"),7} "
                                + $"{(r.Gap is { } g ? g.ToString("+0.0;-0.0;0.0") : "-"),6}  {r.Result,-6}  {r.Note}");
            }
        }
        Console.WriteLine();
        foreach (var grp in rows.GroupBy(r => r.Source))
            Console.WriteLine($"{grp.Key,-9} pass {grp.Count(r => r.Result == "PASS")}, fail {grp.Count(r => r.Result == "FAIL")}, "
                            + $"report only {grp.Count(r => r.Result is "INFO" or "BORROW")}");
        foreach (var r in rows.Where(r => r.Result == "FAIL"))
            Console.WriteLine($"RATCHET {r.Preset}|{r.Source}|{r.State}");
        return 0;
    }

    private static int Facts(string[] names)
    {
        Console.WriteLine($"{"preset",-22} {"kg",6} {"tyres",5} {"cyl",3} {"L",5} {"fuel",-8} {"redline",7} {"pipes",5}  class");
        foreach (string n in names)
        {
            var v = VehicleProfile.ByName(n);
            var cls = VehicleClass.Of(v);
            Console.WriteLine($"{n,-22} {v.MassKg,6:F0} {v.TyreCount,5} {v.Engine.Cylinders,3} {v.Engine.DisplacementLitres,5:F1} {v.Engine.Fuel,-8} "
                            + $"{v.Engine.RedlineRpm,7:F0} {PipeCount(v),5}  cnossos {cls.Cnossos}, {cls.TyreClass}: {cls.Reason}");
        }
        return 0;
    }

    /// <summary>The tailpipes the exhaust network really has (ExhaustNetwork's rule, not ExhaustSpec's), read from
    /// the engine's own description.</summary>
    private static int PipeCount(VehicleProfile v)
    {
        var engine = new EngineSynth(v.Engine, VehicleSynth.SampleRate, 7);
        foreach (string line in engine.Describe())
            if (Regex.Match(line, @"(\d+) tailpipe") is { Success: true } m) return int.Parse(m.Groups[1].Value);
        return 1;
    }

    // ── The parts of the live voice, by what is muted ────────────────────────────────────────────
    private static readonly Dictionary<string, Action<EngineVoiceState>?> CardParts = new()
    {
        ["all"] = null,
        ["tyres"] = s => { s.ExhaustMix = 0; s.IntakeMix = 0; s.BlockMix = 0; s.BodyMix = 0; s.BayLeakage = 0; s.FanMix = 0; },
        // Propulsion as CNOSSOS has it: engine, intake and exhaust, everything but the tyres.
        ["propulsion"] = s => { s.TyreMix = 0; },
        // The engine as the plan has it: the block and the intake through the bay, and the fan.
        ["engine"] = s => { s.ExhaustMix = 0; s.BodyMix = 0; s.TyreMix = 0; },
        ["exhaust"] = s => { s.IntakeMix = 0; s.BlockMix = 0; s.BodyMix = 0; s.BayLeakage = 0; s.FanMix = 0; s.TyreMix = 0; },
    };

    /// <summary>The A-weighted level of the car abeam, 1 m, dB: the middle quarter second of a short pass.</summary>
    private static float Abeam1m(VehicleProfile v, float kmh, string part, float throttle, out float rpm, out int gear, out float load)
    {
        float speed = kmh / 3.6f;
        float half = MathF.Max(3f, speed * 0.3f);
        var (x, _, r, g, l) = RenderTaps(v, speed, 2f * half / speed, split: false, throttle, float.NaN, CardParts[part], compensate: false, half);
        rpm = r; gear = g; load = l;
        var a = OpenFPS.Sound.StruckThings.AWeighted(x, Rate);
        int n = (int)(WindowSeconds * Rate);
        int from = Math.Clamp((int)(half / speed * Rate) - n / 2, 0, a.Length - n);
        double ms = 0;
        for (int i = 0; i < n; i++) ms += a[from + i] * (double)a[from + i];
        return (float)(10 * Math.Log10(Math.Max(ms / n, 1e-20) / 4e-10)) + 20f * MathF.Log10(v.PascalsAtFullScale);
    }

    /// <summary>One tailpipe alone on the bench at a held rpm and load, dB(A) at the listener. The branch is
    /// soloed (LabLevers.SoloTailpipe, which scales it by the branch count), so the pipe's own level is the
    /// solo level less 20 lg N.</summary>
    private static float PipeOnBench(VehicleProfile v, int pipe, int branches, float rpm, float throttle, Vector3 listener, out float achievedRpm)
    {
        var orders = new List<DriveOrder>
        {
            new(DriverAction.Cranking, 0.5f), new(DriverAction.Idling, 1.5f), new(DriverAction.Holding, 2.5f, rpm, throttle),
        };
        var r = VehicleSynth.Render(v, orders, seed: 7, listener: listener, lab: new() { SoloTailpipe = pipe });
        int from = r.Exhaust.Length - VehicleSynth.SampleRate;
        var pa = new float[r.Exhaust.Length];
        for (int i = 0; i < pa.Length; i++) pa[i] = r.Exhaust[i] * r.PascalsPerUnit;
        var a = OpenFPS.Sound.StruckThings.AWeighted(pa, VehicleSynth.SampleRate);
        double ms = 0;
        for (int i = from; i < a.Length; i++) ms += a[i] * (double)a[i];
        ms /= a.Length - from;
        float acc = 0; int cnt = 0;
        for (int i = from; i < r.Rpm.Length; i++) { acc += r.Rpm[i]; cnt++; }
        achievedRpm = acc / Math.Max(1, cnt);
        return (float)(10 * Math.Log10(Math.Max(ms, 1e-20) / 4e-10)) - 20f * MathF.Log10(Math.Max(1, branches));
    }

    private static string Judge(SoundCard card, CardState s, float model, out float? target, out float? gap)
    {
        target = s.LevelDb; gap = null;
        if (s.LevelDb is not { } level || card.LevelKind == CardLevelKind.None) return "INFO";
        if (card.LevelKind == CardLevelKind.Limit)
        {
            float ceiling = s.RangeHighDb ?? level;
            target = ceiling; gap = model - ceiling;
            return gap <= 0f ? "PASS" : "FAIL";
        }
        gap = model - level;
        return MathF.Abs(gap.Value) <= CardToleranceDb ? "PASS" : "FAIL";
    }

    private static IEnumerable<CardRow> MeasureCards(string name, VehicleProfile v, bool noPipe, bool noLive)
    {
        var cls = VehicleClass.Of(v);
        var cache = new Dictionary<(float, string, float), (float Db, float Rpm, int Gear, float Load)>();
        (float Db, float Rpm, int Gear, float Load) Level(float kmh, string part, float thr = float.NaN)
        {
            if (!cache.TryGetValue((kmh, part, thr), out var m))
            {
                float db = Abeam1m(v, kmh, part, thr, out float rpm, out int gear, out float load);
                cache[(kmh, part, thr)] = m = (db, rpm, gear, load);
            }
            return m;
        }

        // The cards that fit, by what the vehicle is.
        var vehicleCard = SoundCards.Find(CardKind.Vehicle, cls.Cnossos is >= 1 and <= 4 ? $"cnossos-{cls.Cnossos}" : "none")!;
        var tyreCard = SoundCards.Find(CardKind.Tyre, cls.TyreClass.Length > 0 ? cls.TyreClass : "tyre-none")!;
        var engineCard = SoundCards.Find(CardKind.Engine, cls.Cnossos == 1 ? "engine-ceiling-1" : "engine-none")!;
        var exhaustCard = SoundCards.Find(CardKind.Exhaust, cls.Cnossos == 1 ? "exhaust-ceiling-1" : "exhaust-none")!;
        var isoCard = SoundCards.Find(CardKind.Exhaust, "exhaust-iso5130")!;
        var r51 = cls.Cnossos is >= 1 and <= 3 ? SoundCards.Find(CardKind.Vehicle, $"r51-{cls.Cnossos}") : null;

        if (noLive) yield break;

        // Tyres: the R117 coast-by limit (7.5 m), and CNOSSOS's rolling at 1 m.
        foreach (var s in tyreCard.States)
        {
            if (s.SpeedKmh is not { } kmh) continue;
            float model = Level(kmh, "tyres").Db - To7_5m + HardGroundDb;
            string res = tyreCard.Borrowed ? "BORROW" : Judge(tyreCard, s, model, out _, out _);
            Judge(tyreCard, s, model, out var t, out var g);
            yield return new(name, "tyre", $"R117 {s.Part} {kmh:F0} km/h, 7.5 m", tyreCard.Id, model, t, g, res,
                tyreCard.Borrowed ? tyreCard.BorrowedFrom : "a limit; label class not assigned (no tyre width in the data)");
        }
        foreach (var s in vehicleCard.States.Where(s => s.Part == "rolling"))
        {
            float model = Level(s.SpeedKmh!.Value, "tyres").Db + HardGroundDb;
            yield return new(name, "tyre", $"CNOSSOS rolling {s.SpeedKmh:F0} km/h, 1 m", vehicleCard.Id, model, s.LevelDb,
                model - s.LevelDb, Judge(vehicleCard, s, model, out _, out _), "typical value");
        }

        // The engine: against propulsion as a ceiling (borrowed card).
        foreach (var s in engineCard.States)
        {
            float kmh = s.SpeedKmh ?? 50f;
            float model = Level(kmh, "engine").Db + HardGroundDb;
            string res = engineCard.LevelKind == CardLevelKind.None ? "BORROW" : Judge(engineCard, s, model, out _, out _);
            Judge(engineCard, s, model, out var t, out var g);
            yield return new(name, "engine", $"block+intake+fan {kmh:F0} km/h, 1 m", engineCard.Id, model, t, g, res, engineCard.Borrowed ? "borrowed ceiling: " + engineCard.BorrowedFrom : "");
        }

        // The exhaust: each pipe on its own on the bench, at the rpm and load the live voice has at that speed.
        int branches = PipeCount(v);
        if (!noPipe)
        {
            var one = new Vector3(1f, 0f, 0f);
            foreach (var s in exhaustCard.States)
            {
                float kmh = s.SpeedKmh ?? 50f;
                var live = Level(kmh, "exhaust");
                var pipes = new List<float>();
                float held = 0f;
                for (int p = 0; p < branches; p++)
                    pipes.Add(PipeOnBench(v, p, branches, live.Rpm, live.Load, one, out held) + HardGroundDb);
                float sum = 10f * MathF.Log10(pipes.Sum(d => MathF.Pow(10f, d / 10f)));
                string off = MathF.Abs(held - live.Rpm) > 0.03f * live.Rpm ? $"; bench held {held:F0} rpm, not the live {live.Rpm:F0}" : "";
                for (int p = 0; p < branches; p++)
                {
                    string res = exhaustCard.LevelKind == CardLevelKind.None ? "BORROW" : Judge(exhaustCard, s, pipes[p], out _, out _);
                    Judge(exhaustCard, s, pipes[p], out var t, out var g);
                    yield return new(name, "exhaust", $"pipe {p + 1}/{branches} {kmh:F0} km/h, 1 m", exhaustCard.Id, pipes[p], t, g, res,
                        $"bench at {live.Rpm:F0} rpm, load {live.Load:F2}; pipes sum {sum:F1}, live voice all pipes {live.Db + HardGroundDb:F1}{off}");
                }
            }
            // ISO 5130: held in neutral at 3/4 and 1/2 of the redline (rated rpm is not in the data), 0.5 m, 45 degrees.
            float az = 45f * MathF.PI / 180f;
            var iso = new Vector3(0.5f * MathF.Sin(az), 0f, -0.5f * MathF.Cos(az));
            foreach (var s in isoCard.States)
            {
                float rpm = v.Engine.RedlineRpm * s.RpmFraction!.Value;
                for (int p = 0; p < branches; p++)
                {
                    float lvl = PipeOnBench(v, p, branches, rpm, -1f, iso, out float held) + HardGroundDb;
                    string off = MathF.Abs(held - rpm) > 0.03f * rpm ? $"; held {held:F0} rpm" : "";
                    yield return new(name, "exhaust", $"ISO 5130 pipe {p + 1}/{branches} {s.RpmFraction:P0} of redline, 0.5 m", isoCard.Id, lvl, null, null, "INFO",
                        $"no published value to compare; redline stands for rated rpm{off}");
                }
            }
        }

        // The whole vehicle: CNOSSOS totals at 7.5 m and the balance of propulsion and rolling.
        foreach (var s in vehicleCard.States.Where(s => s.Part is "total" or "gap"))
        {
            float kmh = s.SpeedKmh ?? 50f;
            float model;
            if (s.Part == "gap") model = Level(kmh, "propulsion").Db - Level(kmh, "tyres").Db;
            else model = Level(kmh, "all").Db - To7_5m + HardGroundDb;
            string res = vehicleCard.Borrowed ? "BORROW" : Judge(vehicleCard, s, model, out _, out _);
            Judge(vehicleCard, s, model, out var t, out var g);
            yield return new(name, "vehicle", $"CNOSSOS {s.Part} {kmh:F0} km/h" + (s.Part == "total" ? ", 7.5 m" : ""), vehicleCard.Id, model, t, g, res,
                vehicleCard.Borrowed ? vehicleCard.BorrowedFrom : s.Part == "gap" ? "propulsion minus rolling, summed" : "typical value");
        }
        if (r51 != null)
        {
            var s = r51.States[0];
            var wot = Level(50f, "all", 1f);
            float model = wot.Db - To7_5m + HardGroundDb;
            yield return new(name, "vehicle", "R51 pass-by 50 km/h wide open, 7.5 m", r51.Id, model, s.RangeHighDb, model - s.RangeHighDb,
                Judge(r51, s, model, out _, out _),
                $"a limit; the lab holds 50 km/h with the throttle forced to 1, so the car is not accelerating (rpm {wot.Rpm:F0}, gear {wot.Gear})");
        }
    }
}
