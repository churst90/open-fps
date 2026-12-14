using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Stills of people in skin and cloth (docs/GRAPHICS.md, stage 7, step 3), kept as PNG files in OPENFPS_GRAPHICS_OUT: a
/// row of ten at 6 m at noon (sun behind the camera, and once behind the people) and at night under a lamp, one person a skin anchor, a face close up, and the reduced levels
/// against the full body, and the grey-card sets the skin is measured against. Each is drawn flat (the cards' colours, as before) and dressed. Not a test of anything: it only
/// draws, and only with the GPU (the lock file ~/.cache/openfps-build/gpu-busy).
/// </summary>
public class PeopleLookStillsTests(ITestOutputHelper output)
{
    private static TriangleWorld Lawn()
        => new TriangleWorldBuilder(40f).Build(new[]
        {
            SolidSpec.Of(1, new Vector3(0f, -0.05f, 0f), Quaternion.Identity, new Vector3(40f, 0.1f, 40f),
                new Surface("Concrete", new Construction(Vector3.One, new WallBuild(0f, 0f, 0)), GeometryLayers.Physical, SurfaceFlags.None, 0f),
                null),
        }, Array.Empty<SolidSpec>());

    private static WorldPicture.Body Person(int slot, int id, float x, PeopleLook.Dress? dress, int level = 0, Wardrobe.Cut? cut = null)
    {
        var person = Population.Of(id);
        var (_, human) = Human.Fit(person);
        var standing = human.Standing();
        var (shape, normals, bi, bw) = level == 0 ? Human.DrawnSkinned(standing) : PeopleLod.DrawnSkinned(standing, PeopleLevels.Levels[level - 1]);
        if (cut is { } c) shape = Wardrobe.Recut(shape, bi, bw, c);
        var ready = WorldPicture.Ready.OfSkinned(shape, normals, Human.Materials, bi, bw, Human.BoneCount, Human.BoneParts.ToArray());
        if (dress is { } d) ready = ready.Dressed(d);
        var walk = new WorldPicture.Walk(HumanWalk.Parts(BodyPose.Standing(), human.PartJoints()));
        return new WorldPicture.Body(slot, shape, Human.Materials, new Vector3(x, 0f, 0f), Quaternion.Identity, Ready: ready, Walk: walk);
    }

    /// <summary>Where the sun stands for a still: behind the camera and to the side (front lit), or behind the people.</summary>
    private enum Sun { Overhead, Front, Back }

    private static Vector3 SunTravel(Sun sun, float elevationDegrees, float azimuthFromCameraDegrees)
    {
        float el = elevationDegrees * MathF.PI / 180f, az = azimuthFromCameraDegrees * MathF.PI / 180f;
        // The direction to the sun: +z is towards the camera, +x to the camera's right.
        var to = new Vector3(MathF.Sin(az) * MathF.Cos(el), MathF.Sin(el), (sun == Sun.Back ? -1f : 1f) * MathF.Cos(az) * MathF.Cos(el));
        return -to;
    }

    private byte[]? Still(string name, uint w, uint h, bool night, WorldPicture.Body[] bodies, Vector3 eye, Vector3 target, float fov,
                       Sun sun = Sun.Overhead, Vector3? lampAt = null, Action<Scene>? extra = null)
    {
        var picture = new WorldPicture { Runner = work => work() };
        byte[]? rgba = Renderer.Picture(w, h, scene =>
        {
            var light = ClientGraphicsSystem.LightAt(night ? 23f : 12f, 80);
            ClientGraphicsSystem.Apply(scene, light);
            if (sun != Sun.Overhead && !night) scene.Sun(SunTravel(sun, 45f, 45f), (float)light.Lux, light.Color);
            scene.Sky(night ? new Vector3(0.01f, 0.015f, 0.04f) : new Vector3(0.25f, 0.45f, 0.9f), night ? 5f : 4000f);
            scene.ExposureEv100(night ? 4f : 15f);
            if (night && lampAt is { } at) scene.Spot(0, at, target - at, 800f, 0.9f, 1.2f, 30f, new Vector3(1f, 0.82f, 0.55f));
            else if (night) scene.Spot(0, new Vector3(0f, 4.6f, 1.5f), new Vector3(0f, -1f, 0f), 800f, 0.9f, 1.2f, 30f, new Vector3(1f, 0.82f, 0.55f));
            picture.Update(scene, Lawn(), bodies, double.MaxValue);
            extra?.Invoke(scene);
            scene.Camera(eye, target, fov);
        }, out string error);
        if (rgba == null) { output.WriteLine($"{name}: no picture ({error})"); return null; }
        GraphicsForTests.Keep(name, rgba, (int)w, (int)h);
        output.WriteLine($"wrote {name}");
        return rgba;
    }

    /// <summary>
    /// Skin by population (step 5): three rows of ten people, ids 100 to 129, dressed, front lit at noon, 6 m; then
    /// for each a close still of the face (160 pixels, 1.2 m away), whose central 21 by 21 patch is averaged and printed
    /// beside the person's Fitzpatrick type and albedo. The pictures are the judge.
    /// </summary>
    [GraphicsFact]
    public void Draw_the_population()
    {
        for (int row = 0; row < 3; row++)
        {
            int first = 100 + row * 10;
            var bodies = Enumerable.Range(0, 10).Select(i => Person(i + 1, first + i, (i - 4.5f) * 0.9f, PeopleLook.Of(first + i))).ToArray();
            Still($"look-population-{row}", 1600u, 520u, false, bodies, new Vector3(0f, 1.3f, 6f), new Vector3(0f, 0.95f, 0f), 62f, Sun.Front);
            for (int i = 0; i < 10; i++)
            {
                int id = first + i;
                float eyeLevel = Human.Fit(Population.Of(id)).Item2.Height * 0.93f;
                byte[]? rgba = Still($"look-face-{id}", 160u, 160u, false, new[] { Person(1, id, 0f, PeopleLook.Of(id)) },
                                     new Vector3(0f, eyeLevel, 1.2f), new Vector3(0f, eyeLevel, 0f), 20f, Sun.Front);
                if (rgba == null) continue;
                float r = 0, g = 0, b = 0;
                for (int y = 70; y < 91; y++)
                    for (int x = 70; x < 91; x++)
                    {
                        int k = (y * 160 + x) * 4;
                        r += rgba[k]; g += rgba[k + 1]; b += rgba[k + 2];
                    }
                var skin = PeopleLook.SkinOf(id);
                output.WriteLine($"id {id}: type {PeopleLook.TypeOf(id) + 1}, melanin {PeopleLook.MelaninOf(id):0.00}, face mean sRGB {r / 441:0},{g / 441:0},{b / 441:0}, albedo {skin.Albedo.X:0.000},{skin.Albedo.Y:0.000},{skin.Albedo.Z:0.000}");
            }
        }
    }

    /// <summary>
    /// The wardrobe rule (step 3, step 3): twenty people at 6 m, front lit at noon, on a summer, a winter, a rainy and a
    /// mild day, each in what the rule dresses them in, with the sleeves and legs cut to the garments; and two close views.
    /// </summary>
    [GraphicsFact]
    public void Draw_the_wardrobe()
    {
        foreach (var (name, weather) in new[]
        {
            ("summer", new Wardrobe.Weather(29f, 0f)), ("winter", new Wardrobe.Weather(3f, 0f)),
            ("rain", new Wardrobe.Weather(14f, 3f)), ("mild", new Wardrobe.Weather(16f, 0f)),
        })
            foreach (var (set, first) in new[] { ("a", 20), ("b", 30) })
            {
                var bodies = Enumerable.Range(0, 10).Select(i =>
                {
                    int id = first + i;
                    var outfit = Wardrobe.Of(id, weather);
                    output.WriteLine($"{name} {id}: {outfit.Top} {(outfit.LongSleeves ? "long" : "short")} {outfit.TopMaterial} {outfit.TopColour} / {outfit.Bottoms} {outfit.BottomMaterial} {outfit.BottomColour} clo {outfit.Clo:F2}");
                    return Person(i + 1, id, (i - 4.5f) * 0.9f, PeopleLook.Of(id, outfit), 0, outfit.Cut);
                }).ToArray();
                Still($"wardrobe-{name}-{set}", 1600u, 520u, false, bodies, new Vector3(0f, 1.3f, 6f), new Vector3(0f, 0.95f, 0f), 62f, Sun.Front);
            }
        foreach (var (name, weather) in new[] { ("summer", new Wardrobe.Weather(29f, 0f)), ("winter", new Wardrobe.Weather(3f, 0f)) })
        {
            var outfit = Wardrobe.Of(24, weather);
            Still($"wardrobe-close-{name}", 800u, 1000u, false, new[] { Person(1, 24, 0f, PeopleLook.Of(24, outfit), 0, outfit.Cut) },
                  new Vector3(0.5f, 1.0f, 3.0f), new Vector3(0f, 0.95f, 0f), 40f, Sun.Front);
        }
    }

    /// <summary>Where a recut garment's old cut and new hem are drawn, close: the left forearm in winter (the sleeve's old
    /// end at the elbow, the new hem at the wrist) and the left knee in summer, at 1.2 m and 3 m, front lit.</summary>
    [GraphicsFact]
    public void Draw_the_seams()
    {
        foreach (var (name, weather, at) in new[]
        {
            ("arm-winter", new Wardrobe.Weather(3f, 0f), new Vector3(-0.30f, 1.0f, 0f)),
            ("knee-summer", new Wardrobe.Weather(29f, 0f), new Vector3(-0.12f, 0.5f, 0f)),
        })
            foreach (var (range, fov) in new[] { ("1m2", 30f), ("3m", 12f) })
            {
                var outfit = Wardrobe.Of(24, weather);
                float z = range == "1m2" ? 1.2f : 3f;
                Still($"seam-{name}-{range}", 800u, 800u, false, new[] { Person(1, 24, 0f, PeopleLook.Of(24, outfit), 0, outfit.Cut) },
                      at + new Vector3(0f, 0f, z), at, fov, Sun.Front);
            }
    }

    [GraphicsFact]
    public void Draw_the_rows()
    {
        // Noon is front lit (the sun behind the camera, 45 degrees to the side and 45 up) and, dressed, once backlit
        // (the sun behind the people), where the skin's transmission shows.
        foreach (var (name, night, dressed, sun) in new[]
        {
            ("noon-flat", false, false, Sun.Front), ("noon-dressed", false, true, Sun.Front), ("noon-back-dressed", false, true, Sun.Back),
            ("night-flat", true, false, Sun.Overhead), ("night-dressed", true, true, Sun.Overhead),
        })
        {
            var bodies = Enumerable.Range(0, 10).Select(i => Person(i + 1, 20 + i, (i - 4.5f) * 0.9f, dressed ? PeopleLook.Of(20 + i) : null)).ToArray();
            Still($"look-row-{name}", 1600u, 520u, night, bodies, new Vector3(0f, 1.3f, 6f), new Vector3(0f, 0.95f, 0f), 62f, sun);
        }
    }

    [GraphicsFact]
    public void Draw_the_anchors()
    {
        for (int k = 0; k < 6; k++)
        {
            var skin = PeopleLook.SkinAt(k / 5f, 0f);
            var dress = new PeopleLook.Dress(skin, PeopleLook.ClothOf(new Vector3(0.20f, 0.20f, 0.20f)), PeopleLook.ClothOf(new Vector3(0.040f, 0.080f, 0.180f)));
            foreach (var (tag, night, sun) in new[] { ("noon", false, Sun.Front), ("back", false, Sun.Back), ("night", true, Sun.Overhead) })
                Still($"look-anchor{k + 1}-{tag}", 480u, 640u, night, new[] { Person(1, 7, 0f, dress) },
                      new Vector3(0f, 1.45f, 2.6f), new Vector3(0f, 1.0f, 0f), 45f, sun);
        }
        // Close, the face and the shoulder, where skin and cloth meet.
        foreach (bool dressed in new[] { false, true })
            Still($"look-close-{(dressed ? "dressed" : "flat")}", 800u, 640u, false,
                  new[] { Person(1, 7, 0f, dressed ? PeopleLook.Of(7) : null) }, new Vector3(0.5f, 1.55f, 1.1f), new Vector3(0f, 1.5f, 0f), 40f, Sun.Front);
    }

    /// <summary>
    /// The skin's albedo as drawn, to be measured: each anchor's head, and below it the forearm (whose front faces the
    /// camera as the cards do), beside two rows of grey cards of known albedo, lit from the camera's side by the sun
    /// (front, 45 degrees to the side and up) and by a lamp near the camera. The cards are matte paint boxes facing the
    /// camera. Each is drawn as the skin is ("now") and as the same albedo with no light through the flesh ("plain",
    /// the subsurface colour black and the thickness 1), so the lift the subsurface gives is the ratio of the two. The
    /// pictures are read by a script outside the tests.
    /// </summary>
    [GraphicsFact]
    public void Draw_the_measure()
    {
        float[] cards = { 0.02f, 0.05f, 0.10f, 0.18f, 0.35f, 0.70f };
        for (int k = 0; k < 6; k++)
            foreach (bool plain in new[] { false, true })
            {
                var skin = PeopleLook.SkinAt(k / 5f, 0f);
                if (plain) skin = skin with { Subsurface = Vector3.Zero, Thickness = 1f };
                var dress = new PeopleLook.Dress(skin, PeopleLook.ClothOf(new Vector3(0.20f, 0.20f, 0.20f)), PeopleLook.ClothOf(new Vector3(0.040f, 0.080f, 0.180f)));
                foreach (var (tag, night, sun) in new[] { ("sun", false, Sun.Front), ("lamp", true, Sun.Overhead) })
                {
                    var bodies = new[] { Person(1, 7, 0f, dress) };
                    // The cards are the world's own surface material (the one every wall and road is drawn in), flat and
                    // matte, facing the camera: a reference lit by the same sun, sky, bounce and exposure as the skin.
                    void Cards(Scene scene)
                    {
                        for (int row = 0; row < 2; row++)
                            for (int c = 0; c < cards.Length; c++)
                            {
                                float x = 0.45f + 0.16f * c, y = row == 0 ? 1.62f : 1.0f, z = 0.1f, r = 0.07f;
                                var corners = new[] { new Vector3(x - r, y - r, z), new Vector3(x + r, y - r, z), new Vector3(x + r, y + r, z), new Vector3(x - r, y + r, z) };
                                var normals = Enumerable.Repeat(Vector3.UnitZ, 4).ToArray();
                                scene.Mesh(corners, normals, new[] { 0, 1, 2, 0, 2, 3 }, new Vector3(cards[c]), 1f, 0f);
                            }
                    }
                    Still($"measure-{tag}-{(plain ? "plain" : "now")}-anchor{k + 1}", 1600u, 1200u, night, bodies,
                          new Vector3(0.6f, 1.3f, 2.6f), new Vector3(0.6f, 1.3f, 0f), 50f, sun, night ? new Vector3(2.0f, 2.2f, 2.0f) : null, Cards);
                }
            }
    }

    /// <summary>
    /// The gloss of skin up close (docs/GRAPHICS.md, stage 7, step 5 as built, the gloss): a head 1.2 m from the eye under a
    /// street lamp at night and under the noon sun, drawn at the skin's own roughness and at the candidates, with the
    /// brightest head pixel and the count of the head's pixels within 90 % of it printed. The pictures are the judge.
    /// </summary>
    [GraphicsFact]
    public void Draw_the_gloss()
    {
        string tag = System.Environment.GetEnvironmentVariable("OPENFPS_GLOSS_TAG") ?? "now";
        foreach (float roughness in new[] { PeopleLook.SkinRoughness, 0.5f, 0.63f, 0.7f }.Distinct())
            foreach (int id in new[] { 7, 112 })
                foreach (var (kind, night) in new[] { ("lamp", true), ("noon", false) })
                {
                    var skin = PeopleLook.SkinOf(id) with { Roughness = roughness };
                    var dress = PeopleLook.Of(id) with { Skin = skin };
                    float eyeLevel = Human.Fit(Population.Of(id)).Item2.Height * 0.93f;
                    var head = new Vector3(0f, eyeLevel, 0f);
                    // From behind and a little to the side, as in the capture: the lamp stands high behind the camera.
                    byte[]? rgba = Still($"gloss-{tag}-{kind}-r{roughness:0.00}-id{id}", 800u, 800u, night, new[] { Person(1, id, 0f, dress) },
                                         head + new Vector3(0.35f, 0.05f, -1.2f), head, 24f, Sun.Back, night ? new Vector3(0.8f, 4.6f, -3.5f) : null,
                                         // A car's headlamps behind the camera (CarLights.HeadCandela, 7500 cd) 6 m off: the brightest point light a head meets.
                                         night ? scene => scene.Spot(0, head + new Vector3(-1.2f, -0.6f, -6f), new Vector3(1.2f, 0.6f, 6f), CarLights.HeadCandela, 0.5f, 0.8f, 60f, new Vector3(1f, 0.95f, 0.85f)) : null);
                    if (rgba == null) continue;
                    // The head is the central half of the picture; luminance is Rec. 709 on the bytes' linear values.
                    var lum = new List<float>();
                    for (int y = 200; y < 600; y++)
                        for (int x = 200; x < 600; x++)
                        {
                            int k = (y * 800 + x) * 4;
                            lum.Add(0.2126f * MathF.Pow(rgba[k] / 255f, 2.2f) + 0.7152f * MathF.Pow(rgba[k + 1] / 255f, 2.2f) + 0.0722f * MathF.Pow(rgba[k + 2] / 255f, 2.2f));
                        }
                    float peak = lum.Max();
                    int area = lum.Count(l => l >= 0.9f * peak);
                    output.WriteLine($"{tag} {kind} id {id} roughness {roughness:0.00}: peak {peak:0.0000}, pixels within 90 % of peak {area}");
                }
    }

    [GraphicsFact]
    public void Draw_the_levels()
    {
        foreach (int level in new[] { 0, 1, 2 })
            Still($"look-lod{level}", 400u, 560u, false, new[] { Person(1, 7, 0f, PeopleLook.Of(7), level) },
                  new Vector3(0f, 1.0f, 6f), new Vector3(0f, 0.9f, 0f), 30f);
    }
}
