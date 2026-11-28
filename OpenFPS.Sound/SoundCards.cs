using System.Reflection;
using System.Text.Json;

namespace OpenFPS.Sound;

// A card is one published measurement of one sound source, with the states it was measured in. It holds no gain:
// the check (docs/SOUND_FROM_PHYSICS.md section 3) compares what the model makes in the card's state with the
// card's level. The data is cards.json beside this file, embedded; this file reads it from a string, so the
// tests and the lab read the same cards (stage 1 of the plan).

/// <summary>What a card is a card of. The three sources of a vehicle, and the vehicle as a whole.</summary>
public enum CardKind { Tyre, Engine, Exhaust, Vehicle }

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
    string Load,            // steady cruise, wide open throttle, coast-by, none
    string Surface);        // the ground a tyre rolls on, or ""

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
                    Num(s, "speedKmh"), Num(s, "rpmFraction"), OptStr(s, "load"), OptStr(s, "surface")));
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

    /// <summary>The class key of the vehicle's whole-vehicle card ("cnossos-1" and so on), or "" for none.</summary>
    public string VehicleCardClass => Cnossos is >= 1 and <= 4 ? $"cnossos-{Cnossos}" : "";
}
