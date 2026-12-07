namespace OpenFPS.Audio.Core;

/// <summary>
/// Which stored take family a cart's rolling is chosen by, from what it carries (docs/OPEN_WORLD.md 4.3):
/// the load is a key of the cart takes already (docs/CONTACT_IN_TIME.md section 20), so a cart with a real
/// load is heard as the loaded cart and an empty one as the empty one. No sound is added here; the solver's
/// takes for the load are the ones the cache already knows how to make.
/// </summary>
public static class CartLoad
{
    /// <summary>At or above this its contents are a load, kilograms: one thing is enough. The lab's loaded
    /// cart carries a tin and a bottle; any real load is heard as that cart.</summary>
    public const float LoadedKg = 0.1f;

    /// <summary>The load key of the pushed thing <paramref name="build"/> carrying <paramref name="loadKg"/>.</summary>
    /// <remarks>A load the game has no stored takes of for this build (<see cref="OpenFPS.Sound.Core.CartTakes.LoadsOf"/>)
    /// is heard as the empty one: its takes would be solved on the player's machine, ten to twenty seconds a take,
    /// and the thing silent until they were.</remarks>
    public static string NameFor(string build, float loadKg)
        => loadKg >= LoadedKg && OpenFPS.Sound.Core.CartTakes.LoadsOf(build).Contains("loaded") ? "loaded" : "empty";
}
