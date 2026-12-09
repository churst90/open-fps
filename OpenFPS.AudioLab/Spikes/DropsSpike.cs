using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Hearing;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --drops [out=DIR] [cost] [floors]
///
/// Dropped and thrown things as real bodies (docs/PHYSICS_BOUNDARY.md 18.2 step 7, 18.11): three items of
/// different mass and material — a glass bottle, a wooden block, a steel crowbar — let go over four floors
/// (wood, concrete, carpet, metal), and two of them thrown, all stepped in a <see cref="BodyWorld"/> and every
/// impact heard through the same contact and the same <see cref="ImpactAcoustics.Dropped"/> the server uses. Each
/// drop is rendered to a WAV beside the old scripted drop of the same item, floor and height, at game level (the
/// shipped hearing's placement), and every file's peak and RMS is printed. The shapes section (18.12-18.13) adds a
/// steel bar, a steel pipe, a glass bottle, a wooden plank and a plastic box, each dropped from one metre onto
/// concrete and wood, and prints each new render's peak, RMS, clipped samples, fall to 30 dB, octave levels over
/// the first 300 ms, and strongest tail peaks beside the notes its shape's law predicts. `measure=DIR` measures
/// WAVs already on disk the same way, so a round sits beside the one before it. The built-floors section (18.22,
/// alone with `floors`) lets six things fall from the hand on a joisted timber deck, a table top, a slab on the
/// ground and carpet on that slab, each heard by the half-sine law and by the contact solved in time (Drops).
/// <c>cost</c> (or always, after) also prices the server's warm-up and a tick with 1, 10 and 50 moving items on the
/// city's own tiles.
/// </summary>
public static class DropsSpike
{
    private const int Rate = TransientSynth.SampleRate;

    private static readonly (string Material, float X)[] Floors =
    {
        ("Wood", -9f), ("Concrete", -3f), ("Carpet", 3f), ("Metal", 9f),
    };

    private static readonly (string Name, float MassKg, string Material, ItemShape Shape)[] Items =
    {
        ("glass bottle", 0.5f, "Glass", new ItemShape(ItemShapeKind.Shell, new Vector3(0.08f, 0.28f, 0.08f))),
        ("wooden block", 2f, "Wood", new ItemShape(ItemShapeKind.Block, new Vector3(0.2f, 0.2f, 0.2f))),
        ("steel crowbar", 5f, "Metal", new ItemShape(ItemShapeKind.Bar, new Vector3(0.03f, 0.03f, 0.9f))),
    };

    /// <summary>The shapes Cody asked to hear (docs/PHYSICS_BOUNDARY.md 18.12): a bar, a pipe, a bottle, a plank and
    /// two boxes, each dropped from one metre onto concrete and onto a wood floor, old script beside new.</summary>
    private static readonly (string Name, float MassKg, string Material, ItemShape Shape)[] RingItems =
    {
        ("steel bar", 4.9f, "Metal", new ItemShape(ItemShapeKind.Bar, new Vector3(1f, 0.025f, 0.025f))),
        ("steel pipe", 2.74f, "Metal", new ItemShape(ItemShapeKind.Tube, new Vector3(1f, 0.04f, 0.04f), 0.003f)),
        ("glass bottle", 0.5f, "Glass", new ItemShape(ItemShapeKind.Shell, new Vector3(0.08f, 0.28f, 0.08f))),
        ("wooden plank", 1.63f, "Wood", new ItemShape(ItemShapeKind.Bar, new Vector3(1f, 0.1f, 0.025f))),
        ("plastic box", 1f, "Plastic", new ItemShape(ItemShapeKind.Box, new Vector3(0.2f, 0.2f, 0.2f))),
        ("cardboard box", 0.8f, "Cardboard", new ItemShape(ItemShapeKind.Box, new Vector3(0.4f, 0.3f, 0.3f), 0.004f)),
    };

    private static readonly string[] RingFloors = { "Concrete", "Wood" };

    /// <summary>The floors as built (18.22), top layer first: a timber deck on joists (16 mm boards, 235 mm joists at
    /// 400 mm, a 4.2 m span, a 12.5 mm ceiling), a table top in its frame, a slab on the ground and carpet on that slab.
    /// The half-sine law hears each as its face's tile panel.</summary>
    private static readonly (string Name, FloorLayer[] Layers)[] BuiltFloors =
    {
        ("joisted timber", new[] { new FloorLayer("Wood", new Vector3(4.2f, 0.2635f, 4.2f), -Vector3.UnitY, 0.2635f, 0.016f, 0.4f) }),
        ("table top", new[] { new FloorLayer("Wood", new Vector3(1.2f, 0.03f, 0.75f), -Vector3.UnitY, 0.03f) }),
        ("slab on ground", new[]
        {
            new FloorLayer("Concrete", new Vector3(6f, 0.12f, 6f), -Vector3.UnitY, 0.12f),
            new FloorLayer("Dirt", Vector3.Zero, -Vector3.UnitY, 1f, Ground: true),
        }),
        ("carpet on a slab", new[]
        {
            new FloorLayer("Carpet", new Vector3(6f, 0.01f, 6f), -Vector3.UnitY, 0.01f),
            new FloorLayer("Concrete", new Vector3(6f, 0.12f, 6f), -Vector3.UnitY, 0.12f),
            new FloorLayer("Dirt", Vector3.Zero, -Vector3.UnitY, 1f, Ground: true),
        }),
    };

    /// <summary>The things let fall on the built floors: the shapes beside the crowbar and the block.</summary>
    private static readonly (string Name, float MassKg, string Material, ItemShape Shape)[] FloorItems =
    {
        RingItems[0], Items[2], RingItems[2], RingItems[4], Items[1], RingItems[5],
    };

    /// <summary>Where the hand is: the item's middle, a metre and a third above the floor.</summary>
    private const float HandMetres = 1.3f;

    private static readonly Vector3 FloorPanel = new(DroppedThings.FloorPanelWidthMetres,
                                                     DroppedThings.FloorPanelHeightMetres,
                                                     DroppedThings.FloorPanelThicknessMetres);

    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();
        string outDir = Arg(args, "out=") ?? Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile),
            ".cache", "openfps-build", "drops", "renders");
        if (Arg(args, "measure=") is { } measureDir) return Measure(measureDir);

        Directory.CreateDirectory(outDir);
        var hearing = HearingSettings.FromEnvironment();
        Console.WriteLine($"Drops: game level, compression {hearing.Compression:F2}; writing to {outDir}\n");

        if (args.Any(a => a == "floors")) return RenderFloors(outDir, hearing);
        var files = Render(outDir, hearing);
        files += RenderRings(outDir, hearing);
        files += RenderFloors(outDir, hearing);
        Cost(args);
        return files;
    }

    // ═══ The render ═════════════════════════════════════════════════════════════════════════════

    private static int Render(string outDir, HearingSettings hearing)
    {
        Console.WriteLine("  file                                      secs   peak   rms  clip  nan  impact(s) at (s:knock dB/peak dBFS)");
        int bad = 0, n = 0;

        // One item at a time on each floor, so nothing meets another item and each fall is heard alone.
        foreach (var (material, x) in Floors)
        {
            foreach (var item in Items)
            {
                n++;
                var start = new Vector3(x, HandMetres, 0f);
                var flight = Fly(item, start, Vector3.Zero, material);
                string stem = $"{n:00}-new-{Slug(item.Name)}-on-{Slug(material)}";
                var pcm = Mix(flight.Impacts, hearing, out var times);
                bad += Write(outDir, stem + ".wav", pcm, times);
                if (item.Name.Contains("bottle"))
                {
                    var knocks = flight.Impacts.Select(i => i.Sounds.Where(x => x.Character == SoundCharacter.Knock)
                                                                    .Select(x => (float?)x.LevelDb).FirstOrDefault())
                                               .Where(v => v is not null).Select(v => v!.Value).ToList();
                    if (knocks.Count >= 2 && knocks[1] >= knocks[0])
                    {
                        Console.WriteLine($"  FAIL: {stem}: the second impact is {knocks[1]:F1} dB against the first's {knocks[0]:F1}");
                        bad++;
                    }
                }

                var old = OldScript(item, material, start);
                string oldStem = $"{n:00}-old-{Slug(item.Name)}-on-{Slug(material)}";
                var oldPcm = Mix(old, hearing, out var oldTimes);
                bad += Write(outDir, oldStem + ".wav", oldPcm, oldTimes);

                // The same floor and item, thrown: the bottle at concrete and the crowbar at wood.
                if ((item.Name.Contains("bottle") && material == "Concrete") || (item.Name.Contains("crowbar") && material == "Wood"))
                {
                    n++;
                    var from = new Vector3(x, HandMetres, -2f);
                    var forward = Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.2f));
                    var thrown = Fly(item, from, forward * DroppedThings.ThrowSpeed(item.MassKg), material);
                    string thrownStem = $"{n:00}-new-{Slug(item.Name)}-thrown-on-{Slug(material)}";
                    var thrownPcm = Mix(thrown.Impacts, hearing, out var thrownTimes);
                    bad += Write(outDir, thrownStem + ".wav", thrownPcm, thrownTimes);

                    n++;
                    var oldThrown = OldScript(item, material, from);
                    string oldThrownStem = $"{n:00}-old-{Slug(item.Name)}-from-the-hand-on-{Slug(material)}";
                    var oldThrownPcm = Mix(oldThrown, hearing, out var oldThrownTimes);
                    bad += Write(outDir, oldThrownStem + ".wav", oldThrownPcm, oldThrownTimes);
                }
            }
        }
        Console.WriteLine(bad == 0
            ? "\nEvery file is below full scale and holds only finite samples."
            : $"\n{bad} file(s) clip or hold a non-finite sample.");
        return bad == 0 ? 0 : 1;
    }

    /// <summary>
    /// The shapes Cody asked for: each dropped from one metre onto concrete and onto wood, the new render beside the
    /// old script's, with the tail's strongest spectral peaks beside the notes the item's law predicts. The peak/RMS
    /// /clip line comes from <see cref="Write"/>; this adds the mode check.
    /// </summary>
    private static int RenderRings(string outDir, HearingSettings hearing)
    {
        Console.WriteLine("\nShapes: one metre onto concrete and wood, old script beside new");
        Console.WriteLine("  file                                      secs   peak   rms  clip  nan  impact(s) at (s:knock dB/peak dBFS)");
        int bad = 0, n = 100;
        foreach (string material in RingFloors)
        {
            float x = FloorX(material);
            foreach (var item in RingItems)
            {
                n++;
                var start = new Vector3(x, 1f + item.Shape.Size.Y * 0.5f, 0f);
                var flight = Fly(item, start, Vector3.Zero, material);
                string stem = $"{n:00}-new-{Slug(item.Name)}-from-1m-on-{Slug(material)}";
                var pcm = Mix(flight.Impacts, hearing, out var times);
                bad += Write(outDir, stem + ".wav", pcm, times, detailed: true);

                var old = OldScript(item, material, start);
                string oldStem = $"{n:00}-old-{Slug(item.Name)}-from-1m-on-{Slug(material)}";
                var oldPcm = Mix(old, hearing, out var oldTimes);
                bad += Write(outDir, oldStem + ".wav", oldPcm, oldTimes);

                var itemMaterial = AcousticRegistry.GetProperties(item.Material);
                var floorMaterial = AcousticRegistry.GetProperties(material);
                var first = flight.Impacts.Count > 0 ? flight.Impacts[0] : null;
                float speed = first?.Speed ?? MathF.Sqrt(2f * Earth.StandardGravity);
                var contactAt = first?.Point ?? Vector3.Zero;
                float contact = ItemModes.ContactSeconds(itemMaterial, floorMaterial, item.MassKg, DroppedThings.FixedMassKg,
                                                         item.Shape.ContactRadiusMetres, speed);
                float reducedMass = item.MassKg * DroppedThings.FixedMassKg / (item.MassKg + DroppedThings.FixedMassKg);
                var modes = ItemModes.Landed(itemMaterial, item.Shape, item.MassKg, floorMaterial,
                                             DroppedThings.FloorPanelThicknessMetres, item.MassKg * Earth.StandardGravity,
                                             contact, reducedMass, ImpactAcoustics.SeedFor(contactAt, speed), out _);
                static string Db(float gain)
                {
                    float db = 20f * MathF.Log10(MathF.Max(1e-3f, gain));
                    return (MathF.Abs(db) < 0.5f ? 0f : db).ToString("F0", CultureInfo.InvariantCulture);
                }
                string predicted = modes.Count == 0 ? "none"
                    : string.Join(", ", modes.Select(m => $"{m.Hz:F0} Hz ({Db(m.Gain)} dB, {m.Seconds:F2} s)"));
                float blow = first?.Time ?? 0f;
                float longest = modes.Count > 0 ? modes.Max(m => m.Seconds) : 0.05f;
                // The bright modes live for tens of milliseconds: the tail must start at the blow, not after
                // the long low mode's first tenth, or the render is judged only by its slowest partial.
                float from = blow + 0.005f;
                float window = Math.Clamp(MathF.Min(longest, 0.25f), 0.05f, 0.25f);
                var peaks = TailPeaks(pcm, from, window, 8);
                string measured = peaks.Count == 0 ? "none"
                    : string.Join(", ", peaks.Select(f => $"{f:F0} Hz"));
                // The floor's ring against the item's strongest mode, as the drop law sets it (18.21).
                var heard = ImpactAcoustics.Dropped(itemMaterial, floorMaterial, item.Shape, contactAt, speed, item.MassKg,
                                                    DroppedThings.FixedMassKg, FloorPanel.X, FloorPanel.Y, FloorPanel.Z);
                var rings = heard.Where(t => t.Character == SoundCharacter.Ring).ToList();
                string floorRing = rings.Count == 2
                    ? $"floor ring {rings[1].Hz:F0} Hz at {rings[1].LevelDb - rings[0].LevelDb:+0.0;-0.0} dB against the item's strongest mode"
                    : "no floor ring";
                Console.WriteLine($"      {stem}: predicted {predicted}; tail peaks {measured}; {floorRing}");
            }
        }
        Console.WriteLine(bad == 0
            ? "\nEvery shape file is below full scale and holds only finite samples."
            : $"\n{bad} shape file(s) clip or hold a non-finite sample.");
        return bad == 0 ? 0 : 1;
    }

    /// <summary>
    /// The floors as built (18.22): each thing let go from the hand onto each floor, the same bounces heard twice,
    /// by the half-sine drop law on the face's tile panel and by the contact solved in time on the floor as built
    /// (Drops). The in-time line adds the first landing's split, the floor's part (its knock, modes, near field and
    /// the thing's stop) against the thing's own ring, peak and energy, and the longest render's time.
    /// </summary>
    private static int RenderFloors(string outDir, HearingSettings hearing)
    {
        Console.WriteLine("\nBuilt floors: from the hand, half-sine beside the contact in time");
        Console.WriteLine("  file                                      secs   peak   rms  clip  nan  impact(s) at (s:knock dB/peak dBFS)");
        int bad = 0, n = 0;
        foreach (var (floorName, layers) in BuiltFloors)
        {
            if (!Drops.TryFloor(layers, out var floor, out string face, out float faceMetres, out string? under, out bool onGround))
            {
                Console.WriteLine($"  FAIL: {floorName} reads as no floor");
                bad++;
                continue;
            }
            Console.WriteLine($"    {floorName}: {floor.Material} {floor.Shape} {floor.Length:F2} x {floor.Width:F2} x {floor.Thickness:F3} m, " +
                              $"{floor.Support}, face {face} {faceMetres * 1000f:F0} mm{(under != null ? $" on {under}" : "")}{(onGround ? ", on the ground" : "")}");
            foreach (var item in FloorItems)
            {
                n++;
                var start = new Vector3(FloorX(face), HandMetres, 0f);
                var flight = Fly(item, start, Vector3.Zero, face);
                string stem = $"{n:00}-{Slug(item.Name)}-on-{Slug(floorName)}";
                var oldPcm = Mix(flight.Impacts, hearing, out var oldTimes);
                bad += Write(outDir, stem + "-halfsine.wav", oldPcm, oldTimes);

                float end = flight.Impacts.Count == 0 ? 0.5f : flight.Impacts.Max(i => i.Time) + 3f;
                var mix = new float[(int)(end * Rate)];
                var times = new List<(float Time, float KnockDb, float PeakDb)>();
                double slowest = 0;
                string split = "";
                for (int k = 0; k < flight.Impacts.Count; k++)
                {
                    var impact = flight.Impacts[k];
                    var drop = new Drop(floor, face, faceMetres, under, onGround, item.Material, item.Shape, item.MassKg,
                                        impact.Speed, Earth.StandardGravity, ImpactAcoustics.SeedFor(impact.Point, impact.Speed) & 3);
                    var clock = Stopwatch.StartNew();
                    var pcm = Drops.Render(drop, Rate, out float db);
                    slowest = Math.Max(slowest, clock.Elapsed.TotalMilliseconds);
                    float gain = hearing.Place(db).Gain;
                    int at = (int)(impact.Time * Rate);
                    float peak = 0f;
                    for (int i = 0; i < pcm.Length && at + i < mix.Length; i++)
                    {
                        mix[at + i] += pcm[i] * gain;
                        peak = MathF.Max(peak, MathF.Abs(pcm[i] * gain));
                    }
                    times.Add((impact.Time, db, 20f * MathF.Log10(MathF.Max(1e-9f, peak))));
                    if (k == 0) split = Split(drop);
                }
                bad += Write(outDir, stem + "-intime.wav", mix, times);
                Console.WriteLine($"      {stem}: {split}; slowest landing {slowest:F0} ms");
            }
        }
        Console.WriteLine(bad == 0
            ? "\nEvery built-floor file is below full scale and holds only finite samples."
            : $"\n{bad} built-floor file(s) clip, hold a non-finite sample or found no floor.");
        return bad == 0 ? 0 : 1;
    }

    /// <summary>A landing's floor part against the thing's own ring: the same contact run twice, once heard whole
    /// and once only the thing's modes (the parts are summed after the dynamics, so the difference is the floor).</summary>
    private static string Split(in Drop drop)
    {
        var all = Drops.RenderPascals(drop, Rate, out _);
        var ring = Drops.RenderPascals(drop, Rate, out _, heard: 64);
        double floorPeak = 0, ringPeak = 0, floorEnergy = 0, ringEnergy = 0;
        for (int i = 0; i < all.Length; i++)
        {
            double r = i < ring.Length ? ring[i] : 0, f = all[i] - r;
            floorPeak = Math.Max(floorPeak, Math.Abs(f));
            ringPeak = Math.Max(ringPeak, Math.Abs(r));
            floorEnergy += f * f;
            ringEnergy += r * r;
        }
        static string Db(double a, double b) => (10 * Math.Log10(Math.Max(1e-30, a) / Math.Max(1e-30, b))).ToString("+0.0;-0.0", CultureInfo.InvariantCulture);
        // Each part's own peak, dB SPL at a metre on the anchor: modes, dense field, the thing's stop, the floor's
        // own motion, the near field, the thing's ring.
        var parts = new List<string>();
        foreach (var (bit, name) in new[] { (1, "modes"), (2, "field"), (4, "stop"), (8, "motion"), (16, "near"), (64, "ring") })
        {
            var part = Drops.RenderPascals(drop, Rate, out float pk, heard: bit);
            int at = 0;
            for (int i = 0; i < part.Length; i++) if (MathF.Abs(part[i]) > MathF.Abs(part[at])) at = i;
            if (pk > 0f) parts.Add($"{name} {20f * MathF.Log10(pk / 2e-5f) + StruckThings.LevelAnchorDb:F0}@{1000.0 * at / Rate:F1}ms");
        }
        string split = ringPeak > 0
            ? $"floor against ring: peak {Db(floorPeak * floorPeak, ringPeak * ringPeak)} dB, energy {Db(floorEnergy, ringEnergy)} dB"
            : "no ring";
        return $"{split}; parts dB SPL: {string.Join(", ", parts)}";
    }

    private static float FloorX(string material)
    {
        foreach (var (name, x) in Floors) if (name == material) return x;
        return 0f;
    }

    /// <summary>
    /// The strongest local maxima in a stretch of the render, 40 Hz to 12 kHz, by a Hann-windowed FFT: the tail's
    /// partials as heard, to set beside the item's predicted modes. Peaks within 20 Hz of a stronger one are the
    /// same partial's leakage and are not listed twice.
    /// </summary>
    private static List<float> TailPeaks(float[] pcm, float fromSeconds, float windowSeconds, int count)
    {
        int start = Math.Max(0, (int)(fromSeconds * Rate));
        int n = 1;
        while (n < windowSeconds * Rate) n <<= 1;
        var buffer = new System.Numerics.Complex[n];
        int take = Math.Min(n, Math.Max(0, pcm.Length - start));
        for (int i = 0; i < take; i++)
        {
            float w = 0.5f - 0.5f * MathF.Cos(MathF.Tau * i / (n - 1));
            buffer[i] = new System.Numerics.Complex(pcm[start + i] * w, 0);
        }
        Spectrum.Fft(buffer);

        int lowBin = Math.Max(1, (int)(40f * n / Rate));
        int highBin = Math.Min(n / 2 - 1, (int)(12000f * n / Rate));
        var found = new List<(float Hz, double Power)>();
        for (int k = lowBin + 1; k < highBin; k++)
        {
            double a = buffer[k - 1].Real * buffer[k - 1].Real + buffer[k - 1].Imaginary * buffer[k - 1].Imaginary;
            double b = buffer[k].Real * buffer[k].Real + buffer[k].Imaginary * buffer[k].Imaginary;
            double c = buffer[k + 1].Real * buffer[k + 1].Real + buffer[k + 1].Imaginary * buffer[k + 1].Imaginary;
            if (!(b > a && b >= c)) continue;
            // Parabolic interpolation of the log magnitude: the bin grid is about 3 Hz, the ear's not.
            double offset = 0.5 * (a - c) / Math.Max(1e-30, a - 2 * b + c);
            double hz = (k + Math.Clamp(offset, -0.5, 0.5)) * (double)Rate / n;
            if (hz < 40 || hz > 12000) continue;
            found.Add(((float)hz, b));
        }
        found.Sort((x, y) => y.Power.CompareTo(x.Power));
        var peaks = new List<float>(count);
        foreach (var (hz, _) in found)
        {
            if (peaks.Any(p => MathF.Abs(p - hz) < 20f)) continue;
            peaks.Add(hz);
            if (peaks.Count >= count) break;
        }
        return peaks;
    }

    private sealed record ImpactAt(float Time, List<TransientSound> Sounds, Vector3 Point, float Speed);
    private sealed record Flight(List<ImpactAt> Impacts, int Ticks, float Seconds);

    /// <summary>
    /// One body falling (or thrown) in a small scene: four static floors, a body of the item's declared size and
    /// mass, and its contacts read as the server reads them. The floor is struck as the game's tile panel: the
    /// server's floors are mesh tiles and carry no panel size of their own.
    /// </summary>
    private static Flight Fly((string Name, float MassKg, string Material, ItemShape Shape) item, Vector3 start, Vector3 velocity,
                              string floorMaterial)
    {
        using var world = new BodyWorld();
        foreach (var (material, x) in Floors)
        {
            int shape = world.AddBox(new Vector3(3f, 0.1f, 3f));
            world.Add(shape, BodyMotion.Static, new Vector3(x, -0.1f, 0f), Quaternion.Identity, material);
        }
        var contacts = new ContactStream();
        world.ReportContacts = true;
        int bodyShape = world.AddBox(item.Shape.Size * 0.5f);
        int body = world.Add(bodyShape, BodyMotion.Dynamic, start, Quaternion.Identity, item.Material, item.MassKg);
        world.SetVelocity(body, velocity);

        var impacts = new List<ImpactAt>();
        int ticks = 0;
        for (; ticks < 400; ticks++)
        {
            contacts.Begin();
            world.Tick(contacts);
            contacts.Close();
            float time = ticks * BodyWorld.StepSeconds * BodyWorld.StepsPerTick;
            foreach (var contact in contacts.Events)
            {
                if (contact.Phase != ContactPhase.Began || contact.Body != BodyWorld.ContactId(body)) continue;
                var sounds = DroppedThings.Impact(contact, item.MassKg, DroppedThings.FixedMassKg,
                                                  item.Shape, new ItemShape(ItemShapeKind.Block, FloorPanel), struckFixed: true);
                if (sounds.Count > 0) impacts.Add(new ImpactAt(time, sounds, contact.Point, contact.ClosingSpeed));
            }
            if (world.State(body).Sleeping) break;
        }
        world.Remove(body);
        world.RemoveShape(bodyShape);
        return new Flight(impacts, ticks, ticks * BodyWorld.StepSeconds * BodyWorld.StepsPerTick);
    }

    /// <summary>The scripted drop (HandsService with no body world): one impact at once, at sqrt(2gh), on the fixed
    /// floor's tile panel, by the half-sine drop law.</summary>
    private static List<ImpactAt> OldScript((string Name, float MassKg, string Material, ItemShape Shape) item, string floorMaterial, Vector3 from)
    {
        float fall = MathF.Max(0.05f, from.Y);
        float speed = MathF.Sqrt(2f * Earth.StandardGravity * fall);
        var at = new Vector3(from.X, 0f, from.Z);
        var sounds = ImpactAcoustics.Dropped(AcousticRegistry.GetProperties(item.Material),
                                             AcousticRegistry.GetProperties(floorMaterial), item.Shape, at, speed,
                                             item.MassKg, DroppedThings.FixedMassKg, FloorPanel.X, FloorPanel.Y, FloorPanel.Z);
        return sounds.Count == 0 ? new List<ImpactAt>() : new List<ImpactAt> { new(0f, sounds, at, speed) };
    }

    /// <summary>Every impact's transients at their contact times, each at the level the shipped hearing places it.
    /// The times also carry the impact's knock level at a metre and the peak of its own transients, dBFS.</summary>
    private static float[] Mix(List<ImpactAt> impacts, HearingSettings hearing, out List<(float Time, float KnockDb, float PeakDb)> times)
    {
        float end = impacts.Count == 0 ? 0.5f : impacts.Max(i => i.Time) + 3f;
        var mix = new float[(int)(end * Rate)];
        var peaks = new float[impacts.Count];
        int seed = 1;
        for (int k = 0; k < impacts.Count; k++)
        {
            var impact = impacts[k];
            int offset = (int)(impact.Time * Rate);
            foreach (var sound in impact.Sounds)
            {
                var pcm = TransientSynth.Render(sound, seed++);
                float gain = hearing.Place(sound.LevelDb).Gain;
                int at = offset + (int)(sound.DelaySeconds * Rate);
                for (int i = 0; i < pcm.Length && at + i < mix.Length; i++)
                {
                    mix[at + i] += pcm[i] * gain;
                    peaks[k] = MathF.Max(peaks[k], MathF.Abs(pcm[i] * gain));
                }
            }
        }
        times = impacts.Select((i, k) => (i.Time,
            i.Sounds.Where(x => x.Character == SoundCharacter.Knock).Select(x => x.LevelDb)
                    .DefaultIfEmpty(i.Sounds.Count > 0 ? i.Sounds.Max(x => x.LevelDb) : 0f).First(),
            20f * MathF.Log10(MathF.Max(1e-9f, peaks[k])))).ToList();
        return mix;
    }

    /// <summary>Writes one file, measures it, and prints its line. True when it clips or holds a non-finite sample.
    /// A detailed line adds the tail's fall to 30 dB under its first impact and the octave levels over the first
    /// 300 ms after it, which a round compares with the one before.</summary>
    internal static int Write(string outDir, string name, float[] pcm, List<(float Time, float KnockDb, float PeakDb)> times,
                             bool detailed = false)
    {
        float peak = 0f;
        double sum = 0;
        int clip = 0, nan = 0;
        foreach (float v in pcm)
        {
            if (!float.IsFinite(v)) { nan++; continue; }
            float a = MathF.Abs(v);
            if (a > peak) peak = a;
            if (a >= 0.999f) clip++;
            sum += (double)v * v;
        }
        float peakDb = 20f * MathF.Log10(MathF.Max(1e-9f, peak));
        float rmsDb = 10f * MathF.Log10(MathF.Max(1e-12f, (float)(sum / Math.Max(1, pcm.Length))));
        File.WriteAllBytes(Path.Combine(outDir, name), WeaponSynth.ToWav16(pcm, Rate));
        string at = string.Join(", ", times.Select(t => $"{t.Time.ToString("0.000", CultureInfo.InvariantCulture)}:{t.KnockDb.ToString("0.0", CultureInfo.InvariantCulture)}/{t.PeakDb.ToString("0.0", CultureInfo.InvariantCulture)}"));
        Console.WriteLine($"  {name,-42} {pcm.Length / (float)Rate,4:F2} {peakDb,6:F1} {rmsDb,6:F1} {clip,4} {nan,3}  {at}");
        if (detailed) Console.WriteLine($"      T30 {Tail30(pcm):F2} s; {OctaveLine(pcm)}");
        return clip > 0 || nan > 0 ? 1 : 0;
    }

    /// <summary>
    /// Measures WAVs already on disk with the same numbers (a round's files beside the next round's): the loudest
    /// 5 ms is the impact, and the fall and octave levels follow it. A file that cannot be read says so.
    /// </summary>
    private static int Measure(string dir)
    {
        Console.WriteLine($"Measure: {dir}");
        Console.WriteLine("  file                                       secs   peak   rms  clip  T30  octave dBFS 125..8000 Hz");
        foreach (string file in Directory.GetFiles(dir, "*.wav").OrderBy(f => f, StringComparer.Ordinal))
        {
            float[] pcm;
            try { pcm = WeaponSynth.ReadWav16Mono(File.ReadAllBytes(file)); }
            catch { Console.WriteLine($"  {Path.GetFileName(file),-42} unreadable"); continue; }
            float peak = 0f;
            double sum = 0;
            int clip = 0, nan = 0;
            foreach (float v in pcm)
            {
                if (!float.IsFinite(v)) { nan++; continue; }
                float a = MathF.Abs(v);
                if (a > peak) peak = a;
                if (a >= 0.999f) clip++;
                sum += (double)v * v;
            }
            float peakDb = 20f * MathF.Log10(MathF.Max(1e-9f, peak));
            float rmsDb = 10f * MathF.Log10(MathF.Max(1e-12f, (float)(sum / Math.Max(1, pcm.Length))));
            Console.WriteLine($"  {Path.GetFileName(file),-42} {pcm.Length / (float)Rate,4:F2} {peakDb,6:F1} {rmsDb,6:F1} {clip,4} {Tail30(pcm),4:F2}  {OctaveLine(pcm)}");
            if (clip > 0 || nan > 0) return 1;
        }
        return 0;
    }

    /// <summary>
    /// Time for the sound to fall 30 dB under its loudest 5 ms, after that loudest block: the first impact's
    /// own fall, so a later bounce is not mistaken for the tail.
    /// </summary>
    private static float Tail30(float[] pcm)
    {
        int window = Math.Max(1, Rate / 200), hop = Math.Max(1, Rate / 1000);
        var rms = new List<double>();
        for (int start = 0; start + window <= pcm.Length; start += hop)
        {
            double sum = 0;
            for (int i = 0; i < window; i++) sum += (double)pcm[start + i] * pcm[start + i];
            rms.Add(Math.Sqrt(sum / window));
        }
        if (rms.Count == 0) return 0f;
        int loudest = 0;
        for (int i = 1; i < rms.Count; i++) if (rms[i] > rms[loudest]) loudest = i;
        double floor = rms[loudest] * Math.Pow(10, -30.0 / 20.0);
        for (int i = loudest + 1; i < rms.Count; i++)
        {
            if (rms[i] > floor) continue;
            double above = rms[i - 1], below = rms[i];
            double between = (above - floor) / Math.Max(1e-30, above - below);
            return (float)((i - loudest - 1 + between) * hop / (double)Rate);
        }
        return pcm.Length / (float)Rate - loudest * hop / (float)Rate;
    }

    /// <summary>Octave band levels, dBFS, over the first 300 ms after the loudest 5 ms: 125 to 8000 Hz, six bands.</summary>
    internal static string OctaveLine(float[] pcm)
    {
        int window = Math.Max(1, Rate / 200);
        int loudest = 0;
        double loudestRms = 0;
        for (int start = 0; start + window <= pcm.Length; start += Math.Max(1, Rate / 1000))
        {
            double sum = 0;
            for (int i = 0; i < window; i++) sum += (double)pcm[start + i] * pcm[start + i];
            if (sum > loudestRms) { loudestRms = sum; loudest = start; }
        }
        int from = Math.Max(0, loudest - window / 2);
        int n = 1;
        while (n < 0.3f * Rate) n <<= 1;
        var buffer = new System.Numerics.Complex[n];
        int take = Math.Min(n, Math.Max(0, pcm.Length - from));
        for (int i = 0; i < take; i++)
        {
            float w = 0.5f - 0.5f * MathF.Cos(MathF.Tau * i / (n - 1));
            buffer[i] = new System.Numerics.Complex(pcm[from + i] * w, 0);
        }
        Spectrum.Fft(buffer);
        float[] edges = { 125f, 250f, 500f, 1000f, 2000f, 4000f, 8000f };
        var parts = new List<string>(edges.Length);
        double norm = 16.0 / (3.0 * n * n);
        for (int b = 0; b < edges.Length - 1; b++)
        {
            int low = Math.Max(1, (int)(edges[b] * n / Rate));
            int high = Math.Min(n / 2 - 1, (int)(edges[b + 1] * n / Rate));
            double power = 0;
            for (int k = low; k <= high; k++)
                power += buffer[k].Real * buffer[k].Real + buffer[k].Imaginary * buffer[k].Imaginary;
            parts.Add($"{10.0 * Math.Log10(Math.Max(1e-15, power * norm)):F0}");
        }
        return string.Join(" ", parts);
    }

    internal static string Slug(string s) => s.ToLowerInvariant().Replace(' ', '-');

    // ═══ What the server's bodies cost ══════════════════════════════════════════════════════════

    private static void Cost(string[] args)
    {
        Console.WriteLine("\nBodies: tick cost with moving items (four 120 Hz steps a tick)");
        using (var world = new BodyWorld())
        {
            world.Add(world.AddBox(new Vector3(60f, 0.5f, 60f)), BodyMotion.Static, new Vector3(0f, -0.5f, 0f),
                      Quaternion.Identity, "Concrete");
            int shape = world.AddBox(new Vector3(0.15f, 0.15f, 0.15f));
            foreach (int n in new[] { 1, 10, 50 })
            {
                var ids = new List<int>();
                for (int i = 0; i < n; i++)
                    ids.Add(world.Add(shape, BodyMotion.Dynamic, new Vector3((i % 10) * 0.5f - 2f, 60f + i / 10, 0.25f),
                                      Quaternion.Identity, "Wood", 2f));
                var times = new List<double>();
                for (int i = 0; i < 100; i++) times.Add(Time(world));
                Console.WriteLine($"  {n,2} moving item(s), four floors, no map tiles: {Stat(times)}");
                foreach (int id in ids) world.Remove(id);
            }
        }

        if (args.Contains("no-city")) return;
        CityCost();
    }

    /// <summary>The city's own tiles through PieceBodies: the warm-up's adds a tick, then ticks with 0, 1, 10 and 50 moving items.</summary>
    private static void CityCost()
    {
        var clock = Stopwatch.StartNew();
        string dir = Path.Combine(Path.GetTempPath(), "openfps-drops-city-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "maps"));
        File.Copy(LabPaths.Server("maps", "city.json"), Path.Combine(dir, "maps", "city.json"));
        var maps = new MapManager(new MapRepository(Path.Combine(dir, "maps")),
                                  new PrefabRepository(LabPaths.Server("prefabs")));
        maps.Initialize();
        Directory.Delete(dir, true);
        if (!maps.TryGetMap("city", out var mapWorld, out _, out _, out _) || !maps.TryGetGeometry("city", out var geometry))
        { Console.WriteLine("  city: no triangle world"); return; }
        double loadMs = clock.Elapsed.TotalMilliseconds;

        using var world = new BodyWorld(PhysicsConstants.GravityOf(mapWorld));
        using var pieces = new PieceBodies(world);
        var ready = new Dictionary<(TileKey, ulong), PreparedPiece>();
        var leaves = new Dictionary<ulong, PreparedPiece>();
        var made = Stopwatch.StartNew();
        int prepared = 0, preparedLeaves = 0;
        foreach (ref readonly var inst in geometry.World.Instances)
        {
            if (inst.Piece.IsEmpty) continue;
            if (inst.Owner >= 0)
            {
                if (leaves.ContainsKey(inst.Piece.Signature)) continue;
                leaves[inst.Piece.Signature] = PieceBodies.Prepare(inst.Piece);
                preparedLeaves++;
                continue;
            }
            var key = (inst.Piece.Key, inst.Piece.Signature);
            if (ready.ContainsKey(key)) continue;
            ready[key] = PieceBodies.Prepare(inst.Piece);
            prepared++;
        }
        made.Stop();
        PreparedPiece? Take(GeometryPiece piece)
        {
            if (leaves.Remove(piece.Signature, out var leaf)) return leaf;
            var key = (piece.Key, piece.Signature);
            if (!ready.Remove(key, out var p)) return null;
            return p;
        }
        pieces.Follow(geometry.World, Take);
        int tiles = pieces.TileCount;
        var warm = new List<double>();
        while (pieces.PendingBodies > 0)
        {
            var t = Stopwatch.StartNew();
            pieces.Follow(geometry.World, Take);
            pieces.Pump(4);
            world.Tick();
            t.Stop();
            warm.Add(t.Elapsed.TotalMilliseconds);
        }
        Console.WriteLine($"  city: map {loadMs:F0} ms, {prepared} tile pieces and {preparedLeaves} leaf builds made in {made.Elapsed.TotalMilliseconds:F0} ms, "
                        + $"{tiles} tiles, {pieces.LeafCount} door leaves, {pieces.PendingBodies} queued; warm-up {warm.Count} ticks, "
                        + $"worst {warm.Max():F2} ms, mean {warm.Average():F2} ms");
        var steady = new List<double>();
        for (int i = 0; i < 100; i++)
        {
            var t = Stopwatch.StartNew();
            pieces.Follow(geometry.World, Take);
            pieces.Pump(4);
            world.Tick();
            t.Stop();
            steady.Add(t.Elapsed.TotalMilliseconds);
        }
        Console.WriteLine($"  city, no moving bodies ({world.BodyCount} static/kinematic bodies): {Stat(steady)}");

        int box = world.AddBox(new Vector3(0.15f, 0.15f, 0.15f));
        foreach (int n in new[] { 1, 10, 50 })
        {
            var ids = new List<int>();
            for (int i = 0; i < n; i++)
                ids.Add(world.Add(box, BodyMotion.Dynamic, new Vector3(i * 0.5f, 60f + i, 0f), Quaternion.Identity, "Wood", 2f));
            var times = new List<double>();
            for (int i = 0; i < 100; i++) times.Add(Time(world));
            Console.WriteLine($"  city, {n,2} moving item(s): {Stat(times)}");
            foreach (int id in ids) world.Remove(id);
        }
        world.RemoveShape(box);

        // A drop's first contact on the city's ground: the tick it begins in, against the ticks beside it.
        var any = new AcceptAll();
        var spawn = maps.GetSpawnPoint("city").Position;
        float floor = geometry.World.FloorAt(spawn.X, spawn.Z, spawn.Y + 2f, GeometryLayers.Ground, ref any, out var hit);
        if (floor < -900f) { Console.WriteLine("  city: no floor at the spawn point for a first-contact check"); return; }
        int ballShape = world.AddSphere(0.2f);
        int ball = world.Add(ballShape, BodyMotion.Dynamic, new Vector3(spawn.X, floor + 1.3f, spawn.Z), Quaternion.Identity, "Metal", 0.5f);
        var contacts = new ContactStream();
        world.ReportContacts = true;
        var drop = new List<double>();
        int firstContactTick = -1;
        for (int i = 0; i < 120; i++)
        {
            contacts.Begin();
            var t = Stopwatch.StartNew();
            world.Tick(contacts);
            t.Stop();
            drop.Add(t.Elapsed.TotalMilliseconds);
            contacts.Close();
            if (firstContactTick < 0 && contacts.Events.Any(e => e.Phase == ContactPhase.Began && BodyWorld.IsContactId(e.Body)))
                firstContactTick = i;
            if (world.State(ball).Sleeping) break;
        }
        Console.WriteLine($"  city, a 0.5 kg ball dropped from 1.3 m at the spawn: first contact {firstContactTick} tick(s) after release, "
                        + $"that tick {drop[firstContactTick]:F2} ms; the drop's ticks {Stat(drop)}");
    }

    private static double Time(BodyWorld world)
    {
        var sw = Stopwatch.StartNew();
        world.Tick();
        sw.Stop();
        return sw.Elapsed.TotalMilliseconds;
    }

    private static string Stat(List<double> t)
    {
        var s = t.OrderBy(v => v).ToList();
        return $"mean {t.Average():F3} ms, p95 {s[(int)(s.Count * 0.95)]:F3} ms, worst {s[^1]:F3} ms";
    }

    private static string? Arg(string[] args, string name)
        => args.FirstOrDefault(a => a.StartsWith(name, StringComparison.Ordinal))?[name.Length..];
}
