using System.Reflection;
using System.Text.Json;

namespace OpenFPS.Sound;

// A card is one published measurement of one sound source, with the states it was measured in. It holds no gain:
// the check (docs/SOUND_FROM_PHYSICS.md section 3) compares what the model makes in the card's state with the
// card's level. The data is cards.json beside this file, embedded; this file reads it from a string, so the
// tests and the lab read the same cards (stage 1 of the plan).

/// <summary>What a card is a card of. The three sources of a vehicle, the vehicle as a whole, and its propulsion
/// (engine, intake and exhaust together, keyed on normalised rpm: RWTUV's table 6.7).</summary>
public enum CardKind { Tyre, Engine, Exhaust, Vehicle, Propulsion }

/// <summary>Whether the card's level is something the source does or something it must stay under.</summary>
public enum CardLevelKind
{
    /// <summary>A measured or modelled typical value: the model should match it within the tolerance.</summary>
    Typical,
    /// <summary>A limit: a ceiling, not a target. The model passes at or under it; being far under says nothing.</summary>
    Limit,
    /// <summary>No published value: the card names the state a value must be taken in, and the model is only reported.</summary>
    None,
}

/// <summary>Where a card's figures come from, and how much of the source was read.</summary>
public sealed record CardCitation(string Source, string Locator, string Read, string Note);

/// <summary>
/// One state of a source: a level, with how it was weighted and where it was taken, and the physical state the
/// source was in. A null number is a state the source does not give.
/// </summary>
public sealed record CardState(
    string Part,            // what the level is of: rolling, propulsion, total, gap (propulsion minus rolling), pipe, engine
    float? LevelDb,         // the level (or, for "gap", the difference), decibels
    float? RangeLowDb,      // the source's own range, when it gives one
    float? RangeHighDb,
    string Weighting,       // A, or Z for unweighted
    float DistanceM,        // metres from the source
    string Position,        // where: "abeam, hemisphere", "45 degrees to the outlet axis"
    float? SpeedKmh,
    float? RpmFraction,     // of rated rpm, for a stationary state
    string Load,            // steady cruise, wide open throttle, coast-by, none; low load or full load for a propulsion card
    string Surface,         // the ground a tyre rolls on, or ""
    float? NNorm = null,    // (n - idle) / (rated - idle): where in its rev range an engine was measured
    float? HeightM = null,  // the microphone's height, when the source gives one
    bool Reference = false); // printed beside the model but never judged: a fleet mean, not one vehicle

/// <summary>One card: a source kind, the vehicles it applies to by what they are, its states, and its citation.</summary>
public sealed record SoundCard(
    string Id,
    CardKind Kind,
    string Applies,         // the rule in words: the category or engine class, by mass, tyres, engine and fuel
    string Class,           // the key the preset resolution uses: cnossos-1, tyre-c1, pipe, engine and so on
    CardLevelKind LevelKind,
    CardCitation Citation,
    bool Borrowed,
    string BorrowedFrom,    // the card the figures are borrowed from, or why there is nothing to borrow
    int TopState,           // the state a driver of 1.0 reaches: an index into States
    IReadOnlyList<CardState> States);

/// <summary>The cards, read from cards.json.</summary>
public static class SoundCards
{
    private const string ResourceName = "OpenFPS.Sound.cards.json";
    private static IReadOnlyList<SoundCard>? _all;

    /// <summary>Every card in the embedded data.</summary>
    public static IReadOnlyList<SoundCard> All => _all ??= Parse(ReadEmbedded());

    /// <summary>The cards of one class, e.g. "cnossos-1".</summary>
    public static IEnumerable<SoundCard> OfClass(string cls) => All.Where(c => c.Class == cls);

    /// <summary>The card of a kind and class, or null when there is none.</summary>
    public static SoundCard? Find(CardKind kind, string cls) => All.FirstOrDefault(c => c.Kind == kind && c.Class == cls);

    private static string ReadEmbedded()
    {
        using var s = typeof(SoundCards).Assembly.GetManifestResourceStream(ResourceName)
                      ?? throw new InvalidOperationException($"{ResourceName} is not embedded");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    /// <summary>Reads the cards from JSON text. Throws on a card without an id, a kind, a citation or a state.</summary>
    public static IReadOnlyList<SoundCard> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<SoundCard>();
        foreach (var c in doc.RootElement.GetProperty("cards").EnumerateArray())
        {
            string id = Str(c, "id");
            var kind = Enum.Parse<CardKind>(Str(c, "kind"), ignoreCase: true);
            var levelKind = Enum.Parse<CardLevelKind>(Str(c, "levelKind"), ignoreCase: true);
            var cite = c.GetProperty("citation");
            var citation = new CardCitation(Str(cite, "source"), Str(cite, "locator"), Str(cite, "read"), OptStr(cite, "note"));
            var states = new List<CardState>();
            foreach (var s in c.GetProperty("states").EnumerateArray())
            {
                states.Add(new CardState(
                    Str(s, "part"), Num(s, "levelDb"), Num(s, "rangeLowDb"), Num(s, "rangeHighDb"),
                    Str(s, "weighting"), Num(s, "distanceM") ?? 1f, OptStr(s, "position"),
                    Num(s, "speedKmh"), Num(s, "rpmFraction"), OptStr(s, "load"), OptStr(s, "surface"),
                    Num(s, "nnorm"), Num(s, "heightM"), s.TryGetProperty("reference", out var rf) && rf.GetBoolean()));
            }
            if (states.Count == 0) throw new InvalidDataException($"card {id} has no states");
            list.Add(new SoundCard(id, kind, Str(c, "applies"), Str(c, "class"), levelKind, citation,
                c.TryGetProperty("borrowed", out var b) && b.GetBoolean(), OptStr(c, "borrowedFrom"),
                c.TryGetProperty("topState", out var t) ? t.GetInt32() : states.Count - 1, states));
        }
        return list;
    }

    private static string Str(JsonElement e, string name)
        => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String && p.GetString() is { Length: > 0 } s
            ? s : throw new InvalidDataException($"card data: \"{name}\" is missing or empty");

    private static string OptStr(JsonElement e, string name)
        => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : "";

    private static float? Num(JsonElement e, string name)
        => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetSingle() : null;
}

/// <summary>
/// What a vehicle is, for choosing its cards: read from its mass, tyres and engine, never from its name. The
/// categories are CNOSSOS-EU's (Directive 2015/996 Annex II): 1 light vehicles, 2 medium heavy vehicles and buses
/// with two axles, 3 heavy vehicles with three or more axles, 4 two-wheelers. A four-wheeler with an engine that
/// turns past what a road engine does is a racing car, which no road standard covers: it has no category.
/// </summary>
public readonly record struct VehicleClass(int Cnossos, string TyreClass, string Reason)
{
    /// <summary>Highest redline of an engine in a type-approved road vehicle's source data here: the
    /// fastest road engine in the presets turns 8200 rpm, a racing engine more than 9000.</summary>
    public const float RoadRedlineRpm = 9000f;

    /// <summary>Light vehicles' mass limit in CNOSSOS (and the EU's category M1/N1 line), kilograms.</summary>
    public const float LightMaxKg = 3500f;

    /// <summary>Mass above which a tyre is a truck tyre (C3) rather than a van tyre (C2), kilograms.</summary>
    public const float C3MinKg = 7500f;

    /// <summary>Mass above which a tyre is a van tyre (C2) rather than a car tyre (C1), kilograms.</summary>
    public const float C2MinKg = 2500f;

    public static VehicleClass Of(VehicleProfile v)
    {
        int tyres = v.TyreCount;
        float mass = v.MassKg;
        if (tyres <= 2) return new(4, "", $"{tyres} tyres: a two-wheeler (CNOSSOS category 4)");
        if (v.Engine.RedlineRpm > RoadRedlineRpm)
            return new(0, "", $"redline {v.Engine.RedlineRpm:F0} rpm is past a road engine's: a racing car, no road category");
        string tyreClass = mass > C3MinKg ? "tyre-c3" : mass > C2MinKg ? "tyre-c2" : "tyre-c1";
        if (mass <= LightMaxKg && tyres <= 4) return new(1, tyreClass, $"{mass:F0} kg on {tyres} tyres: light (category 1)");
        if (tyres <= 6) return new(2, tyreClass, $"{mass:F0} kg on {tyres} tyres: two axles, twin rear tyres (category 2)");
        return new(3, tyreClass, $"{mass:F0} kg on {tyres} tyres: three or more axles (category 3)");
    }

    /// <summary>
    /// A trailer as the cards see it: its own tyres are C3 truck tyres and its weight and axle count put it in
    /// the heavy vehicle's category, while the power unit that pulls it is the tractor's, so it has no engine,
    /// exhaust or propulsion card of its own.
    /// </summary>
    public static VehicleClass Of(TrailerProfile t)
    {
        int tyres = t.TyreCount;
        float mass = t.EmptyMassKg;
        return new(3, "tyre-c3", $"{mass:F0} kg on {tyres} tyres: a tandem dry van on C3 truck tyres, no engine of its own");
    }

    /// <summary>High performance in RWTUV's table 6.7: more than 140 kW and more than 70 kW per tonne.</summary>
    public const float HighPerfKw = 140f, HighPerfKwPerTonne = 70f;

    /// <summary>The displacement lines of the car classes, litres.</summary>
    public const float SmallLitres = 1.4f, MidLitres = 2f;

    /// <summary>A motorcycle's displacement line in table 6.7, litres (150 cm3).</summary>
    public const float SmallBikeLitres = 0.15f;

    /// <summary>The cabin length at which a body is a bus's, metres: a van's is under 5, a school bus's is 11.</summary>
    public const float BusCabinMetres = 6f;

    /// <summary>
    /// The RWTUV table 6.7 class of a road vehicle, by what it is: two tyres is a motorcycle (by displacement); more
    /// than six tyres is a trailer truck; a long cabin on six tyres is a bus, otherwise a rigid truck by mass; a
    /// four-wheeler is a car or, over the van-tyre mass line, a light duty vehicle, by fuel, displacement and for
    /// the big engines power (rated kilowatts, which the physics' torque curve gives: the sound may not name it, so
    /// the caller passes it from <c>EngineRating</c> in OpenFPS.Models). "propulsion-none" for a vehicle the table does not cover. The reason says how.
    /// </summary>
    public static (string Class, string Reason) PropulsionClass(VehicleProfile v, float ratedKilowatts)
    {
        var e = v.Engine;
        bool diesel = e.Fuel == FuelType.Diesel;
        string fuel = diesel ? "diesel" : "petrol";
        string litres = $"{e.DisplacementLitres:F1} L";
        if (v.TyreCount <= 2)
            return e.DisplacementLitres <= SmallBikeLitres
                ? ("rwtuv-moto-le150", $"two tyres, {litres}: a motorcycle of 150 cm3 or less")
                : ("rwtuv-moto-gt150", $"two tyres, {litres}: a motorcycle over 150 cm3");
        if (e.RedlineRpm > RoadRedlineRpm) return ("propulsion-none", $"redline {e.RedlineRpm:F0} rpm: no road class");
        float mass = v.MassKg;
        if (v.TyreCount > 6) return ("rwtuv-trailer", $"{v.TyreCount} tyres, {mass:F0} kg: three or more axles, a trailer truck");
        if (v.TyreCount > 4)
        {
            if (v.Body.CabinLengthM >= BusCabinMetres) return ("rwtuv-bus", $"{v.TyreCount} tyres, a {v.Body.CabinLengthM:F0} m cabin: a bus");
            return mass <= 7500f ? ("rwtuv-rigid-lt7.5", $"{v.TyreCount} tyres, {mass:F0} kg: a rigid truck up to 7.5 t")
                 : mass <= 14000f ? ("rwtuv-rigid-7.5-14", $"{v.TyreCount} tyres, {mass:F0} kg: a rigid truck of 7.5 to 14 t")
                 : ("rwtuv-rigid-14-28", $"{v.TyreCount} tyres, {mass:F0} kg: a rigid truck of 14 to 28 t");
        }
        if (mass > C2MinKg) return ($"rwtuv-ldv-{fuel}", $"{mass:F0} kg on 4 tyres, {fuel}: a light duty vehicle");
        if (e.DisplacementLitres < SmallLitres && !diesel) return ("rwtuv-car-petrol-lt1.4", $"{fuel}, {litres}: a car under 1.4 L");
        if (e.DisplacementLitres <= MidLitres)
            return diesel ? ("rwtuv-car-diesel-lt2", $"{fuel}, {litres}: a diesel car of 2 L or less")
                          : ("rwtuv-car-petrol-1.4-2", $"{fuel}, {litres}: a car of 1.4 to 2 L");
        float kw = ratedKilowatts;
        float perTonne = kw / (mass / 1000f);
        bool highPerf = kw > HighPerfKw && perTonne > HighPerfKwPerTonne;
        string cls = diesel ? (highPerf ? "rwtuv-car-diesel-gt2-hp" : "rwtuv-car-diesel-gt2")
                            : (highPerf ? "rwtuv-car-petrol-gt2-hp" : "rwtuv-car-petrol-gt2");
        return (cls, $"{fuel}, {litres}, {kw:F0} kW and {perTonne:F0} kW/t: a car over 2 L{(highPerf ? ", high performance" : "")}");
    }

    /// <summary>The class key of the vehicle's whole-vehicle card ("cnossos-1" and so on), or "" for none.</summary>
    public string VehicleCardClass => Cnossos is >= 1 and <= 4 ? $"cnossos-{Cnossos}" : "";
}
