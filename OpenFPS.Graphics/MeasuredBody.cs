using System.Numerics;
using System.Text.Json;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// The bodies drawn from measured outlines (docs/GRAPHICS.md 7.4, step 8): a vehicle whose preset has one in
/// MeasuredBodies.json is drawn as that shape instead of its box shell, fitted to the vehicle's own length, width
/// and axles, and painted in its livery. The sound keeps the box shell; only the picture changes.
///
/// <para>A body is a loft: at each station along it, one ring of points from its outline's curves (the crown, the
/// belt, the sill and their half-widths), mirrored about the centre line, and each pair of rings joined by quads.
/// The wheel arches are cut out of the outer band of every ring the arch passes, around the physics' own hubs.
/// Lamps, grilles and bumpers are boxes on its ends.</para>
/// </summary>
public static class MeasuredBody
{
    /// <summary>The surface slots of a measured body. The first five are <see cref="BodyFace"/>'s, by number.</summary>
    public enum Slot : byte { Panel, Door, Glass, Roof, Floor, Bumper, Grille, HeadLamp, TailLamp, Stripe, Interior, Indicator }

    /// <summary>Where the vehicle puts the body: its length and width, and its axles in its own frame (x right, y up
    /// from the road, z forward), each with the hub's height, the track and the tyre's width.</summary>
    public readonly record struct Fit(float Length, float Width, Axle Front, Axle Rear);

    /// <summary>One axle: where it is along the body, its hub's height, its track and its tyres' width, m.</summary>
    public readonly record struct Axle(float Z, float HubY, float Track, float TyreWidth);

    /// <summary>A built body: its mesh, each slot's material by number, the coats it is painted in, and where its
    /// lamps, light bar and doors are (<see cref="CarLights"/>).</summary>
    public sealed record Built(MeshAsset Mesh, IReadOnlyList<string> Materials, IReadOnlyList<Coat> Coats,
                               CarFittings.Fit Fittings);

    /// <summary>The space kept between a tyre's inner wall and the wheel well's, m.</summary>
    public const float WellClearance = 0.03f;

    /// <summary>How far in from the widest the body's lower edge tucks under it, m.</summary>
    public const float Tuck = 0.06f;

    /// <summary>The stripes' inner and outer edges from the centre line, m: two of about 25 cm with 10 cm between, as
    /// twin racing stripes are laid.</summary>
    public const float StripeIn = 0.05f, StripeOut = 0.30f;

    /// <summary>The longest step between stations, m: enough that an arch's curve reads as a curve.</summary>
    public const float Step = 0.04f;

    /// <summary>Whether <paramref name="preset"/> has a measured body.</summary>
    public static bool Has(string preset) => Data.Vehicles.ContainsKey(preset);

    /// <summary>
    /// The measured body of <paramref name="preset"/> at <paramref name="fit"/>, with <paramref name="panel"/> the
    /// material of its panels; null if it has none.
    /// </summary>
    public static Built? For(string preset, Fit fit, string panel)
    {
        if (!Data.Vehicles.TryGetValue(preset, out var v) || !Data.Bodies.TryGetValue(v.Body, out var body)) return null;
        var materials = new string[Enum.GetValues<Slot>().Length];
        Array.Fill(materials, panel);
        materials[(int)Slot.Glass] = "Glass";
        materials[(int)Slot.Bumper] = "Metal";
        materials[(int)Slot.Grille] = materials[(int)Slot.HeadLamp] = materials[(int)Slot.TailLamp] = "Plastic";
        materials[(int)Slot.Indicator] = "Plastic";
        var coats = new List<Coat>();
        foreach (var (slot, paint) in v.Coats)
            coats.Add(new Coat(Data.Paints[paint], 1u << (int)slot));
        return new Built(Build(body, fit), materials, coats, FittingsOf(body, fit));
    }

    /// <summary>
    /// The lamps, light bar and doors of <paramref name="o"/> at <paramref name="fit"/>: each lamp the face of its
    /// lamp box, with a reversing lamp just inside each tail lamp, and each indicator the face of its own box; the bar across the middle of the roof; a door on
    /// each side for each of the outline's, hinged at its front edge.
    /// </summary>
    internal static CarFittings.Fit FittingsOf(Outline o, Fit fit)
    {
        float half = fit.Length * 0.5f, across = fit.Width / o.Width;
        var lamps = new List<CarFittings.Lamp>();
        foreach (var f in o.Fittings)
        {
            if (f.Slot is not (Slot.HeadLamp or Slot.TailLamp or Slot.Indicator)) continue;
            bool front = f.End == "front";
            // The face as CarFittings puts one: a centimetre into the box's outer face and the rest proud of it.
            float reach = f.Proud + CarFittings.FaceDepth / 2f - 0.01f;
            float z = front ? half + reach : -half - reach;
            var (outer, top) = Within(o, fit, f);
            float x = (f.X.X * across + outer) * 0.5f, y = (f.Y.X + top) * 0.5f;
            float width = outer - f.X.X * across, height = top - f.Y.X;
            foreach (float at in f.Pair ? new[] { -x, x } : new[] { x })
            {
                float side = at < 0f ? -1f : 1f;
                if (f.Slot is Slot.HeadLamp or Slot.Indicator)
                {
                    var kind = f.Slot == Slot.HeadLamp ? CarFittings.LampKind.Head : CarFittings.LampKind.Indicator;
                    lamps.Add(new CarFittings.Lamp(kind, side, new Vector3(at, y, z), width, height, f.Hidden));
                    continue;
                }
                lamps.Add(new CarFittings.Lamp(CarFittings.LampKind.Tail, side, new Vector3(at, y, z), width, height, f.Hidden));
                float inner = MathF.Max(MathF.Abs(at) - width / 2f - 0.02f - CarFittings.ReverseWidth / 2f,
                                        CarFittings.ReverseWidth / 2f + 0.005f);
                lamps.Add(new CarFittings.Lamp(CarFittings.LampKind.Reverse, side, new Vector3(side * inner, y, z),
                                               CarFittings.ReverseWidth, CarFittings.ReverseHeight));
            }
        }

        float roofMiddle = (o.Roof.X + o.Roof.Y) * 0.5f;
        var bar = CarFittings.BarOn(At(o.Top, roofMiddle), ZOf(o, fit, roofMiddle), fit.Width,
                                    ZOf(o, fit, o.Roof.Y) - ZOf(o, fit, o.Roof.X));

        var doors = new List<CarFittings.DoorPanel>();
        foreach (float side in new[] { -1f, 1f })
            foreach (var d in o.Doors)
            {
                float s0 = d.Min(p => p.X), s1 = d.Max(p => p.X);
                float hingeZ = ZOf(o, fit, s1);
                doors.Add(new CarFittings.DoorPanel(side * At(o.SideHalf, (s0 + s1) * 0.5f) * across, hingeZ,
                                                    hingeZ - ZOf(o, fit, s0), d.Min(p => p.Y), d.Max(p => p.Y)));
            }
        return new CarFittings.Fit(lamps, bar, doors);
    }

    // Where s along the outline is along the vehicle: each overhang and the wheelbase stretched to the vehicle's, so
    // the arches meet its axles.
    private static float ZOf(Outline o, Fit fit, float s)
    {
        float half = fit.Length * 0.5f, zr = fit.Rear.Z, zf = fit.Front.Z;
        return s < 0f ? zr + s * (zr + half) / -o.RearTip
             : s <= o.Wheelbase ? zr + s * (zf - zr) / o.Wheelbase
             : zf + (s - o.Wheelbase) * (half - zf) / (o.FrontTip - o.Wheelbase);
    }

    // A fitting's outer edge and top. A lamp is set into its end below the edge of the bonnet or boot lid, a centimetre
    // under it and inside the side at that height: the loft rounds an end's corners where the real car's lamps wrap
    // round them, and a box past the surface would stand out of it. A bumper or grille is as measured.
    private static (float Outer, float Top) Within(Outline o, Fit fit, Fitting f)
    {
        float across = fit.Width / o.Width, outer = f.X.Y * across;
        if (f.Slot is not (Slot.HeadLamp or Slot.TailLamp or Slot.Indicator)) return (outer, f.Y.Y);
        float s = f.End == "front" ? o.FrontTip : o.RearTip;
        var right = RightHalf(o, s, ZOf(o, fit, s), fit, across);
        // The upper band runs from the belt, the lid's edge, out and down to the widest.
        Vector2 belt = right[(int)Band.Upper], widest = right[(int)Band.Lower];
        float top = MathF.Min(f.Y.Y, belt.Y - 0.01f);
        float t = Math.Clamp((belt.Y - top) / MathF.Max(belt.Y - widest.Y, 1e-4f), 0f, 1f);
        return (MathF.Min(outer, belt.X + (widest.X - belt.X) * t - 0.01f), top);
    }

    /// <summary>The body <paramref name="o"/> as a mesh at <paramref name="fit"/>.</summary>
    internal static MeshAsset Build(Outline o, Fit fit)
    {
        float half = fit.Length * 0.5f;
        float across = fit.Width / o.Width;

        // The stations: every point the outline names, and no step longer than Step between them.
        var named = new SortedSet<float> { o.RearTip, o.FrontTip, 0f, o.Wheelbase };
        foreach (var c in new[] { o.Top, o.Belt, o.Sill, o.SideHalf, o.BeltHalf, o.TopHalf })
            foreach (var p in c) if (p.X > o.RearTip && p.X < o.FrontTip) named.Add(p.X);
        foreach (float e in new[] { o.Windscreen.X, o.Windscreen.Y, o.BackWindow.X, o.BackWindow.Y, o.Roof.X, o.Roof.Y })
            if (e > o.RearTip && e < o.FrontTip) named.Add(e);
        var stations = new List<float>();
        float last = float.NaN;
        foreach (float s in named)
        {
            if (!float.IsNaN(last))
            {
                int n = (int)MathF.Ceiling((s - last) / Step);
                for (int i = 1; i < n; i++) stations.Add(last + (s - last) * i / n);
            }
            stations.Add(s);
            last = s;
        }

        var vertices = new List<Vector3>();
        var indices = new List<int>();
        var surfaces = new List<byte>();
        var rings = new List<int>(stations.Count);
        foreach (float s in stations)
        {
            rings.Add(vertices.Count);
            float z = ZOf(o, fit, s);
            var right = RightHalf(o, s, z, fit, across);
            vertices.Add(new Vector3(0f, right[0].Y, z));
            for (int j = 1; j < RingSide; j++) vertices.Add(new Vector3(right[j].X, right[j].Y, z));
            vertices.Add(new Vector3(0f, right[RingSide].Y, z));
            for (int j = RingSide - 1; j >= 1; j--) vertices.Add(new Vector3(-right[j].X, right[j].Y, z));
        }

        int ring = RingLength;
        for (int i = 0; i + 1 < stations.Count; i++)
        {
            float s = 0.5f * (stations[i] + stations[i + 1]);
            for (int k = 0; k < ring; k++)
            {
                int a = rings[i] + k, b = rings[i] + (k + 1) % ring;
                int c = rings[i + 1] + (k + 1) % ring, d = rings[i + 1] + k;
                float y = 0.25f * (vertices[a].Y + vertices[b].Y + vertices[c].Y + vertices[d].Y);
                // A band that has closed to nothing here (the wheel well's wall outside an arch) draws nothing.
                if (Vector3.DistanceSquared(vertices[a], vertices[b]) < 1e-10f && Vector3.DistanceSquared(vertices[c], vertices[d]) < 1e-10f) continue;
                byte slot = (byte)SlotOf(o, Edge(k), s, y);
                // The loop runs down the right side and up the left, and ring i + 1 is ahead: a, d, c is outward.
                Tri(a, d, c, slot); Tri(a, c, b, slot);
                // Its inside, seen through the glass: the body is a shell, and without it the street shows through.
                if (slot != (byte)Slot.Glass) { Tri(a, c, d, (byte)Slot.Interior); Tri(a, b, c, (byte)Slot.Interior); }
            }
        }
        Cap(rings[0], -1f);
        Cap(rings[^1], 1f);
        // The cabin's walls to the boot and the engine bay, at the feet of the back window and the windscreen: through
        // the glass nothing behind them shows.
        Cap(rings[stations.IndexOf(o.BackWindow.X)], -1f, wall: true);
        Cap(rings[stations.IndexOf(o.Windscreen.Y)], 1f, wall: true);

        foreach (var f in o.Fittings)
        {
            // A lamp behind a cover that opens only to light it is drawn by CarLights while lit, and not here.
            if (f.Hidden) continue;
            bool front = f.End == "front";
            float tip = front ? half : -half;
            float zIn = front ? tip - f.Depth : tip - f.Proud;
            float zOut = front ? tip + f.Proud : tip + f.Depth;
            var (outer, top) = Within(o, fit, f);
            Box(f.X.X * across, outer, f.Y.X, top, zIn, zOut, f.Slot);
            if (f.Pair) Box(-outer, -f.X.X * across, f.Y.X, top, zIn, zOut, f.Slot);
        }

        return new MeshAsset(vertices.ToArray(), indices.ToArray(), surfaces.ToArray(), closed: false, convex: false);

        void Tri(int a, int b, int c, byte slot) { indices.Add(a); indices.Add(b); indices.Add(c); surfaces.Add(slot); }

        // An end of the body, as strips across it between the two sides' points at each height, wound to face along
        // the body (outward is +z at the front, -z at the back). A wall inside is the interior on both faces.
        void Cap(int start, float outward, bool wall = false)
        {
            int Left(int j) => start + ring - j;
            for (int j = 0; j < RingSide; j++)
            {
                int r0 = start + j, r1 = start + j + 1;
                int l0 = j == 0 ? start : Left(j), l1 = j + 1 == RingSide ? start + RingSide : Left(j + 1);
                Faced(r0, r1, l1); Faced(r0, l1, l0);
            }

            void Faced(int a, int b, int c)
            {
                if (a == b || b == c || a == c) return;
                var n = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                // Wound out, and its inside the other way, as the sides are: through the glass the cabin's ends show.
                byte face = (byte)(wall ? Slot.Interior : Slot.Panel);
                if (n.Z * outward >= 0f) { Tri(a, b, c, face); Tri(a, c, b, (byte)Slot.Interior); }
                else { Tri(a, c, b, face); Tri(a, b, c, (byte)Slot.Interior); }
            }
        }

        void Box(float x0, float x1, float y0, float y1, float z0, float z1, Slot slot)
        {
            var box = Figures.Blocks((new Vector3(x0, y0, z0), new Vector3(x1, y1, z1), (byte)slot));
            int at = vertices.Count;
            vertices.AddRange(box.Vertices);
            foreach (int i in box.Indices) indices.Add(at + i);
            surfaces.AddRange(box.TriangleSurface);
        }
    }

    // A ring's right half, top centre to bottom centre: the crown, the stripes' two edges, the top's edge, the
    // window frame, the belt, the widest, the lower edge, the wheel well's inner wall at the lower edge and at the
    // floor, and the floor's centre.
    private const int RingSide = 10;
    private const int RingLength = 2 * RingSide;

    private enum Band { TopCentre, Stripe, TopOuter, Frame, Window, Upper, Lower, WellTop, WellWall, Floor }

    // Which band a loop edge is, mirrored on the left.
    private static Band Edge(int k) => (Band)(k < RingSide ? k : RingLength - 1 - k);

    private static Vector2[] RightHalf(Outline o, float s, float z, Fit fit, float across)
    {
        float top = At(o.Top, s), belt = At(o.Belt, s), sill = At(o.Sill, s);
        float topHalf = At(o.TopHalf, s) * across, beltHalf = At(o.BeltHalf, s) * across, sideHalf = At(o.SideHalf, s) * across;
        float rail = MathF.Max(top - o.Camber, belt);
        top = MathF.Max(top, rail);
        float Crown(float x) => top - (top - rail) * (x / topHalf) * (x / topHalf);
        float stripeOut = MathF.Min(StripeOut, topHalf - 0.05f), stripeIn = MathF.Min(StripeIn, stripeOut - 0.01f);

        // The arch: the outer band's lower edge rises around the hub, the wheel well's wall standing inside the tyre.
        float low = sill, wellX = sideHalf - Tuck - 0.01f;
        foreach (var axle in new[] { fit.Front, fit.Rear })
        {
            // The arch stands its clearance off the tyre, whose radius is the hub's height.
            float dz = z - axle.Z, r = axle.HubY + o.Arch;
            if (MathF.Abs(dz) >= r) continue;
            low = MathF.Max(low, axle.HubY + MathF.Sqrt(r * r - dz * dz));
            wellX = MathF.Min(wellX, 0.5f * (axle.Track - axle.TyreWidth) - WellClearance);
        }
        low = MathF.Min(low, belt - 0.05f);
        float waist = MathF.Max(sill + 0.55f * (belt - sill), low + 0.03f);
        waist = MathF.Min(waist, belt - 0.02f);
        float frame = rail + 0.25f * (belt - rail);
        return new[]
        {
            new Vector2(0f, top),
            new Vector2(stripeIn, Crown(stripeIn)),
            new Vector2(stripeOut, Crown(stripeOut)),
            new Vector2(topHalf, rail),
            new Vector2(topHalf + 0.25f * (beltHalf - topHalf), frame),
            new Vector2(beltHalf, belt),
            new Vector2(sideHalf, waist),
            new Vector2(sideHalf - Tuck, low),
            new Vector2(wellX, low),
            new Vector2(wellX, sill),
            new Vector2(0f, sill),
        };
    }

    private static Slot SlotOf(Outline o, Band band, float s, float y)
    {
        bool Within(Vector2 range) => s > range.X && s < range.Y;
        bool Door() => o.Doors.Any(d => Inside(d, s, y));
        switch (band)
        {
            case Band.TopCentre or Band.Stripe or Band.TopOuter:
                if (Within(o.Windscreen) || Within(o.BackWindow)) return Slot.Glass;
                if (band == Band.Stripe) return Slot.Stripe;
                return Within(o.Roof) ? Slot.Roof : Slot.Panel;
            case Band.Frame:
                return Within(o.Roof) ? Slot.Roof : Door() ? Slot.Door : Slot.Panel;
            case Band.Window:
                if (o.SideWindows.Any(w => Inside(w, s, y))) return Slot.Glass;
                return Door() ? Slot.Door : Slot.Panel;
            case Band.Upper or Band.Lower:
                return Door() ? Slot.Door : Slot.Panel;
            default:
                return Slot.Floor;
        }
    }

    // Whether (s, y) is inside the polygon, by the crossings of a ray to the right.
    private static bool Inside(Vector2[] polygon, float s, float y)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            var a = polygon[i]; var b = polygon[j];
            if ((a.Y > y) != (b.Y > y) && s < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }

    // A curve's value at s, linear between its points and held past its ends.
    private static float At(Vector2[] curve, float s)
    {
        if (s <= curve[0].X) return curve[0].Y;
        for (int i = 1; i < curve.Length; i++)
            if (s <= curve[i].X)
            {
                var a = curve[i - 1]; var b = curve[i];
                return b.X > a.X ? a.Y + (b.Y - a.Y) * (s - a.X) / (b.X - a.X) : b.Y;
            }
        return curve[^1].Y;
    }

    /// <summary>A body's outline as MeasuredBodies.json gives it.</summary>
    internal sealed record Outline(
        float Wheelbase, float RearTip, float FrontTip, float Width, float Height,
        Vector2[] Top, Vector2[] Belt, Vector2[] Sill, Vector2[] SideHalf, Vector2[] BeltHalf, Vector2[] TopHalf,
        float Camber, float Arch, Vector2 Windscreen, Vector2 BackWindow, Vector2 Roof,
        Vector2[][] SideWindows, Vector2[][] Doors, IReadOnlyList<Fitting> Fittings);

    /// <summary>A box on an end of the body: across and up as given, running <c>Depth</c> into the body from its
    /// tip and standing <c>Proud</c> out of it; with <c>Pair</c>, again mirrored. A <c>Hidden</c> lamp is behind a
    /// cover (the grille's doors over a 1969 coupe's head lamps), so it is not built and shows only while lit.</summary>
    internal sealed record Fitting(Slot Slot, string End, Vector2 X, Vector2 Y, float Depth, float Proud, bool Pair,
                                   bool Hidden = false);

    private sealed record Vehicle(string Body, IReadOnlyList<(Slot Slot, string Paint)> Coats);

    private sealed record Catalogue(IReadOnlyDictionary<string, Outline> Bodies, IReadOnlyDictionary<string, Paint> Paints,
                                    IReadOnlyDictionary<string, Vehicle> Vehicles);

    internal static IReadOnlyDictionary<string, Outline> Bodies => Data.Bodies;

    private static readonly Lazy<Catalogue> Loaded = new(Load);
    private static Catalogue Data => Loaded.Value;

    private static Catalogue Load()
    {
        using var stream = typeof(MeasuredBody).Assembly.GetManifestResourceStream("MeasuredBodies.json")
                           ?? throw new InvalidOperationException("MeasuredBodies.json is not built into OpenFPS.Graphics");
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        var bodies = new Dictionary<string, Outline>(StringComparer.Ordinal);
        foreach (var b in root.GetProperty("bodies").EnumerateObject())
        {
            var e = b.Value;
            float F(string name) => e.GetProperty(name).GetSingle();
            Vector2[] Curve(string name) => Points(e.GetProperty(name));
            Vector2 Range(string name) => Pair(e.GetProperty(name));
            var fittings = e.GetProperty("fittings").EnumerateArray().Select(f => new Fitting(
                Enum.Parse<Slot>(f.GetProperty("slot").GetString()!), f.GetProperty("end").GetString()!,
                Pair(f.GetProperty("x")), Pair(f.GetProperty("y")), f.GetProperty("depth").GetSingle(),
                f.GetProperty("proud").GetSingle(), f.TryGetProperty("pair", out var p) && p.GetBoolean(),
                f.TryGetProperty("hidden", out var h) && h.GetBoolean())).ToList();
            bodies[b.Name] = new Outline(
                F("wheelbase"), F("rearTip"), F("frontTip"), F("width"), F("height"),
                Curve("top"), Curve("belt"), Curve("sill"), Curve("sideHalf"), Curve("beltHalf"), Curve("topHalf"),
                F("camber"), F("arch"), Range("windscreen"), Range("backWindow"), Range("roof"),
                e.GetProperty("sideWindows").EnumerateArray().Select(Points).ToArray(),
                e.GetProperty("doors").EnumerateArray().Select(Points).ToArray(), fittings);
        }
        var paints = new Dictionary<string, Paint>(StringComparer.Ordinal);
        foreach (var p in root.GetProperty("paints").EnumerateObject())
        {
            var c = p.Value.GetProperty("color").EnumerateArray().Select(x => x.GetSingle()).ToArray();
            paints[p.Name] = new Paint(p.Name, new Vector3(c[0], c[1], c[2]), p.Value.GetProperty("roughness").GetSingle(),
                                       p.Value.GetProperty("metallic").GetSingle(), 0f);
        }
        var vehicles = new Dictionary<string, Vehicle>(StringComparer.Ordinal);
        foreach (var v in root.GetProperty("vehicles").EnumerateObject())
        {
            var coats = v.Value.GetProperty("coats").EnumerateObject()
                         .Select(c => (Enum.Parse<Slot>(c.Name), c.Value.GetString()!)).ToList();
            vehicles[v.Name] = new Vehicle(v.Value.GetProperty("body").GetString()!, coats);
        }
        return new Catalogue(bodies, paints, vehicles);

        static Vector2 Pair(JsonElement e) => new(e[0].GetSingle(), e[1].GetSingle());
        static Vector2[] Points(JsonElement e) => e.EnumerateArray().Select(Pair).ToArray();
    }
}
