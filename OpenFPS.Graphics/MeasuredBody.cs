using System.Numerics;
using System.Text.Json;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// The bodies drawn from measured outlines (docs/GRAPHICS.md 7.4, step 8): a vehicle whose preset has one in
/// MeasuredBodies.json is drawn as that shape instead of its box shell, fitted to the vehicle's own length, width
/// and axles, and painted in its livery. The sound keeps the box shell; only the picture changes.
///
/// <para>A stand-in is a generic outline of a kind (a saloon, a pickup, a school bus) drawn for every preset of that
/// kind until it has a measured body of its own: it takes its vehicle's height too, and the paint the vehicle's id
/// picks (<see cref="Paints"/>) where its livery says so.</para>
///
/// <para>A body is a loft: at each station along it, one ring of points from its outline's curves (the crown, the
/// belt, the sill and their half-widths), mirrored about the centre line, and each pair of rings joined by quads.
/// The wheel arches are cut out of the outer band of every ring the arch passes, around the physics' own hubs.
/// Lamps, grilles and bumpers are boxes on its ends.</para>
/// </summary>
public static partial class MeasuredBody
{
    /// <summary>The surface slots of a measured body. The first five are <see cref="BodyFace"/>'s, by number; the first
    /// twelve are the baked bodies' too, so new slots are only ever appended by number.</summary>
    public enum Slot : byte
    {
        Panel, Door, Glass, Roof, Floor, Bumper, Grille, HeadLamp, TailLamp, Stripe, Interior, Indicator,
        Chrome, Rubber, MirrorGlass, Plate, Trim, Badge,
        Seat, Dash, Carpet, Headliner, Wheel
    }

    /// <summary>Where the vehicle puts the body: its length and width, and its axles in its own frame (x right, y up
    /// from the road, z forward), each with the hub's height, the track and the tyre's width; and its height, which
    /// only a stand-in's outline is scaled to (0 keeps the outline's own).</summary>
    public readonly record struct Fit(float Length, float Width, Axle Front, Axle Rear, float Height = 0f,
                                      IReadOnlyList<Axle>? Axles = null)
    {
        /// <summary>Every axle the body fits, front to back; the front and rear alone for a two-axle fit.</summary>
        public IReadOnlyList<Axle> AllAxles => Axles ?? new[] { Front, Rear };
    }

    /// <summary>One axle: where it is along the body, its hub's height, its track and its tyres' width, m.</summary>
    public readonly record struct Axle(float Z, float HubY, float Track, float TyreWidth);

    /// <summary>A built body: its mesh, each slot's material by number, the coats it is painted in, and where its
    /// lamps, light bar and doors are (<see cref="CarLights"/>); the slots, a bit each, that take the paint its
    /// vehicle's id picks (none for a fixed livery), and its rims (null for plain discs).</summary>
    public sealed record Built(MeshAsset Mesh, IReadOnlyList<string> Materials, IReadOnlyList<Coat> Coats,
                               CarFittings.Fit Fittings, uint PopularSlots = 0, IReadOnlyList<Rim>? Rims = null,
                               WorldPicture.Ready? Ready = null)
    {
        /// <summary>The small parts built for the body, each with its own slot and door, for the tests; the picture
        /// draws their grouped shapes through <see cref="CarFittings.Fit.Mounted"/>.</summary>
        internal IReadOnlyList<BodyParts.Piece> PartPieces { get; init; } = Array.Empty<BodyParts.Piece>();
        /// <summary>The make this body was built as, or empty for an imported body or a stand-in without one.</summary>
        public string Make { get; init; } = "";
    }

    /// <summary>The space kept between a tyre's inner wall and the wheel well's, m.</summary>
    public const float WellClearance = 0.03f;

    /// <summary>How far in from the widest the body's lower edge tucks under it, m.</summary>
    public const float Tuck = 0.06f;

    /// <summary>The stripes' inner and outer edges from the centre line, m: two of about 25 cm with 10 cm between, as
    /// twin racing stripes are laid.</summary>
    public const float StripeIn = 0.05f, StripeOut = 0.30f;

    /// <summary>The longest step between stations, m: enough that an arch's curve reads as a curve.</summary>
    public const float Step = 0.04f;

    /// <summary>How far a pickup's bed walls run along it, m, at the cab and at the tailgate: a wall a centimetre
    /// long stands as good as upright.</summary>
    public const float BedWall = 0.01f;

    /// <summary>How far a wing's edge stands outside a tyre that reaches the body's side, m: a choice.</summary>
    public const float Flare = 0.01f;

    /// <summary>Whether <paramref name="preset"/> has a measured body.</summary>
    public static bool Has(string preset) => Data.Vehicles.ContainsKey(preset);

    /// <summary>
    /// The body of <paramref name="preset"/> chosen for vehicle id <paramref name="id"/>: the same on every client and
    /// every run, as <see cref="Paints.Of"/> is; a preset with one body always gives that body.
    /// </summary>
    public static string BodyFor(string preset, int id)
    {
        if (!Data.Vehicles.TryGetValue(preset, out var v)) return "";
        if (v.Bodies.Count == 1) return v.Bodies[0].Body;
        float total = 0f;
        foreach (var b in v.Bodies) total += b.Weight;
        float at = Paints.Unit(id) * total;
        foreach (var b in v.Bodies)
        {
            if (at < b.Weight) return b.Body;
            at -= b.Weight;
        }
        return v.Bodies[^1].Body;
    }

    /// <summary>The bodies <paramref name="preset"/> may wear and their weights, in the order the id picks them.</summary>
    public static IReadOnlyList<(string Body, float Weight)> BodyChoices(string preset)
        => Data.Vehicles.TryGetValue(preset, out var v) ? v.Bodies : Array.Empty<(string Body, float Weight)>();

    /// <summary>The names of the bodies <paramref name="preset"/> may wear, in the order the id picks them.</summary>
    public static IReadOnlyList<string> BodiesOf(string preset)
        => Data.Vehicles.TryGetValue(preset, out var v) ? v.Bodies.Select(b => b.Body).ToArray() : Array.Empty<string>();

    /// <summary>
    /// The make of <paramref name="body"/> for vehicle id <paramref name="id"/> on <paramref name="preset"/>: from the
    /// makes that build the body's class and sell in its year, picked by the id as the paint is, so the same id is
    /// always the same make; every police preset takes the fleet's one make. Empty for an imported body or none.
    /// </summary>
    public static string MakeFor(string preset, string body, int id)
    {
        if (!Data.Vehicles.TryGetValue(preset, out var v) || !Data.Bodies.TryGetValue(body, out var o)) return "";
        if (v.Police) return Data.PoliceMake;
        return PickMake(o.Class, o.Year, id);
    }

    /// <summary>The name of the livery vehicle id <paramref name="id"/> wears for <paramref name="preset"/>: a fixed
    /// livery's own name, or a weighted choice when the preset offers several (fleet white or owner-operator).</summary>
    public static string LiveryNameFor(string preset, int id)
        => Data.Vehicles.TryGetValue(preset, out var v) ? LiveryChoice(v, id).Name : "";

    /// <summary>The name of the livery trailer id <paramref name="id"/> wears for <paramref name="preset"/>
    /// (docs/TRAILER.md section 5).</summary>
    public static string TrailerLiveryNameFor(string preset, int id)
        => Data.Trailers.TryGetValue(preset, out var t) && t.Choices.Count > 0 ? TrailerLiveryChoice(t, id).Name : "";

    private static (string Name, Livery Livery) TrailerLiveryChoice(TrailerPreset t, int id)
    {
        if (t.Choices.Count == 1) return (t.Choices[0].Name, t.Choices[0].Livery);
        float total = 0f;
        foreach (var c in t.Choices) total += c.Weight;
        float at = Paints.Unit(unchecked(id * 0x45D9F3B + 0x27D4EB2F)) * total;
        foreach (var c in t.Choices)
        {
            if (at < c.Weight) return (c.Name, c.Livery);
            at -= c.Weight;
        }
        return (t.Choices[^1].Name, t.Choices[^1].Livery);
    }

    internal static TrailerLivery TrailerLiveryFor(string preset, int id)
    {
        if (!Data.Trailers.TryGetValue(preset, out var t) || t.Choices.Count == 0)
            throw new InvalidOperationException($"No trailer livery data for '{preset}'");
        var (name, livery) = TrailerLiveryChoice(t, id);
        var materials = new string[Enum.GetValues<Slot>().Length];
        Array.Fill(materials, "Aluminum");
        materials[(int)Slot.Glass] = "Plastic";
        materials[(int)Slot.Floor] = "Wood";
        materials[(int)Slot.Chrome] = "Steel";
        materials[(int)Slot.Rubber] = "Rubber";
        materials[(int)Slot.Plate] = "Plastic";
        materials[(int)Slot.Trim] = "Plastic";
        materials[(int)Slot.TailLamp] = "Plastic";
        materials[(int)Slot.Indicator] = "Plastic";
        materials[(int)Slot.HeadLamp] = "Plastic";
        materials[(int)Slot.Bumper] = "Steel";
        var coats = new List<Coat>();
        foreach (var (slot, paint) in livery.Coats)
            coats.Add(new Coat(Data.Paints[paint], 1u << (int)slot));
        uint popular = 0;
        foreach (var slot in livery.Popular) popular |= 1u << (int)slot;
        return new TrailerLivery(name, materials, coats, popular, livery.Rims);
    }

    private static (string Name, Livery Livery) LiveryChoice(Vehicle v, int id)
    {
        if (v.Liveries is not { Count: > 0 } choices) return (v.LiveryName, v.Livery);
        if (choices.Count == 1) return (choices[0].Name, choices[0].Livery);
        float total = 0f;
        foreach (var c in choices) total += c.Weight;
        float at = Paints.Unit(unchecked(id * 0x45D9F3B + 0x27D4EB2F)) * total;
        foreach (var c in choices)
        {
            if (at < c.Weight) return (c.Name, c.Livery);
            at -= c.Weight;
        }
        return (choices[^1].Name, choices[^1].Livery);
    }

    private static Livery LiveryFor(Vehicle v, int id) => LiveryChoice(v, id).Livery;

    /// <summary>The make of the body <paramref name="preset"/> wears for vehicle id <paramref name="id"/>.</summary>
    public static string MakeFor(string preset, int id)
        => Data.Vehicles.ContainsKey(preset) ? MakeFor(preset, BodyFor(preset, id), id) : "";

    private static string PickMake(string bodyClass, int year, int id)
    {
        var candidates = Data.Makes.Values.Where(m => m.Builds(bodyClass) && m.Sells(year)).ToList();
        if (candidates.Count == 0) return "";
        int at = Math.Min((int)(Paints.Unit(id) * candidates.Count), candidates.Count - 1);
        return candidates[at].Name;
    }

    /// <summary>
    /// The measured body of <paramref name="preset"/> at <paramref name="fit"/>, with <paramref name="panel"/> the
    /// material of its panels; null if it has none. This is the preset's own (first) body; the picture picks a
    /// vehicle's body with <see cref="BodyFor"/> and <see cref="For(string, string, Fit, string)"/>.
    /// </summary>
    public static Built? For(string preset, Fit fit, string panel, int id = 0)
    {
        if (!Data.Vehicles.TryGetValue(preset, out var v)) return null;
        var geometry = BuiltOf(v, v.Body, fit, panel, MakeFor(preset, v.Body, 0), id);
        return geometry == null ? null : WithCabinTrim(geometry, preset, v.Body, id);
    }

    /// <summary>
    /// The measured body named <paramref name="body"/> on <paramref name="preset"/> at <paramref name="fit"/>, built as
    /// <paramref name="make"/> (the make for id 0 when omitted) and trimmed for vehicle <paramref name="id"/>; null if
    /// either is unknown.
    /// </summary>
    public static Built? For(string preset, string body, Fit fit, string panel, string? make = null, int id = 0)
    {
        if (!Data.Vehicles.TryGetValue(preset, out var v)) return null;
        var geometry = BuiltOf(v, body, fit, panel, make ?? MakeFor(preset, body, 0), id);
        return geometry == null ? null : WithCabinTrim(geometry, preset, body, id);
    }

    /// <summary>The geometry and livery of a measured body without its cabin trim, for a client drawing many
    /// vehicle ids that share one body and make: the geometry is shared and the trim added per id.</summary>
    public static Built? GeometryFor(string preset, string body, Fit fit, string panel, string? make = null, int id = 0)
        => Data.Vehicles.TryGetValue(preset, out var v)
            ? BuiltOf(v, body, fit, panel, make ?? MakeFor(preset, body, 0), id) : null;

    private static Built? BuiltOf(Vehicle v, string body, Fit fit, string panel, string make, int id)
    {
        var livery = LiveryFor(v, id);
        if (Data.Imported.TryGetValue(body, out var imported))
        {
            var car = ImportedBodies.Of(imported.Car) ?? throw new InvalidOperationException($"{imported.Car} is not in Vehicles.bin.br");
            var fitted = ImportedBodies.Fit(car, fit);
            var made = Coated(v, livery, panel);
            if (Data.CabinOfImported.TryGetValue(body, out var cabinData))
            {
                var cabinOutline = ImportedBodies.CabinOutline(car, fitted, fit, cabinData.Cabin, cabinData.Year,
                                                               cabinData.Rhd);
                var cabinParts = BodyParts.BuildCabin(cabinOutline, fit);
                var withCabin = fitted.Fittings with { Mounted = cabinParts.Mounted };
                return new Built(fitted.Mesh, made.Materials, made.Coats, withCabin, made.Popular, livery.Rims,
                                 WorldPicture.Ready.Of(fitted.Mesh, fitted.Normals, made.Materials))
                { PartPieces = cabinParts.Pieces };
            }
            return new Built(fitted.Mesh, made.Materials, made.Coats, fitted.Fittings, made.Popular, livery.Rims,
                             WorldPicture.Ready.Of(fitted.Mesh, fitted.Normals, made.Materials));
        }
        return Data.Bodies.TryGetValue(body, out var outline) ? Outlined(v, livery, outline, fit, panel, make) : null;
    }

    /// <summary>Whether <paramref name="preset"/>'s own body is an imported one (<see cref="ImportedBodies"/>), whose
    /// meshes are many and are made ahead: <see cref="For(string, Fit, string)"/> on one takes a moment, so it is made
    /// off the thread that draws.</summary>
    public static bool IsImported(string preset) => Data.Vehicles.TryGetValue(preset, out var v) && Data.Imported.ContainsKey(v.Body);

    /// <summary>Whether <paramref name="body"/> is one imported from a baked car (<see cref="ImportedBodies"/>).</summary>
    public static bool IsImported(string preset, string body)
        => Data.Vehicles.TryGetValue(preset, out var v) && v.Bodies.Any(b => b.Body == body) && Data.Imported.ContainsKey(body);

    /// <summary>
    /// What an imported body's preset is drawn as until its body is made: the outline it names as its stand-in, in the
    /// same livery, fitted at once; null if <paramref name="preset"/> is not an imported one.
    /// </summary>
    public static Built? StandIn(string preset, Fit fit, string panel, int id = 0)
    {
        if (!Data.Vehicles.TryGetValue(preset, out var v) || !Data.Imported.TryGetValue(v.Body, out var i)) return null;
        var geometry = Outlined(v, LiveryFor(v, id), Data.Bodies[i.StandIn], fit, panel, MakeFor(preset, i.StandIn, 0));
        return WithCabinTrim(geometry, preset, v.Body, id);
    }

    /// <summary>What an imported <paramref name="body"/> on <paramref name="preset"/> is drawn as until it is made;
    /// null for a body built from an outline or not in the preset's list.</summary>
    public static Built? StandIn(string preset, string body, Fit fit, string panel, int id = 0)
    {
        if (!Data.Vehicles.TryGetValue(preset, out var v) || !v.Bodies.Any(b => b.Body == body)
            || !Data.Imported.TryGetValue(body, out var i)) return null;
        var geometry = Outlined(v, LiveryFor(v, id), Data.Bodies[i.StandIn], fit, panel, MakeFor(preset, i.StandIn, 0));
        return WithCabinTrim(geometry, preset, body, id);
    }

    private static Built Outlined(Vehicle v, Livery livery, Outline body, Fit fit, string panel, string make)
    {
        if (body.FitHeight && fit.Height > 0f) body = body.Scaled(fit.Height / body.Height);
        var made = Coated(v, livery, panel, body.Coats, body.Painted, FindMake(make), body.Year);
        var fittings = FittingsOf(body, fit);
        var parts = BodyParts.Build(body, fit, fittings.Doors, FindMake(make));
        return new Built(Build(body, fit), made.Materials, made.Coats, fittings with { Mounted = parts.Mounted }, made.Popular,
                         livery.Rims)
        { PartPieces = parts.Pieces, Make = make };
    }

    private static readonly string[] TrimPalettes = { "grey", "blue", "tan", "burgundy", "black" };

    private const uint CabinBits = (1u << (int)Slot.Seat) | (1u << (int)Slot.Dash) | (1u << (int)Slot.Carpet)
                                   | (1u << (int)Slot.Headliner) | (1u << (int)Slot.Wheel);

    /// <summary>
    /// The cabin trim of <paramref name="body"/> for vehicle id <paramref name="id"/>: the palette colour (grey, blue,
    /// tan, burgundy or black) chosen from the period's interior colours by a mix of the id, weighted by era and class,
    /// and the five cabin coats colour-keyed to it. Empty for a body with no cabin (the buses).
    /// </summary>
    public static CabinTrim CabinTrimFor(string preset, string body, int id)
    {
        CabinFigure? spec = null;
        int year = 1995;
        if (Data.Bodies.TryGetValue(body, out var outline))
        {
            spec = outline.Cabin != "" && Data.Cabins.TryGetValue(outline.Cabin, out var c) ? c : null;
            year = outline.Year;
        }
        else if (Data.CabinOfImported.TryGetValue(body, out var ic))
        {
            spec = Data.Cabins.TryGetValue(ic.Cabin, out var c) ? c : null;
            year = ic.Year;
        }
        if (spec == null) return new CabinTrim("", default, "", "", Array.Empty<Coat>());
        string seatFinish = spec.Upholstery switch
        {
            "fabric" => "fabric",
            "vinyl" => "vinyl",
            "leather" => "leather",
            "choice" => spec.Name == "police" ? "vinyl" : "fabric",
            _ => "fabric",
        };
        string wheelFinish = spec.WheelFinish == "leather" ? "rimLeather" : "rimPlastic";
        string group = spec.Name switch
        {
            "luxury" => "luxury",
            "sports" => "sports",
            "police" => "police",
            "pickup" or "van" => "utility",
            _ => year < 1990 ? "eighties" : "nineties",
        };
        var shares = Data.Trim.Weights[group];
        float total = 0f;
        foreach (string p in TrimPalettes) total += shares.TryGetValue(p, out var w) ? w : 0f;
        float at = TrimUnit(id) * total;
        string palette = TrimPalettes[^1];
        foreach (string p in TrimPalettes)
        {
            if (!shares.TryGetValue(p, out var w)) continue;
            if (at < w) { palette = p; break; }
            at -= w;
        }
        Vector3 colour = Data.Trim.Colours[palette];
        Paint MakePaint(string finish)
        {
            var f = Data.Trim.Finishes[finish];
            return new Paint($"{palette} {finish}", colour, f.Roughness, 0f, 0f, f.Surface);
        }
        var coats = new List<Coat>
        {
            new(MakePaint(seatFinish), 1u << (int)Slot.Seat),
            new(MakePaint("plastic"), 1u << (int)Slot.Dash),
            new(MakePaint("carpet"), 1u << (int)Slot.Carpet),
            new(MakePaint("headliner"), 1u << (int)Slot.Headliner),
            new(MakePaint(wheelFinish), 1u << (int)Slot.Wheel),
        };
        return new CabinTrim(palette, colour, seatFinish, wheelFinish, coats);
    }

    private static float TrimUnit(int id)
        => Paints.Unit(unchecked(id * 0x45d9f3b + 0x2F6E2B1));

    /// <summary><paramref name="geometry"/> with the cabin trim of vehicle <paramref name="id"/> laid over its
    /// liveries: the geometry, mesh and ready meshes are shared; only the materials' surface names and the coats
    /// change.</summary>
    public static Built WithCabinTrim(Built geometry, string preset, string body, int id)
        => WithCabinTrim(geometry, CabinTrimFor(preset, body, id));

    /// <summary><paramref name="geometry"/> with <paramref name="trim"/> laid over its liveries.</summary>
    public static Built WithCabinTrim(Built geometry, CabinTrim trim)
    {
        if (trim.Coats.Count == 0) return geometry;
        var materials = geometry.Materials.ToArray();
        foreach (var coat in trim.Coats)
        {
            int slot = BitOperations.TrailingZeroCount(coat.Surfaces);
            if (slot >= 0 && slot < materials.Length && coat.Paint.Surface is { } surface) materials[slot] = surface;
        }
        var coats = geometry.Coats.Where(c => (c.Surfaces & CabinBits) == 0).Concat(trim.Coats).ToList();
        return geometry with { Materials = materials, Coats = coats };
    }

    // Each slot's material by number, the livery's coats, and the slots that take the paint a vehicle's id picks. A
    // body's own coats come first, so a roof or side finish that belongs to the body wins over the preset's livery.
    private static (string[] Materials, List<Coat> Coats, uint Popular) Coated(Vehicle v, Livery livery, string panel,
        IReadOnlyList<(Slot Slot, string Paint)>? own = null, IReadOnlyList<Slot>? painted = null, Make? make = null,
        int year = 0)
    {
        var materials = new string[Enum.GetValues<Slot>().Length];
        Array.Fill(materials, panel);
        materials[(int)Slot.Glass] = "Glass";
        materials[(int)Slot.Bumper] = "Metal";
        materials[(int)Slot.Grille] = materials[(int)Slot.HeadLamp] = materials[(int)Slot.TailLamp] = "Plastic";
        materials[(int)Slot.Indicator] = "Plastic";
        materials[(int)Slot.Chrome] = "Metal";
        materials[(int)Slot.Rubber] = "Rubber";
        materials[(int)Slot.MirrorGlass] = "Metal";
        materials[(int)Slot.Plate] = "Plastic";
        materials[(int)Slot.Trim] = "Plastic";
        materials[(int)Slot.Badge] = "Metal";
        materials[(int)Slot.Seat] = "Fabric";
        materials[(int)Slot.Dash] = "Plastic";
        materials[(int)Slot.Carpet] = "Carpet";
        materials[(int)Slot.Headliner] = "Fabric";
        materials[(int)Slot.Wheel] = "Plastic";
        var coats = new List<Coat>();
        uint owned = 0, bodyPaint = 0;
        uint badgeBit = 1u << (int)Slot.Badge;
        uint bumperBit = 1u << (int)Slot.Bumper;
        uint cabinBits = (1u << (int)Slot.Seat) | (1u << (int)Slot.Dash) | (1u << (int)Slot.Carpet)
                         | (1u << (int)Slot.Headliner) | (1u << (int)Slot.Wheel);
        if (own != null)
            foreach (var (slot, paint) in own)
            {
                coats.Add(new Coat(Data.Paints[paint], 1u << (int)slot));
                owned |= 1u << (int)slot;
            }
        if (make != null && (owned & badgeBit) == 0)
        {
            coats.Add(new Coat(Data.Paints[make.Enamel], badgeBit));
            owned |= badgeBit;
        }
        if (painted != null)
            foreach (var slot in painted) bodyPaint |= 1u << (int)slot;
        // The make finishes the bumper the body leaves to it: chrome, black plastic, or the vehicle's own colour.
        if (make != null && (owned & bumperBit) == 0 && (bodyPaint & bumperBit) == 0)
        {
            switch (make.Bumper(year))
            {
                case "chrome":
                    coats.Add(new Coat(Data.Paints["chrome"], bumperBit));
                    owned |= bumperBit;
                    break;
                case "black":
                    coats.Add(new Coat(Data.Paints["black plastic"], bumperBit));
                    owned |= bumperBit;
                    break;
                case "body":
                    bodyPaint |= bumperBit;
                    break;
            }
        }
        foreach (var (slot, paint) in livery.Coats)
            // A 1990s bumper or fascia takes the vehicle's own paint, not the livery's chrome or black plastic. An
            // enamel badge and a cabin are never the livery's.
            if (slot != Slot.Badge && (cabinBits & (1u << (int)slot)) == 0
                && (owned & (1u << (int)slot)) == 0 && (bodyPaint & (1u << (int)slot)) == 0)
                coats.Add(new Coat(Data.Paints[paint], 1u << (int)slot));
        uint popular = 0;
        foreach (var slot in livery.Popular) popular |= 1u << (int)slot;
        popular |= bodyPaint;
        popular &= ~(badgeBit | cabinBits);
        // The id's paint would cover a vinyl roof or woodgrain side the body owns.
        return (materials, coats, popular & ~owned);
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
            float x, y, width, height, raised = 0f;
            if (f.Hidden && f.At is { } atS)
            {
                // A lamp under a bonnet cover keeps its place on the body for its night beam though the cover is closed.
                z = ZOf(o, fit, atS);
                x = (f.X.X + f.X.Y) * 0.5f * across;
                y = (f.Y.X + f.Y.Y) * 0.5f;
                width = (f.X.Y - f.X.X) * across;
                height = f.Y.Y - f.Y.X;
                // Lit, it stands in its pod on the bonnet: the drop from its foot to the crowned bonnet under it.
                raised = MathF.Max(f.Y.X - BonnetAt(o, atS, x, across), 0f);
            }
            else
            {
                var (outer, top) = Within(o, fit, f);
                x = (f.X.X * across + outer) * 0.5f;
                y = (f.Y.X + top) * 0.5f;
                width = outer - f.X.X * across;
                height = top - f.Y.X;
            }
            foreach (float at in f.Pair ? new[] { -x, x } : new[] { x })
            {
                float side = at < 0f ? -1f : 1f;
                if (f.Slot is Slot.HeadLamp or Slot.Indicator)
                {
                    var kind = f.Slot == Slot.HeadLamp ? CarFittings.LampKind.Head : CarFittings.LampKind.Indicator;
                    lamps.Add(new CarFittings.Lamp(kind, side, new Vector3(at, y, z), width, height, f.Hidden, !f.Hidden, raised));
                    continue;
                }
                lamps.Add(new CarFittings.Lamp(CarFittings.LampKind.Tail, side, new Vector3(at, y, z), width, height,
                                               f.Hidden, !f.Hidden));
                float inner = MathF.Max(MathF.Abs(at) - width / 2f - 0.02f - CarFittings.ReverseWidth / 2f,
                                        CarFittings.ReverseWidth / 2f + 0.005f);
                lamps.Add(new CarFittings.Lamp(CarFittings.LampKind.Reverse, side, new Vector3(side * inner, y, z),
                                               CarFittings.ReverseWidth, CarFittings.ReverseHeight, false, true));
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
        return new CarFittings.Fit(lamps, bar, doors, SaloonOf(o, fit, across));
    }

    /// <summary>A body whose side windows run this far, m, has a passenger saloon: a bus's, not a car's cabin.</summary>
    public const float SaloonLength = 6f;

    // The saloon's surfaces, all inside the shell: a light strip along each side of the ceiling, a liner on each side
    // wall (an upper, lit band and a lower, dimmer one) and on its two ends, rows of seat backs, grab poles and a
    // rail. It ends at a bulkhead CabDepth behind the front face (the side window by the door runs to the front, and
    // the roof falls away over the windscreen), so the windscreen shows a dark cab, a driver's seat back against
    // the bulkhead's light. Its ceiling and width are the lowest of the body's over its length. Null for a body
    // whose windows are short of SaloonLength.
    private static CarFittings.Saloon? SaloonOf(Outline o, Fit fit, float across)
    {
        if (o.SideWindows.Length == 0) return null;
        float s0 = o.SideWindows.Min(w => w.Min(p => p.X)), s1 = o.SideWindows.Max(w => w.Max(p => p.X));
        float z0 = ZOf(o, fit, s0), z1 = MathF.Min(ZOf(o, fit, s1), ZOf(o, fit, o.FrontTip) - CarLights.CabDepth);
        if (z1 - z0 < SaloonLength) return null;
        float lowest = o.SideWindows.Max(w => w.Min(p => p.Y));
        float top = float.MaxValue, half = float.MaxValue;
        for (int i = 0; i <= 16; i++)
        {
            float s = s0 + (s1 - s0) * i / 16f;
            top = MathF.Min(top, At(o.Top, s));
            half = MathF.Min(half, At(o.BeltHalf, s));
        }
        float ceiling = top - CarLights.CeilingThickness, inner = half * across - CarLights.LinerInset;
        float floor = lowest - 0.1f, height = ceiling - floor, mid = (z0 + z1) * 0.5f, length = z1 - z0;
        var panels = new List<CarFittings.SaloonPanel>(64);
        void Add(float x, float y, float z, float sx, float sy, float sz, CarFittings.SaloonKind k)
            => panels.Add(new(new Vector3(x, y, z), new Vector3(sx, sy, sz), k));
        foreach (float side in new[] { -1f, 1f })
        {
            Add(side * (inner - CarLights.StripOffset), ceiling - CarLights.StripThickness / 2f, mid,
                CarLights.StripWidth, CarLights.StripThickness, length, CarFittings.SaloonKind.Strip);
            Add(side * inner, floor + height * 0.75f, mid, 0.02f, height * 0.5f, length, CarFittings.SaloonKind.Liner);
            Add(side * inner, floor + height * 0.25f, mid, 0.02f, height * 0.5f, length, CarFittings.SaloonKind.LinerLow);
            // Seat rows against the wall, their heads standing well above the sill; a grab pole between the rows.
            float seatTop = lowest + CarLights.SeatHeadAbove;
            for (float z = z0 + CarLights.SeatsFromBack; z < z1 - CarLights.SeatsFromFront; z += CarLights.SeatPitch)
                Add(side * (inner - CarLights.SeatInset), (floor + seatTop) / 2f, z,
                    CarLights.SeatThickness, seatTop - floor, CarLights.SeatWidth, CarFittings.SaloonKind.Seat);
            for (float z = z0 + CarLights.PolePitch / 2f; z < z1 - 0.5f; z += CarLights.PolePitch)
                Add(side * CarLights.RailAcross, (floor + ceiling) / 2f, z, CarLights.RailThickness, height, CarLights.RailThickness,
                    CarFittings.SaloonKind.Rail);
            Add(side * CarLights.RailAcross, ceiling - CarLights.RailDrop, mid, CarLights.RailThickness, CarLights.RailThickness,
                length - 1f, CarFittings.SaloonKind.Rail);
        }
        Add(0f, floor + height / 2f, z0 + CarLights.LinerInset, 2f * inner, height, 0.02f, CarFittings.SaloonKind.Liner);
        Add(0f, floor + height / 2f, z1 - CarLights.LinerInset, 2f * inner, height, 0.02f, CarFittings.SaloonKind.Liner);
        // The driver's seat back in the cab, in front of the bulkhead, standing from the windscreen's sill.
        Add(-0.5f * inner, lowest + 0.1f, z1 + CarLights.CabSeatFromBulkhead, 0.5f, 1.0f, 0.12f, CarFittings.SaloonKind.Seat);
        return new CarFittings.Saloon(panels, 2f * inner, length);
    }

    // Where s along the outline is along the vehicle: each overhang and the wheelbase stretched to the vehicle's, so
    // the arches meet its axles.
    // The shell's top at s and x across, as RightHalf crowns it between the rails.
    private static float BonnetAt(Outline o, float s, float x, float across)
    {
        float top = At(o.Top, s), rail = MathF.Max(top - o.Camber, At(o.Belt, s)), half = At(o.TopHalf, s) * across;
        top = MathF.Max(top, rail);
        float k = MathF.Min(MathF.Abs(x) / half, 1f);
        return top - (top - rail) * k * k;
    }

    internal static float ZOf(Outline o, Fit fit, float s)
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

    /// <summary>A lamp opening in a body's end: the fitting's face clipped by the end's outline and inset a little
    /// inside the bezel, with its side (+1 right, -1 left).</summary>
    internal readonly record struct LampFace(Slot Slot, bool Front, int Side, float X0, float X1, float Y0, float Y1);

    /// <summary>The opening each built lamp lens fills, in the body's frame, at the ends of <paramref name="o"/>.</summary>
    internal const float LampOpeningInset = 0.0015f;

    internal static List<LampFace> LampFaces(Outline o, Fit fit)
    {
        float across = fit.Width / o.Width;
        var faces = new List<LampFace>();
        foreach (var f in o.Fittings)
        {
            if (f.Slot is not (Slot.HeadLamp or Slot.TailLamp or Slot.Indicator) || f.Hidden) continue;
            var (outer, top) = Within(o, fit, f);
            bool front = f.End == "front";
            float sTip = front ? o.FrontTip : o.RearTip;
            float zTip = ZOf(o, fit, sTip);
            var endRight = RightHalf(o, sTip, zTip, fit, across);
            float low = endRight[7].Y, high = MathF.Max(endRight[0].Y, endRight[5].Y);
            float y0 = MathF.Max(f.Y.X, low + 0.003f), y1 = MathF.Min(top, high - 0.003f);
            if (y1 - y0 < 0.02f) continue;
            float width = float.MaxValue;
            for (int k = 0; k <= 4; k++)
                width = MathF.Min(width, EndWidth(o, fit, across, sTip, y0 + (y1 - y0) * k / 4f));
            width = MathF.Min(width - 0.002f, outer) ;
            // Keep the opening wholly inside the end outline: clip its outer edge to the narrowest side across
            // its height, as the old lamp box's corners could stick past a tapered end.
            float x0 = MathF.Max(f.X.X * across, -width), x1 = MathF.Min(f.X.Y * across, width);
            x1 = MathF.Min(x1, outer);
            if (x1 - x0 < 0.02f) continue;
            if (f.Pair)
            {
                Add(f.Slot, front, 1, x0 + LampOpeningInset, x1 - LampOpeningInset, y0 + LampOpeningInset, y1 - LampOpeningInset);
                Add(f.Slot, front, -1, -x1 + LampOpeningInset, -x0 - LampOpeningInset, y0 + LampOpeningInset, y1 - LampOpeningInset);
            }
            else
            {
                int side = (x0 + x1) < 0f ? -1 : 1;
                Add(f.Slot, front, side, x0 + LampOpeningInset, x1 - LampOpeningInset, y0 + LampOpeningInset, y1 - LampOpeningInset);
            }
        }
        return faces;

        void Add(Slot slot, bool front, int side, float x0, float x1, float y0, float y1)
        {
            if (x1 - x0 >= 0.02f && y1 - y0 >= 0.02f) faces.Add(new LampFace(slot, front, side, x0, x1, y0, y1));
        }
    }

    // The end ring's width at height y (within the side's outline), used to keep lamp openings inside it.
    private static float EndWidth(Outline o, Fit fit, float across, float s, float y)
    {
        float z = ZOf(o, fit, s);
        var right = RightHalf(o, s, z, fit, across);
        float best = 0f;
        for (int i = 0; i < right.Length - 1; i++)
        {
            var a = right[i]; var c = right[i + 1];
            if (MathF.Abs(c.Y - a.Y) < 1e-5f || y < MathF.Min(a.Y, c.Y) || y > MathF.Max(a.Y, c.Y)) continue;
            float t = (y - a.Y) / (c.Y - a.Y);
            best = MathF.Max(best, a.X + (c.X - a.X) * t);
        }
        return best;
    }

    /// <summary>The body <paramref name="o"/> as a mesh at <paramref name="fit"/>.</summary>
    internal static MeshAsset Build(Outline o, Fit fit)
    {
        float half = fit.Length * 0.5f;
        float across = fit.Width / o.Width;
        var lampFaces = LampFaces(o, fit);

        // The stations: every point the outline names, and no step longer than Step between them.
        var named = new SortedSet<float> { o.RearTip, o.FrontTip, 0f, o.Wheelbase };
        foreach (var c in new[] { o.Top, o.Belt, o.Sill, o.SideHalf, o.BeltHalf, o.TopHalf })
            foreach (var p in c) if (p.X > o.RearTip && p.X < o.FrontTip) named.Add(p.X);
        foreach (float e in new[] { o.Windscreen.X, o.Windscreen.Y, o.BackWindow.X, o.BackWindow.Y, o.Roof.X, o.Roof.Y })
            if (e > o.RearTip && e < o.FrontTip) named.Add(e);
        if (o.Bed is { } bed)
            foreach (float e in new[] { bed.From, bed.From + BedWall, bed.To - BedWall, bed.To }) named.Add(e);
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
            foreach (var (j, side) in RingPoints)
            {
                float x = j == 0 || j == RingSide ? 0f : side * right[j].X;
                vertices.Add(new Vector3(x, right[j].Y, z));
            }
        }

        int ring = RingLength;
        for (int i = 0; i + 1 < stations.Count; i++)
        {
            float s = 0.5f * (stations[i] + stations[i + 1]);
            for (int k = 0; k < ring; k++)
            {
                if (RingEdges[k] is not { } band) continue;
                int a = rings[i] + k, b = rings[i] + (k + 1) % ring;
                int c = rings[i + 1] + (k + 1) % ring, d = rings[i + 1] + k;
                float y = 0.25f * (vertices[a].Y + vertices[b].Y + vertices[c].Y + vertices[d].Y);
                var span = new Vector2(
                    MathF.Min(MathF.Min(vertices[a].Y, vertices[b].Y), MathF.Min(vertices[c].Y, vertices[d].Y)),
                    MathF.Max(MathF.Max(vertices[a].Y, vertices[b].Y), MathF.Max(vertices[c].Y, vertices[d].Y)));
                // A band that has closed to nothing here (the wheel well's wall outside an arch) draws nothing.
                if (Vector3.DistanceSquared(vertices[a], vertices[b]) < 1e-10f && Vector3.DistanceSquared(vertices[c], vertices[d]) < 1e-10f) continue;
                byte slot = (byte)SlotOf(o, band, s, y, span, InBed(o, stations[i]), InBed(o, stations[i + 1]));
                // The loop runs down the right side and up the left, and ring i + 1 is ahead: a, d, c is outward. A
                // quad whose two halves would face opposite ways (a pickup's bed wall meeting its cab) folds over that
                // diagonal, so it is split along the other.
                var n1 = Vector3.Cross(vertices[d] - vertices[a], vertices[c] - vertices[a]);
                var n2 = Vector3.Cross(vertices[c] - vertices[a], vertices[b] - vertices[a]);
                var (t0, t1) = Vector3.Dot(n1, n2) >= 0f ? ((a, d, c), (a, c, b)) : ((a, d, b), (b, d, c));
                Tri(t0.Item1, t0.Item2, t0.Item3, slot); Tri(t1.Item1, t1.Item2, t1.Item3, slot);
                // Its inside, seen through the glass: the body is a shell, and without it the street shows through.
                if (slot != (byte)Slot.Glass)
                {
                    Tri(t0.Item1, t0.Item3, t0.Item2, (byte)Slot.Interior); Tri(t1.Item1, t1.Item3, t1.Item2, (byte)Slot.Interior);
                }
            }
        }
        EndCap(rings[0], -1f, lampFaces.Where(f => !f.Front).ToList());
        EndCap(rings[^1], 1f, lampFaces.Where(f => f.Front).ToList());
        // The cabin's walls to the boot and the engine bay, at the feet of the back window and the windscreen: through
        // the glass nothing behind them shows. A cab with no back window (a pickup's, at its bed) has its wall already.
        if (o.BackWindow.X < o.BackWindow.Y) Wall(o.BackWindow.X, -1f);
        Wall(o.Windscreen.Y, 1f);

        foreach (var f in o.Fittings)
        {
            // A lamp behind a cover that opens only to light it is drawn by CarLights while lit, and not here. A visible
            // lamp is recessed by BodyParts in a hole cut in the end cap.
            if (f.Hidden || f.Slot is Slot.HeadLamp or Slot.TailLamp or Slot.Indicator) continue;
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

        // A wall only between the ends: one at an end would lie on its cap.
        void Wall(float s, float outward)
        {
            int at = stations.IndexOf(s);
            if (at > 0 && at < stations.Count - 1) Cap(rings[at], outward, wall: true);
        }

        // A closed end face: the end ring's outline cut by each lamp opening, triangulated in its plane. The opening
        // leaves room for the lens and reflector BodyParts sets in it.
        void EndCap(int start, float outward, List<LampFace> holes)
        {
            var outline = new List<Point2>(ring);
            for (int k = 0; k < ring; k++)
            {
                var v = vertices[start + k];
                var p = new Point2(v.X, v.Y);
                if (outline.Count > 0 && (outline[^1] - p).Length < 1e-6) continue;
                outline.Add(p);
            }
            if (outline.Count > 1 && (outline[0] - outline[^1]).Length < 1e-6) outline.RemoveAt(outline.Count - 1);
            outline = Polygons.CounterClockwise(outline);
            var holeRings = new List<IReadOnlyList<Point2>>();
            foreach (var h in holes)
            {
                var pts = new List<Point2>
                {
                    new(h.X0, h.Y0), new(h.X0, h.Y1), new(h.X1, h.Y1), new(h.X1, h.Y0),
                };
                if (pts.All(p => Polygons.Contains(outline, p))) holeRings.Add(pts);
            }
            byte faceSlot = (byte)(o.Class == "truck" && start == rings[0] ? Slot.Floor : Slot.Panel);
            var tris = Polygons.Triangulate(outline, holeRings);
            var pts2 = new List<Point2>(outline);
            foreach (var h in holeRings) pts2.AddRange(h);
            float z = vertices[start].Z;
            var map = new int[pts2.Count];
            for (int i = 0; i < pts2.Count; i++)
            {
                map[i] = vertices.Count;
                vertices.Add(new Vector3((float)pts2[i].X, (float)pts2[i].Y, z));
            }
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                var p0 = pts2[tris[i]]; var p1 = pts2[tris[i + 1]]; var p2 = pts2[tris[i + 2]];
                if (Math.Abs((p1.X - p0.X) * (p2.Y - p0.Y) - (p1.Y - p0.Y) * (p2.X - p0.X)) < 1e-9) continue;
                int a = map[tris[i]], b = map[tris[i + 1]], c = map[tris[i + 2]];
                if (outward < 0f) (b, c) = (c, b);
                Tri(a, b, c, faceSlot);
                Tri(a, c, b, (byte)Slot.Interior);
            }
        }

        // An end of the body, as strips across it between the two sides' points at each height, wound to face along
        // the body (outward is +z at the front, -z at the back). A wall inside is the interior on both faces.
        void Cap(int start, float outward, bool wall = false)
        {
            for (int j = 0; j < RingSide; j++)
            {
                int r0 = start + RingRight[j], r1 = start + RingRight[j + 1];
                int l0 = start + RingLeft[j], l1 = start + RingLeft[j + 1];
                Faced(r0, r1, l1); Faced(r0, l1, l0);
            }

            void Faced(int a, int b, int c)
            {
                if (a == b || b == c || a == c) return;
                var n = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                // Three points in a line (a box section's straight side) are no face.
                if (n.LengthSquared() < 1e-12f) return;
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
    private const int RingLength = 24;

    private enum Band { TopCentre, Stripe, TopOuter, Frame, Window, Upper, Lower, WellTop, WellWall, Floor }

    // The ring duplicates the shoulder (right point 3) and the belt (right point 5) on each side: the top and
    // frame bands meet the shoulder without sharing its vertex, and the window and upper bands meet the belt
    // without sharing theirs, so the loft splits its normals at both creases instead of averaging them away.
    private static readonly (int J, int Side)[] RingPoints =
    {
        (0, 1), (1, 1), (2, 1), (3, 1), (3, 1), (4, 1), (5, 1), (5, 1), (6, 1), (7, 1), (8, 1), (9, 1), (10, 1),
        (9, -1), (8, -1), (7, -1), (6, -1), (5, -1), (5, -1), (4, -1), (3, -1), (3, -1), (2, -1), (1, -1),
    };

    private static readonly Band?[] RingEdges =
    {
        Band.TopCentre, Band.Stripe, Band.TopOuter, null, Band.Frame, Band.Window, null, Band.Upper, Band.Lower,
        Band.WellTop, Band.WellWall, Band.Floor,
        Band.Floor, Band.WellWall, Band.WellTop, Band.Lower, Band.Upper, null, Band.Window, Band.Frame, null,
        Band.TopOuter, Band.Stripe, Band.TopCentre,
    };

    // The ring vertices at each logical right point (0..10) and its left mirror, used by the inside walls' caps.
    private static readonly int[] RingRight = { 0, 1, 2, 3, 5, 6, 8, 9, 10, 11, 12 };
    private static readonly int[] RingLeft = { 0, 23, 22, 20, 19, 17, 16, 15, 14, 13, 12 };

    internal static Vector2[] RightHalf(Outline o, float s, float z, Fit fit, float across)
    {
        float top = At(o.Top, s), belt = At(o.Belt, s), sill = At(o.Sill, s);
        float topHalf = At(o.TopHalf, s) * across, beltHalf = At(o.BeltHalf, s) * across, sideHalf = At(o.SideHalf, s) * across;
        float rail = MathF.Max(top - o.Camber, belt);
        top = MathF.Max(top, rail);
        float Crown(float x) => top - (top - rail) * (x / topHalf) * (x / topHalf);
        float stripeOut = MathF.Min(StripeOut, topHalf - 0.05f), stripeIn = MathF.Min(StripeIn, stripeOut - 0.01f);

        // The arch: the outer band's lower edge rises around the hub, the wheel well's wall standing inside the tyre.
        // Over a tyre that reaches the body's side the edge swells out past it, as a wing does, most over the top.
        float low = sill, wellX = sideHalf - Tuck - 0.01f, lip = sideHalf - Tuck;
        foreach (var axle in fit.AllAxles)
        {
            // The arch stands its clearance off the tyre, whose radius is the hub's height.
            float dz = z - axle.Z, r = axle.HubY + o.Arch;
            if (MathF.Abs(dz) >= r) continue;
            float rise = MathF.Sqrt(r * r - dz * dz);
            low = MathF.Max(low, axle.HubY + rise);
            wellX = MathF.Min(wellX, 0.5f * (axle.Track - axle.TyreWidth) - WellClearance);
            float over = 0.5f * (axle.Track + axle.TyreWidth) + Flare;
            if (over > lip) lip += (over - lip) * rise / r;
        }
        low = MathF.Min(low, belt - 0.05f);
        float waist = MathF.Max(sill + 0.55f * (belt - sill), low + 0.03f);
        waist = MathF.Min(waist, belt - 0.02f);
        float frame = rail + 0.25f * (belt - rail);
        if (InBed(o, s) && o.Bed is { } bed)
        {
            // A pickup's bed: its floor across, up its walls' insides to the rails, and out over them to the belt. The
            // floor stands over the wheel tubs.
            float floor = MathF.Min(MathF.Max(bed.Floor, low + 0.03f), belt - 0.05f);
            float inside = MathF.Min(bed.Inside * across, beltHalf - 0.02f);
            return new[]
            {
                new Vector2(0f, floor),
                new Vector2(stripeIn, floor),
                new Vector2(stripeOut, floor),
                new Vector2(inside, floor),
                new Vector2(inside, belt),
                new Vector2(beltHalf, belt),
                new Vector2(sideHalf, waist),
                new Vector2(lip, low),
                new Vector2(wellX, low),
                new Vector2(wellX, sill),
                new Vector2(0f, sill),
            };
        }
        return new[]
        {
            new Vector2(0f, top),
            new Vector2(stripeIn, Crown(stripeIn)),
            new Vector2(stripeOut, Crown(stripeOut)),
            new Vector2(topHalf, rail),
            new Vector2(topHalf + 0.25f * (beltHalf - topHalf), frame),
            new Vector2(beltHalf, belt),
            new Vector2(sideHalf, waist),
            new Vector2(lip, low),
            new Vector2(wellX, low),
            new Vector2(wellX, sill),
            new Vector2(0f, sill),
        };
    }

    // Whether s is inside a pickup's bed, its walls' stations aside.
    private static bool InBed(Outline o, float s) => o.Bed is { } bed && s > bed.From && s < bed.To;

    // The slot of a band between two stations, either of which may be in a bed: in it, the floor and the walls'
    // insides are the bed's liner and the rails' tops the body's; between it and the cab or the tailgate, the wall.
    private static Slot SlotOf(Outline o, Band band, float s, float y, Vector2 span, bool bedBehind, bool bedAhead)
    {
        bool Within(Vector2 range) => s > range.X && s < range.Y;
        bool Door() => o.Doors.Any(d => Inside(d, s, y));
        if ((bedBehind || bedAhead) && band <= Band.Window)
            return bedBehind != bedAhead || band == Band.Window ? Slot.Panel : Slot.Floor;
        // The tractor's spine and arch flares behind the sleeper are its bare chassis, not painted panels.
        if (o.Class == "truck" && s < o.Roof.X) return Slot.Floor;
        switch (band)
        {
            case Band.TopCentre or Band.Stripe or Band.TopOuter:
                if (Within(o.Windscreen) || Within(o.BackWindow)) return Slot.Glass;
                // A body whose stripe is its side panel has none along its top.
                if (band == Band.Stripe && o.SideStripe == null) return Slot.Stripe;
                return Within(o.Roof) ? Slot.Roof : Slot.Panel;
            case Band.Frame:
                return Within(o.Roof) ? Slot.Roof : Door() ? Slot.Door : Slot.Panel;
            case Band.Window:
                if (o.SideWindows.Any(w => Inside(w, s, y))) return Slot.Glass;
                return Door() ? Slot.Door : Slot.Panel;
            case Band.Upper or Band.Lower:
                // A side panel takes every band it crosses: over an arch the band's middle rises out of it.
                if (o.SideStripe is { } stripe && span.X < stripe.Y && span.Y > stripe.X) return Slot.Stripe;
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
    internal static float At(Vector2[] curve, float s)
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
        Vector2[][] SideWindows, Vector2[][] Doors, IReadOnlyList<Fitting> Fittings, Bed? Bed = null, bool FitHeight = false,
        int Year = 1995, PartOverrides? Parts = null, Vector2? SideStripe = null,
        IReadOnlyList<(Slot Slot, string Paint)>? Coats = null, IReadOnlyList<Slot>? Painted = null,
        string Class = "", string Cabin = "", bool Rhd = false, bool Baked = false,
        float StackHeight = 0f, float StackZ = 0f)
    {
        /// <summary>The outline <paramref name="k"/> times as tall: every height in it, its arches' clearance aside.</summary>
        public Outline Scaled(float k)
        {
            static Vector2[] Up(Vector2[] c, float k) => c.Select(p => new Vector2(p.X, p.Y * k)).ToArray();
            return this with
            {
                Height = Height * k, Top = Up(Top, k), Belt = Up(Belt, k), Sill = Up(Sill, k), Camber = Camber * k,
                SideWindows = SideWindows.Select(w => Up(w, k)).ToArray(), Doors = Doors.Select(d => Up(d, k)).ToArray(),
                Fittings = Fittings.Select(f => f with { Y = f.Y * k }).ToList(),
                Bed = Bed is { } b ? b with { Floor = b.Floor * k } : null,
            };
        }
    }

    /// <summary>The per-body exceptions to the era table: a part kind or finish that differed on the real car, each
    /// named in the JSON's notes.</summary>
    internal sealed record PartOverrides(
        string? Mirror = null, string? MirrorFinish = null, string? Handle = null, string? HandleFinish = null,
        string? Trim = null, string? TrimFinish = null, bool? BothMirrors = null, bool? Aerial = null, bool? Chrome = null,
        bool? RoofRack = null);

    /// <summary>A pickup's open bed: from and to along the outline, its floor's height, and the half-width inside its
    /// walls.</summary>
    internal sealed record Bed(float From, float To, float Floor, float Inside);

    /// <summary>The six grille patterns a make may wear in the body's grille opening.</summary>
    internal enum GrillePattern { Horizontal, Vertical, EggCrate, FineMesh, Split, Slot }

    /// <summary>A make's wordmark letter style.</summary>
    internal enum WordmarkStyle { Standard, Wide, Narrow, Spaced }

    /// <summary>A make of our own (docs/VEHICLE_FLEET.md section 2): the body classes it builds in its years, and the
    /// grille, trim, bumper, emblem and wordmark habits that tell its cars apart.</summary>
    internal sealed record Make(string Name, string Group, IReadOnlyList<string> Classes, int From, int To,
                                GrillePattern Grille, int GrilleBars, float GrilleDepth, string Surround,
                                string Trim1980s, string Trim1990s, string Bumper1980s, string Bumper1990s,
                                string Emblem, string Enamel, WordmarkStyle Wordmark, bool Ornament)
    {
        public bool Builds(string bodyClass) => Classes.Contains(bodyClass, StringComparer.Ordinal);
        public bool Sells(int year) => year >= From && year <= To;
        public string Trim(int year) => year < 1990 ? Trim1980s : Trim1990s;
        public string Bumper(int year) => year < 1990 ? Bumper1980s : Bumper1990s;
    }

    /// <summary>A box on an end of the body: across and up as given, running <c>Depth</c> into the body from its
    /// tip and standing <c>Proud</c> out of it; with <c>Pair</c>, again mirrored. A <c>Hidden</c> lamp is behind a
    /// cover (the grille's doors over a 1969 coupe's head lamps), so it is not built and shows only while lit.</summary>
    internal sealed record Fitting(Slot Slot, string End, Vector2 X, Vector2 Y, float Depth, float Proud, bool Pair,
                                   bool Hidden = false, float? At = null);

    /// <summary>A livery: the paint on each slot, the slots that take the paint the vehicle's id picks, and its rims.</summary>
    private sealed record Livery(IReadOnlyList<(Slot Slot, string Paint)> Coats, IReadOnlyList<Slot> Popular, IReadOnlyList<Rim> Rims);

    private sealed record TrailerPreset(IReadOnlyList<(string Name, Livery Livery, float Weight)> Choices, IReadOnlyList<Rim> Rims);

    /// <summary>A trailer's livery and materials (docs/TRAILER.md section 5): its slots are the dry van's, with
    /// aluminium panels, a wood floor, steel trim and opaque lamp lenses and no glass.</summary>
    internal sealed record TrailerLivery(string Name, string[] Materials, IReadOnlyList<Coat> Coats, uint PopularSlots,
                                         IReadOnlyList<Rim> Rims);

    private sealed record Vehicle(string Body, Livery Livery, IReadOnlyList<(string Body, float Weight)> Bodies,
                                  bool Police = false, string LiveryName = "",
                                  IReadOnlyList<(string Name, Livery Livery, float Weight)>? Liveries = null);

    /// <summary>A body imported from a baked car (<see cref="ImportedBodies"/>) and the outline drawn in its place until
    /// it is made.</summary>
    private sealed record Imported(string Car, string StandIn);

    /// <summary>One seat row of a cabin class: H-point [over floor, behind windscreen foot], bench or bucket kind and
    /// width, cushion [length, thickness], back [height, thickness], and whether it has head restraints and a split
    /// bench back. Values in the 1990s fields replace the 1980s ones where given.</summary>
    internal sealed record CabinRow(float HPoint, float BehindWindscreen, string Kind, string? Kind1990s,
                                    float Width, float? Width1990s, float CushionLength, float CushionThickness,
                                    float BackHeight, float BackThickness, bool HeadRestraints,
                                    bool? HeadRestraints1990s, bool SplitBack)
    {
        public string KindFor(int year) => year >= 1990 && Kind1990s != null ? Kind1990s : Kind;
        public float WidthFor(int year) => year >= 1990 && Width1990s is { } width ? width : Width;
        public bool HeadRestraintsFor(int year) => year >= 1990 && HeadRestraints1990s is { } rest ? rest : HeadRestraints;
    }

    /// <summary>A steering wheel: diameter, rake from vertical, centre [x right for a left-hand-drive car, height over
    /// floor, distance behind windscreen foot], spokes, and the 1990s airbag pad.</summary>
    internal sealed record WheelFigure(float Diameter, float Rake, Vector3 Centre, int Spokes, int? Spokes1990s,
                                       bool AirbagPad)
    {
        public int SpokesFor(int year) => year >= 1990 && Spokes1990s is { } n ? n : Spokes;
    }

    /// <summary>The rear-view mirror's width, height and drop below the headliner; the 1990s size where given.</summary>
    internal sealed record MirrorFigure(float Width, float Height, float Drop, float? Width1990s, float? Height1990s)
    {
        public float WidthFor(int year) => year >= 1990 && Width1990s is { } width ? width : Width;
        public float HeightFor(int year) => year >= 1990 && Height1990s is { } height ? height : Height;
    }

    /// <summary>The cabin figures of a body class (docs/VEHICLE_FLEET.md step 6): dimensions and sources.</summary>
    internal sealed record CabinFigure(string Name, string About, IReadOnlyList<string> Sources, CabinRow Front,
                                       CabinRow? Rear, float DashTop, float DashDepth, WheelFigure Wheel,
                                       MirrorFigure Mirror, string Shifter, string? Shifter1990s, bool ParcelShelf,
                                       string Upholstery, string WheelFinish, bool Pleats, bool Bolsters,
                                       bool? Bolsters1990s)
    {
        public string ShifterFor(int year) => year >= 1990 && Shifter1990s != null ? Shifter1990s : Shifter;
        public bool BolstersFor(int year) => year >= 1990 && Bolsters1990s is { } b ? b : Bolsters;
    }

    /// <summary>An imported body's cabin class, year for the era habits, and right-hand-drive flag.</summary>
    internal sealed record ImportedCabin(string Cabin, int Year, bool Rhd);

    /// <summary>One cabin's trim: the palette colour and finish names chosen by the vehicle id, and the five coats
    /// that colour the seats, dashboard, carpet, headliner and steering-wheel rim in the same colour and in the
    /// material's own surface (a texture set named by the paint).</summary>
    public sealed record CabinTrim(string Palette, Vector3 Colour, string SeatFinish, string WheelFinish,
                                   IReadOnlyList<Coat> Coats)
    {
        public string Key => $"{Palette}/{SeatFinish}/{WheelFinish}";
    }

    internal sealed record TrimFinish(string Surface, float Roughness, string About);
    internal sealed record CabinTrimData(string About, IReadOnlyDictionary<string, Vector3> Colours,
                                         IReadOnlyDictionary<string, TrimFinish> Finishes,
                                         IReadOnlyDictionary<string, IReadOnlyDictionary<string, float>> Weights);

    private sealed record Catalogue(IReadOnlyDictionary<string, Outline> Bodies, IReadOnlyDictionary<string, Paint> Paints,
                                    IReadOnlyDictionary<string, Vehicle> Vehicles, IReadOnlyDictionary<string, Imported> Imported,
                                    IReadOnlyDictionary<string, Make> Makes, string PoliceMake,
                                    IReadOnlyDictionary<string, CabinFigure> Cabins,
                                    IReadOnlyDictionary<string, string> CabinOfBodies,
                                    IReadOnlyDictionary<string, ImportedCabin> CabinOfImported,
                                    CabinTrimData Trim, IReadOnlyDictionary<string, TrailerPreset> Trailers);

    /// <summary>The presets drawn as a measured body or a stand-in.</summary>
    public static IEnumerable<string> Presets => Data.Vehicles.Keys;

    internal static IReadOnlyDictionary<string, Outline> Bodies => Data.Bodies;

    /// <summary>The makes table and the one make the police fleet buys.</summary>
    internal static IReadOnlyDictionary<string, Make> Makes => Data.Makes;
    internal static string PoliceMake => Data.PoliceMake;
    internal static IReadOnlyDictionary<string, Paint> PaintTable => Data.Paints;

    /// <summary>The cabin classes, the cabin class each built body has, and each imported body's cabin selection.</summary>
    internal static IReadOnlyDictionary<string, CabinFigure> Cabins => Data.Cabins;
    internal static IReadOnlyDictionary<string, string> CabinOfBodies => Data.CabinOfBodies;
    internal static IReadOnlyDictionary<string, ImportedCabin> CabinOfImported => Data.CabinOfImported;
    internal static CabinTrimData TrimTable => Data.Trim;
    internal static IEnumerable<Slot> LiverySlots
        => Data.Vehicles.Values.SelectMany(v => v.Liveries is { Count: > 0 } choices
                ? choices.SelectMany(c => c.Livery.Coats.Select(k => k.Slot))
                : v.Livery.Coats.Select(c => c.Slot)).Distinct();

    internal static CabinFigure? CabinOf(string body)
        => Data.CabinOfBodies.TryGetValue(body, out var name) ? Data.Cabins[name] : null;
    internal static ImportedCabin? ImportedCabinOf(string body)
        => Data.CabinOfImported.TryGetValue(body, out var c) ? c : null;
    internal static string? ImportedCarOf(string body)
        => Data.Imported.TryGetValue(body, out var i) ? i.Car : null;
    internal static Make? FindMake(string name) => Data.Makes.TryGetValue(name, out var make) ? make : null;
    internal static bool IsPolicePreset(string preset) => Data.Vehicles.TryGetValue(preset, out var v) && v.Police;

    /// <summary>The name of the outline <paramref name="preset"/> is drawn with.</summary>
    internal static string BodyOf(string preset) => Data.Vehicles[preset].Body;

    private static readonly Lazy<Catalogue> Loaded = new(Load);
    private static Catalogue Data => Loaded.Value;

    private static Catalogue Load()
    {
        using var stream = typeof(MeasuredBody).Assembly.GetManifestResourceStream("MeasuredBodies.json")
                           ?? throw new InvalidOperationException("MeasuredBodies.json is not built into OpenFPS.Graphics");
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        var bodyClasses = root.TryGetProperty("bodyClasses", out var classMap)
            ? classMap.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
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
                f.TryGetProperty("hidden", out var h) && h.GetBoolean(),
                f.TryGetProperty("at", out var atPos) ? atPos.GetSingle() : (float?)null)).ToList();
            PartOverrides? parts = null;
            if (e.TryGetProperty("parts", out var po))
                parts = new PartOverrides(
                    Text(po, "mirror"), Text(po, "mirrorFinish"), Text(po, "handle"), Text(po, "handleFinish"),
                    Text(po, "trim"), Text(po, "trimFinish"),
                    po.TryGetProperty("bothMirrors", out var bm) ? bm.GetBoolean() : null,
                    po.TryGetProperty("aerial", out var ae) ? ae.GetBoolean() : null,
                    po.TryGetProperty("chrome", out var ch) ? ch.GetBoolean() : null,
                    po.TryGetProperty("roofRack", out var rr) ? rr.GetBoolean() : null);
            var ownCoats = e.TryGetProperty("coats", out var bodyCoats)
                ? bodyCoats.EnumerateObject().Select(c => (Enum.Parse<Slot>(c.Name), c.Value.GetString()!)).ToList()
                : null;
            var painted = e.TryGetProperty("painted", out var bodyPainted)
                ? bodyPainted.EnumerateArray().Select(p => Enum.Parse<Slot>(p.GetString()!)).ToList()
                : null;
            bodies[b.Name] = new Outline(
                F("wheelbase"), F("rearTip"), F("frontTip"), F("width"), F("height"),
                Curve("top"), Curve("belt"), Curve("sill"), Curve("sideHalf"), Curve("beltHalf"), Curve("topHalf"),
                F("camber"), F("arch"), Range("windscreen"), Range("backWindow"), Range("roof"),
                e.GetProperty("sideWindows").EnumerateArray().Select(Points).ToArray(),
                e.GetProperty("doors").EnumerateArray().Select(Points).ToArray(), fittings,
                e.TryGetProperty("bed", out var bed)
                    ? new Bed(bed.GetProperty("from").GetSingle(), bed.GetProperty("to").GetSingle(),
                              bed.GetProperty("floor").GetSingle(), bed.GetProperty("inside").GetSingle())
                    : null,
                e.TryGetProperty("fitHeight", out var fh) && fh.GetBoolean(),
                e.TryGetProperty("year", out var yr) ? yr.GetInt32() : 1995,
                parts,
                e.TryGetProperty("sideStripe", out var sideStripe) ? Pair(sideStripe) : null,
                ownCoats, painted, bodyClasses.TryGetValue(b.Name, out var cls) ? cls : "",
                "", false, false,
                e.TryGetProperty("stackHeight", out var sh) ? sh.GetSingle() : 0f,
                e.TryGetProperty("stackZ", out var sz) ? sz.GetSingle() : 0f);
        }
        var paints = new Dictionary<string, Paint>(StringComparer.Ordinal);
        foreach (var p in root.GetProperty("paints").EnumerateObject())
        {
            var c = p.Value.GetProperty("color").EnumerateArray().Select(x => x.GetSingle()).ToArray();
            paints[p.Name] = new Paint(p.Name, new Vector3(c[0], c[1], c[2]), p.Value.GetProperty("roughness").GetSingle(),
                                       p.Value.GetProperty("metallic").GetSingle(), 0f,
                                       p.Value.TryGetProperty("surface", out var surface) ? surface.GetString() : null);
        }
        // Named sets of rims a livery or a vehicle may list by name; a rim's share is how many times it is listed.
        var rimSets = new Dictionary<string, IReadOnlyList<Rim>>(StringComparer.Ordinal);
        if (root.TryGetProperty("rimSets", out var sets))
            foreach (var set in sets.EnumerateObject()) rimSets[set.Name] = RimsOf(set.Value);
        var liveries = new Dictionary<string, Livery>(StringComparer.Ordinal);
        foreach (var l in root.GetProperty("liveries").EnumerateObject()) liveries[l.Name] = LiveryOf(l.Value);
        var vehicles = new Dictionary<string, Vehicle>(StringComparer.Ordinal);
        foreach (var v in root.GetProperty("vehicles").EnumerateObject())
        {
            // A vehicle names a livery, offers several by id, or gives its own.
            bool hasRims = v.Value.TryGetProperty("rims", out var ownRims);
            string liveryName = "";
            Livery livery;
            var liveryChoices = new List<(string Name, Livery Livery, float Weight)>();
            if (v.Value.TryGetProperty("livery", out var named))
            {
                liveryName = named.GetString()!;
                livery = liveries[liveryName];
                if (hasRims) livery = livery with { Rims = RimsOf(ownRims) };
            }
            else if (v.Value.TryGetProperty("liveries", out var firstChoices))
            {
                var first = firstChoices[0];
                liveryName = first.ValueKind == JsonValueKind.String ? first.GetString()! : first.GetProperty("livery").GetString()!;
                livery = liveries[liveryName];
                if (hasRims) livery = livery with { Rims = RimsOf(ownRims) };
            }
            else livery = LiveryOf(v.Value);
            if (v.Value.TryGetProperty("liveries", out var ll))
                foreach (var c in ll.EnumerateArray())
                {
                    string name = c.ValueKind == JsonValueKind.String ? c.GetString()! : c.GetProperty("livery").GetString()!;
                    float weight = c.ValueKind == JsonValueKind.Object && c.TryGetProperty("weight", out var w) ? w.GetSingle() : 1f;
                    var choice = liveries[name];
                    if (hasRims) choice = choice with { Rims = RimsOf(ownRims) };
                    liveryChoices.Add((name, choice, weight));
                }
            if (liveryChoices.Count > 0) { liveryName = liveryChoices[0].Name; livery = liveryChoices[0].Livery; }
            var choices = new List<(string Body, float Weight)>();
            if (v.Value.TryGetProperty("bodies", out var list))
                foreach (var b in list.EnumerateArray())
                    choices.Add((b.GetProperty("body").GetString()!, b.GetProperty("weight").GetSingle()));
            string main = v.Value.TryGetProperty("body", out var one) ? one.GetString()! : choices[0].Body;
            if (choices.Count == 0) choices.Add((main, 1f));
            bool police = v.Value.TryGetProperty("police", out var pol) && pol.GetBoolean();
            vehicles[v.Name] = new Vehicle(main, livery, choices, police, liveryName, liveryChoices);
        }
        var trailers = new Dictionary<string, TrailerPreset>(StringComparer.Ordinal);
        if (root.TryGetProperty("trailers", out var trailerData))
            foreach (var t in trailerData.EnumerateObject())
            {
                bool hasRims = t.Value.TryGetProperty("rims", out var ownRims);
                var rims = hasRims ? RimsOf(ownRims) : Array.Empty<Rim>();
                var choices = new List<(string Name, Livery Livery, float Weight)>();
                if (t.Value.TryGetProperty("liveries", out var list))
                    foreach (var c in list.EnumerateArray())
                    {
                        string name = c.ValueKind == JsonValueKind.String ? c.GetString()! : c.GetProperty("livery").GetString()!;
                        float weight = c.ValueKind == JsonValueKind.Object && c.TryGetProperty("weight", out var w) ? w.GetSingle() : 1f;
                        var choice = liveries[name];
                        if (hasRims) choice = choice with { Rims = rims };
                        choices.Add((name, choice, weight));
                    }
                else if (t.Value.TryGetProperty("livery", out var one))
                {
                    string name = one.GetString()!;
                    var choice = liveries[name];
                    if (hasRims) choice = choice with { Rims = rims };
                    choices.Add((name, choice, 1f));
                }
                trailers[t.Name] = new TrailerPreset(choices, rims);
            }
        var imported = new Dictionary<string, Imported>(StringComparer.Ordinal);
        if (root.TryGetProperty("imported", out var made))
            foreach (var i in made.EnumerateObject().Where(o => o.Value.ValueKind == JsonValueKind.Object))
                imported[i.Name] = new Imported(i.Value.GetProperty("car").GetString()!, i.Value.GetProperty("standIn").GetString()!);
        var makes = new Dictionary<string, Make>(StringComparer.Ordinal);
        foreach (var m in root.GetProperty("makes").EnumerateObject())
        {
            var e = m.Value;
            var grille = e.GetProperty("grille");
            var trim = e.GetProperty("trim");
            var bumper = e.GetProperty("bumper");
            var emblem = e.GetProperty("emblem");
            string pattern = grille.GetProperty("pattern").GetString()!;
            GrillePattern grillePattern = pattern switch
            {
                "horizontal" => GrillePattern.Horizontal, "vertical" => GrillePattern.Vertical,
                "egg-crate" => GrillePattern.EggCrate, "fine-mesh" => GrillePattern.FineMesh,
                "split" => GrillePattern.Split, "slot" => GrillePattern.Slot,
                _ => throw new InvalidOperationException($"{m.Name} has grille pattern {pattern}"),
            };
            string style = e.GetProperty("wordmark").GetString()!;
            WordmarkStyle wordmark = style switch
            {
                "standard" => WordmarkStyle.Standard, "wide" => WordmarkStyle.Wide,
                "narrow" => WordmarkStyle.Narrow, "spaced" => WordmarkStyle.Spaced,
                _ => throw new InvalidOperationException($"{m.Name} has wordmark style {style}"),
            };
            makes[m.Name] = new Make(m.Name, e.GetProperty("group").GetString()!,
                e.GetProperty("classes").EnumerateArray().Select(c => c.GetString()!).ToList(),
                e.GetProperty("years")[0].GetInt32(), e.GetProperty("years")[1].GetInt32(),
                grillePattern, grille.GetProperty("bars").GetInt32(), grille.GetProperty("depth").GetSingle(),
                e.GetProperty("surround").GetString()!,
                trim.GetProperty("1980s").GetString()!, trim.GetProperty("1990s").GetString()!,
                bumper.GetProperty("1980s").GetString()!, bumper.GetProperty("1990s").GetString()!,
                emblem.GetProperty("shape").GetString()!, emblem.GetProperty("enamel").GetString()!,
                wordmark, e.GetProperty("ornament").GetBoolean());
        }
        var cabins = new Dictionary<string, CabinFigure>(StringComparer.Ordinal);
        var cabinOfBodies = new Dictionary<string, string>(StringComparer.Ordinal);
        var cabinOfImported = new Dictionary<string, ImportedCabin>(StringComparer.Ordinal);
        if (root.TryGetProperty("cabins", out var cabinData))
        {
            foreach (var c in cabinData.GetProperty("classes").EnumerateObject())
            {
                var e = c.Value;
                CabinRow Row(JsonElement r)
                {
                    var hp = r.GetProperty("hPoint");
                    var cushion = r.GetProperty("cushion");
                    var back = r.GetProperty("back");
                    return new CabinRow(hp[0].GetSingle(), hp[1].GetSingle(), r.GetProperty("kind").GetString()!,
                        Text(r, "kind1990s"), r.GetProperty("width").GetSingle(),
                        r.TryGetProperty("width1990s", out var width) ? width.GetSingle() : null,
                        cushion[0].GetSingle(), cushion[1].GetSingle(), back[0].GetSingle(), back[1].GetSingle(),
                        r.GetProperty("headRestraints").GetBoolean(),
                        r.TryGetProperty("headRestraints1990s", out var rest) ? rest.GetBoolean() : null,
                        r.GetProperty("splitBack").GetBoolean());
                }
                var dash = e.GetProperty("dash");
                var wheel = e.GetProperty("wheel");
                var centre = wheel.GetProperty("centre");
                var mirror = e.GetProperty("mirror");
                cabins[c.Name] = new CabinFigure(c.Name, e.GetProperty("about").GetString()!,
                    e.GetProperty("sources").EnumerateArray().Select(s => s.GetString()!).ToArray(),
                    Row(e.GetProperty("front")),
                    e.GetProperty("rear").ValueKind == JsonValueKind.Object ? Row(e.GetProperty("rear")) : null,
                    dash.GetProperty("top").GetSingle(), dash.GetProperty("depth").GetSingle(),
                    new WheelFigure(wheel.GetProperty("diameter").GetSingle(), wheel.GetProperty("rake").GetSingle(),
                        new Vector3(centre[0].GetSingle(), centre[1].GetSingle(), centre[2].GetSingle()),
                        wheel.GetProperty("spokes").GetInt32(),
                        wheel.TryGetProperty("spokes1990s", out var spokes) ? spokes.GetInt32() : null,
                        wheel.GetProperty("airbagPad").GetBoolean()),
                    new MirrorFigure(mirror.GetProperty("width").GetSingle(), mirror.GetProperty("height").GetSingle(),
                        mirror.GetProperty("drop").GetSingle(),
                        mirror.TryGetProperty("width1990s", out var mw) ? mw.GetSingle() : null,
                        mirror.TryGetProperty("height1990s", out var mh) ? mh.GetSingle() : null),
                    e.GetProperty("shifter").GetString()!, Text(e, "shifter1990s"),
                    e.GetProperty("parcelShelf").GetBoolean(), e.GetProperty("upholstery").GetString()!,
                    e.GetProperty("wheelFinish").GetString()!, e.GetProperty("pleats").GetBoolean(),
                    e.GetProperty("bolsters").GetBoolean(),
                    e.TryGetProperty("bolsters1990s", out var bol) ? bol.GetBoolean() : null);
            }
            foreach (var b in cabinData.GetProperty("forBodies").EnumerateObject())
                cabinOfBodies[b.Name] = b.Value.GetString()!;
            foreach (var i in cabinData.GetProperty("forImported").EnumerateObject())
                cabinOfImported[i.Name] = new ImportedCabin(i.Value.GetProperty("cabin").GetString()!,
                    i.Value.GetProperty("year").GetInt32(),
                    i.Value.TryGetProperty("rhd", out var rhd) && rhd.GetBoolean());
            foreach (var (body, cabin) in cabinOfBodies)
                if (bodies.TryGetValue(body, out var outline)) bodies[body] = outline with { Cabin = cabin };
        }
        string policeMake = root.TryGetProperty("policeMake", out var pm) ? pm.GetString()! : "";
        var trimRoot = root.GetProperty("cabinTrim");
        var trimColours = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        foreach (var c in trimRoot.GetProperty("colours").EnumerateObject())
        {
            var rgb = c.Value.GetProperty("color").EnumerateArray().Select(x => x.GetSingle()).ToArray();
            trimColours[c.Name] = new Vector3(rgb[0], rgb[1], rgb[2]);
        }
        var trimFinishes = new Dictionary<string, TrimFinish>(StringComparer.Ordinal);
        foreach (var f in trimRoot.GetProperty("finishes").EnumerateObject())
            trimFinishes[f.Name] = new TrimFinish(f.Value.GetProperty("surface").GetString()!,
                f.Value.GetProperty("roughness").GetSingle(), f.Value.GetProperty("about").GetString()!);
        var trimWeights = new Dictionary<string, IReadOnlyDictionary<string, float>>(StringComparer.Ordinal);
        foreach (var w in trimRoot.GetProperty("weights").EnumerateObject())
            trimWeights[w.Name] = w.Value.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetSingle(),
                                                                         StringComparer.Ordinal);
        var trimData = new CabinTrimData(trimRoot.GetProperty("about").GetString()!, trimColours, trimFinishes, trimWeights);
        return new Catalogue(bodies, paints, vehicles, imported, makes, policeMake, cabins, cabinOfBodies, cabinOfImported, trimData, trailers);

        Livery LiveryOf(JsonElement e)
        {
            var coats = e.GetProperty("coats").EnumerateObject()
                         .Select(c => (Enum.Parse<Slot>(c.Name), c.Value.GetString()!)).ToList();
            var popular = e.TryGetProperty("popular", out var p)
                ? p.EnumerateArray().Select(x => Enum.Parse<Slot>(x.GetString()!)).ToList()
                : new List<Slot>();
            IReadOnlyList<Rim> rims = e.TryGetProperty("rims", out var list) ? RimsOf(list)
                : e.TryGetProperty("rim", out var one) ? RimsOf(one) : Array.Empty<Rim>();
            return new Livery(coats, popular, rims);
        }

        // A rim, a list of them, or the name of a set; a rim listed with a share is listed that many times, so a
        // style can be made the commonest without another rule.
        IReadOnlyList<Rim> RimsOf(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.String) return rimSets[e.GetString()!];
            var made = new List<Rim>();
            foreach (var r in e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().ToArray() : new[] { e })
            {
                var rim = new Rim(Enum.Parse<RimKind>(r.GetProperty("kind").GetString()!), paints[r.GetProperty("paint").GetString()!],
                                  r.TryGetProperty("trim", out var t) ? paints[t.GetString()!] : null);
                for (int i = r.TryGetProperty("share", out var share) ? share.GetInt32() : 1; i > 0; i--) made.Add(rim);
            }
            return made;
        }

        static Vector2 Pair(JsonElement e) => new(e[0].GetSingle(), e[1].GetSingle());
        static Vector2[] Points(JsonElement e) => e.EnumerateArray().Select(Pair).ToArray();
        static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetString() : null;
    }
}
