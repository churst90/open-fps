namespace OpenFPS.Sound.Core;

/// <summary>
/// The air inside each tyre ringing, as the wheel carries it into the car (docs/VEHICLE_PARTS.md stage 1).
/// <para>
/// The torus of air has its first mode where one wavelength goes round it: f = c / L, L = 2 pi R_eff, with
/// R_eff the mean of the rim's radius and the tread's (Carlsson and Idoffsson, Chalmers 2022, eq. 2.1-2.3,
/// after O'Boy 2020), about 200 Hz on a car. The contact patch drives it. Rolling splits it into the wave
/// running with the tread and the one against it, (c - v) / L and (c + v) / L; on Choi's five tyres
/// (Purdue 2023, table 5.6) that predicts a split of 14 to 16 Hz at 30 mph, where 12 to 18 Hz was
/// measured, so the load's own split is inside it. The same tyres ring 5 to 11 % above c / L.
/// </para>
/// <para>
/// The cavity hardly radiates out of the tyre; its force at the hub goes through the suspension into the
/// body, so only the cabin hears it, and it rings on whatever the wheel takes from the road. Each peak
/// stands over that by a set amount: filling the cavity with foam took 5 to 10 dB off the rim's
/// acceleration at the two resonances (Cao and Bolton, Inter-Noise 2018), and the upper one, the vertical
/// mode, is the stronger at the hub (Choi 2023, figures 5.12 and 5.13). Choi's 208 Hz hub-force peak at
/// 30 mph is about 3 Hz wide at half power: a Q of about 70.
/// </para>
/// </summary>
public sealed class TyreCavity
{
    /// <summary>Each peak over the wheel's own sound at its centre, dB: the lower (fore-aft) and upper
    /// (vertical) waves, the two ends of Cao and Bolton's 5 to 10 dB.</summary>
    public const float LowerDb = 5f, UpperDb = 10f;
    /// <summary>Centre over half-power width of the hub-force peak (Choi 2023, figure 5.12).</summary>
    public const float Q = 70f;
    /// <summary>Samples between retunings as the speed changes.</summary>
    private const int Stride = 64;

    private readonly float _dt;
    private readonly float[] _length;
    private readonly float _gLower = MathF.Pow(10f, LowerDb / 20f) - 1f, _gUpper = MathF.Pow(10f, UpperDb / 20f) - 1f;
    // Per wheel and wave (2q lower, 2q+1 upper): band-pass coefficients (direct form II transposed) and state.
    private readonly float[] _b0, _a1, _a2, _z1, _z2;
    private int _due;

    /// <param name="meanRadiusMetres">Each wheel's cavity radius: half the rim's plus the tyre's, over two
    /// (<see cref="MeanRadius"/>).</param>
    public TyreCavity(float[] meanRadiusMetres, float sampleRate)
    {
        _dt = 1f / sampleRate;
        int n = meanRadiusMetres.Length;
        _length = new float[n];
        for (int q = 0; q < n; q++) _length[q] = 2f * MathF.PI * MathF.Max(0.05f, meanRadiusMetres[q]);
        _b0 = new float[2 * n]; _a1 = new float[2 * n]; _a2 = new float[2 * n];
        _z1 = new float[2 * n]; _z2 = new float[2 * n];
        Tune(0f);
    }

    /// <summary>The cavity's mean radius: halfway between the rim and the tread, metres.</summary>
    public static float MeanRadius(float rimRadiusMetres, float outerRadiusMetres) => 0.5f * (rimRadiusMetres + outerRadiusMetres);

    /// <summary>Wheel <paramref name="wheel"/>'s two waves' frequencies at <paramref name="speed"/> m/s, Hz.</summary>
    public (float Lower, float Upper) Hz(int wheel, float speed)
    {
        float v = MathF.Min(MathF.Abs(speed), 0.5f * AudioPhysics.SpeedOfSound);
        return ((AudioPhysics.SpeedOfSound - v) / _length[wheel], (AudioPhysics.SpeedOfSound + v) / _length[wheel]);
    }

    /// <summary>Retunes every <see cref="Stride"/> samples; call once a sample, before the wheels.</summary>
    public void Step(float speed)
    {
        if (--_due > 0) return;
        _due = Stride;
        Tune(speed);
    }

    private void Tune(float speed)
    {
        for (int q = 0; q < _length.Length; q++)
        {
            var (lo, hi) = Hz(q, speed);
            Set(2 * q, lo);
            Set(2 * q + 1, hi);
        }
    }

    private void Set(int k, float hz)
    {
        float w = 2f * MathF.PI * MathF.Min(hz, 0.45f / _dt) * _dt;
        float alpha = MathF.Sin(w) / (2f * Q), a0 = 1f + alpha;
        _b0[k] = alpha / a0;
        _a1[k] = -2f * MathF.Cos(w) / a0;
        _a2[k] = (1f - alpha) / a0;
    }

    /// <summary>Wheel <paramref name="wheel"/>'s sound <paramref name="x"/> with its cavity ringing on it.</summary>
    public float Process(int wheel, float x)
    {
        int k = 2 * wheel;
        return x + _gLower * Band(k, x) + _gUpper * Band(k + 1, x);
    }

    private float Band(int k, float x)
    {
        // Unit gain at the centre, b1 = 0 and b2 = -b0.
        float y = _b0[k] * x + _z1[k];
        _z1[k] = -_a1[k] * y + _z2[k];
        _z2[k] = -_b0[k] * x - _a2[k] * y;
        if (MathF.Abs(_z1[k]) < 1e-20f) _z1[k] = 0f;
        if (MathF.Abs(_z2[k]) < 1e-20f) _z2[k] = 0f;
        return y;
    }
}
