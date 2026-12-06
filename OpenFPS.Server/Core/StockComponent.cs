namespace OpenFPS.Server.Core;

/// <summary>
/// A shop shelf's stock (docs/OPEN_WORLD.md 4.2): the products it holds and how many of each, as data on
/// the shelf rather than one body per tin. A product names an item prefab, which carries its catalogue
/// (name, material, mass, shape, worth). Taking one makes that item and lowers the count; putting one back
/// raises it. The server's alone: the client hears the stock through G's list, never the map.
/// </summary>
public struct StockComponent
{
    public List<StockLine> Lines;

    public StockComponent() => Lines = new List<StockLine>();
}

/// <summary>One product on a shelf, and how many.</summary>
public sealed class StockLine
{
    /// <summary>The product's item prefab id.</summary>
    public string Product = "";

    /// <summary>How many are on the shelf; kept at zero after the last is taken so one can be put back.</summary>
    public int Count;
}
