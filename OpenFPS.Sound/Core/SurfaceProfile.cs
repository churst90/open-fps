using OpenFPS.Materials;

namespace OpenFPS.Sound.Core;

/// <summary>
/// A floor's height over the world, metres, from its roughness (docs/CONTACT_IN_TIME.md stage 1; the floor's finish and
/// the thing's own face, section 10): the same
/// spot is the same bump every time, and a thing moving faster meets the same bumps sooner. It is a self-affine
/// surface, as most real ones are (Persson et al., J. Phys.: Condens. Matter 17 (2005) R1): below the roll-off
/// wavelength its amplitude falls as the wavelength to the Hurst exponent, above it the spectrum is flat, so the
/// biggest bumps are about the roll-off's size. The roll-off is the cut-off the roughness was measured to (ISO 4288),
/// and the roughness itself (<see cref="MaterialProperties.RoughnessMm"/>, Ra) sets the level of everything below it.
/// Built from octaves of smoothed lattice noise, each turned and shifted by the seed, so nothing lines up on a grid.
/// </summary>
public sealed class SurfaceProfile
{
    /// <summary>The Hurst exponent: 0.7 to 0.9 for nearly every surface Persson et al. collect (2005, section 3).</summary>
    public const float Hurst = 0.8f;

    /// <summary>The finest wavelength carried, metres: at a metre a second it is 5 kHz, and finer bumps are smaller
    /// than any contact that would feel them one at a time.</summary>
    public const double FinestMetres = 0.0002;

    /// <summary>The longest wavelength carried, metres, past which a floor is level as far as a contact can tell.</summary>
    public const double LongestMetres = 0.4;

    private readonly double[] _wavelength;
    private readonly double[] _amplitude;
    private readonly double[] _cos, _sin, _shiftX, _shiftY;
    private readonly ulong _seed;

    /// <summary>The roughness's RMS height below the cut-off, metres (Rq, about 1.25 Ra for a Gaussian surface).</summary>
    public double RqMetres { get; }

    /// <summary>The cut-off the roughness is measured to and the profile rolls off at, metres.</summary>
    public double CutoffMetres { get; }

    /// <summary>The RMS of the profile's second derivative, 1/m: what a summit's radius of curvature is about the
    /// inverse of, so the contact's Hertz radius when a flat face rests on the summits.</summary>
    public double CurvatureRms { get; }

    /// <summary>The pieces the floor is laid in, if it is: their joints and their levels add to the roughness.</summary>
    public FloorJoints Joints { get; }

    public SurfaceProfile(MaterialProperties material, int seed) : this(material.RoughnessMm, seed)
    {
    }

    /// <summary>A floor's profile from the roughness its finish gives it (<see cref="FloorBuild.RoughnessMm"/>).</summary>
    public SurfaceProfile(FloorBuild floor, int seed) : this(floor.RoughnessMm, seed)
    {
        Joints = floor.Joints;
    }

    /// <summary>What a thing feels on a floor: the two faces' roughness together, their RMS heights summed in power, as
    /// a rolling contact's relative roughness is (Edwards et al., arXiv:2105.04365, 2021, eq. 1) and as ContactNoise
    /// sums them.</summary>
    public SurfaceProfile(FloorBuild floor, MaterialProperties item, int seed)
        : this(MathF.Sqrt(floor.RoughnessMm * floor.RoughnessMm + item.RoughnessMm * item.RoughnessMm), seed)
    {
        Joints = floor.Joints;
    }

    private SurfaceProfile(float roughnessMm, int seed)
    {
        double ra = Math.Max(1e-7, roughnessMm * 1e-3);
        RqMetres = 1.25 * ra;
        CutoffMetres = Cutoff(ra);
        _seed = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL;

        var wavelengths = new List<double>();
        for (double w = CutoffMetres; w >= FinestMetres; w *= 0.5) wavelengths.Insert(0, w);
        for (double w = CutoffMetres * 2; w <= LongestMetres; w *= 2) wavelengths.Add(w);
        int n = wavelengths.Count;
        _wavelength = wavelengths.ToArray();
        _amplitude = new double[n];
        _cos = new double[n];
        _sin = new double[n];
        _shiftX = new double[n];
        _shiftY = new double[n];
        double rough = 0;
        for (int i = 0; i < n; i++)
        {
            double w = _wavelength[i];
            // Self-affine below the roll-off; a flat spectrum above it is an octave's variance falling as 1/w.
            _amplitude[i] = w <= CutoffMetres * 1.0001 ? Math.Pow(w / CutoffMetres, Hurst) : Math.Sqrt(CutoffMetres / w);
            if (w <= CutoffMetres * 1.0001) rough += _amplitude[i] * _amplitude[i];
            double angle = Unit(Hash(_seed, i, -1, 7)) * Math.Tau;
            _cos[i] = Math.Cos(angle);
            _sin[i] = Math.Sin(angle);
            _shiftX[i] = Unit(Hash(_seed, i, -2, 11)) * 1024;
            _shiftY[i] = Unit(Hash(_seed, i, -3, 13)) * 1024;
        }
        // One octave's own variance, the same for every octave: measured once on a fixed set of points.
        double octave = 0;
        const int samples = 4096;
        for (int k = 0; k < samples; k++)
        {
            double v = Lattice(0, k * 0.6180339887, k * 0.3247179572);
            octave += v * v;
        }
        octave /= samples;
        double scale = RqMetres / Math.Sqrt(Math.Max(1e-12, rough * octave));
        for (int i = 0; i < n; i++) _amplitude[i] *= scale;

        double curvature = 0;
        const double step = FinestMetres / 8;
        for (int k = 0; k < samples; k++)
        {
            double x = k * 0.013, y = k * 0.0071;
            double c = (Height(x + step, y) - 2 * Height(x, y) + Height(x - step, y)) / (step * step);
            curvature += c * c;
        }
        CurvatureRms = Math.Sqrt(curvature / samples);
    }

    /// <summary>The height at (<paramref name="x"/>, <paramref name="y"/>) on the floor's plane, metres, about zero.</summary>
    public double Height(double x, double y)
    {
        double h = 0;
        for (int i = 0; i < _wavelength.Length; i++)
        {
            double u = (x * _cos[i] - y * _sin[i]) / _wavelength[i] + _shiftX[i];
            double v = (x * _sin[i] + y * _cos[i]) / _wavelength[i] + _shiftY[i];
            h += _amplitude[i] * Lattice(i, u, v);
        }
        return Joints.Laid ? h + Laid(x, y) : h;
    }

    /// <summary>The height a laid floor's pieces add at (x, y): the piece's own level, or in a joint the lower of the
    /// two pieces beside it less the joint's depth.</summary>
    private double Laid(double x, double y)
    {
        double pitch = Joints.PitchMetres, half = 0.5 * Joints.WidthMetres;
        double fx = x / pitch, fy = y / pitch;
        long ix = (long)Math.Floor(fx), iy = (long)Math.Floor(fy);
        double dx = (fx - ix) * pitch, dy = (fy - iy) * pitch;
        double level = Piece(ix, iy);
        bool joint = false;
        if (dx < half || dx > pitch - half)
        {
            level = Math.Min(level, Piece(dx < half ? ix - 1 : ix + 1, iy));
            joint = true;
        }
        if (dy < half || dy > pitch - half)
        {
            level = Math.Min(level, Piece(ix, dy < half ? iy - 1 : iy + 1));
            joint = true;
        }
        return joint ? level - Joints.DepthMetres : level;
    }

    /// <summary>One piece's level, evenly within half the step either way.</summary>
    private double Piece(long ix, long iy) => Signed(Hash(_seed, -17, ix, iy)) * 0.5 * Joints.StepMetres;

    /// <summary>
    /// The sampling length ISO 4288 measures a roughness over, by how rough it is: 0.25 mm up to Ra 0.1 µm, 0.8 mm to
    /// 2 µm, 2.5 mm to 10 µm, 8 mm to 80 µm. A floor rougher than the standard's last row (concrete's half
    /// millimetre) takes the next step of the same series, 25 mm.
    /// </summary>
    public static double Cutoff(double raMetres)
    {
        double microns = raMetres * 1e6;
        if (microns <= 0.1) return 0.00025;
        if (microns <= 2) return 0.0008;
        if (microns <= 10) return 0.0025;
        if (microns <= 80) return 0.008;
        return 0.025;
    }

    /// <summary>Smoothed lattice noise, -1 to 1: hashed corner values blended by the quintic fade, so its slope and
    /// curvature are continuous and a contact riding it feels no step.</summary>
    private double Lattice(int octave, double u, double v)
    {
        double fu = Math.Floor(u), fv = Math.Floor(v);
        long iu = (long)fu, iv = (long)fv;
        double tu = u - fu, tv = v - fv;
        double a = Signed(Hash(_seed, octave, iu, iv));
        double b = Signed(Hash(_seed, octave, iu + 1, iv));
        double c = Signed(Hash(_seed, octave, iu, iv + 1));
        double d = Signed(Hash(_seed, octave, iu + 1, iv + 1));
        double su = Fade(tu), sv = Fade(tv);
        return a + (b - a) * su + (c - a) * sv + (a - b - c + d) * su * sv;
    }

    private static double Fade(double t) => t * t * t * (t * (t * 6 - 15) + 10);

    private static ulong Hash(ulong seed, long a, long b, long c)
    {
        ulong h = seed ^ ((ulong)a * 0xD6E8FEB86659FD93UL) ^ ((ulong)b * 0xA0761D6478BD642FUL) ^ ((ulong)c * 0xE7037ED1A0B428DBUL);
        h ^= h >> 32;
        h *= 0xD6E8FEB86659FD93UL;
        h ^= h >> 32;
        h *= 0xD6E8FEB86659FD93UL;
        h ^= h >> 32;
        return h;
    }

    private static double Unit(ulong h) => (h >> 11) * (1.0 / (1UL << 53));

    private static double Signed(ulong h) => Unit(h) * 2 - 1;
}
