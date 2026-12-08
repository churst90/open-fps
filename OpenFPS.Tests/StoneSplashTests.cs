using System.Numerics;
using Arch.Core;
using OpenFPS.Acoustics;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A thing let go over water (docs/OPEN_WORLD.md 7.8): on the city map's fountain pool (a real water_surface box,
/// 10.4 m across and 0.35 m deep) a stone goes in with a splash and no knock, sinks at the pace drag gives it and
/// rests on the bottom out of reach; a thing lighter than water floats at its draft and can be picked up.
/// </summary>
public class StoneSplashTests : IDisposable
{
    private const string MapId = "city";
    private const float PoolX = -325f, PoolZ = 227f;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"openfps-splash-{Guid.NewGuid():N}");
    private readonly ITestOutputHelper _out;
    private readonly MapManager _maps;
    private readonly World _world;
    private readonly float _gravity;
    private readonly List<(int Tick, string Label, List<TransientSound> Sounds)> _heard = new();
    private int _ticks;
    private readonly List<Entity> _destroyed = new();

    public StoneSplashTests(ITestOutputHelper output)
    {
        _out = output;
        AcousticRegistry.Initialize();
        string mapDir = Path.Combine(_dir, "maps");
        Directory.CreateDirectory(mapDir);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "maps", "city.json"), Path.Combine(mapDir, "city.json"), overwrite: true);
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        _maps = new MapManager(new MapRepository(mapDir), prefabs);
        _maps.Initialize();
        Assert.True(_maps.TryGetMap(MapId, out _world, out _, out _, out _));
        _gravity = PhysicsConstants.GravityOf(_world);
        for (int i = 0; i < 6000; i++)
        {
            Tick();
            if (BodyWorldSystem.IsReady(_world)) return;
            Thread.Sleep(5);
        }
        Assert.Fail("the city's body world was not ready in thirty seconds");
    }

    public void Dispose()
    {
        BodyWorldSystem.Forget(_world);
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
    }

    private void Tick()
    {
        var contacts = ContactStreams.Of(_world);
        contacts.Begin();
        _maps.TryGetGeometry(MapId, out var geometry);
        BodyWorldSystem.Update(MapId, _world, geometry, contacts,
                               (id, label, sounds) => _heard.Add((_ticks, label, sounds.ToList())),
                               gone: e => { _destroyed.Add(e); _maps.DestroyEntity(MapId, e); });
        contacts.Close();
        _ticks++;
    }

    private Entity Stone(Vector3 at)
    {
        var e = _maps.SpawnPrefab(MapId, "stone", at);
        Assert.NotEqual(Entity.Null, e);
        return e;
    }

    private Entity Plank(Vector3 at)
    {
        // A test-only body: a 20 cm cube of pine, 0.5 kg, a tenth of its box of wood.
        var e = _maps.SpawnEntity(MapId, w => w.Create(
            new Transform { Position = at, Rotation = Quaternion.Identity },
            new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.2f, 0.2f, 0.2f), IsSolid = false },
            new MaterialComponent { Material = "Wood", Variant = "0" },
            new IdentityComponent { Name = "Block of wood" },
            new ItemComponent { MassKg = 0.5f, Hands = 1, WeaponId = "" },
            EntityType.Item));
        Assert.NotEqual(Entity.Null, e);
        return e;
    }

    private int RunUntilStill(Entity item, int maxTicks = 6000)
    {
        int n = 0;
        while (n++ < maxTicks && BodyWorldSystem.IsMoving(_world, item)) Tick();
        return n;
    }

    [Fact]
    public void AStoneIntoThePoolSplashesWithNoKnockSinksAndRestsOnTheBottomOutOfReach()
    {
        var at = new Vector3(PoolX + 2.5f, 0.35f + 2f, PoolZ);
        var stone = Stone(at);
        Assert.True(BodyWorldSystem.TryLaunch(_world, stone, "Stone", new Vector3(2f, 0f, 0f), out string why), why);
        int start = _ticks;
        int ticks = RunUntilStill(stone);
        float seconds = ticks * BodyWorld.StepSeconds * BodyWorld.StepsPerTick;
        _out.WriteLine($"{ticks} ticks ({seconds:F2} s) to rest; heard {_heard.Count} event(s)");

        // One event, a splash by the bullet's own law: no hard-floor knock.
        Assert.Single(_heard);
        foreach (var s in _heard[0].Sounds) _out.WriteLine($"{s.Character} {s.LevelDb:F1} dB {s.Hz:F0} Hz key '{s.SynthKey}' delay {s.DelaySeconds:F3}");
        // The splash by the bullet's water-entry key (slap, cavity, bubble, drops), never a stone's own knock on a floor.
        Assert.All(_heard[0].Sounds, x => Assert.Contains(":Water:", x.SynthKey));
        Assert.StartsWith("bullet:hit:", _heard[0].Sounds[0].SynthKey);

        // On the bottom, 0.35 m down (the box's depth), out of reach.
        var t = _world.Get<Transform>(stone);
        _out.WriteLine($"rests at {t.Position}");
        Assert.True(_world.Has<SubmergedComponent>(stone));
        Assert.Equal(0f + 0.5f * 0.05f, t.Position.Y, 0.05f);
        Assert.InRange(t.Position.X, PoolX, PoolX + 5.2f);

        // The sink follows from drag: the closed form's time to fall the depth under the surface, from the speed at
        // the surface, against the run's time from entering to rest (the run's entry is the contact's tick).
        var body = WaterEntry.BodyOf(new ItemShape(ItemShapeKind.Block, new Vector3(0.08f, 0.05f, 0.06f)), 0.3f, "Rock");
        float vEntry = MathF.Sqrt(2f * _gravity * 2f);
        float figure = Immersion.FallSeconds(body, vEntry, 0.35f - body.HeightMetres, _gravity);
        _out.WriteLine($"stone: V {body.VolumeM3 * 1e6f:F0} cm3, A {body.AreaM2 * 1e4f:F1} cm2, terminal {body.TerminalMetresPerSecond(_gravity):F2} m/s, closed form {figure:F3} s");
        Assert.True(body.Sinks);
        Assert.InRange(seconds - (_heard[0].Tick - start) * BodyWorld.StepSeconds * BodyWorld.StepsPerTick, figure * 0.5f, figure * 2f + 0.1f);
    }

    [Fact]
    public void ADroppedStoneIsAQuieterSplashThanAThrownOne()
    {
        var thrown = Stone(new Vector3(PoolX + 2.5f, 0.35f + 2f, PoolZ));
        Assert.True(BodyWorldSystem.TryLaunch(_world, thrown, "Stone", new Vector3(0f, -9f, 0f), out string why), why);
        RunUntilStill(thrown);
        var dropped = Stone(new Vector3(PoolX + 3.5f, 0.35f + 1f, PoolZ));
        Assert.True(BodyWorldSystem.TryLaunch(_world, dropped, "Stone", Vector3.Zero, out why), why);
        RunUntilStill(dropped);
        foreach (var h in _heard) _out.WriteLine($"tick {h.Tick} {h.Label}: " + string.Join("; ", h.Sounds.Select(s => $"{s.Character} {s.LevelDb:F1} dB {s.Hz:F0} Hz")));
        Assert.Equal(2, _heard.Count);
        float Loudest(List<TransientSound> l) => l.Max(s => s.LevelDb);
        Assert.True(Loudest(_heard[1].Sounds) < Loudest(_heard[0].Sounds));
    }

    [Fact]
    public void ATimberBlockFloatsAtItsDraftAndStaysInTheWorldToBePickedUp()
    {
        var block = Plank(new Vector3(PoolX + 2.5f, 0.35f + 0.5f, PoolZ));
        Assert.True(BodyWorldSystem.TryLaunch(_world, block, "Block of wood", Vector3.Zero, out string why), why);
        RunUntilStill(block);
        Assert.True(_world.IsAlive(block));
        Assert.False(_world.Has<SubmergedComponent>(block));
        var body = WaterEntry.BodyOf(new ItemShape(ItemShapeKind.Block, new Vector3(0.2f, 0.2f, 0.2f)), 0.5f, "Wood");
        Assert.False(body.Sinks);
        var t = _world.Get<Transform>(block);
        // Its middle is where its draft puts it: the surface plus half its height less its draft.
        Assert.Equal(Immersion.FloatingY(body, 0.35f), t.Position.Y, 0.01f);
        Assert.True(t.Position.Y + 0.5f * body.HeightMetres > 0.35f, "it rides above the surface");
        Assert.Empty(_destroyed);
    }

    [Fact]
    public void ABodyTakesLongerToSinkTheLessItWeighsAndAFloaterDoesNotSink()
    {
        var stone = WaterEntry.BodyOf(new ItemShape(ItemShapeKind.Block, new Vector3(0.08f, 0.05f, 0.06f)), 0.3f, "Rock");
        var light = new Immersion.Body(0.05f, 2e-5f, stone.AreaM2);
        Assert.True(Immersion.FallSeconds(light, 0f, 1f, _gravity) > Immersion.FallSeconds(stone, 0f, 1f, _gravity));
        Assert.False(new Immersion.Body(0.5f, 0.0008f * 2f, 0.04f).Sinks);
    }

    [Theory]
    [InlineData(6.3f, 3f)]
    [InlineData(14f, 3f)]
    [InlineData(0.5f, 2f)]
    public void TheIntegratedSinkMatchesTheClosedFormOfQuadraticDrag(float entry, float depth)
    {
        // A stone's body; the water 'depth' metres deep. The closed form is for a body wholly under, so the
        // body's own height (3 cm here) is the share the run spends going under, a fraction of the whole.
        var body = WaterEntry.BodyOf(new ItemShape(ItemShapeKind.Block, new Vector3(0.08f, 0.05f, 0.06f)), 0.3f, "Rock");
        var state = Immersion.Enter(body, Vector3.Zero, 0f, new Vector3(0f, -entry, 0f));
        float bottom = -depth;
        float seconds = 0f;
        while (!state.AtRest && seconds < 60f) { Immersion.Step(ref state, body, 0f, bottom, _gravity, 1f / 240f); seconds += 1f / 240f; }
        float figure = Immersion.FallSeconds(body, entry, depth - body.HeightMetres, _gravity);
        _out.WriteLine($"entry {entry} m/s, {depth} m: run {seconds:F3} s, closed form {figure:F3} s, terminal {body.TerminalMetresPerSecond(_gravity):F2} m/s");
        Assert.True(state.AtRest);
        Assert.Equal(figure, seconds, figure * 0.08f + 0.01f);
    }
}
