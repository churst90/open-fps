using System.Diagnostics;
using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Environment;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Systems;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The leaf-litter layer (docs/PHYSICS_BOUNDARY.md 5.3 and 18.20, step 6): dry broadleaf litter from
/// tree cover, the measured lift band, wet litter held, the carry, determinism, seeding from the land
/// cover and the step's cost on a city's worth of cover.
/// </summary>
public class LitterFieldTests
{
    private readonly ITestOutputHelper _o;
    public LitterFieldTests(ITestOutputHelper o) => _o = o;

    private static GroundPatch Patch(float x0, float z0, int nx, int nz, float cell = 2f, string material = "Foliage")
    {
        var cells = new byte[nx * nz];
        var materials = new[] { material };
        return new GroundPatch(x0, z0, nx, nz, cell, cells, materials);
    }

    private static WindWeather Wind(float speed, float fromDegrees = 180f)
        => WindWeather.Steady(speed, fromDegrees, 0f);

    private static float SumCover(LitterField field, float x0, float z0, float x1, float z1)
    {
        float sum = 0f;
        for (float x = x0; x <= x1; x += 2f)
            for (float z = z0; z <= z1; z += 2f) sum += field.CoverAt(x, z);
        return sum;
    }

    [Fact]
    public void TreeCoverBecomesDryBroadleafLitter()
    {
        var field = LitterField.Seed(new[] { Patch(0f, 0f, 20, 20) });
        Assert.True(field.LitterCells > 0);
        Assert.True(field.TryAt(10f, 10f, out var kind, out float cover, out float depth, out float moisture, out _));
        _o.WriteLine($"{field.LitterCells} cells of litter, a cell's cover {cover:F2}, depth {depth:F3} m, moisture {moisture:F2}");
        Assert.Equal(LitterKind.LeafLitter, kind);
        Assert.Equal(1f, cover);
        Assert.InRange(depth, 0.03f, 0.05f);
        Assert.Equal(0f, moisture);

        var dry = LitterField.Seed(new[] { Patch(0f, 0f, 20, 20, material: "Grass") });
        Assert.Equal(0, dry.LitterCells);
    }

    [Fact]
    public void DryLitterLiftsOnlyOverTheMeasuredThreshold()
    {
        var still = LitterField.Seed(new[] { Patch(0f, 0f, 60, 60) });
        still.Step(Wind(0f), null, 1000.0);
        Assert.Equal(0f, still.LiftedLastStep);

        // 6 m/s at ten metres is 0.6 m/s at 0.1 m: under the lowest measured threshold.
        var under = LitterField.Seed(new[] { Patch(0f, 0f, 60, 60) });
        under.Step(Wind(6f), null, 1000.0);
        _o.WriteLine($"6 m/s ten-metre wind: surface {WindField.MeanAt(6f, LitterField.LiftHeightMetres):F2} m/s, lifted {under.LiftedLastStep:F2}");
        Assert.Equal(0f, under.LiftedLastStep);

        // 25 m/s at ten metres is 2.5 m/s at 0.1 m: every cell is over its threshold.
        var over = LitterField.Seed(new[] { Patch(0f, 0f, 60, 60) });
        over.Step(Wind(25f), null, 1000.0);
        _o.WriteLine($"25 m/s ten-metre wind: surface {WindField.MeanAt(25f, LitterField.LiftHeightMetres):F2} m/s, " +
                     $"lifted {over.LiftedLastStep:F2} from {over.CellsLiftedLastStep} cells, aloft {over.AloftTotal:F2}");
        Assert.True(over.LiftedLastStep > 0f);
        Assert.True(over.CellsLiftedLastStep > 0);

        // 15 m/s is 1.5 m/s at 0.1 m: only the lighter fragments lift.
        var some = LitterField.Seed(new[] { Patch(0f, 0f, 60, 60) });
        some.Step(Wind(15f), null, 1000.0);
        _o.WriteLine($"15 m/s ten-metre wind: lifted {some.LiftedLastStep:F2} from {some.CellsLiftedLastStep} cells");
        Assert.True(some.LiftedLastStep > 0f);
        Assert.True(some.CellsLiftedLastStep < over.CellsLiftedLastStep);
    }

    [Fact]
    public void WetLitterIsHeldUntilItDries()
    {
        var wet = LitterField.Seed(new[] { Patch(0f, 0f, 60, 60) }, moisture: 1f);
        wet.Step(Wind(10f), null, 1000.0, rainMmPerHour: 4f);
        Assert.Equal(0f, wet.LiftedLastStep);

        // An hour of the same wind and no rain: the film dries and the litter moves.
        float lifted = 0f;
        for (int i = 0; i < 3600; i++)
        {
            wet.Step(Wind(25f), null, 1000.0 + i, rainMmPerHour: 0f);
            lifted += wet.LiftedLastStep;
        }
        _o.WriteLine($"after an hour of drying: {lifted:F1} lifted in all, aloft {wet.AloftTotal:F2}");
        Assert.True(lifted > 0f);
    }

    [Fact]
    public void LiftedLitterIsCarriedDownwindAndSetDown()
    {
        var field = LitterField.Seed(new[] { Patch(0f, 0f, 40, 40) });
        // From the south: the air moves north.
        field.Step(Wind(10f, 180f), null, 1000.0);
        Assert.True(field.AloftTotal > 0f);
        float north = 0f;
        for (float x = 2f; x < 80f; x += 4f)
            if (field.TryAt(x, 2f + 3f * LitterField.DefaultCellMetres, out _, out _, out _, out _, out float air))
                north += air;
        _o.WriteLine($"aloft {field.AloftTotal:F2} in all; a few cells north of a lifted edge hold {north:F2}");
        Assert.True(north > 0f, "litter lifted at the south edge is carried north");

        // With the air fallen back, what was aloft settles into the cover.
        float aloft = field.AloftTotal;
        field.Step(Wind(0f), null, 1001.0);
        Assert.True(field.AloftTotal < aloft);
        Assert.True(field.LandedLastStep > 0f);
    }

    [Fact]
    public void TheLayerIsDeterministic()
    {
        var a = LitterField.Seed(new[] { Patch(0f, 0f, 50, 50) });
        var b = LitterField.Seed(new[] { Patch(0f, 0f, 50, 50) });
        var wind = WindWeather.Steady(7.3f, 210f, 0.35f);
        for (int i = 0; i < 8; i++)
        {
            a.Step(wind, null, 2000.0 + i);
            b.Step(wind, null, 2000.0 + i);
        }
        for (float x = 2f; x < 100f; x += 7f)
            for (float z = 2f; z < 100f; z += 11f)
            {
                a.TryAt(x, z, out _, out float ca, out float da, out float ma, out float aa);
                b.TryAt(x, z, out _, out float cb, out float db, out float mb, out float ab);
                Assert.Equal(ca, cb); Assert.Equal(da, db); Assert.Equal(ma, mb); Assert.Equal(aa, ab);
            }
    }

    [Fact]
    public void TheServerSeedsFromTheGroundsLandCover()
    {
        var world = World.Create();
        var heights = new float[25];
        var cells = new byte[16];
        Array.Fill(cells, (byte)0);
        var terrain = TerrainTiles.Component(5, 2f, heights, out float baseY, cells, new[] { "Foliage" });
        TerrainTiles.Spawn(world, 0f, 0f, baseY, terrain);
        var litter = new LitterSystem();
        var field = litter.SeedNow("city", world);
        _o.WriteLine($"{field.LitterCells} cells seeded from a 10 x 10 m tile of tree cover");
        Assert.True(field.LitterCells > 0);
        Assert.True(field.TryAt(5f, 5f, out var kind, out _, out _, out _, out _));
        Assert.Equal(LitterKind.LeafLitter, kind);
    }

    [Fact]
    public void TheStepCostsUnderTheBudgetOnACitysCover()
    {
        // A kilometre square of tree cover: 250 x 250 cells of the layer.
        var field = LitterField.Seed(new[] { Patch(0f, 0f, 500, 500) });
        var wind = WindWeather.Steady(6.5f, 250f, 0.3f);
        field.Step(wind, null, 1000.0);
        const int reps = 8;
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < reps; i++) field.Step(wind, null, 1001.0 + i);
        clock.Stop();
        double ms = clock.Elapsed.TotalMilliseconds / reps;
        _o.WriteLine($"{field.LitterCells} litter cells over a kilometre: {ms:F2} ms a step, aloft {field.AloftTotal:F2}");
        Assert.True(ms < 4.0, $"{ms:F2} ms a step is past the tick's budget");
    }
}
