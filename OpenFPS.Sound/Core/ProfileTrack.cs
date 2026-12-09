namespace OpenFPS.Sound.Core;

/// <summary>
/// How high a body's underside sits over a <see cref="SurfaceProfile"/> as it moves along a straight line
/// (docs/CONTACT_IN_TIME.md stage 1). A body cannot reach into a hollow narrower than itself: a round one rides the
/// envelope of the floor under its own curvature (Rath, in The Sounding Object, 2003, the rolling model; the contact
/// filter of Thompson, Railway Noise and Vibration, 2009, chapter 5), a flat face rests on the highest summit under it.
/// The body touches along several lanes across its path (a bar's length, a face's width), each its own contact with
/// its own height, so a bar can land on one end and then the other.
/// Worked out on a grid along the line as the body gets there, and kept: the profile is fixed, so it never changes.
/// </summary>
public sealed class ProfileTrack
{
    /// <summary>The grid along the line, metres: half the profile's finest wavelength.</summary>
    public const double Step = SurfaceProfile.FinestMetres / 2;

    /// <summary>How far behind the start the grid begins, metres, for a body that slips back a little.</summary>
    private const double Behind = 0.05;

    private readonly SurfaceProfile _floor;
    private readonly double _x0, _y0, _dx, _dy;
    private readonly float[] _across;
    private readonly double _radius, _halfFlat;
    private readonly int _reach;
    private readonly double _behind;
    private readonly double[] _drop;
    private readonly List<double>[] _raw;
    private readonly List<double>[] _height;

    /// <param name="floor">The floor's surface.</param>
    /// <param name="x0">Where the line starts, the floor's own x, metres.</param>
    /// <param name="y0">Where the line starts, the floor's own y, metres.</param>
    /// <param name="heading">The line's direction, radians from the floor's x axis.</param>
    /// <param name="across">Each lane's offset to the left of the line, metres.</param>
    /// <param name="radius">A round body's radius, metres; zero for a flat face.</param>
    /// <param name="flatLength">A flat face's length along the line, metres.</param>
    public ProfileTrack(SurfaceProfile floor, double x0, double y0, double heading, float[] across, float radius, float flatLength)
    {
        _floor = floor;
        _x0 = x0;
        _y0 = y0;
        _dx = Math.Cos(heading);
        _dy = Math.Sin(heading);
        _across = across.Length > 0 ? across : new[] { 0f };
        _radius = radius;
        _halfFlat = 0.5 * flatLength;
        if (radius > 0f)
        {
            // Past this the body's own curve is higher than any summit can be: eight RMS heights covers the profile.
            // A laid floor adds its pieces' step, and as much of a joint's depth as the body can sink into its width.
            double depth = 8 * floor.RqMetres;
            var joints = floor.Joints;
            if (joints.Laid)
            {
                double half = Math.Min(radius, 0.5 * joints.WidthMetres);
                double sag = radius - Math.Sqrt(radius * radius - half * half);
                depth += joints.StepMetres + Math.Min(joints.DepthMetres, sag);
            }
            double reach = depth < radius ? Math.Sqrt(depth * (2 * radius - depth)) : radius;
            _reach = Math.Max(1, (int)Math.Ceiling(reach / Step));
            _drop = new double[_reach + 1];
            for (int d = 0; d <= _reach; d++)
            {
                double along = Math.Min(radius, d * Step);
                _drop[d] = radius - Math.Sqrt(Math.Max(0, radius * radius - along * along));
            }
        }
        else
        {
            _reach = Math.Max(0, (int)Math.Round(_halfFlat / Step));
            _drop = Array.Empty<double>();
        }
        // A flat face has lain on the floor behind its middle all along: with the grid starting at its middle, its
        // first half length rode the one highest summit ahead and nothing behind, a basket silent for 17 cm. A round
        // body's reach is its own few millimetres, and the carts' approved renders keep their grid.
        _behind = radius > 0f ? Behind : Behind + _reach * Step;
        _raw = new List<double>[_across.Length];
        _height = new List<double>[_across.Length];
        for (int l = 0; l < _raw.Length; l++)
        {
            _raw[l] = new List<double>();
            _height[l] = new List<double>();
        }
    }

    /// <summary>The lanes the body touches along.</summary>
    public int Lanes => _across.Length;

    /// <summary>Each lane's underside height at <paramref name="along"/> metres along the line.</summary>
    public void At(double along, Span<double> heights)
    {
        double g = (along + _behind) / Step;
        int i = Math.Max(0, (int)Math.Floor(g));
        double t = Math.Clamp(g - i, 0, 1);
        Fill(i + 1);
        for (int l = 0; l < _across.Length; l++)
        {
            var h = _height[l];
            heights[l] = h[i] + (h[i + 1] - h[i]) * t;
        }
    }

    private void Fill(int index)
    {
        while (_height[0].Count <= index)
        {
            int i = _height[0].Count;
            Raw(i + _reach);
            int from = Math.Max(0, i - _reach);
            for (int l = 0; l < _across.Length; l++)
            {
                var raw = _raw[l];
                double top = double.NegativeInfinity;
                for (int j = from; j <= i + _reach; j++)
                {
                    double h = raw[j];
                    if (_drop.Length > 0) h -= _drop[Math.Abs(j - i)];
                    if (h > top) top = h;
                }
                _height[l].Add(top);
            }
        }
    }

    private void Raw(int index)
    {
        for (int l = 0; l < _across.Length; l++)
        {
            var raw = _raw[l];
            while (raw.Count <= index)
            {
                double s = raw.Count * Step - _behind;
                double x = _x0 + s * _dx - _across[l] * _dy;
                double y = _y0 + s * _dy + _across[l] * _dx;
                raw.Add(_floor.Height(x, y));
            }
        }
    }
}
