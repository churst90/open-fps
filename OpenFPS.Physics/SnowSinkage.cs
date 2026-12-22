namespace OpenFPS.Physics;

/// <summary>
/// A tyre in loose snow (docs/SNOW_AND_TRACTION.md 3): how far it sinks and what pushing through costs, newtons, by
/// CRREL's shallow snow model (Richmond, Shoop and Blaisdell, CRREL Report 95-7, 1995). Fitted to wheeled vehicles in
/// 10 to 37 cm of snow at 110 to 250 kg/m³; outside that it is taken as it stands.
/// </summary>
public static class SnowSinkage
{
    /// <summary>The depth from which a trailing tyre pays for the snow falling back into the rut ahead of it, metres
    /// (eq 8's h_r: one up to this, the depth over it past).</summary>
    public const float RutRefillsFromMetres = 0.22f;

    /// <summary>
    /// The density a tyre presses snow to under it, kg/m³, by its contact pressure (kPa): the table of Richmond et al.
    /// 1990 the report keeps beside its eq 1. The report's linear fit (eq 7, 0.519 + 0.0023 p) gives a car tyre's
    /// 179 kPa nearly ice's density as printed and sinks deeper than the ruts its Appendix B measured; the table fits
    /// them (19 cm at about 180 kg/m³ sank 11 cm; the table says 12).
    /// </summary>
    public static float PressedDensity(float contactKPa)
        => contactKPa > 700f ? 650f : contactKPa > 350f ? 600f : contactKPa > 210f ? 550f : 500f;

    /// <summary>How far a tyre sinks, metres: down until the snow under it is pressed to <see cref="PressedDensity"/>,
    /// z = h (1 - ρ0 / ρf) (eq 1).</summary>
    public static float Sinkage(float depthMetres, float density, float contactKPa)
    {
        if (!(depthMetres > 0f) || !(density > 0f)) return 0f;
        float pressed = PressedDensity(contactKPa);
        return density >= pressed ? 0f : depthMetres * (1f - density / pressed);
    }

    /// <summary>The arc of a tyre of <paramref name="radius"/> in the snow it has sunk <paramref name="sinkage"/>
    /// into, metres: r acos((r - z) / r), a quarter of the tyre once it is in to its axle.</summary>
    public static float Arc(float radius, float sinkage)
    {
        if (!(sinkage > 0f) || !(radius > 0f)) return 0f;
        return radius * MathF.Acos(MathF.Max(0f, radius - sinkage) / radius);
    }

    /// <summary>
    /// What it takes to push a face of <paramref name="widthMetres"/> through snow of <paramref name="density"/> kg/m³
    /// over <paramref name="contactMetres"/> of its height or arc, newtons: eq 8's leading-tyre term,
    /// 13.6041 (ρ0 w a)^1.26, with ρ0 w a in kg/m. It meets the report's own leading-tyre forces: 186 N for 175
    /// measured in 12.7 cm at 110 kg/m³, 414 N inside the 435 to 877 measured in 15 cm at 230.
    /// </summary>
    public static float Plough(float density, float widthMetres, float contactMetres)
    {
        float mass = density * widthMetres * contactMetres;
        return mass > 0f ? 13.6041f * MathF.Pow(mass, 1.26f) : 0f;
    }

    /// <summary>A tyre through untouched snow, newtons: the snow it presses and pushes over the arc it sinks.</summary>
    public static float Leading(float depthMetres, float density, float radius, float widthMetres, float contactKPa)
        => Plough(density, widthMetres, Arc(radius, Sinkage(depthMetres, density, contactKPa)));

    /// <summary>
    /// A tyre in the rut of <paramref name="ahead"/> tyres before it on its side, newtons: eq 8's 0.0475 of the
    /// second's load and 0.0246 of the third's, more past <see cref="RutRefillsFromMetres"/>. A fourth adds nothing:
    /// the report found a fourth term only drove the third's negative.
    /// </summary>
    public static float Trailing(int ahead, float depthMetres, float loadNewtons)
    {
        if (!(depthMetres > 0f) || !(loadNewtons > 0f)) return 0f;
        float coefficient = ahead == 1 ? 0.0475f : ahead == 2 ? 0.0246f : 0f;
        return coefficient * MathF.Max(1f, depthMetres / RutRefillsFromMetres) * loadNewtons;
    }

    /// <summary>
    /// The underbody between the tyres, newtons: once the tyres have sunk past the ground clearance it ploughs the
    /// snow standing above it, a face as wide as the gap between them, by the same law as a tyre (<see cref="Plough"/>).
    /// Given the 28 cm the report's Jeep sank in about 32 cm at 160 kg/m³ and its 14 cm clearance, and taking about
    /// 1.2 m between its tyres (the report gives no track), that is 860 N against the 734 and 770 it measured. Past
    /// the tyres' grip, the car is stuck.
    /// </summary>
    public static float Underbody(float sinkage, float clearanceMetres, float density, float gapMetres)
        => sinkage > clearanceMetres ? Plough(density, gapMetres, sinkage - clearanceMetres) : 0f;
}
