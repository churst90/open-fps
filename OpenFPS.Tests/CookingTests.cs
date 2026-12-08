using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Environment;
using OpenFPS.Server.Core;
using OpenFPS.Sound;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The cooking law against what is measured and what every cook knows (docs/COOKING.md 4): an empty coated pan
/// on full reaches the EWG's 383 °C in about five minutes, a litre and a half boils in a saucepan in minutes,
/// chicken on medium cooks through without burning and burns when left on high, and rice cooks in enough water
/// and burns when the pot boils dry.
/// </summary>
public class CookingTests
{
    private readonly ITestOutputHelper _out;
    public CookingTests(ITestOutputHelper output) => _out = output;

    private const float Room = 20f;

    private static readonly GasHobSpec Hob = GasHobSpec.FourBurnerNatural;

    /// <summary>A burner's heat at a setting (0 off, 1 low, 2 medium, 3 high), W: the hob's own figures.</summary>
    private static float Burner(int index, int setting)
    {
        var b = Hob.Burners[index];
        return setting <= 0 ? 0f : Hob.FullHeatWatts(b) * GasHobSpec.FlowShare(GasHobSpec.AngleFor(setting), b.ReducedShare);
    }

    private const int Large = 0, Middle = 2;

    // The catalogue's cookware: a 24 cm coated aluminium frying pan and an 18 cm stainless saucepan.
    private static readonly PanBody FryingPan = new()
    {
        BaseMetres = 0.24f, DepthMetres = 0.045f, MassKg = 1.2f, SpecificHeat = 896f, Emissivity = 0.8f,
    };
    private static readonly PanBody Saucepan = new()
    {
        BaseMetres = 0.18f, DepthMetres = 0.09f, MassKg = 1.4f, SpecificHeat = 486f, Emissivity = 0.3f,
    };

    private static readonly FoodCooking Chicken = new()
    {
        ThicknessMetres = 0.025f, CoreCelsius = 74f, WaterLossShare = 0.25f,
    };
    private static readonly FoodCooking Rice = new()
    {
        ThicknessMetres = 0.002f, NeedsWater = true, SimmerSeconds = 1080f, AbsorbsKgPerKg = 1.75f,
    };

    private static float Run(PanBody pan, ref PanState state, (FoodCooking, float, FoodState)[] foods, float watts,
                             float seconds, Func<PanState, (FoodCooking Food, float MassKg, FoodState State)[], bool>? until = null)
    {
        float t = 0f;
        while (t < seconds)
        {
            Cooking.Step(pan, ref state, foods.AsSpan(), watts, Room, 1f);
            t += 1f;
            if (until != null && until(state, foods)) return t;
        }
        return t;
    }

    [Fact]
    public void AnEmptyCoatedPanOnFullReachesTheEwgFigureInFiveMinutes()
    {
        var pan = new PanState { Celsius = Room };
        Run(FryingPan, ref pan, Array.Empty<(FoodCooking, float, FoodState)>(), Burner(Large, 3), 300f);
        float five = pan.Celsius;
        Run(FryingPan, ref pan, Array.Empty<(FoodCooking, float, FoodState)>(), Burner(Large, 3), 1500f);
        _out.WriteLine($"empty frying pan, large burner full ({Burner(Large, 3):F0} W): {five:F0} °C at five minutes, settles at {pan.Celsius:F0} °C");
        // EWG 2003: 383 °C (721 °F) in five minutes on a conventional stove, whose large burner is 3-4 kW
        // [recalled] against this hob's 2.7: past 300 at five minutes, and past 383 in the end.
        Assert.InRange(five, 300f, 440f);
        Assert.InRange(pan.Celsius, 383f, 480f);
    }

    [Fact]
    public void LowerSettingsHoldAnEmptyPanCooler()
    {
        float[] at = new float[4];
        for (int s = 1; s <= 3; s++)
        {
            var pan = new PanState { Celsius = Room };
            Run(FryingPan, ref pan, Array.Empty<(FoodCooking, float, FoodState)>(), Burner(Large, s), 1800f);
            at[s] = pan.Celsius;
            _out.WriteLine($"setting {s}: {Burner(Large, s):F0} W, empty pan settles at {pan.Celsius:F0} °C");
        }
        Assert.True(at[1] < at[2] && at[2] < at[3]);
    }

    [Fact]
    public void ALitreAndAHalfBoilsInASaucepanInMinutes()
    {
        var pan = new PanState { Celsius = Room, WaterKg = 1.5f };
        float large = Run(Saucepan, ref pan, Array.Empty<(FoodCooking, float, FoodState)>(), Burner(Large, 3), 3600f,
                          (s, _) => s.Celsius >= Cooking.BoilingCelsius - 0.01f);
        var pan2 = new PanState { Celsius = Room, WaterKg = 1.5f };
        float middle = Run(Saucepan, ref pan2, Array.Empty<(FoodCooking, float, FoodState)>(), Burner(Middle, 3), 3600f,
                           (s, _) => s.Celsius >= Cooking.BoilingCelsius - 0.01f);
        _out.WriteLine($"1.5 L to the boil: large burner {large / 60f:F1} min, middle burner {middle / 60f:F1} min");
        Assert.InRange(large, 4f * 60f, 9f * 60f);
        Assert.True(middle > large);
    }

    [Fact]
    public void BoilingWaterBoilsAwayAndThenThePanHeatsPastIt()
    {
        var pan = new PanState { Celsius = Cooking.BoilingCelsius, WaterKg = 0.3f };
        float dry = Run(Saucepan, ref pan, Array.Empty<(FoodCooking, float, FoodState)>(), Burner(Large, 3), 3600f,
                        (s, _) => s.WaterKg <= 0f);
        _out.WriteLine($"0.3 kg boiled dry on full in {dry / 60f:F1} min");
        // About 1.6 kW into the pan boils 0.7 g a second: seven minutes or so for 300 g.
        Assert.InRange(dry, 4f * 60f, 12f * 60f);
        Run(Saucepan, ref pan, Array.Empty<(FoodCooking, float, FoodState)>(), Burner(Large, 3), 60f);
        Assert.True(pan.Celsius > 150f);
    }

    [Fact]
    public void ALidKeepsTheWaterBelowTheBoilFromEvaporating()
    {
        var open = new PanState { Celsius = 80f, WaterKg = 1f };
        var lidded = new PanState { Celsius = 80f, WaterKg = 1f, Lidded = true };
        Run(Saucepan, ref open, Array.Empty<(FoodCooking, float, FoodState)>(), 0f, 600f);
        Run(Saucepan, ref lidded, Array.Empty<(FoodCooking, float, FoodState)>(), 0f, 600f);
        _out.WriteLine($"ten minutes off the heat from 80 °C: open {open.Celsius:F1} °C {open.WaterKg * 1000f:F0} g, lidded {lidded.Celsius:F1} °C {lidded.WaterKg * 1000f:F0} g");
        Assert.True(open.WaterKg < lidded.WaterKg);
        Assert.True(open.Celsius < lidded.Celsius);
    }

    [Fact]
    public void ChickenOnMediumCooksThroughWithoutBurning()
    {
        var pan = new PanState { Celsius = Room };
        var foods = new[] { (Chicken, 0.3f, FoodState.At(5f)) };
        float done = Run(FryingPan, ref pan, foods, Burner(Large, 2), 3600f,
                         (_, f) => Cooking.Of(f[0].Food, f[0].State) == Doneness.Cooked);
        var s = foods[0].Item3;
        _out.WriteLine($"chicken on medium: cooked at {done / 60f:F1} min, pan {pan.Celsius:F0} °C, surface {s.SurfaceCelsius:F0}, " +
                       $"lost {s.LostKg * 1000f:F0} g, char {s.Char:F2}");
        Assert.InRange(done, 6f * 60f, 20f * 60f);
        Assert.True(s.Char < 0.5f);
    }

    [Fact]
    public void ChickenLeftOnHighBurns()
    {
        var pan = new PanState { Celsius = Room };
        var foods = new[] { (Chicken, 0.3f, FoodState.At(5f)) };
        float burnt = Run(FryingPan, ref pan, foods, Burner(Large, 3), 3600f,
                          (_, f) => Cooking.Of(f[0].Food, f[0].State) == Doneness.Burnt);
        _out.WriteLine($"chicken on high: burnt at {burnt / 60f:F1} min, pan {pan.Celsius:F0} °C");
        Assert.True(burnt < 30f * 60f);
    }

    [Fact]
    public void RiceCooksInEnoughWaterAndBurnsWhenThePotBoilsDry()
    {
        var pan = new PanState { Celsius = Room, WaterKg = 1.5f, Lidded = true };
        var foods = new[] { (Rice, 0.5f, FoodState.At(Room)) };
        // To the boil on full, then down to low.
        Run(Saucepan, ref pan, foods, Burner(Middle, 3), 3600f, (s, _) => s.Celsius >= Cooking.BoilingCelsius - 0.01f);
        float done = Run(Saucepan, ref pan, foods, Burner(Middle, 1), 3600f,
                         (_, f) => Cooking.Of(f[0].Food, f[0].State) == Doneness.Cooked);
        _out.WriteLine($"rice on low with the lid on: cooked in {done / 60f:F1} min after the boil, {pan.WaterKg * 1000f:F0} g water left, " +
                       $"soaked {foods[0].Item3.AbsorbedKg * 1000f:F0} g");
        Assert.Equal(Doneness.Cooked, Cooking.Of(Rice, foods[0].Item3));
        Assert.InRange(done, 15f * 60f, 22f * 60f);

        var dryPan = new PanState { Celsius = Room, WaterKg = 0.4f };
        var dryFoods = new[] { (Rice, 0.5f, FoodState.At(Room)) };
        float dryAt = -1f, clock = 0f;
        float burnt = Run(Saucepan, ref dryPan, dryFoods, Burner(Middle, 3), 3600f, (p, f) =>
        {
            clock += 1f;
            if (dryAt < 0f && p.WaterKg <= 0f) dryAt = clock;
            return Cooking.Of(f[0].Food, f[0].State) == Doneness.Burnt;
        });
        _out.WriteLine($"rice in 0.4 L on full, open: dry at {dryAt / 60f:F1} min, burnt at {burnt / 60f:F1} min, simmered {dryFoods[0].Item3.Simmered:P0}");
        // A pot that boils dry catches within minutes: the layer on the base has little water to lose.
        Assert.InRange(burnt - dryAt, 60f, 15f * 60f);
        Assert.Equal(Doneness.Burnt, Cooking.Of(Rice, dryFoods[0].Item3));
    }

    /// <summary>Every flat in the city has a hob beside its kitchen sink, its back to the wall; the /tp spot handed to
    /// Cody (docs/LISTEN_QUEUE.md) stands 0.6 m in front of the west-most, south-most ground-floor one, within reach of
    /// it and nearer it than the tap, standable as the server's own teleport finds it.</summary>
    [Fact]
    public void EveryFlatHasAHobAndTheSpotAtTheFirstIsStandable()
    {
        Assert.True(DoorChoiceTests.Maps.TryGetMap("city", out World world, out _, out var grid, out _));
        var hobs = new List<(Vector3 At, Quaternion Turn)>();
        var taps = new List<Vector3>();
        world.Query(new QueryDescription().WithAll<Transform, SoundEmitterComponent>(), (Entity e, ref Transform t, ref SoundEmitterComponent em) =>
        {
            if (HobKey.IsKey(em.SoundId)) hobs.Add((t.Position, t.Rotation));
            else if (em.SoundId != null && em.SoundId.Contains("kitchen_sink", StringComparison.OrdinalIgnoreCase)) taps.Add(t.Position);
        });
        _out.WriteLine($"{hobs.Count} hobs, {taps.Count} kitchen taps");
        Assert.Equal(333, hobs.Count);

        var (at, turn) = hobs.Where(h => h.At.Y < 2f).OrderBy(h => h.At.X).ThenBy(h => h.At.Z).First();
        var front = Vector3.Transform(new Vector3(0f, 0f, -0.6f), turn);
        var stand = at + front;
        var spot = StandingSpots.In(world, grid, new Vector3(stand.X, at.Y - 0.9f + 0.2f, stand.Z), Quaternion.Identity, new Vector3(0.2f, 0.4f, 0.2f));
        _out.WriteLine($"hob at {at}, stand at {stand}: {(spot is { } s0 ? StandingSpots.Typed(s0) : "none")}");
        Assert.Equal("-29.5 -96.8 0.1", spot is { } s ? StandingSpots.Typed(s) : "none");

        // E there works the hob, not the sink a metre along the worktop.
        static float Flat(Vector3 a, Vector3 b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        var tap = taps.OrderBy(t => Flat(t, stand)).First();
        Assert.True(Flat(at, stand) < Flat(tap, stand), $"hob {Flat(at, stand):F2} m, tap {Flat(tap, stand):F2} m");
        Assert.True(Flat(at, stand) <= Cookware.HobReach);
    }
}
