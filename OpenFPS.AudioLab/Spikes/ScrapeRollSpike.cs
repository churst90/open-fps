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
/// --scrape-roll [out=DIR]
///
/// Things sliding and rolling as real bodies (docs/PHYSICS_BOUNDARY.md 18.2 step 8, 18.14): a wooden block, a plastic
/// box and a steel bar shoved along and dragged over a wood, a concrete and a carpet floor; a glass bottle, a steel
/// pipe and a steel drum rolled over them. Each is stepped in a <see cref="BodyWorld"/>, and every tick its contact
/// with the floor (the load, the slip, the speed) drives <see cref="ContactNoise"/> and a
/// <see cref="ContactNoiseVoice"/>; a landing is heard through <see cref="DroppedThings.Impact"/> as the server hears
/// it. Rendered at game level: the contact's loudest second is its declared level, sixteen decibels under full scale
/// as an engine's is, and placed by the shipped hearing. Each file's peak, RMS, clipping and octaves are printed,
/// with the contact's level at a metre and what drove it.
/// </summary>
public static class ScrapeRollSpike
{
    private const int Rate = TransientSynth.SampleRate;
    private const float TickSeconds = BodyWorld.StepSeconds * BodyWorld.StepsPerTick;

    private static readonly (string Material, float X)[] Floors =
    {
        ("Wood", -9f), ("Concrete", -3f), ("Carpet", 3f), ("Metal", 9f),
    };

    private static readonly string[] HeardFloors = { "Wood", "Concrete", "Carpet" };

    private readonly record struct Thing(string Name, float MassKg, string Material, ItemShape Shape);

    private static readonly Thing[] Sliders =
    {
        new("wooden block", 2f, "Wood", new ItemShape(ItemShapeKind.Block, new Vector3(0.2f, 0.2f, 0.2f))),
        new("plastic box", 1f, "Plastic", new ItemShape(ItemShapeKind.Block, new Vector3(0.2f, 0.2f, 0.2f))),
        new("steel bar", 4.9f, "Metal", new ItemShape(ItemShapeKind.Bar, new Vector3(1f, 0.025f, 0.025f))),
    };

    /// <summary>Round things, lying along x: a wine bottle, a 40 mm steel pipe, an empty 200-litre drum (1.2 mm wall,
    /// about 19 kg).</summary>
    private static readonly Thing[] Rollers =
    {
        new("glass bottle", 0.5f, "Glass", new ItemShape(ItemShapeKind.Shell, new Vector3(0.28f, 0.08f, 0.08f))),
        new("steel pipe", 2.74f, "Metal", new ItemShape(ItemShapeKind.Tube, new Vector3(1f, 0.04f, 0.04f), 0.003f)),
        new("steel drum", 19f, "Metal", new ItemShape(ItemShapeKind.Shell, new Vector3(0.88f, 0.57f, 0.57f), 0.0012f)),
    };

    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();
        string outDir = Arg(args, "out=") ?? Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile),
            ".cache", "openfps-build", "scrape-roll", "renders");
        Directory.CreateDirectory(outDir);
        var hearing = HearingSettings.FromEnvironment();
        Console.WriteLine($"Scrape and roll: game level, compression {hearing.Compression:F2}; writing to {outDir}\n");

        Console.WriteLine("  floor      Ra mm    loss@1k  friction  E GPa");
        foreach (var (material, _) in Floors)
        {
            var p = AcousticRegistry.GetProperties(material);
            Console.WriteLine($"  {material,-9} {p.RoughnessMm,7:0.#####} {p.LossAt(1000f),8:F3} {ContactMaterial.Of(material).Friction,9:F2} {p.YoungsModulusGPa,6:F2}");
        }
        Console.WriteLine();
        Console.WriteLine("  file                                      secs   peak   rms  clip  nan  impact(s)");

        int bad = 0, n = 0;
        foreach (var floor in HeardFloors)
        {
            foreach (var item in Sliders)
            {
                n++;
                bad += Heard(outDir, $"{n:00}-{DropsSpike.Slug(item.Name)}-shoved-on-{DropsSpike.Slug(floor)}", hearing,
                             Move(item, floor, shove: 3f, dragSpeed: 0f, dragSeconds: 0f, roll: false));
                n++;
                bad += Heard(outDir, $"{n:00}-{DropsSpike.Slug(item.Name)}-dragged-on-{DropsSpike.Slug(floor)}", hearing,
                             Move(item, floor, shove: 0f, dragSpeed: 0.5f, dragSeconds: 3f, roll: false));
                if (floor == "Wood")
                {
                    // The bracket: the same drag with the anchor's steel shocks, unsoftened, to hear what the Hertz
                    // lengthening takes off the top.
                    n++;
                    bad += Heard(outDir, $"{n:00}-{DropsSpike.Slug(item.Name)}-dragged-on-wood-steel-shocks", hearing,
                                 Move(item, floor, shove: 0f, dragSpeed: 0.5f, dragSeconds: 3f, roll: false, steelShocks: true));
                }
            }
            foreach (var item in Rollers)
            {
                n++;
                bad += Heard(outDir, $"{n:00}-{DropsSpike.Slug(item.Name)}-rolled-on-{DropsSpike.Slug(floor)}", hearing,
                             Move(item, floor, shove: 1f, dragSpeed: 0f, dragSeconds: 0f, roll: true));
            }
        }
        n++;
        bad += Heard(outDir, $"{n:00}-glass-bottle-rolled-slowly-on-concrete", hearing,
                     Move(Rollers[0], "Concrete", shove: 0.3f, dragSpeed: 0f, dragSeconds: 0f, roll: true));

        Console.WriteLine(bad == 0
            ? "\nEvery file is below full scale and holds only finite samples."
            : $"\n{bad} file(s) clip or hold a non-finite sample.");
        return bad == 0 ? 0 : 1;
    }

    private sealed record Tick(float Newtons, float Slip, float Roll, float LevelDb, float ModesDb = 0f, float BandsDb = 0f);
    private sealed record Recording(float[] Pascals, List<(float Time, List<TransientSound> Sounds)> Impacts, List<Tick> Ticks,
                                    float ShockSeconds);

    /// <summary>
    /// One thing on one floor: shoved along it at <paramref name="shove"/> m/s, or dragged at
    /// <paramref name="dragSpeed"/> for <paramref name="dragSeconds"/> as a hand pulling it, or (round) rolled. Every
    /// tick's contact with the floor is heard as the law says; the render is pressure at a metre.
    /// </summary>
    private static Recording Move(Thing item, string floorMaterial, float shove, float dragSpeed, float dragSeconds, bool roll,
                                  bool steelShocks = false)
    {
        using var world = new BodyWorld();
        var floors = new Dictionary<string, int>();
        foreach (var (material, x) in Floors)
        {
            int shape = world.AddBox(new Vector3(3f, 0.1f, 4f));
            floors[material] = world.Add(shape, BodyMotion.Static, new Vector3(x, -0.1f, 0f), Quaternion.Identity, material);
        }
        float floorX = Floors.First(f => f.Material == floorMaterial).X;
        var contacts = new ContactStream();
        world.ReportContacts = true;

        int bodyShape;
        Quaternion pose;
        float lift;
        float rollRadius, rollLength;
        if (roll)
        {
            // A cylinder lying along x, as a capsule: its middle meets the floor along the same line.
            float radius = 0.5f * item.Shape.Size.Y, length = item.Shape.Size.X;
            bodyShape = world.AddCapsule(MathF.Max(0.01f, 0.5f * length - radius), radius);
            pose = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
            lift = radius;
            rollRadius = radius;
            rollLength = MathF.Max(0.01f, length - 2f * radius);
        }
        else
        {
            bodyShape = world.AddBox(item.Shape.Size * 0.5f);
            pose = Quaternion.Identity;
            lift = 0.5f * item.Shape.Size.Y;
            rollRadius = item.Shape.ContactRadiusMetres;
            rollLength = 0f;
        }
        int body = world.Add(bodyShape, BodyMotion.Dynamic, new Vector3(floorX, lift + 0.002f, -3.5f), pose,
                             item.Material, item.MassKg);
        if (shove > 0f) world.SetVelocity(body, new Vector3(0f, 0f, shove));
        if (roll) world.SetAngularVelocity(body, new Vector3(shove / rollRadius, 0f, 0f));

        var itemProps = AcousticRegistry.GetProperties(item.Material);
        var floorProps = AcousticRegistry.GetProperties(floorMaterial);
        // A carpet is laid on a slab: the slab is the plate.
        var pair = ContactNoise.Prepare(itemProps, item.MassKg, item.Shape, floorProps,
                                        DroppedThings.FloorPanelThicknessMetres,
                                        AcousticRegistry.GetProperties("Concrete"), seed: 7);
        if (steelShocks) pair = pair with { ShockSeconds = ContactNoise.ShockSeconds };
        var voice = new ContactNoiseVoice(pair, seed: 11);
        var spectrum = new ContactNoise.Spectrum(pair.Modes.Length);
        float friction = MathF.Sqrt(world.Friction(body) * world.Friction(floors[floorMaterial]));
        int floorId = BodyWorld.ContactId(floors[floorMaterial]);
        int bodyId = BodyWorld.ContactId(body);

        int perTick = (int)MathF.Round(TickSeconds * Rate);
        float seconds = dragSeconds > 0f ? dragSeconds + 1.5f : 4.5f;
        int ticks = (int)(seconds / TickSeconds);
        // A second past the last tick: what is still ringing rings out, as it would when the thing stops.
        var pascals = new float[ticks * perTick + Rate];
        var impacts = new List<(float, List<TransientSound>)>();
        var heard = new List<Tick>();
        for (int t = 0; t < ticks; t++)
        {
            float time = t * TickSeconds;
            if (dragSeconds > 0f && time < dragSeconds)
            {
                // The hand: along z at the drag speed, the body's own fall and bounce left to it.
                var v = world.Velocity(body);
                world.SetVelocity(body, new Vector3(0f, v.Y, dragSpeed));
            }
            contacts.Begin();
            world.Tick(contacts);
            contacts.Close();

            spectrum.Clear();
            bool touching = false;
            foreach (var contact in contacts.Events)
            {
                if (contact.Body != bodyId || contact.Other != floorId) continue;
                if (contact.Phase == ContactPhase.Began)
                {
                    var sounds = DroppedThings.Impact(contact, item.MassKg, DroppedThings.FixedMassKg, item.Shape,
                                                      new ItemShape(ItemShapeKind.Block, new Vector3(
                                                          DroppedThings.FloorPanelWidthMetres,
                                                          DroppedThings.FloorPanelHeightMetres,
                                                          DroppedThings.FloorPanelThicknessMetres)),
                                                      struckFixed: true);
                    if (sounds.Count > 0) impacts.Add((time, sounds));
                }
                if (contact.Phase == ContactPhase.Ended) continue;
                touching = true;
                float newtons = contact.NormalImpulse / TickSeconds;
                var velocity = world.Velocity(body);
                var along = velocity - contact.Normal * Vector3.Dot(velocity, contact.Normal);
                float slip = contact.SlipSpeed;
                float rolling = MathF.Max(0f, along.Length() - slip);
                ContactNoise.Hear(pair, newtons, slip, rolling, friction, rollRadius, rollLength, spectrum);
                heard.Add(new Tick(newtons, slip, rolling, spectrum.LevelDb, Db(spectrum.ModePascals), Db(spectrum.BandPascals)));
            }
            if (!touching) heard.Add(new Tick(0f, 0f, 0f, 0f));
            voice.Set(spectrum);
            voice.Render(pascals.AsSpan(t * perTick, perTick));
        }
        spectrum.Clear();
        voice.Set(spectrum);
        voice.Render(pascals.AsSpan(ticks * perTick));
        world.Remove(body);
        world.RemoveShape(bodyShape);
        return new Recording(pascals, impacts, heard, pair.ShockSeconds);
    }

    /// <summary>
    /// The run at game level: the contact's loudest second is its declared level, sixteen decibels under full scale
    /// (Vehicles.PeakHeadroomDb, the same terms as an engine), placed by the shipped hearing; the impacts as the drops
    /// are. Writes, measures and prints it.
    /// </summary>
    private static int Heard(string outDir, string stem, HearingSettings hearing, Recording run)
    {
        float declared = LoudestSecondDb(run.Pascals);
        var pcm = new float[run.Pascals.Length + Rate];
        if (declared > 0f)
        {
            float fullScale = 20e-6f * MathF.Pow(10f, (declared + VehicleProfile.PeakHeadroomDb) / 20f);
            float gain = hearing.Place(declared).Gain / fullScale;
            for (int i = 0; i < run.Pascals.Length; i++) pcm[i] = run.Pascals[i] * gain;
        }
        var times = new List<(float Time, float KnockDb, float PeakDb)>();
        int seed = 1;
        foreach (var (time, sounds) in run.Impacts)
        {
            float peak = 0f;
            foreach (var sound in sounds)
            {
                var one = TransientSynth.Render(sound, seed++);
                float gain = hearing.Place(sound.LevelDb).Gain;
                int at = (int)((time + sound.DelaySeconds) * Rate);
                for (int i = 0; i < one.Length && at + i < pcm.Length; i++)
                {
                    pcm[at + i] += one[i] * gain;
                    peak = MathF.Max(peak, MathF.Abs(one[i] * gain));
                }
            }
            float knock = sounds.Where(s => s.Character == SoundCharacter.Knock).Select(s => s.LevelDb).DefaultIfEmpty(0f).First();
            times.Add((time, knock, 20f * MathF.Log10(MathF.Max(1e-9f, peak))));
        }
        int bad = DropsSpike.Write(outDir, stem + ".wav", pcm, times);

        var moving = run.Ticks.Where(t => t.LevelDb > 0f).ToList();
        string Mean(Func<Tick, float> f) => moving.Count == 0 ? "-" : moving.Average(f).ToString("0.00", CultureInfo.InvariantCulture);
        Console.WriteLine($"      shocks {run.ShockSeconds * 1e3f:0.00} ms; contact {declared:F1} dB at 1 m (loudest second); {moving.Count} ticks heard, " +
                          $"mean load {Mean(t => t.Newtons)} N, slip {Mean(t => t.Slip)} m/s, roll {Mean(t => t.Roll)} m/s; " +
                          $"modes {Mean(t => t.ModesDb)} dB, floor and body {Mean(t => t.BandsDb)} dB; octaves {DropsSpike.OctaveLine(pcm)}");
        return bad;
    }

    /// <summary>A set of RMS pressures together as a level, dB.</summary>
    private static float Db(float[] pascals)
    {
        double sum = 0;
        foreach (float p in pascals) sum += (double)p * p;
        return sum <= 0 ? 0f : (float)(10.0 * Math.Log10(sum / (20e-6 * 20e-6)));
    }

    /// <summary>The loudest second's RMS as a level at a metre, dB; zero for silence.</summary>
    internal static float LoudestSecondDb(float[] pascals)
    {
        double best = 0;
        int window = Rate, hop = Rate / 10;
        for (int start = 0; start < Math.Max(1, pascals.Length - window + 1); start += hop)
        {
            double sum = 0;
            int end = Math.Min(pascals.Length, start + window);
            for (int i = start; i < end; i++) sum += (double)pascals[i] * pascals[i];
            best = Math.Max(best, sum / window);
        }
        return best <= 0 ? 0f : (float)(10.0 * Math.Log10(best / (20e-6 * 20e-6)));
    }

    private static string? Arg(string[] args, string name)
        => args.FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
}
