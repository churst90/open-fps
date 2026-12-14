using System.Numerics;
using OpenFPS.Graphics;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>The eye's chromatic adaptation: the matrix a lit view is put through (docs/GRAPHICS.md, "White balance").</summary>
public class WhiteBalanceTests
{
    [Fact]
    public void White_light_is_left_alone()
    {
        var rows = WhiteBalance.Rows(Vector3.One, 0.9);
        for (int i = 0; i < 9; i++) Assert.Equal(WhiteBalance.Identity[i], rows[i], 4);
    }

    [Fact]
    public void Complete_adaptation_takes_the_lantern_to_white_at_its_own_luminance()
    {
        var lantern = ColourTemperature.Linear(Lamps.StreetKelvin);
        var seen = WhiteBalance.Through(WhiteBalance.Rows(lantern, 1.0), lantern);
        Assert.InRange(seen.X, 0.97f, 1.03f);
        Assert.InRange(seen.Y, 0.97f, 1.03f);
        Assert.InRange(seen.Z, 0.97f, 1.03f);
    }

    [Fact]
    public void The_degree_is_the_surround_by_day_and_less_in_the_dark()
    {
        Assert.InRange(WhiteBalance.Degree(100_000), 0.89, 0.91);
        Assert.True(WhiteBalance.Degree(20) < WhiteBalance.Degree(1000));
        Assert.InRange(WhiteBalance.Degree(20), 0.70, 0.78);
    }

    [Fact]
    public void An_illuminant_is_weighted_by_the_light_each_source_sends()
    {
        var lantern = ColourTemperature.Linear(Lamps.StreetKelvin);
        Assert.Equal(Vector3.One, WhiteBalance.Illuminant(1000, 0, lantern));
        Assert.Equal(lantern, WhiteBalance.Illuminant(0.0001, 20, lantern), new Vec(1e-3f));
        var half = WhiteBalance.Illuminant(20, 20, lantern);
        Assert.Equal((Vector3.One + lantern) / 2f, half, new Vec(1e-4f));
    }

    private sealed class Vec : IEqualityComparer<Vector3>
    {
        private readonly float _tolerance;
        public Vec(float tolerance) => _tolerance = tolerance;
        public bool Equals(Vector3 a, Vector3 b) => (a - b).Length() <= _tolerance;
        public int GetHashCode(Vector3 v) => 0;
    }
}
