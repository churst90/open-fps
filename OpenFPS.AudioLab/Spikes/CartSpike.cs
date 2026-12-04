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
/// --cart [build=KEY] [out=DIR] [only=WORD] [still] [modes] [hear=frame|loose|floor|whole] [run] [play=MM]
///
/// A shopping cart pushed at a walk (docs/CONTACT_IN_TIME.md section 11, step 1): Wanzl's ELT7/130 on four castors,
/// empty and with a tin and a wine bottle in its basket, over a trowelled shop slab, a broomed car park cut into bays,
/// porcelain tiles and paving flags. Each is one <see cref="CarrierSolver"/>, rendered at game level as the contact
/// lab's are, so the two can be heard side by side. Each file's level at a metre, its sources, the swivels' knocks, the
/// riders' landings, the peak force on a wheel and its octaves are printed. "still" leaves the cart standing where it
/// was let down, which must be silent; "modes" prints the frame's and the riders' modes. "run" pushes it at a run
/// instead of a walk (section 14: the castors shimmy faster than they do at a walk), and "play=" sets the swivels' play,
/// millimetres (0.2 new; a worn castor's a millimetre, estimate). The swivels' knocks in their races, the widest a castor
/// turned and how long a tread slipped sideways are printed too. "build=" pushes another of PushedBuild.All instead
/// of the cart (handtruck, bin, flatbed, pram, luggage, bed), or "all" for each in turn; its files are named by its key.
///
/// The joints (FloorJoints' sources): porcelain at 600 mm with a 3 mm joint, its grout about a millimetre down
/// (estimate) and its lippage ANSI A108.02's 0.8 mm; flags at 600 mm with a 5 mm joint (estimate), 2 mm of lippage and
/// the joint recessed 2 mm; the car park's saw cuts 3 mm wide at thirty times a 120 mm slab, with no step between bays.
/// </summary>
public static class CartSpike
{
    private const int Rate = TransientSynth.SampleRate;
    private const float Walk = 1.2f, Running = 3.0f;

    private readonly record struct FloorCase(string Key, string Name, FloorBuild Build);

    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();
        string outDir = Arg(args, "out=") ?? Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile),
            ".cache", "openfps-build", "contact-in-time", "carts");
        string? only = Arg(args, "only=");
        bool still = args.Contains("still"), modes = args.Contains("modes");
        Hear = Arg(args, "hear=");
        float speed = args.Contains("run") ? Running : Walk;
        Directory.CreateDirectory(outDir);
        var hearing = HearingSettings.FromEnvironment();
        string key = Arg(args, "build=") ?? "cart";
        var builds = PushedBuild.All.Where(b => key == "all" || b.Key == key).ToArray();
        if (builds.Length == 0)
        {
            Console.Error.WriteLine($"No build \"{key}\": {string.Join(", ", PushedBuild.All.Select(b => b.Key))} or all.");
            return 2;
        }

        int bad = 0;
        foreach (var (name, build) in builds)
        {
            var cart = build;
            if (Arg(args, "play=") is { } play)
            {
                float metres = float.Parse(play, System.Globalization.CultureInfo.InvariantCulture) / 1000f;
                cart = cart with { Casters = cart.Casters.Select(c => c with { PlayMetres = metres }).ToArray() };
            }
            var steel = AcousticRegistry.GetProperties(cart.Frame);
            Console.WriteLine($"{cart.Name}: {cart.MassKg:F1} kg, basket floor {cart.BasketFloorKg(steel.DensityKgM3):F2} kg, " +
                              $"basket {cart.BasketKg(steel.DensityKgM3):F1} kg; pushed at {speed:F1} m/s; game level, compression " +
                              $"{hearing.Compression:F2}; writing to {outDir}\n");
            foreach (var floor in Floors())
            {
                foreach (var (load, riders) in Loads())
                {
                    string stem = $"{name}-{floor.Key}-{load}";
                    if (only is not null && !stem.Contains(only, StringComparison.Ordinal)) continue;
                    Console.WriteLine($"  {stem}: {floor.Name}");
                    bad += Heard(outDir, stem, hearing, new CarrierSolver.Setup(cart, floor.Build, riders, Seed(floor.Key)), still, modes, speed);
                }
            }
        }
        Console.WriteLine(bad == 0
            ? "\nEvery file is below full scale and holds only finite samples."
            : $"\n{bad} file(s) clipped or held a non-finite sample.");
        return bad == 0 ? 0 : 1;
    }

    /// <summary>The floors: a 120 mm slab on the ground under each, the deck's material and finish the floor's own, and
    /// last the slab Edwards et al. rolled their trolley over (section 10), to set the cart's floor beside theirs.</summary>
    private static FloorCase[] Floors()
    {
        var concrete = AcousticRegistry.GetProperties("Concrete");
        var tile = AcousticRegistry.GetProperties("Tile");
        return new[]
        {
            new FloorCase("shop", "trowelled shop slab",
                FloorBuild.Slab(concrete, span: 8f, width: 8f, thickness: 0.12f, FloorUnder.Ground, structureLoss: 0f,
                                finishRaMm: FloorBuild.TrowelledRaMm)),
            new FloorCase("carpark", "broomed car park, sawn bays",
                FloorBuild.Slab(concrete, span: 8f, width: 8f, thickness: 0.12f, FloorUnder.Ground, structureLoss: 0f)
                    with { Joints = new FloorJoints(3.6f, 0.003f, 0.03f, 0f) }),
            new FloorCase("tile", "porcelain tiles on a slab",
                FloorBuild.Slab(tile, span: 8f, width: 8f, thickness: 0.12f, FloorUnder.Ground, structureLoss: 0f)
                    with { Joints = new FloorJoints(0.6f, 0.003f, 0.001f, 0.0008f) }),
            new FloorCase("flags", "paving flags",
                FloorBuild.Slab(concrete, span: 8f, width: 8f, thickness: 0.05f, FloorUnder.Ground, structureLoss: 0f)
                    with { Joints = new FloorJoints(0.6f, 0.005f, 0.002f, 0.002f) }),
            new FloorCase("edwards", "Edwards et al.'s polished slab, 100 mm and 3 m square over a room",
                FloorBuild.Slab(concrete, span: 3f, width: 3f, thickness: 0.1f, FloorUnder.Air, structureLoss: 0f,
                                finishRaMm: FloorBuild.TrowelledRaMm)),
        };
    }

    /// <summary>Empty, and with a 450 g tin and a filled 75 cl wine bottle lying in the basket (estimates), each the closed
    /// shell ItemModes knows, filled: 400 g of beans in the tin, 750 g of wine in the bottle.</summary>
    private static IEnumerable<(string, CarrierSolver.Rider[])> Loads()
    {
        yield return ("empty", Array.Empty<CarrierSolver.Rider>());
        yield return ("loaded", new[]
        {
            new CarrierSolver.Rider("tin", "Metal", 0.45f,
                new ItemShape(ItemShapeKind.Shell, new Vector3(0.11f, 0.074f, 0.074f), 0.0002f), 0.15f, 0.1f, FillKg: 0.40f),
            new CarrierSolver.Rider("wine bottle", "Glass", 1.25f,
                new ItemShape(ItemShapeKind.Shell, new Vector3(0.30f, 0.076f, 0.076f), 0.004f), -0.2f, -0.12f, FillKg: 0.75f),
        });
    }

    private static int Seed(string floor)
    {
        int h = 17;
        foreach (char c in floor) h = h * 31 + c;
        return h;
    }

    private static string? Hear;

    private static int Heard(string outDir, string stem, HearingSettings hearing, CarrierSolver.Setup setup, bool still, bool modes, float speed)
    {
        var clock = Stopwatch.StartNew();
        var solver = new CarrierSolver(setup, 0.0, 0.0, 0.0) { HearOnly = Hear };
        if (modes)
        {
            var (frameKg, frameModes) = solver.Frame(setup);
            Console.WriteLine($"      frame {frameKg:F1} kg; its modes' shapes at the four wheels, then the riders");
            foreach (var m in frameModes)
                Console.WriteLine($"      frame {m.Hz,8:F0} Hz  modal {m.ModalMass,7:G3} kg  loss {m.Loss:G3}  shape {string.Join(' ', m.Shape.Select(v => v.ToString("F2")))}");
            foreach (var r in setup.Riders)
            {
                var material = AcousticRegistry.GetProperties(r.Material);
                foreach (var m in CarrierSolver.Filled(ItemModes.Body(material, r.Shape, r.MassKg - r.FillKg, new[] { new Vector2(0.3f, 0.5f) }, 0), r.MassKg - r.FillKg, r.FillKg))
                    Console.WriteLine($"      {r.Name,-12} {m.Hz,8:F0} Hz  modal {m.ModalMass,7:G3} kg  loss {m.Loss:G3}  shape {m.Shape[0]:F2}");
            }
            foreach (var (name, count) in solver.LooseModes)
                Console.WriteLine($"      {name}: {count} modes");
        }
        double settled = solver.Loads.Sum();
        const float moving = 4f, tail = 1f;
        var pascals = new float[(int)((moving + tail) * Rate)];
        int tick = Rate / 30, ticks = 0;
        long knocks = 0, hops = 0, rattles = 0, races = 0;
        double peak = 0, turned = 0, slipping = 0;
        var sources = new double[6];
        for (int at = 0; at < pascals.Length; at += tick)
        {
            float time = at / (float)Rate;
            solver.Push(time < moving && !still ? speed : 0f);
            solver.Render(pascals.AsSpan(at, Math.Min(tick, pascals.Length - at)));
            var (frame, wheels, riders, floor, whole, loose) = solver.TakeSources();
            var (k, h, r, newtons) = solver.TakeCounts();
            var (raced, degrees, slipped) = solver.TakeSwivels();
            if (time >= moving) continue;
            races += raced;
            turned = Math.Max(turned, degrees);
            slipping += slipped;
            sources[0] += Math.Pow(10, frame / 10);
            sources[1] += Math.Pow(10, wheels / 10);
            sources[2] += Math.Pow(10, riders / 10);
            sources[3] += Math.Pow(10, floor / 10);
            sources[4] += Math.Pow(10, whole / 10);
            sources[5] += Math.Pow(10, loose / 10);
            knocks += k;
            hops += h;
            rattles += r;
            peak = Math.Max(peak, newtons);
            ticks++;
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
        // A solve that ran away leaves no level to place it at and a silent file; that is a failure too.
        int bad = DropsSpike.Write(outDir, stem + ".wav", pcm, new List<(float, float, float)>())
                  + (float.IsFinite(declared) ? 0 : 1);
        for (int s = 0; s < sources.Length; s++) sources[s] /= Math.Max(1, ticks);
        Console.WriteLine($"      {declared:F1} dB at 1 m (loudest second); settled on {settled:F0} N; {knocks} knocks, {hops} landings, {rattles} rattles; " +
                          $"peak {peak:F0} N on a wheel; {cost:F1} s to solve; octaves {DropsSpike.OctaveLine(pcm)}");
        Console.WriteLine($"      sources at 1 m: frame {Db(sources[0]):F1} dB, wheels {Db(sources[1]):F1}, riders {Db(sources[2]):F1}, " +
                          $"floor {Db(sources[3]):F1}, whole bodies {Db(sources[4]):F1}, loose panels {Db(sources[5]):F1}");
        Console.WriteLine($"      swivels: {races} knocks in their races, turned {turned:F2} degrees at most, a tread slipping {slipping:F2} s");
        return bad;
    }

    private static double Db(double energy) => 10 * Math.Log10(Math.Max(1e-30, energy));

    private static string? Arg(string[] args, string name)
        => args.FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
}
