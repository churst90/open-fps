using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Models;

namespace OpenFPS.Audio.Acoustics;

/// <summary>
/// The vehicles near the listener as bodies in the acoustic scene (docs/PHYSICS_BOUNDARY.md 18.15): each one's
/// shell (<see cref="OpenFPS.Sound.VehicleBodyShell"/>), moved with it. The game thread makes a
/// <see cref="Snapshot"/> of where they are each frame and hands it to the worker, which moves the shells in
/// the scene it traces and commits once for all of them.
///
/// <para>A vehicle in the snapshot is a barrier the scene has: <see cref="VehicleShadow"/> leaves it out. One
/// beyond <see cref="RangeMetres"/> of the listener is not in the scene, and stays a Maekawa barrier.</para>
/// </summary>
public static class VehicleShells
{
    /// <summary>How far from the listener a vehicle is a body in the scene, metres. Beyond it a vehicle takes the
    /// top off what it stands in front of by the Maekawa barrier alone (measured, 18.15).</summary>
    public const float RangeMetres = 100f;

    /// <summary>The most bodies in the scene: the nearest ones.</summary>
    public const int MaxVehicles = 48;

    /// <summary>Whether vehicles are bodies in the scene: on since Cody approved them (2026-12-05), unless
    /// LabLevers.VehicleShells is cleared or OPENFPS_VEHICLE_SHELLS=0 asks for the Maekawa barrier alone.</summary>
    public static bool Enabled(OpenFPS.Sound.Core.LabLevers lab)
        => lab.VehicleShells && System.Environment.GetEnvironmentVariable("OPENFPS_VEHICLE_SHELLS") != "0";

    /// <summary>Where the vehicles are at one moment: one list for the scene, and by id for the sources.</summary>
    public sealed class Snapshot
    {
        internal readonly TileSceneSet.VehiclePose[] Poses;
        private readonly Dictionary<int, int> _index = new();
        public static readonly Snapshot Empty = new(Array.Empty<TileSceneSet.VehiclePose>());

        internal Snapshot(TileSceneSet.VehiclePose[] poses)
        {
            Poses = poses;
            for (int i = 0; i < poses.Length; i++) _index[poses[i].Id] = i;
        }

        public int Count => Poses.Length;
        public bool Has(int id) => _index.ContainsKey(id);

        /// <summary>Where vehicle <paramref name="id"/> is and how it is turned, if it is a body in the scene.</summary>
        public bool TryGet(int id, out Vector3 at, out Quaternion rotation)
        {
            if (_index.TryGetValue(id, out int i)) { at = Poses[i].At; rotation = Poses[i].Rotation; return true; }
            at = default; rotation = Quaternion.Identity;
            return false;
        }

        /// <summary>The preset name of vehicle <paramref name="id"/>, if it is a body in the scene.</summary>
        public bool TryKind(int id, out string kind)
        {
            if (_index.TryGetValue(id, out int i)) { kind = Poses[i].Kind; return true; }
            kind = "";
            return false;
        }

        /// <summary>Where a point of vehicle <paramref name="id"/>'s own frame is now, if it is in the scene.</summary>
        public bool TryPlace(int id, Vector3 local, out Vector3 world)
        {
            if (TryGet(id, out var at, out var rotation)) { world = at + Vector3.Transform(local, rotation); return true; }
            world = default;
            return false;
        }

        /// <summary>The vehicle's shell, for its source points.</summary>
        internal bool TryBody(int id, out OpenFPS.Sound.VehicleBodyShell body)
        {
            if (_index.TryGetValue(id, out int i)) { body = Poses[i].Body; return true; }
            body = null!;
            return false;
        }
    }

    /// <summary>
    /// The vehicles of <paramref name="world"/> within <see cref="RangeMetres"/> of <paramref name="listener"/>
    /// (the nearest <see cref="MaxVehicles"/>), each as its kind's shell at its pose. Anything that is not a
    /// vehicle, or has no cabin and no body to mesh, is left out.
    /// </summary>
    public static Snapshot Of(IAcousticWorld world, Vector3 listener)
    {
        List<(float D2, TileSceneSet.VehiclePose Pose)>? found = null;
        float r2 = RangeMetres * RangeMetres;
        for (int i = 0, n = world.MovingCount; i < n; i++)
        {
            var body = world.MovingAt(i);
            if (!body.Solid || ModelKindTable.KnownVehiclePreset(body.SoundId) is not { } preset) continue;
            float d2 = Vector3.DistanceSquared(body.Position, listener);
            if (d2 > r2) continue;
            OpenFPS.Sound.VehicleBodyShell shell;
            try { shell = MachineRegistry.Shell(preset); }
            catch (Exception) { continue; }
            (found ??= new()).Add((d2, new TileSceneSet.VehiclePose(body.Id, preset, shell, body.Position, body.Rotation)));
        }
        if (found == null) return Snapshot.Empty;
        found.Sort((a, b) => a.D2.CompareTo(b.D2));
        int count = Math.Min(MaxVehicles, found.Count);
        var poses = new TileSceneSet.VehiclePose[count];
        for (int i = 0; i < count; i++) poses[i] = found[i].Pose;
        return new Snapshot(poses);
    }

    /// <summary>
    /// Where a sound of vehicle <paramref name="id"/>'s own comes out of its body toward an ear, if the body is in
    /// the scene: the point <paramref name="at"/> (world) carried on, straight toward <paramref name="ear"/>, to
    /// the outside of the shell and <see cref="OpenFPS.Geometry.BodyShell.SourceClearance"/> past it. A voice is
    /// the whole vehicle's, from its engine bay, its pipes and its tyres, and each of those has its own way out;
    /// the way toward the ear is the one it is heard by, so the shell takes nothing off its own voice from any side
    /// (what is behind the body is still behind it for every other source). A point already outside stays. The
    /// point in the vehicle's own frame comes with it: the worker places it from the pose it traces, which is not
    /// this frame's.
    /// </summary>
    public static bool Outside(Snapshot snap, int id, Vector3 at, Vector3 ear, out Vector3 outside, out Vector3 local)
    {
        outside = at; local = default;
        if (!snap.TryBody(id, out var body) || !snap.TryGet(id, out var pos, out var rot)) return false;
        var turn = Quaternion.Inverse(rot);
        var from = Vector3.Transform(at - pos, turn);
        var to = Vector3.Transform(ear - pos, turn);
        var shell = body.Shell;
        local = from;
        if (shell.Contains(from))
        {
            var way = to - from;
            float length = way.Length();
            if (length < 1e-3f) local = shell.Outside(from);
            else
            {
                way /= length;
                // Out of the shell by the way to the ear: a step at a time (the body is under 20 m), then bisected.
                float lo = 0f, hi = -1f;
                for (float t = 0.1f; t <= MathF.Min(length, 24f); t += 0.1f)
                {
                    if (shell.Contains(from + way * t)) lo = t; else { hi = t; break; }
                }
                if (hi < 0f) local = shell.Outside(from);
                else
                {
                    for (int i = 0; i < 8; i++)
                    {
                        float mid = 0.5f * (lo + hi);
                        if (shell.Contains(from + way * mid)) lo = mid; else hi = mid;
                    }
                    local = from + way * (hi + OpenFPS.Geometry.BodyShell.SourceClearance);
                }
            }
        }
        outside = pos + Vector3.Transform(local, rot);
        return true;
    }
}
