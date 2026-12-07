namespace OpenFPS.Materials;

/// <summary>
/// The road surfaces a wheel can stand on, as a byte for the wire, and each one's grip against dry
/// asphalt: Wong's average peak adhesion (Theory of Ground Vehicles, 2nd ed. 1993, p. 26, as at
/// hpwizard.com/tire-friction-coefficient.html), dry asphalt and concrete 0.8-0.9, gravel 0.6, dry
/// earth 0.68, packed snow 0.2, ice 0.1, each over 0.85. Anything else rolls as asphalt.
/// </summary>
// TODO: confirm the table's number in later editions of Wong.
public static class RoadSurfaces
{
    /// <summary>A surface's texture as rolling noise tables know it: CNOSSOS-EU's reference road, or a surface with its
    /// own correction (OpenFPS.Sound's RollingOctaves).</summary>
    public enum Texture : byte
    {
        /// <summary>CNOSSOS-EU's reference road, dense asphalt; also what a surface with no open table rolls as.</summary>
        Reference,
        /// <summary>Concrete poured in place and finished with a broom.</summary>
        BroomedConcrete,
    }

    /// <summary>Not on the ground, or a material the table does not know.</summary>
    public const byte Unknown = 0;

    /// <summary>What a road is made of where nothing says otherwise.</summary>
    public const string Default = "Asphalt";

    // StickSlip: whether a fully sliding tyre keeps sticking and slipping. On a dry coherent surface it
    // screeches on at a fundamental near 800 Hz with its harmonic, rising with braking (Tan Li, "Tire
    // Braking/Cornering Noise Analysis: Stick/Slip Mechanism", NOISE-CON 2019); loose or icy ground
    // shears instead, so the slide there is noise. Rolling: the texture rolling noise reads; gravel, dirt, snow
    // and ice have no open table yet (docs/VEHICLE_PARTS.md stage 1).
    private static readonly (string Material, float Grip, float StickSlip, Texture Rolling)[] Table =
    {
        ("", 1f, 1f, Texture.Reference),                    // 0: unknown, rolls as asphalt
        ("Asphalt", 1f, 1f, Texture.Reference),             // 1
        ("Concrete", 1f, 1f, Texture.BroomedConcrete),      // 2
        ("Gravel", 0.6f / 0.85f, 0f, Texture.Reference),    // 3
        ("Dirt", 0.68f / 0.85f, 0f, Texture.Reference),     // 4: an earth road, dry
        ("Snow", 0.2f / 0.85f, 0f, Texture.Reference),      // 5: hard-packed
        ("Ice", 0.1f / 0.85f, 0f, Texture.Reference),       // 6
        // Dry leaf litter over a road: loose ground, so no coherent stick-slip note; a tyre crossing
        // it rolls as the road does and the litter's own texture is heard at the lift-and-land rate.
        (AcousticRegistry.LeavesName, 0.68f / 0.85f, 0f, Texture.Reference), // 7
    };

    private static readonly Dictionary<string, byte> ByName = Build();

    private static Dictionary<string, byte> Build()
    {
        var d = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < Table.Length; i++) d[Table[i].Material] = (byte)i;
        return d;
    }

    /// <summary>The index of a material name; <see cref="Unknown"/> for anything else.</summary>
    public static byte IndexOf(string? material)
        => material != null && ByName.TryGetValue(material, out byte i) ? i : Unknown;

    /// <summary>The material at an index, "" for unknown.</summary>
    public static string NameOf(byte index) => index < Table.Length ? Table[index].Material : "";

    /// <summary>Grip relative to dry asphalt.</summary>
    public static float GripOf(byte index) => index < Table.Length ? Table[index].Grip : 1f;

    /// <summary>1 where a fully sliding tyre keeps its stick-slip note (dry, coherent surfaces), 0 where
    /// the slide is broadband (loose or icy ones).</summary>
    public static float StickSlipOf(byte index) => index < Table.Length ? Table[index].StickSlip : 1f;

    /// <summary>The texture a rolling tyre meets on the surface.</summary>
    public static Texture TextureOf(byte index) => index < Table.Length ? Table[index].Rolling : Texture.Reference;
}
