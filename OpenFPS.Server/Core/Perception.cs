using System.Numerics;
using Arch.Core;
using OpenFPS.Acoustics;
using OpenFPS.Common.Components;
using OpenFPS.Models;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;

namespace OpenFPS.Server.Core;

/// <summary>
/// What one player can perceive: a sound crosses the world by the library's level and falling law and
/// is cut by the walls in <see cref="ServerHearing"/>; a silent thing is judged by sight distance.
/// Sounds are put in cells by their own reach so a player asks only about cells that could reach them.
/// </summary>
public static class Perception
{
    /// <summary>Cell side for the per-map reach grid, metres.</summary>
    public const float CellMetres = 50f;

    /// <summary>
    /// The level at the ear below which a player does not notice a sound: the normal voice at the edge of
    /// the walkers' hearing (<see cref="PedestrianSpeech.HeardMetres"/>, about 30 dB SPL), which the speech
    /// code already uses as the street's background. Derived, not a new number: 62.35 dB at 1 m spread to 40 m.
    /// </summary>
    public static readonly float AudibleDb = Speech.NormalDb - 20f * MathF.Log10(PedestrianSpeech.HeardMetres);

    /// <summary>The physical level of a transient at its source, peak at one metre; a recorded speech line
    /// declares its buffer's full scale instead, so its RMS is that headroom less.</summary>
    public static float LevelOf(TransientSound sound)
        => Speech.TryParseKey(sound.SynthKey, out _)
            ? sound.LevelDb + Sound.Hearing.ReferenceVoice.BufferRmsDbfs
            : sound.LevelDb;

    /// <summary>How far a source of <paramref name="levelDb"/> carries in the open, capped as the library
    /// caps audible ranges (a jet's kilometres, a normal voice's 40 m).</summary>
    public static float ReachOf(float levelDb)
        => MathF.Min(MapManager.MaxEarshotRange, MathF.Pow(10f, (levelDb - AudibleDb) / 20f));

    /// <summary>Whether a source at <paramref name="source"/> is heard at <paramref name="ear"/>: free-field
    /// distance first, then the walled path when a hearing graph is ready.</summary>
    public static bool Audible(Hearing? hearing, int sourceId, Vector3 source, float levelDb, Vector3 ear, float distance)
    {
        if (distance > ReachOf(levelDb)) return false;
        if (hearing == null) return Loudness.SplAt(levelDb, distance) >= AudibleDb;
        var heard = hearing.At(sourceId, source, new SourceLevel(levelDb, levelDb, levelDb), ear);
        return MathF.Max(heard.LowDb, MathF.Max(heard.MidDb, heard.HighDb)) >= AudibleDb;
    }

    /// <summary>Whether an entity's own sound reaches <paramref name="ear"/> beyond sight distance; within
    /// sight distance the entity is sent anyway because it is visible.</summary>
    public static bool EmitterAudible(Hearing? hearing, int sourceId, Vector3 source, float soundReach, Vector3 ear, float distance)
    {
        if (distance <= Sight.RangeMetres) return true;
        if (distance > soundReach || soundReach <= 0f) return false;
        if (hearing == null) return true;
        float level = AudibleDb + 20f * MathF.Log10(MathF.Max(1f, soundReach));
        var heard = hearing.At(sourceId, source, new SourceLevel(level, level, level), ear);
        return MathF.Max(heard.LowDb, MathF.Max(heard.MidDb, heard.HighDb)) >= AudibleDb;
    }

    /// <summary>The distance an entity is sent to: sight distance, or its sounding emitter's range if
    /// farther. A silent thing (no sound id, a non-running synth or a one-shot waiting to fire) is sent to
    /// sight distance only.</summary>
    public static float EntityReach(World world, Entity e, out float soundReach)
    {
        soundReach = 0f;
        if (world.Has<SoundEmitterComponent>(e))
        {
            var em = world.Get<SoundEmitterComponent>(e);
            if (!string.IsNullOrEmpty(em.SoundId) && em.RunsOnItsOwn() && em.SynthRunning && em.Range > 0f)
                soundReach = MathF.Min(em.Range, MapManager.MaxEarshotRange);
        }
        return MathF.Max(Sight.RangeMetres, soundReach);
    }

    /// <summary>The physical normal voice's reach for voice chat, the 40 m a normal voice is made out.</summary>
    public static readonly float VoiceReach = ReachOf(Speech.NormalDb);

    /// <summary>Whether one player's voice chat reaches another player's ear, at the normal voice's level
    /// and cut by the walls in <see cref="ServerHearing"/>.</summary>
    public static bool VoiceAudible(Hearing? hearing, int sourceId, Vector3 sourceEar, Vector3 listenerEar)
    {
        float distance = Vector3.Distance(sourceEar, listenerEar);
        return Audible(hearing, sourceId, sourceEar, Speech.NormalDb, listenerEar, distance);
    }
}

/// <summary>One map's cells of what the broadcast can send, each cell holding the widest reach of the
/// things in it so a player skips a whole cell that cannot reach them.</summary>
internal sealed class PerceptionGrid
{
    public readonly record struct Item(Entity Entity, bool Dynamic, bool Dirty, float SoundReach, Vector3 Position);

    internal sealed class Cell(int x, int z)
    {
        public readonly int X = x, Z = z;
        public readonly List<Item> Items = new();
        public float MaxReach;
    }

    private readonly Dictionary<(int X, int Z), Cell> _cells = new();
    private readonly List<Cell> _used = new();

    public IReadOnlyList<Cell> Used => _used;

    /// <summary>Files this tick's candidates into cells; cells leave empty when nothing is filed in them.</summary>
    public void Fill(World world, List<(Entity Entity, bool Dynamic, bool Dirty)> candidates)
    {
        foreach (var cell in _used) { cell.Items.Clear(); cell.MaxReach = 0f; }
        _used.Clear();
        foreach (var (e, dynamic, dirty) in candidates)
        {
            if (!world.IsAlive(e) || !world.Has<Transform>(e)) continue;
            ref var t = ref world.Get<Transform>(e);
            float reach = Perception.EntityReach(world, e, out float soundReach);
            int cx = (int)MathF.Floor(t.Position.X / Perception.CellMetres);
            int cz = (int)MathF.Floor(t.Position.Z / Perception.CellMetres);
            if (!_cells.TryGetValue((cx, cz), out var cell))
                _cells[(cx, cz)] = cell = new Cell(cx, cz);
            if (cell.Items.Count == 0) _used.Add(cell);
            cell.Items.Add(new Item(e, dynamic, dirty, soundReach, t.Position));
            if (reach > cell.MaxReach) cell.MaxReach = reach;
        }
    }

    /// <summary>Horizontal distance from a point to a cell's square; zero when the point is in the cell.</summary>
    public static float DistanceToCell(in Cell cell, Vector3 at)
    {
        float minX = cell.X * Perception.CellMetres, maxX = minX + Perception.CellMetres;
        float minZ = cell.Z * Perception.CellMetres, maxZ = minZ + Perception.CellMetres;
        float dx = at.X < minX ? minX - at.X : at.X > maxX ? at.X - maxX : 0f;
        float dz = at.Z < minZ ? minZ - at.Z : at.Z > maxZ ? at.Z - maxZ : 0f;
        return MathF.Sqrt(dx * dx + dz * dz);
    }
}
