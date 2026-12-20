using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// A vehicle's lamps, light bar and doors (docs/GRAPHICS.md 7.4, stage 6 steps 4 to 7): the bits the server sends,
/// when the lamps are on, where the fittings go on a shell, the beam's cut-off, the bar's flash, a door's swing, and a
/// picture of a dipped beam on a wall.
/// </summary>
public class CarLightsTests
{
    [Fact]
    public void The_brake_and_reverse_bits_leave_the_horn_and_siren_as_they_were()
    {
        foreach (var tone in Enum.GetValues<SirenMode>())
            foreach (bool horn in new[] { false, true })
                foreach (bool braking in new[] { false, true })
                    foreach (bool reversing in new[] { false, true })
                    {
                        bool on = tone != SirenMode.Off;
                        byte b = (byte)(VehicleSignalBits.Encode(true, horn, on, tone) | VehicleSignalBits.Lamps(braking, reversing));
                        Assert.Equal(braking, VehicleSignalBits.Braking(b));
                        Assert.Equal(reversing, VehicleSignalBits.Reversing(b));
                        Assert.Equal(horn, VehicleSignalBits.HornHeld(b));
                        Assert.True(VehicleSignalBits.IsManual(b));
                        Assert.Equal(on ? tone : SirenMode.Off, VehicleSignalBits.Siren(b));
                    }
    }

    [Fact]
    public void Stop_lamps_light_on_braking_and_standing_and_hold_through_a_flicker()
    {
        float left = 0f;
        const float dt = 1f / 60f;
        // Cruising: off.
        Assert.False(VehicleSystem.StopLampsLit(ref left, false, 20f, 20f, dt));
        // Slowing at 3 m/s²: on.
        Assert.True(VehicleSystem.StopLampsLit(ref left, false, 20f, 20f - 3f * dt, dt));
        // Coasting at 0.5 m/s² right after: still on for the hold.
        Assert.True(VehicleSystem.StopLampsLit(ref left, false, 19f, 19f - 0.5f * dt, dt));
        for (int i = 0; i < 30; i++) VehicleSystem.StopLampsLit(ref left, false, 19f, 19f, dt);
        Assert.False(VehicleSystem.StopLampsLit(ref left, false, 19f, 19f, dt));
        // Standing at a light: on. Parked: off.
        Assert.True(VehicleSystem.StopLampsLit(ref left, false, 0f, 0f, dt));
        Assert.False(VehicleSystem.StopLampsLit(ref left, true, 0f, 0f, dt));
    }

    [Fact]
    public void Lamps_are_on_from_sunset_to_sunrise_and_in_rain()
    {
        static SkyLight At(double elevationDegrees)
        {
            double e = elevationDegrees * Math.PI / 180.0;
            return ClientGraphicsSystem.LightAt(12f, 80) with { SunTo = new Vector3((float)Math.Cos(e), (float)Math.Sin(e), 0f) };
        }
        Assert.False(ClientGraphicsSystem.LampsWanted(At(10.0), Precipitation.None));
        Assert.False(ClientGraphicsSystem.LampsWanted(At(-0.5), Precipitation.None));
        Assert.True(ClientGraphicsSystem.LampsWanted(At(-1.0), Precipitation.None));
        Assert.True(ClientGraphicsSystem.LampsWanted(At(10.0), new Precipitation(PrecipitationKind.Rain, 2f)));
    }

    [Fact]
    public void The_bar_flashes_red_and_blue_in_turn_within_J595()
    {
        Assert.InRange(CarLights.FlashesPerSecond, 1f, 2f);
        int changes = 0, red = 0, samples = 6000, last = CarLights.Flash(0.0, 7);
        for (int i = 1; i <= samples; i++)
        {
            int f = CarLights.Flash(i / 1000.0, 7);
            if (f != last) changes++;
            if (f > 0) red++;
            last = f;
        }
        // Six seconds: each colour lit 1.5 times a second, so 18 changes from one to the other, and half the time red.
        Assert.InRange(changes, 17, 19);
        Assert.InRange(red / (double)samples, 0.45, 0.55);
        // Two cars side by side do not flash together.
        Assert.NotEqual(Enumerable.Range(0, 20).Select(i => CarLights.Flash(i * 0.05, 1)),
                        Enumerable.Range(0, 20).Select(i => CarLights.Flash(i * 0.05, 2)));
    }

    [Fact]
    public void An_indicator_flashes_amber_in_front_and_its_tail_lamp_behind()
    {
        // Within SAE J590's 60 to 120 a minute, lit for the first half of each cycle from the moment it is on.
        Assert.InRange(60.0 / CarLights.IndicatorCycleSeconds, 60.0, 120.0);
        Assert.True(CarLights.IndicatorLit(0.0), "at 0");
        Assert.False(CarLights.IndicatorLit(CarLights.IndicatorCycleSeconds * 0.75));
        Assert.True(CarLights.IndicatorLit(CarLights.IndicatorCycleSeconds * 1.25), "at 1.25");
        Assert.Equal(1f, 0.2126f * CarLights.Amber.X + 0.7152f * CarLights.Amber.Y + 0.0722f * CarLights.Amber.Z, 3);

        foreach (var fit in new[] { PatrolCar().Fit, CarFittings.Of(Saloon()) })
        {
            Assert.False(fit.RearIndicators);
            var lamps = fit.Lamps.Select((l, i) => (Lamp: l, Key: i)).ToList();
            // Right indicator on, lit, braking at night.
            var parts = new List<Part>();
            CarLights.Faces(fit, new CarLights.State(true, true, false, null, 1, true), 0, parts);
            float Lum(CarFittings.LampKind kind, float side)
                => lamps.Where(l => l.Lamp.Kind == kind && l.Lamp.Side == side)
                        .Max(l => parts.Where(p => p.Key == l.Key).Select(p => p.Luminance * p.Glow.X).DefaultIfEmpty(0f).First());
            var right = lamps.First(l => l.Lamp.Kind == CarFittings.LampKind.Indicator && l.Lamp.Side > 0);
            Assert.Equal(CarLights.Amber, parts.Single(p => p.Key == right.Key).Glow);
            Assert.True(Lum(CarFittings.LampKind.Indicator, 1f) > 0f, $"right indicator {Lum(CarFittings.LampKind.Indicator, 1f)}");
            Assert.Equal(0f, Lum(CarFittings.LampKind.Indicator, -1f));
            // Behind, the right tail lamp is the indicator, and the left is the stop lamp.
            var tailRight = lamps.First(l => l.Lamp.Kind == CarFittings.LampKind.Tail && l.Lamp.Side > 0);
            var tailLeft = lamps.First(l => l.Lamp.Kind == CarFittings.LampKind.Tail && l.Lamp.Side < 0);
            float Area(CarFittings.Lamp l) => l.Width * l.Height;
            Assert.Equal(CarLights.Luminance(CarLights.TailCandela + CarLights.RearIndicatorCandela, Area(tailRight.Lamp)),
                         parts.Single(p => p.Key == tailRight.Key).Luminance, 2);
            Assert.Equal(CarLights.Luminance(CarLights.TailCandela + CarLights.StopCandela, Area(tailLeft.Lamp)),
                         parts.Single(p => p.Key == tailLeft.Key).Luminance, 2);

            // Between flashes the right tail lamp is only a position lamp, brakes or not.
            parts.Clear();
            CarLights.Faces(fit, new CarLights.State(true, true, false, null, 1, false), 0, parts);
            Assert.Equal(CarLights.Luminance(CarLights.TailCandela, Area(tailRight.Lamp)), parts.Single(p => p.Key == tailRight.Key).Luminance, 2);
            Assert.Equal(0f, Lum(CarFittings.LampKind.Indicator, 1f));
        }
    }

    [Fact]
    public void A_dipped_beam_lights_nothing_above_its_cut_off()
    {
        var fit = CarFittings.Of(Saloon());
        var lights = new List<CarLights.Light>();
        CarLights.Beams(3, fit, Vector3.Zero, Quaternion.Identity, lights);
        Assert.Equal(2, lights.Count);
        foreach (var beam in lights)
        {
            float axisDown = -MathF.Asin(beam.Axis.Y);
            // The cone's upper edge is R112's 1% below the horizontal, and full intensity is reached by 0.86° down.
            Assert.Equal(-MathF.Atan(0.01f), -axisDown + beam.OuterRadians, 4);
            Assert.Equal(-0.86f * MathF.PI / 180f, -axisDown + beam.InnerRadians, 4);
            Assert.Equal(12f * 625f, beam.Candela);
            Assert.True(beam.At.Z > 0f && beam.At.Y is > 0.5f and < 1.2f);
        }
    }

    [Fact]
    public void Fittings_sit_on_the_shell_and_doors_are_cut_from_its_cabin()
    {
        var spec = Saloon();
        var fit = CarFittings.Of(spec);
        float half = spec.Width / 2f, rear = spec.Sections[0].FromZ, front = spec.Sections[^1].ToZ;
        Assert.Equal(8, fit.Lamps.Count);
        foreach (var lamp in fit.Lamps)
        {
            Assert.InRange(MathF.Abs(lamp.At.X) + lamp.Width / 2f, 0f, half);
            Assert.InRange(half - (MathF.Abs(lamp.At.X) + lamp.Width / 2f), 0f, 0.4f + (lamp.Kind == CarFittings.LampKind.Reverse ? 0.5f : 0f));
            if (lamp.Kind is CarFittings.LampKind.Head or CarFittings.LampKind.Indicator) Assert.InRange(lamp.At.Z, front - 0.02f, front + 0.03f);
            else Assert.InRange(lamp.At.Z, rear - 0.03f, rear + 0.02f);
        }
        float top = spec.Sections.Max(s => s.Top);
        Assert.Equal(top, fit.Roof.Base.Y);
        Assert.InRange(fit.Roof.Size.X, 0.5f, spec.Width);

        // The cabin's doors, two a side when it seats two rows, each hinged at its front edge, together the cabin's
        // length.
        var cabin = spec.Sections.Single(s => s.Cabin);
        int perSide = cabin.ToZ - cabin.FromZ >= CarFittings.TwoDoorCabin ? 2 : 1;
        Assert.Equal(2 * perSide, fit.Doors.Count);
        foreach (float side in new[] { -1f, 1f })
        {
            var doors = fit.Doors.Where(d => d.Side == side).OrderByDescending(d => d.HingeZ).ToList();
            Assert.Equal(cabin.ToZ, doors[0].HingeZ, 4);
            Assert.Equal(cabin.FromZ, doors[^1].HingeZ - doors[^1].Width, 4);
            Assert.All(doors, d => Assert.Equal(side * half, d.HingeX));
        }

        // A body that knows its own doors gives them.
        var own = new[] { new CarFittings.DoorPanel(half, 0.5f, 1.2f, 0.3f, 1.0f) };
        Assert.Same(own, CarFittings.Of(spec, own).Doors);
    }

    [Fact]
    public void A_door_sound_finds_its_door_on_its_side()
    {
        var fit = CarFittings.Of(Saloon());
        foreach (var (door, i) in fit.Doors.Select((d, i) => (d, i)))
        {
            // The server's latch is half a door behind the door's middle, on its side.
            var latch = new Vector3(door.Side * 1.2f, 1f, door.MiddleZ - CarLights.LatchToMiddle);
            Assert.Equal(i, CarFittings.DoorAt(fit.Doors, latch, CarLights.LatchToMiddle));
        }
        Assert.Equal(-1, CarFittings.DoorAt(fit.Doors.Where(d => d.Side > 0).ToList(), new Vector3(-1f, 1f, 0f), 0.5f));
    }

    [Fact]
    public void A_door_swings_out_and_is_shut_when_its_slam_sounds()
    {
        const double closeAfter = 1.3;
        Assert.Equal(0f, CarLights.DoorAngle(0.0, closeAfter));
        Assert.Equal(1.1f, CarLights.DoorAngle(0.8, closeAfter), 3);
        Assert.True(CarLights.DoorAngle(0.4, closeAfter) is > 0.5f and < 1.1f);
        Assert.True(CarLights.DoorAngle(1.1, closeAfter) is > 0f and < 1.1f);
        Assert.Equal(0f, CarLights.DoorAngle(closeAfter, closeAfter));
        Assert.Equal(0f, CarLights.DoorAngle(5.0, closeAfter));

        // The rear edge goes outward on either side; the opening it leaves stays on the side.
        var fit = CarFittings.Of(Saloon());
        foreach (var door in fit.Doors)
        {
            var parts = new List<Part>();
            CarFittings.Swung(door, 1.1f, 100, CarLights.Inside, parts);
            Assert.Equal(2, parts.Count);
            var swung = parts[0];
            var rearEdge = swung.At + Vector3.Transform(new Vector3(0f, 0f, -door.Width / 2f), swung.Turn);
            Assert.True(rearEdge.X * door.Side > MathF.Abs(door.HingeX) + 0.5f, $"rear edge at {rearEdge}");
            Assert.Equal(door.HingeX + door.Side * 0.005f, parts[1].At.X, 4);
        }
        var shut = new List<Part>();
        CarFittings.Swung(fit.Doors[0], 0f, 100, CarLights.Inside, shut);
        Assert.Empty(shut);
    }

    [Fact]
    public void The_nearest_cars_keep_their_lights_until_well_passed()
    {
        var drawn = new HashSet<int>();
        CarLights.Choose(new[] { (1, 10f), (2, 20f), (3, 30f) }, 2, drawn);
        Assert.Equal(new[] { 1, 2 }, drawn.OrderBy(i => i));
        // Car 3 draws level with car 2: car 2 keeps its lights while it is among the nearest four.
        CarLights.Choose(new[] { (1, 10f), (2, 20f), (3, 19f) }, 2, drawn);
        Assert.Equal(new[] { 1, 2 }, drawn.OrderBy(i => i));
        // Four nearer cars come: car 2 is no longer among the nearest four, and gives way.
        CarLights.Choose(new[] { (1, 10f), (2, 20f), (3, 19f), (4, 5f), (5, 6f), (6, 7f) }, 2, drawn);
        Assert.Equal(new[] { 1, 4 }, drawn.OrderBy(i => i));
    }

    /// <summary>
    /// Cody's night street: a car parked beside the eye throws its light behind it and a car 20 m ahead lights the
    /// road beyond it. The one beam drawn is the car's ahead, though the other is nearer.
    /// </summary>
    [Fact]
    public void The_beams_drawn_are_those_lighting_the_road_in_view()
    {
        var eye = new Vector3(0f, 1.7f, 0f);
        var north = Vector3.UnitZ;
        var away = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        var drawn = new HashSet<int>();
        CarLights.Choose(new[]
        {
            (1, CarLights.BeamRank(eye, north, new Vector3(3f, 0f, 2f), away)),
            (2, CarLights.BeamRank(eye, north, new Vector3(0f, 0f, 20f), Quaternion.Identity)),
        }, 1, drawn);
        Assert.Equal(new[] { 2 }, drawn);
        // Turned round, the eye sees the parked car's light and not the far car's.
        CarLights.Choose(new[]
        {
            (1, CarLights.BeamRank(eye, -north, new Vector3(3f, 0f, 2f), away)),
            (2, CarLights.BeamRank(eye, -north, new Vector3(0f, 0f, 20f), Quaternion.Identity)),
        }, 1, drawn = new HashSet<int>());
        Assert.Equal(new[] { 1 }, drawn);
        // The car the eye sits in lights the road from the eye on: nothing comes before it.
        Assert.True(CarLights.BeamRank(eye, north, new Vector3(0f, 0.5f, -1f), Quaternion.Identity) < 1.5f);
    }

    /// <summary>
    /// An eye at a crossroads looking north: cars on the street ahead and on the cross street, some coming at it and some
    /// going away, all have their beams drawn before a car behind the eye, up to the cap.
    /// </summary>
    [Fact]
    public void An_eye_at_a_crossroads_sees_the_lit_roads_of_both_streets_before_any_behind_it()
    {
        var eye = new Vector3(0f, 1.7f, 0f);
        var north = Vector3.UnitZ;
        var south = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        var east = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        var west = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2f);
        var cars = new List<(int Id, Vector3 At, Quaternion Turn)>();
        // North street ahead, both ways: 12 cars, and the cross street's two lanes east and west of it: 4 more, 16 in view.
        for (int i = 0; i < 6; i++)
        {
            cars.Add((10 + i, new Vector3(-2f, 0f, 15f + 15f * i), Quaternion.Identity));
            cars.Add((20 + i, new Vector3(2f, 0f, 20f + 15f * i), south));
        }
        for (int i = 0; i < 2; i++)
        {
            cars.Add((30 + i, new Vector3(-25f - 8f * i, 0f, 20f), east));
            cars.Add((40 + i, new Vector3(25f + 8f * i, 0f, 20f), west));
        }
        // Behind the eye: one close, one far, both facing away from it and one facing it.
        cars.Add((50, new Vector3(3f, 0f, -4f), south));
        cars.Add((51, new Vector3(-3f, 0f, -30f), south));
        cars.Add((52, new Vector3(-3f, 0f, -30f), Quaternion.Identity));
        var ranked = cars.Select(c => (c.Id, CarLights.BeamRank(eye, north, c.At, c.Turn))).ToList();
        var drawn = new HashSet<int>();
        CarLights.Choose(ranked, CarLights.BeamsDrawn, drawn);
        Assert.Equal(CarLights.BeamsDrawn, drawn.Count);
        foreach (int id in cars.Where(c => c.Id < 50).Select(c => c.Id)) Assert.Contains(id, drawn);
        Assert.DoesNotContain(50, drawn);
        Assert.DoesNotContain(51, drawn);
        // The cap is met by the cars in view, so a car behind takes none of the 16 until fewer are in view.
        var fewer = cars.Where(c => c.Id is >= 10 and < 14 or >= 50).Select(c => (c.Id, CarLights.BeamRank(eye, north, c.At, c.Turn))).ToList();
        CarLights.Choose(fewer, 6, drawn = new HashSet<int>());
        Assert.All(new[] { 10, 11, 12, 13 }, id => Assert.Contains(id, drawn));
        Assert.Equal(2, drawn.Count(id => id >= 50));
        // Only the first two by rank cast shadows.
        Assert.Equal(CarLights.BeamsShadowed, CarLights.Shadowed(ranked, drawn = new HashSet<int>(cars.Select(c => c.Id))).Count);
    }

    [Fact]
    public void A_patrol_car_at_night_has_its_lamps_bar_and_a_door_heard_open()
    {
        var graphics = new ClientGraphicsSystem(new LocalPlayerState()) { LampsOn = true };
        var snap = new WorldSnapshot();
        var car = Car(9, "engine:police_interceptor");
        car.Signals = (byte)(VehicleSignalBits.Encode(true, false, true, SirenMode.Wail) | VehicleSignalBits.Brake);
        snap.DynamicEntities.Add(car);
        var lights = new List<CarLights.Light>();
        var body = Assert.Single(graphics.BodiesOf(snap, -1, new Vector3(0f, 1.5f, 10f), 100.0, lights));
        var parts = body.Parts!;
        var lamps = parts.Where(p => p.Kind == PartKind.Lamp).ToList();
        // The lit lamp faces and the bar's two halves, one of them lit; the unlit lenses are the body's own.
        Assert.Equal(6, lamps.Count);
        Assert.Single(lamps.Skip(4), p => p.Luminance > 0f);
        Assert.All(lamps.Where(p => p.Glow == CarLights.Red && p.Size.X < 0.5f), p => Assert.True(p.Luminance > 0f));
        Assert.Contains(parts, p => p.Kind == PartKind.Mounted);
        Assert.Equal(3, lights.Count);
        Assert.Equal(2, lights.Count(l => l.IsSpot));
    }

    [Fact]
    public void A_door_heard_opening_swings_its_mounted_parts_with_its_panel()
    {
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Car(9, "engine:police_interceptor"));
        var (fit, _) = PatrolCar();
        var front = fit.Doors.Where(d => d.Side > 0).OrderByDescending(d => d.HingeZ).First();
        int frontIndex = Enumerable.Range(0, fit.Doors.Count).First(i => fit.Doors[i] == front);
        Assert.Contains(fit.Mounted!, m => m.Door == frontIndex);

        var closed = Assert.Single(graphics.BodiesOf(snap, -1, new Vector3(0f, 1.5f, 10f), 100.0));
        var closedMounted = closed.Parts!.Where(p => p.Kind == PartKind.Mounted).OrderBy(p => p.Key).ToList();
        Assert.NotEmpty(closedMounted);
        Assert.All(closedMounted, p => Assert.True(Quaternion.Dot(p.Turn, Quaternion.Identity) > 0.99999f));

        var heard = new WorldAudioEvent { SourceEntityId = 9, Label = "car door" };
        var latch = new Vector3(front.HingeX + 0.3f, 1f, front.MiddleZ - CarLights.LatchToMiddle);
        heard.Sounds.Add(new TransientSound { Position = latch, SynthKey = OpenFPS.Sound.CarDoor.Key(closing: false) });
        heard.Sounds.Add(new TransientSound { Position = latch, SynthKey = OpenFPS.Sound.CarDoor.Key(closing: true), DelaySeconds = 1.3f });
        graphics.Heard(heard, 100.0);

        var open = Assert.Single(graphics.BodiesOf(snap, -1, new Vector3(0f, 1.5f, 10f), 100.8));
        var openParts = open.Parts!;
        var panel = Assert.Single(openParts, p => p.Kind == PartKind.Door);
        var openMounted = openParts.Where(p => p.Kind == PartKind.Mounted).OrderBy(p => p.Key).ToList();
        Assert.Equal(closedMounted.Count, openMounted.Count);
        var (at, turn) = CarFittings.Swing(front, CarLights.DoorAngle(0.8, 1.3));
        Assert.True(Quaternion.Dot(panel.Turn, turn) > 0.99999f);
        int swung = 0;
        for (int m = 0; m < fit.Mounted!.Count; m++)
        {
            var part = openMounted.Single(p => p.Key == closedMounted[m].Key);
            if (fit.Mounted[m].Door == frontIndex)
            {
                Assert.True(Quaternion.Dot(part.Turn, turn) > 0.99999f);
                Assert.True(Vector3.Distance(part.At, at) < 1e-4f);
                swung++;
            }
            else
            {
                Assert.True(Quaternion.Dot(part.Turn, Quaternion.Identity) > 0.99999f);
                Assert.True(part.At.Length() < 1e-5f);
            }
        }
        Assert.True(swung > 0);
    }

    // The saloon's shell as the client draws it: whatever the models give the road-going patrol car.
    private static BodyShellSpec Saloon() => OpenFPS.Models.MachineRegistry.Shell("police_interceptor").Shell.Spec;

    // The patrol car as the client draws it: its measured body's own lamps, bar and doors, and its width.
    private static (CarFittings.Fit Fit, float Width) PatrolCar()
    {
        var vehicle = OpenFPS.Models.MachineRegistry.VehicleFor("police_interceptor");
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        return (MeasuredBody.For("police_interceptor", fit, "Steel")!.Fittings, fit.Width);
    }

    private static EntitySnapshot Car(int id, string sound)
    {
        var def = new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(2f, 1.55f, 5.1f), IsSolid = false },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = sound },
        };
        return new EntitySnapshot { Id = id, Definition = def, Transform = new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity } };
    }

    /// <summary>
    /// A dipped beam at night on a wall 30 m ahead: below its cut-off the wall is lit, above it the wall is as dark
    /// as it would be with the lamps off. The beam's cone does what R112 asks of it in a real picture.
    /// </summary>
    [GraphicsFact]
    public void A_dipped_beam_lights_a_wall_below_its_cut_off_and_not_above()
    {
        const int W = 320, H = 240;
        var graphics = new ClientGraphicsSystem(new LocalPlayerState()) { LampsOn = true };
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Car(9, "engine:police_interceptor"));
        var eye = new Vector3(0f, 3f, -3f);
        var lights = new List<CarLights.Light>();
        var bodies = graphics.BodiesOf(snap, -1, eye, 100.0, lights);
        var beam = lights.First(l => l.IsSpot);
        const float wallZ = 30f;
        var world = new TriangleWorldBuilder(250f).Build(new[]
        {
            Box(1, new Vector3(0f, -0.05f, 10f), new Vector3(60f, 0.1f, 60f), "Concrete"),
            Box(2, new Vector3(0f, 4f, wallZ + 0.1f), new Vector3(30f, 8f, 0.2f), "Concrete"),
        }, Array.Empty<SolidSpec>());
        // The cut-off on the wall, straight ahead of the lamp.
        float cut = beam.At.Y - (wallZ - beam.At.Z) * 0.01f;
        var target = new Vector3(beam.At.X, cut, wallZ);
        byte[]? Draw(bool withLights)
        {
            var picture = new WorldPicture { Runner = work => work() };
            return Renderer.Picture(W, H, scene =>
            {
                ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(0f, 80));
                picture.Update(scene, world, bodies, budgetMs: double.MaxValue);
                if (withLights) ClientGraphicsSystem.DrawCarLights(scene, lights, new Dictionary<long, int>());
                ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
                scene.ExposureEv100(0f);
            }, out _);
        }
        var lit = Draw(true);
        var dark = Draw(false);
        Assert.NotNull(lit);
        Assert.NotNull(dark);
        GraphicsForTests.Keep("dipped-beam-wall", lit!, W, H);

        float At(byte[] rgba, Vector3 p) => Luma(rgba, Project(p, eye, target, W, H), W);
        var below = new Vector3(beam.At.X, cut - 0.5f, wallZ - 0.01f);
        var above = new Vector3(beam.At.X, cut + 0.5f, wallZ - 0.01f);
        float belowLit = At(lit!, below), aboveLit = At(lit!, above), aboveDark = At(dark!, above);
        Assert.True(belowLit > 2.5f * aboveLit + 10f, $"below {belowLit}, above {aboveLit}, dark {aboveDark}");
        // A share of the beam below, not a margin in screen levels: the tone curve's lifted darks (Scene.ToeGamma) took
        // the faint spill above from 4.9 to 14.2 and the beam below from 81 to 91 (12-11). PBR Neutral with its wider
        // lift (12-12, "The day's colour") reads the spill at 24 and the beam at 86, a share of 0.27 against 0.15
        // (the lift is what lets a shaded street and a parking deck read as they were approved); a floodlight would be
        // near 1, so the limit is 0.3 against 0.2 and the first check 2.5 times and 10 against 3 times and 20.
        Assert.True(aboveLit - aboveDark < 0.3f * (belowLit - aboveDark), $"above lit {aboveLit}, above dark {aboveDark}, below {belowLit}");
    }

    /// <summary>
    /// A patrol car at night seen from ahead and to its right, its siren on and its right front door heard opening:
    /// its head lamps' faces glow far brighter than its paint, and the door stands out from its side.
    /// </summary>
    [GraphicsFact]
    public void A_patrol_car_at_night_shows_glowing_lamps_and_an_open_door()
    {
        const int W = 480, H = 360;
        var graphics = new ClientGraphicsSystem(new LocalPlayerState()) { LampsOn = true };
        var snap = new WorldSnapshot();
        var car = Car(9, "engine:police_interceptor");
        car.Signals = VehicleSignalBits.Encode(true, false, true, SirenMode.Wail);
        snap.DynamicEntities.Add(car);
        var (fit, width) = PatrolCar();
        var front = fit.Doors.Where(d => d.Side > 0).OrderByDescending(d => d.HingeZ).First();
        var heard = new WorldAudioEvent { SourceEntityId = 9, Label = "car door" };
        var latch = new Vector3(front.HingeX + 0.3f, 1f, front.MiddleZ - CarLights.LatchToMiddle);
        heard.Sounds.Add(new TransientSound { Position = latch, SynthKey = OpenFPS.Sound.CarDoor.Key(closing: false) });
        heard.Sounds.Add(new TransientSound { Position = latch, SynthKey = OpenFPS.Sound.CarDoor.Key(closing: true), DelaySeconds = 1.3f });
        var eye = new Vector3(5f, 1.8f, 6f);
        var target = new Vector3(0f, 0.8f, 0f);
        var world = new TriangleWorldBuilder(250f).Build(new[] { Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(60f, 0.1f, 60f), "Concrete") },
                                                         Array.Empty<SolidSpec>());
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            // The door is fully open 0.8 s on.
            graphics.Heard(heard, 100.0);
            var lights = new List<CarLights.Light>();
            var bodies = graphics.BodiesOf(snap, -1, eye, 100.8, lights);
            Assert.Contains(bodies[0].Parts!, p => p.Kind == PartKind.Door);
            var picture = new WorldPicture { Runner = work => work() };
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(0f, 80));
            picture.Update(scene, world, bodies, budgetMs: double.MaxValue);
            ClientGraphicsSystem.DrawCarLights(scene, lights, new Dictionary<long, int>());
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
            scene.ExposureEv100(4f);
            // The eye's glare is the viewer's, not the car's: its halo lies over the bonnet beside a lamp this bright.
            scene.Glare(false);
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep("patrol-car-night", rgba!, W, H);

        // The near head lamp's face, and the bonnet's side just behind it in the same light.
        var lamp = fit.Lamps.First(l => l.Kind == CarFittings.LampKind.Head && l.Side > 0);
        var facePixel = Project(lamp.At + new Vector3(0f, 0f, CarFittings.FaceDepth / 2f), eye, target, W, H);
        float face = Luma(rgba!, facePixel, W);
        float side = Luma(rgba!, Project(new Vector3(width / 2f + 0.01f, lamp.At.Y, lamp.At.Z - 0.3f), eye, target, W, H), W);
        Assert.True(face > 240f && face > side + 100f, $"lamp {face} at {facePixel}, beside it {side}");
    }

    // A point's pixel in a picture the camera of Scene.Camera took: a vertical field of view of 60 degrees, top row first.
    // The game's frame is Filament's with z turned round (Axes), so its right hand is the other way about.
    private static (int X, int Y) Project(Vector3 p, Vector3 eye, Vector3 target, int w, int h)
    {
        var back = Vector3.Normalize(eye - target);
        var right = Vector3.Normalize(Vector3.Cross(back, Vector3.UnitY));
        var up = Vector3.Cross(right, back);
        var d = p - eye;
        float depth = Vector3.Dot(d, -back), tan = MathF.Tan(30f * MathF.PI / 180f);
        return ((int)MathF.Round((Vector3.Dot(d, right) / (depth * (w / (float)h) * tan) * 0.5f + 0.5f) * w),
                (int)MathF.Round((0.5f - Vector3.Dot(d, up) / (depth * tan) * 0.5f) * h));
    }

    private static float Luma(byte[] rgba, (int X, int Y) at, int w)
    {
        int i = (at.Y * w + at.X) * 4;
        return 0.2126f * rgba[i] + 0.7152f * rgba[i + 1] + 0.0722f * rgba[i + 2];
    }

    private static SolidSpec Box(int owner, Vector3 centre, Vector3 size, string material)
        => SolidSpec.OfShape(owner, centre, Quaternion.Identity, size,
                             new Surface(material, new Construction(Vector3.One, new WallBuild(0f, 0f, 0)),
                                         GeometryLayers.Physical | GeometryLayers.Acoustics, SurfaceFlags.None, 0f),
                             null, AcousticRegistry.IsGlass);
}
