using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;
using GShapes = OpenFPS.Graphics.Shapes;

namespace OpenFPS.Tests;

/// <summary>
/// Stage 5 step 5 of docs/GRAPHICS.md: fire and smoke. A fire's light is the radiated share of its heat at a flame's
/// luminous efficacy; its flames stand as tall as its heat makes them and lean in the wind at mid-flame; its smoke rises
/// at the plume's speed, bends downwind and thins as it widens; a fire is drawn at the point of its life the sound is.
/// In a picture the flames glow orange and light the ground, and a car's smoke darkens the sky behind it.
/// </summary>
public class FireFlamesTests
{
    private readonly ITestOutputHelper _output;
    public FireFlamesTests(ITestOutputHelper output) => _output = output;

    private static WindAir Wind(float east, float north = 0f) => new(east, north, 0.1f, 0, 0, 0);

    private static FireFlames.Placed Pit(Vector3 at, double? litAt = null, int id = 1)
        => new(id, at, at.Y, Quaternion.Identity, FireSpec.GardenFirePit, litAt);

    private static FireFlames.Frame Burn(FireFlames.Placed fire, WindAir wind, double now = 0.0)
        => FireFlames.Build(new[] { fire }, null, Vector3.Zero, now, wind);

    /// <summary>The blackbody law checked at known points: illuminant A's efficacy, D65's white, a candle.</summary>
    [Fact]
    public void A_blackbody_has_the_efficacy_and_colour_it_is_known_by()
    {
        double a = FireLight.PlanckEfficacy(2856.0);
        var white = FireLight.PlanckColour(6504.0);
        var flame = FireLight.Colour;
        // A candle by the same law: its ~80 W, the fires' radiated share of it, at its soot's ~1800 K.
        double candle = FireLight.Candela(80.0 * FireSpread.RadiantFraction * FireLight.PlanckEfficacy(1800.0));
        _output.WriteLine($"2856 K: {a:F2} lm/W; 6504 K: {white}; {FireLight.VisibleKelvin} K: {flame}, {FireLight.Efficacy:F4} lm/W;"
                        + $" a candle's 80 W at 1800 K: {candle:F2} cd");
        // A blackbody at illuminant A's temperature gives about 15-17 lm/W of all it radiates.
        Assert.InRange(a, 14.0, 18.0);
        // Near D65 the blackbody is near white.
        Assert.InRange(white.X / white.Y, 0.85f, 1.15f);
        Assert.InRange(white.Z / white.Y, 0.85f, 1.25f);
        // A flame's colour is orange: red over green over blue.
        Assert.True(flame.X > flame.Y && flame.Y > flame.Z, $"orange: {flame}");
        // A candle is about 0.7-1 cd (Hollan 2006); the law is good to a factor of two there.
        Assert.InRange(candle, 0.5, 2.0);
    }

    /// <summary>A fire pit in still air: its flames stand upright from its bed as tall as the preset, its smoke rises
    /// straight up thinning as it widens, and its glow is its radiated share's lumens.</summary>
    [Fact]
    public void A_fire_pit_in_still_air_burns_upright_and_smokes_straight_up()
    {
        var spec = FireSpec.GardenFirePit;
        var frame = Burn(Pit(Vector3.Zero), Wind(0f));
        var (nx, nz, _) = OpenFPS.Sound.Core.Nature.FireSynth.CellGrid(spec);
        Assert.Equal(0, frame.Flames.Length % 4);
        Assert.InRange(frame.Flames.Length / 4, 1, nx * nz);
        var foot = frame.Flames[0];
        var head = frame.Flames[2];
        _output.WriteLine($"{frame.Flames.Length / 4} flames, foot {foot.At}, head {head.At}, luminance {foot.Value:F0} cd/m²;"
                        + $" smoke {frame.Smoke.Length / 4} rows, {frame.Smoke[2].Value:F2} deep at the tip; glow {frame.Glows[0].Candela:F0} cd to {frame.Glows[0].FalloffMetres:F0} m");
        Assert.Equal(0.5f * spec.FuelHeightMetres, foot.At.Y, 3);
        Assert.True(Vector3.Distance(foot.Axis, Vector3.UnitY) < 1e-4f, $"upright: {foot.Axis}");
        Assert.Equal(1.5f * spec.FlameHeightMetres, head.Up, 3);
        Assert.Equal(spec.FlameHeightMetres, foot.Length, 3);

        Assert.Equal(4 * FireFlames.SmokeRows, frame.Smoke.Length);
        var first = frame.Smoke[2];
        var last = frame.Smoke[^1];
        Assert.InRange(last.At.Y - first.At.Y, 10f, 40f);
        Assert.InRange(MathF.Abs(last.At.X) + MathF.Abs(last.At.Z), 0f, 1e-3f);
        Assert.True(last.HalfWidth > first.HalfWidth, "the plume widens");
        // Halfway up it is thinner than at the flames' tip; the last row has faded out.
        Assert.True(frame.Smoke[4 * (FireFlames.SmokeRows / 2)].Value < first.Value, "the smoke thins as it widens");
        Assert.Equal(0f, last.Value);
        Assert.Equal(0f, frame.Smoke[0].Value);
        Assert.InRange(first.Value, 0.05f, 2f);

        double lumens = FireLight.Lumens(FireSpread.RadiantFraction * spec.HeatReleaseKw);
        Assert.Single(frame.Glows);
        Assert.Equal((float)FireLight.Candela(lumens), frame.Glows[0].Candela, 1);
        Assert.InRange(frame.Glows[0].Candela, 50f, 1000f);
    }

    /// <summary>In a wind the flames lean downwind and the smoke is carried that way, further than it rises.</summary>
    [Fact]
    public void The_wind_leans_the_flames_and_carries_the_smoke()
    {
        var still = Burn(Pit(Vector3.Zero), Wind(0f));
        var windy = Burn(Pit(Vector3.Zero), Wind(8f));
        var north = Burn(Pit(Vector3.Zero), Wind(0f, 8f));
        var axis = windy.Flames[0].Axis;
        float lean = MathF.Acos(axis.Y) * 180f / MathF.PI;
        var top = windy.Smoke[^1].At;
        _output.WriteLine($"flame axis {axis} ({lean:F0} degrees); smoke top {top} against {still.Smoke[^1].At} in still air");
        Assert.True(axis.X > 0.3f && MathF.Abs(axis.Z) < 1e-4f, $"leans east: {axis}");
        Assert.True(north.Flames[0].Axis.Z > 0.3f, $"a north wind's leans north: {north.Flames[0].Axis}");
        Assert.True(top.X > top.Y, $"carried further than it rises: {top}");
        Assert.True(top.Y < still.Smoke[^1].At.Y, "the bent plume is lower");
        // A stiffer wind thins the smoke: the same soot through a faster stream.
        Assert.True(windy.Smoke[6].Value < still.Smoke[6].Value, "thinner in wind");
    }

    /// <summary>A fire burns at its life's share: small while it grows, none when out, less under water.</summary>
    [Fact]
    public void A_fire_is_drawn_at_the_point_of_its_life()
    {
        var spec = FireSpec.GardenFirePit;
        var full = Burn(Pit(Vector3.Zero), Wind(0f));
        var young = Burn(Pit(Vector3.Zero, litAt: 0.0), Wind(0f), now: 0.25 * spec.GrowthSeconds);
        // The quad reaches 1.5 flame heights, room for the tip to rise on a puff.
        float h(FireFlames.Frame f) => f.Flames[2].Up / 1.5f;
        _output.WriteLine($"flames {h(full):F2} m tall, a quarter through its growth {h(young):F2} m;"
                        + $" glows {full.Glows[0].Candela:F0} and {young.Glows[0].Candela:F0} cd");
        Assert.True(h(young) < 0.5f * h(full), "a young fire's flames are short");
        Assert.InRange(young.Glows[0].Candela / full.Glows[0].Candela, 0.05f, 0.08f);

        var fire = Pit(Vector3.Zero);
        Assert.Equal(1f, FireFlames.Share(fire, 0.0, running: true, quench: 0f));
        Assert.Equal(0.5f, FireFlames.Share(fire, 0.0, running: true, quench: 0.5f), 4);
        Assert.Equal(0f, FireFlames.Share(fire, 0.0, running: false, quench: 0f));
    }

    /// <summary>The nearest fires are drawn, and no more than the most.</summary>
    [Fact]
    public void Only_the_nearest_fires_are_drawn()
    {
        var fires = Enumerable.Range(0, 40).Select(i => Pit(new Vector3(10f * i, 0f, 0f), id: i + 1)).ToList();
        var far = Pit(new Vector3(0f, 0f, FireFlames.RangeMetres + 10f), id: 99);
        fires.Add(far);
        var frame = FireFlames.Build(fires, null, Vector3.Zero, 0.0, Wind(0f));
        Assert.Equal(FireFlames.MaxFires, frame.Glows.Length);
        Assert.Equal(Enumerable.Range(1, FireFlames.MaxFires), frame.Glows.Select(g => g.Id).OrderBy(i => i));
        Assert.InRange(frame.Flames.Length / 4, 1, FireFlames.MaxFlames);
        Assert.InRange(frame.Smoke.Length / 4, 1, FireFlames.MaxSmoke);
    }

    /// <summary>A car's smoke is darker and thicker than a wood fire's of the same heat.</summary>
    [Fact]
    public void A_cars_smoke_is_thicker_and_darker_than_wood_smoke()
    {
        Assert.True(FireFlames.SootPerKw(FireFuel.Vehicle) > 2f * FireFlames.SootPerKw(FireFuel.Logs));
        Assert.True(FireFlames.SmokeAlbedo(FireFuel.Vehicle) < FireFlames.SmokeAlbedo(FireFuel.Logs));
        var car = FireFlames.Build(new[] { new FireFlames.Placed(1, Vector3.Zero, 0f, Quaternion.Identity, FireSpec.BurningCar, null) },
                                   null, Vector3.Zero, 0.0, Wind(3f));
        _output.WriteLine($"a burning car: {car.Flames.Length / 4} flames at {car.Flames[0].Value:F0} cd/m², smoke {car.Smoke[2].Value:F2} deep at the tip,"
                        + $" {car.Smoke[4 * 8].Value:F2} halfway; {car.Glows[0].Candela:F0} cd");
        Assert.True(car.Smoke[2].Value > 1f, "a car's smoke is opaque at the flames' tip");
    }

    /// <summary>The client finds a snapshot's fires by their sound keys, with when they were lit.</summary>
    [Fact]
    public void The_client_finds_fires_by_their_sound_keys()
    {
        var snap = new WorldSnapshot();
        snap.Entities[4] = Entity(4, "fire:fire_pit/lit=5.0", new Vector3(2f, 0.6f, 3f));
        snap.Entities[5] = Entity(5, "engine:nascar_v8", new Vector3(9f, 0.6f, 3f));
        var fires = FireFlames.Gather(snap);
        var fire = Assert.Single(fires);
        Assert.Equal(4, fire.Id);
        Assert.Equal(5.0, fire.LitAt);
        Assert.Equal(-0.4f, fire.Floor, 4);
        Assert.Equal(FireSpec.GardenFirePit.HeatReleaseKw, fire.Spec.HeatReleaseKw);
    }

    private static EntitySnapshot Entity(int id, string sound, Vector3 at) => new()
    {
        Id = id,
        Definition = new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.9f, 0.45f, 0.9f), IsSolid = false },
            SoundEmitter = new SoundEmitterComponent { SoundId = sound },
        },
        Transform = new Transform { Position = at, Rotation = Quaternion.Identity },
    };

    // ── Pictures ────────────────────────────────────────────────────────────────────────────────

    private const int PW = 320, PH = 200;

    private static float Luma(byte[] rgba, int i) => 0.2126f * rgba[i] + 0.7152f * rgba[i + 1] + 0.0722f * rgba[i + 2];

    /// <summary>A grey yard seen from 1.7 m at <paramref name="hour"/>, with <paramref name="fire"/> burning in it or
    /// none, the eye looking at <paramref name="look"/>.</summary>
    private static byte[] Yard(float hour, FireFlames.Placed? fire, Vector3 look, WindAir wind)
    {
        Vector3 eye = new(0f, 1.7f, 0f);
        byte[]? rgba = Renderer.Picture(PW, PH, scene =>
        {
            var frame = fire is { } f ? FireFlames.Build(new[] { f }, null, eye, 0.0, wind) : null;
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(hour, 80), null, eye, fires: frame);
            var (p, n, i) = GShapes.Box(new Vector3(200f, 0.1f, 200f));
            scene.Place(scene.Mesh(p, n, i, baseColor: new Vector3(0.4f), roughness: 0.9f, metallic: 0f),
                        new Vector3(0f, -0.05f, 50f), Quaternion.Identity);
            scene.Camera(eye, look);
        }, out string error);
        Assert.True(rgba != null, error);
        return rgba!;
    }

    /// <summary>At night a fire pit's flames are an orange the brightest thing in view, and its light falls on the
    /// ground in front of it.</summary>
    [GraphicsFact]
    public void At_night_the_flames_glow_orange_and_light_the_ground()
    {
        var pit = Pit(new Vector3(0f, 0f, 5f));
        var look = new Vector3(0f, 0.6f, 5f);
        byte[] dark = Yard(23f, null, look, Wind(0f)), lit = Yard(23f, pit, look, Wind(0f));
        GraphicsForTests.Keep("stage5-fire-night-none", dark, PW, PH);
        GraphicsForTests.Keep("stage5-fire-night", lit, PW, PH);
        var flame = new List<int>();
        for (int i = 0; i < PW * PH * 4; i += 4)
            if (Luma(lit, i) - Luma(dark, i) > 60f) flame.Add(i);
        float r = (float)flame.Average(i => lit[i]), g = (float)flame.Average(i => lit[i + 1]), b = (float)flame.Average(i => lit[i + 2]);
        // The ground between the eye and the fire: the bottom rows.
        float before = 0f, after = 0f;
        int n = 0;
        for (int y = PH - 20; y < PH; y++)
            for (int x = PW / 4; x < 3 * PW / 4; x++)
            {
                int i = 4 * (y * PW + x);
                before += Luma(dark, i);
                after += Luma(lit, i);
                n++;
            }
        // The smoke over the flames: the middle columns of the picture's top quarter, well over the flames' tip.
        float smokeLit = 0f, smokeDark = 0f;
        int m = 0;
        for (int y = 2; y < PH / 4; y++)
            for (int x = PW / 2 - 8; x < PW / 2 + 8; x++)
            {
                int i = 4 * (y * PW + x);
                smokeDark += Luma(dark, i);
                smokeLit += Luma(lit, i);
                m++;
            }
        _output.WriteLine($"{flame.Count} pixels brighter by 60 levels, mean colour ({r:F0}, {g:F0}, {b:F0});"
                        + $" the ground in front {before / n:F1} levels without the fire, {after / n:F1} with it;"
                        + $" the smoke over it {smokeDark / m:F1} and {smokeLit / m:F1}");
        Assert.True(smokeLit / m > smokeDark / m + 10f, $"the fire lights its smoke from below: {smokeLit / m:F1}");
        Assert.True(flame.Count > 150, $"the flames fill part of the view: {flame.Count}");
        Assert.True(r > g && g > b, $"orange: ({r:F0}, {g:F0}, {b:F0})");
        Assert.True(after / n > before / n + 5f, $"the fire lights the ground: {before / n:F1} to {after / n:F1}");
    }

    /// <summary>
    /// By day a burning car's smoke darkens the sky behind it and drifts downwind. The darkening is measured as a share of
    /// the sky's own display light, not in levels: the sky seen north from the yard at noon is the side away from the sun, and
    /// when the cube was corrected to the game's axes (12-14) its level there fell from 168 to 98 levels, which took the
    /// smoke's darkening from 58 levels to 23 though the smoke is the same (it lets 0.56 of the sky's light through now, 0.39 over
    /// the old mirrored sky: the smoke is lit by the sun and ambient alike, and the sky behind it is now the dimmer side).
    /// The smoke pixels are those that lose over a
    /// fifth of their linear light (the encoded level to the power 2.2); their mean ratio of smoke to sky must be under 0.7.
    /// </summary>
    [GraphicsFact]
    public void By_day_a_cars_smoke_darkens_the_sky()
    {
        var car = new FireFlames.Placed(1, new Vector3(0f, 0f, 40f), 0f, Quaternion.Identity, FireSpec.BurningCar, null);
        var look = new Vector3(0f, 12f, 40f);
        byte[] clear = Yard(12f, null, look, Wind(3f)), smoky = Yard(12f, car, look, Wind(3f));
        GraphicsForTests.Keep("stage5-smoke-none", clear, PW, PH);
        GraphicsForTests.Keep("stage5-smoke", smoky, PW, PH);
        int covered = 0, right = 0, left = 0;
        double ratios = 0.0, skyLevel = 0.0;
        for (int y = 0; y < PH / 2; y++)
            for (int x = 0; x < PW; x++)
            {
                int i = 4 * (y * PW + x);
                double sky = Math.Pow(Luma(clear, i) / 255.0, 2.2), seen = Math.Pow(Luma(smoky, i) / 255.0, 2.2);
                if (sky < 1e-3 || seen > 0.8 * sky) continue;
                covered++;
                ratios += seen / sky;
                skyLevel += Luma(clear, i);
                if (x > PW / 2) right++; else left++;
            }
        double ratio = covered > 0 ? ratios / covered : 1.0;
        _output.WriteLine($"{covered} pixels of the upper half lose over a fifth of the sky's light, to {ratio:F2} of it on the mean"
                        + $" (the sky there {(covered > 0 ? skyLevel / covered : 0):F0} levels); {right} right of the middle (east, downwind), {left} left");
        Assert.True(covered > 500, $"the smoke covers sky: {covered}");
        Assert.True(ratio < 0.7, $"the smoke is dark: it lets {ratio:F2} of the sky's light through");
        Assert.True(right > left, $"carried east: {right} against {left}");
    }
}
