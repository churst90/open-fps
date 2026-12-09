using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Sound.Core;

namespace OpenFPS.Sound;

/// <summary>
/// A loose thing sliding on the floor it landed on, as the client hears it (docs/PHYSICS_BOUNDARY.md 18.25): the floor
/// and the thing as a drop has them (<see cref="Drop"/>, its speed the slip the slide began at), and whether a roof is
/// over it, which says how the floor was finished.
/// </summary>
public readonly record struct LooseContact(Drop On, bool Sheltered);

/// <summary>
/// A loose thing's slide, solved in time (docs/CONTACT_IN_TIME.md stage 7): the server says a thrown or dropped thing
/// is sliding on the floor and how fast (ContactSlides), and the client runs ContactSolver for it, the hand that drags
/// it in the lab moved at the speed the server sends. The floor is the one a landing meets (Drops.TryFloor), built as
/// the lab builds its floors (FloorBuild), with one more: hard ground (asphalt, ice) as a slab on the ground, which a
/// landing leaves to the drop law but a slide cannot do without. Soft ground (grass, dirt, sand) has no build and
/// no slide.
/// </summary>
public static class LooseContacts
{
    public const string KeyPrefix = "contact:";

    /// <summary>Ground at least this stiff, GPa, and not porous, is paved: asphalt (3) and ice (9) are; packed gravel
    /// (0.35) and dirt (0.05) are not, and a thing on them ploughs rather than slides.</summary>
    public const float PavedModulusGPa = 1f;

    /// <summary>Paved ground as a slab on the ground, metres: the lab's slab (ContactSpike's broomed slab), the only
    /// figure the solver has been heard on. A road's own layers are not modelled.</summary>
    public const float PavedThicknessMetres = 0.12f;

    /// <summary>A slab on the ground is cut by its control joints into panels this many times its thickness on a side
    /// (ACI 302.1R and 360R give 24 to 36): the panel, not the box the map lays, is what rings.</summary>
    public const float JointSpacingPerThickness = 30f;

    /// <summary>A soft face (carpet) as the lab's carpet: a plate two metres square and 0.2 m thick (stage 1's).</summary>
    public const float PadSideMetres = 2f, PadThicknessMetres = 0.2f;

    /// <summary>A timber floor's joists, metres wide: the lab's 38 mm (a 2x10 dressed).</summary>
    public const float JoistWidthMetres = 0.038f;

    /// <summary>The share of a floor's ring its supports take each cycle where it is held at its edges over air: the
    /// lab's suspended slab and its timber deck.</summary>
    public const float HeldStructureLoss = 0.04f;

    /// <summary>A slide begins once the thing slips faster than this, m/s: three times Jolt's sleep speed (0.03), so a
    /// body settling into place is not a slide.</summary>
    public const float StartSlipSpeed = 0.1f;

    /// <summary>A slide has ended once the thing slips slower than this, m/s: Jolt's sleep speed.</summary>
    public const float StopSlipSpeed = 0.03f;

    /// <summary>The fastest slip the key carries, m/s (the drop key's speed bound).</summary>
    public const float MaxSlipSpeed = 20f;

    /// <summary>The headroom a slide's voice renders with, dB. Its level is its head's, the first fifth of a second, and
    /// a slide can grow past that as the face finds the floor's summits: over the game's things on its floors the
    /// highest peak in the first 0.7 s stood 44.3 dB over the head's level (a water bottle on asphalt, quiet for its
    /// first 0.1 s). The mixer gives back what passes the shared headroom.</summary>
    public const float PeakHeadroomDb = 48f;

    /// <summary>How many slides a client hears at once, the nearest: each costs from a twenty-fifth to half a second of
    /// a core per second of slide in Release (the measurement in LooseContactsTests), so two fit beside the rest.</summary>
    public const int VoicesAtOnce = 2;

    /// <summary>The loudest a slide is heard, dB at a metre: over the game's things on its floors the loudest head was
    /// 86.8 dB (the axe on an outdoor slab). What its reach is worked out from before its own level is measured.</summary>
    public const float LoudestLevelDb = 87f;

    /// <summary>How long the voice renders before it is placed, seconds: what its level is measured over, and the
    /// first sound it plays.</summary>
    public const float HeadSeconds = 0.2f;

    /// <summary>
    /// The floor a slide is on, from the layers under it, top first: a landing's (<see cref="Drops.TryFloor"/>), else
    /// paved ground (<see cref="PavedModulusGPa"/>) as a slab on the ground. False on soft ground or nothing found.
    /// </summary>
    public static bool TryFloor(IReadOnlyList<FloorLayer> layers, out StruckThing floor, out string face, out float faceMetres,
                                out string? under, out bool onGround)
    {
        if (Drops.TryFloor(layers, out floor, out face, out faceMetres, out under, out onGround)) return true;
        if (layers.Count == 0) return false;
        var top = layers[0];
        var m = AcousticRegistry.GetProperties(top.Material);
        if (!(top.Ground || m.Family == "ground") || m.Porous || m.YoungsModulusGPa < PavedModulusGPa) return false;
        float side = PavedThicknessMetres * JointSpacingPerThickness;
        floor = new StruckThing
        {
            Material = top.Material, Shape = StruckShape.Plate, Length = side, Width = side, Thickness = PavedThicknessMetres,
            Support = StruckSupport.Resting,
        };
        face = top.Material;
        faceMetres = PavedThicknessMetres;
        under = null;
        onGround = true;
        return true;
    }

    /// <summary>
    /// The floor's build, by a rule over what the geometry says and never over a map. A soft face is the lab's carpet. A
    /// deck on joists (a leaf build: StruckThings.Describe's plate over a cavity) is the lab's timber floor at the
    /// geometry's span, spacing, leaf and depth, the leaf under the cavity its ceiling. Anything else is a slab, on the
    /// ground or held at its edges over air, a slab on the ground in panels between its joints. The face's roughness is
    /// the finish; a stone face under a roof is trowelled smooth (ACI 302.1R: a steel trowel inside, a broom outside for
    /// grip), out in the rain it keeps its broomed Ra.
    /// </summary>
    public static FloorBuild BuildOf(in LooseContact c)
    {
        var d = c.On;
        var face = AcousticRegistry.GetProperties(d.FaceMaterial);
        if (face.Porous) return FloorBuild.Plate(face, PadSideMetres, PadSideMetres, PadThicknessMetres);
        var structure = AcousticRegistry.GetProperties(d.Floor.Material);
        float finish = c.Sheltered && face.Family == "stone" ? MathF.Min(face.RoughnessMm, FloorBuild.TrowelledRaMm) : face.RoughnessMm;
        var t = d.Floor;
        if (t.Support == StruckSupport.Built && t.Cavity > 0f)
            return FloorBuild.Joists(structure, span: t.Length, spacing: t.Width, JoistWidthMetres, joistDepth: t.Cavity,
                                     deckThickness: t.Thickness, ceilingKgM2: structure.DensityKgM3 * t.Thickness,
                                     HeldStructureLoss) with { FinishRaMm = finish };
        float span = MathF.Max(t.Length, t.Width), width = MathF.Min(t.Length, t.Width);
        if (d.OnGround)
        {
            float panel = t.Thickness * JointSpacingPerThickness;
            span = MathF.Min(span, panel);
            width = MathF.Min(width, panel);
        }
        return FloorBuild.Slab(structure, span, width, t.Thickness, d.OnGround ? FloorUnder.Ground : FloorUnder.Air,
                               d.OnGround ? 0f : HeldStructureLoss, finish);
    }

    /// <summary>
    /// The lanes a dragged thing touches the floor along (ContactSpike's drag): lengthwise on its widest face, a lane
    /// every cut-off of the floor's roughness across that face's width (at most eight), each struck near the face's
    /// leading edge, where the summit under it first bears. The face's length along the way is <paramref name="flat"/>.
    /// </summary>
    public static (float[] Across, Vector2[] Touch) DragLanes(Vector3 size, SurfaceProfile profile, out float flat)
    {
        var (longSide, middle, _) = Sides(size);
        float width = middle;
        flat = longSide;
        int lanes = Math.Clamp((int)Math.Ceiling(width / profile.CutoffMetres), 1, 8);
        var across = new float[lanes];
        var touch = new Vector2[lanes];
        for (int l = 0; l < lanes; l++)
        {
            float f = (l + 0.5f) / lanes;
            across[l] = (f - 0.5f) * width;
            touch[l] = new Vector2(0.2f, f);
        }
        return (across, touch);
    }

    /// <summary>A box's sides, longest, middle and shortest.</summary>
    public static (float Long, float Middle, float Short) Sides(Vector3 size)
    {
        float a = MathF.Abs(size.X), b = MathF.Abs(size.Y), c = MathF.Abs(size.Z);
        float longSide = MathF.Max(a, MathF.Max(b, c)), shortSide = MathF.Min(a, MathF.Min(b, c));
        return (longSide, a + b + c - longSide - shortSide, shortSide);
    }

    /// <summary>The slide as a key: whether it is sheltered, then the drop's key after its prefix (every number in it,
    /// its speed the slip the slide began at), so the client builds what slid.</summary>
    public static string Key(in LooseContact c)
        => KeyPrefix + (c.Sheltered ? "1|" : "0|") + Drops.Key(c.On)[Drops.KeyPrefix.Length..];

    public static bool TryParseKey(string? key, out LooseContact contact)
    {
        contact = default;
        if (key == null || !key.StartsWith(KeyPrefix, StringComparison.Ordinal) || key.Length < KeyPrefix.Length + 2) return false;
        char sheltered = key[KeyPrefix.Length];
        if ((sheltered != '0' && sheltered != '1') || key[KeyPrefix.Length + 1] != '|') return false;
        if (!Drops.TryParseKey(Drops.KeyPrefix + key[(KeyPrefix.Length + 2)..], out var drop)) return false;
        contact = new LooseContact(drop, sheltered == '1');
        return true;
    }

    /// <summary>A slide under way: its solver, the first <see cref="HeadSeconds"/> it rendered, in pascals at a metre at
    /// <see cref="ContactSolver.SampleRate"/>, and the level that head measured, dB at a metre.</summary>
    public sealed class Slide
    {
        public required ContactSolver Solver { get; init; }
        public required float[] Head { get; init; }
        public required float LevelDb { get; init; }
        /// <summary>The head's loudest sample over its level, dB.</summary>
        public required float CrestDb { get; init; }
        /// <summary>The slip it was dragged at, m/s.</summary>
        public required float StartSlip { get; init; }
    }

    /// <summary>
    /// Starts a slide: the thing let down on its floor (the solver's settling) and dragged at the slip the key began at
    /// for <see cref="HeadSeconds"/>, whose level is the voice's (<see cref="LevelOf"/>). Heavy: a quarter to more than a
    /// second of a core. Null for a key that does not parse.
    /// </summary>
    public static Slide? Begin(string key)
    {
        if (!TryParseKey(key, out var c)) return null;
        var d = c.On;
        var build = BuildOf(c);
        var item = AcousticRegistry.GetProperties(d.ItemMaterial);
        var shape = Drops.ShapeOf(d);
        var profile = new SurfaceProfile(build, item, d.Seed * 7919 + 17);
        var (across, touch) = DragLanes(shape.Size, profile, out float flat);
        var setup = new ContactSolver.Setup(item, d.ItemKg, shape, build, across, touch, 0f, flat, d.Seed, d.Gravity);
        var solver = new ContactSolver(setup, profile, 0.0, 0.0, 0.0);
        solver.Sliding(d.Speed);
        var head = new float[(int)(HeadSeconds * ContactSolver.SampleRate)];
        solver.Render(head);
        double sum = 0, peak = 0;
        foreach (float p in head)
        {
            sum += (double)p * p;
            peak = Math.Max(peak, Math.Abs(p));
        }
        double mean = Math.Max(1e-30, sum / head.Length);
        float level = (float)(10.0 * Math.Log10(mean / 4e-10));
        float crest = (float)(10.0 * Math.Log10(Math.Max(1e-30, peak * peak) / mean));
        Remember(key, level);
        return new Slide { Solver = solver, Head = head, LevelDb = level, CrestDb = crest, StartSlip = d.Speed };
    }

    // The levels slides measured, by key: a slide's key is new each time, so they are let go in a body past a bound.
    private static readonly ConcurrentDictionary<string, float> Measured = new(StringComparer.Ordinal);
    private const int MeasuredKept = 512;

    private static void Remember(string key, float level)
    {
        if (Measured.Count >= MeasuredKept) Measured.Clear();
        Measured[key] = level;
    }

    /// <summary>The level a slide's head measured, dB at a metre, or null before <see cref="Begin"/> has made it: a
    /// slide's level is the solver's own, and nothing cheaper says it (the friction law ContactNoise keeps reads 4 to
    /// 30 dB from the solver, CONTACT_IN_TIME.md section 7).</summary>
    public static float? LevelOf(string key) => Measured.TryGetValue(key, out float level) ? level : null;

    /// <summary>The extent a slide is heard from, metres: the thing's longest side.</summary>
    public static float ExtentOf(string key)
        => TryParseKey(key, out var c) ? MathF.Max(0.1f, Sides(Drops.ShapeOf(c.On).Size).Long) : 0.1f;
}
