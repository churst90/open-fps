using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// The clear sky's colour (docs/GRAPHICS.md, "Sky colour"): a table of a physical reference (tools/sky_chroma.py) by the
/// sun's height, the view's height and the angle between their bearings, read here by linear interpolation. The colour is
/// linear sRGB at luminance 1, so the Preetham luminance alone sets the brightness.
/// </summary>
public static partial class SkyChroma
{
    /// <summary>The sky's colour toward <paramref name="to"/> for the sun at <paramref name="sunTo"/> (both unit, game axes,
    /// y up), luminance 1. A sun below the horizon is read as on it; a view below, as on it.</summary>
    public static Vector3 Colour(Vector3 sunTo, Vector3 to)
    {
        double sun = Math.Asin(Math.Clamp(sunTo.Y, 0f, 1f)) * 180.0 / Math.PI;
        double view = Math.Asin(Math.Clamp(to.Y, 0f, 1f)) * 180.0 / Math.PI;
        double bearing = 0.0;
        double sx = sunTo.X, sz = sunTo.Z, vx = to.X, vz = to.Z;
        double sl = Math.Sqrt(sx * sx + sz * sz), vl = Math.Sqrt(vx * vx + vz * vz);
        if (sl > 1e-6 && vl > 1e-6)
            bearing = Math.Acos(Math.Clamp((sx * vx + sz * vz) / (sl * vl), -1.0, 1.0)) * 180.0 / Math.PI;

        (int i, double ti) = Find(SunHeights, sun);
        (int j, double tj) = Find(ViewHeights, view);
        (int k, double tk) = Find(Bearings, bearing);
        double r = 0, g = 0, b = 0;
        for (int a = 0; a < 2; a++)
            for (int c = 0; c < 2; c++)
                for (int d = 0; d < 2; d++)
                {
                    double w = (a == 0 ? 1 - ti : ti) * (c == 0 ? 1 - tj : tj) * (d == 0 ? 1 - tk : tk);
                    if (w == 0.0) continue;
                    int at = (((i + a) * ViewHeights.Length + (j + c)) * Bearings.Length + (k + d)) * 3;
                    r += w * Table[at] / 1000.0;
                    g += w * Table[at + 1] / 1000.0;
                    b += w * Table[at + 2] / 1000.0;
                }
        return new Vector3((float)r, (float)g, (float)b);
    }

    private static (int Lower, double Fraction) Find(float[] axis, double value)
    {
        if (value <= axis[0]) return (0, 0.0);
        if (value >= axis[^1]) return (axis.Length - 2, 1.0);
        int i = 0;
        while (value > axis[i + 1]) i++;
        return (i, (value - axis[i]) / (axis[i + 1] - axis[i]));
    }
}
