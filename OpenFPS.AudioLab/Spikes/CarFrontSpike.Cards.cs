using System.Numerics;
using System.Text.RegularExpressions;
using OpenFPS.Audio.Fmod;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

// --cards [preset ... | all] [facts] [nopipe] [nolive] [noprop]: stage 1 of docs/SOUND_FROM_PHYSICS.md. For each preset it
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

    /// <summary>Diagnostic: HeldPropulsion reports the unweighted level, to compare with the stage 2b taps.</summary>
    private static bool Unweighted;

    private sealed record CardRow(string Preset, string Source, string State, string Card, float Model, float? Target, float? Gap, string Result, string Note);

    public static int RunCards(string[] args)
    {
        var all = VehicleProfile.Presets.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        var names = args.Where(x => !x.StartsWith("--") && !x.Contains('=') && x is not ("all" or "facts" or "nopipe" or "nolive" or "noprop" or "parts" or "unw")).ToArray();
        if (names.Length == 0 || args.Contains("all")) names = all;
        if (args.Contains("facts")) return Facts(names);
        Unweighted = args.Contains("unw");
        if (args.Contains("parts")) return PartsAtCardStates(names, Arg(args, "nm=") is { } nm ? float.Parse(nm) : 15f);

        Console.WriteLine($"Sound cards: model against card, per source and state. Level at 1 m is the voice's own signal in dB(A) free field "
                          + $"(PascalsAtFullScale), 7.5 m is 1 m less {To7_5m:F1} dB, and every model level is shown with the reflecting ground's "
                          + $"+{HardGroundDb:F1} dB added, because every card was measured over hard ground (not on gaps). Tolerance {CardToleranceDb:F0} dB for a typical value; a limit passes at or under it.");
        Console.WriteLine($"{"preset",-22} {"source",-9} {"state",-34} {"model",7} {"card",7} {"gap",6}  result  note");
        var rows = new List<CardRow>();
        foreach (string name in names)
        {
            var v = VehicleProfile.ByName(name);
            foreach (var r in MeasureCards(name, v, args.Contains("nopipe"), args.Contains("nolive"), args.Contains("noprop")))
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
        Console.WriteLine($"{"preset",-22} {"kg",6} {"tyres",5} {"cyl",3} {"L",5} {"fuel",-8} {"idle",5} {"rated",6} {"kW",5} {"redline",7} {"pipes",5}  class");
        foreach (string n in names)
        {
            var v = VehicleProfile.ByName(n);
            var cls = VehicleClass.Of(v);
            Console.WriteLine($"{n,-22} {v.MassKg,6:F0} {v.TyreCount,5} {v.Engine.Cylinders,3} {v.Engine.DisplacementLitres,5:F1} {v.Engine.Fuel,-8} "
                            + $"{v.Engine.IdleRpm,5:F0} {EngineRating.RatedRpm(v.Engine),6:F0} {EngineRating.RatedKilowatts(v.Engine),5:F0} "
                            + $"{v.Engine.RedlineRpm,7:F0} {PipeCount(v),5}  cnossos {cls.Cnossos}, {cls.TyreClass}: {cls.Reason}");
            var (pc, pr) = VehicleClass.PropulsionClass(v, EngineRating.RatedKilowatts(v.Engine));
            Console.WriteLine($"{"",-22}   RWTUV {pc}: {pr}");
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

    /// <summary>
    /// The live voice's propulsion (everything but the tyres) held at one engine speed, A-weighted at 1 m, dB. Full
    /// load: the dyno's viscous brake holds the crank at the rpm with the throttle wide open. Low load (RWTUV's
    /// Pnorm under 0.1): no brake, and the throttle is whatever holds the rpm unloaded, found by a slow integral
    /// on the speed error, as the bench's Holding order does. The voice is the one the game plays, so the bay,
    /// the fan and the airbox are in it. Returns the rpm and throttle it settled at.
    /// </summary>
    private static float HeldPropulsion(VehicleProfile v, float rpm, bool full, out float achievedRpm, out float throttle)
        => HeldPropulsion(v, rpm, full, 0f, CardParts["propulsion"], out achievedRpm, out throttle, out _);

    /// <summary>The same, with the engine's own torque asked of it (Nm; 0 is unloaded, the card's low load) and the
    /// parts left sounding chosen by a mask. Also returns the torque the brake carried.</summary>
    /// <summary>The lab levers an instrument sets on a voice's engine, read from LAB_IMPACT, LAB_WALL and LAB_ACCEL.</summary>
    public static OpenFPS.Sound.Core.LabLevers MakeLab(VehicleProfile v, OpenFPS.Sound.Core.EngineTaps? taps)
    {
        var l = new OpenFPS.Sound.Core.LabLevers { Taps = taps };
        LoadSweepSpike.ApplyEnv(l, v);
        return l;
    }

    public static bool LabOn(string name) => System.Environment.GetEnvironmentVariable(name) == "1";

    /// <summary>A lever that is on in the game: on unless the name is set to 0.</summary>
    public static bool LabOn(string name, bool byDefault) =>
        byDefault ? System.Environment.GetEnvironmentVariable(name) != "0" : LabOn(name);

    private static float HeldPropulsion(VehicleProfile v, float rpm, bool full, float targetNm, Action<EngineVoiceState>? mask,
        out float achievedRpm, out float throttle, out float brakeNm)
    {
        var voice = new EngineVoiceState(v, Rate, 11) { Hearing = LabHearing, TargetSpeed = 0f, CompensateLevel = false };
        mask?.Invoke(voice);
        voice.Engine.Lab = MakeLab(v, null);
        voice.ThrottleOverride = full ? 1f : 0.1f;
        voice.PlaceAtSpeed(0f);
        voice.Revive();
        voice.Driveline.DynoRpm = rpm;
        var tap = new EngineTapState(voice);
        var fb = new float[Block]; var rb = new float[Block];
        const float warmSeconds = 6f, windowSeconds = 0.5f;
        int warm = (int)(warmSeconds * Rate / Block), blocks = (int)(windowSeconds * Rate / Block);
        var x = new float[blocks * Block];
        float brakeAcc = 0f; float integral = 0.1f, slow = voice.Engine.Rpm, thr = 0.1f, rpmAcc = 0f, thrAcc = 0f;
        for (int b = 0; b < warm + blocks; b++)
        {
            voice.SetListener(new Vector3(KerbMetres, EarMetres, 0f) - v.ExhaustOffset);
            voice.Produce();
            tap.Render(fb);
            voice.Consume(rb);
            slow += (voice.Engine.Rpm - slow) * 0.1f;
            if (!full)
            {
                // The brake holds the crank at the rpm; the throttle that leaves the brake nothing to do is the
                // throttle that holds it unloaded.
                float err = (targetNm - voice.Engine.LoadTorque) / v.Engine.PeakTorqueNm;
                integral = Math.Clamp(integral + err * 0.01f, 0f, 1f);
                thr = integral;
                voice.ThrottleOverride = Math.Max(thr, 0.001f);
            }
            if (b >= warm)
            {
                Array.Copy(rb, 0, x, (b - warm) * Block, Block);
                rpmAcc += voice.Engine.Rpm; thrAcc += voice.Engine.Throttle; brakeAcc += voice.Engine.LoadTorque;
            }
        }
        achievedRpm = rpmAcc / blocks; throttle = thrAcc / blocks; brakeNm = brakeAcc / blocks;
        var a = Unweighted ? x : OpenFPS.Sound.StruckThings.AWeighted(x, Rate);
        double ms = 0;
        for (int i = 0; i < a.Length; i++) ms += a[i] * (double)a[i];
        return (float)(10 * Math.Log10(Math.Max(ms / a.Length, 1e-20) / 4e-10)) + 20f * MathF.Log10(v.PascalsAtFullScale);
    }

    /// <summary>
    /// Where the propulsion shortfall lives: at each card rpm, the whole propulsion and its parts (block, intake,
    /// tailpipe) at 7.5 m (hard ground added), unloaded, at a road load (nm=, default 15 Nm, the economy car's 50 km/h
    /// cruise) and wide open. The brake torque and throttle show what the dyno held.
    /// </summary>
    private static int PartsAtCardStates(string[] names, float roadNm)
    {
        var masks = new (string Name, Action<EngineVoiceState> Mask)[]
        {
            ("whole", CardParts["propulsion"]!),
            ("block", s => { s.TyreMix = 0; s.ExhaustMix = 0; s.IntakeMix = 0; s.BodyMix = 0; s.FanMix = 0; }),
            ("intake", s => { s.TyreMix = 0; s.ExhaustMix = 0; s.BlockMix = 0; s.BodyMix = 0; s.FanMix = 0; }),
            ("pipe", CardParts["exhaust"]!),
        };
        Console.WriteLine($"{"preset",-14} {"nnorm",5} {"rpm",5} {"load",-6} {"thr",5} {"brakeNm",7} {"held",5}  {"whole",6} {"block",6} {"intake",6} {"pipe",6}  dB(A) at 7.5 m, hard ground");
        foreach (string name in names)
        {
            var v = VehicleProfile.ByName(name);
            // The same parts on the road, for the dyno to be checked against: the car driven at a steady speed.
            foreach (float kmh in new[] { 30f, 50f, 70f })
            {
                float whole = Abeam1m(v, kmh, "propulsion", float.NaN, out float r, out int gear, out float load) - To7_5m + HardGroundDb;
                float eng = Abeam1m(v, kmh, "engine", float.NaN, out _, out _, out _) - To7_5m + HardGroundDb;
                float pipe = Abeam1m(v, kmh, "exhaust", float.NaN, out _, out _, out _) - To7_5m + HardGroundDb;
                Console.WriteLine($"{name,-14} road {kmh,3:F0} km/h gear {gear} rpm {r,5:F0} load {load:F2}   whole {whole,6:F1} engine {eng,6:F1} pipe {pipe,6:F1}");
                foreach (float thr in new[] { 0.04f, 0.07f, 0.15f })
                {
                    float p2 = Abeam1m(v, kmh, "exhaust", thr, out float r2, out _, out _) - To7_5m + HardGroundDb;
                    Console.WriteLine($"{"",-14}   forced throttle {thr:F2}: rpm {r2,5:F0} pipe {p2,6:F1}");
                }
            }
            foreach (float nn in new[] { 0.1f, 0.3f, 0.5f, 0.7f, 0.9f })
            {
                float rpm = EngineRating.RpmAt(v.Engine, nn);
                foreach (var (label, full, nm) in new[] { ("zero", false, 0f), ("road", false, roadNm), ("full", true, 0f) })
                {
                    var lv = new float[masks.Length];
                    for (int i = 0; i < masks.Length; i++)
                        lv[i] = HeldPropulsion(v, rpm, full, nm, masks[i].Mask, out _, out _, out _) - To7_5m + HardGroundDb;
                    HeldPropulsion(v, rpm, full, nm, masks[0].Mask, out float held, out float thr, out float brake);
                    Console.WriteLine($"{name,-14} {nn,5:F1} {rpm,5:F0} {label,-6} {thr,5:F2} {brake,7:F1} {held,5:F0}  {lv[0],6:F1} {lv[1],6:F1} {lv[2],6:F1} {lv[3],6:F1}");
                }
            }
        }
        return 0;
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

    private static IEnumerable<CardRow> MeasureCards(string name, VehicleProfile v, bool noPipe, bool noLive, bool noProp)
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
        var (propClass, propReason) = VehicleClass.PropulsionClass(v, EngineRating.RatedKilowatts(v.Engine));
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

        // The propulsion: RWTUV's curve against normalised rpm, the engine held on the dyno at each of the card's
        // states (low load: free, throttle holding the rpm; full load: wide open against the brake), tyres muted.
        // Level at 1 m less 20 lg 7.5, plus the reflecting ground (the report's track is ISO 10844).
        if (!noProp)
        {
            var propCard = SoundCards.Find(CardKind.Propulsion, propClass)!;
            float rated = EngineRating.RatedRpm(v.Engine);
            foreach (var s in propCard.States)
            {
                float rpm = EngineRating.RpmAt(v.Engine, s.NNorm!.Value);
                bool full = s.Load == "full load";
                float model = HeldPropulsion(v, rpm, full, out float held, out float thr) - To7_5m + HardGroundDb;
                string res = propCard.Borrowed ? "BORROW" : Judge(propCard, s, model, out _, out _);
                Judge(propCard, s, model, out var t, out var g);
                string off = MathF.Abs(held - rpm) > 0.03f * rpm ? $"; held {held:F0} rpm, not {rpm:F0}" : "";
                yield return new(name, "propulsion", $"{s.Load} nnorm {s.NNorm:F1} ({rpm:F0} rpm), 7.5 m", propCard.Id, model, t, g, res,
                    $"{propReason}; rated {rated:F0} rpm, idle {v.Engine.IdleRpm:F0}; throttle {thr:F2}{off}");
            }
        }

        // The whole vehicle: CNOSSOS totals at 7.5 m and the balance of propulsion and rolling.
        foreach (var s in vehicleCard.States.Where(s => s.Part is "total" or "gap"))
        {
            float kmh = s.SpeedKmh ?? 50f;
            float model;
            if (s.Part == "gap") model = Level(kmh, "propulsion").Db - Level(kmh, "tyres").Db;
            else model = Level(kmh, "all").Db - To7_5m + HardGroundDb;
            string res = vehicleCard.Borrowed ? "BORROW" : s.Reference ? "INFO" : Judge(vehicleCard, s, model, out _, out _);
            Judge(vehicleCard, s, model, out var t, out var g);
            yield return new(name, "vehicle", $"CNOSSOS {s.Part} {kmh:F0} km/h" + (s.Part == "total" ? ", 7.5 m" : ""), vehicleCard.Id, model, t, g, res,
                vehicleCard.Borrowed ? vehicleCard.BorrowedFrom : s.Reference ? "reference only: a fleet in traffic, not one car (the RWTUV propulsion card judges it)" : s.Part == "gap" ? "propulsion minus rolling, summed" : "typical value");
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
