// Sounds sent to players: events, definitions, slides and lightning.
using System.Numerics;
using LiteNetLib;
using Serilog;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Server.Core;
using OpenFPS.Server.Systems;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Environment;

namespace OpenFPS.Server;

public partial class GameServer
{
    /// <summary>Sends an entity's definition again at the next broadcast, on whichever map has that id.</summary>
    public void SyncAudioComponent(int entityId)
    {
        _definitionVersion++;
        _dirtyAudioEntities.Enqueue((null, entityId));
    }

    /// <summary>Sends an entity's definition again at the next broadcast, to the players on its map only.</summary>
    public void SyncAudioComponent(string mapId, int entityId)
    {
        _definitionVersion++;
        _dirtyAudioEntities.Enqueue((mapId, entityId));
    }

    /// <summary>The map's hearing graph, made lazily for a test rig and by Start for the server.</summary>
    internal OpenFPS.Acoustics.Hearing? HearingFor(string mapId)
    {
        if (_hearing == null && _maps != null) _hearing = new Core.ServerHearing(_maps);
        return _hearing?.For(mapId);
    }

    /// <summary>
    /// Tells everyone who can hear it that something just happened: the one channel for every short sound.
    /// Sent reliably, because nothing resends a one-off event (a dropped door is a door that opened in
    /// silence). Reach comes from each sound's own level and the library's spreading law, cut by the walls
    /// in <see cref="ServerHearing"/>; a source the listener does not know yet is defined before its event
    /// so the entity is complete before it is heard.
    /// </summary>
    public void EmitWorldAudio(string mapId, int sourceEntityId, string label,
                               IReadOnlyList<TransientSound> sounds)
    {
        if (sounds.Count == 0) return;
        if (!_maps.TryGetMap(mapId, out var world, out _, out _, out var lookup)) return;
        // People in the street hear it too, and some of them say so.
        _speech.Heard(mapId, sourceEntityId, label, sounds, _sleep.Now(mapId, Clock.Now));

        // Where it happened, for the text player's words and the log: the loudest of its own sounds.
        Vector3 at = sounds[0].Position;
        float loudest = float.MinValue;
        foreach (var sound in sounds)
            if (sound.LevelDb > loudest) { loudest = sound.LevelDb; at = sound.Position; }

        var hearing = HearingFor(mapId);
        var message = new WorldAudioEvent
        {
            SourceEntityId = sourceEntityId,
            Label = label,
            Sounds = new List<TransientSound>(sounds),
            Seed = _audioEventSeed++,
        };

        foreach (var session in _sessions.GetSessionsInMap(mapId))
        {
            if (session.Entity == Entity.Null || !world.IsAlive(session.Entity)) continue;
            ref var body = ref world.Get<Transform>(session.Entity);
            Vector3 ear = body.Position + new Vector3(0f, PedestrianSpeech.EarHeight, 0f);
            bool audible = false;
            foreach (var sound in sounds)
            {
                float level = Perception.LevelOf(sound);
                if (Perception.Audible(hearing, sourceEntityId, sound.Position, level, ear,
                                       Vector3.Distance(ear, sound.Position)))
                { audible = true; break; }
            }
            if (!audible) continue;
            float apart = Vector3.Distance(body.Position, at);
            // A text player is told the words, so only the words they could make out.
            if (session.IsTextClient && label.StartsWith("speech: ", StringComparison.Ordinal)
                && apart > Speech.MadeOutMetres) continue;
            DefineSourceBeforeHeard(session, world, lookup, sourceEntityId);
            SendToSession(session, message);
        }
    }

    /// <summary>Sends the definition of a sound's source to a listener who does not know it yet, so the
    /// entity arrives whole before the event that places a sound on it.</summary>
    private void DefineSourceBeforeHeard(UserSession session, World world, Dictionary<int, Entity> lookup, int sourceEntityId)
    {
        if (sourceEntityId < 0 || !lookup.TryGetValue(sourceEntityId, out var source) || !world.IsAlive(source)) return;
        if (!session.KnownEntities.Add(sourceEntityId)) return;
        SendToSession(session, new EntityDefinitionBatch
        {
            Definitions = new List<EntityDefinition> { CreateDefinition(world, source) },
        });
    }

    /// <summary>
    /// A map's slides this tick (docs/PHYSICS_BOUNDARY.md 18.25), to each session in earshot of any: every slide it
    /// can hear, unreliably, as the next tick says them again. A session told of slides last tick and of none now is
    /// told once that they stopped. A text player is not told.
    /// </summary>
    private void TellSlides(string mapId, IReadOnlyList<BodyWorldSystem.Sliding> slides)
    {
        if (slides.Count == 0 && _toldSlides.Count == 0) return;
        if (!_maps.TryGetMap(mapId, out var world, out _, out _, out _)) return;
        float earshot = _maps.GetEarshotRange(mapId);
        foreach (var session in _sessions.GetSessionsInMap(mapId))
        {
            if (session.IsTextClient || session.Entity == Entity.Null || !world.IsAlive(session.Entity)) continue;
            var at = world.Get<Transform>(session.Entity).Position;
            ContactSlides? message = null;
            foreach (var slide in slides)
                if (Vector3.Distance(at, slide.At) <= earshot) (message ??= new ContactSlides()).Slides.Add(slide.Slide);
            if (message != null) _toldSlides.Add(session.ConnectionId);
            else if (_toldSlides.Remove(session.ConnectionId)) message = new ContactSlides();
            if (message != null) SendToSession(session, message, DeliveryMethod.Unreliable);
        }
    }

    /// <summary>One tick of lightning: the server's storm, and the storm of each map that holds its own weather.</summary>
    internal void Lightning(float dt)
    {
        _heldSkies.Clear();
        foreach (var entry in _maps.GetAllMaps())
            if (OpenFPS.Server.Editor.MapSettings.WeatherOf(entry.Value.data.HeldWeather) is WeatherType held)
                _heldSkies.Add(new HeldSky(entry.Key, held, _environment.GetStateForMap(MapAtmosphere.Of(entry.Value.data))));
        _lightning.Update(dt, _environment.CurrentScenario, _environment.GetCurrentState(), _heldSkies, EmitStrike);
    }

    /// <summary>
    /// A lightning flash, told to everyone on the maps under that sky: every map that follows the server's
    /// (<paramref name="mapId"/> null), or the one map that holds the weather it came from. Not through
    /// <see cref="EmitWorldAudio"/>: thunder carries twenty kilometres, far past any broadcast radius. The
    /// storm is drawn round each map's centre; each client renders the thunder where its listener stands,
    /// and a text player is not sent it.
    /// </summary>
    internal void EmitStrike(LightningStrike strike, string? mapId)
    {
        foreach (var entry in _maps.GetAllMaps())
        {
            var data = entry.Value.data;
            bool holds = OpenFPS.Server.Editor.MapSettings.WeatherOf(data.HeldWeather) != null;
            if (mapId == null ? holds : !entry.Key.Equals(mapId, StringComparison.OrdinalIgnoreCase)) continue;
            var world = entry.Value.world;
            var centre = (data.MinBound + data.MaxBound) * 0.5f;
            var placed = strike.Offset(new Vector3(centre.X, 0f, centre.Z));
            // A ground flash strikes whatever its leader reaches first, and may set it going.
            if (placed.Kind == FlashKind.CloudToGround)
            {
                try { Fires.Strike(_maps, entry.Key, world, placed.Centre); }
                catch (Exception ex) { Log.Warning(ex, "Fire: a lightning strike on {Map} failed", entry.Key); }
            }
            WorldAudioEvent? message = null;
            foreach (var session in _sessions.GetSessionsInMap(entry.Key))
            {
                if (session.IsTextClient || session.Entity == Entity.Null || !world.IsAlive(session.Entity)) continue;
                var at = world.Get<Transform>(session.Entity).Position;
                var flat = new Vector2(at.X - placed.Centre.X, at.Z - placed.Centre.Z);
                if (flat.Length() > LightningPhysics.SendRangeMetres) continue;
                message ??= new WorldAudioEvent
                {
                    SourceEntityId = -1,
                    Label = placed.Kind == FlashKind.CloudToGround ? "lightning" : "lightning in the cloud",
                    Sounds = new List<TransientSound> { LightningSystem.SoundFor(placed) },
                    Seed = _audioEventSeed++,
                };
                SendToSession(session, message);
            }
        }
    }
}
