using System.Numerics;
using OpenFPS.Graphics;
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

/// <summary>
/// The first pictures (docs/GRAPHICS.md, stage 0): a grey box on a grey ground under a noon sun and a blue sky,
/// drawn off screen. What can be said of it without an eye: the sky is where it should be and blue, the box is in
/// the middle and not the sky's colour, and its sunlit top is brighter than its shaded side.
/// </summary>
public class GraphicsPictureTests
{
    private const int W = 320, H = 240;

    private static byte[] DrawBox(int backend)
    {
        var picture = Renderer.Picture(W, H, scene =>
        {
            scene.Camera(eye: new Vector3(-3f, -4f, 2.5f), target: new Vector3(0f, 0f, 0.5f));
            scene.Exposure();
            // The sun high in the south-east, its light travelling north-west and down; 100 000 lux at noon.
            scene.Sun(travel: new Vector3(-0.4f, 0.5f, -1f), lux: 100_000f, color: new Vector3(1f, 0.96f, 0.9f));
            scene.Sky(color: new Vector3(0.25f, 0.45f, 0.9f), ambientLux: 20_000f);
            var (p, n, i) = Shapes.Box(new Vector3(1f, 1f, 1f));
            int box = scene.Mesh(p, n, i, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.8f, metallic: 0f);
            scene.Place(box, new Vector3(0f, 0f, 0.5f), Quaternion.Identity);
            var (gp, gn, gi) = Shapes.Box(new Vector3(20f, 20f, 0.1f));
            int ground = scene.Mesh(gp, gn, gi, baseColor: new Vector3(0.2f, 0.2f, 0.2f), roughness: 0.9f, metallic: 0f);
            scene.Place(ground, new Vector3(0f, 0f, -0.05f), Quaternion.Identity);
        }, out string error, backend);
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

    private static void LitBox(int backend, string name)
    {
        byte[] rgba = DrawBox(backend);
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
}
