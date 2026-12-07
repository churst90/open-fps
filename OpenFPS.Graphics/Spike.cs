using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>The stage-0 scene (docs/GRAPHICS.md): what the window and the tests draw before the world is drawn.</summary>
public static class Spike
{
    /// <summary>
    /// A grey metre box on a grey ground under a noon sun and a blue sky, seen from the south-west. The sun is high
    /// in the south-east, its light travelling north-west and down, at 100 000 lux.
    /// </summary>
    public static void LitBox(Scene scene)
    {
        scene.Camera(eye: new Vector3(-3f, -4f, 2.5f), target: new Vector3(0f, 0f, 0.5f));
        scene.Exposure();
        scene.Sun(travel: new Vector3(-0.4f, 0.5f, -1f), lux: 100_000f, color: new Vector3(1f, 0.96f, 0.9f));
        scene.Sky(color: new Vector3(0.25f, 0.45f, 0.9f), ambientLux: 20_000f);
        var (p, n, i) = Shapes.Box(new Vector3(1f, 1f, 1f));
        int box = scene.Mesh(p, n, i, baseColor: new Vector3(0.5f, 0.5f, 0.5f), roughness: 0.8f, metallic: 0f);
        scene.Place(box, new Vector3(0f, 0f, 0.5f), Quaternion.Identity);
        var (gp, gn, gi) = Shapes.Box(new Vector3(20f, 20f, 0.1f));
        int ground = scene.Mesh(gp, gn, gi, baseColor: new Vector3(0.2f, 0.2f, 0.2f), roughness: 0.9f, metallic: 0f);
        scene.Place(ground, new Vector3(0f, 0f, -0.05f), Quaternion.Identity);
    }
}
