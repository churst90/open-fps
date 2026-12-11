using System.Numerics;

namespace OpenFPS.Server.Systems;

/// <summary>What a person is doing about what they perceive. Comply and fight join this list later.</summary>
public enum Drive
{
    GoAboutTheDay,
    Flee,
    Hide,
    CallForHelp,
}

/// <summary>What a person perceived: a loud sound, or somebody falling where they could see it.</summary>
public enum WitnessKind
{
    LoudSound,
    PersonFell,
}

/// <summary>How somebody knows it: they heard it, saw it, or were told it.</summary>
public enum Certainty
{
    Heard,
    Saw,
    Told,
}

/// <summary>
/// The traits a mind is born with, fixed for the person: 0 to 1, where courage is steady under danger,
/// temper quick to anger, honesty straight about what they saw, sociability drawn to other people, and
/// attachment to their work and property. The last two are for the drives after this half.
/// </summary>
public readonly record struct MindTraits(
    float Courage, float Temper, float Honesty, float Sociability, float Attachment)
{
    /// <summary>
    /// Traits drawn from the person's own seed: the same five every run and on every machine, because
    /// the draw is integer arithmetic on the seed and nothing else.
    /// </summary>
    public static MindTraits FromSeed(int seed)
    {
        uint h = unchecked((uint)seed * 2654435761u + 1013904223u);
        static float Unit(ref uint h)
        {
            h ^= h << 13; h ^= h >> 17; h ^= h << 5;
            return (h & 0xffffff) / 16777216f;
        }
        return new MindTraits(0.15f + 0.7f * Unit(ref h), 0.15f + 0.7f * Unit(ref h),
                              0.15f + 0.7f * Unit(ref h), 0.15f + 0.7f * Unit(ref h),
                              0.15f + 0.7f * Unit(ref h));
    }

    /// <summary>A person's seed from the map, their body and their voice: stable across runs and machines.</summary>
    public static int SeedFor(string mapId, int id, string voice)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (char ch in mapId + "/" + voice) { h ^= ch; h *= 16777619; }
            h ^= (uint)id; h *= 16777619;
            return (int)(h & 0x7fffffff);
        }
    }
}

/// <summary>
/// One thing a person perceived, where and when, how surely, and how serious it was (0 to 1). A
/// serious event is kept in memory; a small one is forgotten over minutes.
/// </summary>
public readonly record struct Witnessed(
    WitnessKind Kind, Vector3 Where, int Who, Certainty How, float Severity, float LoudnessDb, bool Sudden,
    double When);

/// <summary>One remembered event, and when the mind will have forgotten it unless it was serious.</summary>
public readonly record struct MindMemory(Witnessed Event, double ForgetAt, bool Serious);

/// <summary>What the host can offer a mind this tick: a way out, a way in, a phone, and where they are.</summary>
public readonly record struct MindSituation(bool CanFlee, bool CanHide, bool HasPhone, Vector3 At);

/// <summary>
/// A person's mind (docs/LIVING_WORLD.md section 4): traits that never change, states that rise and
/// fall, memory of what they perceived, and the drives scored against them every tick. The host gives
/// it the tick's time and what it can do; it never reads a clock, an environment or a static, and no
/// drive is special to a map, a voice or an event's name.
/// </summary>
public sealed class Mind
{
    // ── States and their decay ────────────────────────────────────────────────────────────────
    //
    // The half-lives are estimates: no published figure fits a person's fear of a single street sound.
    // Fear is taken to halve in a minute, anger in two, pain in thirty seconds.

    /// <summary>Fear's half-life, seconds (estimate).</summary>
    public const float FearHalfLifeSeconds = 60f;
    /// <summary>Anger's half-life, seconds (estimate).</summary>
    public const float AngerHalfLifeSeconds = 120f;
    /// <summary>Pain's half-life, seconds (estimate).</summary>
    public const float PainHalfLifeSeconds = 30f;

    /// <summary>Fear at or above which a person can be frightened into a shout rather than a question.</summary>
    public const float Frightened = 0.5f;

    /// <summary>An event this serious is never forgotten.</summary>
    public const float Serious = 0.7f;

    /// <summary>A small memory is gone after this long at most, seconds (estimate).</summary>
    public const float MemorySeconds = 600f;

    /// <summary>The drive already chosen is kept unless another beats it by this much: no dithering.</summary>
    public const float Hysteresis = 0.15f;

    /// <summary>Where a threat stops being near, metres.</summary>
    public const float ThreatMetres = 30f;

    /// <summary>How long a threat is weighed in a decision, seconds.</summary>
    public const double ThreatSeconds = 20;

    /// <summary>How long a serious event can still be worth a phone call, seconds.</summary>
    public const double CallSeconds = 180;

    // ── Moving: a walk, a sustainable run and a sprint ─────────────────────────────────────────
    //
    // The city's walkers go at about 1.35 to 1.4 m/s. BodyConstants calls 4.5 m/s a brisk jog and
    // 7.2 a hard run a fit person sustains; the player's own gait law already has both. The durations
    // are estimates: an all-out run is minutes, a sprint seconds.

    /// <summary>The walk a person returns to when spent, metres per second: the city's own walking pace.</summary>
    public const float WalkMetresPerSecond = 1.4f;
    /// <summary>The sustainable run, metres per second: the game's own brisk jog (BodyConstants.WalkSpeed).</summary>
    public const float RunMetresPerSecond = 4.5f;
    /// <summary>The sprint, metres per second: the game's own hard run (BodyConstants.SprintSpeed).</summary>
    public const float SprintMetresPerSecond = 7.2f;
    /// <summary>How long the sprint lasts, seconds (estimate: anaerobic capacity, Gastin 2001).</summary>
    public const float SprintSeconds = 20f;
    /// <summary>How long the sustainable run lasts after the sprint, seconds (estimate).</summary>
    public const float RunSeconds = 120f;
    /// <summary>How long recovering from empty takes, seconds (estimate: heart-rate recovery studies).</summary>
    public const float RecoverySeconds = 300f;

    public MindTraits Traits { get; }
    public int Seed { get; }

    /// <summary>0 to 1, raised by what was perceived and falling with time.</summary>
    public float Fear { get; private set; }
    public float Anger { get; private set; }
    public float Pain { get; private set; }
    /// <summary>0 to 1: what running has spent. Empty means a walk until it recovers.</summary>
    public float Fatigue { get; private set; }

    public Drive Drive { get; private set; } = Drive.GoAboutTheDay;
    public double DriveSince { get; private set; }

    /// <summary>Whether this person has already called for help about what they perceived.</summary>
    public bool CalledForHelp { get; private set; }

    /// <summary>Where the most recent threat was, for the host to run away from; zero for none.</summary>
    public Vector3? LastThreatWhere { get; private set; }
    public double LastThreatAt { get; private set; } = double.NegativeInfinity;

    private readonly List<MindMemory> _memory = new();
    private double _lastTick = double.NaN;
    private bool _spent;

    public Mind(int seed) : this(MindTraits.FromSeed(seed), seed) { }

    public Mind(MindTraits traits, int seed)
    {
        Traits = traits;
        Seed = seed;
        DriveSince = 0;
    }

    public IReadOnlyList<MindMemory> Memory => _memory;

    /// <summary>
    /// The fastest a person chooses to move under a drive this tick. A sprinter who is spent walks
    /// until enough has come back; the host uses the same gait law it uses for the player.
    /// </summary>
    public float MoveSpeed
    {
        get
        {
            if (Drive != Drive.Flee) return WalkMetresPerSecond;
            if (_spent || Fatigue >= 1f) return WalkMetresPerSecond;
            return Fatigue < 0.5f ? SprintMetresPerSecond : RunMetresPerSecond;
        }
    }

    /// <summary>Whether they are sprinting now, which spends stamina fastest.</summary>
    public bool Sprinting => Drive == Drive.Flee && !_spent && Fatigue < 0.5f;

    /// <summary>Record what was perceived: raise fear (or anger at a horn), and remember it.</summary>
    public void Perceive(in Witnessed e, double now)
    {
        float severity = Math.Clamp(e.Severity, 0f, 1f);
        double when = double.IsNaN(e.When) ? now : e.When;
        bool serious = severity >= Serious;
        double forget = serious ? double.PositiveInfinity : when + 120.0 + (MemorySeconds - 120.0) * (1f - severity);
        _memory.Add(new MindMemory(e, forget, serious));
        if (_memory.Count > 64) Forget(now);

        switch (e.Kind)
        {
            case WitnessKind.LoudSound:
                // A near crack frightens more than a far one; courage takes much of it.
                Fear += severity * (1.10f - 0.75f * Traits.Courage);
                // A loud lasting sound is a horn: startling, and to a hot temper an insult.
                if (!e.Sudden) Anger += (0.05f + 0.15f * Traits.Temper) * (0.5f + 0.5f * severity);
                break;
            case WitnessKind.PersonFell:
                Fear += severity * (1.00f - 0.70f * Traits.Courage);
                break;
        }
        Fear = Math.Clamp(Fear, 0f, 1f);
        Anger = Math.Clamp(Anger, 0f, 1f);
        if (e.Kind is WitnessKind.LoudSound or WitnessKind.PersonFell)
        {
            LastThreatWhere = e.Where;
            LastThreatAt = when;
            CalledForHelp = false;
        }
    }

    /// <summary>A blow or a wound: pain, and fear of what did it.</summary>
    public void Hurt(float amount, double now)
    {
        Pain = Math.Clamp(Pain + Math.Clamp(amount, 0f, 1f), 0f, 1f);
        Fear = Math.Clamp(Fear + 0.35f * Math.Clamp(amount, 0f, 1f) * (1f - 0.4f * Traits.Courage), 0f, 1f);
    }

    /// <summary>Somebody has called for help about this: another call is not made for it.</summary>
    public void MarkCalled(double now) => CalledForHelp = true;

    /// <summary>
    /// One tick of the mind: decay the states, spend or recover stamina, forget small things, then score
    /// the drives and keep the strongest with hysteresis. Time comes from the host; nothing is read here.
    /// </summary>
    public Drive Tick(double now, in MindSituation situation)
    {
        double dt = double.IsNaN(_lastTick) ? 0.0 : Math.Max(0.0, now - _lastTick);
        _lastTick = now;

        if (dt > 0)
        {
            Fear *= MathF.Pow(0.5f, (float)dt / FearHalfLifeSeconds);
            Anger *= MathF.Pow(0.5f, (float)dt / AngerHalfLifeSeconds);
            Pain *= MathF.Pow(0.5f, (float)dt / PainHalfLifeSeconds);
            if (Fear < 1e-3f) Fear = 0f;
            if (Anger < 1e-3f) Anger = 0f;
            if (Pain < 1e-3f) Pain = 0f;

            if (Drive == Drive.Flee && MoveSpeed > WalkMetresPerSecond + 0.1f && !_spent)
                Fatigue += (float)dt / (Sprinting ? SprintSeconds : RunSeconds);
            else
            {
                Fatigue -= (float)dt / RecoverySeconds;
                if (Fatigue <= 0.5f) _spent = false;
            }
            if (Fatigue >= 1f)
            {
                Fatigue = 1f;
                _spent = true;
            }
            if (Fatigue < 0f) Fatigue = 0f;
        }

        Forget(now);

        float threat = ThreatNear(now, situation.At, ThreatMetres, ThreatSeconds);
        bool serious = RemembersSerious(now);
        // The threat alone is a fact, not the whole of what a person feels: courage decides how much of it
        // is theirs. Fear is already in the states; this keeps a brave person from fleeing on the fact alone.
        float danger = MathF.Max(Fear, MathF.Max(Pain * 0.4f, threat * 0.35f));
        float courage = Traits.Courage;

        // The day is what is left when nothing needs answering.
        float day = 1f - danger;
        float flee = situation.CanFlee
            ? 0.10f + 0.95f * danger * (1.30f - 0.95f * courage) + 0.20f * threat
            : 0f;
        float hide = situation.CanHide
            ? 0.05f + 0.85f * danger * (1.05f - 0.75f * courage) + 0.15f * threat
            : 0f;
        float call = situation.HasPhone && !CalledForHelp
            ? (serious ? 0.25f + 0.55f * Traits.Sociability : 0f)
              + (danger > 0.35f && threat < 0.1f ? 0.12f : 0f)
            : 0f;

        var best = Drive;
        float bestScore = Score(best, day, flee, hide, call);
        void Consider(Drive d, float score)
        {
            if (score > bestScore) { best = d; bestScore = score; }
        }
        Consider(Drive.GoAboutTheDay, day);
        Consider(Drive.Flee, flee);
        Consider(Drive.Hide, hide);
        Consider(Drive.CallForHelp, call);

        if (best != Drive) { Drive = best; DriveSince = now; }
        return Drive;
    }

    /// <summary>The score of a drive now, with the one already chosen given its hysteresis.</summary>
    private float Score(Drive d, float day, float flee, float hide, float call)
    {
        float score = d switch
        {
            Drive.GoAboutTheDay => day,
            Drive.Flee => flee,
            Drive.Hide => hide,
            _ => call,
        };
        return d == Drive ? score + Hysteresis : score;
    }

    /// <summary>The strongest threat remembered near a point, 0 to 1, fading over <paramref name="seconds"/>.</summary>
    public float ThreatNear(double now, Vector3 at, float metres, double seconds)
    {
        float best = 0f;
        foreach (var m in _memory)
        {
            if (m.Event.Kind is not (WitnessKind.LoudSound or WitnessKind.PersonFell)) continue;
            double age = now - m.Event.When;
            if (age < 0) age = 0;
            if (age > seconds) continue;
            if (Vector3.Distance(m.Event.Where, at) > metres) continue;
            float recency = 1f - (float)(age / seconds);
            best = MathF.Max(best, m.Event.Severity * recency);
        }
        return best;
    }

    /// <summary>Whether a serious thing happened within the time a call is still worth making.</summary>
    public bool RemembersSerious(double now)
    {
        foreach (var m in _memory)
            if (m.Serious && now - m.Event.When <= CallSeconds) return true;
        return false;
    }

    /// <summary>Lets go of what is past forgetting, in order. A loop, not RemoveAll: its closure over the time was made
    /// for every walker on every tick, and with it the closure of everything else Tick holds.</summary>
    private void Forget(double now)
    {
        int kept = 0;
        for (int i = 0; i < _memory.Count; i++)
            if (!(now > _memory[i].ForgetAt && !_memory[i].Serious)) _memory[kept++] = _memory[i];
        _memory.RemoveRange(kept, _memory.Count - kept);
    }
}
