using System.Numerics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core.Nature;

namespace OpenFPS.Audio.Fmod;

/// <summary>
/// What the litter survey (MovingLitter, game thread) and a litter voice (the render pool) share: one slot per
/// moving cell near the listener. The survey writes the cell's moving leaves, its air and how far its leaves are;
/// the voice writes back the level it is measuring, which the survey places it by.
/// </summary>
public sealed class LitterFeed
{
    private float _moving, _air, _near = 1f, _far = 1f, _reference = 1f, _levelDb = float.NaN;

    /// <summary>The cell's leaves moving now (LitterSynth.MovingLeaves).</summary>
    public float MovingLeaves { get => Volatile.Read(ref _moving); set => Volatile.Write(ref _moving, value); }

    /// <summary>m/s, the air at the layer's lift height over the cell.</summary>
    public float AirSpeed { get => Volatile.Read(ref _air); set => Volatile.Write(ref _air, value); }

    /// <summary>The nearest and furthest of the cell's leaves from the ear, m.</summary>
    public float NearMetres { get => Volatile.Read(ref _near); set => Volatile.Write(ref _near, value); }
    public float FarMetres { get => Volatile.Read(ref _far); set => Volatile.Write(ref _far, value); }

    /// <summary>The distance the voice is placed at, m: it renders pressure at the ear times this, the level at a
    /// metre of a source the mixer places this far off with this extent (RainPatch.ReferenceDistance).</summary>
    public float ReferenceDistance { get => Volatile.Read(ref _reference); set => Volatile.Write(ref _reference, value); }

    /// <summary>The level the voice is rendering at, dB at a metre: NaN until it has measured anything.</summary>
    public float LevelDb { get => Volatile.Read(ref _levelDb); set => Volatile.Write(ref _levelDb, value); }
}

/// <summary>The litter slots, and the keys their voices are made from ("litter:2").</summary>
public static class LitterFeeds
{
    public const string KeyPrefix = "litter:";

    /// <summary>The moving cells heard at once, the loudest for their distance (MovingLitter): standing in a
    /// cell, it and the three it borders nearest are the ground within one cell of the ear.</summary>
    public const int Slots = 4;

    /// <summary>The things heard on dry leaves at once, the nearest for their rate (MovingLitter): tyres crushing
    /// them (docs/SNOW_AND_TRACTION.md 3), in the slots after the cells'.</summary>
    public const int ContactSlots = 2;

    /// <summary>Every slot, the cells' and the contacts'.</summary>
    public const int AllSlots = Slots + ContactSlots;

    public static readonly LitterFeed[] Feed = MakeFeeds();

    private static LitterFeed[] MakeFeeds()
    {
        var f = new LitterFeed[AllSlots];
        for (int i = 0; i < AllSlots; i++) f[i] = new LitterFeed();
        return f;
    }

    public static string Key(int slot) => KeyPrefix + slot.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static bool TryParse(string key, out int slot)
    {
        slot = -1;
        return key.StartsWith(KeyPrefix, StringComparison.Ordinal)
               && int.TryParse(key.AsSpan(KeyPrefix.Length), System.Globalization.NumberStyles.Integer,
                               System.Globalization.CultureInfo.InvariantCulture, out slot)
               && slot >= 0 && slot < AllSlots;
    }
}

/// <summary>
/// One moving cell of leaf litter as a voice (<see cref="LitterSynth"/>; the cells come from MovingLitter).
///
/// Like rain it has no one declared level: it measures its own output over <see cref="LevelSeconds"/>, renders
/// at a fixed reference to sit in full scale, and publishes the measured level for the survey to place it by.
/// </summary>
public sealed class LitterVoiceState : PhysicalVoiceState
{
    /// <summary>dB at a metre: what the measured level is rendered at.</summary>
    public const float ReferenceDb = 60f;

    /// <summary>The room its peaks need over the measured level, dB: the 10 ms peaks over the level as this voice
    /// measures it, in the lab's gusts (--litter), reach 33 dB at the 99.9th percentile when a 9 m/s gust moves a few
    /// leaves half a metre off; with the game's nearest leaves at the ear's height, 27.</summary>
    public const float HeadroomDb = 35f;

    public const float LevelSeconds = 1.5f;

    private const float ReferencePascals = 20e-6f * 1000f;            // 60 dB
    /// <summary>10 dB at a metre as a mean square, near the threshold of hearing: under it the voice plays quieter
    /// than its reference rather than being lifted, so a few leaves at the start of a gust stay a few quiet leaves.</summary>
    internal const float FloorMeanSquare = 20e-6f * 20e-6f * 10f;

    private readonly LitterFeed _feed;
    public readonly LitterSynth Synth;
    private double _meanSquare;
    private long _measured;
    private float _norm, _reference = 1f;
    private readonly float _alpha;

    public LitterVoiceState(LitterFeed feed, float sampleRate, int seed)
        : base(ReferenceDb, sampleRate, HeadroomDb)
    {
        _feed = feed;
        Synth = new LitterSynth(sampleRate, seed);
        _alpha = 1f / (LevelSeconds * sampleRate);
    }

    protected override void Control(float seconds, float dt)
    {
        Synth.MovingLeaves = _feed.MovingLeaves;
        Synth.AirSpeed = _feed.AirSpeed;
        Synth.NearMetres = _feed.NearMetres;
        Synth.FarMetres = _feed.FarMetres;
        Synth.Control(dt);
        _reference = MathF.Max(1f, _feed.ReferenceDistance);
        if (_measured > 0)
        {
            double ms = Math.Max(FloorMeanSquare, _meanSquare);
            _norm = (float)(ReferencePascals / Math.Sqrt(ms));
            _feed.LevelDb = (float)(10.0 * Math.Log10(ms / (20e-6 * 20e-6)));
        }
    }

    protected override float StepSynth()
    {
        float x = Synth.Next() * _reference;
        // A running mean that starts as the plain mean of what there is, so the first second is not measured
        // against the silence before it.
        double a = Math.Max(_alpha, 1.0 / ++_measured);
        _meanSquare += (x * (double)x - _meanSquare) * a;
        return x * _norm;
    }

    protected override void PushListener(Vector3 frame) { }
}
