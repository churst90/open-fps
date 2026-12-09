using System.Numerics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;

namespace OpenFPS.Audio.Fmod;

/// <summary>
/// A loose thing sliding on a floor (LooseContacts, docs/CONTACT_IN_TIME.md stage 7): its contact solved sample by
/// sample on the render pool, dragged at the slip the server sends (ContactSlides, the emitter's PowerLever). It
/// plays the head its level was measured on, then the solver on from there.
/// </summary>
public sealed class ContactVoiceState : PhysicalVoiceState
{
    /// <summary>The slip the server last sent, m/s. Game thread writes.</summary>
    public volatile float TargetSlip;

    /// <summary>How fast the drag follows the slip sent, seconds: the server's tick, so a slip that falls between two
    /// ticks is a slope, not a step the solver would hear as a jerk of the hand.</summary>
    public const float SlipSeconds = 0.05f;

    /// <summary>The solver renders in blocks this long, samples at its own rate.</summary>
    private const int BlockSamples = 256;

    private readonly LooseContacts.Slide _slide;
    private readonly float[] _block = new float[BlockSamples];
    private int _blockAt = BlockSamples;
    private int _headAt;
    private int _quiet;
    private readonly double _step;
    private double _frac;
    private float _a, _b;
    private float _slip;

    /// <summary>A slide's voice from its key, or null for a key that is not one. Heavy: the solver settles and renders
    /// its head (LooseContacts.Begin).</summary>
    public static ContactVoiceState? Begin(string key, float sampleRate)
    {
        OpenFPS.Audio.Core.PlacementThread.Heavy("A slide's solver");
        return LooseContacts.Begin(key) is { } slide ? new ContactVoiceState(slide, sampleRate) : null;
    }

    private ContactVoiceState(LooseContacts.Slide slide, float sampleRate)
        : base(slide.LevelDb, sampleRate, LooseContacts.PeakHeadroomDb)
    {
        _slide = slide;
        _slip = TargetSlip = slide.StartSlip;
        _step = ContactSolver.SampleRate / (double)sampleRate;
        // The base discards its warm-up: silence for that long, so the head is heard from its start.
        _quiet = (int)(WarmupSeconds * sampleRate);
    }

    protected override void PushListener(Vector3 frame) { }

    protected override void Control(float seconds, float dt)
    {
        float target = Running ? MathF.Max(0f, TargetSlip) : 0f;
        _slip += (target - _slip) * (1f - MathF.Exp(-dt / SlipSeconds));
        _slide.Solver.Drag(_slip);
    }

    protected override float StepSynth()
    {
        if (_quiet > 0) { _quiet--; return 0f; }
        // Linear from the solver's rate to the mixer's, which is the same at 48 kHz.
        _frac += _step;
        while (_frac >= 1.0)
        {
            _a = _b;
            _b = NextSolved();
            _frac -= 1.0;
        }
        return _a + (_b - _a) * (float)_frac;
    }

    private float NextSolved()
    {
        if (_headAt < _slide.Head.Length) return _slide.Head[_headAt++];
        if (_blockAt == BlockSamples)
        {
            _slide.Solver.Render(_block);
            _blockAt = 0;
        }
        return _block[_blockAt++];
    }
}
