# The sound library boundary

A read-only survey of what it takes to turn open-fps's sound engine, acoustics and geometry into a
library that open-fps and Resonance both reference. Step 1 of
`inbox/resonance-sharing-2026-10-06/README.txt`. No engine code was changed.

- Surveyed at main `26d531a2` (the geometry stage 1 merge), 2026-10-06.
- Every number below comes from `tools/sound_boundary/run.sh`. Run it again after any move; it
  rewrites the tables into `/tmp/openfps-wt-survey/out/tables.md` and every crossing line into
  `crossings.tsv`.
- The rest of the engine's packages, beyond this library and the physics, are surveyed in
  docs/ENGINE_PACKAGES.md; its accessibility stage reads the world input of stage 6 here.

Where it stands (2026-10-17): stages 0 to 7 built (2026-10-07 to 17, sections 13 to 20), and the namespace rename
(decision 6, section 21), the engine packages under the library included (21.1), and stage 8 (section 22): the
first version, tag `library/v0.1.0`, with docs/LIBRARY_CHANGES.md. Every stage of this plan is built.

## Contents

1. Summary
2. Method
3. The boundary
4. Global state
5. Files, paths and environment
6. The projects
7. The host interface
8. The migration, stage by stage
9. Enforcement
10. Risks
11. Decisions for Cody
12. Appendices: every type by file, every crossing line, every static, every file read
13. Stage 0 as built: the guards, and how to regenerate them
14. Stage 1 as built: OpenFPS.Native
15. Stage 2 as built: OpenFPS.Geometry
16. Stage 3 as built: OpenFPS.Sound and the first half of OpenFPS.Acoustics
17. Stage 4 as built: rooms and openings as values
18. Stage 5 as built: the traced places and the weather per world (18.1-18.5), the clock (18.6), the world
    time (18.7), the air, the mixer's rate, the hearing, the mix and the lab (18.8)
19. Stage 6 as built: the world input (19.1-19.6), `OpenFPS.Audio` and the world's options and paths (19.7-19.13)
20. Stage 7 as built: `ClientAudioSystem` split into `AudioWorld` and its host, the one-off sounds and the birds
21. The namespace rename as built (decision 6); the engine packages and the lab's spikes (21.1)
22. Stage 8 as built: the first version
23. The perception query, designed for v0.4.0 (built in the living world's stage 2)

---

## 1. Summary

- 733 types are in scope: every type declared in a sound, acoustics or geometry file, or referenced
  from one. 672 go to the library (a), 27 are values both sides need (c), 34 are host-side (b).
- The library would be about 90,000 lines: Sound 48k, Audio 24k, Native 7.8k, Acoustics 6.1k,
  Geometry 3.0k. Resonance's copy is 49k lines of it.
- 600 references cross from would-be library code into host types, from 26 files. They fall into
  four kinds:
  - 394 read the world through `WorldSnapshot`, `EntitySnapshot`, `EntityDefinition` and the entity
    components (10 files). Fix: a world input the host fills.
  - 123 use `RegionComponent` and `PortalComponent` as the library's rooms and openings (8 files).
    Fix: library `Room` and `Opening` values.
  - 27 call back into open-fps classes (`WorldAudioPlayer`, `SpatialService`, `NamedPlaces`).
  - 56 are small: a speech level, gravity and walking speed, the default road surface, a tyre
    encoding, the voice codec (11 files).
- The note counted four engine files that reach into the network or session. Counting the snapshot
  types too (they live in `OpenFPS.Common`, not in `Networking`), it is ten: `AsyncAcousticWorker`,
  `SpatialAcoustics`, `OpeningGraph`, `CabinWalls`, `VehicleShadow`, `EngineReflections`,
  `SteamAudioScene`, `EarlyCopies`, `FmodAudioProvider`, `TalkerVoice`.
- Most of the library can move with small edits. After ten small fixes and three type moves inside
  the library, 72,000 of the 90,000 lines have no path to a host type: all of Geometry, Sound and
  Native, half of Acoustics and 9,400 lines of Audio. What is left is the rooms and openings (3,000
  lines) and the acoustic worker, the FMOD provider and the Steam Audio scene chain (15,000 lines).
- `ClientAudioSystem` is not a thin adapter. 67 of its 295 members read snapshots, and those 67
  span 2,480 of its 3,085 lines of members: the big methods (`Update`, `ProcessAudioEmitter`,
  `ChooseLiveEngines`, `ChooseLiveMachines`, `UpdateTalkers`) mix the world reads with the audio
  decisions. Splitting it is a refactor, and the most expensive step.
- 311 statics in the library can change at run time. 48 are written from outside their own type
  (settings, levers, world state) and 66 are reassigned by their own type (registries, the traced
  reverb set, counters). The rest are caches, tables filled once and per-thread scratch. The test
  assembly already runs serially because of them (`OpenFPS.Tests/AssemblyInfo.cs`).
- `AudioClock.Now` is read 47 times in 13 files, 15 of them in the library.
- The library reads `ASSETS/SOUNDS` from the base directory in three places, model and machine JSON
  from directories relative to the working directory, a door render cache from the user's
  application data, and 37 environment variables in 16 files.
- Proposed: five projects (Geometry, Acoustics, Sound, Native, Audio), a host interface built from
  what `IAudioProvider` and `SpatialEmitter` already are, and nine stages. Estimate: 17 to 24
  sessions, every stage guarded by the tests, a render fingerprint and a recorded emitter stream.

---

## 2. Method

`tools/sound_boundary/Program.cs` is a Roslyn reader. It parses every `.cs` file of the seven
projects, binds them against the .NET runtime and the cached NuGet packages, and writes:

- `types.tsv`: every top-level type, its file, line span and namespace;
- `edges.tsv`: every reference from one repository type to another, with file, line and the member
  it sits in (a type name, a member access, a constructor call, an extension call, a target-typed
  `new()`);
- `members.tsv`: every method, property and field with its line span;
- `statics.tsv` and `static_refs.tsv`: every static field or property whose value or contents can
  change, and every read, write or mutating call on it;
- `assets.tsv`: every use of `File`, `Directory`, `FileStream`, the base directory, the folder
  paths, the environment, manifest resources, FMOD's sound loading and Steam Audio's HRTF.

`tools/sound_boundary/classify.py` holds the sorting rules in one place (a file rule, then type
exceptions) and writes the tables. A type no rule matches is reported as UNSORTED; there are none.

Binding: `OpenFPS.Common` and `OpenFPS.Client.Core` bind with no errors. The Server, Client,
AudioLab and Tests projects have errors only where a package or WinForms is missing (xunit's
`Assert`, `System.Windows.Forms`), which does not affect references to repository types. The
MemoryPack source generator is not run; it adds no references between repository types.

What the reader cannot see: references by string (sound ids, reflection, JSON type names), and
behaviour reached through delegates handed in from elsewhere. "Lines" in the tables are the spans
of type declarations, comments included; a partial type counts all its parts.

---

## 3. The boundary

### 3.1 Groups and how they were decided

- **a, library**: everything under `OpenFPS.Client.Core/AudioEngine`, `FmodNative`, the native
  library finder and thread priority helper, `NearDrops`, `RainField` (with `RainSurvey`), and the
  Common files that are sound models, presets, the ear, weather sound, nature, vehicles as sound
  sources, materials, rooms, openings, reflections and geometry. Each goes to one of five projects
  (section 6).
- **b, host**: the network (`Messages`, `StatePacking`, `JsonConverters`, `WorldAudioEvent`), the
  entity model (`Components`), the snapshots, the session, input, player movement, traffic driving
  (`LineFollower`, `RaceLine`, `LaneRoutes`, `LaneGuide`), roads as map data, the scope, beacons,
  open-fps's recorded speech lines, and open-fps's adapters. Four integration types are host-side
  but split: `ClientAudioSystem`, `WorldAudioPlayer`, `SpatialService` and `BirdLife` each hold
  library logic that moves out (section 7.6). `EntityGeometry` (moved by geometry stage 2 to its own file, `OpenFPS.Common/EntityGeometry.cs`) is the
  adapter half of the new geometry.
- **c, a value both need**: it lives in the library and the host builds it, stores it or sends it:
  `WheelState`, `TransientSound`, `SoundCharacter`, `PlaybackMode`, `WeatherType`, `ColliderShape`,
  `TileKey`, `Precipitation`, `WindAir`, `LightningStrike`, `DoorKind`, the weapon numbers,
  `RoadWater`, `SpatialEmitter` and `AcousticPathData`.

Choices that could go either way, and why they went this way:

- Vehicle physics (`WheelDynamics`, `TyreFriction`, `Chassis`, `RunningGear`, `VehicleBody`) is
  library. The server simulates with it and the sound is made from it; Resonance put the same files
  in `Resonance.Audio/Vehicles`.
- Traffic driving is host. Resonance keeps its `LineFollower` in its game too.
- Door, glass, bullet, ricochet, weapon handling and footstep models are library: they are physical
  models with no host reads. `AdminGun`, `TeleporterSounds` and `HandOverSounds` are open-fps's own
  designed sounds; they have no host reads either, so they sit in the library for now (decision 3).
- `Speech` is host: it is open-fps's recorded lines. `Loudness` reads two of its constants (a
  crossing to fix, not a reason to move speech).
- `RainSurvey` is library: it reads entities today, but what it does (find roofs, gutters and
  ledges near the listener) is acoustics over solids; Resonance has it in `Resonance.Audio/Weather`.
  `BirdLife` is host and splits; Resonance keeps its birds in its game.

### 3.2 Counts

Types in the universe (declared in a sound, acoustics or geometry file, or referenced from one), by group and destination.

| Group | Project | Types | Lines | Files |
|---|---|---:|---:|---:|
| a | Acoustics | 23 | 6147 | 16 |
| a | Audio | 119 | 24026 | 56 |
| a | Geometry | 33 | 3035 | 12 |
| a | Native | 246 | 7757 | 9 |
| a | Sound | 251 | 47892 | 117 |
| b | - | 34 | 11313 | 23 |
| c | Audio | 4 | 351 | 2 |
| c | Geometry | 2 | 17 | 2 |
| c | Sound | 21 | 1027 | 12 |
| all | | 733 | 101565 | |

### 3.3 References that cross the boundary

600 references from library (a or c) types to host (b) types, in 26 files. Full list with every line: crossings.tsv.

#### By host type

| Host type | References | From library files |
|---|---:|---|
| Networking.EntityDefinition | 105 | Common/Systems/AcousticVolumeGenerator.cs (50), CC/RainField.cs (19), CC/AudioEngine/Acoustics/OpeningGraph.cs (15), CC/AudioEngine/SteamAudio/SteamAudioScene.cs (9), Common/AudioEmission.cs (4), CC/AudioEngine/Acoustics/VehicleShadow.cs (3) ... |
| WorldSnapshot | 105 | CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs (36), CC/AudioEngine/Acoustics/SpatialAcoustics.cs (30), CC/RainField.cs (21), CC/AudioEngine/Acoustics/OpeningGraph.cs (9), CC/AudioEngine/Acoustics/EngineReflections.cs (3), CC/AudioEngine/Acoustics/CabinWalls.cs (2) ... |
| EntitySnapshot | 97 | CC/RainField.cs (35), CC/AudioEngine/Acoustics/SpatialAcoustics.cs (15), CC/AudioEngine/Acoustics/CabinWalls.cs (12), CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs (10), Common/AudioEmission.cs (7), CC/AudioEngine/Acoustics/OpeningGraph.cs (7) ... |
| Components.RegionComponent | 72 | Common/Systems/AcousticVolumeGenerator.cs (28), Common/OpeningRoutes.cs (15), Common/RoomAcoustics.cs (15), CC/AudioEngine/Fmod/FmodAudioProvider.cs (7), CC/AudioEngine/Acoustics/SpatialAcoustics.cs (5), Common/AcousticMap.cs (1) ... |
| Components.PortalComponent | 51 | Common/Systems/AcousticVolumeGenerator.cs (26), CC/AudioEngine/Acoustics/OpeningGraph.cs (12), CC/AudioEngine/Fmod/FmodAudioProvider.cs (12), Common/AcousticMap.cs (1) |
| Components.Transform | 44 | Common/Systems/AcousticVolumeGenerator.cs (12), CC/RainField.cs (10), CC/AudioEngine/Acoustics/OpeningGraph.cs (5), Common/AudioEmission.cs (4), CC/AudioEngine/Acoustics/SpatialAcoustics.cs (4), CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs (3) ... |
| Components.ColliderComponent | 17 | CC/RainField.cs (7), Common/Systems/AcousticVolumeGenerator.cs (3), CC/AudioEngine/SteamAudio/SteamAudioScene.cs (3), CC/AudioEngine/Acoustics/OpeningGraph.cs (2), CC/AudioEngine/Acoustics/VehicleShadow.cs (2) |
| WorldAudioPlayer | 17 | CC/AudioEngine/SteamAudio/EarlyCopies.cs (17) |
| RoadData | 16 | Common/RoadWater.cs (12), Common/WheelDynamics.cs (2), CC/AudioEngine/Fmod/EngineProcessor.cs (2) |
| Platform.VoiceCodec | 16 | CC/AudioEngine/Fmod/TalkerVoice.cs (16) |
| PhysicsConstants | 12 | Common/Glass.cs (6), Common/Breathing.cs (2), Common/EarWind.cs (2), Common/ExternalBallistics.cs (2) |
| Speech | 10 | Common/Loudness.cs (8), Common/Hearing/EarModel.cs (2) |
| Components.SoundEmitterComponent | 9 | Common/AudioEmission.cs (3), CC/AudioEngine/Acoustics/CabinWalls.cs (2), CC/RainField.cs (2), Common/Systems/AcousticVolumeGenerator.cs (1), CC/AudioEngine/SteamAudio/SteamAudioScene.cs (1) |
| SpatialService | 8 | CC/AudioEngine/Acoustics/SpatialAcoustics.cs (8) |
| Components.EntityType | 8 | CC/AudioEngine/Acoustics/SpatialAcoustics.cs (4), CC/RainField.cs (4) |
| Components.AcousticComponent | 6 | CC/RainField.cs (4), CC/AudioEngine/SteamAudio/SteamAudioScene.cs (2) |
| Components.MaterialComponent | 3 | CC/RainField.cs (2), CC/AudioEngine/SteamAudio/SteamAudioScene.cs (1) |
| Networking.EntityState | 2 | Common/Messages.cs (2) |
| NamedPlaces | 2 | CC/AudioEngine/Acoustics/SpatialAcoustics.cs (2) |

#### By library file (worst first), with the lines

| Library file | Refs | To | Lines |
|---|---:|---|---|
| Common/Systems/AcousticVolumeGenerator.cs | 120 | Networking.EntityDefinition 50, Components.RegionComponent 28, Components.PortalComponent 26, Components.Transform 12, Components.ColliderComponent 3 | 27, 40, 44, 45, 49, 50, 51, 52, 53, 59, 70, 71, 73, 75 ... (58 lines) |
| CC/RainField.cs | 104 | EntitySnapshot 35, WorldSnapshot 21, Networking.EntityDefinition 19, Components.Transform 10, Components.ColliderComponent 7 | 146, 171, 628, 631, 634, 636, 640, 641, 642, 646, 648, 649, 651, 652 ... (48 lines) |
| CC/AudioEngine/Acoustics/SpatialAcoustics.cs | 70 | WorldSnapshot 30, EntitySnapshot 15, SpatialService 8, Components.RegionComponent 5, Components.EntityType 4 | 19, 21, 23, 25, 33, 36, 37, 92, 95, 102, 103, 133, 137, 142 ... (40 lines) |
| CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs | 51 | WorldSnapshot 36, EntitySnapshot 10, Components.Transform 3, Components.RegionComponent 1, Networking.EntityDefinition 1 | 35, 148, 254, 280, 376, 520, 696, 785, 795, 796, 824, 847, 908, 972 ... (38 lines) |
| CC/AudioEngine/Acoustics/OpeningGraph.cs | 50 | Networking.EntityDefinition 15, Components.PortalComponent 12, WorldSnapshot 9, EntitySnapshot 7, Components.Transform 5 | 21, 22, 23, 26, 29, 30, 40, 42, 46, 55, 58, 62, 63, 67 ... (22 lines) |
| CC/AudioEngine/SteamAudio/SteamAudioScene.cs | 25 | Networking.EntityDefinition 9, EntitySnapshot 5, Components.ColliderComponent 3, WorldSnapshot 2, Components.Transform 2 | 112, 116, 118, 119, 124, 127, 128, 130, 131 |
| CC/AudioEngine/Acoustics/CabinWalls.cs | 20 | EntitySnapshot 12, Networking.EntityDefinition 2, Components.SoundEmitterComponent 2, Components.Transform 2, WorldSnapshot 2 | 31, 33, 34, 36, 41, 54, 56, 70, 73, 81, 83 |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs | 19 | Components.PortalComponent 12, Components.RegionComponent 7 | 1559, 1561, 1562, 2287, 2293, 2302, 2306, 2320, 4562, 4563, 4564, 4568, 4571, 4595 |
| Common/AudioEmission.cs | 18 | EntitySnapshot 7, Networking.EntityDefinition 4, Components.Transform 4, Components.SoundEmitterComponent 3 | 40, 43, 46, 47, 72, 74, 75, 76, 91, 93 |
| CC/AudioEngine/SteamAudio/EarlyCopies.cs | 17 | WorldAudioPlayer 17 | 75, 76, 80, 81, 83, 91, 94, 98, 107, 110 |
| CC/AudioEngine/Fmod/TalkerVoice.cs | 16 | Platform.VoiceCodec 16 | 50, 55, 56, 101, 169, 170, 190 |
| Common/OpeningRoutes.cs | 15 | Components.RegionComponent 15 | 325, 326, 339, 450, 451, 456, 457, 458, 686, 691 |
| Common/RoomAcoustics.cs | 15 | Components.RegionComponent 15 | 73, 76, 87, 90, 95, 108, 109, 121, 124, 127, 129, 131, 138 |
| CC/AudioEngine/Acoustics/VehicleShadow.cs | 15 | EntitySnapshot 6, Networking.EntityDefinition 3, WorldSnapshot 2, Components.ColliderComponent 2, Components.Transform 2 | 46, 50, 52, 53, 54, 55, 57 |
| Common/RoadWater.cs | 12 | RoadData 12 | 437, 444, 446, 451, 455, 467, 468, 497, 504, 516, 525, 550 |
| Common/Loudness.cs | 8 | Speech 8 | 234, 246, 249 |
| Common/Glass.cs | 6 | PhysicsConstants 6 | 145, 154, 187 |
| CC/AudioEngine/Acoustics/EngineReflections.cs | 3 | WorldSnapshot 3 | 153, 157, 158 |
| Common/AcousticMap.cs | 2 | Components.RegionComponent 1, Components.PortalComponent 1 | 19, 22 |
| Common/Breathing.cs | 2 | PhysicsConstants 2 | 72 |
| Common/EarWind.cs | 2 | PhysicsConstants 2 | 136 |
| Common/ExternalBallistics.cs | 2 | PhysicsConstants 2 | 303 |
| Common/Hearing/EarModel.cs | 2 | Speech 2 | 42 |
| Common/Messages.cs | 2 | Networking.EntityState 2 | 480 |
| Common/WheelDynamics.cs | 2 | RoadData 2 | 290 |
| CC/AudioEngine/Fmod/EngineProcessor.cs | 2 | RoadData 2 | 1388 |

#### By the fix each needs

| Fix | References | Files |
|---|---:|---:|
| the world input (solids, sources, listener) instead of snapshots and entities | 394 | 10 |
| rooms and openings as library values instead of RegionComponent and PortalComponent | 123 | 8 |
| library code calling back into open-fps integration classes | 27 | 2 |
| small: a constant, a level or a codec passed in instead of read | 56 | 11 |

The worst edges, read in place:

- `Common/Systems/AcousticVolumeGenerator.cs` (120 references): builds the `AcousticMap` straight
  from `EntityDefinition` lists, reading regions, portals, transforms and colliders. It needs rooms,
  openings and solids as inputs.
- `CC/RainField.cs` (104): 93 in `RainSurvey`, which walks `world.Entities` for roofs, gutters and
  ledges; 11 in `RainField`, which reads the weather and the air from the snapshot.
- `CC/AudioEngine/Acoustics/SpatialAcoustics.cs` (70): the per-voice acoustic request reads
  positions out of the snapshot and calls `SpatialService` for rays.
- `CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs` (51): takes a `WorldSnapshot` per request. It
  reads only a narrow slice: the geometry and its version, the tile size, the acoustic map, the air
  and the transform of a few entities by id.
- `CC/AudioEngine/Acoustics/OpeningGraph.cs` (50): builds the graph of openings from portal
  entities.
- `CC/AudioEngine/SteamAudio/EarlyCopies.cs` (17): calls `WorldAudioPlayer.PlanRoomEchoes` and its
  constants. The echo planner belongs in the library; it is a move, not an interface.
- `CC/AudioEngine/Fmod/TalkerVoice.cs` (16): decodes Opus through `Platform.VoiceCodec`. The talker
  should take decoded PCM, or a decoder the host passes.
- Small ones: `Loudness.cs:234-249` and `EarModel.cs:42` read `Speech.NormalDb` and
  `Speech.BufferRmsDbfs`; `Glass.cs`, `Breathing.cs`, `EarWind.cs` and `ExternalBallistics.cs` read
  `PhysicsConstants` (gravity, walk and sprint speed, player height); `WheelDynamics.cs:290` and
  `EngineProcessor.cs:1388` read `RoadData.DefaultSurface`; `Messages.cs:480` (`WheelState.Encode`)
  calls `EntityState.EncodeTyreDemand`.

Every line is in appendix B.

### 3.4 Values both need

| Type | Now in | Goes to | Library refs | Host refs | Note |
|---|---|---|---:|---:|---|
| Data.AcousticPathData | CC/AudioEngine/Data/AcousticPathData.cs | Audio | 154 | 453 | the source description the host fills |
| Data.EmitterType | CC/AudioEngine/Data/SpatialEmitter.cs | Audio | 26 | 118 | the source description the host fills |
| Data.SpatialEmitter | CC/AudioEngine/Data/SpatialEmitter.cs | Audio | 554 | 1660 | the source description the host fills |
| Data.SynthWaveType | CC/AudioEngine/Data/SpatialEmitter.cs | Audio | 12 | 8 | the source description the host fills |
| AdminGunMode | Common/AdminGun.cs | Sound | 71 | 68 |  |
| Breath | Common/Breathing.cs | Sound | 2 | 25 |  |
| Components.ColliderShape | Common/Components.cs | Geometry | 6 | 344 |  |
| Components.PlaybackMode | Common/Components.cs | Sound | 25 | 187 | an enum the emitter component and the voices share |
| Components.WeatherType | Common/Components.cs | Sound | 6 | 164 |  |
| CrowdApplause | Common/Applause.cs | Sound | 16 | 51 |  |
| DoorKind | Common/Doors.cs | Sound | 29 | 114 | stored in DoorComponent |
| FireMode | Common/Weapons.cs | Sound | 26 | 52 | weapon numbers the sound reads |
| FlashKind | Common/Lightning.cs | Sound | 16 | 30 |  |
| LightningStrike | Common/Lightning.cs | Sound | 21 | 102 | the flash the server sends |
| Networking.WheelState | Common/Messages.cs | Sound | 15 | 90 | a sound value in the network namespace |
| Precipitation | Common/Precipitation.cs | Sound | 48 | 83 | weather value in the snapshot |
| PrecipitationKind | Common/Precipitation.cs | Sound | 125 | 146 |  |
| PuddleField | Common/RoadWater.cs | Sound | 0 | 34 |  |
| RoadWater | Common/RoadWater.cs | Sound | 4 | 94 | server-advanced store sent whole; the sound reads depths |
| SoundCharacter | Common/AudioEvents.cs | Sound | 56 | 136 |  |
| TileKey | Common/Tiles.cs | Geometry | 68 | 140 | a tile of the world; the tile scenes key on it |
| TransientSound | Common/AudioEvents.cs | Sound | 135 | 929 |  |
| WeaponAction | Common/Weapons.cs | Sound | 53 | 0 | weapon numbers the sound reads |
| WeaponDefinition | Common/Weapons.cs | Sound | 281 | 270 | weapon numbers the sound reads |
| WeaponFeed | Common/Weapons.cs | Sound | 15 | 4 | weapon numbers the sound reads |
| WeaponRegistry | Common/Weapons.cs | Sound | 44 | 322 | content registry both read |
| WindAir | Common/Wind.cs | Sound | 51 | 56 | the wind the server sends |

Notes:

- `TransientSound` is `[MemoryPackable]`: if it moves, the library needs the MemoryPack attribute
  package (decision 4). `WheelState`, `Precipitation`, `WindAir` and `LightningStrike` are plain
  structs and move without it.
- `PlaybackMode`, `WeatherType` and `ColliderShape` are enums inside `Components.cs`. Moving an enum
  to another assembly does not change the bytes MemoryPack writes.
- `SpatialEmitter` and `AcousticPathData` are already the host-neutral description of a source and
  of its path. They are the base of the host interface (section 7).

### 3.5 Inside the library: the layers

Layers: Geometry < Acoustics < Sound < Audio, and Native used only by Audio. Each row is a lower project using a higher one; each must be inverted or the type moved down before the projects can be split.

| From (project) | To (project) | Refs | Example lines |
|---|---|---:|---|
| GeometryUtils (Geometry) | BoxContainment (Acoustics) | 9 | Common/GeometryUtils.cs:33, Common/GeometryUtils.cs:54, Common/GeometryUtils.cs:55 |
| AudioEmission (Acoustics) | MachineRegistry (Sound) | 4 | Common/AudioEmission.cs:64 |
| Geometry.TriangleWorldBuilder (Geometry) | WallBuild (Acoustics) | 2 | Common/Geometry/TriangleWorldBuilder.cs:236 |
| Core.Aircraft.AircraftSynth (Sound) | Fmod.MixerQuality (Audio) | 2 | CC/AudioEngine/Core/Aircraft/AircraftSynth.cs:76 |
| Core.Engine.EngineSynth (Sound) | Fmod.MixerQuality (Audio) | 2 | CC/AudioEngine/Core/Engine/EngineSynth.cs:284 |
| Core.Pneumatics.AirSystem (Sound) | Fmod.MixerQuality (Audio) | 2 | CC/AudioEngine/Core/Pneumatics/AirSystem.cs:204 |
| Core.Rail.TrainSynth (Sound) | Fmod.MixerQuality (Audio) | 2 | CC/AudioEngine/Core/Rail/TrainSynth.cs:81 |
| Core.Signals.ChimeHorn (Sound) | Fmod.MixerQuality (Audio) | 2 | CC/AudioEngine/Core/Signals/ChimeHorn.cs:60 |
| Core.Signals.ElectricHorn (Sound) | Fmod.MixerQuality (Audio) | 2 | CC/AudioEngine/Core/Signals/ElectricHorn.cs:68 |
| Core.Signals.ElectronicSiren (Sound) | Fmod.MixerQuality (Audio) | 2 | CC/AudioEngine/Core/Signals/ElectronicSiren.cs:46 |
| Core.Signals.SteamWhistle (Sound) | Fmod.MixerQuality (Audio) | 2 | CC/AudioEngine/Core/Signals/SteamWhistle.cs:61 |
| Core.Signals.StruckBell (Sound) | Fmod.MixerQuality (Audio) | 2 | CC/AudioEngine/Core/Signals/StruckBell.cs:68 |
| Core.VehicleSynth (Sound) | Fmod.MixerQuality (Audio) | 2 | CC/AudioEngine/Core/VehicleSynth.cs:51 |
| Core.Yard.SmallMachineSynth (Sound) | Fmod.MixerQuality (Audio) | 2 | CC/AudioEngine/Core/Yard/SmallMachineSynth.cs:86 |
| AudioEmission (Acoustics) | VehicleProfile (Sound) | 1 | Common/AudioEmission.cs:64 |
| Geometry.Construction (Geometry) | WallBuild (Acoustics) | 1 | Common/Geometry/Surfaces.cs:56 |

All of these are cheap: `BoxContainment` is an enum to move down, `WallBuild` is how a wall is built
and belongs with the geometry's `Construction`, `AudioEmission` uses vehicle presets and belongs in
Sound, and every synth reads `MixerQuality.DefaultRate` as a default parameter (a constant to move
down to Sound).

### 3.6 Who will use the library

References from each host project into library projects (allowed direction; this is what each host will reference).

| Host project | Geometry | Acoustics | Sound | Audio | Native |
|---|---:|---:|---:|---:|---:|
| OpenFPS.AudioLab | 385 | 947 | 6107 | 3151 | 2214 |
| OpenFPS.Client | 2 | 0 | 4 | 9 | 4 |
| OpenFPS.Client.Core (adapters/integration) | 279 | 386 | 1235 | 1361 | 10 |
| OpenFPS.Client.Gtk | 2 | 0 | 4 | 8 | 8 |
| OpenFPS.Common | 215 | 2 | 84 | 0 | 0 |
| OpenFPS.Server | 407 | 70 | 1812 | 0 | 0 |
| OpenFPS.Tests | 966 | 2460 | 10048 | 2845 | 94 |

The server uses Sound heavily (1,812 references: vehicle presets, wheel dynamics, door and glass
models, lightning, machines) and never Audio or Native. That is why Sound and Audio are separate
projects (section 6).

---

## 4. Global state

Every static field or property of a library (a or c) type whose value can be reassigned, or whose contents can change (a static readonly collection, array or object). Categories: external = written from outside its own type (settings, levers, world state); internal = reassigned only by its own type (registries, lazy state, counters); cache = a readonly collection its own type fills; never written = assignable but only initialised (often from an environment variable); table = a collection or array filled once at start; scratch = [ThreadStatic] working buffers.

| Category | Count |
|---|---:|
| external | 48 |
| internal | 66 |
| cache | 29 |
| never written | 21 |
| table | 115 |
| scratch | 32 |

### 4.1 The statics that matter, and what replaces each

The ones that make "one world, one clock, one test at a time". Counts are references (reads/writes).

| Static | Who writes it | Who reads it | Replacement |
|---|---|---|---|
| `AudioClock.Now` (a `Stopwatch` started at type load) | nobody | 47 reads in 13 files: `FmodAudioProvider` 15, `ClientAudioSystem` 12, the rest of the client 8, the server 4, the lab 7, tests 1 | `IAudioClock` passed to the audio world and the provider. open-fps passes one stopwatch clock shared with its game loop (same values as today); offline renders and tests pass a stepped clock. `ClientAudioSystem` already takes a `Func<double>` clock for tests (`ClientAudioSystem.cs:362`); in the game it starts its own `Stopwatch` (`:388`), a second monotonic clock with a different zero from `AudioClock`. The server keeps its own. |
| `EarModel.Enabled`, `EarModel.ListeningLevelDb` (environment at start) | `ClientSettings`, `ListeningCalibration`, 14 test writes | 10 in the library (engine processor, ear stage), 10 in the client | `HearingSettings` on the audio world. The client's calibration sets it on the world it owns. |
| `Loudness.DynamicRangeCompression` (environment at start) | `ClientRunner`, `GtkClientProgram`, `ClientGameSession`, 22 lab and test writes | 6 in the library, 27 in tests | Same `HearingSettings` object (the law's compression). |
| `WindField.Weather`, `MeanSpeed`, `Turbulence`, `_held` | `ClientGameSession.cs:1099` on every `WorldStateUpdate`, 20 lab writes | 12 in the library (foliage, ear wind, nature voices, rain), `ClientAudioSystem.cs:544` | A `WindField` instance per audio world; the host feeds it the `WindAir` the server sends. |
| `WindField.Now()` (`Wind.cs:208`: UTC seconds since 2026-01-01, so the server and every client agree on the gusts) | nobody | 8: the client 7, the server 1 | A second clock on `IAudioClock` (`WorldTime`), which open-fps fills with the same UTC count. |
| `Runoff` (`_rain`, `_last`, `_held`) | `ClientAudioSystem.cs:846` (`Update`), lab resets | `RunningWater`, `RoadWater`, `NatureVoices` | An instance per world. Resonance has already done this. |
| `AudioPhysics.CurrentSpeedOfSound`, `CurrentAirCelsius` | `FmodAudioProvider` when the air temperature is set | 4 library, 14 in `ClientAudioSystem` | `Atmosphere` on the audio world (temperature, humidity, pressure, speed of sound), as Resonance's `SpatialVoices.Atmosphere`. |
| `MixerQuality.MixerRate` | `FmodAudioProvider` at start | 36 in the library | The provider's mixer format, passed to whatever renders; the synths already take a rate with `DefaultRate` as the default argument. |
| `TracedReverbSet` (internal static class: context, scene, listener, echoes, late, cabin, rooms), `TracedReverb.Current`, `TracedEchoes.Current` | itself | the Steam Audio chain | Fields of the provider: one per Steam Audio context. Two worlds in one process (tests, a lab comparing two settings) cannot exist while this is static. |
| `Talkers._all`, `OwnVoiceRing.Shared` | the talker and own-voice code | the provider, the client | Provider-owned. |
| `MachineRegistry` (`_authored`, `_loadedFrom`, `_assembled`), `ModelLibrary` (`_authored`, `_loadedFrom`) | `EnsureLoaded("machines")` and `EnsureLoaded("models")` from `ClientGameSession.cs:153` and `Server/Program.cs:346`, relative to the working directory | `MachineRegistry.VehicleFor` alone has 100 call sites (server 9, client 11, library, tests 46) | A `ModelCatalog` instance: the built-in presets plus what the host loads from paths it names. Keep a default catalog behind the static facade until the call sites are moved (decision 7). |
| `AcousticRegistry._registry` | `Initialize()`, which builds it from code and is idempotent | everything that reads a material | A table, not state: make it a lazily built readonly table. If Resonance needs its own materials, a `MaterialTable` the host may extend. |
| `DoorRenderCache.Folder`, `ShippedFolder` | the lab and tests | the door voices | Paths in `AudioDataPaths` (section 7.4). |
| Live mix levers written by the client console: `FmodAudioProvider.TailDb`, `CopiesDb`, `CabinDb`, `TracedEchoesOn`, `EngineSynth.ValveJetNoise` | `ClientGameSession` | the provider and engine synth | `MixSettings` on the provider. |
| Lab levers: `EngineSynth.Debug*`, `SmoothTail.FromFiftyMs`, `CabinPaths.Enabled` and `LabOnePlace`, `ExtendedSources.*`, `TracedReverb.RawTail` and others, `OpeningRoutes.ReverseGridOrderForParity`, `EarlyReflections.FlutterTrace`, the doors' `StemFolder` and `PinTrace` (about 30) | AudioLab and tests only | the code they switch | One `LabLevers` options object passed to the world. Until then, an allowed exception kept in one class. |

### 4.2 What may stay static

A rule of "no statics" would also forbid things that are harmless. Proposed exceptions, each kept
in a list the enforcement test reads:

- tables filled once at start and never written (115: band centres, ISO tables, presets);
- `[ThreadStatic]` scratch buffers (32: the reflection, enclosure and route searches);
- caches keyed by everything they depend on (29: `EarTimbres`, `TakeLevels`, `Thunder`'s line
  responses, `VehicleProfile._cache`, `MagicCurve.Cache`), as long as they are thread-safe;
- process-wide native handles (the Embree devices) and diagnostics (`PerfProbe`, `NonFinite`,
  `DspFault`, the starve counters).

### 4.3 The clock

| File | Group | Reads |
|---|---|---:|
| CC/ClientAudioSystem.cs | b | 12 |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs | a:Audio | 11 |
| OpenFPS.AudioLab/Spikes/GameLevelsSpike.cs | b | 7 |
| CC/AudioEngine/Fmod/FmodAudioProvider.Ear.cs | a:Audio | 4 |
| OpenFPS.Server/Program.cs | b | 3 |
| CC/ClientWorldState.cs | b | 2 |
| CC/Session/ClientGameSession.cs | b | 2 |
| CC/LocalPlayerController.cs | b | 1 |
| CC/OtherBodies.cs | b | 1 |
| CC/Session/ClientGameSession.Scope.cs | b | 1 |
| CC/StrideAccumulator.cs | b | 1 |
| OpenFPS.Server/Core/CombatService.cs | b | 1 |
| OpenFPS.Tests/ReflectionsFollowTests.cs | b | 1 |

47 reads in 13 files.

Other clocks the library reads directly:

- `Environment.TickCount64` and `DateTime.UtcNow`: 34 reads in 7 library files, 23 of them in
  `AsyncAcousticWorker` (how long a simulated path is held, door and tile rebuild throttles, the
  route rebuild interval), the rest in `FmodAudioProvider` (4), `OwnVoice` (2), `TracedReverb` (2),
  `LateField`, `SpatialAcoustics` and `Wind`. These decide behaviour, not just timing, so they go
  behind the same `IAudioClock` (a monotonic `Now` and the shared `WorldTime`).
- `Stopwatch` timings in the Steam Audio and tile code only measure; they can stay.
- Unseeded randomness: `GranularProcessor.Rnd` and `SynthProcessor.Rnd` (`new Random()`) and
  `AudioBank` (`Random.Shared`) pick grains and variants. They matter for the render fingerprint
  (stage 0), not for the boundary.

The full lists are in appendix C.

---

## 5. Files, paths and environment

What the would-be library reads from disk, and from where:

| What | Where it is read | How the path is found today | Replacement |
|---|---|---|---|
| Recorded sounds (`ASSETS/SOUNDS/...`) | `FmodAudioProvider.cs:2048` and `FmodResourceManager` (`:201`, `:216`), `GranularBank.cs:124`, `AudioEngineFacade.cs:78` (the bank index) | `AppDomain.CurrentDomain.BaseDirectory` + `ASSETS/SOUNDS`, extension guessed (.wav, .ogg, .mp3); a sound id containing "ASSETS" is used as a path | `AudioDataPaths.Sounds`, one resolver used by all three |
| Take levels (`levels.json` beside a bank) | `TakeLevels.cs:45-81` | the directory of the resolved sound file | follows `Sounds` |
| Door render cache | `DoorRenderCache.cs:43-142` | `OPENFPS_RENDER_CACHE`, else the user's local application data; shipped renders in `BaseDirectory/ASSETS/rendercache/<fingerprint>` | `AudioDataPaths.RenderCache` and `ShippedRenderCache` |
| Authored machines and models (`*.json`) | `Machines.cs:192-201`, `ModelLibrary.cs:154-163` (and `:291-296` writes an export) | `EnsureLoaded("machines")`, `EnsureLoaded("models")`: relative to the working directory, not the base directory | `AudioDataPaths.Machines`, `Models`, given to the `ModelCatalog` |
| HRTF | `FmodAudioProvider.cs:1214`, `:2222` | Steam Audio's built-in default HRTF (`IPL_HRTFTYPE_DEFAULT`); no file | an optional SOFA path in `AudioDataPaths` for later |
| Native libraries | `NativeAudioLibraries.cs:53-67` | `AppContext.BaseDirectory` | stays in Native; the host may pass a directory |
| Lab stems | `KnobDoor.cs:1316`, `PushBarDoor.cs:927`, `SlidingDoor.cs:1448`, `GlassDoor.cs:1050`, `ElevatorDoor.cs:540`, `LockCylinder.cs:610` | written only when a lab sets `StemFolder` | `LabLevers` |
| FMOD debug log | `FmodDebugLog.cs:46` | `OPENFPS_FMOD_DEBUG_FILE` or the temp directory | `MixSettings` |

Not read by the library: speech (`Speech/voices.csv`, an embedded resource of Common, host-side),
bird calls (listed by `BirdLife`, host-side today), client settings.

Environment variables: 37 in 16 library files (appendix D). They are of three kinds:

- settings a player or a server owner uses (`OPENFPS_MASTER_DB`, `OPENFPS_MASTER_MAKEUP_DB`,
  `OPENFPS_LISTENING_LEVEL`, `OPENFPS_LEVEL_COMPRESSION`, `OPENFPS_MIXER_RATE`,
  `OPENFPS_RESAMPLER`, `OPENFPS_FMOD_OUTPUT`, `OPENFPS_DITHER`, `OPENFPS_LIMITER`): these become
  fields of `MixSettings` and `HearingSettings`, and open-fps's host reads the environment and fills
  them, so behaviour does not change;
- switches for parts of the model (`OPENFPS_EAR_MODEL`, `OPENFPS_EAR_WIND`, `OPENFPS_HRTF`,
  `OPENFPS_ECHOES`, `OPENFPS_WIDE_SOURCES`, `OPENFPS_CABIN_PATHS`, `OPENFPS_TRIANGLES`,
  `OPENFPS_EMBREE`, `OPENFPS_TILE_SCENES`, `OPENFPS_STEAMAUDIO_SIM`): options on the world;
- diagnostics (`OPENFPS_AUDIO_DEBUG`, `OPENFPS_AUDIO_TRACE`, `OPENFPS_AUDIO_CAPTURE*`,
  `OPENFPS_FMOD_WAV`, `OPENFPS_FMOD_DEBUG*`, `OPENFPS_PROFILE`, `OPENFPS_GLASS_*`,
  `OPENFPS_WAVES_*`, `SA_MIRROR`): a diagnostics options object.

`FmodAudioProvider.EnvDb(name)` (`:1720`) takes variable names at its call sites, so a few more
names exist than the reader lists.

---

## 6. The projects

| Project | What goes in | Uses | Lines | Native | Packages |
|---|---|---|---:|---|---|
| `OpenFPS.Geometry` | `Geometry/*` (triangles, BVH, `TriangleWorld`, builder, surfaces, shape library, solid contact), `GeometryUtils`, `MathHelper`, `SpatialGrid`, `BoxColumns`, `TileKey`, `ColliderShape`, `BoxContainment`, `WallBuild`, `PerfProbe` | nothing | 3,050 | no | none |
| `OpenFPS.Acoustics` | materials (`AcousticRegistry`, `MaterialProperties`, `PanelAcoustics`, `WallTransmission`, `AcousticBands`), `Diffraction`, `EarlyReflections`, `ImageSource`, `Enclosure`, rooms and openings (`AcousticMap`, `SparseAcousticOctree`, `RoomAcoustics`, `OpeningRoutes`, `FaceOpenings`, `AcousticVolumeGenerator`), `AcousticConstants`, `Localisation`; later `Room`, `Opening` and the ray queries now in `SpatialService` | Geometry | 6,150 | no | none, if the unused MemoryPack attributes go (decision 4) |
| `OpenFPS.Sound` | every model and preset in Common (engines, vehicles, wheels, tyres, bodies, cabins, signals, trains, aircraft, machines, small machines, pneumatics, nature, running water, waves, wind, rain, precipitation, runoff, lightning, doors, glass, bullets, weapons' acoustic numbers, footsteps, applause), the ear (`Hearing/*`), `Loudness`, `Spectrum`, `ShapedNoise`, `AudioClock` (until it is an interface), `AudioEmission`, and the synths in `AudioEngine/Core` | Geometry, Acoustics | 49,000 | no | Serilog (decision 5), MemoryPack attributes for `TransientSound` |
| `OpenFPS.Native` | `FmodNative/*` (FMOD's own C# wrapper), the `Phonon` P/Invoke surface (three files), `NativeAudioLibraries`, `BackgroundPriority`, `MixerThread` | nothing | 7,760 | libfmod, libphonon, libc | none |
| `OpenFPS.Audio` | `AudioEngine/Fmod/*`, `AudioEngine/SteamAudio/*` (not the bindings), `AudioEngine/Acoustics/*`, `AudioEngine/Data/*`, `AudioEngineFacade`, `VoiceManager`, `AudioBank`, `DoorRenderCache`, `RainField`, `RainSurvey`, `NearDrops`, and the host-neutral halves of `ClientAudioSystem`, `WorldAudioPlayer` and `BirdLife` | all four | 24,400 now, about 30,000 after the split | through Native | Serilog |

Who references what:

```
OpenFPS.Geometry   <- OpenFPS.Acoustics <- OpenFPS.Sound <- OpenFPS.Audio -> OpenFPS.Native
       ^                   ^                    ^                ^
       +---------- OpenFPS.Common (wire, entities, snapshots) ---+  (Common uses Geometry, Acoustics, Sound)
                           ^            ^
                  OpenFPS.Server    OpenFPS.Client.Core (session, adapters) -> OpenFPS.Audio
```

- The server references Common, which references Geometry, Acoustics and Sound. It never loads
  FMOD or Steam Audio.
- Client.Core references Audio and keeps the session, the snapshot adapter, `SpatialService`'s
  entity half and everything else of the game.
- Resonance references Audio (and through it the rest), and none of open-fps's game.
- Namespaces stayed as they were while files moved (`OpenFPS.Common`, `OpenFPS.Client.AudioEngine.*`),
  so every move was a file move and a project edit, not an edit of every `using`. After stage 7 they were
  renamed to follow the projects (decision 6, section 21).

Why five and not four: putting the mixer in Sound would make the server reference the FMOD
bindings. The P/Invoke declarations would not load anything until called, so it would work, but the
server build would carry FMOD's wrapper and the rule "the server never touches audio" would be a
convention instead of a project reference.

---

## 7. The host interface

### 7.1 Units and axes

Stated once, in the library's README and on the interface types:

- metres, seconds, kilograms, degrees Celsius, pascals for pressure where the code uses them
  (millibars where `WorldSnapshot.AirPressure` does today);
- Y up, X east, Z north (`PlayerCoordinates.cs`; Resonance uses the same: `Resonance.Content/
  Definitions.cs:10`);
- rotations as `System.Numerics.Quaternion`; FMOD's left-handed frame and Steam Audio's
  right-handed one are converted inside the library (`Phonon.MirrorZ`), never by the host;
- times from the host's `IAudioClock`, in seconds.

### 7.2 The audio world

What the host calls. It is what `ClientAudioSystem` does today, without the snapshot:

```csharp
public sealed class AudioWorld : IDisposable
{
    public AudioWorld(AudioWorldOptions options, IAcousticWorld world, IAudioProvider provider);

    // The listener: where the ears are, how they face, how fast they move, and what they ride in.
    public void SetListener(in ListenerState listener);

    // Sources. The host chooses the id (open-fps: the entity id; Resonance: its own handle).
    public void Add(int id, in SourceSpec spec);
    public void Update(int id, in SourceState state);
    public void Remove(int id, bool fade = true);

    // One-off sounds.
    public void Play(in TransientSound sound, Vector3 at, double sampledAt);
    public void PlayRecorded(string soundId, Vector3 at, float gainDb, float referenceDistance); // placed by a gain
    public void Footstep(in StepEvent step);

    // The weather and the air, as the host knows them.
    public void SetWeather(in WeatherState weather);   // precipitation, WindAir, temperature, humidity, pressure, road water

    // Once a frame.
    public void Tick(double now);
}

public readonly record struct SourceSpec(
    string SoundId,              // a recording, or a synth key ("engine:<preset>", "machine:<id>", "siren:<key>", ...)
    PlaybackMode Mode, float Volume, float Range, float MinDistance, Vector3 Offset, float ExtentMetres,
    bool IsSynth, bool IsGranular /* and the rest of SoundEmitterComponent's fields */);

public readonly record struct SourceState(
    Vector3 Position, Quaternion Rotation, Vector3 Velocity, double SampledAt,
    float TyreDemand, ReadOnlyMemory<WheelState> Wheels,
    bool Running, bool ServingStop, float WindowsOpen /* the controls a source has */);

public readonly record struct ListenerState(
    Vector3 Position, Quaternion Rotation, Vector3 Velocity, float EyeHeight,
    int RidingId, bool Indoor, int RegionHint, string FloorMaterial, Vector3 FeltWind);
```

Notes on the shapes:

- `SourceSpec` is `SoundEmitterComponent` without the wire format: the same fields, in a library
  type. open-fps's adapter copies one into the other in one function, and a test checks that every
  field of the component has a counterpart. Keeping the component in Common keeps the wire format
  (positional, append-only) out of the library.
- There is no throttle or gear in `SourceState` today, because open-fps does not send them: the
  engine voices infer load from speed and the wheels (`VirtualDriver`). A host that knows its
  throttle (Resonance's traffic does) can be given an optional `Controls` field later; it is not
  needed to move.
- `ListenerState` is what `ClientAudioSystem` reads from `LocalPlayerState` (position, eye height,
  rotation, riding id, indoor, region, room, shelter, floor material, felt wind).
- `IAudioProvider`, `SpatialEmitter` and `AcousticPathData` already exist and stay as the lower
  interface between the world and the mixer. Resonance's `WorldAudio` and `SpatialVoices` play the
  same two parts.

### 7.3 The world as input

```csharp
public interface IAcousticWorld
{
    TriangleWorld Geometry { get; }      // solids with a material per face; boxes are twelve triangles
    long GeometryVersion { get; }
    float TileMetres { get; }
    AcousticMap? Rooms { get; }          // rooms and openings as library values
    Atmosphere Air { get; }

    // Moving bodies the sound has to know about: their pose and size (vehicle shadows, cabins).
    bool TryGetBody(int id, out BodyState body);
    void ForEachBody(Action<BodyState> visit);
}

public readonly record struct Room(int Id, Vector3 Centre, Quaternion Rotation, Vector3 Size, bool Indoor,
                                   ReadOnlyMemory<int> FaceMaterials, float ReverbTimeScale, string Name);
public readonly record struct Opening(int RoomA, int RoomB, Vector3 Centre, Quaternion Rotation,
                                      float Width, float Height, float Aperture);
```

- The geometry is already host-neutral: `SolidSpec`, `Surface` and `TriangleWorldBuilder` take no
  entities. Only `EntityGeometry` (the adapter, `TriangleWorldBuilder.cs:258-313`) reads them.
  Resonance's boxes go in as `SolidSpec`s the same way open-fps's do.
- Rooms are boxes with an indoor flag and face materials, authored or worked out. `Room` and
  `Opening` carry what `RegionComponent` and `PortalComponent` carry today, so `AcousticMap`,
  `RoomAcoustics`, `OpeningRoutes`, `FaceOpenings` and `AcousticVolumeGenerator` change their
  parameter types and nothing else.
- Doors change as they move: the host updates the solids (a mover pose) and the openings'
  aperture; the world's existing rebuild path (`TriangleWorldBuilder.Move`, `Rebuild`) does the
  rest.
- The acoustic worker reads only this slice of the snapshot today (section 3.3), so `WorldSnapshot`
  can implement `IAcousticWorld` in open-fps's adapter at first, which keeps behaviour identical
  while the library stops naming it.

### 7.4 Data from where the host says

```csharp
public sealed record AudioDataPaths(
    string Sounds,                 // open-fps: <base>/ASSETS/SOUNDS
    string? Machines, string? Models,
    string? RenderCache, string? ShippedRenderCache,
    string? Hrtf = null);          // a SOFA file; null is Steam Audio's default
```

open-fps's host fills it exactly as the paths are worked out today, including the working-directory
`machines` and `models` folders, so nothing moves on disk.

### 7.5 Options where the engines differ

From item 9 of the note, and where each lives in open-fps now:

| Option | open-fps today | Resonance | Where it becomes an option |
|---|---|---|---|
| Master makeup and trim | `MasterMakeupDb` 6 dB, `MasterTrimDb`, both `static readonly` from the environment (`FmodAudioProvider.cs:756-761`) | none so far | `MixSettings.MakeupDb`, `TrimDb` |
| Rendering synthesised sources | engines render on `EngineRenderPool` off the mixer thread; other synths in their DSP callbacks | a pool per outlet with a 2.7 s ring each | an `IRenderScheduler` the provider takes; open-fps's is the default |
| Which rooms get a tail | the nearest within 50 m | only rooms with something sounding | `TailPolicy` |
| Recorded sounds placed by a gain and a reference distance | not used; sounds are placed by the law and declared levels | Sean's recordings | `PlayRecorded` and a `Placement` field on `SourceSpec` |
| Wide sources | `ExtendedSources.Enabled` (static, `OPENFPS_WIDE_SOURCES`) | not taken | `AudioWorldOptions.WideSources` |
| Voice budgets | `ClientAudioSystem` statics from the environment (engines 32, machines 10, places 36, front 6, echoes) | its own | `VoiceBudgets` |

### 7.6 How `ClientAudioSystem` splits

For each type that holds both sound logic and open-fps's world: how many of its members touch a host type (snapshot, entity, component, session, network) and how many lines those members span. Members that touch none can move into the library as they are; the rest are where the adapter is cut out.

| Type | Members | Lines | Members reading host | Their lines | Host refs | Most-read host types |
|---|---:|---:|---:|---:|---:|---|
| ClientAudioSystem | 295 | 3085 | 67 | 2480 | 596 | EntitySnapshot 144, WorldSnapshot 89, Components.SoundEmitterComponent 71, LocalPlayerState 70 |
| WorldAudioPlayer | 117 | 1115 | 15 | 647 | 86 | EntitySnapshot 22, WorldSnapshot 21, Networking.WorldAudioEvent 16, Speech 12 |
| SpatialService | 37 | 665 | 22 | 588 | 281 | Networking.EntityDefinition 71, EntitySnapshot 58, Components.ColliderComponent 50, WorldSnapshot 49 |
| BirdLife | 47 | 320 | 10 | 253 | 55 | EntitySnapshot 20, WorldSnapshot 9, Networking.EntityDefinition 9, Components.Transform 6 |
| RainSurvey | 76 | 590 | 6 | 246 | 93 | EntitySnapshot 33, Networking.EntityDefinition 19, WorldSnapshot 12, Components.Transform 10 |
| RainField | 50 | 325 | 1 | 93 | 11 | WorldSnapshot 9, EntitySnapshot 2 |
| Acoustics.AsyncAcousticWorker | 155 | 1245 | 17 | 735 | 51 | WorldSnapshot 36, EntitySnapshot 10, Components.Transform 3, Components.RegionComponent 1 |
| Acoustics.SpatialAcoustics | 31 | 230 | 14 | 194 | 70 | WorldSnapshot 30, EntitySnapshot 15, SpatialService 8, Components.RegionComponent 5 |
| Acoustics.OpeningGraph | 5 | 59 | 5 | 59 | 50 | Networking.EntityDefinition 15, Components.PortalComponent 12, WorldSnapshot 9, EntitySnapshot 7 |
| Acoustics.CabinWalls | 9 | 55 | 4 | 40 | 20 | EntitySnapshot 12, Networking.EntityDefinition 2, Components.SoundEmitterComponent 2, Components.Transform 2 |
| Acoustics.VehicleShadow | 11 | 108 | 1 | 25 | 15 | EntitySnapshot 6, Networking.EntityDefinition 3, WorldSnapshot 2, Components.ColliderComponent 2 |
| Fmod.FmodAudioProvider | 450 | 4684 | 4 | 212 | 19 | Components.PortalComponent 12, Components.RegionComponent 7 |
| SteamAudio.SteamAudioScene | 37 | 312 | 1 | 23 | 25 | Networking.EntityDefinition 9, EntitySnapshot 5, Components.ColliderComponent 3, WorldSnapshot 2 |
| Systems.AcousticVolumeGenerator | 6 | 348 | 3 | 339 | 120 | Networking.EntityDefinition 50, Components.RegionComponent 28, Components.PortalComponent 26, Components.Transform 12 |
| AudioEmission | 7 | 32 | 3 | 22 | 18 | EntitySnapshot 7, Networking.EntityDefinition 4, Components.Transform 4, Components.SoundEmitterComponent 3 |
| RoomAcoustics | 9 | 56 | 4 | 39 | 15 | Components.RegionComponent 15 |
| OpeningRoutes | 161 | 1581 | 4 | 133 | 15 | Components.RegionComponent 15 |

What goes where, by member:

- **To `AudioWorld` (library)**: the voice budgets and the ranking of live engines, machines and
  places once the candidates are known; horns and sirens (`StartHorn`, `UpdateHorns`, `SirenVoice`,
  `SirenModeFor`); front, cabin and place voices; the spreading of wide sources; footsteps, landings
  and breath (`SubmitFootstep`, `SubmitLanding`, `OnBreath`); talkers and own voice; ambience;
  ground (`ApplyGround`, `Coherence`); loop echo levels; the physical level look-ups.
- **To open-fps's adapter (host)**: the game features it constructs today (`DrivingAids`,
  `BeaconAids`, `ClientAudioSystem.cs:369-373`); walking `world.Entities` and `AudioEntityIds`; reading
  `EntityDefinition.SoundEmitter` (55 reads), `EntitySnapshot.Transform` and `Velocity`;
  `LocalPlayerState` (70 reads); region names for speech (`NameOfGap`, `NameOfPlace`,
  `OutdoorNameFor`, `DoorwayName`); `ForgetEntity` and `LeaveWorld` as `Remove` calls.
- The cut runs through the middle of the big methods. `Update` (lines 460-934) reads the snapshot,
  decides, and submits, in one pass. The way through is to first turn each snapshot read into a
  read of a per-frame source table the adapter builds (id, spec, state), inside the same class, with
  the emitter stream unchanged; then move the class body out. `WorldAudioPlayer` (86 host references
  in 15 of 117 members) and `BirdLife` (55 in 10 of 47) split the same way and are smaller. The voice
  registry is that table's voice half: for the voices of moving things it exists since 2026-10-11
  (`VoiceRegistry`, `ClientAudioSystem.Voices.cs`; docs/SPECIAL_CASES_AUDIT.md, "P3a as built"), and P3b
  extends it to every voice.

`SpatialService` (281 host references in 22 of 37 members) is the client's ray service over
entities; the acoustics use it through `SpatialAcoustics` (8 calls). Since geometry stage 1 its rays
go to `TriangleWorld`, so the acoustic queries (occlusion with per-band transmission, the material
under a ray) can move to Acoustics over `IAcousticWorld.Geometry`, and `SpatialService` keeps the
entity lookups for the game.

---

## 8. The migration, stage by stage

Rules for every stage:

- One project or one seam per merge. `git mv` for moves, so history follows the files.
- Before and after each stage: the test suite, the render fingerprint and the emitter-stream replay
  (stage 0) give the same result. A stage that changes any of them is not finished.
- Moves do not change namespaces, so the diff of a move is file renames and project files.
- The ratchet test (section 9) is updated in the same commit: its list of allowed crossings only
  shrinks.

| Stage | What | Sessions | Main risk |
|---|---|---:|---|
| 0 | Guards: ratchet test, render fingerprint, emitter-stream replay | 1 to 2 | some renders are not deterministic |
| 1 | `OpenFPS.Native` | 0.5 to 1 | internal visibility of `Phonon` |
| 2 | `OpenFPS.Geometry` | 1 | collides with geometry stage 2 work |
| 3 | `OpenFPS.Sound` and the first half of `OpenFPS.Acoustics` | 2 to 3 | wire hash and door fingerprint miss moved files |
| 4 | Rooms and openings as values; the rest of Acoustics | 2 | entity order changes the map |
| 5 | Statics to instances | 2 to 3 | a missed reader keeps reading the old static |
| 6 | The world input; `OpenFPS.Audio` | 3 to 5 | the acoustic worker's threading |
| 7 | Split `ClientAudioSystem`, `WorldAudioPlayer`, `BirdLife` | 4 to 6 | behaviour drift in the big methods |
| 8 | Versions and how Resonance takes it | 1 | none in open-fps |
| | **Total** | **17 to 24** | |

A session here is one working session of an agent, as in docs/GEOMETRY.md.

Where the stages stand (2026-10-17): 0, 1 and 2 built 2026-10-07 (sections 13 to 15), 3 built and merged
2026-10-10 (section 16, 563f26de), with decision 4 taken the same day (e081faf0: Acoustics without
MemoryPack). 4 built and merged 2026-10-10 (section 17, 9f9bf5ab: the rooms and openings are values and in
Acoustics; 384 crossings left), and the acoustic map switched to the rooms flooded from the walls the same day
(docs/GEOMETRY.md 12.6 item 1, 25a328b9; approved by ear 2026-10-10). Stage 5's first slice built and merged
2026-10-10 (section 18, 10c1bcf7: the traced places and the weather are per world; 28 library statics fewer,
crossings unchanged). The rest of stage 5 built 2026-10-12 (`AudioClock`, 18.6) and 2026-10-16 (18.8). Stage 6
built 2026-10-16 (section 19); stage 7 built 2026-10-17 (section 20): `ClientAudioSystem` split into `AudioWorld`
and its host, the one-off sounds and the birds the world's. The namespace rename built 2026-10-17 (section 21).
Stage 8 is next.

The order agreed with Cody on 2026-10-11 (todo.md, "Next, in order"): the special-cases audit's parts
(docs/SPECIAL_CASES_AUDIT.md; P0, P1 and P2 done 2026-10-11) with the voice registry (P3a-d), then stage 5's
`AudioClock` slice; the physics stages with geometry stage 6 (docs/PHYSICS_BOUNDARY.md); then stages 6 to 8 on
the clean voices.

### Stage 0: guards (1 to 2 sessions)

- **Ratchet test** (`LibraryBoundaryTests`): see section 9. Generated from this survey's
  `crossings.tsv`, it fails when a library file gains a reference to a host type.
- **Render fingerprint**: a test that renders a fixed set of offline sounds through the library
  (an engine at three speeds, each door model, rain on three surfaces, a siren, a train pass, a
  clap in the traced room, thunder), hashes the float buffers, and compares with stored hashes.
  First find which renders are deterministic (fixed seeds, no wall clock, no thread-pool order);
  the others are left out and listed.
- **Emitter-stream replay**: a recording `IAudioProvider` that writes every call
  (`PlaySpatialSound`, `UpdateSpatialAttributes`, `SetAcousticPath`, listener updates) to a list,
  and a test that drives `ClientAudioSystem` with a stored sequence of `WorldSnapshot`s (a walk, a
  drive, the city with traffic and rain) and compares the stream with a stored one. This is what
  makes stage 7 checkable without listening.
- Risk: a stored stream is brittle against intended changes elsewhere; regenerate it in the same
  commit as an intended change, with the reason.
- As built: section 13. The rule for regenerating is 13.4.

### Stage 1: `OpenFPS.Native` (0.5 to 1 session)

- Move `FmodNative/*`, `Phonon.cs`, `PhononSim.cs`, `PhononAmbisonics.cs`, `NativeAudioLibraries`,
  `BackgroundPriority`. No crossings, no layering issues.
- `Phonon` is `internal` and used by AudioLab spikes and tests: `InternalsVisibleTo` for
  `OpenFPS.Client.Core`, `OpenFPS.Audio` (later), `OpenFPS.Tests` and `OpenFPS.AudioLab`.
- The native libraries are copied from `lib/` by the executables' projects (`OpenFPS.Client`,
  `OpenFPS.Client.Gtk`, `OpenFPS.AudioLab`), not by Client.Core, so the move does not touch them.
  Resonance ships its own copies.
- As built: section 14.

### Stage 2: `OpenFPS.Geometry` (1 session)

- Done in geometry stage 2: `EntityGeometry` is now `OpenFPS.Common/EntityGeometry.cs` (host side); `Geometry/` reads no entities.
- Move `BoxContainment` (from `SparseAcousticOctree.cs`) and `WallBuild` (from
  `WallTransmission.cs`) into Geometry; move `TileKey` out of `Tiles.cs` and `ColliderShape` out of
  `Components.cs`.
- Move `Geometry/*`, `GeometryUtils.cs`, `SpatialGrid.cs`, `BoxColumns.cs`, `PerfProbe.cs`.
  Common references Geometry.
- After this stage the geometry stage 2 work lands in the Geometry project (section 9.2).
- As built: section 15. `ColliderShape` was not moved (15.2).

### Stage 3: `OpenFPS.Sound` and the first half of `OpenFPS.Acoustics` (2 to 3 sessions)

The ten small fixes first, each its own commit with the tests unchanged:

1. `Speech.NormalDb` and `Speech.BufferRmsDbfs` (read by `Loudness.cs:234-249`, `EarModel.cs:42`):
   move the two reference-voice constants into `Hearing`; `Speech` reads them from there.
2. `PhysicsConstants.Gravity`, `WalkSpeed`, `SprintSpeed`, `PlayerHeight` (read by `Glass.cs`,
   `Breathing.cs`, `EarWind.cs`, `ExternalBallistics.cs`): the library declares the body constants it
   needs; `PhysicsConstants` refers to them, so the values are one.
3. `RoadData.DefaultSurface` (`WheelDynamics.cs:290`, `EngineProcessor.cs:1388`): to
   `RoadSurfaces.Default` in `Chassis.cs`.
4. `EntityState.EncodeTyreDemand` (`Messages.cs:480`): into `WheelState`.
5. `MixerQuality.DefaultRate` (eleven synths): a constant in Sound that `MixerQuality` refers to.
6. `AudioEmission` reads `MachineRegistry` and `VehicleProfile`, so it belongs in Sound, not
   Acoustics. It also reads entity snapshots, so it stays in Common until stage 6.
7. `PuddleField` reads `RoadData` (`RoadWater.cs:437-550`): it takes the road centrelines as a list
   of points instead.
8. `TransientSound` and `SoundCharacter` out of `AudioEvents.cs`; `WorldAudioEvent` stays.
9. `WheelState` out of `Messages.cs`.
10. `PlaybackMode` and `WeatherType` out of `Components.cs`.

Then move: every Common file in Sound's list, `AudioEngine/Core/*` except the five Audio files, and
the Acoustics files with no room or opening in them (materials, walls, panels, diffraction,
reflections, image source, enclosure, octree, constants, localisation). The survey says all of
these then have no path to a host type (section 1).

Risks:

- `WireContract.Hash` hashes Common's sources only. After `TransientSound`, `WheelState`,
  `Precipitation`, `WindAir` and `LightningStrike` leave Common, a change to them would not change
  the hash, and a client and server built from different versions would misread each other without
  being refused. The hash target must also cover the wire types in the library (or their files).
- `DoorModelFingerprint` lists door model files relative to Common
  (`OpenFPS.Common.csproj`, `DoorModelSource`). The list moves with the files into Sound; if it is
  left behind the build fails (the hash task reads every listed file), which is the safe failure.
- `TransientSound` is `[MemoryPackable]`: Sound gets the MemoryPack package (decision 4).
- Work in flight on these files will conflict with the moves. At the time of the survey every named
  branch except `geometry-stage-2` is merged, but agents land audio work most days: do each move
  when no audio branch is open, and say so before starting.
- As built: section 16. Five more fixes were needed for what landed after the survey (16.2).

### Stage 4: rooms and openings as values (2 sessions)

- Add `Room` and `Opening` to Acoustics with the fields of `RegionComponent` and `PortalComponent`.
- `AcousticMap` holds them; `RoomAcoustics`, `OpeningRoutes`, `FaceOpenings`,
  `AcousticVolumeGenerator`, `OpeningGraph` and `FmodAudioProvider` (19 references) take them.
- `AcousticVolumeGenerator` takes rooms, openings and solids instead of `EntityDefinition` lists;
  the adapter (Common for the server, Client.Core for the client) builds them in the same order the
  entity lists have today, so the octree and the region ids come out the same.
- Move the rest of Acoustics.
- Risk: region ids and iteration order. Region ids are the server's entity ids, and they appear in
  logs, the client's place names and the tests; the adapter must pass them through unchanged.
- As built: section 17. One adapter, in Common (17.2).

### Stage 5: statics to instances (2 to 3 sessions)

In order of how much they block: `TracedReverbSet` and the `Current` statics into the provider;
`WindField` and `Runoff` into a per-world weather; `AudioClock` behind `IAudioClock`;
`AudioPhysics` and `MixerQuality.MixerRate` into the world's atmosphere and mixer format;
`EarModel` and `Loudness` settings into `HearingSettings`; `MachineRegistry` and `ModelLibrary`
into a `ModelCatalog` behind the static facade; the console levers into `MixSettings`; the lab
levers into `LabLevers`.

- Each is a mechanical change of readers, but the readers are many (`MixerQuality.MixerRate` 36,
  `AudioClock.Now` 15 in the library, `MachineRegistry.VehicleFor` 100 in all). A reader left on the
  old static still compiles if the static is kept, so each static is deleted when its last reader is
  moved, and the deletion is the check.
- Bonus: the test assembly can run in parallel again once the world state is per instance.
- As built: section 18. The traced places, the wind and the run-off (18.1-18.5), `AudioClock` (18.6), the world
  time (18.7), then the air, the mixer's rate, the hearing, the console's and the lab's levers (18.8). The model
  catalogue is package stage 2's `Catalogue` (docs/ENGINE_PACKAGES.md). What 18.8 left is listed there.

### Stage 6: the world input and `OpenFPS.Audio` (3 to 5 sessions)

- `IAcousticWorld` in Acoustics; `WorldSnapshot` implements it in Common at first (behaviour
  identical), then the client's adapter fills it.
- `AsyncAcousticWorker`, `SpatialAcoustics`, `OpeningGraph`, `CabinWalls`, `VehicleShadow`,
  `EngineReflections`, `SteamAudioScene` (its `BoxesFromWorld` reads entities at lines 112-131),
  `RainSurvey` and `RainField` take `IAcousticWorld`.
- `WorldAudioPlayer.PlanRoomEchoes` and its constants move into the library; `EarlyCopies` calls it
  there.
- `TalkerVoice` takes decoded PCM (or an `IVoiceDecoder`); `VoiceCodec` stays in the client.
- The acoustic queries of `SpatialService` (occlusion with per-band transmission, the material
  under a ray) move to Acoustics over the triangle world.
- Then create `OpenFPS.Audio` and move `AudioEngine/Fmod`, `SteamAudio`, `Acoustics`, `Data`, the
  five Core files, `RainField`, `NearDrops`.
- Risk: the acoustic worker runs on its own thread and holds the snapshot it was given; an
  `IAcousticWorld` must be an immutable view per request, as the snapshot is, or results drift.
- As built: section 19, the first half (the world input, 2026-10-16) and the second (`OpenFPS.Audio`, the moves, the
  world's options and data paths, 2026-10-16, 19.7 to 19.12). What is left before stage 7 is 19.13.

### Stage 7: split the integration types (4 to 6 sessions)

- `ClientAudioSystem` first: inside the class, replace each snapshot read with a read of a source
  table the adapter fills once a frame; the emitter-stream replay must stay identical after each
  method. Then move the class body to `AudioWorld` and leave the adapter.
- Then `WorldAudioPlayer` (the `WorldAudioEvent` decoding stays, the playing moves) and `BirdLife`
  (species and calling move, the habitat survey from entities stays).
- Risk: these are the most-tuned files in the repository and the big methods interleave reading
  and deciding. The replay test is the only thing that makes this safe; listening is the second
  check.

### Stage 8: versions and Resonance (1 session)

- Tag versions of the library projects; a short `CHANGES` per version saying what a consumer must
  do. Resonance takes a git submodule pinned to a tag (decision 8), credits open-fps in its
  `NOTICE.md`, and swaps its copies one subsystem at a time.

---

## 9. Enforcement

### 9.1 The rule and the test

The rule: the library references nothing in `OpenFPS.Common` outside the library's own files,
`OpenFPS.Client*`, `OpenFPS.Server`, the `Networking` and `Components` namespaces, the snapshots or
the session.

Two tests, one for before the projects exist and one for after:

- **Before (stages 0 to 6)**: `LibraryBoundaryTests.NoNewCrossings`. The test reads a checked-in
  list of library files (the ones in appendix A marked a or c) and an allowlist of crossings
  (`file -> host type -> count`, generated from `crossings.tsv`). It scans each library file's
  source for the forbidden names (`WorldSnapshot`, `EntitySnapshot`, `EntityDefinition`,
  `OpenFPS.Common.Networking`, `OpenFPS.Common.Components` except the three moved enums,
  `OpenFPS.Client.Core.Session`, `LocalPlayerState`, `ClientWorldState`, `SpatialService`,
  `WorldAudioPlayer`, `VoiceCodec`, `Speech.`, `PhysicsConstants.`, `RoadData`) and fails if any
  count is above its allowance or any file is new and not listed. The allowance only goes down;
  the survey tool regenerates it.
  As built (13.1), it binds the sources instead of scanning for names: a name list misses a `var`
  that reads a snapshot, which is how most of these files read one. It counts what `crossings.tsv`
  counts, every host type, with no list to keep.
- **After (each project exists)**: `LibraryBoundaryTests.LibraryReferencesOnlyLibrary`. For each
  library assembly, `Assembly.GetReferencedAssemblies()` must contain only the runtime, the allowed
  packages (Serilog, MemoryPack, if decided) and lower library projects. The compiler already
  refuses a type that is not referenced; this test refuses the project reference itself, which is
  what someone would add to make an error go away.
- **Statics**: a third test lists every static field of the library assemblies by reflection and
  fails on a mutable one that is not in the exception list of section 4.2.

### 9.2 Geometry stage 2, library-first

The `geometry-stage-2` branch has one commit beyond main (324ee0b1: the ground is dirt), all in the
server's `MapManager`, `MapTemplates` and a test. Nothing in `OpenFPS.Common/Geometry` yet. The
rest of stage 2 (wedges, stairs, arches, ground normals, walkable slope, four wheel rays) will add
to `Geometry/` and to `SharedMovementEngine`.

- Do migration stage 2 (the Geometry project) before geometry stage 2 adds more, or at least split
  `EntityGeometry` out of `TriangleWorldBuilder.cs` now so `Geometry/` has no entity reads at all.
- New shapes, normals, slope and ray queries go in `Geometry/` and take `SolidSpec`, `Surface` and
  plain vectors. Nothing there names `EntityDefinition`, `Components` or `Networking`.
- Player movement (`SharedMovementEngine`, `PhysicsUtils`) stays host and calls Geometry's queries.
- Wheel rays: a Geometry query (a ray down, the hit, its normal and surface) that `WheelDynamics`
  calls through a small `IGroundProbe` it is given, so the vehicle model stays in Sound without
  knowing the world type.
- Terrain (geometry stage 3), the heightfield and the voxel layer (stage 5) are new: build them in
  Geometry from the first commit.
- The ratchet test covers `Geometry/` with an allowance of zero from the day it lands.

---

## 10. Risks

- **Silent wire mismatch**: the wire hash covers Common only (stage 3). Fix in the same commit as
  the first wire type moves. Done: it covers Geometry, Acoustics and Sound but its synthesis (16.4).
- **Stale door renders**: the door fingerprint lists Common files (stage 3). The build fails loudly
  if left; move the list with the files. Done: the list is in OpenFPS.Sound, hashed by file name (16.4).
- **Branches in flight**: each move conflicts with every branch that edits a moved file. At the survey
  only `geometry-stage-2` was unmerged (merged since), but audio branches open most days. `git mv` and unchanged
  namespaces keep the conflicts to renames, which git follows when the content is unchanged, but a
  branch that edits a file and a move of the same file still need a rebase.
- **Bit-identical is not fully checkable**: renders on thread pools and anything stamped by the wall
  clock cannot be fingerprinted. The emitter stream covers the integration layer; listening covers
  the rest.
- **Internal types**: `Phonon` and several Steam Audio classes are `internal` with
  `InternalsVisibleTo` for Tests and AudioLab. Every new assembly needs the same attributes, or
  the spikes stop compiling.
- **Logging**: 12 library files log through Serilog's static `Log`. A host that does not configure
  Serilog gets no audio log; Resonance has its own `AudioLog`.
- **Statics kept as facades**: a static facade over an instance (the catalogue, the clock) works
  for one world per process. Two worlds (tests, a lab comparing settings) need the instance passed;
  until then they share.
- **The AskRoutes leak** the note reports (a cached route answer keeps an old `OpeningGraph`
  alive) gets worse with per-tile graphs; fix it before stage 6 moves the graph.

---

## 11. Decisions for Cody

1. **Five projects or four.** Five keeps FMOD and Steam Audio out of the server's references
   (recommended). Four folds Audio into Sound.
2. **Vehicle physics in Sound.** Wheel dynamics, tyres, chassis and running gear go with the sound
   models, as Resonance did (recommended), or into a later `OpenFPS.Vehicles`.
3. **open-fps's designed sounds.** `AdminGun`, `TeleporterSounds`, `HandOverSounds`: leave them in
   Sound (no cost now), or move them to a game-content project of open-fps's.
4. **MemoryPack in the library.** Keep `[MemoryPackable]` on `TransientSound` and give Sound the
   attribute package (recommended: the wire bytes stay identical), or keep a wire copy in Common and
   convert. `AcousticMap` and `SparseAcousticOctree` carry the attribute too, but nothing the survey
   found serialises them (they are not in any message); the attribute can probably go. Decided
   2026-10-10 (Cody): `TransientSound` keeps it in Sound; the attribute went from `AcousticMap` and the
   octree, and Acoustics references no MemoryPack (16.3).
5. **Logging.** Keep Serilog's static `Log` (recommended for now: no behaviour change), or put a
   small log sink on the world options.
6. **Namespaces.** Keep them while moving (recommended), and decide later whether to rename to
   `OpenFPS.Sound.*` in one commit. Done 2026-10-17 after stage 7: the library's namespaces follow its
   projects and folders (section 21).
7. **Statics.** World state becomes per-instance (clock, weather, runoff, air, traced reverb,
   talkers); settings and catalogues go behind one options object the host creates, with static
   facades kept until their last reader moves (recommended). The stricter version (no facades at
   all) costs about two more sessions.
8. **How Resonance takes it.** A git submodule pinned to tags (recommended while both engines move
   fast), or a NuGet package from a local feed.
9. **When.** Stages 0 to 2 are cheap and protect the geometry work now in progress. Stages 3 to 5
   unblock Resonance swapping its model and acoustics copies. Stages 6 and 7 are the expensive part
   and unblock swapping its world audio.
10. **Emitter spec.** A library `SourceSpec` mirroring `SoundEmitterComponent` with a field-by-field
    test (recommended), or moving the component itself into the library with its wire format.

---

## 12. Appendices

### A. Every type in scope, by file

Group a = library (with its project), b = host, c = a value both need (lives in the library). Lines are the declaration spans. A file whose types fall in more than one group has one row per group.

| File | Group | Lines | Types | Note |
|---|---|---:|---|---|
| CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs | a:Audio | 1578 | AcousticRequest, AsyncAcousticWorker |  |
| CC/AudioEngine/Acoustics/CabinWalls.cs | a:Audio | 87 | CabinWalls |  |
| CC/AudioEngine/Acoustics/EngineReflections.cs | a:Audio | 445 | EngineReflections |  |
| CC/AudioEngine/Acoustics/GroundReflection.cs | a:Audio | 94 | GroundReflection |  |
| CC/AudioEngine/Acoustics/OpeningGraph.cs | a:Audio | 78 | OpeningGraph |  |
| CC/AudioEngine/Acoustics/SpatialAcoustics.cs | a:Audio | 298 | SpatialAcoustics |  |
| CC/AudioEngine/Acoustics/VehicleShadow.cs | a:Audio | 148 | VehicleShadow |  |
| CC/AudioEngine/Core/AdminGunSynth.cs | a:Sound | 26 | AdminGunSynth | synthesis |
| CC/AudioEngine/Core/Aircraft/AircraftSynth.cs | a:Sound | 618 | AircraftSynth, BladeRow, JetStream | synthesis |
| CC/AudioEngine/Core/AmbisonicFormat.cs | a:Audio | 104 | AmbisonicFormat, AmbisonicLayout |  |
| CC/AudioEngine/Core/At44k.cs | a:Sound | 21 | At44k | synthesis |
| CC/AudioEngine/Core/AudioBank.cs | a:Audio | 54 | AudioBank |  |
| CC/AudioEngine/Core/AudioEngineFacade.cs | a:Audio | 584 | AudioEngineFacade |  |
| CC/AudioEngine/Core/AudioPhysics.cs | a:Sound | 131 | AudioPhysics | synthesis |
| CC/AudioEngine/Core/BoundaryModel.cs | a:Sound | 111 | BoundaryModel, BoundaryProbe, BoundaryTap | synthesis |
| CC/AudioEngine/Core/BrakeSqueal.cs | a:Sound | 78 | BrakeSqueal | synthesis |
| CC/AudioEngine/Core/DoorRenderCache.cs | a:Audio | 124 | DoorRenderCache | disk cache of door renders |
| CC/AudioEngine/Core/EarTimbres.cs | a:Sound | 72 | EarTimbres | synthesis |
| CC/AudioEngine/Core/Engine/BandEq.cs | a:Sound | 132 | BandEq | synthesis |
| CC/AudioEngine/Core/Engine/BayRadiation.cs | a:Sound | 98 | BayRadiation | synthesis |
| CC/AudioEngine/Core/Engine/CabinPaths.cs | a:Sound | 171 | CabinPaths | synthesis |
| CC/AudioEngine/Core/Engine/CoolingSystem.cs | a:Sound | 138 | CoolingSystem | synthesis |
| CC/AudioEngine/Core/Engine/Driveline.cs | a:Sound | 513 | DriveOrder, Driveline, Driver, DriverAction, VirtualDriver | synthesis |
| CC/AudioEngine/Core/Engine/EngineSynth.cs | a:Sound | 1770 | EngineSynth | synthesis |
| CC/AudioEngine/Core/Engine/ExhaustNetwork.cs | a:Sound | 703 | ExhaustNetwork | synthesis |
| CC/AudioEngine/Core/Engine/ExhaustRadiation.cs | a:Sound | 156 | ExhaustRadiation | synthesis |
| CC/AudioEngine/Core/Engine/IntakeNetwork.cs | a:Sound | 273 | IntakeNetwork | synthesis |
| CC/AudioEngine/Core/Engine/Waveguide.cs | a:Sound | 472 | Gas, JetNoise, Junction, OnePole, OpenEnd, Pipe, WaveLine | synthesis |
| CC/AudioEngine/Core/Nature/EarWindSynth.cs | a:Sound | 286 | EarWindSynth | synthesis |
| CC/AudioEngine/Core/Nature/EventSum.cs | a:Sound | 283 | EventSum | synthesis |
| CC/AudioEngine/Core/Nature/ExtendedSources.cs | a:Sound | 188 | ExtendedSources | synthesis |
| CC/AudioEngine/Core/Nature/FallingWaterSynth.cs | a:Sound | 731 | FallingWaterSynth | synthesis |
| CC/AudioEngine/Core/Nature/FireSynth.cs | a:Sound | 459 | FireSynth | synthesis |
| CC/AudioEngine/Core/Nature/FoliageSynth.cs | a:Sound | 470 | FoliageSynth | synthesis |
| CC/AudioEngine/Core/Nature/RainPatch.cs | a:Sound | 174 | RainLayer, RainPatch | synthesis |
| CC/AudioEngine/Core/Nature/RainSynth.cs | a:Sound | 944 | RainSynth | synthesis |
| CC/AudioEngine/Core/Nature/Resonator.cs | a:Sound | 27 | Resonator | synthesis |
| CC/AudioEngine/Core/Nature/RunningWaterSynth.Basin.cs | a:Sound | 1315 | RunningWaterSynth | synthesis |
| CC/AudioEngine/Core/Nature/ShoreReferences.cs | a:Sound | 196 | ShoreReferences | synthesis |
| CC/AudioEngine/Core/Nature/ShoreSynth.cs | a:Sound | 1291 | ShoreSynth | synthesis |
| CC/AudioEngine/Core/Nature/TextureStatistics.cs | a:Sound | 480 | TextureStatistics | synthesis |
| CC/AudioEngine/Core/Pneumatics/AirSystem.cs | a:Sound | 259 | AirPort, AirSystem | synthesis |
| CC/AudioEngine/Core/Rail/ElectricDrive.cs | a:Sound | 120 | ElectricDrive | synthesis |
| CC/AudioEngine/Core/Rail/RailNoise.cs | a:Sound | 348 | BogieVoice, TrackResponse | synthesis |
| CC/AudioEngine/Core/Rail/SteamFrontEnd.cs | a:Sound | 169 | SteamFrontEnd | synthesis |
| CC/AudioEngine/Core/Rail/TrainSynth.cs | a:Sound | 354 | BodyDrum, FanNoise, TrainSynth | synthesis |
| CC/AudioEngine/Core/ReportMeasure.cs | a:Sound | 132 | ReportMeasure, ReportMeasurement | synthesis |
| CC/AudioEngine/Core/Signals/ChimeHorn.cs | a:Sound | 271 | ChimeHorn | synthesis |
| CC/AudioEngine/Core/Signals/ElectricHorn.cs | a:Sound | 398 | ElectricHorn | synthesis |
| CC/AudioEngine/Core/Signals/ElectronicSiren.cs | a:Sound | 229 | ElectronicSiren | synthesis |
| CC/AudioEngine/Core/Signals/HeadShadow.cs | a:Sound | 49 | HeadShadow | synthesis |
| CC/AudioEngine/Core/Signals/Modes.cs | a:Sound | 43 | Mode | synthesis |
| CC/AudioEngine/Core/Signals/SteamWhistle.cs | a:Sound | 180 | SteamWhistle | synthesis |
| CC/AudioEngine/Core/Signals/StruckBell.cs | a:Sound | 193 | StruckBell | synthesis |
| CC/AudioEngine/Core/Thunder.cs | a:Sound | 901 | Thunder | synthesis |
| CC/AudioEngine/Core/TransientSynth.cs | a:Sound | 263 | TransientSynth | synthesis |
| CC/AudioEngine/Core/VehicleSynth.cs | a:Sound | 617 | VehicleRender, VehicleSynth | synthesis |
| CC/AudioEngine/Core/VoiceManager.cs | a:Audio | 420 | IVoiceSink, ScoredCandidate, VoiceManager |  |
| CC/AudioEngine/Core/WeaponSynth.cs | a:Sound | 295 | WeaponProfile, WeaponSynth | synthesis |
| CC/AudioEngine/Core/WetTyres.cs | a:Sound | 323 | WetTyres | synthesis |
| CC/AudioEngine/Core/Yard/SmallMachineSynth.cs | a:Sound | 351 | SmallMachineSynth | synthesis |
| CC/AudioEngine/Data/AcousticPathData.cs | c:Audio | 52 | AcousticPathData | the source description the host fills |
| CC/AudioEngine/Data/SpatialEmitter.cs | c:Audio | 299 | EmitterType, SpatialEmitter, SynthWaveType | the source description the host fills |
| CC/AudioEngine/Fmod/BoundaryProximityProcessor.cs | a:Audio | 266 | BoundaryProximityProcessor, BoundaryVoiceState |  |
| CC/AudioEngine/Fmod/DspFault.cs | a:Audio | 131 | DspCallback, DspFault |  |
| CC/AudioEngine/Fmod/EarStage.cs | a:Audio | 164 | EarProcessor, EarVoiceState |  |
| CC/AudioEngine/Fmod/EarWindVoice.cs | a:Audio | 114 | EarWindProcessor, EarWindState |  |
| CC/AudioEngine/Fmod/EngineProcessor.cs | a:Audio | 2444 | EchoDiffuser, EchoProcessor, EngineEchoState, EngineProcessor, EngineTapState, EngineVoiceState, SoftCeiling, SourceClock, TapProcessor |  |
| CC/AudioEngine/Fmod/EngineRenderPool.cs | a:Audio | 113 | EngineRenderPool |  |
| CC/AudioEngine/Fmod/FmodAudioProvider.Ear.cs | a:Audio | 5760 | FmodAudioProvider |  |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs | a:Audio | 208 | FmodHelpers, FmodResourceManager, MathHelper, Rolloff, SoundLoadState |  |
| CC/AudioEngine/Fmod/FmodDebugLog.cs | a:Audio | 49 | FmodDebugLog |  |
| CC/AudioEngine/Fmod/GranularBank.cs | a:Audio | 183 | GranularBank |  |
| CC/AudioEngine/Fmod/GranularProcessor.cs | a:Audio | 241 | GranularProcessor, GranularVoiceState |  |
| CC/AudioEngine/Fmod/IAudioProvider.cs | a:Audio | 200 | IAudioProvider, VoiceLevel |  |
| CC/AudioEngine/Fmod/MachineProcessor.cs | a:Audio | 562 | AircraftVoiceState, BellVoiceState, HornVoiceState, IRenderedVoice, MachineProcessor, MachineVoiceState, PhysicalVoiceState, SirenVoiceState |  |
| CC/AudioEngine/Fmod/MasterDither.cs | a:Audio | 105 | MasterDither |  |
| CC/AudioEngine/Fmod/MasterLimiter.cs | a:Audio | 313 | MasterLimiter, TruePeakLimiter |  |
| CC/AudioEngine/Fmod/MasterTap.cs | a:Audio | 165 | MasterTap |  |
| CC/AudioEngine/Fmod/MixerQuality.cs | a:Audio | 151 | MixerQuality |  |
| CC/AudioEngine/Fmod/NatureVoices.cs | a:Audio | 394 | FireVoiceState, FoliageVoiceState, NaturePlaceState, NatureVoiceState, PlacedNatureVoice, WaterFeatureVoice, WaterTapState, WaterVoiceState |  |
| CC/AudioEngine/Fmod/NonFinite.cs | a:Audio | 112 | IGuardedUnit, NonFinite, NonFiniteUnit |  |
| CC/AudioEngine/Fmod/OwnVoice.cs | a:Audio | 247 | OwnVoiceProcessor, OwnVoiceRing, OwnVoiceTap |  |
| CC/AudioEngine/Fmod/RailVoice.cs | a:Audio | 106 | TrainTapState, TrainVoiceState |  |
| CC/AudioEngine/Fmod/RainVoices.cs | a:Audio | 164 | RainFeed, RainFeeds, RainVoiceState |  |
| CC/AudioEngine/Fmod/SynthProcessor.cs | a:Audio | 188 | SynthProcessor, SynthVoiceState |  |
| CC/AudioEngine/Fmod/TakeLevels.cs | a:Audio | 106 | TakeLevels |  |
| CC/AudioEngine/Fmod/TalkerVoice.cs | a:Audio | 39 | Talkers |  |
| CC/AudioEngine/Fmod/TalkerVoice.cs | a:Audio | 179 | TalkerStream | plays decoded voice-chat PCM; the codec is host-side |
| CC/AudioEngine/SteamAudio/AcousticGeometry.cs | a:Audio | 141 | AcousticGeometry |  |
| CC/AudioEngine/SteamAudio/AmbiAxes.cs | a:Audio | 46 | AmbiAxes |  |
| CC/AudioEngine/SteamAudio/AmbisonicBedDsp.cs | a:Audio | 221 | AmbisonicBedDsp, AmbisonicBedState |  |
| CC/AudioEngine/SteamAudio/DiffuseLate.cs | a:Audio | 345 | DiffuseLateConvolver, DiffuseLateIr, DiffuseLateNoise |  |
| CC/AudioEngine/SteamAudio/EarDecorrelator.cs | a:Audio | 152 | DiffuseBranch, EarDecorrelator |  |
| CC/AudioEngine/SteamAudio/EarlyCopies.cs | a:Audio | 154 | EarlyCopies |  |
| CC/AudioEngine/SteamAudio/HrtfBands.cs | a:Audio | 75 | HrtfBands |  |
| CC/AudioEngine/SteamAudio/LateField.cs | a:Audio | 276 | LateField |  |
| CC/AudioEngine/SteamAudio/LateTail.cs | a:Audio | 426 | Fft, LateTailConvolver, LateTailIr, SdmTailIr, SharedInputConvolver |  |
| CC/AudioEngine/SteamAudio/Phonon.cs | a:Native | 575 | Phonon | Steam Audio bindings |
| CC/AudioEngine/SteamAudio/SmoothTail.cs | a:Audio | 602 | SmoothTail |  |
| CC/AudioEngine/SteamAudio/SteamAudioDsp.cs | a:Audio | 374 | SteamAudioDsp, SteamAudioVoiceState |  |
| CC/AudioEngine/SteamAudio/SteamAudioScene.cs | a:Audio | 441 | SteamAudioScene |  |
| CC/AudioEngine/SteamAudio/SteamAudioSimulator.cs | a:Audio | 535 | SteamAudioSimulator |  |
| CC/AudioEngine/SteamAudio/TileSceneSet.cs | a:Audio | 219 | TileSceneSet |  |
| CC/AudioEngine/SteamAudio/TracedEchoes.cs | a:Audio | 464 | TracedEchoDsp, TracedEchoRig, TracedEchoes |  |
| CC/AudioEngine/SteamAudio/TracedReverb.cs | a:Audio | 674 | TracedReverb, TracedReverbSet |  |
| CC/AudioEngine/SteamAudio/TracedReverbDsp.cs | a:Audio | 757 | DiffuseTail, PreDelay, TracedReverbDsp, TracedReverbState |  |
| CC/BeaconAids.cs | b | 561 | BeaconAids | client game |
| CC/BirdLife.cs | b | 400 | BirdLife | SPLIT: species choice and calling go to Sound/Audio; the habitat survey reads entities |
| CC/ClientAudioSystem.cs | b | 4078 | ClientAudioSystem | SPLIT: the host-neutral audio world goes to Audio, the snapshot adapter stays |
| CC/ClientGeometry.cs | b | 202 | ClientGeometry | open-fps's geometry adapter (entities to TriangleWorld) |
| CC/ClientWorldState.cs | b | 1162 | ClientWorldState | client game |
| CC/DrivingAids.cs | b | 565 | DrivingAids | client game |
| CC/FmodNative/fmod.cs | a:Native | 3886 | ADVANCEDSETTINGS, ASYNCREADINFO, ATTRIBUTES_3D, CB_3D_ROLLOFF_CALLBACK, CHANNELCONTROL_CALLBACK, CHANNELCONTROL_CALLBACK_TYPE, CHANNELCONTROL_DSP_INDEX, CHANNELCONTROL_TYPE, CHANNELMASK, CHANNELORDER, CONSTANTS, CPU_U... | FMOD bindings |
| CC/FmodNative/fmod_dsp.cs | a:Native | 901 | COMPLEX, DSP_ALLOC_FUNC, DSP_BUFFER_ARRAY, DSP_CHANNELMIX, DSP_CHANNELMIX_OUTPUT, DSP_CHORUS, DSP_COMPRESSOR, DSP_CONVOLUTION_REVERB, DSP_CREATE_CALLBACK, DSP_DELAY, DSP_DESCRIPTION, DSP_DFT_FFTREAL_FUNC, DSP_DFT_IFFT... | FMOD bindings |
| CC/FmodNative/fmod_errors.cs | a:Native | 92 | Error | FMOD bindings |
| CC/FmodNative/fmod_studio.cs | a:Native | 2187 | ADVANCEDSETTINGS, BANK_INFO, BUFFER_INFO, BUFFER_USAGE, Bank, Bus, COMMANDCAPTURE_FLAGS, COMMANDREPLAY_CREATE_INSTANCE_CALLBACK, COMMANDREPLAY_FLAGS, COMMANDREPLAY_FRAME_CALLBACK, COMMANDREPLAY_LOAD_BANK_CALLBACK, COM... | FMOD bindings |
| CC/LocalPlayerState.cs | b | 156 | LocalPlayerState | client game |
| CC/NamedPlaces.cs | b | 32 | NamedPlaces | client game |
| CC/NearDrops.cs | a:Audio | 307 | DropBank, NearDrops |  |
| CC/Platform/BackgroundPriority.cs | a:Native | 54 | BackgroundPriority | thread priority (libc) |
| CC/Platform/NativeAudioLibraries.cs | a:Native | 62 | NativeAudioLibraries | finds libfmod/libphonon |
| CC/Platform/VoiceCodec.cs | b | 27 | VoiceCodec |  |
| CC/RainField.cs | a:Audio | 401 | RainField |  |
| CC/RainField.cs | a:Audio | 698 | RainSurvey | reads entities to find roofs and gutters: becomes a reader of the world input |
| CC/Services/SoundMappingService.cs | b | 146 | SoundMappingService |  |
| CC/SpatialService.cs | b | 769 | SpatialService | SPLIT: ray and occlusion queries go to Acoustics over the geometry input; entity lookups stay |
| CC/StrideAccumulator.cs | b | 328 | StepSlope, StrideAccumulator | client game |
| CC/WorldAudioPlayer.cs | b | 1577 | WorldAudioPlayer | SPLIT: one-off sounds and echoes go to Audio, WorldAudioEvent decoding stays |
| Common/AcousticConstants.cs | a:Acoustics | 180 | AcousticConstants |  |
| Common/AcousticMap.cs | a:Acoustics | 38 | AcousticMap, OpeningFrame |  |
| Common/AcousticRegistry.cs | a:Acoustics | 299 | AcousticRegistry, MaterialProperties | materials |
| Common/AdminGun.cs | a:Sound | 447 | AdminGun | models and presets |
| Common/AdminGun.cs | c:Sound | 12 | AdminGunMode |  |
| Common/Aircraft.cs | a:Sound | 391 | AircraftPower, AircraftProfile, BladeRowSpec, GasTurbineSpec, LandingGearSpec | models and presets |
| Common/Applause.cs | a:Sound | 496 | Applause | models and presets |
| Common/Applause.cs | c:Sound | 1 | CrowdApplause |  |
| Common/AudioClock.cs | a:Sound | 7 | AudioClock | becomes an instance the host passes in |
| Common/AudioEmission.cs | a:Acoustics | 79 | AudioEmission |  |
| Common/AudioEvents.cs | b | 31 | WorldAudioEvent | network message carrying a TransientSound |
| Common/AudioEvents.cs | c:Sound | 109 | SoundCharacter, TransientSound |  |
| Common/Ballistics.cs | a:Sound | 91 | Ballistics | models and presets |
| Common/Birds.cs | a:Sound | 90 | BirdHabitat, BirdSpecies | models and presets |
| Common/BoxColumns.cs | a:Geometry | 41 | BoxColumns |  |
| Common/Breathing.cs | a:Sound | 88 | Breathing | models and presets |
| Common/Breathing.cs | c:Sound | 1 | Breath |  |
| Common/BulletFlyby.cs | a:Sound | 529 | BulletFlyby, FlightSample | models and presets |
| Common/BulletImpact.cs | a:Sound | 1007 | BulletImpact | models and presets |
| Common/CarDoor.cs | a:Sound | 184 | CarDoor | models and presets |
| Common/CarWindow.cs | a:Sound | 631 | CarWindow | models and presets |
| Common/Chassis.cs | a:Sound | 276 | AxleSpec, BrakeKind, ChassisSpec, RoadSurfaces, TyreSize | models and presets |
| Common/Components.cs | b | 286 | AcousticComponent, ColliderComponent, EntityType, IdentityComponent, MaterialComponent, PortalComponent, RegionComponent, SoundEmitterComponent, Transform | entity model |
| Common/Components.cs | c:Geometry | 1 | ColliderShape |  |
| Common/Components.cs | c:Sound | 1 | WeatherType |  |
| Common/Components.cs | c:Sound | 1 | PlaybackMode | an enum the emitter component and the voices share |
| Common/DesignedSoundKit.cs | a:Sound | 147 | DesignedSoundKit | models and presets |
| Common/Diffraction.cs | a:Acoustics | 289 | Diffraction |  |
| Common/DoorKnock.cs | a:Sound | 47 | DoorKnock | models and presets |
| Common/DoorPhysics.cs | a:Sound | 556 | DoorPhysics | models and presets |
| Common/Doors.cs | a:Sound | 302 | DoorAcoustics, DoorEvents, DoorSound, DoorSoundKind | models and presets |
| Common/Doors.cs | c:Sound | 17 | DoorKind | stored in DoorComponent |
| Common/EarWind.cs | a:Sound | 200 | EarCover, EarWind, EarWindAtEars, EarWindListener | models and presets |
| Common/EarlyReflections.cs | a:Acoustics | 716 | EarlyReflections |  |
| Common/ElevatorDoor.cs | a:Sound | 509 | ElevatorDoor | models and presets |
| Common/Enclosure.cs | a:Acoustics | 579 | Enclosure |  |
| Common/Engines.cs | a:Sound | 2346 | CamLobe, CrossoverKind, EngineLayout, EngineProfile, ExhaustSpec, FuelType, Induction, IntakeSpec, MechanicalSpec, MufflerKind, MufflerSpec, ValveSpec | models and presets |
| Common/ExternalBallistics.cs | a:Sound | 275 | Air, BulletState, ExternalBallistics, FlightPoint | bullet flight; the server flies rounds with it too |
| Common/Footsteps.cs | a:Sound | 853 | Footstep, Footsteps, Shoe | models and presets |
| Common/Geometry/Bvh.cs | a:Geometry | 176 | BvhBuilder, BvhNode |  |
| Common/Geometry/GeometryPiece.cs | a:Geometry | 530 | AcceptAll, ExceptOwners, GeometryCrossing, GeometryPiece, GeometryTriangle, IGeometryFilter, PieceColumns, RayFaces, SolidRecord, SolidRef, SolidSpec, Ties |  |
| Common/Geometry/MoverPoses.cs | a:Geometry | 9 | MoverPoses |  |
| Common/Geometry/SolidContact.cs | a:Geometry | 242 | SolidContact |  |
| Common/Geometry/Surfaces.cs | a:Geometry | 149 | Construction, GeometryLayers, MeshAsset, ShapeLibrary, Surface, SurfaceFlags |  |
| Common/Geometry/TriangleGeometry.cs | a:Geometry | 4 | TriangleGeometry |  |
| Common/Geometry/TriangleWorld.cs | a:Geometry | 643 | GeometryHit, GeometryInstance, TriangleWorld |  |
| Common/Geometry/TriangleWorldBuilder.cs | a:Geometry | 229 | GeometryRole, TriangleWorldBuilder |  |
| Common/Geometry/TriangleWorldBuilder.cs | b | 56 | EntityGeometry | open-fps's entities to SolidSpec: the adapter half of TriangleWorldBuilder.cs |
| Common/GeometryUtils.cs | a:Geometry | 580 | GeometryUtils, MathHelper |  |
| Common/Glass.cs | a:Sound | 205 | GlassBreak, GlassEvent, GlassEventKind, GlassKind, GlassPane, GlassType, GlazedPart | models and presets |
| Common/GlassDoor.cs | a:Sound | 1005 | GlassDoor | models and presets |
| Common/GlassFracture.cs | a:Sound | 1497 | GlassFracture | models and presets |
| Common/HandOverSounds.cs | a:Sound | 151 | HandOverSounds | models and presets |
| Common/Hearing/BandAnalyser.cs | a:Sound | 288 | BandAnalyser, LiveBands | the ear |
| Common/Hearing/EarModel.cs | a:Sound | 59 | EarModel | the ear |
| Common/Hearing/EqualLoudness.cs | a:Sound | 73 | EqualLoudness | the ear |
| Common/Hearing/LoudnessCompensation.cs | a:Sound | 120 | LoudnessCompensation | the ear |
| Common/Hearing/Timbre.cs | a:Sound | 257 | Timbre | the ear |
| Common/Hearing/ZwickerLoudness.cs | a:Sound | 177 | ZwickerLoudness | the ear |
| Common/Honk.cs | a:Sound | 98 | Honk | models and presets |
| Common/ImageSource.cs | a:Acoustics | 567 | ImageSource, ReflectingSurface, Reflection |  |
| Common/ImpactAcoustics.cs | a:Sound | 152 | GlassSound, ImpactAcoustics | models and presets |
| Common/KnobDoor.cs | a:Sound | 1276 | KnobDoor | models and presets |
| Common/Lightning.cs | a:Sound | 431 | LightningChannel, LightningPhysics, LightningSchedule, StormSky | models and presets |
| Common/Lightning.cs | c:Sound | 8 | FlashKind |  |
| Common/Lightning.cs | c:Sound | 39 | LightningStrike | the flash the server sends |
| Common/Localisation.cs | a:Acoustics | 43 | Localisation |  |
| Common/LockCylinder.cs | a:Sound | 580 | LockCylinder | models and presets |
| Common/Loudness.cs | a:Sound | 412 | Loudness | the loudness law |
| Common/Machines.cs | a:Sound | 620 | MachineDefinition, MachineModels, MachinePart, MachineRegistry | models and presets |
| Common/Messages.cs | b | 100 | EntityDefinition, EntityState | network |
| Common/Messages.cs | c:Sound | 40 | WheelState | a sound value in the network namespace |
| Common/ModelLibrary.cs | a:Sound | 285 | ModelLibrary | models and presets |
| Common/NatureModels.cs | a:Sound | 363 | FireSpec, FoliageSpec, LeafKind, WaterFallSpec, WaterFeatureSpec, WaterSurface, WaterTapSpec | models and presets |
| Common/OpeningRoutes.cs | a:Acoustics | 2004 | OpeningRoutes |  |
| Common/PanelAcoustics.cs | a:Acoustics | 154 | PanelAcoustics |  |
| Common/PerfProbe.cs | a:Geometry | 137 | PerfProbe | diagnostics timer; lowest project so every layer can use it |
| Common/PhysicsConstants.cs | b | 114 | PhysicsConstants | player movement |
| Common/PhysicsUtils.cs | b | 293 | PhysicsUtils | player movement |
| Common/Pneumatics.cs | a:Sound | 179 | AirPortSpec, AirSystemSpec | models and presets |
| Common/Precipitation.cs | a:Sound | 326 | Hydrometeors, ParticleSpectrum | models and presets |
| Common/Precipitation.cs | c:Sound | 13 | PrecipitationKind |  |
| Common/Precipitation.cs | c:Sound | 10 | Precipitation | weather value in the snapshot |
| Common/PushBarDoor.cs | a:Sound | 899 | PushBarDoor | models and presets |
| Common/Rain.cs | a:Sound | 274 | DropSizeTable, RainCategory, Rainfall | models and presets |
| Common/RainSurfaces.cs | a:Sound | 451 | RainPlate, RainSurfaceKind, RainSurfaces | models and presets |
| Common/Ricochet.cs | a:Sound | 544 | Ricochet, Slug | models and presets |
| Common/RoadWater.cs | a:Sound | 229 | RoadDrainageSpec, RoadTexture, RoadWaterLaw | models and presets |
| Common/RoadWater.cs | c:Sound | 157 | PuddleField |  |
| Common/RoadWater.cs | c:Sound | 134 | RoadWater | server-advanced store sent whole; the sound reads depths |
| Common/Roads.cs | b | 21 | RoadData | map data |
| Common/RoomAcoustics.cs | a:Acoustics | 106 | RoomAcoustics |  |
| Common/RunningGear.cs | a:Sound | 448 | RunningGear | models and presets |
| Common/RunningWater.cs | a:Sound | 620 | FallFeed, FlowBasin, FlowCavity, FlowChannel, FlowFall, FlowInlet, FlowLayout, FlowObstacles, FlowTap, Hydraulics, RunningWaterSpec | models and presets |
| Common/Runoff.cs | a:Sound | 76 | Runoff | models and presets |
| Common/ShapedNoise.cs | a:Sound | 89 | ShapedNoise |  |
| Common/Signals.cs | a:Sound | 850 | ChimeBellSpec, ChimeHornSpec, DoorChimeSpec, ElectricHornKind, ElectricHornSpec, ElectricHornUnitSpec, SirenController, SirenMode, SirenSpec, StruckBellSpec, WhistleBellSpec, WhistleSpec | models and presets |
| Common/SlidingDoor.cs | a:Sound | 1416 | SlidingDoor | models and presets |
| Common/SmallMachines.cs | a:Sound | 322 | CasingSpec, CompressorSpec, CuttingSpec, GovernorSpec, MowerDeckSpec, SmallMachineSpec | models and presets |
| Common/SparseAcousticOctree.cs | a:Acoustics | 131 | BoxContainment, SparseAcousticOctree |  |
| Common/SpatialGrid.cs | a:Geometry | 295 | SpatialGrid |  |
| Common/Spectrum.cs | a:Sound | 195 | Spectrum |  |
| Common/Speech/Speech.cs | b | 269 | Speech | open-fps's recorded lines; Loudness reads its levels |
| Common/Systems/AcousticVolumeGenerator.cs | a:Acoustics | 385 | AcousticVolumeGenerator | regions and openings from the solids |
| Common/Systems/FaceOpenings.cs | a:Acoustics | 392 | FaceOpenings | regions and openings from the solids |
| Common/TeleporterSounds.cs | a:Sound | 175 | TeleporterSounds | models and presets |
| Common/Tiles.cs | c:Geometry | 16 | TileKey | a tile of the world; the tile scenes key on it |
| Common/Trains.cs | a:Sound | 613 | ConsistEntry, ElectricDriveSpec, RailTraction, RailTractionSpec, RailVehicleSpec, SleeperKind, SteamLocoSpec, TrackSpec, TrainLayout, TrainProfile, WheelsetSpec | models and presets |
| Common/TyreFriction.cs | a:Sound | 75 | TyreFriction | models and presets |
| Common/UpdateThrottle.cs | b | 41 | UpdateThrottle | client loop |
| Common/VehicleBody.cs | a:Sound | 627 | BodyMode, BodyResonator, VehicleBody | models and presets |
| Common/VehicleCabin.cs | a:Sound | 98 | VehicleCabin | models and presets |
| Common/Vehicles.cs | a:Sound | 1604 | ElectricFanSpec, EngineBaySpec, FanClutchSpec, Gearbox, TyreProfile, VehicleProfile | models and presets |
| Common/WallTransmission.cs | a:Acoustics | 185 | AcousticBands, WallBuild, WallTransmission |  |
| Common/Waves.cs | a:Sound | 594 | HullSpec, ShoreFace, ShoreGeometry, ShoreSediment, ShoreSpec, WaterBody, WindWaves | models and presets |
| Common/WeaponHandling.cs | a:Sound | 537 | HandlingSpec, WeaponHandling | models and presets |
| Common/Weapons.cs | c:Sound | 209 | WeaponRegistry | content registry both read |
| Common/Weapons.cs | c:Sound | 211 | FireMode, WeaponAction, WeaponDefinition, WeaponFeed | weapon numbers the sound reads |
| Common/WheelDynamics.cs | a:Sound | 822 | MagicCurve, WheelDynamics | models and presets |
| Common/Wind.cs | a:Sound | 274 | WindField, WindWeather | models and presets |
| Common/Wind.cs | c:Sound | 64 | WindAir | the wind the server sends |
| Common/WindModel.cs | a:Sound | 51 | WindModel | models and presets |
| Common/WoodChorus.cs | a:Sound | 161 | WoodChorus | models and presets |
| Common/WorldSnapshot.cs | b | 99 | EntitySnapshot, WorldSnapshot | snapshots |

### B. Every library-to-host reference

| Library file | Host type | Refs | Lines |
|---|---|---:|---|
| CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs | WorldSnapshot | 36 | 35, 148, 254, 280, 376, 520, 696, 785, 795, 824, 847, 908, 972, 1013, 1023, 1137, 1139, 1149, 1152, 1204, 1295, 1301, 1308, 1314, 1324, 1348, 1373, 1374, 1385, 1390 |
| CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs | EntitySnapshot | 10 | 1124, 1126, 1139, 1141, 1142, 1143, 1152, 1153 |
| CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs | Components.Transform | 3 | 1126, 1142 |
| CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs | Components.RegionComponent | 1 | 796 |
| CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs | Networking.EntityDefinition | 1 | 1121 |
| CC/AudioEngine/Acoustics/CabinWalls.cs | EntitySnapshot | 12 | 31, 33, 34, 36, 41, 54, 56, 70, 73, 81, 83 |
| CC/AudioEngine/Acoustics/CabinWalls.cs | Networking.EntityDefinition | 2 | 33, 56 |
| CC/AudioEngine/Acoustics/CabinWalls.cs | Components.SoundEmitterComponent | 2 | 33, 56 |
| CC/AudioEngine/Acoustics/CabinWalls.cs | Components.Transform | 2 | 73 |
| CC/AudioEngine/Acoustics/CabinWalls.cs | WorldSnapshot | 2 | 81, 83 |
| CC/AudioEngine/Acoustics/EngineReflections.cs | WorldSnapshot | 3 | 153, 157, 158 |
| CC/AudioEngine/Acoustics/OpeningGraph.cs | Networking.EntityDefinition | 15 | 21, 22, 23, 63, 67, 68, 70, 71 |
| CC/AudioEngine/Acoustics/OpeningGraph.cs | Components.PortalComponent | 12 | 23, 67, 71, 85, 89, 90 |
| CC/AudioEngine/Acoustics/OpeningGraph.cs | WorldSnapshot | 9 | 26, 29, 40, 42, 46, 55, 58, 62, 74 |
| CC/AudioEngine/Acoustics/OpeningGraph.cs | EntitySnapshot | 7 | 29, 30, 62, 63, 69 |
| CC/AudioEngine/Acoustics/OpeningGraph.cs | Components.Transform | 5 | 68, 69 |
| CC/AudioEngine/Acoustics/OpeningGraph.cs | Components.ColliderComponent | 2 | 22, 70 |
| CC/AudioEngine/Acoustics/SpatialAcoustics.cs | WorldSnapshot | 30 | 33, 36, 92, 95, 102, 103, 133, 137, 142, 146, 148, 152, 158, 169, 174, 177, 189, 219, 220, 226, 251, 302, 307, 309, 311 |
| CC/AudioEngine/Acoustics/SpatialAcoustics.cs | EntitySnapshot | 15 | 36, 37, 177, 179, 180, 182, 311, 312 |
| CC/AudioEngine/Acoustics/SpatialAcoustics.cs | SpatialService | 8 | 19, 21, 23, 25, 195, 253, 256, 307 |
| CC/AudioEngine/Acoustics/SpatialAcoustics.cs | Components.RegionComponent | 5 | 226, 229, 231 |
| CC/AudioEngine/Acoustics/SpatialAcoustics.cs | Components.EntityType | 4 | 36, 311 |
| CC/AudioEngine/Acoustics/SpatialAcoustics.cs | Components.Transform | 4 | 36, 180, 311 |
| CC/AudioEngine/Acoustics/SpatialAcoustics.cs | Networking.EntityDefinition | 2 | 36, 311 |
| CC/AudioEngine/Acoustics/SpatialAcoustics.cs | NamedPlaces | 2 | 303 |
| CC/AudioEngine/Acoustics/VehicleShadow.cs | EntitySnapshot | 6 | 50, 52, 53, 57 |
| CC/AudioEngine/Acoustics/VehicleShadow.cs | Networking.EntityDefinition | 3 | 53, 54, 55 |
| CC/AudioEngine/Acoustics/VehicleShadow.cs | WorldSnapshot | 2 | 46, 50 |
| CC/AudioEngine/Acoustics/VehicleShadow.cs | Components.ColliderComponent | 2 | 54, 55 |
| CC/AudioEngine/Acoustics/VehicleShadow.cs | Components.Transform | 2 | 57 |
| CC/AudioEngine/Fmod/EngineProcessor.cs | RoadData | 2 | 1388 |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs | Components.PortalComponent | 12 | 1559, 1561, 1562, 4562, 4563, 4564, 4568, 4571 |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs | Components.RegionComponent | 7 | 2287, 2293, 2302, 2306, 2320, 4595 |
| CC/AudioEngine/Fmod/TalkerVoice.cs | Platform.VoiceCodec | 16 | 50, 55, 56, 101, 169, 170, 190 |
| CC/AudioEngine/SteamAudio/EarlyCopies.cs | WorldAudioPlayer | 17 | 75, 76, 80, 81, 83, 91, 94, 98, 107, 110 |
| CC/AudioEngine/SteamAudio/SteamAudioScene.cs | Networking.EntityDefinition | 9 | 118, 119, 124, 127, 128, 130, 131 |
| CC/AudioEngine/SteamAudio/SteamAudioScene.cs | EntitySnapshot | 5 | 116, 118, 130, 131 |
| CC/AudioEngine/SteamAudio/SteamAudioScene.cs | Components.ColliderComponent | 3 | 119, 128 |
| CC/AudioEngine/SteamAudio/SteamAudioScene.cs | WorldSnapshot | 2 | 112, 116 |
| CC/AudioEngine/SteamAudio/SteamAudioScene.cs | Components.Transform | 2 | 130 |
| CC/AudioEngine/SteamAudio/SteamAudioScene.cs | Components.AcousticComponent | 2 | 131 |
| CC/AudioEngine/SteamAudio/SteamAudioScene.cs | Components.SoundEmitterComponent | 1 | 124 |
| CC/AudioEngine/SteamAudio/SteamAudioScene.cs | Components.MaterialComponent | 1 | 130 |
| CC/RainField.cs | EntitySnapshot | 35 | 146, 636, 640, 641, 642, 651, 652, 653, 656, 657, 659, 661, 662, 664, 669, 671, 682, 683, 685, 698, 700, 709, 719, 720, 726, 728, 732, 734, 737, 796 |
| CC/RainField.cs | WorldSnapshot | 21 | 171, 628, 631, 634, 636, 640, 646, 648, 649, 651, 659, 793, 795, 796, 798, 799 |
| CC/RainField.cs | Networking.EntityDefinition | 19 | 641, 652, 653, 662, 671, 672, 673, 675, 677, 694, 700, 701, 715, 728 |
| CC/RainField.cs | Components.Transform | 10 | 642, 657, 664, 683, 685, 709, 719, 720, 732, 734 |
| CC/RainField.cs | Components.ColliderComponent | 7 | 641, 652, 672, 673, 715, 728 |
| CC/RainField.cs | Components.EntityType | 4 | 641, 652 |
| CC/RainField.cs | Components.AcousticComponent | 4 | 677, 694 |
| CC/RainField.cs | Components.MaterialComponent | 2 | 653, 675 |
| CC/RainField.cs | Components.SoundEmitterComponent | 2 | 662, 701 |
| Common/AcousticMap.cs | Components.RegionComponent | 1 | 19 |
| Common/AcousticMap.cs | Components.PortalComponent | 1 | 22 |
| Common/AudioEmission.cs | EntitySnapshot | 7 | 72, 74, 75, 76, 91, 93 |
| Common/AudioEmission.cs | Networking.EntityDefinition | 4 | 40, 43, 46, 47 |
| Common/AudioEmission.cs | Components.Transform | 4 | 75, 76, 93 |
| Common/AudioEmission.cs | Components.SoundEmitterComponent | 3 | 43, 46, 47 |
| Common/Breathing.cs | PhysicsConstants | 2 | 72 |
| Common/EarWind.cs | PhysicsConstants | 2 | 136 |
| Common/ExternalBallistics.cs | PhysicsConstants | 2 | 303 |
| Common/Glass.cs | PhysicsConstants | 6 | 145, 154, 187 |
| Common/Hearing/EarModel.cs | Speech | 2 | 42 |
| Common/Loudness.cs | Speech | 8 | 234, 246, 249 |
| Common/Messages.cs | Networking.EntityState | 2 | 480 |
| Common/OpeningRoutes.cs | Components.RegionComponent | 15 | 325, 326, 339, 450, 451, 456, 457, 458, 686, 691 |
| Common/RoadWater.cs | RoadData | 12 | 437, 444, 446, 451, 455, 467, 468, 497, 504, 516, 525, 550 |
| Common/RoomAcoustics.cs | Components.RegionComponent | 15 | 73, 76, 87, 90, 95, 108, 109, 121, 124, 127, 129, 131, 138 |
| Common/Systems/AcousticVolumeGenerator.cs | Networking.EntityDefinition | 50 | 27, 40, 44, 45, 70, 71, 73, 75, 76, 77, 78, 85, 87, 91, 111, 113, 115, 116, 123, 131, 140, 141, 146, 149, 255, 261, 263, 264, 265, 266, 268, 269, 270, 271 |
| Common/Systems/AcousticVolumeGenerator.cs | Components.RegionComponent | 28 | 40, 49, 50, 51, 52, 53, 59, 70, 71, 73, 85, 87, 91, 188, 214, 216, 264, 279, 283, 284, 317, 340, 386, 391 |
| Common/Systems/AcousticVolumeGenerator.cs | Components.PortalComponent | 26 | 113, 115, 116, 146, 147, 148, 179, 231, 268, 271, 289, 300, 301, 350 |
| Common/Systems/AcousticVolumeGenerator.cs | Components.Transform | 12 | 45, 77, 78, 91, 123, 131, 141, 149, 269, 270 |
| Common/Systems/AcousticVolumeGenerator.cs | Components.ColliderComponent | 3 | 263, 266 |
| Common/Systems/AcousticVolumeGenerator.cs | Components.SoundEmitterComponent | 1 | 265 |
| Common/WheelDynamics.cs | RoadData | 2 | 290 |

### C. Every static

#### T7a. Written from outside their own type

Reads and writes are counted per reference: lib = library code, host = host projects, test = Tests and AudioLab. "*" marks a writer in Tests or AudioLab.

| Static | Kind | Declared | Reads lib/host/test | Writes lib/host/test | Writers outside its type |
|---|---|---|---|---|---|
| Loudness.DynamicRangeCompression | settable | Common/Loudness.cs:142 | 6/2/27 | 0/3/22 | AudioLab.Spikes.GlassSpike*, AudioLab.Spikes.ThunderSpike*, AudioLab.Spikes.WeatherWindSpike*, ClientRunner, GtkClientProgram, HeardLevel... |
| WindField.Weather | settable | Common/Wind.cs:42 | 12/1/0 | 3/1/20 | AudioLab.Spikes.CabinSpike*, AudioLab.Spikes.DistantWoodsSpike*, AudioLab.Spikes.GameLevelsSpike*, AudioLab.Spikes.RunningWaterSpike*, Au... |
| Hearing.EarModel.ListeningLevelDb | settable | Common/Hearing/EarModel.cs:35 | 2/9/10 | 0/6/8 | AudioLab.Spikes.GameLevelsSpike*, ClientSettings, ListeningCalibration, Tests.EarModelTests*, Tests.ListeningCalibrationTests* |
| Core.Engine.EngineSynth.ValveJetNoise | assignable | CC/AudioEngine/Core/Engine/EngineSynth.cs:441 | 1/1/1 | 0/2/6 | Fmod.TapBalanceSpike*, Session.ClientGameSession, Tests.ValveFlowSwitch* |
| Hearing.EarModel.Enabled | settable | Common/Hearing/EarModel.cs:21 | 8/1/8 | 0/2/6 | AudioLab.Spikes.GameLevelsSpike*, ListeningCalibration, Tests.EarModelTests* |
| SteamAudio.SmoothTail.FromFiftyMs | assignable | CC/AudioEngine/SteamAudio/SmoothTail.cs:94 | 2/0/2 | 0/0/4 | Fmod.ClapRoomSpike*, Fmod.EarlyTailSpike*, Fmod.TailSteadySpike* |
| Core.Engine.CabinPaths.Enabled | assignable | CC/AudioEngine/Core/Engine/CabinPaths.cs:38 | 2/0/2 | 0/0/4 | AudioLab.Spikes.CabinSpike*, Tests.CabinPathsTests* |
| Runoff.Held | assignable | Common/Runoff.cs:38 | 1/0/0 | 0/0/5 | AudioLab.Spikes.RunningWaterSpike* |
| Core.DoorRenderCache.Folder | assignable | CC/AudioEngine/Core/DoorRenderCache.cs:43 | 2/0/1 | 0/0/3 | AudioLab.Spikes.PrerenderDoorsSpike*, Tests.DoorPrewarmTests* |
| OpeningRoutes.ReverseGridOrderForParity | assignable | Common/OpeningRoutes.cs:416 | 2/0/0 | 0/0/4 | SteamAudio.GeometryParitySpike* |
| WindField.MeanSpeed | settable | Common/Wind.cs:71 | 0/1/5 | 0/0/3 | AudioLab.Spikes.NatureSpike*, AudioLab.Spikes.TextureSpike* |
| Fmod.FmodAudioProvider.CabinDb | assignable | CC/AudioEngine/Fmod/FmodAudioProvider.cs:1725 | 1/1/0 | 0/1/1 | AudioLab.Spikes.CabinSpike*, Session.ClientGameSession |
| Fmod.FmodAudioProvider.TracedEchoesOn | assignable | CC/AudioEngine/Fmod/FmodAudioProvider.cs:1652 | 2/0/0 | 0/3/0 | Session.ClientGameSession |
| KnobDoor.StemFolder | assignable | Common/KnobDoor.cs:113 | 3/0/1 | 0/0/2 | <top-level:AudioLab/Program.cs>*, AudioLab.Spikes.KnobRefSpike* |
| PerfProbe.Enabled | assignable | Common/PerfProbe.cs:26 | 6/0/0 | 0/0/3 | Tests.HotPathTests* |
| SlidingDoor.StemFolder | assignable | Common/SlidingDoor.cs:59 | 3/0/4 | 0/0/2 | <top-level:AudioLab/Program.cs>*, AudioLab.Spikes.PatioRefSpike* |
| Core.Engine.EngineSynth.DebugSoloTailpipe | assignable | CC/AudioEngine/Core/Engine/EngineSynth.cs:1743 | 1/0/2 | 0/0/2 | Fmod.EngineOrderSpike* |
| Fmod.FmodAudioProvider.TailDb | assignable | CC/AudioEngine/Fmod/FmodAudioProvider.cs:1712 | 4/1/2 | 0/2/0 | Session.ClientGameSession |
| EarlyReflections.FlutterTrace | assignable | Common/EarlyReflections.cs:663 | 3/0/0 | 0/0/2 | Tests.FlutterTests* |
| Geometry.TriangleGeometry.Enabled | assignable | Common/Geometry/TriangleGeometry.cs:13 | 3/8/0 | 0/0/2 | SteamAudio.GeometryParitySpike* |
| KnobDoor.PinTrace | assignable | Common/KnobDoor.cs:115 | 1/0/2 | 1/0/2 | <top-level:AudioLab/Program.cs>* |
| Acoustics.AsyncAcousticWorker.TraceProvenance | assignable | CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs:163 | 3/0/0 | 0/0/1 | SteamAudio.PopHuntSpike* |
| Core.DoorRenderCache.ShippedFolder | assignable | CC/AudioEngine/Core/DoorRenderCache.cs:46 | 1/0/0 | 0/0/1 | AudioLab.Spikes.PrerenderDoorsSpike* |
| Core.Engine.CabinPaths.LabOnePlace | assignable | CC/AudioEngine/Core/Engine/CabinPaths.cs:99 | 1/0/0 | 0/0/1 | AudioLab.Spikes.CabinSpike* |
| Core.Engine.EngineSynth.DebugLegacyDiesel | assignable | CC/AudioEngine/Core/Engine/EngineSynth.cs:1734 | 2/0/0 | 0/0/1 | Fmod.VehicleSpike* |
| Core.Engine.EngineSynth.DebugRigidValves | assignable | CC/AudioEngine/Core/Engine/EngineSynth.cs:1738 | 1/0/0 | 0/0/1 | Fmod.EngineOrderSpike* |
| Core.Nature.ExtendedSources.Enabled | assignable | CC/AudioEngine/Core/Nature/ExtendedSources.cs:37 | 2/0/2 | 0/0/1 | AudioLab.Spikes.WideSourcesSpike* |
| Core.Nature.ExtendedSources.ForceSpread | assignable | CC/AudioEngine/Core/Nature/ExtendedSources.cs:67 | 2/0/2 | 0/0/1 | AudioLab.Spikes.WideSourcesSpike* |
| Core.Nature.ExtendedSources.LayoutScale | assignable | CC/AudioEngine/Core/Nature/ExtendedSources.cs:64 | 6/0/0 | 0/0/1 | AudioLab.Spikes.WideSourcesSpike* |
| Fmod.EngineVoiceState.LabAlignProbe | assignable | CC/AudioEngine/Fmod/EngineProcessor.cs:880 | 2/0/0 | 0/0/1 | AudioLab.Spikes.CabinSpike* |
| Fmod.FmodAudioProvider.CopiesDb | assignable | CC/AudioEngine/Fmod/FmodAudioProvider.cs:1715 | 2/1/2 | 0/1/0 | Session.ClientGameSession |
| SteamAudio.DiffuseTail.LateEarVelvet | assignable | CC/AudioEngine/SteamAudio/TracedReverbDsp.cs:330 | 1/0/0 | 0/0/1 | Fmod.TailSteadySpike* |
| SteamAudio.TracedReverb.LabProbeSeconds | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:125 | 2/0/0 | 0/0/1 | Fmod.ClapRoomSpike* |
| SteamAudio.TracedReverb.OneChannelLate | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:119 | 1/0/0 | 0/0/1 | Fmod.ClapRoomSpike* |
| SteamAudio.TracedReverb.RawTail | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:116 | 3/0/0 | 0/0/1 | Fmod.ClapRoomSpike* |
| SteamAudio.TracedReverb.SimulatedType | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:46 | 1/0/0 | 0/0/1 | SteamAudio.TracedReverbSpike* |
| SteamAudio.TracedReverbDsp.LabNoPreDelay | assignable | CC/AudioEngine/SteamAudio/TracedReverbDsp.cs:619 | 1/0/0 | 0/0/1 | Fmod.ClapRoomSpike* |
| RainField.RoofRidesWithHead | assignable | CC/RainField.cs:981 | 1/0/0 | 0/0/1 | AudioLab.Spikes.CabinSpike* |
| ElevatorDoor.StemFolder | assignable | Common/ElevatorDoor.cs:52 | 3/0/0 | 0/0/1 | AudioLab.Spikes.DoorModelsSpike* |
| GlassDoor.StemFolder | assignable | Common/GlassDoor.cs:90 | 3/0/3 | 0/0/1 | AudioLab.Spikes.DoorModelsSpike* |
| KnobDoor.KeeperBendsStrike | assignable | Common/KnobDoor.cs:109 | 1/0/0 | 0/0/1 | <top-level:AudioLab/Program.cs>* |
| LockCylinder.StemFolder | assignable | Common/LockCylinder.cs:55 | 3/0/0 | 0/0/1 | AudioLab.Spikes.DoorModelsSpike* |
| OpeningRoutes.DebugOverTheTop | assignable | Common/OpeningRoutes.cs:419 | 2/0/0 | 0/0/1 | SteamAudio.GeometryParitySpike* |
| PushBarDoor.StemFolder | assignable | Common/PushBarDoor.cs:49 | 3/0/0 | 0/0/1 | <top-level:AudioLab/Program.cs>* |
| WindField.Turbulence | settable | Common/Wind.cs:91 | 0/0/1 | 0/0/1 | AudioLab.Spikes.NatureSpike* |
| Core.AudioPhysics.CurrentAirCelsius | settable | CC/AudioEngine/Core/AudioPhysics.cs:28 | 1/0/0 | 1/0/0 | Fmod.FmodAudioProvider |
| Core.AudioPhysics.CurrentSpeedOfSound | settable | CC/AudioEngine/Core/AudioPhysics.cs:18 | 4/14/4 | 1/0/0 | Fmod.FmodAudioProvider |
| Fmod.MixerQuality.MixerRate | settable | CC/AudioEngine/Fmod/MixerQuality.cs:62 | 36/4/10 | 1/0/0 | Fmod.FmodAudioProvider |

#### T7b. Reassigned by their own type

Reads and writes are counted per reference: lib = library code, host = host projects, test = Tests and AudioLab. "*" marks a writer in Tests or AudioLab.

| Static | Kind | Declared | Reads lib/host/test | Writes lib/host/test | Writers outside its type |
|---|---|---|---|---|---|
| FMOD.StringHelper.encoders | assignable | CC/FmodNative/fmod.cs:3993 | 5/0/0 | 1/0/0 |  |
| Core.AudioPhysics._current | assignable | CC/AudioEngine/Core/AudioPhysics.cs:23 | 0/0/0 | 2/0/0 |  |
| Core.AudioPhysics._currentCelsius | assignable | CC/AudioEngine/Core/AudioPhysics.cs:33 | 0/0/0 | 2/0/0 |  |
| Core.DoorRenderCache._pruned | assignable | CC/AudioEngine/Core/DoorRenderCache.cs:49 | 0/0/0 | 1/0/0 |  |
| Fmod.DspFault._count | assignable | CC/AudioEngine/Fmod/DspFault.cs:133 | 0/0/0 | 2/0/0 |  |
| Fmod.DspFault._first | assignable | CC/AudioEngine/Fmod/DspFault.cs:134 | 0/0/0 | 2/0/0 |  |
| Fmod.EarProcessor._nonFiniteOther | assignable | CC/AudioEngine/Fmod/EarStage.cs:134 | 0/0/0 | 1/0/0 |  |
| Fmod.EarWindProcessor._nonFiniteOther | assignable | CC/AudioEngine/Fmod/EarWindVoice.cs:68 | 0/0/0 | 1/0/0 |  |
| Fmod.EchoProcessor._nonFiniteOther | assignable | CC/AudioEngine/Fmod/EngineProcessor.cs:2354 | 0/0/0 | 1/0/0 |  |
| Fmod.EngineProcessor._nonFiniteOther | assignable | CC/AudioEngine/Fmod/EngineProcessor.cs:2443 | 0/0/0 | 1/0/0 |  |
| Fmod.EngineTapState.AlignedBlocks | assignable | CC/AudioEngine/Fmod/EngineProcessor.cs:2150 | 0/0/1 | 1/0/0 |  |
| Fmod.EngineTapState.UnalignedBlocks | assignable | CC/AudioEngine/Fmod/EngineProcessor.cs:2150 | 0/0/1 | 1/0/0 |  |
| Fmod.EngineVoiceState.GlobalStarves | assignable | CC/AudioEngine/Fmod/EngineProcessor.cs:278 | 3/1/0 | 1/0/0 |  |
| Fmod.FmodAudioProvider._lateLawKNow | assignable | CC/AudioEngine/Fmod/FmodAudioProvider.cs:1888 | 1/0/0 | 1/0/0 |  |
| Fmod.FmodAudioProvider._sendDropsOnWrongBus | assignable | CC/AudioEngine/Fmod/FmodAudioProvider.cs:2517 | 2/0/0 | 1/0/0 |  |
| Fmod.FmodAudioProvider._tailLeanNow | assignable | CC/AudioEngine/Fmod/FmodAudioProvider.cs:1888 | 1/0/0 | 1/0/0 |  |
| Fmod.FmodAudioProvider._tracedEchoIds | assignable | CC/AudioEngine/Fmod/FmodAudioProvider.cs:1655 | 3/0/0 | 2/0/0 |  |
| Fmod.GranularProcessor._nonFiniteOther | assignable | CC/AudioEngine/Fmod/GranularProcessor.cs:65 | 0/0/0 | 1/0/0 |  |
| Fmod.MachineProcessor._nonFiniteOther | assignable | CC/AudioEngine/Fmod/MachineProcessor.cs:600 | 0/0/0 | 1/0/0 |  |
| Fmod.MasterDither._callback | assignable | CC/AudioEngine/Fmod/MasterDither.cs:29 | 1/0/0 | 1/0/0 |  |
| Fmod.MasterLimiter._callback | assignable | CC/AudioEngine/Fmod/MasterLimiter.cs:285 | 1/0/0 | 1/0/0 |  |
| Fmod.MasterTap._callback | assignable | CC/AudioEngine/Fmod/MasterTap.cs:35 | 1/0/0 | 1/0/0 |  |
| Fmod.MixerQuality._mixerRate | assignable | CC/AudioEngine/Fmod/MixerQuality.cs:63 | 1/0/0 | 1/0/0 |  |
| Fmod.NonFinite.Blocks | assignable | CC/AudioEngine/Fmod/NonFinite.cs:49 | 0/0/2 | 1/0/0 |  |
| Fmod.NonFinite._head | assignable | CC/AudioEngine/Fmod/NonFinite.cs:47 | 0/0/0 | 2/0/0 |  |
| Fmod.NonFinite._read | assignable | CC/AudioEngine/Fmod/NonFinite.cs:47 | 3/0/0 | 2/0/0 |  |
| Fmod.OwnVoiceProcessor._nonFiniteOther | assignable | CC/AudioEngine/Fmod/OwnVoice.cs:218 | 0/0/0 | 1/0/0 |  |
| Fmod.PhysicalVoiceState.GlobalStarves | assignable | CC/AudioEngine/Fmod/MachineProcessor.cs:238 | 1/1/0 | 1/0/0 |  |
| Fmod.SynthProcessor._nonFiniteOther | assignable | CC/AudioEngine/Fmod/SynthProcessor.cs:56 | 0/0/0 | 1/0/0 |  |
| Fmod.TapProcessor._nonFiniteOther | assignable | CC/AudioEngine/Fmod/EngineProcessor.cs:2266 | 0/0/0 | 1/0/0 |  |
| Fmod.FmodDebugLog._held | assignable | CC/AudioEngine/Fmod/FmodDebugLog.cs:28 | 1/0/0 | 1/0/0 |  |
| Fmod.FmodDebugLog._out | assignable | CC/AudioEngine/Fmod/FmodDebugLog.cs:29 | 2/0/0 | 1/0/0 |  |
| SteamAudio.AmbisonicBedDsp._nonFiniteOther | assignable | CC/AudioEngine/SteamAudio/AmbisonicBedDsp.cs:79 | 0/0/0 | 1/0/0 |  |
| SteamAudio.DiffuseLateNoise._shared | assignable | CC/AudioEngine/SteamAudio/DiffuseLate.cs:106 | 1/0/0 | 1/0/0 |  |
| SteamAudio.EarlyCopies._bandShare | assignable | CC/AudioEngine/SteamAudio/EarlyCopies.cs:133 | 0/0/0 | 2/0/0 |  |
| SteamAudio.Phonon._simdLevel | assignable | CC/AudioEngine/SteamAudio/Phonon.cs:92 | 2/0/0 | 1/0/0 |  |
| SteamAudio.TracedEchoDsp._nonFiniteCapture | assignable | CC/AudioEngine/SteamAudio/TracedEchoes.cs:352 | 0/0/0 | 1/0/0 |  |
| SteamAudio.TracedEchoDsp._nonFiniteMix | assignable | CC/AudioEngine/SteamAudio/TracedEchoes.cs:352 | 0/0/0 | 1/0/0 |  |
| SteamAudio.TracedEchoes.Current | assignable | CC/AudioEngine/SteamAudio/TracedEchoes.cs:45 | 2/0/0 | 2/0/0 |  |
| SteamAudio.TracedReverb.Current | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:30 | 1/0/0 | 2/0/0 |  |
| SteamAudio.TracedReverbSet._cabin | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:629 | 9/0/0 | 4/0/0 |  |
| SteamAudio.TracedReverbSet._cabinPreset | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:627 | 1/0/0 | 2/0/0 |  |
| SteamAudio.TracedReverbSet._cabinScene | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:628 | 6/0/0 | 3/0/0 |  |
| SteamAudio.TracedReverbSet._context | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:531 | 5/0/0 | 2/0/0 |  |
| SteamAudio.TracedReverbSet._echoes | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:534 | 2/0/0 | 2/0/0 |  |
| SteamAudio.TracedReverbSet._late | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:535 | 2/0/0 | 2/0/0 |  |
| SteamAudio.TracedReverbSet._listener | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:533 | 5/0/0 | 2/0/0 |  |
| SteamAudio.TracedReverbSet._reconfigure | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:580 | 2/0/0 | 1/0/0 |  |
| SteamAudio.TracedReverbSet._riding | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:630 | 1/0/0 | 3/0/0 |  |
| SteamAudio.TracedReverbSet._scene | assignable | CC/AudioEngine/SteamAudio/TracedReverb.cs:532 | 2/0/0 | 2/0/0 |  |
| AcousticRegistry._registry | assignable | Common/AcousticRegistry.cs:61 | 9/0/0 | 1/0/0 |  |
| CarWindow._down | assignable | Common/CarWindow.cs:126 | 0/0/0 | 1/0/0 |  |
| CarWindow._up | assignable | Common/CarWindow.cs:126 | 0/0/0 | 1/0/0 |  |
| Geometry.MoverPoses._version | assignable | Common/Geometry/MoverPoses.cs:13 | 0/0/0 | 2/0/0 |  |
| Geometry.TriangleWorld._versions | assignable | Common/Geometry/TriangleWorld.cs:90 | 0/0/0 | 2/0/0 |  |
| Hearing.EarModel._enabled | assignable | Common/Hearing/EarModel.cs:26 | 0/0/0 | 2/0/0 |  |
| Hearing.EarModel._listening | assignable | Common/Hearing/EarModel.cs:40 | 0/0/0 | 2/0/0 |  |
| Loudness._compression | assignable | Common/Loudness.cs:151 | 0/0/0 | 2/0/0 |  |
| MachineRegistry._authored | assignable | Common/Machines.cs:175 | 7/0/0 | 3/0/0 |  |
| MachineRegistry._loadedFrom | assignable | Common/Machines.cs:234 | 2/0/0 | 2/0/0 |  |
| ModelLibrary._authored | assignable | Common/ModelLibrary.cs:81 | 5/0/0 | 3/0/0 |  |
| ModelLibrary._loadedFrom | assignable | Common/ModelLibrary.cs:83 | 2/0/0 | 2/0/0 |  |
| PerfProbe._lastReportStamp | assignable | Common/PerfProbe.cs:37 | 0/0/0 | 3/0/0 |  |
| Runoff._last | assignable | Common/Runoff.cs:34 | 2/0/0 | 3/0/0 |  |
| Runoff._rain | assignable | Common/Runoff.cs:33 | 0/0/0 | 3/0/0 |  |
| WindField._weather | assignable | Common/Wind.cs:47 | 0/0/0 | 2/0/0 |  |

#### T7c. Caches their own type fills

Reads and writes are counted per reference: lib = library code, host = host projects, test = Tests and AudioLab. "*" marks a writer in Tests or AudioLab.

| Static | Kind | Declared | Reads lib/host/test | Writes lib/host/test | Writers outside its type |
|---|---|---|---|---|---|
| Core.EarTimbres._byFolder | contents | CC/AudioEngine/Core/EarTimbres.cs:25 | 1/0/0 | 2/0/0 |  |
| Core.EarTimbres._bySound | contents | CC/AudioEngine/Core/EarTimbres.cs:24 | 2/0/0 | 2/0/0 |  |
| Core.EarTimbres._pending | contents | CC/AudioEngine/Core/EarTimbres.cs:26 | 1/0/0 | 2/0/0 |  |
| Core.Engine.CabinPaths._layouts | contents | CC/AudioEngine/Core/Engine/CabinPaths.cs:101 | 0/0/0 | 1/0/0 |  |
| Core.Nature.EarWindSynth.NoiseTables | contents | CC/AudioEngine/Core/Nature/EarWindSynth.cs:216 | 0/0/0 | 1/0/0 |  |
| Core.Nature.ExtendedSources._layouts | contents | CC/AudioEngine/Core/Nature/ExtendedSources.cs:69 | 0/0/0 | 1/0/0 |  |
| Core.Nature.RainSynth.SprayNorms | contents | CC/AudioEngine/Core/Nature/RainSynth.cs:659 | 0/0/0 | 1/0/0 |  |
| Core.Thunder._lineResponses | contents | CC/AudioEngine/Core/Thunder.cs:676 | 0/0/0 | 1/0/0 |  |
| Core.VehicleSynth.RollingFilters._byRate | contents | CC/AudioEngine/Core/VehicleSynth.cs:302 | 0/0/0 | 1/0/0 |  |
| Fmod.NonFinite._kinds | array | CC/AudioEngine/Fmod/NonFinite.cs:44 | 2/0/0 | 1/0/0 |  |
| Fmod.NonFinite._names | array | CC/AudioEngine/Fmod/NonFinite.cs:45 | 1/0/0 | 1/0/0 |  |
| Fmod.NonFinite._regions | array | CC/AudioEngine/Fmod/NonFinite.cs:46 | 1/0/0 | 1/0/0 |  |
| Fmod.TakeLevels.Banks | contents | CC/AudioEngine/Fmod/TakeLevels.cs:32 | 0/0/0 | 1/0/0 |  |
| Fmod.TakeLevels.Gains | contents | CC/AudioEngine/Fmod/TakeLevels.cs:33 | 1/0/0 | 1/0/0 |  |
| Fmod.Talkers._all | contents | CC/AudioEngine/Fmod/TalkerVoice.cs:218 | 2/0/0 | 3/0/0 |  |
| SteamAudio.SteamAudioScene.EmbreeDevices | contents | CC/AudioEngine/SteamAudio/SteamAudioScene.cs:38 | 3/0/0 | 1/0/0 |  |
| SteamAudio.TracedReverbSet.Rooms | contents | CC/AudioEngine/SteamAudio/TracedReverb.cs:536 | 6/0/0 | 3/0/0 |  |
| SteamAudio.TracedReverbSet._retiredCabins | contents | CC/AudioEngine/SteamAudio/TracedReverb.cs:671 | 4/0/0 | 4/0/0 |  |
| AudioEmission._presetOffsets | contents | Common/AudioEmission.cs:69 | 1/0/0 | 1/0/0 |  |
| ExternalBallistics._zeroCache | contents | Common/ExternalBallistics.cs:179 | 1/0/0 | 1/0/0 |  |
| GlassFracture._kernels | contents | Common/GlassFracture.cs:1481 | 0/0/0 | 1/0/0 |  |
| Hearing.BandAnalyser._byRate | contents | Common/Hearing/BandAnalyser.cs:56 | 0/0/0 | 1/0/0 |  |
| Loudness._unknownCartridges | contents | Common/Loudness.cs:419 | 1/0/0 | 1/0/0 |  |
| MachineRegistry._assembled | contents | Common/Machines.cs:296 | 0/0/0 | 4/0/0 |  |
| MagicCurve.Cache | contents | Common/WheelDynamics.cs:21 | 0/0/0 | 1/0/0 |  |
| PerfProbe._entries | contents | Common/PerfProbe.cs:36 | 2/0/0 | 3/0/0 |  |
| VehicleProfile._cache | contents | Common/Vehicles.cs:766 | 0/0/0 | 1/0/0 |  |
| WeaponRegistry._byId | contents | Common/Weapons.cs:345 | 3/0/0 | 1/0/0 |  |
| WindField._held | contents | Common/Wind.cs:62 | 2/0/0 | 2/0/0 |  |

#### T7d. Assignable, never written after start

Reads and writes are counted per reference: lib = library code, host = host projects, test = Tests and AudioLab. "*" marks a writer in Tests or AudioLab.

| Static | Kind | Declared | Reads lib/host/test | Writes lib/host/test | Writers outside its type |
|---|---|---|---|---|---|
| Core.Nature.ExtendedSources.TreePlaces | assignable | CC/AudioEngine/Core/Nature/ExtendedSources.cs:52 | 1/0/1 | 0/0/0 |  |
| Core.WetTyres.BowDb | assignable | CC/AudioEngine/Core/WetTyres.cs:69 | 1/0/0 | 0/0/0 |  |
| Core.WetTyres.BowHighHz | assignable | CC/AudioEngine/Core/WetTyres.cs:70 | 2/0/0 | 0/0/0 |  |
| Core.WetTyres.BowLowHz | assignable | CC/AudioEngine/Core/WetTyres.cs:70 | 2/0/0 | 0/0/0 |  |
| Core.WetTyres.BrightnessExponent | assignable | CC/AudioEngine/Core/WetTyres.cs:56 | 1/0/0 | 0/0/0 |  |
| Core.WetTyres.CabinCornerHz | assignable | CC/AudioEngine/Core/WetTyres.cs:79 | 1/0/0 | 0/0/0 |  |
| Core.WetTyres.CabinDb | assignable | CC/AudioEngine/Core/WetTyres.cs:79 | 1/0/0 | 0/0/0 |  |
| Core.WetTyres.EjectionDb | assignable | CC/AudioEngine/Core/WetTyres.cs:46 | 1/0/0 | 0/0/0 |  |
| Core.WetTyres.EjectionHighHz | assignable | CC/AudioEngine/Core/WetTyres.cs:55 | 1/0/0 | 0/0/0 |  |
| Core.WetTyres.EjectionLowHz | assignable | CC/AudioEngine/Core/WetTyres.cs:52 | 2/0/0 | 0/0/0 |  |
| Core.WetTyres.FallbackDrops | assignable | CC/AudioEngine/Core/WetTyres.cs:75 | 1/0/0 | 0/0/0 |  |
| Core.WetTyres.GrooveModulation | assignable | CC/AudioEngine/Core/WetTyres.cs:58 | 1/0/0 | 0/0/0 |  |
| Core.WetTyres.ImpactDb | assignable | CC/AudioEngine/Core/WetTyres.cs:63 | 1/0/0 | 0/0/0 |  |
| Core.WetTyres.ImpactRiseSeconds | assignable | CC/AudioEngine/Core/WetTyres.cs:65 | 2/0/0 | 0/0/0 |  |
| Core.WetTyres.ImpactTailSeconds | assignable | CC/AudioEngine/Core/WetTyres.cs:65 | 2/0/0 | 0/0/0 |  |
| Core.WetTyres.ImpactsPerSecond | assignable | CC/AudioEngine/Core/WetTyres.cs:61 | 1/0/0 | 0/0/0 |  |
| Core.WetTyres.SpeedExponent | assignable | CC/AudioEngine/Core/WetTyres.cs:50 | 1/0/0 | 0/0/0 |  |
| Core.WetTyres.SplashDb | assignable | CC/AudioEngine/Core/WetTyres.cs:74 | 1/0/0 | 0/0/0 |  |
| Core.WetTyres.WaterExponent | assignable | CC/AudioEngine/Core/WetTyres.cs:48 | 1/0/0 | 0/0/0 |  |
| SteamAudio.SteamAudioScene.Defaults.SceneSettings | assignable | CC/AudioEngine/SteamAudio/SteamAudioScene.cs:455 | 0/0/0 | 0/0/0 |  |
| WindField.FromDegrees | settable | Common/Wind.cs:78 | 0/0/0 | 0/0/0 |  |

#### T7e. Tables filled once (115)

AcousticBands.HighThirdsHz, AcousticBands.LowThirdsHz, AcousticBands.MidThirdsHz, AdminGun.Chord, AdminGun.Modes, AudioClock._clock, BulletImpact._stuff, CarDoor.BoomDb, CarDoor.DetentShape, CarDoor.Edges, CarDoor.HandleShape, CarDoor.HandleSteps, CarDoor.SettleSteps, CarDoor.SlamHits, CarDoor.SlamShape, CarDoor.UnlatchShape, CarWindow.BetweenDb, CarWindow.BottomDb, CarWindow.TopDb, Core.BoundaryModel.ProbeDirections, Core.Engine.BandEq.Centres, Core.Nature.EventSum.PulseTable, Core.Nature.RainSynth.ClusterScales, Core.Nature.RainSynth.PerClass, Core.Nature.ShoreReferences.FittedKeys, Core.Nature.ShoreReferences.Octaves, Core.Nature.ShoreReferences.Rows, Core.Nature.ShoreReferences.WaveformKurtosis, Core.Nature.TextureStatistics.Keys, Core.Nature.TextureStatistics.ModulationCentres, Core.Nature.TextureStatistics.ReferenceRows, Core.Nature.TextureStatistics.Regions, Core.ReportMeasure.OctaveCentres, Core.Signals.StruckBell.Plate, Core.Thunder.ScatterBands, DoorKnock.Shape, DoorKnock.T60, DropSizeTable.ClassEdgesMm, ElevatorDoor.Sim.PeakNames, ExternalBallistics.Cd, ExternalBallistics.Mach, Fmod.OwnVoiceRing.Shared, Fmod.RainFeeds.Feed, Fmod.TruePeakLimiter.Phases, Geometry.ShapeLibrary.BoxCorners, Geometry.ShapeLibrary.BoxTriangles, Geometry.ShapeLibrary.OneSurface, Geometry.TriangleWorld.Empty, GlassDoor.JambStops, GlassDoor.Sim.PeakNames, GlassFracture.FreeBeam, GlassFracture.FreeSquare, GlassKind.Annealed, GlassKind.Doors, GlassKind.Tempered, Hearing.EqualLoudness.AlphaF, Hearing.EqualLoudness.F, Hearing.EqualLoudness.Lu, Hearing.EqualLoudness.Tf, Hearing.LoudnessCompensation.FitWeight, Hearing.LoudnessCompensation.Solve, Hearing.Timbre.AnsiNormalSpectrumLevel, Hearing.Timbre.Speech, Hearing.ZwickerLoudness.A0, Hearing.ZwickerLoudness.Centres, Hearing.ZwickerLoudness.Dcb, Hearing.ZwickerLoudness.Ddf, Hearing.ZwickerLoudness.Dll, Hearing.ZwickerLoudness.Ltq, Hearing.ZwickerLoudness.Rap, Hearing.ZwickerLoudness.Rns, Hearing.ZwickerLoudness.Usl, Hearing.ZwickerLoudness.Zup, KnobDoor.HingeHeights, KnobDoor.Sim.PeakNames, LockCylinder.Sim.PeakNames, ModelLibrary.BuiltIn, ModelLibrary.Types, PushBarDoor.CaseAirHz, PushBarDoor.SilencerHeights, PushBarDoor.Sim.PeakNames, RainPlate.SpectrumCumulative, RainPlate.SpectrumMagnitude, RainSurvey.RingEdges, Ricochet.Harmonics, Ricochet._faces, RoadDrainageSpec.Default, RoadSurfaces.ByName, RoadSurfaces.Table, RoadWaterLaw.Table, RoomAcoustics.FaceNames, Runoff.Rungs, Runoff._held, ShapedNoise.Centres, SlidingDoor.Sim.PatchPoints, SlidingDoor.Sim.PatchWeights, SlidingDoor.Sim.PeakNames, SlidingDoor.Sim.ones, Spectrum.BandEdges, SteamAudio.DiffuseTail.Dodecahedron, SteamAudio.SmoothTail.EdgesHz, SteamAudio.SmoothTail.SegmentEdges, SteamAudio.SteamAudioScene._corner, SteamAudio.SteamAudioScene._faceIdx, Systems.FaceOpenings.Faces, WeaponHandling.Centres, WeaponRegistry.Akm, WeaponRegistry.Ar15, WeaponRegistry.Glock, WeaponRegistry.M700, WeaponRegistry.Revolver357, WeaponRegistry.ServicePistol, WeaponRegistry.Shotgun, WindField.Eddies, WindWeather.Default

#### T7f. Per-thread scratch (32)

EarlyReflections._chain, EarlyReflections._flFaces, EarlyReflections._flHits, EarlyReflections._flImages, EarlyReflections._hits, EarlyReflections._images, EarlyReflections._legIndex, EarlyReflections._legSolids, EarlyReflections._local, EarlyReflections._localIndex, EarlyReflections._mirrorScratch, EarlyReflections._mirrors, EarlyReflections._pairScratch, EarlyReflections._planeList, EarlyReflections._planes, Enclosure._casts, Enclosure._nearby, Enclosure._openness, Enclosure._opennessScene, Fmod.DspCallback._cachedClock, Fmod.DspCallback._cachedClockTable, Fmod.DspCallback._cachedGet, Fmod.DspCallback._cachedTable, Geometry.TriangleWorld.Scratch._solids, Hearing.LiveBands.t_analyser, Hearing.LiveBands.t_window, MachineRegistry._assembling, OpeningRoutes.Scratch._current, OpeningRoutes.SolidGrid._threadMark, OpeningRoutes.SolidGrid._threadStamp, OpeningRoutes.SolidGrid._threadStampFor, OpeningRoutes.TileIndex._refs

### D. Files and environment

#### T9a. Files and directories

| Where | Type | Kind | Code |
|---|---|---|---|
| CC/AudioEngine/Core/AudioBank.cs:16 | Core.AudioBank | Directory.Exists | `if (!Directory.Exists(basePath)) return;` |
| CC/AudioEngine/Core/AudioBank.cs:18 | Core.AudioBank | Path.GetFullPath | `string fullBasePath = Path.GetFullPath(basePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);` |
| CC/AudioEngine/Core/AudioBank.cs:19 | Core.AudioBank | Directory.GetFiles | `var files = Directory.GetFiles(fullBasePath, "*.*", SearchOption.AllDirectories) .Where(f => f.EndsWith(".wav") \|\| f.EndsWith(".ogg") \...` |
| CC/AudioEngine/Core/AudioBank.cs:20 | Core.AudioBank | path literal | `var files = Directory.GetFiles(fullBasePath, "*.*", SearchOption.AllDirectories) .Where(f => f.EndsWith(".wav") \|\| f.EndsWith(".ogg") \...` |
| CC/AudioEngine/Core/AudioBank.cs:24 | Core.AudioBank | Path.GetFullPath | `string fullPath = Path.GetFullPath(file);` |
| CC/AudioEngine/Core/AudioEngineFacade.cs:78 | Core.AudioEngineFacade | AppDomain.BaseDirectory | `string audioPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ASSETS", "SOUNDS");` |
| CC/AudioEngine/Core/DoorRenderCache.cs:47 | Core.DoorRenderCache | AppContext.BaseDirectory | `public static string ShippedFolder { get; set; } = Path.Combine(AppContext.BaseDirectory, "ASSETS", "rendercache", Name);` |
| CC/AudioEngine/Core/DoorRenderCache.cs:56 | Core.DoorRenderCache | Environment.GetFolderPath | `string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);` |
| CC/AudioEngine/Core/DoorRenderCache.cs:79 | Core.DoorRenderCache | File.Exists | `if (!File.Exists(path)) continue;` |
| CC/AudioEngine/Core/DoorRenderCache.cs:80 | Core.DoorRenderCache | File.OpenRead | `using var r = new BinaryReader(File.OpenRead(path));` |
| CC/AudioEngine/Core/DoorRenderCache.cs:112 | Core.DoorRenderCache | Directory.CreateDirectory | `Directory.CreateDirectory(dir);` |
| CC/AudioEngine/Core/DoorRenderCache.cs:116 | Core.DoorRenderCache | File.Create | `using (var w = new BinaryWriter(File.Create(tmp))) { float peak = 0f; foreach (float v in pcm) if (float.IsFinite(v)) peak = MathF.Max(pe...` |
| CC/AudioEngine/Core/DoorRenderCache.cs:129 | Core.DoorRenderCache | File.Move | `File.Move(tmp, path, overwrite: true);` |
| CC/AudioEngine/Core/DoorRenderCache.cs:142 | Core.DoorRenderCache | Directory.GetParent | `var parent = Directory.GetParent(dir);` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:110 | Fmod.FmodResourceManager | native load: createSound | `RESULT res = _system.createSound(bytes, MODE.OPENMEMORY \| MODE.OPENRAW \| MODE._3D \| Rolloff.Mode \| MODE.LOOP_OFF, ref info, out FMOD....` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:138 | Fmod.FmodResourceManager | native load: createSound | `RESULT res = _system.createSound(pcm16Mono, MODE.OPENMEMORY \| MODE.OPENRAW \| MODE._3D \| Rolloff.Mode \| MODE.LOOP_OFF, ref info, out F...` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:201 | Fmod.FmodResourceManager | File.Exists | `if (!File.Exists(path)) { string[] extensions = { ".wav", ".ogg", ".mp3" }; bool found = false; foreach (var ext in extensions) { if (Fil...` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:203 | Fmod.FmodResourceManager | path literal | `string[] extensions = { ".wav", ".ogg", ".mp3" };` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:205 | Fmod.FmodResourceManager | File.Exists | `if (File.Exists(path + ext)) { path = path + ext; found = true; break; }` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:216 | Fmod.FmodResourceManager | native load: createSound | `RESULT res = _system.createSound(path, mode, out sound);` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:1214 | Fmod.FmodAudioProvider | native load: iplHRTFCreate | `if (Phonon.iplHRTFCreate(_saContext, ref au, ref hs, out _saHrtf) != Phonon.IPL_STATUS_SUCCESS) { Log.Warning("Steam Audio: HRTF create f...` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:2046 | Fmod.FmodAudioProvider | path literal | `if (soundId.Contains("ASSETS", StringComparison.OrdinalIgnoreCase)) return soundId;` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:2048 | Fmod.FmodAudioProvider | AppDomain.BaseDirectory | `return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ASSETS", "SOUNDS", normId);` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:2057 | Fmod.FmodAudioProvider | File.Exists | `if (!File.Exists(path)) foreach (var ext in new[] { ".wav", ".ogg", ".mp3" }) if (File.Exists(path + ext)) { path += ext; break; }` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:2058 | Fmod.FmodAudioProvider | path literal | `foreach (var ext in new[] { ".wav", ".ogg", ".mp3" }) if (File.Exists(path + ext)) { path += ext; break; }` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:2059 | Fmod.FmodAudioProvider | File.Exists | `if (File.Exists(path + ext)) { path += ext; break; }` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:2222 | Fmod.FmodAudioProvider | native load: iplHRTFCreate | `if (Phonon.iplHRTFCreate(_saContext, ref au, ref hs, out _saHrtfTraced) != Phonon.IPL_STATUS_SUCCESS) { _saHrtfTraced = IntPtr.Zero; Phon...` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:5345 | Fmod.FmodAudioProvider | native load: createSound | `if (_system.createSound(IntPtr.Zero, MODE.LOOP_NORMAL \| MODE.OPENUSER, ref info, out _recSound) != RESULT.OK) return false;` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:5443 | Fmod.FmodAudioProvider | native load: createSound | `if (_system.createSound(pcm, MODE.OPENMEMORY \| MODE.OPENRAW \| MODE.CREATESAMPLE \| MODE.LOOP_OFF \| MODE._2D, ref info, out sound) != R...` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:5496 | Fmod.FmodAudioProvider | native load: createSound | `if (_system.createSound(pcm, MODE.OPENMEMORY \| MODE.OPENRAW \| MODE.CREATESAMPLE \| MODE.LOOP_NORMAL \| MODE._2D, ref info, out sound) !...` |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs:5579 | Fmod.FmodAudioProvider | native load: createSound | `if (!FmodCheck(_system.createSound(_diagPcm, MODE.OPENMEMORY \| MODE.OPENRAW \| MODE._3D \| Rolloff.Mode \| MODE.LOOP_NORMAL, ref info, o...` |
| CC/AudioEngine/Fmod/FmodDebugLog.cs:46 | Fmod.FmodDebugLog | Path.GetTempPath | `string path = Environment.GetEnvironmentVariable("OPENFPS_FMOD_DEBUG_FILE") ?? Path.Combine(Path.GetTempPath(), "fmod-debug.log");` |
| CC/AudioEngine/Fmod/GranularBank.cs:72 | Fmod.GranularBank | native load: createSound | `RESULT res = _system.createSound(path, mode, out FMOD.Sound sound);` |
| CC/AudioEngine/Fmod/GranularBank.cs:121 | Fmod.GranularBank | path literal | `if (soundId.Contains("ASSETS", StringComparison.OrdinalIgnoreCase)) return soundId;` |
| CC/AudioEngine/Fmod/GranularBank.cs:124 | Fmod.GranularBank | AppDomain.BaseDirectory | `string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ASSETS", "SOUNDS", normId);` |
| CC/AudioEngine/Fmod/GranularBank.cs:126 | Fmod.GranularBank | File.Exists | `if (File.Exists(path)) return path;` |
| CC/AudioEngine/Fmod/GranularBank.cs:128 | Fmod.GranularBank | path literal | `string[] extensions = { ".wav", ".ogg", ".mp3" };` |
| CC/AudioEngine/Fmod/GranularBank.cs:131 | Fmod.GranularBank | File.Exists | `if (File.Exists(path + ext)) return path + ext;` |
| CC/AudioEngine/Fmod/TakeLevels.cs:45 | Fmod.TakeLevels | Directory.Exists | `if (dir != null && Directory.Exists(dir)) { var bank = Banks.GetOrAdd(dir, Measure); if (bank.Count >= 3 && bank.TryGetValue(Path.GetFile...` |
| CC/AudioEngine/Fmod/TakeLevels.cs:67 | Fmod.TakeLevels | path literal | `string sidecar = Path.Combine(dir, "levels.json");` |
| CC/AudioEngine/Fmod/TakeLevels.cs:68 | Fmod.TakeLevels | File.Exists | `if (File.Exists(sidecar)) { var read = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, float>>(File.ReadAllText(sidecar));...` |
| CC/AudioEngine/Fmod/TakeLevels.cs:70 | Fmod.TakeLevels | File.ReadAllText | `var read = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, float>>(File.ReadAllText(sidecar));` |
| CC/AudioEngine/Fmod/TakeLevels.cs:73 | Fmod.TakeLevels | Directory.GetFiles | `foreach (var f in Directory.GetFiles(dir, "*.wav")) if (ImpactDb(f) is float db) levels[Path.GetFileName(f)] = db;` |
| CC/AudioEngine/Fmod/TakeLevels.cs:81 | Fmod.TakeLevels | File.OpenRead | `using var br = new BinaryReader(File.OpenRead(file));` |
| CC/FmodNative/fmod.cs:1327 | FMOD.System | native load: createSound | `return createSound(name, mode, ref exinfo, out sound);` |
| CC/FmodNative/fmod.cs:1349 | FMOD.System | native load: createStream | `return createStream(name, mode, ref exinfo, out sound);` |
| CC/Platform/NativeAudioLibraries.cs:53 | Platform.NativeAudioLibraries | AppContext.BaseDirectory | `public static string BaseDirectory => AppContext.BaseDirectory;` |
| CC/Platform/NativeAudioLibraries.cs:61 | Platform.NativeAudioLibraries | File.Exists | `if (!File.Exists(Path.Combine(baseDir, lib.FileName))) missing.Add(lib);` |
| CC/Platform/NativeAudioLibraries.cs:67 | Platform.NativeAudioLibraries | File.Exists | `public static bool IsPresent(string fileName) => File.Exists(Path.Combine(BaseDirectory, fileName));` |
| Common/ElevatorDoor.cs:540 | ElevatorDoor | File.Create | `using (var f = new System.IO.BinaryWriter(System.IO.File.Create(System.IO.Path.Combine(StemFolder, "lift-" + PeakNames[i] + ".raw")))) fo...` |
| Common/GlassDoor.cs:1050 | GlassDoor | File.Create | `using (var f = new System.IO.BinaryWriter(System.IO.File.Create(System.IO.Path.Combine(StemFolder, "gd-" + PeakNames[i] + ".raw")))) fore...` |
| Common/KnobDoor.cs:1316 | KnobDoor | File.Create | `using (var f = new System.IO.BinaryWriter(System.IO.File.Create(System.IO.Path.Combine(StemFolder, PeakNames[i] + ".raw")))) foreach (var...` |
| Common/LockCylinder.cs:610 | LockCylinder | File.Create | `using (var f = new System.IO.BinaryWriter(System.IO.File.Create(System.IO.Path.Combine(StemFolder, "key-" + PeakNames[i] + ".raw")))) for...` |
| Common/Machines.cs:192 | MachineRegistry | Directory.Exists | `if (!Directory.Exists(directory)) return 0;` |
| Common/Machines.cs:197 | MachineRegistry | Directory.EnumerateFiles | `foreach (string file in Directory.EnumerateFiles(directory, "*.json")) { try { var dto = JsonSerializer.Deserialize<MachineDto>(File.Read...` |
| Common/Machines.cs:201 | MachineRegistry | File.ReadAllText | `var dto = JsonSerializer.Deserialize<MachineDto>(File.ReadAllText(file), JsonOptions);` |
| Common/ModelLibrary.cs:154 | ModelLibrary | Directory.Exists | `if (!Directory.Exists(directory)) return 0;` |
| Common/ModelLibrary.cs:159 | ModelLibrary | Directory.EnumerateFiles | `foreach (string file in Directory.EnumerateFiles(directory, "*.json")) { try { var wrapper = JsonSerializer.Deserialize<ModelFile>(File.R...` |
| Common/ModelLibrary.cs:163 | ModelLibrary | File.ReadAllText | `var wrapper = JsonSerializer.Deserialize<ModelFile>(File.ReadAllText(file), Json);` |
| Common/ModelLibrary.cs:291 | ModelLibrary | Directory.CreateDirectory | `Directory.CreateDirectory(directory);` |
| Common/ModelLibrary.cs:296 | ModelLibrary | File.WriteAllText | `File.WriteAllText(Path.Combine(directory, $"{kind}.{id}.json"), ToJson(kind, id, make()));` |
| Common/PushBarDoor.cs:927 | PushBarDoor | File.Create | `using (var f = new System.IO.BinaryWriter(System.IO.File.Create(System.IO.Path.Combine(StemFolder, "pb-" + PeakNames[i] + ".raw")))) fore...` |
| Common/SlidingDoor.cs:1448 | SlidingDoor | File.Create | `using (var f = new System.IO.BinaryWriter(System.IO.File.Create(System.IO.Path.Combine(StemFolder, "sd-" + PeakNames[i] + ".raw")))) fore...` |

#### T9b. Environment variables read by library code

| File | Variables |
|---|---|
| CC/AudioEngine/Acoustics/AsyncAcousticWorker.cs | OPENFPS_AUDIO_DEBUG, OPENFPS_EMBREE, OPENFPS_STEAMAUDIO_SIM, OPENFPS_TILE_SCENES |
| CC/AudioEngine/Core/DoorRenderCache.cs | OPENFPS_RENDER_CACHE |
| CC/AudioEngine/Core/Engine/CabinPaths.cs | OPENFPS_CABIN_PATHS |
| CC/AudioEngine/Core/Nature/ExtendedSources.cs | OPENFPS_WIDE_SOURCES, OPENFPS_WIDE_TREE_PLACES |
| CC/AudioEngine/Core/Nature/ShoreSynth.cs | OPENFPS_WAVES_ |
| CC/AudioEngine/Fmod/FmodAudioProvider.cs | OPENFPS_AUDIO_CAPTURE, OPENFPS_AUDIO_CAPTURE_PRE, OPENFPS_AUDIO_DEBUG, OPENFPS_AUDIO_TRACE, OPENFPS_EAR_WIND, OPENFPS_ECHOES, OPENFPS_FMOD_WAV, OPENFPS_HRTF, OPENFPS_MASTER_DB, OPENFPS_MASTER_MAKEUP_DB |
| CC/AudioEngine/Fmod/FmodDebugLog.cs | OPENFPS_FMOD_DEBUG, OPENFPS_FMOD_DEBUG_FILE |
| CC/AudioEngine/Fmod/MasterDither.cs | OPENFPS_DITHER, OPENFPS_FMOD_WAV |
| CC/AudioEngine/Fmod/MasterLimiter.cs | OPENFPS_LIMITER |
| CC/AudioEngine/Fmod/MixerQuality.cs | OPENFPS_AUDIO_CAPTURE_FLOAT, OPENFPS_FMOD_OUTPUT, OPENFPS_MIXER_RATE, OPENFPS_RESAMPLER |
| CC/AudioEngine/SteamAudio/PhononAmbisonics.cs | SA_MIRROR |
| Common/Geometry/TriangleGeometry.cs | OPENFPS_TRIANGLES |
| Common/GlassFracture.cs | OPENFPS_GLASS_ONLY, OPENFPS_GLASS_RING_SHARE, OPENFPS_GLASS_TAG |
| Common/Hearing/EarModel.cs | OPENFPS_EAR_MODEL, OPENFPS_LISTENING_LEVEL |
| Common/Loudness.cs | OPENFPS_LEVEL_COMPRESSION |
| Common/PerfProbe.cs | OPENFPS_PROFILE |

37 variables in 16 files.

## 13. Stage 0 as built (2026-10-07)

Three guards, each a test class in OpenFPS.Tests with its stored data in `OpenFPS.Tests/LibraryBoundary/`.
They run with the rest of the suite on GitHub Actions; none needs FMOD or Steam Audio.

### 13.1 The ratchet: `LibraryBoundaryTests`

- `EveryFileIsSorted`: every `.cs` file of Common, Client.Core and the library's projects is in
  `files.tsv` as library, host or mixed (a mixed file names its library types). A new file fails until
  it is sorted, and a listed file that is gone fails until the list follows it.
- `NoNewCrossings`: binds those projects' sources with Roslyn (one compilation, no source generators)
  and counts, in every library file (only the library types' declarations of a mixed file), each name
  that binds to a host type or a member of one, `var` included, exactly as the survey's reader does.
  Each (file, host type) count must equal its line in `allowed.tsv`: over is a new crossing, under is a
  fix whose allowance was not lowered in the same commit.
- `LibraryReferencesOnlyLibrary` (added with stage 1, 14.2): each library assembly references only the
  runtime, its allowed packages and lower library projects.
- Both lists come from the survey: `tools/sound_boundary/run.sh` now writes `files.tsv` and
  `allowed.tsv` beside `crossings.tsv`. At e814ed20 the test's counts equal `crossings.tsv` line for
  line: 607 references in 26 files (the survey counted 600 at 26d531a2; the rest is code added since).
- `classify.py` sorted four new Common files into the library by its default rule; they are host:
  `EntityGeometry.cs` (the entity adapter geometry stage 2 split out), `MoverPoses.cs` (the server's
  door-leaf count), `DrivingCuePlanner.cs` (a driving aid over the road network), `RoadMapData.cs`
  (the MapRoads message). Without that the allowance would have held 202 references the library does
  not have.
- Merged with main at eff5b06c: 608. The one more is the world editor's: `ModelLibrary` (library)
  reads its models with `Networking.Vector3Converter` (`JsonConverters.cs`, host). It is in the
  allowance as main has it; a converter for a vector belongs with the library's JSON, a stage 3 fix.
- Cost: about 17 s, nearly all of it binding the two projects.

### 13.2 The render fingerprint: `RenderFingerprintTests`

Seventeen renders, hashed (SHA-256 of the float buffers, in order, with their lengths) and stored in
`render-fingerprints.tsv` with each buffer's level every 4096 samples:

| Render | What |
|---|---|
| `engine.v8_muscle` | `VehicleSynth.Render`: cranking, idle, then the dyno held at 1,500, 3,000 and 4,500 rpm; exhaust, intake, tyres and block |
| `door.knob.close`, `door.knob.open` | `KnobDoor.RenderGameClose`, `RenderOpen` |
| `door.pushbar.open`, `door.sliding.close`, `door.glass.close`, `door.elevator.open`, `door.lock.unlock` | each model's `Render*` |
| `door.car.close`, `window.car.down` | `CarDoor.Render`, `CarWindow.Render` |
| `rain.asphalt`, `rain.steel`, `rain.puddle` | `RainSynth` over one square metre a metre away, 8 mm/h |
| `siren.patrol.wail` | `ElectronicSiren` |
| `train.light_rail.pass` | `TrainSynth`, every source summed |
| `thunder.ground_1500` | `Thunder.Render` on two threads at 24 kHz |
| `clap.dry` | `Applause.RenderClap` |

- Deterministic: fixed seeds, no clock, no thread-count dependence. The lab levers a render reads
  (`EngineSynth.ValveJetNoise` and the debug switches, `KnobDoor.KeeperBendsStrike`, every door's
  `StemFolder`) are held at their game values while it renders. The same bits in Debug and Release,
  and from one process to the next.
- Left out: the clap in the traced room (Steam Audio's native library, which CI does not have);
  `GlassFracture` (its worker count is the machine's core count, so its sum is too); anything rendered
  by a voice state in the mixer (`EngineVoiceState` reads `AudioClock`, `MixerQuality.MixerRate` and the
  ear settings).
- Bits depend on the maths library as well as the code. `MathF.Sin` and the rest are the platform's
  libm, and glibc 2.41 replaced many float functions with correctly rounded ones, so this machine
  (glibc 2.43) and CI's Ubuntu (2.39) round some of them differently. The file stores a probe of the
  maths (every libm function the models call, over 4,096 arguments, and the vector width). Where the
  probe matches, every render must match to the bit; where it does not, every 4096-sample block within
  40 dB of the buffer's loudest must be within 1 dB of the stored level, and the test says which it did.
  Expect CI to take the second path. Not yet seen on CI.
- Cost: about 60 s in Debug, the door models nearly all of it.

### 13.3 The emitter-stream replay: `EmitterStreamReplayTests`

A whole `ClientAudioSystem` driven through three scripted worlds, every call it makes on the mixer
written down (`StreamMixer`) and compared with `streams/<scenario>.txt.gz`:

| Scenario | Frames | What |
|---|---:|---|
| `walk` | 480 | on foot up a street between a brick building and a concrete wall, a car idling at the kerb, another driving past at 14 m/s |
| `drive` | 360 | riding east at 12 m/s along a wall, an oncoming car sounding its horn as it nears |
| `traffic_rain` | 360 | standing by a wall under a porch roof in 8 mm/h of rain, five cars on two lanes and a crossing street |

Five more since 2026-10-11, 120 frames each, from part P0 of docs/SPECIAL_CASES_AUDIT.md (which lists what
each shows and which later part should change which lines): `sirens_and_far_traffic`, `train_behind_wall`,
`places_and_woods`, `talker_and_aids` and `high_ids`. 260 KB more.

- Recorded: every voice started (the whole emitter, every field), re-placed (the fields that changed),
  stopped and faded; every acoustic path (the fields that changed); the listener, shelter, boundaries,
  ear wind, enclosure, reverb, air, ambience beds, registered sounds (a hash of the PCM). 37,000 lines
  for the rain, 430 KB compressed for all three.
- Pinned so a run is the same every time: the acoustic worker has no thread (`AsyncAcousticWorker.Manual`;
  the test steps it after each update, so an answer lands on the same frame every run) and never starts
  Steam Audio; the triangle world, the tile acoustics and the rain survey are built in place; the audio
  clock is the test's (`AudioClock.UseForTest`); birds, near drops and footsteps are seeded; the settings
  the system reads from statics (the level compression, the ear model, the speed of sound, the mixer
  rate, wide sources, cabin paths, runoff) are held at the game's defaults and the wind is still. Each
  scenario runs twice per test and must agree with itself before it is compared. Checked across three
  processes and among 170 other audio tests in one process.
- It earned its keep at once: merging main (eff5b06c) changed `traffic_rain` from line 5,064, where
  the voices began to be re-placed in a different order. That is main's ranking of voices by how loud
  the ear hears them (615b8ae3), an intended change; the stream was regenerated in the merge's
  follow-up commit, which says so. `walk` and `drive` did not change.
- Library changes this needed, none heard: `AsyncAcousticWorker.Manual` and `StepForTest` (the loop is
  unchanged for the game); a `manualAcoustics` and `seed` on `ClientAudioSystem`'s test constructor;
  `RainField`'s seed and `SurveyInPlace`; `WorldAudioPlayer`'s `prewarm` (the replay starts no door or
  thunder renders in the background: six systems a run would each have rendered the city's doors);
  `AudioClock.UseForTest` (internal; Common gives OpenFPS.Tests
  its internals). One is a fix: `DropBank` seeded each near drop's render from `string.GetHashCode`, which
  .NET randomises per process, so every client and every test run rendered different drops; it is a
  fixed hash of the key now (the same drops, chosen the same way, in every process).
- Not in the stream: the door renders every client starts in the background (`PrewarmDoors`; the
  fingerprint holds the models); one-off world events, which render on the thread pool; Steam Audio's
  answers; the provider's own DSP; footsteps (no sound bank) and birds (no habitat in these worlds).
- Under other maths the calls must be the same calls and every number within 1e-3 (relative) or 1e-4,
  compared with each voice's fields written whole. `OPENFPS_REPLAY_DUMP=<dir>` writes each run's stream
  as text, to diff two commits line by line.
- Cost: about 3 s.

Found on the way: every test that builds a `ClientAudioSystem` started rendering all of the city's
doors in the background (minutes of a core each time) and kept them in the player's own render cache
(`~/.local/share/OpenFPS/rendercache`), pruning the folders of other builds. The tests now run with a
scratch `XDG_DATA_HOME` as well as the scratch config folder (`TestConfigIsolation`), and
`ClientAudioHarness` builds its system without the prewarm (`prewarm: false` on the test constructor;
the lab's spikes keep it). With an empty cache and the prewarm still on, the renders starved
`ClientAudioSelectionTests`' rain test until it failed.

### 13.4 Regenerating the stored data

The rule: the stored hashes, streams and allowance change only in the commit that changes the sound or
the boundary on purpose, and that commit says why (in its message and in changes.md). A move, a type
split out of a file, a static made an instance: none of them may change any of the three.

| Guard | When it changes | How |
|---|---|---|
| `allowed.tsv` | a crossing fixed: lower it | `OPENFPS_BOUNDARY_WRITE=1 dotnet test OpenFPS.Tests --filter LibraryBoundaryTests` (only lowers) |
| `allowed.tsv` | a library file moved to another path | `OPENFPS_BOUNDARY_WRITE=all ...`; the diff must show only the path changing |
| `files.tsv` | a file added, moved or deleted in a sorted project | `tools/sound_boundary/run.sh`, copy its `files.tsv`; a new file's group from `classify.py` |
| `render-fingerprints.tsv` | a model's sound changed on purpose | `OPENFPS_FINGERPRINT_WRITE=1 dotnet test OpenFPS.Tests --filter RenderFingerprintTests` |
| `streams/*.txt.gz` | what the audio system tells the mixer changed on purpose | `OPENFPS_REPLAY_WRITE=1 dotnet test OpenFPS.Tests --filter EmitterStreamReplayTests` |

The maths probe is stored with the fingerprints and the streams. Regenerate them where they were made
(glibc 2.43 here) or with the same maths: written anywhere else, they hold that machine's probe, and
here every later run falls back to the tolerant comparison.

## 14. Stage 1 as built (2026-10-07): `OpenFPS.Native`

### 14.1 What moved

By `git mv`, namespaces unchanged:

| From | To |
|---|---|
| `OpenFPS.Client.Core/FmodNative/fmod.cs`, `fmod_dsp.cs`, `fmod_errors.cs`, `fmod_studio.cs` | `OpenFPS.Native/FmodNative/` |
| `OpenFPS.Client.Core/AudioEngine/SteamAudio/Phonon.cs`, `PhononSim.cs`, `PhononAmbisonics.cs` | `OpenFPS.Native/SteamAudio/` |
| `OpenFPS.Client.Core/Platform/NativeAudioLibraries.cs`, `BackgroundPriority.cs` | `OpenFPS.Native/Platform/` |

- `OpenFPS.Native` references no project and one package, Serilog (`BackgroundPriority` logs a thread
  it could not lower). `AllowUnsafeBlocks` as Client.Core had.
- `OpenFPS.Client.Core` references it. Nothing else does directly: the Windows and GTK clients, the lab
  and the tests get it through Client.Core. The server does not.
- `InternalsVisibleTo` on Native: `OpenFPS.Client.Core`, `OpenFPS.Tests`, `OpenFPS.AudioLab` (`Phonon`
  is internal). `OpenFPS.Audio` is added when that project exists (stage 6), not before: a grant to an
  assembly that does not exist is one anybody can claim by the name. Client.Core keeps its own two
  grants for its own internals.
- The native libraries are copied from `lib/` by the executables, as before; the `DllImport`s resolve
  next to the executable whichever assembly declares them, so nothing about loading changed. Checked:
  `OpenFPS.Native.dll` lands beside `fmod.dll` and the rest in the Windows client's output, and in the
  GTK client's and the lab's.

### 14.2 Checks

- Every project builds: the tests, the GTK client, the lab, the Windows client (compiled on Linux as
  always, `EnableWindowsTargeting`), the server.
- The render fingerprint and the emitter stream are the same bits as before the move; the ratchet's
  allowance is unchanged (no crossings in these files; `files.tsv` changed only by the paths).
- `LibraryBoundaryTests.LibraryReferencesOnlyLibrary`: OpenFPS.Native references only the runtime and
  Serilog.
- `tools/sound_boundary` reads the new project (Program.cs: its own compilation, its
  `InternalsVisibleTo`; classify.py: a rule per library project folder).
- CI: `.github/workflows/tests.yml` builds `OpenFPS.Tests`, which brings the new project in through
  Client.Core; `tools/ci/shard_tests.py` deals out test classes, which did not change. Nothing to edit.

### 14.3 Wire hash and door fingerprint

Not touched: none of these files is in OpenFPS.Common, so `WireContract.Hash` and
`DoorModelFingerprint` are computed over exactly the files they were.

## 15. Stage 2 as built (2026-10-07): `OpenFPS.Geometry`

### 15.1 What moved

First three types out of the files that stay behind, each into a file of its own in Common (one
commit, text unchanged): `BoxContainment` out of `SparseAcousticOctree.cs`, `WallBuild` out of
`WallTransmission.cs` (its doc's cref to `WallTransmission` became plain text: the geometry does not
see the acoustics), `TileKey` out of `Tiles.cs`. Then, by `git mv`, namespaces unchanged:

| From (OpenFPS.Common/) | To (OpenFPS.Geometry/) |
|---|---|
| `Geometry/*` (Bvh, GeometryPiece, Shapes, SolidContact, Surfaces, TriangleGeometry, TriangleWorld, TriangleWorldBuilder, WheelRays) | `Triangles/` |
| `GeometryUtils.cs` (with `MathHelper`), `SpatialGrid.cs`, `BoxColumns.cs`, `PerfProbe.cs` | the project's root |
| `BoxContainment.cs`, `WallBuild.cs`, `TileKey.cs` | the project's root |

- `OpenFPS.Geometry` references no project and one package, MemoryPack: a collider's `ShapeSpec` is
  `[MemoryPackable]` and travels in `ColliderComponent` (decision 4, applied here first). Common
  references Geometry; everything else gets it through Common. Nothing in it reads an entity: geometry
  stage 2 had already put `EntityGeometry` and `MoverPoses` on the host's side.
- No `InternalsVisibleTo`: nothing outside the project used an internal of these files.
- The layering table (3.5) lost its three Geometry rows: `GeometryUtils` and `TriangleWorldBuilder`
  /`Construction` now find `BoxContainment` and `WallBuild` beside them.

### 15.2 Not moved: `ColliderShape`

(Moved since, with physics stage 1: the body on foot asks how a collider stands, and the physics may not
reference the entity model. It is `OpenFPS.Geometry/ColliderShape.cs`, namespace unchanged: docs/PHYSICS_BOUNDARY.md 15.2.)

Section 8 listed `ColliderShape` for this stage. It stays in `Components.cs`, for Cody to confirm:

- nothing in the geometry uses it (the triangle world has its own `ShapeKind`; the entity adapter,
  `EntityGeometry`, reads `ColliderShape` and turns a box into a solid, on the host's side);
- it is the entity model's collider enum, on the wire in `ColliderComponent`, with members
  (`Sphere`, `Cylinder`, `Cone`, `Polygon`) the triangle world does not build;
- the three library files that read it (`SteamAudioScene`, `RainField`, `AcousticVolumeGenerator`) read
  it off `ColliderComponent`, which stage 6 replaces with the world input; after that the library needs
  no `ColliderShape` at all.

Moving it would put a type of the game's entity model into the geometry library to serve readers that
are going away. If a library type is wanted later, it is the geometry's own shape, not this enum.

### 15.3 The wire hash and the door fingerprint

- `WireContract.Hash` now covers Common's sources and the Geometry project's, hashed by their paths
  from the repository's root (`OpenFPS.Common.csproj`, `WireLibrarySource`). Geometry's files belong in
  it: `ShapeSpec` and `TileKey`'s numbers are on the wire, and the client predicts movement with the
  same geometry the server moves bodies with, so two builds whose geometry differs disagree about where
  a body is. The hash changed with the move (`5e96a5472e62` to `551d1fe5906e` here) and changes again
  with any edit to a Geometry file (checked: a comment added to `TileKey.cs` changed it, and taking it
  out changed it back). A client and a server from either side of this commit refuse each other at
  login, as they would for any edit to Common. Native is not in it: the server never loads it.
- `DoorModelFingerprint` is unchanged (`b9dfebdd55c8`): the door renders read none of the moved
  files. Followed through the survey's edges, every source a cached door render is made from (the
  models, `DoorPhysics`, `Doors`, `Glass`, `AcousticRegistry`, `VehicleCabin`, `VehicleBody`) is still in
  Common and still listed. Stage 3 moves them, and their list with them (section 8, stage 3 risks).
- `publish-windows.sh` reads both hashes from `obj/OpenFPS.Common/`, where they are still written.

### 15.4 Checks

- Every project builds: Geometry, Common, the server, Client.Core, the GTK client, the Windows client,
  the lab, the tests.
- The render fingerprint and the emitter stream: the same bits as before the move. The ratchet: the same
  607 references; `files.tsv` changed by the paths only; `LibraryReferencesOnlyLibrary`: Geometry
  references only the runtime and MemoryPack.Core.
- The test classes that touch the moved code: GeometryStage1Tests, GeometryStage2Tests,
  GeometryUtilsTests, BoxOverlapTests, SteamAudioSceneTests, SteamAudioMappingTests, TileSceneSetTests,
  WallTransmissionTests, WorldStreamingTests, DoorPrewarmTests.
- CI and the scripts: nothing to edit. The workflow builds `OpenFPS.Tests`, which brings the project in;
  `run-server.sh`, `run-gtk-client.sh`, `publish-server.sh` and `publish-windows.sh` build their
  executables' projects, which reference it through Common.

### 15.5 Left for stage 3

- The ten small fixes of section 8, then `OpenFPS.Sound` and the first half of `OpenFPS.Acoustics`.
  `DoorModelSource` moves with the door models; the wire hash's `WireLibrarySource` gains the Sound
  project's files (`TransientSound`, `WheelState`, `Precipitation`, `WindAir`, `LightningStrike` travel).
- `PerfProbe` is in Geometry as the survey placed it (the lowest project, so every layer can time
  itself); it is a process-wide static (section 4.2's diagnostics exception).
- `MoverPoses` stays host: the server's count of door leaves moved, read by `ServerGeometry` and the
  client's geometry adapter. The triangle world takes the poses as a function (`WithMoverPoses`).

---

## 16. Stage 3 as built (2026-10-10): `OpenFPS.Sound` and the first half of `OpenFPS.Acoustics`

Done while no other audio branch was open (geometry stage 4 ran in parallel and was told to follow moved
files). The survey was run again first, at 17ca6c53: 608 crossings in 77 allowance rows (76 file and host
type pairs), 53 layering references. Since the survey of 2026-10-06 the materials table, struck things,
fire by fuel, the loudspeakers, the gas hob, ground water, layered constructions and distant motion had
landed; every new file was already sorted (files.tsv matched the survey), but four of them crossed in ways
the plan did not list (16.2).

### 16.1 The ten fixes

Each its own commit, each with the render fingerprint (17 renders, bit for bit), the three emitter streams
and the ratchet unchanged except for the allowance it lowered.

| Fix | What changed | Crossings |
|---|---|---:|
| 1 | `Hearing.ReferenceVoice` holds `NormalDb`, `BufferRmsDbfs` and `LevelDb`; `Speech`'s are those constants. `Loudness`, `EarModel` and `LoudspeakerChain` read them there | 608 to 596 |
| 2 | `BodyConstants` (Gravity, PersonHeight, WalkSpeed, SprintMultiplier, SprintSpeed); `PhysicsConstants`' five are those constants. `Glass`, `Breathing`, `EarWind`, `ExternalBallistics` read them there | 596 to 584 |
| 3 | `RoadSurfaces.Default`; `RoadData.DefaultSurface` is it. `WheelDynamics` and `EngineProcessor` read it | 584 to 580 |
| 4 | `WheelState.EncodeDemand`; `EntityState.EncodeTyreDemand` calls it | 580 to 578 |
| 5 | `Core.RenderRate.Default` (48000); `MixerQuality.DefaultRate` is it. Eleven synths' default rate argument | layering 53 to 31 |
| 6 | `AudioEmission` sorted into Sound (it reads the vehicle and machine presets); it stays in Common until stage 6 (it reads snapshots) | layering 31 to 26 |
| 7 | `PuddleField` takes `Carriageway`s (id, centreline points, width); `RoadData.ToCarriageway` builds one, sharing the centreline list | 578 to 566 |
| 8 | `TransientSound` and `SoundCharacter` into `TransientSound.cs`; `AudioEvents.cs` keeps `WorldAudioEvent` and is host | 566 |
| 9 | `WheelState` into `WheelState.cs` | 566 |
| 10 | `PlaybackMode` and `WeatherType` each into a file of its own, namespace `Components` unchanged | 566 |

The door fingerprint moved once in these fixes, with fix 2 (`Glass.cs` is one of its sources:
`f9ef642251b2` to `978619539e83`); no door render changed, the fingerprint test says so.

### 16.2 Found on the way: five more fixes

What had landed since the survey, or what the survey's counts could not see, and would have stopped the
projects compiling:

- **Weapons.cs** was mixed: the weapons' numbers the sound reads (`WeaponDefinition`, `FireMode`,
  `WeaponFeed`, `WeaponAction`, `WeaponRegistry`) and three game rules (`FireSelector`, `AmmoType`,
  `Ammunition`). The rules went to `Ammunition.cs` (host); `Weapons.cs` is all library and moved.
- **Vector3Converter** (`JsonConverters.cs`, host) was read by `ModelLibrary` (13.1 had left it for
  stage 3). Into `Vector3Converter.cs`, namespace unchanged, and moved with Sound. 565.
- **The fire models** (fire by fuel, new) took the entity model's `ColliderShape` to tell round from
  square. The ratchet never counted it (the enum is sorted as a value both need), but Sound cannot see
  Common. `FireShape.Footprint`, `FireSpec.KeyForPlaced` and `FuelCatalog.ForThing` take `bool round`;
  the host says what is round (`ColliderShapes.IsRound` in `Components.cs`: a cylinder, a sphere or a
  cone, as before). `ColliderShape` stays in Common (15.2).
- **LoudspeakerChain** (new) rendered through `MixerQuality.Resample` and `RadiatorBands`, both in the
  FMOD folder though neither touches FMOD. `SincResampler` (Core) holds the resampler, and
  `MixerQuality.Resample` calls it; `RadiatorBands` is in a file of its own beside the chain, namespace
  unchanged. Layering 26 to 18.
- **Constructions and LayeredFaces** (layered constructions, new) are what a wall or a floor lets
  through as one panel, over `WallTransmission`, and read no sound model. The default rule had put them
  in Sound, which left `OpeningRoutes` (Acoustics, stage 4) using Sound in 18 places. Sorted into
  Acoustics and moved with it. Layering 18 to 0.

### 16.3 What moved

By `git mv`, namespaces unchanged (decision 6), 165 files:

| From | To | Files |
|---|---|---:|
| `OpenFPS.Common/` (every file sorted into Sound but `AudioEmission.cs`; `Hearing/` and `Editing/` keep their folders) | `OpenFPS.Sound/` | 92 |
| `OpenFPS.Client.Core/AudioEngine/Core/` (the synthesis: every file but the five Audio ones) | `OpenFPS.Sound/Core/` | 61 |
| `OpenFPS.Common/` `AcousticConstants`, `AcousticRegistry`, `Diffraction`, `EarlyReflections`, `Enclosure`, `ImageSource`, `Localisation`, `PanelAcoustics`, `SparseAcousticOctree`, `WallTransmission`, `Constructions`, `LayeredFaces` | `OpenFPS.Acoustics/` | 12 |

Left behind on purpose: the rooms and openings (`AcousticMap`, `RoomAcoustics`, `OpeningRoutes`,
`Systems/FaceOpenings`, `Systems/AcousticVolumeGenerator`) for stage 4; `AudioEmission` for stage 6; the
five Audio files of `AudioEngine/Core` (`AmbisonicFormat`, `AudioBank`, `AudioEngineFacade`,
`DoorRenderCache`, `VoiceManager`) for stage 6. OpenFPS.Common is down to 35 files.

The projects, as section 6 drew them:

```
OpenFPS.Geometry <- OpenFPS.Acoustics <- OpenFPS.Sound <- OpenFPS.Common <- Server, Client.Core (-> Native)
```

- `OpenFPS.Acoustics` references Geometry; package Serilog (`AcousticRegistry` logs an unknown material).
  MemoryPack went 2026-10-10 (Cody, decision 4): `AcousticMap` and the octree were `[MemoryPackable]` but
  never sent or stored (each side builds them on load), so the attributes and the package were dropped.
  `InternalsVisibleTo`: `OpenFPS.Common` (`OpeningRoutes` calls `Diffraction.MinimiseOnEdge`; goes when
  it moves in stage 4) and `OpenFPS.Tests`.
- `OpenFPS.Sound` references Geometry and Acoustics; packages MemoryPack (`TransientSound`, decision 4)
  and Serilog. `InternalsVisibleTo`: `OpenFPS.Client.Core` (the rail voice drives `BogieVoice`,
  `BodyDrum` and `AxleSchedule`, the engine processor an aircraft's `BladeRow`; this becomes
  `OpenFPS.Audio` in stage 6), `OpenFPS.Tests`, `OpenFPS.AudioLab`. No `AllowUnsafeBlocks`: the synths
  use `stackalloc` into spans only.
- `OpenFPS.Common` references Geometry, Acoustics and Sound. The server references Common only, and
  never Native: it loads no FMOD.
- Nothing else changed its references: Client.Core, the clients, the lab and the tests get the new
  projects through Common.

### 16.4 The wire hash and the door fingerprint

- `WireContract.Hash` covers Common and, by `WireLibrarySource`, all of Geometry, all of Acoustics and
  all of Sound but `Core/`. Every file of Acoustics and of Sound outside `Core/` came from Common and was
  in the hash already; `Core/` came from Client.Core, only the client runs it, and it never was. The wire
  types that moved are all in it: `TransientSound`, `SoundCharacter`, `WheelState`, `PlaybackMode`,
  `WeatherType`, `Precipitation`, `WindAir`, `LightningStrike`, `FlashKind`, `RoadWater`, `DoorKind`,
  `CrowdApplause`, `AdminGunMode`, the weapons' numbers, and the models the server and the client both
  run (vehicles, wheels, doors, glass). Checked by appending a comment and building: to `Precipitation.cs`,
  `TransientSound.cs`, `WheelState.cs`, `AcousticRegistry.cs` or `KnobDoor.cs` changes the hash, to
  `Core/VehicleSynth.cs` does not, and taking the comment out gives the hash back. The hash moved with the
  stage (`d055f5fd65eb` at 17ca6c53 to `c98f59c6ec5c`), as it does with any edit to Common: a client and
  a server from either side refuse each other at login.
- The hashing task is in one place, `tools/build/SourceHash.targets`, imported by Common (the wire) and
  Sound (the doors). An item may carry `HashName` metadata to be hashed under that name wherever it is.
- `DoorModelFingerprint` is generated by `OpenFPS.Sound` now, beside the door models, in the same
  namespace. Its list names thirteen files of Sound and `..\OpenFPS.Acoustics\AcousticRegistry.cs`, each
  hashed under its file name (`HashName`), so the move did not change it: `978619539e83` before and after,
  and every player's door render cache stays good. Checked: a comment in `KnobDoor.cs` or
  `AcousticRegistry.cs` changes it; a listed file that is missing fails the build (`HashSources` cannot
  read it).
- `publish-windows.sh` and `run-gtk-client.sh` read the door fingerprint from `obj/OpenFPS.Sound/`;
  `publish-windows.sh` clears that folder as it clears Common's, so there is one of each.

### 16.5 The ratchet

| | Before (17ca6c53) | After |
|---|---:|---:|
| Crossings (references) | 608 | 565 |
| Allowance rows (file, host type) | 76 | 64 |
| Layering references (a lower project using a higher) | 53 | 0 |
| Files in `files.tsv` | 339 | 350 |

- `allowed.tsv` only shrank: every line that changed went down or went away, in the commit that fixed it.
  The move itself changed no line: no moved file had a crossing left.
- `files.tsv` is regenerated from the survey: the move changed 165 paths, and the fixes added eleven
  files (`ReferenceVoice`, `BodyConstants`, `RenderRate`, `TransientSound`, `WheelState`, `PlaybackMode`,
  `WeatherType`, `Ammunition`, `Vector3Converter`, `SincResampler`, `RadiatorBands`); `AudioEvents`,
  `Messages` and `Weapons` stopped being mixed, and `Components` holds one library value instead of three.
- `LibraryReferencesOnlyLibrary` has two more cases: Acoustics references only the runtime, Geometry
  and Serilog (MemoryPack.Core too until decision 4 was taken, e081faf0); Sound only the runtime, Geometry,
  Acoustics, MemoryPack.Core and Serilog.
- The survey reads the two new projects (`Program.cs`: their compilations, references and grants; the
  door fingerprint is generated into Sound's compilation, as the build does).

### 16.6 Checks

- Every project builds: Geometry, Native, Acoustics, Sound, Common, the server, Client.Core, the GTK
  client, the Windows client (`EnableWindowsTargeting`), the lab, the tests.
- The render fingerprint: 17 renders bit for bit after every step. The emitter streams: unchanged after
  every step. The ratchet: passes after every step with the counts above. None of the three was
  regenerated.
- The broad filter after the move (the guards and every test class whose name holds WireContract, Engine,
  Vehicle, Door, Rain, Weather, Fire, Water, Wind, Footstep, Loudness, Hearing, Ear, Acoustic, Wall, Panel,
  Material, Struck, Loudspeaker, GasHob, Train, Aircraft, Siren, Horn, Machine, Bird, Speech, Glass, Gun or
  Applause): 1,753 tests, 1,748 passed, 5 skipped, 0 failed (36 minutes on twelve cores).
  A second filter (ClientAudio, Geometry, SteamAudio, NetworkTrim, Opening, Reverb): 208 tests, 205 passed,
  2 skipped, 1 failed, the fire:campfire case that failed on main too (16.7). After merging main (652c03fd,
  which fixed that test) the guards, ClientAudioSelection, DistantUpdates and every Fire class: 149 passed.
- CI: `.github/workflows/tests.yml` builds `OpenFPS.Tests`, which brings the new projects in;
  `tools/ci/shard_tests.py` deals out test classes, which did not change. Nothing to edit. The publish
  scripts build their executables' projects, which reference the new ones through Common.

### 16.7 Left for stage 4

- Rooms and openings as values (`Room`, `Opening`), then move `AcousticMap`, `RoomAcoustics`,
  `OpeningRoutes`, `FaceOpenings` and `AcousticVolumeGenerator` into Acoustics. They hold 152 of the 565
  references left (`AcousticVolumeGenerator` 120, `RoomAcoustics` 15, `OpeningRoutes` 15, `AcousticMap` 2);
  `OpeningGraph` (50) and `FmodAudioProvider`'s 19 take the same values. When `OpeningRoutes` moves,
  Acoustics' grant to Common goes.
- (Done 2026-10-10, e081faf0: `AcousticMap` and `SparseAcousticOctree` lost `[MemoryPackable]`, nothing
  having sent or stored them, and Acoustics dropped MemoryPack; decision 4.)
- `ColliderShape` stays in Common (15.2); since 16.2 no library file needs it but the three stage 6
  readers of `ColliderComponent`.
- The rest of the 565 belongs to stage 6 (the world input): `RainField` 104, `SpatialAcoustics` 73,
  `AsyncAcousticWorker` 50, `SteamAudioScene` 27, `CabinWalls` 20, `AudioEmission` 18, `EarlyCopies` 17,
  `TalkerVoice` 16, `VehicleShadow` 15, `EngineReflections` 4.
- Unrelated, seen while checking: `ClientAudioSelectionTests.EveryKindOfPhysicalSourceIsPlacedAtItsOwnDeclaredLevel("fire:campfire")`
  failed on main as here (the test placed the fire on a 4 m box, which `KeyForPlaced` keys as a bigger fire,
  and expected the preset's level). Main fixed the test in b4496206; the merge passes `IsRound()` for its
  `ColliderShape.Box`.

---

## 17. Stage 4 as built (2026-10-10): rooms and openings as values

Done while the rooms flooded from the walls were being built on another branch (`RoomFlood`, the lab's
`--geometry-parity`); that work leaves these files alone until this merges, then switches
`AcousticVolumeGenerator.GenerateRegions` onto the flood where it now is. The generator's logic is unchanged,
so the switch finds it as it was. Two commits: the values (9413a579), then the move (fafe3b89).

### 17.1 The values

| Type | File | What |
|---|---|---|
| `Room` | `OpenFPS.Acoustics/Room.cs` | the six fields of `RegionComponent`, same names and defaults: `FriendlyName`, `IsIndoor`, `RoomSize`, `ReverbTimeScale`, `Materials`, `AmbienceId` |
| `Opening` | `OpenFPS.Acoustics/Opening.cs` | the five of `PortalComponent`: `RegionAId`, `RegionBId`, `ApertureSize`, `OpeningCentre`, `OpeningRotation` |
| `PlacedRoom`, `PlacedOpening` | the same files | the id, position and frame the generator took from the entity, with the value |

- Every field is read by the acoustics or the audio: `AmbienceId` by the region's bed (`ClientAudioSystem`),
  `FriendlyName` by place names and the generator's warnings, the rest by the rooms and the routes.
- Since then (docs/GEOMETRY.md 12.6, "Regions become places"): `AmbienceId` went from `Room` with the beds
  (2026-10-10, step 1); a flooded room's `Volume`, `FaceAreas`, `FaceAbsorption` and `Materials` are measured
  from its flood (2026-10-10), and nothing authors `RoomSize`, `Materials` or `ReverbTimeScale` any more
  (2026-10-11, step 5: a region's box is its collider's, its materials start blank, its scale is 1).
- The names are the components', so every reader that took a region or a portal off the map through `var`
  compiles unchanged: `FmodAudioProvider`'s 19, `SpatialAcoustics`' 5, `OpeningGraph`'s map reads,
  `OpeningRoutes`, `SpatialService`, `WorldAudioPlayer`, `ClientGameSession`. None of them was edited.
- Structs with setters, as the components are. A `Room` shares its `Materials` array with the
  `RegionComponent` it came from, as a copy of the component did: `NotifyMaterialChange` writes the floor
  underfoot into the map's array, and the entity's definition sees it, as before.
- Namespace `OpenFPS.Common`, as `AcousticMap`'s. Three nested types of the same names stay as they are and
  win inside their own type: `OpeningRoutes.Opening` (an opening as the graph has it), `GlassDoor.Opening`
  (an enum) and `RoomFlood.Room`. None of the three types uses the new values.

### 17.2 The generator and the adapter

- `AcousticVolumeGenerator.GenerateRegions(rooms, openings, solids, mapSize, minBound, ...)`;
  `AddFaceOpenings(map, boxes, rooms)` takes `FaceOpenings.Box`es; `UpdateRegion` takes a `Room`. The same
  filters (a room has `RoomSize.X > 0`; an opening with `ApertureSize <= 0` is passed over), the same stable
  sort by volume, the same loops in the same order.
- `EntityAcoustics` (`OpenFPS.Common/EntityAcoustics.cs`, host, beside `EntityGeometry`): `ToRoom`,
  `ToOpening`, `Rooms`, `Openings`, `Solids` (the rule that was at the top of `AddFaceOpenings`: fixed, solid,
  a box of some size, not a region, no sound, a door's leaf at its shut pose), and `GenerateRegions` and
  `AddFaceOpenings` over entities. Each list is in entity order and keyed by entity id, so the octree, the
  region ids, the portal ids and the ids of the openings found in faces (-2000 down) are what they were.
- One adapter, in Common, not one per side as section 8 planned: the server builds no acoustic map (it uses
  only `FaceOpenings.AxisAlignedHalfExtents` and `WallReachMetres`). The client builds its map in
  `ClientWorldState` through `EntityAcoustics`, and its own edits to the map (a room or a door arriving,
  `Reconcile`) convert with `ToRoom` and `ToOpening`; `ClientAudioSystem` does the same for a room that moved.
- Callers: 31 calls of `GenerateRegions` and `AddFaceOpenings` (`ClientWorldState`, `PathProbeSpike` and 16
  test classes) now name `EntityAcoustics`. Tests and spikes that put a region or a portal straight on a map
  write `new Room` or `new Opening`; `OpenAirReverbTests` hands `RoomAcoustics` a `Room` (`ToRoom` where it
  reads a map's definitions).

### 17.3 What moved

By `git mv`, namespaces unchanged (decision 6):

| From | To |
|---|---|
| `OpenFPS.Common/AcousticMap.cs`, `RoomAcoustics.cs`, `OpeningRoutes.cs` | `OpenFPS.Acoustics/` |
| `OpenFPS.Common/Systems/FaceOpenings.cs`, `AcousticVolumeGenerator.cs` (namespace `OpenFPS.Common.Systems`) | `OpenFPS.Acoustics/Systems/` |

- They bind in Acoustics with nothing from Common: the values were the only thing they still took from it.
- `InternalsVisibleTo`: Acoustics' grant to Common went (`OpeningRoutes` called `Diffraction.MinimiseOnEdge`
  from Common); Acoustics grants the tests only, which reach `WallTransmission.Faces` and the opening routes'
  cache and `MaxChainedBoxes`. Common's grant to the tests went too: it was for `OpeningRoutes`' internals, and
  nothing internal is left in Common that a test uses (the tests build without it).
- Project references unchanged. OpenFPS.Acoustics is 19 files (12, the two values and the five moved);
  OpenFPS.Common 31 (35, `EntityAcoustics` in, five out).

### 17.4 The wire hash and the door fingerprint

- `WireContract.Hash` covers all of Acoustics (`WireLibrarySource` takes `..\OpenFPS.Acoustics\**\*.cs`,
  `Systems/` with it), so the moved files are still in it, and `EntityAcoustics` is in it as part of Common. The
  hash changes with the paths: `508e90527856` at d1013eb6, `68e0889d57c7` with the values, `bee72a307455`
  after the move, `9cd81ded2075` with the comments of the last commit. Checked at the move: a comment appended
  to `Systems/FaceOpenings.cs` changes it (`302c6da23d5d`), and taking it out gives `bee72a307455` back. A client and a server from either side refuse each other at login,
  as for any edit to Common.
- `DoorModelFingerprint` unchanged (`978619539e83`): none of its fourteen sources reads the moved files or the
  new values, so door render caches stay good.

### 17.5 The ratchet

| | Before (d1013eb6) | After |
|---|---:|---:|
| Crossings (references) | 565 | 384 |
| Allowance rows (file, host type) | 64 | 51 |
| Layering references | 0 | 0 |
| Files in `files.tsv` | 358 | 361 |

- What went, 181 references: `AcousticVolumeGenerator` 120 (all of its rows: the entity reads are the
  adapter's now), `RoomAcoustics` 15, `OpeningRoutes` 15, `AcousticMap` 2, `FmodAudioProvider` 19 (both rows),
  `SpatialAcoustics` 5 (`RegionComponent`), `OpeningGraph` 5 (`PortalComponent` 12 to 7).
- `OpeningGraph` keeps 7 `PortalComponent` references: the door leaves it reads off `EntityDefinition.Portal`
  (`IsDoorLeaf`, `Declared`), with its other reads of entities and snapshots. They go with the world input
  (stage 6).
- `allowed.tsv` only shrank, in the commit that lowered it; the move changed no line (the moved files have no
  crossings). `files.tsv` gained `Room.cs`, `Opening.cs` (library, by the Acoustics folder rule) and
  `EntityAcoustics.cs` (host: a rule in `classify.py`), and five paths changed.
- `LibraryReferencesOnlyLibrary` unchanged: Acoustics references only the runtime, Geometry and Serilog.
- The survey follows the grants (`Program.cs`: Common grants nothing, Acoustics the tests).

### 17.6 Checks

- Every project builds: Geometry, Native, Acoustics, Sound, Common, the server, Client.Core, the GTK client, the
  Windows client (`EnableWindowsTargeting`), the lab, the tests.
- The guards after each commit: LibraryBoundary, RenderFingerprint and EmitterStreamReplay, 31 passed. None
  of the three was regenerated.
- After the move, in four runs: Opening, Region, Portal, Acoustic, RoomFlood, WireContract: 170 passed.
  Reverb, ClientAudio, NetworkTrim, DistantUpdates, BorrowedVoice: 96 passed. Door, Geometry: 401 passed
  (7 minutes). SteamAudio and TileSceneSet: 18 passed and 4 skipped without Steam Audio; with
  `OPENFPS_STEAMAUDIO_TESTS` set, 21 passed and 1 failed.
- That one, `AsyncAcousticWorkerTests.WithoutSteamAudioNothingSimulatedIsClaimed`, is a test of the worker
  without Steam Audio; with the variable set, `SteamAudioEmbreeFactAttribute` loads phonon at discovery for
  the whole test process, so the worker finds it. A wider run with the variable set also failed its two
  neighbours and `OpeningRoutesTests.TheOneShotPathAndTheSustainedPathAgree`; all four pass without the
  variable. Run the opt-in on `TileSceneSetTests` alone, as its comment says.

### 17.7 Left for stage 5 and after

- The flood (docs/GEOMETRY.md 12.6 item 1): `GenerateRegions` onto the rooms flooded from the walls, region
  ids unchanged, on the other branch. Done 2026-10-10; then `Room` gained what the flood measures (`Volume`,
  `FaceAreas`, `FaceAbsorption`, `Extent`), set by `RoomAcoustics.Measured` from a `RoomFlood.Lining`, so the
  library's room is no longer only the component's six fields.
- Stage 5: the statics in the moved files are `OpeningRoutes.ReverseGridOrderForParity` and `DebugOverTheTop`
  (lab levers), two thread-static scratch lists in `OpeningRoutes`, and `RoomAcoustics.FaceNames` (a table).
- Stage 6, the world input: all 384 references left. `RainField` 104, `SpatialAcoustics` 68,
  `AsyncAcousticWorker` 50, `OpeningGraph` 45, `SteamAudioScene` 27, `CabinWalls` 20, `AudioEmission` 18,
  `EarlyCopies` 17, `TalkerVoice` 16, `VehicleShadow` 15, `EngineReflections` 4.
- `classify.py` still has its rules for the Common paths the moved files had, as it kept stage 3's; they match
  nothing.

---

## 18. Stage 5 (first slice) as built (2026-10-10): the traced places and the weather per world

The first two items of stage 5's order: the traced reverb set and its two `Current` statics, then the wind and
the run-off. Each static was deleted with its last reader, so nothing compiles that still reads one. Two commits:
the traced places (c2ad82c4), then the weather (fd33a579). Behaviour unchanged: the guards pass
unregenerated (18.5).

### 18.1 The traced places

- `TracedReverbSet` was a static class: one listener trace, one echo tracer, one late field, one cabin and up to
  six room traces per process. It is an instance now, one per Steam Audio context. `FmodAudioProvider.Traced`
  holds it, and `AsyncAcousticWorker`, which owns the context, is handed it: `ClientAudioSystem` passes
  `AudioEngineFacade.Traced` (the provider's) to the worker it makes. A worker given none, as in the tests and
  most spikes, traces into a set of its own.
- Its `Dispose` is `Release` now: the worker calls it before it releases its context, as before, and the set
  can be configured again after. Before, any worker's `Dispose` released every world's traces, including a
  worker that had never made a context.
- `TracedReverb.Current` was set and cleared and never read. It is gone.
- `TracedEchoes.Current` was read by the traced echoes' mix callback. A `TracedEchoRig` now carries the tracer
  it was attached with (`Echoes`, set in `AttachEchoRig` before the slot), and the mix plays only while that
  tracer is live (`IsLive`: from its first scene until it is disposed, which is when `Current` was set and
  cleared). With one tracer per world, which is what a world has, the mix reads the same object it did.
- The `/reverb` and `/echoes` readouts read the provider's set, so they are the provider's instance methods,
  reached through the facade (`AudioEngineFacade.TracedReverbStatus`, `TracedEchoesStatus`). The two numbers
  the late field's readout keeps between frames (`_lateLawKNow`, `_tailLeanNow`) are the provider's fields.
- The lab's spikes that build a provider and configure the set themselves make the provider first and
  configure `provider.Traced`; `TracedBinaural.Report` takes the set it reports on; `PaLeakSpike` hands its
  worker the provider's set, as the game does.

### 18.2 The weather

`WorldWeather` (`OpenFPS.Sound/WorldWeather.cs`) is one audio world's weather. Its interface:

| Member | What |
|---|---|
| `Wind` (get, set) | the `WindWeather` ramp the voices read; swapped whole, so the mixer thread never reads half of one broadcast |
| `Runoff` | the rain on its way to the gutters and drains (`Runoff.Update(rainMmPerHour, now)` once a frame) |
| `Ground` | the water over the ground the drainage lines carry (`GroundWater.Load` with the server's state) |
| `MeanSpeed`, `FromDegrees`, `Turbulence` (get, set) | the wind now; setting one makes a steady wind (the lab's levers, as `WindField`'s were) |
| `SpeedAt(x, height, z, seconds)` | the wind at a place and moment under this weather |

- The host fills it and it fetches nothing. open-fps's client writes it where it wrote the statics: the session
  sets `Wind` and loads `Ground` on every `WorldStateUpdate` (`ClientGameSession`), and `ClientAudioSystem.Update`
  advances `Runoff` with the rain falling. A later feed of real observations reaches it the same way, through
  the server's broadcast, or a host that has its own weather sets the three itself.
- Who holds it: `FmodAudioProvider.Weather`, beside `Traced`, and `AudioEngineFacade.Weather` is that one (or a
  weather of the facade's own when the provider is not FMOD, as in the tests). The provider is the deepest
  owner both the voices and the host reach today; the audio world of stage 7 takes it over.
- Readers take it, never a default. The nature voices (`NatureVoiceState` and its five kinds, `WaterTapState`,
  `PlacedNatureVoice`) and `EarWindState` take a `WorldWeather` in their constructors, required, so a voice
  made without the world's weather does not compile; the provider passes its own. The synths take the wind
  they read: `FoliageSynth.ReadWind` and `ReadWindAt`, `FireSynth.ReadWind` take a `WindWeather`.
  `RunningWaterSpec.FlowNow` takes the `WorldWeather` whose run-off or ground water it reads. `EarWind.Hear`
  already took its weather.
- `Runoff` is a sealed class: one per world, its ladder (`Rungs`) still a static table. `GroundWater.Shared`
  went into `WorldWeather.Ground`; `GroundWater.Held` (the lab's lever) is an instance field, so the server's
  ground water has one too, never set.
- `WindField` keeps what is pure: the log law, the eddies, `Gust` and `SpeedAt` of a given weather,
  `VelocityAt`, `Carry`, and `Now()`. Gone: `Weather` with its `_weather`, `Hold` with its `AsyncLocal`,
  `MeanSpeed`, `FromDegrees`, `Turbulence`, `Downwind`, and the overloads of `MeanAt`, `Gust` and `SpeedAt`
  that read the current weather.
- `WindField.Now()` stays one shared world time: UTC seconds since 2026-01-01, which the server and every
  client agree on for the gusts, a lit fire's age and a hob's key. It is a clock, not a world's state. When
  the monotonic clock goes behind `IAudioClock` (4.1), this is its `WorldTime`; its readers (the nature voices,
  the ear wind, the rain's clock, the stove, `ClientWorldState`'s wind ramp, the server's hob and weather
  broadcast) are the ones to move then.
- Tests and spikes that held a wind (`WindField.Hold`) or set the global now build a `WorldWeather` and hand it
  to what they make, or set the facade's (`h.Facade.Weather.Wind`). The emitter-stream replay sets its
  facade's wind still, where it held it still; its run-off is its world's own, so it starts empty, as the
  replay's `Runoff.Reset` made it. A shared weather written by a session test can no longer reach a test
  beside it (WideSourcesTests' 1.45 dB of 2026-10-06).

### 18.3 What is left of stage 5

`AudioClock` behind `IAudioClock` is built (18.6), and the world time and the machine's clocks with it (18.7).
The rest but the catalogue is built too (18.8, with what it left). In the order of section 8, as it stood: `AudioPhysics` and
`MixerQuality.MixerRate` into the world's atmosphere and mixer format; `EarModel` and `Loudness` into
`HearingSettings`; `MachineRegistry` and `ModelLibrary` into a `ModelCatalog` (built 2026-10-16 with
package stage 2: the instance is `Catalogue`, in `OpenFPS.Models`, behind the two static classes; see
docs/ENGINE_PACKAGES.md, stage 2); the console levers into `MixSettings`; the lab levers into `LabLevers`. Seen on the way and left for those:
`FmodAudioProvider._tracedEchoIds` and `HasTracedEchoes` (static, read by `ClientAudioSystem`), `TracedEchoesOn`,
`TailDb` and `CopiesDb` (console levers), `TracedReverb.SimulatedType`, `RawTail`, `OneChannelLate` and
`LabProbeSeconds` (lab levers), `OwnVoiceRing.Shared` and `Talkers._all`.

### 18.4 The ratchet and the statics

| | Before (cf82a7d9) | After |
|---|---:|---:|
| Crossings (references) | 384 | 384 |
| Allowance rows (file, host type) | 51 | 51 |
| Files in `files.tsv` | 362 | 363 |
| Library statics that can change (survey, section 4) | 391 | 363 |
| of them written from outside their type | 68 | 62 |
| of them reassigned by their own type | 71 | 54 |

- No crossing was in these statics, so `allowed.tsv` is unchanged; `files.tsv` gained `WorldWeather.cs`
  (library, by the Sound folder rule).
- What went: `TracedReverbSet`'s twelve fields and its lock (the lock is readonly, so not counted),
  `TracedReverb.Current`, `TracedEchoes.Current`, `FmodAudioProvider._lateLawKNow` and `_tailLeanNow`, `WindField.Weather`, `_weather`, `_held`, `MeanSpeed`,
  `FromDegrees`, `Turbulence`, `Runoff._held`, `_rain`, `_last`, `Held`, `GroundWater.Shared`, `Held`. Three
  came in on the host side and are not counted: a lab spike's weather (`NatureSpike.Air`) and two test
  classes' (`NatureTests.Air`, `RankingByLoudnessProbe.Breeze`), each read only by its own class.

### 18.5 The wire hash and the checks

- `WireContract.Hash` covers `OpenFPS.Sound` outside `Core/`: `Wind.cs`, `Runoff.cs`, `GroundWater.cs`,
  `RunningWater.cs` and the new `WorldWeather.cs` are in it, so it changes (aba568c5fa97 at cf82a7d9 and after
  the first commit, 26e9f58973a1 after the second). A client and a server from either side refuse each other at
  login, as for any edit to Common. Nothing sent changed. `DoorModelFingerprint` unchanged (978619539e83).
- Every project builds: Client.Core, the GTK client, the Windows client, the lab and the tests (and so
  Geometry, Native, Acoustics, Sound, Common and the server).
- The guards (LibraryBoundary, RenderFingerprint, EmitterStreamReplay) after each commit, none regenerated:
  31 passed.
- After the second commit, in four runs, each alone on the machine:
  - LibraryBoundary, RenderFingerprint, EmitterStreamReplay, Wind, Weather, Rain, Runoff, RunningWater,
    RoadWater, GroundWater: 323 passed, 1 failed. The one,
    `DspCallbackTests.AGrainIsAHannWindowOfItsSourceAtTheVoicesTrim`, counted 1,896 bytes allocated over its
    callbacks with other classes running beside it; it passed on its own, with the rest of DspCallbackTests
    (59 passed). It renders a granular voice, which none of this touches. Under the same filter it then passed
    three times on the branch merged with main (862b747f) and three times on main (259f1ad3): seen once in seven.
  - Nature, Foliage, EarWind, Ambience, Fire, Waves, WideSources, MixerRate, WoodChorus, RankingByLoudness:
    155 passed.
  - Reverb, SteamAudio, TracedEcho, ClientAudio, DistantUpdates, BorrowedVoice, AsyncAcousticWorker,
    Degradation, EarlyTail, DiffuseLate, TileSceneSet, GasHob: 142 passed, 4 skipped (the Steam Audio opt-ins).
  - With `OPENFPS_STEAMAUDIO_TESTS` set, on TileSceneSetTests, DiffuseLateTests and LayersInContactTests
    alone: 24 passed.
- No test drives a `TracedReverbSet` through a real provider, so the lab did: `--clap-room` (FMOD and Steam
  Audio) reports "listener trace ready", six traced echo rigs, and a traced tail of 0.8 s T20 in the flat.

---

### 18.6 The clock (second slice, 2026-10-12)

Made on Windows and sent back as a patch. Behaviour unchanged: the eight streams from
before and after, run on one machine, are the same line for line, and the guards pass unregenerated.

- **The static is gone.** `AudioClock` (a `Stopwatch` started at type load, with a test's override) is deleted;
  nothing compiles that reads it. In its file (`OpenFPS.Sound/AudioClock.cs`): `IAudioClock` (`Now`, a monotonic
  clock never reset, and `WorldTime`, the shared UTC count), `StopwatchAudioClock` (a running game's) and
  `SteppedAudioClock` (a test's or an offline render's: set by hand, or reading its holder's own time).
- **Who holds it.** The provider, beside `Traced` and `Weather`: `FmodAudioProvider.Clock`, one of its own
  unless its host gives it one (`init`). `AudioEngineFacade.Clock` is that one, or the one the facade was given
  when its mixer has none (a test's), or a stopwatch. The audio world of stage 7 takes it over.
- **The library's readers take it.** The provider and its ear loop read `Clock` (20 reads). A train's timeline
  is given it as it is made (`TrainVoiceState`'s constructor, since it reads the clock there; its voices read
  their train's). An engine's wheel strikes and a machine's thermostat read `EngineVoiceState.Clock` and
  `MachineVoiceState.Clock`, which the provider sets as it makes them. Made alone, as in an offline render or a
  test, each of the three has a clock of its own: nothing is stamped for it there.
- **The host's readers.** `ClientAudioSystem` reads its facade's (12 reads). The session gives the same one to
  its `ClientWorldState` (which stamps positions as they arrive), its `LocalPlayerController` (and through it the
  stride) and its `OtherBodies`, and reads it itself. So a position is stamped on the clock it is aged on, as
  when there was one clock per process.
- **A world on another clock is said.** Each of those host classes has a clock of its own until it is given one,
  so a `ClientWorldState` nothing listens to needs none. The mistake that leaves is a world listened to and
  never given the audio's clock: every moving thing placed early or late by the two clocks' difference. Its
  stamps then read after the audio's now, which on one clock cannot be, and `ClientAudioSystem.Update` logs it
  once (`WorldOnAnotherClock`). The lab's sixteen instruments that build a world and an audio system give the
  world the facade's clock.
- **The server keeps its own:** `GameServer.Clock`, which it hands its `PlayerStore`; `CombatService` reads its
  server's. What stamps a death and what later asks how long ago it was read one clock, as before.
- **The replay** gives its facade a stepped clock reading the replay's own time, from the start; the
  `AudioClock.UseForTest` override is gone with the static.
- **Not moved, and why** (moved since: 18.7)**.** `WindField.Now()` is still read directly (the nature voices, the ear wind, the rain's
  clock, the stove, `ClientWorldState`'s wind ramp, the server's hob and weather broadcast): `IAudioClock.WorldTime`
  is there for them, and `StopwatchAudioClock` answers it with `WindField.Now()`, so moving them is the same
  mechanical change whenever it is wanted. The `Environment.TickCount64` and `DateTime.UtcNow` reads of 4.1
  (34 in 7 library files) are not moved either. `ClientAudioSystem`'s own `Func<double>` clock (a second
  stopwatch in the game, the frame clock in tests) is as it was.
- **Statics.** One library static that can change is gone (`AudioClock._test`), with the readonly `_clock`.
  No crossing was in it, so `allowed.tsv` and `files.tsv` are unchanged (`AudioClock.cs` keeps its name).
- **The wire hash** covers `OpenFPS.Sound` outside `Core/`, and `AudioClock.cs` is there, so it changes: a client
  and a server from either side of this refuse each other at login, as for any edit to Common (b4fad80918a5 at
  092caf08, 2a0f2a6e1c1d after). Nothing sent
  changed.

## Decisions (Cody, 2026-10-06)

- Five projects: Geometry, Acoustics, Sound, Native (FMOD and Steam Audio bindings), Audio (the runtime and
  the host-neutral world). FMOD stays out of the server.
- Vehicle physics goes in Sound, as Resonance did, on the condition that it stays physical: no shortcut
  that trades realism for convenience moves with it.
- Start stages 0 to 2 (guards, Native, Geometry) right after geometry stage 2 lands, so the two do not
  collide.
- Resonance takes the library as a git submodule pinned to tagged versions.
- The other defaults stand: namespaces unchanged during the moves, Serilog kept, a library SourceSpec
  that mirrors SoundEmitterComponent.
- Why (Cody, 2026-10-07): "we're separating concerns in the code not just for resonance's use, but because
  it's just good coding practice." The split is judged as open-fps's own architecture: clear boundaries and
  one-way dependencies between the projects, whatever Resonance ends up consuming.

### 18.7 The world time and the machine's clocks (third slice, 2026-10-12)

Made on Windows and sent back as a patch. Nothing a player hears changes: in the game the world's clock is a
stopwatch and the world time is the shared UTC count, as before.

- **The world time is the clock's.** Every reader of `WindField.Now()` in the library and its two hosts now
  reads its own world's `IAudioClock.WorldTime`:
  - the weather: `WorldWeather.Clock` and `WorldWeather.Now`, which its `MeanSpeed`, `FromDegrees` and
    `Turbulence` read;
  - through the weather they already hold, the nature voices (the wind at a tree or a fountain, a fire's age,
    the placed voices' control) and the ear wind;
  - the rain's swell and a hob's knob: `RainVoiceState` and `StoveVoiceState` take the clock as they are
    made, optional as a train's is, and the mixer passes its own;
  - `ClientAudioSystem` (whether a hob has gone quiet) reads its facade's clock, `ClientWorldState` (where
    the wind's ramp starts) its own, the server (a hob's press, the weather broadcast) `GameServer.Clock`.
- **`WindField.Now()` stays as what the shared world time is.** `StopwatchAudioClock.WorldTime` and a
  `SteppedAudioClock` whose world time was not set answer with it. The lab's three spikes and the tests that
  make a fire's or a hob's key by hand still call it: they make keys for voices that read that same time.
- **Who gives the weather its clock.** The mixer: `FmodAudioProvider.Weather` and `Traced` are on its
  `Clock`, from the constructor and again when a host gives it one (`init`). A facade with no FMOD mixer
  makes its weather on the clock it was given. A `WorldWeather` made alone has a clock of its own.
- **The machine's clocks, by what each read was for.** The 34 reads of `Environment.TickCount64` and
  `DateTime.UtcNow` in 7 library files (4.3), and three more the new guard found.
  - *How old something in the world is: the world's clock, 19 reads.* `AsyncAcousticWorker` (15): how long a
    simulated path is held when the pool is full (1 s), how long a recent answer stands for a neighbour
    (1.5 s), when a source nobody asks about is released (5 s), how long a route is reused (0.5 s, 2 s at
    most), its three log limiters, and how often the doors' scene (0.3 s) and the routes (3 s) are made again.
    `SpatialAcoustics` (1): the same door wait for the routes it makes itself. `LateField` (1) stamps its
    answers and `FmodAudioProvider` (2) ages them. `ClientAudioSystem` gives the worker and its
    `SpatialAcoustics` the facade's clock; `LateField` has its set's (`TracedReverbSet.Clock`, the mixer's).
    A worker or a `SpatialAcoustics` made alone has a clock of its own.
  - *Waits on real work: `RealTime`, 14 reads of the survey's and three written since.* The five seconds a retired native scene or tile set is kept
    before it is freed (the worker, 5) and a retired cabin trace (`TracedReverb`, 2): a tracer's thread may
    still hold it, so a stepped clock that jumped would free it under a running trace, and one standing still
    would never free it. How long a scene's build took (the worker, 3). How long a sound's decoding is given
    before it is reported (`FmodAudioProvider`, 2). Whether the microphone is still delivering (`OwnVoice`,
    2). Written since the survey, and of the same kind: how long after Steam Audio would not make a traced
    stage before one is tried again (`TracedStages`, 3). `RealTime` is a monotonic counter (`Environment.TickCount64`, `Stopwatch`), where
    `DateTime.UtcNow` could step when the machine's calendar is corrected.
  - *The shared world time itself:* `Wind.cs`, 1 read.
  - *Three the survey did not count:* `AudioEngineFacade`'s loop timed each pass with `DateTime.Now` (a
    `Stopwatch` measure now), and `RainField` seeded its near drops from `Environment.TickCount` when given
    no seed (`Random.Shared` now).
- **Stamps.** The worker and the late field keep their stamps as whole numbers and read zero as "never".
  `AudioClockStamps.StampMs` and `StampTicks` count from a day before the clock's own zero, so a stamp is
  never zero or near it whatever the clock reads (a stepped clock starts at nought), and the arithmetic round
  each read is unchanged.
- **The guard.** `LibraryBoundaryTests.The_library_reads_the_machines_clocks_in_one_place`: no library file
  but `AudioClock.cs` and `Wind.cs` reads `Environment.TickCount`, `DateTime.UtcNow` or `DateTime.Now`.
  A new read anywhere else fails it with the file and the line.
- **In a test or an offline render** the waits above follow the stepped clock: a door's scene is made again
  after 0.3 s of the world's time, not the machine's. A harness whose clock never moves makes the first
  rebuild (nothing has been stamped yet) and then waits for its clock.
- **Statics.** None gone and none that can change added: `RealTime` and `AudioClockStamps` hold nothing.
  `files.tsv` and `allowed.tsv` are unchanged (no new file, no new crossing).
- **The wire hash** changes, as `AudioClock.cs` and `WorldWeather.cs` are in `OpenFPS.Sound` outside
  `Core/` (6670f1e3b2c1 at 936576a4, 20438ce0ed1c after). Nothing sent changed. A client and a server from either
  side of this refuse each other at login.
- **Not run here** (no Steam Audio on the Windows machine): the worker's simulated paths, its scene rebuilds
  and retired scenes, the late field and the cabin traces. The patch's README lists them by file and method.

### 18.8 The air, the mixer's rate, the hearing, the mix and the lab (fourth slice, 2026-10-16)

The rest of stage 5 but the model catalogue (package stage 2's `Catalogue`). Each static went with its last
reader, so nothing compiles that still reads one. Behaviour unchanged: the stored streams, the render
fingerprints and the spoken lines pass unregenerated, and the door fingerprint is the same (f401bda46391). Made
on bbd3f7f8 and rebased onto a5bada00 (package stage 2's catalogue, the wind's direction, the air's stir).

- **Who holds what.** The mixer, beside `Clock`, `Weather` and `Traced`, and `AudioEngineFacade` reaches the
  same ones (or ones of its own when the mixer is not FMOD, as in the tests):

  | Was | Now |
  |---|---|
  | `AudioPhysics.CurrentSpeedOfSound`, `CurrentAirCelsius` | `Atmosphere` (`OpenFPS.Sound/Core/Atmosphere.cs`): the temperature the weather sets and the speed of sound in it, by `AudioPhysics.SpeedOfSoundAt`, which reads `Air`. `FmodAudioProvider.Atmosphere`. |
  | `MixerQuality.MixerRate` | `FmodAudioProvider.MixerRate`, what FMOD granted; `AudioEngineFacade.MixerRate`. |
  | `EarModel.Enabled`, `ListeningLevelDb`, `Loudness.DynamicRangeCompression`, `RankOnPlayedGain` | `HearingSettings` (`OpenFPS.Sound/Hearing/HearingSettings.cs`): `Compression`, `EarModelOn`, `ListeningLevelDb`, `RankOnPlayedGain`. `FmodAudioProvider.Hearing`. |
  | `FmodAudioProvider.TailDb`, `CopiesDb`, `CabinDb`, `TracedEchoesOn`, `ReducedFarEngines`, `EngineSynth.ValveJetNoise` | `MixSettings` (`OpenFPS.Sound/Core/MixSettings.cs`). `FmodAudioProvider.Mix`. |
  | `FmodAudioProvider._tracedEchoIds`, `HasTracedEchoes` | instance members; the host asks `AudioEngineFacade.HasTracedEchoes`. |
  | `Talkers._all`, `OwnVoiceRing.Shared` | `FmodAudioProvider.TalkerStreams` and `OwnVoice`. `Talkers` keeps only the keys. |
  | `TracedReverb.SimulatedType`, `RawTail`, `OneChannelLate`, `LabProbeSeconds`, `SmoothTail.FromFiftyMs`, `TracedReverbDsp.LabNoPreDelay`, `DiffuseTail.LateEarVelvet`, `AsyncAcousticWorker.TraceProvenance`, `RouteAnswers.RetainSuperseded`, `TileSceneSet.RecycleShare`, `StoveVoiceState.LabCreated`, `EngineVoiceState.LabAlignProbe`, `EngineSynth.DebugLegacyDiesel`, `DebugRigidValves`, `DebugSoloTailpipe`, `RunningWaterSynth.LabNoise` | `LabLevers` (`OpenFPS.Sound/Core/LabLevers.cs`). `FmodAudioProvider.Lab`, which its traced set and stages, its stoves, engines and running water are made with; `AsyncAcousticWorker.Lab` (the host gives it the facade's); an engine, a trace or a tile set an instrument makes itself takes its own. |
  | `FireSynth.PuffSwing` and the other ten fitted figures | `FireTuning`, handed to the synth as it is made (its constructor reads them); a new one is the fitted fire. |
  | `StruckThings.Heard` | `RenderPascals`' `heard` argument. |

  The air's, the hearing's and the mix's members are volatile reads and writes, as those statics were: the mixer
  and the render pool read them while the game thread or the console writes. The lab's are plain, as theirs were.
- **The host's side.** `ClientAudioSystem`, `WorldAudioPlayer`, `BirdLife`, `BeaconAids`, `RainField` and the
  rest read their facade's (`_audio.Hearing.Place`, `_audio.Atmosphere.SpeedOfSound`, `_audio.Mix.CopiesTrim`).
  `ClientWorldState.Hearing` (the session's is the facade's) sizes the woods as they are gathered. The heads put
  the saved levels and listening level into the facade's hearing (`ClientSettings.ApplyHearing(hearing)`),
  `/levels`, `/listening` and `/ear` change it, and the console's `/tail`, `/copies`, `/echoes`, `/cabin`,
  `/valveflow` and `/enginedetail` its mix. A settings file is saved with the hearing it was applied to, or
  the one `ClientSettings.Save` is handed; the session's other saves keep the file's own levels, which every
  change to them has already written.
- **The law takes the hearing.** `Loudness` keeps the law as pure functions of the compression
  (`PlaceAt`, `RenderCeilingDbAt`, `AudibleRange(level, compression)`, `HeardGainAt`); a world places through its
  `HearingSettings` (`Place`, `PlacedDb`, `TimbreCorrectionDb`, `HeardGain`, `AudibleRange`, `PlayedAtEarDb`).
  The library's readers take it: `EarWind.PlacedDb` and `RenderedDb`, `EarTimbres.CorrectionDb`,
  `TrainVoicing.LawGain`, `WoodChorus.Build`, `VoiceManager.HeardLevel` and `Audibility`, `NearDrops.Placement`,
  an engine's lift (`EngineVoiceState.LiftDb`). The synths that read it as they render have their world's, given
  by the mixer as it makes them: an engine (`EngineVoiceState.Hearing`, beside `Clock` and `Atmosphere`), a
  fire's bursts (`FireSynth.Hearing`), the wind at the ears (`EarWindState`, required). The server, which has no
  player, sizes its emitters at the shipped compression (`Loudness.AudibleRange(level, Loudness.DefaultCompression)`).
- **The mixer's rate.** A voice's state carries the rate of the mixer it plays in (`GranularVoiceState.MixerRate`,
  `SynthVoiceState.MixerRate`), set as the mixer makes it, so its callback reads no static. The traced set is given
  the rate when FMOD grants it (`TracedReverbSet.MixerRate`) and makes every trace, the late field and the echoes'
  tracer at it; the worker's simulator reads the set's. Made alone, they take `MixerQuality.DefaultRate`.
- **Defaults.** The game's mixer starts with `HearingSettings.FromEnvironment()` and `MixSettings.FromEnvironment()`
  (OPENFPS_LEVEL_COMPRESSION, OPENFPS_EAR_MODEL, OPENFPS_LISTENING_LEVEL, OPENFPS_ECHOES, OPENFPS_TAIL_DB,
  OPENFPS_COPIES_DB, OPENFPS_ENGINE_DETAIL, as the statics did). A new one is the shipped value, whatever the
  environment: a facade without FMOD, so a test under one of those variables no longer hears it.
- **Tests and the lab.** The replay's facade is its own world, so `RunScript` no longer pins the hearing, the air,
  the rate, the valves' rush or the talkers. A test that wanted the law makes a hearing of its own (`Law`, the
  shipped one) or reads its harness's (`h.Facade.Hearing`); the valve-flow tests hand their engines a mix without
  the rush (`ValveFlowSwitch.Off()`), so their collection that ran them alone is gone. Each lab instrument has one
  hearing (`LabHearing`, from the environment) shared with the mixers it makes (`new FmodAudioProvider { Hearing =
  LabHearing }`), so a spike that sets the compression hears it in its mixer as it did through the static.
- **Not moved, and why.**
  - The door models' levers (`KnobDoor.StemFolder`, `KeeperBendsStrike`, `PinTrace`, the other doors'
    `StemFolder`): their files are the door fingerprint's sources, and an edit renders every door again. With
    the next change to a door model.
  - `DoorRenderCache.Folder` and `ShippedFolder`: paths, for `AudioDataPaths` (7.4) with stage 6.
  - `CabinPaths.Enabled` and `LabOnePlace`, `ExtendedSources.Enabled`, `LayoutScale` and `ForceSpread`: read in
    static layout lookups (`CabinPaths.For`, `ExtendedSources.Layout`) the host and the mixer share; they go with
    the world input of stage 6, which hands those lookups their world.
  - `Constructions.PanelsOnlyForLab`, `OpeningRoutes.DebugOverTheTop` and `ReverseGridOrderForParity`,
    `EarlyReflections.FlutterTrace`: the geometric acoustics' traces and A/Bs, read inside static searches;
    candidates for 4.2's diagnostics, or an acoustics lever object passed with the world in stage 6.
  - `TriangleGeometry.Enabled` and `Incremental`, `MeshLibrary.Shared`, `PerfProbe.Enabled`: the geometry's and
    the server's as much as the sound's (docs/GEOMETRY.md), and a diagnostic.
  - `RainField.RoofRidesWithHead`: the host's.
- **Statics** (the survey's section 4, `tools/sound_boundary/run.sh`): 393 library statics that can change at
  a5bada00, 343 after; written from outside their type 63 to 24, reassigned by their own type 50 to 43. The 50 gone are
  those of the table above and their backing fields; by the survey's kinds, 39 written from outside, 7 reassigned
  by their own type, 2 never written (the fire's two estimates), a cache and a table. The ones that came in are
  the host's (the lab's `LabHearing` and a few spikes' own levers, the tests' `Law`, each read only by its own
  class) and are not counted. No crossing was in any of them, so
  `allowed.tsv` is unchanged; `files.tsv` gained `Atmosphere.cs`, `MixSettings.cs`, `LabLevers.cs` and
  `HearingSettings.cs` (library, by the Sound folder rule), and the engine packages' list the same four (Sound).
  The physics survey's crossings are unchanged.
- **The wire hash** changes, as `Loudness.cs`, `EarModel.cs`, `HearingSettings.cs`, `EarWind.cs`, `WoodChorus.cs`
  and others are in `OpenFPS.Sound` outside `Core/` (35a66e29964c at a5bada00, 73481dde067d after the
  air's commit, b5d6b5b0a99d after this one). Nothing sent
  changed. A client and a server from either side of this refuse each other at login.
- **Checks** (on a5bada00). Every project builds with no warnings: the server, the GTK client, the Windows
  client (`-p:EnableWindowsTargeting=true`), the lab and the tests. Filtered runs, each on its own:
  - the guards (LibraryBoundary, EnginePackages, RenderFingerprint, EmitterStreamReplay, SpokenLinesReplay,
    VoiceIdBand, VoiceRegistry, ModelKindTable, MapScoped, PhysicsBoundary, PhysicsReplay, PhysicsCrossMachine,
    RicochetTable, OneConstantPerLaw, MaterialName, Refraction), with WeatherWind, ModelLibrary, PresetHalves,
    Machine and the hearing's and the rate's readers (ear model, level compression, listening calibration, the
    client audio, ear overload, doors, woods, trains, the budget and the one rank, birds, crowds, loudspeakers,
    stairs, nature, wide sources, vehicles, cabins, the mixer's rate, login, the scope, chat, weapons, early tail,
    the placing thread, the clock, fire): 880 passed, 3 skipped;
  - the mix's, the talkers' and the lab's readers (traced echoes and reverb, Steam Audio, reflections following,
    own voice, talkers, borrowed voices, engine reads, propellers, tile scenes, routes, diffuse late, smooth tail,
    gas hob, engines, struck things, running water, the provider's rank, callbacks, the worker): 352 passed, 9
    skipped (the Steam Audio opt-ins);
  - with `OPENFPS_STEAMAUDIO_TESTS` set, TileSceneSet, DiffuseLate, LayersInContact, TracedPlacement, ThinPanel and
    LateLawPlace: 34 passed;
  - with `DOTNET_PROCESSOR_COUNT=4`, the boundaries, the stored streams, the spoken lines, the physics replays and
    the fingerprints: 82 passed.
  None regenerated anything. The three surveys' `run.sh` agree with the lists in the tree.
- **Not run here:** nothing through FMOD. The mixer's own reads (the voices' rates, `HasTracedEchoes`, the
  console's levers on a live mix, `/levels` and `/listening` in a session) want a session or the lab's
  `--clap-room` and `--driving` on this machine.

---

## 19. Stage 6 as built (2026-10-16): the world input, then `OpenFPS.Audio`

The library reads the world through one interface it owns, and no library file names a host type any more: the
ratchet's allowance went from 358 crossings in 11 files to none (`OpenFPS.Tests/LibraryBoundary/allowed.tsv` is
empty). Behaviour unchanged: the stored streams, the render fingerprints and the spoken lines pass unregenerated.
`OpenFPS.Audio`, the moves and the world's options and paths are the second half (19.7 to 19.13).

### 19.1 The world input

`IAcousticWorld` (`OpenFPS.Acoustics/AcousticWorld.cs`) is what 7.3 proposed, with what the readers turned out to
need:

| Member | What it is | Read by |
|---|---|---|
| `Geometry`, `GeometryStale`, `GeometryVersion`, `TileMetres` | the static solids as triangles, those being rebuilt, the count of tile changes, the tile size | the worker, the routes, the reflections, `AcousticRays` |
| `Rooms` | the `AcousticMap` (rooms and openings as values, stage 4) | everything that asks a place |
| `Air` | `AirState`: °C, humidity, millibars, the absorption multiplier | the air's loss on every path, the rain |
| `BodyCount`, `TryGetBody`, `AllBodies` | every thing with a box, as an `AcousticBody` | the scene's boxes, the region boxes, the rain's leaves |
| `MovingCount`, `MovingAt` | what moves, without a list | vehicle shadows, cabins, the rain on cars |
| `Near`, `Unindexed` | what a ray has to test as boxes: filed round a point, or what the triangles do not hold | `AcousticRays`, the rain survey |
| `DoorLeaves` | each door leaf where it stands and the doorway it shuts (`DoorLeaf`) | the routes' doors, the worker's door rebuilds, the aids' doorway marks |
| `TerrainSolids` | the tiles of ground, as solids | the scene and the routes |

`AcousticBody` is an entity as the sound meets it: pose, velocity, collider shape and size, solid, fixed, moves,
door leaf, material, an authored absorption, hollow and its shell, the wall's build, a room's box, what it is voiced
as and a vehicle's windows. `AirState` is in Acoustics, not `Atmosphere` (Sound, a layer above): the air the world
says, not the speed of sound the mixer keeps. `IAcousticWorld` names nothing of the physics: physics stage 3's
`IPhysicsWorld` is a separate view, and neither project references the other.

**Who fills it.** `WorldSnapshot` implements it (explicitly, so the snapshot's own fields keep their names), reading
each answer off the snapshot as it is asked; the entity-to-body rules are `EntityAcoustics.BodyOf`, `LeafOf` and
`IsDoorLeaf` (moved there from `OpeningGraph`), and an `EntitySnapshot` converts to an `AcousticBody` implicitly, so
the host's call sites read as they did. The grid walk the occlusion did is `WorldSnapshot.EntitiesNear`, which
`SpatialService` and the view share. A client adapter that is not the snapshot is for the second half.

**The risk (section 10, stage 6).** The worker holds the view it was given on its own thread. A snapshot is
immutable once built (`ClientWorldState.GetSnapshot`), and the view caches nothing against it, so it is exactly as
immutable as the snapshot. `AcousticWorldViewTests` holds it: a view taken before a door swung, a bus drove across,
a wall went up and the air changed reads the same afterwards while the next view differs; and a worker given a view
answers from it while the world gains a wall between ear and source, until it is handed the next. Proved by
breaking it: built into the cached snapshot in place (the view following the world), both tests fail.

### 19.2 What takes it

- `AsyncAcousticWorker` (`UpdateWorld`, `GetLastWorld`, the door leaves through `DoorLeaves`), `SpatialAcoustics`,
  `OpeningGraph`, `CabinWalls` (`AcousticBody` for a car), `VehicleShadow`, `EngineReflections.SyncGeometry`,
  `SteamAudioScene.BoxesFromWorld`, `RainSurvey.Run` and `RainField.Update`. The rain is handed what is falling
  (`WorldSnapshot.Falling`, the rule that was inside `RainField`), since precipitation is the weather's, not the
  world's shape.
- `SpatialService`'s acoustic queries are `AcousticRays` in Acoustics, over the view: `Occlusion` and
  `MultiPointOcclusion` (per band, through `Constructions`), `RegionAt`, `FirstSurfaces` (was `RaycastAll`) and
  `FirstMaterial` (was `RaycastMaterial`). `SpatialService` keeps the game's rays (sight, the scope, prediction) and
  forwards the moved ones, so its callers are unchanged. `SpatialAcoustics` no longer takes a `SpatialService`; it
  asks `AcousticRays` and has `RaycastMaterial` for the plain ray the aids and the birds ask, leaving out
  `ListenerBodyId` (the game set the service's own id to the same value). Naming a zone (`GetZoneAt`, named places
  first) is the host's, an extension in `SpatialService.cs`.
- `PlanRoomEchoes`, `RoomEcho`, `MirrorShare` and the window, cap and second-order constants are `RoomEchoes` and
  `RoomEcho` in Acoustics; `EarlyCopies`, `WorldAudioPlayer` and `ClientAudioSystem` call them there.
- `TalkerStream` takes an `IVoiceDecoder` (rate, frame, longest frame, decode with forward error correction);
  `TalkerStreams.For` takes a factory. `VoiceCodec` stays in the client, with `OpusVoiceDecoder` beside it.
- `AudioEmission` takes values (an authored offset, whether it is synthesised, its sound id; a pose); the entity
  overloads are `EntityEmission`, in Common, and its callers moved to it.
- `SightIndex.Refresh` reads the doorways through `DoorLeaves`: the aids read the sound's scene view, as
  docs/ENGINE_PACKAGES.md's decision 8 has it.

### 19.3 The statics

- `RainField.RoofRidesWithHead` is `LabLevers.RainRoofInTheWorld` (the lab's `--cabin roof=world` sets its mixer's).
- Left for the second half, and why: `CabinPaths.Enabled` and `LabOnePlace` are read in `CabinPaths.For`, which the
  engine's processor calls in the mixer; they become options of the audio world with `OpenFPS.Audio`, not of the
  world input. `ExtendedSources.Enabled`, `LayoutScale` and `ForceSpread` are being worked on in another branch (the
  extended sources). `DoorRenderCache.Folder` and `ShippedFolder` go into `AudioDataPaths` with the rest of 7.4's
  paths, which the second half's host interface carries.
- **Counts** (the survey's section 4): 343 library statics that can change before, 350 after; written from outside
  their type 24 to 23 (the rain's roof), reassigned by their own type 43 to 43. The rise is per-thread scratch
  (54 to 62, 4.2's allowed kind): the occlusion's seven buffers came into the library with `AcousticRays`, where
  they were the host's `SpatialService`'s, and one list of door leaves in `SpatialAcoustics`.

### 19.4 The ratchets

- Library: crossings 358 to 0. `files.tsv` gains `AcousticRays.cs`, `AcousticWorld.cs`, `RoomEchoes.cs`
  (Acoustics) and `EntityEmission.cs` (host); `tools/sound_boundary/classify.py` sorts `EntityEmission.cs`.
- Engine packages: crossings 1,178 to 814. `allowed.tsv` falls in every row it changed: the worker, the cabins,
  the reflections, the routes' graph, the tracer, the vehicle shadows, the talkers, the early copies and the scene
  to nothing or next to it (their last references are `AudioEmission`'s constants, which are Common's until the
  second half moves the file), the rain 104 to 2, the aids' doorway marks (`SightWatch`) 68 to 48, `SightGrid` 96
  to 94, `BeaconAids` 8 to 6. `files.tsv` gains the same four files (`tools/engine_packages/classify.py`).
- Physics: unchanged (its crossings list is the same).

### 19.5 The wire hash and the checks

- **The wire hash** changes (b5d6b5b0a99d at 12286be3, 8b2a5752e92b after): `WorldSnapshot.cs`, `EntityAcoustics.cs`,
  `AudioEmission.cs` and the new files are in Common and Acoustics, which it covers. Nothing sent changed. A client
  and a server from either side of this refuse each other at login. The door fingerprint is unchanged
  (f401bda46391).
- **One difference, in tests only.** A snapshot entity with no definition was a throw inside the tracer; it is now a
  thing with no box. No snapshot the client builds has one. The worker's test of a tracer that fails now hands it
  a world whose every answer throws (`UnreadableWorld`), and the window test finds the car again after its windows
  go down, since a body is a value (as the game finds it every frame).
- **Checks.** Every project builds with no warnings: the server, the GTK client, the Windows client
  (`-p:EnableWindowsTargeting=true`), the lab and the tests. Filtered runs:
  - the guards (LibraryBoundary, EnginePackages, RenderFingerprint, EmitterStreamReplay, SpokenLinesReplay,
    VoiceIdBand, VoiceRegistry, ModelKindTable, MapScoped, PhysicsBoundary, PhysicsReplay, PhysicsCrossMachine,
    RicochetTable, OneConstantPerLaw, MaterialName, Refraction, WeatherWind) with the new view tests: 221 passed,
    and 221 passed again with `DOTNET_PROCESSOR_COUNT=4`;
  - every class of the worker, the tracer, the routes, the cabins, the vehicle shadows, the reflections and echoes,
    the scene, the rain, the talkers, the room echoes, the beacons, the birds, the floors and walls, the zones and
    the sight: 790 passed, 4 skipped (the Steam Audio opt-ins), and the changed and failed ones again after the
    fixes, 311 passed, 1 skipped;
  - with `OPENFPS_STEAMAUDIO_TESTS`, TileSceneSet, DiffuseLate, LayersInContact, TracedPlacement, ThinPanel,
    LateLawPlace, SteamAudioScene, OpeningRoutesTerrain, SteamAudioMapping and StaleAcousticResult: 64 passed.
  None regenerated anything. The three surveys' `run.sh` agree with the lists in the tree.
- **Not run here:** nothing through FMOD or Steam Audio's mixer. The hand-rolled tracer and the worker are tested;
  a session on the city (traffic behind a bus, rain on a shelter's roof, a talker in a car) is where the same
  answers are heard.

### 19.6 Left for the second half

- Create `OpenFPS.Audio` and move `AudioEngine/Fmod`, `SteamAudio`, `Acoustics`, `Data`, the five Core files,
  `RainField`, `NearDrops` (8, stage 6), now that none of them names a host type; `AudioEmission.cs` to Sound with it.
- The host interface's options and paths: `AudioWorldOptions` (`CabinPaths.Enabled`, `LabOnePlace`, the wide
  sources' levers when that branch lands) and `AudioDataPaths` (the door render cache first).
- A client adapter for `IAcousticWorld` that is not the snapshot itself, when stage 7 gives the audio world its own
  source table.

The first two are done in the second half (19.7 to 19.12); the adapter is stage 7's.

### 19.7 The second half (2026-10-16): `OpenFPS.Audio`

The runtime is a project of its own, on Geometry, Materials, Acoustics, Physics, Sound, Models and Native, and its
host, Client.Core, references it. Nothing a player hears changes: the stored streams, the render fingerprints and
the spoken lines pass unregenerated, and the door fingerprint is the same (f401bda46391). Made on 13e0f460.

- **What moved**, by `git mv` with not a line changed, namespaces as they were (decision 6), 65 files:
  Client.Core's `AudioEngine/Fmod` (31), `AudioEngine/SteamAudio` (17), `AudioEngine/Acoustics` (8) and
  `AudioEngine/Data` (2) to the same folders of `OpenFPS.Audio`; the five runtime files of `AudioEngine/Core`
  (`AudioBank`, `AudioEngineFacade`, `DoorRenderCache`, `PlacementThread`, `VoiceManager`; `AmbisonicFormat`, the
  fifth when the plan was written, had gone) to `OpenFPS.Audio/Core`; `RainField.cs` (with `RainSurvey`) and
  `NearDrops.cs` to the project's root. Client.Core has no `AudioEngine` folder any more.
- **`AudioEmission`** went to Sound (`OpenFPS.Sound/AudioEmission.cs`). Its one catalogue read, the offset a
  vehicle's kind implies (`ModelKindTable.KnownVehiclePreset`, `MachineRegistry.VehicleFor`), is Models', which is
  above Sound, so it went to its only caller, the adapter: `EntityEmission.LocalOffset(authored, synth, soundId)`.
  What stays is the pose and the probe's size, from values.
- **References.** `OpenFPS.Audio` references no host project: not Common, not Words, not Client.Core
  (`LibraryBoundaryTests.LibraryReferencesOnlyLibrary` and `EnginePackagesTests.EachPackageReferencesItsLayer` hold
  its assembly to its layer). Serilog for its logs (decision 5); `AllowUnsafeBlocks`, as Client.Core had.
- **Internals.** Native's (`Phonon`) and Sound's (the rail voice's bogies, the blade rows) are given to
  `OpenFPS.Audio`, and no longer to Client.Core, which reads neither. Audio gives its own to the tests, the lab and,
  until stage 7 splits the audio system, Client.Core: the worker's manual mode and traced set, the rain's ear speed
  and survey, the voice manager's heard level and the voices' starve count.
- **Who names the paths.** `publish-windows.sh` and `run-gtk-client.sh` read the door cache's version from
  `OpenFPS.Audio/Core/DoorRenderCache.cs`; `FloorsBetweenFlatsTests` reads the mixer's source there.

### 19.8 The native libraries

Nothing moved loads a native library or declares a P/Invoke: FMOD's wrapper and `Phonon` are in Native (stage 1),
resolved by name from the program's folder, and the executables copy them from `lib/` as before (`OpenFPS.Client`
its `*.dll`, `OpenFPS.Client.Gtk` and `OpenFPS.AudioLab` its `*.so`). No project file's copy rule changed.

- The lab's `--clap-room`, headless, with `libfmod.so` and `libphonon.so` beside it: FMOD 2.03.14 at 48000 Hz,
  "Steam Audio HRTF binaural enabled", "0 direct voice(s) without HRTF", the traced flat's response rendered.
- `publish-windows.sh`, into a test folder (`OPENFPS_PUBLISH_DIR`): the zip holds `OpenFPS.Audio.dll` beside
  `OpenFPS.Native.dll`, `fmod.dll`, `fmodstudio.dll`, `phonon.dll` and the NVDA bridge, and the 220 door renders the
  lab made through the new cache (`ASSETS/rendercache/f401bda46391-v2`), build d81f09ee05a8.
- `publish-server.sh`, the same way: the server's folder has no `OpenFPS.Audio.dll`, no `OpenFPS.Native.dll` and no
  FMOD or Steam Audio library, as decision 1 has it.

### 19.9 The world's options and data paths

The statics 18.8 and 19.3 left for this half are one world's, as 7.4 and 7.5 proposed:

| Was | Now |
|---|---|
| `ExtendedSources.Enabled` (OPENFPS_WIDE_SOURCES), `Rule` (OPENFPS_EXTENT_RULE), `LayoutScale`, `ForceSpread`, and the layouts and line lengths cached under them | `WideSources` (`OpenFPS.Sound/Core/Nature/WideSources.cs`): `Enabled`, `Rule`, `LayoutScale`, `ForceSpread`, with `Layout`, `LineLength`, `FlowPlaces` and `SpreadFor` over its own caches. `AudioWorldOptions.WideSources`. |
| `CabinPaths.Enabled` (OPENFPS_CABIN_PATHS), `LabOnePlace` | `AudioWorldOptions.CabinPathsOn` and `CabinOnePlace` (`OpenFPS.Audio/Core/AudioWorldOptions.cs`), with `CabinLayout(v, presets)` and `CabinOffset(layout, path, ear)`. |
| `DoorRenderCache.Folder`, `ShippedFolder` (worked out by the cache from OPENFPS_RENDER_CACHE, the local application data and the program's folder) | `AudioDataPaths` (`OpenFPS.Audio/Core/AudioDataPaths.cs`: `Sounds`, `RenderCache`, `ShippedRenderCache`); a `DoorRenderCache` is an instance over them, `AudioEngineFacade.DoorRenders`. |

- **Who holds them.** The mixer (`FmodAudioProvider.Options`, from the environment as the statics were), and the host
  reaches the same one through `AudioEngineFacade.Options`; a facade on another mixer takes the one it is given, or the
  shipped world. The paths are the host's: `ClientAudioPaths.ForPlayer()` (Client.Core) works them out as the cache
  did, and both heads hand them to their facade (`new AudioEngineFacade(ClientAudioPaths.ForPlayer())`). A facade
  given none reads what ships beside the program and keeps no renders (`AudioDataPaths.Beside`); the bank is loaded
  from `Paths.Sounds`.
- **The laws stay in `ExtendedSources`.** A kind's places (`TreePlacesOf`, `FirePlacesOf` and the rest, which the
  catalogue's kind table hands out) are unscaled now, and running water's no longer asks the rule: a world's
  `WideSources.Layout` asks its `LineLength` first and scales what it caches. `SpreadFor` is the law; the world's
  adds the lab's forced spread. `LineLengthOf` is the line's length whatever the rule.
- **The readers.** The client's placing (`ClientAudioSystem`: the places, the pieces, the cabin's voices; `LineHeard`
  is an instance member, and `HeardTogether` takes the world's `WideSources`), the mixer (a tree's, a fire's and a
  fountain's places, a creek's streams: `PlacedNatureVoice` for running water takes the world's `WideSources`; the
  rain's parts, `RainFeeds.PartsFor(slot, wide)`), the rain round the listener (`RainField`), and an engine made off
  the placing thread (`VoiceBuilds` gives `EngineVoiceState` its world's `cabinPaths`). `WorldAudioPlayer.RenderDoorKey`
  takes the world's cache.
- **The A/B still works.** OPENFPS_EXTENT_RULE=middle reaches the game's mixer and so its client. `AudioLab
  --extent-walk walks=creek`: beside the creek the level swings 3.3 dB over 113 to 158°, and with
  OPENFPS_EXTENT_RULE=middle 10.4 dB over 77 to 167°, docs/RUNNING_WATER.md 15's figures.
- **What a world gets that it did not.** A lever changed is heard by the next layout asked for: the cache forgets
  what was made under the old one (`--extent-walk rule=` called `ForgetLayouts`; the fire lab's `set=scale` made its
  three scales from the first scale's cached layout). The tests and the replays' facades are the shipped world
  whatever the environment, so the replay no longer pins the two statics.
- **Not taken from 7.4.** `Machines` and `Models` are the catalogue's (package stage 2 reads them through its own
  roots), and nothing reads an HRTF file. `FmodAudioProvider.SoundFilePath` still confines a sound id to the
  program's own ASSETS: a fence for ids a map's owner sets, not a guess at where data is.

### 19.10 The statics

The survey's section 4: 355 library statics that can change at 13e0f460, 344 after; written from outside their type
24 to 16 (the eight in the table above), caches 40 to 38 (the extended sources' two), reassigned by their own type 43
to 42 (the door cache's pruned flag). The ones that came in are the host's (the lab's `LabOptions` and the tests'
`Wide`, each read by its own class) and are not counted.

### 19.11 The ratchets

- Library: crossings 0 before and after. `files.tsv` follows the 65 moved files and `AudioEmission.cs`, and gains
  `AudioWorldOptions.cs`, `AudioDataPaths.cs` (Audio), `WideSources.cs` (Sound) and `ClientAudioPaths.cs` (host).
  `PlacementThread.cs`, sorted to Sound by the old folder rule, is Audio's. The reader parses `OpenFPS.Audio` and
  every project above it references it; `classify.py` sorts it by its folder.
- Engine packages: crossings 767 to 761 (the worker's, the rain's and `BeaconAids`' references to `AudioEmission`,
  which was Common's). Audio is a project (`PackageAssemblies`, `SortedProjects`, `classify.py`'s rules; no longer
  planned). `files.tsv` follows the moves and gains the same four files.
- Physics: unchanged (its 15 crossings). Its classifier counts `OpenFPS.Audio` as sound.
- A new guard, `AudioWorldOptionsTests` (6): one world's wide sources and cabins are its own, a lever changed is
  heard by the next layout, the environment chooses as the statics did, the host reaches the mixer's options, and
  door renders are kept where the host says. Each was proved by breaking it: with the scale's setter not forgetting,
  the layout ignoring the cabin switch, the facade ignoring its mixer's options, the cache ignoring the shipped folder
  and the rule's variable misread, five failed; with the two caches static, the two wide-source tests failed.

### 19.12 The wire hash and the checks

- **The wire hash** changes (57189199a720 at 13e0f460, d81f09ee05a8 after): `AudioEmission.cs` is hashed in Sound
  and `EntityEmission.cs` changed. Nothing sent changed. A client and a server from either side of this refuse each
  other at login. The options' commit leaves it (the files it changes in Sound are in `Core/`, which is not hashed).
- **Checks** (on 13e0f460). Every project builds with no warnings: the server, the GTK client, the Windows client
  (`-p:EnableWindowsTargeting=true`), the lab and the tests. Filtered runs:
  - the guards (LibraryBoundary, EnginePackages, RenderFingerprint, EmitterStreamReplay, SpokenLinesReplay,
    VoiceIdBand, VoiceRegistry, ModelKindTable, MapScoped, PhysicsBoundary, PhysicsReplay, PhysicsCrossMachine,
    RicochetTable, OneConstantPerLaw, WorldWireBytes, AcousticWorldView, FlushToZero, ExtentWalk, MaterialName,
    TestConfigIsolation) with the new guard, the door cache's and the cabins': 199 passed, again after the last edit;
  - with `DOTNET_PROCESSOR_COUNT=4`, the boundaries, the stored streams, the spoken lines, the physics replays, the
    fingerprints and the extent walk: 95 passed;
  - every class of the moved areas and their readers (the mixer and its callbacks, the provider's rank, the voices
    and their budget, the engines and the render pool, the placing thread, the worker, the tracer, Steam Audio's
    scene, tiles and late field, the reflections and echoes, the rain and its probes, the doors and their cache,
    the cabins, the wide sources, running water, fire, waves, the woods, the talkers and own voice, the beacons and
    birds, the client's audio): 910 passed, 9 skipped (the Steam Audio opt-ins);
  - with `OPENFPS_STEAMAUDIO_TESTS`, TileSceneSet, DiffuseLate, LayersInContact, TracedPlacement, ThinPanel,
    LateLawPlace, SteamAudioScene, OpeningRoutesTerrain, SteamAudioMapping and StaleAcousticResult: 64 passed.
  None regenerated anything. The three surveys' `run.sh` agree with the lists in the tree.
- **Not run here:** a session. The game's own start (the heads hand their paths; the player's door renders read and
  written where they were) wants a login on this machine, and the Windows zip a start on Windows.

### 19.13 Left before stage 7

- A client adapter for `IAcousticWorld` that is not the snapshot itself (19.6), with stage 7's source table: the
  source table is built, and the world input stays the snapshot (20.1).
- Client.Core's reach into Audio's internals (19.7), which the split's `AudioWorld` makes its interface: done (20.6).
- The statics 18.8 left that are not the audio world's: the door models' levers (with the next door model change),
  the geometric acoustics' traces and A/Bs (`Constructions.PanelsOnlyForLab`, `OpeningRoutes.DebugOverTheTop` and
  `ReverseGridOrderForParity`, `EarlyReflections.FlutterTrace`), the geometry's switches, and
  `ExtendedSources.TreePlaces` (OPENFPS_WIDE_TREE_PLACES, read once, a table).

### 19.14 The last statics (2026-12-03)

The statics 19.13 left that are not the door models' are values now. Three commits: the acoustics searches'
levers (71e6e07d), the geometry's switches (c824cda3), and a tree's places (7a90db13). Nothing a player hears
changes: the stored streams, the spoken lines, the render fingerprints and the physics replays pass
unregenerated. The door models' levers are untouched; their files are the door fingerprint's.

- **The acoustics' traces and A/Bs.** `Constructions.PanelsOnlyForLab`, `OpeningRoutes.DebugOverTheTop` and
  `ReverseGridOrderForParity`, and `EarlyReflections.FlutterTrace` are gone. `AcousticsLevers`
  (`OpenFPS.Acoustics/AcousticsLevers.cs`) is the lab's set on one world: `PanelsOnly` is read where
  `Constructions.Of` is asked (a volatile field, as the static was, because the lab flips it while its worker
  searches), `ReverseGridOrder` is read when a graph's box grid is made, and `OverTheTopTrace` and `FlutterTrace`
  are the diagnostics. A ray query takes the levers as its last argument, `OpeningRoutes.Build` and
  `OpeningGraph.Build` take them for the graph, `EarlyReflections.Find` takes the flutter trace, and
  `SpatialAcoustics.Levers` and `AsyncAcousticWorker.Levers` forward a world's set. The lab spikes pass their own;
  the game passes none, so every search is what it was.
- **The geometry's switches.** `OpenFPS.Geometry/Triangles/TriangleGeometry.cs` is gone, and no library project
  reads `OPENFPS_TRIANGLES`, `OPENFPS_INCREMENTAL_REFRESH` or `OPENFPS_PROFILE`. The server's `MapManager` holds
  `Triangles` and `IncrementalRefresh` (read from its environment as the host) and hands the refresh mode to
  `ServerGeometry.Incremental`; the client's `ClientWorldState.Triangles` is read from its host's environment,
  and `ClientGameSession` sets the audio world's `AudioWorldOptions.TrianglesOn` from it, which the acoustic
  worker keeps as `TrianglesOn`. `PerfProbe.Enabled` defaults to off and each host (server, both client heads,
  AudioLab) sets it from `OPENFPS_PROFILE`. The library's checks are structural: a world or grid with no
  `TriangleWorld` is the box path, exactly as the switch left it. The switches are read when a world or graph is
  made, never where sounds are placed.
- **The tree's places.** `ExtendedSources.TreePlaces` is `WideSources.TreePlaces`: one world's count, made by
  `WideSources.From` from `OPENFPS_WIDE_TREE_PLACES`, clamped to the boughs, and forgotten with its layouts when
  changed. The foliage row leaves `ModelKindTable`'s static place table; `WideSources.Layout` asks the tree's own
  law with this world's count. The shipped count is still one place per bough.
- **What stayed.** The library's other mutable statics and environment reads are unchanged. They are the allowed
  kinds of 4.2: the tables filled once, the `[ThreadStatic]` search scratch, caches keyed by what they depend on,
  process-wide native handles, and the diagnostics (`PerfProbe`'s counters, `NonFinite`, `DspFault`, the starve
  counters). The lab's other levers in `OpenFPS.Acoustics` (`OnlyClearWaysRoundForLab`, `NoDoorGapsForLab`,
  `OldBurialForLab`, `GroundNoObstacleForLab`) are not the ones 19.13 named and stay for their next reader. The
  sound library's environment readers (`MixSettings`, `HearingSettings`, `WideSources`, the Fmod provider's
  diagnostics) are the host-called `FromEnvironment`/option readers stage 5 left.
- **The ratchets.** The sound survey's statics fall from 375 to 368: external 17 to 11 and never written 21 to 20,
  the other categories unchanged; the 44 environment reads in the library projects fall to 40. No crossing was in
  any of them, so `allowed.tsv` is unchanged; `files.tsv` gains `AcousticsLevers.cs` and loses
  `TriangleGeometry.cs`, and the engine packages' list does the same (crossings stay 10).
- **The wire hash** changes from d360396bba75 to 0bb06b792976 after the acoustics' commit (Acoustics is hashed) and
  to 5bfc08e3eed0 after the geometry's (Geometry is hashed); the tree places are under `Sound/Core/`, which the
  contract does not hash. The door fingerprint stays d163818bf3ff. Nothing sent changed; the server and the Windows
  client deploy together. On main, after the door run-on (0e298da5d0e0), it is 301607c2b810.
- **Checks.** Every project builds with no warnings: the server, the GTK client, the Windows client
  (`-p:EnableWindowsTargeting=true`), the lab and the tests. The guards: 194 passed before the acoustics' commit
  (the first run's two failures were the new file not yet in `files.tsv`; both surveys were rerun and the lists
  committed) and 194 passed again after the geometry's and the tree's. The classes that name the changed files:
  125 passed, 1 skipped (the acoustics' own); 159 passed (the geometry's and the wide sources'); 346 passed, 1
  skipped (the client world, the worker, the map and geometry readers, the audio world). With
  `DOTNET_PROCESSOR_COUNT=4`, the four replays: 36 passed, and 36 again plain. No stored stream, spoken line,
  render fingerprint row or replay moved.

## 20. Stage 7 as built (2026-10-17): the integration types split

The client's audio system is two classes: `AudioWorld` in `OpenFPS.Audio`, which is what the audio system did, and
`ClientAudioSystem` in Client.Core, which is open-fps's host of it. The one-off sounds and the birds are the world's
too (`OneOffSounds`, `BirdLife`), and `WorldAudioPlayer` is the wire's decoder. Nothing a player hears changes: the
stored streams and the spoken lines pass unregenerated after every commit, and were never regenerated. Made on
134bfa85 (begun on afe5e9fb and rebased four times as main moved), in ten commits: the source table and the reads
that became reads of it, method group by method group (20.1), the listener and the host's services as the library
has them (20.2), the host's parts of the frame apart and the budgets an option (20.3, 20.4), the move (20.5), the
internals (20.6), then the one-off sounds and the birds (20.9).

### 20.1 The source table

As 7.6 had it: first every snapshot read inside the class became a read of a table the adapter fills once a frame,
with the emitter stream unchanged, then the body moved. The table's shapes are the library's
(`OpenFPS.Audio/Data/AudioSources.cs`):

| Type | What it is |
|---|---|
| `SourceSpec` | what a source is: the emitter component field by field without its wire format (decision 10), its offset the one its kind implies when none is authored (the catalogue's, so the host's, as 19.7 left `EntityEmission.LocalOffset`), and its body's collider shape and size (a fire's bed, a shore's stretch, a grille from a nameless vehicle's length) |
| `SourceState` | where it is and what it sends: position, rotation, velocity, the tyres' demand, the wheels, a vehicle's horn and siren bits, a train's or an aeroplane's lever |
| `AudioSource` | one thing by its id: its spec and state, where its sound comes out and the probe's size there (`AudioEmission`), and whether the host has silenced it (open-fps: a placed beacon whose category is off) |
| `IAudioSources` | the frame's table: any thing by its id, what sounds by itself and what moves in the host's order (the order voices are given out in, which the streams hold), when the poses were sampled, the woods, what is falling, the rain's rate and the road water |

`SnapshotSources` (Client.Core) is open-fps's: it turns an entity into a source the first time the frame asks about
it and keeps it for the rest of the frame (anything may be asked about, not only what sounds: a talker, the door a
beacon sits on, the car you ride in). A frame is a snapshot, and a snapshot never changes once built, so a source
asked about twice is one answer. Each entity's `AudioSource` object is kept and refilled, so a frame allocates
nothing per source; the component used to be copied out of the definition at every read.

The reads went over in four commits, each with the streams unchanged: the emitter pass with horns, sirens and
trains; the rankings; the paths, the cabin, the talkers and the weather; then the listener. `CabinWalls` answers a
vehicle's windows and profile from its id and sound id, so a source needs no body for them.

**The world input stays the snapshot.** 19.13 asked for a client adapter for `IAcousticWorld` that is not the
snapshot itself. The snapshot is what the acoustic worker needs it to be, one view that never changes once handed
out (19.1); an adapter would have to be made once a frame to keep that, and would forward every member. What the
audio world reads of the entities is the source table, which is not the snapshot; the shapes are still the
snapshot's `IAcousticWorld`. Question 1 for Cody (below) is whether to make it anyway.

### 20.2 The listener and the host's services

- **The listener** is a `ListenerState` (feet, body, eye height, rotation, yaw, velocity, what it rides in, shelter,
  indoors), read from the host where the player's state was read, so a step taken between frames is placed from
  where the listener is then, as before. `Indoor` is the host's from the last frame's naming, as `IsIndoor` was.
- **The recordings** are an `IRecordings` (`OpenFPS.Audio/Core/AudioHost.cs`), which `SoundMappingService` implements:
  which take a sound id plays, and a footfall's and a landing's category, asked at the same points (the bank chooses
  takes at random, so where they are asked is heard in the stream).
- **A footfall's slope** reaches the world as the level and pitch it means; `StrideAccumulator` stays the host's.
- **A level crossing** is a `RailCrossing` (its middle, the way the rails run, how far they are crossed, a point on
  each rail), made once when the map's crossings are set; `CrossingRails` is World's.
- **The rays** for the ground under a voice and the six near-wall probes are `AcousticRays.FirstSurfaces` over the
  world input, which `SpatialService.RaycastAll` forwarded to; `LookForGround` and `BoundaryProber` take the world.
- A copy's band loss is `ImageSource.SpecularBandLossDb`, which `WorldAudioPlayer.SpecularLoss` forwarded to.

### 20.3 The host's parts of the frame

The frame placed the game's own sound features in the middle of the audio world's work, and each places voices
through the same registry, so the order is heard. They are `IAudioHost`'s, called where they ran:

| Hook | Where | open-fps's |
|---|---|---|
| `ListenerPlaced(ear, earSpeed)` | after the listener, the wind at the ears, the shelter and the one-off sounds told where the ears are | the beacons, the driving aids |
| `RoomsSet(ear, region, newRooms)` | after a new map of rooms goes to the mixer, before the one-off sounds are placed | the rooms that moved (unless the map is new), the place's name |

And the host's answers: `Listener`, and the floor under a point (`GroundUnder`, the host's physics, for an aeroplane
on its wheels). Until the one-off sounds and the birds moved (20.9) there were two more hooks (`SourcesPlaced` for
the birds, `WorldLeft` for the one-off sounds waiting) and the census asked the host how many one-off sounds waited.

### 20.4 The voice budgets are a world's

The engines', echoes', front outlets', places' and machines' budgets were statics read from the environment; they
are `AudioWorldOptions.Budgets` (`VoiceBudgets`), as 7.5 proposed, read from the same variables
(OPENFPS_ENGINE_VOICES, OPENFPS_ENGINE_ECHOES, OPENFPS_FRONT_VOICES, OPENFPS_PLACE_VOICES, OPENFPS_MACHINE_VOICES)
by the game's mixer, and `TraceFeet` is OPENFPS_AUDIO_DEBUG's feet lines. A test's or a lab's facade has the world it
is given: a spike on a recording mixer given no options plays the shipped budgets whatever the environment says
(one that wants the variables gives its facade `AudioWorldOptions.FromEnvironment()`). The census's names and a
train's empty plan are the world's own, not statics.

### 20.5 What moved, and what the host keeps

- **Moved** by `git mv`, namespace kept (decision 6): `ClientAudioSystem.cs`, `.Voices.cs`, `.Trains.cs` to
  `OpenFPS.Audio/Core/AudioWorld*.cs` (4,500 lines), with `VoiceRegistry` (and its lifecycle) and `LoudspeakerVoices`.
  The registry and its kinds are public: the host's features place their voices through it. Git sees
  `ClientAudioSystem.cs` as rewritten, since the adapter keeps the name; `git log --follow -C` and `git blame -C`
  follow the body into `AudioWorld.cs`.
- **`AudioWorld`** takes the facade, the recordings, its host and a clock (`manualAcoustics`, `seed` and `prewarm` as
  before), owns the acoustics, the worker (and starts it), the registry, the rain, the engines' walls, the cabins, the
  loudspeakers' renders, the one-off sounds and the birds, and is ticked once a frame: `Tick(IAcousticWorld, IAudioSources)`. Every method that took
  the snapshot takes the world input. Its events: `OwnFootstep`, `OtherFootstep`, `OnOwnLand`, `OnPlayerLand`,
  `StartHorn`, `StartTrainSignal`, `ApplyRecordedGround`, `SetCrossings`, `PlayReferenceVoice`, `NotifyMaterialChange`,
  `ForgetEntity`, `LeaveWorld`, `ModelsChanged`, `NoteSceneLoading`, `OwnEntityId`, `OwnVoiceLive`.
- **`ClientAudioSystem`** (370 lines, from 4,700) is the host: the 60 Hz throttle, the sources refilled from the
  snapshot and the world ticked; the game's features built on the world's acoustics, registry and worker (the
  beacons, the driving aids) and run at their hooks; the wire's one-off sounds decoded (`WorldAudio`); the rooms
  that moved; the place's name (`NameOfPlace`, `NameOfGap`, the doorway's); voice chat decoded with the game's codec;
  a footfall's slope turned into numbers and a crossing into a `RailCrossing`; the entities walked for a model
  edited. Its public API is what it was, and `World` is the audio world for the tests.

### 20.6 Client.Core and Audio's internals

19.7 let Client.Core into Audio's internals until this split (the worker's manual mode and traced set, the rain's
ear speed and survey, the voice manager's heard level, the voices' starve count). Their readers are `AudioWorld`'s
now, and the grant is gone: the host reaches the world through `AudioWorld`'s public members, `IAudioHost` and the
source table. The tests and the lab keep theirs.

### 20.7 The ratchets and the statics

- Library: crossings 0 before and after. `files.tsv` follows the moves and gains `AudioSources.cs`, `AudioHost.cs`,
  `AudioWorld*.cs`, `OneOffSounds.cs`, `BirdLife.cs` (Audio) and `SnapshotSources.cs` (host);
  `tools/sound_boundary/classify.py` says what the adapter and the decoder are, and drops the birds' old rule.
- Engine packages: crossings unchanged by this work (692 at 134bfa85). `files.tsv` follows the moves;
  `tools/engine_packages/classify.py` drops the registry's, the loudspeakers' and the birds' Client.Core rules and
  the "host until split" note, and says what the adapter and the decoder are.
- Statics (the survey's section 4): 343 to 345. Two came in with their files, both tables filled once (4.2's allowed
  kind): the registry's seed table (`KindSeeds`) and the door models' (`OneOffSounds.DoorModels`). The budgets, the
  trace switches (the feet's and the one-off sounds'), the census's names and the empty train plan were the host's
  statics and are not statics now.

### 20.8 The wire hash and the checks

- **The wire hash** does not change (edc1fd88b5f6 at 134bfa85): nothing in a hashed folder changed.
- **New guards.** `AudioSourcesTests` (4): every emitter field has a counterpart in the spec and the client copies
  each (proved by breaking: a field appended to the component, and `Quench` left out of the copy, each failed), an
  unauthored vehicle sounds from its exhaust as `EntityEmission` has it, and a frame reads its own snapshot.
  `AudioWorldOptionsTests` gains two: the budgets come from the environment as the statics did, and a world's engine
  budget is its own (proved by breaking: the world reading the shipped budgets, the machine variable misread).
- **Checks.** All five builds have no warnings (the server, the GTK client, the Windows client with
  `-p:EnableWindowsTargeting=true`, the lab and the tests). After every commit, the guards (LibraryBoundary,
  EnginePackages, RenderFingerprint, EmitterStreamReplay, SpokenLinesReplay, VoiceIdBand, VoiceRegistry,
  ModelKindTable, MapScoped, ExtentWalk, AcousticWorldView, AudioWorldOptions) with every class the client audio
  touches (ClientAudio*, the harness's and the replay's users, the selection, the one rank, the budgets, the beacons,
  the loudspeakers, the ground, the sirens, the trains, the hot path): 366 to 370 passed. After the move, 814 more of
  the classes it touches (the rain and its probes, the clock, the recorded ground, the seeds, the birds, the one-off
  sounds, the talkers and own voice, the footsteps, the cabins, horns, woods, fire, water and waves, the reflections,
  the driving sounds): 814 passed, 3 skipped (the Steam Audio opt-ins), and again on the last commit. After the
  one-off sounds moved, the guards with the client audio classes, the copies, the main's new reverb bus test and the
  session's map change (380), and 563 of the classes the one-off sounds touch (the copies, washes, room echoes, doors
  and their prewarm, thunder, lightning, glass, speech, gunshots, bullets, ricochets, crowds, knocks, windows, the
  recorded ground, the birds); after the birds, the 380 again and the birds' classes with the one-off sounds', the
  seeds' and the budgets' (102). With `DOTNET_PROCESSOR_COUNT=4` on the last commit, the boundaries, the stored
  streams, the spoken lines, the fingerprints, the extent walk, the voice ids and the new guards: 111 passed. The
  surveys' `run.sh` agree with the lists in the tree after every commit that moved a file.
- **Not run here:** a session. The split is checked by the streams, which cover the integration layer (10); a
  session is the second check, below.

### 20.9 The one-off sounds and the birds

- **`OneOffSounds`** (`OpenFPS.Audio/Core/OneOffSounds.cs`, `WorldAudioPlayer.cs` by `git mv`): the playing moved,
  the decoding stayed. It is handed an event's sounds, source, seed and label, and the air outdoors for the next
  strike's thunder (`IAudioSources.Outdoors`). A source's pose, velocity, vehicle and windows are its body
  (`IAcousticWorld.TryGetBody`), as the snapshot's entities gave them. A copy's last leg is tested by its own ray over
  the world input (the triangle world for the fixed solids it holds, then the boxes it does not, or every box round
  the ray), with what stops a copy said of a body (`StopsCopies`): it was `SpatialService.RaycastSingle`'s test of
  entities, the same one. The standing ear height it starts from is its own constant, the host's 1.7 m. AudioWorld
  owns it and runs it where the frame did: told where the ears are before the host's beacons, placed after the host
  names the place, cleared on leaving a world.
- **`WorldAudioPlayer`** (Client.Core, 40 lines) decodes a `WorldAudioEvent` for it (an event with no sounds is
  dropped there), with a hook for the host's own features to hear every event first.
- **`BirdLife`** (`OpenFPS.Audio/Core/BirdLife.cs`, by `git mv`): species, calling and the geese moved, and so did the
  habitat survey, which the plan kept with the host: it needs no more than the world input has of the entities. A
  perch is a body in the host's order (`IAcousticWorld.AllBodies`, as the entities were walked): a fixed box that
  does not move, its size, its material (foliage), solid, and open sky over it by the same rays. AudioWorld owns the
  birds and places them after the talkers, where the host's hook did; the one-off sounds tell them every event's
  sounds first (`OneOffSounds.Received`), on the audio clock as before.
- The trace switch is the world's (`AudioWorldOptions.Trace`, OPENFPS_AUDIO_DEBUG): the feet's lines and the one-off
  sounds'.

### 20.10 Left of stage 7

- Nothing of the three integration types is left to split. What the host still does of sound is open-fps's: the
  beacons and the driving aids (Accessibility's, at their hooks), the place's name, the rooms that moved (the host's
  regions), and the decoders (the wire's events, voice chat).
- `SpatialService`'s acoustic queries are the library's already (19.2); what it keeps is the game's.
- Namespaces: `AudioWorld`, `VoiceRegistry`, `OneOffSounds` and `BirdLife` kept Client.Core's (decision 6) until the
  rename (section 21); they are `OpenFPS.Audio.Core`'s now.
- Stage 8 (versions and how Resonance takes it) is next.

### 20.11 To hear (the second check)

On the city (`./run-server.sh city`, restart it first), each spot checked standable with `--walk-pair ears=`:

| Where | /tp | Listen for |
|---|---|---|
| Main Street before Marlow Tower | `/tp -6.4 -103.5 0.2` | Traffic as before: engines near, borrowed voices far, a car's front and back apart within 20 m, sirens and horns from the grille, no cars cutting in and out |
| Mill Road level crossing | `/tp -160.0 -175.0 0.1` | The bell between trains silent, ringing as a train comes; a train's horn and its wheels over the crossing |
| Elm Park, by the fountain | `/tp -325.0 219.0 0.2` | The fountain's taps and the trees round the park spread as before; sparrows in the hedges, quiet a while after you clap (Shift+E knocks) |
| Marlow Tower floor 1 stairwell | `/tp -10.8 -104.2 3.3` | Your own steps and the walls answering them; the place named as you walk through doorways; a door's sound and its copies off the walls, gone behind a shut door |
| Foundry Street spawn, in rain | `/tp 60.0 122.0 0.2` | The rain round you, the gutter and the drain |
| Parking garage, level 0 | `/tp -66.0 62.0 0.3` | Get into a parked car: the engine from inside through its body, the street through the glass, windows down louder |

Voice chat with a second player, and the listening-level calibration's voice, go through the same world.

---

## 21. The namespace rename as built (2026-10-17)

Decision 6 left the rename for one commit after the moves; it is five, one per project, each building with no
warnings and passing the guards. The library's namespaces follow their projects and folders:

| Project | Was | Is |
|---|---|---|
| `OpenFPS.Geometry` | `OpenFPS.Common`, `OpenFPS.Common.Geometry` (`Triangles/`), `.Components` (`ColliderShape`), `.Networking` (the JSON converters) | `OpenFPS.Geometry`, the triangle world included: it was the `Geometry` namespace already, and `Geometry.X` still names it |
| `OpenFPS.Acoustics` | `OpenFPS.Common`, `OpenFPS.Common.Systems` | `OpenFPS.Acoustics`, `OpenFPS.Acoustics.Systems` |
| `OpenFPS.Sound` | `OpenFPS.Common`, `.Components` (`PlaybackMode`), `.Hearing`; `OpenFPS.Client.AudioEngine.Core` and its folders | `OpenFPS.Sound`, `OpenFPS.Sound.Hearing`, `OpenFPS.Sound.Core` and `.Core.Engine`, `.Nature`, `.Signals`, `.Rail`, `.Aircraft`, `.Pneumatics`, `.Yard`, `.Stove` |
| `OpenFPS.Native` | `OpenFPS.Client.Core.Platform`, `OpenFPS.Client.Core.AudioEngine.SteamAudio`; FMOD's wrapper `FMOD`, `FMOD.Studio` | `OpenFPS.Native.Platform`, `OpenFPS.Native.SteamAudio`; FMOD's wrapper keeps FMOD's own (its code, its examples) |
| `OpenFPS.Audio` | `OpenFPS.Client.Core`, `OpenFPS.Client.AudioEngine.Core`, `.Fmod`, `.Acoustics`, `.Data`, `OpenFPS.Client.Core.AudioEngine.Fmod`, `.SteamAudio` | `OpenFPS.Audio`, `OpenFPS.Audio.Core`, `.Fmod`, `.SteamAudio`, `.Acoustics`, `.Data` |

556 types moved (70, 34, 288, 4, 160). The door models' fingerprint is generated into `OpenFPS.Sound`.

- **What did not move in these five.** The engine packages the library stands on (`OpenFPS.Materials`,
  `.Physics`, `.Environment`, `.Models`, `.Schema`) kept their namespaces (`OpenFPS.Common`,
  `OpenFPS.Common.Editing`), and the lab's spikes that borrowed the runtime's old namespaces kept them. Both
  followed the same day (21.1).
- **How.** By script: Roslyn bound every simple name, qualifier and extension call in every project before the
  rename; each library file's namespace was rewritten, each qualified name of a moved type with it (the shortest
  qualifier that still reaches it), and each file given the usings its references need and relieved of those
  nothing in it uses any more. Bound again after each step, every reference reaches the same type as before. One
  lab spike names FMOD's `Sound` as `FMOD.Sound`: inside `OpenFPS.*` the bare name is the namespace now, ahead of a
  file's `using FMOD;`. A consumer with `using FMOD;` inside its own `OpenFPS.*` namespace meets the same (and
  `FMOD.Geometry` the same way).
- **Names stored nowhere.** MemoryPack writes layouts and union tags, never type names (`WorldWireBytesTests`,
  `EnvironmentWireBytesTests` pass unchanged); the JSON files (maps, models, presets, the editor's store) carry no
  `$type` and no type name; the one lookup by name (`LoginHardeningTests`, the wire's messages) asks for
  `OpenFPS.Common.Networking`, which stays. So no binder or alias is needed: old files load as before.
- **The lists.** The surveys' classifiers name the moved types by their new names (`tools/sound_boundary`,
  `tools/physics_boundary`, its short names too), as does the physics ratchet's `types.tsv`; the survey reader's
  stand-in for the fingerprint is in `OpenFPS.Sound`. The three surveys' lists match the tree after every step:
  crossings 0, packages 692, physics 15, statics 346, unchanged.
- **The wire hash** changes (4f5934038d29 to f82572c7167e; every hashed project's sources changed): the server and
  the Windows client deploy together. **The door fingerprint** changes (f401bda46391 to ce77e122e30b): the door
  models' sources changed by their namespaces, and the kept door renders are made again once. Nothing a player
  hears changes: the stored streams and the spoken lines pass unregenerated.
- **Checks.** All five builds have no warnings after every step (the server, the GTK client, the Windows client with
  `-p:EnableWindowsTargeting=true`, the lab, the tests; the mesh importer too). On the last commit the guards
  (LibraryBoundary, EnginePackages, RenderFingerprint, EmitterStreamReplay, SpokenLinesReplay, VoiceIdBand,
  VoiceRegistry, ModelKindTable, MapScoped, PhysicsBoundary, PhysicsReplay, PhysicsCrossMachine, RicochetTable,
  the two wire-bytes tests, ModelLibrary, WorldEditor, PresetHalves, DrivingReplay, RailReplay, MovementReplay,
  ResonanceMaybes): 313 passed. The classes that read saved maps, models, prefabs, the editor's stores and the
  player store, with the hardening tests' lookups by name: 711 passed, 2 skipped, 1 failed, and it fails the same
  on main (`WorldStreamingTests`, Albany's entities in their tiles, 55,125 where 55,152 are expected). With
  `DOTNET_PROCESSOR_COUNT=4`, the boundaries, streams, spoken lines, fingerprints, physics replays and wire bytes:
  149 passed.

### 21.1 The engine packages and the lab's spikes (2026-10-17)

The packages under the library took the same rule, one commit each in the order they stand (Schema, Materials,
Physics, Environment, Models), and the lab's spikes one more:

| Project | Was | Is |
|---|---|---|
| `OpenFPS.Schema` | `OpenFPS.Common.Editing` | `OpenFPS.Schema` |
| `OpenFPS.Materials` | `OpenFPS.Common` | `OpenFPS.Materials` |
| `OpenFPS.Physics` | `OpenFPS.Common`, `OpenFPS.Common.Networking` (`WheelState`) | `OpenFPS.Physics` |
| `OpenFPS.Environment` | `OpenFPS.Common`, `.Components` (`WeatherType`); `Water/`: `OpenFPS.Server.Water`, `OpenFPS.Server.Systems` (`GroundWaterSystem`) | `OpenFPS.Environment`, `OpenFPS.Environment.Water` |
| `OpenFPS.Models` | `OpenFPS.Common`, `OpenFPS.Common.Editing` (`ModelKinds`) | `OpenFPS.Models` (`Speech/` included), `OpenFPS.Models.Editing` |
| `OpenFPS.AudioLab`, 66 spikes | `OpenFPS.Client.Core.AudioEngine.Fmod`, `.SteamAudio`, `OpenFPS.Client.AudioEngine.Fmod` | `OpenFPS.AudioLab.Spikes` |

126 types moved (3, 9, 41, 51, 22), and the 66 spikes. `OpenFPS.Common.Editing` no longer exists; the server's
water (`MapDrainage`, and World's `SurfaceRaster`) stays in `OpenFPS.Server.Water`. No file of the library or of the
packages declares or uses `OpenFPS.Common` now: a consumer writes `using OpenFPS.Materials;`, `.Physics`,
`.Environment`, `.Models` and `.Schema` for what it wrote `using OpenFPS.Common;` for.

- **Speech** stays in `OpenFPS.Models`, not `OpenFPS.Models.Speech` after its folder: its one type is `Speech`,
  and inside the catalogue a namespace of that name would hide the type.
- **`System.Environment`.** Inside every `OpenFPS.*` namespace of a project that references the environment,
  `Environment` is now the namespace `OpenFPS.Environment`: C# finds a namespace's members (and `OpenFPS.Environment`
  is one of `OpenFPS`'s) before the types a using brings in. 274 uses (`Environment.GetEnvironmentVariable`,
  `.ProcessorCount` and the rest) are written `System.Environment` now; the 171 left, in top-level programs and
  projects that do not see the environment, bind to it as before. The reader recorded every use of a type from
  outside the repository by a name the rename makes a namespace (`Environment`, `Physics`, `Materials`, `Models`,
  `Schema`, `Water`, `Editing`); `System.Environment` was the only one. `Models` and `Materials` are members in two
  classes (the server's `Program.Models`), and a simple name finds the member first. A consumer with code inside
  its own `OpenFPS.*` namespace meets the same as the lab did.
- **The voices' resources.** The qualified-name pass took the resource name `"OpenFPS.Common.Speech.voices.csv"`
  for `Speech`'s full name and rewrote the string in `Speech`; the project file's `LogicalName`s follow it
  (`OpenFPS.Models.Speech.voices.csv`, `.scripts.json`). A missing resource reads as no lines, without an error;
  `PedestrianSpeechTests` (31 voices, at least 30 calls) hold the names.
- **Names stored nowhere**, checked again for these packages: the wire's messages carry `WheelState`,
  `WeatherType`, `Precipitation` and the rest by MemoryPack's layout (`WorldWireBytesTests`,
  `EnvironmentWireBytesTests` pass unchanged); the model library's files, the presets, the maps and the editor's
  stores carry no `$type` and no type name; the resource names are the program's own. Old files load as before.
- **The lists.** The physics survey's rules name the moved types under new constants (`MA`, `PH`, `EV`;
  `WheelState`'s rule by hand), the sound survey's rules and short names follow, as does the physics ratchet's
  `types.tsv`; `physics_crossings.tsv` names `Gearbox` and the attribute by their new names. The three surveys'
  lists match the tree after every step: crossings 0, packages 692, physics 15, statics 346, unchanged.
- **The wire hash** changes (f82572c7167e to 635768b546d4): the server and the Windows client deploy together.
  **The door fingerprint** changes (ce77e122e30b to c8fa0894bef3): the door models' sources changed (the material
  table's namespace, the others' usings), and the kept door renders are made again once. Nothing a player hears changes: the stored streams and the spoken
  lines pass unregenerated.
- **Checks.** All five builds and the mesh importer have no warnings after every step. On the last commit the
  guards (those of 21, with SpokenLinesReplay, OneConstantPerLaw, MaterialName and WorldStreaming): 243 passed.
  The classes that read saved maps, models, prefabs, presets, the editor's stores and the player store, the
  machines, the voices, the water, fire and weather, with the hardening tests' lookups by name: 961 passed. With
  `DOTNET_PROCESSOR_COUNT=4`, the boundaries, streams, spoken lines, fingerprints, physics replays and wire bytes:
  128 passed.

## 22. Stage 8 as built: the first version (2026-10-17)

- One tag for the whole stack, `library/v0.1.0`, on the commit that adds docs/LIBRARY_CHANGES.md. The library lives
  inside this repository, so a submodule pins the repository at the tag and a host references the projects it
  needs; a tag per project would pin the same commit.
- docs/LIBRARY_CHANGES.md says, per version, what is in the stack, what a host gives it (`AudioEngineFacade` with
  `AudioDataPaths`, `AudioWorld` and its `Tick`, `IAcousticWorld`, `IAudioSources`, `IAudioHost`, `IRecordings`,
  `AudioWorldOptions`), the native libraries and FMOD's licence, the old to new namespaces for a host moving from a
  copy of the code, the traps, what changed in behaviour, and the known open items.
- Below 1.0 while the host interfaces may still change. A change a host must act on gets a line in
  LIBRARY_CHANGES.md and a new tag.
- Checked on the tagged tree: every test class changed since d0116bb5 (365 classes, 4,285 passed, 0 failed, 16
  skipped, the Steam Audio opt-ins) and the replays and stored data with `DOTNET_PROCESSOR_COUNT=4` (88 passed).
- Resonance's side, not done here: the submodule, crediting open-fps in its NOTICE.md, and swapping its copies one
  subsystem at a time.

## 23. The perception query, designed for v0.4.0 (2026-12-03)

A person in the world hears what reaches them by the paths the player's ears use (docs/LIVING_WORLD.md section 5,
Cody's decision 1 of 2026-12-03). This is the library's side of it, designed before the v0.4.0 tag so the tag's
interfaces do not have to change for it; it is built in the living world's stage 2, not in this version.

### 23.1 The question

"How loud, in dB per band at this point, is this source", asked on the server for a sudden sound (a shot, a
smashed window, a scream) and the few dozen people near it, or for a lasting one (an alarm, an engine) a few times a
second. The answer is a physical level, decibels of sound pressure at the ear, before anything the player's own
hearing does: the loudness law, its compression and working distances (`Loudness`, `HearingSettings`) are for the
player's ears and the mixer, and a person's threshold and attention are the host's, so neither is in it.

### 23.2 Where it lives and what it is made of

In `OpenFPS.Acoustics`, beside `OpeningRoutes` and `WallTransmission`, so a server can ask it with no FMOD, no Steam
Audio and no native library loaded. It is the client's own hand-rolled path, the one every voice falls back to and
every beacon blip is decided on until the worker answers (`SpatialAcoustics.CalculateMainPath` and
`BeaconAids.Answered`), written once and asked by both:
- the routes through openings (`OpeningGraph`, `OpeningRoutes.Better`), each paying its door gap or aperture;
- the panel transmission through walls, floors and glass (`Constructions`, `WallTransmission`), per band;
- the edge a blocked path bends over (`Diffraction`);
- spreading from the source's reference distance, and the air (`AudioPhysics.AirLossDb`, ISO 9613-1).

So stage 2 moves `CalculateMainPath`, `OpeningGraph` and `RouteAnswers` from `OpenFPS.Audio` into `OpenFPS.Acoustics`
(with `SteamAudioScene.BoxesFromWorld`, which is plain geometry, and `AirLossDb`, which is the air's law, not the
sound's), and `SpatialAcoustics` calls them where they land. Nothing a player hears changes by the move; the stored
streams show it. Steam Audio's simulated transmission is the client's alone and stays so: the server's answer is the
hand-rolled one, which can differ from what the player hears through a wall by a few dB. That is good enough to decide
whether a person notices, which is all the answer is for.

### 23.3 The shape

```csharp
// The source's level, dB SPL per band at ReferenceMetres from it (the host's: a shot's, a scream's,
// from its sound card or declared level).
public readonly record struct SourceLevel(float LowDb, float MidDb, float HighDb, float ReferenceMetres = 1f);

// What reaches one ear: dB SPL per band, how blocked the path was, and where it seemed to come from.
public readonly record struct Heard(float LowDb, float MidDb, float HighDb, float Occlusion, Vector3 From);

// One per world the host keeps; holds the opening graph for that world's geometry, rebuilt when it changes.
public sealed class Hearing
{
    public Hearing(IAcousticWorld world);
    public Heard At(int sourceId, Vector3 source, SourceLevel level, Vector3 ear);
    public void At(int sourceId, Vector3 source, SourceLevel level, ReadOnlySpan<Vector3> ears, Span<Heard> into);
}
```

- The world is an `IAcousticWorld`, so no new host interface. Today only the client builds one (`WorldSnapshot`, in
  OpenFPS.Common, filled by `SnapshotSources`); stage 2 has the server fill a `WorldSnapshot` from its own entities,
  which it can reach (the server references OpenFPS.Common).
- The many-ears call routes once from the source and reuses it for every ear, which is what makes a few dozen
  listeners cheap: the source's side of the opening graph is the same for all of them.
- The source id is left out of the rays as the beacon's is, so a shot is not blocked by the shooter.
- No statics, no environment reads, no clock: an instance per world, read-only over it, so the server may ask it from
  its own threads. It never runs where the client places sounds (CLAUDE.md, `PlacementThread`).

### 23.4 The cost to meet

Measured in stage 2 on the city, not promised here: a sudden sound and 30 ears under a millisecond on the server's
tick, the figure LIVING_WORLD section 5 asks for. If the routing does not meet it, the many-ears call spreads its ears
over the next ticks rather than cutting the path.

### 23.5 What v0.4.0 holds of it

Only this design. Nothing in the tag's interfaces stands in its way: the types it needs (`IAcousticWorld`,
`OpeningRoutes`, `WallTransmission`, `Diffraction`) are already public in `OpenFPS.Acoustics`, and the move in 23.2
takes code out of `OpenFPS.Audio` without changing what a host of `AudioWorld` calls. The tag after stage 2 adds
`Hearing`, `SourceLevel` and `Heard` to docs/LIBRARY_CHANGES.md.


## 24. A host's own sound at a place (asked 2026-10-24 and 2026-12-20; Cody: yes, 2026-12-21)

Sean's made birds, insects, frogs and farm animals are buffers his game makes, and they are heard only on his own
engine: Resonance's join throws for a buffer that is neither an outlet nor a game recording, and now passes it over,
silent (inbox/resonance-traffic-2026-12-20, `QUESTIONS-FOR-CODY.md`). Cody said to add a door for them to the plan.

### 24.1 What the library has today

- `AudioEngineFacade.AddSound(id, byte[])` and `AddSound(id, Stream)` take an encoded sound under an id, and
  `AudioWorld.Play(id, at, gainDb, loop, minDistance, range)` places any id with the path every recording takes and
  returns a `PlacedSound` (library/v0.2.0).
- The ear stage measures a sample voice by its id at its first play (`FmodAudioProvider.Ear.cs`, `RequestTimbre`), a
  sound handed in as bytes among them (read in the code: the loader it asks is built over the same `Sounds`; no test
  yet). So the gap Sean found on his engine, a buffer with no name taken for a speech
  line, does not open here.
- What is missing: a hosted play declares no level at a metre (`EarLevelDb` stays 0), so the ear stage has no real
  level to place it by, and the gain is decibels over the buffer as authored. A host also has to encode its buffer
  before handing it in.

### 24.2 What to build

1. `AddSound(id, ReadOnlySpan<float> samples, int rate, int channels)`: the samples copied at the call into a PCM
   float sound, the same as bytes in every other way (replaces the sound for later plays, freed at `Dispose`, not from
   the thread that places sounds).
2. A level for a hosted play: `Play(..., SourceLevel? level)` or a `PlayAt` beside it, the level at a metre as the
   library's own sources declare it, so the ear stage places it by its measured timbre as it does a bird of its own.
   Sean's rule for a made call goes with it: the level is the meter's fast reading at its peak, the RMS of the
   loudest 125 ms, not the buffer's full scale (his birds sat 9 to 20 dB under full scale there).
3. A test: a buffer handed in by samples or bytes and played at a place is measured under its name, and heard at its
   declared level within the ear stage's tolerance; one with no level plays as today.
4. A docs/LIBRARY_CHANGES.md entry, and a note to Sean so his join hands its buffers in by name.

The wire hash does not move (`OpenFPS.Audio` is not among its sources). It sits beside the three asks of 2026-10-24
(sounds with no occlusion, the listener's own sounds, a shop's speakers), checked against the library before building.
