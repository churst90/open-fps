# The sound sources

A sound source in three parts: where it is (the mount), the speaker it comes out of, and what feeds it (the
program). This document surveys what exists, settles the design, and stages the work.

## Contents

1. Summary
2. Method
3. What exists
   - 3.1 The loudspeaker today
   - 3.2 Programs and the world clock
   - 3.3 Voice chat and the own voice
   - 3.4 Recordings, bytes and memory
   - 3.5 Map content and how a file reaches a client
   - 3.6 The world editor
   - 3.7 The audio engine and its threads
   - 3.8 Guards and tests
4. The design
   - 4.1 A source in three parts
   - 4.2 The mount
   - 4.3 The speaker
   - 4.4 The program
   - 4.5 One feed per program and speaker, shared by every speaker
   - 4.6 Rendered ahead, run in blocks, or live
   - 4.7 Memory
   - 4.8 In step: recordings and playlists
   - 4.9 Streams: the choice
   - 4.10 The megaphone and voice chat
   - 4.11 Map sound content
   - 4.12 Ceiling speakers from the room
   - 4.13 The editor's Sound section
   - 4.14 The library boundary
   - 4.15 Where the code argues against this shape
5. Stages
   - 5.1 Rules for every stage
   - 5.2 The stages
   - 5.3 What can run beside what
   - 5.4 How it fits with the other plans
6. Risks
7. Decisions for Cody
8. What was not measured

---

## 1. Summary

- **A source is a mount, a speaker and a program.** The mount is a transform relationship the world already has:
  fixed, a child of an item or vehicle, or an item held by a body. The speaker is a `LoudspeakerSpec` built from a
  real product's datasheet. The program is a recording, a playlist, a stream, a player's live voice, or later a
  synth.
- **One feed per (program, speaker model, channel).** The program is decoded a block at a time, run through the
  speaker's chain in blocks on a worker ahead of the mixer, and written to a short ring. Every speaker of that
  model reads the same ring from its own voice at its own flight delay. The directivity stays live, per listener,
  as it is today.
- **Short recordings keep the existing whole render.** The paging horn's line and the megaphone's loop stay the
  approved sounds they are; a long recording, a playlist, a stream and a live voice take the block path. The block
  path is tested against the whole render, sample for sample, where both can make the same sound.
- **Memory is managed by what is heard.** A feed lives while a speaker playing it is in earshot and for a short
  grace after; short announcements sit in a byte-budgeted cache; nothing whole is kept for a long program. A shop
  of twelve ceiling speakers shares one feed; five shops with five programs keep five rings, not five songs.
- **Recordings and playlists are in step on the world clock.** A program has a start time, a late joiner seeks to
  where the world is in it, each speaker is heard after its own flight, and a playlist advances by the same clock.
  A stream has no world clock: the recommended design has the server fetch it once, stamp each block with the
  world clock, and relay it, so every listener hears the same moment a fixed delay behind live.
- **The megaphone is voice chat through a speaker.** The talker's Opus stream, unchanged on the wire, is run
  through the megaphone's chain on each listener's machine and placed at the carrier's mouth. The carrier hears
  their own voice through the same chain, locally, and still not dry.
- **The map owns its sound content.** Files are uploaded with the map, stored by content hash, listed in the map's
  catalog, fetched on demand, checked against the hash, and cached on disk. The same pattern as mesh assets.
- **Ceiling speakers are placed as a room's set.** The room's air gives the ceiling; installers' rule of thumb
  gives the spacing (twice the ceiling height, first row one ceiling height from the walls); one editor action
  places the set, and each speaker can still be moved by hand.
- **The editor gets a Sound section.** One list of everything that makes sound; place by mount; choose the speaker
  preset and the program; a stereo is one item with two speakers placed by hand; every control speaks, with the
  same typed-value dialog and position speech the rest of the editor uses.
- **The library takes the parts Resonance needs.** The program, the block speaker chain, the shared feed, the
  memory policy and the speaker presets go in `OpenFPS.Sound` and `OpenFPS.Audio`; map storage and transfer, the
  editor and the server actions stay in the game. One tag, `library/v0.4.0` at stage 13, holds the whole plan's
  library part (Cody, 2026-11-19, decision 13); Resonance's shop music (C3) waits for it.

What does not change: the approved PA horn, megaphone and shouted megaphone sounds; the loudness law; the flight,
occlusion, reverb and reflection paths; the world's use of physics and materials rather than map names.

## 2. Method

This is a survey and a design, not a build. It was written at `73144033` on branch `sound-sources`, from the code
as it stands, `todo.md` (C3 and Cody's decisions of 2026-11-18), `docs/SOUND_LIBRARY_BOUNDARY.md`,
`docs/ENGINE_PACKAGES.md`, `docs/WORLD_EDITOR.md`, `docs/WORLD_STREAMING.md`, `docs/SERVER_SECURITY.md`,
`docs/CLIENT_NOTES.md`, `changes.md` and the tests named below. No test was run and nothing was built; the handoff
says none is needed.

Facts marked **measured** are from the documents or from the code's own comments and logs. Facts marked
**computed** are arithmetic on measured values: a byte count from a rate and a length, a block cost from a render
time. Real-world figures cite the product's datasheet or the installer's guide; the two ceiling-spacing guides are
rules of thumb, not measurements of a room.

The plan keeps the standing rules: sound falls out of physics, materials and geometry; no special case by map or
name; nothing heavier than a frame runs where sounds are placed (`PlacementThread`); the plan is plain prose.

## 3. What exists

### 3.1 The loudspeaker today

There is no `Components.Loudspeaker` type. The loudspeaker is a `string` field on `SoundEmitterComponent`, appended
after `WindowsOpen` (`OpenFPS.Common/Components.cs:340`), naming a "loudspeaker" model: `pa_horn`, `megaphone`,
`megaphone_shouted`. A prefab carries the same field (`PrefabTemplate.cs:222`; `prefab-schema.json:327`). The
prefab validator refuses a loudspeaker on a synth or granular emitter and warns that its cone and `MinDistance`
are ignored (`PrefabValidator.cs:242-255`).

`LoudspeakerSpec` is a record in `OpenFPS.Sound/Loudspeakers.cs:29`. It is a physical model, not an EQ:

| Part | Fields | How the numbers were set |
|---|---|---|
| Amplifier | `RatedWatts`, `MaxWatts`, `LoadOhms`, `SupplyOhms`, `ClipKnee` | Datasheet power and impedance; supply resistance for a battery |
| Program | `PeakOverClipDb`, `LowCutHz`, compressor threshold, ratio, attack, release | The volume control and a paging amplifier's compressor, design values |
| Driver | sensitivity and its band, driver low/high, coil top, diaphragm top, excursion headroom, suspension hardening, force-factor loss, coil rise and time | Datasheet sensitivity and response; the rest design values with sources in the comments |
| Horn | mouth diameter, path length, mouth reflection, fold resonance, level and Q | Datasheet mouth size and product form; path and fold design values |
| Radiation | `Mount` (`Horn` or `Baffled`), `HousingDb`, `HousingTopHz` | Form factor's housing |
| Derived | `FlareCutoffHz = c / (πD)`, `DriverResonanceHz`, `DriverQ`, `RatedSplDb` | The horn's mouth cutoff and the driver's mass-spring resonance |

Only three presets exist (`Loudspeakers.cs:198-264`):

- `pa_horn`: Atlas Sound AP-15T, 15 W, 106 dB at 1 W/1 m and 116 dB at 15 W over 500-6000 Hz, 70 degrees at
  -6 dB in the 2 kHz octave, 200 mm mouth, 546 Hz cutoff.
- `megaphone`: TOA ER-1206, 6 W rated, 10 W maximum on six AA cells, 450-6000 Hz at -20 dB, 150 mm mouth, 728 Hz
  cutoff; 110 dB at 1 W/1 m taken from the Monacor TM-17M because TOA publish no sensitivity.
- `megaphone_shouted`: the same megaphone with the peaks 16 dB into the clip.

The chain is `OpenFPS.Sound/Core/Signals/LoudspeakerChain.cs`. `Render` takes a whole mono program at any rate and
returns the on-axis pressure at one metre at the mixer rate (`:65-91`). It resamples to four times the output rate
(`Oversample = 4`, `:55`), runs a protection low cut, a voice compressor, the volume control, an amplifier rail
with supply sag and a clip knee, a coil that heats, a driver as a mass on a spring with hardening and force-factor
loss, a horn high-pass at the mouth's cutoff, and a folded-path reflection (`:195-352`). Calibration is by the
datasheet, not a fitted gain: one watt gives the datasheet's sensitivity over its band, and rated power at the
horn cutoff puts the diaphragm at its excursion headroom (`:208-225`). The output is mono, on-axis, at one metre;
directivity is deliberately live (`Radiator`, `RadiatorBands`, `RadiatorProcessor`), since the listener moves and
the program does not (`LoudspeakerChain.cs:41-42`; `RadiatorProcessor.cs:8-22`).

`LoudspeakerVoices` (`OpenFPS.Audio/Core/LoudspeakerVoices.cs`) is the render registry:

- It decodes the whole program with `TryDecodeMono` (`AudioEngineFacade.cs:670-685`), renders the whole thing on a
  worker (`FlushToZero.Ahead`, `LoudspeakerVoices.cs:48`), registers the PCM as a synthesised sound and keeps it.
- The key is `loudspeaker:<speaker>@<8-hex spec hash>[~loop]/<resolved recording>` (`LoudspeakerVoices.cs:53-63`).
  The spec hash is FNV-1a over the serialised spec, so changing any number or the spoken `Name` makes a new render.
- Renders are mono `float32` at the mixer rate and are kept for the session: `_ready` has no eviction, and nothing
  calls `ReleaseSynthesisedSound` for a loudspeaker (`LoudspeakerVoices.cs:21`, `:90-101`). Sean's five songs, 14
  minutes, are about 160 MB: 840 s × 192,000 B/s = 161.28 MB (153.8 MiB), measured in `todo.md:481-483`.
- The shipped PA line's render is 476,212 B (465 KiB); the shipped megaphone loop's is 1,089,459 B (1.04 MiB),
  computed from the shipped files' lengths at 48 kHz mono float.
- A render costs about 0.3 s for the 2.48 s PA line and 0.9 s for the 5.67 s megaphone loop (measured,
  `changes.md:1597-1598`): about 12 % of one core while it renders, computed. The live beam DSP is 42 µs per
  1,024-sample block per unit, two units a loudspeaker voice, 0.2 % of a core per unit (`changes.md:1627-1629`).

Only two playback modes schedule a loudspeaker: `Single` with `RepeatIntervalSeconds > 0`, or `LoopOne`
(`AudioWorld.cs:3430`). A non-repeating `Single` is not processed by the client at all, because
`SoundEmitterComponent.RunsOnItsOwn()` excludes it (`Components.cs:302-311`; `ClientWorldState.cs:356-359`). A
hosted `AudioWorld.Play` cannot name a speaker: `PlacedSound.Fill` builds a `SourceSpec` without `Loudspeaker`
(`AudioWorld.Hosted.cs:89-101`). The TODO records this: one-off world sounds cannot name a loudspeaker yet
(`todo.md:546-547`).

### 3.2 Programs and the world clock

`SharedPrograms` (`OpenFPS.Audio/Core/LoudspeakerVoices.cs:104-176`) is the only "program" abstraction:

- A program is its recording plus how often it repeats. There is no program type, no playlist, no start time, no
  stream, no channel.
- The clock is `IWorldClock.WorldTime`, UTC seconds since 2026-01-01 (`AudioClock.cs:7-13`; `Wind.cs:186`). The
  comments say every client and the server agree on it; in practice each machine reads its own `DateTime.UtcNow`,
  so clock skew between players is not measured or corrected.
- `Phase(key, period)` starts a loop at a hash-derived point of its length, never at its top (`:128-136`), so two
  programs on one map do not start together. A song played as a loop therefore starts in its middle: the TODO says
  exactly this (`todo.md:481`).
- `Firing` hands a line over 0.1 s before it leaves, and handles a far ear still hearing the previous line
  (`:138-153`). `Join` computes where a voice should start in a program given the world clock, the flight and the
  length; a loop wraps, a line not yet arrived waits, a line already over is not begun, a line with less than
  0.25 s left is not joined (`:155-167`). A join mid-line fades in over 6 to 80 ms (`:169-173`).
- Scheduling is in `AudioWorld.ProcessAudioEmitter` (`AudioWorld.cs:3424-3448`). It uses the authored `SoundId`
  for the program key but the resolved recording for the render (`:3285`, `:3432`). A category id that picks a
  random file would give each speaker its own pick, as `CLIENT_NOTES.md:817-819` warns.

Measured on the speedway: before this clock, four horns on one pole said the line 2,709 ms apart; now 1 ms, each
heard 88.0 to 94.7 ms on by its flight. A 2.48 s loop at two speakers 40 m apart had starts 655 ms apart (median)
and 1,049 ms at nine in ten; now 5.9 and 14.0 ms, every return joined mid-loop (`changes.md:331-335`;
`CLIENT_NOTES.md:812-815`). The first line after load can now take up to one repeat interval longer, because its
turn is on the world clock (`changes.md:335`).

### 3.3 Voice chat and the own voice

Voice chat is a separate path from emitters, and it is already close to what a megaphone needs.

- Capture: Windows uses NAudio at 48 kHz mono 16-bit with 20 ms buffers; Linux uses FMOD recording on a
  "Microphone" thread and resamples to 48 kHz (`VoiceCapture.cs:13-18`, `:84-90`;
  `FmodMicrophoneCapture.cs:34-45`).
- Codec: Opus 48 kHz mono, one 960-sample (20 ms) frame per packet, 64 kbit/s, 8 kB/s per talker,
  `OPUS_APPLICATION_AUDIO`, highest complexity, VBR, in-band FEC, 5 % packet-loss estimate, DTX off, maximum
  packet 1,275 bytes (`OpenFPS.Client.Core/Platform/VoiceCodec.cs:6-39`). The previous mode was 24 kbit/s VOIP;
  the change and its reason are in `changes.md:3684-3685`.
- Wire: `VoiceData { SenderId, OpusData, Sequence }` (`Messages.cs:853-866`). The client sends each packet
  unreliable and flushes it at once (`ClientGameSession.cs:1776-1787`). The server overwrites `SenderId` with the
  session's entity and relays the frame unchanged to every other session on the same map, not by distance
  (`Program.cs:816-838`). Voice over 4,000 bytes is dropped; the rate limiter is 100 burst then 60/s
  (`Program.cs:820`, `:860-861`; `MessageLimits.cs:18-19`).
- Jitter: one `TalkerStream` per sender, a `SortedDictionary` of frames by number, a decoder per talker, an
  `OwnVoiceRing` with a 70 ms to 500 ms margin, at most five frames concealed, and at most 0.2 % read-rate pull
  (`OpenFPS.Audio/Fmod/TalkerVoice.cs:43-57`, `:120-215`). Packets arrive on the network thread, `Pump` on the
  game thread, the ring is read on the mixer thread (`:36-39`).
- Placement: `AudioWorld.UpdateTalkers` makes one synth `SpatialEmitter` per talker at the mouth
  (`Speech.MouthHeight = 1.55 m`, seated 0.9 m), normalises the voice to `Speech.NormalDb = 62.35 dB` at a metre,
  and applies the same occlusion, air, aperture, cabin and room-answer path as any source (`AudioWorld.cs:3518-3648`;
  `Speech.cs:128`; `ReferenceVoice.cs:10-12`). Talkers bypass the voice budget: "sirens, horns, held horns and
  talkers take a voice each with no budget at all" (`docs/SPECIAL_CASES_AUDIT.md:107`).
- Own voice: the microphone writes to `OwnVoiceRing` before encoding and never through the server
  (`ClientGameSession.cs:208-210`). It is never played dry: `ownvoice:room` goes into a group at zero, so only its
  room sends and up to eight surface answers are heard (`FmodAudioProvider.cs:1149-1158`, `:3320-3345`;
  `AudioWorld.cs:3990-4179`). The microphone path is about 60 ms (`AudioWorld.cs:4008-4015`).
- Measured: on loopback the server's immediate relay took the median sender-to-listener delay from 19.5 ms to 2-3 ms;
  150 of 150 packets arrived in order with each harmonic within 1 dB (`changes.md:3695-3699`). The jitter buffer was
  measured at 70-200 ms on a 30-100 ms jittery connection with no loss or ran-dry (`VoiceChatTests.cs:111-134`).

There is no connection from a talker's stream to a loudspeaker or megaphone chain. A megaphone would need a block
chain fed by that stream; neither exists today.

### 3.4 Recordings, bytes and memory

- The bank is `.wav`, `.ogg` and `.mp3` under `AudioDataPaths.Sounds` (`AudioBank.cs:9-31`;
  `AudioDataPaths.cs:16-23`). An id is a relative path without extension. The shipped bank is 366 MB and 27,480
  files, of which `VOICES/` is 198 MB and `FOOTSTEPS/` 148 MB (`measured`).
- `FmodResourceManager.TryGetSound` opens a file with `CREATESAMPLE | _3D | NONBLOCKING` and decodes the whole
  file; `NONBLOCKING` is an asynchronous load, not streaming (`FmodAudioProvider.cs:211-258`). `GranularBank`
  uses the same whole-file `CREATESAMPLE` decode (`GranularBank.cs:44-103`).
- `PreloadAll` preloads everything except `VOICES/` (about 350 MB decoded) and the per-shoe/per-gait footstep
  folders (about 800 MB decoded), which decode on first use (`AudioEngineFacade.cs:700-722`).
- `TryDecodeMono` downmixes any multi-channel source to mono by averaging channels and does not cache
  (`AudioEngineFacade.cs:670-685`). There is no stereo path.
- Host bytes: `AudioEngineFacade.AddSound(id, byte[])` accepts a whole file's bytes in any format FMOD reads and
  copies them into pinned memory; host bytes win over a file of the same id (`AudioEngineFacade.cs:135-147`;
  `SoundSource.cs:54-99`). `SoundSource` keeps every generation until the mixer is disposed. There is no
  `AudioWorld.Play(byte[])`; the host adds the bytes under an id and plays the id (`LIBRARY_CHANGES.md:125-144`).
- No cache has a byte budget or eviction: `FmodResourceManager._cache` is session-long, `GranularBank._pcmCache`
  is session-long, `OneOffSounds._registered` keeps every non-thunder render, and `SoundSource._kept` keeps every
  host generation (`FmodAudioProvider.cs:56-75`; `GranularBank.cs:16-18`; `OneOffSounds.cs:1820-1827`;
  `SoundSource.cs:13-75`). The door render cache is the one disk cache with a versioned format
  (`DoorRenderCache.cs:26-142`); it has no byte cap either.
- `SoundSource.PathIn` refuses ids that leave the sounds folder or name a network share (`\\` or `//`)
  (`SoundSource.cs:101-125`). `SafeText.IsSoundId` rejects rooted paths, `..`, `//`, `ASSETS` and drive letters
  (`OpenFPS.Words/SafeText.cs:27-45`). This is the security rule a map's sound content must extend, not bypass.

### 3.5 Map content and how a file reaches a client

- A map is JSON: `maps/*.json`, `maps/places/*.json`, `maps/players/*.json`, loaded by `MapRepository`
  (`MapRepository.cs:504-580`, `:667-687`). Prefabs are JSON under `OpenFPS.Server/prefabs/`, validated against
  `prefab-schema.json` (`PrefabSpecTests.cs:13-16`, `:57-90`). The map has no schema-version field; overlays have
  `Format = 1`, world tiles have `FormatVersion = 3`, the world store `GeneratorVersion = 10`
  (`MapOverlay.cs:84-86`; `WorldPlaces.cs:35`; `WorldStore.cs:29-40`).
- On join the server sends `MapManifest` (name, SHA-256 checksum, bounds, spawn, atmosphere, beacon policy, tile
  size, door render keys) (`Messages.cs:264-324`; `Program.cs:1280-1355`). The client clears its world and asks
  with `MapDataRequest` (`ClientGameSession.cs:888-959`). Static definitions come in batches of 256,
  Brotli-compressed (`Messages.cs:387-447`); streamed maps send only the tiles near the arrival point
  (`Program.cs:1406-1478`; `docs/WORLD_STREAMING.md:43-161`). Tiles are at most 768 definitions per client per
  tick (`TileStreamer.cs:83-85`).
- The only binary server-to-client asset path is the mesh asset: `MeshAssetRequest` asks for up to 32 ids;
  `MeshAssetBatch` returns `.mesh` bytes, MemoryPack then Brotli; the client validates, caches under
  `LocalApplicationData/OpenFPS/meshes`, and rebuilds what uses it (`Messages.cs:909-943`;
  `MeshAssetFetcher.cs:6-108`). There is no generic sound-file transfer and no client-to-server upload. The only
  binary client message is voice (`Messages.cs:10-60`).
- A map's edits are an overlay beside it, `maps/overlays/<mapId>.json`, with `Changed`, `Removed`, `Added`,
  `Pins`, `Settings`, `Routes`, `People` (`MapOverlay.cs:79-144`; `docs/WORLD_EDITOR.md:283-306`). `/savemap` and
  bake write the map only for `maps/players/`; generated maps are never hand-written (`docs/WORLD_EDITOR.md:32-34`,
  `:321-324`). A map's owner is in `map_access.json`, not the map (`MapAccessRepository.cs:6-13`, `:61-87`).
- Sound ids today resolve only in the local bank. A URL cannot be a sound id; `SafeText.IsSoundId` allows only
  letters, digits, `_ - . / :` and spaces (`SafeText.cs:27-45`). The client has no URL fetch, no `HttpClient`, and
  no allowlist; the precedent for external data is the server fetching Overture/OSM/3DEP with fixed URLs and
  caches (`docs/WORLD_STREAMING.md:361-397`). `docs/SERVER_SECURITY.md:332-337` records the fault where a map owner
  could point clients at a network share; the fix is the relative-name rule above.
- Map sizes for scale: the city is 7,814 entities and 2.0 MB of JSON; Magnolia is 12.0 MB and 32,598 entities;
  Albany is 16.0 MB and 41,327 (`docs/MAPS_FROM_REAL_PLACES.md:132-145`). A joined city is 5.0 MB unpacked and
  186 KB packed (`docs/WORLD_STREAMING.md:489-492`). The owner placement cap is 5,000 things
  (`WorldEditor.Ops.cs:878-892`).

### 3.6 The world editor

- The editor model is `OpenFPS.Editor`; the server owns the commands in `OpenFPS.Server/Editor/WorldEditor.*.cs`.
  The server builds one `EditorMenu`; the client shows it as F12, menus, or text (`Messages.cs:64-143`;
  `ClientGameSession.Editor.cs:33-49`). F12's tabs are Place, Edit, Build, World
  (`WorldEditor.Dialog.cs:27`; `EditorDialog.cs:141`). A new tab needs both lists, the client's `Rebuild` switch and
  the tab tests (`EditorDialog.cs:278-294`; `EditorDialogTests.cs:269`).
- Kinds describe their own fields: `EditorKind`, `LibraryKind`, `PrefabKind`, `GroupKind`
  (`EditorKinds.cs:18-136`). `FieldDescriptor` supplies the spoken label, type, unit, range, step, choices and help
  (`FieldDescriptor.cs:12-40`). `EntitySettings.All` is the per-instance settings list (`EntitySettings.cs:69-145`).
- A placed sound emitter exposes only `Volume` (0-4 linear), `Range` (1-3000 m), `MinDistance` (0.1-100 m) and,
  if its sound is model-backed, `Model` (`EntitySettings.cs:106-126`). It does not expose `SoundId`,
  `Loudspeaker`, `Mode`, `RepeatIntervalSeconds`, `Direction`, `Offset`, the cones, start/stop ids, granular or
  synth fields. Those are prefab-level fields, edited in the Build tab, and a prefab change remakes every thing
  made from it (`WorldEditor.Models.cs`; `WorldEditorPhase2Tests.cs:107`). `Loudspeaker` is a free-text field in
  the schema, not a choice (`prefab-schema.json:327-329`).
- Placement: at your feet, at the build cursor, or preview only (`WorldEditor.Place.cs:20-36`); preview is 6 s and
  sent only to the placer (`:23-25`, `:129-174`). Rows hold up to 50 copies, held things up to 500, and a held
  group moves and turns as one with one undo (`WorldEditor.Place.cs:32`; `WorldEditor.Groups.cs:240-343`).
- A prefab is one entity; it has no parts list. `ItemComponent` has mass, hands and weapon id but no parts
  (`Components.cs:779-805`). A composite root has `CompositeComponent`; its parts carry `ParentComponent` and
  `ParentSystem` places them from the root each tick (`Components.cs:528-570`; `ParentSystem.cs:12`). A held item
  gets `HeldComponent` and a `ParentComponent` to the holder (`HandsService.cs:899-920`). Vehicles are composites
  with a root emitter (`CompositeService.cs:707-720`). Groups place as separate entities, by decision
  (`docs/WORLD_EDITOR.md:641-654`).
- Rooms: `RegionComponent` has `FriendlyName`, `IsIndoor`, `RoomSize`, `ReverbTimeScale`, six face materials and
  an unused `AmbienceId` (`Components.cs:482-491`). The real room air and ceiling are in the flood:
  `RoomCells.TryAir(room, out min, out max, out volume)` and `RoomCells.FloorOf(room)`
  (`OpenFPS.Geometry/Triangles/RoomCells.cs:31-59`), and `MapManager.RoomsOf` exposes it server-side
  (`MapManager.Rooms.cs:91-128`). The editor exposes only `Indoor`; there is no room-size or ceiling setting
  (`EntitySettings.cs:139-144`; `docs/GEOMETRY.md:2661-2668`). No editor command calls `TryAir`.
- Accessibility: one control per line; stable ids; labels, ranges and help from the field; typed values in
  `EditorValuePrompt` with refusals spoken (`EditorDialog.cs:22-103`; `EditorValuePrompt.cs`). Positions are spoken
  east, north, height, with distance and direction (`WorldEditor.cs:321-354`; `PlayerCoordinates.cs:10-26`). Orca
  works; NVDA is untried; direct keys stay off until both are tried (`docs/WORLD_EDITOR.md:7-16`, `:604-613`). No
  visual-only step is allowed.
- There is no Sound section, no "listen here" (it is a planned test tool, `docs/WORLD_EDITOR.md:98`), no fill-room
  tool, and no way to give one placed emitter its own recording, speaker, playlist or URL.

### 3.7 The audio engine and its threads

- FMOD is the Core API, wrapper 2.03.09 (`OpenFPS.Native/FmodNative/fmod.cs:4`, `:23`); the native cores in `lib/`
  are 2.03.16 on both Windows (since 2026-12-19) and Linux (since 2026-12-24), and any 2.03 core takes the 2.03.09
  wrapper. The mixer is 48 kHz requested, read back
  from FMOD (`MixerQuality.RequestedRate`; `FmodAudioProvider.cs:1119`). The DSP block is 1024 frames (21.33 ms),
  eight buffers (about 170.7 ms of buffering; the code says about 185 ms of stall, 93 ms more latency than the
  four-buffer default) (`FmodAudioProvider.cs:1091-1096`).
- Every sound is a `CREATESAMPLE` whole-file decode (`FmodAudioProvider.cs:211-258`). The wrapper and native
  library offer `createStream`/`CREATESTREAM`, `OPENONLY`, `Sound::readData`/`seekData`, `OPENUSER` with a PCM read
  callback, `attachFileSystem`/`setFileSystem`, `setStreamBufferSize`, netstreams and many codecs; the audio code
  calls none of them (`fmod.cs:415-422`, `:562-569`, `:1108-1112`, `:1748-1849`; `fmod.cs:362-391`). FMOD's
  documentation says streaming supports HTTP/HTTPS, Shoutcast/Icecast and playlist files
  (https://www.fmod.com/docs/2.03/api/loading-and-playing-sounds-in-the-core-api.html), but a 2026 FMOD forum
  report says HTTPS netstreams fail in 2.03 and only HTTP works
  (https://qa.fmod.com/t/fmod-core-ios-https-internet-streaming-fails/24550). The plan treats HTTPS as unproved
  and does not depend on it.
- Threads: `ClientAudioSystem.Update` → `AudioWorld.Tick` at 60 Hz under `PlacementThread.Enter()`; the audio engine
  loop at 250 Hz (4 ms period) drains queues, budgets and places voices; FMOD's mixer threads run the custom DSP
  read/process callbacks; the engine render pool runs on half the cores; door, one-off, thunder and speaker
  renders run on `Task.Run`/`FlushToZero.Ahead`; the acoustic worker traces paths separately
  (`ClientAudioSystem.cs:132-141`; `AudioEngineFacade.cs:189-215`; `AudioWorld.cs:520-524`;
  `DspFault.cs:1-12`; `EngineRenderPool.cs:15-68`; `BackgroundWork.cs:10-45`). A DSP callback may not lock, wait,
  allocate, do I/O, synthesise or log (`MachineProcessor.cs:27-34`).
- `PlacementThread.Heavy()` marks work that must not run where sounds are placed; `VoiceBuilds` moved model builds
  off those threads (`PlacementThread.cs:40`; `PlacementThreadTests.cs`; `VoiceBuilds.cs:1-20`).
- Voice budgets: 32 engines, 6 front, 36 places, 24 machines; two echoes per engine; 16 reflection voices; 160
  binaural stages; 24 reverb buses with at most 4 audible; 256 software channels (`AudioWorldOptions.cs:66-114`;
  `EngineReflections.cs:28`, `:45`; `BinauralStages.cs:28-47`; `FmodAudioProvider.cs:1040`, `:1099-1124`, `:1628`,
  `:4936`). A voice's update and a speaker's chain must stay inside these.

### 3.8 Guards and tests

The guards that touch this design:

| Guard | What it holds |
|---|---|
| `LibraryBoundaryTests` | Every library file is in `files.tsv`; no library file may reference a host type; the allowance only goes down (`LibraryBoundaryTests.cs:16`; `tools/sound_boundary/Program.cs`) |
| `EnginePackagesTests` | Every file is in a package; layers only reference down; two allowed crossings (`EnginePackagesTests.cs:20`; `EnginePackages/layers.tsv`) |
| `RenderFingerprintTests` | Fixed offline renders hash to `LibraryBoundary/render-fingerprints.tsv`; loudspeaker renders are not in the list (`RenderFingerprintTests.cs:29-104`) |
| `EmitterStreamReplayTests` | Nine stored mixer-call scenarios, about 640 KB gzipped; high ids place the PA line, but the fixture does not set `Loudspeaker` (`EmitterStreamReplayTests.cs:45`, `:896-920`) |
| `SharedProgramTests` | The speedway's four horns say one line; a lost voice rejoins mid-line; a loop keeps one clock through six handovers; the clock's arithmetic (`SharedProgramTests.cs:112-301`) |
| `LoudspeakerTests` | PA meets its Atlas datasheet; megaphone's band edges; horn dark behind, baffle nothing behind; six bands sum; beam allocation; declared level; distortion; shipped prefabs; wire survival; wall copy beam; refresh (`LoudspeakerTests.cs:42-322`) |
| `VoiceChatTests`, `OwnVoiceTests` | Codec and jitter behavior; own-voice ring and tap (`VoiceChatTests.cs:6-191`; `OwnVoiceTests.cs:6-65`) |
| `VoiceIdBandTests`, `VoiceRegistryTests`, `VoiceStopTests`, `BinauralStagesTests`, `ReverbBusPanningTests` | Ids, lifecycle, fades and the binaural reverb rules (`VoiceIdBandTests.cs:10-30`; `VoiceStopTests.cs:11-20`; `VoiceRegistryTests.cs`; `BinauralStagesTests.cs`; `ReverbBusPanningTests.cs`) |
| `WorldWireBytesTests`, `EnvironmentWireBytesTests` | Exact bytes of the entity definition and weather/air messages (`WorldWireBytesTests.cs:20-82`; `EnvironmentWireBytesTests.cs:104-107`) |
| `MapScopedStateTests` | Every map is its own world; state keyed by id alone must not leak (`MapScopedStateTests.cs:12-17`) |
| `PrefabSpecTests`, `WorldEditor*Tests`, `EditorDialogTests`, `EditorValueDialogTests` | Schema drift, prefab validity, editor operations, accessible controls (`PrefabSpecTests.cs:13-108`; `WorldEditorPhase2Tests.cs`; `EditorDialogTests.cs:269`; `EditorValueDialogTests.cs:25-105`) |
| `ModelKindTableTests`, `MaterialNameTests`, `OneConstantPerLawTests` | Model-kind dispatch, material naming, one constant per law (`ModelKindTableTests.cs:92-130`; `MaterialNameTests.cs:10-61`; `OneConstantPerLawTests.cs:8-100`) |
| `WorldStreamingTests`, `ServerHardeningTests` | Tile streaming and per-client requests; voice and map request limits (`WorldStreamingTests.cs:23-30`; `ServerHardeningTests.cs:260-270`, `:307-313`) |

The rule for the new work: every stage runs `LibraryBoundary`, `EnginePackages`, `RenderFingerprint`,
`EmitterStreamReplay`, `SpokenLinesReplay`, `VoiceIdBand`, `VoiceRegistry`, `VoiceStop`, `BinauralStages`,
`ReverbBusPanning`, `ModelKindTable`, `MaterialName`, `OneConstantPerLaw`, `MapScoped`, `WorldWireBytes`,
`EnvironmentWireBytes`, `RicochetTable`, the three physics replays and `PhysicsCrossMachine`; the replays are named
one by one in the filter, and run again with `-e DOTNET_PROCESSOR_COUNT=4` (`CLAUDE.md:54-66`). Only
`tools/test-local.sh` runs them locally, never the whole suite.

---

## 4. The design

### 4.1 A source in three parts

| Part | What it is | Where it lives | What it changes |
|---|---|---|---|
| Mount | The source's pose and what carries it: fixed, a child of an item or vehicle, an item held by a body | The existing entity transform and `ParentComponent`/`HeldComponent`; a `SourceGroup` tag for a room's set | Nothing in the audio: the client already receives world poses. The editor gains mount choices and set moves |
| Speaker | The physical loudspeaker: amplifier, driver, enclosure, horn or baffle, directivity | `LoudspeakerSpec` and its presets; the chain in `OpenFPS.Sound` | The chain grows a block API and a box/enclosure path; form factors become presets |
| Program | What feeds it: recording, playlist, stream, live voice, synth | A new `ProgramSpec`/`ProgramCatalog`, the shared `ProgramFeed`, the ring and the cache | One render path for long, streamed and live programs; the program can feed several speakers and channels |

A source is an entity with a source component. The plan extends `SoundEmitterComponent` rather than adding a
second sound component, because everything already depends on it: `SourceSpec` mirrors it field by field
(`AudioSourcesTests.cs:21-76`), `RunsOnItsOwn` decides which entities the client processes
(`Components.cs:302-311`), the `EmitterStreamReplay` stores its placement, and the prefab schema, wire and editor
all know it. Two strings and an int at the append-only end are enough:

- `ProgramId` (string): empty means `SoundId` is the program, as today. Otherwise it names a map-scoped
  `ProgramSpec`.
- `Channel` (int): -1 mono or the sum, 0 left, 1 right. A mono speaker reads the sum of a stereo program; a
  stereo item's two speakers read one channel each.
- `SourceGroup` (string): the set a room-tool placed, or empty. It groups for editing and moving; it is not a
  second parent.

Everything else a source needs is already on the emitter: `Volume`, `Range`, `MinDistance`, `Direction`,
`Offset`, `Mode`, `RepeatIntervalSeconds`, `Line`, `ExtentMetres`. `Loudspeaker` stays the speaker model id. The
map-scoped program catalog travels separately, like `MapRoads` (`Messages.cs:326-337`), so a playlist or an URL
does not bloat every entity definition.

A `ProgramSpec` is data:

```
ProgramSpec
  Id, Name
  Kind: Recording | Playlist | Stream | Live | Synth
  Tracks: recording ids or map asset hashes        (Recording, Playlist)
  Url, StreamFormat                               (Stream)
  ChannelCount: Mono | Stereo
  Start: Now | AtWorldTime | OnFirstHeard | AtPhase
  StartWorldTime
  RepeatSeconds, GapSeconds                        (Playlist, loop)
  GainDb, FadeSeconds
```

The catalog is a file the editor writes, stored with the map and sent after the manifest. It is not a prefab and
not a model: two shops may use the same program; changing it changes both, which is what "a system feeds several
speakers" means.

### 4.2 The mount

The mount is not a sound property. A source's world pose is all the audio needs, and the world already carries
poses:

| Mount | How it is made | What follows it | Code that exists |
|---|---|---|---|
| Fixed, at a point | An entity with no parent | Nothing; its transform is the source | `Transform` (`Components.cs:147`) |
| Ceiling or wall | A fixed entity on a room's ceiling plane or a wall face | Nothing; it is placed once | `RoomCells.TryAir`/`FloorOf` (`RoomCells.cs:31-59`) |
| On an item | A child entity of the item root, with `ParentComponent` | The item's transform | `ParentSystem.cs:12` |
| Carried (megaphone) | An item with `HeldComponent` and a `ParentComponent` to the holder; the source is the item or its child | The body's pose; the mouth offset is local | `HandsService.cs:899-920` |
| On a vehicle | A child of the vehicle's composite root | The vehicle's pose | `CompositeService.cs:707-720`; `ParentSystem.cs` |
| A room's ceiling set | N fixed entities, all tagged with one `SourceGroup` | Nothing; the editor moves the set through its held-things path | `WorldEditor.Groups.cs:240-343` |

The consequences:

- A source on a body moves as one-off body sounds do today, but continuously: `ParentSystem` moves it every tick,
  so a walk, a turn or a lift moves the megaphone at the mouth without a new sound-specific follow system. If C2's
  body-sounds branch (`OneOffSounds`, and a `BodyPoints` type if it is merged) is in `main` when stage 9 starts,
  reuse its body frame for the mouth and hand offsets; if it is not, stage 9 adds the same local offsets here.
  There is no `BodyPoints` type in this worktree.
- A stereo item is one item root with two speaker parts. The two parts are parented to the root, and the root has
  `ItemComponent`/`HeldComponent` and a `ParentComponent` to the holder when it is carried; each part has a source
  with `Channel` 0 and 1. The pair is one thing to pick up, drop, sell or place, and two sources to the audio
  world. This is a true
  composite, not a group of separate things, because a stereo has a body and a single identity; the current group
  rule (groups place separate entities) is for a house or a stall, not for a two-part item.
- The editor's "move the set" uses the existing held-things path: all speakers of a `SourceGroup` are held and
  moved or turned as one with one undo. No runtime parent is needed for a fixed set. A source can be selected by
  walking to it or by "the nearest source" in the Sound list.

The code argues here in one place: there is no `MountKind` and no attachment API for arbitrary things. The plan
does not add one. It uses `ParentComponent`/`HeldComponent`, which already carry items, vehicle parts, doors and
houses, and it adds only the editor's vocabulary and the `SourceGroup` tag.

### 4.3 The speaker

The speaker model is the right shape already; it needs two things: more form factors as presets, and a chain that
knows a box from a horn.

**The chain's horn assumption.** `Acoustic.Step` applies the horn high-pass at `FlareCutoffHz = c/(πD)` to every
speaker (`LoudspeakerChain.cs:312-313`, `:343-345`). That is right for the PA horn and the megaphone. It is wrong
for a ceiling speaker in a sealed back can: a Bogen CSD2X2 has an 8-inch cone and reaches 95 Hz, while a 200 mm
mouth's horn cutoff is 546 Hz. A `Baffled` mount today changes only the directivity (`Loudspeakers.cs:446-450`),
not the chain. The model needs an enclosure kind:

- `Horn`: the present path, with the mouth cutoff, the folded path and the mouth reflection.
- `Baffled / SealedBox / PortedBox / OpenBaffle`: no horn high-pass; a box high-pass at the enclosure's low corner
  (sealed) or the port tuning (ported), and no mouth reflection. The radiator still uses the cone's diameter for
  directivity.
- A two-way box adds a tweeter and a crossover; the present single-driver model cannot represent one honestly. Do
  not fake it with an EQ. Add `CrossoverHz`, a tweeter's diameter, sensitivity and band, and a second driver stage
  before the bookshelf, floor-standing, TV and car-stereo presets are made.

**Form factors are presets of that model, not EQ curves.** The proposed list, each with one named datasheet:

| Preset | Real product and figures | What it tests |
|---|---|---|
| `pa_horn` (built) | Atlas Sound AP-15T: 15 W, 106 dB 1 W/1 m, 116 dB at 15 W, 500-6000 Hz, 70° at 2 kHz, 200 mm mouth | Already approved by ear (2026-10-10) |
| `megaphone`, `megaphone_shouted` (built) | TOA ER-1206: 6 W rated, 10 W max, 450-6000 Hz at -20 dB, 150 mm mouth; sensitivity 110 dB from the Monacor TM-17M | Already approved by ear |
| `ceiling_8` | Bogen CSD2X2: 8-inch main cone with a secondary HF cone, 4 W 70V/25V, 94 dB 1 W/1 m, 95 Hz-20 kHz, 100° at 2 kHz (-6 dB), sealed back can, 4-7/8 in deep | First ceiling speaker; `Baffled`/sealed box; nothing behind |
| `ceiling_6_coax` | AtlasIED FAP62T: 6-inch coaxial with a 19 mm PEI tweeter, 50 W at 8 Ω or 2-32 W taps, 88 dB, 63 Hz-20 kHz, 110°, 475 in³ ported enclosure | A ported, two-way ceiling speaker; the box/tweeter model |
| `bookshelf` | A named 2-way bookshelf, e.g. a 4-5 inch woofer and a 1 inch tweeter, 50-100 W, 55 Hz-20 kHz | Two-way box, no horn |
| `floor_standing` | A named 2.5-way floor-stander, 2 × 6.5 inch woofers, 89-91 dB, 40 Hz-30 kHz | Two-way box and a larger cabinet |
| `radio` | A named portable radio, 3-inch full-range, 2-5 W, 150 Hz-15 kHz | Small sealed box, narrow baffle |
| `phone` | A named phone speaker, 15 mm driver, about 1 W, 400 Hz-10 kHz | Tiny sealed box, omni-ish |
| `car_stereo` | A named 6.5-inch door speaker, 50 W, 60 Hz-20 kHz | Door card / sealed or free-air |
| `tv` | A named TV's 2 × 10 W full-range, 100 Hz-20 kHz | Small sealed box, baffle step |

The first ceiling stage (stage 6) makes `ceiling_8` and fixes the box path. The rest are later presets, one
datasheet each. The existing `megaphone_shouted` is a copy with one number changed; `Presets` is keyed by name and is authored through
the model library (`ModelLibrary.Kinds.Loudspeaker`, `ModelLibrary.cs:61-62`, `:106`, `:441-450`), so a map can add
its own preset without code.

**Identity.** A speaker model has a stable id (`pa_horn`, `ceiling_8`) and a versioned spec. The render key must
not bake the spec hash into the *source* identity; it can bake it into the cached render, which is what the current
`KeyFor` does. The feed key should be `(program content hash or id, speaker model id, channel)`. If an author
changes a model, the feed is rebuilt in the background, and the old feed is released when its last voice stops.

### 4.4 The program

A program is one of:

- **Recording**: one bank recording or one map sound asset. Short ones can render whole; long ones block.
- **Playlist**: an ordered list of recordings, with or without a gap, looping or once. The timeline is the sum of
  its tracks' lengths. The map's music is a playlist; a shop's three songs are a playlist.
- **Stream**: a URL or a map-relayed stream. No length, no world clock until the server stamps it.
- **Live**: a player's voice chat stream, bound to the talker and the speaker item; no length, no world clock.
- **Synth**: an existing synth model or generator. Its output is a program channel and would run through the same
  block chain, so a synth through a ceiling speaker is a source with `ProgramKind.Synth` and no recording. The
  plan keeps this for a later stage; the current validator forbids a speaker on a synth
  (`PrefabValidator.cs:242-255`), and the existing `Synth` path already has its own live voice.

Channels: a program is mono or stereo. A mono source with a stereo program reads the mono sum; a stereo item's two
speakers read left and right. A system (a stereo, a TV, a phone with two speakers) is a source set with one
program and a channel per speaker. The feed is per channel, so a stereo program through a stereo pair is two
chains (left and right), not one chain of interleaved samples. A mono ceiling speaker on a stereo program gets
the sum; there is no phantom centre trick beyond that.

A program can start:

- **At a world time**: a recording or playlist starts at a given moment on the world clock; a late joiner seeks to
  where it is now, less its flight; a listener who arrives after the end hears nothing.
- **At a phase**: a loop starts at the program's phase, as today, so two programs on one map do not talk over each
  other. This is the current `SharedPrograms.Phase`.
- **On first heard**: a shop's radio starts when the first player comes into range, at the top; everyone else
  joins the same feed. This is useful for a map's ambience and bad for a scheduled announcement.
- **Now**: the editor's default for a source being placed; it is `AtWorldTime` with the current clock.

The program's start and its playlist position are stored with the source or the catalog, not derived from when a
client happened to load the map. This is what makes late joiners and two players hear the same song at the same
word.

### 4.5 One feed per program and speaker, shared by every speaker

The path:

```
program bytes (bank / map asset / stream / talker ring)
    -> decoder (FMOD's codec for files and streams; Opus for voice)
    -> LoudspeakerChain block processor (state carried across blocks, 4x oversample)
    -> ProgramRing (2 s of mixer-rate mono float)
    -> one ProgramTap per speaker voice, reading at its own flight delay
    -> the existing acoustic path: loudness, occlusion, EQ, diffraction, reverb, HRTF, reflections
```

The feed key is `(program identity, speaker model identity, channel)`. Every speaker of that model and channel
reads the same ring. The chain runs once, not once per speaker. The speaker-specific part is only the live
directivity (`Radiator`) and the acoustic path, both of which already run per voice. This is the handoff's shape,
and the code supports it: the render is already mono and on-axis, and the directivity is already live
(`LoudspeakerChain.cs:41-42`; `RadiatorProcessor.cs:8-22`).

Why not one feed per speaker: twelve ceiling speakers playing one program would decode and process the same
program twelve times, use twelve times the memory, and still produce the same samples. The only difference between
them is where they are and what the listener hears from each, which is per voice. The chain also has state (coil
heat, compressor, horn delay); twelve copies would drift unless they were stepped together, and stepping them
together is just one feed.

The `ProgramTap` is a DSP read callback like `OwnVoiceTap` (`OwnVoice.cs:150-201`, `:229-269`): it copies from
the ring into the voice, applies the flight delay, the world-clock position and at most 0.2 % pull, and fades. It
does no decoding and no chain work on the mixer thread. The ring is written by a worker, never by the placement
thread.

The ring must hold the feed's longest flight: a reader sits its own flight behind the write cursor, so a 3 km
speaker needs 8.8 s of history while a shop's 30 m speaker needs 0.09 s. The default ring is 2 s, which covers a
PA horn at 400 m (1.17 s) and every shop speaker; a feed whose furthest speaker is farther grows its ring to that
flight, up to 10 s (1.92 MB). A source with a shorter range keeps the 2 s ring. The handoff's "a few seconds" is
this rule, not a fixed 2 s for a 3 km source.

Flight is applied once, by the tap's read position, not again by the voice's start delay: a feed voice's
`DelayMs` is zero (or its own short start lead), because `AudioEngineFacade.Submit` would otherwise add `dist/c` a
second time (`AudioEngineFacade.cs:514-530`). The source's position still drives occlusion, distance and Doppler;
only the program's starting sample comes from the ring. A test holds two speakers at different distances to the
same program's samples. A moving source (a megaphone on a body, a stereo on a vehicle) changes its flight; the tap
follows it at the engine's 250 Hz update by moving its read position at the same 0.2 % pull the talker ring uses,
so a step in flight is not a click.

### 4.6 Rendered ahead, run in blocks, or live

| Program | How it is decoded | How the chain runs | Shared by |
|---|---|---|---|
| Short recording (about 30 s or less) | FMOD whole-file decode, as today | Whole render, as today; bit-identical | Every speaker of the model, from the cache |
| Long recording | FMOD `OPENONLY` + `readData` in blocks | Block processor on a worker | Every speaker of the model, same ring |
| Playlist | The same, one track at a time | Block, with the playlist timeline | Every speaker of the model, same ring |
| Stream | Server relay or client fetch, decoded by FMOD in blocks | Block, in real time | Every speaker of the model, same ring |
| Live voice | Opus decode, already in `TalkerStream` | Block, per talker and model | Every megaphone of that model in earshot, one feed each listener |
| Synth | The existing synth voice | A later stage; today a speaker cannot name a synth | — |

**What FMOD gives.** The Core API gives `createStream`/`CREATESTREAM` for streaming a file or a URL, and
`OPENONLY` + `Sound::readData`/`seekData` for decoding a file in small pieces with FMOD's own codecs; it also
gives `OPENUSER` with a PCM read callback and `attachFileSystem`/`setFileSystem` for a virtual file, plus
`setStreamBufferSize` and netstreams for HTTP/Shoutcast/Icecast and playlist files
(https://www.fmod.com/docs/2.03/api/loading-and-playing-sounds-in-the-core-api.html;
https://www.fmod.com/docs/2.03/api/core-api-sound.html). The wrapper already binds all of these
(`fmod.cs:415-422`, `:562-569`, `:1108-1112`, `:1748-1849`). The code uses none of them today.

**What we decode ourselves.** Opus for voice, already in `VoiceCodec`. The speaker chain itself, which is ours and
must run before the voice. For a file or a stream we do not write a decoder: FMOD's `readData` or its stream
decoder does the format work.

**Two possible stream paths, and the recommended one.**

- *Recommended: the server fetches and relays.* The server opens the URL once with .NET's `HttpClient` (TLS,
  allowlist, timeouts, no redirects to private addresses, a byte and duration cap), reads compressed bytes, and
  sends them to the map's clients with a `ProgramId`, a sequence and the server's world time. A client presents
  those bytes to FMOD as a growing virtual file (`attachFileSystem`/`setFileSystem`) and `readData` decodes them,
  or uses FMOD's netstream if the format and HTTP path are proved. This is one fetch, one security boundary, and
  one timeline. The server never decodes audio; it only forwards bytes.
- *Alternative: each client fetches the URL.* No server bandwidth, but every client opens an arbitrary URL, every
  listener's buffer and latency differ, two shops playing the same station beat against each other, and a hostile
  map owner can point clients at a tracker or a malformed stream. It is suitable only for a player's own radio,
  with an explicit opt-in, and never for map content.

For the relay, the server's world-time stamp is what makes the stream shareable. The client plays each block at
`stamp + RelayDelay`, where `RelayDelay` is 1.0 s by default, so every client hears the same moment and the buffer
absorbs network jitter. A late joiner starts at the live edge minus the delay. A stream that stalls leaves silence;
the server retries and the client resumes at the live edge, not at the missed block.

**Cost per block.** The chain is the expensive part. At four times the output rate it costs about 0.3 s for the
2.48 s PA line, measured (`changes.md:1597-1598`): about 12 % of a core per chain. A 1,024-frame block at 48 kHz
is 21.33 ms, so a chain costs about 2.58 ms per block, computed. The beam DSP adds 42 µs per block per unit and two
units per voice (`changes.md:1627-1629`), about 0.4 % of a core per speaker. Decoding a 128 kbit/s stream is small
by comparison; resampling a 44.1 kHz bank file to 48 kHz costs a one-time sinc pass, not per block, if the source
is decoded whole, and a stateful streaming sinc if it is not.

**Level, when the program has no end.** The whole render scales its output so its gated RMS is -28 dBFS and makes
the declared level `LevelDb` from that scale (`LoudspeakerChain.cs:68-80`). A long recording, a stream and a live
voice cannot know the whole program's gated RMS before they start. Their feed keeps a slow loudness estimate (a 3 s
window; a music stream is declared at about -23 LUFS, a speech source at the speech reference) and sets the
feed's declared level from it, no faster than 100 ms and never by rescaling the buffer block by block, so a
transient does not pump the voice. The first two seconds use the nominal level; the existing loudness law places
the voice. A test steps the input level and holds the output's slow level to the declared one, and a short
program still takes the whole-render path where the exact gated RMS is known.

A chain can run at 4× for speech and announcements where the approved distortion lives, and at 2× for long music
where the nonlinear stages are less driven; that halves the live cost. The plan keeps 4× as the default and makes
the lower rate an option only after a listening test. The cost must be measured on the target machine before the
first stream stage ships.

**Where it runs.** The decoder, the chain and the ring writes run on a worker (`FlushToZero.Ahead`/`Task.Run`,
kept by `BackgroundWork`) or on the audio engine's 250 Hz thread for a live voice whose ring is already real time;
never on `PlacementThread` and never in a mixer callback. The mixer callback only reads the ring and applies the
voice's acoustics. The rule is the one in `CLAUDE.md`: nothing that can take longer than a frame runs where sounds
are placed.

### 4.7 Memory

The memory design follows three rules:

1. **Decode a few seconds at a time, nothing whole.** A long recording or stream decodes into a source buffer of
   at most 0.5 s, runs through the chain, and writes a ring of 2 s by default, longer if the feed's furthest
   speaker's flight is longer (section 4.5). The 2 s ring is 48,000 samples × 4 bytes × 2 = 384,000 B per feed;
   the 10 s maximum is 1,920,000 B. The source buffer is 96,000 B at 0.5 s. Nothing holds the whole file.
2. **A feed is let go when no speaker playing it is in earshot.** The feed is reference-counted by the speakers
   whose `AudibleRange` holds the listener; a feed with no such speaker for a 5 s grace is stopped, its ring and
   chain state freed, and its decoder closed. The grace covers a listener stepping behind a wall and back, and a
   voice that lost the budget. A short render in the cache is not a feed and is not freed by this rule; the cache
   has its own budget.
3. **Short announcements live in a byte-budgeted cache.** A whole render of 30 s or less goes in an LRU cache
   with a 64 MiB budget, evicting the least recently heard entry that no voice is playing. A 3 s announcement is
   576,000 B, so the cache holds about 116 of them, computed. The PA line is 465 KiB; the megaphone loop is
   1.04 MiB. Long music does not enter this cache; its length alone would blow the budget. The cache is not an
   exception to Cody's rule: an entry whose source has no speaker in earshot for 60 s is dropped even when the
   budget is free, so a one-off jingle heard once is not kept for the session; the LRU is the hard bound, not a
   reason to keep an unheard sound.

Numbers for the handoff's two cases:

| Case | Feeds and voices | Memory | CPU while all are heard |
|---|---|---:|---:|
| One shop, 12 ceiling speakers, one program, one model | 1 feed (mono); 12 voices | 384,000 B ring + 96,000 B source buffer + 12 FMOD voices | 12 % chain + 12 × 0.4 % beams ≈ 17 % of a core |
| Five shops, 12 ceiling speakers each, five different programs, one model | 5 feeds (mono); 60 voices if all are voiced, but the place budget is 36 | 5 × 384,000 = 1,920,000 B rings + 5 × 96,000 = 480,000 B source buffers; ~2.4 MB, not 5 songs | 5 × 12 % = 60 % chain + 60 × 0.4 % = 24 % beams; about 84 % of one core, before decoding, if all 60 are voiced |
| Five songs, 14 minutes | The old whole render kept all five: 161.28 MB (153.8 MiB). The feed path keeps only the current 2 s per program, about 384 KB each | 5 × 384 KB ≈ 1.9 MB | One chain per song/model actually playing |
| 100 three-second announcements | Whole renders in the cache | 57.6 MB, inside the 64 MiB budget | None while cached; the chain runs once |

The rings in the table are 2 s. A feed with a 3 km speaker grows to 8.8 s, 1,689,600 B (1.61 MiB), because the
reader at that distance needs the history; that is the only case in this plan where a ring exceeds 384,000 B.

The five-shop number is why the voice budget matters: 60 places exceed the 36-place budget, and the speakers'
wall copies also compete for the 16 reflection voices; the budget ranks by level, so the listener in one shop
hears its 12 first, then the nearest others. The feeds of
the far shops are released after the grace if no speaker in earshot holds them. If all five are genuinely in
earshot on an open street, the plan caps the number of 4× chains (for example four) and runs the rest at 2× or
keeps only the nearest shops' feeds; that is a measured tuning decision, not a special case by map.

The map's uploaded files live on disk as compressed files, not in memory. A 5-song map at 3 MB each is 15 MB on
disk; the client reads only the current feed's decode buffer. The client's file cache is bounded by the map's
quota (section 4.11), not by RAM.

### 4.8 In step: recordings and playlists

A recording or a playlist is on the world clock:

- The program has a start time `T0` on the world clock and a length `L` or a playlist timeline. At world time `t`,
  the position in the program is `t - T0`.
- A speaker at distance `d` is heard at `t + d/c`; the voice reads the feed at `t - T0 - d/c`, which is what
  `SharedPrograms.Join` already does for a line (`LoudspeakerVoices.cs:155-167`). The far speaker is later by
  exactly the flight, as measured today.
- A late joiner computes `t - T0`; if it is before the top, the voice waits; if it is inside, it joins at that
  position; if it is after the end of a once program, it does not start. A playlist maps the position to a track
  and an offset; a track boundary is a seek, not a restart of the feed.
- A loop's top is at `Phase(program, length)` and wraps, as today. A shop's playlist can instead start a whole
  playlist at its top at `T0` and wrap the playlist; the hash phase is for the PA's line, where two programs on
  one map must not start together. A song played once from the top is a different mode from either loop, and the
  editor offers all three: "play once from the top", "loop the playlist from its top", and "loop at the phase".
- A join mid-program fades over 6 to 80 ms with the existing `JoinFade`, never a click (`:169-173`).

**Clock skew is the weak point.** `WorldTime` is `DateTime.UtcNow - 2026-01-01` (`Wind.cs:186`), so two players
whose system clocks differ by seconds hear a "shared" program seconds apart, and a stream relay's timestamps would
mean different moments on different machines. The plan fixes this before stage 5 depends on it: the server sends
its world time and the client keeps a measured offset (a round-trip handshake, refreshed, with a monotonic clock
between samples), and every program and stream reads the corrected clock. Until then, the current PA line's
within-map agreement is the assumption, not a guarantee, and `docs/CLIENT_NOTES.md:789` should be read as intent
rather than measurement.

A category id that resolves to a random file must be picked once per firing, not once per speaker; the existing
note (`CLIENT_NOTES.md:817-819`) says this and the program's content hash should be chosen before the feed key.
The plan makes a program's track list concrete ids or hashes, so a category pick is not a program input.

### 4.9 Streams: the choice

This is a decision for Cody (section 7). The trade-offs:

| | Server relay, timestamped | Each client fetches the URL |
|---|---|---|
| Bandwidth | One fetch from the origin; the server sends the compressed bytes to N clients, 128 kbit/s × N (2.56 Mbit/s for 20 listeners) | No server bandwidth; each client fetches its own copy |
| Security | The server is the only one opening an arbitrary URL; it can allowlist schemes, resolve public addresses, cap size and duration, and keep clients off the open internet | Every client opens a map owner's URL; tracking, malformed streams and spoofed content reach the client directly |
| In step | Yes: one timestamp per block and a fixed delay; listeners within the clock offset (tens of ms after the handshake) | No: each client's buffer and route differ; two shops playing the same station beat |
| A stream down | Everyone loses it together; the server can retry and say so | Each client loses it on its own schedule |
| Latency | Origin → server + relay → client + 1.0 s delay; about 1.2-1.5 s behind live | Origin → client + that client's buffer; 1-3 s, variable |
| Failure at the origin | One connection to debug; the server logs it | N connections; each client sees a different error |
| HTTPS | The server uses .NET TLS, so HTTPS works; clients get bytes from the game server | FMOD's 2.03 netstream is reported not to do HTTPS; a client-side .NET fetch would need its own decoder or a virtual file |

Recommendation: **server relay for map streams**, with a 1.0 s timestamped delay; **client fetch only for a
player's personal radio**, opt-in, non-spatial or on the player's own item, never for a map's content. The server
forwards compressed bytes and never decodes audio, keeping the "server never loads FMOD" rule. The client decodes
with FMOD through a virtual file or a proved netstream.

The server's fetch is a new security surface. It must: allow only `http` and `https`; resolve and refuse loopback,
link-local and private addresses; refuse redirects to them; cap the response size and the stream duration; set a
connection timeout; log the program, owner and URL; and stop a stream no source plays. The map owner's URL is
untrusted input even when the map is public.

How far apart two listeners may be: for a recorded program or playlist, the clock correction, ideally under 20 ms;
for a relayed stream, one delay and the same clock, so under 50 ms in the same region and a little more across a
slow link; for a client-fetched stream, no bound. The plan's guard measures two clients on one server with one
program and one stream and holds the skew.

### 4.10 The megaphone and voice chat

The megaphone is an item with a source whose program is the carrier's live voice and whose speaker is the megaphone
model. The voice chat path stays as it is on the wire:

- The carrier presses the voice key while the megaphone is in hand. The microphone captures and encodes exactly as
  today: Opus 48 kHz mono, 20 ms, 64 kbit/s (`VoiceCodec.cs:6-39`). The packets go to the server as they do now;
  the server relays them to the map.
- On every listener, `AudioWorld.UpdateTalkers` already makes a talker voice at the mouth. For a carrier with a
  megaphone, the talker's stream is instead run through a `LoudspeakerChain` block processor for the megaphone
  model, and the output is the voice's source. The placement moves from the bare mouth to the megaphone's horn
  mouth: the item's local offset from the body, plus the horn's mouth offset. The megaphone's directivity replaces
  the talker's flat synth radiator for that voice.
- The voice is normalised before the chain the way the speaker expects: the talker's speech RMS to a normal
  vocal effort, as `AudioWorld` does now (`AudioWorld.cs:3565`, `ReferenceVoice.cs:10-12`), then the chain's
  compressor and volume control do the amplification and clipping. The result is "amplified as in real life":
  a 6 W megaphone clips when the carrier shouts, not a clean gain.
- The player's own voice is heard through the same chain locally, from `OwnVoiceRing`, not through the server. The
  ring is written before encoding (`ClientGameSession.cs:208-210`); the local chain reads it, and the output is
  placed at the carrier's own horn mouth. The dry own voice stays suppressed, as it is today; the megaphone is a
  loudspeaker, so hearing it is correct. The player hears the room's answer to it too, because the output goes
  through the normal reverb path.
- How it is held: the item is in a hand and the source's local offset is authored to the mouth (`Speech.MouthHeight`
  is the reference for a standing body). There is no raise/lower animation and no second key in the first stage;
  if Cody wants a "held to the face" pose later, it is a local offset and a spoken state, not a new audio path.
  The item remains in hand; a holstered megaphone is silent.
- Cost: one chain per talker per listener, about 12 % of a core at 4× while they speak, and only while they speak.
  A map with four simultaneous megaphones costs about 48 % of a core on each listener; that is the cap to measure.
  The chain runs on a worker ahead of the voice, not on the mixer thread. The voice itself still takes a voice
  without the budget, as talkers do (`docs/SPECIAL_CASES_AUDIT.md:107`); the plan leaves that rule alone unless a
  measurement says otherwise.
- What is not changed: the Opus bitrate, the jitter buffer, the server relay, the 60 ms microphone path, the
  own-voice room answers, and the map-wide relay. A megaphone is a filter and a place, not a new codec.

The code argues here: there is no link from `TalkerStream` to a chain, and `UpdateTalkers` builds a synth emitter
with a fixed key (`AudioWorld.cs:3542-3620`). Stage 9 adds that link; it does not rewrite the voice chat.

### 4.11 Map sound content

A map's sound content is part of the map, stored with it and versioned with it:

- **Storage.** `maps/sounds/<mapId>/<sha256>.<ext>`, content-addressed, outside the map JSON. A `MapSoundCatalog`
  in the map's data lists each asset: id, SHA-256, length, format, channels, sample rate, seconds and a short name.
  The catalog is sent with the map (a new message after the manifest, or a field in the manifest; a separate
  message is cleaner and append-only). The map's checksum covers the map file; the catalog travels with the map
  version, and each asset's hash covers its content.
- **Formats and limits.** Accept WAV, OGG, MP3 and FLAC, which FMOD decodes; reject anything else at ingest. Cap a
  file at 32 MiB and two hours, a map at 256 MiB and 2,000 files. The numbers are a policy; they keep a public
  map from becoming a file host and still fit a shop's playlist (a 3-minute MP3 is about 3 MB). The uploaded file
  is checked by its header and, where the header carries it, its length; the server has no audio decoder, so a
  malformed stream is stopped by the allowlist, the size cap and FMOD's own error path on the client.
- **Upload.** The owner uploads from the editor in chunks over the game protocol: begin (name, size, hash), send
  chunks (64 KiB), finish (server verifies the hash and stores it, or refuses). Owner or staff only; a per-map
  quota; a staging file and an atomic rename; resume by hash; the same upload path can replace a file by uploading
  the same name with a new hash. The server-side folder is the fallback for an operator who has filesystem access,
  not the only path. There is no upload path today, so this is new wire and new server work.
- **Delivery.** After the manifest, the client knows the catalog. It requests the assets it lacks by hash, in
  batches, with a byte budget; the server sends the file (or 256 KiB chunks) compressed like a mesh asset; the
  client checks the hash, stores it under `LocalApplicationData/OpenFPS/mapsounds/<hash>.<ext>`, and hands the
  file path to the audio feed. Playback is on demand: the feed opens the file and streams it, not the whole file
  into memory. A missing or bad hash is silent for that source and logged; it does not stop the map.
- **Versioning.** The asset is named by its content hash, so a changed file is a new asset and old maps keep the
  old one until they are re-saved. The catalog's version is the map's overlay version; a map copy carries its
  catalog and its assets. The client cache can keep an asset that another map still uses; a cache eviction is a
  re-fetch, not a silence.
- **Security.** The existing `SoundId` path rule still applies to bank ids; map assets are a separate namespace
  (`map:<mapId>:<hash>`) and never a path from a client. The client never opens a URL from a map. The server never
  decodes audio. The upload is hash-checked and size-capped, and the audio decoder is FMOD, as it is for every
  other sound; a malformed file is a decoder risk, so the format allowlist and the size cap are the first line,
  and a crash in a worker must not take the client down (the existing `LoudspeakerVoices` catches render errors;
  the feed does the same).

This is the largest new subsystem after streams. It uses the mesh asset transfer as its model (`Messages.cs:909-943`;
`MeshAssetFetcher.cs`), not the map JSON's entity stream.

### 4.12 Ceiling speakers from the room

Installers space ceiling speakers from the ceiling height. The common rule of thumb is twice the ceiling height
between speakers, with the first row about one ceiling height from the walls; an 8 ft ceiling gets speakers every
16 ft. Bogen's *System Design Guide* states it: the first speaker is one ceiling height from each wall, the next is
spaced twice the ceiling height, row 2 is twice the ceiling height from row 1 and twice from the wall, and the
pattern alternates (https://www.bogen.com/sites/default/files/2021-02/SysDsgn.pdf). Viking's *How to Design a
Paging System* gives the same rule: "place speakers apart by twice the height of the ceiling", an 8 ft ceiling
every 16 ft (https://vikingelectronics.com/wp-content/uploads/documents/application_note/paging-guide877.pdf).
For speech in a noisy or reflective room, installers tighten to minimum overlap; JBL's ceiling guide uses
edge-to-edge for background music and minimum overlap for high-quality paging
(https://jblpro.com/km/site_elements/ceiling-speaker-application-guide), and EAW's approximation uses 1.5, 2.0 or
2.5 times (mounting height minus ear height) for 1.5, 3 or 6 dB of direct-field variation
(https://eaw.com/wp-content/uploads/2020/12/HOW_TO_APPROXIMATE_CEILING_LOUDSPEAKERS_FOR_AN_INSTALLATION.pdf).

The plan uses the Bogen/Viking rule as the default, because it is the installer's rule of thumb and needs only the
ceiling height:

- The room's air is `RoomCells.TryAir(room, out min, out max, out volume)` (`RoomCells.cs:52`); the floor is
  `FloorOf(room)` (`:31-41`); the ceiling is `max.Y`; the speaker plane is a little below it, for example 0.3 m,
  so the speaker is in the air and not in the slab. The room height `H = max.Y - floor.Y`.
- The spacing is `2H`; the first row is `H` from each wall; rows alternate `H` and `2H` from the walls; the grid is
  clipped to the room's air. A speaker whose position is inside a beam, a column or the ceiling's solid is moved to
  the nearest clear point or skipped, and the editor says which.
- If the author chooses "speech" rather than "music", the spacing tightens to the speaker's coverage: a minimum
  overlap grid at `√2` times the coverage radius, with the radius `(H - earHeight) × tan(coverageAngle/2)` and
  the listening height 1.55 m standing or 0.9 m seated. This is the JBL/EAW rule, using the preset's datasheet
  angle (the Bogen CSD2X2's 100° at 2 kHz, or the Atlas FAP62T's 110°). The default stays the Bogen grid because
  it is the simple installer's rule and matches a shop's background music.
- The tool places the whole set in one action: the editor asks "ceiling speakers in this room", speaks the room's
  name, height, the chosen rule and the count ("12 speakers, 3.0 m apart, first row 3.0 m from the walls"), and
  creates the entities on the ceiling plane, facing down, tagged with one `SourceGroup`. The author can accept,
  preview, remove one, or move one; moving the set uses the held-things path. One undo removes the set.
- The set is a set of sources, not one source with a hidden list: each speaker is an emitter with the same
  program and speaker model, and its own position. This keeps occlusion, flights and directivity per speaker, as
  the room needs, and lets a room have a different speaker near a doorway later.

The code argues in two places: the room air is server-side (`MapManager.RoomsOf`) and the editor is server-driven,
so the query is a new server action, not a client calculation; and `RegionComponent.RoomSize` is a box, not the
flooded ceiling. The tool must use `TryAir` when the room flooded and fall back to the box only with a spoken
warning that it is the authored box.

### 4.13 The editor's Sound section

The Sound section is the coherent place the handoff asks for. It is a fifth tab, "Sound", built like the other
four: the server's `DialogTabs`, the client's `TabIds`/`TabNames`, the server's section keys and the client's
`Rebuild` switch all learn it (`WorldEditor.Dialog.cs:27`; `EditorDialog.cs:141`, `:278-294`). A fifth tab is
cleaner than burying a program list in Place or World; F12 already walks tabs with Control+Tab and focuses the
first control (`EditorDialog.cs:151-176`), and the footer stays Undo/Redo/Close.

Contents:

1. **Everything that makes sound, in one list.** The list is grouped, with counts and the nearest of each:
   - "Sources": the authored emitters with their program and speaker.
   - "Announcers and beacons": the PA, megaphones, alarms.
   - "Machines and appliances": AC, mowers, gas hobs, fridges if added.
   - "Water and fire": fountains, taps, downpipes, shores, fire pits.
   - "Doors and vehicles": counts and the nearest, with their models; their sound is part of their kind.
   - "Birds and weather": derived, read-only, with what makes them (trees, roofs, rain).
   Each row is spoken as: name, kind, position relative to you and the full coordinates, program, speaker preset,
   state (on/off/looping/streaming/failed). A row that cannot be edited says what to edit instead ("a door's sound
   is its kind's"). This is the "everything that makes sound" list; the grouped row is a summary, and a filter
   ("all doors within 50 m", "all water sources in this room") walks every member, so nothing is hidden from the
   screen-reader user, only folded until asked for.
2. **Place a source by mount.** Actions: "fixed at the cursor/feet", "on a ceiling (a room's set)", "on a thing
   (the nearest item, vehicle or composite)", "carried (a megaphone in hand)", "a stereo item (two speakers placed
   by hand)". The mount is chosen first; the source is attached with the current parent/held rule. A source placed
   on a thing asks which thing; a source carried asks which body or leaves it for the pick-up. A preview plays the
   program at the source's position; nothing is committed until "place".
3. **Choose the speaker preset and the program.** The speaker is a choice, not free text: the library's loudspeaker
   presets plus the map's authored ones. The program is a choice from the map's catalog plus the bank's recordings;
   a playlist editor (add, remove, reorder, loop, gap) and a stream form (URL, name) where allowed. The channel is a
   choice for a stereo set. `Volume`, `Range` and `MinDistance` remain for ordinary emitters; a loudspeaker's range
   and level come from its model, and the editor says those fields are the model's.
4. **A stereo as one item with two speakers placed by hand.** "Place a stereo item" makes the root item, then asks
   for the left speaker's position and the right's, speaking each ("left speaker, 1.2 m from the left wall, 0.9 m
   up"), with the same move/nudge/turn keys. The pair is one row in the list; "move the item" moves both; "move the
   left speaker" moves one. The program is one for both; the channels are left and right.
5. **A room's ceiling set.** As section 4.12: choose a room, hear the count and spacing, accept or adjust; the set
   is one row, each speaker selectable; the set moves as one.
6. **Screen reader behavior.** One control per line; each row is a control with a stable id; the position is the
   same east/north/height speech as the rest of the editor (`WorldEditor.cs:321-354`); the typed-value dialog is
   the same `EditorValuePrompt`; a refusal is spoken and focus stays on the box (`EditorValuePrompt.cs`). There is
   no visual-only step: the ceiling grid can be accepted by count and spacing, the stereo's two speakers are two
   typed or walked positions, and the preview is a sound. A "listen from here" action plays the source through the
   normal path while you stand where you are, so a ceiling speaker is heard from below; it is not a separate
   mixer. Orca is the tested reader; NVDA is untried (`docs/WORLD_EDITOR.md:7-16`), so the new controls follow the
   same patterns and are tested with the existing dialog tests.
7. **What is per-instance and what is a model.** A source's program, speaker preset, channel, volume, range and
   min distance are per-instance settings in the overlay, like today's volume/range/min distance
   (`MapOverlay.cs:295-306`; `WorldEditor.Versions.cs:335-346`). Editing the prefab or the loudspeaker model
   changes every thing made from it, with the existing model-version warning. The Sound tab offers both: "this
   source" and "all of this kind". Prefabs and groups are not pinnable per map (`WorldEditor.Models.cs:371-379`),
   so a source's per-map look is the overlay; the program catalog is map-scoped and travels with the map. Every
   new field must go through `MapOverlay.Clone` and the overlay's format; the current clone already drops `Line`
   and the door gaps, so stage 11 repairs that path rather than adding a third omission (`MapOverlay.cs:333-343`).
8. **What it does not do.** It does not add a key on Control, Alt, Insert or the numpad. It does not make the
   editor a DAW: no waveform, no EQ curve, no per-sample editing. It does not let a map name a URL for a client to
   fetch; a stream is the server's relay. It does not hide a source behind a map name or a special case; the list
   is the world's own kinds and components.

The wire cost is small: `ProgramId`, `Channel` and `SourceGroup` appended to `SoundEmitterComponent`; a new
`TimeSync`, `MapPrograms`, stream-block and `MapSoundCatalog` message. The `WorldWireBytes` hash changes, so the
server and the Windows client ship together (section 6). The editor's messages are in Common and are hashed with
it; the client's dialog code is not.

### 4.14 The library boundary

Resonance takes the library as a submodule pinned to a tag, and its shop music is C3 (`todo.md:455-499`). The
parts that make its shop music work must be in the library; the parts that are open-fps's map, server and editor
must not.

| Part | Where | Why |
|---|---|---|
| `LoudspeakerSpec`, form-factor presets, `LoudspeakerChain` block processor, the enclosure/horn models | `OpenFPS.Sound` | Physical models are the library's; Resonance needs a ceiling speaker and the chain |
| `ProgramSpec`, `ProgramTimeline`, playlist math, `SharedPrograms` (generalised) | `OpenFPS.Sound`/`OpenFPS.Audio` | A host needs the same "one program, many speakers, world clock" rule |
| `ProgramFeed`, `ProgramRing`, `ProgramTap`, the byte-budgeted cache and refcounted release | `OpenFPS.Audio` | The shared stream and memory policy are the library's, not the game's |
| `AudioWorld` program API: `AddProgram`, `PlayProgram`, `StopProgram`, a feed source interface for bytes/streams | `OpenFPS.Audio` | The host interface (`docs/SOUND_LIBRARY_BOUNDARY.md:523-581`) grows these; open-fps and Resonance both use it |
| Map sound catalog, upload, transfer, per-map quota, server relay and URL allowlist | The game (`Common`, `Server`, `Client.Core`) | These are open-fps's map ownership and server policy; Resonance's own content pipeline is its own |
| `SoundEmitterComponent` fields, `MapManifest`/new messages, the editor's Sound tab, preview and set moves | The game (`Common`, `Server`, `Editor`, `Client.Core`) | Wire, permissions and screen-reader UI are the game's |
| `MapPrograms` catalog file and editor | The game | The library may accept a `ProgramSpec`; it does not own a map's list |
| Speaker presets as authored models | `OpenFPS.Models` (`loudspeaker` kind) | The model library already holds authored presets (`ModelLibrary.cs:61-62`, `:106`) |

The library boundary tests hold this: every new file goes in `LibraryBoundary/files.tsv`, and no library file may
reference a game type (`LibraryBoundaryTests.cs:16`). `docs/LIBRARY_CHANGES.md` gets a line for every change a
host must act on. `library/v0.4.0` is tagged once, at stage 13, when the program, feed, block chain, memory
policy, every form factor and the stream source interface are in (Cody, 2026-11-19, decision 13). The
host-facing API is small: create an audio world, feed it `ProgramSpec`s and source specs, hand it bytes or a
stream reader, and read the same `SourceState`s. The game's map transfer and editor stay outside.

Resonance's C3 asks for "speakers that play music, and a place for them in the editor". It does not need
open-fps's editor; it needs the library's program and ceiling speaker. Stage 6 gives it that, without the map
upload or the Sound tab. Streams and map content can follow.

### 4.15 Where the code argues against this shape

These are the places the survey found the code pulling against the handoff's proposal, and what the plan does
about each:

1. **There is no `Components.Loudspeaker`.** It is a string field on `SoundEmitterComponent` (`Components.cs:340`).
   The plan keeps that field as the speaker model id and adds the program fields beside it; it does not invent a
   second source component.
2. **A loudspeaker is a whole recording rendered once, not a live chain.** `LoudspeakerVoices` decodes the whole
   program and registers a synthesised sound (`LoudspeakerVoices.cs:65-101`); `LoudspeakerChain.Render` takes a
   whole array (`:65-91`). The plan adds a block processor and a feed, and keeps the whole render for short
   announcements.
3. **The chain is mono and horn-shaped.** `TryDecodeMono` downmixes (`AudioEngineFacade.cs:670-685`), and
   `Acoustic.Step` always applies the horn high-pass (`LoudspeakerChain.cs:312-313`, `:343-345`). The plan adds
   channels and an enclosure path; a Baffled ceiling speaker cannot be made by setting `Mount` alone.
4. **The spec hash is in the render key.** `KeyFor` hashes the whole spec including `Name`
   (`LoudspeakerVoices.cs:53-63`). The plan separates the stable source identity from the cached render key; a
   model edit rebuilds the feed, it does not rename the source.
5. **`SharedPrograms` knows only a recording plus a repeat.** It has no start time, playlist, stream, channel or
   late-join seek beyond `Join` (`:104-176`). The plan generalises it to a program timeline.
6. **A loop starts at its phase, so a song starts in its middle.** `todo.md:481`; `Phase` (`:128-136`). The plan
   keeps phase for a loop and adds "once from the top" for a song.
7. **Only `Single` with a repeat, or `LoopOne`, is scheduled.** `AudioWorld.cs:3430`; `RunsOnItsOwn` excludes a
   non-repeating `Single` (`Components.cs:302-311`). The plan makes a program source run by its program, not by
   that mode rule.
8. **A loudspeaker cannot be a synth, granular or one-off.** `PrefabValidator.cs:242-255`; `AudioWorld.cs:3291`
   only handles `!IsGranular`; `PlacedSound.Fill` has no `Loudspeaker` (`AudioWorld.Hosted.cs:89-101`). The plan
   keeps synth-through-speaker for a later stage and adds a program path for the rest.
9. **A failed render is permanent for the session.** `_failed` blocks the key (`LoudspeakerVoices.cs:45`, `:96`).
   A map asset that arrives after the first attempt would stay silent. The plan's feed has a retry/loading state.
10. **Nothing is ever released.** `_ready` has no eviction, and `LeaveWorld` does not clear it
    (`LoudspeakerVoices.cs:21`; `AudioWorld.cs:488-506`). The plan's refcount and cache replace that.
11. **Voice chat bypasses `SourceSpec` and speakers.** `UpdateTalkers` builds a synth emitter with fixed keys
    (`AudioWorld.cs:3542-3620`); there is no chain between `TalkerStream` and a voice. The plan adds one branch for
    a megaphone; the rest of the talker path is unchanged.
12. **The world clock is system UTC, not a synced clock.** `Wind.cs:186`; no offset is measured. The plan adds the
    offset before programs rely on it.
13. **No map sound upload or transfer exists.** The only binary transfer is meshes (`Messages.cs:909-943`); no
    client-to-server upload exists (`Messages.cs:10-60`). The plan adds a hash-addressed store and a chunked
    upload.
14. **The editor cannot author a source.** It exposes only volume/range/min distance/model per instance
    (`EntitySettings.cs:106-126`); `Loudspeaker` is a free-text prefab field; prefabs and groups are not pinnable
    (`WorldEditor.Models.cs:371-379`). The plan adds a Sound tab, choices and overlay settings.
15. **Rooms have ceiling data but no editor path.** `RoomCells.TryAir`/`FloorOf` exist (`RoomCells.cs:31-59`), but
    `EntitySettings` only exposes `Indoor` and no command calls `TryAir`. The plan adds the server query and the
    room-set tool.
16. **The wire is positional and append-only.** `SoundEmitterComponent` is serialised positionally
    (`Components.cs:274`); `WorldWireBytesTests` pins the bytes. The plan appends three fields and a few new
    messages; the hash changes, so the server and Windows client deploy together.

---

## 5. Stages

### 5.1 Rules for every stage

- One stage per handoff/merge. Each stage is small enough for one working session on one machine.
- Before and after: the guards of section 3.8, filtered runs only, through `tools/test-local.sh`; the replays named
  one by one; the physics replays again with `-e DOTNET_PROCESSOR_COUNT=4`.
- A stage that changes a stored stream, a render fingerprint, the wire hash or the door fingerprint says so in its
  commit. The wire hash change means server and Windows client deploy together; a door fingerprint change means the
  door renders are made again. This design changes the wire hash at stages 1, 5, 8 and 10 (a `TimeSync` message,
  the three source fields, the stream block and the map content messages); stage 7 adds no field beyond stage 5's.
  It does not change the door fingerprint.
- No accepted sound is respecified. The PA horn, megaphone, shouted megaphone and every approved render keep their
  values. A stage that cannot prove the same sound on the short path is not finished.
- Nothing heavy on `PlacementThread`; every decoder, chain and render runs ahead or off the mixer.

### 5.2 The stages

The sizes are estimates, as in the other plans. A session is one working session of an agent.

| Stage | What | Sessions | Main risk |
|---|---|---:|---|
| 0 | Guards and a render baseline | 1 | A loudspeaker render is not deterministic across runs |
| 1 | The program model and timeline | 1-2 | Playlist and late-join arithmetic is subtly wrong |
| 2 | The speaker chain in blocks | 2-3 | The approved distortion moves a sample |
| 3 | The shared feed and the ring | 2-3 | The mixer callback does work; a voice reads the wrong position |
| 4 | Memory, refcount and release | 1-2 | A feed is released under a voice or kept for ever |
| 5 | Recordings and playlists in step | 1-2 | Clock skew; a late joiner joins the wrong moment |
| 6 | The ceiling speaker, the room set query and the C3 tag | 1.5-2 | A box is modelled as a horn; the room set is in a wall |
| 7 | The stereo item | 2-3 | Two speakers do not behave as one item |
| 8 | Streams | 3-5 | HTTPS/relay security; drift; a stream stalls |
| 9 | The megaphone and voice chat | 2-3 | Feedback, double processing, the own voice |
| 10 | Map sound content | 3-4 | Upload security; quota; cache versioning |
| 11 | The editor's Sound section | 2-3 | Screen-reader access; per-instance vs model |
| 12 | The remaining form factors | 2-3 | A two-way box is faked with an EQ |
| 13 | The second library tag (form factors and streams) | 0.5 | A host acts on a change after the tag |

Total about 24 to 35 sessions. The order is chosen so the approved sounds are protected first (0-3), memory is
honest before many speakers exist (4), the shared clock is fixed before recordings depend on it (5), and the
editor comes after the sources it edits (11).

**Stage 0: guards and a render baseline (1 session).**
- Add `LoudspeakerRenderBaselineTests`: a SHA-256 of the PA horn's, the megaphone's and a Baffled test spec's
  whole renders, so stage 2 can prove the block path makes the same samples. The render is expected to be
  deterministic; if it is not, the test names the non-determinism before the refactor.
- Add `ProgramMathTests`: `Phase`, `Firing`, `Join`, a playlist's track boundary, a late joiner before, inside and
  after a program, and a loop's wrap, all on a stepped clock.
- Keep `SharedProgramTests` unchanged as the current-behavior guard.
- No wire, no sound, no render change. Runs first.

**Stage 1: the program model and timeline (1-2 sessions).**
- Add `ProgramSpec`, `ProgramKind`, `ProgramTimeline`, `Playlist` in `OpenFPS.Sound`/`OpenFPS.Audio`; move the
  `SharedPrograms` math onto the timeline without changing the PA's behavior.
- Add the server clock-offset handshake: a small `TimeSync` message with a round trip, kept behind the library's
  clock, so the corrected world time is available to programs.
- Tests: `ProgramMathTests`, `ProgramClockTests` (two stepped clocks with an offset), `SharedProgramTests`
  unchanged. The new `TimeSync` message changes the wire hash at this stage; server and Windows client deploy
  together.

**Stage 2: the speaker chain in blocks (2-3 sessions).**
- Split `LoudspeakerChain` into a stateful `Chain`/`Acoustic` block processor and keep `Render` as a wrapper. Add a
  stateful resampler so a 44.1 kHz source can be fed in blocks without a whole pass. Add the enclosure kinds:
  `Horn`, `Baffled`, `SealedBox`, `PortedBox`, `OpenBaffle`, with the box's low corner and port tuning; a box does
  not get the horn high-pass or the mouth reflection.
- Tests: `LoudspeakerBlockTests` bit-identical on the short path; `LoudspeakerTests` unchanged; a new
  `CeilingSpeakerTests` for the 95 Hz corner and the nothing-behind pattern. The approved PA and megaphone must not
  move a sample on the whole path.
- Runs beside stage 1; the files are `LoudspeakerChain.cs`, a new `LoudspeakerProcessor.cs` and the resampler,
  against stage 1's `ProgramSpec`/timeline files.

**Stage 3: the shared feed and the ring (2-3 sessions).**
- Add `ProgramFeed` (decode via FMOD `OPENONLY` + `readData`/`seekData` for a file, or a stream reader), the
  `ProgramRing` (2 s, mixer rate), the `ProgramTap` DSP, and a feed registry keyed by program/model/channel.
- Teach `LoudspeakerVoices`/`AudioWorld` to use a feed for a long program and the whole render for a short one. The
  speaker's voice reads the ring at its own flight delay; the existing `SpatialEmitter` path is unchanged.
- Tests: `ProgramFeedTests` (ring position, flight, join, underrun), `SharedProgramTests` extended (a long
  recording at two speakers, the same samples at the same clock, a late joiner), `LoudspeakerTests` unchanged,
  `EmitterStreamReplay` regenerated in the stage's commit (the voice gains a feed key and a start position).
- Depends on 1 and 2.

**Stage 4: memory, refcount and release (1-2 sessions).**
- Add the 64 MiB LRU cache for short renders, the refcounted feed release with a 5 s grace, release on `LeaveWorld`
  and on a program change, and the logs (bytes held, feeds live, evictions).
- Tests: `ProgramMemoryTests` (12 speakers share one feed; 5 feeds stay under the cap; a feed is released when no
  speaker is in earshot; a playing feed is not evicted; a 3 s announcement is 576,000 B and the cache holds the
  budget's worth), a measurement log as the guard.
- Depends on 3; do not run beside 3.

**Stage 5: recordings and playlists in step (1-2 sessions).**
- Add `ProgramId`, `Channel`, `SourceGroup` to `SoundEmitterComponent` (append-only), the map program catalog
  message, and the editor's ability to choose a program later (stage 11). Play once from the top, loops at phase,
  playlists, late joiners and the clock offset are used by `AudioWorld` and the feed.
- Tests: `PlaylistTests`, `ProgramClockTests` with two clients and a clock offset, `SharedProgramTests` extended,
  `WorldWireBytesTests` (new bytes), `MapScopedStateTests` (a program is per map).
- Wire hash changes; server and Windows client deploy together. Can run beside 6; not beside 3/4.

**Stage 6: the ceiling speaker and the room set query (1-2 sessions).**
- Add the `ceiling_8` preset from the Bogen CSD2X2 datasheet (8-inch cone, 4 W, 94 dB 1 W/1 m, 95 Hz-20 kHz,
  100° at 2 kHz, sealed back can) and the box path that goes with it; a `RoomSpeakers` server query that returns
  the ceiling plane, floor and a proposed grid from the Bogen/Viking rule, and a second mode from the coverage
  angle for speech.
- Tests: `CeilingSpeakerTests` (95 Hz corner, directivity, nothing behind), `RoomSpeakerGridTests` (a 3 m ceiling
  gives 6 m spacing and 3 m from the wall; a 6 m ceiling gives 12 m; a room too small for a grid gives one
  speaker; a beam's cell is skipped; the count and positions are spoken). No wire change unless the query is a new
  server command; it is a command, not a message.
- `docs/LIBRARY_CHANGES.md` lines for the program, feed, block chain, memory policy and `ceiling_8`, but no tag:
  the library is tagged once, at stage 13 (Cody, 2026-11-19, decision 13).
- Can run beside 5.

**Stage 7: the stereo item (2-3 sessions).**
- Make a stereo a composite root with `ItemComponent`/`HeldComponent` when carried, two child sources with
  `Channel` 0 and 1, and a `SourceGroup` naming the pair; no new component. Teach the pick-up/drop and the
  editor's "place a stereo" to use it. A stereo source set is one row in the Sound list.
- Tests: `StereoItemTests` (one item, two parts, held and dropped as one; left and right channels at the right
  speakers; the two channels are two feeds and chains; a mono program on the pair plays the sum on both),
  `WorldEditorPhase2Tests`/`WorldEditor` tests for the pair. The plan uses the root's `Composite`/`Item` and the
  group tag, so no new wire field beyond stage 5.
- Depends on 5; can run beside 6.

**Stage 8: streams (3-5 sessions).**
- Server: `HttpClient` fetch with the allowlist, address checks, timeouts, size/duration caps, retry, one fetch per
  program; relay `ProgramStreamBlock` messages with the world time and sequence; stop when no source plays it.
- Client: a `StreamFeed` source that feeds FMOD a virtual file or a proved netstream, the feed/chains, the 1.0 s
  delay, the live-edge join and the stall/skip behavior; a spoken "the stream stopped" to the map's owner and the
  editor's state.
- Tests: `StreamProgramTests` (two clients, one program, skew under 50 ms; a late joiner starts at the live edge;
  a stall does not replay a block; a 128 kbit/s stream at 20 listeners is 2.56 Mbit/s in the log),
  `ServerHardeningTests` (a blocked URL, a redirect to a private address, a slow origin, an oversized body),
  `ProgramFeedTests` extended. Wire hash changes (new message); server and client deploy together.
- Depends on 3, 4, 5.

**Stage 9: the megaphone and voice chat (2-3 sessions).**
- Add the live program branch: the talker's stream through the megaphone chain, the item/mount offsets, the
  directivity, the own-voice local chain, the voice-key behavior when the item is in hand.
- Tests: `MegaphoneTests` (the talker's voice at the horn mouth; the same Opus stream on the wire; a quiet and a
  shouted talker both clip like the megaphone; the own voice is heard through the chain, not dry; the cost is one
  chain per talker), `VoiceChatTests` unchanged, `OwnVoiceTests` extended, `VoiceIdBand`/`VoiceStop` unchanged.
- Keep 9 and 10 in sequence: 9 after 8, 10 after 9. Both add to `Messages.cs` and touch `AudioWorld`, and 10's
  upload is the larger new surface.

**Stage 10: map sound content (3-4 sessions).**
- Add the `MapSoundCatalog`, the hash-addressed store, the chunked upload in the editor/server, the client fetch
  and cache, the size/format limits, and the playback by file path. A map asset is played as a recording program
  with `map:<mapId>:<hash>`; the bank path is unchanged.
- Tests: `MapSoundContentTests` (upload, hash mismatch refused, quota refused, a map copy keeps its assets, a
  changed asset gets a new hash, a missing asset is silent and logged, a file over 32 MiB is refused and one at the
  limit is accepted), `WorldWireBytes` and `ServerHardeningTests` (the new messages, the upload limits),
  `MapScopedState` (assets per map).
- Wire hash changes; server and client deploy together. Depends on 5; can run beside 12.

**Stage 11: the editor's Sound section (2-3 sessions).**
- Add the fifth tab to the server and client, the source list, place-by-mount actions, the program/speaker choices,
  the stereo and ceiling-set flows, preview and "listen from here", and the per-instance overlay settings.
- Tests: `EditorSoundTests` (the list speaks the room's ceiling set and the nearest sources; place fixed/on a
  thing/carried; a stereo's two positions; a ceiling set's count and spacing; a program choice; a preview only to
  the placer; a source refused on a synth), `EditorDialogTests` (tab order, one control per line, focus, spoken
  refusals), `EditorValueDialogTests`, `WorldEditor*Tests` (permissions, undo, overlay reload), `MapScopedState`.
- Depends on 5, 6, 7 and 10.

**Stage 12: the remaining form factors (2-3 sessions).**
- Add the two-way box (crossover, tweeter) and the presets in section 4.3: bookshelf, floor-standing, radio, phone,
  car stereo, TV, and the FAP62T ported ceiling. Each with its datasheet in the code comment.
- Tests: `LoudspeakerTests` for each preset's sensitivity, band, directivity and box corner; a listening pass by
  Cody for the new form factors. No wire change. Can run beside 10/11 if it stays in `OpenFPS.Sound` and the
  model table; it may touch `ModelLibrary`, so run it after any stage that changes the model kind list.

**Stage 13: the library tag (0.5 session).**
- `docs/LIBRARY_CHANGES.md`: the remaining form factors and the stream source interface; tag `library/v0.4.0`
  with the whole plan's library part (Cody, 2026-11-19, decision 13); Resonance's submodule pins it.
- Tests: the library boundary and engine packages; the library's own tests; no game behavior. After stage 12 and
  stage 8, before or beside the game's editor.

### 5.3 What can run beside what

| Can run together | Why |
|---|---|
| Stage 1 and stage 2 | Different files: the program/timeline in Sound/Audio, the chain in `LoudspeakerChain.cs` and a new processor |
| Stage 5 and stage 6 | Program fields and the clock in Audio/Common, the ceiling preset and room query in Sound/Server; no shared file |
| Stage 6 and stage 7 | The ceiling preset/query against the stereo item's Common/Editor work; the stereo needs the stage 5 fields, not the ceiling |
| Stage 9 and stage 12 | The voice chain against new Sound presets; no shared file if stage 12 stays in `Loudspeakers.cs`/`ModelLibrary` |
| Stage 10 and stage 12 | Map content against form factors; no shared file |
| Stage 1 and stage 12 | The program model against presets; both in Sound but different files |

| Must not run together | Shared files |
|---|---|
| Stage 3 and stage 4 | `ProgramFeed`, `ProgramRing`, `LoudspeakerVoices`, `AudioWorld` |
| Stage 3 and stage 5 | `AudioWorld`, `LoudspeakerVoices`, the program timeline |
| Stage 5 and stage 7 | `Components.cs`, `WorldWireBytes`, the wire hash |
| Stage 8 and stage 9 | `AudioWorld`, `ProgramFeed`, `Messages.cs` |
| Stage 9 and stage 10 | `Messages.cs` (new messages) and `AudioWorld` (program branch) |
| Stage 10 and stage 11 | `Messages.cs`, `MapManifest`, `Common`, the editor's model |
| Stage 2 and any change to the approved speaker chain | `LoudspeakerChain.cs` (the approved short path) |
| Anything that appends to `SoundEmitterComponent` and anything else | `Components.cs`; the wire hash changes, server and client ship together |

### 5.4 How it fits with the other plans

- **The sound library (docs/SOUND_LIBRARY_BOUNDARY.md).** Stages 0 to 8 are done and the library is at
  `library/v0.3.0` (`todo.md:29-33`). This plan is a new library change: stages 1-4 and 6 give the library the
  program, the feed, the ceiling speaker and the memory policy, stage 12 the remaining form factors, and stage 13
  tags `library/v0.4.0` with all of it and the streams source interface (Cody, 2026-11-19). The library boundary is
  enforced by `LibraryBoundaryTests`; the new files join its list.
- **Engine packages (docs/ENGINE_PACKAGES.md).** The audio packages are already in their layers; the speaker
  presets can be authored through `OpenFPS.Models` (`loudspeaker` kind). Stage 12 touches the model library, so it
  follows any engine-packages work that changes that list (stage 6 of that plan is done; stages 9 and 10 are
  open and do not touch the audio model).
- **Physics (docs/PHYSICS_BOUNDARY.md).** No contact with the body, vehicle or air laws. A stereo item and a
  carried megaphone use the existing `ParentComponent` and item physics; the item's mass and shape are already
  there.
- **Geometry (docs/GEOMETRY.md).** The ceiling tool uses `RoomCells.TryAir`/`FloorOf`, which exist.
- **C2, a body's sounds move with the body.** If its branch is merged, stage 9 reuses its body offsets; if not,
  stage 9 adds the local mouth/hand offsets. C2 and stage 1/2 can run beside each other; stage 9 follows C2 or adds
  the same offsets.
- **The order in todo.md.** C3 waits for its place. This plan recommends stage 0 and 1 after the current player's
  units work, stage 2 beside them, and the rest as section 5.3 allows. The first audible change is stage 3/5 (a
  song from the top on a test source); the first new form factor Cody hears is stage 6's ceiling speaker.

---

## 6. Risks

- **The approved sounds.** The PA horn, megaphone and shouted megaphone were approved by ear on 2026-10-10
  (`todo.md:542-544`). The block path must reproduce them sample for sample on the short path; the loudspeaker
  render is not in the render fingerprint today (`RenderFingerprintTests.cs`), so the new block test is the guard.
- **The wire.** Appending to `SoundEmitterComponent` and adding map messages changes `WireContract.Hash`; an old
  client and a new server refuse each other at login. The server and the Windows client ship together. The door
  fingerprint does not change in this plan, so no door renders are remade.
- **Clock skew.** The current world clock is each machine's UTC. Programs and relayed streams need the corrected
  offset; without it, "in step" is a hope. This is a prerequisite, not a detail.
- **CPU.** A 4× chain is about 12 % of a core; five different programs in earshot can approach a core before
  decoding. The 2× music mode and the feed cap are the relief; both need a measurement and a listening pass.
- **Memory.** The design removes the 160 MB of kept music, but a map can still ask for 60 voices, a stream per
  shop and many wall copies. The budgets and the release rule keep it bounded; a missed release is a leak that the
  logs and a test must catch.
- **Untrusted content.** A map owner's audio and URL are untrusted. The upload is hash-checked and format-capped;
  the server is the only URL fetcher; the client never opens a map's URL. FMOD still decodes the file, so a
  malformed file is a decoder risk; the worker catches failures and the client does not crash.
- **A stream going down.** The relay makes the failure shared and visible; the client stops and resumes at the live
  edge. A map that depends on a stream should still sound like a map with a radio that is off.
- **The editor's scope.** The Sound section is large: list, mount, program, speaker, stereo, ceiling set, preview.
  It must stay a source editor, not a DAW, and it must be usable with Orca and NVDA. The staged split (stage 11
  after the sources work) keeps it from blocking the library.
- **Map quotas and abuse.** 256 MiB per map and an upload path are a new hosting burden. The owner/staff check, the
  quota, the hash and the atomic store are the minimum; a public server should also have a disk budget.
- **FMOD's streams.** The wrapper binds them, but the code has never used them. HTTPS is reported broken in 2.03;
  `readData` on a live URL and a virtual file need a spike in stage 8 before the relay is committed. If the spike
  fails, the fallback is FMOD's netstream over HTTP from the server's local relay, or a small managed decoder for
  one format, not a rewrite of the design.
- **Model depth.** A ceiling speaker in a sealed box is not a horn; the chain must know the difference. A two-way
  bookshelf is not a single driver; the model must grow before the preset is made. Faking either with an EQ would
  break the "sound falls out of physics" rule.

---

## 7. Decisions for Cody

Each is a short question with a recommendation. The recommendations are the plan's; none is built.

Decided (Cody, 2026-11-19): every recommendation below is taken but 13. Streams are relayed by the server (1);
owners upload from the editor (2); WAV, OGG, MP3 and FLAC at the recommended limits (3); the installer's spacing
rule with a speech option (4); the ceiling speaker first and the two-way box before any home speaker (5);
programs start on the world clock (6); a stereo is one item (7); the voice key while the megaphone is held (8);
shaped on each listener (9); 2 s rings and 64 MiB (10); a 1.0 s relay delay (11); the server's clock first (12);
"listen from here" (14). For 13 Cody chose the alternative: no tag until the whole plan's library part is built,
then one, `library/v0.4.0` at stage 13; Resonance's shop music waits for it.

1. **Streams: server relay or each client fetching?** Recommended: the server fetches once, stamps each block with
   the world clock and relays it, with a 1.0 s delay; clients play at the stamp plus that delay. It costs server
   bandwidth (128 kbit/s × listeners) and puts one security boundary at the server, but all listeners are in step
   and no client opens a map's URL. Alternative: each client fetches, cheaper for the server but drift, no shared
   moment, and every client on the open internet.
2. **How does a map owner upload sound?** Recommended: in-game chunked upload from the editor, owner or staff,
   hash-checked, 256 MiB per map, with a server-side folder as the operator's fallback. Alternative: only the
   server folder, which excludes remote owners.
3. **Which formats and limits?** Recommended: WAV, OGG, MP3 and FLAC; 32 MiB a file, two hours, 256 MiB and 2,000
   files a map. Alternative: WAV and OGG only, a smaller decoder surface but fewer files an owner already has.
4. **Ceiling spacing.** Recommended: the Bogen/Viking installer rule as the default (spacing twice the ceiling
   height, first row one ceiling height from the walls) and a "speech" option that tightens to minimum overlap
   from the preset's coverage angle. Alternative: always use the coverage angle; more exact, needs a datasheet
   angle for every preset and a listening height.
5. **How deep is the speaker model?** Recommended: fix the box/horn distinction and make `ceiling_8` first; add
   the two-way crossover and tweeter before any bookshelf, floor-standing, TV or car-stereo preset. Alternative:
   single-driver presets for every form factor now; faster, but a lie about a two-way box.
6. **When does a recording start?** Recommended: on the world clock, at a time the editor sets, with "now" as the
   default, "once from the top" and "loop at its phase" as the two modes; late joiners seek. Alternative: start at
   each listener's first hearing; simple, but two players in one shop hear different words.
7. **Is a stereo one item or two linked sources?** Recommended: one item root with two speaker parts and a channel
   each, carried and placed as one. Alternative: two separate sources in a group; the current group rule places
   separate things, so the pair would not be one item.
8. **How is the megaphone held?** Recommended: voice key while the megaphone is in hand, no extra key, no raise
   animation in the first stage; the mouth offset is authored, and a holstered megaphone is silent. Alternative: a
   separate raise/lower control, more like a weapon, more code and keys.
9. **Where is the megaphone's sound shaped?** Recommended: on each listener, from the unchanged Opus stream, so
   distance, direction and occlusion are per listener; the carrier's own voice is shaped locally. Alternative: the
   sender shapes once; cheaper, but every listener gets the same off-axis sound and the own voice is not the same.
10. **Memory budget.** Recommended: 2 s rings, a 64 MiB short-render cache, release after 5 s with no speaker in
    earshot. Alternative: 4 s rings and 128 MiB for slower machines and more streams; measure the underruns and the
    memory first.
11. **Stream latency and skew.** Recommended: 1.0 s relay delay, listeners within 50 ms after the clock handshake;
    a stall resumes at the live edge and says so. Alternative: 2 s for a lossy link; more stable, later.
12. **The clock.** Recommended: add the server time offset (round trip, refreshed) before programs depend on it.
    Alternative: keep system UTC, which the PA line already assumes and which can be seconds wrong between players.
13. **What does the library get, and when?** Recommended: the program, feed, block chain, memory policy and
    ceiling preset in `library/v0.4.0` at stage 6 for Resonance's C3; the remaining form factors and the stream
    source interface in `v0.4.1` at stage 13; map upload, the server relay and the Sound tab stay in the game and
    follow. Alternative: wait for the whole plan before tagging; Resonance's shop music waits too.
14. **Auditioning a source.** Recommended: "listen from here" through the normal voice path at the source's
    position, plus the existing 6 s preview; no separate mixer. Alternative: a lab-only audition; fewer in-game
    paths but the editor cannot check a ceiling set by ear.

---

## 8. What was not measured

- No code was written, built or run; the session counts and CPU numbers are estimates, except the render times
  quoted from `changes.md` and the byte counts computed from rates and lengths.
- The block chain's exact overhead was not measured; the 2.58 ms per 1024-frame block is the whole-render time
  divided by the program's length, not a profile of the block processor.
- FMOD's `readData` on a live URL, its virtual-file callbacks and its HTTPS netstream were not exercised here; the
  stage 8 spike must prove them. The FMOD forum report about HTTPS is a report, not a test on this machine.
- The 1.0 s relay delay and the 50 ms listener skew are design targets, not measured; the network path and the
  clock handshake must be measured on the server and a client.
- The map upload, the quota, the cache eviction and the per-map versioning are not built; their numbers are
  policy.
- The Bogen/Viking spacing is a rule of thumb, not a measurement of a room; the speech mode's coverage formula is
  the same. The editor's room set will be checked by walking it (`StandingSpots`/`AudioLab --walk-pair`), not by a
  measurement of intelligibility.
- The ceiling and form-factor datasheets are cited, but only the PA horn and megaphone models have been measured
  against their datasheets in `LoudspeakerTests`; the new presets need the same tests.
- Clock skew between players was not measured on real machines; only the code path was read.
- The stream's bandwidth, the number of simultaneous megaphones and the five-shop CPU were not measured on the
  target machine; the numbers are arithmetic.
- The map owner's upload path and its security have no code to read; the design follows the mesh asset path and
  the server's existing limits, not an existing upload implementation.
