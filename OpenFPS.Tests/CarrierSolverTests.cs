using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Sound.Core;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// A pushed thing on several wheels (docs/CONTACT_IN_TIME.md section 12): the shopping cart comes to rest on its four
/// wheels carrying its own weight and its load's, stands silent there, empty or loaded, rolls louder over a jointed
/// floor than over the same floor without joints, and knocks in its swivels over flags but not on a trowelled slab.
/// </summary>
public class CarrierSolverTests
{
    public CarrierSolverTests() => AcousticRegistry.Initialize();

    private static MaterialProperties P(string name) => AcousticRegistry.GetProperties(name);

    private static FloorBuild Shop()
        => FloorBuild.Slab(P("Concrete"), span: 8f, width: 8f, thickness: 0.12f, FloorUnder.Ground, structureLoss: 0f,
                           finishRaMm: FloorBuild.TrowelledRaMm);

    private static FloorBuild Tiles(bool joints)
    {
        var floor = FloorBuild.Slab(P("Tile"), span: 8f, width: 8f, thickness: 0.12f, FloorUnder.Ground, structureLoss: 0f);
        return joints ? floor with { Joints = new FloorJoints(0.6f, 0.003f, 0.001f, 0.0008f) } : floor;
    }

    private static FloorBuild Flags()
        => FloorBuild.Slab(P("Concrete"), span: 8f, width: 8f, thickness: 0.05f, FloorUnder.Ground, structureLoss: 0f)
            with { Joints = new FloorJoints(0.6f, 0.005f, 0.002f, 0.002f) };

    // The lab's load: a 450 g tin and a filled wine bottle lying in the basket.
    private static readonly CarrierSolver.Rider[] Loaded =
    {
        new("tin", "Metal", 0.45f, new ItemShape(ItemShapeKind.Shell, new Vector3(0.11f, 0.074f, 0.074f), 0.0002f), 0.15f, 0.1f),
        new("wine bottle", "Glass", 1.25f, new ItemShape(ItemShapeKind.Shell, new Vector3(0.30f, 0.076f, 0.076f), 0.004f), -0.2f, -0.12f),
    };

    private static CarrierSolver Cart(FloorBuild floor, CarrierSolver.Rider[]? riders = null, int seed = 5)
        => new(new CarrierSolver.Setup(PushedBuild.ShoppingCart, floor, riders ?? Array.Empty<CarrierSolver.Rider>(), seed),
               0, 0, 0);

    private static float[] Play(CarrierSolver solver, float seconds)
    {
        var pcm = new float[(int)(seconds * CarrierSolver.SampleRate)];
        solver.Render(pcm);
        return pcm;
    }

    private static double Db(ReadOnlySpan<float> x)
    {
        double sum = 0;
        foreach (float v in x) sum += (double)v * v;
        return 20 * Math.Log10(Math.Max(1e-12, Math.Sqrt(sum / x.Length)) / 2e-5);
    }

    [Fact]
    public void A_cart_comes_to_rest_carrying_its_weight_and_its_load()
    {
        const double g = 9.81;
        double empty = PushedBuild.ShoppingCart.MassKg * g;
        double load = Loaded.Sum(r => r.MassKg) * g;
        foreach (var (name, solver, weight) in new[]
                 {
                     ("empty on the shop slab", Cart(Shop()), empty),
                     ("loaded on the shop slab", Cart(Shop(), Loaded), empty + load),
                     ("empty on flags", Cart(Flags()), empty),
                 })
        {
            var loads = solver.Loads;
            Assert.Equal(4, loads.Length);
            Assert.InRange(loads.Sum(), 0.97 * weight, 1.03 * weight);
            // Each wheel carries some of it: none hangs off the floor, none carries more than half.
            foreach (double l in loads)
                Assert.True(l > 0.05 * weight && l < 0.5 * weight, $"{name}: wheels carry {string.Join(", ", loads.Select(v => v.ToString("F0")))} N");
        }
    }

    [Fact]
    public void A_cart_standing_still_is_silent_empty_or_loaded()
    {
        // A tin's ring modes put two grams under a steel contact; stepped with the force held through the step they fed
        // themselves into 80 dB of chatter here. Kicked, the cart rests.
        foreach (var (name, riders) in new[] { ("empty", Array.Empty<CarrierSolver.Rider>()), ("loaded", Loaded) })
        {
            var solver = Cart(Shop(), riders);
            solver.Push(0f);
            var pcm = Play(solver, 1f);
            double db = Db(pcm.AsSpan(pcm.Length / 2));
            Assert.True(db < 10, $"{name}: {db:F1} dB at 1 m standing still");
            var (knocks, hops, _) = solver.TakeCounts();
            Assert.Equal(0, knocks);
            Assert.Equal(0, hops);
        }
    }

    [Fact]
    public void Joints_make_a_floor_louder_to_roll_over()
    {
        double Rolled(FloorBuild floor)
        {
            var solver = Cart(floor);
            solver.Push(1.2f);
            var pcm = Play(solver, 1.5f);
            return Db(pcm);
        }
        double plain = Rolled(Tiles(joints: false)), jointed = Rolled(Tiles(joints: true));
        Assert.True(jointed > plain + 6, $"tiles without joints {plain:F1} dB, with them {jointed:F1} dB");
    }

    [Fact]
    public void The_swivels_knock_over_flags_but_not_on_a_trowelled_slab()
    {
        long Knocks(FloorBuild floor)
        {
            var solver = Cart(floor);
            solver.Push(1.2f);
            Play(solver, 1.5f);
            return solver.TakeCounts().Knocks;
        }
        long shop = Knocks(Shop()), flags = Knocks(Flags());
        Assert.Equal(0, shop);
        Assert.True(flags > 20, $"{flags} knocks over 1.8 m of flags");
    }

    [Fact]
    public void A_cart_rolls_the_same_every_time()
    {
        var a = Cart(Flags(), Loaded);
        var b = Cart(Flags(), Loaded);
        a.Push(1.2f);
        b.Push(1.2f);
        Assert.Equal(Play(a, 0.3f), Play(b, 0.3f));
    }
}
