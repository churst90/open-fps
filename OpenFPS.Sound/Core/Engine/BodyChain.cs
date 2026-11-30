using OpenFPS.Materials;
using OpenFPS.Physics;

namespace OpenFPS.Sound.Core;

/// <summary>
/// A flat sheet that radiates what a force put into it makes it move (lab: InertiaChain; docs/EXHAUST_CARDS.md section 23). Thickness,
/// area and perimeter in metres, the system loss factor of the treated sheet, and the metal's Young's modulus, density and Poisson ratio.
/// </summary>
public readonly record struct Plate(float ThicknessM, float AreaM2, float PerimeterM, float LossFactor, float YoungPa, float DensityKgM3, float Poisson)
{
    /// <summary>A car's bay and floor sheet: 0.75 mm steel (body-in-white gauge, 0.7 to 0.8 mm), a square metre (hood, firewall and floor
    /// panels run 0.5 to 1.5 m^2); loss factor 0.05, the order of a bitumen-treated sheet (a system figure, not the metal's). Assumed, not read from a car.</summary>
    public static readonly Plate CarSheet = new(0.75e-3f, 1f, 4f, 0.05f, 210e9f, 7850f, 0.3f);
    /// <summary>A cast block's wall, the same formulas for comparison only: 5 mm aluminium (water-jacket walls run 4 to 6 mm), a side face of
    /// 0.4 by 0.25 m, loss factor 0.05 (the block's own default, EngineSynth.DefaultBlockLossFactor).</summary>
    public static readonly Plate BlockWall = new(5e-3f, 0.1f, 1.3f, 0.05f, 70e9f, 2700f, 0.33f);

    public float MassPerArea => DensityKgM3 * ThicknessM;
    public float Bending => YoungPa * ThicknessM * ThicknessM * ThicknessM / (12f * (1f - Poisson * Poisson));
    /// <summary>Coincidence frequency, c^2 / (2 pi) sqrt(m'' / B').</summary>
    public float CriticalHz => Air.ReferenceSpeedOfSound * Air.ReferenceSpeedOfSound / (2f * MathF.PI) * MathF.Sqrt(MassPerArea / Bending);
    /// <summary>Longitudinal wave speed in the sheet, sqrt(E / (rho (1 - nu^2))).</summary>
    public float LongitudinalSpeed => MathF.Sqrt(YoungPa / (DensityKgM3 * (1f - Poisson * Poisson)));
    /// <summary>Bending modes per hertz, sqrt(3) A / (h c_L) (Cremer and Heckl; Fahy).</summary>
    public float ModalDensity => MathF.Sqrt(3f) * AreaM2 / (ThicknessM * LongitudinalSpeed);
    /// <summary>Where the modal overlap (loss factor x frequency x modes per hertz) reaches 1: above it the sheet answers as a field of modes, below it
    /// as a few separate ones and the statistical energy balance over-states the radiation.</summary>
    public float StatisticalHz => 1f / (LossFactor * ModalDensity);
}

/// <summary>
/// The car the engine is bolted into, sized from its own dimensions (docs/EXHAUST_CARDS.md section 24). The body-in-white is a quarter of the
/// curb mass (steel bodies of cars run 25 to 30 %), its sheet is the share of the outside box that is not glass, and its panels' loss factor is
/// the treated-sheet figure of <see cref="Plate.CarSheet"/>.
/// </summary>
public readonly record struct CarShell(float MassKg, float LengthM, float WidthM, float HeightM)
{
    public const float BodyMassShare = 0.25f;
    /// <summary>The share of the outside box's surface that is painted sheet: a car's glass is a quarter to a third of its sides and roof.</summary>
    public const float SteelShare = 0.7f;
    /// <summary>How much stiffer the body's attachment is than the mount it holds (the isolation rule: the receiver's mobility an order of magnitude under the isolator's).</summary>
    public const float IsolationRatio = 10f;
    public static readonly CarShell Compact = new(1200f, 4.2f, 1.75f, 1.45f);
    public float BodyMassKg => BodyMassShare * MassKg;
    public float PanelAreaM2 => SteelShare * 2f * (LengthM * WidthM + LengthM * HeightM + WidthM * HeightM);
}

/// <summary>
/// The engine shaking on its mounts into the car's sheet metal, as a pressure at a metre (lab: InertiaChain). Three steps, each from textbook
/// physics and no per-engine number.
/// (1) The engine on its mounts: a rigid mass M with a vertical and a roll mode, the mounts sized by static deflection (delta = 3 mm gives
/// 9.1 Hz, and a roll mode of 14 Hz, in the range powertrain-mount papers give: roll under 14 Hz, body modes above 30 to 35 Hz) and a damping ratio of 0.1 (rubber).
/// The force into the body is the mount's spring and damper force; above the mode it falls as (f_mode / f)^2.
/// (2) The sheet's mobility: an infinite plate's point mobility 1 / (8 sqrt(B' m'')) (Cremer and Heckl), flat in frequency, which is the mean of a finite plate's.
/// (3) The sheet's radiation: power in = F^2 Re(Y); the sheet's vibration energy is set by its loss factor (W = eta w M v^2); radiated power is sigma rho c A v^2
/// with Maidanik's sub-critical radiation efficiency, sigma = (P lambda_c / (pi^2 A)) ((1 - a^2) ln((1+a)/(1-a)) + 2a) / (1 - a^2)^1.5, a = sqrt(f / f_c);
/// then pressure at a metre in free field, p^2 = W rho c / (4 pi). Pressure per newton is |H|^2 = sigma (rho c)^2 / (32 pi eta w m'' sqrt(B' m'')).
/// Applied as a flat gain at 125 Hz, a shelf that follows its f^(-1/4) slope, and a high pass at the sheet's statistical frequency (12 dB per octave under it).
/// </summary>
public sealed class BodyChain
{
    public const float MountStaticDeflectionM = 0.003f;
    public const float MountDampingRatio = 0.1f;
    /// <summary>The complete engine's mass as a multiple of its bare block (the model's iron-fill envelope). Chosen so a 1.6 L four weighs the usual 100 kg; one rule for every engine.</summary>
    public const float EngineToBlockMass = 2.4f;
    /// <summary>The reference air's density times its speed of sound (about 415 Pa s/m).</summary>
    public static readonly float RoomRhoC = Air.Reference.Density * Air.ReferenceSpeedOfSound;

    private readonly float _dt;
    private readonly float _m, _k, _c, _kr, _cr, _inertia, _arm;
    private float _x, _v, _th, _w;
    private readonly float _gain;
    private float _shelfIn, _shelfOut;
    private readonly float _sA, _sB;
    private readonly double _b0, _b1, _b2, _a1, _a2;
    private double _z1, _z2;
    public Plate Sheet { get; }
    public CarShell? Shell { get; }
    // The body law's tilt: first-order sections whose slope follows the law's own exponent (a pink-filter cascade, one section an octave).
    private readonly float[] _tA = Array.Empty<float>(), _tB = Array.Empty<float>(), _tP = Array.Empty<float>(), _tIn = Array.Empty<float>(), _tOut = Array.Empty<float>();

    public BodyChain(float blockMassKg, float armM, float rate, Plate sheet, CarShell? shell = null)
    {
        Sheet = sheet;
        Shell = shell;
        _dt = 1f / rate;
        _m = blockMassKg * EngineToBlockMass;
        _arm = armM;
        _k = _m * Earth.StandardGravity / MountStaticDeflectionM;
        float wz = MathF.Sqrt(_k / _m);
        _c = 2f * MountDampingRatio * _m * wz;
        // The roll inertia of a solid sphere of the engine's mass at the block's radius; the mounts act at that radius.
        _inertia = 0.4f * _m * armM * armM;
        _kr = _k * armM * armM;
        _cr = _c * armM * armM;
        if (shell is { } sh)
        {
            // Body law: the tilt is the law's own slope between 63 and 250 Hz, the level its value at 125 Hz.
            float slope = MathF.Log(BodyPressure(sh, 250f) / BodyPressure(sh, 63f)) / MathF.Log(250f / 63f);
            int n = 8;
            _tA = new float[n]; _tB = new float[n]; _tP = new float[n]; _tIn = new float[n]; _tOut = new float[n];
            float k2t = 2f * rate, mag125 = 1f;
            for (int i = 0; i < n; i++)
            {
                float pHz = 16f * MathF.Pow(2f, i), zHz = pHz * MathF.Pow(2f, -slope);
                float a2 = 2f * MathF.PI * zHz, b2 = 2f * MathF.PI * pHz;
                _tA[i] = (1f + k2t / a2) / (1f + k2t / b2); _tB[i] = (1f - k2t / a2) / (1f + k2t / b2); _tP[i] = (1f - k2t / b2) / (1f + k2t / b2);
                mag125 *= MathF.Sqrt((1f + MathF.Pow(125f / zHz, 2f)) / (1f + MathF.Pow(125f / pHz, 2f)));
            }
            _gain = BodyPressure(sh, 125f) / mag125;
        }
        else
        _gain = MathF.Sqrt(PressureSquaredPerNewton(sheet, 125f)) / ShelfMagnitude(125f);
        // Shelf (1 + s/wz)/(1 + s/wp), bilinear.
        float k2 = 2f * rate, a = 2f * MathF.PI * ShelfZeroHz, b = 2f * MathF.PI * ShelfPoleHz;
        _sA = (1f + k2 / a) / (1f + k2 / b);
        _sB = (1f - k2 / a) / (1f + k2 / b);
        _shelfPole = (1f - k2 / b) / (1f + k2 / b);
        // Butterworth two-pole high pass at the sheet's statistical frequency.
        double w0 = 2 * Math.PI * Math.Min(shell is { } sh2 ? BodyStatisticalHz(sh2, sheet) : sheet.StatisticalHz, rate * 0.25f) / rate, cs = Math.Cos(w0), al = Math.Sin(w0) / (2 * Math.Sqrt(0.5));
        double a0 = 1 + al;
        _b0 = (1 + cs) / 2 / a0; _b1 = -(1 + cs) / a0; _b2 = _b0; _a1 = -2 * cs / a0; _a2 = (1 - al) / a0;
    }

    private readonly float _shelfPole;
    private const float ShelfZeroHz = 100f, ShelfPoleHz = 180f;
    private static float ShelfMagnitude(float f) => MathF.Sqrt((1f + f * f / (ShelfZeroHz * ShelfZeroHz)) / (1f + f * f / (ShelfPoleHz * ShelfPoleHz)));

    /// <summary>Panel modes of the whole body per hertz (the sheet's density times the panel area); the body answers as a field of modes above 1 / (eta n).</summary>
    public static float BodyStatisticalHz(CarShell sh, Plate p) => 1f / (p.LossFactor * (MathF.Sqrt(3f) * sh.PanelAreaM2 / (p.ThicknessM * p.LongitudinalSpeed)));

    /// <summary>The attachment's mobility (real part), m/s per N: |Y| = w / (R K) with K the mount's stiffness and R the isolation ratio, a stiffness-like point
    /// whose real part is its magnitude over root two (the phase of an infinite beam's or plate's point mobility, which a finite body's modes average to).</summary>
    public float AttachmentMobility(float f) => 2f * MathF.PI * f / (CarShell.IsolationRatio * _k * MathF.Sqrt(2f));

    /// <summary>Pressure at a metre per newton rms of mount force, Pa/N, by the energy balance over the body: power in F^2 Re(Y), the body's vibration energy
    /// P / (eta w) spread over its mass, radiated from its panel area with the sheet's sub-critical efficiency, then p^2 = W rho c / (4 pi).</summary>
    public float BodyPressure(CarShell sh, float f)
    {
        float w = 2f * MathF.PI * f;
        float sigma = RadiationEfficiency(Sheet, f);
        float pIn = AttachmentMobility(f);
        float p2 = RoomRhoC * RoomRhoC * sigma * sh.PanelAreaM2 * pIn / (4f * MathF.PI * Sheet.LossFactor * w * sh.BodyMassKg);
        return MathF.Sqrt(p2);
    }

    /// <summary>The roll mode of the engine on these mounts, Hz.</summary>
    public float RollHz => MathF.Sqrt(_kr / _inertia) / (2f * MathF.PI);
    public float BounceHz => MathF.Sqrt(_k / _m) / (2f * MathF.PI);
    public float EngineMassKg => _m;
    /// <summary>The mounts' stiffness, N/m (the weight over the static deflection).</summary>
    public float MountStiffnessNPerM => _k;

    /// <summary>Maidanik's sub-critical radiation efficiency of a baffled finite plate (Crocker, Handbook of Noise and Vibration Control), for f under f_c.</summary>
    public static float RadiationEfficiency(Plate p, float f)
    {
        float fc = p.CriticalHz;
        float al = MathF.Sqrt(MathF.Min(f / fc, 0.95f));
        float lambdaC = Air.ReferenceSpeedOfSound / fc;
        float br = (1f - al * al) * MathF.Log((1f + al) / (1f - al)) + 2f * al;
        float s = p.PerimeterM * lambdaC / (MathF.PI * MathF.PI * p.AreaM2) * br / MathF.Pow(1f - al * al, 1.5f);
        return MathF.Min(1f, s);
    }

    /// <summary>The infinite plate's point mobility, m/s per N (flat in frequency).</summary>
    public static float PointMobility(Plate p) => 1f / (8f * MathF.Sqrt(p.Bending * p.MassPerArea));

    /// <summary>Mean-square pressure at a metre per newton squared (rms), from a force at frequency f put into the sheet, Pa^2 / N^2.</summary>
    public static float PressureSquaredPerNewton(Plate p, float f)
    {
        float w = 2f * MathF.PI * f;
        float sigma = RadiationEfficiency(p, f);
        // p^2 = sigma (rho c)^2 Y / (4 pi eta w m'')
        return sigma * RoomRhoC * RoomRhoC * PointMobility(p) / (4f * MathF.PI * p.LossFactor * w * p.MassPerArea);
    }

    /// <summary>The share of an exciting force that gets into the body through the mounts, a force at f on a body of mass M on a spring and damper: |(k + j w c) / (k - M w^2 + j w c)|.</summary>
    public float Transmissibility(float f)
    {
        float w = 2f * MathF.PI * f;
        float re = _k - _m * w * w, im = w * _c;
        return MathF.Sqrt((_k * _k + im * im) / (re * re + im * im));
    }

    /// <summary>One sample: the torque that rocks the engine (the crank's reaction, net of the crank's own acceleration plus the inertia torque, N m) and the
    /// shaking force along the bore (the sum of the reciprocating inertia forces, N). Returns the pressure at a metre, Pa, and sets <see cref="ForceN"/>.</summary>
    public float Step(float rollTorqueNm, float shakeN)
    {
        // Semi-implicit Euler on the two modes.
        _v += (shakeN - _k * _x - _c * _v) / _m * _dt;
        _x += _v * _dt;
        _w += (rollTorqueNm - _kr * _th - _cr * _w) / _inertia * _dt;
        _th += _w * _dt;
        float force = _k * _x + _c * _v + (_kr * _th + _cr * _w) / _arm;
        ForceN = force;
        float s;
        if (Shell != null)
        {
            s = force;
            for (int i = 0; i < _tA.Length; i++)
            {
                float o = _tA[i] * s + _tB[i] * _tIn[i] - _tP[i] * _tOut[i];
                _tIn[i] = s; _tOut[i] = o; s = o;
            }
        }
        else
        {
            s = _sA * force + _sB * _shelfIn - _shelfPole * _shelfOut;
            _shelfIn = force; _shelfOut = s;
        }
        double xin = s * _gain;
        double y = _b0 * xin + _z1;
        _z1 = _b1 * xin - _a1 * y + _z2;
        _z2 = _b2 * xin - _a2 * y;
        return (float)y;
    }

    /// <summary>The force the mounts last gave the body, N.</summary>
    public float ForceN { get; private set; }
}
