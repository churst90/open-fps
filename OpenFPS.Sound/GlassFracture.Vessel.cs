using System.Globalization;
using OpenFPS.Materials;

namespace OpenFPS.Sound;

/// <summary>
/// A glass vessel (a bottle, a jar) breaking where it lands (docs/PHYSICS_BOUNDARY.md, "Glass that breaks when it
/// lands"): the server decides it breaks (OpenFPS.Physics.BrittleFracture) and sends this key; the client simulates
/// it with the same pieces, contacts and rings as a pane's landing.
///
/// THE KEY. <see cref="Spec.Width"/> is the vessel's length, <see cref="Spec.Height"/> its diameter and
/// <see cref="Spec.Thickness"/> its wall; <see cref="Spec.BulletKg"/> its whole mass and
/// <see cref="Spec.BulletSpeed"/> the speed it closed with the floor, <see cref="Spec.Drop"/> the speed it was going
/// along it; <see cref="Spec.Ground"/> the floor.
///
/// THE PIECES. A bottle comes apart into a base, a top ring with the neck, and the wall between in shards. The
/// base is a disc of the bottle's radius about two walls thick, and the top the band of one diameter below the
/// shoulder: a 345 g beer bottle's base weighed 15 to 50 g and its neck 36 to 107 g once broken (Bolliger et al.,
/// Int. J. Legal Med. 2009), and this gives 45 g and 91 g for a 330 ml bottle. The wall goes in shards whose median
/// size is Grady's for a dynamic fragmentation at the strain rate the blow makes there,
/// s = (sqrt(24) K_IC / (rho c eps'))^(2/3) (Grady, J. Appl. Phys. 53 (1982) 322): eps' = v / a at the strike, which
/// gives 1.7 cm at 4 m/s and 8 mm at 12 m/s, falling beyond the bottle's radius so that the pieces grow in
/// proportion to their distance from the strike, as a pane's do round its hole (<see cref="BlowSpread"/>); spread
/// log-normally (sigma 0.6, estimate). Neighbouring pieces part at about eps' s, which is what kicks them and their
/// click.
///
/// THE SOUND. The strike is the whole bottle's change of speed against the floor, cut short at half its impulse
/// because the wall breaks at the peak force (the crack); the crack front crosses the bottle at
/// <see cref="CrackSpeed"/> and kicks each piece loose, a click each; then every piece comes down on the floor as
/// a pane's pieces do (ArriveAndSettle: its arrival, its bounces, its slide, the pile), within the length of the
/// bottle over its speed. The base rings as a free disc, the top as a ring of the bottle's radius by Love's law
/// (A Treatise on the Mathematical Theory of Elasticity, 4th ed., section 293; the same law as ItemModes' rings);
/// the pieces near the strike ring only above hearing and are heard by their contacts, the larger ones beyond ring
/// as plates. A broken piece carries the cracks that ran
/// into it, and a cracked bell is a dull one: what its crack faces take is <see cref="CrackedLoss"/>.
/// </summary>
public static partial class GlassFracture
{
    /// <summary>What a vessel's piece loses to the cracks that run into it from its broken edge, rubbing as it rings:
    /// the same estimate as a cracked pane's piece still in its frame (<see cref="InFrameLoss"/>), the one figure for
    /// glass rubbing on glass.</summary>
    private const double CrackedLoss = InFrameLoss;

    /// <summary>The most shards whose own rings a render follows: the largest, since a piece under about 2 cm rings
    /// only above hearing and is heard by its contacts. Every piece is heard by its contacts, up to
    /// <see cref="MostPieces"/>: a bottle's wall at a throw's speed is some 600 pieces, at 20 m/s some 1,500.</summary>
    private const int MostShards = 160, MostPieces = 2000;

    /// <summary>The patch of wall cut at one strain rate: smaller than the finest pieces' spread over a bottle.</summary>
    private const double PatchM = 0.01;

    /// <summary>The log-normal spread of the shards' sizes about Grady's (estimate).</summary>
    private const double ShardSpread = 0.6;

    private static string VesselKey(Spec s)
    {
        string type = s.Type switch { GlassType.Tempered => "tempered", GlassType.Laminated => "laminated", _ => "annealed" };
        int v = ((s.Variant % Variants) + Variants) % Variants;
        return string.Create(CultureInfo.InvariantCulture,
            $"{KeyPrefix}vessel:{type}:{Mm(s.Width)}:{Mm(s.Height)}:{(int)MathF.Round(Math.Clamp(s.Thickness, 0.0005f, 0.05f) * 2000f)}:"
          + $"{(int)MathF.Round(Math.Clamp(s.BulletKg, 0.0005f, 50f) * 2000f)}:{QuantiseVesselSpeed(s.BulletSpeed, 0.5f)}:1:"
          + $"{QuantiseVesselSpeed(s.Drop, 0f)}:{Sanitise(s.Ground)}:{v}");
    }

    /// <summary>A vessel's speed as its key holds it: decimetres a second, to the half metre a second.</summary>
    private static int QuantiseVesselSpeed(float speed, float least)
        => (int)MathF.Round(Math.Clamp(float.IsFinite(speed) ? speed : 0f, least, 60f) * 2f) * 5;

    private static int Mm(float m) => (int)MathF.Round(Math.Clamp(m, 0.005f, 2f) * 1000f);

    /// <summary>The level a vessel's break is declared at, dB SPL peak at a metre, until the client has its own
    /// render's peak: the median of the renders' peaks (AudioLab --glass-vessel) for a 330 ml bottle, moved by the
    /// strike's energy and less on a soft floor.</summary>
    private static float VesselDb(Spec s)
    {
        double energy = 10 * Math.Log10(Math.Max(1e-3, s.BulletKg * s.BulletSpeed * s.BulletSpeed) / (0.56 * 16));
        bool soft = !Rigid(AcousticRegistry.GetProperties(s.Ground ?? "Concrete"));
        return (float)(VesselReferenceDb + energy - (soft ? 8 : 0));
    }

    /// <summary>A 0.56 kg bottle at 4 m/s on concrete, the renders' median peak (AudioLab --glass-vessel).</summary>
    private const double VesselReferenceDb = 133;

    private static double[] RenderVessel(Spec s, int rate)
    {
        var sim = new Sim(s);
        var r = sim.Rng;
        double length = Math.Max(0.02, s.Width), diameter = Math.Clamp(s.Height, 0.01, length), t = Math.Max(0.0005, s.Thickness);
        double v = Math.Max(0.5, s.BulletSpeed), slip = Math.Max(0, s.Drop), a = 0.5 * diameter;
        double ignore = 0;

        Floor(sim, s.Ground);
        sim.BornOnFloor = true;
        // The pieces spread over a patch that grows with the speed they are thrown at (estimate).
        sim.PileArea = Math.PI * Sq(0.1 + 0.05 * (v + slip));

        // The pieces: a base two walls thick, a band one diameter long under the shoulder, the wall between.
        double baseSide = Math.Sqrt(Math.PI * a * a / 0.75);
        var bottom = AddFrag(sim, Kind.Shard, baseSide, baseSide, 0, a, 0, ref ignore, fine: true);
        bottom.H = 2 * t;
        bottom.Area = Math.PI * a * a;
        bottom.Mass = Density * bottom.Area * bottom.H;
        bottom.Whole = true;
        BuildModes(bottom);
        bottom.ExtraEta = CrackedLoss;

        double band = Math.Min(diameter, 0.5 * length);
        var top = AddFrag(sim, Kind.Shard, band, band, length, a, length, ref ignore, fine: true);
        top.H = t;
        top.Area = 2 * Math.PI * a * band;
        top.Mass = Density * top.Area * t;
        top.Whole = true;
        BuildRing(top, a, t);
        top.ExtraEta = CrackedLoss;

        // The glass there is: no more than the vessel weighs, the rest being what was in it.
        double wall = Math.PI * diameter * Math.Max(0, length - band);
        double glass = bottom.Mass + top.Mass + Density * t * wall;
        double scale = Math.Min(1, s.BulletKg / glass);
        bottom.Mass *= scale; top.Mass *= scale;

        // How the bottle met the floor: tilted from flat at random, an end or its side first.
        double tilt = U(r, 0, Math.PI / 2);
        bool endFirst = tilt > Math.PI / 6;
        bool baseFirst = endFirst && r.NextDouble() < 0.5;
        Frag? struck = endFirst ? (baseFirst ? bottom : top) : null;
        double strikeX = !endFirst ? 0.5 * length : baseFirst ? 0 : length;
        double strikeAround = 0;

        // Grady's fragment size at the strain rate the blow makes where each piece is: v / a at the strike, falling
        // away from it as the blow spreads over the wall, so the wall comes apart fine at the strike and in
        // larger pieces beyond, as a pane does round its hole. The whole wall goes into pieces, a patch at a
        // time; the largest ring as plates, the rest are heard by their contacts.
        double strainRate = v / a;
        var cut = new List<(double Lx, double Ly, double X, double Y)>();
        int alongCells = Math.Max(1, (int)Math.Ceiling((length - band) / PatchM));
        int aroundCells = Math.Max(1, (int)Math.Ceiling(Math.PI * diameter / PatchM));
        double patch = wall / (alongCells * aroundCells), left = 0;
        for (int i = 0; i < alongCells && cut.Count < MostPieces; i++)
            for (int j = 0; j < aroundCells && cut.Count < MostPieces; j++)
            {
                double x = band + (i + 0.5) * (length - band) / alongCells, y = (j + 0.5) * Math.PI * diameter / aroundCells;
                double grady = GradySize(strainRate * BlowSpread(a, StrikeDistance(x, y, a, strikeX, strikeAround)));
                left += patch;
                while (left > 0 && cut.Count < MostPieces)
                {
                    double size = Math.Clamp(grady * Math.Exp(ShardSpread * Normal(r)), 0.001, 0.6 * length);
                    double aspect = U(r, 1, 3);
                    double lx = size * Math.Sqrt(aspect), ly = size / Math.Sqrt(aspect);
                    cut.Add((lx, ly, Math.Clamp(x + U(r, -0.5, 0.5) * PatchM, band, length),
                             y + U(r, -0.5, 0.5) * PatchM));
                    left -= lx * ly * (lx / ly >= 4 ? 1 : 0.75);
                }
            }
        cut.Sort((p, q) => Math.Max(q.Lx, q.Ly).CompareTo(Math.Max(p.Lx, p.Ly)));
        for (int i = 0; i < cut.Count; i++)
        {
            var (lx, ly, x, y) = cut[i];
            bool rings = i < MostShards && Math.Max(lx, ly) >= 0.004;
            var f = AddFrag(sim, lx / ly >= 4 ? Kind.Sliver : Kind.Shard, lx, ly, x, Math.Min(y, diameter), x, ref ignore, fine: !rings);
            f.Mass *= scale;
            f.Y = y;
        }

        // The buffer first, so the contacts go straight into it: the last piece is down within the bottle's
        // length over its speed and a fine's hop; a second and a half more for the bounces and the slides.
        var y0 = new double[(int)((Math.Min(1.0, length / v + 0.6 * v / G) + 1.5) * rate)];
        sim.Out = y0; sim.OutT0 = -0.01; sim.Rate = rate;
        var pieces = new List<Frag>();

        // The strike: the whole bottle's change of speed, half its impulse before the wall goes, its image under
        // the floor as far below as the bottle's middle is above it.
        double volume = Math.PI * a * a * length;
        double centre = endFirst ? 0.5 * length * Math.Sin(tilt) + a * Math.Cos(tilt) : a;
        Hit(sim, sim.GroundClicks, 0, s.BulletKg, volume, 0.5 * v, sim.GroundEStar, 0.005, 0, sim.GroundImage,
            struck, null, -1, t, sizeMass: s.BulletKg, tag: TagStrike, centre: centre);
        // And the wall it lands on, pushed by that half impulse: a plate under a point force radiates
        // rho0 F / (2 pi m'' r) below coincidence (Cremer and Heckl, as the pane's strike). The wall's point
        // impedance 8 m'' sqrt(B / m'') would stop the bottle's mass in m / Z; it gives way at the peak, so the
        // force is a pulse half that long with half the impulse and the whole blow's peak. The knock under the
        // shatter.
        if (Want("strike"))
        {
            double struckWall = struck == bottom ? bottom.H : t, m2 = Density * struckWall;
            double tauWall = 0.5 * s.BulletKg / (8 * m2 * BendRoot(struckWall));
            RenderClick(new Click(0, Rho0 * 0.5 * s.BulletKg * v / (2 * Math.PI * m2), tauWall, 0, 0, true, TagStrike),
                        y0, rate, sim.OutT0);
        }

        // The crack front from the strike, kicking each piece loose as it passes; each piece is then still falling
        // and meets the floor when the height it was at closes at the bottle's speed.
        // (A shard that lands hard enough breaks again, and its pieces join the list as they are made.)
        double sinTilt = Math.Sin(tilt), cosTilt = Math.Cos(tilt);
        foreach (var f in sim.Frags.ToArray())
        {
            double along = Math.Abs(f.X - strikeX);
            double around = f == bottom || f == top ? 0 : Math.Abs(f.Y / Math.Max(1e-3, a) - strikeAround);
            double fromStrike = f == bottom || f == top ? along : StrikeDistance(f.X, f.Y, a, strikeX, strikeAround);
            double crack = fromStrike / CrackSpeed;
            double size = Math.Max(f.Lx, f.H);
            double kick = strainRate * BlowSpread(a, fromStrike) * size * U(r, 0.5, 1.0);
            double faceOn = U(r, 0.3, 1);
            double vol = f == top ? Math.PI * a * a * band : VolumeOf(f, faceOn);
            double extent = Math.Sqrt(f.Area / Math.PI);
            double amp = Rho0 * vol * kick * 0.6 / (4 * Math.PI * C0) * Sign(r);
            sim.Emit(sim.GroundClicks, new Click(crack, amp, Math.Max(size / CrackSpeed, 2 * extent / C0), -1,
                                                 0.6 * size / C0, false, TagKick));
            f.Born = true;
            f.Events.Add((crack, 0, 0, 1, 0));
            if (f.Hz.Length > 0)
                f.Events.Add((crack, RingShare * 0.5 * f.Mass * kick * kick, size / CrackSpeed, -1, 0));

            // Its height above the floor when the bottle struck: along the tilt, and round the bottle for the wall.
            double height = along * sinTilt + a * (1 - Math.Cos(Math.Min(around, 2 * Math.PI - around))) * cosTilt;
            double land = crack + height / v + 0.0005;
            double down = v * U(r, 0.6, 1.0);
            // Along the floor, what the bottle was going there still, less what the strike's friction took.
            double side = kick + slip * U(r, 0.6, 1.0) + v * U(r, 0.05, 0.4);
            if (f == struck) { land = 0.0005; down = 0.5 * v; }
            if (f.Hz.Length == 0 && Math.Max(f.Lx, f.Ly) < 0.004)
            {
                // A fine: thrown off the crack faces, a tick where it comes down and a hop.
                double up = U(r, 0, 0.3) * v;
                ArriveAndSettle(sim, null, land + 2 * up / G, f.Mass, f.Area * f.H * 2, down * U(r, 0.3, 1), side, 0.0003, f.H);
                continue;
            }
            double ringVolume = f == top ? vol : VolumeOf(f, U(r, 0, 1));
            ArriveAndSettle(sim, f, land, f.Mass, ringVolume, down, side, 0.0005, f.H, pieces);
            if (f == top) f.GroundH = a;
        }

        if (Want("modes")) AllModes(sim.Frags.FindAll(p => p.OnGround), y0, rate, -0.01, landing: true);
        return Trim(y0, rate);
    }

    /// <summary>
    /// A ring of glass of radius <paramref name="radius"/> and wall <paramref name="wall"/>: its inextensional
    /// modes, f_n = sqrt(D / (rho h)) / (2 pi a^2) n (n^2 - 1) / sqrt(n^2 + 1) (Love, section 293), each a
    /// pair split a few parts in a thousand by the ring's irregularity (Rayleigh, The Theory of Sound, I,
    /// section 68), up to <see cref="TopHz"/>; radiating as a free piece of its own area.
    /// </summary>
    private static void BuildRing(Frag f, double radius, double wall)
    {
        var r = new Random((int)(f.Area * 1e7 + radius * 1e5) & 0x7fffffff);
        var hz = new List<double>();
        for (int n = 2; n < 12; n++)
        {
            double fn = BendRoot(wall) / (2 * Math.PI * radius * radius) * n * (n * n - 1) / Math.Sqrt(n * n + 1);
            if (fn > TopHz) break;
            hz.Add(fn * (1 - 0.002 * U(r, 0.5, 1.5)));
            hz.Add(fn * (1 + 0.002 * U(r, 0.5, 1.5)));
        }
        hz.Sort();
        f.Hz = hz.ToArray();
        f.Count = new double[f.Hz.Length];
        Array.Fill(f.Count, 1.0);
        Radiate(f);
    }

    /// <summary>How far a point of the wall is from the strike, along the bottle and round it.</summary>
    private static double StrikeDistance(double x, double y, double a, double strikeX, double strikeAround)
    {
        double around = Math.Abs(y / Math.Max(1e-3, a) - strikeAround) % (2 * Math.PI);
        double arc = a * Math.Min(around, 2 * Math.PI - around);
        return Math.Sqrt(Sq(x - strikeX) + arc * arc);
    }

    /// <summary>
    /// The blow's strain rate at a distance from the strike, as a share of v / a there. A pane's pieces widen in
    /// proportion to their distance from the hole (its radial cracks, <see cref="Sector"/>), and Grady's size goes
    /// as the strain rate to the power -2/3, so the rate goes as the distance to the power -3/2 beyond the bottle's
    /// radius, where the blow is.
    /// </summary>
    private static double BlowSpread(double a, double d) => Math.Pow(a / Math.Max(a, d), 1.5);

    /// <summary>Grady's fragment size for a dynamic fragmentation at a strain rate.</summary>
    private static double GradySize(double strainRate)
        => Math.Pow(Math.Sqrt(24) * ToughnessPaRootM / (Density * Math.Sqrt(YoungsPa / Density) * strainRate), 2.0 / 3);
}
