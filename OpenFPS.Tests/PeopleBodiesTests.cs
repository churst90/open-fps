using System.Numerics;
using Arch.Core;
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
/// People as parts in the server's body world (docs/PHYSICS_BOUNDARY.md 18.16) on the default map's own floor: the lever off
/// changes nothing, a person who goes down is heard through their parts' own contacts and the parts leave the world when
/// the body is still, a light blow jolts and lets go, a heavy one fells.
/// </summary>
[Collection("BodyFallsLever")]
public class PeopleBodiesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"openfps-people-{Guid.NewGuid():N}");
    private readonly ITestOutputHelper _out;

    public PeopleBodiesTests(ITestOutputHelper output)
    {
        _out = output;
        AcousticRegistry.Initialize();
    }

    public void Dispose()
    {
        BodyWorldSystem.BodyFalls = false;
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void WithTheLeverOffNobodyBecomesParts()
    {
        BodyWorldSystem.BodyFalls = false;
        using var f = new Fixture(_dir);
        var who = f.Person();
        Assert.False(BodyWorldSystem.TryFell(f.World, who, Vector3.Zero));
        Assert.False(BodyWorldSystem.TryStrike(f.World, who, new Vector3(1f, 0f, 0f), f.World.Get<Transform>(who).Position, out _, out _));
        Assert.Equal(0, BodyWorldSystem.PeopleCount(f.World));
    }

    [Fact]
    public void ABodyThatGoesDownIsHeardThroughItsPartsAndThenLeavesTheWorld()
    {
        BodyWorldSystem.BodyFalls = true;
        using var f = new Fixture(_dir);
        var who = f.Person();
        Assert.True(BodyWorldSystem.TryFell(f.World, who, new Vector3(0f, 0f, 1.5f)));
        Assert.Equal(1, BodyWorldSystem.PeopleCount(f.World));
        int ticks = 0;
        while (BodyWorldSystem.PeopleCount(f.World) > 0 && ticks < 700) { f.TickBodies(); ticks++; }
        _out.WriteLine($"the body left the world after {ticks / 30f:F1} s, {f.Heard.Count} impact sounds heard");
        Assert.Equal(0, BodyWorldSystem.PeopleCount(f.World));
        Assert.InRange(ticks, 20, 650);
        Assert.NotEmpty(f.Heard);
        // Several parts land one after another, not one thud at one instant.
        Assert.True(f.Heard.Count >= 3, $"only {f.Heard.Count} parts were heard");
    }

    [Fact]
    public void ALightBlowJoltsAndLetsGoAndAHeavyOneFells()
    {
        BodyWorldSystem.BodyFalls = true;
        using var f = new Fixture(_dir);
        var who = f.Person();
        var at = f.World.Get<Transform>(who).Position;
        Assert.True(BodyWorldSystem.TryStrike(f.World, who, new Vector3(0f, 0f, 3f), at + new Vector3(0f, 1.4f, 0f), out var part, out bool fell));
        Assert.False(fell);
        _out.WriteLine($"a bullet's worth of momentum landed on {part}");
        Assert.Equal(1, BodyWorldSystem.PeopleCount(f.World));
        for (int i = 0; i < 60; i++) f.TickBodies();
        Assert.Equal(0, BodyWorldSystem.PeopleCount(f.World));

        Assert.True(BodyWorldSystem.TryStrike(f.World, who, new Vector3(0f, 0f, 400f), at + new Vector3(0f, 1.4f, 0f), out _, out fell));
        Assert.True(fell);
        for (int i = 0; i < 700 && BodyWorldSystem.PeopleCount(f.World) > 0; i++) f.TickBodies();
        Assert.Equal(0, BodyWorldSystem.PeopleCount(f.World));
    }

    private sealed class Fixture : IDisposable
    {
        public const string MapId = "default";
        public readonly MapManager Maps;
        public readonly World World;
        public readonly TriangleWorld Geometry;
        public AcceptAll Any = new();
        public readonly List<TransientSound> Heard = new();

        public Fixture(string dir)
        {
            string mapDir = Path.Combine(dir, "maps");
            Directory.CreateDirectory(mapDir);
            foreach (string file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "maps"), "*.json"))
                File.Copy(file, Path.Combine(mapDir, Path.GetFileName(file)), overwrite: true);
            var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
            Maps = new MapManager(new MapRepository(mapDir), prefabs);
            Maps.Initialize();
            Assert.True(Maps.TryGetMap(MapId, out World, out _, out _, out _));
            Assert.True(Maps.TryGetGeometry(MapId, out var geometry));
            Geometry = geometry.World;
            for (int i = 0; i < 2000; i++)
            {
                TickBodies();
                if (BodyWorldSystem.IsReady(World)) return;
                Thread.Sleep(5);
            }
            Assert.Fail("the default map's body world was not ready in ten seconds");
        }

        public Entity Person()
        {
            float floor = Geometry.FloorAt(0f, 10f, 1000f, GeometryLayers.Ground, ref Any, out _) + 0.01f;
            var entity = World.Create(
                new PlayerComponent { ConnectionId = 1, Username = "cody" },
                EntityType.Player,
                new Transform { Position = new Vector3(0f, floor, 10f), Rotation = Quaternion.Identity },
                new Velocity { Linear = Vector3.Zero },
                new MaterialComponent { Material = "Generic" },
                new NameComponent { Name = "cody" });
            Maps.IndexEntity(MapId, entity);
            return entity;
        }

        public void TickBodies()
        {
            var contacts = ContactStreams.Of(World);
            contacts.Begin();
            Maps.TryGetGeometry(MapId, out var geometry);
            BodyWorldSystem.Update(MapId, World, geometry, contacts, (id, label, sounds) => Heard.AddRange(sounds));
            contacts.Close();
        }

        public void Dispose() => BodyWorldSystem.Forget(World);
    }
}
