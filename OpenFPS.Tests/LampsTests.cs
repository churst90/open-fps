using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Server.Core;
using Arch.Core;
using OpenFPS.Common.Networking;
using OpenFPS.Server.Repositories;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The lamps of stage 3 step 6 (docs/GRAPHICS.md 7.1): fittings whose lumens and cones give the levels IS 1944 and
/// EN 12464-1 set, placed by the city's generator, switched by photocells, and found by the client from the prefab ids
/// it already has.
/// </summary>
public class LampsTests
{
    private readonly ITestOutputHelper _out;
    public LampsTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void AFittingsLumensAllLeaveInsideItsCone()
    {
        foreach (var f in new[] { Lamps.MainStreet.Fitting, Lamps.SideStreet.Fitting, Lamps.Panel, Lamps.Tunnel.Fitting })
        {
            // The intensity integrated over the sphere, ring by ring.
            double flux = 0.0;
            const int Rings = 20000;
            for (int i = 0; i < Rings; i++)
            {
                double theta = (i + 0.5) * Math.PI / Rings;
                flux += f.Candela * f.Profile(Math.Cos(theta)) * 2.0 * Math.PI * Math.Sin(theta) * Math.PI / Rings;
            }
            Assert.InRange(flux / f.Lumens, 0.995, 1.005);
            Assert.Equal(0.0, f.Profile(Math.Cos((f.OuterDegrees + 0.5) * Math.PI / 180.0)));
        }
    }

    /// <summary>The carriageway's illuminance over one repeat of a long straight road's lights, on a half-metre grid.</summary>
    private static (double Average, double Uniformity) Carriageway(Luminaire fitting, float width, float height,
                                                                   float headOff, float spacing, bool staggered)
    {
        // Lamps far enough each way that the repeat in the middle sees all its light.
        var lamps = new List<Lamp>();
        for (int k = -12; k <= 12; k++)
        {
            float side = staggered && (k & 1) != 0 ? 1f : -1f;
            lamps.Add(new Lamp(k, new Vector3(side * headOff, height, k * spacing), -Vector3.UnitY, fitting, true));
        }
        float repeat = staggered ? 2 * spacing : spacing;
        int nx = (int)(width / 0.5f), nz = (int)(repeat / 0.5f);
        double sum = 0.0, min = double.MaxValue;
        for (int i = 0; i < nx; i++)
        for (int k = 0; k < nz; k++)
        {
            var p = new Vector3(-width / 2 + (i + 0.5f) * width / nx, 0f, (k + 0.5f) * repeat / nz);
            double e = 0.0;
            foreach (var l in lamps) e += l.Illuminance(p, Vector3.UnitY);
            sum += e;
            min = Math.Min(min, e);
        }
        double average = sum / (nx * nz);
        return (average, min / average);
    }

    [Fact]
    public void AMainStreetMeetsIs1944GroupA2AtTheWidestSpacing()
    {
        // 15 lux in service, designed at 1.33 times: 19.95 initial, minimum to average 0.4. The generator's figures:
        // 12 m of carriageway, the column 0.5 m behind the kerb and its fitting 1 m out over the road.
        var main = Lamps.MainStreet;
        float headOff = 6f + 0.5f - main.OverhangMetres;
        var (avg, uo) = Carriageway(main.Fitting, 12f, main.MountingMetres, headOff, 3 * main.MountingMetres, true);
        _out.WriteLine($"main street: {avg:F2} lux, {uo:F2}");
        Assert.True(avg >= 15.0 * 1.33, $"{avg:F2} lux");
        Assert.True(uo >= 0.4, $"{uo:F2}");

        // And 500 lm fewer would not: the lumens are the least that do.
        var less = main.Fitting.WithLumens(main.Fitting.Lumens - 500);
        Assert.True(Carriageway(less, 12f, main.MountingMetres, headOff, 3 * main.MountingMetres, true).Average < 15.0 * 1.33);
    }

    [Fact]
    public void AResidentialStreetMeetsIs1944GroupB2AtTheWidestSpacing()
    {
        // 4 lux in service, 5.32 initial, 0.3: 7 m of carriageway, the column 0.3 m behind the kerb, 0.3 m out.
        var side = Lamps.SideStreet;
        float headOff = 3.5f + 0.3f - side.OverhangMetres;
        var (avg, uo) = Carriageway(side.Fitting, 7f, side.MountingMetres, headOff, 3 * side.MountingMetres, false);
        _out.WriteLine($"residential street: {avg:F2} lux, {uo:F2}");
        Assert.True(avg >= 4.0 * 1.33, $"{avg:F2} lux");
        Assert.True(uo >= 0.3, $"{uo:F2}");
        var less = side.Fitting.WithLumens(side.Fitting.Lumens - 500);
        Assert.True(Carriageway(less, 7f, side.MountingMetres, headOff, 3 * side.MountingMetres, false).Average < 4.0 * 1.33);
    }

    [Fact]
    public void TheTunnelsFittingsMeetTheDraftEnClass2InteriorLevelAtTheirSpacing()
    {
        // Class 2 at 50 km/h: 1.5 cd/m2, overall 0.4, longitudinal 0.6, on a road of reflectance 0.2, designed at 1.33.
        var t = Lamps.Tunnel;
        Assert.Equal(1.5 * Math.PI / 0.2 * 1.33, t.Lux, 6);
        var (avg, uo, ul) = TunnelRoad(t.Fitting, 5.3f, 10f);
        _out.WriteLine($"tunnel: {avg:F1} lux ({avg * 0.2 / Math.PI / 1.33:F2} cd/m2 in service), overall {uo:F2}, longitudinal {ul:F2}");
        Assert.True(avg >= t.Lux, $"{avg:F1} lux");
        Assert.True(uo >= t.Uniformity, $"{uo:F2}");
        Assert.True(ul >= t.LongitudinalUniformity, $"{ul:F2}");
        // 500 lm fewer would not: the lumens are the least in steps of 500.
        Assert.True(TunnelRoad(t.Fitting.WithLumens(t.Fitting.Lumens - 500), 5.3f, 10f).Average < t.Lux);
        // Their flicker, a vehicle at 50 km/h over 10 m, is outside the standard's 2.5 to 15 Hz band.
        double hz = 50.0 / 3.6 / 10.0;
        Assert.True(hz < 2.5, $"{hz:F2} Hz");
    }

    // The tunnel's carriageway under one repeat of its two rows (over the lane lines, 6 m apart, 12 m between the walls).
    private static (double Average, double Uniformity, double Longitudinal) TunnelRoad(Luminaire fitting, float height, float spacing)
    {
        var lamps = new List<Lamp>();
        for (int k = -12; k <= 12; k++)
            foreach (float x in new[] { -3f, 3f })
                lamps.Add(new Lamp(k, new Vector3(x, height, k * spacing), -Vector3.UnitY, fitting, false));
        int nx = 24, nz = (int)(spacing / 0.5f);
        double sum = 0.0, min = double.MaxValue, ul = 1.0;
        var lane = new double[4][];
        for (int i = 0; i < 4; i++) lane[i] = new double[nz];
        for (int i = 0; i < nx; i++)
        for (int k = 0; k < nz; k++)
        {
            float x = -6f + (i + 0.5f) * 0.5f;
            var p = new Vector3(x, 0f, (k + 0.5f) * spacing / nz);
            double e = 0.0;
            foreach (var l in lamps) e += l.Illuminance(p, Vector3.UnitY);
            sum += e;
            min = Math.Min(min, e);
            // The lane centres are -4.5, -1.5, 1.5 and 4.5; the cell whose middle is nearest them.
            for (int j = 0; j < 4; j++) if (Math.Abs(x - (-4.5f + 3f * j)) < 0.26f) lane[j][k] = e;
        }
        foreach (var l in lane) ul = Math.Min(ul, l.Min() / l.Max());
        double average = sum / (nx * nz);
        return (average, min / average, ul);
    }

    [Fact]
    public void TheCitysTunnelHasTwentyFittingsUnderItsRoofTwoRowsTenMetresApart()
    {
        var field = CityLamps(out var defs);
        var fittings = defs.Where(d => Lamps.TunnelLightOf(d.Identity.PrefabId) != null).ToList();
        Assert.Equal(20, fittings.Count);
        foreach (var d in fittings)
        {
            Assert.False(d.Collider.IsSolid);
            var lamp = field.All.Single(l => l.Id == d.EntityId);
            Assert.False(lamp.Photocell);
            Assert.Equal(5.3f, lamp.At.Y, 2);
            Assert.InRange(lamp.At.Z, -300f, -200f);
            Assert.True(MathF.Abs(MathF.Abs(lamp.At.X) - 3f) < 0.01f);
        }
        var zs = fittings.Select(d => d.Transform.Position.Z).Distinct().OrderBy(z => z).ToList();
        Assert.Equal(10, zs.Count);
        for (int i = 1; i < zs.Count; i++) Assert.Equal(10f, zs[i] - zs[i - 1], 2);
        // Lit at noon as at midnight.
        Assert.All(fittings, d => Assert.False(LampFittings.Of(d.EntityId, d.Identity.PrefabId, d.Transform.Position,
                                                               d.Transform.Rotation, d.Collider.Size)!.Switched));
    }

    [Fact]
    public void FromInsideTheTunnelItsNearFittingsAreAllDrawn()
    {
        var defs = CityDefinitions.Value;
        var snapshot = new WorldSnapshot();
        var statics = new List<SolidSpec>();
        foreach (var d in defs)
        {
            snapshot.Entities[d.EntityId] = new EntitySnapshot { Id = d.EntityId, Definition = d, Transform = d.Transform };
            var role = EntityGeometry.RoleOf(d);
            if (role is GeometryRole.Static or GeometryRole.SightOnly) statics.Add(EntityGeometry.SpecOf(d, d.Transform, role));
        }
        var world = new TriangleWorldBuilder(250f).Build(statics, Array.Empty<SolidSpec>());
        var field = ClientGraphicsSystem.LampsOf(snapshot);
        var ids = defs.Where(d => Lamps.TunnelLightOf(d.Identity.PrefabId) != null).Select(d => d.EntityId).ToHashSet();
        // The generator's z is the world's: standing in the south half, at the middle of the road.
        var eye = new Vector3(0f, 1.7f, -270f);
        var lit = field.Choose(eye, 0.0001, false, world);
        _out.WriteLine($"{lit.Lamps.Count} drawn, {lit.Lamps.Count(l => ids.Contains(l.Id))} of them the tunnel's");
        Assert.Equal(LampField.Drawn, lit.Lamps.Count);
        // Every fitting within 35 m along is drawn; the last slots may go to a street lantern whose pool shows through a
        // portal (12-24: Main Street's at z -178.5, 90 m off, puts 0.55 lux on the eye to the farthest fittings' 0.47).
        var near = defs.Where(d => ids.Contains(d.EntityId) && MathF.Abs(d.Transform.Position.Z - eye.Z) <= 35f).Select(d => d.EntityId).ToList();
        Assert.Equal(14, near.Count);
        Assert.All(near, id => Assert.Contains(lit.Lamps, l => l.Id == id));
        Assert.True(lit.EyeLux > 5.0, $"{lit.EyeLux:F1} lux on the eye");
    }

    [Fact]
    public void APhotocellComesOnAtDuskAndHoldsUntilItIsLightEnough()
    {
        for (int id = 0; id < 2000; id++)
        {
            double on = Photocell.OnLuxOf(id);
            Assert.InRange(on, Photocell.OnLux - Photocell.ToleranceLux, Photocell.OnLux + Photocell.ToleranceLux);
            Assert.True(Photocell.IsOn(id, on * 0.99, morning: false));
            Assert.False(Photocell.IsOn(id, on * Photocell.OffToOn * 1.01, morning: true));
            // Between the two, the evening's fall has not reached it yet, and the morning's rise has not left it.
            Assert.False(Photocell.IsOn(id, on * 1.2, morning: false));
            Assert.True(Photocell.IsOn(id, on * 1.2, morning: true));
        }
        // The street's cells do not all agree to the lux.
        Assert.True(Enumerable.Range(0, 200).Select(Photocell.OnLuxOf).Distinct().Count() > 150);
    }

    [Fact]
    public void StreetLightsAreOffAtNoonAndOnAtMidnight()
    {
        var noon = ClientGraphicsSystem.LightAt(12f, 80);
        var midnight = ClientGraphicsSystem.LightAt(0f, 80);
        Assert.False(Photocell.IsOn(1, ClientGraphicsSystem.AmbientLux(noon), morning: false));
        Assert.True(Photocell.IsOn(1, ClientGraphicsSystem.AmbientLux(midnight), morning: true));

        // In the evening they come on in civil twilight, the sun between the horizon and 6 degrees below it, where a
        // level surface's light passes 16 lux.
        double? onAt = null;
        for (float hour = 16f; hour < 21f; hour += 1f / 60f)
            if (Photocell.IsOn(1, ClientGraphicsSystem.AmbientLux(ClientGraphicsSystem.LightAt(hour, 80)), false))
            {
                onAt = hour;
                break;
            }
        Assert.NotNull(onAt);
        var at = ClientGraphicsSystem.LightAt((float)onAt!.Value, 80);
        double elevation = Math.Asin(at.SunTo.Y) * 180.0 / Math.PI;
        _out.WriteLine($"on at {onAt:F2} h, the sun {elevation:F1} degrees");
        Assert.InRange(elevation, -6.0, 0.0);
    }

    [Fact]
    public void ColourTemperatureIsWhiteAtD65AndWarmerBelow()
    {
        var d65 = ColourTemperature.Linear(6504);
        Assert.InRange(d65.X, 0.95f, 1.07f);
        Assert.InRange(d65.Z, 0.93f, 1.07f);
        var street = ColourTemperature.Linear(Lamps.StreetKelvin);
        Assert.True(street.X > street.Z);
        var warm = ColourTemperature.Linear(2700);
        Assert.True(warm.X / warm.Z > street.X / street.Z);
    }

    [Fact]
    public void TheLampsInSightAreDrawnBeforeTheOnesBehindAWall()
    {
        // Two corridors' panels a wall apart: the nearer, brighter one is behind the wall, so the farther one in sight
        // is drawn first and is the only one on the eye; the hidden one still comes after it.
        var behind = new LampField.Fixture(1, "lights_corridor", new Vector3(-1.2f, 1.5f, 0f), Quaternion.Identity, new Vector3(2f, 3f, 2f));
        var seen = new LampField.Fixture(2, "lights_corridor", new Vector3(3.5f, 1.5f, 0f), Quaternion.Identity, new Vector3(2f, 3f, 2f));
        var field = LampField.From(new[] { behind, seen });
        Assert.Equal(2, field.All.Count);
        var eye = new Vector3(0.6f, 1.6f, 0f);
        var wall = new SolidSpec(9, new Vector3(0f, 1.5f, 0f), Quaternion.Identity, new Vector3(0.1f, 3f, 4f),
                                 EntityGeometry.SurfaceOf("Concrete", new Vector3(0.1f, 3f, 4f), 0, 0, false, 0, 0,
                                                          emitter: false, moves: false, doorLeaf: false));
        var world = new TriangleWorldBuilder(250f).Build(new[] { wall }, Array.Empty<SolidSpec>());
        Assert.True(field.All[0].IlluminanceFacing(eye) > field.All[1].IlluminanceFacing(eye));

        var lit = field.Choose(eye, 50_000, false, world);
        Assert.Equal(new[] { 2, 1 }, lit.Lamps.Select(l => l.Id));
        // No floor under the eye here, so its light is taken at the eye, on a level face as the daylight's is.
        Assert.Equal(field.All[1].Illuminance(eye, Vector3.UnitY), lit.EyeLux, 6);
        // With no world both are in sight, the brighter first.
        Assert.Equal(new[] { 1, 2 }, field.Choose(eye, 50_000, false, null).Lamps.Select(l => l.Id));
    }

    [Fact]
    public void A_downlight_whose_cone_misses_the_eye_is_drawn_when_its_pool_is_in_sight()
    {
        // A corridor's panels over a floor, the eye 15 m off: the cone barely reaches the eye, under the cut the light on
        // the eye was ranked by, but the floor it lights is in plain view (12-09: the corridor seen from city hall's lobby
        // drew black).
        var panel = new LampField.Fixture(1, "lights_corridor", new Vector3(0f, 1.5f, 0f), Quaternion.Identity, new Vector3(2f, 3f, 2f));
        var field = LampField.From(new[] { panel });
        var eye = new Vector3(15f, 1.6f, 0f);
        Assert.All(field.All, l => Assert.True(l.IlluminanceFacing(eye) < Lamp.FadeLux));

        var lit = field.Choose(eye, 50_000, false, Slab("Concrete"));
        Assert.Equal(field.All.Count, lit.Lamps.Count);
        Assert.All(lit.Lamps, l => Assert.Equal(0f, l.Pool.Y, 2));
        Assert.Equal(0.0, lit.EyeLux);
    }

    [Fact]
    public void An_eye_in_the_dark_between_two_lit_pools_meters_near_the_pools_not_the_moon()
    {
        // 12-13 at night in the city: no lamp lit the floor under the eye, so the meter aimed at the moon's -6.8 with lamp-lit
        // pavement in full view and every pool came out ten stops over. The eye adapts to the pools it sees as well.
        var a = new LampField.Fixture(1, "lights_corridor", new Vector3(-15f, 1.5f, 0f), Quaternion.Identity, new Vector3(2f, 3f, 2f));
        var b = new LampField.Fixture(2, "lights_corridor", new Vector3(15f, 1.5f, 0f), Quaternion.Identity, new Vector3(2f, 3f, 2f));
        var field = LampField.From(new[] { a, b });
        var night = ClientGraphicsSystem.LightAt(0f, 1);
        var world = Slab("Concrete");
        double sky = 0.0001;
        var level = new Photometer.Sight(1f, false, true, 1f, 1f, 0.1f);

        var gap = field.Choose(new Vector3(0f, 1.6f, 0f), 0.1, false, world);
        Assert.Equal(0.0, gap.EyeLux);
        Assert.True(gap.PoolLux > 0.0);
        double moon = Photometer.TargetEv100(ExposureMode.Eye, night, sky, gap.EyeLux, level);
        double seen = Photometer.TargetEv100(ExposureMode.Eye, night, sky, gap.EyeLux, level with { PoolLux = gap.PoolLux });
        // Standing under a panel, in its pool (a panel overhead lights the eye far more than a pool seen from 15 m, so a few stops apart).
        var under = field.Choose(new Vector3(-15f, 1.6f, 0f), 0.1, false, world);
        Assert.True(under.EyeLux > 0.0);
        double inPool = Photometer.TargetEv100(ExposureMode.Eye, night, sky, under.EyeLux, level with { PoolLux = under.PoolLux });
        // Two matt pools of the slab's own reflectance (its material's card) under the panel's lumens, each 15 m off and seen from 1.6 m up (cosine 1.6 over d).
        double d = Math.Sqrt(15.0 * 15.0 + 1.6 * 1.6);
        var card = OpenFPS.Materials.LightCards.Of("Concrete");
        double rho = System.Numerics.Vector3.Dot(card.Color * (1f - card.Metallic), new Vector3(0.2126f, 0.7152f, 0.0722f));
        double each = rho * field.All[0].Fitting.Lumens * (1.6 / d) / (Math.PI * d * d);
        Assert.InRange(gap.PoolLux, 0.9 * 2 * each, 1.1 * 2 * each);
        // Seen at a grazing angle they are dim beside a pool underfoot, but they lift the meter well above the moon's figure.
        double moonLux = Photometer.Lux(night, sky, gap.EyeLux, level);
        double seenLux = Photometer.Lux(night, sky, gap.EyeLux, level with { PoolLux = gap.PoolLux });
        Assert.True(Photometer.Ev100(seenLux) - Photometer.Ev100(moonLux) > 2.0,
                    $"the pools in view lifted the meter {Photometer.Ev100(seenLux) - Photometer.Ev100(moonLux):F2} stops above the moon's");
        // The key dims the dark by less once the eye is out of it, so the applied lift is smaller than the meter's, 1.6 stops here.
        Assert.True(seen - moon > 1.0, $"in the gap {seen:F2} against the moon alone {moon:F2}");
        Assert.True(seen < inPool, $"in the gap {seen:F2}, in a pool {inPool:F2}, the moon alone {moon:F2}");
        // No pools in sight, nothing changes: the moonlit dark is the number it was.
        Assert.Equal(moon, Photometer.TargetEv100(ExposureMode.Eye, night, sky, 0.0, level with { PoolLux = 0.0 }), 9);
    }

    [Fact]
    public void A_lamp_far_below_the_daylight_on_the_eye_is_drawn_without_a_shadow_map()
    {
        // A corridor's panel under open sky at noon puts a few hundred lux where the sun puts a hundred thousand: its
        // shadow would change no pixel and costs a pass. In the dark, or under a roof, it keeps the shadow.
        var panel = new LampField.Fixture(1, "lights_corridor", new Vector3(0f, 1.5f, 0f), Quaternion.Identity, new Vector3(2f, 3f, 2f));
        var field = LampField.From(new[] { panel });
        var eye = new Vector3(1f, 1.6f, 0f);
        var noon = field.Choose(eye, 100_000, false, Slab("Concrete"));
        Assert.Single(noon.Lamps);
        Assert.Contains(1, noon.Faint);
        Assert.Empty(field.Choose(eye, 20, false, Slab("Concrete")).Faint);
    }

    // A slab of material under the origin, its top at the ground, owned by entity 50.
    private static TriangleWorld Slab(string material)
    {
        var size = new Vector3(400f, 0.2f, 400f);
        var slab = new SolidSpec(50, new Vector3(0f, -0.1f, 0f), Quaternion.Identity, size,
                                 EntityGeometry.SurfaceOf(material, size, 0, 0, false, 0, 0, emitter: false, moves: false, doorLeaf: false));
        return new TriangleWorldBuilder(250f).Build(new[] { slab }, Array.Empty<SolidSpec>());
    }

    [Fact]
    public void A_street_lights_cone_lands_on_the_road_and_is_drawn_no_farther_than_its_window_needs()
    {
        // A main-street fitting 9 m up over open ground: its cone lands within a few tens of metres, and the reach is
        // that landing over the falloff window's WindowLoss share, short of the inverse-square cut.
        var lamp = new Lamp(1, new Vector3(0f, 9f, 0f), -Vector3.UnitY, Lamps.MainStreet.Fitting, true);
        double cut = lamp.Fitting.FalloffMetres;
        double reach = LampField.Reach(lamp, Slab("Concrete"));
        double window = Math.Pow(1.0 - Math.Sqrt(1.0 - LampField.WindowLoss), 0.25);
        Assert.InRange(reach, 9.0 / window, 9.0 / Math.Cos(Lamps.StreetOuterDegrees * Math.PI / 180.0) / window);
        Assert.True(reach < cut, $"reach {reach:F1} m, cut {cut:F1} m");

        // Glass lets it through, and with no world the fitting keeps its whole reach.
        Assert.Equal(cut, LampField.Reach(lamp, Slab("Glass")));
        Assert.Equal(0.0, LampField.Reach(lamp, null));
        Assert.Equal(cut, lamp.FalloffMetres);
        Assert.Equal(reach, (lamp with { LandingMetres = reach }).FalloffMetres);
        Assert.Equal(cut, (lamp with { LandingMetres = 2.0 * cut }).FalloffMetres);
    }

    // The shipped city through the server's own loader, as the client is sent it.
    private static readonly Lazy<List<EntityDefinition>> CityDefinitions = new(() =>
    {
        var prefabs = new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs"));
        var maps = new MapRepository(Path.Combine(AppContext.BaseDirectory, "maps"));
        var manager = new MapManager(maps, prefabs);
        manager.Initialize();
        Assert.True(manager.TryGetMap("city", out World world, out _, out _, out _));
        return EntityDefinitionFactory.StaticDefinitions(world);
    });

    private static LampField CityLamps(out List<EntityDefinition> defs)
    {
        defs = CityDefinitions.Value;
        var snapshot = new WorldSnapshot();
        foreach (var d in defs) snapshot.Entities[d.EntityId] = new EntitySnapshot { Id = d.EntityId, Definition = d, Transform = d.Transform };
        return ClientGraphicsSystem.LampsOf(snapshot);
    }

    private static SolidSpec RoomBox(int owner, Vector3 centre, Vector3 size, string material)
        => new(owner, centre, Quaternion.Identity, size,
               EntityGeometry.SurfaceOf(material, size, 0, 0, false, 0, 0, emitter: false, moves: false, doorLeaf: false));

    private static TriangleWorld RoomWorld(string front, bool leafAside = false)
    {
        var specs = new List<SolidSpec>
        {
            RoomBox(90, new Vector3(0f, -0.1f, 0f), new Vector3(20f, 0.2f, 20f), "Concrete"),
            RoomBox(91, new Vector3(0f, 3.1f, 0f), new Vector3(2f, 0.2f, 2f), "Concrete"),
            RoomBox(92, new Vector3(-0.8f, 1.5f, 1.05f), new Vector3(0.4f, 3f, 0.1f), "Concrete"),
            RoomBox(93, new Vector3(0.8f, 1.5f, 1.05f), new Vector3(0.4f, 3f, 0.1f), "Concrete"),
            RoomBox(94, new Vector3(0f, 2.6f, 1.05f), new Vector3(1.2f, 0.8f, 0.1f), "Concrete"),
            RoomBox(95, new Vector3(0f, 1.5f, -1.05f), new Vector3(2f, 3f, 0.1f), "Concrete"),
            RoomBox(96, new Vector3(-1.05f, 1.5f, 0f), new Vector3(0.1f, 3f, 2f), "Concrete"),
            RoomBox(97, new Vector3(1.05f, 1.5f, 0f), new Vector3(0.1f, 3f, 1.9f), "Concrete"),
        };
        if (leafAside) specs.Add(RoomBox(98, new Vector3(-0.57f, 1.1f, 0.45f), new Vector3(0.06f, 2.2f, 1.2f), "Metal"));
        else specs.Add(RoomBox(98, new Vector3(0f, 1.1f, 1.05f), new Vector3(1.2f, 2.2f, 0.06f), front));
        return new TriangleWorldBuilder(250f).Build(specs, Array.Empty<SolidSpec>());
    }

    private static LampField OneRoomField()
    {
        var size = new Vector3(2f, 3f, 2f);
        var at = new Vector3(0f, 1.5f, 0f);
        var room = new LampReach.Room(at, Quaternion.Identity, size);
        room.Add(new LampReach.Opening(new Vector3(0f, 1.1f, 1.05f), Vector3.UnitX, Vector3.UnitY, 0.6f, 1.1f));
        var reach = LampReach.From(new[] { (1, room) });
        return LampField.From(new[] { new LampField.Fixture(1, "lights_corridor", at, Quaternion.Identity, size) }, reach);
    }

    [Fact]
    public void ABuildingLampDrawsInsideItsRoomOrWhereAnOpeningCanBeSeen()
    {
        var field = OneRoomField();
        var inside = field.Choose(new Vector3(0f, 1.6f, 0f), 0, false, RoomWorld("Glass"));
        Assert.Contains(inside.Lamps, l => l.Id == 1);

        var window = field.Choose(new Vector3(0f, 1.6f, 4f), 0, false, RoomWorld("Glass"));
        Assert.Contains(window.Lamps, l => l.Id == 1);

        var blank = field.Choose(new Vector3(0f, 1.6f, 4f), 0, false, RoomWorld("Concrete"));
        Assert.DoesNotContain(blank.Lamps, l => l.Id == 1);

        var shut = field.Choose(new Vector3(0f, 1.6f, 4f), 0, false, RoomWorld("Metal"));
        Assert.DoesNotContain(shut.Lamps, l => l.Id == 1);
        var open = field.Choose(new Vector3(0f, 1.6f, 4f), 0, false, RoomWorld("Metal", leafAside: true));
        Assert.Contains(open.Lamps, l => l.Id == 1);

        // Even beside bright daylight a building lamp seen through its opening keeps a shadow map, so it never lights through the wall.
        var noon = field.Choose(new Vector3(0f, 1.6f, 4f), 100_000, false, RoomWorld("Glass"));
        Assert.Contains(1, noon.Faint);
        Assert.Contains(1, ClientGraphicsSystem.ShadowedLamps(noon.Lamps, noon.Faint, 0));
    }

    [Fact]
    public void LampsOfFindsAGlassOpeningInTheSnapshot()
    {
        var snapshot = new WorldSnapshot();
        var room = new EntityDefinition
        {
            EntityId = 1, Identity = { PrefabId = "lights_corridor", Name = "room lights" },
            Collider = { Size = new Vector3(2f, 3f, 2f) }, Transform = { Position = new Vector3(0f, 1.5f, 0f), Rotation = Quaternion.Identity },
        };
        var glass = new EntityDefinition
        {
            EntityId = 2, Identity = { PrefabId = "glass_wall", Name = "window" },
            Collider = { Size = new Vector3(0.1f, 2f, 3f) }, Transform = { Position = new Vector3(1.05f, 1.5f, 0f), Rotation = Quaternion.Identity },
            Material = { Material = "Glass" },
        };
        foreach (var def in new[] { room, glass })
            snapshot.Entities[def.EntityId] = new EntitySnapshot { Id = def.EntityId, Definition = def, Transform = def.Transform };
        var field = ClientGraphicsSystem.LampsOf(snapshot);
        var specs = new List<SolidSpec>
        {
            RoomBox(90, new Vector3(0f, -0.1f, 0f), new Vector3(20f, 0.2f, 20f), "Concrete"),
            RoomBox(91, new Vector3(1.05f, 1.5f, 0f), new Vector3(0.1f, 2f, 3f), "Glass"),
        };
        var window = new TriangleWorldBuilder(250f).Build(specs, Array.Empty<SolidSpec>());
        Assert.Contains(field.Choose(new Vector3(4f, 1.6f, 0f), 0, false, window).Lamps, l => l.Id == 1);
        specs[1] = RoomBox(91, new Vector3(1.05f, 1.5f, 0f), new Vector3(0.1f, 2f, 3f), "Concrete");
        var blank = new TriangleWorldBuilder(250f).Build(specs, Array.Empty<SolidSpec>());
        Assert.DoesNotContain(field.Choose(new Vector3(4f, 1.6f, 0f), 0, false, blank).Lamps, l => l.Id == 1);
    }

    [Fact]
    public void LabCullsHiddenRoomLampsAndKeepsTheSameStreetSet()
    {
        var defs = CityDefinitions.Value;
        var snapshot = new WorldSnapshot();
        var statics = new List<SolidSpec>();
        foreach (var d in defs)
        {
            snapshot.Entities[d.EntityId] = new EntitySnapshot { Id = d.EntityId, Definition = d, Transform = d.Transform };
            var role = EntityGeometry.RoleOf(d);
            if (role is GeometryRole.Static or GeometryRole.SightOnly) statics.Add(EntityGeometry.SpecOf(d, d.Transform, role));
        }
        var world = new TriangleWorldBuilder(250f).Build(statics, Array.Empty<SolidSpec>());
        var oldField = LampField.From(defs.Where(d => Lamps.IsLamp(d.Identity.PrefabId))
            .Select(d => new LampField.Fixture(d.EntityId, d.Identity.PrefabId, d.Transform.Position, d.Transform.Rotation, d.Collider.Size)));
        var field = ClientGraphicsSystem.LampsOf(snapshot);
        var light = ClientGraphicsSystem.LightAt(23f, 172);
        double ambient = ClientGraphicsSystem.AmbientLux(light);
        var accept = new AcceptAll();
        float floor = world.FloorAt(2f, 132f, 100f, GeometryLayers.Physical, ref accept, out _);
        var eye = new Vector3(2f, floor + 1.7f, 132f);
        var oldLit = oldField.Choose(eye, ambient, false, world);
        var lit = field.Choose(eye, ambient, false, world);
        var byId = defs.ToDictionary(d => d.EntityId);
        string Key(Lamp l) => $"{l.Id}@{l.At.X:F2},{l.At.Y:F2},{l.At.Z:F2}";
        var oldStreet = oldLit.Lamps.Where(l => Lamps.StreetLightOf(byId[l.Id].Identity.PrefabId) != null).Select(Key).ToHashSet();
        var newStreet = lit.Lamps.Where(l => Lamps.StreetLightOf(byId[l.Id].Identity.PrefabId) != null).Select(Key).ToHashSet();
        Assert.Equal(8, oldStreet.Count);
        Assert.Equal(oldStreet, newStreet);
        var oldBuilding = oldLit.Lamps.Where(l => Lamps.InstallationOf(byId[l.Id].Identity.PrefabId) is { } i && i.PrefabId != "lights_parking").ToList();
        var newBuilding = lit.Lamps.Where(l => Lamps.InstallationOf(byId[l.Id].Identity.PrefabId) is { } i && i.PrefabId != "lights_parking").ToList();
        Assert.Equal(8, oldBuilding.Count);
        Assert.Equal(new[] { 9797, 9810 }, newBuilding.Select(l => l.Id).Distinct().OrderBy(x => x));
        Assert.Equal(10, lit.Lamps.Count);
    }

    [Fact]
    public void EveryRoomTheCityLightsMeetsItsLevel()
    {
        CityLamps(out var defs);
        int rooms = 0;
        foreach (var d in defs)
        {
            if (Lamps.InstallationOf(d.Identity.PrefabId) is not { } kind) continue;
            rooms++;
            var size = d.Collider.Size;
            var layout = Lamps.Layout(kind, size);
            Assert.NotEmpty(layout);
            var (avg, uo) = Lamps.Measure(kind, size, layout);
            _out.WriteLine($"{d.Identity.Name}: {kind.Kind}, {size.X:F1} x {size.Z:F1} m, {layout.Count} panels, "
                         + $"{avg:F0} lux, {uo:F2}");
            Assert.True(avg >= kind.Lux, $"{d.Identity.Name}: {avg:F0} lux under {kind.Lux}");
            Assert.True(uo >= kind.Uniformity, $"{d.Identity.Name}: {uo:F2} under {kind.Uniformity}");
            // Panels inside the room, under its ceiling.
            foreach (var p in layout)
            {
                Assert.InRange(p.X, -size.X / 2, size.X / 2);
                Assert.InRange(p.Z, -size.Z / 2, size.Z / 2);
                Assert.Equal(size.Y / 2 - Lamps.PanelDropMetres, p.Y, 3);
            }
        }
        Assert.True(rooms > 90, $"{rooms} rooms lit");
    }

    [Fact]
    public void TheCitysStreetLightsStandAtTheKerbAndHangOverTheRoad()
    {
        var field = CityLamps(out var defs);
        var map = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "maps", "city.json")));
        var roads = map.RootElement.GetProperty("Roads").EnumerateArray().Select(r =>
        {
            var c = r.GetProperty("Centreline");
            var a = c[0];
            var b = c[c.GetArrayLength() - 1];
            return (Name: r.GetProperty("Name").GetString()!, Type: r.GetProperty("Type").GetString()!,
                    Width: r.GetProperty("WidthMetres").GetSingle(),
                    A: new Vector2(a.GetProperty("X").GetSingle(), a.GetProperty("Z").GetSingle()),
                    B: new Vector2(b.GetProperty("X").GetSingle(), b.GetProperty("Z").GetSingle()));
        }).ToList();

        int poles = 0;
        foreach (var d in defs)
        {
            if (Lamps.StreetLightOf(d.Identity.PrefabId) is not { } kind) continue;
            poles++;
            var road = roads.Single(r => d.Identity.Name == $"Street light, {r.Name}");
            Assert.Equal(road.Type == "collector" ? Lamps.MainStreet : Lamps.SideStreet, kind);
            var foot = new Vector2(d.Transform.Position.X, d.Transform.Position.Z);
            var lamp = field.All.Single(l => l.Id == d.EntityId);
            var head = new Vector2(lamp.At.X, lamp.At.Z);
            float column = Across(road.A, road.B, foot), over = Across(road.A, road.B, head);
            float setback = road.Type == "collector" ? 0.5f : 0.3f;
            Assert.Equal(road.Width / 2 + setback, column, 2);
            Assert.Equal(road.Width / 2 + setback - kind.OverhangMetres, over, 2);
            Assert.Equal(kind.MountingMetres, lamp.At.Y, 2);
            Assert.True(lamp.Photocell);
        }
        _out.WriteLine($"{poles} street lights");
        Assert.True(poles > 150, $"{poles} street lights");

        static float Across(Vector2 a, Vector2 b, Vector2 p)
        {
            var u = Vector2.Normalize(b - a);
            var d = p - a;
            return MathF.Abs(d.X * u.Y - d.Y * u.X);
        }
    }

    [Fact]
    public void StackedLampsOverOnePoolKeepTheSameChoiceWhileTheEyeIsStillAndWalks()
    {
        var defs = CityDefinitions.Value;
        var snapshot = new WorldSnapshot();
        var statics = new List<SolidSpec>();
        foreach (var d in defs)
        {
            snapshot.Entities[d.EntityId] = new EntitySnapshot { Id = d.EntityId, Definition = d, Transform = d.Transform };
            var role = EntityGeometry.RoleOf(d);
            if (role is GeometryRole.Static or GeometryRole.SightOnly) statics.Add(EntityGeometry.SpecOf(d, d.Transform, role));
        }
        var world = new TriangleWorldBuilder(250f).Build(statics, Array.Empty<SolidSpec>());
        var field = ClientGraphicsSystem.LampsOf(snapshot);
        var light = ClientGraphicsSystem.LightAt(23f, 172);
        double ambient = ClientGraphicsSystem.AmbientLux(light);
        var accept = new AcceptAll();
        float floor = world.FloorAt(2f, 132f, 100f, GeometryLayers.Physical, ref accept, out _);
        var eye = new Vector3(2f, floor + 1.7f, 132f);
        var start = field.Choose(eye, ambient, false, world);
        var ids = start.Lamps.Select(l => (l.Id, l.At, (float)l.FalloffMetres)).ToHashSet();
        var shadowed = ClientGraphicsSystem.ShadowedLamps(start.Lamps, start.Faint, LampField.Drawn);
        Assert.Equal(10, ids.Count);
        Assert.Equal(10, shadowed.Count);
        // A still eye gets the same lamps and order every time.
        for (int i = 0; i < 10; i++)
        {
            var again = field.Choose(eye, ambient, false, world);
            Assert.Equal(start.Lamps.Select(l => l.Id), again.Lamps.Select(l => l.Id));
            Assert.Equal(shadowed, ClientGraphicsSystem.ShadowedLamps(again.Lamps, again.Faint, LampField.Drawn));
        }
        // Walking the fetch cadence (0.35 m at 1.4 m/s) crosses no tied lamp swap before 6 m; before the tie-break it
        // swapped stacked building panels every 0.35 m as the sort reordered equal-lux entries.
        for (int step = 1; step <= 17; step++)
        {
            var walked = field.Choose(new Vector3(eye.X, eye.Y, eye.Z + step * 0.35f), ambient, false, world);
            Assert.Equal(ids, walked.Lamps.Select(l => (l.Id, l.At, (float)l.FalloffMetres)).ToHashSet());
            Assert.Equal(shadowed, ClientGraphicsSystem.ShadowedLamps(walked.Lamps, walked.Faint, LampField.Drawn));
        }
    }

    [Fact]
    public void LampOmissionsLeaveStreetLightsAndTheOtherInstallations()
    {
        var all = CityLamps(out var defs);
        var prefab = defs.ToDictionary(d => d.EntityId, d => d.Identity.PrefabId);
        string KindOf(Lamp l)
        {
            var id = prefab[l.Id];
            if (Lamps.StreetLightOf(id) != null) return "street";
            if (Lamps.TunnelLightOf(id) != null) return "tunnel";
            return Lamps.InstallationOf(id)?.PrefabId == "lights_parking" ? "garage" : "building";
        }
        Assert.Contains(all.All, l => KindOf(l) == "street");
        Assert.Contains(all.All, l => KindOf(l) == "garage");
        Assert.Contains(all.All, l => KindOf(l) == "building");
        var old = ClientGraphicsSystem.Omit;
        try
        {
            ClientGraphicsSystem.Omit = ClientGraphicsSystem.LabOmit.GarageLamps;
            var noGarage = CityLamps(out _);
            Assert.Contains(noGarage.All, l => KindOf(l) == "street");
            Assert.Contains(noGarage.All, l => KindOf(l) == "building");
            Assert.DoesNotContain(noGarage.All, l => KindOf(l) == "garage");
            Assert.True(noGarage.All.Count < all.All.Count);

            ClientGraphicsSystem.Omit = ClientGraphicsSystem.LabOmit.BuildingLamps;
            var noBuilding = CityLamps(out _);
            Assert.Contains(noBuilding.All, l => KindOf(l) == "street");
            Assert.Contains(noBuilding.All, l => KindOf(l) == "garage");
            Assert.DoesNotContain(noBuilding.All, l => KindOf(l) == "building");
            Assert.True(noBuilding.All.Count < all.All.Count);
        }
        finally { ClientGraphicsSystem.Omit = old; }
    }
}
