using System.Numerics;
using Arch.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Server.Systems;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The ground reads the snow lying (docs/SNOW_AND_TRACTION.md 2, step 2): over a centimetre the surface is Snow, or
/// Ice where the ice outweighs it, under the open sky and not on water; footsteps, the ground's answer and the tyres
/// follow, and with no snow nothing changes.
/// </summary>
public class SnowGroundTests(ITestOutputHelper output)
{
    private const float Hour = 3600f;

    /// <summary>A pack after an hour of moderate snow at -5 °C: about 6 cm on the open ground, less on the roads.</summary>
    private static SnowPack Snowed()
    {
        var pack = new SnowPack();
        pack.Step(Rainfall.RateFromIntensity(0.5f), 0f, -5f, Hour);
        return pack;
    }

    [Fact]
    public void A_centimetre_is_the_surface_and_ice_where_it_outweighs_the_snow()
    {
        Assert.Null(SnowGround.Top(new SnowColumn()));
        // 0.9 mm of water at 100 kg/m³ is 9 mm deep: a dusting.
        Assert.Null(SnowGround.Top(new SnowColumn { SnowMm = 0.9f, Density = 100f }));
        Assert.Equal("Snow", SnowGround.Top(new SnowColumn { SnowMm = 1f, Density = 100f }));
        Assert.Equal("Ice", SnowGround.Top(new SnowColumn { SnowMm = 2f, Density = 100f, IceMm = 9f }));
        Assert.Equal("Snow", SnowGround.Top(new SnowColumn { SnowMm = 9f, Density = 100f, IceMm = 2f }));
    }

    [Fact]
    public void The_carriageway_reads_the_road_and_water_takes_none()
    {
        var lying = SnowLying.Of(Snowed());
        Assert.True(lying.Any);
        Assert.Equal(SnowBed.Road, SnowGround.BedOf("Asphalt"));
        Assert.Equal(SnowBed.Open, SnowGround.BedOf("Concrete"));
        Assert.Equal(lying.Open, lying.On("Grass"));
        Assert.Equal(lying.Road, lying.On("Asphalt"));
        Assert.Null(lying.On("Water"));
        Assert.Null(SnowLying.None.On("Grass"));
        Assert.Same(SnowLying.None, SnowLying.Of(new SnowPack()));
        Assert.Same(lying, SnowLying.Of(Snowed(), lying));
    }

    [Fact]
    public void Snow_buries_the_leaves()
    {
        Assert.True(LitterField.LiesOn("Grass"));
        Assert.False(LitterField.LiesOn("Snow"));
        Assert.False(LitterField.LiesOn("Ice"));
    }

    /// <summary>A concrete yard, and a roof 3 m up over the half east of x = 20.</summary>
    private static ClientAudioHarness Yard()
    {
        var h = new ClientAudioHarness();
        Solid(h, 1, new Vector3(0f, -0.25f, 0f), new Vector3(200f, 0.5f, 200f), "Concrete");
        Solid(h, 2, new Vector3(40f, 3.1f, 0f), new Vector3(40f, 0.2f, 40f), "Concrete");
        h.StandAt(Vector3.Zero);
        h.Tick();
        return h;
    }

    private static void Solid(ClientAudioHarness h, int id, Vector3 at, Vector3 size, string material)
    {
        var def = new EntityDefinition
        {
            EntityId = id,
            Type = EntityType.StaticObject,
            Transform = new Transform { Position = at, Rotation = Quaternion.Identity },
        };
        def.Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = true };
        def.Material.Material = material;
        h.World.RegisterDefinition(def);
    }

    [Fact]
    public void A_step_is_on_snow_under_the_sky_and_on_the_floor_under_a_roof()
    {
        var h = Yard();
        var world = h.Audio.World;
        Assert.Equal("Concrete", world.SurfaceAt(new Vector3(0f, 0f, 0f), "Concrete"));
        h.Facade.Weather.Snow = SnowLying.Of(Snowed());
        Assert.Equal("Snow", world.SurfaceAt(new Vector3(0f, 0f, 0f), "Concrete"));
        Assert.Equal("Concrete", world.SurfaceAt(new Vector3(40f, 0f, 0f), "Concrete"));
        Assert.Equal("Water", world.SurfaceAt(new Vector3(0f, 0f, 0f), "Water"));
    }

    [Fact]
    public void Snow_quietens_the_grounds_answer_and_a_roof_keeps_it_off()
    {
        var h = Yard();
        var mouth = new Vector3(3f, 1.6f, 0f);
        float Treble(Vector3 at)
        {
            var e = new SpatialEmitter { EntityId = -5_100_000, Position = at };
            h.Audio.World.ApplyRecordedGround(ref e, h.World.GetSnapshot());
            return e.GroundHighGain;
        }
        float bare = Treble(mouth);
        h.Facade.Weather.Snow = SnowLying.Of(Snowed());
        float snowed = Treble(mouth);
        output.WriteLine($"reflected treble {bare:F3} off bare concrete, {snowed:F3} off snow");
        Assert.True(snowed < bare * 0.7f, $"the bounce's treble comes back at {bare:F2} off bare concrete, {snowed:F2} off snow");

        // Under the roof the bounce is off the dry floor as before.
        h.StandAt(new Vector3(40f, 0f, 0f));
        h.Tick();
        h.Facade.Weather.Snow = SnowLying.None;
        float under = Treble(new Vector3(43f, 1.6f, 0f));
        h.Facade.Weather.Snow = SnowLying.Of(Snowed());
        Assert.Equal(under, Treble(new Vector3(43f, 1.6f, 0f)));
    }

    /// <summary>A driven car on a lot of open ground; one under a deck 3 m up keeps the ground's own surface.</summary>
    [Theory]
    [InlineData(false, "Snow")]
    [InlineData(true, "Concrete")]
    public void A_driven_cars_tyres_meet_the_snow_under_the_sky(bool roofed, string expected)
    {
        string map = roofed ? "snow_ground_roofed" : "snow_ground_open";
        var world = World.Create();
        var grid = new SpatialGrid<Entity>(10f);
        try
        {
            Static(world, grid, new Vector3(0, -0.5f, 0), new Vector3(100, 1, 100), "Concrete");
            if (roofed) Static(world, grid, new Vector3(0, 3.1f, 0), new Vector3(40, 0.2f, 40), "Concrete");
            var profile = MachineRegistry.VehicleFor("i4_economy");
            var car = world.Create(
                new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One },
                new DriveComponent { Preset = "i4_economy", Speed = 5f, EngineOn = true, EngineOnFor = 10f },
                new Velocity { Linear = new Vector3(0, 0, 5f) }, new MaterialComponent { Material = "Metal" },
                new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(profile.WidthMetres, profile.HeightMetres, profile.LengthMetres), IsSolid = true });
            world.Create(new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One },
                         new OccupantComponent { RootEntityId = car.Id, SeatIndex = 0, Controls = true });
            // The server's statics as triangles, as a map's are: the roof is looked for in them.
            new OpenFPS.Server.Core.ServerGeometry(250f).Rebuild(world, grid);
            SnowSystem.Update(map, Rainfall.RateFromIntensity(0.5f), 0f, -5f, Hour);

            for (int i = 0; i < 3; i++)
                DrivingSystem.Update(world, grid, new Vector3(-50, -10, -50), new Vector3(50, 50, 50), PhysicsConstants.FixedDeltaTime, mapId: map);
            Assert.True(DrivingSystem.TryGetWheels(world, car, out var wire));
            foreach (var w in wire!) Assert.Equal(expected, RoadSurfaces.NameOf(w.Surface));
        }
        finally { World.Destroy(world); }
    }

    private static void Static(World world, SpatialGrid<Entity> grid, Vector3 at, Vector3 size, string material)
    {
        var e = world.Create(new Transform { Position = at, Rotation = Quaternion.Identity, Scale = Vector3.One },
            new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = true },
            new MaterialComponent { Material = material });
        grid.AddOverlapping(at, size, e, isStatic: true);
    }
}
