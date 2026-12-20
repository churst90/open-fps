using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Environment;
using OpenFPS.Materials;
using OpenFPS.Sound;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Models;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The city bus in stills (docs/GRAPHICS.md, the bus at night): side-on and from ahead and to the right, under one
/// street lamp with a lit wall behind it at night, and by day. The stills go to OPENFPS_GRAPHICS_OUT.
/// </summary>
public class BusNightPictureTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _out;
    public BusNightPictureTests(Xunit.Abstractions.ITestOutputHelper output) => _out = output;

    private static EntitySnapshot Bus(int id)
    {
        var def = new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(2.6f, 3.2f, 12.2f), IsSolid = false },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = "engine:transit_bus" },
        };
        // Facing +x so a camera on the -z side sees it side-on, its front to the right of the picture's middle.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        return new EntitySnapshot { Id = id, Definition = def, Transform = new Transform { Position = new Vector3(0f, 0.4f, 0f), Rotation = turn } };
    }

    private static SolidSpec Slab(int owner, Vector3 centre, Vector3 size, string material)
        => SolidSpec.OfShape(owner, centre, Quaternion.Identity, size,
                             new Surface(material, new Construction(Vector3.One, new WallBuild(0f, 0f, 0)),
                                         GeometryLayers.Physical | GeometryLayers.Acoustics, SurfaceFlags.None, 0f),
                             null, AcousticRegistry.IsGlass);

    private static void Take(string name, bool night, Vector3 eye, Vector3 target)
    {
        const int W = 960, H = 600;
        var graphics = new ClientGraphicsSystem(new LocalPlayerState()) { LampsOn = night };
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Bus(9));
        var world = new TriangleWorldBuilder(250f).Build(new[]
        {
            Slab(1, new Vector3(0f, -0.05f, 0f), new Vector3(80f, 0.1f, 80f), "Concrete"),
            Slab(2, new Vector3(0f, 5f, 12f), new Vector3(60f, 10f, 0.3f), "Concrete"),
        }, Array.Empty<SolidSpec>());
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            var lights = new List<CarLights.Light>();
            var bodies = graphics.BodiesOf(snap, -1, eye, 100.0, lights);
            if (night)
            {
                // A street lamp's light, 8 m up beside the road (a white LED head is a few thousand cd), and a
                // floodlight on the wall behind the bus.
                lights.Add(new CarLights.Light(1000, new Vector3(-3f, 8f, -4f), Vector3.Zero, 1200f, 0f, 0f, 40f, new Vector3(1f, 0.85f, 0.6f)));
                lights.Add(new CarLights.Light(1001, new Vector3(6f, 6f, 8f), Vector3.Zero, 9000f, 0f, 0f, 40f, new Vector3(1f, 0.85f, 0.6f)));
            }
            var picture = new WorldPicture { Runner = work => work() };
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(night ? 0f : 12f, 80));
            picture.Update(scene, world, bodies, budgetMs: double.MaxValue);
            ClientGraphicsSystem.DrawCarLights(scene, lights, new Dictionary<long, int>());
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
            scene.ExposureEv100(night ? 4f : 15f);
            scene.Glare(false);
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep(name, rgba!, W, H);
    }

    /// <summary>
    /// The bus as the game lights it at night: real street lanterns across the road (the main street's, 27 m apart, staggered) and,
    /// behind the bus, a parking deck's panels over a floor (18 lux, as a garage is lit) when <paramref name="garage"/>; the exposure is
    /// the eye's own, as <see cref="ClientGraphicsSystem.Build"/> meters it. Gives the exposure and the light on the bus's near side.
    /// </summary>
    private (float Ev, double SideLux, double FloorLux) TakeReal(string name, Vector3 eye, Vector3 target, bool garage, out byte[] picture)
    {
        const int W = 960, H = 600;
        var graphics = new ClientGraphicsSystem(new LocalPlayerState()) { LampsOn = true };
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Bus(9));
        var pole = new Vector3(0.18f, Lamps.MainStreet.MountingMetres, 0.18f);
        var fixtures = new List<LampField.Fixture>
        {
            // On the far kerb, their arms out over the road; turned to face the bus.
            new(1, Lamps.MainStreet.PrefabId, new Vector3(-9f, pole.Y / 2, -7f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), pole),
            new(2, Lamps.MainStreet.PrefabId, new Vector3(18f, pole.Y / 2, -7f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), pole),
        };
        if (garage) fixtures.Add(new(3, "lights_parking", new Vector3(0f, 1.5f, 15f), Quaternion.Identity, new Vector3(50f, 3f, 18f)));
        var field = LampField.From(fixtures);
        var world = new TriangleWorldBuilder(250f).Build(new[]
        {
            Slab(1, new Vector3(0f, -0.05f, 0f), new Vector3(120f, 0.1f, 120f), "Concrete"),
        }, Array.Empty<SolidSpec>());
        float ev = 0f;
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            var lights = new List<CarLights.Light>();
            var bodies = graphics.BodiesOf(snap, -1, eye, 100.0, lights);
            var picture = new WorldPicture { Runner = work => work() };
            var light = ClientGraphicsSystem.LightAt(0f, 80);
            ev = ClientGraphicsSystem.Build(scene, light, world, eye, field, 0f, forward: Vector3.Normalize(target - eye));
            picture.Update(scene, world, bodies, budgetMs: double.MaxValue);
            ClientGraphicsSystem.DrawCarLights(scene, lights, new Dictionary<long, int>());
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
            scene.Glare(false);
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep(name, rgba!, W, H);
        picture = rgba!;
        double side = 0.0, floor = 0.0;
        foreach (var lamp in field.All)
        {
            side += lamp.Illuminance(new Vector3(0f, 1.5f, -1.35f), -Vector3.UnitZ);
            floor += lamp.Illuminance(new Vector3(0f, 0f, 14f), Vector3.UnitY);
        }
        return (ev, side, floor);
    }

    private static CarFittings.Fit FittingsOf(string preset)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        return MeasuredBody.For(preset, fit, MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel))!.Fittings;
    }

    [Fact]
    public void A_bus_has_a_lit_saloon_and_a_car_has_none()
    {
        Assert.Null(FittingsOf("police_interceptor").Saloon);
        foreach (var preset in new[] { "transit_bus", "school_bus" })
        {
            var saloon = FittingsOf(preset).Saloon;
            Assert.NotNull(saloon);
            Assert.InRange(saloon!.Length, MeasuredBody.SaloonLength, 14f);
            var fit = FittingsOf(preset);
            var lit = new List<Part>();
            CarLights.Faces(fit, new CarLights.State(true, false, false, null), 0, lit);
            var off = new List<Part>();
            CarLights.Faces(fit, new CarLights.State(false, false, false, null), 0, off);
            float stripArea = saloon.Panels.Where(p => p.Kind == CarFittings.SaloonKind.Strip).Sum(p => p.Size.X * p.Size.Z);
            float lux = CarLights.StripLuminance(saloon.Width * saloon.Length, stripArea) * MathF.PI * stripArea
                        * CarLights.SaloonUtilisation / (saloon.Width * saloon.Length);
            Assert.InRange(lux, 129f, 131f);
            // By day the liner is still there (nothing shows through) but nothing in the saloon shines; the body's
            // own lens draws each unlit lamp, so Faces adds only the lit faces while the lamps are on.
            Assert.Equal(off.Count, lit.Count(p => p.Key >= fit.Lamps.Count + 2));
            Assert.All(off, p => Assert.True(p.Key >= fit.Lamps.Count + 2));
            Assert.Contains(lit, p => p.Luminance > 1000f);
            Assert.DoesNotContain(off, p => p.Luminance > 0f && p.Kind == PartKind.Lamp && p.Size.Z > 5f);
        }
    }

    [Fact]
    public void Leaving_out_the_saloon_draws_no_saloon_panels()
    {
        var fit = FittingsOf("transit_bus");
        var panels = fit.Saloon!.Panels.Count;
        var state = new CarLights.State(true, false, false, null);
        var all = new List<Part>();
        CarLights.Faces(fit, state, 0, all);
        var old = CarLights.LabNoSaloon;
        try
        {
            CarLights.LabNoSaloon = true;
            var less = new List<Part>();
            CarLights.Faces(fit, state, 0, less);
            Assert.Equal(all.Count - panels, less.Count);
            Assert.DoesNotContain(less, p => p.Key >= fit.Lamps.Count + 2);
        }
        finally { CarLights.LabNoSaloon = old; }
    }

    [Fact]
    public void Every_saloon_box_lies_inside_the_body()
    {
        foreach (var preset in new[] { "transit_bus", "school_bus" })
        {
            var vehicle = MachineRegistry.VehicleFor(preset);
            var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
            var saloon = FittingsOf(preset).Saloon!;
            const float inset = 0.02f;
            float zFront = fit.Length / 2f - CarLights.CabDepth * 0.9f;
            foreach (var p in saloon.Panels)
            {
                var lo = p.At - p.Size / 2f; var hi = p.At + p.Size / 2f;
                string what = $"{preset} {p.Kind} at {p.At} size {p.Size}";
                Assert.True(hi.X <= fit.Width / 2f - inset && lo.X >= -fit.Width / 2f + inset, what + " across");
                Assert.True(lo.Y >= 0f && hi.Y <= fit.Height - inset, what + " height");
                Assert.True(lo.Z >= -fit.Length / 2f + inset && hi.Z <= fit.Length / 2f - inset, what + " length");
                // Only the driver's seat stands in the cab; the lit saloon ends behind it.
                if (p.Kind != CarFittings.SaloonKind.Seat) Assert.True(hi.Z <= zFront, what + " past the bulkhead");
            }
        }
    }

    /// <summary>The mean of a patch of a still, 0 to 255 a channel.</summary>
    private static Vector3 Patch(byte[] rgba, int cx, int cy)
    {
        var sum = Vector3.Zero;
        for (int y = cy - 5; y <= cy + 5; y++)
            for (int x = cx - 5; x <= cx + 5; x++) { int i = (y * 960 + x) * 4; sum += new Vector3(rgba[i], rgba[i + 1], rgba[i + 2]); }
        return sum / 121f;
    }

    /// <summary>
    /// The night's stills are lit as the game lights them: real lanterns and the eye's own exposure. They were once taken at a
    /// fixed EV 4 under two hand-placed lamps, three stops below what the meter picks there, and the near-white paint read near
    /// black (12-14). By day the exposure is fixed at the day's.
    /// </summary>
    [GraphicsFact]
    public void The_bus_in_stills()
    {
        var (ev, side, floor) = TakeReal("bus-night-side", new Vector3(0f, 1.6f, -14f), new Vector3(2f, 1.8f, 0f), garage: true, out var picture);
        _out.WriteLine($"night: EV100 {ev:F2}, light on the bus's near side {side:F1} lux, a deck's floor behind {floor:F1} lux");
        // The paint, lit at 12 lux and exposed for it, is the brightest thing in the picture by far, not black.
        var paint = Patch(picture, 220, 315);
        _out.WriteLine($"night side paint {paint}");
        Assert.True(Vector3.Dot(paint, new Vector3(0.2126f, 0.7152f, 0.0722f)) > 150f, $"the paint is dark: {paint}");
        TakeReal("bus-night-front34", new Vector3(13f, 2.2f, -9f), new Vector3(3f, 1.6f, 0f), garage: true, out _);
        Take("bus-day-side", false, new Vector3(0f, 1.6f, -14f), new Vector3(2f, 1.8f, 0f));
        Take("bus-day-front34", false, new Vector3(13f, 2.2f, -9f), new Vector3(3f, 1.6f, 0f));
    }
}
