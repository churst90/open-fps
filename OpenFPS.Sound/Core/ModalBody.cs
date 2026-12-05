using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;

namespace OpenFPS.Sound.Core;

/// <summary>
/// A body's modes, each a damped oscillator stepped exactly under the step's force held constant (its motion about
/// where that force would hold it is a decaying rotation), so a mode under a steady load stands still where the
/// load bends it and radiates nothing; heard from its velocity: a mode whose surface moves at v radiates
/// rho c sigma S v^2, which at a metre over a sphere is rho c v sqrt(sigma S / 4 pi).
/// </summary>
/// <remarks>
/// A cart steps about 1,500 modes 192,000 times a second, and the client plays one live, so the loops are laid out
/// for the processor: the shapes packed by point and by mode, several modes stepped at once, and, on a body asked at
/// most of its points each step, every point's displacement worked out in one pass. Each displacement and each load
/// is still summed mode by mode in the same order, so the motion is what it was to the last bit; only the radiated
/// pressure is added a few modes at a time, which differs from adding them one by one by rounding.
/// </remarks>
internal sealed class ModalBody
{
    private static readonly float AirDensity = Air.Reference.Density;
    private const float AirSpeed = AcousticConstants.SpeedOfSound;
    private static readonly int Lanes = Vector<double>.Count;

    private readonly int _n;
    // The modes' arrays run on to a whole number of vectors; the modes past _n stand still and radiate nothing.
    private readonly int _padded;
    private readonly double[] _q, _v, _f, _held, _a11, _a12, _a21, _a22, _compliance, _radiation, _mass;
    // Each point's shape for every mode, 0 where the mode is still there: as doubles for loading a whole point, as the
    // models gave them (floats) for a point between two, which is interpolated in float as it always was.
    private readonly double[][] _atPoint;
    private readonly float[][] _atPointRaw;
    // The same, mode by mode: row k holds mode k's shape at every point, the points run on to a whole number of vectors.
    private readonly double[] _byMode;
    private readonly int _width;
    // At each point, the modes that move there and their shapes, for a point few modes reach.
    private readonly int[][] _movingAt;
    private readonly double[][] _movingShape;
    // Every whole point's displacement, worked out in one pass after a step when most points are asked for.
    private readonly double[] _displaced;
    private bool _displacedFresh, _displaceAll;
    private int _asked;
    private readonly int _span;
    private readonly bool _kicked;
    private readonly double _dt;

    public int Points { get; }

    /// <summary>How many modes it has.</summary>
    public int Count => _n;

    /// <summary>
    /// <paramref name="kicked"/>: each step's force is a kick to the modes' speed before they turn freely, rather
    /// than a force held through the turn. Held, a mode moves by v dt + a dt^2 / 2 and gains a dt on the force at
    /// the step's start, which against a contact stiffer than the mode gains energy by about (w dt)^2 / 2 a step,
    /// w the contact's own frequency on the mode's mass; kicked, the step is symplectic and keeps it. A tin's ring
    /// modes put two grams under a steel contact and chattered on their own; a carrier's bodies are kicked.
    /// </summary>
    public ModalBody(List<ItemModes.BodyMode> modes, double dt, bool kicked = false)
    {
        _kicked = kicked;
        _dt = dt;
        _n = modes.Count;
        _padded = (_n + Lanes - 1) / Lanes * Lanes;
        _q = new double[_padded];
        _v = new double[_padded];
        _f = new double[_padded];
        _held = new double[_padded];
        _a11 = new double[_padded];
        _a12 = new double[_padded];
        _a21 = new double[_padded];
        _a22 = new double[_padded];
        _compliance = new double[_padded];
        _radiation = new double[_padded];
        _mass = new double[_padded];
        Array.Fill(_mass, 1.0);
        var shapes = new float[_n][];
        Points = _n > 0 ? modes[0].Shape.Length : 1;
        for (int k = 0; k < _n; k++)
        {
            var m = modes[k];
            double w = 2 * Math.PI * m.Hz, zeta = Math.Min(0.5, m.Loss / 2);
            double wd = w * Math.Sqrt(1 - zeta * zeta), decay = Math.Exp(-zeta * w * dt);
            double c = Math.Cos(wd * dt), s = Math.Sin(wd * dt);
            _a11[k] = decay * (c + zeta * w / wd * s);
            _a12[k] = decay * s / wd;
            _a21[k] = -decay * w * w / wd * s;
            _a22[k] = decay * (c - zeta * w / wd * s);
            _compliance[k] = 1 / (m.ModalMass * w * w);
            _mass[k] = Math.Max(1e-9, m.ModalMass);
            _radiation[k] = AirDensity * AirSpeed * Math.Sqrt(m.RadiatingArea / (4 * Math.PI));
            shapes[k] = m.Shape;
        }

        // A mode with one shape value moves alike everywhere (a body's whole), so it is that value at every point. A
        // whole point's shape is the interpolation at it as it always was: at the last point that is the one before
        // plus the float step between them, which can differ from the last value in its last bit.
        _span = _n == 0 ? 1 : shapes.Max(s => s.Length);
        _atPoint = new double[_span][];
        _atPointRaw = new float[_span][];
        _movingAt = new int[_span][];
        _movingShape = new double[_span][];
        _width = (_span + Lanes - 1) / Lanes * Lanes;
        _byMode = new double[_n * _width];
        _displaced = new double[_width];
        for (int p = 0; p < _span; p++)
        {
            _atPoint[p] = new double[_padded];
            _atPointRaw[p] = new float[_n];
            var moving = new List<int>();
            for (int k = 0; k < _n; k++)
            {
                var shape = shapes[k];
                if (shape.Length != 1 && shape.Length != _span)
                    throw new ArgumentException("Every mode's shape is one value or one per point.", nameof(modes));
                _atPointRaw[p][k] = shape.Length == 1 ? shape[0] : shape[p];
                double at = shape.Length == 1 ? shape[0] : WholeShape(shape, p);
                _atPoint[p][k] = at;
                _byMode[k * _width + p] = at;
                if (shape.Length == 1 || shape[p] != 0f) moving.Add(k);
            }
            _movingAt[p] = moving.ToArray();
            _movingShape[p] = moving.Select(k => _atPoint[p][k]).ToArray();
        }
    }

    private static double WholeShape(float[] shape, int p)
    {
        int i = Math.Clamp(p, 0, shape.Length - 2);
        double t = Math.Clamp(p - i, 0, 1);
        return shape[i] + (shape[i + 1] - shape[i]) * t;
    }

    /// <summary>The surface's movement at a point (a fractional index into the points), metres, up positive.</summary>
    public double Displacement(double point)
    {
        if (Whole(point) is int p)
        {
            _asked++;
            if (_displaceAll)
            {
                if (!_displacedFresh) Displace();
                return _displaced[p];
            }
            var moving = _movingAt[p];
            var shape = _movingShape[p];
            double at = 0;
            for (int j = 0; j < moving.Length; j++) at += shape[j] * _q[moving[j]];
            return at;
        }
        Between(point, out var below, out var above, out double t);
        double sum = 0;
        for (int k = 0; k < _n; k++) sum += (below[k] + (above[k] - below[k]) * t) * _q[k];
        return sum;
    }

    /// <summary>How readily the modes give at a point to a blow, 1/kg: each mode's shape there squared over its
    /// modal mass, summed, the speed a newton-second leaves them with.</summary>
    public double InverseMass(double point)
    {
        Between(point, out var below, out var above, out double t);
        double sum = 0;
        for (int k = 0; k < _n; k++)
        {
            double shape = below[k] + (above[k] - below[k]) * t;
            sum += shape * shape / _mass[k];
        }
        return sum;
    }

    /// <summary>A force at a point for this step, added to what the other points take.</summary>
    public void Load(double point, double newtons)
    {
        // Most of a cart's rattling contacts are open on any step, and nothing added changes nothing.
        if (newtons == 0) return;
        if (Whole(point) is int p)
        {
            // A mode still at the point gains nothing either way; across a vector its nought is added exactly.
            var moving = _movingAt[p];
            if (moving.Length * Lanes < _padded)
            {
                var some = _movingShape[p];
                for (int j = 0; j < moving.Length; j++) _f[moving[j]] += some[j] * newtons;
                return;
            }
            var shape = _atPoint[p];
            var force = new Vector<double>(newtons);
            for (int k = 0; k < _padded; k += Lanes)
                (new Vector<double>(_f, k) + new Vector<double>(shape, k) * force).CopyTo(_f, k);
            return;
        }
        Between(point, out var below, out var above, out double t);
        for (int k = 0; k < _n; k++) _f[k] += (below[k] + (above[k] - below[k]) * t) * newtons;
    }

    /// <summary>One step on under the step's forces; returns the pressure the modes radiate.</summary>
    public double Advance()
    {
        // Asked at most points last step, every point is worked out in one pass this step.
        _displaceAll = 2 * _asked >= _span;
        _asked = 0;
        _displacedFresh = false;
        var heard = Vector<double>.Zero;
        if (_kicked)
        {
            // The speed heard is half a kick on, where it stands between this step's kick and the next's: still
            // when a steady load holds the mode.
            var dt = new Vector<double>(_dt);
            var half = new Vector<double>(0.5);
            for (int k = 0; k < _padded; k += Lanes)
            {
                var f = new Vector<double>(_f, k);
                (f * new Vector<double>(_compliance, k)).CopyTo(_held, k);
                var kick = f / new Vector<double>(_mass, k) * dt;
                var q = new Vector<double>(_q, k);
                var v = new Vector<double>(_v, k) + kick;
                var v1 = new Vector<double>(_a21, k) * q + new Vector<double>(_a22, k) * v;
                (new Vector<double>(_a11, k) * q + new Vector<double>(_a12, k) * v).CopyTo(_q, k);
                v1.CopyTo(_v, k);
                Vector<double>.Zero.CopyTo(_f, k);
                heard += new Vector<double>(_radiation, k) * (v1 + half * kick);
            }
            return Vector.Sum(heard);
        }
        for (int k = 0; k < _padded; k += Lanes)
        {
            var held = new Vector<double>(_f, k) * new Vector<double>(_compliance, k);
            held.CopyTo(_held, k);
            var q = new Vector<double>(_q, k) - held;
            var v = new Vector<double>(_v, k);
            var v1 = new Vector<double>(_a21, k) * q + new Vector<double>(_a22, k) * v;
            (held + new Vector<double>(_a11, k) * q + new Vector<double>(_a12, k) * v).CopyTo(_q, k);
            v1.CopyTo(_v, k);
            Vector<double>.Zero.CopyTo(_f, k);
            heard += new Vector<double>(_radiation, k) * v1;
        }
        return Vector.Sum(heard);
    }

    /// <summary>The fastest any mode's surface moves now, m/s.</summary>
    public double PeakSpeed()
    {
        double peak = 0;
        for (int k = 0; k < _n; k++) peak = Math.Max(peak, Math.Abs(_v[k]));
        return peak;
    }

    /// <summary>Every mode's speed scaled by <paramref name="share"/>, for letting a thing down.</summary>
    public void Hold(double share)
    {
        for (int k = 0; k < _n; k++) _v[k] *= share;
    }

    /// <summary>Every mode still where a steady force at one point holds it, as nothing else loads it.</summary>
    public void Rest(double point, double newtons)
    {
        _displacedFresh = false;
        Between(point, out var below, out var above, out double t);
        for (int k = 0; k < _n; k++)
        {
            _held[k] = (below[k] + (above[k] - below[k]) * t) * newtons * _compliance[k];
            _q[k] = _held[k];
            _v[k] = Still(k);
            _f[k] = 0;
        }
    }

    /// <summary>Every mode still, where it hangs under the load: the settling is not heard.</summary>
    public void Quiet()
    {
        _displacedFresh = false;
        for (int k = 0; k < _n; k++)
        {
            _q[k] = _held[k];
            _v[k] = Still(k);
            _f[k] = 0;
        }
    }

    /// <summary>The speed a mode holds still at under its load: none when the load is held through the step, half a
    /// kick back when kicked, so the kick brings it to rest at the step's middle and the turn back again.</summary>
    private double Still(int k) => _kicked ? -0.5 * _held[k] / (_compliance[k] * _mass[k]) * _dt : 0;

    /// <summary>
    /// Every whole point's displacement at once, mode by mode in order as one point's sum always was, but four points
    /// to a vector and four vectors in hand, so the sums do not wait on one another.
    /// </summary>
    private void Displace()
    {
        int width = _width, n = _n;
        var byMode = _byMode;
        int p = 0;
        for (; p + 4 * Lanes <= width; p += 4 * Lanes)
        {
            Vector<double> s0 = default, s1 = default, s2 = default, s3 = default;
            for (int k = 0, row = p; k < n; k++, row += width)
            {
                var q = new Vector<double>(_q[k]);
                s0 += new Vector<double>(byMode, row) * q;
                s1 += new Vector<double>(byMode, row + Lanes) * q;
                s2 += new Vector<double>(byMode, row + 2 * Lanes) * q;
                s3 += new Vector<double>(byMode, row + 3 * Lanes) * q;
            }
            s0.CopyTo(_displaced, p);
            s1.CopyTo(_displaced, p + Lanes);
            s2.CopyTo(_displaced, p + 2 * Lanes);
            s3.CopyTo(_displaced, p + 3 * Lanes);
        }
        for (; p < width; p += Lanes)
        {
            Vector<double> s = default;
            for (int k = 0, row = p; k < n; k++, row += width)
                s += new Vector<double>(byMode, row) * new Vector<double>(_q[k]);
            s.CopyTo(_displaced, p);
        }
        _displacedFresh = true;
    }

    private int? Whole(double point)
    {
        int p = (int)point;
        return p == point && p >= 0 && p < _span ? p : null;
    }

    /// <summary>The two points either side of a fractional one and how far between them it lies; a body of one point
    /// is that point everywhere.</summary>
    private void Between(double point, out float[] below, out float[] above, out double t)
    {
        if (_span == 1)
        {
            below = above = _atPointRaw[0];
            t = 0;
            return;
        }
        int i = Math.Clamp((int)point, 0, _span - 2);
        t = Math.Clamp(point - i, 0, 1);
        below = _atPointRaw[i];
        above = _atPointRaw[i + 1];
    }
}
