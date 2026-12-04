using System.Numerics;

namespace OpenFPS.Acoustics;

/// <summary>
/// The place a point is in, for sound: the smallest box that holds it, and in a doorway between two rooms,
/// the room on its side, never the outdoors. The path's region and the openings' sides are both this
/// answer, so the server's hearing and the client's voices put a point in the same place.
/// </summary>
public static class Regions
{
    /// <summary>The place a point is in, as the graph's own rooms see it (null: the boxes alone).</summary>
    public static int At(IAcousticWorld world, OpeningRoutes? routes, Vector3 position)
    {
        int region = AcousticRays.RegionAt(world, position);
        if (region != AcousticConstants.GlobalRegionId) return region;
        return routes != null && RoomInOpening(routes, position, p => AcousticRays.RegionAt(world, p), out int room) ? room : region;
    }

    /// <summary>
    /// The room a point standing in an opening belongs to: the place on its side of the opening's middle,
    /// found by asking <paramref name="boxAt"/> (the place by boxes alone) just past the face on the point's
    /// side, since an opening's normal points at neither room. False in no opening, or on the open-air
    /// side of one to the outdoors.
    /// </summary>
    /// <remarks>
    /// A doorway, the wall's own thickness, is in no box, so by box alone it is the outdoors: every
    /// crossing let the city and the outdoor reverberation in for a step (Cody, 2026-10-03; the outdoor bus
    /// went from 1 % to 100 % in a stairwell's doorway). Here and not in OpenFPS.Common's files: those are
    /// the build hash a login is checked by.
    /// </remarks>
    public static bool RoomInOpening(OpeningRoutes routes, Vector3 point, Func<Vector3, int> boxAt, out int region)
    {
        region = AcousticConstants.GlobalRegionId;
        foreach (var o in routes.Openings)
        {
            if (o.NodeA == o.NodeB) continue;
            Vector3 d = point - o.Centre;
            float depth = Vector3.Dot(d, o.Normal);
            if (MathF.Abs(depth) > o.HalfDepth + InOpeningSlack
                || MathF.Abs(Vector3.Dot(d, o.Across)) > o.HalfWidth + InOpeningSlack
                || MathF.Abs(Vector3.Dot(d, o.Up)) > o.HalfHeight + InOpeningSlack) continue;
            Vector3 beyond = point + o.Normal * ((depth >= 0f ? 1f : -1f) * (o.HalfDepth + InOpeningSlack + 0.2f) - depth);
            int side = boxAt(beyond);
            if (side != o.RegionA && side != o.RegionB) continue;
            if (routes.NodeOf(side) == OpeningRoutes.Outside) return false;
            region = side;
            return true;
        }
        return false;
    }

    /// <summary>Metres past its faces a point still counts as in an opening: a box and the wall beside it
    /// rarely meet to the centimetre.</summary>
    private const float InOpeningSlack = 0.15f;
}
