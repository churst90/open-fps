using OpenFPS.Acoustics;
using OpenFPS.Materials;

namespace OpenFPS.Sound.Core;

/// <summary>
/// A body's modes, each a damped oscillator stepped exactly under the step's force held constant (its motion about
/// where that force would hold it is a decaying rotation), so a mode under a steady load stands still where the
/// load bends it and radiates nothing; heard from its velocity: a mode whose surface moves at v radiates
/// rho c sigma S v^2, which at a metre over a sphere is rho c v sqrt(sigma S / 4 pi).
/// </summary>
internal sealed class ModalBody
{
    private static readonly float AirDensity = Air.Reference.Density;
    private const float AirSpeed = AcousticConstants.SpeedOfSound;

    private readonly int _n;
    private readonly double[] _q, _v, _f, _held, _a11, _a12, _a21, _a22, _compliance, _radiation, _mass;
    private readonly float[][] _shape;
    // At each whole point, only the modes that move there: a cart's floor grid is still at its wheels.
    private readonly int[][] _movingAt;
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
        _q = new double[_n];
        _v = new double[_n];
        _f = new double[_n];
        _held = new double[_n];
        _a11 = new double[_n];
        _a12 = new double[_n];
        _a21 = new double[_n];
        _a22 = new double[_n];
        _compliance = new double[_n];
        _radiation = new double[_n];
        _mass = new double[_n];
        _shape = new float[_n][];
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
            _shape[k] = m.Shape;
        }
        _movingAt = new int[Points][];
        for (int p = 0; p < Points; p++)
        {
            var moving = new List<int>();
            for (int k = 0; k < _n; k++)
                if (_shape[k].Length == 1 || _shape[k][p] != 0f) moving.Add(k);
            _movingAt[p] = moving.ToArray();
        }
    }

    /// <summary>The surface's movement at a point (a fractional index into the points), metres, up positive.</summary>
    public double Displacement(double point)
    {
        if (Whole(point) is int p)
        {
            double at = 0;
            foreach (int k in _movingAt[p]) at += Shape(k, p) * _q[k];
            return at;
        }
        double sum = 0;
        for (int k = 0; k < _n; k++) sum += Shape(k, point) * _q[k];
        return sum;
    }

    /// <summary>How readily the modes give at a point to a blow, 1/kg: each mode's shape there squared over its
    /// modal mass, summed, the speed a newton-second leaves them with.</summary>
    public double InverseMass(double point)
    {
        double sum = 0;
        for (int k = 0; k < _n; k++)
        {
            double shape = Shape(k, point);
            sum += shape * shape / _mass[k];
        }
        return sum;
    }

    /// <summary>A force at a point for this step, added to what the other points take.</summary>
    public void Load(double point, double newtons)
    {
        if (Whole(point) is int p)
        {
            foreach (int k in _movingAt[p]) _f[k] += Shape(k, p) * newtons;
            return;
        }
        for (int k = 0; k < _n; k++) _f[k] += Shape(k, point) * newtons;
    }

    /// <summary>One step on under the step's forces; returns the pressure the modes radiate.</summary>
    public double Advance()
    {
        double heard = 0;
        if (_kicked)
        {
            // The speed heard is half a kick on, where it stands between this step's kick and the next's: still
            // when a steady load holds the mode.
            for (int k = 0; k < _n; k++)
            {
                _held[k] = _f[k] * _compliance[k];
                double kick = _f[k] / _mass[k] * _dt;
                double q = _q[k], v = _v[k] + kick;
                _q[k] = _a11[k] * q + _a12[k] * v;
                _v[k] = _a21[k] * q + _a22[k] * v;
                _f[k] = 0;
                heard += _radiation[k] * (_v[k] + 0.5 * kick);
            }
            return heard;
        }
        for (int k = 0; k < _n; k++)
        {
            double held = _f[k] * _compliance[k];
            _held[k] = held;
            double q = _q[k] - held, v = _v[k];
            _q[k] = held + _a11[k] * q + _a12[k] * v;
            _v[k] = _a21[k] * q + _a22[k] * v;
            _f[k] = 0;
            heard += _radiation[k] * _v[k];
        }
        return heard;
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
        for (int k = 0; k < _n; k++)
        {
            _held[k] = Shape(k, point) * newtons * _compliance[k];
            _q[k] = _held[k];
            _v[k] = Still(k);
            _f[k] = 0;
        }
    }

    /// <summary>Every mode still, where it hangs under the load: the settling is not heard.</summary>
    public void Quiet()
    {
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

    private int? Whole(double point)
    {
        int p = (int)point;
        return p == point && p >= 0 && p < Points ? p : null;
    }

    private double Shape(int k, double point)
    {
        var shape = _shape[k];
        if (shape.Length == 1) return shape[0];
        int i = Math.Clamp((int)point, 0, shape.Length - 2);
        double t = Math.Clamp(point - i, 0, 1);
        return shape[i] + (shape[i + 1] - shape[i]) * t;
    }
}
