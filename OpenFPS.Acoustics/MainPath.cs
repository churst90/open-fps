using System.Numerics;

namespace OpenFPS.Acoustics;

/// <summary>
/// The hand-rolled path from a source to an ear: through the walls and over what bends it
/// (<see cref="AcousticRays"/>), by the openings (<see cref="OpeningRoutes"/>), the air's loss
/// (<see cref="AirAbsorption"/>), and the lift a small room gives. The client's voices and the server's
/// hearing both read this one answer, so a person hears the sound the player's ears would.
/// </summary>
public static class MainPath
{
    /// <summary>What the path does to the sound: the broadband occlusion, where it seems to come from, and
    /// per band the amplitude gains, the air's loss and the room's lift.</summary>
    public readonly record struct Answer(float Occlusion, Vector3 ApparentPosition, float EffectiveDistance,
                                         float GainLow, float GainMid, float GainHigh, float TransmissionBleed,
                                         int RegionId, float RoomGain, float AirLowDb, float AirMidDb, float AirHighDb);

    /// <summary>
    /// The path from <paramref name="sourcePos"/> to <paramref name="listenerPos"/> through
    /// <paramref name="routes"/> (null: the boxes alone), leaving out the two bodies that must not block
    /// themselves (<paramref name="ignoreA"/>, <paramref name="ignoreB"/>; -1 for none).
    /// <paramref name="regionAt"/> answers the place a point is in, as the graph's own rooms see it.
    /// </summary>
    public static Answer Calculate(IAcousticWorld world, Vector3 listenerPos, Vector3 sourcePos, int ignoreA, int ignoreB,
                                   OpeningRoutes? routes, Func<Vector3, int> regionAt, float speedOfSound,
                                   AcousticsLevers? levers = null, OpeningRoutes.SourceSide? sourceSide = null,
                                   int sourceRegion = -1, int sourceRoomRegion = -1)
    {
        AcousticRays.MultiPointOcclusion(world, listenerPos, sourcePos, out float directOcclusion, out float directBleed,
                                         out float eqL, out float eqM, out float eqH, ignoreA, ignoreB, levers);

        float directDist = Vector3.Distance(listenerPos, sourcePos);
        Vector3 apparentPos = sourcePos;
        // Through the walls: the band gains themselves (AcousticRays, WallTransmission).
        float gainL = eqL, gainM = eqM, gainH = eqH;
        int listenerRegionId = regionAt(listenerPos);

        // The tracer sees boxes only, so a line through a hill passed for nothing. The earth passes nothing:
        // what comes is over the ground's profile and what stands on it, heard from the top it bends over,
        // as the simulator's path has it (OpeningRoutes.OverTheGround).
        if (routes != null && routes.OverTheGround(sourcePos, listenerPos, speedOfSound, out var over, out var top, out bool overFound))
        {
            gainL = over.X; gainM = over.Y; gainH = over.Z;
            directOcclusion = 1f;
            Vector3 toTop = top - listenerPos;
            if (overFound && toTop.LengthSquared() > 1e-6f) apparentPos = listenerPos + Vector3.Normalize(toTop) * directDist;
        }

        // ...and by the openings, where those deliver more (OpeningRoutes): the same rule, and the same
        // graph, as the simulator's path.
        if (routes != null
            && (sourceSide != null
                ? routes.Route(sourceSide, listenerPos, listenerRegionId, out var route)
                : routes.Route(sourcePos, sourceRegion >= 0 ? sourceRegion : regionAt(sourcePos), listenerPos,
                               listenerRegionId, out route)))
        {
            var g = OpeningRoutes.Better(new Vector3(gainL, gainM, gainH), route, out bool routeWins);
            gainL = g.X; gainM = g.Y; gainH = g.Z;
            // Heard from the opening it arrives through, at the source's own distance: the level has
            // already paid for the longer way round.
            Vector3 toOpening = route.Apparent - listenerPos;
            if (routeWins && toOpening.LengthSquared() > 1e-6f)
                apparentPos = listenerPos + Vector3.Normalize(toOpening) * directDist;
        }

        // What the air took, per band (ISO 9613-1): the same law the Steam Audio path uses.
        var weather = world.Air;
        var air = AirAbsorption.LossDb(directDist, weather.Humidity, weather.Celsius,
                                       weather.PressureMillibars, weather.AbsorptionMultiplier);

        int regionId = sourceRoomRegion >= 0 ? sourceRoomRegion : regionAt(sourcePos + new Vector3(0, 0.5f, 0));
        float roomGain = 1.0f;
        // The small-room lift is pressure building up between surfaces: no surfaces, no lift (an
        // infield-sized region read as a room took 6 dB off every car on the map).
        if (world.Rooms != null && world.Rooms.Regions.TryGetValue(regionId, out var region)
            && RoomAcoustics.IsEnclosure(region))
        {
            float volume = RoomAcoustics.Volume(region);   // its flood's air where it flooded
            roomGain = Math.Clamp(1000.0f / Math.Max(50.0f, volume), 0.5f, 4.0f);
            if (region.IsIndoor && listenerRegionId == regionId) roomGain *= 1.25f;
        }

        // The mixer takes each band's gain as the whole of what the path does to it, applied once. The
        // broadband occlusion is read off them, for whatever ranks voices by it.
        float occlusion = Math.Min(Math.Min(directOcclusion, 1f - MathF.Max(gainL, MathF.Max(gainM, gainH))),
                                   AcousticConstants.OcclusionCap);
        return new Answer(occlusion, apparentPos, directDist, gainL, gainM, gainH, directBleed,
                          regionId, roomGain, air.Low, air.Mid, air.High);
    }
}
