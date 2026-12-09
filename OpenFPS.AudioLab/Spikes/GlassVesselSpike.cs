using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Hearing;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --glass-vessel [out=DIR] [variants=N]
///
/// A glass bottle landing (docs/PHYSICS_BOUNDARY.md 18.23): the ginger beer bottle as the server has it, let go
/// at waist height and from 2 m, and thrown level and down, onto concrete, tile, wood, carpet and grass. For each,
/// the share of a batch that breaks (BrittleFracture.Share), the blow's force, stress and strength at the batch's
/// middle, and the census of the pieces; then the sound the game would play, at game level (the shipped
/// hearing's placement within the reference distance): the break where some break, the drop law's landing where
/// some hold. Every file's peak, RMS, longest run of exact zeros and render time is printed. First, the check
/// against the bottles measured (Nentwig et al. 2021): the force at which an empty 0.5 l beer bottle breaks when
/// struck on its side against acrylic, at the 5 %, middle and 95 % of its batch.
/// </summary>
public static class GlassVesselSpike
{
    private const int Rate = 48000;

    /// <summary>The ginger beer bottle (OpenFPS.Server/prefabs/ginger_beer.json).</summary>
    private static readonly ItemShape Bottle = new(ItemShapeKind.Shell, new Vector3(0.24f, 0.062f, 0.062f), 0.003f);
    private const float BottleKg = 0.56f;

    /// <summary>Nentwig et al.'s bottle: the 0.5 l Euro beer bottle, 345 g, 250 x 68 mm; the wall its glass makes
    /// over that outside.</summary>
    private static readonly ItemShape Euro = new(ItemShapeKind.Shell, new Vector3(0.25f, 0.068f, 0.068f), 0f);
    private const float EuroKg = 0.345f;

    /// <summary>Where the hand is when a thing is thrown, metres above the floor.</summary>
    private const float HandMetres = 1.3f;

    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        string dir = args.FirstOrDefault(a => a.StartsWith("out=", StringComparison.Ordinal))?[4..]
                     ?? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "openfps-listen", "glass-breaks");
        int variants = int.TryParse(args.FirstOrDefault(a => a.StartsWith("variants=", StringComparison.Ordinal))?[9..], out int n) ? n : 2;
        Directory.CreateDirectory(dir);
        var hearing = HearingSettings.FromEnvironment();
        hearing.Compression = Loudness.ShippedCompression;
        var glass = AcousticRegistry.GetProperties("Glass");

        float throwSpeed = DroppedThings.ThrowSpeed(BottleKg);
        float fallAtHand = MathF.Sqrt(2 * Earth.StandardGravity * HandMetres);
        // Each landing's speed into the floor and along it.
        var landings = new (string Name, float Speed, float Slip)[]
        {
            ("set down", 0.3f, 0f),
            ("waist", MathF.Sqrt(2 * Earth.StandardGravity * 1.0f), 0f),
            ("2m", MathF.Sqrt(2 * Earth.StandardGravity * 2.0f), 0f),
            ("thrown level", fallAtHand, throwSpeed),
            ("thrown down", MathF.Sqrt(Sq(throwSpeed * MathF.Sin(MathF.PI / 4)) + fallAtHand * fallAtHand), throwSpeed * MathF.Cos(MathF.PI / 4)),
        };
        string[] floors = { "Concrete", "Tile", "Wood", "Carpet", "Grass" };

        var pad = AcousticRegistry.GetProperties("Acrylic");
        Console.Write($"Nentwig check, 345 g bottle side-on onto acrylic, wall {DroppedThings.Landing(Euro, EuroKg, 1f, "Glass").WallMetres * 1000:F1} mm: breaks at");
        foreach (double draw in new[] { BrittleFracture.WeakestShare, 0.5, BrittleFracture.StrongestShare })
        {
            double lo = 0.01, hi = 40;
            for (int i = 0; i < 60; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (BrittleFracture.Land(glass, pad, DroppedThings.Landing(Euro, EuroKg, (float)mid, "Glass") with { LengthMetres = 0f }, draw).Breaks)
                    hi = mid;
                else lo = mid;
            }
            var at = BrittleFracture.Land(glass, pad, DroppedThings.Landing(Euro, EuroKg, (float)hi, "Glass") with { LengthMetres = 0f }, draw);
            Console.Write($" {draw:P0} {at.ForceNewtons:F0} N ({hi:F1} m/s, {at.Seconds * 1000:F1} ms)");
        }
        Console.WriteLine("; measured 267, 535, 791 N (their table 1, Weibull fit), 4-5 ms");
        Console.WriteLine($"ginger beer: {BottleKg * 1000:F0} g, {Bottle.Size.X * 1000:F0} x {Bottle.Size.Y * 1000:F0} mm, wall {Bottle.WallMetres * 1000:F1} mm; thrown at {throwSpeed:F1} m/s");
        Console.WriteLine($"{"floor",-9} {"landing",-13} {"m/s",5} {"breaks",6} {"force N",8} {"MPa",6} {"of MPa",7} {"ms",5}");
        foreach (var floor in floors)
            foreach (var (name, speed, _) in landings)
            {
                var floorProps = AcousticRegistry.GetProperties(floor);
                var landing = DroppedThings.Landing(Bottle, BottleKg, speed, "Glass");
                double share = BrittleFracture.Share(glass, floorProps, landing);
                var blow = BrittleFracture.Land(glass, floorProps, landing, 0.5);
                Console.WriteLine($"{floor,-9} {name,-13} {speed,5:F1} {share,6:P0} {blow.ForceNewtons,8:F0} {blow.StressMPa,6:F0} {blow.StrengthMPa,7:F0} {blow.Seconds * 1000,5:F2}");
            }

        Console.Write("half of them break let go from");
        foreach (var floor in floors)
        {
            var floorProps = AcousticRegistry.GetProperties(floor);
            double lo = 0, hi = 50;
            if (BrittleFracture.Share(glass, floorProps, DroppedThings.Landing(Bottle, BottleKg, MathF.Sqrt(2 * Earth.StandardGravity * (float)hi), "Glass")) < 0.5)
            { Console.Write($" {floor.ToLowerInvariant()} never,"); continue; }
            for (int i = 0; i < 40; i++)
            {
                double mid = 0.5 * (lo + hi);
                var landing = DroppedThings.Landing(Bottle, BottleKg, MathF.Sqrt(2 * Earth.StandardGravity * (float)mid), "Glass");
                if (BrittleFracture.Share(glass, floorProps, landing) >= 0.5) hi = mid; else lo = mid;
            }
            Console.Write($" {floor.ToLowerInvariant()} {hi:F2} m,");
        }
        Console.WriteLine();

        Console.WriteLine();
        Console.WriteLine($"{"file",-44} {"len",5} {"peak",6} {"rms",6} {"zeros",6} {"ms",5}  declared/render dB");
        var readme = new List<string>();
        int bad = 0;
        foreach (var floor in floors)
            foreach (var (name, speed, slip) in landings)
            {
                if (name == "set down") continue;
                if (floor is "Tile" or "Wood" && name.StartsWith("thrown", StringComparison.Ordinal)) continue;
                var floorProps = AcousticRegistry.GetProperties(floor);
                double share = BrittleFracture.Share(glass, floorProps, DroppedThings.Landing(Bottle, BottleKg, speed, "Glass"));
                string stem = $"{floor.ToLowerInvariant()}-{name.Replace(' ', '-')}";
                if (share > 0)
                {
                    for (int v = 0; v < variants; v++)
                    {
                        var spec = new GlassFracture.Spec(GlassFracture.Part.Vessel, GlassType.Annealed, Bottle.Size.X, Bottle.Size.Y,
                                                          Bottle.WallMetres, BottleKg, speed, 1, slip, floor, v);
                        var sw = Stopwatch.StartNew();
                        var pcm = GlassFracture.RenderKey(GlassFracture.Key(spec), Rate, out float db);
                        sw.Stop();
                        var played = Placed(pcm, db, hearing);
                        bad += Write(dir, $"{stem}-breaks-{v + 1}.wav", played, sw.Elapsed.TotalMilliseconds,
                                     $"{GlassFracture.DeclaredDb(spec):F0}/{db:F0}");
                    }
                    readme.Add($"{stem}-breaks-N.wav: {speed:F1} m/s into {floor.ToLowerInvariant()} and {slip:F1} m/s along it, {share:P0} of bottles break; the break.");
                }
                if (share < 1)
                {
                    var sounds = ImpactAcoustics.Dropped(glass, floorProps, Bottle, Vector3.Zero, speed, BottleKg, DroppedThings.FixedMassKg,
                                                         DroppedThings.FloorPanelWidthMetres, DroppedThings.FloorPanelHeightMetres,
                                                         DroppedThings.FloorPanelThicknessMetres);
                    var sw = Stopwatch.StartNew();
                    var mix = new float[Rate * 2];
                    int seed = 1;
                    foreach (var s in sounds)
                    {
                        var pcm = TransientSynth.Render(s, seed++);
                        float g = hearing.Place(s.LevelDb).Gain;
                        int at = (int)(s.DelaySeconds * Rate);
                        for (int i = 0; i < pcm.Length && at + i < mix.Length; i++) mix[at + i] += pcm[i] * g;
                    }
                    sw.Stop();
                    bad += Write(dir, $"{stem}-holds.wav", mix, sw.Elapsed.TotalMilliseconds, "-");
                    readme.Add($"{stem}-holds.wav: {speed:F1} m/s onto {floor.ToLowerInvariant()}, {share:P0} of bottles break; the drop law's landing.");
                }
            }
        File.WriteAllLines(Path.Combine(dir, "files.txt"), readme);
        return bad == 0 ? 0 : 1;
    }

    private static float Sq(float x) => x * x;

    /// <summary>A render of peak one declared at <paramref name="db"/>, at the gain the game places it at within its
    /// reference distance.</summary>
    private static float[] Placed(float[] pcm, float db, HearingSettings hearing)
    {
        float g = hearing.Place(db).Gain;
        var y = new float[pcm.Length];
        for (int i = 0; i < y.Length; i++) y[i] = pcm[i] * g;
        return y;
    }

    /// <summary>Writes a 16-bit file and prints its line; 1 when it passes full scale (a break placed within its reference
    /// distance plays at it exactly) or holds a non-finite sample.</summary>
    private static int Write(string dir, string name, float[] x, double ms, string levels)
    {
        float peak = 0f;
        double sum = 0;
        int clip = 0, run = 0, longest = 0;
        bool finite = true;
        foreach (float v in x)
        {
            if (!float.IsFinite(v)) { finite = false; continue; }
            peak = MathF.Max(peak, MathF.Abs(v));
            if (MathF.Abs(v) > 1f) clip++;
            sum += (double)v * v;
            if (v == 0f) { run++; longest = Math.Max(longest, run); } else run = 0;
        }
        File.WriteAllBytes(Path.Combine(dir, name), WeaponSynth.ToWav16(x, Rate));
        float peakDb = 20f * MathF.Log10(MathF.Max(1e-9f, peak));
        float rmsDb = 10f * MathF.Log10(MathF.Max(1e-12f, (float)(sum / Math.Max(1, x.Length))));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{name,-44} {x.Length / (double)Rate,5:F2} {peakDb,6:F1} {rmsDb,6:F1} {longest * 1000.0 / Rate,6:F1} {ms,5:F0}  {levels}"));
        return clip > 0 || !finite ? 1 : 0;
    }
}
