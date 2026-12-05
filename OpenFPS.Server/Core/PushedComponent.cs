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

/// <summary>
/// A person with both hands on a pushed thing's handle (docs/CONTACT_IN_TIME.md section 11, step 4). MovementSystem
/// writes what they mean from their keys and walks their body to <see cref="Stand"/>; BodyWorldSystem pushes the thing
/// and writes back where they belong and which way they face.
/// </summary>
public struct PushingComponent
{
    /// <summary>The thing's entity id.</summary>
    public int Thing;

    /// <summary>On (+1), back (-1) or still (0): W and S.</summary>
    public float Forward;

    /// <summary>Turning right (+1) or left (-1): D and A, as a car's steering is.</summary>
    public float Turn;

    /// <summary>Running with it: Shift.</summary>
    public bool Run;

    /// <summary>Where their body belongs, behind their hands on the handle.</summary>
    public System.Numerics.Vector3 Stand;

    /// <summary>Which way they face along the floor, a unit vector.</summary>
    public System.Numerics.Vector3 Way;
}
