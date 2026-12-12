using System.Numerics;
using OpenFPS.Audio.Data;
using OpenFPS.Sound.Core;

namespace OpenFPS.Audio.Fmod;

public interface IAudioProvider : IDisposable
{
    bool Initialize();
    void Update();

    /// <summary>Mean and worst time of one attribute pass since the last read, the passes and the voices
    /// each walked; reading resets the window. The period is what makes a pass-by glide instead of step
    /// (AudioEngineFacade's loop), so this checks it is met.</summary>
    (double MeanMs, double MaxMs, int Calls, int Voices) TakeUpdateCost() => (0, 0, 0, 0);
    void UpdateListener(Vector3 position, Quaternion rotation, Vector3 velocity, int regionId);
    void UpdateShelter(float shelterFactor);
    /// <summary>What the body of the vehicle the listener sits in takes off everything outside it, dB per
    /// band (negative); zero on foot.</summary>
    void SetListenerEnclosure(float lowDb, float midDb, float highDb) { }
    /// <summary>The height of the ground under the listener, world metres: what the air's bending measures a voice's
    /// and the ear's heights from where the voice's own bounce found none.</summary>
    void SetListenerGround(float groundY) { }
    /// <summary>For the wind at the ears (EarWind); null when nobody is in a world.</summary>
    void SetEarWind(OpenFPS.Sound.EarWindListener? listener) { }
    /// <summary>The surfaces right round the listener's head, one probe per direction in head space, each
    /// rendered as its own early reflection.</summary>
    void UpdateBoundaries(ReadOnlySpan<BoundaryProbe> probes);

    void SetAcousticMap(OpenFPS.Acoustics.AcousticMap map);
    void PlaySpatialSound(SpatialEmitter emitter);
    void UpdateSpatialAttributes(SpatialEmitter emitter);
    void SetAcousticPath(int entityId, AcousticPathData path);

    /// <summary>
    /// The listener's surveyed reverb decay, ms (0: keep the Sabine estimate), with
    /// <paramref name="enclosure"/>, 0 (open field) to 1 (sealed box). They arrive together: the decay
    /// says how long a tail would last and the enclosure whether there is one, and a long decay where
    /// nothing comes back put a cathedral over an open racetrack (OpenFPS.Acoustics.Enclosure). The
    /// FMOD provider does not read <paramref name="hfDecayRatio"/> or <paramref name="lfDecayRatio"/>.
    /// </summary>
    void SetSimulatedReverbDecay(float decayMs, float enclosure, float hfDecayRatio, float lfDecayRatio);

    /// <summary>°C, for the speed of sound in the Doppler (c = 331.3 + 0.606·T).</summary>
    void SetAirTemperature(float celsius);
    /// <summary>0..1+; 1 is the callback using its whole deadline.</summary>
    float MixerLoad { get; }

    /// <summary>The mix's highest true peak, dBFS, since the mixer's last report reset it. NaN where the provider has
    /// no meter.</summary>
    float MixPeakDb => float.NaN;

    /// <summary>
    /// Binaural (HRTF) voices still free: what a voice budget really spends. A voice without one still
    /// plays, flat, with no position, which on a map navigated by ear is worse than silence.
    /// </summary>
    int SpatialVoicesFree { get; }

    /// <summary>Brings a live engine voice back after a fade-out was started. Idempotent.</summary>
    void ReviveEngine(int entityId);

    /// <summary>Asks a live engine voice to fade out; true once it is silent and safe to stop.
    /// True also when there is no such voice, so "gone" and "never existed" look the same.</summary>
    bool FadeOutEngine(int entityId);

    /// <summary>
    /// Takes any voice to silence over about eighty milliseconds by the channel's gain (FadeOutEngine
    /// slews the synthesis instead); true once silent, or when there is no such voice. The budget's way
    /// of letting go of a continuous source.
    /// </summary>
    bool FadeOutVoice(int entityId);

    /// <summary>Brings one back after a fade was started. Idempotent.</summary>
    void CancelVoiceFade(int entityId);

    /// <summary>Whether a vehicle voice has its doors open (a bus at a stop): the voice decides from its
    /// own speed history.</summary>
    bool EngineDoorsOpen(int entityId) => false;
    /// <summary>A train ("preset/train") sounds its horn or whistle in this rhythm and rings its bell
    /// for this long, begun <paramref name="secondsAgo"/> before now (TrainSignal). Played by the train's
    /// own synth, on its own outlets.</summary>
    void SignalTrain(string train, float[] warning, float bellSeconds, double secondsAgo) { }
    /// <summary>What one of a train's voices carries (TrainVoicing, TrainSlotPlan): "preset/train", the
    /// voice, its sources and their weights. Kept until replaced; the voice reads it as it renders.</summary>
    void PlanTrainSlot(string preset, string train, int slot, OpenFPS.Audio.Fmod.TrainSlotPlan plan) { }
    /// <summary>The pieces a line of running water is cut into at the listener (ExtendedSources.Cut), by its own
    /// voice's id: its synth writes each event into the place that plays the piece it happens in. Kept until
    /// replaced or the voice stops.</summary>
    void PlanPieces(int voiceId, OpenFPS.Sound.Core.Nature.ExtendedSources.LineCut cut) { }

    /// <summary>A water feature's tap that, while <paramref name="whole"/>, plays every tap's water (the feature far
    /// enough off to be one voice, docs/RUNNING_WATER.md 15.8); its other taps' voices are let go.</summary>
    void WholeFeature(int voiceId, bool whole) { }
    /// <summary>A train ("preset/train") the client has seen: its model is made now, off the threads that
    /// place sounds (VoiceBuilds), so it is there when the train is first heard or first blows.</summary>
    void PrepareTrain(string preset, string train) { }
    /// <summary>A model waiting for a signal (a crossing's bell, a siren switched off) within earshot: the
    /// voice it would start with, made now off the threads that place sounds, so it starts when the signal
    /// comes. Cheap to ask every frame.</summary>
    void PrepareVoice(string physicalKey, int seed) { }
    /// <summary>
    /// A car engine's told road speed, its own driveline's speed, its crank speed and gear. "The cars
    /// sound like they are slowing down" has four causes that sound alike (they are, the world reports
    /// too low, the driver is not holding speed, the driver shifts up); these four numbers tell them apart.
    /// </summary>
    bool TryGetEngineTelemetry(int entityId, out float toldSpeed, out float ownSpeed, out float rpm, out int gear)
    {
        toldSpeed = ownSpeed = rpm = 0f; gear = 0; return false;
    }

    /// <summary>For the log: what a vehicle voice puts out and what the mix does with it, stage by stage
    /// (the voice's own output, its envelope and idle lift, the channel's volume and FMOD's audibility).
    /// Empty when there is no such voice.</summary>
    string EngineVoiceDetail(int entityId) => "";
    /// <summary>Stops an id's voices: the id is free at once (IsPlaying says no), and a voice sounding fades to silence
    /// before its channel stops, never cut off mid-signal (FmodAudioProvider.StopSound).</summary>
    void StopSound(int entityId);
    bool IsPlaying(int entityId);
    /// <summary>Whether anything is under an id: a voice playing, or a start waiting on its recording's decode. The
    /// id is not free while a start waits for it, or the start plays later under a voice given the id since.</summary>
    bool Holds(int entityId) => IsPlaying(entityId);
    Vector3 GetSoundPosition(int entityId);
    IEnumerable<int> GetActiveSpatialSoundIds();
    void Preload(string soundId);

    /// <summary>Decodes a bank sound to interleaved float PCM without keeping it.</summary>
    bool TryDecode(string soundId, out float[] pcm, out int channels, out int sampleRate)
    {
        pcm = Array.Empty<float>(); channels = 0; sampleRate = 0; return false;
    }

    /// <summary>
    /// Makes a synthesised buffer an ordinary sound id, placed, occluded and reverberated by the same
    /// path as a recording.
    /// </summary>
    bool RegisterSynthesisedSound(string soundId, byte[] pcm16Mono, int sampleRate);

    /// <summary>
    /// Lets go of a buffer from <see cref="RegisterSynthesisedSound"/> once nothing plays it (releasing
    /// stops every channel still playing it): for one-off renders such as a strike's thunder.
    /// </summary>
    bool ReleaseSynthesisedSound(string soundId) => false;

    /// <summary>
    /// <see cref="RegisterSynthesisedSound"/> in 32-bit float, for a render with a wide range (thunder's
    /// crack, then a minute of rumble 40-60 dB under it), whose quiet end sixteen bits turn to crackle
    /// and stretches of exact silence. Sixteen bits where a provider has no float path.
    /// </summary>
    bool RegisterSynthesisedSoundFloat(string soundId, float[] pcm, int sampleRate)
    {
        var bytes = new byte[pcm.Length * 2];
        for (int i = 0; i < pcm.Length; i++)
        {
            short v = (short)Math.Clamp(pcm[i] * 32767f, short.MinValue, short.MaxValue);
            bytes[i * 2] = (byte)(v & 0xFF);
            bytes[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
        }
        return RegisterSynthesisedSound(soundId, bytes, sampleRate);
    }

    /// <summary>An interface sound in both ears: no position, no room. The buffer is made once per id
    /// and kept; <paramref name="volume"/> is 0..1.</summary>
    void PlayUiSound(string id, Func<float[]> render, int sampleRate, float volume);
    /// <summary>
    /// Keeps an interface loop playing in a named slot (the scope's guidance tone). The same
    /// <paramref name="id"/> again only changes <paramref name="volume"/> and <paramref name="pitch"/>; a
    /// different one cross-fades, so changing never clicks.
    /// </summary>
    void SetUiLoop(string slot, string id, Func<float[]> render, int sampleRate, float volume, float pitch) { }
    /// <summary>Fades the loop in a slot out and stops it.</summary>
    void StopUiLoop(string slot) { }
    /// <summary>Everything but the interface sounds, 0..1; 1 is as authored.</summary>
    void SetWorldFade(float gain) { }
    /// <summary>The master level, dB, a host sets while running (0 is as the run began). See FmodAudioProvider.SetMasterVolumeDb.</summary>
    void SetMasterVolumeDb(float db) { }
    /// <summary>The level of everything heard in the world, dB, interface and host sounds apart. See FmodAudioProvider.SetWorldVolumeDb.</summary>
    void SetWorldVolumeDb(float db) { }
    /// <summary>A low-pass over the world's mix, cutoff Hz; 0 or less is off. See FmodAudioProvider.SetWorldMuffle.</summary>
    void SetWorldMuffle(float cutoffHz) { }

    /// <summary>True when a microphone is connected.</summary>
    bool HasRecordingDevice => false;
    /// <summary>From the named input device (empty: the default). False when there is none or it would
    /// not open.</summary>
    bool StartRecording(string deviceName, out int sampleRate) { sampleRate = 0; return false; }
    /// <summary>Appends what was recorded since the last call, mixed to mono; returns how many.</summary>
    int ReadRecording(List<float> mono) => 0;
    void StopRecording() { }
    /// <summary>The voices reaching the listener loudest, loudest first. Diagnostic.</summary>
    IReadOnlyList<VoiceLevel> LoudestVoices(int count);
    /// <summary>In driver order.</summary>
    IReadOnlyList<string> OutputDevices();
    IReadOnlyList<string> InputDevices();
    /// <summary>"" for the system default. False, and nothing changes, if there is no such device.</summary>
    bool SetOutputDevice(string name);

    // An isolated mono source for checking HRTF and 3D panning by ear (AudioDiagnostics).
    void StartDiagnosticSound();
    void SetDiagnosticPosition(Vector3 position);
    void StopDiagnosticSound();
}

/// <summary>One voice as it reaches the listener: dBFS in its loudest band, how much is blocked, each band's
/// level (distance, occlusion, air, shelter and cone applied), and whether it is a reflection or arrives
/// from somewhere other than its source (round an edge).</summary>
public readonly record struct VoiceLevel(int EntityId, string SoundId, float Distance, float Db, float Occlusion,
                                         float Low, float Mid, float High, bool Reflection, bool Redirected);
