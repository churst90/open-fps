using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using static OpenFPS.Sound.DoorPhysics;

namespace OpenFPS.Sound;

/// <summary>
/// One layer a dropped thing's landing goes down through, as the world's geometry has it: what it is made of, its
/// box (zero for the ground's own terrain), the way down in the box's frame, how thick the way down found it, and
/// its build (a deck's leaves on joists). Plain data, so the rule that reads a floor is tested without a map.
/// </summary>
public readonly record struct FloorLayer(string Material, Vector3 BoxSize, Vector3 LocalDown, float Thickness,
                                         float LeafMetres = 0f, float StudSpacingMetres = 0f, bool Ground = false,
                                         Geometry.ShapeSpec? Form = null);

/// <summary>
/// A thing let fall on a floor, as the client renders it: the floor's structure as a struck thing, the face the
/// thing meets and the hard layer under a soft one, whether the ground carries the floor, the thing itself and how
/// it came down.
/// </summary>
public readonly record struct Drop(StruckThing Floor, string FaceMaterial, float FaceMetres, string? UnderMaterial,
                                   bool OnGround, string ItemMaterial, ItemShape Item, float ItemKg, float Speed,
                                   float Gravity, int Seed);

/// <summary>
/// A thing landing on a built floor, its contact solved in time (docs/PHYSICS_BOUNDARY.md 18.22). The floor is what
/// the geometry says is under the landing: a timber deck on joists, a slab on the ground, a suspended slab, a table
/// top in its frame. The landing is StruckThings' strike: a Hunt and Crossley contact (DoorPhysics.ContactRestitution)
/// at four times the mixer's rate between the thing and the floor's own modes, so the force has the length and the
/// shape the two give it, capped where the harder dents the softer (Johnson's pi R depth H); the floor radiates by
/// its modes, its dense field and, below coincidence, the point-driven plate's near field rho0 F / (2 pi m''); the
/// thing radiates by its whole body stopped (acceleration noise, Richards, Westcott and Jeyapalan, J. Sound Vib. 62
/// (1979) 547, beside its image in the floor) and by its own modes, which the same contact drives because its face
/// gives too. Nothing chooses which is heard: on a light floor the floor's knock is loud and the short soft contact
/// keeps the thing's ring low; on a massive floor the floor barely moves, the contact is short and hard, and the
/// thing rings.
/// </summary>
public static class Drops
{
    public const string KeyPrefix = "drop:";

    /// <summary>Two layers met this close, metres, are one floor (a board laid on a slab); further apart, the upper
    /// stands on its own (a table over the floor).</summary>
    public const float TouchingMetres = 0.02f;

    /// <summary>How far under the landing the floor is looked for, metres: deeper than any built floor.</summary>
    public const float FloorDepthMetres = 1.5f;

    /// <summary>
    /// The floor a landing meets, from the layers under it, top first, or false where the drop law's own floor is
    /// right (the ground itself, a heap of soft things, nothing found). The face is the top layer. A soft top
    /// (carpet) is a pad over the first hard layer under it. The structure is the hard layer of the most mass per
    /// area, not the ground; the ground anywhere under it carries it. StruckThings.Describe reads the structure as
    /// it reads anything struck: a leaf build is a deck between its joists over a cavity, a thin box a plate held at
    /// its edges (a slab, a table top), a thick one a bar or a block.
    /// </summary>
    public static bool TryFloor(IReadOnlyList<FloorLayer> layers, out StruckThing floor, out string face, out float faceMetres,
                                out string? under, out bool onGround)
    {
        floor = default; face = ""; faceMetres = 0f; under = null; onGround = false;
        if (layers.Count == 0 || IsGround(layers[0])) return false;
        int hard = -1;
        for (int i = 0; i < layers.Count; i++)
            if (!AcousticRegistry.GetProperties(layers[i].Material).Porous) { hard = i; break; }
        if (hard < 0 || IsGround(layers[hard])) return false;
        int structure = -1;
        float most = 0f;
        for (int i = hard; i < layers.Count; i++)
        {
            if (IsGround(layers[i])) { onGround = structure >= 0; break; }
            var p = AcousticRegistry.GetProperties(layers[i].Material);
            if (p.Porous || layers[i].BoxSize == Vector3.Zero) continue;
            float perArea = p.DensityKgM3 * layers[i].Thickness;
            if (structure < 0 || perArea > most) { structure = i; most = perArea; }
        }
        if (structure < 0) return false;
        var s = layers[structure];
        floor = StruckThings.Describe(s.Material, s.BoxSize, s.LocalDown, s.LeafMetres, s.StudSpacingMetres,
                                      moves: false, isVehicle: false, out _, form: s.Form);
        face = layers[0].Material;
        // A thing lies on its face's own thickness; on the structure itself, on what Describe made of it (a deck's
        // leaf, not the whole floor's depth).
        faceMetres = structure == 0 ? floor.Thickness : MathF.Max(0.001f, layers[0].Thickness);
        under = hard > 0 ? layers[hard].Material : null;
        return true;
    }

    private static bool IsGround(in FloorLayer layer)
        => layer.Ground || AcousticRegistry.GetProperties(layer.Material).Family == "ground";

    /// <summary>The drop's strike: the floor struck once by the thing, where on it the seed says (a thing lands
    /// anywhere; four places are four renders).</summary>
    public static Strike StrikeOf(in Drop d)
    {
        var item = AcousticRegistry.GetProperties(d.ItemMaterial);
        var face = AcousticRegistry.GetProperties(d.FaceMaterial);
        var shape = ShapeOf(d);
        bool pad = face.Porous && d.UnderMaterial != null;
        // The pair bounces as the body world bounces it: the smaller of the two restitutions (ContactMaterial).
        float e = MathF.Min(ContactMaterial.Of(d.ItemMaterial).Restitution, ContactMaterial.Of(d.FaceMaterial).Restitution);
        var striker = new Striker("item", d.ItemKg, shape.ContactRadiusMetres, item.AcrossGrainGPa, item.Poisson, e,
                                  shape.Size.X * shape.Size.Y * shape.Size.Z,
                                  PadM: pad ? MathF.Max(0.001f, d.FaceMetres) : 0f, CoreModulusGPa: pad ? item.AcrossGrainGPa : 0f);
        int seed = d.Seed & 3;
        return new Strike(d.Floor, new[] { new Blow(striker, d.Speed, 0.35f + 0.1f * seed, 0.45f + 0.1f * (seed & 1)) }, seed);
    }

    /// <summary>The thing's shape: its own, else a cube of its mass at its material's density.</summary>
    public static ItemShape ShapeOf(in Drop d)
    {
        if (d.Item.IsDeclared) return d.Item;
        float rho = MathF.Max(1f, AcousticRegistry.GetProperties(d.ItemMaterial).DensityKgM3);
        return ItemShape.Cube(MathF.Cbrt(MathF.Max(1e-6f, d.ItemKg) / rho));
    }

    /// <summary>The drop, normalised to a peak of one; <paramref name="peakDb"/> is what that peak stands for, dB SPL
    /// at a metre, on StruckThings' anchor.</summary>
    public static float[] Render(in Drop d, int rate, out float peakDb)
    {
        var p = RenderPascals(d, rate, out float peak);
        peakDb = 20f * MathF.Log10(MathF.Max(peak, 1e-9f) / 2e-5f) + StruckThings.LevelAnchorDb;
        if (peak > 0f) for (int i = 0; i < p.Length; i++) p[i] /= peak;
        return p;
    }

    /// <summary>The drop as pressure at a metre, pascals, before the anchor: the floor's strike and the thing's own ring.</summary>
    public static float[] RenderPascals(in Drop d, int rate, out float peak, int heard = -1)
    {
        var itemMat = AcousticRegistry.GetProperties(d.ItemMaterial);
        var face = AcousticRegistry.GetProperties(d.FaceMaterial);
        var shape = ShapeOf(d);
        var strike = StrikeOf(d);
        float gravity = d.Gravity > 0f ? d.Gravity : Earth.StandardGravity;
        double dtF = 1.0 / (rate * StruckThings.Oversample);

        // The thing's modes, touched a little in from a corner of its face (a thing lands on its edges).
        var rng = new Random(d.Seed * 31 + 7);
        var at = new[] { new Vector2(0.04f + 0.12f * (float)rng.NextDouble(), 0.04f + 0.12f * (float)rng.NextDouble()) };
        var modes = ItemModes.Body(itemMat, shape, d.ItemKg, at, d.Seed);
        var hz = new double[modes.Count];
        var loss = new double[modes.Count];
        var mass = new double[modes.Count];
        var quad = new double[modes.Count];
        var shapeAt = new double[modes.Count];
        for (int k = 0; k < modes.Count; k++)
        {
            var m = modes[k];
            hz[k] = m.Hz; loss[k] = m.Loss; mass[k] = m.ModalMass; shapeAt[k] = m.Shape[0];
            // Radiated from its speed, as ModalBody hears a body: rho c v sqrt(sigma S / 4 pi), here as the quadrature.
            quad[k] = -Rho0 * C0 * Math.Sqrt(m.RadiatingArea / (4 * Math.PI)) / (2 * Math.PI * m.Hz);
        }
        // A hollow thing's wall gives above its listed modes as an infinite plate does, 1 / (8 sqrt(B m'')) (Cremer
        // and Heckl, 5.4), and the modes beyond the list leave a stiffness: their compliance summed at the plate's flat
        // modal density, sum 1 / (M w_n^2) from the last listed note up, is 1 / (pi^2 f_top Z) (Ewins, Modal Testing,
        // 4.3, residual terms). Without it a stiff contact met a thin carton as if it were solid.
        float wall = ItemModes.WallOf(itemMat, shape, d.ItemKg);
        double wallZ = 0, wallK = 0, bulk = 0;
        if (wall > 0f)
        {
            double e = Math.Max(1e5, itemMat.YoungsModulusGPa * 1e9);
            double bending = e * wall * wall * wall / (12 * (1 - itemMat.Poisson * itemMat.Poisson));
            wallZ = 8 * Math.Sqrt(bending * Math.Max(1f, itemMat.DensityKgM3) * wall);
            double top = modes.Count > 0 ? modes.Max(m => (double)m.Hz) : PanelAcoustics.MinimumRingHz;
            wallK = Math.PI * Math.PI * top * wallZ;
            bulk = modes.Count > 0 ? modes.Min(m => (double)m.Hz) : 0;
        }
        var drop = new DropCoupling
        {
            WallDamping = wallZ,
            WallStiffness = wallK,
            ItemHardnessPa = itemMat.HardnessMPa * 1e6,
            BulkHz = bulk,
            Face = face,
            Under = d.UnderMaterial != null ? AcousticRegistry.GetProperties(d.UnderMaterial) : null,
            Gravity = gravity,
            ExtraLoss = d.OnGround ? GroundLossOf(d.Floor) : null,
            Item = modes.Count > 0 ? new Modes(hz, loss, mass, new double[modes.Count], dtF, quad) : null,
            ItemShape = shapeAt,
        };
        var floorPa = StruckThings.RenderPascals(strike, rate, out _, heard, drop);

        // The thing rings on at the mixer's rate; lying on the floor, the floor takes its ring at the points it rests
        // on (ItemModes.RestingLoss), in the air it rings free.
        var outp = new List<float>(floorPa);
        if ((heard & 64) != 0 && drop.Item != null && drop.ItemQ != null)
        {
            int os = StruckThings.Oversample;
            var head = Decimate(drop.ItemPressure, rate * os, 1.0, out _, os);
            int headLength = Math.Min(head.Length, drop.SwitchStep / os);
            var keep = new List<int>();
            for (int k = 0; k < modes.Count; k++) if (hz[k] < 0.45 * rate) keep.Add(k);
            float weight = d.ItemKg * gravity;
            var lying = new double[keep.Count];
            for (int i = 0; i < keep.Count; i++)
            {
                var m = modes[keep[i]];
                lying[i] = loss[keep[i]] + (drop.Lying
                    ? ItemModes.RestingLoss(itemMat, face, d.FaceMetres, weight, shape.ContactRadiusMetres, m.ModalMass, m.Shape[0], m.Hz)
                    : 0);
            }
            var coarse = new Modes(keep.Select(k => hz[k]).ToList(), lying, keep.Select(k => mass[k]).ToList(),
                                   new double[keep.Count], 1.0 / rate, keep.Select(k => quad[k]).ToList());
            for (int i = 0; i < keep.Count; i++) { coarse.Q[i] = drop.ItemQ[keep[i]]; coarse.V[i] = drop.ItemV![keep[i]]; }
            var ring = new List<float>(head.Take(headLength));
            float runPeak = 0f;
            foreach (float v in ring) runPeak = MathF.Max(runPeak, MathF.Abs(v));
            int maxOut = (int)(StruckThings.MaxSeconds * rate), block = rate / 20;
            while (ring.Count < maxOut)
            {
                float blockPeak = 0f;
                for (int i = 0; i < block; i++)
                {
                    float v = (float)coarse.Step();
                    ring.Add(v);
                    blockPeak = MathF.Max(blockPeak, MathF.Abs(v));
                }
                runPeak = MathF.Max(runPeak, blockPeak);
                if (blockPeak <= runPeak * MathF.Pow(10f, -StruckThings.TailDb / 20f)) break;
            }
            for (int i = 0; i < ring.Count; i++)
            {
                if (i < outp.Count) outp[i] += ring[i];
                else outp.Add(ring[i]);
            }
        }

        // Cut where everything has fallen TailDb under the peak, with a few milliseconds' fade.
        float allPeak = 0f;
        foreach (float v in outp) allPeak = MathF.Max(allPeak, MathF.Abs(v));
        float floorLevel = allPeak * MathF.Pow(10f, -StruckThings.TailDb / 20f);
        int keepTo = outp.Count;
        while (keepTo > 1 && MathF.Abs(outp[keepTo - 1]) <= floorLevel) keepTo--;
        keepTo = Math.Min(outp.Count, keepTo + rate / 100);
        if (keepTo < outp.Count) outp.RemoveRange(keepTo, outp.Count - keepTo);
        int fade = Math.Min(outp.Count, rate / 100);
        for (int i = 0; i < fade; i++) outp[outp.Count - 1 - i] *= (float)i / fade;
        var result = outp.ToArray();
        peak = 0f;
        foreach (float v in result) peak = MathF.Max(peak, MathF.Abs(v));
        return result;
    }

    /// <summary>What the soil under a slab takes of its bending wave (FloorBuild's ground: rho c of the soil over
    /// the slab's impedance, Amick and Monteiro).</summary>
    private static Func<double, double> GroundLossOf(StruckThing floor)
    {
        float perArea = AcousticRegistry.GetProperties(floor.Material).DensityKgM3 * MathF.Max(0.0002f, floor.Thickness);
        return f => Core.FloorBuild.GroundLoss(perArea, (float)f);
    }

    // ── The key ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The drop as a key, every number in it, so the client renders what landed and two like drops share a buffer:
    /// the floor as a strike's key has it (material, shape, sizes in tenths of a millimetre, support, what is loose),
    /// then the face, its thickness, the layer under it, the ground, the thing (material, shape, sizes, wall), its
    /// mass in grams, the speed in cm/s, the gravity in mm/s2 and the seed (0..3).
    /// </summary>
    public static string Key(in Drop d)
    {
        var ci = CultureInfo.InvariantCulture;
        string Tenth(float metres) => ((int)MathF.Round(metres * 10000f)).ToString(ci);
        var t = d.Floor;
        var parts = new List<string>
        {
            t.Material ?? "Generic", ((int)t.Shape).ToString(ci), Tenth(t.Length), Tenth(t.Width), Tenth(t.Thickness), Tenth(t.Wall),
            ((int)t.Support).ToString(ci), Tenth(t.Cavity), ((int)MathF.Round(t.PlayMm * 100f)).ToString(ci),
            ((int)MathF.Round(t.LooseKg * 1000f)).ToString(ci), t.LooseMaterial ?? "", ((int)MathF.Round(t.FittedLoss * 10000f)).ToString(ci),
            d.FaceMaterial ?? "Generic", Tenth(d.FaceMetres), d.UnderMaterial ?? "", d.OnGround ? "1" : "0",
            d.ItemMaterial ?? "Generic", ((int)d.Item.Kind).ToString(ci), Tenth(d.Item.Size.X), Tenth(d.Item.Size.Y), Tenth(d.Item.Size.Z),
            Tenth(d.Item.WallMetres), ((int)MathF.Round(d.ItemKg * 1000f)).ToString(ci), ((int)MathF.Round(d.Speed * 100f)).ToString(ci),
            ((int)MathF.Round(d.Gravity * 1000f)).ToString(ci), (d.Seed & 3).ToString(ci),
        };
        return KeyPrefix + string.Join("|", parts);
    }

    public static bool TryParseKey(string? key, out Drop drop)
    {
        drop = default;
        if (key == null || !key.StartsWith(KeyPrefix, StringComparison.Ordinal)) return false;
        var f = key[KeyPrefix.Length..].Split('|');
        if (f.Length != 26) return false;
        var ci = CultureInfo.InvariantCulture;
        bool I(string s, out int v) => int.TryParse(s, NumberStyles.Integer, ci, out v);
        if (!I(f[1], out int shape) || !I(f[2], out int l) || !I(f[3], out int w) || !I(f[4], out int h) || !I(f[5], out int wall)
            || !I(f[6], out int support) || !I(f[7], out int cavity) || !I(f[8], out int play) || !I(f[9], out int looseG)
            || !I(f[11], out int fitted) || !I(f[13], out int faceT) || !I(f[17], out int kind) || !I(f[18], out int sx)
            || !I(f[19], out int sy) || !I(f[20], out int sz) || !I(f[21], out int itemWall) || !I(f[22], out int grams)
            || !I(f[23], out int speed) || !I(f[24], out int gravity) || !I(f[25], out int seed)) return false;
        if (shape < 0 || shape > (int)StruckShape.ShellBox || support < 0 || support > (int)StruckSupport.Built) return false;
        if (kind < 0 || kind > (int)ItemShapeKind.Box) return false;
        // Within what can be built and thrown (sizes to 50 m, a gram to a tonne, 20 m/s): the key is the server's
        // word, never a way to ask a client for a render that will not finish.
        static bool Size(int v) => v > 0 && v <= 500000;
        if (!Size(l) || !Size(w) || !Size(h) || !Size(faceT) || sx < 0 || sy < 0 || sz < 0 || sx > 500000 || sy > 500000 || sz > 500000)
            return false;
        if (grams < 1 || grams > 1_000_000 || speed <= 0 || speed > 2000 || gravity <= 0 || gravity > 100_000) return false;
        drop = new Drop(new StruckThing
        {
            Material = f[0], Shape = (StruckShape)shape, Length = l / 10000f, Width = w / 10000f, Thickness = h / 10000f,
            Wall = wall / 10000f, Support = (StruckSupport)support, Cavity = cavity / 10000f, PlayMm = play / 100f,
            LooseKg = looseG / 1000f, LooseMaterial = f[10], FittedLoss = fitted / 10000f,
        }, f[12], faceT / 10000f, f[14].Length > 0 ? f[14] : null, f[15] == "1", f[16],
            new ItemShape((ItemShapeKind)kind, new Vector3(sx, sy, sz) / 10000f, itemWall / 10000f),
            grams / 1000f, speed / 100f, gravity / 1000f, seed & 3);
        return true;
    }

    /// <summary>Renders a key at <paramref name="rate"/>: silence for a key that does not parse.</summary>
    public static float[] RenderKey(string key, int rate, out float peakDb)
    {
        peakDb = 0f;
        return TryParseKey(key, out var d) ? Render(d, rate, out peakDb) : new float[16];
    }
}
