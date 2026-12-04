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
/// A contact solved in time (docs/CONTACT_IN_TIME.md stages 1 and 2): a wooden block, a plastic box and a steel bar
/// dragged by a hand, a steel bar, a steel pipe and a glass bottle rolled; a wooden block and a plastic box dragged
/// and a steel pipe and a glass bottle rolled on a timber floor on joists, a slab on the ground and a suspended slab.
/// Each is one <see cref="ContactSolver"/> on the floor's own <see cref="SurfaceProfile"/>, over the <see cref="FloorBuild"/>
/// the case names. Rendered at game level as step 8's scrape and roll were (the loudest second sixteen decibels under
/// full scale, placed by the shipped hearing), so the two can be heard side by side. Each file's level at a metre, how
/// much of the time the thing was off the floor, its landings, its speed, its octaves, the floor's share of the level
/// and the floor's ring after the thing stops are printed. Stage 1's cases keep their names and now stand on the build
/// that fits their floor: wood on joists, concrete on the ground.
///
/// The level (docs/CONTACT_IN_TIME.md section 10): an indoor slab is trowelled, an outdoor one broomed, so the concrete
/// cases are the trowelled finish and a broomed slab outdoors carries the table's roughness. Last is the one case with a
/// measurement beside it, Edwards et al.'s test trolley (arXiv:2105.04365, 2021, Tables 2 and 3): a 100 mm plastic
/// wheel carrying 8.5 kg at 0.9 m/s over a polished 100 mm slab, 3 m square, its floor's level turned into the normalised
/// level they measured below it.
/// </summary>
public static class ContactSpike
{
    private const int Rate = TransientSynth.SampleRate;

    private readonly record struct Thing(string Name, float MassKg, string Material, ItemShape Shape, float Radius,
                                         float Width = 0f, MaterialProperties? Declared = null)
    {
        public MaterialProperties Properties => Declared ?? AcousticRegistry.GetProperties(Material);
    }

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

    /// <summary>Edwards et al.'s smooth wheel (Tables 2 and 3): 50 mm radius, 35 mm wide, E 0.2 GPa, 1,428 kg/m3,
    /// Poisson 0.3, and their model's damping ratio 0.4, a loss of 0.8. Its mass is what each of the two wheels
    /// carries, half the trolley's 7 kg and the default 10 kg added (Table 2); the wheel's own modes are worked out at
    /// that mass, so they are quieter than a light wheel's, and only the floor's level is compared.</summary>
    private static Thing TrolleyWheel()
    {
        var wheel = AcousticRegistry.GetProperties("Plastic");
        wheel.YoungsModulusGPa = 0.2f;
        wheel.TransverseModulusGPa = 0f;
        wheel.DensityKgM3 = 1428f;
        wheel.PoissonRatio = 0.3f;
        wheel.LossFactor = 0.8f;
        wheel.LossExponent = 0f;
        return new("trolley wheel", 8.5f, "Plastic",
                   new ItemShape(ItemShapeKind.Block, new Vector3(0.1f, 0.1f, 0.035f)), 0.05f, Width: 0.035f, Declared: wheel);
    }

    /// <summary>Their test slab: 100 mm of polished concrete filling a 3 m square opening between two rooms.</summary>
    private static FloorCase TestSlab()
        => new("test-slab", "polished test slab",
               FloorBuild.Slab(AcousticRegistry.GetProperties("Concrete"), span: 3f, width: 3f, thickness: 0.1f,
                               FloorUnder.Air, structureLoss: 0f, finishRaMm: FloorBuild.TrowelledRaMm), WholeSet: false);

    /// <summary>
    /// The trolley's wheel at their default 0.9 m/s, and the floor's level turned into theirs: the floor's pressure at a
    /// metre is the power both its faces radiate, Lw = Lp + 11 dB over a sphere; the room below hears one face,
    /// 3 dB less, as Ln = Lw - 10 log(A0 / 4) with A0 = 10 m2 (ISO 10140-3); two wheels add 3 dB: Ln = Lp + 7.
    /// </summary>
    private static int Trolley(string outDir, string stem, HearingSettings hearing)
    {
        var slab = TestSlab();
        var (bad, floorDb) = Heard(outDir, stem, hearing, TrolleyWheel(), slab, speed: 0.9f, roll: true);
        var modes = slab.Build.Modes(new[] { 0.5f }, slab.Build.ContactAcross, 1);
        var near = modes.OrderBy(m => MathF.Abs(m.Hz - 250f)).First();
        double ln = floorDb + 11 - 3 - 4 + 3;
        Console.WriteLine($"      the floor's Ln {ln:F1} dB against the measured {TrolleyLnDb:F0} dB ({ln - TrolleyLnDb:+0.0;-0.0}); " +
                          $"the slab's loss near 250 Hz {near.Loss:F2} ({near.Hz:F0} Hz) against their measured mean 0.32");
        return bad;
    }

    /// <summary>Edwards et al.'s measured smooth wheel on polished concrete, Fig. 9a, the experiment's 1/3-octave Ln
    /// summed: about 70 dB (read off the plot, +/-2 dB).</summary>
    private const double TrolleyLnDb = 70.0;

    /// <summary>One floor the lab plays on: the build it names, and whether it carries stage 1's whole set.</summary>
    private readonly record struct FloorCase(string Key, string BuildName, FloorBuild Build, bool WholeSet);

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

        var floors = Floors();
        Console.WriteLine("  floor build                         Ra mm  cut-off mm  Rq mm   summit R mm  restitution  mu s/k");
        foreach (var floor in floors)
        {
            var p = floor.Build.Deck;
            var profile = new SurfaceProfile(floor.Build, Seed(floor.Key));
            Console.WriteLine($"  {floor.BuildName,-34} {floor.Build.RoughnessMm,6:0.####} {profile.CutoffMetres * 1e3,10:0.##} {profile.RqMetres * 1e3,6:0.###} " +
                              $"{1e3 / profile.CurvatureRms,12:0.###} {p.Restitution,12:0.##}  {p.StaticFriction:0.##}/{p.KineticFriction:0.##}");
        }
        Console.WriteLine();
        Console.WriteLine("  floor build                         fundamental Hz  board/bay mode Hz  modes");
        foreach (var floor in floors)
        {
            var modes = floor.Build.Modes(new[] { 0.2f, 0.5f, 0.8f }, floor.Build.ContactAcross, 3);
            Console.WriteLine($"  {floor.BuildName,-34} {floor.Build.FundamentalHz,14:0.0} {floor.Build.DeckFundamentalHz,19:0.0}  {modes.Count,5}");
        }
        Console.WriteLine();

        int bad = 0, n = 0;
        FloorCase ground = floors[1];
        foreach (var floor in floors.Where(f => f.WholeSet))
        {
            foreach (var item in Dragged)
            {
                n++;
                string stem = $"{n:00}-{DropsSpike.Slug(item.Name)}-dragged-on-{DropsSpike.Slug(floor.Key)}";
                if (only is null || Matches(stem, floor, only)) bad += Heard(outDir, stem, hearing, item, floor, speed: 0.5f, roll: false).Bad;
            }
            foreach (var item in Rolled)
            {
                n++;
                string stem = $"{n:00}-{DropsSpike.Slug(item.Name)}-rolled-on-{DropsSpike.Slug(floor.Key)}";
                if (only is null || Matches(stem, floor, only)) bad += Heard(outDir, stem, hearing, item, floor, speed: 1f, roll: true).Bad;
            }
        }
        n++;
        string slow = $"{n:00}-steel-bar-rolled-slowly-on-concrete";
        if (only is null || Matches(slow, ground, only)) bad += Heard(outDir, slow, hearing, Rolled[0], ground, speed: 0.25f, roll: true).Bad;
        foreach (var floor in floors.Where(f => !f.WholeSet))
        {
            foreach (var item in Dragged)
            {
                if (item != Dragged[0] && item != Dragged[1]) continue;
                n++;
                string stem = $"{n:00}-{DropsSpike.Slug(item.Name)}-dragged-on-{DropsSpike.Slug(floor.Key)}";
                if (only is null || Matches(stem, floor, only)) bad += Heard(outDir, stem, hearing, item, floor, speed: 0.5f, roll: false).Bad;
            }
            foreach (var item in Rolled)
            {
                if (item != Rolled[1] && item != Rolled[2]) continue;
                n++;
                string stem = $"{n:00}-{DropsSpike.Slug(item.Name)}-rolled-on-{DropsSpike.Slug(floor.Key)}";
                if (only is null || Matches(stem, floor, only)) bad += Heard(outDir, stem, hearing, item, floor, speed: 1f, roll: true).Bad;
            }
        }

        n++;
        string trolley = $"{n:00}-trolley-wheel-rolled-on-test-slab";
        if (only is null || trolley.Contains(only)) bad += Trolley(outDir, trolley, hearing);

        Console.WriteLine(bad == 0
            ? "\nEvery file is below full scale and holds only finite samples."
            : $"\n{bad} file(s) clip or hold a non-finite sample.");
        return bad == 0 ? 0 : 1;
    }

    /// <summary>The floors the lab names. Figures are in <see cref="FloorBuild"/>'s summary: a 16 mm deck on 38 x
    /// 235 mm joists at 400 mm over 4.2 m with a plasterboard ceiling; a 120 mm trowelled slab on the ground; a 200 mm
    /// trowelled suspended slab on 9 m; stage 1's panel for carpet, whose pile is a later law; a broomed 120 mm slab
    /// outdoors, the table's roughness.</summary>
    private static FloorCase[] Floors()
    {
        var wood = AcousticRegistry.GetProperties("Wood");
        var concrete = AcousticRegistry.GetProperties("Concrete");
        var carpet = AcousticRegistry.GetProperties("Carpet");
        return new[]
        {
            new FloorCase("wood", "timber boards on joists",
                FloorBuild.Joists(wood, span: 4.2f, spacing: 0.4f, joistWidth: 0.038f, joistDepth: 0.235f,
                                  deckThickness: 0.016f, ceilingKgM2: 10f, structureLoss: 0.04f), WholeSet: true),
            new FloorCase("concrete", "trowelled slab on the ground",
                FloorBuild.Slab(concrete, span: 8f, width: 8f, thickness: 0.12f, FloorUnder.Ground, structureLoss: 0f,
                                finishRaMm: FloorBuild.TrowelledRaMm),
                WholeSet: true),
            new FloorCase("carpet", "stage 1's plate",
                FloorBuild.Plate(carpet, width: 2f, height: 2f, thickness: 0.2f), WholeSet: true),
            new FloorCase("suspended-slab", "trowelled suspended slab",
                FloorBuild.Slab(concrete, span: 9f, width: 9f, thickness: 0.2f, FloorUnder.Air, structureLoss: 0.04f,
                                finishRaMm: FloorBuild.TrowelledRaMm),
                WholeSet: false),
            new FloorCase("broomed-slab", "broomed slab outdoors",
                FloorBuild.Slab(concrete, span: 8f, width: 8f, thickness: 0.12f, FloorUnder.Ground, structureLoss: 0f),
                WholeSet: false),
        };
    }

    private static bool Matches(string stem, FloorCase floor, string only)
        => stem.Contains(only) || floor.Key.Contains(only) || floor.BuildName.Contains(only);

    /// <summary>One floor's surface: the same floor is the same field in every run.</summary>
    private static int Seed(string floor)
    {
        int h = 17;
        foreach (char c in floor) h = h * 31 + c;
        return h;
    }

    private static (int Bad, double FloorDb) Heard(string outDir, string stem, HearingSettings hearing, Thing item, FloorCase floor,
                                                    float speed, bool roll)
    {
        var profile = new SurfaceProfile(floor.Build, item.Properties, Seed(floor.Key));
        var (longSide, middle, _) = Sides(item.Shape.Size);

        float[] across;
        Vector2[] touch;
        float flat = 0f;
        if (roll)
        {
            // Lying across its way, it touches along its length, a wheel across its tread: a lane every cut-off, at
            // most sixteen.
            float wide = item.Width > 0f ? item.Width : longSide;
            int lanes = Math.Clamp((int)Math.Ceiling(wide / profile.CutoffMetres), 1, 16);
            across = new float[lanes];
            touch = new Vector2[lanes];
            for (int l = 0; l < lanes; l++)
            {
                float f = (l + 0.5f) / lanes;
                across[l] = (f - 0.5f) * wide;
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

        var setup = new ContactSolver.Setup(item.Properties, item.MassKg, item.Shape,
                                            floor.Build, across, touch, item.Radius, flat, Seed(stem));
        if (System.Environment.GetEnvironmentVariable("CONTACT_MODES") == "1")
        {
            foreach (var m in ItemModes.Body(setup.Item, item.Shape, item.MassKg, touch, setup.Seed))
                Console.WriteLine($"        {m.Hz,8:F0} Hz  modal {m.ModalMass,7:G3} kg  loss {m.Loss:G3} (air {m.RadiationLoss:G3})  sigma S {m.RadiatingArea:G3} m2  shape {m.Shape.Min():F2}..{m.Shape.Max():F2}");
            foreach (var m in floor.Build.Modes(new[] { 0.2f, 0.5f, 0.8f }, floor.Build.ContactAcross, setup.Seed + 1))
                Console.WriteLine($"      F {m.Hz,8:F1} Hz  modal {m.ModalMass,7:G3} kg  loss {m.Loss:G3}  sigma S {m.RadiatingArea:G3} m2");
        }
        var clock = Stopwatch.StartNew();
        var solver = new ContactSolver(setup, profile, 0.0, 0.0, 0.0);
        const float moving = 3f, tail = 2f;
        var pascals = new float[(int)((moving + tail) * Rate)];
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
            var (b, f, w) = solver.TakeSources();
            var (open, land, newtons, rise, modeSpeed) = solver.TakeCounts();
            if (time < moving)
            {
                sources[0] += Math.Pow(10, b / 10);
                sources[1] += Math.Pow(10, f / 10);
                sources[2] += Math.Pow(10, w / 10);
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
        float ring = floor.Build.LongestRing(new[] { 0.2f, 0.5f, 0.8f }, floor.Build.ContactAcross, Seed(stem));
        // Each source's mean over the ticks it moved, so its level is a level at a metre and not a sum of ticks.
        for (int k = 0; k < sources.Length; k++) sources[k] /= Math.Max(1, ticks);
        double floorDb = Db(sources[1]), thingDb = Db(sources[0] + sources[2]);
        Console.WriteLine($"      {declared:F1} dB at 1 m (loudest second); off the floor {100 * openShare / Math.Max(1, ticks):F1} % of the time, " +
                          $"{landings} landings, highest {peakRise * 1e3:F2} mm; peak force {peakNewtons:F0} N, mode {peakMode * 1e3:F1} mm/s; mean speed {speedSum / Math.Max(1, ticks):F2} m/s; {cost:F1} s to solve; " +
                          $"octaves {DropsSpike.OctaveLine(pcm)}");
        Console.WriteLine($"      floor share {floorDb - thingDb:F1} dB (floor {floorDb:F1}, thing {thingDb:F1} at 1 m); " +
                          $"floor ring (longest mode) {ring:F2} s; " +
                          $"sources at 1 m: thing's modes {Db(sources[0]):F1} dB, floor's {floorDb:F1} dB, the thing whole {Db(sources[2]):F1} dB; " +
                          $"speed {slowest:F2} to {fastest:F2} m/s past half a second");
        return (bad, floorDb);
    }

    private static double Db(double energy) => 10 * Math.Log10(Math.Max(1e-30, energy));

    private static (float, float, float) Sides(Vector3 size)
    {
        float a = MathF.Abs(size.X), b = MathF.Abs(size.Y), c = MathF.Abs(size.Z);
        float longSide = MathF.Max(a, MathF.Max(b, c)), shortSide = MathF.Min(a, MathF.Min(b, c));
        return (longSide, a + b + c - longSide - shortSide, shortSide);
    }

    private static string? Arg(string[] args, string name)
        => args.FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
}
