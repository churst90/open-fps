namespace OpenFPS.Server.Core;

/// <summary>
/// Something that holds things (docs/OPEN_WORLD.md 4.3): a pushed cart, or a basket or bag carried.
/// Room is by volume and by mass; what is in it rides with it, and its contents' mass is its load, which
/// the cart's stored takes are chosen by. The server's alone: a client is sent the load in the entity's
/// definition, never the contents.
/// </summary>
public struct ContainerComponent
{
    /// <summary>Its room, litres.</summary>
    public float VolumeLitres;

    /// <summary>Its room, kilograms.</summary>
    public float MassKg;

    /// <summary>What its contents weigh now, kilograms: the cart's load.</summary>
    public float LoadKg;

    /// <summary>The things inside, as entity ids, or empty.</summary>
    public List<int> ItemEntityIds;

    public ContainerComponent()
    {
        ItemEntityIds = new List<int>();
    }
}

/// <summary>
/// On a thing inside a container: which container holds it. It is not loose on the floor and not in a hand,
/// so G and E must not find it there; taking it out clears this. It rides the container and keeps its mass.
/// </summary>
public struct ContainedComponent
{
    public int ContainerEntityId;
    public ContainedComponent() => ContainerEntityId = -1;
}
