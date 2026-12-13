using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Sound;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The audio update moved off the game loop (docs/EFFICIENCY.md, the stage after 11): the loop publishes one
/// immutable handoff and every call it makes on the audio side is a command applied, in call order, before the audio
/// update thread's next pass. Driven frame for frame, the old inline path and the handoff with the thread must tell
/// the mixer the same thing, line for line: snapshots, another body's step and landing, your own, a forget, and a
/// voice. The stream is EmitterStreamReplayTests'.
/// </summary>
public class AudioHandoffTests
{
    private readonly ITestOutputHelper _o;
    public AudioHandoffTests(ITestOutputHelper o) => _o = o;

    [Fact]
    public void TheHandoffAndTheAudioUpdateThreadTellTheMixerTheSameStream()
    {
        var inline = Replay.RunScript(LoopCalls, threaded: false);
        var threaded = Replay.RunScript(LoopCalls, threaded: true);
        var a = EmitterStreamReplayTests.Expand(inline.Mixer.Lines);
        var b = EmitterStreamReplayTests.Expand(threaded.Mixer.Lines);

        Assert.True(a.Count > 20, $"the script made only {a.Count} stream line(s)");
        Assert.Contains(a, l => l.Contains(" Play "));
        Assert.Contains(a, l => l.Contains("Footstep") || l.Contains("step"));
        Assert.True(threaded.Audio.LabCommandsRun > 0, "no loop call was applied by the audio update thread");
        Assert.Equal(a.Count, b.Count);
        for (int i = 0; i < a.Count; i++)
            Assert.True(a[i] == b[i], $"line {i + 1} differs:\n  inline:   {a[i]}\n  threaded: {b[i]}");
        _o.WriteLine($"{a.Count} stream lines, {threaded.Audio.LabCommandsRun} command(s), "
                   + $"waited {threaded.Audio.LabCommandWaitLastMs:F2} ms last and {threaded.Audio.LabCommandWaitWorstMs:F1} ms at most");
    }

    /// <summary>
    /// Everybody else's steps moved with the audio update too: started on the thread, fed the same snapshots a
    /// tick apart, they are the same feet at the same places on the same frames as on the loop. The whole reason
    /// OtherBodies could move is that this stream does not shift by a frame or a centimetre.
    /// </summary>
    [Fact]
    public void AnotherBodysStepsAreTheSameOnTheAudioUpdateThread()
    {
        var inline = Steps(threaded: false);
        var threaded = Steps(threaded: true);
        Assert.True(inline.Count >= 3, $"seven metres of walking produced {inline.Count} step(s)");
        Assert.Equal(inline.Count, threaded.Count);
        for (int i = 0; i < inline.Count; i++)
            Assert.True(inline[i] == threaded[i], $"step {i + 1} differs:\n  inline:   {inline[i]}\n  threaded: {threaded[i]}");
        _o.WriteLine($"{inline.Count} steps, frame for frame");
    }

    /// <summary>A body walks past the listener for two seconds; every step it made, by frame, place and slope.</summary>
    private static List<(int Frame, Vector3 Position, StepSlope Slope, int Body)> Steps(bool threaded)
    {
        var h = new ClientAudioHarness(soundsPath: TestPaths.Sounds(), threaded: threaded);
        h.AddWall(9201, new Vector3(0f, -0.25f, 0f), new Vector3(200f, 0.5f, 200f), "Concrete");
        const int walker = 9202;
        h.World.RegisterDefinition(new EntityDefinition
        {
            EntityId = walker,
            Type = EntityType.Player,
            Moves = true,
            Transform = new Transform
            {
                Position = new Vector3(0f, 0f, -3f), Rotation = Quaternion.Identity,
            },
            Collider = new ColliderComponent
            {
                Shape = ColliderShape.Box, Size = new Vector3(0.6f, 1.8f, 0.6f), IsSolid = true,
            },
            Material = new MaterialComponent { Material = "Concrete", Variant = "0" },
        });
        var clock = new SteppedAudioClock { Now = h.Now };
        var others = new OtherBodies { Clock = clock };
        int frame = 0;
        var steps = new List<(int, Vector3, StepSlope, int)>();
        others.OnStepTriggered += (p, _, _, s, body) => steps.Add((frame, p, s, body));
        others.OnStepTriggered += h.Audio.OnPlayerFootstep;
        if (threaded) h.Audio.Bodies = others;
        var at = new Vector3(0f, 0f, -3f);
        try
        {
            for (int f = 0; f < 120; f++)
            {
                frame = f;
                at += new Vector3(0f, 0f, 1.4f / 60f);
                h.World.SyncState(new[]
                {
                    new EntityState
                    {
                        EntityId = walker,
                        Transform = QuantizedTransform.FromTransform(
                            new Transform { Position = at, Rotation = Quaternion.Identity }),
                        LinearVelocity = new Vector3(0f, 0f, 1.4f),
                    },
                });
                // The same clock the game gives OtherBodies, stepped to the frame both paths are doing.
                clock.Now = h.Now + 1.0 / ClientAudioSystem.UpdateHz;
                if (!threaded) others.Update(h.World.GetSnapshot(), -1);
                h.Tick();
            }
        }
        finally
        {
            h.Audio.Dispose();
        }
        return steps;
    }

    /// <summary>One frame's calls as the loop makes them: a moving car, a walker's step and landing, your own step
    /// and landing, a voice off the wire, a reference voice and a thing forgotten.</summary>
    private static void LoopCalls(Replay r)
    {
        r.Wall(9101, new Vector3(0f, 1.5f, -4f), new Vector3(8f, 3f, 0.3f), "Brick");
        r.Wall(9102, new Vector3(0f, -0.1f, 0f), new Vector3(40f, 0.2f, 40f), "Asphalt");
        r.Fixture(9103, "foliage:park_tree", true, new Vector3(6f, 0f, 6f), 90f, 1f);
        r.Fixture(9104, "machine:ac_condenser", true, new Vector3(5f, 0.5f, 2f), 120f, 1f);
        r.Car(9105, "i4_economy", new Vector3(0f, 0.2f, 6f), new Vector3(0f, 0f, 4f));
        r.Person(9106, new Vector3(3f, 0f, 8f));
        var feet = new Vector3(0f, 0.1f, 0f);
        r.Listener(feet, Vector3.Zero, 0f);

        const int talker = 9106;
        var encoder = new OpenFPS.Client.Core.Platform.VoiceFrameEncoder();
        ushort sequence = 1;
        var block = new float[(int)(OpenFPS.Client.Core.Platform.VoiceCodec.Rate / ClientAudioSystem.UpdateHz)];
        long sample = 0;
        for (int f = 0; f < 90; f++)
        {
            r.Listener(feet, Vector3.Zero, 0f);
            r.Move(9105, new Vector3(0f, 0.2f, 6f + f * 0.1f), new Vector3(0f, 0f, 4f));
            if (f == 5) r.Audio.OnPlayerFootstep(new Vector3(3f, 0f, 8f + f * 0.02f), "Concrete", "0", StepSlope.Level, 9106);
            if (f == 12)
            {
                r.Audio.OnOwnFootstep(feet, "Asphalt", "0");
                r.Audio.OnOwnLand(feet, "Asphalt", "0");
            }
            if (f == 18) r.Audio.OnPlayerLand(new Vector3(3f, 0f, 8f), "Concrete", "0");
            if (f == 30) r.Audio.ForgetEntity(9104);
            for (int i = 0; i < block.Length; i++, sample++)
                block[i] = 0.3f * MathF.Sin(2f * MathF.PI * 180f * sample / OpenFPS.Client.Core.Platform.VoiceCodec.Rate);
            encoder.Push(block, p => r.Audio.ReceiveVoice(talker, sequence++, p));
            r.Tick();
        }
    }
}
