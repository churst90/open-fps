using System.Numerics;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core.Nature;
using OpenFPS.Environment;

namespace OpenFPS.Audio.Fmod;

/// <summary>
/// The voices for things nobody made: falling water, a fire, the wind in a tree. Ranked and budgeted
/// with the machines, and each reads its world's one wind (<see cref="WorldWeather"/>) at its own fixed
/// place, so a gust that bends the trees upwind reaches the fire and the fountain a moment later.
/// </summary>
public abstract class NatureVoiceState : PhysicalVoiceState
{
    /// <summary>Map metres (x east, y up, z north).</summary>
    public readonly Vector3 Position;

    /// <summary>Metres above its base where it feels the wind: a tree's crown, the flames.</summary>
    protected readonly float WindHeight;

    /// <summary>The weather of the world this voice plays in.</summary>
    protected readonly WorldWeather Weather;

    protected NatureVoiceState(float sourceLevelDb, float headroomDb, float sampleRate, Vector3 position, float windHeight,
                               WorldWeather weather)
        : base(sourceLevelDb, sampleRate, headroomDb)
    {
        Position = position;
        WindHeight = windHeight;
        Weather = weather;
    }

    /// <summary>m/s, read once a block against gusts that last seconds; each synth glides between the
    /// readings.</summary>
    protected float WindHere() => Weather.SpeedAt(Position.X, WindHeight, Position.Z, Weather.Now);

    protected override void PushListener(Vector3 frame) { }
}

/// <summary>A fountain, a cascade, a weir: water falling into water. See <see cref="FallingWaterSynth"/>.</summary>
public sealed class WaterVoiceState : NatureVoiceState
{
    public readonly FallingWaterSynth Water;

    public WaterVoiceState(WaterFeatureSpec spec, float sampleRate, int seed, Vector3 position, WorldWeather weather)
        : base(spec.SourceLevelDb, spec.PeakHeadroomDb, sampleRate, position, spec.WindHeightMetres, weather)
    {
        Water = new FallingWaterSynth(spec, sampleRate, seed);
    }

    protected override void Control(float seconds, float dt)
    {
        Water.Running = Running;
        Water.Wind = WindHere();
        Water.Control(dt);
    }

    protected override float StepSynth() => Water.Next();
}

/// <summary>
/// A water feature heard from several places at once: one <see cref="FallingWaterSynth"/>, each of its
/// taps (<see cref="WaterFeatureSpec.Taps"/>) a voice where that water lands, keyed
/// "water:&lt;preset&gt;/&lt;feature&gt;/&lt;tap&gt;".
///
/// One synth, so the pump, the wind in the spray and the jets' wandering are the fountain's, not each
/// tap's; each tap gets the events that land there, so a fountain eleven metres across is heard that
/// wide rather than from a point (two ears 0.92 alike at 2 m, docs/AUDIO_QUALITY_2026-10-06.md item 8).
/// Each tap renders against the whole feature's level and is placed by it
/// (ClientAudioSystem.LookUpPhysicalLevel), so past the feature the taps sum to it whatever the loudness
/// law's compression. A tap may itself be heard from several places across its landing
/// (ExtendedSources, FallingWaterSynth.NextPlaces); its middle carries its spread (<see cref="SetSpread"/>).
/// </summary>
public sealed class WaterFeatureVoice
{
    public readonly WaterFeatureSpec Spec;
    public readonly FallingWaterSynth Water;
    public readonly string Key;

    private const int RingBits = 17;
    // Each made when its tap's place first sounds: nine taps of four places are 36 rings of half a megabyte.
    private readonly float[]?[] _rings;
    private readonly int _mask = (1 << RingBits) - 1;
    private readonly float[] _taps;
    private readonly float[] _spread;
    public readonly int PlacesPerTap;
    private long _rendered;
    private readonly object _gate = new();
    private readonly float _rate;
    private int _untilControl;
    private const int ControlBlock = 256;

    /// <summary>The wind at the spray, as the latest tap read it: taps are metres apart, gusts tens of
    /// metres long.</summary>
    public volatile float Wind = float.NaN;
    public volatile bool Running = true;

    public int Taps;

    public WaterFeatureVoice(string key, WaterFeatureSpec spec, float sampleRate, int seed, int placesPerTap = 1)
    {
        Key = key;
        Spec = spec;
        _rate = sampleRate;
        Water = new FallingWaterSynth(spec, sampleRate, seed, placesPerTap);
        PlacesPerTap = Water.PlacesPerTap;
        _rings = new float[Water.TapCount * PlacesPerTap][];
        _taps = new float[_rings.Length];
        _spread = new float[Water.TapCount];
    }

    public long Newest => Volatile.Read(ref _rendered);

    /// <summary>Samples: a place further behind the newest render than this reads what has been
    /// written over.</summary>
    public const int RingLength = 1 << RingBits;

    /// <summary>How much of tap <paramref name="tap"/> its outer places carry, from its middle's emitter.</summary>
    public void SetSpread(int tap, float spread)
    {
        if (tap >= 0 && tap < _spread.Length) Volatile.Write(ref _spread[tap], spread);
    }

    /// <summary>Renders ahead under a lock on whichever render worker asks first.</summary>
    public float Sample(int tap, int place, long at)
    {
        if (at >= Volatile.Read(ref _rendered))
        {
            lock (_gate)
            {
                long have = _rendered;
                if (at >= have)
                {
                    long upto = at + 512;
                    for (long s = have; s < upto; s++)
                    {
                        if (--_untilControl <= 0)
                        {
                            _untilControl = ControlBlock;
                            float wind = Wind;
                            if (!float.IsNaN(wind)) Water.Wind = wind;
                            Water.Running = Running;
                            for (int t = 0; t < _spread.Length; t++) Water.SetSpread(t, Volatile.Read(ref _spread[t]));
                            Water.Control(ControlBlock / _rate);
                        }
                        Water.NextPlaces(_taps);
                        int idx = (int)(s & _mask);
                        for (int i = 0; i < _rings.Length; i++)
                        {
                            var ring = _rings[i];
                            if (ring == null)
                            {
                                if (_taps[i] == 0f) continue;
                                Volatile.Write(ref _rings[i], ring = new float[1 << RingBits]);
                            }
                            ring[idx] = _taps[i];
                        }
                    }
                    Volatile.Write(ref _rendered, upto);
                }
            }
        }
        int at0 = (int)(at & _mask);
        // Heard whole (far off): the tap that plays it carries every tap's water, every place of each, which are
        // independent streams, so their sum is the feature's power and no copy.
        if (Volatile.Read(ref _whole) == tap && place == 0)
        {
            float sum = 0f;
            for (int i = 0; i < _rings.Length; i++) if (Volatile.Read(ref _rings[i]) is { } r) sum += r[at0];
            return sum;
        }
        if (Volatile.Read(ref _whole) >= 0) return 0f;
        var heard = Volatile.Read(ref _rings[Math.Clamp(tap, 0, Water.TapCount - 1) * PlacesPerTap + Math.Clamp(place, 0, PlacesPerTap - 1)]);
        return heard == null ? 0f : heard[at0];
    }

    private int _whole = -1;

    /// <summary>The tap that plays every tap's water, the feature heard whole from far off (AudioWorld.WholeFeature);
    /// -1 for each tap its own.</summary>
    public int WholeFrom
    {
        get => Volatile.Read(ref _whole);
        set => Volatile.Write(ref _whole, value);
    }

    /// <summary>"water:&lt;preset&gt;/&lt;feature&gt;/&lt;tap&gt;": one tap of one feature on a map. A plain
    /// "water:&lt;preset&gt;" is the whole feature at one point and is not a tap.</summary>
    public static bool ParseKey(string? soundId, out string preset, out string feature, out int tap)
        => OpenFPS.Models.ModelKindTable.TryWaterTap(soundId, out preset, out feature, out tap);
}

/// <summary>One tap of a water feature, as a voice. See <see cref="WaterFeatureVoice"/>.</summary>
public sealed class WaterTapState : NatureVoiceState
{
    public readonly WaterFeatureVoice Shared;
    public readonly int Tap;
    /// <summary>0 the tap's middle (the map's emitter), the rest round it.</summary>
    public readonly int Place;
    private long _cursor;

    public WaterTapState(WaterFeatureVoice shared, int tap, float sampleRate, Vector3 position, WorldWeather weather, int place = 0)
        : base(shared.Spec.SourceLevelDb, shared.Spec.PeakHeadroomDb, sampleRate, position, shared.Spec.WindHeightMetres, weather)
    {
        Shared = shared;
        Tap = tap;
        Place = place;
        _cursor = shared.Newest;
        Interlocked.Increment(ref shared.Taps);
    }

    protected override void Control(float seconds, float dt)
    {
        Shared.Running = Running;
        Shared.Wind = WindHere();
    }

    protected override float StepSynth()
    {
        // As NaturePlaceState: a voice fallen further behind than the rings hold catches up.
        long newest = Shared.Newest;
        if (newest - _cursor > WaterFeatureVoice.RingLength - 4096) _cursor = newest;
        return Shared.Sample(Tap, Place, _cursor++);
    }
}

/// <summary>A wood fire. See <see cref="FireSynth"/>.</summary>
public sealed class FireVoiceState : NatureVoiceState
{
    public readonly FireSynth Fire;

    /// <summary>When it was lit on the shared clock (FireSpec.KeyFor), or null for one always burning.</summary>
    public double? LitAt;

    public FireVoiceState(FireSpec spec, float sampleRate, int seed, Vector3 position, WorldWeather weather)
        : base(spec.SourceLevelDb, spec.PeakHeadroomDb, sampleRate, position, spec.FlameHeightMetres, weather)
    {
        Fire = new FireSynth(spec, sampleRate, seed);
    }

    protected override void Control(float seconds, float dt)
    {
        Fire.Lit = Running;
        Fire.Wind = WindHere();
        if (LitAt is double lit) Fire.Age = Weather.Now - lit;
        Fire.Control(dt);
    }

    protected override float StepSynth() => Fire.Next();
}

/// <summary>A tree, or a hedge, with the wind in it. See <see cref="FoliageSynth"/>.</summary>
public sealed class FoliageVoiceState : NatureVoiceState
{
    public readonly FoliageSynth Foliage;

    public FoliageVoiceState(FoliageSpec spec, float sampleRate, int seed, Vector3 position, WorldWeather weather)
        : base(spec.SourceLevelDb, spec.PeakHeadroomDb, sampleRate, position, spec.CrownHeightMetres, weather)
    {
        Foliage = new FoliageSynth(spec, sampleRate, seed);
    }

    protected override void Control(float seconds, float dt)
    {
        // Each bough reads the wind where it is in the crown, not all of them at its middle.
        Foliage.ReadWind(Weather.Wind, Position.X, Position.Z, Weather.Now);
        Foliage.Control(dt);
    }

    protected override float StepSynth() => Foliage.Next();
}

/// <summary>
/// A tree, a fire, running water or a shore heard from several places at once (ExtendedSources): one
/// synth rendering each place's own stream, each place a voice (<see cref="NaturePlaceState"/>). Place 0
/// is the map's emitter; the client adds the others while the source is wide enough at the listener.
/// The streams are independent, so each voice keeps its own cursor into the rings; the synth renders
/// ahead under a lock on whichever render worker asks first. <see cref="TargetSpread"/> comes already
/// slewed (ExtendedSources.Slew) and the synth glides to it, so nothing steps.
/// </summary>
public sealed class PlacedNatureVoice
{
    public readonly int Places;
    public readonly Vector3 Position;
    public readonly float SourceLevelDb, HeadroomDb, WindHeight;
    public readonly FoliageSynth? Foliage;
    public readonly FireSynth? Fire;
    public readonly RunningWaterSynth? Flow;
    public readonly ShoreSynth? Shore;
    /// <summary>The weather of the world this source plays in: its wind, and the rain running off.</summary>
    public readonly WorldWeather Weather;

    private const int RingBits = 17;
    public const int RingLength = 1 << RingBits;
    private readonly float[][] _rings;
    private const int Mask = RingLength - 1;
    private readonly float[] _out;
    private long _rendered;
    private readonly object _gate = new();
    private readonly float _rate;
    private int _untilControl;
    private const int ControlBlock = 256;

    public volatile float TargetSpread;
    /// <summary>For running water along a line, a shore, an open water, a fire's burning area and a wood's crowns: the pieces it
    /// is cut into at the listener, each place one of them (ExtendedSources.Cut, CutArea, CutPoints), from the client
    /// (IAudioProvider.PlanPieces). Null until the first.</summary>
    public volatile ExtendedSources.LineCut? TargetCut;
    public volatile bool Running = true;
    /// <summary>A fire's share of its heat taken by water now (the server's, SoundEmitterComponent.Quench).</summary>
    public volatile float TargetQuench;
    /// <summary>A basin's plug, in or out (the server's, SoundEmitterComponent.PlugIn). The synth keeps its
    /// water; only what leaves the basin changes.</summary>
    public volatile bool TargetPlugIn;
    /// <summary>For a wood heard as one (WoodChorus): the places its wind is read at, one a bough, and how
    /// many trees it stands for now (the client's, eased here so it never steps). Null for a tree.</summary>
    public Vector3[]? WindPlaces;
    /// <summary>A wood heard as one (WoodChorus), whose trees it stands for come from the client (TargetTrees).</summary>
    public bool Wood;
    public volatile float TargetTrees = 1f;
    private float _trees = -1f;
    /// <summary>Place voices reading this synth, for the log.</summary>
    public int Voices;

    public PlacedNatureVoice(string key, FoliageSpec spec, int places, float sampleRate, int seed, Vector3 position, WorldWeather weather)
        : this(places, sampleRate, position, spec.SourceLevelDb, spec.PeakHeadroomDb, spec.CrownHeightMetres, weather)
        => Foliage = new FoliageSynth(spec, sampleRate, seed, places);

    public PlacedNatureVoice(string key, FireSpec spec, int places, float sampleRate, int seed, Vector3 position, WorldWeather weather)
        : this(places, sampleRate, position, spec.SourceLevelDb, spec.PeakHeadroomDb, spec.FlameHeightMetres, weather)
    {
        Fire = new FireSynth(spec, sampleRate, seed, places);
        FireSpec.ParseKey(key, out _, out _litAt);
    }

    /// <summary>When a fire was lit on the shared clock (its key), or null for one always burning.</summary>
    private readonly double? _litAt;

    /// <summary>Running water, rendering as many streams as its world hears it from (<paramref name="wide"/>:
    /// a line it cuts into pieces, or its own places).</summary>
    public PlacedNatureVoice(string key, RunningWaterSpec spec, float sampleRate, int seed, Vector3 position, WorldWeather weather,
                             WideSources wide)
        : this(wide.FlowPlaces(key, spec, ModelLibrary.Presets), sampleRate, position, spec.SourceLevelDb, spec.PeakHeadroomDb, 1f, weather)
    {
        Flow = new RunningWaterSynth(spec, sampleRate, seed, wide.FlowPlaces(key, spec, ModelLibrary.Presets));
        // Until the world says otherwise, the plug is where the basin is placed.
        TargetPlugIn = Flow.PlugIn;
    }

    /// <summary>Waves at an edge (ShoreSynth); fetch, lie and length come from the map's key
    /// (ShoreSpec.KeyFor).</summary>
    public PlacedNatureVoice(string key, ShoreSpec spec, ShoreGeometry? geometry, float sampleRate, int seed, Vector3 position, WorldWeather weather,
                             int outlinePlaces = 0)
        : this(outlinePlaces > 0 ? outlinePlaces : spec.TotalPlaces, sampleRate, position, spec.SourceLevelDb, spec.PeakHeadroomDb, 10f, weather)
        => Shore = new ShoreSynth(spec, sampleRate, seed, geometry, outlinePlaces);

    private PlacedNatureVoice(int places, float sampleRate, Vector3 position, float levelDb, float headroomDb, float windHeight,
                              WorldWeather weather)
    {
        Weather = weather;
        Places = Math.Max(1, places);
        Position = position;
        SourceLevelDb = levelDb;
        HeadroomDb = headroomDb;
        WindHeight = windHeight;
        _rate = sampleRate;
        // Each ring is made when its place first sounds: a line has a place for every piece it could be cut
        // into, and far off it is one.
        _rings = new float[Places][];
        _out = new float[Places];
    }

    public long Newest => Volatile.Read(ref _rendered);

    /// <summary>Called from the render pool's worker threads; renders ahead as needed.</summary>
    public float Sample(int place, long at)
    {
        if (at >= Volatile.Read(ref _rendered))
        {
            lock (_gate)
            {
                long have = _rendered;
                if (at >= have)
                {
                    long upto = at + 512;
                    for (long s = have; s < upto; s++)
                    {
                        if (--_untilControl <= 0)
                        {
                            _untilControl = ControlBlock;
                            Control(ControlBlock / _rate);
                        }
                        if (Foliage != null) Foliage.NextPlaces(_out);
                        else if (Fire != null) Fire.NextPlaces(_out);
                        else if (Flow != null) Flow.NextPlaces(_out);
                        else Shore!.NextPlaces(_out);
                        int idx = (int)(s & Mask);
                        for (int i = 0; i < _rings.Length; i++)
                        {
                            var ring = _rings[i];
                            if (ring == null)
                            {
                                if (_out[i] == 0f) continue;
                                Volatile.Write(ref _rings[i], ring = new float[RingLength]);
                            }
                            ring[idx] = _out[i];
                        }
                    }
                    Volatile.Write(ref _rendered, upto);
                }
            }
        }
        var heard = Volatile.Read(ref _rings[Math.Clamp(place, 0, _rings.Length - 1)]);
        return heard == null ? 0f : heard[(int)(at & Mask)];
    }

    private void Control(float dt)
    {
        float spread = Math.Clamp(TargetSpread, 0f, 1f);
        double now = Weather.Now;
        if (Foliage != null)
        {
            Foliage.Spread = spread;
            // A wood cut at the ear (its crowns' pieces), from the client.
            Foliage.Cut = TargetCut;
            if (Wood)
            {
                // Eased over about a second: the share moves with the listener, a few metres a second.
                float target = MathF.Max(0f, TargetTrees);
                _trees = _trees < 0f ? target : _trees + (target - _trees) * MathF.Min(1f, dt / 0.5f);
                Foliage.Trees = _trees;
            }
            // A wood laid out reads its wind at its places; cut, where its pieces are (FoliageSynth.ReadWind).
            if (WindPlaces != null) Foliage.ReadWindAt(Weather.Wind, Position.X, Position.Z, now, WindPlaces, Weather.Air);
            else Foliage.ReadWind(Weather.Wind, Position.X, Position.Z, now, Weather.Air);
            Foliage.Control(dt);
        }
        else if (Fire != null)
        {
            Fire.Spread = spread;
            // Its burning area cut at the ear, from the client.
            Fire.Cut = TargetCut;
            Fire.Lit = Running;
            Fire.Quench = TargetQuench;
            // The wind at each of its places: a gust crosses a big fire as it crosses a wood.
            Fire.ReadWind(Weather.Wind, Position.X, Position.Z, now, Weather.Air);
            if (_litAt is double lit) Fire.Age = now - lit;
            Fire.Control(dt);
        }
        else if (Flow != null)
        {
            // Its water: its own flow, and the rain running off its catchment now (Runoff).
            var spec = Flow.Spec;
            Flow.Spread = spread;
            Flow.Cut = TargetCut;
            Flow.PlugIn = TargetPlugIn;
            // A tap runs when somebody has turned it on (Running, from the server), and the basin under
            // it goes on draining after; anything else runs with its own flow and the rain.
            Flow.Flow = spec.Tap != null ? spec.FlowNow(Weather, tapOn: Running) : Running ? spec.FlowNow(Weather) : 0f;
            Flow.RainOnWater = Weather.Runoff.RainMmPerHour;
            Flow.Control(dt);
        }
        else if (Shore != null)
        {
            // The sea follows the mean wind over the water (the synth glides it over minutes); a gust is
            // too short to raise waves.
            var air = Weather.Wind.At(now);
            Shore.Spread = spread;
            Shore.Cut = TargetCut;
            Shore.WindSpeed = Running ? air.Speed : 0f;
            Shore.WindFromDegrees = air.FromDegrees;
            // Open water's whitecaps break more where a gust is crossing it now (WindWaves.GustBreaking).
            Shore.Gusts = Weather.Wind;
            Shore.Now = now;
            Shore.Control(dt);
        }
    }
}

/// <summary>One place of a <see cref="PlacedNatureVoice"/>, as a voice.</summary>
public sealed class NaturePlaceState : NatureVoiceState
{
    /// <summary>The source's one synth: for the middle its own, for an outer place its middle's live voice's
    /// (<see cref="Rebind"/>).</summary>
    public PlacedNatureVoice Shared => Volatile.Read(ref _shared);
    private PlacedNatureVoice _shared;
    public readonly int Place;
    private long _cursor;

    /// <summary>The synth read now, and the one read before a rebind, crossfaded out over
    /// <see cref="RebindSamples"/>, with where in it. Render thread only.</summary>
    private PlacedNatureVoice _reading;
    private PlacedNatureVoice? _leaving;
    private long _leavingCursor;
    private int _leavingLeft;
    private const int RebindSamples = 1024;

    /// <summary>Every place renders against the whole source's level and headroom, so the places'
    /// powers add up to the source's and the mixer places each by it.</summary>
    public NaturePlaceState(PlacedNatureVoice shared, int place, float sampleRate, Vector3 position)
        : base(shared.SourceLevelDb, shared.HeadroomDb, sampleRate, position, shared.WindHeight, shared.Weather)
    {
        _shared = _reading = shared;
        Place = place;
        // Running water is a texture of events spread over its water: the ground hands back its power,
        // not a copy of it (GroundReflection.Texture).
        if (shared.Flow != null) Ground.Texture = true;
        _cursor = shared.Newest;
        Interlocked.Increment(ref shared.Voices);
    }

    /// <summary>
    /// Moves an outer place to <paramref name="live"/>, the synth of its middle's live voice. A middle stopped and
    /// started again under its id makes a new synth, and an outer place left on the old one burnt on after the fire
    /// was put out: only the middle carries Running. False when the new synth has no such place. Game thread; the
    /// place crossfades over (<see cref="StepSynth"/>).
    /// </summary>
    public bool Rebind(PlacedNatureVoice live)
    {
        var old = Shared;
        if (ReferenceEquals(live, old)) return true;
        if (Place <= 0 || Place >= live.Places) return false;
        Interlocked.Increment(ref live.Voices);
        Interlocked.Decrement(ref old.Voices);
        Volatile.Write(ref _shared, live);
        return true;
    }

    protected override void Control(float seconds, float dt)
    {
        if (Place == 0) Shared.Running = Running;
    }

    protected override float StepSynth()
    {
        var shared = Volatile.Read(ref _shared);
        if (!ReferenceEquals(shared, _reading))
        {
            // Rebound: the old synth fades out as the new one fades in, two unrelated noises, so by power.
            _leaving = _reading;
            _leavingCursor = _cursor;
            _leavingLeft = RebindSamples;
            _reading = shared;
            _cursor = shared.Newest;
        }
        // A voice that fell further behind than the rings hold catches up rather than reading what has
        // been written over.
        long newest = shared.Newest;
        if (newest - _cursor > PlacedNatureVoice.RingLength - 4096) _cursor = newest;
        float x = shared.Sample(Place, _cursor++);
        if (_leaving == null) return x;
        float t = 1f - _leavingLeft / (float)RebindSamples;
        float y = _leaving.Sample(Place, _leavingCursor++);
        if (--_leavingLeft <= 0) _leaving = null;
        return x * MathF.Sqrt(t) + y * MathF.Sqrt(1f - t);
    }
}
