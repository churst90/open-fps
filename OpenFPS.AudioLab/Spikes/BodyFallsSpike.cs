using System.Globalization;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Common;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Server.Systems;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Hearing;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --body-falls [out=DIR]
///
/// A person as eleven parts going down (docs/PHYSICS_BOUNDARY.md 18.16): killed standing on concrete, grass and carpet, going
/// down a short stair, falling against a wall, and a hit that only jolts. Each fall is every part's real contact through the
/// drop law the server uses (BodyFallsSpike repeats what PeopleBodies does), rendered at game level beside the scripted fall
/// (CombatService.BodyFall: knees at half a metre, trunk from a metre 0.45 s later) on the same floor.
/// </summary>
public static class BodyFallsSpike
{
    private const int Rate = TransientSynth.SampleRate;

    private static readonly Vector3 Panel = new(DroppedThings.FloorPanelWidthMetres, DroppedThings.FloorPanelHeightMetres,
                                                DroppedThings.FloorPanelThicknessMetres);

    private sealed record Heard(float Time, string Part, List<TransientSound> Sounds, float Speed);

    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();
        string outDir = args.FirstOrDefault(a => a.StartsWith("out=", StringComparison.Ordinal))?[4..]
            ?? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "openfps-listen", "body-falls");
        Directory.CreateDirectory(outDir);
        var hearing = HearingSettings.FromEnvironment();
        Console.WriteLine($"Body falls: game level, compression {hearing.Compression:F2}; writing to {outDir}\n");
        Console.WriteLine("  file                                      secs   peak   rms  clip  nan  impacts (s:knock dB/peak dBFS)");

        int bad = 0;
        int n = 0;
        foreach (var floor in new[] { "Concrete", "Grass", "Carpet" })
        {
            n++;
            var fall = Fall(floor, Scene.Flat, walking: 0f);
            bad += Output(outDir, $"{n:00}-parts-shot-standing-on-{floor.ToLowerInvariant()}.wav", fall, hearing);
            bad += Output(outDir, $"{n:00}-scripted-shot-standing-on-{floor.ToLowerInvariant()}.wav", Scripted(floor), hearing);
        }
        n++;
        bad += Output(outDir, $"{n:00}-parts-shot-while-walking-on-concrete.wav", Fall("Concrete", Scene.Flat, walking: 1.4f), hearing);
        n++;
        bad += Output(outDir, $"{n:00}-parts-shot-on-a-stair-of-concrete.wav", Fall("Concrete", Scene.Stair, walking: 1.0f), hearing);
        bad += Output(outDir, $"{n:00}-scripted-shot-on-a-stair-of-concrete.wav", Scripted("Concrete"), hearing);
        n++;
        bad += Output(outDir, $"{n:00}-parts-shot-against-a-wall-of-concrete.wav", Fall("Concrete", Scene.Wall, walking: 1.4f), hearing);
        bad += Output(outDir, $"{n:00}-scripted-shot-against-a-wall-of-concrete.wav", Scripted("Concrete"), hearing);
        n++;
        var jolt = Jolt("Concrete", impulse: 3f);
        Console.WriteLine($"\n  A bullet's momentum (3 N s) on the upper arm: {jolt.Count} impact(s) heard. The jolt moves a limb in air; "
                        + "the bullet's own hit is a separate sound, so there is nothing to render unless a part touched another or the floor.");
        if (jolt.Count > 0) bad += Output(outDir, $"{n:00}-parts-light-hit-jolt.wav", jolt, hearing);
        var shove = Jolt("Concrete", impulse: 60f);
        Console.WriteLine($"  A shove (60 N s, 0.75 m/s to the body) that staggers and does not fell: {shove.Count} impact(s) heard.");
        if (shove.Count > 0) bad += Output(outDir, $"{n + 1:00}-parts-shove-stagger.wav", shove, hearing);
        return bad == 0 ? 0 : 1;
    }

    private enum Scene { Flat, Stair, Wall }

    private static BodyWorld Make(string floor, Scene scene, out float height, out float z)
    {
        var world = new BodyWorld { ReportContacts = true };
        height = 0f;
        z = 0f;
        int slab = world.AddBox(new Vector3(6f, 0.1f, 6f));
        world.Add(slab, BodyMotion.Static, new Vector3(0f, -0.1f, 0f), Quaternion.Identity, floor);
        if (scene == Scene.Stair)
        {
            // Four steps of 0.18 m by 0.28 m going down along +Z; the person stands on the top one.
            for (int i = 0; i < 4; i++)
            {
                float top = (4 - i) * 0.18f;
                int step = world.AddBox(new Vector3(1.2f, top / 2f, 0.14f));
                world.Add(step, BodyMotion.Static, new Vector3(0f, top / 2f, i * 0.28f), Quaternion.Identity, floor);
            }
            height = 4 * 0.18f;
            z = 0f;
        }
        if (scene == Scene.Wall)
        {
            int wall = world.AddBox(new Vector3(3f, 1.5f, 0.1f));
            world.Add(wall, BodyMotion.Static, new Vector3(0f, 1.5f, 0.75f), Quaternion.Identity, floor);
        }
        return world;
    }

    /// <summary>The person killed: limp, with the walking speed they had (along +Z), every contact of every part heard.</summary>
    private static List<Heard> Fall(string floor, Scene scene, float walking)
    {
        using var world = Make(floor, scene, out float height, out float z);
        var kit = new RagdollKit(world);
        using var person = new Ragdoll(kit, new Vector3(0f, height + 0.005f, z), 0f, world.NewGroup());
        person.Fall(new Vector3(0f, 0f, walking));
        return Run(world, person, 12f);
    }

    /// <summary>A blow that does not fell: the person holds the pose and the part takes it.</summary>
    private static List<Heard> Jolt(string floor, float impulse)
    {
        using var world = Make(floor, Scene.Flat, out _, out _);
        var kit = new RagdollKit(world);
        using var person = new Ragdoll(kit, new Vector3(0f, 0.005f, 0f), 0f, world.NewGroup());
        var at = new Vector3(0.2f, 1.4f, 0f);
        person.Strike(new Vector3(0f, 0f, impulse), at, Vector3.Zero, out _);
        return Run(world, person, 2f);
    }

    private static List<Heard> Run(BodyWorld world, Ragdoll person, float seconds)
    {
        var contacts = new ContactStream();
        var found = new List<Heard>();
        var plan = person.Plan;
        for (int tick = 0; tick < seconds * 30f; tick++)
        {
            contacts.Begin();
            world.Tick(contacts, () => person.Drive(BodyWorld.StepSeconds));
            contacts.Close();
            if (person.Mode == RagdollMode.Held) person.Follow(person.Feet, person.Yaw, BodyPose.Standing(), 1f / 30f);
            float time = tick / 30f;
            foreach (var contact in contacts.Events)
            {
                if (contact.Phase != ContactPhase.Began || !BodyWorld.IsContactId(contact.Body)) continue;
                int body = BodyWorld.BodyOfContactId(contact.Body);
                if (person.PartOf(body) is not { } part) continue;
                if (BodyWorld.IsContactId(contact.Other) && person.PartOf(BodyWorld.BodyOfContactId(contact.Other)) != null) continue;
                var p = plan[(int)part];
                var shape = p.IsBox
                    ? new ItemShape(ItemShapeKind.Block, p.BoxHalf * 2f)
                    : new ItemShape(ItemShapeKind.Block, new Vector3(2f * p.Radius, 2f * (p.HalfCylinder + p.Radius), 2f * p.Radius));
                var sounds = DroppedThings.Impact(contact, p.MassKg, DroppedThings.FixedMassKg, shape,
                                                  new ItemShape(ItemShapeKind.Block, Panel), struckFixed: true);
                if (sounds.Count > 0) found.Add(new Heard(time, part.ToString(), sounds, contact.ClosingSpeed));
            }
            if (person.AtRest) break;
        }
        return found;
    }

    /// <summary>CombatService.BodyFall as it was: knees from half a metre, the trunk from a metre 0.45 s later and 0.6 m on.</summary>
    private static List<Heard> Scripted(string floor)
    {
        var body = AcousticRegistry.GetProperties("Skin");
        var under = AcousticRegistry.GetProperties(floor);
        float g = Earth.StandardGravity;
        var legs = ImpactAcoustics.Between(body, under, Vector3.Zero, MathF.Sqrt(2f * g * 0.5f), 35f, 5000f, 2f, 2f, 0.2f);
        var trunk = ImpactAcoustics.Between(body, under, new Vector3(0, 0, 0.6f), MathF.Sqrt(2f * g * 1.0f), 40f, 5000f, 2f, 2f, 0.2f)
            .Select(s => { var later = s; later.DelaySeconds += 0.45f; return later; }).ToList();
        legs.AddRange(trunk);
        return new List<Heard> { new(0f, "scripted", legs, MathF.Sqrt(2f * g)) };
    }

    private static int Output(string dir, string name, List<Heard> impacts, HearingSettings hearing)
    {
        float end = impacts.Count == 0 ? 0.5f : impacts.Max(i => i.Time + i.Sounds.Max(s => s.DelaySeconds)) + 3f;
        var mix = new float[(int)(end * Rate)];
        int seed = 1;
        foreach (var impact in impacts)
        {
            foreach (var sound in impact.Sounds)
            {
                var pcm = TransientSynth.Render(sound, seed++);
                float gain = hearing.Place(sound.LevelDb).Gain;
                int at = (int)((impact.Time + sound.DelaySeconds) * Rate);
                for (int i = 0; i < pcm.Length && at + i < mix.Length; i++) mix[at + i] += pcm[i] * gain;
            }
        }
        var times = impacts.Select(i => (i.Time, i.Sounds.Where(s => s.Character == SoundCharacter.Knock).Select(s => s.LevelDb)
            .DefaultIfEmpty(i.Sounds.Max(s => s.LevelDb)).First(), 0f)).ToList();
        int bad = DropsSpike.Write(dir, name, mix, times);
        if (!name.Contains("scripted"))
            Console.WriteLine("      parts heard: " + string.Join(", ", impacts.Select(i => i.Part + " "
                + i.Speed.ToString("0.0", CultureInfo.InvariantCulture) + " m/s")));
        return bad;
    }
}
