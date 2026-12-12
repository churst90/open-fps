using OpenFPS.Audio.Fmod;
using OpenFPS.Models;
using OpenFPS.Sound;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// `--starve-hold out=DIR [vehicle=i4_midsize] [kmh=50] [sec=12] [every=1.0]`: one engine voice starved on purpose, as the
/// render pool starved the city's near engines with the game drawing (2026-12-12), rendered three ways from one seed: clean (never
/// starved), drop (the starve as it was, 64 samples to silence and a step back) and hold (the engine's last cycle held, then faded).
/// Every `every` seconds the producer stops until the ring is empty and then for a gap more, the gaps taking turns at 20, 50, 100
/// and 300 ms. The three files share one gain, the clean one's level at -20 dBFS. Printed for each: starves, the holes (10 ms windows
/// 20 dB under the clean render's), and the clicks (samples whose step from the one before is past anything the clean render makes).
/// </summary>
public static class StarveHoldSpike
{
    const int Rate = MixerQuality.DefaultRate, Block = 512;
    static readonly float[] GapsSeconds = { 0.02f, 0.05f, 0.1f, 0.3f };

    public static int Run(string[] args)
    {
        string? out_ = Arg(args, "out");
        if (out_ == null) { Console.Error.WriteLine("--starve-hold needs out=DIR"); return 2; }
        Directory.CreateDirectory(out_);
        var v = MachineRegistry.VehicleFor(Arg(args, "vehicle") ?? "i4_midsize");
        float speed = float.Parse(Arg(args, "kmh") ?? "50", System.Globalization.CultureInfo.InvariantCulture) / 3.6f;
        float sec = float.Parse(Arg(args, "sec") ?? "12", System.Globalization.CultureInfo.InvariantCulture);
        float every = float.Parse(Arg(args, "every") ?? "1.0", System.Globalization.CultureInfo.InvariantCulture);
        int n = (int)(sec * Rate) / Block * Block;

        var clean = Render(v, speed, n, every, starve: false, drop: false, out _);
        var drop = Render(v, speed, n, every, starve: true, drop: true, out int dropStarves);
        var hold = Render(v, speed, n, every, starve: true, drop: false, out int holdStarves);

        // A click is a step past the clean engine's largest; the first half second (the voice priming) is left out.
        int skip = Rate / 2;
        float limit = 0f;
        for (int i = skip + 1; i < n; i++) limit = MathF.Max(limit, MathF.Abs(clean[i] - clean[i - 1]));
        float gain = MathF.Pow(10f, -20f / 20f) / MathF.Max(1e-9f, Rms(clean, skip));
        Console.WriteLine($"{v.Name} at {speed * 3.6f:F0} km/h, {sec:F0} s, a starve every {every:F1} s; clean level {20f * MathF.Log10(Rms(clean, skip)):F1} dBFS, its largest step {limit:F4}");
        foreach (var (name, x, starves) in new[] { ("clean", clean, 0), ("drop", drop, dropStarves), ("hold", hold, holdStarves) })
        {
            var clicks = new List<string>();
            for (int i = skip + 1; i < n; i++) if (MathF.Abs(x[i] - x[i - 1]) > limit) clicks.Add($"{(double)i / Rate:F3}");
            // A hole: a 10 ms window 20 dB under the clean render's same window.
            int win = Rate / 100, holes = 0;
            for (int i = skip; i + win <= n; i += win)
                if (Rms(x[i..(i + win)], 0) < 0.1f * Rms(clean[i..(i + win)], 0)) holes++;
            Console.WriteLine($"  {name,-5}  starved blocks {starves,4}   holes {holes * 10,5} ms   level {20f * MathF.Log10(Rms(x, skip)):F1} dBFS"
                              + $"   clicks {clicks.Count}{(clicks.Count > 0 ? " at " + string.Join(", ", clicks.Take(8)) + " s" : "")}");
            WriteWav(Path.Combine(out_, $"{name}.wav"), x, gain);
        }
        return 0;
    }

    static float[] Render(VehicleProfile v, float speed, int n, float every, bool starve, bool drop, out int starves)
    {
        EngineVoiceState.LabDrop = drop;
        try
        {
            var voice = new EngineVoiceState(v, Rate, 11) { TargetSpeed = speed };
            voice.PlaceAtSpeed(speed);
            voice.Revive();
            var y = new float[n];
            var buf = new float[Block];
            int before = voice.Starves, stall = 0, gapLeft = -1;
            double nextStall = every;
            for (int b = 0; b < n / Block; b++)
            {
                double t = (double)b * Block / Rate;
                if (starve && gapLeft < 0 && t >= nextStall) { gapLeft = (int)(GapsSeconds[stall++ % GapsSeconds.Length] * Rate); nextStall += every; }
                // Stalled: nothing produced until the ring is dry, then for the gap more.
                if (gapLeft >= 0)
                {
                    if (voice.Lead < Block) gapLeft -= Block;
                    if (gapLeft < 0) voice.Produce();
                }
                else voice.Produce();
                voice.Consume(buf);
                buf.CopyTo(y, b * Block);
            }
            starves = voice.Starves - before;
            return y;
        }
        finally { EngineVoiceState.LabDrop = false; }
    }

    static float Rms(float[] x, int from)
    {
        double s = 0;
        for (int i = from; i < x.Length; i++) s += (double)x[i] * x[i];
        return (float)Math.Sqrt(s / Math.Max(1, x.Length - from));
    }

    static void WriteWav(string path, float[] x, float gain)
    {
        using var w = new BinaryWriter(File.Create(path));
        int bytes = x.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (float s in x) w.Write((short)Math.Clamp(MathF.Round(s * gain * 32767f), -32768f, 32767f));
    }

    static string? Arg(string[] args, string key)
        => args.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.Ordinal))?[(key.Length + 1)..];
}
