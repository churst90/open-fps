using System.Numerics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.Fmod;
using OpenFPS.Environment;
using OpenFPS.Sound;
using OpenFPS.Sound.Core.Nature;

namespace OpenFPS.Audio.Core;

/// <summary>
/// Leaf litter lifted by the wind, heard where it moves (docs/PHYSICS_BOUNDARY.md 18.26): the host's layer
/// (IAudioSources.Litter) is read cell by cell round the ear each frame, and the cells with the most leaves moving
/// for their distance are played as a few voices (LitterFeeds, LitterVoiceState). A cell keeps its slot while it
/// stays among them, so a voice does not jump from one place to another. Each is heard by the acoustic worker's
/// answer for its middle, and is silent until one comes: leaves beyond a wall are behind the wall.
///
/// Things rolling over dry leaves (LitterField.ContactsInto, docs/SNOW_AND_TRACTION.md 3) are heard in slots of their
/// own after the cells': the same voice, driven the way a footstep drives it, its leaves struck at a heel's speed and
/// as often as the covered ground the tyres press a second would click under feet.
///
/// The reads are single cells while the host steps the layer off this thread (LitterField.TryAt), a few dozen a
/// frame; nothing here is heavier than that.
/// </summary>
public sealed class MovingLitter
{
    /// <summary>How far round the ear cells are read, in cells: 32 m at 8 m cells.</summary>
    public const int ReachCells = 4;

    private readonly AudioEngineFacade _audio;
    internal VoiceRegistry Voices { get; init; } = null!;
    internal AsyncAcousticWorker? Worker { get; init; }
    internal float EarSpeed { get; set; }

    /// <summary>
    /// The clicks a square metre of dry leaves gives under a foot, a second for each square metre pressed a second: the
    /// footstep bank's 55 clicks a step (<see cref="LitterSynth.DryStrikePascals"/>) over a sole of 0.025 m², a shoe's
    /// 28 by 9 cm. The sole is unsourced. A tyre pressing as much ground clicks as often.
    /// </summary>
    public const float ClicksPerSquareMetre = 55f / 0.025f;

    /// <summary>The cell each slot plays, -1 for none; the contact slots' are -1 too.</summary>
    private readonly int[] _cell = Enumerable.Repeat(-1, LitterFeeds.AllSlots).ToArray();
    private readonly bool[] _on = new bool[LitterFeeds.AllSlots];
    /// <summary>The worker's last answer for each slot's cell; null until the first.</summary>
    private readonly AcousticPathData?[] _path = new AcousticPathData?[LitterFeeds.AllSlots];
    /// <summary>Slots let go this frame: refilled next frame, so a stop and a start never share a frame's id.</summary>
    private readonly bool[] _letNow = new bool[LitterFeeds.AllSlots];
    private readonly List<(int Cell, float Score)> _candidates = new();
    private readonly int[] _chosen = new int[LitterFeeds.Slots];
    /// <summary>The thing each contact slot plays, by its id; <see cref="_hasThing"/> says whether it has one.</summary>
    private readonly int[] _thing = new int[LitterFeeds.ContactSlots];
    private readonly bool[] _hasThing = new bool[LitterFeeds.ContactSlots];
    private readonly List<TreadContact> _contacts = new();
    private readonly int[] _chosenThings = new int[LitterFeeds.ContactSlots];
    private readonly int[] _chosenAt = new int[LitterFeeds.ContactSlots];
    private readonly float[] _chosenScores = new float[LitterFeeds.ContactSlots];
    private int _askFrame;

    /// <summary>The slots sounding now: for the lab and the tests.</summary>
    public int Sounding => _on.Count(o => o);

    public MovingLitter(AudioEngineFacade audio) => _audio = audio;

    /// <summary>The moving litter round <paramref name="ear"/> this frame, the ground under it at
    /// <paramref name="groundY"/>; a null <paramref name="field"/> (the lever off, no layer yet) lets every voice go.</summary>
    public void Update(LitterField? field, Vector3 ear, float groundY, int listenerRegion)
    {
        if (field == null || !(field.CellMetres > 0f)) { Stop(); return; }
        float cell = field.CellMetres;
        int ci = (int)MathF.Floor((ear.X - field.X0) / cell), cj = (int)MathF.Floor((ear.Z - field.Z0) / cell);

        // The cells with leaves aloft in reach, by moving leaves over the square of the distance: the power each
        // brings to the ear.
        _candidates.Clear();
        for (int j = cj - ReachCells; j <= cj + ReachCells; j++)
            for (int i = ci - ReachCells; i <= ci + ReachCells; i++)
            {
                if (i < 0 || j < 0 || i >= field.NX || j >= field.NZ) continue;
                var (cx, cz) = Middle(field, i, j);
                if (!field.TryAt(cx, cz, out var kind, out _, out _, out _, out float aloft)
                    || kind != LitterKind.LeafLitter || !(aloft > 0f)) continue;
                float d2 = MathF.Max(1f, (cx - ear.X) * (cx - ear.X) + (cz - ear.Z) * (cz - ear.Z));
                _candidates.Add((j * field.NX + i, aloft / d2));
            }
        _candidates.Sort((a, b) => b.Score.CompareTo(a.Score));
        int n = Math.Min(LitterFeeds.Slots, _candidates.Count);
        for (int k = 0; k < n; k++) _chosen[k] = _candidates[k].Cell;

        // A slot whose cell is still chosen keeps it; the rest are let go and refilled with the newly chosen.
        Array.Clear(_letNow);
        for (int s = 0; s < LitterFeeds.Slots; s++)
            if (_cell[s] >= 0 && Array.IndexOf(_chosen, _cell[s], 0, n) < 0) { Let(s); _letNow[s] = true; }
        for (int k = 0; k < n; k++)
        {
            if (Array.IndexOf(_cell, _chosen[k]) >= 0) continue;
            int free = -1;
            for (int s = 0; s < LitterFeeds.Slots && free < 0; s++)
                if (_cell[s] < 0 && !_letNow[s]) free = s;
            if (free < 0) break;
            _cell[free] = _chosen[k];
        }

        _askFrame++;
        float height = MathF.Max(0.1f, ear.Y - groundY);
        float radius = cell / MathF.Sqrt(MathF.PI);
        for (int s = 0; s < LitterFeeds.Slots; s++)
        {
            if (_cell[s] < 0) continue;
            int i = _cell[s] % field.NX, j = _cell[s] / field.NX;
            var (cx, cz) = Middle(field, i, j);
            field.TryAt(cx, cz, out _, out _, out _, out _, out float aloft);
            var centre = new Vector3(cx, groundY, cz);
            // The cell as a disc of its area on the ground under the ear's height: its nearest and furthest leaves.
            float across = MathF.Sqrt((cx - ear.X) * (cx - ear.X) + (cz - ear.Z) * (cz - ear.Z));
            float near = MathF.Max(0f, across - radius);
            var feed = LitterFeeds.Feed[s];
            feed.MovingLeaves = aloft * cell * cell * LitterSynth.LeavesPerSquareMetre;
            feed.AirSpeed = _audio.Weather.SpeedAt(cx, LitterField.LiftHeightMetres, cz, _audio.Weather.Now);
            feed.NearMetres = MathF.Sqrt(near * near + height * height);
            feed.FarMetres = MathF.Sqrt((across + radius) * (across + radius) + height * height);
            feed.ReferenceDistance = MathF.Max(1f, Vector3.Distance(ear, centre));
            Play(s, centre, ear, listenerRegion);
        }
        UpdateContacts(field, ear, groundY, height, listenerRegion);
    }

    /// <summary>The things on dry leaves nearest for their rate, each in a slot of its own while it stays among them.</summary>
    private void UpdateContacts(LitterField field, Vector3 ear, float groundY, float height, int listenerRegion)
    {
        field.ContactsInto(_contacts);
        float reach = ReachCells * field.CellMetres;
        // The best few by rate over the square of the distance, picked by hand: a sort's comparer would be garbage
        // every frame.
        int n = 0;
        for (int k = 0; k < _contacts.Count; k++)
        {
            var contact = _contacts[k];
            float across = Across(contact, ear);
            if (!(contact.CoveredSquareMetresPerSecond > 0f) || across > reach) continue;
            float score = contact.CoveredSquareMetresPerSecond / MathF.Max(1f, across * across);
            int at = n < LitterFeeds.ContactSlots ? n++ : LitterFeeds.ContactSlots;
            while (at > 0 && _chosenScores[at - 1] < score)
            {
                if (at < LitterFeeds.ContactSlots) { _chosenScores[at] = _chosenScores[at - 1]; _chosenAt[at] = _chosenAt[at - 1]; }
                at--;
            }
            if (at < LitterFeeds.ContactSlots) { _chosenScores[at] = score; _chosenAt[at] = k; }
        }
        for (int k = 0; k < n; k++) _chosenThings[k] = _contacts[_chosenAt[k]].Id;

        for (int c = 0; c < LitterFeeds.ContactSlots; c++)
            if (_hasThing[c] && Array.IndexOf(_chosenThings, _thing[c], 0, n) < 0)
            {
                Let(LitterFeeds.Slots + c);
                _letNow[LitterFeeds.Slots + c] = true;
            }
        for (int k = 0; k < n; k++)
        {
            int had = -1;
            for (int c = 0; c < LitterFeeds.ContactSlots && had < 0; c++)
                if (_hasThing[c] && _thing[c] == _chosenThings[k]) had = c;
            if (had >= 0) continue;
            for (int c = 0; c < LitterFeeds.ContactSlots; c++)
                if (!_hasThing[c] && !_letNow[LitterFeeds.Slots + c]) { _thing[c] = _chosenThings[k]; _hasThing[c] = true; break; }
        }

        for (int k = 0; k < n; k++)
        {
            var contact = _contacts[_chosenAt[k]];
            int c = -1;
            for (int t = 0; t < LitterFeeds.ContactSlots && c < 0; t++)
                if (_hasThing[t] && _thing[t] == contact.Id) c = t;
            if (c < 0) continue;
            int s = LitterFeeds.Slots + c;
            var centre = new Vector3(contact.At.X, groundY, contact.At.Z);
            float across = Across(contact, ear);
            float near = MathF.Max(0f, across - contact.SpreadMetres);
            var feed = LitterFeeds.Feed[s];
            // Struck at a heel's speed, as often as feet pressing the same ground would strike them.
            feed.AirSpeed = LitterSynth.FootstepAir;
            feed.MovingLeaves = LitterSynth.MovingLeavesFor(ClicksPerSquareMetre * contact.CoveredSquareMetresPerSecond, feed.AirSpeed);
            feed.NearMetres = MathF.Sqrt(near * near + height * height);
            feed.FarMetres = MathF.Sqrt((across + contact.SpreadMetres) * (across + contact.SpreadMetres) + height * height);
            feed.ReferenceDistance = MathF.Max(1f, Vector3.Distance(ear, centre));
            Play(s, centre, ear, listenerRegion);
        }
    }

    private static float Across(in TreadContact c, Vector3 ear)
        => MathF.Sqrt((c.At.X - ear.X) * (c.At.X - ear.X) + (c.At.Z - ear.Z) * (c.At.Z - ear.Z));

    private static (float X, float Z) Middle(LitterField field, int i, int j)
        => (field.X0 + (i + 0.5f) * field.CellMetres, field.Z0 + (j + 0.5f) * field.CellMetres);

    /// <summary>The level a slot is placed by until its voice has measured one, dB at a metre.</summary>
    private const float UnmeasuredDb = 30f;

    private void Play(int slot, Vector3 centre, Vector3 ear, int listenerRegion)
    {
        var feed = LitterFeeds.Feed[slot];
        // Asked from a little over the ground, as a rain patch's surface is: the ground itself is no wall.
        var from = centre + new Vector3(0f, 0.5f, 0f);
        int probe = Voices.IdFor(VoiceKind.Probe, VoiceRegistry.NoEntity, VoiceRegistry.LitterProbe(slot));
        float distance = Vector3.Distance(ear, from);
        int every = distance > 15f ? 2 : 1;
        if (Worker != null && _askFrame % every == slot % every)
            Worker.EnqueueRequest(new AcousticRequest
            {
                EntityId = probe, ListenerPos = ear, SourcePos = from, SourceRadius = AudioEmission.MinOcclusionRadius,
            });
        if (Worker != null && Worker.TryGetDirectFor(probe, from, 0f, ear, EarSpeed, out var answer)) _path[slot] = answer;
        if (_path[slot] is not AcousticPathData path) return;
        int id = Voices.IdFor(VoiceKind.Litter, VoiceRegistry.NoEntity, slot);
        float level = feed.LevelDb;
        if (float.IsNaN(level)) level = UnmeasuredDb;
        float extent = feed.ReferenceDistance;
        var (gain, reference) = _audio.Hearing.Place(level, extent);
        float headroom = PhysicalVoiceState.HeadroomGain(LitterVoiceState.HeadroomDb);
        var e = new SpatialEmitter
        {
            EntityId = id,
            Seed = VoiceRegistry.SeedOf(VoiceKind.Litter, VoiceRegistry.NoEntity, slot),
            SoundId = "litter",
            IsSynth = true,
            PhysicalKey = LitterFeeds.Key(slot),
            EngineKey = "",
            Mode = PlaybackMode.LoopOne,
            Type = EmitterType.WorldLocked,
            Position = centre,
            ApparentPosition = path.ApparentPosition,
            Volume = gain * headroom,
            HeadroomGain = headroom,
            EarLevelDb = level,
            MinDistance = reference,
            ExtentMetres = extent,
            Range = _audio.Hearing.AudibleRange(level),
            Pitch = 1f,
            EngineRunning = true,
            CarriesPath = true,
            Occlusion = path.Occlusion,
            ApertureFactor = path.ApertureFactor,
            TransmissionBleed = path.TransmissionBleed,
            EqLow = path.EqLow, EqMid = path.EqMid, EqHigh = path.EqHigh,
            AirLowDb = path.AirLowDb, AirMidDb = path.AirMidDb, AirHighDb = path.AirHighDb,
            EffectiveDistance = MathF.Max(extent, path.EffectiveDistance),
            TargetRegionId = path.RegionId >= 0 ? path.RegionId : listenerRegion,
        };
        Voices.Declare(id, VoiceRegistry.NoEntity, VoiceKind.Litter, centre, level);
        Voices.Submit(e);
        _on[slot] = true;
    }

    private void Let(int slot)
    {
        if (_on[slot] && Voices.TryIdOf(VoiceKind.Litter, VoiceRegistry.NoEntity, slot, out int id)) Voices.Stop(id);
        _on[slot] = false;
        _cell[slot] = -1;
        if (slot >= LitterFeeds.Slots) _hasThing[slot - LitterFeeds.Slots] = false;
        _path[slot] = null;
        var feed = LitterFeeds.Feed[slot];
        feed.MovingLeaves = 0f;
        feed.LevelDb = float.NaN;
    }

    /// <summary>Lets every litter voice go: the lever is off, or the world was left.</summary>
    public void Stop()
    {
        for (int s = 0; s < LitterFeeds.AllSlots; s++) Let(s);
    }
}
