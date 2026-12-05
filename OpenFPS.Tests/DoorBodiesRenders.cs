using System.Globalization;
using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Geometry;
using OpenFPS.Common.Components;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Makes the listening files for step 11 (docs/PHYSICS_BOUNDARY.md 18.19), only when OPENFPS_DOOR_RENDERS names a folder: each
/// door shut as the server does it with the lever off and on, every sound the server sends rendered by its own model and laid
/// at the tick it was sent, mono at a metre on the doors' own scale (one gain for the whole folder, so levels keep their
/// differences). Not panned: the engine is not run.
/// </summary>
public class DoorBodiesRenders
{
    private const int Rate = 48000;
    private int _n;
    private readonly ITestOutputHelper _out;
    private readonly List<string> _log = new();
    private readonly List<(string Name, float[] Pcm)> _made = new();

    public DoorBodiesRenders(ITestOutputHelper output) { _out = output; AcousticRegistry.Initialize(); }

    private static float[] Render(string key, out float db)
    {
        db = 0;
        if (key.StartsWith(KnobDoor.KeyPrefix)) return KnobDoor.RenderKey(key, Rate, out db);
        if (key.StartsWith(PushBarDoor.KeyPrefix)) return PushBarDoor.RenderKey(key, Rate, out db);
        if (key.StartsWith(GlassDoor.KeyPrefix)) return GlassDoor.RenderKey(key, Rate, out db);
        return Array.Empty<float>();
    }

    private void Lay(string name, IEnumerable<(int Tick, string Label, IReadOnlyList<TransientSound> Sounds)> heard, int fromTick)
    {
        var laid = new List<(double At, float[] Pcm, string Key)>();
        foreach (var (tick, label, sounds) in heard)
            foreach (var s in sounds)
            {
                if (string.IsNullOrEmpty(s.SynthKey)) continue;
                var pcm = Render(s.SynthKey, out float db);
                if (pcm.Length == 0) continue;
                float g = MathF.Pow(10f, db / 20f);
                laid.Add(((tick - fromTick) / 30.0, pcm.Select(x => x * g).ToArray(), $"{label}:{s.SynthKey}"));
            }
        if (laid.Count == 0) { _log.Add($"{name}: no sounds"); return; }
        int length = (int)(laid.Max(l => l.At * Rate + l.Pcm.Length)) + Rate / 2;
        var mix = new float[length];
        foreach (var l in laid)
        {
            int at = (int)(l.At * Rate);
            for (int i = 0; i < l.Pcm.Length; i++) mix[at + i] += l.Pcm[i];
        }
        _made.Add((name, mix));
        foreach (var l in laid) _log.Add($"{name}: at {l.At:F2} s  {l.Key}");
    }

    private void Save(string dir)
    {
        Directory.CreateDirectory(dir);
        // One gain for each kind of door (the push-bar's steel is far louder than a hollow door's knob), so the files of one kind
        // keep their differences and each kind can be heard.
        foreach (var group in _made.GroupBy(m => m.Name.Split('-')[0]))
        {
            float loudest = 1e-9f;
            foreach (var (_, pcm) in group) foreach (float x in pcm) loudest = Math.Max(loudest, Math.Abs(x));
            float gain = 0.89f / loudest;
            foreach (var (name, pcm) in group)
            {
                using var w = new BinaryWriter(File.Create(Path.Combine(dir, name + ".wav")));
                w.Write("RIFF"u8); w.Write(36 + pcm.Length * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
                w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(pcm.Length * 2);
                foreach (float x in pcm) w.Write((short)Math.Clamp(x * gain * 32767f, -32768f, 32767f));
            }
            _log.Add($"gain for {group.Key}: {gain:E3} on the doors' own scale (a pascal at a metre is {gain:E3} of full scale per unit)");
        }
        File.WriteAllLines(Path.Combine(dir, "events.txt"), _log);
    }

    [Fact]
    public void MakeTheListeningFiles()
    {
        string? dir = System.Environment.GetEnvironmentVariable("OPENFPS_DOOR_RENDERS");
        if (string.IsNullOrEmpty(dir)) return;
        bool was = BodyWorldSystem.DoorBodies;
        try
        {
            foreach (bool on in new[] { false, true })
            {
                BodyWorldSystem.DoorBodies = on;
                string tag = on ? "on" : "off";
                DoorSystem.HandLatchSpeedFor = null;

                using (var rig = new DoorBodiesTests.Rig(Path.Combine(Path.GetTempPath(), $"openfps-doorrender-{Guid.NewGuid():N}")))
                {
                    Closer(rig, "steel_door", $"pushbar-closer-{tag}");
                    Closer(rig, "glass_pull_door", $"glass-pull-closer-{tag}");
                    Held(rig, "steel_door", $"pushbar-held-then-released-{tag}");
                    foreach (var how in new[] { KnobDoor.Shut.Gentle, KnobDoor.Shut.Normal, KnobDoor.Shut.Hard })
                    {
                        DoorSystem.HandLatchSpeedFor = KnobDoor.StrikeSpeed(how);
                        Hand(rig, "door", $"knob-hand-{how.ToString().ToLowerInvariant()}-{tag}");
                    }
                    DoorSystem.HandLatchSpeedFor = null;
                }
            }
            Save(dir);
            foreach (var l in _log) _out.WriteLine(l);
        }
        finally { BodyWorldSystem.DoorBodies = was; DoorSystem.HandLatchSpeedFor = null; }
    }

    private void Closer(DoorBodiesTests.Rig rig, string prefab, string name)
    {
        var door = rig.Door(prefab, 6f * _n++, -20f);
        rig.Tick();
        rig.D(door).Openness = 1f; rig.D(door).Target = 1f;
        DoorSystem.Settle(rig.World, door);
        for (int i = 0; i < 10; i++) rig.Tick();
        rig.Heard.Clear();
        int from = rig.Ticks;
        rig.D(door).Target = 0f; rig.D(door).SelfClosing = true;
        for (int i = 0; i < 400 && rig.D(door).Openness > 0f; i++) rig.Tick();
        for (int i = 0; i < 10; i++) rig.Tick();
        _log.Add($"{name}: shut after {(rig.Ticks - from - 10) / 30.0:F2} s");
        Lay(name, rig.Heard.ToList(), from);
        rig.Doors.Forget(rig.World, door.Id);
    }

    private void Hand(DoorBodiesTests.Rig rig, string prefab, string name)
    {
        var door = rig.Door(prefab, 6f * _n++, -20f);
        rig.Tick();
        DoorSystem.Set(rig.World, door, open: true);
        for (int i = 0; i < 150 && rig.D(door).Openness < 1f; i++) rig.Tick();
        for (int i = 0; i < 20; i++) rig.Tick();
        rig.Heard.Clear();
        int from = rig.Ticks;
        DoorSystem.Set(rig.World, door, open: false);
        for (int i = 0; i < 300 && rig.D(door).Openness > 0f; i++) rig.Tick();
        for (int i = 0; i < 10; i++) rig.Tick();
        Lay(name, rig.Heard.ToList(), from);
        rig.Doors.Forget(rig.World, door.Id);
    }

    private void Held(DoorBodiesTests.Rig rig, string prefab, string name)
    {
        var door = rig.Door(prefab, 6f * _n++, -20f);
        rig.Tick();
        rig.D(door).Openness = 1f; rig.D(door).Target = 1f;
        DoorSystem.Settle(rig.World, door);
        for (int i = 0; i < 10; i++) rig.Tick();
        DoorSystem.Doorway(rig.World, door, out var centre, out _);
        var person = rig.World.Create(
            new PlayerComponent { ConnectionId = 7, Username = "cody" }, EntityType.Player,
            new Transform { Position = centre, Rotation = Quaternion.Identity }, new Velocity(),
            new MaterialComponent { Material = "Generic" }, new NameComponent { Name = "cody" },
            new ColliderComponent { Shape = ColliderShape.Cylinder, Size = new Vector3(0.6f, 1.8f, 0.6f), IsSolid = true });
        rig.Heard.Clear();
        int from = rig.Ticks;
        rig.D(door).Target = 0f; rig.D(door).SelfClosing = true;
        for (int i = 0; i < 90; i++) rig.Tick();
        rig.World.Get<Transform>(person).Position = centre + new Vector3(20f, 0f, 0f);
        for (int i = 0; i < 400 && rig.D(door).Openness > 0f; i++) rig.Tick();
        for (int i = 0; i < 10; i++) rig.Tick();
        _log.Add($"{name}: held 3.0 s then shut after {(rig.Ticks - from - 10) / 30.0:F2} s in all");
        Lay(name, rig.Heard.ToList(), from);
        rig.World.Destroy(person);
        rig.Doors.Forget(rig.World, door.Id);
    }
}
