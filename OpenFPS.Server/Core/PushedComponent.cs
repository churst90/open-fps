namespace OpenFPS.Server.Core;

/// <summary>
/// A thing a person pushes (docs/CONTACT_IN_TIME.md section 11, step 4): the key of its parts list in OpenFPS.Sound's
/// <c>PushedBuild.All</c>. The server's alone; a client knows the thing by its emitter's sound id.
/// </summary>
public struct PushedComponent
{
    /// <summary>What a pushed thing's emitter is called: this and its key ("pushed:cart"), as a machine's is
    /// "machine:" and its preset.</summary>
    public const string SoundPrefix = "pushed:";

    public string Key;
}
