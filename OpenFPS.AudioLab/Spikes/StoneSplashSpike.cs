using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// A stone let go over a pond (docs/OPEN_WORLD.md 7.8): the splash the server sends for it, rendered from its key as
/// the client renders it, at the game's own placement and one shared gain, dry and mono.
///
///   --stone-splash [out=DIR]
///
/// The stone is the stone prefab (0.3 kg of rock, 8 by 5 by 6 cm), through <see cref="WaterEntry.BodyOf"/> and the
/// bullet's water-entry key, so it is the server's own call. Thrown at 14 m/s along the water from 2 m up, it enters at
/// sqrt(14^2 + 2 g 2) = 15.4 m/s; dropped from 1 m, at sqrt(2 g) = 4.4 m/s. The listener's ear is 1.7 m up, 5 m and
/// 20 m from the splash.
/// </summary>
public static class StoneSplashSpike
{
    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        string dir = args.FirstOrDefault(a => a.StartsWith("out=", StringComparison.Ordinal))?[4..]
                     ?? LabPaths.InRepo("inbox", "stone-splash");
        Directory.CreateDirectory(dir);
        float g = Earth.StandardGravity;
        float c = Air.Standard.SpeedOfSound;
        var body = WaterEntry.BodyOf(new ItemShape(ItemShapeKind.Block, new Vector3(0.08f, 0.05f, 0.06f)), 0.3f, "Rock");
        Console.WriteLine($"stone: {body.VolumeM3 * 1e6f:F0} cm3, {body.AreaM2 * 1e4f:F1} cm2, {body.DensityKgM3:F0} kg/m3, terminal {body.TerminalMetresPerSecond(g):F2} m/s");
        var cases = new (string Name, float Speed, string Label)[]
        {
            ("thrown-14ms-from-2m", MathF.Sqrt(14f * 14f + 2f * g * 2f), "thrown at 14 m/s along the water from 2 m up"),
            ("dropped-from-1m", MathF.Sqrt(2f * g * 1f), "dropped from 1 m"),
        };
        var lines = new List<string>();
        foreach (var (name, speed, label) in cases)
            foreach (float metres in new[] { 5f, 20f })
            {
                var at = Vector3.Zero;
                var ear = new Vector3(0f, 1.7f, metres);
                var laid = new List<(float At, float[] Pcm, float Gain)>();
                var parts = new List<string>();
                foreach (var s in BulletImpact.Sounds(WaterEntry.HitOf("Water", body, speed), at, at))
                {
                    float r = Vector3.Distance(ear, s.Position);
                    laid.Add((r / c, BulletRound2Spike.Render(s, 1), BulletRound2Spike.Placed(s.LevelDb, r)));
                    parts.Add($"{s.SynthKey.Split(':')[1]} {s.LevelDb:F0} dB");
                }
                var mix = BulletRound2Spike.Mix(laid, 0.1f, 0.2f, out _);
                string file = $"{name}-{metres:F0}m.wav";
                BulletRound2Spike.Write(dir, file, mix);
                double rms = Math.Sqrt(mix.Select(v => (double)v * v).Sum() / mix.Length);
                float peak = BulletRound2Spike.PeakDb(mix);
                string row = $"{file,-34} {label}, entering at {speed:F1} m/s, heard from {metres:F0} m: peak {peak:F1} dBFS, rms {20 * Math.Log10(Math.Max(1e-9, rms)):F1} dBFS, {BulletRound2Spike.LengthToMinus40(mix):F0} ms to -40 dB; {string.Join("; ", parts)}";
                lines.Add(row);
                Console.WriteLine("  " + row);
            }
        File.WriteAllLines(Path.Combine(dir, "levels.txt"), lines);
        return 0;
    }
}
