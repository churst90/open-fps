using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Sound;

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
    /// The trailers' shells by preset, made once: the stage-5 recipe needs no engine or parts list.
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, VehicleBodyShell> TrailerShells =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The trailer's closed-box shell from the stage-5 recipe (docs/TRAILER.md section 6 stage 5).</summary>
    internal static VehicleBodyShell TrailerShell(string preset)
        => TrailerShells.GetOrAdd(preset, static p => VehicleBodyShell.ForTrailer(TrailerProfile.ByName(p)));

    /// <summary>
    /// The trailer shell's crossing gains per mixer band: the stage-5 recipe's aluminium skin on the sides,
    /// ends and roof and its oak floor, combined by area as one crossing of the closed box. The 1.0668 m
    /// underside is open air, which the detour under the box carries (VehicleShadow.Detour).
    /// </summary>
    internal static (float Low, float Mid, float High) TrailerCrossingGains(string preset)
        => TrailerGains.GetOrAdd(preset, static p =>
        {
            var shell = TrailerShell(p);
            var spec = shell.Shell.Spec;
            var section = spec.Sections[0];
            float length = section.ToZ - section.FromZ;
            float width = spec.Width;
            float height = section.Top - spec.Underside;
            double total = 0, low = 0, mid = 0, high = 0;
            void Add(double area, MaterialProperties material, float thickness, float a, float b)
            {
                var g = WallTransmission.PanelBandGains(material, thickness, a, b, WallBuild.Solid);
                total += area;
                low += area * g.Low * g.Low;
                mid += area * g.Mid * g.Mid;
                high += area * g.High * g.High;
            }
            var panel = AcousticRegistry.GetProperties(shell.MaterialOf(BodyFace.Panel));
            var floor = AcousticRegistry.GetProperties(shell.MaterialOf(BodyFace.Floor));
            Add(2 * height * length, panel, TrailerBodySpec.AluminiumSheetThicknessMetres, height, length);
            Add(2 * height * width, panel, TrailerBodySpec.AluminiumSheetThicknessMetres, height, width);
            Add(width * length, panel, TrailerBodySpec.AluminiumSheetThicknessMetres, width, length);
            Add(width * length, floor, TrailerBodySpec.FloorThicknessMetres, width, length);
            double inv = 1.0 / Math.Max(1e-6, total);
            return (MathF.Sqrt((float)(low * inv)), MathF.Sqrt((float)(mid * inv)), MathF.Sqrt((float)(high * inv)));
        });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (float Low, float Mid, float High)> TrailerGains =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The trailer shell's crossing loss in dB per mixer band, the inverse of its gains.</summary>
    internal static (float Low, float Mid, float High) TrailerCrossingLossDb(string preset)
    {
        var g = TrailerCrossingGains(preset);
        static float Db(float gain) => 20f * MathF.Log10(MathF.Max(1e-9f, gain));
        return (Db(g.Low), Db(g.Mid), Db(g.High));
    }

    /// <summary>
    /// The vehicles of <paramref name="world"/> within <see cref="RangeMetres"/> of <paramref name="listener"/>
    /// (the nearest <see cref="MaxVehicles"/>), each as its kind's shell at its pose. Anything that is not a
    /// vehicle or a trailer, or has no body to mesh, is left out.
    /// </summary>
    public static Snapshot Of(IAcousticWorld world, Vector3 listener)
    {
        List<(float D2, TileSceneSet.VehiclePose Pose)>? found = null;
        float r2 = RangeMetres * RangeMetres;
        for (int i = 0, n = world.MovingCount; i < n; i++)
        {
            var body = world.MovingAt(i);
            if (!body.Solid) continue;
            string kind;
            VehicleBodyShell shell;
            if (ModelKindTable.KnownVehiclePreset(body.SoundId) is { } preset)
            {
                try { shell = MachineRegistry.Shell(preset); }
                catch (Exception) { continue; }
                kind = preset;
            }
            else if (ModelKindTable.KnownTrailerPreset(body.SoundId) is { } trailer)
            {
                try { shell = TrailerShell(trailer); }
                catch (Exception) { continue; }
                kind = trailer;
            }
            else continue;
            float d2 = Vector3.DistanceSquared(body.Position, listener);
            if (d2 > r2) continue;
            (found ??= new()).Add((d2, new TileSceneSet.VehiclePose(body.Id, kind, shell, body.Position, body.Rotation)));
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
    /// (what is behind the body is still behind it for every other source). It is carried from where the line
    /// last leaves the shell, so a point already outside with the body in the way (a truck's stack over its roof,
    /// heard from behind) comes round as one inside does, and a line that leaves the bonnet and crosses the cabin
    /// is not stopped by the cabin. A line that only passes near the body is carried as one that crosses it: the
    /// worker probes round the point (<see cref="AsyncAcousticWorker"/>, 0.8 of the clearance), and a tailpipe
    /// whose line grazed the back corner was heard 0.81 through its own body at that bearing and clear a degree
    /// either side, which is how Sean's pickup flipped (Resonance's traffic report 1.3). A point outside with the
    /// body not near the way stays. The point in the vehicle's own frame comes with it: the worker places it from
    /// the pose it traces, which is not this frame's.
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
        if (shell.Contains(to))
        {
            // An ear in the body has no outside way to it; a point in the body comes out by the nearest.
            if (shell.Contains(from)) local = shell.Outside(from);
        }
        else
        {
            // Where the line last leaves the shell grown by the clearance is the clearance off every face of it.
            float t = LastExit(shell, from, to, OpenFPS.Geometry.BodyShell.SourceClearance);
            if (t >= 0f) local = from + (to - from) * t;
        }
        outside = pos + Vector3.Transform(local, rot);
        return true;
    }

    /// <summary>
    /// How far along the straight line from <paramref name="p"/> to <paramref name="q"/> (shell's own frame) it last
    /// leaves <paramref name="shell"/> grown by <paramref name="margin"/> on every side, 0 at <paramref name="p"/> and
    /// 1 at <paramref name="q"/>, or -1 when it never meets it. With <paramref name="q"/> outside, the line is that
    /// clear of the body from there on, wherever
    /// <paramref name="p"/> is: inside, or outside with the body between it and <paramref name="q"/> (a stack over the
    /// roof heard from behind). Kept here rather than on the shell: Geometry is among the wire hash's sources, and
    /// this is the client's alone.
    /// </summary>
    public static float LastExit(OpenFPS.Geometry.BodyShell shell, Vector3 p, Vector3 q, float margin = 0f)
    {
        var spec = shell.Spec;
        var d = q - p;
        float w = spec.Width * 0.5f + margin;
        float last = -1f;
        // The shell is its lengths' boxes together, and grown it is their grown boxes together, so the line last
        // leaves it where it last leaves any of them.
        foreach (var sec in spec.Sections)
        {
            float t0 = 0f, t1 = 1f;
            if (Slab(p.X, d.X, -w, w, ref t0, ref t1) && Slab(p.Y, d.Y, spec.Underside - margin, sec.Top + margin, ref t0, ref t1)
                && Slab(p.Z, d.Z, sec.FromZ - margin, sec.ToZ + margin, ref t0, ref t1))
                last = MathF.Max(last, t1);
        }
        return last;
    }

    /// <summary>Narrows [t0, t1] to where the line is between <paramref name="lo"/> and <paramref name="hi"/> on one
    /// axis; false if it never is.</summary>
    private static bool Slab(float from, float d, float lo, float hi, ref float t0, ref float t1)
    {
        if (MathF.Abs(d) < 1e-9f) return from >= lo && from <= hi;
        float a = (lo - from) / d, b = (hi - from) / d;
        if (a > b) (a, b) = (b, a);
        t0 = MathF.Max(t0, a);
        t1 = MathF.Min(t1, b);
        return t0 <= t1;
    }
}
