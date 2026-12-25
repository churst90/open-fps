# Changes

## 2026-12-25
- Release 0.11.2: fewer placement stalls, a brushed car's horn placed right, wall fittings drawn with their walls, train
  sound sources no longer drawn as people, the reverb tail threads stopped on dispose and Resonance's two host
  additions, with both clients and library/v0.11.2 on one commit. Wire hash f386bca3fc14, door fingerprint
  afa3bf98cd2f, cart fingerprint d7fc5c73ae59 and engine table fingerprint a27b6e3c73fc, all unchanged, and the
  server's code is unchanged, so the servers need no update.
- The wall before what hangs on it: a body that first appears on, in or within 1 m of a world piece not built yet
  waits until that piece is drawn, and appears with it. At a join, the city's window units stood in rows in the
  empty sky for about 10 s while their buildings were built (Cody's 12-25 capture). A body already drawn is never
  held back again. Held by `WorldPictureTests.A_body_against_a_wall_waits_for_the_wall` (a picture test).
- A train's and an aeroplane's sound sources are no longer drawn as people. Each is an NPC on the wire, and a light
  rail set stood twelve figures up to 6 m tall in the air along its street in Cody's 12-25 captures; they draw
  nothing until trains and aeroplanes have bodies. Held by `RiderBodyTests`. Wire hash and door fingerprint unchanged.
- Resonance's two patches for hosts: `PlacedSound.Unoccluded`, a played sound heard through whatever is in the way,
  and `PlacedSound.Carried` with `AudioWorld.PlayOwn`, the listener's own sounds carried with them. Library only;
  the game does not use them yet. Held by `HostUnoccludedTests`. Wire hash f386bca3fc14 and the fingerprints
  unchanged.
- A horn on a car that a sleeve is brushing (its source then sounds as the slide, a "contact:" id) is placed at the
  slide's point and no longer asks for a grille, which the client logged as "names no vehicle" and guessed 1.9 m
  ahead (client log of 2026-12-21). Client only: wire hash f386bca3fc14 and door fingerprint afa3bf98cd2f unchanged,
  no stored stream changes.
- A host that disposes the audio world no longer leaves the reverb tail threads running. `TailWorkers` started
  `TailWorker0` and `TailWorker1` on the first job and never stopped them (`_stop` was never set); now each
  initialised `FmodAudioProvider` holds them and the last to dispose stops and joins them, and a later world starts
  them again. `AudioHeadlessTests` passes again (it had failed since the threads became real-time), with a second
  world after a disposed one. Renders, wire hash and door fingerprint unchanged.
- The placement pass no longer waits on the provider's big lock to ask which voices are playing: `IsPlaying` and
  `GetActiveSpatialSoundIds` read a small id set kept beside the voice index, because the attribute pass holds the
  big lock for 5 to 77 ms and the pass asked about every reflection slot of every source (hundreds of calls) through
  it. In the busy-street lab, the paths stage went from a mean of 4.6 ms (worst 43.6 ms) to a mean of 3.3 ms, and the
  worst-case waits on that lock went from up to 47 ms to none; the lab machine was loaded (load 25 to 35), so the
  maxima of both runs are noisy. The budget and emitters stages' remaining stalls are about 2 to 3 ms of CPU
  stretched over 20 to 70 ms of wall time (not computed, not that lock), so they are scheduling and GC on a loaded
  machine, and are left. No sound, render or stored stream changes; the wire hash and door fingerprint do not move.

## 2026-12-24
- Release 0.11.1: the tunnel roof's own bounce colour, riders of an unseen carrier hidden, fuller F9 frame notes, and
  Linux FMOD 2.03.16, with the server, both clients and library/v0.11.1 on one commit. Wire hash f386bca3fc14, door
  fingerprint afa3bf98cd2f, cart fingerprint d7fc5c73ae59 and engine table fingerprint a27b6e3c73fc, all unchanged
  from 0.11.0, so the servers need no update; the Windows client's `openfps_filament.dll` is rebuilt.
- Linux FMOD 2.03.14 -> 2.03.16, the version Windows has carried since 0.10.1. The libraries in `lib/` are not
  tracked, so only the docs change here; the next Linux client release carries it. A 10 s `--busy-street` on it: 63
  voices, 5 late mixer blocks of 44537, mix -28.8 dBFS. Wire hash and fingerprints unchanged.
- Each covered cell's thrown light carries its own colour: the tunnel roof no longer draws sky blue at noon. The sky
  map's one bounce colour was the daylight's by day, near white, which the eye set by the tunnel's sodium light saw as
  blue; a second sky texture now holds each cell's colour (docs/GRAPHICS.md, "Each cell's own colour"). Native library
  rebuilt; wire hash f386bca3fc14 and door fingerprint afa3bf98cd2f unchanged.
- Release 0.11.0: snow lying and packed, the semi truck with its 48 ft trailer on the tunnel loop, the 1980s and 1990s
  fleet, held air and weather, and the lit tunnel, with the server, both clients and library/v0.11.0 on one commit.
  Wire hash f386bca3fc14 (0.10.1 was 7a29cb65cacc), door fingerprint afa3bf98cd2f (was 90de782fe5a3), cart
  fingerprint d7fc5c73ae59 (was e4432880b7d3) and engine table fingerprint a27b6e3c73fc (was f0b25e2c973e); the
  server and the Windows client deploy together.
- **The road tunnel is lit (2026-12-24, city map and client picture).** `tools/gen_city.py` places 20 `tunnel_light` fittings under the Main Street tunnel's roof, two rows 6 m apart over the lane lines, 10 m along, 5.3 m up, a half spacing in from each portal; each is a small box, not solid and no surface, so it is no one's way and changes no sound. The client lights them as high-pressure sodium, 3 000 lm at 2 100 K in the street lights' cone, all day and night (`Lamps.Tunnel`): class 2 of the draft European tunnel lighting standard at 50 km/h, 1.5 cd/m2 on the road, 31.4 lux initial; on a half-metre grid 36.1 lux, overall uniformity 0.64, longitudinal 0.74 (`LampsTests`). From inside the tunnel every fitting within 35 m along is among the 16 lamps drawn. The brighter portal zones a tunnel needs by day are not built (docs/BACKLOG.md). `city.json` is regenerated; no existing id moves, but what the server makes after the map is numbered 20 higher, which moves the parked hatchback's first beacon blip in `spoken/garage_drive.txt` and the person ids in two people stores (same events, same ticks). Wire hash and door fingerprint unchanged.
- **Near snowflakes have round ends (2026-12-24, native library and client picture only).** `rain.mat` rounds every falling streak at both ends as it already did across, 1.5 (1 - d²) of the distance from its middle line, and spreads the light the square corners lost back over the streak, so a frame's mean brightness is unchanged. A flake near the eye had been a soft-sided rectangle. Night snow at the plaza lamp brightens 29.7 per cent of the picture at 1 mm/h (32.0 before) and 15.4 in Elm Park (16.6). `lib/libopenfps_filament.so` must be rebuilt (`tools/build-filament.sh`), and the Windows `openfps_filament.dll` comes from the filament-windows workflow after the push. Wire hash and door fingerprint unchanged.
- **Held rain and snow follow the air set by hand (2026-12-24, server).** `/weather temperature` (or `temp`) already set the air on every map, but rain or snow set by hand stayed its kind whatever the air: `/weather rain` then `/weather temp 20 f` still rained. Whenever the air is held, held Rain and Snow now take the air's phase at the same rate, by one rule (`WorldEnvironmentSystem.PhaseInHeldAir`), whether the air is set after the precipitation or the precipitation after the air; freezing rain, sleet and hail stay as asked. `/weather` says when rain turns to snow or snow to rain, and `/weather rain` in held cold air says why snow is coming. `WeatherAndConvergenceTests` and `WeatherWindTests` cover it. Wire hash unchanged.

## 2026-12-22
- **People riding in a car, bus or aircraft are not drawn standing at the seat (2026-12-22, client only).** A rider's body was placed at its seat's pose like a walker's, so a driver stood through a car roof or hung in the air over a truck cab (seat at 2.2 m); `ClientGraphicsSystem` now skips a person whose `RidingEntityId` names a carrier with a cabin (road vehicle with a `VehicleCabin`, aircraft, rolling stock) and still draws one on an open machine. Wire hash and door fingerprint unchanged by it.
- **Trailer stage 7: the trailer's acoustic shell and occluder (2026-12-22; docs/TRAILER.md section 6 stage 7 as built).**
  `VehicleShells.Of` now includes a trailer entity from `KnownTrailerPreset` with the stage-5 closed-box shell
  (`VehicleShells.TrailerShell`), and `VehicleShadow` gives it the 1.0668 m open-air underside and its own
  crossing law from the shell recipe (aluminium skin and oak floor: gains 0.8141/0.1230/0.0285, loss
  -1.79/-18.20/-30.92 dB). `TileSceneSet.CrossingGains` uses the same law in the Steam Audio shell. Measured:
  source behind the trailer 0.354 m detour, Maekawa 4.86/11.69/15.00 dB; road-level path under the box 0 dB
  where a car's 0.2 m blocked; stack behind the trailer 0.640 m detour, 6.75/14.13/15.00 dB, its own-body
  carry does not pass the trailer and past its end is clear; bobtail unchanged. `TrailerShellTests` 7 and two
  new `VehicleShellSceneTests` passed with Steam Audio from `lib/`; the old lorry-stack check, failing since the
  long-nosed tractor, now sweeps every bearing and passes (19 with Steam Audio). Builds at 0 warnings; wire hash `f386bca3fc14`
  and door fingerprint `afa3bf98cd2f` unchanged; no stored stream or render moved; no files.tsv lines added.
- **Trailer stage 9: the tunnel truck on a loop with the city's first trailer (2026-12-22; docs/TRAILER.md section 6 stage 9 as built).**
  `tools/gen_city.py` adds `tunnel_loop`, a 2041.9 m closed loop (228 waypoints, 3.0 m wide, 2031.25 m RaceLine) with
  every corner filleted at 16 m and right-hand lanes throughout: the tunnel truck leaves the tunnel's dead end through
  the open dirt at z -358 to -321, x -1.5 to 38.5 (the only right turn, clear of the portal), runs north on Main
  through the tunnel, turns left round Foundry, Wharf, Central, Calder and North, and returns south on Main into the
  tunnel; every city turn is left because a 48 ft trailer turning right from the right-hand lane cuts across the
  inside pavement. The Tunnel truck is now `car("Tunnel truck", "diesel_truck", "tunnel_loop", 46, 0.30, 0, ...,
  brake=brake_for(0.30), grip="truck", trailer="dry_van_48")`, one lap simulated at 195.1 s; the Tunnel car keeps its
  shuttle untouched. `city.json` is regenerated. `TrailerMapTests` 5 (new city-load loop/trailer/radius test),
  `RoadNetworkTests` 13, `EmitterStreamReplayTests` 20, `SpokenLinesReplayTests` 7, `RenderFingerprintTests` 19,
  `WorldWireBytesTests` 3 (city-roads hash moved for the added drive track), `ModelKindTableTests` 28 (trailer prefix
  in the old-record helpers) and the city-loading sweep passed (1563 passed, 5 skipped for Filament). Five builds 0
  warnings. Wire hash stays `f386bca3fc14` and door fingerprint stays `afa3bf98cd2f` (no app source changed).
  `PhysicsBoundary/traffic.tsv.gz` is regenerated in its own last commit: 23,772 -> 23,820 data rows, mover 388
  Tunnel truck on the loop, new mover 389 48 ft dry van (wheels `-`), Tunnel car and six following movers renumbered
  with identical data, old mover 397 driver of Twin-turbo Duramax 17 gone, and seven other cars changed later in the
  minute after reacting to the truck (largest moves: Twin-turbo Duramax 17 98.6 m, Flat-four 8 68.3 m, Southgate van
  49.1 m, Dirt bike 47.6 m, Mid-size 16 33.8 m, Southgate mail truck 20.5 m, Sedan north block 0.4 m; Compact 2 and
  Motorcycle 10 differ by 1 mm/s rounding only).
- **A vehicle on a fixed track stops for people on crossings (2026-12-23, server).** Crossings were found only on
  lane-route vehicles' lines, so the looping tunnel truck drove through people waiting at Wharf Avenue, Dock Street
  and Main Street crossings (`CrosswalkTests`: 7 walker-in-vehicle samples, all the truck). `BuildCrosswalks` now
  gives every vehicle that drives a line its crossings, walkers aside; `CrosswalkHold` already handled one with no
  lane route. The truck is the city's only track vehicle. `CrosswalkTests` 2.
- **In a junction, a car follows whatever came in from its own lane ahead of it (2026-12-23, server).** Once inside
  a junction, a car whose route changes lane across it saw nothing ahead on its own legs and drew up beside the car
  in front: with the truck stopping for people, Turbo hatch 15 stood in the Wharf/Foundry junction for a far
  crossing and Sedan, Elm Street came 1.8 m beside it (`CarFollowingTests`). `AheadOnRoute` now counts the nearest
  car that came in from the same lane and is further through. Traffic and junction classes 54 passed.
- **People keep apart across whichever of their two lines they are more beside each other on (2026-12-23, server).**
  Each pair was judged across the lower entity's line, so somebody walking at right angles to one standing was held
  back and hopped past in a tick: 0.227 m at a Rowan Street corner (`PeopleApartTests`, limit 0.2). Two on parallel
  lines are judged as before. Biggest step now 0.157 m; nearest pair 0.600 m (two radii).
- The stored traffic track (66 movers change against the first stage 9 store: walkers waiting for the truck, the
  cars behind them, cars following through junctions, and walkers stepping round each other), the people's door
  events (17,732 -> 17,645 rows: drivers park and walk home at other times) and the square's speech (another voice
  first, other lines) are regenerated for the three rules. Wire hash and door fingerprint unchanged.
- **Trailer stage 6: the trailer's air and the fifth-wheel take-up (2026-12-22, sound and physics; docs/TRAILER.md section 6 stage 6 as built).**
  `AirEvents` in Sound/Core is the deterministic valve state shared by the tractor and trailer voices; the
  tractor keeps the one reservoir and `tractor_release`, `parking` and `dryer_purge` (a bobtail
  `diesel_truck` now names `"tractor"`), while the 26 L `service_release` moves to `TrailerProfile` and
  `TrailerVoiceState` at the tandem's actual trailer-local (-0.9, 0.75, -5.081016) m, 12.396216 m behind the
  trailer nose instead of the 12 m guess. Combined port power is 49.323 dB against the old single voice's
  49.312 dB (+0.010 dB, same 10 ms half-power window 589), with every volume, orifice, muffler and clack
  unchanged. `HitchLash`/`HitchLashState` in Physics add the deadband to `TrailerFollowerState` (about 10 mm
  and 0.5 degrees, starting hypotheses; v = sqrt(2 a lash) on a drive/brake reversal, silent in steady drive)
  without moving the pose or any trailer track. `FifthWheelClunk` emits the take-up's short metallic contact
  through `ImpactAcoustics` (steel on steel, 1.00 x 1.16 x 0.0488 m plate, 14,000 kg tractor and 6,030 kg
  trailer, 4,214.68 kg reduced mass) at tractor-local (0, 1.1938, -2.627) m, riding the tractor: 81.2, 87.2,
  93.3 and 99.3 dB at 0.05, 0.1, 0.2 and 0.4 m/s. `TrailerAirTests` 4, `TrailerEntityTests` 15,
  `PhysicsTrailerFollowerTests` 8, `BusStopTests` 6 and `AirPortPlacementTests` 4 covered the split, lash and
  clunk, with the replays, guards and 4-core runs passing. Wire hash `0d69eaa551e6` -> `9179b6f3a576` ->
  `7809182a959d` -> `6fc6616a75bd`; door fingerprint stayed `afa3bf98cd2f`; no stored stream, render or track
  changed. Tests, Server, Client.Gtk, AudioLab and Windows client build with 0 warnings. `AirEvents.cs` and
  `FifthWheelClunk.cs` and `HitchLash.cs` were added to `EnginePackages/files.tsv` and
  `LibraryBoundary/files.tsv`, and `HitchLashState`, `HitchTakeUp` and `HitchLash` to
  `PhysicsBoundary/types.tsv`, by hand; Claude should rerun the surveys.
- **Falling snow is drawn as flakes, not bars (2026-12-22; docs/GRAPHICS.md section 7.3).** Cody's captures of
  `/weather snow` at night showed long, nearly flat streaks rushing to one point, like stars at warp speed. A streak
  was as long as the particle moves in the eye's integration time, 100 ms at night, and the snow front's 7 m/s wind
  made that 44 cm near the eye. The picture now streaks over that time only up to one frame
  (`RainFall.ShutterSeconds`, the client's own frame time), since the screen holds the frame and the viewer's eye
  sums the frames itself: the same flake is 9 cm, and rain keeps its look in shorter dashes. Night snow brightens
  32 per cent of the city picture round the plaza lamp and 17 in Elm Park at 1 mm/h. The rain tests (26, on the
  graphics card) passed; the client, lab and tests built at 0 warnings. Client-only: the wire hash, the door and
  engine fingerprints and every stored stream are unchanged.
- **Snow brings every map's air below freezing, and `/weather temperature` sets it (2026-12-22).** Cody's
  `/weather snow` on the city said 45 °F while snow fell. A snow front caps the world's air at -1 °C, but each map
  adds its own warmth after that cap, and the city adds 22 °C (`tools/gen_city.py`, so the winter calendar does
  not freeze its footsteps; the speedway adds 18). The cap now holds over each map's air too
  (`WorldEnvironmentSystem.GetStateForMap`), coming in at the rate the air follows the season (a tenth a second,
  under freezing in about half a minute on the city) and leaving as slowly when the front clears.
  `/weather temperature N` (or `temp`) sets the air on every map, in the player's degrees unless they say `f` or
  `c`, from -40 to 50 °C, held over fronts and the maps' own warmth until `/weather auto`. The guards (203), the
  replays (38) and the 4-core replays (38) passed, and the sweep by subject (weather, snow, rain, litter, the
  world editor, the staff gate, the commands) 621 with 5 skipped, with one client-audio litter test failing under
  two runs at once and passing alone (12 of 12). Five builds at 0 warnings. The wire hash stays `87ae9c384f6f`
  (server-only change); the door and engine fingerprints do not move; no stored stream or render changed.
- **Snow step 5: tyres on leaves (2026-12-22; docs/SNOW_AND_TRACTION.md section 3 as built).** Each tick the
  server, and each frame a client, rolls every vehicle's wheels over its own copy of the litter layer
  (`LitterField.Roll`, from `LitterSystem.Roll` and `ClientAudioSystem.RollLitter`), with the tread widths that
  press snow (`SnowFootprints.TreadsOf`). The layer's step takes the pressed ground: in a dry cell a quarter is
  thrown aloft above the lift threshold and half the rest is broken for good; wet leaves are pressed, not broken.
  One car at a walk breaks 4.9 % of an 8 m cell's cover, thirty leave 22 %; at 20 m/s a pass throws 0.37 of what
  a walk breaks and breaks 0.55. Where a vehicle's wheels press dry leaves now is its contact, and `MovingLitter`
  hears the two strongest in two new slots, driving the unchanged `LitterSynth` at a footstep's heel speed and
  2,200 clicks per square metre pressed (the economy car at 10 m/s on full cover: 7.8 m²/s, 17,160 clicks a
  second). On the city a car up either Main Street lane is heard at `/tp 7.5 30.0 0.2` by the kerb's leaves.
  The guards (203), the replays (38) and the 4-core replays (38) passed before the merge with main, and the sweep
  by subject (litter, snow, client audio, weather, driving sounds, the server) 411 with 5 skipped; after it the
  guards with the litter and trailer classes passed 300 with 2 skipped. Five builds at 0 warnings. Wire hash `0d69eaa551e6` -> `87ae9c384f6f` (the server and the Windows client deploy
  together); the door fingerprint `afa3bf98cd2f` and the engine fingerprint do not move; no stored stream or
  render changed.
- **Trailer stage 8: the trailer's picture (2026-12-22, picture only; docs/TRAILER.md section 6 stage 8 as built).**
  `TrailerBody` (Graphics) draws the 48 ft dry van from `TrailerGeometry` through `TrailerPicture.Figures`
  in Client.Core: a shell and 2,722 part triangles, 2,776 in all, under the tractor's 4,600 exterior cap and
  21,212 baseline, with 24 in side posts and roof bows, corner posts and rails, crowned roof, front marker
  lamps, two fixed swing rear doors with hinges, lock rods, handles, seals and retainers, rear lenses and
  reflectors, ICC underride guard, FMVSS 108 side markers and conspicuity tape, raised landing gear, sliding
  tandem frame and mud flaps, a fifth-wheel recess and the kingpin at 6.4008 m. `MeasuredBodies.json` adds
  three liveries (trailer white 55, natural aluminium 30, fleet blue stripe 15; 314/182/104 over 600 ids) and
  materials Aluminum, Wood, Steel, Rubber and Plastic with no Glass. `TrailerWheels` builds four positions
  from `TrailerProfile`'s two dual axles (x = ±0.908 m, z = -4.458716/-5.703316 m, 0.507 m radius, 0.295 m
  width, 0.28575 m rim, two tyres each, Budd rims), and `ClientGraphicsSystem` gains a trailer branch keyed
  by `TrailerComponent.Preset` that draws the body at the wire pose, adds mounted parts, wheels, livery by id
  and `TyreMarks` (60 quads over 5 m measured). `TrailerBodyTests` 10, `TrailerWheelsTests` 2 and
  `TrailerPictureTests` 4 passed with 1 graphics shadow test skipped here; `MeasuredBodyTests` 503,
  `BodyPartsTests` 1529, `ImportedBodyTests` 208 (15 skipped), `TractorTests` 11, `VehicleWheelsTests` 18,
  `RimStylesTests` 104, `PaintsTests` 5, `ModelKindTableTests` 28, `BusNightPictureTests` 3 (1 skipped),
  `CarLightsTests` 14 (2 skipped), `MaterialNameTests` 5, `EnginePackagesTests` 23, `LibraryBoundaryTests`
  14, `EmitterStreamReplayTests` 20, `SpokenLinesReplayTests` 7 and `RenderFingerprintTests` 19 passed; the
  final broad run over every class touching the changed types and the guards was 2,919 total, 2,833 passed,
  86 skipped, and the 4-core replays passed 39 (`DrivingReplayTests` 7, `RailReplayTests` 2,
  `MovementReplayTests` 20, `PhysicsCrossMachineTests` 9, `PeopleReplayTests` 1). Wire hash
  `212d7f7c18d6` and door fingerprint `afa3bf98cd2f` are unchanged; no stored stream, render or track was
  regenerated. Tests, Server, Client.Gtk, AudioLab and the Windows client build with 0 warnings. No display
  or graphics card is present here (Vulkan found no device, OpenGL found no X display), so no lab stills were
  drawn or seen.
  `OpenFPS.Graphics/TrailerBody.cs`, `OpenFPS.Client.Core/TrailerPicture.cs` and
  `OpenFPS.Client.Core/TrailerWheels.cs` were added to `OpenFPS.Tests/EnginePackages/files.tsv`, and the two
  Client.Core files to `OpenFPS.Tests/LibraryBoundary/files.tsv`, by hand; Claude should rerun the surveys.
- **Trailer stage 4: the trailer's tyres and voice (2026-12-22, sound; docs/TRAILER.md section 6 stage 4 as built).**
  `TrailerProfile` is complete: two tandem dual axles on `TrailerGeometry`'s 295/75R22.5 tyres, eight
  tyres at four dual positions, and a 94.03 dB level derived as 85 + 10 log10(8) from its
  `TruckOnAsphalt` tyres, with no engine, gearbox, horn, cabin, body resonator or air.
  `TrailerVoiceState : PhysicalVoiceState` renders the eight tyres through
  `VehicleSynth.Tyre`/`TyreVoice`, taking speed, surface, water and tread phase from the trailer's
  four wire wheels, with `WetTyres` spray and `WheelStrikes` seeded for the trailer entity's own
  wheels; `VoiceBuilds` makes it off the placement thread, `FmodAudioProvider` runs it in the
  physical branch with `PhysicalKey="trailer:dry_van_48"` and empty `EngineKey`, and `AudioWorld`
  ranks it as a machine (never an engine, no engine budget), prepares its voice ahead, gives
  `RoadStrikes` a `TrailerGeometry` wheel layout and sends it down the physical path. The trailer
  alone at 20 m/s measures RMS 93.59 dB SPL, peak 106.19 dB at 1 m (76.09/88.69 dB at 7.5 m) with
  bands 57.2, 66.4, 76.3, 83.2, 90.5, 87.9, 83.9, 77.1 and 69.9 dB and strongest peak 609.4 Hz at
  84.6 dB; at 30 m/s it is 98.86/110.61 dB. Wire wheels at 20 rad/s against a 40 m/s fallback give
  84.88 dB SPL and a 304.7 Hz tread peak, and 2 mm of wheel water raises it to 89.95 dB.
  `diesel_truck` goes from 18 tyres to 10, so the bobtail loses 10 log10(18/10) = 2.5527 dB
  (95.0000 from 97.5527 dB) while ten plus the trailer's eight sum back to 97.5527 dB; its approved
  cruise moves to 97.4/94.6/89.7 dB from 97.4/95.2/90.4 dB at 1531 rpm. `SoundCards.Of(TrailerProfile)`
  classifies the trailer (CNOSSOS 3, `tyre-c3`, no engine card), and `ratchet.tsv` is unchanged
  because no failing state changed status. `TrailerVoiceTests` 6, `TrailerEntityTests` 11,
  `ModelKindTableTests` 28, `FanClutchAndRollingNoiseTests` 12, `SoundCardsTests` 10,
  `CityFleetVoiceTests` 1, `PresetHalvesTests` 10, `LoudnessWorkingDistanceTests` 28,
  `EngineTableCacheTests` 9, `TyreAndTurboTests` 19, `TractorTests` 11, `CarFrontTests` 6 (1
  existing skip), `WorldEditorPhase2Tests` 21 and the other sound, vehicle, physics and guard classes
  passed; the guard classes and all named replays passed with the replays re-run on 4 processors.
  Wire hash `2bc905ce41dc` -> `988a8d8eb329` -> `02e0651ce806`; the door fingerprint stayed
  `c3ce9bcdd8bc`; no stored stream, render or track changed (the 9 emitter streams, spoken lists,
  render fingerprints, drive/rail/walk/traffic/people tracks all stayed byte-identical). Tests,
  Server, Client.Gtk, AudioLab and the Windows client build with 0 warnings.
  `OpenFPS.Audio/Fmod/TrailerVoiceState.cs` was added to `EnginePackages/files.tsv` and
  `LibraryBoundary/files.tsv` by hand (Claude should rerun the surveys).
- **Trailer stage 5: the empty box body and shell recipe (2026-12-22, sound; docs/TRAILER.md section 6 stage 5 as built).**
  `TrailerBodySpec` is the 48 ft dry van's empty box: flat aluminium sides and roof at the 24 in post and
  bow spacing, the 10 in oak floor on 12 in crossmembers, fitted panel loss 0.02 and the open cavity's
  Sabine axial modes (60.3/66.2 Hz, 0.666 s T60 from the plywood lining; 0.222 s at 0.45 absorption by the
  same law). Modes come from `PanelAcoustics.Modes`/`RingSeconds`, 16 strongest: sides' lowest 59.5 Hz at
  1.839 s, floor's 1595.1 Hz at 0.043 s. `TrailerBodyResonator` carries the same two-pole bank as
  `BodyResonator` without editing `VehicleBody.cs`, which is a door model source; `TrailerProfile.Body`
  holds the spec and `TrailerVoiceState` builds it off the placement thread, drives it from the rolling
  tyres and wheel strikes, and adds it with a writable `BodyMix`. The trailer alone stays 93.59/106.19 dB
  at 1 m (76.09/88.69 dB at 7.5 m); with the body it is 93.65/106.05 dB (76.15/88.55 dB), bands 58.6,
  66.7, 76.4, 83.2, 90.5, 88.1, 83.9, 77.1 and 69.9 dB, strongest peak 609.4 Hz at 84.6 dB, and a strike
  leaves the box ringing after the 0.25 s strike ends. `VehicleBodyShell.ForTrailer`/`SpecOf(TrailerProfile)`
  is the closed box from 1.0668 m underside to 4.1148 m roof, 2.5908 m wide and 14.6304 m long, `Panel`
  and roof aluminium, `Floor` oak, no glass, four dual tyre contacts and the drum point at 2.6924 m inside
  the empty box; `SpecOf` takes `TrailerProfile` because `TrailerGeometry` is static, and the shell is not
  wired into `VehicleShells`/`VehicleShadow` yet. `VehicleBodyTests` 25, `VehicleBodyShellTests` 14 and
  `TrailerVoiceTests` 8 passed, with the guards and replays. Wire hash `212d7f7c18d6` -> `67dc31f5febe` ->
  `7c6a37e7a4d8` -> `0d69eaa551e6`; the door fingerprint stayed `afa3bf98cd2f`; no stored stream, render or
  track changed. Tests, Server, Client.Gtk, AudioLab and the Windows client build with 0 warnings.
  `OpenFPS.Sound/TrailerBodySpec.cs` was added to `EnginePackages/files.tsv` and `LibraryBoundary/files.tsv`
  by hand (Claude should rerun the surveys).
- **Loose snow slows a car and deep snow stops it (2026-12-22, physics; docs/SNOW_AND_TRACTION.md step 4).**
  `SnowSinkage` (Physics) is CRREL's shallow snow model (Report 95-7, 1995), used instead of Bekker's law because
  Wong's constants are not open. A tyre sinks until the snow under it reaches a final density set by its pressure
  (the report's table); a leading tyre pushes 13.6041 (ρ0 w a)^1.26 N over the arc it sinks, 186 N where the report
  measured 175; a tyre in the rut ahead pays 0.0475 of its load, a third 0.0246; once the deepest tyre has sunk past
  the ground clearance the underbody ploughs by the same law, 860 N for the report's Jeep against 734 and 770
  measured. `SuspensionSpec.GroundClearanceMetres` is new: car 165 mm, sports 135, pickup 225, from the ride-height
  table; trucks, buses and racers are stand-ins. `WheelDynamics` works the drag out once a step from each wheel's
  loose snow and slows the body by it without ever pushing it back, so a push the drag outweighs leaves the car
  stuck. The loose snow is the bed's less what a lane has pressed, none under ice (`SnowTracks.LooseAt`,
  `LooseUnder`, `SnowLying.LooseAt`); a driven car reads it under the open sky, traffic at the cell each wheel last
  pressed. On the economy car, 10 cm of powder takes 364 N (3.2 % of its weight) and 50 cm stops it. Loose snow's
  own grip, ice near 0 °C, feet, the trailers, the carts and traffic held to a line are not yet. With no snow
  nothing is worked out, so the replays and stored streams are as they were. `SnowSinkageTests` 7 passed, with the
  guards, the replays (also on four cores), a sweep of the snow, wheel, driving, traffic, vehicle, weather and
  footstep classes (844 passed), and five builds at 0 warnings. Wire hash `a16bf07304c2` -> `55f6cdd434af` (server and Windows
  client deploy together); the door fingerprint is unchanged at `afa3bf98cd2f`. The engine fingerprint moves
  (`WheelDynamics` is one of its sources), so each client builds its engine tables once again; they come out the
  same.
- **Wheels and feet pack the snow (2026-12-22, environment; docs/SNOW_AND_TRACTION.md step 3).** `SnowTracks`
  keeps metre cells where something pressed: per bed, the share of the snow packed, the share a thaw wetted and the
  share a frost refroze. Each pass presses a hundredth of the loose share left (26 % after 30 passes, 95 % after
  300); each wheel or foot rolls over the cells between its samples, so a far car sent five times a second presses
  as one sent every tick, and a move faster than 120 m/s presses nothing. New snow buries the presses, a thaw wets
  the packed snow, a frost freezes it in the share the bed's held water freezes, and a bare bed clears them. A cell
  reads Ice where its ice outweighs its snow: two hours of snow at -5 °C, 300 passes, three hours at +2 °C and
  twelve at -8 °C leave the lane Ice and the snow beside it Snow, the black ice. `SnowFootprints` (Models) gives a
  vehicle's wheels and a walker's one point; riders, players in the air and trailers press nothing. By Cody's
  decision 2, the server presses its own copy after the traffic each tick for its tyres, and each client presses
  from the states it is sent; nothing new crosses the wire, and fed the same states the two copies match to four
  places. Footsteps, landings, the ground's answer and a driven car's tyres read the cell under them through
  `SnowLying.At`; traffic reads the cell its wheel last pressed. With nothing lying nothing is pressed, so the
  replays and stored streams are as they were. `SnowTracksTests` 8 passed, with the guards, the replays (also on
  four cores), a sweep of the snow, weather, driving, traffic, footstep, ground and client world classes, and five
  builds at 0 warnings. Wire hash `bfaff979a64b` -> `a16bf07304c2` (server and Windows client deploy together); the
  door fingerprint is unchanged at `afa3bf98cd2f`.
- **Trailer stage 3: traffic extents, the trailer map field and the turn refusal (2026-12-22, server; docs/TRAILER.md section 6 stage 3 as built).**
  `DemoVehicle` gains `FrontMetres`/`RearMetres` derived at spawn from the profile length and updated from
  `TrailerGeometry` while hitched (4.25 / 16.343 m for `diesel_truck` with the 48 ft van); following, route
  gaps, junction line stops and crosswalk `Reach`/`Stand` (with new front-extent `ReachFront`/`StandFront`)
  use the extents instead of a symmetric half-length. `VehicleData.TrailerPreset` is appended after `Route`,
  spawn attaches it through `AttachTrailer` (unknown presets logged and refused; a shuttle naming one loads
  bobtail with one warning; a closed route loads with its trailer), and `tools/gen_city.py`'s `car()` writes
  it only when asked; `city.json` and both place maps regenerated byte-identical. `MapManager.DestroyEntity`
  removes a tractor's trailer through `VehicleSystem.OnEntityDestroyed`, and `VehicleSystem.Trailers`'s
  follower field is `_follower`. `TrailerExtentsTests` 6, `TrailerMapTests` 4, `TrailerEntityTests` 11,
  `TrafficRuleTests` 19 and the guards passed; the wire hash moved `2bc905ce41dc` -> `5476ce3d1ceb` (server
  and Windows client deploy together), the door fingerprint stayed `c3ce9bcdd8bc`, and no stored track,
  stream or render changed.
- **The ground reads the snow (2026-12-22, environment; docs/SNOW_AND_TRACTION.md step 2).** Over a centimetre
  the snow lying is the surface under the open sky: Snow, or Ice where the ice outweighs it. `SnowGround` and
  `SnowLying` (in `SnowPack.cs`) give each bed's top; the road bed is the table's carriageway, and Snow and Ice
  are `Frozen` in the material table, which buries the leaves. The client swaps the tops into
  `WorldWeather.Snow` on each world update; the server's `SnowSystem` keeps them per map. A roof is a static hit
  within 100 m of one ray cast up, so nothing lies indoors, under a deck or on water. Footsteps and landings read
  it before the leaves; the ground's answer reads it at the bounce point (reflected treble 0.60 off bare
  concrete, 0.19 off snow, about 10 dB less; unchanged under a roof); a driven car's tyres take the Snow or Ice
  surface and grip, while the road water on them is still the ground's. Traffic takes the road bed's top with no
  sky test, as its road water does. The old stand-in that turned steps to Snow in any cold precipitation is gone.
  Ice footsteps play Tile, unheard. The trailer's wheels, the carts and the picture are not done yet. With nothing
  lying nothing changes: the replays and stored streams are as they were. `SnowGroundTests` 7 passed, with the
  guards, the replays (also on four cores) and a sweep of the weather, ground, footstep, material and vehicle
  classes. Wire hash `5476ce3d1ceb` -> `bfaff979a64b` on main (server and Windows client deploy together); the door
  fingerprint is unchanged.
- **Trailer stage 2: the trailer entity, wire and driven hitch (2026-12-22, physics; docs/TRAILER.md section 6 stage 2 as built).**
  `TrailerComponent` (`Preset`, `TowedById`) is appended to `EntityDefinition` after `LoadKg` and copied
  by `EntityDefinitionFactory`. `ModelSynth.Trailer` gets a `trailer` row (Body `Rolls`, working distance
  7.5 m) and a minimal `TrailerProfile` (`dry_van_48`, 48 ft geometry, eight truck tyres, provisional
  94 dB, no voice); vehicle lookups return null for it and `TrailerPreset`/`KnownTrailerPreset`/`Trailer`
  resolve it, while `AudioWorld` and `VoiceBuilds` keep it silent until stage 4. `VehicleSystem.Trailers`
  attaches a trailer as its own solid NPC entity at the coupled pose, keeps one follower per pair by
  world, steps after the tractor for both driven and closed-route traffic, adds it to the tractor's
  aboard list, resets at spawn and teleport, refuses a second trailer and a shuttle, writes transform,
  velocity and four wire wheels, and logs an overlap with another solid (the stage's deliberate limit).
  `TrailerEntityTests` 10 passed; the entity, vehicle and guard classes and the new
  `city_trailer_turn.tsv` trailer replay case (305 ticks, 10.2 s) passed (16 with
  `DrivingReplayTests` and `PhysicsCrossMachineTests`). Wire hash `bbd007506de3` -> `0c9a631d3e30` ->
  `2bc905ce41dc` (server and Windows client deploy together); the door fingerprint stayed
  `c3ce9bcdd8bc` and no existing stored track, stream or render changed.
- **The tractor (2026-12-22, graphics, docs/GRAPHICS.md "Stage 6, the tractor, as built").** The `diesel_truck`
  preset now draws its own long-nosed American conventional tractor, an Anvil 1987 model with a 1.524 m flat-top
  sleeper on the profile's 8.5 m x 2.5 m x 2.85 m box and its +3.5 m front and -2.352/-3.648 m tandem axles.
  `MeasuredBodies.json` adds the `tractor` outline, a `truck` body class on Anvil, the stack height/offset from
  the profile, a side stripe band and cited sources (Freightliner FLD 120 launch/FLD SD, Kenworth Heavy Duty Body
  Builder Manual 2012/2015, Peterbilt March 2015, Tramec Sloan/Automann air tanks, Phillips/Tectran air coils,
  FMVSS 108, Accuride/Alcoa 22.5 in wheel drawings, Tire & Rim Association 13.2 in dual spacing, SAF-HOLLAND
  fifth wheel); estimates and current/later sheets are marked. `BodyParts.Truck.cs` adds 18 part kinds for the
  visor, split divider, five amber roof lamps, arm mirrors/grab handles/steps, frame rails, deck, fifth wheel and
  brackets, two strapped 100 gal tanks, two air tanks, battery box, stack, air cleaner, three coiled gladhands,
  mud flaps and quarter fenders; the chassis spine and rear cap are underbody dark. The truck has a new livery
  pair chosen by id, 60% fleet white and 40% owner operator with the id's popular paint and a gold-cream side
  stripe; `RimKind.Budd` draws 22.5 in disc wheels with five hand holes, ten lug nuts and a bright hub cover, and
  the tandem's duals draw as two tyres per side with the 13.2 in minimum dual spacing. Exterior parts total
  4,542 triangles against the 4,600 bus budget; the whole tractor is 21,212 triangles against its new baseline.
  Tests: `BodyPartsTests` 1,529, `MeasuredBodyTests` 503, `TractorTests` 11, `RimStylesTests` 104,
  `VehicleWheelsTests` 18, the other picture classes and guards passed (2,493 passed, 34 skipped in the final
  broad run; five guard groups 197 passed; env-4 replays 37 passed). `OpenFPS.Graphics/BodyParts.Truck.cs` was
  added to `OpenFPS.Tests/EnginePackages/files.tsv` by hand. Picture only: no wire, physics or sound source changed,
  so the wire hash (`1e041280f40a` on its base) and the door fingerprint `c3ce9bcdd8bc` are unchanged by it; no
  stored stream/render regenerated. Lab stills drawn after the run (front three-quarter, flank, back of the cab, and
  a transit bus) show the long square bonnet with its grille between rectangular lamps, door mirrors, the flat-top
  sleeper, the tank under the door, the stack behind the cab, bare rails with the fifth-wheel plate, Budd wheels on
  both tandem axles, mud flaps and tail lamps; from the side the bus's rear duals show their outer tyre.
- **Trailer stage 1: geometry and follower (2026-12-22, physics; docs/TRAILER.md section 6 stage 1 as built).**
  `TrailerGeometry` holds the 48 ft dry van's figures with their sources, the tractor kingpin offset and lead
  and the minimum steady radius; `TrailerFollower` advances the trailer heading from the actual kingpin path
  with eight fixed explicit-midpoint substeps and a ±90 degree articulation clamp, and outputs the body
  centre and velocity, tandem centre, four wheel positions and wheel spin rate. Tests agreed with the
  offtracking table at 12, 15, 20 and 25 m, the 11.475756 m minimum (tandem radius 0.0631 m), reverse
  divergence (1.4354 s e-fold at 8 m/s) and clamp at 7.6333 s, reset at any pose, the 1/30 s city turn
  against a 1/3000 s reference (3.705e-4 rad), and bit-identical repeated runs. `PhysicsTrailerGeometryTests`
  1 and `PhysicsTrailerFollowerTests` 7 passed; the guard and boundary classes and all replays passed.
  `OpenFPS.Physics/TrailerGeometry.cs` and `TrailerFollower.cs` were added to `EnginePackages/files.tsv` and
  `LibraryBoundary/files.tsv` and their types to `PhysicsBoundary/types.tsv` by hand, and both surveys, rerun,
  agree with them. Tests, Server, Client.Gtk, AudioLab and the Windows client build with 0 warnings. Wire hash
  `1e041280f40a` -> `bbd007506de3`; the door fingerprint did not move and no stored stream or render was
  regenerated.

## 2026-12-21
- **The cabins (2026-12-21, graphics, docs/GRAPHICS.md "Stage 6, the cabins, as built").** `MeasuredBodies.json`
  gains a `cabins` table of twelve classes (front/rear H-points, bench or bucket rows, cushion and back sizes, head
  restraints, dash top/depth, wheel diameter/rake/centre, mirror, shifter and parcel shelf from published SAE
  J1100 interior dimensions and period spec sheets, with estimates marked) and a `cabinTrim` palette/finish table
  from period US order guides and Physically Based roughness ranges. Five slots follow `Badge` (`Seat`, `Dash`,
  `Carpet`, `Headliner`, `Wheel`), never livery-painted, each with a colour-keyed textured coat chosen per vehicle
  id and shared geometry per body/make. `BodyParts.Cabins` builds seats, dash, console, vents, door cards that move
  with doors, torus steering wheel with spokes and hub/airbag pad, top-centre mirror, carpet, headliner and parcel
  shelf inside the loft; imported bodies without cabins (sports, compact, pack_sedan, pack_hatchback, pack_wagon,
  pack_pickup, pack_coupe, pack_sport, ae86) fit the same pieces from their baked skin, the AE86 right-hand drive,
  while Hellcat, Cadillac, van, buses and step-van saloons keep their own interiors and the bake is untouched.
  Cabin pieces are under 3,000 triangles (built 1,508-2,496; imported 1,484-2,300), the exterior parts guard now
  excludes cabin pieces at 1..4,600 and a cabin guard holds 0..2,999; total triangles stay under 1.6 times the old
  baseline. `BodyPartsTests` 1,498, `MeasuredBodyTests` 490 and `ImportedBodyTests` 208 (15 skipped) passed
  together (2,196 passed, 15 skipped), 139 other picture classes passed (11 skipped), the full guard list passed
  (`LibraryBoundaryTests`/`EnginePackagesTests`/`PhysicsBoundaryTests`/`ModelKindTableTests` 70,
  `MaterialNameTests`/`OneConstantPerLawTests`/`MapScopedStateTests`/`WorldWireBytesTests` 18,
  `EnvironmentWireBytesTests`/`RicochetTableTests`/`VoiceIdBandTests`/`VoiceRegistryTests` 40,
  `VoiceStopTests`/`BinauralStagesTests`/`ReverbBusPanningTests`/`RenderFingerprintTests` 42,
  `EmitterStreamReplayTests`/`SpokenLinesReplayTests` 27) and the replays with `DOTNET_PROCESSOR_COUNT=4` passed
  (`DrivingReplayTests` 6, `RailReplayTests` 2, `MovementReplayTests` 20, `PhysicsCrossMachineTests` 8,
  `PeopleReplayTests` 1); `OpenFPS.Graphics/BodyParts.Cabins.cs` was added to `EnginePackages/files.tsv` by hand
  (Claude should rerun the surveys). Tests, Server, Client.Gtk, AudioLab and the Windows client build with 0
  warnings. Wire hash `7a29cb65cacc` and door fingerprint `90de782fe5a3` unchanged; no stored stream or render
  regenerated; no stills drawn without a display.
- **Snow lies (2026-12-21, environment; docs/SNOW_AND_TRACTION.md step 1).** Snow that falls now lies, on the open
  ground and on the roads, and settles, melts, holds its melt water and refreezes into a crust by published laws
  (Hedstrom and Pomeroy, Hock's degree-days, Anderson's settling, HBV's refreeze). A bare road melts the first 2 mm,
  and until there are ploughs a road is clear a day after its deepest. The roads' water and the ground water now take
  what drains out of the snow, so a thaw wets the streets; with no snow lying they are as before. `/weather` says the
  snow lying, its feel and the roads. Nothing hears it yet; step 2 gives the ground its snow. Snow set by
  `/weather snow` no longer counts as rain (it had wetted the roads, the fire's fuel and the leaves). The pack is
  appended to the world update: wire hash 94a033c9b3d2 to 1e041280f40a, so the server and the Windows client deploy
  together. The door fingerprint does not move.
- **The semi truck is a long-nosed tractor (2026-12-21, physics and sound).** Cody chose the American look. The
  `diesel_truck` profile is 8.5 m long on its old axles (it was 6.4 m with its wheels outside both ends), 2.85 m to
  the roof, a day cab 120 in bumper to back of cab with a flat-top sleeper behind it. The engine is under a bonnet
  (`EngineBaySpec.LongNose`), heard ahead of the truck as a car's bay is, and the stack stands behind the sleeper.
  A body can now declare how long its nose is (`VehicleBody.NoseLengthM`), so the cab sits behind the bonnet. The
  truck's cruise rose 0.5 dB in the middle band and 0.6 dB at the top. Wire hash 7a29cb65cacc to 94a033c9b3d2.
- Heard by Cody: cars and lorries passing on Main Street and Foundry Street with Sean's traffic fixes (2026-12-21,
  "everything seems to sound fine"). His client log of that walk (17:18 to 17:27, 552 s) had no starved voice, no late
  mixer block, no stuck sound and no recording that failed to start; the mixer averaged 47 % and peaked at 74 %.
- **Tyres have a section (2026-12-21, graphics).** `Wheels.Geometry` draws each sidewall as six rings along a
  tyre's cross-section, widest near mid-height and rounded at the shoulder into a crown 0.8 of the section wide,
  with normals square to that curve, instead of one flat ring. Cody's F9 pickup on 21 December had tan tyres: the
  rubber is carbon black (0.023) and the lab drew the same tan on that day (sidewall 85,82,69 against the game's
  80,76,63): the low sun behind the eye lit the flat sidewall as one even face. The shoulder now catches the light
  and the lower bulge goes dark (34 against 48 in sRGB). +480 triangles a wheel. Wire 7a29cb65cacc and the door
  fingerprint unchanged. docs/VEHICLE_FLEET.md: the tractor body as step 9, its layout and a trailer as
  decisions 4 and 5.
- **The makes: 17 names, grilles, emblems, wordmarks, trim and bonnet ornament (2026-12-21, graphics,
  docs/GRAPHICS.md "Stage 6, the makes, as built"; docs/VEHICLE_FLEET.md section 2 with emblem checks and model
  names).** `MeasuredBodies.json` gains `makes` (17 makes in Openfield Motors with body classes, sale years,
  grille pattern/bars/depth/surround, 1980s/1990s trim and bumper habits, emblem shape, enamel paint, wordmark
  style and luxury ornament flag), `bodyClasses`, `policeMake` and `police` preset flags, plus ten enamel paints.
  Each vehicle picks a make from those that build its body's class and sell in its year, by `Paints.Unit(id)`,
  the same id always the same make; police presets use Hartwell; `park=PRESET:BODY:MAKE` forces a make and the
  client caches by `(preset, body, make)`. `BodyParts` builds six grille patterns in the existing opening with
  bar count and depth from data; chrome emblems with enamel inlays in the new `Badge` slot appended after `Trim`
  (never livery-painted), on the grille or nose and the rear plus pre-1980 wing badges; raised chrome wordmarks
  from a 26-letter stroke font in code; make chrome/black trim on windows, belts, grille surround and bumpers
  where the body leaves them, luxury chrome plus a bonnet ornament; emblems and wordmarks are at most 458 triangles
  a car. The 11 new bodies' totals rise from 13,594 to 14,304 (`saloon1984`), 12,678 to 13,226 (`landau1984`),
  10,994 to 11,876 (`hatch1983`), 12,886 to 13,344 (`estate1985`), 13,362 to 13,794 (`pickup1982`), 13,402 to
  14,304 (`police1986`), 13,074 to 13,832 (`aero1995`), 11,738 to 12,176 (`compact1995`), 11,094 to 11,532
  (`coupe1995`), 12,882 to 13,366 (`minivan1995`), 13,760 to 14,268 (`pickup1995`); body meshes unchanged.
  `MeasuredBodyTests` 388 passed, `BodyPartsTests` 1,162 passed, the sound and render guards 46 passed and the
  other changed-type classes passed; the parts triangle guard rises from 4,200 to 4,400 because the transit bus
  parts reach 4,346. Wire hash 7a29cb65cacc and door fingerprint 90de782fe5a3 unchanged; no stored stream or
  render regenerated; no stills drawn without a display.
- **Sean's traffic notes of 2026-12-20 answered (2026-12-21, sound; docs/LIBRARY_CHANGES.md "Not yet tagged").**
  A vehicle's own sound is carried out of its body from where its line to the ear last leaves the shell grown by
  the source clearance (`VehicleShells.Outside`): the lorry's stack heard through its back from behind and the
  pickup's grazing tailpipe (0.81 at one bearing, clear a degree either side) are clear from every bearing
  (`VehicleBodyShellTests`, `VehicleShellSceneTests` with Steam Audio: worst 1.00 over 180 bearings). An intake or
  engine voice let go before it primed is done at once (`TapHandBackTests`), a voice's model is built as a Query
  job ahead of a load's queue (`VoiceBuildQueueTests`), and the render cache clears other builds' door, cart and
  engine folders as the world starts (`EngineTableCacheTests`). The plan gains
  a host's own sound at a place (docs/SOUND_LIBRARY_BOUNDARY.md section 24) and the backlog Sean's made nature.
  The whole-mix drops (report Part 1) did not show on the busy street with these fixes: 120 s, no drop of 10 dB
  within 0.1 s after warming and 0 late blocks in 5,626; Sean's 0.10.1 replay log is asked for. The one dip there
  (the mix about 10 dB down for some seconds, none with shells off) is the lab's ear inside a bus: the ear (x 7,
  z 121) is 0.5 m into the Main Street and Foundry Street junction, a bus turning right drives over it, and an ear
  in a body hears the street through its panels. The ear has no body for traffic to stop for. Wire hash
  7a29cb65cacc and the door, cart and engine table fingerprints unchanged; no stream or render regenerated.
- **Woodgrain and pop-up lamps (2026-12-21, graphics, docs/GRAPHICS.md "Stage 6, woodgrain and pop-up lamps").**
  The 1980s estate's woodgrain is drawn with the Wood texture's grain in its own colour. The 1995 coupe's and the
  AE86's pop-up lamps lie closed by day and rise in body-colour pods when lit; the AE86's model stood them open and
  the bake now closes them (Vehicles.bin.br format 2). The imported-body pictures force their imported body, which
  five presets no longer chose for the pictures' ids.

## 2026-12-20
- **The builder's finer shape: gaps, recessed lamps, creases, arch lips and frit bands (2026-12-20, graphics,
  docs/GRAPHICS.md "Stage 6, the finer shape, as built").** Every built body gains: 4 mm dark `Trim` shut lines
  round doors, bonnet, boot/tailgate and a right-rear fuel flap (attached to opening doors, cut at the wheel arch);
  end caps cut at each visible lamp with a dark pocket, 8/12 mm recessed lens, reflector 24 mm behind it, 18 mm
  chrome bezel before 1987 and 12 mm body-colour bezel from 1987, with 1990s rounded ends sweeping the lens on
  the plan curve and hidden coupe pop-ups unchanged; split shoulder and belt normals by duplicating those ring
  vertices; a 14 mm arch lip up to 8 mm proud on every wheel arch (chrome before 1980, `Trim` after); and 40-60 mm
  black frit bands on windscreens and back windows from 1990 (none on the 1980s). Lamp anchors moved 0 mm and
  glass tint/cabin view are unchanged. The 11 new outlines total 1.12-1.19 times their old triangles (e.g.
  `saloon1984` 11,880 -> 13,594, `aero1995` 11,188 -> 13,074, `pickup1995` 12,148 -> 13,760); `BodyPartsTests` 968
  and `MeasuredBodyTests` 287 passed, other changed-type classes passed, guards 46 passed; wire hash
  7a29cb65cacc and door fingerprint 90de782fe5a3 unchanged; no stored stream or render regenerated; no stills
  possible without a display. Seen in stills: mounted parts lost half their faces in the picture (a corner's
  normals given to shared vertices); drawn three vertices a triangle now, so shut lines, mirrors, handles and bezels
  are whole.
- **The 1990s fleet bodies, body-colour bumpers and the era mix (2026-12-20, graphics, docs/GRAPHICS.md
  "Stage 6, the 1990s bodies, as built").** Five built outlines from docs/VEHICLE_OUTLINES.md part A:
  `aero1995` 5.00 m/2.78 m wheelbase, `minivan1995` 4.85/2.92 (listed on no preset; `v6` previews it in the lab),
  `compact1995` 4.40/2.55, `coupe1995` 4.35/2.43 (hidden 165 x 100 mm pop-up lamps at s = 3.05, closed cover the
  body-colour bonnet) and `pickup1995` 5.55/3.45 (regular cab, 2.44 m bed). Corrected from the sheets to keep
  their class: the aero's back window/B-pillar/doors (boot 0.51 m, back window 0.70 m at 61.5 deg, doors
  1.33/1.17 m), the minivan's quarter window under the top line, the compact's back window/B-pillar/doors
  (boot 0.40 m, back window 0.44 m at 48.4 deg, doors 1.27/1.16 m), the coupe's door (1.55 m) and the pickup's
  nose height (1.17 m for its lamps). Composite and wide tail lamps use the existing fittings boxes; `"painted":
  ["Bumper"]` makes the 1990s bumpers take the vehicle's paint while older bodies keep their livery bumpers.
  Preset lists now weigh 45 % 1980s, 40 % 1990s and 15 % kept import (counting the 1980s Cadillac and AE86
  imports with 1980s; `v8_mild` has no 1980s coupe and keeps 60 % modern Mustang; `powerstroke73`/`duramax_compound`
  keep the 1999 generic pickup at 15 %); `diesel_i4` keeps its smaller fit. `MeasuredBodyTests` 152 passed,
  `BodyPartsTests` 632 passed, the sound and render guards 46 passed; wire hash 7a29cb65cacc and door fingerprint
  90de782fe5a3 unchanged; no stored stream or render regenerated; no lab stills could be drawn without a display.
- **Imported bodies keep their own mirrors, and the AE86's rear is closed (2026-12-20, graphics, docs/GRAPHICS.md
  "Stage 6, imported bodies keep their mirrors, as built").** `tools/vehicles/bake.py` marks mirror parts instead of
  dropping them: they are drawn but left out of the measured width, their glass goes to `MirrorGlass` and dark
  housings to `Trim`. The Hellcat's mirrors come off its door skins by box; its width is now 2.001 m (2.109 m with
  the mirrors), so it is drawn about 5 % narrower. The AE86's dark mark at the back, taken for TOYOTA lettering,
  was a hole where the dropped rear garnish let the spare wheel show; the garnish and plate backing are kept.
  `Vehicles.bin.br` rebaked (1.96 MB; every other width unchanged). `ImportedBodyTests` requires glass on both
  sides past the width.
- **The 1980s fleet bodies, and vehicles choosing one of their class (2026-12-20, graphics, docs/GRAPHICS.md
  "Stage 6, the 1980s bodies, as built").** Six built outlines from docs/VEHICLE_OUTLINES.md part A:
  `saloon1984` 5.26 m/2.82 m wheelbase, `landau1984` 5.10/2.745 (two-door formal roof, `Roof` slot `vinyl roof`
  coat and opera windows), `hatch1983` 4.05/2.42 (five-door), `estate1985` 4.88/2.68 (`Stripe` slot `woodgrain`
  side band and two Chrome `RoofRail` parts), `pickup1982` 5.36/3.35 (regular cab, 8-ft bed) and `police1986`
  5.32/2.92 (police livery and light bar). Their rectangular sealed-beam boxes are 200 x 142 mm (165 x 100 mm on
  the landau and hatch); the fittings still cannot recess lamps or carry vertical tail lamps above the end belt.
  Presets now carry weighted `bodies` lists (about 45 % 1980s, 55 % the kept imported body) and
  `MeasuredBody.BodyFor` picks by `Paints.Unit(id)`; `ClientGraphicsSystem` caches by `(preset, body)` and the
  lab renders `park=PRESET:BODY@...`. `MeasuredBodyTests` 105 passed and `BodyPartsTests` 372 passed, covering
  every new outline on each preset that lists it; all tests using `ClientGraphicsSystem`/`MeasuredBody` passed,
  with image-only classes skipped without a GPU. Wire hash 7a29cb65cacc and door fingerprint 90de782fe5a3
  unchanged; no stored stream or render regenerated; no lab stills could be drawn without a display.
- **The 1980s bodies corrected from the lab stills (2026-12-20, graphics).** The saloon and police saloon were
  fastbacks: back window now s = -0.50 to 0.0, roof 0.0 to 1.30, B-pillar 0.74, rear door foot round the arch.
  The landau's deck is longer (back window -0.55 to -0.20) and its opera window sits in the sail, 0.32 x 0.18 m. A
  body's own coats now win over the popular livery's paint, so the vinyl roof and woodgrain show; the estate has no
  bonnet stripe and its wood side covers every band it crosses. `MeasuredBodyTests`, `BodyPartsTests`,
  `CarFittingsTests` and `RenderFingerprintTests` passed, every CLAUDE.md guard passed (235), and the replays passed
  again with DOTNET_PROCESSOR_COUNT=4 (37). Wire hash 7a29cb65cacc and door fingerprint 90de782fe5a3 unchanged.
## 2026-12-19
- **Built bodies get mirrors, handles, trim, plates, wipers and aerials (2026-12-19, graphics,
  docs/GRAPHICS.md "Stage 6, mirrors, handles and trim on the built bodies, as built").** Five appended slots
  (`Chrome`, `Rubber`, `MirrorGlass`, `Plate`, `Trim`) with their paints and livery coats, per-body model years and
  overrides, and parametric `BodyParts` fitted on each body's own outline anchors: period mirrors, handles with
  finger recesses and front-door lock cylinders, chrome or black/rubber window, belt, drip, rocker and arch trim,
  US plates with rear plate lamps, black wipers and a front-wing aerial. Door-mounted parts swing with their door
  through the same hinge transform as its panel; nothing enters the body mesh or shadow proxy. Built bodies gain
  1,078 to 3,010 triangles. Seen in lab stills on 2026-12-20: mirror heads stood 70 to 130 mm below the belt, where
  the driver could not see them past the door; each head now stands on its stalk at the belt. Tests: `BodyPartsTests` 125 passed and a non-graphics `CarLightsTests` door-swing test;
  wire hash 7a29cb65cacc and door fingerprint 90de782fe5a3 unchanged; no stored stream or render changed.
- **Windows FMOD 2.03.09 to 2.03.16: the first car no longer freezes (2026-12-19, sound).** Sean's first car after
  FMOD started stood silent for seconds on Windows only (inbox/resonance-cutouts-2026-12-16): its own DSP clock
  stayed at 0 and it began only after waiting its setDelay start counted from zero. The Windows DLLs in `lib/` were
  2.03.09 and Linux runs 2.03.14. His probe built on Linux with only `libfmod.so` swapped froze the 40 m car in 4 of 6
  runs on 2.03.09 and 0 of 7 on 2.03.14 (waited 133,483 samples against a start of 133,599). FMOD 2.03.11 fixed
  "some calls to DSP::setDelay not respecting arguments if called quickly after playsound". The four Windows DLLs
  are 2.03.16 now; the C# wrapper stays 2.03.09. No wire, stream or render change.
- Release 0.10.1: the Windows FMOD fix, with the server, both clients and library/v0.10.1 on one commit. Wire hash
  7a29cb65cacc, door fingerprint 90de782fe5a3, cart fingerprint e4432880b7d3 and engine table fingerprint
  f0b25e2c973e, all unchanged from 0.10.0.

## 2026-12-17
- Release 0.10.0: the server, both clients and library/v0.10.0 on one commit (`Directory.Build.props`).
  docs/LIBRARY_CHANGES.md has the version's notes and WHATS_NEW.md the players'. In sound: one work pool for the
  library's threads, budgets on in the game, each room's own tail played to its end, the direct tail read on Linux,
  near engines holding their last cycle, and ids held while a start waits. In pictures: night exposure, colour and
  white balance corrected, building lamps lit only where seen, people with skin, clothes and fitted garments, six
  more car bodies, Auto backend and mouse look. On the server: input credit, autosave, sleeping maps, per-player
  interest and the safety items. 126 commits touched the library's projects since v0.9.0 (102 files, 12,765 lines
  in, 1,200 out). Wire hash 7a29cb65cacc, door fingerprint 90de782fe5a3, cart fingerprint e4432880b7d3 and engine
  table fingerprint f0b25e2c973e.

## 2026-12-16
- **A sliding door no longer jumps 12 to 17 dB partway through its run (2026-12-16, sound).** A one-off that moves as
  it plays, as a sliding door's run carried by its handle, was placed as if it stood still, and an answer for a still
  source holds only 1 m from where it was asked; 1.6 s into the run the handle passed it and the hand-rolled tracer
  took over until the worker answered again, so at City Hall's entrance the four voices of a pair of leaves rose 12 to
  17 dB for 170 ms. `OneOffSounds` now passes the one-off's own speed, as a car does (2.5 m more at 1 m/s), and a
  one-off following a body passes the body's. `MovingOneOffAnswerTests`. No wire, stream or render change.
- **A start waiting for the audio thread keeps its id (2026-12-16, sound).** At login the first step echoes waited in
  the facade's queue behind a slow audio tick, their ids went free after 30 frames, and the next echoes started under
  them ("replaced ... under one id" in the client log). `AudioEngineFacade.Holds` now counts an id handed to `Submit`
  or `PlayPhysicalSoundDirect` until the audio tick has passed it on, and asks the queue before the mixer.
  `VoiceRegistryTests`. No wire, stream or render change.
- **A quiet place no longer breaks every placement pass with the budgets on (2026-12-16, sound).** With the
  budgets on (the game's default since 2026-12-15), a listener whose place had no source for the late field had one
  candidate read from an empty list: an exception in every placement pass, after which that pass placed, filtered and
  routed no sound and applied no reverb. `StageBudgets.LateCandidates` now keeps the loudest only when there is one.
  Found by DeepSeek's headroom runs on the dry busy street; there, before and after: 14317 sounds refused a stage
  and 4 binaural slots free, against 0 and 39. No wire, stream or render change.
- **The pictures' default backend follows the graphics card (2026-12-16, both clients).**
  `ClientSettings.GraphicsBackend` and `/graphics` gain Auto, now the default, beside OpenGL and Vulkan. At the
  pictures' start Auto chooses Vulkan when the machine has a discrete graphics card and OpenGL when it has only
  an integrated one; an explicit saved or chosen OpenGL or Vulkan still wins, the existing fallback to the other
  backend stays, and an unreadable or unknown machine resolves to Vulkan. Linux reads
  `/sys/class/drm/card*/device/vendor`, `class` and the driver's memory file (`mem_info_vram_total` or
  `lmem_total_bytes`); Windows reads DXGI's adapter list with its dedicated video memory and leaves out software
  and remote adapters. `/graphics` with no word says the setting and what Auto resolved to, and both Settings
  dialogs offer Auto first. Tests: `ClientGraphicsTests` 18 passed and 1 skipped (no Filament here), plus the
  `ClientSettings` and `ClientGameSession` tests run before the commit. Wire hash `7a29cb65cacc` and door
  fingerprint `90de782fe5a3` do not move; no stream or render regenerated; no native change or new package.
- **The mixer's dropouts with the pictures on, counted (2026-12-16, AudioLab, docs/GRAPHICS.md stage 0).** The lab's
  busy street takes `blocks`: the mixer's blocks after warming and how many came late, timed through a capture of the
  mix. Pictures off 0 late in three runs; offscreen 17, 4 and 6; in a window 5, 10 and 9, of about 1880 blocks in
  40 s. No game, wire, stream or render change.
- **Mouse look and mouse buttons with the pictures on (2026-12-16, both clients).** With the pictures drawing, a
  left click in the game window captures and hides the pointer; relative mouse motion turns and looks as J, L, O
  and K do (no 45-degree snap, riding ignored, divided by the scope's power when raised, the camera when it is up),
  and the left and right buttons do Enter's and Numpad `*`'s actions. Escape, the console, a menu or dialog, focus
  loss, pictures off and leaving the game release it, said once each; nothing happens without a click, with the
  pictures off, or on Wayland. Settings adds sensitivity (0.07 degrees per count) and invert Y, saved in
  `client.json`. GTK grabs the pointer on GTK's X display (same X client as its motion and button events, warped
  back to the centre); Windows uses Raw Input and `Cursor.Clip`. No wire, stream or render change.
- **Coats and skirts fit the posed body, with no holes (2026-12-16, graphics, docs/GRAPHICS.md "Stage 7, step 3, step 6,
  fitted coat, skirt and hood, as built").** A garment vertex now moves with the body anchors around it and stays at
  least 7.2 mm outside the body it is fitted to, and takes its skin weights from the body triangle under it, so cloth
  and body bend together when walking. The body is hidden only where the garment covers it from every side, and the
  cloth material is double-sided, so a fold that turns away in a pose no longer opens a hole. On the card the coat's
  back is whole and the dark strip down its front is gone; the navy patches left on the coat's side and the skirt's hip
  are the arm's shadow on grey cloth under a blue sky. Double-sided cloth cost nothing measurable on the rainy busy
  street (GPU 7.2 to 7.6 ms both ways at night, 3.2 to 3.5 by day). The native library must be rebuilt for
  `cloth.mat`. Wire hash 7a29cb65cacc and door fingerprint 90de782fe5a3 do not move; no stream or render regenerated.
- **The late field stays live (2026-12-16, audio, docs/BAKE_AND_SCHEDULE.md "Stage 3, step 2").** Baking its ratio
  per room holds 78 % of 201 room pairs within 1 dB, but its direction comes from the same trace, and every direction
  that skips the trace is about twice as far off as two live traces are from each other (45 degrees median against
  23). The trace costs 26 ms for one source and 129 ms for sixteen, four times a second, only indoors. Cody chose to
  keep it live. The measurement is the lab's `--bake-field mode=direction`; nothing in the game changed.

## 2026-12-15
- **The traced reverb's read-back and tail build cost less (2026-12-15, audio).** The read-back and SmoothTail step
  falls from 21.885 to 14.004 ms in paired 60-run `--reverb-build reps=60 rays=8192` lab runs at the same simulation
  speed, with ReadBack (all) 5.029 to 2.678 ms, BuildDirectional 5.628 to 2.871 ms, BuildDiffuseLate 5.111 to 3.351 ms
  and BuildLate 0.886 to 0.430 ms; LateField ReadBack 4.251 to 3.119 ms and PublishAnswers 4.818 to 3.682 ms. A trace's
  build garbage falls from 7,328 to 120 bytes. The outputs stay bit-identical (ReverbBuildHashTests unchanged, replay
  hashes unchanged); the read-back and builds reuse kept buffers and transform through reference loads with the same
  arithmetic, skipping zero partitions and unused channels. Branch `reverb-readback`; docs/BAKE_AND_SCHEDULE.md.
- **Stage 2's budgets are on in the game (2026-12-15).** Cody heard `/budgets on` and found nothing lost, so both game
  heads turn the budgets on at start; `/budgets off` turns them off for the session. The lab and the tests keep them off
  (docs/BAKE_AND_SCHEDULE.md, "Stage 2, on in the game").
- **The server's `GameServer` is split into a `partial` class by the tick's stages (2026-12-15, server, docs/SERVER_PLAN.md "Alongside").** `OpenFPS.Server/Server/` holds `GameServer.cs` (fields, constructor, `Start`, `Shutdown`, `StartWorld`, `Attach` and shared helpers), `GameServer.Loop.cs` (loop, health, autosave, map weather and `Update`'s named stages `DrainCommandsAndNetwork`, `StepEditorEnvironmentAndSignals`, `StepWorldTiles`, `StepMaps`, `StepOnceASecond` and `StepBroadcast`), `GameServer.Connections.cs` (handlers, login, sessions, kick, disconnect and body teardown), `GameServer.Maps.cs` (manifests, map data, tile streaming, moving between maps and `StaticMapCache`), `GameServer.Broadcast.cs` (world-state broadcast, removals and environment), `GameServer.Sound.cs` (player sound, definitions, slides and lightning), `GameServer.Chat.cs` (chat, presence and telling) and `GameServer.Interact.cs` (the interact key and its helpers); `Program.cs` holds `Program`. Nothing changed in behaviour: every method body moved unchanged, `Update` only calls the named stages in its old order, the wire hash stayed `7a29cb65cacc`, the door fingerprint did not move, EnginePackages moved from 822 to 830 files with all other ratchets unchanged, and every GameServer test count matched the baseline.
- **Fitted garments: nonnegative skin weights, and close views aimed from the body's joints (2026-12-15, graphics, docs/GRAPHICS.md "Stage 7, step 3, step 6, fitted coat, skirt and hood, as built").**
  `Garments.SkinWeights` now keeps only positive barycentric shares before taking the four heaviest, so all garment
  skin weights are nonnegative and sum to one; negative extrapolation weights had made the fourth weight negative,
  putting Filament's vertex shader into its advanced-skinning branch, where a fourth bone index below 3 underflowed
  its loop to about 4.29 billion iterations (white or static frames) and the hood's read the unfilled 1×1
  skinning-pair texture. The garment path's body Top, Bottoms, Leather and shadow flats are bit-identical to the plain
  path's; Skin differs only by the 2,468 deleted head triangles, and the skin-coloured shapes in the old hood close-ups
  were the hands, at least 0.1762 m from the trousers and visible at the hip-height aim (3,216 Skin vertices in the
  back frame, 1,677 in the side, 0 in the front), so no shell rule changed. `PeopleGarmentsStillsTests` aims close-ups
  from the body's own joints (robe shoulder to ankle, skirt hip to knee, hood crown to shoulder). Tests:
  `PeopleGarmentsTests` (10), and 144 related people and graphics tests (116 passed, 28 skipped without a GPU). Wire
  hash 8f4beb5db0bc and door fingerprint 90de782fe5a3 do not move; no stream or render regenerated.
- **Fitted coat, skirt and hood on people (2026-12-15, graphics, docs/GRAPHICS.md "Stage 7, step 3, step 6, fitted coat, skirt and hood, as built").**
  Three CC0 MakeHuman items, fitted by their `.mhclo` bindings to every body: Donitz's `donitz_monk_robe` as the long
  coat (10,233 vertices, 19,820 triangles, 4,954 at LOD 1, `# license: CC0`), MRT's `toigo_skirt_with_lace_ruffle`
  (2,856/5,576/1,394, `# license CC0`) and culturalibre's `culturalibre_hero-heroine_hood_1` (1,502/3,004/750,
  `# license CC-0`). `tools/people/bake.py` writes a new `Garments.bin.br` (646,801 bytes) and raises `People.bin.br`
  to version 2 with helper-tights/helper-skirt vertices, targets and weights (1,839,762 bytes from 1,275,868, +44.2%).
  A person wears a garment only for `Outfit.WantsStep6`; `Crowd.Make` hides skin triangles touching `delete_verts`
  through LOD 0/1, removes the shell top for a coat and shell bottoms for a skirt, keeps the rain top under the hood,
  draws garments at LOD 0 and 1 only, and remakes the body when the weather changes `GarmentSet`; the full body stays
  the shadow caster. Garments use the cloth material with the outfit's colour and the item's UVs
  (`ofg_skinned_mesh_add_uv`, `ofg_mesh_weave_uv`, `cloth.mat` `restUv` branch). LOD 0 people cost 41,146 (coat),
  31,203 (skirt) or 28,292 (hood) triangles against 27,756 drawn body triangles (+48.2%, +12.4%, +1.9%; LOD 1 9,270,
  7,023, 6,988 against 6,758); over 3,000 ids winter wears 1,998 coats, rain 2,135 hoods, summer 657 skirts. Tests:
  `PeopleGarmentsTests` (7), `PeopleGarmentsStillsTests` (2, skip here) and the cut-change test in `WardrobeTests`.
  Wire hash 8f4beb5db0bc and door fingerprint 90de782fe5a3 do not move; no stored stream, render or replay regenerated.
- **Rain drops take their light by Garg and Nayar's law; the night streaks near lamps are what it gives (2026-12-15,
  graphics).** Cody's hour-0 F9 captures showed
  long pale tan strokes across the navy sky far from lamps. Round 1 stopped the lit diffuser taking the clear-sky cube's
  warm ground bounce (1.49 cd/m2, red/blue 2.6): sky-facing drops show the upper-sky irradiance alone (`skyIrr` in
  `rain.mat`, `rainIrrFromCube` in `openfps_filament.cpp`), drops against the ground keep the full cube's ambient, and
  flakes are unchanged. Round 2 moves the fittings' direct light out of Filament's N dot L lit model by Garg and Nayar's
  law (IJCV 2007 sections 4.2.2, 4.2.3, 4.3 and 10.3): a drop shows 0.94 times the mean of its 165-degree view, and a
  lamp inside the view adds its illuminance at the drop over 5.463 sr, in its colour. Round 3 fixes the beam cosine to
  be taken from the lamp towards the drop (`dot(p - pos, axis) / d`; the old `dot(to, axis)` with `to` from drop to
  lamp was negative under every downward lamp, so every lamp was skipped and the plaza render equalled baseColor 0:
  mean 24.6, share 0.00 against 32.3/0.37 before), and the view test to use the direction from the drop to the lamp
  (`dot(behindDir, to / d)`, section 4.2.2), not from the eye: the plaza view cosines at 2 and 6 m are now 0.590-0.907
  and 0.140-0.687 (old eye-direction 0.716-0.940), all still inside 82.5 degrees (closest 81.9 degrees at 6 m pitch
  10), and the 1 m-below-head drop goes 0.998 to 0.527, still inside. `Scene.RainLights` passes the 8 drawn lamps
  nearest the eye to `rain.mat` (`ofg_rain_lights`), one loop per fragment, no per-light pass; `RainFall.SpotLampIlluminance`
  holds the same spot law in C# (candela, squared cone ramp, falloff window, view check) and `rain.mat` mirrors it,
  emitting `brightness * (mean + direct / 5.463)` with `baseColor.rgb` zero. At the plaza only lamp 9742 is within 20 m
  (9.72 m, 14 500 lm, 3976 cd, reach 32.7 m); for drops at 2 and 6 m along heading 0, pitches 10, 30 and 60 degrees its E
  facing them is 55.8-147.1 lux, the paper's radiance 9.6-25.3 cd/m2, and the old lit model gave 0.14 to 0.91 of the
  paper. The streak's time share is D^2/(speed T(max(D,pixel)+pupil)) (paper Eqs. 21, 22, 24), 0.58-0.67 of the old
  alpha for 0.5-4 mm drops at 2 and 6 m at this spot's EV100 1.99: luminance 0.4965 cd/m2, T 39.74 ms (mesopic, from the
  applied exposure, not the sky's 100 ms), pupil 5.26 mm. The sun and moon directional term stays cosine-weighted (the
  cone raised noon sun-facing drops by up to 1.75 times and day rain must not get stronger; the moon's share is below
  the eye's threshold); day rain is unchanged (drop radiance 0.51-0.84 of the old diffuser, overcast 5052.1 cd/m2, drawn
  day streaks 0.58-0.67 of round 1's). At 4 mm/h the paper's Marshall-Palmer density predicts 0.131 mean drops in view
  per pixel and 0.506 of pixels affected during T (measured 0.31 above 20 grey levels is the visible subset, so sizes and
  gamma spectrum stay). Tests added for the spot lamp law (3 m under gets candela/9 = 441.778 lux, above the head 0,
  outside the outer cone 0, behind the eye 0, beyond the drop counts), the lamp cone/radiance numbers, time share, mesopic
  integration and density; the night picture test now reads the city's own lamps and reaches as PictureSpike does, and
  checks the plaza looking at lamp 9742 (nearest lamp 9.72 m, reach 32.7 m, over 0.5 % of pixels brighten) against Elm
  Park by the fountain (engine -325, 1.8, 227; nearest lamp 9719 103.4 m off, beyond its 27.3 m reach, under 0.5 %)
  (skips without Filament). A drop 1 m below a lamp head is 684.2 cd/m2 (626.9 old diffuser, 360.5 round-1 scaled). Round 4's
  answers: the units end to end put a 1 mm plaza drop's peak at about 52 grey against the measured 16 + 34 = 50 (no missing
  pi or exposure); every typical drop clears Crumey's fit to Blackwell's contrast threshold by 1.3 to 40 times at the eye's
  adaptation; the field draws 5.8 crossings per square degree against the paper's 5.9 at 4 mm/h (its N(a) at h = 4 carries
  2.54 mm/h of water); and the slants 52.2, 33.7, 22.1 and 17.0 degrees for 0.5-4 mm in 2.66 m/s at eye height come from the
  size spectrum and perspective. By day the eye-visible 1-2 mm drops are drawn under one display level (0.1 to 2.0 levels),
  left for a display rule; the open-air picture test's limit is now 0.01 % (the card measures 0.02 %; roofed and dry
  0.00 %). Wire hash d66ff904e3cb and door fingerprint unchanged; no stream, render or replay regenerated.
- **Batch 3 follow-up: the 50-bot broadcast cost (2026-12-15, server, SERVER_PLAN.md "Batch 3 follow-up").** The
  first perception build cut bytes per player but its broadcast took 29.4 ms, and the minute health line dropped
  292 loop ticks. Follow-up changes: settled static entities are skipped before component reads in the perception
  grid; the resend set is checked once per pass; state updates are packed straight into split pieces with reused
  exact-length slice buffers; resting wheel arrays are reused; non-streamed map data is cached by map version;
  entity definitions are built once per map pass; and body worlds and parking places are prepared before the tick
  loop. Against `27ea8d58`, in the last steady 30 s window of the 50-bot city run: `server.broadcast`
  fell from 18.88 to 14.83 ms; health tick mean from 23.05 to 17.13 ms; worst from 773.95 to 745.07 ms; minute
  drops from 33 to 20 (startup tick only, zero at join or steady state); allocation from 75.0 to 33.0 MB/s (GC
  pauses 833 to 407 ms per 30 s); bot receive bytes from 186.10 to 141.48 KiB/s. State bytes per broadcast per
  bot stayed about the same (5.79 to 5.83 KB): the per-second bytes are higher than the overloaded first build's
  96.28 KiB/s because the server now sends broadcasts 23 times a second instead of 15, and closer to before's 30.
  Wire hash `6fa68cb63056` and door fingerprint `90de782fe5a3` did not move; no stored stream or render changed.
  Commits `5c401e7f`, `72c9e227`, `519d2b74`, `07484896`, `63c56c8e`, `590dcd9a`, `6d7a3d79`, `9b7def78`, `b6816aa7`.
  Tests: all five builds 0 warnings; targeted 149; guards 196; replays 36 with `DOTNET_PROCESSOR_COUNT=4`.
- **A pushed cart is held through the whole packet (2026-12-15, push-pieces).** Cody took hold of the flat-bed
  trolley in the garage's cart shelter and heard only his own steps. His client logged "Pushing entity 8874" and "No
  longer pushing" 817 times in under three minutes. The city's update is split into packets every tick, and
  `NetworkService.Piece` rebuilt each packet without `PushingEntityId`, so every packet said -1: the client let go,
  took hold on the next, and reset its prediction each time. The riding seat was lost the same way before, and
  `StateSplitTests` checks every field by reflection, but its sample update left `PushingEntityId` and `Held` at their
  defaults, where a dropped field reads back the same. The sample now gives both a value, and the test fails if any
  field is left at its default. Server only: the wire hash is unchanged, and the client needs no update.
- **Night colour by each pixel's own light (2026-12-15, graphics).** The abandoned whole-picture 3x3 (cf15a3b4) is
  replaced by Filament 1.81.1's `ColorGrading::Builder::nightAdaptation` (`filament/src/details/ColorGrading.cpp`,
  `scotopicAdaptation`, applied per pixel in `hdrColorAt` before white balance and tone mapping on exposed linear
  Rec.709). Its header says darker tones appear brighter and colors are blue shifted, the darker the more intense. A
  ported table shows the effect falls with exposed value: saturated green loses 15.4 % of saturation at 0.001 and
  2.5 % at 4, blue 13.1 % to 2.2 %, red 5.8 % to 0.08 %, grey gains 3.18x luminance and 9.7x blue tint at 0.001
  against 1.04x and 0.17x at 4, so a lamp-lit pixel keeps its colour. `NightColour` keeps only CIE 191:2010's MES2
  rod share (`Strength`, `Adaptation`, 0.005 to 5 cd/m2); Filament takes a quarter of it (`NightColour.Share`,
  Cody's pick from underpass stills at a quarter, a half and all of it), quantised to exact 1/16 steps (error under
  0.031, 5 cached gradings at most, at most 4 rebuilds over a 7 s settle). A new `ofg_night_adaptation` entry (new symbol so an older Windows library is caught) builds or
  reuses the 64-node grading in a cache destroyed at shutdown; r = 0 builds exactly today's grading and the client
  sends nothing new by day. Each build measured 7.0 to 9.2 ms pinned to 12 cores (median 7.5 ms) on Filament's NOOP
  engine, under a 16 ms frame. The exposure log line ends `, night colour {r:F2}, step {q:F3}`;
  `OPENFPS_NIGHT_COLOUR=off` and lab `nightcolour=off` turn it off. Tests: NightColour 6, picture test added (skips
  here), guards unchanged. Wire hash d66ff904e3cb and door fingerprint unchanged; no stored stream or render
  regenerated.
- **Batch 3 measured with 50 bots on the city (2026-12-15, server, SERVER_PLAN.md "Batch 3").** A Release server
  on its own port (`OPENFPS_PROFILE=1`, city, user names on loopback aliases) ran against the bot in
  `~/.cache/openfps-build/server-b3-bot` (not committed): 50 bots logged in, walked, chatted and sent 10 voice
  frames a second for 75 s after spawn. Comparing `27ea8d58` (before) with `4b2056ec` (after), in the last full
  30 s window: received bytes per player fell from 186.10 to 96.28 KiB/s (server `net.state-bytes` 153.6 to
  85.2 KiB/s per player); server allocation fell from 75.0 to 54.0 MB/s (collections 280/42/2 to 199/54/2 per
  30 s, paused 833 to 813 ms; resident 2,581 to 2,601 MB, managed heap 2,017 to 2,049 MB); `server.tick` averaged
  22.13 ms over 900 ticks vs 20.30 ms over 807 ticks (worst 53.35 vs 108.74 ms); `server.broadcast` averaged
  18.88 ms vs 29.43 ms; the minute health line logged 50 players, tick mean 23.05 vs 26.54 ms, worst 773.95 vs
  1,300.32 ms, drops 33 vs 292 loop ticks and 0 input drops both. The after server sent fewer states and
  allocated less, while its broadcast average was 29.4 ms against 18.9 ms and the loop dropped more ticks at 50
  players; recorded for follow-up rather than changed here.
- **New entities batch, and map streaming uses its own LiteNetLib channel (2026-12-15, server/clients,
  SERVER_PLAN.md "Batch 3").** The per-tick broadcast collects all new or re-sent entity definitions for a
  session into one `EntityDefinitionBatch` delivered before its states, instead of a separate reliable
  `EntityDefinition` per entity; a sound source defined before its event uses a batch of one too. Map data
  packs, tile streamer packs, `TileStreamUpdate`, removals, `MapRoads` and `MapLoadComplete` travel on channel 1
  (`NetworkService.MapStreamChannel`), leaving chat, moves and new entities on channel 0 so a lost map packet
  cannot hold them up. `EntityDefinitionBatch` gained an appended `DeferredAcoustics` flag: tile-streamer
  batches after the first load still defer rooms and doorways to the tile's `TileStreamUpdate`, while broadcast
  batches are registered at once. This moves the wire hash from `d66ff904e3cb` to `6fa68cb63056`; the door
  fingerprint stays `90de782fe5a3`. Both GTK and Windows clients build with the same Common sources.
  Tests: ServerHolesTests 35, WorldStreamingTests 19, DroppedItemBeaconTests 2, WorldPlacesTests 2,
  RemoteFootstepsTests 7, ConnectionLifecycleTests 9, ServerHardeningTests 93, SpokenLinesReplayTests 7.
- **Server send frames reuse a pooled buffer (2026-12-15, server, SERVER_PLAN.md "Batch 3").**
  `NetworkService.SendMessage`, `SendStateUpdate` and voice relay write each frame into a reused
  `PooledBufferWriter` backed by `ArrayPool<byte>.Shared` instead of allocating a new byte array per message;
  voice frames are written once and sent to all earshot peers from that one span. Measured in
  `SendFramesAreWrittenIntoAReusedPooledBuffer`: 1,000 936-byte state frames allocated 960,000 bytes before and 0
  bytes after warm-up. Tests: ServerHolesTests 34, ServerHardeningTests 93, NetworkTrimTests 11, StateSplitTests 3,
  ConnectionLifecycleTests 9, ConnectRetryTests 20, AnnouncementAndLoginTests 19, RemoteFootstepsTests 7. Wire
  hash d66ff904e3cb and door fingerprint 90de782fe5a3 do not move.
- **Voice chat is relayed only to listeners in earshot, one frame written and flushed once (2026-12-15,
  server, SERVER_PLAN.md "Batch 3").** A voice frame reaches same-map listeners whose ears are within the normal
  voice's 40 m reach and through walls as `ServerHearing` allows; the sender's own client still plays locally. The
  `VoiceData` frame is serialized once for all listeners (`NetworkService.SendSerialized`) and `NetworkService.Flush`
  runs once for the pass, skipping the flush when nobody could hear it. Tests in ServerHolesTests cover open-air
  voice reach and a wall cutting it. Wire hash d66ff904e3cb and door fingerprint 90de782fe5a3 do not move.
- **What a player is sent is what they can see or hear (2026-12-15, server, SERVER_PLAN.md "Batch 3").**
  Each transient's reach comes from its physical level (`TransientSound.LevelDb`, recorded speech after its
  buffer headroom) and `Loudness`'s spreading law down to the walkers' speech threshold (`Speech.NormalDb` at
  `PedestrianSpeech.HeardMetres`, about 30 dB SPL): a normal voice carries 40 m, a shot or a jet is capped at
  3,000 m. Walls cut both transients and long-range emitters through `ServerHearing`'s graph. A sounding emitter
  uses its own `Range`; a silent thing, or anything within sight distance (1,000 m), is sent by sight. The
  broadcast files candidates into 50 m cells per map with each cell's widest reach and skips cells that cannot
  reach the player; when a sound's source is not yet known to a listener its definition is sent before the event.
  Tests in ServerHolesTests cover a jet 1.2 km across the city, a wall cutting a voice, a 45 m voice not sent,
  and the talker's definition preceding the first word at 20 m. Wire hash d66ff904e3cb and door fingerprint
  90de782fe5a3 do not move.
- **The server log is capped and a health line is logged every minute (2026-12-15, server, docs/SERVER_PLAN.md "Alongside").**
  Serilog's file sink now rolls by size at 10 MB and keeps at most 7 files (about 70 MB), still daily-rolled; the
  console and background writer are unchanged. Every minute the server logs one `Health: ...` line with players online,
  mean and worst tick time over the minute's ticks, dropped catch-up ticks and dropped input frames, batch 2's
  system-fault count, and how many maps are awake. A test pins the line and the numbers. Wire hash d66ff904e3cb and
  door fingerprint 90de782fe5a3 do not move.
- **The text gateway is loopback-only and closes idle connections (2026-12-15, server, docs/SERVER_PLAN.md "Alongside").**
  `MudGateway` now binds `127.0.0.1` by default; `OPENFPS_MUD_BIND` names another IP address or `any` (e.g. `0.0.0.0`)
  for an operator who wants it reachable, and an unreadable value falls back to loopback. A connection with no line
  for 30 minutes is closed (`IdleTimeout`), so abandoned telnet sessions do not hold one of the 64 slots and a
  logged-in body indefinitely. Startup logs the bound address and the setting; tests pin the setting parsing and a
  real idle close. Wire hash d66ff904e3cb and door fingerprint 90de782fe5a3 do not move.
- **The seeded admin/admin123 is refused from anywhere but the server machine itself (2026-12-15, server, docs/SERVER_PLAN.md "Alongside").**
  A login that verifies as `admin` with the seeded password `admin123` from any address that is not IPv4/IPv6 loopback
  is refused without recording a login, with the message "Change the admin password from the machine itself first: log in
  there and choose Change password in the game menu." Loopback logins (including IPv4-mapped IPv6) still work, and wrong
  passwords and other accounts keep their old answers. Tests pin the loopback rule, the refusal message and a successful
  local login. Wire hash d66ff904e3cb and door fingerprint 90de782fe5a3 do not move.
- **The JSON stores replace their files whole (2026-12-15, server, docs/SERVER_PLAN.md "Alongside").**
  `RoleRepository`, `FriendRepository`, `TeamRepository` and `MapAccessRepository` now share `AtomicFile.WriteAllText`:
  it writes the complete new JSON to a `.tmp` file, flushes it through the file system (`Flush(flushToDisk: true)`),
  then renames it over the old file, removing the temporary on a failure, so a crash leaves the old file or the new
  one and never half of either. A test covers replacement, no leftover temporary and a failed rename. Wire hash
  d66ff904e3cb and door fingerprint 90de782fe5a3 do not move.
- **The accounts database is in WAL mode, versioned, and copied daily (2026-12-15, server, docs/SERVER_PLAN.md "Alongside").**
  `SqliteUserRepository` sets SQLite's `journal_mode=WAL` at startup and keeps the schema version in `PRAGMA user_version`:
  version 1 is the current Users columns and money tables, and a database with no version is brought through that first
  step (with the existing `.before-` copy kept before any change); a database newer than the server refuses to start. A
  consistent copy of the database is written with SQLite's own `BackupDatabase` call once per UTC day and at startup if
  today's copy is missing, to `openfps.db.backup-YYYYMMDD` beside it; the last seven are kept, written through a `.tmp`
  name and renamed. Tests cover fresh WAL/version, the none-to-1 upgrade, same-day single copy, seven kept and the backup's
  contents. Wire hash d66ff904e3cb and door fingerprint 90de782fe5a3 do not move.
- **Passwords change from both clients and reset with a one-time password; Settings opens in game (2026-12-15, account/server/client).** `IUserRepository.SetPassword` now sets a bcrypt password without a schema change, and `AuthService.ChangePassword` checks the old password with the login attempt limits and `ProblemWithNewPassword`. The wire moves (hash `d66ff904e3cb` to `8f4beb5db0bc`): appended `LoginRequest.NewPassword` and `LoginResponse.NewPasswordNeeded`, and added `ChangePasswordRequest`/`ChangePasswordResponse` as union 53/54. `/resetpassword NAME` (Admin only, not grantable, an owner only by an owner) creates a 24-hour, single-use one-time password in `password_resets.json` as a bcrypt hash; logging in with it requires a new password in the same round trip, and the old password still works until the new one is set. Both clients' Saved Servers have a Change password dialog with masked, reader-labelled fields that connects, changes, speaks the result and disconnects, updates a remembered password, and opens from a login refused for needing a new password. `GameMenuChoice` appends Settings and ChangePassword; both Escape menus show them, F2 opens the same Settings window over the game and applies live, and the modal guard stops game keys while it is open, returning focus to the game on close. Test counts: LoginHardeningTests 109, AdminCommandTests 7, StaffGateTests 118, ServerHardeningTests 95, ConnectionLifecycleTests 15, AnnouncementAndLoginTests 20, ScreenReaderKeyTests 13; the EnginePackages ratchet moved from 818 to 819 files after adding `PasswordResetRepository.cs`, while LibraryBoundary is unchanged. Door fingerprint `90de782fe5a3` does not move. No stored stream or render changed.
- **The traced reverb and the late field run on the shared work pool (2026-12-15, client audio, `bake-pool`).** With a
  host-started pool (`WorkPool.IsStarted`) `TracedReverb` and `LateField` own no thread: each trace is a stepped Trace
  job, due on a timer a refresh after the last ends, its simulator run as step one and its read-back and publish as step
  two. The read-back costs more than the trace (stage 0: 58 % and 73 % of their threads), so it runs as a Trace step,
  which the pool serves only off the floor workers and never on the placement pass; the after-read silence block through
  each reader's own effect (`Adopt`) is unchanged. With no pool started the threads are as before, and no stored stream or
  render moves. `TracedReverbPoolTests` (2 tests, Steam Audio) and the 39 existing TracedReverb/LateField tests pass;
  wire hash d66ff904e3cb and door fingerprint 90de782fe5a3 do not move.
- **The traced reverb's stage builder is a Build job of the work pool (2026-12-15, client audio, `bake-pool`).**
  `TracedStages` made its stages on a `RunLowered` thread; it now submits one Build job (through the pool's Build class,
  off the floor and niced like the other builders), and `WaitForMaking`/`Release` wait on its task as before. Three
  `TracedReverbPoolTests` and the existing stage tests (7 together with TracedPlacementTests) pass; wire hash
  d66ff904e3cb and door fingerprint 90de782fe5a3 do not move.
- **Stage 1 of the bake plan is done: one worker per spare core, nothing stalled (2026-12-15, client audio,
  `bake-pool`).** The busy-street census (`Release`, 12 CPUs under taskset, 11 interleaved pairs against main
  e44b7717, 40 s after 15 s warm, graphics=cpu, hour=12) has 8 WorkPool workers, floor 4, on 12 CPUs, no
  `TracedReverb` or `LateField` thread (alive 54 to 52), and the reverb/late-field traces now among the pool's Trace
  jobs (356 to 659 in 40 s) with no core added to the process (7.98 to 7.97 and 7.94 to 7.75 total in the two clean
  pairs). Placement's worst gap/pass were 42/42 and 59/59 ms on main against 56/55 and 39/39 ms on the branch, with 0
  starves, 0 late Mix/Query/Trace/Build jobs, 0 tail blocks late and audio update waits of 1.2-2.4 ms; acoustic
  worker runs and answer age moved both ways (1571/43 ms and 1639/40 ms on main, 1629/41 ms and 1310/52 ms on the
  branch), inside stage 8's accepted eight-worker difference. Wire hash d66ff904e3cb and door fingerprint
  90de782fe5a3 do not move.
- **Stage 2, significance: one rank per source for the tracing budgets (2026-12-15, client audio, `bake-pool`).**
  `VoiceManager.HeardAtEar` is the level at the ear as the binaural pool ranks it (`HeardLevel`, the headroom gain
  left out, no occlusion), and `AudioWorld` stores it on each placed `AudioSource` as `Significance`; the provider's
  `ActiveSound.Heard` is the same number. Test (`ProviderOneRankTests.The_significance_is_the_one_rank`) matches it
  to `VoiceManager.Audibility` and `FmodAudioProvider.HeardHere`; the 436 tests of the classes using AudioSource,
  AudioWorld and VoiceManager pass (6 skipped), and no stored stream or render moves. Wire hash d66ff904e3cb and
  door fingerprint 90de782fe5a3 do not move.
- **Stage 2, budgets: each tracing system's share of a placement pass, shed by significance (2026-12-15, client audio,
  `bake-pool`).** `StageBudgets` (off by default) measures paths, echoes, late field and traced reverb in shares of a
  placement pass (busy seconds over wall seconds, 1.0 = one core busy through the pass; the first measurements in
  milliseconds did not engage and were corrected in the final stage 2 commit): paths 0.50, echoes 0.06, late field
  0.10, reverb 0.15. It logs one `Stage budgets` line every 2 s and moves each system's level with hysteresis (over
  105 % of its share up, under 40 % down). Over its share, paths slow the quietest sources first (3 dB bands under
  the loudest, 2x each, up to 16x), echoes drop the quietest rigs first, the late field drops the quietest two
  candidates a level, and the traced reverb doubles its refresh per level. The log carries each share and budget,
  levels, slowed sources by stride, skipped requests, the interval between path requests per source, echoes traced
  and reverb refresh. `StageBudgetTests` covers the shares, hysteresis band, slowing, shed and return. Wire hash
  d66ff904e3cb and door fingerprint 90de782fe5a3 unchanged; with budgets off every helper is the identity, so no
  stored stream or render moves.
- **Stage 2, engines: the least significant quiet engines go to their tables over the render pool's share (2026-12-15,
  client audio, `bake-pool`).** `StageBudgets.EnginesShare` is 40 % of the render pool's workers busy; over 105 % two
  more of the quietest eligible engines are tabled (one if only a little over), under 40 % one comes back. Eligible
  are the engines/machines left in full by the far/quiet rule, not the player's own car, and only with
  `Mix.ReducedFarEngines` and `Mix.FarEngineTables` (the existing Reduced/table path and crossfade). An engine not
  yet tabled must be at least 9 dB under the loudest at ear to enter (3 dB below the 6 dB floor that brings a tabled
  one back, so a car on the boundary does not flap); a tabled engine keeps a 3 dB place over a newcomer against
  swapping. The budget's target is clamped to the eligible count and `Stage budgets` logs the engines actually
  tabled against the target. `DetailBase` separates the base rule from the budget; `Engine budget` logs name each
  hand-over. `StageBudgetTests` (5) and `EngineDetailTests`/`ProviderOneRankTests` pass (21). Wire hash
  d66ff904e3cb and door fingerprint 90de782fe5a3 unchanged; budgets off restores every engine's base detail.
- **Stage 2, the switch: all of it behind /budgets and the lab's budgets=on, off by default (2026-12-15, client audio,
  `bake-pool`).** `AudioEngineFacade.SetStageBudgets`/`StageBudgetsStatus`, `/budgets on|off` (plain `/budgets` reads
  the last costs and levels) and `budgets=on` on `--busy-street` and `--city-load` all set
  `AudioWorldOptions.StageBudgets.On`. Off, every helper is the identity and no budget log is written. `StageBudgetTests`
  (5) covers off-by-default and the command's on/off/status/bad-word answers. Builds: Tests, Server, Client.Gtk,
  AudioLab and Windows Client at 0 warnings. Wire hash d66ff904e3cb and door fingerprint 90de782fe5a3 unchanged.
- **Stage 2, budgets and engines are done and measured: the busy street and the city login at the same placement
  rate, with quiet tracing and engines shed (2026-12-15, client audio, `bake-pool`).** Release lab, 12 CPUs under
  taskset, interleaved runs: three clean busy-street pairs (`--busy-street ... sec=40 warm=15 graphics=cpu hour=12
  info`, disturbed runs discarded) took process cores from 7.43 to 6.87 median (WorkPool 5.81 to 5.36), the acoustic
  worker from 0.89 to 0.49 cores (request answer age 21-24 to 8 ms), echoes 0.08 to 0.07, reverb traces 167-169 to
  96-97, with placement worst pass 31/37/42 to 31/32/33 ms and worst gap 31/38/43 to 31/33/34 ms (no starves or
  stalls). On, paths settle at level 4 (51-55 sources slowed, mostly x16, 841-874 requests skipped per 2 s, a
  source's path refresh averaging 0.44-0.64 s and reaching 3-4.8 s) at 0.46-0.49 of 0.50; echoes at level 4 (2 of 6
  rigs) stay 0.07-0.08 of 0.06 because tracing rays is the floor; late field at level 1-2 is 0.08-0.09 of 0.10 and
  reverb at level 1 (refresh x2) 0.09-0.10 of 0.15; engines 44-48 % of 40 % with 0 tabled at the end (the far rule
  already had 49 of 50 reduced). Three clean city-login pairs (same release, `--city-load ... sec=20 prerun=20
  repeat=1 warm=1`, spot `/tp -14.2 157.1 0.1` Brandt Court stairwell, floor 0) read steady worst pass 16/16/17 ms
  off against 15/11/19 ms on, steady mixer at most 30-31 % off against 25-27 % on, and zero starves; on, paths are
  level 4 and still over (0.66-0.72 of 0.50), echoes level 4 at 0.31-0.32 of 0.06 (the same ray floor), late field
  0.00 and reverb level 3 (x4) at 0.11-0.13 of 0.15, engines 54-55 % of 40 % with 5 tabled of target 7 at the end
  (24 table hand-overs over the 20 s load; the lab builds no tables so they ran reduced detail, in game the kept
  tables are ready). `/budgets on|off` switches it live, off by default; wire hash d66ff904e3cb and door fingerprint
  90de782fe5a3 unchanged.
- **The night's key darkens the picture instead of brightening it (2026-12-15, graphics, night-look).** Cody's hour-0
  capture from an underpass drew the street like a sunny day. `Photometer.AppliedEv100` folded Krawczyk's key in as
  log2(key / 0.18), which lowered the EV100 in the dark, and Filament's exposure is 1 / (1.2 x 2^EV100)
  (`filament/src/Exposure.cpp`), so every dim scene was drawn up to 5 stops brighter than meant. The key is now
  subtracted. A scene at or above the 0.18 cap (1.254 cd/m2, 3.94 lux on the meter) is the meter's EV100 to the last
  digit, so no day moves. Computed: the 40-degree full moon goes from -4.88 applied to -1.17, the underpass capture
  from -9.52 to -4.48, the moonless sky from -14.54 to -9.38, and 1 lux from -2.38 to -0.27. Rendered: the underpass
  -9.47 to -4.43 (mean level 31 to 25, the sky through the opening grey instead of day blue), a lantern street at hour
  23 -0.34 to 0.33, noon 6.39 both. The test that pinned the inverted direction and docs/GRAPHICS.md's night figures
  are corrected. The eye's low-light colour (rods) is a separate step. Wire hash d66ff904e3cb and door fingerprint
  unchanged.
- **The rings round the sun and the faint hard disc are gone (2026-12-15, graphics).** Cody's F9 captures at hour 13 showed
  concentric rings within a few degrees of the sun and a faint large disc with a hard edge. Both come from the aureole layer,
  not the post chain as the notes said: `aureole=off` in the lab removes both, and they stay with `noglare`, `nolocal` and at
  render scale 1. The disc was the aureole cut at 20 degrees with 1.8e-4 of its peak left (a step of 13 to 19 levels); the law
  is windowed to zero over its outer half now (cos^2, `ClearSky.AureoleShape`, same in `aureole.mat`). The rings were the tone
  curve's 32-node table drawing the aureole's ten stops as bands; the table is 64 now (ripple rms 0.82 to 0.37 along a ray,
  0.2 without the aureole). The peak keeps its old normalisation, so the sky near the sun reads as before. Pin test
  `The_sky_round_the_sun_has_no_ring_and_no_edge_where_the_aureole_ends` fails on the old library (rise 1.03 levels, fall 4.80
  at the edge) and passes on the new. Lab: `--picture aureole=off|REACH[,RADIUS[,PEAKSCALE]]` and `cube=N`. The Linux library
  is rebuilt (the old one is kept as `lib/libopenfps_filament.so.before-sunrings`); the Windows DLL comes from CI. Wire hash and
  door fingerprint do not move.
- **Keeping people apart finds who can touch on a grid, and allocates nothing (2026-12-15, server, batch 2).** The rule
  tested every person against every other along X, fanned stacks out by testing everybody against everybody again for each
  anchor, and sorted with fresh delegates every tick. On the city under a firing bot (Release, 8 cores, about 340 people,
  about 650 pairs close enough to touch) `traffic.apart` averaged 0.60-0.79 ms a tick, of which the stack fan-out was 0.31-0.44 ms,
  the two relaxation passes 0.26-0.40 ms and the pair search 0.04-0.09 ms. Now the pairs come from a grid (a cell 1% wider than
  the furthest two can be and still meet, rows found by binary search in one sorted key array), the stacks are looked for only
  among each person's neighbours, and the sorts run on plain key arrays; nothing allocates after the arrays have grown to the
  crowd (a test counts the bytes). The same run now averages 0.30-0.47 ms (steady windows: 0.41-0.47, 0.35-0.36, 0.30-0.41
  against 0.76, 0.62, 0.60), worst tick in a steady window 1.1-2.1 ms against 1.3-2.0. The arithmetic is untouched: the same
  pairs, settled in the same order (by the two entity ids), so everybody ends the same distance apart to the last bit.
  The 17 ms peaks are not the search: they come only in the first window after start (the 1.7-1.9 s start-up tick, the first
  crowd settling off its stacked starts), spread over every stage (pair search 10.7 ms, relaxation 5.7 and 4.3 ms in the same
  window against 0.1-0.5 ms steady), and with a GC pause in a minority of them (1 of 8 slow ticks; the others none), so they are
  first-call code at tier 0 plus a loaded machine, not cost. The four loops are now compiled fully optimised at first call
  (slow ticks over 3 ms in a run: 8 before, 4-5 after, the worst 11.6 ms down to 8 ms). Two tests (the first over eight crowds, with near pairs
  either side of cell edges, exactly at reach, stacks on one spot, the held, people leaning to a vehicle, negative
  coordinates; and a no-allocation check) hold the new code against the old all-pairs code kept in the test, bit for bit.
  Wire hash and door fingerprint do not move (server only); no stream or replay moved.
- **Doors at rest and the body world's sets are not walked every tick, and letting tiles go has a budget (2026-12-15, server, docs/SERVER_PLAN.md batch 2).**
  Measured first with a Release server and the test bot walking, 30 s blocks, ticks 30 a second (OPENFPS_PROFILE=1).
  (1) Every door was stepped every tick: collect, `Step`, the portal's announce lookup. Now `DoorSystem` keeps, per
  world, the whole `DoorComponent` as it stood after a step that found nothing to do (not travelling, no key, no
  sensor, no closer or motor with work, no live leaf body, aperture announced), and a door whose component is still
  byte for byte that is not visited. Anything that writes the door (a hand, a key, the editor, a reset, a closer's own
  change) wakes it by changing those bytes, so no writer needed a hook and no component was added (the wire is
  unchanged). Doors a tick: city 0.109 to 0.073 ms (6 of 532 doors are stepped a tick: the closers in motion),
  albany_or 0.320 to 0.076 ms (1,917 doors), magnolia_tx 0.200 to 0.041 ms. (2) `MapBodies.Update` rebuilt its wanted
  tile and leaf sets and called `PieceBodies.Follow` (two new hash sets, a walk over every instance, a `MoveLeaf` each)
  every tick. Now they are redone while the geometry's world is a new one, and once more after it stops changing (the
  leaves are moved to the pose they stand at and so are left at no speed), and while a piece is still being made;
  after that the same world gives the same sets. The body part of a tick: city 0.078 to 0.043 ms (the rest is the
  Jolt step), albany_or 0.244 to 0.025 ms, magnolia_tx 0.187 to 0.022 ms; 852 of 900 ticks on the city and every tick
  on the big maps are kept. (3) Tile loads were already budgeted (`Pump`, 6 ms a pass; nothing loads tiles on a
  fixed map at run time). Letting tiles go was not: a tile unwanted for 30 s was destroyed whole, all of a quarter in
  one pass (albany_or has 54,149 entities, magnolia_tx 39,450). `WorldMaps.UnloadBudget` (6 ms) now ends a pass's
  unloads, at least one tile a pass, the rest waiting for the next pass eight ticks later; a test pins one tile a pass
  at no budget and all at once with a long one. Left as measured: parked cars (a car with its engine off is stepped
  at about 0.1 ms a tick, 0.19 to 0.27 ms for the city's three driven cars; its step also ages its controls and its
  suspension, so skipping it changes what it does each tick), parents, occupancy, geometry, grid and windows (each under
  0.04 ms). Wire hash and door fingerprint do not move (no Common, Geometry, Physics or Sound file changed). No stream,
  render or replay changed.
- **Batch 2's two single spikes: the characters' first finding and the first shot's hearing (2026-12-15, server, `server-spikes`).**
  A Release city server with the bot (4 baseline runs, 3 after each change) showed both every run, not once. The
  characters spike was `Prepare`, which `CharacterSystem.Update` runs in one tick when a map's clock reaches 3 s (and
  again after `Change` or `AddLive`): the pavements' network, the solids, then `HauntFinder.Find`, 211 ms in that tick.
  870 ms of about 1000 ms was Find's last loop, where each of the 153 places tries its 12 nearest pavement points,
  each line tried every quarter metre against every solid on the map. The speech spike was the first `hearing.At` after a
  shot, 63 ms the first time (code and tables met for the first time, on the tick thread), with the later reactions
  few ms. Fixes. The access loop reads only the solids near the lines (`Pavements.Near`, the same answers as all of
  them: a test draws 300 lines on the city and compares), 1000 ms to 232 ms. `Pavements.BuildSteps`,
  `HauntFinder.FindSteps` and `CharacterSystem.PrepareSteps` do the rest in steps (`FindInSteps`, on in the server's
  Program.cs, off in tests and tools so every stored hour and haunts.tsv is found in one call as before), a step a
  tick; Alex appears a few seconds after the map's 3 s, about 190 steps of up to 25 ms (the strips and the solids are the two
  biggest, 17 to 24 ms each, still whole). `ServerHearing` asks each new hearing one question for 16 ears off the tick
  thread. After, over 3 runs: `server.map.characters` max 19 to 25 ms (was 211), `server.map.speech` max 15 to 18 ms
  (was 118). No stream, replay, wire hash or door fingerprint moves (the finding gives the same places; tests
  compare). Probe `speech.ears` kept in the speech system.

## 2026-12-14
- **A long room's reverb tail plays its whole decay (2026-12-14, client audio, `reverb-tail-length`).** The traced tail
  was cut at 2 s while the City Hall lobby rings for 4.2 to 4.5 s: -61..-68 dB at 1.2 s, then digital silence from 2.0 s.
  The trace stays 2 s (the simulator's cost is unchanged). Now the late field (DiffuseLate, from 250 ms) fits each octave
  band's decay from 5 to 15 dB under its level at 250 ms, and where the fit is 24 frames or more, falls at least 3 dB a
  second, would still be above -60 dB at the trace's end, and the trace is still within 6 dB of the line 100 ms after the
  fit, it carries that line on past the trace, as one amplitude per block. A dry room's fast fall, or a trace that ends
  in a cliff, carries nothing. The hall now reads -75..-84 dB at 2 s, -94..-102 at 3 s and the floor at 4 s; its first
  1.2 s are unchanged (within 0.1 dB). The office, the street and a dry room carry nothing and keep their 17 blocks (hall
  20 to 44, Selby 10 to 28). The noise behind the field grows from 2 s to 4.5 s (28 to 66 MB, built once in 245 ms instead
  of 116 ms); its first 2 s are bit for bit what they were. Cost on a pinned core: field convolution (on a tail worker, not
  the mixer) 110 us for a 0.23 s room, 210 to 270 us for 2 s, 400 to 560 us for 4.5 s, against 110, 210 and 215 before; the
  envelope build per trace 8.5 to 11 ms (dry), 10 to 16 ms (2 s), 10 to 21 ms (4.5 s) on the tracer thread; the dry room
  pays nothing. A render change: Selby House lobby, whose 64-bounce trace falls at about 1 s, now has a tail past it
  (-66..-73 dB at 1.2 s where it was the -98 floor, -89..-94 at 2 s). The per-source LateField has no such cut: it
  makes a 1 s energy ratio and direction against a listener reference truncated the same way, and plays no tail. The
  shared noise buffer across rooms is not a fault: the field is Gaussian noise in every room by construction, only the
  envelope and spectrum differ, and only the listener's own room plays one at a time (504 enclosed rooms, median 458 m3;
  the lobby has 14,670 echoes a second at 250 ms and a mixing time of 75 ms; only the Hangar and the parking levels are
  under 2,000 a second, and other noise would not help them). Four tests: a long room's decay at 4.5 s, a dry room, a
  fall that ends inside the trace, and the first 2 s of noise unchanged. Wire hash and door fingerprint do not move
  (nothing in OpenFPS.Audio is in the wire library); the render changes as above.
- **Parked cars with the engine off stop being synthesized; the sky jobs and the frame hook name themselves (2026-12-14, client
  audio and graphics, frame-dips).** Cody's log (23:11-23:15) showed frame dips of 31-48 fps with the work pool at 10.9 cores,
  7 of them "engine". The off, parked cars nearest the player (33-36 m) were still integrated every sample, at half rate
  (Twin) or full (Outer), writing -106 to -115 dBFS, which is nothing. Now an engine that is off, stopped, with the car still,
  nothing striking, no starter and a second of output under -90 dBFS writes zeros instead of synthesizing, and wakes at the
  next block when any of those changes (the waveguides had already decayed to rest). Lab, city load under the same load with
  tables ready: two dormant cars, engine job 4.22/3.86/3.15 cores against 4.22/3.86/3.33 in the same seconds before (a
  smaller gain than the log suggests: the lab city has only two off cars near, Cody's had three at Twin; the rest of Cody's
  7 cores is per-run wall time 2.6 times the lab's, 1.4 ms against 0.55 ms, which is contention, not work). A dormant car's
  sound changes from -106 dBFS noise to digital silence; no audible sound changes. "Sky" was one name for ten requests; each
  now has its own (Sky cube, view, map, lit, wet, fall, lamps, fires, roads) so the next pool line says which cost 1.37
  cores. The frame line is followed by "Graphics: the hook, mean ms a frame" naming the part (world follow, pieces, wheels,
  bodies, leaves, car lights); the lab with static bodies measures a 0.25 ms hook, so the 9 ms was something moving the
  lab does not have, and the next log will say what. `--city-load` prints dormant counts. Wire hash and door fingerprint do
  not move.
- **Every room's reverb tail is its own again (2026-12-14, client audio).** Cody: "the reverb sounds identical no matter where I
  go". Since 2d93a883 (12-13) the traced tail was read straight off the simulator's handle, which hands results over in three
  buffers and moves on only when an effect applies it. The listener's tracer and the per-source late fields have no stage
  effect, so after the first read every later trace read the same buffer and every room played the session's first tail; only
  the reverb time and enclosure sends changed. Now each direct read is followed by one block of silence through the reader's
  private effect (about 0.1 ms beside the 7.5 ms read, against 111 ms for the convolution). In the lab the office after the
  hall played the hall's tail (-40, -47, -55 dB at 0.4, 0.8, 1.2 s); now its own (-63, -82, -90 dB). Two tests trace a room,
  then an open field, and fail without the fix. `--clap-city from=x,y,z delay=s` claps after arriving from elsewhere. Every
  traced tail and late field changes from what was heard on 12-13, which was the frozen one. Wire hash and door fingerprint
  do not move.
  Heard good in the game by Cody on 2026-12-15, with the tail past two seconds, the leak fix and the doors that shut again.
- **Maps nobody is on sleep, and gunfire no longer stalls the server (2026-12-14, server, docs/SERVER_PLAN.md batch 2).**
  Cody: "maps with no one on them probably shouldn't even get updates". Every map was stepped every tick, three of the four
  empty (albany_or alone holds 54,149 entities). Now a map is stepped for its first five seconds, so its one-off work is done
  at start (drivers, walkers' minds, and the 107 places to pull in beside a door, a third of a second that otherwise fell on
  the first arrival), and after that only while a player is on it. A sleeping map's own clock stops, so its timers are not
  all due on waking; trains and traffic go on from where they stopped (rail keeps no timetable), fires wait, and only the
  rain on its roads and ground goes on, a second at a time. An empty Release server went from 9 ms a tick with 100 ms peaks
  to 0.45 ms with 3 ms peaks. Under gunfire a frightened walker searched every door for shelter every tick (85-90 % of the
  tick, ticks of 11-36 ms with a 190 ms worst, measured by the other session); now each walker asks once in two seconds of
  its own time and the door list is reused. Measured with a firing bot on the city for six minutes: 3.6-4.5 ms a tick, the
  worst 52 ms, and a second arrival wakes the city in 68 ms at most. Each system on each map has its own error boundary and
  its own profile line (server.map.doors, server.map.traffic and so on): one that throws misses its own step, is logged in
  full once and then counted every ten seconds, and the systems after it still run. The traffic stage has profile lines for
  its parts (traffic.apart, traffic.loop and the rest). Wire hash d66ff904e3cb and door fingerprint 90de782fe5a3 do not
  move; no render changes.
- **The render and Filament backend threads are raised, and the work pool says where its cores go (2026-12-14, client).** Cody's log
  showed 40-60 fps with a "GPU" figure of 12-20 ms and 350-1230 refused frames per 10 s at night. In the lab (plaza, 2560x1600,
  scale 0.75) 24 busy nice-10 threads took Filament's GPU figure from 7.2 to 9.9-10.6 ms and refused 98-1352 frames, while
  nvidia-smi's utilisation stayed at 33 % and the fast cores dropped from 4.05 to 3.4 GHz: on OpenGL the backend thread makes the
  frame's GL calls and the figure spans its first to last call, so a starved thread reads as GPU time. `GraphicsThreads.Claim` puts
  the render thread and FEngine::loop in real time 8 (under the mixer's 10), else nice -10, else nothing; OPENFPS_GRAPHICS_THREADS=plain
  turns it off. Same load, same spot: GPU 10.6 ms and 1352 refused unclaimed, 8.1 ms and 0 refused claimed (a second pair: 9.5 / 98
  against 7.1 / 28); with the real audio load beside it, 6.8 and 6.5 ms. `WorkPool.Census` logs "Work pool, in cores" every 10 s with
  the top job names; in the lab the pool's 7-9 cores are engine voices. Wire hash and door fingerprint do not move; no native change;
  no render changes.
- **The server keeps up, and turning no longer lags behind the keys (2026-12-14, server, docs/SERVER_PLAN.md batch 1).** Cody's
  server logged 3,996 "fell behind" lines in the day, and from 20:20 Cody's input queue stood full for minutes (496 inputs dropped):
  about two seconds of turning and walking behind the keys. The two were one fault. Each tick grants a player one tick of input time
  (the speed-hack guard), so a dropped tick was input time never paid for; the queue grew by every drop and never drained, and when
  full it dropped the newest input. Now the time the loop drops is credited to every player (up to a second, forgotten once their
  queue is empty), a full queue drops its oldest input, and an input older than one already queued is refused. A pass catches up at
  most three ticks instead of six, reads the network between them and sends the world once, after the last; six back to back, each
  with a full broadcast, fed the next overrun. run-server.sh builds Release (OPENFPS_CONFIG=Debug for a debugger): Cody's server
  ran Debug. Log lines are written by a thread of their own, not the tick (the console blocks while a terminal or screen reader reads
  it), and "fell behind" is said once in ten seconds with its total. Three trace settings were read from the environment per vehicle
  or crossing per tick; now once. A crash exits 1 (so a service manager restarts it) and the orderly shutdown, which stores the
  players, runs whatever ended the loop. Players are stored every five minutes while they play, the longest unsaved first and one a
  second at most, their things left in their hands (a rider is stored where they got in). Wire hash d66ff904e3cb and door
  fingerprint 90de782fe5a3 do not move.
- **Night: faces turned from every lamp are lit by the ground's bounce (2026-12-14, graphics).** Cody's capture had a city bus beside
  the parking garage whose near side read olive-brown, darker than the asphalt. Measured: the side faces away from the only lamp near
  it, no drawn or culled lamp lights it (the 16-lamp cap is not the cause: 64 drawn lamps change it by one grey level), and the cube's
  ground below the horizon stayed a dark site's 2e-4 cd/m2 whatever the lamps lit, so nothing bounced. `ClearSky.GlowOf` now finds the
  light the photocell lamps put on the ground at the eye and the cube's ground sends back 0.15 of it (about 1 cd/m2 at 17 lux). The
  side reads (88, 83, 78) instead of (60, 55, 50), the road the same, day pictures unchanged (photocell lamps are off). New
  `lux=` probe in the camera instrument. Wire hash and door fingerprint do not move; no native change.
- **Closer doors shut again (2026-12-14, server).** Cody heard the Selby House lobby's reverb on Main Street: its front door
  stood open on the server, and of the city's 51 closer doors only 5 ever shut again. Three causes. A leaf's Jolt body took
  the door's transform for its foot, but every collider's transform is its middle, so since 2026-12-05 the body stood half
  its height up, in the wall over the door, and wedged. A leaf laps its jambs and head by gen_city's DOOR_LAP and stands in
  its floor's finish, so a body as big as the leaf wedged there too: the body is now only the part that swings clear,
  measured by rays against the fixed world round the shut leaf and the floor under its whole swing (carpet and tile out of
  the doorway stand higher than the slab under it). And a closer started only from fully open; it now also starts from a
  leaf driven open that has come to rest short. All 51 open fully and shut again (EveryCloserOnTheCityOpensFullyAndShuts...).
  No wire, door model or render change. Not yet heard.
- **White balance: the night picture is no longer brown (2026-12-14, graphics).** Cody's captures had a peach cast over
  the whole night and the garage cream. Cause, measured with grey cards under a lantern: the lantern's 4000 K light
  (1.41, 0.92, 0.53 in linear sRGB) went to the display, whose white is D65, with nothing adapting to it; the tone curve
  keeps hue, so the pale card read (200, 163, 122). The eye now adapts: a CAT02 von Kries matrix in the post pass, to the
  illuminance-weighted mean of the daylight (taken as white) and the lamps' and fires' colours in sight, as the exposure meters
  them, by CIECAM02's degree of adaptation (0.90 by day, 0.74 under a 20 lux street), moved towards over 2 s. The card becomes
  (178, 167, 159); noon and the unlit night are unchanged to the value. The bus's blackness was the test: its night stills used a
  fixed EV 4 and two hand-placed lamps; with real lanterns the meter picks EV 1.0 and the paint reads (250, 241, 229), and a lit
  deck behind does not pull the meter down. BusNightPictureTests now uses the game's lanterns and exposure. Native change
  (adapt.mat, `ofg_white_balance`): lib rebuilt for Linux, the Windows library is not. Wire hash and door fingerprint do not move.
  Not yet judged by Cody's eye. See docs/GRAPHICS.md.
- **Garage at night no longer blown out (2026-12-14, graphics).** The garage's lamp installation put about 110 lux on
  the deck (285 panels of 3,600 lm a level, set by uniformity), 25 to 45 times the street's luminance at the street's
  exposure, so the open sides were one cream glow. Parking now uses a 600 lm panel and 18 lux at uniformity 0.5 (IES
  RP-20 range 2 to 20 lux): the deck throws up 14 to 25 lux where it threw 68 to 87, and columns, decks, ceilings and
  cars show. Day view outside the garage is pixel-identical. Wire hash and door fingerprint do not move; no lib change.
  Not yet judged by Cody's eye. See docs/GRAPHICS.md.
- **The city bus at night: a saloon behind the glass (2026-12-14).** Two faults seen at the garage. The front looked
  open and the garage showed through it because the windscreen and side windows are glass holes (no inside face)
  and the saloon behind them was empty with a near-black underbody lining: nothing opaque stood behind the glass
  but a low dash wall, so the street showed through. The body looked nearly black because the white paint
  (albedo 0.78) was backlit by the garage and the street-lamp spots do not reach its side: that is the garage
  lighting and exposure, left to the agent on it. A vehicle whose side windows run 6 m or more now has a saloon
  (`MeasuredBody.SaloonOf`, no bus-only case, so the school bus has it too): a mid-grey liner on each wall (the lower band at 0.35 of the
  upper's light), a light strip along each side of the ceiling, seat rows and poles, ending at a bulkhead 1.8 m behind the
  front so the windscreen shows a dark cab. Emissive surfaces, not lights, so nothing
  leaks through walls and the GPU cost is 6 more boxes per bus. The strips give 130 lx on the floor (Georgia DOAS
  Cat 2 Transit Bus Specification, seating area lighting: 15 fc = 161 lx at the seat, aisle 10 fc = 108 lx), at
  0.45 utilisation, 4000 K; the liner shines at 108 lx times albedo 0.3 over pi (20.6 cd/m2). By day the liner is
  there and nothing shines. Cars have no saloon. Client graphics only: no native change, wire hash and door
  fingerprint do not move. Stills in ~/.cache/openfps-build/busfront-out. See docs/GRAPHICS.md.
- **Skin gloss (2026-12-14, graphics stage 7, step 5).** Skin roughness 0.5 to 0.63 (alpha 0.25 to 0.40; Weyrich et al.
  2006 Torrance-Sparrow m, mesh without pores): under a lamp and a headlamp the brightest head pixel falls 20 % and
  the spot is 3 times wider, so the small mirror-like spots become a broad sheen. Reflectance and colours unchanged.
  Client graphics only: no native change, wire hash and door fingerprint do not move. Not yet judged by Cody's eye.
  See docs/GRAPHICS.md.
- **A car body's leak raises only what crossed it (2026-12-14).** A body in the acoustic scene (VehicleShells, on since
  2026-12-05) has no diffraction, so `VehicleShadow.Leak` adds back what goes round it by raising the path by up to
  1/T, T the body's own transmission. It raised the whole path, also when the path's level came round a building or
  in by a door and never held T, and once for every parked car the straight line crossed. In Cody's capture of
  2026-12-14 a lorry (cummins_compound) 47 m away behind Selby House, 85-95 percent blocked, played at about 0 dBFS
  inside the lobby with band gains of 73, 59 and 13 (+37, +35, +22 dB): outside sounds through the walls, and the
  lobby's tail buried under them. The path now carries what crossed the scene on the straight line (the clear share
  and the through share per band) and the leak raises only that share, the path keeping the better of it and its
  other routes, never above 1. Test: a path in by a door with a wall and a bus on the straight line keeps the door's
  level. Wire hash and door fingerprint do not move. Not yet heard.
- **Skin by population (2026-12-14, graphics stage 7, step 5).** A person's skin is drawn from the Census and He et al.
  tables, not evenly along the melanin axis: the id picks a group from Census NC-EST2025-SR11H (Vintage 2025, July 1
  2025: Hispanic 20.52 percent, not Hispanic White 56.11, Black 12.26, Asian 6.65, the rest 4.46), then a Fitzpatrick type
  from He et al. 2014 Table II for that group (the rest takes the share-weighted mix, an estimate), then a place evenly
  across that type's band of the axis. The group is read once and never stored or shown. Tests: group shares within 1
  point over 10,000 ids, type shares in each group within 1 point over 1,000,000 ids. Stills read by eye: a varied
  crowd, pale to deep brown. Client graphics only: wire hash and door fingerprint do not move. No sound change. Not yet
  judged by Cody's eye. See docs/GRAPHICS.md.
- **The acoustic worker is a job of the work pool (2026-12-14, stage 1, step 8 of the bake plan).** With the host's
  pool started, `AsyncAcousticWorker` starts no thread: its runs are one Query job that runs whole runs back to back
  for up to 30 ms a step and is queued again while requests wait, so the simulator is still used by one thread at a
  time. A first cut that ran each part of a run as its own step left answers seven times older on the busy street, as
  each step queued behind aged Trace and Build jobs; whole runs per step fixed it. Busy street, 12 CPUs, four runs each
  interleaved: answers 34, 25, 33, 36 ms old on average against main's 22, 25, 26, 30; at 17 workers 64 against 97. Mix
  and Trace jobs no later than on main. With no pool started the old thread runs, so stored streams are equal to the
  bit. Not yet heard. Wire hash and door fingerprint do not move. See docs/BAKE_AND_SCHEDULE.md.
- **Clothes show a weave (2026-12-14, stage 7 step 3, step 2).** Garments take a
  cotton jersey knit (tops) or a denim twill (trousers) as normal, roughness and shade, from a procedural atlas made at
  start-up (four layers, nine mips, no file in the package; the plan's shipped CC0 atlas was not needed), laid on the
  rest pose by triplanar mapping because the body has no texture coordinates, and the cloth stands out of the skin by its
  thickness (0.25 to 3 mm). It flattens by mips and is off past 40 m, so there is no shimmer and LOD 2 carries none.
  Pitches and thicknesses are estimates. Dark trousers show blue between the legs in
  front-lit noon stills: it is the test sky's colour in the sun's shadow, with no occlusion from the other leg. A midline
  occlusion rule was tried and taken out (it blotched the chest and navel); a per-vertex baked occlusion is the later fix.
  GPU ms on the busy street at night did not move beyond the runs' spread (Vulkan 5.5 to 5.8 both, OpenGL 8.3 to 9.6
  both). Picture change: people's clothes up close; sounds none. The wire hash and
  door fingerprint do not move. Library sha256 da6e8815ee07d2de306c90cc87c6798fd81b6235c51511ce3476ceba083d7426.
- **A baked reverb tail can be read from cells, off by default (2026-12-14, stage 3 step 1 of the bake plan).**
  The listener's tail can be baked ahead with Steam Audio's own reflections, order 1 at 2 m in rooms and at hard
  places and 8 m outdoors: 270 cells of 64 m for the city, 45,291 probes, 214.8 MB after Brotli, 2.9 min on 12
  cores. The reader loads a cell and its eight neighbours as Build jobs, checks the geometry key (the version moves
  only when the geometry changes, not when the listener moves), and answers: on `--busy-street sec=40 warm=15
  graphics=cpu hour=12`, three interleaved runs each, 9 cells loaded in 9 loads and 167-168 of 170 listener traces
  answered (98 %). All cores were 8.758 / 8.899 / 8.825 off against 8.866 / 8.854 / 8.824 on, TracedReverb 0.180 /
  0.185 / 0.176 off against 0.186 on (median), so the bake did not lower the cores: the last trace's simulator ran
  24-26 ms baked against 21-23 ms live, and the read-back and SmoothTail took 36-47 ms, of which SmoothTail 28-39
  ms, unchanged by the bake. A missing or stale cell traces live. Off by default: `OPENFPS_TAIL_BAKE=<folder>` and
  `/bakedtail on | off`; not yet heard. The wire hash and door fingerprint do not move.
- **Cotton, Denim and Wool are materials (2026-12-14, stage 7 step 3, step 4).** Rows for the cloth the drawn people will
  wear: aliases of Fabric in the acoustic registry, so every sound is the same to the bit, and a light card each (cotton
  0.55, 0.53, 0.50; denim 0.06, 0.10, 0.20; wool 0.40, 0.37, 0.32; estimates, as no open cloth measurement was found).
  The light-card test accepts a card for an alias and its estimate ceiling is 34 (was 31). Nothing draws from them yet.
  Wire hash 1d7a2452ef53 to d66ff904e3cb (`OpenFPS.Materials` is wire source: the server and the Windows client deploy
  together); door fingerprint bcc59e0dabdf to 90de782fe5a3 (`AcousticRegistry.cs` is a door source), so the door renders
  are made again. No sound or render changes.
- **People are drawn in skin and cloth materials (2026-12-14, graphics stage 7, step 3, step 1).** A person's skin is
  Filament's subsurface model and their top and bottoms its cloth model (`skin.mat`, `cloth.mat`, `ofg_mesh_person`,
  `Scene.Person`; an older library keeps the flat colours). Skin colour is a continuous axis through the six
  physicallybased.info anchors (Skin I to VI) with a small haemoglobin shift and a subsurface colour that is the skin's own albedo tinted slightly red by Jensen 2001's figures (measured against grey cards, I:VI on the arm is 11.5 for the anchors' 12.0; it was 8.8 and Skin VI read amber), drawn evenly
  by id (`PeopleLook.MelaninOf`, the function step 5 replaces); clothes come from an estimated palette by id
  (`TopOf`, `BottomsOf`, replaced by the wardrobe step). A dressed person is four meshes where three were drawn. People no
  longer take the dirt layer or the wet clear coat. Native library rebuilt; Vulkan cost unchanged, OpenGL about 0.6 ms
  GPU higher inside the run-to-run spread. No wire hash or door fingerprint change, no sound change. See docs/GRAPHICS.md.
- **People dress for the weather (2026-12-14, graphics stage 7, step 3, step 3).** `Wardrobe.Of(id, weather)` is a pure
  function of a person's id, age, sex, the air temperature and the rain (`OpenFPS.Graphics/Wardrobe.cs`, replacing
  `PeopleLook.TopOf` and `BottomsOf`; a player's default look can call it with an account id). Insulation follows Schiavon
  and Lee 2013 (about 0.5 clo in summer, 0.66 in winter, with estimated cut-offs): tee or shirt, long sleeves, jumper, coat,
  shorts, trousers, jeans, and a rain layer for more people the harder it rains and the cooler it is. Each person has their
  own cut-off (a fixed comfort offset) and the crowd adds hysteresis, so nobody flickers. Sleeves and legs are cut by moving
  skin triangles between Skin, Top and Bottoms (`Wardrobe.Recut`), not by changing the mesh builder. Coat, skirt and hood are
  drawn as the nearest shell until step 6. Pictures change (clothes by weather); the client reads temperature and rain from
  the snapshot. No wire hash or door fingerprint change, no sound change. See docs/GRAPHICS.md.
- **The sun's aureole is drawn per pixel (2026-12-14).** The cube's 1.4-degree texel against the aureole's 0.27-degree core
  drew polygon contours round the sun. `aureole.mat` draws the same law analytically (share 0.02, radius 0.27 degrees, reach 20
  degrees, ClearSky's flux bookkeeping); the cube faces and the reflections are the plain sky (`Cube.ReflectionFaces` is gone,
  `Cube.Aureole` and the last argument of `ofg_sky_cube` carry the figures). Ring mean on the city noon still is the same to
  about 0.6 levels, the contours are clean in the equalised crop, the road under a parked car is unchanged. The rings that
  remain come from the post chain. Native library rebuilt (a render change in the sky near the sun only); no wire hash or door
  fingerprint change (no wire-library source touched), no sound change.
- **The reverb tail workers are the pool's real-time lane (2026-12-14, stage 1, step 7 of the bake plan).** With the
  host's pool started, `TailWorkers` asks `WorkPool.StartLanes` for its one or two polling threads instead of starting
  them itself; the pool owns them and ends them on `Stop`. They are not workers and not part of the reserve (`Cores`
  does not change), since a tail block must never queue behind a Trace or Build job and the mixer never waits on them.
  The thread count is the same before and after. With no pool started the old threads run as before, so stored
  streams are equal to the bit. Lab (Release, 12 CPUs, interleaved against main 29e577be): the 8 s city load's
  mixer late blocks averaged 5.1 on main and 5.4 on the branch over seven runs each, the 30 s load 5.3 and 5.7, engine
  starves no worse in the quiet runs and lower on the branch in the heavy ones, the busy street starved nothing on either
  side with no late tail block and the tail workers at 0.33 to 0.37 cores against 0.38 to 0.40; the same at 17 workers.
  Two tests cover the lane. Wire hash 1d7a2452ef53 and door fingerprint do not move. See docs/BAKE_AND_SCHEDULE.md.
- **The burning car's smoke test measures a share of the sky's light, not levels (2026-12-14).**
  `By_day_a_cars_smoke_darkens_the_sky` fell to 23.4 levels (limit 25) after the sky was evaluated in the game's axes.
  The cause is that change alone (the aureole and the reflections' faces change nothing: the same 23.4 with the old
  native library): the yard looks north at noon, away from the sun, and the sky there now draws 98 levels where the
  mirrored sky drew 168, so the same smoke takes fewer levels off it. The smoke is unchanged and lit as before (sun and
  ambient on a cloth diffuser of albedo 0.1); it lets 0.56 of the sky's display light through now, 0.39 before. The test
  now takes the pixels that lose over a fifth of their linear light and requires a mean ratio under 0.7. Test only; no
  wire, door or render change.
- **The wet-floor picture test meters the view, as the game does (2026-12-14).** `Rain_darkens_the_open_floor_and_not_the_floor_under_a_roof`
  failed (246 dry against 244 wet) since the Neutral tone mapper. Not the shoulder and not the exposure rule: the test
  built its scene without the camera's direction, so the meter read only where the eye stands, in the roof's shade (EV
  11.8), and the sunlit 0.3 floor drew at 246 of 255. The game always passes the direction; with it the meter reads EV
  13.7 and the open floor is 195 dry, 147 wet, the covered floor 82 either way. Test only; nothing in the game moves.
- **The sun's aureole no longer lights shade (2026-12-14).** After the sky colour change the road under a car at noon
  drew 55 against 93 for open road (limit 0.25 of its light) and two rain tests fell under their limits. The sky's
  light was not too high (luminance, harmonics, horizontal lux unchanged). The aureole in the cube reached shade through
  the glossy reflections, which the sun's shadows do not take it out of. The reflections are now filtered from the faces
  without the aureole (`Cube.ReflectionFaces`, a last argument of `ofg_sky_cube`); the picture keeps it. Under the car 12
  against 93. The rain-streak and puddle-ring limits move from 0.1 and 0.3 to 0.05 per cent (read 0.09 and 0.1; the
  physical sky is a gentler gradient behind drops). Native library rebuilt; wire hash and door fingerprint do not move.
  See docs/GRAPHICS.md, "The aureole is not in the reflections".
- **A box on a wall no longer darkens the wall under it (2026-12-14).** Under each window air conditioner in the city's
  daytime picture the brick had a vertical dark band as wide as the box, down to the pavement. Not the car-shadow
  rule (with every occluder removed the band is identical) but the wet map: the box is a cover over the cell in front
  of the wall, so `wet.fs` gave the wall the dirt of covered ground and `sky.fs` the covered share of the sky map. A
  face that stands is now under cover only where the cover reaches out three cells (1.5 m) from it; a box on the
  wall does not, a porch's roof or a ceiling does. The wall at 13:00 is as bright under the box as beside it (0.62
  before, 1.0 after in `WallUnderBoxPictureTests`); the road under a car still darkens. Graphics only, the native
  library is rebuilt; wire hash and door fingerprint do not move. See docs/GRAPHICS.md, "A box on a wall".
- **People keep apart, the suit edge is a line, the hip skin is softer (2026-12-14, stage 7).** Walkers shared lines and
  start points and stood inside each other, or passed through each other on a narrow pavement; each tick now eases
  overlapping pairs apart across their line (nearest 0.561 m of two radii 0.60 over 900 s of the city, biggest move
  0.174 m a tick; was 0.000 m), the dead and held ones left where they are. The grey suit's border is cut where the
  two surfaces' weights are equal instead of along whole triangles, with the skin still closed and the same draws.
  The walking leg was never longer (x1.004 to 1.008, volume within 0.7 per cent); the stretch was in the hip skin
  (edges 2.5 times), and softer hip weights cut it about 15 per cent (the knee of short and heavy bodies is
  unchanged). Walkers that overlap are separated by entity id within 5 cm, in id order, with stacks fanned by id rank
  and the drift back at 0.5 m/s, so a minute of traffic rounded differently every step stays inside the rule for other
  maths (`PhysicsCrossMachineTests`, also at 4 processors). The stride of other people in the client is now in
  proportion to their leg length (Alexander; 1.3 to 1.5 legs a stride, Inman, Ralston and Todd 1981): the thigh swing
  across the five bodies is 21.5 to 24.3 degrees where it was 19 to 36. That timing is client only, so the footsteps of
  other people change in the game (shorter ones step faster), and no stored stream moves for it. The wire hash moves,
  because `OpenFPS.Physics/BodyPose.cs` is one of the wire's library sources, so the server and the Windows client
  deploy together; the door fingerprint does not move. The stored traffic track and PeopleReplay streams moved because
  walkers' positions do.

## 2026-12-13
- **The traced echoes run on the shared pool (2026-12-13, stage 1 step 9 of the bake plan).** `TracedEchoes` traced on a
  thread of its own with a two-thread simulator. With the host's pool started it is now a stepped Trace job (prepare,
  then the one `RunReflections` call, a Trace lease each), due again 125 ms after the last trace ended, and the simulator
  has one thread. The thread is gone; with no pool started (tests, some labs) it is as before. On the busy street the
  echoes' answers are about 3 ms older on average (13 to 16 ms, of a 125 ms refresh) because one thread traces a little
  slower than two; the pool's Trace jobs were never late. `WorkPool.IsStarted` says whether a host started the pool.
  `--busy-street` now prints the traced echoes' traces, thread time and answer age, the pool's late jobs per class and
  the threads alive. Nothing stored or rendered moves; wire hash and door fingerprint are unchanged.
- **The daytime sky is not peach, and the sun has an aureole (2026-12-13).** At 13:00 on 1 January (sun 21 degrees up) the
  horizon was peach like a late afternoon's and the sun a small flat disc like the moon. The cause was one mirror: the sky
  cube is sampled in Filament's frame (z reversed from the game's) and was worked out in the game's, so its bright warm sun
  side stood opposite the sun's disc (a 100-times aureole showed up behind the viewer). `ClearSky.Make` now evaluates the
  sky in the game's axes for each texel; the harmonics (so the sky's light on walls) and the town glow's direction were
  mirrored the same way and are right now. Two things on top: Preetham's chromaticity is too warm and saturated toward the
  horizon at a mid-height sun, so the colour now comes from a physical reference table (`SkyChroma`, generated by
  `tools/sky_chroma.py`: single and second-order scattering with ozone and ground bounce) and Preetham gives only the
  luminance; dawn and dusk stay orange and night is unchanged. And the cube adds a circumsolar aureole (2 per cent of the
  direct beam, half brightness at the disc's radius, cut at 20 degrees) to the picture only, with the cube 64 texels a face
  instead of 32 (a new sky costs the render thread 7.8 ms, was 4.7). The disc itself is still Filament's and the bloom is
  the native one's, untouched. Wire hash and door fingerprint do not move.

- **People are drawn with fewer triangles at a distance (2026-12-14, graphics stage 9).** `Crowd` makes each body with its
  two reduced skins (6,758 and 1,688 triangles against 27,036). The levels build on a pool job of their own (bodies are made at the full skin until then, and made again with levels once built, the old one drawing meanwhile), and `Crowd.Draw` picks the
  level the person's distance, the 60 degree field of view and the picture's height give (`PeopleLod.ChooseForScreen`,
  with its dead band), so a switch builds nothing on a frame. Shadows use the screen's level, as the engine gives no texel
  size. On the night busy street the person triangles in the view fell from 1,332,288 to 121,584, the lamp passes' from
  1,210,822 to 811,860, and the GPU mean from 8.7 and 8.3 to 8.2 and 8.0 ms (three alternated rounds; the loop and render
  thread did not move beyond the spread). A person at 25 m and 70 m differs from the full skin in at most 0.013 % of a
  frame. Wire hash and door fingerprint do not move. `PeopleLodPictureTests`, `PeopleLodTests`.
- **The first one-off of a login no longer compiles the placement pipeline on the placement pass (2026-12-13).**
  The city login's dearest `OneOffSounds.Update` was the first AR-15 shot, 11-24 ms on main: with the new per-sound
  timing (`--city-load plays=1`) its first play was 8.8 ms in a 10.8-11.0 ms update, against 2.5-2.7 ms play and
  2.7-2.9 ms update for the same weapon's later shots. Of the first update, `JitInfo` counted 6.3-6.4 ms compiling
  on the placement thread: 3.2 ms in `QueueReflections` and its image-source search, the rest in the early-echo
  search, the acoustic path and the entry to `QueueEarlyEchoes`; its searches themselves were 0.3-2.4 ms. A
  different weapon's first sound in the second login paid again (pistol 5.6-8.7 ms against 2.6-2.9 ms later), so it
  was every kind's first sound, not one sound id. `DOTNET_TieredCompilation=0` (20.2 ms) and
  `DOTNET_TC_QuickJitForLoops=0` (19.3 ms) made the first shot slower than quick JIT's 10.2 ms with
  `DOTNET_TieredPGO=0`, which is what first-call compilation looks like: optimizing the methods up front costs
  more than quick-JITting them. The fix is `OneOffSounds.WarmPlacement`, run as a Build job by `AudioWorld` when the
  map's reflecting faces are in: it runs the early echoes, the facade reflections, the higher orders, the copy
  queues and the path once with a throwaway source, and throws the answer away. Nothing is queued or rendered on
  the warm thread (`QueueEcho` and `DiffusedId` return early there), and it calls only the hand-rolled tracer, never
  Steam Audio (a 2026-10 warm-up that called the simulator from another thread crashed the process). It also
  warms the play loop's small helpers and the value-type list Adds, and hands its grown near-face/hit lists back
  for the placement thread (`EngineReflections.AdoptScratch`); `PrepareThreadScratch` makes the placement thread's
  face bitset at map load. On three interleaved `--city-load sec=30 repeat=2` runs the dearest update was 61.1,
  17.4 and 8.8 ms on main and 6.3, 4.7 and 6.0 ms on the branch; the first AR-15 shot was 1.0-1.3 ms in
  reflections, 0.5-0.6 in early echoes and 1.9-2.6 in path (main: 3.8-30.2, 0.8-21.6 and 2.1-6.5). With `plays=1`
  the first shot's play fell to 3.4-4.1 ms in a 4.8-5.9 ms update, against 1.8-2.8 and 1.9-2.9 for the ones after
  it: the remaining 1-3 ms is the first shot's own path search at its geometry and its event bookkeeping, not
  compilation (`JitInfo` 0 in the play, 1.3-1.5 ms in the update under load). `OneOffWarmUpTests` places a first
  knock with and without the warm-up and holds every queued voice equal, and checks the warm-up starts none. No
  stored stream or render changes; wire hash and door fingerprint do not move, and the boundary and package
  ratchets are unchanged.
- **The engine render pool runs on the shared work pool, and the pool's reserve scales (2026-12-14, stage 1, step 6 of the bake plan).**
  With the work pool started, each engine and machine voice is a Mix job queued by when the mixer will have played
  what its ring holds, and the pool's own render threads are not started; without a pool the old threads run as
  before, so stored streams are equal. The pool keeps a third of the CPUs back, at least 3 and at most 7 (Cody,
  2026-12-14), so a 12-thread CPU gets 8 workers, not 5. City login on 12 CPUs: main starved 197, 32, 221 in the 8 s
  run and 1125, 5817, 2051 in the 30 s one; the branch with 8 workers 0, 1, 0 and 379, 49, 0; with 17 workers 0 in
  all six. Wire hash and door fingerprint do not move.
- **The tail read-back reads the simulator's buffer instead of convolving it (2026-12-13, stage 1 of the bake plan).**
  Each trace of `TracedReverb` and each source of `LateField` got its samples out of Steam Audio by running an impulse
  through a private reflection effect, which costs its partitions squared: 375 blocks of 256 for the 2 s result, 111 ms
  a trace against a simulation of 15 ms. The result handle in fact holds the IR already cut into blocks and
  transformed, so `IrSpectrum` inverts those blocks directly (two channels to one transform): 7.5 ms for all nine
  channels, and `LateField` only from its window's block on (2 ms against 4). The same trace read both ways differs
  by 4e-7 of the omni peak in every channel, 2e-6 dB in any octave band, 0 samples in onset, 1e-7 in the late
  covariance, so nothing audible moves and no stored stream changes. The layout is not in the header, and a wrong
  guess at it would be an access violation, so the direct read is allowed only on Linux with the exact
  `libphonon.so` it was tested on (SHA-256 of the file the process has mapped, from /proc/self/maps); anything else,
  Windows included, convolves as before and says so once in the log. The first trace of a process (and the first
  `LateField` source) reads its handle both ways and turns the direct read off for the session, with one warning, if
  they differ by more than 1e-5 of the omni peak; every read also checks the handle's counts and falls back if they
  do not fit. `IrSpectrumTests` (opt-in, OPENFPS_STEAMAUDIO_TESTS) traces a small room and holds both reads to 1e-5. On `--busy-street sec=40 warm=15
  graphics=cpu hour=12` the TracedReverb thread went from 0.47 to 0.16 cores, LateField from 0.20 to 0.09, TailWorker
  from 0.38 to 0.23. Lab: `--bake-tail mode=readback` compares both reads, `--late-field check` likewise. The 256
  block is the faithful one (the IR is blocked at the simulator's own frame, so a convolution at 4096 reads it wrong),
  and the silence after 0.6 s at some points is the scene's, not the convolution's. Wire hash and door fingerprint do
  not move.
- **The city login's worst placement pass is a first gunshot, not the work pool (2026-12-13).** The branch showed a
  steady worst pass 5 ms above main's, always at second 14, in the one-offs part. `--city-load` now prints where
  `OneOffSounds.Update`'s dearest update went (registering finished renders, the follow steps, early echoes,
  reflections, higher-order copies, the acoustic path, the last sound placed). Both sides show the same thing: the
  dearest update is the first AR-15 shot, 11-24 ms, of which its reflections take 6-10 ms and its path 2-3 ms;
  registering renders is 9 renders in 0.6-1 ms in all (the dearest one 0.1-0.3 ms), so a time budget on
  registration would change nothing and was not added. Main 24/15/14 ms, branch 20/11/14 ms in three interleaved
  runs. No wire, render or stream change.
- **Build and load work moves onto the work pool (2026-12-13, docs/BAKE_AND_SCHEDULE.md stage 1, steps 2, 3, 5).**
  The one-off Task.Run and niced-thread builds (voice and one-off renders, climb tables, cabin trims, source fields,
  tyre bands, ear timbres, litter, air feed, imported bodies) and the loaders (geometry, tile acoustics, sky, people,
  pictures, the acoustic bake) are Build jobs on `WorkPool`. The door prewarm is cut into one-door steps instead of holding a thread per list. The clients and the
  lab start the pool before the audio engine. Nothing placed or rendered changes: wire hash and door fingerprint
  do not move.
- **Graphics stage 9: a shorter lamp shadow reach (2026-12-13).** `LampField.WindowLoss` 0.1 to 0.356, so every lamp is
  drawn to 1.5 times its cone's landing, not 2.1 (a main-street fitting 46 m to 33 m), which also cuts how far its
  shadow map draws. Busy street at night: shadow-caster draws a frame 258 to 207, lamp-pass meshes 211 to 160, OpenGL
  driver loop 0.49 to 0.43 cores, Vulkan GPU 6.2 to 5.5 ms. The pools' outer part is 3 to 7 per cent darker. Wire hash
  and door fingerprint do not move. See docs/GRAPHICS.md stage 9.
- **Thunder and glass no longer cut their work by the machine's cores (2026-12-13).** Thunder dealt its pieces to
  clamp(cores/2, 1, 4) buffers and a tempered pane dealt its dice and fragments to clamp(cores/2, 1, 6) workers, each
  worker with its own random stream, so the float sums and which dice fell when depended on the machine. They are now
  `Thunder.Buffers` = 4 and `GlassFracture.Workers` = 6, the figures a 24-core machine picked, so nothing changes on
  Cody's machine and the 12-core test runs; machines with fewer than 8 (thunder) or 12 (glass) cores now make the same
  sound. Cores still cap how many run at once. `Thunder.Options.Threads` still overrides. Wire hash and door
  fingerprint do not move.
- **The work pool, step 4: the engine tables build on the pool (2026-12-13, docs/BAKE_AND_SCHEDULE.md stage 1).** The
  far engines' table builders (up to three niced threads) are gone: each is a lane, a job of the pool's Build class cut
  into steps of a few milliseconds of the recording (`EngineTable.Recording`), so no worker is held for a model's half
  minute. What a table holds does not change by a bit, whatever the worker count or order of steps (tests against
  hashes of tables made before the cut; the game's own tables compared too). The 512 MB budget, the order models are
  built in and the half-rate fallback until a table is ready are unchanged. Wire hash and door fingerprint do not move.
- **The work pool, step 1 (2026-12-13, docs/BAKE_AND_SCHEDULE.md stage 1).** `WorkPool` in OpenFPS.Native/Platform:
  one set of workers with five job classes (Mix, Placement, Query, Trace, Build), a floor of workers for Mix and
  Placement, trace leases, promotion of a Trace job after 2 s and a Build job after 10 s, late counts per class,
  steps that ask to be queued again, a Manual mode for replays, and a pressure reading. Nothing uses it yet, so no
  stream, render or hash moves; wire hash 044f3dc2b7d4 and door fingerprint 86b7d2f299bb stay. Eighteen tests in
  WorkPoolTests.
- **A car's shadow is one mesh (stage 9).** A car's body shadow and its wheels' tyres, rims and trims are joined into
  one skinned shadow proxy per car, a bone for the body and one for each wheel kept at the wheel's pose, as the door
  leaves do; the wheels stay in the view and stop casting. Busy street at night, alternated runs: shadow-caster draws a
  frame 257 to 197, wheel casters 304 to 22, FEngine::loop 0.37 to 0.305 cores (OpenGL) and 0.345 to 0.277 (Vulkan),
  render thread 2.4 to 1.95 ms on Vulkan; Vulkan's GPU time rose about 0.5 ms (the proxy draws the whole car in a pass
  that touches only a wheel), OpenGL's did not move. The picture is byte for byte the same in the new test. Leaving a far
  car's rims undrawn was measured and left out: 0.01 cores, inside the spread. Lab: `without=carshadow`. Wire hash and
  door fingerprint do not move.
- **People nothing shows are parked (stage 9).** A person `BoneReach` does not need is handed to the picture
  `Hidden`: their meshes are placed 100 km out, so no view or shadow pass reaches them, and a frame that needs them again
  places them and sets their current walk. Measured on the night street: the loop moved 0.385 to 0.37 cores (inside the
  spread; people cost 0.10 in all, and Filament'still pays for a parked renderable), Vulkan's GPU time fell from 7.5 to
  6.0 ms. A call that takes a mesh out of the scene is the next lever. Lab: `without=hiding`. Wire hash and door
  fingerprint do not move.
- **People drawn cheaper, measured (stage 9).** A person's bones are set only when they can be seen or their shadow
  can fall where something is seen (`BoneReach`, in the view widened for a turn, a shadowed lamp's or beam's cone, or on
  the sun's or moon's shadow line); nothing seen changes. Measured on the night street: people cost 0.18 cores of
  FEngine::loop, of which bones and triangles are almost nothing and the rest is each person as a renderable, so the
  bone lever moved the loop 0.50 to 0.47 (inside the spread). The part that pays needs WorldPicture (docs/GRAPHICS.md,
  "Stage 9, people drawn cheaper"). Lab: `without=bones`, `kept=N`. Wire hash and door fingerprint do not move.
- **Bake stage 0 measured (2026-12-13).** Two lab instruments, `--bake-tail` and `--bake-pairs`, measure on the city
  what a bake of the fixed-geometry acoustics would hold, cost and miss; docs/BAKE_AND_SCHEDULE.md, "Stage 0,
  measured", has the numbers. The tail and the late field's ratio in rooms are worth baking; the routes (43 ms to
  build the whole graph) and the barriers (cheap where a bake is right, wrong where they are dear) stay live. Two
  live traces disagree on decay time indoors 30 % of the time, so no bake can meet the standard's 5 % there. The
  tail's lab hooks in TracedReverb leave the game as it was. Lab only, nothing audible; wire hash 044f3dc2b7d4 and
  door fingerprint 86b7d2f299bb do not move.
- **Vulkan draws the pictures by default (Cody, 2026-12-13).** A new settings file, or one whose backend word is
  unknown, now starts the pictures with Vulkan; OpenGL is still `/graphics opengl` and the Settings drop-down, and
  either falls back to the other if it cannot start. A `client.json` that already names OpenGL keeps it, since a
  saved file cannot tell a choice from the old default: `/graphics vulkan` changes it. In stage 9's lab at night
  Vulkan drew 49.7 frames a second against OpenGL's 32.9. Wire hash 044f3dc2b7d4 and door fingerprint 86b7d2f299bb
  do not move.
- **Door leaves cast their shadow as one mesh a neighbourhood (2026-12-13).** A moving piece (always a door leaf:
  532 on the city, 457 opaque and 75 glass) now belongs to a group, one cell of a 48 m grid split at a skinned
  mesh's 255 bones, and the group's opaque leaves cast through one skinned shadow proxy whose bones are the
  leaves' poses; each leaf's own mesh stays in the view and stops casting once its group's proxy is in the scene,
  and cast on its own again until a proxy remade after an arrival or departure is ready. Glass and water stay out;
  a leaf with no opaque surface is left alone. A leaf is known by its door, since alike doors share a piece and
  stream in and out. The join is made on the picture's Runner thread. The city's 532
  moving pieces make 48 groups, largest 48 leaves, 37 proxies, 5,364 triangles. No C-face call changed: four
  unindexed corner vertices a leaf size the culling box for its whole swing. Wire hash 044f3dc2b7d4 and the door
  fingerprint do not move. On the busy street at night shadow caster draws fell from 418 to 257 a frame; at the
  60 fps cap frame and GPU time stayed within noise (docs/GRAPHICS.md, "Stage 9, fewer draws in the shadow passes").
- **Picture quality and a frame rate limit (2026-12-13).** The settings part of graphics stage 9, no graphics card
  needed. `/graphics fps 30|60|120|144|165|off` (and the Settings dialogs' "Frame rate limit") caps the pictures,
  60 by default and taken at the next frame; `OPENFPS_GRAPHICS_FPS`, when set, still wins for the run and is not
  saved over the player's choice. `/graphics quality low|medium|high` (and "Picture quality") chooses how many of the
  drawn lamps keep a shadow map (16, 6 or 0, given to the lamps that light the eye's surroundings most), the sun's
  cascades and reach, ambient occlusion, and the car beams' shadows; High is today's picture value for value, from
  one table (`Pictures.QualityTable`), and Medium and Low are first guesses not yet measured on a card. The settings
  are in `client.json`; unknown words fall back to High. Wire hash 30225ed3b373 and door fingerprint 86b7d2f299bb
  do not move (docs/GRAPHICS.md, "Stage 9, quality and frame rate settings, as built").
- **Stage 9 measured: where a night frame goes (2026-12-13).** `--busy-street window quiet` draws the real simulated city at night in a real window, with a walking eye, switches to leave each feature out and a mesh census; the lamps' shadow passes cost 0.6 of the driver thread's 0.85 cores, people 0.23 to 0.33, cars 0.08 to 0.23, everything else under 0.06 (docs/GRAPHICS.md). Lab only, nothing in the game changes, nothing audible.
- **The meter sees the lit pools (2026-12-13).** From Cody's night recordings in the city: with no lamp lighting the floor
  under the eye the meter aimed at the moon's EV100 -6.8 even with lamp-lit pavement in full view, and a walled-in spot
  facing a lamp-lit wall (engine -9.2, 85.4, east) aimed at -12.8 and drew 48 % white. The eye adapts to what it sees as
  well as to the floor under it, so the light the lamp pools in sight send to the eye now counts, the larger of that and
  the floor's, both where the eye stands and in the view. A pool sends reflectance (its landed surface's material) times
  the lamp's lumens times the cosine at the pool, over pi d squared, and never more than reflectance times the light at
  its middle, since a pool close by fills the view and is not a point. The pools in sight do not depend on the heading, so
  Steady keeps them. The walled-in spot now aims at EV100 2.53 and the lab picture there is 0 % white; the spots of Cody's
  walk with a lamp lighting the floor meter as before. The exposure log line gives the pools' lux. Nothing is heard.
- **A scene's first frame always sends the hidden light (2026-12-13).** A client joining at night drew every open matt
  face white: the client took a new scene's hidden light to be zero, the night's is zero, so it never sent one, while the
  native scene held a non-zero one (what wrote it is not found). Until it has sent one it is now unknown, and the first
  frame sends it. The bottom quarter's mean grey at a midnight start went from 253 to 175.
- **The game loop carries the pictures only as a handoff (2026-12-13).** The loop used to fill every frame's bodies,
  fire, sky, light and requests itself; it now poses the camera and hands one immutable handoff (snapshot, pose, own
  id, clock, wind, world time) to a "Pictures" thread, which does the rest in the same order and publishes frames as
  before, taking the newest tick and filling only once the render thread has drawn the last one. The frames are the
  same field by field (PictureHandoffTests). Both heads' loops now wait to a 5 ms deadline (200 Hz) instead of
  sleeping 5 ms after their work, which is where most of the rate came from. On the busy street (Release,
  graphics=cpu, three runs each, day and night): the loop's work fell from 5.7 to 8.0 ms an iteration to 3.6 to 4.8,
  and its rate rose from 83 and 96 Hz to 170 and 158; the pictures' 0.5 to 0.7 ms mean and 9 to 23 ms worst left the
  loop for its own thread. Its worst iteration is still the audio update placing every source on the loop: 7 to 10 ms
  a pass before the change and 9 to 11 after, 43 to 254 ms at worst, so the 8 ms target is not reached until that pass
  moves too (docs/EFFICIENCY.md, stage 9). Nothing heard or seen changes; the wire hash 30225ed3b373 and the door
  fingerprint 86b7d2f299bb do not move.
- **The client's middle-sized garbage collections (2026-12-13).** On the busy street (no pictures here; three Release
  runs) the gen1 collections fell from 1.33, 1.57 and 1.57 a second to 0.03, 0 and 0, the pause from 6.2, 7.7 and
  5.9 ms a second to 3.0, 3.4 and 1.5, and what survives out of gen0 from 6.8, 7.1 and 6.7 MB/s to 1.7, 1.3 and 1.2,
  with server GC in both client project files. The code is exact: a state packet merges its states without a predicate
  and closure per state, the reverb buses' portal leakage is a loop not a query, the traced echoes keep their lists,
  the voice budget's candidates are values, and a recorded take's correction is looked up once per sound, not 250 times
  a second. At a city login the load's collections fell from 153 to 15 and its pause from 592 to 190 ms. The garbage
  rate itself is not halved: most of what is left is the traced reverb's responses, the engine tables' recording and
  the acoustic worker, ranked in docs/EFFICIENCY.md stage 10 for `sound-cpu`. Wire hash 30225ed3b373 (unchanged from
  the branch's base) and the door fingerprint 86b7d2f299bb do not move. In the library, `ScoredCandidate` is a value now (docs/LIBRARY_CHANGES.md).
- **The sound's CPU, measured; two exact cuts (2026-12-13).** Stage 11. On the busy street the sound's threads total
  8.4 to 8.6 cores here (EngineRender 4.1 to 4.3, AcousticWorkerT 1.0, engine-table recording 0.9, .NET pool 0.5,
  mixer 0.44, TracedReverb 0.38); the game's cached tables take the 0.9 away. The tyre octave bank now filters its
  eight bands as vector lanes (Bank.Next, 20 % fewer samples in a matched engine-bench trace) and a backward waveguide
  with no steepening skips its delay division (WaveLine.Write, 18 % fewer), both bit-identical: the lab's nine engine
  renders pass `--pool-cost diff` unchanged and the three replays plus PlacementThread pass (53 passed, 3 skipped).
  The fused CombustionGas temperature solve was tried and left out (bit-identical but slower). Halving without changing
  a sample was not reachable and is the question this run stops on (docs/EFFICIENCY.md, stage 11).

## 2026-12-12
- **Night frames at 60 again (2026-12-12).** Each of the 16 shadowed lamps drew every caster in its cone again, and
  the driver thread was the limit: Vulkan at night 55.7 frames a second with 881 refused, OpenGL 45. A light's own
  fitting (a ceiling panel's frame and diffuser, a street lantern's lens) is no longer drawn into the lamps' shadow
  passes; the diffuser and lens are the light's face and the frame hangs just above it, and the pictures are equal to
  the byte at nine night views. Vulkan 60 with no refused frames, OpenGL 60 (GPU 17 to 7 ms). The
  graphics library must be built again (docs/GRAPHICS.md, "Frame rate at night"). The lab's live picture now sets the
  world's time. Wire hash and door fingerprint do not move.
- **Fewer stalls with the pictures on (2026-12-12).** From Cody's city run: 18 collections a second, placement passes of
  50 to 93 ms and the audio thread under its 250 Hz. The client's world snapshots no longer copy every moving thing and
  write positions in place (19.4 MB/s of garbage to 8.5), and the traced reverb keeps its build's buffers (16.3 to 3.9,
  its responses equal to the bit). The search for a one-off's far echoes down a street, 30 to 76 ms a clap on the
  placement thread, runs on a worker; the copies are heard at the same moment (within 1 ms in the new test). The stairs
  beacon paired every stair marker with every other each pass (9 ms); it keeps the answer until a marker changes. The
  audio thread slept the full 4 ms after each tick and ran near 205 Hz; it sleeps to a deadline now. The stale-position
  warning names its sound and no longer counts one-shots or a train's voice held after it has gone. Nothing heard
  changes; the wire hash and door fingerprint do not move (docs/EFFICIENCY.md, stage 8).
- **The meter has a night floor; a restarted scene keeps its hidden light (2026-12-12).** The open-view branch of Photometer.Lux returned the
  bare sum of light, which with the moon down and no lamp at the eye floored at 1e-9 lux (EV -31); it now holds at the night
  sky's light (2e-4 cd/m2, Cinzano et al. 2001). The log line "Graphics: exposure ..." gives the meter's inputs (day, sky, sun, moon, lamps,
  sight, aimed and applied EV). ClientGraphicsSystem.Attach now forgets the hidden light sent to the old scene (the new one starts at zero and was never resent). C# only: no library change, wire hash 93dc3f17502a and door fingerprint unchanged.
- **A lifted red lamp stays red (2026-12-12).** The local adaptation scaled a colour by its luminance gain, so a saturated
  lamp whose red was already at white clipped in red while green and blue rose and it went pink (the pack_sport tail lamps
  read <255, 160, 162>). A lift now stops where the largest channel reaches white. New test: a red lamp in the dark is no
  paler with the pass than without. Wire hash and door fingerprint do not move; the library must be swapped at merge.
- **Local adaptation read its field upside down under Vulkan (2026-12-12).** The pass added earlier today flipped the
  field texture as well as the scene on Vulkan, so each pixel took the adaptation of the mirrored row: white blotches in
  the sky at wide sizes, a ghost car on a wall, the dipped-beam cut-off and the red tail lamps washed out (two picture
  tests failed). Only the scene is flipped now. New test: the open sky at 2160x900 and 777x501 is no brighter with the pass
  than without. The wire hash and the door fingerprint do not move; the library must be swapped at merge.
- **Quiet engines read their tables (2026-12-12, approved by Cody).** An engine whose treble, the 10 and 12.5 kHz bands
  that reduced detail takes away, reaches the ear under the threshold of hearing now runs reduced, and so from its table,
  however quiet the street; the engines within 6 dB of the loudest stay in full. Before, only engines 15 dB under the
  loudest were reduced, so on arrival and once the near car had gone, 23 to 28 far cars ran in full. At the garage the
  engines' cost on arrival goes from 10.9 cores to 6.5, and after it from 5.6 to 3.0; the nearest car reduced was 61 m
  off. `/enginedetail quiet off` (OPENFPS_ENGINE_QUIET=0) compares; Cody played the city with it on and approved it.
  Wire hash 728751ba4533, door fingerprint 86b7d2f299bb and the engine tables do not move.
- **A car's tyres are ready sooner (2026-12-12).** Taken from Sean's Resonance work. Making a car's tyre strikes (a tyre
  over a rail, a slab joint or a sewer cover) took 30 to 40 ms, nearly all of it finding each strike's peaks. Those peaks
  depend only on the tyre's size and the rate, so they are now worked out once per size and shared, and a car's tyres
  are made in about 2 ms. The tyres' octave bands (about 0.7 s once per rate) are started on the thread pool as the
  audio starts, and voices made meanwhile wait for that one build instead of each making its own. Every strike is
  unchanged to the sample (a SHA-256 of three tyre sizes at two rates taken before and after, `WheelStrikePeaksTests`).
  Wire hash and door fingerprint do not move.
- **The eye adapts locally: a level view from a lit street shows the sky (2026-12-12).** A lit road is 1000 times the sky,
  so one exposure kept the sky at 4 or 5 of 255 at level views. The native renderer now draws the scene in linear light, makes
  a quarter-size log-luminance image, and a post pass lifts or lowers each pixel by 0.7 of how far its surround (log-mean,
  bilateral after Durand and Dorsey 2002, 2 to 10 degrees) lies outside the five stops the screen shows, before the tone
  curve; the law is in docs/GRAPHICS.md, "Local adaptation". From the street at hour 21 the sky at pitch 10 goes from 15 to 31
  of 255 and the road stays at 210, no halos; noon and morning do not move. GPU cost is not measurable at 2560x1600 (2.4 ms a
  frame). The native library is rebuilt: a lib swap is needed at merge (the Windows DLL comes from CI). Wire hash
  93dc3f17502a and door fingerprint 86b7d2f299bb do not move.
- **Looking up from a lit street, the eye opens (2026-12-12).** Cody's night captures show a black sky over lit streets.
  Measured: the sky is 0.0012 cd/m2 over the city (20 magnitudes a square arcsecond, a suburb's, from Falchi et al.
  2016's scale), the exposure is set by the lamps' 40 lux at the eye, EV100 4.0, and the sky comes out at 5 of 255.
  The same sky from a dark spot is 36 of 255 at EV100 -13.4. The meter added the lamps' light to every ray of the view,
  including the rays that see only sky, which no lamp near the eye lights. Now the lamp light counts only for the share of
  the view that is not sky (rays above 45 degrees that meet nothing in 100 m), in Krawczyk, Myszkowski and Seidel's
  log-average. Level views move by under a stop (Gentle), looking up 40 degrees from the street the sky goes from 5 to
  about 45 of 255; no lamps, no change (noon, dusk before the lamps, dark spots are the same numbers). Stars are still
  not drawn. No native library change; wire hash 93dc3f17502a and door fingerprint 86b7d2f299bb do not move.
- **The AE86 for the two sport fours (2026-12-12).** Raain86's "Toyota GT Apex Trueno AE86" (CC BY 4.0) is the body of
  `i4_sport` and `i4_sport_street`, scaled to the AE86's 2,400 mm wheelbase. Baked with its engine, springs, cabin,
  decals, digits, mirrors and wheels dropped; its four wheels are one object, cut in quarters (`quarters` in the bake
  row). Right-hand drive does not show: no cabin is kept. About 15,700 triangles; `Vehicles.bin.br` goes to 1,835,473
  bytes. The maker's lettering on the rear and the emblem on the nose are baked into the body's textured faces, so the two
  boxes in its bake row (`box`) cut those faces out; no maker's name or badge is drawn.
  Wire hash and door fingerprint do not move.
- **Six more car bodies from a CC BY pack (2026-12-12).** Comrade1280's "Generic passenger car pack" gives the Saloon,
  Hatchback, Wagon, Pickup, Coupe and Sport their real bodies, baked by `tools/vehicles/bake.py` (trim sorted from
  paint by the texture's colours; scales from the Corolla E170, Golf Mk7 and its Variant, Tacoma, Mustang S197 and
  Koenigsegg CCX). 19 vehicles that drew a stand-in now draw one; `Vehicles.bin.br` goes from 1,500,176 to 1,716,107
  bytes. `--picture` now waits for imported bodies. Wire hash and door fingerprint do not move. Details in
  docs/GRAPHICS.md, stage 6.
- **Car pack review fixes (2026-12-12).** Imported bodies' lamps are `Hidden` fittings: drawn as a box only while lit, so by
  day the model's own lens and housing show and no white block stands at a raked corner. The bake cuts a face whose
  sample texels disagree in four, up to three levels (`split_by_texel`), so the Pickup's sill no longer saw-tooths.
  Lengths, widths and heights of the Saloon, Pickup and Coupe corrected to the Wikipedia articles' figures (cited in the
  rows; the test table follows). `Vehicles.bin.br` is 1,948,979 bytes. Wire hash 728751ba4533 and door fingerprint
  86b7d2f299bb do not move. With main's new native library (local adaptation) two graphics tests fail, with or without
  this change: CarLights dipped beam, and ImportedBody night lamps (a Cadillac tail lamp reads <255, 236, 236>); both pass
  with the library from before the local-adaptation pass.
- **The day's colour (2026-12-12).** Cody's morning captures were pale beige-grey. Measured at a spot the lab matches to the
  capture: exposure, sky colour (saturation 0.56 in linear light), haze and the toe are right; Filament's ACES curve took the
  sky's saturation to 0.10 on screen, because a low-sun sky sits high on its per-channel shoulder. The picture now uses
  PBR Neutral (`OPENFPS_TONEMAP=aces` for the old curve) with the toe at gamma 0.6 from 0.25, which keeps the shaded street
  and the parking deck where they were approved (deck p25 14 against 13, noon median 75 against 77). Sky high up at 08:24
  goes from 175/188/196 to 144/166/184, horizon band saturation 0.15 to 0.25. Sunlit surfaces and lamp glows read lower
  (pavement 172 against 193). Five picture pins moved, each explained in its test. No native library change; wire hash
  93dc3f17502a and door fingerprint 86b7d2f299bb do not move. Numbers in docs/GRAPHICS.md, "The day's colour".
- **No specks of light on dry surfaces (2026-12-12).** Filament'starts every material with a perfect clear coat, and
  the dry path in wet.fs left it on, so each lamp (and the sun) threw a tight mirror speck off roads, pavements and
  plaster. Dry surfaces now carry no coat; wet ones are as before, and car paint sets its own. The native library is
  rebuilt; wire hash and door fingerprint do not move.
- **Near engines: the tables get built, and a starving engine holds instead of dropping out (2026-12-12).** By the
  garage with the game drawing, the engine render pool took 7 cores and engines starved up to 415 times a second, heard
  as cars cutting in and out.
  - Few far engines had their tables. Cody's machine had 6 of the city's 23 after two sessions: one builder thread,
    whose lowest priority does nothing on Linux, and a 256 MB budget under the fleet's 330 MB. With the tables built,
    the same scene's pool takes about 3 cores. There are now up to three builders (an eighth of the cores), niced to 19
    on Linux so they take only idle time, and the budget is 512 MB. From an empty folder the city bench built 15 of the
    23 in four minutes. The tables are the approved ones; only more engines read theirs sooner.
  - A starved block was a 1.3 ms ramp to silence and a step back. Now the voice repeats its engine's last cycle,
    taken from what it has just played, and eases each join over 64 samples. After 150 ms the hold fades out over
    150 ms more, and the live voice comes back in a 10 ms crossfade. A starve is still a gap, never a delay: the play
    position keeps wall clock. In `--starve-hold`, one engine starved every second for 20 to 300 ms: the drop left
    940 ms of holes and 4 to 10 clicks in 12 s, and the hold leaves 20 ms (only at the end of the 300 ms stalls) and
    no clicks. Nothing changes while a voice is fed, so no approved render moves.
  - `--city-load engines=1` prints the pool's cores each second and each engine's cost by state, for the next step
    (quiet near engines to a table, ranked by level), which waits on Cody.
- **Sean's following driver is back, and the sport four holds its idle (2026-12-12).** Sean's patch 0001 (ec34d88d)
  returns with 700c8190's lift-off test: the city's drivers read a change in their target speed as it is, the throttle
  leads by 0.21 of it and the brake answers it in full. It was taken out of 0.8.0 because the i4_sport_street stalled
  at a stop. Two things made that stall, and both are fixed as rules.
  - A foot on the brake no longer pulls away. Braking into a stop under its target with the clutch out, the car took
    the launch branch, which opened the throttle to a third against the brake. The freed engine flared to 2,190 rpm,
    its governor shut the air, and it died.
  - The sport four's idle no longer hunts. In neutral with wall heat it swung 605 to 1,163 rpm about its 850, with
    nothing driving it; with wall heat off it swung 694 to 976. Its long-overlap cam on four light cylinders makes more
    torque as it speeds up near idle, so the engine takes away its own damping. A profile can now ask the idle
    governor's rate term to work harder near idle (`EngineProfile.IdleRateDamping`, 0 by default, which leaves the
    governor as it was). The 2.0 sport four takes 3, and the street car's four inherits it: 707 to 987 rpm with wall
    heat, 742 to 948 without, in line with the V8 pickup's 705 to 870. Through the city's stops it now holds 734 to
    950 rpm at a light, lowest 656, where with the driver alone it fell to 0 at 94.1 s.
  No other engine's idle changes: every other profile leaves the damping at 0, and it is left out of a stored profile
  at 0, so only the two sport fours' engine tables are recorded again. Cody heard the turbo four and the sport four
  before and after the new driver as the same (2026-12-12), and the turbo four's approved cruise moved 0.3 to
  0.6 dB, all of it in the lift after the pull.
- Release 0.9.0: the server, both clients and library/v0.9.0 on one commit (`Directory.Build.props`).
  docs/LIBRARY_CHANGES.md has the version's notes: in sound, far engines played from recorded tables, the mixer and
  its tail workers on the fast cores, echoes and other rooms' reverb off the mixer, the wall brush, quieter threads
  and less garbage; in pictures, people walking, five imported car bodies, lamp fittings, lit garages and shade,
  glare, exposure and tone, and the frame-cost report. Wire hash 728751ba4533, door fingerprint 86b7d2f299bb and
  cart fingerprint 65bbeb01e294. The 12-11 graphics entries that give the wire hash as 93dc3f17502a read it on
  branches begun before the measure-tables merge; they leave the hash alone, and main's has been 728751ba4533 since.

## 2026-12-11
- **A start waiting on its decode keeps its id (2026-12-11).** A one-off whose recording is still decoding waits in
  the mixer for up to 3 s, but the mixer answered "not playing" for it, so 30 frames on its id went to the next
  voice; when the decode finished it started under that voice's id and replaced it. The login warm-up, which runs
  faster than real time, showed it on Cody's 20:14 login: its first step and that step's copies were still waiting
  when the second step was given the same 24 ids. The mixer now holds an id while a start waits for it
  (`IAudioProvider.Holds`), and a stop takes a waiting start away as it does a playing one. Wire hash 728751ba4533
  and door fingerprint 86b7d2f299bb do not move.
- **A city login measured with the tables, and two exact cuts (2026-12-11, docs/EFFICIENCY.md stage 6).** The lab's
  city login costs 9.8 cores with the tables against 12.3 at half rate. The engines' reflection search no longer sorts
  the faces near a path (a bitset gives them in the same order): it was more than half the search. The two-edge
  diffraction route works out the far edge's part once per pair instead of at each of its 49 steps, the same to the
  bit. Together about 0.3 of a core. Equal engine models share one table: six mowers recorded the same one six times.
  Nothing a voice plays changes. The wire hash moves to 728751ba4533: `Diffraction.cs` is in OpenFPS.Acoustics, whose
  sources the hash takes (the commit said otherwise). The door fingerprint does not move.
- **Outdoor shade lit by the ground and the town (2026-12-11).** Below the horizon, the sky light was the horizon sky's
  blue. It is now sunlit ground at Garstang's average reflectance, 0.15. The part of an open place's sky that
  buildings hide now gives that place the town's reflected daylight, where before it gave nothing. By day the covered
  spaces' bounce light is no longer drawn in the lamps' colour. At winter noon a shaded sidewalk goes from 95/113/141
  to 117/132/154; brick in shade is darker, sunlit ground and the sky do not change, and night is unchanged. The
  native library gains `ofg_hidden_light`. Numbers are in docs/GRAPHICS.md, "Outdoor shade, as built".
- **Darks lifted in the tone curve (2026-12-11).** Exposed light below mid-grey is raised to 0.75 before the curve, so
  a garage deck seen from a sunny street, deep shade and the dark at night keep some detail; it costs nothing a frame.
  From the street the decks go from luma 2 to 7, still dark: only local adaptation would make them read. The native
  library gains `ofg_tone_curve`. Numbers are in docs/GRAPHICS.md, "The toe, as built".
- **Engine tables kept on disk (2026-12-11, docs/EFFICIENCY.md stage 5).** A far engine's table took 27 to 40 s of a
  core to record, about eleven minutes for the 23 models heard from the city's spawn at every start. Now each is kept
  beside the door renders (rendercache/engine-<hash>-v1) and read back in 6 to 50 ms; the folder is named by a hash of the engine
  synthesis's sources and each file by a hash of its model's whole profile and the recording, so a changed engine or
  a retuned model is recorded again. Tables on disk are read before any still to be recorded. Nothing a voice plays
  changes. Wire hash and door fingerprint do not move.
- **Far engines read from their tables (2026-12-11, docs/EFFICIENCY.md stage 5).** A far engine whose model's table is
  built reads it instead of running at half rate: about 3.5 % of a core a car against 10 to 13 (16 to 21 in full), the
  engine itself about 1 % against 13 to 18. The tables are recorded from each model's own engine on a background
  thread as the model is first heard, at rpm steps of 8 %, five loads and four cycles a point, 13 to 17 MB and 27 to
  40 s of a core each, within 256 MB (OPENFPS_ENGINE_TABLES_MB). The table carries its own crank, driven by the
  recorded torque, with the load led by the pedal through the plate's flow law (petrol) or the rack (diesel), so the
  driver and the gears see an engine. On the same 24 s town drive the three city cars are 0.3 to 1.2 dB under their
  full selves, worst octave 2.6 dB. `/enginedetail on|half|off` compares tables, the half-rate engine and full;
  OPENFPS_ENGINE_TABLES=0 keeps half rate. Near engines are not touched; a far car's render changes (it is the
  table now, as the renders Cody approved). Wire hash and door fingerprint do not move.
- **Sky light (2026-12-11).** The sky cube lit level ground with 19.5 klux at winter noon and the sky model, the photocells
  and the first frame's sky with 5.7 klux. The one figure is now Bird and Hulstrom's clear-sky diffuse irradiance with
  Perez's luminous efficacy (13.9 klux at this noon; the USNO's term below 3 degrees of sun); the cube is scaled to it
  and the meter and the photocells read it. Open EV 14.14 to 13.94, the shaded street 13.06 to 12.60, the sky high up
  at 122/142/176 (was 139/157/189), dusk and civil twilight sky 490 and 2.6 lux (were about 5 000 and 30 to 60).
  The shade's blue is Preetham's colour, not its level, and is left. ExposureTests pins moved (old and new numbers
  are in the asserts). Wire hash 93dc3f17502a and door fingerprint 86b7d2f299bb do not move; no sound changes.
- **Covered spaces by day (2026-12-11).** A parking garage seen from a sunny street drew black: its decks saw no sky
  (the openings face the buildings across the road) and took only the lamps' 70 lux against the street's 32,000.
  `CoveredDaylight` now adds the daylight the openings see reflected off outdoor surfaces to the sky map's Bounce and
  Returned cells, then thrown between floor and cover (docs/GRAPHICS.md, "Covered spaces by day"): 40 to 1500 lux on a
  deck within 12 m of an opening, nothing deeper, nothing for a shut room or at night. The deck is lit but still reads
  as a luma of a few at the street's exposure; local adaptation is left to the exposure. No shader, native, wire or
  sound change: wire hash 93dc3f17502a and door fingerprint 86b7d2f299bb do not move.
- **Frame stall (2026-12-11).** The client drew 9 to 19 frames a second at 2560x1600 on Main Street at noon. The lamps'
  shadow maps were the cost: sixteen are always drawn, and at noon they are the rooms' lamps, a few hundred lux under a
  hundred thousand of sun. A drawn lamp whose pool is under 1/256 of the open sky's light on the eye now has no shadow
  map (`LampField.Lit.Faint`); under a roof and at night nothing changes. In the lab on the NVIDIA card, live walk,
  OpenGL went from 24 to 44 fps to 60 with the GPU at 3 ms a frame; Vulkan 60. The ten-second `Graphics:` line now
  gives the per-stage milliseconds, the worst gap, frames over 50 ms and the garbage collections. Wire hash and door
  fingerprint unchanged. Details in docs/GRAPHICS.md, "Frame stall, as built".
- Heard by Cody: arriving on the city is clean and free of crackle (cars appear after about a second, moving in
  real time), and echoes and other rooms' reverb a block later cannot be told from before.
- Heard by Cody: far engines read from their tables ("sound great"), and the sleeve brushing a wall as you slide
  along it (2026-12-10, `WallBrush`, "sounds good").
- Heard by Cody: rooms open to the outdoors ringing on as long as their openings let them, counted once (2026-12-10,
  open-once): the parking garage, the hangar and the tunnel's north portal (2026-12-11, "they sound good").
- **Daytime exposure (2026-12-11).** The day looked too dim: sunlit pavement at 232, the shade at 30 to 45. The meter's
  open reference is now the ground's light (the sun times the sine of its height, not its normal illuminance), and the
  view ahead is the log-average of the light on what its rays meet, so a street in shade reads brighter by what its
  walls get. Winter noon in the open goes from EV 15.18 to 14.14, the shaded street to 13.06, summer noon 15.71 to
  15.60, night and a room not at all (numbers in docs/GRAPHICS.md, "Daytime exposure, as built"). The tone curve stays
  Filament's own: PBR Neutral, AgX and AgX's punchy look were measured beside it (`ofg_tone_mapper`, native library
  rebuilt, `OPENFPS_TONEMAP` picks one for a run). AgX washed the street grey, punchy darkened it, and Neutral put a
  shaded street's asphalt back at luma 32, where the captures were. No picture test's limits moved. Wire hash 93dc3f17502a and door fingerprint
  86b7d2f299bb do not move.
- OpenGL on the NVIDIA card showed a black window in the game (Linux, X11). The picture is drawn into a child X window
  of the game's, and that child took the parent's visual: GTK 4 gives its window a 32-bit visual with alpha under a
  compositor, which Mesa draws into but NVIDIA's GLX refuses (GLXBadDrawable). A small GLX test shows it: a child of
  a 32-bit parent fails on the RTX 5070 and draws red on the Radeon; a 24-bit child of the same parent draws red on
  both. The child now has the screen's default visual and its own colormap (`GraphicsHost.CreateChild`). GTK client
  only: the wire hash 93dc3f17502a and the door fingerprint 86b7d2f299bb do not move.
- **Car fixes (2026-12-11).** Rims by era: `modern` (Split5, Spoke10, Alloy in silver, gunmetal, black) for the
  Hellcat, the C7 keeps `supercar`, `saloon` (Alloy, Spoke10, Split5) for the Civic, `period` (Wire, Cover,
  Spoke10, Alloy) for the Cadillac, the van keeps steel. The Hellcat, C7 and Civic use the `popular car` livery
  (black plastic bumpers); only the Cadillac keeps `popular car chrome`. Cause of the Cadillac's speckled chrome,
  measured: its bumper slot is 285,657 triangles of thin mouldings (467 of 579 pieces are under 12 mm across); the
  collapse to 3,479 left 1,547 of them (44 %) under 5 mm across, a pixel or less at game distances, each catching the
  sky alone. The bake now drops those thread pieces before the collapse (`drop_threads`, `THREAD` 12 mm); the
  shared chrome coat is untouched. Lamp faces stand at the 85th (front) or 15th (rear) percentile of the lamp's
  depth, no wider than 0.4 m and no taller than 0.3 m, and lamp-slot triangles outside their lamp's box are dropped.
  Dark trim in the ring above a tyre (liner, flap) is dropped on every car. Sizes now carry their source on the bake
  line: Hellcat 5.084, 1.989, 1.485, 3.048 (Wikipedia, Dodge Charger LD); Cadillac 5.613, 1.941, 1.440, 3.086
  (Wikipedia, Cadillac DeVille 1977-84); van 4.468, 1.765, 1.636, 2.847 (Wikipedia, Dodge Caravan 1984-88); C7 4.493,
  1.877, 1.234, 2.710 (Wikipedia, Corvette C7); Civic 4.646, 1.799, 1.416, 2.700 (Wikipedia, tenth-generation
  Civic saloon). The Cadillac's "3.2 % short" was against a remembered 5.70 m; against the published 5.613 m the
  model (5.51 m, scaled by wheelbase) is 1.8 % short, so the overhangs are slightly short and the width 2.1 % over.
  Left: the Civic's front lamp still reads as a tall pale shape (its lamp slot holds a housing), the Civic has no
  modelled interior, the van's arch still shows a few dark patches. Width tolerance in the size test is 7 %
  upward: the Hellcat's widebody flares measure 6 % over the published width.
- People walk. Each drawn person is skinned on MakeHuman's game-engine skeleton and takes `BodyPose.Walking`, the
  ragdoll's own walk, by the stride phase of the footfalls the sound uses, so a heel comes down on the update its step
  is heard (21 of 21 over ten seconds at 1.4 m/s). A stopped walk eases to standing over half a second. The Linux
  library gains two `ofg_` functions (GPU skinning), appended; an older library keeps standing bodies. The baked
  weights are pruned to four a vertex. `HumanWalkTests`, `HumanPictureTests`; docs/GRAPHICS.md, "Stage 7, step 2,
  walking, as built". Graphics and client only: the wire hash 93dc3f17502a and the door fingerprint 86b7d2f299bb do not
  move.
- A parked car's shadow no longer floats. Measured first: the sun's shadow already starts at the car's flank (the
  road at the flank is 34 against 63 open at hour 15), whatever the bias or the cascades, so they stay as they are;
  the fault was the road under the car, only a tenth darker than the open road (146 against 161 at noon) because the
  sky's light reached it as if the car were not there. Each body standing clear of the ground now hides the sky from
  what lies beneath it by its view factor (Lambert's formula for a polygon, in `sky.fs`), the same rule for every
  body: the road under the car's middle is 23 at noon, 15 at hour 15 and 20 at hour 17, against 158, 145 and 126
  beside it. `CarShadowPictureTests`; docs/GRAPHICS.md, "Car shadows, as built". The Linux library is rebuilt (a
  16-body texture and the shader); the Windows one comes from CI after a push, and until then the Windows client keeps
  the old shadows. Graphics only: the wire hash 93dc3f17502a and the door fingerprint 86b7d2f299bb do not move.
- Graphics frame rate on the laptop. OpenGL, the default, was drawing on the Radeon 890M, not the RTX 5070: Main
  Street at 2560 by 1600 took 27 to 28 ms a frame (35 to 37 per second, GPU-bound) there, 14 to 18 ms on the 5070
  under OpenGL and 11 to 14 under Vulkan. The native library now sets NVIDIA's render offload before the first
  OpenGL context when NVIDIA's driver is installed (`ofg_prefer_fast_gpu`); a setting turns it off:
  `/graphics gpu fast|system`, "OpenGL on the fast graphics card" in both Settings dialogs, on by default, taken at
  the next start. The picture does not change (the same spot on either card differs by under 0.03 of a level in any
  channel's mean). New: `ofg_frame_timing` (CPU and GPU time of a frame) and AudioLab `--picture ... time=N` with
  `scale=`, `noglare`, `noao`, `cascades=`, `nolampshadow` and `fastgpu`; they showed the lamps' shadow maps are two
  thirds of a frame (docs/GRAPHICS.md, "Frame rate, as built"). The wire hash and the door fingerprint do not move.
  The native library is rebuilt.
- Five imported car bodies. Hellcat saloon (v8_blown, v8_bigcam), sports coupe (v8_sports, v10, v12), Civic
  (i4_compact, i4_midsize), Cadillac (i6, v6) and Ram van (step_van) are drawn from CC-BY 4.0 Sketchfab models,
  reduced to 38,000-39,400 triangles each and baked into one 1.55 MB file; badges, plates, mirrors and textures
  are removed, the game's own wheels, paint and lamps are fitted. Credits are in THIRD_PARTY_NOTICES.md. Picture
  only: the wire hash (93dc3f17502a) and the door fingerprint do not move.
- Ten more rim styles, varied per car. Rally, Mag5, Slot5, DogDish, Cover (hubcap), Mesh, Spoke10, Split5, Wire
  and Lug8, built from fractions of the rim radius, some with chrome trim (a ring, a cap, nuts) drawn as a third
  mesh per wheel. A livery lists its rims or names a set, and each car's id picks one: muscle cars and coupes take
  Rally, Mag5, Slot5, DogDish or Alloy; saloons mostly Alloy, some Spoke10, Split5 or Cover; supercars Mesh, Split5
  or Spoke10; pickups mostly Lug8; police cars DogDish. Buses and vans keep their steel wheels. Bicycle and
  motorcycle wheels (BikeSpoke, MotoCast, MotoWire) are built and tested but nothing wears them yet. Every wheel is
  at most 1,488 triangles. Picture only: the wire hash and the door fingerprint do not move.
- Lamps' halos are a third as strong. The eye's glare took the full 8.6% a young eye scatters, and drew a thick fog
  round every street lamp; it now takes 3%. A Main Street lantern's glow at 5 degrees from it falls from 96 to 44
  levels of 255, and its edge from about 9 degrees to 7; far lamps still show as soft points. `/glare off`, or the
  Settings checkbox, leaves it out, saved. The Linux library is rebuilt (the glare and its switch); the Windows one
  comes from CI after a push, and until then the Windows client keeps the old glare. Graphics only: the wire hash
  93dc3f17502a and the door fingerprint 86b7d2f299bb do not move.
- An exposure setting: `/exposure gentle|steady|eye`, and a drop-down in both Settings dialogs, saved. The picture
  used to brighten and darken as fast as an eye with every turn, which Cody found could drive players mad. Gentle,
  now the default, aims halfway in stops between the eye and a steady exposure and moves there in about 1 s to
  brighter and 2.5 s to darker. Steady is set by the time of day, a roof and the lamps where you stand, never by
  where you look, and drifts in 8 s. Eye is the old behaviour. Client only: the wire hash 93dc3f17502a and the door
  fingerprint 86b7d2f299bb do not move, and no library is rebuilt.
- A lab for far engines from wavetables (docs/EFFICIENCY.md, stage 4): `--wavetable` records each model's own
  synthesis on a dyno at a grid of rpm and manifold pressure (a turbo diesel's boost), and plays a car back from it
  at its own rpm and pressure with the rest of its voice unchanged. On a town drive a car costs 3 to 5 % of a core
  against 17 to 22 for the full voice and 10 to 13 for the far tier, within about 2 dB in every octave. Renders at
  150 m and 300 m wait on Cody's ear. The engine voice gained a lab hook that is null in the game: the wire hash and
  the door fingerprint do not move, and no sound changes.

## 2026-12-10
- Less garbage at a city login, the sound unchanged (docs/EFFICIENCY.md, stages 2 and 3): a world snapshot holds only
  what changed over its base, and the reverb buses' ranking, the timbre and hob lookups, the loudness placement, the
  tyre climbs, the train lanes and the server's drivers and minds stopped making strings, lists and closures each
  frame. The material lookup in the reflection search keeps its last answer per thread. Measured where a login's
  time goes: the engines take about nine cores across their twelve workers, and a collection stops them all.
  Corrected at release prep (2026-12-11): the commit (ba8901a6) said the wire hash and the door fingerprint did not
  move, but `AcousticRegistry.cs` is among the wire hash's, the door model's and the cart model's sources. All three
  moved, the door fingerprint from 2e3eb8421f15 to 86b7d2f299bb and the cart's from 99df133c59ef to 65bbeb01e294.
  The renders were remade from the same code, so nothing heard changed.
- The night sky over the city is no longer a dark site's. The street lamps' light that the ground throws back up is
  scattered down by the air, as it is over any town: 0.0010 cd/m2 overhead and 0.0019 low over the town from Main
  Street, five to ten times the natural night sky, bluer than the lamps and brightest low over the town. It comes from
  the lamps themselves, so a town with more lamps glows more. From a lit street the sky still looks black, as it would
  in a photograph exposed for the road; it shows from dark places. Lamps now also wear a faint halo: the eye scatters
  about 8.6% of a light's brightness beyond a degree around it (van den Berg's figure for a young eye). The Linux
  library is rebuilt (the halo); the Windows one comes from CI after a push. Graphics only: the wire hash and the door
  fingerprint do not move.
- Light fittings are drawn. A street light had a column and no lantern, so its light came out of nothing; it now has
  an arm out over the road and a grey lantern housing with a lens that glows when its photocell switches it on (22 000
  cd/m2 for the main street's 14 500 lm over an estimated 0.6 x 0.3 m lens), and each ceiling panel in a room, garage
  or corridor has a frame and a glowing diffuser (5 600 cd/m2 for 3 600 lm over 0.56 m). Graphics only, drawn by the
  client: no solid, collider or sound geometry was added, the wire hash 93dc3f17502a and the door fingerprint
  2e3eb8421f15 do not move. Unlit lenses show as clear plastic by day.
- Parking garages are no longer black inside. Three things made them so. The camera set its exposure by the light on
  the eye itself, and with a panel half a metre over the head that read 8 640 lux, a daylight exposure; it now takes
  the light on the floor under you, 371 lux there. At noon it adapted to the daylight in its openings even when they
  were 3% of the view; it now adapts to the log-average of the light you stand in and the daylight ahead. And nothing
  lit the ceiling or the floor between the drawn lamps, since light did not bounce. Now the sky map carries the
  lamps' light each covered floor throws back up and its ceiling sends back down, and the shaders light a room's
  ceiling, walls and floor by it. One side effect: looking out of a lit lobby's door at noon, the street now shows
  bright white instead of the lobby showing dark. The Linux library is rebuilt (the sky map texture is four channels
  and takes the bounce colour); the Windows one comes from CI after a push and must go with this client. Graphics only:
  the wire hash and the door fingerprint do not move.
- Headlights are drawn for every car whose lit road is in view, up to sixteen cars, instead of four. Standing at a
  crossroads you now see the beams of both streets, not only the street you face. The cars are ranked by their lit
  stretch of road, from the car to 10 m ahead of it: first those with any of it inside a cone 55 degrees either side
  of where you look (wider than the picture's 46 degrees, so a beam does not pop at its edge), nearest first, then
  those in front but outside the cone, then those behind. Only the first two cars' beams cast shadows, as before;
  the rest are plain spots, which cost little. Graphics only: the wire hash does not move, nor the door
  fingerprint, and no native library is rebuilt.
- An empty server takes 19 % of a core instead of 140 %, and wakes 300 times a second instead of 8,300
  (docs/EFFICIENCY.md). Each map's physics had 23 worker threads where it asked for none (the native side reads 0 as
  cores minus one); it has one now. The hearing NPCs speak through was rebuilt back to back as NPCs swung the city's
  doors; a new one now waits 5 s after the last. With nobody connected the server's loop sleeps until the next tick.
- The client wakes less when quiet: engine render workers with no voice to take look every 20 ms instead of 2 ms (up
  to 6,000 wakeups a second saved), and the acoustic worker waits for a request instead of looking every millisecond.
  Nothing heard changes. The wire hash and the door fingerprint do not move.
- The engines and machines no longer drop out for a moment when you arrive on the city. Each new engine's first
  render was done in one piece, up to 290 ms, and with 37 arriving at once the voices already playing waited behind
  them and ran dry (6 to 44 gaps a login on a quiet machine). The render workers now fill a new voice 50 ms at a
  time, so they keep coming back to the others; a voice is still heard only once it is a full quarter-second ahead.
  Six logins each way: 48 gaps without, none with (docs/EFFICIENCY.md). The wire hash and the door fingerprint do
  not move.
- Car headlights light the road you are looking at. Only four cars throw their beams at a time, and they were the
  four nearest you, so on a street of parked cars the ones beside and behind you took all four while the cars in view
  lit nothing. Now the four are the cars whose lit stretch of road, from the car to 10 m ahead of it, is nearest you,
  with any lighting the road in front of you before those lighting it behind; the car you drive is always first.
  Graphics only: the wire hash does not move (f08e24bd72a9), nor the door fingerprint, and no native library is
  rebuilt.
- The login warm-up plays its sources out loud again (into its silent file). A definition built on the client started
  its emitter as a zeroed struct, cone 0, 0, 0 and engine not running, so all 45 of the warm-up's voices were cut to
  silence ("a cone of 0, 0, 0, which lets no sound out") and the mixing code they were there to warm stayed cold. A new
  definition now starts with the emitter's own defaults. Sources from the server were never affected: the server
  always sends a whole emitter. The stored emitter streams change only in those four fields on the hand-built test
  cars' Play lines. The wire hash moves to bbcafc1d93a7 (it hashes Common's sources); the door fingerprint does not.
- Squares of the picture flashing black or over-lit for one frame, seen at night in the rain, should be gone. Filament
  writes the light grid into its command buffer and uploads it with a later command; since 1.81.1 a stretch of that
  buffer the driver has finished with is reused from its start, so when the buffer was handed to the driver between
  the two, new commands could overwrite the grid first. The buffer is now handed over at 8 MB instead of 2, and a
  night city frame with parked cars measured 1 to 2 MB. The lab never showed the squares, before or after, so this is
  for Cody's next night run with F9. The Linux library is rebuilt; the Windows one comes from CI after a push. The
  wire hash does not move (f08e24bd72a9), nor the door fingerprint.
- The pictures can draw fewer pixels than the window has and scale them up, which makes each frame cheaper. The
  render scale is a percent from 25 to 100, in both Settings dialogs and as `/graphics scale 50` in game, and is
  saved. The default is 75. At 2560 by 1600 a city frame took 41 ms at every pixel, 31 ms at 75 and 24 ms at 50 in
  the lab. The native graphics library gains `ofg_render_scale` and the Linux library is rebuilt. A Windows library
  built before it draws every pixel, as before, and says so once in the log. Client and graphics only: the wire hash
  does not move (f08e24bd72a9), nor the door fingerprint.
- The picture moves smoothly between the game loop's frames. People, vehicles and their lights slide from where they
  were drawn to where the newest frame has them, instead of standing still until the next frame. Your own view
  slides the same way, and a turn on J, L, K or O eases round over about a fifth of a second instead of jumping.
  Only the picture changes: turns still snap for the ears. The picture runs about one game-loop frame behind. A
  move faster than 150 m/s (a teleport) is drawn at once. Client and graphics only: the wire hash does not move
  (f08e24bd72a9), nor the door fingerprint, and no native library is rebuilt.
- After graphics are turned off and on again, the fires are drawn again. The new renderer's scene was never given room for
  them, and the client logged "the fires were refused" every frame, 9,172 times in Cody's run. A refusal is now said
  once until the fires are drawn again. A person the eye is inside, or within 5 cm of (the camera's near plane), is not
  drawn, so a walker passing through the camera no longer fills the picture with skin and then black. Client only: the
  wire hash does not move (f08e24bd72a9), nor the door fingerprint, and no native library is rebuilt.
- The two tail workers now run at real-time priority, one step under FMOD's mixer, on any core
  (`OPENFPS_MIXER_THREAD=plain` leaves them at normal priority, as it does the mixer). Since the echoes moved onto
  them, their blocks are due at the mixer's next call, and at normal priority a busy machine kept them off a core
  past that: 1,700 late blocks in Cody's first three minutes on the city, each an echo left out for 21 ms, which is
  part of the echoes cutting in and out. On the lab's city load with a build-sized load beside it (twelve busy
  loops on cores 12-23), late blocks went from 1,630 and 322 in two runs to 5 and 0; with the machine quiet, from 16
  and 5 to 0 and 0. Engine starves under load did not change (10,295 and 19,628 against 10,406 and 6,845): the
  engine render pool is next. No sound changes, only when the blocks are ready. Client only: the wire hash does not
  move (f08e24bd72a9), nor the door fingerprint.
- The placement pass no longer waits on the mixer when you arrive. Out of a car, the driving aids stopped their
  tones and rumbles every frame. Each stop asked the mixer, under its lock, whether the voice was playing, and on
  arrival that lock is held while the first voices start. In a traced city load the aids waited 44, 39 and 29 ms
  in the first three seconds. Now they stop once, when you get out. The beacons looked round the listener once
  for each category every frame, copying the whole neighbourhood each time. Now they look once, at the widest reach
  of the categories heard, and each category keeps to its own range, so the same beacons blip. Their tones are made
  when the client starts, not on the first pass (10 ms). The census and `--city-load` now name the eleven parts of
  "listener+map". On the lab's city load the host's part (beacons and aids) is under 5 ms in every second. The worst
  is now a burst of one-off sounds at 14 s, 21 ms once in 20 s, which is not changed. The emitter streams are
  stored again: one change only, every voice id after the aids four lower (the aids no longer take four ids on the
  first frame), the same seeds, so nothing renders differently. The wire hash does not move (f08e24bd72a9), nor the
  door fingerprint.
- With graphics on, the client makes less than half the garbage it did: 50 MB/s instead of 120 on the lab's busy
  street (66 with graphics off), and the collector's pauses come to 19 ms a second instead of 49 (14 with graphics
  off). Placing a mesh no longer makes an array every frame, and the bodies, their parts and wheels are filled into
  lists kept from tick to tick. The pictures do not change. The mixer still runs higher with graphics on (64 % of
  real time against 49 %), because drawing takes the cores, not because of garbage; see docs/RESOURCES.md. The
  lab's `--busy-street graphics` draws off screen to measure this. Client and lab only: the wire hash does not move
  (f08e24bd72a9), nor the door fingerprint, and no native library is rebuilt.
- The traced echo rigs and the other rooms' traced reverb stages are convolved on the tail workers instead of
  FMOD's mixer thread (`OPENFPS_OFFMIX_REST=0` keeps the old way). They come one block (21.3 ms) later. On the busy
  street the mixer went from 74 to 77 % to 57 to 60 % and FMOD's thread from 0.74 to 0.57 cores; the listener's
  room stays on the mixer. The offloaded output equals the inline output a block late to within -300 dB in the
  tests. On the lab's city load a worker was late with 6 blocks in a run, in the first seconds, each one block of
  an echo left out; the engines dropped far less on arrival with the mixer lighter (3 to 14 against 594 to 3,947).
  The wire hash does not move (f08e24bd72a9, since the room flood change below), nor the door fingerprint.
- Graphics, stage 7 begins: people in the street are drawn with bodies of their own instead of the grey figure.
  Each comes from MakeHuman's CC0 body and is sized to a person drawn from US surveys: sex and age from the
  Census, height, weight, waist and arm from NHANES, and chest, hips, thigh, calf and neck from ANSUR II. So the
  crowd runs from thin to heavy as real people do. Each body is made on a background thread in under a second,
  nearest first, and the old figure stands in until it is ready. The nearest 48 people have bodies, and farther ones
  keep the figure until distance detail. The bodies stand still and are bare grey for now: walking and clothes come
  next. No one's likeness is used. Also fixed: cars and buses in traffic were drawn as person-shaped boxes, because
  traffic is an NPC on the wire. They are now drawn with their bodies and wheels. Client only: the wire hash does not
  move (f08e24bd72a9, since the room flood change below), nor the door fingerprint.
- Heard good in the game by Cody: leaves rising and falling in a gust in Elm Park, the leaves a passing bus lifts on
  Main Street (docs/PHYSICS_BOUNDARY.md 18.27 and 18.28), and the cart, empty and loaded (docs/CONTACT_IN_TIME.md
  section 20). The leaves' synth stays as approved; the note on its top end is in docs/BACKLOG.md, "Leaves in a gust
  heard".
- The client's room flood takes its float column maps from the array pool and lets its queue go when a thread's work
  ends; a copy of a list per overgrown group is gone. No sound, wire byte or stream changes, but the wire hash moves
  from 0179d4ba1563 to f08e24bd72a9, since OpenFPS.Geometry is in it: the server and the Windows client deploy
  together. The door fingerprint does not move. Garbage was measured again and collector settings compared (gen0 size 32 MB,
  non-concurrent); none is set, since the default has the shortest pauses. See docs/RESOURCES.md.
- The Windows client and the Linux download are no longer compiled ahead (ReadyToRun). Measured on the lab's city
  load, it dropped more engine voices on arrival than the plain build does now (1145–5177 dropouts per run, or
  0–3581 with the tier-up change below, against 0–124 without it), and it raised the mixer's steady peak from
  64–68 % to 66–78 %. The download gets smaller. The wire hash does not move (0179d4ba1563), nor the door
  fingerprint.
- Graphics: a choice of what draws the pictures, OpenGL or Vulkan, in both Settings dialogs ("Graphics drawn with")
  and as `/graphics opengl` or `/graphics vulkan`. OpenGL is now the default, since the flashing squares appeared
  only under Vulkan. The choice takes effect the next time the pictures start: turn graphics off and on, or restart.
  If the chosen one cannot start, the other is tried and the game says so once; before, only Vulkan fell back.
  `/graphics` alone now also says which is chosen. Client only: the wire hash does not move (0179d4ba1563), nor the
  door fingerprint.
- The crackle in the first seconds after arriving: the clients now let hot code be optimised as soon as it has run
  enough, instead of waiting until nothing new has been compiled for a tenth of a second. A city load compiles new
  code for seconds on end, so the mixer's and the engines' code stayed slow through the arrival and engine voices
  dropped out. On the lab's city load the dropouts fell from 36–2126 per run to 0–124, the mixer's peak from 86–92 %
  to 71–82 %, and the city starts loading about 3 s sooner after launch. It is one line in each client's runtimeconfig
  (and the lab's); docs/AUDIO_WARM_START.md part 2 has the numbers. No sound, stream or render changes; the wire hash
  stays 0179d4ba1563 and the door fingerprint does not move.
  Heard 2026-12-10 with the worker's late field, rarer collections and the mixer's own thread (all merged today):
  Cody: "the crackle is 100% gone".
- Every car, pickup, van and bus without a body of its own is drawn as a generic stand-in of its kind (Cody: "generic
  models for vehicles like sedans, pickups"): a saloon, hatchback, estate, coupe, supercar, crew-cab pickup with an
  open bed, delivery van, school bus and city bus, each stretched to its vehicle's length, width, height and wheels.
  Cars take the colours new cars are sold in, now darker and less vivid: white, grey, black, navy, silver, dark red,
  brown, beige, forest green and champagne gold, the metallics with their sheen. Cars have silver five-spoke alloys;
  school buses are school-bus yellow with a black bumper and black steel wheels; vans and the city bus are white on
  silver steel wheels. The lorry, the motorcycles and the racing cars keep their shells. Drawn only: no sound,
  stream or render changes, the wire hash does not move (0179d4ba1563) and the door fingerprint does not move.
- Walking at a slant into a wall still slides you along it, and now your sleeve is heard brushing the wall while you
  slide (Cody: "keep sliding, but hear it"). It is a slide like a thrown thing's on a floor, its contact solved in
  time: the wall is the floor, as a bump reads it (a solid wall is the panel between its joints, so a street's 78 m
  brick front is 10.5 m of brick), the upper arm in its sleeve is the thing, leaned on at the share of the walk aimed
  at the wall, and the slip is the walk along it (`WallBrush`). It sounds where the shoulder touches, not at the
  wall's middle (`EntitySnapshot.SlideOffset`), is heard only by you, like the bumps, and follows the wall bumps
  setting. Along a wall of many panels it is one slide; a stop is heard within about 0.15 s. Its voice is made off
  the thread where sounds are placed, so it starts about a third of a second after the slide does, and plays on the
  engine render pool at 22 to 32 % of one core while it lasts. At 45 degrees in Brandt Court's lobby it is 52 dB at
  a metre on plaster and 54 dB on brick, 6 dB under a footstep as the game places them. The lab renders it with
  `--wall-brush`. The wire hash moves to 0179d4ba1563 (OpenFPS.Common changed), so the server and the Windows client
  deploy together; the door fingerprint does not move, and no stream or stored render changes.
- A hand reaches a thing only with nothing solid between: a wall, door, fence or glass between your shoulder and the
  thing stops it (`HandReach`, in OpenFPS.Common so the client and the server ask the same walls). Distance alone
  reached through walls: walking the city, a ground-floor flat's gas hob, 0.3 m inside the outer wall, was named from
  the pavement, and E there could light it. The client asks before naming a thing near you; the server asks before E
  or /heat, /fill or a drop at a hob works a hob or a tap. All 333 hobs in the city are reached from their kitchens
  and none from just outside their walls (HandReachCityTests). Doors and things picked up are still found by
  distance. The wire hash moves to 033d9420e153 (a new file in OpenFPS.Common), so the server and the Windows client
  deploy together; no sound, stream or render changes, and the door fingerprint does not move.
- On Linux FMOD's mixer thread is named "FMOD mixer", kept to the processor's fastest cores when they differ, and
  run at real-time priority (SCHED_FIFO 10) where the desktop allows it, else at a raised nice (`MixerThread`). FMOD
  did none of this: the mixer sat on a slow core half the time and waited for a core at the city's load. On the
  lab's city load the late blocks fell from 43 to 13 and the steady peak from 99 % to 73 %. The client's log says
  what the thread was given; `OPENFPS_MIXER_THREAD=plain` turns it off. No sound, stream or render changes; the
  wire hash stays c226079ee126 (OpenFPS.Audio and OpenFPS.Native are not in it) and the door fingerprint does not move.
- Sean's following driver is taken out of 0.8.0, with the lift-off test that was eased for it: GitHub's run found the
  i4_sport_street stalling at a stop in city traffic with wall heat on, and the i4_turbo 0.6 dB over its approved
  middle band. The city's drivers brake as they did in 0.7.0. docs/BACKLOG.md says what brings it back. The wire hash
  stays c226079ee126 (the engine's sources in OpenFPS.Sound/Core are not in it); the door and cart fingerprints do
  not change. The city's engine voices change back to what Cody approved.
- A door's opening (its latch, bar or hand) is sent once. Since door leaves became bodies a leaf reads shut for a tick
  or more after it is let go, and the server sent the opening on each of those ticks: on a loaded server a glass
  door's opening played over and over until it shut. In the 0.8.0 servers. No hash or render changes.
- Release 0.8.0: the server, both clients and library/v0.8.0 on one commit (`Directory.Build.props`).
  docs/LIBRARY_CHANGES.md has the version's notes: pictures of the street (textures, glass, water, paint, wet roads,
  rain, tyre marks, fire, dirt, the sky map) and of the cars (wheels, measured bodies, lamps, turn signals, doors);
  in sound, drops in time, breaking glass, slides and rolls, leaves in the wind, openings counted once, resting
  posts, and less load. Wire hash c226079ee126, door fingerprint 2e3eb8421f15 and cart fingerprint 99df133c59ef,
  all as the turn signals left them. The 12-10 entries below that say the wire hash stays 41fbc1d4ba8f are wrong:
  the hash takes the library's sources, so lessgc, kerb-post and open-once each moved it (a44098ff's merge says so).
- The city's drivers (the following driver, `VirtualDriver`) read a change in their target speed as it is, from
  Sean's patch 0001: the estimate used to divide by at least 0.1 ms and read the change 4.8 times low at the
  mixer's rate. The throttle still uses 0.21 of the estimate; the brake answers it in full, so a car told to slow
  brakes for it at once instead of lagging. A stepped slow-down now reaches its speed sooner and coasts declutched
  in its gear instead of changing down. That showed the i4_sport_street's free idle swinging 633 to 1,036 rpm
  (docs/BACKLOG.md), so the lift-off test now watches the come-down and 1.5 s after it reaches idle, not the free
  idle after. Neither the wire hash (41fbc1d4ba8f) nor the door fingerprint changes.
- A sound played through the library can name the vehicle body it belongs to (`AudioSource.Body`, `PlacedSound.Body`),
  for hosts that play a vehicle's engine, tyres and exhaust under ids of their own (Resonance). The shadow of the
  bodies, the point put outside the shell and the worker's placing from its own pose all read the body id, so the
  body's shell no longer shadows its own voices by 10-13 dB wherever the body is found. Unset it is the sound's own
  id, as for open-fps's vehicles: nothing open-fps plays changes, no render, no stored stream, no wire hash.
- The late field of the room you stand in is convolved on a worker thread, not on FMOD's mixer thread (TailWorkers,
  DiffuseLateConvolver offload). Its answer to a block is due 160 ms after the block is handed over, so a worker has
  that long; the mixer copies the block in and the answer out. The same samples as before (a test compares the
  two through a field handover and a reset, to within -90 dB). A block the worker is late with plays as silence for
  its missing part, never a click, and is counted in the "Mixer load" line. City load, Release, machine load 26-35:
  traced reverb 29-31 % of the mixer thread down to 24 %, dsp 99-104 % down to 84 %, starves 110-132 a second
  down to none. Not moved: the directional part (its long level is answered the block it is needed, and giving it
  lead costs the head more than it saves), the other rooms' Steam convolutions and the echo rigs (Steam's
  convolution is opaque and cannot be split or run early). Neither the wire hash (41fbc1d4ba8f) nor the door fingerprint changes.
- Every garbage collection freezes FMOD's mixer, whose DSP callbacks are managed code, and the client still allocated
  in its steady state. In the lab's city load the 20 s after the first 10 made 191 collections and now make 99
  (320 and 190 over the whole run; 1509 and 846 ms paused), and the allocation profile is half the size. No sound
  differs, these are allocation-only: the wall transmission's layer lists are reused and a band's leaves gathered once
  instead of per third (WallTransmission, Constructions); model-kind lookups take a span, not a substring, and rail
  and water sound ids are parsed once (ModelKindTable); the named-place lookup reuses its marker list; machine
  groups are pooled and a lone machine's group name made once (AudioWorld). The "Mixer load" line counts gen0 and
  gen1 collections beside gen2. Left: the snapshot's rebuild and interpolation copies, and the Steam Audio tail.
  The wire hash changes, since the library's sources are in it, though nothing on the wire does; the door
  fingerprint does not.
- A body resting on another solid is no longer a post (Sean's question, 12-10). A post passes sound whole because its
  shadow closes from both sides; a kerb's closes only from above and the ground mirrors it, so a long low strip
  screens like a body twice its height. Where a box's face on one axis meets another box's face within 2 cm, or is
  sunk into it, or stands on terrain, that side counts twice before the post test. A rail let into a taller post
  does not rest. It is found once per box when the scene is built (`Resting`), never per ray, and only the post
  test sees the doubled side, not the transmission loss. On the city 1 of 196 posts by size changes (a 0.18 x 9 m
  steel pole beside a wall) and none becomes a post (RestingPostTests). The wire hash changes (the library's sources
  are in it); the door fingerprint does not. Renders with a post-sized body on another solid can (kerbs, low strips).
- A room's opening is counted once, at its true area (Sean's findings 2 and 3, rooms by flood). The routes already
  add each opening's S times tau to the room's absorption, but the room's measured lining also absorbed the open
  area whole, so an opening to the outdoors counted twice and a room read too dead: the city's garage decayed in
  2.17 s where its lining and openings give 3.50 s, the hangar 6.44 s against 9.25 s, a tunnel portal 1.14 s against
  1.55 s. The lining now keeps its open area apart (`Room.FaceOpen`; `DecayMs` adds it, `AbsorptionArea` does not).
  Open and meets areas were also counted by the cells' staircase: a slanted opening came out up to 1.4 times too
  large (a 2.1 m2 doorway turned 45 degrees read 2.89 m2, now 2.05); they take the same normal correction the
  surfaces have, where the faces lie on one plane: two open sides meeting at a corner are not one slanted plane
  (a room open on its south and east read 15.4 m2 open as one, 21.6 now). A doorway the walls draw is framed out to its authored edges where the cells stopped a cell short
  (carpet and lintel). The wire hash changes (the library's sources are in it); the door fingerprint does not.
  Tests: OpeningCountedOnceTests.
- Cars signal their turns, and everyone sees it (docs/GRAPHICS.md, stage 6, lamps, signals and shadows).
  - J and L, the indicator keys that already ticked the relay, now flash the car's lamps for every player. The
    client sends the stalk in each input packet; the server lets it go 0.25 s after the packets stop, so a driver
    who leaves does not leave the car signalling.
  - The front indicators are amber, 400 cd, flashing 90 times a minute, the middle of SAE J590's range. The
    Charger's are in the valance under the bumper, the police car's at the outer end of each head lamp, as on the
    real cars.
  - Neither car has amber at the back: like the real ones, the red tail lamp on the turning side flashes, and while
    it flashes it is not a stop lamp. A box-shell car gets an indicator under each head lamp.
  - `EntityState.Signals` is now two bytes for a vehicle a player can drive; traffic's stays one. Traffic does not
    signal yet.
- Tail lamps stay red at night. A coloured lamp face was clipped and turned toward white by the tone mapping, so a
  tail lamp looked as bright and pale as a brake lamp. A face's brightness now follows how bright it is felt (the
  logarithm of its luminance): a tail lamp at night measured red 127, its flashing side 243, where both had been 244.
  Clear lenses, the head and reversing lamps, glare white as before. By day nothing changes.
- The nearest two cars' head lamp beams cast shadows: a lamp post in front of a car leaves its gap in the beam.
  Four 512-texel shadow maps beside the street lamps' sixteen; the frame cost was lost in the noise at 1080p.
- `--picture` takes `signal=left|right` and `unshadowed`.
- The wire hash changes (c93113c07615 to c226079ee126), so the server and the Windows client deploy together. The
  door fingerprint does not change. `libopenfps_filament.so` is rebuilt for `lamp.mat`; the Windows library comes
  from Actions after a push.

## 2026-12-09
- The server no longer drops ticks at every door's swing, so a player's position stops snapping back. A swing makes
  the server's hearing again, and it made the map's acoustic regions on the tick: 0.5 to 0.8 s on the city, so the
  loop fell behind and dropped 15 to 70 ticks at a time, all day while people came and went through doors. It began
  on 12-04, when the people's sight of falls first asked for the hearing every tick. Now the tick reads the map's
  entities (12 ms in the test, against 717 ms for the regions) and the regions are made with the rest of the
  hearing off it (HearingCostTests). The hearing is made from the same things, so nothing heard changes. Neither
  the wire hash (41fbc1d4ba8f) nor the door fingerprint changes.
- Graphics: the first measured car bodies (docs/GRAPHICS.md, stage 6 step 8). The `charger440` is drawn as a 1969
  Charger-style coupe, orange with two black racing stripes over the bonnet, roof and boot; the police cars
  (`police_interceptor`, `police_v8`) as a Crown Victoria-style saloon, black with white doors. Badges, names and
  logos are left off and the shapes kept. Each is built by our own code from published dimensions and an outline
  measured off a freely licensed photograph, fitted to the length, width and wheels the physics drives, with wheel
  arches over the tyres, glass you can see a dark cabin through, chrome or black bumpers, and lamps. Faces that meet
  at a shallow angle are now drawn smooth. Other vehicles keep their box shells. `--picture park=` draws parked cars
  in the lab. Their lamps, light bar and doors (the entry below) are their own: the lamps glow on the bodies' lamp
  boxes, the Charger's head lamps behind its grille show only while lit, as its covers open then, the bar stands on
  the police car's roof, and the doors swing from the bodies' own door lines, the police car's white. The cabin is
  walled off from the boot and the engine bay, and the body's ends have an inside, so nothing behind them shows
  through the glass; a lamp is set into its end below the boot lid's or bonnet's edge, so no lamp box stands out of
  a rounded corner. `--picture` lights parked cars' lamps at night and in rain, and `siren` flashes their bars.
- The city's rooms are heard from their walls again on the client. The client flooded its rooms inside the map's
  bake, which read the geometry before it was built; when the geometry arrived it found no map yet and did nothing.
  So on the city no flood ran and every room was its box all session. Now the bake never floods: when the player
  is placed, the rooms within 50 m flood first and are swapped in, then the rest flood in the background. The end
  is the same rooms one flood of them all gives, cell for cell (NearRoomsFirstTests). A render can change: indoor
  rooms are their flooded shapes and linings again, not boxes (docs/RESOURCES.md 6).
- The server floods the rooms only of maps somebody is on, and the landing map from the start; another map floods
  when somebody logs in to it or moves to it. Its hearing is made again when a flood lands, so a hearing made from
  the boxes in the first seconds no longer keeps them.
- A room flood allocates 30 to 40 % less (the city 1,266 MB to 884 MB, magnolia_tx 2,230 MB to 1,375 MB), with the
  same rooms to the cell. Neither the wire hash (41fbc1d4ba8f) nor the door fingerprint changes.
- Cars have lamps, brake lights, light bars and doors you can see (docs/GRAPHICS.md 7.4, stage 6 steps 4 to 7).
  - Head lamps throw dipped beams cut off above the horizon, as UN ECE R112 aims them. Tail, stop and reversing
    lamp faces glow at R7's intensities.
  - The lamps are on from sunset to sunrise and while rain or snow falls, from the client's own sun and weather.
  - The street lamps keep their sixteen shadowed spots. The nearest four cars' beams and the nearest two light
    bars are drawn as well, unshadowed.
  - The server now sets `Signals` bit 5 while a car brakes (a driven car's pedal, or traffic slowing or standing)
    and bit 6 while it reverses.
  - A patrol car's bar flashes red and blue, 1.5 times a second each, while its siren is on. That is the middle of
    SAE J595's range.
  - A car door swings open on its door sound and shuts 1.3 s later, on the seat's side. A measured body can give
    its own doors.
  - The wire hash changes (41fbc1d4ba8f to 38618cae9913), so the server and the Windows client
    deploy together. The door fingerprint does not change.
- The client no longer crashes in Steam Audio while doors move and cars drive. Each turn, the sound thread commits the
  cars' bodies into the scene it traces. A build on another thread, remaking the idle pair of scenes after a door
  swung, made instances of every tile, and making an instance commits the tile's own scene. Both pairs share those
  tile scenes, Steam Audio holds no lock, and the bodies' commit read a tile's list of meshes while it was being
  rewritten. The tile set now holds one lock while it makes, changes or commits scenes. The sound thread does not
  wait for it: while a build holds the lock, the bodies stay where they were until the next turn. A test runs builds
  beside the bodies' syncs: without the lock its process died in two runs of three. Neither the wire hash
  (41fbc1d4ba8f) nor the door fingerprint changes.
- A passing bus lifts the leaves (docs/PHYSICS_BOUNDARY.md 18.28). The air a moving vehicle pushes, read along its
  way five times a second, lifts the leaf litter where the wind leaves it lying, and the leaves it lifts are heard
  as the wind's are. On Main Street in the city's usual wind nothing lifts until a bus goes by; then the leaves at
  the kerb under the street trees rise behind it. Twenty buses cost 16 to 29 ms a second off the game's threads.
  Behind `OPENFPS_MOVING_AIR=1`. The wire hash changes (f8047e1b8f2a to 41fbc1d4ba8f), so the server and the
  Windows client deploy together; the door and cart fingerprints do not change.
- Graphics: the corridor seen from City Hall's lobby is lit (docs/GRAPHICS.md, "What is drawn"). Of the city's lamps,
  the 16 drawn were ranked by the light each puts on the eye, so a downlight whose cone never reaches the eye counted
  for nothing: the lobby's ceiling lamps took every place and the corridor through its south opening was black. Lamps
  are now ranked by the pool of light where each one's beam lands, as seen from the eye, and those whose pools are in
  sight come first. The exposure still comes from the light on the eye, so it is unchanged.
- Graphics: rain no longer falls indoors. Each streak kept a sheen of the sky that its cover did not dim, so under a
  roof, in a dark room's exposure, the drops showed as white rods; the streak now dims all its light by its cover. By
  day the rain in the open is much fainter than before, since most of what showed was that sheen; at night it looks
  about the same. The graphics library is built again.
- Graphics: `OPENFPS_GRAPHICS_BACKEND=opengl` starts the Linux client on OpenGL instead of Vulkan, to tell whether the
  flashing squares belong to one driver. The wire hash and the door fingerprint do not change in any of these.
- Graphics: the flashing squares Cody caught with F9 (city hall at dusk, looking out of the door). The 30 frames show
  single frames, about a quarter second apart, where squares of the screen 96 pixels a side (Filament's light grid)
  go darker, brighter, black or white while the view stands still. Two things changed. The sky was made again four
  times a second whether the sun had moved or not, with its reflections filtered on the render thread each time; it is
  now made when the sun has moved a quarter of a degree. Filament's handle arena filled two minutes into the session,
  and its per-frame arena, which holds that light grid, is undefined behaviour when it overflows; both are now several
  times their defaults. The lab did not reproduce the flashes, so Cody's next F9 is the check. The wire hash and the
  door fingerprint do not change.
- The leaves moving in a gust are heard in the game (docs/PHYSICS_BOUNDARY.md 18.27). The four cells round you with
  the most leaves aloft for their distance each play the lab's litter voice, as rain's patches do: it measures its own
  level, is placed by it, and is heard through walls and round trees by the acoustic worker's path. The city's usual
  wind lifts nothing; in a 12 m/s wind four cells sound in Elm Park. Behind `OPENFPS_MOVING_AIR=1`. The wire hash
  changes (f9f5695ca366 to f8047e1b8f2a), so the server and the Windows client deploy together; the door and cart
  fingerprints do not change.
- Heard by Cody: the leaves moving in a gust approved for now from renders ("good for now"; a little sizzly, the high
  end cut off, docs/BACKLOG.md "Leaves in a gust heard").
- Graphics: the client no longer stops a second after logging in. A car's paint, a pane of glass and a body of water
  start as ordinary surfaces and kept their claim to the sky map after they changed, though their materials have none;
  when the first sky map arrived, giving it to one of them failed, after the one-cell map it replaced had already been
  freed, and Filament's driver thread stopped the game on the freed texture. Those three now give the map up when they
  change, and a new map reaches every surface before the old one is freed. The graphics library is built again; the
  wire hash and the door fingerprint do not change.
- Graphics: the street seen from inside a building is lit (docs/GRAPHICS.md, "Shadows and indoors"). Each surface
  now takes the sky's light by its own view of the sky, from a map of 2 m cells round the eye built on a niced
  thread, where one share measured at the eye darkened the whole picture; and the eye adapts to the light where it
  stands or to the daylight it looks at, whichever is more. In the Marlow Tower lobby at noon, looking out of the
  glass door, the building across the road went from black to lit and the road from a mean of 52 to 190 of 255,
  none of it clipped; turned away, the lobby went from black to a mean of 69, its tiled floor 178. Glass lets the
  sky's rays through. Out of doors the exposure is as before; the sky is drawn at its full brightness in a street
  between tall buildings (it was dimmed with everything else), and the road beside them is slightly darker by its
  own narrower view. The graphics library is built again (one call removed, one added); the Windows one comes from
  CI after a push. The wire hash (f9f5695ca366, since the litter) and the door fingerprint do not change.
- Leaf litter falls from the trees, and the leaves moving in a gust can be heard in the lab (docs/PHYSICS_BOUNDARY.md
  18.26). Every crown, hedge and wood drops litter under it and out to one and a half times its height, as a willow's
  leaves were measured to drift; the city has 938 litter cells (Elm Park) and Magnolia 130,805. Footsteps and tyres read
  the litter only on open ground, not on roads or floors, and the server steps the layer off the tick. The sound of the
  moving leaves is a new library synth: each leaf strikes the bed as it tumbles, at a strike level measured from the
  game's own leaf footstep recordings, with the air read live, so the leaves crackle as each gust comes and stop when it
  passes or when they are wet. Heard in renders only (~/openfps-listen/leaves-in-a-gust/); the in-game voice is next.
  All behind `OPENFPS_MOVING_AIR=1`. The wire hash changes (cb94302e66d5 to f9f5695ca366), so the server and the
  Windows client deploy together; the door and cart fingerprints do not change, and the trees sound exactly as before.
- Heard by Cody: the drops on the floor as built, the cardboard box and the three drop laws approved for now
  ("generally better"; the boxes on wood sound small, docs/BACKLOG.md "Scrapes, rolls and boxes heard"); the
  rolled things ringing on and the carts unchanged by it approved; the stone into water approved from renders.
- Graphics: F9 saves the next 30 frames the game draws, every one in a row, to openfps-frames/<date-time>/ in the
  home folder, with frames.txt giving when each was drawn (docs/GRAPHICS.md section 6). The frames are read back as
  the GPU finishes them, without waiting, so they are drawn at the same pace and overlap as on screen; the game
  says when it starts and where they went. The 10-second graphics line in the log now also says what changed in
  the scene since the last one: lamp choices applied, spots made and removed, new worlds, and pieces removed, new
  and built. Both are to find the flashing seen soon after logging in. The game window is always made readable
  now. The graphics library is built again (three new calls); the Windows one comes from CI after a push. The wire
  hash (cb94302e66d5) and the door fingerprint do not change.
- Graphics: lamps drawn only as far as their light lands, and near raindrops blurred (docs/GRAPHICS.md 7.1, 7.3).
  Each lamp casts 65 rays across its cone once per world and is drawn to 2.1 times its farthest lit landing, not to
  the 0.1 lux inverse-square cut: a main-street lamp 9 m up to 46 m, not 199. Filament gives a light to every
  screen tile and depth slice its sphere crosses, under the road as well, so the long reach was all cost. The
  eye is focused far off, so a drop near it is now blurred across the pupil (Moon and Spencer's fit, about 2 mm by
  day and 7 mm at night) and its light spread over that: the sharp near streaks that crossed the picture like glass
  rods are soft and faint, a 1 mm drop near the eye passing under half its light by day and a seventh at night.
  The client logs where the eye is, which way it faces, the hour and the lights drawn every 10 seconds, so a
  screenshot of the flickering tiles seen after five minutes can be matched and drawn again in the lab; the
  flicker has not been reproduced yet. The graphics library is built again (the rain material); the wire hash
  (96eb08d203c4 since the drops) and the door fingerprint do not change.
- A thrown thing is heard sliding on the floor (docs/PHYSICS_BOUNDARY.md 18.25, docs/CONTACT_IN_TIME.md 22). The
  server follows each flying thing's slip along a floor and sends the slides within earshot each tick
  (`ContactSlides`); the client plays the nearest two through the contact solver, at the slip sent and the map's
  gravity, with the thing and the floor as the drop has them. Each voice is made on the render pool and costs 0.04 to
  0.52 s of a core a second. The levels at a metre run from 25 dB (a rifle on a smooth slab indoors) to 87 dB (an axe
  on an outdoor slab): within a few dB of the old scrape law on rough floors, 20 to 40 dB under it on smooth floors
  and wood. A slide is heard about 0.1 to 0.7 s after it starts, and its stop 0.25 to 0.7 s late. Boxes, bread, rice,
  bottles, the basket, the rifle and firewood slide 1 to 2 s when thrown; thin metal things, small metal blocks and a
  crowbar hop or tumble and are heard only as drops. The wire hash changes, so the server and the Windows client
  deploy together; the cart fingerprint changes (the solver's sources changed; the pram's takes, rendered before and
  after, are byte for byte the same), the door fingerprint does not.

## 2026-12-08
- Graphics, stage 5, step 6, dirt and worn paths (docs/GRAPHICS.md 7.3). Dirt settles on every surface out of
  doors, more of it near the roads and low down, and stays where the rain does not wash it: under eaves, canopies and
  the car park's decks, and at a wall's foot. A room behind a wall stays clean. The grass along the paths the map's
  people walk is worn to the soil. All the amounts are estimates, for sighted helpers to judge. The walks join the
  roads message, so the wire hash changes (e19e76640830 to 56928e6653cc); the graphics library is built again; the
  door fingerprint does not change.
- Dropped things are heard landing on the floor as built by default (docs/PHYSICS_BOUNDARY.md 18.22);
  `OPENFPS_DROP_INTIME=0` on the server brings back the half-sine drops. A dropped thing's own stop now radiates
  as a rigid sphere of its size does (Kinsler and Frey), falling off above sqrt 2 c / (2 pi a): 620 Hz for a 20 cm
  block. Through a carpet, the slab under it is held to its own hardness rather than the pile's: a steel bar sank 18
  cm into the clerks' 50 mm carpet and took 0.75 s to render, and now meets the slab in 16 ms and renders in 0.09 s.
  The client renders one landing at start so the first is not late. Every landing on the city's floors renders in
  under 0.27 s, inside the 0.4 s a strike waits. Knuckle and palm strikes are byte for byte as before. The wire
  hash changes (the strike engine is in it), so the server and the Windows client deploy together; the door and cart
  fingerprints do not.
- Graphics, stage 5, step 5, fire and smoke (docs/GRAPHICS.md 7.3). Every fire is drawn: a map's and those the
  spread lights, at the point of its life the sound is, less what water has taken. Its flames are the sound's own
  bodies of fire, as tall as its heat makes them, leaning in the wind by the spread's tilt law and puffing at the
  sound's rate. Its light is the radiated third of its heat at a flame's luminous efficacy (a fire pit 190 cd, a
  burning car 11,853), and the eye's exposure takes it in, so a fire at night is not a white blaze. Its smoke rises at
  the plume's speed, bends downwind and thins as it widens, as dark as the soot a fuel gives: wood smoke is a pale
  wisp, a car's is black. Several figures are estimates, marked in the doc. The graphics library gains two
  materials, so it is built again; nothing goes on the wire.
- Scrapes and rolls rest as a drop does (docs/PHYSICS_BOUNDARY.md 18.24). `ContactNoise` and the contact solver take the
  drop's resting law (three Hertz points, the same `RestingLoss`) at the map's gravity instead of the whole-joint support
  loss, so a pipe or bottle rolled on wood or concrete rings on as it does when dropped: 4 kHz and up 10 to 25 dB
  higher in the contact renders, 125 to 500 Hz 3 to 9 dB lower, peaks within 2 dB. A flat face dragged, carpet and the
  carts keep the whole-joint loss and render as before. The wire hash and the cart fingerprint change (the carts render
  again once in the client); the door fingerprint does not. Renders in ~/openfps-listen/rolls-rest/.
- Graphics, stage 5, step 4, tyre marks (docs/GRAPHICS.md 7.3). A sliding wheel lays a strip of rubber the
  width of its tyre along its path, as dark as the friction work it does on the road: a car's locked wheel on dry
  asphalt covers two thirds of the road, one just past its peak sideways a sixth, and on a wet road less. Gravel,
  dirt, snow and ice take no rubber. Each client lays the marks of what it saw slide, from the wheels' state already
  sent, so nothing goes on the wire. The marks halve each 7 game days, three times as fast in rain; both figures are
  estimates. The graphics library gains a marks material, so it is built again; the wire hash and the door
  fingerprint do not change.
- Dropped things land on the floor as built (docs/PHYSICS_BOUNDARY.md 18.22). The server finds what is under a
  landing in the geometry (a timber deck on joists, a table top, a slab on the ground or held up, carpet over a slab)
  and the client strikes that floor with the thing, the contact solved in time as a door or a wall is struck: the
  force has the length the two bodies give it, the floor knocks by its own modes and near field, and the thing is
  heard stopping (acceleration noise, Richards 1979) and ringing. On a light floor the knock leads, so a steel bar on
  a table or a timber deck is the table's knock 33 to 37 dB over the bar's ring; on a slab on the ground the bar
  rings. A bottle or a box gives way through its wall, a plate in series with the contact, and a cardboard box is
  its own dull thump. The resting weight uses the map's gravity. In time is off until heard: `OPENFPS_DROP_INTIME=1`
  on the server turns it on. In-time landings are 15 to 40 dB louder at the peak than the half-sine ones, and one on
  carpet renders in up to 0.8 s where a strike waits 0.4 s, so both wait on Cody's ear and a faster render. The wire hash changes; the door fingerprint does not. AudioLab `--drops floors` renders both.
- A broken bottle shatters into many pieces (docs/PHYSICS_BOUNDARY.md 18.23, "Shattered, not a few pieces").
  It sounded like a couple of pieces: the whole wall was cut as fine as at the strike, too small to ring where it
  can be heard. The pieces now grow with their distance from the strike, as a pane's do round its hole, up to
  2,000 of them, the largest ringing as they land and slide. The tail after the first 20 ms is 10 to 30 dB louder,
  within the range of 18 recorded bottle smashes. Panes sound as before. Cody approved it by ear the same day ("glass shatter
  sounds great now"). The wire hash and the door fingerprint
  change.
- A glass bottle breaks where it lands (docs/PHYSICS_BOUNDARY.md 18.23). One rule for everything brittle: the
  blow against the bottle's wall, from both materials and the attitude its body landed in, against glass's
  strength for a blow of a few milliseconds, each bottle drawing its own strength from the spread measured on 30
  beer bottles (Nentwig et al. 2021). From a metre, about two bottles in five break on concrete and tile and one in
  four on wood; thrown down, every one on a hard floor; none on carpet, almost none on grass. A broken bottle is
  heard as a crack, the base and neck ringing short, and the shards bouncing and sliding; it leaves the world and
  what it held falls out. Glass gains a Weibull modulus and a crack growth exponent. The wire hash and the door
  fingerprint change.
- The editor's Place menu has a Lights category for the room lights and street light columns graphics stage 3 added;
  they had fallen under Other, which the category test forbids.
- A cardboard material (resonance index 64): single-wall corrugated board, 4 mm and 0.56 kg/m2, its stiffness along
  and across the flutes measured (Fitas et al. 2025) and its damping from Goff's 1957 thesis. The cardboard box is
  made of it with its 4 mm wall declared, where it was Wood: dropped, it no longer rings for a second like a wooden
  crate but knocks and dies in a twentieth of a second at 1 kHz. Its colour is an estimate until the USGS brown-box
  spectrum is read. A box may now declare its wall (ItemWallMetres), as the box's modes already read it; the prefab
  check allowed it only on tubes and shells. The wire hash and the door fingerprint change.
- Graphics, stage 5, step 3, rain falling (docs/GRAPHICS.md 7.3). Rain, sleet, hail and snow fall as streaks, drawn
  from the spectrum the sound counts, each size kept out to three times the distance at which it fills a pixel (Garg
  and Nayar 2005). A streak is as long as the particle falls while the eye integrates, 25 ms by day and 100 ms in
  the dark, and as clear as the time it covers a point. It slants with the wind, and none falls under a roof. Up to
  100,000 are drawn, about 1.4 ms a frame. The mesh is built once and the shader moves it, so the render thread
  only sets four numbers a frame. Flakes are seen at 3.5 times their melted size, and hail brings the storm's rain
  with it. The field lives in the client, so the wire hash does not move (e5f4a8e644bd). AudioLab `--picture`
  gains `falling=KIND` and `still`.
- Graphics, stage 5, step 2, rain rings (docs/GRAPHICS.md 7.3). Rain rings the water standing in puddles and gutters
  and on open water bodies. Each ring's edge runs at the slowest group speed of water's capillary-gravity waves,
  0.178 m/s, its crests 43.6 mm apart (Lighthill 1978), and they fall as often as the sound's drops of a millimetre
  and up: 130 a square metre a second at 1 mm/h, 920 at 8 mm/h. The law lives in the client, so the wire hash does
  not move (e5f4a8e644bd). The puddles themselves were already drawn by step 1. The clear coat mirrors only the sky,
  so a puddle does not yet reflect the street.
- Graphics, stage 5, step 1, wet surfaces (docs/GRAPHICS.md 7.3). In rain, what is open to the sky darkens by Lekner
  and Dorf's law (a dark surface keeps 55 per cent of its light, white stays white) and takes a clear coat of water,
  glossy in the texture and a mirror where water stands. What a roof, eave or canopy covers stays dry: a map of
  each half-metre column's top around the eye, built on a niced thread. Walls facing into the wind take the driving
  rain ISO 15927-3 gives. How wet comes from the road water the server already sends, so the picture dries as the
  tyres hear the road dry, and the puddles and gutters stand as mirrors where the road water puts them. Nothing new
  on the wire. AudioLab `--picture` gains `rain=MM_PER_HOUR`.
- Dropped things, three laws (docs/PHYSICS_BOUNDARY.md 18.21). A thing on a hard floor rests on three Hertz points,
  so only their share of each mode's energy is lost there (Johnson; Rayleigh; Ungar and Kerwin; the floor's point
  mobility from Cremer, Heckl and Petersson): a steel bar on concrete rings 1.7 s where it stopped in 0.13 s, and
  carpet is unchanged. The floor's ring is set by its own mass and size by the same law as the item's modes, not 5 dB
  under the blow: a slab is 33 to 70 dB under the thing, a wooden floor 12 to 53, and the low thud that led every
  drop is gone. A new `Box` shape rings as its walls, a Leissa plate stiffened by the air inside (Pretlove): the
  plastic box goes from one 7.7 kHz mode to 145 Hz and up; the first-aid kit and the cardboard box are boxes. Body
  falls on concrete are 2 to 5 dB quieter in rms. Renders in ~/openfps-listen/drop-laws/. Wire hash 18f0db442bee
  (server and Windows client together); door fingerprint f602fef7aaf8 unchanged.
- Graphics, stage 6, steps 1 to 3, vehicles (docs/GRAPHICS.md 7.4). Every vehicle drawn as its shell now has a
  wheel wherever its chassis puts one: a tyre tube of the tyre's unloaded radius and section width with a rim disc
  inside it, at each axle's place and half its track out, from `VehicleWheels.Of`. Each wheel spins at the wire's
  angular speed, carried between states in the client, and rides by the wire's travel (`TravelMetres`); a vehicle
  with no wheels on the wire (parked, or out of range) draws them still, at no travel. The shell already stood at
  the right height (its underside 0.15 m over the road, the wheel's unloaded radius putting its bottom on it), so no
  lift was needed. The server fills each steered wheel's `Swivel` with its turn to the left of straight ahead, the
  existing field: no wire byte moved, though its doc comment moves the source hash (e5f4a8e644bd on top of the
  dropped things), so the server and the Windows client deploy together. The client turns the front wheels by it.
  Nothing in the sound reads a car's swivel, and no stored stream moved (the four replays pass plain and on four
  processors). The vehicle transform already pitches and rolls the body from its suspension (VehicleStep line 324),
  so no lean law was added. A tyre shape builds in 24.9 us off the thread, once per
  size; a frame only composes turns and places the wheel meshes. Traffic's wheels stay straight because its hold
  sets no steer angle. The picture test (a stock car side on, rim and tyre pixels) could not run here (no display or
  Vulkan device) and runs at review. Door fingerprint unchanged (f602fef7aaf8).
- Graphics, stage 4, steps 2 and 3, surfaces (docs/GRAPHICS.md 7.2). `tools/textures/pack.py` packs the 31 CC0
  texture sets at 2K and 1K as KTX2 (UASTC, Zstandard): 234 MB and 56 MB, with a manifest of sha256s and mean
  levels built into `OpenFPS.Graphics`. `SurfaceTextures` fetches each set the first time it is drawn, from
  `OPENFPS_TEXTURES` (a URL or a folder), checks it, and keeps it in the player's cache; the client logs a set
  that failed. Filament transcodes them to BC7 on a worker thread. The `textured` material projects a set along
  the mesh's three axes at its real size, with its normal map, the pattern never mirrored, and repetition broken
  by the set's own low mips; the set gives the pattern and the light card the level, which holds within 2 per
  cent. No frame cost measured (14.1 ms flat, 12.6 at 2K, 13.8 at 1K, at 1080p). AudioLab `--picture` gains
  `frames=N`. No host yet: until the VPS has its domain every surface stays flat.
- Graphics, stage 4, step 4, glass (docs/GRAPHICS.md 7.2). Glass, laminated glass, acrylic and polycarbonate are
  drawn as clear sheets: what is behind shows through, bent as parallel faces bend it, and the faces reflect by
  Fresnel's law at their card's index (1.52 for glass). A pane casts no shadow. Water and ice fill their shape and
  wait for step 5. Brick seen through a pane keeps 95 per cent of its level; no frame cost measured.
- Graphics, stage 4, step 5, water (docs/GRAPHICS.md 7.2). Each body of water is drawn as its own clear body at
  index 1.33, its floor dimmed over its depth by pure water's absorption (more red than blue), and its top rippled by
  the wind: `WindRipples` in `OpenFPS.Environment` turns the ten-metre wind, the body's fetch along it and its depth
  into 32 trains of capillary-gravity waves, from the same fetch-limited sea the shore sounds use. Calm water below
  1.5 m/s is glass. The Elm Park fountain at the default wind gets 9.5 cm ripples; no frame cost measured. AudioLab
  `--picture` gains `wind=SPEED,FROM`.
- Graphics, stage 4, step 6, car paint (docs/GRAPHICS.md 7.2). Cars are painted in the shares of new cars' colours
  (Axalta 2022, North America: white 30 per cent, gray 20, black 19, blue 11, silver 9, red 7, the rest a few), each
  picked by its id so every client agrees, under a clear coat of index 1.5. The sky is now reflected too: metals and
  metallic paints had drawn near black away from the sun, and water reflects the sky. A parked car's own steel
  panels are no longer drawn over its painted shell. No frame cost measured (10.2 and 10.9 ms at 1080p). Buses and
  lorries keep their materials until an editor can set liveries (docs/BACKLOG.md).
- The 0.7.0 Linux client download carried a graphics library built before the lamps, which lacked `ofg_spot`, so
  the pictures failed at login and the client called the library missing. The download on the release was replaced
  with one carrying a library built from the release's sources (and the README's glibc note); nothing else in it
  changed. `tools/check-filament.sh` lists what the client calls that a library lacks: `publish-linux.sh` refuses
  such a library, `run-gtk-client.sh` rebuilds it, and the client now says the library is older than the game rather
  than missing. The Windows library comes from Actions, built from the pushed sources, and was whole.
- Release 0.7.0: the first release of the server and clients, and library/v0.7.0, on one commit with one version
  (`Directory.Build.props`). The repository is MIT licensed (`LICENSE`), with what it is built on in
  `THIRD_PARTY_NOTICES.md`. `publish-linux.sh` packages the Linux client (GTK) with a launcher and
  `docs/LINUX_README.txt`; `publish-server.sh win-x64` now makes a zip; every download carries the version and the
  license in its name and folder. The door renders and cart takes both clients ship are made by
  `tools/publish-renders.sh`, moved out of `publish-windows.sh`. docs/LIBRARY_CHANGES.md has the version's notes.
  Wire hash 93d52cd9d127, door fingerprint f602fef7aaf8 and cart fingerprint 615dc05a020a, all as the lamps left
  them.
- Graphics, stage 3, step 6, lamps (docs/GRAPHICS.md 7.1). `tools/gen_city.py` places 196 street lights along the
  city's roads by IS 1944 (1970): 9 m columns staggered every 27 m with 14,500 lm on collector roads, 7.5 m columns
  on one side every 22.5 m with 2,500 lm on residential and service roads, each at the kerb setback with its arm
  over the road, on a pavement or the verge where nothing else stands. The lumens are the least that meet the
  standard's initial levels at its widest spacing: 20.4 lux at 0.48 on a main street, 5.75 at 0.47 on a side one.
  Their photocells switch on at 1.5 foot-candles and off at 1.5 times that (ANSI C136.10 photocontrols), each
  within 0.3 of the figure; at the equinox they come on at 18:35 with the sun 4.5 degrees down. The generator also
  puts a silent, non-solid box in each of 100 rooms (City Hall's offices, chamber, records rooms, lobby, corridors
  and stairs; the towers' corridors and stairs; the terminal's concourse; the garage's three levels), and the client
  lays 600 mm, 3,600 lm panels under its ceiling at the fewest that meet EN 12464-1's level and uniformity for that
  kind of room on direct light alone. The client finds lamps from the prefab id it already has, ranks the lit ones
  off the render thread, and draws the 16 that light the eye's surroundings most, those in sight first, as shadowed
  Filament'spot lights; their light joins the sky's in the camera's meter. New prefabs `street_light`,
  `street_light_residential` (Metal) and seven `lights_*`. Columns keep a body's width off the pavements' walking
  lines, so 16 at corners moved up to a metre. The columns are solid to walk into but sound goes round them: a box
  whose two narrower sides cast a top-band shadow (D squared over the wavelength) no longer than a metre, about
  21 cm across, is a post and passes every band whole (`WallTransmission.IsPost`); before it a column 1.6 m from a
  listener took a footstep's middle band. A scan leaves out a room's light box, as it does a region. The 296 new
  entities move every dynamic id up by 296, which moves a parked car's beacon in garage_drive's spoken list by half
  its period and the people replay's door changes (stored again). Wire hash 93d52cd9d127 (the post rule is in
  Acoustics); door fingerprint unchanged.
- City Hall, the catalogue and cooking merged; city.json made again from the merged generator (9,540 entities:
  City Hall's, then the nature finds, then the flats' hobs). Elderberries carry a `Cooking` block (a 5 mm berry
  heated through to 85 °C, an estimate): cooking's prefab rule rejects food that must be cooked but has no way to
  be, and without it both Elm Park elderberries were left out of the map. The people replay, the spoken garage
  drive, and the city's door and canopy counts take City Hall in. Wire hash c4d7da68f7c2; door and cart
  fingerprints unchanged.
- Door leaves are hinged bodies in the game: `BodyWorldSystem.DoorBodies` is on by default, since Cody approved the
  renders in ~/openfps-listen/door-bodies/ ("those sound good"). `OPENFPS_DOOR_BODIES=0` turns it off and the leaves
  swing on the old lerp. A closer's latch lands about half a second later than the lerp's, the knob door's shut
  follows how hard it was shut, and a thing on the floor stops a closing leaf. Vehicle shells were already on (since
  2026-12-05). Cody also approved the renders of the six other pushed things (docs/CONTACT_IN_TIME.md section 21) for
  now.

## 2026-12-07
- Graphics, stage 3, steps 1 to 5 (docs/GRAPHICS.md 7.1): the sun's and the moon's light follow the Naval
  Observatory's circular 171 and meet its printed figures (123,786 lux from a 90-degree sun, 0.0317 from a 97
  per cent moon 18 degrees up), and the brighter body is the one shadowed sun. The clear sky is Preetham, Shirley
  and Smits at turbidity 2.5 as a 32-texel cube map and its nine radiance harmonics, with the sun's disc; twilight
  falls by the USNO tables through -6, -12 and -18 degrees to a dark site's 2 x 10^-4 cd/m2 night, with the moon
  on top. The camera's incident meter gives EV100 = log2(E x 100 / 250), the eye adapts in 0.1 s to brighten and
  0.4 s to darken with Krawczyk's key capped so night stays dim, and noon reads about 15.6 EV100. The sun casts a
  2,048-texel, four-cascade shadow to 80 m, ambient occlusion is on at 0.5 m, and the sky's light indoors is scaled
  by the sky view factor (1 on a lawn, 0 in a sealed room, 0.5 beside a wall) by rays off the render thread. A sky
  cube and its harmonics take 3.92 ms on the niced thread; a view-factor look 0.023 ms. The exposure goes to Filament
  as f/1 at ISO 100 for 2^-EV100 seconds: `Camera::setExposure(float)` takes the inverse of the exposure it sets,
  and passing the exposure itself turned every outdoor picture white. The picture tests (noon sky, mid-grey card,
  room with and without its roof, and stage 2's) pass drawn on a GPU. `tools/build-filament.sh` builds in a folder
  of each checkout's own. Nothing heard changes; the wire hash (5cb8877d5c9d) and the door and cart fingerprints
  do not move.
- Cooking on the gas hob (docs/COOKING.md, docs/OPEN_WORLD.md 4.4). A pan, pot or kettle set down standing at a hob
  goes on the free burner that suits it, and heats by the burner's output at the knob's setting through one law
  for every pan and food (`OpenFPS.Environment.Cooking`): its body's heat, convection and radiation, water that
  boils and boils away, food cooked when its middle reaches its safe temperature (chicken, mince, eggs, potato) or
  by time at a simmer (rice, pasta), and charred on a dry hot pan. Measured against what is known: an empty coated
  pan on full is at 326 °C at five minutes (EWG measured 383 on a larger burner), 1.5 L boils in 5.8 minutes, chicken
  on medium is cooked in 11 minutes and burns on high. E at the hob turns the knob under the newest pan, `/heat`
  a named one; E at a tap holding a pan fills it while the tap runs, `/fill` and `/empty` by amount; Shift+I at a
  hob reads every pan. Nearby players are told when water boils, a pan boils dry, food burns or is cooked, and
  cooked food is renamed. Food with `FoodNeedsCooking` (rice, chicken and the rest) is eaten only cooked; cooked
  state, and a pan's water, survive a logout. `/take` takes out of a pan or any container in reach. Beside a sink,
  E works the nearer of tap and hob. Every flat in the city has a hob beside its kitchen sink (tools/gen_city.py:
  333 hobs appended, every other entity's id kept). The prefabs frying_pan, saucepan, stock_pot, kettle and
  pan_lid gained a `Cookware` block, and chicken_breast, minced_beef, eggs, potato, pasta and rice a `Cooking` one. The wire hash moves
  (new hashed types); the door and cart fingerprints do not. No sound yet: the sizzle and the boil are stage 2.
- A thing let go over water goes in (docs/OPEN_WORLD.md 7.8). A stone or anything else dropped or thrown onto a
  water box no longer bounces or knocks as on a floor: it is heard as a splash from its own mass, size and entry
  speed, by the law a round's water entry already uses (slap, cavity, the bubble's Minnaert ring, the drops), and
  then sinks under drag and buoyancy (a stone falls at 1.15 m/s) to rest on the bottom, out of reach of E and G, or,
  if it is lighter than water, floats at its draft and can be picked up. People still stand on water as before. A
  round's water entry is unchanged to the bit: the cavity law is now continuous in speed and the same at a round's
  speed. New: `Immersion` (Physics), `WaterEntry` (Server), AudioLab `--stone-splash`; StoneSplashTests. The wire
  hash does not move; the door and cart fingerprints do not move.
- The audio camera hears from where it is (docs/OPEN_WORLD.md 7.7): its shelter and its indoor reading are taken at the
  camera by the code the body uses, so a camera pushed out of a doorway is outdoors while the body is still indoors,
  and the ear wind's shelter follows the camera's ear. It costs 0.098 ms a frame on the city (Debug). The camera's pose
  now crosses threads as one immutable object swapped with Volatile, not a half-written place and facing. No wire
  message, emitter stream or replay changes.
- Graphics on Windows: the Windows client had no graphics library, so the Graphics setting always failed there. A
  GitHub Actions job now builds it with Microsoft's compiler against Filament's Windows release
  (`.github/workflows/filament-windows.yml`), and `publish-windows.sh` fetches the one built from its own sources
  and will not make a zip without it (`OPENFPS_ZIP_WITHOUT_PICTURES=1` makes one on purpose). The pictures start on
  OpenGL when Vulkan cannot, on Linux too. The job first runs on the push that carries it.
- City Hall (docs/OPEN_WORLD.md 5.1): the generated city has a two-storey civic building on the free plot east of
  the Union Building, fronting Foundry Street, and the spawn moves into its lobby at 60, 114, facing in.
  Sixteen named rooms round a double-height Tile-and-plaster lobby: the clerks' counter and glazing, the corridor,
  carpeted offices and records rooms under acoustic tile, a stairwell and upper corridor, and the carpeted council
  chamber with a wood dais and soft seats. The entrance is an automatic glass pair across a brick forecourt; the
  lift doors are the first `elevator_door` pair placed, with no car or machinery; steel push-bar back and stair
  doors, knob doors and the chamber's two leaves fill the rest. The clock, ATM, vending machine, phones and lift
  machinery are one comment each where they will go. The city goes from 8,927 to 9,183 entities (+2.9%), 724 to
  741 regions, 57 to 63 portals and 514 to 532 doors; the named parts and 114 machines are unchanged. Every new
  room measured 6/6 walled, and the city tests, the hour on the city with Alex, the physics replays plain and at
  four processors, and the three spoken-lines replays pass. The wire hash (5cb8877d5c9d), door fingerprint
  (f602fef7aaf8), cart fingerprint (615dc05a020a) and render fingerprints do not move; no stream is regenerated.
  The next place in the plan is the park.
- The catalogue of things (docs/OPEN_WORLD.md 4.1): 69 new item prefabs, all data, so every kind
  section 4.1 lists can be found, carried and used. Ten tools with masses from their makers; the dollar's
  coins and notes at face value; gold by mass and purity at the LBMA PM price of 2026-12-04 ($3,725.60 an
  ounce, the constant in Money); nineteen foods, their energy USDA's per 100 g times the contents, the
  ones a person would not eat raw marked as needing cooking; cookware with true pan bases; painkillers;
  a backpack and a box; and thirteen found-in-nature things, mushrooms and berries among them, with real
  look and smell, published poison sources and a poison as negative HealPoints. Nature is its own kind in
  the Shift+comma ring, appended so old settings still read, chosen by a prefab field and stepped through
  by comma and period; it shares the item's beacon tone because no new sound was this task's. The grocery
  shelf stocks the food and the hardware shelf the tools (Magnolia's and Albany's shops), and Elm Park
  holds two of each nature find, laid by the generator (24 entities, city now 9,207 with City Hall). No sound is new;
  the wire hash (5cb8877d5c9d), the door fingerprint and the cart fingerprint are unchanged.
- The sound library's v0.6.0 (docs/LIBRARY_CHANGES.md), tagged library/v0.6.0 and pushed with main. Its notes
  gained the changes that had none: moving air and leaf litter, the gentle knob shut, the loaded cart, the audio
  camera, and things in hand. The VPS and the Windows zip are not deployed: they stay at d848bb06f9e3.
- Graphics, stage 2 (docs/GRAPHICS.md): with the pictures on, the world is drawn in flat colours. Every material
  has a light card (its measured colour where a free source gives one, an estimate marked as such where not), and
  each piece of the world is drawn in its materials' colours under one fixed sun: roads, pavements, ground, brick,
  glass. Other people are drawn as a figure their height, vehicles as their body shell, other things as their
  box, moving as they move. Pieces are sorted on a background thread and handed over a few milliseconds a frame,
  so walking into new tiles does not hold a frame. AudioLab `--picture at=E,N,H heading=... out=FILE.png` renders
  what a player standing there sees, for checking pictures without a sighted eye. Nothing heard changes; the wire
  hash and the door and cart fingerprints do not move.
- Graphics, stages 0 and 1 (docs/GRAPHICS.md): the world can be drawn in the game window, by Filament 1.81.1 on a
  render thread of its own. Settings has "Graphics: draw the world in the game window" and "Game window full
  screen", both off by default; in game F11 switches full screen and `/graphics on|off` the pictures, both saved and
  spoken. A start that fails is said once and the pictures stay off for the run. The camera is at your ears and
  turns as they do, or at the audio camera when it is up; the scene is only the sky's colour until stage 2. In the
  GTK client the picture is an X11 window inside the game window that takes no keys, so Orca reads the window as
  before (Cody checked it, and quitting with the pictures on); 150 to 165 frames a second at 2560x1600 on Vulkan.
  Wayland is not needed: screen reader users run X11. The Windows client has the same settings and a pane that
  takes no focus, written and built but not run until the Windows library is built by GitHub Actions. The native
  library is built by `tools/build-filament.sh` into `lib/`, not kept in git. `./run-gtk-client.sh graphics` turns
  the pictures on for one run. The wire hash and the door and cart fingerprints do not move.
- Throwing, for finding a drop (docs/OPEN_WORLD.md 7.4, 7.8): Shift+Q throws what you hold where you look (Q still
  drops), and there is a stone to throw (`stone`, 0.3 kg of rock; `/give stone`). A stone let go over a drop is
  heard when gravity gets it there, so the time says the depth (a test holds it to two body-world ticks from six
  metres). Into open water it still knocks as on a floor; the splash waits for water you are in (docs/BACKLOG.md,
  Water). No sound is new or changed. The wire hash (b877c78a515d) and the door and cart fingerprints do not move.
- Energy and eating (docs/OPEN_WORLD.md 4.4): a body has food energy, a day's food when full, spent by being in
  the world and by moving on foot at measured rates. Above a quarter it changes nothing; below, the run shortens
  by the walkers' own stamina law and a spent body walks until it has its breath back. H says energy after health,
  and U on foot (or `/use`, `/eat`, `/drink`) eats or uses what you hold: beans and peas put back energy, a new
  bandage and first-aid kit give back health, rice says it needs cooking. `/health` says both for a text client;
  `/feed` (Dev) sets energy for testing. Nobody dies of hunger. `StatsUpdate` gains `Energy`, so the wire hash
  moves (add2c6add2fa to b877c78a515d) and the server and the Windows client deploy together. The door and cart
  fingerprints do not move. No sound is new or changed.
- The audio camera (docs/OPEN_WORLD.md 7.7, Cody's decisions 9 to 11): `=` raises a listening point apart from your
  body, and `=` again, `-` or Escape brings it home. W A S D and the arrows move it (a tap a metre, a hold a glide), Page
  Up and Page Down raise and lower it, J L K O turn it. Every sound for the ears is placed from it (a second listener
  pose in `ClientAudioSystem`, with `ListenerState.Away`; no second engine), your own feet, landings and carried things
  stay at the body and are heard from the camera. P (through glass: "through the window: ..."), Shift+P, comma, period,
  narration and C work from it. It stops at solids, closed doors, fences and glass, reaches 30 m, and only to places
  the body's eyes see through air or glass; the server holds `CameraPlace` (new wire message, union tag 51, appended) to
  the same rules with 0.6 m slack. It says where it is when it stops, and the ground below over an edge. A hit, a body
  moved more than 0.4 m, or a car coming at you brings it home with a cue; someone walking up is "someone beside you".
  The body's tick is the Player-category beacon tone (`SYNTH/beacon_player`). The wire hash moves from b877c78a515d to
  4ddc06f21422 (server and Windows client deploy together); the door fingerprint and every render are unchanged. Cost on
  the city: 0.010 ms a frame on average with a glide and every guard question asked (worst 7.6 ms, one cold frame), and 0.017 ms for the ground words at a stop, against a 0.2 ms frame budget.
- Moving air, steps 3 to 7 (docs/PHYSICS_BOUNDARY.md 18.20). The air bodies push is now read by the ear, the
  trees and the flames: a client builds the field from its own snapshot off the thread that places sounds, with
  shelter cast by eight rays upwind and cached per listener, and nothing goes on the wire. A bus passing at the
  kerb adds 2.6 dB at the ear, 0.3 dB to a roadside tree and 0.5 dB to a flame in the lab's measured renders.
  Behind a wall the weather's wind falls away to a calm. All of it is behind one lab lever, `LabLevers.MovingAir`,
  off by default (`OPENFPS_MOVING_AIR=1` turns it on), so nothing a player hears has changed yet.
- A leaf-litter layer, the first loose layer: dry broadleaf litter from tree cover, data per 8 m ground cell.
  It lifts between 0.7 and 2.0 m/s at 0.1 m by fragment weight (Yan et al. 2016), wet litter is held until it
  dries, and lifted litter is carried by the local air and set down; a kilometre of cover steps in 0.91 ms once
  a second. The server seeds it from each ground tile's land cover and steps it; a client seeds the same layer
  from the same tile data. Footsteps and tyres read its top layer behind the lever: a walk on leaves is 1.6 dB
  quieter than the same walk on the road in the lab render, and a tyre on litter reads the loose ground's surface
  until litter has one of its own. The litter's own rustle at the lift-and-land rate is measured but has no voice
  yet.

- A cart with something in it is heard loaded from its first push: "loaded" is among the game's cart loads
  (`CartTakes.GameLoads`), for each pushed thing with a wire basket (`CartTakes.LoadsOf`), which is only the shopping
  cart, the one container that is pushed. Its 18 takes (3 floors, 2 paces, 3 takes) are made with the rest of the
  cart cache before play, 76 s on eight cores here. Loaded, the walk is up to 3.5 dB louder above 4 kHz, the tin and
  the bottle, and within 2.5 dB below. The cart fingerprint moves from 44aa37215864 to 615dc05a020a because
  CartTakes.cs is one of its sources; the empty takes keep their seeds and solver, so they render as they did. The
  wire hash is unchanged.
- Your own feet go down 6 cm either side of your centre, 12 cm apart, a person's step width at a walk (Donelan et al.
  2001), where they were 15 cm either side (`StrideAccumulator.StepWidth`; Cody chose it by ear over 15 and 30 cm).
  At 15 cm each step swung about 2 dB above 2 kHz and 33 us between the ears; at 6 cm the swing is almost nothing.
- Heard and approved by Cody: the knob door's gentle shut with the hand holding the knob ("the new one sounds fine"),
  and the steel push bar's push as it stands (file 1; the faster hand is not taken).
- The towers' front doors already do what Cody asked of them: walked on a city server, Marlow Tower's front
  entrance opened from the lobby is "You push the bar and the front entrance swings open", with the bar's sound, and
  from the street "You unlock the front entrance with your key and pull it open", with no bar. A door already open,
  or still held open by its closer after someone else, opens with no bar at all, as it should.
- The six moving-air decisions (docs/PHYSICS_BOUNDARY.md 18.20) are taken as recommended.

## 2026-12-05
- The knob door's gentle shut holds the knob (Cody, 2026-12-05: "the knob gentle hand on latch sounds like 2 marbles
  clinking together"). The hand turns the knob to its stop as it brings the leaf in, so the bolt never rides the
  strike's lip; it sets the leaf on its stop at 0.034 m/s (`KnobDoor.HeldLanding`, the speed the lip used to leave it
  at), leans a moment, and lets the knob back over 0.2 s, the time it takes to turn it. The bolt slides into the
  keeper with one 42 N click a quarter of a second after the touch, where before it struck its stop eight times from
  1519 N in 17 ms. The gentle shut's LAFmax goes from 80.2 to 78.2 dB at a metre and its peak from 108.4 to 101.6.
  The normal, hard and slam shuts and the openings are unchanged (the RenderFingerprint row for the normal shut holds).
  The door fingerprint moves from 78280b9a66fa to f602fef7aaf8, so the gentle shuts' renders are made again; the
  wire hash (add2c6add2fa) is unchanged.
- A closer shuts behind you (Cody, 2026-12-05: "it waits like 5 seconds before shutting"). A steel, glass front or glass
  pull door's closer is held only while somebody is in its frame, 0.6 m either side of the leaf's plane
  (`DoorSystem.FrameDepthMetres`, a body's radius and an arm); once somebody has been through, it starts back as soon
  as they are out of it, where before it waited a second after a doorway a leaf's width deep was clear. A door opened
  and never gone through still waits 3 s; a leaf still stops at anyone in its sweep; powered doors keep their sensor's
  hold. The wire hash (baa199a66463) and the door fingerprint (78280b9a66fa) are unchanged. `--room-walk width=` puts
  your own feet a chosen width apart, and walks on the bank's floorboard steps (its wood set had been renamed).
- Moving air, the first slice (docs/PHYSICS_BOUNDARY.md 18.20, physics stage 5): the air field in the Physics project, fed by
  the server's vehicles and people running, read by nothing that makes sound. A mover pushes a pressure pulse ahead and beside
  it and drags a wake behind that decays as the measured `(H/d)^3/4` with `(H/d)^1/2` turbulence; the side gust is fitted to
  the measured pickup (2.0 m/s at 1.35 m when it passes at 14.8 m/s) and the weather's wind is added into the same `AirSample`.
  It is deterministic, seeded by the map id, with no clock and no stored history. A bus at 14 m/s 3 m away gives 3.0 m/s; the
  wake falls to 0.178 of its near value ten heights back, the measured figure. The feed costs 8.8 us a city tick (58.8 us worst)
  and a sample 6 to 10 us. Nothing heard, no reader, no stored stream touched. The wire hash moves from baa199a66463 to
  7620ce2d5ff7 because the Physics source is hashed whole and `AirField.cs` is new; nothing sent changed and the server and
  Windows client deploy together. The door fingerprint (78280b9a66fa) is unchanged.
- Taking one thing from among several, shop shelves, and the cart as a container (docs/OPEN_WORLD.md 4.7). G
  asks the server what is in reach: one thing is taken at once; several come back as a list most nearly in front
  first, each read as its name and where it is, at most eight, Enter or G taking the chosen one. A shop shelf is
  one body with stock data (products and counts) instead of one body per tin; a product names an item prefab and
  taking it makes that item and lowers the count, and dropping the same product while facing the shelf raises it.
  The generator stands a stock shelf by the shop's kind against the wall farthest from its entrance, after the
  carts so no old entity id moves: Magnolia 39,446 to 39,450 entities at four shops, Albany two at two shops, the
  city unchanged at 8,927. The cart is a 100-litre, 40-kilogram container; while its handle is held, taking puts
  the thing in it and a full cart refuses by mass or volume with the arithmetic. Letting go and G at the cart
  lists its contents; Shift+I reads them. A basket and a bag use the same container and are not placed. Contents
  ride as item entities marked contained, and their mass is the cart's load, carried in EntityDefinition.LoadKg,
  ready for the stored-take load key; until loaded takes are stored (`CartTakes.GameLoads`) a loaded cart is heard
  as the approved empty one rather than silent while its takes are solved. No sound sample is added and the cart
  fingerprint is unchanged. The wire hash moves from
  baa199a66463 to 0b1ebcc0060c; the door fingerprint is unchanged. Details in docs/OPEN_WORLD.md 4.7.
- Door leaves as hinged bodies (physics step 11, docs/PHYSICS_BOUNDARY.md 18.18 and 18.19), behind `OPENFPS_DOOR_BODIES=1`, off by default. A swinging leaf
  (knob, push-bar, glass push-bar, glass pull) is a Jolt box on a hinge while it moves; a closer is `DoorCloser`'s spring and valves (one home for the constants,
  read by the sound models too), a hand is a spring and damper toward its path, and the latch is the leaf reaching its stop with its measured edge speed. The knob
  door's shut is the nearest rendered shut to that speed in place of the dice. Items in the swing stop a leaf; a person in the doorway holds it. Standing leaves
  are not bodies. Closer from fully open latches at 4.67 s (law 4.50) at the model's 0.35 m/s; a moving leaf costs 0.16 ms a tick. Lever off, nothing changes. The wire hash
  moves from d848bb06f9e3 to baa199a66463 and the door fingerprint from 2d28dcef761d to 78280b9a66fa (no sample changes); the cart fingerprint stays.
  Renders in ~/openfps-listen/door-bodies/.
- The six other pushed things are in the game (docs/CONTACT_IN_TIME.md section 21): a hand truck, wheelie bin,
  flat-bed trolley, pram, luggage trolley and hospital bed, approved by ear, are prefabs you can `/spawn` (handtruck,
  bin, flatbed, pram, luggage, bed), take hold of, push and hear. 126 stored takes (7 builds), 115.4 MB, 192 s to
  render at 12 at a time. The generators place wheelie bins and prams by houses, a hand truck and a flat-bed trolley
  at each food shop's back and in the city's garage, and luggage trolleys in the city's terminal: Magnolia 182 bins, 15
  prams, 1 and 1; Albany 172 bins, 3 prams; the city 46 bins, 7 prams, 8 luggage, 1 and 1. No map has a hospital, so
  no bed is placed. No old entity id moved. The wire hash (d848bb06f9e3) and the door fingerprint (2d28dcef761d) are
  unchanged; the cart fingerprint moves from b7e456acabc5 to 44aa37215864. A map's load rests each pushed thing on the
  highest floor under its footprint (`MapManager.SettlePushed`); the generators' floors had been up to 13.5 cm off by houses.
- The server has a money ledger (docs/OPEN_WORLD.md section 4.6). Every movement is one transfer with two entries
  that sum to zero, written in one database transaction, so a failure changes nothing and no bug makes or loses
  money. Balances are the sum of entries; only the world's mint may go below zero, so issuing money shows there
  as a negative balance. Accounts have an owner and a kind as data, ready for a bank's account or a shop's till;
  each player gets a wallet on first need. `/wallet` says the balance in words, `/pay PLAYER AMOUNT` hands money
  to somebody within 3 metres, and an administrator's `/mint PLAYER AMOUNT [REASON]` issues new money, logged.
  Three tables live in the accounts' database, made by its existing start-up upgrade. The wire hash
  (d848bb06f9e3) and the door fingerprint (2d28dcef761d) are unchanged: nothing a player hears or the client sees
  is new.
- Vehicle bodies in the acoustic scene (physics step 10, docs/PHYSICS_BOUNDARY.md 18.15), off by default behind
  `LabLevers.VehicleShells`, on by default since Cody approved the renders (`OPENFPS_VEHICLE_SHELLS=0` turns it off). Each vehicle's shell is an instanced mesh moved with it and
  committed once a step by the worker; its own sources sit on the shell's outside; a cab ear hears the street through
  the shell at the closed-cabin loss; a car behind a bus is dulled by the body and by the Maekawa leak that stands
  for the diffraction Steam Audio lacks. `VehicleShadow` stays for far vehicles and as that leak; `CabinWalls` for
  calibration. With 40 vehicles a commit is 0.89 ms mean on the city, 0.49 ms on the speedway. Renders are in
  ~/openfps-listen/vehicle-shells/, approved by Cody (2026-12-05, "vehicle shells also sound good"); the lever is on by default from that approval. With it off no render changes; the wire hash and the door fingerprint do not change.
- People are eleven parts (docs/PHYSICS_BOUNDARY.md 18.16, physics step 9). The plan (masses, shapes, joints and their
  limits from de Leva, Dempster and Winter, scaled from height and mass) is data in OpenFPS.Physics; the joints are
  driven to the walk's pose; a hit puts its impulse on the part it lands on and the person jolts or, past a recovering
  step (Hof, Gazendam and Sinke), falls; a kill lets go and the body falls as one, and the sound is each part's first
  real contact through the drop law. It is behind a lever, off: `OPENFPS_BODY_FALLS=1` on the server; with it off the
  scripted `BodyFall` plays as before. Cost: a person made 0.07 ms, 50 fallen 5.7 ms a tick, 352 followers 6.7 ms.
  Near-player kinematic parts are designed, not wired. Wire hash, door fingerprint and cart fingerprint unchanged; no
  stored stream changed. Heard by Cody: see LISTEN_QUEUE.
- Edge warnings: on foot and walking, the client reads the ground a second ahead from the movement's own
  collision geometry. Ground more than half a metre down is said once, in the player's units ("Edge ahead,
  3 metre drop"); water says "Edge ahead, water below", and no ground within 50 metres says "Edge ahead, a long
  drop". Kerbs, steps, stairs and walkable slopes stay quiet, as does a drop behind a parapet or closed door. It
  clears after 3 m without an edge, speaks through the bumps' path, and `/edges on|off` switches it, on by
  default and saved. The ground query is in the client's core for the audio camera to reuse. No new sound.

## 2026-12-04
- Walkers have minds now: a shot sends the timid running and the brave to look (docs/LIVING_WORLD.md section 14,
  stage 3's first half). Every person has fixed traits, fear, anger, pain and fatigue that decay, and a memory of
  what they heard and saw; each tick the strongest drive acts, with hysteresis so nobody dithers. A threat sends
  the timid running along their own walk at a sprint, then a run, then a walk as the stamina goes; a doorway is
  where they hide when there is nowhere farther, and once clear they call for help, silently for now (no voice has
  recorded an emergency call), the call kept for the dispatch that comes later. Alex has a mind from his own data and runs for another of his
  places. Speech follows the mind: a frightened person shouts the near lines, a calm one asks what it was. The
  city's 352 minds cost 141.9 us a tick (0.40 us a person) warmed, and 790.9 us in a cooled first run. Neither the
  people store nor the spoken-lines replay moved a row (the replay's world sends no sound to the walkers), and
  neither was refreshed. The wire hash moves from 128956efc2fa to d848bb06f9e3 because `OpenFPS.World` is hashed
  and `CharacterData` gained five trait fields; nothing new is on the wire. The door fingerprint stays
  2d28dcef761d.
- You can hear a shopping cart (docs/CONTACT_IN_TIME.md section 20, step 5). A pushed cart plays stored takes of the
  CarrierSolver's output, placed live with occlusion and reverb: three takes of a walk and of a run on each of three
  floors (car park concrete, tile, paving flags, by the floor material's scattering), crossed by speed, faded out
  short when it stops, for the nearest four carts. 18 takes, 16.5 MB, 44 s to render 23 at a time
  (publish-windows.sh, with the ring's damping); the lab renders
  them with `--prerender-carts`, publish-windows.sh ships them and run-gtk-client.sh makes them. The cache has its
  own fingerprint over the cart model's sources, so a change to the model renders them again. The wire
  hash (128956efc2fa) and the door fingerprint (2d28dcef761d) are unchanged; the cart fingerprint is b7e456acabc5.
- Every pushed thing takes two damping laws from its parts and materials (docs/CONTACT_IN_TIME.md section 19). A
  panel fixed to a frame loses energy into it at its edges, and a tyre damps its bounce by its rubber's loss factor.
  This shortens the hand truck's 400 Hz nose-plate ring (9 to 19 dB lower) and the wheelie bin's 63 Hz hum (6 to 8
  dB lower on smooth floors), which Cody approved in folder 7. Following Cody's rule that how a thing sounds comes from
  its parts, not its kind, the same laws now apply to every build: the shopping cart is 0 to 3.5 dB quieter (5.7
  loaded on tile) with fewer knocks on rough floors, and the loaded flat-bed, luggage trolley and bed are 6 to 9 dB
  quieter. Cody approved folder 8 by ear. Wire hash and door fingerprint unchanged.
- A cart's wheel catches on a kerb (docs/CONTACT_IN_TIME.md section 18). A wheel meets a step at its edge and needs
  a push of W sqrt(2rh - h^2)/(r - h), so a 125 mm castor climbs a 2 to 3 cm sill and a 250 mm hand truck wheel 4 cm,
  and neither climbs a step as high as its radius. A cart pushed at a walk into 15 cm stops at it. Held by Pusher's
  200 N lean it tips nose-down about 14 degrees before it falls back. No sound or render changes.
- Shopping carts stand in the places (docs/CONTACT_IN_TIME.md section 17, step 6). The generators put a bay of 5
  carts by the entrance of a food shop (Magnolia's Dollar General), a shelter of 3 or 4 at a car park beside one, and
  4 in the city's parking garage, each box a solid of its own, nested and facing along its row. Albany has no food
  shop and gets none. A bay stands on a concrete apron, because the server grades its ground by a building and the
  survey was 19 cm higher there. E takes hold of one (step 4); nothing is heard of them yet
  (step 5). One stored stream moved, the spoken-lines replay `garage_drive`: the vehicle beacon's first hum went
  from tick 19 to tick 31, since its stagger follows the car's entity id and four more entities shifted it. The wire
  hash and the door fingerprint (2d28dcef761d) are unchanged; the city and Magnolia maps are regenerated.
- You can take hold of a shopping cart and push it (docs/CONTACT_IN_TIME.md section 16, step 4). E beside its handle
  takes hold and E again lets go; W pushes at a walk, S pulls it back, Shift runs with it, and A and D steer it as a
  car's keys do (Cody, 2026-12-04: "keep it consistent"), while J and L turn nothing. Your body walks behind the
  handle, a wall stops the cart and you with it, and a cart pulled out of reach is let go with a word. `/spawn cart`
  sets one down ahead of you. Its castors go to the client as a car's wheels do, each with its swivel, ready for
  step 5; the cart is silent in the game until then. Three things were found on the way: the arms fought a turn
  (each hand now moves with it), a cart pushed at a run pitched onto its nose (the hands now hold the handle's
  height), and the person stepped up onto the cart they held (a person now walks through what is in their hands).
  The lab's cart clips are approved (Cody: "they sound really good"), the wire's ring left for later; no render
  changes. The wire hash moves from 9636d7d8153e to 6ef78a1485b3, so the server and the Windows client deploy
  together; the door fingerprint stays 2d28dcef761d.
- Walkers hear through walls and doors now, not by name (docs/LIVING_WORLD.md section 14, stage 2). A sound is
  heard when the world's own paths carry it to a person's ear over 65 dB SPL, about 10 dB over a city street's own
  level (U.S. EPA, 1974); what they say follows from whether it is a loud short knock (a shot) or a loud lasting
  sound (a horn), never from its synth key or label. The nearest three that heard a crack, or the nearest one that
  heard a lasting sound, speak, and only where a player is near as before. The sound library gains `Hearing`,
  `SourceLevel`, `Heard` and `Sight`, and the server keeps one hearing per map from its own solids, rooms, openings
  and doors, remade in the background when one moves. On the city 30 ears and one sound cost 3.4 ms at once and
  0.64 ms when spread four ears a tick, against 4 us for the old distance check. The people store and the
  spoken-lines replay did not move a row (neither sends world sounds to the walkers' reactions) and were not
  refreshed. The wire hash moves from 8284c768d4ba to 52d1c7299c71 (on top of the cart as a body), so the server
  and the Windows client deploy together; the door fingerprint stays 2d28dcef761d.
- A pushed thing is a body in the physics now (docs/CONTACT_IN_TIME.md section 15, step 3). The cart's frame is a
  box in the world that meets walls and people as everything else does; it stands on its wheels, which roll with
  their tread's resistance, its castors trail, its fixed wheels hold sideways, and two hands steer it by twisting
  the handle. Pushed straight it goes straight, it turns about its fixed axle, it rolls down a ramp and stops at a
  wall, and let go it rolls to a stop. Nothing in the game makes one yet; taking hold of it is step 4. The binding's
  point velocity was wrong and is worked out by hand. The wire hash moves from 301607c2b810 to 8284c768d4ba (all of
  OpenFPS.Physics is in it); the door fingerprint stays 2d28dcef761d. The cart's sound is unchanged.
- The cart's castors turn, its frame twists, and six more pushed things are in the lab (docs/CONTACT_IN_TIME.md
  section 14; Cody, 2026-12-04, on the turning castors: "sounds great"). A swivelling castor trails its kingpin, its
  tyre grips the floor as a brush, and it wobbles and knocks in its race over rough floors. At a run the first
  castors flew round hundreds of degrees, because a rigid frame lifted one wheel off the paving; the frame now
  twists as a cart's chassis does, and they flutter 30 to 50 degrees. A hand truck, a wheelie bin, a flat-bed
  trolley, a pram, a luggage trolley and a hospital bed are parts lists from estimates: things on one axle are held
  up by the hand, and plates fixed to a frame (a nose plate, a bin's walls, a deck) are shaken by it. Lab and
  `OpenFPS.Sound/Core` only; the cart's renders moved by a dB or less at a walk. The wire hash (301607c2b810) and
  the door fingerprint (2d28dcef761d) are unchanged.
- Every street vehicle's driver is a person in its controlling seat (docs/LIVING_WORLD.md section 14,
  stage 1). Nothing a player hears changes: the voice, words and place of every yell are the same, the wire
  hash stays 301607c2b810 and the door fingerprint 2d28dcef761d. Underneath, the voice name has left the
  vehicle: a body with a walker's health sits in the driver's seat, the seat carries it with the car, a car
  whose driver's seat is empty is not driven, and removing a car removes its driver. Drivers are people to
  the people's laws but not walkers until stage 3. The people store's id columns moved by the 37 new people
  (`door-events.tsv.gz`, `speech-square.tsv.gz`) and was refreshed for them; the city traffic tick measured
  402.8 us before and 387.7 to 413.1 us after.
- The shopping cart in the lab is wire now, not a drum (docs/CONTACT_IN_TIME.md section 13; Cody, 2026-12-04: "too
  deep ... just the clattering of the metal really"). Against six recordings of carts pushed outdoors, the cart had
  ten times too little above 5 kHz and too much under 500 Hz. A wire radiates as a line, not a ball, so the basket,
  the chassis and the panels lose their bass by physics; the back gate, the child seat's flap and the bottom tray hang
  loose and knock on their seats as the cart bumps and surges against the hand; a full bottle or tin rings as a
  filled one, a clunk rather than a bell. Lab and `OpenFPS.Sound/Core` only: nothing the game plays changed; the wire
  hash (301607c2b810) and the door fingerprint (2d28dcef761d) are unchanged.
- A canopy is a roof and every entrance is one of Alex's places (docs/SPECIAL_CASES_AUDIT.md, "Canopies and
  every entrance"). What a player hears said differently: a person on a bus shelter's canopy, a station
  canopy or a raised yard is now "on a roof" where the top shelters a floor below it, and a wall's top, a
  cliff edge or a suspended ceiling still is not; Alex waits outside back doors and openings as well as the
  front ones, so his day has many more places (city 15 to 150, Albany 13 to 1,512, Magnolia 7 to 831, all
  named by the door or the room it leads into). A kind of place now draws him as a whole, its weight
  shared among its places, so 141 doorways do not pull him out of the lobbies at night (the stored hour still
  goes between the lobbies and the bus stops). The acoustics are untouched: a canopy is shelter, not an
  enclosure. The top counts: city 94 roofs to 99, Albany 1,377 unchanged, Magnolia 1,029 to 1,030. Neither the
  wire hash (301607c2b810) nor the door fingerprint (2d28dcef761d) moves.
- A shopping cart in the lab (docs/CONTACT_IN_TIME.md section 12; Cody, 2026-12-04: "shopping carts and related
  first"). `CarrierSolver` stands one body on several wheels, each a rolling contact over its own line of the floor,
  with what rides in the basket resting on the wire; `AudioLab --cart` pushes Wanzl's ELT7/130 at a walk over a
  trowelled shop floor, a broomed car park, porcelain tiles and paving flags, empty and with a tin and a bottle. Empty
  it reads 53 dB at a metre on the shop floor and 76 to 81 on the jointed and rough ones, where the swivels knock;
  loaded, the rattle adds 2 to 10 dB. On Edwards et al.'s slab its floor brackets their measured trolley by tread:
  rubber 10 dB under, hard plastic 9 over, their wheel's modulus between. Floors gain joints (`FloorJoints`: a
  pitch, a joint's width and depth, and the lippage between neighbours). Nothing the game plays changed; the wire hash and the door fingerprint are unchanged.

- A door's sound now dies away before its render ends (docs/LISTEN_QUEUE.md; Cody, 2026-12-03: yes). Each door
  model's render used to stop at a fixed time after its script's last event, so a voice ended while the frame or
  the leaf still rang: 125 of the 130 knob door renders, 15 of the 28 glass door renders and 5 of the 6 push bar
  closes ended less than 60 dB under their peak, the worst 17 dB. One rule in DoorPhysics now runs every model on,
  step by step as it ran, until the last 60 ms of what is heard (after the 20 kHz low-pass) is 60 dB under the
  heard peak, or 10 s past the script, which it says in the render's report; the longest run-on was 4.0 s, a knob
  door close. The samples the script made are kept to the bit; the 220 renders of the city and the two places were
  compared against the old cache. Knob door renders are about twice as long, glass doors and push bar closes a
  quarter longer; the patio, automatic, lock and car window renders already ended 87 dB or more under and are
  unchanged. In all, 228 s of door renders become 336 s and the cache 45 MB to 63. The door fingerprint
  2d28dcef761d becomes 2d28dcef761d, so every door render is made again once; the door models are in the wire hash,
  301607c2b810 to 0e298da5d0e0, so the server and the Windows client go out together, as they had to already.

- The sound library's last process-wide switches are values a host or a lab run passes in: the geometric acoustics'
  traces and A/Bs (`AcousticsLevers`), the geometry's triangle and incremental switches (host-owned now, and
  `TriangleGeometry` is gone), `PerfProbe`'s profiling switch (set by each host from OPENFPS_PROFILE), and a tree's
  number of heard places (`WideSources.TreePlaces`, from OPENFPS_WIDE_TREE_PLACES). Defaults are what they were, so
  nothing a player hears changes. Geometry and Acoustics are in the wire hash, which moves from the door run-on's
  0e298da5d0e0 to 301607c2b810 (5bfc08e3eed0 on its own, before the door run-on), so the server and the Windows
  client deploy together; the door fingerprint stays 2d28dcef761d. The boundary's statics fall from 375 to 368, the
  library's environment reads from 44 to 40, and docs/SOUND_LIBRARY_BOUNDARY.md 19.14 has the checks.
## 2026-12-03
- A contact solved in time comes down to a measured level (docs/CONTACT_IN_TIME.md section 10), in the lab only.
  A slab's finish is now part of its build: indoor slabs are trowelled to about 5 um, outdoor ones broomed at the
  table's 0.5 mm, so the material table is unchanged. A thing feels its own face as well as the floor's; its ring
  goes into the floor it rests on as a dropped thing's does; and a fault is fixed that gave each slab and deck a
  quarter of its weight in every mode. Edwards et al.'s test trolley, rolled in the lab on their slab, reads Ln
  72.9 dB against their measured 70. The rolls on concrete are 18 to 23 dB quieter, carpet 11 to 14. Nothing the
  game plays changed. The wire hash stays 301607c2b810 and the door fingerprint 2d28dcef761d.
  Cody heard the lab renders the same day: "sounds good over all."
- A driven car stands on its suspension (docs/VEHICLE_PARTS.md stage 2). Each wheel has a spring, a damper
  (rebound twice bump), a bump stop, the tyre's own spring and the wheel's mass; the body heaves, pitches and rolls
  on them, and leaves the ground when the tyres stop pushing. Ride frequencies, damping, travel, tyre rates and roll
  gradients are by kind from open sources: cars 1.2 and 1.35 Hz, sports cars 1.5 and 1.65, pickups 1.45 and 1.6,
  trucks and buses on leaves or air at 1.5 or 1.0, the racers 1.8 and 3.5. The tyres' loads come from the springs,
  so a light wheel grips less and a wheel in the air not at all. What a player notices: the nose dips under braking
  and squats under power, the car rolls in a corner, a kerb or step taken fast throws it, and the tyre squeal
  follows each wheel's load as it bounces. Traffic is unchanged. The wire carries each wheel's travel and its speed
  for stage 3. Wire hash 02bbdd38a4ff to 301607c2b810: the server and the Windows client go out together. The door
  fingerprint stays 2d28dcef761d.
- The mower's torque, measured: the push mower's 163 cc single is not over. With the heat scale at 1.00 its
  torque comes from the physics, and at 2,500 rpm it makes 10.4 N m, Honda's GX160 figure for the same bore and
  stroke (10.3). The GXV160's lower 9.6 is its 8.0 to 1 compression and its vertical-shaft intake and exhaust. The
  compression ratio is now Honda's 8.0 (it was 8.5, unsourced); a 15 mm throttle bore made no difference, the
  manifold staying at 99.9 kPa wide open. Thick grass still slows the push mower 72 rpm where its held test asks
  150, a figure that was the old model's own reading; at that load the governor opens about half way, where the
  single already gives 87 per cent of its torque. The lab's load sweep has a `scan` mode printing torque against
  throttle. The test stays held with the measured reason (docs/YARD_MACHINES.md). The wire hash and the door
  fingerprint do not change.
- The packed core, the engine bay and the open end's Strouhal law are on in the game (Cody, 2026-12-03, on the
  side-on launches: "everything in there sounds great in the side profile"; docs/EXHAUST_CARDS.md sections 34 to 37).
  A packed can is a lined duct that takes the top progressively, the engine sits in a bay that holds the clatter's
  top in and lets its body through, and the open end loses the flow's share of the reflection by frequency. What a
  player hears: an engine under a hood, the clatter held and the exhaust over it; the slip-on V-twin's cans 9 to 10
  dB softer at cruise; the bus's clatter 6 to 9 dB down above 500 Hz. In the lab LAB_PACKED=0, LAB_BAY=0 and
  LAB_ENDST=0 turn each off. Declared levels measured again on the live voice: the slip-on V-twin 120, the sport
  four 101, the boxer 99 and the school bus 94. The aeroplane's flat-four had a packed can no source named, and the
  packed law made its disc plane quieter than below it; it is now a steel can with one 0.3 m chamber (QAA's Cessna
  172 mufflers are baffled or plain, never named as packed). The idle loudness test checks the lift both ways, the
  law's unweighted and the ear model's larger lift on a bass idle. Made again: the city fleet's table, the idle octave
  card (125 Hz 3.9 to 6.5 dB nearer on all four, the V6's 63 Hz 2.8 further), the carburettor's stored crank and the
  muscle car's render fingerprint. Wire hash 90a368f9ade6 to 02bbdd38a4ff: the server and the Windows client go out
  together. The door fingerprint stays 2d28dcef761d. Heard in the city the same day, with the turbine and muffler
  laws below: "sounds great in game now......plane sounds ok too."
- The turbine's measured pass and the muffler's loss law are on in the game (Cody, 2026-12-03: "The car and truck
  exhausts sound good"). A muffler's partition is now a resistance to the flow through it, rising with the flow, and
  the packing takes only above its corner, so a can no longer damps the still pressure at idle; a turbine passes
  about 1.5 dB below its housing's corner instead of halving every low wave. What a player hears: the city's cars and
  trucks have their low exhaust back, the diesel's idle is a knock with body under it, the diesel lands at its
  published 73 to 75 dB(A) at 2,925 rpm only with both laws, and the turbo petrols and the W16 are 4 to 10 dB louder.
  The declared levels were measured again with `--voice-levels`: i4_sport 123, i4_turbo 116, school_bus_na 99, w16
  119, vtwin_stock 105 and i4_midsize 94.5 (fa28b4ab), and on this branch the straight-six saloon 119 (the bench's
  99.9th percentile was 2.4 dB over full scale) and the Flowmaster pickup 117 (117.0 on the live voice at full
  throttle, 68% of redline). The mowers were re-declared from their EU labels: the push mower 98 dB and the riding
  mower 101 dB unweighted at a metre, their A-weighted levels 88.6 and 92.3 against the labels' 96 and 100 dB(A)
  sound power, 88 and 92 at a metre over hard ground (AL-KO 475 SP/GL 46; Masport TTM102RH). The city fleet's
  approved table is made again (every vehicle moved; the pickup and the V-twins 6 to 15 dB in the low band), the
  idle octave card with it (most low bands nearer the Volpe fleet, the pickup's 63, 250, 2k and 4k further), along
  with the carburettor's stored crank (only the two laws move it) and the muscle car's render fingerprint. Wire hash
  c0e139665e54 to 7b526fbe1119 with fa28b4ab and to 90a368f9ade6 here, as the declared levels live in the hashed
  Sound sources: the server and the Windows client go out together. The door fingerprint stays 2d28dcef761d.

## 2026-12-02
- City engines no longer stall at a stop (Cody, 2026-12-02: "some are stalling when I'm staying on the street").
  Wall heat left the idle with little torque to spare and none of its own damping. The idle governor's integral
  wound its air shut through an overshoot and kept winding with the valve already shut, so each dip met a closed
  valve and went deeper; it now stops where the valve is pinned. Away from idle, more than a tenth either side, the
  governor's rate term is doubled on spark engines with a computer to supply the damping wall heat takes; within a
  tenth, and on diesels, carburettors and race cams, it keeps the old gain, so the settled idles and their cards are
  where they were. The virtual driver lets the clutch in from the floor out of neutral, eases the bite as the revs sag
  under idle, and goes to the brake when asked to stop however gently it is slowing (a Cummins truck had held 5 %
  throttle on a slipping clutch for eight seconds). CityStopAndGoTests drives the whole city fleet through a street's
  stops, lights and creeps and holds it to under half a second below 60 per cent of its warm idle and never below 45
  per cent. Without the governor's change the sport four, the six, the V6 and the police car still died there (0 rpm,
  9.8 s, 5.3 s, 3.8 s and 1.6 s under); with it none spends any time under, and the lowest is the police car's 418
  against 682 as the throttle comes on after a stop. The test first measured idle at the start's fast idle, 928 rpm
  on the police car, and read a fifth's ordinary sag from its warm 680 as a stall. The pickup's dilution test now
  averages two seconds instead of one cycle: the steadier idle (565 to 704 rpm, from 380 to 815) put the single
  cycle at 39.9 per cent against a two-second mean of 40.5. The muscle car's render fingerprint is made again; its
  envelope moves 0.06 dB on average and 0.66 dB at most, in the bench's opening idle.
- The W16 runs its four turbos as the real engine does: one per bank below 3,800 rpm, all four above (Bugatti's
  Chiron release and evo's review). A flap shuts the second turbine of each bank; it takes 0.2 s to swing and opens 5
  per cent sooner than it shuts, so a speed on the line does not chatter it. With the flaps shut each bank's gas goes
  through its one turbine, and the shut branch answers its pulses as a closed end. Its four tailpipes now sit two to
  a side by bank, where both lead turbines were on the left before. Measured from the kerb at 3 m: 0.5 to 2.5 dB
  quieter at idle and up to 3,800 rpm, where each bank breathes through one turbine, and the same as before above
  it; with the flaps held open the files match the old engine within 0.5 dB. No other engine is sequential. The
  wire hash moves 430dfc891119 to c0e139665e54 (the server and the Windows client go out together); the door
  fingerprint stays 2d28dcef761d.
- The levels default to 0.8 (Cody, 2026-12-02: "yes 0.8 sounds good, this should probably be the default"): a loud
  car beside you is 80 per cent of its real difference louder than an everyday sound, not 45. The mix's anchors
  (the pivot, the ceiling, the overload point and the server's audible ranges) stay at the shipped 0.45 as
  `Loudness.ShippedCompression`, so the server's ranges and the lab's renders do not move; only what the player
  hears does. A settings file saved at the old default follows the new one; a level the player chose stays
  (`LevelCompressionDefault` records the default it was saved under). Wire hash 430dfc891119.
- The contact level's first pass stopped at the material table (docs/CONTACT_IN_TIME.md section 9, lab only). The
  brackets put the rolled cases' level in the floor profile's amplitude: scaling it by 0.1 drops the pipe on
  concrete 15.9 dB, and holding it to the measured contact-scale roughness brings it to 78.6 dB against a measured
  trolley's about 70 dB Ln (66 dB free-field at a metre); the contact's stiffness, damping, force cap and roll-off
  move it 0 to 7 dB, and the modes' support loss, a real missing law, lowers it 12.3 dB but not to the source. The
  measured polished concrete relative profile is +/-0.05 mm over a 20 mm cutoff, where the material table says
  0.5 mm Ra at 25 mm; that is the material question the handoff says to report rather than change. No code, no test,
  no render, no stream; the wire hash stays cb5d52b54ec8 and the door fingerprint 2d28dcef761d.
- Wall heat is on in the game (Cody, 2026-12-02: "I like the heat rule you added"). The cylinder walls take heat at
  Woschni's rate, 10 to 35 per cent of the fuel, and the heat scale keeps full load where it was. What it exposed:
  the idle governor wound its air shut through a start flare, so a 1.6 fell to 261 rpm and the starter cranked it
  again; the first flare after a start now arms the dashpot a blip's lift had. The fuel cut's restore speed rises
  with how fast the speed falls (two cycles of lead), so a free-falling start flare no longer cuts fuel. The city
  fleet's small diesel and step van cruise at about 1,950 rpm instead of 1,550 (Cody: "2k rpm sounds fine"); the
  idle octave card's 63 to 250 Hz came 2 to 4 dB nearer the Volpe fleet and 8 kHz fell about 1 dB on three cars.
  Held with reasons: the push mower's thick-grass slowing (73 rpm against 150), the pickup's controller mean (573
  against 575, LAB_IDLECTL off), the hatchback's front over behind (5.5 dB against NHTSA's 6), and the gas-exchange
  heat lever's test now runs on wall heat off (with it on the v6's idle residual is already 36 per cent). The muscle
  car's render fingerprint is made again. Wire hash 4bdfba6f59ec and door fingerprint 2d28dcef761d do not change.
- A floor under a contact is built as floors are built (docs/CONTACT_IN_TIME.md stage 2, lab only): a timber deck
  is a plate over 38 x 235 mm joists at 400 mm on a 4.2 m span, a slab is 120 mm on the ground or 200 mm suspended,
  and what is under it decides how it loses. The lab's `--contact` now has twenty-three cases; the board floor's
  fundamental is 16.0 Hz and its board bays 197.4 Hz, the dragged block's floor share is 19.1 dB on the boards
  against 5.2 dB on the slab, and the slab's share is 5.9 dB under stage 1's plate (the test's same-lane figure is
  5.0 dB). The floor's own longest ring is 3.33 s on the boards, 0.43 s on the suspended slab and 0.01 s on the
  ground. Stage 1's figures move where their floor is now built: wood dragged/rolled 1.6 to 8.9 dB down, concrete
  dragged 1.0 to 5.0 dB down, concrete rolled 0.8 to 1.5 dB up, and the carpet cases 0.8 to 8.1 dB up because the
  solver now settles each mode at its load before the drag. Cost's most expensive case is 8.1 s for five seconds of
  sound against 3.5 s for four before, the floor's 24 modes against stage 1's 12. Nothing in the game calls it; the
  floor's modes radiate by ItemModes' own laws, made public for it, so the wire hash moves 4bdfba6f59ec to
  cb5d52b54ec8 (the server and the Windows client go out together); the door fingerprint stays 2d28dcef761d.
- The freight's EMD 645 holds its notch. Its idle governor hunted: notch 0 swung 291 to 342 rpm every 0.4 s, fuel shut
  for part of each swing, and the test's quarter-second means beat against it into what looked like a 12 s wander.
  The governor is set as a fitter sets a Woodward, by opening it until the engine hunts and closing it again: the
  EMD hunts from a gain of 8.5 (8 holds within 2 %), and it now has 4, half that edge, the textbook 6 dB gain margin.
  Notch 0 holds 314 to 316 rpm, notch 1 399 to 401, and every notch from cold is within 4 % of its speed
  (`RailAndSignalTests`, no longer held). From notch 3 up the engine was steady already; it now sits 0.2 to 1 %
  over the notch's speed and swings 2 to 3 % at full load instead of 1 to 1.5 %. The GE in the Amtrak holds within
  0.5 % at its gain of 9 and is unchanged, as are the road diesels, whose 7 to 18 % at idle is firing ripple on a
  small flywheel, not a hunt (their fuel never shuts). Only the freight's sound changes, at low notches: a steady
  beat where there was a swing. The wire hash and the door fingerprint do not change.
- The carburettor stays off in the game: its own driver cannot pull a carburetted car away. The set now follows
  Holley's screws and GM's lean drop (1/8 turn at a time from 1-1/2 turns out, highest idle vacuum, a lean step given
  back at a 50 rpm fall, then the speed screw) and is made once on a bench where a voice is built (`VoiceBuilds`,
  marked `PlacementThread.Heavy`), 15 s for the big cam and 30 s for the Charger, so a voice starts on it and no screw
  turns while a player listens. With the breakup rule on the bench sets the big cam 1/8 turn in at 900 rpm (mix 1.16)
  and the Charger 7/8 turn in at 759 (1.09), both within 2 % of the idle. The catch: driven cold through the game's
  `VirtualDriver` both start and idle on the set, then both fall at the pull-away to 46 to 360 rpm and 2 km/h. The
  driver takes the pedal to 0.9 while the clutch drags the engine to 150 rpm; at that speed the manifold is at
  101 kPa, the idle circuit and the main jet give nothing, and the pump's shot is all liquid on the walls (breakup),
  reaching the cylinders at phi 5 to 9 and then drying. With the breakup off the same drive pulls away, so the fix
  would be the pump, the film's law or the driver, all outside the task; `HANDOFF-carb-on.md` says report and stop
  before switching on, and that is what this does. CARB, SCREW and BREAKUP stay off; the ten liked levers are
  unchanged. The one hash remade is `TheLeverOffKeepsTheOldCrank`'s (`0766C390...`, the ten levers and engine work on
  the branch). Lab renders, levers on and the game's defaults, are in `~/.cache/openfps-build/carb-on/renders`; the
  wire hash and the door fingerprint do not change, and no stored stream or render fingerprint moves.
- The mower engines' cards are Honda's published torque. The 163 cc single was 7.4 N m at 2,600 rpm and the 494 cc
  twin 27 at 2,800, neither sourced; they are now 9.6 at 2,500 (the GXV160, SAE J1349 net) and 32 at 2,500 (the
  GCV530's 34.3 for 530 cc, by displacement). The card sizes the blade's and the grass's load, so both mowers now load
  their engines 30 and 19 % harder, and the push mower works harder moving than standing again
  (`MachineVoiceTests`). With the liked levers the engines still make more than the card (the single 11.8 to 13.0 at
  full throttle, the twin 39.3), so two mower tests stay held (todo.md). The lab's ledger takes an engine preset by
  name, and `--yard` prints the governor's throttle a second at a time. The mowers' sound changes with their load:
  the push mower governs on about a fifth of its throttle walking, and the tractor's throttle reads anywhere from 9 to
  62 % a second apart, which wants hearing. The wire hash and the door fingerprint do not change.
- A car placed at speed cruises there. When a voice starts for a car already moving, `PlaceAtSpeed` set the virtual
  driver's target with no history, so its first reading took the jump from nought as 56 m/s² wanted: the pedal went to
  the floor for half a second to a second and a half, the car overshot by about a metre a second, and then coasted two
  seconds on a shut throttle back down. `VirtualDriver.Place` sets the target with no step in it. An i4 placed at
  50 km/h now holds 0.06 to 0.12 of its throttle and 13.9 to 14.0 m/s from the first block; before, 1.00 then 0.00 and
  13.9 to 15.0. Three tests had been written against the floor-and-coast and are restated: the borrowed-voice Doppler
  period is measured against the source stream's own strongest period (a V8 cruising on 0.17 of its throttle has the
  pipe's resonance, 367 samples, stronger than its crank revolution, 493); the wet road's "below 1 kHz" is four poles,
  not one (the one-pole shelf let the wet hiss through as +2.0 dB of bottom, the band itself +1.0); and the closed
  cabin at 25 m/s reads 74 dB with the engine under load (68 coasting), so windows down are 5.7 dB louder unweighted
  and 15.6 dB louder above 2 kHz. Every car's sound changes for the first seconds after its voice starts. The wire
  hash and the door fingerprint do not change.
- The ten engine levers Cody heard and liked are on in the game (Cody, 2026-12-01: "all of the switches I've liked
  can be turned on"): BALANCE, FRICTION, HEAT, DYNO, FLAME, TURBULENT, SPARK, ACCESSORIES, FUELCUT and STARTER are the
  `LabLevers` defaults, and the lab's `LAB_X=0` leaves one out. CARB and SCREW stay off until the Charger's flood is
  fixed. Three things had to change for every engine to start, idle and stop with them on:
  - A diesel's fuel follows the pedal with no floor. The floor was a share of the trapped air, so idle boost raised it,
    and the compound twin with the friction from its parts ran away to 1,700 rpm.
  - The rings leak: 0.36 mm2, a healthy engine on a leakdown tester (5 %), choked to the crankcase. Without it a
    stopped engine kept its last compression for ever, and the diesel truck switched off and on stood against 29 bar
    before top dead centre and never turned over.
  - The heat scale is fitted on the spark law, before the dyno's map, in the constructor and in the lever setter alike.
  The dyno's map is built with the engine, in VoiceBuilds off the placement thread: about 290 ms the first time each
  engine is built (44 engines, 8.7 s in all), cached per part set after that. Declared levels measured again with
  `--voice-levels`: the mild V8 112 to 116.5 dB, the diesel pickup 103 to 99.5. The i4_midsize no longer hunts at idle
  (700 to 790 rpm); the pickup V8 still does (about 490 to 740). The idle octave ratchet was remade. Small air-cooled
  engines come out 28 to 66 % over their published torque (the mower's single 12.3 N m against 7.4), so the mower's
  governor surges 2,800 to 2,986 rpm and thick grass hardly slows it; the freight's EMD 645 wanders about notch 0 with
  a 12 s period, as it did with the levers off. Four tests are held for these, the next item. The city fleet's
  approved table moved up to 3 dB (the step van's top up 3.0, the boxer's bottom down 2.7, the diesel truck 7 % higher
  in its revs) and waits on Cody's ear. A compound turbo's spool is measured from its lowest after the pedal goes
  down: the clutch taking up pulls the revs and the shaft under idle first. With the levers' friction a car lifting off
  out of gear stalled and flared (the i4_midsize 1,540 to 186 rpm, then 2,180): the idle governor's integral decayed to
  a shut valve while driving. It now goes back to the idle position learned at a settled idle, and a dashpot holds it
  there for up to 5 s while the revs come down, as an engine computer does; every city car now dips no lower than 0.81
  of its idle and rises no higher than 1.29 after reaching it (EngineSynthTests). A carburettor, which has no computer,
  and the lab's idle controller keep the old decay to the bit. The economy car at 50 km/h is 2.7 dB under its CNOSSOS
  card: 0.45 dB of that came with the placed driver, which no longer floors it to catch up, and 0.35 with the levers
  and the rings' blow-by together. The engine render fingerprint
  (engine.v8_muscle) was made again. Every engine's render can change. Renders, before and after, in
  ~/openfps-listen/levers-on. The wire hash and the door fingerprint do not change.

## 2026-12-01
- Where a carburettor's fuel goes, lab only (`LabLevers.FuelBreakup`, LAB_BREAKUP; docs/STARTERS_AND_FUEL.md
  section 3). Each circuit's fuel is spray only where the air at its outlet breaks it up by the gas Weber number:
  none below the breakup onset (We 13, Hinze; Reitz and Lin and Reitz), all above Reitz's atomization boundary
  (40.3), a linear blend between (estimate, since 40.3 is disputed). The pump's jet meets the venturi's 7 m/s air at
  cranking (We 0.5) and is all liquid, so it joins the 0.269 s wall film: the big cam catches at 0.70 s on a 0.40 g
  film, idles 892 rpm (836 to 912) at 1.22 before the screw set, and its fourth lean turn still stalls it; a held
  key's restart sets the speed screw at 772 rpm (712 to 830), 1.13. The Charger catches at 0.70 s on 0.37 g, sets
  after 8 turns at 756 rpm (720 to 792), 1.14. With the lever off every step is bit for bit 1d3bbe08's (a SHA-256
  test). The first tip-in is lean then rich (the big cam 1.23 to 0.90 to 2.39) where the spray-only path was rich at
  once; the driver's rapid rev hold still floods the Charger's later blips. Renders in
  ~/.cache/openfps-build/carb-pump/renders. The wire hash 6697bea49384 and the door fingerprint 2d28dcef761d do not
  change. Not ready to switch on.
- Scrape and roll, lab only (physics stage 4 step 8, docs/PHYSICS_BOUNDARY.md 18.14). `ContactNoise` hears a lasting
  contact from the two surfaces' roughness: sliding puts a measured share of the friction power into vibration (Le Bot
  et al. 2011, Ben Abdelounis et al. 2010), in shocks lengthened for a softer pair as a Hertz contact's are; rolling
  follows the floor's self-affine profile through the contact's spring (Thompson, Persson), never pulling harder than
  the weight. Both drive the item's modes, the floor as a plate and, rolling, the whole item. A porous floor is a
  covering over the plate beneath it, and an item's mobility is never less than its wall's. `ContactNoiseVoice` plays
  it, a mode ringing at its own width once the rubbing stops. `--scrape-roll` renders 31 files at game level: a block,
  a box and a bar shoved and dragged, a bottle, a pipe and a drum rolled, on wood, concrete and carpet on concrete.
  Nothing in the game calls it yet; the wire hash and the door fingerprint do not move.
- A tyre past its limit on a dry road keeps squealing. The axle voices (the bench's, and the game's when the wheels do
  not squeal for themselves) slid with no surface, so every slide past a demand of 1.02 turned to the skid's dark noise
  as on gravel: Cody heard it as bursts of white noise as the Charger pulled away with its wheels spinning.
  `VehicleSynth.Tyre` takes the surface's stick-slip as `WheelSqueal` does (`RoadSurfaces.StickSlipOf` times
  `RoadWaterLaw.SquealFactor`), the game's axle path the least over its wheels, the bench dry asphalt. Measured on a
  1.6 demand at 15 m/s: the note band 26.6 dB over 100-500 Hz on asphalt, -2.9 dB on gravel. In the Charger's launch
  the 3-8 kHz band fell from -25.7 to -31.6 dB and the squeal rose from -21.2 to -17.5 dB; nothing before the
  pull-away changed. The wire hash and the door fingerprint do not change.
- The carburettor's idle set as a mechanic sets it, lab only (`LabLevers.IdleScrew`, LAB_SCREW;
  docs/STARTERS_AND_FUEL.md section 2). On the running engine, after a warm-up hold, the mixture screw goes 5 % leaner
  a turn at a time while the idle keeps gaining (Holley's lean best idle, the idle controller's air at the idle speed
  as the gauge). Then the speed screw is read again on the best mixture, the power valve placed at half the measured
  vacuum, and nothing touches the idle air after that. On stage 5b's levers the big cam idles at 869 rpm (828 to 909)
  at a mixture of 1.10, the Charger at 754 (711 to 792) at 1.30. Locked on the best reading's own air, the big cam ran
  down and stalled in 2 s; set to a fixed 1.05 it stalled too. A set is kept per part set and levers, since it takes
  15 to 40 s of running. Renders in ~/openfps-listen/carb-idle. The wire hash and the door fingerprint do not change.
- The engine as a tune, stage 5, third round: the plant-based idle controller behind `LAB_IDLECTL`, off in the game
  (docs/ENGINE_TUNE.md "Stage 5, third round", docs/EXHAUST_CARDS.md section 31; delegated to DeepSeek). The idle gets
  the air a known load needs from the engine's own friction air, a slow air loop whose gains come from inertia,
  manifold fill and the friction slope, and a fast spark loop holding a reserve below MBT found from the engine's own
  closed cycle. No preset gain is used. The mean is within 11 rpm on every stock preset and the air steadies; the
  all-off i4_midsize, the all-on pickup and the i6 improve, but the 25 rpm raw band remains on the v6 and pickup, the
  v6's 20 per cent A/C dip grows from 48 to 102 rpm (its recovery from 3.1 to 0.8 s), and the smooth all-on v8 and
  boxer add about a point of COV. The big cam's over-60 per cent burnt gas keeps the old governor and lopes. 18 new
  tests, 72 lab renders; the wire hash 6697bea49384 and door fingerprint 2d28dcef761d do not change. Not ready to
  switch on.
- Starters, batteries and carburettors as parts, lab only (docs/STARTERS_AND_FUEL.md). `LabLevers.Starter` (LAB_STARTER):
  each engine's starter is a DC motor fitted to its two bench tests (series, magnet or compound field; direct, offset or
  planetary drive) on a battery whose resistance comes from its cold-cranking rating, so the cranking speed, current and
  sag come out of the circuit; the solenoid lands the pinion 20 ms before its contacts close; a driver on a key lets go a
  reaction time after the engine outruns the starter, an engine computer halfway to idle. Cranking measures 178 to 259 rpm,
  the truck's starter draws 1322 A and pulls its batteries to 9 V, and every car catches 0.9 to 1.5 s after the key.
  `LabLevers.Carburettor` (LAB_CARB) and `LabLevers.IdleScrew` (LAB_SCREW): a four-barrel's idle, main, power-valve and
  pump circuits through Aquino's wall film, with Metghalchi and Keck's flame speed setting the burn and the misfire limits,
  fitted to the big-cam V8 and the Charger. Its idle waits on the idle balance (stage 5b). New preset `w16`, the
  W16 quad-turbo hypercar: four turbines each to its own titanium absorptive silencer and its own rearward tailpipe
  (four outlets in a cluster at the diffuser), all-wheel drive, seven speeds; 114 dB declared, 113.8 measured on the
  live voice. First fitted with baffled road silencers its exhaust sat 7.6 dB under the intake ("no exhaust, just the
  front"); now 17.7 dB over it. The start-and-launch render hears the tailpipes from where the listener stands, so the
  four outlets spread instead of summing at one point. The wire hash moves (Engines.cs, Vehicles.cs, RunningGear.cs); the door
  fingerprint does not. With the levers off nothing in the game changes but the new preset.
- The engine as a tune, stage 5, the gas exchange, in two rounds, merged with every lever off (docs/ENGINE_TUNE.md
  "Stage 5" and "Stage 5, second round", docs/EXHAUST_CARDS.md sections 29 and 30; delegated to DeepSeek). The
  turbulent flame law (`LabLevers.TurbulentFlame`, LAB_TURBULENT: Damkohler's S_T = S_L + u' with u' half the mean
  piston speed) and the gas-exchange levers' wiring. The second round found the misfire test still applied Rhodes and
  Keck's laminar extinction at 0.387 burnt gas under the turbulent law; it is skipped there now, and a burn too slow to
  finish still loses its heat. With the stage-5 set on, the i6 and the pickup V8 hold their idle where they stalled
  after the start flare; the v6 still hunts (636 to 703 rpm) and the pickup more than with the levers off (512 to 687).
  A free-idle ledger (`--idle-lab`) puts the economy car's friction at 0.65 bar against Knauder's 0.4 and its fill at
  0.47 to 0.81 against a real idle's 0.27 to 0.48. The wire hash and the door fingerprint do not change.
- Start-and-launch renders at the game's level (AudioLab only). Cody: "even though the vehicles are registering at loud
  levels, the clips still sound very very quiet". The offline render left out the engine voice's idle lift
  (`EngineVoiceState.LiftDb`), 10 to 20 dB at idle, and its folder trim took 8 dB more. It now works the lift per block
  as the voice does and ends in the master's limiter; renders in ~/openfps-listen/start-and-launch/4_game_level.
- The engine as a tune, stages 1 to 4, merged with every lever off (docs/ENGINE_TUNE.md): the energy ledger, friction from the
  parts (LAB_FRICTION), heat from the fuel (LAB_HEAT) and the virtual dyno for spark and mixture (LAB_DYNO), with the
  fresh-air work beneath them (the Intek lab, the flame law behind LAB_FLAME). That work's burnt-gas balance, which kept
  only what burned as exhaust and sent pushed-back exhaust round the plenum, had no lever; it now has one,
  `LabLevers.BurntGasBalance` (LAB_BALANCE), off, so the game's engines are unchanged and the v8_muscle fingerprint holds.
  The wire hash and the door fingerprint do not change.
- Slab joints in the game, and a strike's thump comes into the cabin through the hub (Cody approved both from renders;
  `LabLevers.SlabJoints` on, `LAB_JOINTS=0` leaves them out in the lab). The cabin was given a strike as the street
  hears it, the 90 Hz tread-band thump only at what the tyre radiates; a 0.33 m tyre radiates it poorly, but the patch's
  force comes up through the hub whatever it radiates. The cabin's strike now has the thump at one over the square root
  of the tyre's radiation efficiency there, a pulsating sphere's (ka)²/(1 + (ka)²): 2.1, six decibels, on a car tyre,
  less on a truck's (`WheelStrikes.HubLift`, `Cab`). From the seat at 50 km/h the joints' double knock now folds 7.1 dB
  over the road noise at 100 to 1000 Hz, where it was 4.0; the cabin is 0.3 dB louder overall. Outside nothing moves.
  The sewer covers and the crossings' rails, already approved, gain the same in the cabin's thump. No open measurement
  of a car's cabin over a joint or a cleat was found to anchor it to; the radiation law is the reason, not a fit.
- Slab joints on the concrete streets, lab only (`LabLevers.SlabJoints`, `LAB_JOINTS=1`, `--driving set=joints`; docs/VEHICLE_PARTS.md
  stage 1). New `SlabJoints` in OpenFPS.World puts a transverse joint every 4.6 m (FHWA T 5040.30) on a road's concrete stretches, a
  sealant reservoir 13 mm wide with its sealant 3 to 6 mm down (FHWA-HIF-18-019), and faults each slab strip by strip in each lane's
  own direction to the Rockdale streets' survey (TxDOT 0-7060-1): 0.31 mm mean, a third of them steps up. 96 on the city. They reach
  the client in the roads message (`RoadMapData.Joints`), and a wheel strikes as its tyre envelope climbs out of the slot onto the far
  slab. Its own seeded hash takes MurmurHash3's finaliser: plain FNV-1a on seeds differing in their last character skewed the
  faults' mean to 0.40 mm. The city's roads message text moves (WorldWireBytes); the wire hash moves since OpenFPS.World changed;
  the door fingerprint does not. Nothing is heard in the game until the lever is on.
- Concrete streets, waiting on Cody's ear: Mill Road, Kiln Street and Tanner Road round Southgate's square, and Terminal
  Approach, are broomed concrete slabs (docs/VEHICLE_PARTS.md decision 5). `tools/gen_city.py` gives those roads a Concrete
  surface record and concrete boxes under them, so their tyres take broomed concrete's own rolling noise (RIVM 2019-0023, Table F-4).
  From the kerb at 50 km/h it measures about 1 dB louder than asphalt overall, 2 dB more at 63 to 500 Hz and at 2 to 4 kHz, 2 dB
  less at 8 kHz. `--driving set=surface` renders asphalt against concrete. A lane must now lie on a box of its own road's surface
  (RoadNetworkTests), which found that a road's dead end read as asphalt: a surface stretch now holds to the road's end when it
  reaches it (`RoadNetwork.SurfaceAt`). The city's roads message text moves (WorldWireBytes), and the wire hash moves since
  OpenFPS.World changed; the door fingerprint does not.
- Sewer covers and the car door's mechanism are in the game, both approved by Cody from renders: `LabLevers.SewerCovers` and
  `LabLevers.CarDoorMechanism` default on. `LAB_COVERS=0` leaves the covers out in the lab, and `--car-door-world mech=0` plays the
  door fitted to the recording. The wire hash does not change (the levers and the lab are outside it), nor does the door fingerprint.

## 2026-11-30
- The car door as a mechanism made of parts, lab only (`CarDoorMechanism`, `LabLevers.CarDoorMechanism`;
  docs/VEHICLE_PARTS.md stage 5). The economy car's parts reproduce the approved door: the shut's impact within 1.6 dB, the rattle
  after it duller above 2 kHz (the latch seats 4 ms sooner), the settling knocks 2 to 4 dB quieter, the cabin's swell peaking at
  25 ms instead of 56; opening within 1 dB. `--car-door ... mech` renders it offline, `--car-door-world` through the mixer from the
  road and the seat. Nothing is heard in the game until the lever is on. The wire hash moves (a new file in OpenFPS.Sound);
  the door fingerprint does not.
- Sewer covers in the city's roads, lab only (`LabLevers.SewerCovers`, `LAB_COVERS=1`, `--driving set=covers`; docs/VEHICLE_PARTS.md
  stage 1). New `SewerCovers` in OpenFPS.World puts one on the centreline at every junction, at each road end and no more than 120 m apart
  (Ten States Standards), each 0 to 13 mm below the road (Connecticut DOT), seeded by the road's id: 79 on the city. They reach the client
  in the roads message (`RoadMapData.Covers`), and a wheel through one strikes through its tyre envelope as it climbs out over the far
  rim. The city's roads message text moves (WorldWireBytes); the wire hash moves since OpenFPS.World changed. Nothing is heard in the
  game until the lever is on.
- How a tyre swallows what it rolls over, in the game since Cody approved it from renders (`LAB_ENVELOPE=0` leaves it out in the lab,
  docs/VEHICLE_PARTS.md stage 1). New `TyreEnvelope`, Schmeitz's
  tandem elliptical cams fitted to TNO's 205/60R15 and carried to other sizes by Rhyne's stiffness, and `RoadRelief`, the shapes a wheel
  meets (step, groove, ridge, hump, pothole or cover, at any angle). A wheel over a crossing's rail strikes from the
  steepest climb its own tyre is given, anchored so the small car over 6 mm at 30 km/h is unchanged: square on, every tyre within 1.5 dB of
  before (a bus's strike 1.5 dB softer and 20 ms instead of 28); at 30 degrees 3 to 9 dB softer and longer. Each tyre's climb is built
  off the placement thread. `--wheel-strike envelope` prints every vehicle's; `--driving set=rails` takes `vehicle=` and `angle=`. Wire hash baf08fa16b27 and door fingerprint unchanged.
- The tyre's air cavity into the cabin, in the game since Cody approved it from renders (`LAB_CAVITY=0` leaves it out in the lab,
  docs/VEHICLE_PARTS.md stage 1). New `TyreCavity`: each wheel's cavity
  rings at (c -+ v) / 2 pi R_eff from its `TyreSize` (Chalmers 2022, after O'Boy), 5 and 10 dB over what the wheel carries into the cabin
  (Cao and Bolton's foam test), Q 70 (Choi 2023). In the driver's seat of the small car: peaks at 205 and 223 Hz at 50 km/h, 196 and 234
  at 100, the level otherwise unchanged. Every car's cabin changes for whoever sits in it; outside the car nothing does. A tyre's tread
  spacing now survives the machine files (it came back as a passenger tyre's). Wire hash baf08fa16b27 and door fingerprint unchanged.
- The tread's blocks in the game (docs/VEHICLE_PARTS.md stage 1), approved by Cody from renders: `LabLevers.TreadShare` is 0.3 by default,
  each tyre's blocks in its patent sequence; `LAB_TREAD=0` leaves them out in the lab. Rolling noise keeps its level (0.2 to 0.3 dB up) with
  a rough band at the block rate. The speedway pace car's tyres take 60 blocks, the road interceptor's, instead of a slip's 4; the race cars
  keep their slicks. The pace car's tyre is in the wire hash, so it moves again: 4e1427df9af1 -> baf08fa16b27.
- Tyres roll in CNOSSOS-EU's octave bands in the game (docs/VEHICLE_PARTS.md stage 1), approved by Cody from renders: `LabLevers.RollingByOctave`
  is on by default, `LAB_ROLL=0` plays the old roar in the lab. Same level, a broad roar centred near 1 kHz in place of two steady tread tones.
  The bands now follow the speed every 64 samples instead of once per mixer block, which made the stream depend on the block's length. The
  city fleet's approved table moved with it (tyre-led cars 1 to 3 dB down below 2 kHz at 50 km/h). Every road vehicle's rolling sound
  changes in game; wire hash a4a488a085f2 and door fingerprint 2d28dcef761d unchanged.
- The tread's pitch sequence, lab only (`LAB_TREAD=share`, `LAB_TREAD_EVEN=1`; default 0). Tyres had only an evenly spaced block count; now
  each has a `TreadSpacing` with US4823853A's 64-pitch sequence and its three lengths for passenger, light truck and truck tyres
  (`TreadPitches`). The blocks strike as pulses mixed into the octave bands at the given share of the power. At share 0.3 an even tread puts
  48 % of the band around its block rate into one line, the sequence 7 to 10 %; the total moves 0.2 to 0.3 dB. The share has no source and is
  left to the ear. `TyreProfile.TreadSpacing` is appended to a record in the wire hash: the hash moves a4a488a085f2 -> 4e1427df9af1, so the
  server and the Windows client deploy together. Door fingerprint unchanged.
- A moving source is heard from where its sound left it, louder toward where it heads (docs/MOVING_SOURCES.md, todo item 3). New
  `AudioPhysics.Emission` (the emission time, Rienstra and Hirschberg eq. 9.19) and `AudioPhysics.ConvectiveGain` ((1 - M cos θ)^-2, eqs.
  9.20 and 9.24); the mixer places every moving voice, its Doppler, distance law, cone and room sends from that point and multiplies its
  volume by the gain. Still voices, the car you sit in, its cabin paths and reflections are unchanged. New instrument `--moving-source`:
  the mixer was off by up to 14 degrees, 105 cents and 2.4 dB on a 300 km/h pass; the rule matches the exact solution. The lab's
  `--car-fronts cruise` takes the same gain. Every moving voice's level and pitch timing change in game; wire hash a4a488a085f2 and door
  fingerprint 2d28dcef761d unchanged.
- A bigger cam (docs/EXHAUST_CARDS.md section 28), lab only. `cam=current|lunati|comp` on any AudioLab instrument runs `v8_bigcam` with a real
  big-block cam card (Lunati 40110927, Comp 11-752-14: advertised, 0.050 in, gross lift, lobe separation mapped to `CamLobe`, ramp solved
  from the 0.050 in duration, no number by ear); no preset changed. `--engine-trace` now reads the lab levers' environment, and
  `--car-fronts cruise` takes `trim=DB`. The cards are bigger in lift (8 and 31 %) but not in overlap (115 and 100 degrees against 111), so
  lever off they idle as the current cam (COV 14, 12 against 15 %) and lever on they are rougher (45, 48 against 36 %; partial burns 27
  against 22 %) and quieter. Nothing stalls in 20 s of idle. Wire hash a4a488a085f2 and door fingerprint 2d28dcef761d unchanged. Renders
  (36 idle, 60 drive-by) in the inbox, not committed.

## 2026-11-29
- Cycle-to-cycle variation from the cylinder's own state (docs/EXHAUST_CARDS.md section 26): lab lever `LAB_CYCLEVAR=1`
  (`LabLevers.CycleVariation`, off by default, `EngineSynth.CycleVariation.cs`). Petrol charges only: the shared walk and the bare spread
  constants give way to Rhodes and Keck's flame speed at the cylinder's residual (the burn's length varies by 0.05 over S(x)) and ORNL's 2 %
  uncorrelated heat noise. Mean charge unchanged. New `--load-sweep cyclecard` (per-cycle IMEP, peak angle, Pevo, lag 1 from
  `EngineTaps.Cycles`). Stock cars come out at 7 to 12 % COV of IMEP (off 6 to 10 %); the big cams overshoot (21 and 36 %) because their
  modelled idle residual is past the flame's 39 % limit. Lever off changes nothing; wire hash and door fingerprint unchanged.
- The car from behind at idle (docs/EXHAUST_CARDS.md section 27), research and measurement: no law found wrong with a sourced figure,
  nothing built. New instrument `--idle-rear [preset ...] [swap] [flat] [free]`: the idle by octave 31 Hz to 8 kHz at the J2889-1 front
  plane, a rear plane, 2 m ahead of and behind the car and abeam, pipe, block and valves split out, and the muffler kinds on one car;
  `--car-fronts ... side` also renders abeam. Findings: the valve part is the whole of the small cars' front 1 to 4 kHz and sits 2.5 to
  5.3 dB under the Volpe fleet's median there, so the clatter's level is the card's and the rest of the engine under it is missing, not
  the valves too loud; the three small cars' front minus rear is +4.7 to +6.1 dB(A), inside NHTSA's 2.3 to 10 dB; the V8s are 11 to 14 dB
  louder behind (stock muffler -1 to -6, chambered muffler -11), and the model's stock muffler is 18 to 23 dB under its chambered one at
  the rear against 3.5 to 11 dB in the open figures (motorcycles and forum tables, no car with both). Wire hash a4a488a085f2 and door
  fingerprint 2d28dcef761d unchanged. Renders in the inbox, not committed.
- Does a small engine blow down at idle (docs/EXHAUST_CARDS.md section 25), research and measurement: no law found wrong, nothing built.
  The section 24 disagreement between the idle card and the car-fronts renders was the renders' band measure (sox's sinc leaks the 31 and
  63 Hz octaves into 125 Hz); `--car-fronts level=physical` now prints each tap's octave levels from 31 Hz, flat and A-weighted. New
  `--load-sweep idlebalance` line: cylinder 0's peak, EVO angle and pressure and the expansion and compression polytropes (economy Pevo 0.84
  bar, midsize 0.74, V6 0.93, pickup 2.22; expansion n 1.21 to 1.26 after the burn against about 1.3 sourced). No firing idle trace of a
  small engine was found in open sources; the bounds put it under 1.1 bar. Wire hash a4a488a085f2 and door fingerprint 2d28dcef761d unchanged.
- The mount-shake body at its level (docs/EXHAUST_CARDS.md section 24): lab lever `LAB_CHAIN=body` (`LabLevers.InertiaChainBody`, off by
  default) keeps section 23's mount and torque and replaces the one 1 m2 sheet and the shelf constants with a statistical energy balance of
  the whole car: power into the body is F squared times the real part of an attachment mobility that follows the isolation rule (ten times
  the mount's stiffness), spread over a body-in-white of a quarter of the curb mass and radiated from 0.7 of the car's box. The tilt is the
  law's own slope (f to the 1/4, an eight-section pole and zero cascade), not 100 and 180 Hz. `LAB_CHAIN=body-nothud` also silences the old
  thud. The law is a few decibels per newton, so on the block card (no load to full load, 0.1 to 0.9 of rated speed, cruise at 50 km/h) it
  moves nothing: within 0.5 dB at full load and cruise, up to 1.2 dB at no load, and the growth per doubling and the idle load span are
  unchanged. The idle card moves 0 to 2.7 dB at 63 and 125 Hz, but the front tap in the car-fronts renders rises 6 to 15 dB across
  31 to 250 Hz (not reconciled, see section 24), against 25 to 30 dB for section 23's chain. New instrument `--chain-torque`;
  `--chain-law` prints the body law; `--overrun-render` reads all three modes through `LoadSweepSpike.ApplyChain`. Renders in the inbox,
  not committed. Wire hash a4a488a085f2 and door fingerprint 2d28dcef761d unchanged.
- The inertia chain (docs/EXHAUST_CARDS.md section 23): lab lever `LAB_CHAIN` (`LabLevers.InertiaChain`, `InertiaChainParts`, off by default)
  puts the engine on mounts (bounce 9.1 Hz and roll 14.4 Hz from a 3 mm static deflection), takes the crank's reaction torque and the
  pistons' inertia force into it, and radiates the force the mounts give the body from a 0.75 mm steel sheet (Cremer and Heckl mobility,
  Maidanik radiation efficiency, a high pass at the sheet's statistical frequency). It lifts the idle card's 125 Hz by 4 to 22 dB on the
  cars (economy 13.3 to 35.4 against the median 40.7), but the gas torque does that and inertia alone does nothing at idle; 63 Hz
  overshoots by 15 dB, the full-load block rises 11 to 22 dB and the idle load span is 16 to 20 dB, so it stays off and waits for Cody's
  word. New instrument `--chain-law`; `--overrun-render` takes `LAB_CHAIN`. Renders in the inbox, not committed. Wire hash and door
  fingerprint unchanged.
- A sourced level for the block (docs/EXHAUST_CARDS.md section 22): lab lever `LAB_BLOCKP` (`LabLevers.BlockFromPressure`, off by
  default) makes the petrol block the summed cylinder pressure's second derivative times one constant, from Stoffels' (Cambridge 2007)
  average structure attenuation for five aluminium petrol fours. It does not give the idle its body (front 125 Hz about 6 dB(A), ground
  under 3 dB, 63 Hz worse on three cars) and at full load the block is 5 to 22 dB too loud, so nothing is turned on. Named the
  document that would settle it (the structure-excitation spectra in the same thesis, or Anderton's law). New lab instrument
  `--load-sweep pressuretest`. No sound change with the lever off. Wire hash and door fingerprint unchanged (see the commit).
- The pipe at idle (docs/EXHAUST_CARDS.md section 21): lab instrument `--pipe-split` splits the exhaust valve's flow into blowdown,
  displacement and in-rush and sends each alone down the exhaust network (the parts sum to the whole within -37 dB). At idle on the
  economy, midsize and V6 the sound is in-rush and displacement; the blowdown is about 60 dB down (the cylinder opens below the port
  pressure). The displacement is in the pipe's source and is not lost on the way, so the null is physical and no lever was built. No
  rear idle card was found (Volpe has side-line reverse pass-bys only), so `--idle-card` has no rear column. No sound change. Wire
  hash a4a488a085f2 and door fingerprint 2d28dcef761d unchanged.
- The idle's spark and friction (docs/EXHAUST_CARDS.md section 20): lab lever `LAB_SPARK` (`LabLevers.SparkReserve`) blends the spark
  table toward 8 degrees at light load, from two EPA benchmark engines (one holds 7 to 9 degrees below about 0.1 bar BMEP, the other
  shows no reserve). Pressure at exhaust opening at idle rises 0.08 to 0.12 bar and the gas is already hot (1700 to 1800 K); the
  shortfall is the mass of gas, not its temperature. But the idle gets quieter (pipe -1.8 to -3.0 dB, 63 to 250 Hz worse by up to 2.3
  dB), so IdleOctaveCardTests would fail with it on. No friction lever: its scaling is not sourced. Off by default, no sound change.
  New lab output: `--load-sweep ... idlebalance` prints the fuel's energy shares and the gas at exhaust opening. Wire hash a4a488a085f2
  and door fingerprint 2d28dcef761d unchanged.
- The body under load (docs/EXHAUST_CARDS.md section 19): lab lever `LAB_BODY=force|roll` (`EngineSynth.BodyStep`) tried two block paths
  for the idle's 125 Hz body at an absolute scale from the block's mass. The cylinders' force through the structure adds 0.3 dB; the
  crank reaction rocking the block (an upper bound, a real roll is a quadrupole) lifts 125 Hz as far as `LAB_ACCEL` but puts 63 Hz 7 dB
  over the median and still adds 9 to 11 dB to the block at full load. No rule qualifies, no renders; off by default, no sound change.
  Wire hash d1569359043b and door fingerprint 2d28dcef761d unchanged.
- The block's level (docs/EXHAUST_CARDS.md section 18, research only): looked for the structure attenuation curve (cylinder pressure
  minus radiated level at 1 m, by third octave) that would set the stage 3e block chain's level. The Lucas and AVL combustion noise
  meters estimate an absolute 1 m level from cylinder pressure and use a curve averaged over diesel engines, but every open source
  shows it only as a plot: the one readable (Sandia, linear axis) peaks near -88 dB at 2 kHz and cannot be read under 500 Hz, where the
  idle is short. No table, no petrol figure, no measured diesel block level. So no `BlockFromPressure` lever, no renders; nothing in
  the game or lab changed. Wire hash d1569359043b and door fingerprint 2d28dcef761d unchanged.
- The idle's body (docs/EXHAUST_CARDS.md section 17): AudioLab `--idle-card` renders each car at warm idle through the game's two-tap
  voice at the J2889-1 microphones (2 m either side of the front, 1.2 m up, free field and over a hard ground) and prints octaves in
  dB(A) beside the Volpe min, median and max (`OpenFPS.Sound/idle_octave_card.json`); `IdleOctaveCardTests` ratchets the deficit per
  band for four cars. At the real microphones the tailpipe is 4 m off, so 125 Hz is 14 to 27 dB short, not 10 to 17. The stage 3e chain
  (`LAB_ACCEL=1`) closes 61 % of it on the economy four but its level is the old thud's, so no published law sets it and no lever was
  built. No sound change; wire hash d1569359043b and door fingerprint 2d28dcef761d unchanged.
- The idle by octave (docs/EXHAUST_CARDS.md section 16, research only): the Volpe / NHTSA Quieter Cars Phase 2 idle table (19 ICE cars,
  third octaves, J2889-1, 2 m) is the one real idle spectrum found; no test-bed, tailpipe or source-breakdown figure was. Against its
  median, scaled 6 dB from 1 m to 2 m, the model's overall level (55.0 to 55.6 dB(A) against 55.4) and its 1 to 4 kHz are within 3 dB,
  so the ticking is the right size; 125 Hz is 10 to 17 dB short on all three presets and 250 to 500 Hz 3 to 6 dB on the economy four and
  v6. Candidates named with file and line (combustion noise past the thud's 180 Hz cut, broadband accessories, the fan), no lever, no
  OpenFPS.Sound change; wire hash (d1569359043b) and door fingerprint (2d28dcef761d) unchanged; AudioLab builds at 0 warnings, no test
  run needed.
- One real idle (docs/EXHAUST_CARDS.md section 15, research only): EPA benchmarking data for a Mazda 2.0 L and a Toyota 2.5 L
  give a warm idle at MAP 22 to 28 kPa, fill 0.37 to 0.53, fuel 9.3 to 9.6 mg per litre per cycle. The model's fuel matches; its MAP
  (14 to 16 kPa) is half and its fill (0.8) double, on about the same air per litre. No cylinder-pressure or indicated-efficiency
  figure at idle was found, so the exhaust-opening pressure against the 1.1 bar null stays open. No lever, no OpenFPS.Sound
  change; wire hash (d1569359043b) and door fingerprint (2d28dcef761d) unchanged; AudioLab builds at 0 warnings, no test run
  needed.
- The idle's work and losses: new `--load-sweep idlebalance` instrument prints each term per cycle in bar. At idle the model's
  gross indicated efficiency is 43 to 47 % and its friction 0.8 to 1.2 bar against about 0.4 bar of sub-assembly friction in the
  open Lubricants 2019 paper; the fuel per litre matches ORNL's idle figure. No one term is shown wrong against a figure I could
  read (SAE 890836 and the MIT thesis were unreachable), the two errors pull opposite ways, so no lever is built. Ruled out and
  the way forward are in docs/EXHAUST_CARDS.md section 14. No game sound, stream, wire hash (d1569359043b) or door
  fingerprint (2d28dcef761d) changes.
- The idle's charge: lab lever `GasExchangeHeat` (`LAB_GASHEAT=1`, off by default) applies Woschni's gas-exchange heat
  transfer (6.18 times mean piston speed, no combustion term) while either valve is open. The retained exhaust at TDC was
  1356 K against about 950 K in a real engine, because the model cooled the gas only with both valves shut. On the economy
  idle the residual goes 14.3 to 17.7 % (Fox, Cheng and Heywood card about 25 %, firm only as its clearance term) and MAP
  15.6 to 16.9 kPa, but the idle tailpipe falls 45.7 to 40.7 dB(A): the exhaust-opening pressure moves toward the blowdown
  null. Brackets show it is a passing stage; a real idle's MAP would give a pipe 7 to 15 dB over today, and nothing tried
  takes MAP past 21 kPa, so the next question is the idle's gross efficiency and losses. Full load moves 0.6 dB on the
  economy pipe at 760 rpm (reported, not tuned). With the lever on CityFleetVoiceTests fails by up to 2.1 dB. The valve
  part makes the block's whole 1 to 4 kHz shelf at idle (`--load-sweep idleparts`); not changed. New `--residual-card`.
  Also the fuel cut now holds the idle air controller's integral while the fuel is cut: with the cut on, a car that cut on
  its start flare died at pull-away (test `ACarPullsAwayAfterAStartFlareWithTheCutOn`). No game sound, stream, wire hash
  (d1569359043b) or door fingerprint (2d28dcef761d) change; both levers are off. Details in docs/EXHAUST_CARDS.md section 13.
- The idle's body: lab lever `Accessories` (LAB_ACCESSORIES=1, off by default) puts the alternator's torque on the
  crank (`EngineProfile.ElectricalLoadW`, 200 W on cars and pickups, over an alternator efficiency from Perreault 2004).
  It does not give the idle its body: MAP rises only 0.5 to 2.5 kPa and the economy car's idle tailpipe falls 5 dB, because
  the exhaust-opening pressure moves toward the blowdown null. The cause measured is a charge about half a real idle's
  (MAP 14 to 18 kPa against 28 to 42, residual 14 %); the ticking is the block's 1 to 4 kHz, constant with load. The
  missing term, residual and backflow dilution at low MAP, is not built. New `--load-sweep idlebands`; `--exhaust-cards`
  and `--overrun-render` read the lever (`scenario=`, `tag=`). No game sound, stream, wire hash or door fingerprint
  change. Details in docs/EXHAUST_CARDS.md section 12; renders in inbox/idle-body-2026-11-29 (not tracked).

## 2026-11-28
- Fuel cut on overrun (lab only): the engine computer shuts the injectors with the pedal shut and rpm above idle + 700 for 0.3 s, and fuel
  returns at once below idle + 300 or with the pedal. Lab lever `FuelCut` (`LAB_FUELCUT=1`), off by default, and a cut charge counts as not
  burned for `BurnHeatsPipe` (use both: the cut alone leaves the pipe hot). The 400 rpm offset and 0.3 s delay are Haltech defaults; the 300 rpm
  restore margin is unsourced. Overrun against full load at 3500 rpm on i4_midsize goes from +10.4 to +0.9 dB(A), and the 2000 rpm rows move on
  v6 and the pickup. Overrun pops stop while cut. Game physics does not read the synth. No game sound, stream, wire hash (d1569359043b) or
  door fingerprint (2d28dcef761d) changed. `--overrun-render` now renders `BurnHeatsPipe` alone against both levers, one scale per pair
  (scaled down together when either would clip), with a coast-to-idle scenario. The slap renders' diesel free rev was silent because the
  script started the rev before the diesel had fired; it now idles 3.5 s first. Details in docs/EXHAUST_CARDS.md, section 11.
- Piston slap, stage 1 of the mechanical sources: each piston is a point mass crossing its skirt clearance under side thrust (gas plus inertia
  times tan phi), striking the far wall with impulse m v, fed into its own copy of the block structure modes per cylinder. Lab lever
  `PistonSlap` (`LAB_SLAP=1`), off by default; idle is re-anchored per engine (`SlapKeep`) and agrees within 0.5 dB, full-throttle anchors hold.
  Clearance and piston mass are sourced (SAE 1943, Mahle); the block mass share `SlapBlockFill` 0.4 is not, there is no oil film and no
  tilt. It closes at most 1.1 dB of the load span. `PistonMassKg` is now 404 bore^3 (about 25 % lighter), which also moves the lab inertia
  lever. No game sound, stream, wire hash (d1569359043b) or door fingerprint (2d28dcef761d) changed. Details in
  docs/ENGINE_MECHANICAL_SOURCES.md, "Stage 1 results: piston slap".

- Exhaust overrun (lab only): a coasting engine's tailpipe was as loud as full load because the pipe's gas stayed at the
  work-proxy temperature when no cylinder burned, so the reversing valve flow made a large pulse. New lab lever
  `LabLevers.BurnHeatsPipe` (off by default, env `LAB_BURNHEAT=1` in `--load-sweep`) scales the pipe's excess temperature by
  the recent share of burned charges (EngineSynth.cs, UpdateSlow). Overrun at 3500 to 4400 rpm falls 2 to 8 dB, sportbike
  5 dB; full load, idle and cruise stay within 0.5 dB on the pipe; 2000 rpm overrun and the economy car at 3481 rpm are not
  fixed (the model has no fuel cut). New instruments `--overrun-trace` and `--overrun-render`; three tests in
  ExhaustOverrunTests. With the lever off nothing changes: no stream, render, wire hash (d1569359043b) or door
  fingerprint (2d28dcef761d). Details and numbers: docs/EXHAUST_CARDS.md section 10.
- Exhaust cards survey: docs/EXHAUST_CARDS.md sets the model's pipes and muffler kinds against the published ISO 5130
  stationary levels (Kia type-approval tables, a bike registration value; none found for a V8 pickup or a bus) and measures
  insertion loss per muffler kind on the same engine. The model is 2 to 6 dB under on the petrol cars, 8 to 10 under on the
  diesel, 7.5 under on the sports bike. The economy car's no-load tailpipe dip is the blowdown going through a null where
  the cylinder pressure at exhaust opening meets the back pressure; the larger finding is that overrun is as loud as full
  load. Only code added: the lab instrument `--exhaust-cards [preset ...] [swap]` (OpenFPS.AudioLab/Spikes/ExhaustCardsSpike.cs,
  hooked in Program.cs); it reads and prints. No game sound, stream, render, wire hash (d1569359043b) or door fingerprint
  (2d28dcef761d) changed.
- Engine mechanical sources survey: docs/ENGINE_MECHANICAL_SOURCES.md ranks the block's impact and drive sources (slap,
  valves, injection, gears, oil pump, accessories), says what is sourced and what could not be found (impact velocity,
  bearing knock, a block loss factor), and proposes one stage per source. Research only: no code, game sound, stream, wire
  hash (d1569359043b) or door fingerprint (2d28dcef761d) changed.
- Sound cards, stage 3e round four: the reciprocating inertia force and piston slap, two new lab levers (`LAB_INERTIA`,
  `LAB_SLAP`, off by default; `LAB_ACCEL=r1` restores round one's path as an option; `--load-sweep bands` now prints peak gas
  and inertia force and slap hits and holds the card's no-load throttle). The inertia force, m r w^2 (cos t + lambda cos 2t)
  per cylinder with the piston mass from the bore (geometric similarity from one published 474 g piston, NOT a Taylor or
  Heywood formula, a lower bound), is added to the gas force through the piston area; slap is an impulse at each sign change
  of the side thrust (the impulse's size is a stand-in, no source gives one). Result: the load span does not fall with rpm as
  the card's does, on any path; the whole moves 0.0 to 0.6 dB, the block's octave bands move in one band only (the second
  order, up to 10 dB), the v6, v8 and the in-line six cancel to zero, slap moves no band by more than 0.3 dB, idle moves 0.0
  to 1.4 dB before re-anchoring. At the card's no load the inertia peak is 0.01 to 0.72 of the gas peak (at full load 0.01
  to 0.24). The load-independent source the card has is not a smooth force; it needs impacts at clearances with a sourced
  size. No game sound, stream, wire hash (d1569359043b) or door fingerprint (2d28dcef761d) changed. Details in
  docs/SOUND_FROM_PHYSICS.md "Round four".
- Sound cards, stage 3e round three: the lever's path is now the textbook chain, a force-driven mode's velocity (loss
  factor 0.05, Q 20) times the square root of the radiation efficiency of a compact source going non-compact, with the
  block's size taken from bore, stroke and cylinder count (`EngineSynth.BlockRadius`; ka = 1 at 211 to 399 Hz). New lab
  lever `BlockLossFactor` (env `LAB_ETA`) and `--load-sweep bands` (octave bands of the block). It does not fix the overshoot:
  no-load slopes 72 to 80 on the petrol cars (card 39 to 42), full-load gaps +2 to +25 dB, the city table moves by up to 16
  dB, and a band spectrum puts the extra output at 250 Hz to 1 kHz (42 to 60 dB on the i4). The cause is the force at the mode
  at full load against the idle anchor, not the shape of the filter (loss factor 0.14 changes slopes by 3 to 9). The lever
  stays off; no game sound, stream, wire hash (d1569359043b) or door fingerprint (2d28dcef761d) changed. Details in
  docs/SOUND_FROM_PHYSICS.md "Round three: the textbook chain".

- Sound cards, stage 3e round two: the lever's filter is now the response of a force-driven single mode (a resonant
  second-order high-pass and a two-pole low-pass at the block's first mode, 642 to 795 Hz; +12 dB per octave under it, a
  peak, -12 above), replacing the one that rose at +6 dB per octave to Nyquist; `--load-sweep response` prints its
  magnitude. It does not fix the overshoot: no-load slopes 64 to 83 per log10 rpm (card 39 to 42), full-load gaps +3 to +27
  dB, and the city table moves by up to 20 dB. The lever stays off; no game sound, stream, wire hash (d1569359043b) or door
  fingerprint (2d28dcef761d) changed. Details in docs/SOUND_FROM_PHYSICS.md "Round two: the corrected path".

- Sound cards, stage 3e (should the block radiate its surface acceleration): lab lever `LabLevers.BlockAcceleration`
  (env `LAB_ACCEL=1`, off by default) with one anchor per engine taken from its own idle, and `--load-sweep anchors`. It
  closes most of the no-load gap on the petrol presets (block slope 16 to 25 up to 41 to 52 dB per log10 rpm) but overshoots
  at full load by 8 to 13 dB and moves the approved city sounds, so it is not adopted. Sources read and not read are listed
  in docs/SOUND_FROM_PHYSICS.md "Stage 3e results". No game sound, stream, wire hash or door fingerprint changed.

- Sound cards, stage 3d (is the efficiency off the engine maps): measured against EPA ALPHA and benchmarking maps with the
  new lab command `--load-sweep grid`. Petrol efficiency is on the maps (part load within the spread, full load 4 to 9 points
  high); the diesel is 10 to 17 points too efficient; no-load fuel is 15 to 45 % high and the preset friction 1.2 to 1.5 times
  the EPA motored figure. The quiet at no load and full load is in the block and tailpipe rpm laws, not the cylinder state.
  No rule, no sound, card, stream, wire hash or door fingerprint changed. Findings in docs/SOUND_FROM_PHYSICS.md "Stage 3d results".

- Sound cards, stage 3c (why an unloaded engine is quiet): `--load-sweep` and engine taps added, and a lab-only lever
  `ImpactSpeed` (off by default) that makes the valve impact grow with rpm. No game sound, stream, wire hash or door
  fingerprint changed. Round two: lab lever `WallHeat` (Woschni, off by default), `--load-sweep revs` (a free rev, the
  RWTUV state), and both levers readable on the cruise, idle and R51 paths; findings and what is still open in
  docs/SOUND_FROM_PHYSICS.md "Stage 3c results".

## 2026-11-27

- Sound cards, stage 2b (why cruise propulsion is 5 to 8 dB under CNOSSOS): researched and measured, no sound, card or
  ratchet changed. At the economy car's own cruise rpm the TRL/RWTUV propulsion model for a 1.4 to 2 litre petrol car is
  within 1.3 dB of the model, so most of the gap is CNOSSOS being a fleet mean (fuel and vans 1.1 dB; the rest
  3.6 to 8.4 dB is the fleet's higher rpm and load); a drivetrain is under 0.4 dB (RWTUV 5.2, Empa 2025 pairs). The
  block's rpm law is wrong in shape (2 to 4 dB per decade at full load against 25 to 33 in the source; dyno fits
  for five presets in docs/SOUND_FROM_PHYSICS.md "Stage 2b results"), but cruise sits at about 2000 rpm so the gap
  does not show it. Proposed changes are written there, not made. Wire hash and door fingerprint unchanged.

- Sound cards, stage 2 (the engine and its pipes at cruise): measured, no sound changed. Lab-only taps behind
  `LabLevers.Taps` (`EngineTaps`, filled by `EngineSynth` and `ExhaustNetwork` only when set) and
  `OpenFPS.AudioLab --engine-taps [cruise [wot]] <preset ...>` read the exhaust at the port, before and after the
  muffler and at the open end, the block's knock, thud, valve clicks and whine, and the intake, against load and
  at the driver's cruise. Findings, in docs/SOUND_FROM_PHYSICS.md ("Stage 2 results"): the economy car's cruise
  load (15 Nm at 50 km/h) is what the road asks; the block and the tailpipe follow the cylinder; nothing in the
  road-car voice is a drivetrain, which is the likeliest missing source and would not touch the idle. Published
  facts were search-result snippets only. Cards, ratchet, renders, streams, wire hash and door fingerprint are
  unchanged.

- Sound cards, stage 1 of docs/SOUND_FROM_PHYSICS.md. A card is a published measurement with states, a top state and
  a citation (`OpenFPS.Sound/SoundCards.cs`, data in `OpenFPS.Sound/cards.json`, 22 cards, 12 borrowed). A vehicle is
  checked as three sources and a whole: each tyre on its ground (R117, CNOSSOS rolling), the engine, each exhaust
  pipe alone (bench, `SoloTailpipe`), and the vehicle total and propulsion-minus-rolling gap (CNOSSOS, R51). The
  model is free field and the cards were measured over hard ground, so the instrument adds the reflecting ground's
  3.0 dB to every model level it compares with a card (not to gaps). The instrument is
  `OpenFPS.AudioLab --cards [preset|all] [facts] [nopipe] [nolive]`. Result for every road preset is in
  docs/SOUND_FROM_PHYSICS.md ("Stage 1 results"): 472 states fail, kept as a ratchet in
  `OpenFPS.Tests/SoundCards/ratchet.tsv` that may only shrink. The economy car's tyres are within 2.7 dB of CNOSSOS
  rolling at every speed and its total at 7.5 m within 3.5 dB; its propulsion is 6.5 to 7.4 dB too far under
  the tyres at 50 and 70 km/h. No game sound, render, stream, wire hash or door fingerprint changed.
  `CarFrontSpike.RenderTaps` and `OctaveA` gained a defaulted half-span parameter for the instrument.

- The cruise fix Cody asked for ("yes build the cruise fix") was not built, because the cause named for it was
  wrong (docs/LOUDNESS_AT_THE_EAR.md, section 5, "The load clamp is inert at cruise"). With the economy car held
  at its cruise on the bench, forcing `load` (EngineSynth.cs:666) from 0 to 1 moves the exhaust 0.1 dB: it reaches
  only the spark advance, the burn's length, the idle roughness and the blower whine, and the pulse's amplitude
  is the manifold's charge, which is the 19 dB swing to full load. `open` (line 1362) sets the exhaust gas
  temperature; a torque-based value moves it 0.4 dB. So a torque-based load would move the cruise by under 1 dB.
  The tyres-over-engine gap at 10 m and 50 km/h is now measured for every road preset: 10 to 18 dB for the quiet
  petrol vehicles, and the engine louder than its tyres on the compound diesels, flowmaster pickup, v8_mild, the
  single and the slip-on vtwin. The gap is the level of the whole engine at 1900 to 2200 rpm and differs by
  preset, so closing it is a decision about approved exhausts, left to Cody. Docs only; no stream, wire hash
  (76462a50fa10) or door fingerprint (2d28dcef761d) change.

- Engine against tyres at cruise, measured and written up (docs/LOUDNESS_AT_THE_EAR.md, section 5), nothing in the
  game changed. CNOSSOS Table F-1 is now sourced (the directive and the JRC report; the remembered numbers were
  right). The economy car's engine is 12 to 17 dB under its tyres at 10 m at 30 to 70 km/h against CNOSSOS's 0
  to 8; the pickup is 0 to 3 dB short and the bus plausible. Cause: the exhaust pulse's load is
  clamp((MAP - 0.3 bar) / 0.7), the economy engine cruises at 0.26 bar so it plays its idle pulse while carrying
  11 Nm (exhaust swing 19 dB to full load, the pickup's 4), and propulsion has no part-load anchor as the tyres
  have. A torque-based load is proposed, not built, because the clamp also sets approved idles. New instrument
  option `--car-fronts <p> cruise ... bands`: octave bands per part at 10 m and at 1 m. Wire hash and door
  fingerprint do not move.

- Loudness rule (e), the working distance, is on (docs/LOUDNESS_AT_THE_EAR.md, section 8, "Decided"). A person
  is placed from 1.2 m, a road vehicle and a train from 7.5 m (ISO 362-1, ISO 3095), nothing else: the law takes
  the compression at that distance, so a car beyond 7.5 m is 8.8 dB louder wherever its level is under the cap
  (the law table, 99.5 dB car at 7.5, 10 and 30 m: 62.5, 60.1, 50.5 dB SPL before, 71.3, 68.8, 59.3 after; in
  the game's mixer the engine voices of cars, pickups, a bus and a police car at 7.5 and 10 m measure 5 to 9 dB
  louder). The first build compressed a source already held at full scale as well, which put the siren 8 dB and
  a train 5.6 dB lower; the law is fixed so that the compression point is the farther of W and the old law's own
  reference, and a loud source is placed as before (siren and rifle unchanged; a car horn about +0.7 dB; amtrak, freight, steam and
  metro within 0.3 dB; light_rail +2.8 dB LAeq; the siren goes with the vehicle's horn and siren, no W of its
  own). The talker at 1.2 and 5 m, the footsteps, gunfire (rifle at 100 m 92.8 dB), the machines, a vehicle's
  door and crash one-offs and the cab you sit in are as they were. Places: the kind's `WorkingDistance`
  (stage 2), the audible range (3), the engine placements, the ear level of a voice and the engine lift on
  both sides (4), and the default (5). `OPENFPS_WORKING_DISTANCES=0` turns it off. Emitters carry the in-force
  distance in a new field, `WorkingDistance` (0 when off), so with it off the streams are bit for bit what they
  were. Stored emitter streams were regenerated in their own commits (engine, engine echo, intake and distant
  engine voices, then the horn and the light_rail voice; talker_and_aids is unchanged). Wire hash and door fingerprint do
  not move. Approved by Cody from the renders the same day ("loudness rule seems to sound fine"); they
  are in approved/loudness/rule-e-2026-11-27.

## 2026-11-20

- The loudness law at the ear, planned (docs/LOUDNESS_AT_THE_EAR.md). Two instrument options, no game change:
  `OpenFPS.AudioLab --loudness-law` prints the shipped law (the real `Loudness.PlaceAt`) beside three candidates
  (b, c, and e, a working distance per kind of source) with each one's error against life, for talker,
  footsteps, car, rifle, glass, siren and air conditioner cases, in dB SPL; `--game-levels set=law` plays the
  talker, a passing car and a siren through the real mixer so `LoudnessLaws.Render` can write today's, (e)'s and
  (c)'s files (inbox/loudness-at-the-ear-2026-11-20). The plan recommends (e). The wire hash and the door
  fingerprint do not move.

- A car against a person talking, measured (todo.md, "A. The world heard quiet", 2026-11-20). New instrument
  option: `OpenFPS.AudioLab --game-levels set=carvoice` plays the reference talker at 1 m and a car passing at 7.5
  and 10 m at 40 and 50 km/h, and ends with an SPL report (`spl=1` asks for it after any set): each segment's
  A-weighted fast maximum (LAFmax), Leq and active level in dBFS and in dB SPL through the playback full scale
  (100.81 dB). Result: in dB(A) the game's car at 40 km/h equals the talker and is 2.6 dB over at 50, where
  life has it 8 to 10 dB over; the 8 dB Sean saw was LUFS against a loaded line. No sound, render or stream
  changes; the wire hash and the door fingerprint do not move.

## 2026-11-19

- Resonance's item A, the second measurement (todo.md, "A. The world heard quiet"): a quiet road in the city,
  14 m off a lane, is -34 LUFS for as long as only far traffic is heard, Sean's figure; a car alone at 10 to
  30 m is -39 to -42. New instrument: `OpenFPS.AudioLab --game-levels set=road` puts one car past the listener
  at 10, 20 and 30 m at 40 km/h. No sound changes; nothing in the library, the wire or the renders moves.

- The first sound in a new world: Resonance's item D (a hiss played just after the world is made, 8 dB down for 2 to
  3 s) is not in open-fps. `FirstSoundLevelTests` plays a loop in a house of two rooms and in an empty world, on
  FMOD's no-sound output stepped by hand, and measures the mix in 100 ms windows for 5 s, then stops and plays it
  again: both are at the same level, within 0.2 dB, from 0.3 s on. The first play is heard about 0.25 s after the
  call, a replay in 60 ms: no stage of the voice's path, taken out one at a time, removes it, and cold code in the
  first `Audio.Update` is the likely cause, not confirmed. The test asserts the first play from half a second on, and
  its steady level, within 1 dB of the replay. No sound, render or stream changes.

## 2026-11-18

- A car's two ends cross over instead of switching. The car instrument (`OpenFPS.AudioLab --car-fronts cruise`)
  drove the city's 19 routed presets past a listener at the kerb, 7.5 m out, ear 1.2 m, at 30 and 50 km/h, with
  the live engine's parts muted in turn. B1: the one-voice and two-voice forms at the distance the ends merge
  differed by up to 2.3 dB at 50 km/h (i4_midsize 48.5/46.2 dBA) and 1.4 dB at 30 (mail_truck 42.4/41.0), and
  the change was a 60 ms switch. A machine's voice count now crosses over with `Merging.Share` (8 m across,
  4 m either side of the un-resolvable distance): the main voice keeps the front at sqrt(1 - share), the front
  voice plays it at sqrt(share), and the main position and its widening move between the compromise point and
  the tailpipe. At 50 km/h the whole change takes 0.58 s (0.96 s at 30). B2: at 20 m, A-weighted, going is
  within 3.5 dB of coming for 16 of the 19; the three over 4 dB at each speed (30: v8_mild +7.4, transit_bus
  +7.2, i4_turbo +5.7; 50: transit_bus +6.1, pickup_v8_flowmaster +5.2, cummins_compound +4.3) are loud pipes
  beaming behind, which is their approved sound. The car's body takes 4.1 dB off its own firing note at 20 m in
  front because every barrier judges the low band at 200 Hz (`Diffraction.LowBandHz`); judging only the body
  lower was a special case and was not merged, and the band's frequency is a question for every barrier.
  Guards: `TheVoiceCountCrossesOverMetres` and `ACruisingCarKeepsItsLevelThroughTheVoiceCountChange` in
  `TwoOutletMachineTests`. The stored streams `walk`, `drive`, `high_ids`, `sirens_and_far_traffic` and
  `traffic_rain` change: `Spread` records a machine's front share, and a front voice starts at the fade's outer
  edge at sqrt(share) of its old volume.

- The player's units, stage 3 (Cody, 2026-11-18: "rainfall yes should mirror whatever the user's units are").
  A rainfall rate is said and typed in inches an hour under US and in millimetres an hour under Metric; a drop
  size and a hailstone are inches to the hundredth under US ("0.08 inches") and millimetres under Metric.
  Metric's sentences are word for word what they were. A US player's bare number is inches; an explicit "mm/h"
  or "mm" is millimetres in either system, and a rate or drop limit is said in the player's units ("Say a rate
  up to 2.36 inches an hour."). The editor's fields whose declared unit is "mm/h" or "mm" are said, ranged and
  typed in inches an hour or inches under US, by the declared unit as "m" and "m/s" are; what is stored is
  always millimetres an hour and millimetres. Light, moderate, heavy and dBZ are unchanged. Nothing under the
  hood moves: the engine, maps, wire and logs stay SI, the wire hash stays 76462a50fa10 and the door
  fingerprint 2d28dcef761d; no stored stream or spoken line moved. Tests: the rainfall and drop sentences in
  both systems, a bare inch and an explicit mm/h typed under US, the limits in each system, and the editor's
  rainfall and millimetre fields; the weather and editor classes, the guards and the replays at four cores pass.
- Every one-off sound a body makes now follows the body for as long as it sounds: a shot's tail, a clap's
  ring, a sword's swish, a word. Before, the clap (2026-10-03) and the shot (2026-10-04) were placed on the
  body where it was when they began, and then stayed there; only a spoken line kept following its speaker.
  Now `OneOffSounds.BodyNow` is the one lookup, at the start and every frame: your own body from the
  client's prediction, anyone else's from the world, so your own sound is no longer a server step behind.
  Sound at its point on the body (`OpenFPS.Sound.BodyPoints`, once for hands, both hands, muzzle, mouth and
  hip and the points that disagree) turned with the body's yaw. Your own are `FollowsListener` with the point
  from your ears, never blocked; your echoes still come from the walls, and an echo copy never follows. Every
  maker marks `OnBody` or is in `BodySoundMakerGuardTests`' table with why it stays at its thing. The wire
  hash moves to a5bd7cd50c34 because `Speech.MouthHeight` now reads `BodyPoints.MouthHeight` (accepted), so
  the server and the Windows client deploy together; the door fingerprint is unchanged.

- The deadlock breaker of 2026-11-17 is reverted, with the traffic and people streams it regenerated. On CI,
  CrosswalkTests found a turning vehicle's corner passing 10 to 30 cm from somebody at the kerb end of a
  crossing, closer than the test allows; nobody was driven over. Walkers at a kerb look only at the traffic
  whose lane crosses their strip, so a vehicle turning past its end was not theirs to wait for. The breaker
  returns as its own traffic item, with walkers giving way to a body that will sweep the crossing's end.

- The sound library's third version, tag `library/v0.3.0` (docs/LIBRARY_CHANGES.md): everything the library gained
  since `library/v0.2.0`, for Resonance to take. Rigid bodies on Jolt (`BodyWorld`, `PieceBodies`, contacts into
  `ContactStream`), swept queries against the geometry, restitution set by the lossier body with measured floors, a
  dropped thing's own resonance by its shape, a vehicle's full brake from its tyres, the tap and the plug as two
  controls, narrow and sloped ground left out of the listener's trace, `WindModel` gone for `WindField`, Steam Audio
  pathing gone, MemoryPack 1.22.0 and JoltPhysicsSharp 2.23.0. Nothing in this entry changes a sound by itself; each
  change was noted on its own day. Wire hash 76462a50fa10, door fingerprint 2d28dcef761d.

- MemoryPack 1.21.4 to 1.22.0 in all five projects that use it. 1.22.0 fixes the string-length overflow that
  let one five-byte packet read two gigabytes past its buffer and kill the server (Cysharp's PR #477): the
  library now throws instead, and `MemoryPackItselfRefusesTheOverflowingLength` holds it to that. `WireCheck`
  stays in front as our own guard. Valid data's format is unchanged: the wire hash (91d439b602bb), the door
  fingerprint and every stored stream are as before, and no MEMPACK043 warning arose (no `DateTimeOffset`
  member is serialised).

- Steam Audio pathing removed, on Cody's decision of 2026-11-17. It never ran (the simulator was made with
  `enablePathing: false` and nothing read its answer), its probe bake was the 2026-09 stutter, and the barrier
  search and `OpeningRoutes` find every route from the map's own geometry. The option, the bake thread, the probe
  state and their bindings are gone; the native structs keep their pathing fields for phonon.h's layout, zeroed
  as they always were. No sound, render or stored stream moved; the wire hash and door fingerprint are unchanged.

- A tap and its plug are two controls (Cody's decision of 2026-11-17). E turns the tap and nothing else; Shift+E
  at a basin you face, within the tap's 1.3 m, puts the plug in or pulls it out and says "plug in" or "plug
  out". A door you face still takes the knock, and a basin you are not facing does not take the key. The plug is
  the world's: `SoundEmitterComponent.PlugIn`, appended, sent with the definition and set on the live synth each
  frame beside the tap's switch, so changing it never remakes the voice or empties the water. A sink and a
  washbasin are placed with the plug in, so the first turn of the tap fills them as before; shut, the water now
  stands until someone pulls the plug. `PlugWhileRunning` is retired; the lab's fixtures keep its timing, so
  their renders are unchanged. The wire hash moves to 76462a50fa10 (the server and the Windows client deploy
  together); the door fingerprint is unchanged. city.json is unchanged (only gen_city.py's comment moved). The
  stored emitter streams gain `PlugIn=false` on each voice's first line and nothing else.

- The scope picks out a machine somebody walks behind as a person (Cody's decision of 2026-11-17;
  docs/SPECIAL_CASES_AUDIT.md, P2). `SightKinds.Classify` reads `ModelKindTable.BodyOf` for an NPC: a model
  whose body `Walks` is a person, as a body with no model is, and a fixed machine (a riding mower, an air
  conditioner) is still not picked out. The scope aims at the entity's chest as for any person (nothing
  declares an operator offset, and the footsteps already come from the machine's own body) and calls it
  "person"; the people tracker lists it under People, not Vehicles. The city's mowers have `Named` false, so
  their machine name is not spoken. Walking into one is still the machine struck (StruckThings), not
  the soft contact of two bodies: the bump meets the collider, and the collider is the mower. No sound,
  render or stored stream moved; the wire hash stays
  76462a50fa10 and the door fingerprint 2d28dcef761d.

- The player's units, stage 1 (Cody, 2026-11-17; docs/REAL_WEATHER.md). One choice, US or Metric, US by
  default, in Settings and `/units`: US says feet, miles, miles an hour and degrees Fahrenheit; Metric keeps
  today's metres and kilometres, kilometres an hour and degrees Celsius. `UnitWords` in OpenFPS.Words is the one
  formatter, with the conversion factors named once; it also reads back a distance or speed typed in the
  player's units. The client keeps `Units` in client.json and the live `NavigationAids.Units`, Metric in code so
  tests and the stored spoken-line replays keep their words; a client puts the file's US into play and sends
  `units` (a quiet text command) when it enters the world and when Settings or `/units` changes it. The server
  keeps `UserSession.Units`, default Metric, answers `/units [us|metric]`, and `/weather` now says the
  temperature in Fahrenheit or Celsius and the wind in miles or kilometres an hour, reading `/weather wind` in
  those units. The client's sight and turn narration, passing things, tracker, pick-up lists, look-ahead, scope
  zero/range/targets/movement and the driving aids' distances, speeds and limits use it too; `/zero` is typed
  in feet under US and the scope says its zero back that way. Nothing under the hood moves: the engine, maps,
  wire, stored streams and logs stay SI. The wire hash stays 76462a50fa10 and the door fingerprint
  2d28dcef761d; every stored stream and spoken-line replay is unchanged. Tests: UnitWords 43, UnitsSetting 4,
  WeatherWind 44, CompassWords and the client aids' classes beside them.

- The player's units, stage 2 (Cody, 2026-11-18: "the editor should follow the player's units"). Every other
  sentence the server says to a player is now in that session's units: doors, people, scan, seats, occupancy and
  hands; combat's hit words, the spotter's inches and feet under a metre, and the admin gun's inspection;
  spawning's fires, lightning, walkers and trains; `/map new`'s flat ground; a composite's room; `/at`'s typed
  distance; `/detail`'s two radii and its answer; and the world's distance from a place. The world editor follows
  too: a field whose unit is "m" or "m/s" is said, ranged, stepped and typed in metres or feet, metres a second or
  miles an hour, and what is stored is always SI; every other unit (dB, Hz, kg, mm, s and the rest) stays as
  declared. Map sizes, the within filters, typed moves and nudges, "resized" words, the build and place forms
  and the editor's own distances use the setting. Map coordinates (C, `/tp`, `/edit move to`, "from (x, y, z)"
  and the position box) stay metres in both systems, and `/edit move to` is unchanged. Metric keeps its words:
  `UnitWords.Distance` gained the sentence's own number of decimals and `ShortDistance` the spotter's centimetres
  and US inches. Precipitation (millimetres an hour and drop sizes) is left as it is, waiting on Cody. Nothing
  under the hood moves: maps, wire, stored streams and logs stay SI, the wire hash stays 76462a50fa10 and the
  door fingerprint 2d28dcef761d.

## 2026-11-17

- The drop's resonance is its resonance, not a bell's chord (docs/PHYSICS_BOUNDARY.md 18.13; Cody heard round 1 on
  2026-11-17, this built 2026-11-18). Each mode's level now comes from the shape's radiation efficiency (a slender
  bar or tube in bending is a line dipole, (ka)^2/(1+(ka)^2); a free plate Maidanik's edge radiation below
  coincidence; a shell a multipole of order n), from the Hertz blow's half-sine spectrum and from the mode shape
  where it landed (near an end, seeded jitter); each mode gains the landing surface's loss by its share of the
  contact's strain energy (carpet most, concrete less, metal least). Up to twelve modes with a little roughness,
  each mode's T60 from the total loss through `PanelAcoustics.RingSeconds`, and no fixed -5 dB: the blow and the
  resonance take the impact's energy. Re-rendered the 20 shape files over round 1's (kept in
  `~/.cache/openfps-build/rings/renders/round1/`): steel bar on concrete falls 30 dB in 0.13 s against 1.96, its
  130 Hz mode 37 dB below its kHz modes; steel pipe 1.80 to 0.12 s; glass bottle 1.36 to 0.13 s with its 1-10 kHz
  modes in the tail; wooden plank 0.21 to 0.12 s and duller; plastic box 0.14 to 0.13 s; none clips and all hold
  finite samples. Every non-drop `Between` caller and every non-drop Ring and Knock render stay byte for byte, and
  the old scripted files are byte-identical to round 1's. Wire hash `dc55222e4e23` to `91d439b602bb`, so the server
  and the Windows client deploy together; the door fingerprint stays `2d28dcef761d`. Tests: ItemShapeTests 16,
  ImpactAndGlassSoundTests 17, WorldAudioEventTests 11, DroppedThingsTests 6, HeldItemTests 24, BodyWorldTests 19,
  BodyWorldAnalyticTests 31, BodyContactsTests 9, WallBumpAndNarrationTests 24, DoorSoundTests 15,
  DoorSoundPlacementTests 9, GlassKindTests 10, ReflectionAndGlassTests 14, CarWindowTests 11,
  SteelDoorSoundTests 1, FootstepTests 12 (1 skipped), FireTests 16, ScopedFireTests 6, DrivingSoundsTests 4,
  VehicleBodyTests 21, PrefabSpecTests 33, BodiesTests 19, OtherBodiesTests 15, PieceBodiesTests 13,
  StreetBodiesTests 2, BreathTests 4, MixerRateTests 9, EnvironmentWireBytesTests 4 (375, 1 skipped); the guards
  192; the replays DrivingReplay, RailReplay, MovementReplay, PhysicsCrossMachine and PeopleReplay 37 with
  `DOTNET_PROCESSOR_COUNT=4`, the stored streams, spoken lines and render fingerprint 102 with the same setting.

- Items declare a shape and a dropped thing rings as what it is (docs/PHYSICS_BOUNDARY.md 18.12). A prefab now
  gives `ItemShape` (Block, Bar, Tube, Plate, Shell), `ItemSize` and an optional `ItemWallMetres`; the item carries
  them in appended `ItemComponent` fields, and `DroppedThings.TryBody` makes its body from them (an item that
  declares nothing keeps the cube). Every shipped item prefab declares one, including the speedway's crowbar and
  torch, so no generated map changed. The dropped thing rings free by its own law: free-free beam bending for a
  bar and a tube, the existing plate law for a sheet, breathing and inextensional bending for a cylindrical shell,
  and the beam's first modes for a compact block; each mode's T60 is the existing `PanelAcoustics.RingSeconds` with
  no mounting loss. The blow's brightness is the Hertz contact of both materials, the reduced mass and the closing
  speed (`ImpactAcoustics.Dropped`); the struck thing rings as before. Every non-drop `Between` caller keeps the
  old law, and a `Ring` or `Knock` with no mode arrays renders byte for byte through the old path. AudioLab
  `--drops` adds a steel bar, steel pipe, glass bottle, wooden plank and plastic box from 1 m onto concrete and
  wood, old script beside new, each with peak, RMS, clipped samples, its predicted modes and its measured tail
  peaks; 20 files in `~/.cache/openfps-build/rings/renders/`, none clipping and all finite. Tests: 10
  `ItemShapeTests` (the laws, the wire round-trip, the old `Between`, the old renders) and the sound, drop, body,
  door, glass, fire and footstep classes beside them. No stored stream, spoken line, render fingerprint, drive,
  rail, walk, people or traffic replay moved. Wire hash `33911a144326` to `dc55222e4e23`, so the server and the
  Windows client deploy together; the door fingerprint stays `2d28dcef761d` and the door renders pass unchanged.

- Physics 16.8 change A: the sound's car brakes at its tyres' limit, not a flat 7.5 m/s² (`Driveline.MaxBrake` from
  `Brakes.Capacity(profile.Tyres.Mechanics, Earth.StandardGravity)`). The old 7.5 is named once as
  `Driveline.TunedBrakeMps2`, and the `VirtualDriver`'s and lab `Driver`'s requests are rescaled as shares of the
  tyres' limit, so every request below 7.5 m/s² is the deceleration it was. A full brake is 9.32 m/s² for a car,
  10.79 for the sports bike, 7.35 for a truck (−2 %), 30.40 for a race slick and 41.19 for the formula car.
  AudioLab `--hard-stop` (new) renders a 100 km/h stop on the pedal: the car 3.502 s over 48.69 m before and
  2.863 s over 39.87 m after; the sports bike 3.822 s over 50.56 m before and 2.897 s over 39.88 m after; none of
  the four renders clips. No stored stream or render moved (the emitter streams cruise, none brakes; the render
  fingerprint's engine only cranks, idles and holds the dyno). Wire hash `33911a144326` unchanged. The door
  fingerprint is unchanged by this change: `2d28dcef761d`, which the base already had (it moved from `3a8a8e7b91ab`
  at `69311fb8`'s edit to `OpenFPS.Materials/AcousticRegistry.cs`, whose text the door model list hashes), so no
  door render is made again. Tests: 75 run, 74 passed, 1 skipped. Renders in
  `~/.cache/openfps-build/brakes/renders/`.

- Traffic's deadlock breaker takes the same gap as any driver giving way: after `GiveWayPatienceSeconds` a
  car is let go only into a gap at least its own movement's critical headway (`JunctionRules.GapTooShort`),
  and the separate four-second imminence rule is gone (nothing else used it). A car let go is committed to
  the junction: it does not take the gap question again, so it stops only for a body in its way. The
  city's `TrafficFaultProbe`, same seeds and maps, put releases begun into a gap shorter than the car's own
  critical gap at 48 of 59 episodes before and 0 of 6 after, and breaker-caused re-holds at 841 ticks
  before and 0 after; no breaker release was stood again over the line. Junction body overlaps went 26 to
  21 and holds short at merges 294 to 287; neither is fixed here. The traffic stream and `PeopleReplay`
  were regenerated after Cody's answer, in one commit: 2 of the city's 188 traffic movers' tracks changed
  from 39 s; Alex, the door events and the square's speech moved with walkers crossing in the new gaps
  (Alex first at 892.2 s, the square at 14.3 s), while haunts, doors and the hour's speech stayed byte for
  byte. The wire hash stays `262885684b9c`.

Recent work, newest first. `git log` has the rest.

## 2026-11-17

- Physics stage 4 step 7: dropped and thrown things are real bodies, and every impact is heard from the contact
  (docs/PHYSICS_BOUNDARY.md 18.11). JoltPhysicsSharp 2.23.0 first (the 2.22.0 `MotionQuality` setter bug is fixed).
  The server keeps one `BodyWorld` a map, with the map's tiles and door leaves through `PieceBodies` (built on a
  below-normal-priority worker, four bodies added a call on the tick; the city warms in 152 ticks, worst 1.63 ms,
  and a steady tick is 0.107 ms). `/drop` lets an item go with the holder's velocity as a box of its declared size
  or of its mass and material density; its Transform follows the body and it leaves the world when Jolt puts it to
  sleep, so pick-up is unchanged. Each beginning contact at or above `ImpactAcoustics.MinimumSpeed` makes one
  `ImpactAcoustics.Between` impact, at the closing speed and both materials, the floor's from the tile it hit; the
  pair's restitution is the smaller of the two (Jolt's own combine takes the larger), so a pair cannot rebound
  better than its lossier member: concrete 0.60, tile 0.82 and mild steel 0.72 now have measured figures, wood and
  carpet have none and take the 0.1 fallback. A bounce is a second, quieter impact because it really bounced.
  `/throw` (aliases hurl, toss) throws along the look,
  pitch included, at Cross's measured power law v = 11.0 m^-0.2 (Am. J. Phys. 72(3) 305-312, 2004); 25 kg and over
  says too heavy; no key is bound. AudioLab `--drops` renders 12 drops and 2 throws beside the old scripted drop of
  each (28 files in `~/.cache/openfps-build/drops/renders/`, at the shipped hearing's level, none clipping): the
  glass bottle on concrete is 4.50 s and four impacts (0.467 s at -14.5 dBFS, 1.067 at -16.5, 1.433 at -18.5,
  1.500 at -16.8) against the old one impact at 0.000 and -14.4; on wood and carpet it is one impact, on metal six.
  The first impact's level and the item's mass and material agree between old and new. No stored stream or render
  holds an item drop (the only drops in them are raindrops), so none moved. Wire hash `33911a144326` (was
  `888f6b8368f9`; the floor restitutions edit Materials, which is hashed), so the server and the Windows client
  deploy together. The door fingerprint moved too, from `3a8a8e7b91ab` to `2d28dcef761d`: the door model
  list hashes all of `AcousticRegistry.cs`, and the floor restitutions are in it. No door model reads them (the
  render fingerprints pass unchanged), so the doors sound the same, but the shipped door renders are filed under the
  fingerprint and are made again once. Ratchets:
  engine packages 630 files (two new server systems), 10 crossings; sound boundary 0 crossings, 6,956 layering,
  355 statics, 0 unsorted. Guards: physics 79, HandsService and command classes 531, engine packages and library
  boundary 35. Hints for step 8 in 18.11. Built by DeepSeek through OpenCode.

## 2026-10-24

- The sound library's second version, tag `library/v0.2.0` (docs/LIBRARY_CHANGES.md): what Resonance asked for in
  October. Two faults fixed (a source that could silence the mix, and a parked car's DC), the barrier heard from both
  sides, a public dispose and a headless mode, sounds from a host's folder or bytes, a recording played at a place with
  a handle, a door for the host's own flat sounds with master and world volume, a muffle over the world, a horn at a
  place, and five materials (Canvas, HollowDoor, Rock, SheetMetal, TimberFloor). open-fps's own sound changes in three
  places: a sound behind a barrier bends round it from either side, walls within 3 m now colour world sounds only,
  not the interface sounds, and a car switched off no longer leaves DC in the mix. Wire hash 053dd7700918; door renders are made again.

## 2026-10-20

- Sound that starts clean, part 2: the Windows client is published ReadyToRun (`PublishReadyToRun` in the
  project when the script gives it `-r win-x64`, per-assembly rather than composite), and both clients warm the
  sound path at the login screen. `AudioWarmUp` runs on a background thread after the live mixer has started,
  renders an engine, a machine, rail, running water, fire, trees, birds, a horn, a siren, footsteps, echoes and
  reverb buses on a small made-up scene, writes to a temporary WAV file of its own and throws it away, logs one
  line, and stops when a map arrives; its acoustic worker uses the hand-rolled tracer because the Steam Audio
  simulator's native scene build is part 3a's crash. `--city-load` gains `warm=1`. Release, twelve cores,
  `repeat=2 sec=30`: load 1's worst placement pass fell from 663/692 ms without the warm-up to 201/320 ms with
  it, and the first-time cost from 553–563 ms to 84–207 ms; load 2 stayed 110–129 ms. The worst client loop
  iteration was 937–954 ms with the warm-up, of which `OtherBodies` was 686–691 ms (part 3b); the steady state
  did not change (worst pass 31–36 ms, worst loop 66–89 ms, mixer 63–67 %). What the warm-up does not reach is
  the city-sized bird survey, the echo budget, the Steam Audio scene and pathing, and `OtherBodies`' first pass.
  Several further loads crashed in the known native fault (part 3a), before and after. No sound changes: emitter
  streams, spoken lines and render fingerprints are unchanged and were not regenerated. The wire hash stays
  `a3d6f3a6ec76`, so the server and the Windows client do not deploy together, and the door fingerprint is
  unchanged (`c8fa0894bef3`). Ratchets: engine packages 10 crossings and 615 files (the new class); sound
  boundary 0 crossings, 6,655 layering, 349 statics, 0 unsorted. Guards: 51 (stream/spoken/render/placement
  thread), 52 (boundary/wire/environment/map/ricochet), 89 (voice/binaural/reverb/table/material/law), 86
  (session, footsteps, streaming), 40 (audio system/login/lifecycle/door), and 37 replays with
  `DOTNET_PROCESSOR_COUNT=4`. Built by DeepSeek through OpenCode.

## 2026-10-19

- Sound that starts clean, part 1: `OpenFPS.AudioLab` gains `--city-load`, which loads the real city as a login
  does, spawns at Brandt Court's stairwell, captures the mix and reports each second of both loads
  (`seconds.csv`, `report.txt`). Attribution adds six named parts to `AudioWorld` and renames the old
  horns+sirens part (paths, voices, ground, echoes, voice sweep, echo frame, trains/horns/sirens, birds, rain,
  cabins/retire); the five-second placement line
  names them too, and a lab-only callback and master-tap cadence measure starts and capture gaps. Three Release
  runs with `repeat=2` made load 1's worst placement pass 561/659/601 ms, of which birds were 332/411/375 ms and
  paths 85/95/95; load 2's same pass was 126/129/150 ms, so first-time cost is 435/530/451 ms. The worst client
  loop iteration was 908/944/1,100 ms, mostly `OtherBodies.Update` (841/744/764 ms). Load 1 held positions up to
  1,535/1,542/1,453 ms and the capture was 1.46–1.65 s short; the mixer peaked at 69–73 %, so the 104.5 % block
  from 2026-10-17 did not reproduce, but the stall and gap did. The instrument's unnamed remainder is 0.2 ms of
  the worst pass and 0 of the worst loop. No sound changes: emitter-stream, spoken-line and render fingerprints
  are unchanged and were not regenerated. The wire hash stays `a3d6f3a6ec76` and the door fingerprint is
  unchanged. Ratchets unchanged: engine packages 10 crossings, 614
  files; sound boundary 0 crossings, 6,655 layering, 349 statics, 0 unsorted. Guards: 51 (stream/spoken/render/
  placement thread), 141 (boundary/voice/binaural/wire/table/material/law/map/ricochet), 36 replays with
  `DOTNET_PROCESSOR_COUNT=4`, and PeopleReplay 1. Placement tests 110 passed and 4 skipped; the 3 that failed on main at 9055cd73
  were stale after the fire and woods cut and were fixed in a5883bf1. Built by DeepSeek through OpenCode.
- Engine packages stage 10, the five law moves: `Pavements`, `Haunts`, `DoorRules`, `AlexDay` and `HomelessLines`
  now live in `OpenFPS.Agents`, one commit each, and the server's hosts keep every body, seat, door and sound
  write. `Haunt.Door` is an entity id now; `DoorRules` takes the view and the outside region id while
  `DoorManners` keeps the passage, the pause and thin wrappers; `AlexDay.Leave` returns the ride or the walk; and
  `HomelessLines` took `OutburstChance` and `MutterDb` with it. The people replay's stored files, the spoken
  lines and the emitter streams are unchanged line for line, and the people and traffic replays pass with
  `DOTNET_PROCESSOR_COUNT=4`. The packages ratchet stays at 10 crossings with 614 files, and the sound survey's
  files list gained the five moved files. The wire hash stays `a3d6f3a6ec76`, so the server and the Windows
  client do not deploy together, and the door fingerprint is unchanged. Judgment calls: `Pavements` walks the
  view's boxes backwards to keep Arch's store order, because the guard stores edge numbers and route tie-breaks;
  the door wrappers build a grid-less view; and the person, player and vehicle records, and several door, region,
  portal and box fields, are still unread by these laws and stay for the next stage. Built by DeepSeek through
  OpenCode.
- Engine packages stage 10, the guard and the view: `PeopleReplayTests` now stores an hour of the city
  (3,600 s, pace 6, parking every 20 s, 23:00) and ten minutes with a player on Market Square, covering
  `HauntFinder`'s places, every door's manner and `GoingIn`, Alex's `ViewOf` and body every 0.1 s, every door
  state change and every line said. It passed three times unchanged, once with `DOTNET_PROCESSOR_COUNT=4`, and a
  local `LingerSeconds` change broke it as intended. `OpenFPS.Agents/PeopleWorld.cs` adds `IPeopleWorld` with
  the plan's person, player, vehicle, door, region, portal and named-box records, and `ServerPeopleView` fills
  them from a map, delegating the physics to `ServerPhysicsView`; `PeopleWorldViewTests` fills it from a small
  world and checks every list's order and the store facts. No law moved and no line of spoken or heard output
  changed. The wire hash is unchanged (`a3d6f3a6ec76`), so the server and the Windows client do not need to
  deploy together, and the door fingerprint is unchanged. The packages ratchet stays at 10 crossings; its files
  list and the sound boundary's gained the two new files. Judgment calls: door closing animations are stored
  without a tick because `DoorManners` pauses on `HashCode.Combine`, which .NET seeds per process; the vehicle
  record is called `VehicleView` because `OpenFPS.Sound` already has `VehicleBody`; and the plan's full record
  set stayed although the first five moves do not read the people or vehicles yet. Built by DeepSeek through
  OpenCode.
- Engine packages stage 9 finished: the last four aids now read the scene view and live in
  `OpenFPS.Accessibility` (docs/ENGINE_PACKAGES.md, stage 9). `DrivingAids` moved first, with `DrivingCues` becoming
  Accessibility's own options; `SightWatch` and `SightGrid` moved together because they are one index (the grid
  takes the marks the watch builds); `MapTracker` moved last, taking its categories from `SightKinds`. To serve
  them, the view's bodies gained the synth's running bit and every wheel's contact (surface and water), the
  geometry role (`BodyGeometry`) and the regions (a body's own name and indoors flag, and a portal's two
  regions). Nothing spoken or heard changes; the spoken-lines and emitter-stream replays are unchanged and were
  not regenerated. The packages
  ratchet fell from 287 crossings to 10, the game's own sound mapping and parking reader. The wire hash changes
  (a0961ca3e778 to a3d6f3a6ec76), so the server and the Windows client deploy together. The door fingerprint is
  unchanged. Judgment calls: the view has its own `BodyGeometry` because `GeometryRole` lives in Common; the
  driving cue takes the least grip over every wheel, as before, so the view carries all their contacts;
  `MapTracker` calls `SightKinds` directly rather than adding a category interface; and the grid and watch moved
  in one commit, against the plan's listed order, because neither can leave Client.Core alone. Built by DeepSeek
  through OpenCode.

## 2026-10-18

- Engine packages stage 6: the server's ground-probe memo (`GroundProbeMemo`, with its probe) and the count of
  door leaves (`MoverPoses`) moved from Common to `OpenFPS.Server/Core`, and Common's project no longer carries
  LiteNetLib — the server and Client.Core reference it themselves (docs/ENGINE_PACKAGES.md, stage 6). Nothing
  spoken, heard or sent changes: the spoken-lines and emitter-stream replays are unchanged and were not
  regenerated. The packages ratchet fell from 290 crossings to 287 (Common's last game references went with the
  memo). The wire hash changes (96f14841d86e to a0961ca3e778), so the server and the Windows client deploy
  together. The door fingerprint is unchanged. The Arch reference stays in Common while the physics views and
  constants do; `ScopeMath`/`ScopeSway` stay there too for now, a choice left open for Cody (both sides aim with
  them and the game has no shared project). Built by DeepSeek through OpenCode, reviewed here.
- Seven of the accessibility aids read the scene view and moved to `OpenFPS.Accessibility` (engine packages stage 9,
  part one; docs/ENGINE_PACKAGES.md): named places, stair cues, sight lines, wall bumps, UI sounds and beacon aids.
  To serve them, the view's bodies now carry their names, prefab, beacon category, team, kind and whether they roll
  on wheels, and the view lists its markers. Nothing spoken or heard changes. The spoken-lines and emitter-stream
  replays are unchanged and were not regenerated. The packages ratchet fell from 692 crossings to 290. The wire hash
  changes (babee8b45790 to 96f14841d86e), so the server and the Windows client deploy together. The door fingerprint is unchanged. Four aids are
  left: driving aids, the sight watch, the sight grid and the map tracker. Built by DeepSeek through OpenCode,
  reviewed here.
- A fire and a wood are heard from their whole extent, cut at the ear as running water is (step 5 of the extended
  sources; docs/FIRE.md 12.13). A fire's burning area is cut by the angle each piece covers, each body of fire heard
  from the pieces its ground lies in, with its roar as at most three voices over runs of the pieces and a fire's
  voices at most twelve. A wood is cut by the bearings its crowns lie on, its six boughs over runs of the pieces
  reading the wind there. A wood's middle takes a place in the voice budget and its pieces are held with it, so a
  wood is heard whole or not at all. Measured with AudioLab `--extent-walk` (new walks fire-round, car, car-out,
  big, wood), before and after from one build: level and width within 0.8 dB and 5 degrees of the old spread on
  every walk except round the burning car, which is now 1.5 dB louder from its long side than its end; most voices
  12 to 10 for the fire pit and 59 to 44 for Magnolia's thickest wood; walking away from the car, 12 places at 10 m
  and 4 at 38 m. Placement's 99th percentile at most 0.10 ms. Guards: `FireAndWoodCutTests`. The wire hash changes
  (it covers OpenFPS.Sound's sources): 10a645d69df9 to babee8b45790, so the server and the Windows client deploy
  together. The door fingerprint does not change. Built with DeepSeek through OpenCode, reviewed and finished here.
  The fire's renders are not made yet; its approved sound is meant to stand, and a render is the check.

## 2026-10-17

- A 16-bit sound made in memory and asked for as a loop loops (`FmodResourceManager.RegisterPcm`; Resonance's
  report, approved by Cody 2026-10-17). Only float ones were marked as made in memory, so a 16-bit one asked to loop
  played once: it has no file to load a looping copy from. Releasing one now forgets it too. Nothing in the game plays
  a 16-bit one as a loop today (rain's drops are one-shots), so nothing heard changes; FMOD is not in the test suite,
  so no test holds it.
- Speakers sharing a program keep one track clock (Resonance's 3.3; docs/CLIENT_NOTES.md "Speakers sharing a
  program"). A loudspeaker's program is its recording and how often it repeats, and its time is the world's
  (`IWorldClock.WorldTime`, which every client and the server agree on): every speaker of it is where that clock has
  it, heard after its own flight. A repeating line leaves every horn at the same moment on the world's clock (its
  phase a hash of the program); a voice that starts mid-line or mid-loop starts where what reaches the ear now left
  the speaker, and fades in over the budget's 80 ms (`SharedPrograms`, `SpatialEmitter.ProgramStart`, the mixer's
  join). Before, each horn was its own announcer, its first firing staggered by its id, (id % 7) x 0.9 s, and every
  start was from the top. The speedway PA's four horns (one pole, ids 1122 to 1125), measured through the mixer
  (AudioLab `--resonance-maybes track`, `old` for before): their lines left the horns 2709 ms apart, now 1 ms (read to
  the last mixed block), each heard 88.0 to 94.7 ms on by its flight. A 2.48 s loop at two speakers 40 m apart, the
  ear jogging between them for 36 s and the nearer voiced: each start against the first on the world's clock, flight
  added, 655 ms apart on the middle reading and 1049 at nine in ten; now 5.9 and 14.0, every return joined mid-loop.
  Only loudspeakers share a clock; a foghorn or a station bell that repeats keeps its stagger by id. The first line
  after load now comes at the program's turn on the world's clock, up to one interval later than the old 0 to 5.4 s.
  Guards: `SharedProgramTests` (the PA's horns say one announcement; a loop at two speakers keeps one clock through
  six handovers; a horn that loses its voice mid-line comes back 1.0 s into it; the clock's arithmetic), each failing
  with the program keyed by its horn and with no join mid-line. No wire change. The stored streams change: every
  voice gains `ProgramStart` (0 for every voice in them, none being a loudspeaker).
- The stored traffic and train tracks name each mover by its ordinal among the movers, not its entity id
  (docs/PHYSICS_BOUNDARY.md 14.4). An entity id counts every entity made before it, so Elm Park's fountain taps
  moved every car's and train's id by five and rewrote both stores with nothing else changed (8e3bc00e). A mover
  is numbered from 1 by the second it was first sampled, then by the order the world made it in; that order is
  the movers' own spawn order whatever stands ahead of them. Written again on Linux: every row of
  `traffic.tsv.gz` (11,232, 188 movers) and `rail.tsv.gz` (2,160, 24 movers) is the same apart from its key, each
  ordinal the old id's rank, and the maths line unchanged. Guards:
  `DrivingReplayTests.ThingsAddedAheadOfTheTrafficLeaveItsTrackAlone` and
  `RailReplayTests.ThingsAddedAheadOfTheTrainsLeaveTheirTrackAlone`, five unrelated entities made before the
  movers spawn; with the id key both fail at the first row (8875 for 8870). The wire hash does not change.
- A door with open air on either side is weatherstripped by rule, whatever the open air is called
  (docs/CLIENT_NOTES.md "A shut door leaks by its gaps"). A door's default gaps (`OpeningRoutes.GapsRound`) were
  the outdoor door's 0.3 mm only where the graph's outdoors node was on one side; a roof is a place with surfaces
  (`IsIndoor` false), a node of its own, so the city's five roof access doors took a room door's 3 mm and 10 mm
  undercut and passed -12/-17/-15 dB shut. A place that is not indoors is open air now (`OpeningRoutes.IsOpenAir`),
  and a door to it takes the outdoor seal; a door's own gaps still win. Selby House's roof access door, measured
  with `--path-probe` from the stair head to the roof 4.5 m out: -13.5/-16.7/-16.2 dB, now -13.5/-41.1/-38.0 (the
  low band is the wall's); its gaps -18/-17/-15, now -47/-42/-37. Surveyed: the city's five roof access doors
  change and no other door on the city, Albany or Magnolia (no other door joins a room to a place in the open air
  that has surfaces). Guards: `DoorGapsTests.AShutDoorToAPlaceInTheOpenAirIsWeatherstripped` and
  `ADoorsOwnGapsWinOverTheOpenAir`, a room and a roof terrace, each proven by breaking. The wire hash changes
  (a4934bb0ca23 to 526af64590ed); the door fingerprint does not (c8fa0894bef3); the stored streams pass unregenerated.
- The street heard indoors is traced from the street again, whichever way a map names a door's places
  (docs/CLIENT_NOTES.md "A doorway route leaves from the wall's face"). `OpeningRoutes.FieldAt` took an opening's
  first-named place to lie along its normal; the graph takes either, and most are named the other way (the city's
  480 of 514 doors, Albany's 4,717 of 6,195 openings, Magnolia's 2,115 of 2,698). For those the outdoors heard from
  indoors was traced from 2 m inside your own room rather than 2 m outside the door it comes in by, a field routed
  on through a room left the doorway from the wrong face, and what came into a room from beyond its next opening
  was measured on the wrong side of it. Each now steps out of the face on its own place's side (`Opening.Into`, from
  `ASide`). Guard: `OpeningRoutesTests.AFieldIsTheSameWhicheverWayADoorsPlacesAreNamed`, the same doorway named
  both ways; the place each field is heard from, and the routed part (4.8 dB apart broken), each proven by
  breaking. The wire hash changes (fb5a761e117d to a4934bb0ca23); the door fingerprint does not (c8fa0894bef3); the
  stored streams pass unregenerated.
- The click at the end of the patio door's run in AudioLab `--moving-echoes` was the lab's measure, not a sound
  (docs/CLIENT_NOTES.md "One-off sounds: why the echoes are as they are"). Its 54 dB frame was float dust 200 dB
  under the door against a round of digital zeros, with the copies following and left still alike; the next, 51 dB,
  was the render's own end, 87.5 dB under its peak. The measure (`TopOctaveSteps`, AudioLab, linked into the tests)
  takes no round as quieter than 60 dB under the run: after the run nothing stands 10 dB out, before or after the
  moving copies, and a ring cut while it can be heard still does. No sound changes. Found on the way and not
  changed, the models being approved: the knob, glass and push bar doors' renders stop while they still ring, a
  knob door's close up to 26 dB under its peak (todo, "Door renders that end while they ring").
- Whitecaps over open water (todo item 9; docs/RUNNING_WATER.md 15.11). Each pond and lake on the real places' maps has
  its open water beside its shore (`open_water_pond`, laid by tools/gen_osm.py; Albany 9, Magnolia 1, every other id as
  it was). The client cuts the surface inside its outline at the ear by bearings, all round from over it, and each
  piece plays the crests breaking in it: at points through it, the fetch upwind, the sea the wind raises there, and the
  share of its crests breaking by the sea's steepness (Banner, Babanin and Young 2000), more in a gust and fewer in a
  lull as the wind drift lowers the crest a wave can carry (Banner and Phillips 1974), from the world's wind field at
  each point. None under 3 m/s, and a crest too slow to fold air under breaks silently, so Albany's narrow ponds first
  whiten at about 8 to 9 m/s. Nothing steps: the law has no switch, the wind, the breaking and the sea glide, and each
  break is a cloud of hiss that rises and falls. AudioLab `--waves open`: the biggest pond on Albany from its downwind
  shore, silent at 0 and 4 m/s, 34.6 dB at 8 m/s, 41.7 dB at 12, peaking at 500 Hz to 1 kHz and 8 to 13 dB over its
  bank's lapping; a wind ramped from calm to 12 m/s and back steps no more than a steady wind's own crests. An
  outline's shore no longer counts the whitecaps in front of it. Unheard: see "Listen in the game". The maps changed;
  the wire hash does not.
- A wide creek's banks heard as their own flow (Resonance's 2.2, the idea; todo item 9; docs/RUNNING_WATER.md 15.10).
  A natural bed 1.5 m wide or more whose sites come from its bed (Oak Creek, a long drainage line) is its middle and two
  banks, each the outer fifth: by a parabolic section (Dingman 2007) with Manning's law down each vertical and the
  bank's vegetation (Cowan 1956), each bank carries 6 % of the flow at half the mean depth and 0.6 of its speed, over
  stones half the middle's size (Shields), folded into `StreamBed` so the riffles and pools apply. The banks play in each
  piece's voice as loud as each is from where you stand: beside the creek its near bank 1.3 times the piece's mean, its
  far bank 0.72. On Oak Creek after an hour of heavy rain the banks are 12 to 16 dB under the middle and brighter (-21
  dB at 250 Hz, -10 at 16 kHz against it); rendered beside it the creek is 1 dB quieter than before and a little
  brighter at its top, as wide, with the same voices.
  Rendering costs what it did. Unheard: see "Listen in the game".

- A one-off sound that moves as it plays has its echoes found and moved with it (Resonance's 2.6; todo item 3;
  docs/CLIENT_NOTES.md "One-off sounds: why the echoes are as they are"). A sliding or lift door's run is sent
  moving (`MovesTo`) and a part of the thunder is kept in its direction while you walk, but their copies off the
  walls stayed at the images of where they began, so the sound seemed to stay with them. Each copy now knows which
  it is, and while its sound moves the searches that placed it are made again from where it is (0.1 m on, at most
  twenty times a second, one moving sound per update): a copy still answered glides to its new image, level and
  colour; one no longer answered fades and plays on silent. AudioLab `--moving-echoes`: 1 Elm Street's patio door
  heard from its living room, the west wall's copy turns 1.1 degrees with the run and fades as the handle passes
  behind the jamb (it stood still); a ring carried 12 m past Selby House's south wall, the wall's copy sweeps 46
  degrees with it (it stood at its start). No clicks in the capture's top octaves while it moves. A search costs
  what the sound's first one did, 0.5-2.7 ms; nothing for a sound that stays. Swinging doors are heard from their
  shut leaf and do not move, so nothing changes for them; no vehicle sends a one-off that moves. No render
  changes; the wire hash does not change.
- The city's stair doors are fire doors sealed against smoke (Cody, 2026-10-17): 3 mm round and 3 mm under, where
  a room door has 3 mm and a 10 mm undercut. A map sets a door's gaps where it places it now (`DoorGapMetres` and
  `DoorUndercutMetres` on a map entity, over its prefab's), so the same steel door keeps the default at a roof
  access, the terminal's front entrance and the hangar's back door; gen_city's `door(..., gaps=FIRE_DOOR_GAPS)`
  for the 37 stairwell doors, and city.json regenerated (only those doors changed). Selby House's stair door shut
  passes -13/-19/-16 dB (was -12/-17/-15); the corridor heard in the lobby through it -13.5/-18.6/-16.4 (was
  -13.5/-16.7/-16.0; the low band is the wall's). The wire hash changes (67aba2280a74 to fb5a761e117d: the map
  entity's two fields are in OpenFPS.World); the door fingerprint does not.
- A doorway route leaves from the wall's face (Resonance's 1.2; todo item 4; docs/CLIENT_NOTES.md "A doorway route
  leaves from the wall's face"). A door's opening was centred on its leaf and made half the wall deep either side of
  it, so with the leaf hung at one face of a thick wall the far room's leg started inside the wall and a leg slanting
  round the corner paid the jamb: a 0.3 m brick wall with its door open, heard round the corner, -44.0/-45.3/-58.7
  dB against -37.4/-40.1/-42.0 with the leaf at the middle. The opening is measured from the jambs' own faces now:
  in the middle of the wall, as deep as the wall, what stands in it measured through the whole depth
  (`OpeningRoutes.Derive`, `MeasureContents`). The leaf at a face is heard as at the middle (-37.4/-40.1/-42.0 at
  that spot, open; shut, within 1 dB at four spots in a 0.11 and a 0.3 m wall), and a shut leaf at a face is still
  charged its leaf and its gaps. A leg leaves the doorway from the face on the side of the room it runs through
  (`Opening.ASide`, from the sides the graph checks), not the side its far end lies on, and steps straight out of
  that face: a sound beside a small room, heard in it through its open door, came through the small room's wall,
  -29.0/-37.6/-65.5 dB, and comes in at the door now, -10.6/-16.9/-25.1. No map hangs a leaf at a face today (the
  city's 514 doors, Albany's 1,916 and Magnolia's 1,324 are all within 1 cm of their walls' middles), and the
  stored streams pass unregenerated. The wire hash changes (039f03ff964f to 67aba2280a74); the door fingerprint does
  not (c8fa0894bef3).
- A machine's front outlet or cabin path stopped and started again under its id no longer leaves the engine's own
  voice carrying its share beside the new one (Resonance's 3.2; todo item 1; docs/CLIENT_NOTES.md "A voice that
  reads another's"). The old tap gave its share back when it was let go and again when it was released, up to
  250 ms after the new one took it, and the hand-back cleared a flag: the front and the cabin path were heard twice
  from two places, 4.3 dB up at 20 m/s. The engine now counts its taps, and each tap takes its share once and gives
  it back once (EngineTapState.Take and HandBack). A tap faded out and wanted back before its fade ended takes its
  share again; it used to play nothing for the rest of its life. A voice that reads another's synth (a front outlet,
  a cabin path, an engine's echo or borrowed voice, a fire's or a wood's outer place) follows the live voice of the
  id it names: with the engine restarted under its id the front outlet went on reading the released one, and with a
  fire's middle restarted its outer places burnt on after the fire was put out. AudioLab `--resonance-maybes outlet`:
  every restart delay was undone up to 200 ms after the stop, now none; the engine's own voice after the swap
  -40.7 dBFS against -40.5 for the control (it was -36.2). Running water's outer places already read one synth per
  feature and needed nothing. Heard only in the quarter second after a restart; nothing else changes. The wire hash
  does not change.
- A shut door lets through its gaps (Resonance's 1.1; `DoorGaps`, docs/CLIENT_NOTES.md "A shut door leaks by its
  gaps"). A shut leaf passed only what its weight let through: Selby House's flat doors -18/-27/-55 dB, its stair
  doors -13/-48/-59. Each shut door's gaps are added to its doorway now, as Gomperts' slit (Acustica 1964 and 1967)
  with a narrow gap's friction (Stinson 1991): 3 mm round and a 10 mm undercut between rooms, 0.3 mm round a door to
  the outdoors, or the door's own (`DoorGapMetres`, `DoorUndercutMetres` on a prefab; the lift door declares EN
  81-20's 6 mm). The flat doors pass -14/-16/-16 dB, the stair doors -12/-17/-15, the glass front door -18/-27/-32
  (was -45 in the high band). A sound in Selby House's corridor heard in flat 00B through its shut door: -17.6/-16.4/
  -15.6 dB, was -17.6/-27.3/-54.7; the corridor's reverberant field in the flat -31.2 dB, was -42.2, and in the
  stairwell -29.7, was -61.4. A door's own render does not change; what passes it shut does. The wire hash changes
  (`PortalComponent` gains the two gaps; 635768b546d4 to 039f03ff964f); the door fingerprint does not.
- The sound library's first version, tag `library/v0.1.0` (docs/LIBRARY_CHANGES.md, docs/SOUND_LIBRARY_BOUNDARY.md
  section 22): what the stack holds, what a host gives it, the native libraries, and for a host moving from a copy
  of the code the old to new namespaces and the traps. Nothing heard changes.
- The engine packages under the library follow their projects' namespaces too (docs/SOUND_LIBRARY_BOUNDARY.md
  21.1): `OpenFPS.Schema` (was `OpenFPS.Common.Editing`), `OpenFPS.Materials`, `OpenFPS.Physics`,
  `OpenFPS.Environment` with `.Water` (was `OpenFPS.Server.Water` and `.Systems`), and `OpenFPS.Models` with
  `.Editing`, where they were `OpenFPS.Common`; no file of the library or the packages uses `OpenFPS.Common` now.
  The lab's 66 spikes that still declared the runtime's old namespaces are in `OpenFPS.AudioLab.Spikes`. Inside
  `OpenFPS.*` the name `Environment` is the namespace now, so 274 uses of the runtime's class are written
  `System.Environment`; the voices' embedded lines are named `OpenFPS.Models.Speech.*`. Namespaces, usings and
  qualifiers only, in six commits, every reference bound to the same type before and after; nothing stored a type
  name, and nothing a player hears changes. The wire hash changes (f82572c7167e to 635768b546d4) and the door
  fingerprint with it (ce77e122e30b to c8fa0894bef3: the door renders are made again once).
- A creek, drainage run or shore laid along a line is in every tile its line crosses, as wide as its bed. A tile
  held its line only where the line's middle was, so a client holding only the tile a run's far part lies in had
  no water beside it (on Albany and Magnolia, where the maps are streamed by tile). `WorldStreamingTests` walks
  every line source across its width and holds each tile it crosses (1,177 on Albany, 1,647 on Magnolia). By the
  far part of such a line you hear its water now; nothing else heard changes. The wire hash does not change.
- The sound library's namespaces follow its projects (docs/SOUND_LIBRARY_BOUNDARY.md decision 6, section 21):
  `OpenFPS.Geometry`, `OpenFPS.Acoustics`, `OpenFPS.Sound` (with `.Hearing` and `.Core.*`), `OpenFPS.Native.Platform`
  and `.SteamAudio`, and `OpenFPS.Audio` (with `.Core`, `.Fmod`, `.SteamAudio`, `.Acoustics`, `.Data`), where they
  were `OpenFPS.Common`, `OpenFPS.Client.AudioEngine.*` and `OpenFPS.Client.Core`. FMOD's wrapper keeps `FMOD`; the
  engine packages keep theirs. Namespaces and usings only, in five commits, every reference bound to the same type
  before and after; nothing stored a type name, so every saved file loads as before, and nothing a player hears
  changes. The wire hash changes (4f5934038d29 to f82572c7167e) and the door fingerprint with it (f401bda46391 to
  ce77e122e30b: the door renders are made again once).
- Resonance's list of 2026-10-17 (what its copy of the sound fixed) tried on open-fps. Three faults reproduce
  and wait in todo.md: an engine's voice swapped under its taps carries their share twice for about 250 ms; a
  doorway route leaves from inside a thick wall when the leaf hangs at one face; speakers sharing a program have no
  shared clock. Five do not, and guards now hold them: flush joints and a shut leaf are no way round; a point in a
  room's corner is in its room; a cut line's pieces are placed every frame; no recording is held past its end; FMOD
  closes with sounds still opening. AudioLab `--resonance-maybes outlet|overdue|close`. Tests and the lab only:
  nothing a player hears changes.
- Running water heard from the whole of itself, steps 2 to 4 (docs/RUNNING_WATER.md 15.6 to 15.8; the wire hash
  changes: a source can carry a line, `SoundEmitterComponent.Line`). The mapped creeks are voiced where the map
  draws them: Oak Creek on Albany was silent (-105 dBFS on its bank, the nearest water 57 m off) and is -56 dBFS
  dry and -43 dBFS in heavy rain, one source along each part, its water from the ground's drainage and its bed's
  width, its stones gathered into riffles between pools every five to seven widths. The drainage is heard as
  whole runs (Albany's 3,300 voices of 20 m are 1,142). A pond's or lake's shore is one source along its whole
  outline, each piece with its own fetch and wind sea (the level along a pond swings 0.4 dB where it swung 4.2);
  a river's edges have the `river_bank` shore. The Elm Park fountain is placed once and heard from where each
  of its waters lands, the rim jets near the kerb, and is one voice from about 80 m. Albany's, Magnolia's and the
  city's maps are regenerated.
- No voice stops with a click (docs/CLIENT_NOTES.md "A voice is never cut off"). Every way a voice is let go (the
  budget dropping a one-shot or giving up a voice, the registry's stops and retires, an owner's stop, a voice
  replaced, leaving a world, the binaural pool) ended in the mixer stopping the channel outright, a step the size of
  the voice itself; now the voice is faded from wherever it is to silence over 80 ms by the channel's own fade points,
  one straight line, and the mixer stops it two blocks after. The budget's fade is that line too (it was drawn a
  mixer block at a time, with corners 47 dB under the voice). Leaving a world cuts what is left under the world's
  floor, now 80 dB down; closing the program fades the master first; travelling to another map fades the world out
  as a logout does. Measured with AudioLab `--stop-clicks` (a tone let go by each of fourteen paths; `old` for before):
  the step at the end 0 to 58 dB under the tone before, 72 to 80 dB under after. The wire hash does not change.
- The binaural pool goes by how loud a voice is at the ear, not who asked first (docs/CLIENT_NOTES.md "The binaural
  pool"). On a busy street other people's footsteps 140 to 180 m off held up to 70 of its 160 stages while a horn,
  the raindrops at your feet, birds and nearer steps were refused and never played, the budgets gave up machines
  and borrowed cars for want of stages, and every reverb bus kept a head while four at most were heard. Now a
  one-shot more than 40 dB under the loudest voice playing is not started, a voice takes a stage only while it is
  louder than the quietest holding one once the pool runs low, the quietest are let go (faded over 80 ms, then
  stopped) to keep 24 free, and a reverb bus holds its head only while heard, before any voice. Measured with
  AudioLab `--busy-street` (the city's own traffic, walkers and trains through the whole client; `rule=old` for
  before): refused 307 to 0, free at least 0 to 27, the mixer 91 % to 71 %, the budgets no longer shed for the pool.
  `--busy-street cost`: a stage costs 22 us a block (0.1 % of the mixer). `--busy-street handover`: a voice let go
  ends with no step. The wire hash does not change.
- Library stage 7, the client's audio system split (docs/SOUND_LIBRARY_BOUNDARY.md 20). Nothing a player hears
  changes. What turned the world's entities into sounds is the sound library's now, `AudioWorld` in `OpenFPS.Audio`:
  each frame the client hands it the world and a table of the sources in it (what each is, where it is, where its
  sound comes out), and it decides what gets a voice and places it, as before. The client's side,
  `ClientAudioSystem`, fills the table from what the server sent, says where you are, runs the game's own sound
  features (the beacons, the driving aids) at the same moments in the frame, and names the place you stand in. The
  one-off sounds the server reports (doors, shots, speech, thunder) and the birds are the library's too; the client
  decodes the server's events for them. The voice budgets' variables (OPENFPS_ENGINE_VOICES and the rest) and
  OPENFPS_AUDIO_DEBUG work as before. The wire hash does not change.
- Your own room's reverberation is binaural again after walking in from a busy street. A room's reverb bus takes
  a binaural voice for its head only above the direct sounds' reserve; made while traffic and rain held the rest
  (Selby House's lobby), it had none and stayed 3D, and FMOD's panner folds a 3D bus's two channels into one even
  at a 3D level of 0: the clap's and the door's tail came out the same in both ears (0.98 to 1.00 between them).
  A bus with no head now passes its stereo through (2D) unless it is another room heard from outside, and takes a
  head once a voice is free. AudioLab `--clap-city [busy[=hold]]`: your own clap in the lobby through the whole
  client path. The code was the same on 2026-10-13 (d0116bb5); what set it off was the pool running dry outdoors.
  The wire hash does not change.

## 2026-10-16

- Package stage 5, Agents, the laws (docs/ENGINE_PACKAGES.md, stage 5 as built). Nothing a player hears, sees or
  is told changes. What drives things is a project of its own, `OpenFPS.Agents`: the racing line and the driver
  steering to it, a vehicle's tour of lanes, an aeroplane on its runway, how hard a driver works a train or an
  aeroplane, and traffic's laws, taken out of the server's traffic system: the gap to the car in front, who goes
  first at a junction, where a walker crosses and who waits, a route's stops, the street's random events and
  which lines fit which moment. Each takes what it reads as values (the roads, the water on them, positions); the
  server steps them as before. The driving cues' planner moved to `OpenFPS.Accessibility`, the last of stage 7's
  files. The surveys' reader now sees three projects' references it missed. The wire hash changes, so the
  server and the Windows client go out together.
- Package stage 8, Editor (docs/ENGINE_PACKAGES.md, stage 8 as built). Nothing a player hears, sees or is told
  changes. The world editor's model is a project of its own, `OpenFPS.Editor`: the kinds it edits, the model
  and map versions, a map's edits laid over its data, a placed thing's settings and running state, and the
  dialogs and forms a head draws. The editor's catalogue of kinds is `EditorKinds` now, not `ModelCatalog`. Its
  prefab kind reads World's prefab files, and the overlay is handed the map's data and how the editor lays a
  setting, a route and a parked vehicle. The wire hash does not change.
- Package stage 3, Environment (docs/ENGINE_PACKAGES.md, stage 3 as built). Nothing a player hears changes.
  The weather, the water on the ground and the roads, and fire are a project of their own, `OpenFPS.Environment`:
  what falls and its drops, the storm's strikes, the air's layers, the waves a wind raises, the rain running off,
  the ground's hydrology and drainage, the water on the roads, and what burns and how it spreads. It sits on the
  physics and the materials and below the sound, which reads it. Each world keeps its own ground water and soil
  (two worlds in one process shared one before), and the air outdoors is one value (`OutdoorAir`) that thunder,
  bullets and a driven car read. No byte on the wire moved. The wire hash changes, so the server and the Windows
  client go out together.
- Library stage 6's second half (docs/SOUND_LIBRARY_BOUNDARY.md 19.7 to 19.12). Nothing a player hears changes.
  The sound's runtime is a project of its own, `OpenFPS.Audio`: the FMOD mixer and its voices, Steam Audio, the
  acoustic worker, the facade, the voice manager, the bank, the door render cache, the placing thread and the rain
  round the listener, moved unchanged out of the client's core, which is now its host. It references no game
  project. Where a sound comes out (`AudioEmission`) is the sound models'. The wide sources' switches (including
  the A/B, OPENFPS_EXTENT_RULE=middle, which still works) and the cabins' paths are one audio world's options
  (`AudioWorldOptions`), and where the bank and the door renders are is the client's to say (`AudioDataPaths`);
  the folders are the ones they were. The wire hash changes, so the server and the Windows client go out together.
- Package stage 4, World (docs/ENGINE_PACKAGES.md, stage 4 as built). Nothing a player hears, sees or is told
  changes. Maps and the one world are a project of their own, `OpenFPS.World`: the map, prefab and composite
  formats, roads, tiles, laying the terrain, what covers the ground for the rain, and the world's tiles with
  OpenStreetMap, Overture, the elevation survey and the land cover. It knows nothing of entities: the server
  makes the terrain, a tile's ground and the prefabs into entities, and names every folder the world is read
  from (`WorldRoots`). No byte on the wire moved, and `city.json` and both places' maps regenerate byte for
  byte. A map the server saves no longer writes a scale under its spawn. The wire hash changes, so the server
  and the Windows client go out together.
- Six tests of the acoustic worker failed whenever OPENFPS_STEAMAUDIO_TESTS was set, and a wider run's test
  host once crashed: xUnit builds every test's attribute at discovery, so the opt-in tests' resolver loaded
  phonon for the whole run, and every threaded acoustic worker in it started Steam Audio. A lab lever
  (`LabLevers.WithoutSteamAudio`) keeps one world's worker on the hand-rolled tracer; the tests of that path
  and the whole-client harness set it, so they hold on any machine. Nothing in the game sets it, and nothing
  a player hears changes.
- Running water is heard from the whole of its line (Cody: "a sound source should have its sound be the entire
  area of the sound source"; docs/RUNNING_WATER.md 15). A creek, ditch, rivulet or gutter is cut at the listener
  into pieces of equal angle, small beside you and long far along it, at most twelve a voice, out of the 36 place
  voices; each piece plays only the events that happen in it and is as loud as what it holds by the mixer's law.
  The gain that held every 20 m stretch to the power of its middle is gone: walking 1.5 m beside a creek on
  Albany the level swung 10.4 dB every 20 m and now drifts 3.3 dB as its stretches' water does; a shore 2 m back
  swung 4.2 dB and now 0.7; the city's gutter is flat along its length (3.5 dB quieter opposite its middle,
  3.5 louder at its ends). Trees, the fire pit and the fountain's taps move under 0.4 dB. A new instrument,
  `AudioLab --extent-walk`, walks the real maps (with `rule=middle` for the old rule, or `OPENFPS_EXTENT_RULE=middle`
  in the game), and a new guard, `ExtentWalkTests`. The wire hash does not change; one stored stream
  (places_and_woods) does.
- Library stage 6's first half, the world input (docs/SOUND_LIBRARY_BOUNDARY.md 19). Nothing a player hears
  changes. The sound reads the world through one view of its own (`IAcousticWorld`: the triangles, the rooms, the
  air, the things with boxes and the door leaves), which the client's snapshot fills; the acoustic worker, the
  tracer, the routes through openings, the cabins, the vehicle shadows, the engines' echoes, the Steam Audio
  scene and the rain take it. The occlusion and the room a point is in are asked of the library (`AcousticRays`),
  the one-off sounds' room echoes are planned there (`RoomEchoes`), and a talker's voice is decoded by a decoder
  the client hands it. No library file names a game type now (358 references to none). A test holds the view
  still while the world moves on, as the worker needs. The wire hash changes, so the server and the Windows
  client go out together.
- Physics stage 3 (docs/PHYSICS_BOUNDARY.md 17). The server and a client ask the same question of the world
  each has (`IPhysicsWorld`): the floor under a body counts what moves on both sides, the server remembers
  only the floor of the same point, and both gather what a body can walk into in one order. Standing on a
  parked car or a bus's roof the client no longer falls a centimetre a tick and is pulled back (it was 39 mm
  the first tick on the parked car's roof, 11 mm each after), and footsteps there are on the car's own
  surface on both sides; nowhere else did any walk move. A player's standing or falling is sent (two bits of a state, no
  bytes), so somebody else's jump no longer steps in mid-air at its top. Contacts are a stream each tick; a
  diagonal into a square corner bumps both walls whichever way round they were built. A driven car's
  mechanics are the physics' `VehicleStep`; every drive is what it was. The wire hash changes, so the server
  and the Windows client go out together.
- Package stage 7's clean half finished: the listening-level calibration (/listening) is in
  `OpenFPS.Accessibility`, playing its cues through `IUiCues` as the lists do; Accessibility now references
  Models and Sound. Nothing a player hears or is told changes, and the wire hash does not.
- Library stage 5's rest (docs/SOUND_LIBRARY_BOUNDARY.md 18.8). Nothing a player hears changes. The world's air
  (`Atmosphere`), the mixer's rate, how a world is heard (`HearingSettings`: /levels, /ear, /listening), the
  console's levers (`MixSettings`: /tail, /copies, /echoes, /cabin, /valveflow, /enginedetail), the voice chat's
  streams and the microphone's ring, and the lab's levers (`LabLevers`) are the mixer's, where they were statics
  every world shared; the host reaches them through its facade. 50 of the library's statics are gone (393 to
  343). The wire hash changes, so the server and the Windows client go out together.
- The air's stir comes from the air (docs/CLIENT_NOTES.md, "The air's stir from the surface layer"; Cody
  approved). A far sound's rise and fall and the depth of a shadow read how turbulent the air is near the
  ground, which was the thunder's fixed judgement, so on the stillest night a far sound's treble swung 3 dB. Now
  it is the surface layer's: the wind's swings from the friction velocity and the temperature's from the
  heat the ground gives or takes (Panofsky and Dutton; Kaimal and Finnigan), the eddies as big as the way is
  high. Still air swings nothing; a calm clear night's middle band swings a third as much (0.4 to 1.4 dB at 150
  to 600 m); a sunny afternoon, a breeze or a wind as much as before or more, and a shadow there keeps 4 to 6 dB
  more of its middle and top. Thunder keeps its own stir and is unchanged; the ground's coherence keeps 5e-6,
  since the weather's would move a lawn's middle band up to 4.5 dB at 100 m (a question for Cody). No message
  changes; the wire hash does (Acoustics and Sound are in it), so the server and the Windows client go out
  together. The stored streams do not change.
- Package stage 2, Models (docs/ENGINE_PACKAGES.md). The catalogue of what things are (machines and their
  parts lists, the models a map can name, the one table of kinds and their fields for the editor, the
  vehicle as the editor stores it, which glass a pane is, the voices, scopes and rounds) is a project of its
  own, `OpenFPS.Models`, above the sound and the physics. The sound no longer asks it anything: whoever makes
  a voice that names another preset (a train its horn, a mower its engine) hands it in. The registries are
  one catalogue instance, with the static classes in front of it as before, and the voices' tables are built
  once. Nothing a player hears changes, and every model and parts list written out is the same byte for
  byte. The kept door renders are made again once. The wire hash changes, so the server and the Windows
  client go out together.
- Clay and leaves are named underfoot: open clay ground is "clay" and foliage lying on the ground "leaves", where both
  were "outside" (Cody, 2026-10-16). No map lays either as ground yet, so nothing heard changes.
- The wind's direction comes from the weather (docs/CLIENT_NOTES.md, "Where the wind comes from"; Cody: "wind
  sound should actually follow the wind directions, not random"). Each front blows from round a prevailing
  west-south-west, turned as a depression turns it (rain backed 60 degrees, a storm veered 45, snow veered 60, a
  fair day not at all), and the day turns it ten degrees either way, veered most at 14:00; nothing about a
  direction is drawn, and the server sends it as before. At a place the wind field's own eddies swing it either
  side, four fifths of the gusts' strength, carried as the gusts are: the ears hear the wind move from ear to ear,
  the far sounds' bending feels it, and the server's fire spread now reads the same carried pattern as the clients.
  Still air does not swing. `/weather` says where the wind is turning to while a front brings it round. Trees
  +0.8 dB in a 4.5 m/s breeze, fire and fountain within 0.7; a far sound straight across the wind swings
  several decibels more past 300 m. No message changes, but the wind field is in the wire hash, so the hash
  changes (the server and the Windows client go out together); the stored streams do not change.
- Snow, ice, oak, pine and maple have names underfoot (docs/MATTER.md 2.4), as Cody approved: "snow", "ice" and,
  for the solid timbers, "boardwalk" as plain wood is, where each was "outside". Plywood and MDF are sheets that
  do not lie open to the weather and have none. No map lays any of them as ground yet, so no walk's lines change.
- The glass's landings fall through the one air, 1.204 kg/m³, where they kept their own 1.2 (docs/PHYSICS_BOUNDARY.md
  16.6; Cody approved). An annealed pane's landing re-rolls: each of the game's variants moves up to 5.6 dB in an
  octave band, their mean over 64 variants within 0.46 dB; the break, a hole and a tempered landing move 0.03 to
  0.13 dB. The guard's one waiting line went. The wire hash changes, and the door renders are made again.
- The city's roads are dense asphalt, Nord2000's class H (200,000 kPa s/m²), where they were G's 20,000, "most
  normal asphalt" (docs/CLIENT_NOTES.md, "The ground by its impedance"; Cody chose H). A gutter, a drain's grate
  and a runnel heard along Foundry Street lost 2 to 10 dB of their top at 25 to 200 m to the road; now at most
  0.2 dB. A car heard along the road is the same to 0.05 dB within 50 m and keeps up to 0.4 dB more of its top at
  200 m. No stored data changes; the wire hash changes, and the door renders are made again.
- The accessibility interface's first half in a project of its own (docs/ENGINE_PACKAGES.md, stage 7):
  `OpenFPS.Accessibility` holds the keys the game knows, the speech output, the beacons' categories, the
  coordinates as a player reads them, the painted lines from the driver's seat, the turn narration, a zone held
  before it is said, the driving cues' sounds, the spoken lists and what each interface sound means. It uses
  nothing else of the game's; the words for where something is from the way you face ("in front", "left
  behind") went to `OpenFPS.Words`. Nothing a
  player hears or is told changes: the moved files are as they were, and the spoken-lines replay passes
  unchanged. The wire hash changes, as four of the files left it, so the server and the Windows client go out
  together.
- Sound bent by the wind and the air's layers (docs/CLIENT_NOTES.md). The air's layers near the ground come
  from the sun, the cloud, the hour and the wind (Monin-Obukhov; Holtslag and van Ulden), and over water from
  the air against the water; the server sends the day of the year. Every voice in the world is bent by the
  wind where its way's middle is, gusts and all: upwind or on a sunny afternoon a far low source goes into
  shadow, the treble first (Harmonoise's curvature, Fleagle's edge, the creeping wave, held 20 to 30 dB down
  by the stir); downwind or on a clear night its ground bounce comes in steeper and a lawn cancels less; past
  100 m it rises and falls with the stir. A car's exhaust 300 m upwind of a 4.5 m/s breeze on a sunny afternoon
  loses 13/27/29 dB (low/middle/high); downwind it keeps 1 dB more of its middle. Still neutral air bends
  nothing inside 700 m. Thunder unchanged. Stored streams: one new field, false everywhere. The wire hash changes.
- Friction and restitution in the material table (docs/MATTER.md 2.4): static and sliding friction and the
  coefficient of restitution, each the material against itself, with their sources. 22 materials have a friction
  and glass a restitution; the rest are left empty rather than guessed. Nothing reads them until physics stage 4, so nothing heard changes.
- Materials are told by what they are, not by their names (docs/ENGINE_PACKAGES.md, stage 1). Five places decided
  by a material's name: the place's name underfoot, the driving aids' road, the rain's canopy, the editor's windows
  and a shape's glass, and a struck fence's pale. Each reads a property of the material table now, so a material
  that has the property gets the behaviour whatever it is called. Every material answers as it did but laminated
  glass, which is glass, and an alias answers as its material ("Steel" underfoot is metal grating). A guard keeps
  new name tests out. Nothing heard changes; the wire hash changes, and the door renders are made again, the same.
- Physics stage 2, one gravity and one air (docs/PHYSICS_BOUNDARY.md 16.6). Gravity is one number,
  9.80665 m/s² (`Earth.StandardGravity`), where it was written 44 times, 40 of them 9.81; and a map's own
  gravity is what everything on it falls, rolls and flies by on the server: drops, falls, bullets, slugs,
  driven cars and traffic, not the walk alone. Air's density is one law, from the air's temperature and
  pressure (`Air`, moved into the materials): the heard laws take 20 °C's 1.204 kg/m³ where they wrote 1.2
  and 1.21, thunder its own air's, and a driven car its map's air. The walk falls a hair slower, traffic and
  trains move by millimetres to a car length where a decision falls a tick later, and every sound moves
  by no more than 0.16 dB in an octave band, mostly a few hundredths, but where landings re-roll: a spray of
  sand off a bullet's strike (0.4 to 0.7 dB in its faint low bands, with the gravity) and the glass's
  landings, which keep their own 1.2 until Cody decides. The wire hash changes, so the server and the Windows client go out
  together.
- The ground by its impedance (todo, "The ground reflection, done properly"; docs/CLIENT_NOTES.md). The ground's
  materials carry Nord2000's flow resistivities, and a voice's ground is judged as a spherical wave off a
  Delany-Bazley impedance with its ground wave, in each of the voice's bands. The copy Cody approved is unchanged;
  where the real ground carries less than sound and copy, the band is brought down to it. A car's exhaust 0.3 m
  over Elm Park's lawn loses 2.2 dB of its middle at 25 m, 6.8 at 50 and 9.4 at 100; roads within 0.6 dB, concrete
  and water as before. On the maps: sources at the ground on grass (rain's rills, runnels, downpipes) lose 8 dB of
  their middle at 25 m; the train beyond Elm Park 3 to 4 dB at 100 to 170 m; garden mowers 7 dB at 100 m; the
  fountain's low taps 3.6 dB across the lawn. Stored streams: three new fields, all zero.
- The threads that render ahead of the mixer treat subnormal numbers as zero (docs/AUDIO_QUALITY_2026-10-06.md,
  row 14). A resonator or a glide ringing down to silence sits on numbers too small to be normal, and an
  Intel processor works on those about a hundred times slower: a door once took seven minutes. The render
  pool's workers and the door prewarm threads flush them from their start, and a one-off sound's render, a
  loudspeaker's and a voice's build flush them while they run (`FlushToZero`: glibc's fesetenv on Linux, the
  C runtime's `_controlfp_s` on Windows). FMOD's mixer thread already did, so the ground reflection, the
  near-wall copies and the all-passes, which run there, were never slow. Measured on AMD with AudioLab
  `--subnormals`: a bell ringing down renders two to four times faster flushed, and the engines no faster.
  No model was touched and no stored render changes: the seventeen fingerprint renders are the same to the
  bit made flushed, the doors included, whose floor (`DoorPhysics.Rest`) stays. The wire hash does not change.
- `FireTests.NothingAllocatesWhileAFireBurns` no longer fails now and then on GitHub's runners. Three
  times in 42 runs a fire's four measured seconds counted bytes on the test's thread there, each time a
  different fire and a different number: the crown fire 5,784, the fire pit 3,480, the burning car 8,128.
  Every run here gives 0, at 4 cores or 12, Debug or Release, with the whole shard around it. The same
  fire with the same seed replays the same code at the same samples, so an allocation of its own comes
  back in a second one; something that happens once in a process does not. A fire that allocated is now
  burnt again, up to three times, and fails only if every one allocates; the methods the runtime compiled
  on the thread meanwhile are logged with it. Tests only: nothing a player hears changes.
- The spoken-lines replay drives (docs/ENGINE_PACKAGES.md, stage 0). A third scenario, `garage_drive`: in
  the hatchback parked in the city's garage, out onto Main Street and right at Central Street with the
  indicator on, then out of the car, with the server's half scripted by hand. Its list holds what the road
  says and every driving cue by tick, so package stage 7 cannot move the driving aids and change them. A new
  test also holds that walking into a wall knocks on it, in the wall's own material. Tests only: nothing a
  player sees or hears changes.
- Physics stage 2, the ricochet (docs/PHYSICS_BOUNDARY.md 16.5). Whether a round skips off a face, how it
  leaves and how the tumbling slug flies are the physics' now (`RicochetLaw`); the sound's `Ricochet` keeps
  the whine. A new guard, the ricochet table (`RicochetTableTests`), holds every weapon's round off every
  kind of face and half a second of its flight after; stored before the move, it passes unchanged, so
  nothing a player sees or hears changes. The wire hash changes, so the server and the Windows client go out
  together.
- A door's jamb is not a wall. The near-wall copies took any surface a probe met within 3 m as a whole
  wall, so standing in a doorway put a copy of everything at each ear off the jambs and the head. Each probe
  now looks again across the surface it met, on its plane, half and a whole first Fresnel zone each way, and
  its copy is as whole as the surface there (docs/CLIENT_NOTES.md, "The near-boundary reflection"). A wall
  stays whole however it is built and however the head is turned; the set's budget is still taken on whole
  walls, so a copy only ever gets quieter. Marlow Tower's front entrance: the copies were 4.4 to 5.7 dB over
  the lobby's, now 2.4 under to 2.9 over. Rooms unchanged: 3,820 of 3,837 standing spots and headings.
  Found in Resonance's copy (a shop's open doorway).

## 2026-10-14

- No rush into the tail stepping out of a small room. The late field's answers, and the distance law
  fitted to them for the sources it did not trace, were used for three seconds wherever the listener went.
  In a small room the law is 0 (a far source rings as loud as a near one); the moment the listener stood in
  the open air, every source out there took it and was sent at full into the tail until the first trace
  from outside. Found in Resonance's copy beside a shop's open doorway on a busy highway: 10 to 13 dB over
  the whole mix for a sixth of a second. Each answer now carries the place it was traced for, and is used
  only while the listener is in that place; until the new place is traced, the stand-in. Nothing changes
  while the listener stays in one place.
- A one-off sound's copies are heard only while the way from where they came off is clear (docs/CLIENT_NOTES.md,
  one-off sounds). They were found for where the listener stood as the sound began and never again, so a long
  one, a telephone's ring, was heard in full by its copies from behind a wall or through a door shut on it.
  Each copy is faded out while something solid stands between its last surface and the ears, looked at again
  when the ears move 0.25 m or the scene changes. No stored stream changes.

## 2026-10-12

- Package stage 1, Materials (docs/ENGINE_PACKAGES.md). The material table and the road surfaces are in a
  project of their own, `OpenFPS.Materials`, which uses nothing else of ours; the acoustics, the physics,
  the sound and the game read it there. No line of the moved code changed, so nothing a player sees or
  hears changes, and no kept door render is made again. The wire hash changes, so the server and the
  Windows client go out together.

- The spoken-lines replay (docs/ENGINE_PACKAGES.md, stage 0). A new guard, `SpokenLinesReplayTests`: two
  scripted walks on the city through the client's own session, up Selby House's stairs and along Main
  Street, with every line the aids say and every cue they start held in a list by tick. Until now nothing
  held what is said. The session can be put on a replay's clock for it; the game is as it was, and nothing a
  player sees or hears changes.

- The packages ratchet (docs/ENGINE_PACKAGES.md, stage 0). A new guard, `EnginePackagesTests`: every source
  file of the engine is in a package, and no file may gain a reference to a package its own may not use. It
  holds the 1,301 such references there are today, by file, and the number only goes down. Nothing a player
  sees or hears changes, and nothing the game is built from: tests, lists and the survey's tool only.

- Physics stage 2, the ground probes and the body's constants (docs/PHYSICS_BOUNDARY.md 16.4). Nothing a
  player sees or hears changes. Where the floor is under a body and where its foot goes down are asked of a
  triangle world by the physics (`Footing`); the game's `PhysicsUtils` keeps the server's and a client's
  ways of asking. The body's box, mass, jump, turn and pace with a load are `BodyConstants`' with the rest
  of it, and the step height is one number where it was three. The wire hash changes, so the server and the
  Windows client go out together.

- A door's sound no longer takes minutes to make on an Intel processor. A door model's modes decayed into
  numbers too small to be normal (under 1e-308) and stayed there, and Intel works on those about a hundred
  times slower: the glass front door opened with a key took seven minutes to render, 14 seconds on AMD. A
  force or a mode's state under 1e-200 is now nothing (`DoorPhysics.Rest`). No sample of any render changes.
  The door models' fingerprint does, so kept renders are made again once and the shipped ones with the next
  Windows zip.

- The settings folder is named in one place, and the tests cannot reach a player's own on any system. On
  Windows the tests read and wrote the real `%APPDATA%\openfps\beacons.json`, and four of them failed, because
  a process cannot move `%APPDATA%` as it can `XDG_CONFIG_HOME`. `SettingsFolder` now says where `client.json`
  and `beacons.json` are (the platform's folder as before, or the one `OPENFPS_SETTINGS_DIR` names), and the
  tests name a scratch folder there and for the two caches. Nothing a player sees or hears changes. On a Mac
  `beacons.json` is now beside `client.json` in `~/Library/Application Support/openfps`.

- Physics stage 2, the engine (docs/PHYSICS_BOUNDARY.md 16.3). Nothing a player sees or hears changes: all 48
  engines and 45 vehicles are the same byte for byte. The four numbers of an engine that move a car (where it
  idles, how far it revs, its peak torque and where) are its physics half's (`EngineMechanics`), and a
  vehicle's mechanics have them. An engine is still stored and edited as one thing, in the shape it had. The
  wire hash changes, so the server and the Windows client go out together.

- Library stage 5, the world time and the machine's clocks (docs/SOUND_LIBRARY_BOUNDARY.md 18.7). Nothing a
  player hears changes. The gusts, a fire's age, the rain's swell and a hob's knob are told on their world's
  clock (`IAudioClock.WorldTime`), and so is how old a traced answer, a held path or a route is, and how often
  a swinging door's scene is made again. What only waits on real work (a retired native scene's five seconds,
  a sound's decoding, the microphone) reads one monotonic counter, `RealTime`. No library file reads the
  machine's clocks but `AudioClock.cs` and `Wind.cs`, and a test holds that. The wire hash changes, so the
  server and the Windows client go out together.
- Physics stage 2, the vehicle (docs/PHYSICS_BOUNDARY.md 16.2). Nothing a player sees or hears changes: all 45
  vehicles' numbers are the same byte for byte. A vehicle's mass, drag, rolling resistance, size, axle places,
  running gear and gearbox are its physics half's now (`VehicleMechanics`); the sound's `VehicleProfile` holds
  that half and reads and writes it member by member, so every preset and every reader is as it was. The wire
  hash changes, so the server and the Windows client go out together.
- Physics stage 2, the tyre (docs/PHYSICS_BOUNDARY.md 16.1). Nothing a player sees or hears changes. A tyre
  preset is two halves joined by its id: its mechanics (grip, the shape of its force against slip, pressure,
  tread depth) are the physics', and its sound (tread tone, roar, squeal) the sound's. A tyre is still
  stored and edited as one thing, in the shape it had. The wheel model moved to the physics project, made
  from a vehicle's mechanics. The wire hash changes, so the server and the Windows client go out together.
- The engine packages survey (docs/ENGINE_PACKAGES.md). No engine code changed. Every file of the eleven
  projects is sorted into a package or the game, and the references between them counted
  (`tools/engine_packages/run.sh`). Seven new packages are proposed: Materials (the material table, which
  references nothing), Environment (weather, water and fire), Models (the catalogue of what things are), World
  (maps, prefabs, roads, tiles and the one world), Agents (drivers and traffic's laws), Accessibility (the aids,
  menus, interface sounds, speech and keys) and Editor (the editor's model). 1,384 references cross the proposed
  layers, 455 of them already planned by the library and physics surveys. Eleven stages, 17 to 25 sessions, and
  thirteen decisions for Cody. The survey's reader now also parses `OpenFPS.Words` and `OpenFPS.Astronomy`; the
  library and physics surveys reproduce their lists unchanged.
- Physics stage 1 (docs/PHYSICS_BOUNDARY.md, section 15). Nothing a player sees or hears changes. There is a
  project `OpenFPS.Physics`, on the geometry alone: the body on foot, a vehicle's chassis, running gear and
  gearbox, a wheel's state, a bullet's flight, the wind, and a tyre's grip on a wet road are in it. The
  editor's attribute is a small project of its own, `OpenFPS.Schema`, so the physics' presets can carry it.
  A bullet's flight takes a projectile, which a weapon makes. The physics ratchet's allowance is empty (62
  crossings when it was made), and two tests hold that the physics references only the geometry and that the
  sound never steps it. The wire hash changes, so the server and the Windows client go out together.
- Geometry stage 6, its first half (docs/GEOMETRY.md, stage 6). Nothing seen or heard changes: nothing uses
  it yet. Each vehicle's body can be made as one closed mesh from its parts list: the bonnet, the cabin and
  the boot as one outside surface, every face marked as panel, door, glass, roof or floor with its material,
  and the points on the outside of it where the exhaust, the intake and each tyre are heard from. The size
  is the body's, so a vehicle given its own length, width and height is meshed at them. The wire hash
  changes (two new files in the library it covers), so the server and the Windows client go out together.
- Getting into a car and walking through a door no longer hold every sound still. Sitting down froze the
  street for 110-490 ms (870 ms on a bus), and going through Marlow Tower's front door for 150 ms, in a
  release build (AudioLab `--driving set=all`, `--cabin game`, `--room-change`); now the worst frame is
  1-17 ms seated and 4-6 ms through the door. Four things were made where sounds are placed: a new room's
  reverb stage, which calibrates its ears on a second of noise; the cabin's trace and a room's trace, made
  under the lock the audio thread reads every tick; each cabin path's trim, an HRTF measured and an
  equaliser fitted, about 20 ms a path and nine paths at once; and, the first time from a new room, the
  other rooms' fields through the openings (200 ms). All four are made on other threads now: stages are
  kept made ahead, two spare, and taken in no time (every stage is the same until it is put on a bus);
  traces are made on the thread pool and put in under the lock when done; the cabin of a car within 8 m is
  traced before you get in, and the last three kinds of cabin are kept. Meanwhile nothing goes silent or
  jumps: a room keeps the trace it plays until the new one has answered it (30-190 ms measured), a room's
  bus is held where it is until its field from the new room is known and then moves by its own slew, and a
  cabin path plays untrimmed for 25-220 ms until its trim is made. Asking a trace for a stage's reader no
  longer waits out a trace in progress either. Found on the way: Steam Audio's HRTF gives garbage when
  applied from two threads at once (two calibrations at once read the head's diffuse-field gain at +17 to
  +30 dB, alone -0.64), and the stage calibrations and the cabin trims went through the HRTFs the mixer was
  applying; they have heads of their own now. A cabin path's trim could have been measured wrong that way
  before. The renders and the calibration are the same as before, to the bit (TracedPlacementTests).
  The city's load holds sounds still for less as well: 3.7 s to 1.8 s in release (its 24 stages were made in
  one tick), nearly all of what is left the birds' first pass (todo.md, "Placing sounds").
- Audit S20, the mixer's own orderings (docs/SPECIAL_CASES_AUDIT.md, "S20 as built"), unheard. Which engines
  the mixer renders first, which run at full detail, which sources its late-field trace and its traced echoes
  go to are decided by how loud each is at the ear, the number the voice budget ranks by. Near a fire or in
  rain every car's engine went to reduced detail, the near ones too, because the fire's and the rain's quiet
  renders count 29 dB of make-up gain that is no louder at the ear; they stay at full detail now. In rain the
  rain round you no longer takes almost every late-field slot from the traffic (15 of 16, now 9), and a garden
  fire 35 m off no longer takes a far car's traced echoes. Measured with `--driving set=ranks`.
- Audit P7, machine state from the server (docs/SPECIAL_CASES_AUDIT.md, "P7 as built"), unheard. A wire change:
  the server and the Windows client go out together. A train's notch, an aeroplane's power lever and a patrol
  car's siren are worked out by the server that drives them and sent; the client guessed all three from motion.
  A train braking down a grade no longer sounds as if it is under power, and one pulling away gently no longer
  sounds as if it is coasting. An aeroplane's take-off roll is at full power from its first metre, and its
  reversers are heard only in the roll-out. Two players beside one patrol car hear the same siren, on and off
  at the same moments; each client ran its own, started when it first saw the car.
- Sounds no longer stand still while a model is made. A freight's first horn for the Main Street crossing
  held every source in place for up to a second (AudioLab `--train-scene horn=1`: 740-1110 ms over six runs):
  the train's model, a 440-680 ms calibration of every bogie, was made on the thread that places every sound,
  and the first path asked on a new map made the routes through its openings there too (200 ms). Now
  nothing that takes longer than a frame is made where sounds are placed (`PlacementThread`): a train's
  model, a siren head (70-100 ms), a bell (13-30), a horn (10-25), an engine (15-70), a standing machine
  and an aircraft are made on other threads (`VoiceBuilds`), each voice starting when next asked for once
  its model is made, late by its making as before but with nothing else held up. What the map holds that
  waits for a signal is made ahead: a train when it is first seen, a crossing's bell and a siren while
  switched off within earshot, so they start on time. A new map's routes are made in the background, the
  first voices heard without them for that moment. The same run now stalls 290-460 ms, all of it the
  client's very first frame (its code compiled on first use), which in the game is the login, not the horn;
  with the horn 25 s into the run (`lead=45`) nothing stalls when it blows, and its voice joins the signal
  1-11 ms after it, as before. The renders are unchanged (the models are made the same way elsewhere). Two
  causes left, both on the audio thread (the driving lab's 130-640 ms stalls): a room's traced reverb
  stage made where it is added, and the cabin's trace made under the lock the mixer reads.
- Audit P6, the rain (docs/SPECIAL_CASES_AUDIT.md, "P6, the rain, as built"), unheard. Rain behind walls is
  heard by the acoustic worker's answer, as cars, beacons and birds are: the heaviest surface of each patch is
  asked under a probe of its own, and the hand-rolled tracer stands in until the answer comes and for the
  patch's other surfaces. With Steam Audio, rain through a window or round a corner is now on the same terms
  as the car beside it. Up to eight sources more on the worker's pool while it rains.
- Library stage 5, the clock (docs/SOUND_LIBRARY_BOUNDARY.md 18.6). No sound changes. The audio's clock was
  one per process, a static every reader reached for; it is an instance now (`IAudioClock`), held by the mixer
  beside its weather and shared out to the game loop, so each audio world has its own. The server keeps one of
  its own. The wire hash changes (the clock's file is in the library the hash covers), so a client and a server
  from either side of this refuse each other at login.

- Audit P4, one rank, the choosers (docs/SPECIAL_CASES_AUDIT.md, "P4 as built"), unheard. Which cars have an
  engine, which standing machines a voice and which trees and fires are heard across their width is decided by
  how loud each is at the ear, one law for all three and the mixer's budget (it was the nearest cars, the
  machines on numbers of their own, the nearest places). With more cars than engines the engines are the
  loudest cars. A voice rendered with extra headroom (rain, fires, trains, bells, fountains, trees) no longer
  outranks a louder one by that headroom when voices are short: up to 29 dB. Borrowed engine voices are no
  longer restarted on another car's ring when two cars of a kind start together. Walls are not counted when
  choosing (the mixer's budget counts them), a decision for Cody.

- Audit P3d, step 6, the reseed (docs/SPECIAL_CASES_AUDIT.md, "P3d as built"), unheard. What a voice draws its
  chance from (an engine's jitter, a tree's gusts, a wall's smear) is a hash of what it is the sound of: its
  kind, owner and part. It was the id the voice had before ids were given out, an entity's id for its engine, so
  two cars next to each other in the map's numbering shared noise between their parts, and a wood's voice had to
  stay under its entity id. Every seeded model is another draw of the same sound: engines, machines, aircraft,
  bells, fountains, trees, woods, fires, creeks, horns and wall smears are within 0.5 dB as a whole and 1.2 dB
  in any band of what they were. Which air conditioners are running at a given moment has changed (a
  thermostat's phase is drawn from its seed). The woods' voices are under ids the registry gives. The stream
  replay on a machine with other maths compares a rendered sound by its name, length and rate, not its hash.

## 2026-10-11

- The ground in the way (docs/GEOMETRY.md 12.6, "The ground in the way"), unheard. Straight segments went
  through hills for nothing: the routes' legs, the legs of the ways round, the string over the top and the
  hand-rolled tracer saw no terrain, and Steam Audio's ground passed its land cover's porous figure, -10/-8/-6
  dB through bare earth and -8/-4/-2 through grass, for any hill. Now a segment through the earth passes
  nothing, and what comes is the string over the ground's profile (every corner of the heightfield, as
  ISO 9613-2 and CNOSSOS-EU go over a terrain profile's ridges), by the barrier model's Maekawa law, for every
  asker: the worker (Steam Audio's transmission is multiplied by nothing through the earth), the routes, and
  the one-shot path. Behind the rises on the places: -10/-8/-6 to -5/-7/-12 up to -18/-24/-24. Out of doors on
  the places 5 to 6.5 % of the sweep's pairs are quieter (median 5 to 11 dB), between places 0 to 0.3 %, from
  the street indoors 1.2 to 4.1 %; 0.1 to 0.3 % louder (pitched slabs the string can now go over; a lawn and
  the earth now over the lawn). The city is unchanged. The string takes a nearly level box's top as its face's
  plane: a road pitched along a slope was gone through and given up. `--barrier-sweep` takes `terrain`,
  `ground` (both ends out of doors) and `drive=`.
- Steam Audio on the real places: a solid of more than 64 corners (a swept kerb) threw in
  `SteamAudioScene.AddPieceMesh`, so no tile scene was made on Magnolia or Albany and every source there fell
  back to the hand-rolled tracer. Found by `--path-probe` while measuring the ground in the way; fixed, unheard.
  On the places, what was heard until now was the hand-rolled tracer's.
- Audit P3d, steps 1 to 5 (docs/SPECIAL_CASES_AUDIT.md, "P3d as built"), unheard, on its branch. Every world
  voice is started, placed, faded and stopped one way, through the voice registry; a voice is no longer placed
  after its stop. Horns, sirens and grilles sit where the vehicle's model says; ranges are the audible range of
  the level (others' footsteps were cut at 15 m). Drops, steps, beeps, birds and blips are each their own voice.
  Beacons and perched birds are heard by the acoustic worker's answer, as everything else is. Steam Audio now
  builds Magnolia's scene (it threw every tick). Next: the reseed.
- Timber walls are framed (docs/GEOMETRY.md 12.6, "Timber walls are framed"), unheard. The real places' walls
  were 25 cm of solid wood or brick. Now each is a North American timber-framed assembly in one entity: lap siding
  or a brick veneer over an inch of air, sheathing, 2x4 studs at 16 in. with glass-fibre batts, half-inch
  plasterboard; partitions plasterboard both sides of the studs; a shed two thin walls and its air. A layer softer
  than air between two airtight ones is a cavity (Sharp's double-leaf law). Siding wall 17/39/46 dB against the
  timber's 23/48/75; brick veneer 42/68/101. Maps regenerated with every id kept; the guard `Every_wall_is_framed`
  covers both places and the Tomball tiles. GeneratorVersion 10. The wire hash changes (AcousticComponent.Assembly).
  The sound on the maps is not measured yet.

- When an edge is buried (docs/GEOMETRY.md 12.6, "When an edge is buried"), unheard. The barrier search
  went round no edge within 5 cm of another box. Three rules now, for every asker of the barrier search:
  - A layer of the same construction that ends with the edge does not bury it. A 2 cm finish cut to its
    slab's outline buried every edge of the floor, so the way went under the slab into the earth: 1303
    Tamarack Court Southwest from the street below was -29/-58/-94 dB; now -100.
  - The ground buries every edge at or under its surface. No way round a box bends in the earth: not under a
    slab, a barn or a wall standing on the ground (17902 Country Fields from outside past the barn, -29 to
    -90 dB in the low band).
  - An edge buried in another box is gone round through that box, paid once, by a face of it open to the
    air: the brick front just over a floor slab's edge radiates into the room, so Marlow Tower's floor 1
    stairwell hears Dock Street through it (-57/-78/-100 to -45/-67/-93 for the 4 m of road where the line
    goes into the slab's edge, within Maekawa's grazing loss of the brick beside it). A way that could only go
    into a box by a face lying on what it goes round pays the run, or is no way.
  On the three maps 6 to 8 % of blocked pairs between places are louder in the low band (median 11 to 13 dB),
  most a line that went into a slab or a wall by its edge now heard through the front or the wall beside it;
  the street heard inside, 7 to 19 %. Quieter: 0 to 1.2 %, ways under things through the earth, and 3 city
  stairwell pairs at -81 to -93 dB. A blocked leg costs 13 to 18 % more. No stream or fingerprint changed;
  one boundary allowance went down (`SpatialAcoustics` reads the map once, 31 to 29). The lab's
  `--barrier-sweep` takes `buried` for the old rules.
- No two voices share an id (part P3c of docs/SPECIAL_CASES_AUDIT.md, finding S6), unheard; nothing heard
  changes. Voice ids were bands worked out from an entity's id or a count, and at the entity counts the real
  places have, or after long enough, they met: on Albany a loudspeaker's wall copies had the ids of the one-off
  sounds, and a patrol car numbered over 61,000 had the driving guide's id for its siren, moved as the guide's
  beep and back each frame (the replay's high_ids shows it). The voice registry now gives the ids out: an entity's own voice keeps its entity id,
  everything else (an outlet, a borrowed car, a horn, a siren, a train's voices, the places of a tree, the
  copies off the walls, steps, rain, birds, beacons, the aids, one-off sounds, and the questions asked of the
  acoustic worker) gets an id of its own while it sounds, and a voice fading out keeps its id until it has
  faded. Every synth is seeded from what it is the sound of, not its id, at the seeds it had, so nothing
  renders differently. The emitter streams were regenerated twice: first for the seed, a new field equal to the
  old id; then for the ids, and put back to the old ids they are the same streams, line for line, but for three
  driving-aid beeps re-placed in another order within a frame. One-offs of a kind still take turns as before
  (the 49th raindrop replaces the first if it is still sounding); giving each its own voice is a change to what
  is heard, for P3d. The woods' ids stay with the woods: they seed the woods' sound.
- A solid gone into by its edge pays what the line runs through of it (docs/GEOMETRY.md 12.6, "A solid gone
  into by its edge"), unheard. Every box a line touched paid its panel figure once, however far the line ran
  inside it, so a car on Dock Street whose line went into the 15 cm edge of Marlow Tower's floor slab and out
  of its top, 0.8 m on, was charged 15 cm of concrete: -35/-52/-80 dB in the floor 1 stairwell for 4 m of
  road, where the brick front beside it gives -45/-69/-100. A panel's loss is a plate's bending, driven on one
  face; a sheet driven at its edge moves in its own plane, which does not radiate, so the line pays the stuff
  it runs through: a panel as thick as the run, never less than the sheet's own, in the hand-rolled tracer,
  the routes' legs and the barrier model. Steam Audio's faces keep their figures, and the worker multiplies
  its answer by the panel model's correction for the same line. Two-leaf builds keep their panel. The
  stairwell's pops: 7 to 10 in two minutes to 0 (the stretch is now -57/-78/-100, a dip of 11/9 dB in the
  low and mid bands rather than a jump; todo). The pavement's few are the same cars on Wharf Avenue with
  either charge, seen clear between buildings or over an edge, none through anything by its edge. On the
  three maps 0.6 to 2.1 % of blocked pairs are quieter in the low band (median 3 to 11 dB), most a line along
  a tower's floor slab or a house wall's length; one pair is louder, by 1.8 dB.
  The correction costs 4 to 16 µs a blocked source a tick. Two emitter streams regenerated (the replay's
  hand-rolled rays along a wall's end: a car by up to 1.1 dB, an air conditioner at a room's corner by up to
  11.8 dB). The lab's `--pop-hunt`, `--path-probe` and `--barrier-sweep` take `panels` for the old charge.
- The physics replays hold on other machines (docs/PHYSICS_BOUNDARY.md 14.9). GitHub parted the city's
  traffic from its stored copy by 2 mm after 57 s, with no physics changed: another libm and CPU, carried over a
  minute. Every physics store (walks, drives, traffic, trains, ballistics) now starts with the maths it was made
  on, as the emitter streams do. On the same maths a run is compared to float rounding as before; on other maths
  within a drift that grows with simulated time (1 mm, 1 mm/s and 1e-4 rad a second, twenty to fifty times the
  worst GitHub showed), or as a slip, a body two ticks along or back its own path. Measured by running a minute
  of traffic with every tick's step rounded differently: drift stayed at the printed millimetre, and one walker
  started a tick late. The rule still fails a car in the next lane, half a lane over, stopped, or with only its
  wheels changed (tests on the stored traffic), and a real change to the traffic: a 1 m lane offset failed at
  second 1, routed cars 3 % slower at second 2. `OPENFPS_PHYSICS_FOREIGN=1` compares as another machine would.
  No row of any store changed.
- `AsyncAcousticWorkerTests.ARequestWithNoWorldIsDroppedNotHeld` failed once on GitHub. The test, not the
  worker: it watched the worker's queue and pending list from another thread, and both are empty for a moment
  after the worker takes a request off the queue and before it files it. A world given in that moment answered
  the request. With that moment widened by a 50 ms sleep the test failed 50 runs in 50. It now steps the worker
  by hand (`Manual`, `StepForTest`), as the class's other deterministic tests do, and still fails if the worker
  keeps a request with no world.
- Every other voice has one path too, from one writer (part P3b of docs/SPECIAL_CASES_AUDIT.md), unheard. The
  standing machines, trees, fountains, bells, woods and recordings carry their path in their own emitter, as the
  vehicles' voices do since P3a; so do a tree's or a fire's places and an engine's echoes. Talkers, your own
  voice, the copies off the walls, footsteps, rain, birds, beacons, the driving aids and every one-off sound are
  entries in the voice registry too, each with what it is and how it is heard. What changes:
  - A wood heard as one (the far trees) takes its path from the acoustic worker. It was never asked about and
    kept the stand-in it started on, wherever you walked.
  - An engine's echo is placed at the length of the way it came, with its air from its first moment.
  - Somebody else's landing is heard behind what is between you, as their footsteps are. It used to take a path
    only after the worker's next answer; your own steps and landings no longer ask about one.
  - A blocked engine, aeroplane or far car is heard from the edge its sound comes round, as its horn and siren
    are, and from the car itself when the way is clear (Cody: "yes"). Turning between the two goes round your
    head, not through it.
  - Somebody on voice chat is asked about under a question of their own, with their own body out of the way, not
    under their player's id. The hand-rolled path leaves out your own body by your id, not the first person within
    2 m of your ears.
  The emitter streams changed only for the woods and the engine echoes, voice by voice in the audit's "P3b as
  built". The bus's own shadow law stays until geometry stage 6 puts vehicles in the acoustic scene (Cody).
- The city's floors are held to the same test as the real places' (docs/GEOMETRY.md 12.6, "The city's floors"),
  unheard. The tunnel's road lay on the map's dirt: it has a concrete invert now. Two Main Street sidewalk places
  ran 40 m inside the tunnel's walls: they stop at its mouth. The stairwells and the garage, which a first scan
  showed on plaster and on dirt, stand on their slabs: their places' boxes start under the slab. No sound changed
  that the sweep can find. The traffic and rail replays were rewritten: one more entity moves the vehicles' ids by one.
- Nothing laid along a line goes into a building (docs/GEOMETRY.md 12.6, "A road stops at a wall"), unheard. On
  the real places 276 pieces on Albany and 110 on Magnolia of a road, verge, sidewalk, drive or path lay in a
  footprint: 1034 Belmont Avenue's made-up driveway through 1024's living room, a service road through the Exxon's
  forecourt canopy, footways through the college's cafeteria, mapped drives into their garages. Now a building the
  carriageway runs into is not made (the world's tiles' rule, now gen_osm.py's too: 4 on Albany, 5 on Magnolia;
  built and left out, so no other building's id moves); a made-up driveway goes along the lot to where it is clear
  of every other building, or there is none (25 and 4 houses); and every piece stops 2 cm short of any wall it
  would enter, the cut that keeps the most of it. A test over both places and the world's tiles
  (`SurfacesClear`). Both maps regenerated; world tiles remade (generator 9). Sound: a handful of pairs in a
  thousand move, and Country Food Market is 25 dB more open to its forecourt.
- The voices of moving things have one path each, from one pass (part P3a of docs/SPECIAL_CASES_AUDIT.md),
  unheard. Cody asked "shouldn't all mobile sound sources like vehicles, trains, sirens, etc use the same path
  so there's consistency?" after a train horn played through a brick wall. Every engine, intake, borrowed far
  car, horn, held horn, siren, train voice and cabin path is now an entry in a voice registry, with its owner,
  its kind, where on the owner it sounds from and its declared level, and is handed its owner's one answer each
  frame, with the vehicles in the way, in the one emitter that places it. No voice has a second writer. What
  changes:
  - A car's intake, its own voice within 20 m, kept the tone it started with. A car that came out from behind a
    brick wall kept its intake 60 dB down in the mid band; now it opens up, and its air follows its distance.
  - A car voiced from afar (a borrowed voice) is occluded and placed at its distance as its path says: it was
    re-placed every frame with nothing in the way and no distance.
  - The lane rumble's rate follows your speed. The voice budget put back the rate it started at every frame.
  - Horns, held horns, sirens and trains are asked about on the same cadence as every other source.
  Ids and everything else are as they were; the emitter streams changed only for these, voice by voice in the
  audit's "P3a as built". `VehicleShadow` on the shared barrier law (S21) is left for a decision on its cap.

- The compass has one rule for a bearing exactly between two points: the point clockwise, for every caller
  (Cody: "whichever is more precise for the compass, go with your recommendation"; neither is more precise, so
  one rule). The wind, the editor and the driving aids used to put it on the cardinal; they now say what
  `/build`, the facing key, the world maps and the sky say. Only exact midpoints change: `/weather wind nne`
  (22.5 degrees) reads "from the north east" on eight points.
- Every floor on the real places and the world's tiles is a construction (docs/GEOMETRY.md 12.6, "A floor is a
  construction"), unheard. A home at medium detail stood on 27 cm of carpet or wood laid on the ground, with no
  slab: 1,441 rooms on Magnolia, 1,959 on Albany, and every home of the world's tiles. Now every building stands
  on the 25 cm concrete slab and a home's carpet or boards are a 2 cm finish on it, in gen_osm.py and its port
  alike; what you stand on and what a room measures are unchanged. Both maps regenerated (the slab keeps its id,
  the finishes are appended); world tiles are remade (generator 8). A test over every room of both places and of
  the world's buildings checks that a structure stands under each floor, by material and thickness. The sound
  barely moves: a few pairs in a thousand quieter by about 20 dB, and as many louder, where the barrier model
  now goes round a slab's underside through the earth (todo). The lab's `--barrier-sweep` takes `server=DIR`
  and `dump=FILE` to set two maps' pairs side by side.
- Behind walls, a way round one thing that runs on through another is counted (docs/GEOMETRY.md 12.6, "Round
  one thing, through another"), unheard. It was thrown out, and a low wall before a heavier one was charged its
  whole transmission: in Marlow Tower's floor 1 stairwell a car on Dock Street jumped 22 to 31 dB as its line
  came out of the stair guard's shadow. Now such a way is paid as Maekawa's loss for its detour times what its
  legs pass through, by the panel model, and competes with the straight line and the openings as before; it can
  only add, and never passes a wall for less than the line pays for it. Beside the stairwell's stretch the car
  is -45/-70/-100 dB instead of -57/-83/-100; the stretch itself is the floor slab's edge, left for the panel
  model. On the three maps, 2 to 21 % of blocked pairs are louder in some band, most where a line clips a corner,
  a slab's edge or a neighbour's shed before a wall, or passes a pier beside a window. A leg costs 1 to 10 % more.
  The emitter streams and render fingerprints are unchanged. The lab's `--barrier-sweep` measures it on any map,
  and `--walk-pair ears=` finds a standing spot by each ear it reports.
- P2's leftovers (docs/SPECIAL_CASES_AUDIT.md, "P2 as built"); nothing heard or said changes. The server writes
  and reads model ids through `ModelKindTable` (`IdOf`, `RailSource`, `KindOf`): the vehicles, the crossings'
  bell and gate, a parked car, the drainage lines, the trains, the editor's categories, the placed water, the
  tiles' trees, the taps, and the client's crowns. S26: the exhaust offset and the outlet separation have no
  cache of their own; they read the registry's vehicle, which a model edit renews. S27: a horn with no model,
  an aeroplane with nothing to size it by and a door with no port keep their old values and are logged once by
  id. The wire hash changes (AudioEmission, Honk and the table are in it).

- One set of compass words: `OpenFPS.Words` (no dependencies) has `CompassWords.Of(degrees, points)` for 16,
  8 or 4 points, and every compass word in the game calls it: /wind, /build, the editor, the world's "north
  east of Magnolia", the driving aids' heading, the F key's facing and the sky readout. Seven copies of the
  eight words, two of the four and the weather's names for the sixteen are gone. OpenFPS.Astronomy references
  it; Server and Client.Core reference it directly. Every caller says what it said: each keeps its own angle
  sum and wrap, and the wind, the editor and the driving aids still round a bearing exactly between two points
  to the cardinal (the rest clockwise). The one difference is three float bearings, each a float short of a
  midpoint, that the world's description put in the next point (`CompassWordsTests`, which keeps the old
  copies as the record). The gen_osm.py mirror's "northeast" wall names are left to match the Python.
- The emitter-stream replay turns vehicles and the listener as the game does (+Z forward, yaw toward east), not
  backwards; a test fix, no game change. All eight streams regenerated (docs/SPECIAL_CASES_AUDIT.md, P0).

- The ground under the real places' rooms is checked over their air, not their boxes; no map or sound changed.
  Checked with a room's cells as a whole, 21 rooms (14 on Albany, 7 on Magnolia) seemed to have the ground through
  their floors. None does: each point was 0.1 to 0.2 m outside the footprint, in a cell of the room's wall (a wall
  at an angle to the grid is rasterised thick enough for a flood, so it holds cells just past its outer face), where
  only the yard's ground lies. `RoomCells` keeps a room's air and wall cells apart now (`TryAirAt` is the air
  alone), and `RealPlaceMapTests.The_ground_never_rises_through_what_lies_on_it` checks nine points over each room's
  air: no ground on top anywhere, so no generator or grading rule changed. AudioLab `--geometry-parity only=column
  at=X,Z to=X,Z` says what a ray down meets and which room's cells hold each height.

- The pops (part P1 of docs/SPECIAL_CASES_AUDIT.md), unheard. Measured with `--pop-hunt`, 40 cars and 30
  still sources, 60 s:
  - Main Street pavement before Marlow Tower's entrance: 41 to 56 pops a minute before, 0 after. Cars on
    Wharf Avenue 200 m off, behind the multi-storey car park and the tower, went from -90 dB to -25 and back
    in a third of a second. Not the source pool: still sources do it too, a metre of the lane with a way over
    the top and eight without. The search over the top gave up after four boxes, and the car park is a
    parapet and a slab a storey. It now goes on until it is clear or blocked for good.
  - Marlow Tower's floor 1 stairwell: 4 to 11 a minute before and after; not fixed. Not the source pool either:
    a still source on Dock Street gives the same -35/-52/-80 dB between x -19.5 and -15.5, and -57/-83/-100
    on either side. The line from the stairwell to the street crosses the slab's edge, and on either side of
    that stretch also the stair's 1.07 m concrete guard. The way over the guard is 3 cm, but its legs still
    run through the brick front, so it is not believed, and the guard is charged as a whole wall: 22 to 31 dB
    for 4 m of road. A way round one thing that passes through another is never paid as through that other
    thing; that is a change to the barrier model (todo, Acoustics).
  - The source pool's serving (audit S4): results are read back only for sources staged this tick, and a
    lent source is cleared before its new owner's inputs. Neither was ever seen to happen: a full pool is all
    served sources (64 served take all 64), so nobody turned away holds one, and a new owner's inputs replace
    the old at once. 0 stale read-backs in 60 s with 70 or 120 sources.
  - Every answer says what traced it (simulator, held over a full pool, hand-rolled) and for which source
    position and ear (`AcousticPathData.SimulatedFrom`, `ListenerPosition`, `Provenance`). Every asker (the
    path pass, a new voice's first path, horns, sirens and trains, talkers, one-shots' sources) takes an
    answer only if it was traced within a metre of the source and three of the ear, plus 1.5 s of each one's
    speed (`AcousticPathData.Answers`). The horn and siren check was half a second, and refused about one
    answer in twenty, which the worker gives 380 to 470 ms behind at the median and up to 1.5 s on a busy
    machine; each refusal went to the hand-rolled tracer. A tick traces every source from the newest ear: taken from the first
    request, a tick that drained requests from both sides of a teleport traced them all from the old place.
  - A patrol car with its siren off asks for no siren path (audit S5): every one asked every frame and,
    with no engine voice, ran the hand-rolled tracer on the game thread for nothing.
  - Path lag, a car's position against its answer's, the same within the machine's own noise (two rounds,
    before and after run in turn): medians 400 and 333 ms before, 383 and 367 after on the pavement; 567 and
    417 before, 400 and 500 after in the stairwell.
  - Where to listen: `/tp -10.8 -104.2 3.28` (floor 1 stairwell, Dock Street through the front), `/tp -6.4
    -103.5 0.12` (the pavement before the entrance, Wharf Avenue over the roofs).
- Where the sun and the moon are, calculated, not yet said in the game (docs/SKY.md). A new project,
  `OpenFPS.Astronomy`, with no dependencies: the sun by NOAA's solar position equations (position with
  refraction, rise, set, solar noon, civil, nautical and astronomical twilight), the moon by Meeus's lunar series
  with topocentric parallax (position, rise, set, phase angle, lit share, waxing or waning, the eight phase
  names, the instants of the four phases), and the sentence the readout key and `/sky` will say: "The sun west
  south west, twenty degrees up, sets in an hour and ten minutes; the moon ...". Polar day and night give no
  rise or set, never NaN. Checked against the Naval Observatory and NOAA's solar calculator for Magnolia,
  Albany and Tromsø, every rise, set and twilight of 2026 among them. The key and `/sky` come with the
  weather's clock.
- Physics stage 0, the guards (docs/PHYSICS_BOUNDARY.md section 14), no game code changed. A ratchet on what
  the physics types reference (`PhysicsBoundaryTests`, 62 crossings, as the survey found); nineteen walks on the
  city and Magnolia through the server's movement and the client's prediction, each track stored and the gap
  held to 1 mm (`MovementReplayTests`); four drives, a minute of the city's traffic and ninety seconds of its
  trains stored as state tracks (`DrivingReplayTests`, `RailReplayTests`); a ballistics table for every weapon
  (`BallisticsTableTests`); `--physics-parity`, old path against new over thousands of standing points. Of
  the survey's three parity risks one parts the two sides today: standing on a parked car (anything that
  moves), the server stands you on its roof and the client lets you fall a centimetre a tick toward the road.
  The ground memo and the two ways of gathering obstacles made no gap in any walk.
- The Jolt trial in AudioLab (`--jolt-trial`, JoltPhysicsSharp 2.22.0, MIT): our city tile as a mesh and
  Magnolia's ground as a height field go in unchanged (balls rest on our own floor), 500 bodies step in about
  0.2 ms at 120 Hz on one thread, a stack of ten boxes sleeps, linear cast stops a bullet-sized sphere at a
  10 cm wall, a soft ball and a cloth rest on the ground. Runs on Linux x64 with `libjoltc.so`. Its binding's
  `BodyCreationSettings.MotionQuality` is broken in that version (worked round in the lab). No game code uses it.
- Names and materials to properties (part P5 of docs/SPECIAL_CASES_AUDIT.md), nothing heard changed on a shipped
  map. Unheard:
  - One material table. A bullet's strike and ricochet, the footstep model's deck and grit, and whether a thing is
    leaves come from the material table, so "Steel" strikes and skips as steel (it chipped like plaster), oak
    splinters as wood and stainless rings as metal. An unknown material is an error in the log, once.
  - Glass says what kind it is: each glass prefab has a `Glazing` (annealed, tempered, laminated), shown in the
    editor and required by the validator, instead of a guess from its name. Every shipped pane breaks as before.
  - The scope's "on a roof" is a roof's shape, or the open sky over you with a room under your feet, not the word
    "roof" in a name. The two bus shelters' canopies on the city are no longer called roofs: they have no room
    under them.
  - An entrance is a door or an opening from a room to the open air that a person can walk through. The hangar's
    open front and the tunnel's mouths are entrances now, said as "Hangar entrance"; the landings named after
    their shops' entrances on the real places are not; the car park's sides over their parapets are not.
  - Each map's doors are rendered as the map arrives, from the map itself (the server sends every sound its doors
    can make with the map), instead of from a list of the city's door sizes: the first swing of a door on Albany or
    Magnolia was silent. Every door model has one row in one table, and a sound none names is never played as a
    knob door.
- One table of model kinds (part P2 of docs/SPECIAL_CASES_AUDIT.md), no change heard. `ModelKindTable` in the
  sound library says, for any sound id, which kind of model it is, what synth makes it, how it moves (fixed,
  walks, rolls, flies, rails), its level and size, its headroom and its places. The level and headroom
  lookups, the voice factory, the places, the editor, the scope, the footsteps and the sixteen "is it a
  vehicle" tests read it instead of each keeping its own list of prefixes, so a new kind cannot be silent in
  one of them as the crossing bell was. A model that will not load is logged once by id instead of dropped
  without a word, and a test loads every shipped map and prefab and checks each synthesised sound resolves
  (they all do). The push mower says it is walked behind (`WalkedBehind`) instead of being named in the
  footstep code. All eight replay streams and the render fingerprints are unchanged.
- Nothing of a room is authored any more (docs/GEOMETRY.md 12.6, "Nothing authored of a room"): a prefab has no
  RoomSize, RoomMaterials or ReverbScale, and the editor no face materials. A region is the box its collider fills;
  a room's shape and what lines it come from its walls. No map changed and no sound.
- State kept by entity id alone is kept by map as well, unheard. Every map is its own world and entity ids start
  again in each, so the server, which steps city, speedway, the real places and the world's frames together,
  shared state between a thing on one map and whatever had the same id on another. Found and fixed:
  - A driven car's wheel simulation (`DrivingSystem._running`): a parked car on one map stopped the wheels of
    a car being driven on another, and the broadcast sent either the other's wheels. Now one table per world,
    each entry carrying its entity's version, and a car no longer driven is dropped after the world's step.
  - The traffic by entity (`VehicleSystem._byEntity`): the broadcast's wheels and tyre demand for a car could
    be another map's car's, or a walker's (tyres and skids heard on the wrong thing); the admin gun's freeze
    asked with no map at all, and its forget could not find a walker whose id another map's car had taken.
    Now by map and id, and so the walkers waiting to be replaced (`_retired`), which another map's dead walker
    with the same id used to overwrite.
  - The horn and siren switches (`VehicleSignals`): a siren switched on in one car sounded on every drivable
    vehicle with that id on every map, and on a new car given a destroyed one's id. Now per world and version.
  - The headings of what people are riding in (`OccupancySystem`): each map's step read the last map's, so a
    player in a car on one map was turned by the difference between it and a bus with the same id on another.
  - Door apertures last announced (`DoorSystem`): a shut door was re-sent every tick while a door with its id
    stood open on another map. Now per world, and a door gone with its tile is forgotten.
  - The doors parked drivers are using (`VehicleSystem.Parking`), the junction conflict cache (keyed by lane
    segment numbers, which every map's roads start from zero), and the dead players already told how long
    they have (`CombatService`): all by map now. Anything the traffic moved that is taken away dead is
    forgotten by it too, so the next entity given its id does not inherit it.
  - Definitions resent at the next broadcast go to the entity's own map when the caller says which: doors,
    level crossings, fires and the traffic's engines do. A caller that does not say still resends on every map
    with that id, which costs bytes but loses nothing.
  - Checked and already by map or by world: rail, crossings, pedestrian speech, crowds, the panhandler, Alex,
    door manners, crosswalks, lanes, junction slots, fire, ground and road water, map tiles and geometry, the
    editor's hands, stacks and touches, build sessions, and each session's known entities.

- Build warnings: the ten xUnit analyzer warnings in the tests and the four stack buffers made in a loop in the
  lab's glass and street spikes are gone; the server, the GTK client, the lab and the tests build with none.

- Nothing of a room is authored any more (regions become places, step 5; docs/GEOMETRY.md 12.6, "Nothing authored of
  a room"): a prefab has no RoomSize, RoomMaterials or ReverbScale, and the editor no face materials. A region is
  the box its collider fills; a room's shape and what lines it come from its walls. No map changed and no sound.

- `tools/test-local.sh` takes two test runs at once (Cody, 2026-10-11), both pinned to the same last twelve cores,
  so the rest of the machine is never touched; a third run waits for a slot. Slot 1 keeps the old lock file, so a
  worktree's older copy of the script still counts against the two. It now waits for the load to fall under 24 (was
  16).

- One table of model kinds (part P2 of docs/SPECIAL_CASES_AUDIT.md), no change heard. `ModelKindTable` in the
  sound library says, for any sound id, which kind of model it is, what synth makes it, how it moves (fixed,
  walks, rolls, flies, rails), its level and size, its headroom and its places. The level and headroom
  lookups, the voice factory, the places, the editor, the scope, the footsteps and the sixteen "is it a
  vehicle" tests read it instead of each keeping its own list of prefixes, so a new kind cannot be silent in
  one of them as the crossing bell was. A model that will not load is logged once by id instead of dropped
  without a word, and a test loads every shipped map and prefab and checks each synthesised sound resolves
  (they all do). The push mower says it is walked behind (`WalkedBehind`) instead of being named in the
  footstep code. All eight replay streams and the render fingerprints are unchanged.

- The readers of a room's box use its flood (regions become places, step 4; docs/GEOMETRY.md 12.6, "The readers on
  the flood"); no lookup, measure, route or sound changed. `/tp` to a room puts you on its floor at a clear spot
  near its middle where the server finds you in that room (`StandingSpots.InRoom`), and sizes the room by its air;
  door manners weigh which side of a door is further in by each room's air; the client's tracker puts you in the
  room whose flood holds you. Marlow Tower's roof access listening spot moved off the top of its flight to `/tp
  -10.6 -105.5 24.1`. Left on the box: which tiles a room is sent with, and the indoor flag, both made at load
  before the first flood.

- Real weather (docs/REAL_WEATHER.md, a design): Cody decided the world's clock, real local time at real places
  ("Must be realistic to the area as it is happening"); made-up maps keep their own clock. Planned the same day:
  where the sun and the moon are for the player, worked out from the place and the real time (NOAA's solar position
  equations, Meeus's lunar series) and said by a readout key and `/sky` in the tracker's words. The sun is not a
  sound source; what its height changes is heard where it is physical (temperature, the wind's daily turn, the dawn
  chorus). docs/SKY.md has the detail. The other six decisions are open. Nothing built.

- The guards widened (part P0 of docs/SPECIAL_CASES_AUDIT.md), tests only. Five new emitter-stream replay
  scenarios, recorded from the code as it is, bugs included: `sirens_and_far_traffic` (a siren behind a
  building, seven borrowed cars, a held horn), `train_behind_wall`, `places_and_woods` (a tree's and a
  fountain tap's places, four woods, walking out of a room), `talker_and_aids` (voice chat from behind a
  wall, the lane rumble) and `high_ids` (ids at Albany's and Magnolia's scale). Their lines show S1 (woods
  and intakes never given a path), S2 (the held horn's two apparent positions), S3 (borrowed cars re-placed
  with occlusion 0 against a path of 0.95), S6 (a siren and the guide beep on one voice id) and S11 (the
  rumble's pitch put back every frame); the audit's P0 entry names the lines each later part should change.
  The old three streams are unchanged; the five add 260 KB. `VoiceIdBandTests` reads every voice-id band
  from the code and holds today's 47 overlaps exactly; its must-pass twin is skipped as S6's known failure
  until P3. Two corrections to the audit from the streams: a borrowed voice's aperture is 1, not 0, so S3's
  400 Hz low-pass does not happen; and the replay's moving vehicles face backwards (-Z), so their grilles and
  exhausts are swapped in every stream (fixed the same day, above).

- Openings framed from where the rooms' air meets them (regions become places, step 3), approved by ear the same
  day (Cody: "complete, success everything sounds good"; docs/GEOMETRY.md 12.6, "Openings from the
  floods"). A flooded room no longer has openings found in its box's faces: on Albany 1,530 rooms had 33,342 m2 of
  openings to the outdoors that their walls do not have (a box's face across its own house's wing, walls the face
  finder could not see), and on Magnolia 481 rooms 9,650 m2; they are gone. An opening with no leaf is as big as the
  air that met it, a piece per bay between piers; a stair hole is what its flight leaves open (9 to 9.6 m2, not
  12). Heard: the real places' houses and halls closed to the street, as their walls are.

- The physics boundary survey (docs/PHYSICS_BOUNDARY.md, tools/physics_boundary), a doc; no engine code changed.
  Physics is in five projects today; 62 references cross out of what would move whole; a car is simulated twice (the
  server's drivetrain and the sound's); gravity is written 44 times (40 of them 9.81); there are no rigid bodies,
  and the mass, friction and restitution prefabs author are read by nothing. Proposed: `OpenFPS.Physics` on
  Geometry, stepped by the server and the client, read by Sound; stages 0 to 6, 20 to 30 sessions, each guarded.
  Cody's decisions the same day: all ten as recommended; soft bodies as well as rigid ones; gravity a property of
  the world (9.80665 m/s² by default, read by everything that falls, rolls or flies); the engine Jolt Physics
  through JoltPhysicsSharp (both MIT), behind our own types, with our geometry, walk, tyres, ballistics, air, fire,
  water and impact sounds kept ours. This replaces the 2026-10-06 placement of vehicle physics in Sound. Stage 0,
  the guards, is under way.

- The special-cases audit (docs/SPECIAL_CASES_AUDIT.md), read-only, asked by Cody after the train horn through
  Marlow Tower's brick ("shouldn't all mobile sound sources like vehicles, trains, sirens, etc use the same path so
  there's consistency?"). 32 findings: voices told apart by id ranges, kinds read from names and sound-id prefixes,
  two writers for one voice, every source starting and placing its own voice; ranked by how likely each is to cause
  the next bug, grouped into parts P0 to P8 and placed against the sound library stages. P0, P1 and P2 were done the
  same day (above); P5, P8 and the barrier model are under way; the voice registry (P3a to P3d) is next.

- Connecting holds focus and waits for a server that is not up yet, unheard (Cody, 2026-10-11: "either
  announce it's reconnecting or if it is in the process of connecting, focus shouldn't be on the menu where
  the arrows move the menu cursor"). A client started before its server said "The server did not answer"
  after one 5-second try, and the main menu kept focus the whole time.
  - While a connect is under way a Connecting window takes focus over whatever started it (the main menu,
    Saved Servers, the Connect dialog, or the game window after a drop). Arrows, Tab, Enter, Space and
    letters do nothing there; Control, Alt, Shift and the keys the game does not map (Insert, the review
    keypad) pass to the screen reader. Escape cancels: "Cancelled.", and focus is back on the item used. A
    held Escape keeps the window until the key is up, so its repeats cannot close the Connect dialog behind.
  - It says "Connecting to" and the saved server's name or the address, then "Escape to cancel". A server
    that does not answer is tried again for 30 seconds, each try starting as the last ends: "The server is not
    answering yet; still trying. Escape to cancel." once, then "Still trying, N seconds." at most every 10
    seconds, never the same line twice. Out of time, it says the old reason and focus goes back. A refusal, a
    wrong protocol or an unknown host is said at once, as before.
  - The reconnect after a drop in game says "Reconnecting. Escape to cancel." and holds focus the same way;
    Escape stops it and goes to the main menu ("Stopped reconnecting."), where it used to open the game menu.
  - A cancelled try that ended later ("did not answer") is no longer said over the menu, and a login answer
    that arrives after Escape is dropped.
  - Saved Servers stays open while it connects with a saved password, and closes on login.
  - Both heads (GTK and Windows). ConnectRetry and ConnectHold in the client core; ConnectRetryTests (20).

- Cody's play on 2026-10-10 after places step 2, fixed, unheard. E between two doors opens the one you face (else
  the nearer), measured to its doorway, and a door a storey up or down is never in reach: in Marlow Tower's floor 3
  corridor the flats' doors face each other, and the one a hand's breadth nearer behind you took the key. On
  Magnolia and Albany every room can be walked into (docs/MAPS_FROM_REAL_PLACES.md, "Every room can be walked
  into"): the kitchen counter keeps clear of the back door and every way through, the back door goes toward one end
  of its wall, sofas and beds leave every way into their room walkable, a door with a shed a step outside it moves
  along its wall, every outside door has a landing and steps down to the ground, lawns, drives and paths are dug
  down to the floor where they meet a house, and a room no way wide enough for a body reaches gets a side door. Both
  maps regenerated; no id moved (two 0.28 and 0.54 m Albany leaves are plaster under the same ids); the world's
  tiles are made again (WorldStore.GeneratorVersion 7). `RealPlaceMapTests.Every_way_in_can_be_walked_through` holds
  both places to it with the server's own collision. Picked out with comma or period, a door behind a wall now says
  "behind a wall" instead of a blip that never comes (the barn at 19415 Turtle Dove Lane: its doorway faces the
  street, the house's doors were 14 to 18 m off through its metal wall). A barn has one room and a doorway by the
  generator's rules, never a bathroom; the bathroom door heard was the house's. The /tp listening list is checked to
  stand on (docs/LISTENING_SPOTS.md, ListeningSpotsTests), `StandingSpots.InRoom` and AudioLab `--walk-pair room=`
  make the next one. `--walk-pair` takes one walk on the server's and the client's movement side by side: at 19617
  Turtle Dove Lane they agree on every walk tried, so the server was not refusing moves there
  (docs/AUDIOLAB_NOTES.md).

- The ambience recordings are gone (Cody: "remove those ambiences completely we simply don't need them"): the
  three four-channel beds and six stereo ones (90 MB, never in git), every copy in the build and publish
  folders, the ambisonic bed stage and its format helpers (`AmbisonicBedDsp`, `AmbisonicFormat`), the lab's
  `--ambisonic` and the ingest tool's two bed categories. The client no longer decodes 10 million samples at
  start that nothing played, and the Windows zip loses 90 MB. The traced reverb's own ambisonic decode
  (`PhononAmbisonics`) is untouched.

- Build warnings cleared: the server and the GTK client build with none. SQLite's native library under EF Core
  to 3.50.3 (2.1.10 bundled SQLite before 3.50.2, CVE-2025-6965); stack buffers made once outside their loops;
  a train voice whose group has no source this frame is skipped instead of reading an empty snapshot; a moved
  wall piece in the world's buildings keeps whatever layer it had.

- What Cody heard in Marlow Tower on 2026-10-10, traced and fixed, approved by ear 2026-10-11 (docs/GEOMETRY.md
  12.6, "Marlow Tower's leaks"). Three causes, none of them the rooms' floods:
  - **The train "clear as day" in the floor 3 corridor** was its horn, playing at 74 dB at the ear with nothing
    taken off it (his log: -5/-5/-10 dBFS low/mid/high, "blocked 95 %"). A train's voices kept the walls of
    wherever each voice started: their ids are no entity's, so the path pass skipped them, and a re-submission
    leaves a voice's tone alone. The horn began on the answer the last horn left, minutes earlier and from
    somewhere else. A train's voices are handed their path every frame now, and a vehicle's answer asked from
    another place (the source over a second's travel away, or the ear over 3 m) is not used: the hand-rolled
    path stands in until the worker answers. Since 2026-10-07 (c719c374, a train as a handful of voices).
  - **The rain "leaking in like it was coming through the wall"** on the stairs: a rain patch behind something
    took the path to its middle, and a quarter that falls on the street below a building and on its roof has
    its middle inside the building: in the stairwell, in the same air as the ear (-14 dB flat behind 35 cm of
    brick). A patch behind something is heard by the path to each thing it falls on now, one path a frame. And
    the hand-rolled path's five rays round a source put one through any floor the source sat on: 0.3 m over a
    slab, a point 0.8 m off was in the room below, one ray in five clear, -14 dB at every band. Each point
    round a source stays in its own air now (a footstep in the flat above: -14 dB flat before, the slab's
    -38/-54/-81 after). Heavy rain on Cody's spot on the stairs: 26 dB to -9 dB; the floor 7 corridor 26 to
    -14 dB.
  - **The siren "popping through quietly"**: through the front entrance and up the stairwell to an open doorway
    on every storey. Each storey's corridor has a fire door onto its stair now (steel, push bar from the
    corridor, its closer shuts it), as an exit stair has; with the stairwell's storeys one space since the
    floods, a siren on Main Street reached floor 3's corridor at -56 dB mid (-71 before step 2), and through
    the shut door it is under -100. 37 doors, in the doorways' place, so no id moves; city.json regenerated. The
    short pops themselves (a car's mid band up 20 to 30 dB for a quarter second) are older. First put down
    to the simulator's transmission jumping for a moving source, they turned out to be the barrier search,
    still sources included (audit P1, above: the pavement's fixed, the floor 1 stairwell's left for the
    barrier model).
  - Lab: `--path-probe ... fields` gives each other place's field at the ear (`OpeningRoutes.FieldAt`, the
    level its reverb bus is set to) for the outdoors and every room within 30 m, and the worker's reflections.

  The wire hash is unchanged (nothing in Common or the library moved); the map changed, so restart the server.

## 2026-10-10

- Rooms flood from their points (regions become places, step 2), approved by ear 2026-10-11 (docs/GEOMETRY.md 12.6,
  "The flood from a point"). No box and no margin: a room's air is what its walls, floors, ceilings, shut leaves,
  openings and the open sky close in. The generators put an opening wherever two places meet with no wall (a
  stairwell's storeys, the car park's open sides, the tunnel's quarters and mouths, the concourse's thirds, between
  a house's rooms, a barn's doorway), and every part of a real place's footprint belongs to a room, on the maps and
  in the world's tiles (stored tiles are made again). City, Magnolia and Albany regenerated; no id moved, the new
  entities are written last. Heard most: a stairwell's storeys open to each other through the whole hole (up to 4 dB
  more between them), the barns no longer lose their sound out of their doorways, and houses whose wings were
  nobody's. A flood is faster (Albany 5.2 s on 8 threads): a block grows where its air reaches, keeping what it has
  flooded.

- No ambience beds at all (regions become places, step 1; Cody, 2026-10-10): the map's outdoor bed and the region
  beds, their provider calls (`PlayAmbientBed`, `StopAmbientBed`), `SetMapAmbience`, `PrefabTemplate.AmbienceId` and
  the map file's `AmbienceId` are gone; the maps are regenerated with that one line out.
  `RegionComponent.AmbienceId` and `MapManifest.AmbienceId` stay on the wire, unread and empty. No shipped map named
  a bed, so nothing heard changes. A prefab that names one is refused at load, as any field the loader does not read
  is.

- Sound library stage 5, first slice (docs/SOUND_LIBRARY_BOUNDARY.md section 18), merged the same day (10c1bcf7):
  the traced reverb's places and the weather belong to one audio world instead of the process. `TracedReverbSet` is
  an instance the FMOD provider holds and the acoustic worker is handed; `TracedReverb.Current` and
  `TracedEchoes.Current` are gone (a traced echo's rig carries its tracer). `WorldWeather` holds the wind, the
  run-off and the ground's water for one world: the session fills it from the server's broadcast, the client
  advances the run-off, and every tree, fire, fountain, drain, shore and the wind at your ears reads it.
  `WindField.Weather`, `MeanSpeed`, `Turbulence`, `Hold`, the static `Runoff` and `GroundWater.Shared` are gone;
  `WindField.Now()` stays the one world time. No sound changed: the renders and the emitter streams are the same,
  unregenerated. The wire hash changes (the weather files are in it), so server and clients are rebuilt together;
  nothing sent changed, and the door fingerprint is the same.

- The ground no longer comes up through the floors on Magnolia and Albany, approved by ear the same day with
  the rooms' measure. Since geometry stage 4 their
  floors are their footprints' prisms, and the grading of the ground under slabs took only boxes, so on a slope the
  dirt rose through the back of every house: footsteps were on dirt somewhere in 1,253 of Albany's rooms and 377 of
  Magnolia's, and those rooms measured their floors as a field. The ground is cut level under a prism's outline now,
  as under a road; the copies of the places in the world are made again (`WorldPlaces.FormatVersion` 3).

- Real weather for the world's real places, a design (docs/REAL_WEATHER.md); nothing built. Sources compared and
  checked 2026-10-10: Open-Meteo for the conditions everywhere, METAR to correct them near the ground, the NWS API
  later. How each real field maps onto the simulation and what has no slot yet; a 0.1 degree lattice with bicubic
  interpolation and a Barnes correction toward stations; monotone interpolation in time, rain cells that keep the
  hour's mean, fronts moved between hours; the server fetches and caches on disk, hands over to the simulation when
  the data stops, and keeps `/weather`'s held values above the real ones; privacy and attribution; six stages, 8 to
  13 sessions; seven decisions for Cody.

- Server and client agree on every room point on all three maps (docs/GEOMETRY.md 12.6 item 1). Rooms whose
  floods reach the same air past their margins flood as one; rooms that flood together are sent together across a
  tile's edge, as rooms joined by doorways were. Albany's 640 m "house" round 34414 Highway 99e (a bare
  `building=yes` way) is a building: a home is under a hectare in gen_osm. Albany regenerated. A flood over 64
  million cells keeps its boxes, and flooding takes 3 bytes a cell, not 5.

- Rooms measure themselves from their floods (docs/GEOMETRY.md 12.6 item 1, "Measured from their floods"), approved
  by ear the same day with the floors fixed (Cody: "everything sounds great. no complaints").
  A flooded room's volume, face areas and face materials come from the walls round its air, by a ray to the surface
  for each metre of lining, not from its box; the room lift, the routes' room absorption and the Sabine estimate read
  them. Rooms that do not flood (yards, streets) keep their boxes. What moved: the terminal concourse's acoustic-tile
  ceiling and the city houses' carpet and sofas are heard (the field through their doors 5.4 and 3.6 dB down), the
  tunnel's ends are no longer counted twice (2.5 dB up), and on the real places the box survey's grass and dirt
  ceilings are gone (a tiled bathroom 7.8 dB up). The client floods 1.5 s longer on the city (8 threads). The wire hash changes (Acoustics and Common
  changed); no message did.

- Rooms from their walls, switched on, approved by ear the same day (Cody: "everything sounds good";
  docs/GEOMETRY.md 12.6 item 1, "Switched on"). A point's room is the room whose flood holds it, on the server and
  the client alike: every indoor room is flooded through the walls with each door leaf shut, by the server after
  every change to its fixed geometry and by the client in each acoustic refresh. A region that does not flood (a
  yard, a street) keeps its box, and region ids are unchanged. Server against client at 24 points round every room:
  city 11,784 of 11,784 the same, Magnolia 10,510 of 10,512, Albany 22,509 of 22,512 (the rest fixed later the same
  day, above); 8 to 11 % of points are in another place than the boxes alone put them. Before it, the flood went to
  quarter-metre cells in a dense block per group of rooms, on threads, with air under the open sky told from air
  closed in and a roof's eave able to stop it (rooms open past their margin: city 49 to 7, Magnolia 874 to 3, Albany
  2,106 to 0; Albany 41 s to 13.4 s on one thread). The leaks it found were closed in the generators: a 3 cm slot
  over every door on the real places, a 5 cm slot over the city towers' glass front entrances, and roof-access
  doorways cut 1.6 m wide for a 1 m door. Magnolia, Albany and the city regenerated; the wire hash changes.

- Sound library stage 4 (docs/SOUND_LIBRARY_BOUNDARY.md section 17): rooms and openings are values. `Room` and
  `Opening` in OpenFPS.Acoustics carry what `RegionComponent` and `PortalComponent` carried; the acoustic map,
  `RoomAcoustics` and the generator take them, and `EntityAcoustics` (Common) makes them from the entities in
  entity order with the entity ids, so every region and opening id is what it was. Then `AcousticMap`,
  `RoomAcoustics`, `OpeningRoutes`, `FaceOpenings` and `AcousticVolumeGenerator` moved into OpenFPS.Acoustics,
  namespaces unchanged. The library's references to the game went from 565 to 384, all of them left for the
  world input (stage 6). No sound changed: the 17 renders and the emitter streams are the same. The wire hash
  changes (the files moved), so server and clients are rebuilt together; the door fingerprint does not.

- Geometry stage 4 (docs/GEOMETRY.md section 12), unheard. Shapes other than boxes, made from a few numbers by the
  same code on the server and every client and fitted to their collider's box: round columns and trunks, cones,
  balls and domes, outlines stood up (with holes), roofs from the straight skeleton of any footprint (hip, gable,
  shed, flat), profiles swept along paths. Each is a closed solid with its own surfaces (a flight's treads can be
  carpet, a roof's slopes are roofs) and its flat faces, which the echoes now mirror from (a ramp's echo comes off
  its slope). Magnolia and Albany regenerated: walls round each building's real footprint, the floor and a hip or
  gable roof of the footprint itself at every detail level, round trunks, kerbs on roads with sidewalks (Albany);
  Magnolia 13.7 to 14.7 MB, Albany 18.0 to 21.2 MB. The world's buildings (WorldBuildings) are built the same.
  Imported meshes: glTF 2.0 and OBJ through `tools/import_mesh` into `OpenFPS.Server/meshes` (docs/AUTHORING.md
  section 5), sent to clients and kept in their cache. The quick build has a Shape kind, and phrases:
  `/edit build stairs 14 steps up north`, `/edit build column 0.3 by 3`, `/edit build roof gable over the floor`
  (docs/WORLD_EDITOR.md section 19). Rooms measured by a flood from the walls exist as an instrument
  (`--geometry-parity only=rooms`); they were switched on later the same day (above). A home's ceiling is one over its whole footprint. Server
  and both clients must be rebuilt together (two messages appended; the wire hash changes).

- Sound library stage 3 (docs/SOUND_LIBRARY_BOUNDARY.md section 16): two new projects. `OpenFPS.Sound` holds
  every sound model and preset that was in OpenFPS.Common (92 files: vehicles, wheels, doors, glass, weather,
  nature, the ear, the loudness law, the weapons' numbers) and the synthesis from Client.Core's
  `AudioEngine/Core` (61 files, now `OpenFPS.Sound/Core`). `OpenFPS.Acoustics` holds the materials, walls,
  panels, layered constructions, diffraction, reflections, enclosure and the octree (12 files); the rooms and
  openings follow in stage 4. Geometry <- Acoustics <- Sound <- Common, and the server still never loads FMOD.
  Files moved unchanged, namespaces unchanged. First fifteen small fixes, each its own commit: the reference
  voice's levels in `Hearing.ReferenceVoice`, the body constants in `BodyConstants`, `RoadSurfaces.Default`,
  `WheelState.EncodeDemand`, `RenderRate.Default` for the synths, puddles from carriageways, the fire models
  told whether a thing is round instead of reading the collider enum, the loudspeaker's resampler and band split
  out of the FMOD folder, and five types out of mixed files. The library's references to the game went from 608
  to 565, and its references against its own layering from 53 to 0. The wire hash now covers the moved files
  (a client and server from either side of this refuse each other at login, as for any edit to Common); the
  door models' fingerprint moved with them and stayed the same (978619539e83), so door render caches are still
  good. No sound changed: the 17 renders are the same to the bit and the emitter streams are the same.
  Then (Cody, decision 4): `AcousticMap` and the octree were `[MemoryPackable]` but never sent or stored,
  so the attributes went and OpenFPS.Acoustics no longer references MemoryPack; `TransientSound` keeps it
  in OpenFPS.Sound.

- Far things sent less often: a far moving thing's once-a-second keep-alive now counts as a change when the
  thing has strayed from what the client predicts, so it goes again the tick after, as any other far state sent
  for a change does. Before, the keep-alive took the near-thing path, which never repeats. On a poor connection
  (DistantUpdatesTests, `--distant-updates net=poor`) a city car 543 m off turned from braking to pulling away
  on its keep-alive tick, that tick was lost, and the client carried it as still braking for six ticks: 0.74 m/s
  against 1.76, 43.2 % of its pitch off the server's track against 5.5 % for a client sent every tick. Now
  5.530 % / 5.530 %. The fault was there since the distant-updates merge (11a3c1c5); the floors round 2 merge
  (8406509a) regenerated city.json, which renumbered the entities and put that car's keep-alive (tick + id,
  modulo 30) on its turn. The client and the wire are unchanged; only which ticks a far state is repeated on.

- The physical-source placement test failed for the campfire (78.1 dB voiced against 63 declared) since the
  fire merge (b9b2991f), but the game was right. A placed fire's collider is its bed (FireSpec.KeyForPlaced,
  docs/FIRE.md 12.2), and the test puts every kind on a 4 x 4 m box: 16 m² against the campfire's 0.7 m bed is
  10 log(16 / 0.49) = 15.1 dB more fire. The test now reads the level from the placed key. A new test places
  every fire preset on its own bed (as the fire pit prefab, /spawn fire and a burning thing are) and finds each
  at its own declared level and size with its key unchanged, and twice the bed 3 dB up. The city's one fire,
  the pit at 58 Alder Street, is the approved 0.9 m fire at 67 dB.

- The borrowed-voice Doppler test failed after the engine CPU merge, but nothing in the sound was wrong. An
  engine synthesizes the same stream to the bit whether its channel takes it at 0.8, 1 or 1.25 times real time,
  before the merge and after. The test measured the "true" pitch half a second after placing a stock car at
  200 km/h, while the driver was still settling it (5815 to 6015 to 5803 rpm). With the crank's period smeared,
  the exhaust's own resonance near 316 Hz came within 0.005 of it in autocorrelation, and the valve solver's
  change (78058077, sound changed within the seed's spread by design) tipped the pick to the pipe. The two
  readings at 1.25 were right all along: following the play position gave 397 samples (the revolution's 496
  over 1.25), the own cursor 492. The test now lets the engine settle for 2.7 s and checks it has. A new test
  holds the stream bit-identical at all three rates and each reader at the crank's measured pitch: own cursor
  496 / 492 / 501 samples at 1 / 1.25 / 0.8 (within the cursor's 1 % pull), following 496 / 397 / 620 against
  496.3 / 397.0 / 620.3 expected. No engine code changed; fingerprints unchanged.

- The world has buildings outside the real places (docs/WORLD_STREAMING.md, "Buildings on the world's tiles").
  Overture's footprints (Microsoft's, OpenStreetMap's, USGS lidar heights) are read by the server itself, by
  HTTP byte range from Overture's GeoParquet on S3: only the footer of a file and the few columns of the row
  groups a tile needs (about 2.3 MB covers a row group of 18,000 buildings), kept in `world/sources/overture`,
  all from one release (2026-09-23.1). New server-only package: Parquet.Net (MIT, fully managed). Each
  building is built as gen_osm.py builds a place's at medium detail, ported to C# (a test holds the port to
  Magnolia's map: 1,503 of its 1,506 medium-detail buildings the same in every part within 1 cm; in the other
  3 two equal front walls tie and gen_osm's rounding picks the other): walls, floor, roof, a ceiling in a
  home, one room, a front door facing the nearest road, set on a level pad; sheds, garages and barns are solid
  boxes. Without addresses a house is "House off Main Street", a shop or church by its own name. A building is
  stored whole by the tile its middle is in and the ground is graded under it in every tile it touches, the
  same whichever is made first. Driveways too: OpenStreetMap's, and gen_osm's made-up one for a house without.
  Each tile records its buildings' sources and licences. Generator version 4. Not yet: addresses, lots and
  lawns, high detail. Try `/join world address 401 Market St, Tomball, TX`. Unheard.

- The loudspeaker, redone as one model (Cody: "redo this item so it's designed properly and correctly.
  Make the resulting audio actually low quality and sound like a megaphone speaker too"). Renders and
  what to listen for in inbox/loudspeaker-2026-10-10. Approved by ear 2026-10-10 (Cody: "sounds good
  as I heard it").
  - Before: the PA played its recording clean and full-band, placed as "full scale out to 12 m"
    (its speech stood for 117 dB SPL at a metre), and its cone was one flat gain, so behind the horn
    was the same voice 9 dB down. The megaphone's cone took 26 dB off behind it and nothing else.
  - Now a recording names the loudspeaker it is played through (`Loudspeaker` on a prefab's emitter,
    appended to SoundEmitterComponent; a "loudspeaker" model in the library, so the editor can make
    more). The client renders the program once through the speaker's chain (LoudspeakerChain, a
    worker, 0.3 s for the PA's line, 0.9 s for the megaphone's loop): a voice compressor and the
    volume control; an amplifier that clips at its rail, with a battery's sag on the megaphone; a
    driver as a mass on a spring under the horn's load with a travel limit (a stiffening suspension, a
    force factor that falls off) and a coil whose resistance rises as it heats; a horn whose mouth
    stops coupling below c/(πD) and sends part of the wave back down its folded path (the ripple and
    honk), and the fold's resonance. Nonlinear stages at four times the mixer's rate.
  - Calibrated, not fitted: one watt gives the datasheet's sensitivity over its band, and the drive
    puts the diaphragm at its travel headroom at rated power at the horn's cutoff. Presets, cited in
    the code: `pa_horn` (Atlas AP-15T: 15 W, 106 dB 1 W/1 m and 116 dB at 15 W over 500-6000 Hz,
    ±5 dB, 70 degrees at 2 kHz), `megaphone` (TOA ER-1206: 6 W rated, 10 W max on six AA cells,
    450-6000 Hz at -20 dB; 110 dB 1 W/1 m from the Monacor TM-17M), `megaphone_shouted` (the same
    with the peaks 16 dB into the clip). Measured: the PA's response is inside ±5 dB but for 500 Hz
    (6.3 dB under the band's mean, under its 546 Hz cutoff); its coverage 76 degrees against 70; the
    megaphone 19 dB down at 450 Hz and 16 dB at 6 kHz.
  - Declared levels come out of the model: the PA's speech 106.0 dB SPL at a metre (gated; peaks
    124), declared at 134.0 dB full scale with the buffer kept as a speech line is (-28 dBFS); the law
    places it with a 12.6 m reference. The megaphone 105.3 dB (clipping 8.6 % of samples), shouted
    109.0 dB (22.5 %). Against before: the PA's speech 11 dB quieter at every distance (at 5 m on the
    axis 92 dB against 103; 100 m down the street 66 against 77, before air and ground); the
    megaphone's 6 dB louder (105.3 against 99.6 at a metre).
  - The beam per band (Radiator): the mouth as a piston of its own diameter, 2 J1(x)/x (Kinsler and
    Frey), with the unflanged pipe's all-round share 1/(1+(ka)²) that ExhaustRadiation uses, and the
    housing under both; six octave bands. Behind the PA, against its axis: 250 Hz -0.2 dB, 500 Hz
    -2.4, 1 kHz -10, 2 kHz -22, 4 kHz -33. It replaces the cone for these voices on both paths (a
    band-split unit ahead of the HRTF, so FMOD's fallback panner gets the same voice) and the flat
    cone is not set. A room is fed with what the speaker radiates all round, band by band: a second
    unit ahead of the voice's own-room send carries the power, the beam unit after it the beam over
    that power. Copies off walls get the beam the way the sound left for that wall (mirrored through
    the wall), and the traced echoes the radiated share. The bands are a Linkwitz-Riley tree (one-pole
    splits leaked, and the two units in a row came out 3 dB loud and bright). Cost: 42 us per
    1,024-sample block per unit in a Release build, 0.2 % of a core, two units a loudspeaker voice;
    nothing allocated in the callback; timed in "Mixer time" as "loudspeakers".
  - A repeating one-shot (the PA) between its firings is placed afresh (AudioEngineFacade.Refresh):
    the budget had re-applied the submission it started with, and the "placed at a position ... ms old"
    warning came up the length of the line. Refresh never starts a play.
  - Lab: `--loudspeaker bench|game`. Tests: LoudspeakerTests. The emitter stream replay is regenerated:
    SpatialEmitter gained Radiator, RadiatorBandEnergy and RadiatedGain, and nothing else in the
    streams moved.

- The gas hob, round 2 (docs/GAS_HOB.md section 11; Cody on round 1: the tick "a little too present",
  "kind of loud", and "you kept the clicking going long after the burner was lit"). Renders and what to
  listen for in inbox/gas-stove-2026-10-10/round2.
  - The cook lets go as soon as the flame catches. Round 1's hand held every knob 3.5 s after the flame
    caught (a European flame safety hob's hold): 14 sparks after the light, the last 3.3 s after. The
    default hob (`hob4`, prefab `gas_hob`, what the interact key lights) now has no flame safety and the
    cook lets go 0.36-0.84 s after it catches: 3 sparks after, the last 0.72 s after.
  - Two more kinds, each a preset and a prefab. Flame safety (`hob4_ffd`, `gas_hob_flame_safety`): the
    knob is held, and the sparks go on, until the thermocouple holds (3.0 s) and 1 s more, Bosch's 4 s
    (Miele asks about 8, AEG and Electrolux at least 10). Auto re-ignition (`hob4_reignite`,
    `gas_hob_reignition`): the module sparks while a knob is on and stops when it senses the flame by
    rectification, 0.1 s after it reaches the electrode.
  - The spark corrected to its anchor. Measured against fourteen recorded hobs octave by octave (tick
    energy over the flame), round 1 had 8-15 dB too much at 1-4 kHz, where the ear is most sensitive.
    Two estimates made it: the heat four times the measured lighter spark's (1.5 mJ) and a 30 µs
    duration fitted to the recordings' microphone roll-off. Both now come from the lighter itself
    (0.36 mJ, 3 µs): within 2 dB of the recordings' median over 1-8 kHz on average, 2 kHz still 6.6 dB
    over (the hob top's image). Through the game the tick is 9-13 dB lower at 1-4 kHz, the same at 8 kHz.
  - The cap's ring was 24 dB under the crack [estimate]; from the blast's impulse on the cap it is some
    80 dB under, so it no longer rings. The module's own tick is heard through the hob's tray (15 dB and
    a mass law above 1 kHz).
  - The kitchen in the renders. Round 1's was a bare box of tile and plaster, RT60 0.93-1.0 s; real
    kitchens average 0.68 s (Jackson and Leventhall, fifty kitchens). The lab's kitchen now has its
    units, wall cupboards, a hood and a table: 0.67 s. The game's room model was not at fault, and the
    game is 6-10 dB drier at a metre than a diffuse-field kitchen, as the reflections' trim makes it.
  - The recordings' tick peak over the flame is 29.7 dB median over all fourteen, not "about 40" as round
    1 read it. GasHobTests: the hand lets go within a second, the flame safety hob is held 3.3-4.5 s, the
    re-ignition module stops itself, the crack's 2 kHz octave is under its 8 kHz, nothing rings after it.

- Water runs over the ground (docs/RUNNING_WATER.md section 13; docs/MATTER.md step 4). Every world tile and
  every map on the survey works out once which way each 2 m cell drains (Priority-Flood and D8, from the tile
  and the 50 m round it its roads are graded in; a map of a real place routes its whole ground at once) and
  stores it with the tile (generator version 5, after the buildings' 4: stored tiles are made again; places
  copied again). The tiles are joined across their edges; hollows keep water as ponds and puddles, or drain
  through a road's culvert where a road holds them back. The rain runs off each surface by TR-55's curve
  number (a road nearly all of it at once, a lawn or the woods nothing for the first 30 to 40 mm) and down the
  lines with each surface's own travel time, plus groundwater base flow; the server sends the state to
  clients. Where enough gathers, a running-water voice is placed automatically, one every 20 m: rivulets,
  roadside ditches, creeks and water over paving, none near water a map placed by hand. Magnolia: 749 lines
  (128 km), 4,152 voices, its biggest creek 3.9 km² and 4.8 km long; by it 8.4 L/s dry, 75 after ten minutes
  of heavy rain, 12 half an hour after; a roadside ditch 0, 13.3, 0.8. Puddles in the road's own dips splash
  under the wheels. For the fire: `GroundWaterSystem.AddWater` (a bucket, a hose, a burst main runs downhill
  and soaks in), `WetnessAt`, `WaterReaching`. Renders: inbox/water-over-terrain-2026-10-10. Common changed (a
  wire field appended): the server, both clients and the Windows zip go out together. Approved by ear
  2026-10-10 ("water over terrain sounds good").

- Fire that burns what is there, stage 1 (docs/FIRE.md section 12; Cody, 2026-10-10: fire driven by what
  is a fuel source, not a grid). Approved by ear 2026-10-10 ("new fire sounds good as well"); renders and
  what to listen for in inbox/fire-fuel-2026-10-10.
  - A fire fills the shape it is given: a rectangle, a circle or an outline (`FireShape`), its bodies laid
    inside it and its places spread by its own second moments. The key says the shape
    (`fire:<preset>/lit=<s>/shape=c0.9`); a placed fire takes it from its collider, so a fire pit scaled up
    is a bigger fire and a round collider is a round bed. The fire pit prefab's collider is now its 0.9 m
    bed: the pit at 58 Alder Street is unchanged.
  - Crackle at the bed, roar in the flames: nine places at the burning fuel (crackle, fizz, events, as
    approved) and three above them at the middle of the flames (the roar). The approved presets keep
    their heat release, life and events; their roar comes from the three places above (FIRE.md 12.9).
  - Fuel is a property of things (`FuelCatalog`, from sound, material and size): a Foliage box off the
    ground is a tree (its litter, its crown, its branches), Wood on the ground a trunk, a stump or a pile
    by its proportions, a vehicle a car, a map's fire a fire always burning. Land cover has a hook.
  - Things catch by the heat they receive (radiation from the flames, flames leaning in the wind touching
    them), kept by each fuel's own law (thick wood's flux-time product, thin fuel's mass and water), by
    brands the plume lofts and the wind carries onto receptive dry fuel, by a surface fire under a crown
    intense enough to take it (Van Wagner), and by lightning (every ground flash is offered to its map's
    fire). A gap with no fuel stops a fire; brands jump it downwind (`FireSpread`).
  - Weather: dead fuel follows the air's equilibrium moisture and the rain; living fuel keeps its water.
    Rain on a fire is boiled off by tall flames and reaches a small fire's fuel: a cloudburst puts a
    campfire out, light rain barely touches it. Heard as the roar collapsing, steam hissing and drops
    popping, then the char ticking as it cools (`FireSynth.Quench`, `SoundEmitterComponent.Quench`,
    appended). `FireSpread.AddWaterAt` / `AddWater` / `WaterOn` are the interface for hoses, buckets and
    water over the terrain (water at a point, and how much reached a burning thing); water on oil makes it
    flare. The fire's own wind round a big fire is designed, not built (FIRE.md 12.6).
  - New presets for what burning things burn as: `stump`, `wood_pile`, `tree_crown`, `tree_trunk`,
    `litter` (a new `FireFuel.Litter`: light crackle, nothing settling or falling).
  - The server runs the spread per map (`FireSystem`, stepped once a second off the tick thread) and keeps
    one emitter per burning part. `/spawn fire PRESET` lights a thing its neighbours can catch from;
    `/spawn fire lightning` strikes what stands highest ahead; `/spawn fire water` puts a hose on it.
  - AudioLab `--fire spread timeline|cost|game`.

- World editor phase 3 (docs/WORLD_EDITOR.md section 18). Tried with tests; the editor dialog works with
  Orca (Cody), NVDA untried. Changed on this map (F12, Edit tab; `/edit changed`): the things from the map file that
  were moved, turned, resized, renamed or removed, with what was done and where, each put back as the
  map file has it (`/edit putback #ID`), one undo. Versions of a map (World tab; `/edit map save NAME`,
  `versions`, `restore NUMBER`): the whole of a map's edits saved by name and restored as one undo, the
  map's state saved first; on a map of your own, `/edit map bake now` writes the edits into its file
  (refused for the server's maps, which programs write: city.json stays byte for byte gen_city.py's).
  Roads, paths and railways (Place tab; `/edit route`): laid by walking them (a point every metre, the
  straight stretches joined) or typing points, with width and surface; a railway on the ground, raised
  on pillars or underground in a tunnel of its own, with stations, level crossings and a train that
  runs at once; they are the map's own RoadData and TrackData at load. Not joined to other roads, and a
  railway is a loop: what the road and rail code cannot carry is listed in the doc. People (World tab;
  `/edit person`, `/edit walkers`): characters with a name and voice whose day keeps to places chosen
  from the map's bus stops, entrances, lobbies and squares, and how many people walk the pavements per
  100 metres. A thing made again from its map entry now keeps the entry's door sides and room
  materials. Both clients' dialogs update a line of words in place. WorldEditorPhase3Tests.

- Struck things (docs/MATTER.md 7.5, step 2 of its order of work). A thing's tap, knock or bump is now made
  from its own material, shape and size by modal synthesis: bars, plates (with wood's grain), free sheets,
  tubes, sheet boxes and solid blocks (Rayleigh-Ritz), each mode's frequency, loss and radiation from the
  material table, struck by a fingertip, a knuckle (fitted to the door-knock recording, 2.7 dB), a palm, a
  boot's toe, a body or a steel rod through Hertz contacts. Walking or running into something is a palm,
  a toe and a shoulder striking it: a stud wall's board over its cavity, a glass door loose in its latch,
  a fence pale on its bolt, a car's panels. The level is anchored to the footstep takes. Shift+E with no
  door in reach knocks on whatever is in front of you; /tap taps it with a fingertip. Rendered once per
  key on a worker. `--struck` (renders, fit, anchor). Renders in inbox/struck-things-2026-10-10, heard by
  Cody the same day with notes (todo.md, "Bump sounds"). StruckThingsTests.

- The material table (docs/MATTER.md 2.4, step 1 of its order of work). AcousticRegistry has 50 materials:
  26 new ones in families (aluminium, stainless steel, cast iron, copper, brass, bronze, lead, titanium;
  granite, sandstone, laminated glass; oak, pine, maple, plywood, MDF with their grain; PVC, acrylic,
  polycarbonate, nylon, foam; sand, clay, ice, snow; fabric), and every material now also carries its
  family, Poisson's ratio, how its loss moves with frequency, its stiffness across the grain, hardness,
  roughness, strength, specific heat, conductivity, melting point, water uptake and vapour resistance, each
  with its source. Fuel fields wait for the fire work. Aliases (Steel, Aluminum, Soil, Porcelain and so on)
  read their material. An unknown name is logged once as a warning instead of passing silently as Generic.
  The 25 materials that were there keep every figure they had: no sound changed (the render fingerprint
  and the emitter-stream replay hold). `--materials` prints the table. AcousticRegistryTests.

- Floors, round 2 (Cody on inbox/floors-2026-10-09: "I can't hear anything on the game level ... the
  +40db samples, it's fuzzy and the sound cuts out"). Renders and what to listen for in
  inbox/floors-2026-10-10.
  - Most of the fuzz was the files: the lab's capture was 16-bit without dither, a voice through the
    floor 4 to 11 steps tall (9 to 25 sample values per file), and turned up 40 dB that is grain and
    holes (10 to 28 runs of exact zero per file) the game does not make. `--floor-render` now also taps
    the mix in 32-bit float (`capture-float.wav`), and renders are cut from that.
  - A voice that ends or is stopped keeps its units for four mixer blocks (85 ms) before they go back to
    their pools. FMOD says a one-shot has stopped while it still mixes its last block, and the units
    taken off before it left that block unfiltered: a 2 ms broadband click at the end of a step heard
    through a floor, often louder than the step (30 to 42 such 8 ms windows in a 7 s walk on the new
    floor, none after; `--eq-onset` showed FMOD's EQ itself starts and changes cleanly). Every voice
    behind a wall had it.
  - A new voice gets its first attribute pass (direction, distance law, path EQ, sends) before it is
    unpaused; its first block played at the emitter's bare volume through the EQ gains its pooled unit
    kept. A room's bus is silent while its traced stage is bypassed: a bypassed stage passes its input,
    and a room's sends are taken before the walls.
  - The city's towers lay one 15 cm slab between storeys (`FLOOR_SLAB` in gen_city.py; Approved
    Document E's 365 kg/m2, the 152 mm slab of RAL-TL15-332 and NRC's tests), not a floor slab and a
    ceiling slab of 25 cm each. Floor heights and stairs are where they were; a storey's ceiling is the
    underside of the slab above (35 cm higher). The floor between flats loses 37.9/54.0/over 80 dB
    (low/mid/high), against 40/54/83 measured; it was 49.6/72.9/96.8. A shout overhead is 12.5 dB(A)
    louder in the flat below, the same both ways within 1.5 dB.
  - Levels against real flats (speech at ANSI S3.5's efforts, a 15 cm slab, a furnished room): a shout
    upstairs reaches about 28 dB(A) below, a call 21, normal talk 8. Under the loudness law (0.45) a
    shout sits 11 dB nearer normal talk than in life; with that the game is within 4 dB.
  - The "14 dB louder one way" of 2026-10-09 was one such click at the end of one line.
  - The talker in `--floor-render` is a player entity (the client follows their voice with the
    simulator's answer every frame, as in play), the lines include a call (LoudDb), and the beacons
    are off in memory, not through the player's beacons.json.

- People the server walks treat doors as people do (Cody, 2026-10-08; docs/DOOR_TYPES_EVENTS.md, "What the
  server's people do with a door"). Alex and the drivers from parked cars note how they find a door and open
  it if it is shut. Once through, they let a door with a closer, motor or sensor shut itself; shut an outside
  door without a closer behind them, however they found it; leave an inside door as found going in and shut it
  going out ("in" is more doorways from the outside, or the smaller room). The shut is by hand, so it is the
  same swing and latch from the door's own model as a player's, 0.4 to 0.9 s after the doorway is clear. Who
  is about does not change the rule (Cody, 2026-10-10); this reverses 2026-10-02, when a door found open was
  left because a rider had shut Brandt Court's door on Cody. Only a body holds the leaf: it waits while
  anybody is in the doorway or the leaf's way, then shuts. Closers start back 1 s after the last person leaves
  the doorway (Cody, 2026-10-10: "close on their own after a second of them leaving"); they waited 3.00 s,
  measured, on the push-bar, glass front and glass pull doors. A closer has no timer of its own, so the 1 s is
  the leaf held only while somebody is in the doorway box; the sweep and latch, 3.6 to 4.1 s, are unchanged.
  Until somebody has been in the doorway since it opened, it waits 2 s more for whoever opened it to walk up,
  so a door opened and never gone through still starts back 3 s after it is fully open. Over an hour on the
  city with somebody parking every 20 s and Alex keeping a cold night: 175 openings of 22 doors (17 house
  front doors, a patio door, the five towers' entrances), the longest open 22 s, none left open, and the 352
  walkers through no door. Magnolia: 1,323 doors, none opened in an hour, since nobody there goes indoors yet.
  Server only. NpcDoorTests.

- The world has its roads and woods outside the real places (docs/WORLD_STREAMING.md, "Roads and woods on the
  world's tiles"). A world tile is made with OpenStreetMap's drivable roads, each way in its own width and
  surface, laid in pieces on the ground as gen_osm.py lays a place's (a test holds the port to Magnolia's map:
  70 of 70 pieces round the spawn within 0.03 mm and the same height and turn), sidewalks where tagged, a
  named place over each road and at each junction, the ground graded under them, and the woods from the land
  cover (canopy volumes, trunks, the wind in the trees). Decided from whole ways, never the tile, so tiles
  agree whichever is made first: a road across an edge is stored once and graded under on both sides, and the
  shared edge is one line of posts. OpenStreetMap comes from Overpass a 0.05 degree region at a time, all at
  the data of 2026-10-01, kept in `world/sources/osm`; nothing generated reaches into Magnolia's or Albany's
  tiles. Downtown Tomball: a tile 22 KB stored, 12 ms to lay; made over the network 0.6 to 3.2 s a tile,
  3DEP's time as before. Generator version 3. Not yet: paths, rail, water, and traffic on these roads
  (buildings and driveways followed the same day, above). Try `/join world address 401 Market St, Tomball,
  TX`. Unheard.

- The world's ground has its land cover (docs/WORLD_STREAMING.md, "Land cover for the ground"). Outside the
  real places a world tile's cells were all dirt; now each 2 m cell is what ESA WorldCover 2021 says is
  there: woods are a leaf-litter floor (Foliage), grassland and wetland Grass, built-up Asphalt, lakes Water,
  fields, scrub and bare ground Dirt. Read by byte range from WorldCover's Cloud-Optimised GeoTIFFs, a 1,024
  pixel block at a time, and kept in the store's regional cache (`world/sources/worldcover`), so a block is
  fetched once and the tiles in it are made offline after. With no land cover to be had the tile is dirt and
  the log says so. Each tile carries WorldCover's attribution (CC BY 4.0). Generator version 2: stored tiles
  are made again when next wanted. `world.json` `"LandCover": false` turns it off. Unheard.

## 2026-10-09

- World editor: Place lists Buildings and Vehicles first (docs/WORLD_EDITOR.md section 17). Vehicles are
  every preset /spawn vehicle takes, by name; placing one parks it beside you (or at the build cursor),
  one undo takes it away, and it is kept in the map's overlay and parked again on restart, never written
  into the map file. Buildings holds building_box and groups saved as a building (/edit building NAME,
  or Save as a building in the F12 dialog). Category audit of the 88 prefabs: building_box to Buildings,
  stairs and ramps to a new Stairs and ramps, seating and soft furniture to Furniture and seating,
  brick_arch to Walls and fences, sound_emitter and the three beacons to Sounds.
- World editor: everything placed on a map, wherever it is. The Edit tab's "Placed on this map" (and
  /edit placed [WORDS]) lists it nearest first with distance, compass direction, who placed it and when;
  a filter keeps what has every word (or is within N metres). Remove it (or Delete in the list, asking
  first) and /edit remove #ID [#ID ...] take things away from anywhere, one undo; Go to it (/edit goto
  #ID) puts you beside one, on your own map or with the move permission. The overlay records PlacedBy
  and PlacedAt on new additions; older ones say "placed earlier". No wire change.

- No crack where far-ring ground meets 2 m ground (docs/WORLD_STREAMING.md, "Coarse ground in the far
  ring"). The 7.8 m ground's edge posts are raised until its edge is nowhere under the 2 m edge, and it
  hangs a skirt from its edges down to its floor, for rays and in the Steam Audio scene. On all 364 of
  Magnolia's seams, none of 33,274 grazing rays and 1,064 lines of sight under the seam get through (3,082
  and 22 did). Lines of sight changed by a swap: 187 of 19,600 (were 186). No wire change: a client knows
  coarse ground by its 33 posts more than 2 m apart; 2 m ground, the server's included, is unchanged.
- Engines cost less, with the sound changed by design this time (Cody approved the four levers left by
  the bit-exact pass below). Renders and what to listen for in inbox/engine-cpu-2026-10-09. Costs are
  `--pool-cost offline` (32 street voices on one fast core) and `--pool-cost machines`. Merged 2026-10-10
  (64c0f070) after Cody heard the renders: the phased pass-by that did not sweep was the lab's panned
  capture, not the game.
  - The valve solver brackets the answer from its first guess: the residual rises at least as 1/Z, so
    one step of the residual times Z lands on the far side of the root, and two evaluations bracket it
    where the old bracket took two of its own and left thousands of pascals to search. A Newton step on
    the slope the valve's last solve ended with comes first; the first guess carries the valve's flow on
    rather than its outgoing wave. It stops at 1 Pa (was 0.2) and halves the bracket when regula falsi
    crawls. 2.3 evaluations a solve on a street, against 5.8. The orifice law takes one power, not two.
    32 street voices 2.80 core-seconds per second of sound against 2.26 (19 % less); push mower 35 ms a
    second against 31, riding mower 48 against 41. Measured against changing an engine's seed: level
    and third-octave balance across 58 renders move by the same amount (0.11 against 0.14 dB of level,
    0.32 against 0.40 dB a band). The old solver missed the root by tens of kilopascals where a nearly
    empty cylinder meets a port at its pressure floor; the new one finds it (EngineRenderCostTests).
    AudioLab `--pool-cost render DIR [wide|steady] [seed=N] [only=NAME] [secs=S]` for the comparisons,
    `--game-levels set=engine-cpu` for the scenes.
  - Far engines run at half the rate. An engine 15 dB or more under the loudest machine around you
    (FmodAudioProvider.ChooseEngineDetail; back to full within 12 dB) runs as a twin at 24 kHz, its
    outputs interpolated back up by a 16-tap windowed sinc; the tyres, fan and body stay at 48 kHz. The
    hand-over is never a cut: the twin takes the engine's state (crank, cylinders, plenum, gas, the tones'
    phases), runs beside it for 0.15 s with its crank held to it while its pipes fill, and the two are
    crossfaded over 0.1 s at a gain that keeps the power of two signals as alike as the warm-up measured.
    A reduced voice costs 36 % less (32 street voices all reduced: 1.45 core-seconds per second against
    2.27). Sixteen street machines at a steady speed play within 0.64 dB reduced (0.19 on average), the
    bands up to 8 kHz 0.9 dB apart, nothing from the engine above about 10 kHz; no step or click at a
    hand-over beyond the engine's own. Never for the vehicle you ride in. `/enginedetail on|off`,
    OPENFPS_ENGINE_DETAIL=0 (all full) or =always (all reduced, for listening). EngineDetailTests;
    AudioLab `--pool-cost render DIR handover`, `--pool-cost offline detail=reduced`,
    `--game-levels set=engine-solo`.
  - The distant-car cycle cache (todo, "Cars in full detail"), per engine for now. A reduced engine running steadily
    replays its own last six cycles (crank turns through the cycle's zero, so each holds every
    cylinder's firing once) in a random order, never one twice running, joined by crossfading each
    head into what followed the last cycle in the recording, at the same crank angle; each plays at its
    recorded length, so the cycle-to-cycle variation stays. Steady: the same pedal, load, gear, ignition
    and governor, speed within 2 %, gas temperature, manifold and boost settled, the starter silent and
    no pop or misfire bang in the set. A hunting idle or a lopey V8 stays live. The engine is taken up
    again where it stopped, at the same crank angle, when anything changes, and after 4 s regardless to
    record a fresh set; the outer engine reports the set's speed meanwhile, so the driveline and the
    governor hold. Sixteen street machines cruising for 40 s: within 0.05 dB of the engine live at half
    rate, bands 0.14 dB apart, the same 50 ms level spread and sharpest sample changes. 32 far voices over
    40 s: 1.08 core-seconds per second, against 1.74 at half rate alone and 2.53 in full. A cruising far
    car replays about 60 % of the time, an idling diesel about half. OPENFPS_CYCLE_CACHE=0 for an A/B.
    The shared, baked grid per engine type is still to come.
  - Mowers (EngineSynth underneath) get the same: a mower 15 dB under the loudest machine runs its
    engine reduced (MachineVoiceState.Detail, SmallMachineSynth.EngineDetail). Steady is now judged on
    each cycle's mean pedal and load, since a governor moves the pedal within every cycle; a replay lets
    go at half the entry's tolerance, so a load that drifts (thicker grass) is taken up live. Every
    engine: the starter's two constants are worked out once (a power every sample, starter or not), the
    exhaust jet keeps its band's corner until it moves a per cent and its Lighthill factor until the gas
    temperature moves (an exponential and a double eighth power every sample), and the half-rate
    interpolator skips silence and multiplies in vectors. Push mower 30 ms a second in full against 28,
    reduced 12 standing and 16 pushed; riding mower 39.5 against 38, reduced 14 standing and 27 driven
    over grass. Reduced is 0.4 dB over full on both, the replay within 0.05 dB of the half rate.

- Logging out in the world and back in returns you to the same spot, through the loading screen, facing
  the way you faced; the landing map if the ground there cannot be built within 30 s.
- Ground at 8 m in the far ring (docs/WORLD_STREAMING.md, "Coarse ground in the far ring"). A tile you have
  only in your far ring is sent with its ground at 7.8 m (32 cells a tile) instead of 2 m, and again at 2 m
  when it comes within the full radius; the tile you stand in is always 2 m, and the server's ground is
  always 2 m. Magnolia's join at medium: 942 KB of definitions (1,179 KB on the wire), was 1,513 KB with
  2 m everywhere; Albany 1,112 KB, was 1,613. About 1 % of near-ground lines of sight in a tile change when
  it is swapped, once, at the full radius. `TerrainTileComponent` gained a method only: no wire change of
  its own (Common changed already for WorldLoading).
- Magnolia and Albany are in the world (docs/WORLD_STREAMING.md, "Places in the world"). `/join world
  magnolia` arrives at the map's own spawn among the same houses, roads, lawns, named places and traffic,
  on the same ground (within 2 mm of the map's). Each thing goes to the world tile its middle is in, rooms
  with their doorways; the ground is the map's posts graded the same way; roads, junctions and traffic go
  whole to the frame that contains the place. The tiles are kept in the world store marked as placed: the
  cap never drops them, and they are copied again when the map changes. Magnolia is 196 tiles, 5.1 MB. A
  stored tile is now read off the tick thread and put in at most 6 ms a tick. The maps still work on
  their own. WorldPlacesTests.
- Magnolia and Albany on the world's grid at 2 m (docs/GEOMETRY.md 11.3). `fetch_place.py elevation`
  asks 3DEP itself for 2 m cells on the place's UTM grid (the 1 m lidar), the same request the world's
  tiles make, so the map's ground and the world's agree to the half centimetre (the world's was 0.9 m
  under the map's at Bobcat Lane). `gen_osm.py` lays the map on that grid (UTM less the 2 m post nearest
  the origin, `tools/utm.py`), so the map is the world's tiles moved, never turned (`MapData.Utm`). The
  ground ships beside each map as `maps/places/ID.elevation` (the same bytes as elevation.json). Spawns
  moved under a metre: Magnolia `/tp -11.2 23.2 1`, Albany `/tp -25.3 -10.6 1.4`. Road pieces overlap
  5 cm at their joins. Terrain against the survey: 99 points in 100 within 3 cm (was 14 cm).
- The world is built before you get there (docs/WORLD_STREAMING.md, "Building ahead"). Arriving with
  `/join world PLACE` or F6 waits on the loading screen ("Building the world: 12 of 41 tiles.", said every
  5 s) until every tile within your far radius is built, then you stand in a finished ring. Moving, the
  tiles are made in order of how soon you could reach them, from your speed and heading, and anything
  you could reach within 30 s is wanted however far; the rings round the places in world_places.json are
  made at start, after anything a player wants (`world.json` "Prebuild"). A driven car is braked to a
  stop short of a tile not built yet and told so once. Measured with the survey at 3 s a tile: walking,
  running and a 30 m/s car never meet an edge; above about 65 m/s one can. New message `WorldLoading`
  (45), so Common changed: new Windows zip and server update together. WorldLoadAheadTests.
- The world editor is a dialog (docs/WORLD_EDITOR.md section 16), in both clients. F12 opens it on a
  map you may edit; elsewhere F12 does nothing at all. F12 again, Escape or Close shuts it. Tabs
  Place, Edit, Build and World, changed with Control+Tab and Control+Shift+Tab (or Control+Page Down
  and Up). Place: search, category, prefabs with their descriptions, where it goes, Place, Preview,
  Place again, and the Control+B form's floor, wall, roof, door and window. Edit (was Select, Selected
  and Held): things near you, Space ticks several, find by name or number, the chosen thing's
  position, facing and settings as labelled boxes, Apply changes, Bring to me, Duplicate, Row of
  copies, Delete (asks first), and moving, turning and grouping what is ticked. Build (was Library):
  models by kind and prefabs by category, Duplicate first, fields, versions, where used, replace.
  World (was Map): weather, time and ground, spawn, map size, Rooms and areas (was Places and rooms),
  beacon rules, editors, pinned models, map information (was Test tools). Undo, Redo and Close under
  every tab. Placing keeps the dialog open and the game says "Placed: ...". `/edit` typed still opens
  the menus, and the MUD still gets them. New commands: `/edit move to EAST NORTH UP`, `/edit face
  DEGREES`, `/edit select drop #ID`. `EditorMenuItem` gained `Section` and `Checked` (appended), so
  Common changed: new Windows zip and server update together. Orca works (Cody, 2026-10-10); NVDA untried.
  EditorDialogTests.
- Bans. `/ban NAME [DURATION] [REASON]` (30m, 2h, 7d or 4w; none is until lifted), `/unban NAME`,
  `/bans`. A new permission, `ban`, for Moderators and above, grantable and allowed in custom roles.
  Nobody bans an owner or themselves; below the Owner only a role above the target's, and a protected
  account only by somebody protected. A player on the server is removed at once; at login a banned
  account hears "You are banned until 14 October, 18:00 UTC: spamming." (only after the right
  password). Ended bans lift themselves. Kept in four new `Users` columns, added in place to an older
  database (backed up first, as before). Accounts only, no address bans. docs/SERVER_SECURITY.md,
  "Bans". BanTests.
- `/setmapsize EAST NORTH HEIGHT [force]` on a map you own (or any with `maps-any`); on its own it says
  the size. The south-west corner at the ground stays put, so nothing moves. Refused, with a count and
  up to three names, if things or the spawn point would be left outside, unless `force`. People past
  the new edge are brought in at their next step; natural ground is laid again under the new size.
  Kept in the map's overlay, undone by the editor's undo, and offered in the editor's Map menu as a
  typed item. Refused on the server's generated maps. `MapSettingsUpdate` gained appended members
  (the play area), so Common changed: new Windows zip and server update together. MapSizeTests.
- The build dialog, Control+B (docs/WORLD_EDITOR.md section 15), in both clients, on a map you may
  edit; elsewhere Control+B does nothing. What (floor, wall, roof, door, window, prefab), the size in
  metres, the material (from the library's floor, wall and roof prefabs the acoustic registry knows) or
  door type, where (in front, at your feet, at the build cursor) and facing. A door or window can be
  fitted into the wall in front of you: the wall is cut into the pieces round the opening and the door
  or window put in it, joined to the places either side; one undo puts the wall back whole. Placing
  keeps the dialog open with its values and focus on What; Escape, Cancel or Control+B close it.
  Values are kept per kind for the session. `/edit build KIND FIELD VALUE ...` does the same from the
  command line. No wire change. Orca works (Cody, 2026-10-10); NVDA untried.
- A protected Owner role (docs/CODY_ASKS_2026-10-08.md item 8). The Owner has every permission;
  the Admin has every one but the new `owners`, which makes an owner or changes an owner's role. The
  seeded `admin` account is the Owner, and a server started on an older database makes `admin` the
  Owner if no account is one. The Owner role cannot be created, changed or deleted with `/role`
  (a custom role called `owner` in an older `roles.json` is not loaded), `/grant` and `/revoke`
  refuse an owner, `owners` cannot be granted or put in a custom role, and `/setrole` never takes the
  role off the last owner. `UserRole.Owner` is appended to the enum: Common changed, so the Windows
  client and the VPS server need the new build.
- Names in chat: the name, the team in brackets, then the role if it is not an ordinary player:
  "admin [Mafia] Owner: hello", "sean [Mafia]: hello", "bob Builder to all: hello". A team message
  leaves the team out. `ChatMessage.Team` and `ChatMessage.Title` are appended; the GTK and Windows
  clients share the format in Client.Core, and the MUD reads the same names.
- Staff in chat (the admin chord) and the "Where is" item in the people menu include owners.
- World editor: an item that asks for a value ("Type a value", "By degrees, typed" and the rest) opens a
  dialog with one labelled text box instead of the command line, in both clients. The box holds the
  value now, selected; its label gives the unit and its description the range and help. Enter applies,
  Escape cancels; a value out of range is refused with the reason and the box stays open with the text.
  EditorMenuItem gained appended members, so the build hash changed (new Windows zip and server update
  together). docs/WORLD_EDITOR.md section 14. Orca works (Cody, 2026-10-10); NVDA untried.
- The traced reverb of the room you are in costs 38 % less on the mixer thread, with the same sound
  (--tail-cost, fully optimised, one core: 3,051-3,104 us a 1,024-sample mixer block before,
  1,890-1,920 after; 14.4 % of a core to 8.9 %; Cody: "the reverb seems to work great now"). Two changes, each the same output as before to float
  rounding (null tests: 127-131 dB under the output, -135 to -171 dBFS at a loud room's level):
  - The directional part (SharedInputConvolver) convolves in two levels: each response's first 1,024
    samples in blocks of 256, every block, and the rest in blocks of 1,024, once a mixer block. A
    quarter of the multiply-adds and of the response read from memory, the same delay. 268 us a
    256-sample piece to 147.
  - The field and the directional part go through one head response per direction instead of one
    each: the effect is linear and both turn with the head alike. 285 us a piece to 126. The one
    difference: a direction whose directional part was silent for a block used to skip its effect,
    holding back that effect's last few milliseconds until it next played; now nothing is held back.
  - Any other audible room's stage is Steam Audio's own convolution of the whole two-second,
    nine-channel response, about 500 us a piece each, and is unchanged.
- The engine render pool costs about 12 % less, every sample unchanged. On a street (32 live voices)
  the twelve EngineRender threads took about six cores. The time is the synthesis itself, not the pool:
  the workers sleep between sweeps, render nothing that is not playing, and a voice costs the same
  rendered on one thread. Sampled with eu-stack (`--pool-cost offline ptracer`): the valve solver is a
  third of an engine (twenty evaluations of the orifice law a sample on a V8, two powf each), the
  waveguides a fifth. The orifice law's constants are worked out once per gas, the valve solver no
  longer evaluates the bracket end its first guess replaces, the waveguide keeps its read slot instead
  of dividing for it, the pipe keeps its admittance, the crank's sine and cosine are taken once per
  cylinder, and constant filter coefficients and levels are no longer recomputed every sample. 32 street
  voices on one core: 3.10 core-seconds per second of sound against 2.74; a push mower 52 ms a second
  against 39. 58 renders (every vehicle preset, nine scenes, mowers, a piston aeroplane) are
  bit-identical before and after (`--pool-cost render DIR wide`, `--pool-cost diff`). Bit-identical is
  the only safe test: an engine voice is chaotic enough that a one-ulp change in one power grows to full
  scale within seconds. EngineRenderCostTests holds each change against the code it replaced.
  The hybrid CPU inflates what top shows: the pool's threads land on the 3.3 GHz cores and read about
  half as much again as the same work on one fast core.
- The last four probable bugs from the 2026-10-07 housekeeping. Renders in inbox/probable-bugs-2026-10-09
  (the hull's blows approved by ear 2026-10-09; the scattered echoes not yet heard).
  - A wave's blow on a moored boat's hull lands at its own sample in the block. It landed at the start
    of the block, 0 to 2.7 ms early (1.2 ms on average, measured on the aluminium hull's blows). Levels
    are unchanged.
  - The fire's fizz has its own part, `FireSynth.FizzPart` (lab: `parts=fizz`). It was scaled by the
    crackles' part, so muting the crackles in the lab muted the fizz too. The game's fire is unchanged to
    the bit (every part is 1 in the game).
  - `AcousticPathData.ReflectionId` is read since 0e0e5ae6. `Scattering` is read now too (Cody asked).
    A recording's copy off a wall is split as the wall splits it. The mirror share stays a clean copy.
    The scattered share goes through the engines' EchoDiffuser in the mixer (EchoWashState, a unit at
    the input end of the copy's chain). Walls of scattering 0.05 or less (glass, marble, still water) are
    left exactly as they were.
    - A recorded loop's copy (a PA) is one voice: √(1 − s) clean plus √s smeared.
    - Your own step gets a second voice beside its clean copy off a first-order wall: √s of the copy,
      all smeared, coloured by the wall but without the mirror's roughness loss. This is what one-off
      sounds have had since 2026-09-28. Before, the scattered share was dropped.
    - Claps and gunshots are unchanged.
    - Off brick, a step's echo now spreads its energy over 19.8 ms instead of 4.2 ms, crest 20.2 dB
      instead of 22.6 dB, and 4 dB more of it.
    - AudioLab: `--probable-bugs scene=scatter wall=Glass|Brick`.
  - A preset's donor engine is no longer held as a new engine. Held, it ranked first for 2.5 s, took a
    slot inside the budget, and the car at the budget's edge was let go and rebuilt (with every borrowed
    voice restarted) each time a donor arrived.
- The PA through a shut glass front door. Cody: "I'm in the Selby lobby and I hear the megaphone I put
  outside clear as day through the apartment building door. Do all manually placed items have a sound
  leak issue?" No. A placed thing is added to the map before the world is built, as an authored one is
  (MapOverlayStore.ApplyBefore). Every sustained source outside a glass front door leaked the same way,
  authored or placed. One-off sounds were not affected. Renders and what to listen for in
  inbox/pa-leak-2026-10-09; approved by ear 2026-10-10. Changing OpenFPS.Common changes the wire hash,
  so the server must be restarted and the Windows zip rebuilt with it.
  - Over the top of a shut leaf. The city's glass front door leaves are 2.10 m tall in 2.15 m doorways.
    The barrier search went round the leaf over its top edge, through the 5 cm slot, as if nothing stood
    above it: -7/-12/-20 dB from the PA into the lobby, against the leaf's -18/-28/-45
    (`--path-probe explain`). A way round a leaf that stands in its doorway is no longer taken. Going
    round it means going through the doorway, and the opening's own transmission already covers that
    (OpeningRoutes.BarrierPathDifference).
  - Thin panels in Steam Audio. Its transmission rays step about 2 cm past each hit (`--thin-panel`:
    19 mm of glass lost a third of its decibels, 21 mm the whole). A thinner box was crossed as two
    faces where SteamAudioScene counts on three. The 12 mm glass leaf passed -12/-19/-30. Boxes thinner
    than 3 cm are now traced 3 cm thick, and what they let through still comes from their true size. In
    the city: five glass front doors, four automatic sliding doors and two sheet-metal roofs.
  - Into the lobby, door shut, sustained voice: -7.0/-12.2/-20.1 dB before, -18.1/-28.0/-44.6 after.
    The one-shot path and the routes by the openings already gave -18/-29/-45. Rendered through the
    game's mixer, the lobby was 3.4 dB under the pavement outside the door and is now 16 dB under it.
  - The "Voice 8955 was placed at a position NNNN ms old" warnings are a false alarm. A repeating
    one-shot is submitted once each time it starts and not between starts, so its placement ages through
    its 2.5 s announcement. Its path is updated every frame, and it does not move.
  - Lab: `--path-probe` takes `explain` (the barrier search spelled out), `emitters` (sounding entities
    near each source as the client gets them) and `overlays=DIR` (the editor's edits laid over the map).
    `--thin-panel` measures Steam Audio's direct transmission through one panel against its construction.
    `--pa-leak` renders the PA scenes through the real provider.
- Layers in contact are one panel. A city floor is four boxes touching: a 3 cm plaster ceiling, the
  storey's 25 cm ceiling slab, the next storey's 25 cm floor slab and 4 cm of carpet. Each was paid as
  a wall of its own, the carpet with its free-hanging table figure (20 dB in the low band), and Steam
  Audio lost faces where two boxes touch, so the floor took 53 dB in the low band for a voice upstairs
  and 67 dB for footsteps on the same floor (the "15 dB too quiet in the lows"); the hand-rolled tracer
  took over 100. Now solids in contact count as one construction (`Constructions`): sheets facing the
  same way whose faces touch or overlap and share some of their face. Fixed solids only: a door leaf is
  hung, and a block (a bed, a sofa) is not a sheet. The airtight layers are one bonded plate (masses
  summed, bending stiffness about the common neutral axis, loss factor by the stiffness each brings); a
  porous layer on an airtight one adds its weight and nothing else; a stud wall keeps its cavity
  (`WallTransmission.LayeredBandGains`). The tracer and the legs of routes group the solids they cross
  one straight after another. Steam Audio, which only multiplies what each face it meets lets through,
  is given each construction's outer faces only, cut where the layers change, each carrying the whole
  construction's figure (`LayeredFaces`), so a construction is met exactly as one box. The city floor is
  now 49.6/72.9/96.8 dB (low/mid/high) everywhere and both ways; one stud wall (17.6/41.1/49.3) and two
  walls with a corridor between (29.7/68.9/82.5) are unchanged. The city has 506 constructions; the
  scene has 11 % more triangles (77,232 to 85,908) and takes 130-200 ms more to build at load.
  Measured against a lab-tested 152 mm slab (RAL-TL15-332, STC 54: 40/54/83 dB on the same bands), the
  floor is still 10/19/14 dB heavier: the map lays 50 cm of concrete between storeys (a slab per
  storey's floor and another per its ceiling). Lab: `--layers` (and `--layers map=city`),
  `--floor-render`; `--path-probe` prints the line's walls as constructions. Renders in
  inbox/floors-2026-10-09.
- A gas hob, as a physical model (docs/GAS_HOB.md; Cody: "gas stove, tick tick tick tick whoosh").
  Renders and what to listen for in inbox/gas-stove-2026-10-10.
  - The knob on a plug valve, pushed in to turn from off; the injector's jet (natural gas at 61 m/s
    through 0.72-1.28 mm, flows within 1 % of the manufacturers' tables); the mixing tube drawing in air;
    the first gas sweeping the head; one spark module sparking every electrode 4.17 times a second
    while a knob is held in; a spark lighting a burner only when the mixture it crosses is rich enough
    for its energy, so sparks fail because of the gas, not by chance; whatever gas has gathered burning at
    once in the light-up; the flames; a thermocouple holding the gas on; the pop as a flame is quenched
    in its ports when turned off, and the safety valve's click 16 s later.
  - The sparks, the light-up, the roar and the pop are one law, p = (γ-1)/(4πrc²) dQ/dt, the fire's. The
    spark's crack is anchored on a measured piezo spark (Scheuer and DeCorby 2024); the hiss is
    Lighthill's.
  - Fitted against fifteen recordings of hobs (used as the measure only, never played): ticks 43 dB over
    a large burner's roar (their median about 40), the flame's octaves within 1 dB of their median from
    250 Hz to 2 kHz, light-ups 15-20 dB over the flame for 140-360 ms (theirs about 16 dB, 220 ms).
  - Levels at a metre: every burner on full 47 dB, the large burner 43 dB on full and 22 dB on low,
    sparks 84-90 dB peak.
  - Prefabs `gas_hob`, `gas_hob_propane` and `gas_burner`. The interact key at one lights the next burner
    on full, or with every burner lit turns them all off. The state is the sound key (settings and when
    they changed), so every client hears the same light-up, and a player arriving later hears it as it
    is. A new model kind, `gas_hob`, in the model library and the world editor.
  - AudioLab `--stove levels|render|game`.
- Far things are sent less often (Cody's list of 2026-10-08, item 4; docs/WORLD_STREAMING.md, "Far things
  less often"). A moving thing 150 m or more from a player goes to that player at most 5 times a second,
  with how it is changing as the server has it (its speed's rate and its heading's turn, eight bytes, only
  when not zero), and early the tick the client's carrying of it would stray by a fifth of what is
  inaudible; a state sent for a change goes once more the next tick. What a player rides, drives or carries
  goes every tick. The client carries each far thing between its states on the server's numbers and steers
  onto the next one, so Doppler, an engine's road speed and a train's notch come from the server's own
  velocity. Merged 2026-10-10 (11a3c1c5) on the acceptance test below; not yet heard in play.
  - The acceptance test (DistantUpdatesTests, and `AudioLab --distant-updates`) runs the city on the real
    server with a car passing at 108 km/h, an airliner flying over, the light rail and the walkers, and two
    players side by side, one sent everything every tick. On a home connection, everything beyond 150 m:
    bearing within 0.010 degree, pitch within 0.122 %, the largest change from one mixer instant to the
    next the same to the millimetre, a train's notch a step early or late on 12 steps of 32,400.
  - Bytes per player standing in the city: 1.33 to 0.62 Mbit/s 40 m from the railway (54 % less), 1.33 to
    0.69 at the spawn point (48 % less); datagrams 128 to 65 and 73 a second.
  - On a poor connection (one tick in ten out of order, 2 % lost) both clients leave the server's track by
    the same amounts (0.017 degree, and up to 23 % of pitch where the stream ran dry), the one sent less
    often never further. What is sent every tick now takes a late or lost tick the same eased way, which
    changes it on such a connection (not measured against the client before).
  - Wire change in Common (EntityState.SpeedRate and Turn, a flag in StatePacking): the Windows zip and
    the VPS go out together.
- Terrain from real elevation and one world in tiles (geometry stage 3 with world streaming stage 2,
  steps T1, T2, W1 and W2; docs/GEOMETRY.md section 11, docs/WORLD_STREAMING.md "Stage 2 as built").
  - T1: a tile of ground is a heightfield of 2 m posts in the triangle world, with a material per cell, on
    the wire as `TerrainTileComponent` (`ColliderShape.Terrain` appended) and in the acoustic scene; a
    steep bank is a wall.
  - T2: Magnolia and Albany stand on the survey's ground: houses on level pads, roads and drives pitched
    along their run, lawns, trees and props on the ground. The 3 km dirt slab is gone.
  - W1: the world store in the server's folder (`world/`, gitignored): 250 m tiles keyed on the UTM grid,
    made on demand from 3DEP, two at a time, kept under a 20 GB cap (`world.json` `CapGigabytes`).
  - W2: one world. `/join world PLACE`, `/join world address STREET, TOWN, STATE` (the Census geocoder)
    or a latitude and longitude; frames of the world served as maps; tiles loaded round each player;
    a tile not built yet stops you at its edge with a low tone and "Not built yet. Wait here, or turn
    back."; F6's list has two parts, the world and maps. `MapManifest` and `MapSummary` gained appended
    members, so Common changed.
- The three bugs of 2026-10-08 (docs/CODY_ASKS_2026-10-08.md items 9, 10 and 11):
  - E picks what you face: a shut door and a car in reach are weighed, the one within 60 degrees of
    where you face first, else the nearer (it opened the apartment door behind Cody beside a car).
  - Alex waiting in a lobby stands clear of the doorway, so the closer shuts the front door (his spot
    was inside a leaf's width of it).
  - `/weather` reads the sky over your own map: "Clearing." while a cleared front's rain still falls,
    "Rain coming in." before it starts. A cleared front's rain now stops; it eased off but never reached
    zero.
- The weather rolling on its own draws a new front every five minutes on average (Cody); it was about
  once a minute, so the weather never settled.
- The trace threads (TracedReverb, TracedEchoes, LateField) lower themselves to nice +10 on Linux, where
  `ThreadPriority.BelowNormal` does nothing. Measured first: the mixer's cost is the traced reverb's
  convolution, not tracing, so reflections in their own process were dropped.
- A gradient backdrop behind the main menu and the game window, in both clients (dark blue to steel blue,
  light text above 6:1). Nothing in it is read aloud.

## 2026-10-07

- Trains, the budgets and the city after Cody's session (14:44-15:40: "sounds are cutting out
  especially with the trains and even the fountain", "the freight sounds a little staticy", "the road
  bumps texturing is too tonal like hollow", "where I'm standing I should hear the train horn", "the
  city is more dead"). Renders and what to listen for in inbox/trains-and-city-2026-10-07.
  - A train is a handful of voices (docs/TRAINS.md, "Voicing a train"). Each source of a train was a
    voice of its own, all stepping one synth under one lock: the fifty-wagon freight held 130 voices,
    emptied the binaural pool (60-84 voices played without HRTF: "the sound went mono"), took the mixer
    over 100 %, and every render worker that reached one of its taps waited on the lock, so the cars on
    those workers starved (up to 3,224 starves a second). Its voices were started 913 times in nine
    minutes. Now at most four voices for the rolling stock and engines, grouped by what the ear can tell
    apart from where you stand, plus the horn and the bell while they sound; engines, fans, drives, horn
    and bell render once each on lanes in the render pool; the rolling stock renders in the voice
    through one chain per kind of bogie (linear: forty bogies through one chain measure +15.9 dB against
    +16.0 for forty sources). In the lab scene by the Main Street crossing: 6 train voices at most, none
    without HRTF, no starves.
  - Every bogie of a train shared one track's filters, stepped once per bogie per sample, and a bogie
    radiated its roll and each blow separately: the rail's modes ran at many times their rate and folded
    back as hiss (the freight's static: its 2, 4 and 8 kHz octaves 5, 8 and 2 dB over what they are now,
    against the rest of its spectrum, in a capture of the session against a render from the same spot;
    4.0 discontinuities a second in the capture, 0.4 to 0.7 in the render). Each
    bogie has its own track and radiates once a sample. The rolling anchor had been raised 12 dB to make
    up for the loss and is back at 92 dB (the six-coach train passes at 82 dB at 7.5 m at 80 km/h again);
    at 12 m the freight is as loud as before, the six-coach train 1 dB louder, the light rail 3 dB
    quieter. A bogie's declared level now carries the track's roughness, as its synth does.
  - A train first heard is already running: its diesels used to crank and catch each time it came into
    earshot. A train's voice left empty is held four seconds before it is let go (no voices coming and
    going round a curve), and a voice whose diesel lane is late plays on without that engine for the
    moment instead of starving whole.
  - A voice let go is released once its fade has been played, not when it was rendered up to 0.7 s
    earlier: every machine and car the budget gave up was cut at full level (the fountain, the gong).
  - The budgets take back what they give up: a voice comes back when the mixer has stayed 8 points
    under its ceiling for 3 s (it was 45 %, under what the city costs with little playing, so in the
    session the machines went from ten to one in the first 30 s and stayed there, sixteen cars out of
    budget for the hour). Held 30 s after a map load; a restore given up again within 15 s doubles the
    wait. The machine budget counts voices (24), a nearly empty binaural pool gives voices up, and a
    voice with no binaural stage is not started rather than played flat.
  - The render pool's workers share one sweep down the voices; the mixer load line says how busy the
    pool is, and a new "Mixer time" line where the mixer's time goes (MixerProfile). In the lab with
    31 voices: the six traced-echo rigs 12 points, the binaural stages 5, FMOD's own 6.
  - A tyre over a crossing's rail clacks: band-passed slap round 1.4 kHz, the rail's ring, a thump a
    fifth of the peak. It was the tyre's 90 and 200 Hz modes alone, 62 dB of one line over the rest.
  - /spawn train out [NAME] takes off a train put on with /spawn train.
  - Lab: --train-scene (a train on the city's loop through the whole client, with a census), --rail-cost
    [law], --wheel-strike. Tests: TrainVoicingTests, TrainVoicesInTheMixTests, AdaptiveBudgetTests,
    EngineRenderPoolTests, WheelStrikeClackTests, RailAndSignalTests.ABogieInATrainIsAsLoudAsItIsDeclared,
    RolesScopeTests.ASpawnedTrainComesOffAndTheMapsOwnStays. The light rail fingerprint is regenerated
    (twice: the track fix, then the anchor).
- todo.md audited: every item checked against the code, `git log`, this file and Cody's approvals.
  Done items (19, and the finished halves of 22 more) went to the new docs/DONE_2026-10.md, one line
  each with the commit or approval that closes them; partly done items say only what is left. New: a
  "Next, in order" section at the top and what waits on Cody's ear; the probable bugs, decisions and
  housekeeping finds from today's work; open items from the water, fire and wet-road docs. Docs
  corrected where the audit found them stale: docs/RUNNING_WATER.md (sections 5.4, 7 and 8: round 2
  built fall sizes that follow the flow, the gutter outlet's gurgle, the drip tail and taps),
  docs/SOUND_INVENTORY.md (rain and ear wind are built; the newer models listed),
  docs/COVERAGE_2026-10-06.md (TyreDemand and OnBreath removed), docs/WORLD_STREAMING.md (per-tile
  scenes came in stage 1b) and docs/NEXT_BODIES_WHEELS_ROADS.md (stage 4 status).
- Housekeeping (docs/HOUSEKEEPING.md) of the files the earlier passes left for others: the water synths
  (ShoreSynth, RunningWaterSynth and its Basin, EventSum, PowerLawNoise, Resonator, FallingWaterSynth),
  the water and texture spikes (WavesSpike, RunningWaterSpike, WaterCostSpike, NatureSpike, TextureSpike)
  and their tests (NatureTests among them), and the world editor tests. No behaviour, sound or wire change: the render fingerprints, the emitter stream replay and the
  library boundary pass unregenerated, and every comment edit was checked to leave the code's tokens as
  they were. Every performance note on the water's hot loops is kept.
  - Comments: 1,783 lines to 1,617. FallingWaterSynth's physics, sources and fitting history (the
    impact's refit, the lump cushion's three rounds, the glug share, the splash bands) moved to the new
    docs/RUNNING_WATER.md section 12, a sentence of each warning left on its constant; the shore's and
    the pipe's histories pointed at docs/WAVES_AND_SHORES.md and docs/RUNNING_WATER.md 11.1, where they
    already were. Corrected to what the code does: FlowScale (running water retunes its falls, it does
    not scale them), TapCount (taps, not places), a doc comment that sat on NoteShares put back on
    CloudShares, the pulse table's on the table. The build's doc warnings in these files are gone. The
    spikes' usage lists name the modes and arguments they read (`cycle`, `heard=`, `dry=1`, `noise=1`,
    `set=downpipes|taps|roof|round2|overflow`, `--nature`'s `steady= turb= tap= parts=`, `--textures
    wave`), `--water-cost` says to time on two cores or more, and the lab's `--help` lists `--waves`,
    `--running-water` and `--water-cost`.
  - Dead code, 66 code lines: ShoreSynth.LineOffset, a copy of RunningWaterSynth.LineOffset, which it now
    calls; parameters no body read (CloudOscillation's wave height, TapShape's spec); two fall fields set
    in FallingWaterSynth's constructor and set again by Tune before use; unused locals in
    WorldEditorClientTests; 55 unused usings.
  - Left for Cody, as `// TODO:`: a hull's blow lands at the start of its block, not at the sample it
    is given (ShoreSynth.HullPlate.Blow, up to 2.7 ms early); `--waves levels heard=` ignores `parts=`.
- The tests and lab instruments the housekeeping pass found checking nothing now check what they
  say. Every one passes; no production behaviour changed.
  - Walking into a wall for two seconds stops the body with its side on the face (the one step the
    old test took reached neither the face nor the wall's middle).
  - The turn keys are read from `ClientGameSession.TurnKeys` (now internal), not a copy of it.
  - The map's ambience is checked on the manifest the server sends (`GameServer.SendManifest`).
  - An aircraft is louder from some sides than others: airliner 9.7 dB between its quietest and
    loudest direction, louder astern; helicopter 3.2; turboprop 2.8; piston single 0.9, loudest in
    the disc plane by under a decibel. The comment that called a propeller strongly directional is
    gone: the model does not make it so.
  - Asserted where they were only computed: the smoothed tail ends 0.25 dB from its first trace; a
    lap is counted on the tick the distance wraps; a stud wall's mid band is 41.4 dB, between the
    published 36 (500 Hz) and 45 (2 kHz); in a bend the line asks the tyres for at most all their
    grip, and somewhere for all of it.
  - The water strike is at the round's speed after its metres of flight.
  - Names: `ColderAirMovesTheWholeCombDown` (sound is slower in cold air, so a fixed path's notches
    fall); `TheLeafSeatsFirstTheLatchAfterAndTheRingOutlastsTheBlow`.
  - The nullability warnings in PlaceNameTests, RealPlaceMapTests and WheelDynamicsTests.
  - Lab: `--gun-spec` renders its off-axis takes off axis, (1 + e cos θ) with e = 0.5, a guess the
    NIJ levels cannot check; `--speedway probe|walk|noecho` keeps the speedway; `--engine-trace`
    takes `muffler=` and `crank=`.
  - A ClientAudioSystem comment said a passenger's own velocity reads zero; the server gives it the
    vehicle's (docs/COMMON_NOTES.md, Walking).
- Housekeeping (docs/HOUSEKEEPING.md) of OpenFPS.AudioLab and OpenFPS.Tests, all but the water spikes
  and tests (Waves, RunningWater, Nature, Texture) and the world editor tests, being worked on
  elsewhere. Every spike kept. No test, assertion or tolerance changed, and no stored guard data
  touched; every comment edit was checked to leave the code's tokens as they were.
  - Comments: AudioLab 3,669 lines to 2,720, Tests 10,018 to 7,626. Narration and history cut; every
    measured figure, source and regression a test guards kept in a sentence; doc comments that sat on
    the wrong member put back on their own; the build's doc warnings in both projects are gone. About
    thirty comments corrected to what the code does (a test summary claiming a check it does not make,
    a lab flag advertised that nothing reads, the engine voice rendered by the pool, not in the
    callback). A spike's summary lists the arguments it reads. Reasoning that was in no doc moved: the
    new docs/TEST_NOTES.md and docs/AUDIOLAB_NOTES.md, docs/COMMON_NOTES.md (enclosure, not decay time;
    the clap), docs/CLIENT_NOTES.md (screen reader keys) and docs/THE_CITY_BLOCK.md (footfalls answered
    by the walls).
  - `--help` lists every instrument with the arguments it reads: --fire, --glass, --driving,
    --stair-walk, --early-tail, --map-travel, --nan-mix, --nan-walk and --mic were missing, the
    mixer-thread harnesses have a line each, and --engine-levels takes no preset (it measures every
    machine). The handler comments that repeated the list are cut.
  - Dead code: 1,203 unused usings (340 AudioLab, 863 Tests); the test fakes' SetAmbientBedVolume,
    SetListenerReverbField and GetPlaybackProgress, which implement no interface member any more;
    TestDeadline's unused generic overload; unused helpers (GroundVoiceSpike.Elevation,
    WheelDynamicsTests.Circle, BeaconAidsMutationTests.TransientSynthRoundTrip); write-only state in
    five spikes and a test fixture; parameters no body read in ten lab helpers and four spike entry
    points; unused locals in tests.
- The probable bugs the Client.Core housekeeping pass reported, one commit each (tests in
  ProbableBugsTests; renders in inbox/probable-bugs-2026-10-07).
  - A map change forgets the old map's one-off sounds. `WorldAudioPlayer.Clear` had no caller, so on
    /join a sound queued for its moment, a first hearing still rendering, a line or a part of the
    thunder being followed, and thunder still being worked out all carried into the new map, placed by
    the old one's positions. It now runs on travel and on leaving the world, and stops the voices it
    was following.
  - `[MethodImpl(AggressiveOptimization)]` moved from `EngineVoiceState.QueueStrikes` (a game-thread
    one-liner) to `Synthesize`, the per-sample loop it was meant for. No sound change. `--engine-cost`
    (Release, three runs each): steady state unchanged; at tier 0 (tiering pinned) 1-2 % less per
    block (i4_economy 1,202 to 1,175 us, diesel_truck 1,521 to 1,503, v8_muscle 2,176 to 2,161 leaving
    out a 2,752 outlier). The rest of the tier-0 penalty, about 30 %, is in what the loop calls.
  - Steam Audio pathing stays off. docs/CLIENT_NOTES.md, "Steam Audio pathing is off", says what turning
    it on would take (a reader, a rule against OpeningRoutes and the barrier search, probes fine enough,
    doors) and what it cost when it ran, for Cody to decide.
  - A footstep model's key keeps its speed to the half metre a second (`Footsteps.Key`): it doubled it,
    so a walk at 1.4 m/s named itself "3" and read back at 3 m/s. AudioLab only; the game plays the bank.
  - A map entry's own form (a ramp laid as stairs, `Form` over the prefab's) is kept when the world editor
    makes the thing again (a new prefab version), copies it, puts a deletion back, and when the overlay
    copies the entry. Each of them made the prefab's form, or a box. Server only.
  - A jump's landing plays a take from the LANDING bank: it asked for an impact of force 0, a footstep,
    so every landing was a step take. Placed at a step's level as before; the landing takes are recorded
    7 to 10 dB over the walk banks' medians. Your own landing still has no bone-conduction lift (your
    steps have 8 dB), so at your own feet a landing comes out about as loud as a step. Unheard; renders in
    inbox/probable-bugs-2026-10-07/3-landing.
  - A sustained recording gets no ground reflection: only engines and physical models do, inside their
    voices. The test was `physicalKey != null` of a string that starts empty, so every looping recording
    had one: the speedway's four PA speakers played their speech over the asphalt's bounce, the comb that
    flanged when speech had one (docs/CLIENT_NOTES.md, "Speech has no ground reflection"). One-off sounds
    are unchanged (impulses keep theirs). Unheard; renders in inbox/probable-bugs-2026-10-07/2-ground.
  - A struck bell's clapper rests on it for its 12 ms (StruckBell): the end of the blow's contact, a fifth
    of a millisecond in, used to lift the clapper's damping again, so the hold did nothing. Held, the fast
    top modes lose more of the first milliseconds (the tram gong's first 11 ms fall 2.4 dB less steeply
    against the next 10), the ring is calibrated to the same RMS, and the blows stand higher over it:
    31.8 to 36.4 dB, where they measured 28.7 to 30.1. The bells' render headroom follows (crossing gong
    29 to 32, locomotive bell 31 to 35, tram gong 31 to 37); under the old figures the tram gong's blows
    were squared off by up to 5 dB. In the game at 5 m the tram gong's sharper blows push the master
    limiter (10 dB of gain reduction, 5 before), so its average comes out 4.5 dB lower. Unheard; renders
    in inbox/probable-bugs-2026-10-07/5-bell.
  - Not a bug: `SetSimulatedReverbDecay` ignores its high and low decay ratios, and a room's colour still
    reaches the reverb. The tail is the traced response (no parametric unit is left), coloured by the
    materials it is traced with. Measured through the whole mixer (`--probable-bugs scene=rooms`), a clap's
    tail per octave: the carpeted flat decays 0.6 to 0.8 s, the tiled stairwell 1.35 to 2.2 s, its top
    octaves shorter than its middle (air and the tiles). The TODO is now a comment saying so. Renders
    in inbox/probable-bugs-2026-10-07/4-reverb-colour.
  - A sustained recording's copy off a wall stays on its own voice. The voices were numbered by the copy's
    place in the list of the four loudest arrivals sorted by surface, so a wall joining or leaving the
    list moved every wall after it to the next voice, which jumped from one wall's image to another's while
    it played (in a test yard, from the west wall's image to the north wall's, 42 m apart). Each voice now
    keeps its surface (`AcousticPathData.ReflectionId`, written and never read until now); a new wall
    takes a voice that is free and silent, or waits for one. `ReflectionIndex` is gone. Scattering is read
    only as the copy's width (`Spread`); unlike an engine's echo the copy is not smeared by it (a TODO).
    Unheard; renders in inbox/probable-bugs-2026-10-07/7-reflection-slots. The emitter streams were
    regenerated for the field that went (no other line changed).
  - The traced reverb's input is the bus's channels summed at constant power, not averaged (found by the
    todo audit). A room's bus is stereo in the game (two input channels with only mono claps sending),
    and FMOD upmixes a mono send to it at -3.01 dB a channel (`--probable-bugs scene=upmix`), so the
    average took every mono source's tail 3 dB under the -6 dB trim. The trim stays -6, so the tail is
    3 dB wetter than what was approved by ear on 2026-09-30 (Cody to judge whether -6 still holds). A
    clap's tail 150-400 ms after it, three renders each: the flat +3.3 dB, a street +1.6 (the facades'
    placed echoes share that window). Unheard; renders in inbox/probable-bugs-2026-10-07/traced-reverb-input.
- Housekeeping (docs/HOUSEKEEPING.md) of OpenFPS.Client.Core, all but the seven Nature files being
  optimised elsewhere (ShoreSynth, RunningWaterSynth, EventSum, PowerLawNoise, Resonator,
  FallingWaterSynth). No behaviour, sound or wire change: the render fingerprints and the emitter stream
  replay pass unregenerated, and every comment edit was checked to leave the code's tokens as they were.
  - Comments: 17,546 lines to 11,872. Narration and history cut; every thread rule, measured figure,
    source, Cody decision and regression fact kept in a sentence; doc comments that sat on the wrong
    member put back on their own (about forty); some sixty comments corrected to what the code does (the
    engine voice is rendered by the pool, not in the callback; a siren's oscillator is rectangular; the
    turbine scatters above 2.5 kHz; the solver is regula falsi; BogieVoice is a whole bogie; the reverb
    bus's HRTF stage is blended, never bypassed). The build's doc warnings in these files are gone.
    Reasoning that was in no doc moved: the new docs/CLIENT_NOTES.md (stair cues, breathing, riding,
    turn keys, taps, footsteps and the smoothed position, one-off echoes, the rain click, the bearing,
    the render pool, echo smearing, impacts, breath, air absorption, the near boundary, gain staging,
    traced reverb, the reflections trim), docs/COMMON_NOTES.md ("Footfalls" under Walking),
    docs/ENGINE_SYNTHESIS.md (the turbocharger, the starter) and docs/THE_MIXER_THREAD_CRASH.md (a
    callback does no I/O; userdata through the callback's own table).
  - Dead code, 752 code lines: members with no caller anywhere (the ambient bed's volume and
    diagnostics, GetPlaybackProgress, HasCategory, SteamAudioSimulator.GetPathing, ClientAudioSystem's
    OnBreath and TyreDemand, SpatialService.RaycastAll, EngineSynth.Reset, the reverb bus meter, the
    provider's unused send constants, InputCommandMapper.Unbind, ClientGameSession.Bind, about fifty
    diagnostic getters); TolkSpeechOutput (no head uses it); write-only state (LocalPlayerState's room,
    map and weather copies, the Steam Audio stages' diagnostic RMS, voice states' spec copies, the
    boundary processor's per-sample loudest tally); parameters no body read (EarWindSynth.Control's dt,
    its AudioLab and test callers updated); 296 unused usings. LibraryBoundary's file list and one
    allowance follow.
- World editor, the phase 2 leftovers (docs/WORLD_EDITOR.md section 13), each with a test that failed
  before it (WorldEditorLeftoversTests). Unheard.
  - A thing made again by a new prefab version or a new model carries on as it was: an open door stays
    open (made shut at its doorway and swung open again) with its lock, a fire keeps the moment it was
    lit, a machine or a tap that was off stays off.
  - Vehicles written as parts lists in machines/ are library vehicles: listed, edited through VehicleSpec
    on their parts list, with versions, pins and templates.
  - A map holding a weather has its own lightning: a held storm flashes while the server is clear, a
    held clear sky has none while the server storms.
  - A prefab's lists (MissingFaces, RoomMaterials) are editable item by item: `/edit model set KIND ID
    LIST[N] VALUE`, the new `/edit model add KIND ID LIST [VALUES]` (a copy of the last item for a list
    of records, such as a fountain's falls), and `remove`, every change checked whole by PrefabValidator.
  - A placed group can be held again (`/edit select group`) and moved, nudged or turned as one
    (`/edit held move|nudge|turn`), one undo; the overlay keeps which placing each part came from. Still
    separate things, not a composite.
  - No wire change.
- The water models are cheaper, and sound the same (docs/WAVES_AND_SHORES.md 8.2). The smoothing round
  had made the surf, the shingle and the harbour wall dearer; most of it was single bubbles ringing.
  A bubble is now worked out a vector of samples at a time, a splash's noise in a loop the JIT keeps in
  registers, and a shore's crowd noise, events and hull a block at a time with its places side by side.
  One core (a Zen 5c at 3.3 GHz), one stretch or source: surf 29.4 % to 5.8 %, shingle 37.9 % to 7.2 %,
  harbour wall 4.1 % to 2.5 %, lake beach 3.1 % to 1.0 %, pond bank 2.0 % to 1.1 %, creek 9.9 % to
  1.9 %, the gutters, drains, downpipes and sinks about half. Only the bubbles are not bit-identical:
  every place of every preset differs from before by 90-125 dB under the signal (AudioLab
  `--water-cost null`); through the game every scene of the approving rounds measures the same within
  what two takes of one build differ by. The render fingerprints of rain on asphalt and in a puddle
  were regenerated for it (-159 and -132 dB). Renders: inbox/water-perf-2026-10-07. AudioLab
  `--water-cost` (cost per preset, a null test between builds, the cost of a bubble and a splash).
- The CI hang (run 37576816453, shard 2: `PresenceTests.ALoginIsAnnouncedToEveryoneElseOnTheAllChannel`
  silent for 30 minutes). Not SQLite: every `ClientGameSession` a test built, sound or not, queued the
  whole door prewarm (164 renders) on the thread pool, and a pool thread that finished one took the next
  from its own queue before anything else. After WorldEditorClientTests' five sessions a work item
  waited 71 s on twelve cores; on a 4-core runner the login's password check (a `Task.Run`) waited past
  the hang timeout. The prewarm now runs on four threads of its own, so the pool stays free in the game
  too (the rain survey, route builds, a first-heard sound waited behind it), and a session without
  sound renders nothing. Tests that wait on a login or registration fail after 60 s with the pool's
  state (`TestDeadline`) instead of hanging. The `SqliteConnection.ClearAllPools()` calls in seven
  classes cannot race another class's connections: the assembly runs one test at a time.
- Windows client against the GTK client. The world editor, the new messages, the driving keys,
  /editorkeys, the settings' driving switches and the game menu's cues are all in the shared session
  or already there; what differed was in the head:
  - Every spoken line is logged as `[SAY]`, as on Linux; the log is the only record from the Windows
    player. A change between NVDA and SAPI is logged and silences SAPI, a line NVDA refuses goes to SAPI,
    and SAPI is called under one lock.
  - The loading screen honours the session's "do not speak this" ("Logging in..." cut off
    "Reconnected." through SAPI).
  - The keypad with Num Lock off reached the game: Windows reports keypad 8 as Up and keypad period as
    Delete, told apart from the arrows only by the extended-key flag. Dropped, as GTK does.
  - The key help in the game window names the driving keys.

- Housekeeping (docs/HOUSEKEEPING.md) of OpenFPS.Common. No behaviour, sound or wire change: no
  MemoryPack member moved, the render fingerprints, the emitter stream replay and the library boundary
  pass unregenerated, and every comment edit was checked to leave the code's tokens as they were.
  - Comments: 15,800 lines to 10,701. Narration and history cut, every warning, measured figure and
    source kept in a sentence, doc comments that sat on the wrong member put back on their own (about
    twenty), and some thirty comments corrected to what the code does (a push bar's travel and closer,
    a siren's square wave, the racing line's smoothing, a wheel's ten bytes on the wire). The build's
    doc warnings for misplaced comments, missing parameters and ambiguous overloads are gone. Reasoning
    that was in no doc moved: the new docs/COMMON_NOTES.md (reverberation, where a room ends, a region
    is not a room, car windows, walking, the racing line's arc length, machines as parts, the loudness
    ceiling, the park tree), docs/DOOR_TYPES.md (Model history), docs/ENGINE_SYNTHESIS.md (the body and
    the muffler case) and docs/FOOTSTEP_SYNTHESIS_RESEARCH.md (Session 10).
  - Dead code, 247 code lines: members with no caller anywhere (sixteen AcousticConstants, six Loudness
    levels, AdminGun.IsKey, ModelKinds.SoundPrefix, ModelLibrary.IsBuiltIn, Rainfall.TryParseRate,
    LightningSchedule.RateNow, WindWaves.PhaseSpeed, ShoreSpec.ReferenceSea, RainPlate.EnergyIn and
    ForcedPeak, EarlyReflections.LegIsClear and a dozen more); unread fields and constants in the door
    models, each checked not to draw from a random generator; parameters no body read
    (PushBarDoor.RenderClose's latch swing among them, its AudioLab and test callers updated); 116
    unused usings.
- Housekeeping (docs/HOUSEKEEPING.md) of the server, Geometry, Native and both client heads. No
  behaviour, sound or wire change: the render fingerprints, the emitter stream replay and the library
  boundary pass unregenerated.
  - Comments: narration and history cut, every warning and measured fact kept in a sentence, doc
    comments that sat on the wrong member put back on their own. Comment lines: server 6,874 to
    4,966, Geometry 776 to 669, Native 270 to 215 (FMOD's own bindings untouched), GTK head 355 to
    224, Windows head 232 to 213. Reasoning that was in no doc moved to docs: the new
    docs/SERVER_NOTES.md (building without pointing, composites), docs/WORLD_STREAMING.md (what the
    broadcast chooses from, the broadcast radius) and docs/GUNFIRE.md (rounds are flown).
  - Dead code: members with no caller anywhere (GameServer.BroadcastModel, MapRepository.Delete and
    DirectoryPath, RoadWaterSystem.FieldOf, CharacterSystem.HauntsOf, MapOverlay.IsAdded,
    UserSession.LastCollisionTime, ServerGeometry.MarkDirty, the repositories' PathOnDisk,
    VehicleSystem.RacersForTest, CombatService.WalkersComingBack, and in Geometry
    Capsule.AxisLow, CapsuleIntersects, SpatialGrid.DynamicCount, Surface.Sees,
    TriangleWorld.TryGetMover and MoverCount, TriangleWorldBuilder.IsMover); parameters no body read
    (BoxColumns' cell size among them); two dead client fields; about 200 unused usings.
  - `CommandHandler.cs` (2,669 lines) is split by area into partial files: Admin, Building, Doors,
    Hands, People, Scan, Seats, Sound and Teams, with /move joining Teleport and /join joining Maps.
    A pure move.
- Server fixes from todo Now 4-6 and 13, each with a test that failed before it. Wire: one field
  appended (`ServerStateUpdate.Held`); client and server must be rebuilt together.
  - `/spawn` on a shipped map (the city, the speedway, the real places) no longer records the walker,
    train, vehicle or aircraft in the map's data, so `/savemap` does not write it into a generated file.
    It lasts until a restart, and the reply says so. On a player's map `/savemap` keeps it as before.
  - A parked aircraft from `/spawn` or `/give` is kept by `/savemap` on a player's map, as a placement
    `aircraft:PRESET`, and is parked again at load.
  - Logging out dead, or travelling dead, no longer skips the 60 s wait: the time left is kept with the
    player and they come back dead at the spawn until it is over.
  - Nothing can be given to a dead player (`/give` says they are dead); it used to get up with them.
  - A frozen or dead player's own state says so (`Held`), and the client neither walks nor turns while
    it is set. It used to predict movement the server refused, and was pulled back every tick.
  - A huge finite look turn is wrapped to one turn, in double: it used to drive the yaw without bound,
    and past about 2e38 to NaN.
  - Phone stories that say "this morning", "today" or "tonight" are told only when that is true, and
    muttered remarks, thoughts and texts read out are checked against the hour and the weather as the
    homeless lines are ("Bread, and something for dinner" not at nine in the morning).
- Sound library, stage 0: three guards for the moves to come (docs/SOUND_LIBRARY_BOUNDARY.md, section
  13). `LibraryBoundaryTests` sorts every file of Common and Client.Core into library or host and fails
  when a library file gains a reference to a host type (607 today, the survey's count exactly).
  `RenderFingerprintTests` hashes seventeen offline renders (an engine at three speeds, every door model,
  rain on three surfaces, a siren, a train, thunder, a clap). `EmitterStreamReplayTests` drives the
  whole client audio system through a walk, a drive and traffic in the rain and compares every call it
  makes on the mixer with a stored stream. The stored data changes only in a commit that changes a sound
  on purpose, which says why (13.4). On other maths (CI's glibc) the renders and streams are compared by
  level and to a part in a thousand instead of to the bit.
- Sound library, stage 1: FMOD's C# wrapper, the Steam Audio bindings, the native library list and
  the thread-priority helper are a project of their own, `OpenFPS.Native`, which Client.Core references
  (docs/SOUND_LIBRARY_BOUNDARY.md, section 14). Moved, not changed: the same renders and stream.
- Sound library, stage 2: the triangle world, shapes, wheel rays, tiles, the box helpers, the spatial
  grid and the diagnostics timer are `OpenFPS.Geometry`, which Common references (docs/SOUND_LIBRARY_
  BOUNDARY.md, section 15). The wire hash now covers the geometry too: a client and a server whose
  geometry differs would disagree about where a body is. The door render fingerprint is unchanged.
  `ColliderShape` stays in Common for now, for Cody to confirm (15.2).
- Near rain drops are the same in every client: their renders were seeded from `string.GetHashCode`,
  which .NET randomises per process. No change to how they sound.
- Tests no longer write the player's door render cache (`~/.local/share/OpenFPS/rendercache`) or prune
  its other builds' folders, and the test harness's client audio system no longer renders every door of
  the city in the background: every test that built one did both.
- Server hardening against modified clients (docs/SERVER_SECURITY.md, "Hardening, 2026-10-07"; tests in
  ServerHardeningTests). No wire change.
  - One malformed string in any message, a LoginRequest before login included, crashed the server
    (MemoryPack reads 2 GB past the buffer on an overflowing length). Every client message's strings are
    now checked before it is read (WireCheck).
  - `/saveas NAME` wrote NAME.json wherever NAME pointed (`../roles`, an absolute path), for any player on
    their own map. Design names are now letters, digits, `_` and `-`.
  - LiteNetLib held up to 512 KB per 1.4 KB packet for unfinished fragmented messages, for anybody
    connected. A message is now at most 64 fragments and a sender has at most 8 half arrived.
  - Sound ids players set (`/set_sound`, `/play_folder`, `/start_state`) are names under the sounds
    folder: a network share made Windows visitors' clients send their login hash to it. Volumes are 0 to
    4. The client opens no sound file outside ASSETS.
  - Duplicate, row, groups and replace no longer make premium items or things to carry; undo and replace
    count against the 5,000 cap; nothing goes more than 20 km out.
  - Limits per account: chat 6 then one every 2 s, commands 20 then 5/s, editor changes 20 then 4/s by
    size, `/join` 3 then one every 10 s, voice 100 then 60/s, lists and E 10 then 4/s; 600 then 400
    messages a second per connection. Chat is 512 characters and commands 1,024, without control
    characters. Map data is sent once per manifest. Abuse is logged once a minute.
  - An `/edit` writes its overlay and refiles the map once, not once per thing (a row of 50 was 50 file
    writes; undoing it dropped 5 ticks).
- Voices are ranked by how loud they are to the ear (Cody's decision on finding 1 of
  docs/COVERAGE_2026-10-06.md). The voice budget and the machine budget used to rank on the gain the
  law plays a voice at, which includes the extra gain the law gives a sound the ear hears less of: a
  65 dB rumble at 25 Hz ranked about 20 dB up. They now rank on the voice's loudness at the ear (ISO
  532-1 with its measured spectrum), as the gain a speech line would need to be as loud
  (`Loudness.HeardGain`; docs/EAR_MODEL.md, Ranking). A speech line or an unmeasured recording ranks
  as before. Physical voices and recordings are now compared on one scale (on gain a recording
  outranked an equally loud physical voice by about 12.6 dB), and tonal sounds the law lifts, such as
  beacons, rank about 8 dB lower than before. On the city every standing source is broadband, so the
  machine budget changes by one source at its edge in four of six listening spots (instrument:
  `RankingByLoudnessProbe`, run with `OPENFPS_PROBE_OUT`; list in inbox/ranking-2026-10-07). Unheard.
- A shore voice starts mid-sea. It used to start from a still sea: exact silence until its second
  wave crest (11 s for one seed of the sandy surf in a 4.5 m/s wind), then about ten seconds of
  building up, because a surf bore's swash arrives 15 s after its break. The synth now runs its sea on
  for four of its longest periods before its first sample, without rendering it; the sound after that
  is made as before. In the game at 10 m: before, 2.2 s of silence and the first 15 s 8 dB under the
  sea's own level; after, the sea's level from the voice's first block (renders and measurements in
  inbox/ranking-2026-10-07). docs/WAVES_AND_SHORES.md 5.1. Unheard.
- A repeating one-shot (an announcement, a foghorn) whose last play ended in the frame its next firing
  came round was silent for a whole interval: the budget saw the old play finish and dropped the new
  submission with it. A one-shot submitted again after its last play ended now starts afresh.
- `EarTimbres.Find` also looks a model's own key up as a folder, so a shore stretch's measured spectrum
  (played under a key with its geometry) is found when the budget ranks the stretch by its prefab key.
- World editor, phase 2 (unheard; tests and a MUD walk only). The plan and what was built:
  docs/WORLD_EDITOR.md sections 11 and 12.
  - Every kind describes its physical parameters: water, fire, foliage, running water, shores, horns,
    whistles, bells, air systems, trains, rail vehicles, track, engines, and a vehicle's tyres, body
    and gearbox, about 460 fields with units, ranges that hold every built-in value, help, and the source
    where the code names one. Render trims, headroom and seeds stay read only.
  - Engines and vehicles are library kinds. An edited engine is in every vehicle, machine and train
    that has it; an edited vehicle is what MachineRegistry gives, on the server and every client.
  - Prefabs are a kind, described from prefab-schema.json. A new version makes every thing made from the
    prefab again where it stands.
  - Versions: use one on every map, or pin one on a map (a map setting: an owner may). Each map's players
    are sent the versions it uses. Where a model is used, map by map.
  - Library: new from a template, copy, replace one model with another on this map or every map (one
    undo), retire and restore, take an item out of a list.
  - Place: search, preview by ear (to you alone, six seconds), rows, again, at the build cursor.
  - Groups: hold things, group them as a model, place the group as its things.
  - Settings of a placed thing: its model, a door's locked and push sides, a room's six materials and
    whether it is indoors, a place's name. A thing moved into another tile of a streamed map is in that
    tile.
  - Map settings: hold the weather or the hour, the natural ground, the beacon rules (sent to the map's
    players at once).
  - Direct keys on Shift while an editor list is open, off by default (`/editorkeys on`); to be tried
    with Orca and NVDA first.
  - Wire: MapSettingsUpdate, union tag 42. Rebuild client and server together.
- Downpipes no longer flutter (unheard; renders in `inbox/water-smoothing-2026-10-06/round2`). A gutter
  outlet's gulps and the film striking a downpipe's shoe are heard through the pipe's 5.5 m of air,
  and its open ends handed a fifth to a third of every splash back every 32 ms up to 6 kHz: the flange
  left in the downpipe files. Each open end now keeps e^(−(ka)²/2) of what reaches it, as a real pipe's
  does; the low modes and the level are as they were. The other peaks in the downpipe files (0.3-0.65
  ms) are the HRTF's own and are in white noise played from the same places. docs/RUNNING_WATER.md 11.1.

## 2026-10-06

- Fire at any size (unheard). Cody: "does the sound of the fire scale with the size? a bonfire in the
  back yard vs a group of trees on fire, a raging blaze". Research and design: docs/FIRE.md.
  - Seven fires: campfire, the garden fire pit (unchanged except its roar), bonfire, a burning car, a
    house fully alight, a stand of burning trees, a crown fire's front 300 m long.
  - A fire wider than one body of flame is many bodies side by side, each puffing in its own time
    (1.5 / sqrt(D) Hz). It is heard from nine places across it, independent streams, so a
    300 m front is heard 300 m wide.
  - The roar is the flames' unsteady burning, p = (γ − 1) / (4π r c²) dQ/dt. Its spectrum falls as
    f^-2.5 from 20 Hz up, and its level comes from the heat release swinging 35 % with the puffs (fitted;
    the research expects 20-40 %). A house roars about 30 dB more than the fire pit, a crown fire's
    front about 60 dB more.
  - A big fire's crackles are a crowd: up to 240 a second a place are drawn one by one, the rest are
    noise of the same power. A bigger body pops less often per kilowatt but louder (fitted).
  - Events:
    - Logs: steam jets and settling.
    - Trees: torching, and branches falling through the crown onto the ground (the game's impact law).
    - A house: windows cracking in the heat and later falling out (the glass model's own landing), rooms
      flaring, four collapses.
    - A car: struts and tyres bursting, the side windows dicing, the fuel tank flaring.
  - The weather's wind is read at each place. A crown fire's heat release follows the wind, as its spread
    does.
  - A fire lit at a known moment grows, burns, dies down and smoulders. Its key carries when it was lit,
    so every client hears the same point of its life.
  - `/spawn fire PRESET` lights one in front of you for testing; `/spawn fire out` puts it out. Nothing
    new is placed on the maps.
  - Fitted to 31 recordings (campfires, bonfires, burning trees, prescribed burns and one forest fire,
    houses, cars). Through the game: campfire, fire pit, bonfire and trees 13-14 of 14 statistics; house
    9-11; crown fire 6-8; car 5.
  - The fire pit's declared level is now 67 dB (was 59.5): the new roar is 9 dB more unweighted, nearly
    all under 125 Hz, and 3 dB more A-weighted.
  - Renders and measurements: inbox/fire-2026-10-06 with a README. AudioLab `--fire levels|render|game`.
  - Round 2 (how wide it sounds): round 1's renders measured close to mono. The places were independent
    already (any two correlate under 0.03 in every band), and 1.00 at 125-500 Hz is what a head gives a
    fire in front of it. But the places sat at three-quarters of the fire's half-widths and spread less
    than the fire. There are now nine, on a ring whose spread is the burning area's (w²/12 across,
    d²/12 along), and a single hearth is heard from all of them alike. The renders now agree with each
    scene's geometry on the game's own head within 0.05 in most bands. The car is side-on, the house is
    also heard at 12 m, and the walk goes to 10 m. inbox/fire-2026-10-06/round2; docs/FIRE.md 7.2;
    AudioLab `--fire hrtf`.
- Each extended source now has twelve voice ids for its places. With eight, a surf beach's ninth and
  tenth places took the next stretch's first two. A layout with more than twelve is heard from its
  middle.
- Tile scenes fixed and on again (`OPENFPS_TILE_SCENES=0` turns them off). After the first door swung
  near you, every wall stopped occluding and the traced reverb and echoes lost their walls (traffic
  heard inside Selby House, reflections mono). Steam Audio puts each instance of a tile in its top
  scene, enabled, the moment it is made, and Embree then refuses to build that scene until the instance
  is committed; and a released instance leaves its geometry behind, so the next tile given its id was
  missing. Instances are now disabled when made and kept as long as their scene, and a pair of scenes
  that holds too many replaced tiles is made again from scratch while it is idle (docs/WORLD_STREAMING.md,
  "Steam Audio scene"). Measured the same as the whole-scene build across door swings on the city and
  600 m of streaming on Magnolia; the traced reverb at the ear in Selby House went from silent after a
  swing to the same level and IACC as the whole scene. New lab options: `--path-probe ... swings=N
  traced`, `--stream-walk ... stops=M`. Regression test `TileSceneSetTests` (runs only with
  `OPENFPS_STEAMAUDIO_TESTS=1`, since it needs the Steam Audio library). Unheard.
- Water smoothing (unheard; renders in `inbox/water-smoothing-2026-10-06`):
  - Waves: a breaking wave's hiss glides instead of stepping. Its unevenness was drawn afresh every
    20-60 ms and held; it now follows a smooth process with the same spread. Each part of a break falls
    to nothing instead of stopping on a 13 dB step, and a column of beach breaks in three pieces over
    the time the break runs across it. Surf at 5 m: 10 ms steps of the 2-8 kHz level, 95th percentile
    3.8 to 2.7 dB (recordings 1.7-4.2). docs/WAVES_AND_SHORES.md 8.1.
  - Waves: on shingle and at a wall the wind's waves and the swell are found apart, so a wind wave
    riding a swell breaks or slaps on its own. Both used to break once a swell period and fall silent
    between. Shingle and the harbour wall remeasured: 92.5 and 66 dB at a metre. The sandy surf is
    unchanged. Shingle costs about four times what it did, the surf half as much again (none are on a
    map).
  - Running water no longer flanges. Its ground reflection was a copy of the voice one path difference
    later: a gutter outlet 2.8 m up came back 8 ms late (a comb every 125 Hz), a downpipe's shoe 0.7 ms,
    a sink over the floor 5 ms. Running water now gets the ground's bass lift and, above c / 4Δ, its
    power without the copy. The downpipes are 1-3 dB louder for it. Cars and machines are unchanged.
    docs/RUNNING_WATER.md 11.
- Geometry stage 2 (docs/GEOMETRY.md, "Stage 2 as built"; unheard, unplayed):
  - Stage 1's decisions: the loader no longer lays a concrete foundation under a map that has its own
    ground; where a map needs one it is dirt (the speedway). `/map new` starts on dirt. Every turn in a
    map is made unit length at load, on the server and the client, so the routes agree with the old box
    grid exactly. A ricochet skips off the face's own normal.
  - Shapes: a solid can be a wedge (a ramp), a flight of stairs with real treads, or an arch, as well as a
    box (`Form` on a collider; prefabs `concrete_ramp`, `concrete_stairs`, `wooden_stairs`, `brick_arch`).
    The ground probe follows a slope, walking slows uphill and down a flight by the grade, and stairs are
    climbed by the step rule with W alone, up or down.
  - The body is the old cylinder's foot and trunk under a rounded head: a head meets a beam's or lintel's
    edge on its curve, and standing on a sofa under a low ceiling no longer throws you through a wall.
    On box maps it walks as before except at those edges (city: 31 single steps in 4,000; 3 walks in 400).
  - Footsteps on stairs land on the tread under the foot, at its height and of its material, one footfall
    every two treads at the game's speeds (AudioLab `--stair-walk`: 154 of 154 on a city stairwell).
  - A driven car sits on four wheel rays: it pitches on a slope, rolls with a wheel on a kerb, and each
    wheel grips by the surface under it.
  - Cheaper: a one-off sound's echoes (the worst on the city 55 ms to 14 ms on the game thread), engine
    echoes 2.4 to 0.3 ms, the server's grid refresh after a pick-up 104 to 25 ms on Magnolia.
  - Memory: a stopped voice no longer keeps old route graphs and their tiles alive; 160 MB to 86 MB at
    the end of a 2 km drive across Magnolia.
- World editor, phase 1 (docs/WORLD_EDITOR.md; unheard). F12 opens it on a map you may edit:
  developers and the administrator anywhere, a map's owner on that map, and the people the owner names
  with `/map editor add NAME`. Others are told who it is for. You edit while you play; there is no
  build mode.
  - Menus: Map (information, set spawn here, editors), Place (prefabs by category, placed at your feet
    or just in front of you if solid), Select (nearest, within 5, 10 or 20 metres, by name, by number),
    the selected thing (move by numbers, nudge, turn, face, bring, duplicate, delete, settings, its
    model), Library (every kind of model and its values), Test tools, Undo and Redo.
  - The server builds every menu and the client only shows it, on the same lists as F5, F6 and F8.
    Every item sends an `/edit` command, so the command line and the MUD do the same things; a text
    player gets the menus as numbered lines.
  - Kinds of model describe themselves: a `Tunable` attribute gives each value its spoken name, unit,
    range, step, help and source, and the menus are made from it. Small machines (the condenser and
    window AC units, the mowers) are described in full; the other kinds list their values read only
    until described. A placed thing's own settings: name, width, height, depth, and a sound's volume,
    range and minimum distance. Values outside the range are refused with the range said.
  - Changing a model (needs `edit-models`) makes a new version in `model_versions/`, puts it in use on
    every map, and sends it to every client, which restarts that model's voices.
  - Undo and redo per editor; an undo is refused if somebody else has changed the thing since. A solid
    thing is never placed or moved into a player. Other editors on the map are told of each change.
  - Edits are kept in `maps/overlays/MAP.json` and laid over the map file at load. The map file is
    never written, so city.json stays byte for byte what gen_city.py writes; an entry finds its thing
    again by prefab and place if the generator renumbers.
  - New messages EditorMenu (40) and ModelUpdate (41): the server and clients must be rebuilt together.
- Four faults the Resonance team listed (unheard; renders and a README in inbox/fault-fixes-2026-10-06):
  - A light single's wheels spun up at touchdown in 313 ms, as an airliner's do. The load on the
    wheels is now what the gear takes stopping a 0.9 m/s sink over its own stroke (LandingGearSpec:
    StrokeMetres, StrokeEfficiency, TouchdownSinkMps): the light single's spring legs put 83 % of its
    weight on its wheels, 57 ms; the airliner's oleos 15 %, 302 ms (was 297). The tyre is now told the
    grip in use (slip over the 12 % slip at peak grip) instead of the slip ratio, which had left the
    light single's touchdown silent. Round 1 made the touchdown a broadband skid, which Cody heard as
    white noise; the gear now slides as a car's wheels do, keeping the stick-slip note on a runway
    (the car's axle voice gives it up past the limit, as on gravel), at the tyre's declared squeal
    level raised by the friction work, outside the tyre's soft limiter. At a metre the airliner
    screeches at 126 dB for 280 ms (line 520 Hz, flatness 0.019), the light single at 102 dB for 60 ms
    (1630 Hz); round 2 renders in inbox/fault-fixes-2026-10-06/round2.
  - Round 3 (Cody: the airliner "sounds like gravel ... kind of like the cars, they need to squeal";
    the light single's touchdown could not be heard). Every tyre's squeal, cars and aircraft, is now a
    stick-slip note with harmonics whose pitch wanders, over the noise it used to be (a tenth of the
    power), at the same level; it was a band of noise whose level jumped every few milliseconds. A
    piston aeroplane is at idle in the flare and on the runway (it had gone to cruise power at
    touchdown), and the light single's tyre squeal level follows the load law the airliner's does
    (94 dB, not 88; the turboprop 103). Renders in inbox/fault-fixes-2026-10-06/round3.
  - Trains sound their own horn, whistle and bell. The signal sources are placed on the train now;
    a crossing is sounded with a TrainSignal key (long, long, short, long held to the crossing, the
    bell until it is reached) that the train's one synth plays on its own outlets, instead of the road
    vehicle's horn on the lead bogie. Signal sources take a voice only while sounding; their levels are
    their models' (the tram's two-chime 124 dB, the loco bell 110); the bell renders with its own
    headroom.
  - Small machines answer to the weather: an air conditioner's thermostat runs the compressor for the
    share of the time the outdoor air asks (18 C balance, 35 C design, each house its own within 2 C,
    at most three cycles an hour), and the pump's motor slows with the lift the weather sets. Each fan
    and pump turns at its own speed, so two of one model are two machines. Found on the way: half of
    all blade-row seeds stacked pulses on one blade, which ran a condenser's fan 11 dB over its level.
  - tools/gen_osm.py tags everything a building is made of with the tile of its middle. 156 of
    Magnolia's buildings and 138 of Albany's stood across a 250 m edge; both maps regenerated (only
    Tile tags moved). The server's MapTiles works from geometry and is unchanged.
  - AudioLab `--game-levels set=faults|faults-ac` renders the scenes.
- Driving controls and aids (docs/DRIVING_AIDS.md). Not yet heard by Cody.
  - Horn: hold H in the driver's seat. The vehicle's own horn (electric on cars, air on trucks and
    buses) sounds for as long as the key is down, from the front of the vehicle, for everyone near.
    `/horn` gives a half-second blast. H on foot still says your health; Shift+H says it in a seat.
  - Siren: U switches it on or off, Shift+U steps wail, yelp, phaser. `/siren` takes a tone by name
    (and `hilo`). It stays on when you get out. Traffic police cars still decide for themselves.
  - Horns and siren heads sit a quarter of a metre in from the nose of the body, not 1.9 m ahead of
    the middle of every vehicle: a bus's horn was 3.8 m inside the bus.
  - The map's roads, junctions, level crossings and drivable tracks now go to the client (a new
    MapRoads message), and the driving sounds plan from them:
    - J and L are the indicators in the driver's seat, with a flasher relay in the dash. The
      indicator says which way you will turn at the next junction; it switches itself off after the
      turn.
    - The guide beep follows the line through bends and into the indicated turn, closer in on a
      tight turn.
    - The brake cue: a falling note toward what you must slow for (a bend or turn, a give-way line,
      a closed crossing, the end of the road), faster and higher as the braking needed nears the
      tyres' grip, sooner on a wet road.
    - A wheel on the centre line clacks over raised markers; on the edge, a rumble strip.
    - The speed limit is spoken with the road name; two notes play when you are 5 km/h over.
    - "Give way" and "Turning right onto ..." with the junction; "Level crossing in N metres", and
      "closed" while its bells ring.
    - Shift+K switches every driving sound; `/drivecues` and the settings switch each one.
  - A scripted drive (DrivingCueDrillTests) into a right turn at 40, 50 and 65 km/h, dry and wet:
    braking on the spoken junction alone ran 1.8 m (dry) and 25.8 m (wet) over the centre line from
    65 km/h; braking on the brake cue it never crossed it and used at most 72 % of the grip.
  - Level crossings: each tyre strikes each rail (a tread and cavity thump through the wheel's own
    tyre path, inside and out). A gate on each road approach goes down 4 s after the bells, in 12 s,
    and rises in 9 s, with its motor and the clunk at each end.
  - Main Street crossed the rail line at grade with no crossing declared; it has one now, with bells
    and gates, and its traffic stops for the trams.
  - Aircraft land: an approach flies down to the runway at its approach speed, touches down, rolls
    out on its type's landing roll, turns round on the runway, holds, and takes off back up the line
    (piston single, turboprop, airliner; the helicopter as before). On the ground the power follows
    what the aeroplane is doing: take-off power, reversers, idle.
  - AudioLab `--driving out=DIR [set=horn|siren|bend|rails|gates|aircraft]`. Renders and
    measurements: inbox/driving-2026-10-06 with a README.
- Tests for the audio code that had none (docs/COVERAGE_2026-10-06.md). 104 new test cases: what
  ClientAudioSystem voices (engines, borrowed voices, front voices, the cabin you sit in, every kind
  of physical source at its declared level, the machine ranking, the budget under load, woods, rain,
  repeating emitters, beacons, sirens), VehicleShadow.Apply, EngineReflections, the acoustic worker
  without Steam Audio, and every DSP callback run without FMOD (finite, no allocation, silence where
  it holds, levels where a law states them). Line coverage of AudioEngine over the audio test slice
  35% to 51%; ClientAudioSystem 66% to 83%; EngineReflections 51% to 99.5%; the processors from 0-59%
  to 54-98%.
  - Fixed (unheard): the nearest car of a preset kept outside the engine budget, so its preset can
    borrow, was let go and re-admitted every 2.5 s, and each time took a slot inside the budget: the
    furthest live engine was rebuilt from nothing and every borrowed voice restarted, every 2.5 s, on
    any map with more cars than the budget (the city's motorcycles, a lone bus).
  - Open, for Cody: the ear model's correction raises the rank of a sound the ear hears less of (a
    25 Hz rumble ranks 20 dB up); a shore voice is silent for its first 11 s or so.

- Inside a vehicle, its sound comes from where it gets in (unheard). Cody: "the inside of the cab of
  the cars sounds mono". It was one voice from one point ahead of you and below; the ears matched 0.97
  to 1.00 from 125 Hz to 1 kHz at a cruise. The interior model is now split into its paths, each played
  from where it comes in (CabinPaths): the engine through the firewall and dash, the exhaust under the
  floor, each wheel through its own arch (its own tyre noise, squeal and spray), the tread tone once
  from under the floor, the wind at each windscreen pillar (a noise each side), and a bus's door. Each
  path is its own noise; together they are as loud as the one signal (the model alone: within 0.5 dB in
  every octave at idle, 50 and 100 km/h, dry and wet, car and bus).
  - Each path is a tap on the vehicle's engine voice, riding with your head and turned to its place.
    The taps play the samples the engine's own voice plays at the same moment, put on one time line
    from each channel's clock: on its own clock a tap sat 239 to 1024 samples off, and at idle the
    intake and exhaust stopped cancelling (+6.5 dB). Neither the vehicle you sit in nor its taps get
    Doppler now: they ride with you.
  - Each path's HRTF colouring is taken back to the one voice's direction, a third of an octave at a
    time, on its binaural stage after the room's send, so the level at your ears is the model's and
    only the direction changes. Through the game (ear model on, a street between facades, the cabin's
    own reverb): every scene within 0.4 dB(A), almost every octave within 0.5 dB, the rest within
    0.8 dB (two renders of the same game differ by up to 0.2 dB, 0.9 at 63 Hz).
  - The two ears now differ like a real cabin above 1 kHz while driving: at 50 km/h 0.59 / 0.34 / 0.15
    at 1 / 2 / 4 kHz, from 0.97 / 0.85 / 0.67 (four in-car binaural recordings: 0.13 / 0.10 / 0.04). From
    250 Hz to 1 kHz, and at idle, it is still more alike than a real cabin.
  - The cabin's traced reverb is fed as it was by the one voice; the taps take no slots in the late
    field, where they had pushed out the rain on the roof (+2 dB in heavy rain).
  - The rain on the roof of the vehicle you sit in stays over your head. It was left a metre or two
    behind between surveys at speed, and pitched down about 8 % at 100 km/h. Heavy rain is 0.7 dB
    brighter at 4-8 kHz from it.
  - OPENFPS_CABIN_PATHS=0 plays the interior from one point, as before. AudioLab `--cabin game|model|hrtf`
    (`paths=off`, `place=one`, `probe=align`, `roof=world`, `set=rain`) and tools/cabin.py measure it.
    Pairs and figures: inbox/cabin-2026-10-06 with a README.
  - Open: the cabin's own reverb, at the level its trace gives, would add up to 20 dB at the bottom (the
    boom the interior model already has), so it is unchanged for now; it is most of what spreads a real
    cabin out from 250 Hz to 1 kHz. The tread tone is one tone in phase on every tyre; real tyres drift
    and beat.
- Geometry stage 1 (docs/GEOMETRY.md, "Stage 1 as built"): the world's static solid boxes are now
  triangles, 12 a box, in a tree per 250 m tile under one tree over the tiles, on the server and the
  client alike. Ground heights, walking (the same upright body, met against each solid's triangles),
  teleport checks, a bullet's static hits, the client's rays, sight and occlusion, the room survey
  behind the reverb, the Steam Audio tiles, the routes through doorways and the track check all ask
  it. Door leaves are placed in it where they stand, with no rebuild. A tile is built again only when
  its own boxes change. Maps are unchanged; `OPENFPS_TRIANGLES=0` puts everything back on the boxes.
  - Same answers: AudioLab `--geometry-parity` asks the old and new paths the same questions on the
    city, the speedway, Magnolia and Albany (rays, ground, a body against each wall, steps and walks,
    the survey, occlusion, bullets, teleport checks, tracks, routes) and lists every difference. What
    is left is rounding, explained by kind: a ray glancing along a face, a walk that parts by
    millimetres as often as the old path parts from itself when started a tenth of a millimetre aside,
    and the map's six-digit quaternions, which the box path read slightly out of square.
  - Heard differently, to be listened for: where two surfaces lie flush in the same place, the one
    covering less ground is the one met. The client already did this at the ground (Dirt over the
    loader's concrete foundation), and the server now agrees with it: bullets striking open ground at
    the edge of the city or on Magnolia strike dirt, not concrete, and other players' steps there are
    dirt. A rug or tiled floor laid flush on another floor is the rug or the tiles.
  - Cheaper: the reverb survey 14 to 35 times (0.25 ms instead of 3.4 to 11 ms), rays 5 to 40 times,
    occlusion 5 to 10 times, ground and a step about a quarter. While driving across Magnolia the
    background acoustic work fell from 151-177 ms a second to 59-68 (routes 82-97 to 2), because the
    routes are kept per tile: a tile arriving costs them 5 ms instead of 100-230. A track's check at
    load: 3.5 ms instead of 426 on the city.
  - Found by the harness in the routes: two roof slabs side by side at one height held each other up
    only in one order, so a route over the top of a house depended on the order a grid listed boxes
    in. It no longer does.
- Waves at the water's edge (unheard). A physical model of waves meeting an edge: a lake's sandy beach,
  a rocky lake edge, a pond's grassed bank and a reedy one, a big river's bank, sea surf on sand, a
  shingle beach, a harbour wall, and wavelets against a moored wooden or aluminium boat (lab only: there
  are no boats yet). Research and design in docs/WAVES_AND_SHORES.md; renders in
  inbox/waves-2026-10-06 with a README.
  - The waves come from the weather's wind over the water in front of the edge (the fetch), by the
    JONSWAP growth laws. They come in groups, as a real sea's do. The side the wind blows onto laps; the
    lee side is still. The sea grows and dies over minutes, as the wind's sea does. The sea has its swell
    whatever the wind. A river's current rocks the water at its bank even in a calm.
  - Each wave breaks or surges by its steepness and the beach's slope. A breaker fast enough folds a
    plume of bubbles under. The swash's front breaks like a creek's stone. Sand lets out its air as a
    fizz. Shingle clicks in the backwash. Walls and rocks slap, throw up spray that falls back, and close
    on air in their cracks (the clop). A hull's planking rings at its own notes, lowered by the water on
    it.
  - Fitted to 42 recordings of lake shores, river banks, surf, shingle, harbour walls and boats, on the
    texture statistics, the 10 ms kurtosis and the octave balance.
  - On Albany and Magnolia: every pond's edge, cut into stretches of about 20 m along its real outline
    (219 in Albany, 38 in Magnolia), each knowing how much water lies in front of it. tools/gen_osm.py;
    both maps regenerated. Still water takes no voice.
  - New prefabs shore_* (a stretch's box is its length along the edge and its fetch, its +Z turned to the
    water). AudioLab `--waves levels|sea|render|game`.

- The binaural stage hears a voice at its own level, and the master's makeup is 3 dB less to match.
  FMOD gave the stage a mono voice panned to the middle, 3.01 dB down on each side, because the stage
  asked for a stereo input so that it could put out a stereo pair. The stage averaged the two back to
  one, so every voice through the HRTF reached it 3.01 dB under where the law placed it, and the
  recorded impacts' ground reflection, which waits for a one-channel input, never played. The stage
  now says through FMOD's process callback that it puts out two channels, and takes its input as it
  comes. `--binaural-input` measures a mono voice through the stage against the HRTF alone: 0.00 dB
  each ear, where it was -3.01.
  - The master: makeup 6 dB, trim 0 (they were 7 and 2). Every voice through the HRTF plays exactly as
    loud as before (`--game-levels`: speech, cars, the fountain, a door and thunder within 0.1 dB;
    `--quality` gunfire: the same loudness, true peak and limiting). The six is the whole choice of
    loudness: 0 dBFS at the output is 94.8 dB SPL for a calibrated player, against the law's 100.8.
  - Heard differently, to be listened for:
    - The wind at the ears and the interface sounds are 3 dB quieter. They never passed through a
      voice's binaural stage, so they stood 3 dB over the voices.
    - A room's traced reverb is 3 dB lower against the direct sound. The traced stage
      (`TracedReverbDsp`) still asks for a stereo input and averages it, so the sends reach it 3.01 dB
      down. That matched the direct sound's loss, so the tail set to -6 by ear is now 3 dB drier.
      `/tail -3` comes close to the old balance for a voice in your own room. The traced stage's input
      is the next fix.
    - Short recorded knocks (one second or less) get their ground reflection from below for the
      first time.
- Distant woods. Past 110 m a wood's trees are heard as one source per wood (the trees of one kind in
  a 200 m square), placed across the wood, playing as many trees as it stands for, with the gusts
  crossing it as they cross the trees. Between 110 and 70 m each tree is handed to its own voice
  without a change in level. A tree the voice budget (10 standing sources) leaves out is heard in its
  wood instead of not at all. Against the trees summed one by one: within 0.4 dB, every octave band
  within 0.5 dB, the gust swing 1.9 dB against 1.7-1.8, at 300 to 800 m. A 40-tree wood in a breeze is
  now heard from about 350 m instead of 230 m; past that it is under what the game renders (about
  12 dB SPL at 500 m). In that walk the client used 138 % of a core instead of 87 % and up to 64 HRTF
  voices instead of 46. Tree crowns are in the coarse tiles again, so the client can hear far woods.
  Applies on every map, the city's parks too. Pair and figures: inbox/distant-woods-2026-10-06;
  AudioLab `--distant-woods`.
- Roads get wet in the rain (docs/WET_ROADS.md). The server keeps the water on each map's roads: the
  road's texture fills with rain and dries by evaporation (sun, wind, humidity), a thin sheet runs to
  the kerb while it rains, the gutter's flow spreads into the road in heavy rain, and puddles along the
  kerbs fill and empty over hours. Each wheel is told the water under it, on the server and on the wire.
- Wet roads have less grip: about 0.7 of dry at town speed, less at speed, and much less where water
  stands (aquaplaning by Gallaway's and NASA's equations, from each tyre's pressure and tread). Wet
  braking takes longer; tyre squeal is damped by the water. Traffic drives 3 % slower on a wet road
  and 8 % in heavy rain and keeps 12 % more headway (`StreetLife` settings).
- Tyres hiss on a wet road: water thrown from the tread, drops striking the arches and body, a swish
  where water stands, and a splash through a puddle; each wheel from its own water, heard inside the
  car through the arches and floor too. Fitted to 21 recorded pass-bys. Renders in
  inbox/wet-roads-2026-10-06. The server and client must both be rebuilt (the wire changed).
- Steam Audio's scenes are built per tile and use Embree. Each tile the client holds has its own
  sub-scenes, built when its geometry changes; the scenes the simulators trace are made of instances
  of them, in two pairs used in turn, so a tile arriving or leaving, or a door swinging, rebuilds only
  that tile and never commits a scene that is being traced. Driving at 15 m/s on Magnolia the scene
  work went from about 0.5 s to 0.04 s a second, walking from 46 to 4 ms a second; occlusion and
  transmission are the same as before and reverberation times agree within the tracer's own
  run-to-run spread (AudioLab `--tile-scenes`). Embree runs on x86 and x64; elsewhere, or with
  `OPENFPS_EMBREE=0`, the default tracer and whole-scene rebuilds stay.
- The routes through openings are rebuilt when doorways change and otherwise at most every 3 s
  while only far walls and roads change.
- The distant (coarse) layer of a streamed map now holds what sound notices from past 300 m: building
  shells with their front doors, woods and tree trunks, fences, hedges, garden walls and guard rails,
  as well as the ground, roads, rail and water. Rooms, house interiors, lawns, drives, posts and the
  wind in each tree stay full detail only (the crowns came back the same day: see distant woods
  below). Joining Magnolia at medium is now 13,590
  entities and 588 KB (from 12,344 and 530 KB).
- A doorway and the rooms it joins are sent together, so a door at the edge of full detail opens into
  its room; a front door held without its room is a shut door, not a doorway into nothing.
- Stage 2 will key world tiles to the standard UTM grid (docs/WORLD_STREAMING.md).
- Running water round 2 (unheard): gurgles, taps and sinks. Design in docs/RUNNING_WATER.md section
  10; renders in inbox/running-water-round2-2026-10-06 with a README.
  - Water leaving through a hole (a sink's waste, a roof gutter's outlet into its downpipe) sounds by how
    deep it stands over the hole: it spills in quietly when shallow, gurgles once the water closes over
    the hole and a vortex draws air down in gulps, and runs full and quiet when deep. Outlet capacity
    from HR Wallingford's measured gutter outlets.
  - Taps over basins. The tap's stream lands on the bare bottom or in the water standing there; a
    stainless sink's bottom rings, and rings duller as water covers it; an aerated stream hisses. With
    the tap on the plug is in and the bowl fills; turned off, the plug comes out and it drains, gurgling
    as it empties. A worn washer drips.
  - New sound ids: `flow:kitchen_sink`, `flow:dripping_sink`, `flow:washbasin`, `flow:shower`,
    `flow:gutter_outlet`.
  - Press E standing at a tap (within 1.3 m) to turn it on or off. Taps start off. The tap's state is
    the emitter's `SynthRunning`, now settable in a prefab. A shut tap whose basin has drained gets no
    voice.
  - On the city: every flat in the towers has a kitchen sink, a washbasin and a shower (999 fixtures);
    the Union Building flat 11F's kitchen tap drips; every house has a downpipe and its roof gutter
    outlet (64 each). city.json regenerated; only named-place ids move.
  - Round 1's open items: falls now grow 4-7 dB per doubling of flow across the drop-to-sheet
    transition (was 3); water leaving a downpipe's shoe carries the film's speed (brighter, louder in
    heavy rain); a roof's run-off goes partly through a slow store, so downpipes drip for half an hour
    after rain.
  - Not built: toilet flush and cistern refill; the plug as its own control; NPCs using taps.

- Large maps stream (docs/WORLD_STREAMING.md, stage 1). A map with tiles (the real places) is sent
  to each client a radius at a time: everything within 300 m, and the ground, roads and building
  shells out to 800 m (`/detail low|medium|high`: 150/500, 300/800, 500/1,200 m; saved). Tiles load
  as you move and drop 50 m past their radius; what leaves your tiles (walls, rooms, cars, walkers,
  their sounds and beacons) leaves your client. The server keeps the whole map and still runs its
  traffic everywhere. The city, the speedway and every map without tiles are sent whole as before.
- On the client a tile's rooms and doorways go on the acoustic map together, rebuilt on a niced
  thread and swapped into the map in use, so no reverb bus is dropped; the Steam Audio scene is
  rebuilt off the worker thread as for a door. A tile of only walls and roads rebuilds only the scene.
- Map data is compressed (Brotli): a definition is about 700 bytes, mostly its prefab's description,
  and a batch of 256 packs about 16 to 1. Joining the city: 5.0 MB before, 186 KB now. Joining
  Magnolia at medium: 12,344 of 32,598 entities, 530 KB (the whole map was about 22 MB). Walking 700 m
  east from the spawn: 41 tiles loaded or upgraded, 176 KB.
- The client's collision grid is made into a new grid and swapped in, not cleared and refilled under
  readers, and a slab bigger than 400 cells (a town's ground) is kept apart instead of filed in 90,000
  cells: a rebuild on Magnolia went from about 30 ms to 7 ms.
- Measured with `--stream-walk` (AudioLab), Magnolia at 15 m/s with Steam Audio: game thread 10 ms
  median and 30 ms worst on a frame where tiles arrive; acoustic map rebuild 130-310 ms and Steam
  Audio scene rebuild about 1 s, both off the game, audio and worker threads; the occlusion worker's
  answers came as often while tiles changed as when they did not (median 33 ms, worst 172 ms).
- New wire messages: TileStreamUpdate (38), EntityDefinitionPack (39); MapManifest.TileMetres and
  MapDataRequest's two radii appended. Client and server must be rebuilt together.
- Running water (unheard). A physical model of water that runs: creeks, street gutters, road drains,
  downpipes and a fountain basin's overflow. Research and design in docs/RUNNING_WATER.md; renders in
  inbox/running-water-2026-10-06 with a README.
  - A stream is heard where its surface breaks: behind each stone the water drops into a small jump
    that drives air under, and the bubbles ring. Each stone repeats its own few notes, in bursts.
    Shallow small bubbles are heard more strongly through the surface than deep ones.
  - Drains, downpipes and overflows are falling water, made with the fountain's physics, heard through
    the gully pot or the pipe. A trickle too small to run drips. A gutter in rain also has the rain on
    its own water.
  - Depth and speed come from the channel (Manning's law for a stream bed, the road-drainage formula
    for a kerb gutter). Gutters, drains and downpipes are fed by the rain through their catchment:
    they fill over a few minutes, run on after the rain stops, and are silent and take no voice when
    dry.
  - Sound ids `flow:creek`, `flow:gutter`, `flow:drain_grate`, `flow:downpipe`, `flow:basin_overflow`
    (ModelLibrary kind `flow`). Creeks and gutters are heard from places along their length, drains
    and downpipes from a ring round where the water lands.
  - On the city: a gutter and its drain on the Foundry Street south kerb by the spawn (`/tp 60 122
    0.15`). Only in rain. city.json regenerated; only named-place ids move.
  - Fitted against 29 recordings (texture statistics, 10 ms kurtosis, octaves). Creek 14 of 14
    statistics, drain 14, downpipe 12-13, overflow 12; the gutter 5-6 against two recordings of much
    larger flows. Every render: no clipping, no gaps except between drips.
  - The Elm Park fountain is unchanged. A basin overflow for it was rendered but not connected: it adds
    4.6 dB on its side. Before and after are in the inbox.
  - Lab: AudioLab `--running-water levels|runoff|render|game`.

- Door sounds are rendered once and kept. The client's door render cache is now named by the door
  models' own fingerprint (`DoorModelFingerprint`, a hash of the door model sources listed in
  OpenFPS.Common.csproj) instead of the whole OpenFPS.Common hash, so a change anywhere else no longer
  throws the renders away and the next launch no longer spends a minute rendering them again. Linux
  (`run-gtk-client.sh`) and the Windows zip (`publish-windows.sh`) both use it.
- Wide sources (unheard). Trees, the fire pit, the fountain and the rain round you are heard from
  several places across them, not from one point. Renders in inbox/wide-sources-2026-10-06, with a
  README. Why: as one point through the HRTF both ears got the same noise (interaural correlation
  0.9-1.0 in every band for a tree, a fire and a roof over the ear), which sounds narrow, inside the
  head and harsh at the top (docs/AUDIO_QUALITY_2026-10-06.md item 8).
  - A tree: the middle of its crown and one place per bough round it (seven). The fire pit: the
    flames and three places round the bed. Each fountain tap: its middle and three places round
    where its water lands. The roof over the ear in rain: four places round the point above you.
    Each near rain quarter: two places 22.5 degrees either side of its middle.
  - Each place is an independent stream of the one synth: every event (a leaf strike, a crackle, a
    drop, a lump) goes to one place, and the continuous parts (the shedding off the twigs, the roar,
    the fizz) have their own noise at each place. Never a copy, so nothing combs. A roof part or a
    rain-quarter part renders its share of the patch's area with its own drops.
  - The places' shares always sum to one, and one balance gain keeps them as loud as the source from
    its middle under the mixer's own distance law. Tested at 1, 5 and 20 m (exact), and through the
    game path from the voices' gains: within 0.5 dB.
  - How much of a source its outer places carry follows the angle they fill from where you stand:
    none under 2.5 degrees, all over 6, slewed over about 1.4 s. Merged sources let their outer
    voices go.
  - At most 36 outer place voices at once, nearest source first. Under mixer load they are the first
    thing given up, six at a time, before a machine's front outlet; they come back last.
  - A tree's boughs now stand round its crown (two-thirds of its radius, alternately a quarter of the
    radius up and down) and read the wind there. They were a line along the wind.
  - Measured (AudioLab `--wide-sources`, through the client, the mixer, the HRTF and the ear model;
    `tools/interaural.py`, IACC per octave): a tree at 2 m went from 0.96 / 0.90 / 0.93 at 1 / 2 /
    4 kHz to 0.24 / 0.11 / 0.32. Street rain at 2 kHz went from 0.55 to 0.08. A steel roof over the
    ear went from 0.88 / 0.84 / 0.88 to 0.45 / 0.38 / 0.28. The fountain changes less (0.59 to 0.48
    at 2 kHz at 2 m from the kerb): its five taps were already independent streams, and they sit
    within 2.3 m of its middle.
  - Cost: synthesis about the same for trees, fire and fountain (a tree 2.2 to 2.5 % of a core);
    rain over a bus shelter 1.0 to 3.1 %, each near quarter 0.5 to 0.8 %. The HRTF is 0.08 % of a
    core per voice; a second-order ambisonic field for the same seven streams costs more (0.9 %) and
    would lose each place's own path, so each place is a voice.
  - Traced echoes: a tree, a fire or a fountain takes at most two echo rigs, as a train does (the
    fountain's five taps could take five).
  - OPENFPS_WIDE_SOURCES=0 plays everything from one point; OPENFPS_PLACE_VOICES sets the budget.
  - AudioLab `--wide-sources [set=measure|render|roofs|level|tree|cost] [wide=on|off]`, and
    `tools/interaural.py files|segments|windows`.
  - Open: the fountain's rim jets are heard from the rocks' taps, 2.3 m from its middle, though they
    land near the kerb; a tree still has a floor of about 0.3 at 4-8 kHz with seven places; machines
    with several radiators are still one point.
- Alex, a homeless man, lives on the city (unheard). His voice is imported (629 lines, alex) and is
  nobody else's: a voice with homeless_* lines is never handed to a walker, a driver, a pair or a
  phone call.
- His places are found from the map: the two bus shelters on Main Street, the pavement outside each
  front entrance (the five towers and the terminal), the lobbies behind the towers' doors (the
  stairwell on the ground floor), Market Square and Elm Park. There are no shops on the city yet;
  a street door named as a shop's entrance would become one of his places by itself.
- He stays at each for minutes (3-10 by day; a lobby 8-20 at night, in the cold or the wet) and
  walks to the next along the pavements, round shelters and anything else standing on them, crossing
  at corners. At night and in the cold or rain he mostly goes to a lobby; by day to the bus stops,
  doorways and the square. A tower's front door is locked from the street: he waits at it until
  somebody opens it, and after 45 s somebody inside lets him in. From a bus stop he sometimes waits
  for the bus, gets on, rides and gets off at the other stop. His day is seeded by map, name and game
  day.
- What he says follows Cody's table: asks (money, smokes, food, weed, drugs, and somewhere to sleep at
  night or in the cold) when a player or passer-by comes within 4.5 m; thanks after /hand; something
  bitter when you walk past his ask; angry when bumped or crowded and now and then at nothing; cops
  when a police car is within 30 m; cars when a car passes within 5 m or honks; ride when a car stops
  beside him with somebody at it or in it; mutter or shelter lines to himself every minute or two; a
  story to a player who stands with him ten seconds. Never two lines at once, 3 s after each line
  (15 s walking), each player asked once in two minutes, passers-by at most one every 30-60 s. Lines
  that name the hour or the weather only when true. Passers-by he asks sometimes say no.
- /hand [thing] (or /offer) gives what you hold to the person beside you who will take it. /where alex
  says where he is (x y height, for /tp) and what he is doing. The scope, a body and a hit call him by
  name (IdentityComponent.Named, appended: a new Windows zip is needed).
- A person who is not a player can sit in a seat (Alex on the bus): carried by OccupancySystem, and
  no footsteps (RidingEntityId for anyone in a seat).
- OPENFPS_GAME_HOUR and OPENFPS_TIME_MULTIPLIER set the server clock; OPENFPS_CHARACTER_PACE speeds
  his day up for testing.

- Rain round 2 (unheard). Renders in inbox/textures-round2-rain-2026-10-06, with a README.
- Rain no longer crunches. A drop's click on a road, a roof or the ground rises smoothly instead of as
  a one-sample spike, and its top end is the spray of its splash (2.5-14 kHz noise following every
  drop, 15 % of its impact energy). Near drops share it. Inside 10 ms the street's 4-16 kHz band now
  reads 3.0-3.3 (kurtosis), as recorded rain does (3.0-4.4); round 1 read 8-10. Levels and envelope
  statistics unchanged.
- Rain on a roof over you follows the rate again. The near drops (the loudest twenty-odd a second,
  played one by one) are placed in the loudness frame of the rain they belong to, not by their own
  peaks: under a steel shelter they had sat within 2 dB of the roof's drumming at every rate, so heavy
  rain sounded like light. Now 8 dB under at light rain, 10-12 dB under at heavy.
- tools/texture_stats.py `wave` and TextureStatistics.Waveform measure the 10 ms waveform; AudioLab
  `--textures wave`; `--rain ... near=off|only`.
- Open: in a car at moderate rain the 10 ms kurtosis is 4.5, just over the recordings; sleet and hail
  stay sharp ticks (Hertz contact of 10-40 µs; no recording to compare).
- The ear model (unheard; docs/EAR_MODEL.md). Sounds are placed by how loud they are to the ear,
  not by their level in decibels: loudness by ISO 532-1 (Zwicker), from each sound's own spectrum,
  measured from the sound itself (a recording from its samples the first time it plays, a live voice
  from its own output, an engine from what it is making now). The law is the same (/levels 45 %, the
  same pivot): a sound is turned into the speech line just as loud, the old law places the line, and
  the sound plays as loud as it. Speech is placed exactly as before. A recording's real level is its
  declared level plus where it sits in its buffer (its 125 ms gated RMS), so a click counts as the
  ear hears it, not by its peak.
- The idle lift is that law: an idling engine is mostly bass, so it is lifted more, and the 20 dB cap
  is gone (kept only with the model off). The lift's level estimate starts from the first block it
  hears, and below the threshold of hearing the lift holds.
- Every world voice keeps its tone at the level it plays at: two shelves (200 Hz, 10 kHz) fitted to
  the ISO 226:2023 contour difference between the level it really has at your ears and the level it
  plays at, held to the standard's 20-90 phon, moving at most 6 dB a second. First in the voice's
  chain, so its reverb send gets it too. The wind at your ears as well.
- Measured in the game's output (inbox/ear-model-2026-10-06): speech, footsteps, the fountain and the
  air conditioner within about 1 dB; the idling police car 10 dB louder, the idling diesel pickup 6,
  the hatchback 1 to 2; cars passing slowly 1.5 to 3 dB louder with more bass; thunder at 3 km 2
  with more rumble; rain 3; the door 2.6 dB quieter with more bass. The wind at your ears is lifted
  most: +17 dB in a light breeze, +13 at 4.5 m/s, +8 at 7. From the log: bird calls about 8 dB quieter, near rain
  drops about 12 louder, beacons (sine blips) an estimated 7 to 9 louder.
- `/listening` tells the game how loud your headphones are: a person talks from one step in front;
  Up and Down until they sound like a normal voice at arm's length; Enter saves (client.json,
  ListeningLevelDb, default 62.35 dB: that voice as loud as life). `/listening 58` sets it directly.
  It changes no volume, only the tone given back. `/ear off|on` switches the whole model for an A/B;
  OPENFPS_EAR_MODEL=0 starts with it off. An `[EAR]` line in the log every 10 s gives the listening
  level and the loudest voices' real and played levels, gain and shelves.
- The voice budget ranks a voice by its loudness once its spectrum is known.
- AudioLab `--game-levels`: `ear=on|off`, `listening=`, `set=ear` (the sources above, thunder at
  3 km, moderate rain), `set=wind`. `tools/ear_loudness.py`: an independent ISO 532-1 port (annex B.2,
  83.296 sone) and the before/after comparison of two captures.

- Texture round 1: the fountain, rain, trees and fire refitted on the statistics listeners recognise
  a texture by (unheard). Renders in inbox/textures-round1-2026-10-06, with a README and a table.
- The Elm Park fountain is bigger and has rocks: an 11 m basin (was 8), a 2.8 m bowl with a 2 m jet,
  eight boulders round the pedestal that the bowl's overflow falls onto and runs off, and twelve rim
  jets. Rebuilt in tools/gen_city.py; city.json regenerated. The rocks are a new prefab, rock_boulder,
  material Concrete (there is no Stone material).
- The fountain is heard from five places, each its own voice: the bowl and the four sides of the
  rocks. One synth per fountain feeds all five (WaterFeatureVoice), as one synth feeds a train's
  bogies. Map emitters are "water:park_fountain/elm_park/0..4" (prefabs elm_fountain_water_0..4).
  Each is placed by the whole fountain's level, so together they are as loud as one voice would be.
  A plain "water:park_fountain" still plays the whole fountain from one point.
- Fountain sound: every lump of water that hits the pool or the stone throws a 2-4 ms splash of
  spray in its own band, as loud as the lump is big. Lumps are of all sizes. A lump's bubbles come in
  a burst as its crater closes. Water on stone traps no bubbles and splashes harder. A drop's click
  into the pool is 13.5 dB quieter; its click on a hard surface is unchanged, so rain on streets and
  roofs keeps its level. Fountain level 75 dB at a metre (was 72; it moves 3.9 L/s, was 2.6).
- Rain arrives in swells over seconds (clustered drop counts), the same for every patch round the
  listener and for the near drops.
- Trees: each leaf strike and each twig episode is driven by a heavy-tailed small-scale gust, not
  the mean wind alone, so hard knocks stand out of the rustle. Park tree headroom 22 dB (was 20).
- Fire: a steady fizz of gas through the char under the crackles; before, the fire was silent
  between crackles above 2 kHz.
- Statistics: tools/texture_stats.py, and its C# twin TextureStatistics (AudioLab `--textures stats`,
  `compare`, `render`). Tests hold the fountain, street rain, a tree in a steady wind and the fire
  inside the spread of the reference recordings.
- RainSpike writes float WAVs.
- Open: a tree in the game's wind field is still gustier than every recording over 20 s; the fire's
  4-16 Hz movement is a little under the recordings'; fountain renders cost 7.6 % of a core (was
  4.7 %).
- New master limiter (unheard). It looks 2 ms ahead, measures true peak (ITU-R BS.1770-4, 4x
  oversampled), puts both ears at one gain, and limits to -1 dBTP.
  - The attack is smooth and spans the look-ahead. The release depends on what is playing: about
    130 ms after a single shot, about 1 s after a 2 s roll.
  - FMOD's limiter had no look-ahead and clipped the leading edge of shots and thunder flat at
    -2 dBFS. Its peaks between samples reached +0.02 dBTP. A 50 Hz tone pushed over it had THD+N of
    -26 dB; it is now -146 dB.
  - The makeup gain is unchanged. The mix is 2.1 ms later (101-102 samples).
  - OPENFPS_LIMITER=fmod puts the old limiter back. Renders are in
    inbox/limiter-48k-2026-10-06 (README there).
- The mixer runs at 48 kHz, which is what PipeWire, the devices and the renders already run at.
  FMOD's stream reaches PipeWire as s16le 48000 Hz, so PipeWire no longer resamples it.
  OPENFPS_MIXER_RATE=44100 goes back.
- Everything that read 44100 now reads the mixer's rate:
  - Steam Audio's HRTF, voices, traced reverb, traced echoes, late field and simulator.
  - The tail's filters and velvet taps.
  - Band shares, the ambisonic bed, the synth and granular processors.
  - UI and scope sounds. The scope's held note is still 661.5 Hz.
  - Engine benches and the lab spikes that use them.
- Per-sample constants chosen at 44.1 kHz now keep their time or frequency at any rate (At44k):
  tyre and squeal smoothing, the shift chirp, echo glides, air valves, rail clank and squeal, horn
  and whistle jitter, the engine's knock and pink noise, and the own-voice fades.
- One-shots carry the rate they were made at to registration. A door rendered before the mixer
  started can no longer play at the wrong pitch.
- A traced stage or echo rig traced at another rate than the mixer's is refused, with a log line,
  instead of playing time-scaled.
- Engine voices cost 7-12 % more CPU per second of audio, as expected. Mixer DSP on a street scene
  went from 2.9 % to 3.2 %.
- Tests: MasterLimiterTests and MixerRateTests. MixerRateTests checks for no 44100 default anywhere,
  and the same engine order, siren sweep and horn note at either rate. AudioLab `--quality limiter`,
  `scene=gunfire` and `scene=thunder km=`; `audio_quality.py limiter` and `flattops`.
- Doors on the Linux client make their sound the first time. `run-gtk-client.sh` now renders every
  door sound the client makes at start into the player's render cache for the build, as the Windows
  zip ships them, once per build (about 80 s on all cores; a build that has them skips it). The cache
  is named by the build, so it started empty whenever OpenFPS.Common changed, and a door opened
  before its render was ready was silent.
- Audio quality: what makes the synthesis sound grainy or static, measured (unheard). Report in
  docs/AUDIO_QUALITY_2026-10-06.md, renders in inbox/audio-quality-2026-10-06.
- The biggest cause is not fixed here: the fountain, trees and rain are tens of thousands of small
  events a second, and their 4-16 kHz bands measure like Gaussian noise. Recordings move 1.5 to 5
  times as much there. The report recommends refitting the models on band-envelope statistics.
- FMOD's resampler is now spline instead of linear. It runs on every moving voice (Doppler) and on
  every buffer not at 44.1 kHz. OPENFPS_RESAMPLER=linear|cubic|spline overrides it.
- Synthesised one-shots (doors, guns, claps, speech) are kept in float, not truncated 16-bit, and
  are brought to the mixer's rate on their render thread by a band-limited resampler. Thunder is
  too. UI sounds, beacons and driving aids are float.
- A car's reflection no longer skips 23 ms of sound whenever its channel's pitch makes FMOD take an
  extra block. The front of a passing car no longer steps at nearly every block. Both read on a
  continuous clock at the car's channel rate.
- Smoothed per-block steps: the binaural stage's spatial blend, a traced echo's input gain, and the
  ear wind's knee and buffeting rate.
- Triangular dither on the master, because FMOD hands PulseAudio 16-bit audio. Off for the lab's
  WAV writer, whose files are read for exact silence; OPENFPS_DITHER=0 or 1 overrides.
- The boundary reflections run at the mixer's rate, not the sound card's (9 % off on 48 kHz
  devices).
- The "Mix loudness" log line's peak is the peak since the last line. It was the peak since start,
  so it read -0.0 dBFS all session.
- AudioLab `--quality` (resampler, orbit, echo, ceiling, quant, lsb, output, thunderfile, scenes)
  and tools/audio_quality.py measure all of this. MasterTap can capture float
  (OPENFPS_AUDIO_CAPTURE_FLOAT=1) and before the limiter (OPENFPS_AUDIO_CAPTURE_PRE).
- The thunder lab's files are upsampled band-limited.
- A granular read past the end of its buffer is clamped.
- Weather can be set as what falls, how hard and how big. `/weather rain` takes a class (drizzle,
  light, moderate, heavy, extreme), a rate (`/weather rain 12`), a radar reading
  (`/weather rain 45 dBZ`) or a drop size (`/weather rain heavy drops 3 mm`); `/weather drizzle`,
  `/weather freezing rain`, `/weather sleet`, `/weather snow` (light, moderate or heavy) and
  `/weather hail` with a size (pea, marble, penny, quarter, golf, tennis, baseball, softball, or
  millimetres) set the other kinds. The reply says it back with its colour on the radar: "Rain,
  heavy, 25 millimetres an hour, drops 1.8 millimetres, orange on the radar." Drizzle is pale green,
  light green, moderate yellow, heavy orange, extreme red, hail purple, snow blue. The drops are a
  gamma spectrum of the given median size carrying the rate; a radar reading gives the rate by the
  WSR-88D's Z-R and the median that has that reflectivity. Restart the server: the world state
  message has three new fields (the kind, the drop size, the hail size), after the rate.
- Snow is all but silent on the street and a faint thump on a sheet roof. Sleet is ice pellets:
  hard ticks that bounce, louder than rain of the same water. Freezing rain sounds like rain. Hail is
  ice spheres falling at their own speed (about 12 times the square root of the size in cm, m/s),
  struck for the Hertz contact time against what they land on, and bouncing off hard ground; a
  sheet roof takes at most half of a stone's energy. Golf-ball hail runs the master limiter 20 dB
  down, as gunfire does.
- Near drops are played one by one. Within 2.5 m, and on your own head and shoulders under the open
  sky, the loudest drops are taken out of the rain's patches and each played where it lands, about
  12 a second in all: more than that, the lab's `--rain resolve` found, are no longer heard as
  separate impacts. On a car roof beside you, under a shelter's sheet, or in hail, they are every
  ping and every stone.
- Sitting in a car in the rain, the roof, windscreen and rear glass drum over your head through the
  headliner, and the street comes in through the car's shell. Side windows take no rain until wind
  drives it onto them, which is not modelled yet.
- Renders of rain at every class, two drop sizes, a radar reading, freezing rain, sleet, snow and
  three sizes of hail, on the street, in a park, under the bus shelter, beside and inside a parked
  car, under a tree and by a pond, at the level the game plays them (through the master limiter),
  are in inbox/rain-round3-2026-10-06 with a README.

- The tests run on GitHub (`.github/workflows/tests.yml`): every push to main and every pull request,
  or by hand from the Actions tab. Eight runners each take an eighth of the test classes
  (`tools/ci/shard_tests.py`); results are kept for two weeks as artifacts. No FMOD or Steam Audio
  is needed: no test loads the native audio engine. GitHub builds in Release (the audio tests
  synthesise seconds of sound), and skips the six tests marked `Category=Timing`, which hold this
  machine's speed or real time; run those here with `dotnet test OpenFPS.Tests --filter Category=Timing`.

## 2026-10-05

- Rain can be heard. Nothing played before; now the drops are synthesised on whatever they land on
  round you: a road clicks, grass is softer and lower, a pond adds the small ringing bubbles, a sheet
  metal roof over you drums, a car beside you rings on its steel and glass, a tree patters and drips
  big drops onto the ground under it. It comes from where the surfaces are: a near and a far patch in
  each compass direction, and the roof over your head as its own voice. Indoors under a concrete roof
  the roof is silent and the street is heard through the walls and windows (with a window shut it is
  barely audible; an open one lets it in). The bus shelter's glass ends shade the street behind them,
  and you hear round their edges. How hard it rains is the server's precipitation turned into a rain
  rate: light (about 1.5 mm/h), moderate (Rain front, about 7), heavy, and violent (Storm, 60). It
  builds up and dies away over a minute as the weather changes; snow makes no rain sound. To try it:
  `/weather rain` or `/weather storm`, or a rate: `/weather rain light`, `moderate`, `heavy`,
  `violent`, or a number of millimetres an hour (`/weather rain 12`). Rain set by hand stays rain
  whatever the season. Then stand on Main Street, under the bus shelter on Main Street (x 8, y -60 in
  player coordinates), in Elm Park under a tree, and indoors on a top floor. Restart the server: the
  world state message has a new field. Moderate rain on an open street plays at about the level of
  a window air conditioner three metres away. Renders of each case at four rates, at the level the
  game plays them, are in inbox/rain-2026-10-05 with a README. Not done yet: rain blown onto
  walls and windows by the wind (with no wind a vertical pane takes no drops, so there is no tapping
  on glass), gutters, downpipes and run-off, and wet tyre noise.
- The bus shelters' roofs are a 0.7 mm steel sheet (new prefab metal_roof) instead of a 10 cm steel
  box. As a box they were a slab to anything that asked, so the rain on them was silent; the sheet
  also lets a little more of the street through from above, as a real canopy does.
- Rain on hard and soft ground is darker and smoother than in the first renders: each drop's click
  now lasts as long as its water takes to spread on the ground, not just the time it takes to stop,
  and its first contact is not a single-sample spike. Measured against recordings of rain on streets,
  in a garden and in a wood, the street is now within a few dB in every octave and no grainier.
- `--rain` in the AudioLab: `levels`, `render out=DIR` (at the game's level), `live` (through the
  real provider, against an air conditioner, a fountain and a tree), `physics` (drop counts, the
  kinetic energy against van Dijk 2002, the plate law for roofs and glazing), `survey map=city
  ear=x,y,z` for a real place, and `compare=FILE.wav` for a recording.
- Two maps of real places, made from open data: "magnolia tx" (magnolia_tx), a 3 km square south
  of Magnolia, Texas, starting on the drive of 31907 Bobcat Lane, and "albany or" (albany_or), a
  3 km square of southwest Albany, Oregon, starting in front of 1042 Belmont Avenue Southwest.
  Neither is the landing map. Roads, names, lanes, surfaces, gates, fences, sidewalks and railways
  are OpenStreetMap's; buildings are Overture's footprints with their heights; addresses are
  OpenStreetMap's and the National Address Database's, with Census interpolation for houses they
  miss; the woods are ESA WorldCover's. Lot lines, rooms, wall materials and individual trees are
  generated. Each lot is named by its address (the front yard is "31907 Bobcat Lane", then "back
  yard" and "side yard"); rooms are "31907 Bobcat Lane, kitchen"; roads are named along their
  length and junctions by their roads. Houses within 300 m of the start (200 m in Albany) have rooms
  and inner doors; the rest are one room with a front door. A few cars drive the main roads.
- tools/gen_osm.py makes such a map from any place: the area is a bounding box, a centre and size,
  an OpenStreetMap boundary or a ZIP code area; `--detail=low|medium|high` chooses the layers; every
  entity is tagged with its 250 m tile and its layer for a later streaming loader.
  tools/fetch_place.py downloads and prepares the inputs. How, the sources and their licences:
  docs/MAPS_FROM_REAL_PLACES.md.
- A map can have a name for the maps list (MapData.Name, carried as MapSummary.Name). F6, /maps,
  /join, /where and travel messages say it; /join takes the name or the id, with spaces, underscores
  or hyphens.
- Maps in OpenFPS.Server/maps/places load with the others, and are kept out of the test output's
  maps folder.
- A turned room is measured in its own frame. The survey that fills in a room's materials and decides
  whether it is enclosed looked for walls along the map's axes, so a house turned a quarter round
  was found half open. The city's rooms are all square to the map and are unchanged.
- Loading a big map: the server's room survey and the client's openings pass ask each room about
  the boxes near it, not every box on the map (18 s and 16 s on Magnolia before, under a second
  now), and the road network checks its junctions once per road. Same answers as before.
- New prefabs: siding_wall (timber-framed wall in lap siding), shingle_roof (asphalt shingles on a
  deck) and gravel_floor.
- A car close enough to be heard as two voices (its tailpipe and its front) now has each end placed
  as a point. Both voices were also spread over the 3.3 m between the ends, so the car stopped
  getting louder inside 3.3 m: 4 dB short 2 m behind a hatchback, 9 dB short at 1 m. Measured in the
  game's output: +4.5 dB 1 m behind a hatchback, +5.1 dB behind the police car, +1.6 to +2.2 dB at
  2 m; nothing changes beyond 3.3 m.
- AudioLab `--game-levels` plays one thing at a time through the real client audio (the client's
  audio system, the voice budget, the placement, the idle lift, the HRTF and the master) and
  captures the output: cars idling and passing, your footsteps, a passer-by's speech, the fountain,
  an air conditioner, a door, the wind at the ears. `spectra` measures how much of each engine is
  bass, idling and at full load. `tools/game_levels.py` measures a capture (RMS, peak, LUFS, dB(A),
  an equal-loudness view, the share below 100 Hz, gaps). Results and renders in
  inbox/idle-loudness-2026-10-05. Found: idling cars are 4 to 12 dB(A) under where the loudness law
  means them, because the law and the idle lift count an idling engine's bass, which is most of it
  and barely heard. Not changed; the README gives Cody the numbers for a decision.
- The front of a car is no longer silent. The engine's own noise (valve ticking, diesel clatter, the
  belt, the turbo, the intake) leaves only through the engine bay, and every car let out a flat 0.15
  of it, so an idling hatchback was louder behind than in front. The bay is now its openings (grille,
  open floor) against its lining: 0.63 for a modern car, 0.89 for a classic with no undertray or
  liner, 0.66 for a pickup, 0.87 for a step van; trucks, buses and bikes are as they were. The sound
  leaves by the grille and from under the car, so it is heard straight from in front and less from
  behind. Checked against NHTSA's quiet-car measurements (FMVSS 141 final rule, 2016): idling cars
  6 to 10 dB quieter behind than in front, 56.6 to 59.9 dB(A) passing at 10 km/h. The hatchback now
  measures +6.4 dB and 57.4 dB(A) (it was -2.2 and 52.5). The exhaust is unchanged.
- Road cars have electric radiator fans. They run at low speed when the air conditioning is on and
  the car is under about 30 km/h (each driver turns it on somewhere between 20 and 28 C, from the
  server's weather), and on the coolant at 95 C (low) and 102 C (high).
- The diesel pickup, the 7.3 Power Stroke, the step van and the straight-six saloon are 2 to 5 dB
  louder at full throttle with their bays opened, and their declared levels were re-measured. The
  city vehicle voice table was updated for the pickup, step van and mail truck, which moved at a
  50 km/h cruise; the cars, trucks, bus and bikes did not.
- AudioLab `--car-fronts` renders a car idling from in front and behind and passing at 10 km/h, at
  the level the game plays it or in pascals; `tailpipe` and `fan` measure those alone. Renders in
  inbox/car-fronts-2026-10-05.
- Thunder no longer crackles and breaks up (round 2, unheard). The rumble had been a train of
  separate shock waves with exact silence between them (up to 386 holes in a cloud flash). Now the
  air is turbulent: from the server's wind and gustiness, each arrival loses its top to scattering,
  and what it loses comes in behind it as a tail, longer the further it came (a fraction of a
  millisecond at 100 m, a tenth of a second at 8 km), so the gaps fill with rumble while a close
  crack stays a crack. The channel's bends below 8 m are now followed at every distance, not only
  within 3 km. The game keeps thunder in 32-bit float (its quiet end was being cut to the last bit
  of sixteen) and never renders it below 24 kHz. Measured against five recordings of real thunder
  (tools/thunder_texture.py): no holes in any render, and from 3 km out the texture is within the
  recordings' range; strikes within a kilometre are still a little rougher above 500 Hz. Levels,
  lengths and pitch are as before. Renders in inbox/thunder-round2-2026-10-05.
- The fountain and the trees are smoother again (round 3). The grain left in the fountain was
  still the falling lumps of water: they now land over a longer moment, so their sound sits lower,
  under the hiss, as a little more low splash. Its drops now come in the sizes a breaking jet makes,
  without the long tail of large drops that rain has. Measured against the recorded fountains, the
  hiss is now as smooth as theirs, and the loudness is unchanged. In the trees, how hard two leaves
  hit now depends on the angle they meet at. Before, it was a made-up spread whose loudest hits were
  twenty times the faintest and stood out as scratches. A park tree's leaves also fold away from the
  wind a little more, as large soft leaves do. Its rustle grows more slowly with the wind: the gusts
  swell less, and in strong wind the tree is about 2 dB quieter than before. Pairs are in
  inbox/nature-round3-2026-10-05.
- Thunder and lightning (unheard). In a Storm the server runs a thunderstorm cell that forms upwind
  of the map and drifts across or past it with the wind, flashing about twice a minute on average
  (four at its peak), a quarter of the flashes to the ground, about four strokes each; heavy Rain
  flashes now and then (about once in half an hour at the server's 0.6). Most strikes are kilometres
  away; a strike within a kilometre of the map's centre comes about once in ten hours of storm. Each
  flash is sent to every player on every map, wherever they are on it, as one event whose seed and
  numbers rebuild the same channel on every client (OpenFPS.Common/Lightning.cs,
  OpenFPS.Server/Systems/LightningSystem.cs). The client works out the thunder for where you stand
  (OpenFPS.Client.Core/AudioEngine/Core/Thunder.cs): the channel is a tortuous walk of 8 m steps
  (Hill's 16 degrees), every bit of it sends an N-wave at once, and each arrives after its own
  distance over the speed of sound, so the nearest part is the crack and the rest is the rumble. The
  air takes the top off with distance, the ground under you adds a second arrival, and refraction
  lifts thunder from high and far over your head (it fades out past about 15-25 km). It plays in up
  to three parts, one per direction it comes from, through the same walls, edges and facades as any
  other sound. `--thunder` in the AudioLab measures it; renders are in inbox/thunder-2026-10-05.
  There is no cue for the flash itself.
- The weather's wind makes sound. You hear it at your ears: a low, buffeting rush, louder in the ear
  on the far side of the wind and quieter in the ear it blows straight into, so turning your head
  tells you where it comes from. Facing into it, both ears are the same; with your back to it, both
  a little louder. It is the air moving past your head, so walking into the wind makes it stronger
  and walking with it makes it weaker. Indoors there is none at all, and a walled yard or a street
  between tall buildings takes some of it off. A closed vehicle has none, a car with its windows
  down some, and a motorcycle rider a helmet's worth. It gets no reverb and is not placed anywhere:
  it is in your ears. Walking or running in still air outdoors makes only a faint low rush: the game's
  walk (4.5 metres a second, a jog) is heard as a real walk's 1.4. The levels are what reaches the
  eardrum, which is 14 to 19 dB less than the published wind-tunnel microphone figures.
- The trees, the fire and the fountain now move with the server's weather instead of a fixed
  breeze, and every player hears the same gust reach the same tree at the same moment.
- `/weather` (developers and the administrator) says the weather and the wind. `/weather storm`
  (or clear, rain, snow) and `/weather wind 8 north west gusty` set it for everybody; it arrives in
  a few seconds and holds until `/weather auto`. Try `/weather wind 10 north` in Elm Park
  (`/tp -375 195 0.2`) and turn slowly: the wind moves between your ears, and the trees around you
  roar with the gusts. `/weather wind 0` is still air. Client and server must both be this build:
  the weather message has three new fields.
- The park fountain and the wind in the trees are smoother; their tone and loudness are unchanged.
  The fountain's static came from three things. Only twelve drop impacts were rendered per 3 ms
  block, each standing in for several drops. The falling lumps of water struck as sharply as
  single drops, and each lump carried a hundred times a drop's energy. The bunching of the drops
  stepped the level up and down tens of times a second. Now every impact is rendered, a lump lands
  softly in the foam left by the one before it, and the bunching glides. It is also averaged over
  the eight rim jets and the strands falling off the bowl's lip, since each one bunches on its own.
  For the tree, an eddy hitting a twig was 400 leaf strikes, about ten times what a twig's sixteen
  leaves can make. It is now about 35, so the rustle comes as many small patches instead of a few
  loud ones. Each bough reads the wind where it is in the crown, so a gust takes a second or two to
  cross the tree instead of arriving everywhere at once. The wind field's gustiness goes from 0.3
  to 0.25, the value the surface-layer law gives at a tree's height over this ground. Before and
  after pairs are in inbox/nature-round2-2026-10-05.
- After moving to another map, many sounds played the same in both ears: the fountain stayed in
  front of you however you turned, and about half the speedway's cars had no direction. Each room's
  reverb borrows a binaural stage from the same pool as everything else and sets it to pass its
  stereo through; leaving a map gave those stages back still set that way, and the next sounds to
  borrow them were never placed. A stage taken from the pool is now always fully placed, and a
  room's stage is only pooled again once it has come off its bus. `AudioLab --map-travel` checks
  it: 22 of 40 sources on the right were mono after city to speedway, now none.
- The rooms map (`default.json`) is no longer served. It is a test fixture now, in
  `OpenFPS.Tests/maps`, and `./run-server.sh rooms` is gone. A player last saved on it lands on the
  starting map.
- `/levels real` is gone. 100 percent is still there as a number, but it is literal source levels,
  which on headphones lost footsteps and idling cars; the default, 45 percent, is the setting to use.
  `/levels` now says "the default" when you are on it.
- `/give akm 100` said it gave 100 and made 50 (the most one `/give` makes); it now says 50.
- `/tp` with a bad number said "Usage: /move".
- Roles follow the agreed table (docs/PLAN_2026-10-05.md, docs/SERVER_SECURITY.md). Everybody can
  make maps of their own with `/map new`, make them public or private, and invite people; on your own
  map you can build, spawn, move yourself and save, as developers can anywhere. `/tp` needs a
  teleporter in your inventory, with unlimited uses; it charges for two seconds and is heard leaving
  and arriving (the sounds come with the admin gun work). `/move` is the tool for moving yourself by
  coordinates. Developers can give ordinary items and grant players permissions they have
  themselves; only the administrator gives premium items (the teleporter, vehicles). `/spawn` makes
  walkers, parked vehicles, trains on existing track, and parked aircraft (not flyable yet; no
  jets). Moderators no longer build; developers no longer announce or use `/where`. Old single
  grants of "tp" are dropped: tp is no longer a permission.
- Somebody killed leaves their body where they fell, and you can pick it up: an item with the item
  beacon, called "body of" and their name. E lifts it over your shoulder; it takes both hands, will
  not go on your back, and slows you to 1 metre a second, running or not. `/drop` sets it down. A
  player killed also leaves their things in a bag beside the body ("sean's belongings") and comes
  back after 60 seconds with nothing, told at once and at 10 seconds. Taking the bag takes out what
  fits into your hands, back and pockets; the rest stays in it. Pedestrians are replaced a minute
  later, out of sight. Bodies and bags nobody carries go after half an hour, at most 30 of each on a
  map. A driver shot beside their parked car no longer breaks the car: somebody comes back for it.
- Standing still beside someone no longer moves you. Movement tipped a player's collision body over
  with where they were looking, so a player looking down swept through whoever stood next to them; on
  Kestrel House's roof that pushed Sean into and out of the parapet every other tick until he came
  out of its far side and fell to the ground. People stand upright for movement now, and a push that
  would leave you deeper inside something is not taken.
- Bumping into a person says who: their name, or "someone". People are made of skin, not of the floor
  under them (movement used to write the floor's material into the player).
- The Linux client's log starts fresh each run (the previous one kept as `.prev`). It had stopped at
  1 GB on 2026-10-04 and logged nothing since.
- A test holds the city's 21 vehicles to their approved voices. Checked after "too reverby, all the
  same" (2026-10-05): nothing in the vehicle voices or the reverb has changed since they were approved;
  the commuter cars at a cruise are mostly tyre noise on one shared tyre, 11-20 dB over their engines
  (renders in inbox/vehicles-2026-10-05). Waiting on Cody.
- Other players' footsteps are heard. Each step was worked out from inside that player's own body,
  which counted as a wall of whatever floor they stood on, so every step of every other player came
  through about 8 dB down and muffled. People walking the city were not affected.
- Somebody driving, or riding in, a car no longer makes footsteps along the road: a seated player was
  given the car's speed, which read as running. Client and server must both be updated.
- Vehicle beacons are heard. Every one sounded from inside its own car's floor, so it read as behind
  a wall and was never played. It now sounds from the side of the car facing you, and the car you sit
  in is not counted. Only parked, drivable cars have a beacon; moving traffic is placed by its engine.
- Windows: the client asks for a 1 ms timer. The audio thread ran at 60 Hz instead of 250 and the game
  loop at 63 Hz, so pass-bys stepped in pitch and moving sounds lagged about 110 ms; engine rendering
  workers were slowed by the same tick. The log states the timer resolution at start.
- Doors are heard the first time you open them. Each door sound is a simulation that takes seconds to
  run, and one not ready within a tenth of a second was dropped; the client rendered only some of them
  at start, nothing was kept between sessions, and the towers' glass front doors were rendered at the
  wrong width (1.0 m against 1.9 m) so never matched. Now every sound the city's doors ask for (pushed
  and pulled openings, gentle, normal and hard closes, every width) is rendered at start, each render
  is kept on disk for the build, and the Windows zip ships them all ready (164 sounds, about 30 MB).
  A test checks every door on the city against the list.
- A key unlocking a door no longer sounds like a coin dropped afterwards. The spare keys hanging on the
  ring (two, four or six of them) struck each other as the key went home and rang on through the
  whole unlock; every keyring now has one spare key, as the worn one Cody picked did
  (inbox/door-keys-2026-10-05). Approved by Cody: "excellent".
- The glass front door, the glass shop door and the lift door are physical models now, like the knob,
  push-bar and sliding doors: an aluminium frame round a toughened pane with its seal, latch, bar,
  pull handle, closer and sweep; a lift leaf on its rollers, run by its operator, with the coupler,
  the lock's hook and the rubber edge. A key in a lock is its own model, on any keyed door: the
  keyring jingling, the pins over the cuts, the turn drawing the latch, timed to the door's key
  events. The knob door can be pushed open as well as pulled, and the push-bar door pulled from
  outside by its lever; the approved openings are unchanged. Unheard. Renders and notes in
  inbox/door-models-2026-10-05. Known gaps: the lift's close is soft, the key's turn is thin below
  1 kHz, the glass front door's bar push is about 5 dB over the steel door's, and the client renders
  twenty glass door sounds in the background for about two minutes after it starts.
- The server sends far less: about 1.5 instead of 5.7 megabits a second per player on the city, and
  about 150 instead of 580 packets a second. Things standing still (parked cars, people waiting, a
  bus at its stop) are no longer re-sent thirty times a second; they go again the moment they move,
  and once a second while they wait. Positions are sent in a tighter form that keeps them to the
  millimetre. Your health and what is under your feet are sent only when they change. Nothing should
  sound different. Client and server must both be updated together. The next steps, which trade
  something, are in docs/PLAN_2026-10-05.md.
- Doors open the way real ones do. Every hinged door is pushed from one side and pulled from the
  other: room doors swing into the room, and exit doors (push-bar doors, the towers' front entrances,
  the roof and terminal doors) swing out. A push bar is only on the inside. From the street a tower's
  front door is locked: the key goes in and turns, then you pull the door open. From inside you push
  the bar. No door moves into a person, whatever moves it: a closer waits, an automatic door reopens,
  and you cannot shut a door on someone ("Someone is in the way of the door"). A door you push open
  into someone stops against them. The key's own sounds are coming with the door models.
- Guns have a fire selector: X moves it on, Shift+X back. The AKM and AR-15 have safe, semi and
  auto; the 1911, pump shotgun and M700 have a safety; the Glock and revolver have none. On safe the
  trigger does nothing. On auto the gun fires for as long as Enter is held.
- The admin gun (administrator only) never runs dry and fires any calibre (Y, or `/calibre`). X sets
  what it does to what it hits: kill, vaporize, freeze for 10 seconds, or inspect (says what it is,
  whose, its id). Vaporized things come back on restart unless the map is saved; floors and ground
  cannot be vaporized. Its report is the calibre's own with a marker sound; `/admingun report 1-5`
  tries the five candidates (renders: inbox/admin-gun-2026-10-05). Unheard.
- The teleporter is heard: a rising charge on the person holding it, a low thump where they left (the
  air rushing into the space), a pop where they arrive. Something given plays its own hand-over sound
  at the receiver with the spoken line: a gun's action, a sword drawn a little, the teleporter's
  ready tone. Unheard.
- Six fixes from the Resonance port (unheard): tyres, their squeal and the rolling roar were 9 % sharp
  on a 48 kHz device; the city bus's air compressor knocks at the back with its engine; trains read
  from a model file keep their third axle; a machine built on another keeps everything its base had
  (the side-pipe V8's pipe is on its right side); an air horn written as a model reaches buses and
  trucks; a bell's blows render with their own headroom instead of being flattened.
- Doors are heard again. Every door's sound was placed on the edge of its leaf, which overlaps the
  wall by 5 cm, so it was inside the brick and inside the leaf: a front door from 3 m away in plain
  view came through at -46 dB. Door sounds now come from the handle (7 cm in from the edge), 25 cm off
  the leaf on whichever side you are on: 0 dB from the same spot.
- A sliding door's sound moves with its handle across the doorway as the leaf slides, from where it
  starts to where it stops. It used to play the whole run from the middle of the glass where it
  started.
- Each house's patio door is joined to its back garden; it was joined to "outdoors", which is not where
  it opens.
- Water, fire and wind in trees, as physical models (unheard). Nothing is a recording.
  - Water: drops striking a pool and the bubbles they trap, each ringing at the note its size gives
    it (3.26 / radius), rising as it goes; coherent water plunging and making bubbles of every size.
    Drop sizes, speeds and which drops trap a bubble follow Medwin (1992) and Atlas (1973). Fitted
    to a recording of a fountain (octaves 500 Hz-16 kHz within 2 dB) and to Watts (2009) for level.
  - Fire: flames that roar and puff at 1.5 / √width per second; crackles from steam and resin pockets
    bursting, sizes on a power law measured from recordings, in clusters; big ones throw an ember that
    ticks on the brick; steam hissing and sometimes whistling from log ends; a log settling every
    minute or two with a rattle of charcoal and a flare. Its crackles stand 45 dB over its mean, and
    the voice renders with that much room, so they are not clipped.
  - Wind in trees: leaves on twigs flutter and strike each other in short episodes, boughs sway on
    their own frequencies, and air sheds vortices off the twigs (a pine sighs rather than rustles).
    The level rises about 10 dB when the wind doubles, as Fégeant (1999) measured.
  - One wind field for the whole map: gusts travel downwind at the wind speed, so a gust reaches the
    trees upwind of you first. The fire roars harder and the fountain's spray drifts in a gust.
- Elm Park, north of the housing estate (the open ground inside the rail loop): a lawn with paths, a
  tiered fountain in a square basin in the middle, and fourteen trees. A path leads in from the north
  end of Sycamore Lane.
- 58 Alder Street's back garden is fenced in timber with a gate onto the strip before the park, and
  has a brick fire pit with a fire burning.
- AudioLab `--nature`: levels, renders and texture statistics for each model; `compare=FILE.wav` for
  a recording; `live` plays each through the real FMOD voice path and checks its level against the
  loudness law.

## 2026-10-04

- Your gunshots come from you where you are when they are heard, not from where the server had you,
  which while walking was a step behind.
- A driver's yell stays at the car's window and moves with the car; a pedestrian's line stays at
  their mouth as they walk. Both used to trail behind by however far they had moved before the line
  was heard.
- The server logs voice chat per sender every ten seconds: frames, bitrate, map and how many players
  it went to.
- I opens your inventory as a list: everything in your hands and on your back, one entry each with
  its rounds ("AKM, 30 rounds, on your back"); Enter offers take in your hands, sling on your back or
  drop, for that one thing even among ten of the same name. Shift+I says it all in one sentence.
- A thing you put down is an item beacon again. Things you carry no longer count as item beacons:
  they were always the nearest, and took every item beacon's place.
- E picks up an item lying within 2 metres (before shutting a door). It used to do nothing.
- Dropping something where no floor was found sent it 1000 metres under the map; it lands at your feet.
- Stairs and roofs. The stairs in the city's blocks of flats could not be climbed: the slabs were laid
  whole over the stairwell and each flight stood under the next, so you stopped at the second step.
  Each stairwell is now a dog-leg: go up a flight, turn round, and the next flight starts beside you.
  Every block of flats has a last flight up to a stair housing on the roof, with a steel push-bar door
  out; the roof is a named place ("Marlow Tower roof") with a waist-high parapet all round. Each end
  of every flight plays the stairs beacon (four rising notes), and reaching it facing along the flight
  you are told, once, "Stairs up, 10 steps, to floor 3", "Stairs down, 10 steps, to floor 2" or
  "Stairs up, 10 steps, to the roof". The floor's name is said when you step off the stairs, not
  halfway up. Footsteps going up are lighter and a little higher, going down heavier and a little
  lower, and on the stairs each lands on a tread. AudioLab `--walk` takes a route (`via=x,z;x,z`)
  and `trace`.
- After the hit or kill chime you are told what the shot struck and how far: "Hit pedestrian at 17
  metres.", "Killed sean at 40 metres.", "Hit sean in the head at 340 metres." Surfaces the same way:
  "Hit concrete at 17 metres."
- A rifle scope. The M700, a .308 bolt-action rifle with a 4-12 power scope (staff: /give m700).
  Numpad star raises it; Num Lock must be on, and the game says so if it is off. Numpad 8, 2, 4 and 6
  aim in small steps that get smaller as you zoom in; 5 says what is on the crosshair; 7 and 9 read
  out the people and vehicles in view; plus and minus zoom; 1 and 3 set the elevation turret and say
  the distance it is zeroed for; period is the rangefinder; hold 0 to hold your breath; slash or
  Enter fires. A soft tone pulses faster and higher as the crosshair nears someone and holds a note
  on them. Shots through the scope fly: they drop, the wind carries them and they take time to
  arrive (about a second to 600 m), so aim high for distance and ahead of anyone moving. A miss on
  your target is called out ("40 centimetres low"). A head shot does double damage. The bolt is
  heard after every shot. Renders in inbox/scope-2026-10-04.
- Gun handling recordings with the room taken out: inbox/weapons-dry (tools/dereverb_wpe.py).

## 2026-10-03

- Car windows roll down and up: R in a vehicle, or /window, /window down, up or half. Anyone seated
  can do it and it moves every side window: about 2.5 s down and a little under 3 s up. The sound is
  a simulated power window (motor, worm gear, the glass in its rubber channels, the seal at the top
  and the stop at the bottom), each door's a little different, heard inside and quietly outside
  (inbox/car-window-2026-10-03). With the windows down the street, the wind and your own engine come
  in. Somebody on voice chat in a car is heard through the car: muffled from outside with the
  windows shut, clearly with them down, so you can hear them as they drive by. Parked cars start
  with their windows up.

- Guns hold real magazines: AKM 30, AR-15 30, Glock 17, 1911 7, .357 revolver 6, pump shotgun 6
  shells. Each shot spends a round. An empty gun clicks and says "Empty. R to reload."
- /reload takes as long as the hands take, and you cannot fire meanwhile. A reload from empty takes
  longer, because the bolt or slide must be sent home. A pump gun is loaded one shell at a time.
  Everyone near hears a reload and an empty click; the sounds are synthesised, fitted to recordings
  of real guns (inbox/reload-sounds-2026-10-03).
- Spare rounds are kept per calibre. A gun you pick up or are given for the first time brings three
  spare magazines. /ammo says what is in your gun and what you carry; /draw, /stow and /inv say
  the rounds. Staff can give ammunition: /give sean 9mm 60.
- Shooting a person takes health. Buckshot spreads with distance; pistol rounds weaken past 50 m.
  The shooter alone hears a chime for a hit and a rising three-note figure for a kill.
- A killed player is told "You died." and gets up at the spawn after 5 seconds. A player who is hit
  is told how much health is left. People in the street can be shot: the body falls, which everyone
  near hears, is taken away after 10 seconds, and somebody else walks the same route.
- R depends on what you are doing: in a vehicle it works the window, with a gun it reloads,
  otherwise it slings what you hold. Enter fires only with a gun in your hands; otherwise it
  interacts, like E.

- Players are beacons. Every other player near you calls with two soft notes falling a minor third,
  G4 then E4, from head height: the nearest four within 30 metres, never you. A player in your team
  calls the same notes on another instrument: hollow and a little reedy (the login chime's octave and a
  triangle's odd harmonics), the same pitch and as loud. `/beacons player` switches them; a map can force
  or forbid them like other beacons.
- Teams: `/team create`, `invite`, `join`, `leave`, `list`, `kick`, `open` and `close`, and `/t` to
  talk to your team. Up to 16 players, kept in teams.json beside friends.json. When someone joins or
  leaves, their beacon changes tone for everyone nearby straight away. Team chat has its own sound
  and is read in the Private ring.

- Presence notices. When someone logs in, logs out, loses connection, is kicked, or goes away,
  everyone else gets a line on the All channel: "cody is online.", "cody logged out.", "cody lost
  connection.", "cody was removed from the server.", "cody is away.", "cody is back." Away is /afk
  or five minutes with nothing done; back is the next thing they do. Logging in again from another
  machine announces nothing. Each notice has its own sound, chords on a triangle wave that nothing
  else uses: C major rolled upward for online, the same rolled downward for logged out, a C minor
  stopped short and two broken stabs for lost connection, A minor sinking into E minor for away and
  the reverse for back. Settings has "Online and offline sounds" to turn the sounds off; the notices are
  still read. AudioLab `--presence-sounds` writes the five sounds (inbox/presence-sounds-2026-10-03).

- Roles and permissions. A fourth role, Moderator: announcements, finding, going to and bringing
  players, kick and mute; no building. Each gated command is a permission; roles are sets of them;
  an Admin can give one account single commands (`/grant NAME COMMAND`, `/revoke`, `/perms`).
  New commands: `/tp NAME` (go to a player), `/bring`, `/move NAME x y z` and `/move NAME to OTHER`
  (Admin), `/kick`, `/mute`, `/unmute`, `/give [NAME] ITEM`. Table in docs/SERVER_SECURITY.md.
  The accounts database gains Permissions and CustomRole columns on first start (backed up first).
- Custom roles: an Admin makes a named role with its own permissions (`/role create builder tp
  spawn`) and gives it with `/setrole`. The player is told "cody made you a builder. You can now
  use: spawn, tp." Grants say who gave them. `/give [NAME] ITEM [COUNT]` says "You gave sean 1
  AKM." and sean hears "cody gave you 1 AKM." and where it went.
- Saved Servers (Linux): Tab leaves the list instead of choosing the next server.
- The command box: `/help` lists the commands you may use, by group; `/help COMMAND` says how to type
  it and what it does; `/help settings` lists your own sound settings. A mistyped command is answered
  with the nearest one you can use ("Did you mean /give?"). A player can be named by the start of
  their name when only one fits, and an item by its name or the start of it (`/give sean akm`).

- Connecting to a server by name (codyhurst.com) uses its IPv4 address. LiteNetLib picked the IPv6
  address, and that connection was never answered; by IPv4 the same login is accepted.
- The VPS runs build 074d2a719a38 (voice chat). The previous build is backed up on the VPS as
  `~/openfps-server-backup-e27b577838ac.tar.gz`.

- Bursts of street noise when walking between rooms are fixed. A doorway is the wall's thickness and
  lies in no room's box, so for sound it was treated as outdoors: in the Brandt Court stairwell's
  doorway the outdoor reverb went from 1 % to 100 % while Cody stood in it, carrying the traffic and
  sirens. A point in a doorway between two rooms is now in the room on its side; a doorway to the
  street is still half in and half out. Zone names still say "doorway between A and B". Unheard.

- Voice chat between players works end to end and is heard in the world. What you say goes to the
  server and from there to everyone on your map; each listener hears you from your mouth, at a
  person's speaking level, through the walls and openings between you and in the room you are in.
  - Codec: Opus at 64 kbit/s, full band (to 20 kHz), highest complexity, with in-band error
    correction. It was 24 kbit/s VOIP. Both clients use the same settings (`VoiceCodec`).
  - A microphone not at 48 kHz is resampled with a windowed-sinc filter (`SincResampler`); it was a
    straight line between samples.
  - Every packet carries a sequence number (`VoiceData.Sequence`, appended). Old clients send none
    and their packets are played as they come.
  - Each listener keeps one continuous voice per talker (`TalkerStream`) instead of a new sound per
    20 ms packet. Packets are put back in order; a missing one is rebuilt from the next packet's
    error-correction data or concealed by the decoder. The jitter buffer sizes itself to the
    connection: 70 ms at least, 500 ms at most. It grows by waiting and starts each new run of
    talking at the full buffer; the read rate is never moved by more than 0.2 %.
  - The server relays voice the moment it arrives instead of at the next tick, and both ends send
    it at once instead of at LiteNetLib's next 15 ms update. On the loopback the median delay from
    sender to listener went from 19.5 ms to 2–3 ms.
  - Measured on a live server with two clients: 150 of 150 packets, in order, none lost; each
    harmonic of the test voice within 1 dB of what was sent; no buffer underruns.
  - The wire contract changed: the Windows build and the VPS server must be updated together.
  - Unheard.

- Your own voice in the room you are in (Cody: "I want to hear myself in the room I'm actually in").
  While the microphone is open (V), what it hears goes straight into your room, not round the
  server: up to eight surfaces answer it, each from its own direction after its own path (found as
  your footsteps' echoes are, from your mouth to your ears), and the room's reverberation is fed
  from you. Your voice itself is never played. Its level is your voice's: your usual talking level
  on the microphone is taken as normal conversation, so a shout fills the room more. A surface
  more than about ten metres of path away answers at its true time; nearer ones as soon as the
  microphone's own 60 ms allows. V off now has its own cue. (`OwnVoiceRing`, `OwnVoiceTap`,
  `ClientAudioSystem.UpdateOwnVoice`; unheard.)

- Both clients: **Create account** is on the main menu. It opens a blank form for the preferred server
  with Create account first (it never uses the saved account there); a new account is saved as its own
  entry for that server, and the preferred one stays as it was. A refused account or login now drops
  the connection: it stayed up, and quitting announced "Disconnected from the server". The Create
  Account form has only Create account and Cancel, says the 8-character password rule, and on a
  refusal puts the cursor on the status line (on Username, Orca read the field over the reason). **Open log folder** moved from the main menu
  into Settings (Cody: "viewing the log should be an option in the settings dialog").

- Patio and automatic sliding doors are physical models in the game (`OpenFPS.Common/SlidingDoor.cs`,
  lab `--sliding-door`), round 2, the one Cody chose ("much better"; round 3 was too gritty and thin).
  - Patio: four 1-1/4 in nylon wheels on a sill rail riding its roughness, their flats and grit; pile
    drag; the hook latch; the stile meeting the jamb and the leaf arriving through it; the handle
    knocking in its play; the hand holding the leaf home while the latch is thrown.
  - Automatic: polyurethane carriage wheels in a header, a brushed motor and two-start worm to a
    toothed belt with play at its clamp, an S-curve controller at 0.7 m/s open and 0.3 m/s shut.
  - The server sends each run as it starts (`motor-start`, patio `latch-retract` and closing
    `rollers`), and moves an automatic leaf in its controller's own time for its width.
- The client prewarmed the push-bar door through the knob door's renderer, which gave sixteen samples
  of silence: prewarmed push-bar doors were silent. Each key now goes to its own model.
- `inbox/doors-approved-2026-10-03/`: every approved door side by side, dry.

- Doors rebuilt after Cody's round-3 verdict ("too quiet ... abbreviated ... too tonal and
  synthetic ... the door and the latch are too close together ... push bar is usually hollow") and
  a research round (reports/Realistic door sound synthesis.md, notes in research_notes/).
  - Acceptance checks against the recordings, before anything is played to Cody: spectral flatness
    of the hit, latch events ahead of it, a settle train after it, ring length, level.
  - Dense fields (`DoorPhysics.DenseField`): a thin panel's modes at the density its geometry
    gives (a mode every 1.7 Hz for 1.2 mm steel), stood in for by effective modes 40 Hz apart that
    carry the energy of the modes they stand for, radiating by Maidanik's efficiency, with loss by
    material (thin panel, sandwich, wood). Fed through `Port`s (a patch of panel on its backing,
    passing energy in through the panel's point impedance), so a field never takes more than the
    blow gives: fed one way, a thin case had radiated more than the pad that struck it.
  - Acceleration noise for small hard parts (bolt, strike, latch body, pad, drive bar, knobs).
  - Knob door: the hand closes at a real speed at the strike (gentle 0.08, normal 0.22, hard 0.4
    m/s, slam thrown at 1.2), guided in to the latch, so the bevel's touch comes 50-150 ms before
    the stop. The knobs rock in their play (the jiggle). The strike plate's give feeds back into the
    bevel contact (re-strikes). The bevel scrapes on the lip's worn track. The game picks gentle,
    normal or hard for each close and sends it when the leaf arrives.
  - Push bar: the device is a hollow box (aluminium case and pad as dense fields, the air inside at
    its length and cross modes), a drive bar with its own stops behind the pad, a 3/4 in latch, a
    stroke of about 50 ms, the bar let go a third of a second after the bolt clears. The closer
    brings the door in at its latch-zone speed (0.07-0.6 m/s by character), so a well-set closer
    scrapes the bevel for half a second before the latch drops. In the game: the steel door sends
    `pushbardoor:open|close`; the client pre-renders its four characters.
  - Levels: one calibration for the door model (14 dB) puts it on the measured ranges: knob normal
    close 77.5 dB at a metre, gentle 63, hard 94, opening 68; push bar opening 88-92, closer close
    67-100 by character.
  - Still failing the checks dry: knob normal and hard closes, and three of the push bar's closes,
    are less noise-like than the recordings above 4 kHz.

- Knob doors are a physical model (branch knob-door, `OpenFPS.Common/KnobDoor.cs`). Cody,
  2026-10-03, after round 2: "I'd go with these sounds for these types of doors for now", with
  the opening loud enough to hear down a corridor of flats.
  - What is simulated: the leaf as a plate on its hinges (bending modes and their radiation from
    its build: hollow core or solid wood); three hinges whose pins stick and slip when dry; a sprung
    bevelled latch, the strike plate and its keeper; the stop moulding, struck at five points of a
    leaf that is not flat; the stud and plasterboard of the frame; the knob on its cam and rose. A
    hand turns the knob, pulls (12 N), swings the door and lets go.
  - Round 1 faults Cody heard and what they were: the opening "like a clinking wine glass" was the
    knob modelled as an open brass cylinder (a knob is a closed ball on a base disc; it rings near
    10 kHz, briefly); "plastic" was leaf and frame losses twice wood's. The slam still sounds small;
    a solid door slams bigger.
  - In the game: the server sends `knobdoor:open|close:...` for knob (Hinged) doors, the opening on
    the latch letting go and the whole close as the leaf starts back, so the frame is met when the
    leaf arrives. A door's id picks one of four characters; one in four has worn hinges. The client
    renders each in a few seconds of a core, so it renders the city's door sizes (0.9, 1.1, 1.4 m)
    at start, four at a time, before anyone opens one.
  - Levels: opening 71 dB and closing 104 dB at a metre are declared. That is the model's own
    A-weighted level less 12 dB (`LevelCalibrationDb`), because it radiates about 2.5 % of the
    leaf's energy where real impacts manage a tenth of that. `KnobDoorTests` renders and checks them.
  - Lab: `--knob-door [only=] [stems=DIR] [pins]`. Listening sets: inbox/knob-door-2026-10-03 and
    -round2.
  - Not heard in the game yet. A door closed from part open, or of another size, renders when first
    heard and so is silent that first time.
- Client fixes, so the Linux and Windows clients do the same things (branch client-parity).
  Connecting, logging in, creating an account, reconnecting, the game menu and logging out moved
  out of the two heads into the shared session (`ClientGameSession.Connection.cs`); each head now
  only shows the windows it is asked for.
  - No spoken prefixes: F says the direction, H the percent, Z the area. The server's lines (message
    of the day, arrived and left) have no "Server:" in front; their sound marks them. Command
    replies lost "Reverb:", "Levels:", "Echoes:", "Cabin:", "Beacons:", "Valve flow:" and "On your
    back:". The "Interaction '...' received." placeholder is gone; out of reach says "Too far away."
  - A dropped connection is said, every sound in the world stops, and the client logs back in
    every 3 seconds with a quiet tick. It says "Reconnected" and loads the map again, or after a
    minute says it could not and goes back to the main menu. A rejected login while reconnecting
    (a new build on the server) goes back at once.
  - Escape opens the game menu: Keep playing, Main menu, Quit, with Keep playing focused. Main menu
    and Quit send a logout, which the server now handles (it disconnects the peer at once instead
    of at the timeout), and fade the world out over half a second. Closing the window also tells
    the server.
  - Loading: a soft note at each tenth of the map load, rising an octave. The world fades in over a
    second at arrival; interface sounds are not faded (they have their own FMOD group). The GTK
    loading window has a progress bar like the Windows one.
  - The server sends entity definitions 256 to a message (`EntityDefinitionBatch`) instead of one
    each. The city loads in 1.7 s over the loopback.
  - The GTK client has Create account and Open log folder, as the Windows client does.
  - Shift+R draws the first thing on your back. The key help in both game windows is one shared
    text.
  - Linux voice chat: the GTK client records through FMOD on the microphone chosen in Settings and
    sends the same 48 kHz Opus packets as Windows. `--mic` in the lab checks the device opens.
  - OpenFPS.Common changed (a new message), so the build hash changed: the Windows zip and the VPS
    server both need updating, and the server must be restarted.

- Nothing that is not a number gets into the mix (branch early-tail). Cody, in Marlow flat 00B
  through its door: "a pop ... and the audio just cut out". From that moment the master's loudness
  meter read NaN: one NaN had reached the master limiter, which then holds it for good.
  - Not reproduced. The lab walked the same path over the city with the door opening, through
    the whole mixer (`--nan-mix`), and traced from the walk, inside the door leaf and on its faces
    (`--nan-walk`, `inside`). Every trace, every late-field answer and every built tail was finite.
    So were degenerate traces (empty, all zero, shorter than the tail). The early-tail code
    (`EarlyCopies`, the start at the first reflection, the 192-sample wait) produced none.
  - Found: Steam Audio's binaural effect puts out NaN for a zero, a 1e-20 or a NaN direction,
    and keeps it in its state (`--early-tail hrtf`). Every binaural call now takes its direction
    through `Phonon.SafeDirection`.
  - Found: the averaged tail (`SmoothTail`) is recursive. A trace with one NaN would have stayed in
    it until the next fresh start, and every tail built from it would be NaN. Such a trace is now
    left out. Late-field answers that are not finite are ignored; a NaN ratio used to pass the
    `<= 0` test and become the send.
  - Every custom DSP that writes into the mix now checks its block (`NonFinite`). A block with NaN
    or infinity becomes silence, the unit forgets its state where it can, and the log names it once:
    `[NONFINITE] <unit> <sound>, region <id>`. The units: the traced reverb stage (its input too), a
    voice's binaural stage (and what feeds it), engine voices, taps and echoes, machine, synth and
    granular voices, the ambisonic bed, the traced echoes, and the master's boundary stage, which
    also zeroes a bad block of the whole mix before the limiter. So the limiter never sees one and
    the game comes back on the next good block. No allocation or lock on the mixer thread.
  - Main has all of this except the early-tail commit, so main could do it too.

- The room answers from its first reflection (branch early-tail, unheard). Cody: "a delay between
  when I clap and when I hear the reflections". The traced response started at 50 ms, faded in to
  100. Before that there were only the placed copies: a clap in flat 01F had them at 6-26 ms and
  50 ms and next to nothing between (2 ms steps down to -54 dB at 46 ms with a click). Three changes:
  - The traced response now starts where the nearest surface answers (the ceiling, 5.9 ms in the
    flat). The copies' energy is taken out of it, band by band, from the frames the trace put it in
    (`EarlyCopies`). Steam Audio's response has no peaks to cut: it is noise in 10 ms bins
    (`--early-tail`). Copies plus what is left is what the trace had.
  - The copies a room places are worked out in one place (`WorldAudioPlayer.PlanRoomEchoes`), for
    the clap and for the trace.
  - The reverb bus was 4.4 ms early. Steam Audio's binaural effect delays a sound 289 samples at
    the voices' 1,024 and 97 at the traced stage's 256. The stage's input now waits the difference
    (192 samples). A click 30 ms into the response landed 25.5 ms after the dry click; now 30.0.
  - `--clap-room` now plays the copies, the washes and the clap's floor bounce as the game does, and
    prints the energy in 2 ms steps, C50, C80 and D50. `early=old` gives the old response,
    `copies=0` leaves the copies out, `probe=MS` measures the bus's timing.
  - Flat 01F, click, 8 claps: the deepest 2 ms step between the first reflection and 80 ms was
    -54.3 dB (46-48 ms); now -40.6 dB (20-22 ms). The level from 100 ms on is the same within 1 dB.
    50-300 ms is 2-3 dB up: the old fade took the room's own energy out of 50-100 ms. EDT from 50 ms
    is shorter (click, 2 kHz: 1.10 to 0.83 s): the fade made the decay start late. T20 within
    0.07 s. IACC 300-900 ms unchanged.
  - Not yet: own footsteps get copies but no washes, so the trace gives up a little more than their
    copies carry. Speech and steady sounds get no copies at all, so they lose that share of the
    first 20 ms.

- Paths that popped for a third of a second (branch path-pops, unheard). The [POP] lines from the
  Main Street pavement were cars 150-300 m away going from -80 dB to -20 in the mid band and back.
  New lab `--pop-hunt ear=x,y,z`: 40 cars drive the city's streets, asked about at the game's
  cadence through the real worker, and every answer watched as `[POP]` watches a voice (mid and
  high band). Three causes, each fixed:
  - The barrier search believed a route over or round a box only if it touched nothing else. Over
    the park's 1.1 m wall is a few millimetres, but each pier on the wall, and each storey of a
    building, threw the route out, and the answer fell to what comes through every wall on the line
    (-61 to -100). Now a route that runs into another box bends round it too (up to 2 boxes), and the
    way over the top of everything is always tried: the string pulled tight over every box in the
    vertical plane, as ISO 9613-2 and CNOSSOS-EU draw it. It does not exist from under a roof. A route
    round a door leaf is not bent on (that is the openings' job): it found the 5 cm gap over Selby
    House's shut glass door. A blocked line that only grazes is 5 dB (Maekawa), not 0.
  - A full source pool sent the same sources to the hand-rolled tracer every tick, for good: with 80
    asked about and 64 places, the last 16 in line never got one. That model put a car at -15 where
    the simulator said -63. Now whoever was refused goes first next tick, and keeps its last answer.
  - An engine that won a voice with no worker answer yet started unoccluded, at full level, and was
    pulled down a fifth of a second later. [POP] never saw it (it skips a voice's first half second).
    It now starts on the answer for a source near it, or the one-shots' path.
  - Main Street pavement, 40 s: 58 mid-band excursions before, 0 after. With 30 more sources on the
    pool, 60 s: 21 before (up to 73 dB), 2 after (up to 19 dB: a pier on a wall, where the string
    goes over the pier). Selby stairwell 28 to 7, Marlow corridor 7 to 5; the ones left peak at -49
    to -62 dB, high band below -80 (see todo).
  - Cars behind buildings are louder now: over the roofs at Maekawa's 24 dB ceiling plus spreading,
    where they were 60-100 dB down through every wall.
  - Route queries cost more where legs are blocked: 630-950 us each in the stairwell and the
    corridor, was 250-470. The 4 ms route budget per tick still holds.

- The late tail no longer rings (branch tail-ring, unheard). At the ear, 400-900 ms, with
  `--tail-steady`: 10.4-10.7 % of bins 10 dB over their local median and a flatness of 0.18 in the
  stairwell, the flat and the corridor; now 0.08-0.12 % and 0.52-0.55 (noise: 0.1 % and 0.56). The
  late part was one noise spread over twenty directions by velvet filters, then a velvet filter per
  ear: three random spectra multiplied. Now each direction has its own noise under the averaged
  energy (`DiffuseLate`), straight through its head response. No velvet and no ear velvet.
  - Cost. The late part starts at 250 ms, so it is convolved in 4,096-sample blocks; each block's
    answer is worked out over the next block's mixer pieces and waits in a ring. The noise is made
    once (25 MB). Each trace gives only the envelope: per block, the amplitude at its start and end
    per frequency bin. `--tail-cost` (Release, one thread): 229 us a piece, the old way 242 us.
    The shared FFT is twice as fast (each stage's twiddles in a row, eight at a time).
  - Level. The old late part was 4-6 dB low from 125 to 500 Hz at the ears (`--tail-iacc`): its
    120 Hz split and its 400 Hz ear split each added their halves out of phase, and the velvet's own
    low end. The field is within 0.8 dB of flat (the head's own response). So the late tail is
    fuller below 500 Hz. Clap in the flat: levels the same to 0.1 dB; T20 +15 % at 125 Hz, +10 % at
    500 Hz, the rest within 6 %.
  - No split at 120 Hz for the room you are in: the head makes the low end alike at the two ears
    (0.91 at 125 Hz), not identical.
  - New lab: `--tail-cost`; `--tail-steady late=velvet` and `--clap-room late=velvet` for the A/B;
    `--tail-iacc` prints level and IACC per octave for both ways; `--clap-room` prints the late
    part's IACC.

## 2026-10-02

- Door types (Cody's list): a knob or lever, a steel push-bar door with a closer, a keyed glass
  front door (bar inside, key outside, closer), a pulled glass door with a closer, an automatic
  sliding door, a patio slider and a lift's doors. The kind is data on the prefab (`DoorKind`,
  `Slides`, `Powered`, `SensorMetres`, `CloseAfterSeconds`, `CloseSeconds`, `KeyedSide`) and on
  `DoorComponent` (fields appended; restart the server).
  - Sliding leaves move along their own width; the opening follows, and the routes see the leaf
    where it is (a shut slider blocks like a shut door).
  - Closers shut 3 s after the doorway is clear, slowly and then at latch speed, and never on
    anyone in the doorway. Automatic doors open for anyone within 2.5 m, either side, close 2 s
    after, and reverse for anyone in the doorway. Parked drivers leave both to themselves.
  - Each kind sends its mechanical events as `door:KIND:EVENT`, for now with the existing door
    sounds or none. Every key is in docs/DOOR_TYPES_EVENTS.md. Synthesis follows.
  - The city: knobs on the flats and house fronts (397), a keyed glass front door on each tower
    (5), two pairs of automatic leaves at the terminal's apron entrances (4), a patio door onto
    each back garden (64), push bars on the hangar and terminal service doors (2).
  - Closing a door by E, and a parked driver checking for a player, measured to the doorway in
    the building's own frame; both used to compare a world position with a building-local one.
- The room's tail holds still while you do (unheard). The listener's trace is redone every 250 ms;
  its omnidirectional channel is the same each time, but its directions are a Monte Carlo estimate
  and the directional part (50-350 ms) was re-split every trace. At the ears a steady hum's
  harmonics swung 2.4-3.9 dB from one 54 ms window to the next above 500 Hz (a held response: 0).
  Now the tail is measured as energy per octave and per 5.8 ms frame, and its directions per
  direction over six time cells and two band groups; these are averaged over traces (a quarter per
  trace standing still, more past half a metre, a fresh start past a metre, in a new region, or 6 dB
  off); and the tail is played through fixed noise per band and per direction under that energy
  (`SmoothTail`). Below 355 Hz the directional part comes evenly from all twenty directions.
  - Stairwell, hum swing per window, raw to smooth: 1.3/2.9/3.9 dB to 0.4/1.0/1.0 (100-500 Hz,
    0.5-1.5 kHz, 1.5-4 kHz). Flat 01F: 0.8/2.9/3.6 to 0.4/0.7/0.9. The ear moved up to 30 cm at random
    each trace: 6.0/5.3/5.3 to 0.9/1.2/1.7. Steady noise level and left-right spread: as a held response.
  - `--clap-room`, raw to smooth: level 50-300 ms the same (within 0.2 dB); T20 within 7 % at every
    octave; EDT within 9 % from 250 Hz up, 18 % longer at 125 Hz; IACC per band within 0.06.
  - Costs 52-59 ms per trace on the tracer thread (the first 0.7 s, making the noise), 14 MB.
  - `--tail-steady [room=stair|flat|corridor] [jitter=CM]` measures all of this, raw against smooth.
    `--clap-room tail=raw` plays the old tail for the A/B.
- The metallic ring is not in the trace (raw or smooth, the tail's spectrum is noise: 0.05 % of bins
  10 dB over their neighbours). It is in the late renderer: at the ear, 400-900 ms, 11 % of bins
  stand 10 dB over (21 dB at the 99.9th percentile), where the directional part, 60-240 ms, has
  0.1 %. See todo, acoustics.
- The ear overloads: a sound louder at the ear than the output can play makes every other voice
  give way by the excess (`Loudness.OverloadDb`), held 50 ms and recovering over up to a second. The
  shot, its echoes and the reverb are left alone. Measured with `--clap-room sound=glock dist=N bed`:
  16 dB at 0.5 m, 9 at 10 m, 5 at 30 m, 2 at 100 m. Logged as `[OVERLOAD]`.
- Gunshots refitted to the NIJ recordings: a band-passed gas outflow (critically damped it is the
  Friedlander pulse), the lab's positive phases, energy normalisation, and a 9 % speed error gone
  (rendered at 44.1 kHz, played at 48). Band error against each gun's own takes: Glock 8.1 to 1.6
  dB, .45 6.7 to 1.9, AR-15 6.6 to 1.4, AK 4.4 to 1.9. A .357 revolver (`revolver357`, 164 dB, a
  cylinder-gap blast 0.46 ms ahead). An unknown cartridge warns once. Renders in
  inbox/gunfire-2026-10-02/.
- Beacons: a door's hangs on its face toward you at face height and rings the room you are in; 4 dB
  louder by default; `/beacons louder` and `quieter`, 2 dB a step, saved.
- Parking: a door found open is left open, none is shut with a player within 2 m, and a rider gets
  off a motorbike without car-door sounds. A rider had shut Brandt Court's front door on Cody.
- The car starter, rebuilt over six rounds of renders (round 5 approved: "much much better"):
  - It is a machine, not a tone: the motor has its own inertia and drives the crank through a
    one-way clutch, which lets go as the crank springs off each compression and clacks picking it
    up, and overruns when the engine catches. Nothing climbs in pitch at the end.
  - Brush and gear noise, pink from 250 Hz to 6 kHz, swelling with load; the ring-gear mesh and an
    11-slot armature whine stand 8-15 dB over it, as in six recorded starts (Freesound, kept in
    inbox/starter-2026-10-02/round4/real/). The noise is 5 dB under that, at Cody's ask.
  - Cranking speed 200 rpm by default (was 250, and the engines actually ran at 500); the key is
    let go at 1.5 times cranking speed, where an engine computer cuts the starter.
  - From the kerb it comes out from under the car, not through the engine bay; from the seat it
    comes through the mounts and floor, low-passed at 150 Hz. Louder with displacement.
  - Mowers fire on their first revolution (a magneto) and crank at 600 rpm (pull cord) and 300.
- The street washes in through an open door:
  - A voice rings its own room from before the walls: the send comes off the input end of its
    chain at the fader's level, not after the route's EQ.
  - Another place's reverb is set by `OpeningRoutes.FieldAt`: each opening radiates its share of
    the field, straight or by the routes, plus what comes in builds the listener's own room's field.
    It replaces a one-opening rule that gave a corridor two openings from the street nothing.
  - Indoors, the street's reverb is traced from 2 m outside the opening it comes in by.
- One speed of sound (the temperature's) for Doppler, echoes, the ground reflection and flight
  time. The wind no longer rides on the listener's velocity and bends every pitch.
- Driving aid tones and lane ticks play in the head: panned by direction, with no HRTF, distance,
  room, reverb or echo.
- The supersonic crack placeholder and the synthesised action clicks were removed; docs/GUNFIRE.md
  says how the crack is to be built.
- Openings come from the geometry (docs/RESEARCH_2026-10-02.md, "Doors and open sides"):
  - Every gap in a room's walls is an opening, as big as the gap and placed in it
    (`FaceOpenings`): open sides, tunnel mouths, doorways with no door. A door is the same opening
    with its leaf in it. Region boxes drawn a little off their walls no longer leave strips of
    "gap" round a room.
  - One opening per gap, not one per pair of rooms. A room with a door and an open side to the
    street has both; two doorways between two rooms are two openings.
  - A composite's uncovered sides and roof are open, not walls, and become openings the same way,
    including for a building put down after the map loaded. The floor is never open.
  - An opening's depth no longer counts a wall that runs through it (a tunnel's side wall made its
    end 50 m deep).
  - City: 524 openings and 14 that disagreed with the geometry before; 679 and none now. Three
    were map faults, now fixed in city.json and gen_city.py: the terminal's road-side steel door and
    the hangar's back door had no hole cut in their walls, and the terminal's north door was linked
    to the middle concourse.
- Server security, written up in docs/SERVER_SECURITY.md:
  - `/where` is for Dev and Admin only. `/profile` shows role, real name (`/realname`), online,
    away (`/afk`) or idle, and the map; never coordinates, direction or distance.
  - New Admin commands: `/sessions`, `/user`, `/throttled`, `/unlock`, `/setrole`.
  - Logins: the rate limit's refill is pinned by a test; IPv6 counts by /64; 10 wrong passwords lock
    a name for 15 minutes; bcrypt runs off the game loop at cost 12; an unknown name costs a bcrypt
    check like a known one; one session per account (a new login closes the old one); a second
    login on one connection is refused.
  - New accounts: 3 to 20 plain characters, reserved names, passwords 8 characters to 72 bytes, and
    3 accounts per address then one every 20 minutes.
  - Connections: nothing but a login is accepted before login; per-address and total connection
    caps on both ports; 2 minutes to log in; 16 KB message limit; MUD lines bounded as they are read
    and written through a queue, so a telnet client that stops reading cannot stall the server.
  - Voice is relayed as from the sender's own body; map data only for the map you are on.
  - `openfps.db` gains seven columns (created, last login and address, failed logins, last failure
    and address, real name). An older database is upgraded in place on first start, after a copy
    is made beside it.
- `StaffGateTests` runs every gated command as a Player and checks nothing changes.
- The client hides "Where is" from players.
- Bugs found by the 2026-10-01 mutation run (docs/MUTATION_2026-10-01.md), each with a test:
  - `/draw` of a name you don't carry took entity 0 out of the map. It is now refused.
  - Disconnecting now puts down what you carry and gets you out of your seat. Before, the items were
    held by a body that no longer existed.
  - "Have a good day." is no longer said at night.
  - Every phone call ends with a goodbye; 11 of 71 calls used to stop mid-call.
  - A level crossing reopens only when the back of the train is clear, not the front.
  - Train sources ride at their own height on a sloping rail.
  - A train leaves a line's only platform, and stops first at the platform ahead of it.
  - Movement input that is not a number is ignored.
- Traffic: `TrafficRuleTests` pins each rule of the road with a scene of its own (walkers at the
  kerb, a car standing in a junction, priority, the car from the right, long vehicles, the deadlock
  breaker). Two faults it found are fixed:
  - a driver giving way reached the line at up to 10.9 m/s instead of its looking speed;
  - the deadlock breaker let every waiting car go at once, and they met in the middle.
- Walkers were driven through at crossings. Three faults, each fixed with a scene test:
  - a car that had started stopping for walkers gave up when it overran its mark;
  - a car stopped for the first crossing in its list, not the nearest;
  - a walker timed a vehicle by its middle, so stepped out in front of a bus nosing up to the strip.
- Map data with a NaN position, or two lanes a hair off parallel, is reported instead of looping
  forever or allocating gigabytes.
- Old code out: the JSON user store, the unused AI state machine, the map publish stub, beacon data
  in every entity state, `PlayerJoined` and `CollisionEvent` messages, four unused components, about
  400 lines of uncalled methods, and the BepuPhysics package.
- More old code out (about 8,000 lines with the docs):
  - the weapons runtime (`WeaponMechanics`, `ShotResolver`), the recorded-blast path
    (`CompositeBlast`, `RecordedBlend`, `FiringTakeIndex`) and the weapon fields only they read
    (magazines, handling times, damage, sound folders). The game fires `WeaponSynth.MuzzleBlast`.
  - `PoliceSirenGenerator` (the siren is `SirenSpec`; its wav stays).
  - the tail A/B switches `OPENFPS_TAIL=full`, `OPENFPS_TAIL_SDM`, `OPENFPS_TAIL_PARAMETRIC`,
    `OPENFPS_TAIL_AMBISONIC` and `OPENFPS_DIFFUSE_TAIL`, with the parametric tail and the ambisonic
    diffuse tail they selected. The default tail is unchanged.
  - `SpatialEmitter.EnableReverb`, which nothing read. Direct sounds send to the reverb and
    reflections do not, as before.
  - `WorldStateUpdate.Season` and `RegionComponent.Environment` (and the prefab field `EnvType`),
    which nothing read.
  - lab spikes and flags: the Steam Audio migration spikes, `BattleSpike`, `GunshotSpike`,
    `AmbientBedSpike`, `EarTest`, `BoundarySpike`, `StreetSceneSpike`, `GripSpike`, and 39 flags in
    all. `AudioLab --help` lists every instrument left. The lab finds the repository one way
    (`LabPaths`).
  - tools: `sabotage-rooms.py`, the footstep synthesis scripts, the first car door fit.
  - docs: STEAM_AUDIO_MIGRATION, CROSS_PLATFORM_PLAN, ROADMAP, NEXT_CLEANSING_PASS, NEXT_THE_CITY,
    VOICES_MACHINES_AND_THE_CITY, NEXT_AFTER_THE_TAIL.
- Both client heads log why they stopped through one helper (`ProcessLifeLog`).
- Dated comments in `ClientGameSession`, `WorldAudioPlayer` and `AsyncAcousticWorker` now say what
  the code does.
- `OpenFPS.Common` changed: the Windows client needs a new build, and the server needs a restart.

## 2026-10-01

- The where-am-I key names a doorway from the zones either side of it ("doorway between <A> and
  <B>"); a zone stops at its walls, so a doorway was in none and was called "Under Shelter". The client
  log records every spoken line ([SAY]) and every zone change ([ZONE]).
- Steam Audio's pathing bake is off: nothing read its answer and it cost a core at every map load.
- Sound comes into a building through its openings. Doorways, open faces and the outdoors are a graph
  (`OpeningRoutes.cs`), each opening sized from the walls round it, with whatever stands in it: a shut
  door passes what its leaf's construction passes, an open one passes everything. A route is the few
  shortest ways through the openings, and what comes along it is the bend at each opening
  (Fresnel-Kirchhoff) plus each room's own sound passed on to the next opening (the building
  acoustics room equation, from the room's surveyed surfaces). Cars, one-off sounds, speech,
  footsteps, birds and beacons all use it, and it competes band by band with what comes through the
  walls; the sound is heard from the doorway when the route wins. In Selby House's ground floor
  corridor, a car 13 m from the front door: front door shut -28/-61/-70 dB (low/mid/high), was
  -52/-89/-100 and did not change when the door opened; front door open -13/-10/-9, heard from the
  stairwell doorway. Only the rooms between count their own sound here: the source's room and yours
  are the reverb's, as before.
- The old portal path is gone. It gave anything with a portal route a flat level in every band, and
  the tracer skipped any wall hit within a doorway's width of a portal: a horn 280 m east of Selby
  House came into the corridor at -1/-3/-6 dB, now -58/-100/-100 through the walls. A horn or siren on
  a car that had not been asked about yet played at full level; it now starts on the one-off path.
- Doors send where their doorway is (the leaf's pose when shut). Rebuild client and server together
  and restart the server: the portal on the wire has new fields.
- `--path-probe` loads the map the way the client gets it and prints the routes and the openings
  near the ear. 14 of the city's 524 openings disagree with the walls (listed when the client loads
  the map): two airport doors with no wall within half a metre of them, a terminal door whose far
  side is another concourse rather than the outdoors, and tunnel and road open faces whose sides are
  not the places they name.

- Traffic stopped skidding at every junction. On their own tyres the cars were taking bends at
  0.46-0.6 g and braking into them at full service brake while the cornering built up, which put the
  front tyres at 0.8-0.95 of their grip: audible squeal in 4 % of the city's driving, against none
  before. Drivers now take a bend at the side friction ordinary drivers find comfortable (the AASHTO
  Green Book's low-speed figures: 0.38 g at 10 mph down to 0.17 g at 40 mph), finish their braking
  on the way in, and pull away out of it gently. Car following uses the ACC model, so creeping up a
  queue no longer stamps on the brakes. Squeal in ordinary driving is back to none; braking stays at
  1-3 m/s2. Server only.
- Each tyre squeals for itself, from its own slip, slip angle and load, and from its own end of the
  car (and louder on its own side for someone close by). A locked wheel dragged at speed is far louder
  than a tyre at its cornering limit; an ordinary stop is silent. Rolling noise is still one voice per
  axle. Client only: no wire change. Listening set in inbox/tyres-2026-10-01/.
- Vehicles stand on their wheels (stage 3 of docs/NEXT_BODIES_WHEELS_ROADS.md). Every preset declares
  its running gear from a real vehicle: tyre sizes, tracks, which wheels drive, steer and brake,
  weight split, centre of gravity height and the lock from its turning circle (`RunningGear.cs`, with
  sources). Each wheel's load moves with braking and cornering, and its force comes from the Magic
  Formula with load sensitivity and a friction circle.
- City traffic is steered along its lanes by a driver and moves under its tyres, instead of being
  placed on the line pointing along it. It takes a bend no faster than the bend really is and than
  keeps its tyres quiet, and pulls away out of a bend with what the cornering leaves. Racers on the
  speedway stay on their line as before.
- Your own car runs on the same wheels.
- Each wheel's load, slip, speed and surface go to the client. The tyre tone uses the tyre's real
  rolling radius (it assumed 0.337 m for everything), and the front and rear tyre voices squeal by
  how hard their own axle is working. Rebuild client and server together and restart the server: the
  entity state on the wire has a new field.

## 2026-09-30

- Mixer safety. A DSP callback with nothing to render writes silence instead of leaving the
  buffer's old contents to be mixed (the master-bus unit passes the mix through). No callback logs or
  allocates on the mixer thread. Pooled EQ, low-pass, synth and granular voices start from rest.
  Shutdown, clearing the reverb buses, changing maps and changing vehicles no longer free Steam
  Audio's native state while the mixer or a tracer may still read it.
- open-fps-patches 0008: a silent late tail (outdoors) is one empty partition, not 2 s of zeros
  convolved every block. All eight patches are in; the patch files were removed.
- Walls let through what their material, thickness and build let through, band by band. Every wall
  heavier than about 50 kg/m2 was a flat 55 dB filter, so a wall made a sound quieter without making
  it duller. Now: the mass law, the coincidence dip from each material's stiffness and thickness
  (Sharp), two-leaf walls with their air gap (stud partitions, glazing), and flanking per band
  (EN 12354-1). Each EQ band takes the figure for the frequencies it actually covers. A 35 cm brick
  wall is -40/-62/-87 dB (low/mid/high), was -55 flat; a stud partition -18/-41/-50, was -54/-55/-55.
- Speech and one-off sounds are occluded by Steam Audio like everything else. They used an older
  tracer that let 10-20 dB more through, made two walls quieter than one and let sound straight down
  through a floor. The tracer, still the fallback, uses the same wall model with no floor under it.
- Partitions are plasterboard on studs and glazing is two panes, as prefab data (`LeafMetres`,
  `StudSpacingMetres`). Lab: `--wall-tl`, and `--path-probe` prints each wall on the line.
- Arriving says "You're in <map>, at <zone>." in one line. The login no longer speaks "Preparing
  manifest". The city's footways are "<street> sidewalk", one name the whole length. "Under Shelter"
  (a roofed gap between two zones, such as a doorway) is no longer announced on its own.
- `ClientWorldState.Clear` takes only the map size.
- Cleansing pass:
  - Deleted: `PhysicsAcousticBridgeSystem` (never called), the unused `users.json` files, and the
    lab's `--sim-roomdbg`, `--echo-ab`, `--blast-compare` and `--blast-probe`.
  - Retired `OPENFPS_ROLLOFF` (the mixer always uses the inverse law Loudness is written for) and
    `OPENFPS_VALVE_K`. Both clients log every set switch from one list, `DiagnosticSwitches`.
  - `run-server.sh` checks and prints the port given with `--port`; `OPENFPS_PORT` is passed to the
    server.
  - Tests seed BirdLife (the sparrow test no longer fails now and then) and delete their
    `/tmp/openfps-test-config-<pid>` folder on exit.
  - Comments in the most-edited files state what the code does and why, without dates and quotes.
    readme and the manual checked against the code; the Windows client is described as it is.
- Sounds no longer freeze for up to a second at a time. Every scene rebuild for a door handed the new
  scene to the tracers while holding the lock the game loop and the mixer take every frame, and the
  late-field tracer holds its own for a whole run; both threads waited it out. Rebuilds are also no
  longer set off by walking: only a leaf near you that has moved since the scene was built counts.
- An open door lets in what is round its corner. The search for a way round an obstacle kept only the
  shortest way round each box, and for a storey-high wall that is over its top, into the slab above;
  the jamb beside it was never tried. Now every way round is tried, shortest first, and the first
  that is clear of the whole scene is taken, all its legs checked. In flat 01F with the door open, a
  walker in the corridor round the corner is -14/-22/-25 dB (low/mid/high); shut, it is the wall's -54.
- When the voice pool is full, a source keeps its last Steam Audio answer for up to a second instead of
  falling back to the hand-rolled tracer, which let highs through walls for a tick.
- `/tail` defaults to -6, by ear.
- `--path-probe ... open=R` measures each source with the doors near the ear shut, then swung open.

- The tail of the place you stand in is its traced late response. It was Steam Audio's parametric
  reverb, which takes three decay times from the trace and nothing else: 14-20 dB too loud in the
  tunnel, silent to 60 ms and then a plateau ("a mask over where the reflections are coming from",
  "an echo over top of the room"). The trace is read back after every run and its late part, faded in
  from 50 to 100 ms, is convolved directly.
- Each source raises its own late sound. The loudest sixteen in your place are traced from where
  they are: how much late sound each raises where you stand, and from which side. A car down the
  tunnel is quieter in the tail than a near one and its tail comes from its side; a room stays even
  all round. Sources not traced follow the place's own fitted law.
- The tail is different at the two ears, as a real diffuse field is: twenty directions through their
  own head responses, and each ear made independent above 400 Hz.
- The tail's first few hundred milliseconds come from the walls they came off (the Spatial
  Decomposition Method): each moment of the traced response plays from the direction it arrives from,
  fixed in the room, so it moves round your head as you turn. In flat 01F most of it comes from the
  ceiling. After about 0.3 s it is spread evenly. `OPENFPS_TAIL_SDM=0` goes back.
- Levels by ear with all of that in: `/tail -12`, `/copies -6` (zero is physical for both).
  `OPENFPS_TAIL_PARAMETRIC=1` plays the old reverb; `/reverb` reports the per-source traces.
- The tunnel's open ends are openings, and a room you walk out of keeps ringing at its own rate.
- Doors are geometry where they are. The sound scene was built once with every door shut, so an open
  door was still a wall; now it is rebuilt with each leaf where it is whenever a door within 50 m
  moves (in the background, about 120 ms on the city). The blanket muffle on outdoor sounds inside a
  closed room is gone: a shut door blocks by its own mass, an open one lets the outside in. Walls lose
  their full mass-law figure (they lost three quarters of it).
- Steam Audio's materials use its own bands (400 Hz, 2.5 kHz, 15 kHz), interpolated from the table's.
- The tail after 0.3 s comes from where the trace's own late sound arrives from: along a corridor,
  along the flat's long axis.

## 2026-09-29

- Reflections were measured at 0 dB before anything else was changed: a clap in flat 01F put its
  placed copies at -14 dB and its traced tail at -17 dB against the direct sound, at or under what room
  acoustics predicts. So -24 was not a level the rooms wanted, and three steps replace it.
  1. Three bugs. A copy's gain used L/d, which is wrong inside the source's reference distance, so
     loud sources' copies were 8-11 dB hot (now max(L,R)/max(d,R), EarlyReflections.PlacedCopyGain).
     Far sources' traced echoes traced the open ground as well as carrying their own ground bounce,
     a comb at about the direct level. The master-bus boundary copies sat outside the trim.
  2. Two levels. `/tail` for everything traced and `/copies` for everything placed as a copy;
     `/reflections` sets both. By ear after step 3: copies 0 dB, the physical level; the tail -24
     (at 0 it was a wash that masked every direction).
  3. Copies as reflections. A surface keeps sqrt(1 - absorption) of the pressure, not 1 - absorption,
     which took twice the decibels. A copy carries only the mirror share, sqrt(1 - scattering) per
     bounce; a first-order wall's scattered share is played as its wash beside it. A room gets its
     first order and at most four second-order copies; the rest is the tail. Your own steps get the
     mirror share and the order limit, not yet the wash.
  Leaving a room no longer cuts its ring off: its bus falls at the room's own measured decay rate.
- Diffraction is the same both ways round an obstacle and exact over thin walls (open-fps-patches 7,
  with a closed-form edge search: 20 us a call). Doorways and low walls lose less.
- The material table is the only source of material values; `materials.json` is gone (a copy is in
  `docs/retired/`).

- The Windows client is brought level with the GTK one. Main menu: Connect, Saved Servers,
  Settings (output and input device, interface sounds), Open log folder, Quit, on the same
  `client.json` format (`%APPDATA%\openfps`). Keys come from the game window instead of a global
  hook, are cleared on every focus change, and Alt on its own no longer opens the system menu.
  Speech goes through NVDA, checked per line, with SAPI when NVDA is not running; the menus speak
  control names only when no screen reader is running. The connect form has Create account. It
  ships `machines/*.json`, which it lacked, so vehicles have engines. Logs go to `logs\` beside
  the exe, and a hang writes a dump there. Compiled from Linux, not yet run on Windows.
- `publish-windows.sh` builds a self-contained Release zip, `publish-server.sh` a server tarball
  for a VPS (no accounts database in it). Both build under `~/.cache/openfps-publish`, not /tmp.
  See `docs/WINDOWS_AND_SERVER.md`.
- Client and server must be built from the same `OpenFPS.Common`. Its sources are hashed at build
  time (`WireContract.Hash`), the client sends the hash with its login, and the server refuses a
  mismatch and says so. An old server cannot say so: it drops the login.
- `OPENFPS_ADMIN_PASSWORD` sets the admin password on a new database and resets it on an existing
  one. The server warns at every start while it is still admin123.
- The cabin of the vehicle you ride in plays its traced response at its traced level again. The
  reflections trim had taken it 24 dB down, and a bus ride was muffled, with the doors and the
  street gone. `/cabin <dB>` sets it for judging by ear.
- Engines are heard to start. Firing waits for the engine computer to synchronise
  (`EngineProfile.RevolutionsBeforeFiring`: three revolutions for petrol, four for diesel), and the
  driver holds the key until it catches. Every preset cranked for 0.02-0.09 s before; now 0.34-0.53 s.
- A bus lets passengers off at its stops only. Stopped at a light or a junction the doors stay shut
  and you are told so. Anything with a door chime works this way; the driver can always get out.

- One rule for every place, and the room algorithm is gone. A one-off sound's first 80 ms are
  placed voices mirrored through the surfaces round it, indoors and out, for claps and shots and
  your own footsteps alike. The listener's traced stage plays only the late tail, everywhere, as a
  diffuse field; other rooms heard through their doorways and vehicle cabins keep their whole
  traced response. Facade echoes and street flutter beyond the window stay separate events
  outdoors; in a room the copies past the window are dense and are the tail. Nothing in the audio
  path decides by "indoors" any more except that last, physical distinction.
- `/reflections -24` is the one level for every reflected sound against the direct: placed copies,
  every traced tail, and the traced echoes of far sources. `/room` and `/echoes -N` set the same
  number. It was reached three times by ear on three mechanisms, in a carpeted flat, a concrete
  tunnel and a street, which is why it is one number and not a per-place one. Zero is the physical
  level, measured. `OPENFPS_REFLECTIONS_DB` starts it; `OPENFPS_TAIL=full` keeps the whole traced
  response outdoors for an A/B against the tail-only rule.
- Retired: `/reverb room`, `OPENFPS_REVERB`, the SFXREVERB tail (the unit stays as a dry
  passthrough the traced stage is inserted at), the Sabine and enclosure estimates behind it, the
  wet-level loop, the room-equation sends, the anisotropy steering of the listener's bus, the
  first-order three-tap footstep echoes, and the labs `--open-air-reverb`, `--tailcheck` and
  `--reverb-route`. The survey's return direction and mean free path are no longer sent to the mixer.

- The reflection search only looks at the boxes that can matter. Every footstep and clap in a room
  searched the whole city (5,220 solids) and tested every leg against all of it: 73-90 ms per
  footstep on the game thread in the flat, which is five frames. A path no longer than the window
  allows lies inside an ellipsoid round the source and the ear, so the search first keeps the boxes
  within that reach and tests legs against those alone: 3.7 ms in the flat, 0.5 on the street.
  `--room-echoes` prints the cost.

- `/room -6` trims the room you are in: its placed early reflections and its late tail together,
  in decibels against the traced level. Rooms only; outdoors and open shelters are unchanged.
  `OPENFPS_ROOM_DB` starts it. The default is -24, set by ear, the same figure as the traced echoes
  outdoors ("-24 dB is where it's at, just like outdoors... everything sounds great and accurate").
  The copy-to-direct arithmetic is within 1.6 dB of physics and the flat's tail within 3 dB of the
  room equation, so the level is not where the 24 dB lives. Both trimmed paths render coherent
  copies of the source from a point; the untrimmed outdoor tail, accepted at its physical level, is
  a dense diffuse response. Next: scatter the placed copies by their wall's scattering, then see how
  far the trim can come back.

- Your own footsteps have the room's reflections again. In traced mode the step's reflections
  returned early, from when the traced response carried the early part; once the room's stage was
  cut to its late tail (parametric, silent for 50 ms) a step got a direct sound, then a tail, and
  nothing from the walls between. Walking the flat was a wash with no reflections in it. Steps now
  get what a clap gets: mirrored through the walls to third order, the twelve loudest inside 80 ms,
  each from its own wall with that wall's colour. The step-echo pool is 48 voices.
- The listener's own reverb bus is no longer re-placed at a point. In traced mode it blended a
  mono copy of the whole bus at the survey's return direction, weighted by the survey's anisotropy,
  on top of a field that is already round the head: a second, one-point room. Room mode keeps it.
- The diffuse tail shares its bass between the ears below 120 Hz, not 300: a step on carpet is
  nearly all below 300 Hz, and a tail identical in both ears there sits in the head whatever the
  rest does. `--sa-encode` at 120 Hz: correlation 0.92 / 0.23 / 0.19 / 0.55 / 0.30 / 0.29 from
  150 Hz to 4.8 kHz, level per band within 5 dB of the tail's (+4.8 at 150-300).

- The room you are in is round you, not in your head. Its late tail (Steam Audio's parametric
  reverb) is one channel, and one channel decoded is the same signal in both ears: heard inside the
  head or straight ahead, and it stayed there when the head turned ("a consolidating of reverb in
  front of me"). The tail is now rendered as the diffuse field it is: eight copies through eight
  different all-pass chains, each encoded into the soundfield from a fixed direction in the world (the
  corners of a cube round the head) and decoded through the HRTF in the listener's frame, so each ear
  hears eight directions through eight head responses and the fine structure turns with the head.
  Below 300 Hz the tail goes to both ears as it is, which is what a diffuse field is on a head there.
  Measured (`--sa-encode`): interaural correlation 0.90 / 0.22 / 0.20 / 0.56 / 0.30 / 0.29 in the
  bands from 150 Hz to 4.8 kHz, where a head in a real diffuse field measures about 0.9, 0.5, 0.2
  and near 0; level per band within 3 dB of the tail's. `OPENFPS_DIFFUSE_TAIL=0` restores the
  one-channel tail.
- Two calibrations of Steam Audio's ambisonics, measured and taken out: its encoder writes W at
  1/sqrt(4 pi) of the input (measured at creation by running noise through an encoder), and its
  binaural decoder sums its virtual loudspeakers' head responses coherently for a signal that is
  the same in all of them, which is +10 dB below 300 Hz and +8 dB to 600 Hz. The old one-channel
  tail had that on it: every room's reverb carried ten decibels of extra bass, which is the boom.
- The traced stages' Steam Audio effects and buffers are released with their buses (they leaked).

- Steam Audio's world is now a true image of the game's. The scene, every trace's source and
  listener and the probe volume were handed over with the game's z, while the listener's frame for
  decoding was handed over with z the other way (Steam Audio's forward is -z). So every traced
  response was decoded facing the wrong way along z: the wall ahead of you answered from behind, and
  with you facing west the wall to the north landed in the left ear instead of the right. Measured
  by `--sa-frame` (a wall to the left, a wall ahead): X/W -0.49 before, +0.49 after; all four
  checks pass. Everything now goes through Phonon.World. Occlusion, transmission and pathing never
  cared which way was forward, which is why it was never noticed.
- In a room, the far walls answer a sound at arm's length. A copy's audibility was judged against
  the direct sound at its true distance, so for your own clap half a metre from your ear any wall
  past a twelve-metre round trip was dropped as inaudible. In Marlow flat 01F, 8.65 by 17.86 m,
  the end walls were never placed; between the side walls' answers (25 ms) and the omnidirectional
  tail (50 ms) there was a hole, then the tail arrived in the middle of the head at a level 3-8 dB
  over the window before it, and held: "like there's a hallway in front of me". Audibility is now
  judged against the direct sound as heard, never nearer than a metre; the gains are unchanged.
  The end wall ahead is placed at 36 ms and its second and third orders fill the window to 50 ms.
  The twelve loudest are voiced, not the first twelve in surface order.
- Somebody else's footsteps start with the wall between you already on them. A step was submitted
  with no occlusion, and the worker's answer for its pooled id came a tick or two later and eased
  in — after the step was over. Every footfall outside a flat played its attack through the brick.
  The step now takes the simulator's result for the nearest source it heard a moment ago, else the
  hand-rolled tracer, at submission, and reverberates in the room the foot is in.
- Read from the 02:53 capture in flat 01F, for the record: the direct clap is equal in both ears;
  the placed reflections (5-50 ms) swing 4-9 dB between the ears with heading; the tail (50-200 ms)
  is equal in both ears to 0.1 dB at every heading, with interaural correlation near 1 below
  300 Hz falling to 0.2-0.3 above 2 kHz, which is what a diffuse field measures. Its decay is about
  1.1 s. The flat is a bare 8.65 by 17.86 by 2.73 m room with plaster walls and ceiling and one
  sofa, and the trace's decay for it is 0.7-0.8 s. That length is the geometry's.

- Reflections are placed at their true level against their source. Every copy (echo, reflection,
  flutter) was handed to the loudness placement as a quieter sound of its own. The placement keeps
  45 % of a level difference, so a reflection 14 dB down came out 6 dB down. Every reflection in
  the game was 4-8 dB too loud against what it copies. Copies now take their source's placement
  and are scaled by what the surface and the longer path kept.
- The room's tail no longer sits on the left. The ear decorrelator's right-ear chain summed to 32
  samples more delay than the left's, so the tail reached the left ear 0.7 ms first on every sound.
  Both chains now sum to 260 samples.
- Walls stop sound by their weight. Transmission through an airtight wall now follows the mass
  law from its density and the box's own thickness, per band, up to 55 dB. Porous materials
  (fences, hedges, grass, crowds, carpet, acoustic tile) keep their table figures. Each face of a
  box carries half its loss, and Steam Audio now counts up to eight surfaces, so two walls in a row
  are both paid for.
- A route round a wall only counts if it is clear. The barrier search measures one box at a time,
  and when its route ran into another wall its level was kept anyway. Now what arrives is what the
  wall lets through, from the source's own bearing. For an hour Steam Audio's pathing eq stood in
  for the level: that is the colour of the bend, near 1.0 on a 150 m route, so sirens and walkers
  behind walls played at full level from straight below (the probe grid's route), fixed in front
  of the listener whichever way they turned.
- The tower flats' doors have a wall over them and leaves that lap their jambs. The doorway cut ran
  floor to ceiling, leaving a 65 cm slot over every shut door, and the 0.9 m leaf sat in a 1.0 m
  opening. A shut flat door now passes -23/-35/-41 dB, where it passed -7/-11/-19.
- `--path-probe ear=x,y,z src=x,y,z` shows what the occlusion worker hands the mixer.
  `OPENFPS_AUDIO_DEBUG=1` adds the raw visibility, transmission and route.

- A clap's early reflections play on time. They were queued while the clap played and sent a whole
  frame later: every reflection in the log was 20-50 ms late. One due 6-25 ms after the clap
  arrived 45-65 ms after it ("the clapping breaks up").
- A sound that can only get round a building by going 156 m out of its way pays for the extra
  distance. The barrier model's 24 dB ceiling left that route at -24 dB in every band, and it beat
  the wall. Walkers outside Marlow flat 01F now come through the brick at the wall's own figures,
  -24/-30/-36 dB, instead of a flat -24. That is still too loud for 35 cm of brick: wall
  transmission comes from a table per material and does not know how thick a wall is.

- A room is its walls first, then its tail. In the room you are in, a one-off sound's early
  reflections (first to third order, the first 80 ms) now play as their own voices. Each is
  mirrored off one wall and placed there through the HRTF, so they move as you turn. The traced
  stage for that room plays only Steam Audio's parametric tail, built from the decay times the
  trace measured, which starts about 50 ms in.
  The traced response on its own is nearly omnidirectional: in Marlow flat 01F its directional
  channels sit about 20 dB under the omni one. The capture showed the two ears 85-95 % alike after a
  clap ("the room sounds narrow... I turn my head and nothing seems to move").
  Other rooms and outdoors keep the full traced response. Sustained sounds (engines, speech) get
  the tail but not the placed reflections.
- Fixed: the distance scaling added earlier today also applied to sounds entering from outside.
  A lorry down the street was sent into the flat's reverb about 19 dB hot, the mix ran at -8 LUFS
  and clipped.

- A room's answer to a sound close to you is quieter, measured through the whole mixer with a new
  lab instrument (`--clap-room`, a clap in Marlow flat 01F). The room came back 1 dB over the clap
  where physics puts it about 10 dB under. There were three causes:
  - The traced reverb decoded through an HRTF made for 1024-sample blocks while running at 256.
    That made it about 3.5 dB hot and the wrong colour. It has its own HRTF now.
  - A sound in the room you are in was sent into that room twice, once as its room and once as
    yours. It is sent once now.
  - The trace is normalised to a source one metre off, and every sound was sent as if it stood
    there. In a closed room the send is now the arriving sound times its distance. Outdoors it is
    unchanged beyond a metre. The measured enclosure blends the two.
  A clap now has the room 4.6 dB under it at game levels and 6.6 dB under with the limiter out of the
  way.
- Footsteps outside a building no longer come through the wall on their attack. A new one-shot
  started on the old hand-rolled path's guess (for the pavement outside Marlow flat 01F, a route
  through the flat's door at -4 dB) and slid to Steam Audio's answer (-24 dB through brick) after
  the loudest part had played. It now starts from Steam Audio's answer for the nearest source it
  heard a moment ago.
- Rooms no longer sound like a stadium. The ear decorrelator added on 09-28 was itself a reverberator:
  six all-passes of up to 13 ms at a feedback of 0.6 turned every click into 100 ms of build-up
  peaking 20-45 ms late. It sat on top of every reflection the room handed back, flats, the
  stairwell and the street alike. Measured on 52 claps in a capture, the room's answer peaked 48 ms
  after the clap in a flat a few metres across. The delays are now 0.16-2.2 ms at 0.5: 90 % of a
  click comes back inside 9 ms, and the ears stay apart (0.14 interaural correlation).
- The airport terminal's acoustic ceiling was being heard as carpet. AcousticTile had the same
  resonance index as Carpet, and region faces are stored by index. It has its own now, and a test
  checks that no two materials share one.

## 2026-09-28

- A room is heard round you, not in the middle of your head. The traced reverb is rebuilt from an
  energy field, and in a diffuse room that is all omnidirectional, so it reached both ears as one
  signal: measured from a capture in 64 Alder Street, 0.8-0.99 interaural correlation in the tail
  where a real room is 0.1-0.5. Each ear now gets its own all-pass chain above 300 Hz (the bottom
  stays shared, as it is in a real room): 0.07 above 1 kHz, 0.87 below 150 Hz, level unchanged.
- The time between beacon soundings is yours: `/beacons every 3`, half a second to ten, saved.
- The airport terminal has a suspended acoustic ceiling (a new AcousticTile material): about 1.2 s
  of reverb through the middle and 2.4 s at the bottom, where the bare concrete rang for 7-10 s.
- Shift+E knocks on the nearest door: three knuckles on wood, built from shaped noise and fitted to a
  recording of real knocks (within about a decibel per octave).
- New beacon tones: soft sine notes, each kind its own shape. A door is two notes rising, an item one
  small ring, a vehicle a low note twice. Exits, stairs and waypoints have designs rendered for
  listening; the map places those beacons with their own sounds for now.
- docs/LISTENING_SPOTS.md: places on the city to check rooms and reflections, with their /tp.
- The sound no longer freezes in big rooms. The room tracer held its lock for the whole of a trace,
  and the game asked it where you were every frame, so every frame waited out the trace: in the
  airport terminal (a 9-second hall) every sound stood still for 680 ms at a time, the game loop ran
  at 8 Hz, footsteps and claps came late or not at all, and the reverb stepped. Where you are is now
  handed over without waiting, for the room tracer and the per-source echo tracer both.
- Jumping indoors no longer throws you through the wall. Collision only pushed sideways, so a head in
  a house's roof slab was pushed out of the roof's footprint through the nearest wall ("I can jump
  over the edge to get out but I can't jump back in"). A body in the air now meets a ceiling and
  stops rising; standing, a beam at head height is still a wall.
- Standing right outside a building is outside it. The zone lookup fell back to a half-metre grid
  that carries a room into the first half-metre past its wall, so against a house you were inside
  it: the walkers beside you in the room, everything else muffled through walls.
- Houses have their front doors on the street. Every house on the estate had its doorway in the
  garden-side wall and a door standing inside its solid front wall; the back door now has a doorway
  too.
- A room answers when a room would: the traced reverb is convolved in 256-sample pieces, and the
  convolution is one of its own blocks late, so a room's first reflection comes 5-8 ms after the
  sound instead of 20-23 (in a car cabin too). With the mixer's 1,024-sample block every room had
  been a separate space off to one side ("reflections centred not around me"). It is also
  second-order ambisonics now (it was first), so the answer comes from round you.
- Where two named zones overlap you are in the smaller one, whichever order the map lists them in,
  for the name Z says and for the room you hear alike.
- No sports bike on the city: the 600 supersport tried today did not sound like one and is gone,
  preset and all. The litre bike stays in the registry with a stock silencer and its own tyres.
- Turbocharged exhausts are heard: a turbine takes about 6 dB off the pulses evenly and scatters only
  the top, where it had been a 260 Hz low-pass passing a third, so every turbo diesel was rumble and
  turbo whine with the exhaust's bark gone before the pipe. The twin-turbo pickups' exhaust end is
  now 21-25 dB over their engine bays at a cruise, and brighter; every turbo vehicle is louder.
- Loud cars in traffic: four of the city's ordinary cars are now a sport compact, a turbo hatch, a
  V8 pickup on Flowmasters and a mild small-block muscle car (94-104 dB at a metre cruising, against
  the stock cars' 87-89). Measured, the other cars and the buses do not have the pickups' fault:
  their exhausts are balanced, and at city speeds a stock car's tyres are as loud as its pipe.
- A horn is heard from the car's front as it is now, not from where its exhaust was a few frames ago.
- Echoes get duller with each bounce: a surface's roughness takes more of the top than the middle,
  more off brick than glass, again at every surface in a chain.
- Back gardens on the north side of Birch Street no longer run over Central Street's pavement and
  road; with the smallest zone winning, 54 steps of that pavement had become "back garden".
- The sports bike sounds like a small engine: a stock silencer (119 dB at a metre flat out to 101,
  about what a stock litre bike makes) and the engine itself heard. A petrol engine's block now
  keeps getting louder above 6,000 rpm, as measured engines do (Anderton's 50 log N); at a bike's
  eleven thousand the engine is as loud as the pipe. Nothing changes at or below 6,000.
- The twin-turbo pickups have the bigger pipes approved by ear (five-inch Duramax, six-inch Cummins)
  and exit at the side ahead of the rear wheel, kerb side. Out of the rear bumper the truck's own
  body stood between the pipe and the pavement until it had passed.
- An echo of a shot, a clap or a slam is the crack itself, coming from the wall. Every echo went
  through a diffuser, and off steel, concrete or glass (the shortest delays) that rang: a
  "processed sounding" copy. The mirror share of a wall's return now plays the sound unchanged; the
  scattered share still comes from points across the face, smeared, which is what gives the echo
  the wall's size.
- T on foot claps your hands, heard by everyone near and answered by the walls. In the driver's seat
  T is still the key.
- Lab: `--ride <preset>` renders the game's vehicle voice through a stop-go ride to a WAV, with
  exhaust and mechanism knobs for trying variants; `--shot-echoes at=x,z [shot=x,z]` lists every echo
  a shot makes on a real map and what each came off.
- The traffic driver no longer lurches. Pulling away on a light throttle it held the clutch out while
  the engine revved free, then closed it in one step: a bike jumped ten km/h in a tenth of a second.
  The clutch is now let in over half a second whenever the engine and gear turn at different speeds,
  the pull-away throttle is rolled on and eases off if the vehicle is ahead of where it should be, the
  speed loop's integral no longer winds up during an overshoot, and slowing below what first gear does
  at idle puts the clutch in instead of letting the idle drive the vehicle on. The muscle car and the
  dirt bike had the same lurch, less often. `--shift-trace <preset>` in the lab prints gear, revs,
  clutch and throttle through a stop-go drive.
- The sports bike changes up in town. On a light throttle it changed up at 85 % of its 11,000 rpm
  torque peak, so it never left first below 90 km/h. It short-shifts at 5,000 now, changes down at
  3,000 rather than 5,000, and pulls away at 2,800 (`Gearbox.CruiseUpshiftRpm`, `Gearbox.LaunchRpm`).
- A car door that sounds like a car door. Fitted to a recording and approved by ear: the slam is four
  hits over 75 ms (first touch, the latch's two catches, a rebound), the cabin answering underneath,
  and the body settling; opening is the handle, the latch letting go and the check strap's detent a
  third of a second later. Every part is noise shaped per octave band. A first version built from
  resonators matched the band levels and was rejected as sounding like an instrument, which is
  what a few fixed modes ringing for half a second are. Used for every car door, player or driver.
- Tests for what the engine mutation run found unchecked: the scripted driver's brake, gear, throttle,
  launch clutch and shifts, the network driver switching the engine off, the valve solver at the ends
  of its range, and the air compressor's knock. A gear shift now closes the throttle on its first
  sample rather than its second.
- Approved recordings and renders moved out of the inbox into `approved/`, with an index.
- The footstep bank is Cody's two complete Foley packs: fifteen surfaces, walk, jog, run, scuff and
  landing for each shoe recorded, about 14,000 takes, every source file named for what it is. The game
  plays ordinary walking and landings from it now, a hair different in pitch and level each step;
  the rest loads on first use. Grass has its own recordings.
- Quieter arrival: the loading steps (preloading, receiving entities, acoustics) are shown and no
  longer spoken; arriving says "Logged in. You are in <map>." and then the zone. A /tp no longer
  replays the arrival; command replies make no chat sound; map and general chat keep their own
  sounds when an admin talks.
- Shift+P says what is in sight, nearest first, measured to the nearest part of each thing, in one
  line; nothing behind a wall, and not the floor you stand on.
- A siren or horn heard round a building no longer flutters: where it is heard from turns at a limited
  rate instead of sliding through your head when the route round the building switches sides, and its
  level comes from how far away it really is.
- Gunshot echoes at their proper level: each echo was being muffled by the very wall it came off
  (its line from you ran through that wall to the mirror image behind it), 40-60 dB down. The echo
  search's distance limits now count the extra path over the direct one, so far shots echo too.
- The sports bike and the dirt bike rev like bikes: their gearing lacked the reduction between crank
  and gearbox, so at city speeds they lugged like a diesel. The dirt bike's exhaust is half a metre.
- Steve joins the street, and two children wait for the schools.
- More people and more to say: glenn and louis join (27 voices, 11,053 lines). A voice without the
  original named lines speaks from its own lines in the same category. People on their own now and
  then mutter, think aloud, read a text out or remark on the weather or the hour when it is true;
  people near a shot or a leant-on horn react. Half the phone calls are recorded calls played
  through, some go to voicemail; strangers passing make small talk or ask the way. About one walker
  in four on a wide pavement walks with somebody, and the two talk to each other when you are near:
  47 conversations between ten pairs of voices.

- People on foot cross the roads. Wherever a walker's line passes over a carriageway (a side street's
  mouth at a corner) is a crossing, found at load: 90 in the city. A walker stops at the kerb and
  waits for a gap as long as the walk across plus 3 s (the Highway Capacity Manual's pedestrian
  critical gap); drivers stop for anybody on a crossing, and a driver arriving at a junction stops for
  somebody who has waited at the kerb for 8 s. After 30 s a walker takes any gap as long as the walk.
  A driver waiting at a junction stands short of the crossing, not on it. Over five minutes of city
  traffic nobody out in the road had a vehicle over them, the longest wait at a kerb was 40 s and the
  longest any vehicle stood still was 30 s. The timings are map data (`StreetLife`).
- Two junction faults the crossings brought out. A long truck holding at the line was taken to be in
  the junction already, because the smoothed line drifts from the lanes by metres at corners, and
  drove on into a car. And "everybody is waiting, one goes" could pull out in front of a car about to
  arrive; it now waits for anything within 4 s.

## 2026-09-27

- Drivers take turns at junctions. A vehicle already in a junction, or too close to stop before the
  line, has it: nobody enters on a path that crosses or joins its path. A driver giving way arrives
  at walking pace to look and goes only if the priority traffic is further off than the Highway
  Capacity Manual's critical gap (6.2 s turning right, 6.5 straight across, 7.1 turning left, 4.1 for a
  left turn off the priority road across oncoming traffic), counted from when it reaches the line.
  A left turn gives way to oncoming traffic; between equals the one on the right goes first; of two
  side by side, the one further back; and if everyone is waiting for someone, one goes after a few
  seconds. Waiting drivers stand with the front bumper at the line. The fixed two-second give-way
  pause is gone. Over ten minutes of city traffic no two vehicles met inside a junction.
- The city's traffic drives the roads. Each car is a tour of lanes and the turns between them, built
  from the road network at load: a seeded wander, turning at random at each junction, so no two take
  the same way and the city is the same every time. The bus has a fixed route that passes both
  shelters on Main Street the right way and stops at them. Southgate's traffic goes round its square
  and waits at both level crossings. Vehicles give way where their road does not have priority (the
  higher class of road, then the longer one), keep to the kerb lane unless another saves distance,
  keep to each lane's speed limit, and keep a gap to the vehicle in front on the same lane whatever
  their route. The drawn downtown loops are gone; only the railway keeps a drawn track.
- Traffic keeps a gap to the vehicle in front, by the Intelligent Driver Model (Treiber, Hennecke and
  Helbing 2000): it eases off to hold a time headway and stops two metres behind a stopped vehicle.
  Before, no vehicle knew another was there, and over three minutes of city traffic 73 pairs drove
  through each other; now none do. The headway and gap are map data (`StreetLife`). Street maps only:
  the speedway still races.
- `--ground-voice --ladder` in the lab renders a line with its ground reflection at the physical
  level, 6, 12 and 20 dB below it, and with the talker and listener moving as standing people do.
- The city's roads are data. Every road is a record (centreline, type, lanes with a direction,
  width and speed limit, surface stretches) written by the same call that lays its asphalt, and the
  27 junctions are found where centrelines meet. The server builds the network at load: every lane
  cut into the stretches between junctions and where each can turn next, and logs any problem. No
  traffic uses it yet. Southgate's streets, which its traffic had always driven on bare ground, are
  laid (Mill Road, Kiln Street, Tanner Road), and its north side is now Dock Street.
- Short recorded impacts hear the ground: a shot, a door, a knock get the surface's answer from
  their mirror image below it, through an HRTF of their own, worked out from the sound's height, the
  listener's and the surface between them. Sounds made at the ground (footsteps) get none: the
  recording has it. Speech was given it too and flanged, summed into the voice's direction and
  again from below (heard 2026-09-27), so voices have none until the missing part is found (see
  todo). `--ground-voice` in the lab renders a line all three ways.
- Pedestrian voices have less low end where they had too much. Each voice's spectrum below 500 Hz is
  compared with a real talker's at the same pitch (Byrne et al. 1994) and the excess cut: tim by up
  to 11 dB below 100 Hz, linda by up to 8 dB below 160 Hz; the shouting drivers and the lighter
  voices are unchanged. `OpenFPS.Common/Speech/voicing.csv` records what each voice was given.
- Every line is matched by loudness (ITU-R BS.1770) instead of RMS. The voices were up to 2.6 dB
  apart to the ear; now they are level, at the same average as before.
- Pedestrians no longer walk inside walls. The map generator read a prefab with no `IsSolid` as not
  solid, where the server reads it as solid, so the Main Street walks ran through the tunnel's
  concrete sides and a Wharf Avenue walk through a concrete wall. From outside the tunnel you heard
  people walking inside the wall. The generator now uses the server's rule; 304 walks instead of 310.
  A test checks every walk against the server's solid entities.
- The birds no longer freeze the sound for up to a second. They looked for their homes again every
  time a pedestrian or car came into or out of range: 16 rays over every roof on the city, up to
  850 ms at once and about 150 ms every 10-30 s, and the flocks were reset each time. They now look
  again only when the scenery changes.
- C no longer says "-0.0". Walking due south moves x by a hair below zero.

## 2026-09-26

### People in the street talk
- The city's pedestrians speak, using 17 recorded voices (1,462 lines). They greet you as you pass,
  say goodbye as you part, apologise if you walk into them, ask if they can help when you stand in
  front of them, talk on the phone, and greet each other.
- Lines depend on the game clock and weather ("Good morning", "Looks like rain", "Cold out here
  today").
- A line is a world sound from the speaker's mouth, placed, blocked and reverberated like any other,
  and it moves with the speaker while they talk. Levels are the ANSI S3.5 speech levels (62 dB at
  1 m for normal speech, 68 dB raised).
- A talker is duller and quieter behind than in front (about -2, -6 and -13 dB in the low, mid and
  high bands straight behind). Speech gets no discrete echo copies, which made a person in the
  street sound as if they were in a building.
- A voice's tone, air loss and room now update while it plays and moves. Before, only its position,
  level and blocking did.
- Pedestrians greet each other only where a player could hear it (within 40 m).
- Text (MUD) players are told the words of anything said within 10 m.
- Of the three voices in the set cloned from real people, seanterry and jimdale are shipped; ben is not.
- The city has 310 pedestrians, generated from the pavements themselves: every pavement is walked,
  split wherever something solid stands on it, and given a person per 30 m, half each way.
- 25 voices from the 2026-09-27 set: 20 people and 5 angry drivers. joel, seanterry, joeb, ben,
  alec, fluke and camel are handed out twice as often. Eleven people have stories (23 in all), which
  they sometimes tell during a phone call. 40 more everyday lines per voice.
- Every car on the street has a driver with a voice. Drivers yell after a hard stop, at a car coming
  across while they wait at a give-way, at anyone standing in the road ahead (they also brake and
  honk), at a car pulling out in front of them, and when held at a level crossing for 25 s. Yells are
  at shouting level (82 dB at 1 m) from the driver's window and move with the car. The Main Street walks stop at the bus
  shelters, which the old walkers passed through.
- `tools/import_npc_voices.py` imports a new set; `--speech-lines` in the lab decodes every line and
  checks its level.

### Turbos
- A turbo spools as soon as the pedal goes down. On the compound-turbo pickups the spool's target
  was the larger of the idle freewheel and the throttle's share, and the throttle's share only
  passed the freewheel at 1,300-1,700 rpm: the whine held flat pulling away. The throttle's share
  now adds to the freewheel. Turbos with no idle freewheel are unchanged.
- The whine's tip-clearance hump is a narrow band of noise (6% wide) at the power the old sine had,
  not a single line.

### Voices sounded like they were in a room outdoors
- The outdoor traced reverb is traced from the listener's head, so it heard the ground under their
  own feet and handed every sound back 10-15 ms late, 2-7 dB under the direct sound (measured from a
  capture). A close voice with a copy that close behind is a small room. The listener's trace is now
  built without the open ground; sources keep their own ground reflection. Street tails come from the
  facades, first arriving at their real delay (48 ms in a 20 m street).
- `docs/WHO_RENDERS_WHAT.md`: which mechanism renders each part of a sound, so nothing is rendered twice.
- `--traced-reverb` in the lab fails if the listener's trace hands anything back inside 25 ms.

### Your own footsteps
- Your footsteps were drowned out on the busy city: everybody's steps shared one pool of twelve
  voices, taken in turn, and other people's steps took your slot before your step could play. Other
  people's steps now have their own pool of 64, are only made within 15 m, compete for a voice by
  level (only yours are pinned), and no longer take the pool for the echoes of your own steps.

### Sirens and traffic
- A distant siren no longer flutters. Its position was set twice a frame, from two places up to
  300 ms apart, and swung between them. `--siren-route` in the lab drives the police car's route
  past a fixed listener.
- Traffic no longer surges through corners. A vehicle reading the speed limit a braking distance
  ahead saw the corner exit before it reached the tightest point, so it accelerated and then braked
  at every bend; it now takes the lowest limit over the whole look-ahead. Trains too. Most audible on
  the diesel pickups.

## 2026-09-24

### What you hear from far away
- Cars voiced from afar (twelve on the city) now go through the same occlusion, vehicle shadowing
  and air absorption as everything else. Before, they reached the listener unblocked and bright at
  any distance: the white-noise wash heard from the edge of the map.
- A bus lying broadside between you and a car at ear height now blocks it. Before, the route round
  it was computed as a straight line through it.
- An engine's echo is darkened by the air over its own, longer path. Before, it was as bright as the
  car, which could make a passing car seem to be on the far side of the street.

### Echoes and the ground
- The echo of a gunshot, a clap or a door is smeared by the roughness of what it came off, like
  engine echoes: glass returns it almost intact, brick smears it over about 20 ms.
- Open ground returns a short wash after a sharp sound, from the ground round the bounce point (about
  -24 dB at 20 ms and -28 dB at 60 ms for a shot 20 m away over dirt). Before, open ground returned
  nothing. Surfaces are now found by their nearest point, so the city's ground and long facades count
  wherever you are.

### Gunfire
- The gunshot is synthesized to a spec measured from real recordings (the NIJ gunshot dataset): a
  pulse and a short burst that fall 20 dB in 2.5-3.5 ms. The old shot took 18-26 ms. Nothing
  recorded is played; what follows the shot comes from the place it is heard in.
- `docs/GUNFIRE.md` has the measurements and the plan.

### Engines
- Engines breathe only the air that comes past the throttle. Before, with the throttle shut, the
  cylinders drew up to 18 times more, and every engine made power on the overrun. Engine braking
  and idle are now physical; the sportbike reaches its shift point; automatic drivers change down
  when floored. Levels at full throttle are unchanged.
- The road V10 changes gear (its gearbox shifted above the engine's redline).
- Mufflers use the engine's own steepening setting, and the engine voices' soft limiter no longer
  clicks on backfires.

### Doors
- Opening a door depends on the leaf's weight and material: the leaf thumps under the latch, and a
  steel door rings where a wooden one does not.

### The map and the client
- You can no longer walk off the edge of the map. Maps can declare where players can walk
  (`PlayMin`, `PlayMax`); the city's is its built ground. The client says "Edge of the map".
- Shift with `[` and `]` switches chat buffers on Linux.
- Voice chat packets and the mic indicator are no longer cut off as they start.
- Every 5 s the client log lists the sounds reaching you loudest, with level per band and route.

### Testing
- Coverage report (`docs/COVERAGE_2026-09-24.md`) and a first mutation-testing round with Stryker.NET
  (`docs/MUTATION_2026-09-24.md`): 149 new tests, and four real defects found and fixed.

### Horns
- Truck, bus and train air horns swell in and fade out cleanly. Before, they were weak and broke up at the start and end of each blast.
- The low-pressure pitch bend is much smaller (6.5% down to 0.8%), and the valve opens in 25 ms and closes in 30 ms (truck and bus 20/25 ms).
- The horn column rings out when the air stops. Before, it was cut off about 35 dB down.
- A chord horn's bells come in one after another on every blast. Before, this never happened.
- Truck and bus horns have more body (the reed is open for less of each cycle).
- Car horns swell in over about 20 ms and ring out over about 50 ms.

### Chat and menus
- Chat messages carry their channel: map, all, private or server. Plain typing reaches your map. `/all` reaches everyone.
- Command answers are no longer labelled "System". Only messages to everyone are labelled "Server".
- Four chat rings: All, Map, Private and Server. `[` and `]` read messages. Shift with them changes ring.
- Admins can use `/announce` and `/setmotd`. Anyone can use `/motd`. `motd.txt` beside the server is read to each player on their first arrival in a session.
- Interface sounds: a tick when focus moves, a rising tone to select, a falling tone to go back, a chord on entering the world, and a sound for each kind of chat.
- F5 (players), F6 (maps) and F8 (friends) open lists. Up and Down move, Enter or Right chooses, Escape, Left or Backspace goes back, and a letter jumps. You stand still while a list is open.
- A player's menu offers private message, where is, view profile, and add or remove friend.
- Linux main menu: Connect goes to your preferred server. Saved Servers lets you add, edit, remove and set a preferred server. Settings has output device, input device and interface sound volume.

### Travelling between maps
- `/join` moves you to another loaded map without logging out. Choosing a map from F6 does the same.
- The loading screen shows during the move.

### Friends
- `/friend add` and `/friend remove`. F8 says which friends are online.
- `/where` and `/profile` give distance, clock direction and place.
- For hosts: friends are kept in `friends.json` beside the server.

### City
- Pavements no longer say "Outside". The four cross streets have their own pavement regions.

### Street life, birds and trains
- Every road vehicle has a horn that suits it. A honk is sent by the server and played on the vehicle.
- On the city: a honk somewhere about every 45 s, a hard stop with squealing tyres about every 2 min, and a car parking beside a door about every 90 s (engine off, door, driver walks in and out, engine on, drives away).
- Trains sound long-long-short-long before every level crossing. The game never played a train horn before.
- Birds are placed by habitat: sparrows in trees, doves, pigeons and crows on roofs, geese flying over. A loud noise or someone walking up makes them go quiet.

### Reverb and reflections
- Moving vehicles block sound from things behind them.
- Engine echoes are back on. Each echo is smeared by the roughness of the wall it came off, so it no longer sounds like a second copy of the car. `OPENFPS_ENGINE_ECHOES=0` turns them off.
- The room survey is about 40% cheaper (55 ms to 33 ms on Main Street).

### Fixes
- Distant cars and machines no longer stutter or cut out behind buildings. Before, they came back unblocked every five seconds.
- The acoustic simulator no longer falls back to the simpler tracer in the apartment building when too many sources are in use.
- Door beacons are no longer silent when you approach at an angle.
- Steel doors make a sound now. The first time a sound was needed it used to be dropped. The steel door is now a hollow door of about 64 kg instead of a solid 2.4 t slab.
- A police siren no longer plays where its car was twenty seconds earlier.
- Voice chat packets play in full. Before, each sound was released as soon as it started.
- Grandstands on two different maps can no longer silence each other's crowd reactions.

### For contributors
- Dead code removed across the audio and spatial code.
- `dotnet-stryker` added as a local tool for mutation testing.
- `--car-horn` takes `air=`, `bend=`, `rise=`, `fall=`, `tag=`. `--door-opening` renders doors before and after.
- `ClientSettings` is in the shared client core, one file per user.
- Planning notes and an audio engine coverage report.

## 2026-09-23

### Beacons
- A beacon is a short sound that says where something is. Each has a category: door, exit, stairs, item, vehicle or waypoint.
- Maps set a policy per category: default on, default off, forced on or forbidden.
- Players switch categories with `/beacons`, `/beacons door`, `/beacons door on|off`. Choices are kept in `~/.config/openfps/beacons.json`.
- Most beacons come from what a thing is. Every door, item and drivable vehicle is a beacon. The city has 470 door beacons without anyone placing them.
- The nearest few of each kind sound: doors within 12 m, items within 10 m, cars within 25 m.
- Beacons blocked by a wall are skipped.
- Doors knock, items ring a bell and vehicles give a low double tone, so no beacon sounds like a crossing chirp.

### Doors
- 71 doors on the city refitted. Tower entrances, terminal doors and estate front doors now sit in their walls and fill the opening.
- 64 house curtains hung across front doors were moved beside them. You can walk through the door at 24 Birch Street.
- Pressing E beside an open door with nothing to get into closes it.

### Reverb and reflections
- Sounds can reflect off two or three surfaces outdoors, so you hear the flutter between two facades. This applies to one-off sounds only, at most three echoes.
- Sustained sounds (jets, air hiss, sirens, machines) use first-order reflections only. Before, they left ghost washes of noise hanging in one place.
- One-off echoes were delayed twice. A facade's slapback now arrives at 90 ms, not 180.
- Under a bus shelter or in the tunnel, outdoor sounds are no longer muffled. The roof check now applies only inside real enclosures.
- The room survey knows where a small room ends. Bus shelter tail 2.2 s down to 0.9 s. Open-deck garage 5.9 s down to 3.2 s. Other places unchanged.
- The idle engine boost no longer lifts bus air brakes, so they do not carry across the city.

## 2026-09-22

### Driving
- Four parked cars in the garage (hatchback, sedan, pickup, muscle car). You can get in and drive.
- T starts the engine. Shift+T switches it off. The starter motor has its own sound.
- Getting in or out opens and closes the car door beside your seat.
- Steering turns at the pace of hands on a wheel, and at speed the lock is limited to what the tyres can hold.
- Driven cars squeal their tyres.
- The arrow keys work as a second set of WASD.
- `/tp` from a seat gets you out first.
- An idling car is now audible. It was about 11 dB under a window air conditioner at the same distance.
- Getting in tells you whether the engine is running. Getting out tells you if you left it running.

### Driving aids
- Guide beep: a high beep on the middle of your lane ahead. Steer until it is in front. It beeps faster at speed.
- Centre line and kerb: parking-sensor beeps from their side within 1.5 m, a steady tone once you are over. Each has its own pitch.
- The road's name is spoken when you turn onto it, with junctions ahead and their exits, road ends and "Off the road".
- Off the road, the guide beep leads back to the nearest road, and the voice says which road and how far.
- Z says road, heading, lane, speed, and how far you are pointing off the road's line.
- A soft click for every 15 degrees the car turns, and a rising chime when you are lined up with the road.
- Lane assist, on by default, K toggles. It steers to the middle of your lane when you are close to the road's line. Your own steering always wins.
- J and L do nothing in a seat. Your ears face where the vehicle faces.
- Driving cues are now actually played. Before, they were dropped anywhere more than 120 m from the middle of the map.

### Cab sound
- Inside a car you hear the engine through the body: the firing note, not the rasp. Wind noise rises with speed.
- The city outside is filtered by the windows, about 21 to 30 dB quieter.
- Your own car door is no longer filtered by its own glass.
- A car's room is its cabin, not the whole car.
- Your ears are a metre above the seat, inside the car.

### Buses
- A bus that stops at bus stops has seats. City bus 1 has 22. You get the nearest free seat.
- Nobody gets on or off above walking pace.
- On the bus you hear the door beeper, and the street comes in through the open doors.

### Vehicles are solid
- You cannot walk through cars, buses, trucks or mowers. Aircraft and pedestrians stay walk-through.
- Each vehicle has its real size. The school bus is 10.9 m long.
- A car that drives into you pushes you aside.

### Crossings, stops and machines
- Crossing bells ring. Before, the bell played as a nameless sound.
- Mowers follow their real speed, and the engine works harder under load. The verge mower now moves.
- Level crossings and route stops for buses and trains.
- Electronic sirens and a road police car.

### Coordinates
- C and `/tp` now use x east, y north, z height.

### Footsteps
- The footstep sounds are twelve walking recordings, 518 samples across twelve materials.

### Fixes
- A driver was told every tick that they were on foot, because large state updates lost the seat when split. Footsteps while driving, missing cab sound and missing lane cues all came from this.
- A driven car no longer climbs on top of its own floor.

## 2026-09-20

### Trains, mowers, walkers and buses
- Two light rail sets run the city loop.
- Push mowers move back and forth across their gardens. You hear the pusher's footsteps.
- Four people walk the pavements, heard by their footsteps.
- Buses and trucks have air brakes: release, spring brakes and doors at a stop, release when moving off.
- The airliner's whine no longer stops at spool-up.
- Your own footsteps are 8 dB louder.

### Fixes
- The city map no longer crashes the client. A reverb send was being disconnected through the wrong reverb unit. Nothing audible changed.
- Only one game window opens. Before, `/tp` could open another.

### For contributors
- New lab commands: `--foreign-disconnect`, `--send-churn [ownroom]`, `--send-window`, `--send-drift`, and `tools/read_core_dsp.py`.
- `run-gtk-client.sh fmodlog` uses FMOD's logging build.
- Region ids in client logs are server ids, not `city.json` ids.

## 2026-09-19

### The city map
- `./run-server.sh city` runs a city block: two three-storey buildings with flats, a corridor and a tiled stairwell, a street, a tunnel, a two-deck parking garage, a bus shelter and a metro platform.
- Named places measure their own materials from the walls around them when the map loads. Maps do not have to set room acoustics.
- New materials: Brick, Asphalt, Tile, Foliage, Plaster, and soft furniture.
- The flats have carpet, plasterboard and furniture, and sound furnished. The stairwell is bright and ringing.
- The city is no longer cold enough to turn footsteps into snow.

### Reverb and reflections
- Rooms now have real reverb tails. The reverb unit had been set to early reflections only. A car park now rings for seconds, a corridor for under half a second.
- Your own footsteps reverberate in the room you are in. Before, they went to the outdoor reverb, so every room sounded the same.
- The reverb level is no longer pulled down in live rooms. Before, a car park's tail was 7 dB quieter than it should be.
- Room surface area is measured, not assumed to be a cube. The garage was 9 dB too reverberant.
- Reverb fades between rooms instead of jumping, and walking past a doorway no longer pops.
- The tunnel, stairwell and metro platform get their full reverb tail back.
- Footsteps get reflections from nearby walls, heard from the wall's direction.
- Echoes arrive after the sound, not at the same moment. Before, they stacked on top of it as one bang.
- Reflections no longer feed the reverb as new sources. This removed a pop on each footstep indoors.
- The bus shelter is no longer a room.

### Movement and footsteps
- Stepping down a kerb no longer counts as a landing. The periodic bangs while standing near buildings were landings.
- No landing sounds on arrival at the spawn point.
- Step length grows with speed, like a real walk. Running no longer sounds like nine steps a second.
- Footsteps are louder: 68 dB instead of 55.
- Every tap of a movement key plays a footstep, even a very short tap.
- Asphalt, brick and foliage use the nearest recorded footstep material.

### Keys
- The trigger is Enter. Control fired the rifle, and screen reader users press Control to stop speech.
- No game action may be bound to Control or Alt. A test checks this.
- An admin firing with empty hands is no longer given a rifle. `/fire akm` still works.

### Breathing
- Breathing is no longer played. The breathing model still drives the exertion readout ("Breathing hard", "Winded").
- Air hiss (breath, door seals, air brakes) is now broad turbulence without a sharp start.

### Sounds
- Clapping matches a real recording: brighter and faster than before.
- The megaphone no longer repeats its announcement.
- Scheduled delays and fades now work. Before, every reflection played in sync with its source.
- Footsteps no longer hit the master limiter.

### Machines
- Push mowers, ride-on mowers and air conditioner units, built from their parts. A mower slows in thick grass and recovers.
- Fans make broadband blade noise as well as tones. Aircraft are unchanged.

### Reflections and sound paths
- Early reflections come from the map's own surfaces. How reverberant a place is comes from a survey of the space around you.
- A blocked sound is heard from the edge it bends around.
- Voices are no longer virtualised by FMOD, which caused popping.
- The server takes `--map <id>`.

### For contributors
- New lab commands: `--tailcheck`, `--enclosure`, `--walk`, `--room-walk`, `--breath`, `--applause compare=DIR`, `--yard`.
- `OPENFPS_AUDIO_DEBUG=1` adds `[FOOT]` and `[WAUDIO]` trace lines. `run-gtk-client.sh capture` sets it.
- `OPENFPS_WEATHER` pins the weather for listening tests.
- The map is generated by `tools/gen_city.py`.
- Planning notes.

## 2026-09-18

### Trains, horns, bells and air
- Trains built from their parts: wheel and rail rolling noise, clatter over rail joints, and curve squeal on tight curves.
- Diesel, electric and steam locomotives.
- Air horns, steam whistles and bells.
- Air brakes, doors and dryers as air escaping through a hole.
- A train is a line of sources, one per bogie, so its level plateaus as it passes and the clatter sweeps along it.
- Trains, horns, whistles, bells and air systems are data files. A map can replace one by name.

### Aircraft
- Jet and propeller aircraft, built from their parts: blades, jets, combustor rumble and whine. Piston aircraft use the car engine model with a propeller load.

### Engines
- Jet noise follows one law for every vehicle. The 2.8 diesel no longer has 15 to 20 dB of hiss at speed.
- The F1 car's two tailpipes are two sources. It no longer sounds like a siren.
- Rough behaviour between 12,300 and 13,300 rpm on the F1 repaired.
- Two F1 cars are back in the speedway field.

### For contributors
- New lab commands: `--aircraft`, `--crossing`, `--models`, `--models export=DIR`.
- `azimuth=`, `dist=` and `pipe=` on `--engine-orders` and `--engine-gallery`.

## 2026-09-17

### Footsteps
- The footstep model is calibrated against real concrete recordings. The worst band is now 9.9 dB off, down from 32. The game still plays recorded footsteps.

### For contributors
- `tools/split_footsteps.py` cuts a walking recording into one file per step, without normalising each step.

## 2026-09-16

### Speedway
- The speedway names its places: Front straight, Turns one and two, Back straight, Turns three and four, Infield and Grandstand.
- The far turn now has acoustics. The map's bounds did not contain it.
- A place is announced when its name changes, not each time you cross into another part of it.
- The field is nineteen machines, including three kinds of motorcycle and diesels with and without turbos.
- The grandstand crowd can now be heard from the spawn.
- The crowd reflects off the stands as a soft wash, not a sharp copy.
- Naming a place no longer makes it sound indoors.

### Engines
- Turbocharged engines have a compressor and a turbine. The fixed tone on the school bus when lifting off is gone (26 dB down).
- Diesels have ignition delay, clatter at idle and go smooth under load. Knock pitch depends on the cylinder size.
- Intakes have throttle hiss, so the F1's airbox resonates.
- New engines: 5.9 Cummins and the International DT466 school bus.
- A car is heard from both ends, exhaust and intake, when you are close.

### Sound priority
- Sounds are ranked by how loud they will be at your ear, not by type. A distant clap no longer cuts out a nearby car.
- A car that loses its voice fades out instead of stopping.
- A distant car no longer gets two Doppler shifts.

### Sounds
- Clapping sounds like hands. Bigger hands are deeper and louder.
- A sound that cannot get a 3D voice no longer jumps to full volume.

### Machines as data
- Vehicles are parts lists. Hosts can add machines in `machines/*.json` beside the maps.

### For contributors
- New lab commands: `--machines`, `--machine-pass`, `--intake-ir`, `--engine-alias`. The rev bench holds its rpm and reports a `structure` column.
- The Room: log line says what the reverb is doing.
- A mechanism-based footstep model exists in the lab (`--footsteps`). It is not used in the game.
- Planning notes.
