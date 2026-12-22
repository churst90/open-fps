using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Models;
using OpenFPS.Sound;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The measured bodies and the stand-ins (docs/GRAPHICS.md 7.4, step 8): each builds on its vehicle, inside its size,
/// its arches over the physics' own wheels, its outline's surfaces in their slots, wound outward, and painted in its
/// livery.
/// </summary>
public class MeasuredBodyTests
{
    public static TheoryData<string> Presets => new(MeasuredBody.Presets.Where(p => !MeasuredBody.IsImported(p)));

    private static (MeasuredBody.Built Body, MeasuredBody.Fit Fit) Build(string preset)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle));
        Assert.NotNull(fit);
        var built = MeasuredBody.For(preset, fit.Value, MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel));
        Assert.NotNull(built);
        return (built, fit.Value);
    }

    private static (MeasuredBody.Built Body, MeasuredBody.Fit Fit) Build(string preset, string body)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle));
        Assert.NotNull(fit);
        var built = MeasuredBody.For(preset, body, fit.Value, MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel));
        Assert.NotNull(built);
        return (built, fit.Value);
    }

    public static readonly string[] NewKeys =
    {
        "saloon1984", "landau1984", "hatch1983", "estate1985", "pickup1982", "police1986",
    };

    // Every new 1980s outline on every preset whose body list names it.
    public static TheoryData<string, string> NewBodies
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (string preset in MeasuredBody.Presets)
                foreach (string body in MeasuredBody.BodiesOf(preset))
                    if (NewKeys.Contains(body)) data.Add(preset, body);
            return data;
        }
    }

    public static readonly string[] NinetiesKeys =
    {
        "aero1995", "minivan1995", "compact1995", "coupe1995", "pickup1995",
    };

    // Every new 1990s outline on every preset whose body list names it (the minivan is listed on none).
    public static TheoryData<string, string> NinetiesBodies
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (string preset in MeasuredBody.Presets)
                foreach (string body in MeasuredBody.BodiesOf(preset))
                    if (NinetiesKeys.Contains(body)) data.Add(preset, body);
            return data;
        }
    }

    public static TheoryData<string, string> AllBuiltBodies
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (string preset in MeasuredBody.Presets)
                foreach (string body in MeasuredBody.BodiesOf(preset))
                    if (!MeasuredBody.IsImported(preset, body)) data.Add(preset, body);
            data.Add("v6", "minivan1995");
            return data;
        }
    }

    // The 1990s bodies' class bounds: boot or bed length, back window length and rake (degrees from vertical),
    // roof, bonnet, front door and rear door (single door where the car has one).
    public static IEnumerable<object[]> Proportions => new[]
    {
        new object[] { "aero1995", 0.40f, 0.70f, 0.55f, 0.85f, 55f, 70f, 1.40f, 1.70f, 1.35f, 1.75f, 1.05f, 1.40f, 0.90f, 1.25f },
        new object[] { "minivan1995", 0.00f, 0.10f, 0.05f, 0.35f, 8f, 25f, 2.05f, 2.50f, 1.10f, 1.65f, 1.30f, 1.80f, 0.80f, 1.15f },
        new object[] { "compact1995", 0.30f, 0.55f, 0.35f, 0.65f, 40f, 58f, 1.35f, 1.60f, 1.15f, 1.50f, 1.00f, 1.35f, 0.85f, 1.25f },
        new object[] { "coupe1995", 0.05f, 0.40f, 0.55f, 0.85f, 58f, 72f, 0.95f, 1.35f, 1.30f, 1.65f, 1.35f, 1.70f, 1.35f, 1.70f },
        new object[] { "pickup1995", 2.20f, 2.60f, 0.04f, 0.15f, 4f, 15f, 0.95f, 1.35f, 1.05f, 1.40f, 1.25f, 1.65f, 1.25f, 1.65f },
    };

    [Theory, MemberData(nameof(Proportions))]
    public void A_1990s_body_has_its_class_proportions(string name, float bootLo, float bootHi, float backLo, float backHi,
                                                       float rakeLo, float rakeHi, float roofLo, float roofHi,
                                                       float bonnetLo, float bonnetHi, float frontLo, float frontHi,
                                                       float rearLo, float rearHi)
    {
        var o = MeasuredBody.Bodies[name];
        Assert.InRange(o.Year, 1990, 1999);
        Assert.InRange(o.BackWindow.X - o.RearTip, bootLo, bootHi);
        Assert.InRange(BackWindowLength(o), backLo, backHi);
        Assert.InRange(BackWindowRake(o), rakeLo, rakeHi);
        Assert.InRange(o.Roof.Y - o.Roof.X, roofLo, roofHi);
        Assert.InRange(o.FrontTip - o.Windscreen.Y, bonnetLo, bonnetHi);
        Assert.InRange(DoorLengthAtBelt(o, o.Doors[0]), frontLo, frontHi);
        Assert.InRange(DoorLengthAtBelt(o, o.Doors[^1]), rearLo, rearHi);
        AssertWindowsUnderTop(o);
    }

    private static float BackWindowLength(MeasuredBody.Outline o) => o.BackWindow.Y - o.BackWindow.X;

    private static float BackWindowRake(MeasuredBody.Outline o)
    {
        float horizontal = o.BackWindow.Y - o.BackWindow.X;
        float vertical = MeasuredBody.At(o.Top, o.BackWindow.Y) - MeasuredBody.At(o.Top, o.BackWindow.X);
        return MathF.Atan2(horizontal, vertical) * 180f / MathF.PI;
    }

    // The door's width along the belt: where its outline crosses the belt curve at its middle.
    private static float DoorLengthAtBelt(MeasuredBody.Outline o, Vector2[] door)
    {
        float mid = (door.Min(p => p.X) + door.Max(p => p.X)) * 0.5f;
        float y = MeasuredBody.At(o.Belt, mid), lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < door.Length; i++)
        {
            var a = door[i]; var b = door[(i + 1) % door.Length];
            if ((a.Y > y) == (b.Y > y)) continue;
            float s = a.X + (b.X - a.X) * (y - a.Y) / (b.Y - a.Y);
            lo = MathF.Min(lo, s); hi = MathF.Max(hi, s);
        }
        Assert.True(lo < hi, "a door does not cross the belt");
        return hi - lo;
    }

    private static void AssertWindowsUnderTop(MeasuredBody.Outline o)
    {
        foreach (var window in o.SideWindows)
            for (int i = 0; i < window.Length; i++)
            {
                var a = window[i]; var b = window[(i + 1) % window.Length];
                for (int k = 0; k <= 40; k++)
                {
                    float t = k / 40f, s = a.X + (b.X - a.X) * t, y = a.Y + (b.Y - a.Y) * t;
                    Assert.True(y <= MeasuredBody.At(o.Top, s) + 1e-4f,
                                $"a side window at ({s:F2}, {y:F2}) rises over the top line {MeasuredBody.At(o.Top, s):F2}");
                }
            }
    }

    private static void AssertDoorsClearArches(MeasuredBody.Outline o, MeasuredBody.Fit fit)
    {
        foreach (var door in o.Doors)
        {
            var points = new List<Vector2>();
            for (int i = 0; i < door.Length; i++)
            {
                var a = door[i]; var b = door[(i + 1) % door.Length];
                for (int k = 0; k <= 80; k++)
                {
                    float t = k / 80f, s = a.X + (b.X - a.X) * t, y = a.Y + (b.Y - a.Y) * t;
                    points.Add(new Vector2(MeasuredBody.ZOf(o, fit, s), y));
                }
            }
            foreach (var axle in new[] { fit.Rear, fit.Front })
            {
                var centre = new Vector2(axle.Z, axle.HubY);
                float radius = axle.HubY + o.Arch;
                foreach (var p in points)
                    Assert.True(Vector2.Distance(p, centre) >= radius - 1e-3f,
                                $"a door at {p} clears the arch at {centre} by only {Vector2.Distance(p, centre) - radius:F3} m");
            }
            float lo = door.Min(p => p.X), hi = door.Max(p => p.X);
            if (lo < 0f && hi > 0f)
            {
                // A door crossing the rear axle steps its foot over the arch's crown.
                float crown = fit.Rear.HubY + (fit.Rear.HubY + o.Arch);
                float near = door.Where(p => MathF.Abs(p.X) <= 0.2f).Min(p => p.Y);
                Assert.True(near >= crown, $"the rear door foot at s={0f} is {near:F3} m, under the arch crown {crown:F3} m");
            }
        }
    }

    [Theory]
    [InlineData("aero1995", "v6")]
    [InlineData("minivan1995", "v6")]
    [InlineData("compact1995", "i4_economy")]
    [InlineData("coupe1995", "i4_sport_street")]
    [InlineData("coupe1995", "v8_mild")]
    [InlineData("pickup1995", "pickup_v8_flowmaster")]
    public void A_1990s_body_builds_fits_and_clears_its_wheels(string name, string preset)
    {
        var (body, fit) = Build(preset, name);
        var outline = MeasuredBody.Bodies[name];
        Assert.InRange(outline.Year, 1990, 1999);
        var mesh = body.Mesh;
        Assert.InRange(mesh.BoundsMax.Z - fit.Length / 2f, 0f, 0.05f);
        Assert.InRange(-fit.Length / 2f - mesh.BoundsMin.Z, 0f, 0.05f);
        float wing = new[] { fit.Front, fit.Rear }.Max(a => (a.Track + a.TyreWidth) / 2f + MeasuredBody.Flare);
        Assert.InRange(mesh.BoundsMax.X, fit.Width / 2f - 0.02f, MathF.Max(fit.Width / 2f, wing) + 1e-4f);
        Assert.Equal(-mesh.BoundsMax.X, mesh.BoundsMin.X, 3);
        Assert.Equal(outline.Height, mesh.BoundsMax.Y, 3);
        foreach (var w in VehicleWheels.Of(MachineRegistry.VehicleFor(preset)))
        {
            foreach (var v in mesh.Vertices)
            {
                if (MathF.Abs(v.X - w.X) >= w.Width / 2f) continue;
                float radial = new Vector2(v.Z - w.Z, v.Y - w.Y).Length();
                Assert.True(radial >= w.Radius - 1e-4f, $"{preset}/{name}: a body vertex {v} is inside the tyre at {w.Z}");
            }
            Assert.Contains(mesh.Vertices, v => MathF.Abs(v.Z - w.Z) < 0.06f
                                             && v.Y > w.Y + w.Radius && v.Y < w.Y + w.Radius + 0.10f
                                             && MathF.Abs(v.X) > MathF.Abs(w.X) + w.Width / 2f - 0.02f);
        }
        AssertDoorsClearArches(outline, fit);
    }

    [Fact]
    public void Every_new_outline_is_listed_on_a_preset_and_is_a_1980s_body()
    {
        foreach (string name in NewKeys)
        {
            Assert.True(MeasuredBody.Bodies.ContainsKey(name), name);
            Assert.InRange(MeasuredBody.Bodies[name].Year, 1980, 1989);
            Assert.Contains(MeasuredBody.Presets, p => MeasuredBody.BodiesOf(p).Contains(name));
        }
    }

    [Fact]
    public void Every_1990s_outline_is_listed_where_expected_and_the_minivan_on_no_preset()
    {
        foreach (string name in NinetiesKeys)
        {
            Assert.True(MeasuredBody.Bodies.ContainsKey(name), name);
            Assert.InRange(MeasuredBody.Bodies[name].Year, 1990, 1999);
            if (name == "minivan1995")
                Assert.DoesNotContain(MeasuredBody.Presets, p => MeasuredBody.BodiesOf(p).Contains(name));
            else
                Assert.Contains(MeasuredBody.Presets, p => MeasuredBody.BodiesOf(p).Contains(name));
        }
    }

    [Theory, MemberData(nameof(NinetiesBodies))]
    public void A_1990s_body_builds_and_fits_each_preset_that_lists_it(string preset, string name)
    {
        var (body, fit) = Build(preset, name);
        var outline = MeasuredBody.Bodies[name];
        var mesh = body.Mesh;
        Assert.InRange(mesh.BoundsMax.Z - fit.Length / 2f, 0f, 0.05f);
        Assert.InRange(-fit.Length / 2f - mesh.BoundsMin.Z, 0f, 0.05f);
        float wing = new[] { fit.Front, fit.Rear }.Max(a => (a.Track + a.TyreWidth) / 2f + MeasuredBody.Flare);
        Assert.InRange(mesh.BoundsMax.X, fit.Width / 2f - 0.02f, MathF.Max(fit.Width / 2f, wing) + 1e-4f);
        Assert.Equal(-mesh.BoundsMax.X, mesh.BoundsMin.X, 3);
        Assert.Equal(outline.Height, mesh.BoundsMax.Y, 3);
        foreach (var w in VehicleWheels.Of(MachineRegistry.VehicleFor(preset)))
        {
            foreach (var v in mesh.Vertices)
            {
                if (MathF.Abs(v.X - w.X) >= w.Width / 2f) continue;
                float radial = new Vector2(v.Z - w.Z, v.Y - w.Y).Length();
                Assert.True(radial >= w.Radius - 1e-4f, $"{preset}/{name}: a body vertex {v} is inside the tyre at {w.Z}");
            }
            Assert.Contains(mesh.Vertices, v => MathF.Abs(v.Z - w.Z) < 0.06f
                                             && v.Y > w.Y + w.Radius && v.Y < w.Y + w.Radius + 0.10f
                                             && MathF.Abs(v.X) > MathF.Abs(w.X) + w.Width / 2f - 0.02f);
        }
        AssertDoorsClearArches(outline, fit);
    }

    [Theory, MemberData(nameof(NewBodies))]
    public void A_new_1980s_body_builds_and_fits_its_preset(string preset, string name)
    {
        var (body, fit) = Build(preset, name);
        var outline = MeasuredBody.Bodies[name];
        Assert.InRange(outline.Year, 1980, 1989);
        var mesh = body.Mesh;
        // The body's ends sit on the preset's length; its bumpers and lamps stand a few centimetres proud.
        Assert.InRange(mesh.BoundsMax.Z - fit.Length / 2f, 0f, 0.05f);
        Assert.InRange(-fit.Length / 2f - mesh.BoundsMin.Z, 0f, 0.05f);
        // Its width is the preset's, or a wing's flare over a tyre that reaches the side.
        float wing = new[] { fit.Front, fit.Rear }.Max(a => (a.Track + a.TyreWidth) / 2f + MeasuredBody.Flare);
        Assert.InRange(mesh.BoundsMax.X, fit.Width / 2f - 0.02f, MathF.Max(fit.Width / 2f, wing) + 1e-4f);
        Assert.Equal(-mesh.BoundsMax.X, mesh.BoundsMin.X, 3);
        Assert.Equal(outline.Height, mesh.BoundsMax.Y, 3);
        // No vertex of the body lies inside one of the preset's tyres, and each arch closes over its tyre.
        foreach (var w in VehicleWheels.Of(MachineRegistry.VehicleFor(preset)))
        {
            foreach (var v in mesh.Vertices)
            {
                if (MathF.Abs(v.X - w.X) >= w.Width / 2f) continue;
                float radial = new Vector2(v.Z - w.Z, v.Y - w.Y).Length();
                Assert.True(radial >= w.Radius - 1e-4f, $"{preset}/{name}: a body vertex {v} is inside the tyre at {w.Z}");
            }
            Assert.Contains(mesh.Vertices, v => MathF.Abs(v.Z - w.Z) < 0.06f
                                             && v.Y > w.Y + w.Radius && v.Y < w.Y + w.Radius + 0.10f
                                             && MathF.Abs(v.X) > MathF.Abs(w.X) + w.Width / 2f - 0.02f);
        }
    }

    [Fact]
    public void The_1980s_police_saloon_keeps_the_police_livery_and_bar()
    {
        var (body, _) = Build("police_interceptor", "police1986");
        Assert.Equal("white", CoatOf(body, MeasuredBody.Slot.Door));
        Assert.Equal("gloss black", CoatOf(body, MeasuredBody.Slot.Panel));
        Assert.Equal("gloss black", CoatOf(body, MeasuredBody.Slot.Roof));
        Assert.Equal(2, body.Fittings.Lamps.Count(l => l.Kind == CarFittings.LampKind.Head));
        Assert.Equal(2, body.Fittings.Lamps.Count(l => l.Kind == CarFittings.LampKind.Tail));
        Assert.InRange(body.Fittings.Roof.Base.Y, MeasuredBody.Bodies["police1986"].Height - 0.03f,
                       MeasuredBody.Bodies["police1986"].Height + 0.001f);
    }

    [Fact]
    public void The_estate_has_woodgrain_sides_and_two_roof_rails()
    {
        var (body, _) = Build("boxer4", "estate1985");
        Assert.Equal("woodgrain", CoatOf(body, MeasuredBody.Slot.Stripe));
        // The film is printed with grain: it names a material with a texture set, so it is drawn patterned, not flat.
        var film = body.Coats.First(c => (c.Surfaces & (1u << (int)MeasuredBody.Slot.Stripe)) != 0).Paint;
        Assert.NotNull(film.Surface);
        Assert.True(OpenFPS.Materials.SurfaceSets.TryGet(film.Surface!, out _));
        Assert.Contains(body.Mesh.TriangleSurface, s => s == (byte)MeasuredBody.Slot.Stripe);
        var rails = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.RoofRail).ToList();
        Assert.Equal(2, rails.Count);
        Assert.Equal(new[] { -1, 1 }, rails.Select(r => r.Side).OrderBy(x => x).ToArray());
        Assert.All(rails, r => Assert.Equal(MeasuredBody.Slot.Chrome, r.Slot));
        var outline = MeasuredBody.Bodies["estate1985"];
        foreach (var rail in rails)
        {
            float top = rail.Shape.Vertices.Max(v => v.Y);
            Assert.InRange(top - outline.Height, 0f, 0.06f);
        }
    }

    [Fact]
    public void The_landau_has_a_vinyl_roof_coat_and_opera_windows()
    {
        var (body, _) = Build("v6", "landau1984");
        Assert.Equal("vinyl roof", CoatOf(body, MeasuredBody.Slot.Roof));
        var roofPaint = body.Coats.First(c => (c.Surfaces & (1u << (int)MeasuredBody.Slot.Roof)) != 0).Paint;
        Assert.True(roofPaint.Roughness >= 0.7f, "the vinyl roof is a grained, matte dark paint");
        var outline = MeasuredBody.Bodies["landau1984"];
        Assert.Equal(2, outline.SideWindows.Length);
        Assert.Contains(outline.SideWindows, w => w.Max(p => p.X) - w.Min(p => p.X) < 0.40f
                                               && w.Max(p => p.Y) - w.Min(p => p.Y) < 0.20f);
        Assert.Single(outline.Doors);
    }

    [Theory]
    [InlineData("aero1995", "v6")]
    [InlineData("minivan1995", "v6")]
    [InlineData("compact1995", "i4_economy")]
    [InlineData("coupe1995", "v8_mild")]
    [InlineData("pickup1995", "pickup_v8_flowmaster")]
    public void A_1990s_body_paints_its_bumpers_in_the_vehicles_colour(string name, string preset)
    {
        var (body, _) = Build(preset, name);
        uint bit = 1u << (int)MeasuredBody.Slot.Bumper;
        Assert.Contains(MeasuredBody.Slot.Bumper, MeasuredBody.Bodies[name].Painted!);
        Assert.NotEqual(0u, body.PopularSlots & bit);
        Assert.DoesNotContain(body.Coats, c => (c.Surfaces & bit) != 0);
        Assert.Contains(body.Mesh.TriangleSurface, s => s == (byte)MeasuredBody.Slot.Bumper);
    }

    [Theory]
    [InlineData("v6", "saloon1984")]
    [InlineData("v6", "landau1984")]
    [InlineData("i4_economy", "hatch1983")]
    [InlineData("boxer4", "estate1985")]
    [InlineData("pickup_v8", "pickup1982")]
    [InlineData("police_interceptor", "police1986")]
    public void A_before_1990s_body_keeps_its_livery_bumper(string preset, string name)
    {
        var (body, _) = Build(preset, name);
        uint bit = 1u << (int)MeasuredBody.Slot.Bumper;
        Assert.Null(MeasuredBody.Bodies[name].Painted);
        Assert.Equal(0u, body.PopularSlots & bit);
        Assert.Contains(body.Coats, c => (c.Surfaces & bit) != 0);
    }

    [Theory]
    [InlineData("saloon1984", 2, 0.200f, 0.142f)]
    [InlineData("landau1984", 4, 0.165f, 0.100f)]
    [InlineData("hatch1983", 2, 0.165f, 0.100f)]
    [InlineData("estate1985", 2, 0.200f, 0.142f)]
    [InlineData("pickup1982", 2, 0.200f, 0.142f)]
    [InlineData("police1986", 2, 0.200f, 0.142f)]
    public void New_1980s_bodies_carry_their_period_rectangular_sealed_beam_sizes(string name, int count, float width, float height)
    {
        string preset = MeasuredBody.Presets.First(p => MeasuredBody.BodiesOf(p).Contains(name));
        var (body, fit) = Build(preset, name);
        float across = fit.Width / MeasuredBody.Bodies[name].Width;
        var heads = body.Fittings.Lamps.Where(l => l.Kind == CarFittings.LampKind.Head).ToList();
        Assert.Equal(count, heads.Count);
        Assert.All(heads, l =>
        {
            Assert.InRange(l.Width, width * across - 0.006f, width * across + 0.006f);
            Assert.InRange(l.Height, height - 0.006f, height + 0.006f);
        });
    }

    [Theory]
    [InlineData("aero1995", "v6", 0.42f, 0.13f, 0.46f, 0.14f, false)]
    [InlineData("minivan1995", "v6", 0.45f, 0.13f, 0.15f, 0.42f, true)]
    [InlineData("compact1995", "i4_economy", 0.34f, 0.12f, 0.30f, 0.12f, false)]
    [InlineData("coupe1995", "v8_mild", 0.165f, 0.10f, 0.32f, 0.13f, false)]
    [InlineData("pickup1995", "pickup_v8_flowmaster", 0.40f, 0.16f, 0.15f, 0.35f, false)]
    public void A_1990s_body_carries_its_composite_and_wide_lamps(string name, string preset,
        float headWidth, float headHeight, float tailWidth, float tailHeight, bool tailClipped)
    {
        var (body, fit) = Build(preset, name);
        float across = fit.Width / MeasuredBody.Bodies[name].Width;
        var heads = body.Fittings.Lamps.Where(l => l.Kind == CarFittings.LampKind.Head).ToList();
        var tails = body.Fittings.Lamps.Where(l => l.Kind == CarFittings.LampKind.Tail).ToList();
        Assert.Equal(2, heads.Count);
        Assert.Equal(2, tails.Count);
        var outline = MeasuredBody.Bodies[name];
        Assert.All(heads, l =>
        {
            Assert.InRange(l.Width, headWidth * across - 0.025f, headWidth * across + 0.005f);
            Assert.InRange(l.Height, headHeight - 0.01f, headHeight + 0.01f);
            if (name == "coupe1995")
            {
                Assert.True(l.Hidden, "the pop-up lamp is drawn closed by day");
                Assert.InRange(l.At.Y, 0.78f, 0.88f);
                Assert.Equal(MeasuredBody.ZOf(outline, fit, 3.05f), l.At.Z, 3);
            }
        });
        if (name == "coupe1995")
            Assert.DoesNotContain(body.Mesh.TriangleSurface, s => s == (byte)MeasuredBody.Slot.HeadLamp);
        Assert.All(tails, l =>
        {
            Assert.InRange(l.Width, tailWidth * across - 0.03f, tailWidth * across + 0.01f);
            if (tailClipped)
                Assert.InRange(l.Height, 0.10f, tailHeight);
            else
                Assert.InRange(l.Height, tailHeight - 0.01f, tailHeight + 0.01f);
        });
    }

    [Fact]
    public void Body_choice_is_deterministic_spreads_by_weight_and_leaves_single_body_presets()
    {
        var multi = new HashSet<string>();
        foreach (string preset in MeasuredBody.Presets)
        {
            var choices = MeasuredBody.BodyChoices(preset);
            Assert.NotEmpty(choices);
            if (choices.Count == 1)
            {
                for (int id = 0; id < 50; id++) Assert.Equal(choices[0].Body, MeasuredBody.BodyFor(preset, id));
                Assert.Equal(new[] { choices[0].Body }, MeasuredBody.BodiesOf(preset));
                Assert.Equal(choices[0].Body, MeasuredBody.BodyOf(preset));
                continue;
            }
            multi.Add(preset);
            float total = choices.Sum(c => c.Weight);
            Assert.True(choices.All(c => c.Weight > 0f));
            for (int id = 0; id < 20; id++) Assert.Equal(MeasuredBody.BodyFor(preset, id), MeasuredBody.BodyFor(preset, id));
            const int N = 1000;
            var count = new int[choices.Count];
            for (int id = 0; id < N; id++)
            {
                string picked = MeasuredBody.BodyFor(preset, id);
                int at = -1;
                for (int i = 0; i < choices.Count; i++) if (choices[i].Body == picked) at = i;
                Assert.True(at >= 0, $"{preset} picked an unlisted body {picked}");
                count[at]++;
            }
            for (int i = 0; i < choices.Count; i++)
            {
                double share = choices[i].Weight / total, got = count[i] / (double)N;
                Assert.True(count[i] > 0, $"{preset} never picked {choices[i].Body}");
                Assert.True(Math.Abs(got - share) <= 0.05, $"{preset}: {choices[i].Body} took {got:P1} against {share:P1}");
            }
        }
        Assert.Equal(new[]
        {
            "v6", "i6", "i6_street", "i4_midsize", "i4_economy", "i4_compact", "i4_turbo", "i4_sport_street",
            "v8_mild", "boxer4", "pickup_v8", "pickup_v8_flowmaster", "diesel_i4", "diesel_cummins",
            "diesel_cummins_na", "cummins_compound", "powerstroke73", "duramax_compound",
            "police_interceptor", "police_v8",
        }.Order(), multi.Order());
        // Era shares from the JSON weights, counting period imports with their era: the 1980s Cadillac
        // (v6, i6) and AE86 (i4_sport_street) count as 1980s, the 1999 generic pickup (powerstroke73,
        // duramax_compound) counts as 1990s, and the kept modern imports count as newer.
        foreach (string preset in multi)
        {
            var choices = MeasuredBody.BodyChoices(preset);
            float total = choices.Sum(c => c.Weight);
            float Share(int era) => choices.Where(c => EraOf(c.Body) == era).Sum(c => c.Weight) / total;
            float eighties = Share(1980), nineties = Share(1990), newer = Share(2010);
            float newNineties = choices.Where(c => NinetiesKeys.Contains(c.Body)).Sum(c => c.Weight) / total;
            switch (preset)
            {
                case "v6" or "i6":
                    Assert.Equal(0.60f, eighties, 3); Assert.Equal(0.40f, nineties, 3); Assert.Equal(0f, newer, 3);
                    break;
                case "i4_sport_street":
                    Assert.Equal(0.60f, eighties, 3); Assert.Equal(0.40f, nineties, 3); Assert.Equal(0f, newer, 3);
                    break;
                case "i6_street" or "i4_midsize" or "i4_economy" or "i4_compact" or "i4_turbo"
                    or "pickup_v8" or "pickup_v8_flowmaster" or "diesel_cummins" or "diesel_cummins_na"
                    or "cummins_compound":
                    Assert.Equal(0.45f, eighties, 3); Assert.Equal(0.40f, nineties, 3); Assert.Equal(0.15f, newer, 3);
                    break;
                case "v8_mild":
                    Assert.Equal(0f, eighties, 3); Assert.Equal(0.40f, nineties, 3); Assert.Equal(0.60f, newer, 3);
                    break;
                case "powerstroke73" or "duramax_compound":
                    Assert.Equal(0.45f, eighties, 3); Assert.Equal(0.55f, nineties, 3); Assert.Equal(0f, newer, 3);
                    break;
                default:
                    Assert.Equal(0.45f, eighties, 3); Assert.Equal(0f, nineties, 3); Assert.Equal(0.55f, newer, 3);
                    break;
            }
            if (NinetiesKeys.Any(b => MeasuredBody.BodyChoices(preset).Any(c => c.Body == b)))
                Assert.Equal(0.40f, newNineties, 3);
        }
    }

    private static int EraOf(string body) => body switch
    {
        "saloon1984" or "landau1984" or "hatch1983" or "estate1985" or "pickup1982" or "police1986"
            or "cadillac_saloon" or "ae86_hatch" or "ram_van" => 1980,
        "aero1995" or "minivan1995" or "compact1995" or "coupe1995" or "pickup1995"
            or "pickup" or "sedan" or "coupe" or "wagon" or "hatchback" or "van" => 1990,
        _ => 2010,
    };

    [Fact]
    public void The_client_picks_a_body_by_id_caches_by_body_and_honours_a_forced_body()
    {
        const string preset = "v6";
        int a = Enumerable.Range(1, 3000).First(id => MeasuredBody.BodyFor(preset, id) == "saloon1984");
        int b = Enumerable.Range(1, 3000).First(id => MeasuredBody.BodyFor(preset, id) == "landau1984");
        string makeOfA = MeasuredBody.MakeFor(preset, a);
        int c = Enumerable.Range(1, 30000).First(id => id != a && id != b
                                                      && MeasuredBody.BodyFor(preset, id) == "saloon1984"
                                                      && MeasuredBody.MakeFor(preset, id) == makeOfA);
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Car(a, "engine:" + preset));
        snap.DynamicEntities.Add(Car(b, "engine:" + preset));
        var bodies = graphics.BodiesOf(snap, -1, new Vector3(0f, 1.5f, 10f));
        Assert.Equal(2, bodies.Count);
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        string panel = MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel);
        var saloon = MeasuredBody.For(preset, "saloon1984", fit, panel, makeOfA)!;
        var landau = MeasuredBody.For(preset, "landau1984", fit, panel, MeasuredBody.MakeFor(preset, b))!;
        Assert.Equal(saloon.Mesh.Hash, bodies.Single(x => x.Id == a).Shape.Hash);
        Assert.Equal(landau.Mesh.Hash, bodies.Single(x => x.Id == b).Shape.Hash);
        Assert.NotEqual(saloon.Mesh.Hash, landau.Mesh.Hash);
        // Another id picking the same body and make shares the built mesh; a different make builds its own.
        snap.DynamicEntities.Add(Car(c, "engine:" + preset));
        var more = graphics.BodiesOf(snap, -1, new Vector3(0f, 1.5f, 10f));
        Assert.Same(bodies.Single(x => x.Id == a).Shape, more.Single(x => x.Id == c).Shape);
        Assert.Same(bodies.Single(x => x.Id == b).Shape, more.Single(x => x.Id == b).Shape);
        // The lab's park=PRESET:BODY[:MAKE] forces a body or make over the id's own picks.
        var forced = new ClientGraphicsSystem(new LocalPlayerState())
        {
            ForcedBodies = new Dictionary<int, string> { [a] = "landau1984" },
            ForcedMakes = new Dictionary<int, string> { [a] = "Kingsmere" },
        };
        var forcedSnap = new WorldSnapshot();
        forcedSnap.DynamicEntities.Add(Car(a, "engine:" + preset));
        var forcedBody = Assert.Single(forced.BodiesOf(forcedSnap, -1, new Vector3(0f, 1.5f, 10f)));
        var kingsmere = MeasuredBody.For(preset, "landau1984", fit, panel, "Kingsmere")!;
        Assert.Equal(kingsmere.Mesh.Hash, forcedBody.Shape.Hash);
        Assert.Equal("Kingsmere", MeasuredBody.For(preset, "landau1984", fit, panel, "Kingsmere")!.Make);
    }

    [Fact]
    public void The_client_trims_each_id_without_rebuilding_its_body_and_the_same_id_keeps_its_trim()
    {
        const string preset = "v6";
        var ids = Enumerable.Range(1, 5000).Where(id => MeasuredBody.BodyFor(preset, id) == "saloon1984").ToList();
        int a = ids.First();
        string make = MeasuredBody.MakeFor(preset, "saloon1984", a);
        int b = ids.First(id => id != a && MeasuredBody.MakeFor(preset, "saloon1984", id) == make
                                        && MeasuredBody.CabinTrimFor(preset, "saloon1984", id).Key
                                           != MeasuredBody.CabinTrimFor(preset, "saloon1984", a).Key);
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Car(a, "engine:" + preset));
        snap.DynamicEntities.Add(Car(b, "engine:" + preset));
        var bodies = graphics.BodiesOf(snap, -1, new Vector3(0f, 1.5f, 10f));
        var bodyA = bodies.Single(x => x.Id == a);
        var bodyB = bodies.Single(x => x.Id == b);
        Assert.Same(bodyA.Shape, bodyB.Shape);
        foreach (var b2 in new[] { bodyA, bodyB })
        {
            var trim = MeasuredBody.CabinTrimFor(preset, "saloon1984", b2.Id);
            var seatCoat = Assert.Single(b2.Coats!, c => (c.Surfaces & (1u << (int)MeasuredBody.Slot.Seat)) != 0);
            Assert.Equal(trim.Colour, seatCoat.Paint.Color);
            Assert.Equal(trim.Palette, MeasuredBody.CabinTrimFor(preset, "saloon1984", b2.Id).Palette);
        }
        Assert.NotEqual(bodyA.Coats!.First(c => (c.Surfaces & (1u << (int)MeasuredBody.Slot.Seat)) != 0).Paint.Color,
                        bodyB.Coats!.First(c => (c.Surfaces & (1u << (int)MeasuredBody.Slot.Seat)) != 0).Paint.Color);
    }

    [Theory, MemberData(nameof(AllBuiltBodies))]
    public void Every_built_body_gets_a_make_that_builds_its_class_and_sells_in_its_year(string preset, string choice)
    {
        var outline = MeasuredBody.Bodies[choice];
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        string panel = MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel);
        var seen = new HashSet<string>();
        for (int id = 0; id < 200; id++)
        {
            string make = MeasuredBody.MakeFor(preset, choice, id);
            Assert.NotEmpty(make);
            var m = MeasuredBody.Makes[make];
            Assert.True(m.Builds(outline.Class), $"{preset}/{choice}: {make} does not build {outline.Class}");
            Assert.True(m.Sells(outline.Year), $"{preset}/{choice}: {make} does not sell in {outline.Year}");
            Assert.Equal(make, MeasuredBody.MakeFor(preset, choice, id));
            seen.Add(make);
            if (id < 5)
            {
                var built = MeasuredBody.For(preset, choice, fit, panel, make)!;
                Assert.Equal(make, built.Make);
            }
        }
        Assert.NotEmpty(seen);
    }

    [Fact]
    public void Every_vehicles_make_follows_its_chosen_body_and_police_cars_take_the_fleet_make()
    {
        foreach (string preset in MeasuredBody.Presets)
            for (int id = 0; id < 200; id++)
            {
                string body = MeasuredBody.BodyFor(preset, id);
                string make = MeasuredBody.MakeFor(preset, id);
                Assert.Equal(make, MeasuredBody.MakeFor(preset, body, id));
                if (!MeasuredBody.Bodies.TryGetValue(body, out var outline))
                {
                    Assert.Equal("", make);
                    continue;
                }
                Assert.NotEmpty(make);
                if (MeasuredBody.IsPolicePreset(preset))
                    Assert.Equal(MeasuredBody.PoliceMake, make);
                else
                {
                    Assert.True(MeasuredBody.Makes[make].Builds(outline.Class));
                    Assert.True(MeasuredBody.Makes[make].Sells(outline.Year));
                }
            }
        foreach (string preset in new[] { "police_interceptor", "police_v8" })
        {
            var vehicle = MachineRegistry.VehicleFor(preset);
            var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
            string panel = MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel);
            foreach (string choice in MeasuredBody.BodiesOf(preset))
                if (MeasuredBody.Bodies.TryGetValue(choice, out _))
                    Assert.Equal(MeasuredBody.PoliceMake, MeasuredBody.For(preset, choice, fit, panel)!.Make);
        }
    }

    [Fact]
    public void Every_make_in_the_table_is_reachable_by_some_preset_and_id()
    {
        var seen = new HashSet<string>();
        foreach (string preset in MeasuredBody.Presets)
            for (int id = 0; id < 1000; id++)
                if (MeasuredBody.MakeFor(preset, id) is { Length: > 0 } make) seen.Add(make);
        Assert.Equal(MeasuredBody.Makes.Keys.Order(), seen.Order());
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

    [Theory, MemberData(nameof(Presets))]
    public void A_measured_car_can_be_parked(string preset)
    {
        // The Charger is in no city traffic; /spawn vehicle is how anyone sees it.
        Assert.True(OpenFPS.Server.Editor.WorldEditor.KnownVehicle(preset));
    }

    [Theory, MemberData(nameof(Presets))]
    public void A_body_is_its_vehicles_length_and_width_and_its_own_height(string preset)
    {
        var (body, fit) = Build(preset);
        var mesh = body.Mesh;
        // The bumpers and lamps stand a few centimetres proud of the ends.
        Assert.InRange(mesh.BoundsMax.Z - fit.Length / 2f, 0f, 0.05f);
        Assert.InRange(-fit.Length / 2f - mesh.BoundsMin.Z, 0f, 0.05f);
        // A wing swells a centimetre past a tyre that reaches the side.
        float wing = new[] { fit.Front, fit.Rear }.Max(a => (a.Track + a.TyreWidth) / 2f + MeasuredBody.Flare);
        Assert.InRange(mesh.BoundsMax.X, fit.Width / 2f - 0.02f, MathF.Max(fit.Width / 2f, wing));
        Assert.Equal(-mesh.BoundsMax.X, mesh.BoundsMin.X, 3);
        // A measured body is its own car's height; a stand-in is the vehicle's.
        var outline = MeasuredBody.Bodies[MeasuredBody.BodyOf(preset)];
        Assert.Equal(outline.FitHeight ? fit.Height : outline.Height, mesh.BoundsMax.Y, 3);
        // Its floor is under the axles' height and clear of the road.
        Assert.InRange(mesh.BoundsMin.Y, 0.12f, fit.Rear.HubY + 0.2f);
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_triangle_faces_out(string preset)
    {
        // The loft is closed, so a point just off a triangle's front is outside it (its winding number 0) and one
        // just behind is inside (1). The step is a fifth of a millimetre: a pickup's tailgate is less than 2 mm
        // thick near its top, so a 2 mm step behind the end cap lands in the open bed. The fittings are boxes of
        // their own, and the inside faces the other way; both are left out.
        var (body, _) = Build(preset);
        var m = body.Mesh;
        var loft = Enumerable.Range(0, m.TriangleCount).Where(t => !IsFitting(m.TriangleSurface[t]))
                             .Select(t => (A: m.Vertices[m.Indices[t * 3]], B: m.Vertices[m.Indices[t * 3 + 1]], C: m.Vertices[m.Indices[t * 3 + 2]]))
                             .ToList();
        var wrong = new List<string>();
        for (int t = 0; t < loft.Count; t += 7)
        {
            var (a, b, c) = loft[t];
            var n = Vector3.Cross(b - a, c - a);
            if (n.LengthSquared() < 1e-12f) continue;
            n = Vector3.Normalize(n);
            var centre = (a + b + c) / 3f;
            double outside = Winding(loft, centre + n * 0.0002f), inside = Winding(loft, centre - n * 0.0002f);
            if (outside > 0.5 || inside < 0.5) wrong.Add($"{centre} n {n}: {outside:F2} / {inside:F2}");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} faced inward, first {string.Join("; ", wrong.Take(4))}");
    }

    private static bool IsFitting(byte slot) => slot is (byte)MeasuredBody.Slot.Bumper or (byte)MeasuredBody.Slot.Grille
                                                       or (byte)MeasuredBody.Slot.HeadLamp or (byte)MeasuredBody.Slot.TailLamp
                                                       or (byte)MeasuredBody.Slot.Indicator or (byte)MeasuredBody.Slot.Interior;

    // The generalised winding number of a closed mesh about p: the solid angles of its triangles over 4 pi.
    private static double Winding(List<(Vector3 A, Vector3 B, Vector3 C)> mesh, Vector3 p)
    {
        double sum = 0;
        foreach (var (ta, tb, tc) in mesh)
        {
            var a = ta - p; var b = tb - p; var c = tc - p;
            double la = a.Length(), lb = b.Length(), lc = c.Length();
            double det = Vector3.Dot(a, Vector3.Cross(b, c));
            double div = la * lb * lc + Vector3.Dot(a, b) * lc + Vector3.Dot(b, c) * la + Vector3.Dot(c, a) * lb;
            sum += 2 * Math.Atan2(det, div);
        }
        return sum / (4 * Math.PI);
    }

    [Theory, MemberData(nameof(Presets))]
    public void The_arches_stand_over_the_physics_wheels(string preset)
    {
        var (body, fit) = Build(preset);
        var m = body.Mesh;
        foreach (var axle in new[] { fit.Front, fit.Rear })
        {
            float tyre = axle.HubY;
            // No panel within the tyre's circle at its outer face.
            float outer = axle.Track / 2f + axle.TyreWidth / 2f;
            for (int i = 0; i < m.Vertices.Length; i++)
            {
                var v = m.Vertices[i];
                if (MathF.Abs(v.X) < outer - axle.TyreWidth) continue;
                float d = new Vector2(v.Z - axle.Z, v.Y - axle.HubY).Length();
                Assert.True(d > tyre, $"{preset}: a body point at {v} is inside the tyre on the axle at z {axle.Z}");
            }
            // And the arch closes over it: some point of the side stands just above the tyre's top.
            Assert.Contains(m.Vertices, v => MathF.Abs(v.Z - axle.Z) < 0.05f && v.Y > axle.HubY + tyre && v.Y < axle.HubY + tyre + 0.08f
                                             && MathF.Abs(v.X) > outer);
        }
    }

    [Fact]
    public void The_charger_is_orange_with_black_stripes_and_glass()
    {
        var (body, _) = Build("charger440");
        var slots = body.Mesh.TriangleSurface.Select(s => (MeasuredBody.Slot)s).ToHashSet();
        foreach (var slot in new[] { MeasuredBody.Slot.Panel, MeasuredBody.Slot.Door, MeasuredBody.Slot.Glass, MeasuredBody.Slot.Roof,
                                     MeasuredBody.Slot.Floor, MeasuredBody.Slot.Stripe, MeasuredBody.Slot.Bumper })
            Assert.Contains(slot, slots);
        Assert.Contains(body.PartPieces, p => p.Kind == BodyParts.Kind.LampLens && p.Slot == MeasuredBody.Slot.TailLamp);
        Assert.DoesNotContain(slots, s => s is MeasuredBody.Slot.TailLamp or MeasuredBody.Slot.Indicator);
        Assert.Equal("red lens", CoatOf(body, MeasuredBody.Slot.TailLamp));
        Assert.Equal("orange", CoatOf(body, MeasuredBody.Slot.Door));
        Assert.Equal("orange", CoatOf(body, MeasuredBody.Slot.Panel));
        Assert.Equal("gloss black", CoatOf(body, MeasuredBody.Slot.Stripe));
        Assert.Equal("Glass", body.Materials[(int)MeasuredBody.Slot.Glass]);
    }

    [Theory]
    [InlineData("police_interceptor")]
    [InlineData("police_v8")]
    public void The_police_car_is_black_with_white_doors(string preset)
    {
        var (body, _) = Build(preset);
        Assert.Equal("white", CoatOf(body, MeasuredBody.Slot.Door));
        Assert.Equal("gloss black", CoatOf(body, MeasuredBody.Slot.Panel));
        Assert.Equal("gloss black", CoatOf(body, MeasuredBody.Slot.Roof));
        // Four doors: the door slot runs both sides of the B-pillar.
        var m = body.Mesh;
        var doorZ = Enumerable.Range(0, m.TriangleCount).Where(t => m.TriangleSurface[t] == (byte)MeasuredBody.Slot.Door)
                              .Select(t => m.Vertices[m.Indices[t * 3]].Z).ToList();
        Assert.True(doorZ.Max() - doorZ.Min() > 1.6f, $"doors span {doorZ.Max() - doorZ.Min():F2} m");
    }

    [Theory]
    [InlineData("diesel_truck")]
    [InlineData("nascar_v8")]
    [InlineData("sportbike")]
    public void A_preset_without_a_body_keeps_its_shell(string preset)
    {
        Assert.False(MeasuredBody.Has(preset));
        Assert.Null(MeasuredBody.For(preset, default, "Steel"));
    }

    [Fact]
    public void Every_car_pickup_van_and_bus_has_a_body()
    {
        // Every light road vehicle, and every bus and van: the motorcycles, the lorry and the racing cars keep their
        // shells.
        foreach (var preset in OpenFPS.Server.Editor.WorldEditor.VehiclePresets().Where(MachineRegistry.Knows))
        {
            var vehicle = MachineRegistry.VehicleFor(preset);
            int cnossos = VehicleClass.Of(vehicle).Cnossos;
            bool bus = preset is "school_bus" or "school_bus_na" or "transit_bus" or "step_van";
            if (cnossos == 1 || bus) Assert.True(MeasuredBody.Has(preset), $"{preset} has no body");
        }
    }

    [Fact]
    public void A_stand_in_takes_its_paint_from_its_id_and_a_fleet_its_own()
    {
        var (car, _) = Build("i4_midsize");
        foreach (var slot in new[] { MeasuredBody.Slot.Panel, MeasuredBody.Slot.Door, MeasuredBody.Slot.Roof })
        {
            Assert.NotEqual(0u, car.PopularSlots & (1u << (int)slot));
            // The picture paints a coat before the popular paint: none may cover what the id picks.
            Assert.DoesNotContain(car.Coats, c => (c.Surfaces & (1u << (int)slot)) != 0);
        }
        // A saloon's rims are a list its id picks from, an alloy the commonest: the first of them is a silver alloy.
        Assert.Equal(new Rim(RimKind.Alloy, car.Rims![0].Paint), car.Rims[0]);
        Assert.Equal("wheel silver", car.Rims[0].Paint.Name);

        var (bus, _) = Build("school_bus");
        Assert.Equal(0u, bus.PopularSlots);
        Assert.Equal("school bus yellow", CoatOf(bus, MeasuredBody.Slot.Panel));
        Assert.Equal(RimKind.Steel, Assert.Single(bus.Rims!).Kind);
        Assert.Equal("wheel black", bus.Rims![0].Paint.Name);
    }

    [Fact]
    public void A_pickups_bed_is_open_and_lined()
    {
        // Straight down into the bed, half a metre off the centre line and clear of the stripes, the first face met is
        // its floor, under the rails and over the
        // wheels' tops; ahead of it, the cab's roof.
        var (body, fit) = Build("powerstroke73");
        var m = body.Mesh;
        const float Across = 0.5f;
        float Down(float z, out byte slot)
        {
            float best = float.NegativeInfinity; slot = 255;
            for (int t = 0; t < m.TriangleCount; t++)
            {
                if (m.TriangleSurface[t] == (byte)MeasuredBody.Slot.Interior) continue;
                var a = m.Vertices[m.Indices[t * 3]]; var b = m.Vertices[m.Indices[t * 3 + 1]]; var c = m.Vertices[m.Indices[t * 3 + 2]];
                float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
                if (MathF.Abs(d) < 1e-9f) continue;
                float u = ((b.Z - c.Z) * (Across - c.X) + (c.X - b.X) * (z - c.Z)) / d;
                float w = ((c.Z - a.Z) * (Across - c.X) + (a.X - c.X) * (z - c.Z)) / d;
                if (u < 0f || w < 0f || u + w > 1f) continue;
                float y = u * a.Y + w * b.Y + (1f - u - w) * c.Y;
                if (y > best) { best = y; slot = m.TriangleSurface[t]; }
            }
            return best;
        }
        float floor = Down(fit.Rear.Z - 0.6f, out byte bed);
        Assert.Equal((byte)MeasuredBody.Slot.Floor, bed);
        Assert.InRange(floor, fit.Rear.HubY * 2f, fit.Height - 0.6f);
        float roof = Down(fit.Rear.Z + 2.0f, out byte cab);
        Assert.Equal((byte)MeasuredBody.Slot.Roof, cab);
        Assert.InRange(roof, fit.Height - 0.03f, fit.Height);
    }

    [Fact]
    public void A_lofted_body_is_drawn_smooth_and_a_box_flat()
    {
        var (body, _) = Build("charger440");
        var parts = WorldPicture.Flat.Of(body.Mesh, body.Materials);
        // Along a smooth panel the corner normals differ from their triangle's face; on a box they never do.
        Assert.Contains(parts, p => Bent(p) > 0);
        var box = WorldPicture.Flat.Of(Figures.Box(Vector3.One), new[] { "Steel" });
        Assert.All(box, p => Assert.Equal(0, Bent(p)));

        static int Bent(WorldPicture.Flat p)
        {
            var pos = p.Positions; var n = p.Normals;
            int bent = 0;
            for (int i = 0; i < pos.Length; i += 3)
            {
                var face = Vector3.Normalize(Vector3.Cross(pos[i + 1] - pos[i], pos[i + 2] - pos[i]));
                for (int k = 0; k < 3; k++) if (Vector3.Dot(face, n[i + k]) < 0.9999f) bent++;
            }
            return bent;
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Its_lamps_bar_and_doors_are_on_its_own_shape(string preset)
    {
        var (body, fit) = Build(preset);
        var f = body.Fittings;
        var mesh = body.Mesh;
        // Every lamp's face is on an end, inside the body's width, and a head lamp and an indicator facing forward: an
        // American car signals behind with its tail lamps.
        Assert.NotEmpty(f.Lamps);
        foreach (var lamp in f.Lamps)
        {
            Assert.InRange(MathF.Abs(lamp.At.Z), fit.Length / 2f, fit.Length / 2f + 0.06f);
            Assert.InRange(MathF.Abs(lamp.At.X) + lamp.Width / 2f, 0f, fit.Width / 2f);
            // Not clipped away by the body's narrowing end.
            Assert.True(lamp.Width > 0.04f && lamp.Height > 0.03f, $"{lamp.Kind} {lamp.Width} x {lamp.Height}");
            Assert.Equal(lamp.Kind is CarFittings.LampKind.Head or CarFittings.LampKind.Indicator, lamp.At.Z > 0f);
        }
        Assert.Equal(2, f.Lamps.Count(l => l.Kind == CarFittings.LampKind.Head));
        Assert.Equal(2, f.Lamps.Count(l => l.Kind == CarFittings.LampKind.Reverse));
        Assert.Equal(2, f.Lamps.Count(l => l.Kind == CarFittings.LampKind.Indicator));
        // The bar stands on the roof: its underside within a centimetre or two of the crown.
        Assert.InRange(f.Roof.Base.Y, mesh.BoundsMax.Y - 0.03f, mesh.BoundsMax.Y + 0.001f);
        // Each of the outline's doors on each side (none on a bus or a van), each from sill to belt or roof and hinged
        // ahead of its rear.
        Assert.Equal(2 * MeasuredBody.Bodies[MeasuredBody.BodyOf(preset)].Doors.Length, f.Doors.Count);
        foreach (var d in f.Doors)
        {
            Assert.True(d.Width > 0.5f && d.Top > d.Bottom + 0.6f);
            Assert.InRange(MathF.Abs(d.HingeX), fit.Width / 2f - 0.05f, fit.Width / 2f);
        }
    }

    [Theory, MemberData(nameof(AllBuiltBodies))]
    public void Shoulder_and_belt_vertices_carry_split_normals(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
        var m = body.Mesh;
        float across = fit.Width / outline.Width;
        float z = MeasuredBody.ZOf(outline, fit, 0f);
        var right = MeasuredBody.RightHalf(outline, 0f, z, fit, across);
        var normals = WorldPicture.Flat.CornerNormals(m);
        // The station at s=0 is always one of the loft's stations whichever body is worn.
        foreach (int j in new[] { 3, 5 })
            foreach (int side in new[] { 1, -1 })
            {
                var expected = new Vector3(side * right[j].X, right[j].Y, z);
                var ids = Enumerable.Range(0, m.Vertices.Length)
                                    .Where(i => (m.Vertices[i] - expected).LengthSquared() < 1e-8f).ToList();
                Assert.True(ids.Count >= 2, $"{preset}/{choice}: the {j} point at s=0 is not duplicated");
                var ns = new List<Vector3>();
                for (int t = 0; t < m.TriangleCount; t++)
                    for (int k = 0; k < 3; k++)
                        if (ids.Contains(m.Indices[t * 3 + k])) ns.Add(normals[t * 3 + k]);
                float most = 0f;
                foreach (var a in ns)
                    foreach (var b in ns)
                        most = MathF.Max(most, 1f - Vector3.Dot(a, b));
                Assert.True(most > 1e-5f, $"{preset}/{choice}: the {j} point's normals are not split ({most:E1})");
            }
    }

    [Theory, MemberData(nameof(AllBuiltBodies))]
    public void Frit_bands_lie_on_the_glass_of_1990s_bodies(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        var frits = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.FritBand).ToList();
        if (outline.Year < 1990)
        {
            Assert.Empty(frits);
            return;
        }
        Assert.NotEmpty(frits);
        var m = body.Mesh;
        var glass = Enumerable.Range(0, m.TriangleCount)
                              .Where(t => m.TriangleSurface[t] == (byte)MeasuredBody.Slot.Glass)
                              .Select(t => (A: m.Vertices[m.Indices[t * 3]], B: m.Vertices[m.Indices[t * 3 + 1]], C: m.Vertices[m.Indices[t * 3 + 2]]))
                              .ToList();
        Assert.NotEmpty(glass);
        foreach (var piece in frits)
            foreach (var v in piece.Shape.Vertices)
            {
                float best = float.MaxValue;
                foreach (var (a, b, c) in glass)
                    best = MathF.Min(best, PointTriangleDistance(v, a, b, c));
                Assert.True(best < 0.006f, $"{preset}/{choice}: a frit vertex at {v} is {best * 1000f:F1} mm off the glass");
            }
    }

    private static float PointTriangleDistance(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var ab = b - a; var ac = c - a; var ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f) return (p - a).Length();
        var bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) return (p - b).Length();
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f) return (p - (a + ab * (d1 / (d1 - d3)))).Length();
        var cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) return (p - c).Length();
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f) return (p - (a + ac * (d2 / (d2 - d6)))).Length();
        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
            return (p - (b + (c - b) * ((d4 - d3) / (d4 - d3 + d5 - d6)))).Length();
        float denom = 1f / (va + vb + vc);
        return (p - (a + ab * (vb * denom) + ac * (vc * denom))).Length();
    }

    [Theory, MemberData(nameof(AllBuiltBodies))]
    public void Lamp_openings_are_cut_in_the_end_caps_and_no_lamp_box_stands_out(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
        var faces = MeasuredBody.LampFaces(outline, fit);
        var m = body.Mesh;
        float half = fit.Length / 2f;
        // No lamp slot is drawn as a box in the body: the ends' caps are cut at each lamp face.
        Assert.DoesNotContain(m.TriangleSurface, s => s is (byte)MeasuredBody.Slot.HeadLamp or (byte)MeasuredBody.Slot.TailLamp
                                                          or (byte)MeasuredBody.Slot.Indicator);
        var capTris = Enumerable.Range(0, m.TriangleCount)
                                .Where(t => m.TriangleSurface[t] == (byte)MeasuredBody.Slot.Panel)
                                .Select(t => new
                                {
                                    A = m.Vertices[m.Indices[t * 3]], B = m.Vertices[m.Indices[t * 3 + 1]], C = m.Vertices[m.Indices[t * 3 + 2]],
                                })
                                .Where(t => MathF.Abs(MathF.Abs(t.A.Z) - half) < 1e-4f && MathF.Abs(MathF.Abs(t.B.Z) - half) < 1e-4f
                                            && MathF.Abs(MathF.Abs(t.C.Z) - half) < 1e-4f)
                                .ToList();
        Assert.NotEmpty(capTris);
        foreach (var face in faces)
        {
            var c = new Vector2((face.X0 + face.X1) * 0.5f, (face.Y0 + face.Y1) * 0.5f);
            bool inFace(Vector3 v) => (face.Front ? v.Z > 0f : v.Z < 0f) && v.X >= face.X0 - 1e-4f && v.X <= face.X1 + 1e-4f
                                      && v.Y >= face.Y0 - 1e-4f && v.Y <= face.Y1 + 1e-4f;
            Assert.DoesNotContain(capTris, t =>
            {
                var q = (t.A + t.B + t.C) / 3f;
                return inFace(q);
            });
            // And the lens over that opening is behind the end surface.
            var lens = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.LampLens && p.Slot == face.Slot).ToList();
            Assert.NotEmpty(lens);
            Assert.Contains(lens, l =>
            {
                var avg = l.Shape.Vertices.Aggregate(Vector3.Zero, (s, v) => s + v) / l.Shape.Vertices.Length;
                return (face.Front ? avg.Z > 0f : avg.Z < 0f) && avg.X * face.Side > 0f
                       && MathF.Abs(avg.X - c.X) < 0.03f && MathF.Abs(avg.Y - c.Y) < 0.03f
                       && l.Shape.Vertices.All(v => MathF.Abs(v.Z) < half - 0.003f);
            });
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_outside_face_has_an_inside_but_the_glass(string preset)
    {
        // The body is a shell seen into through its glass: every face of the loft and its ends that is not glass has
        // the same triangle the other way round, in the interior's slot, so nothing beyond shows through it.
        var (body, _) = Build(preset);
        var m = body.Mesh;
        string Key(int t, bool reversed)
        {
            var v = new[] { m.Indices[t * 3], m.Indices[t * 3 + 1], m.Indices[t * 3 + 2] }.Select(i => m.Vertices[i]).ToArray();
            if (reversed) (v[1], v[2]) = (v[2], v[1]);
            // The same triangle from any of its corners.
            int first = Enumerable.Range(0, 3).OrderBy(k => (v[k].X, v[k].Y, v[k].Z)).First();
            return string.Join(";", Enumerable.Range(0, 3).Select(k => v[(first + k) % 3]));
        }
        var inside = Enumerable.Range(0, m.TriangleCount).Where(t => m.TriangleSurface[t] == (byte)MeasuredBody.Slot.Interior)
                               .Select(t => Key(t, reversed: true)).ToHashSet();
        var bare = Enumerable.Range(0, m.TriangleCount)
                             .Where(t => !IsFitting(m.TriangleSurface[t]) && m.TriangleSurface[t] != (byte)MeasuredBody.Slot.Glass
                                         && !inside.Contains(Key(t, reversed: false)))
                             .ToList();
        Assert.True(bare.Count == 0, $"{bare.Count} faces have no inside, the first in slot {(bare.Count > 0 ? (MeasuredBody.Slot)m.TriangleSurface[bare[0]] : default)}");
    }

    [Fact]
    public void The_coupes_head_lamps_show_only_while_lit()
    {
        var (body, _) = Build("charger440");
        Assert.All(body.Fittings.Lamps.Where(l => l.Kind == CarFittings.LampKind.Head), l => Assert.True(l.Hidden));
        int Heads(bool lit)
        {
            var parts = new List<Part>();
            CarLights.Faces(body.Fittings, new CarLights.State(lit, false, false, null), 0, parts);
            var headKeys = body.Fittings.Lamps.Select((l, i) => (l, i))
                                   .Where(x => x.l.Kind == CarFittings.LampKind.Head).Select(x => x.i).ToHashSet();
            return parts.Count(p => headKeys.Contains(p.Key));
        }
        Assert.Equal(2, Heads(true));
        Assert.Equal(0, Heads(false));
        // No lamp box or lens is built where they hide: the grille is all that is there.
        Assert.DoesNotContain(body.Mesh.TriangleSurface, t => t == (byte)MeasuredBody.Slot.HeadLamp);
        Assert.DoesNotContain(body.PartPieces, p => p.Kind == BodyParts.Kind.LampLens && p.Slot == MeasuredBody.Slot.HeadLamp);
    }

    [Fact]
    public void The_makes_table_has_the_17_names_of_the_plan_with_their_groups_and_habits()
    {
        string[] expected =
        {
            "Hartwell", "Larkspur", "Brightwater", "Ironhawk", "Hellbender", "Stormcrow", "Ashcombe",
            "Kingsmere", "Whitlock", "Anvil", "Bulwark", "Ridgeback", "Kazeno", "Hoshida", "Aozora",
            "Lindholm", "Valtora",
        };
        Assert.Equal(expected.Order(), MeasuredBody.Makes.Keys.Order());
        var patterns = new HashSet<MeasuredBody.GrillePattern>();
        var marks = new HashSet<string>();
        foreach (var make in MeasuredBody.Makes.Values)
        {
            Assert.Equal("Openfield Motors", make.Group);
            Assert.NotEmpty(make.Classes);
            Assert.True(make.From < make.To, $"{make.Name} sells for no years");
            Assert.InRange(make.GrilleBars, 1, 20);
            Assert.InRange(make.GrilleDepth, 0.004f, 0.040f);
            Assert.Contains(make.Surround, new[] { "chrome", "black", "body" });
            foreach (string trim in new[] { make.Trim1980s, make.Trim1990s })
                Assert.Contains(trim, new[] { "chrome", "black" });
            foreach (string bumper in new[] { make.Bumper1980s, make.Bumper1990s })
                Assert.Contains(bumper, new[] { "chrome", "black", "body" });
            Assert.False(string.IsNullOrWhiteSpace(make.Emblem));
            Assert.True(marks.Add(make.Emblem), $"{make.Name} repeats emblem {make.Emblem}");
            Assert.True(MeasuredBody.PaintTable.ContainsKey(make.Enamel), $"{make.Name} enamel {make.Enamel} is not a paint");
            Assert.True(MeasuredBody.PaintTable[make.Enamel].Roughness <= 0.25f, $"{make.Enamel} is not a gloss enamel");
            patterns.Add(make.Grille);
        }
        Assert.Equal(Enum.GetValues<MeasuredBody.GrillePattern>().Order(), patterns.Order());
        // The three luxury makes keep chrome in both eras and stand a bonnet ornament; no other make does.
        string[] luxury = { "Ashcombe", "Kingsmere", "Whitlock" };
        foreach (var make in MeasuredBody.Makes.Values)
        {
            bool isLuxury = luxury.Contains(make.Name);
            Assert.Equal(isLuxury, make.Ornament);
            if (!isLuxury) continue;
            Assert.Equal("chrome", make.Trim1980s);
            Assert.Equal("chrome", make.Trim1990s);
            Assert.Equal("chrome", make.Bumper1980s);
            Assert.Equal("chrome", make.Bumper1990s);
        }
    }

    [Fact]
    public void The_makes_build_the_classes_the_plan_gives_them_and_every_body_class_is_covered()
    {
        string[] everyday = { "Hartwell", "Larkspur", "Brightwater" };
        string[] muscle = { "Ironhawk", "Hellbender", "Stormcrow" };
        string[] luxury = { "Ashcombe", "Kingsmere", "Whitlock" };
        string[] trucks = { "Anvil", "Bulwark", "Ridgeback" };
        string[] imports = { "Kazeno", "Hoshida", "Aozora", "Lindholm", "Valtora" };
        string[] classes = MeasuredBody.Bodies.Values.Select(b => b.Class).Distinct().Order().ToArray();
        foreach (var b in MeasuredBody.Bodies)
            Assert.Contains(b.Value.Class, classes);
        foreach (string name in everyday)
            foreach (string cls in new[] { "saloon", "hatch", "estate", "minivan", "compact" })
                Assert.True(MeasuredBody.Makes[name].Builds(cls), $"{name} does not build {cls}");
        foreach (string name in muscle)
            foreach (string cls in new[] { "coupe", "coupe1969" })
                Assert.True(MeasuredBody.Makes[name].Builds(cls), $"{name} does not build {cls}");
        foreach (string name in luxury)
            foreach (string cls in new[] { "landau", "saloon" })
                Assert.True(MeasuredBody.Makes[name].Builds(cls), $"{name} does not build {cls}");
        foreach (string name in trucks)
            foreach (string cls in new[] { "pickup", "van" })
                Assert.True(MeasuredBody.Makes[name].Builds(cls), $"{name} does not build {cls}");
        foreach (string name in imports)
            foreach (string cls in new[] { "hatch", "compact", "saloon", "coupe", "estate" })
                Assert.True(MeasuredBody.Makes[name].Builds(cls), $"{name} does not build {cls}");
        // Every built body class has at least one make that builds it and sells in the body's year.
        foreach (var body in MeasuredBody.Bodies.Values)
            Assert.Contains(MeasuredBody.Makes.Values, m => m.Builds(body.Class) && m.Sells(body.Year));
    }

    [Fact]
    public void The_police_fleet_make_is_named_in_data_and_builds_saloons_in_its_years()
    {
        var make = MeasuredBody.Makes[MeasuredBody.PoliceMake];
        Assert.Equal("Openfield Motors", make.Group);
        Assert.True(make.Builds("saloon"));
        Assert.True(make.Sells(1986));
        Assert.True(make.Sells(2011));
        Assert.True(MeasuredBody.IsPolicePreset("police_interceptor"));
        Assert.True(MeasuredBody.IsPolicePreset("police_v8"));
        Assert.False(MeasuredBody.IsPolicePreset("v6"));
    }

    [Theory, MemberData(nameof(AllBuiltBodies))]
    public void Every_built_body_takes_its_makes_enamel_on_the_badge_slot_and_no_livery_paints_it(string preset, string choice)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        string panel = MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel);
        string makeName = MeasuredBody.MakeFor(preset, choice, 0);
        var make = MeasuredBody.Makes[makeName];
        var body = MeasuredBody.For(preset, choice, fit, panel, makeName)!;
        uint badgeBit = 1u << (int)MeasuredBody.Slot.Badge;
        Assert.Equal("Metal", body.Materials[(int)MeasuredBody.Slot.Badge]);
        Assert.Equal(make.Enamel, CoatOf(body, MeasuredBody.Slot.Badge));
        var coat = Assert.Single(body.Coats, c => (c.Surfaces & badgeBit) != 0);
        Assert.Equal(make.Enamel, coat.Paint.Name);
        Assert.Equal(0u, body.PopularSlots & badgeBit);
    }

    [Fact]
    public void The_1995_coupes_pop_ups_stand_in_body_colour_pods_only_while_lit()
    {
        var (body, _) = Build("i4_sport_street", "coupe1995");
        var heads = body.Fittings.Lamps.Where(l => l.Kind == CarFittings.LampKind.Head).ToList();
        Assert.Equal(2, heads.Count);
        // The face stands clear of the closed cover, as the sheet's raised lamp does, a pod's height above the bonnet.
        Assert.All(heads, l => Assert.InRange(l.Raised, 0.04f, 0.12f));
        List<Part> Pods(bool lit)
        {
            var parts = new List<Part>();
            CarLights.Faces(body.Fittings, new CarLights.State(lit, false, false, null), 0, parts);
            return parts.Where(p => p.Kind == PartKind.Door).ToList();
        }
        Assert.Empty(Pods(false));
        var pods = Pods(true);
        Assert.Equal(2, pods.Count);
        foreach (var (pod, lamp) in pods.OrderBy(p => p.At.X).Zip(heads.OrderBy(l => l.At.X)))
        {
            // Its foot is in the bonnet, its head over the face, the face's back in its front, its length behind.
            float foot = pod.At.Y - pod.Size.Y / 2f;
            Assert.True(foot < lamp.At.Y - lamp.Height / 2f - lamp.Raised, $"pod foot {foot:F3} stands off the bonnet");
            Assert.True(pod.At.Y + pod.Size.Y / 2f > lamp.At.Y + lamp.Height / 2f);
            Assert.True(pod.At.Z + pod.Size.Z / 2f < lamp.At.Z + CarFittings.FaceDepth / 2f);
            Assert.True(pod.At.Z + pod.Size.Z / 2f > lamp.At.Z - CarFittings.FaceDepth / 2f);
            Assert.True(pod.Size.X > lamp.Width);
        }
        // The 1969 coupe's lamps hide behind its grille doors, not under a cover: no pod there.
        var (charger, _) = Build("charger440");
        Assert.All(charger.Fittings.Lamps, l => Assert.Equal(0f, l.Raised));
    }

    [Theory, MemberData(nameof(AllBuiltBodies))]
    public void Every_car_body_gets_seats_between_its_axles_and_the_bus_saloons_stay(string preset, string body)
    {
        var (built, fit) = Build(preset, body);
        var outline = MeasuredBody.Bodies[body];
        var cabin = built.PartPieces.Where(p => BodyParts.IsCabin(p.Kind)).ToList();
        if (outline.Class == "bus")
        {
            Assert.Empty(cabin);
            return;
        }
        Assert.Contains(cabin, p => p.Kind == BodyParts.Kind.SeatCushion);
        Assert.Contains(cabin, p => p.Kind == BodyParts.Kind.SeatBack);
        Assert.Contains(cabin, p => p.Kind == BodyParts.Kind.SeatRunner);
        Assert.Contains(cabin, p => p.Kind == BodyParts.Kind.Dashboard);
        Assert.Contains(cabin, p => p.Kind == BodyParts.Kind.CentreStack);
        Assert.Contains(cabin, p => p.Kind == BodyParts.Kind.Console);
        Assert.Contains(cabin, p => p.Kind == BodyParts.Kind.Vent);
        Assert.Contains(cabin, p => p.Kind == BodyParts.Kind.DoorCard);
        Assert.Contains(cabin, p => p.Kind == BodyParts.Kind.SteeringWheel);
        Assert.Contains(cabin, p => p.Kind == BodyParts.Kind.RearViewGlass);
        Assert.Contains(cabin, p => p.Kind == BodyParts.Kind.Carpet);
        Assert.Contains(cabin, p => p.Kind == BodyParts.Kind.Headliner);
        foreach (var p in cabin.Where(p => p.Kind is BodyParts.Kind.SeatCushion or BodyParts.Kind.SeatRunner))
            Assert.All(p.Shape.Vertices, v => Assert.InRange(v.Z, fit.Rear.Z, fit.Front.Z));
        uint cabinBits = (1u << (int)MeasuredBody.Slot.Seat) | (1u << (int)MeasuredBody.Slot.Dash)
                         | (1u << (int)MeasuredBody.Slot.Carpet) | (1u << (int)MeasuredBody.Slot.Headliner)
                         | (1u << (int)MeasuredBody.Slot.Wheel);
        Assert.Equal(0u, built.PopularSlots & cabinBits);
        foreach (var coat in built.Coats.Where(c => (c.Surfaces & cabinBits) != 0))
            Assert.NotNull(coat.Paint.Surface);
    }

    [Theory, MemberData(nameof(AllBuiltBodies))]
    public void Every_cabin_has_a_colour_keyed_textured_trim_no_livery_paints(string preset, string body)
    {
        var outline = MeasuredBody.Bodies[body];
        if (outline.Class == "bus") return;
        var (built, fit) = Build(preset, body);
        var slots = new[]
        {
            MeasuredBody.Slot.Seat, MeasuredBody.Slot.Dash, MeasuredBody.Slot.Carpet,
            MeasuredBody.Slot.Headliner, MeasuredBody.Slot.Wheel,
        };
        uint bits = 0;
        foreach (var slot in slots)
        {
            bits |= 1u << (int)slot;
            Assert.DoesNotContain(slot, MeasuredBody.LiverySlots);
        }
        Assert.Equal(0u, built.PopularSlots & bits);
        var trim = MeasuredBody.CabinTrimFor(preset, body, 0);
        Assert.NotEmpty(trim.Palette);
        var seenColours = new HashSet<Vector3>();
        foreach (var slot in slots)
        {
            var coat = Assert.Single(built.Coats, c => (c.Surfaces & (1u << (int)slot)) != 0);
            Assert.NotNull(coat.Paint.Surface);
            Assert.True(OpenFPS.Materials.SurfaceSets.TryGet(coat.Paint.Surface!, out _),
                        $"{preset}/{body}: {slot} coat names surface {coat.Paint.Surface} with no texture set");
            Assert.Equal(trim.Colour, coat.Paint.Color);
            Assert.Equal(coat.Paint.Surface, built.Materials[(int)slot]);
            seenColours.Add(coat.Paint.Color);
        }
        Assert.Single(seenColours);

        var geometry = MeasuredBody.GeometryFor(preset, body, fit, MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel), built.Make);
        Assert.NotNull(geometry);
        var first = MeasuredBody.WithCabinTrim(geometry, preset, body, 12345);
        var again = MeasuredBody.WithCabinTrim(geometry, preset, body, 12345);
        Assert.Same(geometry.Mesh, first.Mesh);
        Assert.Same(geometry.Mesh, again.Mesh);
        Assert.Equal(MeasuredBody.CabinTrimFor(preset, body, 12345).Palette,
                     MeasuredBody.CabinTrimFor(preset, body, 12345).Palette);
        Assert.Equal(first.Coats.Select(c => c.Paint), again.Coats.Select(c => c.Paint));
        Assert.All(first.Coats.Where(c => (c.Surfaces & bits) != 0), c => Assert.Equal(
            MeasuredBody.CabinTrimFor(preset, body, 12345).Colour, c.Paint.Color));
    }

    [Fact]
    public void Trim_uses_period_colours_by_era_and_class_and_luxury_leans_to_leather_and_light_colours()
    {
        var table = MeasuredBody.TrimTable;
        Assert.Contains("order guides", table.About);
        Assert.Contains("Physically Based", table.About);
        Assert.Equal(new[] { "black", "blue", "burgundy", "grey", "tan" }, table.Colours.Keys.Order().ToArray());
        Assert.All(table.Finishes.Values, f =>
        {
            Assert.True(OpenFPS.Materials.SurfaceSets.TryGet(f.Surface, out _));
            Assert.NotEmpty(f.About);
        });
        foreach (var body in MeasuredBody.Bodies.Keys)
        {
            var spec = MeasuredBody.CabinOf(body);
            if (spec == null) continue;
            for (int id = 0; id < 20; id++)
            {
                var trim = MeasuredBody.CabinTrimFor("v6", body, id);
                string expectedSeat = spec.Upholstery switch
                {
                    "fabric" => "fabric", "vinyl" => "vinyl", "leather" => "leather",
                    "choice" => spec.Name == "police" ? "vinyl" : "fabric", _ => "fabric",
                };
                Assert.Equal(expectedSeat, trim.SeatFinish);
                Assert.Equal(spec.WheelFinish == "leather" ? "rimLeather" : "rimPlastic", trim.WheelFinish);
                Assert.Equal(trim.Palette, MeasuredBody.CabinTrimFor("v6", body, id).Palette);
                Assert.Contains(trim.Palette, new[] { "grey", "blue", "tan", "burgundy", "black" });
            }
        }
        int Count(string body, int n, Func<MeasuredBody.CabinTrim, bool> test)
            => Enumerable.Range(1, n).Count(id => test(MeasuredBody.CabinTrimFor("v6", body, id)));
        Assert.Equal(400, Count("landau1984", 400, t => t.SeatFinish == "leather"));
        Assert.True(Count("landau1984", 400, t => t.Palette is "tan" or "grey") > 210);
        Assert.Equal(400, Count("supercar", 400, t => t.SeatFinish == "leather"));
        Assert.True(Count("police1986", 400, t => t.SeatFinish == "vinyl") == 400);
        Assert.True(Count("police1986", 400, t => t.Palette is "grey" or "blue") > 240);
        Assert.Equal(400, Count("van", 400, t => t.SeatFinish == "vinyl"));
        // An id gets the same trim on a repeat lookup, and across different ids the five period palettes all appear.
        var palettes = Enumerable.Range(1, 500).Select(id => MeasuredBody.CabinTrimFor("v6", "saloon1984", id).Palette).ToHashSet();
        Assert.Equal(new[] { "black", "blue", "burgundy", "grey", "tan" }, palettes.Order().ToArray());
        int some = 42;
        var one = MeasuredBody.CabinTrimFor("v6", "saloon1984", some);
        var two = MeasuredBody.CabinTrimFor("v6", "saloon1984", some);
        Assert.Equal(one.Palette, two.Palette);
        Assert.Equal(one.Colour, two.Colour);
        Assert.Equal(one.Coats.Select(c => c.Paint), two.Coats.Select(c => c.Paint));
        Assert.Equal(one.Colour, one.Coats[0].Paint.Color);
        Assert.All(one.Coats, c => Assert.Equal(one.Colour, c.Paint.Color));
    }

    [Fact]
    public void The_cabins_table_has_the_twelve_classes_of_the_fleet_plan()
    {
        string[] expected =
        {
            "saloon", "hatch", "estate", "coupe", "compact", "pickup", "van", "minivan", "luxury", "sports",
            "coupe1969", "police",
        };
        Assert.Equal(expected.OrderBy(n => n), MeasuredBody.Cabins.Keys.OrderBy(n => n));
        foreach (var (name, cabin) in MeasuredBody.Cabins)
        {
            Assert.Equal(name, cabin.Name);
            Assert.False(string.IsNullOrWhiteSpace(cabin.About));
            Assert.True(cabin.Sources.Count >= 2, $"{name} has {cabin.Sources.Count} sources");
            Assert.Contains(cabin.Sources, s => s.Contains("SAE J1100", StringComparison.Ordinal));
            Assert.Contains(cabin.Sources, s => s.Contains("published", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(cabin.Sources, s => s.Contains("ESTIMATE", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void The_tractor_figures_are_in_data_and_in_the_profile()
    {
        var o = MeasuredBody.Bodies["tractor"];
        Assert.Equal("truck", o.Class);
        Assert.InRange(o.Year, 1980, 1989);
        Assert.Equal(8.5f, o.FrontTip - o.RearTip, 3);
        Assert.Equal(2.5f, o.Width, 3);
        Assert.Equal(2.85f, o.Height, 3);
        Assert.Equal(7.148f, o.Wheelbase, 3);
        Assert.Equal(2.85f, MeasuredBody.At(o.Top, 3.374f), 3);
        Assert.Equal(2.85f, MeasuredBody.At(o.Top, 4.898f), 3);
        Assert.Equal(1.82f, MeasuredBody.At(o.Top, 7.148f), 3);
        Assert.Equal(6.298f, o.Windscreen.Y, 3);
        Assert.True(MeasuredBody.Makes["Anvil"].Builds("truck"));
    }

    [Fact]
    public void Every_car_body_and_each_bare_import_has_a_cabin_class()
    {
        foreach (var (body, outline) in MeasuredBody.Bodies)
        {
            if (outline.Class is "bus" or "truck")
            {
                Assert.False(MeasuredBody.CabinOfBodies.ContainsKey(body), $"{body}: a bus or the tractor keeps no cabin class yet");
                continue;
            }
            Assert.True(MeasuredBody.CabinOfBodies.TryGetValue(body, out var name), $"{body} has no cabin class");
            Assert.True(MeasuredBody.Cabins.ContainsKey(name), $"{body} names unknown cabin {name}");
        }
        Assert.All(MeasuredBody.CabinOfBodies, pair => Assert.True(MeasuredBody.Bodies.ContainsKey(pair.Key), pair.Key));
        string[] withOwnInterior = { "hellcat_saloon", "cadillac_saloon", "ram_van" };
        string[] needCabin =
        {
            "sports_coupe", "civic_hatch", "corolla_saloon", "golf_hatch", "golf_estate", "tacoma_pickup",
            "mustang_coupe", "r8_supercar", "ae86_hatch",
        };
        Assert.Equal(needCabin.OrderBy(n => n), MeasuredBody.CabinOfImported.Keys.OrderBy(n => n));
        foreach (var name in withOwnInterior)
        {
            Assert.True(MeasuredBody.CabinOfImported.ContainsKey(name) == false, $"{name} keeps its own interior");
            Assert.True(MeasuredBody.Bodies.ContainsKey(name) == false);
        }
        foreach (var (name, imported) in MeasuredBody.CabinOfImported)
        {
            Assert.True(MeasuredBody.Cabins.ContainsKey(imported.Cabin), $"{name} names unknown cabin {imported.Cabin}");
            Assert.InRange(imported.Year, 1960, 2030);
            Assert.Equal(name == "ae86_hatch", imported.Rhd);
        }
    }

    [Fact]
    public void Cabin_figures_sit_in_ranges_for_a_car_of_this_era()
    {
        foreach (var (name, cabin) in MeasuredBody.Cabins)
        {
            foreach (var (rowName, row) in new[] { ("front", cabin.Front), ("rear", cabin.Rear) })
            {
                if (row is null) continue;
                Assert.Contains(row.Kind, new[] { "bench", "bucket" });
                if (row.Kind1990s != null) Assert.Contains(row.Kind1990s, new[] { "bench", "bucket" });
                Assert.InRange(row.HPoint, 0.20f, 0.55f);
                Assert.InRange(row.BehindWindscreen, 0.40f, 2.20f);
                Assert.InRange(row.Width, 0.40f, 1.70f);
                if (row.Width1990s is { } width1990s) Assert.InRange(width1990s, 0.40f, 1.70f);
                Assert.True(row.Kind == "bucket" ? row.Width <= 0.70f : row.Width >= 0.90f,
                            $"{name} {rowName} {row.Kind} width {row.Width}");
                if (row.Kind1990s == "bucket" && row.Width1990s is { } wb) Assert.True(wb <= 0.70f);
                if (row.Kind1990s == "bench" && row.Width1990s is { } wc) Assert.True(wc >= 0.90f);
                Assert.InRange(row.CushionLength, 0.35f, 0.65f);
                Assert.InRange(row.CushionThickness, 0.08f, 0.20f);
                Assert.InRange(row.BackHeight, 0.40f, 0.75f);
                Assert.InRange(row.BackThickness, 0.08f, 0.20f);
            }
            if (cabin.Rear != null)
                Assert.True(cabin.Rear.BehindWindscreen - cabin.Front.BehindWindscreen >= 0.55f,
                            $"{name}: rows overlap in plan");
            Assert.InRange(cabin.DashTop, 0.45f, 0.95f);
            Assert.InRange(cabin.DashDepth, 0.20f, 0.55f);
            Assert.InRange(cabin.Wheel.Diameter, 0.30f, 0.45f);
            Assert.InRange(cabin.Wheel.Rake, 5f, 45f);
            Assert.InRange(cabin.Wheel.Centre.X, -0.50f, -0.25f);
            Assert.InRange(cabin.Wheel.Centre.Y, 0.45f, 0.85f);
            Assert.InRange(cabin.Wheel.Centre.Z, 0.25f, 0.55f);
            Assert.InRange(cabin.Wheel.Spokes, 2, 4);
            if (cabin.Wheel.Spokes1990s is { } s90) Assert.InRange(s90, 2, 4);
            Assert.InRange(cabin.Mirror.Width, 0.15f, 0.30f);
            Assert.InRange(cabin.Mirror.Height, 0.035f, 0.09f);
            Assert.InRange(cabin.Mirror.Drop, 0.03f, 0.30f);
            if (cabin.Mirror.Width1990s is { } mw) Assert.InRange(mw, 0.15f, 0.30f);
            if (cabin.Mirror.Height1990s is { } mh) Assert.InRange(mh, 0.035f, 0.09f);
            Assert.Contains(cabin.Shifter, new[] { "column", "floor" });
            if (cabin.Shifter1990s != null) Assert.Contains(cabin.Shifter1990s, new[] { "column", "floor" });
            Assert.Contains(cabin.Upholstery, new[] { "fabric", "vinyl", "leather", "choice" });
            Assert.Contains(cabin.WheelFinish, new[] { "plastic", "leather" });
        }
        string[] oneRow = { "pickup", "van", "sports" };
        foreach (var name in oneRow) Assert.Null(MeasuredBody.Cabins[name].Rear);
        foreach (var (name, cabin) in MeasuredBody.Cabins)
            Assert.Equal(!oneRow.Contains(name), cabin.Rear != null);
        // Era habits visible in the data: bench saloon in the 1980s, buckets by the 1990s.
        var saloon = MeasuredBody.Cabins["saloon"];
        Assert.Equal("bench", saloon.Front.KindFor(1984));
        Assert.Equal("bucket", saloon.Front.KindFor(1995));
        Assert.Equal("column", saloon.ShifterFor(1984));
        Assert.Equal("floor", saloon.ShifterFor(1995));
    }

    private static string CoatOf(MeasuredBody.Built body, MeasuredBody.Slot slot)
        => body.Coats.First(c => (c.Surfaces & (1u << (int)slot)) != 0).Paint.Name;
}
