using System.Numerics;
using Arch.Core;
using OpenFPS.Models;
using OpenFPS.Common.Components;
using OpenFPS.Sound;
using OpenFPS.Environment;
using OpenFPS.Acoustics;
using OpenFPS.Server.Core;

namespace OpenFPS.Server.Systems;

/// <summary>
/// Marks a body as a person with a voice. Server-only: the client never needs it, because what a
/// person says reaches it as a world sound that names the voice.
/// </summary>
public struct Pedestrian
{
    public string Voice;
    /// <summary>Two people walking together share this ("" for somebody on their own).</summary>
    public string Pair;
    /// <summary>The name of somebody in particular (CharacterSystem: "Alex"), or "" for a passer-by.
    /// What a character says is their own (PedestrianSpeech.Homeless), not the crowd's.</summary>
    public string Character;
}

/// <summary>
/// People in the street saying things: hello to someone they pass, sorry to someone they bump,
/// goodbye as they part, and their half of a phone call.
///
/// Every line is a world sound from a body's mouth, so everyone near hears it from the same place.
/// A line is only used when the world makes it true: "Morning" by the game clock, "Looks like rain"
/// when a wet front is coming in.
/// </summary>
public sealed partial class PedestrianSpeech
{
    /// <summary>Close enough that a hello is meant for you: a pavement's width and a step.</summary>
    public const float GreetMetres = 4f;
    /// <summary>Shoulders touching. People are not solid to each other here, so this is how close
    /// somebody walked into them.</summary>
    public const float BumpMetres = 0.75f;
    /// <summary>How much of a straight-ahead cone counts as "in front": 80 degrees either side.</summary>
    public const float FacingCos = 0.17f;
    /// <summary>Most people say something to someone they pass; not everybody.</summary>
    public const float GreetChance = 0.7f;
    /// <summary>Of those who said hello, how many add a goodbye as you part.</summary>
    public const float PartChance = 0.35f;
    /// <summary>A person greets the same passer-by once, then not again for this long.</summary>
    public const double MeetAgainSeconds = 90;
    public const double BumpAgainSeconds = 6;
    /// <summary>Standing in front of somebody who has stopped, for this long, gets asked what you want.</summary>
    public const double LingerSeconds = 2.5;
    public const double HelpAgainSeconds = 60;
    /// <summary>Two strangers passing, how often one says hello to the other.</summary>
    public const float StrangerGreetChance = 0.3f;
    /// <summary>
    /// How far a phone call is worth saying out loud, metres: where a normal voice has fallen to about
    /// 30 dB SPL (62 dB at a metre, less 32), under any street's background. The mixer's range is a cost
    /// bound of hundreds of metres; this is whether anybody could hear it.
    /// </summary>
    public const float HeardMetres = 40f;
    /// <summary>How often a phone line, for somebody who has stories, is one of them.</summary>
    public const double StoryChance = 0.2;
    /// <summary>A beat between one person finishing and the other answering.</summary>
    public const float ReplyGapSeconds = 0.3f;
    /// <summary>Of calls made, how many go to voicemail.</summary>
    public const double VoicemailChance = 0.12;
    /// <summary>Of calls made, how many are one of the recorded calls played through.</summary>
    public const double ScriptedCallChance = 0.5;
    /// <summary>Two people walking together start a conversation when somebody is near, then not
    /// another for this long, seconds.</summary>
    public const double TalkAgainSeconds = 90;
    /// <summary>A gap between one person finishing and the other answering, seconds: in speech it is
    /// usually a fifth of a second or so (Stivers et al. 2009).</summary>
    public const float TurnGapSeconds = 0.25f;
    /// <summary>Somebody on their own says something to nobody (mutters, reads a text out, remarks on
    /// the weather) about this often, while somebody is near enough to hear, seconds.</summary>
    public const double RemarkEverySeconds = 150;
    /// <summary>A remark to nobody is only made with somebody within this, metres.</summary>
    public const float RemarkHeardMetres = 15f;

    private sealed class Person
    {
        public required string Voice;
        public double BusyUntil;
        public string LastLine = "";
        public double CallUntil = double.NegativeInfinity;
        /// <summary>An ordinary call is open until its goodbye is said: by the clock alone, a call
        /// whose next line fell due after CallUntil stopped in silence.</summary>
        public bool OnCall;
        public double NextCallCheck;
        public double NextPhoneLine;
        public bool ToldStory;
        public Vector3 LastPosition;
        public double NextRemark;
        /// <summary>A scripted call in progress, and how far through it.</summary>
        public IReadOnlyList<Speech.CallTurn>? Script;
        public int ScriptAt;
    }

    private sealed class Encounter
    {
        public double LastMet = double.NegativeInfinity;
        public double LastBump = double.NegativeInfinity;
        public bool WillPart;
        public float Closest = float.MaxValue;
        public double LingerSince = double.NaN;
        public double LastHelp = double.NegativeInfinity;
    }

    private readonly Dictionary<(string Map, int Id), Person> _people = new();
    private readonly Dictionary<(string Map, int Person, int Other), Encounter> _encounters = new();
    private readonly Random _rng;
    private readonly HashSet<(string, int)> _seen = new();

    public PedestrianSpeech(Random? rng = null) { _rng = rng ?? new Random(); }

    // ── Voices ──────────────────────────────────────────────────────────────────────────────────

    private static readonly Dictionary<string, int> _nextVoice = new();

    /// <summary>The voices Cody picked out (2026-09-27): each is handed out twice as often, so the city
    /// hears them more and the older voices less.</summary>
    public static readonly IReadOnlyList<string> Favourites =
        new[] { "joel", "seanterry", "joeb", "ben", "alec", "fluke", "camel" };

    private static IReadOnlyList<string>? _walkerVoices;

    /// <summary>Everybody who can greet you, with the favourites in twice. Not a character's voice:
    /// there is one Alex, and a passer-by in his voice would be him twice.</summary>
    public static IReadOnlyList<string> WalkerVoices => _walkerVoices ??=
        PasserByVoices().Concat(PasserByVoices().Where(Favourites.Contains)).ToArray();

    private static IEnumerable<string> PasserByVoices() => Speech.VoicesWith("greet").Where(v => !IsCharacterVoice(v));

    /// <summary>The categories that make a voice somebody in particular (homeless_money, ...): a voice
    /// that recorded them is a character's (Alex), never handed to a walker, a driver or a pair.</summary>
    public const string CharacterCategoryPrefix = "homeless_";

    /// <summary>Whether a voice belongs to a character rather than to the crowd.</summary>
    public static bool IsCharacterVoice(string voice)
        => Speech.Takes.Any(t => t.Voice == voice && t.Category.StartsWith(CharacterCategoryPrefix, StringComparison.Ordinal));

    /// <summary>The next voice for a new person on a map, in turn, so a dozen people are a dozen voices.</summary>
    public static string NextVoice(string mapId) => Next("walk:" + mapId, WalkerVoices);

    private static readonly Dictionary<(string Map, string Pair), (string A, string B)> _pairVoices = new();

    /// <summary>
    /// The voice for one of two people walking together: the two voices of a recorded conversation,
    /// handed out in turn, so each pair has something to say to each other.
    /// </summary>
    public static string PairVoice(string mapId, string pair, bool second)
    {
        lock (_pairVoices)
        {
            if (!_pairVoices.TryGetValue((mapId, pair), out var v))
            {
                var pairs = Speech.ConversationPairs;
                if (pairs.Count == 0) return NextVoice(mapId);
                int n = _nextVoice.GetValueOrDefault("pair:" + mapId); _nextVoice["pair:" + mapId] = n + 1;
                _pairVoices[(mapId, pair)] = v = pairs[n % pairs.Count];
            }
            return second ? v.B : v.A;
        }
    }

    /// <summary>The next driver's voice: somebody with something to yell.</summary>
    public static string NextDriverVoice(string mapId)
        => Next("drive:" + mapId, Speech.VoicesWith("yell").Where(v => !IsCharacterVoice(v)).ToArray());

    private static string Next(string key, IReadOnlyList<string> voices)
    {
        if (voices.Count == 0) return "";
        lock (_nextVoice)
        {
            int n = _nextVoice.GetValueOrDefault(key);
            _nextVoice[key] = n + 1;
            return voices[n % voices.Count];
        }
    }

    // ── Each tick ───────────────────────────────────────────────────────────────────────────────

    public void Update(string mapId, World world, double now, SpeechConditions cond,
                       Action<int, string, TransientSound> say)
    {
        var people = new List<(int Id, Vector3 At, Vector3 Forward, float Speed, string Voice)>();
        var characters = new List<(int Id, Vector3 At, Vector3 Forward, float Speed, string Voice)>();
        var pairs = new Dictionary<string, List<int>>();
        world.Query(new QueryDescription().WithAll<Transform, Velocity, Pedestrian>().WithNone<DeadComponent>(),
            (Entity e, ref Transform t, ref Velocity v, ref Pedestrian p) =>
            {
                if (string.IsNullOrEmpty(p.Voice)) return;
                if (!string.IsNullOrEmpty(p.Character))
                {
                    // Somebody in particular: what they say is their own (Homeless), not the crowd's.
                    var cf = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                    cf.Y = 0f;
                    cf = cf.LengthSquared() > 1e-6f ? Vector3.Normalize(cf) : Vector3.UnitZ;
                    characters.Add((e.Id, t.Position, cf, new Vector2(v.Linear.X, v.Linear.Z).Length(), p.Voice));
                    return;
                }
                if (!string.IsNullOrEmpty(p.Pair))
                {
                    if (!pairs.TryGetValue(p.Pair, out var members)) pairs[p.Pair] = members = new List<int>();
                    members.Add(people.Count);
                }
                var fwd = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                fwd.Y = 0f;
                fwd = fwd.LengthSquared() > 1e-6f ? Vector3.Normalize(fwd) : Vector3.UnitZ;
                people.Add((e.Id, t.Position, fwd, new Vector2(v.Linear.X, v.Linear.Z).Length(), p.Voice));
            });
        PruneGone(mapId, people.Concat(characters).ToList());
        if (people.Count == 0 && characters.Count == 0) return;

        var players = new List<(int Id, Vector3 At, float Speed)>();
        world.Query(new QueryDescription().WithAll<Transform, PlayerComponent>().WithNone<DeadComponent>(),
            (Entity e, ref Transform t, ref PlayerComponent pc) =>
            {
                if (pc.IsInVehicle) return;
                float speed = world.Has<Velocity>(e) ? new Vector2(world.Get<Velocity>(e).Linear.X, world.Get<Velocity>(e).Linear.Z).Length() : 0f;
                players.Add((e.Id, t.Position, speed));
            });

        SeeFalls(mapId, world, people.Concat(characters).ToList(), players, now);
        SayHelpCalls(mapId, people.Concat(characters).ToList(), players, now, cond, say);

        foreach (var p in people)
        {
            var me = Get(mapId, p.Id, p.Voice, now);
            me.LastPosition = p.At;
            foreach (var q in players)
                Meet(mapId, p, me, q, now, cond, say);
            Phone(p, me, players, now, cond, say);
            Remark(p, me, players, now, cond, say);
        }
        foreach (var ch in characters)
            Panhandle(mapId, world, ch, people, players, now, cond, say);
        // A character startles at a shot like anybody, and is asked nothing by the crowd.
        React(mapId, people.Concat(characters).ToList(), players, now, say);
        foreach (var (pair, members) in pairs)
            if (members.Count == 2) Converse(mapId, pair, people[members[0]], people[members[1]], players, now, say);

        // Strangers passing only where a player could hear: elsewhere it is a hello sent to every
        // client on the map from three hundred metres away.
        for (int i = 0; i < people.Count; i++)
        {
            var a = people[i];
            if (!players.Any(q => Vector3.Distance(q.At, a.At) < HeardMetres)) continue;
            for (int j = i + 1; j < people.Count; j++)
                Pass(mapId, a, people[j], now, cond, say);
        }
    }

    private Person Get(string mapId, int id, string voice, double now)
    {
        if (!_people.TryGetValue((mapId, id), out var me) || me.Voice != voice)
        {
            me = new Person { Voice = voice, NextCallCheck = now + Uniform(5, 60), NextRemark = now + Uniform(20, 2 * RemarkEverySeconds) };
            _people[(mapId, id)] = me;
        }
        return me;
    }

    private void PruneGone(string mapId, List<(int Id, Vector3 At, Vector3 Forward, float Speed, string Voice)> people)
    {
        _seen.Clear();
        foreach (var p in people) _seen.Add((mapId, p.Id));
        foreach (var key in _people.Keys.Where(k => k.Map == mapId && !_seen.Contains(k)).ToList())
        {
            _people.Remove(key);
            lock (_panhandlers) _panhandlers.Remove(key);
            foreach (var enc in _encounters.Keys.Where(k => k.Map == mapId && (k.Person == key.Id || k.Other == key.Id)).ToList())
                _encounters.Remove(enc);
        }
    }

    /// <summary>Bodies already looked at by the people, by map and corpse id: a fall is seen once.</summary>
    private readonly HashSet<(string Map, int Id)> _seenFalls = new();

    /// <summary>
    /// A person who can see somebody fall is frightened by it, and remembers who and where. Only people
    /// near a player are awake (section 4's cost rule), and only a body within sight is looked at.
    /// </summary>
    private void SeeFalls(string mapId, World world, List<(int Id, Vector3 At, Vector3 Forward, float Speed, string Voice)> people,
                          List<(int Id, Vector3 At, float Speed)> players, double now)
    {
        var sight = SightFor?.Invoke(mapId);
        if (sight == null || people.Count == 0 || players.Count == 0) return;
        world.Query(new QueryDescription().WithAll<Transform, Corpse>(),
            (Entity e, ref Transform t, ref Corpse corpse) =>
            {
                if (!_seenFalls.Add((mapId, e.Id))) return;
                foreach (var p in people)
                {
                    if (Vector3.Distance(p.At, t.Position) > 100f) continue;
                    // The mind wakes only where a player could hear what happens.
                    if (!players.Any(q => Apart(q.At, p.At) < HeardMetres)) continue;
                    var eye = p.At + Vector3.UnitY * EarHeight;
                    var seen = t.Position + Vector3.UnitY * 0.3f;
                    if (!sight.CanSee(eye, p.Forward, seen)) continue;
                    Minds.Witness(mapId, p.Id, p.Voice, new Witnessed(
                        WitnessKind.PersonFell, t.Position, e.Id, Certainty.Saw, 0.8f, 0f, Sudden: true,
                        double.IsNaN(corpse.LaidAt) ? now : Math.Min(now, corpse.LaidAt)), now);
                }
            });
    }

    /// <summary>
    /// Says a queued call for help on the person's own phone lines, once, when somebody is near enough to
    /// hear it. The call itself is already recorded; this is only the sound of it.
    /// </summary>
    private void SayHelpCalls(string mapId, List<(int Id, Vector3 At, Vector3 Forward, float Speed, string Voice)> people,
                              List<(int Id, Vector3 At, float Speed)> players, double now, SpeechConditions cond,
                              Action<int, string, TransientSound> say)
    {
        List<HelpCall> mine;
        lock (_helpQueue)
        {
            mine = _helpQueue.Where(c => c.MapId == mapId).ToList();
            _helpQueue.RemoveAll(c => c.MapId == mapId);
        }
        foreach (var call in mine)
        {
            var p = people.FirstOrDefault(x => x.Id == call.PersonId);
            if (p.Voice == null) continue;                          // gone since the call was made
            if (!players.Any(q => Vector3.Distance(q.At, p.At) < HeardMetres)) continue;
            var me = Get(mapId, p.Id, p.Voice, now);
            if (now < me.BusyUntil) { lock (_helpQueue) _helpQueue.Add(call); continue; }
            string hello = Pick(me, StreetLines.Answer, "phone_answer");
            if (hello.Length == 0) continue;
            Say(p, me, hello, Speech.RaisedDb, 0f, now, say);
            string talk = Pick(me, StreetLines.PhoneTalk(cond), "chatter");
            if (talk.Length == 0) continue;
            float gap = LengthOf(me.Voice, hello) + ReplyGapSeconds;
            Say(p, me, talk, Speech.RaisedDb, gap, now, say);
        }
    }

    private Encounter EncounterFor(string mapId, int person, int other)
    {
        if (!_encounters.TryGetValue((mapId, person, other), out var enc))
            _encounters[(mapId, person, other)] = enc = new Encounter();
        return enc;
    }

    /// <summary>Horizontal distance, or infinity for somebody on another floor.</summary>
    private static float Apart(Vector3 a, Vector3 b)
        => MathF.Abs(a.Y - b.Y) > 2.5f ? float.PositiveInfinity : new Vector2(a.X - b.X, a.Z - b.Z).Length();

    private static bool InFront(Vector3 at, Vector3 forward, Vector3 other)
    {
        var to = new Vector3(other.X - at.X, 0f, other.Z - at.Z);
        float len = to.Length();
        return len < 1e-3f || Vector3.Dot(forward, to / len) >= FacingCos;
    }

    /// <summary>A person and a player: bumped, greeted, parted from, or stood in front of.</summary>
    private void Meet(string mapId, (int Id, Vector3 At, Vector3 Forward, float Speed, string Voice) p, Person me,
                      (int Id, Vector3 At, float Speed) q, double now, SpeechConditions cond,
                      Action<int, string, TransientSound> say)
    {
        float d = Apart(p.At, q.At);
        if (d > 8f) return;
        var enc = EncounterFor(mapId, p.Id, q.Id);
        bool free = now >= me.BusyUntil;
        bool onPhone = OnPhone(me, now);

        if (d < BumpMetres && now - enc.LastBump > BumpAgainSeconds && free)
        {
            enc.LastBump = now;
            enc.LastMet = now;            // walked into you: that is the meeting, no hello after it
            enc.WillPart = false;
            bool annoyed = _rng.NextDouble() < 0.15;
            string line = annoyed ? Pick(me, StreetLines.Annoyed, "annoyed") : Pick(me, StreetLines.Sorry, "polite");
            Say(p, me, line, line == "polite_watch_it" ? Speech.RaisedDb : Speech.NormalDb, 0f, now, say);
            return;
        }

        if (d < GreetMetres && now - enc.LastMet > MeetAgainSeconds && free && InFront(p.At, p.Forward, q.At))
        {
            enc.LastMet = now;
            enc.Closest = d;
            enc.WillPart = false;
            if (!onPhone && _rng.NextDouble() < GreetChance)
            {
                Say(p, me, Pick(me, StreetLines.Greetings(cond), "greet"), Speech.NormalDb, 0f, now, say);
                enc.WillPart = _rng.NextDouble() < PartChance;
            }
            return;
        }

        if (enc.WillPart)
        {
            enc.Closest = MathF.Min(enc.Closest, d);
            if (d > 7f) enc.WillPart = false;
            else if (free && d > enc.Closest + 1.5f && d > 2f)
            {
                enc.WillPart = false;
                Say(p, me, Pick(me, StreetLines.Partings(cond), "bye"), Speech.NormalDb, 0f, now, say);
            }
        }

        bool standing = p.Speed < 0.2f && q.Speed < 0.3f && d < 2f && InFront(p.At, p.Forward, q.At);
        if (!standing) { enc.LingerSince = double.NaN; return; }
        if (double.IsNaN(enc.LingerSince)) enc.LingerSince = now;
        if (now - enc.LingerSince >= LingerSeconds && now - enc.LastHelp > HelpAgainSeconds && free && !onPhone)
        {
            enc.LastHelp = now;
            enc.LastMet = now;
            Say(p, me, Pick(me, StreetLines.Help), Speech.NormalDb, 0f, now, say);
        }
    }

    /// <summary>
    /// A phone call: a scripted one played through, or an ordinary one (answer, their half with gaps
    /// for the other end, ring off). Kept going unheard; only said aloud when <paramref name="heard"/>.
    /// </summary>
    private void Phone((int Id, Vector3 At, Vector3 Forward, float Speed, string Voice) p, Person me, double now,
                       SpeechConditions cond, Action<int, string, TransientSound> say, bool heard)
    {
        if (now < me.CallUntil && me.Script != null)
        {
            if (now < me.NextPhoneLine || now < me.BusyUntil) return;
            if (me.ScriptAt >= me.Script.Count) { me.Script = null; me.CallUntil = now; me.NextCallCheck = now + Uniform(60, 180); return; }
            var turn = me.Script[me.ScriptAt++];
            if (turn.Line == null)
            {
                // The far end talking.
                me.NextPhoneLine = now + turn.Pause;
                if (turn.Pause >= 3f && _rng.NextDouble() < 0.3 && heard)
                {
                    string mm = Pick(me, StreetLines.Listening, "phone_listen");
                    if (mm.Length > 0) Say(p, me, mm, Speech.NormalDb, (float)Uniform(0.8, turn.Pause - 1.5), now, say);
                }
                return;
            }
            if (heard) Say(p, me, turn.Line, Speech.NormalDb, 0f, now, say);
            me.NextPhoneLine = now + LengthOf(me.Voice, turn.Line) + Uniform(0.2, 0.6);
            return;
        }
        if (me.OnCall)
        {
            if (now < me.NextPhoneLine || now < me.BusyUntil) return;
            bool last = now + 6 > me.CallUntil;
            // A story at most once a call.
            var stories = Speech.LinesOf(me.Voice, "story")
                .Where(l => Speech.Find(me.Voice, l) is { } t && HomelessLines.StoryTrueNow(t.Text, cond)).ToList();
            if (!last && !me.ToldStory && stories.Count > 0 && _rng.NextDouble() < StoryChance)
            {
                me.ToldStory = true;
                string story = Pick(me, stories);
                if (heard) Say(p, me, story, Speech.NormalDb, 0f, now, say);
                me.CallUntil = Math.Max(me.CallUntil, now + LengthOf(me.Voice, story) + 10);
                me.NextPhoneLine = now + LengthOf(me.Voice, story) + Uniform(2, 5);
                return;
            }
            string line = last ? Pick(me, StreetLines.RingOff, "phone_end")
                        : _rng.NextDouble() < 0.06 ? Pick(me, Array.Empty<string>(), "phone_signal")
                        : _rng.NextDouble() < 0.55 ? Pick(me, StreetLines.Listening, "phone_listen")
                        : Pick(me, StreetLines.PhoneTalk(cond), "chatter");
            if (heard) Say(p, me, line, Speech.NormalDb, 0f, now, say);
            if (last) { me.OnCall = false; me.CallUntil = now; me.NextCallCheck = now + Uniform(60, 180); return; }
            me.NextPhoneLine = now + LengthOf(me.Voice, line) + Uniform(3, 10);
            // A line due after the call was meant to end is its goodbye, and the call lasts until then,
            // so everybody else still sees somebody on the phone.
            me.CallUntil = Math.Max(me.CallUntil, me.NextPhoneLine);
            return;
        }
        if (now < me.NextCallCheck || now < me.BusyUntil) return;
        me.NextCallCheck = now + Uniform(45, 150);
        if (_rng.NextDouble() >= 0.35) return;
        me.CallUntil = now + Uniform(30, 90);
        me.ToldStory = false;
        if (_rng.NextDouble() < VoicemailChance && Speech.LinesOf(me.Voice, "phone_voicemail").Count > 0)
        {
            string message = Pick(me, Array.Empty<string>(), "phone_voicemail");
            if (heard) Say(p, me, message, Speech.NormalDb, 0f, now, say);
            me.CallUntil = now; me.NextCallCheck = now + Uniform(60, 180);
            return;
        }
        var scripts = Speech.CallsFor(me.Voice);
        if (scripts.Count > 0 && _rng.NextDouble() < ScriptedCallChance)
        {
            me.Script = scripts[_rng.Next(scripts.Count)];
            me.ScriptAt = 0;
            me.CallUntil = now + 600;           // until the script ends
            me.NextPhoneLine = now;
            return;
        }
        me.Script = null;
        me.OnCall = true;
        string hello = Pick(me, StreetLines.Answer, "phone_answer");
        if (heard) Say(p, me, hello, Speech.NormalDb, 0f, now, say);
        me.NextPhoneLine = now + LengthOf(me.Voice, hello) + Uniform(2, 5);
    }

    private void Phone((int Id, Vector3 At, Vector3 Forward, float Speed, string Voice) p, Person me,
                       List<(int Id, Vector3 At, float Speed)> players, double now, SpeechConditions cond,
                       Action<int, string, TransientSound> say)
    {
        bool heard = players.Any(q => Vector3.Distance(q.At, p.At) < HeardMetres);
        Phone(p, me, now, cond, say, heard);
    }

    private readonly Dictionary<(string Map, string Pair), double> _nextTalk = new();

    /// <summary>
    /// Two people walking together play one of their recorded conversations, turn by turn, when a
    /// player is near enough to hear and neither is busy.
    /// </summary>
    private void Converse(string mapId, string pair, (int Id, Vector3 At, Vector3 Forward, float Speed, string Voice) x,
                          (int Id, Vector3 At, Vector3 Forward, float Speed, string Voice) y,
                          List<(int Id, Vector3 At, float Speed)> players, double now, Action<int, string, TransientSound> say)
    {
        if (now < _nextTalk.GetValueOrDefault((mapId, pair))) return;
        if (Apart(x.At, y.At) > 3f || !players.Any(q => Apart(q.At, x.At) < HeardMetres)) return;
        var px = _people[(mapId, x.Id)]; var py = _people[(mapId, y.Id)];
        if (now < px.BusyUntil || now < py.BusyUntil || OnPhone(px, now) || OnPhone(py, now)) return;
        var talks = Speech.ConversationsBetween(x.Voice, y.Voice);
        if (talks.Count == 0) { _nextTalk[(mapId, pair)] = now + 600; return; }
        var talk = talks[_rng.Next(talks.Count)];
        float t = 0f;
        foreach (var turn in talk.Turns)
        {
            bool isX = (turn.Who == "A") == (talk.A == x.Voice);
            var (who, me) = isX ? (x, px) : (y, py);
            if (turn.Line == null) { t += 0.8f; continue; }          // a laugh, a sigh: not recorded yet
            if (turn.Cut) t = MathF.Max(0f, t - 0.3f);                  // cuts in before the other has quite finished
            Say(who, me, turn.Line, Speech.NormalDb, t, now, say);
            t += LengthOf(me.Voice, turn.Line) + TurnGapSeconds * (float)Uniform(0.6, 1.6);
        }
        px.BusyUntil = py.BusyUntil = now + t;
        _nextTalk[(mapId, pair)] = now + t + TalkAgainSeconds * (0.7 + 0.6 * _rng.NextDouble());
    }

    /// <summary>Somebody on their own says something to nobody: muttered, so only when somebody is
    /// close enough to catch it.</summary>
    private void Remark((int Id, Vector3 At, Vector3 Forward, float Speed, string Voice) p, Person me,
                        List<(int Id, Vector3 At, float Speed)> players, double now, SpeechConditions cond,
                        Action<int, string, TransientSound> say)
    {
        if (now < me.NextRemark || now < me.BusyUntil || OnPhone(me, now)) return;
        me.NextRemark = now + RemarkEverySeconds * (0.5 + _rng.NextDouble());
        if (!players.Any(q => Apart(q.At, p.At) < RemarkHeardMetres)) return;
        var cats = StreetLines.Remarks(cond).Where(c => Speech.LinesOf(me.Voice, c).Count > 0).ToList();
        if (p.Speed < 0.2f && Speech.LinesOf(me.Voice, "waiting").Count > 0) cats.Add("waiting");
        if (cats.Count == 0) return;
        string cat = cats[_rng.Next(cats.Count)];
        // The weather and hour categories are only offered when true; the rest can still name an hour.
        bool offeredWhenTrue = cat.StartsWith("weather_", StringComparison.Ordinal) || cat.StartsWith("time_", StringComparison.Ordinal);
        var lines = Speech.LinesOf(me.Voice, cat)
            .Where(l => l != me.LastLine && (offeredWhenTrue || Speech.Find(me.Voice, l) is { } t && HomelessLines.TrueNow(t.Text, cond)))
            .ToList();
        if (lines.Count == 0) return;
        float db = cat is "mutter" or "think_aloud" ? HomelessLines.MutterDb : Speech.NormalDb;
        Say(p, me, lines[_rng.Next(lines.Count)], db, 0f, now, say);
    }

    // ── Reactions ──────────────────────────────────────────────────────────────────────────────
    //
    // A sound is heard when it reaches a person's ear above their threshold, by the same paths the
    // player's ears use (Hearing). What they say is decided by how loud and how sudden it is, never by
    // what it is called: a crack is a loud, short knock; a horn is a loud, lasting one.

    /// <summary>
    /// A sudden sound is noticed at about 10 dB over the street's own level: 65 dB SPL at the ear over a
    /// city street's roughly 55 dB(A) (U.S. EPA, Information on Levels of Environmental Noise Requisite
    /// to Protect Public Health, 550/9-74-004, 1974, Ldn 55 dB(A)).
    /// </summary>
    public const float NoticeDb = 65f;
    /// <summary>A crack's own level at a metre: a shot, a pane going. Quieter knocks are street life, not a
    /// gunshot, and are not reaction events.</summary>
    public const float CrackSourceDb = 110f;
    /// <summary>A horn's own level at a metre. A loud sound that lasts is horn-like (a horn, an alarm).</summary>
    public const float HornSourceDb = 100f;
    /// <summary>A crack this loud at the ear is "near": people duck and swear rather than ask what it was.
    /// About 40 m from a shot in the open (140 dB at a metre, spreading), or closer behind a wall.</summary>
    public const float ShotNearDb = 108f;
    /// <summary>How far a reaction is looked for, metres: the old far range, a cost bound only (the level
    /// decides who is in it).</summary>
    public const float ReactionRangeMetres = 400f;
    /// <summary>A person's ear above the feet, metres.</summary>
    public const float EarHeight = 1.6f;

    private readonly record struct Reaction(string Map, int Source, Vector3 At, SourceLevel Level, bool Sudden, double When);

    /// <summary>A reaction's ears, frozen where they stood when the sound came, and asked a few a tick:
    /// the many-ears routing is not done in one tick on the city (docs/SOUND_LIBRARY_BOUNDARY.md 23.4).</summary>
    private sealed class PendingReaction
    {
        public required Reaction Sound;
        public required List<(int Id, Vector3 Ear)> Ears;
        public required Heard[] Heard;
        public int Next;
    }

    /// <summary>Ears asked a tick: the many-ears call is about 0.16 ms an ear on the city, so four stay
    /// under the millisecond the design asks. What each ear hears is the same as if all were asked at once,
    /// because the ears are frozen where they stood when the sound came.</summary>
    private const int EarsPerTick = 4;
    private readonly List<PendingReaction> _pending = new();

    /// <summary>The server's hearing for a map, one graph per map (GameServer). Null until it is made.</summary>
    public Func<string, Hearing?>? HearingFor { get; set; }

    /// <summary>The server's sight for a map, made from the same world as the hearing. Null until it is made.</summary>
    public Func<string, Sight?>? SightFor { get; set; }

    /// <summary>The minds the server keeps for its people: what a person perceives is recorded there and
    /// decides what the drives do. The hosts share this one so an ear and a body are the same person.</summary>
    public PeopleMinds Minds { get; set; } = new();

    /// <summary>A call for help a person made, kept for the dispatch that comes later: who, where, what
    /// they perceived and when. Nothing answers it yet.</summary>
    public readonly record struct HelpCall(string MapId, int PersonId, string Voice, Vector3 At, string Report, double When);

    private readonly List<HelpCall> _helpCalls = new();
    public IReadOnlyList<HelpCall> HelpCalls { get { lock (_helpCalls) return _helpCalls.ToList(); } }

    private readonly List<HelpCall> _helpQueue = new();

    /// <summary>
    /// A person calls for help about what they perceived. The call is recorded at once and said on one
    /// of the walkers' own phone lines when somebody is near enough to hear it; nothing answers it yet.
    /// </summary>
    public void RequestHelp(string mapId, int personId, string voice, Vector3 at, string report, double now)
    {
        var call = new HelpCall(mapId, personId, voice, at, report, now);
        lock (_helpCalls) _helpCalls.Add(call);
        lock (_helpQueue) _helpQueue.Add(call);
        Serilog.Log.Information("HELP CALL on {Map}: e{Id} {Voice} at {At} reports \"{Report}\".",
                                mapId, personId, voice, at, report);
    }

    private readonly List<Reaction> _happened = new();

    /// <summary>Every sound event the server sends (GameServer.EmitWorldAudio): a loud, sudden knock or a
    /// loud, lasting sound is kept for the people to hear.</summary>
    public void Heard(string mapId, int sourceId, string label, IReadOnlyList<TransientSound> sounds, double now)
    {
        if (sounds.Count == 0) return;
        var loudest = sounds[0];
        foreach (var sound in sounds) if (sound.LevelDb > loudest.LevelDb) loudest = sound;
        bool sudden = loudest.Character == SoundCharacter.Knock && loudest.DecaySeconds <= 1.5f
                      && loudest.LevelDb >= CrackSourceDb;
        bool lasting = !sudden && loudest.LevelDb >= HornSourceDb && loudest.DecaySeconds >= 0.4f;
        if (!sudden && !lasting) return;
        var level = new SourceLevel(loudest.LevelDb, loudest.LevelDb, loudest.LevelDb);
        lock (_happened) _happened.Add(new Reaction(mapId, sourceId, loudest.Position, level, sudden, now));
    }

    private void React(string mapId, List<(int Id, Vector3 At, Vector3 Forward, float Speed, string Voice)> people,
                       List<(int Id, Vector3 At, float Speed)> players, double now, Action<int, string, TransientSound> say)
    {
        var hearing = HearingFor?.Invoke(mapId);
        if (hearing == null)
        {
            lock (_happened) _happened.RemoveAll(h => h.Map == mapId && now - h.When > 5);
            return;
        }

        // The ears of reactions already started, a few a tick; then what they heard is said.
        int budget = EarsPerTick;
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            var pending = _pending[i];
            if (pending.Sound.Map != mapId) continue;
            int take = Math.Min(budget, pending.Ears.Count - pending.Next);
            if (take > 0)
            {
                var ears = new Vector3[take];
                for (int e = 0; e < take; e++) ears[e] = pending.Ears[pending.Next + e].Ear;
                var into = new Heard[take];
                hearing.At(pending.Sound.Source, pending.Sound.At, pending.Sound.Level, ears, into);
                Array.Copy(into, 0, pending.Heard, pending.Next, take);
                pending.Next += take;
                budget -= take;
            }
            if (pending.Next < pending.Ears.Count) continue;
            _pending.RemoveAt(i);
            Speak(pending, people, now, say);
            if (budget == 0) break;
        }

        List<Reaction> mine;
        lock (_happened)
        {
            mine = _happened.Where(h => h.Map == mapId).ToList();
            _happened.RemoveAll(h => h.Map == mapId || now - h.When > 5);
        }
        foreach (var h in mine)
        {
            // The ears near it and near a player, frozen where they stand; the level at each decides whether
            // it is heard, and the ears are asked over the next ticks.
            var near = people.Where(p => Apart(p.At, h.At) < ReactionRangeMetres
                                         && players.Any(q => Apart(q.At, p.At) < HeardMetres))
                             .Select(p => (p.Id, Ear: p.At + Vector3.UnitY * EarHeight))
                             .ToList();
            if (near.Count == 0) continue;
            var pending = new PendingReaction
            {
                Sound = h,
                Ears = near.Select(e => (e.Id, e.Ear)).ToList(),
                Heard = new Heard[near.Count],
            };
            _pending.Add(pending);
        }
    }

    /// <summary>What the ears that heard a sound say, once every one of them is answered.</summary>
    private void Speak(PendingReaction pending, List<(int Id, Vector3 At, Vector3 Forward, float Speed, string Voice)> people,
                       double now, Action<int, string, TransientSound> say)
    {
        var h = pending.Sound;
        var audible = new List<((int Id, Vector3 At, Vector3 Forward, float Speed, string Voice) Person, float Level, float Fear)>();
        for (int i = 0; i < pending.Ears.Count; i++)
        {
            var (id, _) = pending.Ears[i];
            var heard = pending.Heard[i];
            float level = MathF.Max(heard.LowDb, MathF.Max(heard.MidDb, heard.HighDb));
            if (level < NoticeDb) continue;
            var person = people.FirstOrDefault(p => p.Id == id);
            if (person.Voice == null) continue;     // gone since the sound
            // Every ear that heard it remembers it; a frightened one answers differently below.
            bool closeHear = h.Sudden && level >= ShotNearDb;
            float severity = h.Sudden ? closeHear ? 0.8f : 0.45f : 0.2f;
            float fear = Minds.Witness(h.Map, id, person.Voice, new Witnessed(
                WitnessKind.LoudSound, h.At, -1, Certainty.Heard, severity, level, h.Sudden, h.When), now);
            if (!MayReact(h.Map, id, h.Sudden, level, now)) continue;
            if (!_people.TryGetValue((h.Map, id), out var me) || now < me.BusyUntil) continue;
            audible.Add((person, level, fear));
        }
        // The nearest that heard it speak, not the loudest: the city does not become a chorus.
        audible.Sort((a, b) => Apart(a.Person.At, h.At).CompareTo(Apart(b.Person.At, h.At)));
        int take = h.Sudden ? 3 : 1;
        int said = 0;
        foreach (var (p, level, fear) in audible)
        {
            if (said >= take) break;
            var me = _people[(h.Map, p.Id)];
            bool close = h.Sudden && level >= ShotNearDb;
            // Speech follows the mind: a frightened person shouts the near lines, a calm one asks.
            bool frightened = fear >= Mind.Frightened;
            string cat = h.Sudden ? close || frightened ? "react_gunshot_near" : "react_gunshot_far" : "react_horn";
            double chance = h.Sudden ? close || frightened ? 0.8 : 0.35 : 0.25;
            if (_rng.NextDouble() >= chance || Speech.LinesOf(me.Voice, cat).Count == 0) continue;
            var lines = Speech.LinesOf(me.Voice, cat);
            float effort = close || frightened ? Speech.RaisedDb : Speech.NormalDb;
            // Speech after a startle comes a beat later, and not all at once.
            Say(p, me, lines[_rng.Next(lines.Count)], effort, (float)Uniform(0.3, 1.2) + said * 0.8f, now, say);
            said++;
        }
        if (!h.Sudden && audible.Count > 0) HeardHorn(h.Map, h.At, now);
    }

    /// <summary>Two people passing on a pavement; one may say hello and the other answer.</summary>
    private void Pass(string mapId, (int Id, Vector3 At, Vector3 Forward, float Speed, string Voice) a,
                      (int Id, Vector3 At, Vector3 Forward, float Speed, string Voice) b, double now,
                      SpeechConditions cond, Action<int, string, TransientSound> say)
    {
        float d = Apart(a.At, b.At);
        if (d > GreetMetres) return;
        var enc = EncounterFor(mapId, Math.Min(a.Id, b.Id), Math.Max(a.Id, b.Id));
        if (now - enc.LastMet <= MeetAgainSeconds) return;
        var pa = _people[(mapId, a.Id)];
        var pb = _people[(mapId, b.Id)];
        if (now < pa.BusyUntil || now < pb.BusyUntil) return;
        if (!InFront(a.At, a.Forward, b.At) || !InFront(b.At, b.Forward, a.At)) return;
        enc.LastMet = now;
        if (OnPhone(pa, now) || OnPhone(pb, now) || _rng.NextDouble() >= StrangerGreetChance) return;

        var (first, second) = StreetLines.Exchange(cond, _rng);
        string l1 = Pick(pa, first.Lines, first.Categories);
        string l2 = Pick(pb, second.Lines, second.Categories);
        if (l1.Length == 0 || l2.Length == 0) return;
        float gap = LengthOf(pa.Voice, l1) + ReplyGapSeconds;
        Say(a, pa, l1, Speech.NormalDb, 0f, now, say);
        Say(b, pb, l2, Speech.NormalDb, gap, now, say);
    }

    private void Say((int Id, Vector3 At, Vector3 Forward, float Speed, string Voice) p, Person me, string line,
                     float effortDb, float delay, double now, Action<int, string, TransientSound> say)
    {
        var take = Speech.Find(me.Voice, line);
        if (take == null) return;
        me.LastLine = line;
        me.BusyUntil = Math.Max(me.BusyUntil, now + delay + take.Seconds);
        Serilog.Log.Information("SPEECH e{Id} {Voice} at {At}: \"{Text}\"", p.Id, me.Voice, p.At, take.Text);
        say(p.Id, "speech: " + take.Text, new TransientSound
        {
            // The recording named by the key is what plays; Hiss only keeps it out of the impulse paths.
            Character = SoundCharacter.Hiss,
            DelaySeconds = delay,
            Position = p.At + new Vector3(0f, BodyPoints.Mouth.Y, 0f) + p.Forward * BodyPoints.Mouth.Z,
            // At their mouth as they are when heard, walking on with them (see the driver's yell).
            OnBody = true,
            BodyOffset = BodyPoints.Mouth,
            LevelDb = Speech.LevelDb(effortDb),
            DecaySeconds = take.Seconds,
            Noisiness = 0.5f,
            SynthKey = Speech.Key(me.Voice, line),
        });
    }

    private static bool OnPhone(Person me, double now) => me.OnCall || now < me.CallUntil;

    private static float LengthOf(string voice, string line) => Speech.Find(voice, line)?.Seconds ?? 1f;

    /// <summary>A line this voice recorded, not the one it said last if there is another. The voice's
    /// any-time lines in <paramref name="categories"/> join the list (StreetLines.AnyTime), so a voice
    /// with none of the named lines still has something to say.</summary>
    private string Pick(Person me, IReadOnlyList<string> offered, params string[] categories)
    {
        var lines = StreetLines.Candidates(me.Voice, offered, categories);
        if (lines.Count == 0) return "";
        int last = -1;
        for (int i = 0; i < lines.Count; i++) if (lines[i] == me.LastLine) { last = i; break; }
        if (last < 0 || lines.Count == 1) return lines[_rng.Next(lines.Count)];
        int k = _rng.Next(lines.Count - 1);
        return lines[k >= last ? k + 1 : k];
    }

    private double Uniform(double lo, double hi) => lo + (hi - lo) * _rng.NextDouble();

    /// <summary>What is true of a map's world right now, from its environment and its weather.</summary>
    public static SpeechConditions Conditions(in WorldEnvironmentComponent env, WeatherType weather)
        => new(env.GameTime, env.Temperature, env.PrecipitationIntensity, weather);
}
