using System.Globalization;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;

namespace OpenFPS.Sound.Core;

/// <summary>
/// A pushed thing's rolling kept as stored takes (docs/CONTACT_IN_TIME.md sections 20 and 21; the shopping cart, hand truck,
/// wheelie bin, flat-bed trolley, pram, luggage trolley and hospital bed): <see cref="CarrierSolver"/>
/// takes a core as long as the thing rolls (measured in Release: 11 s for ten seconds on a car park, 19 s on tile at a
/// run), and the game's frame has no core to spare, so every key the game can ask for is rendered once, kept on disk (CartRenderCache) and played back, placed, blocked and reverberated live as
/// a door's is. A key is the build, the floor, the load, the pace and the take; takes of one family differ only in
/// their seed, so a loop made of them in turn does not repeat itself for as long as the takes add up to.
///
/// The stored sound is the solver's own output in pascals, scaled so that its loudest second sits
/// <see cref="HeadroomDb"/> under full scale, as the contact lab's files are: the level full scale
/// stands for is kept with it, and the game places the sound by the loudest second's level at a metre.
/// </summary>
public static class CartTakes
{
    /// <summary>What a cart's key starts with.</summary>
    public const string KeyPrefix = "cart:";

    /// <summary>What a pushed thing's emitter is called before its build ("pushed:cart"): the server's
    /// PushedComponent.SoundPrefix, which the client reads without referencing the server (a test holds them equal).</summary>
    public const string PushedPrefix = "pushed:";

    /// <summary>Takes of each family. Three seeds make a loop of about 25 seconds: a push is seldom longer between
    /// stops, and a longer one hears the first take again only after the other two.</summary>
    public const int Takes = 3;

    public const int Rate = TransientSynth.SampleRate;

    /// <summary>How far under full scale a take's loudest second sits, dB: the shared headroom
    /// (<see cref="VehicleProfile.PeakHeadroomDb"/>, which CartTakesTests holds this equal to). Its own number, so
    /// a change to the vehicles' file does not render the carts again nor shift what is already kept.</summary>
    public const float HeadroomDb = 16f;

    /// <summary>Time given to the solver before a take starts, s: the castors settle and the swivels turn to trail,
    /// which they do in half a second (CartSpike's first second is the push getting under way).</summary>
    public const float WarmUpSeconds = 1f;

    /// <summary>How long a take is kept, s, after its warm-up. Long enough that a crossfade of a second and a half is
    /// a seventh of it, so most of what is heard is the solver's own, and short enough that the shipped takes stay
    /// about a megabyte each (18 of them are in every Windows zip).</summary>
    public const float TakeSeconds = 10f;

    /// <summary>How long one take's end crosses into the next one's start, s, equal power. The solver's noise is
    /// uncorrelated between seeds, so equal power keeps its level through the seam; a swivel knock caught in a seam is
    /// heard as two quieter ones, which is what two carts' knocks would be.</summary>
    public const float FadeSeconds = 1.5f;

    /// <summary>The speeds the paces are rendered at, m/s: a walk with a trolley (CartSpike's walk) and a run.</summary>
    public const float WalkSpeed = 1.2f, RunSpeed = 3.0f;

    /// <summary>The paces, slowest first.</summary>
    public static readonly string[] Paces = { "walk", "run" };

    /// <summary>The floors the game can put under a cart (<see cref="FloorFor"/>), by key: the shop's trowelled slab is
    /// the lab's too, but no material the registry names asks for it, so it is not rendered for the game.</summary>
    public static readonly string[] GameFloors = { "carpark", "tile", "flags" };

    /// <summary>The loads the game can put in a cart: none, and the tin and bottle any real load is heard as
    /// (<see cref="RidersOf"/>). A load is part of the key, so the loaded takes are files of their own and the empty
    /// ones render as they did (Cody, 2026-12-07: "rendered cart, yes").</summary>
    public static readonly string[] GameLoads = { "empty", "loaded" };

    /// <summary>The loads a build is rendered with: a load rides in a wire basket, so a thing without one is only ever
    /// empty, and its loaded takes would be renders nobody can hear.</summary>
    public static IReadOnlyList<string> LoadsOf(string build)
        => PushedBuild.Named(build) is { HasBasket: true } ? GameLoads : Empty;

    private static readonly string[] Empty = { "empty" };

    /// <summary>The pushed things the game renders takes for: every one <see cref="PushedBuild.All"/> has, in its order
    /// (docs/CONTACT_IN_TIME.md section 21: the six others were approved by ear on 2026-12-05). One fingerprint covers
    /// them all: <c>PushedBuild.cs</c> is one of the sources it is made of.</summary>
    public static readonly string[] GameBuilds = PushedBuild.All.Select(p => p.Key).ToArray();

    /// <summary>The speed of a pace, m/s.</summary>
    public static float SpeedOf(string pace) => pace == "run" ? RunSpeed : WalkSpeed;

    /// <summary>The key of one take.</summary>
    public static string Key(string build, string floor, string load, string pace, int take)
        => string.Create(CultureInfo.InvariantCulture, $"{KeyPrefix}{build}|{floor}|{load}|{pace}|{take}");

    /// <summary>The key of a family: a take's without the take.</summary>
    public static string FamilyKey(string build, string floor, string load, string pace)
        => $"{KeyPrefix}{build}|{floor}|{load}|{pace}";

    /// <summary>Every key the game can ask for: each build placed in maps on each floor a material can mean, each
    /// load it can carry, each pace, each take.</summary>
    public static List<string> GameKeys()
    {
        var keys = new List<string>();
        foreach (string build in GameBuilds)
            foreach (string floor in GameFloors)
                foreach (string load in LoadsOf(build))
                    foreach (string pace in Paces)
                        for (int take = 0; take < Takes; take++)
                            keys.Add(Key(build, floor, load, pace, take));
        return keys;
    }

    /// <summary>Takes a key apart; false for a key that is not a cart's.</summary>
    public static bool TryParse(string? key, out string build, out string floor, out string load, out string pace, out int take)
    {
        build = floor = load = pace = ""; take = 0;
        if (key == null || !key.StartsWith(KeyPrefix, StringComparison.Ordinal)) return false;
        var parts = key[KeyPrefix.Length..].Split('|');
        if (parts.Length != 5 || !int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out take)) return false;
        (build, floor, load, pace) = (parts[0], parts[1], parts[2], parts[3]);
        return true;
    }

    /// <summary>
    /// The floor build a floor material stands for, by a rule over the registry and never over a map: a glazed tile is
    /// the porcelain on a slab (any stone as smooth), the paving flags where the stone is jointed or rough (brick, sandstone);
    /// anything else hard (concrete, asphalt, what the ray finds under a car park or a pavement, a surface the
    /// registry does not know) is the sawn concrete of a car park, the commonest floor a cart stands on and the one
    /// with no more to it than a slab and its saw cuts. Soft ground (grass, dirt, carpet) is not a cart's floor: the
    /// castors sink into it and the solver has no build for it, so it is also the car park's, and the game plays a
    /// cart pushed over grass as the nearest hard floor (heard as louder than it is: said in section 20).
    /// </summary>
    public static string FloorFor(string? material)
    {
        if (string.IsNullOrEmpty(material)) return "carpark";
        var m = AcousticRegistry.GetProperties(material);
        if (m.Family != "stone") return "carpark";
        if (m.Scattering <= GlazedScattering) return "tile";
        return m.Scattering >= JointedScattering ? "flags" : "carpark";
    }

    /// <summary>Stone that scatters no more than this is glazed or polished (tile 0.06, marble 0.05): the tile take.
    /// Read from the material table, never from a name (MaterialNameTests).</summary>
    public const float GlazedScattering = 0.06f;

    /// <summary>Stone that scatters at least this is jointed or rough (brick 0.45, sandstone 0.5): the flags take. Between
    /// the two sits sawn concrete (0.1), the car park.</summary>
    public const float JointedScattering = 0.3f;

    /// <summary>The floor build of a key's floor: a 120 mm slab on the ground under each, the deck's material and
    /// finish the floor's own (the lab's, CartSpike, which the floors came from), and last the slab Edwards et al.
    /// rolled their trolley over (section 10).</summary>
    public static FloorBuild FloorBuildOf(string floor)
    {
        var concrete = AcousticRegistry.GetProperties("Concrete");
        var tile = AcousticRegistry.GetProperties("Tile");
        return floor switch
        {
            "shop" => FloorBuild.Slab(concrete, span: 8f, width: 8f, thickness: 0.12f, FloorUnder.Ground, structureLoss: 0f,
                                      finishRaMm: FloorBuild.TrowelledRaMm),
            "carpark" => FloorBuild.Slab(concrete, span: 8f, width: 8f, thickness: 0.12f, FloorUnder.Ground, structureLoss: 0f)
                         with { Joints = new FloorJoints(3.6f, 0.003f, 0.03f, 0f) },
            "tile" => FloorBuild.Slab(tile, span: 8f, width: 8f, thickness: 0.12f, FloorUnder.Ground, structureLoss: 0f)
                      with { Joints = new FloorJoints(0.6f, 0.003f, 0.001f, 0.0008f) },
            "flags" => FloorBuild.Slab(concrete, span: 8f, width: 8f, thickness: 0.05f, FloorUnder.Ground, structureLoss: 0f)
                       with { Joints = new FloorJoints(0.6f, 0.005f, 0.002f, 0.002f) },
            "edwards" => FloorBuild.Slab(concrete, span: 3f, width: 3f, thickness: 0.1f, FloorUnder.Air, structureLoss: 0f,
                                         finishRaMm: FloorBuild.TrowelledRaMm),
            _ => throw new ArgumentException($"no floor build '{floor}'", nameof(floor)),
        };
    }

    /// <summary>The riders of a load: none for "empty"; the contact lab's tin and bottle for "loaded".</summary>
    public static CarrierSolver.Rider[] RidersOf(string load) => load switch
    {
        "empty" => Array.Empty<CarrierSolver.Rider>(),
        "loaded" => new[]
        {
            new CarrierSolver.Rider("tin", "Metal", 0.45f,
                new ItemShape(ItemShapeKind.Shell, new Vector3(0.11f, 0.074f, 0.074f), 0.0002f), 0.15f, 0.1f, FillKg: 0.40f),
            new CarrierSolver.Rider("wine bottle", "Glass", 1.25f,
                new ItemShape(ItemShapeKind.Shell, new Vector3(0.30f, 0.076f, 0.076f), 0.004f), -0.2f, -0.12f, FillKg: 0.75f),
        },
        _ => throw new ArgumentException($"no load '{load}'", nameof(load)),
    };

    /// <summary>The seed of a take of the shopping cart: <see cref="SeedOf(string, string, string, string, int)"/> for the
    /// "cart" build, whose takes were made before the other builds had any.</summary>
    public static int SeedOf(string floor, string load, string pace, int take) => SeedOf("cart", floor, load, pace, take);

    /// <summary>The seed of a take: a hash of its family and its number, the same in every run and on every machine
    /// (a string's own hash is not), so a take is rendered again as it was. The cart's seeds are what they were before
    /// there were other builds (its name is left out of the hash), so its approved takes render again as they were; every
    /// other build's name is in its hash, so two things on one floor do not share their noise.</summary>
    public static int SeedOf(string build, string floor, string load, string pace, int take)
    {
        uint h = 2166136261;
        string family = build == "cart" ? floor + "|" + load + "|" + pace : build + "|" + floor + "|" + load + "|" + pace;
        foreach (char c in family) { h ^= c; h *= 16777619; }
        h ^= (uint)take * 0x9E3779B1u;
        h *= 16777619;
        return (int)(h & 0x7fffffff);
    }

    /// <summary>One take as the cache keeps it: samples scaled so the loudest second sits under full scale by the
    /// shared headroom, and the level in dB SPL at a metre that full scale stands for.</summary>
    public readonly record struct Take(float[] Pcm, float FullScaleDb)
    {
        /// <summary>The loudest second's level at a metre, dB SPL: what the game places the voice by.</summary>
        public float DeclaredDb => FullScaleDb - HeadroomDb;
    }

    /// <summary>Renders one take of <paramref name="key"/>: the solver pushed at the pace's speed from a standing start,
    /// its warm-up dropped. About a core's ten to twenty seconds, single threaded; never in the game's frame.</summary>
    public static Take Render(string key)
    {
        if (!TryParse(key, out string build, out string floor, out string load, out string pace, out int take))
            throw new ArgumentException($"'{key}' is not a cart key", nameof(key));
        var pushed = PushedBuild.Named(build) ?? throw new ArgumentException($"no pushed thing '{build}'", nameof(key));
        var setup = new CarrierSolver.Setup(pushed, FloorBuildOf(floor), RidersOf(load), SeedOf(build, floor, load, pace, take));
        var solver = new CarrierSolver(setup, 0.0, 0.0, 0.0);
        float speed = SpeedOf(pace);
        int warm = (int)(WarmUpSeconds * Rate);
        var pascals = new float[warm + (int)(TakeSeconds * Rate)];
        int tick = Rate / 30;
        for (int at = 0; at < pascals.Length; at += tick)
        {
            solver.Push(speed);
            solver.Render(pascals.AsSpan(at, Math.Min(tick, pascals.Length - at)));
        }
        var kept = pascals[warm..];
        float declared = LoudestSecondDb(kept);
        if (!float.IsFinite(declared)) throw new InvalidOperationException($"the solver ran away rendering '{key}'");
        if (declared <= 0f) return new Take(kept, 0f);
        float fullScalePa = 20e-6f * MathF.Pow(10f, (declared + HeadroomDb) / 20f);
        for (int i = 0; i < kept.Length; i++) kept[i] /= fullScalePa;
        return new Take(kept, declared + HeadroomDb);
    }

    /// <summary>The loudest second's RMS as a level at a metre, dB SPL; zero for silence. A hundred milliseconds
    /// between looks, as the lab's files are placed.</summary>
    public static float LoudestSecondDb(float[] pascals)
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

    /// <summary>
    /// One loop of a family's takes: each take's body, then its end crossed into the next one's start over
    /// <see cref="FadeSeconds"/> at equal power, the last into the first, so the buffer played round and round has no
    /// seam. The takes are put on one scale first (the loudest's full scale), so each keeps the level the solver gave it,
    /// and the loop's level is that scale's. The returned <c>FullScaleDb</c> is that scale, the <c>Pcm</c> never over
    /// full scale: a loop whose crossfades or loudest take would pass it is brought down, and its level with it.
    /// </summary>
    public static Take Loop(IReadOnlyList<Take> takes)
    {
        if (takes.Count == 0) throw new ArgumentException("a loop needs a take", nameof(takes));
        float scaleDb = takes.Max(t => t.FullScaleDb);
        int fade = (int)(FadeSeconds * Rate);
        var parts = new float[takes.Count][];
        for (int i = 0; i < takes.Count; i++)
        {
            float gain = MathF.Pow(10f, (takes[i].FullScaleDb - scaleDb) / 20f);
            parts[i] = takes[i].Pcm.Select(v => v * gain).ToArray();
        }
        int count = takes.Count;
        if (count == 1)
        {
            // One take crossed into its own start: its tail over its head.
            var only = parts[0];
            int length = only.Length - fade;
            var one = new float[length];
            for (int i = 0; i < length; i++) one[i] = only[i + fade];
            Cross(only.AsSpan(only.Length - fade), only.AsSpan(0, fade), one.AsSpan(length - fade));
            return Brought(one, scaleDb);
        }
        int total = 0;
        foreach (var p in parts) total += p.Length - fade;
        var loop = new float[total];
        int at = 0;
        for (int i = 0; i < count; i++)
        {
            var me = parts[i];
            var next = parts[(i + 1) % count];
            // Its body, from after its own head (which the previous take's tail has already been crossed into) to
            // before its tail, then the tail crossed into the next one's head.
            int body = me.Length - 2 * fade;
            Array.Copy(me, fade, loop, at, body);
            at += body;
            Cross(me.AsSpan(me.Length - fade), next.AsSpan(0, fade), loop.AsSpan(at, fade));
            at += fade;
        }
        return Brought(loop, scaleDb);
    }

    private static void Cross(ReadOnlySpan<float> fading, ReadOnlySpan<float> rising, Span<float> into)
    {
        int n = into.Length;
        for (int i = 0; i < n; i++)
        {
            float t = (i + 0.5f) / n * (MathF.PI / 2f);
            into[i] = fading[i] * MathF.Cos(t) + rising[i] * MathF.Sin(t);
        }
    }

    private static Take Brought(float[] loop, float scaleDb)
    {
        float peak = 0f;
        foreach (float v in loop) peak = MathF.Max(peak, MathF.Abs(v));
        if (peak <= 1f) return new Take(loop, scaleDb);
        for (int i = 0; i < loop.Length; i++) loop[i] /= peak;
        return new Take(loop, scaleDb + 20f * MathF.Log10(peak));
    }
}
