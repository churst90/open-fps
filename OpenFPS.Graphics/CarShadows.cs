using System.Numerics;
using OpenFPS.Materials;

namespace OpenFPS.Graphics;

// A car's shadow (docs/GRAPHICS.md stage 9). Each lamp's shadow pass draws every mesh that casts, and
// a car's body shadow and its wheels' tyres, rims and trims were five to thirteen of them: one skinned mesh now casts for
// the whole car, its bones the body and each wheel's pose, and the meshes it takes the shadow from stop casting.
public sealed partial class WorldPicture
{
    /// <summary>The lever, on in the game; the lab turns it off to cost it (AudioLab without=carshadow).</summary>
    public static bool LabJoinCarShadows { get; set; } = true;

    /// <summary>Whether a car's body and wheels cast as one joined mesh; a picture can be made without, to compare.</summary>
    public bool JoinCarShadows { get => _joinCarShadows ?? LabJoinCarShadows; init => _joinCarShadows = value; }
    private readonly bool? _joinCarShadows;

    /// <summary>How far a wheel's centre may move from where its proxy bound it (suspension), m, which its culling box allows for.</summary>
    private const float WheelTravel = 0.3f;

    // A car's joined shadow made off the render thread from copies: its body's joined triangles and its wheels' shapes.
    internal sealed class CarShadowJob(Flat? body, Wheel[] wheels, Wheels.Geometry[] shapes, LightCard rubber)
    {
        public Flat? Made;
        public Matrix4x4[] Inverse = Array.Empty<Matrix4x4>();
        private volatile bool _done;
        public bool Done => _done;

        public void Run()
        {
            try
            {
                var leaves = new List<(Flat Parts, Matrix4x4 Bind, Vector3 Centre, float Width)>(wheels.Length + 1);
                // A body with one opaque surface has no joined shadow of its own and keeps casting; bone 0 then holds a point.
                var still = body ?? Flat.Solid(rubber, "Rubber", new Vector3[3], new[] { Vector3.UnitY, Vector3.UnitY, Vector3.UnitY }, new[] { 0, 1, 2 });
                leaves.Add((still, Matrix4x4.Identity, Vector3.Zero, 0f));
                var inverse = new Matrix4x4[wheels.Length + 1];
                inverse[0] = Matrix4x4.Identity;
                for (int i = 0; i < wheels.Length; i++)
                {
                    var s = shapes[i];
                    var pieces = new List<Flat> { Flat.Solid(rubber, "Rubber", s.TyrePositions, s.TyreNormals, s.TyreIndices),
                                                  Flat.Solid(rubber, "Rubber", s.RimPositions, s.RimNormals, s.RimIndices) };
                    if (s.TrimIndices.Length > 0) pieces.Add(Flat.Solid(rubber, "Rubber", s.TrimPositions, s.TrimNormals, s.TrimIndices));
                    var bind = Pose(wheels[i]);
                    Matrix4x4.Invert(bind, out inverse[i + 1]);
                    // A wheel only turns about its own centre and moves a little with the suspension: a box a radius and
                    // its travel round the centre holds every pose, and corners at 1.5 widths give it (SkinnedProxy).
                    leaves.Add((Flat.Joined(pieces), bind, wheels[i].Centre, (wheels[i].Radius + WheelTravel) / 1.5f));
                }
                Inverse = inverse;
                Made = Flat.SkinnedProxy(leaves);
            }
            catch (Exception) { Made = null; }
            _done = true;
        }
    }

    // A wheel's pose in its body's frame: turned (spin, then steer), then put at its centre.
    private static Matrix4x4 Pose(in Wheel wheel)
        => Matrix4x4.CreateFromQuaternion(Wheels.Rotation(wheel)) * Matrix4x4.CreateTranslation(wheel.Centre);

    // Makes a body's one joined shadow once its wheels are made, then keeps its bones where its wheels are.
    private void CarShadow(Scene scene, in Body b, Held held)
    {
        if (held.CarMesh != 0) { SetCarBones(scene, b, held); return; }
        if (held.CarFailed || !JoinCarShadows || !scene.ShadowsApart) return;
        if (b.Wheels is not { Count: > 0 } wheels || held.Wheels.Length != wheels.Count) return;
        if (held.CarJob is { Done: true } job)
        {
            held.CarJob = null;
            if (held.Gone || job.Made is not { } made || !InstallCar(scene, b, held, job, made)) held.CarFailed = true;
            return;
        }
        if (held.CarJob != null) return;
        var kind = held.Rim?.Kind ?? RimKind.Disc;
        var copies = new Wheel[wheels.Count];
        var shapes = new Wheels.Geometry[wheels.Count];
        for (int i = 0; i < copies.Length; i++)
        {
            if (held.Wheels[i].Tyre == 0 || held.Wheels[i].Rim == 0) return;
            if (!_wheelShapes.TryGetValue((wheels[i].Radius, wheels[i].Width, wheels[i].RimRadius, kind, Math.Max(1, wheels[i].Tyres)), out var shape)) return;
            copies[i] = wheels[i];
            shapes[i] = shape;
        }
        var started = held.CarJob = new CarShadowJob(held.BodyShadow, copies, shapes, LightCards.Of("Rubber"));
        Runner(() => started.Run());
    }

    private bool InstallCar(Scene scene, in Body b, Held held, CarShadowJob job, Flat proxy)
    {
        scene.CensusKind = "shadow";
        int mesh = scene.SkinnedMesh(proxy.Positions, proxy.Normals, proxy.BoneIndices, proxy.BoneWeights, proxy.Indices,
                                     proxy.BoneCount, Vector3.One, 1f, 0f);
        if (mesh == 0) return false;
        scene.ShadowOnly(mesh);
        if (held.BodyShadowMesh != 0) scene.CastsNone(held.BodyShadowMesh);
        foreach (var w in held.Wheels)
        {
            scene.CastsNone(w.Tyre);
            scene.CastsNone(w.Rim);
            if (w.Trim != 0) scene.CastsNone(w.Trim);
        }
        held.CarMesh = mesh;
        held.CarInverse = job.Inverse;
        held.CarBones = new Matrix4x4[proxy.BoneCount];
        scene.Place(mesh, b.Position, b.Rotation);
        SetCarBones(scene, b, held);
        return true;
    }

    // Each wheel's bone: its pose now from the pose it was bound at, turned into Filament's axes as Place turns a mesh.
    private static void SetCarBones(Scene scene, in Body b, Held held)
    {
        if (b.Wheels is not { } wheels) return;
        var axes = Matrix4x4.CreateScale(1f, 1f, -1f);
        held.CarBones[0] = Matrix4x4.Identity;
        int n = Math.Min(wheels.Count, held.CarBones.Length - 1);
        for (int i = 0; i < n; i++)
            held.CarBones[i + 1] = axes * (held.CarInverse[i + 1] * Pose(wheels[i])) * axes;
        scene.Bones(held.CarMesh, ref held.CarBones[0], held.CarBones.Length);
    }

    // Gives the body and wheels their own shadows back: the picture until the car has a joined shadow again.
    private static void DropCarShadow(Scene scene, Held held)
    {
        held.CarJob = null;
        held.CarFailed = false;
        if (held.CarMesh == 0) return;
        scene.Remove(held.CarMesh);
        held.CarMesh = 0;
        if (held.BodyShadowMesh != 0) scene.Casts(held.BodyShadowMesh);
    }
}
