using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Glass that breaks when it lands (docs/PHYSICS_BOUNDARY.md 18.23): the rule against the bottles measured
/// (Nentwig et al. 2021), the floors that spare a bottle and the blows that never break one, the part that
/// lands, the floor's give, and the break's key and render.
/// </summary>
public class BrittleFractureTests
{
    private readonly ITestOutputHelper _out;

    /// <summary>The ginger beer bottle (OpenFPS.Server/prefabs/ginger_beer.json).</summary>
    private static readonly ItemShape Bottle = new(ItemShapeKind.Shell, new Vector3(0.24f, 0.062f, 0.062f), 0.003f);
    private const float BottleKg = 0.56f;

    public BrittleFractureTests(ITestOutputHelper output)
    {
        _out = output;
        AcousticRegistry.Initialize();
    }

    private static MaterialProperties M(string name) => AcousticRegistry.GetProperties(name);

    private static float Fall(float metres) => MathF.Sqrt(2f * Earth.StandardGravity * metres);

    private static double Share(string floor, float speed)
        => BrittleFracture.Share(M("Glass"), M(floor), DroppedThings.Landing(Bottle, BottleKg, speed, "Glass"));

    [Fact]
    public void OnlyGlassThatComesApartIsBrittle()
    {
        Assert.True(BrittleFracture.IsBrittle(M("Glass")));
        foreach (var name in new[] { "Metal", "Concrete", "Wood", "Plastic", "Marble", "Granite", "LaminatedGlass", "Cardboard" })
            Assert.False(BrittleFracture.IsBrittle(M(name)), name);
    }

    [Fact]
    public void ASetDownNeverBreaksASoftFloorSparesItAndAHardThrowDownAlwaysBreaks()
    {
        foreach (var floor in new[] { "Concrete", "Tile", "Wood", "Carpet", "Grass" })
            Assert.Equal(0, Share(floor, 0.3f));
        Assert.Equal(0, Share("Carpet", 10.1f));
        Assert.Equal(0, Share("Grass", Fall(2f)));
        Assert.Equal(1, Share("Concrete", 10.1f));
        Assert.Equal(1, Share("Tile", 10.1f));
    }

    [Fact]
    public void TheMeasuredBottleBreaksWithinTheForcesThatBrokeThem()
    {
        // Nentwig et al. 2021: 345 g, 0.5 l bottles struck on their sides broke at 318 to 952 N, in blows of 4 to 5 ms.
        var euro = new ItemShape(ItemShapeKind.Shell, new Vector3(0.25f, 0.068f, 0.068f));
        double lo = 0.01, hi = 40;
        for (int i = 0; i < 60; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (BrittleFracture.Land(M("Glass"), M("Acrylic"), DroppedThings.Landing(euro, 0.345f, (float)mid, "Glass"), 0.5).Breaks)
                hi = mid;
            else lo = mid;
        }
        var blow = BrittleFracture.Land(M("Glass"), M("Acrylic"), DroppedThings.Landing(euro, 0.345f, (float)hi, "Glass"), 0.5);
        _out.WriteLine($"the middle bottle breaks at {blow.ForceNewtons:F0} N in {blow.Seconds * 1000:F1} ms");
        Assert.InRange(blow.ForceNewtons, 318, 952);
        Assert.InRange(blow.Seconds, 0.003, 0.006);
    }

    [Fact]
    public void HalfBreakFromAboutAMetreOnConcreteAndHigherOnWood()
    {
        double Half(string floor)
        {
            double lo = 0, hi = 10;
            for (int i = 0; i < 40; i++)
            {
                double mid = 0.5 * (lo + hi);
                if (Share(floor, Fall((float)mid)) >= 0.5) hi = mid; else lo = mid;
            }
            return hi;
        }
        double concrete = Half("Concrete"), tile = Half("Tile"), wood = Half("Wood");
        _out.WriteLine($"half break from {concrete:F2} m on concrete, {tile:F2} m on tile, {wood:F2} m on wood");
        // Above the 45 to 56 cm a thinner, full bottle breaks from (US patent 9169042 B2); a waist-high drop often survives.
        Assert.InRange(concrete, 0.56, 2.0);
        Assert.True(tile <= concrete);
        Assert.True(wood > concrete);
    }

    [Fact]
    public void ALandingOnACornerStopsLessOfTheBottleThanOneOnItsEnd()
    {
        var landing = DroppedThings.Landing(Bottle, BottleKg, 4f, "Glass");
        Assert.Equal(BottleKg, BrittleFracture.StoppedMass(landing, 1), 1e-6);
        double corner = BrittleFracture.StoppedMass(landing, 0.3), level = BrittleFracture.StoppedMass(landing, 0);
        Assert.True(level < corner && corner < BottleKg, $"level {level:F3}, corner {corner:F3} kg");
        // A thing with no length declared lands as it is.
        Assert.Equal(BottleKg, BrittleFracture.StoppedMass(landing with { LengthMetres = 0f }, 0), 1e-6);
    }

    [Fact]
    public void ABoardGivesALittleAndASlabNotAtAll()
    {
        var landing = DroppedThings.Landing(Bottle, BottleKg, Fall(1f), "Glass");
        var boards = M("TimberFloor");
        var stiff = boards;
        stiff.BuiltThicknessMetres = 0f;
        double given = BrittleFracture.Land(M("Glass"), boards, landing, 0.5).ForceNewtons;
        double rigid = BrittleFracture.Land(M("Glass"), stiff, landing, 0.5).ForceNewtons;
        Assert.True(given < rigid && given > 0.8 * rigid, $"{given:F0} N on the boards against {rigid:F0} N held rigid");
        Assert.Equal(0f, M("Concrete").BuiltThicknessMetres);
    }

    [Fact]
    public void AVesselsKeyKeepsItsSpeedsAndFloorAndItsRenderIsHeardAtItsLevel()
    {
        var spec = new GlassFracture.Spec(GlassFracture.Part.Vessel, GlassType.Annealed, 0.24f, 0.062f, 0.003f, BottleKg,
                                          10.1f, 1, 8.7f, "Tile", 1);
        string key = GlassFracture.Key(spec);
        Assert.True(GlassFracture.TryParseKey(key, out var back), key);
        Assert.Equal(GlassFracture.Part.Vessel, back.Part);
        Assert.Equal(10f, back.BulletSpeed, 1e-4f);
        Assert.Equal(8.5f, back.Drop, 1e-4f);
        Assert.Equal("Tile", back.Ground);
        Assert.Equal(BottleKg, back.BulletKg, 1e-3f);
        Assert.Equal(key, GlassFracture.Key(back));

        var pcm = GlassFracture.RenderKey(key, 48000, out float db);
        double sum = 0;
        foreach (float s in pcm) sum += s * s;
        double rms = 10 * Math.Log10(sum / pcm.Length);
        _out.WriteLine($"{pcm.Length / 48000.0:F2} s, rms {rms:F1} dBFS, peak {db:F1} dB against {GlassFracture.DeclaredDb(spec):F1} declared");
        Assert.InRange(pcm.Length, 48000 / 5, 48000 * 3);
        Assert.True(rms > -45, $"rms {rms:F1} dBFS");
        Assert.InRange(db, GlassFracture.DeclaredDb(spec) - 6, GlassFracture.DeclaredDb(spec) + 6);
    }
}
