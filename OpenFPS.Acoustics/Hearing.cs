using System.Numerics;

namespace OpenFPS.Acoustics;

/// <summary>
/// The source's own level, dB SPL per band at <paramref name="ReferenceMetres"/> from it: a shot's, a
/// scream's, a horn's. The host declares it (open-fps: a <c>TransientSound.LevelDb</c>, peak at one metre);
/// the library does not know what made the sound.
/// </summary>
public readonly record struct SourceLevel(float LowDb, float MidDb, float HighDb, float ReferenceMetres = 1f);

/// <summary>
/// What reaches one ear: dB SPL per band, how blocked the path was (0 clear to 1), and where it seemed to
/// come from (the opening or edge the sound arrived by, at the source's distance).
/// </summary>
public readonly record struct Heard(float LowDb, float MidDb, float HighDb, float Occlusion, Vector3 From);

/// <summary>
/// How loud a source is at a person's ear, by the same path the player's ears use: through the walls
/// (<see cref="WallTransmission"/>), by the openings (<see cref="OpeningRoutes"/>), over what bends it
/// (<see cref="Diffraction"/>), the spreading from the source's reference distance, and the air
/// (<see cref="AirAbsorption"/>). One per world, read-only over it, so a server may ask it from its own
/// threads; no statics, no environment reads and no clock, and it never runs where the client places sounds.
/// </summary>
/// <remarks>
/// A person's own threshold and attention are the host's, not this answer's: this is a physical level before
/// anything the player's hearing does, so <see cref="Loudness"/>'s compression is not in it.
/// </remarks>
public sealed class Hearing
{
    private readonly IAcousticWorld _world;
    private readonly OpeningRoutes? _routes;

    /// <summary>The world as it stands when the hearing is made: its graph is rebuilt by making a new one
    /// when the geometry changes (the host decides when).</summary>
    public Hearing(IAcousticWorld world)
    {
        _world = world;
        // The graph's build asks the place by boxes alone: it is making the openings it would ask. Where the
        // host has the static solids as triangles, the openings come from those, as the client's do.
        _routes = world.Geometry != null
            ? OpeningGraph.Build(world, world.Geometry, p => AcousticRays.RegionAt(world, p), new OpeningRoutes.TileCache())
            : OpeningGraph.Build(world, AcousticBoxes.FromWorld(world), p => AcousticRays.RegionAt(world, p),
                                 world.TerrainSolids());
    }

    /// <summary>How loud <paramref name="source"/> is at one ear.</summary>
    public Heard At(int sourceId, Vector3 source, SourceLevel level, Vector3 ear)
    {
        // The source's own body is left out of every ray, as the beacon's is, so a shot is not blocked by
        // the shooter. The ear's body is no id here: a person's box is not what stands between them and a sound.
        int ignore = sourceId != AcousticConstants.GlobalRegionId ? sourceId : -1;
        var answer = MainPath.Calculate(_world, ear, source, ignore, -1, _routes,
            p => Regions.At(_world, _routes, p), SpeedOfSound(_world), levers: null);
        return Convert(level, answer, Vector3.Distance(ear, source));
    }

    /// <summary>
    /// How loud <paramref name="source"/> is at every ear. The graph is the one made with this hearing, and
    /// the source's place in it is worked out once for all of them, which is what keeps a few dozen
    /// listeners cheap.
    /// </summary>
    public void At(int sourceId, Vector3 source, SourceLevel level, ReadOnlySpan<Vector3> ears, Span<Heard> into)
    {
        if (into.Length < ears.Length) throw new ArgumentException("not room for every ear", nameof(into));
        int ignore = sourceId != AcousticConstants.GlobalRegionId ? sourceId : -1;
        int sourceRegion = _routes != null ? Regions.At(_world, _routes, source) : AcousticConstants.GlobalRegionId;
        int sourceRoom = _routes != null ? Regions.At(_world, _routes, source + new Vector3(0f, 0.5f, 0f))
                                        : AcousticConstants.GlobalRegionId;
        // The source's half of every route, once: the same tree out of its place and the same ways it
        // reaches the outdoors for every ear.
        var side = _routes?.SourceAt(source, sourceRegion);
        float speed = SpeedOfSound(_world);
        for (int i = 0; i < ears.Length; i++)
        {
            var ear = ears[i];
            var answer = MainPath.Calculate(_world, ear, source, ignore, -1, _routes, p => Regions.At(_world, _routes, p),
                speed, levers: null, side, sourceRegion, sourceRoom);
            into[i] = Convert(level, answer, Vector3.Distance(ear, source));
        }
    }

    /// <summary>
    /// The level at the ear from the path's amplitude gains (relative to the free field at the straight-line
    /// distance), the air's loss (positive), and the room's pressure lift. The spreading stops at the
    /// source's reference distance: inside it the source is what it is, not louder than it declared.
    /// </summary>
    private static Heard Convert(in SourceLevel level, in MainPath.Answer path, float distance)
    {
        float reference = level.ReferenceMetres > 0.01f ? level.ReferenceMetres : 1f;
        float spread = distance > reference ? 20f * MathF.Log10(distance / reference) : 0f;
        float room = path.RoomGain > 0.01f ? 20f * MathF.Log10(path.RoomGain) : 0f;
        return new Heard(
            level.LowDb - spread + 20f * MathF.Log10(MathF.Max(1e-5f, path.GainLow)) - path.AirLowDb + room,
            level.MidDb - spread + 20f * MathF.Log10(MathF.Max(1e-5f, path.GainMid)) - path.AirMidDb + room,
            level.HighDb - spread + 20f * MathF.Log10(MathF.Max(1e-5f, path.GainHigh)) - path.AirHighDb + room,
            path.Occlusion, path.ApparentPosition);
    }

    /// <summary>The air's speed from the world's own air, never a clock or an environment variable.</summary>
    private static float SpeedOfSound(IAcousticWorld world)
        => new OpenFPS.Materials.Air(Math.Clamp(world.Air.Celsius, -60f, 60f),
                                     OpenFPS.Materials.Air.Reference.PressureMb).SpeedOfSound;
}
