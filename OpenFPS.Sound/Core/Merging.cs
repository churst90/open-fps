namespace OpenFPS.Sound.Core;

/// <summary>
/// How a source that is heard in several voices crosses over as the ear comes near enough to tell its
/// parts apart. The distance is the one the angle says (Localisation.MergingDistance); the change is a
/// fade over <see cref="FadeMetres"/>, not a switch, and a part's voice takes sqrt of the share while the
/// merged voice keeps sqrt(1 - share), so their powers sum to one at every point. Any source that lets a
/// part go its own way (a car's two ends, a train's taps, a fire's places, a river's banks) uses this.
/// </summary>
public static class Merging
{
    /// <summary>How wide the cross-over is, metres: four either side of the un-resolvable distance.</summary>
    public const float FadeMetres = 8f;

    /// <summary>The share a part has a voice of its own at this distance, 0 to 1.</summary>
    public static float Share(float separationMetres, float distanceMetres)
    {
        if (separationMetres <= 0f) return 0f;
        float merge = OpenFPS.Acoustics.Localisation.MergingDistance(separationMetres);
        return Math.Clamp((merge + FadeMetres * 0.5f - distanceMetres) / FadeMetres, 0f, 1f);
    }
}
