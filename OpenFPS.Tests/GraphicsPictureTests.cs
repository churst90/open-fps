using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using GShapes = OpenFPS.Graphics.Shapes;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// Filament for the few tests that draw pictures, or none. Opt-in, by OPENFPS_GRAPHICS_TESTS=1 (the library from
/// the nearest lib/ above the tests, built by tools/build-filament.sh and not in git) or =DIR (from DIR). Without
/// it (the CI runners until they have a software Vulkan) the tests are skipped. OPENFPS_GRAPHICS_OUT names a
/// folder to keep the pictures in.
/// </summary>
internal static class GraphicsForTests
{
    private static readonly Lazy<bool> Loaded = new(() =>
    {
        string? asked = System.Environment.GetEnvironmentVariable("OPENFPS_GRAPHICS_TESTS");
        if (string.IsNullOrEmpty(asked) || asked == "0") return false;
        string name = OpenFPS.Native.Filament.Filament.FileName;
        string? file = null;
        if (asked != "1") file = File.Exists(Path.Combine(asked, name)) ? Path.Combine(asked, name) : null;
        else
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null && file == null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "lib", name))) file = Path.Combine(dir.FullName, "lib", name);
        if (file == null) return false;
        System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(typeof(OpenFPS.Native.Filament.Filament).Assembly,
            (lib, _, _) => lib == "openfps_filament" ? System.Runtime.InteropServices.NativeLibrary.Load(file) : IntPtr.Zero);
        return true;
    });

    public static bool Available => Loaded.Value;

    /// <summary>Keeps a picture if OPENFPS_GRAPHICS_OUT is set.</summary>
    public static void Keep(string name, byte[] rgba, int width, int height)
    {
        string? folder = System.Environment.GetEnvironmentVariable("OPENFPS_GRAPHICS_OUT");
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder);
        Png.Save(Path.Combine(folder, name + ".png"), rgba, width, height);
    }
}

public sealed class GraphicsFactAttribute : FactAttribute
{
    public GraphicsFactAttribute()
    {
        if (!GraphicsForTests.Available)
            Skip = "Needs Filament: run on its own with OPENFPS_GRAPHICS_TESTS=1 (see GraphicsForTests).";
    }
}

public sealed class GraphicsTheoryAttribute : TheoryAttribute
{
    public GraphicsTheoryAttribute()
    {
        if (!GraphicsForTests.Available)
            Skip = "Needs Filament: run on its own with OPENFPS_GRAPHICS_TESTS=1 (see GraphicsForTests).";
    }
}

/// <summary>
/// The first pictures (docs/GRAPHICS.md, stage 0): a grey box on a grey ground under a noon sun and a blue sky,
/// drawn off screen. What can be said of it without an eye: the sky is where it should be and blue, the box is in
/// the middle and not the sky's colour, and its sunlit top is brighter than its shaded side.
/// </summary>
public class GraphicsPictureTests
{
    private const int W = 320, H = 240;

    private static byte[] DrawBox(int backend, float scale = 1f)
    {
        var picture = Renderer.Picture(W, H, scene => { Assert.True(scene.RenderScale(scale)); Spike.LitBox(scene); }, out string error, backend);
        Assert.True(picture != null, error);
        return picture!;
    }

    private static Vector3 At(byte[] rgba, int x, int y)
    {
        int i = (y * W + x) * 4;
        return new Vector3(rgba[i], rgba[i + 1], rgba[i + 2]);
    }

    [GraphicsFact]
    public void A_lit_box_under_a_blue_sky_in_Vulkan() => LitBox(OpenFPS.Native.Filament.Filament.BackendVulkan, "vulkan");

    [GraphicsFact]
    public void A_lit_box_under_a_blue_sky_in_OpenGL() => LitBox(OpenFPS.Native.Filament.Filament.BackendOpenGL, "opengl");

    /// <summary>Drawn at half the pixels each way and scaled up (/graphics scale 50), the same box fills the same
    /// picture: the scale changes the detail, not the framing.</summary>
    [GraphicsFact]
    public void A_lit_box_drawn_at_half_scale_fills_the_same_picture() => LitBox(OpenFPS.Native.Filament.Filament.BackendOpenGL, "opengl-half", 0.5f);

    private static void LitBox(int backend, string name, float scale = 1f)
    {
        byte[] rgba = DrawBox(backend, scale);
        GraphicsForTests.Keep("lit-box-" + name, rgba, W, H);

        Vector3 sky = At(rgba, W / 2, 4);
        Assert.True(sky.Z > sky.X + 20, $"the top of the picture is the sky and blue: {sky}");
        Vector3 middle = At(rgba, W / 2, H / 2);
        Assert.True(Vector3.Distance(middle, sky) > 40, $"the middle is the box, not the sky: {middle} against {sky}");
        // From the south-west the camera sees the box's top, its west face on the left and its south face on the
        // right. The sun is in the south-east: the top and the south face are lit, the west face is in shade.
        Vector3 top = At(rgba, 160, 103), west = At(rgba, 143, 125), south = At(rgba, 172, 128);
        Assert.True(Luma(top) > Luma(west) + 30, $"the sunlit top is brighter than the shaded west face: {top} against {west}");
        Assert.True(Luma(south) > Luma(west) + 30, $"the sunlit south face is brighter than the shaded west face: {south} against {west}");
    }

    private static float Luma(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;

    /// <summary>
    /// Stage 3 step 2 at noon: the clear sky's real cube map and the sun's light, a lawn and a grey card in full
    /// sun. The sky is blue (B &gt; G &gt; R) and the card is a sensible mid grey for a 0.5 albedo, not black or
    /// blown out.
    /// </summary>
    [GraphicsFact]
    public void The_noon_sky_is_blue_and_a_grey_card_in_the_sun_is_mid_grey()
    {
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(12f, 80));   // equinox noon
            var (gp, gn, gi) = GShapes.Box(new Vector3(40f, 0.1f, 40f));
            int ground = scene.Mesh(gp, gn, gi, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.9f, metallic: 0f);
            scene.Place(ground, new Vector3(0f, -0.05f, 0f), Quaternion.Identity);
            scene.Camera(new Vector3(0f, 1.7f, 0f), new Vector3(0f, 1.2f, 20f));
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep("stage3-noon-sky", rgba!, W, H);

        Vector3 sky = At(rgba!, W / 2, 6);
        Assert.True(sky.Z > sky.Y && sky.Y > sky.X, $"the noon sky is blue: {sky}");
        Vector3 card = At(rgba!, W / 2, H - 8);
        float luma = Luma(card);
        Assert.InRange(luma, 30f, 235f);
        Assert.True(MathF.Abs(card.X - card.Z) < 25f, $"the grey card is grey: {card}");
    }

    /// <summary>
    /// Stage 3 step 4: an 0.18 card in full noon sun, exposed by the eye's incident meter (the clear sky's own
    /// light, not a camera's sunny-16 guess), comes out near the middle of the picture's range.
    /// </summary>
    [GraphicsFact]
    public void A_mid_grey_card_in_full_sun_is_exposed_near_mid_grey()
    {
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(12f, 80));
            var (cp, cn, ci) = GShapes.Box(new Vector3(4f, 3f, 0.05f));
            int card = scene.Mesh(cp, cn, ci, baseColor: new Vector3(0.18f, 0.18f, 0.18f), roughness: 0.9f, metallic: 0f);
            scene.Place(card, new Vector3(0f, 1.5f, 5f), Quaternion.Identity);
            scene.Camera(new Vector3(0f, 1.6f, 0f), new Vector3(0f, 1.5f, 5f));
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep("stage3-noon-grey-card", rgba!, W, H);

        Vector3 card = At(rgba!, W / 2, H / 2);
        float luma = Luma(card);
        Assert.InRange(luma, 80f, 180f);
        Assert.True(MathF.Abs(card.X - card.Z) < 30f, $"the card is neutral: {card}");
    }

    /// <summary>
    /// The local adaptation only lifts what is dark: at wide and odd sizes (the field target is a quarter of the
    /// picture and its rows run the other way under Vulkan) the open sky must come out no brighter than the same
    /// picture drawn without it. Once the field was read upside down and the street's reflection showed in the sky.
    /// </summary>
    [GraphicsTheory]
    [InlineData(2160, 900)]
    [InlineData(777, 501)]
    public void The_open_sky_is_not_brightened_by_local_adaptation_at_any_size(int w, int h)
    {
        byte[] Draw(bool local)
        {
            byte[]? rgba = Renderer.Picture((uint)w, (uint)h, scene =>
            {
                ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(12f, 80));
                scene.LocalAdaptation(local);
                var (cp, cn, ci) = GShapes.Box(new Vector3(6f, 3f, 0.05f));
                int wall = scene.Mesh(cp, cn, ci, baseColor: new Vector3(0.15f, 0.05f, 0.04f), roughness: 0.9f, metallic: 0f);
                scene.Place(wall, new Vector3(8f, 1.5f, 40f), Quaternion.Identity);
                var (gp, gn, gi) = GShapes.Box(new Vector3(400f, 0.05f, 400f));
                int ground = scene.Mesh(gp, gn, gi, baseColor: new Vector3(0.002f, 0.002f, 0.002f), roughness: 0.9f, metallic: 0f);
                scene.Place(ground, new Vector3(0f, -0.05f, 0f), Quaternion.Identity);
                scene.Camera(new Vector3(0f, 1.6f, 0f), new Vector3(0f, 1.6f, 40f));
            }, out string error);
            Assert.True(rgba != null, error);
            GraphicsForTests.Keep($"local-sky-{w}x{h}-{(local ? "on" : "off")}", rgba!, w, h);
            return rgba!;
        }
        byte[] on = Draw(true), off = Draw(false);
        float worst = 0f;
        for (int y = 0; y < h / 4; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                worst = MathF.Max(worst, Luma(new Vector3(on[i], on[i + 1], on[i + 2])) - Luma(new Vector3(off[i], off[i + 1], off[i + 2])));
            }
        Assert.True(worst < 12f, $"the open sky is up to {worst} levels brighter with local adaptation at {w}x{h}");
    }

    /// <summary>
    /// At the size and render scale the game runs at (2560x1600, three quarters drawn), a night view with the exposure
    /// set bright, a wall close to the eye, comes out with no more pixels at 245 or above with the local adaptation
    /// than without it. Cody's live client once showed such views blown to white; the lab never did, so this holds the
    /// pass to not adding white, whatever the exposure.
    /// </summary>
    [GraphicsTheory]
    [InlineData(2f)]
    [InlineData(9f)]
    public void A_night_wall_at_the_games_size_gains_no_white_from_local_adaptation(float ev100)
    {
        const int w = 2560, h = 1600;
        double White(bool local)
        {
            byte[]? rgba = Renderer.Picture(w, h, scene =>
            {
                ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(21f, 80));
                scene.RenderScale(0.75f);
                scene.ExposureEv100(ev100);
                scene.LocalAdaptation(local);
                var (cp, cn, ci) = GShapes.Box(new Vector3(30f, 6f, 0.2f));
                int wall = scene.Mesh(cp, cn, ci, baseColor: new Vector3(0.45f, 0.15f, 0.1f), roughness: 0.9f, metallic: 0f);
                scene.Place(wall, new Vector3(0f, 3f, 6f), Quaternion.Identity);
                var (gp, gn, gi) = GShapes.Box(new Vector3(400f, 0.05f, 400f));
                int ground = scene.Mesh(gp, gn, gi, baseColor: new Vector3(0.1f, 0.1f, 0.1f), roughness: 0.9f, metallic: 0f);
                scene.Place(ground, new Vector3(0f, -0.05f, 0f), Quaternion.Identity);
                scene.Camera(new Vector3(0f, 1.7f, 0f), new Vector3(0f, 1.7f, 6f));
            }, out string error);
            Assert.True(rgba != null, error);
            GraphicsForTests.Keep($"local-white-{ev100}-{(local ? "on" : "off")}", rgba!, w, h);
            int n = 0;
            for (int i = 0; i < w * h; i++)
                if (Math.Max(rgba![i * 4], Math.Max(rgba[i * 4 + 1], rgba[i * 4 + 2])) >= 245) n++;
            return 100.0 * n / (w * h);
        }
        double on = White(true), off = White(false);
        Assert.True(on <= off + 2.0, $"{on:F1} % of the pixels at 245 or above with local adaptation, {off:F1} % without, at EV100 {ev100}");
    }

    /// <summary>
    /// A saturated lamp in a dark surround keeps its hue under the local adaptation: the lift may not push the largest
    /// channel past white, or the red would clip while green and blue kept rising and the lamp went pink. Lamps that
    /// have reached the top are tested; a dimmer one is lifted whole in linear light and then paled by the tone curve's
    /// own approach to white, which is not the pass's doing.
    /// </summary>
    [GraphicsTheory]
    [InlineData(300f)]
    [InlineData(1000f)]
    [InlineData(3000f)]
    [InlineData(30000f)]
    public void A_red_lamp_in_the_dark_stays_red(float luminance)
    {
        Vector3 Lamp(bool local)
        {
            byte[]? rgba = Renderer.Picture(W, H, scene =>
            {
                ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(0f, 80));
                scene.LocalAdaptation(local);
                var (gp, gn, gi) = GShapes.Box(new Vector3(400f, 0.05f, 400f));
                int ground = scene.Mesh(gp, gn, gi, baseColor: new Vector3(0.02f, 0.02f, 0.02f), roughness: 0.9f, metallic: 0f);
                scene.Place(ground, new Vector3(0f, -0.05f, 0f), Quaternion.Identity);
                var (lp, ln, li) = GShapes.Box(new Vector3(0.3f, 0.12f, 0.02f));
                int lamp = scene.Mesh(lp, ln, li, baseColor: new Vector3(0.5f, 0.02f, 0.02f), roughness: 0.3f, metallic: 0f);
                scene.Lamp(lamp, new Vector3(0.5f, 0.02f, 0.02f), 0.3f, new Vector3(1f, 0.12f, 0.12f), luminance);
                scene.Place(lamp, new Vector3(0f, 0.8f, 6f), Quaternion.Identity);
                scene.Camera(new Vector3(0f, 0.8f, 0f), new Vector3(0f, 0.8f, 6f));
            }, out string error);
            Assert.True(rgba != null, error);
            GraphicsForTests.Keep($"red-lamp-{luminance:0}-{(local ? "on" : "off")}", rgba!, W, H);
            Vector3 best = default;
            for (int y = H / 2 - 20; y < H / 2 + 20; y++)
                for (int x = W / 2 - 20; x < W / 2 + 20; x++)
                {
                    Vector3 c = At(rgba!, x, y);
                    if (c.X - (c.Y + c.Z) / 2f > best.X - (best.Y + best.Z) / 2f) best = c;
                }
            return best;
        }
        Vector3 on = Lamp(true), off = Lamp(false);
        float whiteOn = (on.Y + on.Z) / (2f * on.X), whiteOff = (off.Y + off.Z) / (2f * off.X);
        Assert.True(whiteOn < whiteOff + 0.03f,
            $"the red lamp at {luminance} cd/m2 reads {on} with local adaptation and {off} without: it has gone pink");
    }

    /// <summary>
    /// Stage 3 step 5: the same room with and without its roof. With the roof on the sun's shadow and the zero sky
    /// view factor leave the inside darker than the open-topped room, where the sky and the sun reach it.
    /// </summary>
    [GraphicsFact]
    public void A_room_is_darker_with_its_roof_on()
    {
        byte[] open = RoomPicture(roof: false);
        byte[] covered = RoomPicture(roof: true);
        GraphicsForTests.Keep("stage3-room-with-roof", covered, W, H);
        GraphicsForTests.Keep("stage3-room-without-roof", open, W, H);
        Vector3 insideOpen = At(open, W / 2, H - 10);
        Vector3 insideCovered = At(covered, W / 2, H - 10);
        Assert.True(Luma(insideCovered) + 10 < Luma(insideOpen),
                    $"the roof leaves the floor darker: {insideCovered} against {insideOpen}");
    }

    /// <summary>
    /// Section 7.3: from inside a roofed room looking out of its door at a wall across the lawn. The far wall is lit by
    /// its own sky and the eye adapted to the doorway, where one factor measured at the eye left the whole view black;
    /// turned round by the door, the floor there is seen by the sky the door lets in. (The back of a room with no lamp
    /// stays dark: there is no light from one wall to another yet.)
    /// </summary>
    [GraphicsFact]
    public void The_outdoors_seen_from_a_doorway_is_lit_by_its_own_sky()
    {
        byte[] outward = DoorwayPicture(new Vector3(1f, 1.6f, 0f), Vector3.UnitX);
        byte[] inward = DoorwayPicture(new Vector3(3.5f, 1.6f, 0f), Vector3.Normalize(new Vector3(-1f, -0.6f, 0f)));
        GraphicsForTests.Keep("sky-map-looking-out", outward, W, H);
        GraphicsForTests.Keep("sky-map-looking-in", inward, W, H);
        Vector3 across = At(outward, W / 2, H / 2 - 10), floor = At(inward, W / 2, H - 10);
        Assert.True(Luma(across) > 40f, $"the wall across the lawn is lit: {across}");
        // 12-12: this card faces the sun with no meter behind it and ACES drew it 255/249/240 (luma 249.5, under the old
        // limit of 250 by half a level); PBR Neutral draws it 255/255/255. The check that it is lit by its own sky is the
        // one above; the colour of a sunlit card is not what this test is about.
        Assert.True(Luma(across) <= 255f, $"and drawn: {across}");
        Assert.True(Luma(floor) > 5f, $"the floor by the door is seen by the door's light: {floor}");
    }

    /// <summary>
    /// The client's order: surfaces drawn under the one open cell the graphics start with, frames still in flight, and
    /// then the eye's first sky map arriving, and a second. The surfaces take each in turn, and no frame reads the cell a
    /// map replaced. 12-09: the client stopped a second after logging in. A painted car, a pane and water had been
    /// surfaces, kept their mark, and refused the map; the upload stopped there with the old cell already freed.
    /// </summary>
    [GraphicsFact]
    public void A_sky_map_reaches_surfaces_already_drawn()
    {
        var eye = new Vector3(1f, 1.6f, 0f);
        var boxes = SkyMapTests.RoomWithADoorBoxes();
        var world = new TriangleWorldBuilder(250f).Build(boxes.Select((b, i) => new SolidSpec(i + 1, b.At, Quaternion.Identity, b.Size,
            EntityGeometry.SurfaceOf(b.Material, b.Size, 0, 0, false, 0, 0, false, false, false))).ToArray(),
            Array.Empty<SolidSpec>());
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene);
            foreach (var (at, size, _) in boxes)
            {
                var (p, n, i) = GShapes.Box(size);
                int mesh = scene.Mesh(p, n, i, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.9f, metallic: 0f);
                scene.Place(mesh, at, Quaternion.Identity);
            }
            // A painted car body, a pane and a pool on the lawn, each first made as a surface, as the client makes them.
            var (bp, bn, bi) = GShapes.Box(new Vector3(1.8f, 1.4f, 4.5f));
            int body = scene.Mesh(bp, bn, bi, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.9f, metallic: 0f);
            scene.Place(body, new Vector3(10f, 0.7f, 3f), Quaternion.Identity);
            scene.Paint(body, new Vector3(0.6f, 0.05f, 0.05f), 0.4f, 0f, 0.05f);
            var (gp, gn, gi) = GShapes.Box(new Vector3(0.01f, 1.5f, 1.5f));
            int pane = scene.Mesh(gp, gn, gi, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.9f, metallic: 0f);
            scene.Place(pane, new Vector3(8f, 1f, -3f), Quaternion.Identity);
            scene.ClearSheet(pane, new Vector3(0.9f, 0.95f, 0.9f), 0.05f, 0.9f, 1.52f);
            var (wp, wn, wi) = GShapes.Box(new Vector3(3f, 0.5f, 3f));
            int pool = scene.Mesh(wp, wn, wi, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.9f, metallic: 0f);
            scene.Place(pool, new Vector3(12f, -0.2f, -6f), Quaternion.Identity);
            scene.Water(pool, new Vector3(0.4f, 0.06f, 0.02f), 0.5f, 0.02f, 0.9f, 1.33f);
            scene.Camera(eye, eye + Vector3.UnitX);
            for (int k = 0; k < 3; k++) scene.Render();
            var first = SkyMap.Build(world, eye);
            Assert.True(scene.SkyCells(first, first.Halves()));
            for (int k = 0; k < 3; k++) scene.Render();
            var second = SkyMap.Build(world, eye + new Vector3(0f, 0f, 9f), size: 32);
            Assert.True(scene.SkyCells(second, second.Halves()));
            for (int k = 0; k < 3; k++) scene.Render();
        }, out string error);
        Assert.True(rgba != null, error);
    }

    private static byte[] DoorwayPicture(Vector3 eye, Vector3 forward)
    {
        var boxes = SkyMapTests.RoomWithADoorBoxes();
        boxes.Add((new Vector3(20f, 5f, 0f), new Vector3(0.4f, 10f, 30f), "Concrete"));   // the wall across the lawn
        var world = new TriangleWorldBuilder(250f).Build(boxes.Select((b, i) => new SolidSpec(i + 1, b.At, Quaternion.Identity, b.Size,
            EntityGeometry.SurfaceOf(b.Material, b.Size, 0, 0, false, 0, 0, false, false, false))).ToArray(),
            Array.Empty<SolidSpec>());
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(12f, 80), world, eye, forward: forward);
            foreach (var (at, size, _) in boxes)
            {
                var (p, n, i) = GShapes.Box(size);
                int mesh = scene.Mesh(p, n, i, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.9f, metallic: 0f);
                scene.Place(mesh, at, Quaternion.Identity);
            }
            scene.Camera(eye, eye + forward);
        }, out string error);
        Assert.True(rgba != null, error);
        return rgba!;
    }

    private static byte[] RoomPicture(bool roof)
    {
        var boxes = new List<(Vector3 At, Vector3 Size)>
        {
            (new Vector3(0f, -0.05f, 0f), new Vector3(4f, 0.1f, 4f)),       // floor
            (new Vector3(-2.05f, 1.5f, 0f), new Vector3(0.1f, 3f, 4f)),    // walls
            (new Vector3(2.05f, 1.5f, 0f), new Vector3(0.1f, 3f, 4f)),
            (new Vector3(0f, 1.5f, -2.05f), new Vector3(4f, 3f, 0.1f)),
            (new Vector3(0f, 1.5f, 2.05f), new Vector3(4f, 3f, 0.1f)),
        };
        if (roof) boxes.Add((new Vector3(0f, 3.05f, 0f), new Vector3(4f, 0.1f, 4f)));
        var world = new TriangleWorldBuilder(250f).Build(boxes.Select(b => new SolidSpec(1, b.At, Quaternion.Identity, b.Size,
            EntityGeometry.SurfaceOf("Concrete", b.Size, 0, 0, false, 0, 0, false, false, false))).ToArray(),
            Array.Empty<SolidSpec>());
        Vector3 eye = new(0f, 1.6f, 0f);
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(12f, 80), world, eye);
            foreach (var (at, size) in boxes)
            {
                var (p, n, i) = GShapes.Box(size);
                int mesh = scene.Mesh(p, n, i, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.9f, metallic: 0f);
                scene.Place(mesh, at, Quaternion.Identity);
            }
            scene.Camera(eye, new Vector3(0f, 1.2f, 4f));
        }, out string error);
        Assert.True(rgba != null, error);
        return rgba!;
    }
    /// <summary>
    /// Stage 3 step 6 at night: one main-street light over a level lot, seen from 12 m back. The ground under it is
    /// brighter than the same night without it, and at noon its photocell leaves it off.
    /// </summary>
    [GraphicsFact]
    public void A_street_light_lights_the_ground_at_night_and_is_off_at_noon()
    {
        byte[] lamp = StreetLightPicture(23f, true, out var nightLit);
        byte[] dark = StreetLightPicture(23f, false, out _);
        GraphicsForTests.Keep("stage3-street-light-night", lamp, W, H);
        GraphicsForTests.Keep("stage3-no-street-light-night", dark, W, H);
        Assert.Single(nightLit.Lamps);
        Vector3 lit = At(lamp, W / 2, H - 20), unlit = At(dark, W / 2, H - 20);
        Assert.True(Luma(lit) > Luma(unlit) + 30, $"the light's ground is brighter than the night without it: {lit} against {unlit}");
        StreetLightPicture(12f, true, out var noonLit);
        Assert.Empty(noonLit.Lamps);
    }

    /// <summary>
    /// The glare switch reaches the picture: the lit box drawn with the eye's glare and without it differ by more than
    /// two frames do, the glare moving a little of each bright surface's light onto what is round it.
    /// </summary>
    [GraphicsFact]
    public void Turning_the_glare_off_changes_the_picture()
    {
        using var scene = Scene.Create(OpenFPS.Native.Filament.Filament.BackendVulkan, out string error);
        Assert.True(scene != null, error);
        Assert.True(scene!.AttachHeadless(W, H, out error), error);
        Spike.LitBox(scene);
        byte[] on = scene.Read(out error) ?? throw new Xunit.Sdk.XunitException(error);
        byte[] again = scene.Read(out error) ?? throw new Xunit.Sdk.XunitException(error);
        Assert.True(scene.Glare(false));
        byte[] off = scene.Read(out error) ?? throw new Xunit.Sdk.XunitException(error);
        GraphicsForTests.Keep("glare-on", on, W, H);
        GraphicsForTests.Keep("glare-off", off, W, H);
        // Two frames differ by their dither alone; the glare's 3 per cent moves more (measured: 0.35 levels a channel
        // between frames, 1.22 with the glare off).
        double dither = MeanDifference(on, again), glare = MeanDifference(on, off);
        Assert.True(glare > 2.0 * dither, $"glare off moved {glare:F2} levels a channel, a frame's dither {dither:F2}");
    }

    // The mean difference of two pictures' channels, in levels.
    private static double MeanDifference(byte[] a, byte[] b)
    {
        long sum = 0;
        for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
        return (double)sum / a.Length;
    }

    /// <summary>
    /// F9's frames: drawn one after another without waiting, each read back when the GPU has finished it, in its own
    /// slot. Every frame of a still view comes back, the size it was drawn, and as a picture read by waiting is, but
    /// for the dither.
    /// </summary>
    [GraphicsFact]
    public void Frames_captured_without_waiting_come_back_as_drawn()
    {
        using var scene = Scene.Create(OpenFPS.Native.Filament.Filament.BackendVulkan, out string error);
        Assert.True(scene != null, error);
        Assert.True(scene!.AttachHeadless(W, H, out error), error);
        Spike.LitBox(scene);
        byte[] waited = scene.Read(out error) ?? throw new Xunit.Sdk.XunitException(error);

        const int frames = 6;
        var waiting = new List<int>();
        // A frame Filament skips to keep pace is tried again a little later, as the render loop does.
        for (int slot = 1, tries = 0; waiting.Count < frames && tries < 1000; tries++)
            if (scene.RenderCapture(slot)) waiting.Add(slot++);
            else Thread.Sleep(2);
        Assert.Equal(frames, waiting.Count);
        var taken = new Dictionary<int, byte[]>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (taken.Count < frames && clock.Elapsed.TotalSeconds < 20)
        {
            // Frames still being drawn bring the read backs on, as the render loop does.
            if (!scene.Render()) Thread.Sleep(2);
            foreach (int slot in waiting)
                if (!taken.ContainsKey(slot) && scene.TakeCapture(slot, out uint w, out uint h) is { } rgba)
                {
                    Assert.Equal((W, H), ((int)w, (int)h));
                    taken[slot] = rgba;
                }
        }
        Assert.Equal(frames, taken.Count);
        // Filament dithers each frame differently, under half a level on average, and a shadow's edge can move a few
        // single pixels further (measured: 3 of 76,800 by up to 21 levels). A picture changing moves far more.
        GraphicsForTests.Keep("capture-waited", waited, W, H);
        foreach (var (slot, kept) in taken) GraphicsForTests.Keep($"capture-{slot}", kept, W, H);
        foreach (var rgba in taken.Values)
        {
            Assert.Equal(waited.Length, rgba.Length);
            long sum = 0;
            int moved = 0;
            for (int i = 0; i < rgba.Length; i++)
            {
                int d = Math.Abs(rgba[i] - waited[i]);
                sum += d;
                if (d > 4) moved++;
            }
            Assert.InRange(sum / (double)rgba.Length, 0.0, 1.0);
            Assert.InRange(moved, 0, W * H / 1000);
        }
        // A slot taken is free; one never used is not there.
        Assert.Null(scene.TakeCapture(waiting[0], out _, out _));
    }

    /// <summary>
    /// What Cody's captures showed (12-12): a small bright speck on dry pavement, road and plaster where a lamp's mirror
    /// image fell. Filament starts every material with a perfect clear coat (clearCoat 1, roughness 0), and the shaders
    /// only laid one where water lay, so a dry surface kept a mirror over its own rough one. A dry floor under a lamp seen
    /// at the mirror angle has nothing in it brighter than the light on its neighbours.
    /// </summary>
    [GraphicsFact]
    public void A_dry_floor_shows_no_speck_of_a_lamp()
    {
        const int w = 1280, h = 800;
        var floor = (At: new Vector3(0f, -0.05f, 20f), Size: new Vector3(80f, 0.1f, 80f));
        var world = new TriangleWorldBuilder(250f).Build(new[] { new SolidSpec(1, floor.At, Quaternion.Identity, floor.Size,
            EntityGeometry.SurfaceOf("Concrete", floor.Size, 0, 0, false, 0, 0, false, false, false)) }, Array.Empty<SolidSpec>());
        Vector3 eye = new(0f, 1.8f, 0f);
        Vector3 lamp = new(0f, 9f, 31f);
        // The mirror point: the floor point where the eye and the lamp are the same angle from it.
        Vector3 mirror = new(0f, 0f, lamp.Z * eye.Y / (eye.Y + lamp.Y));
        using var scene = Scene.Create(OpenFPS.Native.Filament.Filament.BackendVulkan, out string error);
        Assert.True(scene != null, error);
        Assert.True(scene!.AttachHeadless(w, h, out error), error);
        ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(23f, 80), world, eye);
        var (p, n, i) = GShapes.Box(floor.Size);
        scene.Place(scene.Mesh(p, n, i, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.8f, metallic: 0f), floor.At, Quaternion.Identity);
        scene.ExposureEv100(0f);                                          // a night street's, where a lamp is the light
        scene.Spot(0, lamp, mirror - lamp, 2000f, 0.5f, 1.0f, 46f, Vector3.One);
        scene.Camera(eye, mirror);
        scene.Read(out _);
        var rgba = scene.Read(out error) ?? throw new Xunit.Sdk.XunitException(error);
        // The brightest pixel in a window round the mirror point, against the brightest a few pixels off it.
        static int Peak(byte[] px, int x0, int y0, int x1, int y1)
        {
            int best = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                    best = Math.Max(best, px[(y * w + x) * 4 + 1]);
            return best;
        }
        int centre = Peak(rgba, w / 2 - 12, h / 2 - 60, w / 2 + 12, h / 2 + 60);
        int round = Peak(rgba, w / 2 - 200, h / 2 - 60, w / 2 - 100, h / 2 + 60);
        GraphicsForTests.Keep("dry-floor-lamp", rgba, w, h);
        Assert.True(centre <= round + 30, $"a speck {centre} where its neighbours reach {round}");
    }

    /// <summary>
    /// What Cody's F9 frames (12-09) showed: at night, lamps on a wall and a fire's light that moves and changes its reach
    /// each frame. Every frame drawn without waiting comes back as the same frame drawn by waiting does, but for the
    /// dither: no tile of the screen lit by another frame's lights.
    /// </summary>
    [GraphicsFact]
    public void A_light_changing_every_frame_lights_only_its_own_frame()
    {
        const int w = 1280, h = 800, frames = 30;
        var boxes = new List<(Vector3 At, Vector3 Size)>
        {
            (new Vector3(0f, -0.05f, 10f), new Vector3(60f, 0.1f, 40f)),   // floor
            (new Vector3(0f, 6f, 12f), new Vector3(60f, 12f, 0.4f)),       // the wall ahead
        };
        var world = new TriangleWorldBuilder(250f).Build(boxes.Select(b => new SolidSpec(1, b.At, Quaternion.Identity, b.Size,
            EntityGeometry.SurfaceOf("Concrete", b.Size, 0, 0, false, 0, 0, false, false, false))).ToArray(),
            Array.Empty<SolidSpec>());
        Vector3 eye = new(0f, 1.7f, 0f);
        using var scene = Scene.Create(OpenFPS.Native.Filament.Filament.BackendVulkan, out string error);
        Assert.True(scene != null, error);
        Assert.True(scene!.AttachHeadless(w, h, out error), error);
        ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(23f, 80), world, eye);
        foreach (var (at, size) in boxes)
        {
            var (p, n, i) = GShapes.Box(size);
            scene.Place(scene.Mesh(p, n, i, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.9f, metallic: 0f),
                        at, Quaternion.Identity);
        }
        for (int k = 0; k < 16; k++)
            scene.Spot(0, new Vector3(-24f + 3.2f * k, 6f + (k % 3), 9f), new Vector3(0f, -1f, 0.3f), 800f, 0.3f, 0.6f, 46f,
                       Vector3.One);
        scene.Camera(eye, eye + Vector3.UnitZ);
        int fire = 0;
        // The fire's glow as FireFlames makes it: up and down with its flame, its reach the 0.1 lux cut of its candela.
        void Glow(int k)
        {
            float candela = 120f + 80f * MathF.Sin(k * 1.7f);
            fire = scene.Point(fire, new Vector3(-4f + 0.3f * MathF.Sin(k * 2.3f), 0.6f + 0.2f * MathF.Cos(k * 1.1f), 6f),
                               candela, MathF.Sqrt(candela / 0.1f), FireLight.Colour);
        }
        var waited = new byte[frames][];
        for (int k = 0; k < frames; k++)
        {
            Glow(k);
            scene.Read(out _);
            waited[k] = scene.Read(out error) ?? throw new Xunit.Sdk.XunitException(error);
        }
        var taken = new byte[frames][];
        for (int k = 0, tries = 0; k < frames && tries < 5000; tries++)
        {
            Glow(k);
            if (scene.RenderCapture(1000 + k)) k++;
            else Thread.Sleep(2);
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (taken.Any(t => t == null) && clock.Elapsed.TotalSeconds < 20)
        {
            if (!scene.Render()) Thread.Sleep(2);
            for (int k = 0; k < frames; k++)
                if (taken[k] == null && scene.TakeCapture(1000 + k, out _, out _) is { } rgba) taken[k] = rgba;
        }
        var report = new List<string>();
        for (int k = 0; k < frames; k++)
        {
            Assert.True(taken[k] != null, $"frame {k} came back");
            int moved = 0;
            for (int i = 0; i < taken[k].Length; i += 4)
                if (Math.Abs(taken[k][i] - waited[k][i]) + Math.Abs(taken[k][i + 1] - waited[k][i + 1]) > 24) moved++;
            if (moved > w * h / 1000)
            {
                report.Add($"frame {k}: {100.0 * moved / (w * h):F1}% of pixels");
                GraphicsForTests.Keep($"glow-taken-{k}", taken[k], w, h);
                GraphicsForTests.Keep($"glow-waited-{k}", waited[k], w, h);
            }
        }
        Assert.True(report.Count == 0, string.Join("; ", report));
    }

    private static byte[] StreetLightPicture(float hour, bool withLamp, out LampField.Lit lit)
    {
        var ground = (At: new Vector3(0f, -0.05f, 0f), Size: new Vector3(80f, 0.1f, 80f));
        var pole = new Vector3(0.18f, Lamps.MainStreet.MountingMetres, 0.18f);
        var field = LampField.From(withLamp ? new[]
        {
            new LampField.Fixture(1, Lamps.MainStreet.PrefabId, new Vector3(-3f, pole.Y / 2, 0f),
                                  Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), pole),
        } : Array.Empty<LampField.Fixture>());
        var world = new TriangleWorldBuilder(250f).Build(new[] { new SolidSpec(1, ground.At, Quaternion.Identity, ground.Size,
            EntityGeometry.SurfaceOf("Concrete", ground.Size, 0, 0, false, 0, 0, false, false, false)) }, Array.Empty<SolidSpec>());
        Vector3 eye = new(-2f, 1.7f, -12f);
        LampField.Lit? chosen = null;
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            var light = ClientGraphicsSystem.LightAt(hour, 80);
            chosen = field.Choose(eye, ClientGraphicsSystem.AmbientLux(light), hour < 12f, world);
            ClientGraphicsSystem.Build(scene, light, world, eye, field, hour);
            var (p, n, i) = GShapes.Box(ground.Size);
            scene.Place(scene.Mesh(p, n, i, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.9f, metallic: 0f),
                        ground.At, Quaternion.Identity);
            scene.Camera(eye, new Vector3(-2f, 0f, -2f));
        }, out string error);
        Assert.True(rgba != null, error);
        lit = chosen!;
        return rgba!;
    }
}
