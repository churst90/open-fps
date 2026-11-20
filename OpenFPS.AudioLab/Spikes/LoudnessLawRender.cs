using System.Globalization;

namespace OpenFPS.AudioLab.Spikes;

// Rendering the laws from one capture. The scenes of --game-levels set=law play each source alone through the
// shipped law. A law that differs by K dB at a source's distance is that source's stem times 10^(K/20): the mixer
// is linear below its ceiling, and the stems are summed afterwards, so a talker and a passing car are mixed with
// each law's own balance.
public static partial class LoudnessLaws
{
    private sealed class Wav
    {
        public int Rate; public float[][] Ch = Array.Empty<float[]>();
    }

    private static Wav ReadWav(string path)
    {
        var b = File.ReadAllBytes(path);
        int pos = 12, ch = 2, rate = 48000, bits = 16, tag = 1, at = -1, len = 0;
        while (pos + 8 <= b.Length)
        {
            string id = System.Text.Encoding.ASCII.GetString(b, pos, 4); int l = BitConverter.ToInt32(b, pos + 4);
            if (id == "fmt ") { tag = BitConverter.ToInt16(b, pos + 8); ch = BitConverter.ToInt16(b, pos + 10); rate = BitConverter.ToInt32(b, pos + 12); bits = BitConverter.ToInt16(b, pos + 22); }
            if (id == "data") { at = pos + 8; len = Math.Min(l, b.Length - at); break; }
            pos += 8 + l + (l & 1);
        }
        int frames = len / (ch * bits / 8);
        var w = new Wav { Rate = rate, Ch = new float[ch][] };
        for (int c = 0; c < ch; c++) w.Ch[c] = new float[frames];
        for (int f = 0; f < frames; f++)
            for (int c = 0; c < ch; c++)
            {
                int o = at + (f * ch + c) * (bits / 8);
                w.Ch[c][f] = bits == 16 ? BitConverter.ToInt16(b, o) / 32768f : tag == 3 ? BitConverter.ToSingle(b, o) : BitConverter.ToInt32(b, o) / 2147483648f;
            }
        return w;
    }

    private static void WriteWav(string path, Wav w, float[][] data)
    {
        int frames = data[0].Length, ch = data.Length;
        using var f = File.Create(path);
        using var bw = new BinaryWriter(f);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + frames * ch * 2);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); bw.Write(16); bw.Write((short)1); bw.Write((short)ch);
        bw.Write(w.Rate); bw.Write(w.Rate * ch * 2); bw.Write((short)(ch * 2)); bw.Write((short)16);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("data")); bw.Write(frames * ch * 2);
        for (int i = 0; i < frames; i++)
            for (int c = 0; c < ch; c++)
                bw.Write((short)Math.Clamp((int)MathF.Round(data[c][i] * 32767f), -32768, 32767));
    }

    private static float[][] Cut(Wav w, double start, double seconds)
    {
        int a = (int)(start * w.Rate), n = (int)(seconds * w.Rate);
        var r = new float[w.Ch.Length][];
        for (int c = 0; c < r.Length; c++)
        {
            r[c] = new float[n];
            for (int i = 0; i < n && a + i < w.Ch[c].Length; i++) r[c][i] = w.Ch[c][a + i];
        }
        return r;
    }

    private static string Measure(float[][] x, int rate)
    {
        double sum = 0, lo = 0, mid = 0, hi = 0, peak = 0; long clip = 0, n = 0;
        foreach (var ch in x)
        {
            double l1 = 0, l2 = 0, h1 = 0, h2 = 0;
            double aLo = 1 - Math.Exp(-2 * Math.PI * 250 / rate), aHi = 1 - Math.Exp(-2 * Math.PI * 2000 / rate);
            foreach (float v in ch)
            {
                sum += v * v; peak = Math.Max(peak, Math.Abs(v)); if (Math.Abs(v) >= 0.999f) clip++; n++;
                l1 += aLo * (v - l1); l2 += aLo * (l1 - l2);      // below about 250 Hz
                h1 += aHi * (v - h1); h2 += aHi * (h1 - h2);      // below about 2 kHz
                lo += l2 * l2; mid += (h2 - l2) * (h2 - l2); hi += (v - h2) * (v - h2);
            }
        }
        double Db(double p) => 10 * Math.Log10(p / Math.Max(1, n) + 1e-30);
        return string.Create(CultureInfo.InvariantCulture,
            $"rms {Db(sum),6:F1} dBFS, peak {20 * Math.Log10(peak + 1e-12),6:F1} dBFS, clipped {clip}, bands <250 Hz {Db(lo),6:F1}, 250-2k {Db(mid),6:F1}, >2k {Db(hi),6:F1} dBFS");
    }

    /// <summary>Writes each law's files into <paramref name="dir"/> from a set=law capture, and the measured levels.</summary>
    public static void Render(string capture, List<(string Name, double Start, double Seconds)> segs, string dir)
    {
        Directory.CreateDirectory(dir);
        var w = ReadWav(capture);
        var seg = segs.ToDictionary(s => s.Name);
        const float talker = 90.35f, car = 99.5f, rifle = 165f, siren = 129.7f;
        var log = new List<string>();
        foreach (var law in new[] { "today", "ear", "knee" })
        {
            float Kdb(float level, float d) => Law(law, level, d) - Today(level, d);
            float[][] Scaled(string name, Func<double, float> kdbAtSeg, double from, double len)
            {
                var s = seg[name]; var x = Cut(w, s.Start + from, len);
                Func<double, float> kdbAt = t => kdbAtSeg(t + from);
                double smooth = kdbAt(0), alpha = 1 - Math.Exp(-1.0 / (0.05 * w.Rate));
                for (int i = 0; i < x[0].Length; i++)
                {
                    smooth += alpha * (kdbAt(i / (double)w.Rate) - smooth);
                    float g = MathF.Pow(10f, (float)smooth / 20f);
                    for (int c = 0; c < x.Length; c++) x[c][i] *= g;
                }
                return x;
            }
            float[][] Mix(float[][] a, float[][] b)
            {
                int n = Math.Max(a[0].Length, b[0].Length);
                var r = new float[a.Length][];
                for (int c = 0; c < a.Length; c++)
                {
                    r[c] = new float[n];
                    for (int i = 0; i < n; i++) r[c][i] = (i < a[c].Length ? a[c][i] : 0f) + (i < b[c].Length ? b[c][i] : 0f);
                }
                return r;
            }
            void Emit(string file, float[][] x)
            {
                // A stem past the mixer's own ceiling would clip in the file: scaled down to a peak of -1 dBFS, said in the log.
                float pk = x.Max(ch => ch.Max(Math.Abs));
                string note = "";
                if (pk > 0.89f)
                {
                    float g = 0.89f / pk;
                    foreach (var ch in x) for (int i = 0; i < ch.Length; i++) ch[i] *= g;
                    note = $" (scaled down {-20 * MathF.Log10(g):F1} dB to peak -1 dBFS: the law would clip here)";
                }
                WriteWav(Path.Combine(dir, $"{file}_{law}.wav"), w, x);
                log.Add($"{file}_{law}: {Measure(x, w.Rate)}{note}");
            }
            var t = Scaled("speech normal 1m", _ => Kdb(talker, 1f), 0.0, 5.0);
            // The car's own distance over its pass: level with you at half the segment, 40 km/h, 10 m off.
            var c10 = Scaled("passby i4_economy 40kmh 10m", tau => Kdb(car, MathF.Sqrt(100f + MathF.Pow(40f / 3.6f * (float)(tau - 6.0), 2f))), 3.0, 5.0);
            Emit("talker1m_with_car10m", Mix(t, c10));
            Emit("siren400m", Scaled("siren 400m", _ => Kdb(siren, 400), 2.0, 5.0));
            if (law == "ear") continue;     // (b) is rendered where it differs: the talker with the car, and the far siren
            Emit("siren20m", Scaled("siren 20m", _ => Kdb(siren, 20), 2.0, 5.0));
            Emit("rifle5m", Scaled("rifle 5m", _ => Kdb(rifle, 5), 0.0, 3.0));
            Emit("rifle100m", Scaled("rifle 100m", _ => Kdb(rifle, 100), 0.0, 3.0));
        }
        File.WriteAllLines(Path.Combine(dir, "levels.txt"), log);
        foreach (var l in log) Console.WriteLine(l);
    }
}
