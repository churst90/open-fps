using System.Collections.Generic;
using System.Numerics;
using OpenFPS.Physics;

namespace OpenFPS.Sound;

/// <summary>
/// One trailer as the sound hears it (docs/TRAILER.md section 4): its geometry, tyres, two dual axles and
/// its empty box body, with no engine, gearbox, horn, cabin or air of its own.
/// </summary>
public sealed record TrailerProfile
{
    /// <summary>The spoken name of the trailer.</summary>
    public required string Name { get; init; }
    /// <summary>The spoken description when the trailer is examined.</summary>
    public required string Description { get; init; }

    public float LengthMetres => TrailerGeometry.BodyLengthMetres;
    public float WidthMetres => TrailerGeometry.BodyWidthMetres;
    public float HeightMetres => TrailerGeometry.BodyHeightMetres;
    public float EmptyMassKg => TrailerGeometry.EmptyMassKg;

    /// <summary>The tyres as the sound hears them; their mechanics are the trailer's mechanics' too.</summary>
    public TyreProfile Tyres { get; init; } = TyreProfile.TruckOnAsphalt;
    /// <summary>The empty box's body resonator (docs/TRAILER.md stage 5).</summary>
    public TrailerBodySpec Body { get; init; } = TrailerBodySpec.DryVan48;
    /// <summary>The service chambers' quick-release port, rendered by the trailer's own voice at its tandem
    /// (docs/TRAILER.md section 4 and stage 6); the tractor keeps the reservoir and its own ports.</summary>
    public AirPortSpec ServiceReleasePort { get; init; } = AirSystemSpec.TrailerServiceRelease;
    /// <summary>The jet trim the air law gives a tractor's ports; the service chamber keeps the same law.</summary>
    public float AirJetTrimDb { get; init; } = -15f;
    /// <summary>Where the service release is in the trailer's own frame (x right, y up, z forward from the
    /// body centre on the road), derived from the port's actual tandem placement.</summary>
    public Vector3 ServiceReleaseLocal
        => new(ServiceReleasePort.LateralMetres, ServiceReleasePort.HeightMetres,
               TrailerGeometry.NoseZ - ServiceReleasePort.AlongMetres);
    /// <summary>The two sliding tandem axles, both on 295/75R22.5 duals from TrailerGeometry.</summary>
    public IReadOnlyList<AxleSpec> Axles { get; init; } = DefaultAxles;
    /// <summary>How many tyres are on the road: two tandem axles, four dual wheel positions, eight tyres.</summary>
    public int TyreCount { get; init; } = TrailerGeometry.TyreCount;

    /// <summary>
    /// The level the ModelKindTable row resolves, dB SPL at a metre: the tyres' 85 dB reference plus
    /// 10 log10(TyreCount), the law the vehicles' rolling-tyre power uses (EngineProcessor).
    /// </summary>
    public float SourceLevelDb => Tyres.ReferenceDb + 10f * MathF.Log10(Math.Max(1, TyreCount));
    /// <summary>The size that radiates, metres: the body's length, as a bus's length is its size.</summary>
    public float ExtentMetres { get; init; } = TrailerGeometry.BodyLengthMetres;

    private static readonly AxleSpec[] DefaultAxles =
    {
        new() { Z = TrailerGeometry.TandemAxleForwardZ, TrackMetres = TrailerGeometry.WheelTrackMetres,
                Tyre = TrailerGeometry.Tyre, TyresPerWheel = 2 },
        new() { Z = TrailerGeometry.TandemAxleRearZ, TrackMetres = TrailerGeometry.WheelTrackMetres,
                Tyre = TrailerGeometry.Tyre, TyresPerWheel = 2 },
    };

    /// <summary>The 48 ft, 102 in, 13 ft 6 in dry van, empty.</summary>
    public static TrailerProfile DryVan48 => new() { Name = "48 ft dry van", Description = "a 48 ft dry van trailer" };

    /// <summary>Every trailer preset by key, so a map or attach request can say "dry_van_48".</summary>
    public static IReadOnlyDictionary<string, Func<TrailerProfile>> Presets { get; } =
        new Dictionary<string, Func<TrailerProfile>>(StringComparer.OrdinalIgnoreCase)
        {
            ["dry_van_48"] = () => DryVan48,
        };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, TrailerProfile> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A trailer profile by name, built once; unknown keys throw as VehicleProfile.ByName does.</summary>
    public static TrailerProfile ByName(string key)
        => Cache.GetOrAdd(key, static k => Presets.TryGetValue(k, out var make) ? make()
             : throw new ArgumentException($"No trailer profile '{k}'. Known: {string.Join(", ", Presets.Keys)}"));

    /// <summary>Whether a trailer profile key names a known trailer.</summary>
    public static bool Knows(string key) => Presets.ContainsKey(key);
}
