namespace OpenFPS.Acoustics;

/// <summary>
/// The lab's levers on the acoustic searches of one world: the A/Bs against the models before 2026-10-11, and
/// the diagnostics for the paths they search. Nothing in the game sets one; a new one is the game. A caller
/// that builds a route graph or asks the rays passes its world's levers, so an instrument that flips one
/// reaches no other (a test beside a session, a lab comparing two settings).
/// </summary>
public sealed class AcousticsLevers
{
    /// <summary>Every solid one panel whatever way the line goes through it, as before 2026-10-11
    /// (Constructions.Of's panels-only rule). Volatile: a lab flips it while its worker searches.</summary>
    public volatile bool PanelsOnly;

    /// <summary>The box grid hands its boxes back in reverse walk order, to measure how far the answers
    /// depend on the order boxes are met in. Read when a graph is built.</summary>
    public bool ReverseGridOrder;

    /// <summary>Told every box the over-the-top search crosses.</summary>
    public Action<string>? OverTheTopTrace;

    /// <summary>Called with what the flutter search made of the planes and why chains died.</summary>
    public Action<string>? FlutterTrace;
}
