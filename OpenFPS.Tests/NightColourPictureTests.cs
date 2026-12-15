using System.Numerics;
using OpenFPS.Astronomy;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using GShapes = OpenFPS.Graphics.Shapes;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>Grey cards under one street lamp and by day: what the displayed colour of a neutral surface is.</summary>
public class NightColourPictureTests
{
    private readonly ITestOutputHelper _out;
    public NightColourPictureTests(ITestOutputHelper output) => _out = output;

    private static Vector3 At(byte[] rgba, int w, int x, int y)
    {
        int s = (y * w + x) * 4;
        return new Vector3(rgba[s], rgba[s + 1], rgba[s + 2]);
    }

    /// <summary>Two grey cards (0.18 and 0.8) under one main-street lamp at <paramref name="hour"/>.</summary>
    internal static float Cards(float hour, bool lamp, string keep, out byte[] picture)
    {
        const int W = 960, H = 600;
        var ground = (At: new Vector3(0f, -0.05f, 0f), Size: new Vector3(80f, 0.1f, 80f));
        var pole = new Vector3(0.18f, Lamps.MainStreet.MountingMetres, 0.18f);
        var field = LampField.From(lamp ? new[]
        {
            new LampField.Fixture(1, Lamps.MainStreet.PrefabId, new Vector3(-3f, pole.Y / 2, 0f),
                                  Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), pole),
        } : Array.Empty<LampField.Fixture>());
        var world = new TriangleWorldBuilder(250f).Build(new[] { new SolidSpec(1, ground.At, Quaternion.Identity, ground.Size,
            EntityGeometry.SurfaceOf("Concrete", ground.Size, 0, 0, false, 0, 0, false, false, false)) }, Array.Empty<SolidSpec>());
        Vector3 eye = new(-3f, 4.5f, -3.5f);
        Vector3 under = new(-3f, 0f, 1f);
        float ev = 0f;
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            var light = ClientGraphicsSystem.LightAt(hour, 80);
            ev = ClientGraphicsSystem.Build(scene, light, world, eye, field, hour);
            var (p, n, i) = GShapes.Box(ground.Size);
            scene.Place(scene.Mesh(p, n, i, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.9f, metallic: 0f),
                        ground.At, Quaternion.Identity);
            var (cp, cn, ci) = GShapes.Box(new Vector3(1.2f, 0.02f, 1.2f));
            scene.Place(scene.Mesh(cp, cn, ci, baseColor: new Vector3(0.18f), roughness: 0.9f, metallic: 0f), under + new Vector3(-0.8f, 0.01f, 0f), Quaternion.Identity);
            scene.Place(scene.Mesh(cp, cn, ci, baseColor: new Vector3(0.8f), roughness: 0.9f, metallic: 0f), under + new Vector3(0.8f, 0.01f, 0f), Quaternion.Identity);
            scene.Camera(eye, under);
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep(keep, rgba!, W, H);
        picture = rgba!;
        return ev;
    }

    private static Vector3 Mean(byte[] rgba, int cx, int cy)
    {
        var sum = Vector3.Zero;
        for (int y = cy - 6; y <= cy + 6; y++) for (int x = cx - 6; x <= cx + 6; x++) sum += At(rgba, 960, x, y);
        return sum / 169f;
    }

    /// <summary>
    /// A grey card under a 4000 K lantern at night is drawn close to grey, not peach (the white balance); by day, and at night
    /// with no lamp, nothing changes. Before the balance the card read (190, 154, 117): blue a little over half the red.
    /// </summary>
    [GraphicsFact]
    public void Grey_cards_are_grey_under_the_lantern_and_the_day_is_unchanged()
    {
        bool restore = WhiteBalance.Enabled;
        try
        {
            var seen = new Dictionary<(bool On, float Hour, bool Lamp), (Vector3 Dark, Vector3 Pale)>();
            foreach (var on in new[] { false, true })
            {
                WhiteBalance.Enabled = on;
                foreach (var (hour, lamp) in new[] { (23f, true), (12f, false), (23f, false) })
                {
                    float ev = Cards(hour, lamp, $"cards-{hour}-{lamp}-{(on ? "after" : "before")}", out var rgba);
                    var (dark, pale) = (Mean(rgba, 330, 400), Mean(rgba, 630, 400));
                    seen[(on, hour, lamp)] = (dark, pale);
                    _out.WriteLine($"balance {on} hour {hour} lamp {lamp} ev {ev:F2}: card 0.18 {dark}  card 0.8 {pale}  ground {Mean(rgba, 480, 80)}");
                }
            }
            var before = seen[(false, 23f, true)].Pale;
            var after = seen[(true, 23f, true)].Pale;
            Assert.True(before.Z / before.X < 0.7f, $"the unbalanced lantern card should be peach: {before}");
            Assert.True(after.Z / after.X > 0.85f, $"the balanced lantern card should be near grey: {after}");
            foreach (var (hour, lamp) in new[] { (12f, false), (23f, false) })
            {
                var (a0, b0) = (seen[(false, hour, lamp)], seen[(true, hour, lamp)]);
                Assert.True((a0.Pale - b0.Pale).Length() < 2f && (a0.Dark - b0.Dark).Length() < 2f,
                            $"hour {hour} without a lantern must not change: {a0.Pale} then {b0.Pale}");
            }
        }
        finally { WhiteBalance.Enabled = restore; }
    }

    private static SolidSpec Slab(int owner, Vector3 centre, Vector3 size, string material)
        => SolidSpec.OfShape(owner, centre, Quaternion.Identity, size,
                             new Surface(material, new Construction(Vector3.One, new WallBuild(0f, 0f, 0)),
                                         GeometryLayers.Physical | GeometryLayers.Acoustics, SurfaceFlags.None, 0f),
                             null, AcousticRegistry.IsGlass);

    /// <summary>
    /// A concrete parking deck open to the street, lit by parking panels (600 lm, 4000 K, 18 lux), seen from the road under a main
    /// street's lanterns (12-14: it read cream and peach). The still goes to the graphics out folder.
    /// </summary>
    [GraphicsFact]
    public void A_parking_deck_seen_from_the_street()
    {
        const int W = 960, H = 600;
        bool restore = WhiteBalance.Enabled;
        foreach (var on in new[] { false, true })
        {
            WhiteBalance.Enabled = on;
            var pole = new Vector3(0.18f, Lamps.MainStreet.MountingMetres, 0.18f);
            var field = LampField.From(new[]
            {
                new LampField.Fixture(1, Lamps.MainStreet.PrefabId, new Vector3(-12f, pole.Y / 2, -6f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), pole),
                new LampField.Fixture(2, Lamps.MainStreet.PrefabId, new Vector3(15f, pole.Y / 2, -6f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), pole),
                new LampField.Fixture(3, "lights_parking", new Vector3(0f, 1.5f, 14f), Quaternion.Identity, new Vector3(40f, 3f, 12f)),
            });
            var world = new TriangleWorldBuilder(250f).Build(new[]
            {
                Slab(1, new Vector3(0f, -0.05f, 0f), new Vector3(120f, 0.1f, 120f), "Concrete"),
                Slab(2, new Vector3(0f, 3.15f, 14f), new Vector3(40.6f, 0.3f, 12.6f), "Concrete"),
                Slab(3, new Vector3(0f, 1.5f, 20.15f), new Vector3(40.6f, 3f, 0.3f), "Concrete"),
                Slab(4, new Vector3(-20.15f, 1.5f, 14f), new Vector3(0.3f, 3f, 12.6f), "Concrete"),
                Slab(5, new Vector3(20.15f, 1.5f, 14f), new Vector3(0.3f, 3f, 12.6f), "Concrete"),
            }, Array.Empty<SolidSpec>());
            var eye = new Vector3(0f, 1.7f, -14f);
            var forward = Vector3.Normalize(new Vector3(0f, 0.9f, 14f) - eye);
            var picture = new WorldPicture { Runner = work => work() };
            float ev = 0f;
            byte[]? rgba = Renderer.Picture(W, H, scene =>
            {
                ev = ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(23f, 80), world, eye, field, 23f, forward: forward);
                picture.Update(scene, world, null, budgetMs: double.MaxValue);
                ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, forward));
            }, out string error);
            Assert.True(rgba != null, error);
            GraphicsForTests.Keep($"deck-from-street-{(on ? "after" : "before")}", rgba!, W, H);
            _out.WriteLine($"balance {on}: EV100 {ev:F2}; deck floor {Mean(rgba!, 480, 380)}, back wall {Mean(rgba!, 480, 250)}, street {Mean(rgba!, 480, 560)}");
        }
        WhiteBalance.Enabled = restore;
    }

    private static float Saturation(Vector3 c)
    {
        float max = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
        float min = MathF.Min(c.X, MathF.Min(c.Y, c.Z));
        return max > 0f ? (max - min) / max : 0f;
    }

    /// <summary>
    /// A lamp-lit green card and a dark green card in one moonlit view (docs/GRAPHICS.md, "Night colour, as built
    /// (2026-12-15)"): Filament's grading is looked up per pixel after exposure, so the dark card loses saturation
    /// while the lamp-lit one keeps most of its own. With the adaptation off both cards keep their colour.
    /// </summary>
    [GraphicsFact]
    public void A_lamp_lit_card_keeps_more_chroma_than_a_dark_card_in_moonlight()
    {
        const int W = 960, H = 600;
        var full = Moon.NextPhase(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), MoonPhase.Full);
        var light = ClientGraphicsSystem.LightAt(0f, full.DayOfYear);
        for (int h = 0; h < 24; h++)
        {
            var at = ClientGraphicsSystem.LightAt(h, full.DayOfYear);
            if (at.MoonIsTheLight && at.MoonTo.Y > light.MoonTo.Y) light = at;
        }
        Assert.True(light.MoonIsTheLight && light.MoonTo.Y > 0.2f, $"a high full moon lights the scene: {light}");
        var under = new Vector3(-3f, 0f, 1f);
        var eye = new Vector3(-3f, 4.5f, -3.5f);
        var forward = Vector3.Normalize(under - eye);
        var seen = new Dictionary<bool, byte[]>();
        bool restore = NightColour.Enabled;
        try
        {
            foreach (bool on in new[] { false, true })
            {
                NightColour.Enabled = on;
                byte[]? rgba = Renderer.Picture(W, H, scene =>
                {
                    ClientGraphicsSystem.Build(scene, light, world: null, eye: eye, forward: forward);
                    var (gp, gn, gi) = GShapes.Box(new Vector3(80f, 0.1f, 80f));
                    scene.Place(scene.Mesh(gp, gn, gi, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.9f, metallic: 0f),
                                new Vector3(0f, -0.05f, 0f), Quaternion.Identity);
                    var (cp, cn, ci) = GShapes.Box(new Vector3(1.2f, 0.02f, 1.2f));
                    var green = new Vector3(0.05f, 0.65f, 0.05f);
                    scene.Place(scene.Mesh(cp, cn, ci, baseColor: green, roughness: 0.9f, metallic: 0f), under + new Vector3(-0.8f, 0.01f, 0f), Quaternion.Identity);
                    scene.Place(scene.Mesh(cp, cn, ci, baseColor: green, roughness: 0.9f, metallic: 0f), under + new Vector3(0.8f, 0.01f, 0f), Quaternion.Identity);
                    // A white lamp 1 m above the left card only: the moon lights the rest of the view.
                    scene.Spot(0, under + new Vector3(-0.8f, 1.0f, 0f), new Vector3(0f, -1f, 0f), 8f, 0.5f, 0.8f, 4f, Vector3.One, shadows: false);
                    scene.Camera(eye, under);
                    scene.Glare(false);
                }, out string error);
                Assert.True(rgba != null, error);
                GraphicsForTests.Keep($"night-rods-{(on ? "on" : "off")}", rgba!, W, H);
                seen[on] = rgba!;
            }
        }
        finally { NightColour.Enabled = restore; }

        // The cards' middles in the 960x600 picture; first run on a card (2026-12-15): it had sampled the grey ground.
        var litOff = Saturation(Mean(seen[false], 410, 300));
        var darkOff = Saturation(Mean(seen[false], 548, 300));
        var litOn = Saturation(Mean(seen[true], 410, 300));
        var darkOn = Saturation(Mean(seen[true], 548, 300));
        float keptLit = litOn / MathF.Max(litOff, 1e-6f);
        float keptDark = darkOn / MathF.Max(darkOff, 1e-6f);
        _out.WriteLine($"saturation off lit {litOff:F3} dark {darkOff:F3}; on lit {litOn:F3} dark {darkOn:F3}; kept lit {keptLit:F3} dark {keptDark:F3}");
        Assert.True(keptLit > keptDark + 0.01f, $"the lamp-lit card keeps more chroma than the dark one: lit {keptLit:F3}, dark {keptDark:F3}");
        Assert.True(keptLit > 0.90f, $"the lamp-lit card keeps its colour: {keptLit:F3}");
        Assert.True(keptDark < 0.95f, $"the dark card loses its colour: {keptDark:F3}");
    }
}
