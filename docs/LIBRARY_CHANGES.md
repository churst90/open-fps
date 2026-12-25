# The sound library's versions

What each tagged version of open-fps's sound library holds, and what a host using it must do. Newest first. The
library is a set of projects inside this repository; a host takes the repository as a git submodule pinned to a
tag (docs/SOUND_LIBRARY_BOUNDARY.md, stage 8 and decision 8) and references the projects it needs.

## Not yet tagged (since library/v0.11.2)

Nothing yet.

## library/v0.11.2 (2026-12-25)

Two additions for hosts, from Resonance's patches of 2026-12-25; nothing in the game uses them yet, so every render,
the wire hash and the fingerprints are unchanged.

- `PlacedSound.Unoccluded`: a played sound heard as if nothing stood between it and the ear. Walls, doors and bodies
  take nothing off it and do not move where it is heard from; its distance, air, room and echoes stay its own. For a
  tracker's beacon or an alert the host means heard wherever the listener is.
- `PlacedSound.Carried` and `AudioWorld.PlayOwn`: a played sound carried at an offset from the listener's feet, placed
  there each frame at their velocity, so it never lags them or shifts in pitch. `PlayOwn` plays one carried and
  unoccluded, for the listener's own phone or tool. An offset that is not finite is refused.

Fixes:

- Disposing the last initialised `FmodAudioProvider` stops and joins the reverb tail threads (`TailWorker0`, `TailWorker1`),
  which used to run until the process ended; a world made afterwards starts them again. No render changes.
- `FmodAudioProvider.IsPlaying` and `GetActiveSpatialSoundIds` no longer take the provider's big lock, so the placement
  pass does not wait behind the attribute pass.
- A horn on a source sounding as a slide (a `contact:` id) is placed at the slide's point instead of asking for a grille.
- Pictures: `WorldPicture` holds back a new body within 1 m of a world piece not built yet until that piece is drawn.

What a host must act on: nothing.

## library/v0.11.1 (2026-12-24)

Pictures only: light thrown up under a roof takes each covered cell's own colour, from a second sky-map texture,
instead of one colour for the whole map (`SkyMap`, `CoveredDaylight`, the `sky.fs` sampler and the four materials).
The `bounceColour` uniform is gone. The native library (`libopenfps_filament.so`, `openfps_filament.dll`) is
rebuilt. The wire hash (f386bca3fc14), the door, cart and engine table fingerprints and every sound render are
unchanged.

What a host must act on:

- A host drawing pictures rebuilds or takes the new native library with this tag; the old one does not have the
  second sky texture.

## library/v0.11.0 (2026-12-24)

Sound: snow lying on the ground and packed by wheels and feet (the ground's answer, footsteps and tyres read it), the
long-nosed tractor and its 48 ft trailer (the trailer's tyres, box, air and fifth-wheel clunk, and its shell as an
occluder), and the answers to Resonance's traffic notes of 2026-12-20 below. Pictures: the 1980s and 1990s fleet, its
makes and cabins, the tractor and trailer, round-ended snowflakes and the tunnel lamps. The wire hash is f386bca3fc14
(was 7a29cb65cacc); the door fingerprint afa3bf98cd2f (was 90de782fe5a3), cart d7fc5c73ae59 (was e4432880b7d3) and
engine table a27b6e3c73fc (was f0b25e2c973e) all move, so a host's render cache makes them again once.

The traffic notes' answers, which on their own moved no hash or render:

- **A vehicle's own sound is never heard through its own body.** `VehicleShells.Outside` carries a vehicle's own
  source from where the straight line to the ear last leaves its shell, grown by the source clearance, whether the
  point starts inside the shell or outside it. A lorry's stack above its roof, heard from behind, was held 0.91 to
  0.95 (report 1.12), and a pickup's tailpipe whose line grazed the back corner read 0.81 at one bearing and clear
  a degree either side, which was the 0.17, 0.89, 0.17 flip (report 1.3). Every vehicle's outlets, front tap and
  body sources are tested from 16 bearings, two distances and three heights. `LibraryVehicle.Within` can go once a
  host takes this.
- **An intake let go before its engine primed is done at once** (report 1.11, intake voices left standing in the
  road for 8.8 and 12.7 s). The engine's own voice had the same hole and is closed too.
- **A voice waiting on its model is built ahead of a load's queue.** An engine, horn or train a voice is waiting on
  is a Query job now, not a Build job behind the load (report 1.11, 7.9 to 8.7 s silent). A model made ahead of
  its signal (`VoiceBuilds.Prepare`) still waits its turn as a Build job.
- **Old builds' renders, takes and tables are cleared as the world starts,** not only at the first one stored. A
  build that reads every door render from the shipped folder, or records no new table, kept the last build's.

What a host must act on: `diesel_truck` now carries ten tyres and is heard with eighteen only with its trailer
(`TrailerProfile`, `trailer:dry_van_48`); a host placing its own lorry takes the trailer too or hears the bobtail. A host
that kept an older `engine-*`, `cart-*` or door folder in its render cache finds it gone at the next start; only
folders in a folder named `rendercache` are cleared.

## library/v0.10.1 (2026-12-19)

One fix: `lib/fmod.dll`, `fmodL.dll`, `fmodstudio.dll` and `fmodstudioL.dll` are FMOD 2.03.16 instead of 2.03.09.
On 2.03.09 a voice started paused with a setDelay start, as every voice here is, sometimes waited that start
counted from zero instead of starting at once, so the first nearby car after start-up stayed silent for as long as
the mixer had run. Linux's FMOD was 2.03.14 and already fixed. The wire hash (7a29cb65cacc), the door, cart and
engine table fingerprints and every render are unchanged.

What a host must act on:

- A host that ships its own Windows FMOD takes 2.03.11 or later. The wrapper (`OpenFPS.Native/FmodNative`) stays
  2.03.09 and works against any 2.03 core.

## library/v0.10.0 (2026-12-17)

Sound: one shared work pool for the library's threads, budgets that let the least heard sources give way first (on
in the game), each room's own reverb tail played to its end, a direct read of Steam Audio's tail on Linux, near engines
that hold their last cycle through a stall, and ids kept while a start waits for the audio thread. Pictures: night
colour, white balance and exposure corrected, building lamps lit only where they are seen, people with skin, cloth,
weave and fitted garments, and six more car bodies. 126 commits
touched the library's projects since v0.9.0 (102 files, 12,765 lines in, 1,200 out). The wire hash is 7a29cb65cacc,
the door fingerprint 90de782fe5a3, the cart fingerprint e4432880b7d3 and the engine table fingerprint f0b25e2c973e.

What a host must act on:

- The wire hash moves from 728751ba4533 to 7a29cb65cacc, so a server and its clients update together. Cotton, Denim
  and Wool are new material rows (aliases of Fabric for sound, with their own light cards); the login messages gain
  two appended fields for a one-time password, and `ChangePasswordRequest` (53) and `ChangePasswordResponse` (54) are
  new.
- The door fingerprint moves from 86b7d2f299bb to 90de782fe5a3 and the cart fingerprint from 65bbeb01e294 to
  e4432880b7d3, so a host keeping door or cart renders makes them again. The engine tables are recorded again under
  `engine-f0b25e2c973e-v1`; an older `engine-*` folder in the render cache can be deleted.
- `OpenFPS.Native/Platform` has a shared work pool. A host starts it with `WorkPool.Start(cores)` before the audio
  engine and stops it with `Stop(drain: false)` after the mixer stops; `WorkPool.DefaultCores` leaves a third of the
  CPUs out (at least 3, at most 7) and `OPENFPS_POOL_CORES` overrides it. With a pool started, builds and loads,
  engine tables, engine voices (Mix), traced echoes, the traced reverb and the late field (Trace) and the acoustic
  worker (Query) run as its jobs, and the reverb tail workers take `StartLanes`. With no pool started the old threads
  run and stored streams are unchanged.
- `AudioEngineFacade.SetStageBudgets(true)` gives each tracing system (paths, echoes, late field, reverb) a share of a
  placement pass and sheds the least significant sources first (`AudioSource.Significance`, the level at the ear).
  The game turns it on; a bare facade, the lab and the tests have it off, so no render or stored stream moves.
- `AudioEngineFacade.Holds` also answers for a start waiting in the queue for the audio thread (`Submit`, or
  `PlayPhysicalSoundDirect` off that thread), so an id is not freed and given again before its voice exists.
- The traced reverb reads Steam Audio's tail directly only on Linux with the exact `libphonon.so` it was tested on
  (checked by SHA-256); anything else convolves as before and says so once in the log.
- `ScoredCandidate` is a struct now, not a class. `EngineProfile.IdleRateDamping` is new (0 by default; stored
  profiles omit it at 0). `Thunder.Buffers` = 4 and `GlassFracture.Workers` = 6 are fixed, so thunder and glass do not
  depend on the machine's core count; `Thunder.Options.Threads` still overrides.
- The native graphics library changed (`openfps_filament.cpp` and new materials), so a host that draws builds it
  again (`tools/build-filament.sh`; the Windows DLL comes from GitHub Actions). New calls: `ofg_white_balance`,
  `ofg_local_adaptation`, `ofg_night_adaptation`, `ofg_skinned_mesh_add_uv`, `ofg_mesh_shadow_only`, `ofg_mesh_casts`,
  `ofg_mesh_person`, `ofg_mesh_weave`, `ofg_mesh_weave_uv` and `ofg_rain_lights`. `ofg_sky_cube` takes one more
  argument, the sun's aureole; a native library built before this does not match this managed code. `Scene` wraps
  the new calls and does nothing when the library is older than the call.

Also in this version, off by default:

- The listener's tail can be baked ahead with Steam Audio's own reflections: one file per 64 m cell (a header
  with the geometry key, then the serialized probe batch, Brotli), order 1, 2 m in rooms and at hard places, 8 m
  out of doors. `TailBakeReader` loads a cell and its neighbours as Build jobs, commits the probe batch, and the
  trace adds and removes its batches on the simulator; a missing or stale cell answers live.
  `AudioWorldOptions.TailBakeFolder` and `TailBakeOn` (environment `OPENFPS_TAIL_BAKE`) are off by default. No
  wire or door change.

## library/v0.9.0 (2026-12-12)

Sound: far engines played from recorded tables, the mixer and its tail workers kept on the fast cores, the echo rigs
and other rooms' reverb taken off the mixer, quieter idle threads and less garbage. Pictures: people that walk, five
imported car bodies, lamp fittings, lit garages and shade, glare, exposure and tone settings, and a frame-cost report.
52 commits touched the library's projects since v0.8.0 (71 files, 6,868 lines in, 400 out). The wire hash is
728751ba4533, the door fingerprint 86b7d2f299bb and the cart fingerprint 65bbeb01e294.

What a host must act on:

- The wire hash moves from c226079ee126 to 728751ba4533, so a server and its clients update together. Nothing on the
  wire changes form: the hash takes the library's sources, and the material lookup (Materials) and the two-edge
  diffraction route (Acoustics) changed inside. `EntityDefinition`'s constructor now starts `SoundEmitter` from the
  emitter's defaults instead of a zeroed struct; a host that filled a definition field by field had a zero cone,
  which lets no sound out.
- The door fingerprint moves from 2e3eb8421f15 to 86b7d2f299bb and the cart fingerprint from 99df133c59ef to
  65bbeb01e294 (`AcousticRegistry.cs` is among both models' sources), so a host keeping door or cart renders makes
  them again. Nothing they play changes.
- Far engines can play from a recorded table instead of running at half rate (below). `MixSettings.FarEngineTables`
  turns it on; the game's `MixSettings.FromEnvironment` has it on unless `OPENFPS_ENGINE_TABLES=0`, and a bare
  `MixSettings` has it off, so a render or a test never changes when a table finishes. Where it is on, far engines
  sound like their tables: 0.3 to 1.2 dB under the full engine on a town drive, approved by ear.
- With a render cache (`AudioDataPaths.RenderCache`), `AudioEngineFacade` keeps the tables in an
  `engine-<EngineModelFingerprint>-v1` folder beside the door renders (`EngineTables.Folder`, `EngineTables.Name`).
  A table is about 13 MB; the 23 models heard from the city's spawn take 301 MB, each recorded once in 5 to 58 s of
  one background core. `OPENFPS_RENDER_CACHE=off` keeps none, and the door renders' prune leaves these folders alone.
- On Linux, FMOD's mixer thread is claimed on its first block (`MixerThread.Claim`): kept to the cores with the
  highest top clock and given SCHED_FIFO 10 within `RLIMIT_RTPRIO`, else nice -10 within `RLIMIT_NICE`. The tail
  workers get SCHED_FIFO 9 (`MixerThread.ClaimWorker`). It logs what it was given; `OPENFPS_MIXER_THREAD=plain`
  leaves both alone. Headless providers, Windows and macOS are untouched.
- The traced echo rigs and other rooms' reverb stages are convolved on the tail workers and play one block (21.3 ms)
  later; an answer that comes late plays as silence and is counted. `OPENFPS_OFFMIX_REST=0` keeps them on the mixer.
- `IAudioProvider.Holds` says whether a voice plays or waits under an id (a start waiting on its recording's
  decode), and `AudioWorld` frees an id only once nothing holds it. It defaults to `IsPlaying`; a host's own provider
  that waits on decodes answers for those too. `FmodAudioProvider.StopSound` now also drops a waiting start.
- Jolt is asked for one worker thread a map (`BodyWorld`); `numThreads = 0` had meant cores minus one, 23 threads a
  map on a 24-core machine.
- The native graphics library changed, so a host that draws builds it again (`tools/build-filament.sh`; the Windows
  DLL comes from GitHub Actions). `tools/check-filament.sh` says whether a library is current. New calls:
  `ofg_prefer_fast_gpu`, `ofg_render_scale`, `ofg_glare`, `ofg_hidden_light`, `ofg_tone_mapper`, `ofg_tone_curve`,
  `ofg_frame_timing`, `ofg_occluders`, `ofg_sun_shadow_tuning`, `ofg_skinned_mesh_add` and `ofg_skinned_mesh_bones`.
  None is removed. `Scene` wraps each and returns false, or does nothing, when the library is older than the call.
- `ofg_sky_map` takes three more floats, the bounce colour, and the sky map is RGBA16F (open, covered, thrown up,
  sent back). A native library built before this does not match this managed code; callers through `Scene.SkyMap`
  are unchanged. `ofg_mesh_transform` takes the matrix as `in Matrix4x4` instead of a float array (the same sixteen
  floats; the native side is unchanged).
- The native command buffer is larger (`minCommandBufferSizeMB` 4 to 16, `commandBufferSizeMB` 12 to 48), so the
  light grid is no longer overwritten mid-frame. Pages not touched cost nothing.
- Daytime pictures change. The meter reads the ground's light and the view's, the sky's light on the ground is one
  figure (`ClearSkyDiffuse`), the sky cube's lower half is lit ground (`ClearSky.GroundReflectance` 0.15), and the
  darks are lifted before the tone curve (`Scene.ToeGamma` 0.75, `Scene.ToeMidPoint` 0.18). Picture tests that pin
  screen values move with it.
- The client's picture settings, new in `ClientSettings` with their defaults: `GraphicsBackend` "OpenGL"
  (`Renderer.Start` itself still defaults to Vulkan; `OPENFPS_GRAPHICS_BACKEND` chooses for one run),
  `GraphicsScale` 75 (25 to 100), `Exposure` "Gentle", `Glare` on, `GraphicsFastGpu` on, `GraphicsFps` 60 (30, 60,
  120, 144, 165 or 0 for no cap; `OPENFPS_GRAPHICS_FPS` chooses for one run) and `GraphicsQuality` "High" ("Low",
  "Medium" or "High"). Slash commands `/graphics opengl|vulkan`, `/graphics scale PERCENT`,
  `/graphics gpu fast|system`, `/graphics fps RATE|off`, `/graphics quality low|medium|high`, `/exposure` and
  `/glare on|off`, and a control for each in both Settings dialogs. `Renderer.FrameCap` is read at each frame and
  `Renderer.FrameCapOf` lets the client's live cap be read there too.
- `OpenFPS.Graphics` embeds `Vehicles.bin.br` (1.50 MB): five car bodies reduced from Sketchfab models under CC BY
  4.0. A host that ships it credits them; `THIRD_PARTY_NOTICES.md`, "Car models", has the list. `People.bin.br`
  (1.28 MB, MakeHuman, CC0) is embedded too. `MeasuredBodies.json` needs a `"liveries"` object, which now also holds
  rim lists.
- Additions with defaults, which change nothing for a caller that leaves them out: `ClearSky.Cube` gains
  `HiddenLight`, `ClearSky.Make` a `Glow`, `CoveredDaylight.Figures` a `Colour`, `Photometer.Sight` an `AheadGain`;
  `Photometer.Adapt` gains an overload taking an `ExposureMode`. `CarLights.BeamsDrawn` goes from 4 to 16, and
  `BeamRank` takes the eye's forward.

What is new, and changes nothing for a host that does not use it:

- Far engines from tables: `EngineTable` records a model's own synthesis on a dyno (rpm steps of 8 %, five loads,
  four cycles a point, 16 bits with a scale per tap), and `EngineSynth` plays a far engine (`EngineDetail.Reduced`)
  from it with a crank of its own driven by the recorded torque, so the driver and the gears still see an engine.
  About 3.5 % of a core a car against 10 to 13 at half rate. `EngineTables` builds one model at a time on a
  background thread within `OPENFPS_ENGINE_TABLES_MB` (256); equal models share one table, and `Status()` says which
  are ready. Until a table is ready the engine runs at half rate as before. The game's `/enginedetail on|half|off`.
- `EngineRenderPool` fills a new voice in slices (`SliceSeconds`, 50 ms past what the mixer has played), so voices
  already playing are not starved when dozens start at once; the parameterless `Produce()` is still a full fill.
- Quieter threads: render workers with no voice look every 20 ms instead of 2, the acoustic worker waits on a signal
  instead of sleeping 1 ms in a loop, the driving aids stop their voices once on leaving a car, and the beacons look
  round once a frame at the widest reach.
- Less garbage at a city login, 71 to 61 MB a second: a world snapshot holds only what changed, the room flood's maps
  are pooled, the material lookup keeps its last answer per thread, and the reverb buses, timbre lookups and tyre
  climbs stopped making strings and lists each frame.
- The engines' reflection search gathers nearby faces through a bitset instead of sorting them, and `Diffraction`'s
  two-edge route works out the far edge's part once per pair instead of 49 times, the same to the bit. A lab city
  login costs 9.8 cores with the tables against 12.3 at half rate (docs/EFFICIENCY.md, stage 6).
- `WallBrush` (OpenFPS.Accessibility): a sleeve heard brushing a wall as you slide along it, a loose contact solved
  in time with the arm as the thing and the wall's panel as the floor.
- `LabLevers.EchoOrder` sets the traced echoes' ambisonic order for the labs; the game keeps order 1.
- Pictures: `Scene.RenderScale` draws the world at a share of the window's pixels and scales it up (native
  `ofg_render_scale`).
- Pictures: `Glide` slides bodies, lights carried on them and the camera between a host's frames (`Arrive` once a
  frame, `Progress`, `Shown`, `Carried`, `Look`). `WorldPicture.Update` takes an optional `Glide` and its progress;
  `CarLights.BodyOf` gives the vehicle a light's key names.
- Pictures: people (`Human`, `Population`, `Crowd`, from `People.bin.br`). `WorldPicture.Body` gains `Ready`, meshes
  made ahead off the render thread (`WorldPicture.Ready.Of`); a host drawing people calls `Crowd.Round` once a frame
  and `Crowd.Of` per person. They walk: `HumanWalk` turns `BodyPose.Walking` into bone matrices, and
  `Human.DrawnSkinned` with `Scene.SkinnedMesh` and `Scene.Bones` draws a body skinned on its skeleton. The stride
  comes from `StrideAccumulator.StridePhase` through `OtherBodies.WalkOf`, so a heel lands on the update its step is
  heard. An older native library keeps them standing.
- Pictures: vehicle bodies. Nine stand-ins (`MeasuredBodies.json`, marked `fitHeight`) for vehicles without a
  measured body, shared liveries (`"livery"` on a vehicle), darker popular paints; `MeasuredBody.Built` gains
  `PopularSlots` and `Rim`, and `WorldPicture.Body` gains `Rim`. Five imported bodies (`ImportedBodies.Of`, `Fit`,
  `Warm`) have their hubs and axles warped onto the vehicle's own and wear the game's wheels, paint and lamps; built
  off the render thread, with the stand-in shown until one is ready. Twelve rim kinds (`RimKind.Alloy`, `Steel`,
  `Rally`, `Mag5`, `Slot5`, `DogDish`, `Cover`, `Mesh`, `Spoke10`, `Split5`, `Wire`, `Lug8`) and a trim surface
  (`Rim.Trim`), chosen per vehicle by era from rim lists; gunmetal and gold wheel paints.
- Pictures: light fittings (`LampFittings`, from `LampField.Fittings`): street-light arms and lanterns within 250 m and
  ceiling panels within 40 m, each lens lit by the lamps' own luminance law.
- Pictures: garages and covered rooms lit by day and night. `SkyMap` carries what a floor throws up and a ceiling
  sends back from the 16 brightest lamps in sight within 16 m, and `CoveredDaylight.Add` lets in the daylight the
  openings see.
- Pictures: outdoor shade. Below the horizon the sky cube is lit ground (`ClearSky.TownLight`), and an open face adds
  the light of the sky the buildings hide (`Scene.HiddenLight`, `ClientGraphicsSystem.HiddenLightOf`).
- Pictures: headlight beams for the 16 cars whose lit road is in view, the driver's own first (`BeamRank`);
  `BeamsShadowed` stays 2.
- Pictures: glare. A lit lamp wears the eye's halo, 3 % scattered light by van den Berg's law (`Scene.Glare`), and
  the town's lamps glow in its night sky (`ClearSky.GlowOf`, from Garstang's scattering).
- Pictures: exposure and tone. `Photometer` reads the ground's light and the view's log-average; `ExposureMode`
  (`Gentle`, `Steady`, `Eye`) sets how it adapts. `Scene.ToneMap(ToneMapper)` chooses Filament's curve (the default),
  PBR Neutral, AgX or AgX punchy (`OPENFPS_TONEMAP` for one run), and `OPENFPS_TOE=gamma,mid` sets the lift.
- Pictures: cars hide the sky from the road under them, so a parked car's shadow no longer floats (`Scene.Occluders`,
  `Scene.SunShadowTuning`).
- Pictures: frame cost. `Renderer.TakeStats()` returns `FrameStats` (frames, slow frames, milliseconds per stage,
  worst gaps, `Refused`, GPU time), and the client logs it every 10 s. A lamp too faint beside the daylight drops its
  shadow map (`LampField.ShadowDaylightShare`), which took a noon city frame from 24 to 44 fps to 60. `Renderer.Start`
  with window 0 draws off screen. The lab's `--picture` gains `time=`, `scale=`, `noglare`, `noao`, `cascades=`,
  `nolampshadow`, `fastgpu`, `window=` and `live=`.
- Pictures: on a laptop with two graphics cards, OpenGL draws on the fast one where NVIDIA's driver is installed
  (`Scene.FastGpu`); a 2560x1600 frame went from 27 ms to 14 to 18.
- Pictures: `Renderer.Start` falls back either way, OpenGL to Vulkan as well as Vulkan to OpenGL, and says so in
  `Renderer.FellBack` (a sentence to speak) and `Renderer.FellBackBecause` (the driver's reason).
- Pictures: less garbage, no array per mesh placed and no lists per frame for the crowd; fires come back after a
  graphics restart, and a person the eye is inside is not drawn.
- `ThreadCensus` (OpenFPS.Native.Platform): each group of a process's threads' time on a core and time waiting for
  one between two readings, from Linux's schedstat. The client logs the graphics threads every 10 s.

## library/v0.8.0 (2026-12-10)

Pictures of the street: textured surfaces, glass, water and paint, wet roads and falling rain, tyre marks, fire,
dirt, the sky reaching each surface, and cars with wheels, measured bodies, lamps, turn signals and doors. In
sound, dropped things strike the floor as built, glass breaks, things slide and roll, leaves move in the wind, a
room's openings are counted once, and a kerb screens like the low wall it is. 52 commits touched the library's
projects since v0.7.0 (107 files, 10,764 lines in, 521 out). The wire hash is c226079ee126, the door fingerprint
2e3eb8421f15 and the cart fingerprint 99df133c59ef.

What a host must act on:

- The wire hash moves from 93d52cd9d127 to c226079ee126, so a server and its clients update together. On the
  wire, `EntityState.Signals` is a `ushort` written as a varint (the turn signals are bits 256 and 512),
  `ClientInputUpdate.Indicator` and `RoadMapData.Walks` are appended, and `ContactSlides` is a new message.
  `VehicleSignalBits`' readers take a `ushort`; a `byte` still converts.
- The door fingerprint moves from f602fef7aaf8 to 2e3eb8421f15 (the cardboard material and glass's Weibull
  modulus are in the door model's source), and the cart fingerprint from 615dc05a020a to 99df133c59ef, so a host
  that keeps door or cart renders makes them again.
- Drops in time are on by default: a dropped thing strikes the floor as it is built, the contact solved in time,
  so every drop sounds different from v0.7.0's.
- Rooms sound livelier where they open to the outdoors: an opening is counted once, at its true area (below), so a
  room's decay grows (the city's garage from 2.17 s to 3.50 s). A body resting on another solid is no longer a post
  (below), so a kerb or a low strip screens what is behind it. Renders of rooms with openings, and of sounds behind
  kerbs, change.
- The native graphics library changed a great deal. A host that draws builds it again (`tools/build-filament.sh`,
  or the Windows DLL from GitHub Actions); `tools/check-filament.sh` says whether a library is current, and the
  client names an old one when it loads. `ofg_indirect_intensity` and `Scene.IndirectScale` are gone (the sky map
  replaces them); `ofg_spot` now turns a spot's shadows on or off in place. New calls: `ofg_texture_add`,
  `ofg_texture_state`, `ofg_textures_wait`, `ofg_mesh_pattern`, `ofg_mesh_clear`, `ofg_mesh_water`,
  `ofg_mesh_waves`, `ofg_mesh_paint`, `ofg_mesh_person`, `ofg_mesh_lamp`, `ofg_wet`, `ofg_wet_map`, `ofg_sky_map`, `ofg_rain`,
  `ofg_rain_clear`, `ofg_rain_motion`, `ofg_marks`, `ofg_marks_put`, `ofg_marks_wear`, `ofg_marks_clear`,
  `ofg_fire`, `ofg_fire_put`, `ofg_fire_look`, `ofg_fire_clear`, `ofg_point`, `ofg_render_capture`,
  `ofg_capture_ready` and `ofg_capture_take`. A host that does not draw never loads it.
- Pictures are drawn at most 60 times a second by default (`Renderer.FrameCap`, or `OPENFPS_GRAPHICS_FPS`).

What is new, and changes nothing for a host that does not use it:

- A material a host can name: `Cardboard` (resonance index 64), single-wall corrugated board 4 mm thick, 0.56 kg/m2.
  Its moduli along and across the flutes are measured (Fitas, Schaffrath and Schabel, arXiv:2507.02189, 2025) and its
  loss is from Goff's 1957 measurement on pressed board; the rest is marked estimate on its line in
  `AcousticRegistry.AddMatter`. Until now a box was played as Wood, which is five times as dense and six times as stiff.
- Surfaces drawn with texture sets (docs/GRAPHICS.md 7.2): `SurfaceSets` in `OpenFPS.Materials` names each
  material's CC0 set and its size in metres; `SurfaceTextures` in `OpenFPS.Graphics` fetches, checks and keeps the
  packed sets from a host (`OPENFPS_TEXTURES`); `WorldPicture.Textures` draws with them, and without it every
  surface keeps its flat colour as before. `Scene.Texture`, `Scene.Pattern` and `Scene.WaitForTextures` are new.
- Glass drawn clear: `WorldPicture` draws a material light passes through (glass, clear plastics) as a sheet with
  the new `Scene.ClearSheet`.
- Water drawn as bodies, rippled by the wind: `WindRipples` in `OpenFPS.Environment` (the trains a wind raises over
  a fetch and depth); `WorldPicture.Ripple` and `RaiseWaves`, `Scene.Water` and `Scene.Waves`.
- Car paint: `Paints` in `OpenFPS.Graphics` (twelve paints in Axalta's 2022 North America shares, picked by entity
  id); `WorldPicture.Body` takes an optional `Paint` and the faces it covers, and the new `Scene.Paint` draws them
  under a clear coat. The sky cube is also filtered for glossy reflections, so metals, paint and water reflect the
  sky.
- Wet streets (docs/GRAPHICS.md 7.3): `Wetness` and `WetMap` wet the surfaces open to the sky, leave them dry under
  a roof and lie puddles as mirrors; rain rings spread on standing water; rain, sleet, hail and snow fall as
  streaks, blurred near the eye, never under a roof.
- Tyre marks laid where tyres slip and worn away in time (`Scene.Marks`, `PutMarks`, `MarksWear`); fire and smoke
  drawn from the fire sounds' keys (`Scene.Fires`, `PutFires`, `FiresLook`, `FireLight`); dirt and worn paths
  (`Soiling`) where people walk.
- `SkyMap`: each surface takes the sky by its own view, so a street seen from a lobby is lit; the eye adapts where
  it stands. Lamps are drawn to where their cones land and ranked by the pool of light the eye sees.
- Vehicles: `Wheels` (on every vehicle, the front ones steering), `MeasuredBody` (a 1969 Charger-style coupe and a
  Crown Victoria-style police car from published measures), `CarFittings` and `CarLights`: head, tail, stop and
  reverse lamps, amber front indicators and tail lamps that flash for a turn, a patrol car's light bar, doors that
  swing open, and the nearest cars' head lamp beams casting shadows. `Scene.Lamp` draws a coloured lamp's face no
  brighter than it is felt, so a tail lamp stays red at night; a clear lens glares white.
- In sound: `Drops` (resting points, the floor's own ring, a hollow box, each layer its own hardness);
  `BrittleFracture` and `GlassFracture`'s vessels (glass that breaks when it lands, bottles that shatter);
  `LooseContacts` (scrapes, rolls and slides, rested by the drop's law); `LitterSynth` and `MovingLitter` (leaves
  falling and moving in a gust, lifted by a passing bus).
- A room's opening is counted once, at its true area: the routes already add each opening's S times tau to the
  room's absorption, and the room's lining now keeps its open area apart (`Room.FaceOpen`; `DecayMs` adds it,
  `AbsorptionArea` does not). A slanted opening's area takes the surfaces' normal correction, and two open sides
  meeting at a corner are not read as one slanted plane.
- A body resting on another solid is no post (`Resting`, found once per box when the scene is built): where a box's
  face meets another solid's within 2 cm, or is sunk into it, or stands on terrain, that side counts twice before
  `WallTransmission.IsPost`.
- A played or hosted sound can name the vehicle body it belongs to (`AudioSource.Body`, set through the optional
  `body:` argument of `AudioSource.Set`, or `PlacedSound.Body` for a sound from `AudioWorld.Play`). The body's
  shell then does not shadow it, its point is put outside the shell, and its copies are not answered by the body.
  Unset, the sound is its own body, which is how open-fps's vehicles are.
- Less load: the room you stand in plays its late field from a worker thread, off FMOD's mixer; the steady state
  allocates less (wall transmission, model-kind lookups, machine groups); engine reflections keep their search
  lists; the server's rooms allocate half as much and flood at their caller's priority, rooms near the player first;
  one lock over Steam Audio's tile scenes stops a crash where the bodies' commit raced a build.
- F9 in the client saves the next 30 frames drawn; `OPENFPS_GRAPHICS_BACKEND=opengl` draws with OpenGL on Linux.

## library/v0.7.0 (2026-12-08)

Light for the pictures (the sun, moon, sky, exposure, shadows and lamps), things that land in water, cooking on a
gas hob, and finds in nature as a beacon kind of their own. 11 commits touched the library's projects since v0.6.0
(24 files, 1,953 lines in, 22 out). The wire hash is 93d52cd9d127, the door fingerprint f602fef7aaf8 and the cart
fingerprint 615dc05a020a (both unchanged).

From this version the library, the server and the clients share one version number and are released together:
the same commit carries `library/v0.7.0` and `v0.7.0`, and `Directory.Build.props` stamps 0.7.0 on every
assembly. The repository is MIT licensed (`LICENSE`); FMOD is not, and a host shipping it needs its own FMOD
licence (`THIRD_PARTY_NOTICES.md`).

What a host must act on:

- A prefab with `FoodNeedsCooking` and no `Cooking` block is now rejected at load (`PrefabValidator`), as are
  out-of-range `Cooking` and `Cookware` figures. A rejected prefab spawns nothing, so a host's own food prefabs
  need a `Cooking` block (docs/COOKING.md has the table).
- Posts no longer block sound (`WallTransmission.IsPost`, below): a host's columns, bollards and poles stop
  muffling what is behind them. It is in `OpenFPS.Acoustics`, so the wire hash moves from c4d7da68f7c2.
- The native graphics library changed (sky cube, sun shadows, ambient occlusion, indirect light, spot lights). A
  host that draws builds it again (`tools/build-filament.sh`, or the Windows DLL from GitHub Actions); a host that
  does not draw never loads it.

What is new, and changes nothing for a host that does not use it:

- Light (docs/GRAPHICS.md, stage 3 steps 1 to 5), in `OpenFPS.Graphics`. `SunMoon` (`Sunlight`, `Moonlight`,
  `SkyLight`) gives the sun's and moon's direction, colour and lux from the Naval Observatory's law and the air
  mass; `ClearSky` makes the clear sky of Preetham, Shirley and Smits as a cube with twilight bands
  (`Twilight.Usno`); `Exposure` (`Photometer`) exposes the camera like an eye adapting; `SkyView.Factor` is how
  much sky a point sees. `Scene` gains `SunShadows`, `AmbientOcclusion`, `SkyCube` and `IndirectScale`.
- Lamps (docs/GRAPHICS.md, stage 3 step 6): `OpenFPS.Graphics` gains `Luminaire` (lumens, colour temperature and
  a spot cone, with its candela), `Lamp`, `Lamps` (the city's street lights by IS 1944 and room installations by
  EN 12464-1, found from a prefab id by `Lamps.Of`, with `Layout` and `Measure`), `Photocell` (ANSI C136.10
  switching), `ColourTemperature` and `LampField` (which lamps to draw from an eye). `Scene` gains `Spot` and
  `RemoveSpot`, through the C face's new `ofg_spot` and `ofg_spot_remove`, so `libopenfps_filament.so` must be
  built again. `Exposure.Lux` and `AppliedEv100` take the lamps' light on the eye as an optional argument.
  `OpenFPS.Client.Core`'s `ClientGraphicsSystem.LampsOf` makes a `LampField` from a snapshot.
  `OpenFPS.Acoustics`' `WallTransmission` gains `IsPost` and `PostShadowMetres`: a box whose two narrower sides
  cast a top-band shadow no longer than a metre passes sound whole, unless its stuff has its own transmission
  figures. The wire hash moves to 93d52cd9d127; the door fingerprint does not move.
- Things in water, in `OpenFPS.Physics`: `Immersion` enters a body into water, says whether it sinks or floats,
  steps it down to the bottom or up to its floating height, and gives the fall time. `BulletImpact.Entering`
  (`OpenFPS.Sound`) gives a thrown or dropped body's splash by the round's law, its cavity sized for a slow body
  (`CavityBodyMetresPerSecond`, `CavityRoundMetresPerSecond`, `CavityEnergyShare`).
- Cooking (docs/COOKING.md), in `OpenFPS.Environment`: `Cooking.Step` heats a `PanBody` on a burner, boils and
  evaporates its water, and cooks each `FoodCooking` through by conduction to a `Doneness`, or burns it.
  `GasHob.HeatWatts` and `SettingName` (`OpenFPS.Sound`) give a burner's heat at each setting; `UnitWords.Volume`
  and `VolumeToLitres` speak and read volumes in the player's units. `PrefabTemplate` gains `Cookware` and
  `Cooking`.
- Found in nature (docs/OPEN_WORLD.md 4.1), in `OpenFPS.Accessibility`: `TrackCategory.Nature` is appended, so
  stored settings keep their meaning, and `Beacons.Nature` is a beacon category of its own, stepped through and
  blipped like items.

## library/v0.6.0 (2026-12-07)

People as jointed bodies, door leaves on hinges and vehicle shells in the acoustic scene (physics steps 9 to 11);
air moved by things, heard by ears, trees and flames, and leaf litter on the ground; a listening point apart from
the body; the world drawn in flat colours by a new graphics project. 24 commits touched the library's projects
since v0.5.0 (52 files, 3,832 lines in, 89 out). The wire hash is 5cb8877d5c9d, the door fingerprint
f602fef7aaf8 and the cart fingerprint 615dc05a020a.

- Pictures (docs/GRAPHICS.md, stages 0 and 1): a new project, `OpenFPS.Graphics`, draws scenes with Filament
  through `OpenFPS.Native/Filament` (a C face, `libopenfps_filament.so`, built by `tools/build-filament.sh`; not in
  git). `Renderer` runs a render thread into a native window (`Start`, `Post`, `Resize`, `Paused`, `EveryFrame`,
  `Failed`) or draws one picture off screen (`Renderer.Picture`); `Scene` holds the camera, sun, sky and meshes in
  the engine's frame (x east, y up, z north, `Axes`). `OpenFPS.Client.Core` references it for
  `ClientGraphicsSystem`. A host that does not draw never loads the native library and is unaffected.
- The world in flat colours (docs/GRAPHICS.md, stage 2): `OpenFPS.Materials` gains `LightCards` (`Of`, `Has`,
  `Names`), a `LightCard` for every acoustic material: colour, roughness, metalness, transmission and index, each
  with its source. `OpenFPS.Graphics` now references `OpenFPS.Geometry` and `OpenFPS.Materials`: `WorldPicture`
  keeps a scene up to a `TriangleWorld` and a list of moving `Body`s, and `Figures` makes stand-in people and
  boxes. Nothing else in the library changes.

- People as parts (physics step 9, docs/PHYSICS_BOUNDARY.md 18.16), in `OpenFPS.Physics`: `BodyPlan.For(height,
  mass)` gives a person's eleven `PartPlan`s from de Leva, Dempster and Winter; `BodyPose` and `Gait` pose them for
  a walk; `RagdollKit` and `Ragdoll` make the jointed body in a `BodyWorld` (`BodyWorld.Joints.cs`), and
  `Ragdoll.Falls` says whether a push is past a recovering step. A host that does not make ragdolls is unaffected.
- Vehicle bodies in the acoustic scene (physics step 10, 18.15), in `OpenFPS.Audio`: `VehicleShells` puts each
  near vehicle's shell into the scene as an instanced mesh (`TileSceneSet` and `SteamAudioScene` carry the moving
  instances), committed once a step by `AsyncAcousticWorker`. `LabLevers.VehicleShells` is new and on by default
  since Cody approved it (2026-12-05): a host's scene now has vehicles in it. Set it false for the old behaviour,
  the Maekawa barrier (`VehicleShadow`) and the cabin walls.
- Door leaves as hinged bodies (physics step 11, 18.18 and 18.19), in `OpenFPS.Physics`: `HingedLeafKit` and
  `HingedLeaf` make a leaf a body on a hinge, and `DoorCloser` holds a closer's law (spring, sweep and latch valves)
  in one place, which `PushBarDoor` and `GlassDoor` now read. Because `DoorCloser.cs` is a door model source, the
  door fingerprint moves from 2d28dcef761d to 78280b9a66fa with no sample changing; a host's stored door renders
  are made again once. The wire hash moves from d848bb06f9e3 to baa199a66463 in the same merge.

- The six other pushed things are approved by ear (2026-12-05): hand truck, wheelie bin, flat-bed trolley, pram,
  luggage trolley and hospital bed (docs/CONTACT_IN_TIME.md section 21). `CartTakes.GameBuilds` is now every
  `PushedBuild`, and `CartTakes.SeedOf` takes the build, so a host that renders takes gets 126 keys, not 18; the
  cart's own seeds and takes are unchanged. The cart fingerprint changes (`CartModelFingerprint.Hash`) because
  `CartTakes.cs` is one of its sources. Everything a host needs (`PushedBuild.All` and `Named`, `CartTakes`,
  `CartRenderCache`) was already public. The wire hash and door fingerprint are unchanged.

- Moving air (docs/PHYSICS_BOUNDARY.md 18.20). `OpenFPS.Physics` gains `AirMover` and `AirField`, the weather's
  wind plus the pressure pulse, side gust and wake of moving bodies (side gust fitted to Lubitz and Rubie's pickup,
  wake tested against the EPA's (x/h)^-3/4), and `AirShelter` with `AirShelterCache`, how far upwind a wall shelters
  a point. `OpenFPS.Environment` gains `LitterField`, the ground's loose layer (leaves, grit, snow, sand) seeded
  from land cover and stepped once a second: wetting, drying, lift at a threshold, carry and set down. `EarWind`,
  `FoliageSynth` and `FireSynth` (`OpenFPS.Sound`) take an optional `AirWorld` (`WorldWeather.Air`), so a passing
  bus's gust reaches the ears, a crown and a flame. All of it is behind `LabLevers.MovingAir`, off by default: a
  host that leaves it off hears what it did. Litter has no voice of its own yet.
- The gentle knob shut holds the knob, so the bolt goes into the keeper rather than over the lip
  (`KnobDoor`). The door fingerprint moves from 78280b9a66fa to f602fef7aaf8; a host's stored gentle shuts are
  rendered again once.
- A cart with something in it is heard loaded. `CartTakes.GameLoads` is "empty" and "loaded", and
  `CartTakes.LoadsOf` gives "loaded" only to a build with a wire basket (the shopping cart); `CartLoad` in
  `OpenFPS.Audio` names the take from the load's mass. The cart fingerprint moves from 44aa37215864 to
  615dc05a020a; the cart cache is made again once, and the empty takes render as before.
- A listening point apart from the body (docs/OPEN_WORLD.md 7.7). `CameraRules` (`OpenFPS.Common`) says where the
  camera may go: within 30 m of the eye, along a clear sightline that glass stops. `AudioWorld` hears from the
  camera when it is away, with the body's own steps and landings placed where the body is. The `CameraPlace`
  message is new (union tag 51).
- Things in hand (docs/OPEN_WORLD.md 4.4 and 7). `PrefabTemplate` gains `ItemWorth`, `FoodKcal`, `FoodNeedsCooking`, `HealPoints`, a
  shelf's `Stock` and a `Container`, and
  the messages `ReachRequest`, `TakeOption`, `ReachList` and `ReachTake` let G list several things in reach
  (the ground, a shelf's stock, a cart's contents). `StatsUpdate` gains `Energy`.

## library/v0.5.0 (2026-12-04)

Things a person pushes, solved in time and heard from stored takes; the perception query built; minds for people;
the acoustic searches that a server can ask without native libraries; and the last process-wide statics passed in
by the host. 21 commits touched the library's projects since v0.4.0 (72 files, 4,813 lines in, 577 out). The
wire hash is d848bb06f9e3, the door fingerprint 2d28dcef761d and the cart fingerprint b7e456acabc5.

- A pushed cart is heard from stored takes (docs/CONTACT_IN_TIME.md section 20). `CartTakes` (`OpenFPS.Sound`) names
  and renders a family's three ten-second takes from `CarrierSolver`, by build, floor, load and pace;
  `CartModelFingerprint.Hash` is made at build from every source the solver reads, as the door fingerprint is.
  `CartRenderCache` and `CartVoices` (`OpenFPS.Audio`) keep the takes on disk, load them off the frame and hand the
  game a loop; `VoiceKind.Cart` is new and heard from the edge, as a recording is. `ModalBody` packs its modes for
  the processor and renders the same file 2.4 times faster. Door and cart renders share one file format
  (`RenderFiles`); the door cache's files are unchanged.

- The people's minds are in `OpenFPS.Agents`, server-only and not on the wire: `Mind`, `MindTraits`, `Witnessed`,
  `MindMemory`, `MindSituation`, `Drive`, `WitnessKind` and `Certainty`. A host makes one `Mind` per person from
  the person's own seed or its fixed traits, gives it the tick's time and what the person can reach, and reads
  the drive it chose; the mind itself reads no clock, environment, static or world. `PeopleMinds` (the server)
  keeps them by map and body id.
- Two damping laws for every pushed thing (docs/CONTACT_IN_TIME.md section 19). `CarrierSolver` gives every plate
  fixed to a frame the line-junction edge loss (`EdgeLoss`) and every tyre its tread material's hysteresis on the
  slow bounce. No API changes; every pushed thing renders differently.

- A pushed thing's wheel meets a step at its edge (docs/CONTACT_IN_TIME.md section 18), in `OpenFPS.Physics`
  `PushedThing`: a wheel no longer steps up any height. No library API changes.
- Things a person pushes (docs/CONTACT_IN_TIME.md sections 11 to 16). In `OpenFPS.Sound/Core`, `PushedBuild` reads a
  pushed thing's parts list (a shopping cart, a pram, a hand truck, a wheelie bin and the rest) and `CarrierSolver`
  sounds one body on several wheels: castors that roll, swivel and flutter, a wire frame that twists and rattles,
  and what rides in it. In `OpenFPS.Physics`, `PushedThing` is the same thing as a body in a `BodyWorld`, its wheels
  pushing up from the floor and resisting by their tread, and `Pusher` is a person walking behind it with both hands
  on the handle (on or back, steering, walking or running), making the `Hold` it is pushed by each step. A host steps
  the pair before each world step (`BodyWorld.Tick`'s new `beforeStep`) and walks its person to `Pusher.Stand`.
  `BodyWorld` gained `AddForce` at a point, `PointVelocity`, the centre of mass, inverse inertia, and a `CastRay`
  that skips one body. `WheelState` gained `Swivel` in its spare byte (still twelve bytes), so a castor goes on a
  host's wire as a car's wheel does. Nothing a player heard before changes.
- `OnFoot.Gather` and `OnFoot.Step` take an optional list of bodies the person walks through: what is in their own
  hands. A host that passes nothing walks as before.

- The perception query is built (`OpenFPS.Acoustics`): `Hearing`, `SourceLevel`, `Heard` and `Sight`, as designed in
  docs/SOUND_LIBRARY_BOUNDARY.md section 23. A host makes one `Hearing(IAcousticWorld)` per world and asks
  `At(sourceId, source, SourceLevel, ear)` for one ear, or the many-ears overload for a few dozen. The answer is dB
  SPL per band at the ear, the broadband occlusion and where it seemed to come from, before the player's own
  hearing: no loudness compression, no threshold, no clock, no statics and no environment reads. The source's own
  id is left out of its rays. `Sight(IAcousticWorld).CanSee(eye, facing, point)` is the line of sight beside it:
  200 degrees across, 1 km, glass and open doorways let it through, walls, closed doors and vehicles' bodies do not,
  and `Sight.Light` is where light and fog will gate it. Neither type runs where a host places sounds.

- The move docs/SOUND_LIBRARY_BOUNDARY.md 23.2 asked for: `OpeningGraph`, `RouteAnswers`, the hand-rolled main path
  (`OpenFPS.Acoustics.MainPath`, the body of `SpatialAcoustics.CalculateMainPath`), the solid boxes
  (`AcousticBoxes.FromWorld`, `AcousticBox`) and the air's ISO 9613-1 loss (`AirAbsorption`) are in
  `OpenFPS.Acoustics`, so a server can ask them with no FMOD, Steam Audio or native library. `SpatialAcoustics` and
  the worker call them where they landed. Nothing a player hears changes. A host that named `SteamAudioScene.Box`
  now names `OpenFPS.Acoustics.AcousticBox`; a lab that set `RouteAnswers.Lab` sets `RouteAnswers.Retain` (a
  function); `AudioPhysics.AirLossDb` and `AudioPhysics.AirAttenuationDbPerMetre` are
  `AirAbsorption.LossDb` and `AirAbsorption.AttenuationDbPerMetre`.

- Door renders run on until 60 dB under their peak (`DoorPhysics.RingOut`, every door model's `Output`), keeping
  every sample they made. Nothing for a host to change; the door fingerprint becomes 2d28dcef761d, so a host's cache
  of door renders is made again once. This closes v0.4.0's first open item.

The sound library's last process-wide statics are values a host passes in. Nothing a player hears changes.

What a host must change, if it used any of these:
- The acoustic searches take an `AcousticsLevers` (`OpenFPS.Acoustics`), one per world: `PanelsOnly` (the
  before-2026-10-11 one-panel rule), `ReverseGridOrder` (the parity harness's order A/B, read at build),
  `OverTheTopTrace` (the over-the-top search's boxes) and `FlutterTrace` (the flutter search's reasons). A host
  that set `Constructions.PanelsOnlyForLab` passes it to `AcousticRays.Occlusion`, `MultiPointOcclusion`,
  `OcclusionFactor` or the `OpeningRoutes.Build` that makes its graph; `OpeningRoutes.ReverseGridOrderForParity`
  is the same at `Build`; `OpeningRoutes.DebugOverTheTop` is the graph's `Levers.OverTheTopTrace`;
  `EarlyReflections.FlutterTrace` is `EarlyReflections.Find`'s `trace:` argument. Nothing in the game sets one.
- `TriangleGeometry` and its `Enabled` and `Incremental` switches are gone, and no library project reads
  `OPENFPS_TRIANGLES`, `OPENFPS_INCREMENTAL_REFRESH` or `OPENFPS_PROFILE`. A host reads them: open-fps's server
  sets `MapManager.Triangles` and `IncrementalRefresh` (and `ServerGeometry.Incremental`); its client sets
  `ClientWorldState.Triangles`, and the audio world's `AudioWorldOptions.TrianglesOn` follows it; the acoustic
  worker has `TrianglesOn` for the same. With no triangle world a query is the box path, as before; the shipped
  values are on.
- `PerfProbe.Enabled` no longer reads `OPENFPS_PROFILE`; each host sets it from that variable when it starts.
- `ExtendedSources.TreePlaces` is `WideSources.TreePlaces`, this world's number of places a tree's crown is heard
  from. `WideSources.From` reads `OPENFPS_WIDE_TREE_PLACES`; the shipped value is one place per bough.

## library/v0.4.0 (2026-12-03)

Loudness at the ear with working distances and a new default, sounds that follow their bodies and are heard from
where they left, tyres and suspension as parts, engines built from parts behind lab levers with the liked ones on,
the car door as a mechanism, a contact solved in time (in the lab), and the perception query designed. 97 commits
touched the library's projects since v0.3.0 (75 files, 12,117 lines in, 450 out). The wire hash is d360396bba75 and
the door fingerprint d163818bf3ff.

What a host must change, if it used any of these:
- `Loudness.DefaultCompression` is 0.8, was 0.45 (Cody, 2026-12-02): the player's default level compression, so a
  host that builds `HearingSettings` with the default hears loud and quiet sources further apart than before. The
  mix's anchors (the pivot, the ceiling, the overload point, the server's audible ranges) keep 0.45 as
  `Loudness.ShippedCompression`; `PivotRenderedDb` is computed from it. A host that wants the old sound sets 0.45.
- A working distance per kind (docs/LOUDNESS_AT_THE_EAR.md, rule (e), on by default): the distance a source is
  normally heard from, declared as data on the vehicle and rail kinds, under which the loudness law does not
  compress it further. `EarTimbres.CorrectionDb`, `TrainVoicing.LawGain` and `Loudness.AudibleRange` take an optional
  `workingDistance` (0, the old behaviour), and `HearingSettings` gains overloads of `TimbreCorrectionDb` and
  `AudibleRange` that take one. Horns, sirens, trains and vehicle one-offs take none, and a source already at full
  scale is never compressed by it. A host recompiles; one that computes its own audible ranges passes the kind's.
- Engine parts' constructors: `ExhaustNetwork.Turbine` takes the turbine's `inletRadius`, `Waveguide.Pipe` an optional
  `slowest`, and `ExhaustNetwork.UpdateGas` optional `rpm` and `dt`. The `EngineBaySpec` presets (`Car`,
  `ClassicCar`, `Pickup`, `Van`) are new figures, the bay as a room per band. Only a host that builds engines by hand
  is touched; one that plays the catalogue's vehicles does nothing.

What is new or behaves differently:
- A moving source is heard from where its sound left it, and louder toward where it heads (docs/MOVING_SOURCES.md).
  A body's sounds follow the body, and your own ride on your ears; the points on a body (`BodyPoints`) are declared
  once and every maker uses them. A wide source crosses from one voice to several over metres, not at a line.
- Tyres (docs/VEHICLE_PARTS.md stage 1), on in the game: rolling noise in CNOSSOS-EU's octave bands
  (`RollingOctaves`), the tread's blocks and their pitch sequence, the tyre's air cavity ringing into the cabin
  (`TyreCavity`), and a tyre that envelops what it rolls over (`TyreEnvelope`, `RoadRelief` in OpenFPS.Physics), so
  rails, sewer covers and slab joints strike from the tyre's own climb. A tyre past its limit on a dry road keeps
  squealing.
- Suspension in OpenFPS.Physics (`Suspension`): a driven car stands on a spring, a damper and a tyre per wheel.
- The car door as a mechanism made of parts (`CarDoorMechanism`, `CarDoorParts`), in the game.
- Engines built from a real engine's parts (docs/ENGINE_TUNE.md, docs/EXHAUST_CARDS.md, docs/STARTERS_AND_FUEL.md):
  starters and batteries, carburettors, a turbulent flame, wall heat, friction from the parts, a virtual dyno, an
  idle controller, the packed silencer core, the engine bay as a room, the open end's flow loss, the muffler's
  losses and a turbine's measured pass. Each is a lever on `LabLevers`, the lab's instance; the ones Cody liked are
  on in the game and the rest are off, so a host that never touches `LabLevers` hears the game's choice. The W16
  hypercar and the mowers' measured torque are new entries in the catalogue. `EngineRating` (OpenFPS.Models) and
  `SoundCards` (OpenFPS.Sound, with `cards.json`) give each source a card of published measurements with its
  citation, for the lab's checks; nothing heard reads them.
- A contact solved in time (`ContactSolver`, `SurfaceProfile`, `FloorBuild`; docs/CONTACT_IN_TIME.md stages 1 and 2):
  a thing dragged, rolled or bounced over a floor's own bumps, the floor built as a floor is, its level from a
  measurement (a trolley's Ln 72.9 dB against the measured 70). Lab only in this version: nothing in `AudioWorld`
  plays it yet.
- City engines no longer stall at a stop; a car placed at speed cruises there.

Designed, not built: a server-side perception query, "how loud, in dB per band at this point, is this source", from
the same paths the client places voices by (docs/SOUND_LIBRARY_BOUNDARY.md section 23). It needs no change to this
version's interfaces and comes with a later tag.

### Known open items in this version

- A door's render stops while it still rings (docs/LISTEN_QUEUE.md): the next version lets every door model run on
  until 60 dB under its peak, which changes the door fingerprint.
- A few process-wide switches stage 5 left (docs/SOUND_LIBRARY_BOUNDARY.md 19.13): the geometric acoustics' traces
  and A/Bs, the geometry's switches and `ExtendedSources.TreePlaces` still read the environment or a static.
- The three open items listed under v0.1.0 were fixed on 2026-10-17, before v0.2.0 (changes.md, 2026-10-17): the
  tap restarted within 250 ms, the doorway route from inside a thick wall, and the speakers' shared track clock.

## library/v0.3.0 (2026-11-18)

Rigid bodies on Jolt, swept queries, a dropped thing's own resonance, the tap and the plug as two controls, and
Steam Audio pathing gone. The wire hash is 76462a50fa10 and the door fingerprint d163818bf3ff.

What a host must change, if it used any of these:
- Steam Audio pathing is gone (Cody, 2026-11-17). It never ran: the simulator was made with pathing off and nothing
  read its answer, and its probe bake was the 2026-09 stutter. Gone are the option, the bake thread and probe state,
  the pathing run, `PathingReady`, `PathingWorldDirection`, the scene bounds that only sized the probe volume, and the
  probe and path-bake bindings in OpenFPS.Native. The native structs keep their pathing fields, zeroed, because their
  layout must match phonon.h 4.8.1. Routes round walls still come from the map's own geometry (the barrier search and
  `OpeningRoutes`); a host does nothing unless it called one of the removed members.
- `WindModel` and `VehicleStep.Capacity` are gone (below, with what replaces each).
- `RunningWater`'s `PlugWhileRunning` is gone: a tap and its plug are two controls. `FlowBasin.PlugIn` is now only
  where a placed basin's plug starts (in for a sink and a washbasin, out for a shower tray), and the live plug is the
  source's: `SourceSpec.PlugIn` and `SpatialEmitter.PlugIn` (appended) reach the running-water synth each frame
  beside `Running`, so changing it never remakes the voice. Shut, a basin's water stands until the plug is pulled. A
  host that relied on the old rule (the plug in while the tap runs, out when it shuts) sets `PlugIn` itself.
- Two package versions: MemoryPack 1.21.4 to 1.22.0 in OpenFPS.Geometry and OpenFPS.Sound (1.21.4 read a string whose
  length header was near `int.MinValue` two gigabytes past its buffer; 1.22.0 throws), and JoltPhysicsSharp 2.23.0
  (its native JoltPhysics.Native 1.1.0). Valid MemoryPack data is unchanged.

What is new or behaves differently:

- `OpenFPS.Physics` takes a new package dependency, JoltPhysicsSharp 2.23.0 (with its native `libjoltc.so` and
  `joltc.dll`), so Resonance gets it with the package; the new `BodyWorld` type is the only one that uses it.
- The listener's trace (`SteamAudioScene.WithoutOpenGround`, `AcousticGeometry`) now leaves out narrow and sloped ground
  that is stood on, as it did broad level slabs: a slab at most 0.5 m thick whose top a body can walk (no steeper than
  45 degrees), that rests on the ground (judged at its four top corners and middle against the ground at those points:
  somewhere its underside is within 5 cm of the ground or of a broad level slab lying on it, its top within
  `BodyConstants.StepHeight` of that, and nowhere its top more than 1 m over the ground), with open sky over it. Kerbs,
  gutters, thresholds, shoulders and ramps no longer come back as a small room 9-15 ms after a close sound. A host does
  nothing; one whose maps have such pieces hears them go from the late field, the tail and far sources' echoes. Benches,
  tables, low walls and roofs stay, and so does a rail with air under it.
- `WindModel` (`OpenFPS.Physics`, the broadcast wind swung by three sines on a clock) is gone. A host that read it reads
  `WindField`: `AirSample.Of(weather, at, heightAboveGround, worldSeconds).Velocity`, or `WindField.VelocityAt`, with the
  weather built from the broadcast as `WindWeather.Steady(WindAir.FromBroadcast(wind, gustiness, worldSeconds,
  travelEast, travelNorth))`. The field's wind falls off toward the ground by its log law and still gusts at gustiness 0.
- Two laws in OpenFPS.Physics, each written once (docs/PHYSICS_BOUNDARY.md 16.8): `RoadLoad.Drag` and `RoadLoad.Rolling`,
  a vehicle's drag and rolling resistance in newtons, and `Brakes.Capacity`, the most a car's tyres can slow it at under a
  gravity, with an optional factor for the road's water. `VehicleStep.Capacity` is gone: a host that called it reads
  `Brakes.Capacity(mechanics.Tyres, gravity)`. Nothing moves; the wire hash moves only because the source did.
- Rigid bodies (docs/PHYSICS_BOUNDARY.md stage 4): `BodyWorld` holds sphere, box, capsule and mesh shapes by the host's
  handle, with pose, velocities, mass, and friction and restitution from materials, stepped at 120 Hz, four steps to a
  tick, single-threaded so runs repeat. `PieceBodies` puts a tile's triangles in as static meshes, one body a
  material, and door leaves as kinematic bodies; OpenFPS.Models' `AddVehicleBody` adds a vehicle's one closed shell as
  a kinematic body. `ReportContacts` and `Tick(stream)` hand Jolt's contacts to `ContactStream`, sorted by pair, with closing and
  slip speed and an impulse; body ids are 2^30 plus the handle, so they never meet entity ids. Nothing outside
  OpenFPS.Physics names Jolt (the PhysicsBoundary guard).
- Restitution between two bodies is the smaller of the two (set in `BodyWorld`'s contact listener; Jolt's own combine
  takes the larger): a pair cannot rebound better than its lossier member against itself. Friction stays Jolt's
  geometric mean. Floors have measured figures where one exists: Concrete 0.60, Tile 0.82, Metal and Fence 0.72;
  materials with no measurement keep the 0.1 fallback (`AcousticRegistry`, docs/MATTER.md 2.4).
- Swept queries in OpenFPS.Geometry: sphere, upright capsule and oriented box sweeps against the triangle BVH
  (`SweptShape` and `SweepHit`, with the sweeps on `TriangleWorld` and `GeometryPiece`), conservative so nothing
  tunnels, giving the fraction, point, normal, triangle and material.
- A dropped or thrown thing sounds as what it is (docs/PHYSICS_BOUNDARY.md 18.13). An item declares a shape (Block,
  Bar, Tube, Plate, Shell) with its outer size and an optional wall; `ImpactAcoustics.Dropped` and `ItemModes` give it
  up to twelve modes by its shape's law, each weighted by how well the shape radiates it, by the blow's spectrum (the
  Hertz contact of both materials) and by where it landed, and each damped by the surface it lands on (carpet most,
  metal least). `TransientSound` gains `ModeRatios`, `ModeDecaySeconds` and `ModeGains`, appended; a ring or knock
  without them renders byte for byte as before, and every other caller of `ImpactAcoustics.Between` is untouched.
- A vehicle's full brake in the sound comes from its tyres: `Driveline.MaxBrake` is `Brakes.Capacity` of the profile's
  tyres under standard gravity, set once in the constructor. Every brake request below the old 7.5 m/s² is the same
  deceleration as before; a full stop is now the tyres' own (9.32 m/s² for a car, 10.79 for the sports bike, 7.35 for
  the truck).

## library/v0.2.0 (2026-10-24)

What Resonance asked for in October (inbox/2026-10-18-resonance-host-needs): the faults it found, recordings that never
start, a dispose, a headless mode, sounds from a host's folder or bytes, a recording played at a place with a handle, a
door for the host's own flat sounds with master and world volume, a muffle over the world, five materials and a horn at
a place. The wire hash is 053dd7700918.

- A host can play its own flat (non-spatial) sounds, such as music and menus, through one door, and set the master and
  the world's volume while running. The library adds no player and no music logic. `AudioEngineFacade.FmodSystem` (FMOD's
  system, to create the host's sounds with) and `HostGroup` (a channel group under the master, beside the interface's) are
  valid from the mixer's start to its `Dispose`; a sound played into the group passes the master fader, the limiter and the
  dither like every other, and the world fade, the world volume and the muffle do not touch it. The host must not release
  the group, remove it from the master, add units to the master, set the master's volume (use `SetMasterVolumeDb`) or the
  group's own volume (the library holds that against the world fade; set each channel's instead), and it stops its channels
  before the dispose. `SetMasterVolumeDb(db)` is the level of everything that leaves the mixer, on top of
  `OPENFPS_MASTER_DB` (which stays the run's starting trim) and of the world fade, ahead of the limiter and the dither, and
  it scales the interface and the host's sounds too. `SetWorldVolumeDb(db)` is the level of everything heard in the world
  (voices, reflections, reverb, the wind at the ears) and leaves the interface and the host's sounds alone; it multiplies
  `SetWorldFade`, which stays the game's own 0 to 1 fade for the load screen. Both go from -80 to +12 dB (0 is as the run
  began, a number that is not a number is 0) and FMOD ramps the change over one mixer block, about 21 ms. Neither is touched
  unless called, and the mix of a host that calls neither is as it was; every world sound now sits under one `World` group
  under the master (a steady placed tone measured the same, to 0.001 dB, with and without the group).
  The near-wall reflections (the boundary stage) moved from the master onto the World group: walls colour the world's
  sounds and no longer the interface or the host's flat sounds, and the muffle covers them. open-fps's interface sounds
  lose the wall colour they had near a wall (Cody, 2026-10-24); in the headless test a wall half a metre away moved the
  host's tone 1.3 dB before and under 0.1 dB after.

- A host can put a low-pass over the whole world, such as a head under water: `AudioEngineFacade.SetWorldMuffle(cutoffHz)`.
  It filters the world's mix (voices, reflections, reverb, the wind at the ears) and not the interface or the host's flat
  sounds. 0, a negative or a non-finite number is off, and off is the default, in which the unit copies its input so the
  game's mix is as it was. It is one two-pole filter on the world group; the cutoff glides in octaves over about 40 ms, so
  a change never steps. It is apart from the cabin's enclosure (which is per voice) and the two stack. In the headless
  test a 1 kHz cutoff took a 6 kHz tone down by more than 25 dB and left a 200 Hz tone within 1.5 dB.

- A host can sound a horn of a given model at a place with no vehicle: `AudioWorld.PlayHorn(horn, rhythm, at, facing = null)`,
  where `horn` is "electric:disc_pair", "air:truck_dual" and so on, `rhythm` is seconds on, off, on (a tap is one
  number, each from 0 to 20) and `facing` is a rotation whose forward the horn radiates along (+Z when null). It is the
  same synthesis, level and placing as a horn a car sounds on the street (`StartHorn`), from `at` as the horn's own point,
  and it ends when its rhythm has. The handle is a `PlacedSound`: `MoveTo`, `Stop`, `IsPlaying`; its `GainDb` does not
  apply, a horn's level being its model's. A bad horn, rhythm or place throws `ArgumentException`.

- The loader reads sounds under the facade's `Paths.Sounds`, where it read only under `ASSETS/SOUNDS` beside the
  program, so the bank and the loader agree (`FmodAudioProvider.Sounds.Folder`, set by the facade's constructor and by
  `InitializeSteppedByHand(soundsPath)`). A host whose sounds folder is elsewhere need only give `AudioDataPaths` that
  folder, and can drop any link it made under the program for development. An id that leaves the folder or names a
  network share (`\\` or `//`) is still refused and reads as missing; an id naming `ASSETS` is still a path from the
  program's own folder. The loader does not fall back to the program's folder when a file is not under `Paths.Sounds`.
- A host can hand the library a sound's bytes or a stream under an id (`AudioEngineFacade.AddSound(id, byte[])`,
  `AddSound(id, Stream)`, `RemoveSound(id)`; `SoundSource` underneath), for a game that keeps its sounds in an
  encrypted package in memory. The sound is played by that id like a file's, loaded as a decoded sample without
  blocking, and wins over a file of the same id; handed in again under an id it replaces the sound for the plays that
  start after, and a voice already sounding carries on. The library copies the bytes at the call, on the host's thread
  (a host must not call it from the thread that places sounds), and frees its copy at `Dispose`, after every sound
  made from it is released; the host may free its own at once. Hand a sound in before its first play. A sound of
  bytes is not in the sound bank's index (`AudioBank`), which lists files.
- A host can play a recording at a place and keep a handle to it: `AudioWorld.Play(sound, at, gainDb, loop, minDistance,
  range)` returns a `PlacedSound` with `MoveTo(position, velocity)`, `GainDb`, `Stop()` and `IsPlaying`. `sound` is an id
  under `Paths.Sounds` or one handed in as bytes; the gain is decibels over the recording as authored, heard at
  `minDistance` (the unit `PlayReferenceVoice` takes). It is a source of the world beside the host's own, so the
  world's frame places it by the one path every recording takes: occlusion, routes through openings, reflections,
  reverb sends, HRTF, the voice budget, and the registry's voice (`VoiceKind.Recording`). It is heard only while the
  host ticks the world (`Tick`), from the first tick after the call; with an empty `IAcousticWorld` it is heard dry at
  the place, with the distance, air and HRTF every voice has. A change is heard from the next tick. `Stop()` fades the
  voice over the mixer's usual short fade; a once sound ends by itself and its handle then reads as finished (as it
  does if it was never heard within `HostedSounds.StartGraceSeconds`, 10 s, or the world is left). A once sound the
  voice budget cannot hold ends too, and is not started over. The entity ids are given from `HostedSounds.FirstId`
  (2,000,000,000) up, so a host's own entity ids must stay under it. Safe to call from any thread.

- Five materials a host can name: `Canvas`, `HollowDoor`, `Rock`, `SheetMetal` and `TimberFloor` (resonance indices 59
  to 63), each field with a source or a marked estimate on its line in `AcousticRegistry.AddMatter`. Until now a host
  had to play them as the nearest material (Fabric, Wood, Granite, Metal, Wood). A built thing is the single stuff that
  weighs and bends like it at its usual thickness, so `MaterialProperties` gains `BuiltThicknessMetres` and
  `SurfaceMassKgM2` (density times thickness: Canvas 0.41, HollowDoor 10, SheetMetal 7.85, TimberFloor 35 kg/m2; zero
  for a stuff). A host must do nothing: no map uses them yet and no existing row changes. To use one, make the box that
  thick (`BuiltThicknessMetres`), and give a floor its ceiling as the second leaf through `WallBuild` or an assembly,
  which the material cannot carry. The material table is part of the wire contract and of the door model's source, so
  the wire hash and the door fingerprint change: the server and the clients deploy together, and the door renders are
  made again before they are used.

- The mixer checks that every recording leaves its first sample, as Resonance found 58 in about 58,000 that did not:
  a recording a tenth of a second past its start on the parent's clock, not paused or virtual and still where it
  began, is counted and logged once (`[NEVER-STARTED]`, with its sound, delay, pitch and fade points), the counts are
  read from `FmodAudioProvider.StartCheck`, and the mixer says the totals as it closes. No sound changes, and the
  check costs two FMOD reads once per recording. open-fps did not show the fault: none of 63,000 footsteps started
  across the clock's edge (with and without pitch and fade points, binaural on and off) stuck, nor any of 2,244 judged
  on the busy street and at the city's login. A host must do nothing; one that restarts stuck recordings of its own
  can read this count to see whether it still needs to.
- A sound behind one barrier is heard from both its sides, each by its own strength (docs/CLIENT_NOTES.md, "The bearing
  follows the level"): `OpeningRoutes.BarrierGains` adds the shortest way round the other side of the box that governs,
  by energy, and its `edge` is one point in the weighted direction of the two (over the middle of a 3 m deck, straight
  towards the source), where it was the one nearer edge and flipped between two steps. Levels over the middle rise by up
  to 3 dB; near one edge by under 1.5 dB. A host that places a voice from `edge` need do nothing; it
  gets a point, not a width, so a host that wants the wide image of a footbridge must widen the voice itself.
- One bad source can no longer take the mix with it. `SourceSpec` now starts as an emitter does (cone 360, 360, 1 and
  `SynthRunning` true) when made with `new SourceSpec()`; a host that filled one from `default(SourceSpec)` should use
  `new SourceSpec()` or set the fields. A source whose level, range, size, cone or aim is not a finite number is not
  placed (one log line, by source id), a synthesised source naming a model that did not resolve is silent instead of
  playing as a plain oscillator, and a voice whose cone lets nothing out is logged once and sends nothing to the reverb.
  A host must do nothing; an emitter that relied on the old plain oscillator for an unresolved model id will be silent.
- A switched-off engine no longer leaves a steady level (a DC offset) in the mix: the live engine voice
  (`EngineVoiceState`) fades out the block tap's slow part, the cylinders' trapped gas, over half a second once the
  engine stops. `EngineSynth` and its stored renders are unchanged. The model kinds gain `ModelKind.DeclaresLevel`.
- The scene view says more about each body, for the accessibility aids (open-fps's engine packages stage 9):
  `AcousticBody` gains `Name`, `Prefab`, `Beacon`, `Team`, `Kind` (the new `BodyKind`), `Named`, `Announce`,
  `HasWheels`, `SynthRunning` and, for a vehicle, every wheel's contact (`Wheels`, a
  `ReadOnlyMemory<WheelRoadContact>`, each wheel's `Surface` and `WaterMm`; empty without wheels) instead of a
  single worst wheel, all `init` properties that default to empty, false or 0. `IAcousticWorld`
  gains `Markers(List<AcousticBody>)`, the fixed named markers that are not solid. A host that implements
  `IAcousticWorld` must add `Markers` (clearing the list is enough if it has none); it fills `Wheels` from its
  wheel states if it wants the driving cues to plan braking on the least grip under every wheel, and keeps that
  memory valid while the view is held. The body also says where the host's triangle world holds it (`Geometry`,
  the new `BodyGeometry` enum: `None`, `Static`, `SightOnly`, `Mover` or `Unindexed`), its own region's name and
  whether it is indoors (`RegionName`, `RegionIndoor`), and the two regions a portal joins (`RegionAId`,
  `RegionBId`), all `init` properties that default to `BodyGeometry.None`, empty or 0. A host that implements
  `IAcousticWorld` may leave them unfilled: the aids then see every fixed thing as a box and no regions, as
  before. `EntityAcoustics` fills them for open-fps. The audio reads none of the new fields, so nothing heard
  changes.
- A fire and a wood are cut at the ear like running water (changes.md, 2026-10-18; docs/FIRE.md 12.13): new
  `ExtendedSources` members for it (`CutPoints`, `PlacePoints`, `FireOutline`, `FlamesFor` and their kin),
  `ExtendedSources.CutArea` gains optional `fire`, `flames`, `rise`, `origin` and `turn` parameters (a recompile
  binds them; a host calling it for an open water changes nothing), and `WideSources` gains `IsFire`, `IsWood`,
  `IsArea` and `IsCut`. A host using `AudioWorld` need do nothing.
- A 16-bit buffer registered with `RegisterSynthesisedSound` and played as a loop loops; it played once. A host need
  do nothing.
- Speakers sharing a program keep one track clock (Resonance's 3.3; changes.md, 2026-10-17). A loudspeaker's program
  (its recording and repeat interval) is timed on the audio clock's world time (`IWorldClock.WorldTime`), so every
  speaker of it is where that clock has it, each heard after its own flight; a repeating line leaves every horn at
  once, and a voice coming back joins mid-line or mid-loop, faded in over 80 ms. `SpatialEmitter` gains
  `ProgramStart` at its end (the world time its program's top left the speaker; 0 for every other voice). A host
  using `AudioWorld` and the FMOD mixer need do nothing, as long as its `IAudioClock.WorldTime` is one its clients
  share (`StopwatchAudioClock`'s is: UTC). A host with its own `IAudioProvider` starts a voice with a `ProgramStart`
  where `SharedPrograms.Join` says, with that delay in place of `DelayMs`, or every speaker of a program starts from
  its top as before. A repeating sound that is not a loudspeaker is staggered by its id as before.
- A door with open air on either side takes the outdoor seal (0.3 mm) by default, the open air being the outdoors or
  any place whose `Room.IsIndoor` is false, whatever surfaces it has (`OpeningRoutes.IsOpenAir`, new). A host that
  sets `IsIndoor` on its rooms need do nothing. A host that leaves it false on rooms with surfaces (it is false
  unless set) finds the doors between them sealed as if to the outdoors, 20 to 25 dB tighter in the middle band:
  set `IsIndoor` true on every room that is indoors, or give its doors their own gaps.
- `OpeningRoutes.FieldAt` steps out of each doorway on the side `ASide` says, not on the assumption that `NodeA`
  lies along `Normal`. A host need do nothing; one whose openings name their places against the normal (most of
  open-fps's) finds the point a field is heard from (`inField`) outside the listener's room now, where it was inside
  it, and the fields routed on through a room a little changed. Without a `regionAt` (`ASide` 0) nothing changes.
- A one-off sound that moves as it plays has its echoes found again and moved with it (`OneOffSounds`; Resonance's
  2.6, which Resonance marks `SpatialVoice.Moves`). A host need do nothing new: a one-off moves when it is sent with
  `TransientSound.MovesTo` and `MoveSeconds` (its place at the end of the move, and how long it takes), as open-fps's
  sliding and lift doors are. A host that marks its own moving sounds sends them so, and their copies follow; a sound
  that stays costs nothing more.
- A machine's front outlet or cabin path restarted under its id no longer leaves the engine carrying its share
  beside the new one, and a voice reading another's synth follows the live voice of its id (Resonance's 3.2;
  changes.md, 2026-10-17). A host that drives `EngineVoiceState` itself: `SetCabinTapLive` is gone, and setting
  `SplitVoices` no longer stands for a tap. Make the tap (`new EngineTapState(engine)` or `(engine, path)`) and call
  its `Take()` and `HandBack()`; `SplitVoices = true` is left for an offline render that plays the front itself.
  `EngineTapState.Source` and `EngineEchoState.Source` are properties now (`Rebind` moves them). A host using
  `AudioWorld` and the mixer has nothing to do.
- A shut door lets through its gaps (`OpenFPS.Acoustics.DoorGaps`, added in `OpeningRoutes`). `DoorLeaf` and
  `OpeningRoutes.Declared` take two more fields at their ends, `GapMetres` and `UndercutMetres`, both optional. A host
  need do nothing: zero gives every door the default for where it hangs (3 mm round and a 10 mm undercut between two
  rooms, 0.3 mm to the outdoors). A host whose doors are sealed, or looser, fills them per door. A host that
  measured levels through shut doors will find them 10 to 40 dB louder, most in the high band. `Air` gains
  `Viscosity`, `Prandtl` and `HeatCapacityRatio`.
- A doorway route leaves from the wall's face on its own room's side (Resonance's 1.2). A door's
  `OpeningRoutes.Opening.Centre` is the middle of the wall now, not of the leaf, and `HalfDepth` half the wall from
  face to face; a leaf hung at one face of its wall is no longer heard through the jamb. `Opening` gains `ASide`, the
  side of the opening its `NodeA` lies on (+1 along `Normal`, -1 against, 0 unchecked), set when the graph is given
  a `regionAt`. A host need do nothing; one that reads a door opening's `Centre` finds it moved by however far the
  leaf hangs off the wall's middle.
- A map entity (`OpenFPS.Server.Repositories.EntityData`, in OpenFPS.World) gains `DoorGapMetres` and
  `DoorUndercutMetres`, a door's gaps where it is placed, over its prefab's. A host need do nothing; one that loads
  open-fps maps with its own loader may read them into its `DoorLeaf`.
- `AudioEngineFacade.Dispose()` now stops and joins everything the audio started, and `AudioWorld` is `IDisposable`.
  In order: the facade's public calls become no-ops (nothing new is queued), the audio thread and every owned world's
  acoustic worker, door prewarm, thunder and survey tasks are told to stop and waited for (10 s each, a late one logged
  by name), the FMOD voices, DSPs and system close, and then the Steam Audio traces, scenes and context the mixer thread
  read are freed. A second call, or a call before `Initialize`, does nothing, and `Initialize` after `Dispose` starts
  nothing. A world made on a facade is stopped and freed by the facade's dispose; `AudioWorld.Dispose()` alone stops its
  threads and, while the mixer runs, leaves the shared Steam Audio objects to the facade. If a thread does not stop, what
  it could be using is left to the process and logged rather than freed under it. Mixer sounds still loading are waited
  for (3 s) before release. No sound changes. A host must call `facade.Dispose()` when it is done; one that disposed
  `AsyncAcousticWorker` itself before the facade should stop doing that, since the traces are read until the device closes.
- Headless mode, three public pieces. `new FmodAudioProvider { NoSound = true }` (or `OPENFPS_FMOD_OUTPUT=nosound`) uses
  FMOD's NOSOUND output: no sound card is needed and the mixer thread still mixes in real time. (NOSOUND_NRT was not
  chosen: it mixes inside `System.update`, faster than real time, so a sound would start at other times than on a
  device.) `facade.InitializeSteppedByHand()` brings the facade up without its audio thread and `facade.StepByHand()`
  runs one audio frame on the caller's thread; they replace the internal `InitializeForTest` and `PumpForTest`, which
  are gone. `facade.MixPeakDb` reads the highest true peak of the mix in dBFS (NaN where the mixer has no meter), so a
  host can check that its mix is not silent. A `WavPath` still wins over `NoSound`. `IAudioProvider` gains
  `MixPeakDb` with a default of NaN, so providers already written need no change.

## library/v0.1.0 (2026-10-17)

The first version. Below 1.0 because the host interfaces may still change between versions; each change will be
said here with what a host must do.

### What is in it

The stack, each project referencing only those below it, none referencing open-fps's game:

- `OpenFPS.Audio`: the runtime. `AudioWorld` places and ranks every sound; the FMOD mixer and voices; Steam Audio
  (binaural, traced reverb and echoes); the binaural pool; the acoustic worker; one-off sounds; birds; rain on the
  head; the door render cache.
- `OpenFPS.Sound`: what the sounds are. Engines, exhausts and intakes, tyres, doors, glass, water, fire, wind, sirens
  and horns, trains, aircraft, footsteps; the hearing and loudness model; the mix settings.
- `OpenFPS.Acoustics`: how sound travels. Reflections, wall transmission, openings, rooms from their floods, the
  ground by its impedance, bending by wind and the air's layers.
- `OpenFPS.Environment`: weather, rain, lightning, runoff and ground water, road water, fire spread, the air's
  surface layer.
- `OpenFPS.Models`: the catalogue of presets by id.
- `OpenFPS.Physics`: bodies on foot, the vehicle step, tyres, the mechanical halves of engines and vehicles,
  contacts.
- `OpenFPS.Materials`: the material table, air, road surfaces.
- `OpenFPS.Geometry`: the triangle world, BVH, shapes, tiles.
- `OpenFPS.Native`: loading FMOD and Steam Audio; subnormal flushing on render threads.
- `OpenFPS.Schema`: field descriptions for an editor.

Optional, also separated: `OpenFPS.World` (maps, prefabs, roads, OpenStreetMap tiles), `OpenFPS.Agents` (traffic and
rail laws), `OpenFPS.Accessibility` (keys, speech output, beacons, driving aids), `OpenFPS.Editor`, `OpenFPS.Words`,
`OpenFPS.Astronomy`.

### What a host gives it

- An `AudioEngineFacade`, made with the host's `AudioDataPaths(Sounds, RenderCache, ShippedRenderCache)`: where the
  sound bank and the door render caches are.
- `new AudioWorld(facade, recordings, host, clock, manualAcoustics, seed, prewarm)`, then `Tick(world, sources)`
  once a frame.
- `IAcousticWorld` (in Acoustics): the triangle world and its version, the rooms, the air, every thing with a box,
  the moving things, door leaves and their doorways, the terrain solids. It must be an immutable view per frame:
  the acoustic worker keeps the one it was handed.
- `IAudioSources` (in Audio, `Data/AudioSources.cs`): every sounding thing by id, each a `SourceSpec` (its emitter,
  field by field, including its own range, minimum distance and, for a line source, its `Line`) and a `SourceState`
  (pose, velocity, tyre demand, wheels, horn and siren bits, lever); the audible and moving things in the host's
  order; the sample time; the woods; what is falling; rain rate; road water; the outdoor air.
- `IAudioHost`: the listener now, the floor under a point, and two hooks (the listener placed, the rooms set).
- `IRecordings`: the file for a sound id, and the category of a foot or a blow on a material.
- `AudioWorldOptions`: the shipped options, or `AudioWorldOptions.FromEnvironment()` to read the `OPENFPS_*`
  variables (voice budgets, wide sources, cabin paths, traces).

### Native libraries

FMOD and Steam Audio's native libraries are in `lib/` (`libfmod.so`, `libfmodstudio.so`, `libphonon.so`;
`fmod.dll`, `phonon.dll` on Windows). A host copies them beside its program as open-fps's builds do. FMOD is
licensed by Firelight Technologies: a host shipping it needs its own FMOD licence.

### Moving from a copy of the code (Resonance)

Namespaces now follow their projects (docs/SOUND_LIBRARY_BOUNDARY.md section 21). Replace `using OpenFPS.Common;` and
the old client namespaces with what the code uses:

| Old | New |
|---|---|
| `OpenFPS.Common` (geometry types), `OpenFPS.Common.Geometry` | `OpenFPS.Geometry` |
| `OpenFPS.Common`, `OpenFPS.Common.Systems` (acoustics) | `OpenFPS.Acoustics`, `OpenFPS.Acoustics.Systems` |
| `OpenFPS.Common`, `OpenFPS.Common.Hearing`, `OpenFPS.Client.AudioEngine.Core.*` (sound models) | `OpenFPS.Sound`, `OpenFPS.Sound.Hearing`, `OpenFPS.Sound.Core` and `.Engine`, `.Nature`, `.Signals`, `.Rail`, `.Aircraft`, `.Pneumatics`, `.Yard`, `.Stove` |
| `OpenFPS.Client.Core.Platform`, `...AudioEngine.SteamAudio` (native) | `OpenFPS.Native.Platform`, `OpenFPS.Native.SteamAudio` |
| `OpenFPS.Client.Core`, `OpenFPS.Client.AudioEngine.{Core,Fmod,Acoustics,Data}` | `OpenFPS.Audio`, `OpenFPS.Audio.Core`, `.Fmod`, `.SteamAudio`, `.Acoustics`, `.Data` |
| `OpenFPS.Common` (materials, air, road surfaces) | `OpenFPS.Materials` |
| `OpenFPS.Common`, `OpenFPS.Common.Networking` (`WheelState`) | `OpenFPS.Physics` |
| `OpenFPS.Common` (weather), `.Components` (`WeatherType`), `OpenFPS.Server.Water` (drainage) | `OpenFPS.Environment`, `OpenFPS.Environment.Water` |
| `OpenFPS.Common` (catalogue, `Speech`), `OpenFPS.Common.Editing` (`ModelKinds`) | `OpenFPS.Models`, `OpenFPS.Models.Editing` |
| `OpenFPS.Common.Editing` (`TunableAttribute`, `FieldDescriptor`) | `OpenFPS.Schema` |

Traps:
- Inside a host's own `OpenFPS.*` namespaces, bare `Environment`, `Sound` and `Geometry` now mean open-fps
  namespaces. Write `System.Environment`, `FMOD.Sound` and `FMOD.Geometry`.
- The voices' embedded resources are now named `OpenFPS.Models.Speech.voices.csv` and `.scripts.json`.
- No saved data changes: MemoryPack bytes and JSON are as they were, and old maps, models and presets load.

What changed in behaviour since Resonance's copy was last brought up to date (2026-10-14), each said in open-fps's
changes.md with its measurements:
- The binaural pool goes by how loud a voice is at the ear, not by who asked first; reverb heads have a reserve.
- A room's own reverb stays binaural when its bus is made with the pool dry.
- No voice stops with a click: every stop fades to silence in 80 ms.
- Running water, shores and water features are heard from their whole extent, cut at the ear into pieces.
- The ground by its impedance; sound bent by wind and the air's layers; the air's stir from its surface layer; the
  wind's direction from the weather.
- Render threads flush subnormal numbers.
- Global settings became instances owned by the mixer: `Atmosphere`, `HearingSettings`, `MixSettings`, `LabLevers`.

### Known open items in this version

From open-fps's todo.md, all inside the library:
- A tap restarted within about 250 ms of its stop leaves its engine carrying its share too (a doubled front or cabin
  path, 4.3 dB at 20 m/s), and a fire's outer places can outlive a restarted fire. Being fixed first.
- A doorway route leaves from inside a thick wall when the leaf hangs at one face of it.
- Speakers sharing a program have no shared track clock.
