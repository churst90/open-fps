using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Audio.Fmod;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core.Engine;
using OpenFPS.Native.SteamAudio;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// A car driving steadily past a listener at the kerb, as the game places it: one voice while its two
/// ends cannot be told apart and two while they can, through the loudness law and HRTF. Reports the
/// level at equal distances coming and going, each part's share there, and the total level across the
/// two voice-count changes; writes the pass binaurally.
///
/// The listener is 7.5 m from the path (ISO 362's distance), ear 1.2 m up. The car's centre runs from
/// -30 m to +30 m at a steady speed; the points reported are 20, 10 and 5 m along the path either side
/// of the closest point, over a quarter second each.
///
/// Parts: the share each layer is worth is the full pass's level less the same pass with the layer
/// muted (as --voice-levels parts does). The exhaust, intake and block are muted at the source by
/// EngineVoiceState.ExhaustMix, IntakeMix and BlockMix; the rest by their own mix fields. The idle lift
/// is off for both the full and muted passes, so every pass is the one voice's raw level and the
/// shares sum sensibly; the game-level table has the lift on.
///
///   --car-fronts cruise [preset ...] [speed=KMH] [throttle=X] [parts|noparts]
///                     [out=DIR] [tag=NAME] [ambient=C] [nowav] [trim=DB] [span=M]
///
/// speed= twice (or once) defaults to 30 and 50 km/h downtown. The voice count crosses over by
/// OpenFPS.Sound.Core.Merging.Share, the game's own rule, over a few metres. With no presets it measures the
/// city's routed traffic (maps/city.json).
/// </summary>
public static partial class CarFrontSpike
{
    /// <summary>The presets city.json's traffic drives, one of each (the map's routed vehicles, less the
    /// people walking). An instrument's default list, not a rule: pass presets to measure another town.</summary>
    private static readonly string[] CityTraffic =
    {
        "boxer4_street", "cummins_compound", "duramax_compound", "i4_compact", "i4_economy", "i4_midsize",
        "i4_sport_street", "i4_turbo", "i6_street", "mail_truck", "pickup_v8_flowmaster", "police_interceptor",
        "single", "step_van", "transit_bus", "v6", "v8_mild", "vtwin_slipon", "vtwin_stock",
    };

    private const float KerbMetres = 7.5f, EarMetres = 1.2f;
    // span=M lengthens the pass for listening: 30 m either side is two seconds at 110 km/h, too short to hear the car arrive.
    private static float CruiseHalfSpan = 30f;
    private const float WindowSeconds = 0.25f;

    private static int Cruise(string[] args)
    {
        bool parts = !args.Contains("noparts");
        var speeds = new List<float>();
        float single = Arg(args, "speed=") is { } sp && float.TryParse(sp, out var spv) ? spv : float.NaN;
        if (float.IsNaN(single)) { speeds.Add(30f); speeds.Add(50f); } else speeds.Add(single);
        float throttle = Arg(args, "throttle=") is { } th && float.TryParse(th, out var thv) ? thv : float.NaN;
        float ambient = Arg(args, "ambient=") is { } am && float.TryParse(am, out var amv) ? amv : float.NaN;
        string outDir = Arg(args, "out=") ?? Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".cache", "openfps-build", "car-fronts");
        string tag = Arg(args, "tag=") ?? "now";
        // The lab's 16-bit WAVs have no master limiter: trim=DB lowers every file alike (as the idle set does).
        if (float.TryParse(Arg(args, "span="), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var spn) && spn > 20f)
            CruiseHalfSpan = spn;
        cruiseTrimDb = float.TryParse(Arg(args, "trim="), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ctr) ? ctr : 0f;
        bool wav = !args.Contains("nowav");
        Directory.CreateDirectory(outDir);
        var names = args.Where(x => !x.StartsWith("--") && !x.Contains('=')
                                    && x is not ("parts" or "noparts" or "nowav" or "bands")).ToArray();
        if (names.Length == 0) names = CityTraffic;

        Console.WriteLine($"Cruising pass, listener at the kerb {KerbMetres:F1} m from the path, ear {EarMetres:F1} m; "
                          + $"game level ({LabHearing.Compression:F2} compression), A-weighted, dB SPL at the ear.");
        Console.WriteLine("Parts are the live voice with the idle lift off; the game total has it on.");
        foreach (float kmh in speeds)
        {
            float speed = kmh / 3.6f;
            Console.WriteLine($"\n=== {kmh:F0} km/h, the car from -{CruiseHalfSpan:F0} m to +{CruiseHalfSpan:F0} m ===\n");
            Console.WriteLine($"{"preset",-20} {"dir",-7} {"m",5} {"total",6} {"dBA",6} {"<200",6} {"200-2k",7} {">2k",6}   step in 200 ms");
            foreach (string n in names)
            {
                var v = MachineRegistry.VehicleFor(n);
                var pass = MeasurePass(v, speed, throttle, ambient, null, compensate: true);
                foreach (var (label, at) in Points())
                {
                    var band = pass.Bands(at);
                    string dir = at < 0f ? "coming" : "going";
                    var sd = at == -20f ? pass.StepDetail : default;
                    string step = at == -20f
                        ? $"   raw {sd.Raw:F1}, smooth {sd.Smooth:F1}, residual {sd.Residual:F1} dB at {sd.At:F2} s"
                        : "";
                    Console.WriteLine($"{n,-20} {dir,-7} {MathF.Abs(at),5:F0} {band.Total,6:F1} {band.A,6:F1} "
                                    + $"{band.Low,6:F1} {band.Mid,7:F1} {band.High,6:F1}{step}");
                    if (at == -20f) WriteSteps(outDir, n, tag, kmh, pass);
                }
                if (wav) WriteWavs(outDir, n, tag, kmh, pass);
                RadiationLine(v);
                var (oneIn, twoIn) = pass.Forms(pass.CrossSeconds);
                var (oneOut, twoOut) = pass.Forms(pass.SecondCross);
                Console.WriteLine($"{n,-20} HRTF: rear ILD {pass.RearIld:F1} dB, front ILD {pass.FrontIld:F1} dB; "
                                + $"ends separate under {Localisation.MergingDistance(pass.Separation):F1} m, "
                                + $"changing at {pass.CrossSeconds:F2} s and {pass.SecondCross:F2} s; "
                                + $"one/two voices {oneIn:F1}/{twoIn:F1} and {oneOut:F1}/{twoOut:F1} dBA; "
                                + $"fade {OpenFPS.Sound.Core.Merging.FadeMetres:F1} m ({OpenFPS.Sound.Core.Merging.FadeMetres / speed:F2} s); "
                                + $"engine {pass.Rpm:F0} rpm, gear {pass.Gear}, throttle {pass.Load:F2}");
                if (parts) PartTable(v, speed, throttle, ambient, pass);
                if (args.Contains("bands")) OctaveTable(v, speed, throttle, ambient);
            }
        }
        return 0;
    }

    private static IEnumerable<(string Label, float At)> Points()
    {
        yield return ("coming", -20f);
        yield return ("coming", -10f);
        yield return ("coming", -5f);
        yield return ("going", 5f);
        yield return ("going", 10f);
        yield return ("going", 20f);
    }

    /// <summary>One rendered pass: the mono total and the three outlet streams it is mixed from, the
    /// binaural mix, and the geometry and law the level is placed by.</summary>
    private sealed class Pass
    {
        public required float[] Mono, OneMono, TwoMono;
        public required float[] Stereo;
        public required float[] RearStereo, FrontStereo;
        public required float Speed, Seconds, Fade, Separation, OneGain, OneReference, TwoGain, TwoReference, Range;
        public required float Rpm, Load;
        public required int Gear;
        public required float CrossSeconds, SecondCross;
        public required VehicleProfile Vehicle;
        public float RearIld, FrontIld;

        public float ShareAt(float t)
        {
            // The game's own one-to-two voice change, from the same rule AudioWorld.ChooseFrontVoices
            // applies: OpenFPS.Sound.Core.Merging.Share, a cross-fade over a few metres at this distance.
            float e = -CruiseHalfSpan + Speed * t;
            return OpenFPS.Sound.Core.Merging.Share(Separation, MathF.Sqrt(KerbMetres * KerbMetres + e * e));
        }

        public BandWindow Bands(float at)
        {
            float t = (at + CruiseHalfSpan) / Speed;
            int half = (int)(WindowSeconds * Rate / 2);
            int from = (int)(t * Rate) - half;
            return BandsOf(Mono, from, 2 * half);
        }

        /// <summary>The one-voice and two-voice forms at a moment, each a quarter second, dBA: what the
        /// change moves between before any crossfade.</summary>
        public (float One, float Two) Forms(float t)
        {
            int half = (int)(WindowSeconds * Rate / 2), from = (int)(t * Rate) - half;
            return (BandsOf(OneMono, from, 2 * half).A, BandsOf(TwoMono, from, 2 * half).A);
        }

        public StepReport StepDetail
        {
            get
            {
                // The A-weighted level every 50 ms across a second either side of each voice-count
                // change. The raw series carries the engine's own pulses, so the step read here is the
                // change of a 200 ms average over any 200 ms (twenty 50 ms windows' worth), and the
                // residual against the same pass with the voice count frozen at one: a switch shows in
                // the residual even where the car's approach masks it.
                int hop = Rate / 20, win = Rate / 10;
                var level = new List<float>();
                var residualAt = new List<float>();
                var times = new List<float>();
                for (int c = win; c + win < Mono.Length; c += hop)
                {
                    float t = c / (float)Rate;
                    // The first second is still the engine settling after the warm-up; it is not the pass.
                    if (t < 1f) continue;
                    if (MathF.Min(MathF.Abs(t - CrossSeconds), MathF.Abs(t - SecondCross)) > 1.25f) continue;
                    float one = BandsOf(OneMono, c - win / 2, win).A;
                    float two = BandsOf(TwoMono, c - win / 2, win).A;
                    float g = BandsOf(Mono, c - win / 2, win).A;
                    float share = ShareAt(t);
                    level.Add(g);
                    residualAt.Add(g - ((1f - share) * one + share * two));
                    times.Add(t);
                }
                if (level.Count < 12) return default;
                var smooth = Moving(level);
                var residual = Moving(residualAt);
                float raw = 0f;
                float worstSmooth = 0f, at = 0f;
                int span = 4;                 // 200 ms
                for (int i = 0; i + span < level.Count; i++)
                    raw = MathF.Max(raw, MathF.Abs(level[i + span] - level[i]));
                for (int i = 0; i + span < smooth.Length; i++)
                {
                    float d = MathF.Abs(smooth[i + span] - smooth[i]);
                    if (d > worstSmooth) { worstSmooth = d; at = times[i]; }
                }
                float res = 0f;
                for (int i = 0; i + span < residual.Length; i++) res = MathF.Max(res, MathF.Abs(residual[i + span] - residual[i]));
                return new StepReport(raw, worstSmooth, res, at);
            }
        }

        // A 200 ms moving average of the 50 ms levels: the engine's pulses and the approach's slope
        // averaged out, a switch not.
        private static float[] Moving(List<float> x)
        {
            var y = new float[x.Count - 3];
            for (int i = 0; i < y.Length; i++) y[i] = (x[i] + x[i + 1] + x[i + 2] + x[i + 3]) * 0.25f;
            return y;
        }
    }

    private readonly record struct BandWindow(float Total, float A, float Low, float Mid, float High);
    private readonly record struct StepReport(float Raw, float Smooth, float Residual, float At);

    private static Pass MeasurePass(VehicleProfile v, float speed, float throttle, float ambient,
                                    Action<EngineVoiceState>? mute, bool compensate)
    {
        float seconds = 2f * CruiseHalfSpan / speed;
        var (mainOne, _, rpm, gear, load) = RenderTaps(v, speed, seconds, split: false, throttle, ambient, mute, compensate);
        var (rearTwo, frontTwo, _, _, _) = RenderTaps(v, speed, seconds, split: true, throttle, ambient, mute, compensate);
        int n = mainOne.Length;

        var level = DeclaredLevel(v);
        var (oneGain, oneReference) = LabHearing.Place(level, Separation(v));
        var (twoGain, twoReference) = LabHearing.Place(level);
        float range = LabHearing.AudibleRange(level);
        var sep = Separation(v);
        float ShareAt(float t)
        {
            float e = -CruiseHalfSpan + speed * t;
            return OpenFPS.Sound.Core.Merging.Share(sep, MathF.Sqrt(KerbMetres * KerbMetres + e * e));
        }
        var nose = new Vector3(0f, v.FrontTapHeight, v.FrontTapZ);

        // The game itself: the main voice carries the rear and what the front has not crossed over,
        // from between the compromise point and the tailpipe; the front voice carries the rest from
        // its own point. At every distance the two sum to the one voice's content.
        var main = HearMerged(rearTwo, frontTwo, speed, seconds, ShareAt, v.ExhaustOffset, v.ExhaustSlot,
                              oneGain, oneReference, twoGain, twoReference, range);
        var front = HearFrontShare(frontTwo, speed, seconds, ShareAt, nose, twoGain, twoReference, range);
        var mono = new float[n];
        for (int i = 0; i < n; i++) mono[i] = main.Mono[i] + front.Mono[i];

        // The two forms the change moves between, for the report, and each end HRTF'd on its own.
        var one = Hear(mainOne, v.ExhaustOffset, speed, seconds, oneGain, oneReference, range);
        var rear = Hear(rearTwo, v.ExhaustSlot, speed, seconds, twoGain, twoReference, range);
        var frontAlone = Hear(frontTwo, nose, speed, seconds, twoGain, twoReference, range);
        var twoMono = new float[n];
        for (int i = 0; i < n; i++) twoMono[i] = rear.Mono[i] + frontAlone.Mono[i];

        var p = new Pass
        {
            Mono = mono, OneMono = one.Mono, TwoMono = twoMono, Stereo = null!, RearStereo = null!, FrontStereo = null!,
            Speed = speed, Seconds = seconds, Fade = OpenFPS.Sound.Core.Merging.FadeMetres / speed, Separation = sep,
            OneGain = oneGain, OneReference = oneReference, TwoGain = twoGain, TwoReference = twoReference, Range = range,
            Rpm = rpm, Gear = gear, Load = load,
            CrossSeconds = (MathF.Sqrt(MathF.Max(0f, Localisation.MergingDistance(sep) * Localisation.MergingDistance(sep)
                                                  - KerbMetres * KerbMetres)) + CruiseHalfSpan) / speed,
            SecondCross = (CruiseHalfSpan - MathF.Sqrt(MathF.Max(0f, Localisation.MergingDistance(sep) * Localisation.MergingDistance(sep)
                                                  - KerbMetres * KerbMetres))) / speed,
            Vehicle = v,
        };
        var stMain = Binaural(main.Mono, main.Dir);
        var stFront = Binaural(front.Mono, front.Dir);
        var stRear = Binaural(rear.Mono, rear.Dir);
        var stFrontAlone = Binaural(frontAlone.Mono, frontAlone.Dir);
        var stereo = new float[n * 2];
        for (int i = 0; i < n; i++)
        {
            stereo[i * 2] = stMain[i * 2] + stFront[i * 2];
            stereo[i * 2 + 1] = stMain[i * 2 + 1] + stFront[i * 2 + 1];
        }
        p.Stereo = stereo; p.RearStereo = stRear; p.FrontStereo = stFrontAlone;
        // Every voice that passes the ear is binaural: each end's own render carries an interaural
        // difference, which a mono voice would not (and which a missing phonon library could not make).
        int a0 = (int)((p.CrossSeconds - 1f) * Rate), a1 = (int)((p.CrossSeconds + 1f) * Rate);
        p.RearIld = Ild(stRear, Math.Max(0, a0), Math.Min(n, a1));
        p.FrontIld = Ild(stFrontAlone, Math.Max(0, a0), Math.Min(n, a1));
        return p;
    }

    /// <summary>The main voice as the game now places it: rear plus the front the front voice has not
    /// taken, from between the compromise point and the tailpipe, its placement widening back to the
    /// one voice's as the share falls.</summary>
    private static Stream HearMerged(float[] rear, float[] front, float speed, float seconds,
                                     Func<float, float> shareAt, Vector3 oneLocal, Vector3 twoLocal,
                                     float oneGain, float oneReference, float twoGain, float twoReference, float range)
    {
        int n = rear.Length;
        var mono = new float[n];
        var dir = new Phonon.IPLVector3[n];
        var lis = new Vector3(0f, EarMetres, -KerbMetres);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, te = t, share = 0f;
            Vector3 p = default;
            for (int k = 0; k < 3; k++)
            {
                share = shareAt(te);
                var local = Vector3.Lerp(oneLocal, twoLocal, share);
                p = new Vector3(-CruiseHalfSpan + speed * te + local.Z, local.Y, -local.X);
                te = t - Vector3.Distance(p, lis) / C;
            }
            float d = Vector3.Distance(p, lis);
            float x = te * Rate;
            int i0 = (int)MathF.Floor(x);
            if (i0 < 0 || i0 + 1 >= n) continue;
            float fr = x - i0;
            float content = rear[i0] * (1f - fr) + rear[i0 + 1] * fr
                          + (front[i0] * (1f - fr) + front[i0 + 1] * fr) * MathF.Sqrt(1f - share);
            // Gain and reference together, as AudioWorld blends them: the product is held, so a
            // distance beyond both extents plays the one voice's level all the way through the fade.
            float reference = oneReference + (twoReference - oneReference) * share;
            float gain = (oneGain * oneReference + (twoGain * twoReference - oneGain * oneReference) * share)
                       / MathF.Max(1e-6f, reference);
            float spread = Loudness.RenderedGain(gain, reference, range, d) * MasterGain
                         * OpenFPS.Sound.Core.AudioPhysics.ConvectiveGain(lis, p, new Vector3(speed, 0f, 0f), C);
            mono[i] = content * spread;
            var rel = Vector3.Normalize(p - lis);
            dir[i] = new Phonon.IPLVector3 { x = rel.X, y = rel.Y, z = -rel.Z };
        }
        return new Stream { Mono = mono, Dir = dir };
    }

    /// <summary>The front voice as the game places it: its share of the front tap from its own point.</summary>
    private static Stream HearFrontShare(float[] front, float speed, float seconds, Func<float, float> shareAt,
                                         Vector3 local, float gain, float reference, float range)
    {
        int n = front.Length;
        var mono = new float[n];
        var dir = new Phonon.IPLVector3[n];
        var lis = new Vector3(0f, EarMetres, -KerbMetres);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, te = t, share = 0f;
            Vector3 p = default;
            for (int k = 0; k < 3; k++)
            {
                p = new Vector3(-CruiseHalfSpan + speed * te + local.Z, local.Y, -local.X);
                te = t - Vector3.Distance(p, lis) / C;
            }
            share = shareAt(te);
            float d = Vector3.Distance(p, lis);
            float x = te * Rate;
            int i0 = (int)MathF.Floor(x);
            if (i0 < 0 || i0 + 1 >= n) continue;
            float fr = x - i0;
            float content = (front[i0] * (1f - fr) + front[i0 + 1] * fr) * MathF.Sqrt(share);
            mono[i] = content * Loudness.RenderedGain(gain, reference, range, d) * MasterGain
                    * OpenFPS.Sound.Core.AudioPhysics.ConvectiveGain(lis, p, new Vector3(speed, 0f, 0f), C);
            var rel = Vector3.Normalize(p - lis);
            dir[i] = new Phonon.IPLVector3 { x = rel.X, y = rel.Y, z = -rel.Z };
        }
        return new Stream { Mono = mono, Dir = dir };
    }

    /// <summary>One voice's whole engine (split: false) or its two taps (split: true) at game level
    /// (full scale 1) or physical pascals.</summary>
    private static (float[] Main, float[] Front, float Rpm, int Gear, float Load) RenderTaps(
                                                           VehicleProfile v, float speed, float seconds, bool split,
                                                           float throttle, float ambient,
                                                           Action<EngineVoiceState>? mute, bool compensate,
                                                           float halfSpan = float.NaN)
    {
        if (float.IsNaN(halfSpan)) halfSpan = CruiseHalfSpan;
        var voice = new EngineVoiceState(v, Rate, 11)
        {
            Hearing = LabHearing, TargetSpeed = speed, SplitVoices = split, CompensateLevel = compensate,
            AmbientCelsius = ambient,
        };
        voice.ThrottleOverride = throttle;
        mute?.Invoke(voice);
        voice.PlaceAtSpeed(speed);
        voice.Revive();
        voice.Engine.Lab = MakeLab(v, null);
        var tap = new EngineTapState(voice);
        int warm = (int)(1.5f * Rate / Block);
        int blocks = (int)(seconds * Rate / Block), n = blocks * Block;
        var fb = new float[Block]; var rb = new float[Block];
        var main = new float[n]; var front = new float[n];
        Vector3 placed = split ? v.ExhaustSlot : v.ExhaustOffset;
        for (int b = 0; b < warm + blocks; b++)
        {
            float t = (b - warm) * Block / (float)Rate;
            Vector3 local = new(KerbMetres, EarMetres, -(-halfSpan + speed * t));
            voice.SetListener(local - placed);
            voice.Produce();
            tap.Render(fb);
            voice.Consume(rb);
            if (b < warm) continue;
            for (int i = 0; i < Block; i++)
            {
                main[(b - warm) * Block + i] = rb[i];
                front[(b - warm) * Block + i] = fb[i];
            }
        }
        return (main, front, voice.Engine.Rpm, voice.Driveline.Gear, voice.Engine.Throttle);
    }

    private sealed class Stream
    {
        public required float[] Mono;
        public required Phonon.IPLVector3[] Dir;
    }

    /// <summary>One outlet heard from where it is when each sample was emitted: flight time by
    /// iteration (the Doppler is in it), the law's gain at that distance times the convective gain
    /// (AudioPhysics.ConvectiveGain, as the mixer gives it), and the direction the spatialiser gets,
    /// facing the road (+N).</summary>
    private static Stream Hear(float[] src, Vector3 local, float speed, float seconds,
                               float gain, float reference, float range)
    {
        int n = src.Length;
        var mono = new float[n];
        var dir = new Phonon.IPLVector3[n];
        var lis = new Vector3(0f, EarMetres, -KerbMetres);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)Rate, te = t;
            Vector3 p = default;
            for (int k = 0; k < 3; k++)
            {
                float e = -CruiseHalfSpan + speed * te;
                p = new Vector3(e + local.Z, local.Y, -local.X);
                te = t - Vector3.Distance(p, lis) / C;
            }
            float d = Vector3.Distance(p, lis);
            float x = te * Rate;
            int i0 = (int)MathF.Floor(x);
            if (i0 < 0 || i0 + 1 >= n) continue;
            float fr = x - i0;
            float spread = Loudness.RenderedGain(gain, reference, range, d) * MasterGain
                         * OpenFPS.Sound.Core.AudioPhysics.ConvectiveGain(lis, p, new Vector3(speed, 0f, 0f), C);
            mono[i] = (src[i0] * (1f - fr) + src[i0 + 1] * fr) * spread;
            var rel = Vector3.Normalize(p - lis);
            dir[i] = new Phonon.IPLVector3 { x = rel.X, y = rel.Y, z = -rel.Z };
        }
        return new Stream { Mono = mono, Dir = dir };
    }

    private static float[] Binaural(float[] mono, Phonon.IPLVector3[] dir)
        => PassBySpike.Render(mono, dir, 256, Phonon.IPL_HRTFINTERPOLATION_BILINEAR);

    /// <summary>Left against right energy over a stretch, dB: what an HRTF'd voice at the side has.</summary>
    private static float Ild(float[] stereo, int from, int to)
    {
        double l = 0, r = 0;
        for (int i = from; i < to; i++) { l += stereo[i * 2] * (double)stereo[i * 2]; r += stereo[i * 2 + 1] * (double)stereo[i * 2 + 1]; }
        return 10f * MathF.Log10((float)Math.Max(1e-20, l) / (float)Math.Max(1e-20, r));
    }

    /// <summary>The law's level, dB, and the three bands' A-weighted? no: unweighted band levels, over
    /// one window of a mono pass.</summary>
    private static BandWindow BandsOf(float[] x, int from, int count)
    {
        int n = 1; while (n * 2 <= count) n *= 2;
        if (from < 0) from = 0;
        if (from + n > x.Length) from = x.Length - n;
        var re = new double[n]; var im = new double[n];
        for (int i = 0; i < n; i++) re[i] = x[from + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1)));
        Fft(re, im);
        double ms = 0;
        for (int i = 0; i < n; i++) ms += x[from + i] * (double)x[from + i];
        ms /= n;
        var p = new double[n / 2];
        double sum = 0;
        for (int k = 1; k < n / 2; k++) { p[k] = re[k] * re[k] + im[k] * im[k]; sum += p[k]; }
        double total = 0, a = 0, low = 0, mid = 0, high = 0;
        for (int k = 1; k < n / 2; k++)
        {
            double e = p[k] / Math.Max(1e-30, sum) * ms, f = k * (double)Rate / n;
            total += e;
            double f2 = f * f;
            double ra = 12194.0 * 12194 * f2 * f2 / ((f2 + 20.6 * 20.6) * Math.Sqrt((f2 + 107.7 * 107.7) * (f2 + 737.9 * 737.9)) * (f2 + 12194.0 * 12194));
            a += e * ra * ra * Math.Pow(10, 0.2);
            if (f < 200.0) low += e;
            else if (f <= 2000.0) mid += e;
            else high += e;
        }
        float Db(double e) => (float)(10 * Math.Log10(e / 4e-10 + 1e-30));
        return new BandWindow(Db(total), Db(a), Db(low), Db(mid), Db(high));
    }

    private static float Separation(VehicleProfile v)
        => Vector3.Distance(v.ExhaustSlot, new Vector3(0f, v.FrontTapHeight, v.FrontTapZ));

    /// <summary>The exhaust pipe's own gains at the two 20 m points, and the body shadow alone under them:
    /// low / mid / high band, dB. Where a cruise's coming is under its going, this says whether it is the
    /// pipe's aim or the body that does it.</summary>
    private static void RadiationLine(VehicleProfile v)
    {
        var rad = new ExhaustRadiation(v, Rate);
        string Gain(Vector3 listener)
        {
            rad.Aim(listener);
            var (l, m, h) = rad.Target;
            return $"{20 * MathF.Log10(MathF.Max(1e-6f, l)),6:F1} {20 * MathF.Log10(MathF.Max(1e-6f, m)),6:F1} "
                 + $"{20 * MathF.Log10(MathF.Max(1e-6f, h)),6:F1}";
        }
        var body = new Vector3(v.WidthMetres, v.HeightMetres, v.LengthMetres);
        var exit = new ExhaustRadiation(v, Rate).Exit;
        string Shadow(Vector3 listener)
        {
            var (l, m, h) = ExhaustRadiation.BodyShadow(exit, listener, body, C);
            return $"{20 * MathF.Log10(MathF.Max(1e-6f, l)),6:F1} {20 * MathF.Log10(MathF.Max(1e-6f, m)),6:F1} "
                 + $"{20 * MathF.Log10(MathF.Max(1e-6f, h)),6:F1}";
        }
        var coming = new Vector3(KerbMetres, EarMetres, CruiseHalfSpan);
        var going = new Vector3(KerbMetres, EarMetres, -CruiseHalfSpan);
        Console.WriteLine($"  pipe at 20 m (low/mid/high dB): coming {Gain(coming)}, going {Gain(going)}; "
                        + $"body coming {Shadow(coming)}, going {Shadow(going)}");
    }

    /// <summary>The level the game places the machine by (AudioWorld.DeclaredLevel).</summary>
    private static float DeclaredLevel(VehicleProfile v)
        => v.SourceLevelDb > 0f ? v.SourceLevelDb : 105f;

    private static void PartTable(VehicleProfile v, float speed, float throttle, float ambient, Pass full)
    {
        // The parts are measured on the voice without the idle lift, so muting one does not make the
        // lift turn the others up.
        var raw = MeasurePass(v, speed, throttle, ambient, null, compensate: false);
        var mutes = new (string Name, Action<EngineVoiceState> Mute, bool Exists)[]
        {
            ("exhaust", s => s.ExhaustMix = 0f, true),
            ("intake", s => s.IntakeMix = 0f, true),
            ("block", s => s.BlockMix = 0f, true),
            ("body", s => s.BodyMix = 0f, true),
            ("bay", s => s.BayLeakage = 0f, v.EngineBayLeakage > 0f),
            ("fan", s => s.FanMix = 0f, v.CoolingFan != null),
            ("tyres", s => s.TyreMix = 0f, true),
        };
        var ats = new[] { -20f, -10f, -5f, 5f, 10f, 20f };
        var worth = new float[mutes.Length, ats.Length];
        var withoutPart = new Pass[mutes.Length];
        for (int m = 0; m < mutes.Length; m++)
        {
            if (!mutes[m].Exists) { for (int a = 0; a < ats.Length; a++) worth[m, a] = float.NaN; continue; }
            var without = withoutPart[m] = MeasurePass(v, speed, throttle, ambient, mutes[m].Mute, compensate: false);
            for (int a = 0; a < ats.Length; a++) worth[m, a] = raw.Bands(ats[a]).A - without.Bands(ats[a]).A;
        }
        string points = string.Join(", ", ats.Select(a => $"{a:+0;-0} m {raw.Bands(a).A:F1}"));
        Console.WriteLine($"  parts at {points} dBA (live voice, lift off); each part's worth:");
        Console.Write($"  {"",-12}");
        foreach (var (name, _, _) in mutes) Console.Write($" {name,8}");
        Console.Write("\n");
        foreach (var (label, index) in new[] { ("20 m coming", 0), ("10 m coming", 1), ("5 m coming", 2), ("5 m going", 3), ("10 m going", 4), ("20 m going", 5) })
        {
            Console.Write($"  {label,-12}");
            for (int m = 0; m < mutes.Length; m++)
                Console.Write(float.IsNaN(worth[m, index]) ? $" {"—",8}" : $" {worth[m, index],8:F1}");
            Console.Write("\n");
        }
        // The firing note against the tyre bed, under 200 Hz: the pipe muted is the tyres and the body,
        // the tyres muted is the powertrain. The note telling a petrol car from an electric one is the
        // difference that matters on approach.
        int pipe = Array.FindIndex(mutes, m => m.Name == "exhaust"), tyres = Array.FindIndex(mutes, m => m.Name == "tyres");
        foreach (float at in new[] { -20f, 20f })
            Console.WriteLine($"  low band at {MathF.Abs(at):F0} m {(at < 0 ? "coming" : "going")}: total {raw.Bands(at).Low:F1}, "
                            + $"pipe muted {withoutPart[pipe].Bands(at).Low:F1}, tyres muted {withoutPart[tyres].Bands(at).Low:F1} dB");
        _ = full;
    }

    /// <summary>Each part ALONE (every other mix muted, idle lift off) in A-weighted octave bands at 10 m coming
    /// and going, with the engine parts together and the tyres: what each source puts in the game's mix, band by
    /// band, to set against CNOSSOS-EU's rolling and propulsion power (docs/LOUDNESS_AT_THE_EAR.md section 5).</summary>
    private static void OctaveTable(VehicleProfile v, float speed, float throttle, float ambient)
    {
        var parts = new (string Name, Action<EngineVoiceState> Keep)[]
        {
            // The block and the intake leave only through the bay (EngineBayLeakage) and the body rings from the
            // pipe's signal, so each is isolated by muting every other source and keeping its own route open.
            ("exhaust", s => { s.IntakeMix = 0; s.BlockMix = 0; s.BodyMix = 0; s.BayLeakage = 0; s.FanMix = 0; s.TyreMix = 0; }),
            ("pipe+body", s => { s.IntakeMix = 0; s.BlockMix = 0; s.BayLeakage = 0; s.FanMix = 0; s.TyreMix = 0; }),
            ("intake", s => { s.ExhaustMix = 0; s.BlockMix = 0; s.BodyMix = 0; s.FanMix = 0; s.TyreMix = 0; }),
            ("block", s => { s.ExhaustMix = 0; s.IntakeMix = 0; s.BodyMix = 0; s.FanMix = 0; s.TyreMix = 0; }),
            ("fan", s => { s.ExhaustMix = 0; s.IntakeMix = 0; s.BlockMix = 0; s.BodyMix = 0; s.BayLeakage = 0; s.TyreMix = 0; }),
            ("tyres", s => { s.ExhaustMix = 0; s.IntakeMix = 0; s.BlockMix = 0; s.BodyMix = 0; s.BayLeakage = 0; s.FanMix = 0; }),
            ("engine", s => { s.TyreMix = 0; }),
            ("all", s => { }),
        };
        Console.WriteLine($"  octave bands, A-weighted dB at the ear, each part alone (63 125 250 500 1k 2k 4k 8k | dBA):");
        foreach (float at in new[] { -10f, 10f })
        {
            foreach (var (name, keep) in parts)
            {
                if (name == "fan" && v.CoolingFan == null) continue;
                var pass = MeasurePass(v, speed, throttle, ambient, keep, compensate: false);
                var o = OctaveA(pass.Mono, pass.Speed, at);
                Console.WriteLine($"  {(at < 0 ? "coming" : "going"),-6} {Math.Abs(at):F0} m {name,-8} "
                                + string.Join(" ", o.Bands.Select(b => $"{b,5:F1}")) + $" | {o.A,5:F1}");
            }
        }
        // The same parts where they are made: the one voice's own signal is pascals over PascalsAtFullScale at
        // a metre, no law and no distance, so this is each part's sound pressure level at 1 m (free field,
        // the car abeam), the figure CNOSSOS-EU's power levels give less 8 dB.
        Console.WriteLine($"  at 1 m, dB SPL A-weighted (PascalsAtFullScale {v.PascalsAtFullScale:F0} Pa), the car abeam:");
        float scale = 20f * MathF.Log10(v.PascalsAtFullScale);
        foreach (var (name, keep) in parts)
        {
            if (name == "fan" && v.CoolingFan == null) continue;
            var (src, _, _, _, _) = RenderTaps(v, speed, 2f * CruiseHalfSpan / speed, split: false, throttle, ambient, keep, compensate: false);
            var o = OctaveA(src, speed, 0f, scale);
            Console.WriteLine($"  1 m {name,-9} " + string.Join(" ", o.Bands.Select(b => $"{b,5:F1}")) + $" | {o.A,5:F1}");
        }
    }

    private static (float[] Bands, float A) OctaveA(float[] x, float speed, float at, float scaleDb = 0f,
                                                    float halfSpan = float.NaN)
    {
        if (float.IsNaN(halfSpan)) halfSpan = CruiseHalfSpan;
        float t = (at + halfSpan) / speed;
        int count = (int)(WindowSeconds * Rate);
        int n = 1; while (n * 2 <= count) n *= 2;
        int from = Math.Clamp((int)(t * Rate) - n / 2, 0, x.Length - n);
        var re = new double[n]; var im = new double[n];
        for (int i = 0; i < n; i++) re[i] = x[from + i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1)));
        Fft(re, im);
        double ms = 0; for (int i = 0; i < n; i++) ms += x[from + i] * (double)x[from + i];
        ms /= n;
        double sum = 0; for (int k = 1; k < n / 2; k++) sum += re[k] * re[k] + im[k] * im[k];
        var centres = new[] { 63.0, 125, 250, 500, 1000, 2000, 4000, 8000 };
        var e = new double[8]; double aTotal = 0;
        for (int k = 1; k < n / 2; k++)
        {
            double f = k * (double)Rate / n, f2 = f * f;
            double ra = 12194.0 * 12194 * f2 * f2 / ((f2 + 20.6 * 20.6) * Math.Sqrt((f2 + 107.7 * 107.7) * (f2 + 737.9 * 737.9)) * (f2 + 12194.0 * 12194));
            double w = ra * ra * Math.Pow(10, 0.2);
            double en = (re[k] * re[k] + im[k] * im[k]) / Math.Max(1e-30, sum) * ms * w;
            aTotal += en;
            for (int b = 0; b < 8; b++)
                if (f >= centres[b] / Math.Sqrt(2) && f < centres[b] * Math.Sqrt(2)) { e[b] += en; break; }
        }
        float Db(double v) => (float)(10 * Math.Log10(v / 4e-10 + 1e-30)) + scaleDb;
        return (e.Select(Db).ToArray(), Db(aTotal));
    }

    private static float cruiseTrimDb;

    private static void WriteWavs(string outDir, string preset, string tag, float kmh, Pass p)
    {
        float trim = MathF.Pow(10f, cruiseTrimDb / 20f);
        int n = p.Stereo.Length / 2, middle = n / 2;
        var coming = new float[middle * 2];
        var going = new float[(n - middle) * 2];
        Array.Copy(p.Stereo, 0, coming, 0, coming.Length);
        Array.Copy(p.Stereo, middle * 2, going, 0, going.Length);
        if (trim != 1f)
        {
            for (int i = 0; i < coming.Length; i++) coming[i] *= trim;
            for (int i = 0; i < going.Length; i++) going[i] *= trim;
        }
        PassBySpike.Wav(Path.Combine(outDir, $"{preset}_{tag}_cruise{kmh:F0}_coming.wav"), coming);
        PassBySpike.Wav(Path.Combine(outDir, $"{preset}_{tag}_cruise{kmh:F0}_going.wav"), going);
        var whole = new float[p.Stereo.Length];
        for (int i = 0; i < whole.Length; i++) whole[i] = p.Stereo[i] * trim;
        PassBySpike.Wav(Path.Combine(outDir, $"{preset}_{tag}_cruise{kmh:F0}_pass.wav"), whole);
    }

    private static void WriteSteps(string outDir, string preset, string tag, float kmh, Pass p)
    {
        using var w = new StreamWriter(Path.Combine(outDir, $"{preset}_{tag}_cruise{kmh:F0}_steps.csv"));
        w.WriteLine("time_s,dBA");
        int hop = Rate / 20, win = Rate / 10;
        for (int c = win; c + win < p.Mono.Length; c += hop)
            w.WriteLine($"{c / (float)Rate:F3},{BandsOf(p.Mono, c - win / 2, win).A:F3}");
    }
}
