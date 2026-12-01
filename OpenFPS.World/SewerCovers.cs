using System.Numerics;

namespace OpenFPS.Common;

/// <summary>
/// A sewer manhole's cover in a road, as a tyre meets it (docs/VEHICLE_PARTS.md stage 1): where its middle is,
/// how far across the iron is (cover and the frame's top ring), and how far it sits below the road round it.
/// Derived from the roads (SewerCovers), never declared.
/// </summary>
public sealed class RoadCover
{
    public Vector3 Position { get; set; }
    public float RadiusMetres { get; set; } = SewerCovers.RadiusMetres;
    public float SunkMetres { get; set; }
}

/// <summary>
/// Where a city's sewer covers are, from its roads and junctions alone. The sanitary sewer runs under the middle of
/// the street (Mt. Holly NC, Sunnyvale CA, Sioux Falls SD and Norfolk VA all put it on the centreline), and a
/// manhole stands at every junction, at each end of a line, and no more than 120 m apart between (Ten States
/// Standards, 400 ft for sewers of 15 inches or less, as Illinois, Iowa and Wisconsin adopt them). Each is set
/// flush to 13 mm below the surface (Connecticut DOT's permit specification, minus half an inch): where in that
/// range is the road's own, seeded by its id, so the same road has the same covers every time.
/// </summary>
public static class SewerCovers
{
    /// <summary>The most a line runs between two manholes, metres.</summary>
    public const float MaxSpacingMetres = 120f;
    /// <summary>The deepest a cover is set below the road, metres.</summary>
    public const float MaxSunkMetres = 0.013f;
    /// <summary>Half the iron a tyre meets: a 600 mm opening's cover in its frame, about 800 mm across the frame's
    /// top (EN 124 asks 600 mm for a person to climb through; the frame's ring is an assumption).</summary>
    public const float RadiusMetres = 0.4f;

    /// <summary>Every cover on these roads, one per place: a junction's is shared by the roads through it.</summary>
    public static List<RoadCover> Derive(IReadOnlyList<RoadData> roads, IReadOnlyList<JunctionData> junctions)
    {
        var covers = new List<RoadCover>();
        var taken = new List<Vector3>();
        bool Free(Vector3 p)
        {
            foreach (var q in taken)
                if (Vector2.Distance(new(p.X, p.Z), new(q.X, q.Z)) < 2f) return false;
            return true;
        }
        void Add(Vector3 p, string seed)
        {
            if (!Free(p)) return;
            taken.Add(p);
            covers.Add(new RoadCover { Position = p, SunkMetres = MaxSunkMetres * Unit(seed) });
        }

        // The junctions first, so a road's own stations are spaced from them.
        foreach (var j in junctions) Add(j.Position, j.Id);
        foreach (var road in roads)
        {
            var line = road.Centreline;
            if (line.Count < 2) continue;
            float length = RoadNetwork.Length(line);
            // The stations this road already has: its ends, and every junction on its centreline.
            var stations = new List<float> { 0f, length };
            foreach (var j in junctions)
            {
                var (along, off) = RoadNetwork.Project(line, j.Position);
                if (off < road.WidthMetres * 0.5f) stations.Add(along);
            }
            stations.Sort();
            for (int s = 0; s < stations.Count; s++)
            {
                if (s > 0)
                {
                    // A run longer than the spacing is split evenly.
                    float from = stations[s - 1], gap = stations[s] - from;
                    int pieces = (int)MathF.Ceiling(gap / MaxSpacingMetres - 1e-4f);
                    for (int k = 1; k < pieces; k++)
                        Add(RoadNetwork.PointAt(line, from + gap * k / pieces), $"{road.Id}:{s}:{k}");
                }
                Add(RoadNetwork.PointAt(line, stations[s]), $"{road.Id}:{s}");
            }
        }
        return covers;
    }

    /// <summary>A number from 0 to 1 fixed by <paramref name="seed"/> (FNV-1a): never string.GetHashCode, which
    /// differs from one run to the next.</summary>
    internal static float Unit(string seed)
    {
        uint h = 2166136261u;
        foreach (char c in seed) { h ^= c; h *= 16777619u; }
        return (h >> 8) / 16777216f;
    }
}
