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
        new("tin", "Metal", 0.45f, new ItemShape(ItemShapeKind.Shell, new Vector3(0.11f, 0.074f, 0.074f), 0.0002f), 0.15f, 0.1f, FillKg: 0.40f),
        new("wine bottle", "Glass", 1.25f, new ItemShape(ItemShapeKind.Shell, new Vector3(0.30f, 0.076f, 0.076f), 0.004f), -0.2f, -0.12f, FillKg: 0.75f),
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
            // Each wheel carries some of it: none hangs off the floor, none carries more than half. On flags the cart
            // rocks onto a diagonal, the gate and the flap hanging behind the back wheels: a front wheel there carries 3 %.
            foreach (double l in loads)
                Assert.True(l > 0.01 * weight && l < 0.5 * weight, $"{name}: wheels carry {string.Join(", ", loads.Select(v => v.ToString("F0")))} N");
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
            var (knocks, hops, rattles, _) = solver.TakeCounts();
            Assert.Equal(0, knocks);
            Assert.Equal(0, hops);
            Assert.Equal(0, rattles);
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
    public void The_castors_flutter_a_little_over_flags_and_not_at_all_on_a_trowelled_slab()
    {
        // A new castor's race has 0.4 mm of play at its tread; the brush model of its tyre said under a degree of
        // shimmy on smooth ground and a few over joints. Standing still nothing turns but the settling in its play.
        (long Knocks, double Degrees) Swung(FloorBuild floor, float speed)
        {
            var solver = Cart(floor);
            solver.Push(speed);
            Play(solver, 1.5f);
            var (knocks, degrees, _) = solver.TakeSwivels();
            return (knocks, degrees);
        }
        var still = Swung(Shop(), 0f);
        Assert.Equal(0, still.Knocks);
        Assert.True(still.Degrees < 0.01, $"{still.Degrees:F4} degrees standing still");
        var shop = Swung(Shop(), 1.2f);
        Assert.Equal(0, shop.Knocks);
        Assert.True(shop.Degrees < 0.1, $"{shop.Degrees:F2} degrees on the shop slab");
        var flags = Swung(Flags(), 1.2f);
        Assert.True(flags.Knocks > 20, $"{flags.Knocks} knocks in the races over 1.8 m of flags");
        Assert.True(flags.Degrees > 0.1 && flags.Degrees < 5, $"{flags.Degrees:F2} degrees over flags");
    }

    [Fact]
    public void Over_flags_the_loose_panels_rattle_and_the_cart_is_bright_without_bass()
    {
        // Recordings of carts pushed over car parks put 4 to 27 % of their energy under 500 Hz and most of them 10 to
        // 60 % over 5 kHz: a cart is wire, and wire is a line the air slips round. The gate and the flap knock.
        var solver = Cart(Flags());
        solver.Push(1.2f);
        var pcm = Play(solver, 1.5f);
        var (_, _, rattles, _) = solver.TakeCounts();
        Assert.True(rattles > 20, $"{rattles} rattles over 1.8 m of flags");
        double all = pcm.Sum(v => (double)v * v);
        double under = Energy(Filtered(pcm, 500, high: false)), over = Energy(Filtered(pcm, 5000, high: true));
        // Before the loose panels and the wires' own radiation, 9 to 14 % lay under 500 Hz and 0.2 % over 5 kHz.
        Assert.True(under < 0.1 * all, $"{100 * under / all:F1} % of the energy under 500 Hz");
        Assert.True(over > 0.02 * all, $"{100 * over / all:F1} % of the energy over 5 kHz");
    }

    private static double Energy(double[] x) => x.Sum(v => v * v);

    /// <summary>An RBJ low- or high-pass, Q 0.707, run twice.</summary>
    private static double[] Filtered(float[] pcm, double hz, bool high)
    {
        double w = 2 * Math.PI * hz / CarrierSolver.SampleRate, alpha = Math.Sin(w) / (2 * 0.7071), c = Math.Cos(w), a0 = 1 + alpha;
        double b1 = (high ? -(1 + c) : 1 - c) / a0, b0 = Math.Abs(b1) / 2, a1 = -2 * c / a0, a2 = (1 - alpha) / a0;
        var y = pcm.Select(v => (double)v).ToArray();
        for (int pass = 0; pass < 2; pass++)
        {
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (int i = 0; i < y.Length; i++)
            {
                double x = y[i], o = b0 * x + b1 * x1 + b0 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = o;
                y[i] = o;
            }
        }
        return y;
    }

    public static TheoryData<string> OtherBuilds()
    {
        var keys = new TheoryData<string>();
        foreach (var (key, _) in PushedBuild.All)
            if (key != "cart") keys.Add(key);
        return keys;
    }

    private static PushedBuild Build(string key) => PushedBuild.All.Single(b => b.Key == key).Build;

    [Theory]
    [MemberData(nameof(OtherBuilds))]
    public void Every_pushed_thing_rests_on_its_wheels_and_the_hand_and_stands_silent(string key)
    {
        // A hand truck or a bin stands on one axle: the hand holds the rest of it up at the handle, by the lever about
        // the axle. The others stand on their wheels alone. Standing, each is as silent as the cart.
        var build = Build(key);
        var solver = new CarrierSolver(new CarrierSolver.Setup(build, Shop(), Array.Empty<CarrierSolver.Rider>(), 5), 0, 0, 0);
        double weight = build.MassKg * 9.81, carried = solver.Loads.Sum() + solver.HandNewtons;
        Assert.InRange(carried, 0.97 * weight, 1.03 * weight);
        bool oneAxle = build.Casters.All(c => Math.Abs(c.Along - build.Casters[0].Along) < 0.01f);
        if (oneAxle) Assert.InRange(solver.HandNewtons, 0.2 * weight, 0.8 * weight);
        else Assert.Equal(0, solver.HandNewtons);
        foreach (double l in solver.Loads) Assert.True(l > 0.05 * weight, $"{key}: wheels carry {string.Join(", ", solver.Loads.Select(v => v.ToString("F0")))} N");
        solver.Push(0f);
        var pcm = Play(solver, 1f);
        double db = Db(pcm.AsSpan(pcm.Length / 2));
        Assert.True(db < 10, $"{key}: {db:F1} dB at 1 m standing still");
    }

    [Theory]
    [MemberData(nameof(OtherBuilds))]
    public void Every_pushed_thing_is_louder_over_flags_than_on_a_trowelled_slab(string key)
    {
        double Rolled(FloorBuild floor)
        {
            var solver = new CarrierSolver(new CarrierSolver.Setup(Build(key), floor, Array.Empty<CarrierSolver.Rider>(), 5), 0, 0, 0);
            solver.Push(1.2f);
            var pcm = Play(solver, 1f);
            Assert.All(pcm, v => Assert.True(float.IsFinite(v)));
            return Db(pcm.AsSpan(pcm.Length / 4));
        }
        double shop = Rolled(Shop()), flags = Rolled(Flags());
        Assert.True(flags > shop + 10 && flags < 100, $"{key}: shop slab {shop:F1} dB, flags {flags:F1} dB at 1 m");
    }

    [Fact]
    public void A_plate_on_the_frame_is_shaken_by_the_frame_and_not_loaded_by_the_wheels()
    {
        // The flat-bed's deck: none of its modes moves where the wheels stand, and its odd modes move at its own point,
        // where the frame shakes it, with the share of its mass each carries, 8 / (pi^2 m n). Its first, at 24 Hz, is
        // under the lowest ring kept; the first kept is the (3, 1).
        var build = PushedBuild.FlatBedTrolley;
        var deck = build.FixedPanels.Single();
        float[] along = build.Casters.Select(c => c.Along).Append(deck.Along).ToArray();
        float[] across = build.Casters.Select(c => c.Across).Append(deck.Across).ToArray();
        int own = along.Length - 1;
        var modes = CarrierSolver.FixedPlate(deck, along, across, build.Casters.Length, own, own);
        Assert.NotEmpty(modes);
        Assert.All(modes, m => Assert.All(m.Shape.Take(build.Casters.Length), v => Assert.Equal(0f, v)));
        Assert.All(modes.Where(m => m.Shape[own] != 0f), m =>
        {
            double mn = 8 / (Math.PI * Math.PI * m.Shape[own]);
            Assert.Equal(Math.Round(mn), mn, 3);
            Assert.Equal(1, (int)Math.Round(mn) % 2);
        });
        Assert.Equal(8 / (3 * Math.PI * Math.PI), modes.First(m => m.Shape[own] != 0f).Shape[own], 3);
    }

    [Fact]
    public void A_little_plate_loses_what_the_welded_structures_measure_and_a_big_one_less()
    {
        // The hand truck's nose plate, 402 Hz and alone above the tube's modes, lost only the joint's 0.005 and rang for
        // a second. It loses into its frame the line junction's coupling, c_g L tau / (pi omega A): measured welded
        // frames lose 0.024 to 0.044 and bolted ones 0.044 to 0.1 (Irvine), the plate's own is 0.1 here. The flat-bed's
        // large thin deck loses far less to its edges at the same note, being larger.
        var truck = PushedBuild.HandTruck.FixedPanels.Single();
        var steel = AcousticRegistry.GetProperties("Metal");
        float truckLoss = CarrierSolver.EdgeLoss(402f, steel.YoungsModulusGPa * 1e9f, steel.DensityKgM3, 0.20f, 0.35f, 0.005f);
        float deckLoss = CarrierSolver.EdgeLoss(402f, steel.YoungsModulusGPa * 1e9f, steel.DensityKgM3, 0.9f, 0.6f, 0.0025f);
        Assert.InRange(truckLoss, 0.044f, 0.15f);
        Assert.True(deckLoss < truckLoss / 3f, $"{deckLoss} against {truckLoss}");
        Assert.Equal("nose plate", truck.Name);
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
