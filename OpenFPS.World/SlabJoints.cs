using System.Numerics;

namespace OpenFPS.Common;

/// <summary>
/// A transverse joint between two concrete slabs, as a wheel meets it (docs/VEHICLE_PARTS.md stage 1): where it
/// crosses the centreline, the road's own direction there, how far across it reaches, its sealant's slot, and strip by strip across the road the rise a wheel going the road's way meets. Derived
/// from the roads (SlabJoints), never declared.
/// </summary>
public sealed class RoadJoint
{
    public Vector3 Position { get; set; }
    /// <summary>A unit vector along the road here, in the ground plane: the way its centreline runs.</summary>
    public Vector3 Ahead { get; set; } = Vector3.UnitZ;
    public float HalfWidthMetres { get; set; }
    /// <summary>The sealant reservoir's width along the road, and how far below the surface its sealant sits, metres.</summary>
    public float SlotMetres { get; set; } = SlabJoints.WidthMetres;
    public float RecessMetres { get; set; }
    /// <summary>The far slab's height over the near one, going <see cref="Ahead"/>, metres, one per
    /// <see cref="SlabJoints.StripMetres"/> from the left kerb: positive is a step up.</summary>
    public List<float> Rises { get; set; } = new();
}

/// <summary>
/// Where a concrete road's joints are and how far each has faulted, from its roads alone. A jointed slab road is
/// sawn across every 4.6 m (15 ft, FHWA Technical Advisory T 5040.30), each cut widened to a reservoir 13 mm across
/// (FHWA-HIF-18-019's worked example for the 6 mm a joint opens) with hot-poured sealant 3 to 6 mm below the
/// surface (the same brief). Faulting is the slabs settling unevenly under traffic, measured in the traffic's
/// direction, positive where the slab a wheel leaves is higher: on three town streets in Rockdale, Texas (TxDOT
/// report 0-7060-1, Tables 3.2 to 3.4, 33 joints read at 13 points across each) it averaged 0.31 mm, the joints'
/// own averages spread by 0.49 mm and the points across one joint by 0.74 mm, so a third of the readings were
/// steps up. Each joint in each lane takes its average from the first spread and each strip its reading from the
/// second, seeded by the road's id, so the same road has the same joints every time.
/// </summary>
public static class SlabJoints
{
    /// <summary>Slab length, joint to joint, metres.</summary>
    public const float SpacingMetres = 4.6f;
    /// <summary>The sealant reservoir's width, metres.</summary>
    public const float WidthMetres = 0.013f;
    /// <summary>How far below the surface hot-poured sealant is set, metres.</summary>
    public const float MinRecessMetres = 0.003f, MaxRecessMetres = 0.006f;
    /// <summary>The Rockdale survey's faulting: its mean, the spread of the joints' own means, and the spread of
    /// the points across one joint, metres.</summary>
    public const float MeanFaultMetres = 0.00031f, JointSpreadMetres = 0.00049f, AcrossSpreadMetres = 0.00074f;
    /// <summary>The survey read a joint at 13 points across a 3.96 m lane: this far apart.</summary>
    public const float StripMetres = 3.96f / 12f;
    /// <summary>The material a road's record names for slabs (RoadSurfaces).</summary>
    public const string Concrete = "Concrete";

    /// <summary>Every joint on these roads' concrete stretches; a stretch's ends meet another surface and are not
    /// slab joints.</summary>
    public static List<RoadJoint> Derive(IReadOnlyList<RoadData> roads)
    {
        var joints = new List<RoadJoint>();
        foreach (var road in roads)
        {
            var line = road.Centreline;
            if (line.Count < 2) continue;
            foreach (var span in road.Surfaces)
            {
                if (span.Material != Concrete) continue;
                int k = 0;
                for (float along = span.FromMetres + SpacingMetres; along < span.ToMetres - 0.5f * SpacingMetres; along += SpacingMetres, k++)
                    joints.Add(Joint(road, along, $"{road.Id}:{span.FromMetres:F1}:{k}"));
            }
        }
        return joints;
    }

    private static RoadJoint Joint(RoadData road, float along, string seed)
    {
        var line = road.Centreline;
        var at = RoadNetwork.PointAt(line, along);
        var ahead = RoadNetwork.PointAt(line, along + 0.5f) - RoadNetwork.PointAt(line, along - 0.5f);
        ahead = Vector3.Normalize(new Vector3(ahead.X, 0f, ahead.Z));
        float half = road.WidthMetres * 0.5f;
        int strips = Math.Max(1, (int)MathF.Ceiling(road.WidthMetres / StripMetres));
        var joint = new RoadJoint
        {
            Position = at, Ahead = ahead, HalfWidthMetres = half,
            RecessMetres = MinRecessMetres + (MaxRecessMetres - MinRecessMetres) * Uniform(seed + ":recess"),
        };
        // Each lane faults its own way: its slabs are loaded by its own traffic.
        var means = new float[Math.Max(1, road.Lanes.Count)];
        for (int l = 0; l < means.Length; l++)
            means[l] = MeanFaultMetres + JointSpreadMetres * Normal($"{seed}:lane{l}");
        for (int s = 0; s < strips; s++)
        {
            float offset = -half + (s + 0.5f) * road.WidthMetres / strips;
            int lane = 0, direction = 1;
            float best = float.PositiveInfinity;
            for (int l = 0; l < road.Lanes.Count; l++)
            {
                float d = MathF.Abs(road.Lanes[l].OffsetMetres - offset);
                if (d < best) { best = d; lane = l; direction = road.Lanes[l].Direction; }
            }
            float fault = means[lane] + AcrossSpreadMetres * Normal($"{seed}:{s}");
            // A fault is the near slab standing higher in the lane's direction: going the road's way that is a
            // step down for its own lane and a step up for a lane the other way.
            joint.Rises.Add(MathF.Round(-direction * fault, 5));
        }
        return joint;
    }

    /// <summary>A standard normal number fixed by <paramref name="seed"/> (Box and Muller).</summary>
    internal static float Normal(string seed)
    {
        float u = 1f - Uniform(seed + ":u"), v = Uniform(seed + ":v");
        return MathF.Sqrt(-2f * MathF.Log(u)) * MathF.Cos(MathF.Tau * v);
    }

    /// <summary>A number in [0, 1) fixed by <paramref name="seed"/>: FNV-1a, then MurmurHash3's finaliser, without
    /// which seeds that differ only in their last character land close together and Box and Muller is skewed.</summary>
    internal static float Uniform(string seed)
    {
        uint h = 2166136261u;
        foreach (char c in seed) { h ^= c; h *= 16777619u; }
        h ^= h >> 16; h *= 0x85ebca6bu; h ^= h >> 13; h *= 0xc2b2ae35u; h ^= h >> 16;
        return (h >> 8) / 16777216f;
    }
}
