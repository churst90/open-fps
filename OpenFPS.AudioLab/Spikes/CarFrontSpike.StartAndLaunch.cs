using System.Numerics;
using OpenFPS.Models;
using OpenFPS.Native.SteamAudio;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// `--start-launch [preset ...] out=DIR [tag=NAME] [trim=DB] [side=M] [crank-only]`: a car started from cold and driven
/// off, heard from the kerb beside it. The key turned (the starter cranks until the engine catches), idle,
/// two blips in neutral, idle, then into first and away at full throttle through the gears; and a second
/// file of a start, an idle and the key turned off. Rendered through VehicleSynth at the level the game
/// plays it (the vehicle's pascals over its PascalsAtFullScale, the placement gain and the master, as
/// <see cref="Spread"/>), each tap heard from where the car was when it sounded, binaurally. The levers
/// come from the environment, so one run off and one on make a pair at one gain.
/// </summary>
public static partial class CarFrontSpike
{
    public static int StartAndLaunch(string[] args)
    {
        var names = args.Where(a => !a.StartsWith("--") && !a.Contains('=') && VehicleProfile.Presets.ContainsKey(a)).ToList();
        if (names.Count == 0) names = new() { "v8_bigcam", "v10", "v12", "v8_flatplane", "diesel_truck" };
        string dir = Arg(args, "out=") ?? ".";
        string tag = Arg(args, "tag=") ?? "now";
        float trim = MathF.Pow(10f, (float.TryParse(Arg(args, "trim="), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float trimDb) ? trimDb : 0f) / 20f);
        float side = float.TryParse(Arg(args, "side="), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out float sd) ? sd : 3f;
        Directory.CreateDirectory(dir);
        foreach (var n in names)
        {
            var v = VehicleProfile.ByName(n);
            float rated = EngineRating.RatedRpm(v.Engine);
            if (System.Environment.GetEnvironmentVariable("LAB_STARTER") != "0") Console.WriteLine($"   [{n}] {CrankingBench(v, args.Contains("trace"))}");
            if (args.Contains("crank-only")) continue;
            // A diesel truck's two blips are lower and its pull longer: the orders are on the engine's own scale.
            var launch = new List<DriveOrder>
            {
                new(DriverAction.Off, 0.5f),
                new(DriverAction.Idling, 5f),
                new(DriverAction.Revving, 2f, 0.45f * rated),
                new(DriverAction.Idling, 2.5f),
                new(DriverAction.Revving, 2.4f, 0.7f * rated),
                new(DriverAction.Idling, 3f),
                new(DriverAction.Accelerating, v.MassKg > 6000f ? 14f : 9f, 45f),
            };
            float idle = float.TryParse(Arg(args, "idle="), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float idleSec) ? idleSec : 6f;
            var startStop = new List<DriveOrder>
            {
                new(DriverAction.Off, 0.5f),
                new(DriverAction.Idling, idle),
                new(DriverAction.ShuttingDown, 3.5f),
            };
            foreach (var (what, orders) in new[] { ("launch", launch), ("startstop", startStop) })
            {
                var lab = MakeLab(v, null);
                // The tailpipes heard from where the listener stands at the key, in the frame of the exhaust part.
                var at = new Vector3(side, 1.2f - v.ExhaustSlot.Y, -v.ExhaustSlot.Z);
                var r = VehicleSynth.Render(v, orders, seed: 5, listener: at, mix: null, lab: lab);
                foreach (var line in r.Log) if (line.Contains("s  ")) Console.WriteLine($"   [{n} {what}] {line.Trim()}");
                Console.WriteLine($"   [{n} {what}] {Starts(r)}");
                var st = HeardFromKerb(v, r, side, trim);
                string file = $"{n}_{what}_{tag}.wav";
                PassBySpike.Wav(Path.Combine(dir, file), st);
                double e = 0; float peak = 0; int clip = 0;
                foreach (var y in st) { e += (double)y * y; peak = MathF.Max(peak, MathF.Abs(y)); if (MathF.Abs(y) >= 0.999f) clip++; }
                Console.WriteLine($"{file,-40} rms {10 * Math.Log10(e / st.Length + 1e-30),6:F1} dBFS  peak {20 * Math.Log10(peak + 1e-9),6:F1}  clipped {clip}");
            }
        }
        return 0;
    }

    /// <summary>The starter on its own, ignition off, for three seconds: the cranking speed it settles at
    /// against the declared one, the current and the volts at its terminal.</summary>
    static string CrankingBench(VehicleProfile v, bool trace = false)
    {
        var lab = MakeLab(v, null);
        var e = new EngineSynth(v.Engine) { Lab = lab, Ignition = false, Starter = true };
        int rate = RenderRate.Default, n = 3 * rate;
        double rpm = 0, amps = 0; float peak = 0f, low = 99f, lo = 1e9f, hi = 0f;
        int count = 0;
        for (int i = 0; i < n; i++)
        {
            e.Step();
            peak = MathF.Max(peak, e.StarterAmps);
            if (i < rate) continue;
            rpm += e.Rpm; amps += e.StarterAmps; low = MathF.Min(low, e.StarterVolts);
            lo = MathF.Min(lo, e.Rpm); hi = MathF.Max(hi, e.Rpm); count++;
        }
        // Then a start: ignition on, the driver holding the starter as the law says, until it lets go.
        var s = new EngineSynth(v.Engine) { Lab = MakeLab(v, null) };
        float dt = 1f / rate, released = -1f, relRpm = 0f;
        for (int i = 0; i < 12 * rate && released < 0f; i++)
        {
            s.Starter = s.HoldStarter(true, dt);
            s.Throttle = s.Starter ? s.StartingPedal : 0f;
            if (i > 0 && !s.Starter) { released = i * dt; relRpm = s.Rpm; }
            s.Step();
            if (trace && i % (rate / 20) == 0) Console.WriteLine($"     {i * dt:F2} s  {s.Rpm,5:F0} rpm  MAP {s.ManifoldBar * 101.3f,4:F0} kPa  phi {s.CarbPhi:F2}  film {s.CarbFilmGrams:F2} g  {s.CarbCircuits}  starter {s.Starter}");
        }
        double air = 0, idleRpm = 0, phi = 0, map = 0; int m = 0;
        float idleLo = 1e9f, idleHi = 0f;
        // Long enough for a carburettor's screws to be set on the running idle (EngineSynth.ScrewAir) and the idle to settle on them.
        // Long enough for the set (the Charger needs about 49 s), so the renders after the bench start on it.
        int idleSeconds = LabOn("LAB_SCREW") ? 70 : 10;
        for (int i = 0; i < idleSeconds * rate; i++)
        {
            s.Starter = s.HoldStarter(true, dt);
            s.Throttle = 0f;
            s.Step();
            if (trace && i % (rate / 4) == 0) Console.WriteLine($"     idle {i * dt:F2} s  {s.Rpm,5:F0} rpm  MAP {s.ManifoldBar * 101.3f,4:F0} kPa  phi {s.CarbPhi:F2}  film {s.CarbFilmGrams:F2} g  {s.CarbCircuits}  {s.CarbScrewState}");
            if (i > (idleSeconds - 4) * rate)
            {
                air += s.IdleAirOverBypass; idleRpm += s.Rpm; phi += s.CarbPhi; map += s.ManifoldBar; m++;
                idleLo = MathF.Min(idleLo, s.Rpm); idleHi = MathF.Max(idleHi, s.Rpm);
            }
        }
        string carb = s.CarbPhi > 0f ? $", mixture {phi / m:F2}, film {s.CarbFilmGrams:F1} g, MAP {map / m * 101.3:F0} kPa" + (s.CarbScrewState.Length > 0 ? $", screws {s.CarbScrewState}" : "") : "";
        return $"idle {idleRpm / m:F0} rpm ({idleLo:F0}-{idleHi:F0}; declared {v.Engine.IdleRpm:F0}) on {air / m:F2} of the bypass{carb}; cranks at {rpm / count:F0} rpm ({lo:F0}-{hi:F0}; declared {v.Engine.CrankingRpm:F0}), {amps / count:F0} A mean, {peak:F0} A inrush, "
             + $"{low:F1} V at the motor at worst, free {e.StarterFreeRpm:F0} rpm; {v.Engine.Starting.Control} let go at "
             + (released < 0f ? "never" : $"{released:F2} s, {relRpm:F0} rpm");
    }

    /// <summary>When the engine caught, from the rpm trace: the first moment after the key that it ran past
    /// 400 rpm, which no starter reaches.</summary>
    static string Starts(VehicleRender r)
    {
        int key = r.OrderStart.Length > 1 ? r.OrderStart[1] : 0;
        for (int i = key; i < r.Rpm.Length; i++)
            if (r.Rpm[i] > 400f)
                return $"key at {key / (float)r.SampleRate:F2} s, caught (past 400 rpm) at {i / (float)r.SampleRate:F2} s, {(i - key) / (float)r.SampleRate:F2} s after the key";
        return $"key at {key / (float)r.SampleRate:F2} s, never passed 400 rpm";
    }

    /// <summary>
    /// The render heard from the kerb: the car starts with its centre abeam of the listener, <paramref name="side"/>
    /// metres away, and drives off along +E (to the listener's right). Rear tap = exhaust, front tap = intake and
    /// block (which carries the starter), tyres at the car's centre. Each is delayed by its own flight time,
    /// spread as the game places the vehicle, and panned by the HRTF from where it was.
    /// </summary>
    static float[] HeardFromKerb(VehicleProfile v, VehicleRender r, float side, float trim)
    {
        int n = r.Exhaust.Length;
        float g = r.PascalsPerUnit / MathF.Max(1f, v.PascalsAtFullScale) * trim;
        var lis = new Vector3(0f, 1.2f, -side);   // (E, H, N)
        Vector3 World(Vector3 local, int i) => new(r.Distance[i] + local.Z, local.Y, -local.X);
        var tyrePos = new Vector3(0f, 0.3f, 0f);
        float[] Hear(float[] a, float[]? b, Vector3 local, out Phonon.IPLVector3[] dir)
        {
            var dst = new float[n];
            dir = new Phonon.IPLVector3[n];
            for (int i = 0; i < n; i++)
            {
                // The emission time, by iterating the flight time; the car moves slowly against sound.
                float x = i;
                Vector3 p = World(local, i);
                for (int k = 0; k < 3; k++)
                {
                    x = i - Vector3.Distance(p, lis) / C * r.SampleRate;
                    p = World(local, Math.Clamp((int)x, 0, n - 1));
                }
                int i0 = (int)MathF.Floor(x);
                var rel = Vector3.Normalize(p - lis);
                dir[i] = new Phonon.IPLVector3 { x = rel.X, y = rel.Y, z = -rel.Z };
                if (i0 < 0 || i0 + 1 >= n) continue;
                float fr = x - i0;
                float s0 = a[i0] + (b?[i0] ?? 0f), s1 = a[i0 + 1] + (b?[i0 + 1] ?? 0f);
                dst[i] = (s0 * (1f - fr) + s1 * fr) * g * Spread(v, Vector3.Distance(p, lis));
            }
            return dst;
        }
        var rear = Hear(r.Exhaust, null, v.ExhaustSlot, out var dRear);
        var front = Hear(r.Intake, null, FrontTap(v), out var dFront);
        var tyres = Hear(r.Tyres, null, tyrePos, out var dTyres);
        if (Game)
        {
            // The game lifts a voice running under its declared level (EngineVoiceState's idle lift); without it an
            // idle in these files was 10 to 20 dB under what the game plays.
            var lift = IdleLift(v, r);
            for (int i = 0; i < n; i++) { rear[i] *= lift[i]; front[i] *= lift[i]; tyres[i] *= lift[i]; }
        }
        var st = Binaural(rear, dRear, front, dFront);
        var tt = PassBySpike.Render(tyres, dTyres, 256, Phonon.IPL_HRTFINTERPOLATION_BILINEAR);
        for (int i = 0; i < st.Length && i < tt.Length; i++) st[i] += tt[i];
        if (Game)
        {
            // The master's limiter, as the game ends its mix (MasterGain above already holds its makeup).
            var limiter = new OpenFPS.Audio.Fmod.TruePeakLimiter(r.SampleRate);
            var limited = new float[st.Length];
            float most = 0f;
            for (int s = 0; s < st.Length; s += 1024)
            {
                int c = Math.Min(1024, st.Length - s);
                limiter.Process(st.AsSpan(s, c), limited.AsSpan(s, c), 2);
                most = MathF.Max(most, limiter.ReductionDb);
            }
            Console.WriteLine($"   limiter: most reduction {most:F1} dB");
            return limited;
        }
        return st;
    }

    /// <summary>The game's idle lift per sample, as the engine voice works it: the machine's level at a metre over half a
    /// second and its spectrum, through EngineProcessor.LiftDb at the road vehicle's working distance, ramped per block.</summary>
    static float[] IdleLift(VehicleProfile v, VehicleRender r)
    {
        int n = r.Exhaust.Length, block = 512;
        var gain = new float[n];
        var bands = new OpenFPS.Sound.Hearing.LiveBands(r.SampleRate);
        var buf = new float[block];
        float working = ModelKindTable.WorkingDistanceOf(ModelKindTable.IdOf(ModelSynth.Engine, ""));
        float a = 1f - MathF.Exp(-block / (0.5f * r.SampleRate));
        double levelMs = 0;
        float liftDb = 0f, now = 1f;
        OpenFPS.Sound.Hearing.Timbre? timbre = null;
        for (int s = 0; s < n; s += block)
        {
            int c = Math.Min(block, n - s);
            double sum = 0;
            for (int i = 0; i < c; i++)
            {
                buf[i] = (r.Exhaust[s + i] + r.Intake[s + i] + r.Tyres[s + i]) * r.PascalsPerUnit;
                sum += (double)buf[i] * buf[i];
            }
            bands.Write(buf.AsSpan(0, c));
            double ms = sum / c;
            if (levelMs <= 0 && ms > 0) levelMs = ms; else levelMs += (ms - levelMs) * a;
            if (bands.Update(0.25f, 1.0f)) timbre = OpenFPS.Sound.Hearing.Timbre.FromBandPowers(bands.BandPowers, "engine", live: true);
            if (levelMs > 0)
            {
                float db = 10f * MathF.Log10((float)levelMs / (20e-6f * 20e-6f) + 1e-12f);
                float l = OpenFPS.Audio.Fmod.EngineVoiceState.LiftDb(LabHearing, db, timbre, v.SourceLevelDb, working);
                if (!float.IsNaN(l)) liftDb = l;
            }
            float target = MathF.Pow(10f, liftDb / 20f), step = (target - now) / c;
            for (int i = 0; i < c; i++) { now += step; gain[s + i] = now; }
        }
        return gain;
    }
}
