using System.Diagnostics;
using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core.Nature;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Shelter behind solids and the readers of moving air (docs/PHYSICS_BOUNDARY.md 18.20, steps 3 to 5):
/// the fan's distances, the open giving the weather exactly, a calm behind a building, the cost, and
/// the ear, tree and flame hearing a body pass only when the moving air is on.
/// </summary>
public class AirShelterTests
{
    private readonly ITestOutputHelper _o;
    public AirShelterTests(ITestOutputHelper o) => _o = o;

    private static readonly WindWeather Weather = WindWeather.Steady(6.5f, 250f, 0.3f);

    private static TriangleWorld Wall(float atNorth, float width = 8f, float height = 6f)
    {
        var surface = EntityGeometry.SurfaceOf("Concrete", new Vector3(width, height, 0.4f), 0, 0,
                                               false, 0, 0, emitter: false, moves: false, doorLeaf: false);
        var box = new SolidSpec(1, new Vector3(0f, height * 0.5f, atNorth), Quaternion.Identity,
                                new Vector3(width, height, 0.4f), surface);
        return new TriangleWorldBuilder(250f).Build(new[] { box }, Array.Empty<SolidSpec>());
    }

    [Fact]
    public void TheFanMeetsAWallAtItsDistance()
    {
        var world = Wall(atNorth: 4f);
        var ears = new Vector3(0f, 1.7f, 0f);
        var read = AirShelter.Cast(world, ears, new Vector3(0f, 0f, 1f));
        _o.WriteLine($"wall face 3.8 m upwind: nearest {read.NearestMetres:F2} m, shelter {read.Factor:F2}");
        Assert.InRange(read.NearestMetres, 3.5f, 4.0f);
        Assert.True(read.Factor > 0.5f, "a wall four metres upwind shelters more than half");
        Assert.Equal(AirShelterReading.Open, AirShelter.Cast(null, ears, new Vector3(0f, 0f, 1f)));
        Assert.Equal(AirShelterReading.Open, AirShelter.Cast(TriangleWorld.Empty, ears, new Vector3(0f, 0f, 1f)));
    }

    [Fact]
    public void ACalmBehindABuilding()
    {
        // The wall is two metres upwind: the ear is in its near wake.
        var world = Wall(atNorth: 2f);
        var ears = new Vector3(0f, 1.7f, 0f);
        var read = AirShelter.Cast(world, ears, new Vector3(0f, 0f, 1f));
        _o.WriteLine($"wall face 1.8 m upwind: nearest {read.NearestMetres:F2} m, shelter {read.Factor:F2}");
        Assert.True(read.Factor > 0.9f, "a wall within a metre or two is nearly full shelter");

        var field = new AirField(AirField.SeedOf("city"));
        var open = new AirWorld(field, 1f);
        var sheltered = new AirWorld(field, 1f - read.Factor);
        var at = new Vector3(0f, 1.7f, 0f);
        float openSpeed = open.Sample(Weather, at, 1.7f, 1000.0).Velocity.Length();
        float calmSpeed = sheltered.Sample(Weather, at, 1.7f, 1000.0).Velocity.Length();
        _o.WriteLine($"the weather at 6.5 m/s: open {openSpeed:F2} m/s, behind the wall {calmSpeed:F2} m/s");
        Assert.True(openSpeed > 1f);
        Assert.True(calmSpeed < 0.35f * openSpeed);
    }

    [Fact]
    public void TheOpenGivesExactlyTodaysWeather()
    {
        var empty = new AirWorld(new AirField(AirField.SeedOf("city")), 1f);
        var at = new Vector3(123.4f, 1.7f, -567.8f);
        Assert.Equal(AirSample.Of(Weather, at, 1.7f, 12_345.6),
                     empty.Sample(Weather, at, 1.7f, 12_345.6));

        var listener = new EarWindListener(at, 1.7f, new Vector2(0.4f, -1.2f), 90f, 0.8f);
        Assert.Equal(EarWind.Hear(Weather, listener, 12_345.6),
                     EarWind.Hear(Weather, listener, 12_345.6, empty));
    }

    [Fact]
    public void TheWeatherAloneRendersTheTreeAndFlameExactlyAsBefore()
    {
        var spec = ModelLibrary.Presets.Foliage("park_tree");
        var fireSpec = ModelLibrary.Presets.Fire("fire_pit/shape=c0.9");
        var open = new AirWorld(new AirField(AirField.SeedOf("city")), 1f);
        const int rate = 44100, blocks = 40;
        var a = new FoliageSynth(spec, rate, 7);
        var b = new FoliageSynth(spec, rate, 7);
        for (int i = 0; i < blocks; i++)
        {
            a.ReadWind(Weather, -375f, 195f, 1000.0);
            b.ReadWind(Weather, -375f, 195f, 1000.0, open);
            a.Control(256f / rate);
            b.Control(256f / rate);
            for (int k = 0; k < 256; k++) Assert.Equal(a.Next(), b.Next());
        }

        var fa = new FireSynth(fireSpec, rate, 11);
        var fb = new FireSynth(fireSpec, rate, 11);
        for (int i = 0; i < blocks; i++)
        {
            fa.ReadWind(Weather, 12f, -8f, 1000.0);
            fb.ReadWind(Weather, 12f, -8f, 1000.0, open);
            fa.Control(256f / rate);
            fb.Control(256f / rate);
            for (int k = 0; k < 256; k++) Assert.Equal(fa.Next(), fb.Next());
        }
    }

    [Fact]
    public void ABusAtTheKerbAddsAGustAtTheEar()
    {
        var field = new AirField(AirField.SeedOf("city"));
        // A 12 m bus at 14 m/s passing 2.6 m from the ear.
        field.Add(AirMover.Of(1, new Vector3(2.6f, 1.6f, 0f), new Vector3(2.5f, 3.2f, 12f),
                              0f, new Vector3(0f, 0f, -14f)));
        var moving = new AirWorld(field, 1f);
        var listener = new EarWindListener(new Vector3(0f, 1.7f, 0f), 1.7f, Vector2.Zero, 0f, 1f);
        var quiet = EarWind.Hear(Weather, listener, 1000.0);
        var stirred = EarWind.Hear(Weather, listener, 1000.0, moving);
        _o.WriteLine($"at the ear: weather {quiet.Speed:F2} m/s, with the bus {stirred.Speed:F2} m/s; " +
                     $"left {quiet.LeftDb:F1} -> {stirred.LeftDb:F1} dB SPL");
        Assert.True(stirred.Speed > quiet.Speed + 0.5f, "the bus is felt at the ear");
        Assert.True(stirred.LeftDb > quiet.LeftDb || stirred.RightDb > quiet.RightDb);
    }

    [Fact]
    public void TheClientBuildsItsAirFromItsOwnSnapshotOffThePlacementThread()
    {
        var snapshot = new WorldSnapshot();
        snapshot.DynamicEntities.Add(new EntitySnapshot
        {
            Id = 9,
            Definition = new EntityDefinition
            {
                EntityId = 9,
                Collider = new ColliderComponent { Size = new Vector3(2.5f, 3.2f, 12f) },
            },
            Transform = new Transform { Position = new Vector3(2.6f, 0f, 0f), Rotation = Quaternion.Identity },
            Velocity = new Vector3(0f, 0f, -14f),
        });
        var weather = new WorldWeather();
        weather.Wind = WindWeather.Steady(4.5f, 250f, 0.2f);
        var feed = new AirFeed();
        var at = new Vector3(0f, 1.7f, 0f);
        feed.Update(snapshot, at, weather, enabled: true, seconds: 1000.0);
        for (int i = 0; i < 200 && weather.Air == null; i++) Thread.Sleep(5);
        Assert.NotNull(weather.Air);
        Assert.Equal(1, weather.Air!.Field.Count);
        Assert.NotEqual(AirSample.Of(weather.Wind, at, 1.7f, 1000.0),
                        weather.Air.Sample(weather.Wind, at, 1.7f, 1000.0));

        feed.Update(snapshot, at, weather, enabled: false, seconds: 1000.1);
        Assert.Null(weather.Air);
    }

    [Fact]
    public void TheShelterCacheCastsOnceForAHeldListener()
    {
        var world = Wall(4f);
        var cache = new AirShelterCache();
        var at = new Vector3(0f, 1.7f, 0f);
        var upwind = new Vector3(0f, 0f, 1f);
        for (int i = 0; i < 50; i++)
            cache.At(world, at, upwind, 100.0 + i * 0.005);
        Assert.Equal(1, cache.Casts);
        // A metre away, or half a second on, casts again.
        cache.At(world, at + new Vector3(1.5f, 0f, 0f), upwind, 100.2);
        cache.At(world, at + new Vector3(1.5f, 0f, 0f), upwind, 100.8);
        Assert.Equal(3, cache.Casts);
    }

    [Fact]
    public void TheShelterFanCostsOffThePlacementThread()
    {
        var world = Wall(4f);
        var at = new Vector3(0f, 1.7f, 0f);
        var upwind = new Vector3(0f, 0f, 1f);
        for (int i = 0; i < 20; i++) AirShelter.Cast(world, at, upwind);
        const int casts = 2000;
        var clock = Stopwatch.StartNew();
        float sum = 0f;
        for (int i = 0; i < casts; i++)
            sum += AirShelter.Cast(world, at + new Vector3(0f, 0f, (i % 7) * 0.01f), upwind).Factor;
        clock.Stop();
        double us = clock.Elapsed.TotalMilliseconds * 1000.0 / casts;
        _o.WriteLine($"{casts} fans of eight rays: {us:F2} us each, {clock.Elapsed.TotalMilliseconds:F1} ms all told");
        Assert.True(float.IsFinite(sum));
        Assert.True(us < 500.0, $"{us:F2} us a fan is more than a frame's share off the worker");
    }
}
