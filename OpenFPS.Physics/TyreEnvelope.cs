namespace OpenFPS.Physics;

/// <summary>A road's height near a wheel, metres above its plane, at a point <c>along</c> the wheel's path and
/// <c>across</c> it (positive to the left), both metres from the wheel's own reference.</summary>
public interface IRoadRelief
{
    float Height(float along, float across);
}

/// <summary>The steepest climb a road feature gives the front of a rolling tyre's patch (TyreEnvelope.Climb): how
/// far that climb lifts the wheel, metres; its steepest rise over distance; and the length it takes, metres. All
/// zero when the feature only falls away.</summary>
public readonly record struct EnvelopeClimb(float Rise, float PeakSlope, float RiseMetres);

/// <summary>
/// How a tyre swallows what it rolls over (docs/VEHICLE_PARTS.md stage 1): the tandem elliptical cam model of
/// Schmeitz (TU Delft thesis, 2004), the enveloping half of MF-Swift.
/// <para>
/// A rolling tyre does not follow the road's height point by point. Its tread wraps round a short obstacle, so
/// the wheel's centre rises over a distance a little shorter than a rigid wheel's and the same for every step
/// height; and a gap narrower than the contact patch is bridged. Two cams, each the lower half of a
/// superellipse (|x|/a_e)^c_e + (|z|/b_e)^c_e = 1, ride the road a distance l_s apart, each resting on the
/// highest point under it; the mean of their heights less b_e is the road the wheel feels, its effective
/// height. Across the tread, rows of such pairs each ride their own line, and their mean is taken, so a
/// cover or pothole narrower than the tyre is met by part of it.
/// </para>
/// <para>
/// The shape is the measured fit for the 205/60R15 passenger tyre at 2.2 bar, the same tyre whose Magic
/// Formula the grip uses (TyreMechanics): TNO's MF-Swift 6.2 property file TNO_car205_60R15.tir, as shipped
/// in github.com/Tencent/TAD_Sim and github.com/mathworks/Simscape-Vehicle-Templates. Its cam sizes are in
/// free radii and its contact length in deflection, so they carry to every size; its vertical stiffness is
/// carried by Rhyne's form, K = 0.00028 p sqrt(W D) + 3.45 kg/mm (Tire Science and Technology 33(3), 2005,
/// as quoted in teaching notes), taken as a ratio to the reference tyre's.
/// </para>
/// </summary>
public sealed class TyreEnvelope
{
    // TNO_car205_60R15.tir: free radius, nominal load and pressure, the load-deflection terms, the contact
    // length's root and linear terms (a = R0 (Q_RA2 rho/R0 + Q_RA1 sqrt(rho/R0)), the half length) and the
    // width's, the cams (ELLIPS_LENGTH, _HEIGHT, _ORDER, _SHIFT) and the tracks across the tread (_NWIDTH).
    private const float RefRadius = 0.3135f, RefLoad = 4000f, RefKPa = 220f, RefWidthMm = 205f;
    private const float RefStiffness = 209651.5f, QFz2 = 15.416f;
    private const float QRa1 = 0.6715f, QRa2 = 0.7308f, QRb1 = 1.0588f, QRb2 = -1.1863f;
    /// <summary>The cams' half-length and height in free radii, their order, and their spacing as a share of
    /// the contact length (TNO_car205_60R15.tir).</summary>
    public const float LengthRatio = 1.4634f, HeightRatio = 0.9551f, Order = 1.5257f, Shift = 0.8328f;
    /// <summary>Rows of cams across the tread (ELLIPS_NWIDTH).</summary>
    public const int Tracks = 10;
    /// <summary>The tallest step the fit was made for, metres (ELLIPS_MAX_STEP): over it the shape is carried
    /// beyond what was measured.</summary>
    public const float FittedStepMetres = 0.025f;

    /// <summary>Free radius, metres.</summary>
    public float FreeRadius { get; }
    /// <summary>The tyre's vertical stiffness at small deflection, newtons per metre.</summary>
    public float Stiffness { get; }
    /// <summary>How far the load presses the tyre in, metres.</summary>
    public float Deflection { get; }
    /// <summary>The contact patch's half length and half width, metres.</summary>
    public float HalfContactLength { get; }
    public float HalfContactWidth { get; }
    /// <summary>Each cam's half length (a_e) and height (b_e), metres, and the distance between a pair (l_s).</summary>
    public float CamHalfLength { get; }
    public float CamHeight { get; }
    public float CamSpacing { get; }

    /// <summary>Each cam's lower contour below its centre, every Step from -_reach to _reach steps.</summary>
    private readonly float[] _depth, _track;
    private readonly int _reach;
    /// <summary>Half the cams' spacing, in steps.</summary>
    private readonly int _halfSpacing;

    public TyreEnvelope(TyreSize size, float inflationKPa, float loadNewtons)
    {
        FreeRadius = size.UnloadedRadiusMetres;
        float diameterMm = 2000f * FreeRadius;
        float refDiameterMm = 2000f * RefRadius;
        Stiffness = RefStiffness * Rhyne(inflationKPa, size.WidthMm, diameterMm) / Rhyne(RefKPa, RefWidthMm, refDiameterMm);
        // F = Fz0 (q1 r + q2 r^2), r = rho / R0, with q1 from the linear stiffness (MF-Swift's load-deflection law).
        float q1 = Stiffness * FreeRadius / RefLoad;
        float f = MathF.Max(0f, loadNewtons) / RefLoad;
        float r = (-q1 + MathF.Sqrt(q1 * q1 + 4f * QFz2 * f)) / (2f * QFz2);
        Deflection = r * FreeRadius;
        float root = MathF.Sqrt(r);
        HalfContactLength = FreeRadius * (QRa2 * r + QRa1 * root);
        HalfContactWidth = MathF.Max(0.25f * size.WidthMm / 1000f, FreeRadius * (QRb2 * r + QRb1 * root));
        CamHalfLength = LengthRatio * FreeRadius;
        CamHeight = HeightRatio * FreeRadius;
        CamSpacing = 2f * Shift * HalfContactLength;

        // The contour every Step, so a sweep in the same steps moves each road point along it evenly.
        _reach = (int)(CamHalfLength / Step);
        _depth = new float[2 * _reach + 1];
        for (int k = -_reach; k <= _reach; k++) _depth[k + _reach] = CamDepth(k * Step);
        _halfSpacing = (int)MathF.Round(0.5f * CamSpacing / Step);
        _track = new float[Tracks];
        for (int k = 0; k < Tracks; k++) _track[k] = HalfContactWidth * (2f * (k + 0.5f) / Tracks - 1f);
    }

    /// <summary>Rhyne's vertical stiffness, kg/mm, for pressure in kPa, width and diameter in millimetres.</summary>
    private static float Rhyne(float kPa, float widthMm, float diameterMm) => 0.00028f * kPa * MathF.Sqrt(widthMm * diameterMm) + 3.45f;

    /// <summary>How far below its centre a cam's lower contour lies, <paramref name="x"/> metres from its middle.</summary>
    public float CamDepth(float x)
    {
        float s = MathF.Min(1f, MathF.Abs(x) / CamHalfLength);
        return CamHeight * MathF.Pow(1f - MathF.Pow(s, Order), 1f / Order);
    }

    /// <summary>A rigid wheel of the free radius over a step of <paramref name="h"/> metres: how far before the
    /// step's edge its centre starts to rise, metres (Schmeitz's basic curve length for a rigid wheel).</summary>
    public float RigidRise(float h) => MathF.Sqrt(MathF.Max(0f, FreeRadius * FreeRadius - (FreeRadius - h) * (FreeRadius - h)));

    /// <summary>
    /// The height the wheel feels with its contact centre at <paramref name="along"/>, metres, over
    /// <paramref name="road"/>: the mean of every cam's resting height less the cam's own. Zero on a flat road.
    /// </summary>
    public float EffectiveHeight(IRoadRelief road, float along)
    {
        float sum = 0f;
        for (int k = 0; k < Tracks; k++)
        {
            float y = _track[k];
            sum += Rest(road, along - _halfSpacing * Step, y) + Rest(road, along + _halfSpacing * Step, y);
        }
        return sum / (2 * Tracks) - CamHeight;
    }

    /// <summary>A cam's centre height at <paramref name="along"/> on track <paramref name="across"/>: it rests on
    /// whichever road point under its contour is highest relative to it.</summary>
    private float Rest(IRoadRelief road, float along, float across)
    {
        float best = float.NegativeInfinity;
        for (int i = 0; i < _depth.Length; i++)
        {
            float z = road.Height(along + (i - _reach) * Step, across) + _depth[i];
            if (z > best) best = z;
        }
        return best;
    }

    /// <summary>
    /// The front of the patch rolled across <paramref name="road"/> in millimetre steps: the leading cams' half of
    /// the wheel's effective height, its steepest slope (the wheel's vertical speed over its forward speed), and
    /// how much the climb that slope is in lifts it and over what length, from a hundredth of that lift to
    /// ninety-nine hundredths. The front of the patch meeting an edge is the strike; the back's push a patch
    /// later is a second, gentler one, and where the two overlap they break each other's climb into pieces.
    /// Only climbs: the road pushing the tyre up is what strikes it; where it falls away the wheel follows as
    /// its suspension lets it. Some milliseconds of work: never where sounds are placed.
    /// </summary>
    public EnvelopeClimb Climb(RoadRelief road)
    {
        var (from, to) = road.Extent;
        // The cams meet a feature this far before it and leave it this far after; a turned feature spans the tread.
        float reach = 0.5f * CamSpacing + 0.75f * CamHalfLength + 2f * HalfContactWidth;
        int n = (int)MathF.Ceiling((to - from + 2f * reach) / Step) + 1;
        // The road once on the grid, every track, wide enough for every cam at every position.
        int margin = _halfSpacing + _reach;
        int m = n + 2 * margin;
        float start = from - reach - margin * Step;
        var ground = _ground ??= new float[Tracks][];
        float low = float.PositiveInfinity, high = float.NegativeInfinity;
        for (int k = 0; k < Tracks; k++)
        {
            var g = ground[k] = ground[k] is { } had && had.Length >= m ? had : new float[m];
            for (int j = 0; j < m; j++)
            {
                g[j] = road.Height(start + j * Step, _track[k]);
                low = MathF.Min(low, g[j]); high = MathF.Max(high, g[j]);
            }
        }
        // Only the part of the contour within the road's whole range of height of the cam's bottom can rest on it.
        int span = 0;
        while (span < _reach && CamHeight - _depth[_reach + span + 1] <= high - low) span++;
        var w = _w = _w is { } had2 && had2.Length >= n ? had2 : new float[n];
        for (int i = 0; i < n; i++)
        {
            float sum = 0f;
            for (int k = 0; k < Tracks; k++)
            {
                var g = ground[k];
                int c = margin + i + _halfSpacing;
                float best = float.NegativeInfinity;
                for (int d = -span; d <= span; d++)
                {
                    float z = g[c + d] + _depth[_reach + d];
                    if (z > best) best = z;
                }
                sum += best - CamHeight;
            }
            w[i] = 0.5f * sum / Tracks;
        }
        int steep = -1;
        float most = 0f;
        for (int i = 1; i < n; i++)
        {
            float slope = (w[i] - w[i - 1]) / Step;
            if (slope > most) { most = slope; steep = i; }
        }
        if (steep < 0) return default;
        int lo = steep - 1, hi = steep;
        while (lo > 0 && w[lo - 1] < w[lo]) lo--;
        while (hi < n - 1 && w[hi + 1] > w[hi]) hi++;
        float rise = w[hi] - w[lo];
        int a = lo, b = hi;
        while (a < hi && w[a] - w[lo] < 0.01f * rise) a++;
        while (b > lo && w[b] - w[lo] > 0.99f * rise) b--;
        return new EnvelopeClimb(rise, most, MathF.Max(Step, (b + 1 - a) * Step));
    }

    /// <summary>How finely the cams' contour is laid out and <see cref="Climb"/> steps, metres.</summary>
    private const float Step = 0.001f;

    // Climb's scratch, kept by the thread: each climb fills what it reads, and fresh arrays were 4 MB a second of
    // garbage at a city login, 2026-12-10.
    [ThreadStatic] private static float[][]? _ground;
    [ThreadStatic] private static float[]? _w;
}
