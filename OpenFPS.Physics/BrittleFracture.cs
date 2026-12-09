using OpenFPS.Materials;

namespace OpenFPS.Physics;

/// <summary>
/// A brittle thing landing: its mass, its wall, the span of wall round the point it lands on, the radius of the part
/// that meets the floor, the speed it closes at, and its length along its long side (zero for a thing that lands as it
/// is). Metres, kilograms, metres a second.
/// </summary>
public readonly record struct BrittleLanding(float MassKg, float WallMetres, float SpanMetres, float ContactRadiusMetres,
                                             float ClosingSpeed, float LengthMetres = 0f);

/// <summary>What a landing did to the wall: the peak stress, the strength it had for a blow that long, how long the
/// blow lasted and how hard it was.</summary>
public readonly record struct BrittleBlow(double StressMPa, double StrengthMPa, double Seconds, double ForceNewtons)
{
    public bool Breaks => StressMPa >= StrengthMPa;
}

/// <summary>
/// Whether a brittle thing (a glass bottle, a jar) breaks where it lands, from the blow and both materials: one rule
/// for everything that has a Weibull modulus, never a case by name (docs/PHYSICS_BOUNDARY.md, "Glass that breaks when
/// it lands").
///
/// THE FORCE. The wall is a thin plate struck at a point, and a plate driven at a point pushes back with its point
/// impedance Z = 8 sqrt(B m''), B = E t^3 / (12 (1 - nu^2)) (Cremer, Heckl and Petersson, Structure-Borne Sound, 3rd
/// ed., 2005, section 5.3): 282 N s/m for 3 mm of glass. So the wall meets the floor with Z v at most, and with less
/// where the floor gives first: the whole body's Hertz peak, (4/3) E* sqrt(R) delta^1.5 with delta = (15 m v^2 / (16 E*
/// sqrt(R)))^0.4 (Johnson, Contact Mechanics, 1985, section 11.4), or where a soft floor yields, v sqrt(2 pi R H m)
/// (the floor flows at its hardness H under a contact of radius sqrt(2 R delta)). A real bottle does not land on one
/// point of its wall: it lands on its base ring, or on its side along a line, or on its shoulder at a slant, and the
/// force is shared out before it reaches the wall that bends. <see cref="LandingShare"/> is the one fitted number, set
/// from a measured blow's length (below).
///
/// WHICH PART LANDS. A thing let go turns as it falls, so it comes down in any attitude; the game's body knows its own,
/// and a batch (<see cref="Share"/>) is spread evenly in the sine of the long axis's rise above the floor, from 0
/// (level) to 1 (on its end), as it is for a body turned any way at all. It meets the floor at the lowest corner of its
/// lower end, and unless it lands on its end that corner is off to the side of its middle: the floor stops only the
/// mass that point carries, m / (1 + d^2 / k^2), d the corner's reach across from the middle and k the radius of
/// gyration about the middle (Goldsmith, Impact, 1960, chapter 2; any rigid-body text). Where the floor or the body's
/// own contact limits the force (Hertz, yielding) a bottle that lands on a corner hits less hard than one that lands
/// flat on its end.
///
/// THE FLOOR'S GIVE. A floor built as a plate (<see cref="MaterialProperties.BuiltThicknessMetres"/>) gives at the
/// point too, with its own point impedance; the two act in series, Z = Z_wall Z_floor / (Z_wall + Z_floor). Even a 21
/// mm pine board is ten times stiffer at a point than a 3 mm glass wall (about 2900 N s/m against 282), so the give of
/// a board takes a tenth of the blow at most; what spares a bottle on a wooden floor is the wood's softness, the
/// yielding limit and the wider patch below.
///
/// THE STRESS. Under that force the wall bends as a plate clamped at the span round it, loaded over the contact patch:
/// sigma = (3 / (2 pi)) [(1 + nu) ln(a / r'0) + 1] F / t^2, with r'0 = sqrt(1.6 c^2 + t^2) - 0.675 t for a patch
/// smaller than half the thickness (Roark's Formulas for Stress and Strain, 7th ed., table 11.2 case 16, and Timoshenko
/// and Woinowsky-Krieger, Theory of Plates and Shells, 2nd ed., section 19). The patch c is the larger of the Hertz
/// contact under that force and the yielded one, sqrt(F / (pi H)), H the softer of the two.
///
/// THE STRENGTH. <see cref="MaterialProperties.StrengthMPa"/> is a characteristic (5 %) strength held for five seconds
/// (EN 572-1, 45 MPa for float glass). A blow lasts m v / F, a few milliseconds, and glass is stronger for a shorter
/// load by (t / t_ref)^(-1/n), n the slow crack growth exponent (EN 16612:2019's k_mod = 0.663 t^(-1/16), t in hours,
/// so t_ref = 0.663^16 h). One piece's strength scatters from another's by the Weibull modulus m (3.75 for bottles,
/// below): each piece draws its own from the 5 % to the 95 % of that spread, so the weakest bottle in twenty is not
/// weaker than the standard's figure.
///
/// THE BOTTLES MEASURED. Nentwig, Steinhoff, Adamec and Kunz (Int. J. Legal Med. 135, 2091-2100, 2021, open access, doi
/// 10.1007/s00414-021-02562-7) struck the sides of 30 empty 0.5 l beer bottles (345 g, the Euro bottle) on a padded
/// headform over a force plate until each broke: the force at fracture was 605 N on average (318 to 952 N), the blow
/// lasted 4 to 5 ms, and a bottle that held took up to 1209 N. Their table 1 (20 bottles) fits a Weibull modulus of
/// 3.75 (5 %, middle and 95 % at 267, 535 and 791 N), which the glass's <see cref="MaterialProperties.WeibullModulus"/>
/// is. This law, given their bottle (the 2.6 mm wall 345 g makes over 250 x 68 mm) struck on its side against acrylic,
/// breaks it at 194, 406 and 621 N in blows of 3.8 ms (AudioLab --glass-vessel): the same spread and a quarter weaker,
/// as much as a wall 0.4 mm thicker would make up (their walls were not measured). Nothing here is fitted to their
/// forces. They found the base and the neck take much more without breaking but gave no figure, so every part of the
/// wall is taken as strong as the side; a bottle landing on a corner is spared only by the smaller mass behind it.
///
/// CHECKED AGAINST. The ginger beer bottle (560 g, 3 mm wall) comes out with half of a batch broken let go from 1.1 m
/// onto concrete, 1.0 m onto tile and 1.8 m onto wood, never on carpet, and only from tens of metres onto grass; a
/// set-down (a few tenths of a metre a second) never breaks one and a hard throw down always does. A filled 250 ml
/// bottle with a 1/16 to 1/8 in wall breaks from 45 to 56 cm on concrete (US patent 9169042 B2): lower, as it should
/// be, being thinner and full (a full bottle breaks under less, Bolliger et al., J. Forensic Leg. Med. 16, 138-142,
/// 2009: 30 J full against 40 J empty).
/// </summary>
public static class BrittleFracture
{
    /// <summary>
    /// The share of a point blow that reaches the wall that bends, from how long a measured blow lasts: a blow of
    /// impulse m v over a half-sine of length T peaks at pi m v / (2 T), and Nentwig et al.'s 345 g bottles on a 3 mm
    /// wall (point impedance 282 N s/m) lasted 4 to 5 ms, so the share is pi 0.345 / (2 282 T), 0.38 to 0.48; 0.43 is
    /// the middle. The one number here that is not from the thing's own size and material.
    /// </summary>
    public const double LandingShare = 0.43;

    /// <summary>How many attitudes <see cref="Share"/> averages over, evenly spread in the axis's rise.</summary>
    private const int Attitudes = 16;

    /// <summary>The share of a batch the drawn strength runs from and to: the standard's 5 % strength is the
    /// weakest.</summary>
    public const double WeakestShare = 0.05, StrongestShare = 0.95;

    /// <summary>One hour in seconds, the unit EN 16612 writes its load duration in.</summary>
    private const double HourSeconds = 3600;

    /// <summary>Whether a material breaks rather than dents: it has a strength scatter, a crack growth exponent and a
    /// strength.</summary>
    public static bool IsBrittle(MaterialProperties material)
        => material.WeibullModulus is > 0f && material.CrackGrowthExponent is > 0f && material.StrengthMPa > 0f;

    /// <summary>
    /// A piece's own place in its batch's spread, from 5 % to 95 %, the same every time for the same <paramref
    /// name="seed"/> (an item's id): a bottle that survived one drop is as strong at the next.
    /// </summary>
    public static double Draw(int seed)
    {
        unchecked
        {
            uint h = (uint)seed * 2654435761u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
            return WeakestShare + (StrongestShare - WeakestShare) * (h / (double)uint.MaxValue);
        }
    }

    /// <summary>The mass the floor stops when the thing lands at <paramref name="rise"/> (the sine of its long axis's
    /// rise above the floor) on the lowest corner of its lower end: a cylinder of <see
    /// cref="BrittleLanding.LengthMetres"/> and radius <see cref="BrittleLanding.SpanMetres"/>, struck off its middle
    /// by the corner's reach across.</summary>
    public static double StoppedMass(BrittleLanding landing, double rise)
    {
        double m = landing.MassKg, half = 0.5 * landing.LengthMetres, a = landing.SpanMetres;
        if (!(half > 0)) return m;
        double s = Math.Clamp(rise, 0, 1), c = Math.Sqrt(1 - s * s);
        double reach = Math.Max(0, half * c - a * s);
        double gyration = (4 * half * half) / 12 + a * a / 4;
        return m / (1 + reach * reach / gyration);
    }

    /// <summary>
    /// The blow of <paramref name="body"/> landing on <paramref name="floor"/> at <paramref name="rise"/> (the sine of
    /// its long axis's rise above the floor; 1, on its end, by default), and the strength the piece at <paramref
    /// name="draw"/> (0 to 1, <see cref="Draw"/>) of its batch has for it. Zero stress for anything that is not brittle
    /// or not moving.
    /// </summary>
    public static BrittleBlow Land(MaterialProperties body, MaterialProperties floor, BrittleLanding landing, double draw,
                                   double rise = 1)
    {
        double v = landing.ClosingSpeed, m = StoppedMass(landing, rise), t = landing.WallMetres;
        if (!IsBrittle(body) || !(v > 0) || !(m > 0) || !(t > 0)) return new BrittleBlow(0, double.PositiveInfinity, 0, 0);

        double e1 = Math.Max(1e-3, body.YoungsModulusGPa) * 1e9, nu1 = body.PoissonRatio;
        double e2 = Math.Max(1e-3, floor.AcrossGrainGPa) * 1e9, nu2 = floor.PoissonRatio;
        double eStar = 1 / ((1 - nu1 * nu1) / e1 + (1 - nu2 * nu2) / e2);
        double r = Math.Max(1e-4, landing.ContactRadiusMetres);
        double rho = Math.Max(1, body.DensityKgM3);

        // The three limits on the force: the wall's point impedance (with the floor's in series where it is a plate
        // thin enough to give), the stopped mass's Hertz peak, the floor yielding.
        double impedance = PointImpedance(e1, nu1, rho, t);
        if (floor.BuiltThicknessMetres > 0f)
        {
            double give = PointImpedance(Math.Max(1e-3, floor.YoungsModulusGPa) * 1e9, nu2, Math.Max(1, floor.DensityKgM3),
                                         floor.BuiltThicknessMetres);
            impedance = impedance * give / (impedance + give);
        }
        double delta = Math.Pow(15 * m * v * v / (16 * eStar * Math.Sqrt(r)), 0.4);
        double hertz = 4.0 / 3 * eStar * Math.Sqrt(r) * Math.Pow(delta, 1.5);
        double floorH = floor.HardnessMPa > 0 ? floor.HardnessMPa * 1e6 : double.PositiveInfinity;
        double yielding = v * Math.Sqrt(2 * Math.PI * r * floorH * m);
        double force = Math.Min(LandingShare * impedance * v, Math.Min(hertz, yielding));

        // The patch it bears on, and the clamped plate's stress over it.
        double softer = Math.Min(floorH, body.HardnessMPa > 0 ? body.HardnessMPa * 1e6 : double.PositiveInfinity);
        double patch = Math.Max(double.IsInfinity(softer) ? 0 : Math.Sqrt(force / (Math.PI * softer)),
                                Math.Cbrt(3 * force * r / (4 * eStar)));
        double span = Math.Max(t, landing.SpanMetres);
        double stress = PlateFactor(patch, span, t, nu1) * force / (t * t);

        // The strength for a blow this long, at this piece's place in the spread.
        double seconds = m * v / force;
        double n = body.CrackGrowthExponent!.Value, weibull = body.WeibullModulus!.Value;
        double reference = Math.Pow(0.663, n) * HourSeconds;
        double duration = Math.Pow(seconds / reference, -1 / n);
        double share = Math.Clamp(draw, WeakestShare, StrongestShare);
        // The 5 % strength is the standard's; a piece at share p of the batch is (ln(1/(1-p)) / ln(1/0.95))^(1/m) of it.
        double strength = body.StrengthMPa * duration
                          * Math.Pow(Math.Log(1 / (1 - share)) / Math.Log(1 / (1 - WeakestShare)), 1 / weibull);
        return new BrittleBlow(stress / 1e6, strength, seconds, force);
    }

    /// <summary>The share of a batch that breaks under this landing (lab and tests), over every attitude it may land
    /// in: at each, the Weibull law at the blow's strength, 1 - exp(-ln(1/0.95) (sigma / sigma_5)^m), held at nothing
    /// below the 5 % and everything above the 95 %.</summary>
    public static double Share(MaterialProperties body, MaterialProperties floor, BrittleLanding landing)
    {
        double sum = 0;
        for (int i = 0; i < Attitudes; i++) sum += ShareAt(body, floor, landing, (i + 0.5) / Attitudes);
        return sum / Attitudes;
    }

    private static double ShareAt(MaterialProperties body, MaterialProperties floor, BrittleLanding landing, double rise)
    {
        var weakest = Land(body, floor, landing, WeakestShare, rise);
        if (weakest.StressMPa < weakest.StrengthMPa) return 0;
        if (Land(body, floor, landing, StrongestShare, rise).Breaks) return 1;
        double m = body.WeibullModulus!.Value;
        return 1 - Math.Exp(-Math.Log(1 / (1 - WeakestShare)) * Math.Pow(weakest.StressMPa / weakest.StrengthMPa, m));
    }

    /// <summary>A plate's point impedance, 8 sqrt(B m''), B = E t^3 / (12 (1 - nu^2)) (Cremer and Heckl).</summary>
    private static double PointImpedance(double e, double nu, double rho, double t)
        => 8 * Math.Sqrt(e * t * t * t / (12 * (1 - nu * nu)) * rho * t);

    /// <summary>A clamped circular plate's central stress per F / t^2 (Roark table 11.2 case 16): Roark's equivalent
    /// patch r'0 for a patch under half the thickness, and the plate's own 3 / (2 pi) once the patch spans
    /// it.</summary>
    private static double PlateFactor(double patch, double span, double t, double nu)
    {
        double r0 = patch < 0.5 * t ? Math.Sqrt(1.6 * patch * patch + t * t) - 0.675 * t : patch;
        if (r0 >= span) return 3 / (2 * Math.PI);
        return 3 / (2 * Math.PI) * ((1 + nu) * Math.Log(span / r0) + 1);
    }
}
