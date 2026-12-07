using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// The game's axes (x east, y north, z up) in Filament's (x right, y up, z toward the viewer): east stays x, up
/// becomes y and north becomes -z. Both frames are right-handed, so this is a rotation and nothing mirrors.
/// </summary>
public static class Axes
{
    /// <summary>A game position or direction in Filament's frame.</summary>
    public static Vector3 ToFilament(Vector3 game) => new(game.X, game.Z, -game.Y);

    /// <summary>A Filament position or direction in the game's frame.</summary>
    public static Vector3 ToGame(Vector3 filament) => new(filament.X, -filament.Z, filament.Y);

    internal static float[] Array(Vector3 v) => new[] { v.X, v.Y, v.Z };
}
