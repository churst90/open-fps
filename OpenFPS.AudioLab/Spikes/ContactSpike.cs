using System.Diagnostics;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Hearing;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --contact [out=DIR] [only=WORD]
///
/// A contact solved in time (docs/CONTACT_IN_TIME.md stage 1): a wooden block, a plastic box and a steel bar dragged by
/// a hand over wood, concrete and carpet; a steel bar, a steel pipe and a glass bottle rolled over them. Each is one
/// <see cref="ContactSolver"/> on the floor's own <see cref="SurfaceProfile"/>, the floor a 2 m panel as the dropped
/// things strike it. Rendered at game level as step 8's scrape and roll were (the loudest second sixteen decibels under
/// full scale, placed by the shipped hearing), so the two can be heard side by side. Each file's level at a metre, how
/// much of the time the thing was off the floor, its landings, its speed and its octaves are printed.
/// </summary>
public static class ContactSpike
{
    private const int Rate = TransientSynth.SampleRate;

    private static readonly string[] FloorMaterials = { "Wood", "Concrete", "Carpet" };

    private static readonly ItemShape FloorPanel = new(ItemShapeKind.Plate, new Vector3(
        DroppedThings.FloorPanelWidthMetres, DroppedThings.FloorPanelHeightMetres, DroppedThings.FloorPanelThicknessMetres));

    private readonly record struct Thing(string Name, float MassKg, string Material, ItemShape Shape, float Radius);

    private static readonly Thing[] Dragged =
    {
        new("wooden block", 2f, "Wood", new ItemShape(ItemShapeKind.Block, new Vector3(0.2f, 0.2f, 0.2f)), 0f),
        new("plastic box", 1f, "Plastic", new ItemShape(ItemShapeKind.Block, new Vector3(0.2f, 0.2f, 0.2f)), 0f),
        new("steel bar", 4.9f, "Metal", new ItemShape(ItemShapeKind.Bar, new Vector3(1f, 0.025f, 0.025f)), 0f),
    };

    /// <summary>Round things lying across their way: a 25 mm round bar, a 40 mm pipe, a wine bottle.</summary>
    private static readonly Thing[] Rolled =
    {
        new("steel bar", 3.85f, "Metal", new ItemShape(ItemShapeKind.Bar, new Vector3(1f, 0.025f, 0.025f)), 0.0125f),
        new("steel pipe", 2.74f, "Metal", new ItemShape(ItemShapeKind.Tube, new Vector3(1f, 0.04f, 0.04f), 0.003f), 0.02f),
        new("glass bottle", 0.5f, "Glass", new ItemShape(ItemShapeKind.Shell, new Vector3(0.28f, 0.08f, 0.08f)), 0.04f),
    };

    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();
        string outDir = Arg(args, "out=") ?? Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile),
            ".cache", "openfps-build", "contact-in-time", "renders");
        string? only = Arg(args, "only=");
        Directory.CreateDirectory(outDir);
        var hearing = HearingSettings.FromEnvironment();
        Console.WriteLine($"A contact solved in time: game level, compression {hearing.Compression:F2}; writing to {outDir}\n");

        Console.WriteLine("  floor      Ra mm  cut-off mm  Rq mm   summit R mm  restitution  mu s/k");
        foreach (var material in FloorMaterials)
        {
            var p = AcousticRegistry.GetProperties(material);
            var profile = new SurfaceProfile(p, Seed(material));
            Console.WriteLine($"  {material,-9} {p.RoughnessMm,6:0.####} {profile.CutoffMetres * 1e3,10:0.##} {profile.RqMetres * 1e3,6:0.###} " +
                              $"{1e3 / profile.CurvatureRms,12:0.###} {p.Restitution,12:0.##}  {p.StaticFriction:0.##}/{p.KineticFriction:0.##}");
        }
        Console.WriteLine();

        int bad = 0, n = 0;
        foreach (var floor in FloorMaterials)
        {
            foreach (var item in Dragged)
            {
                n++;
                string stem = $"{n:00}-{DropsSpike.Slug(item.Name)}-dragged-on-{DropsSpike.Slug(floor)}";
                if (only is null || stem.Contains(only)) bad += Heard(outDir, stem, hearing, item, floor, speed: 0.5f, roll: false);
            }
            foreach (var item in Rolled)
            {
                n++;
                string stem = $"{n:00}-{DropsSpike.Slug(item.Name)}-rolled-on-{DropsSpike.Slug(floor)}";
                if (only is null || stem.Contains(only)) bad += Heard(outDir, stem, hearing, item, floor, speed: 1f, roll: true);
            }
        }
        n++;
        string slow = $"{n:00}-steel-bar-rolled-slowly-on-concrete";
        if (only is null || slow.Contains(only)) bad += Heard(outDir, slow, hearing, Rolled[0], "Concrete", speed: 0.25f, roll: true);

        Console.WriteLine(bad == 0
            ? "\nEvery file is below full scale and holds only finite samples."
            : $"\n{bad} file(s) clip or hold a non-finite sample.");
        return bad == 0 ? 0 : 1;
    }

    /// <summary>One floor's surface: the same floor is the same field in every run.</summary>
    private static int Seed(string floor)
    {
        int h = 17;
        foreach (char c in floor) h = h * 31 + c;
        return h;
    }

    private static int Heard(string outDir, string stem, HearingSettings hearing, Thing item, string floorMaterial, float speed, bool roll)
    {
        var floorProps = AcousticRegistry.GetProperties(floorMaterial);
        var profile = new SurfaceProfile(floorProps, Seed(floorMaterial));
        var (longSide, middle, _) = Sides(item.Shape.Size);

        float[] across;
        Vector2[] touch;
        float flat = 0f;
        if (roll)
        {
            // Lying across its way, it touches along its length: a lane every cut-off, at most sixteen.
            int lanes = Math.Clamp((int)Math.Ceiling(longSide / profile.CutoffMetres), 1, 16);
            across = new float[lanes];
            touch = new Vector2[lanes];
            for (int l = 0; l < lanes; l++)
            {
                float f = (l + 0.5f) / lanes;
                across[l] = (f - 0.5f) * longSide;
                touch[l] = new Vector2(f, 0.5f);
            }
        }
        else
        {
            // Dragged lengthwise on its widest face: lanes across that face's width, the face's length along the way.
            float width = middle;
            flat = longSide;
            int lanes = Math.Clamp((int)Math.Ceiling(width / profile.CutoffMetres), 1, 8);
            across = new float[lanes];
            touch = new Vector2[lanes];
            for (int l = 0; l < lanes; l++)
            {
                float f = (l + 0.5f) / lanes;
                across[l] = (f - 0.5f) * width;
                // A face is struck near its leading edge, where the summit under it first bears.
                touch[l] = new Vector2(0.2f, f);
            }
        }

        var setup = new ContactSolver.Setup(AcousticRegistry.GetProperties(item.Material), item.MassKg, item.Shape,
                                            floorProps, FloorPanel, across, touch, item.Radius, flat, Seed(stem));
        if (System.Environment.GetEnvironmentVariable("CONTACT_MODES") == "1")
            foreach (var m in ItemModes.Body(setup.Item, item.Shape, item.MassKg, touch, setup.Seed))
                Console.WriteLine($"        {m.Hz,8:F0} Hz  modal {m.ModalMass,7:G3} kg  loss {m.Loss:G3} (air {m.RadiationLoss:G3})  sigma S {m.RadiatingArea:G3} m2  shape {m.Shape.Min():F2}..{m.Shape.Max():F2}");
        var clock = Stopwatch.StartNew();
        var solver = new ContactSolver(setup, profile, 0.0, 0.0, 0.0);
        float moving = 3f;
        var pascals = new float[(int)((moving + 1f) * Rate)];
        int tick = Rate / 30;
        double openShare = 0;
        long landings = 0;
        int ticks = 0;
        double speedSum = 0, peakNewtons = 0, peakRise = 0, peakMode = 0, slowest = double.MaxValue, fastest = 0;
        var sources = new double[3];
        for (int at = 0; at < pascals.Length; at += tick)
        {
            float time = at / (float)Rate;
            float v = time < moving ? speed : 0f;
            if (roll) solver.Roll(v);
            else solver.Drag(v);
            solver.Render(pascals.AsSpan(at, Math.Min(tick, pascals.Length - at)));
            if (time < moving)
            {
                var (b, f, w) = solver.TakeSources();
                sources[0] += Math.Pow(10, b / 10);
                sources[1] += Math.Pow(10, f / 10);
                sources[2] += Math.Pow(10, w / 10);
                var (open, land, newtons, rise, modeSpeed) = solver.TakeCounts();
                openShare += open;
                landings += land;
                peakNewtons = Math.Max(peakNewtons, newtons);
                peakRise = Math.Max(peakRise, rise);
                peakMode = Math.Max(peakMode, modeSpeed);
                speedSum += solver.Motion.Speed;
                if (time > 0.5f)
                {
                    slowest = Math.Min(slowest, solver.Motion.Speed);
                    fastest = Math.Max(fastest, solver.Motion.Speed);
                }
                ticks++;
            }
        }
        double cost = clock.Elapsed.TotalSeconds;

        float declared = ScrapeRollSpike.LoudestSecondDb(pascals);
        var pcm = new float[pascals.Length];
        if (declared > 0f)
        {
            float fullScale = 20e-6f * MathF.Pow(10f, (declared + VehicleProfile.PeakHeadroomDb) / 20f);
            float gain = hearing.Place(declared).Gain / fullScale;
            for (int i = 0; i < pascals.Length; i++) pcm[i] = pascals[i] * gain;
        }
        int bad = DropsSpike.Write(outDir, stem + ".wav", pcm, new List<(float, float, float)>());
        Console.WriteLine($"      {declared:F1} dB at 1 m (loudest second); off the floor {100 * openShare / Math.Max(1, ticks):F1} % of the time, " +
                          $"{landings} landings, highest {peakRise * 1e3:F2} mm; peak force {peakNewtons:F0} N, mode {peakMode * 1e3:F1} mm/s; mean speed {speedSum / Math.Max(1, ticks):F2} m/s; {cost:F1} s to solve; " +
                          $"octaves {DropsSpike.OctaveLine(pcm)}");
        string Db(double sum) => (10 * Math.Log10(Math.Max(1e-30, sum / Math.Max(1, ticks)))).ToString("F1");
        Console.WriteLine($"      sources at 1 m: thing's modes {Db(sources[0])} dB, floor's {Db(sources[1])} dB, the thing whole {Db(sources[2])} dB; " +
                          $"speed {slowest:F2} to {fastest:F2} m/s past half a second");
        return bad;
    }

    private static (float, float, float) Sides(Vector3 size)
    {
        float a = MathF.Abs(size.X), b = MathF.Abs(size.Y), c = MathF.Abs(size.Z);
        float longSide = MathF.Max(a, MathF.Max(b, c)), shortSide = MathF.Min(a, MathF.Min(b, c));
        return (longSide, a + b + c - longSide - shortSide, shortSide);
    }

    private static string? Arg(string[] args, string name)
        => args.FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
}
