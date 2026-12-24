using System.Numerics;
using OpenFPS.Materials;

namespace OpenFPS.Graphics;

/// <summary>
/// The fittings the lamps hang in, drawn (docs/GRAPHICS.md 7.1): a street light's arm and lantern over the column the
/// server models, a room's panel under its ceiling. The server's solids stay as they are, so these are the picture's
/// alone. Each fitting is a set of <see cref="Part"/>s in its entity's frame, made once when the lamps are gathered, in
/// two states (lens dark, lens glowing) so switching a lamp builds nothing; <see cref="WorldPicture"/> sets a lens's
/// glow only when it changes.
/// </summary>
public static class LampFittings
{
    /// <summary>One entity's fittings: where it stands and turns, and its parts with the lamps off and on.</summary>
    public sealed record Fitting(int Id, Vector3 At, Quaternion Turn, Vector3 Size, bool Switched, Part[] Off, Part[] On)
    {
        /// <summary>The parts to draw for a lamp that is <paramref name="lit"/>.</summary>
        public Part[] Parts(bool lit) => lit ? On : Off;

        /// <summary>Whether its lamps are lit in <paramref name="ambientLux"/>: a street light by its photocell, a room's always.</summary>
        public bool IsOn(double ambientLux, bool morning) => !Switched || Photocell.IsOn(Id, ambientLux, morning);
    }

    /// <summary>The id a fitting's body is drawn under: negative, so it never meets the entity's own body (a pole is
    /// drawn as the box it collides as, under its entity id).</summary>
    public static int BodyId(int entityId) => -1 - entityId;

    /// <summary>A shape with no triangles, which a fitting's body stands on: its parts are all it draws.</summary>
    public static readonly OpenFPS.Geometry.MeshAsset NoShape =
        new(Array.Empty<Vector3>(), Array.Empty<int>(), Array.Empty<byte>(), false, false);

    /// <summary>No materials to read a surface from.</summary>
    public static readonly string[] NoMaterials = Array.Empty<string>();

    // The housing's paint, the card of steel with no shine of its own: a grey lantern by day.
    private static readonly Vector3 HousingColour = LightCards.Of("Metal").Color;
    private const float HousingRoughness = 0.5f;

    // A lens dark: clear plastic over the lamp's own board, as car lenses are (CarLights.ClearLens, an estimate).
    private static readonly Vector3 LensDark = new(0.6f, 0.6f, 0.6f);
    private const float LensRoughness = 0.15f;

    // The lens's bottom stands this far above the lamp's point, metres: Filament's spot light sits at the point, and a
    // box that held it would shadow its whole cone.
    private const float Clear = 0.003f;

    /// <summary>A street lantern's housing is wider than its lens by this, longer by twice, and this deep, metres, as a
    /// cobra head's shell stands round its lens (estimates from catalogue outlines).</summary>
    public const float HousingMarginMetres = 0.06f, HousingDepthMetres = 0.14f;

    /// <summary>A lens's thickness, metres.</summary>
    public const float LensThicknessMetres = 0.01f;

    /// <summary>The arm's section, metres (an estimate: a 60 mm tube, shown square).</summary>
    public const float ArmMetres = 0.08f;

    /// <summary>A panel's diffuser is its side less a frame this wide on each side, metres (an estimate).</summary>
    public const float PanelFrameMetres = 0.02f;

    /// <summary>A panel's depth, metres: <see cref="Lamps.PanelDropMetres"/>, its own.</summary>
    public const float PanelThicknessMetres = Lamps.PanelDropMetres;

    /// <summary>
    /// A lens's luminance, cd/m2: its intensity over its area, as <see cref="CarLights.Luminance"/> has it for a car's
    /// lamps, a face that glows evenly. The intensity is the fitting's axis candela, the lumens over the solid angle
    /// of its cone, so a 14 500 lm lantern over a 0.6 x 0.3 m lens (an estimate) is 22 000 cd/m2 and a 36 W panel's
    /// 3 600 lm over a 0.56 m diffuser 5 600.
    /// </summary>
    public static float Luminance(Luminaire fitting, float areaMetres2) => CarLights.Luminance((float)fitting.Candela, areaMetres2);

    /// <summary>A street lantern's lens area, m2.</summary>
    public static float LensArea(Lamps.StreetLight street) => street.LensWidthMetres * street.LensLengthMetres;

    /// <summary>A panel's diffuser side, m.</summary>
    public static float DiffuserMetres => Lamps.PanelMetres - 2f * PanelFrameMetres;

    /// <summary>The fittings an entity carries, or null if it carries none.</summary>
    public static Fitting? Of(int id, string prefabId, Vector3 at, Quaternion turn, Vector3 size)
    {
        var parts = new List<Part>(8);
        var glow = new List<(int Index, float Luminance)>(4);
        bool photocell;
        Luminaire fitting;
        if (Lamps.StreetLightOf(prefabId) is { } street)
        {
            photocell = true;
            fitting = street.Fitting;
            Street(street, size, parts, glow);
        }
        else if (Lamps.TunnelLightOf(prefabId) is { } tunnel)
        {
            photocell = false;
            fitting = tunnel.Fitting;
            Tunnel(tunnel, size, parts, glow);
        }
        else if (Lamps.InstallationOf(prefabId) is { } kind)
        {
            photocell = false;
            fitting = kind.Panel;
            int n = 0;
            foreach (var local in Lamps.Layout(kind, size)) Panel(kind.Panel, local, 2 * n++, parts, glow);
            if (n == 0) return null;
        }
        else return null;
        var off = parts.ToArray();
        var on = (Part[])off.Clone();
        var colour = ColourTemperature.Linear(fitting.Kelvin);
        foreach (var (index, luminance) in glow)
        {
            on[index] = on[index] with { Glow = colour, Luminance = luminance };
            off[index] = off[index] with { Glow = colour };
        }
        return new Fitting(id, at, turn, size, photocell, off, on);
    }

    // Column top at local (0, size.Y / 2, 0); the lantern's point is overhang out along +Z, as Lamps.Of puts it.
    private static void Street(Lamps.StreetLight street, Vector3 size, List<Part> parts, List<(int, float)> glow)
    {
        float top = size.Y / 2f, reach = street.OverhangMetres;
        float housingWidth = street.LensWidthMetres + HousingMarginMetres;
        float housingLength = street.LensLengthMetres + 2f * HousingMarginMetres;
        float housingBottom = top + Clear + LensThicknessMetres * 0.5f;
        float housingMiddle = housingBottom + HousingDepthMetres / 2f;
        // The arm runs from over the column to the lantern's middle, at the housing's height.
        float armBack = -ArmMetres, armFront = reach;
        parts.Add(new Part(0, PartKind.Flat, new Vector3(ArmMetres, HousingDepthMetres, armFront - armBack),
                           new Vector3(0f, housingMiddle, (armFront + armBack) / 2f), Quaternion.Identity,
                           HousingColour, HousingRoughness));
        parts.Add(new Part(1, PartKind.Flat, new Vector3(housingWidth, HousingDepthMetres, housingLength),
                           new Vector3(0f, housingMiddle, reach), Quaternion.Identity, HousingColour, HousingRoughness));
        glow.Add((parts.Count, Luminance(street.Fitting, LensArea(street))));
        parts.Add(new Part(2, PartKind.Lamp, new Vector3(street.LensWidthMetres, LensThicknessMetres, street.LensLengthMetres),
                           new Vector3(0f, top + Clear + LensThicknessMetres / 2f, reach), Quaternion.Identity,
                           LensDark, LensRoughness, CastsShadow: false));
    }

    // A roof fitting: its box (the entity's, touching the roof) as the housing, a lens on its underside, where the light leaves.
    private static void Tunnel(Lamps.TunnelLight tunnel, Vector3 size, List<Part> parts, List<(int, float)> glow)
    {
        float bottom = -size.Y / 2f;
        parts.Add(new Part(0, PartKind.Flat, size - new Vector3(0f, 2f * Clear, 0f), new Vector3(0f, Clear, 0f), Quaternion.Identity,
                           HousingColour, HousingRoughness, CastsShadow: false));
        glow.Add((parts.Count, Luminance(tunnel.Fitting, tunnel.LensWidthMetres * tunnel.LensLengthMetres)));
        parts.Add(new Part(1, PartKind.Lamp, new Vector3(tunnel.LensWidthMetres, LensThicknessMetres, tunnel.LensLengthMetres),
                           new Vector3(0f, bottom + Clear + LensThicknessMetres / 2f, 0f), Quaternion.Identity,
                           LensDark, LensRoughness, CastsShadow: false));
    }

    // A panel whose light leaves at <at>, its underside: the frame above it, the diffuser a hair lower.
    private static void Panel(Luminaire light, Vector3 at, int key, List<Part> parts, List<(int, float)> glow)
    {
        float side = Lamps.PanelMetres, diffuser = DiffuserMetres, thickness = LensThicknessMetres * 0.4f;
        float frame = PanelThicknessMetres - 2f * Clear;
        parts.Add(new Part(key, PartKind.Flat, new Vector3(side, frame, side),
                           at + new Vector3(0f, 2f * Clear + frame / 2f, 0f), Quaternion.Identity, HousingColour, HousingRoughness, CastsShadow: false));
        glow.Add((parts.Count, Luminance(light, diffuser * diffuser)));
        parts.Add(new Part(key + 1, PartKind.Lamp, new Vector3(diffuser, thickness, diffuser),
                           at + new Vector3(0f, Clear + thickness / 2f, 0f), Quaternion.Identity, LensDark, LensRoughness, CastsShadow: false));
    }
}
