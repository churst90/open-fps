using System.Numerics;
using OpenFPS.Materials;

namespace OpenFPS.Graphics;

/// <summary>
/// How rain changes a surface's look (docs/GRAPHICS.md section 7.3, stage 5 step 1), as pure functions, and the
/// figures the shaders take for it (native/wet.fs). Water in a surface's texture darkens it: light scattered up from
/// the surface meets the water's top from inside, and what that turns back is scattered and absorbed again (Lekner and
/// Dorf, "Why some things are darker when wet", Applied Optics 27, 1278, 1988). The water itself is a smooth layer
/// over the surface, drawn as Filament's clear coat: wet and glossy while the water is in the texture's voids, a
/// mirror once a film stands over the texture's peaks.
/// </summary>
public static class Wetness
{
    /// <summary>Water's index: the light card's, so the clear sheets and the wet surfaces agree.</summary>
    public static float WaterIor => LightCards.Of("Water").Ior;

    /// <summary>
    /// The share of diffuse light from outside that a smooth face of index <paramref name="n"/> reflects: Fresnel's
    /// unpolarised reflectance averaged over the cosine-weighted hemisphere. About 0.066 for water.
    /// </summary>
    public static float DiffuseReflectance(float n, int steps = 2000)
    {
        double sum = 0;
        for (int i = 0; i < steps; i++)
        {
            double theta = (i + 0.5) / steps * Math.PI / 2;
            double c = Math.Cos(theta), s = Math.Sin(theta);
            double st = s / n, ct = Math.Sqrt(Math.Max(0, 1 - st * st));
            double rs = (c - n * ct) / (c + n * ct), rp = (n * c - ct) / (n * c + ct);
            sum += 0.5 * (rs * rs + rp * rp) * 2 * s * c;
        }
        return (float)(sum * Math.PI / 2 / steps);
    }

    /// <summary>
    /// The share of diffuse light from inside the water that its top turns back down: what is not passed out, and
    /// what passes is the outside's transmitted share over n² (Lekner and Dorf 1988). About 0.47 for water.
    /// </summary>
    public static float InternalReflectance(float n) => 1f - (1f - DiffuseReflectance(n)) / (n * n);

    /// <summary>Water's internal diffuse reflectance, worked out once.</summary>
    public static readonly float WaterInternal = InternalReflectance(WaterIor);

    /// <summary>
    /// A surface's albedo under water, the light that gets out of the water once in: a (1 − r) / (1 − a r), r the
    /// water's internal reflectance (Lekner and Dorf 1988, the top's own reflection left to the clear coat).
    /// White stays white; a dark surface loses about half its light.
    /// </summary>
    public static float Soaked(float albedo, float internalReflectance)
        => albedo * (1f - internalReflectance) / (1f - albedo * internalReflectance);

    /// <summary>
    /// The rain a wall square to the wind takes, as a share of what a level surface takes: the driving-rain law of
    /// ISO 15927-3 (Lacy 1965), R_wdr = (2/9) U R_h^(8/9), over R_h. The rain rate is held at a millimetre an hour or
    /// more, so a wall soaked by a shower stays as wet as the ground while both dry.
    /// </summary>
    public static float WallShare(float windMps, float rainMmPerHour)
        => Math.Clamp(2f / 9f * MathF.Max(0f, windMps) * MathF.Pow(MathF.Max(rainMmPerHour, 1f), -1f / 9f), 0f, 1f);

    /// <summary>
    /// The four figures the shaders read as Filament's material globals (native/wet.fs): rain, map and water.
    /// </summary>
    /// <param name="Rain">How full a level open surface's texture is (0..1), the share a wall square to the wind takes,
    /// and the direction the wind blows toward in Filament's frame (x, z).</param>
    /// <param name="Map">The map's cell (0, 0) corner, east and north, its cell in metres (0 for no map: everything
    /// open) and its cells a side.</param>
    /// <param name="Water">The map's base height, water's internal diffuse reflectance, and the rain rings' crest speed
    /// and steepest slope.</param>
    /// <param name="Rings">The rain rings on standing water: the chance a ring is drawn in each place each time round,
    /// the visible radius (a cell's width), the wavenumber and the life (the client's RainRings).</param>
    public readonly record struct Globals(Vector4 Rain, Vector4 Map, Vector4 Water, Vector4 Rings)
    {
        public static readonly Globals Dry = Of(0f, 0f, Vector2.Zero, null);
    }

    /// <summary>The rings on standing water, as the client's RainRings.Globals gives them; none when dry.</summary>
    public readonly record struct Rings(float Chance, float Radius, float Wavenumber, float Life, float PhaseSpeed, float Slope);

    /// <summary>
    /// The globals for a texture <paramref name="fill"/> full, a wind of <paramref name="windMps"/> blowing toward
    /// <paramref name="downwind"/> (east, north) through rain of <paramref name="rainMmPerHour"/>, over
    /// <paramref name="map"/>, with <paramref name="rings"/> on what water stands.
    /// </summary>
    public static Globals Of(float fill, float windMps, Vector2 downwind, WetMap? map, float rainMmPerHour = 0f, Rings rings = default)
    {
        var to = downwind.LengthSquared() > 1e-12f ? Vector2.Normalize(downwind) : Vector2.Zero;
        var f = Axes.ToFilament(new Vector3(to.X, 0f, to.Y));
        float wall = WallShare(windMps, rainMmPerHour);
        return new Globals(new Vector4(Math.Clamp(fill, 0f, 1f), wall, f.X, f.Z),
                           map == null ? new Vector4(0f, 0f, 0f, 1f) : new Vector4(map.Origin.X, map.Origin.Y, map.CellMetres, map.Size),
                           new Vector4(map?.BaseY ?? 0f, WaterInternal, rings.PhaseSpeed, rings.Slope),
                           new Vector4(rings.Chance, rings.Radius, rings.Wavenumber, rings.Life));
    }
}
