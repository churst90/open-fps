using OpenFPS.Materials;

namespace OpenFPS.Environment;

/// <summary>How a piece of food takes heat to its middle: a slab turned as it fries (chicken, mince), or a
/// ball heated all round (an egg, a whole potato).</summary>
public enum FoodShape
{
    Slab,
    Ball,
}

/// <summary>
/// A pan as a body that holds heat (docs/COOKING.md 1): its base, which the flames heat and the food sits on,
/// its depth, its mass and material, and how its surface radiates.
/// </summary>
public sealed record PanBody
{
    /// <summary>The base's diameter, m: what the flames meet and the food lies on.</summary>
    public required float BaseMetres { get; init; }

    /// <summary>The side's height, m: what holds the water, and the side that loses heat to the room.</summary>
    public required float DepthMetres { get; init; }

    public required float MassKg { get; init; }

    /// <summary>J/(kg K), from its material (the materials table).</summary>
    public required float SpecificHeat { get; init; }

    /// <summary>Its surface's emissivity, 0..1: 0.8 for a coated pan, 0.3 for worn stainless [handbook range,
    /// recalled].</summary>
    public required float Emissivity { get; init; }

    public float BaseArea => MathF.PI * 0.25f * BaseMetres * BaseMetres;
    public float SideArea => MathF.PI * BaseMetres * DepthMetres;

    /// <summary>What it holds to the brim, kg of water.</summary>
    public float CapacityKg => BaseArea * DepthMetres * 1000f;
}

/// <summary>
/// What cooking a food takes (docs/COOKING.md 2): its thickness and shape, how fast heat moves through it, the
/// temperature its middle must reach, the water it gives up as it cooks, and for a grain the time it needs in
/// simmering water and the water it soaks up.
/// </summary>
public sealed record FoodCooking
{
    /// <summary>A slab's thickness or a ball's diameter, m.</summary>
    public required float ThicknessMetres { get; init; }

    public FoodShape Shape { get; init; } = FoodShape.Slab;

    /// <summary>Thermal diffusivity, m²/s: 1.3-1.5e-7 for meat, egg and potato [handbook range, recalled].</summary>
    public float Diffusivity { get; init; } = 1.4e-7f;

    /// <summary>J/(kg K): about 3500 for raw meat, which is three-quarters water [recalled].</summary>
    public float SpecificHeat { get; init; } = 3500f;

    /// <summary>The temperature its middle must reach to be safe, °C: 74 for poultry, 71 for minced meat and
    /// eggs (USDA safe minimum internal temperatures, recalled). Zero for a grain, which is done by time.</summary>
    public float CoreCelsius { get; init; }

    /// <summary>The share of its mass that leaves as water when it is cooked through: a quarter for chicken
    /// [recalled]. While it lasts, a frying surface is held near 100 °C by its own steam.</summary>
    public float WaterLossShare { get; init; }

    /// <summary>Whether it cooks only in simmering water (rice, pasta).</summary>
    public bool NeedsWater { get; init; }

    /// <summary>A grain's time in simmering water, s: 18 minutes for long-grain rice, 10 for dried pasta
    /// (packet instructions).</summary>
    public float SimmerSeconds { get; init; }

    /// <summary>The water a grain soaks up cooking, kg per kg of it: from the water shares of dry and cooked rice,
    /// 12 and 68 per cent, 1.75; for pasta, 10 and 62 per cent, 1.4 (USDA FoodData Central, recalled).</summary>
    public float AbsorbsKgPerKg { get; init; }

    /// <summary>The time its middle lags its surface, s: the slowest mode of conduction, L²/(π² α) for a slab
    /// turned as it fries and R²/(π² α) for a ball.</summary>
    public float LagSeconds
    {
        get
        {
            float l = Shape == FoodShape.Ball ? 0.5f * ThicknessMetres : ThicknessMetres;
            return l * l / (MathF.PI * MathF.PI * MathF.Max(1e-9f, Diffusivity));
        }
    }

    /// <summary>The face it lies on in the pan, m²: its volume over its thickness at about water's density.</summary>
    public float ContactArea(float massKg)
        => Shape == FoodShape.Ball
            ? MathF.PI * 0.25f * ThicknessMetres * ThicknessMetres
            : massKg / (1000f * MathF.Max(1e-3f, ThicknessMetres));
}

/// <summary>A pan's state: its temperature (and its water's, which is the same), the water in it, and whether a
/// lid is on.</summary>
public struct PanState
{
    public float Celsius;
    public float WaterKg;
    public bool Lidded;
}

/// <summary>A piece of food's state as it cooks.</summary>
public struct FoodState
{
    public float SurfaceCelsius;

    /// <summary>The conduction's two stages: the layer between, and the middle.</summary>
    public float MidCelsius, CoreCelsius;

    /// <summary>The hottest its middle has been, °C: cooking is not undone by cooling.</summary>
    public float PeakCoreCelsius;

    /// <summary>A grain's time simmered, as a share of what it needs, 0..1.</summary>
    public float Simmered;

    /// <summary>Water it has given up, and water it has soaked up, kg.</summary>
    public float LostKg, AbsorbedKg;

    /// <summary>How burnt its surface is, 0..1: burnt through at 1.</summary>
    public float Char;

    public static FoodState At(float celsius) => new()
    {
        SurfaceCelsius = celsius, MidCelsius = celsius, CoreCelsius = celsius, PeakCoreCelsius = celsius,
    };
}

/// <summary>What a piece of food is now, as a cook would say it.</summary>
public enum Doneness
{
    Raw,
    PartlyCooked,
    Cooked,
    Burnt,
}

/// <summary>
/// Cooking on a gas flame (docs/COOKING.md): the burner heats the pan, the pan heats its water and the food in
/// it, and the pan, the water and the food lose heat to the room. Water holds everything at its boiling point
/// until it has boiled away; a frying surface is held near it by its own steam until that water is gone; past
/// 200 °C a dry surface burns. Pure functions of the state handed in.
/// </summary>
public static class Cooking
{
    /// <summary>How much of a burner's heat reaches the pan: 62.4 per cent, the average of gas hobs sold new in
    /// 2020, measured by EN 30-2-1 heating water (European Commission, energy-efficient products, hobs).</summary>
    public const float BurnerEfficiency = 0.624f;

    /// <summary>The water's mean temperature in that test, °C, from 20 to 90 [recalled].</summary>
    public const float EfficiencyTestCelsius = 55f;

    /// <summary>The hot gases under a pan's base, °C: between the flame's 1900 and the 200-300 that leaves
    /// round the rim [estimate]. A pan takes heat in proportion to how much cooler it is than them, so an
    /// empty pan stops heating where its losses meet what is left.</summary>
    public const float FlueCelsius = 1000f;

    /// <summary>Water's heat of vaporisation at 100 °C, J/kg.</summary>
    public const float LatentHeat = 2.257e6f;

    public const float BoilingCelsius = 100f;

    /// <summary>Stefan-Boltzmann, W/(m² K⁴).</summary>
    public const float StefanBoltzmann = 5.670e-8f;

    /// <summary>How well a frying pan passes heat into food lying on it, W/(m² K): 200-500 is measured for
    /// meat on a hot plate [recalled].</summary>
    public const float ContactCoefficient = 300f;

    /// <summary>The time a dry surface takes to follow the pan it lies on, s [estimate].</summary>
    public const float SurfaceFollowSeconds = 20f;

    /// <summary>Where a dry food's surface begins to burn, °C, and how fast: at 250 °C it is black in two
    /// minutes, 50 K × 120 s [game figure].</summary>
    public const float CharCelsius = 200f, CharKelvinSeconds = 6000f;

    /// <summary>The lowest a grain's water may be and still simmer it, °C.</summary>
    public const float SimmerCelsius = 95f;

    /// <summary>The room's air, as dry as it is indoors: half saturated [estimate].</summary>
    public const float RoomHumidity = 0.5f;

    /// <summary>Water vapour's gas constant, J/(kg K).</summary>
    private const float VapourGasConstant = 461.5f;

    /// <summary>Air's specific heat at constant pressure, J/(kg K).</summary>
    private const float AirSpecificHeat = 1005f;

    /// <summary>The heat that reaches the pan from a burner releasing <paramref name="burnerWatts"/>, W: the
    /// test's efficiency, scaled by how far the pan is below the gases that heat it.</summary>
    public static float HeatIn(float burnerWatts, float panCelsius)
    {
        if (!(burnerWatts > 0f)) return 0f;
        float share = (FlueCelsius - panCelsius) / (FlueCelsius - EfficiencyTestCelsius);
        return BurnerEfficiency * burnerWatts * MathF.Max(0f, share);
    }

    /// <summary>Free convection from a surface to still air, W/m² K: h = 1.52 ΔT^(1/3) facing up, 1.31 ΔT^(1/3)
    /// upright (the simplified turbulent forms for air, recalled).</summary>
    public static float Convection(float surfaceCelsius, float roomCelsius, bool facingUp)
    {
        float d = MathF.Abs(surfaceCelsius - roomCelsius);
        return (facingUp ? 1.52f : 1.31f) * MathF.Cbrt(d);
    }

    /// <summary>Net radiation from a surface to the room, W/m².</summary>
    public static float Radiation(float surfaceCelsius, float roomCelsius, float emissivity)
    {
        float t = surfaceCelsius + 273.15f, a = roomCelsius + 273.15f;
        return emissivity * StefanBoltzmann * (t * t * t * t - a * a * a * a);
    }

    /// <summary>Water vapour's density at saturation, kg/m³ (Tetens, as the roads use it).</summary>
    public static float SaturatedVapour(float celsius)
        => RoadWaterLaw.SaturationHpa(celsius) * 100f / (VapourGasConstant * (celsius + 273.15f));

    /// <summary>Evaporation from an open water surface below the boil, kg/s per m²: the vapour's mass transfer
    /// coefficient from the surface's convection by the Lewis analogy, h / (ρ cp).</summary>
    public static float Evaporation(float waterCelsius, float roomCelsius)
    {
        float h = Convection(waterCelsius, roomCelsius, facingUp: true);
        float hm = h / (Air.Reference.Density * AirSpecificHeat);
        float drive = SaturatedVapour(waterCelsius) - RoomHumidity * SaturatedVapour(roomCelsius);
        return MathF.Max(0f, hm * drive);
    }

    /// <summary>What a piece of food is now.</summary>
    public static Doneness Of(FoodCooking food, FoodState s)
    {
        if (s.Char >= 1f) return Doneness.Burnt;
        if (food.NeedsWater)
            return s.Simmered >= 1f ? Doneness.Cooked : s.Simmered > 0.25f ? Doneness.PartlyCooked : Doneness.Raw;
        if (s.PeakCoreCelsius >= food.CoreCelsius) return Doneness.Cooked;
        return s.PeakCoreCelsius >= 0.5f * (food.CoreCelsius + 20f) ? Doneness.PartlyCooked : Doneness.Raw;
    }

    /// <summary>
    /// One step of a pan on a burner: the heat in, the losses, the water boiled away and soaked up, and each
    /// food's surface, middle and char. <paramref name="foods"/> pairs each food's cooking with its mass and
    /// state, and its state is written back. Steps longer than a second are taken a second at a time.
    /// </summary>
    public static void Step(PanBody pan, ref PanState state, Span<(FoodCooking Food, float MassKg, FoodState State)> foods,
                            float burnerWatts, float roomCelsius, float seconds)
    {
        while (seconds > 1e-6f)
        {
            float dt = MathF.Min(1f, seconds);
            StepOnce(pan, ref state, foods, burnerWatts, roomCelsius, dt);
            seconds -= dt;
        }
    }

    private static void StepOnce(PanBody pan, ref PanState state, Span<(FoodCooking Food, float MassKg, FoodState State)> foods,
                                 float burnerWatts, float roomCelsius, float dt)
    {
        float t = state.Celsius;
        bool wet = state.WaterKg > 1e-4f;

        // The pan's own losses: the top (water, food and bare base, or the lid) and the side.
        float topArea = pan.BaseArea;
        float topEmissivity = wet && !state.Lidded ? 0.95f : pan.Emissivity;
        float loss = topArea * (Convection(t, roomCelsius, true) * (t - roomCelsius) + Radiation(t, roomCelsius, topEmissivity))
                   + pan.SideArea * (Convection(t, roomCelsius, false) * (t - roomCelsius) + Radiation(t, roomCelsius, pan.Emissivity));
        float evaporated = 0f;
        if (wet && !state.Lidded && t < BoilingCelsius)
            evaporated = Evaporation(t, roomCelsius) * topArea * dt;

        float intoFood = 0f;
        float contactLeft = pan.BaseArea;
        for (int i = 0; i < foods.Length; i++)
        {
            var (food, mass, s) = foods[i];
            float before = s.SurfaceCelsius + 2f * s.CoreCelsius;
            // Only the layer on the base dries and burns: all of a chicken breast, a few grains' depth of rice.
            float layer = MathF.Min(1f, food.ContactArea(mass) * food.ThicknessMetres * 1000f / MathF.Max(1e-3f, mass));
            layer = MathF.Min(layer, pan.BaseArea * food.ThicknessMetres * 1000f / MathF.Max(1e-3f, mass));
            float moistureLeft = layer * (food.WaterLossShare * mass + s.AbsorbedKg) - s.LostKg;
            float steamed = 0f;
            if (wet)
            {
                // In the water: its surface is the water's.
                s.SurfaceCelsius = t;
                if (food.NeedsWater && t >= SimmerCelsius && s.Char < 1f)
                {
                    float share = MathF.Min(dt / MathF.Max(1f, food.SimmerSeconds), MathF.Max(0f, 1f - s.Simmered));
                    float soak = MathF.Min(food.AbsorbsKgPerKg * mass * share, state.WaterKg);
                    s.Simmered += share;
                    s.AbsorbedKg += soak;
                    state.WaterKg -= soak;
                }
            }
            else
            {
                float area = MathF.Min(food.ContactArea(mass), MathF.Max(0f, contactLeft));
                contactLeft -= area;
                float flux = ContactCoefficient * area * (t - s.SurfaceCelsius);
                if (moistureLeft > 0f && t > BoilingCelsius)
                {
                    // Its own steam holds the face at the boil, and the heat that reaches it boils that water off.
                    s.SurfaceCelsius = BoilingCelsius;
                    flux = ContactCoefficient * area * (t - BoilingCelsius);
                    steamed = MathF.Min(moistureLeft, flux * dt / LatentHeat);
                    s.LostKg += steamed;
                }
                else
                    s.SurfaceCelsius += (t - s.SurfaceCelsius) * MathF.Min(1f, dt / SurfaceFollowSeconds);
                if (s.SurfaceCelsius > CharCelsius)
                    s.Char = MathF.Min(1f, s.Char + (s.SurfaceCelsius - CharCelsius) * dt / CharKelvinSeconds);
            }

            // Its middle follows its surface through two stages of half the lag each.
            float half = 0.5f * MathF.Max(1f, food.LagSeconds);
            float k = MathF.Min(1f, dt / half);
            s.MidCelsius += (s.SurfaceCelsius - s.MidCelsius) * k;
            s.CoreCelsius += (s.MidCelsius - s.CoreCelsius) * k;
            s.PeakCoreCelsius = MathF.Max(s.PeakCoreCelsius, s.CoreCelsius);
            float after = s.SurfaceCelsius + 2f * s.CoreCelsius;
            // What warming it took from the pan (out of the water, only the layer on the base), and the water it boiled off its face.
            intoFood += food.SpecificHeat * mass * (wet ? 1f : layer) * (after - before) / 3f + steamed * LatentHeat;
            foods[i] = (food, mass, s);
        }

        float heat = HeatIn(burnerWatts, t) * dt - loss * dt - evaporated * LatentHeat - intoFood;
        state.WaterKg = MathF.Max(0f, state.WaterKg - evaporated);
        float capacity = pan.MassKg * pan.SpecificHeat + state.WaterKg * Water;
        float next = t + heat / capacity;
        if (state.WaterKg > 1e-4f && next > BoilingCelsius)
        {
            // Water holds at the boil, and what is left over boils it away.
            float boiled = (next - BoilingCelsius) * capacity / LatentHeat;
            state.WaterKg = MathF.Max(0f, state.WaterKg - boiled);
            next = BoilingCelsius;
        }
        state.Celsius = next;
    }

    /// <summary>Water's specific heat, J/(kg K), from the materials table.</summary>
    public static readonly float Water = AcousticRegistry.GetProperties("Water").SpecificHeatJKgK;

    /// <summary>Whether a pan's water is at a rolling boil: at the boiling point with heat left over for steam.</summary>
    public static bool Boiling(PanState state, float burnerWatts)
        => state.WaterKg > 1e-4f && state.Celsius >= BoilingCelsius - 0.01f && burnerWatts > 0f;
}
