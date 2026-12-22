namespace OpenFPS.Sound.Core.Nature;

/// <summary>
/// Dry leaves moving over the ground, from the litter layer (docs/PHYSICS_BOUNDARY.md 18.26).
///
/// A dry leaf the air has lifted off the layer tumbles and hops along it, slower than the air, and its edge
/// strikes the litter about twice a turn: each strike the crown's leaf strike (a tap and the membrane's short
/// ring, <see cref="FoliageSynth.LeafStrike"/>), its force growing with the speed it meets the bed at by the
/// crown's law, its membrane rung higher because a dry leaf is stiffer. A dry leaf is far louder struck than a
/// living one: its level is the game's own leaf footsteps', measured click by click. How many leaves move is the layer's:
/// its aloft share of a patch's cover, the patch's area and a top layer one leaf thick. The air is read live,
/// so the strikes come and go with the gusts inside the layer's one-second step; still air or wet litter moves
/// no leaf and makes no sound. Nothing here is shaped noise: every sound is a strike at the moment it happens.
/// </summary>
public sealed class LitterSynth
{
    /// <summary>A layer one leaf thick of 40 cm² leaves: the top layer the air can reach, leaves a square metre.</summary>
    public const float LeavesPerSquareMetre = 1f / (LeafAreaCm2 * 1e-4f);

    /// <summary>A broadleaf's leaf, cm²: the crown's (FoliageSpec.ParkTree).</summary>
    public const float LeafAreaCm2 = 40f;

    /// <summary>How fast a moving leaf goes against the air at 0.1 m. Unsourced: a leaf tumbling on a bed is
    /// held back by every strike, so it is set well under the air.</summary>
    public const float CreepShare = 0.4f;

    /// <summary>A dry leaf struck at <see cref="DryStrikeSpeed"/>, peak pascals at a metre: the median click in the
    /// footstep bank's leaf takes (ASSETS/SOUNDS/FOOTSTEPS/Leaves, 137 takes brought to their median and played
    /// with full scale at <see cref="Loudness.FootstepDb"/>; about 55 clicks a step over a third of a second;
    /// measured 2026-12-09). The crown's living leaf at that speed is 20 dB under it.</summary>
    public const float DryStrikePascals = 0.00125f;

    /// <summary>A walker's pace in the recordings, m/s: an ordinary walk, not the game's run-like 4.5.</summary>
    public const float RecordedWalkSpeed = 1.4f;

    /// <summary>The speed those clicks were struck at, m/s: the heel coming down on the leaves.</summary>
    public const float DryStrikeSpeed = Footsteps.HeelVelocityRatio * RecordedWalkSpeed;

    /// <summary>How much higher a dry leaf's membrane rings than a living one's. Unsourced: drying stiffens the
    /// lamina, and a plate's modes go as the square root of its stiffness; 1.6 is a stiffness two and a half
    /// times the living leaf's.</summary>
    public const float DryTone = 1.6f;

    /// <summary>The most strikes a second written one by one; past it the rest are made up in level (an
    /// incoherent sum's power goes as the count), as the crown's are.</summary>
    public const float MaxStrikesPerSecond = 6000f;

    private const int Block = 128;

    private readonly EventSum _sum;
    private readonly float _rate;
    private readonly float _leafLength;
    private readonly float _angleNorm;
    private int _untilBlock;
    private float _movingLeaves, _movingTarget;
    private float _air;
    private float _strikesPerSecond;
    private float _near = 1f, _far = 1f;

    /// <summary>The leaves moving now: the layer's aloft share times the patch's area and
    /// <see cref="LeavesPerSquareMetre"/>. Set once a layer step; glided over half a second.</summary>
    public float MovingLeaves { get => _movingTarget; set => _movingTarget = MathF.Max(0f, value); }

    /// <summary>The moving leaves lie from <see cref="NearMetres"/> to <see cref="FarMetres"/> from the ear, spread evenly
    /// over that ring's area, and each strike falls off as one over its own distance: the few leaves round the feet
    /// are heard one by one over the many further off, which merge. Both 1 (the default) is a patch heard as a
    /// point at a metre.</summary>
    public float NearMetres { get => _near; set { _near = MathF.Max(0.3f, value); _far = MathF.Max(_far, _near); } }

    /// <summary>See <see cref="NearMetres"/>.</summary>
    public float FarMetres { get => _far; set => _far = MathF.Max(_near, value); }

    /// <summary>The air's speed at the litter, 0.1 m up, m/s: read as often as the caller likes.</summary>
    public float AirSpeed { get => _air; set => _air = MathF.Max(0f, value); }

    /// <summary>Strikes a second at the last control, for the lab.</summary>
    public float StrikesPerSecond => _strikesPerSecond;

    public LitterSynth(float sampleRate, int seed)
    {
        _rate = sampleRate;
        _sum = new EventSum(sampleRate, seed);
        _leafLength = LeafLengthMetres;
        // A strike's closing speed is the leaf's speed times a uniform cosine: scaled so its mean energy is the
        // leaf's speed's.
        _angleNorm = MathF.Sqrt(2f * FoliageSynth.StrikeSpeedPower + 1f);
    }

    /// <summary>Leaf speed over the bed at this air, m/s.</summary>
    public static float LeafSpeed(float air) => CreepShare * MathF.Max(0f, air);

    /// <summary>The air at which a moving leaf strikes at <see cref="DryStrikeSpeed"/>, m/s: a leaf struck the way a
    /// heel strikes it, for a caller that drives this voice from a contact (a tyre, docs/SNOW_AND_TRACTION.md 3).</summary>
    public static float FootstepAir => DryStrikeSpeed / CreepShare;

    /// <summary>The <see cref="MovingLeaves"/> that strike <paramref name="strikesPerSecond"/> times a second in
    /// <paramref name="air"/>: <see cref="Control"/>'s rate turned round.</summary>
    public static float MovingLeavesFor(float strikesPerSecond, float air)
    {
        float speed = LeafSpeed(air);
        return speed > 0f && strikesPerSecond > 0f ? strikesPerSecond * LeafLengthMetres / (2f * speed) : 0f;
    }

    /// <summary>A moving leaf's length, m: a 40 cm² leaf 1.6 times as long as it is wide; a turn is a length.</summary>
    private static readonly float LeafLengthMetres = MathF.Sqrt(LeafAreaCm2 * 1e-4f * 1.6f);

    /// <summary>Glides the moving count and sets the strike rate: call every few milliseconds.</summary>
    public void Control(float dt)
    {
        _movingLeaves += (_movingTarget - _movingLeaves) * MathF.Min(1f, dt / 0.5f);
        // A tumbling leaf's edge meets the bed about twice a turn, a turn a leaf's length.
        _strikesPerSecond = _movingLeaves * 2f * LeafSpeed(_air) / _leafLength;
    }

    /// <summary>The next sample, pascals at the ear (at a metre from a patch heard as a point).</summary>
    public float Next()
    {
        if (--_untilBlock <= 0)
        {
            _untilBlock = Block;
            Schedule(Block / _rate);
        }
        return _sum.Next();
    }

    /// <summary>One dry leaf struck at <paramref name="closing"/> m/s, pascals at a metre: for the lab's check that a
    /// strike at <see cref="DryStrikeSpeed"/> peaks at <see cref="DryStrikePascals"/>.</summary>
    public static float[] RenderStrike(float sampleRate, int seed, float closing, int samples)
    {
        var sum = new EventSum(sampleRate, seed);
        FoliageSynth.LeafStrike(sum, sum, 0, DryStrikePascals * MathF.Pow(closing / DryStrikeSpeed, FoliageSynth.StrikeSpeedPower), 1f, DryTone);
        var pcm = new float[samples];
        for (int i = 0; i < samples; i++) pcm[i] = sum.Next();
        return pcm;
    }

    private void Schedule(float dt)
    {
        float mean = _strikesPerSecond * dt;
        if (!(mean > 0f)) return;
        int real = _sum.Poisson(mean);
        if (real == 0) return;
        int n = Math.Min(real, Math.Max(1, (int)(MaxStrikesPerSecond * dt)));
        float weight = MathF.Sqrt(real / (float)n);
        float speed = LeafSpeed(_air);
        for (int k = 0; k < n; k++)
        {
            int at = (int)(_sum.Uniform() * Block);
            float closing = speed * _sum.Uniform();
            // Even over the ring's area: the distance's density grows as the distance.
            float r = MathF.Sqrt(_near * _near + _sum.Uniform() * (_far * _far - _near * _near));
            float p = DryStrikePascals * weight * _angleNorm
                      * MathF.Pow(closing / DryStrikeSpeed, FoliageSynth.StrikeSpeedPower) / r;
            FoliageSynth.LeafStrike(_sum, _sum, at, p, 1f, DryTone);
        }
    }
}
